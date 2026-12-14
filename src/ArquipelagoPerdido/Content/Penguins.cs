using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Pinguins de praia da Geleira, no lugar dos mariscos. O item e um clone do marisco do jogo (criatura de vida 0:
    /// pega com a mao, come, vende), com o visual do pinguim em partes (critter_pinguim.htfm) e o PenguinLife, que
    /// anda em bando, foge para o mar quando ve alguem comendo um deles e volta depois.
    /// Cada gerador de mariscos da Geleira vira um bando (PenguinFlock).
    /// </summary>
    internal static class Penguins
    {
        public const byte Id = 215;
        public const string Model = "critter_pinguim";
        public const int Worth = 0;   // 1.2.3: sem valor (nasce sozinho no bando; vender virava dinheiro de graca)
        public const int PerFlock = 5;
        public const float RespawnDelay = 45f;

        public static Item Prefab;
        internal static float Height = 0.75f;   // do modelo (bounds)
        internal static float Center = 0.375f;  // altura do centro do corpo (origem do item) acima dos pes

        // ------------------------------------------------------------------ registro (junto com as armas)

        public static int Register(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet)
        {
            if (!nameTo.TryGetValue("clam", out var clam) || !(clam is Creature))
            {
                Plugin.L.LogWarning("[pinguim] marisco do jogo (Clam) nao achado: sem pinguins");
                return 0;
            }
            if (!Htfm.Exists(Model))
            {
                Plugin.L.LogWarning($"[pinguim] modelo {Model} ausente: sem pinguins");
                return 0;
            }
            var c = Holder.Clone((Creature)clam, "ArqPinguimDePraia");
            R.Set(typeof(Item), c, "_id", Id);
            R.Set(typeof(Item), c, "_worth", Worth);
            R.Set(typeof(Item), c, "_currency", Currency.Dollar);
            R.Set(typeof(Item), c, "_nameLocalized", ModText.Make("Pinguim", "Penguin"));
            ModText.ItemNames[Id] = ("Pinguim", "Penguin");
            R.Set(typeof(Item), c, "_weight", 4.2f);
            R.Set(typeof(Creature), c, "_skipRandomizedWeight", false); // cada pinguim tem um peso, e o preco acompanha
            R.Set(typeof(Creature), c, "_fullnessToRestore", 45);
            R.Set(typeof(Creature), c, "_hpToRestore", 30);
            R.Set(typeof(Creature), c, "_bloodSizeMulti", 0.6f);

            BuildVisual(c);
            c.gameObject.AddComponent<PenguinLife>();

            Prefab = c;
            ModContent.WarnIfTaken(allItems, Id, "pinguim de praia");
            allItems[Id] = c;
            idTo[Id] = c;
            nameTo[c.name.ToLower()] = c;
            var nob = c.GetComponent<NetworkObject>();
            if (nob) addNet(nob);
            Plugin.L.LogInfo($"[pinguim] registrado: id {Id}, {Height:0.00} m, vale ${Worth}");
            return 1;
        }

        /// <summary>
        /// Visual em partes com pivos (cabeca, asas e pes giram no PenguinLife). A origem do item fica no centro do corpo
        /// (o pinguim e segurado e comido por ali); o visual desce ate os pes.
        ///   Vis (centro: gira inteiro para nadar de barriga) / Pes (no chao) / corpo / cabeca_piv, asa_e_piv, asa_d_piv
        ///                                                    / pe_e_piv, pe_d_piv
        /// </summary>
        private static void BuildVisual(Item c)
        {
            var model = Htfm.Load(Model);
            var b = model.Raw.bounds;
            if (b != null) Height = b.max[1] - b.min[1];
            Center = Height * 0.5f;
            var mat = ModMaterials.For("default");
            var parts = model.Parts.ToDictionary(p => p.part.name, p => p.mesh);
            Vector3 M(string name, Vector3 fallback) => model.TryMarker(name, out var m) ? m.Pos : fallback;

            // o marisco: esconde a malha, a caixa de colisao vira o corpo do pinguim
            var renderers = R.Get<List<Renderer>>(typeof(Item), c, "_renderers");
            foreach (var r in renderers.Where(r => r).ToList())
            {
                var mf = r.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r);
                if (mf) Object.DestroyImmediate(mf);
            }
            renderers.Clear();
            foreach (var col in R.Get<Collider[]>(typeof(Item), c, "_worldColliders"))
            {
                if (!(col is BoxCollider bc)) continue;
                var t = bc.transform;
                if (t != c.transform) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one; }
                float w = b != null ? (b.max[0] - b.min[0]) * 0.78f : 0.33f;
                float d = b != null ? (b.max[2] - b.min[2]) * 0.72f : 0.3f;
                float zc = b != null ? (b.max[2] + b.min[2]) * 0.5f + 0.02f : 0f;
                bc.center = new Vector3(0f, 0f, zc);
                bc.size = new Vector3(w, Height * 0.96f, d);
            }
            var pick = R.Get<Collider>(typeof(Item), c, "_pickUpCollider") as SphereCollider;
            if (pick) { pick.center = Vector3.zero; pick.radius = Center * 1.1f; }

            var vis = new GameObject("PinguimVis").transform;
            vis.SetParent(c.transform, false);
            var feet = new GameObject("Pes").transform;
            feet.SetParent(vis, false);
            feet.localPosition = new Vector3(0f, -Center, 0f);
            var body = Pivot("corpo_piv", feet, Vector3.zero);
            Part("corpo", body, Vector3.zero);
            var headPos = M("piv_cabeca", new Vector3(0f, Height * 0.63f, 0f));
            var head = Pivot("cabeca_piv", body, headPos);
            Part("cabeca", head, headPos);
            Part("olhos", head, headPos);
            var x = Part("olhos_x", head, headPos);
            if (x) x.SetActive(false);
            foreach (var (n, piv) in new[] { ("asa_e", "piv_asa_e"), ("asa_d", "piv_asa_d") })
            {
                var pp = M(piv, Vector3.zero);
                Part(n, Pivot(n + "_piv", body, pp), pp);
            }
            foreach (var (n, piv) in new[] { ("pe_e", "piv_pe_e"), ("pe_d", "piv_pe_d") })
            {
                var pp = M(piv, Vector3.zero);
                Part(n, Pivot(n + "_piv", feet, pp), pp);
            }

            // malha unica (inventario, icone), sem os olhos em X
            var ci = model.Parts.Where(p => p.part.name != "olhos_x")
                .Select(p => new CombineInstance { mesh = p.mesh, transform = Matrix4x4.Translate(new Vector3(0f, -Center, 0f)) }).ToArray();
            var inv = new Mesh { name = "Arq_" + Model };
            inv.CombineMeshes(ci, true, true);
            inv.RecalculateBounds();
            R.Set(typeof(Item), c, "_mesh", inv);
            R.Set(typeof(Item), c, "_inventoryMeshScale", 0.5f);
            R.Set(typeof(Item), c, "_inventoryMeshRot", new Vector3(0f, 200f, 0f));
            R.Set(typeof(Item), c, "_inventoryMeshPos", Vector3.zero);
            R.Set(typeof(Item), c, "_modelHeight", Center + 0.03f);
            R.Set(typeof(Item), c, "_hoverTextOffset", Center + 0.2f);
            R.Set(typeof(Item), c, "_heldPos", new Vector3(0.2f, -0.35f, -0.85f));
            R.Set(typeof(Item), c, "_heldRot", new Vector3(0f, 200f, 0f));
            R.Set(typeof(Creature), c, "_eatPos", new Vector3(0f, -0.38f, -1.25f));
            R.Set(typeof(Creature), c, "_eatRot", new Vector3(0f, 180f, 0f));
            R.Set(typeof(Item), c, "_holdBobMulti", 0.6f);

            Transform Pivot(string name, Transform parent, Vector3 modelPos)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                // posicao do pivo relativa ao pivo do pai (todos medidos no espaco do modelo, pes na origem)
                t.localPosition = modelPos - ModelPosOf(parent);
                return t;
            }

            GameObject Part(string name, Transform pivot, Vector3 pivotModelPos)
            {
                if (!parts.TryGetValue(name, out var mesh)) { Plugin.L.LogWarning($"[pinguim] parte {name} ausente"); return null; }
                var go = new GameObject(name);
                go.layer = c.gameObject.layer;
                go.transform.SetParent(pivot, false);
                go.transform.localPosition = -pivotModelPos;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                renderers.Add(mr);
                return go;
            }

            // posicao no espaco do modelo (pes na origem) de um pivo ja criado: soma das posicoes locais ate "Pes"
            Vector3 ModelPosOf(Transform t)
            {
                var p = Vector3.zero;
                for (; t && t.name != "Pes"; t = t.parent) p += t.localPosition;
                return p;
            }
        }

        // ------------------------------------------------------------------ geradores da Geleira

        /// <summary>Troca o marisco do gerador pelo pinguim e faz do gerador um bando.</summary>
        public static void MakeFlock(Component spawner, Vector3 home)
        {
            if (!Prefab || !spawner) return;
            var sp = spawner.GetComponent<ItemSpawner>();
            if (!sp) { Plugin.L.LogWarning("[pinguim] gerador sem ItemSpawner"); return; }
            R.Set(sp, "_itemToSpawn", Prefab);
            R.Set(sp, "_spawnsDeadCreature", true); // vida 0, como o marisco: senao o gerador nunca para de criar
            R.Set(sp, "_maxItemsSpawned", PerFlock);
            R.Set(sp, "_spawnCount", PerFlock);
            R.Set(sp, "_spawnDelay", RespawnDelay);
            R.Set(sp, "_spawnInstant", true);
            R.Set(sp, "_onlySpawnOnce", false);
            R.Set(sp, "_multiplyWithPlayers", false);
            var f = spawner.gameObject.AddComponent<PenguinFlock>();
            f.Home = home;
            Plugin.L.LogInfo($"[pinguim] bando em {home}");
        }

        // ------------------------------------------------------------------ alarme: alguem comendo um pinguim

        /// <summary>No servidor: quem enxerga o jogador comendo avisa o bando, que corre para o mar.</summary>
        internal static void Alarm(Player eater, Item eaten)
        {
            if (!eater) return;
            var origin = eater.CamObject ? eater.CamObject.position : eater.transform.position + Vector3.up * 1.5f;
            var alarmed = new HashSet<PenguinFlock>();
            int seen = 0;
            foreach (var p in PenguinLife.All.ToArray())
            {
                if (!p || p.Item == eaten || p.IsHeld) continue;
                var pet = p.GetComponent<PenguinPet>();
                if (pet && pet.Tamed) continue;
                if (!p.Sees(origin)) continue;
                seen++;
                if (p.Flock) alarmed.Add(p.Flock);
                else p.StartFlee(origin, 0f);
            }
            foreach (var f in alarmed) f.Flee(origin);
            if (seen > 0) Plugin.L.LogInfo($"[pinguim] {seen} viram {eater.name} comendo um pinguim: {alarmed.Count} bando(s) fugindo");
        }

        [HarmonyPatch(typeof(PlayerEating), nameof(PlayerEating.ServerSetEating))]
        private static class EatingPatch
        {
            private static void Postfix(PlayerEating __instance, bool isEating)
            {
                if (!isEating) return;
                try
                {
                    var player = R.Get<Player>(typeof(PlayerEating), __instance, "_player");
                    var held = player ? player.Holding.HeldItem : null;
                    if (held && held.ID == Id) Alarm(player, held);
                }
                catch (Exception e) { Plugin.L.LogWarning("[pinguim] alarme: " + e.Message); }
            }
        }
    }

    /// <summary>Bando de pinguins de um gerador. No servidor, o ponto de encontro passeia pela praia.</summary>
    internal sealed class PenguinFlock : MonoBehaviour
    {
        internal static readonly List<PenguinFlock> All = new List<PenguinFlock>();

        public Vector3 Home;
        public Vector3 Anchor;
        public float AlarmUntil;
        private float _next;
        private bool _hasAnchor;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Update()
        {
            if (!(Server.Instance && Server.Instance.IsServerInitialized)) return;
            if (!_hasAnchor) { Anchor = Ground(Home) ?? Home; _hasAnchor = true; _next = Time.time + 4f; }
            if (Time.time < _next) return;
            _next = Time.time + UnityEngine.Random.Range(9f, 18f);
            // o bando espera quem ficou para tras antes de mudar de lugar
            int n = 0, far = 0;
            foreach (var p in PenguinLife.All)
            {
                if (!p || p.Flock != this || p.IsHeld || p.ModeName != "Wander") continue;
                var pet = p.GetComponent<PenguinPet>();
                if (pet && pet.Tamed) continue;
                n++;
                var d = p.transform.position - Anchor; d.y = 0f;
                if (d.sqrMagnitude > 4f * 4f) far++;
            }
            if (n > 0 && far * 2 > n) { _next = Time.time + 3f; return; }
            // passeia: ponto novo de areia seca perto do atual (o bando vai andando junto pela praia)
            for (int i = 0; i < 16; i++)
            {
                var r = UnityEngine.Random.insideUnitCircle * 4.5f;
                var p = Ground(Anchor + new Vector3(r.x, 0f, r.y));
                if (p == null || (p.Value - Home).sqrMagnitude > 11f * 11f) continue;
                Anchor = p.Value;
                break;
            }
        }

        /// <summary>Chao seco (acima da agua) embaixo do ponto, ou null.</summary>
        internal static Vector3? Ground(Vector3 p)
        {
            if (!Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out var hit, 30f, GameInfo.LevelLayer)) return null;
            if (hit.point.y < WaterManager.GetWaterHeight(hit.point) + 0.25f) return null;
            if (hit.normal.y < 0.8f) return null; // muito inclinado
            return hit.point;
        }

        internal void Flee(Vector3 threat)
        {
            AlarmUntil = Time.time + 2f;
            foreach (var p in PenguinLife.All)
                if (p && p.Flock == this && !p.IsHeld)
                    p.StartFlee(threat, UnityEngine.Random.Range(0f, 0.7f));
        }
    }
}
