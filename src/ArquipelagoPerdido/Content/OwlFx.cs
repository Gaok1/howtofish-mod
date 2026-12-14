using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Lado cliente da Coruja-das-Neves (214) na 1.1.5: nada de circulo ou faixa no chao antes do golpe. As pistas sao
    /// detalhes: a cabeca dela travando no alvo, o vento levantando neve na direcao do Rasante, a estalactite se formando
    /// no ceu (com farelo de neve caindo dela) acima de onde vai cair, o vapor sendo puxado para o bico antes do Grito,
    /// e na fase 2 a nevasca com fog alto, onde ela some e so se ouve.
    /// </summary>
    internal sealed partial class BossFx
    {
        public static int OwlIcicles, OwlScreams, OwlAlerts, OwlNests; // teste

        private static Vector3 OwlBeak(Creature boss)
        {
            var p = CorujaPose.Of(boss);
            if (p && p.BeakBone) return p.BeakBone.position;
            return boss ? Center(boss) + boss.transform.forward * 1.2f : Vector3.zero;
        }

        // ------------------------------------------------------------------ Rasante

        private void OwlRasante(Creature boss, Vector3 a, Vector3 b, float warn)
        {
            var d = new Vector3(b.x, 0f, b.z);
            float len = d.magnitude;
            if (len < 1f) return;
            d /= len;
            float w = warn > 0f ? warn : 1.2f;
            float pass = len / 34f + 0.5f;
            CorujaPose.Lock(boss, a + d * 14f, w + 0.2f);
            StartCoroutine(WindRun(a, d, w));
            StartCoroutine(SnowUnder(boss, w, pass));
            if (!boss) return;
            StartCoroutine(After(w, () =>
            {
                if (!boss) return;
                Vfx.Trail(boss.transform, new Vector3(2.4f, 0.2f, 0f), 0.4f, 0.5f, pass, Vfx.Ice, true);
                Vfx.Trail(boss.transform, new Vector3(-2.4f, 0.2f, 0f), 0.4f, 0.5f, pass, Vfx.Ice, true);
            }));
        }

        /// <summary>Rajadas de neve rasteira saindo de baixo dela na direcao da passada: a unica pista da linha.</summary>
        private IEnumerator WindRun(Vector3 a, Vector3 d, float dur)
        {
            for (float t = 0f; t < dur; t += 0.1f)
            {
                float k = t / dur;
                var off = UnityEngine.Random.insideUnitCircle * 2.5f;
                var p = Ground(a + new Vector3(off.x, 0f, off.y)) + Vector3.up * 0.25f;
                Vfx.Jet(p, d + Vector3.up * 0.08f, 10f, Vfx.White, k > 0.6f ? 3 : 2, 7f, 13f, 0.5f, 0.9f, 0.09f, 1.2f, false, 3.5f);
                yield return new WaitForSeconds(0.1f);
            }
        }

        /// <summary>Na passada ela voa rente ao chao e levanta neve por onde passa.</summary>
        private IEnumerator SnowUnder(Creature boss, float warn, float pass)
        {
            float t = 0f, puff = 0f;
            while (t < warn + pass && boss && !boss.IsDead)
            {
                var g = Ground(boss.transform.position);
                if (t > warn && boss.transform.position.y - g.y < 6f)
                {
                    puff -= Time.deltaTime;
                    if (puff <= 0f)
                    {
                        puff = 0.06f;
                        Vfx.Burst(g + Vector3.up * 0.2f, Vfx.White, 4, 2f, 7f, 0.35f, 0.8f, 0.2f, 7f, false, 0.8f, 1.4f);
                    }
                }
                t += Time.deltaTime;
                yield return null;
            }
        }

        // ------------------------------------------------------------------ Chuva de Estalactites

        private static float EaseOutBack(float k)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float x = k - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        /// <summary>
        /// Estalactite que se forma no ceu 14 m acima de 'g' (cresce brilhando, solta farelo de neve que cai ate o chao,
        /// treme), despenca nos ultimos 0,42 s com rastro de gelo, estilhaca no golpe (aos 'warn' s, quando o servidor
        /// fere) e deixa geada; a maior fica cravada 6 s e se quebra.
        /// </summary>
        private IEnumerator IcicleSky(Vector3 g, float warn)
        {
            OwlIcicles++;
            const float fall = 0.42f, scale = 1.6f, high = 14f;
            float form = Mathf.Max(0.3f, warn - fall);
            var top = g + Vector3.up * high;
            var yaw = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            var offs = new[] { Vector3.zero, yaw * new Vector3(0.55f, 0.35f, 0f), yaw * new Vector3(-0.4f, 0.5f, 0.35f) };
            var sizes = new[] { 1f, 0.62f, 0.48f };
            var parts = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                parts[i] = Make("fx_estalactite");
                if (!parts[i]) continue;
                var down = Quaternion.Euler(UnityEngine.Random.Range(-6f, 6f), 0f, UnityEngine.Random.Range(-6f, 6f)) * Vector3.down;
                parts[i].transform.rotation = Quaternion.LookRotation(down, yaw * Vector3.forward); // ponta (+Z) para baixo
                parts[i].transform.position = top + offs[i];
                parts[i].transform.localScale = Vector3.zero;
            }
            if (!parts[0]) yield break;

            float sift = 0f;
            bool g1 = false, g2 = false;
            for (float t = 0f; t < form; t += Time.deltaTime)
            {
                float k = t / form;
                float e = Mathf.Max(0f, EaseOutBack(Mathf.Clamp01(k * 1.15f)));
                float shake = k > 0.7f ? (k - 0.7f) / 0.3f * 0.05f : 0f;
                for (int i = 0; i < 3; i++)
                {
                    if (!parts[i]) continue;
                    parts[i].transform.localScale = Vector3.one * (scale * sizes[i] * e);
                    parts[i].transform.position = top + offs[i] + UnityEngine.Random.insideUnitSphere * shake;
                }
                sift -= Time.deltaTime;
                if (sift <= 0f)
                {
                    sift = 0.09f;
                    var at = top + UnityEngine.Random.insideUnitSphere * 0.35f - Vector3.up * 0.6f;
                    Vfx.Burst(at, Vfx.White, 2, 0.1f, 0.5f, 1.9f, 2.4f, 0.06f, 5.5f, false, 0f, 1f);
                }
                if (!g1 && k > 0.35f) { g1 = true; Vfx.Burst(top, Vfx.Ice, 4, 0.5f, 1.5f, 0.25f, 0.4f, 0.07f, 0f, true, 0f, 1f); }
                if (!g2 && k > 0.8f) { g2 = true; Vfx.Burst(top, Vfx.Ice, 5, 0.6f, 1.8f, 0.25f, 0.45f, 0.08f, 0f, true, 0f, 1f); }
                yield return null;
            }

            // despenca
            var rest = g + Vector3.up * 1.0f; // 1,7 m x 1,6: a ponta fica enterrada
            Vfx.Trail(parts[0].transform, Vector3.zero, 0.22f, 0.22f, fall + 0.05f, Vfx.Ice, true);
            try { ModSounds.PlayAt("gelo_assobio", top, 0.7f, AudioDistance.Medium); } catch { } // estalo do fim ~0,4 s = impacto
            var from = new Vector3[3];
            for (int i = 0; i < 3; i++) if (parts[i]) { from[i] = parts[i].transform.position; parts[i].transform.localScale = Vector3.one * scale * sizes[i]; }
            for (float t = 0f; t < fall; t += Time.deltaTime)
            {
                float k = t / fall;
                for (int i = 0; i < 3; i++)
                    if (parts[i]) parts[i].transform.position = Vector3.Lerp(from[i], rest + offs[i] * 0.4f, k * k);
                yield return null;
            }
            if (parts[0]) parts[0].transform.position = rest;

            // golpe: estilhaca, neve, onda de geada, clarao frio
            Shake(g, 300f);
            Vfx.Burst(g + Vector3.up * 0.3f, Vfx.Ice, 14, 4f, 11f, 0.4f, 0.9f, 0.17f, 16f, true, 0.8f);
            Vfx.Burst(g + Vector3.up * 0.2f, Vfx.White, 10, 2f, 7f, 0.4f, 0.9f, 0.22f, 8f, false, 0.7f, 1.4f);
            Vfx.Ring(g, 0.3f, 2.6f, 0.35f, 0.35f, 0.25f, Vfx.Ice);
            Vfx.Frost(g, 2.3f, 5f, Vfx.Ice);
            Vfx.Flash(g + Vector3.up, Vfx.Ice, 9f, 0.2f, 5f);
            for (int i = 1; i < 3; i++)
            {
                if (!parts[i]) continue;
                Vfx.Burst(parts[i].transform.position, Vfx.Ice, 6, 2f, 6f, 0.3f, 0.7f, 0.12f, 14f, true, 0.6f);
                Destroy(parts[i]);
            }

            // a cravada fica 6 s, treme e se quebra
            yield return new WaitForSeconds(5.7f);
            var go = parts[0];
            for (float t = 0f; t < 0.3f && go; t += Time.deltaTime)
            {
                go.transform.position = rest + UnityEngine.Random.insideUnitSphere * 0.04f;
                yield return null;
            }
            if (!go) yield break;
            Vfx.Burst(go.transform.position, Vfx.Ice, 10, 2f, 6f, 0.4f, 0.8f, 0.16f, 14f, true, 0.6f);
            Vfx.Burst(go.transform.position, Vfx.White, 6, 1f, 3f, 0.4f, 0.8f, 0.18f, 6f, false, 0.4f, 1.4f);
            try { ModSounds.PlayAt("gelo_quebra", go.transform.position, 0.5f, AudioDistance.Medium); } catch { }
            Destroy(go);
        }

        // ------------------------------------------------------------------ Grito Gelido

        private void OwlGrito(Creature boss, Vector3 a, Vector3 b, float warn)
        {
            float w = (warn > 0f ? warn : 0.8f) + 0.1f; // golpe aos 0,9 s
            float secs = b.x > 0f ? b.x : 3.5f, factor = b.z > 0f ? b.z : 0.5f;
            CorujaPose.Puff(boss);
            var near = NearestPlayer(a);
            if (near) CorujaPose.Lock(boss, near.position, w + 0.6f);
            StartCoroutine(Breath(boss, w));
            StartCoroutine(After(w, () => OwlScream(boss, a, secs, factor)));
        }

        /// <summary>Inspira: fiapos de vapor gelado puxados para o bico.</summary>
        private IEnumerator Breath(Creature boss, float dur)
        {
            for (float t = 0f; t < dur && boss; t += 0.05f)
            {
                var beak = OwlBeak(boss);
                var start = beak + UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(1.5f, 3f);
                float dist = (beak - start).magnitude;
                Vfx.Jet(start, beak - start, 4f, Vfx.White, 1, dist / 0.35f, dist / 0.3f, 0.28f, 0.33f, 0.08f, 0f, false, 2f);
                if (t > dur * 0.5f && UnityEngine.Random.value < 0.3f) Vfx.Burst(beak, Vfx.Ice, 2, 0.2f, 0.8f, 0.2f, 0.35f, 0.06f, 0f, true, 0f, 1f);
                yield return new WaitForSeconds(0.05f);
            }
        }

        /// <summary>Golpe do Grito: arcos saindo do bico, sopro de neve, onda de geada com espinhos e crosta em quem pegou.</summary>
        private void OwlScream(Creature boss, Vector3 a, float slowSecs, float factor)
        {
            OwlScreams++;
            var pos = boss ? Center(boss) : a;
            var beak = boss ? OwlBeak(boss) : a;
            var fw = boss ? boss.transform.forward : Vector3.forward;
            for (int i = 0; i < 3; i++) StartCoroutine(GritoRun(beak, fw, i * 0.12f, 2f + i * 3.5f));
            Shake(pos, 800f);
            var gg = Ground(pos);
            Vfx.Ring(gg, 1f, GritoRaio, 0.5f, 0.9f, 0.7f, Vfx.Ice);
            Vfx.Ring(gg, 0.5f, GritoRaio * 0.6f, 0.65f, 0.5f, 0.4f, Vfx.White, false);
            Vfx.Jet(beak, fw + Vector3.down * 0.3f, 35f, Vfx.White, 26, 8f, 18f, 0.4f, 0.9f, 0.16f, 2f, false, 2.5f);
            Vfx.Flash(beak, Vfx.Ice, 30f, 0.3f, 10f);
            // a onda de geada corre pelo chao e brota espinhos atras dela
            for (int i = 0; i < 30; i++)
            {
                float r = GritoRaio * Mathf.Sqrt(UnityEngine.Random.Range(0.04f, 1f));
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                var p = gg + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                float h = UnityEngine.Random.Range(0.5f, 1.5f), wd = UnityEngine.Random.Range(0.25f, 0.45f), life = UnityEngine.Random.Range(1.2f, 1.8f);
                Vfx.After(r / GritoRaio * 0.4f, () => Vfx.Spike(Ground(p), h, wd, life, Vfx.Ice));
            }
            foreach (var pl in PlayerManager.AlivePlayers)
                if (pl && pl.Transform && ScreamReaches(pos, pl)) Encrust(pl.Transform.position, slowSecs);
            var me = Player.LocalPlayer;
            if (me && me.Transform && !(me.Dying && me.Dying.IsDead) && ScreamReaches(pos, me))
            {
                BossForces.Slow(slowSecs, factor);
                try { ModSounds.PlayAt("gelo_congela", me.Transform.position, 0.8f); } catch { }
            }
        }

        /// <summary>Crosta de gelo em volta de quem ficou lento (todos veem): geada e espinhos curtos nos pes.</summary>
        private static void Encrust(Vector3 feet, float secs)
        {
            var g = Ground(feet);
            Vfx.Frost(g, 1.4f, secs, Vfx.Ice);
            for (int k = 0; k < 6; k++)
            {
                float ang = k * Mathf.PI * 2f / 6f + UnityEngine.Random.Range(-0.3f, 0.3f);
                Vfx.Spike(Ground(feet + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 0.55f), UnityEngine.Random.Range(0.5f, 0.9f), 0.22f, secs, Vfx.Ice, true, 30f);
            }
            Vfx.Burst(feet + Vector3.up, Vfx.Ice, 8, 1f, 4f, 0.3f, 0.6f, 0.1f, 6f, true, 0.5f);
        }

        // ------------------------------------------------------------------ Garras

        /// <summary>Alerta das Garras: a cabeca trava no alvo e o olho brilha (o grito curto vem da folha de sons).</summary>
        private void OwlAlert(Creature boss, Vector3 a, float warn)
        {
            OwlAlerts++;
            CorujaPose.Lock(boss, a, warn + 1.6f);
            if (!boss) return;
            var beak = OwlBeak(boss);
            Vfx.Flash(beak, Vfx.Ice, 10f, 0.4f, 8f);
            Vfx.Burst(beak, Vfx.Ice, 6, 0.3f, 1.2f, 0.3f, 0.5f, 0.08f, 0f, true, 0f, 1f);
        }

        private void OwlDive(Creature boss)
        {
            if (!boss) return;
            Vfx.Trail(boss.transform, new Vector3(1.5f, 0.3f, -0.4f), 0.3f, 0.35f, 1.4f, Vfx.Ice, true);
            Vfx.Trail(boss.transform, new Vector3(-1.5f, 0.3f, -0.4f), 0.3f, 0.35f, 1.4f, Vfx.Ice, true);
        }

        private void OwlGrab(Vector3 a)
        {
            Vfx.Burst(a + Vector3.up * 1.2f, Vfx.White, 12, 2f, 6f, 0.8f, 1.4f, 0.18f, 2.5f, false, 0.5f, 1.4f); // penas
            Vfx.Burst(a + Vector3.up, Vfx.Ice, 8, 3f, 8f, 0.3f, 0.6f, 0.12f, 10f, true, 0.6f);
            Shake(a, 600f);
        }

        /// <summary>1.1.6: largou o corpo no ninho: estufa o peito e grita, com penas caindo sobre o ninho.</summary>
        private void OwlNest(Creature boss, Vector3 a)
        {
            OwlNests++;
            if (boss) CorujaPose.Puff(boss);
            Vfx.Burst(a + Vector3.up * 1.5f, Vfx.White, 14, 1.5f, 4f, 0.9f, 1.8f, 0.18f, 1.5f, false, 0.6f, 1.4f); // penas
            StartCoroutine(After(0.85f, () =>
            {
                var at = boss ? OwlBeak(boss) : a + Vector3.up * 3f;
                try { ModSounds.PlayAt("coruja_grito", at, 1.4f, AudioDistance.Long); } catch { }
            }));
        }

        private void OwlHurt(Creature boss)
        {
            if (boss) Vfx.Burst(Center(boss), Vfx.White, 10, 2f, 5f, 0.8f, 1.3f, 0.18f, 2.5f, false, 0.3f, 1.4f);
        }

        // ------------------------------------------------------------------ Fase 2: nevasca

        private void OwlPhase2(Creature boss)
        {
            Shake(Center(boss), 800f);
            Vfx.Flash(Center(boss), Vfx.Ice, 45f, 0.5f, 12f);
            Blizzard.Begin(boss);
            // ao fim do giro: nova de gelo em volta dela e rastro de geada nas asas ate o fim da luta
            StartCoroutine(After(2.5f, () =>
            {
                if (!boss) return;
                var c = Center(boss);
                var g = Ground(c);
                Vfx.Ring(g, 1f, 20f, 0.8f, 1.2f, 1.0f, Vfx.Ice);
                Vfx.Burst(c, Vfx.White, 26, 6f, 16f, 0.6f, 1.3f, 0.2f, 4f, false, 0.1f, 1.5f);
                Vfx.Burst(c, Vfx.Ice, 14, 8f, 18f, 0.5f, 1.0f, 0.16f, 6f, true, 0.1f);
                Vfx.Flash(c, Vfx.Ice, 50f, 0.35f, 16f);
                Vfx.Trail(boss.transform, new Vector3(2.4f, 0.2f, 0f), 0.18f, 0.7f, 600f, Vfx.Ice, true);
                Vfx.Trail(boss.transform, new Vector3(-2.4f, 0.2f, 0f), 0.18f, 0.7f, 600f, Vfx.Ice, true);
            }));
        }
    }

    /// <summary>
    /// Nevasca da fase 2 da Coruja, so no cliente local: fog alto (RenderSettings, o mesmo do jogo), neve soprada em volta
    /// da camera e vento em laco. Entra em 3,5 s, sai em 2,5 s quando ela morre, some ou o jogador se afasta (180 m), e
    /// devolve o fog do jogo. Debaixo d'agua nao mexe no fog (o jogo usa o proprio) e esconde a neve.
    /// </summary>
    internal sealed class Blizzard : MonoBehaviour
    {
        public static Blizzard Inst;
        public static int Started;
        public static float Peak, LastDensity;
        internal static float GameDensity = -1f, GameStart, GameEnd;
        internal static Color GameColor;
        internal static bool Underwater;

        private const int N = 1000;
        private const float Box = 14f, Vis = 15f; // ~15 m de visao (pedido: "ainda um pouco mais intenso"): ela orbita a ~27 m, some na neblina
        private static readonly Color Snow = new Color(0.84f, 0.89f, 0.94f);

        private Creature _boss;
        private float _k, _wind, _gust;
        private Mesh _mesh;
        private GameObject _snowGo;
        private AudioSource _src;
        private UnityEngine.UI.Image _veil; // veu branco na tela, pulsando com as rajadas (abaixo do HUD)
        private GameObject _veilGo;
        private readonly Vector3[] _p = new Vector3[N];
        private readonly float[] _size = new float[N], _spd = new float[N];
        private Vector3[] _v;
        private bool _seeded;

        // ceu (shader do jogo "SkyboxShader"): as cores de cima/baixo vao para a cor da neblina e o sol some, senao ela
        // aparece como silhueta contra o azul la em cima
        private static readonly string[] SkyTop = { "_TopDayColor", "_TopNightColor" };
        private static readonly string[] SkyBottom = { "_BottomDayColor", "_BottomSunriseColor", "_BottomNightColor" };
        private static readonly string[] SkyGlow = { "_SunColor", "_MoonColor" }; // vao para a cor da neblina (somem no branco)
        // valor alvo na nevasca. Brilho 0 deixava a lua um disco preto: o brilho fica em 1 com a cor da neblina e a lua encolhe
        private static readonly (string name, float to)[] SkyFloat = { ("_SunIntensity", 1f), ("_MoonIntensity", 1f), ("_MoonRadius", 0f), ("_SkyNoiseStrength", 0f) };
        private Material _sky;
        private readonly System.Collections.Generic.Dictionary<string, Color> _skyCols = new System.Collections.Generic.Dictionary<string, Color>();
        private readonly System.Collections.Generic.Dictionary<string, float> _skyFloats = new System.Collections.Generic.Dictionary<string, float>();

        private void SaveSky()
        {
            if (_sky) return;
            _sky = RenderSettings.skybox;
            if (!_sky) return;
            foreach (var n in SkyTop) if (_sky.HasProperty(n)) _skyCols[n] = _sky.GetColor(n);
            foreach (var n in SkyBottom) if (_sky.HasProperty(n)) _skyCols[n] = _sky.GetColor(n);
            foreach (var n in SkyGlow) if (_sky.HasProperty(n)) _skyCols[n] = _sky.GetColor(n);
            foreach (var (n, _) in SkyFloat) if (_sky.HasProperty(n)) _skyFloats[n] = _sky.GetFloat(n);
        }

        private void TintSky(float k)
        {
            if (!_sky) return;
            var top = Snow * 0.93f; top.a = 1f;
            foreach (var kv in _skyCols)
                _sky.SetColor(kv.Key, Color.Lerp(kv.Value, Array.IndexOf(SkyTop, kv.Key) >= 0 ? top : Snow, k));
            foreach (var (n, to) in SkyFloat)
                if (_skyFloats.TryGetValue(n, out var v0)) _sky.SetFloat(n, Mathf.Lerp(v0, to, k));
        }

        public static void Begin(Creature boss)
        {
            if (!Inst)
            {
                var go = new GameObject("ArqNevasca");
                Object.DontDestroyOnLoad(go);
                Inst = go.AddComponent<Blizzard>();
            }
            Inst._boss = boss;
            Started++;
            if (GameDensity < 0f)
            {
                GameDensity = RenderSettings.fogDensity;
                GameColor = RenderSettings.fogColor;
                GameStart = RenderSettings.fogStartDistance;
                GameEnd = RenderSettings.fogEndDistance;
            }
            Inst.SaveSky();
            Plugin.L.LogInfo($"[coruja] nevasca: fog {RenderSettings.fogMode} {GameDensity:0.0000}, ceu {(Inst._sky ? Inst._sky.shader.name : "nenhum")} ({Inst._skyCols.Count} cores)");
        }

        public static bool Active => Inst && Inst._k > 0.05f;

        private void Start()
        {
            _snowGo = Vfx.MeshObject("ArqNeve", out _mesh);
            Object.DontDestroyOnLoad(_snowGo);
            _v = new Vector3[N * 4];
            var n = new Vector3[N * 4];
            var uv0 = new Vector2[N * 4]; var uv1 = new Vector2[N * 4]; var uv2 = new Vector2[N * 4]; var tan = new Vector4[N * 4];
            var tri = new int[N * 12];
            for (int i = 0; i < N * 4; i++) { n[i] = Vector3.up; uv0[i] = Vfx.White; uv1[i] = new Vector2(0.5f, 0.5f); tan[i] = new Vector4(1f, 0f, 0f, 1f); }
            for (int i = 0; i < N; i++)
            {
                int b = i * 4, t = i * 12;
                tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2; tri[t + 3] = b; tri[t + 4] = b + 2; tri[t + 5] = b + 3;
                tri[t + 6] = b; tri[t + 7] = b + 2; tri[t + 8] = b + 1; tri[t + 9] = b; tri[t + 10] = b + 3; tri[t + 11] = b + 2;
                _size[i] = UnityEngine.Random.Range(0.025f, 0.07f);
                _spd[i] = UnityEngine.Random.Range(0.7f, 1.3f);
            }
            _mesh.vertices = _v;
            _mesh.normals = n;
            _mesh.SetUVs(0, uv0); _mesh.SetUVs(1, uv1); _mesh.SetUVs(2, uv2);
            _mesh.tangents = tan;
            _mesh.triangles = tri;
            _wind = UnityEngine.Random.Range(0f, 360f);

            try
            {
                _veilGo = new GameObject("ArqNevascaVeu");
                Object.DontDestroyOnLoad(_veilGo);
                var cv = _veilGo.AddComponent<Canvas>();
                cv.renderMode = RenderMode.ScreenSpaceOverlay;
                cv.sortingOrder = -50; // por baixo do HUD do jogo
                var img = new GameObject("veu").AddComponent<UnityEngine.UI.Image>();
                img.transform.SetParent(_veilGo.transform, false);
                img.raycastTarget = false;
                var rt = img.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                img.color = new Color(Snow.r, Snow.g, Snow.b, 0f);
                _veil = img;
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] nevasca veu: " + e.Message); }
            try
            {
                var clip = ModSounds.Get("nevasca");
                Plugin.L.LogInfo($"[coruja] nevasca som: {(clip ? clip.length.ToString("0.0") + " s" : "SEM CLIPE")}");
                if (clip)
                {
                    _src = gameObject.AddComponent<AudioSource>();
                    _src.clip = clip;
                    _src.loop = true;
                    _src.spatialBlend = 0f;
                    _src.volume = 0f;
                    _src.priority = 16;
                    _src.ignoreListenerPause = false;
                    _src.outputAudioMixerGroup = ModSounds.FxGroup();
                    _src.time = UnityEngine.Random.Range(0f, Mathf.Max(0f, clip.length - 0.1f));
                    _src.Play();
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] nevasca som: " + e.Message); }
        }

        private float Dense()
        {
            switch (RenderSettings.fogMode)
            {
                case FogMode.ExponentialSquared: return 1.6f / Vis;
                case FogMode.Exponential: return 2.5f / Vis;
                default: return GameDensity;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            var me = Player.LocalPlayer;
            bool on = _boss && !_boss.IsDead && me && me.Transform && (me.Transform.position - _boss.transform.position).sqrMagnitude < 180f * 180f;
            _k = Mathf.MoveTowards(_k, on ? 1f : 0f, dt / (on ? 3.5f : 2.5f));
            Peak = Mathf.Max(Peak, _k);

            if (!Underwater && GameDensity >= 0f)
            {
                RenderSettings.fogDensity = Mathf.Lerp(GameDensity, Dense(), _k);
                RenderSettings.fogColor = Color.Lerp(GameColor, Snow, _k);
                if (RenderSettings.fogMode == FogMode.Linear)
                {
                    RenderSettings.fogStartDistance = Mathf.Lerp(GameStart, 2f, _k);
                    RenderSettings.fogEndDistance = Mathf.Lerp(GameEnd, Vis * 1.2f, _k);
                }
                LastDensity = RenderSettings.fogDensity;
            }
            TintSky(Underwater ? 0f : _k);
            if (_src)
            {
                _src.volume = Mathf.Lerp(0.75f, 1f, _gust) * _k * (Underwater ? 0.3f : 1f);
                if (!_src.isPlaying && _k > 0.01f) _src.Play();
            }
            if (_veil) _veil.color = new Color(Snow.r, Snow.g, Snow.b, Underwater ? 0f : _k * Mathf.Lerp(0.14f, 0.38f, _gust));
            Flakes(dt);

            if (!on && _k <= 0f) Destroy(gameObject);
        }

        private void Flakes(float dt)
        {
            if (!_snowGo) return;
            var camT = GameInfo.CurCamera ? GameInfo.CurCamera.transform : null;
            bool show = camT && !Underwater && _k > 0.01f;
            _snowGo.SetActive(show);
            if (!show) return;
            var cam = camT.position;
            if (!_seeded)
            {
                _seeded = true;
                for (int i = 0; i < N; i++)
                    _p[i] = cam + new Vector3(UnityEngine.Random.Range(-Box, Box), UnityEngine.Random.Range(-6f, 10f), UnityEngine.Random.Range(-Box, Box));
            }
            _wind += dt * 6f;
            _gust = Mathf.SmoothStep(0f, 1f, Mathf.PerlinNoise(Time.time * 0.45f, 0.7f));
            var wdir = Quaternion.Euler(0f, _wind, 0f) * Vector3.forward;
            var vel = wdir * Mathf.Lerp(10f, 22f, _gust) + Vector3.down * 3f;
            var vdir = vel.normalized;
            int count = Mathf.RoundToInt(N * _k);
            for (int i = 0; i < N; i++)
            {
                int b = i * 4;
                if (i >= count) { _v[b] = _v[b + 1] = _v[b + 2] = _v[b + 3] = cam; continue; }
                var p = _p[i] + vel * (_spd[i] * dt) + new Vector3(Mathf.Sin(Time.time * 2f + i), 0f, Mathf.Cos(Time.time * 1.7f + i)) * (0.6f * dt);
                var rel = p - cam;
                if (rel.x > Box) p.x -= 2f * Box; else if (rel.x < -Box) p.x += 2f * Box;
                if (rel.z > Box) p.z -= 2f * Box; else if (rel.z < -Box) p.z += 2f * Box;
                if (rel.y < -6f) p.y += 16f; else if (rel.y > 10f) p.y -= 16f;
                _p[i] = p;
                var toCamV = cam - p;
                float dc = toCamV.magnitude;
                if (dc < 2.2f) { _v[b] = _v[b + 1] = _v[b + 2] = _v[b + 3] = p; continue; } // colado na lente: some
                var toCam = toCamV / dc;
                var side = Vector3.Cross(vdir, toCam).normalized;
                float s = _size[i], len = s * 5f;
                _v[b] = p - vdir * len; _v[b + 1] = p + side * s; _v[b + 2] = p + vdir * len; _v[b + 3] = p - side * s;
            }
            _mesh.vertices = _v;
            _mesh.bounds = new Bounds(cam, new Vector3(Box * 2.5f, 20f, Box * 2.5f));
        }

        private void OnDestroy()
        {
            if (Inst == this) Inst = null;
            if (!Underwater && GameDensity >= 0f)
            {
                RenderSettings.fogDensity = GameDensity;
                RenderSettings.fogColor = GameColor;
                if (RenderSettings.fogMode == FogMode.Linear) { RenderSettings.fogStartDistance = GameStart; RenderSettings.fogEndDistance = GameEnd; }
            }
            GameDensity = -1f;
            TintSky(0f);
            if (_snowGo) Destroy(_snowGo);
            if (_veilGo) Destroy(_veilGo);
        }
    }

    /// <summary>Guarda o fog que o jogo quer (padrao, por-do-sol, debaixo d'agua) para a nevasca misturar e devolver.</summary>
    [HarmonyPatch(typeof(ShaderManager), nameof(ShaderManager.SetFog))]
    internal static class P_BlizzardFog
    {
        private static void Postfix(FogState state)
        {
            Blizzard.Underwater = state == FogState.Underwater;
            GraveyardFog.OnGameFog();
            if (!Blizzard.Inst) return;
            Blizzard.GameDensity = RenderSettings.fogDensity;
            Blizzard.GameColor = RenderSettings.fogColor;
        }
    }
}
