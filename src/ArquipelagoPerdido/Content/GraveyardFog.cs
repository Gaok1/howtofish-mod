using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Névoa local do Cemitério, com o mesmo ciclo de vida da ilha.</summary>
    internal sealed class GraveyardFog : MonoBehaviour
    {
        private static GraveyardFog _owner;
        private float _density, _start, _end, _amount;
        private Color _color;
        private bool _applied;
        private Material _sky;
        private ColorAdjustments _grade;
        private Color _originalTint;
        private float _exposure;
        private bool _tintOverride, _exposureOverride;
        private static readonly string[] Horizon = { "_BottomDayColor", "_BottomSunriseColor", "_BottomNightColor", "_TopDayColor", "_TopNightColor" };
        private readonly Color[] _original = new Color[Horizon.Length];
        private static readonly Color Mist = new Color(.145f, .31f, .335f);
        private static readonly Color Zenith = new Color(.024f, .075f, .125f);
        // Arcos de neblina presos ao relevo. O próprio formato se afina nas
        // pontas. Nenhum vértice depende da direção de visão.
        private const int Shore = 30, Banks = 66, Steps = 16, Rows = 7, Layers = 3;
        private const int Span = (Steps+1)*Rows;
        private readonly Vector3[] _rest = new Vector3[Banks*Layers*Span];
        private readonly Vector3[] _vertices = new Vector3[Banks*Layers*Span];
        private readonly Vector2[] _uv = new Vector2[Banks*Layers*Span];
        private readonly float[] _alpha = new float[Banks*Layers*Span];
        private readonly Vector3[] _normal = new Vector3[Banks*Layers];
        internal static Transform PreviewCamera;
        private Material _vapor;
        private Mesh _banks;
        private Texture2D _cloud;
        private GameObject _mistObject;
        private float _refresh;
        // 1.2.4: peso da nevoa verde (GreenFog), 0 a 1 em GreenFog.Fade segundos; a cor da Mist e dos vapores puxa para ela
        private float _green;
        private Color _mist = Mist;
        private static readonly Color GreenVapor = new Color(.74f, 1f, .62f);

        private void Start()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader || !shader.isSupported) return;
            _vapor = new Material(shader) { name = "Bruma da enseada", renderQueue = 3001 };
            _vapor.SetOverrideTag("RenderType","Transparent");
            _vapor.SetFloat("_Surface", 1f);
            _vapor.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _vapor.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _vapor.SetFloat("_ZWrite", 0f);
            _vapor.SetFloat("_Cull", 0f);
            _vapor.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _vapor.SetShaderPassEnabled("ShadowCaster", false);
            // A coordenada U representa a densidade local, com zero exato na
            // borda e junto à câmera. Sem mipmaps que contaminem o contorno.
            _cloud = new Texture2D(128,1,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[128];
            for (int i=0;i<128;i++)
                pixels[i] = new Color(.57f,.92f,.84f,Mathf.Pow(i/127f,1.8f)*.18f);
            _cloud.SetPixels32(pixels);
            _cloud.Apply(false,true);
            _vapor.SetTexture("_BaseMap", _cloud);
            _mistObject = Vfx.MeshObject("ArqBruma", out _banks);
            _mistObject.transform.SetParent(transform, false);
            _mistObject.GetComponent<MeshRenderer>().sharedMaterial = _vapor;
            var indices = new int[Banks*Layers*Steps*(Rows-1)*6];
            int k = 0;
            for (int i=0; i<Banks; i++)
            {
                float a = i*2.39996f;
                bool near = i < Shore;
                float radius = near ? 5f + Mathf.Sqrt(i/(float)Shore)*38f
                    : Mathf.Lerp(42f,118f,(i-Shore)/(float)(Banks-Shore));
                var radial = new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a));
                var origin = radial*radius;
                float length = near ? 11f+i%6 : 23f+i%10;
                float floor = near ? MegalodonBody.Floor(transform.position+origin) : WaterManager.WaterHeight;
                for (int layer=0;layer<Layers;layer++)
                {
                    var side = Quaternion.AngleAxis((near ? 62f : 85f)+layer*34f,Vector3.up)*radial;
                    var across = Vector3.Cross(side,Vector3.up);
                    var crossSection = layer == 2 ? across * (near ? 6f : 13f) : Vector3.up * (near ? 3f : 5.4f);
                    _normal[i*Layers+layer] = layer == 2 ? Vector3.up : across;
                    for (int j=0;j<=Steps;j++)
                    {
                        float x = j/(float)Steps, f = Mathf.Sin(x*Mathf.PI);
                        var p = origin + side*((2*x-1f)*length)
                            + across*((layer-1f)*2.5f);
                        p.y = floor-transform.position.y + (near ? .87f : 1.28f)
                            + .41f*Mathf.Sin(7f*x+a+layer);
                        for (int r=0;r<Rows;r++)
                        {
                            float y = r/(Rows-1f), h = 2*y-1;
                            int b = (i*Layers+layer)*Span+j*Rows+r;
                            float n = Mathf.PerlinNoise(x*5f+i*3.3f,y*2.7f+layer);
                            _rest[b] = p + crossSection*(h*f*(.86f+.2f*Mathf.Sin(5*x+a)));
                            _alpha[b] = Mathf.Clamp01(f*(1-h*h)*(.47f+.88f*n));
                            if (r==Rows-1 || j==Steps) continue;
                            indices[k++]=b; indices[k++]=b+Rows; indices[k++]=b+1;
                            indices[k++]=b+1; indices[k++]=b+Rows; indices[k++]=b+Rows+1;
                        }
                    }
                }
            }
            _banks.vertices = _rest;
            _banks.uv = _uv;
            _banks.triangles = indices;
            _banks.bounds = new Bounds(Vector3.zero,new Vector3(340f,34f,340f));
        }

        private void Drift(Vector3 eye, float k)
        {
            if (!_banks) return;
            _mistObject.SetActive(true);
            var vapor = Color.Lerp(Color.white, GreenVapor, _green);
            vapor.a = k;
            _vapor.SetColor("_BaseColor", vapor);
            if (Time.time < _refresh) return;
            _refresh = Time.time + 1f/30f;
            eye = transform.InverseTransformPoint(eye);
            for (int i=0;i<Banks*Layers;i++)
            {
                float t = Time.time*(.14f+.016f*(i%5)) + i*5.1f;
                var drift = new Vector3(3.2f*Mathf.Sin(t),.29f*Mathf.Sin(t*1.6f),1.5f*Mathf.Cos(t));
                for (int j=0;j<=Steps;j++)
                {
                    float billow = Mathf.Sin(t*1.63f+j*.58f);
                    var offset = drift + Vector3.up*(billow*.31f);
                    for (int r=0;r<Rows;r++)
                    {
                        int b = i*Span+j*Rows+r;
                        _vertices[b] = _rest[b]+offset;
                        // Dissipa a camada antes do plano de corte e ao olhar
                        // de perfil. Só a opacidade depende da distância.
                        var delta = _vertices[b]-eye;
                        float d2 = delta.sqrMagnitude;
                        float dot = Vector3.Dot(delta,_normal[i]);
                        float soft = Mathf.SmoothStep(0f,1f,(d2-25f)/150f)
                            * Mathf.SmoothStep(0f,1f,dot*dot/(.32f*d2+.001f));
                        _uv[b] = new Vector2(_alpha[b]*soft*(.89f+.11f*billow),.5f);
                    }
                }
            }
            _banks.vertices = _vertices;
            _banks.uv = _uv;
        }

        private void OnDestroy()
        {
            if (_banks) Destroy(_banks);
            if (_cloud) Destroy(_cloud);
            if (_vapor) Destroy(_vapor);
        }

        // O jogo altera o ambiente ao mergulhar e ao mudar a hora do dia.
        public static void OnGameFog()
        {
            if (!_owner || !_owner._applied) return;
            RenderSettings.fogStartDistance = _owner._start;
            RenderSettings.fogEndDistance = _owner._end;
            _owner._applied = false;
            _owner.RestoreSky();
        }

        private void LateUpdate()
        {
            _green = Mathf.MoveTowards(_green, GreenFog.Active ? 1f : 0f, Time.deltaTime / GreenFog.Fade);
            _mist = Color.Lerp(Mist, GreenFog.Tint, _green);
            var camera = GameInfo.CurCamera;
            // 1.3.0: o Cemiterio fica montado mesmo com o foco em outra ilha; vale so a distancia da camera (abaixo)
            if (!camera || Blizzard.Underwater || Blizzard.Inst)
            {
                Restore();
                return;
            }
            var eye = PreviewCamera ? PreviewCamera.position : camera.transform.position;
            float distance = Vector3.Distance(eye, transform.position);
            float target = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(108f, 245f, distance));
            _amount = Mathf.MoveTowards(_amount, target, Time.deltaTime * .75f);
            if (_amount <= 0f) { Restore(); return; }
            if (!_applied)
            {
                _owner = this;
                _density = RenderSettings.fogDensity;
                _color = RenderSettings.fogColor;
                _start = RenderSettings.fogStartDistance;
                _end = RenderSettings.fogEndDistance;
                if (GameInfo.GlobalVolume && GameInfo.GlobalVolume.profile.TryGet<ColorAdjustments>(out _grade))
                {
                    _originalTint = _grade.colorFilter.value;
                    _exposure = _grade.postExposure.value;
                    _tintOverride = _grade.colorFilter.overrideState;
                    _exposureOverride = _grade.postExposure.overrideState;
                }
                _sky = RenderSettings.skybox;
                for (int i = 0; _sky && i < Horizon.Length; i++)
                    if (_sky.HasProperty(Horizon[i])) _original[i] = _sky.GetColor(Horizon[i]);
                _applied = true;
            }
            float k = _amount * (.95f + .05f * Mathf.Sin(Time.time * .42f));
            Drift(eye,k);
            if (_grade)
            {
                // A saturação e a vinheta continuam sob o controle do jogador.
                _grade.colorFilter.overrideState = _grade.postExposure.overrideState = true;
                _grade.colorFilter.value = Color.Lerp(_originalTint,new Color(.70f,.87f,.94f),k);
                _grade.postExposure.value = _exposure - 1.08f*k;
            }
            float density = RenderSettings.fogMode == FogMode.ExponentialSquared ? .031f : .037f;
            RenderSettings.fogDensity = Mathf.Lerp(_density, density, k);
            RenderSettings.fogColor = Color.Lerp(_color, _mist, k);
            if (RenderSettings.fogMode == FogMode.Linear)
            {
                RenderSettings.fogStartDistance = Mathf.Lerp(_start, 3f, k);
                RenderSettings.fogEndDistance = Mathf.Lerp(_end, 65f, k);
            }
            for (int i = 0; _sky && i < Horizon.Length; i++)
                if (_sky.HasProperty(Horizon[i])) _sky.SetColor(Horizon[i], Color.Lerp(_original[i], i < 3 ? _mist : Zenith, k * .94f));
        }

        private void RestoreSky()
        {
            for (int i = 0; _sky && i < Horizon.Length; i++)
                if (_sky.HasProperty(Horizon[i])) _sky.SetColor(Horizon[i], _original[i]);
            _sky = null;
            if (_grade)
            {
                _grade.colorFilter.value = _originalTint;
                _grade.postExposure.value = _exposure;
                _grade.colorFilter.overrideState = _tintOverride;
                _grade.postExposure.overrideState = _exposureOverride;
                _grade = null;
            }
        }

        private void Restore()
        {
            if (_mistObject) _mistObject.SetActive(false);
            if (_owner != this || !_applied) return;
            if (!Blizzard.Underwater)
            {
                RenderSettings.fogDensity = _density;
                RenderSettings.fogColor = _color;
                RenderSettings.fogStartDistance = _start;
                RenderSettings.fogEndDistance = _end;
            }
            RestoreSky();
            _applied = false;
        }

        private void OnDisable()
        {
            Restore();
            if (_owner == this) _owner = null;
        }
    }
}
