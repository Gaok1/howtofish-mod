using System;
using System.Linq;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Rede do aviao (co-op FishNet, mensagens do mod; o barco do jogo nao e tocado).
    ///
    /// Arquitetura: quem PILOTA tem a autoridade da fisica. Ele integra o voo na propria maquina e manda a pose
    /// (posicao, rotacao, velocidades, motor, comandos, flags) ~20 vezes por segundo, sem garantia de entrega, ao
    /// anfitriao, que confere se veio do piloto e repassa a todos os outros. Os outros interpolam a pose com ~120 ms de
    /// atraso (o relogio do piloto vem junto; o atraso da rede e estimado pelo menor desvio recente) e extrapolam pela
    /// velocidade se faltar pacote. O passageiro acompanha a pose interpolada na propria maquina.
    ///
    /// O anfitriao guarda o estado "de verdade": aviao liberado (save), quem esta em cada assento e a pose em que o
    /// aviao ficou parado. Entrar/sair e pedido ao anfitriao (confere distancia, mao vazia, assento livre, nao estar
    /// pilotando o barco) e a resposta vai para todos (Estado). Sem piloto ninguem simula: o aviao fica parado onde o
    /// ultimo piloto saiu (boiando nas ondas, so no visual). Se o piloto cai da partida no ar, ou bate, o aviao volta
    /// para a rampa da oficina e quem estava nele e "rebocado" para la.
    /// </summary>
    internal static class AviaoRede
    {
        internal const int Ninguem = -1;
        internal const int Lugares = 4;
        internal const byte Qualquer = 255;

        internal static int LugarDe(Estado e, int i) => i == 0 ? e.Piloto : i == 1 ? e.P1 : i == 2 ? e.P2 : i == 3 ? e.P3 : Ninguem;

        internal static void PorLugar(ref Estado e, int i, int id)
        {
            if (i == 0) e.Piloto = id; else if (i == 1) e.P1 = id; else if (i == 2) e.P2 = id; else if (i == 3) e.P3 = id;
        }

        internal static int AssentoDe(Estado e, int id)
        {
            if (id < 0) return -1;
            for (int i = 0; i < Lugares; i++) if (LugarDe(e, i) == id) return i;
            return -1;
        }

        internal static int Ocupantes(Estado e)
        {
            int n = 0;
            for (int i = 0; i < Lugares; i++) if (LugarDe(e, i) != Ninguem) n++;
            return n;
        }

        private static void Esvaziar(ref Estado e)
        {
            for (int i = 0; i < Lugares; i++) PorLugar(ref e, i, Ninguem);
        }

        internal struct Estado : IBroadcast
        {
            public bool Liberado;
            public int Piloto, P1, P2, P3, Versao;   // assentos 0 (piloto) a 3; Ninguem = vazio
            public Vector3 Pos;
            public Quaternion Rot;
            public byte Motivo;   // 0 normal, 1 batida (volta para a oficina), 2 resgate do Helio, 3 entrou alguem
            public byte Penas;
            public byte Forca;    // batida: velocidade do impacto (m/s), para o tranco em quem estava dentro
        }

        internal struct Assento : IBroadcast
        {
            public byte Lugar;    // 0 piloto, 1-3 passageiros, Qualquer = o primeiro livre
            public bool Entrar;
            public Vector3 Pos;
            public Quaternion Rot;
        }

        internal struct Pose : IBroadcast
        {
            public int Piloto;
            public float T;
            public Vector3 Pos, Vel, W;
            public Quaternion Rot;
            public byte Rotacao, Acel, Flap, Flags;
            public sbyte Prof, Ail, Leme;
            public byte Casco;   // vida do casco 0..100
        }

        internal struct Batida : IBroadcast { public byte Motivo, Forca; public Vector3 Pos; }

        internal struct Pedido : IBroadcast { public int Nada; }

        internal const byte FlagAgua = 1, FlagChao = 2, FlagMotor = 4, FlagEstol = 8, FlagAviso = 16;

        // ------------------------------------------------------------------ estado do anfitriao

        private static string _mundo;
        private static Estado _srv;
        private static float _proxConferir;

        internal static bool Servidor => Server.Instance && Server.Instance.IsServerInitialized;

        /// <summary>Ultimo estado recebido (cliente; no anfitriao e o mesmo que ele mandou).</summary>
        internal static Estado Atual;
        internal static bool TemEstado;

        internal static void Registrar(NetworkManager net)
        {
            GenericWriter<Estado>.SetWrite((w, m) =>
            {
                w.WriteBoolean(m.Liberado); w.WriteInt32(m.Piloto); w.WriteInt32(m.P1); w.WriteInt32(m.P2); w.WriteInt32(m.P3); w.WriteInt32(m.Versao);
                w.WriteVector3(m.Pos); w.WriteQuaternion32(m.Rot); w.WriteUInt8Unpacked(m.Motivo); w.WriteUInt8Unpacked(m.Penas);
                w.WriteUInt8Unpacked(m.Forca);
            });
            GenericReader<Estado>.SetRead(r => new Estado
            {
                Liberado = r.ReadBoolean(), Piloto = r.ReadInt32(), P1 = r.ReadInt32(), P2 = r.ReadInt32(), P3 = r.ReadInt32(), Versao = r.ReadInt32(),
                Pos = r.ReadVector3(), Rot = r.ReadQuaternion32(), Motivo = r.ReadUInt8Unpacked(), Penas = r.ReadUInt8Unpacked(),
                Forca = r.ReadUInt8Unpacked(),
            });
            GenericWriter<Assento>.SetWrite((w, m) => { w.WriteUInt8Unpacked(m.Lugar); w.WriteBoolean(m.Entrar); w.WriteVector3(m.Pos); w.WriteQuaternion32(m.Rot); });
            GenericReader<Assento>.SetRead(r => new Assento { Lugar = r.ReadUInt8Unpacked(), Entrar = r.ReadBoolean(), Pos = r.ReadVector3(), Rot = r.ReadQuaternion32() });
            GenericWriter<Pose>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Piloto); w.WriteSingle(m.T); w.WriteVector3(m.Pos); w.WriteVector3(m.Vel); w.WriteVector3(m.W);
                w.WriteQuaternion64(m.Rot); w.WriteUInt8Unpacked(m.Rotacao); w.WriteUInt8Unpacked(m.Acel); w.WriteUInt8Unpacked(m.Flap);
                w.WriteUInt8Unpacked(m.Flags); w.WriteInt8Unpacked(m.Prof); w.WriteInt8Unpacked(m.Ail); w.WriteInt8Unpacked(m.Leme);
                w.WriteUInt8Unpacked(m.Casco);
            });
            GenericReader<Pose>.SetRead(r => new Pose
            {
                Piloto = r.ReadInt32(), T = r.ReadSingle(), Pos = r.ReadVector3(), Vel = r.ReadVector3(), W = r.ReadVector3(),
                Rot = r.ReadQuaternion64(), Rotacao = r.ReadUInt8Unpacked(), Acel = r.ReadUInt8Unpacked(), Flap = r.ReadUInt8Unpacked(),
                Flags = r.ReadUInt8Unpacked(), Prof = r.ReadInt8Unpacked(), Ail = r.ReadInt8Unpacked(), Leme = r.ReadInt8Unpacked(),
                Casco = r.ReadUInt8Unpacked(),
            });
            GenericWriter<Batida>.SetWrite((w, m) => { w.WriteUInt8Unpacked(m.Motivo); w.WriteUInt8Unpacked(m.Forca); w.WriteVector3(m.Pos); });
            GenericReader<Batida>.SetRead(r => new Batida { Motivo = r.ReadUInt8Unpacked(), Forca = r.ReadUInt8Unpacked(), Pos = r.ReadVector3() });
            GenericWriter<Pedido>.SetWrite((w, m) => w.WriteInt32(m.Nada));
            GenericReader<Pedido>.SetRead(r => new Pedido { Nada = r.ReadInt32() });

            net.ServerManager.RegisterBroadcast<Assento>(NoAssento);
            net.ServerManager.RegisterBroadcast<Pose>(NaPoseServidor);
            net.ServerManager.RegisterBroadcast<Batida>(NaBatida);
            net.ServerManager.RegisterBroadcast<Pedido>(NoPedido);
            net.ClientManager.RegisterBroadcast<Estado>(NoEstado);
            net.ClientManager.RegisterBroadcast<Pose>(NaPoseCliente);
        }

        internal static void Desregistrar(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<Assento>(NoAssento);
            net.ServerManager.UnregisterBroadcast<Pose>(NaPoseServidor);
            net.ServerManager.UnregisterBroadcast<Batida>(NaBatida);
            net.ServerManager.UnregisterBroadcast<Pedido>(NoPedido);
            net.ClientManager.UnregisterBroadcast<Estado>(NoEstado);
            net.ClientManager.UnregisterBroadcast<Pose>(NaPoseCliente);
        }

        private static NetworkManager Net => InstanceFinder.NetworkManager;

        internal static Player PorId(int id) =>
            id < 0 ? null : PlayerManager.Players.FirstOrDefault(p => p && !p.IsDeinitializing && p.ObjectId == id);

        private static Player Remetente(NetworkConnection c) =>
            PlayerManager.Players.FirstOrDefault(p => p && p.Owner == c && !p.IsDeinitializing);

        // ------------------------------------------------------------------ anfitriao

        /// <summary>Anfitriao: a cada quadro. Abre o estado do save novo e solta assento de quem saiu da partida.</summary>
        internal static void TickServidor()
        {
            if (!Servidor) { _mundo = null; return; }
            var save = SaveManager.CurServerSave;
            string nome = save != null ? save.Name : "";
            if (_mundo != nome)
            {
                _mundo = nome;
                _srv = new Estado { Liberado = AviaoSave.Liberado, Penas = (byte)AviaoSave.Penas, Versao = 1 };
                Esvaziar(ref _srv);
                AviaoSave.PoseInicial(out _srv.Pos, out _srv.Rot);
                Plugin.L.LogInfo($"[aviao] save '{nome}': liberado={_srv.Liberado}, penas={_srv.Penas}");
                Publicar(null);
            }
            if (Time.unscaledTime < _proxConferir) return;
            _proxConferir = Time.unscaledTime + 1f;
            bool mudou = false;
            if (_srv.Piloto != Ninguem && !PorId(_srv.Piloto))
            {
                Plugin.L.LogInfo("[aviao] o piloto saiu da partida");
                _srv.Piloto = Ninguem;
                if (!_ultimaParada) { AviaoMissao.PoseIlhaMaisPerto(_poseViva, out _srv.Pos, out _srv.Rot); _srv.Motivo = 1; _srv.Forca = 0; }
                mudou = true;
            }
            for (int i = 1; i < Lugares; i++)
                if (LugarDe(_srv, i) != Ninguem && !PorId(LugarDe(_srv, i))) { PorLugar(ref _srv, i, Ninguem); mudou = true; }
            if (mudou) { _srv.Versao++; Publicar(null); _srv.Motivo = 0; }
        }

        private static bool _ultimaParada = true;

        private static void Publicar(NetworkConnection para)
        {
            var net = Net;
            if (!net || !Servidor) return;
            if (para != null) net.ServerManager.Broadcast(para, _srv);
            else net.ServerManager.Broadcast(_srv);
        }

        /// <summary>Anfitriao: a missao foi cumprida (ou comando de teste).</summary>
        internal static void Liberar(bool sim)
        {
            if (!Servidor) return;
            AviaoSave.Gravar(sim, sim ? Math.Max(AviaoSave.Penas, AviaoMissao.PenasPedidas) : 0);
            _srv.Liberado = sim;
            _srv.Penas = (byte)AviaoSave.Penas;
            Esvaziar(ref _srv);
            AviaoSave.PoseInicial(out _srv.Pos, out _srv.Rot);
            _srv.Versao++;
            Publicar(null);
        }

        internal static void PenasMudaram()
        {
            if (!Servidor) return;
            _srv.Penas = (byte)AviaoSave.Penas;
            _srv.Versao++;
            Publicar(null);
        }

        /// <summary>Anfitriao: o Helio foi buscar (rampa) ou rebocou depois de uma batida (ilha mais perto).</summary>
        internal static void Resgatar(byte motivo, Vector3 pos, Quaternion rot, byte forca = 0)
        {
            if (!Servidor) return;
            _srv.Pos = pos;
            _srv.Rot = rot;
            Esvaziar(ref _srv);
            _srv.Motivo = motivo;
            _srv.Forca = forca;
            _srv.Versao++;
            Publicar(null);
            _srv.Motivo = 0;
            _srv.Forca = 0;
            _ultimaParada = true;
        }

        internal static void ResgatarNaRampa()
        {
            AviaoSave.PoseInicial(out var p, out var r);
            Resgatar(2, p, r);
        }

        internal static bool Ocupado => Ocupantes(_srv) > 0;
        internal static Vector3 PosServidor => _srv.Pos;

        private static void NoPedido(NetworkConnection c, Pedido m, Channel ch)
        {
            if (Servidor) Publicar(c);
        }

        private static void NoAssento(NetworkConnection c, Assento m, Channel ch)
        {
            if (!Servidor) return;
            var p = Remetente(c);
            if (!p) return;
            int id = p.ObjectId;
            string nao = null;
            int lugar = m.Lugar;
            if (m.Entrar)
            {
                if (lugar == Qualquer)
                {
                    lugar = -1;
                    for (int i = 0; i < Lugares && lugar < 0; i++) if (LugarDe(_srv, i) == Ninguem) lugar = i;
                }
                if (!_srv.Liberado) nao = "trancado";
                else if (p.Dying.IsDead) nao = "morto";
                else if (BoatManager.Boat && BoatManager.Boat.Driver == p) nao = "barco";
                else if (p.Holding && p.Holding.HeldItem) nao = "mao";
                else if (AssentoDe(_srv, id) >= 0) nao = "ja dentro";
                else if (lugar < 0 || lugar >= Lugares || LugarDe(_srv, lugar) != Ninguem) nao = "lotado";
                else if (Vector3.Distance(p.Transform.position, PoseAtualServidor()) > 12f) nao = "longe";
                if (nao == null)
                {
                    PorLugar(ref _srv, lugar, id);
                    if (lugar == 0) _ultimaParada = true;
                    _srv.Motivo = 3;
                }
            }
            else
            {
                int era = AssentoDe(_srv, id);
                if (era < 0) nao = "fora";
                else
                {
                    PorLugar(ref _srv, era, Ninguem);
                    if (era == 0)
                    {
                        _srv.Pos = m.Pos;
                        _srv.Rot = m.Rot;
                        _ultimaParada = true;
                    }
                }
                lugar = era;
            }
            Plugin.L.LogInfo($"[aviao] {p.name} pede {(m.Entrar ? "entrar" : "sair")} (lugar {lugar}): {nao ?? "ok"} ({Ocupantes(_srv)}/{Lugares} a bordo)");
            if (nao != null) { Publicar(c); return; }
            _srv.Versao++;
            Publicar(null);
            _srv.Motivo = 0;
        }

        private static Vector3 _poseViva;
        private static float _poseVivaT = -99f;

        private static Vector3 PoseAtualServidor() => _srv.Piloto != Ninguem && Time.time - _poseVivaT < 2f ? _poseViva : _srv.Pos;

        private static void NaPoseServidor(NetworkConnection c, Pose m, Channel ch)
        {
            if (!Servidor) return;
            var p = Remetente(c);
            if (!p || p.ObjectId != _srv.Piloto) return;
            m.Piloto = p.ObjectId;
            _poseViva = m.Pos;
            _poseVivaT = Time.time;
            _ultimaParada = (m.Flags & (FlagAgua | FlagChao)) != 0;
            var net = Net;
            foreach (var cl in net.ServerManager.Clients.Values)
                if (cl != null && cl != c && cl.IsActive) net.ServerManager.Broadcast(cl, m, true, Channel.Unreliable);
        }

        private static void NaBatida(NetworkConnection c, Batida m, Channel ch)
        {
            if (!Servidor) return;
            var p = Remetente(c);
            if (!p || p.ObjectId != _srv.Piloto) return;
            AviaoMissao.PoseIlhaMaisPerto(m.Pos, out var pos, out var rot);
            Plugin.L.LogInfo($"[aviao] batida ({m.Motivo}, {m.Forca} m/s) em {m.Pos}: o Helio leva o aviao para {pos}");
            Resgatar(1, pos, rot, m.Forca);
        }

        // ------------------------------------------------------------------ cliente

        private static void NoEstado(Estado m, Channel ch)
        {
            var antes = Atual;
            bool tinha = TemEstado;
            Atual = m;
            TemEstado = true;
            try { Aviao.NoEstado(tinha ? antes : default, m, tinha); }
            catch (Exception e) { Plugin.L.LogError("[aviao] estado: " + e); }
            try { AviaoMissao.EstadoMudou(); } catch (Exception e) { Plugin.L.LogWarning("[aviao] oficina: " + e.Message); }
        }

        private static void NaPoseCliente(Pose m, Channel ch)
        {
            if (Aviao.Instancia) Aviao.Instancia.ReceberPose(m);
        }

        internal static void PedirAssento(byte lugar, bool entrar, Vector3 pos = default, Quaternion rot = default)
        {
            var p = Player.LocalPlayer;
            if (p) p.NetworkManager.ClientManager.Broadcast(new Assento { Lugar = lugar, Entrar = entrar, Pos = pos, Rot = rot });
        }

        internal static void MandarPose(Pose m)
        {
            var p = Player.LocalPlayer;
            if (p) p.NetworkManager.ClientManager.Broadcast(m, Channel.Unreliable);
        }

        internal static void MandarBatida(byte motivo, Vector3 pos, float forca)
        {
            var p = Player.LocalPlayer;
            if (p) p.NetworkManager.ClientManager.Broadcast(new Batida { Motivo = motivo, Pos = pos, Forca = (byte)Mathf.Clamp(Mathf.RoundToInt(forca), 0, 255) });
        }

        // ------------------------------------------------------------------ ganchos

        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class RegistrarMensagens
        {
            private static void Postfix(NetworkManager ____netMan)
            {
                try { Registrar(____netMan); AviaoTick.Garantir(); }
                catch (Exception e) { Plugin.L.LogError("[aviao] registro de rede: " + e); }
            }
        }

        [HarmonyPatch(typeof(ConnectionManager), "OnDestroy")]
        private static class DesregistrarMensagens
        {
            private static void Prefix(NetworkManager ____netMan)
            {
                if (____netMan) Desregistrar(____netMan);
            }
        }

        /// <summary>Jogador local entrou: esquece o que sabia e pede o estado ao anfitriao.</summary>
        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class PedirAoEntrar
        {
            private static void Postfix(Player __instance)
            {
                try
                {
                    if (__instance != Player.LocalPlayer) return;
                    TemEstado = false;
                    __instance.NetworkManager.ClientManager.Broadcast(new Pedido());
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] pedido de estado: " + e.Message); }
            }
        }
    }

    /// <summary>Objeto persistente que roda o anfitriao do aviao e cria/destroi o aviao local.</summary>
    internal sealed class AviaoTick : MonoBehaviour
    {
        private static AviaoTick _eu;

        internal static void Garantir()
        {
            if (_eu) return;
            var go = new GameObject("ArqAviaoTick");
            DontDestroyOnLoad(go);
            _eu = go.AddComponent<AviaoTick>();
        }

        private void Update()
        {
            try { AviaoRede.TickServidor(); } catch (Exception e) { Plugin.L.LogError("[aviao] servidor: " + e); }
            try { Aviao.TickCliente(); } catch (Exception e) { Plugin.L.LogError("[aviao] cliente: " + e); }
            try { AviaoMissao.Tick(); } catch (Exception e) { Plugin.L.LogWarning("[aviao] missao: " + e.Message); }
        }
    }
}
