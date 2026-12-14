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

        private static readonly Dictionary<int, Material> FishGlasses = new Dictionary<int, Material>();

        /// <summary>
        /// 1.2.3: vidro dos peixes. O jogo usa o CookableGlass nos vidros de item (aquario do Peixe no Aquario, Dinheiro na
        /// garrafa, drip da Polaca-do-alasca): CookableGlassShader, fila Transparent, cor pela UV na mesma paleta 32x32
        /// (_Colors = "Colors") e cozinha junto. A transparencia tem teto em _AlphaMax (0,9 no jogo, quase opaco); o shader
        /// tambem varia com a distancia (_Distance_Min_Max 3..15 m, _Smooth_Step 0..0,8). alphaMax > 0 cria uma copia com
        /// teto proprio (Peixe-Fantasma: o esqueleto aceso tem de aparecer pelo vidro).
        /// Fica carregado desde o menu (prefabs de Resources/Items), ao contrario do vidro das vitrines (molde da ilha 4).
        /// </summary>
        public static Material FishGlass(float alphaMax = 0f)
        {
            var src = Find("CookableGlass") ?? Glass;
            if (!src) return Default;
            if (alphaMax <= 0f) return src;
            int key = Mathf.RoundToInt(alphaMax * 1000f);
            if (FishGlasses.TryGetValue(key, out var m) && m) return m;
            m = new Material(src) { name = src.name + "_Arq" + key };
            if (m.HasProperty("_AlphaMax")) m.SetFloat("_AlphaMax", alphaMax);
            else Plugin.L.LogWarning($"[materiais] {src.name} sem _AlphaMax: vidro do peixe fica com a opacidade do jogo");
            FishGlasses[key] = m;
            return m;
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
