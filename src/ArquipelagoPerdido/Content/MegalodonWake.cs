using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    // Efeito local: acompanha a posição replicada, inclusive no intervalo entre os
    // avisos de ataque. Não cria uma segunda criatura nem altera os colisores.
    internal sealed class MegalodonWake
    {
        private const int Echoes = 5;
        private const float Lifetime = .54f;
        private readonly GameObject _root = new GameObject("Megalodon / Véu");
        private readonly Layer[] _echo = new Layer[Echoes];
        private readonly Layer[] _eddies = new Layer[2];
        private Vector3[] _rest, _deformed;
        private readonly Vector2[] _bend;
        private readonly float[] _tail;
        private readonly Transform[] _bones;
        private readonly Matrix4x4[] _bind;
        private readonly float _scale;
        private Matrix4x4 _headMatrix, _tailMatrix;
        private Vector2 _flex;
        private Texture2D _skin, _spray;
        private float _next, _lastPulse, _height;
        private Vector3 _lastMouth;
        private float _jawFloor;
        private int _cursor, _pulse;
        private bool _initialized, _above;
        public int Rising, Sinking, Traces;
        public float MaxJawError;

        private sealed class Layer
        {
            public GameObject Obj;
            public Material Mat;
            public Mesh Mesh;
            public float Time = -10f, Power;
            public Vector3 Drift;
            public bool Rising;

            public Layer(Transform root, string name, Shader shader, Texture tex, int order)
            {
                Obj = Vfx.MeshObject(name, out Mesh);
                Obj.transform.SetParent(root, false);
                Mat = new Material(shader) { name = name, renderQueue = order };
                Mat.SetOverrideTag("RenderType", "Transparent");
                Mat.SetFloat("_Surface", 1f);
                Mat.SetFloat("_ZWrite", 0f);
                Mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                Mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                Mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                Mat.SetShaderPassEnabled("ShadowCaster", false);
                Mat.SetTexture("_BaseMap", tex);
                Obj.GetComponent<MeshRenderer>().sharedMaterial = Mat;
                Obj.SetActive(false);
            }

            public void Tint(Color tint, float alpha)
            {
                bool visible = alpha > .008f;
                if (Obj.activeSelf != visible) Obj.SetActive(visible);
                if (!visible) return;
                tint.a = alpha;
                Mat.SetColor("_BaseColor", tint);
            }
        }

        // Tinta escura sobre a areia clara, filamentos luminosos nas bordas e
        // guelras. A textura dos redemoinhos fecha na emenda angular.
        private static Texture2D Paint(bool whirl)
        {
            const int w = 256, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
                { wrapMode = TextureWrapMode.Clamp, name = whirl ? "Ruptura" : "Eco abissal" };
            var pixels = new Color32[w*h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f), v = y / (h - 1f);
                float a = u * Mathf.PI * 2f;
                float b = whirl ? Mathf.Cos(a) * 4f : u * 6f;
                float c = whirl ? Mathf.Sin(a) * 4f + v * 1.8f : v * 5f;
                float n = Mathf.PerlinNoise(b + 8f, c + 8f);
                float thread = Mathf.PerlinNoise(b * 3f + 10f, c * 4f + n * 3f + 20f);
                float vein = Mathf.SmoothStep(0f, 1f, (thread + .4f*n - .62f) * 3.3f);
                Color col;
                if (whirl)
                {
                    float ridge = Mathf.Clamp01(1f - Mathf.Abs(v - .47f - .22f*(n-.5f)) * 10f);
                    col = Color.Lerp(new Color(.012f,.053f,.12f), new Color(.015f,.85f,.62f), vein*.82f + .13f);
                    col = Color.Lerp(col, new Color(.72f,1f,.93f), ridge + vein * .16f);
                    col.a = Mathf.Pow(Mathf.Max(0f,Mathf.Sin(v * Mathf.PI)),1.65f) * Mathf.Clamp01(.22f + .72f * vein + ridge);
                }
                else
                {
                    float stripe = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(146f*u + 9f*v)), 6f);
                    float gills = u > .23f && u < .39f ? stripe : 0f;
                    float light = Mathf.SmoothStep(0f,1f,(v - .57f) * 4.1f);
                    col = Color.Lerp(new Color(.008f,.038f,.11f), new Color(.01f,.73f,.61f), .03f + .66f*vein + light*.41f);
                    col = Color.Lerp(col, new Color(.66f,1f,.95f), light*.64f + gills);
                    float eye = new Vector2((u-.077f)*47f,(v-.499f-1.3f*(u-.077f))*36f).sqrMagnitude;
                    col = Color.Lerp(col,new Color(.86f,1f,.98f),Mathf.Clamp01(1.5f-eye));
                    col.a = Mathf.Lerp(1f,.41f,u) * (.78f + .22f*thread);
                }
                pixels[x+y*w] = col;
            }
            tex.SetPixels32(pixels);
            tex.Apply(true,true);
            return tex;
        }

        public static MegalodonWake Create(SkinnedMeshRenderer skin)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader || !shader.isSupported || !Assets.Htfm.Exists("fish_megalodon")) return null;
            if (!skin || !skin.sharedMesh || skin.bones.Length < 2 || skin.sharedMesh.bindposes.Length < 2) return null;
            var model = Assets.Htfm.Load("fish_megalodon");
            foreach (var (part, _) in model.Parts)
                if (part.material == "specter")
                    return new MegalodonWake(shader, part, skin, model.Raw.bounds.max[0] - model.Raw.bounds.min[0]);
            return null;
        }

        private MegalodonWake(Shader shader, Assets.HtfmPart part, SkinnedMeshRenderer skin, float length)
        {
            _skin = Paint(false);
            _spray = Paint(true);
            MakeStrands(shader);
            // Só a pele do modelo original, sem duplicar dentes, olhos ou esqueleto.
            int count = part.v.Length / 3;
            _bones = skin.bones;
            _bind = skin.sharedMesh.bindposes;
            _scale = skin.sharedMesh.bounds.size.x / length;
            _tail = new float[count];
            _rest = new Vector3[count];
            _bend = new Vector2[count];
            _deformed = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float x = part.v[i*3], y = part.v[i*3+1], z = part.v[i*3+2];
                _rest[i] = new Vector3(x,y,z)*_scale;
                _bend[i] = MegalodonBody.Flexion(x)*_scale;
                if (part.bw != null)
                {
                    var bw = Assets.HtfmModel.Bw(part.bw,i);
                    _tail[i] = bw.boneIndex0 == 1 ? bw.weight0 : bw.weight1;
                }
                uv[i] = new Vector2((x+1.16f)/2.7f, (z + .43f * Mathf.Abs(y) + .36f)/1.1f);
            }
            for (int i = 0; i < _echo.Length; i++)
            {
                var l = _echo[i] = new Layer(_root.transform, "Eco do Megalodon", shader, _skin, 3005);
                l.Mesh.vertices = _rest;
                l.Mesh.uv = uv;
                l.Mesh.triangles = part.t;
                l.Mesh.bounds = new Bounds(Vector3.back * 5f, new Vector3(24,18,32));
            }
            for (int i = 0; i < _eddies.Length; i++)
            {
                var l = _eddies[i] = new Layer(_root.transform, "Fenda espectral", shader, _spray, 3003);
                l.Mat.SetFloat("_Cull",0f);
                BuildVortex(l.Mesh);
            }
        }

        // Anel côncavo com cristas assimétricas, uma borda baixa de espuma e
        // mechas que torcem até a ponta. O raio unitário é a base da crista.
        private static void BuildVortex(Mesh mesh)
        {
            const int n = 80, m = 9;
            var v = new Vector3[(n+1)*m];
            var uv = new Vector2[v.Length];
            var tri = new int[n*(m-1)*6];
            int k = 0;
            for (int i = 0; i <= n; i++)
            {
                float u = i/(float)n, a = u*Mathf.PI*2f;
                float wave = .52f + .24f*Mathf.Sin(7*a) + .14f*Mathf.Cos(13*a) + .1f*Mathf.Sin(23*a);
                for (int j = 0; j < m; j++)
                {
                    float t = j/(m-1f), curl = Mathf.Max(0f, t*2f-1f);
                    float r = Mathf.Lerp(.02f,1.48f,t) + .24f*wave*t;
                    float angle = a + .64f*curl + .08f*wave;
                    int p = i*m + j;
                    v[p] = new Vector3(Mathf.Sin(angle)*r, .07f + wave*(.11f*t + curl*curl), Mathf.Cos(angle)*r);
                    uv[p] = new Vector2(u,t);
                    if (i == n || j == m-1) continue;
                    tri[k++]=p; tri[k++]=p+1; tri[k++]=p+m;
                    tri[k++]=p+m; tri[k++]=p+1; tri[k++]=p+m+1;
                }
            }
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.triangles = tri;
        }
        // Duas linhas finas de cada lado, da órbita até o rastro. As amostras
        // ficam no espaço da ilha e se apagam ao perder contato com a costa.
        private const int Points = 30, Strands = 4;
        private readonly Vector3[] _path = new Vector3[Strands*Points];
        private readonly Vector3[] _ribbon = new Vector3[Strands*Points*2];
        private readonly float[] _strength = new float[Points];
        private Layer _current;
        private Texture2D _silk;
        private float _sampleAt;
        private void MakeStrands(Shader shader)
        {
            _silk = new Texture2D(64,32,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[64*32];
            for (int y=0;y<32;y++)
            for (int x=0;x<64;x++)
            {
                float d = Mathf.Abs(y/15.5f-1f);
                var col = Color.Lerp(new Color(.01f,.36f,.32f),new Color(.67f,1f,.96f),Mathf.Pow(1f-d,5f));
                col.a = Mathf.Pow(1f-d,1.35f)*Mathf.SmoothStep(1f,0f,x/63f);
                pixels[y*64+x] = col;
            }
            _silk.SetPixels32(pixels);
            _silk.Apply(false,true);
            _current = new Layer(_root.transform,"Fios de maré",shader,_silk,3007);
            _current.Mat.SetFloat("_Cull",0f);
            var uv = new Vector2[_ribbon.Length];
            var tri = new int[Strands*(Points-1)*6];
            int k=0;
            for (int i=0;i<Strands*Points;i++)
            {
                int b = i*2, j=i%Points;
                uv[b] = new Vector2(j/(Points-1f),0f);
                uv[b+1] = new Vector2(j/(Points-1f),1f);
                if (j==Points-1) continue;
                tri[k++]=b; tri[k++]=b+1; tri[k++]=b+2;
                tri[k++]=b+1; tri[k++]=b+3; tri[k++]=b+2;
            }
            _current.Mesh.vertices = _ribbon;
            _current.Mesh.uv = uv;
            _current.Mesh.triangles = tri;
        }

        private void Flow(Vector3 c, Vector3 f, float ground, float power, Color tint)
        {
            float now = Time.time;
            var right = Vector3.Cross(Vector3.up,f);
            bool tick = now >= _sampleAt;
            if (tick)
            {
                _sampleAt = now+.024f;
                System.Array.Copy(_strength,0,_strength,1,Points-1);
            }
            _strength[0] = power;
            float peak = 0;
            for (int j=0;j<Points;j++) peak = Mathf.Max(peak,_strength[j]);
            _current.Tint(tint,peak);
            if (peak < .01f) return;
            for (int i=0;i<Strands;i++)
            {
                int b = i*Points;
                bool outer = i>1;
                float sign = i%2==0 ? 1f : -1f;
                var anchor = outer ? new Vector3(-.41f,.32f*sign,.045f) : new Vector3(-.85f,.245f*sign,.091f);
                Vector3 start = _headMatrix.MultiplyPoint3x4(anchor*_scale);
                start.y = Mathf.Max(ground+(outer ? .39f : .67f),start.y);
                if (tick) System.Array.Copy(_path,b,_path,b+1,Points-1);
                _path[b] = start;
                for (int j=0;j<Points;j++)
                {
                    int id = b+j;
                    float u = j/(Points-1f);
                    var p = _path[id];
                    if (j>0 && (_strength[j]<.005f || (p-_path[id-1]).sqrMagnitude>25f))
                        p = _path[id] = _path[id-1];
                    float curl = u*8f + now*4f + i*2.4f;
                    p += (right*(sign*(1.6f+Mathf.Sin(curl))) + Vector3.up*(1.4f+.83f*Mathf.Cos(curl)))*u;
                    var tangent = _path[b+Mathf.Max(0,j-1)] - _path[b+Mathf.Min(Points-1,j+1)];
                    var axis = Vector3.Cross(tangent,Vector3.up).normalized + Vector3.up * (outer ? .5f : -.65f);
                    if (axis.sqrMagnitude < .5f) axis = right;
                    float w = (outer ? .4f : .23f)*(1f-u)*_strength[j]*Mathf.Clamp01(j*.62f);
                    _ribbon[2*id] = p-axis*w;
                    _ribbon[2*id+1] = p+axis*w;
                }
            }
            _current.Mesh.vertices = _ribbon;
            _current.Mesh.bounds = new Bounds(c,Vector3.one*90f);
        }

        // Mesmo skinning de dois ossos da pele visível, com os pesos do Blender.
        // Cada amostra permanece na posição da travessia, sem projetar o corpo no chão.
        private void Pose(Layer l, Vector3 c)
        {
            for (int i=0;i<_rest.Length;i++)
            {
                var p = _rest[i];
                p.y += Vector2.Dot(_flex,_bend[i]);
                var v = _headMatrix.MultiplyPoint3x4(p);
                if (_tail[i] > 0f) v = Vector3.LerpUnclamped(v,_tailMatrix.MultiplyPoint3x4(p),_tail[i]);
                _deformed[i] = v-c;
            }
            l.Mesh.vertices = _deformed;
            l.Obj.transform.position = c;
        }

        private void Cross(Vector3 point, Vector3 direction, bool rise)
        {
            _lastPulse = Time.time;
            if (rise) Rising++; else Sinking++;
            var l = _eddies[_pulse++ % 2];
            l.Rising = rise;
            l.Time = Time.time;
            l.Obj.transform.position = point + Vector3.up * .09f;
            l.Drift = direction * (rise ? 1.6f : 3.7f);
            Vfx.Burst(point, Vfx.Pal(14,27), rise ? 19 : 12, 3f, rise ? 10f : 6f, .3f, .76f, .14f, 15f, false, .82f, 2.5f);
            Vfx.Burst(point, Vfx.Mint, 18, 2f, 7f, .32f, .87f, .085f, rise ? 3f : -2f, true, .9f, 5f);
            if (Plugin.DevMode.Value) Plugin.L.LogInfo($"[véu] {(rise ? "emersão" : "imersão")} em {point}, ecos {Traces}");
        }

        // Filtra as elevações estreitas (âncoras, barris e vigas) só no efeito.
        private static float Ground(Vector3 at)
        {
            float y = MegalodonBody.Floor(at);
            if (y < WaterManager.WaterHeight+2.45f) return y;
            float x = Mathf.Min(MegalodonBody.Floor(at + Vector3.right*1.8f), MegalodonBody.Floor(at - Vector3.right*1.8f));
            float z = Mathf.Min(MegalodonBody.Floor(at + Vector3.forward*1.8f), MegalodonBody.Floor(at - Vector3.forward*1.8f));
            return Mathf.Min(y, Mathf.Min(x,z)+.12f);
        }

        public void Tick(Rigidbody rig, Vector3 c, Vector3 mouth, Vector2 flex, bool fury, float dt)
        {
            if (!_root || !rig || !_bones[0] || !_bones[1]) return;
            _headMatrix = _bones[0].localToWorldMatrix * _bind[0];
            _tailMatrix = _bones[1].localToWorldMatrix * _bind[1];
            _flex = flex;
            if (Plugin.DevMode.Value)
            {
                var anchor = _headMatrix.MultiplyPoint3x4(new Vector3(-.978f,0f,-.092f)*_scale);
                MaxJawError = Mathf.Max(MaxJawError,Vector3.Distance(anchor,mouth));
            }
            float now = Time.time;
            var forward = rig.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            forward.Normalize();
            float k = !_initialized || (mouth-_lastMouth).sqrMagnitude > 144f ? 1f : 1f-Mathf.Exp(-18f*dt);
            float level = _jawFloor = Mathf.Lerp(_jawFloor,Ground(mouth),k);
            bool nose = level > WaterManager.WaterHeight + .08f;
            float h = mouth.y - level;
            var step = mouth - _lastMouth;
            if (!_initialized || step.sqrMagnitude > 144f)
            {
                _above = h > 0f;
                _initialized = true;
                step = Vector3.zero;
            }
            // Histerese e sentido vertical impedem disparos sobre pequenos desníveis.
            if ((_above && h < -.24f) || (!_above && h > .16f))
            {
                _above = !_above;
                if (nose && now - _lastPulse > .28f && Mathf.Abs(step.y) > dt*1.8f)
                {
                    var at = Vector3.Lerp(_lastMouth, mouth, Mathf.InverseLerp(_height, h, 0f));
                    at.y = level;
                    Cross(at, forward, _above);
                }
            }
            _height = h;
            _lastMouth = mouth;
            // No cerco só a dorsal real corta a areia. Os ecos nascem quando
            // a boca rompe o solo e acompanham a cauda durante a reentrada.
            var tint = fury ? new Color(.8f,1.1f,1.8f) : Color.white;
            bool crossing = now - _lastPulse < (_above ? 1.25f : .45f) && _lastPulse > 0f;
            float power = crossing ? Mathf.SmoothStep(0f,1f,(c.y-level+4.4f)/4f) : 0f;
            Flow(c,forward,level,power,tint);
            if (now >= _next && power > .05f)
            {
                _next = now + Lifetime/Echoes;
                var ghost = _echo[_cursor++ % Echoes];
                Pose(ghost,c);
                ghost.Power = .39f*power;
                ghost.Drift = Vector3.up*.24f;
                ghost.Time = now;
                Traces++;
            }
            for (int i=0;i<_echo.Length;i++)
            {
                var ghost = _echo[i];
                float t = Mathf.Clamp01((now-ghost.Time)/Lifetime);
                ghost.Tint(new Color(.48f,1.46f,1.43f),ghost.Power*(1f-t)*(1f-t)*Mathf.SmoothStep(0f,1f,t/.14f));
                if (t < 1f) ghost.Obj.transform.position += ghost.Drift*dt;
            }

            for (int i=0;i<_eddies.Length;i++)
            {
                var l = _eddies[i];
                float u = Mathf.Clamp01((now-l.Time)/(l.Rising ? 1.02f : 1.34f));
                l.Tint(tint, (1f-u*u)*.97f);
                if (u >= 1f) continue;
                float size = l.Rising ? Mathf.Lerp(1.4f,5.8f,1f-(1f-u)*(1f-u)) : Mathf.Lerp(4.65f,.4f,u*u);
                float height = (l.Rising ? 6.1f : 4.1f) * Mathf.Sin(Mathf.Pow(u,.65f)*Mathf.PI);
                var tr = l.Obj.transform;
                tr.position += l.Drift*dt;
                tr.rotation = Quaternion.Euler(0f, (l.Rising ? 105f : -154f)*u,0f);
                tr.localScale = new Vector3(size,height+.2f,size);
            }
        }

        public void Dispose()
        {
            foreach (var list in new[] { _echo, _eddies })
                foreach (var l in list) { Object.Destroy(l.Mesh); Object.Destroy(l.Mat); }
            Object.Destroy(_current.Mesh);
            Object.Destroy(_current.Mat);
            Object.Destroy(_silk);
            Object.Destroy(_skin);
            Object.Destroy(_spray);
            Object.Destroy(_root);
        }
    }
}
