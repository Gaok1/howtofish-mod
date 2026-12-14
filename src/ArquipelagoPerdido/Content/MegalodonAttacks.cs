using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed partial class MegalodonBrain
    {
        // Corte rente à superfície. A boca cruza o alvo e ainda percorre 16 m
        // antes de submergir. O dano segue a mandíbula real, inclusive na costa.
        private IEnumerator Crosscut(Player target)
        {
            State = Swim.Cross;
            Crossings++;
            float wind = _phase2 ? .82f : 1.02f;
            float speed = _phase2 ? 34f : 29f;
            var point = Intercept(target, wind + 14f / speed, 12f);
            point.y = MegalodonBody.Floor(point) + .9f;
            var dir = Flat(point - C);
            dir = dir.sqrMagnitude > .25f ? dir.normalized : _heading;
            var start = C;
            var entry = point - dir * 14f - Quaternion.LookRotation(dir) * (MegalodonBody.JawCenter - _rig.centerOfMass);
            LastWarn = point;
            _pose.Play("MordidaAviso", wind);
            BossFx.Send(_boss, BossFx.MegCross, start, new Vector3(dir.x, wind, dir.z));
            for (float e = 0; e < wind && !Gone; e += Time.fixedDeltaTime)
            {
                if (Stuck) yield break;
                float u = Mathf.Clamp01((e + Time.fixedDeltaTime) / wind);
                var path = Vector3.Lerp(start, entry, Mathf.SmoothStep(0, 1, u));
                path.y = Mathf.Lerp(start.y, entry.y, Mathf.SmoothStep(0, 1, (u - .28f) / .72f));
                Follow(path, 35f);
                Aim(dir, 6f * Mathf.Sin(u * Mathf.PI), _orbit * 16f * u, 11f);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            _heading = dir;
            _turn = 0f;
            _pose.Play("Mordida");
            var last = BossFx.Mouth(_boss);
            var hit = new HashSet<Player>();
            for (float e = 0; e < 32f / speed && !Gone; e += Time.fixedDeltaTime)
            {
                if (Stuck) yield break;
                var mouth = BossFx.Mouth(_boss);
                foreach (var p in Alive())
                {
                    if (!p || !p.Transform || hit.Contains(p)) continue;
                    if (!MegalodonBody.Bites(last, mouth, _rig.rotation, p.Transform.position + Vector3.up * .9f)) continue;
                    hit.Add(p);
                    CrossingHits++;
                    Hit(p, 43, 3, dir * 12f + Vector3.up * 4f);
                }
                last = mouth;
                float s = e * speed;
                var v = dir * speed;
                v.y = Dive(entry.y - 5f * Mathf.SmoothStep(0, 1, (s - 23f) / 9f), 8f, 16f);
                _rig.linearVelocity = v;
                Aim(dir, s < 23f ? 0f : -22f, _orbit * 16f, 11f);
                yield return new WaitForFixedUpdate();
            }
            _recoverUntil = Time.time + (hit.Count == 0 ? 1.7f : .8f);
        }

        // Mostra o flanco e arma a cauda. O jogador pode entrar por baixo da
        // cabeça ou recuar. Só a cápsula da cauda articulada conta no giro.
        private IEnumerator TailSweep(Player target)
        {
            var tail = _boss.GetComponentsInChildren<CapsuleCollider>()
                .FirstOrDefault(c => !c.isTrigger && c.name == "Bone.001");
            if (!tail) yield break;
            State = Swim.Tail;
            Sweeps++;
            _pose.Stop();
            float wind = _phase2 ? .94f : 1.18f;
            float side = _orbit;
            var near = target.Transform.position;
            var back = Flat(near - C);
            back = back.sqrMagnitude > .25f ? back.normalized : -_heading;
            var start = C;
            var pivot = near - back * 10f;
            pivot.y = MegalodonBody.Floor(near) + .55f;
            _turn = 0f;
            BossFx.Send(_boss, BossFx.MegTail, C, new Vector3(0, wind, 0));
            var hit = new HashSet<Player>();
            for (float e = 0; e < wind + 1.02f && !Gone; e += Time.fixedDeltaTime)
            {
                if (Stuck || !tail) yield break;
                float swing = Mathf.SmoothStep(0, 1, (e - wind) / .83f);
                float u = Mathf.SmoothStep(0, 1, e / wind);
                _heading = Quaternion.AngleAxis(side * Mathf.Lerp(-68f, 78f, swing), Vector3.up) * -back;
                _pose.Drive(.7f, 3f, side * Mathf.Lerp(20f, -22f, swing), 0f);
                Aim(_heading, -5f * (1f - swing), side * Mathf.Lerp(25f, -15f, swing), 14f);
                Follow(Vector3.Lerp(start, pivot, u), 23f);
                if (e >= wind)
                {
                    foreach (var p in Alive())
                    {
                        if (!p || !p.Transform || hit.Contains(p)) continue;
                        var chest = p.Transform.position + Vector3.up * .9f;
                        if ((tail.ClosestPoint(chest) - chest).sqrMagnitude > 1.15f * 1.15f) continue;
                        hit.Add(p);
                        SweepHits++;
                        var shove = Vector3.Cross(Vector3.up, Flat(chest - C).normalized) * side;
                        Hit(p, 38, 1, shove * 16f + Vector3.up * 5f);
                    }
                }
                yield return new WaitForFixedUpdate();
            }
            _recoverUntil = Time.time + 1.65f;
        }

        // Um leque por evento. Servidor e clientes calculam as mesmas trajetórias
        // a partir da origem e da direção travadas quando a mandíbula fecha.
        internal const float FangSpeed = 21f, FangLife = 2.05f;
        internal static Vector3 FangDirection(Vector3 axis, int index)
            => Quaternion.AngleAxis(index * 13f, Vector3.up) * axis;

        private IEnumerator FangVolley(Player target)
        {
            State = Swim.Fangs;
            Volleys++;
            float wind = _phase2 ? .92f : 1.22f;
            _pose.Play("Rugido", wind * 1.8f);
            BossFx.Send(_boss, BossFx.MegInhale, C, new Vector3(0, wind, 0));
            var aim = target.Transform.position;
            for (float e = 0f; e < wind && !Gone; e += Time.fixedDeltaTime)
            {
                if (Stuck) yield break;
                if (e < wind - .24f && target && target.Transform && !target.Dying.IsDead)
                    aim = Intercept(target, .65f, 5f);
                var dir = Flat(aim - C);
                if (dir.sqrMagnitude > 1f) _heading = dir.normalized;
                var v = -_heading * 2f;
                v.y = Dive(MegalodonBody.Floor(C) + .9f, 5f, 10f);
                _rig.linearVelocity = v;
                Aim(_heading, 20f - 9f * e / wind, 0f, 10f);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            var origin = BossFx.Mouth(_boss);
            var axis = (aim + Vector3.up * .9f - origin).normalized;
            int half = _phase2 ? 3 : 2;
            BossFx.Send(_boss, BossFx.MegFangs, origin, axis * half);
            var hit = new HashSet<Player>();
            var rays = new Vector3[2 * half + 1];
            for (int i = -half; i <= half; i++) rays[i + half] = FangDirection(axis, i);
            _pose.Stop();
            for (float e = 0f; e < FangLife && !Gone; e += Time.fixedDeltaTime)
            {
                float dist = e * FangSpeed;
                foreach (var p in Alive())
                {
                    if (!p || !p.Transform || hit.Contains(p)) continue;
                    var rel = p.Transform.position + Vector3.up * .9f - origin;
                    foreach (var ray in rays)
                    {
                        float along = Mathf.Clamp(Vector3.Dot(rel, ray), dist, dist + Time.fixedDeltaTime * FangSpeed);
                        if ((rel - ray * along).sqrMagnitude > 1.04f * 1.04f) continue;
                        hit.Add(p);
                        FangHits++;
                        Hit(p, 32, 3, ray * 7f + Vector3.up * 2f);
                        break;
                    }
                }
                if (!Stuck)
                {
                    var v = _heading * (e < .4f ? -5f : 5f);
                    v.y = Dive(MegalodonBody.Floor(C) - Mathf.Lerp(0f, OrbitDepth, e / FangLife));
                    _rig.linearVelocity = v;
                    Aim(_heading, 0f, 0f, 7f);
                }
                yield return new WaitForFixedUpdate();
            }
        }
    }
}
