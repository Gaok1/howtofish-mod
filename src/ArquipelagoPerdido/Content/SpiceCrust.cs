using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: a marca do tempero no peixe, em todo cliente. Sal de Coral: graos finos cor-de-rosa, uns cintilando. Cristal
    /// Glacial: lascas de gelo espetadas e placas de geada, soltando um farelo frio. Pimenta Amaldicoada: flocos vermelhos
    /// e alguns verdes acesos (a cor da nevoa do Cemiterio), soltando faisca. Polvilhado de cima, como na hora em que caiu:
    /// a face virada para cima leva mais.
    ///
    /// Os pedacos saem da pose atual da malha (BakeMesh) e cada um fica preso ao osso mais perto daquele ponto da pele,
    /// entao seguem o peixe se debatendo. Uma malha por osso, com a paleta do jogo (UV) e o brilho pelo UV2. Sem malha que
    /// de para ler, os pontos saem da superficie dos colisores do peixe.
    ///
    /// Quem diz que o peixe e temperado e o anfitriao (SpiceNet.Seasoned). Peixe que este cliente ainda nao spawnou espera
    /// na fila (Pending) ate 15 s.
    /// </summary>
    internal sealed class SpiceCrust : MonoBehaviour
    {
        public SpiceKind Kind;
        /// <summary>Pedacos montados (0 = ainda nao montou ou nao achou a malha).</summary>
        public int Pieces;

        private Item item;
        private bool built;
        private float nextMote;
        private readonly List<(Transform bone, Vector3 local)> motes = new List<(Transform, Vector3)>();

        // ------------------------------------------------------------------ cores (paleta 32x32 do jogo)

        private static readonly Vector2 Rose = Vfx.Pal(30, 16);      // ffa1c8
        private static readonly Vector2 CoralPink = Vfx.Pal(29, 8);  // f0509b
        private static readonly Vector2 FrostWhite = Vfx.Pal(15, 24); // c0eaea
        private static readonly Vector2 Crimson = Vfx.Pal(0, 1);     // b30000
        private static readonly Vector2 Curse = Vfx.Pal(12, 0);      // 25ff4f, o verde da nevoa

        // ------------------------------------------------------------------ fila (cliente)

        private static readonly Dictionary<int, (SpiceKind kind, float at)> Pending = new Dictionary<int, (SpiceKind, float)>();
        private static readonly List<int> Done = new List<int>();
        private static Queue queue;

        private sealed class Queue : MonoBehaviour
        {
            private float next;

            private void Update()
            {
                if (Pending.Count == 0 || Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.5f;
                Done.Clear();
                foreach (var kv in Pending)
                {
                    var fish = FishSeasoning.ById(kv.Key);
                    if (fish) { Ensure(fish, kv.Value.kind); Done.Add(kv.Key); }
                    else if (Time.unscaledTime - kv.Value.at > 15f) Done.Add(kv.Key);
                }
                foreach (var id in Done) Pending.Remove(id);
            }
        }

        /// <summary>Cliente: o anfitriao disse que o peixe 'fishId' leva 'kind'. Monta a marca agora ou quando ele aparecer.</summary>
        internal static void Show(int fishId, SpiceKind kind)
        {
            var fish = FishSeasoning.ById(fishId);
            if (fish) { Ensure(fish, kind); return; }
            Pending[fishId] = (kind, Time.unscaledTime);
            if (queue) return;
            var go = new GameObject("ArqTemperoFila");
            DontDestroyOnLoad(go);
            queue = go.AddComponent<Queue>();
        }

        /// <summary>Poe a marca no peixe (uma so: a segunda chamada devolve a que ja existe). Monta no primeiro quadro ativo.</summary>
        internal static SpiceCrust Ensure(Item fish, SpiceKind kind)
        {
            if (!fish || fish.IsDestroying) return null;
            if (fish.TryGetComponent<SpiceCrust>(out var crust)) return crust;
            crust = fish.gameObject.AddComponent<SpiceCrust>();
            crust.Kind = kind;
            return crust;
        }

        /// <summary>Qa: tira a marca, como um cliente que entrou depois e ainda nao sabe do tempero.</summary>
        internal static void Forget(Item fish)
        {
            if (!fish || !fish.TryGetComponent<SpiceCrust>(out var crust)) return;
            foreach (var t in crust.holders) if (t) Destroy(t);
            Destroy(crust);
        }

        [HarmonyPatch(typeof(Server), nameof(Server.OnStopClient))]
        private static class ForgetOnStopClient
        {
            private static void Prefix() => Pending.Clear();
        }

        // ------------------------------------------------------------------ montagem

        private readonly List<GameObject> holders = new List<GameObject>();

        private void Start()
        {
            item = GetComponent<Item>();
            try { Build(); }
            catch (Exception e) { Plugin.L.LogWarning($"[tempero] marca {Kind}: {e.Message}"); }
            built = true;
            nextMote = Time.time + Random.Range(0.3f, 1.2f);
        }

        private struct Spot
        {
            public Vector3 P, N;
            public Transform Bone;
        }

        private void Build()
        {
            var spots = new List<Spot>();
            var r = MainRenderer();
            float area = r ? FromMesh(r, spots) : 0f;
            if (spots.Count == 0) area = FromColliders(spots);
            if (spots.Count == 0 || area <= 0f)
            {
                Plugin.L.LogWarning($"[tempero] marca {Kind}: peixe {name} sem malha nem colisor para os pedacos");
                return;
            }
            float span = Mathf.Sqrt(area); // lado de um quadrado com a area da pele: escala dos pedacos
            var groups = new Dictionary<Transform, Builder>();
            Builder For(Transform bone)
            {
                if (!groups.TryGetValue(bone, out var b)) groups[bone] = b = new Builder();
                return b;
            }

            switch (Kind)
            {
                case SpiceKind.Sal:
                {
                    int n = Mathf.Clamp(Mathf.RoundToInt(area * 520f), 40, 170);
                    float s = Mathf.Clamp(span * 0.018f, 0.005f, 0.035f);
                    for (int i = 0; i < n; i++)
                    {
                        var sp = spots[Random.Range(0, spots.Count)];
                        float roll = Random.value;
                        var uv = roll < 0.62f ? Rose : roll < 0.93f ? CoralPink : Vfx.Foam;
                        Grain(For(sp.Bone), sp, s * Random.Range(0.6f, 1.3f), uv, roll >= 0.93f || Random.value < 0.1f);
                    }
                    break;
                }
                case SpiceKind.Glacial:
                {
                    int n = Mathf.Clamp(Mathf.RoundToInt(area * 80f), 8, 32);
                    float h = Mathf.Clamp(span * 0.09f, 0.018f, 0.14f);
                    for (int i = 0; i < n; i++)
                    {
                        var sp = spots[Random.Range(0, spots.Count)];
                        float roll = Random.value;
                        Shard(For(sp.Bone), sp, h * Random.Range(0.5f, 1.15f), roll < 0.45f ? Vfx.Ice : Vfx.IceDeep, roll < 0.45f);
                    }
                    int frost = Mathf.Clamp(Mathf.RoundToInt(area * 90f), 8, 32);
                    float fr = Mathf.Clamp(span * 0.045f, 0.01f, 0.08f);
                    for (int i = 0; i < frost; i++)
                    {
                        var sp = spots[Random.Range(0, spots.Count)];
                        Frost(For(sp.Bone), sp, fr * Random.Range(0.6f, 1.2f), FrostWhite);
                    }
                    break;
                }
                default:
                {
                    int n = Mathf.Clamp(Mathf.RoundToInt(area * 300f), 28, 120);
                    float s = Mathf.Clamp(span * 0.04f, 0.01f, 0.06f);
                    for (int i = 0; i < n; i++)
                    {
                        var sp = spots[Random.Range(0, spots.Count)];
                        float roll = Random.value;
                        // o verde vai sem brilho: a emissao do jogo nao segue a paleta da cor e o verde aceso saia ciano
                        var uv = roll < 0.5f ? Crimson : roll < 0.8f ? Vfx.Red : Curse;
                        Flake(For(sp.Bone), sp, s * Random.Range(0.6f, 1.3f), uv, false);
                    }
                    break;
                }
            }

            int layer = r ? r.gameObject.layer : gameObject.layer;
            foreach (var kv in groups)
            {
                var holder = new GameObject("ArqTempero");
                holder.layer = layer;
                var t = holder.transform;
                t.SetParent(kv.Key, false);
                // o osso pode ter escala nao uniforme: o suporte desfaz a escala para os pedacos nao entortarem
                var ls = kv.Key.lossyScale;
                t.localScale = new Vector3(Inv(ls.x), Inv(ls.y), Inv(ls.z));
                var mf = holder.AddComponent<MeshFilter>();
                mf.sharedMesh = kv.Value.Build("ArqTempero_" + Kind, t);
                var mr = holder.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ModMaterials.Default;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                holders.Add(holder);
                Pieces += kv.Value.Count;
            }
            for (int i = 0; i < 8 && i < spots.Count; i++)
            {
                var sp = spots[Random.Range(0, spots.Count)];
                motes.Add((sp.Bone, sp.Bone.InverseTransformPoint(sp.P + sp.N * 0.01f)));
            }
        }

        private static float Inv(float v) => Mathf.Abs(v) > 1e-5f ? 1f / v : 1f;

        /// <summary>O maior renderer ligado do peixe (o corpo; o drip desligado fica de fora), sem contar a propria marca.</summary>
        private Renderer MainRenderer()
        {
            Renderer best = null;
            float bestSize = 0f;
            foreach (var r in GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.name == "ArqTempero") continue;
                bool ok = r is SkinnedMeshRenderer smr
                    ? (bool)smr.sharedMesh
                    : r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && (bool)mf.sharedMesh;
                if (!ok) continue;
                float size = r.bounds.size.sqrMagnitude;
                if (size > bestSize) { best = r; bestSize = size; }
            }
            return best;
        }

        /// <summary>Pontos da pele pela malha na pose atual. Devolve a area (m²) e enche 'spots' com ~400 pontos.</summary>
        private float FromMesh(Renderer r, List<Spot> spots)
        {
            Mesh mesh;
            Transform[] bones = null;
            bool baked = false;
            if (r is SkinnedMeshRenderer smr)
            {
                mesh = new Mesh();
                smr.BakeMesh(mesh);
                baked = true;
                bones = smr.bones;
            }
            else
            {
                mesh = r.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh.isReadable) return 0f;
            }
            try
            {
                var v = mesh.vertices;
                var tris = mesh.triangles;
                if (v.Length == 0 || tris.Length < 3) return 0f;
                var tr = r.transform;
                var world = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) world[i] = tr.TransformPoint(v[i]);
                // conferencia: a malha assada tem de cair dentro da caixa do renderer (senao a escala saiu errada)
                var box = r.bounds;
                box.Expand(box.size.magnitude * 0.5f + 0.05f);
                int outside = 0;
                for (int i = 0; i < world.Length; i += Mathf.Max(1, world.Length / 64)) if (!box.Contains(world[i])) outside++;
                if (outside > 6) return 0f;

                int triCount = tris.Length / 3;
                var cum = new float[triCount];
                float total = 0f, area = 0f;
                for (int k = 0; k < triCount; k++)
                {
                    var a = world[tris[3 * k]]; var b = world[tris[3 * k + 1]]; var c = world[tris[3 * k + 2]];
                    var cross = Vector3.Cross(b - a, c - a);
                    float ar = cross.magnitude * 0.5f;
                    area += ar;
                    // polvilhado de cima: face virada para cima pesa mais, a de baixo quase nada
                    float up = ar > 1e-9f ? Vector3.Dot(cross / (ar * 2f), Vector3.up) : 0f;
                    total += ar * (0.15f + Mathf.Max(0f, up) * 1.6f);
                    cum[k] = total;
                }
                if (total <= 0f) return 0f;
                for (int i = 0; i < 400; i++)
                {
                    int k = Array.BinarySearch(cum, Random.value * total);
                    if (k < 0) k = ~k;
                    k = Mathf.Clamp(k, 0, triCount - 1);
                    var a = world[tris[3 * k]]; var b = world[tris[3 * k + 1]]; var c = world[tris[3 * k + 2]];
                    float u = Random.value, w = Random.value;
                    if (u + w > 1f) { u = 1f - u; w = 1f - w; }
                    var p = a + (b - a) * u + (c - a) * w;
                    var n = Vector3.Cross(b - a, c - a).normalized;
                    spots.Add(new Spot { P = p, N = n, Bone = Nearest(bones, p) ?? tr });
                }
                return area;
            }
            finally
            {
                if (baked) Destroy(mesh);
            }
        }

        private static Transform Nearest(Transform[] bones, Vector3 p)
        {
            if (bones == null) return null;
            Transform best = null;
            float bestD = float.MaxValue;
            foreach (var b in bones)
            {
                if (!b) continue;
                float d = (b.position - p).sqrMagnitude;
                if (d < bestD) { best = b; bestD = d; }
            }
            return best;
        }

        /// <summary>Sem malha legivel: pontos na superficie dos colisores do corpo (caixa, capsula, esfera).</summary>
        private float FromColliders(List<Spot> spots)
        {
            Collider[] cols = null;
            try { cols = R.Get<Collider[]>(typeof(Item), item, "_worldColliders"); } catch { }
            if (cols == null || cols.Length == 0) cols = GetComponentsInChildren<Collider>(false);
            var usable = new List<Collider>();
            float area = 0f;
            foreach (var c in cols)
            {
                if (!c || c.isTrigger || !(c is BoxCollider || c is CapsuleCollider || c is SphereCollider)) continue;
                usable.Add(c);
                var s = c.bounds.size;
                area += 2f * (s.x * s.y + s.y * s.z + s.x * s.z) * 0.8f;
            }
            if (usable.Count == 0) return 0f;
            for (int i = 0; i < 400; i++)
            {
                var c = usable[Random.Range(0, usable.Count)];
                var center = c.bounds.center;
                var dir = Random.onUnitSphere;
                if (dir.y < 0f && Random.value < 0.75f) dir.y = -dir.y; // polvilhado de cima
                var p = c.ClosestPoint(center + dir * (c.bounds.extents.magnitude * 2f + 0.1f));
                var n = (p - center).sqrMagnitude > 1e-6f ? (p - center).normalized : Vector3.up;
                spots.Add(new Spot { P = p, N = n, Bone = c.transform });
            }
            return area;
        }

        // ------------------------------------------------------------------ pedacos (no espaco do mundo; o Builder passa ao suporte)

        private static Vector3 Tangent(Vector3 n)
        {
            var t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            return Quaternion.AngleAxis(Random.Range(0f, 360f), n) * t;
        }

        /// <summary>Grao de sal: cubinho meio enterrado na pele, girado a esmo.</summary>
        private static void Grain(Builder b, Spot sp, float s, Vector2 uv, bool glow)
        {
            var center = sp.P + sp.N * (s * 0.25f);
            var rot = Random.rotationUniform;
            var ext = new Vector3(s * Random.Range(0.8f, 1.2f), s * Random.Range(0.8f, 1.2f), s * Random.Range(0.8f, 1.2f)) * 0.5f;
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
                c[i] = center + rot * new Vector3((i & 1) == 0 ? -ext.x : ext.x, (i & 2) == 0 ? -ext.y : ext.y, (i & 4) == 0 ? -ext.z : ext.z);
            int[][] faces = { new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 } };
            foreach (var f in faces) b.Quad(c[f[0]], c[f[1]], c[f[2]], c[f[3]], center, uv, glow);
            b.Count++;
        }

        /// <summary>Lasca de gelo: piramide de base triangular espetada para fora, meio torta.</summary>
        private static void Shard(Builder b, Spot sp, float h, Vector2 uv, bool glow)
        {
            var dir = Vector3.Slerp(sp.N, Random.onUnitSphere, Random.Range(0f, 0.3f));
            if (Vector3.Dot(dir, sp.N) < 0.4f) dir = sp.N;
            dir.Normalize();
            float w = h * Random.Range(0.22f, 0.34f);
            var t = Tangent(dir);
            var bt = Vector3.Cross(dir, t);
            var root = sp.P - dir * (w * 0.6f);
            var apex = sp.P + dir * h;
            var basePts = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float ang = i * Mathf.PI * 2f / 3f + Random.Range(-0.3f, 0.3f);
                basePts[i] = root + (t * Mathf.Cos(ang) + bt * Mathf.Sin(ang)) * w * Random.Range(0.8f, 1.15f);
            }
            var inside = (basePts[0] + basePts[1] + basePts[2] + apex) * 0.25f;
            for (int i = 0; i < 3; i++) b.Tri(basePts[i], basePts[(i + 1) % 3], apex, inside, uv, glow);
            b.Tri(basePts[0], basePts[1], basePts[2], inside, uv, glow);
            b.Count++;
        }

        /// <summary>Placa de geada: hexagono torto, rente a pele.</summary>
        private static void Frost(Builder b, Spot sp, float r, Vector2 uv)
        {
            var c = sp.P + sp.N * (r * 0.06f + 0.001f);
            var t = Tangent(sp.N);
            var bt = Vector3.Cross(sp.N, t);
            var ring = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = i * Mathf.PI / 3f;
                ring[i] = c + (t * Mathf.Cos(ang) + bt * Mathf.Sin(ang)) * r * Random.Range(0.65f, 1f);
            }
            var below = c - sp.N;
            for (int i = 0; i < 6; i++) b.Tri(c, ring[i], ring[(i + 1) % 6], below, uv, false);
            b.Count++;
        }

        /// <summary>Floco de pimenta: lasca chata de 5 pontas, levemente inclinada, com as duas faces.</summary>
        private static void Flake(Builder b, Spot sp, float s, Vector2 uv, bool glow)
        {
            var n = Vector3.Slerp(sp.N, Random.onUnitSphere, Random.Range(0f, 0.25f));
            if (Vector3.Dot(n, sp.N) < 0.5f) n = sp.N;
            n.Normalize();
            var c = sp.P + sp.N * (s * 0.12f + 0.001f);
            var t = Tangent(n);
            var bt = Vector3.Cross(n, t);
            var ring = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                float ang = i * Mathf.PI * 2f / 5f + Random.Range(-0.4f, 0.4f);
                ring[i] = c + (t * Mathf.Cos(ang) + bt * Mathf.Sin(ang)) * s * Random.Range(0.35f, 0.6f);
            }
            var under = -n * (s * 0.06f);
            for (int i = 0; i < 5; i++)
            {
                b.Tri(c, ring[i], ring[(i + 1) % 5], c - n, uv, glow);
                b.Tri(c + under, ring[(i + 1) % 5] + under, ring[i] + under, c + n, uv, glow);
            }
            b.Count++;
        }

        /// <summary>Malha de um osso: triangulos chapados com a cor da paleta e, nos acesos, a emissao no UV2.</summary>
        private sealed class Builder
        {
            public int Count;
            private readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>(), em = new List<Vector2>();
            private readonly List<int> t = new List<int>();

            /// <summary>Triangulo com a face para fora de 'inside' (o giro dos vertices se acerta sozinho).</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Vector2 color, bool glow)
            {
                var nrm = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(nrm, (a + b + c) / 3f - inside) < 0f) { (b, c) = (c, b); nrm = -nrm; }
                nrm.Normalize();
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                for (int k = 0; k < 3; k++) { n.Add(nrm); uv.Add(color); em.Add(glow ? color : Vector2.zero); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Vector2 color, bool glow)
            {
                Tri(a, b, c, inside, color, glow);
                Tri(a, c, d, inside, color, glow);
            }

            /// <summary>Passa do mundo para o espaco do suporte e monta a malha com os canais que o shader do jogo espera.</summary>
            public Mesh Build(string name, Transform space)
            {
                var m = new Mesh { name = name };
                var lv = new Vector3[v.Count];
                var ln = new Vector3[n.Count];
                for (int i = 0; i < v.Count; i++)
                {
                    lv[i] = space.InverseTransformPoint(v[i]);
                    ln[i] = space.InverseTransformDirection(n[i]);
                }
                if (lv.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.vertices = lv;
                m.normals = ln;
                var half = new Vector2[lv.Length];
                var tan = new Vector4[lv.Length];
                for (int i = 0; i < lv.Length; i++) { half[i] = new Vector2(0.5f, 0.5f); tan[i] = new Vector4(1f, 0f, 0f, 1f); }
                m.SetUVs(0, uv);
                m.SetUVs(1, half);
                m.SetUVs(2, em);
                m.tangents = tan;
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        // ------------------------------------------------------------------ vida (farelo, faisca, brilho)

        private void Update()
        {
            if (!built || motes.Count == 0 || Time.time < nextMote) return;
            nextMote = Time.time + Kind switch
            {
                SpiceKind.Sal => Random.Range(1.2f, 2.4f),
                SpiceKind.Glacial => Random.Range(0.9f, 1.8f),
                _ => Random.Range(0.45f, 1.1f),
            };
            if (!item || item.IsDestroying || item.IsInInventory) return;
            var cam = Camera.main;
            if (!cam || (cam.transform.position - transform.position).sqrMagnitude > 18f * 18f) return;
            var (bone, local) = motes[Random.Range(0, motes.Count)];
            if (!bone) return;
            var at = bone.TransformPoint(local);
            switch (Kind)
            {
                case SpiceKind.Sal: // um grao cintila e salta
                    Vfx.Burst(at, Vfx.White, 1, 0.08f, 0.2f, 0.25f, 0.45f, 0.012f, 0.4f, true, 1f, 1f);
                    break;
                case SpiceKind.Glacial: // farelo de gelo caindo devagar
                    Vfx.Burst(at, Vfx.Ice, Random.Range(1, 3), 0.03f, 0.12f, 0.6f, 1.1f, 0.012f, 0.35f, true, 0f, 1f);
                    break;
                default: // faisca subindo: brasa acesa ou cisco verde da maldicao (sem brilho, pelo mesmo motivo dos flocos)
                    bool ember = Random.value < 0.6f;
                    Vfx.Burst(at, ember ? Vfx.Orange : Curse, 1, 0.25f, 0.5f, 0.35f, 0.7f, 0.014f, -0.8f, ember, 1f, 2f);
                    break;
            }
        }
    }
}
