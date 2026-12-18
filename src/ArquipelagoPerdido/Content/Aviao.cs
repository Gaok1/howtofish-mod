using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Util;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// O aviao do Helio no mundo (um por partida, igual em todas as maquinas; nao e NetworkObject: a rede e a do
    /// AviaoRede). Existe enquanto o anfitriao diz que esta liberado. Quem pilota roda a AviaoFisica aqui e manda a pose;
    /// os outros interpolam. Sem piloto ele fica parado onde ficou (boiando nas ondas, no visual).
    ///
    /// Comandos do piloto (teclado, de proposito "meio realistas"): W/S profundor (W empurra o nariz para baixo,
    /// S puxa), A/D aileron, Q/E leme, Shift/Ctrl acelerador (alavanca: segure), X flaps (0, meio, todo), C camera de
    /// dentro/de fora, F sair (parado na agua ou no chao). O mouse continua olhando em volta dentro do cockpit.
    /// </summary>
    internal sealed partial class Aviao : MonoBehaviour
    {
        internal static Aviao Instancia;

        internal AviaoModelo Modelo;
        internal AviaoParams P;
        internal AviaoFisica F;   // so de quem pilota
        private AviaoEmbarque _embarque;
        private AviaoRadar _radar;

        // pose visual (origem do modelo = linha d'agua) e o que anima as pecas
        internal Vector3 VisPos;
        internal Quaternion VisRot = Quaternion.identity;
        private int _visQuadro = -1;
        internal float Rotacao, Acel, FlapV, Prof, Ail, LemeV, Vel, Alt;
        internal bool Motor, NaAgua, NoChao, Estol, Aviso;

        // fisica local: estado anterior e atual para interpolar entre passos
        private Vector3 _posAnt, _posAtu;
        private Quaternion _rotAnt = Quaternion.identity, _rotAtu = Quaternion.identity;
        private float _proxEnvio;

        // entradas do piloto local
        private float _inArf, _inRol, _inGui;
        private bool _freio;
        internal static bool QaFreio;
        private int _flapPasso;

        /// <summary>Quem esta em cada assento: 0 piloto, 1-3 passageiros (ObjectId do Player ou Ninguem).</summary>
        internal readonly int[] Lugares = { AviaoRede.Ninguem, AviaoRede.Ninguem, AviaoRede.Ninguem, AviaoRede.Ninguem };
        internal int Piloto => Lugares[0];

        internal static int IdLocal => Player.LocalPlayer ? Player.LocalPlayer.ObjectId : -2;
        internal bool EuPiloto => Piloto == IdLocal;
        internal int MeuLugar => System.Array.IndexOf(Lugares, IdLocal);
        internal int Ocupantes { get { int n = 0; foreach (var l in Lugares) if (l != AviaoRede.Ninguem) n++; return n; } }

        private void CopiarLugares(AviaoRede.Estado e)
        {
            for (int i = 0; i < AviaoRede.Lugares; i++) Lugares[i] = AviaoRede.LugarDe(e, i);
            AjustarCarga();
        }

        /// <summary>Carga: cada passageiro pesa ~80 kg (cheio fica mais lerdo, decola mais longe e estola mais rapido).</summary>
        private void AjustarCarga()
        {
            if (P == null) return;
            int n = Mathf.Max(1, Ocupantes);
            float k = (MassaVazio + 80f * (n - 1)) / MassaVazio;
            P.Massa = MassaVazio * k;
            P.Inercia = InerciaVazio * k;
        }

        internal const float MassaVazio = 700f;
        private static readonly Vector3 InerciaVazio = new AviaoParams().Inercia;

        // ------------------------------------------------------------------ vida

        internal static void TickCliente()
        {
            bool deve = AviaoRede.TemEstado && AviaoRede.Atual.Liberado && Player.LocalPlayer && !string.IsNullOrEmpty(AviaoModelo.Escolher());
            if (!deve && Instancia)
            {
                if (AviaoPiloto.Lugar >= 0) AviaoPiloto.Sair(Player.LocalPlayer ? Player.LocalPlayer.Transform.position : Vector3.zero, false);
                Destroy(Instancia.gameObject);
                Instancia = null;
            }
            else if (deve && !Instancia) Criar(AviaoRede.Atual);
        }

        private static void Criar(AviaoRede.Estado e)
        {
            var nome = AviaoModelo.Escolher();
            var go = new GameObject("ArqAviao");
            DontDestroyOnLoad(go);
            var a = go.AddComponent<Aviao>();
            try
            {
                a.P = new AviaoParams();
                a.Modelo = AviaoModelo.Montar(nome, go.transform, 0);
                a.Modelo.Medir(a.P);
                a._embarque = AviaoEmbarque.Criar(a);
                a.CriarColisao();
                a.CriarSons();
                try { a._radar = AviaoRadar.Criar(a); }
                catch (Exception ex) { Plugin.L.LogWarning("[aviao] radar do painel: " + ex.Message); }
            }
            catch (Exception ex)
            {
                Plugin.L.LogError("[aviao] montagem: " + ex);
                Destroy(go);
                return;
            }
            Instancia = a;
            a.Estacionar(e.Pos, e.Rot);
            a.CopiarLugares(e);
            Plugin.L.LogInfo($"[aviao] aviao '{nome}' criado em {e.Pos}");
        }

        /// <summary>Dev: troca o modelo (variantes A/B/C) e remonta.</summary>
        internal static void Remontar()
        {
            if (!Instancia) return;
            if (AviaoPiloto.Lugar >= 0) return;
            Destroy(Instancia.gameObject);
            Instancia = null;
        }

        private void OnDestroy()
        {
            if (Instancia == this) Instancia = null;
            if (_colRaiz) Destroy(_colRaiz.gameObject);
            try { AviaoCorpo.Atualizar(); } catch { }
        }

        /// <summary>Estado novo do anfitriao (assentos, pose parada, batida).</summary>
        internal static void NoEstado(AviaoRede.Estado antes, AviaoRede.Estado agora, bool tinha)
        {
            var a = Instancia;
            int eu = IdLocal;
            bool estavaDentro = AviaoPiloto.Lugar >= 0;
            if (!agora.Liberado || !a)
            {
                if (estavaDentro) AviaoPiloto.Sair(Player.LocalPlayer ? Player.LocalPlayer.Transform.position : Vector3.zero, false);
                return;
            }
            int pilotoAntes = a.Piloto;
            a.CopiarLugares(agora);
            int meu = AviaoRede.AssentoDe(agora, eu);

            if (agora.Motivo == 1 || agora.Motivo == 2)
            {
                // batida: quem estava dentro e jogado para fora ali mesmo (com o tranco da queda) e o Helio leva o
                // aviao para a ilha mais perto. Resgate (falar com o Helio): so o aviao volta.
                var ondeBateu = a.VisPos;
                a.F = null;
                a.Estacionar(agora.Pos, agora.Rot);
                if (estavaDentro) AviaoPiloto.Ejetar(ondeBateu, agora.Forca);
                return;
            }

            if (meu >= 0 && AviaoPiloto.Lugar != meu)
            {
                if (meu == 0) a.ComecarAPilotar();
                AviaoPiloto.Entrar(meu);
                AviaoPiloto.Dicas();
            }
            else if (estavaDentro && meu < 0)
            {
                AviaoPiloto.Sair(a.PontoDeSaida(), true);
            }

            if (agora.Piloto == AviaoRede.Ninguem)
            {
                if (a.F != null && pilotoAntes == eu) { /* ja estacionou em Sair */ }
                a.F = null;
                a.Estacionar(agora.Pos, agora.Rot);
            }
            if (pilotoAntes != agora.Piloto) a._buf.Clear();
        }

        // ------------------------------------------------------------------ estacionado

        private bool _parado;
        private Vector3 _paradoPos;
        private Quaternion _paradoRot;
        private bool _paradoAgua;

        internal void Estacionar(Vector3 pos, Quaternion rot)
        {
            _parado = true;
            _paradoPos = pos;
            _paradoRot = rot;
            // na agua? (chao abaixo da linha d'agua ou nenhum chao)
            float agua = WaterManager.GetWaterHeight(pos);
            _paradoAgua = !Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 6f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                          || hit.point.y < agua - 0.1f;
            Rotacao = Acel = Prof = Ail = LemeV = 0f;
            Motor = Estol = Aviso = false;
            NaAgua = _paradoAgua;
            NoChao = !_paradoAgua;
            Vel = 0f;
            _visQuadro = -1;
        }

        // ------------------------------------------------------------------ pilotar

        private void ComecarAPilotar()
        {
            var (o, r) = PoseVisual();
            F = new AviaoFisica(P, MundoJogo.Eu);
            F.PorNaOrigem(o, r);
            F.FlapAlvo = 0f;
            _flapPasso = 0;
            _posAnt = _posAtu = F.Origem;
            _rotAnt = _rotAtu = F.Rot;
            _parado = false;
            _proxEnvio = 0f;
        }

        /// <summary>Piloto pediu para sair: so parado (&lt; 4 m/s) na agua ou no chao.</summary>
        internal bool PodeSair(out string porque)
        {
            porque = null;
            bool apoiado = F != null ? (F.NaAgua || F.NoChao) : (NaAgua || NoChao || _parado);
            float v = F != null ? F.Vel.magnitude : Vel;
            if (!apoiado) { porque = ModText.Pick("Não dá pra sair voando!", "You can't jump out mid-flight!"); return false; }
            if (v > 4f) { porque = ModText.Pick("Espera o avião parar.", "Wait for the plane to stop."); return false; }
            return true;
        }

        internal void SairLocal()
        {
            if (!PodeSair(out var porque)) { AviaoPiloto.Aviso(porque); return; }
            int lugar = MeuLugar;
            if (lugar < 0) return;
            var (o, r) = PoseVisual();
            if (lugar == 0 && F != null)
            {
                F.Desligar();
                Sons(F.Eventos);
            }
            AviaoRede.PedirAssento((byte)lugar, false, o, r);
            Lugares[lugar] = AviaoRede.Ninguem;
            if (lugar == 0) { F = null; Estacionar(o, r); }
            AviaoPiloto.Sair(PontoDeSaida(), true);
        }

        /// <summary>Onde quem sai aparece: ao lado do casco (marcador desembarque), no chao ou na agua.</summary>
        internal Vector3 PontoDeSaida()
        {
            var (o, r) = PoseVisual();
            var local = Modelo.Marca("desembarque", new Vector3(-2.2f, 0f, 0.4f));
            var pt = o + r * new Vector3(local.x, 0f, local.z);
            float agua = WaterManager.GetWaterHeight(pt);
            if (Physics.Raycast(pt + Vector3.up * 4f, Vector3.down, out var hit, 10f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) && hit.point.y > agua - 0.2f)
                return hit.point + Vector3.up * 0.05f;
            return new Vector3(pt.x, agua - 0.3f, pt.z);
        }

        private void Update()
        {
            // morreu sentado (chefe, dano): no ar o aviao cai e quebra; parado, o corpo sai
            var eu = Player.LocalPlayer;
            if (AviaoPiloto.Lugar >= 0 && eu && eu.Dying.IsDead)
            {
                if (EuPiloto && F != null && !(F.NaAgua || F.NoChao)) Bateu("parede");
                else
                {
                    int lugar = Mathf.Max(0, MeuLugar);
                    var (po, pr) = PoseVisual();
                    if (lugar == 0) { F?.Desligar(); F = null; Estacionar(po, pr); }
                    Lugares[lugar] = AviaoRede.Ninguem;
                    AviaoRede.PedirAssento((byte)lugar, false, po, pr);
                    AviaoPiloto.Sair(eu.Transform.position, false);
                }
            }
            if (EuPiloto && F != null) LerComandos();
            else if (MeuLugar > 0 && AviaoPiloto.Lugar > 0 && Keyboard.current != null && Player.LocalPlayer && !Player.LocalPlayer.BlockInputs)
            {
                if (Keyboard.current.fKey.wasPressedThisFrame) SairLocal();
                if (Keyboard.current.cKey.wasPressedThisFrame) AviaoPiloto.TrocarCamera();
                if (Keyboard.current.rKey.wasPressedThisFrame) TrocarAlcance();
            }
            var (o, r) = PoseVisual();
            transform.SetPositionAndRotation(o, r);
            AviaoCorpo.Atualizar();
            Animar();
            AtualizarSons();
            if (_embarque) _embarque.Atualizar();
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<OtherPlayer, CapsuleCollider> ColOutro =
            HarmonyLib.AccessTools.FieldRefAccess<OtherPlayer, CapsuleCollider>("_col");

        /// <summary>Os outros jogadores sentados: o corpo deles segue a pose do aviao DESTA maquina (sem tremer).</summary>
        private void LateUpdate()
        {
            AviaoCorpo.Atualizar();
            if (Ocupantes == 0) return;
            var (o, r) = PoseVisual();
            foreach (var p in PlayerManager.Players)
            {
                if (!p || p.IsDeinitializing || p == Player.LocalPlayer || !p.Other) continue;
                int lugar = System.Array.IndexOf(Lugares, p.ObjectId);
                if (lugar < 0) continue;
                var col = ColOutro(p.Other);
                float pes = col ? col.height * 0.5f * Mathf.Abs(col.transform.lossyScale.y) : 0.9f;
                var t = p.Other.Transform;
                t.position = Assento(lugar) + r * Vector3.up * pes;
                t.rotation = r;
            }
        }

        private void LerComandos()
        {
            var kb = Keyboard.current;
            if (kb == null || (Player.LocalPlayer && Player.LocalPlayer.BlockInputs)) { _inArf = _inRol = _inGui = 0f; return; }
            _inArf = (kb.sKey.isPressed ? 1f : 0f) - (kb.wKey.isPressed ? 1f : 0f);
            _inRol = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            _inGui = (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
            _freio = kb.spaceKey.isPressed;
            float dAcel = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed ? 1f : 0f) - (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed ? 1f : 0f);
            F.Acelerador = Mathf.Clamp01(F.Acelerador + dAcel * 0.55f * Time.deltaTime);
            if (kb.xKey.wasPressedThisFrame)
            {
                _flapPasso = (_flapPasso + 1) % 3;
                F.FlapAlvo = _flapPasso * 0.5f;
                ModSounds.PlayAt("aviao_flap", transform.position + transform.up * 1f, 0.8f, AudioDistance.Short);
            }
            if (kb.cKey.wasPressedThisFrame) AviaoPiloto.TrocarCamera();
            if (kb.rKey.wasPressedThisFrame) TrocarAlcance();
            if (kb.fKey.wasPressedThisFrame) SairLocal();
            if (QaComandos.HasValue)
            {
                var c = QaComandos.Value;
                _inArf = c.x; _inRol = c.y; _inGui = c.z;
            }
        }

        /// <summary>R: alcance do radar do painel (600 m, 1,5 km, 4 km).</summary>
        private void TrocarAlcance()
        {
            AviaoRadar.Zoom = (AviaoRadar.Zoom + 1) % 3;
            if (_radar) ModSounds.PlayAt("aviao_flap", _radar.transform.position, 0.35f, AudioDistance.VeryShort);
        }

        /// <summary>Teste: poe o aviao (com o piloto local) em voo num ponto, rumo e velocidade.</summary>
        internal void QaTeleporte(Vector3 origem, float rumo, float vel)
        {
            if (F == null) return;
            var r = Quaternion.Euler(0f, rumo, 0f);
            F.PorNaOrigem(origem, r);
            F.Vel = r * Vector3.forward * vel;
            F.Motor = true;
            F.Rotacao = 0.5f;
            F.Acelerador = 0.5f;
            _posAnt = _posAtu = F.Origem;
            _rotAnt = _rotAtu = F.Rot;
        }

        /// <summary>Teste: poe o aviao num estado qualquer (atitude e velocidade), motor em marcha lenta, flap todo.</summary>
        internal void QaPor(Vector3 origem, Quaternion rot, Vector3 vel)
        {
            if (F == null) return;
            F.PorNaOrigem(origem, rot);
            F.Vel = vel;
            F.Motor = true;
            F.Rotacao = 0.15f;
            F.Acelerador = 0f;
            F.Flap = F.FlapAlvo = 1f;
            F.Vida = F.P.VidaMax;
            _posAnt = _posAtu = F.Origem;
            _rotAnt = _rotAtu = F.Rot;
        }

        /// <summary>Teste: motivo da ultima batida (quebrou) desta sessao.</summary>
        internal static string QaUltimaBatida;

        /// <summary>Teste: arrasta o aviao parado (sem piloto) a uma velocidade, como se taxiasse.</summary>
        internal void QaArrastar(Vector3 vel, float dt)
        {
            _paradoPos += vel * dt;
            Vel = vel.magnitude;
            _visQuadro = -1;
        }

        /// <summary>Teste: comandos (arfagem, rolagem, guinada) no lugar do teclado.</summary>
        internal static Vector3? QaComandos;

        internal static int PassosNoQuadro;
        private int _quadroPasso = -1;

        private void FixedUpdate()
        {
            if (_quadroPasso != Time.frameCount) { _quadroPasso = Time.frameCount; PassosNoQuadro = 0; }
            PassosNoQuadro++;
            // quem nao pilota: a colisao segue a pose do passo; o piloto move depois de integrar
            if (!EuPiloto || F == null)
            {
                try { MoverColisao(); } catch (Exception e) { Plugin.L.LogWarning("[aviao] colisao: " + e.Message); }
                return;
            }
            if (!QaComandos.HasValue && (Keyboard.current == null)) _inArf = _inRol = _inGui = 0f;
            if (QaComandos.HasValue) { var c = QaComandos.Value; _inArf = c.x; _inRol = c.y; _inGui = c.z; }
            F.InArfagem = _inArf;
            F.InRolagem = _inRol;
            F.InGuinada = _inGui;
            F.InFreio = _freio || QaFreio;
            _posAnt = _posAtu; _rotAnt = _rotAtu;
            F.Passo(Time.fixedDeltaTime);
            _posAtu = F.Origem; _rotAtu = F.Rot;
            MoverColisao();
            CopiarDaFisica();
            Sons(F.Eventos);
            if (F.MotivoBatida != null) { Bateu(F.MotivoBatida); return; }
            if (Time.time >= _proxEnvio)
            {
                _proxEnvio = Time.time + 0.05f;
                AviaoRede.MandarPose(MontarPose());
            }
        }

        private void CopiarDaFisica()
        {
            Rotacao = F.Rotacao; Acel = F.Acelerador; FlapV = F.Flap;
            Prof = F.Profundor; Ail = F.Aileron; LemeV = F.Leme;
            Motor = F.Motor; NaAgua = F.NaAgua; NoChao = F.NoChao; Estol = F.Estol; Aviso = F.AvisoEstol;
            Vel = F.Vel.magnitude; Alt = F.Altura;
            Casco = F.Vida;
            VelAr = F.VelAr;
        }

        internal float VelAr;
        internal float Casco = 100f;   // vida do casco (0..100), da fisica do piloto

        private AviaoRede.Pose MontarPose()
        {
            byte flags = 0;
            if (F.NaAgua) flags |= AviaoRede.FlagAgua;
            if (F.NoChao) flags |= AviaoRede.FlagChao;
            if (F.Motor) flags |= AviaoRede.FlagMotor;
            if (F.Estol) flags |= AviaoRede.FlagEstol;
            if (F.AvisoEstol) flags |= AviaoRede.FlagAviso;
            return new AviaoRede.Pose
            {
                Piloto = Piloto, T = Time.time, Pos = F.Origem, Rot = F.Rot, Vel = F.Vel, W = F.W,
                Rotacao = (byte)Mathf.RoundToInt(F.Rotacao * 255f), Acel = (byte)Mathf.RoundToInt(F.Acelerador * 255f),
                Flap = (byte)Mathf.RoundToInt(F.Flap * 255f), Flags = flags,
                Prof = (sbyte)Mathf.RoundToInt(F.Profundor * 127f), Ail = (sbyte)Mathf.RoundToInt(F.Aileron * 127f), Leme = (sbyte)Mathf.RoundToInt(F.Leme * 127f),
                Casco = (byte)Mathf.Clamp(Mathf.RoundToInt(F.Vida), 0, 100),
            };
        }

        private float _forcaBatida;

        private void Bateu(string motivo)
        {
            var onde = F.Origem;
            _forcaBatida = F.Vel.magnitude;
            Plugin.L.LogInfo($"[aviao] batida: {motivo} a {F.Vel.magnitude:0.0} m/s em {onde} (ultima pancada {F.UltimaPancada ?? "-"} {F.UltimoDano:0})");
            QaUltimaBatida = motivo;
            BatidaFx(onde);
            F.Desligar();
            F = null;
            Estacionar(onde, _rotAtu);
            AviaoRede.MandarBatida((byte)(motivo == "pouso_duro" ? 1 : motivo == "capotou" ? 2 : motivo == "parede" ? 3 : 4), onde, _forcaBatida);
            Casco = 100f;
        }

        private static string Explica(string m, bool pt)
        {
            switch (m)
            {
                case "pouso_duro": return pt ? "Pouso duro demais: os esquis abriram." : "Landed too hard: the skis split.";
                case "capotou": return pt ? "Entrou de nariz na água e capotou!" : "Nosed into the water and flipped!";
                case "parede": return pt ? "Bateu de frente!" : "Head-on crash!";
                default: return pt ? "Uma asa encostou no chão e o avião rodopiou!" : "A wingtip caught the ground and the plane cartwheeled!";
            }
        }

        // ------------------------------------------------------------------ pose de quem nao pilota

        private struct Amostra { public float T; public AviaoRede.Pose P; }
        private readonly List<Amostra> _buf = new List<Amostra>();
        private float _desvio = float.MaxValue, _desvioT;
        private const float Atraso = 0.12f;

        internal void ReceberPose(AviaoRede.Pose m)
        {
            if (m.Piloto != Piloto || EuPiloto) return;
            float d = Time.time - m.T;
            // menor desvio recente = relogio do piloto + atraso minimo da rede (renova a cada 3 s)
            if (d < _desvio || Time.time - _desvioT > 3f) { _desvio = d; _desvioT = Time.time; }
            if (_buf.Count > 0 && m.T <= _buf[_buf.Count - 1].T) return;
            _buf.Add(new Amostra { T = m.T, P = m });
            if (_buf.Count > 40) _buf.RemoveAt(0);
            _parado = false;
            // pancada sentida por quem vai junto: o casco caiu de uma pose para a outra
            if (m.Casco + 2 < Casco && AviaoPiloto.Lugar > 0)
            {
                float dano = Casco - m.Casco;
                ModSounds.PlayAt("aviao_range", transform.position + transform.up, Mathf.Clamp(0.45f + dano / 40f, 0.45f, 1f), AudioDistance.Medium);
                AviaoPiloto.Tremer(Mathf.Clamp(0.25f + dano / 35f, 0.25f, 1.2f));
                _pancadaAte = Time.time + 3f;
                ApertoAte = Time.time + Mathf.Clamp(0.5f + dano / 30f, 0.5f, 1.6f);
            }
            Casco = m.Casco;
        }

        private bool PoseRemota(out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity;
            if (_buf.Count == 0) return false;
            float t = Time.time - _desvio - Atraso;
            int i = _buf.Count - 1;
            while (i > 0 && _buf[i - 1].T > t) i--;
            AviaoRede.Pose a, b;
            float k;
            if (t >= _buf[_buf.Count - 1].T)
            {
                // sem pacote novo: extrapola pela velocidade (ate 0,3 s)
                a = b = _buf[_buf.Count - 1].P;
                float dt = Mathf.Min(t - a.T, 0.3f);
                pos = a.Pos + a.Vel * dt;
                rot = a.Rot;
                k = 0f;
            }
            else if (i == 0)
            {
                a = b = _buf[0].P;
                pos = a.Pos; rot = a.Rot; k = 0f;
            }
            else
            {
                a = _buf[i - 1].P; b = _buf[i].P;
                float span = Mathf.Max(1e-3f, b.T - a.T);
                k = Mathf.Clamp01((t - a.T) / span);
                // Hermite com as velocidades: curva suave mesmo a 20 Hz
                float k2 = k * k, k3 = k2 * k;
                pos = (2 * k3 - 3 * k2 + 1) * a.Pos + (k3 - 2 * k2 + k) * span * a.Vel + (-2 * k3 + 3 * k2) * b.Pos + (k3 - k2) * span * b.Vel;
                rot = Quaternion.Slerp(a.Rot, b.Rot, k);
            }
            var s = k < 0.5f ? a : b;
            Rotacao = Mathf.Lerp(a.Rotacao, b.Rotacao, k) / 255f;
            Acel = s.Acel / 255f; FlapV = s.Flap / 255f;
            Prof = s.Prof / 127f; Ail = s.Ail / 127f; LemeV = s.Leme / 127f;
            Motor = (s.Flags & AviaoRede.FlagMotor) != 0;
            NaAgua = (s.Flags & AviaoRede.FlagAgua) != 0;
            NoChao = (s.Flags & AviaoRede.FlagChao) != 0;
            Estol = (s.Flags & AviaoRede.FlagEstol) != 0;
            Aviso = (s.Flags & AviaoRede.FlagAviso) != 0;
            Vel = s.Vel.magnitude;
            VelAr = Vel;
            Alt = pos.y - WaterManager.GetWaterHeight(pos);
            return true;
        }

        /// <summary>
        /// Pose do modelo neste quadro (calculada uma vez por quadro; a camera, o corpo e o desenho usam a mesma).
        /// Dentro do passo fisico (FixedUpdate) vale a pose do passo e NADA e guardado: antes o corpo do piloto, posto
        /// no assento no FixedUpdate, gravava aqui a pose do passo anterior (Time.time == fixedTime) e o quadro inteiro
        /// desenhava o aviao e a camera atrasados um passo, alternando com quadros sem passo: tudo "vibrava", e mais
        /// quanto mais rapido.
        /// </summary>
        internal (Vector3, Quaternion) PoseVisual()
        {
            if (Time.inFixedTimeStep) return PoseDoPasso();
            if (_visQuadro == Time.frameCount) return (VisPos, VisRot);
            _visQuadro = Time.frameCount;
            if (EuPiloto && F != null)
            {
                float k = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
                VisPos = Vector3.LerpUnclamped(_posAnt, _posAtu, k);
                VisRot = Quaternion.Slerp(_rotAnt, _rotAtu, k);
            }
            else if (!_parado && Piloto != AviaoRede.Ninguem && PoseRemota(out var p, out var r))
            {
                VisPos = p; VisRot = r;
            }
            else
            {
                VisPos = _paradoPos;
                VisRot = _paradoRot;
                if (_paradoAgua)
                {
                    // boiando: sobe e desce com a onda e balanca de leve
                    VisPos.y = WaterManager.GetWaterHeight(_paradoPos);
                    float t = Time.time;
                    VisRot = Quaternion.Euler(Mathf.Sin(t * 0.9f) * 1.2f, 0f, Mathf.Sin(t * 0.7f + 1f) * 1.8f) * Yaw(_paradoRot);
                }
            }
            return (VisPos, VisRot);
        }

        /// <summary>Pose no passo fisico atual (sem interpolar entre passos).</summary>
        internal (Vector3, Quaternion) PoseDoPasso()
        {
            if (EuPiloto && F != null) return (F.Origem, F.Rot);
            if (!_parado && Piloto != AviaoRede.Ninguem && PoseRemota(out var p, out var r)) return (p, r);
            var pos = _paradoPos;
            if (_paradoAgua) pos.y = WaterManager.GetWaterHeight(_paradoPos);
            return (pos, _paradoAgua ? Yaw(_paradoRot) : _paradoRot);
        }

        private static Quaternion Yaw(Quaternion q)
        {
            var f = q * Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized, Vector3.up) : Quaternion.identity;
        }

        internal Vector3 Assento(int lugar)
        {
            var (o, r) = PoseVisual();
            return o + r * AssentoLocal(lugar);
        }

        /// <summary>
        /// Pes de quem vai no assento, no espaco do modelo: marcadores seat_0..seat_3 (contrato da fase 2). Sem eles
        /// (variantes da fase 1): piloto, passageiro e dois lugares atras do passageiro, um de cada lado.
        /// </summary>
        internal Vector3 AssentoLocal(int lugar)
        {
            if (Modelo.Tem("seat_" + lugar)) return Modelo.Marca("seat_" + lugar, Vector3.zero);
            var pil = Modelo.Marca("piloto", new Vector3(0, 0.15f, 0.6f));
            var pas = Modelo.Marca("passageiro", pil + new Vector3(0, 0, -1.1f));
            switch (lugar)
            {
                case 0: return pil;
                case 1: return pas;
                case 2: return pas + new Vector3(-0.42f, 0f, -0.8f);
                default: return pas + new Vector3(0.42f, 0f, -0.8f);
            }
        }
    }

    /// <summary>Mundo do jogo para a fisica: agua com ondas, chao/obstaculos na camada Level e o vento Cortante.</summary>
    internal sealed class MundoJogo : IAviaoMundo
    {
        internal static readonly MundoJogo Eu = new MundoJogo();
        internal Transform Proprio;   // colisores do proprio aviao (ignorados)
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private static int _mascara = -1;

        private static int Mascara
        {
            get
            {
                if (_mascara == -1) _mascara = GameInfo.LevelLayer | GameInfo.BoatLayer;
                return _mascara;
            }
        }

        public float Agua(Vector3 p) => WaterManager.GetWaterHeight(p);

        public bool Chao(Vector3 p, out float altura, out Vector3 normal)
        {
            if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var hit, 5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
            {
                altura = hit.point.y;
                normal = hit.normal;
                return true;
            }
            altura = float.MinValue;
            normal = Vector3.up;
            return false;
        }

        public bool Obstaculo(Vector3 de, Vector3 ate, float r, out Vector3 normal)
        {
            var d = ate - de;
            float dist = d.magnitude;
            normal = Vector3.zero;
            if (dist < 1e-3f) return false;
            int n = Physics.SphereCastNonAlloc(de, r, d / dist, _hits, dist, Mascara, QueryTriggerInteraction.Ignore);
            float melhor = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i];
                if (!h.collider || (Proprio && h.collider.transform.IsChildOf(Proprio))) continue;
                if (h.distance < melhor) { melhor = h.distance; normal = h.normal; }
            }
            return melhor < float.MaxValue;
        }

        public Vector3 Vento(Vector3 p, float t)
        {
            // o Cortante: rajadas mais fortes perto da Geleira
            float a = 0.8f;
            if (ArquipelagoPerdido.Islands.ModIslands.ById.TryGetValue(41, out var g))
            {
                float dist = new Vector2(p.x - g.WorldPos.x, p.z - g.WorldPos.z).magnitude;
                a = Mathf.Lerp(2.4f, 0.8f, Mathf.InverseLerp(150f, 700f, dist));
            }
            return new Vector3(Mathf.PerlinNoise(t * 0.31f, 0.2f) - 0.5f, (Mathf.PerlinNoise(t * 0.47f, 7.3f) - 0.5f) * 0.6f, Mathf.PerlinNoise(t * 0.27f, 13.1f) - 0.5f) * (2f * a);
        }
    }
}
