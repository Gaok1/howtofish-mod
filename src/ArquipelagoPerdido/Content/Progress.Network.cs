using System;
using System.Linq;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Os chefes derrotados ficam num arquivo do anfitriao, mas quem precisa da informacao e CADA cliente: o radar
    /// (RadarPatch) e o aviso no chat (IslandHints) chamam ModIslands.IsUnlocked na propria maquina. Sem isto so o
    /// anfitriao via a Geleira e o Cemiterio no radar; os outros chegavam de barco sem nunca ver o ponto.
    ///
    /// O servidor manda a lista como um bit por chefe: quando o cliente pede (ao entrar) e quando um chefe morre.
    /// Se a mensagem nao chegar, o cliente fica como antes (nada liberado), nunca com uma ilha a mais.
    /// </summary>
    internal static partial class Progress
    {
        /// <summary>Chefes que liberam a ilha seguinte, na ordem dos bits da mensagem.</summary>
        internal static readonly byte[] GateBosses = { 204, 214, 225 };

        private static int _fromHost;

        private struct ProgressRequest : IBroadcast { public int Unused; }

        private struct ProgressUpdate : IBroadcast { public int Mask; }

        private static bool ClientKilled(byte bossId)
        {
            int bit = Array.IndexOf(GateBosses, bossId);
            return bit >= 0 && (_fromHost & (1 << bit)) != 0;
        }

        private static int HostMask()
        {
            if (!Data.TryGetValue(SaveKey, out var killed) || killed == null) return 0;
            int mask = 0;
            for (int i = 0; i < GateBosses.Length; i++)
                if (killed.Contains(GateBosses[i])) mask |= 1 << i;
            return mask;
        }

        private static void SendTo(NetworkConnection conn, int mask)
        {
            var server = InstanceFinder.ServerManager;
            if (server == null || conn == null) return;
            server.Broadcast(conn, new ProgressUpdate { Mask = mask });
        }

        /// <summary>Anfitriao: manda a lista para todo mundo que esta conectado (chefe morreu).</summary>
        internal static void SendToEveryone()
        {
            if (!IsHost) return;
            int mask = HostMask();
            foreach (var p in PlayerManager.Players.Where(p => p && p.Owner != null && p.Owner.IsActive))
                SendTo(p.Owner, mask);
            Plugin.L.LogInfo($"[progresso] lista de chefes enviada aos jogadores (mascara {mask})");
        }

        private static void ReceiveRequest(NetworkConnection conn, ProgressRequest request, Channel channel)
        {
            if (!IsHost) return;
            SendTo(conn, HostMask());
        }

        private static void ReceiveUpdate(ProgressUpdate update, Channel channel)
        {
            if (IsHost) return; // o anfitriao le o proprio arquivo
            _fromHost = update.Mask;
            VillageMarket.MuseumChanged();
            var abertas = GateBosses.Where((_, i) => (update.Mask & (1 << i)) != 0).Select(b => b.ToString());
            Plugin.L.LogInfo($"[progresso] chefes ja derrotados neste save, segundo o anfitriao: {string.Join(", ", abertas)}");
        }

        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class RegisterProgressMessages
        {
            private static void Postfix(NetworkManager ____netMan)
            {
                GenericWriter<ProgressRequest>.SetWrite((w, m) => w.WriteInt32(m.Unused));
                GenericReader<ProgressRequest>.SetRead(r => new ProgressRequest { Unused = r.ReadInt32() });
                GenericWriter<ProgressUpdate>.SetWrite((w, m) => w.WriteInt32(m.Mask));
                GenericReader<ProgressUpdate>.SetRead(r => new ProgressUpdate { Mask = r.ReadInt32() });
                ____netMan.ServerManager.RegisterBroadcast<ProgressRequest>(ReceiveRequest);
                ____netMan.ClientManager.RegisterBroadcast<ProgressUpdate>(ReceiveUpdate);
            }
        }

        [HarmonyPatch(typeof(ConnectionManager), "OnDestroy")]
        private static class UnregisterProgressMessages
        {
            private static void Prefix(NetworkManager ____netMan)
            {
                if (!____netMan) return;
                ____netMan.ServerManager.UnregisterBroadcast<ProgressRequest>(ReceiveRequest);
                ____netMan.ClientManager.UnregisterBroadcast<ProgressUpdate>(ReceiveUpdate);
            }
        }

        /// <summary>Ao entrar na partida, o cliente pede a lista (o anfitriao responde so para ele).</summary>
        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskHostForProgress
        {
            private static void Postfix(Player __instance)
            {
                try
                {
                    if (__instance != Player.LocalPlayer) return;
                    _fromHost = 0;
                    __instance.NetworkManager.ClientManager.Broadcast(new ProgressRequest());
                }
                catch (Exception e) { Plugin.L.LogWarning("[progresso] pedido ao anfitriao: " + e.Message); }
            }
        }
    }
}
