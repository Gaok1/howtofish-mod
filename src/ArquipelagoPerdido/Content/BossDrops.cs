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
    /// Morte da Jamanta (204) e do Megalodon (225) como a dos chefes do jogo (baleia, caranguejo, albatroz): explosao de
    /// chefe, pedacos de carne para carregar (BossManager.SpawnBossTrophy) e o corpo some. Sem isso ficava o corpo de
    /// 18-21 m, que ninguem consegue pegar (a base deles, arraia e tubarao, so deixa o corpo).
    /// </summary>
    [HarmonyPatch(typeof(BossManager), "OnBossDeath")]
    internal static class BossDrops
    {
        private static void Prefix()
        {
            try
            {
                var b = BossManager.Boss;
                if (!b || (b.ID != 204 && b.ID != 225) || !Runner.Instance) return;
                Runner.Instance.StartCoroutine(Drop(b));
            }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] morte: " + e.Message); }
        }

        private static IEnumerator Drop(Creature b)
        {
            yield return new WaitForSeconds(1.2f); // deixa o corpo cair/boiar um instante
            if (!b) yield break;
            var pos = BossFx.Center(b) + Vector3.up * 1.5f;
            try { BossManager.BossExplosion(pos, b.ID == 225); } catch { }
            if (!b.IsServerInitialized) yield break;

            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            var meat = nameTo.FirstOrDefault(kv => kv.Key.Replace(" ", "").ToLowerInvariant() == "whalemeat").Value;
            try
            {
                if (meat)
                {
                    // trofeu + (jogadores + 2) pedacos (o jogo) e, no Megalodon, mais 2 (vale mais)
                    BossManager.SpawnBossTrophy(meat, meat, pos);
                    if (b.ID == 225) BossManager.SpawnBossTrophy(meat, null, pos + Vector3.up);
                    if (b.ID == 225) BossManager.SpawnBossTrophy(meat, null, pos + Vector3.up * 2f);
                }
                else Plugin.L.LogWarning("[chefe] WhaleMeat nao achada; ficou so o corpo");
            }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] premio: " + e.Message); }
            Plugin.L.LogInfo($"[chefe] {b.name} morreu: explosao e carne em {pos}");
            yield return new WaitForSeconds(0.2f);
            try { if (b) b.Despawn(); } catch (Exception e) { Plugin.L.LogWarning("[chefe] sumir corpo: " + e.Message); }
        }
    }
}
