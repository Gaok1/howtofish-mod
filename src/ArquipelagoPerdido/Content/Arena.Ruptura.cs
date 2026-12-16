using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    internal static partial class Arena
    {
        private static Transform oceanRoof;
        private static Fracture fracture;
        internal static bool OceanSplit => fracture != null && fracture.Open && oceanRoof
            && oceanRoof.GetComponent<MeshFilter>().sharedMesh != domeMesh;

        // A própria abóbada se parte. Cada célula leva seus triângulos com o UV do
        // oceano. Só as arestas que perderam o vizinho ganham uma crista luminosa.
        private sealed class Fracture
        {
            private const int Cells = 61;
            private readonly Vector3[] centers = new Vector3[Cells], shift = new Vector3[Cells];
            private readonly Quaternion[] turns = new Quaternion[Cells];
            private readonly float[] scale = new float[Cells];
            private readonly int[] cell;
            private readonly Vector3[] original, moved, edges;
            private readonly List<(int a, int b)> seams = new List<(int, int)>();
            private readonly Mesh roof, foam;
            private readonly Material light;

            public Fracture(Transform part)
            {
                roof = Object.Instantiate(domeMesh);
                roof.MarkDynamic();
                original = roof.vertices;
                moved = new Vector3[original.Length];
                part.GetComponent<MeshFilter>().sharedMesh = roof;
                // Distribuição espiral evita que todas as fendas convirjam no polo.
                var sites = new Vector3[Cells];
                for (int i = 0; i < Cells; i++)
                {
                    float y = 1 - (i + .5f) * 2 / Cells, r = Mathf.Sqrt(1 - y*y), a = i * 2.39996f;
                    sites[i] = new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
                }
                var count = new int[Cells];
                cell = new int[original.Length / 3];
                var pairs = new Dictionary<(Vector3, Vector3), int>();
                // MeshFix acrescenta a face reversa na segunda metade, com os mesmos vértices.
                int front = original.Length / 2;
                for (int i = 0; i < front; i += 3)
                {
                    var center = (original[i] + original[i+1] + original[i+2]) / 3;
                    var dir = new Vector3(center.x, (center.y-11)*2.1f, center.z).normalized;
                    int id = 0;
                    for (int j = 1; j < Cells; j++)
                        if (Vector3.Dot(dir, sites[j]) > Vector3.Dot(dir, sites[id])) id = j;
                    // Um par que divide a diagonal do mesmo quad sai junto.
                    if (i >= 3 && original[i].Equals(original[i-3]) && original[i+1].Equals(original[i-1]))
                        id = cell[i/3-1];
                    cell[i/3] = cell[(front+i)/3] = id;
                    centers[id] += center;
                    count[id]++;
                    for (int j = 0; j < 3; j++)
                    {
                        int a = i+j, b = i+(j+1)%3;
                        if (pairs.TryGetValue((original[b], original[a]), out int other))
                        {
                            if (cell[other/3] == id) continue;
                            seams.Add((a,b));
                            seams.Add((other, other/3*3 + (other%3+1)%3));
                        }
                        else pairs[(original[a], original[b])] = a;
                    }
                }
                for (int i = 0; i < Cells; i++) centers[i] /= Mathf.Max(1, count[i]);

                edges = new Vector3[4 * seams.Count];
                var uv = new Vector2[edges.Length];
                var tris = new int[6 * seams.Count];
                for (int i = 0; i < seams.Count; i++)
                {
                    int a = 4*i, t = 6*i;
                    uv[a] = new Vector2(0,0); uv[a+1] = new Vector2(.27f,0);
                    uv[a+2] = new Vector2(0,1); uv[a+3] = new Vector2(.27f,1);
                    tris[t] = a; tris[t+1] = a+1; tris[t+2] = a+2;
                    tris[t+3] = a+2; tris[t+4] = a+1; tris[t+5] = a+3;
                }
                foam = new Mesh { name = "Espuma nas fendas", vertices = edges, uv = uv, triangles = tris };
                foam.MarkDynamic();
                light = Energy(deckMats, streamMap, Color.white);
                Shell(part, foam.name, foam, light);
            }

            public void Tick(float t)
            {
                for (int i = 0; i < Cells; i++)
                {
                    var p = centers[i];
                    float delay = .52f * Mathf.Clamp01((49 - p.y) / 64) + .042f * (1 + Mathf.Cos(i*28));
                    float u = Mathf.Clamp01((t - delay) / .78f);
                    float k = u*u;
                    var axis = new Vector3(Mathf.Sin(i*7), .35f, Mathf.Cos(i*7));
                    turns[i] = Quaternion.AngleAxis(k * 68, axis);
                    shift[i] = p + new Vector3(p.z, 0, -p.x) * (.23f*k) - Vector3.up * (18*k);
                    scale[i] = (1 - .20f*u) * (1 - Mathf.SmoothStep(0,1,(u-.28f)/.72f));
                }
                for (int i = 0; i < moved.Length; i++)
                {
                    int id = cell[i/3];
                    moved[i] = shift[id] + turns[id] * ((original[i]-centers[id]) * scale[id]);
                }
                roof.vertices = moved;
                roof.RecalculateBounds();
                for (int i = 0; i < seams.Count; i++)
                {
                    var (a,b) = seams[i];
                    int id = cell[a/3];
                    var dir = Vector3.Cross(moved[b]-moved[a], moved[a]).normalized;
                    float width = Mathf.Min(1, (1-scale[id])*48) * 3.6f * scale[id];
                    var offset = dir * width;
                    edges[4*i] = moved[a]*.993f - offset; edges[4*i+1] = moved[b]*.993f - offset;
                    edges[4*i+2] = moved[a]*.993f + offset; edges[4*i+3] = moved[b]*.993f + offset;
                }
                foam.vertices = edges;
                foam.RecalculateBounds();
                light.SetTextureOffset("_BaseMap", new Vector2(t * 2,0));
                light.SetColor(BaseColor, new Color(1.1f, 2.2f, 2.7f, .98f));
            }

            public bool Open => foam && foam.bounds.size.sqrMagnitude > 1 && seams.Count > 0;

            public void Clear()
            {
                if (roof) Object.Destroy(roof);
                if (foam) Object.Destroy(foam);
            }
        }

        // A maré que abriu o convés agora o cobre de baixo para cima. Mesmo de
        // costas para o centro, o jogador vê a mesma orla passar por ele.
        private static void ReturnWave(float t)
        {
            if (undertow == null) return;
            var eye = Player.LocalPlayer.Camera.Cam.transform.position;
            float cut = 1 - Mathf.SmoothStep(0, 1, (t-.09f)/.79f);
            undertow.T.position = crest.T.position = eye;
            undertow.T.localScale = crest.T.localScale = Vector3.one * (5.2f - 3*t);
            undertow.Mat.SetColor(BaseColor, new Color(1.4f, 1.3f, 1.6f, .32f + .6f*t*t));
            undertow.Sky(3-3*t, cut);
            TraceEdge(undertow, -t*2, cut);
            deckSpray.Tick(3-2*t, 30, .8f * (1-cut));
        }

        private static void SplitOcean()
        {
            if (!oceanRoof || !domeMesh || fracture != null) return;
            fracture = new Fracture(oceanRoof);
            deckVoid.SetActive(true);
            undertow = new Surface(deckVoid.transform, "Vazante", Veil(deckMats, nightMap, Color.white), 24, inward: true);
            crest.T.gameObject.SetActive(false);
            deckVoid.transform.localPosition = Vector3.zero;
            deckNight.T.localRotation = Quaternion.Euler(68, 45, 0);
            deckNight.T.localScale = Vector3.one * 92;
            deckNight.Mat.SetColor(BaseColor, new Color(2.2f, 1.9f, 2.2f, 1));
        }
    }
}
