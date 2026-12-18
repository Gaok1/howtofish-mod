using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Pose procedural da Coruja-das-Neves (214), em TODO cliente (1.1.5). O Animator do albatroz fica desligado e os 10
    /// ossos do esqueleto dele (body, tail, wing/wing2 r/l, foot r/l, head, beak) sao posados aqui, em LateUpdate:
    /// batida de asa com a ponta atrasada e dobrando na subida, planeio com batidas em rajada, pairar em pe com a cabeca
    /// parada, mergulho com asas encolhidas e garras para a frente, grito com peito estufado e bico aberto.
    /// A cabeca segue o jogador mais perto (trava no alvo nas Garras) e fica nivelada quando o corpo inclina.
    /// O modo vem de Albatross._animState (SyncVar escrita pelo CorujaBrain no servidor):
    /// 1 voo, 2 mergulho, 3 pairar, 4 subir batendo asa, 5 grito, 6 garras, 7 o filhote chamando a mae, 8 carregando
    /// corpo (1.1.6), 9 escondida (a mae esperando no horizonte; a malha nao desenha), 10 a mae chegando do horizonte
    /// (plana com as asas erguidas). O bit 0x80 diz que ela e a Coruja-mae: quem entra no meio da luta ja ve a mae
    /// grande pela SyncVar, sem depender de evento (CorujaMae).
    /// A Coruja-mae (e o chamado do filhote) se mexe pelos clipes do Astra (assets/anims/boss_214_mae.anim.json, modo
    /// "bones"): um clipe de base por modo (voo, pairar, rasante, garras, chegada, morte) e um clipe por ataque, disparado
    /// pelo evento do cerebro (Cue) e esticado para caber no aviso. O voo (trajetoria) segue do cerebro; a cabeca ainda
    /// procura o jogador por cima dos clipes de voo. Sem o arquivo, a mae usa a pose procedural do filhote.
    /// Descanso: pelos bindposes da malha (nao depende do que o Animator deixou). Cada osso gira em torno dos eixos da
    /// ave (direita, cima, frente) convertidos para o espaco do pai na pose de descanso.
    /// </summary>
    internal sealed class CorujaPose : MonoBehaviour
    {
        /// <summary>Bit da Coruja-mae em _animState; o modo da pose fica nos 7 bits de baixo.</summary>
        public const byte MaeBit = 0x80, Hidden = 9, Chegada = 10;

        public static int Frames, Hoots;
        public static float MaxWingStep; // maior giro da asa entre dois quadros (teste: os ossos mexem)
        public static float MinLockLook = 180f; // menor angulo cabeca x alvo com a cabeca travada (teste)

        private const int Body = 0, Tail = 1, WingR = 2, Wing2R = 3, FootR = 4, WingL = 5, Wing2L = 6, FootL = 7, Head = 8, Beak = 9;
        private static readonly string[] Names = { "body", "tail", "wing_r", "wing2_r", "foot_r", "wing_l", "wing2_l", "foot_l", "head", "beak" };

        private Creature _c;
        private Albatross _alb;
        private readonly Transform[] _b = new Transform[10];
        private readonly Quaternion[] _bind = new Quaternion[10];
        // eixos da ave no espaco do pai de cada osso (descanso)
        private readonly Vector3[] _right = new Vector3[10], _up = new Vector3[10], _fwd = new Vector3[10];
        private Quaternion _headRel;      // cabeca no descanso, relativa a raiz
        private Vector3 _bodyScale = Vector3.one;
        private bool _ok;

        // estado suavizado
        private float _phase, _hz, _amp, _bias, _sweep, _fold, _twist, _pitch, _tailPitch, _tailYaw, _foot, _beak, _puff;
        private float _speed, _vy, _turn;
        private Vector3 _lastPos, _lastFwd;
        private Quaternion _headWorld;
        private bool _headInit;
        private float _burstUntil, _nextBurst, _saccadeAt;
        private Vector3 _saccade;
        private Transform _lock;
        private float _lockUntil, _puffAt = -99f, _nextHoot, _nextFlapSound, _nextPass;
        private Quaternion _lastWing;
        private SkinnedMeshRenderer _smr;
        private bool _hidden;
        private float _size = 1f;
        private float _cryAt = -99f;

        public Transform HeadBone => _b[Head];
        /// <summary>A malha esta escondida (modo 9).</summary>
        public bool IsHidden => _hidden;
        public Transform BeakBone => _b[Beak];
        /// <summary>Malha com os ossos (a CorujaMae escala o pai dos ossos e acha os olhos por ela).</summary>
        public SkinnedMeshRenderer Skin => _smr;
        /// <summary>Graus entre o bico e o alvo travado (teste).</summary>
        public float Look { get; private set; } = 180f;
        public bool Locked => _lock && Time.time < _lockUntil;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 214 || c.GetComponent<CorujaPose>()) return;
            c.gameObject.AddComponent<CorujaPose>();
            // o jogo poe um ponto vermelho (CloseItemsUI) em toda criatura viva perto, menos nas gaivotas (Bird): a coruja
            // e um Albatross e ganhava o ponto, que entregava onde ela esta (na nevasca, inclusive)
            try { ArquipelagoPerdido.Util.R.Set(typeof(Item), c, "_ignoredByCloseDots", true); } catch { }
        }

        public static CorujaPose Of(Creature c) => c ? c.GetComponent<CorujaPose>() : null;

        /// <summary>A cabeca trava no jogador mais perto de 'near' por 'secs' s (alerta das Garras, Grito).</summary>
        public static void Lock(Creature boss, Vector3 near, float secs)
        {
            var p = Of(boss);
            if (!p) return;
            Transform best = null;
            float bd = float.MaxValue;
            foreach (var pl in PlayerManager.AlivePlayers)
            {
                if (!pl || !pl.Transform) continue;
                float d = (pl.Transform.position - near).sqrMagnitude;
                if (d < bd) { bd = d; best = pl.Transform; }
            }
            p._lock = best;
            p._lockUntil = Time.time + secs;
        }

        /// <summary>Quanto o ponto das garras fica abaixo do meio dos ossos dos pes (ajustado no teste qa_leva).</summary>
        public static float TalonDrop = 0.6f;

        /// <summary>
        /// 1.1.6: onde ela segura o corpo: o meio dos ossos dos pes, um pouco abaixo. Sem pose (ou sem ossos), embaixo
        /// do centro do corpo.
        /// </summary>
        public static Vector3 Talons(Creature c)
        {
            var p = Of(c);
            float size = CorujaMae.SizeOf(c); // a mae: tudo 8x
            if (p && p._ok && p._b[FootR] && p._b[FootL])
                return (p._b[FootR].position + p._b[FootL].position) * 0.5f - c.transform.up * (TalonDrop * size);
            return BossFx.Center(c) - c.transform.up * (1.5f * size);
        }

        /// <summary>Grito: inspira (estufa, cabeca para tras) ate 0,9 s, depois bico aberto e cabeca para a frente ate 1,5 s.</summary>
        public static void Puff(Creature boss)
        {
            var p = Of(boss);
            if (p) p._puffAt = Time.time;
        }

        private void Start()
        {
            _c = GetComponent<Creature>();
            _alb = _c as Albatross;
            try { Capture(); }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] pose: " + e); }
            if (!_ok) { Destroy(this); return; }
            _lastPos = transform.position;
            _lastFwd = transform.forward;
            _nextHoot = Time.time + UnityEngine.Random.Range(3f, 6f);
            _hz = 1.2f; _amp = 20f;
        }

        private void Capture()
        {
            SkinnedMeshRenderer smr = null;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.sharedMesh || r.bones == null || r.bones.Length < 10) continue;
                smr = r;
                if (r.gameObject.activeInHierarchy) break;
            }
            if (!smr) { Plugin.L.LogWarning("[coruja] pose: sem malha com ossos"); return; }
            _smr = smr;
            var bones = smr.bones;
            var bp = smr.sharedMesh.bindposes;
            var bindW = new Quaternion[10];
            var idx = new int[10];
            for (int i = 0; i < 10; i++)
            {
                idx[i] = Array.FindIndex(bones, t => t && t.name == Names[i]);
                if (idx[i] < 0 || idx[i] >= bp.Length) { Plugin.L.LogWarning("[coruja] pose: osso ausente " + Names[i]); return; }
                _b[i] = bones[idx[i]];
                var w = smr.transform.localToWorldMatrix * bp[idx[i]].inverse;
                bindW[i] = Quaternion.LookRotation(w.GetColumn(2), w.GetColumn(1));
            }
            var root = transform.rotation;
            var R = root * Vector3.right; var U = root * Vector3.up; var F = root * Vector3.forward;
            for (int i = 0; i < 10; i++)
            {
                var parent = _b[i].parent;
                int pi = Array.IndexOf(_b, parent);
                var pw = pi >= 0 ? bindW[pi] : (parent ? parent.rotation : Quaternion.identity);
                var inv = Quaternion.Inverse(pw);
                _bind[i] = inv * bindW[i];
                _right[i] = inv * R; _up[i] = inv * U; _fwd[i] = inv * F;
            }
            _headRel = Quaternion.Inverse(root) * bindW[Head];
            _bodyScale = _b[Body].localScale;
            // o bico (descanso) aponta para a frente da raiz? (so log; os eixos usados sao os da raiz)
            var beakDir = (smr.transform.localToWorldMatrix * bp[idx[Beak]].inverse).GetColumn(3) - (smr.transform.localToWorldMatrix * bp[idx[Body]].inverse).GetColumn(3);
            float ang = Vector3.Angle(new Vector3(beakDir.x, beakDir.y, beakDir.z), F);

            var anim = GetComponentInChildren<Animator>(true);
            if (anim) anim.enabled = false;
            _ok = true;
            // os clipes do Astra partem do descanso dos bindposes do albatroz: confere (so ossos filhos; o corpo e relativo a malha)
            if (Clips.Count > 0)
            {
                RestError = 0f;
                for (int i = 1; i < 10; i++) RestError = Mathf.Max(RestError, Quaternion.Angle(_bind[i], _rest[i]));
                Plugin.L.LogInfo($"[coruja] clipes: {ClipLoad}, descanso do arquivo x jogo ate {RestError:0.0} graus");
            }
            Plugin.L.LogInfo($"[coruja] pose procedural ligada (bico x frente: {ang:0} graus, animator {(anim ? "desligado" : "ausente")})");
        }

        private static float Damp(float cur, float target, float rate, float dt) => Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));

        private byte Raw()
        {
            try { return _alb ? _alb._animState.Value : (byte)1; } catch { return 1; }
        }

        /// <summary>A 214 e a Coruja-mae (bit 0x80 em _animState); vale em todo cliente.</summary>
        public static bool IsMae(Creature c)
        {
            try { return c is Albatross a && c.ID == 214 && (a._animState.Value & MaeBit) != 0; } catch { return false; }
        }

        /// <summary>Modo da pose (7 bits de baixo de _animState); 0 sem coruja.</summary>
        public static byte ModeOf(Creature c)
        {
            try { return c is Albatross a && c.ID == 214 ? (byte)(a._animState.Value & 0x7F) : (byte)0; } catch { return 0; }
        }

        /// <summary>Esconde a malha (modo 9: o filhote sumiu na neve) sem parar os ossos.</summary>
        private void Hide(bool on)
        {
            if (on == _hidden) return;
            _hidden = on;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r) r.forceRenderingOff = on;
        }

        private void LateUpdate()
        {
            if (!_ok || !_c) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float now = Time.time;
            bool dead = _c.IsDead;
            byte raw = Raw();
            bool mae = (raw & MaeBit) != 0;
            if (mae) CorujaMae.Ensure(_c, this, (raw & 0x7F) == Hidden);
            byte mode = dead ? (byte)0 : (byte)(raw & 0x7F);
            Hide(mode == Hidden);
            if (mode == Hidden) mode = 1;
            // a mae e ~8x maior: bate as asas mais devagar (a ave grande bate com frequencia menor, ~1/raiz do tamanho)
            float size = CorujaMae.SizeOf(_c);
            float slowWing = 1f / Mathf.Sqrt(size);
            _size = size;

            // movimento da raiz (vale igual no servidor e no cliente)
            var pos = transform.position;
            var vel = (pos - _lastPos) / dt;
            _lastPos = pos;
            if (vel.sqrMagnitude > 90f * 90f) vel = Vector3.zero; // teletransporte / primeiro quadro
            _speed = Damp(_speed, new Vector3(vel.x, 0f, vel.z).magnitude, 6f, dt);
            _vy = Damp(_vy, vel.y, 6f, dt);
            var fw = transform.forward;
            float yaw = Vector3.SignedAngle(new Vector3(_lastFwd.x, 0f, _lastFwd.z), new Vector3(fw.x, 0f, fw.z), Vector3.up) / dt;
            _lastFwd = fw;
            _turn = Damp(_turn, Mathf.Clamp(yaw / 90f, -1f, 1f), 5f, dt);

            // ---------------------------------------------------------- alvos por modo
            float hz, amp, bias, sweep, fold, twist, pitch, tail, foot, beak = 0f, puff = 0f;
            switch (mode)
            {
                case 0: // morta: asas moles, cabeca caida
                    hz = 0f; amp = 0f; bias = -28f; sweep = 22f; fold = 35f; twist = 0f; pitch = 10f; tail = -10f; foot = 20f;
                    break;
                case 2: // mergulho do Rasante: asas encolhidas para tras, garras para a frente
                    hz = 0f; amp = 2f; bias = 8f; sweep = 38f; fold = 55f; twist = -6f; pitch = 0f; tail = 4f; foot = -65f;
                    break;
                case 3: // pairar: corpo em pe, batida rapida e larga
                    hz = 2.7f; amp = 44f; bias = 8f; sweep = -14f; fold = 6f; twist = 18f; pitch = -50f; tail = -22f; foot = -25f;
                    break;
                case 4: // subir batendo asa
                    hz = 2.1f; amp = 40f; bias = 6f; sweep = -4f; fold = 6f; twist = 10f; pitch = -14f; tail = -8f; foot = 35f;
                    break;
                case 5: // grito: paira largo, asas abertas
                    hz = 1.9f; amp = 30f; bias = 16f; sweep = -10f; fold = 0f; twist = 14f; pitch = -38f; tail = -18f; foot = -20f;
                    break;
                case 6: // garras: asas fechadas em V, garras esticadas
                    hz = 0f; amp = 3f; bias = 34f; sweep = 42f; fold = 62f; twist = -8f; pitch = 6f; tail = 8f; foot = -80f;
                    break;
                case 7: // giro da troca de fase: asas abertas, sem bater
                    hz = 0f; amp = 0f; bias = 10f; sweep = -6f; fold = 0f; twist = 0f; pitch = -20f; tail = -10f; foot = -10f;
                    break;
                case 8: // 1.1.6 carregando o corpo: batida forte e funda, corpo inclinado de esforco, garras para baixo
                    hz = 2.4f; amp = 42f; bias = 8f; sweep = -8f; fold = 6f; twist = 14f; pitch = -24f; tail = -14f; foot = -40f;
                    break;
                case Chegada: // a mae chegando (sem clipe): plana com as asas erguidas em V, batida lenta e curta
                    hz = 0.35f; amp = 12f; bias = 36f; sweep = -4f; fold = 0f; twist = 6f; pitch = -8f; tail = -6f; foot = 30f;
                    break;
                default: // 1: voo. Plana; bate em rajadas, para subir ou quando esta devagar
                {
                    if (now >= _nextBurst && now >= _burstUntil)
                    {
                        _burstUntil = now + UnityEngine.Random.Range(0.9f, 1.6f);
                        _nextBurst = _burstUntil + UnityEngine.Random.Range(1.8f, 3.6f);
                    }
                    bool flap = now < _burstUntil || _vy > 2f || _speed < 8f;
                    hz = flap ? 1.7f : 0f; amp = flap ? 34f : 3f;
                    bias = flap ? 6f : 4f; sweep = flap ? -2f : 4f; fold = flap ? 4f : 2f; twist = flap ? 8f : 2f;
                    pitch = Mathf.Clamp(-_vy * 2.5f, -20f, 20f) * 0.5f; tail = -_vy * 0.8f; foot = 40f;
                    break;
                }
            }

            // grito: inspira (0..0,9 s) e solta (0,9..1,5 s)
            float pt = now - _puffAt;
            if (pt >= 0f && pt < 1.6f && !dead)
            {
                if (pt < 0.9f) { puff = Mathf.SmoothStep(0f, 1f, pt / 0.9f); bias += 14f * puff; sweep -= 10f * puff; }
                else { puff = 1f - Mathf.Clamp01((pt - 0.9f) / 0.7f) * 0.6f; beak = 32f; bias += 4f; sweep += 6f; }
            }
            // choro do filhote: abre o bico e ergue a cabeca (HeadAim) por 0,9 s
            float ct = now - _cryAt;
            if (ct >= 0f && ct < 0.9f && !dead) beak = Mathf.Max(beak, 34f * Mathf.Sin(ct / 0.9f * Mathf.PI));

            float r = mode == 6 || mode == 2 ? 9f : 5f; // entra no mergulho mais depressa
            _hz = Damp(_hz, hz * slowWing, 4f, dt);
            _amp = Damp(_amp, amp, r, dt);
            _bias = Damp(_bias, bias, r, dt);
            _sweep = Damp(_sweep, sweep, r, dt);
            _fold = Damp(_fold, fold, r, dt);
            _twist = Damp(_twist, twist, r, dt);
            _pitch = Damp(_pitch, pitch, 4f, dt);
            _tailPitch = Damp(_tailPitch, tail, 5f, dt);
            _tailYaw = Damp(_tailYaw, -_turn * 22f, 5f, dt);
            _foot = Damp(_foot, foot, 6f, dt);
            _beak = Damp(_beak, beak, 14f, dt);
            _puff = Damp(_puff, puff, 8f, dt);

            // fase continua; sem batida, a asa volta ao meio da batida (sin = 0)
            if (_hz > 0.05f) _phase += _hz * Mathf.PI * 2f * dt;
            else _phase = Mathf.Lerp(_phase, Mathf.Round(_phase / Mathf.PI) * Mathf.PI, 1f - Mathf.Exp(-4f * dt));
            if (_phase > 1000f) _phase -= 2f * Mathf.PI * 150f;
            float s = Mathf.Sin(_phase), c = Mathf.Cos(_phase);
            float up = Mathf.Max(0f, c);                         // subida da asa: dobra a ponta
            float bank = _turn * 10f;                            // asa de dentro da curva um pouco mais baixa

            // ---------------------------------------------------------- ossos
            Look = 180f;
            UpdateClip(mode, mae, dead);
            if (_clip != null) ApplyClip(now, dt, dead, mode);
            else
            {
                Rot(Body, Q(_right[Body], _pitch + s * _amp * 0.05f));
                _b[Body].localScale = _bodyScale * (1f + 0.12f * _puff);
                Rot(Tail, Q(_right[Tail], _tailPitch) * Q(_up[Tail], _tailYaw));
                for (int k = 0; k < 2; k++)
                {
                    int w = k == 0 ? WingR : WingL, w2 = k == 0 ? Wing2R : Wing2L;
                    float side = k == 0 ? 1f : -1f;
                    float th = _bias + _amp * s + (k == 0 ? -bank : bank);
                    float sw = _sweep + _amp * 0.22f * up - _amp * 0.12f * Mathf.Max(0f, -c); // vai a frente na descida
                    Rot(w, Q(_fwd[w] * side, th) * Q(_up[w] * side, sw) * Q(-_right[w], _twist + _amp * 0.25f * -c));
                    float th2 = _amp * 0.45f * Mathf.Sin(_phase - 0.7f) - _fold * 0.15f;
                    float fold2 = _fold + _amp * 0.9f * up;
                    Rot(w2, Q(_fwd[w2] * side, th2) * Q(_up[w2] * side, fold2));
                }
                Rot(FootR, Q(_right[FootR], _foot) * Q(_fwd[FootR], -6f));
                Rot(FootL, Q(_right[FootL], _foot) * Q(_fwd[FootL], 6f));

                HeadAim(now, dt, dead, mode);
                Rot(Beak, Q(_right[Beak], _beak));
            }
            Fade(dt);
            _lastMode = mode;

            float step = Quaternion.Angle(_lastWing, _b[WingR].localRotation);
            _lastWing = _b[WingR].localRotation;
            if (Frames > 2 && step < 45f) MaxWingStep = Mathf.Max(MaxWingStep, step);
            Frames++;

            if (!_hidden) Sounds(now, mode, dead, size);
        }

        private static Quaternion Q(Vector3 axis, float deg) => Quaternion.AngleAxis(deg, axis);

        private void Rot(int i, Quaternion delta) { if (_b[i]) _b[i].localRotation = delta * _bind[i]; }

        /// <summary>Cabeca em espaco de mundo: olha o alvo travado, o jogador mais perto ou para onde voa; fica nivelada.</summary>
        private void HeadAim(float now, float dt, bool dead, byte mode)
        {
            var head = _b[Head];
            if (!head) return;
            var root = transform.rotation;
            if (dead)
            {
                Rot(Head, Q(_right[Head], 40f));
                _headInit = false;
                return;
            }
            var hp = head.position;
            Vector3 dir;
            float rate = 9f;
            Transform tgt = null;
            if (Locked) { tgt = _lock; rate = 24f; }
            else if (mode != 2 && mode != 6 && mode != 8)
            {
                float reach = 70f * Mathf.Min(_size, 3f); // a mae olha quem esta mais longe
                float bd = reach * reach;
                foreach (var pl in PlayerManager.AlivePlayers)
                {
                    if (!pl || !pl.Transform) continue;
                    float d = (pl.Transform.position - hp).sqrMagnitude;
                    if (d < bd) { bd = d; tgt = pl.Transform; }
                }
            }
            if (tgt) dir = tgt.position + Vector3.up * 1.2f - hp;
            else
            {
                // sem ninguem: olhadas rapidas de lado e para baixo (a coruja vira a cabeca aos trancos)
                if (now >= _saccadeAt)
                {
                    _saccadeAt = now + UnityEngine.Random.Range(0.8f, 2.2f);
                    _saccade = new Vector3(UnityEngine.Random.Range(-0.9f, 0.9f), UnityEngine.Random.Range(-0.5f, 0.1f), 1f);
                    rate = 20f;
                }
                dir = root * _saccade;
            }
            if (mode == 2 || mode == 6) dir = Locked ? dir : transform.forward;
            if (mode == 8) dir = Vector3.Slerp(transform.forward, Vector3.down, 0.25f); // rota: olha adiante e um pouco abaixo
            if (mode == 5 && now - _puffAt < 0.9f) dir = Vector3.Slerp(dir.normalized, Vector3.up, 0.35f);
            if (now >= _cryAt && now - _cryAt < 0.9f) { dir = Vector3.Slerp(dir.normalized, Vector3.up, 0.4f); rate = 14f; }

            // limite: 75 graus de giro, 45 de inclinacao, medidos na raiz; a mae gira a cabeca como coruja (170 e 70): os
            // olhos te seguem mesmo quando ela voa de lado ou de costas
            bool big = _size > 1.5f;
            var local = Quaternion.Inverse(root) * dir;
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, big ? -170f : -75f, big ? 170f : 75f);
            float flat = new Vector2(local.x, local.z).magnitude;
            float pitch = Mathf.Clamp(Mathf.Atan2(local.y, flat) * Mathf.Rad2Deg, big ? -70f : -45f, big ? 70f : 45f);
            var clamped = root * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);
            var upRef = Vector3.Slerp(transform.up, Vector3.up, 0.75f);
            var want = Quaternion.LookRotation(clamped, upRef) * _headRel;
            if (!_headInit) { _headWorld = want; _headInit = true; }
            _headWorld = Quaternion.Slerp(_headWorld, want, 1f - Mathf.Exp(-rate * dt));
            head.rotation = _headWorld;
            if (tgt) Look = Vector3.Angle(_headWorld * Quaternion.Inverse(_headRel) * Vector3.forward, tgt.position + Vector3.up * 1.2f - hp);
            if (tgt && Locked) MinLockLook = Mathf.Min(MinLockLook, Look);
        }

        /// <summary>
        /// Chamado parado (pio grave) por timer proprio e asas macias quando bate forte (laco da nevasca usa isto).
        /// A mae (size > 1) usa os sons dela (coruja_mae_pio, coruja_mae_asas), ouvidos de mais longe.
        /// </summary>
        private void Sounds(float now, byte mode, bool dead, float size)
        {
            if (dead) return;
            var at = _b[Head] ? _b[Head].position : transform.position;
            bool big = size > 1.5f;
            if (now >= _nextHoot && (mode == 1 || mode == 3 || mode == 4))
            {
                // na nevoa ela some: pia mais vezes (e o que diz onde ela esta)
                _nextHoot = now + (Blizzard.Active ? UnityEngine.Random.Range(4f, 7f) : UnityEngine.Random.Range(6f, 11f));
                Hoots++;
                if (big) MaePio(at);
                else ModSounds.PlayAt("coruja_pio", at, 1.1f, AudioDistance.Long);
            }
            // passou perto do jogador local: o ar das asas
            var me = Player.LocalPlayer;
            float near = 18f * Mathf.Min(size, 3f);
            if (me && me.Transform && now >= _nextPass && _speed > 9f && (me.Transform.position - transform.position).sqrMagnitude < near * near)
            {
                _nextPass = now + 2.5f;
                if (big) ModSounds.PlayPitched("coruja_asas", transform.position, 1f, 0.6f, 30f, 220f);
                else ModSounds.PlayAt("coruja_asas", transform.position, 0.8f, AudioDistance.Medium);
            }
            if ((mode == 3 || mode == 4 || mode == 5 || mode == 8) && now >= _nextFlapSound && _amp > 25f)
            {
                _nextFlapSound = now + (mode == 8 ? 0.8f : 1.1f) * (big ? 1.8f : 1f);
                // a mae: a batida grave de asa gigante (coruja_mae_asas, ja no tom dela)
                if (big) ModSounds.PlayPitched("coruja_mae_asas", transform.position, 0.85f, UnityEngine.Random.Range(0.92f, 1.06f), 40f, 420f);
                else ModSounds.PlayAt("coruja_asas", transform.position, 0.55f, AudioDistance.Medium);
            }
        }

        // ------------------------------------------------------------------ clipes do Astra (boss_214_mae.anim.json)

        private sealed class Clip
        {
            public string Name;
            public float Length, Fps = 20f;
            public bool Loop;
            public int Frames;
            public readonly Quaternion[][] Keys = new Quaternion[10][]; // por osso: inverse(descanso do arquivo) * lr
            public readonly List<(float t, string name)> Events = new List<(float, string)>();
        }

        private static Dictionary<string, Clip> _clips;
        public static int ClipsPlayed, ClipEvents;                       // teste
        public static readonly HashSet<string> ClipsSeen = new HashSet<string>(); // teste: clipes que tocaram
        public static string ClipLoad = "";                              // teste: resumo da carga
        /// <summary>Teste: maior diferenca (graus) entre o descanso do arquivo e o dos bindposes do jogo (ossos filhos).</summary>
        public static float RestError = -1f;
        private static readonly Quaternion[] _rest = new Quaternion[10];

        /// <summary>Clipes da mae, carregados uma vez. Vazio (pose procedural) se o arquivo falta ou nao tem os 10 ossos.</summary>
        private static Dictionary<string, Clip> Clips
        {
            get
            {
                if (_clips != null) return _clips;
                _clips = new Dictionary<string, Clip>();
                try
                {
                    var f = Path.Combine(Plugin.Dir, "anims", "boss_214_mae.anim.json");
                    if (!File.Exists(f)) { ClipLoad = "sem arquivo"; return _clips; }
                    var j = JObject.Parse(File.ReadAllText(f));
                    float fps = j.Value<float?>("fps") ?? 20f;
                    var rest = new Quaternion[10];
                    for (int i = 0; i < 10; i++)
                    {
                        var r = (JArray)j["rest"][Names[i]]["lr"];
                        _rest[i] = Norm(new Quaternion((float)r[0], (float)r[1], (float)r[2], (float)r[3]));
                        rest[i] = Quaternion.Inverse(_rest[i]);
                    }
                    foreach (var kv in (JObject)j["clips"])
                    {
                        var jc = (JObject)kv.Value;
                        var c = new Clip { Name = kv.Key, Length = (float)jc["length"], Loop = jc.Value<bool?>("loop") ?? false, Fps = fps };
                        int n = int.MaxValue;
                        for (int i = 0; i < 10; i++)
                        {
                            var lr = (JArray)jc["bones"][Names[i]]["lr"];
                            var keys = new Quaternion[lr.Count];
                            for (int k = 0; k < lr.Count; k++)
                            {
                                var q = (JArray)lr[k];
                                keys[k] = Norm(rest[i] * Norm(new Quaternion((float)q[1], (float)q[2], (float)q[3], (float)q[4])));
                            }
                            c.Keys[i] = keys;
                            n = Mathf.Min(n, keys.Length);
                        }
                        if (n < 2) continue;
                        c.Frames = n;
                        if (jc["events"] is JArray ev)
                            foreach (var e in ev.OfType<JObject>()) c.Events.Add(((float)e["t"], (string)e["name"]));
                        _clips[c.Name] = c;
                    }
                    ClipLoad = $"{_clips.Count} clipes";
                    Plugin.L.LogInfo($"[coruja] clipes da mae: {string.Join(", ", _clips.Keys)}");
                }
                catch (Exception e) { _clips.Clear(); ClipLoad = "erro: " + e.Message; Plugin.L.LogWarning("[coruja] boss_214_mae.anim.json: " + e.Message); }
                return _clips;
            }
        }

        private static Quaternion Norm(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }

        private Clip _clip;                 // tocando agora (null = pose procedural)
        private float _clipT, _clipRate = 1f;
        private bool _oneShot;              // clipe de evento: segura ate acabar, depois volta ao de base
        private readonly Quaternion[] _from = new Quaternion[10];
        private float _fadeT = 1f, _fadeDur = 0.25f;
        private float _headW;               // quanto a cabeca segue o jogador por cima do clipe
        private byte _lastMode;
        private float _rainClipAt, _featherClipAt;

        /// <summary>Clipe de base de cada modo da mae (o filhote fica na pose procedural).</summary>
        private static string BaseClip(byte mode)
        {
            switch (mode)
            {
                case 0: return "MaeMorte";
                case 2: return "MaeRasante";
                case 3: case 5: return "MaePairar";
                case 6: return "MaeGarrasMergulho";
                case Chegada: return "MaeChegada";
                default: return "MaeVoo"; // 1 voo, 4 subindo, 8 carregando
            }
        }

        /// <summary>
        /// Quanto a cabeca procura o jogador por cima do clipe: a mae esta sempre te encarando (na nevoa so os olhos
        /// aparecem); nos mergulhos um pouco menos, e na morte nada.
        /// </summary>
        private static float HeadFollow(string clip)
        {
            switch (clip)
            {
                case "MaeMorte": return 0f;
                case "MaeRasante": case "MaeGarrasMergulho": case "MaeGarrasImpacto": return 0.7f;
                default: return 0.92f;
            }
        }

        private bool PlayClip(string name, float duration = 0f, bool oneShot = true)
        {
            if (!_ok || !Clips.TryGetValue(name, out var c)) return false;
            Snapshot(oneShot ? 0.12f : 0.3f);
            _clip = c;
            _clipT = 0f;
            _clipRate = duration > 0.05f ? c.Length / duration : 1f;
            _oneShot = oneShot;
            ClipsPlayed++;
            ClipsSeen.Add(name);
            return true;
        }

        /// <summary>Guarda a pose atual: a proxima (clipe ou procedural) entra misturando a partir dela.</summary>
        private void Snapshot(float secs)
        {
            for (int i = 0; i < 10; i++) if (_b[i]) _from[i] = _b[i].localRotation;
            _fadeT = 0f;
            _fadeDur = secs;
        }

        private void UpdateClip(byte mode, bool mae, bool dead)
        {
            bool done = _clip != null && !_clip.Loop && _clipT >= _clip.Length;
            if (mae && dead)
            {
                if (_clip == null || _clip.Name != "MaeMorte") PlayClip("MaeMorte", 0f, false);
                return;
            }
            // saiu da passada do rasante: o clipe da saida (sobe em arco)
            if (mae && _lastMode == 2 && mode != 2 && mode != 0) { PlayClip("MaeRasanteSaida"); return; }
            if (_oneShot && !done) return;
            if (!mae)
            {
                if (_clip != null) { Snapshot(0.3f); _clip = null; _oneShot = false; }
                return;
            }
            string want = BaseClip(mode);
            if (_clip == null || _clip.Name != want || _oneShot) PlayClip(want, 0f, false);
            if (_clip != null && !_oneShot) _clipRate = mode == 4 ? 1.6f : mode == 8 ? 1.3f : 1f; // subindo: bate mais depressa
        }

        private void ApplyClip(float now, float dt, bool dead, byte mode)
        {
            var c = _clip;
            float prev = _clipT;
            _clipT += dt * _clipRate;
            float f = _clipT * c.Fps;
            int last = c.Frames - 1;
            if (c.Loop) { f %= last; if (f < 0f) f += last; }
            else f = Mathf.Clamp(f, 0f, last);
            int i0 = Mathf.Min((int)f, last), i1 = Mathf.Min(i0 + 1, last);
            float u = f - i0;
            for (int i = 0; i < 10; i++)
                if (_b[i]) _b[i].localRotation = _bind[i] * Quaternion.Slerp(c.Keys[i][i0], c.Keys[i][i1], u);
            _b[Body].localScale = _bodyScale;

            // a cabeca procura o jogador por cima dos clipes de voo e dos avisos
            _headW = Damp(_headW, dead ? 0f : HeadFollow(c.Name), 6f, dt);
            var head = _b[Head];
            if (head)
            {
                var fromClip = head.rotation;
                if (_headW > 0.01f && !dead)
                {
                    var beak = _b[Beak] ? _b[Beak].localRotation : Quaternion.identity;
                    HeadAim(now, dt, dead, mode);
                    head.rotation = Quaternion.Slerp(fromClip, head.rotation, _headW);
                    if (_b[Beak]) _b[Beak].localRotation = beak;
                }
                else { _headWorld = fromClip; _headInit = true; } // quando voltar a procurar, parte da cabeca do clipe
            }

            // eventos do clipe (na volta do laco tambem)
            if (c.Events.Count == 0) return;
            float L = c.Length;
            float a = c.Loop ? prev % L : prev, b = c.Loop ? _clipT % L : _clipT;
            foreach (var (t, name) in c.Events)
            {
                bool hit = c.Loop && b < a ? (t > a || t <= b) : (t > a && t <= b);
                if (hit) ClipEvent(c.Name, name);
            }
        }

        /// <summary>Mistura da pose guardada (Snapshot) para a atual em _fadeDur s.</summary>
        private void Fade(float dt)
        {
            if (_fadeT >= 1f) return;
            _fadeT = Mathf.Min(1f, _fadeT + dt / Mathf.Max(0.01f, _fadeDur));
            float k = Mathf.SmoothStep(0f, 1f, _fadeT);
            for (int i = 0; i < 10; i++)
                if (_b[i]) _b[i].localRotation = Quaternion.Slerp(_from[i], _b[i].localRotation, k);
        }

        /// <summary>Sons presos ao clipe (o resto vem dos eventos do cerebro, na folha boss_sfx).</summary>
        private void ClipEvent(string clip, string ev)
        {
            ClipEvents++;
            var at = _b[Head] ? _b[Head].position : transform.position;
            switch (ev)
            {
                case "batida": // a batida das asas gigantes na chegada: grave, ouvida de longe
                    ModSounds.PlayPitched("coruja_mae_asas", transform.position, 1f, UnityEngine.Random.Range(0.85f, 0.95f), 140f, 900f, 0.7f);
                    Blizzard.Pulse(0.25f);
                    break;
                case "pio":
                    if (clip == "MaePio") MaePio(at);
                    break;
            }
        }

        /// <summary>O pio da mae (coruja_mae_pio; sem ele, o pio do filhote bem mais grave): diz onde ela esta na nevoa.</summary>
        private static void MaePio(Vector3 at)
        {
            if (ModSounds.Get("coruja_mae_pio")) ModSounds.PlayPitched("coruja_mae_pio", at, 1f, 1f, 80f, 650f, 0.8f);
            else ModSounds.PlayPitched("coruja_pio", at, 1f, 0.55f, 60f, 600f);
        }

        /// <summary>
        /// Evento do cerebro (BossFx) -> clipe. Os avisos esticam o clipe para o golpe cair no fim do aviso; os golpes
        /// em salva (estalactites, penas) tocam o clipe uma vez so por salva.
        /// </summary>
        public static void Cue(Creature boss, int code, Vector3 b, float warn)
        {
            var p = Of(boss);
            if (!p || !p._ok) return;
            float now = Time.time;
            switch (code)
            {
                case BossFx.CorTroca: p.PlayClip("FilhoteChama"); return;
                case BossFx.CorChoro: p._cryAt = now; return;
                case BossFx.CorMae: p.PlayClip("MaeRugido"); return;
            }
            if (!IsMae(boss)) return;
            switch (code)
            {
                case BossFx.CorRasante: p.PlayClip("MaeRasanteAviso", warn > 0f ? warn : 1.1f); break;
                case BossFx.CorAlerta: p.PlayClip("MaeGarrasAviso", warn > 0f ? warn : 1f); break;
                case BossFx.CorImpacto: p.PlayClip("MaeGarrasImpacto"); break;
                case BossFx.CorRajada: p.PlayClip("MaeDecola"); break;
                case BossFx.CorGritoMae:
                {
                    // o golpe do clipe (1,4 s de 1,9) cai junto com o fim do aviso
                    float w = (warn > 0f ? warn : 1.3f) + 0.1f;
                    p.PlayClip("MaeGrito", 1.9f * w / 1.4f);
                    break;
                }
                case BossFx.CorChuva:
                    if (now < p._rainClipAt) break;
                    p._rainClipAt = now + 1f;
                    // b.x = tamanho da estalactite: 2,5 na Nevasca (clipe da chuva), menor no granizo (um pio no voo)
                    if (b.x >= 2.2f) p.PlayClip("MaeChuva", 1.4f * Mathf.Max(0.6f, warn > 0f ? warn : 1.2f) / 1.2f);
                    else p.PlayClip("MaePio");
                    break;
                case BossFx.CorPenas: p.PlayClip("MaePenasAviso", warn > 0f ? warn : 0.8f); break;
                case BossFx.CorPena:
                    if (now < p._featherClipAt) break;
                    p._featherClipAt = now + 0.4f;
                    p.PlayClip("MaePenas");
                    break;
            }
        }
    }

    /// <summary>
    /// Coruja (214) e muda como albatroz: nem o grito periodico (DelayedNoise) nem os gritos de troca de estado tocam,
    /// e os gatilhos do Animator do albatroz nao disparam (o Animator dela fica desligado; a pose e da CorujaPose).
    /// </summary>
    [HarmonyPatch]
    internal static class P_CorujaMute
    {
        [HarmonyPatch(typeof(Albatross), "MakeNoise"), HarmonyPrefix]
        private static bool Noise(Albatross __instance) => __instance.ID != 214;

        [HarmonyPatch(typeof(Albatross), "OnAnimStateChange"), HarmonyPrefix]
        private static bool State(Albatross __instance) => __instance.ID != 214;

        // morte: o albatroz toca gaivota ("Seagull_V"); a coruja da um grito de dor proprio
        private static bool _dying;

        [HarmonyPatch(typeof(Albatross), "OnDeath"), HarmonyPrefix]
        private static void DeathPre(Albatross __instance)
        {
            if (__instance.ID != 214) return;
            _dying = true;
            try
            {
                var at = BossFx.Center(__instance);
                if (CorujaPose.IsMae(__instance))
                {
                    CorujaBrain.MaeDiedAt = Time.time;
                    // a mae cai: o grito de morte dela (coruja_mae_morte), ouvido na ilha toda; sem ele, a dor do filhote grave
                    if (ModSounds.Get("coruja_mae_morte")) ModSounds.PlayPitched("coruja_mae_morte", at, 1f, 1f, 120f, 900f, 0.5f);
                    else
                    {
                        ModSounds.PlayPitched("coruja_dor", at, 1f, 0.45f, 60f, 600f, 0.5f);
                        ModSounds.PlayPitched("coruja_grito", at, 0.9f, 0.5f, 60f, 600f, 0.5f);
                    }
                    Blizzard.Duck(4f);
                }
                else ModSounds.PlayAt("coruja_dor", at, 1.3f, AudioDistance.Long);
            }
            catch { }
        }

        [HarmonyPatch(typeof(Albatross), "OnDeath"), HarmonyFinalizer]
        private static void DeathPost() => _dying = false;

        [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.PlayRandomClipAt)), HarmonyPrefix]
        private static bool Gull(string clip) => !(_dying && clip == "Seagull_V");
    }
}
