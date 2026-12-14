using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_ritmo jamanta|coruja|megalodon|baleia|albatroz [segundos]: mede a agressividade de um chefe sem forcar nada.
    /// Chama o chefe, deixa o jogador parado e imortal e anota todo dano que ele teria tomado (PlayerVitals.TakeDamage,
    /// respeitando os 0,25 s de invulnerabilidade do jogo). Metade do tempo na fase 1; depois leva o chefe a 48% da vida
    /// e mede a fase 2. Imprime golpes, dano por minuto, maior golpe e em quanto tempo um jogador parado com 100 de vida
    /// morreria. Chefes do mod: tambem os contadores de ataque do cerebro. Baleia (Mutante) e albatroz sao os do jogo,
    /// chamados perto do jogador, para comparar.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private static readonly List<(float t, int dmg, bool dot)> _dmgLog = new List<(float, int, bool)>();
        private static volatile bool _dmgOn;
        private static bool _dmgPatched;
        private static float _dmgInv;

        private static void PatchDmgLog()
        {
            if (_dmgPatched) return;
            _dmgPatched = true;
            new Harmony("arq.dev.dmglog").Patch(AccessTools.Method(typeof(PlayerVitals), nameof(PlayerVitals.TakeDamage)),
                prefix: new HarmonyMethod(typeof(DevBridge), nameof(DmgPrefix)));
        }

        private static void DmgPrefix(PlayerVitals __instance, int amount, bool ignoreInvulnerability)
        {
            if (!_dmgOn || !__instance || !__instance.IsServerInitialized) return;
            var me = Player.LocalPlayer;
            if (!me || me.Vitals != __instance) return;
            float now = Time.time;
            if (!ignoreInvulnerability)
            {
                if (now < _dmgInv) return;
                _dmgInv = now + R.Get<float>(typeof(PlayerVitals), __instance, "_invulnerabilityAfterDamage");
            }
            int v = Mathf.Abs((int)(amount * ServerSettings.DamageMultiplier));
            lock (_dmgLog) _dmgLog.Add((now, v, ignoreInvulnerability));
        }

        private static Dictionary<string, int> Counters(Type brain)
        {
            var d = new Dictionary<string, int>();
            if (brain == null) return d;
            foreach (var f in brain.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(int)))
                d[f.Name] = (int)f.GetValue(null);
            return d;
        }

        private static string CounterDiff(Dictionary<string, int> a, Dictionary<string, int> b)
            => string.Join(", ", b.Where(kv => kv.Value - (a.TryGetValue(kv.Key, out var x) ? x : 0) != 0)
                                  .Select(kv => $"{kv.Key} {kv.Value - (a.TryGetValue(kv.Key, out var x) ? x : 0)}"));

        private void Report(string fase, float t0, float t1)
        {
            List<(float t, int dmg, bool dot)> hits;
            lock (_dmgLog) hits = _dmgLog.Where(h => h.t >= t0 && h.t < t1).ToList();
            float mins = Mathf.Max(0.01f, (t1 - t0) / 60f);
            int sum = hits.Sum(h => h.dmg), big = hits.Count == 0 ? 0 : hits.Max(h => h.dmg);
            int direct = hits.Count(h => !h.dot);
            float die = -1f; int acc = 0;
            foreach (var h in hits) { acc += h.dmg; if (acc >= 100) { die = h.t - t0; break; } }
            Log($"  {fase}: {t1 - t0:0} s, {direct} golpes ({direct / mins:0.0}/min), dano {sum} ({sum / mins:0}/min), maior golpe {big}, " +
                $"jogador parado morre em {(die < 0 ? "nao morre" : die.ToString("0.0") + " s")}");
            var byDmg = hits.Where(h => !h.dot).GroupBy(h => h.dmg).OrderByDescending(g => g.Key).Select(g => $"{g.Key}x{g.Count()}");
            Log($"    golpes por valor: {string.Join(" ", byDmg)}{(hits.Any(h => h.dot) ? $"; dano continuo {hits.Where(h => h.dot).Sum(h => h.dmg)}" : "")}");
        }

        private IEnumerator QaRitmo(string key, float secs)
        {
            Log($"[qa] ritmo {key} ({secs:0} s)");
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            if (BossManager.Boss) yield return Kill(BossManager.Boss, 30f);
            for (float t = 0; t < 8f && BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);

            Type brain = key == "jamanta" ? typeof(JamantaBrain) : key == "coruja" ? typeof(CorujaBrain) : key == "megalodon" ? typeof(MegalodonBrain) : null;
            Creature boss = null;
            if (brain != null)
            {
                if (key == "coruja") ToOpenField();
                yield return QaSummon(key);
                boss = _qaBoss;
            }
            else
            {
                var prefab = FindItem(key == "baleia" ? "Mutated Bowhead Whale" : "Albatross");
                if (prefab)
                {
                    var fwd = p.Camera.CamTransform.forward; fwd.y = 0f; fwd.Normalize();
                    var pos = key == "baleia" ? WaterPoint() + Vector3.down * 1.5f : p.Transform.position + Vector3.up * 22f + fwd * 10f;
                    var go = Object.Instantiate(prefab, pos, Quaternion.LookRotation(-fwd));
                    ExplosionManager.Instance.Spawn(go.gameObject);
                    for (float t = 0; t < 6f && !BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
                    boss = BossManager.Boss;
                }
            }
            Ok(boss, $"{key} apareceu ({(boss ? boss.name : "-")}, vida {(boss ? boss.Hp : 0)}, tempo de luta {(boss ? boss.BossTimeInSeconds : 0):0} s)");
            if (!boss) { if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode"); yield break; }
            Onde("na medicao");

            PatchDmgLog();
            lock (_dmgLog) _dmgLog.Clear();
            _dmgInv = 0f;
            var c0 = Counters(brain);
            _dmgOn = true;
            float a0 = Time.time;
            for (float t = 0; t < secs / 2f && boss && !boss.IsDead; t += 0.5f) yield return new WaitForSecondsRealtime(0.5f);
            float a1 = Time.time;
            var c1 = Counters(brain);

            // fase 2: 48% da vida (a troca de fase deixa o chefe imortal uns segundos; a medicao recomeca depois dela)
            if (boss && !boss.IsDead)
            {
                int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
                if (boss.Hp > target) Server.Instance.HitCreature(boss, p, boss.Hp - target, boss.transform.position, Vector3.up);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Until(() => !BossManager.IsImmortal, 8f);
            }
            float b0 = Time.time;
            var c2 = Counters(brain);
            for (float t = 0; t < secs / 2f && boss && !boss.IsDead; t += 0.5f) yield return new WaitForSecondsRealtime(0.5f);
            float b1 = Time.time;
            var c3 = Counters(brain);
            _dmgOn = false;

            Log($"  vida maxima {BossManager.BossMaxHp}");
            Report("fase 1", a0, a1);
            if (brain != null) Log($"    ataques do cerebro: {CounterDiff(c0, c1)}");
            Report("fase 2", b0, b1);
            if (brain != null) Log($"    ataques do cerebro: {CounterDiff(c2, c3)}");

            if (boss && !boss.IsDead) yield return Kill(boss, 40f);
            for (float t = 0; t < 6f && BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            Log("[qa] ritmo: fim");
        }
    }
}
