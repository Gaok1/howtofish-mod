using System;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Dom do mar do tridente, so com ele NA MAO: nao afoga, nada 1,7x mais rapido e, de cabeca debaixo d'agua, nada para
    /// onde olha (parado, nao afunda). O jogo fere quem fica com a cabeca submersa por mais de 2 s; aqui o relogio do
    /// afogamento nao anda. O movimento do jogador e do cliente dono, entao isto vale igual online.
    /// </summary>
    internal static class TridentSea
    {
        public const float SwimMul = 1.7f;

        public static bool Active(Player p)
        {
            var h = p && p.Holding ? p.Holding.HeldItem : null;
            return h && h.ID == WeaponPowers.Tridente && !h.IsInInventory;
        }

        [HarmonyPatch(typeof(PlayerMovement), "UnderWaterCheck")]
        private static class NoDrowning
        {
            private static void Prefix(PlayerMovement __instance)
            {
                try
                {
                    var p = R.Get<Player>(typeof(PlayerMovement), __instance, "_player");
                    if (Active(p)) R.Set(typeof(PlayerMovement), __instance, "_timeWentUnderWater", Time.time);
                }
                catch (Exception e) { Plugin.L.LogWarning("[tridente] respirar: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(PlayerMovement), "Move")]
        private static class FastSwim
        {
            private static void Postfix(PlayerMovement __instance)
            {
                try
                {
                    var p = R.Get<Player>(typeof(PlayerMovement), __instance, "_player");
                    if (!p || p.Owner == null || !p.Owner.IsLocalClient || !Active(p)) return;
                    if (!R.Get<bool>(typeof(PlayerMovement), __instance, "_isSwimming") || __instance.OnBoat) return;
                    var rig = R.Get<Rigidbody>(typeof(PlayerMovement), __instance, "_rig");
                    if (!rig || rig.isKinematic) return;
                    var v = rig.linearVelocity;
                    bool headUnder = R.Get<bool>(typeof(PlayerMovement), __instance, "_isHeadUnderwater");
                    var input = p.BlockInputs ? Vector2.zero : __instance.Input; // menu/chat aberto: nao nada sozinho
                    if (headUnder && p.CamObject)
                    {
                        if (input.sqrMagnitude > 0.01f)
                        {
                            // nada para onde olha
                            float walk = R.Get<float>(typeof(PlayerMovement), __instance, "_walkSpeed");
                            var dir = p.CamObject.forward * input.y + p.CamObject.right * input.x;
                            v = dir.normalized * (walk * SwimMul);
                        }
                        else v = new Vector3(v.x, Mathf.Max(v.y, 0f), v.z); // parado nao afunda (pulo ainda sobe)
                    }
                    else { v.x *= SwimMul; v.z *= SwimMul; }
                    rig.linearVelocity = v;
                }
                catch (Exception e) { Plugin.L.LogWarning("[tridente] nado: " + e.Message); }
            }
        }
    }
}
