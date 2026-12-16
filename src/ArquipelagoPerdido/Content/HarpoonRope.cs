using System;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Recolher a corda do arpao. Depois que o tiro LOCAL do arpao acerta chao, pedra, barco ou um chefe, ha 2 s em que
    /// segurar o botao direito puxa o proprio jogador ate o ponto (no maximo 25 m, por no maximo 2 s, a ~14 m/s).
    /// Sem ancora valida o botao direito continua mirando. O movimento do jogador e do proprio cliente no jogo, entao
    /// isto e so local (vale igual online). PlayerMovement.Move reescreve a velocidade todo quadro de fisica: o puxao
    /// e imposto num posfixo dele.
    /// </summary>
    internal static class HarpoonRope
    {
        public const float MaxDist = 25f, AnchorLife = 2f, PullTime = 2f, Speed = 14f;

        private static Vector3 _point, _local;
        private static Transform _follow;
        private static bool _pulls, _active;
        private static float _setAt = -999f, _reelAt, _slowFor, _pullTime = PullTime;
        private static Vector3 _lastPos;
        private static GameObject _rope;

        public static bool Active => _active;

        /// <summary>Ancoras postas desde que o jogo abriu (QA: Active so liga quando o jogador recolhe).</summary>
        internal static int Anchors { get; private set; }

        private static Vector3 Anchor => _follow ? _follow.TransformPoint(_local) : _point;

        public static void SetAnchor(Vector3 point, Transform follow, bool pullsPlayer)
        {
            Release();
            Anchors++;
            _point = point;
            _follow = follow;
            _local = follow ? follow.InverseTransformPoint(point) : Vector3.zero;
            _pulls = pullsPlayer;
            _setAt = Time.time;
        }

        public static bool TryReel()
        {
            var p = Player.LocalPlayer;
            if (_active || !p || !p.Transform) return _active;
            if (Time.time - _setAt > AnchorLife || !_pulls) return false;
            // Oficina do Arpao (1.2.1): a corda reforcada alcanca +5 m por nivel; o tempo do puxao acompanha a distancia
            float range = HarpoonWorkshop.RopeRange(p.Holding.HeldItem);
            float dist = Vector3.Distance(WeaponPowers.OwnerPos(p), Anchor);
            if (dist > range) return false;
            _pullTime = Mathf.Max(PullTime, dist / Speed + 0.6f);
            _active = true;
            _reelAt = Time.time;
            _slowFor = 0f;
            _lastPos = WeaponPowers.OwnerPos(p);
            ModSounds.PlayAt("arpao_carretel", _lastPos, 0.9f);
            Plugin.L.LogInfo($"[poderes] arpao: recolhendo ate {Anchor} ({Vector3.Distance(_lastPos, Anchor):0.0} m)");
            return true;
        }

        public static void Release()
        {
            if (_active) _setAt = -999f; // a ancora so serve uma vez
            _active = false;
            if (_rope) UnityEngine.Object.Destroy(_rope);
            _rope = null;
        }

        /// <summary>Posfixo de PlayerMovement.Move (so o jogador local).</summary>
        internal static void AfterMove(PlayerMovement mv)
        {
            if (!_active) return;
            var p = Player.LocalPlayer;
            if (!p || p.Movement != mv) return;
            var rig = Util.R.Get<Rigidbody>(typeof(PlayerMovement), mv, "_rig");
            if (!rig) { Release(); return; }
            float t = Time.time - _reelAt;
            var target = Anchor + Vector3.up * 1.0f;
            var to = target - rig.position;
            if (t > _pullTime || to.magnitude < 1.5f || p.Dying.IsDead) { Release(); return; }
            // bateu em algo: andou menos de 2 m/s por 0,25 s depois do arranque
            float sp = (rig.position - _lastPos).magnitude / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            _lastPos = rig.position;
            _slowFor = t > 0.2f && sp < 2f ? _slowFor + Time.fixedDeltaTime : 0f;
            if (_slowFor >= 0.25f) { Release(); return; }
            var v = to.normalized * Speed;
            if (t < 0.3f) v += Vector3.up * 1.5f;
            rig.linearVelocity = v;
            DrawRope(WeaponPowers.HandPos(p), Anchor);
        }

        private static void DrawRope(Vector3 a, Vector3 b)
        {
            var d = b - a;
            if (d.sqrMagnitude < 0.04f) return;
            if (!_rope) _rope = WeaponPowers.RopeBox();
            if (!_rope) return;
            _rope.transform.position = (a + b) * 0.5f;
            _rope.transform.rotation = Quaternion.LookRotation(d);
            _rope.transform.localScale = new Vector3(0.03f, 0.03f, d.magnitude);
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "Move")]
    internal static class P_HarpoonReelMove
    {
        static void Postfix(PlayerMovement __instance)
        {
            try { HarpoonRope.AfterMove(__instance); }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] recolher: " + e.Message); HarpoonRope.Release(); }
        }
    }

    /// <summary>
    /// Botao direito com o arpao: com ancora valida recolhe a corda (e nao mira); sem ancora, mira como a sniper.
    /// Weapon sobrescreve SecondaryInput/Canceled, entao o patch e no Weapon (no Item base nao pegaria).
    /// </summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.SecondaryInput))]
    internal static class P_HarpoonReelInput
    {
        static bool Prefix(Weapon __instance)
        {
            try
            {
                if (!__instance || __instance.ID != WeaponPowers.Arpao || !__instance.Holder || !__instance.Holder.Owner.IsLocalClient) return true;
                if (HarpoonGatling.IsMounted(__instance)) return true; // gatling: o botao direito mira e gira o tambor
                return !HarpoonRope.TryReel();
            }
            catch (Exception e) { Plugin.L.LogWarning("[poderes] recolher: " + e.Message); return true; }
        }
    }

    /// <summary>Soltar o botao direito com o arpao solta a corda (a mira do jogo continua igual).</summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.SecondaryInputCanceled))]
    internal static class P_HarpoonReelRelease
    {
        static void Prefix(Weapon __instance)
        {
            if (__instance && __instance.ID == WeaponPowers.Arpao && HarpoonRope.Active) HarpoonRope.Release();
        }
    }
}
