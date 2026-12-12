using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArquipelagoPerdido.Assets
{
    /// <summary>Formato .htfm exportado pelo Blender (blender/htflib.py). Coordenadas ja no espaco do Unity.</summary>
    internal sealed class HtfmFile
    {
        public int version;
        public string axis;
        public List<HtfmPart> parts;
        public Dictionary<string, HtfmMarker> markers;
        public HtfmBounds bounds;
        public string @base;
        public float length;
    }

    internal sealed class HtfmPart
    {
        public string name;
        public string material;   // level | default | windy | glow | glass (vidro/gelo do jogo)
        public string collider;   // mesh | box | none
        public float[] v, n, uv, bw;
        public int[] t;
    }

    internal sealed class HtfmMarker
    {
        public float[] pos;
        public float rotY;
        public Vector3 Pos => new Vector3(pos[0], pos[1], pos[2]);
        public Quaternion Rot => Quaternion.Euler(0f, rotY, 0f);
    }

    internal sealed class HtfmBounds
    {
        public float[] min, max;
    }

    /// <summary>Modelo carregado: uma malha por parte + marcadores.</summary>
    internal sealed class HtfmModel
    {
        public string Name;
        public HtfmFile Raw;
        public readonly List<(HtfmPart part, Mesh mesh)> Parts = new List<(HtfmPart, Mesh)>();
        public Dictionary<string, HtfmMarker> Markers => Raw.markers ?? new Dictionary<string, HtfmMarker>();

        public bool TryMarker(string name, out HtfmMarker m) => Markers.TryGetValue(name, out m);

        /// <summary>Junta todas as partes numa malha so (opcionalmente escalada). Usado em peixes/armas.</summary>
        public Mesh Combined(float scale = 1f, string onlyMaterial = null, bool keepWeights = true)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var tris = new List<int>();
            var glow = new List<bool>();
            bool hasW = keepWeights;
            foreach (var (p, _) in Parts)
            {
                if (onlyMaterial != null && p.material != onlyMaterial) continue;
                if (p.bw == null) hasW = false;
            }
            foreach (var (p, _) in Parts)
            {
                if (onlyMaterial != null && p.material != onlyMaterial) continue;
                int b = verts.Count;
                int n = p.v.Length / 3;
                for (int i = 0; i < n; i++)
                {
                    verts.Add(new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]) * scale);
                    norms.Add(p.n != null ? new Vector3(p.n[3 * i], p.n[3 * i + 1], p.n[3 * i + 2]) : Vector3.up);
                    uvs.Add(p.uv != null ? new Vector2(p.uv[2 * i], p.uv[2 * i + 1]) : Vector2.zero);
                    if (hasW) weights.Add(Bw(p.bw, i));
                    glow.Add(p.material == "glow");
                }
                foreach (var ti in p.t) tris.Add(b + ti);
            }
            var m = new Mesh { name = Name + (onlyMaterial ?? "") };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            if (hasW && weights.Count == verts.Count) m.boneWeights = weights.ToArray();
            MeshFix.Finish(m, glow);
            m.RecalculateBounds();
            return m;
        }

        internal static BoneWeight Bw(float[] bw, int i)
        {
            int o = i * 8;
            return new BoneWeight
            {
                boneIndex0 = (int)bw[o], boneIndex1 = (int)bw[o + 1], boneIndex2 = (int)bw[o + 2], boneIndex3 = (int)bw[o + 3],
                weight0 = bw[o + 4], weight1 = bw[o + 5], weight2 = bw[o + 6], weight3 = bw[o + 7],
            };
        }
    }

    internal static class Htfm
    {
        private static readonly Dictionary<string, HtfmModel> Cache = new Dictionary<string, HtfmModel>();

        public static string ModelsDir => Path.Combine(Plugin.Dir, "models");

        public static bool Exists(string name) => File.Exists(Path.Combine(ModelsDir, name + ".htfm"));

        public static HtfmModel Load(string name)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            var path = Path.Combine(ModelsDir, name + ".htfm");
            HtfmFile raw;
            using (var sr = new StreamReader(path))
            using (var jr = new JsonTextReader(sr))
                raw = new JsonSerializer().Deserialize<HtfmFile>(jr);
            var model = new HtfmModel { Name = name, Raw = raw };
            foreach (var p in raw.parts)
            {
                int n = p.v.Length / 3;
                var verts = new Vector3[n];
                var norms = new Vector3[n];
                var uvs = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    verts[i] = new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]);
                    if (p.n != null) norms[i] = new Vector3(p.n[3 * i], p.n[3 * i + 1], p.n[3 * i + 2]);
                    if (p.uv != null) uvs[i] = new Vector2(p.uv[2 * i], p.uv[2 * i + 1]);
                }
                var tris = p.t;
                BoneWeight[] w = null;
                if (p.bw != null)
                {
                    w = new BoneWeight[n];
                    for (int i = 0; i < n; i++) w[i] = HtfmModel.Bw(p.bw, i);
                }
                if (p.n == null) norms = null;
                // terreno (level) e solido; o resto pode ter faces finas de um lado so
                if (p.material != "level") MeshFix.DoubleSide(ref verts, ref norms, ref uvs, ref tris, ref w);
                var m = new Mesh { name = name + "/" + p.name };
                if (verts.Length > 65000) m.indexFormat = IndexFormat.UInt32;
                m.vertices = verts;
                if (norms != null) m.normals = norms;
                m.uv = uvs;
                m.triangles = tris;
                if (norms == null) m.RecalculateNormals();
                MeshFix.Finish(m, allGlow: p.material == "glow");
                if (w != null) m.boneWeights = w;
                m.RecalculateBounds();
                model.Parts.Add((p, m));
            }
            Cache[name] = model;
            Plugin.L.LogInfo($"[htfm] {name}: {raw.parts.Count} partes, {raw.markers?.Count ?? 0} marcadores");
            return model;
        }

        /// <summary>Instancia um modelo estatico (ilhas, props) como filhos de 'parent'.</summary>
        public static GameObject Spawn(HtfmModel model, Transform parent, int layer = -1)
        {
            var root = new GameObject(model.Name);
            root.transform.SetParent(parent, false);
            foreach (var (p, mesh) in model.Parts)
            {
                var go = new GameObject(p.name);
                go.transform.SetParent(root.transform, false);
                if (layer >= 0) go.layer = layer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ModMaterials.For(p.material);
                switch (p.collider)
                {
                    case "mesh":
                        go.AddComponent<MeshCollider>().sharedMesh = mesh;
                        break;
                    case "box":
                        var bc = go.AddComponent<BoxCollider>();
                        bc.center = mesh.bounds.center;
                        bc.size = mesh.bounds.size;
                        break;
                }
            }
            return root;
        }
    }
}
