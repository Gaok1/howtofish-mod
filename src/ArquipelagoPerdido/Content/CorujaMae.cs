using System;
using System.IO;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Coruja-mae (segunda metade da luta da 214), em todo cliente. O filhote (a coruja de ~4,8 m de envergadura) some na
    /// neve e a mesma criatura volta 8x maior: o pai dos ossos (Armature) cresce e leva junto a malha e os colisores (os
    /// do albatroz ficam nos ossos das asas e do corpo), entao o tiro de cada cliente acerta o corpo grande. Quem manda e
    /// a SyncVar (_animState com o bit 0x80, ver CorujaPose), nao um evento: quem entra no meio da luta ja ve a mae.
    /// A malha vira a da mae (boss_coruja_mae.htfm, mesmo esqueleto do filhote: femea adulta barrada, coroa e pingentes
    /// de gelo); sem o arquivo, fica a do filhote em tamanho de mae.
    /// A nevoa e do mundo inteiro (Blizzard) e o corpo dela pega o fog por completo, chegando e na luta: ela se disfarca
    /// na nevoa clara e so se ve o vulto das asas quando ja esta perto. Tambem e daqui: os olhos, dois pontos fracos que
    /// atravessam a nevoa so de perto (aneis presos ao osso da cabeca, no plano dos olhos da malha, sem fog, sempre te
    /// encarando), a folha de nevoa que a Blizzard passa pela camera, o nome na barra do chefe e o corpo dela sem colidir
    /// com o barco.
    /// </summary>
    [DefaultExecutionOrder(150)] // depois da CorujaPose: os olhos seguem a cabeca ja posada
    internal sealed class CorujaMae : MonoBehaviour
    {
        /// <summary>Tamanho da mae em relacao ao filhote: ~39 m de envergadura, tronco de ~8 m (3x os ovos do ninho).</summary>
        public const float Scale = 8f;
        public static int Applied, Renamed;          // teste
        public static float Growth;                  // teste: tamanho atual
        /// <summary>Teste (FreeCam): os tufos e os olhos se viram para esta camera em vez da do jogador.</summary>
        public static Transform PreviewEye;
        /// <summary>Teste (fotos dos olhos): sem neve nem fiapos de nevoa na frente da camera.</summary>
        public static bool QaClear;

        // olhos do boss_coruja.htfm (espaco da malha: x para o lado, y para a frente, z para cima; discos de raio ~0,085);
        // a malha da mae traz os marcadores olho_r e olho_l
        private static readonly Vector3 EyeMesh = new Vector3(0.128f, 0.77f, 0.115f);
        private const float EyeMeshR = 0.085f;
        public const string MaeModel = "boss_coruja_mae";
        public static bool ModelSwapped; // teste

        private Creature _c;
        private CorujaPose _pose;
        private Transform _arm;
        private Vector3 _armBase;
        private float _k, _growRate;   // 0 filhote, 1 mae
        private float _fade;           // nevoa e olhos (0..1); some na morte
        private float _nextBoat;
        private bool _renamed, _headSet;
        private float _nextFog;
        private Object _boat;

        public static CorujaMae Of(Creature c) => c ? c.GetComponent<CorujaMae>() : null;

        /// <summary>Tamanho atual em relacao ao filhote (1 no filhote; cresce ate Scale).</summary>
        public static float SizeOf(Creature c)
        {
            var m = Of(c);
            return m ? m.Size : 1f;
        }

        private float Size => 1f + (Scale - 1f) * Mathf.SmoothStep(0f, 1f, _k);

        /// <summary>Chamado pela CorujaPose quando o bit da mae aparece. Escondida (sumiu na neve): ja surge grande.</summary>
        public static void Ensure(Creature c, CorujaPose pose, bool hidden)
        {
            if (!c || c.GetComponent<CorujaMae>()) return;
            var m = c.gameObject.AddComponent<CorujaMae>();
            m._c = c;
            m._pose = pose;
            m._growRate = hidden ? 1000f : 1f / 1.5f;
            m.Init();
        }

        private void Init()
        {
            var smr = _pose ? _pose.Skin : null;
            Vector3? eyeR = null, eyeL = null;
            if (smr)
            {
                _arm = smr.rootBone ? smr.rootBone.parent : null;
                if (!_arm || _arm == _c.transform) _arm = smr.rootBone;
                if (_arm) _armBase = _arm.localScale;
                try { SwapModel(smr, out eyeR, out eyeL); } catch (Exception e) { Plugin.L.LogWarning("[coruja] malha da mae: " + e.Message); }
            }
            try { BuildEyes(smr, eyeR, eyeL); } catch (Exception e) { Plugin.L.LogWarning("[coruja] olhos da mae: " + e.Message); }
            Blizzard.Begin(_c);
            Applied++;
            Plugin.L.LogInfo($"[coruja] Coruja-mae no cliente: {(_arm ? _arm.name : "sem armature")}, escala {Scale}x, malha {(ModelSwapped ? MaeModel : "do filhote")}, olhos {(_eyes ? _eyeShader : "sem")}");
        }

        /// <summary>
        /// Troca a malha do filhote pela da mae. Mesmo esqueleto e mesmos bindposes do albatroz (o htfm e exportado no
        /// espaco da malha dele), entao pose, colisores e garras continuam valendo.
        /// </summary>
        private static void SwapModel(SkinnedMeshRenderer smr, out Vector3? eyeR, out Vector3? eyeL)
        {
            eyeR = eyeL = null;
            if (!Htfm.Exists(MaeModel)) return;
            var model = Htfm.Load(MaeModel);
            var mesh = ModContent.BuildMesh(model, smr.sharedMesh, 1f, out var mats);
            smr.sharedMesh = mesh;
            smr.sharedMaterials = mats.Select(k => ModContent.FishMaterial(k, null)).ToArray();
            if (model.TryMarker("olho_r", out var r)) eyeR = r.Pos;
            if (model.TryMarker("olho_l", out var l)) eyeL = l.Pos;
            ModelSwapped = true;
        }

        private void LateUpdate()
        {
            if (!_c) { Destroy(this); return; }
            float dt = Time.deltaTime;
            bool dead = _c.IsDead;
            if (_k < 1f)
            {
                _k = Mathf.MoveTowards(_k, 1f, _growRate * dt);
                if (_arm) _arm.localScale = _armBase * Size;
            }
            Growth = Size;
            // tiro na cabeca: o jogo compara o z local do acerto com _headPos (0,1 no albatroz); na mae seria o peito todo
            if (!_headSet && _k >= 1f)
            {
                _headSet = true;
                try { R.Set(typeof(Creature), _c, "_headPos", Mathf.Max(R.Get<float>(typeof(Creature), _c, "_headPos"), 0.55f * 1.15f * Scale)); }
                catch (Exception e) { Plugin.L.LogWarning("[coruja] cabeca da mae: " + e.Message); }
            }
            // quem se afastou (a nevoa some aos 250 m, 420 m enquanto ela chega do horizonte) e voltou ganha a nevoa de novo
            if (!dead && !Blizzard.Inst && Time.time >= _nextFog)
            {
                _nextFog = Time.time + 1f;
                var me = Player.LocalPlayer;
                float range = Blizzard.Range(_c) - 10f;
                if (me && me.Transform && (me.Transform.position - transform.position).sqrMagnitude < range * range) Blizzard.Begin(_c);
            }
            // escondida no horizonte (modo 9): sem nevoa, olhos nem silhueta; aparecem juntos quando ela surge
            bool hidden = _pose && _pose.IsHidden;
            _fade = hidden ? 0f : Mathf.MoveTowards(_fade, dead ? 0f : 1f, dt / (dead ? 2.5f : 2f));
            var cam = PreviewEye ? PreviewEye : (GameInfo.CurCamera ? GameInfo.CurCamera.transform : null);
            if (cam)
            {
                Eyes(cam);
                Halo();
            }
            if (!_renamed) Rename();
            if (Time.time >= _nextBoat) { _nextBoat = Time.time + 2f; Boat(); }
        }

        private void OnDestroy()
        {
            if (_eyeRamp) Destroy(_eyeRamp);
            if (_eyes) Destroy(_eyes);
            if (_eyeMesh) Destroy(_eyeMesh);
            if (_eyeMat) Destroy(_eyeMat);
            if (_haloGo) Destroy(_haloGo);
        }

        // ------------------------------------------------------------------ folha de nevoa (a Blizzard usa em volta da camera)

        // a nevoa e do ambiente inteiro (fog do mundo + neve e fiapos passando pela camera, na Blizzard); nada de nuvem
        // presa ao corpo dela (o usuario reprovou: "da para ver que a nevoa esta so ao redor dela")
        internal const int Levels = 10, Cell = 128;
        private static Texture2D _atlas;
        private static int _shapes = 4, _wisps; // celulas da folha; as 2 ultimas da folha de volume sao fiapos
        private static string _puffSource = "";

        /// <summary>A folha de nevoa em 10 linhas de opacidade (ver Atlas), com quantas celulas tem e quantas sao fiapos.</summary>
        internal static Texture2D FogAtlas(out int shapes, out int wisps)
        {
            var t = Atlas();
            shapes = _shapes;
            wisps = _wisps;
            return t;
        }

        /// <summary>Material sem luz e transparente (como a bruma do Cemiterio).</summary>
        internal static Material Unlit(string name, Texture tex, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader || !shader.isSupported) return null;
            var m = new Material(shader) { name = name, renderQueue = additive ? 3100 : 3050 };
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_Surface", 1f);
            if (additive) m.SetFloat("_Blend", 2f);
            m.SetFloat("_SrcBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.SrcAlpha));
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetTexture("_BaseMap", tex);
            return m;
        }

        /// <summary>Rampa de 0 a 1 no U (halo dos olhos no Unlit do URP, se o shader sem fog faltar).</summary>
        private static Texture2D Ramp()
        {
            var t = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[64];
            for (int i = 0; i < 64; i++) { byte a = (byte)(i * 255 / 63); px[i] = new Color32(a, a, a, 255); }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// A folha de nevoa do Astra (art/coruja_mae/nevoa_volume.png: N celulas quadradas numa linha, as 2 ultimas
        /// fiapos; sem ela, os 4 tufos de nevoa_tufos.png) repetida em 10 linhas de opacidade: o Unlit do URP nao le cor
        /// de vertice, entao cada tufo escolhe a linha da opacidade que quer. Sem folha nenhuma, tufos redondos daqui.
        /// </summary>
        private static Texture2D Atlas()
        {
            if (_atlas) return _atlas;
            Color[] src = null;
            int sw = 0, sh0 = 0;
            string from = null;
            try
            {
                var load = typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                foreach (var file in new[] { "nevoa_volume.png", "nevoa_tufos.png" })
                {
                    var path = Path.Combine(Plugin.Dir, "art", "coruja_mae", file);
                    if (load == null || !File.Exists(path)) continue;
                    var tex = new Texture2D(2, 2);
                    if ((bool)load.Invoke(null, new object[] { tex, File.ReadAllBytes(path), false }) && tex.width >= tex.height * 2)
                    {
                        src = tex.GetPixels();
                        sw = tex.width;
                        sh0 = tex.height;
                        from = file;
                    }
                    Object.Destroy(tex);
                    if (src != null) break;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] folha de nevoa: " + e.Message); }
            bool volume = from == "nevoa_volume.png";
            _shapes = src != null ? (volume ? Mathf.Max(1, sw / sh0) : 4) : 4;
            _wisps = volume && _shapes >= 6 ? 2 : 0;
            int w = _shapes * Cell, h = Levels * Cell;
            var px = new Color[w * h];
            int cellSrc = src != null ? sw / _shapes : 0;
            for (int sh = 0; sh < _shapes; sh++)
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                    {
                        Color c;
                        if (src != null)
                        {
                            // media de uma caixa da folha (a celula grande encolhe para 128 sem serrilhar)
                            int x0 = sh * cellSrc + x * cellSrc / Cell, x1 = sh * cellSrc + (x + 1) * cellSrc / Cell;
                            int y0 = y * sh0 / Cell, y1 = (y + 1) * sh0 / Cell;
                            c = Color.clear;
                            float a = 0f;
                            int n = 0;
                            for (int yy = y0; yy < Mathf.Max(y0 + 1, y1); yy++)
                                for (int xx = x0; xx < Mathf.Max(x0 + 1, x1); xx++)
                                {
                                    var s = src[yy * sw + xx];
                                    c += new Color(s.r * s.a, s.g * s.a, s.b * s.a, 0f);
                                    a += s.a;
                                    n++;
                                }
                            c = a > 1e-4f ? new Color(c.r / a, c.g / a, c.b / a, a / n) : new Color(0.9f, 0.92f, 0.95f, 0f);
                        }
                        else
                        {
                            float dx = (x + 0.5f) / Cell * 2f - 1f, dy = (y + 0.5f) / Cell * 2f - 1f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            c = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r) * 0.85f);
                        }
                        for (int lv = 0; lv < Levels; lv++)
                        {
                            var o = c;
                            o.a *= (lv + 1f) / Levels;
                            px[(lv * Cell + y) * w + sh * Cell + x] = o;
                        }
                    }
            _atlas = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "ArqNevoaMaeAtlas" };
            _atlas.SetPixels(px);
            _atlas.Apply(true, true);
            _puffSource = src != null ? $"{from} ({_shapes} celulas)" : "tufos redondos";
            return _atlas;
        }

        // ------------------------------------------------------------------ olhos atraves da nevoa

        private GameObject _eyes;
        private Mesh _eyeMesh;
        private Material _eyeMat;
        private Texture2D _eyeRamp;
        private string _eyeShader = "";
        private Transform _head;
        private Vector3[] _ev;
        private const int EyeRim = 16, Rings = 3;
        // por olho, no espaco do osso da cabeca: o centro e os aneis (pupila, borda da iris, fim do halo) como desvio dele
        private readonly Vector3[] _eyeC = new Vector3[2];
        private readonly Vector3[] _eyeOff = new Vector3[2 * Rings * EyeRim];
        /// <summary>Teste: centros dos dois aneis em mundo (para conferir contra a cabeca nas fotos de lado e de 3/4).</summary>
        public static Vector3 EyeR, EyeL;
        /// <summary>Intensidade dos olhos (o brilho do video aprovado, coruja_mae_chegada_nevoa.mp4).</summary>
        internal static float EyeGlow = 1f;
        /// <summary>Os olhos ficam inteiros ate EyeFull m e somem aos EyeGone m.</summary>
        internal static float EyeFull = 45f, EyeGone = 75f;
        /// <summary>Teste: os olhos estao desenhados neste quadro.</summary>
        public static bool EyesShown;

        /// <summary>
        /// Os olhos ficam perdidos na nevoa: um anel azul-gelo em cada um, somado por cima da nevoa, deitado no plano do
        /// olho da malha (a frente da cabeca, +y no espaco da malha) e preso ao osso da cabeca pelo bindpose dela: posicao,
        /// giro e a escala da mae vem do proprio osso. De lado o anel fica de lado como o olho; de costas a cabeca o
        /// esconde. A pupila fica mais escura (o anel comeca nela) e o halo vai ate ~1,45x a iris; o brilho e o do video
        /// aprovado (coruja_mae_chegada_nevoa.mp4).
        /// Hidden/Internal-Colored nao tem fog (o brilho atravessa a neblina); sem ele, o Unlit do URP somando.
        /// </summary>
        private void BuildEyes(SkinnedMeshRenderer smr, Vector3? eyeR, Vector3? eyeL)
        {
            if (!smr || !_pose || !_pose.HeadBone) return;
            _head = _pose.HeadBone;
            int hi = Array.IndexOf(smr.bones, _head);
            var bp = smr.sharedMesh.bindposes;
            if (hi < 0 || hi >= bp.Length) return;
            // iris do modelo da mae: raio 0,093 (pupila 0,047), e a pupila fica 0,008 adiante do marcador
            bool mae = eyeR.HasValue && eyeL.HasValue;
            _eyeFwdLocal = bp[hi].MultiplyVector(Vector3.up).normalized; // a frente da cabeca (+y da malha) no osso
            float iris = mae ? 0.093f : EyeMeshR, pupil = iris * 0.5f, halo = iris * 1.45f, ahead = mae ? 0.014f : 0.01f;
            for (int e = 0; e < 2; e++)
            {
                var mk = e == 0 ? (eyeR ?? new Vector3(-EyeMesh.x, EyeMesh.y, EyeMesh.z)) : (eyeL ?? new Vector3(EyeMesh.x, EyeMesh.y, EyeMesh.z));
                var c = mk + Vector3.up * ahead; // malha: y e a frente, x o lado, z para cima
                _eyeC[e] = bp[hi].MultiplyPoint3x4(c);
                for (int ring = 0; ring < Rings; ring++)
                {
                    float r = ring == 0 ? pupil : ring == 1 ? iris : halo;
                    for (int j = 0; j < EyeRim; j++)
                    {
                        float ang = j * Mathf.PI * 2f / EyeRim;
                        var pm = c + (Vector3.right * Mathf.Cos(ang) + Vector3.forward * Mathf.Sin(ang)) * r;
                        _eyeOff[(e * Rings + ring) * EyeRim + j] = bp[hi].MultiplyPoint3x4(pm) - _eyeC[e];
                    }
                }
            }
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh && sh.isSupported)
            {
                // misturado por alfa, nao somado: somar azul no fog claro dava branco (os olhos sumiam na tempestade)
                _eyeMat = new Material(sh) { name = "Olhos da Coruja-mae", renderQueue = 3100 };
                _eyeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _eyeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _eyeMat.SetInt("_ZWrite", 0);
                _eyeMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                _eyeMat.SetInt("_Cull", 0);
                _eyeShader = sh.name;
            }
            else
            {
                _eyeRamp = Ramp();
                _eyeMat = Unlit("Olhos da Coruja-mae", _eyeRamp, true);
                if (!_eyeMat) return;
                _eyeShader = "URP Unlit";
            }
            _eyes = Vfx.MeshObject("ArqOlhosMae", out _eyeMesh);
            _eyes.GetComponent<MeshRenderer>().sharedMaterial = _eyeMat;
            int per = Rings * EyeRim;
            _ev = new Vector3[2 * per];
            var col = new Color[2 * per];
            var uv = new Vector2[2 * per];
            var tri = new int[2 * (Rings - 1) * EyeRim * 6];
            float[] lum = { 0.85f, 1f, 0f }; // opacidade: pupila, borda da iris, fim do halo (o olho cheio, como no video)
            int k = 0;
            for (int e = 0; e < 2; e++)
            {
                int b = e * per;
                for (int ring = 0; ring < Rings; ring++)
                    for (int j = 0; j < EyeRim; j++)
                    {
                        float l = lum[ring];
                        col[b + ring * EyeRim + j] = new Color(1f, 1f, 1f, l);
                        uv[b + ring * EyeRim + j] = new Vector2(l, 0.5f);
                    }
                for (int ring = 0; ring < Rings - 1; ring++)
                    for (int j = 0; j < EyeRim; j++)
                    {
                        int i0 = b + ring * EyeRim + j, i1 = b + ring * EyeRim + (j + 1) % EyeRim;
                        int o0 = i0 + EyeRim, o1 = i1 + EyeRim;
                        tri[k++] = i0; tri[k++] = o0; tri[k++] = o1;
                        tri[k++] = i0; tri[k++] = o1; tri[k++] = i1;
                    }
            }
            _eyeMesh.vertices = _ev;
            _eyeMesh.colors = col;
            _eyeMesh.uv = uv;
            _eyeMesh.triangles = tri;
        }

        private void Eyes(Transform cam)
        {
            if (!_eyes || !_head) return;
            // os dois pontos que te encaram na nevoa: atravessam o fog, mas so de perto (inteiros ate 45 m, somem aos 75 m:
            // "so ve os olhos quando ela esta bem pertinho, e ai ela esta gigante")
            float dEye = (cam.position - _head.position).magnitude;
            float farEye = 1f - Mathf.SmoothStep(0f, 1f, (dEye - EyeFull) / (EyeGone - EyeFull));
            bool show = _fade > 0.001f && !Blizzard.Underwater && farEye > 0.01f;
            EyesShown = show;
            _eyeVis = show ? _fade * farEye : 0f;
            _eyes.SetActive(show);
            if (!show) return;
            float glow = _fade * farEye * (0.92f + 0.08f * Mathf.Sin(Time.time * 7.3f));
            var tint = new Color(0.62f, 0.95f, 1f, Mathf.Clamp01(EyeGlow * glow)); // ciano gelo claro (o do video aprovado)
            if (_eyeMat.HasProperty("_Color")) _eyeMat.SetColor("_Color", tint);
            if (_eyeMat.HasProperty("_BaseColor")) _eyeMat.SetColor("_BaseColor", tint);
            // tudo pelo osso da cabeca: posicao, giro e a escala da mae (o pai dos ossos cresce 8x)
            var m = _head.localToWorldMatrix;
            _headFwd = m.MultiplyVector(_eyeFwdLocal).normalized;
            var mid = Vector3.zero;
            int per = Rings * EyeRim;
            for (int e = 0; e < 2; e++)
            {
                var c = m.MultiplyPoint3x4(_eyeC[e]);
                if (e == 0) EyeR = c; else EyeL = c;
                _eyeWorld[e] = c;
                mid += c * 0.5f;
                for (int ring = 0; ring < Rings; ring++)
                    for (int j = 0; j < EyeRim; j++)
                        _ev[e * per + ring * EyeRim + j] = m.MultiplyPoint3x4(_eyeC[e] + _eyeOff[(e * Rings + ring) * EyeRim + j]);
            }
            _eyeMesh.vertices = _ev;
            _eyeMesh.bounds = new Bounds(mid, Vector3.one * (Size * 4f + 4f));
        }

        // ------------------------------------------------------------------ halo dos olhos na nevoa (na tela)

        private readonly Vector3[] _eyeWorld = new Vector3[2];
        private Vector3 _eyeFwdLocal = Vector3.forward, _headFwd = Vector3.forward;
        private float _eyeVis;
        private GameObject _haloGo;
        private readonly UnityEngine.UI.RawImage[] _halo = new UnityEngine.UI.RawImage[2];
        private readonly float[] _haloSeen = new float[2];
        private static Texture2D _haloTex;
        private static string _haloSource = "";
        /// <summary>Halo: raio em iris (~0,86 m na mae) e opacidade maxima (na nevoa mais densa).</summary>
        internal static float HaloRadius = 8f, HaloMax = 0.35f;
        public static float HaloAlpha; // teste
        private static readonly Color HaloTint = new Color(0.5f, 0.88f, 1f); // ~#7FE0FF

        /// <summary>
        /// O sprite do halo (art/coruja_mae/olho_halo.png, do Astra); sem ele, uma queda radial macia feita aqui.
        /// </summary>
        private static Texture2D HaloTexture()
        {
            if (_haloTex) return _haloTex;
            try
            {
                var path = Path.Combine(Plugin.Dir, "art", "coruja_mae", "olho_halo.png");
                var load = typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                if (load != null && File.Exists(path))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "ArqHaloOlho" };
                    if ((bool)load.Invoke(null, new object[] { tex, File.ReadAllBytes(path), false })) { _haloTex = tex; _haloSource = "olho_halo.png"; return tex; }
                    Object.Destroy(tex);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] halo dos olhos: " + e.Message); }
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "ArqHaloOlho" };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - r), 2.5f));
                }
            t.SetPixels(px);
            t.Apply(true, true);
            _haloTex = t;
            _haloSource = "queda radial";
            return t;
        }

        /// <summary>
        /// A luz dos olhos espalhando na nevoa, como farol em neblina: um sprite macio por olho, na tela (sem fog, por cima
        /// da nevoa da camera, por baixo do HUD), do tamanho de ~8 iris na distancia do olho. Mais forte quanto mais o fog
        /// esconde (na tempestade); some com os olhos (longe, atras de algo, de costas) e nunca ilumina o corpo dela.
        /// </summary>
        private void Halo()
        {
            var camC = GameInfo.CurCamera;
            bool on = camC && _eyeVis > 0.01f && !QaClear && !Blizzard.Underwater;
            if (!on) { if (_haloGo) _haloGo.SetActive(false); HaloAlpha = 0f; return; }
            if (!_haloGo)
            {
                _haloGo = new GameObject("ArqHaloOlhos");
                var cv = _haloGo.AddComponent<Canvas>();
                cv.renderMode = RenderMode.ScreenSpaceOverlay;
                cv.sortingOrder = -49; // por cima da nevoa da tela da Blizzard (-50), por baixo do HUD
                for (int e = 0; e < 2; e++)
                {
                    var img = new GameObject("halo" + e).AddComponent<UnityEngine.UI.RawImage>();
                    img.transform.SetParent(_haloGo.transform, false);
                    img.raycastTarget = false;
                    img.texture = HaloTexture();
                    var rt = img.rectTransform; rt.offsetMin = rt.offsetMax = Vector2.zero;
                    _halo[e] = img;
                }
                Plugin.L.LogInfo("[coruja] halo dos olhos: " + _haloSource);
            }
            _haloGo.SetActive(true);
            var camT = camC.transform;
            float th = Mathf.Tan(camC.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float rWorld = 0.093f * 1.15f * Size * HaloRadius;
            HaloAlpha = 0f;
            for (int e = 0; e < 2; e++)
            {
                var img = _halo[e];
                var w = _eyeWorld[e];
                var vp = camC.WorldToViewportPoint(w);
                var toEye = w - camT.position;
                bool front = vp.z > 0.5f;
                bool blocked = front && Physics.Linecast(camT.position, w - toEye.normalized * 1.5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                // de frente o olho brilha; de lado vai sumindo; de costas a cabeca esconde
                float facing = Vector3.Dot(_headFwd, -toEye.normalized);
                _haloSeen[e] = Mathf.MoveTowards(_haloSeen[e], front && !blocked ? 1f : 0f, Time.deltaTime / 0.25f);
                float fogK = 1f - Blizzard.FogSeen(toEye.magnitude);
                float a = HaloMax * _eyeVis * _haloSeen[e] * Mathf.Lerp(0.35f, 1f, fogK) * Mathf.SmoothStep(0f, 1f, facing * 1.4f);
                HaloAlpha = Mathf.Max(HaloAlpha, a);
                img.enabled = a > 0.003f && front;
                if (!img.enabled) continue;
                float hv = rWorld / (2f * vp.z * th);          // meia altura em fracao da tela
                float hu = hv * 1.2f / Mathf.Max(0.1f, camC.aspect); // a luz escorre de lado na nevoa
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(vp.x - hu, vp.y - hv);
                rt.anchorMax = new Vector2(vp.x + hu, vp.y + hv);
                img.color = new Color(HaloTint.r, HaloTint.g, HaloTint.b, a);
            }
        }

        // ------------------------------------------------------------------ barra do chefe e barco

        private void Rename()
        {
            if (BossManager.Boss != _c) return;
            try
            {
                var ui = R.GetStatic<PlayerUI>(typeof(PlayerUI), "_instance");
                var bossUi = ui ? R.Get<BossUI>(typeof(PlayerUI), ui, "_bossUI") : null;
                var txt = bossUi ? R.Get<TMPro.TextMeshProUGUI>(typeof(BossUI), bossUi, "_bossNameText") : null;
                if (!txt) return;
                txt.text = ModText.IsPortuguese ? "Coruja-mãe" : "Mother Snow Owl";
                _renamed = true;
                Renamed++;
            }
            catch (Exception e) { _renamed = true; Plugin.L.LogWarning("[coruja] nome da mae na barra: " + e.Message); }
        }

        /// <summary>
        /// O corpo dela e cinematico e agora tem 39 m de asa: passando por cima do barco, os colisores o arremessariam. O
        /// par corpo dela x barco fica sem colisao (tiros e golpes continuam acertando: eles nao dependem de contato).
        /// </summary>
        private void Boat()
        {
            try
            {
                var boat = BoatManager.Boat;
                if (!boat || boat == _boat) return;
                _boat = boat;
                var mine = GetComponentsInChildren<Collider>(true);
                var theirs = new System.Collections.Generic.List<Collider>(boat.GetComponentsInChildren<Collider>(true));
                if (boat.HiddenPhysicsRig) theirs.AddRange(boat.HiddenPhysicsRig.GetComponentsInChildren<Collider>(true));
                foreach (var a in mine)
                    if (a && !a.isTrigger)
                        foreach (var b in theirs)
                            if (b && !b.isTrigger) Physics.IgnoreCollision(a, b, true);
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] mae x barco: " + e.Message); }
        }
    }
}
