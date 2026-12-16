using System;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Regras da árvore de habilidades: só contas, sem nada do jogo (dá para testar fora dele).
    /// Todos os números de balanceamento ficam aqui.
    /// </summary>
    internal static class SkillRules
    {
        internal enum Skill { Labia = 0, Freguesia = 1, GrandeNegocio = 2 }

        internal const int Count = 3;
        internal const int MaxLevel = 15;

        /// <summary>Níveis de cada habilidade.</summary>
        internal static readonly int[] Max = { 5, 3, 1 };

        /// <summary>Pontos já gastos no ramo para liberar a habilidade.</summary>
        internal static readonly int[] Needs = { 0, 3, 8 };

        internal const float LabiaPerLevel = .04f;      // +4% do valor natural em toda venda
        internal const float FreguesiaPerLevel = .05f;  // +5% do valor natural em encomenda ou peixe em destaque
        internal const float LuckyChance = .10f;        // chance de ganhar mais uma vez o valor natural

        /// <summary>1 euro conta como 10 dólares na XP.</summary>
        internal const int EuroInDollars = 10;

        /// <summary>XP para ir do nível (n - 1) ao n: 75, 100, 125...</summary>
        internal static int XpOfLevel(int n) => 50 + 25 * n;

        /// <summary>XP somada desde o zero para chegar ao nível n.</summary>
        internal static int XpTo(int n) => 50 * n + 25 * n * (n + 1) / 2;

        internal static readonly int MaxXp = XpTo(MaxLevel);

        internal static int LevelOf(int xp)
        {
            int level = 0;
            while (level < MaxLevel && xp >= XpTo(level + 1)) level++;
            return level;
        }

        /// <summary>XP de uma venda: raiz de (valor natural / 10), no mínimo 1.</summary>
        internal static int XpGain(int dollars) => dollars <= 0 ? 0 : Math.Max(1, (int)Math.Round(Math.Sqrt(dollars / 10.0)));

        // ---- níveis guardados num int, 3 bits por habilidade

        internal static int Get(int packed, int skill) => (packed >> (3 * skill)) & 7;

        internal static int Add(int packed, int skill) => packed + (1 << (3 * skill));

        internal static int Spent(int packed)
        {
            int sum = 0;
            for (int i = 0; i < Count; i++) sum += Get(packed, i);
            return sum;
        }

        internal static int Free(int xp, int packed) => Math.Max(0, LevelOf(xp) - Spent(packed));

        internal static bool Unlocked(int packed, int skill) => Spent(packed) >= Needs[skill];

        internal static bool CanBuy(int xp, int packed, int skill) =>
            skill >= 0 && skill < Count && Get(packed, skill) < Max[skill] && Unlocked(packed, skill) && Free(xp, packed) > 0;

        /// <summary>Dados do save que não batem com a XP (editado, ou regra que mudou): os pontos voltam para gastar.</summary>
        internal static int Sanitize(int xp, int packed)
        {
            if (packed < 0 || packed >> (3 * Count) != 0 || Spent(packed) > LevelOf(xp)) return 0;
            for (int i = 0; i < Count; i++) if (Get(packed, i) > Max[i]) return 0;
            return packed;
        }

        /// <summary>Dinheiro a mais de uma venda, sempre sobre o valor natural (sem cozimento, tempero nem aposta).</summary>
        internal static int SaleBonus(int natural, int packed, bool special, bool lucky)
        {
            if (natural <= 0) return 0;
            double share = LabiaPerLevel * Get(packed, (int)Skill.Labia);
            if (special) share += FreguesiaPerLevel * Get(packed, (int)Skill.Freguesia);
            if (lucky && Get(packed, (int)Skill.GrandeNegocio) > 0) share += 1;
            return (int)Math.Min(int.MaxValue, Math.Round(natural * share));
        }
    }
}
