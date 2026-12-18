using System.Collections;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Objeto persistente que roda as rotinas do mod (moldes, registro de rede).</summary>
    internal sealed class Runner : MonoBehaviour
    {
        public static Runner Instance;

        public static void Ensure()
        {
            if (Instance) return;
            var go = new GameObject("ArquipelagoPerdido.Runner");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            Instance = go.AddComponent<Runner>();
        }

        private void Update()
        {
            VillageMarket.UpdateMeal();
            PenguinTaming.Tick();
            try { Skills.Tick(); } catch (System.Exception e) { Plugin.L.LogError("[habilidades] " + e); }
            try { Backpack.Tick(); } catch (System.Exception e) { Plugin.L.LogError("[mochila] " + e); }
            try { Arena.ServerTick(); } catch (System.Exception e) { Plugin.L.LogError("[arena] servidor: " + e); }
            try { Handshake.ServerTick(); } catch (System.Exception e) { Plugin.L.LogError("[versão] " + e); }
            Arena.ClientTick();
            try { Islands.OpenWorld.FrameTick(); } catch (System.Exception e) { Plugin.L.LogError("[mundo] roleta: " + e); }
            try { Blackjack.Tick(); } catch (System.Exception e) { Plugin.L.LogError("[21] " + e); }
            try { Jackpot.Tick(); } catch (System.Exception e) { Plugin.L.LogError("[jackpot] " + e); }
        }

        private IEnumerator Start()
        {
            // rede: assim que o NetworkManager existir (antes de qualquer conexao)
            while (!ModContent.NetRegistered)
            {
                ModContent.RegisterNetwork();
                if (!ModContent.NetRegistered) yield return null;
            }
            // espera o menu assentar e copia os moldes das ilhas do jogo
            yield return new WaitForSeconds(0.5f);
            yield return Templates.Capture();
            Dev.AutoStart.Begin();
            Dev.DevBridge.Ensure();
            StartCoroutine(Loop());
        }

        /// <summary>Rotinas de jogo a cada segundo: kit do save pronto e aviso das ilhas novas.</summary>
        private IEnumerator Loop()
        {
            while (true)
            {
                yield return new WaitForSeconds(1f);
                try { Islands.OpenWorld.Tick(); } catch (System.Exception e) { Plugin.L.LogError("[mundo] " + e); }
                try { IslandHints.Tick(); } catch (System.Exception e) { Plugin.L.LogWarning("[ilhas] aviso: " + e.Message); }
                yield return SavePronto.Tick();
            }
        }
    }
}
