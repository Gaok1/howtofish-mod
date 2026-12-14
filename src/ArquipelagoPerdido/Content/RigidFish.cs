using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: troca de modelo nos peixes rigidos do jogo (MeshFilter + MeshRenderer, sem ossos): o Ourico (Sea Urchin, base
    /// da Estrela e do Baiacu-Mina) e o Estiloso (Dripper, base do Patinador: corpo DripFish + tenis ShoeL/ShoeR, todos no
    /// mesmo espaco e origem). Os .htfm vem no espaco da malha (axis "mesh", escala 1) e entram direto no sharedMesh.
    ///
    /// Ourico: o objeto da malha fica sob um no que ja gira -90 graus em X e gira mais -90 ele mesmo (o ourico e uma bola,
    /// tanto faz). Aqui ele volta a identidade, para o z da malha (dorso da estrela) apontar para cima. O visual vai num
    /// filho (VisName) e o colisor fica no objeto original: o giro da estrela e o inchaco do baiacu mexem so no visual.
    /// </summary>
    internal static class RigidFish
    {
        internal const string VisName = "ArqVis";

        /// <summary>Partes que vao numa malha propria do prefab (MeshFilter de mesmo nome), e nao no corpo.</summary>
        private static readonly Dictionary<string, string> PartTargets = new Dictionary<string, string>
        {
            { "patim_e", "ShoeL" }, // patins de gelo no lugar do tenis do Estiloso (lado +y da malha)
            { "patim_d", "ShoeR" },
        };

        private static bool Hidden(CreatureDef d, string part) => d.Hidden != null && Array.IndexOf(d.Hidden, part) >= 0;

        public static bool Apply(Creature c, CreatureDef d, string file)
        {
            var normalGo = R.Get<GameObject>(typeof(Creature), c, "_disableOnShiny");
            var dripGo = R.Get<GameObject>(typeof(Creature), c, "_enableOnShiny");
            if (!normalGo || !normalGo.GetComponent<MeshFilter>() || !normalGo.GetComponent<MeshRenderer>()) return false;
            var model = Htfm.Load(file);
            var dripModel = d.Drip && Htfm.Exists(file + "_drip") ? Htfm.Load(file + "_drip") : model;
            var renderers = R.Get<List<Renderer>>(typeof(Item), c, "_renderers");
            var oldIcon = R.Get<Mesh>(typeof(Item), c, "_mesh");
            bool vis = d.BaseName == "Sea Urchin";

            var body = Fill(normalGo, model, d, renderers, vis);
            var dripBody = dripGo && dripGo.GetComponent<MeshFilter>() && dripGo.GetComponent<MeshRenderer>()
                ? Fill(dripGo, dripModel, d, renderers, vis) : body;

            // patins: malha propria, a mesma no normal e no drip (os tenis do Estiloso tambem sao os mesmos nos dois)
            var filters = c.GetComponentsInChildren<MeshFilter>(true);
            foreach (var (p, _) in model.Parts)
            {
                if (!PartTargets.TryGetValue(p.name, out var target)) continue;
                var mf = filters.FirstOrDefault(m => m.name == target);
                if (!mf) { Plugin.L.LogWarning($"[peixes] {d.Key}: {target} nao achado para {p.name}"); continue; }
                var part = p;
                var pm = ModContent.BuildMesh(model, null, 1f, out var pmats, x => x == part);
                pm.name = "Arq_" + p.name;
                mf.sharedMesh = pm;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr) mr.sharedMaterials = pmats.Select(k => ModContent.FishMaterial(k, d)).ToArray();
            }

            // icone (inventario/diario): o peixe inteiro numa submalha so, com os patins e sem as partes escondidas
            var icon = ModContent.Flat(ModContent.BuildMesh(model, null, 1f, out _, p => !Hidden(d, p.name)));
            icon.name = "Arq_" + file;
            var dripIcon = icon;
            if (dripModel != model)
            {
                // o drip do Patinador repete os patins (o tenis e o mesmo objeto no normal e no drip)
                dripIcon = ModContent.Flat(ModContent.BuildMesh(dripModel, null, 1f, out _, p => !Hidden(d, p.name)));
                dripIcon.name = "Arq_" + file + "_drip";
            }
            R.Set(typeof(Item), c, "_mesh", icon);
            R.Set(typeof(Creature), c, "_dripMesh", dripIcon);

            // tamanho no inventario: o do jogo foi ajustado para a malha do peixe base
            if (oldIcon)
            {
                float was = MaxDim(oldIcon.bounds), now = MaxDim(icon.bounds);
                if (was > 0.01f && now > 0.01f)
                {
                    var inv = R.Get<float>(typeof(Item), c, "_inventoryMeshScale");
                    R.Set(typeof(Item), c, "_inventoryMeshScale", inv * Mathf.Clamp(was / now, 0.25f, 1.25f));
                }
            }
            if (vis) R.Set(typeof(Item), c, "_modelHeight", Mathf.Max(0.05f, body.bounds.size.z));
            Plugin.L.LogInfo($"[peixes] {d.Key}: modelo rigido em {normalGo.name}/{(dripGo ? dripGo.name : "-")} " +
                             $"({body.vertexCount} / {dripBody.vertexCount} vertices)");
            return true;
        }

        /// <summary>Poe o corpo (todas as partes que nao sao patins nem escondidas) no MeshFilter do objeto.</summary>
        private static Mesh Fill(GameObject go, HtfmModel model, CreatureDef d, List<Renderer> renderers, bool vis)
        {
            var mf = go.GetComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            var mesh = ModContent.BuildMesh(model, null, 1f, out var kinds, p => !PartTargets.ContainsKey(p.name) && !Hidden(d, p.name));
            mesh.name = "Arq_" + model.Name;
            var mats = kinds.Select(k => ModContent.FishMaterial(k, d)).ToArray();
            if (!vis)
            {
                mf.sharedMesh = mesh;
                mr.sharedMaterials = mats;
                return mesh;
            }

            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var v = new GameObject(VisName) { layer = go.layer };
            v.transform.SetParent(go.transform, false);
            var nr = AddRenderer(v, mesh, mats, mr, true);
            int i = renderers.IndexOf(mr);
            if (i >= 0) renderers[i] = nr;
            else renderers.Add(nr);

            // partes escondidas (os chifres da mina): renderer proprio, filho do visual (incha junto), desligado
            foreach (var (p, _) in model.Parts)
            {
                if (!Hidden(d, p.name)) continue;
                var part = p;
                var hm = ModContent.BuildMesh(model, null, 1f, out var hk, x => x == part);
                hm.name = "Arq_" + p.name;
                var h = new GameObject(p.name) { layer = go.layer };
                h.transform.SetParent(v.transform, false);
                renderers.Add(AddRenderer(h, hm, hk.Select(k => ModContent.FishMaterial(k, d)).ToArray(), mr, false));
            }
            Object.DestroyImmediate(mr);
            Object.DestroyImmediate(mf);
            return mesh;
        }

        private static MeshRenderer AddRenderer(GameObject go, Mesh mesh, Material[] mats, MeshRenderer like, bool on)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = like.shadowCastingMode;
            r.receiveShadows = like.receiveShadows;
            r.enabled = on;
            return r;
        }

        private static float MaxDim(Bounds b) => Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));

        // ------------------------------------------------------------------ colisores (usados pelas assinaturas)

        /// <summary>Visual (VisName) do objeto do corpo normal e do drip.</summary>
        internal static Transform[] Visuals(Creature c) =>
            c.GetComponentsInChildren<Transform>(true).Where(t => t.name == VisName).ToArray();

        /// <summary>Caixa (no espaco de "space") que contem os limites da malha de "mesh", que esta em "from".</summary>
        internal static Bounds BoundsIn(Transform space, Transform from, Bounds mesh)
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = -min;
            for (int i = 0; i < 8; i++)
            {
                var corner = mesh.center + Vector3.Scale(mesh.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = space.InverseTransformPoint(from.TransformPoint(corner));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }

        /// <summary>Troca um colisor do mundo (lista _worldColliders do item) por outro, mantendo o material de fisica.</summary>
        internal static void ReplaceWorldCollider(Item item, Collider old, Collider now)
        {
            var cols = R.Get<Collider[]>(typeof(Item), item, "_worldColliders");
            now.sharedMaterial = old.sharedMaterial;
            now.isTrigger = old.isTrigger;
            int i = Array.IndexOf(cols, old);
            if (i >= 0) cols[i] = now;
            else R.Set(typeof(Item), item, "_worldColliders", cols.Concat(new[] { now }).ToArray());
            Object.DestroyImmediate(old);
        }

        /// <summary>Acrescenta um colisor a lista do item (o ItemManager registra no Awake: tiro e explosao acham o peixe).</summary>
        internal static void AddWorldCollider(Item item, Collider col)
        {
            var cols = R.Get<Collider[]>(typeof(Item), item, "_worldColliders");
            if (cols.Length > 0) col.sharedMaterial = cols[0].sharedMaterial;
            R.Set(typeof(Item), item, "_worldColliders", cols.Concat(new[] { col }).ToArray());
        }

        /// <summary>Caixa de pegar/mirar do item (gatilho na raiz) cobrindo os limites dados (espaco da raiz).</summary>
        internal static void FitPickUp(Item item, Bounds rootSpace, float grow = 1.05f)
        {
            if (!(R.Get<Collider>(typeof(Item), item, "_pickUpCollider") is BoxCollider pick)) return;
            pick.center = rootSpace.center;
            pick.size = Vector3.Max(rootSpace.size * grow, Vector3.one * 0.08f);
        }
    }
}
