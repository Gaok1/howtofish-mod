using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>Patches que fazem o jogo tratar as ilhas do mod como ilhas principais (IDs 40+).</summary>
    internal static class IslandPatches
    {
        private static readonly Type IM = typeof(IslandManager);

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

        [HarmonyPatch(typeof(IslandSpawner), nameof(IslandSpawner.OnTriggerEnter))]
        private static class Arrive
        {
            private static bool Prefix(IslandSpawner __instance, Collider other)
            {
                byte idx = R.Get<byte>(__instance, "_islandIndex");
                if (!ModIslands.ById.TryGetValue(idx, out var def)) return true;
                if (Server.Instance && Server.Instance.IsServerInitialized && !OnlineIslandManager.TeleportPlayers
                    && !(Time.time - OnlineIslandManager.TimeWhenSwappingIsland < 5f) && ModIslands.IsUnlocked(def)
                    && other.CompareTag("Player"))
                {
                    var p = PlayerManager.GetPlayerFromBodyPart(other.transform);
                    if (p && DazedUtils.AllPlayersNearbyCheck(p.Transform.position, IslandManager.NearPlayerRange))
                        OnlineIslandManager.Instance.SpawnIsland(idx);
                }
                return false;
            }
        }

        // -------------------------------------------------------------- carregamento da ilha

        [HarmonyPatch(typeof(IslandManager), "ProcessRequest")]
        private static class Process
        {
            private static bool Prefix(IslandManager __instance, byte islandId, ref IEnumerator __result)
            {
                if (!ModIslands.IsMod(islandId)) return true;
                __result = ModProcess(__instance, islandId);
                return false;
            }
        }

        private static void SetStatic(string prop, bool v) => R.SetProp(IM, null, prop, v);

        /// <summary>Mesma sequencia de IslandManager.ProcessRequest, montando a ilha do mod no lugar da cena.</summary>
        private static IEnumerator ModProcess(IslandManager im, byte islandId)
        {
            SetStatic("IsLoading", true);
            yield return (IEnumerator)AccessTools.Method(IM, "UnloadAllIslandsRoutine").Invoke(im, null);
            ModIslands.CurScene = default;
            ModIslands.CurDef = null;
            DecalManager.ClearDecals();
            var pending = new Pending(R.Get<object>(im, "_pendingIslands"));
            if (pending.Count > 0) islandId = pending.Dequeue();
            if (islandId != byte.MaxValue)
            {
                if (ModIslands.IsMod(islandId)) yield return ModIslands.BuildRoutine(islandId);
                else yield return SceneManager.LoadSceneAsync(islandId + 1, LoadSceneMode.Additive);
            }
            if (!Application.isPlaying) { SetStatic("IsLoading", false); yield break; }
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            if (pending.Count > 0)
            {
                yield return Reprocess(im, pending.Dequeue());
                yield break;
            }
            if (!Island.CurIsland)
            {
                SetStatic("IsInitialized", false);
                SetStatic("IsLoading", false);
                yield break;
            }
            bool first = !IslandManager.IsInitialized;
            SetStatic("IsInitialized", true);
            if (first)
            {
                var ev = R.GetStatic<Action>(IM, "OnFirstIslandLoaded");
                ev?.Invoke();
            }
            if (Server.Instance && Server.Instance.IsServerInitialized && OnlineIslandManager.TeleportPlayers && Player.LocalPlayer)
            {
                var pos = !OnlineIslandManager.TeleportToMini ? SpawnManager.MainSpawnPos : SpawnManager.MiniSpawnPos;
                var rot = !OnlineIslandManager.TeleportToMini ? SpawnManager.MainSpawnRot : SpawnManager.MiniSpawnRot;
                foreach (var p in PlayerManager.AlivePlayers) Server.Instance.TeleportPlayer(p, pos, rot);
            }
            if (OnlineIslandManager.TeleportPlayers && Player.LocalPlayer && BoatManager.Instance)
            {
                var lp = Player.LocalPlayer.Transform.position;
                BoatManager.Instance.TryMoveBoat(SpawnManager.GetBoatSpawnPos(lp), SpawnManager.GetBoatSpawnRot(lp));
            }
            OnlineIslandManager.ToggleTeleportPlayers(false);
            if (pending.Count > 0) yield return Reprocess(im, pending.Dequeue());
            else SetStatic("IsLoading", false);
        }

        /// <summary>Acesso ao Queue&lt;byte&gt; privado sem depender do tipo generico na compilacao.</summary>
        private sealed class Pending
        {
            private readonly object _q;
            private readonly System.Reflection.MethodInfo _deq;
            public Pending(object q) { _q = q; _deq = q.GetType().GetMethod("Dequeue"); }
            public int Count => ((ICollection)_q).Count;
            public byte Dequeue() => (byte)_deq.Invoke(_q, null);
        }

        private static IEnumerator Reprocess(IslandManager im, byte id) =>
            (IEnumerator)AccessTools.Method(IM, "ProcessRequest").Invoke(im, new object[] { id });

        // -------------------------------------------------------------- verificacoes por buildIndex

        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.TryGetInitialPlayerSpawn))]
        private static class InitialSpawn
        {
            private static bool Prefix(ref Vector3 position, ref float rotation, ref bool __result)
            {
                if (!ModIslands.IsMod(OnlineIslandManager.Instance ? OnlineIslandManager.CurIsland : (byte)0)) return true;
                if (OnlineIslandManager.CurMini != byte.MaxValue) return true;
                position = default; rotation = 0f; __result = false;
                if (IslandManager.IsLoading || !IslandManager.IsInitialized || !OnlineIslandManager.Instance.IsClientInitialized || !Island.CurIsland) return false;
                if (!ModIslands.IsModScene(Island.CurIsland.gameObject.scene) || ModIslands.CurDef?.Id != OnlineIslandManager.CurIsland) return false;
                if (Island.MiniIsland) return false;
                if (SpawnManager.MainSpawnPos == Vector3.zero) return false;
                position = SpawnManager.MainSpawnPos;
                rotation = SpawnManager.MainSpawnRot;
                __result = true;
                return false;
            }
        }
    }
}
