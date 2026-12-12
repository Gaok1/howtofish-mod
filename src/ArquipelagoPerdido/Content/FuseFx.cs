using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Pavio do canhao de mao aceso: brasa pulsando, faiscas e chiado em loop (sem luz: a arma fica colada na
    /// camera e qualquer luz ali estourava a tela).
    /// Fica preso no osso Latch (o pavio), entao segue as animacoes: some quando o clipe FireLast zera
    /// a escala do pavio (queimou) e volta quando a recarga termina e a arma tem bala de novo.
    /// So visual/local: cada cliente decide pelo proprio estado da arma e da animacao.
    /// </summary>
    internal sealed class FuseFx : MonoBehaviour
    {
        public Transform Latch;
        public Vector3 LocalPos;   // ponta do pavio no espaco do osso
        public Vector3 LocalUp;    // direcao "para fora" da ponta, no espaco do osso

        private Item _item;
        private Weapon _weapon;
        private Transform _root;
        private Transform _ember;
        private AudioSource _hiss;
        private float _lit;        // 0..1 com rampa (acende/apaga suave)
        private float _spawnAcc;
        private float _seed;
        private bool _logged;
        private readonly List<Spark> _sparks = new List<Spark>();
        private readonly List<Transform> _pool = new List<Transform>();

        private struct Spark { public Transform T; public Vector3 V; public float Age, Life, Size; }

        private static Mesh _cube;

        private static Mesh Cube
        {
            get
            {
                if (_cube) return _cube;
                // cubo unitario com a cor de brilho da paleta (mesmo uv da brasa do modelo) e emissao no UV2
                var v = new List<Vector3>();
                var t = new List<int>();
                var n = new List<Vector3>();
                Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
                foreach (var d in dirs)
                {
                    var a = Vector3.Cross(d, Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up) * 0.5f;
                    var b = Vector3.Cross(d, a) ;
                    int i0 = v.Count;
                    var c = d * 0.5f;
                    v.Add(c - a - b); v.Add(c + a - b); v.Add(c + a + b); v.Add(c - a + b);
                    for (int k = 0; k < 4; k++) n.Add(d);
                    t.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                }
                var m = new Mesh { name = "Arq_faisca" };
                m.SetVertices(v);
                m.SetNormals(n);
                var uv = new List<Vector2>();
                for (int i = 0; i < v.Count; i++) uv.Add(new Vector2(0.14062f, 0.73438f));
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                // garante as duas faces (winding pode sair trocado conforme o eixo)
                var tt = new List<int>(t);
                for (int i = 0; i < t.Count; i += 3) { tt.Add(t[i]); tt.Add(t[i + 2]); tt.Add(t[i + 1]); }
                m.SetTriangles(tt, 0);
                MeshFix.Finish(m, null, allGlow: true);
                m.RecalculateBounds();
                _cube = m;
                return m;
            }
        }

        private void Start()
        {
            _item = GetComponent<Item>();
            _weapon = _item as Weapon;
            _seed = Random.value * 100f;
            if (!Latch) { enabled = false; return; }

            _root = new GameObject("ArqPavio").transform;
            _root.SetParent(Latch, false);
            _root.localPosition = LocalPos;
            int layer = Latch.gameObject.layer;
            var main = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (main) layer = main.gameObject.layer;
            _root.gameObject.layer = layer;

            _ember = NewCube("ArqBrasa");
            _ember.SetParent(_root, false);

            _hiss = _root.gameObject.AddComponent<AudioSource>();
            _hiss.clip = ModSounds.Get("canhao_pavio");
            _hiss.loop = true;
            _hiss.playOnAwake = false;
            _hiss.spatialBlend = 1f;
            _hiss.rolloffMode = AudioRolloffMode.Linear;
            _hiss.minDistance = 1.5f;
            _hiss.maxDistance = 14f;
            _hiss.dopplerLevel = 0f;
            _hiss.volume = 0f;
            _hiss.outputAudioMixerGroup = ModSounds.FxGroup();
        }

        private Transform NewCube(string name)
        {
            if (_pool.Count > 0) { var p = _pool[_pool.Count - 1]; _pool.RemoveAt(_pool.Count - 1); p.gameObject.SetActive(true); return p; }
            var go = new GameObject(name);
            go.layer = _root ? _root.gameObject.layer : gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = Cube;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = ModMaterials.Default;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Pavio aceso: arma na mao (nao na mochila), pavio visivel (escala do osso) e com bala.</summary>
        private bool ShouldBurn()
        {
            if (!_item || !_item.Holder || _item.IsInInventory) return false;
            if (!Latch.gameObject.activeInHierarchy) return false;
            if (Latch.lossyScale.sqrMagnitude < 0.0004f * transform.lossyScale.sqrMagnitude) return false;
            if (_weapon != null && _item.Holder.Owner != null && _item.Holder.Owner.IsLocalClient && _weapon.Ammo <= 0) return false;
            return true;
        }

        private void LateUpdate()
        {
            if (!_root) return;
            float dt = Time.deltaTime;
            bool burn = ShouldBurn();
            _lit = Mathf.MoveTowards(_lit, burn ? 1f : 0f, dt * (burn ? 2.5f : 12f));

            float tm = Time.time * 9f + _seed;
            float flick = 0.65f + 0.35f * Mathf.PerlinNoise(tm, _seed) + 0.15f * Mathf.Sin(tm * 3.1f);
            float world = Mathf.Max(0.0001f, Latch.lossyScale.x);


            _ember.gameObject.SetActive(_lit > 0.05f);
            if (_ember.gameObject.activeSelf)
            {
                // tamanho em metros independente da escala do osso
                float s = (0.0040f + 0.0015f * flick) * _lit / world;
                _ember.localScale = new Vector3(s, s, s);
                _ember.localRotation = Quaternion.Euler(tm * 40f, tm * 23f, 0f);
            }

            if (!_logged && _lit > 0.9f && Plugin.DevMode.Value)
            {
                _logged = true;
                var r = _ember.GetComponent<Renderer>();
                var cam = Camera.main;
                Plugin.L.LogInfo($"[pavio] aceso: brasa {r.bounds.size.x * 100f:0.00} cm, a {(cam ? Vector3.Distance(cam.transform.position, _root.position) : -1f):0.00} m da camera, escala do osso {world:0.000}");
            }

            if (_hiss && _hiss.clip)
            {
                _hiss.volume = 0.32f * _lit;
                if (_lit > 0.01f && !_hiss.isPlaying) { _hiss.time = Random.value * _hiss.clip.length * 0.8f; _hiss.Play(); }
                else if (_lit <= 0.01f && _hiss.isPlaying) _hiss.Stop();
            }

            // faiscas: soltas no mundo (nao seguem a arma), sobem e caem com gravidade
            if (_lit > 0.5f)
            {
                _spawnAcc += dt * 16f * flick;
                while (_spawnAcc >= 1f && _sparks.Count < 24)
                {
                    _spawnAcc -= 1f;
                    var t = NewCube("ArqFaisca");
                    t.SetParent(null, false);
                    t.position = _root.position;
                    var up = Latch.TransformDirection(LocalUp).normalized;
                    var v = (up * Random.Range(0.25f, 0.6f) + Random.insideUnitSphere * 0.35f);
                    _sparks.Add(new Spark { T = t, V = v, Age = 0f, Life = Random.Range(0.18f, 0.45f), Size = Random.Range(0.0015f, 0.003f) });
                }
            }
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var sp = _sparks[i];
                sp.Age += dt;
                if (sp.Age >= sp.Life || !sp.T)
                {
                    if (sp.T) { sp.T.gameObject.SetActive(false); sp.T.SetParent(transform, false); _pool.Add(sp.T); }
                    _sparks.RemoveAt(i);
                    continue;
                }
                sp.V += Vector3.down * 2.2f * dt;
                sp.V *= 1f - 1.5f * dt;
                sp.T.position += sp.V * dt;
                float k = 1f - sp.Age / sp.Life;
                float s = sp.Size * k;
                sp.T.localScale = new Vector3(s, s, s);
                _sparks[i] = sp;
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < _sparks.Count; i++)
                if (_sparks[i].T) Destroy(_sparks[i].T.gameObject);
            _sparks.Clear();
            if (_hiss) _hiss.Stop();
            _lit = 0f;
        }

        private void OnDestroy() => OnDisable();

        /// <summary>Liga o efeito ao canhao: acha o osso Latch e a ponta do pavio (parte glow do modelo).</summary>
        public static void Attach(Item it, SkinnedMeshRenderer main, Mesh baseMesh, HtfmModel model)
        {
            int li = System.Array.FindIndex(main.bones, b => b && b.name == "Latch");
            if (li < 0 || baseMesh.bindposes.Length <= li) { Plugin.L.LogWarning("[pavio] osso Latch nao achado"); return; }
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            bool any = false;
            foreach (var (p, _) in model.Parts)
            {
                if (p.material != "glow") continue;
                for (int i = 0; i + 2 < p.v.Length; i += 3)
                {
                    var v = new Vector3(p.v[i], p.v[i + 1], p.v[i + 2]);
                    min = Vector3.Min(min, v); max = Vector3.Max(max, v);
                    any = true;
                }
            }
            if (!any) { Plugin.L.LogWarning("[pavio] parte glow do pavio nao achada"); return; }
            var bp = baseMesh.bindposes[li];
            var center = (min + max) * 0.5f;
            // ponta = lado mais comprido da caixa da brasa, na direcao oposta ao centro da arma
            // o pavio sai para cima da arma (+z no espaco da malha): a brasa fica no topo da parte glow
            var axis = Vector3.forward;
            var tip = new Vector3(center.x, center.y, max.z);

            var fx = it.gameObject.GetComponent<FuseFx>() ?? it.gameObject.AddComponent<FuseFx>();
            fx.Latch = main.bones[li];
            fx.LocalPos = bp.MultiplyPoint3x4(tip);
            fx.LocalUp = bp.MultiplyVector(axis).normalized;
            Plugin.L.LogInfo($"[pavio] canhao: ponta {tip} -> osso Latch {fx.LocalPos}, up {fx.LocalUp}");
        }
    }
}
