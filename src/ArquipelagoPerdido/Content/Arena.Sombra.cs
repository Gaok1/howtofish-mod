using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    // A sombra da Maré na ilha: invocação, barreira que se espalha, água subindo e objetos soltos. Tudo visual e local.
    // Tem relógio próprio porque o recuo acontece depois que o servidor já encerrou o domínio.
    internal static partial class Arena
    {
        private const float Recede = 1.6f;
        private const int MaxLifted = 48, Spokes = 128, Rings = 18;
        private static readonly Vector2 Ink = Vfx.Pal(21, 6);
        private sealed class Lift
        {
            public Renderer Src;
            public Transform Copy;
            public Vector3 Pos, Axis, Up;
            public Quaternion Rot;
            public float Dist, At = -1, Spin, Melt;
            public bool Hidden, Reformed;
            public Transform Shell;
            public Transform[] Echoes;
            public List<(float t, Vector3 p, Quaternion q)> Trail;
        }
        private static readonly List<Lift> lifts = new List<Lift>();
        private static readonly Dictionary<int,Vector3> lastSeen = new Dictionary<int,Vector3>();
        private static GameObject shade, invoke, shock, flood, drops;
        private static Mesh stain, rim;
        private static int shadeSerial = -1, shadeFailed = -1, grid;
        private static float shadeBorn, shadeReach, recedeFrom = -1, step, darkK, darkFrom;
        private static Vector3 shadeAt;
        private static float[] heights;
        private static bool darkSaved;
        private static Light[] suns = new Light[0];
        private static float[] sun0 = new float[0];

        internal static bool SombraAlive => shade;
        /// <summary>QA: a sombra continua desenhada mesmo com o jogador já no convés, para fotografar de fora.</summary>
        internal static bool DevShowShade;
        internal static int SombraLifted => lifts.Count(l => l.Copy);
        /// <summary>QA: a coluna da invocação está desenhada em volta da câmera local.</summary>
        internal static string LightInfo
        {
            get
            {
                var col = invoke ? invoke.transform.Find("01_Coluna") : null;
                var r = col ? col.GetComponent<Renderer>() : null;
                return r ? $"ativo={r.gameObject.activeInHierarchy} visível={r.isVisible} caixa={r.bounds} câmera={Player.LocalPlayer.Camera.Cam.transform.position}" : "sem coluna";
            }
        }
        internal static bool LightOnEye
        {
            get
            {
                var col = invoke ? invoke.transform.Find("01_Coluna") : null;
                var r = col ? col.GetComponent<Renderer>() : null;
                return r && r.gameObject.activeInHierarchy && r.bounds.Contains(Player.LocalPlayer.Camera.Cam.transform.position);
            }
        }

        /// <summary>QA: encerra tudo da arena neste cliente, como ao sair da sala.</summary>
        internal static void DevClearAll() { Seen.Phase = Phase.None; ClearRing(); ClearSombra(); ResetFlash(); ClearSpell(); }
        internal static IEnumerable<Renderer> DevLiftedSources => lifts.Where(l => l.Copy).Select(l => l.Src);
        internal static IEnumerable<Renderer> DevCandidates => lifts.Select(l => l.Src);
        internal static int DevRoofCells = -1, SombraBegins;
        internal static bool DevBreakSombra;
        internal static float SombraRadius;

        /// <summary>QA: o servidor encerra o domínio sem ruptura (o caminho da devolução e da troca de ilha).</summary>
        internal static void DevEndAbrupt() => EndDomain();

        /// <summary>Quem está a menos que isto do criador é engolido junto com quem está a esta distância.</summary>
        private static float SwallowAt(float dist) => Mathf.Max(dist, 14f);

        private static void SombraTick()
        {
            var me = Player.LocalPlayer;
            if (IslandManager.IsLoading || !me) { if (shade) ClearSombra(); return; }
            if (Seen.Phase == Phase.Opening && shadeSerial != Seen.Serial && shadeFailed != Seen.Serial)
            {
                shadeFailed = Seen.Serial; // uma tentativa por domínio: se a montagem falhar, não repete a cada quadro
                BeginSombra();
                shadeFailed = -1;
            }
            if (!shade) { Dark(0); return; }
            float now = Time.time;
            if (recedeFrom < 0 && (!Inside(Seen.Phase) || Seen.Serial != shadeSerial)) { recedeFrom = now; darkFrom = darkK; }
            // no recuo a sombra para onde estava e volta dali
            float age = (recedeFrom < 0 ? now : recedeFrom) - shadeBorn;
            float back = recedeFrom < 0 ? 0 : Mathf.Clamp01((now - recedeFrom) / Recede);
            if (back >= 1) { ClearSombra(); return; }
            bool away = (me.Transform.position - Seen.Center).sqrMagnitude < 150 * 150 && Inside(Seen.Phase);
            shade.SetActive(!away || DevShowShade);
            FeiticoCues(age);
            Dark(away && !DevShowShade ? 0 : recedeFrom >= 0 ? darkFrom * (1 - Mathf.SmoothStep(0, 1, back)) : Mathf.SmoothStep(0, 1, (now - shadeBorn) / .65f));
            if (away && !DevShowShade) return;
            float grow = Mathf.SmoothStep(0, 1, back);
            float r = FrontRadius(Mathf.Min(age, OpenTime), shadeReach) * (1 - grow);
            SombraRadius = r;
            Invocation(age, back);
            Barrier(r, age);
            FeiticoIsland(age, r, back);
            float rise = Mathf.SmoothStep(0, 1, (age - .7f) / 1.8f) * (1 - grow);
            flood.SetActive(r > .5f);
            flood.transform.position = shadeAt + Vector3.up * Mathf.Lerp(-1.6f, .45f, rise);
            flood.transform.localScale = new Vector3(r * .96f, 1, r * .96f);
            drops.transform.localPosition = Vector3.up * Mathf.Lerp(-6, 20, Mathf.Clamp01(age / 2.6f) * Mathf.Clamp01(age / 2.6f));
            drops.transform.localScale = new Vector3(shadeReach / 24, 1, shadeReach / 24);
            drops.SetActive(recedeFrom < 0);
            Lifts(r, now, back);
            Vanish();
        }

        private static void BeginSombra()
        {
            SombraBegins++;
            ClearSombra();
            if (DevBreakSombra) throw new InvalidOperationException("QA: sombra quebrada de propósito");
            var me = Player.LocalPlayer;
            shadeSerial = Seen.Serial; shadeAt = Seen.Origin; shadeReach = Mathf.Max(Seen.Reach, 30);
            shadeBorn = Time.time - Mathf.Clamp(OpenTime - (Seen.EndsAt - Time.time), 0, OpenTime);
            recedeFrom = -1;
            shade = new GameObject("Sombra da Maré");
            shade.transform.position = shadeAt;
            Heights();
            var ink = Vfx.MeshObject("Mancha", out stain); ink.transform.SetParent(shade.transform, false);
            var glow = Vfx.MeshObject("Orla", out rim); glow.transform.SetParent(shade.transform, false);
            invoke = new GameObject("Invocação");
            invoke.transform.SetParent(shade.transform, false);
            var light = new GameObject("Luz").AddComponent<Light>();
            light.transform.SetParent(invoke.transform, false); light.transform.localPosition = Vector3.up * 3;
            light.type = LightType.Point; light.color = new Color(.55f, 1, 1); light.range = 38; light.shadows = LightShadows.None;
            shock = EnergyModel("fx_mare_choque", shade.transform, shadeMats, new Color(.6f, .95f, 1, .4f));
            flood = Model("fx_mare_cheia", shade.transform);
            drops = EnergyModel("fx_mare_gotas", shade.transform, shadeMats, new Color(.55f, 1, 1, .5f));
            BeginFeitico();
            Gather(me);
            Vfx.Flash(shadeAt + Vector3.up * 2.5f, Vfx.Cyan, 26, .43f, 1.3f);
            lastSeen.Clear();
            Plugin.L.LogInfo($"[arena] sombra {shadeSerial}: alcance {shadeReach:0} m, {lifts.Count} objetos soltos, grade {grid}x{grid}");
        }

        private static void ClearSombra()
        {
            foreach (var l in lifts)
            {
                if (l.Src && l.Hidden) l.Src.enabled = true;
                if (l.Copy) Object.Destroy(l.Copy.gameObject);
            }
            lifts.Clear();
            ClearFeiticoShade();
            if (stain) Object.Destroy(stain);
            if (rim) Object.Destroy(rim);
            stain = rim = null;
            if (shade) Object.Destroy(shade);
            shade = null; shadeSerial = -1; recedeFrom = -1; heights = null;
            Dark(0);
        }

        // ------------------------------------------------------------------ chão

        private static void Heights()
        {
            float span = shadeReach * 1.2f + 6;
            step = Mathf.Max(2, span * 2 / 140);
            grid = Mathf.CeilToInt(span * 2 / step) + 1;
            heights = new float[grid * grid];
            var hits = new RaycastHit[24];
            float sea = Water(shadeAt), top = shadeAt.y + 90;
            DevRoofCells = 0;
            for (int z = 0; z < grid; z++)
            for (int x = 0; x < grid; x++)
            {
                var at = new Vector3(shadeAt.x - span + x * step, top, shadeAt.z - span + z * step);
                // o ponto mais baixo: telhados e copas não levantam a mancha
                float low = float.MaxValue;
                int n = Physics.RaycastNonAlloc(at, Vector3.down, hits, 200, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) low = Mathf.Min(low, hits[i].point.y);
                if (n == hits.Length)
                    foreach (var h in Physics.RaycastAll(at, Vector3.down, 200, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                        low = Mathf.Min(low, h.point.y);
                heights[z * grid + x] = low < float.MaxValue ? Mathf.Max(low, sea) : sea;
                if (low < float.MaxValue && heights[z * grid + x] > Mathf.Max(low, sea) + .5f) DevRoofCells++;
            }
        }

        private static float Ground(float x, float z)
        {
            float span = (grid - 1) * step * .5f;
            float gx = Mathf.Clamp((x + span) / step, 0, grid - 1.001f), gz = Mathf.Clamp((z + span) / step, 0, grid - 1.001f);
            int ix = (int)gx, iz = (int)gz;
            float fx = gx - ix, fz = gz - iz;
            float a = Mathf.Lerp(heights[iz * grid + ix], heights[iz * grid + ix + 1], fx);
            float b = Mathf.Lerp(heights[(iz + 1) * grid + ix], heights[(iz + 1) * grid + ix + 1], fx);
            return Mathf.Lerp(a, b, fz) - shadeAt.y;
        }

        private static readonly List<Vector3> sv = new List<Vector3>(), sn = new List<Vector3>(), rv = new List<Vector3>(), rn = new List<Vector3>();
        private static readonly List<int> st = new List<int>(), rt = new List<int>();

        /// <summary>Mancha de tinta no chão até a frente, com tentáculos na borda, e a orla ciano na ponta.</summary>
        private static void Barrier(float r, float age)
        {
            sv.Clear(); sn.Clear(); st.Clear(); rv.Clear(); rn.Clear(); rt.Clear();
            if (r > .2f)
            {
                for (int s = 0; s < Spokes; s++)
                {
                    float a = s * Mathf.PI * 2 / Spokes;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float edge = 1 + .07f * Mathf.Sin(9 * a + 1.3f) + .05f * Mathf.Sin(23 * a + age * 2) + .035f * Mathf.Sin(41 * a - age);
                    for (int i = 0; i <= Rings; i++)
                    {
                        float d = r * edge * Mathf.Pow(i / (float)Rings, .75f);
                        var p = dir * d;
                        p.y = Ground(p.x, p.z) + .1f + .03f * i / Rings;
                        sv.Add(p); sn.Add(Vector3.up);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        var p = dir * (r * edge * (k == 0 ? .985f : 1.012f));
                        p.y = Ground(p.x, p.z) + .16f;
                        rv.Add(p); rn.Add(Vector3.up);
                    }
                }
                if (stain.vertexCount == 0)
                for (int s = 0; s < Spokes; s++)
                {
                    int a = s * (Rings + 1), b = (s + 1) % Spokes * (Rings + 1);
                    for (int i = 0; i < Rings; i++) { st.Add(a + i); st.Add(b + i); st.Add(a + i + 1); st.Add(b + i); st.Add(b + i + 1); st.Add(a + i + 1); }
                    int c = s * 2, e = (s + 1) % Spokes * 2;
                    rt.Add(c); rt.Add(e); rt.Add(c + 1); rt.Add(e); rt.Add(e + 1); rt.Add(c + 1);
                }
            }
            // A topologia e a paleta são fixas. Atualiza só a posição no relevo.
            if (r <= .2f) { stain.Clear(); rim.Clear(); }
            else if (stain.vertexCount == 0)
            {
                Vfx.Fill(stain, sv, sn, st, Ink, false);
                Vfx.Fill(rim, rv, rn, rt, Vfx.Cyan, true);
            }
            else
            {
                stain.SetVertices(sv); rim.SetVertices(rv);
                stain.RecalculateBounds(); rim.RecalculateBounds();
            }
        }

        // ------------------------------------------------------------------ invocação

        private static void Invocation(float age, float back)
        {
            float show = Mathf.Clamp01(age / .22f) * (1 - Mathf.SmoothStep(0, 1, (age - .77f) / .45f));
            invoke.SetActive(show > .01f && back <= 0);
            float pulse = 1 + .08f * Mathf.Sin(age * 22);
            // quem está no centro fica dentro da luz por um instante; depois ela dispara para o céu e libera a vista
            bool near = Flat(Player.LocalPlayer.Camera.Cam.transform.position, shadeAt) < 3;
            float launch = near ? Mathf.SmoothStep(0, 1, (age - .12f) / .5f) * 4 : 0;
            var col = spire.T;
            if (col)
            {
                col.localScale = new Vector3(show * pulse, Mathf.Clamp01(age / .3f), show * pulse);
                col.localPosition = Vector3.up * launch;
            }
            var light = invoke.GetComponentInChildren<Light>();
            if (light) light.intensity = .9f * show * pulse;
            float k = Mathf.Clamp01((age - .05f) / .85f);
            shock.SetActive(k > 0 && k < 1 && back <= 0);
            float e = 1 - (1 - k) * (1 - k);
            shock.transform.localScale = new Vector3(e * shadeReach * 1.15f + .5f, Mathf.Lerp(1.8f, .3f, k), e * shadeReach * 1.15f + .5f);
        }

        // ------------------------------------------------------------------ objetos soltos

        private static void Gather(Player me)
        {
            float mine = Flat(me.Transform.position, shadeAt);
            float limit = Mathf.Min(shadeReach, SwallowAt(mine) + 12);
            var picked = new List<(Renderer r, float near, float dist)>();
            int level = LayerMask.NameToLayer("Level");
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || r.isPartOfStaticBatch || r.gameObject.layer == 5) continue;
                var b = r.bounds;
                float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (size > 9 || size < .25f || Mathf.Abs(b.center.y - shadeAt.y) > 40) continue;
                float dist = Flat(b.center, shadeAt);
                if (dist > limit) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || r.GetComponentInParent<NetworkObject>() || r.GetComponentInParent<Player>()) continue;
                if (r.gameObject.layer == level && r.GetComponent<Collider>()) continue; // chão em que alguém pode estar pisando
                if ((ring && r.transform.IsChildOf(ring.transform)) || r.transform.IsChildOf(shade.transform)) continue;
                picked.Add((r, Flat(b.center, me.Transform.position), dist));
            }
            int seed = shadeSerial * 7919;
            foreach (var (r, _, dist) in picked.OrderBy(x => x.near).Take(MaxLifted))
            {
                var rnd = new System.Random(seed++);
                float F() => (float)rnd.NextDouble();
                var t = r.transform;
                lifts.Add(new Lift { Src = r, Pos = t.position, Rot = t.rotation, Dist = dist,
                    Axis = new Vector3(F() - .5f, F() * .6f, F() - .5f).normalized, Spin = 5 + F() * 19,
                    Up = new Vector3((F() - .5f) * 2, 6 + F() * 7, (F() - .5f) * 2) });
            }
        }

        private static void Lifts(float r, float now, float back)
        {
            float fall = back * back;
            foreach (var l in lifts)
            {
                if (!l.Src) { if (l.Copy) Object.Destroy(l.Copy.gameObject); continue; }
                if (l.At < 0)
                {
                    if (back > 0 || r < l.Dist) continue;
                    l.At = now;
                    var go = new GameObject("Solto " + l.Src.name);
                    go.transform.SetParent(shade.transform, true);
                    go.transform.SetPositionAndRotation(l.Pos, l.Rot);
                    go.transform.localScale = l.Src.transform.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = l.Src.GetComponent<MeshFilter>().sharedMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = l.Src.sharedMaterials;
                    mr.shadowCastingMode = l.Src.shadowCastingMode;
                    l.Src.enabled = false;
                    l.Hidden = true;
                    l.Copy = go.transform;
                    Vfx.Burst(l.Pos, Vfx.Foam, 5, 2, 5, .4f, .8f, .14f, 10, false, .9f);
                    Haunt(l);
                }
                if (!l.Copy) continue;
                float u = now - l.At;
                float lift = 1 - Mathf.Exp(-u * .9f);
                var up = l.Pos + l.Up * lift + Vector3.up * (.35f * Mathf.Sin(u * 2.1f + l.Spin));
                var spin = l.Rot * Quaternion.AngleAxis(l.Spin * lift, l.Axis);
                l.Copy.SetPositionAndRotation(Vector3.Lerp(up, l.Pos, fall), Quaternion.Slerp(spin, l.Rot, fall));
                if (l.Shell) HauntTick(l, now, back);
            }
        }

        /// <summary>Quem a sombra engole some num respingo para quem ainda está na ilha.</summary>
        private static void Vanish()
        {
            foreach (var p in PlayerManager.Players)
            {
                if (!p || p == Player.LocalPlayer) continue;
                int id = p.Owner.ClientId;
                var now = p.Transform.position;
                if (lastSeen.TryGetValue(id, out var was) && (now - was).sqrMagnitude > 90 * 90 && Flat(was, shadeAt) < shadeReach + 20 && recedeFrom < 0)
                {
                    Vfx.Splash(was, 1.3f);
                    Vfx.Flash(was + Vector3.up, Vfx.Cyan, 14, .5f, 5);
                }
                lastSeen[id] = now;
            }
        }

        // ------------------------------------------------------------------ escuridão

        /// <summary>
        /// Escurece só o sol. Névoa e céu ficam com o jogo: ele troca a névoa ao mergulhar e o Cemitério guarda a sua
        /// própria linha de base, então mexer neles aqui deixava névoa errada presa depois do domínio.
        /// </summary>
        private static void Dark(float k)
        {
            darkK = k;
            if (k <= 0)
            {
                if (!darkSaved) return;
                for (int i = 0; i < suns.Length; i++) if (suns[i]) suns[i].intensity = sun0[i];
                darkSaved = false;
                return;
            }
            if (!darkSaved)
            {
                suns = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.type == LightType.Directional).ToArray();
                sun0 = suns.Select(l => l.intensity).ToArray();
                darkSaved = true;
            }
            for (int i = 0; i < suns.Length; i++) if (suns[i]) suns[i].intensity = Mathf.Lerp(sun0[i], sun0[i] * .3f, k);
        }
    }
}
