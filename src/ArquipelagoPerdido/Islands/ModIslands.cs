using System;
using System.Collections;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Islands
{
    internal sealed class IslandDef
    {
        public byte Id;              // ID de ilha do jogo (byte da SyncVar _activeIsland)
        public string Key;           // recife | geleira | cemiterio
        public string NamePt, NameEn;
        public Vector3 WorldPos;
        public byte NeedsMaxIsland;  // OnlineIslandManager.MaxIslandUnlocked minimo (progresso do jogo)
        public float Size = 60f;
        public byte NeedsBoss;       // ID do chefe do mod que precisa ter morrido neste save (0 = nenhum)
        public Color DotColor = Color.white;
        public Action<IslandBuild> Populate; // NPCs, lojas, chefes (Content)
    }

    /// <summary>Contexto da montagem de uma ilha.</summary>
    internal sealed class IslandBuild
    {
        public IslandDef Def;
        public HtfmModel Model;
        public Transform Root;
        public Scene Scene;

        public bool TryMarker(string name, out Vector3 pos, out Quaternion rot)
        {
            if (Model.TryMarker(name, out var m)) { pos = m.Pos; rot = m.Rot; return true; }
            pos = Vector3.zero; rot = Quaternion.identity; return false;
        }

        /// <summary>Cria um objeto filho da ilha na posicao (local) de um marcador.</summary>
        public Transform At(string marker, string name, Vector3 offset = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root, false);
            if (TryMarker(marker, out var p, out var r)) { go.transform.localPosition = p + r * offset; go.transform.localRotation = r; }
            else Plugin.L.LogWarning($"[ilha {Def.Key}] marcador '{marker}' nao existe");
            return go.transform;
        }

        /// <summary>Instancia um molde (template) da ilha do jogo no marcador.</summary>
        public T Place<T>(T template, string marker, Vector3 offset = default, float extraRotY = 0f) where T : Component
        {
            var c = Object.Instantiate(template, Root, false);
            if (TryMarker(marker, out var p, out var r))
            {
                c.transform.localPosition = p + r * offset;
                c.transform.localRotation = r * Quaternion.Euler(0, extraRotY, 0);
            }
            else Plugin.L.LogWarning($"[ilha {Def.Key}] marcador '{marker}' nao existe");
            return c;
        }
    }

    internal static class ModIslands
    {
        public static readonly List<IslandDef> All = new List<IslandDef>();
        public static readonly Dictionary<byte, IslandDef> ById = new Dictionary<byte, IslandDef>();

        /// <summary>
        /// Ilha do mod em foco (a ilha ativa do jogo, se for do mod; senao default). No mundo aberto (1.3.0) as tres
        /// ficam montadas ao mesmo tempo: todas estao em <see cref="Built"/>.
        /// </summary>
        public static Scene CurScene;
        public static IslandDef CurDef;
        public static IslandBuild CurBuild;

        /// <summary>Ilhas do mod montadas agora, por ID.</summary>
        public static readonly Dictionary<byte, IslandBuild> Built = new Dictionary<byte, IslandBuild>();

        public const byte FirstId = 40;

        public static void Define()
        {
            if (All.Count > 0) return;
            Add(new IslandDef
            {
                Id = FirstId, Key = "recife", NamePt = "Recife Coral", NameEn = "Coral Reef",
                WorldPos = new Vector3(900f, 0f, 700f), NeedsMaxIsland = 5, DotColor = new Color(1f, 0.55f, 0.6f), Size = 80f, // remodelada: ~63 x 55 m de areia
            });
            Add(new IslandDef
            {
                Id = FirstId + 1, Key = "geleira", NamePt = "Geleira do Norte", NameEn = "Northern Glacier",
                WorldPos = new Vector3(-1100f, 0f, 1200f), NeedsMaxIsland = 5, NeedsBoss = 204, DotColor = new Color(0.6f, 0.9f, 1f), Size = 100f,
            });
            Add(new IslandDef
            {
                Id = FirstId + 2, Key = "cemiterio", NamePt = "Cemiterio de Navios", NameEn = "Shipwreck Graveyard",
                WorldPos = new Vector3(1000f, 0f, -1000f), NeedsMaxIsland = 5, NeedsBoss = 214, Size = 96f, DotColor = new Color(0.55f, 1f, 0.6f),
            });
        }

        private static void Add(IslandDef d) { All.Add(d); ById[d.Id] = d; }

        public static bool IsMod(byte id) => ById.ContainsKey(id);

        public static IslandDef ByKey(string key) => All.Find(d => d.Key == key);

        /// <summary>A ilha do mod montada com essa chave (recife | geleira | cemiterio), ou null.</summary>
        public static IslandBuild BuiltKey(string key)
        {
            foreach (var b in Built.Values)
                if (b.Def.Key == key) return b;
            return null;
        }

        /// <summary>Ilha do mod montada mais perto de <paramref name="pos"/> (ate <paramref name="range"/> metros), ou null.</summary>
        public static IslandDef NearestDef(Vector3 pos, float range = 400f)
        {
            IslandDef best = null;
            float bestD = range * range;
            foreach (var b in Built.Values)
            {
                var d = b.Def.WorldPos - pos;
                d.y = 0f;
                if (d.sqrMagnitude < bestD) { bestD = d.sqrMagnitude; best = b.Def; }
            }
            return best;
        }

        /// <summary>
        /// Progressao como no jogo base (a proxima ilha abre depois do chefe): Recife depois do jogo base (Vulcao liberado),
        /// Geleira depois da Jamanta, Cemiterio depois da Coruja. Com cheats (DevMode) tudo aberto.
        /// </summary>
        public static bool IsUnlocked(IslandDef d) => IsUnlocked(d, false);

        public static bool IsUnlocked(IslandDef d, bool ignoreCheats)
        {
            if (!OnlineIslandManager.Instance) return false;
            if (ClientSettings.CheatsEnabled && !ignoreCheats) return true;
            if (OnlineIslandManager.MaxIslandUnlocked < d.NeedsMaxIsland) return false;
            return d.NeedsBoss == 0 || Content.Progress.Killed(d.NeedsBoss);
        }

        public static bool IsModScene(Scene s) => s.IsValid() && CurScene.IsValid() && s == CurScene;

        public static float WaterY
        {
            get
            {
                try { return WaterManager.WaterHeight; } catch { return -1f; }
            }
        }

        // ------------------------------------------------------------------ montagem

        public static IEnumerator BuildRoutine(byte id)
        {
            var def = ById[id];
            HtfmModel model = null;
            try { model = Htfm.Load("island_" + def.Key); }
            catch (Exception e) { Plugin.L.LogError($"[ilha {def.Key}] modelo: {e}"); }
            if (model == null) yield break;

            var scene = SceneManager.CreateScene("Arq_" + def.Key + "_" + Time.frameCount);
            var rootGo = new GameObject("IslandHolder");
            rootGo.SetActive(false);
            SceneManager.MoveGameObjectToScene(rootGo, scene);
            var root = rootGo.transform;
            root.position = new Vector3(def.WorldPos.x, WaterY, def.WorldPos.z);
            var b = new IslandBuild { Def = def, Model = model, Root = root, Scene = scene };
            try
            {
                Build(b);
            }
            catch (Exception e)
            {
                Plugin.L.LogError($"[ilha {def.Key}] falha na montagem: {e}");
            }
            CurScene = scene;
            CurDef = def;
            CurBuild = b;
            Built[id] = b;
            rootGo.SetActive(true);
            yield return null;
            Plugin.L.LogInfo($"[ilha {def.Key}] montada em {root.position}");
        }

        private static void Build(IslandBuild b)
        {
            var def = b.Def;
            var level = LayerMask.NameToLayer("Level");
            var mesh = Htfm.Spawn(b.Model, b.Root, level);
            mesh.name = "Meshes";
            // 1.2.3: cenario com a tag do jogo ("Level"), como nas ilhas dele. Sem ela o ProjectileManager nao pousava
            // nada no chao (flecha/virote cravado, marca de bala) e o projetil sumia em silencio
            foreach (var col in mesh.GetComponentsInChildren<Collider>(true)) col.gameObject.tag = "Level";

            // Island (tamanho/posicao para o jogo) + superficie de passos
            var mgr = new GameObject("IslandManager");
            mgr.transform.SetParent(b.Root, false);
            var island = mgr.AddComponent<Island>();
            R.Set(island, "_islandSize", def.Size);
            var surf = mgr.AddComponent<SurfaceManager>();
            R.Set(surf, "_surfaceTypes", Array.CreateInstance(AccessHelper.NestedType(typeof(SurfaceManager), "SurfaceType"), 0));

            // SpawnManager: ponto do jogador e do barco
            var smGo = new GameObject("SpawnManager");
            smGo.transform.SetParent(b.Root, false);
            var player = b.At("player_spawn", "PlayerSpawnPoint", new Vector3(0, 1.2f, 0));
            player.SetParent(smGo.transform, true);
            var boat = b.At("boat_spawn", "BoatSpawnPoint");
            boat.SetParent(smGo.transform, true);
            var bp = boat.position; bp.y = WaterY; boat.position = bp;
            var sm = smGo.AddComponent<SpawnManager>();
            R.Set(sm, "_connectedIsland", island);
            R.Set(sm, "_playerSpawnPoint", player);
            R.Set(sm, "_boatSpawnPoint", boat);
            var tmplSm = Templates.FindComponent<SpawnManager>();
            if (tmplSm) R.Set(sm, "_boatPrefab", R.Get<Boat>(tmplSm, "_boatPrefab"));
            else Plugin.L.LogWarning("[ilha] sem molde de SpawnManager: o barco nao sera criado aqui");

            // Gaivotas e mariscos (geradores do jogo)
            var gull = Templates.Find("CreatureSpawners/SeagullSpawner");
            if (gull) b.Place(gull, "spawn_birds");
            var clam = Templates.Find("CreatureSpawners/ClamSpawner");
            if (clam)
            {
                var s1 = b.Place(clam, "spawn_beach_1", new Vector3(0, 2f, 0));
                var s2 = b.Place(clam, "spawn_beach_2", new Vector3(0, 2f, 0));
                // Geleira: no lugar dos mariscos, dois bandos de pinguins
                if (def.Key == "geleira")
                    foreach (var s in new[] { s1, s2 })
                        try { Content.Penguins.MakeFlock(s, s.position - Vector3.up * 2f); }
                        catch (Exception e) { Plugin.L.LogError("[pinguim] bando: " + e); }
            }

            ModSounds.AttachAmbience(b.Root, def.Key);
            try { def.Populate?.Invoke(b); }
            catch (Exception e) { Plugin.L.LogError($"[ilha {def.Key}] conteudo: {e}"); }
            // 1.2.4: nos de coleta de tempero (corais do Recife, pimenteira do Cemiterio)
            try { SpiceNode.Build(b); }
            catch (Exception e) { Plugin.L.LogError($"[ilha {def.Key}] coletas de tempero: {e}"); }
        }
    }

    internal static class AccessHelper
    {
        public static Type NestedType(Type t, string name) =>
            t.GetNestedType(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
    }
}
