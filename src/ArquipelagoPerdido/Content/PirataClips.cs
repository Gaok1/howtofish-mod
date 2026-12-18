using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Clipes do pirata crupie (assets/anims/npc_pirata_21.anim.json, do Astra). Nao sao por osso: dao os punhos, o
    /// ponto para onde ele olha e a inclinacao/giro do tronco no espaco da MESA (Unity, metros), e o IK do NPC resolve
    /// os bracos (NpcLife.Act). Eventos ("pega", "solta", "vira", "recolhe", "pega_fichas", "solta_fichas",
    /// "puxa_fichas", "maco_mao", "maco_junta", "maco_sapato", "som:&lt;acao&gt;") disparam as cartas e fichas.
    /// Sem o arquivo (ou sem um clipe), um clipe simples e montado aqui a partir dos marcadores da mesa.
    /// </summary>
    internal sealed class PirataClips
    {
        internal sealed class Track
        {
            public float[] T;
            public Vector3[] V;

            internal Vector3 At(float t)
            {
                if (T.Length == 0) return Vector3.zero;
                if (t <= T[0]) return V[0];
                for (int i = 1; i < T.Length; i++)
                    if (t <= T[i])
                    {
                        float k = (t - T[i - 1]) / Mathf.Max(1e-4f, T[i] - T[i - 1]);
                        return Vector3.LerpUnclamped(V[i - 1], V[i], k);
                    }
                return V[V.Length - 1];
            }

            internal static Track Of(params (float t, Vector3 v)[] keys) =>
                new Track { T = keys.Select(k => k.t).ToArray(), V = keys.Select(k => k.v).ToArray() };
        }

        internal sealed class Clip
        {
            public string Name;
            public float Length = 1f;
            public bool Loop, FromFile;
            public Track HandR, HandL, Look, Body; // Body: (inclina, gira, 0)
            public readonly List<(float t, string name)> Events = new List<(float, string)>();
            public bool HasSounds => Events.Any(e => e.name.StartsWith("som:", StringComparison.Ordinal));
            public float EventAt(string name, float fallback)
            {
                foreach (var e in Events) if (e.name == name) return e.t;
                return fallback;
            }
            public bool Has(string name) => Events.Any(e => e.name == name);
        }

        internal struct Pose
        {
            public Vector3 HandR, HandL, Look;
            public float Lean, Turn;
            public bool HasR, HasL, HasLook;
        }

        internal Pose Ready;
        internal readonly Dictionary<string, Clip> Clips = new Dictionary<string, Clip>();
        internal bool FromFile;

        private static PirataClips file;
        private static bool fileTried;

        /// <summary>O arquivo do Astra (uma vez); nulo se nao existir ou nao der para ler.</summary>
        internal static PirataClips File
        {
            get
            {
                if (fileTried) return file;
                fileTried = true;
                try
                {
                    var path = Path.Combine(Plugin.Dir, "anims", "npc_pirata_21.anim.json");
                    if (!System.IO.File.Exists(path)) { Plugin.L.LogWarning("[21] npc_pirata_21.anim.json ausente: o pirata usa clipes simples"); return null; }
                    file = Parse(JObject.Parse(System.IO.File.ReadAllText(path)));
                    Plugin.L.LogInfo($"[21] clipes do pirata: {string.Join(", ", file.Clips.Values.Select(c => $"{c.Name} {c.Length:0.00}s"))}");
                }
                catch (Exception e) { Plugin.L.LogWarning("[21] clipes do pirata: " + e.Message); file = null; }
                return file;
            }
        }

        internal static float Length(string clip, float fallback) =>
            File != null && File.Clips.TryGetValue(clip, out var c) ? c.Length : fallback;

        private static Vector3 V3(JToken a) => new Vector3((float)a[0], (float)a[1], (float)a[2]);

        private static Track Read(JToken arr, bool two = false)
        {
            if (!(arr is JArray a) || a.Count == 0) return null;
            var t = new List<float>();
            var v = new List<Vector3>();
            foreach (var k in a)
            {
                t.Add((float)k[0]);
                v.Add(two ? new Vector3((float)k[1], (float)k[2], 0) : new Vector3((float)k[1], (float)k[2], (float)k[3]));
            }
            return new Track { T = t.ToArray(), V = v.ToArray() };
        }

        private static PirataClips Parse(JObject j)
        {
            var c = new PirataClips { FromFile = true };
            if (j["pronto"] is JObject r)
            {
                if (r["mao_d"] != null) { c.Ready.HandR = V3(r["mao_d"]); c.Ready.HasR = true; }
                if (r["mao_e"] != null) { c.Ready.HandL = V3(r["mao_e"]); c.Ready.HasL = true; }
                if (r["olhar"] != null) { c.Ready.Look = V3(r["olhar"]); c.Ready.HasLook = true; }
                if (r["tronco"] is JArray tr && tr.Count >= 2) { c.Ready.Lean = (float)tr[0]; c.Ready.Turn = (float)tr[1]; }
            }
            if (j["clips"] is JObject clips)
                foreach (var kv in clips)
                {
                    var o = kv.Value as JObject;
                    if (o == null) continue;
                    var clip = new Clip
                    {
                        Name = kv.Key, FromFile = true,
                        Length = o["length"] != null ? (float)o["length"] : 1f,
                        Loop = o["loop"] != null && (bool)o["loop"],
                        HandR = Read(o["mao_d"]), HandL = Read(o["mao_e"]), Look = Read(o["olhar"]), Body = Read(o["tronco"], true),
                    };
                    if (o["eventos"] is JArray ev)
                        foreach (var e in ev)
                            if (e is JArray ea && ea.Count >= 2) clip.Events.Add(((float)ea[0], (string)ea[1]));
                    clip.Events.Sort((a, b) => a.t.CompareTo(b.t));
                    c.Clips[clip.Name] = clip;
                }
            return c;
        }

        internal static Pose Sample(Clip clip, float t, Pose ready)
        {
            var p = ready;
            if (clip.HandR != null) { p.HandR = clip.HandR.At(t); p.HasR = true; }
            if (clip.HandL != null) { p.HandL = clip.HandL.At(t); p.HasL = true; }
            if (clip.Look != null) { p.Look = clip.Look.At(t); p.HasLook = true; }
            if (clip.Body != null) { var b = clip.Body.At(t); p.Lean = b.x; p.Turn = b.y; }
            return p;
        }

        internal static Pose Lerp(Pose a, Pose b, float k)
        {
            return new Pose
            {
                HandR = Vector3.Lerp(a.HasR ? a.HandR : b.HandR, b.HasR ? b.HandR : a.HandR, k),
                HandL = Vector3.Lerp(a.HasL ? a.HandL : b.HandL, b.HasL ? b.HandL : a.HandL, k),
                Look = Vector3.Lerp(a.HasLook ? a.Look : b.Look, b.HasLook ? b.Look : a.Look, k),
                Lean = Mathf.Lerp(a.Lean, b.Lean, k),
                Turn = Mathf.Lerp(a.Turn, b.Turn, k),
                HasR = a.HasR || b.HasR, HasL = a.HasL || b.HasL, HasLook = a.HasLook || b.HasLook,
            };
        }

        // ------------------------------------------------------------------ clipes simples (sem o arquivo)

        /// <summary>Clipes feitos aqui com os pontos da mesa (espaco da mesa): servem de reserva para qualquer clipe que faltar.</summary>
        internal static PirataClips Synthetic(BlackjackTable.Layout L)
        {
            var c = new PirataClips();
            float felt = L.Felt;
            var shoulderR = L.Pirate + new Vector3(.125f, 1.25f, .10f);
            var shoulderL = L.Pirate + new Vector3(-.125f, 1.25f, .10f);
            Vector3 Reach(Vector3 target, Vector3 shoulder)
            {
                var d = target - shoulder;
                return d.magnitude > .58f ? shoulder + d.normalized * .58f : target;
            }
            var restR = new Vector3(L.Pirate.x + .20f, felt + .05f, L.Edge + .02f);
            var restL = new Vector3(L.Pirate.x - .20f, felt + .05f, L.Edge + .02f);
            var look = new Vector3(0, felt, L.Camera.z);
            c.Ready = new Pose { HandR = restR, HandL = restL, Look = look, Lean = 6f, HasR = true, HasL = true, HasLook = true };
            var up = Vector3.up;
            Clip Make(string name, float len, Track r, Track l, Track lk, Track body, params (float, string)[] ev)
            {
                var clip = new Clip { Name = name, Length = len, HandR = r, HandL = l, Look = lk, Body = body };
                clip.Events.AddRange(ev);
                return c.Clips[name] = clip;
            }
            Track Still(Vector3 v) => Track.Of((0f, v));
            Track Lean(float len, float peak) => Track.Of((0f, new Vector3(6, 0)), (len * .45f, new Vector3(peak, 0)), (len, new Vector3(6, 0)));
            var shoe = L.ShoeMouth + up * .03f;
            for (int i = 0; i < Blackjack.Seats; i++)
            {
                var lane = L.Dealer[i];
                var release = Reach(Vector3.Lerp(shoe, lane, .65f) + up * .04f, shoulderR);
                Make("Dar_" + i, .7f,
                    Track.Of((0f, restR), (.18f, Reach(shoe, shoulderR)), (.26f, Reach(shoe + up * .02f, shoulderR)), (.46f, release), (.7f, restR)),
                    Still(restL), Track.Of((0f, look), (.2f, L.ShoeMouth), (.5f, lane), (.7f, look)), Lean(.7f, 16f),
                    (.22f, "pega"), (.46f, "solta"));
                var hole = BlackjackTable.SlotLocal(L, i, true, 1).pos;
                var hand = i == 2 ? shoulderL : shoulderR;
                var flipAt = Reach(hole + up * .05f, hand);
                Make("Virar_" + i, .9f,
                    i == 2 ? Still(restR) : Track.Of((0f, restR), (.35f, flipAt), (.6f, flipAt + up * .03f), (.9f, restR)),
                    i == 2 ? Track.Of((0f, restL), (.35f, flipAt), (.6f, flipAt + up * .03f), (.9f, restL)) : Still(restL),
                    Track.Of((0f, look), (.3f, hole), (.9f, look)), Lean(.9f, 18f), (.45f, "vira"));
                var sweep = Reach(L.Cards[i] + up * .04f, shoulderR);
                var sweepL = Reach(L.Cards[i] + up * .04f, shoulderL);
                Make("Recolher_" + i, 1.1f,
                    Track.Of((0f, restR), (.4f, sweep), (.62f, Reach(lane + up * .03f, shoulderR)), (.85f, Reach(L.Discard + up * .06f, shoulderR)), (1.1f, restR)),
                    Track.Of((0f, restL), (.4f, sweepL), (.62f, Reach(lane + up * .03f, shoulderL)), (1.1f, restL)),
                    Track.Of((0f, look), (.3f, L.Cards[i]), (.8f, L.Discard), (1.1f, look)), Lean(1.1f, 20f), (.6f, "recolhe"));
                var tray = Reach(L.Tray + up * .03f, shoulderR);
                var bet = Reach(L.Bet[i] + up * .04f, shoulderR);
                Make("Pagar_" + i, 1.1f,
                    Track.Of((0f, restR), (.3f, tray), (.72f, bet), (1.1f, restR)), Still(restL),
                    Track.Of((0f, look), (.25f, L.Tray), (.7f, L.Bet[i]), (1.1f, look)), Lean(1.1f, 20f), (.32f, "pega_fichas"), (.74f, "solta_fichas"));
                Make("Cobrar_" + i, 1f,
                    Track.Of((0f, restR), (.45f, bet), (.75f, tray), (1f, restR)), Still(restL),
                    Track.Of((0f, look), (.4f, L.Bet[i]), (.75f, L.Tray), (1f, look)), Lean(1f, 20f), (.5f, "puxa_fichas"));
            }
            var mid = new Vector3(L.Pirate.x, felt + .12f, L.Edge + .05f);
            Make("Embaralhar", 2.6f,
                Track.Of((0f, restR), (.3f, mid + new Vector3(.12f, 0, 0)), (.9f, mid + new Vector3(.08f, .02f, 0)), (1.2f, mid + new Vector3(.12f, .05f, 0)), (1.5f, mid + new Vector3(.08f, .02f, 0)),
                    (1.9f, mid + new Vector3(.03f, 0, 0)), (2.2f, Reach(shoe, shoulderR)), (2.6f, restR)),
                Track.Of((0f, restL), (.3f, mid - new Vector3(.12f, 0, 0)), (.9f, mid - new Vector3(.08f, -.02f, 0)), (1.2f, mid - new Vector3(.12f, -.05f, 0)), (1.5f, mid - new Vector3(.08f, -.02f, 0)),
                    (1.9f, mid - new Vector3(.03f, 0, 0)), (2.6f, restL)),
                Still(mid - up * .1f), Lean(2.6f, 12f), (.3f, "maco_mao"), (1.9f, "maco_junta"), (2.25f, "maco_sapato"));
            Track Hands(Vector3 a, Vector3 b, float len) => Track.Of((0f, a), (len * .3f, b), (len * .7f, b), (len, a));
            Make("Saudar", 1.8f, Hands(restR, restR + new Vector3(.15f, .35f, -.05f), 1.8f), Hands(restL, restL + new Vector3(-.15f, .35f, -.05f), 1.8f), Still(look + up * .8f), Lean(1.8f, -4f));
            Make("Rir", 2f, Hands(restR, restR + new Vector3(-.05f, .12f, -.12f), 2f), Hands(restL, restL + new Vector3(.05f, .12f, -.12f), 2f), Still(look + up * 1.2f), Track.Of((0f, new Vector3(6, 0)), (.4f, new Vector3(-8, 0)), (1f, new Vector3(10, 0)), (1.5f, new Vector3(-6, 0)), (2f, new Vector3(6, 0))));
            Make("Lamentar", 2f, Hands(restR, L.Pirate + new Vector3(.08f, 1.55f, .12f), 2f), Still(restL), Still(look), Lean(2f, 14f));
            Make("Espanto", 2f, Hands(restR, restR + new Vector3(.2f, .45f, -.1f), 2f), Hands(restL, restL + new Vector3(-.2f, .45f, -.1f), 2f), Still(look), Lean(2f, -10f));
            var wait = Make("Esperar", 3f, Track.Of((0f, restR), (.5f, restR + up * .02f), (.7f, restR), (.9f, restR + up * .02f), (1.1f, restR), (3f, restR)), Still(restL),
                Track.Of((0f, look), (1.5f, look + new Vector3(0, .5f, .6f)), (3f, look)), Lean(3f, 8f));
            wait.Loop = true;
            return c;
        }
    }
}
