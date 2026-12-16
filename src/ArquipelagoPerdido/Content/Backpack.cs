using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Mochila (F9): guarda peixe abatido, tempero, arma e qualquer outro item fora do inventário. Comprada e aumentada
    /// na banca das vilas do mod; três tamanhos.
    /// O item guardado sai do mundo e fica só como SavedItem no anfitrião; ao tirar, nasce de novo na mão pelo mesmo
    /// caminho do "comprar item" do jogo. A mochila é de cada jogador, vai no save da partida por Steam ID e não cai
    /// quando ele morre. Os outros jogadores veem a mochila nas costas de quem tem.
    /// </summary>
    internal static class Backpack
    {
        private const string SaveField = "ArqBackpacks";
        internal const int Service = 130, ShopService = 131;

        private enum Op { Sync, Buy, Store, Take }

        private struct BagRequest : IBroadcast { public int Op, Id; }

        private struct BagItem { public int Uid, Worth, Spice; public byte ItemId; public bool Drip; }

        private struct BagUpdate : IBroadcast
        {
            public int Level;
            public BagItem[] Items;
            public string Pt, En;
            public bool Error;
        }

        private struct BagLook : IBroadcast { public ulong Steam; public int Level; }

        private static string T(string pt, string en) => ModText.Pick(pt, en);
        private static string SizeName(int level) =>
            level == 1 ? T("Mochila Pequena", "Small Backpack") : level == 2 ? T("Mochila Média", "Medium Backpack") : T("Mochila Grande", "Large Backpack");

        // ------------------------------------------------------------------ save (anfitrião)

        private static readonly Dictionary<string, JObject> Saves = new Dictionary<string, JObject>();
        private static readonly Dictionary<ulong, BackpackData> All = new Dictionary<ulong, BackpackData>();
        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        private static readonly Func<byte, Item, SavedItem> ToSaved =
            AccessTools.MethodDelegate<Func<byte, Item, SavedItem>>(AccessTools.Method(typeof(SaveManager), "ItemToSavedItem"));

        private static BackpackData Of(ulong id)
        {
            if (!All.TryGetValue(id, out var bag)) All.Add(id, bag = new BackpackData());
            return bag;
        }

        internal static void ClearSaves() => Saves.Clear();

        internal static void ReadSave(JObject save)
        {
            if (save[SaveField] is JObject data && save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        /// <summary>Depois do VillageMarket.StartWorld, que recria a tabela de temperos.</summary>
        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            All.Clear();
            if (world == null || !Saves.TryGetValue(world.Name, out var data)) return;
            foreach (var entry in data.Properties())
            {
                if (!ulong.TryParse(entry.Name, out ulong id) || !(entry.Value is JObject json)) continue;
                try
                {
                    var bag = BackpackData.FromJson(json, why => Plugin.L.LogWarning("[mochila] item do save pulado: " + why));
                    foreach (var e in bag.Items) if (e.Spice >= 0) VillageMarket.SetSpice(e.Item, e.Spice);
                    All[id] = bag;
                }
                catch (Exception e) { Plugin.L.LogError($"[mochila] save de {id}: {e}"); }
            }
        }

        internal static void WriteSave(JObject save)
        {
            var data = new JObject();
            foreach (var bag in All)
                if (bag.Value.Level > 0 || bag.Value.Items.Count > 0) data[bag.Key.ToString()] = bag.Value.ToJson();
            save[SaveField] = data;
            if (save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        // ------------------------------------------------------------------ pedidos (anfitrião)

        private static void ReceiveRequest(NetworkConnection connection, BagRequest request, Channel channel)
        {
            if (!ServerReady) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p || p.IsDeinitializing) return;
            var bag = Of(p.SteamID);
            if ((Op)request.Op == Op.Sync)
            {
                Send(p, bag);
                foreach (var other in All)
                    if (other.Value.Level > 0)
                        p.NetworkManager.ServerManager.Broadcast(p.Owner, new BagLook { Steam = other.Key, Level = other.Value.Level });
                return;
            }
            if (p.Dying.IsDead) return;
            try
            {
                switch ((Op)request.Op)
                {
                    case Op.Buy: Buy(p, bag, request.Id); break;
                    case Op.Store: Store(p, bag, request.Id); break;
                    case Op.Take: Take(p, bag, request.Id); break;
                }
            }
            catch (Exception e)
            {
                Plugin.L.LogError($"[mochila] {(Op)request.Op} de {p.name}: {e}");
                Send(p, bag, "Deu erro na mochila. O item continua onde estava.", "Backpack error. The item stays where it was.", true);
            }
        }

        private static void Buy(Player p, BackpackData bag, int level)
        {
            // o nível pedido tem que ser o próximo: um clique repetido não compra dois
            if (level != bag.Level + 1 || level > BackpackData.MaxLevel) { Send(p, bag); return; }
            if (!PersonalWallet.TryPay(p, BackpackData.Costs[level])) { Send(p, bag, "Saldo insuficiente.", "Insufficient funds.", true); return; }
            bag.Level = level;
            Plugin.L.LogInfo($"[mochila] {p.name} comprou o nível {level} por ${BackpackData.Costs[level]}");
            Send(p, bag, $"Agora cabem {bag.Capacity} itens! Aperte F9 para abrir.", $"It now holds {bag.Capacity} items! Press F9 to open it.");
            p.NetworkManager.ServerManager.Broadcast(new BagLook { Steam = p.SteamID, Level = level });
        }

        /// <summary>Por que este item não pode ser guardado, ou null se pode.</summary>
        private static (string pt, string en)? Refuse(Item item)
        {
            if (item.DeadPlayer) return ("Um amigo não cabe na mochila.", "A friend won't fit in the backpack.");
            if (item.ID == Penguins.Id || (item.Creature && !item.Creature.IsDead))
                return ("Bicho vivo não entra na mochila.", "Living creatures can't go in the backpack.");
            if (item.Explosive) return ("Explosivo na mochila, não!", "No explosives in the backpack!");
            if (item.FishingRod && item.FishingRod.Bait && item.FishingRod.Bait.ItemOnBait)
                return ("Solte o peixe da vara primeiro.", "Release the fish from the rod first.");
            return null;
        }

        private static void Store(Player p, BackpackData bag, int objectId)
        {
            var item = p.Holding.HeldItem;
            if (!item || item.ObjectId != objectId || item.SyncedHolder != p || item.IsDestroying || item.IsDeinitializing)
            {
                Send(p, bag, "Segure na mão o que quer guardar.", "Hold the item you want to store.", true);
                return;
            }
            if (bag.Level <= 0) { Send(p, bag, "Você ainda não tem mochila.", "You don't have a backpack yet.", true); return; }
            if (bag.Full) { Send(p, bag, "A mochila está cheia.", "The backpack is full.", true); return; }
            var no = Refuse(item);
            if (no.HasValue) { Send(p, bag, no.Value.pt, no.Value.en, true); return; }

            var saved = ToSaved(0, item); // o mod anota o tempero do peixe neste mesmo passo
            if (saved == null || !saved.Exists || !GameInfo.GetSpawnable(saved.ItemID))
            {
                Send(p, bag, "Esse item não pode ser guardado.", "This item can't be stored.", true);
                return;
            }
            bag.Add(saved, item.Creature ? item.TotalWorth : 0, VillageMarket.SpiceOf(saved));
            item.DestroyItem();
            Plugin.L.LogInfo($"[mochila] {p.name} guardou {item.name} ({bag.Items.Count}/{bag.Capacity})");
            Send(p, bag);
        }

        private static void Take(Player p, BackpackData bag, int uid)
        {
            var entry = bag.Find(uid);
            if (entry == null) { Send(p, bag); return; } // já saiu (clique repetido)
            var held = p.Holding.HeldItem;
            if (p.Holding.UninitializedHeldItem || (held && (held.IsDestroying || held.IsDeinitializing || held.SyncedHolder != p))) return;
            var prefab = GameInfo.GetSpawnable(entry.Item.ItemID);
            if (!prefab) { Send(p, bag, "Esse item não existe nesta versão do jogo. Ele continua guardado.", "This item doesn't exist in this game version. It stays stored.", true); return; }

            // daqui em diante, o mesmo caminho do Server.BuyItem + PlayerInventory.LoadFromSave
            if (held && !p.Inventory.ServerTryStoreHeldItem(held))
            {
                Send(p, bag, "Sem espaço: esvazie a mão ou um bolso.", "No room: free your hand or a pocket.", true);
                return;
            }
            if (!p.Owner.IsLocalClient) p.Hands.PrepareForItemPickup(entry.Item.ItemID);
            if (held) p.Holding.SetHeldItem(null);
            var item = Object.Instantiate(prefab, p.CamObject.position + p.CamObject.forward * .6f, p.CamObject.rotation);
            try
            {
                item.SetSyncedHolder(p, forced: true);
                item.LoadFromSave(entry.Item);
                if (item.Creature)
                {
                    item.Creature.ServerKillOnSpawn();
                    if (entry.Item.IsDripCreature) item.Creature.SetDrip();
                }
                Server.Instance.Spawn(item.gameObject);
            }
            catch
            {
                if (item) Object.Destroy(item.gameObject);
                throw; // o item segue na lista
            }
            bag.Items.Remove(entry);
            p.Holding.SetHeldItem(item);
            Plugin.L.LogInfo($"[mochila] {p.name} tirou {item.name} ({bag.Items.Count}/{bag.Capacity})");
            Send(p, bag);
        }

        private static void Send(Player p, BackpackData bag, string pt = "", string en = "", bool error = false)
        {
            if (!p || !p.Owner.IsActive) return;
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new BagUpdate
            {
                Level = bag.Level, Pt = pt, En = en, Error = error,
                Items = bag.Items.Select(e => new BagItem
                {
                    Uid = e.Uid, Worth = e.Worth, Spice = e.Spice, ItemId = e.Item.ItemID, Drip = e.Item.IsDripCreature,
                }).ToArray(),
            });
        }

        // ------------------------------------------------------------------ rede

        internal static void Register(NetworkManager manager)
        {
            GenericWriter<BagRequest>.SetWrite((w, m) => { w.WriteInt32(m.Op); w.WriteInt32(m.Id); });
            GenericReader<BagRequest>.SetRead(r => new BagRequest { Op = r.ReadInt32(), Id = r.ReadInt32() });
            GenericWriter<BagLook>.SetWrite((w, m) => { w.WriteUInt64(m.Steam); w.WriteInt32(m.Level); });
            GenericReader<BagLook>.SetRead(r => new BagLook { Steam = r.ReadUInt64(), Level = r.ReadInt32() });
            GenericWriter<BagUpdate>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Level);
                w.WriteString(m.Pt ?? "");
                w.WriteString(m.En ?? "");
                w.WriteBoolean(m.Error);
                var items = m.Items ?? new BagItem[0];
                w.WriteInt32(items.Length);
                foreach (var i in items)
                {
                    w.WriteInt32(i.Uid);
                    w.WriteInt32(i.Worth);
                    w.WriteInt32(i.Spice);
                    w.WriteInt32(i.ItemId);
                    w.WriteBoolean(i.Drip);
                }
            });
            GenericReader<BagUpdate>.SetRead(r =>
            {
                var m = new BagUpdate { Level = r.ReadInt32(), Pt = r.ReadStringAllocated(), En = r.ReadStringAllocated(), Error = r.ReadBoolean() };
                m.Items = new BagItem[Mathf.Clamp(r.ReadInt32(), 0, 256)];
                for (int i = 0; i < m.Items.Length; i++)
                    m.Items[i] = new BagItem
                    {
                        Uid = r.ReadInt32(), Worth = r.ReadInt32(), Spice = r.ReadInt32(), ItemId = (byte)r.ReadInt32(), Drip = r.ReadBoolean(),
                    };
                return m;
            });
            manager.ServerManager.RegisterBroadcast<BagRequest>(ReceiveRequest);
            manager.ClientManager.RegisterBroadcast<BagUpdate>(ReceiveUpdate);
            manager.ClientManager.RegisterBroadcast<BagLook>(ReceiveLook);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<BagRequest>(ReceiveRequest);
            manager.ClientManager.UnregisterBroadcast<BagUpdate>(ReceiveUpdate);
            manager.ClientManager.UnregisterBroadcast<BagLook>(ReceiveLook);
        }

        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskBag
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.LocalPlayer) return;
                mine = new BagUpdate { Items = new BagItem[0] };
                Looks.Clear();
                Ask(Op.Sync, 0);
            }
        }

        // ------------------------------------------------------------------ cliente

        private static BagUpdate mine = new BagUpdate { Items = new BagItem[0] };
        private static float askedAt = -10;

        private static void Ask(Op op, int id)
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            if (op != Op.Sync)
            {
                if (Time.unscaledTime - askedAt < .25f) return;
                askedAt = Time.unscaledTime;
            }
            p.NetworkManager.ClientManager.Broadcast(new BagRequest { Op = (int)op, Id = id });
        }

        private static void ReceiveUpdate(BagUpdate update, Channel channel)
        {
            mine = update;
            string text = T(update.Pt, update.En);
            bool shop = StallMenu.IsOpen && StallMenu.Service == ShopService, bag = StallMenu.IsOpen && StallMenu.Service == Service;
            if (bag) Open();
            else if (shop) StallMenu.Refresh();
            if (string.IsNullOrEmpty(text))
            {
                if (bag) AudioManager.PlayGlobalClip("Click", variation: true, 0.4f);
                return;
            }
            AudioManager.PlayGlobalClip(update.Error ? "Error" : "Click", variation: true, update.Error ? 0.3f : 0.5f);
            if (bag || shop) StallMenu.SetStatus(text, update.Error);
            else ChatManager.ChatMessage(text);
        }

        /// <summary>Todo quadro (Runner): F9 abre e fecha; a cada segundo confere as mochilas nas costas.</summary>
        internal static void Tick()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 1f;
                UpdateLooks();
            }
            if (Keyboard.current == null || !Keyboard.current.f9Key.wasPressedThisFrame) return;
            if (StallMenu.IsOpen)
            {
                if (StallMenu.Service == Service) StallMenu.Close();
                return;
            }
            var p = Player.LocalPlayer;
            if (!p || !p.Transform || p.Dying.IsDead || p.BlockInputs || IslandManager.IsLoading || PauseManager.IsPaused ||
                ChatManager.IsTyping || PlayerThinking.IsThinking) return;
            if (mine.Level <= 0)
            {
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                ChatManager.ChatMessage(T("Você ainda não tem mochila. Ela é vendida ao lado do mercadinho, nas vilas do Arquipélago.",
                    "You don't have a backpack yet. It's sold next to the store in the Archipelago villages."));
                return;
            }
            Open();
        }

        // ------------------------------------------------------------------ menu da mochila

        private const int Columns = 3;

        private static string ItemName(byte id)
        {
            var prefab = GameInfo.GetSpawnable(id);
            try { return prefab ? prefab.GetName() : "?"; }
            catch { return prefab ? prefab.name : "?"; }
        }

        private static string Label(BagItem item)
        {
            string name = ItemName(item.ItemId);
            string extra = item.Worth > 0 ? $"${item.Worth:N0}" : "";
            if (item.Spice >= 0 && item.Spice < 3)
            {
                var (pt, en) = FishSeasoning.Name((SpiceKind)item.Spice);
                extra += (extra.Length > 0 ? " · " : "") + T(pt, en);
            }
            if (item.Drip) name = $"<color=#FFD35A>{name}</color>";
            return extra.Length > 0 ? $"{name}\n<size=75%>{extra}</size>" : name;
        }

        private static string HeldLabel()
        {
            var p = Player.LocalPlayer;
            var held = p ? p.Holding.HeldItem : null;
            if (!held || held.IsDestroying) return T("Guardar: nada na mão", "Store: empty hand");
            return T("Guardar", "Store") + ": " + held.GetName();
        }

        private static void StoreHeld()
        {
            var p = Player.LocalPlayer;
            var held = p ? p.Holding.HeldItem : null;
            if (!held || held.IsDestroying)
            {
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                StallMenu.SetStatus(T("Segure na mão o que quer guardar.", "Hold the item you want to store."), true);
                return;
            }
            Ask(Op.Store, held.ObjectId);
        }

        internal static void Open()
        {
            var rows = new List<IList<(Func<string> label, Action act)>> { new (Func<string>, Action)[] { (HeldLabel, StoreHeld) } };
            for (int i = 0; i < mine.Items.Length; i += Columns)
            {
                var row = new List<(Func<string> label, Action act)>();
                for (int k = i; k < Math.Min(mine.Items.Length, i + Columns); k++)
                {
                    var item = mine.Items[k];
                    row.Add((() => Label(item), () => Ask(Op.Take, item.Uid)));
                }
                rows.Add(row);
            }
            rows.Add(new (Func<string>, Action)[] { (() => T("Sair", "Close"), StallMenu.Close) });
            StallMenu.Show(null, Service, T("Mochila", "Backpack"), () =>
                $"{SizeName(mine.Level)} · {mine.Items.Length}/{BackpackData.Slots[mine.Level]}\n<size=22>" +
                (mine.Items.Length == 0 ? T("Vazia. Segure um item e guarde.", "Empty. Hold an item and store it.")
                    : T("Clique num item para tirar.", "Click an item to take it out.")) + "</size>", rows);
            if (!StallMenu.IsOpen || StallMenu.Service != Service) return;
            try
            {
                // nomes compridos em botões estreitos: deixa a letra encolher e corta com reticências
                var buttons = StallMenu.Buttons;
                for (int i = 0; i < buttons.Count - 1; i++)
                {
                    var text = buttons[i].GetComponentInChildren<TMP_Text>(true);
                    if (!text) continue;
                    if (text.transform.parent == buttons[i].transform)
                    {
                        text.rectTransform.anchorMin = Vector2.zero;
                        text.rectTransform.anchorMax = Vector2.one;
                        text.rectTransform.offsetMin = new Vector2(6, 2);
                        text.rectTransform.offsetMax = new Vector2(-6, -2);
                    }
                    text.richText = true;
                    text.alignment = TextAlignmentOptions.Center;
                    text.enableAutoSizing = true;
                    text.fontSizeMin = 13;
                    text.fontSizeMax = i == 0 ? 32 : 24;
                    text.textWrappingMode = TextWrappingModes.NoWrap;
                    text.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[mochila] menu: " + e); }
        }

        // ------------------------------------------------------------------ banca

        /// <summary>Lugar da banca em cada vila (medido nos modelos das ilhas): posição na ilha e para onde a frente olha.</summary>
        private static readonly Dictionary<string, (Vector3 pos, float rotY)> Places = new Dictionary<string, (Vector3, float)>
        {
            { "recife", (new Vector3(20.55f, 1.0f, -4.16f), -90f) },
            { "geleira", (new Vector3(-17.84f, 1.28f, -35.15f), 180f) },
            { "cemiterio", (new Vector3(12.116f, 3.652f, 13.54f), -162f) },
        };

        internal static void Build(IslandBuild b)
        {
            if (!Places.TryGetValue(b.Def.Key, out var place)) return;
            if (!Htfm.Exists("prop_mochila")) { Plugin.L.LogWarning("[mochila] modelo prop_mochila ausente"); return; }
            var go = Htfm.Spawn(Htfm.Load("prop_mochila"), b.Root, b.Root.gameObject.layer);
            go.name = "ArqBancaMochila";
            go.transform.localPosition = place.pos;
            go.transform.localRotation = Quaternion.Euler(0, place.rotY + 180f, 0); // a frente do modelo é -Z
            var outline = go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("mostra_")).Select(r => r.gameObject).ToArray();
            var counter = go.transform;
            var stall = StallInteractable.Create(counter, T("Mochila", "Backpack"), outline, () => OpenShop(counter));
            stall.transform.localPosition = new Vector3(0, .85f, 0);
            var box = stall.GetComponent<BoxCollider>();
            if (box) box.size = new Vector3(1.0f, 1.2f, .8f);
            Plugin.L.LogInfo($"[mochila] banca montada em {b.Def.Key}");
        }

        private static void OpenShop(Transform counter)
        {
            string Body()
            {
                string have = mine.Level <= 0 ? T("Você ainda não tem uma.", "You don't have one yet.")
                    : T($"A sua: {SizeName(mine.Level)}, {BackpackData.Slots[mine.Level]} espaços.", $"Yours: {SizeName(mine.Level)}, {BackpackData.Slots[mine.Level]} slots.");
                return T("Guarda peixe, tempero e arma.\nO que está dentro não cai quando você morre.", "Holds fish, spices and weapons.\nWhat's inside isn't dropped when you die.") +
                       $"\n<size=24>{have}</size>";
            }
            string Offer()
            {
                int next = mine.Level + 1;
                if (next > BackpackData.MaxLevel) return T("Você já tem a maior", "You already have the largest");
                return $"{SizeName(next)}\n<size=75%>{T($"{BackpackData.Slots[next]} espaços", $"{BackpackData.Slots[next]} slots")} · ${BackpackData.Costs[next]:N0}</size>";
            }
            StallMenu.Show(counter, ShopService, T("Mochila", "Backpack"), Body, new List<(Func<string> label, Action act)>
            {
                (Offer, () => { if (mine.Level < BackpackData.MaxLevel) Ask(Op.Buy, mine.Level + 1); }),
                (() => T("Sair", "Close"), StallMenu.Close),
            });
            if (!StallMenu.IsOpen || StallMenu.Service != ShopService || StallMenu.Buttons.Count == 0) return;
            var element = StallMenu.Buttons[0].GetComponent<LayoutElement>();
            if (element) element.preferredHeight = 84;
        }

        // ------------------------------------------------------------------ mochila nas costas

        private static readonly Dictionary<ulong, int> Looks = new Dictionary<ulong, int>();
        private static readonly Dictionary<Player, GameObject> Worn = new Dictionary<Player, GameObject>();
        private static float nextLook;
        private static bool lookFailed;

        private static void ReceiveLook(BagLook look, Channel channel) => Looks[look.Steam] = look.Level;

        private static void UpdateLooks()
        {
            foreach (var gone in Worn.Where(w => !w.Key || !w.Value).Select(w => w.Key).ToArray())
            {
                if (Worn[gone]) Object.Destroy(Worn[gone]);
                Worn.Remove(gone);
            }
            if (lookFailed) return;
            foreach (var p in PlayerManager.OtherPlayers)
            {
                if (!p || p.IsDeinitializing) continue;
                Looks.TryGetValue(p.SteamID, out int level);
                Worn.TryGetValue(p, out var worn);
                if (level <= 0) { if (worn) worn.SetActive(false); continue; }
                try
                {
                    if (!worn) Worn[p] = worn = Attach(p);
                    if (!worn) continue;
                    worn.SetActive(true);
                    foreach (Transform part in worn.transform)
                        part.gameObject.SetActive(part.name == "n1" || (part.name == "n2" && level >= 2) || (part.name.StartsWith("n3") && level >= 3));
                }
                catch (Exception e)
                {
                    lookFailed = true; // só visual: avisa uma vez e para de tentar
                    Plugin.L.LogWarning("[mochila] nas costas: " + e);
                    return;
                }
            }
        }

        /// <summary>O modelo está no espaço da malha do Character; a bindpose do osso Body leva dele para o osso.</summary>
        private static GameObject Attach(Player p)
        {
            foreach (var field in new[] { "_outfitRenderer", "_bodyRenderer" })
            {
                var skin = R.Get<SkinnedMeshRenderer>(typeof(PlayerSkin), p.Skin, field);
                if (!skin || !skin.sharedMesh) continue;
                var bones = skin.bones;
                int i = Array.FindIndex(bones, x => x && x.name == "Body");
                var poses = skin.sharedMesh.bindposes;
                if (i < 0 || i >= poses.Length) continue;
                var go = Htfm.Spawn(Htfm.Load("mochila"), bones[i], skin.gameObject.layer);
                go.name = "ArqMochila";
                go.transform.localPosition = poses[i].GetColumn(3);
                go.transform.localRotation = poses[i].rotation;
                go.transform.localScale = poses[i].lossyScale;
                return go;
            }
            return null; // a roupa ainda não carregou: tenta de novo no próximo segundo
        }
    }
}
