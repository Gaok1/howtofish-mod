using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Esteira de arpoes da gatling (1.2.5), so visual, em todo cliente. Uma corrente de elos (fx_esteira_elo) que sai da
    /// boca do arpao: um elo por arpaozinho (o Ammo do jogo), entao o tamanho do rabo e a municao. Cada tiro come o elo
    /// da frente, que entra na boca, e a esteira anda um passo para dentro, deslizando (nao pula): a ponta fica um tanto
    /// atras da boca e corre ate ela, entao atirando sem parar a esteira vai andando no ritmo da cadencia.
    ///  - Engatada de um caixote: a ponta de tras fica presa no lugar dele e so aparece o trecho ja puxado; conforme o
    ///    jogador anda, a esteira vai saindo. Quando sai inteira (esticou), solta e passa a arrastar.
    ///  - Solta: corrente com gravidade, que deita no chao e boia na agua. Sem colisao com nada (so enfeite).
    /// Some com a gatling desmontada, com o arpao no inventario ou sem municao.
    /// </summary>
    internal sealed class HarpoonBelt : MonoBehaviour
    {
        /// <summary>Distancia entre elos (m). Sai do modelo do elo.</summary>
        internal const float Pitch = 0.056f; // fx_esteira_elo (rodada 4 do Astra): arpaozinho de 0,204 m
        /// <summary>Velocidade com que a ponta da esteira corre para a boca (m/s): um passo em ~0,06 s, mais rapido que 8 tiros/s.</summary>
        private const float FeedSpeed = Pitch / 0.06f;
        /// <summary>Quanto tempo o elo comido leva para sumir dentro da boca (s).</summary>
        private const float SwallowTime = 0.08f;
        private const int Iterations = 8;
        private const float LinkLift = 0.02f;
        private static readonly Vector3 Gravity = new Vector3(0f, -9.8f, 0f);

        [SerializeField] private Item _item;
        [SerializeField] private Weapon _weapon;
        [SerializeField] private HarpoonGatling _gatling;

        private readonly List<Vector3> _p = new List<Vector3>(), _q = new List<Vector3>();
        private readonly List<Transform> _pool = new List<Transform>();
        private Vector3 _anchor;
        private bool _anchored, _released;
        private int _shown, _outside;
        private GameObject _crateFx;
        private float _crateGone;
        private float _lag; // quanto a ponta esta atras da boca (m), andando ate 0
        private readonly List<(Transform t, Vector3 from, float t0)> _swallow = new List<(Transform, Vector3, float)>();

        private static Mesh _mesh;
        private static int _groundMask = -1;

        /// <summary>Elos da esteira (0 = escondida), contando os que ainda estao dentro do caixote.</summary>
        internal int Links => _shown > 0 ? _p.Count : 0;

        /// <summary>A cauda ainda esta presa no caixote.</summary>
        internal bool Anchored => _anchored && !_released;

        /// <summary>A esteira ja saiu inteira do caixote e arrasta.</summary>
        internal bool Released => _released;

        internal static HarpoonBelt Of(Item it) => it ? it.GetComponent<HarpoonBelt>() : null;

        internal static void Setup(Item it, HarpoonGatling g)
        {
            var b = it.gameObject.GetComponent<HarpoonBelt>() ?? it.gameObject.AddComponent<HarpoonBelt>();
            b._item = it;
            b._weapon = it as Weapon;
            b._gatling = g;
        }

        /// <summary>
        /// Esteira engatada. Com caixote, a cauda nova fica presa nele ate esticar, e um caixote so de enfeite fica no
        /// lugar do item (o anfitriao ja sumiu com ele) ate um tempo depois de a esteira sair inteira.
        /// </summary>
        internal void Arm(Vector3 anchor, float yaw, bool fromCrate)
        {
            if (!fromCrate) return;
            _anchor = anchor + Vector3.up * 0.15f;
            _anchored = true;
            _released = false;
            if (_crateFx) Destroy(_crateFx);
            _crateFx = CrateFx(anchor, yaw);
            _crateGone = float.MaxValue;
        }

        private static GameObject CrateFx(Vector3 pos, float yaw)
        {
            if (!Htfm.Exists("item_caixote_arpoes")) return null;
            var go = new GameObject("ArqCaixoteVazio");
            go.AddComponent<MeshFilter>().sharedMesh = Htfm.Load("item_caixote_arpoes").Combined(1f, null, false);
            go.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.For("default");
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            return go;
        }

        private void OnDestroy()
        {
            foreach (var t in _pool) if (t) Destroy(t.gameObject);
            foreach (var (t, _, _) in _swallow) if (t) Destroy(t.gameObject);
            if (_crateFx) Destroy(_crateFx);
        }

        /// <summary>Onde a esteira entra na arma: o marcador gat_boca da arte; sem ela, um ponto a esquerda do cano.</summary>
        private Vector3 FeedPoint()
        {
            if (_gatling && _gatling.Feed(out var pos, out _)) return pos;
            var fp = _weapon.Attachments ? _weapon.Attachments.FirePoint : null;
            var t = fp ? fp : _item.transform;
            return t.position - t.right * 0.10f - t.up * 0.06f - t.forward * 0.30f;
        }

        private void LateUpdate()
        {
            if (_crateFx && (_released || !_anchored) && _crateGone == float.MaxValue) _crateGone = Time.time + 20f;
            if (_crateFx && Time.time > _crateGone) Destroy(_crateFx);
            bool show = _gatling && _gatling.Mounted && _weapon && _weapon.Ammo > 0 && !_item.IsInInventory && _item.gameObject.activeInHierarchy;
            if (!show)
            {
                if (_shown > 0) Hide();
                if (!_gatling || !_gatling.Mounted || _weapon.Ammo <= 0) { _p.Clear(); _q.Clear(); _anchored = _released = false; }
                return;
            }
            var mouth = FeedPoint();
            Resize(_weapon.Ammo, mouth);
            // a ponta corre ate a boca pela linha da esteira, presa a arma (nao fica para tras quando o jogador gira)
            _lag = Mathf.Max(0f, _lag - FeedSpeed * Time.deltaTime);
            var back = _p.Count > 1 ? _p[1] - mouth : -_item.transform.forward;
            var head = mouth + (back.sqrMagnitude > 1e-6f ? back.normalized : -_item.transform.forward) * _lag;
            Simulate(head, Mathf.Min(Time.deltaTime, 0.05f));
            Draw();
            Swallow(mouth);
        }

        /// <summary>Acerta o numero de elos: tiro come da frente (a boca); engate acrescenta atras.</summary>
        private void Resize(int n, Vector3 head)
        {
            if (_p.Count == 0)
            {
                // primeira vez (ou depois de esconder): saindo da boca para o lado e caindo para baixo
                var back = _item.transform.forward;
                if (_gatling && _gatling.Feed(out _, out var outDir)) back = -outDir;
                for (int i = 0; i < n; i++)
                {
                    var at = head - back * (Pitch * i) + Vector3.down * Mathf.Min(1.2f, Pitch * i);
                    _p.Add(at);
                    _q.Add(at);
                }
                return;
            }
            if (n < _p.Count)
            {
                int k = _p.Count - n;
                // os elos comidos entram na boca; a esteira fica k passos atras e anda ate la
                for (int i = 0; i < k && i < _pool.Count; i++)
                {
                    var t = MakeLink();
                    t.SetPositionAndRotation(_pool[i].position, _pool[i].rotation);
                    t.gameObject.SetActive(true);
                    _swallow.Add((t, _p[i], Time.time));
                }
                _p.RemoveRange(0, k);
                _q.RemoveRange(0, k);
                _lag = Mathf.Min(_lag + k * Pitch, 4f * Pitch);
            }
            while (_p.Count < n)
            {
                var at = Anchored ? _anchor : _p[_p.Count - 1];
                _p.Add(at);
                _q.Add(at);
            }
        }

        private void Simulate(Vector3 head, float dt)
        {
            int n = _p.Count;
            if (n == 0) return;
            // preso no caixote: so o trecho ja puxado fica de fora; o resto continua dobrado la dentro
            int outside = n;
            if (Anchored)
            {
                float dist = (head - _anchor).magnitude;
                outside = Mathf.Clamp(Mathf.CeilToInt(dist * 1.15f / Pitch) + 3, 2, n);
                for (int i = outside; i < n; i++) { _p[i] = _anchor; _q[i] = _anchor; }
                if (outside >= n && dist >= (n - 1) * Pitch * 0.97f) _released = true;
            }
            _outside = outside;

            for (int i = 1; i < outside; i++)
            {
                var v = (_p[i] - _q[i]) * 0.96f;
                _q[i] = _p[i];
                _p[i] += v + Gravity * dt * dt;
            }
            for (int it = 0; it < Iterations; it++)
            {
                _p[0] = head;
                if (Anchored) _p[outside - 1] = _anchor;
                for (int i = 0; i + 1 < outside; i++)
                {
                    var d = _p[i + 1] - _p[i];
                    float len = d.magnitude;
                    if (len < 1e-5f) continue;
                    var fix = d * ((len - Pitch) / len);
                    bool pinA = i == 0, pinB = Anchored && i + 1 == outside - 1;
                    if (pinA && pinB) continue;
                    if (pinA) _p[i + 1] -= fix;
                    else if (pinB) _p[i] += fix;
                    else { _p[i] += fix * 0.5f; _p[i + 1] -= fix * 0.5f; }
                }
            }
            // chao e agua: deita no chao, boia na superficie
            if (_groundMask < 0) _groundMask = LayerMask.GetMask("Level", "Default", "BoatDynamic");
            for (int i = 1; i < outside; i++)
            {
                var p = _p[i];
                if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var hit, 0.6f + LinkLift, _groundMask, QueryTriggerInteraction.Ignore))
                {
                    p.y = Mathf.Max(p.y, hit.point.y + LinkLift);
                    var slide = _p[i] - _q[i];
                    _q[i] = p - new Vector3(slide.x * 0.6f, 0f, slide.z * 0.6f); // atrito no chao
                }
                float water = WaterManager.GetWaterHeight(p);
                if (p.y < water) p.y = water;
                _p[i] = p;
            }
        }

        private void Draw()
        {
            int n = Mathf.Min(_p.Count, _outside > 0 ? _outside : _p.Count); // o que ainda esta no caixote nao aparece
            if (_mesh == null) _mesh = LinkMesh();
            while (_pool.Count < n) _pool.Add(MakeLink());
            for (int i = 0; i < _pool.Count; i++)
            {
                var t = _pool[i];
                bool on = i < n;
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                var d = i + 1 < _p.Count ? _p[i + 1] - _p[i] : (i > 0 ? _p[i] - _p[i - 1] : -_item.transform.forward);
                if (d.sqrMagnitude < 1e-8f) d = -_item.transform.forward;
                d.Normalize();
                // eixos do elo no jogo: X = proximo elo, Y = cima, Z = ponta do arpao
                var up = Vector3.up - d * Vector3.Dot(Vector3.up, d);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.forward;
                up.Normalize();
                t.SetPositionAndRotation(_p[i], Quaternion.LookRotation(Vector3.Cross(d, up), up));
            }
            _shown = n;
        }

        /// <summary>Elos comidos: deslizam da ponta para dentro da boca e somem.</summary>
        private void Swallow(Vector3 mouth)
        {
            var fp = _weapon.Attachments ? _weapon.Attachments.FirePoint : null;
            var inside = mouth + (fp ? fp.forward : _item.transform.forward) * 0.12f;
            for (int i = _swallow.Count - 1; i >= 0; i--)
            {
                var (t, from, t0) = _swallow[i];
                float k = (Time.time - t0) / SwallowTime;
                if (!t || k >= 1f)
                {
                    if (t) Destroy(t.gameObject);
                    _swallow.RemoveAt(i);
                    continue;
                }
                t.position = k < 0.5f ? Vector3.Lerp(from, mouth, k * 2f) : Vector3.Lerp(mouth, inside, (k - 0.5f) * 2f);
            }
        }

        private void Hide()
        {
            foreach (var (t, _, _) in _swallow) if (t) Destroy(t.gameObject);
            _swallow.Clear();
            _lag = 0f;
            foreach (var t in _pool) if (t && t.gameObject.activeSelf) t.gameObject.SetActive(false);
            _shown = 0;
        }

        private Transform MakeLink()
        {
            var go = new GameObject("ArqEsteiraElo");
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ModMaterials.For("default");
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>O elo do Astra; sem ele, um arpaozinho de caixa (X = passo, Z = ponta).</summary>
        private static Mesh LinkMesh()
        {
            if (Htfm.Exists("fx_esteira_elo"))
            {
                var m = Htfm.Load("fx_esteira_elo").Combined(1f, null, false);
                m.name = "Arq_fx_esteira_elo";
                return m;
            }
            Plugin.L.LogWarning("[gatling] modelo fx_esteira_elo ausente: esteira de caixinhas");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            Destroy(cube);
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], new Vector3(0.02f, 0.015f, 0.26f));
            mesh.vertices = v;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
