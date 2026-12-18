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
        // 1.1.5 (Jamanta de 7 m): meia-lua de raios da cauda (b = direcao de tras) e respingo de queda dos voos (b.x = forca)
        public const int JamChicoteRaio = 1041, JamQueda = 1061;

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
                // Jamanta (1.1.5): sem marcacao no chao. Quem joga le os detalhes: o nariz dela apontando no topo do salto,
                // faiscas miudas na agua onde o raio/mergulho vai cair, faiscas no corpo (Descarga) e na cauda (Chicote)
                case JamMergulhoAviso:
                    fx.StartCoroutine(fx.Static(Ground(a), b.x > 0f ? b.x : 1.5f, 1.4f));
                    break;
                case JamMergulhoImpacto:
                {
                    var p = Ground(a);
                    fx.Shockwave(p, 9f); // = raio do dano (a jamanta de 7 m nao tem mais corpo para "explicar" 14 m)
                    fx.Pulse("fx_respingo", p, 4f, 0.8f);
                    try { VFXManager.Play("WaterExplosion", p, Vector3.zero); } catch { }
                    Vfx.Splash(p, 2.4f);
                    Vfx.Discharge(p, 9f, Vfx.Yellow, 0.3f, 8); // mergulho-TROVAO: a queda descarrega em volta
                    Shake(p, 2000f);
                    break;
                }
                case JamRaio:
                    fx.StartCoroutine(fx.Static(Ground(a), warn > 0f ? warn : 1.4f, 1f));
                    fx.StartCoroutine(fx.BoltAfter(Ground(a), warn > 0f ? warn : 1.4f));
                    break;
                case JamDescarga:
                {
                    // 1 s de carga: faiscas correndo pelo corpo (e as asas subindo, tremendo); depois o anel eletrico
                    // corre pela agua ate 11,5 m em 0,35 s (o servidor fere quando a frente da onda passa)
                    fx.StartCoroutine(fx.Sparks(boss, 1.0f));
                    fx.StartCoroutine(fx.After(1.0f, () =>
                    {
                        var c = Ground(Center(boss));
                        Vfx.Ring(c, 0.6f, 11.5f, 0.35f, 0.7f, 1.3f, Vfx.Yellow);
                        Vfx.Ring(c, 0.3f, 10.5f, 0.45f, 0.4f, 0.5f, Vfx.Foam, false);
                        Vfx.Flash(c + Vector3.up * 1.2f, Vfx.Yellow, 40f, 0.3f, 12f);
                        Vfx.Splash(c, 0.9f);
                        for (int i = 0; i < 10; i++)
                        {
                            float ang = (i + UnityEngine.Random.value * 0.7f) * Mathf.PI * 2f / 10f;
                            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                            float delay = UnityEngine.Random.Range(0f, 0.12f);
                            Vfx.After(delay, () => Vfx.Bolt(c + Vector3.up * 0.4f, c + dir * Mathf.Lerp(6f, 11.5f, delay / 0.12f) + Vector3.up * 0.15f,
                                0.3f, 0.3f, Vfx.Yellow, 1, 0.16f));
                        }
                        Shake(c, 1200f);
                    }));
                    break;
                }
                case JamChicote:
                {
                    // 0,6 s: ela freia e rola; a ponta da cauda estala (a meia-lua sai para tras)
                    fx.StartCoroutine(fx.TailSparks(boss, b.y > 0f ? b.y : 0.6f));
                    break;
                }
                case JamChicoteRaio:
                {
                    // a cauda estala e solta uma meia-lua de raios no setor de 130 graus de tras, ate 15 m
                    var back = new Vector3(b.x, 0f, b.z);
                    if (back.sqrMagnitude < 1e-4f) break;
                    back.Normalize();
                    var root = a + back * 2.6f + Vector3.up * 0.5f;
                    var arc = new List<Vector3>();
                    for (int i = 0; i <= 8; i++)
                    {
                        var d = Quaternion.AngleAxis(Mathf.Lerp(-65f, 65f, i / 8f), Vector3.up) * back;
                        arc.Add(a + d * UnityEngine.Random.Range(12f, 15f) + Vector3.up * 0.3f);
                    }
                    for (int i = 0; i < arc.Count; i++)
                    {
                        var end = arc[i];
                        Vfx.After(i * 0.018f, () => Vfx.Bolt(root, end, 0.32f, 0.32f, Vfx.Yellow, 1, 0.14f));
                        if (i > 0) { var from = arc[i - 1]; Vfx.After(0.06f + i * 0.018f, () => Vfx.Bolt(from, end, 0.22f, 0.28f, Vfx.Yellow, 0, 0.2f)); }
                    }
                    Vfx.Flash(root, Vfx.Yellow, 34f, 0.25f, 10f);
                    Vfx.Splash(a + back * 8f, 1.0f);
                    Shake(a, 900f);
                    break;
                }
                case JamQueda:
                {
                    var p = Ground(a);
                    float pw = b.x > 0f ? b.x : 1f;
                    Vfx.Splash(p, pw);
                    if (p.y <= WaterManager.WaterHeight + 0.2f) { try { VFXManager.Play("WaterSplash", p, Vector3.zero); } catch { } }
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
        public static int Marks; // circulos/faixas de aviso desenhados (teste: a Coruja e a Jamanta 1.1.5 nao desenham nenhum)

        private void Warn(string model, Vector3 pos, float radius, float dur, Transform follow)
        {
            Marks++;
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

        /// <summary>
        /// Estatica na agua (ou no chao) onde um raio vai cair: arcos miudos, raros no comeco e mais seguidos no fim.
        /// E a unica pista do ponto: discreta de proposito, para quem presta atencao.
        /// </summary>
        private IEnumerator Static(Vector3 g, float dur, float size)
        {
            for (float t = 0f; t < dur;)
            {
                float k = t / dur;
                int n = k > 0.66f ? 2 : 1;
                for (int i = 0; i < n; i++)
                {
                    var off = UnityEngine.Random.insideUnitCircle * 1.2f * size;
                    var a = g + new Vector3(off.x, 0.04f, off.y);
                    var d = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(0.3f, 0.75f) * size;
                    Vfx.Bolt(a, a + new Vector3(d.x, UnityEngine.Random.Range(0.05f, 0.25f), d.y), 0.04f + 0.05f * k, 0.09f, Vfx.Yellow, 0, 0.35f);
                }
                float gap = Mathf.Lerp(0.3f, 0.08f, k);
                yield return new WaitForSeconds(gap);
                t += gap;
            }
        }

        /// <summary>Estalos na ponta da cauda antes da chicotada.</summary>
        private IEnumerator TailSparks(Creature boss, float dur)
        {
            for (float t = 0f; t < dur && boss; t += 0.06f)
            {
                var fw = boss.Rig ? boss.Rig.transform.forward : Vector3.forward;
                var tip = Center(boss) - fw * 2.8f + Vector3.up * 0.3f;
                Vfx.Bolt(tip, tip + UnityEngine.Random.insideUnitSphere * 0.9f, 0.07f, 0.08f, Vfx.Yellow, 0, 0.3f);
                yield return new WaitForSeconds(0.06f);
            }
        }

        /// <summary>Faiscas curtas pulando pelo corpo do chefe enquanto ele carrega (Descarga).</summary>
        private IEnumerator Sparks(Creature boss, float dur)
        {
            for (float t = 0f; t < dur && boss; t += 0.07f)
            {
                var c = Center(boss);
                var r = boss.Rig ? boss.Rig.transform.right : Vector3.right;
                var f = boss.Rig ? boss.Rig.transform.forward : Vector3.forward;
                float k = 0.6f + t / dur; // cresce com a carga
                var a = c + r * UnityEngine.Random.Range(-3.2f, 3.2f) + f * UnityEngine.Random.Range(-1.5f, 2f) + Vector3.up * 0.4f;
                var b = a + UnityEngine.Random.insideUnitSphere * 1.6f * k + Vector3.up * UnityEngine.Random.Range(0.2f, 1.2f) * k;
                Vfx.Bolt(a, b, 0.12f * k, 0.12f, Vfx.Yellow, 0, 0.3f);
                yield return new WaitForSeconds(0.07f);
            }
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
            bool mae = CorujaPose.IsMae(boss);
            foreach (var c in cues.OfType<JObject>())
            {
                if ((string)c["when"] == "atingido") continue; // desfecho: so o cerebro sabe; fica para depois
                // so = "mae" | "filhote": o som e de uma das duas metades da luta da Coruja
                string only = (string)c["so"];
                if (only == "mae" && !mae || only == "filhote" && mae) continue;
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
                // Coruja-mae: os sons do filhote saem mais graves nela (bicho 8x maior), a nao ser que a folha diga o tom;
                // os coruja_mae_* ja sao dela
                bool own = name != null && (name.StartsWith("coruja_mae") || name.StartsWith("coruja_filhote"));
                float pitch = c.Value<float?>("pitch") ?? (mae && !own && name != null && name.StartsWith("coruja_") ? 0.55f : 1f);
                // alcance (m) = som de chefe gigante: ouvido ate la, quase sem queda (min = 1/4 do alcance), espaco = 0 (na
                // cabeca) a 1 (todo no ponto); intervalo (s) = no maximo um toque nesse tempo (eventos em salva)
                float range = c.Value<float?>("alcance") ?? 0f, spatial = c.Value<float?>("espaco") ?? 1f;
                float gap = c.Value<float?>("intervalo") ?? 0f;
                if (gap > 0f)
                {
                    string key = code + "|" + name;
                    if (_cueLast.TryGetValue(key, out var last) && Time.time - last < gap) continue;
                    _cueLast[key] = Time.time;
                }
                StartCoroutine(CueRun(boss, name, vol, at, dist, point, t, repeat ? warn : 0f, pitch, range, spatial));
            }
        }

        private static readonly Dictionary<string, float> _cueLast = new Dictionary<string, float>();

        private IEnumerator CueRun(Creature boss, string name, float vol, string at, AudioDistance dist, Vector3 point, float delay, float repeatFor, float pitch = 1f, float range = 0f, float spatial = 1f)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (repeatFor <= 0f) { PlaySound(name, Where(boss, at, point), vol, dist, 0, pitch, range, spatial); yield break; }
            float t = 0f;
            while (t < repeatFor)
            {
                PlaySound(name, Where(boss, at, point), vol, dist, 0, pitch, range, spatial);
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
        private static void PlaySound(string name, Vector3 pos, float vol, AudioDistance dist, int depth = 0, float pitch = 1f, float range = 0f, float spatial = 1f)
        {
            if (string.IsNullOrEmpty(name) || depth > 3) return;
            try
            {
                if (ModSounds.Get(name))
                {
                    if (range > 0f) ModSounds.PlayPitched(name, pos, Mathf.Min(1f, vol), pitch, range * 0.25f, range, spatial);
                    else if (Mathf.Abs(pitch - 1f) > 0.01f)
                    {
                        bool far = dist == AudioDistance.Long;
                        ModSounds.PlayPitched(name, pos, Mathf.Min(1f, vol), pitch, far ? 50f : 15f, far ? 500f : 150f);
                    }
                    else ModSounds.PlayAt(name, pos, vol, dist);
                    return;
                }
                if (_subst != null && _subst.TryGetValue(name, out var sub)) { PlaySound(sub, pos, vol, dist, depth + 1, pitch, range, spatial); return; }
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
