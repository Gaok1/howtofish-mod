using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    // Metadata follows the exact SavedItem object, including other players' inventories.
    // A parallel array in the world JSON preserves the association without changing vanilla item serialization.
    internal static class PenguinPetSave
    {
        private const string Field = "ArqPenguinPets";
        private sealed class Data { internal ulong Owner; internal string Name; }
        private static ConditionalWeakTable<SavedItem, Data> items = new ConditionalWeakTable<SavedItem, Data>();
        private static readonly Dictionary<string, JObject> worlds = new Dictionary<string, JObject>();
        private static IEnumerable<SavedItem> AllItems(SaveManager.ServerSaveObject world)
        {
            if (world.Players != null)
                foreach (var player in world.Players)
                {
                    if (player == null) continue;
                    yield return player.HeldItem;
                    if (player.InventoryItems != null) foreach (var item in player.InventoryItems) yield return item;
                }
            if (world.WorldItems != null) foreach (var drop in world.WorldItems) yield return drop?.Item;
        }
        internal static JObject Store(SaveManager.ServerSaveObject world)
        {
            var pets = new JObject(); int index = 0;
            foreach (var item in AllItems(world))
            {
                if (item != null && item.Exists && item.ItemID == Penguins.Id && items.TryGetValue(item, out var pet))
                    pets[(index).ToString()] = new JObject { ["Owner"] = pet.Owner.ToString(), ["Name"] = pet.Name ?? "" };
                index++;
            }
            return new JObject { ["Time"] = world.LastSave.ToString(), ["Pets"] = pets };
        }
        internal static void Restore(SaveManager.ServerSaveObject world, JObject data)
        {
            items = new ConditionalWeakTable<SavedItem, Data>();
            if (world == null || data?["Time"]?.ToString() != world.LastSave.ToString() || !(data["Pets"] is JObject pets)) return;
            int index = 0;
            foreach (var item in AllItems(world))
            {
                var entry = pets[(index++).ToString()];
                if (item == null || !item.Exists || item.ItemID != Penguins.Id || entry == null || !ulong.TryParse(entry["Owner"]?.ToString(), out var owner)) continue;
                items.Add(item, new Data { Owner = owner, Name = PenguinTaming.CleanName(entry["Name"]?.ToString()) });
            }
        }

        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.LoadAllServers))]
        private static class Read
        {
            private static void Postfix(List<string> __result)
            {
                worlds.Clear();
                foreach (var text in __result)
                {
                    try
                    {
                        var json = JObject.Parse(text);
                        if (json[Field] is JObject data && json["Name"] != null) worlds[json["Name"].ToString()] = data;
                    }
                    catch (Exception e) { Plugin.L.LogWarning("[pinguim pet] leitura: " + e.Message); }
                }
            }
        }
        [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.OnStartServer))]
        private static class Start
        {
            private static void Postfix()
            {
                var world = SaveManager.CurServerSave;
                Restore(world, world != null && worlds.TryGetValue(world.Name, out var data) ? data : null);
            }
        }
        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.SaveServer))]
        private static class Write
        {
            private static void Prefix(string name, ref string saveString)
            {
                var world = SaveManager.CurServerSave;
                if (!PenguinTaming.Ready || world == null || world.Name != name) return;
                var json = JObject.Parse(saveString);
                var data = Store(world);
                json[Field] = data; worlds[name] = data;
                saveString = json.ToString(Newtonsoft.Json.Formatting.None);
            }
        }
        [HarmonyPatch(typeof(SaveManager), "ItemToSavedItem")]
        private static class SaveItem
        {
            private static void Postfix(Item item, SavedItem __result)
            {
                if (__result == null || !item || item.ID != Penguins.Id) return;
                var pet = item.GetComponent<PenguinPet>();
                if (pet && pet.Tamed) items.Add(__result, new Data { Owner = pet.Owner, Name = pet.PetName });
            }
        }
        [HarmonyPatch(typeof(Creature), nameof(Creature.LoadFromSave))]
        private static class LoadItem
        {
            private static void Postfix(Creature __instance, SavedItem savedItem)
            {
                if (!__instance || __instance.ID != Penguins.Id || savedItem == null || !items.TryGetValue(savedItem, out var data)) return;
                var pet = __instance.GetComponent<PenguinPet>() ?? __instance.gameObject.AddComponent<PenguinPet>();
                pet.Tamed = true; pet.Owner = data.Owner; pet.PetName = data.Name;
            }
        }
        [HarmonyPatch(typeof(SaveManager), "GetWorldItemSavePriority")]
        private static class SavePriority
        {
            private static void Postfix(Item item, ref int __result)
            {
                var pet = item ? item.GetComponent<PenguinPet>() : null;
                if (pet && pet.Tamed) __result = -1; // Named pets stay ahead of ordinary fish in the 64-item save cap.
            }
        }
    }
}
