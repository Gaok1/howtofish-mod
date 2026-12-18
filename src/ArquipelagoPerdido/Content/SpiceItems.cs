using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Tipo do tempero, igual ao indice da ilha onde ele nasce (0 Recife, 1 Geleira, 2 Cemiterio).</summary>
    internal enum SpiceKind : byte { Sal = 0, Glacial = 1, Pimenta = 2 }

    /// <summary>
    /// 1.2.4: os ingredientes do tempero sao itens do mod, e cada item e uma dose. Sao clones da Barbatana de Baiacu do
    /// jogo (Item simples: pega com a mao, vai para o inventario, boia), sem valor de venda. Os compradores ja recusam
    /// (a lista deles e so de criatura e a barbatana tem _ignoredByMoneyNPC). Nao se compram: so saem das coletas, pelo
    /// Spawn, que roda no anfitriao.
    /// </summary>
    internal static class SpiceItems
    {
        private sealed class Def
        {
            public SpiceKind Kind;
            public byte Id;
            public string Key, Model, Pt, En;
            public Item Prefab;
        }

        private const string BaseName = "Pufferfish Fin";

        private static readonly Def[] All =
        {
            new Def { Kind = SpiceKind.Sal, Id = 246, Key = "SalCoral", Model = "item_sal_coral", Pt = "Cristal de Sal de Coral", En = "Coral Salt Crystal" },
            new Def { Kind = SpiceKind.Glacial, Id = 247, Key = "CristalGlacial", Model = "item_cristal_glacial", Pt = "Cristal Glacial", En = "Glacial Crystal" },
            new Def { Kind = SpiceKind.Pimenta, Id = 248, Key = "Pimenta", Model = "item_pimenta", Pt = "Pimenta Amaldiçoada", En = "Cursed Pepper" },
        };

        private static Def Of(SpiceKind kind)
        {
            foreach (var d in All) if (d.Kind == kind) return d;
            return null;
        }

        /// <summary>ID do item de cada tempero.</summary>
        internal static byte IdOf(SpiceKind kind) => Of(kind)?.Id ?? 0;

        /// <summary>Prefab registrado (null se o registro falhou).</summary>
        internal static Item PrefabOf(SpiceKind kind) => Of(kind)?.Prefab;

        /// <summary>Tempero que o item e, ou null se nao for ingrediente.</summary>
        internal static SpiceKind? KindOf(Item item)
        {
            if (!item) return null;
            foreach (var d in All) if (d.Id == item.ID) return d.Kind;
            return null;
        }

        // ------------------------------------------------------------------ registro (ModContent.Register)

        public static int Register(Dictionary<byte, Item> allItems, Dictionary<byte, Item> idTo, Dictionary<string, Item> nameTo, Action<NetworkObject> addNet)
        {
            if (!nameTo.TryGetValue(BaseName.Replace(" ", "").ToLower(), out var fin) || !fin)
            {
                Plugin.L.LogWarning($"[tempero] item base '{BaseName}' nao achado: sem ingredientes");
                return 0;
            }
            int ok = 0;
            foreach (var d in All)
            {
                try
                {
                    var it = Holder.Clone(fin, "Arq" + d.Key);
                    R.Set(typeof(Item), it, "_id", d.Id);
                    R.Set(typeof(Item), it, "_worth", 0);
                    R.Set(typeof(Item), it, "_currency", Currency.Dollar);
                    R.Set(typeof(Item), it, "_nameLocalized", ModText.Make(d.Pt, d.En));
                    ModText.ItemNames[d.Id] = (d.Pt, d.En);
                    // a barbatana e item de missao, e item de missao serve de ficha no caca-niquel do jogo (SlotMachine):
                    // cada dose virava um giro de graca
                    R.SetProp(typeof(Item), it, nameof(Item.IsQuestItem), false);
                    ApplyModel(it, d);

                    d.Prefab = it;
                    ModContent.WarnIfTaken(allItems, d.Id, d.Key);
                    allItems[d.Id] = it;
                    idTo[d.Id] = it;
                    nameTo[it.name.ToLower()] = it;
                    var nob = it.GetComponent<NetworkObject>();
                    if (nob) addNet(nob);
                    ok++;
                }
                catch (Exception e) { Plugin.L.LogError($"[tempero] item {d.Key}: {e}"); }
            }
            Plugin.L.LogInfo($"[tempero] {ok} ingredientes registrados");
            return ok;
        }

        private static void ApplyModel(Item it, Def d) => ApplyModel(it, d.Model, d.Key, "tempero");

        /// <summary>
        /// Troca a malha de um clone da barbatana pelo modelo dado e ajusta colisores e icone. Sem o modelo, fica a
        /// barbatana (aviso no log). Usado tambem pelo Caixote de arpoes (HarpoonCrate).
        /// </summary>
        internal static void ApplyModel(Item it, string model, string key, string tag, float scale = 1f)
        {
            if (!Htfm.Exists(model))
            {
                Plugin.L.LogWarning($"[{tag}] modelo {model} ausente: {key} fica com a cara da barbatana do jogo");
                return;
            }
            var mf = it.GetComponentInChildren<MeshFilter>(true);
            var mr = mf ? mf.GetComponent<MeshRenderer>() : null;
            if (!mf || !mr) { Plugin.L.LogWarning($"[{tag}] {key}: barbatana sem MeshFilter, modelo nao aplicado"); return; }
            var mesh = Htfm.Load(model).Combined(scale, null, false);
            mesh.name = "Arq_" + model;
            float oldSize = mf.sharedMesh ? Biggest(mf.sharedMesh.bounds.size) : 0.37f;
            float newSize = Mathf.Max(0.01f, Biggest(mesh.bounds.size));
            mf.sharedMesh = mesh;
            mr.sharedMaterials = new[] { ModMaterials.For("default") };
            R.Set(typeof(Item), it, "_mesh", mesh);

            // colisores no tamanho do modelo novo (pegar do chao, boiar, quicar)
            foreach (var col in R.Get<Collider[]>(typeof(Item), it, "_worldColliders") ?? new Collider[0])
            {
                if (!(col is BoxCollider bc)) continue;
                var local = InSpace(mesh.bounds, mf.transform, bc.transform);
                bc.center = local.center;
                bc.size = Vector3.Max(local.size, Vector3.one * 0.04f);
            }
            float k = newSize / Mathf.Max(0.01f, oldSize);
            if (R.Get<Collider>(typeof(Item), it, "_pickUpCollider") is SphereCollider pick)
            {
                pick.center = InSpace(mesh.bounds, mf.transform, pick.transform).center;
                pick.radius = Mathf.Max(0.15f, pick.radius * k);
            }
            // icone do inventario do mesmo tamanho que o da barbatana
            R.Set(typeof(Item), it, "_inventoryMeshScale", R.Get<float>(typeof(Item), it, "_inventoryMeshScale") * Mathf.Clamp(1f / k, 0.3f, 3f));
            Plugin.L.LogInfo($"[{tag}] {key}: modelo {model} ({newSize:0.00} m, barbatana {oldSize:0.00} m)");
        }

        private static float Biggest(Vector3 v) => Mathf.Max(v.x, Mathf.Max(v.y, v.z));

        /// <summary>Caixa 'b' (no espaco de 'from') no espaco local de 'to'.</summary>
        private static Bounds InSpace(Bounds b, Transform from, Transform to)
        {
            var m = to.worldToLocalMatrix * from.localToWorldMatrix;
            var r = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                r.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return r;
        }

        // ------------------------------------------------------------------ coleta (anfitriao)

        /// <summary>
        /// Anfitriao: cria 'count' doses do tempero em 'pos', com um pulinho para os lados (como o que sai de um bau).
        /// No cliente nao faz nada (quem cria item e o servidor; o cliente so pede por SpiceNet).
        /// </summary>
        internal static List<Item> Spawn(SpiceKind kind, Vector3 pos, int count)
        {
            var made = new List<Item>();
            if (!Server.Instance || !Server.Instance.IsServerInitialized || count <= 0) return made;
            var prefab = PrefabOf(kind);
            if (!prefab) { Plugin.L.LogWarning($"[tempero] {kind}: item nao registrado, nada criado"); return made; }
            for (int i = 0; i < count; i++)
            {
                var side = UnityEngine.Random.insideUnitCircle * 0.3f;
                var at = pos + new Vector3(side.x, 0.2f + 0.12f * i, side.y);
                var it = Object.Instantiate(prefab, at, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                Server.Instance.Spawn(it.gameObject);
                it.RigidbodySync.StartSimulateLocal();
                it.Rig.linearVelocity = new Vector3(side.x * 6f, 3f, side.y * 6f);
                made.Add(it);
            }
            Plugin.L.LogInfo($"[tempero] {count} x {kind} em {pos}");
            return made;
        }
    }
}
