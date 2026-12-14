using System.Collections.Generic;
using System.Linq;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using Steamworks;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Cada jogador diz ao anfitrião qual versão do mod está rodando. Quem tem outra versão (ou não responde, por estar
    /// com um mod antigo que não conhece essa mensagem) é apontado no chat do anfitrião e barra a arena, que exige
    /// todos iguais. Antes disso a arena só "não carregava" e devolvia o dinheiro sem dizer por quê.
    /// </summary>
    internal static class Handshake
    {
        private struct Hello : IBroadcast { public string Version; }
        private struct Fault : IBroadcast { public string Text; }
        private static readonly Dictionary<int, string> faults = new Dictionary<int, string>();

        private const float GraceSeconds = 25f;
        private static readonly Dictionary<int, string> versions = new Dictionary<int, string>();
        private static readonly Dictionary<int, float> firstSeen = new Dictionary<int, float>();
        private static readonly HashSet<int> warned = new HashSet<int>();
        private static float nextCheck;

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        internal static void Register(NetworkManager manager)
        {
            GenericWriter<Hello>.SetWrite((w, m) => w.WriteString(m.Version ?? ""));
            GenericReader<Hello>.SetRead(r => new Hello { Version = r.ReadStringAllocated() });
            manager.ServerManager.RegisterBroadcast<Hello>(Receive);
            GenericWriter<Fault>.SetWrite((w, m) => w.WriteString(m.Text ?? ""));
            GenericReader<Fault>.SetRead(r => new Fault { Text = r.ReadStringAllocated() });
            manager.ServerManager.RegisterBroadcast<Fault>(ReceiveFault);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<Hello>(Receive);
            manager.ServerManager.UnregisterBroadcast<Fault>(ReceiveFault);
        }

        /// <summary>Cliente: conta ao servidor por que a arena não montou aqui (vai para o log do anfitrião).</summary>
        internal static void ReportFault(string text)
        {
            var p = Player.LocalPlayer;
            if (p) p.NetworkManager.ClientManager.Broadcast(new Fault { Text = text });
        }

        private static void ReceiveFault(NetworkConnection connection, Fault fault, Channel channel)
        {
            if (ServerReady) faults[connection.ClientId] = fault.Text;
        }

        internal static string FaultOf(Player p) => p && faults.TryGetValue(p.Owner.ClientId, out var f) ? f : null;

        internal static void StartWorld()
        {
            versions.Clear();
            faults.Clear();
            firstSeen.Clear();
            warned.Clear();
        }

        /// <summary>Versão que esse jogador informou, ou null se nunca respondeu.</summary>
        internal static string Of(Player p) => p && versions.TryGetValue(p.Owner.ClientId, out var v) ? v : null;

        private static bool IsHost(Player p) => p && p.SteamID == SteamUser.GetSteamID().m_SteamID;

        private static IEnumerable<Player> Others() =>
            PlayerManager.Players.Where(p => p && p.Owner.IsActive && !p.IsDeinitializing && !IsHost(p));

        /// <summary>Servidor: jogadores conectados que não têm exatamente a mesma versão do anfitrião.</summary>
        internal static List<string> Outdated() =>
            Others().Where(p => Of(p) != Plugin.Version)
                .Select(p => PersonalWallet.NameOf(p) + " (" + (Of(p) ?? "mod antigo ou sem resposta") + ")").ToList();

        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class Announce
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.LocalPlayer) return;
                __instance.NetworkManager.ClientManager.Broadcast(new Hello { Version = Plugin.Version });
            }
        }

        private static void Receive(NetworkConnection connection, Hello hello, Channel channel)
        {
            if (!ServerReady) return;
            versions[connection.ClientId] = hello.Version ?? "";
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p) return;
            if (IsHost(p) || hello.Version == Plugin.Version) return;
            Plugin.L.LogWarning($"[versão] {PersonalWallet.NameOf(p)} está com o mod {hello.Version}, o anfitrião com {Plugin.Version}");
            Warn(p, $"{PersonalWallet.NameOf(p)} está com o mod {hello.Version}; o seu é {Plugin.Version}. Todos precisam da mesma versão.");
            Arena.TellPlayer(p, $"Seu mod está na versão {hello.Version}, mas o anfitrião usa a {Plugin.Version}. Instale o zip novo na pasta do jogo.");
        }

        private static void Warn(Player who, string text)
        {
            if (!warned.Add(who.Owner.ClientId)) return;
            var host = PlayerManager.Players.FirstOrDefault(IsHost);
            if (host) Arena.TellPlayer(host, "⚠ " + text);
        }

        /// <summary>Servidor, uma vez por segundo: quem entrou e não se apresentou em 25 s está com mod antigo.</summary>
        internal static void ServerTick()
        {
            if (!ServerReady || Time.time < nextCheck) return;
            nextCheck = Time.time + 1f;
            foreach (var p in Others())
            {
                int id = p.Owner.ClientId;
                if (!firstSeen.ContainsKey(id)) firstSeen[id] = Time.time;
                if (versions.ContainsKey(id) || Time.time - firstSeen[id] < GraceSeconds) continue;
                if (warned.Contains(id)) continue;
                Plugin.L.LogWarning($"[versão] {PersonalWallet.NameOf(p)} não respondeu: mod antigo (sem a mensagem de versão) ou sem o mod");
                Warn(p, $"{PersonalWallet.NameOf(p)} não respondeu à versão: está com um mod antigo ou sem o mod. A arena não vai funcionar para ele.");
            }
        }
    }
}
