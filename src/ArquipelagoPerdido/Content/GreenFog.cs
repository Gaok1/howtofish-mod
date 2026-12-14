using System;
using FishNet;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: a nevoa verde do Cemiterio, um ciclo proprio de 8 min com 2 min de nevoa no fim, tirado do relogio de rede
    /// (o tick do FishNet): todo mundo calcula sozinho o mesmo estado, sem mensagem. Enquanto ela dura, a nevoa da ilha
    /// (GraveyardFog) puxa para verde e a pimenteira aparece no topo do mastro.
    /// </summary>
    internal static class GreenFog
    {
        /// <summary>Duracao do ciclo e inicio da nevoa dentro dele (s).</summary>
        internal const float Cycle = 480f, Start = 360f;
        /// <summary>Transicao da cor da nevoa (s).</summary>
        internal const float Fade = 4f;
        /// <summary>Cor da nevoa verde (#3f8f4a), no lugar da Mist do GraveyardFog.</summary>
        internal static readonly Color Tint = new Color(63f / 255f, 143f / 255f, 74f / 255f);

        private static bool? devForce;
        private static int devCycle;

        /// <summary>Segundos do relogio de rede (tick / taxa). Sem rede, o relogio do Unity.</summary>
        internal static double Seconds
        {
            get
            {
                var tm = InstanceFinder.TimeManager;
                if (tm != null && tm.TickRate > 0) return tm.Tick / (double)tm.TickRate;
                return Time.unscaledTime;
            }
        }

        /// <summary>Posicao no ciclo (0 a 480 s).</summary>
        internal static float Phase => (float)(Seconds % Cycle);

        /// <summary>A nevoa verde esta no ar? (tick / taxa) % 480 >= 360, ou o valor forcado pelo QA.</summary>
        internal static bool Active => devForce ?? Phase >= Start;

        /// <summary>Segundos que ainda faltam de nevoa (0 fora dela).</summary>
        internal static float Remaining => !Active ? 0f : devForce.HasValue ? Cycle - Start : Cycle - Phase;

        /// <summary>Segundos ate a proxima nevoa (0 durante ela).</summary>
        internal static float UntilNext => Active ? 0f : Start > Phase ? Start - Phase : Cycle - Phase + Start;

        /// <summary>
        /// Qual nevoa e esta (numero do ciclo): a pimenteira repoe as pimentas uma vez por nevoa. A nevoa forcada pelo QA
        /// conta como uma nevoa nova a cada vez que e ligada (numeros negativos, que o relogio nunca da).
        /// </summary>
        internal static int CycleId => devForce == true ? devCycle : (int)Math.Floor(Seconds / Cycle);

        /// <summary>QA: true liga, false desliga, null volta ao relogio. So vale nesta maquina.</summary>
        internal static void DevForce(bool? on)
        {
            if (on == true && devForce != true) devCycle--;
            devForce = on;
            Plugin.L.LogInfo($"[tempero] nevoa verde {(on.HasValue ? (on.Value ? "forcada" : "desligada") : "no relogio")}");
        }

        internal static bool? Forced => devForce;
    }
}
