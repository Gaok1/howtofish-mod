using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// O servidor move o corpo articulado e varre a boca. A costa muda o nado,
    /// sem interromper o movimento nem reposicionar o espectro.
    /// </summary>
    internal sealed partial class MegalodonBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta megalodon)
        public static int Lunges, Landings, Bites, Grabs, Roars, Summons, Phase2, Hits, Returns;
        public static float CircleTime;
        public static int Crossings, CrossingHits, Sweeps, SweepHits, Volleys, FangHits;
        public static Vector3 LastWarn;
        /// <summary>Teste: forca o proximo ataque ("emboscada", "corte", "cauda", "dentes", "bote", "mordida", "rugido").</summary>
        public static string Force;

        private Creature _boss;
        private Rigidbody _rig;
        private JamantaPose _pose;
        private bool _phase2, _changing, _busy, _spawnChecked;
        private float _circleUntil, _lungeReady, _biteReady, _roarReady, _recoverUntil;
        private float _lastAttack, _dbg, _unsafeTime, _probeTime, _ambushReady;
        private float _crossReady, _tailReady, _fangReady;
        private string _previous;
        private Player _tracked;
        private Vector3 _sample, _pace;
        private float _sampleTime;
        private float _turn, _landMix, _sprintUntil, _nextSprint;
        public enum Swim { Sea, Land, Dive, Breach, Cross, Tail, Fangs, Pursuit, Leap, Recover, Roar, Fury }
        public Swim State { get; private set; }
        public int Ambushes, Snaps, AmbushHits;
        public float LandTime, SeaTime;
        private bool Attacking => State == Swim.Dive || State == Swim.Breach || State == Swim.Cross || State == Swim.Pursuit || State == Swim.Leap;
        private Vector3 _probe;
        public static int Unstuck;
        private int _orbit = 1;
        private Player _target;
        private float _retarget;
        private Vector3 _heading = Vector3.forward;
        private readonly List<Creature> _summons = new List<Creature>();
        private System.Random _rng;
        private Coroutine _action;

        // numeros da secao 5
        private const float OrbitRadius = 22f, OrbitDepth = 3.65f, OrbitSpeed = 13.5f;
        private const float LungeRadius = 8f, BiteLen = 30f, BiteSpeed = 26f;
        private const int LungeDmg = 60, BiteDmg = 35, DragDmg = 8;
        private const float Flight = 1.85f, JumpReach = 27f;
        private const float LungeRange = 51f, BiteRange = 42f, RoarRange = 80f;

        /// <summary>O cerebro esta movendo o corpo: a IA do tubarao espera.</summary>
        public bool Controls => isActiveAndEnabled;
        /// <summary>No meio de um ataque ou da troca de fase.</summary>
        public bool Busy => _busy || _changing;

        private float _iceReady;
        public bool TryFreezeWindow()
        {
            if (Busy || Time.time < _iceReady) return false;
            _iceReady = Time.time + 9f;
            return true;
        }

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 225 || !c.IsServerInitialized) return;
            if (!c.GetComponent<MegalodonBrain>()) c.gameObject.AddComponent<MegalodonBrain>();
        }

        private void Start()
        {
            Lunges = Landings = Bites = Grabs = Roars = Summons = Phase2 = Hits = Returns = Unstuck = 0;
            CircleTime = 0f;
            Crossings = CrossingHits = Sweeps = SweepHits = Volleys = FangHits = 0;
            Force = null;
            _boss = GetComponent<Creature>();
            _rig = _boss.Rig;
            _pose = GetComponent<JamantaPose>() ?? gameObject.AddComponent<JamantaPose>();
            _rng = new System.Random(Environment.TickCount);
            _orbit = _rng.Next(2) == 0 ? 1 : -1;
            float now = Time.time;
            _circleUntil = now + 5f;
            _lungeReady = now + 4f;
            _biteReady = now + 4f;
            _ambushReady = now + 3f;
            _nextSprint = now + 2.6f;
            _roarReady = now + 18f;
            _lastAttack = now;
            if (_rig)
            {
                var f = _rig.transform.forward; f.y = 0f;
                if (f.sqrMagnitude > 1e-4f) _heading = f.normalized;
            }
            try
            {
                // sem isto o Fish.UpdateMovement chama InitializeMovement em todo tick embaixo d'agua (o "debater" de hoje)
                R.Set(typeof(Fish), _boss, "_jumpOnWater", false);
            }
            catch (Exception e) { Plugin.L.LogWarning("[megalodon] ajustes: " + e.Message); }
            _pose.Stop();
            Plugin.L.LogInfo($"[megalodon] cerebro ligado (servidor); nariz a {BossFx.NoseDist(_boss):0.0} m do centro");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);
        private float Rage => _phase2 ? 1.3f : 1f;   // velocidades
        private float Haste => _phase2 ? 0.7f : 1f;  // tempos e recargas
        private static float Water => WaterManager.WaterHeight;
        private Vector3 C => BossFx.Center(_boss);
        private bool Gone => !_boss || _boss.IsDead;
        /// <summary>Congelado ou sem fisica: nao escreve velocidade neste quadro.</summary>
        private bool Stuck => !_rig || _rig.isKinematic || WeaponPowers.IsFrozen(_boss);

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { if (_pose) _pose.Stop(); Destroy(this); return; }
            if (!_boss.IsServerInitialized || !_rig) return;
            float now = Time.time;

            Track(_target, now);
            if (!Stuck && State != Swim.Tail) SwimCycle();
            if (!_phase2 && !_changing && _boss.Hp <= MaxHp * 0.5f)
            {
                if (_action != null) StopCoroutine(_action);
                _busy = false;
                _action = StartCoroutine(Fury());
                return;
            }
            if (_busy || _changing) return;

            var players = Alive();
            if (players.Count == 0) return;
            if (!_target || !_target.Transform || _target.Dying.IsDead || now >= _retarget)
            {
                _target = players.OrderBy(p => (p.Transform.position - C).sqrMagnitude).First();
                _retarget = now + 5f;
            }

            if (Stuck) { _probeTime = now; _probe = C; return; }
            if (!_spawnChecked)
            {
                _spawnChecked = true;
                _probe = C;
                _probeTime = now;
                if (!Deep(C) || !Passage(C, _heading, 11f, OrbitDepth) || !Passage(C, -_heading, 18f, OrbitDepth))
                    ReturnToSea(false);
                if (!_phase2 && Deep(C))
                {
                    _action = StartCoroutine(Run(Surface()));
                    return;
                }
            }
            // Só uma fuga vertical anormal justifica resgate. A plataforma rasa é atravessável.
            _unsafeTime = C.y > Water + 15f || C.y < Water - 32f ? _unsafeTime + Time.fixedDeltaTime : 0f;
            if (_unsafeTime > .85f)
            {
                _unsafeTime = 0f;
                if (ReturnToSea(true)) return;
            }

            Circle(now);
            if (Plugin.DevMode.Value && now >= _dbg)
            {
                _dbg = now + 1f;
                var c = C;
                Plugin.L.LogInfo($"[megalodon] cerco: a {Flat(c - _target.Transform.position).magnitude:0} m do alvo, fundo {Water - c.y:0.0} m, chao embaixo {Seabed(c):0.0}, " +
                                 $"vel {_rig.linearVelocity.magnitude:0.0}, caminho livre {LaneClear()}, forcado '{Force}', eu {c}, alvo {_target.Transform.position}, Island.IslandPos {Island.IslandPos}, ilha do mod {BossFx.IslandCenter(c)}");
            }
            if (now < _circleUntil || now < _recoverUntil) return;

            bool forced = !string.IsNullOrEmpty(Force);
            string pick = Choose(now, Flat(C - _target.Transform.position).magnitude);
            if (pick == null) { _circleUntil = now + 0.5f; return; }
            _lastAttack = now;
            _previous = pick;
            switch (pick)
            {
                case "emboscada":
                    _ambushReady = now + 5.8f * Haste;
                    _action = StartCoroutine(Run(Ambush(_target)));
                    break;
                case "cauda":
                    _tailReady = now + 8f * Haste;
                    _action = StartCoroutine(Run(TailSweep(_target)));
                    break;
                case "dentes":
                    _fangReady = now + 9.5f * Haste;
                    _action = StartCoroutine(Run(FangVolley(_target)));
                    break;
                case "corte":
                    _crossReady = now + 6.3f * Haste;
                    _action = StartCoroutine(Run(Crosscut(_target)));
                    break;
                case "bote": _lungeReady = now + 8f * Haste; _action = StartCoroutine(Run(Lunge(forced))); break;
                case "mordida": _biteReady = now + 8f * Haste; _action = StartCoroutine(Run(Bite())); break;
                case "rugido": _roarReady = now + 25f * Haste; _action = StartCoroutine(Run(Roar())); break;
            }
        }

        /// <summary>So ataca de perto: de longe ele continua vindo (o Cerco aproxima). 'dist' = distancia no plano ate o alvo.</summary>
        private string Choose(float now, float dist)
        {
            if (!string.IsNullOrEmpty(Force))
            {
                if (Force == "cerco") return null;
                if (dist > (Force == "rugido" ? RoarRange : Force == "bote" ? LungeRange : BiteRange)) return null; // espera chegar
                if (Force == "mordida" && !LaneClear()) return null;
                var f = Force; Force = null; return f;
            }
            _summons.RemoveAll(s => !s || s.IsDead);
            var opts = new List<(string name, int w)>();
            bool onLand = MegalodonBody.Floor(_target.Transform.position) > Water + .08f;
            // No raso também pode atravessar a praia. Evita que ficar na beira
            // da água elimine todos os golpes rápidos da rotação.
            bool coast = onLand || (!Deep(_target.Transform.position) && _target.Transform.position.y >= Water - 1.5f);
            if (coast && now >= _ambushReady && dist <= BiteRange) opts.Add(("emboscada", 5));
            if (coast && now >= _crossReady && dist <= 36f) opts.Add(("corte", _pace.magnitude > 4f ? 7 : 4));
            if (now >= _tailReady && dist <= 21f && _target.Transform.position.y >= Water - 2f)
                opts.Add(("cauda", dist <= 14f ? 10 : 5));
            if (now >= _fangReady && dist >= 15f && dist <= 43f)
                opts.Add(("dentes", dist > 24f ? 7 : 4));
            bool starved = now - _lastAttack > 10f && dist <= 90f;
            if (now >= _lungeReady && (dist <= LungeRange || starved)) opts.Add(("bote", dist > 30f ? 6 : 3));
            if (!onLand && now >= _biteReady && dist <= BiteRange && LaneClear()) opts.Add(("mordida", 5));
            if (Deep(C) && now >= _roarReady && dist <= RoarRange && _summons.Count < 3) opts.Add(("rugido", 2));
            if (opts.Count > 1) opts.RemoveAll(o => o.name == _previous);
            if (opts.Count == 0) return null;
            int total = opts.Sum(o => o.w), r = _rng.Next(total);
            foreach (var o in opts) { if (r < o.w) return o.name; r -= o.w; }
            return opts[0].name;
        }

        private IEnumerator Run(IEnumerator attack)
        {
            _busy = true;
            while (true)
            {
                object cur;
                try
                {
                    if (!attack.MoveNext()) break;
                    cur = attack.Current;
                }
                catch (Exception e) { Plugin.L.LogWarning("[megalodon] ataque: " + e); break; }
                yield return cur;
            }
            _busy = false;
            _action = null;
            if (!Gone) StartCircle();
        }

        // A sonda vertical também detecta a plataforma de uma face quando o corpo está por baixo.
        private bool Deep(Vector3 p, float depth = OrbitDepth) => Seabed(p) < Water - depth - 3.2f;

        private bool Passage(Vector3 origin, Vector3 dir, float distance, float depth)
        {
            if (dir.sqrMagnitude < .001f) return false;
            origin.y = Water - depth;
            if (Physics.SphereCast(origin, 3.05f, dir, out _, distance, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                return false;
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance / 4f));
            for (int i = 1; i <= steps; i++)
                if (!Deep(origin + dir * (distance * i / steps), depth)) return false;
            return true;
        }

        // Procura um trecho livre para o nariz E a cauda. Nunca teleporta para um raio fixo às cegas.
        private bool ReturnToSea(bool recovery)
        {
            if (Stuck) return false;
            var from = C;
            var center = BossFx.IslandCenter(from);
            var away = Flat(from - center);
            if (away.sqrMagnitude < 4f && _target && _target.Transform)
                away = Flat(_target.Transform.position - center);
            if (away.sqrMagnitude < 1f) away = _heading;
            away.Normalize();
            float start = Mathf.Max(44f, Flat(from - center).magnitude + 4f);
            for (int ring = 0; ring < 5; ring++)
            for (int k = 0; k < 9; k++)
            {
                float angle = (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2) * 16f;
                var radial = Quaternion.AngleAxis(angle, Vector3.up) * away;
                var pos = center + radial * (start + ring * 8f);
                pos.y = Water - OrbitDepth;
                var dir = Vector3.Cross(Vector3.up, radial) * _orbit;
                if (!Deep(pos) || !Passage(pos, dir, 12f, OrbitDepth) || !Passage(pos, -dir, 19f, OrbitDepth)) continue;
                if (Physics.CheckCapsule(pos - dir * 17f, pos + dir * 9f, 3.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) continue;
                var rot = Quaternion.LookRotation(dir, Vector3.up);
                var root = pos - rot * _rig.centerOfMass;
                var delta = rot * Quaternion.Inverse(_rig.rotation);
                var old = _rig.position;
                var hinges = _boss.RigidbodySync.ExtraHinges;
                // Guardar a pose relativa antes de mover o pai evita esticar a junta no primeiro tick.
                var tail = hinges != null && hinges.Length > 0 ? hinges[0] : null;
                var tailPos = tail ? root + delta * (tail.position - old) : root;
                var tailRot = tail ? delta * tail.rotation : rot;
                _boss.RigidbodySync.TeleportToPosRot(root, rot);
                _rig.linearVelocity = dir * OrbitSpeed;
                _rig.angularVelocity = Vector3.zero;
                if (tail && !tail.isKinematic)
                {
                    tail.position = tailPos;
                    tail.rotation = tailRot;
                    tail.linearVelocity = _rig.linearVelocity;
                    tail.angularVelocity = Vector3.zero;
                }
                _heading = dir;
                _probe = pos;
                _probeTime = Time.time;
                _turn = 0f;
                _unsafeTime = 0f;
                if (recovery) Unstuck++;
                else Returns++;
                BossFx.Send(_boss, BossFx.MegRetorno, from, new Vector3(pos.x, Water + .1f, pos.z));
                Plugin.L.LogInfo($"[megalodon] retorno ao mar de {from} para {pos}, recuperação={recovery}");
                return true;
            }
            return false;
        }

        private void StartCircle()
        {
            _probe = C; _probeTime = Time.time;
            float lo = 1.45f * Haste, hi = 2.75f * Haste;
            float dur = lo + (float)_rng.NextDouble() * (hi - lo);
            _circleUntil = Time.time + dur;
            if (_rng.Next(3) == 0) _orbit = -_orbit;
            State = Swim.Recover;
            _nextSprint = Time.time + .6f;
            if (!Gone) _pose.Stop();
            // Furia: duas barbatanas falsas rodeiam o mesmo alvo
            if (_phase2 && _target && _target.Transform)
                BossFx.Send(_boss, BossFx.MegIscas, _target.Transform.position, new Vector3(dur + 1f, 0f, _rng.Next(1000)));
        }

        // ------------------------------------------------------------------ ajuda

        // so quem esta perto: no mundo aberto ha jogador vivo em outra ilha
        private List<Player> Alive() => BossFx.NearbyAlive(transform.position);

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Altura do fundo (ou da terra) num ponto; muito negativo onde nao ha chao (mar aberto).</summary>
        private static float Seabed(Vector3 p)
        {
            try
            {
                if (Physics.Raycast(new Vector3(p.x, Water + 40f, p.z), Vector3.down, out var h, 120f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    return h.point.y;
            }
            catch { }
            return -999f;
        }

        /// <summary>
        /// A investida da mordida precisa de agua funda ate o alvo: contra quem esta na praia ele encalhava no raso depois
        /// de 5 m. As ilhas tem uma plataforma rasa em volta (2,5 m de fundo na do Cemiterio, ate uns 35 m da costa), entao
        /// a Mordida e o ataque de mar aberto (barco ou nadador longe da ilha); perto da ilha ele usa o Bote.
        /// </summary>
        private bool LaneClear()
        {
            if (!_target || !_target.Transform) return false;
            var c = C;
            var to = Flat(_target.Transform.position - c);
            float d = to.magnitude;
            if (d < 1f) return false;
            return Passage(c, to / d, BiteLen + MegalodonBody.Reach(_boss) + 3f, Mathf.Max(OrbitDepth, Water - _target.Transform.position.y));
        }

        /// <summary>Segura a profundidade: velocidade vertical para chegar em 'y'.</summary>
        private float Dive(float y, float gain = 2f, float max = 6f) => Mathf.Clamp((y - C.y) * gain, -max, max);

        /// <summary>Vira o corpo para 'heading' (no plano) com a atitude do clipe que estiver tocando.</summary>
        private void Orient(Vector3 heading, float gain = 6f)
        {
            heading.y = 0f;
            if (heading.sqrMagnitude < 1e-4f) return;
            var (pitch, roll, yaw) = _pose ? _pose.RootNow : (0f, 0f, 0f);
            if (State == Swim.Land || State == Swim.Sea || State == Swim.Recover)
            {
                // A cabeça aponta para a presa. Correções de profundidade e
                // batidas de cauda não devem fazer o focinho cabecear.
                pitch = 0f;
                roll = Mathf.Clamp(_turn * 4f, -8f, 8f);
            }
            Aim(heading, pitch, roll, gain, yaw);
        }

        private void Aim(Vector3 heading, float pitch, float roll, float gain, float yaw = 0f)
        {
            float sway = Attacking ? _pose.Bob * .65f : 0f;
            var target = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(-pitch, sway, -roll);
            var spin = DazedUtils.GetAngularVelocityToTarget(_rig.rotation, target) * gain;
            _rig.angularVelocity = Vector3.ClampMagnitude(spin + Vector3.up * (yaw * Mathf.Deg2Rad), 5.6f);
        }

        private void Turn(Vector3 desired, float radPerSec)
        {
            desired.y = 0f;
            if (desired.sqrMagnitude < 1e-4f) return;
            float dt = Time.fixedDeltaTime;
            float angle = Vector3.SignedAngle(_heading, desired, Vector3.up) * Mathf.Deg2Rad;
            float rate = Mathf.Clamp(angle * 5f, -radPerSec, radPerSec);
            _turn = Mathf.MoveTowards(_turn, rate, 14f * dt);
            _heading = Quaternion.AngleAxis(_turn * dt * Mathf.Rad2Deg, Vector3.up) * _heading;
            _heading.Normalize();
        }

        // A fase da cauda continua nos ataques e nas trocas de meio. A junta física
        // é replicada pelo RigidbodySync, como as asas da Jamanta.
        private void SwimCycle()
        {
            float speed = _rig.linearVelocity.magnitude;
            float effort = Mathf.InverseLerp(4f, 30f, speed);
            float hz = Mathf.Lerp(.66f, 1.65f, effort) + .12f * _landMix;
            float swing = Mathf.Lerp(12f, 28f, effort) + 4f * _landMix;
            _pose.Drive(hz, swing, Mathf.Clamp(-_turn * 5f, -10f, 10f), 0f);
        }

        private void Hit(Player p, int baseDmg, byte type, Vector3 push)
        {
            try
            {
                Server.Instance.HitPlayer(p, BossManager.GetBossDamage(baseDmg), push, p.Transform.position, type);
                if (push.sqrMagnitude > 0.01f) BossFx.Push(_boss, p, push);
                Hits++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[megalodon] dano: " + e.Message); }
        }

        private static void PushBoat(Vector3 at, float force, float radius)
        {
            try
            {
                var boat = BoatManager.Boat;
                var rig = boat ? boat.HiddenPhysicsRig : null;
                if (!rig) return;
                var d = rig.worldCenterOfMass - at;
                if (d.magnitude > radius) return;
                d.y = 0.3f;
                rig.AddForceAtPosition(d.normalized * force, at, ForceMode.Impulse);
            }
            catch { }
        }

        // ------------------------------------------------------------------ Cerco

        private void Circle(float now)
        {
            if (!_target || !_target.Transform) return;
            CircleTime += Time.fixedDeltaTime;
            var c = C;
            var outw = Flat(c - _target.Transform.position);
            float dist = outw.magnitude;
            var outN = dist > 0.1f ? outw / dist : -_heading;
            var tangent = Vector3.Cross(Vector3.up, outN) * _orbit;
            float floor = MegalodonBody.Floor(c);
            bool land = floor > Water + (State == Swim.Land ? .04f : .14f);
            State = land ? Swim.Land : Swim.Sea;
            if (land) LandTime += Time.fixedDeltaTime;
            else SeaTime += Time.fixedDeltaTime;
            _landMix = Mathf.MoveTowards(_landMix, land ? 1f : 0f, Time.fixedDeltaTime * 3.5f);

            if (now >= _nextSprint)
            {
                _sprintUntil = now + .87f;
                _nextSprint = now + 2.2f + (float)_rng.NextDouble();
            }
            bool pursuing = now < _sprintUntil || dist > OrbitRadius * 1.55f;
            float radius = pursuing ? 12f : OrbitRadius;
            float radial = Mathf.Clamp((radius - dist) / 8f, -1.8f, 1f);
            var desired = (tangent + outN * radial).normalized;
            if (dist > 34f) desired = -outN;
            bool recovering = now < _recoverUntil;
            float speed = (pursuing ? 23f : OrbitSpeed) * Rage;
            if (recovering) speed *= .76f;
            // Deslocamento real, não o módulo da velocidade (a junta pode vibrar contra o cais).
            if (now - _probeTime > 1.65f)
            {
                bool stalled = Flat(c - _probe).sqrMagnitude < 6.25f;
                _probe = c;
                _probeTime = now;
                if (stalled && ReturnToSea(true)) return;
            }
            Turn(desired, recovering ? 1.45f : 2.65f);
            speed *= Mathf.Lerp(1f, .78f, Mathf.Abs(_turn) / 2.65f);
            var v = _heading * speed;
            // A areia fica cerca de 1,35 m acima da água. A linha da dorsal
            // muda pouco ao cruzar a praia e ignora caixas e vigas no piso.
            float y = Mathf.Lerp(Water-OrbitDepth,Mathf.Min(floor,Water+1.72f)-4.84f,_landMix);
            v.y = Dive(y, 3.6f, 6.5f);
            _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, v, 1f - Mathf.Exp(-8f * Time.fixedDeltaTime));
            Orient(_heading, 9f);
        }

        // A velocidade do Movement é relativa ao barco e nem sempre está disponível
        // para clientes remotos. Amostrar o deslocamento no servidor inclui o barco.
        private void Track(Player p, float now)
        {
            if (!p || !p.Transform || p.Dying.IsDead) { _tracked = null; _pace = Vector3.zero; return; }
            var pos = p.Transform.position;
            float dt = now - _sampleTime;
            if (_tracked != p || dt > .35f) _pace = Vector3.zero;
            else
            {
                if (dt < .10f) return;
                var v = Flat(pos - _sample) / dt;
                _pace = v.magnitude > 32f ? Vector3.zero : Vector3.Lerp(_pace, v, .68f);
            }
            _tracked = p;
            _sample = pos;
            _sampleTime = now;
        }

        private Vector3 Intercept(Player p, float seconds, float limit)
        {
            var pace = _tracked == p ? _pace : Vector3.zero;
            return p.Transform.position + Vector3.ClampMagnitude(pace * seconds, limit);
        }

        // Depois do rosnado a boca segue um arco fixo. Inverter a corrida ou
        // cortar de lado ainda funciona, manter a mesma direção é arriscado.
        private IEnumerator Ambush(Player target)
        {
            if (!target || !target.Transform) yield break;
            float warn = Mathf.Max((_phase2 ? .78f : .96f) + .32f * (float)_rng.NextDouble(),
                Flat(target.Transform.position - C).magnitude / 27f);
            var point = Intercept(target, warn + .19f, 12f);
            point.y = MegalodonBody.Floor(point);
            var dir = Flat(point - C);
            dir = dir.sqrMagnitude > .25f ? dir.normalized : _heading;
            LastWarn = point;
            Ambushes++;
            State = Swim.Dive;
            _pose.Stop();
            BossFx.Send(_boss, BossFx.MegHunt, C, new Vector3(dir.x, warn, dir.z));
            var up = Vector3.up;
            var tilt = Quaternion.LookRotation(dir) * Quaternion.Euler(-53f, 0, 0);
            var strike = point + up * .9f - tilt * (MegalodonBody.JawCenter - _rig.centerOfMass);
            var launch = strike - dir * 4.2f - up * 5.6f;
            var start = C;
            var lead = Vector3.ClampMagnitude(_rig.linearVelocity, 23f) * (warn / 3f) - up * 3.5f;
            var windup = launch - (dir * 17.5f + up * 23.333f) * (warn / 3f);
            for (float t = 0f; t < warn && !Gone; t += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    float u = Mathf.Clamp01((t + Time.fixedDeltaTime) / warn);
                    float v = 1f - u;
                    var path = v * v * v * start + 3f * v * v * u * (start + lead)
                        + 3f * v * u * u * windup + u * u * u * launch;
                    Follow(path, 35f);
                    Turn(dir, 4.7f);
                    Aim(_heading, Mathf.Lerp(-19f, 53f, Mathf.SmoothStep(0f, 1f, (u - .37f) / .56f)), _turn * 3f, 12f);
                }
                yield return new WaitForFixedUpdate();
            }
            if (Gone || Stuck) yield break;
            State = Swim.Breach;
            var hit = new HashSet<Player>();
            var last = BossFx.Mouth(_boss);
            bool snapped = false;
            for (float t = 0f; t < 1.42f && !Gone; t += Time.fixedDeltaTime)
            {
                if (Stuck) yield break;
                float e = t + Time.fixedDeltaTime - .24f;
                // Tangente oblíqua na saída, arco sobre a vítima e mergulho adiante.
                float fall = Mathf.Max(0f, e);
                var path = strike + dir * (17.5f * e) + up * (23.333f * e - 21f * fall * fall);
                Follow(path, 37f);
                Turn(dir, 3f);
                Aim(_heading, Mathf.Atan2(23.333f - 42f * fall, 17.5f) * Mathf.Rad2Deg, 13f * fall * _orbit, 13f);
                var mouth = BossFx.Mouth(_boss);
                if (t <= .36f)
                {
                    foreach (var p in Alive())
                    {
                        if (mouth.y < point.y - .8f || hit.Contains(p) || !MegalodonBody.Bites(last, mouth, _rig.rotation, p.Transform.position + up * .9f)) continue;
                        hit.Add(p);
                        AmbushHits++;
                        Hit(p, LungeDmg, 3, dir * 9f + up * 8f);
                    }
                    if (!snapped && t >= .25f)
                    {
                        snapped = true;
                        Snaps++;
                        BossFx.Send(_boss, BossFx.MegSnap, mouth, Vector3.zero);
                    }
                }
                last = mouth;
                yield return new WaitForFixedUpdate();
            }
            _recoverUntil = Time.time + (hit.Count == 0 ? 1.6f : .75f);
        }

        private void Follow(Vector3 path, float limit)
        {
            _rig.linearVelocity = Vector3.ClampMagnitude((path - C) / Time.fixedDeltaTime, limit);
        }

        // A aparição encara a presa antes de submergir. O primeiro bote mantém seu aviso próprio.
        private IEnumerator Surface()
        {
            State = Swim.Roar;
            BossFx.Send(_boss, BossFx.MegDespertar, C, Vector3.zero);
            _pose.Play("Despertar");
            for (float t = 0f; t < 2.05f && !Gone; t += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    if (_target && _target.Transform) Turn(_target.Transform.position - C, 3.3f);
                    var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, .26f);
                    v.y = Dive(Water + Mathf.Lerp(.25f, -OrbitDepth, Mathf.SmoothStep(0f, 1f, (t - 1.32f)/.73f)), 5.5f, 7.6f);
                    _rig.linearVelocity = v;
                    Orient(_heading, 7f);
                }
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ Bote

        private IEnumerator Lunge(bool forced)
        {
            int jumps = _phase2 && (forced || _rng.Next(2) == 0) ? 2 : 1;
            for (int j = 0; j < jumps && !Gone; j++)
            {
                var players = Alive();
                if (players.Count == 0) yield break;
                var t = _target && _target.Transform && !_target.Dying.IsDead ? _target : players[_rng.Next(players.Count)];
                var point = C + Vector3.ClampMagnitude(Flat(t.Transform.position - C), 49f);
                point.y = t.Transform.position.y;
                float warn = j == 0 ? 1.3f : 0.9f;
                State = Swim.Leap;
                Lunges++;
                LastWarn = point;
                Plugin.L.LogInfo($"[megalodon] Bote ({j + 1}/{jumps}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.MegBoteAviso, C, new Vector3(0f, warn, 0f));
                _pose.Play("BoteAviso", warn);

                var approach = Flat(point - C);
                var aim = approach.sqrMagnitude > 1f ? approach.normalized : _heading;
                var under = C + aim * Mathf.Clamp(approach.magnitude - 12f, 0f, 17f);
                under.y = Water - 5.5f;
                for (float e = 0f; e < warn && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        var to = under - C;
                        var velocity = Vector3.ClampMagnitude(to / Mathf.Max(.22f, warn - e), 26f);
                        _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, velocity, 1f - Mathf.Exp(-9f * Time.fixedDeltaTime));
                        Turn(aim, 4f);
                        Orient(_heading);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // A última leitura é na decolagem. A partir daqui nem o barco
                // nem uma inversão de corrida podem desviar a trajetória.
                if (t && t.Transform && !t.Dying.IsDead) point = Intercept(t, Flight * .92f, 22f);
                var start = C;
                var travel = Vector3.ClampMagnitude(Flat(point - start), Flight * JumpReach);
                if (travel.sqrMagnitude > .5f) _heading = travel.normalized;
                var end = start + travel;
                end.y = MegalodonBody.Floor(end) + 2.3f;
                _pose.Play("Bote", Flight * .56f);
                for (float e = 0f; e < Flight && !Gone; e += Time.fixedDeltaTime)
                {
                    if (Stuck) yield break;
                    float u = Mathf.Clamp01((e + Time.fixedDeltaTime) / Flight);
                    if (u > .56f && _pose.Current != "BoteQueda") _pose.Play("BoteQueda");
                    Follow(Vector3.Lerp(start, end, u) + Vector3.up * (48f * u * (1f - u)), 45f);
                    Orient(_heading, 6f);
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // queda: explosao propria (area + empurrao + barco), como o mergulho da Jamanta
                var at = C;
                at.y = MegalodonBody.Floor(at);
                Landings++;
                Plugin.L.LogInfo($"[megalodon] queda do bote em {at}");
                BossFx.Send(_boss, BossFx.MegBoteQueda, at, Vector3.zero);
                int hits = 0;
                foreach (var p in Alive())
                {
                    var d = p.Transform.position - at;
                    if (Mathf.Abs(d.y) > 6f) continue;
                    d.y = 0f;
                    if (d.magnitude > LungeRadius) continue;
                    Hit(p, LungeDmg, 1, (d.sqrMagnitude > 0.01f ? d.normalized * 15f : Vector3.zero) + Vector3.up * 5f);
                    hits++;
                }
                if (hits > 0) Plugin.L.LogInfo($"[megalodon] bote acertou {hits}");
                PushBoat(at, 14000f, 13f);

                // Desliza depois do impacto e afunda sem perder a velocidade horizontal.
                bool counter = !forced && _phase2 && hits == 0 && jumps == 1 && Time.time >= _tailReady
                    && t && t.Transform && !t.Dying.IsDead && Flat(t.Transform.position - C).magnitude < 16f;
                float rest = counter ? .32f : j + 1 < jumps ? .62f : 1.15f;
                State = Swim.Recover;
                _pose.Stop();
                for (float e = 0f; e < rest && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        float u = e / rest;
                        float surface = MegalodonBody.Floor(C);
                        var v = _heading * Mathf.Lerp(7f, 15f, u);
                        v.y = Dive(surface + Mathf.Lerp(1.2f, -OrbitDepth, Mathf.SmoothStep(0f, 1f, u)), 6f, 12f);
                        _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, v, .24f);
                        Orient(_heading, 6f);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (counter && !Gone && t && t.Transform && !t.Dying.IsDead)
                {
                    _tailReady = Time.time + 8f * Haste;
                    _previous = "cauda";
                    yield return TailSweep(t);
                }
            }
        }

        // ------------------------------------------------------------------ Mordida que arrasta

        private IEnumerator Bite()
        {
            int passes = _phase2 ? 2 : 1;
            for (int k = 0; k < passes && !Gone; k++)
            {
                var players = Alive();
                if (players.Count == 0) yield break;
                var t = _target && _target.Transform && !_target.Dying.IsDead ? _target : players[0];
                float warn = k == 0 ? 0.9f : 0.6f;
                var dir = Flat(t.Transform.position - C);
                if (dir.sqrMagnitude < 1f) dir = _heading;
                dir.Normalize();
                if (!Passage(C, dir, BiteLen + MegalodonBody.Reach(_boss) + 3f, Mathf.Max(OrbitDepth, Water - t.Transform.position.y))) yield break;
                float biteY = Mathf.Clamp(t.Transform.position.y + 1.25f, Water - 25f, Water - .6f);
                State = Swim.Pursuit;
                Bites++;
                LastWarn = BossFx.Ground(C + dir * 10f);
                Plugin.L.LogInfo($"[megalodon] Mordida ({k + 1}/{passes}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.MegMordidaAviso, C + dir * MegalodonBody.Reach(_boss), new Vector3(dir.x * BiteLen, warn, dir.z * BiteLen));
                _pose.Play("MordidaAviso", warn);

                // vem a superficie e vira para o alvo (enrola a cauda)
                for (float e = 0f; e < warn && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        Turn(dir, 6f);
                        if (t && t.Transform) biteY = Mathf.Clamp(t.Transform.position.y + 1.25f, Water - 25f, Water - .6f);
                        var v = _heading * Mathf.Lerp(5f, 1.5f, e / warn);
                        v.y = Dive(biteY, 5f, 16f);
                        _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, v, 0.3f);
                        Orient(_heading, 8f);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // investida: reta; so corrige a direcao nos primeiros 40% do caminho
                _pose.Play("Mordida");
                float speed = BiteSpeed * Rage, run = 0f, slow = 0f;
                var last = C;
                var previousMouth = BossFx.Mouth(_boss);
                Player grabbed = null;
                float nearest = float.MaxValue;
                for (float e = 0f; e < 3f && run < BiteLen && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        if (run < BiteLen * .4f && t && t.Transform && !t.Dying.IsDead)
                        {
                            Turn(t.Transform.position - C, .7f);
                            biteY = Mathf.Clamp(t.Transform.position.y + 1.25f, Water - 25f, Water - .6f);
                        }
                        if (!Passage(C, _heading, 12f, Water - biteY)) break;
                        var v = _heading * Mathf.SmoothStep(6f, speed, e / .18f);
                        v.y = Dive(biteY, 5f, 16f);
                        _rig.linearVelocity = v;
                        Orient(_heading, 8f);
                    }
                    float moved = Flat(C - last).magnitude;
                    last = C;
                    run += moved;
                    slow = e > 0.3f && moved / Time.fixedDeltaTime < 3f ? slow + Time.fixedDeltaTime : 0f;
                    if (slow > 0.4f) break; // bateu na praia ou no barco

                    var mouth = BossFx.Mouth(_boss);
                    foreach (var p in Alive())
                    {
                        var chest = p.Transform.position + Vector3.up * .9f;
                        nearest = Mathf.Min(nearest, Vector3.Distance(chest, mouth));
                        if (!MegalodonBody.Bites(previousMouth, mouth, _rig.rotation, chest)) continue;
                        grabbed = p;
                        break;
                    }
                    previousMouth = mouth;
                    if (grabbed) break;
                    yield return new WaitForFixedUpdate();
                }
                Plugin.L.LogInfo($"[megalodon] investida: correu {run:0.0} m{(slow > 0.4f ? " (bateu)" : "")}, jogador mais perto da boca a {nearest:0.0} m");
                if (Gone) yield break;
                if (grabbed) yield return Drag(grabbed, speed);
                if (Gone) yield break;
                // passa reto e demora a virar; na Furia, da meia-volta e vem de novo
                if (k + 1 < passes && !grabbed) yield return new WaitForSeconds(0.3f);
                else if (k + 1 >= passes) _recoverUntil = Time.time + 2f;
                if (grabbed) break; // so um jogador por investida
            }
        }

        private IEnumerator Drag(Player p, float speed)
        {
            Grabs++;
            Plugin.L.LogInfo("[megalodon] mordida pegou: arrasto");
            Hit(p, BiteDmg, 3, Vector3.zero);
            // o cliente do jogador preso segue a boca por 1,2 s e e solto para a frente (BossForces.Drag)
            BossFx.Send(_boss, BossFx.MegMordidaPegou, p.Transform.position, new Vector3(1.2f, 0f, 0f));
            _pose.Play("Arrasto");
            float next = 0.4f;
            for (float e = 0f; e < 1.2f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!p || !p.Transform || p.Dying.IsDead) break; // morreu: solta
                if (!Stuck)
                {
                    float s = Mathf.Lerp(speed, 12f, e / 1.2f);
                    if (!Passage(C, _heading, 14f, Mathf.Max(1f, Water - C.y))) s = 0f;
                    var v = _heading * s;
                    v.y = Dive(Water - 0.8f, 3f);
                    _rig.linearVelocity = v;
                    Orient(_heading, 8f);
                }
                if (e >= next)
                {
                    next += 0.4f;
                    if ((p.Transform.position - BossFx.Mouth(_boss)).magnitude < 9f) Hit(p, DragDmg, 3, Vector3.zero);
                }
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ Rugido

        private IEnumerator Roar()
        {
            State = Swim.Roar;
            Roars++;
            Plugin.L.LogInfo("[megalodon] Rugido");
            _pose.Play("Rugido");
            BossFx.Send(_boss, BossFx.MegRugido, BossFx.Mouth(_boss), new Vector3(0f, 0.9f, 0f));
            bool called = false;
            for (float e = 0f; e < 2f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    if (_target && _target.Transform) Turn(_target.Transform.position - C, 2f);
                    var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.2f);
                    v.y = Dive(Water - 0.5f, 3f); // cabeca fora d'agua (o clipe levanta o nariz a 40 graus)
                    _rig.linearVelocity = v;
                    Orient(_heading);
                }
                if (!called && e >= 0.9f) { called = true; StartCoroutine(Summon(_phase2 ? 6 : 4)); }
                yield return new WaitForFixedUpdate();
            }
        }

        /// <summary>
        /// Invoca piranhas do jogo (a mesma que a Piranha Gigante chama; vale $4, entao nao vira fonte de dinheiro),
        /// uma a cada 0,15 s, no maximo 8 vivas.
        /// </summary>
        private IEnumerator Summon(int n)
        {
            Creature prefab = null;
            try { prefab = GameInfo.GetSpawnable("piranha") as Creature; } catch { }
            if (!prefab) { Plugin.L.LogWarning("[megalodon] piranha do jogo nao achada: rugido sem invocacao"); yield break; }
            _summons.RemoveAll(s => !s || s.IsDead);
            for (int i = 0; i < n && !Gone && _summons.Count < 8; i++)
            {
                try
                {
                    double ang = _rng.NextDouble() * Math.PI * 2, r = 6 + _rng.NextDouble() * 4;
                    var pos = C + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r));
                    pos.y = Water - 0.5f;
                    var cr = Instantiate(prefab, pos, Quaternion.identity);
                    _boss.Spawn(cr.gameObject);
                    cr.RigidbodySync.StartSimulateLocal();
                    var to = _target && _target.Transform ? Flat(_target.Transform.position - pos).normalized : _heading;
                    if (cr.Rig) cr.Rig.linearVelocity = to * 5f + Vector3.up * 4f;
                    _summons.Add(cr);
                    Summons++;
                    BossFx.Send(_boss, BossFx.MegInvoca, pos, Vector3.zero);
                }
                catch (Exception e) { Plugin.L.LogWarning("[megalodon] invocacao: " + e.Message); yield break; }
                yield return new WaitForSeconds(0.15f);
            }
        }

        // ------------------------------------------------------------------ Furia (fase 2)

        private IEnumerator Fury()
        {
            _changing = true;
            Phase2++;
            Plugin.L.LogInfo("[megalodon] Furia (fase 2)");
            BossManager.ToggleImmortal(true);
            State = Swim.Fury;
            BossFx.Send(_boss, BossFx.MegFuria, C, Vector3.zero);
            _pose.Play("Furia");
            for (float e = 0f; e < 3f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.2f);
                    v.y = Dive(MegalodonBody.Floor(C) - 1f, 3f);
                    _rig.linearVelocity = v;
                    Orient(_heading, 4f); // o clipe gira o corpo (yawRate) e rola de um lado para o outro
                    var f = Flat(_rig.transform.forward);
                    if (f.sqrMagnitude > 1e-4f) _heading = f.normalized;
                }
                yield return new WaitForFixedUpdate();
            }
            BossManager.ToggleImmortal(false);
            _phase2 = true;
            _changing = false;
            _action = null;
            _recoverUntil = 0f;
            _lungeReady = Mathf.Min(_lungeReady, Time.time + 2f);
            _biteReady = Mathf.Min(_biteReady, Time.time + 2f);
            StartCircle();
        }

        private void OnDestroy()
        {
            // se morreu no meio da Furia, nao deixa o proximo chefe imortal
            if (_changing) { try { BossManager.ToggleImmortal(false); } catch { } }
        }
    }

    /// <summary>Megalodon (225): a IA do tubarão-azul aguarda enquanto o cérebro estiver ativo.</summary>
    [HarmonyPatch(typeof(AttackingFish), "UpdateMovement")]
    internal static class P_MegalodonBase
    {
        static bool Prefix(AttackingFish __instance)
        {
            if (__instance.ID != 225 || __instance.IsDead) return true;
            var b = __instance.GetComponent<MegalodonBrain>();
            return !b || !b.Controls;
        }
    }
}
