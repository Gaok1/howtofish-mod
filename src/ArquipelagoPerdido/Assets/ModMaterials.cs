using System.Collections.Generic;
using UnityEngine;

namespace ArquipelagoPerdido.Assets
{
    /// <summary>Materiais do proprio jogo (mesma paleta 32x32), achados pelo nome.</summary>
    internal static class ModMaterials
    {
        private static readonly Dictionary<string, Material> Found = new Dictionary<string, Material>();
        private static Material _glow, _glass;

        /// <summary>Vidro do proprio jogo: o material das vitrines (GunShopGlass/ShopGlass) da ilha 4 de molde.</summary>
        public static Material Glass
        {
            get
            {
                if (_glass) return _glass;
                foreach (var n in new[] { "GunShopGlass", "ShopGlass", "CasinoGlass" })
                {
                    var t = Content.Templates.Find(n);
                    var r = t ? t.GetComponent<Renderer>() : null;
                    if (r && r.sharedMaterial) { _glass = r.sharedMaterial; break; }
                }
                if (!_glass) _glass = Find("Glass");
                if (_glass) Plugin.L.LogInfo("[materiais] vidro do jogo: " + _glass.name + " / " + _glass.shader.name);
                return _glass;
            }
        }

        private static Material Find(string name)
        {
            if (Found.TryGetValue(name, out var m) && m) return m;
            foreach (var mat in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (mat && mat.name == name) { Found[name] = mat; return mat; }
            }
            return null;
        }

        public static Material Default => Find("Default");

        public static Material For(string kind)
        {
            switch (kind)
            {
                case "level": return Find("Level") ?? Default;
                case "windy": return Find("WindyDefault") ?? Default;
                case "glow": return Default; // brilho vem do UV2 (emissao da paleta), como o farol do jogo
                case "glass":
                case "ice": return Glass ?? Default;
                default: return Default;
            }
        }

        public static Texture Palette
        {
            get
            {
                var d = Default;
                return d && d.HasProperty("_Colors") ? d.GetTexture("_Colors") : null;
            }
        }

        /// <summary>Material sem iluminacao com a paleta: cristais, lanternas e fogo-fatuo "acesos" a noite.</summary>
        public static Material Glow
        {
            get
            {
                if (_glow) return _glow;
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                var pal = Palette;
                if (!sh || !pal) return null;
                _glow = new Material(sh) { name = "ArqGlow" };
                _glow.SetTexture("_BaseMap", pal);
                _glow.mainTexture = pal;
                return _glow;
            }
        }
    }
}
