using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArquipelagoPerdido.Util;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Animacoes proprias das armas do mod (assets/anims/&lt;arma&gt;.anim.json, feitas pelo Fable).
    /// O jogo toca clipes legacy por nome (Idle/Fire/FireLast/Reload/ReloadLast/Inspect): aqui cada um e
    /// trocado por um clipe montado dos dados, na arma clonada. A logica do jogo (duracao da recarga, municao,
    /// sons em sequencia) segue valendo; os sons de cada clipe viram a sequencia de audio do jogo no mesmo ritmo.
    /// </summary>
    internal static class WeaponAnims
    {
        public static string Dir => Path.Combine(Plugin.Dir, "anims");

        /// <summary>Sequencias de audio dos clipes que o jogo nao toca pelo nome (ex.: ReloadMag do arpao), por arma.</summary>
        internal static readonly Dictionary<(string weapon, string clip), AudioSequence> ExtraSeqs = new Dictionary<(string, string), AudioSequence>();
        /// <summary>Eventos dos clipes (feed, chamber, take, mag_add...), em segundos do clipe ja escalado, por arma.</summary>
        internal static readonly Dictionary<(string weapon, string clip), List<(float t, string name)>> Events = new Dictionary<(string, string), List<(float, string)>>();

        public static void Apply(Item it, WeaponDef d)
        {
            var file = Path.Combine(Dir, d.Key + ".anim.json");
            if (!File.Exists(file)) return;
            JObject j;
            try { j = JObject.Parse(File.ReadAllText(file)); }
            catch (Exception e) { Plugin.L.LogWarning($"[anim] {d.Key}: json invalido ({e.Message})"); return; }

            var an = it.GetComponentInChildren<Animation>(true);
            var log = new List<string>();
            if (an && j["clips"] is JObject clips)
            {
                // nome repetido (o Arco tem "Bow" e "Arrow" como suporte de renderer E como osso em Rig/): vale o osso
                var boneSet = new HashSet<Transform>(it.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(r => r.bones).Where(b => b));
                var byName = new Dictionary<string, Transform>();
                foreach (var t in an.GetComponentsInChildren<Transform>(true))
                    if (!byName.TryGetValue(t.name, out var had) || (!boneSet.Contains(had) && boneSet.Contains(t))) byName[t.name] = t;

                foreach (var kv in clips)
                {
                    try
                    {
                        float ts = kv.Key == "Reload" || kv.Key == "ReloadLast" ? d.ReloadScale : 1f;
                        var c = Build(kv.Key, (JObject)kv.Value, an.transform, byName, ts, out int curves, out var missing);
                        if (!c) continue;
                        float oldLen = an[kv.Key] ? an[kv.Key].length : -1f;
                        an.AddClip(c, kv.Key);
                        log.Add($"{kv.Key} {c.length:0.00}s ({curves} curvas{(oldLen > 0 ? $", antes {oldLen:0.00}s" : "")}{(missing.Count > 0 ? ", sem osso: " + string.Join("/", missing.Take(4)) : "")})");
                        Sounds(it, d.Key, kv.Key, (JObject)kv.Value, ts);
                        if (kv.Value["events"] is JArray ev && ev.Count > 0)
                            Events[(d.Key, kv.Key)] = ev.OfType<JObject>().Select(e => ((float)e["t"] * ts, (string)e["name"])).OrderBy(e => e.Item1).ToList();
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"[anim] {d.Key}.{kv.Key}: {e.Message}"); }
                }
            }
            if (j["melee"] is JObject melee) Melee(it, d, melee, log);
            if (j["hands"] is JObject hands) Hands(it, hands, log);
            Plugin.L.LogInfo($"[anim] {d.Key}: " + (log.Count > 0 ? string.Join("; ", log) : "nada aplicado"));
        }

        private static AnimationClip Build(string name, JObject jc, Transform root, Dictionary<string, Transform> byName, float ts, out int curves, out List<string> missing)
        {
            curves = 0;
            missing = new List<string>();
            if (!(jc["bones"] is JObject bones)) return null;
            var clip = new AnimationClip { name = "Arq_" + name, legacy = true };
            bool loop = jc.Value<bool?>("loop") ?? name == "Idle";
            clip.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
            float len = (jc.Value<float?>("length") ?? 0f) * ts;

            foreach (var b in bones)
            {
                if (!byName.TryGetValue(b.Key, out var tr)) { missing.Add(b.Key); continue; }
                var path = PathFrom(root, tr);
                var jb = (JObject)b.Value;
                if (jb["lp"] is JArray lp && lp.Count > 0)
                {
                    var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve();
                    foreach (JArray k in lp)
                    {
                        float t = (float)k[0] * ts; // ts: escala de tempo (recarga mais rapida, WeaponDef.ReloadScale)
                        cx.AddKey(Lin(t, (float)k[1])); cy.AddKey(Lin(t, (float)k[2])); cz.AddKey(Lin(t, (float)k[3]));
                        len = Mathf.Max(len, t);
                    }
                    clip.SetCurve(path, typeof(Transform), "localPosition.x", Linear(cx));
                    clip.SetCurve(path, typeof(Transform), "localPosition.y", Linear(cy));
                    clip.SetCurve(path, typeof(Transform), "localPosition.z", Linear(cz));
                    curves += 3;
                }
                if (jb["lr"] is JArray lr && lr.Count > 0)
                {
                    var qx = new AnimationCurve(); var qy = new AnimationCurve(); var qz = new AnimationCurve(); var qw = new AnimationCurve();
                    Quaternion prev = Quaternion.identity;
                    bool first = true;
                    foreach (JArray k in lr)
                    {
                        float t = (float)k[0] * ts; // ts: escala de tempo (recarga mais rapida, WeaponDef.ReloadScale)
                        var q = new Quaternion((float)k[1], (float)k[2], (float)k[3], (float)k[4]);
                        // continuidade (sem giro de 360 entre chaves)
                        if (!first && Quaternion.Dot(prev, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        prev = q; first = false;
                        qx.AddKey(Lin(t, q.x)); qy.AddKey(Lin(t, q.y)); qz.AddKey(Lin(t, q.z)); qw.AddKey(Lin(t, q.w));
                        len = Mathf.Max(len, t);
                    }
                    clip.SetCurve(path, typeof(Transform), "localRotation.x", Linear(qx));
                    clip.SetCurve(path, typeof(Transform), "localRotation.y", Linear(qy));
                    clip.SetCurve(path, typeof(Transform), "localRotation.z", Linear(qz));
                    clip.SetCurve(path, typeof(Transform), "localRotation.w", Linear(qw));
                    curves += 4;
                }
                if (jb["ls"] is JArray ls && ls.Count > 0)
                {
                    var sx = new AnimationCurve(); var sy = new AnimationCurve(); var sz = new AnimationCurve();
                    foreach (JArray k in ls)
                    {
                        float t = (float)k[0] * ts; // ts: escala de tempo (recarga mais rapida, WeaponDef.ReloadScale)
                        sx.AddKey(Lin(t, (float)k[1])); sy.AddKey(Lin(t, (float)k[2])); sz.AddKey(Lin(t, (float)k[3]));
                        len = Mathf.Max(len, t);
                    }
                    clip.SetCurve(path, typeof(Transform), "localScale.x", Linear(sx));
                    clip.SetCurve(path, typeof(Transform), "localScale.y", Linear(sy));
                    clip.SetCurve(path, typeof(Transform), "localScale.z", Linear(sz));
                    curves += 3;
                }
            }
            if (curves == 0) return null;
            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private static Keyframe Lin(float t, float v) => new Keyframe(t, v);

        private static AnimationCurve Linear(AnimationCurve c)
        {
            var keys = c.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                float inT = i > 0 ? (keys[i].value - keys[i - 1].value) / Mathf.Max(1e-5f, keys[i].time - keys[i - 1].time) : 0f;
                float outT = i < keys.Length - 1 ? (keys[i + 1].value - keys[i].value) / Mathf.Max(1e-5f, keys[i + 1].time - keys[i].time) : 0f;
                keys[i].inTangent = inT;
                keys[i].outTangent = outT;
            }
            c.keys = keys;
            return c;
        }

        private static string PathFrom(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x && x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>Sons do clipe -> sequencia de audio do jogo (Timer de cada passo = atraso desde o passo anterior).</summary>
        internal static string SeqField(string clipName)
        {
            switch (clipName)
            {
                case "Reload": return "_reloadAudioSeq";
                case "ReloadLast": return "_reloadLastAudioSeq";
                case "Fire": return "_fireAudioSeq";
                case "FireLast": return "_fireLastAudioSeq";
                case "Inspect": return "_inspectAudioSeq";
                default: return null;
            }
        }

        private static void Sounds(Item it, string weapon, string clipName, JObject jc, float ts)
        {
            if (!(jc["sounds"] is JArray snd) || snd.Count == 0) return;
            string field = SeqField(clipName);
            if (field == null)
            {
                // clipe extra: a sequencia fica guardada e quem troca o clipe (HarpoonMag) troca o som junto
                var w = it.GetComponentInChildren<Weapon>(true);
                var model = w ? R.Get<AudioSequence>(typeof(Weapon), w, "_reloadAudioSeq") : null;
                var extra = new AudioSequence { Distance = model != null ? model.Distance : default, Volume = model != null ? model.Volume : 1f };
                Fill(extra, snd, ts);
                ExtraSeqs[(weapon, clipName)] = extra;
                return;
            }
            Type owner = field == "_inspectAudioSeq" ? typeof(Tool) : typeof(Weapon);
            Component comp = field == "_inspectAudioSeq" ? (Component)it.GetComponentInChildren<Tool>(true) : it.GetComponentInChildren<Weapon>(true);
            if (!comp) return;
            var seq = R.Get<AudioSequence>(owner, comp, field);
            if (seq == null) return;
            Fill(seq, snd, ts);
        }

        private static void Fill(AudioSequence seq, JArray snd, float ts)
        {
            var steps = new List<AudioSequenceStep>();
            float last = 0f;
            foreach (JObject s in snd.OrderBy(x => (float)x["t"]))
            {
                var clip = ModSounds.Get((string)s["name"]);
                if (!clip) continue;
                float t = (float)s["t"] * ts;
                steps.Add(new AudioSequenceStep { Clips = new[] { clip }, Timer = Mathf.Max(0f, t - last), Volume = s.Value<float?>("vol") ?? 1f });
                last = t;
            }
            if (steps.Count > 0) seq.Steps = steps.ToArray();
        }

        /// <summary>Golpe procedural do Melee: aceita valores absolutos ("campo": valor) ou multiplicadores ("campo*": fator).</summary>
        private static void Melee(Item it, WeaponDef d, JObject jm, List<string> log)
        {
            var m = it.GetComponentInChildren<Melee>(true);
            if (!m) return;
            foreach (var kv in jm)
            {
                try
                {
                    bool mul = kv.Key.EndsWith("*");
                    string f = mul ? kv.Key.TrimEnd('*') : kv.Key;
                    if (!f.StartsWith("_")) continue;
                    var cur = R.Get<object>(typeof(Melee), m, f);
                    if (cur is float fv && kv.Value.Type != JTokenType.Array && kv.Value.Type != JTokenType.Object)
                        R.Set(typeof(Melee), m, f, mul ? fv * (float)kv.Value : (float)kv.Value);
                    else if (cur is Vector3[] && kv.Value is JArray arr)
                        R.Set(typeof(Melee), m, f, arr.Select(v => new Vector3((float)v[0], (float)v[1], (float)v[2])).ToArray());
                    else if (cur is Vector3 && kv.Value is JArray v3)
                        R.Set(typeof(Melee), m, f, new Vector3((float)v3[0], (float)v3[1], (float)v3[2]));
                    else if (cur is AnimationCurve && kv.Value is JArray ck)
                    {
                        var c = new AnimationCurve(ck.Select(k => new Keyframe((float)k[0], (float)k[1])).ToArray());
                        R.Set(typeof(Melee), m, f, c);
                    }
                    else continue;
                    log.Add($"melee {f}");
                }
                catch (Exception e) { Plugin.L.LogWarning($"[anim] {d.Key} melee {kv.Key}: {e.Message}"); }
            }
        }

        /// <summary>Pose de descanso das maos (o golpe procedural volta para ela): r_IK/l_IK -> _handTransformsRight/Left.</summary>
        private static void Hands(Item it, JObject jh, List<string> log)
        {
            foreach (var (bone, field) in new[] { ("r_IK", "_handTransformsRight"), ("l_IK", "_handTransformsLeft") })
            {
                if (!(jh[bone] is JObject h)) continue;
                var ht = R.Get<HandTransforms>(typeof(Item), it, field);
                if (ht == null) continue;
                if (h["lp"] is JArray lp) R.Set(typeof(HandTransforms), ht, "_handPos", new Vector3((float)lp[0], (float)lp[1], (float)lp[2]));
                if (h["lr"] is JArray lr) R.Set(typeof(HandTransforms), ht, "_handRot", new Quaternion((float)lr[0], (float)lr[1], (float)lr[2], (float)lr[3]));
                log.Add("maos " + bone);
            }
        }

        /// <summary>Valores atuais do golpe (para o relatorio/ajuste fino).</summary>
        public static string DumpMelee(Item it)
        {
            var m = it ? it.GetComponentInChildren<Melee>(true) : null;
            if (!m) return "-";
            var names = new[] { "_range", "_hitRadius", "_moveForwardSpeed", "_returnSpeed", "_returnPercentForNextAttack", "_hitRots", "_noTargetHitPos", "_force" };
            return string.Join(", ", names.Select(n =>
            {
                var v = R.Get<object>(typeof(Melee), m, n);
                return n + "=" + (v is Vector3[] a ? "[" + string.Join(" ", a.Select(x => x.ToString())) + "]" : v?.ToString());
            }));
        }
    }
}
