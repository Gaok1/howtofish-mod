using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: Estrela-do-mar Giratoria (Recife), clone do Ourico do jogo (AttackingFish rigido). A fisica do bote e a do
    /// jogo: o Ourico avanca para o jogador e gira no proprio eixo vertical (torque do Fish). Aqui:
    ///  - Hop da um pulinho ao bote (o Ourico tem _jumpForce 0 e so desliza), para ler como shuriken atirada;
    ///  - Bite e o dano do acerto, um pouco acima da media dos mordedores do Recife;
    ///  - o modelo gira rapido enquanto a estrela se desloca (so visual, em todos os computadores: medido pelo
    ///    deslocamento, que chega em todos pela sincronia do corpo, e nao pelo bote, que so roda em quem simula o peixe).
    /// Colisor: caixa chata no lugar da bola do Ourico, senao a estrela rolava de lado como roda.
    /// </summary>
    internal sealed class EstrelaSpin : MonoBehaviour
    {
        // ---- calibrar em jogo
        /// <summary>Dano do acerto. Mordedores do Recife: Leao 14, Moreia 18, Trombeta 8, Pedra-de-coral 30 (media 17,5).</summary>
        internal const int Bite = 22;
        /// <summary>
        /// Fish._jumpForce do bote (m/s para cima). 0 = desliza como o Ourico; 2,5 = pulo de ~0,3 m e ~0,5 s no ar, um bote
        /// a cada ~1 s (o Ourico tenta de 0,4 a 0,7 s depois de pousar).
        /// </summary>
        internal const float Hop = 2.5f;
        /// <summary>Fracao da caixa da malha que vira colisor (as pontas dos bracos passam um pouco da caixa).</summary>
        private const float ArmFill = 0.9f;
        private const float MaxSpin = 1440f;   // graus/s no pico do bote (4 voltas por segundo)
        private const float FullSpeed = 4f;    // m/s na horizontal que dao o giro maximo (o bote do Ourico chega a ~5)
        private const float MinSpeed = 1f;     // abaixo disso nao acelera o giro, so perde forca
        private const float SpinDown = 2.5f;   // segundos para parar de girar depois do bote
        private const float MaxStep = 25f;     // m/s: acima disso foi teleporte (pegar, largar, carregar), nao bote

        private Creature _c;
        private Transform[] _vis;
        private Vector3 _last;
        private float _rate, _angle;

        internal static void Setup(Creature c)
        {
            SignatureFish.DiesInWater(c);
            R.Set(typeof(Fish), c, "_jumpForce", Hop);
            Bounds? all = null;
            foreach (var go in new[] { R.Get<GameObject>(typeof(Creature), c, "_disableOnShiny"), R.Get<GameObject>(typeof(Creature), c, "_enableOnShiny") })
            {
                var vis = go ? go.transform.Find(RigidFish.VisName) : null;
                var mf = vis ? vis.GetComponent<MeshFilter>() : null;
                if (!mf || !mf.sharedMesh) continue;
                var b = mf.sharedMesh.bounds; // o visual esta na identidade: espaco do objeto = espaco da malha
                var box = go.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = new Vector3(b.size.x * ArmFill, b.size.y * ArmFill, b.size.z);
                var sphere = go.GetComponent<SphereCollider>();
                if (sphere) RigidFish.ReplaceWorldCollider(c, sphere, box);
                else RigidFish.AddWorldCollider(c, box);
                var rb = RigidFish.BoundsIn(c.transform, go.transform, b);
                if (all.HasValue) { var a = all.Value; a.Encapsulate(rb); all = a; }
                else all = rb;
            }
            if (all.HasValue) RigidFish.FitPickUp(c, all.Value);
            c.gameObject.AddComponent<EstrelaSpin>();
        }

        private void Awake()
        {
            _c = GetComponent<Creature>();
            _vis = _c ? RigidFish.Visuals(_c) : new Transform[0];
        }

        private void OnEnable() => _last = transform.position;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!_c || dt <= 0f) return;
            var pos = transform.position;
            var step = pos - _last;
            _last = pos;
            step.y = 0f;
            float speed = step.magnitude / dt;
            bool free = !_c.IsDead && !_c.AttachedRod && !_c.Holder;
            float want = free && speed > MinSpeed && speed < MaxStep ? Mathf.Clamp01(speed / FullSpeed) * MaxSpin : 0f;
            _rate = want >= _rate ? want : Mathf.MoveTowards(_rate, 0f, MaxSpin / SpinDown * dt);
            if (_rate <= 0f) return;
            _angle = Mathf.Repeat(_angle + _rate * dt, 360f);
            var rot = Quaternion.AngleAxis(_angle, Vector3.forward); // z da malha = dorso da estrela = para cima
            foreach (var v in _vis) if (v) v.localRotation = rot;
        }
    }
}
