using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    ///  qa_pinguins [rec]   na Geleira: bandos nascem, andam juntos, fogem para a agua quando o jogador come um pinguim
    ///                      na frente deles (caminho do jogo: PlayerEating.StartEating) e voltam para a praia.
    ///                      Com "rec" grava a fuga (dev/out/rec/pinguins_fuga).
    ///  pinguim_volta       manda todos os pinguins no mar voltarem agora (teste)
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator QaPinguins(bool rec)
        {
            Log("[qa] pinguins");
            yield return Until(() => PenguinFlock.All.Count >= 2 && PenguinLife.All.Count >= 2 * Penguins.PerFlock, 15f);
            Ok(PenguinFlock.All.Count >= 2, $"bandos na ilha ({PenguinFlock.All.Count})");
            Ok(PenguinLife.All.Count >= 2 * Penguins.PerFlock, $"pinguins nascidos ({PenguinLife.All.Count})");
            if (PenguinLife.All.Count == 0) yield break;

            // andando em bando
            var start = PenguinLife.All.ToDictionary(x => x, x => x.transform.position);
            yield return new WaitForSecondsRealtime(12f);
            int moved = start.Count(kv => kv.Key && (kv.Key.transform.position - kv.Value).magnitude > 0.5f);
            Ok(moved >= start.Count / 2, $"pinguins andando ({moved}/{start.Count} sairam do lugar em 12 s)");
            foreach (var f in PenguinFlock.All)
            {
                var mem = PenguinLife.All.Where(x => x.Flock == f).ToList();
                float spread = mem.Count > 0 ? mem.Average(x => Flat(x.transform.position - f.Anchor)) : 99f;
                int upright = mem.Count(x => Vector3.Dot(x.transform.up, Vector3.up) > 0.95f);
                Log($"  bando em {f.Home}: {mem.Count} membros, distancia media ao ponto de encontro {spread:0.0} m, em pe {upright}");
                Ok(mem.Count > 0 && spread < 4f, "bando junto");
                Ok(upright == mem.Count, "todos em pe");
            }

            // comer um pinguim na frente do bando
            var flock = PenguinFlock.All[0];
            var members = PenguinLife.All.Where(x => x.Flock == flock).ToList();
            var p = Player.LocalPlayer;
            var c = members.Count > 0 ? members.Aggregate(Vector3.zero, (s, x) => s + x.transform.position) / members.Count : flock.Anchor;
            var land = PenguinFlock.Ground(c + (c - flock.Home).normalized * 2f + Vector3.forward * 5f) ?? PenguinFlock.Ground(c + Vector3.right * 5f) ?? c + Vector3.up;
            var look = c - land; look.y = 0f;
            p.LocalTeleport(land + Vector3.up * 0.3f, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, true);
            yield return new WaitForSecondsRealtime(1f);
            var prevHeld = p.Holding.HeldItem;
            if (prevHeld) { prevHeld.Despawn(); yield return new WaitForSecondsRealtime(0.4f); }
            p.Hands.PrepareForItemPickup(Penguins.Id);
            Server.Instance.BuyItem(Penguins.Id, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity, true);
            yield return Until(() => p.Holding.HeldItem && p.Holding.HeldItem.ID == Penguins.Id, 3f);
            var food = p.Holding.HeldItem;
            Ok(food && food.ID == Penguins.Id, "pinguim na mao");
            if (!food) yield break;
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Photo("pinguim_mao");
            int fullness0 = p.Vitals ? p.Vitals._syncedFullness.Value : 0;
            if (rec)
            {
                var cam0 = land + Vector3.up * 6f - look.normalized * 6f;
                StartCoroutine(Rec("pinguins_fuga", "Pinguins fugindo", 14f, s => (cam0, c + (flock.Anchor - c) * 0.3f)));
                yield return new WaitForSecondsRealtime(1.5f);
            }
            AccessTools.Method(typeof(PlayerEating), "StartEating").Invoke(p.Eating, null);
            yield return Until(() => members.Any(x => x && x.ModeName == "Flee"), 2f);
            int fleeing = members.Count(x => x && (x.ModeName == "Flee" || x.ModeName == "Swim"));
            Ok(fleeing > 0, $"bando viu e correu ({fleeing}/{members.Count})");
            yield return Until(() => !food, 8f);
            Ok(!food, "pinguim comido");
            Log($"  saciedade {fullness0} -> {(p.Vitals ? p.Vitals._syncedFullness.Value : 0)}");
            yield return Until(() => members.Where(x => x).All(x => x.ModeName == "Swim" || x.ModeName == "Sea"), 15f);
            int inSea = members.Count(x => x && (x.ModeName == "Swim" || x.ModeName == "Sea"));
            Ok(inSea >= members.Count(x => x) - 1, $"bando no mar ({inSea}/{members.Count(x => x)})");
            foreach (var x in members.Where(x => x))
                Log($"    {x.name}: {x.ModeName}, agua {WaterManager.GetWaterHeight(x.transform.position):0.0} y {x.transform.position.y:0.0}");
            if (rec) yield return new WaitForSecondsRealtime(8f);

            // volta
            PinguimVolta();
            yield return Until(() => members.Where(x => x).All(x => x.ModeName == "Wander"), 40f);
            int back = members.Count(x => x && x.ModeName == "Wander");
            Ok(back >= members.Count(x => x) - 1, $"bando voltou para a praia ({back}/{members.Count(x => x)})");
        }

        private static void PinguimVolta()
        {
            foreach (var x in PenguinLife.All) if (x) x.DevReturnNow();
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    }
}
