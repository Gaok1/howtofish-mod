using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Conteúdo de uma mochila e como ele vai para o save. Cada mochila tem um número próprio (Uid), que viaja no
    /// SavedItem dela; o conteúdo é achado por esse número, esteja ela no bolso, na mão ou no chão.
    /// Cada item guardado usa o SavedItem do jogo, o mesmo formato do inventário. O tempero vai ao lado.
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

        /// <summary>Espaços e preço de cada tamanho. O índice é o nível.</summary>
        internal static readonly int[] Slots = { 0, 6, 12, 18 };
        internal static readonly int[] Costs = { 0, 15000, 35000, 80000 };
        internal static int MaxLevel => Slots.Length - 1;

        private static int nextEntry = 1;

        public int Level = 1;
        public ulong Owner;          // Steam ID de quem segurou por último
        public readonly List<Entry> Items = new List<Entry>();

        public int Capacity => Slots[Level];
        public bool Full => Items.Count >= Capacity;

        public Entry Add(SavedItem item, int worth, int spice)
        {
            var entry = new Entry { Uid = nextEntry++, Item = item, Worth = worth, Spice = spice };
            Items.Add(entry);
            return entry;
        }

        public Entry Find(int uid) => Items.Find(e => e.Uid == uid);

        // ---- o número da mochila dentro do SavedItem dela: quatro bytes que só arma usa

        public static void Stamp(SavedItem saved, int uid)
        {
            saved.Sight = (byte)uid;
            saved.BarrelAttachment = (byte)(uid >> 8);
            saved.AmmoType = (byte)(uid >> 16);
            saved.Quiver = (byte)(uid >> 24);
        }

        public static int ReadStamp(SavedItem saved) =>
            saved.Sight | saved.BarrelAttachment << 8 | saved.AmmoType << 16 | saved.Quiver << 24;

        // ---- save

        public JObject ToJson()
        {
            var items = new JArray();
            foreach (var e in Items)
                items.Add(new JObject { ["Item"] = JObject.FromObject(e.Item), ["Worth"] = e.Worth, ["Spice"] = e.Spice });
            return new JObject { ["Level"] = Level, ["Owner"] = Owner.ToString(), ["Items"] = items };
        }

        /// <summary>Item com defeito no save é pulado; os outros continuam. Nunca descarta item por falta de espaço.</summary>
        public static BackpackData FromJson(JObject json, Action<string> warn)
        {
            var data = new BackpackData { Level = Math.Max(1, Math.Min(MaxLevel, (int?)json["Level"] ?? 1)) };
            ulong.TryParse(json["Owner"]?.ToString(), out data.Owner);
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
