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
    ///
    /// 1.2.3: o premio e a carne (o Worth do chefe nunca e pago). Mirando ~10 peixes da ilha sozinho, como a Baleia do
    /// jogo: Jamanta (jogadores + 3) pedacos de $5.000, Coruja (jogadores + 6), Megalodon (jogadores + 10). A Coruja
    /// morre pelo caminho do Albatroz, que solta cabeca ($0) e carne de $1.000: OwlLoot troca as duas pela da baleia.
    /// </summary>
    [HarmonyPatch(typeof(BossManager), "OnBossDeath")]
    internal static class BossDrops
    {
        private static void Prefix()
        {
            try
            {
                var b = BossManager.Boss;
                if (!b || !Runner.Instance) return;
                if (b.ID == 204 || b.ID == 225) Runner.Instance.StartCoroutine(Drop(b));
                else if (b.ID == 214) Runner.Instance.StartCoroutine(OwlExtra(b));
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

            var meat = WhaleMeat(R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable"));
            try
            {
                if (meat)
                {
                    // trofeu + (jogadores + 2) pedacos (o jogo) e, no Megalodon, mais 7 (jogadores + 10 no total)
                    BossManager.SpawnBossTrophy(meat, meat, pos);
                    if (b.ID == 225) Extra(meat, pos, 7);
                }
                else Plugin.L.LogWarning("[chefe] WhaleMeat nao achada; ficou so o corpo");
            }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] premio: " + e.Message); }
            Plugin.L.LogInfo($"[chefe] {b.name} morreu: explosao e carne em {pos}");
            yield return new WaitForSeconds(0.2f);
            try { if (b) b.Despawn(); } catch (Exception e) { Plugin.L.LogWarning("[chefe] sumir corpo: " + e.Message); }
        }

        private static Item WhaleMeat(Dictionary<string, Item> nameTo) =>
            nameTo.FirstOrDefault(kv => kv.Key.Replace(" ", "").ToLowerInvariant() == "whalemeat").Value;

        private static void Extra(Item meat, Vector3 pos, int count)
        {
            for (int i = 0; i < count; i++) BossManager.SpawnBossTrophy(meat, null, pos + Vector3.up * (1f + 0.5f * i));
        }

        /// <summary>Clone da Coruja: a morte de Albatroz solta a carne da baleia no lugar da cabeca e da carne de albatroz.</summary>
        internal static void OwlLoot(Creature owl, Dictionary<string, Item> nameTo)
        {
            var meat = WhaleMeat(nameTo);
            if (!meat) { Plugin.L.LogWarning("[chefe] WhaleMeat nao achada; a Coruja fica com o premio do albatroz"); return; }
            R.Set(typeof(Albatross), owl, "_spawnOnDeath", meat);
            R.Set(typeof(Albatross), owl, "_meat", meat);
        }

        /// <summary>A morte de Albatroz ja solta (jogadores + 3) pedacos; mais 3 completam (jogadores + 6).</summary>
        private static IEnumerator OwlExtra(Creature b)
        {
            yield return new WaitForSeconds(1.2f);
            if (!b || !b.IsServerInitialized) yield break;
            var pos = BossFx.Center(b) + Vector3.up * 1.5f;
            var meat = WhaleMeat(R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable"));
            try { if (meat) Extra(meat, pos, 3); }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] premio da coruja: " + e.Message); }
            try { AviaoMissao.SoltarPenas(pos); } // penas de geada para o aviao do Helio
            catch (Exception e) { Plugin.L.LogWarning("[chefe] penas da coruja: " + e.Message); }
        }
    }
}
