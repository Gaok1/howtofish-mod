using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Caixote de arpoes (1.2.5): a municao da gatling do arpao. Um caixote enferrujado com uma esteira de Size
    /// arpoezinhos presos lado a lado. Compra nativa do jogo (vai para a mao), um item por bolso. Com a gatling montada, R
    /// perto do caixote no chao engata a esteira no arpao (HarpoonGatling): o anfitriao some com o caixote e soma Size na
    /// esteira. Clone da Barbatana de Baiacu (Item simples), como os ingredientes do tempero, sem valor de venda.
    /// </summary>
    internal static class HarpoonCrate
    {
        internal const byte Id = 250; // 249 e a Mochila (1.2.70)
        internal const int Size = 60;
        internal const int Price = 5000;
        private const string BaseName = "Pufferfish Fin";
        private const string Model = "item_caixote_arpoes";

        internal static Item Prefab { get; private set; }

        internal static bool Is(Item it) => it && it.ID == Id;

        public static int Register(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet)
        {
            if (!nameTo.TryGetValue(BaseName.Replace(" ", "").ToLower(), out var fin) || !fin)
            {
                Plugin.L.LogWarning($"[gatling] item base '{BaseName}' nao achado: sem caixote de arpoes");
                return 0;
            }
            var it = Holder.Clone(fin, "ArqCaixoteArpoes");
            R.Set(typeof(Item), it, "_id", Id);
            R.Set(typeof(Item), it, "_cost", Price);
            R.Set(typeof(Item), it, "_worth", 0);
            R.Set(typeof(Item), it, "_currency", Currency.Dollar);
            R.Set(typeof(Item), it, "_nameLocalized", ModText.Make("Caixote de arpões", "Harpoon Crate"));
            ModText.ItemNames[Id] = ("Caixote de arpões", "Harpoon Crate");
            R.SetProp(typeof(Item), it, nameof(Item.IsQuestItem), false); // item de missao vira ficha do caca-niquel
            SpiceItems.ApplyModel(it, Model, "caixote", "gatling");

            Prefab = it;
            ModContent.WarnIfTaken(allItems, Id, "caixote");
            allItems[Id] = it;
            idTo[Id] = it;
            nameTo[it.name.ToLower()] = it;
            var nob = it.GetComponent<NetworkObject>();
            if (nob) addNet(nob);
            Plugin.L.LogInfo($"[gatling] caixote de arpoes registrado (id {Id}, ${Price}, {Size} arpoes)");
            return 1;
        }

        /// <summary>Anfitriao: um caixote novo em 'pos' (no cliente nao faz nada).</summary>
        internal static Item Spawn(Vector3 pos)
        {
            if (!Prefab || !Server.Instance || !Server.Instance.IsServerInitialized) return null;
            var it = Object.Instantiate(Prefab, pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            Server.Instance.Spawn(it.gameObject);
            it.RigidbodySync.StartSimulateLocal();
            return it;
        }

        /// <summary>Caixote solto no chao (nem na mao nem no inventario de ninguem) mais perto de 'pos', ate 'radius'.</summary>
        internal static Item Nearest(Vector3 pos, float radius)
        {
            Item best = null;
            float bestD = radius * radius;
            foreach (var col in Physics.OverlapSphere(pos, radius, ~0, QueryTriggerInteraction.Collide))
            {
                var it = ItemManager.Get(col);
                if (!Is(it) || it.IsDeinitializing || it.IsInInventory || it.SyncedHolder) continue;
                float d = (it.transform.position - pos).sqrMagnitude;
                if (d <= bestD) { bestD = d; best = it; }
            }
            return best;
        }
    }
}
