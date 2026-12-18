using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Aviao por save (BepInEx/config/arquipelago_aviao.json, fora da pasta do plugin, como o progresso dos chefes):
    /// quantas penas o Helio ja recebeu e se o aviao foi liberado. Quem le e grava e o anfitriao; os clientes sabem
    /// pelo Estado da rede. A pose do aviao nao e salva: ao abrir o save ele esta na rampa da oficina.
    /// </summary>
    internal static class AviaoSave
    {
        private sealed class Dados { public int Penas; public bool Liberado; }

        private static Dictionary<string, Dados> _dados;
        private static string Arquivo => Path.Combine(BepInEx.Paths.ConfigPath, "arquipelago_aviao.json");

        private static Dictionary<string, Dados> Todos
        {
            get
            {
                if (_dados != null) return _dados;
                try { _dados = File.Exists(Arquivo) ? JsonConvert.DeserializeObject<Dictionary<string, Dados>>(File.ReadAllText(Arquivo)) : null; }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] arquivo ilegivel: " + e.Message); }
                return _dados ?? (_dados = new Dictionary<string, Dados>());
            }
        }

        private static string Chave => SaveManager.CurServerSave != null ? SaveManager.CurServerSave.Name : "";

        private static Dados Deste => Todos.TryGetValue(Chave, out var d) && d != null ? d : new Dados();

        public static bool Liberado => Deste.Liberado;
        public static int Penas => Deste.Penas;

        public static void Gravar(bool liberado, int penas)
        {
            var k = Chave;
            if (string.IsNullOrEmpty(k)) return;
            Todos[k] = new Dados { Liberado = liberado, Penas = Mathf.Max(0, penas) };
            Salvar();
            Plugin.L.LogInfo($"[aviao] save '{k}': penas {penas}, liberado {liberado}");
        }

        public static void GravarPenas(int penas) => Gravar(Liberado, penas);

        private static void Salvar()
        {
            try { File.WriteAllText(Arquivo, JsonConvert.SerializeObject(Todos, Formatting.Indented)); }
            catch (Exception e) { Plugin.L.LogWarning("[aviao] nao gravei: " + e.Message); }
        }

        /// <summary>Onde o aviao aparece: na agua, na ponta da rampa da oficina da Geleira (pela posicao da ilha no mundo).</summary>
        public static void PoseInicial(out Vector3 pos, out Quaternion rot) => AviaoMissao.PoseDaRampa(out pos, out rot);

        /// <summary>Save novo com um nome ja usado: esquece o aviao do antigo.</summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.CreateServer))]
        private static class SaveNovo
        {
            private static void Postfix(string serverName)
            {
                try
                {
                    if (string.IsNullOrEmpty(serverName) || !Todos.Remove(serverName)) return;
                    Salvar();
                    Plugin.L.LogInfo($"[aviao] save '{serverName}' recriado: aviao zerado");
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] nao zerei: " + e.Message); }
            }
        }
    }
}
