using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace ArquipelagoPerdido.Util
{
    /// <summary>Textos do mod (PT-BR + EN) entregues pelo sistema de localizacao do jogo.
    /// Cada texto vira um LocalizedString proprio; o patch em GetLocalizedString devolve o texto certo.</summary>
    internal static class ModText
    {
        private sealed class Entry { public string Pt, En; }

        private static readonly ConditionalWeakTable<LocalizedString, Entry> Map = new ConditionalWeakTable<LocalizedString, Entry>();

        public static bool IsPortuguese
        {
            get
            {
                try
                {
                    var loc = LocalizationSettings.SelectedLocale;
                    var code = loc != null ? loc.Identifier.Code : "en";
                    return code != null && code.StartsWith("pt");
                }
                catch { return false; }
            }
        }

        public static string Pick(string pt, string en) => IsPortuguese ? pt : (string.IsNullOrEmpty(en) ? pt : en);

        public static LocalizedString Make(string pt, string en)
        {
            var ls = new LocalizedString();
            Map.Add(ls, new Entry { Pt = pt, En = en });
            return ls;
        }

        public static LocalizedString[] Lines(params (string pt, string en)[] lines)
        {
            var arr = new LocalizedString[lines.Length];
            for (int i = 0; i < lines.Length; i++) arr[i] = Make(lines[i].pt, lines[i].en);
            return arr;
        }

        public static bool TryGet(LocalizedString ls, out string text)
        {
            if (ls != null && Map.TryGetValue(ls, out var e)) { text = Pick(e.Pt, e.En); return true; }
            text = null;
            return false;
        }

        [HarmonyPatch(typeof(LocalizedString), nameof(LocalizedString.GetLocalizedString), new System.Type[0])]
        private static class PatchGet
        {
            private static bool Prefix(LocalizedString __instance, ref string __result)
            {
                if (TryGet(__instance, out var t)) { __result = t; return false; }
                return true;
            }
        }

        [HarmonyPatch(typeof(LocalizedString), nameof(LocalizedString.GetLocalizedString), new[] { typeof(object[]) })]
        private static class PatchGetArgs
        {
            private static bool Prefix(LocalizedString __instance, ref string __result)
            {
                if (TryGet(__instance, out var t)) { __result = t; return false; }
                return true;
            }
        }

        /// <summary>Nomes dos itens do mod (Item.GetName e virtual).</summary>
        public static readonly Dictionary<byte, (string pt, string en)> ItemNames = new Dictionary<byte, (string, string)>();

        [HarmonyPatch(typeof(Item), nameof(Item.GetName))]
        private static class PatchItemName
        {
            private static bool Prefix(Item __instance, ref string __result)
            {
                if (__instance != null && ItemNames.TryGetValue(__instance.ID, out var n)) { __result = Pick(n.pt, n.en); return false; }
                return true;
            }
        }
    }
}
