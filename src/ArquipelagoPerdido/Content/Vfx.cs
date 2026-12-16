using System;
using System.Collections;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Efeitos feitos por codigo, no estilo do jogo (malha low poly com a paleta e emissao pelo UV2, que o bloom do jogo
    /// acende): raio ramificado que treme e pisca, clarao de luz, anel de onda no chao, estilhacos/faiscas e rastro.
    /// Tudo e so visual e local: quem chama e o cliente, a partir de um evento que ja chegou pela rede.
    /// </summary>
    internal static class Vfx
    {
        // ------------------------------------------------------------------ paleta (32x32; coluna, linha a partir do topo)

        public static Vector2 Pal(int col, int row) => new Vector2((col + 0.5f) / 32f, 1f - (row + 0.5f) / 32f);

        public static readonly Vector2 Mint = Pal(13, 16);    // aparição do Espectro
        public static readonly Vector2 Cyan = Pal(16, 16);     // a1ffff: raio do tridente
        public static readonly Vector2 Yellow = Pal(8, 16);    // ffffa1: raio da Jamanta
        public static readonly Vector2 Ice = Pal(17, 16);      // a1f7ff
        public static readonly Vector2 IceDeep = Pal(17, 8);   // 50d2f0
        public static readonly Vector2 White = Pal(31, 0);
        public static readonly Vector2 Foam = Pal(31, 1);      // eeeeee
        public static readonly Vector2 Red = Pal(0, 8);        // f05050
        public static readonly Vector2 Orange = Pal(6, 0);     // ffab00
        public static readonly Vector2 Sea = Pal(18, 8);       // 50b6f0

        public static int Bolts, Rings, Bursts, Flashes, Trails; // contadores para o teste

        // ------------------------------------------------------------------ infraestrutura

        private sealed class Runner : MonoBehaviour { }
        private static Runner _runner;

        private static Runner Run
        {
            get
            {
                if (_runner) return _runner;
                var go = new GameObject("ArqVfx");
                Object.DontDestroyOnLoad(go);
                _runner = go.AddComponent<Runner>();
                return _runner;
            }
        }

        public static void After(float delay, Action a)
        {
            if (delay <= 0f) { Safe(a); return; }
            Run.StartCoroutine(AfterRun(delay, a));
        }

        private static IEnumerator AfterRun(float delay, Action a)
        {
            yield return new WaitForSeconds(delay);
            Safe(a);
        }

        private static void Safe(Action a)
        {
            try { a(); } catch (Exception e) { Plugin.L.LogWarning("[vfx] " + e.Message); }
        }

        internal static GameObject MeshObject(string name, out Mesh mesh)
        {
            var go = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ModMaterials.Default;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>Monta a malha com os canais que o shader do jogo espera. 'glow' = brilha (emissao na mesma cor).</summary>
        internal static void Fill(Mesh m, List<Vector3> v, List<Vector3> n, List<int> t, Vector2 uv, bool glow)
        {
            m.Clear();
            if (v.Count == 0) return;
            m.SetVertices(v);
            m.SetNormals(n);
            int c = v.Count;
            var uv0 = new Vector2[c]; var uv1 = new Vector2[c]; var uv2 = new Vector2[c]; var tan = new Vector4[c];
            var half = new Vector2(0.5f, 0.5f);
            var em = glow ? uv : Vector2.zero;
            var tg = new Vector4(1f, 0f, 0f, 1f);
            for (int i = 0; i < c; i++) { uv0[i] = uv; uv1[i] = half; uv2[i] = em; tan[i] = tg; }
            m.SetUVs(0, uv0);
            m.SetUVs(1, uv1);
            m.SetUVs(2, uv2);
            m.tangents = tan;
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
        }

        private static Vector3 Perp(Vector3 dir)
        {
            var p = Vector3.Cross(dir, Vector3.up);
            if (p.sqrMagnitude < 1e-4f) p = Vector3.Cross(dir, Vector3.right);
            return p.normalized;
        }

        // ------------------------------------------------------------------ raio

        /// <summary>Linha quebrada entre a e b por deslocamento do ponto medio (forma de raio).</summary>
        private static List<Vector3> Fractal(Vector3 a, Vector3 b, float amp, int levels)
        {
            var pts = new List<Vector3> { a, b };
            for (int l = 0; l < levels; l++)
            {
                var next = new List<Vector3>(pts.Count * 2);
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var p = pts[i]; var q = pts[i + 1];
                    var d = q - p;
                    var side = Perp(d);
                    var up = Vector3.Cross(d.normalized, side);
                    var off = side * UnityEngine.Random.Range(-1f, 1f) + up * UnityEngine.Random.Range(-1f, 1f);
                    next.Add(p);
                    next.Add((p + q) * 0.5f + off * amp);
                }
                next.Add(pts[pts.Count - 1]);
                pts = next;
                amp *= 0.55f;
            }
            return pts;
        }

        private sealed class BoltFx : MonoBehaviour
        {
            public Mesh Mesh;
            private void OnDestroy() { if (Mesh) Destroy(Mesh); }
            public Vector2 Uv;
            public float Width, Life;
            public readonly List<(List<Vector3> pts, float widthMul, bool taper)> Lines = new List<(List<Vector3>, float, bool)>();
            private float _t, _nextBuild;
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<int> _tri = new List<int>();

            /// <summary>Espessura no tempo: estouro, corpo, apagao curto, segundo golpe e some afinando.</summary>
            private static float Pulse(float k)
            {
                if (k < 0.10f) return Mathf.Lerp(1.7f, 1f, k / 0.10f);
                if (k < 0.30f) return 1f;
                if (k < 0.38f) return 0.2f;
                if (k < 0.50f) return 1.25f;
                return Mathf.Lerp(0.9f, 0f, (k - 0.5f) / 0.5f);
            }

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t >= Life) { Destroy(gameObject); return; }
                if (_t < _nextBuild) return;
                _nextBuild = _t + 0.035f; // treme: a forma se refaz ~28 vezes por segundo
                Build(Pulse(_t / Life));
            }

            public void Build(float mul)
            {
                _v.Clear(); _n.Clear(); _tri.Clear();
                foreach (var (pts, wm, taper) in Lines)
                {
                    int count = pts.Count;
                    if (count < 2) continue;
                    int b0 = _v.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var dir = (pts[Mathf.Min(i + 1, count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                        var s = Perp(dir);
                        var u = Vector3.Cross(dir, s);
                        float along = i / (float)(count - 1);
                        float r = Width * 0.5f * wm * mul * (taper ? 1f - along : Mathf.Lerp(1f, 0.6f, along));
                        // as pontas ficam presas; o miolo treme um pouco a cada reconstrucao
                        var p = pts[i];
                        if (i > 0 && i < count - 1) p += (s * UnityEngine.Random.Range(-1f, 1f) + u * UnityEngine.Random.Range(-1f, 1f)) * (Width * 0.9f);
                        _v.Add(p + s * r); _n.Add(s);
                        _v.Add(p + u * r); _n.Add(u);
                        _v.Add(p - s * r); _n.Add(-s);
                        _v.Add(p - u * r); _n.Add(-u);
                    }
                    for (int i = 0; i < count - 1; i++)
                    {
                        int a = b0 + i * 4, b = a + 4;
                        for (int k = 0; k < 4; k++)
                        {
                            int k2 = (k + 1) % 4;
                            _tri.Add(a + k); _tri.Add(b + k); _tri.Add(a + k2);
                            _tri.Add(a + k2); _tri.Add(b + k); _tri.Add(b + k2);
                        }
                    }
                }
                Fill(Mesh, _v, _n, _tri, Uv, true);
            }
        }

        /// <summary>
        /// Raio de a ate b: tronco quebrado com 'branches' galhos, que treme, apaga e da um segundo golpe antes de sumir.
        /// 'jitter' = quanto o tronco se afasta da reta (fracao do comprimento).
        /// </summary>
        public static void Bolt(Vector3 a, Vector3 b, float width, float life, Vector2 uv, int branches = 2, float jitter = 0.10f)
        {
            try
            {
                float len = Vector3.Distance(a, b);
                if (len < 0.05f) return;
                int levels = len < 3f ? 3 : len < 12f ? 4 : 5;
                var go = MeshObject("ArqRaio", out var mesh);
                var fx = go.AddComponent<BoltFx>();
                fx.Mesh = mesh; fx.Uv = uv; fx.Width = width; fx.Life = life;
                var main = Fractal(a, b, len * jitter, levels);
                fx.Lines.Add((main, 1f, false));
                for (int i = 0; i < branches; i++)
                {
                    int at = UnityEngine.Random.Range(main.Count / 5, main.Count * 4 / 5);
                    var dir = (b - a).normalized;
                    var axis = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), dir) * Perp(dir);
                    var bd = Quaternion.AngleAxis(UnityEngine.Random.Range(25f, 55f), axis) * dir;
                    float bl = len * UnityEngine.Random.Range(0.15f, 0.35f);
                    fx.Lines.Add((Fractal(main[at], main[at] + bd * bl, bl * 0.2f, 3), 0.55f, true));
                }
                fx.Build(1.7f);
                Bolts++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] raio: " + e.Message); }
        }

        /// <summary>
        /// Raio que cai do ceu num ponto: tronco grosso com galhos, clarao, anel de onda no chao, faiscas e arcos pequenos
        /// correndo pelo chao em volta.
        /// </summary>
        public static void Strike(Vector3 ground, float radius, Vector2 uv, float height = 34f, float width = 0.5f)
        {
            var top = ground + Vector3.up * height + new Vector3(UnityEngine.Random.Range(-4f, 4f), 0f, UnityEngine.Random.Range(-4f, 4f));
            Bolt(top, ground, width, 0.42f, uv, 4, 0.05f);
            Flash(ground + Vector3.up * 1.5f, uv, radius * 7f + 10f, 0.25f, 14f);
            Ring(ground, 0.3f, radius, 0.32f, 0.35f, 0.5f, uv);
            Burst(ground + Vector3.up * 0.2f, uv, 14, 5f, 13f, 0.35f, 0.7f, 0.07f, 18f, true, 0.75f);
            int arcs = 5;
            for (int i = 0; i < arcs; i++)
            {
                float a = (i + UnityEngine.Random.value) * Mathf.PI * 2f / arcs;
                var end = ground + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * UnityEngine.Random.Range(0.6f, 1f) + Vector3.up * 0.15f;
                float delay = UnityEngine.Random.Range(0.02f, 0.14f);
                After(delay, () => Bolt(ground + Vector3.up * 0.35f, end, width * 0.35f, 0.26f, uv, 1, 0.18f));
            }
        }

        /// <summary>Descarga em estrela a partir de um ponto: arcos pelo chao, um raio para cima, anel, clarao e faiscas.</summary>
        public static void Discharge(Vector3 at, float radius, Vector2 uv, float width, int arcs = 7)
        {
            Ring(at, 0.2f, radius, 0.28f, width * 2.2f, width * 3f, uv);
            Flash(at + Vector3.up * 0.8f, uv, radius * 4f + 6f, 0.22f, 9f);
            Burst(at + Vector3.up * 0.2f, uv, 10 + arcs, 4f, 11f, 0.3f, 0.6f, width * 0.6f, 16f, true, 0.7f);
            Bolt(at + Vector3.up * 0.1f, at + Vector3.up * Mathf.Max(2f, radius * 0.8f), width, 0.3f, uv, 2, 0.12f);
            for (int i = 0; i < arcs; i++)
            {
                float a = (i + UnityEngine.Random.value * 0.6f) * Mathf.PI * 2f / arcs;
                var end = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius + Vector3.up * UnityEngine.Random.Range(0.1f, 0.5f);
                Bolt(at + Vector3.up * 0.3f, end, width * 0.8f, 0.3f, uv, 1, 0.14f);
            }
        }

        // ------------------------------------------------------------------ clarao

        private sealed class FlashFx : MonoBehaviour
        {
            public Light Light;
            public float Life, Peak;
            private float _t;

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t >= Life) { Destroy(gameObject); return; }
                float k = 1f - _t / Life;
                Light.intensity = Peak * k * k;
            }
        }

        private static readonly Dictionary<Vector2, Color> PalColor = new Dictionary<Vector2, Color>();

        /// <summary>Cor de um pixel da paleta (para a luz do clarao).</summary>
        private static Color ColorOf(Vector2 uv)
        {
            if (PalColor.TryGetValue(uv, out var c)) return c;
            c = Color.white;
            try
            {
                if (ModMaterials.Palette is Texture2D t && t.isReadable) c = t.GetPixelBilinear(uv.x, uv.y);
                else if (uv == Yellow) c = new Color(1f, 1f, 0.63f);
                else if (uv == Cyan || uv == Ice) c = new Color(0.63f, 1f, 1f);
                else if (uv == Red) c = new Color(0.94f, 0.31f, 0.31f);
                else if (uv == Orange) c = new Color(1f, 0.67f, 0f);
                else if (uv == IceDeep || uv == Sea) c = new Color(0.31f, 0.8f, 0.94f);
            }
            catch { }
            PalColor[uv] = c;
            return c;
        }

        /// <summary>Luz pontual que acende de uma vez e apaga em 'life' s: ilumina o chao e quem esta perto.</summary>
        public static void Flash(Vector3 at, Vector2 uv, float range, float life, float intensity)
        {
            try
            {
                var go = new GameObject("ArqClarao");
                go.transform.position = at;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = ColorOf(uv);
                l.range = range;
                l.intensity = intensity;
                l.shadows = LightShadows.None;
                var fx = go.AddComponent<FlashFx>();
                fx.Light = l; fx.Life = life; fx.Peak = intensity;
                Flashes++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] clarao: " + e.Message); }
        }

        // ------------------------------------------------------------------ anel de onda

        private sealed class RingFx : MonoBehaviour
        {
            public Mesh Mesh;
            private void OnDestroy() { if (Mesh) Destroy(Mesh); }
            public Vector2 Uv;
            public float R0, R1, Life, Width, Height;
            public bool Glow;
            private float _t;
            private const int Seg = 32;
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<int> _tri = new List<int>();

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t >= Life) { Destroy(gameObject); return; }
                Build(_t / Life);
            }

            public void Build(float k)
            {
                // abre depressa e freia; afina e abaixa ate sumir
                float e = 1f - (1f - k) * (1f - k);
                float r = Mathf.Lerp(R0, R1, e);
                float fade = k < 0.5f ? 1f : 1f - (k - 0.5f) / 0.5f;
                float w = Width * fade, h = Height * fade;
                _v.Clear(); _n.Clear(); _tri.Clear();
                for (int i = 0; i <= Seg; i++)
                {
                    float a = i * Mathf.PI * 2f / Seg;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    _v.Add(d * Mathf.Max(0f, r - w * 0.5f)); _n.Add(Vector3.up);
                    _v.Add(d * r + Vector3.up * h); _n.Add(Vector3.up);
                    _v.Add(d * (r + w * 0.5f)); _n.Add(Vector3.up);
                }
                for (int i = 0; i < Seg; i++)
                {
                    int a = i * 3, b = a + 3;
                    // crista: face de dentro e face de fora (visiveis de cima e de lado)
                    _tri.Add(a); _tri.Add(a + 1); _tri.Add(b);
                    _tri.Add(b); _tri.Add(a + 1); _tri.Add(b + 1);
                    _tri.Add(a + 1); _tri.Add(a + 2); _tri.Add(b + 1);
                    _tri.Add(b + 1); _tri.Add(a + 2); _tri.Add(b + 2);
                }
                Fill(Mesh, _v, _n, _tri, Uv, Glow);
            }
        }

        /// <summary>Anel que abre no chao de r0 ate r1 em 'life' s (crista de 'width' de largura e 'height' de altura).</summary>
        public static void Ring(Vector3 center, float r0, float r1, float life, float width, float height, Vector2 uv, bool glow = true)
        {
            try
            {
                var go = MeshObject("ArqAnel", out var mesh);
                go.transform.position = center + Vector3.up * 0.06f;
                var fx = go.AddComponent<RingFx>();
                fx.Mesh = mesh; fx.Uv = uv; fx.R0 = r0; fx.R1 = r1; fx.Life = life; fx.Width = width; fx.Height = height; fx.Glow = glow;
                fx.Build(0f);
                Rings++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] anel: " + e.Message); }
        }

        // ------------------------------------------------------------------ estilhacos / faiscas

        private static readonly Dictionary<string, Mesh> Cubes = new Dictionary<string, Mesh>();

        internal static Mesh Cube(Vector2 uv, bool glow)
        {
            string key = uv.x + "," + uv.y + glow;
            if (Cubes.TryGetValue(key, out var m) && m) return m;
            m = new Mesh { name = "ArqEstilhaco" };
            // octaedro alongado: le como lasca/faisca de qualquer angulo, com poucos triangulos
            var p = new[]
            {
                new Vector3(0, 0, 1f), new Vector3(0, 0, -1f),
                new Vector3(0.5f, 0, 0), new Vector3(-0.5f, 0, 0), new Vector3(0, 0.5f, 0), new Vector3(0, -0.5f, 0),
            };
            var faces = new[] { 0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, 1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5 };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = p[faces[i]]; var b = p[faces[i + 1]]; var c = p[faces[i + 2]];
                var nn = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(nn, a + b + c) < 0f) { var s = b; b = c; c = s; nn = -nn; }
                t.Add(v.Count); t.Add(v.Count + 1); t.Add(v.Count + 2);
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nn); n.Add(nn); n.Add(nn);
            }
            Fill(m, v, n, t, uv, glow);
            Cubes[key] = m;
            return m;
        }

        private sealed class BurstFx : MonoBehaviour
        {
            public Transform[] Parts;
            public Vector3[] Vel;
            public float[] Life, Size;
            public float Gravity, Stretch;
            private float _t;

            private void Update()
            {
                float dt = Time.deltaTime;
                _t += dt;
                bool any = false;
                for (int i = 0; i < Parts.Length; i++)
                {
                    var p = Parts[i];
                    if (!p) continue;
                    float k = _t / Life[i];
                    if (k >= 1f) { Destroy(p.gameObject); Parts[i] = null; continue; }
                    any = true;
                    Vel[i] += Vector3.down * (Gravity * dt);
                    Vel[i] *= 1f - 0.6f * dt; // arrasto do ar
                    p.position += Vel[i] * dt;
                    if (Vel[i].sqrMagnitude > 0.01f) p.rotation = Quaternion.LookRotation(Vel[i]);
                    float s = Size[i] * (k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f);
                    p.localScale = new Vector3(s, s, s * Stretch);
                }
                if (!any) Destroy(gameObject);
            }
        }

        /// <summary>
        /// Jato de lascas a partir de um ponto: 'count' pecas saem com velocidade entre vMin e vMax, vivem entre lifeMin e
        /// lifeMax, caem com 'gravity'. 'up' (0..1) = quanto o jato aponta para cima (0 = para todo lado).
        /// </summary>
        public static void Burst(Vector3 at, Vector2 uv, int count, float vMin, float vMax, float lifeMin, float lifeMax,
                                 float size, float gravity, bool glow, float up = 0.6f, float stretch = 3f)
        {
            try
            {
                var root = new GameObject("ArqJato");
                root.transform.position = at;
                var fx = root.AddComponent<BurstFx>();
                fx.Parts = new Transform[count]; fx.Vel = new Vector3[count]; fx.Life = new float[count]; fx.Size = new float[count];
                fx.Gravity = gravity; fx.Stretch = stretch;
                var mesh = Cube(uv, glow);
                var mat = ModMaterials.Default;
                for (int i = 0; i < count; i++)
                {
                    var go = new GameObject("p");
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var d = UnityEngine.Random.onUnitSphere;
                    d.y = Mathf.Lerp(d.y, Mathf.Abs(d.y) + 0.4f, up);
                    d.Normalize();
                    fx.Vel[i] = d * UnityEngine.Random.Range(vMin, vMax);
                    fx.Life[i] = UnityEngine.Random.Range(lifeMin, lifeMax);
                    fx.Size[i] = size * UnityEngine.Random.Range(0.6f, 1.4f);
                    go.transform.position = at;
                    go.transform.localScale = Vector3.one * fx.Size[i];
                    fx.Parts[i] = go.transform;
                }
                Bursts++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] jato: " + e.Message); }
        }

        /// <summary>
        /// Jato dirigido (1.1.5, Coruja): como o Burst, mas as pecas saem num cone de 'spread' graus em volta de 'dir'
        /// (neve soprada pelo vento, vapor puxado para o bico).
        /// </summary>
        public static void Jet(Vector3 at, Vector3 dir, float spread, Vector2 uv, int count, float vMin, float vMax, float lifeMin,
                               float lifeMax, float size, float gravity, bool glow, float stretch = 3f)
        {
            try
            {
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                dir.Normalize();
                var root = new GameObject("ArqJato");
                root.transform.position = at;
                var fx = root.AddComponent<BurstFx>();
                fx.Parts = new Transform[count]; fx.Vel = new Vector3[count]; fx.Life = new float[count]; fx.Size = new float[count];
                fx.Gravity = gravity; fx.Stretch = stretch;
                var mesh = Cube(uv, glow);
                for (int i = 0; i < count; i++)
                {
                    var go = new GameObject("p");
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = ModMaterials.Default;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var d = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, spread), Perp(dir)) * dir;
                    d = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), dir) * d;
                    fx.Vel[i] = d * UnityEngine.Random.Range(vMin, vMax);
                    fx.Life[i] = UnityEngine.Random.Range(lifeMin, lifeMax);
                    fx.Size[i] = size * UnityEngine.Random.Range(0.6f, 1.4f);
                    go.transform.position = at;
                    go.transform.localScale = Vector3.one * fx.Size[i];
                    fx.Parts[i] = go.transform;
                }
                Bursts++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] jato dirigido: " + e.Message); }
        }

        // ------------------------------------------------------------------ espinho e geada (Coruja 1.1.5)

        public static int Spikes, Frosts;

        private sealed class SpikeFx : MonoBehaviour
        {
            public float Height, Width, Life, Grow = 0.12f;
            private float _t;

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t >= Life) { Destroy(gameObject); return; }
                float up = Mathf.Clamp01(_t / Grow);
                up = 1f - (1f - up) * (1f - up);
                float fade = _t > Life - 0.35f ? (Life - _t) / 0.35f : 1f;
                transform.localScale = new Vector3(Width * fade, Width * fade, Height * up * Mathf.Lerp(0.6f, 1f, fade)); // ponta a Height do chao, base enterrada
            }
        }

        /// <summary>Espinho de gelo que brota do chao em 0,12 s, fica e afunda nos ultimos 0,35 s (onda do Grito, crosta).</summary>
        public static void Spike(Vector3 ground, float height, float width, float life, Vector2 uv, bool glow = true, float tilt = 18f)
        {
            try
            {
                var go = new GameObject("ArqEspinho");
                go.AddComponent<MeshFilter>().sharedMesh = Cube(uv, glow);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ModMaterials.Default;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var up = Quaternion.Euler(UnityEngine.Random.Range(-tilt, tilt), 0f, UnityEngine.Random.Range(-tilt, tilt)) * Vector3.up;
                go.transform.position = ground + Vector3.up * 0.05f;
                go.transform.rotation = Quaternion.LookRotation(up, Vector3.forward);
                go.transform.localScale = new Vector3(width, width, 0.01f);
                var fx = go.AddComponent<SpikeFx>();
                fx.Height = height; fx.Width = width; fx.Life = life;
                Spikes++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] espinho: " + e.Message); }
        }

        private sealed class FrostFx : MonoBehaviour
        {
            public float Life;
            private float _t;
            private Vector3 _s0;

            private void Start() { _s0 = transform.localScale; transform.localScale = _s0 * 0.2f; }

            private void Update()
            {
                _t += Time.deltaTime;
                if (_t >= Life) { Destroy(gameObject); return; }
                float k = _t < 0.25f ? Mathf.Lerp(0.2f, 1f, _t / 0.25f) : _t > Life - 1f ? Life - _t : 1f;
                transform.localScale = _s0 * Mathf.Max(0.01f, k);
            }
        }

        /// <summary>
        /// Geada no chao: estrela de cristais chata (raios finos e pontudos em volta de um miolo), abre em 0,25 s e encolhe
        /// no ultimo segundo. Fica onde o gelo caiu ou passou; nunca antes do golpe.
        /// </summary>
        public static void Frost(Vector3 ground, float radius, float life, Vector2 uv)
        {
            try
            {
                var go = MeshObject("ArqGeada", out var mesh);
                var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
                int rays = UnityEngine.Random.Range(9, 13);
                float a0 = UnityEngine.Random.Range(0f, 360f);
                for (int i = 0; i < rays; i++)
                {
                    float a = (a0 + i * 360f / rays + UnityEngine.Random.Range(-10f, 10f)) * Mathf.Deg2Rad;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var side = new Vector3(-d.z, 0f, d.x);
                    float len = radius * UnityEngine.Random.Range(0.55f, 1f), w = radius * 0.09f;
                    int b = v.Count;
                    v.Add(side * w); v.Add(d * len); v.Add(-side * w);
                    // galhinho no meio do raio
                    var m = d * len * 0.5f;
                    var br = Quaternion.AngleAxis(UnityEngine.Random.value < 0.5f ? 40f : -40f, Vector3.up) * d;
                    v.Add(m + side * w * 0.5f); v.Add(m + br * len * 0.35f); v.Add(m - side * w * 0.5f);
                    for (int k = 0; k < 6; k++) n.Add(Vector3.up);
                    t.Add(b); t.Add(b + 1); t.Add(b + 2);
                    t.Add(b + 3); t.Add(b + 4); t.Add(b + 5);
                }
                Fill(mesh, v, n, t, uv, false);
                go.transform.position = ground + Vector3.up * 0.04f;
                go.AddComponent<FrostFx>().Life = life;
                Frosts++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] geada: " + e.Message); }
        }

        /// <summary>Respingo de agua/espuma grande (queda de chefe, saida do bote): espuma branca e gotas azuis.</summary>
        public static void Splash(Vector3 at, float power, bool ring = true)
        {
            Burst(at, Foam, Mathf.RoundToInt(14 * power), 5f * power, 11f * power, 0.6f, 1.2f, 0.28f * power, 16f, false, 0.9f, 1.6f);
            Burst(at, Sea, Mathf.RoundToInt(10 * power), 4f * power, 9f * power, 0.5f, 1.0f, 0.2f * power, 16f, false, 0.8f, 2.2f);
            if (ring) Ring(at, 0.5f, 5f * power, 0.6f, 0.5f * power, 0.35f * power, Foam, false);
        }

        // ------------------------------------------------------------------ rastro

        private sealed class TrailFx : MonoBehaviour
        {
            public Mesh Mesh;
            public Vector2 Uv;
            public Transform Follow;
            public Vector3 Offset;
            public float Width, Keep, Until;
            public bool Glow, AtWater;
            private readonly List<(Vector3 p, float t)> _pts = new List<(Vector3, float)>();
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<int> _tri = new List<int>();

            private Vector3 Point()
            {
                var p = Follow.TransformPoint(Offset);
                if (AtWater) { try { p.y = WaterManager.GetWaterHeight(p) + 0.12f; } catch { p.y = WaterManager.WaterHeight + 0.12f; } }
                return p;
            }

            private void LateUpdate()
            {
                float now = Time.time;
                bool live = Follow && Follow.gameObject.activeInHierarchy && now < Until;
                if (live)
                {
                    var p = Point();
                    if (_pts.Count == 0 || (_pts[_pts.Count - 1].p - p).sqrMagnitude > 0.04f) _pts.Add((p, now));
                }
                _pts.RemoveAll(s => now - s.t > Keep);
                if (_pts.Count < 2)
                {
                    if (!live) Destroy(gameObject); else Mesh.Clear();
                    return;
                }
                _v.Clear(); _n.Clear(); _tri.Clear();
                int count = _pts.Count;
                for (int i = 0; i < count; i++)
                {
                    var dir = (_pts[Mathf.Min(i + 1, count - 1)].p - _pts[Mathf.Max(i - 1, 0)].p).normalized;
                    var s = AtWater ? Vector3.Cross(Vector3.up, dir).normalized : Perp(dir);
                    var u = AtWater ? Vector3.up * 0.15f : Vector3.Cross(dir, s);
                    float age = (now - _pts[i].t) / Keep;              // 0 = novo (na frente), 1 = some
                    float r = Width * 0.5f * (AtWater ? Mathf.Lerp(0.5f, 1.6f, age) * (1f - age * age) : 1f - age);
                    var p = _pts[i].p;
                    _v.Add(p + s * r); _n.Add(Vector3.up);
                    _v.Add(p + u * (AtWater ? 1f : r)); _n.Add(Vector3.up);
                    _v.Add(p - s * r); _n.Add(Vector3.up);
                    _v.Add(p - u * (AtWater ? 0f : r)); _n.Add(Vector3.up);
                }
                for (int i = 0; i < count - 1; i++)
                {
                    int a = i * 4, b = a + 4;
                    for (int k = 0; k < 4; k++)
                    {
                        int k2 = (k + 1) % 4;
                        _tri.Add(a + k); _tri.Add(b + k); _tri.Add(a + k2);
                        _tri.Add(a + k2); _tri.Add(b + k); _tri.Add(b + k2);
                        // dos dois lados (o rastro e fino)
                        _tri.Add(a + k); _tri.Add(a + k2); _tri.Add(b + k);
                        _tri.Add(a + k2); _tri.Add(b + k2); _tri.Add(b + k);
                    }
                }
                Fill(Mesh, _v, _n, _tri, Uv, Glow);
            }
        }

        /// <summary>
        /// Rastro que segue um objeto por 'duration' s; cada pedaco some em 'keep' s. 'atWater' = esteira de espuma na
        /// linha d'agua (alarga para tras), para o que corta a agua.
        /// </summary>
        public static GameObject Trail(Transform follow, Vector3 offset, float width, float keep, float duration, Vector2 uv, bool glow, bool atWater = false)
        {
            try
            {
                if (!follow) return null;
                var go = MeshObject("ArqRastro", out var mesh);
                var fx = go.AddComponent<TrailFx>();
                fx.Mesh = mesh; fx.Uv = uv; fx.Follow = follow; fx.Offset = offset; fx.Width = width; fx.Keep = keep;
                fx.Until = Time.time + duration; fx.Glow = glow; fx.AtWater = atWater;
                Trails++;
                return go;
            }
            catch (Exception e) { Plugin.L.LogWarning("[vfx] rastro: " + e.Message); return null; }
        }
    }
}
