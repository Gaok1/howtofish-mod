using System;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// /explode &lt;nome&gt; — brincadeira do anfitriao: explode um jogador como uma dinamite do jogo, com o dobro do
    /// raio, da forca e do dano. O nome nao precisa ser exato: pega o jogador mais parecido (igual, depois comeca com,
    /// depois contem, depois a menor distancia de edicao).
    ///
    /// So o anfitriao, porque a explosao e criada no servidor (ExplosionManager), que e quem fere os jogadores.
    /// </summary>
    internal static class ExplodeCommand
    {
        public const float Scale = 2f;

        /// <summary>Distancia maxima aceita quando o nome nao bate por igualdade/trecho (evita explodir o inocente).</summary>
        private const int MaxDistance = 6;

        private static string NameOf(Player p) =>
            p && !string.IsNullOrWhiteSpace(p.SteamName) ? p.SteamName : "#" + (p && p.Owner != null ? p.Owner.ClientId : -1);

        private static Player Match(string query, out string why)
        {
            why = "";
            var players = PlayerManager.Players.Where(p => p && p.Owner != null && p.Owner.IsActive).ToList();
            if (players.Count == 0) return null;
            var q = query.Trim().ToLowerInvariant();

            var exact = players.FirstOrDefault(p => NameOf(p).ToLowerInvariant() == q);
            if (exact) { why = "nome igual"; return exact; }
            var starts = players.FirstOrDefault(p => NameOf(p).ToLowerInvariant().StartsWith(q, StringComparison.Ordinal));
            if (starts) { why = "comeca com"; return starts; }
            var has = players.FirstOrDefault(p => NameOf(p).ToLowerInvariant().Contains(q));
            if (has) { why = "contem"; return has; }

            var best = players.OrderBy(p => Distance(NameOf(p).ToLowerInvariant(), q)).First();
            int d = Distance(NameOf(best).ToLowerInvariant(), q);
            if (d > MaxDistance) return null;
            why = $"mais parecido (distancia {d})";
            return best;
        }

        /// <summary>Distancia de edicao (Levenshtein), para "flow" achar "FLOW " ou "Flowzin".</summary>
        private static int Distance(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Mathf.Min(Mathf.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                Array.Copy(cur, prev, cur.Length);
            }
            return prev[b.Length];
        }

        private static void Say(string pt, string en) => ChatManager.ChatMessage(ModText.Pick(pt, en));

        [HarmonyPatch(typeof(DazedCommands), nameof(DazedCommands.IsServerCommand))]
        private static class Command
        {
            private static bool Prefix(string fullCommand, ref bool __result)
            {
                if (string.IsNullOrEmpty(fullCommand) || fullCommand[0] != '/') return true;
                var args = fullCommand.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var cmd = args[0].ToLowerInvariant();
                if (cmd != "/explode" && cmd != "/explodir") return true;

                __result = true;
                try { Run(args); }
                catch (Exception e) { Plugin.L.LogWarning("[explode] " + e); }
                return false;
            }
        }

        private static void Run(string[] args)
        {
            if (!Player.LocalPlayer || !Player.LocalPlayerEnabled)
            {
                Say("Entre na partida primeiro.", "Join a game first.");
                return;
            }
            if (!Server.Instance || !Server.Instance.IsServerInitialized)
            {
                Say("Só o anfitrião pode usar /explode.", "Only the host can use /explode.");
                return;
            }
            if (args.Length < 2)
            {
                var nomes = PlayerManager.Players.Where(p => p && p.Owner != null && p.Owner.IsActive).Select(NameOf);
                Say("Use /explode nome. Na partida: " + string.Join(", ", nomes),
                    "Use /explode name. In this game: " + string.Join(", ", nomes));
                return;
            }

            var query = string.Join(" ", args.Skip(1));
            var alvo = Match(query, out var why);
            if (!alvo)
            {
                Say($"Não achei ninguém parecido com \"{query}\".", $"Nobody here looks like \"{query}\".");
                return;
            }

            var pos = alvo.Transform ? alvo.Transform.position + Vector3.up * 0.5f : alvo.transform.position;
            Plugin.L.LogInfo($"[explode] {NameOf(alvo)} em {pos} ({why}), escala {Scale}x");
            WeaponPowers.Blast(pos, Player.LocalPlayer, Scale);
            try { Server.Instance.SendChatMessage($"💥 {NameOf(alvo)} explodiu!"); }
            catch (Exception e) { Plugin.L.LogWarning("[explode] aviso no chat: " + e.Message); }
        }
    }
}
