using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_mundo: o mundo aberto (1.3.0). Todas as ilhas liberadas carregadas juntas; chegar numa ilha nao descarrega as
    /// outras nem passa por "carregando"; respawn e itens do save na ilha certa; roleta, caca-niquel, mercado, Jackpot e
    /// 21 um por ilha; o NPC de ID repetido; a mini ilha entra e sai sem levar as principais; teleporte para a propria ilha.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator QaMundo()
        {
            var p = Player.LocalPlayer;
            if (!p) { Ok(false, "jogador local"); yield break; }
            Log("[qa] mundo aberto");

            // 1) todas as ilhas liberadas no mundo
            int expected = 0;
            for (int i = 0; i < IslandManager.TotalIslands; i++)
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(i + 1));
                if (System.Text.RegularExpressions.Regex.IsMatch(name ?? "", @"^Island\d+$") && OnlineIslandManager.MaxIslandUnlocked - 1 >= i) expected++;
            }
            expected += ModIslands.All.Count(ModIslands.IsUnlocked);
            int loaded = OpenWorld.Loaded.Count;
            Ok(loaded == expected, $"ilhas liberadas carregadas juntas ({loaded} de {expected})");
            Ok(OpenWorld.Loaded.Values.All(s => s.Island && s.PlayerPoint), "toda ilha tem Island e ponto de spawn");
            Ok(ModIslands.Built.Count == ModIslands.All.Count(ModIslands.IsUnlocked), $"ilhas do mod montadas ({ModIslands.Built.Count})");

            // 2) pecas por ilha
            int baseCasinos = OpenWorld.Loaded.Values.Count(s => s.Build == null && s.Scene.IsValid() && s.Scene.GetRootGameObjects().Any(g => g.GetComponentInChildren<LocalCasino>(true)));
            Ok(OpenWorld.CasinoCount >= baseCasinos + ModIslands.Built.Count, $"uma roleta viva por ilha com cassino ({OpenWorld.CasinoCount})");
            Ok(OpenWorld.SlotCount >= OpenWorld.Loaded.Count, $"um caca-niquel por ilha ({OpenWorld.SlotCount})");
            Ok(OpenWorld.DecorCount == Object.FindObjectsByType<DecorationManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(d => d.isActiveAndEnabled),
                $"grama de todas as ilhas junta ({OpenWorld.DecorCount})");
            Ok(VillageMarket.MarketCount == ModIslands.Built.Count, $"um mercado por ilha do mod ({VillageMarket.MarketCount})");
            Ok(Jackpot.MachineCount == ModIslands.Built.Count, $"um Jackpot por ilha do mod ({Jackpot.MachineCount})");
            Ok(Blackjack.TableCount == ModIslands.Built.Count, $"uma mesa de 21 por ilha do mod ({Blackjack.TableCount})");
            var npcs = R.GetStatic<System.Collections.Generic.Dictionary<byte, NPC>>(typeof(NPCManager), "_idToNpc");
            if (OpenWorld.Loaded.ContainsKey(2) && OpenWorld.Loaded.ContainsKey(3))
                Ok(npcs.ContainsKey(4) && npcs.ContainsKey(250) && npcs[4] != npcs[250], "os dois Grillmaster (ilha 3 e 4) registrados");

            // 3) respawn e ilha mais perto
            foreach (var s in OpenWorld.Loaded.Values)
            {
                var near = s.Pos + new Vector3(12f, 0f, -9f);
                Ok((SpawnManager.GetPlayerSpawnPos(near) - s.PlayerPoint.position).sqrMagnitude < .01f, $"respawn perto da ilha {s.Id} cai nela");
                Ok((Island.GetClosestIslandPos(near) - s.Pos).sqrMagnitude < .01f, $"ilha mais perto de um ponto da ilha {s.Id} e ela");
            }
            Ok(SpawnManager.GetPlayerSpawnPos(Vector3.zero) == SpawnManager.MainSpawnPos, "posicao (0,0,0) usa o spawn da ilha ativa");

            // 4) chegar em outra ilha sem o grupo: nada descarrega, nada de "carregando"
            byte from = OnlineIslandManager.ActiveIsland;
            var target = OpenWorld.Loaded.Values.Where(s => s.Id != from).OrderBy(s => s.Id).FirstOrDefault();
            if (target != null)
            {
                var info = IslandManager.GetIslandInfo(target.Id);
                var trigger = info.IslandPosition;
                Log($"  indo de barco (teleporte) da ilha {from} ao gatilho da ilha {target.Id} em {trigger}");
                bool sawLoading = false;
                p.LocalTeleport(new Vector3(trigger.x, 1f, trigger.z), 0f, true);
                for (float t = 0f; t < 6f && OnlineIslandManager.ActiveIsland != target.Id; t += Time.unscaledDeltaTime)
                {
                    sawLoading |= IslandManager.IsLoading;
                    yield return null;
                }
                Ok(OnlineIslandManager.ActiveIsland == target.Id, $"chegada na ilha {target.Id} (ativa = {OnlineIslandManager.ActiveIsland})");
                // o cliente do anfitriao recebe a troca da SyncVar no tick seguinte
                for (float t = 0f; t < 2f; t += Time.unscaledDeltaTime) { sawLoading |= IslandManager.IsLoading; yield return null; }
                Ok(!sawLoading, "chegada sem tela de carregamento");
                Ok(OpenWorld.Loaded.Count == loaded && OpenWorld.Loaded.Values.All(s => s.Island), "as outras ilhas continuam no mundo");
                Ok(SpawnManager.MainSpawnPos == target.PlayerPoint.position, "spawn do jogo (save/teleporte) foca a ilha nova");
            }

            // 5) teleporte para a propria ilha (cheat/fim de jogo) nao trava as chegadas
            OnlineIslandManager.TpToSpecificIsland(OnlineIslandManager.ActiveIsland);
            yield return new WaitForSecondsRealtime(.5f);
            Ok(!OnlineIslandManager.TeleportPlayers, "teleporte para a ilha ativa termina (TeleportPlayers desliga)");

            // 6) mini ilha entra e sai sem levar as principais
            AccessTools.Method(typeof(OnlineIslandManager), "TpToRandomMiniIsland").Invoke(OnlineIslandManager.Instance, null);
            for (float t = 0f; t < 20f && (OnlineIslandManager.CurMini == byte.MaxValue || IslandManager.IsLoading); t += .25f)
                yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSecondsRealtime(1f);
            Ok(OnlineIslandManager.CurMini != byte.MaxValue && Island.MiniIsland, $"mini ilha {OnlineIslandManager.CurMini} carregada");
            Ok(OpenWorld.Loaded.Count == loaded && OpenWorld.Loaded.Values.All(s => s.Island), "com a mini, as principais continuam");
            OnlineIslandManager.TpToSpecificIsland(from);
            for (float t = 0f; t < 20f && (OnlineIslandManager.CurMini != byte.MaxValue || IslandManager.IsLoading); t += .25f)
                yield return new WaitForSecondsRealtime(.25f);
            yield return new WaitForSecondsRealtime(1f);
            Ok(OnlineIslandManager.CurMini == byte.MaxValue && !Island.MiniIsland, "mini ilha descarregada na volta");
            Ok(OpenWorld.Loaded.Count == loaded && OpenWorld.Loaded.Values.All(s => s.Island), "as principais continuam depois da mini");
            Ok(OnlineIslandManager.ActiveIsland == from && (p.Transform.position - OpenWorld.Loaded[from].PlayerPoint.position).magnitude < 6f,
                $"de volta na ilha {from}");
        }
    }
}
