using System;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// O que um chefe faz com o corpo do jogador: lentidao, empurrao e arrasto (docs/boss_fights.md 2.3).
    /// Tudo LOCAL: o movimento do jogador e do proprio cliente, entao cada cliente aplica em si mesmo quando o evento do
    /// chefe (BossFx) diz que foi ele o atingido. Nao precisa de mensagem de rede.
    /// O jogo nao tem empurrao que funcione em jogador vivo: PlayerMovement.Move reescreve a velocidade horizontal todo
    /// quadro de fisica e a corta na velocidade de andar (a forca do Server.HitPlayer so vale para o corpo de quem morre).
    /// Por isso o empurrao daqui e somado DEPOIS do Move, como o recolher do arpao (HarpoonRope).
    /// </summary>
    internal static class BossForces
    {
        public static int Pushes, Slows, Drags; // contadores para o teste (qa_luta)

        private static float _slowUntil, _slowFactor = 1f;
        private static Vector3 _push;
        private static bool _lift;
        private static Creature _dragBy;
        private static float _dragUntil;
        private static bool _wasDragged;

        public static bool Slowed => Time.time < _slowUntil;
        public static bool Dragged => _dragBy && Time.time < _dragUntil;

        public static void Slow(float secs, float factor)
        {
            _slowUntil = Mathf.Max(_slowUntil, Time.time + secs);
            _slowFactor = Mathf.Clamp(factor, 0.1f, 1f);
            Slows++;
        }

        /// <summary>Empurrao: a parte para cima entra uma vez; a horizontal some em ~1 s (anda cerca de v / 3,2 metros).</summary>
        public static void Push(Vector3 v)
        {
            _push = v;
            _lift = v.y > 0.1f;
            Pushes++;
        }

        /// <summary>Preso na boca do chefe por 'secs' (segue a boca); ao soltar e jogado para a frente.</summary>
        public static void Drag(Creature by, float secs)
        {
            _dragBy = by;
            _dragUntil = Time.time + secs;
            Drags++;
        }

        public static void Clear()
        {
            _push = Vector3.zero;
            _lift = false;
            _dragBy = null;
            _wasDragged = false;
            _slowUntil = 0f;
        }

        internal static void AfterSpeed(PlayerMovement mv, ref float curMoveSpeed)
        {
            if (Time.time >= _slowUntil) return;
            var p = Player.LocalPlayer;
            if (!p || p.Movement != mv) return;
            curMoveSpeed *= _slowFactor;
        }

        internal static void AfterMove(PlayerMovement mv, Rigidbody rig)
        {
            if (!_wasDragged && !_dragBy && _push.sqrMagnitude < 0.25f) return;
            var p = Player.LocalPlayer;
            if (!p || p.Movement != mv || !rig) return;
            if (p.Dying && p.Dying.IsDead) { Clear(); return; }

            if (Dragged && !_dragBy.IsDead)
            {
                var to = BossFx.Mouth(_dragBy) - rig.position;
                rig.linearVelocity = Vector3.ClampMagnitude(to * 8f, 34f);
                _wasDragged = true;
                return;
            }
            if (_wasDragged)
            {
                // soltou: jogado para a frente do chefe e um pouco para cima
                _wasDragged = false;
                if (_dragBy)
                {
                    var f = _dragBy.Rig ? _dragBy.Rig.transform.forward : _dragBy.transform.forward;
                    f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) Push(f.normalized * 12f + Vector3.up * 5f);
                }
                _dragBy = null;
            }
            if (_push.sqrMagnitude < 0.25f) { _push = Vector3.zero; return; }
            var v = rig.linearVelocity;
            if (_lift) { v.y = Mathf.Max(v.y, _push.y); _lift = false; }
            v.x += _push.x;
            v.z += _push.z;
            rig.linearVelocity = v;
            _push.y = 0f;
            // some pelo tempo, nao por quadro: a fisica do jogo roda a 100 Hz. Um empurrao de 14 m/s leva ~4,5 m
            _push *= Mathf.Exp(-3.2f * Time.fixedDeltaTime);
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "Move")]
    internal static class P_BossForcesMove
    {
        static void Postfix(PlayerMovement __instance, Rigidbody ____rig)
        {
            try { BossForces.AfterMove(__instance, ____rig); }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] forca no jogador: " + e.Message); BossForces.Clear(); }
        }
    }

    [HarmonyPatch(typeof(PlayerMovement), "UpdateMoveSpeed")]
    internal static class P_BossForcesSpeed
    {
        static void Postfix(PlayerMovement __instance, ref float ____curMoveSpeed)
        {
            BossForces.AfterSpeed(__instance, ref ____curMoveSpeed);
        }
    }
}
