using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using UnityEngine;
using Stall = ArquipelagoPerdido.Content.VillageMarket.Stall;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_museu [ilha]: o Museu de troféus como coleção (1.2.4). Uma peça por espécie da ilha (peixes da 1.2.0 e 1.2.3
    /// inclusos), acesa só se a espécie foi vendida neste mundo (o chefe, se foi derrotado); tirar e pôr a venda de uma
    /// espécie apaga e acende a peça na hora e muda a lista que vai para os clientes e o "Coleção: N de M" do menu.
    /// O registro volta como estava. Prints: museu_frente.png, museu_lado.png (todas as peças acesas, para ver as vagas).
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator QaMuseu(string key)
        {
            Log($"[qa] museu: coleção em {key}");
            yield return GoIsland(key);
            var market = VillageMarket.Current;
            Ok(market, "mercado da vila nesta ilha");
            if (!market || ModIslands.CurDef == null) yield break;
            int island = ModIslands.CurDef.Id - 40;
            var species = ModContent.Creatures.Where(c => c.IslandIndex == island).ToList();
            var pieces = market.MuseumPieces;
            var missing = species.Where(c => pieces.All(x => x.fish != c)).Select(c => c.Key).ToArray();
            Ok(pieces.Count == species.Count && missing.Length == 0,
                $"uma peça por espécie da ilha ({pieces.Count} de {species.Count}{(missing.Length > 0 ? "; faltam " + string.Join(", ", missing) : "")})");
            if (island == 0)
                Ok(new byte[] { 205, 206, 207, 208, 209, 237, 238 }.All(id => pieces.Any(x => x.fish.Id == id)), "Recife: peixes da 1.2.0 e da 1.2.3 expostos");

            yield return null;
            var wrong = pieces.Where(x => x.piece.activeSelf != VillageMarket.Collected(x.fish)).Select(x => x.fish.Key).ToArray();
            Ok(wrong.Length == 0, "peça acesa só com a espécie coletada" + (wrong.Length > 0 ? ": erradas " + string.Join(", ", wrong) : ""));
            Log("  acesas: " + string.Join(", ", pieces.Where(x => x.piece.activeSelf).Select(x => x.fish.Key)));
            var boss = pieces.FirstOrDefault(x => x.fish.Boss == BossType.Boss);
            Ok(boss.piece && boss.piece.activeSelf == Progress.Killed(boss.fish.Id),
                $"chefe {boss.fish?.Key} aceso só se derrotado (derrotado: {boss.fish != null && Progress.Killed(boss.fish.Id)})");

            var probe = pieces.First(x => x.fish.Boss == BossType.None);
            long bit = 1L << (probe.fish.Id - 200);
            bool had = VillageMarket.DevHas(probe.fish.Id, out float kg);
            string Count() => $"Coleção: {species.Count(VillageMarket.Collected)} de {species.Count}";
            try
            {
                VillageMarket.DevForget(probe.fish.Id);
                yield return null;
                yield return null;
                Ok(!probe.piece.activeSelf && (VillageMarket.MuseumMask() & bit) == 0, $"sem venda de {probe.fish.Key}: vaga vazia e fora da lista");
                string before = market.Exhibit();
                Ok(before.StartsWith(Count()), $"menu abre com a contagem ({before.Split('\n')[0]})");
                VillageMarket.DevRecord(probe.fish.Id, 5f);
                yield return null;
                yield return null;
                Ok(probe.piece.activeSelf && (VillageMarket.MuseumMask() & bit) != 0, $"vendeu {probe.fish.Key}: peça acende na hora e entra na lista");
                string after = market.Exhibit();
                Ok(after.StartsWith(Count()) && after != before, $"contagem sobe ({after.Split('\n')[0]})");
            }
            finally
            {
                if (had) VillageMarket.DevRecord(probe.fish.Id, kg);
                else VillageMarket.DevForget(probe.fish.Id);
            }

            if (!market.Counters.TryGetValue(Stall.Museum, out var counter)) yield break;
            foreach (var (_, piece) in pieces) piece.SetActive(true);
            var look = counter.position + Vector3.up * .8f;
            var eye = counter.position + counter.forward * 3.2f + Vector3.up * 1.6f;
            yield return FreeCam(eye, Quaternion.LookRotation(look - eye), "museu_frente", 60f);
            eye = counter.position + counter.forward * 2.4f + counter.right * 3.2f + Vector3.up * 1.4f;
            yield return FreeCam(eye, Quaternion.LookRotation(look - eye), "museu_lado", 70f);
            VillageMarket.MuseumChanged();
            yield return null;
            yield return null;
            wrong = pieces.Where(x => x.piece.activeSelf != VillageMarket.Collected(x.fish)).Select(x => x.fish.Key).ToArray();
            Ok(wrong.Length == 0, "depois das fotos a vitrine volta ao estado da coleção");
        }
    }
}
