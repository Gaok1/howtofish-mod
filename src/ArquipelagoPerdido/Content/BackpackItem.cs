using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// A mochila como item do jogo (1.2.70): pega, larga, ocupa um espaço do inventário e cai quando o jogador morre.
    /// Clone da Barbatana de Baiacu, como os temperos: item simples que boia.
    /// O tamanho (1 a 3) vai no SyncVar do peso, que item comum não usa: chega a todos e muda sem trocar de item.
    /// </summary>
    internal sealed class BackpackTag : MonoBehaviour
    {
        internal static readonly HashSet<BackpackTag> Live = new HashSet<BackpackTag>();

        /// <summary>Anfitrião: número da mochila (0 = ainda sem).</summary>
        [NonSerialized] public int Uid;

        public Item Item { get; private set; }
        private int shown = -1;

        public int Level => Item ? Mathf.Clamp(Mathf.RoundToInt(Item.RandomizedWeight), 1, BackpackData.MaxLevel) : 1;

        private void Awake()
        {
            Item = GetComponent<Item>();
            Live.Add(this);
        }

        private void OnDestroy() => Live.Remove(this);

        private void Update()
        {
            int level = Level;
            if (level == shown) return;
            shown = level;
            foreach (var t in GetComponentsInChildren<Transform>(true)) Show(t.gameObject, level);
        }

        /// <summary>Liga as partes do modelo que pertencem ao tamanho.</summary>
        internal static void Show(GameObject part, int level)
        {
            if (part.name == "n2") part.SetActive(level >= 2);
            else if (part.name == "n3" || part.name == "n3_luz") part.SetActive(level >= 3);
        }
    }

    internal static class BackpackItem
    {
        public const byte Id = 249;
        private const string BaseName = "Pufferfish Fin", Model = "item_mochila";

        internal static Item Prefab { get; private set; }

        internal static BackpackTag Of(Item item) => item && item.ID == Id ? item.GetComponent<BackpackTag>() : null;

        /// <summary>ModContent.Register, depois dos temperos (a ordem dos prefabs de rede é igual em todos os jogos).</summary>
        public static void Register(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet)
        {
            if (!nameTo.TryGetValue(BaseName.Replace(" ", "").ToLower(), out var fin) || !fin)
            {
                Plugin.L.LogWarning($"[mochila] item base '{BaseName}' não achado: sem mochila");
                return;
            }
            var it = Holder.Clone(fin, "ArqMochila");
            R.Set(typeof(Item), it, "_id", Id);
            R.Set(typeof(Item), it, "_worth", 0);
            R.Set(typeof(Item), it, "_currency", Currency.Dollar);
            R.Set(typeof(Item), it, "_nameLocalized", ModText.Make("Mochila", "Backpack"));
            ModText.ItemNames[Id] = ("Mochila", "Backpack");
            R.SetProp(typeof(Item), it, nameof(Item.IsQuestItem), false);
            R.Set(typeof(Item), it, "_ignoredBySeagulls", true);    // gaivota não leva
            R.Set(typeof(Item), it, "_ignoredByMoneyNPC", true);    // comprador não come
            R.Set(typeof(Item), it, "_ignoredByCloseDots", false);  // senão não entra no save quando está no chão
            R.Set(typeof(Item), it, "_sinks", false);
            ApplyModel(it);
            it.gameObject.AddComponent<BackpackTag>();

            Prefab = it;
            ModContent.WarnIfTaken(allItems, Id, "Mochila");
            allItems[Id] = it;
            idTo[Id] = it;
            nameTo[it.name.ToLower()] = it;
            var nob = it.GetComponent<NetworkObject>();
            if (nob) addNet(nob);
            Plugin.L.LogInfo("[mochila] item registrado");
        }

        private static void ApplyModel(Item it)
        {
            if (!Htfm.Exists(Model)) { Plugin.L.LogWarning($"[mochila] modelo {Model} ausente: fica a barbatana do jogo"); return; }
            var mf = it.GetComponentInChildren<MeshFilter>(true);
            var mr = mf ? mf.GetComponent<MeshRenderer>() : null;
            if (!mf || !mr) { Plugin.L.LogWarning("[mochila] barbatana sem MeshFilter"); return; }

            var parts = Htfm.Load(Model).Parts;
            var main = parts.First(p => p.part.name == "n1").mesh;
            var renderers = R.Get<List<Renderer>>(typeof(Item), it, "_renderers");
            // a malha da barbatana pode estar girada ou em outra escala: a mochila entra reta, num filho direto do item
            mr.enabled = false;
            renderers.Clear();
            var holder = new GameObject("MochilaVis").transform;
            holder.SetParent(it.transform, false);
            foreach (var (part, mesh) in parts)
            {
                var go = new GameObject(part.name);
                go.layer = mf.gameObject.layer;
                go.tag = mf.gameObject.tag;
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = ModMaterials.For(part.material);
                r.shadowCastingMode = mr.shadowCastingMode;
                renderers.Add(r);
                BackpackTag.Show(go, 1);
            }

            R.Set(typeof(Item), it, "_mesh", main);
            R.Set(typeof(Item), it, "_inventoryMeshScale", 0.75f);
            R.Set(typeof(Item), it, "_inventoryMeshRot", new Vector3(0f, 20f, 0f));
            R.Set(typeof(Item), it, "_inventoryMeshPos", Vector3.zero);
            R.Set(typeof(Item), it, "_modelHeight", 0.22f);
            R.Set(typeof(Item), it, "_hoverTextOffset", 0.42f);
            R.Set(typeof(Item), it, "_heldPos", new Vector3(0.18f, -0.34f, -0.80f)); // mesma região do pinguim, que tem esse tamanho
            R.Set(typeof(Item), it, "_heldRot", new Vector3(0f, 18f, 0f));
            R.Set(typeof(Item), it, "_holdBobMulti", 0.6f);

            foreach (var col in R.Get<Collider[]>(typeof(Item), it, "_worldColliders") ?? new Collider[0])
            {
                if (!(col is BoxCollider bc)) continue;
                var t = bc.transform;
                if (t != it.transform) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one; }
                bc.center = Vector3.zero;
                bc.size = new Vector3(0.30f, 0.40f, 0.20f);
            }
            if (R.Get<Collider>(typeof(Item), it, "_pickUpCollider") is SphereCollider pick)
            {
                pick.center = pick.transform.InverseTransformPoint(it.transform.position);
                pick.radius = 0.34f;
            }
        }

        // ------------------------------------------------------------------ número e tamanho no save

        [HarmonyPatch(typeof(SaveManager), "ItemToSavedItem")]
        private static class SaveStamp
        {
            private static void Postfix(Item item, SavedItem __result)
            {
                var tag = Of(item);
                if (tag && __result != null && __result.Exists) BackpackData.Stamp(__result, Backpack.UidOf(tag));
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.LoadFromSave))]
        private static class LoadStamp
        {
            private static void Postfix(Item __instance, SavedItem savedItem)
            {
                var tag = Of(__instance);
                if (tag && savedItem != null) Backpack.Bind(tag, BackpackData.ReadStamp(savedItem));
            }
        }

        /// <summary>O jogo salva só 64 itens do chão, por ordem de importância: a mochila passa na frente.</summary>
        [HarmonyPatch(typeof(SaveManager), "GetWorldItemSavePriority")]
        private static class SaveFirst
        {
            private static void Postfix(Item item, ref int __result)
            {
                if (item && item.ID == Id) __result = -1;
            }
        }

        /// <summary>Clique esquerdo com a mochila na mão: abre.</summary>
        [HarmonyPatch(typeof(Item), nameof(Item.PrimaryInput))]
        private static class ClickOpen
        {
            private static void Postfix(Item __instance)
            {
                try
                {
                    if (!__instance || __instance.ID != Id || __instance.Holder != Player.LocalPlayer || StallMenu.IsOpen) return;
                    Backpack.RequestOpen(__instance);
                }
                catch (Exception e) { Plugin.L.LogWarning("[mochila] abrir: " + e.Message); }
            }
        }
    }
}
