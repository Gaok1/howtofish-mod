using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Radar Nautico (complemento que vai no mesmo zip, RadarNautico.dll sem o codigo aqui): a carta cria a fonte no Awake
    /// com Font.CreateDynamicFontFromOSFont({"Consolas", "Courier New", "Arial"}). No Linux (Proton) nao existe Consolas e o
    /// Unity nao cai para as outras: todo texto da carta sai vazio e o Player.log ganha um erro por quadro
    /// ("Unable to find a font file with the specified Family Name [Consolas]"). Sem Consolas instalada, troca pela
    /// primeira da lista que existir, ou pela fonte embutida do Unity. Com Consolas (Windows), nao mexe em nada.
    /// O radar carrega depois deste plugin, entao roda no Start (todos os Awake dos plugins ja passaram), nao por patch.
    /// </summary>
    internal static class RadarNauticoFont
    {
        private const string RadarGuid = "local.howtofish.radarnautico";
        private static readonly string[] Wanted = { "Consolas", "Courier New", "Arial" };

        /// <summary>A fonte da carta foi trocada (mais larga que a Consolas: RadarCarta alarga as etiquetas).</summary>
        internal static bool Trocada;

        internal static void Fix()
        {
            if (!Chainloader.PluginInfos.TryGetValue(RadarGuid, out var info) || !info.Instance) return;
            var installed = Font.GetOSInstalledFontNames();
            if (installed.Contains(Wanted[0])) return;
            var name = Wanted.FirstOrDefault(installed.Contains);
            var font = name != null ? Font.CreateDynamicFontFromOSFont(name, 18) : null;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!font) { Plugin.L.LogWarning("[radar] sem Consolas e sem fonte substituta: a carta fica sem texto"); return; }
            font.hideFlags = HideFlags.HideAndDontSave;
            var chart = Traverse.Create(info.Instance);
            var mono = chart.Field("mono");
            var type = chart.Field("type");
            mono.SetValue(font);
            type.SetValue(null); // o OnGUI remonta o estilo com a fonte nova
            Trocada = true;
            if (mono.FieldExists() && type.FieldExists())
                Plugin.L.LogInfo($"[radar] sem Consolas: carta nautica usando {name ?? "LegacyRuntime (embutida)"}");
            else
                Plugin.L.LogWarning("[radar] sem Consolas, mas o Radar Nautico nao tem os campos 'mono'/'type' (outra versao?): a carta pode ficar sem texto");
        }
    }
}
