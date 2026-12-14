using System;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: o peixe assinatura de cada ilha (design 2026-12-14). Montado no prefab clonado, depois do modelo:
    ///  - Estrela-do-mar Giratoria (Recife): bote do Ourico com pulinho, o modelo gira como shuriken (EstrelaSpin);
    ///  - Peixe-Patinador (Geleira): solto em terra ou no gelo, desliza ate a agua e foge (PatinadorSkate);
    ///  - Baiacu-Mina (Cemiterio): solto, incha e explode se nao morrer a tempo (BaiacuFuse).
    /// Os outros peixes novos sao reskin do comportamento do peixe base.
    /// </summary>
    internal static class SignatureFish
    {
        public static void Setup(Creature c, CreatureDef d)
        {
            switch (d.Key)
            {
                case "estrela": EstrelaSpin.Setup(c); break;
                case "patinador": PatinadorSkate.Setup(c); break;
                case "baiacu_mina": BaiacuFuse.Setup(c); break;
            }
        }

        /// <summary>
        /// O Ourico do jogo nao morre na agua (vive no fundo raso). Estrela e Baiacu se comportam como os outros peixes
        /// fisgados: vivos no fundo do mar, fogem (CreatureManager).
        /// </summary>
        internal static void DiesInWater(Creature c) => R.Set(typeof(Creature), c, "_ignoreDeathByWater", false);
    }

    /// <summary>
    /// O Patinador e um RunningFish (Estiloso): o jogo o faz correr para longe do jogador. Aqui ele desliza ate a agua.
    /// Roda onde o jogo roda o movimento do peixe (o computador que simula o corpo, RigidbodySync.IsSimulatedLocal).
    /// </summary>
    [HarmonyPatch(typeof(RunningFish), "UpdateMovement")]
    internal static class P_PatinadorMove
    {
        private static bool Prefix(RunningFish __instance)
        {
            if (!__instance.TryGetComponent<PatinadorSkate>(out var skate)) return true;
            try { skate.Skate(); }
            catch (Exception e) { Plugin.L.LogWarning("[patinador] " + e.Message); }
            return false;
        }
    }
}
