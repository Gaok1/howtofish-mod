using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Visual proprio dos NPCs das ilhas do mod. O NPC continua sendo o clone do jogo (mesmo esqueleto "Character",
    /// mesmos scripts de fala/olhos/boca/IK); so as malhas mudam:
    ///  - o .htfm do NPC (axis "mesh") esta no espaco de malha do Character do jogo, skinado nos 18 ossos dele
    ///    (campo "bones" do arquivo, pesos "bw" por vertice);
    ///  - todas as malhas do boneco do jogo (Outfit, CharacterHead, Hat, Accessory) usam os mesmos 18 ossos e os
    ///    MESMOS bindposes (conferido nos refs exportados), entao a malha nova usa os ossos + bindposes do Outfit
    ///    do clone, com os indices de osso remapeados pelo nome;
    ///  - um SkinnedMeshRenderer novo ("ArqSkin") entra ao lado do Outfit e os renderers do jogo sao desligados
    ///    (ficam nos campos do NPC: o SetPlayerColors continua mexendo neles sem quebrar nada).
    /// </summary>
    internal static class NpcSkins
    {
        private const string SkinName = "ArqSkin";

        /// <summary>Ordem padrao dos ossos do Character (blender/ref/Character.json), caso o arquivo nao traga.</summary>
        private static readonly string[] DefaultBones =
        {
            "Body", "Head", "Eye_L", "Eye_R", "MouthUpper", "MouthLower", "ArmUpper_L", "ArmLower_L", "Hand_L",
            "ArmUpper_R", "ArmLower_R", "Hand_R", "LegUpper_L", "LegLower_L", "Foot_L", "LegUpper_R", "LegLower_R", "Foot_R",
        };

        private static readonly Dictionary<byte, string> ById = new Dictionary<byte, string>
        {
            { 200, "npc_pescadora" },
            { 201, "npc_siri" },
            { 202, "npc_velho_gelo" },
            { 203, "npc_pinguim" },
            { 204, "npc_capitao_caveira" },
            { 205, "npc_papagaio" },
            { 221, "npc_mecanico" }, // Helio Asa-Torta, oficina do aviao na Geleira
            { 218, "npc_pirata_21" }, { 219, "npc_pirata_21" }, { 220, "npc_pirata_21" }, // crupiê do 21, um por ilha
        };

        private static readonly Dictionary<string, string[]> BonesCache = new Dictionary<string, string[]>();
        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();

        public static string ModelFor(byte id) => ById.TryGetValue(id, out var f) ? f : null;

        /// <summary>Troca o visual do NPC clonado pelo modelo do mod. Qualquer falha deixa o visual do jogo.</summary>
        public static void Apply(GameObject npc, string modelFile)
        {
            if (!npc || string.IsNullOrEmpty(modelFile)) return;
            GameObject made = null;
            try
            {
                if (!Htfm.Exists(modelFile)) { Plugin.L.LogWarning($"[npc skin] {npc.name}: modelo {modelFile} ausente, fica o visual do jogo"); return; }
                if (npc.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(s => s.name == SkinName)) return;

                var mat = ModMaterials.For("default");
                if (!mat) { Plugin.L.LogWarning($"[npc skin] {npc.name}: material Default nao achado"); return; }

                var fileBones = ReadBones(modelFile);
                var src = PickSource(npc, fileBones);
                if (!src) { Plugin.L.LogWarning($"[npc skin] {npc.name}: nenhum SkinnedMeshRenderer no esqueleto Character"); return; }

                var bones = src.bones;
                var bindposes = Bindposes(src, bones, out bool computed);

                // indice do osso no arquivo -> indice no array de ossos do clone (pelo nome)
                int rootIdx = src.rootBone ? Array.IndexOf(bones, src.rootBone) : -1;
                if (rootIdx < 0) rootIdx = Mathf.Max(0, Index(bones, "Body"));
                var map = new int[fileBones.Length];
                int mapped = 0;
                var missing = new List<string>();
                for (int i = 0; i < fileBones.Length; i++)
                {
                    int j = Index(bones, fileBones[i]);
                    if (j < 0) j = Ancestor(npc.transform, bones, fileBones[i]);
                    if (j >= 0 && bones[j] && bones[j].name == fileBones[i]) mapped++;
                    else missing.Add(fileBones[i]);
                    map[i] = j >= 0 ? j : rootIdx;
                }

                var mesh = BuildMesh(modelFile, map, rootIdx, bindposes);

                // renderer novo ao lado do Outfit (mesmo pai/espaco), com os mesmos ossos
                var go = made = new GameObject(SkinName);
                go.layer = src.gameObject.layer;
                go.transform.SetParent(src.transform.parent, false);
                go.transform.localPosition = src.transform.localPosition;
                go.transform.localRotation = src.transform.localRotation;
                go.transform.localScale = src.transform.localScale;
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.bones = bones;
                smr.rootBone = src.rootBone ? src.rootBone : bones[rootIdx];
                smr.sharedMesh = mesh;
                smr.sharedMaterial = mat;
                smr.shadowCastingMode = src.shadowCastingMode;
                smr.receiveShadows = src.receiveShadows;
                smr.quality = SkinQuality.Bone4;
                smr.localBounds = LocalBounds(mesh, bindposes, rootIdx, src.localBounds);
                smr.updateWhenOffscreen = false;

                // esconde o boneco do jogo (corpo, cabeca, chapeu, acessorio e as maos separadas do IK)
                var hidden = new List<string>();
                foreach (var r in npc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r == smr || !r.enabled) continue;
                    r.enabled = false;
                    hidden.Add(r.name);
                }
                // sem renderers do jogo visiveis o Animator (se existir) nao pode parar por culling
                foreach (var a in npc.GetComponentsInChildren<Animator>(true)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                Plugin.L.LogInfo($"[npc skin] {npc.name}: {modelFile} ({mesh.vertexCount} vert, {mesh.triangles.Length / 3} tri), " +
                                 $"ossos {mapped}/{fileBones.Length} via '{src.name}'" + (computed ? " (bindposes calculados!)" : "") +
                                 (missing.Count > 0 ? $" faltando [{string.Join(",", missing)}]" : "") +
                                 $", escondidos [{string.Join(",", hidden)}]");
            }
            catch (Exception e)
            {
                if (made) UnityEngine.Object.Destroy(made);
                foreach (var r in npc.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.enabled = true;
                Plugin.L.LogError($"[npc skin] {npc.name}: {modelFile}: {e}");
            }
        }

        // ------------------------------------------------------------------ esqueleto

        /// <summary>Renderer do jogo cujos ossos/bindposes valem para o Character: o Outfit, senao o que tiver mais ossos com os nomes.</summary>
        private static SkinnedMeshRenderer PickSource(GameObject npc, string[] fileBones)
        {
            var all = npc.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(s => s && s.name != SkinName && s.bones != null && s.bones.Length > 0).ToList();
            var comp = npc.GetComponent<NPC>();
            var nf = comp ? R.Get<SkinnedMeshRenderer>(typeof(NPC), comp, "_outfit") : null;
            int Score(SkinnedMeshRenderer s) => fileBones.Count(b => Index(s.bones, b) >= 0);
            if (nf && all.Contains(nf) && Score(nf) == fileBones.Length) return nf;
            var outfit = all.FirstOrDefault(s => s.name == "Outfit" && Score(s) == fileBones.Length);
            if (outfit) return outfit;
            return all.OrderByDescending(Score).FirstOrDefault(s => Score(s) > 0);
        }

        /// <summary>Bindposes da malha do jogo (legiveis mesmo sem a malha ser legivel). Sem eles: calcula pela pose atual.</summary>
        private static Matrix4x4[] Bindposes(SkinnedMeshRenderer src, Transform[] bones, out bool computed)
        {
            computed = false;
            var bp = src.sharedMesh ? src.sharedMesh.bindposes : null;
            if (bp != null && bp.Length == bones.Length) return bp;
            computed = true;
            var res = new Matrix4x4[bones.Length];
            var m2w = src.transform.localToWorldMatrix;
            for (int i = 0; i < bones.Length; i++)
                res[i] = bones[i] ? bones[i].worldToLocalMatrix * m2w : Matrix4x4.identity;
            return res;
        }

        private static int Index(Transform[] bones, string name)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] && bones[i].name == name) return i;
            return -1;
        }

        /// <summary>Osso que nao esta no array do renderer: usa o ancestral mais proximo que esta.</summary>
        private static int Ancestor(Transform root, Transform[] bones, string name)
        {
            var t = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
            for (; t && t != root; t = t.parent)
            {
                int i = Array.IndexOf(bones, t);
                if (i >= 0) return i;
            }
            return -1;
        }

        /// <summary>Campo "bones" do .htfm (o HtfmFile nao tem): leitura em fluxo, pulando as listas grandes.</summary>
        internal static string[] ReadBones(string modelFile)
        {
            if (BonesCache.TryGetValue(modelFile, out var c)) return c;
            string[] res = null;
            try
            {
                using (var sr = new StreamReader(Path.Combine(Htfm.ModelsDir, modelFile + ".htfm")))
                using (var jr = new JsonTextReader(sr))
                {
                    while (jr.Read())
                    {
                        if (jr.TokenType != JsonToken.PropertyName || jr.Depth != 1) continue;
                        if ((string)jr.Value == "bones")
                        {
                            var list = new List<string>();
                            jr.Read();
                            while (jr.Read() && jr.TokenType != JsonToken.EndArray) list.Add(Convert.ToString(jr.Value));
                            res = list.ToArray();
                            break;
                        }
                        jr.Skip();
                    }
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"[npc skin] {modelFile}: nao li 'bones' ({e.Message}), uso a ordem padrao"); }
            if (res == null || res.Length == 0) res = DefaultBones;
            BonesCache[modelFile] = res;
            return res;
        }

        // ------------------------------------------------------------------ malha

        /// <summary>Junta as partes (ja carregadas pelo Htfm: dupla face, tangentes, UV1/UV2 de brilho) numa malha skinada.</summary>
        private static Mesh BuildMesh(string modelFile, int[] map, int rootIdx, Matrix4x4[] bindposes)
        {
            float sig = 0f;
            foreach (var m in bindposes) for (int k = 0; k < 16; k++) sig += m[k] * (k + 1);
            var key = $"{modelFile}|{string.Join(",", map)}|{bindposes.Length}|{sig:0.###}";
            if (MeshCache.TryGetValue(key, out var cached) && cached) return cached;

            var model = Htfm.Load(modelFile);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tans = new List<Vector4>();
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var bw = new List<BoneWeight>();
            var tris = new List<int>();
            var tmp2 = new List<Vector2>();
            foreach (var (_, pm) in model.Parts)
            {
                int b0 = verts.Count;
                int n = pm.vertexCount;
                verts.AddRange(pm.vertices);
                var pn = pm.normals; norms.AddRange(pn.Length == n ? pn : Enumerable.Repeat(Vector3.up, n));
                var pt = pm.tangents; tans.AddRange(pt.Length == n ? pt : Enumerable.Repeat(new Vector4(1, 0, 0, 1), n));
                AddUv(pm, 0, n, uv0, tmp2);
                AddUv(pm, 1, n, uv1, tmp2);
                AddUv(pm, 2, n, uv2, tmp2);
                var pw = pm.boneWeights;
                if (pw.Length == n)
                    foreach (var w in pw) bw.Add(Remap(w, map, rootIdx));
                else
                    for (int i = 0; i < n; i++) bw.Add(new BoneWeight { boneIndex0 = rootIdx, weight0 = 1f });
                foreach (var t in pm.triangles) tris.Add(b0 + t);
            }

            var mesh = new Mesh { name = "Arq_" + modelFile };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTangents(tans);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.SetTriangles(tris, 0);
            mesh.boneWeights = bw.ToArray();
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();
            MeshCache[key] = mesh;
            return mesh;
        }

        private static void AddUv(Mesh m, int ch, int n, List<Vector2> dst, List<Vector2> tmp)
        {
            tmp.Clear();
            m.GetUVs(ch, tmp);
            if (tmp.Count == n) dst.AddRange(tmp);
            else for (int i = 0; i < n; i++) dst.Add(Vector2.zero);
        }

        private static BoneWeight Remap(BoneWeight w, int[] map, int rootIdx)
        {
            int M(int i) => i >= 0 && i < map.Length ? map[i] : rootIdx;
            w.boneIndex0 = M(w.boneIndex0);
            w.boneIndex1 = M(w.boneIndex1);
            w.boneIndex2 = M(w.boneIndex2);
            w.boneIndex3 = M(w.boneIndex3);
            float s = w.weight0 + w.weight1 + w.weight2 + w.weight3;
            if (s <= 1e-5f) { w.boneIndex0 = rootIdx; w.weight0 = 1f; w.weight1 = w.weight2 = w.weight3 = 0f; }
            else if (Mathf.Abs(s - 1f) > 1e-3f) { w.weight0 /= s; w.weight1 /= s; w.weight2 /= s; w.weight3 /= s; }
            return w;
        }

        /// <summary>Caixa da malha no espaco do osso raiz (via bindpose), com folga para a animacao, unida a do Outfit.</summary>
        private static Bounds LocalBounds(Mesh mesh, Matrix4x4[] bindposes, int rootIdx, Bounds srcBounds)
        {
            var bp = rootIdx >= 0 && rootIdx < bindposes.Length ? bindposes[rootIdx] : Matrix4x4.identity;
            var bb = mesh.bounds;
            Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
            for (int c = 0; c < 8; c++)
            {
                var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                var p = bp.MultiplyPoint3x4(corner);
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
            }
            var res = new Bounds((mn + mx) * 0.5f, (mx - mn) * 1.5f);
            if (srcBounds.size.sqrMagnitude > 0f) res.Encapsulate(srcBounds);
            return res;
        }
    }
}
