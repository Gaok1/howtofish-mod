using System;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Missoes de entrega do mod (NPCs 200 a 205): a cada peixe recebido o NPC diz quantos ja foram e quantos faltam
    /// ("1 de 3! Faltam 2."), em vez de so "1/3" debaixo da fala.
    /// </summary>
    internal static class ArqQuestCount
    {
        private static NPC Find(byte npcId) =>
            UnityEngine.Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(n => R.Get<byte>(typeof(NPC), n, "_id") == npcId);

        public static string Text(byte npcId, byte progression)
        {
            var npc = Find(npcId);
            if (!npc || npc.Quests.Count == 0 || !npc.Quests[0]) return "";
            return Text(npc.Quests[0].TotalItems, progression);
        }

        private static string Text(int total, int progression)
        {
            int left = Mathf.Max(0, total - progression);
            return ModText.Pick(
                $"{progression} de {total}! Falta{(left == 1 ? "" : "m")} {left}.",
                $"{progression} of {total}! {left} to go.");
        }

        [HarmonyPatch(typeof(NPC), nameof(NPC.SetNpcText))]
        private static class Say
        {
            private static void Postfix(NPC __instance, byte questIndex, byte lineIndex, byte progression, QuestLineType lineType)
            {
                try
                {
                    if (lineType != QuestLineType.ItemReceived) return;
                    byte id = R.Get<byte>(typeof(NPC), __instance, "_id");
                    // 200-205: NPC principal e comprador de cada ilha; 206-211: croupier e cozinheiro (este tem pedido
                    // de 2 peixes, e tambem merece a contagem)
                    if ((id < 200 || id > 211) && id != AviaoMissao.NpcId || questIndex >= __instance.Quests.Count) return;
                    var q = __instance.Quests[questIndex];
                    if (!q || q.Type == QuestType.Money || q.TotalItems <= 1 || progression == 0 || progression >= q.TotalItems) return;
                    var lp = Player.LocalPlayer;
                    float far = R.Get<float>(typeof(NPC), __instance, "_speakingDistance");
                    if (!lp || Vector3.Distance(__instance.transform.position, lp.Transform.position) >= far) return;
                    var lines = q.OnItemReceivedLines;
                    string line = lines != null && lineIndex < lines.Length ? lines[lineIndex].GetLocalizedString() : "";
                    var target = R.Get<Interactable>(typeof(NPC), __instance, "_characterInteractable");
                    if (!target) return;
                    PlayerUI.SetNpcText((line.Length > 0 ? line + "\n" : "") + Text(q.TotalItems, progression), target.TextTarget);
                }
                catch (Exception e) { Plugin.L.LogWarning("[missao] contagem: " + e.Message); }
            }
        }
    }
}
