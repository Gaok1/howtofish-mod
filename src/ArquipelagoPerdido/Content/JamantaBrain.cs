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
    /// Cerebro da Jamanta-Trovao (204), so no servidor (docs/boss_fights.md secao 3).
    /// O nado, a orbita e o salto continuam do Manta do jogo; o cerebro decide quando saltar (Mergulho-Trovao) e soma
    /// os ataques eletricos: Tempestade (raios com aviso), Descarga (contra quem fica colado), raio solto e troca de fase.
    /// Dano sempre pelo caminho do jogo (Server.HitPlayer); os clientes so desenham pelos eventos de BossFx.
    /// </summary>
    internal sealed class JamantaBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta)
        public static int Storms, Bolts, Dives, Impacts, Discharges, Phase2, Hits, Whips;
        public static Vector3 LastWarn;

        private Creature _boss;
        private Manta _manta;
        private JamantaPose _pose;
        private float _whipReady;
        private bool _phase2, _changing;
        private float _globalReady, _stormReady, _diveReady, _dischargeReady, _looseReady;
        private float _closeTime;
        private bool _diving;
        private System.Random _rng;

        // numeros da secao 3.2
        private const float StormRadius = 3f, DischargeRadius = 11.5f, DiveRadius = 9f; // descarga: 11 m do spec, corpo de ~18 m
        private const int StormDmg = 40, DischargeDmg = 35, DiveDmg = 60, WhipDmg = 32;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 204 || !c.IsServerInitialized) return;
            if (!c.GetComponent<JamantaBrain>()) c.gameObject.AddComponent<JamantaBrain>();
        }

        private void Start()
        {
            Storms = Bolts = Dives = Impacts = Discharges = Phase2 = Hits = Whips = 0;
            _boss = GetComponent<Creature>();
            _manta = _boss as Manta;
            _pose = GetComponent<JamantaPose>() ?? gameObject.AddComponent<JamantaPose>();
            _rng = new System.Random(Environment.TickCount);
            float now = Time.time;
            _globalReady = now + 4f;
            _stormReady = now + 6f;
            _diveReady = now + 10f;
            _dischargeReady = now + 5f;
            _looseReady = now + 15f;
            _whipReady = now + 6f;
            try
            {
                // escala 4,6: orbita mais larga; o salto aleatorio do base fica com o cerebro
                R.Set(typeof(Manta), _manta, "_swimDistanceSqr", 600f);
                R.Set(typeof(Manta), _manta, "_maxSwimDistanceSqr", 800f);
                R.Set(typeof(Manta), _manta, "_swimForce", 11f);
                R.Set(typeof(Manta), _manta, "_swimTimeMinMax", new Vector2(999f, 999f));
                R.Set(typeof(AttackingFish), _boss, "_onHitDamage", 36);
            }
            catch (Exception e) { Plugin.L.LogWarning("[jamanta] ajustes: " + e.Message); }
            Plugin.L.LogInfo("[jamanta] cerebro ligado (servidor)");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { Destroy(this); return; }
            if (!_boss.IsServerInitialized) return;
            float now = Time.time;

            if (!_phase2 && !_changing && _boss.Hp <= MaxHp * 0.5f) { StartCoroutine(PhaseChange()); return; }
            if (_changing) return;

            var players = PlayerManager.AlivePlayers.Where(p => p && p.Transform).ToList();
            if (players.Count == 0) return;
            var c = BossFx.Center(_boss);

            // Descarga: alguem a menos de 11 m por 1,5 s acumulado
            bool close = players.Any(p => Flat(p.Transform.position - c) < DischargeRadius);
            _closeTime = close ? _closeTime + Time.fixedDeltaTime : 0f;
            if (_closeTime >= 1.5f && now >= _dischargeReady && now >= _globalReady && !_diving)
            {
                _closeTime = 0f;
                _dischargeReady = now + 11f;
                _globalReady = now + (_phase2 ? 4.5f : 6.5f);
                StartCoroutine(Discharge());
                return;
            }

            // fase 2: raio solto a cada 6 s num jogador sorteado
            if (now >= _looseReady)
            {
                _looseReady = now + (_phase2 ? 8f : 16f);
                var p = players[_rng.Next(players.Count)];
                StartCoroutine(Bolt(Lead(p), 1.0f));
            }

            if (now < _globalReady || _diving) return;
            var target = players.OrderBy(p => (p.Transform.position - c).sqrMagnitude).First();
            float dist = Flat(target.Transform.position - c);

            // colado (ate 18 m do centro, inclusive em terra): a Descarga resolve, mesmo antes dos 1,5 s, se estiver pronta
            if (dist < 15f && now >= _dischargeReady)
            {
                _closeTime = 0f;
                _dischargeReady = now + 11f;
                _globalReady = now + (_phase2 ? 4.5f : 6.5f);
                StartCoroutine(Discharge());
                return;
            }

            // Cauda-Chicote: alguem atras dela, perto (prioridade sobre Tempestade/Mergulho)
            if (now >= _whipReady && !Gliding())
            {
                var fw = _boss.Rig ? _boss.Rig.transform.forward : transform.forward; fw.y = 0f; fw.Normalize();
                var behind = players.FirstOrDefault(p =>
                {
                    var d = p.Transform.position - c; d.y = 0f;
                    return d.magnitude < 15f && Vector3.Dot(fw, d.normalized) < -0.3f;
                });
                if (behind)
                {
                    _whipReady = now + 9f;
                    _globalReady = now + (_phase2 ? 4.5f : 6.5f);
                    StartCoroutine(Whip(behind));
                    return;
                }
            }

            bool canStorm = now >= _stormReady, canDive = now >= _diveReady && dist > 6f && !Gliding();
            if (!canStorm && !canDive) return;
            bool dive = canDive && (!canStorm || _rng.NextDouble() < 0.4); // pesos 3 (Tempestade) : 2 (Mergulho)
            _globalReady = now + (_phase2 ? 4.5f : 6.5f);
            if (dive) { _diveReady = now + 13f; StartCoroutine(Dive(target, players)); }
            else { _stormReady = now + 11f; Storm(target, players); }
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        private static Vector3 Lead(Player p)
        {
            var v = p.Movement ? p.Movement.Velocity : Vector3.zero;
            v.y = 0f;
            return p.Transform.position + v * 0.5f;
        }

        private bool Gliding()
        {
            try { return Convert.ToInt32(R.Get<object>(typeof(Manta), _manta, "_curState")) == 1; } // MantaState.Gliding
            catch { return false; }
        }

        // ------------------------------------------------------------------ Tempestade

        private void Storm(Player target, List<Player> players)
        {
            int n = _phase2 ? 8 : 5;
            float warn = _phase2 ? 1.0f : 1.4f;
            var pts = new List<Vector3>();
            foreach (var p in players)
                if ((p.Transform.position - BossFx.Center(_boss)).sqrMagnitude < 70f * 70f) pts.Add(Lead(p));
            var tp = target.Transform.position;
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
        }

        private IEnumerator Bolt(Vector3 pt, float warn)
        {
            var g = BossFx.Ground(pt);
            Bolts++;
            BossFx.Send(_boss, BossFx.JamRaio, g, new Vector3(0f, warn, 0f));
            yield return new WaitForSeconds(warn);
            if (!_boss || _boss.IsDead) yield break;
            Area(g, StormRadius, 4f, StormDmg, Vector3.up * 6f, 0f);
        }

        // ------------------------------------------------------------------ Descarga

        private IEnumerator Discharge()
        {
            Discharges++;
            _pose.Play("Descarga");
            Plugin.L.LogInfo("[jamanta] Descarga");
            BossFx.Send(_boss, BossFx.JamDescarga, BossFx.Center(_boss), Vector3.zero);
            yield return new WaitForSeconds(1.0f);
            if (!_boss || _boss.IsDead) yield break;
            Area(BossFx.Center(_boss), DischargeRadius, 8f, DischargeDmg, Vector3.up * 4f, 14f);
        }

        // ------------------------------------------------------------------ Mergulho-Trovao

        private IEnumerator Dive(Player target, List<Player> players)
        {
            _diving = true;
            int jumps = _phase2 ? 2 : 1;
            for (int j = 0; j < jumps && _boss && !_boss.IsDead; j++)
            {
                var t = j == 0 ? target : players[_rng.Next(players.Count)];
                if (!t || !t.Transform) break;
                Dives++;
                LastWarn = t.Transform.position;
                Plugin.L.LogInfo($"[jamanta] Mergulho-Trovao ({j + 1}/{jumps})");
                R.Set(typeof(AttackingFish), _boss, "_target", t);
                AccessTools.Method(typeof(Manta), "Jump").Invoke(_manta, new object[] { true });
                _pose.Play("MergulhoSalto");
                R.Set(typeof(AttackingFish), _boss, "_target", t); // Jump sorteia alvo; o mergulho vai em quem foi escolhido
                BossFx.Send(_boss, BossFx.JamMergulhoAviso, t.Transform.position, new Vector3(3.0f, 0f, 0f));
                // espera subir, depois cair na agua/chao (ou desistir em 6 s)
                float t0 = Time.time;
                yield return new WaitForSeconds(0.6f);
                while (_boss && !_boss.IsDead && Time.time - t0 < 6f)
                {
                    var rig = _boss.Rig;
                    if (rig && rig.linearVelocity.y < 0f)
                    {
                        if (_pose.Current != "MergulhoQueda") _pose.Play("MergulhoQueda");
                        var c = BossFx.Center(_boss);
                        bool landed = WaterManager.IsUnderWater(c + Vector3.down) ||
                                      Physics.Raycast(c, Vector3.down, 3.5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                        if (landed) break;
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (!_boss || _boss.IsDead) break;
                var at = BossFx.Ground(BossFx.Center(_boss));
                Impacts++;
                _pose.Play("MergulhoImpacto");
                Plugin.L.LogInfo($"[jamanta] impacto do mergulho em {at}");
                BossFx.Send(_boss, BossFx.JamMergulhoImpacto, at, Vector3.zero);
                Area(at, DiveRadius, 6f, DiveDmg, Vector3.up * 5f, 18f);
                PushBoat(at, 12000f, DiveRadius * 1.6f);
                yield return new WaitForSeconds(1.2f);
            }
            _diving = false;
        }

        // ------------------------------------------------------------------ Cauda-Chicote

        private IEnumerator Whip(Player who)
        {
            Whips++;
            var c0 = BossFx.Center(_boss);
            var back = -(_boss.Rig ? _boss.Rig.transform.forward : transform.forward); back.y = 0f; back.Normalize();
            var right = Vector3.Cross(Vector3.up, back);
            var toP = who.Transform.position - c0; toP.y = 0f;
            float side = Vector3.Dot(toP, right) >= 0f ? 1f : -1f; // gira para o lado de quem esta atras
            Plugin.L.LogInfo("[jamanta] Cauda-Chicote");
            BossFx.Send(_boss, BossFx.JamChicote, c0, new Vector3(side, 0.6f, 0f));
            _pose.Play("Chicote");
            yield return new WaitForSeconds(0.6f);
            // giro de 180 graus em 0,35 s; o clipe soma o yawRate, aqui garante o sentido
            float t = 0f;
            var hit = new HashSet<Player>();
            while (t < 0.35f && _boss && !_boss.IsDead)
            {
                if (_boss.Rig && !_boss.Rig.isKinematic)
                {
                    var av = _boss.Rig.angularVelocity; av.y = 9f * side;
                    _boss.Rig.angularVelocity = av;
                }
                var c = BossFx.Center(_boss);
                foreach (var p in PlayerManager.AlivePlayers.ToList())
                {
                    if (!p || !p.Transform || hit.Contains(p)) continue;
                    var d = p.Transform.position - c;
                    if (d.y > 2.5f) continue; // pulou por cima
                    d.y = 0f;
                    float dist = d.magnitude;
                    if (dist < 3f || dist > 15f) continue;
                    if (Vector3.Angle(back, d) > 65f) continue; // setor de 130 graus atras (de quando comecou)
                    hit.Add(p);
                    var tangent = Vector3.Cross(Vector3.up, d.normalized) * side;
                    try { Server.Instance.HitPlayer(p, BossManager.GetBossDamage(WhipDmg), tangent * 16f + Vector3.up * 5f, p.Transform.position, 1); Hits++; }
                    catch (Exception e) { Plugin.L.LogWarning("[jamanta] chicote: " + e.Message); }
                }
                t += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            if (hit.Count > 0) Plugin.L.LogInfo($"[jamanta] chicote acertou {hit.Count}");
            yield return new WaitForSeconds(0.55f);
        }

        // ------------------------------------------------------------------ troca de fase

        private IEnumerator PhaseChange()
        {
            _changing = true;
            Phase2++;
            _pose.Play("Fase2");
            Plugin.L.LogInfo("[jamanta] fase 2");
            BossManager.ToggleImmortal(true);
            BossFx.Send(_boss, BossFx.JamFase2, BossFx.Center(_boss), Vector3.zero);
            yield return new WaitForSeconds(2.5f);
            // anel de 8 raios a 14 m (aviso 1,2 s)
            var c = BossFx.Center(_boss);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                StartCoroutine(Bolt(c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 14f, 1.2f));
            }
            yield return new WaitForSeconds(0.5f);
            BossManager.ToggleImmortal(false);
            _phase2 = true;
            _changing = false;
            _globalReady = Time.time + 4.5f;
            _looseReady = Time.time + 8f;
        }

        // ------------------------------------------------------------------ dano

        /// <summary>Fere quem estiver a ate 'radius' (no plano) e ate 'height' acima/abaixo do ponto.</summary>
        private void Area(Vector3 at, float radius, float height, int baseDmg, Vector3 up, float outward)
        {
            int dmg = BossManager.GetBossDamage(baseDmg);
            int hits = 0;
            foreach (var p in PlayerManager.AlivePlayers.ToList())
            {
                if (!p || !p.Transform) continue;
                var d = p.Transform.position - at;
                if (Mathf.Abs(d.y) > height) continue;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                var force = up + (d.sqrMagnitude > 0.01f ? d.normalized * outward : Vector3.zero);
                try { Server.Instance.HitPlayer(p, dmg, force, p.Transform.position, 1); hits++; Hits++; }
                catch (Exception e) { Plugin.L.LogWarning("[jamanta] dano: " + e.Message); }
            }
            if (hits > 0) Plugin.L.LogInfo($"[jamanta] acertou {hits} jogador(es) com {dmg} em {at}");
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
    }
}
