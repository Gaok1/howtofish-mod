using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Regras puras da gatling (sem estado do jogo nem reflexao), testaveis fora dele: a tecla da config e o limite dos
    /// pedidos de lista de quem entra na partida.
    /// </summary>
    internal static class GatlingRules
    {
        internal const Key DefaultKey = Key.Y;

        /// <summary>
        /// Teclas que a gatling nao pode usar: as do jogo (movimento e setas, E, Q, R, F, Z, X, C, V, B, Tab, Ctrl, Shift,
        /// Espaco, Esc, 1-9, Enter do chat, Ponto e Virgula), as de cheat do jogo (G tira vida, H cura, M/N dinheiro, O ilha,
        /// U dev, T desacelera o tempo; o DevMode do mod liga os cheats) e as do mod (M radar, F7 pinguim, F8 habilidades,
        /// F9 mochila).
        /// </summary>
        private static readonly HashSet<Key> Reserved = new HashSet<Key>
        {
            Key.W, Key.A, Key.S, Key.D, Key.Space, Key.LeftShift, Key.RightShift, Key.LeftCtrl, Key.RightCtrl, Key.Tab, Key.Escape,
            Key.E, Key.Q, Key.R, Key.F, Key.Z, Key.X, Key.C, Key.V, Key.B,
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
            Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.Enter, Key.NumpadEnter, Key.Period, Key.Comma,
            Key.G, Key.H, Key.M, Key.N, Key.O, Key.U, Key.T, Key.F7, Key.F8, Key.F9,
        };

        /// <summary>Tecla da config: so nome de tecla (nada de numero cru) e fora das reservadas; senao, a padrao.</summary>
        internal static Key ParseKey(string name, out string why)
        {
            why = null;
            var n = name?.Trim();
            if (string.IsNullOrEmpty(n)) { why = "vazia"; return DefaultKey; }
            if (n.All(char.IsDigit) || !Enum.TryParse(n, true, out Key k) || k == Key.None || !Enum.IsDefined(typeof(Key), k))
            { why = "nao e nome de tecla"; return DefaultKey; }
            if (Reserved.Contains(k)) { why = "ja usada pelo jogo ou pelo mod"; return DefaultKey; }
            return k;
        }

        /// <summary>Intervalo minimo entre pedidos de lista da mesma conexao (s).</summary>
        internal const float SnapshotEvery = 3f;

        private static readonly Dictionary<int, float> SnapshotAt = new Dictionary<int, float>();

        /// <summary>Anfitriao: a conexao pode pedir a lista agora? (um pedido a cada SnapshotEvery s)</summary>
        internal static bool AllowSnapshot(int clientId, float now)
        {
            if (SnapshotAt.TryGetValue(clientId, out float last) && now - last < SnapshotEvery) return false;
            SnapshotAt[clientId] = now;
            return true;
        }

        internal static void ClearSnapshots() => SnapshotAt.Clear();
    }
}
