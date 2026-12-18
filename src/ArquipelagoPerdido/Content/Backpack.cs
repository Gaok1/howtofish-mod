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
    /// Mochila (1.2.70): um item de verdade (BackpackItem) que guarda outros. Ocupa um espaço do inventário, cai inteira
    /// quando o jogador morre e abre para quem estiver com ela. Clique com ela na mão, ou F9 com ela no bolso.
    /// O que entra sai do mundo e vira SavedItem no anfitrião (BackpackData, pelo número da mochila); ao sair, nasce na
    /// mão pelo mesmo caminho do "comprar item" do jogo.
    /// Se a mochila sumir (lava, roleta, ilha descarregada), o anfitrião devolve outra com o mesmo conteúdo a quem
    /// segurou por último.
    /// </summary>
    internal static class Backpack
    {
        private const string SaveField = "ArqBags";
        internal const int Service = 130, ShopService = 131;

        /// <summary>Peek: conteúdo das mochilas que o jogador carrega, sem abrir o menu (a carta do radar pergunta).</summary>
        private enum Op { Open, Store, Take, Buy, Upgrade, Peek }

        /// <summary>Bag = ObjectId da mochila; Id = item, entrada ou nível, conforme o pedido.</summary>
        private struct BagRequest : IBroadcast { public int Op, Bag, Id; }

        private struct BagItem { public int Uid, Worth, Spice; public byte ItemId; public bool Drip; }

        /// <summary>Bag = -1: só um recado, sem conteúdo.</summary>
        private struct BagUpdate : IBroadcast
        {
            public int Bag, Level;
            public BagItem[] Items;
            public string Pt, En;
            public bool Error, Open;
        }

        private static string T(string pt, string en) => ModText.Pick(pt, en);
        private static string SizeName(int level) =>
            level <= 1 ? T("Mochila Pequena", "Small Backpack") : level == 2 ? T("Mochila Média", "Medium Backpack") : T("Mochila Grande", "Large Backpack");

        // ------------------------------------------------------------------ conteúdo e save (anfitrião)

        private static readonly Dictionary<string, JObject> Saves = new Dictionary<string, JObject>();
        private static readonly Dictionary<int, BackpackData> All = new Dictionary<int, BackpackData>();
        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        private static readonly Func<byte, Item, SavedItem> ToSaved =
            AccessTools.MethodDelegate<Func<byte, Item, SavedItem>>(AccessTools.Method(typeof(SaveManager), "ItemToSavedItem"));

        internal static void ClearSaves() => Saves.Clear();

        internal static void ReadSave(JObject save)
        {
            if (save[SaveField] is JObject data && save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        /// <summary>Depois do VillageMarket.StartWorld, que recria a tabela de temperos, e antes de o jogo criar os itens.</summary>
        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            All.Clear();
            MissingSince.Clear();
            if (world == null || !Saves.TryGetValue(world.Name, out var data)) return;
            foreach (var entry in data.Properties())
            {
                if (!int.TryParse(entry.Name, out int uid) || uid == 0 || !(entry.Value is JObject json)) continue;
                try
                {
                    var bag = BackpackData.FromJson(json, why => Plugin.L.LogWarning("[mochila] item do save pulado: " + why));
                    foreach (var e in bag.Items) if (e.Spice >= 0) VillageMarket.SetSpice(e.Item, e.Spice);
                    All[uid] = bag;
                }
                catch (Exception e) { Plugin.L.LogError($"[mochila] save da mochila {uid}: {e}"); }
            }
            if (All.Count > 0) Plugin.L.LogInfo($"[mochila] {All.Count} mochila(s) no save, {All.Values.Sum(b => b.Items.Count)} itens guardados");
        }

        internal static void WriteSave(JObject save)
        {
            var data = new JObject();
            foreach (var bag in All) data[bag.Key.ToString()] = bag.Value.ToJson();
            save[SaveField] = data;
            if (save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        /// <summary>Anfitrião: liga a mochila recém-criada ao conteúdo do número 'uid' (número novo se ele não existir).</summary>
        internal static void Bind(BackpackTag tag, int uid)
        {
            if (uid == 0 || !All.ContainsKey(uid))
            {
                if (uid != 0) Plugin.L.LogWarning($"[mochila] mochila {uid} sem conteúdo no save: começa vazia");
                do uid = UnityEngine.Random.Range(int.MinValue, int.MaxValue); while (uid == 0 || All.ContainsKey(uid));
                All[uid] = new BackpackData();
            }
            tag.Uid = uid;
            tag.GetComponent<Item>()._syncedRandomWeight.Value = All[uid].Level;
        }

        internal static int UidOf(BackpackTag tag)
        {
            if (tag.Uid == 0 && ServerReady) Bind(tag, 0); // criada por fora da loja (comando de desenvolvedor)
            return tag.Uid;
        }

        private static BackpackData DataOf(BackpackTag tag) => All[UidOf(tag)];

        // ------------------------------------------------------------------ nunca perder uma mochila (anfitrião)

        private static readonly Dictionary<int, float> MissingSince = new Dictionary<int, float>();
        private const float Grace = 10f; // carregar a partida, entrar e trocar de ilha levam alguns segundos
        private static float nextGuard;

        private static void Guard()
        {
            if (!ServerReady || All.Count == 0 || IslandManager.IsLoading || !R.GetStatic<bool>(typeof(SaveManager), "_worldItemsLoaded")) { MissingSince.Clear(); return; }

            var found = new HashSet<int>();
            foreach (var tag in BackpackTag.Live.ToArray())
            {
                if (!tag || !tag.Item || !tag.Item.IsSpawned || tag.Item.IsDestroying || tag.Item.IsDeinitializing) continue;
                int uid = UidOf(tag);
                if (!found.Add(uid))
                {
                    // a desaparecida voltou depois de devolvida: o conteúdo é o mesmo, sobra uma
                    if (!tag.Item.SyncedHolder) tag.Item.DestroyItem();
                    continue;
                }
                if (tag.Item.SyncedHolder) All[uid].Owner = tag.Item.SyncedHolder.SteamID;
            }
            // no bolso de quem está fora da partida
            var online = new HashSet<ulong>(PlayerManager.Players.Where(p => p).Select(p => p.SteamID));
            if (SaveManager.CurServerSave?.Players != null)
                foreach (var saved in SaveManager.CurServerSave.Players)
                {
                    if (saved == null || online.Contains(saved.SteamID)) continue;
                    foreach (var item in (saved.InventoryItems ?? new List<SavedItem>()).Append(saved.HeldItem))
                        if (item != null && item.Exists && item.ItemID == BackpackItem.Id) found.Add(BackpackData.ReadStamp(item));
                }

            foreach (int uid in All.Keys.ToArray())
            {
                if (found.Contains(uid)) { MissingSince.Remove(uid); continue; }
                if (!MissingSince.TryGetValue(uid, out float since)) { MissingSince[uid] = Time.time; continue; }
                if (Time.time - since < Grace) continue;
                var owner = PlayerManager.Players.FirstOrDefault(p => p && p.SteamID == All[uid].Owner);
                if (!owner || !owner.Transform || owner.Dying.IsDead || owner.IsDeinitializing) continue; // espera ele voltar
                var at = owner.Transform.position + owner.Transform.forward * .5f + Vector3.up * .9f;
                var item = Object.Instantiate(BackpackItem.Prefab, at, Quaternion.identity);
                Bind(item.GetComponent<BackpackTag>(), uid);
                Server.Instance.Spawn(item.gameObject);
                item.RigidbodySync.StartSimulateLocal();
                MissingSince.Remove(uid);
                Plugin.L.LogInfo($"[mochila] {uid} tinha sumido ({All[uid].Items.Count} itens): devolvida a {owner.name}");
                Say(owner, "Sua mochila reapareceu perto de você.", "Your backpack turned up next to you.");
            }
        }

        // ------------------------------------------------------------------ pedidos (anfitrião)

        private static void ReceiveRequest(NetworkConnection connection, BagRequest request, Channel channel)
        {
            if (!ServerReady) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p || p.IsDeinitializing || p.Dying.IsDead) return;
            var op = (Op)request.Op;
            BackpackTag tag = null;
            try
            {
                if (op == Op.Buy) { Buy(p); return; }
                if (op == Op.Peek)
                {
                    foreach (var carried in Carrying(p).Select(BackpackItem.Of).Where(t => t)) Send(p, carried);
                    return;
                }
                tag = Carried(p, request.Bag);
                if (!tag) { Say(p, "A mochila não está com você.", "You aren't carrying that backpack.", true); return; }
                var bag = DataOf(tag);
                switch (op)
                {
                    case Op.Open: Send(p, tag, open: true); break;
                    case Op.Store: Store(p, tag, bag, request.Id); break;
                    case Op.Take: Take(p, tag, bag, request.Id); break;
                    case Op.Upgrade: Upgrade(p, tag, bag, request.Id); break;
                }
            }
            catch (Exception e)
            {
                Plugin.L.LogError($"[mochila] {op} de {p.name}: {e}");
                Say(p, "Deu erro na mochila. O que estava guardado continua lá.", "Backpack error. What was stored is still there.", true);
            }
        }

        private static bool Usable(Item item, Player p) =>
            item && item.SyncedHolder == p && !item.IsDestroying && !item.IsDeinitializing;

        /// <summary>Tudo o que o jogador carrega: os bolsos em ordem e, se não estiver em nenhum, o que está na mão.</summary>
        private static List<Item> Carrying(Player p)
        {
            var items = new List<Item>();
            foreach (var slot in p.Inventory._items.OrderBy(x => x.Key)) if (Usable(slot.Value, p)) items.Add(slot.Value);
            var held = p.Holding.HeldItem;
            if (Usable(held, p) && !items.Contains(held)) items.Insert(0, held);
            return items;
        }

        private static BackpackTag Carried(Player p, int objectId) =>
            BackpackItem.Of(Carrying(p).FirstOrDefault(i => i.ObjectId == objectId));

        /// <summary>Por que este item não pode ser guardado, ou null se pode.</summary>
        private static (string pt, string en)? Refuse(Item item)
        {
            if (item.ID == BackpackItem.Id) return ("Mochila dentro de mochila, não!", "No backpacks inside backpacks!");
            if (item.DeadPlayer) return ("Um amigo não cabe na mochila.", "A friend won't fit in the backpack.");
            if (item.ID == Penguins.Id || (item.Creature && !item.Creature.IsDead))
                return ("Bicho vivo não entra na mochila.", "Living creatures can't go in the backpack.");
            if (item.Explosive) return ("Explosivo na mochila, não!", "No explosives in the backpack!");
            if (item.FishingRod && item.FishingRod.Bait && item.FishingRod.Bait.ItemOnBait)
                return ("Solte o peixe da vara primeiro.", "Release the fish from the rod first.");
            return null;
        }

        private static void Store(Player p, BackpackTag tag, BackpackData bag, int objectId)
        {
            var item = Carrying(p).FirstOrDefault(i => i.ObjectId == objectId);
            if (!item) { Send(p, tag); return; } // já entrou (clique repetido) ou não está mais com ele
            var no = Refuse(item);
            if (no.HasValue) { Send(p, tag, no.Value.pt, no.Value.en, true); return; }
            if (bag.Full) { Send(p, tag, "A mochila está cheia.", "The backpack is full.", true); return; }

            var saved = ToSaved(0, item); // o mod anota o tempero do peixe neste mesmo passo
            if (saved == null || !saved.Exists || !GameInfo.GetSpawnable(saved.ItemID))
            {
                Send(p, tag, "Esse item não pode ser guardado.", "This item can't be stored.", true);
                return;
            }
            bag.Add(saved, item.Creature ? item.TotalWorth : 0, VillageMarket.SpiceOf(saved));
            Plugin.L.LogInfo($"[mochila] {p.name} guardou {item.name} ({bag.Items.Count}/{bag.Capacity})");
            if (item == p.Holding.HeldItem) item.DestroyItem(); // some da mão, como a dose de tempero
            else
            {
                // no bolso o objeto está desligado: sai direto, como quando o jogador deixa a partida
                p.Inventory.RemoveItem(item);
                Server.Instance.Despawn(item.gameObject);
            }
            Send(p, tag);
        }

        /// <summary>
        /// Cria um item na mão do jogador: o caminho do Server.BuyItem com o preparo do PlayerInventory.LoadFromSave.
        /// O que estava na mão vai para um bolso. Null (com o recado dado) se não houver lugar.
        /// </summary>
        private static bool HandFree(Player p)
        {
            var held = p.Holding.HeldItem;
            if (p.Holding.UninitializedHeldItem) return false;
            if (held && (held.IsDestroying || held.IsDeinitializing || held.SyncedHolder != p)) return false;
            return !held || p.Inventory.ServerTryStoreHeldItem(held);
        }

        private static Item PutInHand(Player p, Item prefab, Action<Item> prepare)
        {
            p.Hands.PrepareForItemPickup(prefab.ID);
            if (p.Holding.HeldItem) p.Holding.SetHeldItem(null);
            var item = Object.Instantiate(prefab, p.CamObject.position + p.CamObject.forward * .6f, p.CamObject.rotation);
            try
            {
                item.SetSyncedHolder(p, forced: true);
                prepare(item);
                Server.Instance.Spawn(item.gameObject);
            }
            catch
            {
                if (item) Object.Destroy(item.gameObject);
                throw;
            }
            p.Holding.SetHeldItem(item);
            return item;
        }

        private const string NoRoomPt = "Sem espaço: esvazie a mão ou um bolso.", NoRoomEn = "No room: free your hand or a pocket.";

        private static void Take(Player p, BackpackTag tag, BackpackData bag, int uid)
        {
            var entry = bag.Find(uid);
            if (entry == null) { Send(p, tag); return; } // já saiu (clique repetido, ou um amigo tirou)
            var prefab = GameInfo.GetSpawnable(entry.Item.ItemID);
            if (!prefab)
            {
                Send(p, tag, "Esse item não existe nesta versão. Ele continua guardado.", "This item doesn't exist in this version. It stays stored.", true);
                return;
            }
            if (!HandFree(p)) { Send(p, tag, NoRoomPt, NoRoomEn, true); return; }
            var item = PutInHand(p, prefab, it =>
            {
                it.LoadFromSave(entry.Item);
                if (!it.Creature) return;
                it.Creature.ServerKillOnSpawn();
                if (entry.Item.IsDripCreature) it.Creature.SetDrip();
            });
            bag.Items.Remove(entry); // só depois de o item existir: se algo falhar antes, ele segue guardado
            Plugin.L.LogInfo($"[mochila] {p.name} tirou {item.name} ({bag.Items.Count}/{bag.Capacity})");
            Send(p, tag);
        }

        private static void Buy(Player p)
        {
            int price = BackpackData.Costs[1];
            if (!BackpackItem.Prefab) { Say(p, "Sem estoque agora.", "Out of stock.", true); return; }
            if (!PersonalWallet.CanPay(p, price)) { Say(p, "Saldo insuficiente.", "Insufficient funds.", true); return; }
            if (!HandFree(p)) { Say(p, NoRoomPt, NoRoomEn, true); return; }
            if (!PersonalWallet.TryPay(p, price)) return;
            try
            {
                var item = PutInHand(p, BackpackItem.Prefab, it => Bind(it.GetComponent<BackpackTag>(), 0));
                All[item.GetComponent<BackpackTag>().Uid].Owner = p.SteamID;
            }
            catch
            {
                PersonalWallet.Give(p, price);
                throw;
            }
            Plugin.L.LogInfo($"[mochila] {p.name} comprou uma mochila por ${price}");
            Say(p, "Mochila comprada! Clique com ela na mão, ou aperte F9 com ela no bolso.", "Backpack bought! Click while holding it, or press F9 with it in a pocket.");
        }

        private static void Upgrade(Player p, BackpackTag tag, BackpackData bag, int level)
        {
            // o nível pedido tem que ser o próximo: um clique repetido não compra dois
            if (level != bag.Level + 1 || level > BackpackData.MaxLevel) { Send(p, tag); return; }
            if (!PersonalWallet.TryPay(p, BackpackData.Costs[level])) { Say(p, "Saldo insuficiente.", "Insufficient funds.", true); return; }
            bag.Level = level;
            tag.Item._syncedRandomWeight.Value = level;
            Plugin.L.LogInfo($"[mochila] {p.name} aumentou a mochila para o nível {level}");
            Say(p, $"Agora cabem {bag.Capacity} itens!", $"It now holds {bag.Capacity} items!");
        }

        private static void Say(Player p, string pt, string en, bool error = false)
        {
            if (p && p.Owner.IsActive)
                p.NetworkManager.ServerManager.Broadcast(p.Owner, new BagUpdate { Bag = -1, Level = 1, Pt = pt, En = en, Error = error });
        }

        private static void Send(Player p, BackpackTag tag, string pt = "", string en = "", bool error = false, bool open = false)
        {
            if (!p || !p.Owner.IsActive) return;
            var bag = DataOf(tag);
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new BagUpdate
            {
                Bag = tag.Item.ObjectId, Level = bag.Level, Pt = pt, En = en, Error = error, Open = open,
                Items = bag.Items.Select(e => new BagItem
                {
                    Uid = e.Uid, Worth = e.Worth, Spice = e.Spice, ItemId = e.Item.ItemID, Drip = e.Item.IsDripCreature,
                }).ToArray(),
            });
        }

        // ------------------------------------------------------------------ rede

        internal static void Register(NetworkManager manager)
        {
            GenericWriter<BagRequest>.SetWrite((w, m) => { w.WriteInt32(m.Op); w.WriteInt32(m.Bag); w.WriteInt32(m.Id); });
            GenericReader<BagRequest>.SetRead(r => new BagRequest { Op = r.ReadInt32(), Bag = r.ReadInt32(), Id = r.ReadInt32() });
            GenericWriter<BagUpdate>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Bag);
                w.WriteInt32(m.Level);
                w.WriteString(m.Pt ?? "");
                w.WriteString(m.En ?? "");
                w.WriteBoolean(m.Error);
                w.WriteBoolean(m.Open);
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
                var m = new BagUpdate
                {
                    Bag = r.ReadInt32(), Level = r.ReadInt32(), Pt = r.ReadStringAllocated(), En = r.ReadStringAllocated(),
                    Error = r.ReadBoolean(), Open = r.ReadBoolean(),
                };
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
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<BagRequest>(ReceiveRequest);
            manager.ClientManager.UnregisterBroadcast<BagUpdate>(ReceiveUpdate);
        }

        // ------------------------------------------------------------------ cliente

        private static BagUpdate open = new BagUpdate { Bag = -1, Level = 1, Items = new BagItem[0] };
        private static float askedAt = -10, seenAt;
        private static string pocketsShown = "";

        private static void Ask(Op op, int bag, int id = 0)
        {
            var p = Player.LocalPlayer;
            if (!p || Time.unscaledTime - askedAt < .2f) return;
            askedAt = Time.unscaledTime;
            p.NetworkManager.ClientManager.Broadcast(new BagRequest { Op = (int)op, Bag = bag, Id = id });
        }

        internal static void RequestOpen(Item bag)
        {
            var p = Player.LocalPlayer;
            if (!p || !p.Transform || p.Dying.IsDead || p.BlockInputs || IslandManager.IsLoading || PauseManager.IsPaused ||
                ChatManager.IsTyping || PlayerThinking.IsThinking) return;
            Ask(Op.Open, bag.ObjectId);
        }

        /// <summary>A mochila que o jogador local carrega: a da mão primeiro.</summary>
        private static BackpackTag Mine()
        {
            var p = Player.LocalPlayer;
            if (!p) return null;
            return BackpackItem.Of(p.Holding.HeldItem) ?? Carrying(p).Select(BackpackItem.Of).FirstOrDefault(t => t);
        }

        private static bool MenuOpen => StallMenu.IsOpen && StallMenu.Service == Service;

        // ------------------------------------------------------------------ radar guardado (carta do Radar Náutico)

        /// <summary>ObjectId da mochila -> tem um radar dentro. O cliente fica sabendo por cada BagUpdate dela.</summary>
        private static readonly Dictionary<int, bool> RadarIn = new Dictionary<int, bool>();

        /// <summary>QA: o anfitrião faz como um cliente (pergunta pela rede em vez de olhar o próprio conteúdo).</summary>
        internal static bool QaAsClient;

        internal static bool IsRadar(byte id) => GameInfo.GetSpawnable(id) is Map;

        internal static void QaForgetRadar() => RadarIn.Clear();

        /// <summary>
        /// Uma das mochilas que o jogador local carrega (mão ou bolso) tem um radar dentro? Null = ainda não se sabe
        /// (cliente que nunca abriu essa mochila: PeekRadar pergunta). O anfitrião sabe na hora, o conteúdo é dele.
        /// </summary>
        internal static bool? CarriesRadar()
        {
            var p = Player.LocalPlayer;
            if (!p) return false;
            var bags = Carrying(p).Select(BackpackItem.Of).Where(t => t).ToList();
            if (bags.Count == 0) return false;
            if (ServerReady && !QaAsClient) return bags.Any(t => DataOf(t).Items.Any(e => IsRadar(e.Item.ItemID)));
            bool unknown = false;
            foreach (var t in bags)
            {
                if (!RadarIn.TryGetValue(t.Item.ObjectId, out bool has)) unknown = true;
                else if (has) return true;
            }
            return unknown ? (bool?)null : false;
        }

        /// <summary>Pede ao anfitrião o conteúdo das mochilas carregadas (a resposta é um BagUpdate de cada uma).</summary>
        internal static void PeekRadar()
        {
            var p = Player.LocalPlayer;
            var bag = Mine();
            if (!p || !bag) return;
            // fora do Ask: o limite de cliques do menu não pode engolir a pergunta
            p.NetworkManager.ClientManager.Broadcast(new BagRequest { Op = (int)Op.Peek, Bag = bag.Item.ObjectId });
        }

        /// <summary>Mochila que saiu da mão e dos bolsos: alguém pode mexer nela, o que se sabia perde a validade.</summary>
        private static void ForgetRadar()
        {
            if (RadarIn.Count == 0) return;
            var p = Player.LocalPlayer;
            var carried = p ? new HashSet<int>(Carrying(p).Where(i => i.ID == BackpackItem.Id).Select(i => i.ObjectId)) : new HashSet<int>();
            foreach (int id in RadarIn.Keys.Where(k => !carried.Contains(k)).ToList()) RadarIn.Remove(id);
        }

        private static void ReceiveUpdate(BagUpdate update, Channel channel)
        {
            string text = T(update.Pt, update.En);
            bool shop = StallMenu.IsOpen && StallMenu.Service == ShopService;
            if (update.Bag >= 0)
            {
                RadarIn[update.Bag] = update.Items != null && update.Items.Any(i => IsRadar(i.ItemId));
                // o Peek manda todas as mochilas que ele carrega: só a do menu aberto mexe no menu
                bool show = (MenuOpen && update.Bag == open.Bag) || (update.Open && !StallMenu.IsOpen);
                if (show || !MenuOpen) open = update;
                if (show) Show();
                if (show && string.IsNullOrEmpty(text)) AudioManager.PlayGlobalClip("Click", variation: true, 0.4f);
            }
            else if (shop) StallMenu.Refresh();
            if (string.IsNullOrEmpty(text)) return;
            AudioManager.PlayGlobalClip(update.Error ? "Error" : "Click", variation: true, update.Error ? 0.3f : 0.5f);
            if (MenuOpen || shop) StallMenu.SetStatus(text, update.Error);
            else ChatManager.ChatMessage(text);
        }

        /// <summary>Todo quadro (Runner).</summary>
        internal static void Tick()
        {
            if (Time.unscaledTime >= nextGuard)
            {
                nextGuard = Time.unscaledTime + 1f;
                UpdateWorn();
                Guard();
                ForgetRadar();
            }
            if (MenuOpen)
            {
                // largou, morreu ou passou a mochila: fecha. Mudou o que está nos bolsos: refaz a lista
                var p = Player.LocalPlayer;
                if (p && Carrying(p).Any(i => i.ObjectId == open.Bag)) seenAt = Time.unscaledTime;
                else if (!p || Time.unscaledTime - seenAt > .6f) { StallMenu.Close(); return; } // trocar da mão para o bolso leva um instante
                if (Pockets() != pocketsShown) Show();
            }
            if (Keyboard.current == null || !Keyboard.current.f9Key.wasPressedThisFrame) return;
            if (StallMenu.IsOpen)
            {
                if (StallMenu.Service == Service) StallMenu.Close();
                return;
            }
            var bag = Mine();
            if (bag) { RequestOpen(bag.Item); return; }
            var me = Player.LocalPlayer;
            if (!me || me.BlockInputs || ChatManager.IsTyping || PauseManager.IsPaused || PlayerThinking.IsThinking || me.Dying.IsDead) return;
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            ChatManager.ChatMessage(T("Você não está com uma mochila. Ela é vendida perto do mercadinho, nas vilas do Arquipélago.",
                "You aren't carrying a backpack. It's sold near the store in the Archipelago villages."));
        }

        // ------------------------------------------------------------------ menu

        private const int Columns = 3;

        private static List<Item> Storable()
        {
            var p = Player.LocalPlayer;
            return p ? Carrying(p).Where(i => i.ID != BackpackItem.Id).ToList() : new List<Item>();
        }

        private static string Pockets() => string.Join(",", Storable().Select(i => i.ObjectId));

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

        private static List<IList<(Func<string> label, Action act)>> Grid(List<(Func<string> label, Action act)> buttons)
        {
            var rows = new List<IList<(Func<string> label, Action act)>>();
            for (int i = 0; i < buttons.Count; i += Columns) rows.Add(buttons.GetRange(i, Math.Min(Columns, buttons.Count - i)));
            return rows;
        }

        private static void Show()
        {
            int bag = open.Bag;
            var pockets = Storable();
            pocketsShown = Pockets();
            seenAt = Time.unscaledTime;
            var store = pockets.Select<Item, (Func<string> label, Action act)>(i =>
            {
                int id = i.ObjectId;
                string name = i.GetName();
                return (() => name, () => Ask(Op.Store, bag, id));
            }).ToList();
            var take = open.Items.Select<BagItem, (Func<string> label, Action act)>(i => (() => Label(i), () => Ask(Op.Take, bag, i.Uid))).ToList();

            var rows = Grid(store);
            rows.AddRange(Grid(take));
            rows.Add(new (Func<string>, Action)[] { (() => T("Sair", "Close"), StallMenu.Close) });
            int count = open.Items.Length, room = BackpackData.Slots[Mathf.Clamp(open.Level, 1, BackpackData.MaxLevel)];
            string size = SizeName(open.Level);
            StallMenu.Show(null, Service, T("Mochila", "Backpack"), () => $"{size} · {count}/{room}", rows);
            if (!MenuOpen) return;
            try
            {
                var panel = StallMenu.Content;
                var buttons = StallMenu.Buttons;
                for (int i = 0; i < buttons.Count - 1; i++) Fit(buttons[i]);
                // títulos antes de cada grupo, de baixo para cima para os índices continuarem valendo
                Heading(panel, buttons[store.Count], take.Count > 0 ? T("Na mochila (clique para tirar)", "In the backpack (click to take out)")
                    : T("A mochila está vazia", "The backpack is empty"));
                if (store.Count > 0) Heading(panel, buttons[0], T("Com você (clique para guardar)", "With you (click to store)"));
            }
            catch (Exception e) { Plugin.L.LogWarning("[mochila] menu: " + e); }
        }

        /// <summary>Nome comprido em botão estreito: a letra encolhe e, no limite, corta com reticências.</summary>
        private static void Fit(Button button)
        {
            var element = button.GetComponent<LayoutElement>();
            if (element) { element.preferredWidth = Mathf.Min(element.preferredWidth, 273f); element.preferredHeight = 48; }
            var line = button.transform.parent.GetComponent<LayoutElement>();
            if (line && line.transform != StallMenu.Content) line.preferredHeight = 48;
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (!text) return;
            if (text.transform.parent == button.transform)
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
            text.fontSizeMax = 23;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static void Heading(RectTransform panel, Button before, string text)
        {
            var row = before.transform;
            while (row.parent != panel) row = row.parent;
            var title = GameUi.Body(panel, text, 22);
            var element = title.GetComponent<LayoutElement>();
            if (!element) element = title.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = 560;
            title.transform.SetSiblingIndex(row.GetSiblingIndex());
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
                var bag = Mine();
                return T("Ocupa um espaço do inventário e guarda peixe, tempero e arma.\nSe você morrer, ela cai com tudo dentro.",
                           "Takes one inventory slot and holds fish, spices and weapons.\nIf you die, it drops with everything inside.") +
                       (bag ? $"\n<size=24>{T("Com você", "With you")}: {SizeName(bag.Level)}, {BackpackData.Slots[bag.Level]} {T("espaços", "slots")}</size>" : "");
            }
            string Bigger()
            {
                var bag = Mine();
                if (!bag) return T("Aumentar: traga a sua mochila", "Upgrade: bring your backpack");
                int next = bag.Level + 1;
                if (next > BackpackData.MaxLevel) return T("A sua já é a maior", "Yours is already the largest");
                return $"{T("Aumentar para", "Upgrade to")} {SizeName(next)}\n<size=75%>{BackpackData.Slots[next]} {T("espaços", "slots")} · ${BackpackData.Costs[next]:N0}</size>";
            }
            StallMenu.Show(counter, ShopService, T("Mochila", "Backpack"), Body, new List<(Func<string> label, Action act)>
            {
                (() => $"{T("Comprar", "Buy")} {SizeName(1)}\n<size=75%>{BackpackData.Slots[1]} {T("espaços", "slots")} · ${BackpackData.Costs[1]:N0}</size>", () => Ask(Op.Buy, -1)),
                (Bigger, () => { var bag = Mine(); if (bag && bag.Level < BackpackData.MaxLevel) Ask(Op.Upgrade, bag.Item.ObjectId, bag.Level + 1); }),
                (() => T("Sair", "Close"), StallMenu.Close),
            });
            if (!StallMenu.IsOpen || StallMenu.Service != ShopService) return;
            for (int i = 0; i < 2 && i < StallMenu.Buttons.Count; i++)
            {
                var element = StallMenu.Buttons[i].GetComponent<LayoutElement>();
                if (element) { element.preferredWidth = 540; element.preferredHeight = 84; }
                var text = StallMenu.Buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (text) { text.enableAutoSizing = true; text.fontSizeMin = 16; text.fontSizeMax = 30; }
            }
        }

        // ------------------------------------------------------------------ nas costas

        private static readonly Dictionary<Player, GameObject> Worn = new Dictionary<Player, GameObject>();
        private static bool wornFailed;

        /// <summary>Quem tem a mochila no bolso aparece com ela nas costas para os outros. Na mão, é o próprio item.</summary>
        private static void UpdateWorn()
        {
            foreach (var gone in Worn.Where(w => !w.Key || !w.Value).Select(w => w.Key).ToArray())
            {
                if (Worn[gone]) Object.Destroy(Worn[gone]);
                Worn.Remove(gone);
            }
            if (wornFailed) return;
            foreach (var p in PlayerManager.OtherPlayers)
            {
                if (!p || p.IsDeinitializing) continue;
                try
                {
                    var bag = p.Inventory._items.Select(s => BackpackItem.Of(s.Value)).FirstOrDefault(t => t && t.Item != p.Holding.HeldItem);
                    Worn.TryGetValue(p, out var worn);
                    if (!bag) { if (worn) worn.SetActive(false); continue; }
                    if (!worn) Worn[p] = worn = Attach(p);
                    if (!worn) continue;
                    worn.SetActive(true);
                    foreach (Transform part in worn.transform) BackpackTag.Show(part.gameObject, bag.Level);
                }
                catch (Exception e)
                {
                    wornFailed = true; // só visual: avisa uma vez e para de tentar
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
