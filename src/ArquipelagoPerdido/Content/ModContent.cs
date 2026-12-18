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
        /// <summary>Vida absoluta (vence o HpMul). 1.2.3: os comuns tinham a vida do peixe clonado (Piranha-Esqueleto de
        /// $4.500 com 5 de HP); agora seguem a razao do Vulcao, vida ~0,45 x valor.</summary>
        public int Hp;
        public float BossTime;        // segundos de luta antes do chefe ir embora (0 = o do peixe base)
        public bool Drip = true;      // tem versao "estilosa"
        public bool Reels = true;     // aparece nos rolos do jackpot (os 5 simbolos de cada ilha ficam os mesmos de antes)
        public string ModelFile;      // padrao: fish_<key>
        public Creature Prefab;       // preenchido no registro
        /// <summary>Ilha (0 Recife, 1 Geleira, 2 Cemiterio). -1 = pela faixa do ID (200-209, 210-219, 220-229); os peixes
        /// de 1.2.3 nao cabem nas faixas e usam 237+, com a ilha aqui.</summary>
        public int Island = -1;
        public int IslandIndex => Island >= 0 ? Island : (Id - 200) / 10;
        public bool Late;             // 1.2.3: registrado depois do pinguim (a ordem de rede do que ja existia nao muda)
        public float Kg;              // peso em kg ao inspecionar e no museu (0 = o do peixe base; o Cavalo-marinho pesa 400)
        public int Bite;              // dano da mordida (AttackingFish._onHitDamage); 0 = o do peixe base
        public float GlassAlpha;      // teto de opacidade do vidro do modelo (0 = o do jogo); ver ModMaterials.FishGlass
        public string[] Hidden;       // partes do .htfm num renderer proprio, desligado (a mina do Baiacu-Mina)
    }

    internal sealed class BaitDef
    {
        public string Key, BaseName, Pt, En, DescPt, DescEn;
        public int Cost;
        /// <summary>Chance de perder a isca por peixe. 1.2.3: as iscas comuns seguem a escada do jogo (35 → 30 → 25 → 20%
        /// nas Ilhas 2-5): Coral 18, Congelada 16, Fantasma 14, o que devolve o retorno de ~15x do Vulcao.</summary>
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
            new CreatureDef { Key = "leao", BaseName = "Red Snapper", Id = 200, Pt = "Peixe-leão", En = "Lionfish", Worth = 1900, Hp = 860 },
            new CreatureDef { Key = "cirurgiao", BaseName = "Angelfish", Id = 201, Pt = "Cirurgião-patela", En = "Blue Tang", Worth = 1400, Hp = 630 },
            new CreatureDef { Key = "moreia", BaseName = "Eel", Id = 202, Pt = "Moreia-pintada", En = "Spotted Moray", Worth = 2400, Hp = 1080 },
            // 1.2.0: mais variedade no Recife (fora do jackpot, que mantem os 5 simbolos)
            new CreatureDef { Key = "borboleta", BaseName = "Angelfish", Id = 205, Pt = "Peixe-borboleta", En = "Butterflyfish", Worth = 1600, Reels = false, Hp = 720 },
            new CreatureDef { Key = "trombeta", BaseName = "Gar", Id = 206, Pt = "Peixe-trombeta", En = "Trumpetfish", Worth = 2100, Reels = false, Hp = 950 },
            new CreatureDef { Key = "garoupa", BaseName = "Amberjack", Id = 207, Pt = "Garoupa-coral", En = "Coral Grouper", Worth = 2800, Reels = false, Hp = 1260 },
            new CreatureDef { Key = "barracuda", BaseName = "Tuna", Id = 203, Pt = "Barracuda-Rei", En = "King Barracuda", Worth = 6000, Boss = BossType.Mini, Drip = false, Hp = 10000 },
            new CreatureDef { Key = "jamanta", BaseName = "Manta", Id = 204, Pt = "Jamanta-Trovão", En = "Thunder Manta", Worth = 30000, Boss = BossType.Boss, ExtraScale = 1.4f, HpMul = 6.2f, BossTime = 380f, Drip = false, ModelFile = "boss_jamanta" },
            // ---- Geleira do Norte
            new CreatureDef { Key = "gelo", BaseName = "Char", Id = 210, Pt = "Peixe-gelo", En = "Icefish", Worth = 2600, Hp = 1170 },
            new CreatureDef { Key = "pinguim", BaseName = "Bass", Id = 211, Pt = "Peixe-pinguim", En = "Penguin Fish", Worth = 3200, Hp = 1440 },
            new CreatureDef { Key = "groenlandia", BaseName = "Dogfish", Id = 212, Pt = "Tubarão-da-Groenlândia", En = "Greenland Shark", Worth = 4200, Hp = 1890 },
            new CreatureDef { Key = "narval", BaseName = "Goblin Shark", Id = 213, Pt = "Narval Bravo", En = "Angry Narwhal", Worth = 14000, Boss = BossType.Mini, Drip = false, Fat = 1.3f, Hp = 14000 },
            new CreatureDef { Key = "coruja", BaseName = "Albatross", Id = 214, Pt = "Coruja-das-Neves", En = "Snow Owl", Worth = 50000, Boss = BossType.Boss, ExtraScale = 1.15f, BossTime = 420f, Drip = false, ModelFile = "boss_coruja", Hp = 85000 },
            // ---- Cemiterio de Navios
            new CreatureDef { Key = "esqueleto", BaseName = "Piranha", Id = 220, Pt = "Piranha-Esqueleto", En = "Skeleton Piranha", Worth = 4500, Hp = 2030 },
            new CreatureDef { Key = "pirata", BaseName = "Cod", Id = 221, Pt = "Bacalhau-Pirata", En = "Pirate Cod", Worth = 3800, Hp = 1710 },
            new CreatureDef { Key = "dobrao", BaseName = "Bluegill", Id = 222, Pt = "Peixe-Dobrão", En = "Doubloon Fish", Worth = 7500, Hp = 900 },
            new CreatureDef { Key = "orca", BaseName = "Blue Shark", Id = 223, Pt = "Orca-Mirim", En = "Little Orca", Worth = 16000, Boss = BossType.Mini, Drip = false, Fat = 1.3f, Hp = 20000 },
            new CreatureDef { Key = "fantasma", BaseName = "Goblin Shark", Id = 224, Pt = "Tubarão-Fantasma", En = "Ghost Shark", Worth = 24000, Boss = BossType.Mini, Drip = false, Hp = 26000 },
            new CreatureDef { Key = "megalodon", BaseName = "Blue Shark", Id = 225, Pt = "Espectro do Megalodon", En = "Megalodon Wraith", Worth = 90000, Boss = BossType.Boss, ExtraScale = MegalodonBody.Scale, HpMul = 31.5f, BossTime = 360f, Drip = false },

            // ---- 1.2.3: peixes novos das ilhas (docs/superpowers/specs/2026-12-14-peixes-ilhas-design.md). Fora do jackpot
            // e registrados por ultimo (Late). As faixas de ID das ilhas so tinham 2/4/4 vagas: o resto vai de 237 a 244,
            // com a ilha explicita. Vida 0,45 x valor; o raro, 0,15 x valor. Assinaturas: SignatureFish.
            // Recife Coral
            new CreatureDef { Key = "estrela", BaseName = "Sea Urchin", Id = 208, Island = 0, Pt = "Estrela-do-mar Giratória", En = "Spinning Starfish", Worth = 2500, Hp = 1130, Bite = EstrelaSpin.Bite, Reels = false, Late = true },
            new CreatureDef { Key = "coral_deformado", BaseName = "Bass", Id = 209, Island = 0, Pt = "Peixe-coral Deformado", En = "Misshapen Coralfish", Worth = 1300, Hp = 590, Reels = false, Late = true },
            new CreatureDef { Key = "pedra_coral", BaseName = "Stonefish", Id = 237, Island = 0, Pt = "Peixe-pedra-de-coral", En = "Coral Stonefish", Worth = 2100, Hp = 950, Reels = false, Late = true },
            new CreatureDef { Key = "dragao_folhado", BaseName = "Seahorse", Id = 238, Island = 0, Pt = "Dragão-marinho-folhado", En = "Leafy Seadragon", Worth = 4200, Hp = 630, Kg = 9f, Reels = false, Late = true },
            // Geleira do Norte (o "Salvelino" do jogo e o Char: este e a Barriga-de-Brasa)
            new CreatureDef { Key = "patinador", BaseName = "Dripper", Id = 216, Island = 1, Pt = "Peixe-Patinador", En = "Skater Fish", Worth = 3800, Hp = 1710, Reels = false, Late = true },
            new CreatureDef { Key = "bacalhau_artico", BaseName = "Cod", Id = 217, Island = 1, Pt = "Bacalhau-do-Ártico", En = "Arctic Cod", Worth = 2400, Hp = 1080, Reels = false, Late = true },
            new CreatureDef { Key = "salvelino", BaseName = "Salmon", Id = 218, Island = 1, Pt = "Barriga-de-Brasa", En = "Emberbelly Char", Worth = 2800, Hp = 1260, Reels = false, Late = true },
            new CreatureDef { Key = "linguado_polar", BaseName = "Halibut", Id = 219, Island = 1, Pt = "Linguado-polar", En = "Polar Flounder", Worth = 3000, Hp = 1350, Reels = false, Late = true },
            new CreatureDef { Key = "peixe_lobo", BaseName = "Anglerfish", Id = 239, Island = 1, Pt = "Peixe-lobo", En = "Wolffish", Worth = 4000, Hp = 1800, Reels = false, Late = true },
            new CreatureDef { Key = "lanterna_artico", BaseName = "Piranha", Id = 240, Island = 1, Pt = "Peixe-lanterna-ártico", En = "Arctic Lanternfish", Worth = 3600, Hp = 1620, Reels = false, Late = true },
            new CreatureDef { Key = "truta_cristal", BaseName = "Pike", Id = 241, Island = 1, Pt = "Truta-de-cristal", En = "Crystal Trout", Worth = 6500, Hp = 980, Reels = false, Late = true },
            // Cemiterio de Navios. O Baiacu-Mina usa o Ourico do jogo (AttackingFish rigido, rola como o Baiacu chefe): a
            // classe Pufferfish e de chefe (escala pela vida do chefe, conquista e explosao de chefe na morte). O modelo foi
            // feito no espaco da malha do Pufferfish, que tem a mesma orientacao (x comprimento, z para cima).
            new CreatureDef { Key = "baiacu_mina", BaseName = "Sea Urchin", Id = 226, Island = 2, Pt = "Baiacu-Mina", En = "Mine Pufferfish", Worth = 6000, Hp = 2700, Kg = 7f, Hidden = new[] { BaiacuFuse.MinaPart }, Reels = false, Late = true },
            new CreatureDef { Key = "peixe_garrafa", BaseName = "Bluegill", Id = 227, Island = 2, Pt = "Peixe-na-Garrafa", En = "Bottled Fish", Worth = 4000, Hp = 1800, Reels = false, Late = true },
            new CreatureDef { Key = "linguado_remendado", BaseName = "Halibut", Id = 228, Island = 2, Pt = "Linguado-Remendado", En = "Patchwork Flounder", Worth = 4400, Hp = 1980, Reels = false, Late = true },
            new CreatureDef { Key = "bacalhau_zumbi", BaseName = "Cod", Id = 229, Island = 2, Pt = "Bacalhau-Zumbi", En = "Zombie Cod", Worth = 3600, Hp = 1620, Reels = false, Late = true },
            new CreatureDef { Key = "lanterna_abissal", BaseName = "Anglerfish", Id = 242, Island = 2, Pt = "Lanterna-Abissal", En = "Abyssal Lantern", Worth = 5600, Hp = 2520, Reels = false, Late = true },
            new CreatureDef { Key = "enguia_corrente", BaseName = "Eel", Id = 243, Island = 2, Pt = "Enguia-Corrente", En = "Chain Eel", Worth = 5200, Hp = 2340, Reels = false, Late = true },
            // o vidro do jogo chega a 0,9 de opacidade: o esqueleto aceso sumia e sobrava um "gar verde"
            new CreatureDef { Key = "peixe_fantasma", BaseName = "Gar", Id = 244, Island = 2, Pt = "Peixe-Fantasma", En = "Ghost Fish", Worth = 5000, Hp = 2250, GlassAlpha = 0.35f, Reels = false, Late = true },
        };

        // 1.2.3: as iscas comuns pescam tambem os peixes novos da ilha. A media ponderada do valor por peixe (minichefe
        // incluido) ficou onde estava: Recife $1.947 -> $1.970, Geleira $3.391 -> $3.417, Cemiterio $5.301 -> $5.298. O peso
        // dos minichefes subiu na mesma proporcao do total dos comuns, para a chance por peixe deles nao cair.
        public static readonly List<BaitDef> Baits = new List<BaitDef>
        {
            // ---- Recife Coral
            new BaitDef { Key = "coral", BaseName = "Standard Lure", Pt = "Isca de Coral", En = "Coral Lure", Cost = 700, Lost = 18f,
                DescPt = "Fisga os peixes do Recife Coral.", DescEn = "Hooks the Coral Reef fish.",
                Weights = new[] { ("leao", 10f), ("cirurgiao", 12f), ("moreia", 6f), ("borboleta", 10f), ("trombeta", 7f), ("garoupa", 5f),
                    ("estrela", 5f), ("coral_deformado", 14f), ("pedra_coral", 7f), ("dragao_folhado", 2.5f), ("barracuda", 0.95f) } },
            new BaitDef { Key = "ourico", BaseName = "Standard Lure", Pt = "Ouriço-Isca", En = "Urchin Bait", Cost = 6000, Lost = 100f,
                DescPt = "A Barracuda-Rei não resiste a um ouriço.", DescEn = "The King Barracuda can't resist an urchin.",
                Weights = new[] { ("barracuda", 10f), ("moreia", 2f) } },
            new BaitDef { Key = "trovao", BaseName = "Standard Boss Lure", Pt = "Isca Trovão", En = "Thunder Bait", Cost = 8000, Lost = 100f,
                DescPt = "Dizem que atrai a Jamanta-Trovão.", DescEn = "They say it attracts the Thunder Manta.",
                Weights = new[] { ("jamanta", 10f) } },
            // ---- Geleira do Norte
            new BaitDef { Key = "congelada", BaseName = "Professional Lure", Pt = "Isca Congelada", En = "Frozen Lure", Cost = 1400, Lost = 16f,
                DescPt = "Fisga os peixes da Geleira do Norte.", DescEn = "Hooks the Northern Glacier fish.",
                Weights = new[] { ("gelo", 12f), ("pinguim", 9f), ("groenlandia", 6f),
                    ("patinador", 5f), ("bacalhau_artico", 16f), ("salvelino", 10f), ("linguado_polar", 9f), ("peixe_lobo", 6f),
                    ("lanterna_artico", 6f), ("truta_cristal", 2.5f), ("narval", 1.8f) } },
            new BaitDef { Key = "krill", BaseName = "Professional Lure", Pt = "Bola de Krill", En = "Krill Ball", Cost = 14000, Lost = 100f,
                DescPt = "Krill congelado: o Narval Bravo vem correndo.", DescEn = "Frozen krill: the Angry Narwhal comes charging.",
                Weights = new[] { ("narval", 10f), ("groenlandia", 2f) } },
            // ---- Cemiterio de Navios
            new BaitDef { Key = "fantasma", BaseName = "Scientific Lure", Pt = "Isca Fantasma", En = "Ghost Lure", Cost = 2500, Lost = 14f,
                DescPt = "Fisga os peixes do Cemitério de Navios.", DescEn = "Hooks the Shipwreck Graveyard fish.",
                Weights = new[] { ("esqueleto", 10f), ("pirata", 10f), ("dobrao", 5f),
                    ("baiacu_mina", 8f), ("peixe_garrafa", 8f), ("linguado_remendado", 9f), ("bacalhau_zumbi", 8f),
                    ("lanterna_abissal", 9f), ("enguia_corrente", 7f), ("peixe_fantasma", 6f), ("orca", 1.9f), ("fantasma", 0.95f) } },
            new BaitDef { Key = "moeda", BaseName = "Scientific Lure", Pt = "Dobrão Amaldiçoado", En = "Cursed Doubloon", Cost = 19500, Lost = 100f,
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

        /// <summary>Criatura do mod pelo ID do item (null = nao e peixe/chefe do mod).</summary>
        public static CreatureDef ById(int id) => Creatures.FirstOrDefault(c => c.Id == id);

        /// <summary>Ilha da criatura do mod (0 Recife, 1 Geleira, 2 Cemiterio), ou -1.</summary>
        public static int IslandOf(int id) => ById(id)?.IslandIndex ?? -1;

        /// <summary>Peixes da ilha que nao sao chefe nem minichefe, na ordem do ID (missoes de entrega).</summary>
        public static string[] CommonKeys(int island) =>
            Creatures.Where(c => c.IslandIndex == island && c.Boss == BossType.None).OrderBy(c => c.Id).Select(c => c.Key).ToArray();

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
            void Add(CreatureDef d)
            {
                try
                {
                    var c = MakeCreature(d, nameTo);
                    if (!c) return;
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
            foreach (var d in Creatures) if (!d.Late) Add(d);

            int armas = ModWeapons.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob), false);
            Plugin.L.LogInfo($"[armas] {armas} armas registradas");
            // pinguim de praia (Geleira): depois das armas, para nao mudar a ordem de rede do que ja existia
            try { Penguins.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[pinguim] registro: " + e); }
            // 1.2.3: peixes novos das ilhas, pelo mesmo motivo depois do pinguim (antes das iscas, que os pescam)
            foreach (var d in Creatures) if (d.Late) Add(d);
            // 1.2.4: temperos, pelo mesmo motivo depois dos peixes novos: a Picareta de Gelo e os 3 ingredientes
            int ferramentas = ModWeapons.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob), true);
            Plugin.L.LogInfo($"[armas] {ferramentas} ferramentas registradas");
            try { SpiceItems.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[tempero] registro: " + e); }
            // 1.2.5: caixote de arpoes da gatling, depois dos temperos
            try { HarpoonCrate.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[gatling] registro do caixote: " + e); }
            try { AviaoMissao.RegistrarPena(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[aviao] pena: " + e); }
            try { BackpackItem.Register(allItems, idTo, nameTo, nob => NetPrefabs.Add(nob)); }
            catch (Exception e) { Plugin.L.LogError("[mochila] registro: " + e); }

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
            if (d.Hp > 0) R.Set(typeof(Creature), c, "_maxHp", d.Hp);
            else if (Math.Abs(d.HpMul - 1f) > 0.001f)
                R.Set(typeof(Creature), c, "_maxHp", (int)(R.Get<int>(typeof(Creature), c, "_maxHp") * d.HpMul));
            if (c is Albatross) BossDrops.OwlLoot(c, nameTo);
            // a Arraia e o Tubarao-azul do jogo dao 180 s; com 52 mil e 72 mil de vida isso pedia 289 e 402 de dano por
            // segundo (a Baleia do jogo pede 111). Se o tempo acaba o chefe some e a isca se perde.
            if (d.BossTime > 0f) R.Set(typeof(Creature), c, "_bossTimeInSeconds", d.BossTime);
            if (d.Kg > 0f) R.Set(typeof(Item), c, "_weight", d.Kg);
            if (d.Bite > 0 && c is AttackingFish) R.Set(typeof(AttackingFish), c, "_onHitDamage", d.Bite);

            var file = d.ModelFile ?? "fish_" + d.Key;
            if (Htfm.Exists(file)) ApplyModel(c, d, file);
            else Plugin.L.LogWarning($"[conteudo] modelo {file} ausente: {d.Key} fica com a cara do {d.BaseName}");
            if (d.Late)
            {
                try { SignatureFish.Setup(c, d); }
                catch (Exception e) { Plugin.L.LogError($"[peixes] assinatura de {d.Key}: {e}"); }
            }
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
            if (!main)
            {
                // 1.2.3: Ourico e Estiloso do jogo sao rigidos (MeshFilter): Estrela, Baiacu-Mina e Patinador
                if (!RigidFish.Apply(c, d, file)) Plugin.L.LogWarning($"[conteudo] {d.Key}: sem SkinnedMeshRenderer nem malha rigida conhecida");
                return;
            }

            var baseMesh = main.sharedMesh;
            var model = Htfm.Load(file);
            float k = 1f;
            if (model.Raw.length > 0.01f && baseMesh.bounds.size.x > 0.001f) k = model.Raw.length / baseMesh.bounds.size.x;
            float total = k * d.ExtraScale;

            var mesh = Skinned(model, baseMesh, 1f / k, out var mats);
            main.sharedMesh = mesh;
            main.sharedMaterials = mats.Select(kind => FishMaterial(kind, d)).ToArray();
            main.localBounds = Grow(main.localBounds, 1.6f);
            if (d.Boss != BossType.None) main.updateWhenOffscreen = true; // chefes enormes nao somem na borda da tela
            R.Set(typeof(Item), c, "_mesh", mesh);

            if (drip)
            {
                Mesh dm = mesh;
                if (d.Drip && Htfm.Exists(file + "_drip"))
                {
                    dm = Skinned(Htfm.Load(file + "_drip"), baseMesh, 1f / k, out var dmats);
                    drip.sharedMaterials = dmats.Select(kind => FishMaterial(kind, d)).ToArray();
                }
                else drip.sharedMaterials = main.sharedMaterials;
                drip.sharedMesh = dm;
                drip.localBounds = main.localBounds;
                R.Set(typeof(Creature), c, "_dripMesh", dm);
            }
            // 1.2.3: inventario e diario desenham a malha com um material so, e so a submalha 0 aparecia (o Peixe-Fantasma
            // virava dois olhos pretos: o corpo e de vidro e o esqueleto, glow). Nos peixes novos o icone leva tudo junto.
            if (d.Late)
            {
                R.Set(typeof(Item), c, "_mesh", Flat(mesh));
                var dripMesh = R.Get<Mesh>(typeof(Creature), c, "_dripMesh");
                if (dripMesh) R.Set(typeof(Creature), c, "_dripMesh", Flat(dripMesh));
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
                if (d.Id == 204) JamantaBody.Fit(c, mesh);
                if (d.Fat > 1.01f)
                    foreach (var bc in c.GetComponentsInChildren<BoxCollider>(true))
                        bc.size = new Vector3(bc.size.x, bc.size.y * d.Fat, bc.size.z * d.Fat);
                R.Set(typeof(Item), c, "_hoverTextOffset", R.Get<float>(typeof(Item), c, "_hoverTextOffset") * Mathf.Sqrt(total));
                var invScale = R.Get<float>(typeof(Item), c, "_inventoryMeshScale");
                R.Set(typeof(Item), c, "_inventoryMeshScale", invScale / Mathf.Max(1f, d.ExtraScale * 0.5f));
            }
        }

        private static Bounds Grow(Bounds b, float f) => new Bounds(b.center, b.size * f);

        /// <summary>Copia da malha com todas as submalhas numa so (icone do inventario/diario, que usa um material).</summary>
        internal static Mesh Flat(Mesh m)
        {
            if (!m || m.subMeshCount <= 1) return m;
            var copy = Object.Instantiate(m);
            copy.name = m.name + "_icone";
            var tris = new List<int>();
            for (int i = 0; i < m.subMeshCount; i++) tris.AddRange(m.GetTriangles(i));
            copy.subMeshCount = 1;
            copy.SetTriangles(tris, 0);
            copy.RecalculateBounds();
            return copy;
        }

        /// <summary>Material de cada submalha do peixe: o vidro dos peixes e o CookableGlass do jogo (ModMaterials.FishGlass).</summary>
        internal static Material FishMaterial(string kind, CreatureDef d) =>
            kind == "bone" ? MegalodonBody.Fossil() :
            kind == "specter" ? MegalodonBody.Shroud() :
            kind == "glass" ? ModMaterials.FishGlass(d != null ? d.GlassAlpha : 0f) :
            ModMaterials.For(kind);

        /// <summary>Malha com submalhas por material e os bindposes do peixe base.</summary>
        private static Mesh Skinned(HtfmModel model, Mesh baseMesh, float scale, out List<string> mats) =>
            BuildMesh(model, baseMesh, scale, out mats);

        /// <summary>
        /// Malha com uma submalha por tipo de material (default / glow / glass...). baseMesh null = malha rigida (MeshFilter,
        /// sem pesos nem bindposes). only escolhe as partes (null = todas).
        /// </summary>
        internal static Mesh BuildMesh(HtfmModel model, Mesh baseMesh, float scale, out List<string> mats, Func<HtfmPart, bool> only = null)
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
                if (only != null && !only(p)) continue;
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
            if (baseMesh)
            {
                m.boneWeights = weights.ToArray();
                m.bindposes = baseMesh.bindposes;
            }
            MeshFix.Finish(m, glow);
            if (jawCount > 0) MegalodonBody.Frames(m, jawStart, jawCount, scale, ribStart, ribCount, pupilStart, pupilCount);
            m.RecalculateBounds();
            return m;
        }
    }
}
