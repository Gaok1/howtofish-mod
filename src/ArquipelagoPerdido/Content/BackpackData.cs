using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Conteúdo de uma mochila e como ele vai para o save. Cada item usa o SavedItem do jogo, o mesmo formato do
    /// inventário: peso, cozimento, skin, mira, pente, melhorias. O tempero vai ao lado.
    /// </summary>
    internal sealed class BackpackData
    {
        internal sealed class Entry
        {
            public int Uid;          // número do item nesta sessão (o pedido do cliente aponta para ele)
            public SavedItem Item;
            public int Worth;        // valor de venda quando foi guardado (só para mostrar)
            public int Spice = -1;   // SpiceKind, ou -1
        }

        /// <summary>Espaços e preço de cada tamanho. O índice é o nível; 0 = sem mochila.</summary>
        internal static readonly int[] Slots = { 0, 6, 12, 18 };
        internal static readonly int[] Costs = { 0, 15000, 35000, 80000 };
        internal static int MaxLevel => Slots.Length - 1;

        private static int nextUid = 1;

        public int Level;
        public readonly List<Entry> Items = new List<Entry>();

        public int Capacity => Slots[Level];
        public bool Full => Items.Count >= Capacity;

        public Entry Add(SavedItem item, int worth, int spice)
        {
            var entry = new Entry { Uid = nextUid++, Item = item, Worth = worth, Spice = spice };
            Items.Add(entry);
            return entry;
        }

        public Entry Find(int uid) => Items.Find(e => e.Uid == uid);

        public JObject ToJson()
        {
            var items = new JArray();
            foreach (var e in Items)
                items.Add(new JObject { ["Item"] = JObject.FromObject(e.Item), ["Worth"] = e.Worth, ["Spice"] = e.Spice });
            return new JObject { ["Level"] = Level, ["Items"] = items };
        }

        /// <summary>Item com defeito no save é pulado; os outros continuam. Nunca descarta item por falta de espaço.</summary>
        public static BackpackData FromJson(JObject json, Action<string> warn)
        {
            var data = new BackpackData { Level = Math.Max(0, Math.Min(MaxLevel, (int?)json["Level"] ?? 0)) };
            if (!(json["Items"] is JArray items)) return data;
            foreach (var token in items)
            {
                try
                {
                    var item = token["Item"]?.ToObject<SavedItem>();
                    if (item == null || !item.Exists) continue;
                    int spice = (int?)token["Spice"] ?? -1;
                    data.Add(item, Math.Max(0, (int?)token["Worth"] ?? 0), spice >= 0 && spice < 3 ? spice : -1);
                }
                catch (Exception e) { warn?.Invoke(e.Message); }
            }
            return data;
        }
    }
}
