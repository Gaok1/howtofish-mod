using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Assets;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Lado cliente das lutas de chefe (docs/boss_fights.md, secoes 2.2 e 7).
    /// Canal sem RPC nova: o servidor chama Creature.ObserverHit(null, a, b, -codigo), que chega em todos os clientes
    /// (host incluso). Um prefixo desvia dano negativo para ca: cada cliente desenha aviso, efeito, tremor e toca os sons
    /// da folha assets/anims/boss_sfx.json. Nada daqui fere ninguem: o dano e sempre do servidor (cerebros dos chefes).
    /// </summary>
    internal sealed partial class BossFx : MonoBehaviour
    {
        // codigos (1000 + ataque*10 + etapa)
        public const int JamMergulhoAviso = 1010, JamMergulhoImpacto = 1011, JamRaio = 1020, JamDescarga = 1030, JamChicote = 1040, JamFase2 = 1050;

        public static int Received; // eventos que chegaram neste cliente (teste)
        private static BossFx _inst;
        private static BossFx Inst
        {
            get
            {
                if (_inst) return _inst;
                var go = new GameObject("ArqBossFx");
                Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<BossFx>();
                return _inst;
            }
        }

        // ------------------------------------------------------------------ envio (servidor)

        /// <summary>Servidor: manda o evento para todos os clientes pela RPC de acerto que a criatura ja tem.</summary>
        public static void Send(Creature boss, int code, Vector3 a, Vector3 b)
        {
            if (!boss || !boss.IsServerInitialized) return;
            boss.ObserverHit(null, a, b, -code);
        }

        // ------------------------------------------------------------------ recepcao (todos)

        public static void OnEvent(Creature boss, int code, Vector3 a, Vector3 b)
        {
            Received++;
            if (Plugin.DevMode.Value) Plugin.L.LogInfo($"[chefe] evento {code} a={a} b={b}");
            var fx = Inst;
            float warn = b.y > 0f ? b.y : 0f;
            fx.PlayCues(boss, code, a, warn);
            switch (code)
            {
                case JamMergulhoAviso:
                    fx.Warn("fx_aviso_impacto", Ground(a), 9f, b.x > 0f ? b.x : 2.5f, null);
                    break;
                case JamMergulhoImpacto:
                {
                    var p = Ground(a);
                    fx.Shockwave(p, 14f);
                    fx.Pulse("fx_respingo", p, 6f, 0.8f);
                    try { VFXManager.Play("WaterExplosion", p, Vector3.zero); } catch { }
                    Vfx.Splash(p, 2.4f);
                    Vfx.Discharge(p, 9f, Vfx.Yellow, 0.3f, 8); // mergulho-TROVAO: a queda descarrega em volta
                    Shake(p, 2000f);
                    break;
                }
                case JamRaio:
                    fx.Warn("fx_aviso_raio", Ground(a), 3f, warn > 0f ? warn : 1.4f, null);
                    fx.StartCoroutine(fx.BoltAfter(Ground(a), warn > 0f ? warn : 1.4f));
                    break;
                case JamDescarga:
                    fx.Warn("fx_aviso_raio", Center(boss), 11.5f, 1.0f, boss ? boss.transform : null);
                    fx.StartCoroutine(fx.After(1.0f, () =>
                    {
                        var c = Center(boss);
                        fx.Pulse("fx_descarga", c, 11.5f, 0.3f);
                        Vfx.Discharge(Ground(c), 11.5f, Vfx.Yellow, 0.34f, 10);
                        Shake(c, 1200f);
                    }));
                    break;
                case JamChicote:
                {
                    // aviso atras dela (onde a cauda varre), 0,6 s
                    var fw = boss && boss.Rig ? boss.Rig.transform.forward : Vector3.forward; fw.y = 0f;
                    if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
                    var tail = Ground(Center(boss) - fw.normalized * 9f);
                    fx.Warn("fx_aviso_impacto", tail, 6f, b.y > 0f ? b.y : 0.6f, null);
                    fx.StartCoroutine(fx.After(b.y > 0f ? b.y : 0.6f, () => Vfx.Splash(tail, 1.4f)));
                    break;
                }
                case JamFase2:
                {
                    var c = Ground(Center(boss));
                    Shake(c, 800f);
                    Vfx.Flash(c + Vector3.up * 3f, Vfx.Yellow, 60f, 0.6f, 16f);
                    Vfx.Ring(c, 2f, 22f, 0.9f, 1.4f, 1.2f, Vfx.Yellow);
                    Vfx.Discharge(c, 12f, Vfx.Yellow, 0.4f, 12);
                    break;
                }
                default:
                    fx.OnEventMore(boss, code, a, b, warn); // Coruja, Megalodon e forcas no jogador (BossFx.More.cs)
                    break;
            }
        }

        // ------------------------------------------------------------------ efeitos

        private static readonly Dictionary<string, HtfmModel> Models = new Dictionary<string, HtfmModel>();

        private static readonly Dictionary<Mesh, Mesh> Matte = new Dictionary<Mesh, Mesh>();

        /// <summary>Copia da malha sem emissao (UV2 zerado): circulos de aviso ficam so na cor, sem estourar o bloom.</summary>
        private static void NoGlow(GameObject go)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var src = mf.sharedMesh;
                if (!src) continue;
                if (!Matte.TryGetValue(src, out var m) || !m)
                {
                    m = Instantiate(src);
                    m.SetUVs(2, new Vector2[src.vertexCount]);
                    Matte[src] = m;
                }
                mf.sharedMesh = m;
            }
        }

        private static GameObject Make(string model)
        {
            if (!Models.TryGetValue(model, out var m))
            {
                m = Htfm.Exists(model) ? Htfm.Load(model) : null;
                Models[model] = m;
                if (m == null) Plugin.L.LogWarning("[chefe] modelo de efeito nao achado: " + model);
            }
            if (m == null) return null;
            var go = Htfm.Spawn(m, null);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Ponto no chao ou na agua (o que estiver mais alto), 5 cm acima.</summary>
        public static Vector3 Ground(Vector3 p)
        {
            float y = WaterManager.WaterHeight;
            try
            {
                if (Physics.Raycast(new Vector3(p.x, p.y + 30f, p.z), Vector3.down, out var h, 80f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    y = Mathf.Max(y, h.point.y);
            }
            catch { }
            return new Vector3(p.x, y + 0.05f, p.z);
        }

        public static Vector3 Center(Creature c)
        {
            if (!c) return Vector3.zero;
            return c.Rig ? c.Rig.worldCenterOfMass : c.transform.position;
        }

        private static void Shake(Vector3 at, float amount)
        {
            try
            {
                var p = Player.LocalPlayer;
                if (p && p.ScreenShake) p.ScreenShake.ShakeAt(at, 1, amount, 10f, 80f);
            }
            catch { }
        }

        /// <summary>Circulo de aviso piscando (1,00/1,06 a 3 Hz; 6 Hz no ultimo terco), opcionalmente preso a um alvo.</summary>
        private void Warn(string model, Vector3 pos, float radius, float dur, Transform follow)
        {
            var go = Make(model);
            if (!go) return;
            NoGlow(go);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * radius;
            StartCoroutine(WarnRun(go, radius, dur, follow));
        }

        private IEnumerator WarnRun(GameObject go, float radius, float dur, Transform follow)
        {
            float t = 0f;
            while (t < dur && go)
            {
                float hz = t > dur * 0.66f ? 6f : 3f;
                float s = radius * ((Mathf.Repeat(t * hz, 1f) < 0.5f) ? 1f : 1.06f);
                go.transform.localScale = new Vector3(s, 1f, s);
                if (follow) go.transform.position = Ground(follow.position);
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Efeito que aparece com escala fixa e some.</summary>
        private void Pulse(string model, Vector3 pos, float scale, float life)
        {
            var go = Make(model);
            if (!go) return;
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            StartCoroutine(PulseRun(go, scale, life));
        }

        private IEnumerator PulseRun(GameObject go, float scale, float life)
        {
            float t = 0f;
            while (t < life && go)
            {
                float k = t / life;
                go.transform.localScale = Vector3.one * scale * (k < 0.7f ? 1f : Mathf.Lerp(1f, 0.2f, (k - 0.7f) / 0.3f));
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Onda de choque: X/Z de 1 ao raio final em 0,6 s, depois some.</summary>
        private void Shockwave(Vector3 pos, float radius)
        {
            var go = Make("fx_onda_choque");
            if (!go) return;
            go.transform.position = pos;
            StartCoroutine(ShockRun(go, radius));
        }

        private IEnumerator ShockRun(GameObject go, float radius)
        {
            float t = 0f;
            while (t < 0.9f && go)
            {
                float k = Mathf.Clamp01(t / 0.6f);
                float r = Mathf.Lerp(1f, radius, 1f - (1f - k) * (1f - k));
                float h = t < 0.6f ? 4f : Mathf.Lerp(4f, 0.1f, (t - 0.6f) / 0.3f);
                go.transform.localScale = new Vector3(r, h, r);
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        private IEnumerator BoltAfter(Vector3 ground, float delay)
        {
            yield return new WaitForSeconds(delay);
            Bolt(ground);
        }

        /// <summary>
        /// Raio caindo: tronco ramificado do ceu ate o ponto, que treme e da um segundo golpe, com clarao, anel de onda,
        /// faiscas e arcos pelo chao (Vfx.Strike). Antes era a malha parada fx_raio por 0,25 s.
        /// </summary>
        public void Bolt(Vector3 ground)
        {
            Vfx.Strike(ground, 3f, Vfx.Yellow);
            Shake(ground, 600f);
        }

        private IEnumerator After(float delay, Action a)
        {
            yield return new WaitForSeconds(delay);
            try { a(); } catch (Exception e) { Plugin.L.LogWarning("[chefe] efeito: " + e.Message); }
        }

        // ------------------------------------------------------------------ sons (boss_sfx.json)

        private static JObject _sheet;
        private static Dictionary<string, string> _subst;

        private static JObject Sheet
        {
            get
            {
                if (_sheet != null) return _sheet;
                try
                {
                    var f = Path.Combine(Plugin.Dir, "anims", "boss_sfx.json");
                    _sheet = File.Exists(f) ? JObject.Parse(File.ReadAllText(f)) : new JObject();
                }
                catch (Exception e) { Plugin.L.LogWarning("[chefe] boss_sfx.json: " + e.Message); _sheet = new JObject(); }
                _subst = new Dictionary<string, string>();
                if (_sheet["novos"] is JArray nv)
                    foreach (var n in nv.OfType<JObject>())
                        if ((string)n["name"] != null && (string)n["substituto"] != null) _subst[(string)n["name"]] = (string)n["substituto"];
                return _sheet;
            }
        }

        private void PlayCues(Creature boss, int code, Vector3 point, float warn)
        {
            if (!(Sheet["cues"]?[code.ToString()] is JArray cues)) return;
            foreach (var c in cues.OfType<JObject>())
            {
                if ((string)c["when"] == "atingido") continue; // desfecho: so o cerebro sabe; fica para depois
                float t;
                var tv = c["t"];
                if (tv != null && tv.Type == JTokenType.String) t = (string)tv == "aviso" ? warn : -1f;
                else t = tv != null ? (float)tv : 0f;
                if (t < 0f) continue;
                string name = (string)c["name"];
                float vol = c.Value<float?>("vol") ?? 1f;
                string at = (string)c["at"] ?? "boss";
                var dist = ParseDist((string)c["dist"]);
                bool repeat = (string)c["repeat"] == "aviso" && warn > 0f;
                StartCoroutine(CueRun(boss, name, vol, at, dist, point, t, repeat ? warn : 0f));
            }
        }

        private IEnumerator CueRun(Creature boss, string name, float vol, string at, AudioDistance dist, Vector3 point, float delay, float repeatFor)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (repeatFor <= 0f) { PlaySound(name, Where(boss, at, point), vol, dist); yield break; }
            float t = 0f;
            while (t < repeatFor)
            {
                PlaySound(name, Where(boss, at, point), vol, dist);
                float gap = t > repeatFor * 0.66f ? 0.15f : 0.45f;
                yield return new WaitForSeconds(gap);
                t += gap;
            }
        }

        private static Vector3 Where(Creature boss, string at, Vector3 point)
        {
            switch (at)
            {
                case "point": return point;
                case "local": return Player.LocalPlayer ? Player.LocalPlayer.Transform.position : point;
                default: return boss ? Center(boss) : point;
            }
        }

        private static AudioDistance ParseDist(string s)
        {
            try { if (!string.IsNullOrEmpty(s)) return (AudioDistance)Enum.Parse(typeof(AudioDistance), s, true); } catch { }
            return AudioDistance.Medium;
        }

        /// <summary>Som do mod (Arq_), do jogo ("Nome" ou "Nome#n" = Nome1..n) ou o substituto de um som novo que ainda nao existe.</summary>
        private static void PlaySound(string name, Vector3 pos, float vol, AudioDistance dist, int depth = 0)
        {
            if (string.IsNullOrEmpty(name) || depth > 3) return;
            try
            {
                if (ModSounds.Get(name)) { ModSounds.PlayAt(name, pos, vol, dist); return; }
                if (_subst != null && _subst.TryGetValue(name, out var sub)) { PlaySound(sub, pos, vol, dist, depth + 1); return; }
                int hash = name.IndexOf('#');
                if (hash > 0 && int.TryParse(name.Substring(hash + 1), out int n))
                    AudioManager.PlayRandomClipAt(name.Substring(0, hash), 1, n, pos, false, dist, vol, 0.05f);
                else
                    AudioManager.PlayClipAt(name, pos, false, dist, vol, 0.05f);
            }
            catch (Exception e) { Plugin.L.LogWarning($"[chefe] som {name}: {e.Message}"); }
        }
    }

    /// <summary>Dano negativo na RPC de acerto = evento de chefe (nunca chega ao codigo original, que esperaria um jogador).</summary>
    [HarmonyPatch]
    internal static class P_BossEvent
    {
        static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(Creature)).First(m => m.Name.StartsWith("RpcLogic___ObserverHit___"));

        static bool Prefix(Creature __instance, object[] __args)
        {
            int dmg = (int)__args[3];
            if (dmg >= 0) return true;
            try { BossFx.OnEvent(__instance, -dmg, (Vector3)__args[1], (Vector3)__args[2]); }
            catch (Exception e) { Plugin.L.LogWarning("[chefe] evento: " + e); }
            return false;
        }
    }
}
