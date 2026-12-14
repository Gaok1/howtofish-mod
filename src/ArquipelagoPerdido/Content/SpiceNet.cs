using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: mensagens dos temperos, em broadcasts proprios do FishNet (mesmo padrao do Progress.Network). O cliente so
    /// pede (Hit, Use, Pick). Quem muda valor, cria item ou cria monstro e o anfitriao, que responde para todos
    /// (NodeState, Seasoning) ou para um jogador so (Notice, que so entra no menu de banca se vier dessa banca).
    ///
    /// O anfitriao guarda o ultimo NodeState de cada no e o ultimo Seasoning de cada tempero em curso, e reenvia os dois a
    /// quem entra: o cliente pede ao iniciar o jogador, como o ProgressRequest. O cliente guarda o ultimo estado recebido
    /// de cada no, para o no que so for montado depois da mensagem (TryLast).
    ///
    /// A logica fica com quem usa (SpiceNode, GrillSeasoning, SpiceBar...), pelos eventos abaixo. Os eventos *Received
    /// rodam so no anfitriao; os outros rodam em todo mundo, o anfitriao incluido (ele tambem e cliente).
    /// </summary>
    internal static class SpiceNet
    {
        /// <summary>Ferramenta do golpe (Hit.Tool).</summary>
        internal const byte ToolGolpe = 0, ToolPicareta = 1, ToolArpao = 2;

        // ------------------------------------------------------------------ mensagens

        /// <summary>Cliente: golpe num no de coleta (Node = Id do no; Tool = ToolGolpe, ToolPicareta ou ToolArpao).</summary>
        internal struct Hit : IBroadcast { public int Node; public byte Tool; }

        /// <summary>Cliente: usar uma dose num peixe (ObjectIds do peixe e da dose).</summary>
        internal struct Use : IBroadcast { public int Fish; public int Dose; }

        /// <summary>Cliente: arrancar uma pimenta do pe (Index = qual delas).</summary>
        internal struct Pick : IBroadcast { public int Node; public byte Index; }

        /// <summary>Cliente: quem entra pede o estado dos nos e dos temperos em curso.</summary>
        private struct NodesRequest : IBroadcast { public int Unused; }

        /// <summary>Anfitriao: estado de um no. Kind = SpiceKind; Mask: bit i ligado = a pimenta i ainda esta no pe.</summary>
        internal struct NodeState : IBroadcast
        {
            public int Node;
            public byte Kind;
            public Vector3 Pos;
            public byte HitsLeft;
            public bool Ready;
            public byte Mask;
        }

        /// <summary>Anfitriao: tempero em curso num peixe (Kind = SpiceKind, -1 = nenhum). Done = acabou (saiu da grelha).</summary>
        internal struct Seasoning : IBroadcast
        {
            public int Fish;
            public sbyte Kind;
            public byte Bursts;
            public bool Done;
        }

        /// <summary>
        /// Anfitriao: aviso para um jogador. Service = banca (VillageMarket.Stall) que pediu, -1 = nenhuma: o aviso so vai
        /// para o menu se for o menu dessa banca que estiver aberto; senao vai para o chat (como o VillageMarket.Reply).
        /// </summary>
        internal struct Notice : IBroadcast
        {
            public string Text;
            public bool Error;
            public int Service;
        }

        // ------------------------------------------------------------------ ganchos

        /// <summary>Anfitriao: um jogador golpeou um no.</summary>
        internal static event Action<Player, Hit> HitReceived;
        /// <summary>Anfitriao: um jogador usou uma dose.</summary>
        internal static event Action<Player, Use> UseReceived;
        /// <summary>Anfitriao: um jogador arrancou uma pimenta.</summary>
        internal static event Action<Player, Pick> PickReceived;
        /// <summary>Todos: estado novo de um no.</summary>
        internal static event Action<NodeState> NodeChanged;
        /// <summary>Todos: tempero novo ou atualizado num peixe.</summary>
        internal static event Action<Seasoning> SeasoningChanged;
        /// <summary>Todos: aviso recebido (depois de mostrado no chat ou no menu).</summary>
        internal static event Action<Notice> Noticed;

        private static NetworkManager net;
        /// <summary>Anfitriao: ultimo estado publicado de cada no.</summary>
        private static readonly Dictionary<int, NodeState> Published = new Dictionary<int, NodeState>();
        /// <summary>Anfitriao: ultimo estado de cada tempero em curso (sai no Done), para quem entra no meio.</summary>
        private static readonly Dictionary<int, Seasoning> Seasonings = new Dictionary<int, Seasoning>();
        /// <summary>Cliente: ultimo estado recebido de cada no.</summary>
        private static readonly Dictionary<int, NodeState> Known = new Dictionary<int, NodeState>();

        private static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        // ------------------------------------------------------------------ cliente -> anfitriao

        private static ClientManager Client
        {
            get
            {
                var p = Player.LocalPlayer;
                return p && p.NetworkManager ? p.NetworkManager.ClientManager : null;
            }
        }

        /// <summary>Cliente: pede o golpe num no. false = sem conexao.</summary>
        internal static bool SendHit(int node, byte tool)
        {
            var c = Client;
            if (c == null) return false;
            c.Broadcast(new Hit { Node = node, Tool = tool });
            return true;
        }

        /// <summary>Cliente: pede para usar a dose no peixe. false = sem conexao.</summary>
        internal static bool SendUse(int fish, int dose)
        {
            var c = Client;
            if (c == null) return false;
            c.Broadcast(new Use { Fish = fish, Dose = dose });
            return true;
        }

        /// <summary>Cliente: pede para arrancar a pimenta 'index' do no. false = sem conexao.</summary>
        internal static bool SendPick(int node, byte index)
        {
            var c = Client;
            if (c == null) return false;
            c.Broadcast(new Pick { Node = node, Index = index });
            return true;
        }

        /// <summary>Cliente: pede ao anfitriao o estado de todos os nos e dos temperos em curso (ao entrar).</summary>
        internal static void AskForNodes()
        {
            var c = Client;
            if (c != null) c.Broadcast(new NodesRequest());
        }

        // ------------------------------------------------------------------ anfitriao -> todos

        /// <summary>Anfitriao: publica o estado do no para todos e guarda para quem entrar depois.</summary>
        internal static void Publish(NodeState state)
        {
            if (!IsHost || !net) return;
            Published[state.Node] = state;
            net.ServerManager.Broadcast(state);
        }

        /// <summary>Anfitriao: publica o tempero em curso num peixe para todos.</summary>
        internal static void Publish(Seasoning state)
        {
            if (!IsHost || !net) return;
            // guarda o tempero em curso para reenviar a quem entrar (como o NodeState); o fim tira do cache.
            // ID negativo (qa_tempero_rede) nao e peixe de verdade: nao entra no cache
            if (state.Done || state.Kind < 0) Seasonings.Remove(state.Fish);
            else if (state.Fish >= 0) Seasonings[state.Fish] = state;
            net.ServerManager.Broadcast(state);
        }

        /// <summary>
        /// Anfitriao: avisa um jogador, no idioma do anfitriao (como os outros avisos do mod). 'stall' = resposta de uma
        /// banca (a Temperaria): vai para o menu dela se ele estiver aberto. Sem banca, sempre para o chat.
        /// </summary>
        internal static void Tell(Player player, string pt, string en, bool error, VillageMarket.Stall? stall = null)
        {
            if (!IsHost || !net || !player || player.Owner == null || !player.Owner.IsActive) return;
            net.ServerManager.Broadcast(player.Owner,
                new Notice { Text = ModText.Pick(pt, en), Error = error, Service = stall.HasValue ? (int)stall.Value : -1 });
        }

        /// <summary>O aviso vai para a linha de status do menu aberto (e nao para o chat)? So se for o menu da banca dele.</summary>
        internal static bool ToMenu(int service, bool menuOpen, int openService) => menuOpen && service >= 0 && openService == service;

        /// <summary>Anfitriao: o no deixou de existir (monte de neve que sumiu); para de reenviar o estado dele.</summary>
        internal static void Forget(int node)
        {
            Published.Remove(node);
            Known.Remove(node);
        }

        /// <summary>Cliente: ultimo estado recebido do no (para quem e montado depois da mensagem).</summary>
        internal static bool TryLast(int node, out NodeState state) => Known.TryGetValue(node, out state);

        // ------------------------------------------------------------------ recebimento

        /// <summary>Jogador vivo dono da conexao (anfitriao), ou null.</summary>
        private static Player Sender(NetworkConnection conn)
        {
            if (!IsHost || conn == null) return null;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == conn);
            return p && !p.IsDeinitializing && !p.Dying.IsDead ? p : null;
        }

        private static void ReceiveHit(NetworkConnection conn, Hit m, Channel channel)
        {
            var p = Sender(conn);
            if (p) Raise(HitReceived, p, m, "golpe");
        }

        private static void ReceiveUse(NetworkConnection conn, Use m, Channel channel)
        {
            var p = Sender(conn);
            if (p) Raise(UseReceived, p, m, "dose");
        }

        private static void ReceivePick(NetworkConnection conn, Pick m, Channel channel)
        {
            var p = Sender(conn);
            if (p) Raise(PickReceived, p, m, "pimenta");
        }

        private static void ReceiveRequest(NetworkConnection conn, NodesRequest m, Channel channel)
        {
            if (!IsHost || !net || conn == null) return;
            foreach (var s in Published.Values) net.ServerManager.Broadcast(conn, s);
            // temperos em curso; o peixe que sumiu sem o fim chegar (mundo fechando) sai do cache aqui
            var spawned = net.ServerManager.Objects?.Spawned;
            foreach (var fish in Seasonings.Keys.ToList())
            {
                if (spawned == null || !spawned.ContainsKey(fish)) { Seasonings.Remove(fish); continue; }
                net.ServerManager.Broadcast(conn, Seasonings[fish]);
            }
        }

        private static void ReceiveNode(NodeState m, Channel channel)
        {
            Known[m.Node] = m;
            Raise(NodeChanged, m, "estado do no");
        }

        private static void ReceiveSeasoning(Seasoning m, Channel channel) => Raise(SeasoningChanged, m, "tempero");

        private static void ReceiveNotice(Notice m, Channel channel)
        {
            if (m.Error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            // a resposta da banca vai para o menu dela; aviso do mundo (ou com outro menu aberto), para o chat
            if (ToMenu(m.Service, StallMenu.IsOpen, StallMenu.Service)) StallMenu.SetStatus(m.Text, m.Error);
            else ChatManager.ChatMessage(m.Text);
            Raise(Noticed, m, "aviso");
        }

        /// <summary>Chama cada inscrito separado: um que quebre nao cala os outros.</summary>
        private static void Raise<T>(Action<Player, T> evt, Player p, T m, string what)
        {
            if (evt == null) return;
            foreach (Action<Player, T> h in evt.GetInvocationList())
            {
                try { h(p, m); }
                catch (Exception e) { Plugin.L.LogError($"[tempero] {what}: {e}"); }
            }
        }

        private static void Raise<T>(Action<T> evt, T m, string what)
        {
            if (evt == null) return;
            foreach (Action<T> h in evt.GetInvocationList())
            {
                try { h(m); }
                catch (Exception e) { Plugin.L.LogError($"[tempero] {what}: {e}"); }
            }
        }

        // ------------------------------------------------------------------ registro

        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class RegisterSpiceMessages
        {
            private static void Postfix(NetworkManager ____netMan)
            {
                net = ____netMan;
                Published.Clear();
                Seasonings.Clear();
                Known.Clear();
                GenericWriter<Hit>.SetWrite((w, m) => { w.WriteInt32(m.Node); w.WriteUInt8Unpacked(m.Tool); });
                GenericReader<Hit>.SetRead(r => new Hit { Node = r.ReadInt32(), Tool = r.ReadUInt8Unpacked() });
                GenericWriter<Use>.SetWrite((w, m) => { w.WriteInt32(m.Fish); w.WriteInt32(m.Dose); });
                GenericReader<Use>.SetRead(r => new Use { Fish = r.ReadInt32(), Dose = r.ReadInt32() });
                GenericWriter<Pick>.SetWrite((w, m) => { w.WriteInt32(m.Node); w.WriteUInt8Unpacked(m.Index); });
                GenericReader<Pick>.SetRead(r => new Pick { Node = r.ReadInt32(), Index = r.ReadUInt8Unpacked() });
                GenericWriter<NodesRequest>.SetWrite((w, m) => w.WriteInt32(m.Unused));
                GenericReader<NodesRequest>.SetRead(r => new NodesRequest { Unused = r.ReadInt32() });
                GenericWriter<NodeState>.SetWrite((w, m) =>
                {
                    w.WriteInt32(m.Node);
                    w.WriteUInt8Unpacked(m.Kind);
                    w.WriteVector3(m.Pos);
                    w.WriteUInt8Unpacked(m.HitsLeft);
                    w.WriteBoolean(m.Ready);
                    w.WriteUInt8Unpacked(m.Mask);
                });
                GenericReader<NodeState>.SetRead(r => new NodeState
                {
                    Node = r.ReadInt32(), Kind = r.ReadUInt8Unpacked(), Pos = r.ReadVector3(),
                    HitsLeft = r.ReadUInt8Unpacked(), Ready = r.ReadBoolean(), Mask = r.ReadUInt8Unpacked(),
                });
                GenericWriter<Seasoning>.SetWrite((w, m) =>
                {
                    w.WriteInt32(m.Fish);
                    w.WriteInt8Unpacked(m.Kind);
                    w.WriteUInt8Unpacked(m.Bursts);
                    w.WriteBoolean(m.Done);
                });
                GenericReader<Seasoning>.SetRead(r => new Seasoning
                {
                    Fish = r.ReadInt32(), Kind = r.ReadInt8Unpacked(), Bursts = r.ReadUInt8Unpacked(), Done = r.ReadBoolean(),
                });
                GenericWriter<Notice>.SetWrite((w, m) => { w.WriteString(m.Text ?? ""); w.WriteBoolean(m.Error); w.WriteInt32(m.Service); });
                GenericReader<Notice>.SetRead(r => new Notice { Text = r.ReadStringAllocated(), Error = r.ReadBoolean(), Service = r.ReadInt32() });

                ____netMan.ServerManager.RegisterBroadcast<Hit>(ReceiveHit);
                ____netMan.ServerManager.RegisterBroadcast<Use>(ReceiveUse);
                ____netMan.ServerManager.RegisterBroadcast<Pick>(ReceivePick);
                ____netMan.ServerManager.RegisterBroadcast<NodesRequest>(ReceiveRequest);
                ____netMan.ClientManager.RegisterBroadcast<NodeState>(ReceiveNode);
                ____netMan.ClientManager.RegisterBroadcast<Seasoning>(ReceiveSeasoning);
                ____netMan.ClientManager.RegisterBroadcast<Notice>(ReceiveNotice);
            }
        }

        [HarmonyPatch(typeof(ConnectionManager), "OnDestroy")]
        private static class UnregisterSpiceMessages
        {
            private static void Prefix(NetworkManager ____netMan)
            {
                if (!____netMan) return;
                ____netMan.ServerManager.UnregisterBroadcast<Hit>(ReceiveHit);
                ____netMan.ServerManager.UnregisterBroadcast<Use>(ReceiveUse);
                ____netMan.ServerManager.UnregisterBroadcast<Pick>(ReceivePick);
                ____netMan.ServerManager.UnregisterBroadcast<NodesRequest>(ReceiveRequest);
                ____netMan.ClientManager.UnregisterBroadcast<NodeState>(ReceiveNode);
                ____netMan.ClientManager.UnregisterBroadcast<Seasoning>(ReceiveSeasoning);
                ____netMan.ClientManager.UnregisterBroadcast<Notice>(ReceiveNotice);
                net = null;
                Published.Clear();
                Seasonings.Clear();
                Known.Clear();
            }
        }

        /// <summary>Ao entrar na partida, o cliente pede o estado dos nos (o anfitriao responde so para ele).</summary>
        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskHostForNodes
        {
            private static void Postfix(Player __instance)
            {
                try
                {
                    if (__instance != Player.LocalPlayer) return;
                    Known.Clear();
                    AskForNodes();
                }
                catch (Exception e) { Plugin.L.LogWarning("[tempero] pedido dos nos ao anfitriao: " + e.Message); }
            }
        }

        /// <summary>Partida nova nao herda nos da anterior: o anfitriao esquece o que publicou, o cliente o que recebeu.</summary>
        [HarmonyPatch(typeof(Server), nameof(Server.OnStopServer))]
        private static class ForgetOnStopServer
        {
            private static void Prefix() { Published.Clear(); Seasonings.Clear(); }
        }

        [HarmonyPatch(typeof(Server), nameof(Server.OnStopClient))]
        private static class ForgetOnStopClient
        {
            private static void Prefix() => Known.Clear();
        }
    }
}
