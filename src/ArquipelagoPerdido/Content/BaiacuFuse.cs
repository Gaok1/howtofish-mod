using System.Linq;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.3: Baiacu-Mina (Cemiterio). Base: o Ourico do jogo (AttackingFish rigido com colisor de bola, rola ate o jogador
    /// como o Baiacu chefe). A classe Pufferfish do jogo nao serve para peixe comum: escala pela vida do chefe
    /// (BossManager.BossMaxHp), da a conquista do chefe e solta a explosao de chefe ao morrer.
    ///
    /// Puxado para fora d'agua (ainda no anzol) ou solto, o pavio acende: em FuseSeconds ele incha ate InflateScale e os chifres da mina
    /// (parte baiacu_mina_mina, renderer proprio) saem de dentro do corpo; no fim, pulsa. Se nao morrer ate la, explode com
    /// a explosao do mod (WeaponPowers.Blast com dano proprio: sem os 5% da vida e sem os peixes mortos da dinamite na agua)
    /// e some. Morto antes, murcha e fica o corpo normal.
    ///  - visual (inchar, chifres, pulso): em todos os computadores, cada um pelo proprio relogio (anzol e posicao chegam a todos);
    ///  - explosao e sumico: no anfitriao.
    /// </summary>
    internal sealed class BaiacuFuse : MonoBehaviour
    {
        internal const string MinaPart = "baiacu_mina_mina";

        // ---- calibrar em jogo
        private const float FuseSeconds = 4f;        // do pavio aceso ate explodir (vida 2.700: ~2,6 s com o dano medio da ilha)
        private const float ArmAboveWater = 0.3f;    // no anzol, acende quando o corpo passa disto acima da agua (puxado para fora)
        private const float InflateScale = 1.5f;     // escala final do modelo inteiro (folha "inflado" do modelo)
        private const float MinaShowAt = 0.15f;      // fracao do pavio em que os chifres comecam a sair
        private const float MinaFullAt = 0.6f;       // ... e ficam inteiros
        private const float MinaStartScale = 0.7f;   // os chifres nascem de dentro do corpo (escala a partir do centro)
        private const float PulseFrom = 0.75f;       // ultimo trecho: pulsa avisando
        private const float PulseAmp = 0.05f;        // +-5% de escala
        private const float PulseHz = 7f;
        private const float DeflateSeconds = 0.35f;  // morto antes de explodir: murcha
        /// <summary>Dano da explosao em jogador e criatura no raio da dinamite (4,5 m). Jogador tem 100; dinamite: 200.</summary>
        internal const int BlastDamage = 60;

        // corpo (bola do colisor) no espaco da malha: a bola do Baiacu chefe tem raio 0,27 no osso do corpo
        private const float BodyRadius = 0.27f;
        private static readonly Vector3 BodyCenter = new Vector3(-0.02f, 0f, 0.03f);

        private Creature _c;
        private Transform[] _vis;
        private Renderer[] _mina;
        private SphereCollider[] _spheres;
        private float _armedAt = -1f, _scale = 1f;
        private bool _exploded, _minaOn;

        internal static void Setup(Creature c)
        {
            SignatureFish.DiesInWater(c);
            Bounds? all = null;
            foreach (var go in new[] { R.Get<GameObject>(typeof(Creature), c, "_disableOnShiny"), R.Get<GameObject>(typeof(Creature), c, "_enableOnShiny") })
            {
                if (!go) continue;
                var sphere = go.GetComponent<SphereCollider>();
                if (sphere) { sphere.center = BodyCenter; sphere.radius = BodyRadius; }
                var vis = go.transform.Find(RigidFish.VisName);
                var mf = vis ? vis.GetComponent<MeshFilter>() : null;
                if (!mf || !mf.sharedMesh) continue;
                var rb = RigidFish.BoundsIn(c.transform, go.transform, mf.sharedMesh.bounds);
                if (all.HasValue) { var a = all.Value; a.Encapsulate(rb); all = a; }
                else all = rb;
            }
            if (all.HasValue) RigidFish.FitPickUp(c, all.Value, 1f);
            c.gameObject.AddComponent<BaiacuFuse>();
        }

        private void Awake()
        {
            _c = GetComponent<Creature>();
            _vis = _c ? RigidFish.Visuals(_c) : new Transform[0];
            _mina = GetComponentsInChildren<Renderer>(true).Where(r => r.name == MinaPart).ToArray();
            _spheres = GetComponentsInChildren<SphereCollider>(true).Where(s => !s.isTrigger).ToArray();
        }

        private void Update()
        {
            if (!_c || _exploded) return;
            if (_c.IsDead)
            {
                if (_scale > 1f || _minaOn)
                {
                    _scale = Mathf.MoveTowards(_scale, 1f, (InflateScale - 1f) / DeflateSeconds * Time.deltaTime);
                    Pose(_scale, 0f);
                }
                return;
            }
            if (_armedAt < 0f)
            {
                if (!(_c.IsServerInitialized || _c.IsClientInitialized)) return;
                // no anzol debaixo d'agua nao: o pavio queimava enquanto a pessoa recolhia a linha
                var at = transform.position;
                if (_c.AttachedRod && at.y < WaterManager.GetWaterHeight(at) + ArmAboveWater) return;
                _armedAt = Time.time;
            }
            float t = Time.time - _armedAt;
            float p = Mathf.Clamp01(t / FuseSeconds);
            float s = Mathf.Lerp(1f, InflateScale, Mathf.SmoothStep(0f, 1f, p));
            if (p > PulseFrom) s *= 1f + PulseAmp * Mathf.InverseLerp(PulseFrom, 1f, p) * Mathf.Sin(t * PulseHz * 2f * Mathf.PI);
            float m = p < MinaShowAt ? 0f : Mathf.Lerp(MinaStartScale, 1f, Mathf.InverseLerp(MinaShowAt, MinaFullAt, p));
            _scale = s;
            Pose(s, m);
            if (p >= 1f && _c.IsServerInitialized) Explode();
        }

        private void Pose(float s, float mina)
        {
            foreach (var v in _vis) if (v) v.localScale = Vector3.one * s;
            _minaOn = mina > 0f;
            foreach (var r in _mina)
            {
                if (!r) continue;
                r.enabled = _minaOn;
                r.transform.localScale = Vector3.one * Mathf.Max(mina, 0.01f);
            }
            foreach (var sp in _spheres)
            {
                if (!sp) continue;
                sp.radius = BodyRadius * s;
                sp.center = BodyCenter * s;
            }
        }

        /// <summary>Anfitriao: some com o peixe e detona a explosao no lugar dele.</summary>
        private void Explode()
        {
            _exploded = true;
            var pos = _c.Rig ? _c.Rig.worldCenterOfMass : transform.position;
            // sem colisor: a propria explosao nao acha o baiacu (senao ele morria nela e entrava no diario de todos)
            foreach (var col in GetComponentsInChildren<Collider>(true)) col.enabled = false;
            // ainda no anzol: solta antes, como o Server.ReleaseItemFromBait do jogo (o jogo nunca apaga peixe preso na linha)
            var rod = _c.AttachedRod;
            if (rod)
            {
                _c.SetAttachedRod(null);
                if (rod.Holder) rod.Holder.Inventory.ServerOnBaitUsed();
            }
            _c.DestroyItem((byte)DestroyReason.Immediate);
            WeaponPowers.Blast(pos, null, 1f, BlastDamage);
            Plugin.L.LogInfo($"[baiacu] explodiu em {pos} (dano {BlastDamage})");
        }
    }
}
