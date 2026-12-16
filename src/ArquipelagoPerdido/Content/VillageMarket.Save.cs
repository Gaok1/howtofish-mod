using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed partial class VillageMarket
    {
        // The game saves the value multiplier itself. Keep the recipe and the museum
        // alongside it in the same world save, including inventories of offline players.
        private const string MarketKey = "ArqVillage";
        private static readonly Dictionary<string, JObject> saves = new Dictionary<string, JObject>();
        private static ConditionalWeakTable<SavedItem, Recipe> savedRecipes = new ConditionalWeakTable<SavedItem, Recipe>();
        private static readonly Dictionary<byte, float> records = new Dictionary<byte, float>();
        private sealed class Recipe { public Recipe() { } public int Kind; }

        internal static void ClearSaves() => saves.Clear();

        /// <summary>Tempero anotado num item salvo (SpiceKind), ou -1. A mochila guarda junto com o item.</summary>
        internal static int SpiceOf(SavedItem item) => item != null && savedRecipes.TryGetValue(item, out var recipe) ? recipe.Kind : -1;

        internal static void SetSpice(SavedItem item, int kind) => savedRecipes.GetOrCreateValue(item).Kind = kind;

        internal static void ReadSave(JObject json)
        {
            if (json[MarketKey] is JObject data && json["Name"] != null)
                saves[json["Name"].ToString()] = data;
        }

        private static IEnumerable<SavedItem> Items(SaveManager.ServerSaveObject world)
        {
            if (world.Players != null)
            foreach (var p in world.Players)
            {
                if (p == null) continue;
                yield return p.HeldItem;
                if (p.InventoryItems != null)
                    foreach (var slot in p.InventoryItems) yield return slot;
            }
            if (world.WorldItems == null) yield break;
            foreach (var drop in world.WorldItems) yield return drop?.Item;
        }

        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            records.Clear();
            MuseumChanged();
            savedRecipes = new ConditionalWeakTable<SavedItem, Recipe>();
            if (world == null || !saves.TryGetValue(world.Name, out var data) ||
                data["Time"]?.ToString() != world.LastSave.ToString()) return;
            if (data["Records"] is JObject weights)
                foreach (var entry in weights.Properties())
                    if (byte.TryParse(entry.Name, out var id) && (entry.Value.Type == JTokenType.Float || entry.Value.Type == JTokenType.Integer))
                        records[id] = (float)entry.Value;
            if (!(data["Recipes"] is JObject recipes)) return;
            int index = 0;
            foreach (var item in Items(world))
            {
                var token = recipes[(index++).ToString()];
                if (item != null && int.TryParse(token?.ToString(), out int kind) && kind >= 0 && kind < 3)
                    savedRecipes.GetOrCreateValue(item).Kind = kind;
            }
        }

        internal static void WriteSave(JObject json, SaveManager.ServerSaveObject world)
        {
            var recipes = new JObject();
            int index = 0;
            foreach (var item in Items(world))
            {
                if (item != null && savedRecipes.TryGetValue(item, out var recipe))
                    recipes[index.ToString()] = recipe.Kind;
                index++;
            }
            var weights = new JObject();
            foreach (var record in records) weights[record.Key.ToString()] = record.Value;
            var data = new JObject { ["Records"] = weights, ["Recipes"] = recipes, ["Time"] = world.LastSave };
            saves[world.Name] = data;
            json[MarketKey] = data;
        }

        [HarmonyPatch(typeof(SaveManager), "ItemToSavedItem")]
        private static class StoreRecipe
        {
            private static void Postfix(Item item, SavedItem __result)
            {
                if (__result != null && item && item.TryGetComponent<SeasonedCatch>(out var spice))
                    savedRecipes.GetOrCreateValue(__result).Kind = spice.Kind;
            }
        }

        [HarmonyPatch(typeof(Creature), nameof(Creature.LoadFromSave))]
        private static class LoadRecipe
        {
            private static void Postfix(Creature __instance, SavedItem savedItem)
            {
                if (savedItem == null || !savedRecipes.TryGetValue(savedItem, out var recipe)) return;
                if (!__instance.TryGetComponent<SeasonedCatch>(out var spice))
                    spice = __instance.gameObject.AddComponent<SeasonedCatch>();
                spice.Kind = recipe.Kind;
            }
        }

        internal static void Record(Item fish)
        {
            if (ModContent.ById(fish.ID) == null) return; // 1.2.3: os peixes novos vao de 237 a 244
            float weight = R.Get<float>(typeof(Item), fish, "_weight") * fish.RandomizedWeight;
            if (!records.TryGetValue(fish.ID, out float best) || weight > best) Keep(fish.ID, weight);
        }

        /// <summary>Guarda o recorde; espécie nova entra na coleção do Museu e vai para os outros jogadores.</summary>
        private static void Keep(byte id, float weight)
        {
            bool fresh = !records.ContainsKey(id);
            records[id] = weight;
            if (fresh) { MuseumChanged(); SendMuseumToEveryone(); }
        }

        internal string Exhibit()
        {
            var species = Species(island);
            string count = $"Coleção: {species.Count(Collected)} de {species.Count}";
            var lines = species.Where(c => records.ContainsKey(c.Id))
                .OrderByDescending(c => records[c.Id]).Take(3).Select(c => $"{c.Pt}  {records[c.Id]:0.##} kg").ToArray();
            return lines.Length == 0 ? count + "\nVenda uma captura desta ilha para inaugurar a coleção!" :
                count + "\n\n<b>Maiores capturas vendidas da ilha</b>\n" + string.Join("\n", lines);
        }
    }
}
