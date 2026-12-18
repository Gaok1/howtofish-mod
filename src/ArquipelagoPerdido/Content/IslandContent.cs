using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>NPCs (clonados dos NPCs do jogo), missoes e lojas de cada ilha do mod.</summary>
    internal static class IslandContent
    {
        public static void Hook()
        {
            ModIslands.Define();
            ModIslands.ByKey("recife").Populate = Recife;
            ModIslands.ByKey("geleira").Populate = Geleira;
            ModIslands.ByKey("cemiterio").Populate = Cemiterio;
        }

        // ------------------------------------------------------------------ ilhas

        private static void Recife(IslandBuild b)
        {
            QuestNpc(b, 200, "Grillmaster NPC", new Vector3(0.55f, 0.36f, 0.25f),
                Quest(ModContent.CommonKeys(0), 3, QuestType.GiveBait, ModContent.Bait("trovao"), // 1.2.3: os peixes novos tambem
                    L(("Quer a Isca Trovão? Me traz 3 peixes daqui do recife, qualquer espécie.", "Want the Thunder Bait? Bring me 3 fish from this reef, any species."),
                      ("Todos mordem a Isca de Coral, que vende ali na loja. Mate o peixe e largue aqui nos meus pés.", "They all bite the Coral Lure from the shop over there. Kill the fish and drop it here at my feet."),
                      ("Qualquer peixe daqui do recife serve: mate e largue aqui nos meus pés. São 3.", "Any fish from this reef will do: kill it and drop it at my feet. I need 3.")),
                    L(("Isso! Que peixe bonito.", "Yes! What a pretty fish."), ("Mais um pro aquário.", "Another one for the aquarium.")),
                    L(("Toma! A Isca Trovão. Joga ali no círculo de pedras e reza.", "Here! The Thunder Bait. Throw it near the stone circle and pray."),
                      ("Fechado! Joga a isca no círculo de pedras e cuidado com o choque.", "Deal! Throw the bait at the stone circle and mind the shock.")),
                    L(("Pega a isca da minha mão, anda!", "Take the bait from my hand, go on!"))));
            BuyerNpc(b, 201, "StoreClerc NPC", new Vector3(0.36f, 0.24f, 0.17f),
                L(("Compro qualquer peixe. Joga aqui no balcão!", "I buy any fish. Throw it on the counter!"),
                  ("Pago 50% a mais por Barracuda-Rei. Tenta fisgar uma com a Ouriço-Isca.", "I'll pay 50% extra for King Barracuda. Try using Urchin Bait.")));
            Shops(b, new ShopPlan
            {
                VanillaBaits = OnlyCrabBait,
                ModBaits = new[] { "coral", "ourico", "trovao" },
                Weapons = new[] { "tridente", "arpao" },
                SharpExtra = 1, BulletExtra = 1, Roulette = true,
            });
        }

        private static void Geleira(IslandBuild b)
        {
            QuestNpc(b, 202, "Slots NPC", new Vector3(0.95f, 0.85f, 0.8f),
                Quest(ModContent.CommonKeys(1), 4, QuestType.Money, null, // 1.2.3: os peixes novos tambem
                    L(("Brrr... bem-vindo à Geleira do Norte.", "Brrr... welcome to the Northern Glacier."),
                      ("Lá no alto do passo mora a Coruja-das-Neves. Ela adora peixe-gelo...", "Up the pass lives the Snow Owl. She loves icefish..."),
                      ("Deixa um peixe-gelo no ninho e espera. Mas leva arma, ela não é boazinha.", "Leave an icefish in the nest and wait. Bring a weapon, she's not nice.")),
                    L(("Pago bem por peixe gelado!", "I pay well for frozen fish!"), ("Esse tá fresquinho.", "This one's fresh.")),
                    L(("Obrigado!", "Thanks!")),
                    L(("Hmm?", "Hmm?"))));
            BuyerNpc(b, 203, "StoreClerc NPC", new Vector3(0.8f, 0.6f, 0.5f),
                L(("Compro peixe. Aqui faz frio, mas o dinheiro esquenta!", "I buy fish. It's cold here, but money warms you up!"),
                  ("Narval Bravo vale 50% a mais aqui. Usa uma Bola de Krill.", "An Angry Narwhal is worth 50% more here. Use a Krill Ball.")));
            Shops(b, new ShopPlan
            {
                VanillaBaits = OnlyCrabBait,
                ModBaits = new[] { "congelada", "krill", "coral" },
                Weapons = new[] { "tridente", "arpao", "kar98", "picareta" }, // 1.2.1: armas das ilhas anteriores tambem; 1.2.4: picareta so aqui
                SharpExtra = 2, BulletExtra = 2, Roulette = true,
            });
            OwlNest(b);
            AviaoMissao.Montar(b); // oficina do Helio e o aviao (missao das penas da Coruja)
        }

        private static void Cemiterio(IslandBuild b)
        {
            b.Root.gameObject.AddComponent<GraveyardFog>();
            QuestNpc(b, 204, "WeaponSeller NPC", new Vector3(0.45f, 0.3f, 0.2f),
                Quest(ModContent.CommonKeys(2), 5, QuestType.GiveBait, ModContent.Bait("carcaca"), // 1.2.3: os peixes novos tambem
                    L(("Conhece o arco do cais? É a mandíbula do último Megalodon.", "See the arch by the pier? Those jaws belonged to the last Megalodon."),
                      ("Traz 5 peixes amaldiçoados. Vou usar as almas deles pra preparar uma Carcaça Assombrada.", "Bring me 5 cursed fish. I can bind their souls to a Haunted Carcass."),
                      ("A gente enterrou o bicho. A fome dele ficou por aqui.", "We buried the beast. Its hunger stayed behind.")),
                    L(("Hehe, mais um.", "Heh, another one."), ("Esse aí ainda mexe!", "This one's still moving!")),
                    L(("Lança a Carcaça Assombrada no mar, perto do cais. Quando os dentes acenderem, sai da frente!", "Cast the Haunted Carcass off the pier. When those teeth light up, get out of the way!")),
                    L(("Pega logo, que fede!", "Take it already, it stinks!"))));
            BuyerNpc(b, 205, "Roulette NPC", new Vector3(0.5f, 0.4f, 0.3f),
                L(("Uma noite vi o arco brilhar verde. Aí vi os mesmos dentes debaixo do meu barco.", "One night the arch glowed sea green. Then I saw those same teeth under my boat."),
                  ("Pago 50% a mais por Orca-Mirim ou Tubarão-Fantasma. O Dobrão Amaldiçoado atrai os dois.", "I pay 50% extra for Little Orca or Ghost Shark. Cursed Doubloons attract both.")));
            Shops(b, new ShopPlan
            {
                VanillaBaits = OnlyCrabBait,
                ModBaits = new[] { "fantasma", "moeda", "carcaca", "congelada", "coral" }, // 1.2.1: iscas das ilhas anteriores
                Weapons = new[] { "tridente", "arpao", "kar98", "garrucha", "canhao_mao" },
                SharpExtra = Upgrades.Extra, BulletExtra = Upgrades.Extra, PirateMotor = true, Roulette = true,
            });
        }

        // ------------------------------------------------------------------ NPCs

        private static LocalizedString[] L(params (string, string)[] lines) => ModText.Lines(lines);

        internal static NPC TemplateNpc(string preferred)
        {
            var all = new List<NPC>();
            for (int bi = 1; bi <= 5; bi++)
            {
                var isl = Templates.Island(bi);
                if (isl) all.AddRange(isl.GetComponentsInChildren<NPC>(true));
            }
            return all.FirstOrDefault(n => n.name == preferred) ?? all.FirstOrDefault();
        }

        /// <summary>Vendedor atras do balcao de uma banca. Com mais de uma fala, o NPC do jogo passa uma por conversa, em ordem.</summary>
        internal static void Vendor(IslandBuild b, Transform counter, byte id, string template, params (string pt, string en)[] lines)
        {
            var source = TemplateNpc(template);
            if (!source || lines == null || lines.Length == 0) return;
            var quest = ScriptableObject.CreateInstance<NPCQuest>();
            R.Set(quest, "_type", QuestType.Nothing);
            R.Set(quest, "_linesLocalized", L(lines));
            var npc = Object.Instantiate(source, counter, false);
            npc.name = "ArqVendedor_" + id;
            npc.transform.localPosition = new Vector3(0, -.8f, -1.04f);
            npc.transform.localRotation = Quaternion.identity;
            R.Set(npc, "_id", id);
            R.Set(npc, "_quests", new List<NPCQuest> { quest });
            npc.gameObject.SetActive(true);
        }

        private static NPC MakeNpc(IslandBuild b, string marker, byte id, string preferred, Vector3 skin, List<NPCQuest> quests)
        {
            var t = TemplateNpc(preferred);
            if (!t) { Plugin.L.LogWarning("[npc] nenhum NPC de molde"); return null; }
            var npc = b.Place(t, marker);
            npc.name = "ArqNPC_" + id;
            R.Set(npc, "_id", id);
            // cor de pele: mantida a do molde (o vetor do shader nao e RGB simples)
            R.Set(npc, "_quests", quests);
            return npc;
        }

        private static NPCQuest Quest(string[] fish, byte total, QuestType type, BaitInfo bait,
            LocalizedString[] lines, LocalizedString[] received, LocalizedString[] completed, LocalizedString[] holding)
        {
            var q = ScriptableObject.CreateInstance<NPCQuest>();
            q.name = "ArqQuest_" + string.Join("_", fish);
            Object.DontDestroyOnLoad(q);
            var items = fish.Select(f => (Item)ModContent.C(f)?.Prefab).Where(x => x).ToList();
            R.Set(q, "_questItems", items);
            R.Set(q, "_onlyCreatures", true);
            R.Set(q, "_totalItems", total);
            R.Set(q, "_baitToReceive", bait);
            R.Set(q, "_type", type);
            R.Set(q, "_interactableMesh", bait ? bait.MeshForNpc : null);
            R.Set(q, "_linesLocalized", lines);
            R.Set(q, "_onItemReceivedLinesLocalized", received);
            R.Set(q, "_onQuestCompletedLinesLocalized", completed);
            R.Set(q, "_holdingItemLinesLocalized", holding);
            R.Set(q, "_alreadyCompletedLinesLocalized", lines);
            return q;
        }

        private static void QuestNpc(IslandBuild b, byte id, string tmpl, Vector3 skin, NPCQuest q)
        {
            try
            {
                var npc = MakeNpc(b, "npc_main", id, tmpl, skin, new List<NPCQuest> { q });
                if (npc) NpcSkins.Apply(npc.gameObject, NpcSkins.ModelFor(id));
            }
            catch (Exception e) { Plugin.L.LogError($"[npc {id}] {e}"); }
        }

        /// <summary>
        /// Comprador: missao do tipo Money que aceita qualquer peixe/criatura (vende ao entregar).
        /// 1.2.3: lista de itens VAZIA. Com lista, NPC.CanEat so aceita o que esta nela, e o diario (que era a lista) nao
        /// tem carne de chefe, marisco nem pinguim: o premio dos chefes so vendia levando a carne a uma ilha do jogo.
        /// </summary>
        private static void BuyerNpc(IslandBuild b, byte id, string tmpl, Vector3 skin, LocalizedString[] lines)
        {
            try
            {
                var q = ScriptableObject.CreateInstance<NPCQuest>();
                q.name = "ArqBuyer_" + id;
                Object.DontDestroyOnLoad(q);
                R.Set(q, "_questItems", new List<Item>());
                R.Set(q, "_onlyCreatures", true);
                R.Set(q, "_totalItems", (byte)1);
                R.Set(q, "_type", QuestType.Money);
                var thanks = L(("Negócio fechado!", "Deal!"), ("Volte sempre!", "Come again!"), ("Bela pescaria!", "Nice catch!"));
                R.Set(q, "_linesLocalized", lines);
                R.Set(q, "_onItemReceivedLinesLocalized", thanks);
                R.Set(q, "_onQuestCompletedLinesLocalized", thanks);
                R.Set(q, "_holdingItemLinesLocalized", lines);
                R.Set(q, "_alreadyCompletedLinesLocalized", lines);
                var npc = MakeNpc(b, "npc_2", id, tmpl, skin, new List<NPCQuest> { q });
                if (npc) NpcSkins.Apply(npc.gameObject, NpcSkins.ModelFor(id));
            }
            catch (Exception e) { Plugin.L.LogError($"[npc {id}] {e}"); }
        }

        private static void SellFeaturedCatch(Item item, NPC buyer)
        {
            bool featured = buyer.ID switch
            {
                201 => item.ID == ModContent.C("barracuda")?.Id,
                203 => item.ID == ModContent.C("narval")?.Id,
                205 => item.ID == ModContent.C("orca")?.Id || item.ID == ModContent.C("fantasma")?.Id,
                _ => false,
            };
            // 1.2.3: os bonus valem sobre o valor natural do peixe, sem o tempero (antes o +50% e o dobro da encomenda
            // multiplicavam o tempero: um Tubarao-Fantasma apimentado chegava a $252 mil)
            int bonus = featured ? VillageMarket.NaturalWorth(item) / 2 : 0;
            if (buyer.ID == 201 || buyer.ID == 203 || buyer.ID == 205)
                bonus += VillageMarket.OrderBonus(item, buyer.ID);
            PersonalWallet.Sell(item, bonus);
        }

        [HarmonyPatch(typeof(NPC), "EatItem")]
        private static class FeaturedCatchSale
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var sell = AccessTools.Method(typeof(MoneyManager), nameof(MoneyManager.SellItem));
                var featured = AccessTools.Method(typeof(IslandContent), nameof(SellFeaturedCatch));
                foreach (var instruction in instructions)
                {
                    if (!instruction.Calls(sell))
                    {
                        yield return instruction;
                        continue;
                    }
                    var buyer = new CodeInstruction(OpCodes.Ldarg_0);
                    buyer.labels.AddRange(instruction.labels);
                    buyer.blocks.AddRange(instruction.blocks);
                    yield return buyer;
                    yield return new CodeInstruction(OpCodes.Call, featured);
                }
            }
        }

        // ------------------------------------------------------------------ lojas

        private static Purchasable Template(string name)
        {
            var t = Templates.Find(name);
            return t ? t.GetComponent<Purchasable>() : null;
        }

        private static bool Shop(IslandBuild b, string marker, string Bait)
        {
            if (!b.TryMarker(marker, out _, out _)) return false;
            var info = ModContent.Bait(Bait);
            var t = Template("Hot Dog (Purchasable)") as BaitPurchasable ?? Templates.FindComponent<BaitPurchasable>();
            if (!info || !t) { Plugin.L.LogWarning($"[loja] isca {Bait} sem molde"); return false; }
            var p = (BaitPurchasable)b.Place(t, marker, new Vector3(0, 0.15f, 0));
            p.name = "ArqBait_" + Bait;
            R.Set(p, "_bait", info);
            // troca a malha de vitrine pela malha da isca
            var mf = p.GetComponentsInChildren<MeshFilter>(true);
            if (mf.Length > 0 && info.Mesh) mf[0].sharedMesh = info.Mesh;
            for (int i = 1; i < mf.Length; i++) if (mf[i].name == "Spike") mf[i].gameObject.SetActive(true);
            return true;
        }

        private static void ShopTemplate(IslandBuild b, string marker, string name, Action<Purchasable> tweak)
        {
            var t = Template(name);
            if (!t) { Plugin.L.LogWarning($"[loja] molde '{name}' ausente"); return; }
            var p = b.Place(t, marker);
            try { tweak?.Invoke(p); } catch (Exception e) { Plugin.L.LogWarning($"[loja] {name}: {e.Message}"); }
        }

        private static void Slots(IslandBuild b, string marker)
        {
            var sm = Templates.FindComponent<SlotMachine>();
            if (sm) b.Place(sm, marker);
        }

        // ------------------------------------------------------------------ lojas no padrao do jogo

        private sealed class ShopPlan
        {
            public string[] VanillaBaits = new string[0];
            public string[] ModBaits = new string[0];
            public string[] Weapons = new string[0];
            public int SharpExtra = 1, BulletExtra = 1;
            public bool PirateMotor, Roulette;
        }

        /// <summary>
        /// 1.2.3: as lojas das ilhas do mod nao vendem mais isca do jogo (pescavam peixe de fora da ilha), so o
        /// Cachorro-quente da vara de caranguejo. Vale para o balcao de iscas copiado da ilha 4 e para a fileira antiga.
        /// </summary>
        private static readonly string[] OnlyCrabBait = { "Hot Dog" };

        private static readonly string[] VanillaGuns =
            { "Knife", "BrassKnuckles", "Pistol", "Shotgun", "Smg", "Sniperrifle", "AssaultRifle" };
        private static readonly string[] Attachments =
            { "SniperScope", "RedDotSight", "Laser Sight", "Extended Mag", "Compensator", "Suppressor" };
        private static readonly string[] StoreItems =
            { "Radio", "Beer", "Map", "Disc", "Badball", "Dynamite", "Slot4" };

        /// <summary>
        /// Monta as lojas como numa ilha do jogo: balcao de iscas, armaria (+acessorios e upgrades), mercadinho,
        /// varas, doca de motores, roleta e churrasqueira. Sem os marcadores novos, cai na fileira antiga shop_1..8.
        /// </summary>
        private static void Shops(IslandBuild b, ShopPlan plan)
        {
            // padrao do jogo: os predios GunShop/Shop da ilha 4 inteiros, com cada item no lugar original
            // (armas nos paineis de madeira, iscas no balcao); as armas do mod tomam o lugar da arma base
            bool gun = GunShopBuilding(b, plan);
            bool shop = StoreBuilding(b, plan);
            if (gun || shop)
            {
                Vanilla(b, "dock_1", "BigMotor");
                Vanilla(b, "dock_2", "DualMotors");
                if (plan.PirateMotor) PirateMotor(b, "dock_3");
                Vanilla(b, "dock_radar", "Boat Radar");
                try { VillageMarket.Build(b); }
                catch (Exception e) { Plugin.L.LogError($"[vila] {b.Def.Key}: {e}"); }
                try { Backpack.Build(b); }
                catch (Exception e) { Plugin.L.LogError($"[mochila] banca {b.Def.Key}: {e}"); }
                Vanilla(b, "rod_1", "Cast Fishing Rod");
                if (!Vanilla(b, "rod_2", "Crab Fishing Rod")) Vanilla(b, "rod_2", "CrabFishingRod");
                int shelf = 7;
                foreach (var key in plan.ModBaits)
                    if (Shop(b, "bait_" + shelf, key)) shelf++;
                Slots(b, "shop_8");
                if (plan.Roulette) { Roulette(b); try { Blackjack.Build(b); } catch (Exception e) { Plugin.L.LogError("[21] " + b.Def.Key + ": " + e); } try { Jackpot.Build(b); } catch (Exception e) { Plugin.L.LogError("[jackpot] " + b.Def.Key + ": " + e); } }
                Grill(b);
                return;
            }
            if (!b.TryMarker("bait_1", out _, out _)) { ShopsRow(b, plan); return; }

            int i = 1;
            foreach (var n in plan.VanillaBaits) if (Vanilla(b, "bait_" + i, n)) i++;
            foreach (var k in plan.ModBaits) if (Shop(b, "bait_" + i, k)) i++;

            i = 1;
            foreach (var n in VanillaGuns) if (Vanilla(b, "gun_" + i, n)) i++;
            foreach (var w in plan.Weapons) if (WeaponShop(b, "gun_" + i, w)) i++;

            i = 1;
            foreach (var n in Attachments) if (Vanilla(b, "att_" + i, n)) i++;
            Vanilla(b, "upg_sharp", "Sharpness", p => R.Set(p, "_maxSharpnessUpgrade", Upgrades.SharpCap(plan.SharpExtra)));
            Vanilla(b, "upg_ammo", "Better Ammo", p => R.Set(p, "_maxBulletUpgrade", Upgrades.BulletCap(plan.BulletExtra)));

            i = 1;
            foreach (var n in StoreItems) if (Vanilla(b, "store_" + i, n)) i++;
            Vanilla(b, "rod_1", "Cast Fishing Rod");
            if (!Vanilla(b, "rod_2", "Crab Fishing Rod")) Vanilla(b, "rod_2", "CrabFishingRod");

            Vanilla(b, "dock_1", "BigMotor");
            Vanilla(b, "dock_2", "DualMotors");
            if (plan.PirateMotor) PirateMotor(b, "dock_3");
            Vanilla(b, "dock_radar", "Boat Radar");

            // vitrine da ilha (fileira antiga): as armas e iscas da ilha + caca-niquel
            i = 1;
            foreach (var w in plan.Weapons) if (WeaponShop(b, "shop_" + i, w)) i++;
            foreach (var k in plan.ModBaits) { if (i > 7) break; if (Shop(b, "shop_" + i, k)) i++; }
            Slots(b, "shop_8");

            if (plan.Roulette) { Roulette(b); try { Blackjack.Build(b); } catch (Exception e) { Plugin.L.LogError("[21] " + b.Def.Key + ": " + e); } try { Jackpot.Build(b); } catch (Exception e) { Plugin.L.LogError("[jackpot] " + b.Def.Key + ": " + e); } }
            Grill(b);
        }

        /// <summary>Layout antigo (so shop_1..8): o essencial do mod.</summary>
        private static void ShopsRow(IslandBuild b, ShopPlan plan)
        {
            int i = 1;
            foreach (var k in plan.ModBaits.Take(2)) if (Shop(b, "shop_" + i, k)) i++;
            ShopTemplate(b, "shop_" + i++, "Sharpness (Purchasable)", p => R.Set(p, "_maxSharpnessUpgrade", Upgrades.SharpCap(plan.SharpExtra)));
            ShopTemplate(b, "shop_" + i++, "Better Ammo(Purchasable)", p => R.Set(p, "_maxBulletUpgrade", Upgrades.BulletCap(plan.BulletExtra)));
            foreach (var w in plan.Weapons) if (WeaponShop(b, "shop_" + i, w)) i++;
            if (plan.PirateMotor && i <= 7) PirateMotor(b, "shop_" + i++);
            Slots(b, "shop_8");
        }

        private static string Norm(string s) => s.Replace(" ", "").Replace("(Purchasable)", "").ToLowerInvariant();

        private static Purchasable VanillaTemplate(string name)
        {
            var want = Norm(name);
            return Templates.FindComponent<Purchasable>(p => Norm(p.name) == want);
        }

        /// <summary>Copia uma loja do jogo (pelo nome do objeto, sem "(Purchasable)") para o marcador.</summary>
        private static bool Vanilla(IslandBuild b, string marker, string name, Action<Purchasable> tweak = null)
        {
            if (!b.TryMarker(marker, out _, out _)) return false;
            var t = VanillaTemplate(name);
            if (!t) { Plugin.L.LogWarning($"[loja] molde '{name}' ausente"); return false; }
            var p = b.Place(t, marker);
            try { tweak?.Invoke(p); } catch (Exception e) { Plugin.L.LogWarning($"[loja] {name}: {e.Message}"); }
            return true;
        }

        /// <summary>Arma nova a venda: loja da arma base com o item e a malha trocados.</summary>
        private static bool WeaponShop(IslandBuild b, string marker, string key)
        {
            if (!b.TryMarker(marker, out _, out _)) return false;
            var def = ModWeapons.All.FirstOrDefault(w => w.Key == key);
            if (def == null || !def.Prefab) { Plugin.L.LogWarning($"[loja] arma {key} nao registrada"); return false; }
            var t = (ItemPurchasable)VanillaTemplate(def.BaseName) ?? Templates.FindComponent<ItemPurchasable>();
            if (!t) return false;
            var p = b.Place(t, marker);
            MakeWeaponShop(p, t, def);
            return true;
        }

        /// <summary>Troca o item e a malha de vitrine de uma loja de arma do jogo pela arma do mod.</summary>
        private static void MakeWeaponShop(Purchasable p, Purchasable t, WeaponDef def)
        {
            var key = def.Key;
            p.name = "ArqWeapon_" + key;
            R.Set(p, "_itemToPurchase", def.Prefab);
            var mesh = R.Get<Mesh>(typeof(Item), def.Prefab, "_mesh");
            var baseItem = R.Get<Item>(typeof(ItemPurchasable), t, "_itemToPurchase");
            var baseMesh = baseItem ? R.Get<Mesh>(typeof(Item), baseItem, "_mesh") : null;
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true))
            {
                if (baseMesh && mf.sharedMesh != baseMesh && mf.sharedMesh && mf.sharedMesh.name != baseMesh.name) continue;
                mf.sharedMesh = mesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr) mr.sharedMaterial = ModMaterials.For("default");
            }
            // vitrine: armas bem maiores que a base (tridente) encolhem pra caber na prateleira
            float shrink = def.SizeMul > 1.5f ? 1.35f / def.SizeMul : 1f;
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh == mesh) mf.transform.localScale *= shrink;
            foreach (var bc in p.GetComponents<BoxCollider>())
                bc.size = Vector3.Scale(bc.size, Vector3.one * Mathf.Max(1f, def.SizeMul * 0.8f * shrink));
        }

        // ------------------------------------------------------------------ predios de loja do jogo

        private static readonly string[] GunShopMeshes = { "GunShop", "GunShopGlass", "GunShopDocks" };
        private static readonly string[] StoreMeshes = { "Shop", "ShopGlass", "ShopDocks" };

        /// <summary>Armaria da ilha 4 no marcador bld_gunshop: predio + todas as lojas dentro dele.</summary>
        private static bool GunShopBuilding(IslandBuild b, ShopPlan plan)
        {
            // 1.2.1: como no jogo, a armaria de cada ilha vende TODAS as armas das ilhas anteriores. O predio da ilha 4
            // entra inteiro (faca, soco-ingles, pistola, espingarda, submetralhadora, sniper); numa estante nova na parede
            // em frente entram o Fuzil de Assalto (Vulcao) e as armas do mod desta ilha e das anteriores.
            var clones = new Dictionary<string, Purchasable>();
            bool ok = Building(b, "bld_gunshop", GunShopMeshes, 5.5f, (p, t) =>
            {
                var n = Norm(t.name);
                if (n == "sharpness") R.Set(p, "_maxSharpnessUpgrade", Upgrades.SharpCap(plan.SharpExtra));
                else if (n == "betterammo") R.Set(p, "_maxBulletUpgrade", Upgrades.BulletCap(plan.BulletExtra));
                else if (t is ItemPurchasable ip)
                {
                    var baseItem = R.Get<Item>(typeof(ItemPurchasable), ip, "_itemToPurchase");
                    if (baseItem) clones[Norm(baseItem.name)] = p;
                }
            });
            if (!ok) return false;
            try { WeaponRack(b, plan, clones); }
            catch (Exception e) { Plugin.L.LogError($"[loja] estante de armas {b.Def.Key}: {e}"); }
            return true;
        }

        /// <summary>
        /// Deita a arma da vitrine sobre a tabua: o eixo mais comprido da malha ao longo da prateleira, o do meio para
        /// cima, apoiada no topo da tabua e centrada no lugar dela. Serve para qualquer arma (fuzil, faca, tridente...).
        /// </summary>
        private static void LayOnShelf(Purchasable p, Vector3 slotTop, Vector3 along)
        {
            MeshFilter mf = null;
            foreach (var m in p.GetComponentsInChildren<MeshFilter>(true))
                if (m.sharedMesh && (!mf || m.sharedMesh.bounds.size.sqrMagnitude * m.transform.lossyScale.sqrMagnitude >
                                     mf.sharedMesh.bounds.size.sqrMagnitude * mf.transform.lossyScale.sqrMagnitude)) mf = m;
            var rend = mf ? mf.GetComponent<Renderer>() : null;
            if (!mf || !rend) return;
            var sz = mf.sharedMesh.bounds.size;
            int a0 = sz.x >= sz.y && sz.x >= sz.z ? 0 : (sz.y >= sz.z ? 1 : 2);
            int a1 = -1;
            for (int i = 0; i < 3; i++) if (i != a0 && (a1 < 0 || sz[i] > sz[a1])) a1 = i;
            Vector3 Ax(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
            var longL = Ax(a0); var midL = Ax(a1);
            var local = Quaternion.LookRotation(Vector3.Cross(longL, midL), midL);
            var world = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
            var want = world * Quaternion.Inverse(local);           // rotacao que a malha deve ter no mundo
            var rel = Quaternion.Inverse(p.transform.rotation) * mf.transform.rotation;
            p.transform.rotation = want * Quaternion.Inverse(rel);
            var bnd = rend.bounds;
            p.transform.position += new Vector3(slotTop.x - bnd.center.x, slotTop.y + 0.01f - bnd.min.y, slotTop.z - bnd.center.z);
        }

        /// <summary>Estante na parede oposta a das armas do jogo: Fuzil de Assalto + armas do mod (ate esta ilha).</summary>
        private static void WeaponRack(IslandBuild b, ShopPlan plan, Dictionary<string, Purchasable> clones)
        {
            var anchor = b.Root.Find("ArqGunShop");
            var probe = anchor ? anchor.Find("ArqGunShopProbe") : null;
            if (!anchor || !probe || clones.Count == 0) { Plugin.L.LogWarning("[loja] estante: armaria sem sonda ou sem armas"); return; }
            clones.TryGetValue("sniperrifle", out var rifleShelf);

            // o que entra: (molde da loja, de onde copiar a pose na prateleira, arma do mod ou null)
            var items = new List<(Purchasable tpl, Purchasable pose, WeaponDef def)>();
            var ar = VanillaTemplate("AssaultRifle");
            if (ar && rifleShelf) items.Add((ar, rifleShelf, null));
            foreach (var k in plan.Weapons)
            {
                var d = ModWeapons.All.FirstOrDefault(w => w.Key == k);
                if (d == null || !d.Prefab) continue;
                var key = Norm(d.BaseName);
                // arma base fora da armaria copiada (o Arco e da ilha do euro): a vitrine da sniper serve de molde,
                // MakeWeaponShop troca o item e a malha e LayOnShelf deita a malha nova na tabua
                if (!clones.TryGetValue(key, out var src) && !(src = VanillaTemplate(d.BaseName)) && !(src = rifleShelf))
                { Plugin.L.LogWarning($"[loja] estante: sem molde {d.BaseName} para {k}"); continue; }
                items.Add((src, src, d));
            }
            if (items.Count == 0) return;

            // parede das armas do jogo = para onde ficam as armas clonadas; a estante vai na parede oposta
            var c = probe.position; c.y = anchor.position.y;
            var back = Vector3.zero;
            foreach (var p in clones.Values) back += p.transform.position;
            back /= clones.Count; back.y = c.y;
            var f = -(back - c).normalized;                       // da sonda para a parede da estante
            var right = Vector3.Cross(Vector3.up, f);
            var from = c + Vector3.up * 1.4f;
            var wall = Physics.Raycast(from, f, out var h, 6f, ~0, QueryTriggerInteraction.Ignore) ? h.point : from + f * 2f;
            wall.y = anchor.position.y;
            var center = wall - f * 0.02f - right * 0.55f;        // a porta fica no canto direito dessa parede

            var faceWall = Quaternion.LookRotation(f, Vector3.up);
            var turn = Quaternion.AngleAxis(180f, Vector3.up);    // pose da prateleira do jogo, virada para a outra parede
            int shelves = (items.Count + 1) / 2;
            for (int k = 0; k < shelves; k++)
            {
                float y = 0.95f + 0.48f * k;
                if (Htfm.Exists("prop_prateleira"))
                {
                    var go = Htfm.Spawn(Htfm.Load("prop_prateleira"), anchor, anchor.gameObject.layer);
                    go.name = "ArqPrateleira" + k;
                    go.transform.position = center + Vector3.up * y;
                    go.transform.rotation = faceWall;
                }
            }
            for (int i = 0; i < items.Count; i++)
            {
                var (tpl, pose, def) = items[i];
                float y = 0.95f + 0.48f * (i / 2);
                float side = items.Count - i == 1 && i % 2 == 0 ? 0f : (i % 2 == 0 ? -0.58f : 0.58f);
                // altura do item acima da tabua: a mesma que a peca do jogo tem acima da prateleira dela (~1,1 m do chao)
                float lift = pose.transform.position.y - anchor.position.y - 1.05f;
                var p = Object.Instantiate(tpl, anchor, false);
                p.gameObject.SetActive(true);
                p.transform.position = center + right * side - f * 0.13f + Vector3.up * (y + Mathf.Clamp(lift, 0.02f, 0.15f));
                p.transform.rotation = turn * pose.transform.rotation;
                p.transform.localScale = pose.transform.localScale;
                if (def != null) MakeWeaponShop(p, tpl, def);
                else p.name = "ArqRack_" + Norm(tpl.name);
                LayOnShelf(p, center + right * side - f * 0.13f + Vector3.up * y, right);
            }
            Plugin.L.LogInfo($"[loja] estante de armas: {items.Count} itens em {shelves} prateleira(s)");
            // Oficina do Arpao: bancada no meio da sala, de costas para a estante
            try { HarpoonWorkshop.Build(anchor, center - f * 1.15f, Quaternion.LookRotation(f, Vector3.up)); }
            catch (Exception e) { Plugin.L.LogError("[oficina] bancada: " + e); }
        }

        /// <summary>Loja/balcao de iscas da ilha 4 no marcador bld_shop; as iscas mais caras viram as do mod.</summary>
        private static bool StoreBuilding(IslandBuild b, ShopPlan plan)
        {
            var mods = new List<string>(plan.ModBaits);
            var t0 = Templates.Island(4);
            int toSwap = mods.Count;
            // as N iscas mais caras do balcao vanilla dao lugar as do mod
            var swap = new HashSet<string>();
            if (t0)
                foreach (var bp in t0.GetComponentsInChildren<BaitPurchasable>(true)
                             .OrderByDescending(x => { var bi = R.Get<BaitInfo>(typeof(BaitPurchasable), x, "_bait"); return bi ? bi.Cost : 0; })
                             .Take(toSwap))
                    swap.Add(bp.name);
            var keep = new HashSet<string>(plan.VanillaBaits.Select(Norm));
            return Building(b, "bld_shop", StoreMeshes, 6.5f, (p, t) =>
            {
                var bp = p as BaitPurchasable;
                if (!bp) return;
                void Remove()
                {
                    p.gameObject.SetActive(false);
                    Object.Destroy(p.gameObject);
                }
                if (!swap.Contains(t.name) || mods.Count == 0)
                {
                    // isca do jogo que sobrou no balcao: so fica a da vara de caranguejo
                    if (!keep.Contains(Norm(t.name))) Remove();
                    return;
                }
                var key = mods[0];
                mods.RemoveAt(0);
                var info = ModContent.Bait(key);
                if (!info) { Remove(); return; }
                bp.name = "ArqBait_" + key;
                R.Set(bp, "_bait", info);
                var mf = bp.GetComponentsInChildren<MeshFilter>(true);
                if (mf.Length > 0 && info.Mesh) mf[0].sharedMesh = info.Mesh;
            });
        }

        /// <summary>
        /// Clona um predio de loja da ilha 4 (malhas pelo nome) e todas as Purchasable a ate "radius" dele,
        /// mantendo a pose relativa ao predio. tweak(copia, molde) ajusta cada loja copiada.
        /// </summary>
        private static bool Building(IslandBuild b, string marker, string[] meshes, float radius, Action<Purchasable, Purchasable> tweak)
        {
            if (!b.TryMarker(marker, out var mp, out var mr)) return false;
            var isl = Templates.Island(4);
            if (!isl) { Plugin.L.LogWarning("[loja] ilha 4 de molde ausente"); return false; }
            var main = isl.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == meshes[0]);
            if (!main) { Plugin.L.LogWarning($"[loja] predio {meshes[0]} nao achado"); return false; }

            var refPos = main.transform.position;
            var refInv = Quaternion.Inverse(Quaternion.Euler(0f, main.transform.eulerAngles.y, 0f));
            var anchor = new GameObject("Arq" + meshes[0]).transform;
            anchor.SetParent(b.Root, false);
            anchor.localPosition = mp;
            anchor.localRotation = mr;

            void Put(Transform copy, Transform src)
            {
                copy.SetParent(anchor, true);
                copy.position = anchor.TransformPoint(refInv * (src.position - refPos));
                copy.rotation = anchor.rotation * (refInv * src.rotation);
                var ls = anchor.lossyScale;
                copy.localScale = new Vector3(src.lossyScale.x / ls.x, src.lossyScale.y / ls.y, src.lossyScale.z / ls.z);
            }

            foreach (var name in meshes)
            {
                var mf = isl.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == name);
                if (!mf) continue;
                // predios do jogo sao "static batched": a MeshFilter aponta pra malha combinada da cena, que nao
                // serve fora do lugar original. A malha de verdade continua no MeshCollider: monta um objeto novo com ela.
                var rend = mf.GetComponent<MeshRenderer>();
                var col = mf.GetComponent<MeshCollider>();
                var mesh = mf.sharedMesh;
                bool combined = mesh && mesh.name.StartsWith("Combined Mesh");
                if (combined && col && col.sharedMesh && !col.sharedMesh.name.StartsWith("Combined Mesh")) mesh = col.sharedMesh;
                if (!mesh || mesh.name.StartsWith("Combined Mesh"))
                {
                    Plugin.L.LogWarning($"[loja] predio {name}: so tem malha combinada, pulado");
                    continue;
                }
                var go = new GameObject("Arq" + name);
                go.layer = mf.gameObject.layer;
                go.tag = mf.gameObject.tag;
                go.transform.SetParent(anchor, false);
                Put(go.transform, mf.transform);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var nr = go.AddComponent<MeshRenderer>();
                if (rend)
                {
                    nr.sharedMaterials = rend.sharedMaterials;
                    nr.shadowCastingMode = rend.shadowCastingMode;
                    nr.receiveShadows = rend.receiveShadows;
                }
                if (col)
                {
                    var nc = go.AddComponent<MeshCollider>();
                    nc.sharedMesh = col.sharedMesh ? col.sharedMesh : mesh;
                    nc.convex = col.convex;
                }
                Plugin.L.LogInfo($"[loja] predio {name}: malha '{mesh.name}' (combinada={combined}, submalhas {mesh.subMeshCount}, mats {(rend ? rend.sharedMaterials.Length : 0)})");
            }

            // sonda de reflexo do predio (o interior do jogo usa ela pra nao ficar preto)
            foreach (var rp in isl.GetComponentsInChildren<ReflectionProbe>(true))
            {
                if (rp.name != meshes[0]) continue;
                var go = Object.Instantiate(rp.gameObject, anchor, false);
                go.name = "Arq" + rp.name + "Probe";
                go.SetActive(true);
                Put(go.transform, rp.transform);
            }

            int n = 0;
            foreach (var t in isl.GetComponentsInChildren<Purchasable>(true))
            {
                if ((t.transform.position - refPos).sqrMagnitude > radius * radius) continue;
                var p = Object.Instantiate(t, anchor, false);
                p.gameObject.SetActive(true);
                Put(p.transform, t.transform);
                try { tweak?.Invoke(p, t); } catch (Exception e) { Plugin.L.LogWarning($"[loja] {t.name}: {e.Message}"); }
                n++;
            }
            Plugin.L.LogInfo($"[loja] {meshes[0]} em {marker}: {n} itens");
            return true;
        }

        private static void PirateMotor(IslandBuild b, string marker)
        {
            if (!b.TryMarker(marker, out _, out _)) return;
            Vanilla(b, marker, "DualMotors", p =>
            {
                p.name = "ArqPirateMotor (Purchasable)";
                R.Set(p, "_motorIndex", Upgrades.PirateMotor);
                R.Set(typeof(Purchasable), p, "_customCost", Upgrades.PirateMotorCost);
                R.Set(p, "_motorNameLocalized", ModText.Make("Motor Pirata (Kit Galeão)", "Pirate Motor (Galleon Kit)"));
            });
        }

        private static void Roulette(IslandBuild b)
        {
            if (!b.TryMarker("roulette", out var position, out var rotation)) return;
            var casino = Templates.Island(4)?.GetComponentInChildren<LocalCasino>(true);
            if (!casino) { Plugin.L.LogWarning("[roleta] sem molde"); return; }
            var c = b.Place(casino, "roulette");
            c.name = "ArqCasino";
            var table = R.Get<Transform>(c, "_rouletteTableHolder");
            if (!table)
            {
                Plugin.L.LogWarning("[roleta] molde sem mesa");
                c.gameObject.SetActive(false);
                Object.Destroy(c.gameObject);
                return;
            }
            foreach (var extra in c.GetComponentsInChildren<NPC>(true))
            {
                extra.gameObject.SetActive(false);
                Object.Destroy(extra.gameObject);
            }
            // Move the entire assembly together so the wheel, ball and betting volumes stay aligned.
            c.transform.rotation = b.Root.rotation * rotation * Quaternion.Inverse(table.localRotation);
            c.transform.position += b.Root.TransformPoint(position) - table.position;

            // The base scene batches the table into a world-space mesh. Use its standalone collider mesh
            // on a new renderer so Unity draws it at the island marker with the original table material.
            var tableMesh = Templates.FindDeep(table, "Table");
            var oldRenderer = tableMesh ? tableMesh.GetComponent<MeshRenderer>() : null;
            var collider = tableMesh ? tableMesh.GetComponent<MeshCollider>() : null;
            if (oldRenderer && collider && collider.sharedMesh)
            {
                var visibleTable = new GameObject("ArqRouletteTableMesh") { layer = tableMesh.gameObject.layer };
                visibleTable.transform.SetParent(tableMesh, false);
                visibleTable.AddComponent<MeshFilter>().sharedMesh = collider.sharedMesh;
                var renderer = visibleTable.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = oldRenderer.sharedMaterials;
                renderer.shadowCastingMode = oldRenderer.shadowCastingMode;
                renderer.receiveShadows = oldRenderer.receiveShadows;
                oldRenderer.enabled = false;
            }
            else Plugin.L.LogWarning("[roleta] molde sem malha de mesa reaproveitável");

            if (b.TryMarker("npc_3", out _, out _))
            {
                var t = TemplateNpc("Roulette NPC");
                if (t)
                {
                    var npc = b.Place(t, "npc_3", new Vector3(1.05f, 0, 0));
                    npc.name = "ArqNPC_croupier";
                    R.Set(npc, "_id", (byte)(206 + 2 * (b.Def.Id - 40)));
                }
            }
        }

        private static void Grill(IslandBuild b)
        {
            if (!b.TryMarker("grill", out _, out _)) return;
            var box = Templates.FindComponent<GrillBox>();
            if (!box) { Plugin.L.LogWarning("[churrasco] sem molde"); return; }
            var holder = box.transform.parent ? box.transform.parent : box.transform;
            var g = b.Place(holder, "grill");
            g.name = "ArqGrill";
            if (b.TryMarker("npc_grill", out _, out _))
            {
                var quest = b.Def.Key switch
                {
                    "recife" => GrillOrder("moreia", "ourico",
                        "Traga duas moreias-pintadas da lagoa. Em troca, te dou uma Ouriço-Isca para fisgar a Barracuda-Rei.",
                        "Bring me two spotted morays from the lagoon. I'll give you an Urchin Bait for catching the King Barracuda."),
                    "geleira" => GrillOrder("groenlandia", "krill",
                        "Preciso de dois tubarões-da-Groenlândia. Traga os peixes e leve uma Bola de Krill para pescar o Narval Bravo.",
                        "I need two Greenland sharks. Bring them in and get a Krill Ball for fishing up the Angry Narwhal."),
                    _ => GrillOrder("dobrao", "moeda",
                        "Traga dois peixes-dobrão. Em troca, você leva um Dobrão Amaldiçoado para atrair a Orca-Mirim ou o Tubarão-Fantasma.",
                        "Bring me two doubloon fish. I'll give you a Cursed Doubloon to lure the Little Orca or Ghost Shark."),
                };
                byte id = (byte)(207 + 2 * (b.Def.Id - 40));
                MakeNpc(b, "npc_grill", id, "Grillmaster NPC", Vector3.zero, new List<NPCQuest> { quest });
            }
        }

        private static NPCQuest GrillOrder(string fish, string bait, string pt, string en) =>
            Quest(new[] { fish }, 2, QuestType.GiveBait, ModContent.Bait(bait),
                L((pt, en)), L(("Chegou o primeiro do pedido!", "That's the first one!")),
                L(("Pedido completo. Aqui está sua isca!", "Order complete. Here's your bait!")),
                L(("Pegue a isca na minha mão.", "Take the bait from my hand.")));

        // ------------------------------------------------------------------ Geleira: ninho da Coruja

        private static void OwlNest(IslandBuild b)
        {
            var spawner = Templates.FindComponent<AlbatrossSpawner>();
            var owl = ModContent.C("coruja")?.Prefab;
            var food = ModContent.C("gelo")?.Prefab;
            if (!spawner || !owl) { Plugin.L.LogWarning("[coruja] sem molde do ninho"); return; }
            var marker = b.Model.TryMarker("deco_nest", out _) ? "deco_nest" : "boss_area";
            var s = b.Place(spawner, marker, new Vector3(0, 1f, 0));
            s.name = "ArqOwlNest";
            R.Set(s, "_albatrossPrefab", owl);
            if (food) R.Set(s, "_albatrossFood", food);
            var sp = R.Get<Transform>(s, "_spawnPoint");
            if (sp) sp.localPosition = new Vector3(30f, 20f, -20f);
            // a area de deteccao do molde fica abaixo do pivo: alinha o fundo dela ao chao do ninho (o peixe deitado
            // no ninho precisa ficar DENTRO dela)
            var trig = s.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? s.GetComponentInChildren<Collider>();
            if (trig && b.TryMarker(marker, out var mp, out _))
            {
                float floorY = b.Root.TransformPoint(mp).y;
                // pela propria caixa (bounds de objeto recem-criado ainda estao desatualizados)
                float minY = trig.bounds.min.y;
                if (trig is BoxCollider box)
                    minY = trig.transform.TransformPoint(box.center).y - box.size.y * Mathf.Abs(trig.transform.lossyScale.y) * 0.5f;
                float shift = (floorY - 0.8f) - minY;
                s.transform.position += Vector3.up * shift;
                Plugin.L.LogInfo($"[coruja] area do ninho subiu {shift:0.0} m (chao {floorY:0.0})");
            }
        }
    }
}
