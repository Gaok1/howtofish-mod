using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    internal sealed partial class DevBridge
    {
        private IEnumerator Acerto(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_acerto": return QaAcerto();
                default: return null;
            }
        }

        /// <summary>
        /// Área de acerto da Jamanta (JamantaBody): com as asas batendo, a pele (calculada como na GPU: osso x bindpose
        /// x peso) fica dentro das caixas novas, o tiro só encontra essas caixas e nada sobra muito acima da pele.
        /// </summary>
        private IEnumerator QaAcerto()
        {
            Log("[qa] área de acerto da jamanta");
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return QaSummon("jamanta");
            var boss = _qaBoss;
            Ok(boss, "jamanta apareceu pela isca");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(3f); // chegada; depois nada batendo as asas
            var hb = boss.GetComponent<JamantaHitbox>();
            Ok(hb && hb.Colliders.Count > 150, $"caixas de acerto montadas ({(hb ? hb.Colliders.Count : 0)})");
            var smr = boss.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.bones != null && r.bones.Length >= 3);
            if (!hb || !smr) yield break;

            var mine = new HashSet<Collider>(hb.Colliders);
            var world = R.Get<Collider[]>(typeof(Item), boss, "_worldColliders");
            var solid = world.Where(c => c && !c.isTrigger && !mine.Contains(c)).ToArray();
            Ok(solid.Length == 9 && solid.All(c => c.gameObject.layer == 0), $"as {solid.Length} caixas da física estão em Default");
            Ok(hb.Colliders.All(c => (GameInfo.ProjectileHitLayer.value & (1 << c.gameObject.layer)) != 0 && c.excludeLayers.value == ~0),
                "caixas novas na camada do tiro e sem contato");
            Log($"  centro de massa {boss.Rig.centerOfMass}, inércia {boss.Rig.inertiaTensor}");

            var mesh = smr.sharedMesh;
            var v = mesh.vertices;
            var n = mesh.normals;
            var bw = mesh.boneWeights;
            var bind = mesh.bindposes;
            var bones = smr.bones;
            var picks = Enumerable.Range(0, v.Length).Where(i => i % 29 == 0).ToArray();
            var hinges = bones.Skip(1).Select(b => b ? b.GetComponent<HingeJoint>() : null).Where(h => h).ToArray();
            var buf = new Collider[32];
            int mask = GameInfo.ProjectileHitLayer;
            int total = 0, near = 0, close = 0, above = 0, aboveHits = 0;
            float lo = 999f, hi = -999f;

            bool Hits(Vector3 p, float r)
            {
                int k = Physics.OverlapSphereNonAlloc(p, r, buf, mask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < k; i++) if (mine.Contains(buf[i])) return true;
                return false;
            }

            for (int f = 0; f < 40 && boss && !boss.IsDead; f++)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                yield return new WaitForFixedUpdate();
                hb.Sync();
                var m = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) m[b] = bones[b].localToWorldMatrix * bind[b];
                foreach (var h in hinges) { lo = Mathf.Min(lo, h.angle); hi = Mathf.Max(hi, h.angle); }
                foreach (int i in picks)
                {
                    var w = bw[i];
                    var M = Blend(m, w);
                    var p = M.MultiplyPoint3x4(v[i]);
                    total++;
                    if (Hits(p, 0.06f)) near++;
                    if (Hits(p, 0.12f)) close++;
                    // 25 cm para fora da pele: ali já é água
                    var nn = M.MultiplyVector(n[i]).normalized;
                    above++;
                    if (Hits(p + nn * 0.25f, 0.01f)) aboveHits++;
                }
            }
            float cov = 100f * near / Mathf.Max(1, total), cov2 = 100f * close / Mathf.Max(1, total), out25 = 100f * aboveHits / Mathf.Max(1, above);
            Log($"  pele: {cov:0.0}% a até 6 cm e {cov2:0.0}% a até 12 cm de uma caixa; {out25:0.0}% dos pontos a 25 cm da pele caem numa caixa (asa de {lo:0} a {hi:0} graus, {total} pontos)");
            Ok(hi - lo > 15f, $"asas bateram durante a medida ({lo:0} a {hi:0} graus)");
            Ok(cov >= 97f, $"pele coberta com as asas batendo ({cov:0.0}% a até 6 cm)");
            Ok(out25 <= 8f, $"caixas coladas na pele ({out25:0.0}% dos pontos a 25 cm da pele dentro de uma caixa)");

            // o tiro encontra só as caixas novas: raios de cima e de lado na direção do corpo
            int ours = 0, theirs = 0;
            var c0 = BossFx.Center(boss);
            foreach (var dir in new[] { Vector3.down, Vector3.up, boss.Rig.transform.right, -boss.Rig.transform.right, boss.Rig.transform.forward })
                for (int k = 0; k < 40; k++)
                {
                    var jitter = Vector3.ProjectOnPlane(Random.insideUnitSphere * 3f, dir);
                    foreach (var h in Physics.RaycastAll(c0 + jitter - dir * 12f, dir, 24f, mask))
                    {
                        if (mine.Contains(h.collider)) ours++;
                        else if (solid.Contains(h.collider)) theirs++;
                    }
                }
            Ok(ours > 0 && theirs == 0, $"raios de tiro: {ours} nas caixas novas, {theirs} nas da física");

            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return Kill(boss, 30f);
        }

        private static Matrix4x4 Blend(Matrix4x4[] m, BoneWeight w)
        {
            var r = new Matrix4x4();
            void Add(int b, float k)
            {
                if (k <= 0f || b < 0 || b >= m.Length) return;
                for (int i = 0; i < 16; i++) r[i] += m[b][i] * k;
            }
            Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            return r;
        }
    }
}
