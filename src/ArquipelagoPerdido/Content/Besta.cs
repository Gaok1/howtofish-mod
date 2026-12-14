using System;
using System.Reflection;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Besta Baleeira (1.2.3): clone do Arco. Segurar gira o sarilho (o clipe Fire e a carga, que o jogo esfrega pelo
    /// normalizedTime; dano e velocidade crescem com ela, como no Arco); soltar dispara. O Arco do jogo volta para Idle
    /// no tiro; a besta toca FireLast (a corda estala e o virote some), e o proprio Weapon.Update segura a recarga ate o
    /// clipe acabar. O congelamento do alvo fica em WeaponPowers (acerto em criatura) e o virote visivel em ProjectileVisuals.
    /// </summary>
    internal static class Besta
    {
        private static readonly MethodInfo Restore = AccessTools.Method(typeof(Bow), "RestoreChargeAnimation");
        private static readonly MethodInfo Clear = AccessTools.Method(typeof(Bow), "ClearCharge");

        /// <summary>No prefab: o som da carga vira a catraca do sarilho.</summary>
        internal static void Setup(Item it)
        {
            var bow = it.GetComponentInChildren<Bow>(true);
            var clip = ModSounds.Get("besta_manivela");
            if (!bow || !clip) { Plugin.L.LogWarning("[besta] sem Bow ou sem besta_manivela: carga com o som do arco"); return; }
            var bands = R.Get<Array>(typeof(Bow), bow, "_chargeSoundBands");
            int n = 0;
            if (bands != null)
                foreach (var b in bands)
                    if (b != null) { R.Set(b, "_clips", new[] { clip }); n++; }
            // balistica de besta (o Arco cai 20 m/s2 a 50 m/s: ~3,6 m de queda a 30 m, e o jogo nao tem reticula)
            R.Set(typeof(Weapon), bow, "_projSpeed", ProjSpeed);
            var info = R.Get<WeaponInfo>(typeof(Weapon), bow, "_weaponInfo");
            if (info != null) info.ProjectileGravity = ProjGravity;
            BestaLaser.Attach(it);
            BestaSight.Attach(it);
            Plugin.L.LogInfo($"[besta] som da carga em {n} faixa(s); virote {ProjSpeed} m/s, gravidade {ProjGravity}");
        }

        /// <summary>Velocidade do virote com carga cheia (Arco: 50) e gravidade dele (Arco: 20).</summary>
        private const float ProjSpeed = 75f, ProjGravity = 4f;

        private static bool IsBolt(Projectile pr) => WeaponPowers.ShotId(pr) == WeaponPowers.Besta;

        /// <summary>Em voo, a flecha do tipo de projetil do Arco nao e desenhada: quem aparece e o peixe (ProjectileVisuals).</summary>
        [HarmonyPatch(typeof(ProjectileManager), "MatrixFromProjectile")]
        private static class P_HideArrow
        {
            private static void Postfix(Projectile projectile, ref Matrix4x4 __result)
            {
                if (IsBolt(projectile)) __result = Matrix4x4.TRS(__result.GetPosition(), Quaternion.identity, Vector3.zero);
            }
        }

        /// <summary>Ao cair, no lugar da flecha espetada do Arco fica o peixe-virote cravado.</summary>
        [HarmonyPatch(typeof(ProjectileManager), "TryLandMeshInstance")]
        private static class P_StuckBolt
        {
            private static bool Prefix(Projectile projectile, Vector3 pos, Vector3 dir, Transform hitTransform, ref bool __result)
            {
                if (!IsBolt(projectile)) return true;
                try
                {
                    ProjectileVisuals.StuckBolt(pos, dir, hitTransform);
                    ModSounds.PlayAt("gelo_quebra", pos, 0.5f);
                }
                catch (Exception e) { Plugin.L.LogWarning("[besta] virote cravado: " + e.Message); }
                __result = true;
                return false;
            }
        }

        /// <summary>
        /// O tiro da besta sai da camera (0,8 m a frente, apontando para o centro da tela), como o jogo faz com luneta.
        /// O bico do virote fica baixo e a direita, ~0,7 m a frente do osso: o GunClippingRay do jogo (camera -> bico)
        /// cruzava o proprio corpo e matava o projetil, e o virote saia de lado. O FirePoint volta ao lugar depois.
        /// </summary>
        [HarmonyPatch(typeof(Weapon), "Shoot")]
        private static class P_ShootFromEye
        {
            private static void Prefix(Weapon __instance, out (Transform fp, Vector3 lp, Quaternion lr) __state)
            {
                __state = default;
                if (!__instance || __instance.ID != WeaponPowers.Besta || !__instance.Holder || !__instance.Attachments) return;
                var fp = __instance.Attachments.FirePoint;
                var cam = __instance.Holder.Camera ? __instance.Holder.Camera.CamTransform : null;
                if (!fp || !cam) return;
                __state = (fp, fp.localPosition, fp.localRotation);
                fp.SetPositionAndRotation(cam.position + cam.forward * EyeForward, Quaternion.LookRotation(cam.forward, cam.up));
            }

            private static void Finalizer((Transform fp, Vector3 lp, Quaternion lr) __state)
            {
                if (!__state.fp) return;
                __state.fp.localPosition = __state.lp;
                __state.fp.localRotation = __state.lr;
            }
        }

        /// <summary>
        /// Melhoria de dano: a besta usa a tabela de dano do Arco (_bulletUpgrades), que o jogo vende na placa de municao
        /// "para flechas" (_forArrows). As armarias das ilhas do mod sao copiadas da ilha 4, que so tem a placa de bala.
        /// Com a besta na mao, a placa de bala passa a atender a besta (e mostra "melhorar flechas").
        /// </summary>
        [HarmonyPatch(typeof(BulletPurchasable), nameof(BulletPurchasable.Hover))]
        private static class P_ArrowAmmo
        {
            private static readonly FieldInfo ForArrows = AccessTools.Field(typeof(BulletPurchasable), "_forArrows");

            private static void Prefix(BulletPurchasable __instance, out bool __state)
            {
                __state = false;
                var p = Player.LocalPlayer;
                var h = p ? p.Holding.HeldItem : null;
                if (!h || h.ID != WeaponPowers.Besta || ForArrows == null || (bool)ForArrows.GetValue(__instance)) return;
                ForArrows.SetValue(__instance, true);
                __state = true;
            }

            private static void Finalizer(BulletPurchasable __instance, bool __state)
            {
                if (__state) ForArrows.SetValue(__instance, false);
            }
        }

        /// <summary>Distancia a frente da camera de onde o virote sai (a do jogo com luneta, _modelForwardLength).</summary>
        private const float EyeForward = 0.8f;

        [HarmonyPatch(typeof(Bow), "PlayShotAnimation")]
        private static class P_Shot
        {
            private static bool Prefix(Bow __instance)
            {
                if (!__instance || __instance.ID != WeaponPowers.Besta) return true;
                try
                {
                    Restore?.Invoke(__instance, null);
                    Clear?.Invoke(__instance, null);
                    var anim = R.Get<Animation>(typeof(Weapon), __instance, "_anim");
                    if (!anim || !anim["FireLast"]) return true;
                    anim.Stop();
                    anim.Play("FireLast");
                    return false;
                }
                catch (Exception e)
                {
                    Plugin.L.LogWarning("[besta] tiro: " + e.Message);
                    return true;
                }
            }
        }
    }

    /// <summary>
    /// Laser de fabrica da besta (nao e o acessorio comprado): o laser do Arco fica sempre ligado com a besta na mao de
    /// quem segura, sai do bico do virote e aponta para onde o tiro vai (o centro da tela; o tiro sai da camera, ver
    /// P_ShootFromEye), com alcance de besta em vez dos 5 m do acessorio.
    /// </summary>
    internal sealed class BestaLaser : MonoBehaviour
    {
        private const float Range = 150f;
        private static readonly FieldInfo Length = AccessTools.Field(typeof(LaserSight), "_laserLength");
        private static readonly FieldInfo LineField = AccessTools.Field(typeof(LaserSight), "_line");

        [SerializeField] private Weapon _w;
        [SerializeField] private LaserSight _laser;

        internal static void Attach(Item it)
        {
            var c = it.gameObject.GetComponent<BestaLaser>() ?? it.gameObject.AddComponent<BestaLaser>();
            c._w = it.GetComponentInChildren<Weapon>(true);
            c._laser = it.GetComponentInChildren<LaserSight>(true);
            if (c._laser && Length != null) Length.SetValue(c._laser, Range);
            if (!c._laser) Plugin.L.LogWarning("[besta] sem LaserSight no Arco: sem laser de fabrica");
        }

        private void LateUpdate()
        {
            if (!_w || !_laser) return;
            bool held = _w.Holder && !_w.IsInInventory && _w.Holder.Owner.IsLocalClient;
            if (_laser.gameObject.activeSelf != held) _laser.gameObject.SetActive(held);
            if (!held) return;
            if (!_laser.enabled) _laser.Toggle(true);
            var line = LineField?.GetValue(_laser) as LineRenderer;
            var fp = _w.Attachments ? _w.Attachments.FirePoint : null;
            var cam = _w.Holder.Camera ? _w.Holder.Camera.CamTransform : null;
            if (!line || !fp || !cam) return;
            var from = cam.position + cam.forward * 0.8f;
            var aim = Physics.Raycast(from, cam.forward, out var h, Range, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore)
                ? h.point : cam.position + cam.forward * Range;
            var d = aim - fp.position;
            if (d.sqrMagnitude < 0.01f) return;
            line.transform.SetPositionAndRotation(fp.position, Quaternion.LookRotation(d, cam.up));
        }
    }

    /// <summary>
    /// Mira da besta (ADS, botao direito). O jogo nao tem reticula e a besta herdava a mira invisivel do Arco, com a pose
    /// virada ~8 graus para o lado. Ao mirar, depois da animacao, o conjunto inteiro (Rig: arco, virote e as duas maos)
    /// gira ate o eixo do virote ficar paralelo ao olhar e se desloca ate o virote passar logo abaixo do centro da tela,
    /// como numa alca: o alvo logo acima da ponta do peixe e onde o tiro vai (ele sai da camera, ver P_ShootFromEye).
    /// Roda por ultimo (camera e balanco da arma ja no lugar do quadro).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    internal sealed class BestaSight : MonoBehaviour
    {
        /// <summary>Quanto o eixo do virote fica abaixo do centro da tela, em metros no espaco da camera.</summary>
        private const float Below = 0.025f;
        private static readonly AccessTools.FieldRef<Weapon, float> AimPercent = AccessTools.FieldRefAccess<Weapon, float>("_aimPercent");

        [SerializeField] private Weapon _w;
        [SerializeField] private Transform _rig, _arrow;
        private Vector3 _lp;
        private Quaternion _lr;
        private bool _saved;

        internal static void Attach(Item it)
        {
            var an = it.GetComponentInChildren<Animation>(true);
            var rig = an ? an.transform.Find("Rig") : null;
            var arrow = rig ? rig.Find("Arrow") : null;
            if (!rig || !arrow) { Plugin.L.LogWarning("[besta] mira: Rig/Arrow nao achados"); return; }
            var c = it.gameObject.GetComponent<BestaSight>() ?? it.gameObject.AddComponent<BestaSight>();
            c._w = it.GetComponentInChildren<Weapon>(true);
            c._rig = rig;
            c._arrow = arrow;
        }

        private void LateUpdate()
        {
            if (!_w || !_rig || !_arrow) return;
            if (!_saved) { _lp = _rig.localPosition; _lr = _rig.localRotation; _saved = true; }
            // o Rig nao tem chave nos clipes: desfaz o ajuste do quadro anterior
            _rig.localPosition = _lp;
            _rig.localRotation = _lr;
            if (!_w.Holder || _w.IsInInventory || !_w.Holder.Owner.IsLocalClient || !_w.Holder.Camera) return;
            float aim = AimPercent(_w);
            var cam = _w.Holder.Camera.CamTransform;
            if (aim <= 0.001f || !cam) return;
            // 1) eixo do virote (+Y do osso Arrow) paralelo ao olhar, girando em volta do proprio virote
            var pivot = _arrow.position;
            var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(_arrow.up, cam.forward), aim);
            _rig.SetPositionAndRotation(pivot + turn * (_rig.position - pivot), turn * _rig.rotation);
            // 2) o virote passa logo abaixo do centro da tela
            var p = cam.InverseTransformPoint(_arrow.position);
            var fix = cam.TransformVector(new Vector3(-p.x, -Below - p.y, 0f));
            _rig.position += fix * aim;
        }
    }
}
