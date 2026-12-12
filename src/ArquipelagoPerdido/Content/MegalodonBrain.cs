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
    /// Cerebro do Megalodon (225), so no servidor (docs/boss_fights.md secao 5).
    /// O tubarao-azul do jogo so se debate na direcao do alvo. Aqui ele vira predador de emboscada: rodeia o alvo por
    /// baixo d'agua (Cerco, com a barbatana de fora) e ataca com Bote (salta de baixo e cai explodindo), Mordida que
    /// arrasta (investida reta que prende um jogador na boca) e Rugido (chama piranhas). Em 50% entra em Furia.
    /// O corpo e fisico e simulado pelo servidor: o cerebro escreve a velocidade do Rigidbody, como o Manta.Swim.
    /// Enquanto o cerebro manda, um prefixo segura o AttackingFish.UpdateMovement; encalhado (em terra ou no barco) ele
    /// volta a se debater como o base ate cair na agua. O dano de contato continua sendo o do jogo.
    /// </summary>
    internal sealed class MegalodonBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta megalodon)
        public static int Lunges, Landings, Bites, Grabs, Roars, Summons, Phase2, Hits, Beachings;
        public static float CircleTime;
        public static Vector3 LastWarn;
        /// <summary>Teste: forca o proximo ataque ("bote", "mordida", "rugido").</summary>
        public static string Force;

        private Creature _boss;
        private Rigidbody _rig;
        private JamantaPose _pose;
        private bool _phase2, _changing, _busy, _beached;
        private float _circleUntil, _lungeReady, _biteReady, _roarReady, _recoverUntil;
        private float _dryTime, _beachedAt, _beachGrace, _lastAttack, _dbg, _stuckTime;
        private bool _landedDry;
        public static int Unstuck;
        private int _orbit = 1;
        private Player _target;
        private float _retarget;
        private Vector3 _heading = Vector3.forward;
        private readonly List<Creature> _summons = new List<Creature>();
        private System.Random _rng;
        private Coroutine _action;

        // numeros da secao 5
        private const float OrbitRadius = 22f, OrbitDepth = 6.8f, OrbitSpeed = 9f;
        private const float LungeRadius = 8f, BiteLen = 30f, BiteSpeed = 20f, BiteRadius = 5f;
        private const int LungeDmg = 60, BiteDmg = 35, DragDmg = 8, ContactDmg = 45;
        private const float JumpUp = 26f, JumpGravity = 19f, JumpReach = 17f; // alcance horizontal para chegar da costa até a praça
        private const float LungeRange = 51f, BiteRange = 42f, RoarRange = 80f;

        /// <summary>O cerebro esta movendo o corpo: a IA do tubarao espera.</summary>
        public bool Controls => !_beached;
        /// <summary>No meio de um ataque ou da troca de fase.</summary>
        public bool Busy => _busy || _changing;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 225 || !c.IsServerInitialized) return;
            if (!c.GetComponent<MegalodonBrain>()) c.gameObject.AddComponent<MegalodonBrain>();
        }

        private void Start()
        {
            Lunges = Landings = Bites = Grabs = Roars = Summons = Phase2 = Hits = Beachings = Unstuck = 0;
            CircleTime = 0f;
            Force = null;
            _boss = GetComponent<Creature>();
            _rig = _boss.Rig;
            _pose = GetComponent<JamantaPose>() ?? gameObject.AddComponent<JamantaPose>();
            _rng = new System.Random(Environment.TickCount);
            _orbit = _rng.Next(2) == 0 ? 1 : -1;
            float now = Time.time;
            _circleUntil = now + 5f;
            _lungeReady = now + 4f;
            _biteReady = now + 6f;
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
                R.Set(typeof(AttackingFish), _boss, "_onHitDamage", ContactDmg);
            }
            catch (Exception e) { Plugin.L.LogWarning("[megalodon] ajustes: " + e.Message); }
            _pose.Play("Cerco");
            Plugin.L.LogInfo($"[megalodon] cerebro ligado (servidor); nariz a {BossFx.NoseDist(_boss):0.0} m do centro");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);
        private float Rage => _phase2 ? 1.3f : 1f;   // velocidades
        private float Haste => _phase2 ? 0.7f : 1f;  // tempos e recargas
        private static float Water => WaterManager.WaterHeight;
        private Vector3 C => BossFx.Center(_boss);
        private bool Gone => !_boss || _boss.IsDead;
        /// <summary>Congelado (Escopeta Glacial) ou sem fisica: nao escreve velocidade neste quadro.</summary>
        private bool Stuck => !_rig || _rig.isKinematic || WeaponPowers.IsFrozen(_boss);

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { if (_pose) _pose.Stop(); Destroy(this); return; }
            if (!_boss.IsServerInitialized || !_rig) return;
            float now = Time.time;

            if (!_phase2 && !_changing && _boss.Hp <= MaxHp * 0.5f)
            {
                if (_action != null) StopCoroutine(_action);
                _busy = false;
                _beached = false;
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

            if (_beached) { BeachedTick(now); return; }
            if (Stuck) return;

            // encalhou? (centro fora d'agua por mais de 1 s, fora de um salto)
            bool dry = C.y > Water + 0.8f;
            _dryTime = dry && now >= _beachGrace ? _dryTime + Time.fixedDeltaTime : 0f;
            if (_dryTime > 1f)
            {
                _beached = true;
                _beachedAt = now;
                _dryTime = 0f;
                Beachings++;
                _pose.Stop();
                Plugin.L.LogInfo("[megalodon] encalhado: volta a se debater ate cair na agua");
                return;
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

            string pick = Choose(now, Flat(C - _target.Transform.position).magnitude);
            if (pick == null) { _circleUntil = now + 0.5f; return; }
            _lastAttack = now;
            switch (pick)
            {
                case "bote": _lungeReady = now + 9f * Haste; _action = StartCoroutine(Run(Lunge())); break;
                case "mordida": _biteReady = now + 8f * Haste; _action = StartCoroutine(Run(Bite())); break;
                case "rugido": _roarReady = now + 25f * Haste; _action = StartCoroutine(Run(Roar())); break;
            }
        }

        /// <summary>So ataca de perto: de longe ele continua vindo (o Cerco aproxima). 'dist' = distancia no plano ate o alvo.</summary>
        private string Choose(float now, float dist)
        {
            if (!string.IsNullOrEmpty(Force))
            {
                if (dist > (Force == "rugido" ? RoarRange : Force == "bote" ? LungeRange : BiteRange)) return null; // espera chegar
                if (Force == "mordida" && !LaneClear()) return null;
                var f = Force; Force = null; return f;
            }
            _summons.RemoveAll(s => !s || s.IsDead);
            var opts = new List<(string name, int w)>();
            // alvo em terra, fora de alcance ha 10 s: bote assim mesmo. Ele cai na praia, encalha e vai se debatendo
            // atras do jogador ate saltar de volta para o mar (quem fica longe da agua nao fica a salvo)
            bool starved = now - _lastAttack > 10f && dist <= 90f;
            if (now >= _lungeReady && (dist <= LungeRange || starved)) opts.Add(("bote", 3));
            if (now >= _biteReady && dist <= BiteRange && LaneClear()) opts.Add(("mordida", 3));
            if (now >= _roarReady && dist <= RoarRange && _summons.Count < 3) opts.Add(("rugido", 1));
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
            if (_landedDry && !Gone)
            {
                // o bote caiu em terra (praia, cais): encalhado. Ele se debate atras do alvo e depois salta para o mar
                _landedDry = false;
                _beached = true;
                _beachedAt = Time.time;
                Beachings++;
                _pose.Stop();
                Plugin.L.LogInfo("[megalodon] caiu em terra: encalhado");
                yield break;
            }
            StartCircle();
        }

        /// <summary>Tem chao (praia, cais, pedra) logo embaixo do corpo, acima ou na altura da agua.</summary>
        private bool OverLand()
        {
            var c = C;
            return Physics.Raycast(c + Vector3.up * 2f, Vector3.down, out var h, 9f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                   && h.point.y > Water - 1.2f;
        }

        /// <summary>
        /// Preso dentro da geometria da ilha (o corpo de 7 m entra por baixo do cais e da plataforma rasa, que so tem
        /// colisao por cima): leva de volta para o mar aberto, embaixo d'agua, onde so a barbatana aparece.
        /// </summary>
        private void Unstick()
        {
            var c = C;
            var away = Flat(c - BossFx.IslandCenter(c));
            if (away.sqrMagnitude < 1f) away = _heading;
            away.Normalize();
            var center = BossFx.IslandCenter(c);
            var pos = new Vector3(center.x, Water - OrbitDepth, center.z) + away * 62f;
            var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, away), Vector3.up);
            try
            {
                _boss.RigidbodySync.TeleportToPosRot(pos + (_boss.transform.position - c), rot);
                _rig.linearVelocity = Vector3.zero;
                _rig.angularVelocity = Vector3.zero;
            }
            catch (Exception e) { Plugin.L.LogWarning("[megalodon] soltar: " + e.Message); }
            _heading = Vector3.Cross(Vector3.up, away);
            _stuckTime = 0f;
            _dryTime = 0f;
            _beached = false;
            _beachGrace = Time.time + 2f;
            Unstuck++;
            Plugin.L.LogInfo($"[megalodon] estava preso em {c}: levado para o mar em {pos}");
            StartCircle();
        }

        private void StartCircle()
        {
            float lo = 5f * Haste, hi = 7f * Haste; // Jamanta: ~6,5 s entre ataques (4,5 s na fase 2)
            float dur = lo + (float)_rng.NextDouble() * (hi - lo);
            _circleUntil = Time.time + dur;
            if (_rng.Next(3) == 0) _orbit = -_orbit;
            if (!Gone) _pose.Play("Cerco");
            // Furia: duas barbatanas falsas rodeiam o mesmo alvo
            if (_phase2 && _target && _target.Transform)
                BossFx.Send(_boss, BossFx.MegIscas, _target.Transform.position, new Vector3(dur + 1f, 0f, _rng.Next(1000)));
        }

        // ------------------------------------------------------------------ ajuda

        private static List<Player> Alive() => PlayerManager.AlivePlayers.Where(p => p && p.Transform).ToList();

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
            if (d < 1f) return true;
            to /= d;
            for (float s = 6f; s <= Mathf.Min(d, BiteLen); s += 6f)
                if (Seabed(c + to * s) > Water - 4.5f) return false;
            return true;
        }

        /// <summary>Segura a profundidade: velocidade vertical para chegar em 'y'.</summary>
        private float Dive(float y, float gain = 2f, float max = 6f) => Mathf.Clamp((y - C.y) * gain, -max, max);

        /// <summary>Vira o corpo para 'heading' (no plano) com a atitude do clipe que estiver tocando.</summary>
        private void Orient(Vector3 heading, float gain = 6f)
        {
            heading.y = 0f;
            if (heading.sqrMagnitude < 1e-4f) return;
            var (pitch, roll, yaw) = _pose ? _pose.RootNow : (0f, 0f, 0f);
            var target = Quaternion.LookRotation(heading.normalized, Vector3.up) * Quaternion.Euler(-pitch, 0f, -roll);
            _rig.angularVelocity = DazedUtils.GetAngularVelocityToTarget(_rig.rotation, target) * gain + Vector3.up * (yaw * Mathf.Deg2Rad);
        }

        private void Turn(Vector3 desired, float radPerSec)
        {
            desired.y = 0f;
            if (desired.sqrMagnitude < 1e-4f) return;
            _heading = Vector3.RotateTowards(_heading, desired.normalized, radPerSec * Time.fixedDeltaTime, 0f);
            _heading.y = 0f;
            _heading.Normalize();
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
            Vector3 desired;
            float speed = OrbitSpeed * Rage;
            if (dist > OrbitRadius * 1.8f) { desired = -outN; speed *= 2f; }   // longe: vem direto e depressa
            else desired = (tangent + outN * Mathf.Clamp((OrbitRadius - dist) / 8f, -1f, 1f)).normalized;

            // raso na frente (praia): desvia para o mar em vez de encalhar rodeando quem esta em terra
            if (Seabed(c + _heading * 9f) > Water - 2.5f)
            {
                var away = Flat(c - BossFx.IslandCenter(c));
                if (away.sqrMagnitude > 1f) desired = (desired * 0.4f + away.normalized).normalized;
            }

            bool recovering = now < _recoverUntil; // depois da mordida leva 2 s para virar: janela pelas costas
            // manda nadar e quase nao sai do lugar por 2 s: esta preso na geometria da ilha
            float want = recovering ? speed * 0.55f : speed;
            _stuckTime = _rig.linearVelocity.magnitude < want * 0.5f ? _stuckTime + Time.fixedDeltaTime : 0f;
            if (_stuckTime > 2f) { Unstick(); return; }
            Turn(desired, recovering ? 0.6f : 2.2f);
            var v = _heading * (recovering ? speed * 0.55f : speed);
            v.y = Dive(Water - OrbitDepth);
            _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, v, 0.15f);
            Orient(_heading);
        }

        // ------------------------------------------------------------------ Encalhado

        private void BeachedTick(float now)
        {
            // o prefixo solta o AttackingFish: ele se debate para o alvo. Voltou para a agua?
            if (C.y < Water - 0.3f)
            {
                if (OverLand()) { if (now - _beachedAt > 2f) Unstick(); return; } // afundou por dentro do cais: preso
                _beached = false;
                StartCircle();
                return;
            }
            if (now - _beachedAt < 6f || Stuck) return;
            // 6 s em terra (ou em cima do barco): salta para o mar
            var away = Flat(C - BossFx.IslandCenter(C));
            if (away.sqrMagnitude < 1f) away = _heading;
            away.Normalize();
            _rig.linearVelocity = away * 13f + Vector3.up * 14f;
            _heading = away;
            _beached = false;
            _beachGrace = now + 3f;
            StartCircle();
            Plugin.L.LogInfo("[megalodon] saltou de volta para o mar");
        }

        // ------------------------------------------------------------------ Bote

        private IEnumerator Lunge()
        {
            int jumps = _phase2 ? 2 : 1;
            for (int j = 0; j < jumps && !Gone; j++)
            {
                var players = Alive();
                if (players.Count == 0) yield break;
                var t = j == 0 && _target && _target.Transform ? _target : players[_rng.Next(players.Count)];
                var point = t.Transform.position;       // ponto travado: quem sair do circulo escapa
                float warn = j == 0 ? 1.3f : 0.9f;
                Lunges++;
                LastWarn = point;
                Plugin.L.LogInfo($"[megalodon] Bote ({j + 1}/{jumps}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.MegBoteAviso, point, new Vector3(0f, warn, 0f));
                _pose.Play("BoteAviso");

                // afunda ate 8 m embaixo do ponto
                var under = new Vector3(point.x, Water - 8f, point.z);
                for (float e = 0f; e < warn && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        var to = under - C;
                        _rig.linearVelocity = Vector3.ClampMagnitude(to / Mathf.Max(0.2f, warn - e), 26f);
                        if (Flat(to).sqrMagnitude > 4f) Turn(to, 4f);
                        Orient(_heading);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // salto: sobe nariz para cima e cai de lado. A gravidade do arco e do cerebro (nao depende da do jogo)
                _pose.Play("Bote");
                _beachGrace = Time.time + 7f;
                var horiz = Vector3.ClampMagnitude(Flat(point - C) / 2.7f, JumpReach);
                if (horiz.sqrMagnitude > 0.5f) _heading = horiz.normalized;
                float vy = JumpUp;
                bool landed = false;
                for (float e = 0f; e < 6f && !Gone && !landed; e += Time.fixedDeltaTime)
                {
                    vy -= JumpGravity * Time.fixedDeltaTime;
                    if (!Stuck)
                    {
                        _rig.linearVelocity = horiz + Vector3.up * vy;
                        Orient(_heading, 4f);
                    }
                    if (vy < -1f)
                    {
                        if (_pose.Current != "BoteQueda") _pose.Play("BoteQueda");
                        var c = C;
                        landed = c.y < Water + 1f || _boss.IsColliding ||
                                 Physics.Raycast(c, Vector3.down, 5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // queda: explosao propria (area + empurrao + barco), como o mergulho da Jamanta
                var at = BossFx.Ground(C);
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

                // 1,5 s parado na superficie, de lado: a melhor janela de dano da luta
                float rest = j + 1 < jumps ? 0.6f : 1.5f;
                bool dry = OverLand();
                if (dry && j + 1 >= jumps) { _landedDry = true; break; } // em terra: quem cuida e o encalhe
                for (float e = 0f; e < rest && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck && !dry)
                    {
                        var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.2f);
                        v.y = Dive(Water - 1f, 3f);
                        _rig.linearVelocity = v;
                        Orient(_heading, 3f);
                    }
                    yield return new WaitForFixedUpdate();
                }
                _beachGrace = Time.time + 1.5f;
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
                Bites++;
                LastWarn = BossFx.Ground(C + dir * 10f);
                Plugin.L.LogInfo($"[megalodon] Mordida ({k + 1}/{passes}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.MegMordidaAviso, BossFx.Mouth(_boss), new Vector3(dir.x * BiteLen, warn, dir.z * BiteLen));
                _pose.Play("MordidaAviso");

                // vem a superficie e vira para o alvo (enrola a cauda)
                for (float e = 0f; e < warn && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        Turn(dir, 5f);
                        var v = _heading * 1.5f;
                        v.y = Dive(Water - 0.8f, 3f);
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
                Player grabbed = null;
                float nearest = float.MaxValue;
                for (float e = 0f; e < 3f && run < BiteLen && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        if (run < BiteLen * 0.4f && t && t.Transform && !t.Dying.IsDead) Turn(t.Transform.position - C, 0.7f);
                        var v = _heading * speed;
                        v.y = Dive(Water - 0.8f, 3f);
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
                        float md = (p.Transform.position + Vector3.up * 0.9f - mouth).magnitude;
                        nearest = Mathf.Min(nearest, md);
                        if (md > BiteRadius) continue;
                        grabbed = p;
                        break;
                    }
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
                R.Set(typeof(AttackingFish), _boss, "_lastDamageTime", Time.time + 0.5f); // sem dano de contato durante o arrasto
                if (!Stuck)
                {
                    float s = Mathf.Lerp(speed, 12f, e / 1.2f);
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
            BossFx.Send(_boss, BossFx.MegFuria, C, Vector3.zero);
            _pose.Play("Furia");
            _beachGrace = Time.time + 5f;
            for (float e = 0f; e < 3f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.2f);
                    v.y = Dive(Water - 1f, 3f);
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

    /// <summary>Megalodon (225): a IA do tubarao-azul (debater-se para o alvo) so roda quando ele esta encalhado.</summary>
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
