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
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Outcome = ArquipelagoPerdido.Content.BlackjackRules.Outcome;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Mesa de 21 do cassino (1.2.90): cada jogador aposta o próprio dinheiro contra o pirata, numa mão só dele, então
    /// vários jogam ao mesmo tempo sem esperar a vez. O anfitrião embaralha, cobra e paga; o cliente só vê as cartas
    /// que já foram abertas. As regras ficam em BlackjackRules.
    /// A aposta sai do bolso ao dar as cartas. Se o jogador cair no meio da mão, ela é encerrada como "parar"; se o
    /// mundo for fechado, o que estava em jogo volta no save (Owed).
    /// </summary>
    internal static class Blackjack
    {
        private const int Service = 140;
        private const float MaxDistance = 5f, RevealStep = .65f, GoneSeconds = 30f;
        private const long NewsFrom = 10000; // lucro a partir do qual a partida inteira fica sabendo
        private const int Hidden = -1;

        private enum Move { Sync, Deal, Hit, Stand, Double }
        private enum Refusal { None, Money, Bet, Far }

        private struct Ask : IBroadcast { public int Move, Bet; }

        private struct Table : IBroadcast
        {
            public int Bet, Result, Refusal;
            public bool InPlay, Doubled;
            public long Payout;
            public int[] Player, Dealer;
        }

        private struct News : IBroadcast { public int Client, Result; public long Profit; }

        private static string T(string pt, string en) => ModText.Pick(pt, en);

        // ------------------------------------------------------------------ anfitrião

        private sealed class Due { public ulong Steam; public long Amount, Profit; public float At; public Outcome Result; }

        private static readonly Dictionary<ulong, BlackjackRules.Round> Rounds = new Dictionary<ulong, BlackjackRules.Round>();
        private static readonly Dictionary<ulong, float> GoneSince = new Dictionary<ulong, float>();
        private static readonly List<Due> Dues = new List<Due>();
        private static NetworkManager net;
        private static float nextSweep;

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        internal static void StartWorld()
        {
            Rounds.Clear();
            GoneSince.Clear();
            Dues.Clear();
        }

        /// <summary>Dinheiro desse jogador que está na mesa (aposta aberta ou prêmio ainda não entregue): vai para o save.</summary>
        internal static long Owed(ulong steam) =>
            (Rounds.TryGetValue(steam, out var round) ? round.Bet : 0L) + Dues.Where(d => d.Steam == steam).Sum(d => d.Amount);

        private static void Receive(NetworkConnection connection, Ask ask, Channel channel)
        {
            try { Handle(connection, ask); }
            catch (Exception e) { Plugin.L.LogError("[21] pedido: " + e); }
        }

        private static void Handle(NetworkConnection connection, Ask ask)
        {
            if (!ServerReady) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p || !p.Transform || p.Dying.IsDead) return;
            ulong id = p.SteamID;
            Rounds.TryGetValue(id, out var round);
            var move = (Move)ask.Move;
            if (move == Move.Sync) { Send(p, round); return; }
            if (!NearTable(p.Transform.position)) { Send(p, round, Refusal.Far); return; }

            if (move == Move.Deal)
            {
                if (round != null) { Send(p, round); return; } // já tem mão aberta
                if (ask.Bet < BlackjackRules.MinBet || ask.Bet > BlackjackRules.MaxBet) { Send(p, null, Refusal.Bet); return; }
                if (!PersonalWallet.TryPay(p, ask.Bet)) { Send(p, null, Refusal.Money); return; }
                round = Rounds[id] = new BlackjackRules.Round(ask.Bet, n => UnityEngine.Random.Range(0, n));
            }
            else if (round == null) { Send(p, null); return; }
            else if (move == Move.Hit) round.Hit();
            else if (move == Move.Stand) round.Stand();
            else if (move == Move.Double)
            {
                if (!round.CanDouble) { Send(p, round); return; }
                if (!PersonalWallet.TryPay(p, round.Bet)) { Send(p, round, Refusal.Money); return; }
                round.Double();
            }
            if (round.Over) Finish(id, round, PersonalWallet.NameOf(p));
            Send(p, round);
        }

        /// <summary>Fecha a mão. O pagamento espera as cartas do pirata aparecerem, para o saldo não entregar o resultado.</summary>
        private static void Finish(ulong id, BlackjackRules.Round round, string name)
        {
            Rounds.Remove(id);
            Dues.Add(new Due { Steam = id, Amount = round.Payout, Profit = round.Payout - round.Bet, Result = round.Result, At = Time.time + RevealSeconds(round.Dealer.Count) });
            Plugin.L.LogInfo($"[21] {name}: {BlackjackRules.Total(round.Player)} x {BlackjackRules.Total(round.Dealer)}, aposta ${round.Bet}, {round.Result}, volta ${round.Payout}");
        }

        private static float RevealSeconds(int dealerCards) => RevealStep * Mathf.Max(1, dealerCards - 1) + .15f;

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
            if (Rounds.Count == 0 || PlayerManager.Players.Count == 0) return;
            foreach (ulong id in Rounds.Keys.ToArray())
            {
                if (PlayerManager.Players.Any(x => x && x.SteamID == id)) { GoneSince.Remove(id); continue; }
                if (!GoneSince.TryGetValue(id, out float since)) { GoneSince[id] = Time.time; continue; }
                if (Time.time - since < GoneSeconds) continue;
                GoneSince.Remove(id);
                var round = Rounds[id];
                round.Stand();
                Finish(id, round, "#" + id + " (saiu)");
            }
        }

        private static void Send(Player p, BlackjackRules.Round round, Refusal refusal = Refusal.None)
        {
            var table = new Table { Refusal = (int)refusal, Player = new int[0], Dealer = new int[0] };
            if (round != null)
            {
                table.Bet = round.Bet;
                table.InPlay = !round.Over;
                table.Doubled = round.Doubled;
                table.Result = (int)round.Result;
                table.Payout = round.Payout;
                table.Player = round.Player.ToArray();
                // a carta virada só sai do anfitrião quando a mão acaba
                table.Dealer = round.Over ? round.Dealer.ToArray() : new[] { round.Dealer[0], Hidden };
            }
            net.ServerManager.Broadcast(p.Owner, table);
        }

        // ------------------------------------------------------------------ rede

        private static void WriteCards(Writer w, int[] cards)
        {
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
            GenericWriter<Table>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Bet); w.WriteInt32(m.Result); w.WriteInt32(m.Refusal);
                w.WriteBoolean(m.InPlay); w.WriteBoolean(m.Doubled); w.WriteInt64(m.Payout);
                WriteCards(w, m.Player); WriteCards(w, m.Dealer);
            });
            GenericReader<Table>.SetRead(r => new Table
            {
                Bet = r.ReadInt32(), Result = r.ReadInt32(), Refusal = r.ReadInt32(),
                InPlay = r.ReadBoolean(), Doubled = r.ReadBoolean(), Payout = r.ReadInt64(),
                Player = ReadCards(r), Dealer = ReadCards(r),
            });
            GenericWriter<News>.SetWrite((w, m) => { w.WriteInt32(m.Client); w.WriteInt32(m.Result); w.WriteInt64(m.Profit); });
            GenericReader<News>.SetRead(r => new News { Client = r.ReadInt32(), Result = r.ReadInt32(), Profit = r.ReadInt64() });
            manager.ServerManager.RegisterBroadcast<Ask>(Receive);
            manager.ClientManager.RegisterBroadcast<Table>(ReceiveTable);
            manager.ClientManager.RegisterBroadcast<News>(ReceiveNews);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<Ask>(Receive);
            manager.ClientManager.UnregisterBroadcast<Table>(ReceiveTable);
            manager.ClientManager.UnregisterBroadcast<News>(ReceiveNews);
        }

        // ------------------------------------------------------------------ cliente: o que está na mesa

        private static Transform counter;
        /// <summary>As mesas de todas as ilhas: no mundo aberto (1.3.0) cada jogador pode estar numa mesa diferente.</summary>
        private static readonly List<Transform> Tables = new List<Transform>();
        internal static int TableCount => Tables.Count(t => t);

        private static bool NearTable(Vector3 pos)
        {
            Tables.RemoveAll(t => !t);
            return Tables.Any(t => Vector3.Distance(pos, t.position) <= MaxDistance);
        }
        private static Table seen = new Table { Player = new int[0], Dealer = new int[0] };
        private static int shown;          // quantas cartas do pirata já foram viradas
        private static float nextReveal;
        private static bool waiting;       // pedido no ar
        private static float askedAt;
        private static int wager = 1000;
        private static string quip = "";

        private static bool MenuOpen => StallMenu.IsOpen && StallMenu.Service == Service;
        private static bool HasCards => seen.Player.Length > 0;
        private static bool Revealing => HasCards && !seen.InPlay && shown < seen.Dealer.Length;

        private static void ReceiveTable(Table table, Channel channel)
        {
            waiting = false;
            var refusal = (Refusal)table.Refusal;
            if (refusal == Refusal.None || table.Player.Length > 0)
            {
                bool more = table.Player.Length > seen.Player.Length;
                seen = table;
                if (seen.InPlay) shown = 1;
                else if (HasCards)
                {
                    shown = 1;
                    nextReveal = Time.unscaledTime + RevealStep;
                    quip = Quip((Outcome)seen.Result);
                }
                if (more && MenuOpen) AudioManager.PlayGlobalClip("Click", variation: true, .5f);
            }
            if (!MenuOpen) return;
            Draw();
            if (refusal == Refusal.Money) Deny(T("Você não tem esse dinheiro.", "You don't have that much money."));
            else if (refusal == Refusal.Bet) Deny(T($"A mesa aceita de ${BlackjackRules.MinBet:N0} a ${BlackjackRules.MaxBet:N0}.", $"The table takes ${BlackjackRules.MinBet:N0} to ${BlackjackRules.MaxBet:N0}."));
            else if (refusal == Refusal.Far) Deny(T("Chegue mais perto da mesa.", "Get closer to the table."));
        }

        private static void ReceiveNews(News news, Channel channel)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner.ClientId == news.Client);
            string who = p ? PersonalWallet.NameOf(p) : "#" + news.Client;
            ChatManager.ChatMessage((Outcome)news.Result == Outcome.Blackjack
                ? T($"{who} fez vinte-e-um de cara e levou ${news.Profit:N0} do pirata!", $"{who} hit a blackjack and took ${news.Profit:N0} from the pirate!")
                : T($"{who} levou ${news.Profit:N0} do pirata na mesa de 21!", $"{who} took ${news.Profit:N0} from the pirate at the blackjack table!"));
        }

        private static void Deny(string text)
        {
            AudioManager.PlayGlobalClip("Error", variation: true, .3f);
            StallMenu.SetStatus(text, true);
        }

        /// <summary>Todo quadro (Runner): pagamentos do anfitrião e o pirata virando as cartas.</summary>
        internal static void Tick()
        {
            ServerTick();
            if (!Revealing) return;
            if (!MenuOpen) { shown = seen.Dealer.Length; return; }
            if (Time.unscaledTime < nextReveal) return;
            nextReveal = Time.unscaledTime + RevealStep;
            shown = Mathf.Max(2, shown + 1);
            AudioManager.PlayGlobalClip("Click", variation: true, .5f);
            Draw();
            if (Revealing || !counter) return;
            var result = (Outcome)seen.Result;
            if (result == Outcome.Blackjack) AudioManager.PlayClipAt("CasinoWinEpic", counter.position, false, AudioDistance.Short, .8f);
            else if (result == Outcome.Win) AudioManager.PlayClipAt("CasinoWinGrey", counter.position, false, AudioDistance.Short, .9f);
            else if (result != Outcome.Push) AudioManager.PlayGlobalClip("Error", variation: true, .25f);
        }

        private static void Request(Move move, int bet = 0)
        {
            var p = Player.LocalPlayer;
            if (!p || Revealing) return;
            if (waiting && Time.unscaledTime - askedAt < 2f) return; // clique duplo não vira duas cartas
            waiting = true;
            askedAt = Time.unscaledTime;
            p.NetworkManager.ClientManager.Broadcast(new Ask { Move = (int)move, Bet = bet });
        }

        // ------------------------------------------------------------------ menu

        private static void Open()
        {
            waiting = false;
            if (!seen.InPlay) Clear();
            Draw();
            if (MenuOpen) Request(Move.Sync); // pode haver uma mão aberta de antes
        }

        private static void Clear() => seen = new Table { Player = new int[0], Dealer = new int[0] };

        private static int Limit => Mathf.Min(BlackjackRules.MaxBet, MoneyManager.Money);

        private static void Bet(int value)
        {
            wager = Mathf.Clamp(value, BlackjackRules.MinBet, Mathf.Max(BlackjackRules.MinBet, Limit));
            AudioManager.PlayGlobalClip("Click", variation: true, .4f);
            StallMenu.SetStatus("", false);
            StallMenu.Refresh();
        }

        private static void Deal()
        {
            if (MoneyManager.Money < wager) { Deny(T("Você não tem esse dinheiro.", "You don't have that much money.")); return; }
            Request(Move.Deal, wager);
        }

        private static string Body()
        {
            string pocket = T("Seu bolso", "Your pocket") + $": ${MoneyManager.Money:N0}";
            if (!HasCards)
                return T("Chegue mais perto de 21 que o pirata, sem passar.\nEle compra até 17. Vinte-e-um de cara paga 3 para 2.",
                         "Get closer to 21 than the pirate without going over.\nHe draws to 17. A blackjack pays 3 to 2.") +
                       $"\n<size=24>{pocket}</size>\n<size=40><color=#FFD35A>{T("Aposta", "Bet")}: ${wager:N0}</color></size>";
            string bet = $"{T("Aposta", "Bet")}: ${seen.Bet:N0}{(seen.Doubled ? T(" (dobrada)", " (doubled)") : "")}";
            if (seen.InPlay || Revealing) return $"<size=32><color=#FFD35A>{bet}</color></size>\n<size=22>{pocket}</size>";
            long profit = seen.Payout - seen.Bet;
            string line;
            switch ((Outcome)seen.Result)
            {
                case Outcome.Blackjack: line = $"<color=#FFD35A>{T("VINTE-E-UM!", "BLACKJACK!")} +${profit:N0}</color>"; break;
                case Outcome.Win: line = $"<color=#7CE08A>{T("Você ganhou", "You won")} ${profit:N0}</color>"; break;
                case Outcome.Push: line = T("Empate: a aposta voltou", "Push: your bet is back"); break;
                case Outcome.Bust: line = $"<color=#FF7A6B>{T("Passou de 21. Perdeu", "Over 21. You lost")} ${seen.Bet:N0}</color>"; break;
                default: line = $"<color=#FF7A6B>{T("O pirata venceu. Perdeu", "The pirate wins. You lost")} ${seen.Bet:N0}</color>"; break;
            }
            return $"<size=36>{line}</size>\n<size=22>“{quip}”</size>";
        }

        private static string Quip(Outcome result)
        {
            string[] lines;
            switch (result)
            {
                case Outcome.Blackjack: lines = new[] { T("Pelas barbas do Kraken! De cara?!", "By the Kraken's beard! Right off the deal?!"), T("Vira essa manga aí, deixa eu ver...", "Roll up that sleeve, let me see...") }; break;
                case Outcome.Win: lines = new[] { T("Sorte de marinheiro de primeira viagem.", "Beginner's luck, sailor."), T("Leva, leva. O mar devolve pra mim.", "Take it. The sea always pays me back."), T("Hmpf. Mais uma?", "Hmph. One more?") }; break;
                case Outcome.Push: lines = new[] { T("Nem pra mim, nem pra você.", "Neither yours nor mine."), T("Empate não enche baú.", "A tie fills no chest.") }; break;
                case Outcome.Bust: lines = new[] { T("Olho grande afunda navio!", "Greed sinks ships!"), T("Uma carta a mais, um dobrão a menos.", "One card too many, one doubloon less.") }; break;
                default: lines = new[] { T("A casa agradece, marujo.", "The house thanks you, sailor."), T("Meu baú ficou mais pesado, hehe.", "My chest just got heavier, heh."), T("Um olho só e enxergo melhor que você.", "One eye and I still see better than you.") }; break;
            }
            return lines[UnityEngine.Random.Range(0, lines.Length)];
        }

        private static void Draw()
        {
            if (!counter) return;
            var rows = new List<IList<(Func<string> label, Action act)>>();
            (Func<string>, Action) B(string pt, string en, Action act) => (() => T(pt, en), act);
            if (!HasCards)
            {
                rows.Add(new[] { B("+100", "+100", () => Bet(wager + 100)), B("+1.000", "+1,000", () => Bet(wager + 1000)), B("+10.000", "+10,000", () => Bet(wager + 10000)) });
                rows.Add(new[] { B("Mínimo", "Minimum", () => Bet(BlackjackRules.MinBet)), B("Metade", "Half", () => Bet(wager / 2)), B("Máximo", "Maximum", () => Bet(Limit)) });
                rows.Add(new[] { B("Dar as cartas", "Deal", Deal) });
                rows.Add(new[] { B("Sair", "Leave", StallMenu.Close) });
            }
            else if (seen.InPlay)
            {
                var plays = new List<(Func<string>, Action)> { B("Pedir", "Hit", () => Request(Move.Hit)), B("Parar", "Stand", () => Request(Move.Stand)) };
                if (seen.Player.Length == 2 && !seen.Doubled)
                    plays.Add(B("Dobrar", "Double", () =>
                    {
                        if (MoneyManager.Money < seen.Bet) Deny(T($"Para dobrar faltam ${seen.Bet - MoneyManager.Money:N0}.", $"You need ${seen.Bet - MoneyManager.Money:N0} more to double."));
                        else Request(Move.Double);
                    }));
                rows.Add(plays);
                rows.Add(new[] { B("Sair (a mão espera você)", "Leave (your hand will wait)", StallMenu.Close) });
            }
            else if (!Revealing)
            {
                int again = seen.Doubled ? seen.Bet / 2 : seen.Bet;
                rows.Add(new[] { ((Func<string>)(() => T("De novo", "Again") + $" (${again:N0})"), (Action)(() => { wager = again; Deal(); })), B("Mudar aposta", "Change bet", () => { wager = again; Clear(); Draw(); }) });
                rows.Add(new[] { B("Sair", "Leave", StallMenu.Close) });
            }
            StallMenu.Show(counter, Service, T("Mesa de 21", "Blackjack"), Body, rows);
            if (!MenuOpen || !HasCards) return;
            try { Lay(); }
            catch (Exception e) { Plugin.L.LogWarning("[21] cartas no menu: " + e); }
        }

        /// <summary>As duas fileiras de cartas, entre o texto e os botões.</summary>
        private static void Lay()
        {
            var panel = StallMenu.Content;
            int at = panel.childCount;
            var buttons = StallMenu.Buttons;
            if (buttons.Count > 0)
            {
                var row = buttons[0].transform;
                while (row.parent != panel) row = row.parent;
                at = row.GetSiblingIndex();
            }
            var his = new List<int>();
            for (int i = 0; i < seen.Dealer.Length && i < Mathf.Max(2, shown); i++) his.Add(i < shown ? seen.Dealer[i] : Hidden);
            bool open = !his.Contains(Hidden);
            Heading(panel, at++, T("Pirata", "Pirate") + $": {BlackjackRules.Total(his.Where(c => c >= 0))}{(open ? "" : " + ?")}");
            Cards(panel, at++, his);
            var mine = BlackjackRules.Value(seen.Player);
            Heading(panel, at++, T("Você", "You") + $": {mine.total}{(mine.soft && mine.total < 21 ? T($" ou {mine.total - 10}", $" or {mine.total - 10}") : "")}");
            Cards(panel, at, seen.Player);
        }

        private static void Heading(RectTransform panel, int index, string text)
        {
            var title = GameUi.Body(panel, text, 26);
            Fixed(title.gameObject, 560, -1);
            title.transform.SetSiblingIndex(index);
        }

        private static void Fixed(GameObject go, float width, float height)
        {
            var element = go.GetComponent<LayoutElement>();
            if (!element) element = go.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            if (height > 0) element.preferredHeight = height;
        }

        private const float CardWidth = 92, CardHeight = 128, RowWidth = 560;
        private static readonly Color Paper = new Color(.97f, .94f, .86f), InkBlack = new Color(.10f, .10f, .13f), InkRed = new Color(.78f, .15f, .15f),
            Back = new Color(.55f, .12f, .14f), Gold = new Color(.94f, .73f, .31f);

        private static void Cards(RectTransform panel, int index, IList<int> cards)
        {
            var row = new GameObject("Cartas", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(panel, false);
            row.SetSiblingIndex(index);
            Fixed(row.gameObject, RowWidth, CardHeight);
            // muitas cartas: ficam uma por cima da outra, com o canto do valor à vista
            float step = cards.Count < 2 ? 0 : Mathf.Min(CardWidth + 10, (RowWidth - CardWidth) / (cards.Count - 1));
            for (int i = 0; i < cards.Count; i++)
            {
                var card = Box(row, new Vector2(CardWidth, CardHeight), cards[i] < 0 ? Gold : InkBlack);
                card.anchoredPosition = new Vector2((i - (cards.Count - 1) / 2f) * step, 0);
                Face(card, cards[i]);
            }
        }

        private static void Face(RectTransform card, int value)
        {
            bool back = value < 0;
            var inner = Box(card, new Vector2(CardWidth - 6, CardHeight - 6), back ? Back : Paper);
            if (back)
            {
                Shape(inner, 4, 58, Gold, Vector2.zero);
                return;
            }
            var ink = BlackjackRules.Red(value) ? InkRed : InkBlack;
            int suit = value / 13;
            var rank = GameUi.Body(inner, BlackjackRules.RankName(value), 34);
            rank.color = ink;
            rank.alignment = TextAlignmentOptions.Center;
            rank.enableWordWrapping = false;
            rank.raycastTarget = false;
            rank.rectTransform.sizeDelta = new Vector2(44, 40);
            rank.rectTransform.anchoredPosition = new Vector2(-24, 41);
            Shape(inner, suit, 20, ink, new Vector2(-24, 15));
            Shape(inner, suit, 46, ink, new Vector2(13, -22));
        }

        private static RectTransform Box(RectTransform parent, Vector2 size, Color color)
        {
            var image = new GameObject("Carta", typeof(RectTransform)).AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = size;
            return rect;
        }

        private static void Shape(RectTransform parent, int shape, float size, Color color, Vector2 at)
        {
            var rect = Box(parent, Vector2.one * size, color);
            rect.GetComponent<Image>().sprite = Sprite(shape);
            rect.anchoredPosition = at;
        }

        private static readonly Sprite[] Sprites = new Sprite[5];

        /// <summary>Os naipes são desenhados por conta, porque a fonte do jogo pode não ter os símbolos.</summary>
        private static Sprite Sprite(int shape)
        {
            if (Sprites[shape]) return Sprites[shape];
            const int size = 64, sub = 4;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int s = 0; s < sub * sub; s++)
                        if (BlackjackRules.Ink(shape, (x + (s % sub + .5f) / sub) / size * 2 - 1, (y + (s / sub + .5f) / sub) / size * 2 - 1)) hits++;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / (sub * sub)));
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "ArqNaipe" + shape, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return Sprites[shape] = sprite;
        }

        // ------------------------------------------------------------------ a mesa na ilha

        /// <summary>Lugar em cada cassino, medido nos modelos das ilhas (chão plano e livre). A frente da mesa olha para rotY.</summary>
        private static readonly Dictionary<string, (Vector3 pos, float rotY)> Places = new Dictionary<string, (Vector3, float)>
        {
            { "recife", (new Vector3(-16.25f, 1.06f, 4.1f), -30f) },
            { "geleira", (new Vector3(15.87f, 1.30f, -35.6f), -95f) },
            { "cemiterio", (new Vector3(-15.76f, 3.685f, 12.24f), -135f) },
        };

        internal static void Build(IslandBuild b)
        {
            if (!Places.TryGetValue(b.Def.Key, out var place)) return;
            if (!Htfm.Exists("prop_mesa21")) { Plugin.L.LogWarning("[21] modelo prop_mesa21 ausente"); return; }
            var go = Htfm.Spawn(Htfm.Load("prop_mesa21"), b.Root, LayerMask.NameToLayer("Level"));
            go.name = "ArqMesa21";
            go.transform.localPosition = place.pos;
            go.transform.localRotation = Quaternion.Euler(0, place.rotY, 0);

            var top = new GameObject("Balcão").transform;
            top.SetParent(go.transform, false);
            top.localPosition = new Vector3(0, .8f, .09f); // o vendedor fica 0,8 m abaixo e 1,04 m atrás daqui
            var outline = go.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("mostra_")).Select(r => r.gameObject).ToArray();
            var stall = StallInteractable.Create(top, T("Mesa de 21 • jogar", "Blackjack • play"), outline, () => { counter = top; Open(); });
            stall.transform.localPosition = new Vector3(0, .15f, 0);
            var box = stall.GetComponent<BoxCollider>();
            if (box) box.size = new Vector3(2.1f, .6f, 1.1f); // baixo o bastante para dar para mirar no pirata e conversar
            counter = top;
            Tables.Add(top);

            byte id = (byte)(218 + b.Def.Id - ModIslands.FirstId);
            IslandContent.Vendor(b, top, id, "Roulette NPC",
                ("Senta aí, marujo! Vinte-e-um, sem choro.", "Sit down, sailor! Twenty-one, no crying."),
                ("Eu compro até 17. Depois disso, é entre você e o diabo.", "I draw to 17. After that it's between you and the devil."),
                ("Vinte-e-um de cara paga três para dois. Palavra de pirata!", "A blackjack pays three to two. Pirate's honor!"),
                ("Perdi um olho numa aposta. Nunca mais apostei... com outro crupiê.", "Lost an eye on a bet. Never bet again... with another dealer."));
            var pirate = top.GetComponentInChildren<NPC>(true);
            if (pirate) NpcSkins.Apply(pirate.gameObject, NpcSkins.ModelFor(id));
            else Plugin.L.LogWarning("[21] sem molde para o pirata: a mesa funciona sem ele");
            Plugin.L.LogInfo($"[21] mesa montada em {b.Def.Key}");
        }
    }
}
