using System;
using HarmonyLib;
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
    /// 1 voo, 2 mergulho, 3 pairar, 4 subir batendo asa, 5 grito, 6 garras, 7 giro da fase 2, 8 carregando corpo (1.1.6).
    /// Descanso: pelos bindposes da malha (nao depende do que o Animator deixou). Cada osso gira em torno dos eixos da
    /// ave (direita, cima, frente) convertidos para o espaco do pai na pose de descanso.
    /// </summary>
    internal sealed class CorujaPose : MonoBehaviour
    {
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

        public Transform HeadBone => _b[Head];
        public Transform BeakBone => _b[Beak];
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
            if (p && p._ok && p._b[FootR] && p._b[FootL])
                return (p._b[FootR].position + p._b[FootL].position) * 0.5f - c.transform.up * TalonDrop;
            return BossFx.Center(c) - c.transform.up * 1.5f;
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
            Plugin.L.LogInfo($"[coruja] pose procedural ligada (bico x frente: {ang:0} graus, animator {(anim ? "desligado" : "ausente")})");
        }

        private static float Damp(float cur, float target, float rate, float dt) => Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));

        private byte Mode()
        {
            try { return _alb ? _alb._animState.Value : (byte)1; } catch { return 1; }
        }

        private void LateUpdate()
        {
            if (!_ok || !_c) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float now = Time.time;
            bool dead = _c.IsDead;
            byte mode = dead ? (byte)0 : Mode();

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

            float r = mode == 6 || mode == 2 ? 9f : 5f; // entra no mergulho mais depressa
            _hz = Damp(_hz, hz, 4f, dt);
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

            Look = 180f;
            HeadAim(now, dt, dead, mode);
            Rot(Beak, Q(_right[Beak], _beak));

            float step = Quaternion.Angle(_lastWing, _b[WingR].localRotation);
            _lastWing = _b[WingR].localRotation;
            if (Frames > 2 && step < 45f) MaxWingStep = Mathf.Max(MaxWingStep, step);
            Frames++;

            Sounds(now, mode, dead);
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
                float bd = 70f * 70f;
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

            // limite: 75 graus de giro, 45 de inclinacao, medidos na raiz
            var local = Quaternion.Inverse(root) * dir;
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
            float flat = new Vector2(local.x, local.z).magnitude;
            float pitch = Mathf.Clamp(Mathf.Atan2(local.y, flat) * Mathf.Rad2Deg, -45f, 45f);
            var clamped = root * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);
            var upRef = Vector3.Slerp(transform.up, Vector3.up, 0.75f);
            var want = Quaternion.LookRotation(clamped, upRef) * _headRel;
            if (!_headInit) { _headWorld = want; _headInit = true; }
            _headWorld = Quaternion.Slerp(_headWorld, want, 1f - Mathf.Exp(-rate * dt));
            head.rotation = _headWorld;
            if (tgt) Look = Vector3.Angle(_headWorld * Quaternion.Inverse(_headRel) * Vector3.forward, tgt.position + Vector3.up * 1.2f - hp);
            if (tgt && Locked) MinLockLook = Mathf.Min(MinLockLook, Look);
        }

        /// <summary>Chamado parado (pio grave) por timer proprio e asas macias quando bate forte (laco da nevasca usa isto).</summary>
        private void Sounds(float now, byte mode, bool dead)
        {
            if (dead) return;
            var at = _b[Head] ? _b[Head].position : transform.position;
            if (now >= _nextHoot && (mode == 1 || mode == 3 || mode == 4))
            {
                // na nevasca ela some na neblina: pia mais vezes (e o que diz onde ela esta)
                _nextHoot = now + (Blizzard.Active ? UnityEngine.Random.Range(4f, 7f) : UnityEngine.Random.Range(6f, 11f));
                Hoots++;
                ModSounds.PlayAt("coruja_pio", at, 1.1f, AudioDistance.Long);
            }
            // passou perto do jogador local: o ar das asas
            var me = Player.LocalPlayer;
            if (me && me.Transform && now >= _nextPass && _speed > 9f && (me.Transform.position - transform.position).sqrMagnitude < 18f * 18f)
            {
                _nextPass = now + 2.5f;
                ModSounds.PlayAt("coruja_asas", transform.position, 0.8f, AudioDistance.Medium);
            }
            if ((mode == 3 || mode == 4 || mode == 5 || mode == 8) && now >= _nextFlapSound && _amp > 25f)
            {
                _nextFlapSound = now + (mode == 8 ? 0.8f : 1.1f);
                ModSounds.PlayAt("coruja_asas", transform.position, 0.55f, AudioDistance.Medium);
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
            try { ModSounds.PlayAt("coruja_dor", __instance.transform.position, 1.3f, AudioDistance.Long); } catch { }
        }

        [HarmonyPatch(typeof(Albatross), "OnDeath"), HarmonyFinalizer]
        private static void DeathPost() => _dying = false;

        [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.PlayRandomClipAt)), HarmonyPrefix]
        private static bool Gull(string clip) => !(_dying && clip == "Seagull_V");
    }
}
