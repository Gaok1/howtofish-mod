using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: o estado das coletas fixas (3 cabecas de coral e a pimenteira) vai no save do mundo, no mesmo esquema do
    /// VillageMarket e do Jackpot (LoadAllServers le, OnStartServer aplica, SaveServer grava). Sem isso, fechar e
    /// reabrir o mundo devolvia os 3 corais inteiros (9 doses de Sal na hora) e a pimenteira cheia.
    /// O coral guarda os golpes que faltam e quanto falta para voltar; a pimenteira, as pimentas que ainda estao no pe.
    /// A nevoa recomeca com o relogio de rede, entao a pimenteira colhida volta na primeira nevoa depois de abrir o mundo
    /// (6 min), no mesmo ritmo de quem ficasse esperando a proxima (ate 8 min). Montes de neve nao vao: somem sozinhos.
    /// </summary>
    internal sealed partial class SpiceNode
    {
        private const string SaveKey = "ArqTemperos";
        private static readonly Dictionary<string, JObject> saves = new Dictionary<string, JObject>();
        /// <summary>Estado lido do save, por Id, ate a ilha do no carregar (RespawnAt ja no relogio Now).</summary>
        private static readonly Dictionary<int, Saved> fromSave = new Dictionary<int, Saved>();

        internal static void ClearSaves() => saves.Clear();

        internal static void ReadSave(JObject json)
        {
            if (json[SaveKey] is JObject data && json["Name"] != null)
                saves[json["Name"].ToString()] = data;
        }

        /// <summary>Anfitriao, ao abrir o mundo: so vale o que foi gravado junto deste save (mesmo "Time").</summary>
        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            fromSave.Clear();
            if (world == null || !saves.TryGetValue(world.Name, out var data) ||
                data["Time"]?.ToString() != world.LastSave.ToString() || !(data["Nodes"] is JObject nodes)) return;
            float now = Now;
            foreach (var entry in nodes.Properties())
            {
                if (!int.TryParse(entry.Name, out int id) || id >= MoundFirst || !(entry.Value is JObject o)) continue;
                fromSave[id] = new Saved
                {
                    HitsLeft = (byte)Mathf.Clamp((int?)o["Hits"] ?? MaxHits, 0, MaxHits),
                    Ready = (bool?)o["Ready"] ?? true,
                    RespawnAt = now + Mathf.Clamp((float?)o["Respawn"] ?? 0f, 0f, CoralRespawn),
                    Mask = (byte)(((int?)o["Mask"] ?? PeppersFull) & PeppersFull),
                    FogCycle = int.MinValue
                };
            }
        }

        internal static void WriteSave(JObject json, SaveManager.ServerSaveObject world)
        {
            if (world == null) return;
            float now = Now;
            var nodes = new JObject();
            void Put(int id, Saved s)
            {
                if (id >= MoundFirst || s == null) return;
                nodes[id.ToString()] = new JObject
                {
                    ["Hits"] = s.HitsLeft,
                    ["Ready"] = s.Ready,
                    ["Respawn"] = Mathf.Max(0f, s.RespawnAt - now),
                    ["Mask"] = s.Mask
                };
            }
            // ilha que nao foi visitada nesta sessao: continua com o que veio do save; a visitada vale pelo Store
            foreach (var entry in fromSave) Put(entry.Key, entry.Value);
            foreach (var entry in Store) Put(entry.Key, entry.Value);
            var data = new JObject { ["Nodes"] = nodes, ["Time"] = world.LastSave };
            saves[world.Name] = data;
            json[SaveKey] = data;
        }

        /// <summary>Estado do save para o no 'id', uma vez (passa para o Store).</summary>
        private static bool TakeSaved(int id, out Saved s)
        {
            if (!fromSave.TryGetValue(id, out s)) return false;
            fromSave.Remove(id);
            Store[id] = s;
            return true;
        }
    }
}
