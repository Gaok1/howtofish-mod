using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "gaok1.howtofish.arquipelagoperdido";
        public const string Name = "Arquipelago Perdido";
        public const string Version = "1.3.0";

        internal static Plugin Instance;
        internal static ManualLogSource L;
        internal static string Dir;

        internal static ConfigEntry<bool> DevMode;
        internal static ConfigEntry<bool> DumpData;
        internal static ConfigEntry<bool> QuitAfterDump;
        internal static ConfigEntry<string> AutoStart;
        internal static ConfigEntry<bool> SavePronto;
        internal static ConfigEntry<string> GatlingKey;
        internal static ConfigEntry<float> FogRange;

        private void Awake()
        {
            Instance = this;
            L = Logger;
            Dir = Path.GetDirectoryName(Info.Location);
            DevMode = Config.Bind("Dev", "DevMode", false,
                "Liga os comandos de desenvolvedor do jogo (/spawn, /addmoney...) e os do mod (/arq). So para testes.");
            DumpData = Config.Bind("Dev", "DumpData", false,
                "Grava um relatorio dos itens, iscas, criaturas e sons do jogo em BepInEx/plugins/ArquipelagoPerdido/dump.");
            QuitAfterDump = Config.Bind("Dev", "QuitAfterDump", false, "Fecha o jogo depois do relatorio.");
            SavePronto = Config.Bind("Jogo", "SavePronto", true,
                "Cria a partida 'Arquipelago - Pronto': jogo base completo ate a Ilha do Vulcao, pronto para ir as ilhas novas.");
            GatlingKey = Config.Bind("Jogo", "TeclaGatling", "Y",
                "Tecla que monta e tira a gatling do Arpao (nome da tecla do Input System: Y, K, L, F6...). Teclas do jogo, " +
                "de cheat (G, H, M, N, O, U, T) e do mod (M, F7, F8, F9) sao recusadas e volta a Y.");
            FogRange = Config.Bind("Jogo", "AlcanceDaNevoa", 200f,
                "Mundo aberto: distancia (m) em que o mar e as ilhas somem na nevoa. 200 = como o jogo (as ilhas ficam a mais " +
                "de 800 m uma da outra, entao nao se ve a vizinha). Mais alto mostra as ilhas de mais longe, como silhuetas " +
                "(pesa mais); mais baixo fecha a nevoa. Entre 80 e 900.");
            AutoStart = Config.Bind("Dev", "AutoStart", "",
                "Teste automatico: 'solo' abre uma partida offline; 'solo:recife', 'solo:geleira' ou 'solo:cemiterio' ainda leva a ilha.");

            // um patch de cada vez: com PatchAll, um unico patch quebrado (um metodo que o jogo renomeou numa
            // atualizacao) cancelava todos os seguintes e o mod subia pela metade, sem dizer qual falhou
            try
            {
                var harmony = new Harmony(Guid);
                int ok = 0, fail = 0;
                foreach (var type in typeof(Plugin).Assembly.GetTypes())
                {
                    if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length == 0) continue;
                    try { harmony.CreateClassProcessor(type).Patch(); ok++; }
                    catch (Exception e) { fail++; L.LogError($"patch '{type.FullName}' falhou: {e.Message}"); }
                }
                L.LogInfo($"{Name} {Version} carregado de {Dir} ({ok} patches aplicados" + (fail > 0 ? $", {fail} FALHARAM" : "") + ")");
            }
            catch (Exception e)
            {
                L.LogError("Falha ao aplicar os patches: " + e);
            }
        }

        // depois do Awake de todos os plugins (o Radar Nautico carrega depois deste)
        private void Start()
        {
            Islands.RadarNauticoFont.Fix();
            Islands.RadarCarta.Install();
            Islands.RadarRelevo.Apply();
        }
    }
}

