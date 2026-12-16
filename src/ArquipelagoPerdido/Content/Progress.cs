using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Chefes do mod derrotados, por save (BepInEx/config/arquipelago_progresso.json, fora da pasta do plugin para
    /// sobreviver a atualizacoes). Decide a liberacao das ilhas seguintes. Quem decide e o host (o servidor).
    /// </summary>
    internal static partial class Progress
    {
        private static Dictionary<string, List<byte>> _data;
        private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, "arquipelago_progresso.json");

        private static Dictionary<string, List<byte>> Data
        {
            get
            {
                if (_data != null) return _data;
                try { _data = File.Exists(FilePath) ? JsonConvert.DeserializeObject<Dictionary<string, List<byte>>>(File.ReadAllText(FilePath)) : null; }
                catch (Exception e) { Plugin.L.LogWarning("[progresso] arquivo ilegivel: " + e.Message); }
                return _data ?? (_data = new Dictionary<string, List<byte>>());
            }
        }

        private static string SaveKey => SaveManager.CurServerSave != null ? SaveManager.CurServerSave.Name : "";

        /// <summary>O arquivo e do anfitriao; os outros jogadores usam a lista que ele manda (Progress.Network).</summary>
        internal static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        public static bool Killed(byte bossId) =>
            IsHost ? HostKilled(bossId) : ClientKilled(bossId);

        private static bool HostKilled(byte bossId) => Data.TryGetValue(SaveKey, out var l) && l.Contains(bossId);

        public static void MarkKilled(byte bossId)
        {
            var k = SaveKey;
            if (string.IsNullOrEmpty(k)) return;
            if (!Data.TryGetValue(k, out var l)) Data[k] = l = new List<byte>();
            if (l.Contains(bossId)) return;
            l.Add(bossId);
            try { File.WriteAllText(FilePath, JsonConvert.SerializeObject(Data, Formatting.Indented)); }
            catch (Exception e) { Plugin.L.LogWarning("[progresso] nao gravei: " + e.Message); }
            Plugin.L.LogInfo($"[progresso] save '{k}': chefe {bossId} derrotado");
            VillageMarket.MuseumChanged();
            SendToEveryone();
        }

        /// <summary>
        /// Save novo com um nome ja usado antes: esquece os chefes do antigo. Sem isto, apagar o save e criar outro
        /// com o mesmo nome ja nascia com a Geleira e o Cemiterio abertos.
        /// </summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CreateServer))]
        private static class NewSaveResetsProgress
        {
            private static void Postfix(string serverName)
            {
                try
                {
                    if (string.IsNullOrEmpty(serverName) || !Data.ContainsKey(serverName)) return;
                    Data.Remove(serverName);
                    File.WriteAllText(FilePath, JsonConvert.SerializeObject(Data, Formatting.Indented));
                    Plugin.L.LogInfo($"[progresso] save '{serverName}' recriado: progresso dos chefes zerado");
                }
                catch (Exception e) { Plugin.L.LogWarning("[progresso] nao zerei: " + e.Message); }
            }
        }

        /// <summary>Morte de chefe (o jogo chama em todos os clientes; quem grava e o host).</summary>
        [HarmonyPatch(typeof(BossManager), "OnBossDeath")]
        private static class BossDeath
        {
            private static void Prefix()
            {
                try
                {
                    var b = BossManager.Boss;
                    if (!b || !Server.Instance || !Server.Instance.IsServerInitialized) return;
                    if (b.ID == 204 || b.ID == 214 || b.ID == 225) MarkKilled(b.ID);
                    if (b.ID == 225)
                        ChatManager.ChatMessage(Util.ModText.IsPortuguese
                            ? "<b>O espectro descansou. Os dentes se apagaram!</b> Você venceu o Arquipélago Perdido."
                            : "<b>The wraith is at rest. The teeth have gone dark!</b> You conquered the Lost Archipelago.");
                }
                catch (Exception e) { Plugin.L.LogWarning("[progresso] " + e.Message); }
            }
        }
    }
}
