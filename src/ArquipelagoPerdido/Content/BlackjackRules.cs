using System;
using System.Collections.Generic;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Regras da mesa de 21, sem nada do jogo (dá para testar fora dele). Carta: 0 a 51, valor = c % 13 (0 = ás, 12 = rei),
    /// naipe = c / 13 (espadas, copas, ouros, paus). Um baralho novo e embaralhado por mão.
    /// </summary>
    internal static class BlackjackRules
    {
        internal const int MinBet = 100, MaxBet = 50000;

        internal enum Outcome { None, Bust, Lose, Push, Win, Blackjack }

        internal static (int total, bool soft) Value(IEnumerable<int> cards)
        {
            int total = 0, aces = 0;
            foreach (int c in cards)
            {
                int rank = c % 13;
                total += rank == 0 ? 1 : Math.Min(10, rank + 1);
                if (rank == 0) aces++;
            }
            return aces > 0 && total <= 11 ? (total + 10, true) : (total, false);
        }

        internal static int Total(IEnumerable<int> cards) => Value(cards).total;

        internal static string RankName(int card)
        {
            int rank = card % 13;
            return rank == 0 ? "A" : rank < 10 ? (rank + 1).ToString() : rank == 10 ? "J" : rank == 11 ? "Q" : "K";
        }

        internal static bool Red(int card) => card / 13 == 1 || card / 13 == 2;

        /// <summary>Valores das fichas da mesa, da maior para a menor (indice = modelo ficha_&lt;valor&gt;).</summary>
        internal static readonly int[] ChipValues = { 10000, 5000, 1000, 500, 100 };

        /// <summary>
        /// Fichas de um valor, da maior para a menor (indices de ChipValues). O que sobra abaixo de 100 (o 3 para 2 de uma
        /// aposta pequena) vira mais uma ficha de 100 no desenho: o valor certo esta no texto.
        /// </summary>
        internal static List<int> Chips(long amount)
        {
            var chips = new List<int>();
            for (int i = 0; i < ChipValues.Length && amount > 0; i++)
                while (amount >= ChipValues[i] && chips.Count < 60)
                {
                    chips.Add(i);
                    amount -= ChipValues[i];
                }
            if (amount > 0) chips.Add(ChipValues.Length - 1);
            return chips;
        }

        /// <summary>Teste: o valor de uma mao com o as contado como 1 ou 11, em texto ("15" ou "7/17").</summary>
        internal static string Label(IEnumerable<int> cards)
        {
            var (total, soft) = Value(cards);
            return soft && total < 21 ? $"{total - 10}/{total}" : total.ToString();
        }

        /// <summary>Uma mão de um jogador contra o pirata.</summary>
        internal sealed class Round
        {
            internal readonly List<int> Player = new List<int>(), Dealer = new List<int>();
            internal int Bet;
            internal bool Doubled;
            internal Outcome Result;
            private readonly List<int> deck;

            internal bool Over => Result != Outcome.None;
            internal bool CanDouble => !Over && Player.Count == 2 && !Doubled;

            /// <summary><paramref name="pick"/>(n) devolve um inteiro de 0 a n-1. <paramref name="stacked"/>: baralho pronto (testes).</summary>
            internal Round(int bet, Func<int, int> pick, IEnumerable<int> stacked = null)
            {
                Bet = bet;
                deck = new List<int>();
                if (stacked != null) deck.AddRange(stacked);
                else
                {
                    for (int i = 0; i < 52; i++) deck.Add(i);
                    for (int i = 51; i > 0; i--)
                    {
                        int j = pick(i + 1);
                        (deck[i], deck[j]) = (deck[j], deck[i]);
                    }
                }
                Player.Add(Draw()); Dealer.Add(Draw());
                Player.Add(Draw()); Dealer.Add(Draw());
                bool mine = Total(Player) == 21, his = Total(Dealer) == 21;
                if (mine && his) Result = Outcome.Push;
                else if (mine) Result = Outcome.Blackjack;
                else if (his) Result = Outcome.Lose;
            }

            private int Draw()
            {
                int c = deck[0];
                deck.RemoveAt(0);
                return c;
            }

            internal void Hit()
            {
                if (Over) return;
                Player.Add(Draw());
                int total = Total(Player);
                if (total > 21) Result = Outcome.Bust;
                else if (total == 21) Stand();
            }

            /// <summary>Dobra a aposta (quem chama já cobrou a segunda metade), recebe uma carta e para.</summary>
            internal void Double()
            {
                if (!CanDouble) return;
                Doubled = true;
                Bet *= 2;
                Hit();
                Stand();
            }

            /// <summary>O pirata compra até 17 e para em qualquer 17.</summary>
            internal void Stand()
            {
                if (Over) return;
                while (Total(Dealer) < 17) Dealer.Add(Draw());
                int mine = Total(Player), his = Total(Dealer);
                Result = his > 21 || mine > his ? Outcome.Win : mine == his ? Outcome.Push : Outcome.Lose;
            }

            /// <summary>Quanto volta para o bolso (a aposta já saiu dele): vitória paga 1 para 1, vinte-e-um de cara paga 3 para 2.</summary>
            internal long Payout
            {
                get
                {
                    switch (Result)
                    {
                        case Outcome.Blackjack: return Bet + Bet * 3L / 2;
                        case Outcome.Win: return Bet * 2L;
                        case Outcome.Push: return Bet;
                        default: return 0;
                    }
                }
            }
        }

        /// <summary>Desenho dos naipes (0 a 3) e da caveira do verso (4): o ponto (x, y), de -1 a 1 com y para cima, tem tinta?</summary>
        internal static bool Ink(int shape, float x, float y)
        {
            float ax = Math.Abs(x);
            bool Disc(float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
            bool Heart(float px, float py)
            {
                float hx = Math.Abs(px);
                float dx = hx - .40f, dy = py - .34f;
                if (dx * dx + dy * dy <= .44f * .44f) return true;
                return py <= .46f && py >= -.86f && hx <= .80f * (py + .86f) / 1.02f && hx <= .84f;
            }
            bool Stem() => y <= -.20f && y >= -.90f && ax <= .07f + .26f * Math.Max(0f, (-y - .45f) / .45f);
            switch (shape)
            {
                case 0: return Heart(x, -(y - .06f)) || Stem();
                case 1: return Heart(x, y);
                case 2: return ax / .66f + Math.Abs(y) / .90f <= 1f;
                case 3: return Disc(0, .42f, .40f) || Disc(-.43f, -.16f, .40f) || Disc(.43f, -.16f, .40f) || Disc(0, 0, .20f) || Stem();
                default:
                    if ((ax - .25f) * (ax - .25f) + (y - .20f) * (y - .20f) <= .17f * .17f) return false;
                    if (ax <= .09f && y <= .02f && y >= -.14f && ax <= .09f * (.02f - y) / .16f + .02f) return false;
                    if (Disc(0, .22f, .62f) && y > -.30f) return true;
                    return ax <= .34f && y <= -.25f && y >= -.72f && !(y < -.42f && (ax <= .035f || Math.Abs(ax - .17f) <= .03f));
            }
        }
    }
}
