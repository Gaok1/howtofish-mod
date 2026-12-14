using System;
using System.Collections;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Ferramentas de teste (so com DevMode=true na config):
    ///  - liga os comandos do jogo (/spawn arqleao, /addmoney 9999, /island recife ...);
    ///  - AutoStart=solo[:ilha] abre um save de teste offline sozinho e leva ate a ilha.
    /// </summary>
    internal static class AutoStart
    {
        public const string TestSave = "ArqTeste";

        public static void Begin()
        {
            if (!Plugin.DevMode.Value) return;
            ClientSettings.ToggleCheats(true);
            var a = (Plugin.AutoStart.Value ?? "").Trim().ToLowerInvariant();
            if (a == "pronto") { Runner.Instance.StartCoroutine(Run(null, SavePronto.SaveName)); return; }
            if (!a.StartsWith("solo")) return;
            var island = a.Contains(":") ? a.Substring(a.IndexOf(':') + 1) : null;
            Runner.Instance.StartCoroutine(Run(island));
        }

        private static IEnumerator Run(string island, string saveName = TestSave)
        {
            yield return new WaitForSeconds(1.5f);
            Plugin.L.LogInfo("[dev] AutoStart: abrindo partida solo de teste");
            try
            {
                // Cada porta de teste usa um mundo próprio, sem misturar os
                // troféus e a progressão de duas sessões simultâneas.
                bool isolated = ushort.TryParse(Environment.GetEnvironmentVariable("ARQ_QA_PORT"), out var port) && port > 0;
                if (isolated && saveName == TestSave) saveName += port;
                SaveManager.SelectServer(saveName);
                if (SaveManager.CurServerSave == null || SaveManager.CurServerSave.Name != saveName)
                    SaveManager.CreateServer(saveName, false, false, Difficulty.Default);
                SaveManager.OnServerLoaded();
                // Permite isolar dois testes solo executados no mesmo PC.
                if (isolated)
                {
                    foreach (var transport in UnityEngine.Object.FindObjectsByType<FishNet.Transporting.Transport>(FindObjectsSortMode.None))
                        if (transport.GetType().Name == "UnityTransport")
                        {
                            transport.SetPort(port);
                            Plugin.L.LogInfo($"[dev] porta da partida solo: {transport.GetPort()}");
                        }
                }
                ConnectionManager.Instance.CreateOfflineLobby();
            }
            catch (Exception e) { Plugin.L.LogError("[dev] AutoStart: " + e); yield break; }

            float t0 = Time.time;
            while (!(IslandManager.IsInitialized && !IslandManager.IsLoading && Player.LocalPlayer) && Time.time - t0 < 60f) yield return null;
            Plugin.L.LogInfo($"[dev] partida aberta (ilha {(OnlineIslandManager.Instance ? OnlineIslandManager.CurIsland : 255)})");
            if (string.IsNullOrEmpty(island)) yield break;
            var def = ModIslands.ByKey(island);
            if (def == null) { Plugin.L.LogWarning("[dev] ilha desconhecida: " + island); yield break; }
            yield return new WaitForSeconds(2f);
            OnlineIslandManager.TpToSpecificIsland(def.Id);
        }

        /// <summary>/island recife | geleira | cemiterio</summary>
        [HarmonyPatch(typeof(DazedCommands), "UseTpToIslandCommand")]
        private static class TpCommand
        {
            private static bool Prefix(string island)
            {
                var def = ModIslands.ByKey((island ?? "").Trim().ToLowerInvariant());
                if (def == null) return true;
                OnlineIslandManager.TpToSpecificIsland(def.Id);
                return false;
            }
        }
    }
}
