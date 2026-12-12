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
    /// Cerebro da Coruja-das-Neves (214), so no servidor (docs/boss_fights.md secao 4).
    /// Fora dos ataques ela e o Albatross do jogo (orbita e mergulha). O cerebro toma o corpo para os ataques proprios:
    /// Rasante (faixa no chao), Chuva de Estalactites (circulos), Grito Gelido (lentidao) e, na fase 2, Garras.
    /// O corpo do albatroz e cinematico: move-se escrevendo transform.position, como o Albatross.Move.
    /// Enquanto o cerebro manda, um prefixo segura Albatross.UpdateMovement/FindTarget. O coco do albatroz fica sempre
    /// desligado nela. A pose vem dos estados de animacao do proprio albatroz (_animState: 2 mergulho, 3 batendo asas,
    /// 4 subindo), que ja sincronizam e tocam os gritos em todos os clientes.
    /// </summary>
    internal sealed class CorujaBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta coruja)
        public static int Swoops, Rains, Icicles, Screams, Claws, Grabs, Phase2, Hits;
        public static Vector3 LastWarn;
        /// <summary>Teste: forca o proximo ataque ("rasante", "chuva", "grito", "garras").</summary>
        public static string Force;

        private Creature _boss;
        private Albatross _alb;
        private bool _phase2, _changing, _busy;
        private float _nextAttack, _swoopReady, _rainReady, _screamReady, _clawReady;
        private float _started;
        private System.Random _rng;
        private Coroutine _action;

        // numeros da secao 4.2
        private const float SwoopLen = 40f, SwoopSpeed = 34f, SwoopHalfWidth = 3.5f;
        private const int SwoopDmg = 40, IcicleDmg = 22, ScreamDmg = 10, ClawDmg = 15;
        private const float IcicleRadius = 2.2f;

        /// <summary>O cerebro esta movendo o corpo: a IA do albatroz espera.</summary>
        public bool Busy => _busy || _changing;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 214 || !c.IsServerInitialized) return;
            if (!c.GetComponent<CorujaBrain>()) c.gameObject.AddComponent<CorujaBrain>();
        }

        private void Start()
        {
            Swoops = Rains = Icicles = Screams = Claws = Grabs = Phase2 = Hits = 0;
            Force = null;
            _boss = GetComponent<Creature>();
            _alb = _boss as Albatross;
            _rng = new System.Random(Environment.TickCount);
            float now = Time.time;
            _started = now;
            _nextAttack = now + 7f;
            _swoopReady = now + 7f;
            _rainReady = now + 9f;
            _screamReady = now + 12f;
            _clawReady = now;
            Plugin.L.LogInfo("[coruja] cerebro ligado (servidor)");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);
        private float Gap => _phase2 ? 4.5f : 6.5f;

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { Destroy(this); return; }
            if (!_boss.IsServerInitialized || !_alb) return;
            float now = Time.time;

            if (!_phase2 && !_changing && _boss.Hp <= MaxHp * 0.5f)
            {
                if (_action != null) StopCoroutine(_action);
                _busy = false;
                _action = StartCoroutine(PhaseChange());
                return;
            }
            if (Busy || now < _nextAttack) return;

            // chegada: enquanto ela ainda voa ate a comida do ninho, nao ataca (limite de 20 s)
            if (now - _started < 20f && HasStartingItem()) { _nextAttack = now + 1f; return; }

            var players = Alive();
            if (players.Count == 0) return;
            var target = Visible(players);
            if (!target) { _nextAttack = now + 1.5f; return; } // todos sob teto: espera, como o albatroz

            string pick = Choose(now, target);
            if (pick == null) { _nextAttack = now + 1f; return; }
            _nextAttack = now + Gap; // recontado no fim do ataque
            switch (pick)
            {
                case "rasante": _swoopReady = now + 8f; _action = StartCoroutine(Run(Swoop(target, false))); break;
                case "chuva": _rainReady = now + 10f; _action = StartCoroutine(Run(Rain(target, players))); break;
                case "grito": _screamReady = now + 12f; _action = StartCoroutine(Run(Scream(target))); break;
                case "garras": _clawReady = now + 14f; _action = StartCoroutine(Run(ClawDive(target))); break;
            }
        }

        private string Choose(float now, Player target)
        {
            if (!string.IsNullOrEmpty(Force)) { var f = Force; Force = null; return f; }
            var opts = new List<(string name, int w)>();
            if (now >= _swoopReady) opts.Add(("rasante", 3));
            if (now >= _rainReady) opts.Add(("chuva", 3));
            if (now >= _screamReady && Flat(target.Transform.position - transform.position) < 45f) opts.Add(("grito", 2));
            if (_phase2 && now >= _clawReady) opts.Add(("garras", 2));
            if (opts.Count == 0) return null;
            int total = opts.Sum(o => o.w), r = _rng.Next(total);
            foreach (var o in opts) { if (r < o.w) return o.name; r -= o.w; }
            return opts[0].name;
        }

        /// <summary>Roda um ataque com o corpo na mao do cerebro e devolve ao albatroz no fim.</summary>
        private IEnumerator Run(IEnumerator attack)
        {
            _busy = true;
            try { _alb.ResetTarget(); } catch { }
            while (true)
            {
                object cur;
                try
                {
                    if (!attack.MoveNext()) break;
                    cur = attack.Current;
                }
                catch (Exception e) { Plugin.L.LogWarning("[coruja] ataque: " + e); break; }
                yield return cur;
            }
            Release();
        }

        private void Release()
        {
            _busy = false;
            _action = null;
            _nextAttack = Time.time + Gap;
            // endireita o corpo para o albatroz retomar o voo
            var f = transform.forward; f.y = 0f;
            if (f.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        // ------------------------------------------------------------------ ajuda

        private bool Gone => !_boss || _boss.IsDead;

        private static List<Player> Alive() => PlayerManager.AlivePlayers.Where(p => p && p.Transform).ToList();

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        private bool HasStartingItem()
        {
            try { return R.Get<Item>(typeof(Albatross), _alb, "_startingTargetItem"); }
            catch { return false; }
        }

        private static bool Sees(Vector3 from, Player p)
        {
            var d = p.Transform.position + Vector3.up - from;
            return !Physics.Raycast(from, d, d.magnitude - 0.2f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Um jogador que ela enxerga (nao esta sob teto), o mais perto.</summary>
        private Player Visible(List<Player> players)
        {
            var from = transform.position;
            return players.Where(p => Sees(from, p)).OrderBy(p => (p.Transform.position - from).sqrMagnitude).FirstOrDefault();
        }

        private void Anim(byte state)
        {
            try { if (_alb._animState.Value != state) _alb._animState.Value = state; }
            catch { }
        }

        /// <summary>Um passo de voo ate 'dest' a 'speed' m/s; devolve true quando chegou. 'face' = para onde olhar.</summary>
        private bool Step(Vector3 dest, float speed, Vector3 face)
        {
            var to = dest - transform.position;
            float step = speed * Time.fixedDeltaTime;
            bool arrived = to.magnitude <= step;
            transform.position = arrived ? dest : transform.position + to.normalized * step;
            if (face.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face.normalized, Vector3.up), 10f * Time.fixedDeltaTime);
            return arrived;
        }

        private void Hit(Player p, int baseDmg, byte type, Vector3 push)
        {
            try
            {
                Server.Instance.HitPlayer(p, BossManager.GetBossDamage(baseDmg), push, p.Transform.position, type);
                if (push.sqrMagnitude > 0.01f) BossFx.Push(_boss, p, push);
                Hits++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] dano: " + e.Message); }
        }

        // ------------------------------------------------------------------ Rasante

        private IEnumerator Swoop(Player target, bool chained)
        {
            int passes = _phase2 ? 2 : 1;
            Vector3 firstDir = Vector3.zero;
            for (int k = 0; k < passes && !Gone; k++)
            {
                if (!target || !target.Transform || target.Dying.IsDead) target = Visible(Alive());
                if (!target) break;
                var tp = target.Transform.position;

                // direcao: da coruja para o alvo; a segunda passada cruza a primeira em X (70 a 110 graus)
                Vector3 dir;
                if (k == 0) { dir = tp - transform.position; dir.y = 0f; }
                else dir = Quaternion.Euler(0f, (_rng.Next(2) == 0 ? 1f : -1f) * (70f + (float)_rng.NextDouble() * 40f), 0f) * firstDir;
                if (dir.sqrMagnitude < 1f) dir = transform.forward;
                dir.y = 0f; dir.Normalize();
                if (k == 0) firstDir = dir;

                // paira 8 m acima do inicio da linha, que passa pelo alvo (14 m antes dele)
                var startG = BossFx.Ground(tp - dir * 14f);
                var hover = startG + Vector3.up * 8f;
                hover.y = Mathf.Max(hover.y, tp.y + 8f);
                Anim(3);
                for (float t = 0f; t < 2.5f && !Gone; t += Time.fixedDeltaTime)
                {
                    if (Step(hover, 30f, dir)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                float warn = k == 0 && !chained ? 1.2f : 0.8f;
                Swoops++;
                LastWarn = startG;
                Plugin.L.LogInfo($"[coruja] Rasante ({k + 1}/{passes}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.CorRasante, startG, new Vector3(dir.x * SwoopLen, warn, dir.z * SwoopLen));
                for (float t = 0f; t < warn && !Gone; t += Time.fixedDeltaTime)
                {
                    Step(hover, 6f, dir);
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // passada: reto a 34 m/s, 2,5 m acima do chao (sobe por cima de pedra e telhado)
                Anim(2);
                var hit = new HashSet<Player>();
                float s = 0f;
                while (s < SwoopLen && !Gone)
                {
                    s += SwoopSpeed * Time.fixedDeltaTime;
                    var g = BossFx.Ground(startG + dir * s);
                    float h = Mathf.Lerp(8f, 2.5f, Mathf.Clamp01(s / 8f));
                    var pos = new Vector3(g.x, Mathf.Lerp(transform.position.y, g.y + h, 0.5f), g.z);
                    transform.position = pos;
                    transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                    foreach (var p in Alive())
                    {
                        if (hit.Contains(p)) continue;
                        var d = p.Transform.position + Vector3.up * 0.9f - pos;
                        if (Mathf.Abs(d.y) > 3.5f) continue;
                        d.y = 0f;
                        if (d.magnitude > SwoopHalfWidth) continue;
                        hit.Add(p);
                        Hit(p, SwoopDmg, 1, dir * 14f + Vector3.up * 5f);
                    }
                    yield return new WaitForFixedUpdate();
                }
                if (hit.Count > 0) Plugin.L.LogInfo($"[coruja] rasante acertou {hit.Count}");
                if (Gone) yield break;

                // saida: sobe de costas para os jogadores (janela de dano); entre as duas passadas da fase 2 e curta
                Anim(4);
                float outT = k + 1 < passes ? 0.7f : 2f;
                for (float t = 0f; t < outT && !Gone; t += Time.fixedDeltaTime)
                {
                    transform.position += (dir * 8f + Vector3.up * 6f) * Time.fixedDeltaTime;
                    yield return new WaitForFixedUpdate();
                }
            }
        }

        // ------------------------------------------------------------------ Chuva de Estalactites

        private IEnumerator Rain(Player target, List<Player> players)
        {
            int n = _phase2 ? 9 : 5;
            int volleys = _phase2 ? 2 : 1;
            Rains++;
            Plugin.L.LogInfo($"[coruja] Chuva de Estalactites: {n} pontos em {volleys} salva(s)");
            Anim(3);
            for (int v = 0; v < volleys && !Gone; v++)
            {
                if (!target || !target.Transform || target.Dying.IsDead) target = Visible(Alive());
                if (!target) break;
                var tp = target.Transform.position;
                int count = volleys == 1 ? n : (v == 0 ? 5 : n - 5);
                var pts = new List<Vector3>();
                if (v == 0)
                    foreach (var p in players)
                        if (p && p.Transform && Flat(p.Transform.position - tp) < 40f) pts.Add(Lead(p));
                while (pts.Count < count)
                {
                    double ang = _rng.NextDouble() * Math.PI * 2, r = 2 + _rng.NextDouble() * 5;
                    pts.Add(tp + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r)));
                }
                const float warn = 1.0f;
                LastWarn = pts[0];
                foreach (var pt in pts) StartCoroutine(Icicle(pt, warn));

                // paira de pe 14 m acima do alvo enquanto a salva cai
                var hover = BossFx.Ground(tp) + Vector3.up * 14f;
                for (float t = 0f; t < warn + (v + 1 < volleys ? 0.5f : 0.6f) && !Gone; t += Time.fixedDeltaTime)
                {
                    var face = tp - transform.position; face.y = 0f;
                    Step(hover, 14f, face);
                    yield return new WaitForFixedUpdate();
                }
            }
        }

        private static Vector3 Lead(Player p)
        {
            var v = p.Movement ? p.Movement.Velocity : Vector3.zero;
            v.y = 0f;
            return p.Transform.position + v * 0.5f;
        }

        private IEnumerator Icicle(Vector3 pt, float warn)
        {
            var g = BossFx.Ground(pt);
            Icicles++;
            BossFx.Send(_boss, BossFx.CorChuva, g, new Vector3(0f, warn, 0f));
            yield return new WaitForSeconds(warn);
            if (Gone) yield break;
            foreach (var p in Alive())
            {
                var d = p.Transform.position - g;
                if (Mathf.Abs(d.y) > 4f) continue;
                d.y = 0f;
                if (d.magnitude > IcicleRadius) continue;
                Hit(p, IcicleDmg, 2, Vector3.zero);
            }
        }

        // ------------------------------------------------------------------ Grito Gelido

        private IEnumerator Scream(Player target)
        {
            // desce a 8 m, a uns 9 m do alvo, de frente para ele
            var tp = target.Transform.position;
            var from = transform.position - tp; from.y = 0f;
            if (from.sqrMagnitude < 1f) from = -transform.forward;
            var spot = BossFx.Ground(tp + from.normalized * 9f);
            spot.y = Mathf.Max(spot.y, tp.y) + 8f; // alvo em cima de um penhasco: 8 m acima DELE, nao do mar la embaixo
            Anim(3);
            for (float t = 0f; t < 2.5f && !Gone; t += Time.fixedDeltaTime)
            {
                var face = tp - transform.position; face.y = 0f;
                if (Step(spot, 28f, face)) break;
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;

            Screams++;
            LastWarn = BossFx.Ground(transform.position);
            float slow = _phase2 ? 4.5f : 3.5f;
            Plugin.L.LogInfo("[coruja] Grito Gelido");
            BossFx.Send(_boss, BossFx.CorGrito, transform.position, new Vector3(slow, 0.8f, 0.5f));
            for (float t = 0f; t < 0.9f && !Gone; t += Time.fixedDeltaTime)
            {
                if (target && target.Transform) { var face = target.Transform.position - transform.position; face.y = 0f; Step(spot, 2f, face); }
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            // golpe: a lentidao e de cada cliente; na fase 2 o grito tambem fere
            if (_phase2)
                foreach (var p in Alive())
                    if (BossFx.ScreamReaches(BossFx.Center(_boss), p)) Hit(p, ScreamDmg, 0, Vector3.zero);
            yield return new WaitForSeconds(0.5f);
            if (Gone) yield break;

            // fase 2: emenda um Rasante
            if (_phase2)
            {
                var t2 = Visible(Alive());
                if (t2) { _swoopReady = Time.time + 8f; yield return Swoop(t2, true); }
            }
        }

        // ------------------------------------------------------------------ Garras (fase 2)

        private IEnumerator ClawDive(Player target)
        {
            Claws++;
            int hp0 = _boss.Hp;
            Plugin.L.LogInfo("[coruja] Garras");
            BossFx.Send(_boss, BossFx.CorGarras, target.Transform.position, new Vector3(0f, 1.0f, 0f));
            Anim(2);
            bool got = false;
            for (float t = 0f; t < 3f && !Gone; t += Time.fixedDeltaTime)
            {
                if (!target || !target.Transform || target.Dying.IsDead) break;
                var aim = target.Transform.position + Vector3.up * 1.2f;
                var to = aim - transform.position;
                // desiste: tomou 250 de dano no mergulho, ou o alvo entrou sob teto
                if (hp0 - _boss.Hp >= 250) { Plugin.L.LogInfo("[coruja] garras canceladas pelo dano"); Anim(3); break; }
                if (Physics.Raycast(transform.position, to, to.magnitude - 0.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) break;
                if (to.magnitude < 2.5f) { got = true; break; }
                Step(aim, 36f, to);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            var fw = transform.forward; fw.y = 0f;
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            fw.Normalize();
            if (got && target && target.Transform)
            {
                Grabs++;
                Hit(target, ClawDmg, 2, Vector3.up * 18f + fw * 6f); // arremesso para cima
                Plugin.L.LogInfo("[coruja] garras pegaram");
            }
            // sobe por 1 s
            Anim(4);
            for (float t = 0f; t < 1f && !Gone; t += Time.fixedDeltaTime)
            {
                transform.position += (fw * 6f + Vector3.up * 9f) * Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ troca de fase

        private IEnumerator PhaseChange()
        {
            _changing = true;
            Phase2++;
            Plugin.L.LogInfo("[coruja] fase 2");
            try { _alb.ResetTarget(); } catch { }
            BossManager.ToggleImmortal(true);
            BossFx.Send(_boss, BossFx.CorFase2, BossFx.Center(_boss), Vector3.zero);
            Anim(4);
            // gira subindo: duas voltas em torno do proprio eixo (clipe Fase2: de 0,4 s a 2,2 s)
            var fw = transform.forward; fw.y = 0f;
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            fw.Normalize();
            var baseRot = Quaternion.LookRotation(fw, Vector3.up);
            for (float t = 0f; t < 2.5f && !Gone; t += Time.fixedDeltaTime)
            {
                float k = Mathf.Clamp01((t - 0.4f) / 1.8f);
                float roll = 720f * (k * k * (3f - 2f * k));
                transform.rotation = baseRot * Quaternion.Euler(0f, 0f, roll);
                transform.position += Vector3.up * (2f * Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
            }
            if (!Gone)
            {
                transform.rotation = baseRot;
                // chuva de 9 pontos em volta dela
                var c = BossFx.Ground(transform.position);
                Rains++;
                for (int i = 0; i < 9; i++)
                {
                    float a = i * Mathf.PI * 2f / 9f, r = i % 2 == 0 ? 5f : 9f;
                    StartCoroutine(Icicle(c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r, 1.2f));
                }
            }
            yield return new WaitForSeconds(0.5f);
            BossManager.ToggleImmortal(false);
            _phase2 = true;
            _changing = false;
            _action = null;
            _nextAttack = Time.time + 4.5f;
        }

        private void OnDestroy()
        {
            // se morreu no meio da troca de fase, nao deixa o proximo chefe imortal
            if (_changing) { try { BossManager.ToggleImmortal(false); } catch { } }
        }
    }

    /// <summary>
    /// Coruja (214): o coco do albatroz fica desligado, e a IA do albatroz espera enquanto o cerebro faz um ataque.
    /// UpdateMovement tambem cuida da animacao de morte, mas ai o cerebro ja se destruiu e nada e segurado.
    /// </summary>
    [HarmonyPatch]
    internal static class P_CorujaBase
    {
        private static bool Held(Albatross a)
        {
            if (a.ID != 214 || a.IsDead) return false;
            var b = a.GetComponent<CorujaBrain>();
            return b && b.Busy;
        }

        [HarmonyPatch(typeof(Albatross), "UpdateMovement"), HarmonyPrefix]
        private static bool Movement(Albatross __instance) => !Held(__instance);

        [HarmonyPatch(typeof(Albatross), "FindTarget"), HarmonyPrefix]
        private static bool Target(Albatross __instance) => !Held(__instance);

        [HarmonyPatch(typeof(Albatross), "PoopInIntervals"), HarmonyPrefix]
        private static bool Poop(Albatross __instance) => __instance.ID != 214;
    }
}
