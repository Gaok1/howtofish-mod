using System;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Nevoa do mar no mundo aberto. O jogo ja tem nevoa exponencial (densidade 0,01: o mar some a ~200 m) e a camera
    /// do jogador corta em 500 m, por isso, com todas as ilhas carregadas, ninguem enxerga a ilha vizinha (a mais de
    /// 800 m). Aqui o alcance vira ajuste (Jogo/AlcanceDaNevoa): a densidade padrao do ShaderManager (e a do por do sol,
    /// na mesma proporcao) sai do alcance pedido, e o corte da camera acompanha para a ilha nao "brotar" no fim da nevoa.
    /// A nevasca da Coruja e a bruma do Cemiterio leem a densidade atual como base e voltam para ela.
    /// </summary>
    internal static partial class OpenWorld
    {
        private const float GameRange = 200f, GameClip = 500f;

        internal static float FogRange => Mathf.Clamp(Plugin.FogRange?.Value ?? GameRange, 80f, 900f);

        /// <summary>Densidade em que a nevoa cobre ~98% a <paramref name="range"/> metros, no modo de nevoa do jogo.</summary>
        private static float DensityFor(float range)
        {
            switch (RenderSettings.fogMode)
            {
                case FogMode.Exponential: return 3.9f / range;          // e^(-d r) = 2%
                case FogMode.ExponentialSquared: return 1.978f / range; // e^(-(d r)^2) = 2%
                default: return 0f;
            }
        }

        [HarmonyPatch(typeof(ShaderManager), "Awake")]
        private static class FogDefault
        {
            private static void Postfix(ShaderManager __instance)
            {
                try
                {
                    float range = FogRange;
                    if (Mathf.Abs(range - GameRange) < 1f || RenderSettings.fogMode == FogMode.Linear) return;
                    float old = R.GetStatic<float>(typeof(ShaderManager), "_defaultFogDensity");
                    float now = DensityFor(range);
                    if (old <= 0f || now <= 0f) return;
                    R.SetStatic(typeof(ShaderManager), "_defaultFogDensity", now);
                    float sunset = R.Get<float>(typeof(ShaderManager), __instance, "_sunsetFog");
                    R.Set(typeof(ShaderManager), __instance, "_sunsetFog", sunset * now / old);
                    if (Mathf.Approximately(RenderSettings.fogDensity, old)) RenderSettings.fogDensity = now;
                    Plugin.L.LogInfo($"[mundo] nevoa do mar ate {range:0} m (densidade {old:0.0000} -> {now:0.0000})");
                }
                catch (Exception e) { Plugin.L.LogError("[mundo] nevoa: " + e); }
            }
        }

        /// <summary>Corte da camera do jogador: o do jogo (500 m) ou um pouco alem da nevoa, se ela for mais longe.</summary>
        private static void KeepClip()
        {
            var p = Player.LocalPlayer;
            var cam = p ? p.CurCam : null;
            if (!cam) return;
            float clip = Mathf.Max(GameClip, FogRange * 1.6f);
            if (cam.farClipPlane < clip - 1f) cam.farClipPlane = clip;
        }
    }
}
