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

        internal int Piloto = AviaoRede.Ninguem, Passageiro = AviaoRede.Ninguem;

        internal static int IdLocal => Player.LocalPlayer ? Player.LocalPlayer.ObjectId : -2;
        internal bool EuPiloto => Piloto == IdLocal;
        internal bool EuPassageiro => Passageiro == IdLocal;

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
                a.CriarSons();
            }
            catch (Exception ex)
            {
                Plugin.L.LogError("[aviao] montagem: " + ex);
                Destroy(go);
                return;
            }
            Instancia = a;
            a.Estacionar(e.Pos, e.Rot);
            a.Piloto = e.Piloto;
            a.Passageiro = e.Passageiro;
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
            a.Piloto = agora.Piloto;
            a.Passageiro = agora.Passageiro;

            if (agora.Motivo == 1 || agora.Motivo == 2)
            {
                // batida/resgate: o aviao volta para a rampa e quem estava dentro vai junto (para a terra, perto do Helio)
                a.F = null;
                a.Estacionar(agora.Pos, agora.Rot);
                if (estavaDentro)
                {
                    AviaoPiloto.Sair(AviaoMissao.PontoDoHelio(), true);
                    if (agora.Motivo == 1)
                        ChatManager.ChatMessage(ModText.Pick("<b>Hélio</b>: \"De novo?! Rebocamos vocês e o avião de volta pra oficina. Eu desamasso.\"",
                            "<b>Helio</b>: \"Again?! We towed you and the plane back to the workshop. I'll hammer it out.\""));
                }
                return;
            }

            if (agora.Piloto == eu && AviaoPiloto.Lugar != 0)
            {
                a.ComecarAPilotar();
                AviaoPiloto.Entrar(0);
                AviaoPiloto.Dicas();
            }
            else if (agora.Passageiro == eu && AviaoPiloto.Lugar != 1)
            {
                AviaoPiloto.Entrar(1);
                AviaoPiloto.Dicas();
            }
            else if (estavaDentro && agora.Piloto != eu && agora.Passageiro != eu)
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
            byte lugar = (byte)(EuPiloto ? 0 : 1);
            var (o, r) = PoseVisual();
            if (lugar == 0 && F != null)
            {
                F.Desligar();
                Sons(F.Eventos);
            }
            AviaoRede.PedirAssento(lugar, false, o, r);
            if (lugar == 0) { Piloto = AviaoRede.Ninguem; F = null; Estacionar(o, r); }
            else Passageiro = AviaoRede.Ninguem;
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
                    byte lugar = (byte)(EuPiloto ? 0 : 1);
                    var (po, pr) = PoseVisual();
                    if (lugar == 0) { F?.Desligar(); F = null; Piloto = AviaoRede.Ninguem; Estacionar(po, pr); }
                    else Passageiro = AviaoRede.Ninguem;
                    AviaoRede.PedirAssento(lugar, false, po, pr);
                    AviaoPiloto.Sair(eu.Transform.position, false);
                }
            }
            if (EuPiloto && F != null) LerComandos();
            else if (EuPassageiro && AviaoPiloto.Lugar == 1 && Keyboard.current != null && Player.LocalPlayer && !Player.LocalPlayer.BlockInputs)
            {
                if (Keyboard.current.fKey.wasPressedThisFrame) SairLocal();
                if (Keyboard.current.cKey.wasPressedThisFrame) AviaoPiloto.TrocarCamera();
            }
            var (o, r) = PoseVisual();
            transform.SetPositionAndRotation(o, r);
            Animar();
            AtualizarSons();
            if (_embarque) _embarque.Atualizar();
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<OtherPlayer, CapsuleCollider> ColOutro =
            HarmonyLib.AccessTools.FieldRefAccess<OtherPlayer, CapsuleCollider>("_col");

        /// <summary>Os outros jogadores sentados: o corpo deles segue a pose do aviao DESTA maquina (sem tremer).</summary>
        private void LateUpdate()
        {
            if (Piloto == AviaoRede.Ninguem && Passageiro == AviaoRede.Ninguem) return;
            var (o, r) = PoseVisual();
            foreach (var p in PlayerManager.Players)
            {
                if (!p || p.IsDeinitializing || p == Player.LocalPlayer || !p.Other) continue;
                int lugar = p.ObjectId == Piloto ? 0 : p.ObjectId == Passageiro ? 1 : -1;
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
            if (kb.fKey.wasPressedThisFrame) SairLocal();
            if (QaComandos.HasValue)
            {
                var c = QaComandos.Value;
                _inArf = c.x; _inRol = c.y; _inGui = c.z;
            }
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

        /// <summary>Teste: comandos (arfagem, rolagem, guinada) no lugar do teclado.</summary>
        internal static Vector3? QaComandos;

        private void FixedUpdate()
        {
            if (!EuPiloto || F == null) return;
            if (!QaComandos.HasValue && (Keyboard.current == null)) _inArf = _inRol = _inGui = 0f;
            if (QaComandos.HasValue) { var c = QaComandos.Value; _inArf = c.x; _inRol = c.y; _inGui = c.z; }
            F.InArfagem = _inArf;
            F.InRolagem = _inRol;
            F.InGuinada = _inGui;
            F.InFreio = _freio || QaFreio;
            _posAnt = _posAtu; _rotAnt = _rotAtu;
            F.Passo(Time.fixedDeltaTime);
            _posAtu = F.Origem; _rotAtu = F.Rot;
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
            VelAr = F.VelAr;
        }

        internal float VelAr;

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
            };
        }

        private void Bateu(string motivo)
        {
            var onde = F.Origem;
            Plugin.L.LogInfo($"[aviao] batida: {motivo} a {F.Vel.magnitude:0.0} m/s em {onde}");
            BatidaFx(onde);
            F.Desligar();
            F = null;
            Estacionar(onde, _rotAtu);
            AviaoRede.MandarBatida((byte)(motivo == "pouso_duro" ? 1 : motivo == "capotou" ? 2 : motivo == "parede" ? 3 : 4), onde);
            AviaoPiloto.Aviso(ModText.Pick(Explica(motivo, true), Explica(motivo, false)));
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

        /// <summary>Pose do modelo neste quadro (calculada uma vez por quadro; a camera e o corpo usam a mesma).</summary>
        internal (Vector3, Quaternion) PoseVisual()
        {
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

        private static Quaternion Yaw(Quaternion q)
        {
            var f = q * Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized, Vector3.up) : Quaternion.identity;
        }

        internal Vector3 Assento(int lugar)
        {
            var (o, r) = PoseVisual();
            var local = lugar == 0 ? Modelo.Marca("piloto", new Vector3(0, 0.15f, 0.6f)) : Modelo.Marca("passageiro", new Vector3(0, 0.15f, -0.5f));
            return o + r * local;
        }
    }

    /// <summary>Mundo do jogo para a fisica: agua com ondas, chao/obstaculos na camada Level e o vento Cortante.</summary>
    internal sealed class MundoJogo : IAviaoMundo
    {
        internal static readonly MundoJogo Eu = new MundoJogo();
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
            if (Physics.SphereCast(de, r, d / dist, out var hit, dist, Mascara, QueryTriggerInteraction.Ignore))
            {
                normal = hit.normal;
                return true;
            }
            return false;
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
