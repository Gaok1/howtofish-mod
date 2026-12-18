using System;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Relevo novo das ilhas na carta do Radar Nautico, sem recompilar o radar: as texturas dele vem embutidas na DLL
    /// (Atlas.Sites, uma por ilha, "land&lt;id&gt;" na carta e "blip&lt;id&gt;" no radar pequeno). Onde existir
    /// art/radar/land&lt;id&gt;.png (e blip&lt;id&gt;.png) no mod, a do mod entra no lugar; art/radar/relevo.json traz
    /// a largura em metros que a textura cobre e as cotas ("2 m"...) de cada uma.
    /// As do mod saem de tools/radar_relevo.py, a partir da medicao em jogo pelos colisores (radar_medir, DevBridge).
    /// Roda no Start do plugin (o radar ja carregou as dele no Awake).
    /// </summary>
    internal static class RadarRelevo
    {
        internal static int Trocadas;

        internal static void Apply()
        {
            try
            {
                var atlas = AccessTools.TypeByName("RadarNautico.Atlas");
                var siteT = AccessTools.TypeByName("RadarNautico.Site");
                var levelT = AccessTools.TypeByName("RadarNautico.Level");
                if (atlas == null || siteT == null || levelT == null) return;
                var fSites = AccessTools.Field(atlas, "Sites");
                var fChart = AccessTools.Field(siteT, "Chart");
                var fRadar = AccessTools.Field(siteT, "Radar");
                var fWidth = AccessTools.Field(siteT, "Width");
                var fLevels = AccessTools.Field(siteT, "Levels");
                if (fSites == null || fChart == null || fRadar == null || fWidth == null || fLevels == null)
                {
                    Plugin.L.LogWarning("[radar] Atlas do Radar Nautico de outra versao: relevo antigo na carta");
                    return;
                }
                var dir = Path.Combine(Plugin.Dir, "art", "radar");
                var jsonPath = Path.Combine(dir, "relevo.json");
                var json = File.Exists(jsonPath) ? JObject.Parse(File.ReadAllText(jsonPath)) : new JObject();
                if (!(fSites.GetValue(null) is Array sites)) return;

                foreach (var site in sites)
                {
                    if (site == null || !(fChart.GetValue(site) is Texture2D old) || !old.name.StartsWith("land")) continue;
                    string id = old.name.Substring(4);
                    var land = Path.Combine(dir, "land" + id + ".png");
                    if (!File.Exists(land) || !(json[id] is JObject info)) continue;
                    var chart = Load(land, "land" + id);
                    if (!chart) continue;
                    fChart.SetValue(site, chart);
                    var blip = Path.Combine(dir, "blip" + id + ".png");
                    var radar = File.Exists(blip) ? Load(blip, "blip" + id) : null;
                    if (radar)
                    {
                        var s = Sprite.Create(radar, new Rect(0, 0, radar.width, radar.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
                        s.hideFlags = HideFlags.HideAndDontSave;
                        fRadar.SetValue(site, s);
                    }
                    float width = (float?)info["largura"] ?? (float)fWidth.GetValue(site);
                    fWidth.SetValue(site, width);
                    if (info["cotas"] is JArray cotas)
                    {
                        var levels = Array.CreateInstance(levelT, cotas.Count);
                        for (int i = 0; i < cotas.Count; i++)
                        {
                            var c = (JArray)cotas[i];
                            levels.SetValue(Activator.CreateInstance(levelT, (float)c[0], (float)c[1], (string)c[2]), i);
                        }
                        fLevels.SetValue(site, levels);
                    }
                    Trocadas++;
                    Plugin.L.LogInfo($"[radar] relevo novo na carta: ilha {id} ({width:0} m, {(radar ? "com" : "sem")} radar pequeno)");
                }
            }
            catch (Exception e) { Plugin.L.LogError("[radar] relevo: " + e); }
        }

        /// <summary>Como o Atlas.Load do radar: mipmaps, borda presa, filtro trilinear.</summary>
        private static Texture2D Load(string path, string name)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!RadarCarta.Png(tex, File.ReadAllBytes(path)))
            {
                UnityEngine.Object.Destroy(tex);
                Plugin.L.LogWarning("[radar] textura com defeito: " + path);
                return null;
            }
            tex.name = name;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            return tex;
        }
    }
}
