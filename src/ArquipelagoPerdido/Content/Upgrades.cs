using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Niveis extras de afiacao (Melee) e municao (Attachments) nos prefabs do jogo, e o motor nivel 4 (Kit Pirata).
    /// Os prefabs mudam igual em todo computador; o indice continua sendo a SyncVar do jogo.
    /// </summary>
    internal static class Upgrades
    {
        public const int Extra = 4;
        /// <summary>Ultimo indice do jogo base (o maior entre os itens).</summary>
        public static int SharpLast = 15, BulletLast = 5;
        public const byte PirateMotor = 3;
        public const int PirateMotorCost = 30000;
        public const float PirateForceMul = 1.35f;

        public static void Extend(IEnumerable<Item> items)
        {
            int melee = 0, guns = 0;
            int sl = -1, bl = -1;
            foreach (var it in items)
            {
                if (!it) continue;
                try
                {
                    var m = it.GetComponentInChildren<Melee>(true);
                    if (m)
                    {
                        var arr = R.Get<SharpnessUpgrade[]>(typeof(Melee), m, "_sharpnessUpgrades");
                        if (arr != null && arr.Length > 1)
                        {
                            sl = Math.Max(sl, arr.Length - 1);
                            R.Set(typeof(Melee), m, "_sharpnessUpgrades", Grow(arr, (last, i) =>
                            {
                                var u = new SharpnessUpgrade();
                                R.Set(u, "_damage", (int)Math.Round(last.Damage * Math.Pow(1.3, i)));
                                R.Set(u, "_cost", RoundCost(last.Cost * Math.Pow(1.75, i)));
                                return u;
                            }));
                            melee++;
                        }
                    }
                    var a = it.GetComponentInChildren<Attachments>(true);
                    if (a)
                    {
                        var arr = R.Get<BulletUpgrade[]>(typeof(Attachments), a, "_bulletUpgrades");
                        if (arr != null && arr.Length > 1)
                        {
                            bl = Math.Max(bl, arr.Length - 1);
                            R.Set(typeof(Attachments), a, "_bulletUpgrades", Grow(arr, (last, i) =>
                            {
                                var u = new BulletUpgrade();
                                R.Set(u, "_damage", (int)Math.Round(last.Damage * Math.Pow(1.3, i)));
                                R.Set(u, "_currency", last.Currency);
                                R.Set(u, "_cost", RoundCost(last.Cost * Math.Pow(1.75, i)));
                                return u;
                            }));
                            guns++;
                        }
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning($"[upgrades] {it.name}: {e.Message}"); }
            }
            if (sl > 0) SharpLast = sl;
            if (bl > 0) BulletLast = bl;
            Plugin.L.LogInfo($"[upgrades] +{Extra} niveis: afiacao em {melee} armas (base ate {SharpLast}), municao em {guns} armas (base ate {BulletLast})");
        }

        private static T[] Grow<T>(T[] arr, Func<T, int, T> make)
        {
            var last = arr[arr.Length - 1];
            var list = arr.ToList();
            for (int i = 1; i <= Extra; i++) list.Add(make(last, i));
            return list.ToArray();
        }

        private static int RoundCost(double c) => c < 1000 ? (int)(Math.Round(c / 10) * 10) : (int)(Math.Round(c / 100) * 100);

        /// <summary>Teto das lojas do mod: nivel extra n (1..Extra).</summary>
        public static byte SharpCap(int extra) => (byte)(SharpLast + extra);
        public static byte BulletCap(int extra) => (byte)(BulletLast + extra);

        // ------------------------------------------------------------------ motor nivel 4: Kit Pirata

        [HarmonyPatch(typeof(Boat), "Awake"), HarmonyPrefix]
        private static void BoatAwake(Boat __instance)
        {
            try
            {
                var motors = R.Get<List<BoatMotor>>(typeof(Boat), __instance, "_motors");
                if (motors == null || motors.Count == 0 || motors.Count > PirateMotor) return;
                var src = motors[motors.Count - 1];
                if (src.GetComponentsInChildren<NetworkBehaviour>(true).Length > 0 || src.GetComponent<NetworkObject>())
                {
                    Plugin.L.LogWarning("[barco] motor tem componentes de rede; kit pirata usa o motor 3 sem clonar");
                    motors.Add(src);
                }
                else
                {
                    var wasActive = src.gameObject.activeSelf;
                    var clone = Object.Instantiate(src.gameObject, src.transform.parent, false);
                    clone.name = "ArqPirateMotor";
                    clone.SetActive(false);
                    if (!wasActive) src.gameObject.SetActive(false);
                    var bm = clone.GetComponent<BoatMotor>();
                    R.SetProp(typeof(BoatMotor), bm, "Force", src.Force * PirateForceMul);
                    motors.Add(bm);
                }
                AttachKit(__instance);
            }
            catch (Exception e) { Plugin.L.LogError("[barco] kit pirata: " + e); }
        }

        private static readonly Dictionary<Boat, GameObject> Kits = new Dictionary<Boat, GameObject>();

        private static void AttachKit(Boat boat)
        {
            if (!Htfm.Exists("boat_pirata")) return;
            Transform hull = null;
            foreach (var mf in boat.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && mf.sharedMesh.name.StartsWith("Boat2")) { hull = mf.transform; break; }
            if (!hull)
                foreach (var sr in boat.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (sr.sharedMesh && sr.sharedMesh.name.StartsWith("Boat2")) { hull = sr.transform; break; }
            if (!hull) { Plugin.L.LogWarning("[barco] casco Boat2 nao achado; kit pirata sem visual"); return; }
            var kit = new GameObject("ArqPirateKit");
            kit.transform.SetParent(hull, false);
            int layer = hull.gameObject.layer;
            Htfm.Spawn(Htfm.Load("boat_pirata"), kit.transform, layer);
            kit.SetActive(false);
            Kits[boat] = kit;
        }

        [HarmonyPatch(typeof(Boat), "OnMotorChange"), HarmonyPostfix]
        private static void MotorChanged(Boat __instance, byte next)
        {
            if (Kits.TryGetValue(__instance, out var kit) && kit) kit.SetActive(next >= PirateMotor);
        }

        [HarmonyPatch(typeof(Boat), "OnDestroy"), HarmonyPostfix]
        private static void BoatGone(Boat __instance) => Kits.Remove(__instance);
    }
}
