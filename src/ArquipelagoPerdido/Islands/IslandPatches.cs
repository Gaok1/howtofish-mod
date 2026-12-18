using System;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>Patches que fazem o jogo tratar as ilhas do mod como ilhas principais (IDs 40+).</summary>
    internal static class IslandPatches
    {
        // -------------------------------------------------------------- IslandInfo / gatilhos no mar

        [HarmonyPatch(typeof(IslandManager), "Awake")]
        private static class ExtendInfos
        {
            private static void Postfix(IslandManager __instance)
            {
                try { Extend(__instance); }
                catch (Exception e) { Plugin.L.LogError("[ilhas] falha ao registrar as ilhas no mapa: " + e); }
            }
        }

        private static void Extend(IslandManager im)
        {
            ModIslands.Define();
            var infos = R.Get<IslandInfo[]>(im, "_islandInfos");
            int max = ModIslands.All.Max(d => d.Id);
            if (infos.Length > max) return;

            // molde: o "IslandPositionHolder" de uma ilha do jogo (gatilho de chegada + aviso)
            var src = infos[infos.Length - 1];
            var srcSpawn = R.Get<GameObject>(src, "_spawnPosition");
            var holderTmpl = srcSpawn.transform.parent;

            // entradas vazias bem longe para os IDs que o jogo nao usa
            var farGo = new GameObject("ArqIslandDummy");
            farGo.transform.SetParent(holderTmpl.parent, false);
            farGo.transform.position = new Vector3(1e6f, -1e4f, 1e6f);
            var farWarn = new GameObject("ArqIslandDummyWarn");
            farWarn.transform.SetParent(farGo.transform, false);
            farWarn.SetActive(false);
            var dummy = MakeInfo(farGo, farWarn, farGo.transform.position);

            var list = new IslandInfo[max + 1];
            for (int i = 0; i < list.Length; i++) list[i] = i < infos.Length ? infos[i] : dummy;

            foreach (var d in ModIslands.All)
            {
                var h = Object.Instantiate(holderTmpl.gameObject, holderTmpl.parent);
                h.name = "IslandPositionHolder_" + d.Key;
                h.transform.position = new Vector3(d.WorldPos.x, holderTmpl.position.y, d.WorldPos.z);
                GameObject spawn = null, warn = null;
                foreach (Transform c in h.transform)
                {
                    if (c.GetComponent<IslandSpawner>()) spawn = c.gameObject;
                    else if (c.GetComponent<IslandWarning>()) warn = c.gameObject;
                }
                if (!spawn || !warn) { Plugin.L.LogError("[ilhas] molde do gatilho inesperado"); continue; }
                R.Set(spawn.GetComponent<IslandSpawner>(), "_islandIndex", d.Id);
                spawn.SetActive(true);
                warn.SetActive(false);
                list[d.Id] = MakeInfo(spawn, warn, h.transform.position);
            }
            R.Set(im, "_islandInfos", list);
            Plugin.L.LogInfo($"[ilhas] {ModIslands.All.Count} ilhas registradas (infos: {infos.Length} -> {list.Length})");
        }

        private static IslandInfo MakeInfo(GameObject spawn, GameObject warn, Vector3 archived)
        {
            var info = new IslandInfo();
            R.Set(info, "_spawnPosition", spawn);
            R.Set(info, "_warning", warn);
            R.Set(info, "_archivedIslandPosition", archived);
            return info;
        }

        [HarmonyPatch(typeof(IslandManager), nameof(IslandManager.IsMainIsland))]
        private static class MainIsland
        {
            private static void Postfix(byte islandId, ref bool __result)
            {
                if (ModIslands.IsMod(islandId)) __result = true;
            }
        }

        // chegada no gatilho do mar e carga das ilhas: OpenWorld (mundo aberto, 1.3.0)

        // -------------------------------------------------------------- verificacoes por buildIndex

        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.TryGetInitialPlayerSpawn))]
        private static class InitialSpawn
        {
            private static bool _logged;

            private static bool Prefix(ref Vector3 position, ref float rotation, ref bool __result)
            {
                if (!ModIslands.IsMod(OnlineIslandManager.Instance ? OnlineIslandManager.CurIsland : (byte)0)) return true;
                if (OnlineIslandManager.CurMini != byte.MaxValue) return true;
                position = default; rotation = 0f; __result = false;
                if (IslandManager.IsLoading || !IslandManager.IsInitialized || !OnlineIslandManager.Instance.IsClientInitialized) return false;
                // mundo aberto (1.3.0): o ponto vem direto da ilha do save, carregada junto com as outras
                if (!OpenWorld.Loaded.TryGetValue(OnlineIslandManager.CurIsland, out var spot) || !spot.PlayerPoint) return false;
                position = spot.PlayerPoint.position;
                rotation = spot.PlayerPoint.eulerAngles.y;
                __result = true;
                if (!_logged) { _logged = true; Plugin.L.LogInfo($"[mundo] spawn inicial na ilha {spot.Id}: {position}"); }
                return false;
            }
        }
    }
}
