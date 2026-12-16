using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    internal static partial class Arena
    {
        // Mapas compartilhados entre a ilha e o convés, carregados na preparação.
        private static Texture2D nightMap, streamMap;
        private static GameObject voidRoot, deckVoid;
        private static Surface night, limb, current, column, spire, deckNight, crest, undertow;
        private static float voidRadius, opacity, tear;
        private const float Tau = 2 * Mathf.PI;

        internal static int VoidLayers => (voidRoot ? voidRoot.transform.childCount : 0) + (deckVoid ? deckVoid.transform.childCount : 0);
        internal static bool VoidHasBounds => night != null && night.T.gameObject.activeInHierarchy
            && night.Mesh.bounds.size.sqrMagnitude > 1 && night.Mat.GetTexture("_BaseMap") == nightMap && nightMap;
        internal static float DeckTear => deckVoid ? tear : 0;

        private static Texture2D ReadMap(string name)
        {
            var path = Path.Combine(Plugin.Dir, "art", "mare_invertida", name + ".png");
            var load = typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
            if (load == null || !File.Exists(path)) return null;
            var tex = new Texture2D(2, 2) { name = name };
            if ((bool)load.Invoke(null, new object[] { tex, File.ReadAllBytes(path), true })) return tex;
            Object.Destroy(tex);
            return null;
        }

        private static void ReadVoidMaps()
        {
            if (!nightMap) nightMap = ReadMap("mare_vazio");
            if (!streamMap) streamMap = ReadMap("mare_fluxo");
        }

        private static Material Veil(List<Material> owner, Texture tex, Color tint)
        {
            var m = Energy(owner, tex, tint);
            m.SetFloat("_Blend", 0);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.renderQueue = (int)RenderQueue.Transparent + 5;
            return m;
        }

        private static Transform Shell(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            return go.transform;
        }

        // Uma grade com costura UV. Só a posição dos vértices muda durante o efeito.
        private sealed class Surface
        {
            public const int Segments = 96;
            public readonly int Rows;
            public readonly Transform T;
            public readonly Material Mat;
            public readonly Mesh Mesh;
            public readonly Vector3[] Points;
            public readonly Vector3[] Radial = new Vector3[Segments + 1];

            public Surface(Transform parent, string name, Material mat, int rows, float repeat = 1, bool inward = false)
            {
                Mat = mat;
                Rows = rows;
                Points = new Vector3[(Segments + 1) * (rows + 1)];
                var uv = new Vector2[Points.Length];
                var triangles = new int[Segments * rows * 6];
                int k = 0;
                for (int i = 0; i <= Segments; i++)
                {
                    float u = (float)i / Segments;
                    Radial[i] = new Vector3(Mathf.Cos(Tau * u), 0, Mathf.Sin(Tau * u));
                    for (int j = 0; j <= rows; j++)
                    {
                        int a = Index(i, j), b = a + rows + 1;
                        uv[a] = new Vector2(repeat * u, (float)j / rows);
                        if (i == Segments || j == rows) continue;
                        triangles[k++] = a; triangles[k++] = a + 1; triangles[k++] = b;
                        triangles[k++] = b; triangles[k++] = a + 1; triangles[k++] = b + 1;
                    }
                }
                Mesh = new Mesh { name = name };
                Mesh.MarkDynamic();
                Mesh.vertices = Points;
                Mesh.uv = uv;
                if (inward) System.Array.Reverse(triangles);
                Mesh.triangles = triangles;
                T = Shell(parent, name, Mesh, mat);
            }

            public int Index(int i, int j) => i * (Rows + 1) + j;
            public void Upload()
            {
                // A grade nasce colapsada. Sem atualizar a caixa, o Unity descarta
                // a malha inteira quando o centro fica atrás da câmera.
                Mesh.vertices = Points;
                Mesh.RecalculateBounds();
            }

            // Leva cada meridiano até a frente do rasgo. A nebulosa se estica junto com ele.
            public void Sky(float time, float opening)
            {
                for (int i = 0; i <= Segments; i++)
                {
                    float a = Tau * i / Segments;
                    float ripple = .09f * Mathf.Sin(a * 3 + time * 3) + .046f * Mathf.Sin(a * 7 - time * 5)
                        + .017f * Mathf.Sin(a * 17 + time * 8);
                    float cut = 1 - opening + Mathf.Sin(opening * Mathf.PI) * ripple;
                    var dir = Radial[i];
                    var side = new Vector3(-dir.z, 0, dir.x);
                    for (int j = 0; j <= Rows; j++)
                    {
                        float v = (float)j / Rows;
                        float latitude = Mathf.PI * (v * cut - .5f);
                        float twist = .26f * Mathf.Sin(v * 9 - time * 2) + ripple * Mathf.Sin(v * 13 + time);
                        var ray = dir * Mathf.Cos(twist) + side * Mathf.Sin(twist);
                        Points[Index(i, j)] = ray * Mathf.Cos(latitude) + Vector3.up * Mathf.Sin(latitude);
                    }
                }
                Upload();
            }

            public void Flow(float offset, float strength)
            {
                Mat.SetTextureOffset("_BaseMap", new Vector2(offset, 0));
                Mat.SetColor(BaseColor, new Color(1.6f, 1.75f, 2, strength));
            }
        }

        // Um único lote de rastros por cena. A ponta acelera em direção ao céu, o
        // comprimento depende da velocidade e o pé se apaga antes do novo ciclo.
        private sealed class Spray
        {
            private const int Count = 330;
            public readonly Mesh Mesh;
            private readonly Vector3[] points = new Vector3[4 * Count];
            private readonly Material mat;

            public Spray(Transform parent, List<Material> owner)
            {
                var uv = new Vector2[points.Length];
                var triangles = new int[6 * Count];
                for (int i = 0; i < Count; i++)
                {
                    int a = 4*i, k = 6*i;
                    float start = (i%13) / 13f;
                    uv[a] = new Vector2(start, .25f);
                    uv[a+1] = new Vector2(start, .75f);
                    uv[a+2] = new Vector2(start+.07f, .25f);
                    uv[a+3] = new Vector2(start+.07f, .75f);
                    triangles[k] = a; triangles[k+1] = a+1; triangles[k+2] = a+2;
                    triangles[k+3] = a+2; triangles[k+4] = a+1; triangles[k+5] = a+3;
                }
                Mesh = new Mesh { name = "Chuva inversa", vertices = points, uv = uv, triangles = triangles };
                Mesh.MarkDynamic();
                mat = Energy(owner, streamMap, Color.white);
                Shell(parent, Mesh.name, Mesh, mat);
            }

            public void Tick(float time, float radius, float strength)
            {
                for (int i = 0; i < Count; i++)
                {
                    float u = Mathf.Repeat(i*.618f + time*(.8f + i%7*.093f), 1);
                    float a = i*2.4f + u*.42f;
                    float size = Mathf.Sin(u * Mathf.PI);
                    float w = (.023f + .018f*(i%4)) * size;
                    float d = 1.6f + radius * ((i*73)%Count) / Count;
                    var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var side = new Vector3(-radial.z,0,radial.x);
                    var head = radial*d + Vector3.up * (-1 + u*u*(6 + i%11));
                    var tail = head - (side*(d*.025f) + Vector3.up*(u*.79f)) * size;
                    int k = 4*i;
                    points[k] = tail - side*w*.075f; points[k+1] = tail + side*w*.075f;
                    points[k+2] = head - side*w; points[k+3] = head + side*w;
                }
                Mesh.vertices = points;
                Mesh.RecalculateBounds();
                mat.SetColor(BaseColor, new Color(1.8f, 1.8f, 2.2f, strength));
            }
        }

        private static Spray islandSpray, deckSpray;

        private static void BeginVoid()
        {
            ReadVoidMaps();
            voidRoot = new GameObject("Horizonte da Maré");
            voidRoot.transform.SetParent(shade.transform, false);
            var parent = voidRoot.transform;
            islandSpray = new Spray(parent, shadeMats);
            night = new Surface(parent, "Mar profundo", Veil(shadeMats, nightMap, Color.white), 36, inward: true);
            limb = new Surface(parent, "Horizonte", Energy(shadeMats, streamMap, Color.white), 1, 2);
            current = new Surface(parent, "Corrente", Energy(shadeMats, streamMap, Color.white), 6, 2);
            column = new Surface(parent, "Vórtice", Energy(shadeMats, streamMap, Color.white), 8, 3, true);
            spire = new Surface(invoke.transform, "01_Coluna", Energy(shadeMats, streamMap, Color.white), 16, 2);
            RenderPipelineManager.beginCameraRendering += FaceHorizon;
        }

        // Círculo tangente à esfera, calculado para cada olho (também a câmera externa de QA).
        // A faixa se alarga para fora da silhueta sem formar um disco de frente para o jogador.
        private static void FaceHorizon(ScriptableRenderContext context, Camera camera)
        {
            if (!voidRoot || !voidRoot.activeInHierarchy || !camera || voidRadius <= .2f) return;
            var delta = camera.transform.position - shadeAt;
            float k = voidRadius / Mathf.Max(.01f, delta.magnitude);
            bool outside = k < .997f;
            // Perto do olho, a nebulosa se mistura aos objetos que a frente já alcançou.
            night.T.localPosition = outside ? Vector3.zero : delta * (1 - Mathf.Min(.16f, 1.5f / voidRadius));
            night.T.localScale = Vector3.one * (outside ? voidRadius : Mathf.Min(4.5f, .32f * voidRadius));
            night.Mat.SetColor(BaseColor, new Color(1.35f, 1.25f, 1.5f, opacity * (outside ? .52f : .86f)));
            limb.T.gameObject.SetActive(outside);
            if (!outside) return;
            limb.T.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
            limb.T.localPosition = delta * (k * k);
            limb.T.localScale = Vector3.one * (voidRadius * Mathf.Sqrt(1 - k*k));
        }

        private static void VoidTick(float r, float age, float back)
        {
            float time = age + back * Recede;
            opacity = 1 - Mathf.SmoothStep(0, 1, back);
            voidRadius = r;
            bool expanded = r > .2f;
            night.T.gameObject.SetActive(expanded);
            current.T.gameObject.SetActive(expanded);
            if (!expanded) limb.T.gameObject.SetActive(false);
            islandSpray.Tick(back > 0 ? age - back : age, 6 + r, opacity);
            float charge = Mathf.SmoothStep(0, 1, age / .2f) * (1 - Mathf.SmoothStep(0, 1, (age - .65f) / .6f));
            column.T.gameObject.SetActive(charge > .01f && back <= 0);
            if (column.T.gameObject.activeSelf)
            {
                // Lâminas de luz se enroscam em torno do criador e sobem.
                for (int i = 0; i <= Surface.Segments; i++)
                {
                    float a = Tau * i / Surface.Segments;
                    float y = .55f + 1.35f * age + 1.2f * Mathf.Sin(4*a - age*6) + .32f * Mathf.Sin(9*a + age*11);
                    for (int j = 0; j <= column.Rows; j++)
                    {
                        float v = (float)j / column.Rows - .5f;
                        column.Points[column.Index(i, j)] = column.Radial[i] * (1.4f + 3*age + v*v*7)
                            + Vector3.up * (y + v * 10);
                    }
                }
                column.Upload();
                column.Flow(-age * 1.75f, charge);
            }
            if (invoke.activeSelf)
            {
                for (int i = 0; i <= Surface.Segments; i++)
                {
                    float h = (float)i / Surface.Segments;
                    float radius = 2.2f + 4 * Mathf.Exp(-h * 12) + .4f * Mathf.Sin(18*h - age*8);
                    for (int j = 0; j <= spire.Rows; j++)
                    {
                        float a = 2*Tau*j/spire.Rows + 5*h - age*3;
                        float d = radius * (1.3f + .65f * Mathf.Cos(.5f*a - 2.5f*h + age*1.5f));
                        spire.Points[spire.Index(i,j)] = new Vector3(d * Mathf.Cos(a), 28*h, d * Mathf.Sin(a));
                    }
                }
                spire.Upload();
                spire.Flow(-age * 1.5f, 1);
            }
            if (!expanded) return;
            night.Sky(time, 0);
            current.T.localScale = Vector3.one * r;
            night.T.localRotation = Quaternion.Euler(0, time * 12, 0);
            for (int i = 0; i <= Surface.Segments; i++)
            {
                float a = Tau * i / Surface.Segments;
                float wave = .019f * Mathf.Sin(6*a + time*4) + .011f * Mathf.Sin(11*a - time*7);
                limb.Points[2*i] = limb.Radial[i] * (.76f + wave);
                limb.Points[2*i+1] = limb.Radial[i] * (1.24f + wave);
                for (int j = 0; j <= current.Rows; j++)
                {
                    float v = (float)j / current.Rows - .5f;
                    float height = .22f + .19f * Mathf.Sin(a*2 - time*2) + wave*3;
                    current.Points[current.Index(i,j)] = current.Radial[i] * (1.05f + v * .86f)
                        + Vector3.up * (height + v * .43f);
                }
            }
            current.Upload(); limb.Upload();
            limb.Flow(-time * .54f, opacity);
            current.Flow(time * .82f, opacity);
        }

        private static void BeginDeckVoid()
        {
            ReadVoidMaps();
            deckVoid = new GameObject("Vazio do convés");
            deckVoid.transform.SetParent(ring.transform, false);
            deckSpray = new Spray(deckVoid.transform, deckMats);
            deckNight = new Surface(deckVoid.transform, "Vazio", Veil(deckMats, nightMap, Color.white), 36, inward: true);
            crest = new Surface(deckVoid.transform, "Crista", Energy(deckMats, streamMap, Color.white), 1, 3);

            tear = 0;
            deckNight.Sky(0, 0);
            crest.T.gameObject.SetActive(false);
        }

        private static void DeckVoidTick(float since)
        {
            if (!deckVoid || !deckVoid.activeSelf) return;
            if (since > .1f && tear == 0) Cue("mare_racha", .8f);
            tear = Mathf.SmoothStep(0, 1, (since - .1f) / 2.06f);
            if (tear >= 1) { deckVoid.SetActive(false); return; }
            // O rasgo começa antes da arquibancada, mesmo olhando para fora da arena.
            var eye = Player.LocalPlayer.Camera.Cam.transform.position - Seen.Center;
            float sweep = Mathf.SmoothStep(0, 1, (since - 1.03f) / .73f);
            deckVoid.transform.localPosition = Vector3.Lerp(eye, Vector3.zero, sweep);
            deckNight.T.localScale = crest.T.localScale = Vector3.one * (3.2f + 33 * sweep);
            deckSpray.Tick(since, 7 + 26*sweep, 1 - sweep);
            deckNight.Sky(since, tear);
            TraceEdge(deckNight, since, tear);
        }

        private static void TraceEdge(Surface sky, float time, float cut)
        {
            crest.T.gameObject.SetActive(cut > 0 && cut < 1);
            if (cut <= 0 || cut >= 1) return;
            for (int i = 0; i <= Surface.Segments; i++)
            {
                var edge = sky.Points[sky.Index(i, sky.Rows)];
                var tangent = (Vector3.up - edge * edge.y).normalized;
                crest.Points[2*i] = edge - tangent * .24f;
                crest.Points[2*i+1] = edge + tangent * .24f;
            }
            crest.Upload();
            crest.Flow(time * .66f, Mathf.Clamp01(Mathf.Min(cut, 1 - cut) * 8));
        }

        private static void Release(ref Surface s)
        {
            if (s != null && s.Mesh) Object.Destroy(s.Mesh);
            s = null;
        }

        private static void ClearVoid()
        {
            RenderPipelineManager.beginCameraRendering -= FaceHorizon;
            Release(ref night); Release(ref limb); Release(ref current); Release(ref column); Release(ref spire);
            if (islandSpray != null) Object.Destroy(islandSpray.Mesh);
            islandSpray = null;
            voidRoot = null;
        }

        private static void ClearDeckVoid()
        {
            Release(ref deckNight); Release(ref crest); Release(ref undertow);
            if (deckSpray != null) Object.Destroy(deckSpray.Mesh);
            deckSpray = null;
            deckVoid = null;
        }
    }
}
