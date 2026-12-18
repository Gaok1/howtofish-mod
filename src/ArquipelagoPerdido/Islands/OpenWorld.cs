using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ArquipelagoPerdido.Util;
using FishNet;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Mundo aberto (1.3.0). O jogo carrega uma ilha por vez: ao chegar numa ilha nova ele descarrega a anterior, e por
    /// isso so deixa chegar com o grupo todo junto. Aqui toda ilha principal liberada (as 5 do jogo e as do mod) fica
    /// carregada o tempo todo, em todo mundo, cada uma no seu lugar do mapa. Cada jogador vai de barco para onde quiser.
    ///
    /// A SyncVar _activeIsland continua existindo: e a ultima ilha em que alguem chegou (vai para o save) e a mini ilha
    /// do mar, que segue carregando e descarregando sozinha. Trocar a ilha ativa so muda o foco (spawn inicial, save),
    /// sem descarregar nada. As cenas de ilha nao tem NetworkObject, entao carregar todas em todo peer nao mexe na rede.
    /// </summary>
    internal static partial class OpenWorld
    {
        private static readonly Type IM = typeof(IslandManager);
        private static readonly Type SM = typeof(SpawnManager);

        /// <summary>Uma ilha carregada: a cena, o Island e o SpawnManager dela.</summary>
        internal sealed class Spot
        {
            public byte Id;
            public Scene Scene;
            public Island Island;
            public SpawnManager Spawn;
            public IslandBuild Build; // ilhas do mod

            public bool IsMini => Island && Island.IsMini;
            public Vector3 Pos => !Island ? Vector3.zero : Island.IsMini ? Island.MiniPos : Island.transform.position;
            public float Size => Island ? R.Get<float>(typeof(Island), Island, "_islandSize") : 55f;
            public Transform PlayerPoint => Spawn ? R.Get<Transform>(SM, Spawn, "_playerSpawnPoint") : null;
            public Transform BoatPoint => Spawn ? R.Get<Transform>(SM, Spawn, "_boatSpawnPoint") : null;
        }

        /// <summary>Ilhas principais carregadas agora, por ID.</summary>
        internal static readonly Dictionary<byte, Spot> Loaded = new Dictionary<byte, Spot>();
        private static Spot mini;
        private static bool busy;
        private static int generation;

        internal static IEnumerable<Spot> All => mini != null ? Loaded.Values.Concat(new[] { mini }) : Loaded.Values;

        // ------------------------------------------------------------------ quais ilhas

        private static readonly Regex MainScene = new Regex(@"^Island\d+$");

        /// <summary>Ilha do jogo que faz parte do mapa (Island1..5; nem a DevIsland nem as minis).</summary>
        private static bool IsBaseWorld(byte id)
        {
            if (id + 1 >= SceneManager.sceneCountInBuildSettings || IslandManager.IsMiniIsland(id)) return false;
            return MainScene.IsMatch(Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(id + 1)));
        }

        private static bool Unlocked(byte id)
        {
            if (!OnlineIslandManager.Instance) return false;
            if (ModIslands.ById.TryGetValue(id, out var def)) return ModIslands.IsUnlocked(def);
            return OnlineIslandManager.MaxIslandUnlocked - 1 >= id;
        }

        /// <summary>Ilhas principais que devem estar no mundo, a ilha principal da vez primeiro (o barco nasce nela).</summary>
        private static List<byte> Wanted(byte active)
        {
            var list = new List<byte>();
            byte main = IslandManager.IsMiniIsland(active) ? OnlineIslandManager.CurIsland : active;
            if (IslandManager.IsMainIsland(main)) list.Add(main);
            for (int i = 0; i < IslandManager.TotalIslands; i++)
                if (IsBaseWorld((byte)i) && Unlocked((byte)i) && !list.Contains((byte)i)) list.Add((byte)i);
            foreach (var d in ModIslands.All)
                if (Unlocked(d.Id) && !list.Contains(d.Id)) list.Add(d.Id);
            return list;
        }

        private static bool NeedsWork(byte active)
        {
            if (!IslandManager.IsInitialized) return true;
            if (Wanted(active).Any(id => !Loaded.ContainsKey(id))) return true;
            bool wantMini = IslandManager.IsMiniIsland(active);
            return wantMini ? mini == null || mini.Id != active : mini != null;
        }

        // ------------------------------------------------------------------ carga (IslandManager.ProcessRequest)

        [HarmonyPatch(typeof(IslandManager), "ProcessRequest")]
        private static class Process
        {
            private static bool Prefix(IslandManager __instance, byte islandId, ref IEnumerator __result)
            {
                __result = Run(__instance, islandId);
                return false;
            }
        }

        private static void SetStatic(string prop, bool v) => R.SetProp(IM, null, prop, v);

        /// <summary>
        /// Mesma sequencia de IslandManager.ProcessRequest, mas sem descarregar as ilhas principais: so carrega as que
        /// faltam e troca a mini. Chegar numa ilha ja carregada nem passa por IsLoading (menus abertos continuam).
        /// </summary>
        private static IEnumerator Run(IslandManager im, byte islandId)
        {
            while (busy) yield return null;
            var pending = new Pending(R.Get<object>(im, "_pendingIslands"));
            if (islandId != byte.MaxValue && !NeedsWork(islandId))
            {
                Focus(islandId);
                Arrived();
                yield break;
            }

            SetStatic("IsLoading", true);
            if (islandId == byte.MaxValue)
            {
                yield return (IEnumerator)AccessTools.Method(IM, "UnloadAllIslandsRoutine").Invoke(im, null);
                Clear();
                DecalManager.ClearDecals();
            }
            if (pending.Count > 0) islandId = pending.Dequeue();
            if (islandId != byte.MaxValue)
            {
                busy = true;
                try { yield return Ensure(islandId, generation); }
                finally { busy = false; }
            }
            if (!Application.isPlaying) { SetStatic("IsLoading", false); yield break; }
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            if (pending.Count > 0)
            {
                yield return Reprocess(im, pending.Dequeue());
                yield break;
            }
            if (islandId != byte.MaxValue) Focus(islandId);
            if (!Island.CurIsland)
            {
                SetStatic("IsInitialized", false);
                SetStatic("IsLoading", false);
                yield break;
            }
            Arrived();
            if (pending.Count > 0) yield return Reprocess(im, pending.Dequeue());
            else SetStatic("IsLoading", false);
        }

        /// <summary>Fim de uma troca de ilha: primeira ilha pronta, teleporte (cheat, fim de jogo) e barco.</summary>
        private static void Arrived()
        {
            bool first = !IslandManager.IsInitialized;
            SetStatic("IsInitialized", true);
            if (first) R.GetStatic<Action>(IM, "OnFirstIslandLoaded")?.Invoke();
            if (OnlineIslandManager.TeleportPlayers) TeleportEveryone();
            OnlineIslandManager.ToggleTeleportPlayers(false);
        }

        /// <summary>Teleporte do jogo (cheat O, TpToSpecificIsland, fim de jogo): todos para o spawn da ilha ativa.</summary>
        private static void TeleportEveryone()
        {
            if (!Server.Instance || !Server.Instance.IsServerInitialized || !Player.LocalPlayer) return;
            bool toMini = OnlineIslandManager.TeleportToMini;
            var pos = toMini ? SpawnManager.MiniSpawnPos : SpawnManager.MainSpawnPos;
            var rot = toMini ? SpawnManager.MiniSpawnRot : SpawnManager.MainSpawnRot;
            foreach (var p in PlayerManager.AlivePlayers) Server.Instance.TeleportPlayer(p, pos, rot);
            var spot = toMini ? mini : Loaded.TryGetValue(OnlineIslandManager.CurIsland, out var s) ? s : null;
            var boat = spot?.BoatPoint;
            if (boat && BoatManager.Instance)
            {
                var bp = boat.position;
                bp.y = ModIslands.WaterY;
                BoatManager.Instance.TryMoveBoat(bp, boat.rotation);
            }
        }

        private static IEnumerator Ensure(byte active, int gen)
        {
            foreach (var id in Wanted(active))
            {
                if (Loaded.ContainsKey(id)) continue;
                yield return Load(id, gen);
                if (gen != generation) yield break;
            }
            bool wantMini = IslandManager.IsMiniIsland(active);
            if (mini != null && (!wantMini || mini.Id != active)) yield return UnloadMini();
            if (wantMini && mini == null)
            {
                yield return SceneManager.LoadSceneAsync(active + 1, LoadSceneMode.Additive);
                if (gen != generation) yield break;
                var scene = SceneManager.GetSceneByBuildIndex(active + 1);
                mini = Describe(active, scene, null);
                Plugin.L.LogInfo($"[mundo] mini ilha {active} carregada em {Island.MiniPos}");
            }
        }

        private static IEnumerator Load(byte id, int gen)
        {
            float t0 = Time.realtimeSinceStartup;
            if (ModIslands.IsMod(id))
            {
                yield return ModIslands.BuildRoutine(id);
                if (gen != generation) yield break;
                if (ModIslands.Built.TryGetValue(id, out var b)) Loaded[id] = Describe(id, b.Scene, b);
            }
            else
            {
                yield return SceneManager.LoadSceneAsync(id + 1, LoadSceneMode.Additive);
                if (gen != generation) yield break;
                Loaded[id] = Describe(id, SceneManager.GetSceneByBuildIndex(id + 1), null);
            }
            if (Loaded.TryGetValue(id, out var spot))
                Plugin.L.LogInfo($"[mundo] ilha {id} carregada em {spot.Pos} ({(Time.realtimeSinceStartup - t0) * 1000f:0} ms)");
            else Plugin.L.LogWarning($"[mundo] ilha {id} nao carregou");
        }

        private static Spot Describe(byte id, Scene scene, IslandBuild build)
        {
            var spot = new Spot { Id = id, Scene = scene, Build = build };
            if (!scene.IsValid()) return spot;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!spot.Island) spot.Island = root.GetComponentInChildren<Island>(true);
                if (!spot.Spawn) spot.Spawn = root.GetComponentInChildren<SpawnManager>(true);
            }
            return spot;
        }

        private static IEnumerator UnloadMini()
        {
            var old = mini;
            mini = null;
            if (old == null) yield break;
            ClearItemsNear(old.Pos, old.Size + 30f);
            if (old.Scene.IsValid() && old.Scene.isLoaded) yield return SceneManager.UnloadSceneAsync(old.Scene);
            Plugin.L.LogInfo($"[mundo] mini ilha {old.Id} descarregada");
        }

        /// <summary>
        /// O jogo, ao descarregar uma ilha, apaga os itens soltos longe do anfitriao. Aqui as outras ilhas ficam: so some o
        /// que estava solto na mini que foi embora.
        /// </summary>
        private static void ClearItemsNear(Vector3 center, float radius)
        {
            if (!Server.Instance || !Server.Instance.IsServerInitialized || !ItemManager.Instance) return;
            var server = InstanceFinder.ServerManager;
            float r2 = radius * radius;
            int n = 0;
            foreach (var item in ItemManager.Items.Values.Distinct().ToList())
            {
                if (!item || item.IsDestroying || item.IsDeinitializing || item.SyncedHolder || item.BirdHolder ||
                    (item.Bird && !item.Bird.IsDead) || item.DeadPlayer) continue;
                var d = item.transform.position - center;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;
                server.Despawn(item.gameObject);
                n++;
            }
            if (n > 0) Plugin.L.LogInfo($"[mundo] {n} itens soltos da mini removidos");
        }

        private static void Clear()
        {
            generation++;
            busy = false;
            Loaded.Clear();
            mini = null;
            ModIslands.Built.Clear();
            ModIslands.CurScene = default;
            ModIslands.CurDef = null;
            ModIslands.CurBuild = null;
        }

        /// <summary>
        /// Foco na ilha ativa: Island.CurIsland, IslandPos/Size e os spawns estaticos do SpawnManager apontam para ela (o
        /// Awake/Start de cada ilha carregada sobrescreve esses estaticos, o ultimo ganha).
        /// </summary>
        internal static void Focus(byte active)
        {
            byte mainId = IslandManager.IsMiniIsland(active) && OnlineIslandManager.Instance ? OnlineIslandManager.CurIsland : active;
            Loaded.TryGetValue(mainId, out var main);
            var cur = IslandManager.IsMiniIsland(active) && mini != null ? mini : main;
            if (cur != null && cur.Island)
            {
                Island.CurIsland = cur.Island;
                Island.IslandSize = cur.Size;
                Island.IslandPos = cur.Pos;
            }
            if (main != null && main.Spawn)
            {
                R.SetStatic(SM, "_mainPlayerSpawnPoint", main.PlayerPoint);
                R.SetStatic(SM, "_mainBoatSpawnPoint", main.BoatPoint);
            }
            if (mini != null && mini.Spawn)
            {
                R.SetStatic(SM, "_miniPlayerSpawnPoint", mini.PlayerPoint);
                R.SetStatic(SM, "_miniBoatSpawnPoint", mini.BoatPoint);
            }
            if (main?.Build != null)
            {
                ModIslands.CurScene = main.Scene;
                ModIslands.CurDef = main.Build.Def;
                ModIslands.CurBuild = main.Build;
            }
            else
            {
                ModIslands.CurScene = default;
                ModIslands.CurDef = null;
                ModIslands.CurBuild = null;
            }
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

        // ------------------------------------------------------------------ ilha liberada no meio da partida

        /// <summary>
        /// A cada segundo (Runner): ilha que foi liberada agora (missao do jogo, chefe do mod, progresso que o anfitriao
        /// acabou de mandar) entra no mundo sem tela de carregamento.
        /// </summary>
        internal static void Tick()
        {
            KeepClip();
            if (busy || !OnlineIslandManager.Instance || !IslandManager.IsInitialized || IslandManager.IsLoading || !Content.Runner.Instance) return;
            byte active = OnlineIslandManager.ActiveIsland;
            var missing = Wanted(active).Where(id => !Loaded.ContainsKey(id)).ToList();
            if (missing.Count == 0) return;
            Content.Runner.Instance.StartCoroutine(LoadLater(missing, generation));
        }

        private static IEnumerator LoadLater(List<byte> ids, int gen)
        {
            busy = true;
            try
            {
                foreach (var id in ids)
                {
                    if (Loaded.ContainsKey(id)) continue;
                    yield return Load(id, gen);
                    if (gen != generation) yield break;
                }
                yield return null;
                yield return null;
                if (gen == generation && OnlineIslandManager.Instance) Focus(OnlineIslandManager.ActiveIsland);
            }
            finally { if (gen == generation) busy = false; }
        }

        // ------------------------------------------------------------------ chegada (gatilho no mar)

        [HarmonyPatch(typeof(IslandSpawner), nameof(IslandSpawner.OnTriggerEnter))]
        private static class Arrive
        {
            private static bool Prefix(IslandSpawner __instance, Collider other)
            {
                try
                {
                    byte idx = R.Get<byte>(__instance, "_islandIndex");
                    if (!Server.Instance || !Server.Instance.IsServerInitialized || OnlineIslandManager.TeleportPlayers ||
                        Time.time - OnlineIslandManager.TimeWhenSwappingIsland < 5f || !other.CompareTag("Player") || !Unlocked(idx))
                        return false;
                    var p = PlayerManager.GetPlayerFromBodyPart(other.transform);
                    if (!p || idx == OnlineIslandManager.ActiveIsland) return false;
                    // sem AllPlayersNearbyCheck: nada e descarregado, quem ficou para tras continua na ilha dele
                    if (OnlineIslandManager.CurMini != byte.MaxValue && SomeoneNear(mini))
                    {
                        // ainda tem gente na mini: ela fica, so a ilha do save muda
                        OnlineIslandManager.Instance._curIsland.Value = idx;
                        Plugin.L.LogInfo($"[mundo] {PersonalNameOf(p)} chegou na ilha {idx} (a mini fica: tem gente nela)");
                        return false;
                    }
                    Plugin.L.LogInfo($"[mundo] {PersonalNameOf(p)} chegou na ilha {idx}");
                    OnlineIslandManager.Instance.SpawnIsland(idx);
                }
                catch (Exception e) { Plugin.L.LogError("[mundo] chegada: " + e); }
                return false;
            }
        }

        private static string PersonalNameOf(Player p)
        {
            try { return Content.PersonalWallet.NameOf(p); } catch { return "#" + p.Owner.ClientId; }
        }

        private static bool SomeoneNear(Spot spot)
        {
            if (spot == null) return false;
            float r = spot.Size + 60f;
            foreach (var p in PlayerManager.Players)
            {
                if (!p || !p.Transform) continue;
                var d = p.Transform.position - spot.Pos;
                d.y = 0f;
                if (d.sqrMagnitude < r * r) return true;
            }
            return false;
        }

        /// <summary>Sem o aviso "o grupo precisa estar junto" ao sair de uma ilha: ninguem precisa mais.</summary>
        [HarmonyPatch(typeof(IslandWarning), "OnTriggerExit")]
        private static class NoWarning
        {
            private static bool Prefix() => false;
        }

        /// <summary>
        /// Teleporte para a ilha que ja e a ativa (cheat, fim de jogo, AutoStart): a SyncVar nao muda, entao o jogo nunca
        /// chegaria ao fim da carga e TeleportPlayers ficaria ligado para sempre (travando as chegadas). Teleporta ja.
        /// </summary>
        [HarmonyPatch(typeof(OnlineIslandManager), nameof(OnlineIslandManager.SpawnIsland))]
        private static class SameIsland
        {
            private static bool Prefix(OnlineIslandManager __instance, byte islandIndex, bool isMini)
            {
                if (!__instance.IsServerInitialized || isMini || !OnlineIslandManager.TeleportPlayers || __instance._activeIsland.Value != islandIndex)
                    return true;
                __instance._curIsland.Value = islandIndex;
                Focus(islandIndex);
                TeleportEveryone();
                OnlineIslandManager.ToggleTeleportPlayers(false);
                return false;
            }
        }

        // ------------------------------------------------------------------ ilha mais perto

        internal static Spot Nearest(Vector3 pos, bool needSpawn = false)
        {
            Spot best = null;
            float bestD = float.MaxValue;
            foreach (var s in All)
            {
                if (!s.Island || (needSpawn && !s.PlayerPoint)) continue;
                var d = s.Pos - pos;
                d.y = 0f;
                float m = d.sqrMagnitude;
                if (m < bestD) { bestD = m; best = s; }
            }
            return best;
        }

        /// <summary>Durante o save/carga dos itens do mundo e o som ambiente: a ilha que o jogo deve enxergar.</summary>
        private static Vector3? Override;

        /// <summary>A posicao que o jogo usava como "a ilha" (IslandPos da ilha ativa): os saves antigos sao relativos a ela.</summary>
        private static Vector3 ActivePos()
        {
            var c = Island.CurIsland;
            if (!c) return Island.IslandPos;
            return c.IsMini ? Island.MiniPos : c.transform.position;
        }

        [HarmonyPatch(typeof(Island), nameof(Island.GetClosestIslandPos))]
        private static class Closest
        {
            private static bool Prefix(Vector3 pos, ref Vector3 __result)
            {
                if (Override.HasValue) { __result = Override.Value; return false; }
                var s = Nearest(pos);
                if (s == null) return true;
                __result = s.Pos;
                return false;
            }
        }

        [HarmonyPatch(typeof(SaveManager), "SaveWorldItems")]
        private static class SaveItems
        {
            private static void Prefix() => Override = ActivePos();
            private static Exception Finalizer(Exception __exception) { Override = null; return __exception; }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.SpawnSavedItem))]
        private static class LoadItems
        {
            private static void Prefix() => Override = ActivePos();
            private static Exception Finalizer(Exception __exception) { Override = null; return __exception; }
        }

        /// <summary>Som ambiente da ilha e do mar: medido da ilha mais perto do jogador, nao da ilha ativa.</summary>
        [HarmonyPatch(typeof(AudioManager), "Update")]
        private static class Ambience
        {
            private static void Prefix(out (Vector3 pos, float size)? __state)
            {
                __state = null;
                var p = Player.LocalPlayer;
                if (!p || !p.Transform) return;
                var s = Nearest(p.Transform.position);
                if (s == null) return;
                __state = (Island.IslandPos, Island.IslandSize);
                Island.IslandPos = s.Pos;
                Island.IslandSize = s.Size;
                Override = s.Pos;
            }

            private static Exception Finalizer(Exception __exception, (Vector3 pos, float size)? __state)
            {
                if (__state.HasValue)
                {
                    Island.IslandPos = __state.Value.pos;
                    Island.IslandSize = __state.Value.size;
                    Override = null;
                }
                return __exception;
            }
        }

        // ------------------------------------------------------------------ spawn e respawn

        /// <summary>
        /// Ilha de spawn para uma posicao. (0,0,0) e "sem posicao" (jogador que ainda nao nasceu, morto carregado do save):
        /// ai vale a ilha ativa, como no jogo.
        /// </summary>
        private static Spot SpawnFor(Vector3 pos)
        {
            if (pos.sqrMagnitude < 1f) return null;
            return Nearest(pos, true);
        }

        /// <summary>Respawn, itens que voltam ao jogador e reposicao do barco: no spawn da ilha mais perto de onde estava.</summary>
        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.GetPlayerSpawnPos))]
        private static class PlayerSpawnPos
        {
            private static bool Prefix(Vector3 pos, ref Vector3 __result)
            {
                var t = SpawnFor(pos)?.PlayerPoint;
                if (!t) return true;
                __result = t.position;
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.GetPlayerSpawnRot))]
        private static class PlayerSpawnRot
        {
            private static bool Prefix(Vector3 pos, ref float __result)
            {
                var t = SpawnFor(pos)?.PlayerPoint;
                if (!t) return true;
                __result = t.eulerAngles.y;
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.GetBoatSpawnPos))]
        private static class BoatSpawnPos
        {
            private static bool Prefix(Vector3 pos, ref Vector3 __result)
            {
                var t = SpawnFor(pos)?.BoatPoint;
                if (!t) return true;
                __result = t.position;
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnManager), nameof(SpawnManager.GetBoatSpawnRot))]
        private static class BoatSpawnRot
        {
            private static bool Prefix(Vector3 pos, ref Quaternion __result)
            {
                var t = SpawnFor(pos)?.BoatPoint;
                if (!t) return true;
                __result = t.rotation;
                return false;
            }
        }
    }
}
