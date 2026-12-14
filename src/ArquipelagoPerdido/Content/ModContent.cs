using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    internal sealed class CreatureDef
    {
        public string Key;            // nome do modelo (fish_<key>.htfm / boss_<key>.htfm)
        public string BaseName;       // prefab do jogo (Resources/Items)
        public byte Id;
        public string Pt, En;
        public int Worth;
        public BossType Boss = BossType.None;
        public float ExtraScale = 1f; // escala extra (chefoes gigantes)
        public float Fat = 1f;        // modelo mais gordo que o peixe base: engorda as caixas de colisao (altura/largura)
        public float HpMul = 1f;
        public float BossTime;        // segundos de luta antes do chefe ir embora (0 = o do peixe base)
        public bool Drip = true;      // tem versao "estilosa"
        public bool Reels = true;     // aparece nos rolos do jackpot (os 5 simbolos de cada ilha ficam os mesmos de antes)
        public string ModelFile;      // padrao: fish_<key>
        public Creature Prefab;       // preenchido no registro
    }

    internal sealed class BaitDef
    {
        public string Key, BaseName, Pt, En, DescPt, DescEn;
        public int Cost;
        public float Lost = 30f;
        public (string creature, float weight)[] Weights;
        public BaitInfo Info;
    }

    /// <summary>Registro dos itens/criaturas/iscas do mod. Mesma ordem em todos os computadores (rede).</summary>
    internal static class ModContent
    {
        public static readonly List<CreatureDef> Creatures = new List<CreatureDef>
        {
            // ---- Recife Coral
            new CreatureDef { Key = "leao", BaseName = "Red Snapper", Id = 200, Pt = "Peixe-leão", En = "Lionfish", Worth = 1900 },
            new CreatureDef { Key = "cirurgiao", BaseName = "Angelfish", Id = 201, Pt = "Cirurgião-patela", En = "Blue Tang", Worth = 1400 },
            new CreatureDef { Key = "moreia", BaseName = "Eel", Id = 202, Pt = "Moreia-pintada", En = "Spotted Moray", Worth = 2400 },
            // 1.2.0: mais variedade no Recife (fora do jackpot, que mantem os 5 simbolos)
            new CreatureDef { Key = "borboleta", BaseName = "Angelfish", Id = 205, Pt = "Peixe-borboleta", En = "Butterflyfish", Worth = 1600, Reels = false },
            new CreatureDef { Key = "trombeta", BaseName = "Gar", Id = 206, Pt = "Peixe-trombeta", En = "Trumpetfish", Worth = 2100, Reels = false },
            new CreatureDef { Key = "garoupa", BaseName = "Amberjack", Id = 207, Pt = "Garoupa-coral", En = "Coral Grouper", Worth = 2800, Reels = false },
            new CreatureDef { Key = "barracuda", BaseName = "Tuna", Id = 203, Pt = "Barracuda-Rei", En = "King Barracuda", Worth = 6000, Boss = BossType.Mini, Drip = false },
            new CreatureDef { Key = "jamanta", BaseName = "Manta", Id = 204, Pt = "Jamanta-Trovão", En = "Thunder Manta", Worth = 30000, Boss = BossType.Boss, ExtraScale = 1.4f, HpMul = 6.2f, BossTime = 300f, Drip = false, ModelFile = "boss_jamanta" },
            // ---- Geleira do Norte
            new CreatureDef { Key = "gelo", BaseName = "Char", Id = 210, Pt = "Peixe-gelo", En = "Icefish", Worth = 2600 },
            new CreatureDef { Key = "pinguim", BaseName = "Bass", Id = 211, Pt = "Peixe-pinguim", En = "Penguin Fish", Worth = 3200 },
            new CreatureDef { Key = "groenlandia", BaseName = "Dogfish", Id = 212, Pt = "Tubarão-da-Groenlândia", En = "Greenland Shark", Worth = 4200 },
            new CreatureDef { Key = "narval", BaseName = "Goblin Shark", Id = 213, Pt = "Narval Bravo", En = "Angry Narwhal", Worth = 14000, Boss = BossType.Mini, Drip = false, Fat = 1.3f },
            new CreatureDef { Key = "coruja", BaseName = "Albatross", Id = 214, Pt = "Coruja-das-Neves", En = "Snow Owl", Worth = 50000, Boss = BossType.Boss, ExtraScale = 1.15f, HpMul = 7.5f, BossTime = 420f, Drip = false, ModelFile = "boss_coruja" },
            // ---- Cemiterio de Navios
            new CreatureDef { Key = "esqueleto", BaseName = "Piranha", Id = 220, Pt = "Piranha-Esqueleto", En = "Skeleton Piranha", Worth = 4500 },
            new CreatureDef { Key = "pirata", BaseName = "Cod", Id = 221, Pt = "Bacalhau-Pirata", En = "Pirate Cod", Worth = 3800 },
            new CreatureDef { Key = "dobrao", BaseName = "Bluegill", Id = 222, Pt = "Peixe-Dobrão", En = "Doubloon Fish", Worth = 7500 },
            new CreatureDef { Key = "orca", BaseName = "Blue Shark", Id = 223, Pt = "Orca-Mirim", En = "Little Orca", Worth = 16000, Boss = BossType.Mini, Drip = false, Fat = 1.3f },
            new CreatureDef { Key = "fantasma", BaseName = "Goblin Shark", Id = 224, Pt = "Tubarão-Fantasma", En = "Ghost Shark", Worth = 24000, Boss = BossType.Mini, Drip = false },
            new CreatureDef { Key = "megalodon", BaseName = "Blue Shark", Id = 225, Pt = "Espectro do Megalodon", En = "Megalodon Wraith", Worth = 90000, Boss = BossType.Boss, ExtraScale = MegalodonBody.Scale, HpMul = 31.5f, BossTime = 360f, Drip = false },
        };

        public static readonly List<BaitDef> Baits = new List<BaitDef>
        {
            // ---- Recife Coral
            new BaitDef { Key = "coral", BaseName = "Standard Lure", Pt = "Isca de Coral", En = "Coral Lure", Cost = 700,
                DescPt = "Fisga os peixes do Recife Coral.", DescEn = "Hooks the Coral Reef fish.",
                Weights = new[] { ("leao", 10f), ("cirurgiao", 12f), ("moreia", 6f), ("borboleta", 10f), ("trombeta", 7f), ("garoupa", 5f), ("barracuda", 0.6f) } },
            new BaitDef { Key = "ourico", BaseName = "Standard Lure", Pt = "Ouriço-Isca", En = "Urchin Bait", Cost = 3000, Lost = 100f,
                DescPt = "A Barracuda-Rei não resiste a um ouriço.", DescEn = "The King Barracuda can't resist an urchin.",
                Weights = new[] { ("barracuda", 10f), ("moreia", 2f) } },
            new BaitDef { Key = "trovao", BaseName = "Standard Boss Lure", Pt = "Isca Trovão", En = "Thunder Bait", Cost = 8000, Lost = 100f,
                DescPt = "Dizem que atrai a Jamanta-Trovão.", DescEn = "They say it attracts the Thunder Manta.",
                Weights = new[] { ("jamanta", 10f) } },
            // ---- Geleira do Norte
            new BaitDef { Key = "congelada", BaseName = "Professional Lure", Pt = "Isca Congelada", En = "Frozen Lure", Cost = 1400,
                DescPt = "Fisga os peixes da Geleira do Norte.", DescEn = "Hooks the Northern Glacier fish.",
                Weights = new[] { ("gelo", 12f), ("pinguim", 9f), ("groenlandia", 6f), ("narval", 0.6f) } },
            new BaitDef { Key = "krill", BaseName = "Professional Lure", Pt = "Bola de Krill", En = "Krill Ball", Cost = 6000, Lost = 100f,
                DescPt = "Krill congelado: o Narval Bravo vem correndo.", DescEn = "Frozen krill: the Angry Narwhal comes charging.",
                Weights = new[] { ("narval", 10f), ("groenlandia", 2f) } },
            // ---- Cemiterio de Navios
            new BaitDef { Key = "fantasma", BaseName = "Scientific Lure", Pt = "Isca Fantasma", En = "Ghost Lure", Cost = 2500,
                DescPt = "Fisga os peixes do Cemitério de Navios.", DescEn = "Hooks the Shipwreck Graveyard fish.",
                Weights = new[] { ("esqueleto", 10f), ("pirata", 10f), ("dobrao", 5f), ("orca", 0.6f), ("fantasma", 0.3f) } },
            new BaitDef { Key = "moeda", BaseName = "Scientific Lure", Pt = "Dobrão Amaldiçoado", En = "Cursed Doubloon", Cost = 12000, Lost = 100f,
                DescPt = "Ouro amaldiçoado atrai o que vive no escuro.", DescEn = "Cursed gold draws what lives in the dark.",
                Weights = new[] { ("fantasma", 6f), ("orca", 6f), ("dobrao", 3f) } },
            new BaitDef { Key = "carcaca", BaseName = "Professional Boss Lure", Pt = "Carcaça Assombrada", En = "Haunted Carcass", Cost = 20000, Lost = 100f,
                DescPt = "Lance no mar junto ao cais do Cemitério de Navios. O dono da mandíbula virá buscá-la.", DescEn = "Cast off the Shipwreck Graveyard pier to summon the ghost that once wore those jaws.",
                Weights = new[] { ("megalodon", 10f) } },
        };

        public static readonly Dictionary<string, CreatureDef> ByKey = new Dictionary<string, CreatureDef>();
        public static readonly Dictionary<string, BaitDef> BaitByKey = new Dictionary<string, BaitDef>();
        private static readonly List<NetworkObject> NetPrefabs = new List<NetworkObject>();
        private static bool _registered, _netRegistered;

        public static CreatureDef C(string key) => ByKey.TryGetValue(key, out var d) ? d : null;
        public static BaitInfo Bait(string key) => BaitByKey.TryGetValue(key, out var d) ? d.Info : null;

        // ------------------------------------------------------------------ registro (GameInfo.Awake)

        [HarmonyPatch(typeof(GameInfo), "Awake")]
        private static class AfterGameInfo
        {
            [HarmonyPriority(Priority.Low)]
            private static void Postfix()
            {
                try { Register(); }
                catch (Exception e) { Plugin.L.LogError("[conteudo] falha no registro: " + e); }
                Runner.Ensure();
            }
        }

        private static void Register()
        {
            if (_registered) return;
            _registered = true;
            var allItems = R.GetStatic<Dictionary<byte, Item>>(typeof(GameInfo), "_allItems");
            var idTo = R.GetStatic<Dictionary<byte, Item>>(typeof(GameInfo), "_idToSpawnable");
            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            var journal = R.GetStatic<List<Creature>>(typeof(GameInfo), "_allCreatures");

            int ok = 0;
            foreach (var d in Creatures)
            {
                try
                {
                    var c = MakeCreature(d, nameTo);
                    if (!c) continue;
                    d.Prefab = c;
                    ByKey[d.Key] = d;
                    WarnIfTaken(allItems, d.Id, d.Key);
                    allItems[d.Id] = c;
                    idTo[d.Id] = c;
                    nameTo[c.name.Replace(" ", "").ToLower()] = c;
                    journal.Add(c);
                    var nob = c.GetComponent<NetworkObject>();
                    if (nob) NetPrefabs.Add(nob);
                    ok++;
                }
                catch (Exception e) { Plugin.L.LogError($"[conteudo] criatura {d.Key}: {e}"); }
            }

            int armas = ModWeapons.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob));
            Plugin.L.LogInfo($"[armas] {armas} armas registradas");
            // pinguim de praia (Geleira): depois das armas, para nao mudar a ordem de rede do que ja existia
            try { Penguins.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[pinguim] registro: " + e); }

            // iscas: no FIM da lista (rede e save usam o indice)
            var baits = R.GetStatic<List<BaitInfo>>(typeof(GameInfo), "_allBaits");
            foreach (var b in Baits)
            {
                try
                {
                    var src = baits.FirstOrDefault(x => x && x.name == b.BaseName);
                    if (!src) { Plugin.L.LogWarning($"[conteudo] isca base '{b.BaseName}' nao existe"); continue; }
                    var bi = Object.Instantiate(src);
                    bi.name = "Arq_" + b.Key;
                    Object.DontDestroyOnLoad(bi);
                    R.Set(bi, "_nameLocalized", ModText.Make(b.Pt, b.En));
                    R.Set(bi, "_descriptionLocalized", ModText.Make(b.DescPt, b.DescEn));
                    R.Set(bi, "_name", b.Pt);
                    R.Set(bi, "_description", b.DescPt);
                    R.Set(bi, "_cost", b.Cost);
                    R.Set(bi, "_lostOnBaitChance", b.Lost);
                    var bm = "bait_" + b.Key;
                    if (Htfm.Exists(bm))
                    {
                        var mesh = Htfm.Load(bm).Combined(1f, null, false);
                        mesh.name = "Arq_" + bm;
                        R.Set(bi, "_mesh", mesh);
                        R.Set(bi, "_meshForNpc", mesh);
                    }
                    var list = new List<ItemInfoWeight>();
                    foreach (var (cr, w) in b.Weights)
                    {
                        Item item = C(cr)?.Prefab;
                        if (!item) item = nameTo.TryGetValue(cr.Replace(" ", "").ToLower(), out var vi) ? vi : null;
                        if (!item) { Plugin.L.LogWarning($"[conteudo] isca {b.Key}: '{cr}' nao existe"); continue; }
                        list.Add(Weight(FishableFor(item), w));
                    }
                    // a primeira entrada define se a isca e de chefe (CreatureManager.FishableIsBoss)
                    R.Set(bi, "_itemWeights", list);
                    baits.Add(bi);
                    b.Info = bi;
                    BaitByKey[b.Key] = b;
                }
                catch (Exception e) { Plugin.L.LogError($"[conteudo] isca {b.Key}: {e}"); }
            }
            try { Upgrades.Extend(allItems.Values); }
            catch (Exception e) { Plugin.L.LogError("[upgrades] " + e); }
            IslandContent.Hook();
            Plugin.L.LogInfo($"[conteudo] {ok} criaturas e {BaitByKey.Count} iscas registradas (iscas no jogo: {baits.Count})");
        }

        /// <summary>
        /// Avisa quando o ID ja pertence a outra coisa (outro mod usando a mesma faixa 200+, ou uma atualizacao do
        /// jogo que cresceu). Em silencio isso vira item trocado e dessincronizacao online.
        /// </summary>
        internal static void WarnIfTaken(Dictionary<byte, Item> allItems, byte id, string key)
        {
            if (allItems.TryGetValue(id, out var dono) && dono)
                Plugin.L.LogWarning($"[conteudo] CONFLITO: o ID {id} ({key}) ja era de '{dono.name}'. " +
                                    "Outro mod usa a mesma faixa; online isso troca itens entre os jogadores.");
        }

        private static readonly Dictionary<Item, Fishable> Fishables = new Dictionary<Item, Fishable>();

        public static Fishable FishableFor(Item item)
        {
            if (Fishables.TryGetValue(item, out var f)) return f;
            f = ScriptableObject.CreateInstance<Fishable>();
            f.name = item.name;
            Object.DontDestroyOnLoad(f);
            R.Set(f, "_itemToSpawn", item);
            Fishables[item] = f;
            return f;
        }

        public static ItemInfoWeight Weight(Fishable f, float w)
        {
            var iw = new ItemInfoWeight();
            R.Set(iw, "fishable", f);
            R.Set(iw, "_weight", w);
            return iw;
        }

        /// <summary>Registra os prefabs no FishNet, depois de todos os outros (mesma ordem em todo peer).</summary>
        public static void RegisterNetwork()
        {
            if (_netRegistered) return;
            var nm = InstanceFinder.NetworkManager;
            if (!nm) return;
            _netRegistered = true;
            var sp = nm.SpawnablePrefabs;
            int before = sp.GetObjectCount();
            foreach (var nob in NetPrefabs) sp.AddObject(nob, false, false);
            sp.InitializePrefabRange(before);
            Plugin.L.LogInfo($"[rede] {NetPrefabs.Count} prefabs do mod registrados ({before} -> {sp.GetObjectCount()})");
        }

        public static bool NetRegistered => _netRegistered;

        // ------------------------------------------------------------------ criaturas

        private static Creature MakeCreature(CreatureDef d, Dictionary<string, Item> nameTo)
        {
            if (!nameTo.TryGetValue(d.BaseName.Replace(" ", "").ToLower(), out var baseItem) || !(baseItem is Creature))
            {
                Plugin.L.LogWarning($"[conteudo] base '{d.BaseName}' nao achada para {d.Key}");
                return null;
            }
            var c = Holder.Clone((Creature)baseItem, "Arq" + Cap(d.Key));
            R.Set(typeof(Item), c, "_id", d.Id);
            R.Set(typeof(Item), c, "_worth", d.Worth);
            // o clone herda a moeda do peixe base: o Char e a Arraia do jogo valem euro (4 a 60), e os valores do mod
            // sao todos em dolar. Sem isto o Peixe-gelo pagava 300 euros (o Char paga 5).
            var herdada = R.Get<Currency>(typeof(Item), c, "_currency");
            if (herdada != Currency.Dollar)
            {
                R.Set(typeof(Item), c, "_currency", Currency.Dollar);
                Plugin.L.LogInfo($"[conteudo] {d.Key}: moeda herdada de {d.BaseName} era {herdada}, agora Dollar");
            }
            R.Set(typeof(Item), c, "_nameLocalized", ModText.Make(d.Pt, d.En));
            ModText.ItemNames[d.Id] = (d.Pt, d.En);
            R.Set(typeof(Creature), c, "_bossType", d.Boss);
            R.Set(typeof(Creature), c, "_excludeFromJournal", false);
            if (Math.Abs(d.HpMul - 1f) > 0.001f)
                R.Set(typeof(Creature), c, "_maxHp", (int)(R.Get<int>(typeof(Creature), c, "_maxHp") * d.HpMul));
            // a Arraia e o Tubarao-azul do jogo dao 180 s; com 52 mil e 72 mil de vida isso pedia 289 e 402 de dano por
            // segundo (a Baleia do jogo pede 111). Se o tempo acaba o chefe some e a isca se perde.
            if (d.BossTime > 0f) R.Set(typeof(Creature), c, "_bossTimeInSeconds", d.BossTime);

            var file = d.ModelFile ?? "fish_" + d.Key;
            if (Htfm.Exists(file)) ApplyModel(c, d, file);
            else Plugin.L.LogWarning($"[conteudo] modelo {file} ausente: {d.Key} fica com a cara do {d.BaseName}");
            return c;
        }

        private static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>Troca a malha do peixe mantendo ossos/colisores/animacao do original.</summary>
        private static void ApplyModel(Creature c, CreatureDef d, string file)
        {
            var renderers = R.Get<List<Renderer>>(typeof(Item), c, "_renderers");
            SkinnedMeshRenderer main = null, drip = null;
            var enableOnShiny = R.Get<GameObject>(typeof(Creature), c, "_enableOnShiny");
            foreach (var r in renderers)
            {
                if (!(r is SkinnedMeshRenderer s)) continue;
                if (enableOnShiny && s.gameObject == enableOnShiny) drip = s;
                else if (!main) main = s;
            }
            if (!main) main = c.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!main) { Plugin.L.LogWarning($"[conteudo] {d.Key}: sem SkinnedMeshRenderer"); return; }

            var baseMesh = main.sharedMesh;
            var model = Htfm.Load(file);
            float k = 1f;
            if (model.Raw.length > 0.01f && baseMesh.bounds.size.x > 0.001f) k = model.Raw.length / baseMesh.bounds.size.x;
            float total = k * d.ExtraScale;

            var mesh = Skinned(model, baseMesh, 1f / k, out var mats);
            main.sharedMesh = mesh;
            main.sharedMaterials = mats.Select(kind => kind == "bone" ? MegalodonBody.Fossil() :
                kind == "specter" ? MegalodonBody.Shroud() : ModMaterials.For(kind)).ToArray();
            main.localBounds = Grow(main.localBounds, 1.6f);
            if (d.Boss != BossType.None) main.updateWhenOffscreen = true; // chefes enormes nao somem na borda da tela
            R.Set(typeof(Item), c, "_mesh", mesh);

            if (drip)
            {
                Mesh dm = mesh;
                if (d.Drip && Htfm.Exists(file + "_drip"))
                {
                    dm = Skinned(Htfm.Load(file + "_drip"), baseMesh, 1f / k, out var dmats);
                    drip.sharedMaterials = dmats.Select(ModMaterials.For).ToArray();
                }
                else drip.sharedMaterials = main.sharedMaterials;
                drip.sharedMesh = dm;
                drip.localBounds = main.localBounds;
                R.Set(typeof(Creature), c, "_dripMesh", dm);
            }

            if (Math.Abs(total - 1f) > 0.01f)
            {
                var armature = main.rootBone ? main.rootBone.parent : null;
                if (armature && armature != c.transform) armature.localScale *= total;
                else if (main.rootBone) main.rootBone.localScale *= total;
                var pick = R.Get<Collider>(typeof(Item), c, "_pickUpCollider") as BoxCollider;
                if (pick) { pick.size *= total; pick.center *= total; }
                foreach (var bc in c.GetComponents<BoxCollider>())
                    if (bc != pick) { bc.size *= total; bc.center *= total; }
                if (d.Id == 225) MegalodonBody.Fit(c, mesh, pick);
                if (d.Fat > 1.01f)
                    foreach (var bc in c.GetComponentsInChildren<BoxCollider>(true))
                        bc.size = new Vector3(bc.size.x, bc.size.y * d.Fat, bc.size.z * d.Fat);
                R.Set(typeof(Item), c, "_hoverTextOffset", R.Get<float>(typeof(Item), c, "_hoverTextOffset") * Mathf.Sqrt(total));
                var invScale = R.Get<float>(typeof(Item), c, "_inventoryMeshScale");
                R.Set(typeof(Item), c, "_inventoryMeshScale", invScale / Mathf.Max(1f, d.ExtraScale * 0.5f));
            }
        }

        private static Bounds Grow(Bounds b, float f) => new Bounds(b.center, b.size * f);

        /// <summary>Malha com submalhas por material e os bindposes do peixe base.</summary>
        private static Mesh Skinned(HtfmModel model, Mesh baseMesh, float scale, out List<string> mats)
        {
            mats = new List<string>();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var subs = new List<List<int>>();
            int jawStart = 0, jawCount = 0, ribStart = 0, ribCount = 0, pupilStart = 0, pupilCount = 0;
            var glow = new List<bool>();
            foreach (var (p, _) in model.Parts)
            {
                bool bone = (p.material == "bone" || p.material == "ribs") && MegalodonBody.Fossil();
                bool veil = p.material == "specter" && MegalodonBody.Shroud();
                var kind = veil ? "specter" : bone ? "bone" : p.material == "glow" ? "glow" : p.material == "glass" ? "glass" : "default";
                int si = mats.IndexOf(kind);
                if (si < 0) { mats.Add(kind); subs.Add(new List<int>()); si = mats.Count - 1; }
                int b0 = verts.Count;
                int n = p.v.Length / 3;
                if (p.material == "ribs") { ribStart = b0; ribCount = n; }
                if (p.material == "pupil") { pupilStart = b0; pupilCount = n; }
                if (p.material == "jaw") { jawStart = b0; jawCount = n; }
                for (int i = 0; i < n; i++)
                {
                    verts.Add(new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]) * scale);
                    norms.Add(p.n != null ? new Vector3(p.n[3 * i], p.n[3 * i + 1], p.n[3 * i + 2]) : Vector3.up);
                    uvs.Add(veil ? MegalodonBody.ShroudUV(verts[b0 + i] / scale) :
                        bone ? MegalodonBody.FossilUV(verts[b0 + i], norms[b0 + i]) : p.uv != null ? new Vector2(p.uv[2 * i], p.uv[2 * i + 1]) : Vector2.zero);
                    weights.Add(p.bw != null ? HtfmModel.Bw(p.bw, i) : new BoneWeight { boneIndex0 = 0, weight0 = 1f });
                    glow.Add(p.material == "glow");
                }
                foreach (var t in p.t) subs[si].Add(b0 + t);
            }
            var m = new Mesh { name = model.Name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.boneWeights = weights.ToArray();
            m.bindposes = baseMesh.bindposes;
            MeshFix.Finish(m, glow);
            if (jawCount > 0) MegalodonBody.Frames(m, jawStart, jawCount, scale, ribStart, ribCount, pupilStart, pupilCount);
            m.RecalculateBounds();
            return m;
        }
    }
}
