using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Islands;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Museu de troféus como coleção (1.2.4): cada espécie da ilha tem sua vaga, e a peça só aparece depois que a espécie
    /// foi vendida (records, no save do mundo). O chefe aparece depois de derrotado (Progress). Antes a vitrine era fixa
    /// (Jamanta exposta sem nunca ter morrido, e sem os peixes da 1.2.0 e da 1.2.3).
    ///
    /// O registro é do anfitrião; os clientes recebem a lista como um bit por espécie (Id - 200), ao entrar e quando
    /// alguém vende uma espécie nova. As peças nascem todas na montagem e acendem/apagam quando MuseumVersion muda.
    /// </summary>
    internal sealed partial class VillageMarket
    {
        private static long museumFromHost;
        private static int museumVersion;
        private int museumShown = -1;
        private readonly List<(CreatureDef fish, GameObject piece)> museum = new List<(CreatureDef, GameObject)>();

        internal IReadOnlyList<(CreatureDef fish, GameObject piece)> MuseumPieces => museum;
        internal static int MuseumVersion => museumVersion;

        /// <summary>A coleção mudou (espécie nova, chefe derrotado, mundo novo, lista do anfitrião): as vitrines se refazem.</summary>
        internal static void MuseumChanged() => museumVersion++;

        private static long Bit(byte id) => id >= 200 ? 1L << (id - 200) : 0L; // byte: 200..255 cabe em 56 bits

        internal static bool Collected(CreatureDef c)
        {
            if (c.Boss == BossType.Boss) return Progress.Killed(c.Id);
            return Progress.IsHost ? records.ContainsKey(c.Id) : (museumFromHost & Bit(c.Id)) != 0;
        }

        /// <summary>Anfitrião: espécies vendidas neste mundo, um bit por Id - 200.</summary>
        internal static long MuseumMask()
        {
            long mask = 0;
            foreach (var id in records.Keys) mask |= Bit(id);
            return mask;
        }

        private static List<CreatureDef> Species(int island) => ModContent.Creatures.Where(c => c.IslandIndex == island).ToList();

        // ------------------------------------------------------------------ prateleiras

        /// <summary>Expositor em degraus: gun_1..5 na coluna da esquerda e gun_6..10 na da direita, de baixo para cima.</summary>
        private static readonly string[] ShelfSlots = { "gun_1", "gun_6", "gun_2", "gun_7", "gun_3", "gun_8", "gun_4", "gun_9" };
        private static readonly string[] MiniSlots = { "gun_5", "gun_9" };
        private static readonly string[] SideSlots = { "att_1", "att_2", "att_3", "att_4", "att_5", "att_6", "upg_sharp", "upg_ammo" };

        /// <summary>
        /// Chefe no topo da direita, minichefes no topo da esquerda (e no Cemitério, que tem dois, logo abaixo do chefe), os
        /// comuns do mais barato ao mais caro no resto do expositor e o que sobrar no balcão lateral. As vagas do balcão que
        /// sobram ficam com o pote dourado de antes.
        /// </summary>
        private void MuseumShelves(IslandBuild b)
        {
            var species = Species(island);
            var used = new HashSet<string>();
            void Put(string slot, CreatureDef fish, float width)
            {
                used.Add(slot);
                var piece = Fish(b, slot, fish, width);
                if (!piece) return;
                museum.Add((fish, piece));
                Shown(Stall.Museum, piece);
            }
            foreach (var boss in species.Where(c => c.Boss == BossType.Boss).Take(1)) Put("gun_10", boss, 1.15f);
            var minis = species.Where(c => c.Boss == BossType.Mini).ToList();
            for (int i = 0; i < minis.Count && i < MiniSlots.Length; i++) Put(MiniSlots[i], minis[i], .86f);
            var slots = ShelfSlots.Where(s => !used.Contains(s)).Select(s => (slot: s, width: .6f))
                .Concat(SideSlots.Select(s => (slot: s, width: .42f))).ToList();
            var commons = species.Where(c => c.Boss == BossType.None).OrderBy(c => c.Worth).ThenBy(c => c.Id).ToList();
            for (int i = 0; i < commons.Count && i < slots.Count; i++) Put(slots[i].slot, commons[i], slots[i].width);
            if (commons.Count > slots.Count)
                Plugin.L.LogWarning($"[museu] ilha {island}: {commons.Count - slots.Count} espécies sem vaga");
            var gold = Jar(Vfx.Orange);
            foreach (var slot in SideSlots.Where(s => !used.Contains(s)))
                if (b.TryMarker(slot, out _, out _))
                    Shown(Stall.Museum, Show(b.At(slot, "Troféu"), gold, .25f));
            RefreshMuseum();
        }

        private void RefreshMuseum()
        {
            museumShown = museumVersion;
            foreach (var (fish, piece) in museum)
                if (piece) piece.SetActive(Collected(fish));
        }

        // ------------------------------------------------------------------ rede

        private struct MuseumRequest : IBroadcast { public int Unused; }

        private struct MuseumUpdate : IBroadcast { public long Mask; }

        private static void RegisterMuseum(NetworkManager net)
        {
            GenericWriter<MuseumRequest>.SetWrite((w, m) => w.WriteInt32(m.Unused));
            GenericReader<MuseumRequest>.SetRead(r => new MuseumRequest { Unused = r.ReadInt32() });
            GenericWriter<MuseumUpdate>.SetWrite((w, m) => w.WriteInt64(m.Mask));
            GenericReader<MuseumUpdate>.SetRead(r => new MuseumUpdate { Mask = r.ReadInt64() });
            net.ServerManager.RegisterBroadcast<MuseumRequest>(MuseumAsked);
            net.ClientManager.RegisterBroadcast<MuseumUpdate>(MuseumReceived);
        }

        private static void UnregisterMuseum(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<MuseumRequest>(MuseumAsked);
            net.ClientManager.UnregisterBroadcast<MuseumUpdate>(MuseumReceived);
        }

        /// <summary>Anfitrião: manda a coleção para todo mundo que está conectado (espécie nova vendida).</summary>
        private static void SendMuseumToEveryone()
        {
            var server = InstanceFinder.ServerManager;
            if (!Progress.IsHost || server == null) return;
            var update = new MuseumUpdate { Mask = MuseumMask() };
            foreach (var p in PlayerManager.Players.Where(p => p && p.Owner != null && p.Owner.IsActive))
                server.Broadcast(p.Owner, update);
        }

        private static void MuseumAsked(NetworkConnection conn, MuseumRequest request, Channel channel)
        {
            var server = InstanceFinder.ServerManager;
            if (!Progress.IsHost || server == null || conn == null) return;
            server.Broadcast(conn, new MuseumUpdate { Mask = MuseumMask() });
        }

        private static void MuseumReceived(MuseumUpdate update, Channel channel)
        {
            if (Progress.IsHost) return; // o anfitrião lê o próprio registro
            museumFromHost = update.Mask;
            MuseumChanged();
        }

        /// <summary>Ao entrar na partida, o cliente pede a coleção (o anfitrião responde só para ele).</summary>
        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskHostForMuseum
        {
            private static void Postfix(Player __instance)
            {
                try
                {
                    if (__instance != Player.LocalPlayer) return;
                    museumFromHost = 0;
                    MuseumChanged();
                    __instance.NetworkManager.ClientManager.Broadcast(new MuseumRequest());
                }
                catch (Exception e) { Plugin.L.LogWarning("[museu] pedido ao anfitrião: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------ testes (DevBridge)

        internal static void DevRecord(byte id, float kg) => Keep(id, kg);

        internal static void DevForget(byte id)
        {
            if (!records.Remove(id)) return;
            MuseumChanged();
            SendMuseumToEveryone();
        }

        internal static bool DevHas(byte id, out float kg) => records.TryGetValue(id, out kg);
    }
}
