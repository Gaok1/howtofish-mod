using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using UnityEngine;
using Outcome = ArquipelagoPerdido.Content.BlackjackRules.Outcome;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Mesa de 21 do cassino (1.2.90; na mesa de verdade desde a 1.3.x): o jogador senta num dos 3 lugares de uma mesa
    /// (uma por ilha do mod) e aposta o proprio dinheiro contra o pirata, numa mao so dele. O anfitriao embaralha, cobra,
    /// paga e manda o estado de cada lugar para TODOS (quem esta perto ve as cartas na mesa); o cliente so anima
    /// (BlackjackTable) e o jogador sentado joga pela vista de cima (BlackjackSeat). As regras ficam em BlackjackRules.
    /// A aposta sai do bolso ao dar as cartas. Se o jogador cair no meio da mao, ela e encerrada como "parar"; se o
    /// mundo for fechado, o que estava em jogo volta no save (Owed).
    /// </summary>
    internal static class Blackjack
    {
        private const float MaxDistance = 5f, GoneSeconds = 30f, LeaveDistance = 9f;
        private const long NewsFrom = 10000; // lucro a partir do qual a partida inteira fica sabendo
        internal const int Hidden = -1, Seats = 3, Nobody = -1;

        internal enum Move { Sync, Sit, Leave, Deal, Hit, Stand, Double }
        internal enum Refusal { None, Money, Bet, Far, Full, Elsewhere, NoSeat }

        private struct Ask : IBroadcast { public int Move, Bet; }

        /// <summary>Resposta so para quem pediu: o lugar que ganhou ao sentar, ou o motivo da recusa.</summary>
        internal struct Reply : IBroadcast { public int Move, Refusal, Island, Index; }

        /// <summary>Estado publico de um lugar (vai para todos). Client = Nobody: lugar vazio. Number muda a cada mao.</summary>
        internal struct SeatState : IBroadcast
        {
            public int Island, Index, Client, Number, Bet, Result;
            public bool InPlay, Doubled;
            public long Payout;
            public int[] Player, Dealer;

            internal bool HasCards => Player != null && Player.Length > 0;
            internal bool Over => HasCards && !InPlay;
        }

        private struct News : IBroadcast { public int Client, Result; public long Profit; }

        private static string T(string pt, string en) => ModText.Pick(pt, en);

        // ------------------------------------------------------------------ anfitriao

        /// <summary>Um jogador sentado (o lugar fica dele enquanto a mao estiver aberta, mesmo se ele levantar).</summary>
        private sealed class Hand
        {
            public ulong Steam;
            public int Client, Island, Index, Number;
            public string Name;
            public BlackjackRules.Round Round, Last;
        }

        private sealed class Due { public ulong Steam; public long Amount, Profit; public float At; public Outcome Result; }

        private static readonly Dictionary<ulong, Hand> Hands = new Dictionary<ulong, Hand>();
        private static readonly Dictionary<ulong, float> GoneSince = new Dictionary<ulong, float>();
        private static readonly List<Due> Dues = new List<Due>();
        private static NetworkManager net;
        private static float nextSweep;

        /// <summary>Teste (DevBridge): a proxima mao sai deste baralho (cartas na ordem em que saem), uma vez.</summary>
        internal static int[] StackNext;

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        internal static void StartWorld()
        {
            Hands.Clear();
            GoneSince.Clear();
            Dues.Clear();
            StackNext = null;
        }

        /// <summary>Dinheiro desse jogador que esta na mesa (aposta aberta ou premio ainda nao entregue): vai para o save.</summary>
        internal static long Owed(ulong steam) =>
            (Hands.TryGetValue(steam, out var hand) && hand.Round != null ? hand.Round.Bet : 0L) + Dues.Where(d => d.Steam == steam).Sum(d => d.Amount);

        private static void Receive(NetworkConnection connection, Ask ask, Channel channel)
        {
            try { Handle(connection, ask); }
            catch (Exception e) { Plugin.L.LogError("[21] pedido: " + e); }
        }

        private static void Handle(NetworkConnection connection, Ask ask)
        {
            if (!ServerReady) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p || !p.Transform) return;
            ulong id = p.SteamID;
            Hands.TryGetValue(id, out var hand);
            var move = (Move)ask.Move;
            if (move == Move.Sync) { SendAll(p.Owner); return; }
            if (move == Move.Leave) { Leave(hand); return; }
            if (p.Dying.IsDead) return;
            var table = BlackjackTable.Nearest(p.Transform.position, MaxDistance);
            if (move == Move.Sit) { Sit(p, hand, table); return; }
            if (hand == null) { Answer(p, move, Refusal.NoSeat); return; }
            if (!table || table.Island != hand.Island) { Answer(p, move, Refusal.Far, hand); return; }
            hand.Client = p.Owner.ClientId;

            var round = hand.Round;
            int dealt = 0;
            if (move == Move.Deal)
            {
                if (round != null) { Broadcast(hand); return; } // ja tem mao aberta
                if (ask.Bet < BlackjackRules.MinBet || ask.Bet > BlackjackRules.MaxBet) { Answer(p, move, Refusal.Bet, hand); return; }
                if (!PersonalWallet.TryPay(p, ask.Bet)) { Answer(p, move, Refusal.Money, hand); return; }
                bool fresh = hand.Last != null;
                hand.Last = null;
                hand.Number++;
                var stacked = StackNext;
                StackNext = null;
                round = hand.Round = new BlackjackRules.Round(ask.Bet, n => UnityEngine.Random.Range(0, n), stacked);
                dealt = 4 + (fresh ? 100 : 0); // 100: o pirata recolhe a mao anterior antes
            }
            else if (round == null) { Broadcast(hand); return; }
            else if (move == Move.Hit) { round.Hit(); dealt = 1; }
            else if (move == Move.Stand) round.Stand();
            else if (move == Move.Double)
            {
                if (!round.CanDouble) { Broadcast(hand); return; }
                if (!PersonalWallet.TryPay(p, round.Bet)) { Answer(p, move, Refusal.Money, hand); return; }
                round.Double();
                dealt = 1;
            }
            if (round.Over) Finish(hand, dealt);
            Broadcast(hand);
        }

        private static void Sit(Player p, Hand hand, BlackjackTable table)
        {
            if (!table) { Answer(p, Move.Sit, Refusal.Far, hand); return; }
            if (hand != null)
            {
                if (hand.Island == table.Island)
                {
                    hand.Client = p.Owner.ClientId;
                    Answer(p, Move.Sit, Refusal.None, hand);
                    Broadcast(hand);
                    return;
                }
                if (hand.Round != null) { Answer(p, Move.Sit, Refusal.Elsewhere, hand); return; }
                Free(hand);
            }
            var taken = Hands.Values.Where(h => h.Island == table.Island).Select(h => h.Index).ToList();
            int seat = table.FreeSeatNear(p.Transform.position, taken);
            if (seat < 0) { Answer(p, Move.Sit, Refusal.Full); return; }
            hand = Hands[p.SteamID] = new Hand { Steam = p.SteamID, Client = p.Owner.ClientId, Name = PersonalWallet.NameOf(p), Island = table.Island, Index = seat };
            Plugin.L.LogInfo($"[21] {hand.Name} sentou na mesa {table.Key}, lugar {seat}");
            Answer(p, Move.Sit, Refusal.None, hand);
            Broadcast(hand);
        }

        /// <summary>Levantar: com a mao aberta o lugar continua dele ("a mao espera voce"); sem ela, o lugar fica livre.</summary>
        private static void Leave(Hand hand)
        {
            if (hand == null || hand.Round != null) return;
            Free(hand);
        }

        private static void Free(Hand hand)
        {
            Hands.Remove(hand.Steam);
            net.ServerManager.Broadcast(new SeatState { Island = hand.Island, Index = hand.Index, Client = Nobody, Player = new int[0], Dealer = new int[0] });
            Plugin.L.LogInfo($"[21] {hand.Name} levantou (lugar {hand.Index})");
        }

        /// <summary>Fecha a mao. O pagamento espera o pirata mostrar as cartas dele na mesa, para o saldo nao entregar o resultado.</summary>
        private static void Finish(Hand hand, int dealt)
        {
            var round = hand.Round;
            hand.Round = null;
            hand.Last = round;
            bool fresh = dealt >= 100;
            float delay = BlackjackTable.SettleSeconds(dealt % 100, round.Dealer.Count, hand.Number, fresh);
            Dues.Add(new Due { Steam = hand.Steam, Amount = round.Payout, Profit = round.Payout - round.Bet, Result = round.Result, At = Time.time + delay });
            Plugin.L.LogInfo($"[21] {hand.Name}: {BlackjackRules.Total(round.Player)} x {BlackjackRules.Total(round.Dealer)}, aposta ${round.Bet}, {round.Result}, volta ${round.Payout} em {delay:0.0} s");
        }

        private static void ServerTick()
        {
            if (!ServerReady) return;
            for (int i = Dues.Count - 1; i >= 0; i--)
            {
                var due = Dues[i];
                if (Time.time < due.At) continue;
                Dues.RemoveAt(i);
                PersonalWallet.GiveTo(due.Steam, due.Amount);
                var p = PlayerManager.Players.FirstOrDefault(x => x && x.SteamID == due.Steam);
                if (p && due.Profit > 0 && (due.Result == Outcome.Blackjack || due.Profit >= NewsFrom))
                    net.ServerManager.Broadcast(new News { Client = p.Owner.ClientId, Result = (int)due.Result, Profit = due.Profit });
            }
            if (Time.time < nextSweep) return;
            nextSweep = Time.time + 2f;
            if (Hands.Count == 0) return;
            foreach (var hand in Hands.Values.ToArray())
            {
                var p = PlayerManager.Players.FirstOrDefault(x => x && x.SteamID == hand.Steam);
                if (p)
                {
                    GoneSince.Remove(hand.Steam);
                    // sem mao aberta e longe da mesa: o lugar fica livre para outro
                    var table = BlackjackTable.Find(hand.Island);
                    if (hand.Round == null && p.Transform && (!table || Vector3.Distance(p.Transform.position, table.transform.position) > LeaveDistance))
                        Free(hand);
                    continue;
                }
                if (hand.Round == null) { Free(hand); continue; }
                if (!GoneSince.TryGetValue(hand.Steam, out float since)) { GoneSince[hand.Steam] = Time.time; continue; }
                if (Time.time - since < GoneSeconds) continue;
                GoneSince.Remove(hand.Steam);
                hand.Round.Stand();
                hand.Name += " (saiu)";
                Finish(hand, 0);
                Broadcast(hand);
                Free(hand);
            }
        }

        private static SeatState StateOf(Hand hand)
        {
            var s = new SeatState { Island = hand.Island, Index = hand.Index, Client = hand.Client, Number = hand.Number, Player = new int[0], Dealer = new int[0] };
            var round = hand.Round ?? hand.Last;
            if (round == null) return s;
            s.Bet = round.Bet;
            s.InPlay = !round.Over;
            s.Doubled = round.Doubled;
            s.Result = (int)round.Result;
            s.Payout = round.Payout;
            s.Player = round.Player.ToArray();
            // a carta virada so sai do anfitriao quando a mao acaba
            s.Dealer = round.Over ? round.Dealer.ToArray() : new[] { round.Dealer[0], Hidden };
            return s;
        }

        private static void Broadcast(Hand hand) => net.ServerManager.Broadcast(StateOf(hand));

        private static void SendAll(NetworkConnection to)
        {
            foreach (var hand in Hands.Values) net.ServerManager.Broadcast(to, StateOf(hand));
        }

        private static void Answer(Player p, Move move, Refusal refusal, Hand hand = null) =>
            net.ServerManager.Broadcast(p.Owner, new Reply { Move = (int)move, Refusal = (int)refusal, Island = hand?.Island ?? -1, Index = hand?.Index ?? -1 });

        // ------------------------------------------------------------------ rede

        private static void WriteCards(Writer w, int[] cards)
        {
            cards = cards ?? new int[0];
            w.WriteInt32(cards.Length);
            foreach (int c in cards) w.WriteInt32(c);
        }

        private static int[] ReadCards(Reader r)
        {
            var cards = new int[Mathf.Clamp(r.ReadInt32(), 0, 22)];
            for (int i = 0; i < cards.Length; i++) cards[i] = r.ReadInt32();
            return cards;
        }

        internal static void Register(NetworkManager manager)
        {
            net = manager;
            GenericWriter<Ask>.SetWrite((w, m) => { w.WriteInt32(m.Move); w.WriteInt32(m.Bet); });
            GenericReader<Ask>.SetRead(r => new Ask { Move = r.ReadInt32(), Bet = r.ReadInt32() });
            GenericWriter<Reply>.SetWrite((w, m) => { w.WriteInt32(m.Move); w.WriteInt32(m.Refusal); w.WriteInt32(m.Island); w.WriteInt32(m.Index); });
            GenericReader<Reply>.SetRead(r => new Reply { Move = r.ReadInt32(), Refusal = r.ReadInt32(), Island = r.ReadInt32(), Index = r.ReadInt32() });
            GenericWriter<SeatState>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Island); w.WriteInt32(m.Index); w.WriteInt32(m.Client); w.WriteInt32(m.Number);
                w.WriteInt32(m.Bet); w.WriteInt32(m.Result); w.WriteBoolean(m.InPlay); w.WriteBoolean(m.Doubled); w.WriteInt64(m.Payout);
                WriteCards(w, m.Player); WriteCards(w, m.Dealer);
            });
            GenericReader<SeatState>.SetRead(r => new SeatState
            {
                Island = r.ReadInt32(), Index = r.ReadInt32(), Client = r.ReadInt32(), Number = r.ReadInt32(),
                Bet = r.ReadInt32(), Result = r.ReadInt32(), InPlay = r.ReadBoolean(), Doubled = r.ReadBoolean(), Payout = r.ReadInt64(),
                Player = ReadCards(r), Dealer = ReadCards(r),
            });
            GenericWriter<News>.SetWrite((w, m) => { w.WriteInt32(m.Client); w.WriteInt32(m.Result); w.WriteInt64(m.Profit); });
            GenericReader<News>.SetRead(r => new News { Client = r.ReadInt32(), Result = r.ReadInt32(), Profit = r.ReadInt64() });
            manager.ServerManager.RegisterBroadcast<Ask>(Receive);
            manager.ClientManager.RegisterBroadcast<Reply>(ReceiveReply);
            manager.ClientManager.RegisterBroadcast<SeatState>(ReceiveSeat);
            manager.ClientManager.RegisterBroadcast<News>(ReceiveNews);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<Ask>(Receive);
            manager.ClientManager.UnregisterBroadcast<Reply>(ReceiveReply);
            manager.ClientManager.UnregisterBroadcast<SeatState>(ReceiveSeat);
            manager.ClientManager.UnregisterBroadcast<News>(ReceiveNews);
        }

        // ------------------------------------------------------------------ cliente

        /// <summary>Estados que chegaram antes da mesa existir neste cliente (ilha ainda montando).</summary>
        private static readonly Dictionary<(int, int), SeatState> Pending = new Dictionary<(int, int), SeatState>();
        private static Player syncedFor;

        internal static int TableCount => BlackjackTable.Count;

        /// <summary>Teste: ultimo estado recebido de cada lugar.</summary>
        internal static readonly Dictionary<(int, int), SeatState> Seen = new Dictionary<(int, int), SeatState>();

        private static void ReceiveSeat(SeatState s, Channel channel)
        {
            try
            {
                Seen[(s.Island, s.Index)] = s;
                var table = BlackjackTable.Find(s.Island);
                if (table) table.Apply(s);
                else Pending[(s.Island, s.Index)] = s;
                BlackjackSeat.OnSeat(s);
            }
            catch (Exception e) { Plugin.L.LogError("[21] estado do lugar: " + e); }
        }

        /// <summary>A mesa acabou de ser montada neste cliente: aplica o que ja tinha chegado para ela.</summary>
        internal static void Flush(BlackjackTable table)
        {
            foreach (var key in Pending.Keys.Where(k => k.Item1 == table.Island).ToList())
            {
                table.Apply(Pending[key]);
                Pending.Remove(key);
            }
        }

        private static void ReceiveReply(Reply reply, Channel channel)
        {
            try { BlackjackSeat.OnReply((Move)reply.Move, (Refusal)reply.Refusal, reply.Island, reply.Index); }
            catch (Exception e) { Plugin.L.LogError("[21] resposta: " + e); }
        }

        private static void ReceiveNews(News news, Channel channel)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner.ClientId == news.Client);
            string who = p ? PersonalWallet.NameOf(p) : "#" + news.Client;
            ChatManager.ChatMessage((Outcome)news.Result == Outcome.Blackjack
                ? T($"{who} fez vinte-e-um de cara e levou ${news.Profit:N0} do pirata!", $"{who} hit a blackjack and took ${news.Profit:N0} from the pirate!")
                : T($"{who} levou ${news.Profit:N0} do pirata na mesa de 21!", $"{who} took ${news.Profit:N0} from the pirate at the blackjack table!"));
        }

        /// <summary>Manda um pedido ao anfitriao.</summary>
        internal static void Request(Move move, int bet = 0)
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            p.NetworkManager.ClientManager.Broadcast(new Ask { Move = (int)move, Bet = bet });
        }

        /// <summary>Todo quadro (Runner): pagamentos do anfitriao, o jogador sentado e o pedido do estado das mesas.</summary>
        internal static void Tick()
        {
            ServerTick();
            var p = Player.LocalPlayer;
            if (p && p != syncedFor && BlackjackTable.Count > 0 && p.NetworkManager && p.NetworkManager.IsClientStarted)
            {
                syncedFor = p; // quem entra no meio pede o estado de todos os lugares uma vez
                Request(Move.Sync);
            }
            BlackjackSeat.Tick();
        }

        // ------------------------------------------------------------------ a mesa na ilha

        /// <summary>Lugar em cada cassino, medido nos modelos das ilhas (chao plano e livre). A frente da mesa olha para rotY.</summary>
        private static readonly Dictionary<string, (Vector3 pos, float rotY)> Places = new Dictionary<string, (Vector3, float)>
        {
            { "recife", (new Vector3(-16.25f, 1.06f, 4.1f), -30f) },
            { "geleira", (new Vector3(15.87f, 1.30f, -35.6f), -95f) },
            { "cemiterio", (new Vector3(-15.76f, 3.685f, 12.24f), -135f) },
        };

        internal static void Build(IslandBuild b)
        {
            if (!Places.TryGetValue(b.Def.Key, out var place)) return;
            if (!Assets.Htfm.Exists("prop_mesa21")) { Plugin.L.LogWarning("[21] modelo prop_mesa21 ausente"); return; }
            var model = Assets.Htfm.Load("prop_mesa21");
            var go = Assets.Htfm.Spawn(model, b.Root, LayerMask.NameToLayer("Level"));
            go.name = "ArqMesa21";
            go.transform.localPosition = place.pos;
            go.transform.localRotation = Quaternion.Euler(0, place.rotY, 0);
            var table = go.AddComponent<BlackjackTable>();
            table.Island = b.Def.Id;
            table.Key = b.Def.Key;
            table.Init(model);

            var top = new GameObject("Balcão").transform;
            top.SetParent(go.transform, false);
            top.localPosition = new Vector3(0, .8f, .09f); // o vendedor fica 0,8 m abaixo e 1,04 m atras daqui (depois vai para o marcador)
            var outline = go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("mostra_")).Select(r => r.gameObject).ToArray();
            var stall = StallInteractable.Create(top, T("Mesa de 21 • sentar", "Blackjack • sit down"), outline, () => BlackjackSeat.AskToSit(table));
            stall.transform.localPosition = new Vector3(0, .15f, 0);
            var box = stall.GetComponent<BoxCollider>();
            if (box) box.size = new Vector3(2.1f, .6f, 1.1f); // baixo o bastante para dar para mirar no pirata e conversar

            byte id = (byte)(218 + b.Def.Id - ModIslands.FirstId);
            IslandContent.Vendor(b, top, id, "Roulette NPC",
                ("Senta aí, marujo! Vinte-e-um, sem choro.", "Sit down, sailor! Twenty-one, no crying."),
                ("Eu compro até 17. Depois disso, é entre você e o diabo.", "I draw to 17. After that it's between you and the devil."),
                ("Vinte-e-um de cara paga três para dois. Palavra de pirata!", "A blackjack pays three to two. Pirate's honor!"),
                ("Perdi um olho numa aposta. Nunca mais apostei... com outro crupiê.", "Lost an eye on a bet. Never bet again... with another dealer."));
            var pirate = top.GetComponentInChildren<NPC>(true);
            if (pirate)
            {
                NpcSkins.Apply(pirate.gameObject, NpcSkins.ModelFor(id));
                table.SetPirate(pirate);
            }
            else Plugin.L.LogWarning("[21] sem molde para o pirata: a mesa funciona sem ele");
            Flush(table);
            Plugin.L.LogInfo($"[21] mesa montada em {b.Def.Key}");
        }
    }
}
