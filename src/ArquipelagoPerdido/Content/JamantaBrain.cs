using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Cerebro da Jamanta-Trovao (204), so no servidor (docs/boss_fights.md secao 3; 1.1.5:
    /// docs/superpowers/specs/2026-12-12-jamanta-rapida-design.md).
    /// Desde a 1.1.5 ela tem ~7 m e o cerebro move o corpo sozinho (a IA Manta do jogo espera, P_JamantaBase):
    ///  - Rasante: passa raspando no alvo a 18 m/s (22 na fase 2), passa direto e volta numa curva inclinada;
    ///  - Voo: saltos balisticos (por cima do barco, ferindo quem estiver no caminho) e de enfeite, com pirueta;
    ///  - Volta: se cair em terra (ou no barco) salta para a agua funda; sem saida, reaparece no mar.
    /// Ataques com o alcance de antes, em formato de projetil/onda: Mergulho-Trovao (voa e cai, onda de 9 m),
    /// Descarga (anel eletrico que corre ate 11,5 m), Cauda-Chicote (meia-lua de raios no setor de tras, 3 a 15 m),
    /// Tempestade (salta e chama raios), raio solto e troca de fase.
    /// Dano sempre pelo caminho do jogo (Server.HitPlayer); os clientes so desenham pelos eventos de BossFx.
    /// </summary>
    internal sealed class JamantaBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta jamanta)
        public static int Storms, Bolts, Dives, Impacts, Discharges, Phase2, Hits, Whips, Lashes;
        public static int Passes, Leaps, Returns, Teleports, FlightHits, Stalls;
        public static float MaxSpeed, DryTime;
        public static Vector3 LastWarn;
        /// <summary>Teste: forca o proximo ataque ("tempestade", "mergulho", "descarga", "chicote", "salto").</summary>
        public static string Force;

        private Creature _boss;
        private Manta _manta;
        private Rigidbody _rig;
        private JamantaPose _pose;
        private System.Random _rng;
        private Coroutine _action;

        private bool _phase2, _changing, _busy, _flying, _spawnChecked;
        private float _globalReady, _stormReady, _diveReady, _dischargeReady, _looseReady, _whipReady, _leapReady;
        private float _closeTime, _retarget, _nextScan, _dryFor, _probeTime, _passStart;
        private int _hopsInRow;
        private Player _target;
        private Vector3 _heading = Vector3.forward, _detour, _probe;
        private float _side = 1f;        // passa a direita (+1) ou a esquerda (-1) do alvo
        private float _overshoot;        // metros que ainda corre reto depois de passar pelo alvo
        private bool _passed;
        private float _turn;             // rad/s da curva atual (+ = direita), suavizado: inclina corpo e asas
        private float _roll;             // pirueta extra no voo (graus)
        private readonly Dictionary<Player, float> _hitCd = new Dictionary<Player, float>();

        // alcances e danos (secao 3.2, mantidos na 1.1.5)
        private const float StormRadius = 3f, DischargeRadius = 11.5f, DiveRadius = 9f, WhipMin = 3f, WhipMax = 15f;
        private const int StormDmg = 40, DischargeDmg = 35, DiveDmg = 60, WhipDmg = 32, ContactDmg = 30;
        // movimento (1.1.5)
        private const float Cruise = 18f, Cruise2 = 22f, TurnRate = 2.5f, SwimDepth = 0.9f, MinDepth = 1.8f;
        private const float Gravity = 22f, HitRadius = 3.2f;

        private static MethodInfo _setState;
        private static Type _stateType;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 204 || !c.IsServerInitialized) return;
            if (!c.GetComponent<JamantaBrain>()) c.gameObject.AddComponent<JamantaBrain>();
        }

        /// <summary>O cerebro esta movendo o corpo: a IA do Manta espera.</summary>
        public bool Controls => isActiveAndEnabled;

        private void Start()
        {
            Storms = Bolts = Dives = Impacts = Discharges = Phase2 = Hits = Whips = Lashes = 0;
            Passes = Leaps = Returns = Teleports = FlightHits = Stalls = 0;
            MaxSpeed = DryTime = 0f;
            Force = null;
            _boss = GetComponent<Creature>();
            _manta = _boss as Manta;
            _rig = _boss.Rig;
            _pose = GetComponent<JamantaPose>() ?? gameObject.AddComponent<JamantaPose>();
            _rng = new System.Random(Environment.TickCount);
            float now = Time.time;
            _globalReady = now + 3f;
            _stormReady = now + 6f;
            _diveReady = now + 9f;
            _dischargeReady = now + 4f;
            _looseReady = now + 15f;
            _whipReady = now + 5f;
            _leapReady = now + 2.5f;
            _passStart = now;
            if (_rig)
            {
                var f = Flat(_rig.transform.forward);
                if (f.sqrMagnitude > 1e-4f) _heading = f.normalized;
            }
            try { R.Set(typeof(AttackingFish), _boss, "_onHitDamage", 36); }
            catch (Exception e) { Plugin.L.LogWarning("[jamanta] ajustes: " + e.Message); }
            float span = 0f;
            try
            {
                var b = new Bounds(C, Vector3.zero);
                foreach (var col in _boss.GetComponentsInChildren<Collider>()) if (!col.isTrigger) b.Encapsulate(col.bounds);
                span = Mathf.Max(b.size.x, b.size.z);
            }
            catch { }
            float cap = -1f;
            try { cap = GameInfo.MaxAliveCreatureVel; } catch { }
            SetState(2);
            Plugin.L.LogInfo($"[jamanta] cerebro ligado (servidor): ~{span:0.0} m de ponta a ponta, teto do jogo {cap:0} m/s");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);
        private float Speed => _phase2 ? Cruise2 : Cruise;
        private float Haste => _phase2 ? 0.7f : 1f;
        private static float Water => WaterManager.WaterHeight;
        private Vector3 C => BossFx.Center(_boss);
        private bool Gone => !_boss || _boss.IsDead;
        /// <summary>Congelada ou sem fisica: nao escreve velocidade neste quadro.</summary>
        private bool Stuck => !_rig || _rig.isKinematic || WeaponPowers.IsFrozen(_boss);
        private float SwimY => Water - SwimDepth;

        private void FixedUpdate()
        {
            if (Gone) { if (_pose) _pose.Stop(); Destroy(this); return; }
            if (!_boss.IsServerInitialized || !_rig) return;
            float now = Time.time, dt = Time.fixedDeltaTime;

            if (!Stuck)
            {
                MaxSpeed = Mathf.Max(MaxSpeed, Flat(_rig.linearVelocity).magnitude);
                if (!_flying && OnLand()) DryTime += dt;
            }

            if (!_phase2 && !_changing && _boss.Hp <= MaxHp * 0.5f) { Interrupt(); _action = StartCoroutine(PhaseChange()); return; }
            if (_busy || _changing) return; // a acao em andamento move o corpo

            var players = Alive();
            if (Stuck) { _probeTime = now; _probe = C; return; }
            if (!_spawnChecked)
            {
                _spawnChecked = true;
                _probe = C; _probeTime = now;
                if (players.Count > 0) _target = players.OrderBy(p => (p.Transform.position - C).sqrMagnitude).First();
                Act(Arrival());
                return;
            }

            // fora d'agua sem estar voando (praia, barco, raso): volta para o mar saltando
            if (OnLand())
            {
                _dryFor += dt;
                if (_dryFor > 0.25f) { _dryFor = 0f; Act(BackToSea()); return; }
            }
            else { _dryFor = 0f; if (Deep(C)) _hopsInRow = 0; }

            if (players.Count == 0) { Cruising(null, now); return; }
            if (!_target || !_target.Transform || now >= _retarget || !players.Contains(_target))
            {
                _target = _rng.NextDouble() < 0.7 || players.Count == 1
                    ? players.OrderBy(p => (p.Transform.position - C).sqrMagnitude).First()
                    : players[_rng.Next(players.Count)];
                _retarget = now + 5f;
            }

            if (TryAttack(players, now)) return;
            Cruising(_target, now);
        }

        private void Act(IEnumerator action) => _action = StartCoroutine(Run(action));

        private IEnumerator Run(IEnumerator action)
        {
            _busy = true;
            while (true)
            {
                object cur;
                try
                {
                    if (!action.MoveNext()) break;
                    cur = action.Current;
                }
                catch (Exception e) { Plugin.L.LogWarning("[jamanta] acao: " + e); break; }
                yield return cur;
            }
            _busy = false;
            _flying = false;
            _roll = 0f;
            _action = null;
            _passed = false;
            _passStart = Time.time;
            _probe = Gone ? Vector3.zero : C;
            _probeTime = Time.time;
        }

        private void Interrupt()
        {
            if (_action != null) StopCoroutine(_action);
            _action = null;
            _busy = false;
            _flying = false;
            _roll = 0f;
        }

        // ------------------------------------------------------------------ escolha de ataque

        private bool TryAttack(List<Player> players, float now)
        {
            var c = C;

            // raio solto: nao ocupa o corpo (fase 1 a cada 16 s, fase 2 a cada 8 s)
            if (now >= _looseReady)
            {
                _looseReady = now + (_phase2 ? 8f : 16f);
                var p = players[_rng.Next(players.Count)];
                StartCoroutine(Bolt(Lead(p), 1.0f));
            }

            if (!string.IsNullOrEmpty(Force))
            {
                var f = Force; Force = null;
                Plugin.L.LogInfo($"[jamanta] ataque forcado: {f}");
                switch (f)
                {
                    case "tempestade": _stormReady = now + 11f; Act(Storm(_target, players)); return true;
                    case "mergulho": _diveReady = now + 13f; Act(Dive(_target, players)); return true;
                    case "descarga": _dischargeReady = now + 11f; Act(Discharge()); return true;
                    case "chicote": _whipReady = now + 9f; Act(Whip(_target)); return true;
                    case "salto": if (TryLeap(now, true)) return true; break;
                }
            }

            // Descarga: alguem a menos de 11,5 m por 1,5 s acumulado (zera quando todos saem)
            bool close = players.Any(p => Flat(p.Transform.position - c).magnitude < DischargeRadius);
            _closeTime = close ? _closeTime + Time.fixedDeltaTime : 0f;
            if (_closeTime >= 1.5f && now >= _dischargeReady && now >= _globalReady)
            {
                _closeTime = 0f;
                _dischargeReady = now + 11f * Haste;
                _globalReady = now + (_phase2 ? 4.5f : 6.5f);
                Act(Discharge());
                return true;
            }
            if (now < _globalReady) return false;

            // Cauda-Chicote: alguem atras dela, perto (o rasante deixa o alvo para tras: e o golpe de volta)
            if (now >= _whipReady)
            {
                var fw = Flat(_rig.transform.forward).normalized;
                var behind = players.FirstOrDefault(p =>
                {
                    var d = p.Transform.position - c;
                    if (Mathf.Abs(d.y) > 4f) return false;
                    d.y = 0f;
                    return d.magnitude > WhipMin && d.magnitude < WhipMax - 1f && Vector3.Dot(fw, d.normalized) < -0.3f;
                });
                if (behind)
                {
                    _whipReady = now + 9f * Haste;
                    _globalReady = now + (_phase2 ? 4.5f : 6.5f);
                    Act(Whip(behind));
                    return true;
                }
            }

            float dist = Flat(_target.Transform.position - c).magnitude;
            bool canStorm = now >= _stormReady, canDive = now >= _diveReady && dist > 8f;
            if (!canStorm && !canDive) return false;
            bool dive = canDive && (!canStorm || _rng.NextDouble() < 0.4); // pesos 3 (Tempestade) : 2 (Mergulho)
            _globalReady = now + (_phase2 ? 4.5f : 6.5f);
            if (dive) { _diveReady = now + 13f * Haste; Act(Dive(_target, players)); }
            else { _stormReady = now + 11f * Haste; Act(Storm(_target, players)); }
            return true;
        }

        // ------------------------------------------------------------------ rasante

        /// <summary>
        /// Nado rapido: mira um ponto do lado do alvo (raspa nele), passa direto 10 a 18 m e volta numa curva fechada
        /// e inclinada, por outro lado. Desvia de raso e pedra olhando 15 m a frente. De vez em quando salta.
        /// </summary>
        private void Cruising(Player target, float now)
        {
            var c = C;
            float dt = Time.fixedDeltaTime;
            float speed = Speed;
            Vector3 desired;
            if (!target) desired = Quaternion.AngleAxis(25f * dt, Vector3.up) * _heading; // sem ninguem: circula
            else if (!_passed)
            {
                var tp = target.Transform.position;
                var to = Flat(tp - c);
                float d = to.magnitude;
                var right = d > 0.1f ? Vector3.Cross(Vector3.up, to / d) : Vector3.Cross(Vector3.up, _heading);
                desired = Flat(tp + right * _side * 1.6f - c);
                if (d < 26f) speed *= 1.12f; // arrancada final
                bool behind = Vector3.Dot(to, _heading) < 0f;
                if ((behind && d < 12f) || d < 2.5f || (_detour != Vector3.zero && d < 18f) || now - _passStart > 7f)
                {
                    _passed = true;
                    _overshoot = 10f + (float)_rng.NextDouble() * 8f;
                    Passes++;
                }
            }
            else
            {
                desired = _heading;
                _overshoot -= speed * dt;
                if (_overshoot <= 0f)
                {
                    _passed = false;
                    _passStart = now;
                    _side = _rng.NextDouble() < 0.5 ? -1f : 1f;
                }
            }

            // desvio: raso, pedra, cais
            if (now >= _nextScan)
            {
                _nextScan = now + 0.1f;
                float look = 5f + speed * 0.55f;
                var want = desired.sqrMagnitude > 1e-4f ? desired.normalized : _heading;
                _detour = Clear(c, _heading, look) && Clear(c, want, look) ? Vector3.zero : Detour(c, want, look);
            }
            if (_detour != Vector3.zero) { desired = _detour; speed *= 0.85f; }

            // empacou (deslocamento real, nao a velocidade): salta de volta para o fundo
            if (now - _probeTime > 1.5f)
            {
                bool stalled = Flat(c - _probe).sqrMagnitude < 9f;
                _probe = c; _probeTime = now;
                if (stalled) { Stalls++; Plugin.L.LogInfo("[jamanta] empacou, saltando para a agua funda"); Act(BackToSea()); return; }
            }

            if (target && TryLeap(now, false)) return;
            Steer(desired, speed, TurnRate);
            Attitude(false);
            Wings(Flat(_rig.linearVelocity).magnitude);
        }

        /// <summary>Vira o rumo para 'desired' (no plano) a no maximo 'rate' rad/s e escreve a velocidade.</summary>
        private void Steer(Vector3 desired, float speed, float rate, float? y = null)
        {
            float dt = Time.fixedDeltaTime;
            var prev = _heading;
            Turn(desired, rate);
            float turnNow = Vector3.SignedAngle(prev, _heading, Vector3.up) * Mathf.Deg2Rad / dt;
            _turn = Mathf.Lerp(_turn, turnNow, 0.15f);
            speed *= Mathf.Lerp(1f, 0.8f, Mathf.Abs(_turn) / TurnRate); // freia um pouco na curva fechada
            var v = _heading * speed;
            float bob = _pose ? _pose.Bob * 0.6f : 0f; // sobe e desce com a batida
            v.y = Mathf.Clamp(((y ?? SwimY) - C.y) * 3f, -7f, 7f) + bob;
            _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, v, 0.25f);
        }

        private void Turn(Vector3 desired, float radPerSec)
        {
            desired.y = 0f;
            if (desired.sqrMagnitude < 1e-4f) return;
            _heading = Vector3.RotateTowards(_heading, desired.normalized, radPerSec * Time.fixedDeltaTime, 0f);
            _heading.y = 0f;
            _heading.Normalize();
        }

        /// <summary>
        /// Atitude do corpo: rumo, inclinacao na curva, nariz pela velocidade vertical (no voo) e a pose do clipe.
        /// </summary>
        private void Attitude(bool flight, float gain = 8f)
        {
            if (Stuck) return;
            var (cp, cr, cy) = _pose ? _pose.RootNow : (0f, 0f, 0f);
            var v = _rig.linearVelocity;
            float flat = Flat(v).magnitude;
            float pitch, roll = cr + _roll;
            if (flight)
            {
                pitch = Mathf.Clamp(Mathf.Atan2(v.y, Mathf.Max(flat, 4f)) * Mathf.Rad2Deg, -75f, 60f);
                roll += Mathf.Clamp(_turn * 10f, -25f, 25f);
            }
            else
            {
                pitch = cp + Mathf.Clamp(v.y * 2.2f, -12f, 12f) + (_pose ? _pose.Bob * 3.5f : 0f);
                roll += Mathf.Clamp(_turn * 17f, -45f, 45f);
            }
            var target = Quaternion.LookRotation(_heading, Vector3.up) * Quaternion.Euler(-pitch, 0f, -roll);
            _rig.angularVelocity = DazedUtils.GetAngularVelocityToTarget(_rig.rotation, target) * gain + Vector3.up * (cy * Mathf.Deg2Rad);
        }

        /// <summary>Batida de asas no nado: mais rapida e mais aberta com a velocidade; a asa de fora sobe na curva.</summary>
        private void Wings(float speed)
        {
            if (!_pose) return;
            float k = Mathf.Clamp01(speed / Cruise2);
            _pose.Drive(Mathf.Lerp(0.7f, 1.9f, k), Mathf.Lerp(16f, 36f, k), 4f, Mathf.Clamp(-_turn * 6f, -12f, 12f));
        }

        /// <summary>Asas no voo: uma batida forte na saida, depois planando em V aberto.</summary>
        private void GlideWings(float elapsed)
        {
            if (!_pose) return;
            if (elapsed < 0.3f) _pose.Drive(2.2f, 40f, 6f, 0f);
            else _pose.Drive(0.6f, 5f, 14f, Mathf.Clamp(-_turn * 4f, -8f, 8f));
        }

        // ------------------------------------------------------------------ voo

        /// <summary>
        /// Salto de locomocao durante o rasante. Com o alvo logo a frente (8 a 16 m) e agua funda depois dele, o salto
        /// passa por cima do alvo na altura do peito (Salto Rasante: fere quem estiver no caminho). Senao, um salto
        /// de enfeite a cada 3,5 a 6,5 s, com pirueta as vezes. Nunca salta para cair em terra.
        /// </summary>
        private bool TryLeap(float now, bool forced)
        {
            if (!forced && now < _leapReady) return false;
            if (_detour != Vector3.zero && !forced) return false;
            var c = C;
            if (!Deep(c)) return false;
            float vh = Speed * 1.05f;
            bool overTarget = false;
            float apexY = Water + 2.6f;
            if (_target && _target.Transform)
            {
                var tp = _target.Transform.position;
                var to = Flat(tp - c);
                float d = to.magnitude;
                if (d > 8f && d < 16f && Vector3.Angle(_heading, to) < 30f)
                {
                    overTarget = true;
                    apexY = Mathf.Max(tp.y + 1.2f, Water + 2.6f);
                    vh = Mathf.Clamp(d / Mathf.Sqrt(2f * (apexY - c.y) / Gravity), 12f, 26f);
                }
            }
            if (!overTarget && !forced && _rng.NextDouble() > 0.02) return false; // ~1 por segundo pronto
            float vy = Mathf.Sqrt(2f * Gravity * Mathf.Max(1.5f, apexY - c.y));
            float tUp = vy / Gravity, tDown = Mathf.Sqrt(2f * Mathf.Max(0.5f, apexY - (Water - 0.4f)) / Gravity);
            var land = c + _heading * vh * (tUp + tDown);
            if (!Deep(land) || !Deep(c + _heading * vh * tUp)) return false;
            _leapReady = now + (3.5f + (float)_rng.NextDouble() * 3f) * Haste;
            bool barrel = !overTarget && _rng.NextDouble() < 0.35;
            Act(Leap(_heading * vh, vy, overTarget, barrel, overTarget ? "salto rasante" : "salto"));
            return true;
        }

        /// <summary>
        /// Voo balistico com gravidade propria: sai d'agua (estado Planando do Manta: respingo e voz do jogo), plana de
        /// asas abertas, cai e volta a nadar. 'hit': fere quem a asa atravessar. 'barrel': pirueta de 360 graus.
        /// </summary>
        private IEnumerator Leap(Vector3 vh, float vy, bool hit, bool barrel, string tag)
        {
            Leaps++;
            _flying = true;
            if (vh.sqrMagnitude > 1f) _heading = Flat(vh).normalized;
            SetState(1);
            Plugin.L.LogInfo($"[jamanta] {tag}: {vh.magnitude:0} m/s, sobe {vy * vy / (2f * Gravity):0.0} m" + (barrel ? ", pirueta" : ""));
            float vyNow = vy, t = 0f, total = 2f * vy / Gravity + 0.6f;
            float rollSign = _rng.NextDouble() < 0.5 ? -1f : 1f;
            while (!Gone && t < total + 2f)
            {
                float dt = Time.fixedDeltaTime;
                vyNow -= Gravity * dt;
                t += dt;
                if (!Stuck)
                {
                    _rig.linearVelocity = vh + Vector3.up * vyNow;
                    _turn = Mathf.Lerp(_turn, 0f, 0.1f);
                    if (barrel) _roll = rollSign * 360f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.12f) / (total - 0.5f)));
                    Attitude(true, 9f);
                    GlideWings(t);
                }
                if (hit) FlightHit(vh);
                if (vyNow < 0f && t > 0.25f && Landed()) break;
                yield return new WaitForFixedUpdate();
            }
            _roll = 0f;
            yield return Splashdown(vh, 1.1f);
        }

        /// <summary>Caiu: respingo, volta a nadar (estado Nadando do Manta) ja embalada na direcao do voo.</summary>
        private IEnumerator Splashdown(Vector3 vh, float power, bool fx = true)
        {
            _flying = false;
            if (Gone) yield break;
            var at = BossFx.Ground(C);
            bool water = at.y <= Water + 0.1f;
            if (fx) BossFx.Send(_boss, BossFx.JamQueda, at, new Vector3(power, 0f, 0f));
            if (water) SetState(2);
            if (!Stuck && water)
            {
                var v = Flat(vh);
                if (v.sqrMagnitude < 1f) v = _heading * 6f;
                v.y = -3f;
                _rig.linearVelocity = v;
            }
            yield return new WaitForFixedUpdate();
        }

        private bool Landed()
        {
            var c = C;
            return c.y < Water + 0.15f || _boss.IsColliding ||
                   Physics.Raycast(c, Vector3.down, 1.4f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Voando: fere (uma vez por 1,2 s) quem estiver sob as asas, na altura do corpo.</summary>
        private void FlightHit(Vector3 vh)
        {
            var c = C;
            float now = Time.time;
            foreach (var p in Alive())
            {
                var d = p.Transform.position + Vector3.up * 1f - c;
                if (Mathf.Abs(d.y) > 2.2f) continue;
                d.y = 0f;
                if (d.magnitude > HitRadius) continue;
                if (_hitCd.TryGetValue(p, out var until) && now < until) continue;
                _hitCd[p] = now + 1.2f;
                FlightHits++;
                var push = (vh.sqrMagnitude > 0.1f ? vh.normalized : _heading) * 10f + Vector3.up * 6f;
                Hit(p, ContactDmg, push);
                Plugin.L.LogInfo("[jamanta] voo acertou um jogador");
            }
        }

        /// <summary>
        /// Chegada: ela nasce no meio do Circulo submerso (9 pilares de coral a ~6,5 m, vaos menores que as asas) e sai
        /// num salto alto por cima deles, para o lado do alvo, caindo em agua funda e livre a 15 m.
        /// </summary>
        private IEnumerator Arrival()
        {
            var c = C;
            var want = _target && _target.Transform ? Flat(_target.Transform.position - c) : _heading;
            want = want.sqrMagnitude > 0.01f ? want.normalized : _heading;
            Vector3? dir = null;
            for (int k = 0; k < 12 && dir == null; k++)
            {
                var d = Quaternion.AngleAxis((k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 30f, Vector3.up) * want;
                var land = c + d * 15f;
                if (Deep(land) && Clear(land, d, 8f)) dir = d;
            }
            if (dir == null) { yield return BackToSea(); yield break; }
            const float vy = 17.5f; // topo ~7 m acima de onde sai: passa por cima do pilar mais alto (3,7 m)
            float apex = c.y + vy * vy / (2f * Gravity);
            float T = vy / Gravity + Mathf.Sqrt(2f * Mathf.Max(0.3f, apex - (Water - 0.4f)) / Gravity);
            yield return Leap(dir.Value * (15f / T), vy, false, false, "chegada");
        }

        // ------------------------------------------------------------------ volta ao mar

        /// <summary>Em terra/raso/no barco: salta para o ponto de agua funda mais perto (ate 40 m). Sem saida: reaparece.</summary>
        private IEnumerator BackToSea()
        {
            Returns++;
            _hopsInRow++;
            var c = C;
            var dst = NearestDeep(c, 40f);
            if (dst == null || _hopsInRow > 3)
            {
                _hopsInRow = 0;
                if (!Teleport()) Plugin.L.LogWarning("[jamanta] sem agua funda por perto");
                yield break;
            }
            var to = Flat(dst.Value - c);
            float vy = 10f + Mathf.Min(4f, to.magnitude * 0.12f);
            float apex = c.y + vy * vy / (2f * Gravity);
            float T = vy / Gravity + Mathf.Sqrt(2f * Mathf.Max(0.3f, apex - (Water - 0.4f)) / Gravity);
            var vh = Vector3.ClampMagnitude(to / T, 24f);
            Plugin.L.LogInfo($"[jamanta] em terra em {c}: salta {to.magnitude:0} m ate a agua funda");
            yield return Leap(vh, vy, false, false, "volta ao mar");
        }

        private Vector3? NearestDeep(Vector3 from, float maxDist)
        {
            var center = BossFx.IslandCenter(from);
            var away = Flat(from - center);
            away = away.sqrMagnitude > 1f ? away.normalized : _heading;
            for (float r = 4f; r <= maxDist; r += 4f)
                for (int k = 0; k < 16; k++)
                {
                    // comeca pela direcao oposta a ilha e abre para os lados
                    float ang = (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 22.5f;
                    var dir = Quaternion.AngleAxis(ang, Vector3.up) * away;
                    var p = from + dir * r;
                    if (Deep(p) && Deep(p + dir * 4f) && Clear(p, dir, 6f)) { p += dir * 3f; p.y = SwimY; return p; }
                }
            return null;
        }

        /// <summary>Ultimo recurso (como o Megalodon): reaparece em agua funda, fora da ilha, com as asas no lugar.</summary>
        private bool Teleport()
        {
            if (Stuck) return false;
            var from = C;
            var center = BossFx.IslandCenter(from);
            var away = Flat(from - center);
            if (away.sqrMagnitude < 4f && _target && _target.Transform) away = Flat(_target.Transform.position - center);
            if (away.sqrMagnitude < 1f) away = _heading;
            away.Normalize();
            float start = Mathf.Max(40f, Flat(from - center).magnitude + 6f);
            for (int ring = 0; ring < 5; ring++)
                for (int k = 0; k < 9; k++)
                {
                    float angle = (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2) * 16f;
                    var radial = Quaternion.AngleAxis(angle, Vector3.up) * away;
                    var pos = center + radial * (start + ring * 8f);
                    pos.y = SwimY;
                    var dir = Vector3.Cross(Vector3.up, radial);
                    if (!Deep(pos) || !Clear(pos, dir, 12f) || !Clear(pos, -dir, 8f)) continue;
                    var rot = Quaternion.LookRotation(dir, Vector3.up);
                    var root = pos - rot * _rig.centerOfMass;
                    var delta = rot * Quaternion.Inverse(_rig.rotation);
                    var old = _rig.position;
                    var hinges = _boss.RigidbodySync.ExtraHinges ?? new Rigidbody[0];
                    var hp = hinges.Select(h => h ? root + delta * (h.position - old) : root).ToArray();
                    var hr = hinges.Select(h => h ? delta * h.rotation : rot).ToArray();
                    _boss.RigidbodySync.TeleportToPosRot(root, rot);
                    _rig.linearVelocity = dir * Speed * 0.6f;
                    _rig.angularVelocity = Vector3.zero;
                    for (int i = 0; i < hinges.Length; i++)
                    {
                        var h = hinges[i];
                        if (!h || h.isKinematic) continue;
                        h.position = hp[i];
                        h.rotation = hr[i];
                        h.linearVelocity = _rig.linearVelocity;
                        h.angularVelocity = Vector3.zero;
                    }
                    _heading = dir;
                    _probe = pos; _probeTime = Time.time;
                    Teleports++;
                    SetState(2);
                    BossFx.Send(_boss, BossFx.JamQueda, BossFx.Ground(from), new Vector3(1.2f, 0f, 0f));
                    BossFx.Send(_boss, BossFx.JamQueda, new Vector3(pos.x, Water, pos.z), new Vector3(1.4f, 0f, 0f));
                    Plugin.L.LogInfo($"[jamanta] reapareceu no mar: {from} -> {pos}");
                    return true;
                }
            return false;
        }

        // ------------------------------------------------------------------ Tempestade

        /// <summary>Raios com aviso num ponto de cada jogador (e sorteados perto do alvo); ela salta e chama do alto.</summary>
        private IEnumerator Storm(Player target, List<Player> players)
        {
            int n = _phase2 ? 8 : 5;
            float warn = _phase2 ? 1.0f : 1.4f;
            var pts = new List<Vector3>();
            foreach (var p in players)
                if ((p.Transform.position - C).sqrMagnitude < 70f * 70f) pts.Add(Lead(p));
            var tp = target && target.Transform ? target.Transform.position : C;
            while (pts.Count < n)
            {
                double ang = _rng.NextDouble() * Math.PI * 2, r = 3 + _rng.NextDouble() * 9;
                pts.Add(tp + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r)));
            }
            Storms++;
            _pose.Play("Tempestade");
            LastWarn = pts[0];
            Plugin.L.LogInfo($"[jamanta] Tempestade: {pts.Count} raios, aviso {warn:0.0} s");
            foreach (var pt in pts) StartCoroutine(Bolt(pt, warn));

            // salta: para a frente se houver agua funda na queda, senao reto para cima
            float vy = 14f;
            float T = 2f * vy / Gravity + 0.2f;
            var vh = _heading * Speed * 0.7f;
            if (!Deep(C) || !Deep(C + vh * T)) vh = Vector3.zero;
            yield return Leap(vh, vy, false, false, "salto da Tempestade");
        }

        private IEnumerator Bolt(Vector3 pt, float warn)
        {
            var g = BossFx.Ground(pt);
            Bolts++;
            BossFx.Send(_boss, BossFx.JamRaio, g, new Vector3(0f, warn, 0f));
            yield return new WaitForSeconds(warn);
            if (Gone) yield break;
            Area(g, StormRadius, 4f, StormDmg, Vector3.up * 6f, 0f);
        }

        // ------------------------------------------------------------------ Descarga

        /// <summary>
        /// Freia, carrega 1 s (asas sobem tremendo, faiscas no corpo) e solta um anel eletrico que corre pela agua ate
        /// 11,5 m em 0,35 s: fere quem a frente da onda alcancar. O alcance e da onda, nao do corpo.
        /// </summary>
        private IEnumerator Discharge()
        {
            Discharges++;
            _pose.Play("Descarga");
            Plugin.L.LogInfo("[jamanta] Descarga");
            BossFx.Send(_boss, BossFx.JamDescarga, C, Vector3.zero);
            for (float e = 0f; e < 1.0f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    if (_target && _target.Transform) Turn(_target.Transform.position - C, 1.5f);
                    var v = Vector3.Lerp(_rig.linearVelocity, _heading * 1.5f, 0.12f);
                    v.y = Mathf.Clamp((HoldY() - C.y) * 3f, -6f, 6f);
                    _rig.linearVelocity = v;
                    _turn = Mathf.Lerp(_turn, 0f, 0.1f);
                    Attitude(false, 6f);
                }
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            var at = BossFx.Ground(C);
            var hit = new HashSet<Player>();
            int dmg = BossManager.GetBossDamage(DischargeDmg);
            for (float e = 0f; e <= 0.36f && !Gone; e += Time.fixedDeltaTime)
            {
                float k = Mathf.Clamp01(e / 0.35f);
                float r = DischargeRadius * (1f - (1f - k) * (1f - k)); // abre rapido e assenta
                foreach (var p in Alive())
                {
                    if (hit.Contains(p)) continue;
                    var d = p.Transform.position - at;
                    if (Mathf.Abs(d.y) > 8f) continue;
                    d.y = 0f;
                    if (d.magnitude > r) continue;
                    hit.Add(p);
                    Hit(p, DischargeDmg, (d.sqrMagnitude > 0.01f ? d.normalized * 14f : Vector3.zero) + Vector3.up * 4f, dmg);
                }
                if (!Stuck) _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, new Vector3(0f, (HoldY() - C.y) * 3f, 0f), 0.2f);
                yield return new WaitForFixedUpdate();
            }
            if (hit.Count > 0) Plugin.L.LogInfo($"[jamanta] descarga acertou {hit.Count} com {dmg}");
            // recuperacao curta e sai embalada
            for (float e = 0f; e < 0.5f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck) { Steer(_heading, Speed * Mathf.Clamp01(e / 0.5f), TurnRate, HoldY()); Attitude(false, 6f); Wings(e * Speed); }
                yield return new WaitForFixedUpdate();
            }
        }

        /// <summary>Altura de "parada": na superficie; fora da agua funda so assenta devagar (a colisao segura).</summary>
        private float HoldY() => Deep(C) ? Water - 0.5f : C.y - 0.5f;

        // ------------------------------------------------------------------ Mergulho-Trovao

        /// <summary>
        /// Salta alto, trava o ponto do alvo (circulo de aviso), mergulha de nariz e explode ao bater: onda eletrica de
        /// 9 m, empurrao e barco. Fase 2: dois seguidos (o segundo num jogador sorteado). Na praia, volta ao mar depois.
        /// </summary>
        private IEnumerator Dive(Player target, List<Player> players)
        {
            int jumps = _phase2 ? 2 : 1;
            for (int j = 0; j < jumps && !Gone; j++)
            {
                var alive = Alive();
                if (alive.Count == 0) yield break;
                var t = j == 0 && target && target.Transform ? target : alive[_rng.Next(alive.Count)];
                var c0 = C;
                var point = c0 + Vector3.ClampMagnitude(Flat(t.Transform.position - c0), 40f);
                var ground = BossFx.Ground(point);
                point.y = ground.y;
                float landY = ground.y <= Water + 0.1f ? Water - 0.3f : ground.y + 0.5f;
                Dives++;
                LastWarn = point;

                const float vy0 = 17f, tUp = vy0 / Gravity; // ~0,77 s ate o topo, 6,6 m acima de onde saiu
                var vh = Vector3.ClampMagnitude(Flat(point - c0) / (tUp + 0.55f), 24f);
                if (vh.sqrMagnitude > 1f) _heading = vh.normalized;
                float warn = tUp + 0.75f;
                Plugin.L.LogInfo($"[jamanta] Mergulho-Trovao ({j + 1}/{jumps}) em {point}");
                BossFx.Send(_boss, BossFx.JamMergulhoAviso, point, new Vector3(warn, 0f, 0f));
                _pose.Play("MergulhoSalto");
                _flying = true;
                SetState(1);

                // sobe
                float vy = vy0;
                for (float e = 0f; e < tUp && !Gone; e += Time.fixedDeltaTime)
                {
                    vy -= Gravity * Time.fixedDeltaTime;
                    if (!Stuck) { _rig.linearVelocity = vh + Vector3.up * vy; Attitude(true, 9f); }
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // mergulha no ponto travado, acelerando
                _pose.Play("MergulhoQueda");
                var aim = new Vector3(point.x, landY, point.z);
                float speed = Mathf.Max(10f, _rig.linearVelocity.magnitude);
                for (float e = 0f; e < 2.5f && !Gone; e += Time.fixedDeltaTime)
                {
                    var to = aim - C;
                    if (!Stuck)
                    {
                        speed = Mathf.Min(30f, speed + 45f * Time.fixedDeltaTime);
                        _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, to.normalized * speed, 0.3f);
                        var fl = Flat(to);
                        if (fl.sqrMagnitude > 0.5f) Turn(fl, 6f);
                        Attitude(true, 10f);
                    }
                    if (e > 0.15f && (C.y <= landY + 0.4f || to.magnitude < 1.2f || _boss.IsColliding)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                var at = BossFx.Ground(C);
                Impacts++;
                _pose.Play("MergulhoImpacto");
                Plugin.L.LogInfo($"[jamanta] impacto do mergulho em {at}");
                BossFx.Send(_boss, BossFx.JamMergulhoImpacto, at, Vector3.zero);
                Area(at, DiveRadius, 6f, DiveDmg, Vector3.up * 5f, 18f);
                PushBoat(at, 12000f, DiveRadius * 1.6f);
                yield return Splashdown(Vector3.zero, 1.6f, false);

                // um respiro parada na superficie (a janela de dano), menor entre os dois mergulhos
                float rest = j + 1 < jumps ? 0.45f : 0.9f;
                for (float e = 0f; e < rest && !Gone; e += Time.fixedDeltaTime)
                {
                    if (!Stuck)
                    {
                        var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.15f);
                        v.y = Mathf.Clamp((HoldY() - C.y) * 3f, -6f, 6f);
                        _rig.linearVelocity = v;
                        Attitude(false, 5f);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (OnLand()) yield return BackToSea();
            }
        }

        // ------------------------------------------------------------------ Cauda-Chicote

        /// <summary>
        /// Freia e rola (0,6 s de aviso atras dela), gira 180 graus e a cauda lanca uma meia-lua de raios no setor de
        /// 130 graus de tras, de 3 a 15 m. Pular por cima (pes 2,5 m acima do plano dela) escapa.
        /// </summary>
        private IEnumerator Whip(Player who)
        {
            Whips++;
            var c0 = C;
            var back = -Flat(_rig.transform.forward).normalized;
            var right = Vector3.Cross(Vector3.up, back);
            var toP = who && who.Transform ? Flat(who.Transform.position - c0) : -back;
            float side = Vector3.Dot(toP, right) >= 0f ? 1f : -1f; // gira para o lado de quem esta atras
            Plugin.L.LogInfo("[jamanta] Cauda-Chicote");
            BossFx.Send(_boss, BossFx.JamChicote, c0, new Vector3(side, 0.6f, 0f));
            _pose.Play("Chicote");
            for (float e = 0f; e < 0.6f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    var v = Vector3.Lerp(_rig.linearVelocity, _heading * 3f, 0.12f);
                    v.y = Mathf.Clamp((HoldY() - C.y) * 3f, -6f, 6f);
                    _rig.linearVelocity = v;
                    _turn = Mathf.Lerp(_turn, 0f, 0.1f);
                    Attitude(false, 7f);
                }
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;

            // a chicotada: meia-lua de raios a partir da cauda, no setor de tras
            var c = C;
            Lashes++;
            BossFx.Send(_boss, BossFx.JamChicoteRaio, BossFx.Ground(c), back);
            int hits = 0;
            foreach (var p in Alive())
            {
                var d = p.Transform.position - c;
                if (d.y > 2.5f || d.y < -4f) continue; // pulou por cima
                d.y = 0f;
                float dist = d.magnitude;
                if (dist < WhipMin || dist > WhipMax) continue;
                if (Vector3.Angle(back, d) > 65f) continue;
                var tangent = Vector3.Cross(Vector3.up, d.normalized) * side;
                Hit(p, WhipDmg, tangent * 16f + Vector3.up * 5f);
                hits++;
            }
            if (hits > 0) Plugin.L.LogInfo($"[jamanta] chicote acertou {hits}");

            // giro de 180 graus em 0,35 s, para o lado de quem estava atras
            for (float e = 0f; e < 0.35f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    var av = _rig.angularVelocity; av.y = 9f * side;
                    _rig.angularVelocity = av;
                    var f = Flat(_rig.transform.forward);
                    if (f.sqrMagnitude > 1e-4f) _heading = f.normalized;
                }
                yield return new WaitForFixedUpdate();
            }
            // sai acelerando para o novo lado
            for (float e = 0f; e < 0.45f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck) { Steer(_heading, Speed * Mathf.Clamp01(0.3f + e / 0.45f), TurnRate, HoldY()); Attitude(false); Wings(Speed); }
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ troca de fase

        private IEnumerator PhaseChange()
        {
            _changing = true;
            _flying = false;
            _roll = 0f;
            Phase2++;
            if (Deep(C)) SetState(2);
            _pose.Play("Fase2");
            Plugin.L.LogInfo("[jamanta] fase 2");
            BossManager.ToggleImmortal(true);
            BossFx.Send(_boss, BossFx.JamFase2, C, Vector3.zero);
            // flutua parada na superficie; o clipe gira o corpo
            for (float e = 0f; e < 2.5f && !Gone; e += Time.fixedDeltaTime)
            {
                if (!Stuck)
                {
                    var v = Vector3.Lerp(_rig.linearVelocity, Vector3.zero, 0.15f);
                    v.y = Mathf.Clamp((HoldY() - C.y) * 3f, -6f, 6f);
                    _rig.linearVelocity = v;
                    var f = Flat(_rig.transform.forward);
                    if (f.sqrMagnitude > 1e-4f) _heading = f.normalized;
                    _turn = 0f;
                    Attitude(false, 5f);
                }
                yield return new WaitForFixedUpdate();
            }
            if (!Gone)
            {
                // anel de 8 raios a 14 m (aviso 1,2 s)
                var c = C;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    StartCoroutine(Bolt(c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 14f, 1.2f));
                }
                yield return new WaitForSeconds(0.5f);
            }
            BossManager.ToggleImmortal(false);
            _phase2 = true;
            _changing = false;
            _action = null;
            _globalReady = Time.time + 4.5f;
            _looseReady = Time.time + 2.5f; // a fase 2 ja abre com um raio solto
            _passed = false;
            _passStart = Time.time;
        }

        private void OnDestroy()
        {
            // se morreu no meio da troca, nao deixa o proximo chefe imortal
            if (_changing) { try { BossManager.ToggleImmortal(false); } catch { } }
        }

        // ------------------------------------------------------------------ ajuda

        // so quem esta perto: no mundo aberto ha jogador vivo em outra ilha
        private List<Player> Alive() => BossFx.NearbyAlive(transform.position);

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private static Vector3 Lead(Player p)
        {
            var v = p.Movement ? p.Movement.Velocity : Vector3.zero;
            v.y = 0f;
            return p.Transform.position + v * 0.5f;
        }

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

        private static bool Deep(Vector3 p) => Seabed(p) < Water - MinDepth;

        /// <summary>Fora d'agua sem voar: acima da agua, ou com o fundo quase encostando no corpo.</summary>
        private bool OnLand()
        {
            var c = C;
            return c.y > Water + 1f || Seabed(c) > Water - 0.9f;
        }

        /// <summary>Caminho de nado livre: agua funda a cada 3 m e nada solido (pedra, cais) na altura do corpo.</summary>
        private static bool Clear(Vector3 origin, Vector3 dir, float distance)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();
            origin.y = Water - SwimDepth;
            if (Physics.SphereCast(origin, 1.4f, dir, out _, distance, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                return false;
            for (float s = 3f; s <= distance; s += 3f)
                if (!Deep(origin + dir * s)) return false;
            return true;
        }

        /// <summary>Primeiro rumo livre perto do desejado, abrindo de 25 em 25 graus para o lado em que ela ja vira.</summary>
        private Vector3 Detour(Vector3 c, Vector3 want, float look)
        {
            float pref = Vector3.SignedAngle(want, _heading, Vector3.up) >= 0f ? 1f : -1f;
            for (int k = 1; k <= 6; k++)
                for (int s = 0; s < 2; s++)
                {
                    var dir = Quaternion.AngleAxis((s == 0 ? pref : -pref) * k * 25f, Vector3.up) * want;
                    if (Clear(c, dir, look)) return dir;
                }
            var away = Flat(c - BossFx.IslandCenter(c));
            return away.sqrMagnitude > 1f ? away.normalized : -_heading;
        }

        /// <summary>Fere quem estiver a ate 'radius' (no plano) e ate 'height' acima/abaixo do ponto.</summary>
        private void Area(Vector3 at, float radius, float height, int baseDmg, Vector3 up, float outward)
        {
            int dmg = BossManager.GetBossDamage(baseDmg);
            int hits = 0;
            foreach (var p in Alive())
            {
                var d = p.Transform.position - at;
                if (Mathf.Abs(d.y) > height) continue;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                Hit(p, baseDmg, up + (d.sqrMagnitude > 0.01f ? d.normalized * outward : Vector3.zero), dmg);
                hits++;
            }
            if (hits > 0) Plugin.L.LogInfo($"[jamanta] acertou {hits} jogador(es) com {dmg} em {at}");
        }

        private void Hit(Player p, int baseDmg, Vector3 push, int dmg = -1)
        {
            try
            {
                Server.Instance.HitPlayer(p, dmg >= 0 ? dmg : BossManager.GetBossDamage(baseDmg), push, p.Transform.position, 1);
                Hits++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[jamanta] dano: " + e.Message); }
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

        /// <summary>
        /// Estado do Manta do jogo (0 Atacando, 1 Planando, 2 Nadando), pela SyncVar: os clientes tocam a saida/entrada
        /// d'agua, as particulas de nado e as vozes da arraia sozinhos.
        /// </summary>
        private void SetState(int state)
        {
            try
            {
                if (_setState == null)
                {
                    _stateType = AccessTools.Inner(typeof(Manta), "MantaState");
                    _setState = AccessTools.Method(typeof(Manta), "ServerSetState");
                }
                if (_manta && _setState != null && _stateType != null)
                    _setState.Invoke(_manta, new[] { Enum.ToObject(_stateType, state) });
            }
            catch (Exception e) { Plugin.L.LogWarning("[jamanta] estado: " + e.Message); }
        }
    }

    /// <summary>Jamanta (204): a IA do Manta (orbita lenta, saltos sorteados, debater em terra) espera o cerebro.</summary>
    [HarmonyPatch(typeof(Manta), "UpdateMovement")]
    internal static class P_JamantaBase
    {
        static bool Prefix(Manta __instance)
        {
            if (__instance.ID != 204 || __instance.IsDead) return true;
            var b = __instance.GetComponent<JamantaBrain>();
            return !b || !b.Controls;
        }
    }
}
