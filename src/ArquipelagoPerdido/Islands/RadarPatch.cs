using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>Pontos das ilhas do mod no Radar (item do jogo), com a cor de cada ilha.</summary>
    [HarmonyPatch]
    internal static class RadarPatch
    {
        private static readonly ConditionalWeakTable<RadarUI, Dictionary<byte, MapDot>> Dots = new ConditionalWeakTable<RadarUI, Dictionary<byte, MapDot>>();

        [HarmonyPatch(typeof(RadarUI), "Awake"), HarmonyPostfix]
        private static void AfterAwake(RadarUI __instance)
        {
            var arr = R.Get<MapDot[]>(__instance, "_islandDots");
            if (arr == null || arr.Length == 0) return;
            var srcImg = R.Get<Image>(arr[0], "_dot");
            if (!srcImg) return;
            var dict = new Dictionary<byte, MapDot>();
            foreach (var d in ModIslands.All)
            {
                var img = Object.Instantiate(srcImg, srcImg.transform.parent);
                img.name = "ArqIslandDot_" + d.Key;
                img.color = new Color(d.DotColor.r, d.DotColor.g, d.DotColor.b, 0f);
                var dot = new MapDot();
                R.Set(dot, "_dot", img);
                dict[d.Id] = dot;
            }
            Dots.Add(__instance, dict);
        }

        [HarmonyPatch(typeof(RadarUI), "UpdateIslandDots"), HarmonyPostfix]
        private static void AfterUpdate(RadarUI __instance)
        {
            if (!Dots.TryGetValue(__instance, out var dict) || !OnlineIslandManager.Instance) return;
            foreach (var d in ModIslands.All)
            {
                if (!ModIslands.IsUnlocked(d) || !dict.TryGetValue(d.Id, out var dot)) continue;
                var pos = IslandManager.GetIslandInfo(d.Id).IslandPosition;
                if (OnlineIslandManager.CurIsland == d.Id) pos = new Vector3(d.WorldPos.x, 0, d.WorldPos.z);
                AccessTools.Method(typeof(RadarUI), "UpdateDot").Invoke(__instance, new object[] { dot, pos });
            }
        }
    }
}
