using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: Peixe-Patinador (Geleira), clone do Estiloso do jogo (RunningFish: corre para longe do jogador). Solto em terra
    /// ou no gelo, ele desliza como disco de hoquei ate a agua mais proxima, na velocidade de corrida do RunningFish e sem
    /// passada (patins parados, atrito de gelo). Se chegar, foge: espirro e some, como o item que cai no mar.
    ///  - o deslize (P_PatinadorMove -> Skate) roda onde o jogo roda o movimento do peixe: no computador que simula o corpo;
    ///  - a fuga roda no anfitriao (DestroyItem).
    /// Colisor: o Patinador tem 0,64 m de largura com as peitorais (o Estiloso, 0,10 m): ganha uma caixa chata nas
    /// nadadeiras, e os pes (que ligam quando morre) ficam do tamanho dos patins.
    /// </summary>
    internal sealed class PatinadorSkate : MonoBehaviour
    {
        // ---- calibrar em jogo
        private const float SpeedMul = 1f;       // x _runSpeed do RunningFish (Estiloso: 6 m/s)
        private const float Accel = 9f;          // m/s^2 ate a velocidade de deslize (arranca rapido e mantem)
        private const float TurnRate = 2.5f;     // rad/s: curva larga de patinador
        private const float FaceRate = 12f;      // quao rapido vira a cara para onde desliza
        private const float Retarget = 0.75f;    // s entre buscas da agua mais proxima
        private const float SearchRadius = 30f;  // m
        private const float SearchStep = 1.5f;   // m entre aneis da busca
        private const int SearchDirs = 16;
        private const float Probe = 3f;          // m acima do peixe de onde sai o raio de chao (abaixo de telhados baixos)
        private const float WaterMargin = 0.1f;  // chao mais de 10 cm abaixo da superficie = agua
        private const float EscapeDepth = 0.05f; // corpo abaixo da superficie = chegou na agua e foge
        private const float IceFriction = 0.02f; // atrito dos colisores vivo e solto (o jogo: ~0,6)

        // nadadeiras peitorais no espaco da malha (medido no fish_patinador.htfm: x -0,40..0,08, y +-0,32, z -0,12..0,06)
        private static readonly Bounds Fins = new Bounds(new Vector3(-0.16f, 0f, -0.03f), new Vector3(0.46f, 0.6f, 0.1f));

        private static PhysicsMaterial _ice;
        private static readonly AccessTools.FieldRef<Creature, bool> Grounded = AccessTools.FieldRefAccess<Creature, bool>("_isGrounded");

        private RunningFish _fish;
        private Rigidbody _rig;
        private Animation _anim;
        private Collider[] _cols;
        private PhysicsMaterial _orig;
        private float _run = 6f, _next;
        private Vector3 _dir, _want;
        private bool _fled;

        private static PhysicsMaterial Ice => _ice ? _ice : _ice = new PhysicsMaterial("ArqGeloPatins")
        {
            dynamicFriction = IceFriction, staticFriction = IceFriction, bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum,
        };

        internal static void Setup(Creature c)
        {
            var normalGo = R.Get<GameObject>(typeof(Creature), c, "_disableOnShiny");
            var node = normalGo ? normalGo.transform.parent : null; // "DripFish": Animation e as capsulas do corpo
            if (node && node != c.transform)
            {
                var fin = RigidFish.BoundsIn(node, normalGo.transform, Fins);
                var box = node.gameObject.AddComponent<BoxCollider>();
                box.center = fin.center;
                box.size = fin.size;
                // colisor do mundo: tiro e explosao acham o peixe por ele. Na morte o RunningFish desliga todos (o Estiloso
                // morto fica apoiado nos pes), este tambem
                RigidFish.AddWorldCollider(c, box);
                var mf = normalGo.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh && R.Get<Collider>(typeof(Item), c, "_pickUpCollider") is BoxCollider pick)
                {
                    var wide = RigidFish.BoundsIn(c.transform, normalGo.transform, mf.sharedMesh.bounds);
                    pick.size = new Vector3(Mathf.Max(pick.size.x, wide.size.x), pick.size.y, pick.size.z);
                }
            }
            // pes: so ligam quando o peixe morre (os patins ficam soltos nas dobradicas do tenis)
            foreach (var f in c.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "ShoeL" || m.name == "ShoeR"))
            {
                var foot = f.GetComponent<BoxCollider>();
                if (!foot || !f.sharedMesh) continue;
                foot.center = f.sharedMesh.bounds.center;
                foot.size = f.sharedMesh.bounds.size;
            }
            c.gameObject.AddComponent<PatinadorSkate>();
        }

        private void Awake()
        {
            _fish = GetComponent<RunningFish>();
            _rig = GetComponent<Rigidbody>();
            if (!_fish) return;
            _anim = R.Get<Animation>(typeof(RunningFish), _fish, "_anim");
            _run = R.Get<float>(typeof(RunningFish), _fish, "_runSpeed");
            _cols = R.Get<Collider[]>(typeof(Item), _fish, "_worldColliders");
            _orig = _cols != null && _cols.Length > 0 && _cols[0] ? _cols[0].sharedMaterial : null;
        }

        /// <summary>Movimento do peixe vivo (no lugar do RunningFish.UpdateMovement), no computador que simula o corpo.</summary>
        internal void Skate()
        {
            if (!_fish || !_rig || _fish.AttachedRod || _fish.Holder || !Grounded(_fish) || _rig.isKinematic) return;
            float dt = Time.fixedDeltaTime;
            if (Time.time >= _next)
            {
                _want = NearestWater();
                _next = Time.time + Retarget;
            }
            if (_dir.sqrMagnitude < 0.01f) _dir = _want;
            _dir = Vector3.RotateTowards(_dir, _want, TurnRate * dt, 0f);
            var v = _rig.linearVelocity;
            var h = Vector3.MoveTowards(new Vector3(v.x, 0f, v.z), _dir * (_run * SpeedMul), Accel * dt);
            _rig.linearVelocity = new Vector3(h.x, v.y, h.z);
            _rig.angularVelocity = Vector3.zero;
            if (h.sqrMagnitude > 0.04f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(h.normalized, Vector3.up), FaceRate * dt);
        }

        /// <summary>
        /// Sem passada: o RunningFish poe a DripWalk ao pisar no chao, em todos os computadores (o chao e conferido por raio
        /// em cada um). Aqui volta para a DripIdle antes da animacao ser avaliada no quadro.
        /// </summary>
        private void Update()
        {
            if (!_anim || !_anim.IsPlaying("DripWalk")) return;
            _anim.Stop();
            _anim.Play("DripIdle");
        }

        /// <summary>Direcao da agua mais proxima: aneis de raios para baixo ate achar mar (sem chao, ou chao submerso).</summary>
        private Vector3 NearestWater()
        {
            var p = transform.position;
            for (int ring = 1; ring * SearchStep <= SearchRadius; ring++)
            {
                float r = ring * SearchStep;
                for (int i = 0; i < SearchDirs; i++)
                {
                    float a = (i + (ring & 1) * 0.5f) * Mathf.PI * 2f / SearchDirs;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var q = p + d * r;
                    var from = new Vector3(q.x, p.y + Probe, q.z);
                    bool ground = Physics.Raycast(from, Vector3.down, out var hit, Probe + 30f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                    if (!ground || hit.point.y < WaterManager.GetWaterHeight(q) - WaterMargin) return d;
                }
            }
            // nada no raio: para longe do centro da ilha, como o "towardsWaterForce" dos peixes do jogo
            var away = p - Island.GetClosestIslandPos(p);
            away.y = 0f;
            return away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
        }

        private void FixedUpdate()
        {
            if (!_fish) return;
            bool alive = !_fish.IsDead;
            // atrito de gelo so vivo e solto; na mao o jogo poe o material de segurar, morto volta o original
            if (!_fish.Holder && _cols != null && _cols.Length > 0 && _cols[0])
            {
                var want = alive ? Ice : _orig;
                if (_cols[0].sharedMaterial != want)
                    foreach (var col in _cols) if (col) col.sharedMaterial = want;
            }
            if (!alive || _fled || !_fish.IsServerInitialized || _fish.AttachedRod || _fish.Holder) return;
            var p = transform.position;
            if (p.y >= WaterManager.GetWaterHeight(p) - EscapeDepth) return;
            _fled = true;
            _fish.DestroyItem((byte)DestroyReason.Water); // espirro e encolhe: o mesmo sumico do item que cai no mar
            Plugin.L.LogInfo($"[patinador] chegou na agua em {p} e fugiu");
        }
    }
}
