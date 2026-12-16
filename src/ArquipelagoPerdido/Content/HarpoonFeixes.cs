using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using ArquipelagoPerdido.Util;
using Newtonsoft.Json.Linq;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Arpoes soltos da gatling (1.2.5). A municao e a esteira presa ao arpao (HarpoonGatling, engatada de um
    /// HarpoonCrate), mas a contagem dela nao cabe no save do item. Ao salvar o mundo, o que sobra nas esteiras vira
    /// arpao solto do ultimo dono, gravado por Steam ID no campo ArqFeixes (sem mexer no que esta em jogo); depois de
    /// abrir o mundo, R com a gatling montada e sem caixote por perto usa esses arpoes. O anfitriao guarda a tabela, cada
    /// jogador so recebe o proprio numero. Os ganchos de save sao os do PersonalWallet.
    /// </summary>
    internal static class HarpoonFeixes
    {
        private const string SaveField = "ArqFeixes";
        private static readonly Dictionary<string, JObject> Saved = new Dictionary<string, JObject>();
        private static readonly Dictionary<ulong, int> Stock = new Dictionary<ulong, int>();

        /// <summary>Arpoes soltos do jogador local (o anfitriao manda a cada mudanca).</summary>
        internal static int Local { get; private set; }

        private static bool ServerReady => MoneyManager.Instance && MoneyManager.Instance.IsServerInitialized;

        // ------------------------------------------------------------------ save (ganchos do PersonalWallet)

        internal static void ClearSaves() => Saved.Clear();

        internal static void ReadSave(JObject json)
        {
            if (json[SaveField] is JObject entries && json["Name"] != null) Saved[json["Name"].ToString()] = entries;
        }

        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            Stock.Clear();
            if (world == null || !Saved.TryGetValue(world.Name, out var entries)) return;
            foreach (var e in entries.Properties())
                if (ulong.TryParse(e.Name, out ulong id) && int.TryParse(e.Value.ToString(), out int n) && n > 0) Stock[id] = n;
        }

        internal static void WriteSave(JObject json, string name)
        {
            var totals = new Dictionary<ulong, int>(Stock);
            foreach (var kv in HarpoonGatling.BeltsByOwner())
                totals[kv.Key] = (totals.TryGetValue(kv.Key, out int n) ? n : 0) + kv.Value;
            var entries = new JObject();
            foreach (var kv in totals) if (kv.Value > 0) entries[kv.Key.ToString()] = kv.Value;
            json[SaveField] = entries;
            Saved[name] = entries;
        }

        // ------------------------------------------------------------------ servidor

        internal static int Get(Player p) => p && Stock.TryGetValue(p.SteamID, out int n) ? n : 0;

        /// <summary>Servidor: tira ate 'max' arpoes soltos do jogador; devolve quantos tirou.</summary>
        internal static int TakeUpTo(Player p, int max)
        {
            if (!ServerReady || !p || max <= 0) return 0;
            int n = Get(p), take = Math.Min(n, max);
            if (take <= 0) return 0;
            Stock[p.SteamID] = n - take;
            Send(p, "", false);
            return take;
        }

        private static void Handle(NetworkConnection sender, Request m, Channel channel)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == sender);
            if (p && !p.IsDeinitializing) Send(p, "", false);
        }

        private static void Send(Player p, string text, bool error) =>
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new Update { Stock = Get(p), Text = text ?? "", Error = error });

        // ------------------------------------------------------------------ cliente

        /// <summary>Pede ao anfitriao o numero de arpoes soltos do jogador local.</summary>
        internal static void Query()
        {
            var p = Player.LocalPlayer;
            if (p) p.NetworkManager.ClientManager.Broadcast(new Request { Count = 0 });
        }

        private static void Receive(Update m, Channel channel)
        {
            Local = m.Stock;
            bool menu = StallMenu.IsOpen && StallMenu.Service == HarpoonWorkshop.Service;
            if (string.IsNullOrEmpty(m.Text)) { if (menu) StallMenu.Refresh(); return; }
            if (m.Error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            else AudioManager.PlayGlobalClip("Click", variation: true, 0.4f);
            if (menu) { StallMenu.SetStatus(m.Text, m.Error); StallMenu.Refresh(); }
            else ChatManager.ChatMessage(m.Text);
        }

        // ------------------------------------------------------------------ rede

        private struct Request : IBroadcast { public int Count; }
        private struct Update : IBroadcast { public int Stock; public string Text; public bool Error; }

        internal static void Register(NetworkManager net)
        {
            GenericWriter<Request>.SetWrite((w, m) => w.WriteInt32(m.Count));
            GenericReader<Request>.SetRead(r => new Request { Count = r.ReadInt32() });
            GenericWriter<Update>.SetWrite((w, m) => { w.WriteInt32(m.Stock); w.WriteString(m.Text); w.WriteBoolean(m.Error); });
            GenericReader<Update>.SetRead(r => new Update { Stock = r.ReadInt32(), Text = r.ReadStringAllocated(), Error = r.ReadBoolean() });
            net.ServerManager.RegisterBroadcast<Request>(Handle);
            net.ClientManager.RegisterBroadcast<Update>(Receive);
        }

        internal static void Unregister(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<Request>(Handle);
            net.ClientManager.UnregisterBroadcast<Update>(Receive);
        }
    }
}
