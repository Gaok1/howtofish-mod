using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed partial class BossFx
    {
        private IEnumerator CrossFoam(Creature boss, float wind)
        {
            yield return new WaitForSeconds(wind * .55f);
            if (!boss || boss.IsDead || !boss.Rig || BossManager.IsImmortal) yield break;
            ModSounds.PlayAt("megalodon_rosnado", Mouth(boss), 1.1f, AudioDistance.Long);
            Vfx.Trail(boss.Rig.transform, MegalodonBody.JawCenter, 1.35f, .18f, 1.5f, Vfx.Mint, true);
            for (float t = 0; t < 1.35f && boss && !boss.IsDead && !BossManager.IsImmortal; t += .09f)
            {
                Vfx.Burst(Mouth(boss), Vfx.Mint, 6, 2f, 8f, .16f, .35f, .17f, 2f, true);
                yield return new WaitForSeconds(.09f);
            }
        }

        private IEnumerator TailWake(Creature boss, float wind)
        {
            var tail = boss.GetComponentsInChildren<CapsuleCollider>()
                .FirstOrDefault(c => !c.isTrigger && c.name == "Bone.001");
            if (!tail) yield break;
            yield return new WaitForSeconds(wind * .48f);
            if (!tail || !boss || boss.IsDead || BossManager.IsImmortal) yield break;
            var tip = tail.transform.TransformPoint(tail.center);
            Vfx.Flash(tip, Vfx.Mint, 7f, wind * .52f, 3f);
            Vfx.Trail(tail.transform, tail.center, 2.1f, .18f, wind * .52f + 1f, Vfx.Mint, true);
            yield return new WaitForSeconds(wind * .52f);
            if (!tail || !boss || boss.IsDead || BossManager.IsImmortal) yield break;
            ModSounds.PlayAt("megalodon_investida", tail.transform.TransformPoint(tail.center), 1.3f, AudioDistance.Long);
        }

        private IEnumerator ChargeFangs(Creature boss, float wind)
        {
            for (float t = 0; t < wind && boss && !boss.IsDead && !BossManager.IsImmortal; t += .1f)
            {
                var mouth = Mouth(boss);
                Vfx.Burst(mouth, Vfx.Mint, 8, 1f, 5f, .1f, .28f, .24f, -3f, true);
                if (t == 0f) Vfx.Flash(mouth, Vfx.Mint, 9f, wind, 3f);
                yield return new WaitForSeconds(.1f);
            }
        }

        private IEnumerator FlyingFang(Creature boss, Vector3 origin, Vector3 ray)
        {
            var tooth = Vfx.MeshObject("Dente espectral", out var mesh);
            var points = new List<Vector3> {
                new Vector3(0, -.27f, 1.12f), new Vector3(-.46f, 0, -.55f),
                new Vector3(.46f, 0, -.55f), new Vector3(0, .52f, -.6f), new Vector3(0, -.4f, -.6f)
            };
            var faces = new List<int> { 0, 1, 4, 0, 4, 2, 0, 2, 3, 0, 3, 1, 1, 3, 2, 1, 2, 4 };
            Vfx.Fill(mesh, points, points.Select(v => v.normalized).ToList(), faces, Vfx.Mint, true);
            tooth.transform.position = origin;
            tooth.transform.rotation = Quaternion.LookRotation(ray);
            Vfx.Trail(tooth.transform, Vector3.zero, .63f, .15f, MegalodonBrain.FangLife, Vfx.Mint, true);
            for (float t = 0; t < MegalodonBrain.FangLife && tooth && boss && !boss.IsDead && !BossManager.IsImmortal; t += Time.deltaTime)
            {
                tooth.transform.position = origin + ray * (t * MegalodonBrain.FangSpeed);
                yield return null;
            }
            if (tooth) Destroy(tooth);
            if (mesh) Destroy(mesh);
        }
    }
}
