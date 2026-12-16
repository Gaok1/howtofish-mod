using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Kar 98 da Coruja (1.2.80): fuzil de ferrolho da Geleira, no lugar da Besta Baleeira e com o MESMO ID (236). Assim
    /// toda besta já comprada (na mão, no chão, no save ou na mochila) vira Kar 98 ao carregar.
    /// Clone da sniper do jogo: tiro, ferrolho e recarga são os clipes dela, que mexem as peças do modelo novo.
    /// A luneta vem de fábrica e o acerto deixa o alvo lento (KarSlow).
    /// </summary>
    internal static class Kar98
    {
        /// <summary>
        /// No prefab: a luneta do jogo vira a mira de fábrica (índice 0) e a mira de ferro vai para o lugar dela. Trocar,
        /// em vez de repetir, porque o jogo não aceita a mesma mira duas vezes na lista.
        /// </summary>
        internal static void BuiltInScope(Item it)
        {
            var a = it.GetComponentInChildren<Attachments>(true);
            var sights = a ? R.Get<List<Sight>>(typeof(Attachments), a, "_sights") : null;
            int i = sights?.FindIndex(s => s && s.UseSniperUi) ?? -1;
            if (i < 0) { Plugin.L.LogWarning("[kar98] sem luneta na sniper do jogo: fica a mira de ferro"); return; }
            (sights[0], sights[i]) = (sights[i], sights[0]);
        }

        /// <summary>Besta salva: os índices dela (munição do arco, acessórios) não servem para o fuzil; traz para dentro da tabela.</summary>
        [HarmonyPatch(typeof(Attachments), nameof(Attachments.LoadFromSave))]
        private static class FromCrossbow
        {
            private static void Postfix(Attachments __instance)
            {
                var it = __instance ? __instance.GetComponentInParent<Item>() : null;
                if (!it || it.ID != WeaponPowers.Kar98) return;
                int last = R.Get<BulletUpgrade[]>(typeof(Attachments), __instance, "_bulletUpgrades").Length - 1;
                if (__instance._syncedBulletIndex.Value > last) __instance._syncedBulletIndex.Value = (byte)last;
                __instance._syncedSight.Value = 0;
                __instance._syncedBarrelAttachment.Value = 0;
                __instance._syncedQuiverIndex.Value = 0;
                __instance._syncedExtendedMag.Value = false;
                __instance._syncedLaserSight.Value = false;
            }
        }
    }

    /// <summary>
    /// Com o olho na luneta, o jogo desenha a tela de luneta e desliga a arma e a luneta dele (_disableWhenSniperUi). A
    /// nossa luneta é uma peça à parte, fora dessa lista: some junto, só para quem está mirando.
    /// </summary>
    internal sealed class KarScope : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer _scope;
        private Weapon _w;
        private bool _hidden;
        private static readonly AccessTools.FieldRef<Weapon, float> AimPercent = AccessTools.FieldRefAccess<Weapon, float>("_aimPercent");

        internal static void Attach(Item it, SkinnedMeshRenderer scope) => it.gameObject.AddComponent<KarScope>()._scope = scope;

        private void Awake() => _w = GetComponent<Weapon>();

        private void OnDisable() => Set(false);

        private void LateUpdate()
        {
            var p = _w ? _w.Holder : null;
            Set(p && !_w.IsInInventory && p.Owner.IsLocalClient && _w.Attachments && _w.Attachments.UseSniperUi &&
                AimPercent(_w) >= _w.Attachments.SniperUiAimPercent);
        }

        private void Set(bool hide)
        {
            if (hide == _hidden) return;
            _hidden = hide;
            if (_scope) _scope.forceRenderingOff = hide;
        }
    }

    /// <summary>
    /// Lentidão do tiro gelado. Entra em todos os clientes pelo acerto em criatura (ObserverHit). Só quem simula o bicho
    /// muda a velocidade; a Coruja, que o cérebro move à mão, consulta Factor. Um acerto novo renova o tempo, sem somar.
    /// </summary>
    [DefaultExecutionOrder(200)] // depois do movimento do jogo no mesmo passo de física
    internal sealed class KarSlow : MonoBehaviour
    {
        internal const float FishSecs = 4f, BossSecs = 3f;
        /// <summary>Velocidade da Coruja enquanto lenta.</summary>
        internal const float OwlSpeed = 0.65f;
        private const float FishDrag = 0.93f, BossDrag = 0.92f; // por passo de física (50 por segundo)

        private Creature _c;
        private float _until, _nextFx;

        private bool Active => Time.time < _until && _c && !_c.IsDead;

        internal static void Apply(Creature c, Vector3 at)
        {
            if (!c || c.IsDead) return;
            var s = c.GetComponent<KarSlow>();
            if (!s) { s = c.gameObject.AddComponent<KarSlow>(); s._c = c; }
            if (!s.Active) ModSounds.PlayAt("gelo_congela", at, 0.6f);
            s._until = Time.time + (c.BossType == BossType.None ? FishSecs : BossSecs);
            Vfx.Burst(at, Vfx.Ice, 12, 1.5f, 4.5f, 0.35f, 0.8f, 0.05f, 4f, true);
        }

        internal static float Factor(Component c)
        {
            var s = c ? c.GetComponent<KarSlow>() : null;
            return s && s.Active ? OwlSpeed : 1f;
        }

        private void FixedUpdate()
        {
            if (!Active) return;
            if (Time.time >= _nextFx)
            {
                _nextFx = Time.time + 0.35f;
                bool boss = _c.BossType == BossType.Boss;
                Vfx.Burst(boss ? BossFx.Center(_c) : _c.transform.position, Vfx.Ice, boss ? 8 : 4, 0.4f, boss ? 3.5f : 1.2f, 0.5f, 1.1f, boss ? 0.09f : 0.04f, 1.5f, true);
            }
            if (_c.Holder || !_c.RigidbodySync || !_c.RigidbodySync.IsSimulatedLocal || !_c.Rig || _c.Rig.isKinematic) return;
            var v = _c.Rig.linearVelocity;
            float k = _c.BossType == BossType.None ? FishDrag : BossDrag;
            _c.Rig.linearVelocity = new Vector3(v.x * k, v.y, v.z * k); // a queda e o salto ficam como são
        }
    }
}
