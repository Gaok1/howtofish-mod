using System.Collections;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Lado cliente da Coruja-mae (eventos 2031 e 2070 a 2083). Como o resto da Coruja, sem marca no chao. Na troca o
    /// filhote nao explode: para no ar e chama a mae (clipe FilhoteChama do Astra, coruja_filhote_chama), foge chorando
    /// (coruja_filhote_chora) e se perde na nevoa que chega. Um piado gigante (coruja_mae_piado, grave, quase sem direcao)
    /// faz a tela tremer com ela ainda invisivel; depois ela aparece no horizonte e vem planando, com batidas de asa que
    /// se ouvem de longe (coruja_mae_chegada). As pistas dos ataques sao as dela, em tamanho de mae: geada correndo nas
    /// asas antes das penas, pena de gelo assobiando no ar, a cratera rachada das garras.
    /// O tamanho, a silhueta e a nevoa ficam na CorujaMae; aqui so os efeitos de cada evento.
    /// </summary>
    internal sealed partial class BossFx
    {
        public static int OwlPiados, OwlPenasVoando, OwlImpactos, OwlMaeChegou; // teste
        private static float _nextWhistle;

        /// <summary>Tremor sentido igual na ilha toda (o Shake comum some aos 80 m).</summary>
        private static void ShakeHere(float amount)
        {
            try
            {
                var p = Player.LocalPlayer;
                if (p && p.ScreenShake && p.Transform) p.ScreenShake.ShakeAt(p.Transform.position, 1, amount, 10f, 80f);
            }
            catch { }
        }

        // ------------------------------------------------------------------ troca

        public static int OwlChoros, OwlChegadas; // teste

        /// <summary>O filhote para e chama a mae (o som vem da folha, 2070): a nevoa comeca a chegar, sem estouro.</summary>
        private void OwlTroca(Creature boss, Vector3 a)
        {
            if (boss) Blizzard.Begin(boss);
        }

        /// <summary>O filhote chora fugindo (o som vem da folha, 2074): poucas penas soltas pelo caminho.</summary>
        private void OwlChoro(Creature boss, Vector3 a)
        {
            OwlChoros++;
            Vfx.Burst(a, Vfx.White, 4, 0.5f, 1.5f, 1.4f, 2.4f, 0.12f, 1.2f, false, 0.4f, 1.4f);
        }

        /// <summary>
        /// O piado gigante, com ela ainda invisivel no horizonte. O som e da folha (2072: coruja_mae_piado alto e quase sem
        /// direcao, ela e grande demais para soar de um ponto, com uma camada mais grave por baixo); aqui a tela treme e a
        /// nevoa da uma rajada.
        /// </summary>
        private void OwlPiado(Vector3 a)
        {
            OwlPiados++; // o vento ja esta baixo na linha do grito (Blizzard)
            ShakeHere(1600f);
            StartCoroutine(After(0.6f, () => ShakeHere(1200f)));
            StartCoroutine(After(1.6f, () => ShakeHere(700f)));
            Blizzard.Pulse(1f);
        }

        /// <summary>Ela aparece no horizonte e vem planando: as batidas das asas gigantes rolam de longe.</summary>
        private void OwlChegada(Creature boss, Vector3 a)
        {
            OwlChegadas++; // o som (coruja_mae_chegada, ouvido de longe) e da folha, 2075
            Blizzard.Pulse(0.5f);
        }

        /// <summary>A mae chega: estufa o peito, ruge, e o bater das asas solta um anel de neve no chao.</summary>
        private void OwlMaeChega(Creature boss, Vector3 a)
        {
            OwlMaeChegou++;
            if (!boss) return;
            var near = NearestPlayer(a);
            if (near) CorujaPose.Lock(boss, near.position, 2f);
            // o grito (folha, 2073: coruja_mae_rugido) sai no "rugido" do clipe MaeRugido (1,2 s); o bater das asas empurra
            // logo depois (servidor, 1,2 s)
            StartCoroutine(After(1.05f, () => Blizzard.Duck(0.95f, 0.47f))); // o vento abre espaco para o rugido
            StartCoroutine(After(1.15f, () => ShakeHere(1300f)));
            StartCoroutine(After(1.25f, () =>
            {
                var g = Ground(boss ? Center(boss) : a);
                Vfx.Ring(g, 2f, 30f, 0.9f, 2.5f, 1.4f, Vfx.White, false);
                Vfx.Ring(g, 1f, 22f, 0.7f, 1.2f, 0.8f, Vfx.Ice);
                for (int i = 0; i < 14; i++)
                {
                    float ang = i * Mathf.PI * 2f / 14f;
                    var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vfx.Jet(Ground(g + d * 6f) + Vector3.up * 0.4f, d + Vector3.up * 0.15f, 14f, Vfx.White, 4, 10f, 20f, 0.6f, 1.2f, 0.3f, 2f, false, 2.5f);
                }
            }));
        }

        // ------------------------------------------------------------------ Grito Colossal

        /// <summary>Grito da mae: inspira mais tempo, o vapor vem de mais longe, e a onda de geada corre ate 48 m.</summary>
        private void OwlGritoMae(Creature boss, Vector3 a, Vector3 b, float warn)
        {
            float w = (warn > 0f ? warn : 1.3f) + 0.1f;
            float secs = b.x > 0f ? b.x : 4.5f, radius = b.z > 0f ? b.z : 48f;
            // o estufar do peito dura 0,9 s: comeca de modo a soltar junto com o golpe
            StartCoroutine(After(Mathf.Max(0f, w - 0.9f), () => { if (boss) CorujaPose.Puff(boss); }));
            var near = NearestPlayer(a);
            if (near) CorujaPose.Lock(boss, near.position, w + 0.6f);
            StartCoroutine(BreathBig(boss, w));
            StartCoroutine(After(w, () => OwlScreamBig(boss, a, secs, radius)));
        }

        private IEnumerator BreathBig(Creature boss, float dur)
        {
            float size = CorujaMae.SizeOf(boss);
            for (float t = 0f; t < dur && boss; t += 0.04f)
            {
                var beak = OwlBeak(boss);
                var start = beak + Random.onUnitSphere * Random.Range(2.5f, 5f) * Mathf.Sqrt(size);
                float dist = (beak - start).magnitude;
                Vfx.Jet(start, beak - start, 4f, Vfx.White, 2, dist / 0.4f, dist / 0.32f, 0.3f, 0.36f, 0.2f, 0f, false, 2f);
                if (t > dur * 0.5f && Random.value < 0.4f) Vfx.Burst(beak, Vfx.Ice, 3, 0.5f, 2f, 0.2f, 0.35f, 0.12f, 0f, true, 0f, 1f);
                yield return new WaitForSeconds(0.04f);
            }
        }

        private void OwlScreamBig(Creature boss, Vector3 a, float slowSecs, float radius)
        {
            OwlScreams++;
            var pos = boss ? Center(boss) : a;
            var beak = boss ? OwlBeak(boss) : a;
            var fw = boss ? boss.transform.forward : Vector3.forward;
            for (int i = 0; i < 4; i++) StartCoroutine(GritoRun(beak, fw, i * 0.1f, 6f + i * 7f));
            ShakeHere(1400f);
            var gg = Ground(pos);
            Vfx.Ring(gg, 2f, radius, 0.9f, 2.2f, 1.6f, Vfx.Ice);
            Vfx.Ring(gg, 1f, radius * 0.65f, 0.8f, 1.2f, 0.8f, Vfx.White, false);
            Vfx.Jet(beak, fw + Vector3.down * 0.35f, 40f, Vfx.White, 40, 14f, 30f, 0.5f, 1.1f, 0.4f, 2f, false, 2.5f);
            Vfx.Flash(beak, Vfx.Ice, 60f, 0.4f, 14f);
            // a onda de geada corre pelo chao ate o fim do alcance e brota espinhos atras dela
            for (int i = 0; i < 70; i++)
            {
                float r = radius * Mathf.Sqrt(Random.Range(0.03f, 1f));
                float ang = Random.Range(0f, Mathf.PI * 2f);
                var p = gg + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                float h = Random.Range(0.8f, 2.2f), wd = Random.Range(0.35f, 0.6f), life = Random.Range(1.4f, 2.2f);
                Vfx.After(r / radius * 0.7f, () => Vfx.Spike(Ground(p), h, wd, life, Vfx.Ice));
            }
            foreach (var pl in PlayerManager.AlivePlayers)
                if (pl && pl.Transform && ScreamReaches(pos, pl, radius)) Encrust(pl.Transform.position, slowSecs);
            var me = Player.LocalPlayer;
            if (me && me.Transform && !(me.Dying && me.Dying.IsDead) && ScreamReaches(pos, me, radius))
            {
                BossForces.Slow(slowSecs, 0.5f);
                try { ModSounds.PlayAt("gelo_congela", me.Transform.position, 0.8f); } catch { }
            }
        }

        // ------------------------------------------------------------------ Vendaval de Penas

        /// <summary>Antes das penas: a geada corre pelas asas abertas, da raiz a ponta, e brilha no fim.</summary>
        private void OwlPenas(Creature boss, float warn)
        {
            if (!boss) return;
            var near = NearestPlayer(Center(boss));
            CorujaPose.Lock(boss, near ? near.position : Center(boss), warn + 1.8f);
            StartCoroutine(WingFrost(boss, warn));
        }

        private IEnumerator WingFrost(Creature boss, float warn)
        {
            float size = CorujaMae.SizeOf(boss);
            for (float t = 0f; t < warn && boss; t += 0.05f)
            {
                float k = t / warn;
                var c = Center(boss);
                var right = boss.transform.right;
                for (int s = -1; s <= 1; s += 2)
                {
                    var p = c + right * (s * Mathf.Lerp(0.3f, 2.2f, k) * size);
                    Vfx.Burst(p, Vfx.Ice, 2, 0.3f, 1.5f, 0.25f, 0.45f, 0.1f * Mathf.Sqrt(size), 0f, true, 0f, 1f);
                }
                yield return new WaitForSeconds(0.05f);
            }
            if (boss) Vfx.Flash(Center(boss), Vfx.Ice, 30f, 0.25f, 10f);
        }

        /// <summary>
        /// Uma pena de gelo da mae (2081): voa reta como a do servidor (mesma origem e velocidade), com rastro, e estilhaca
        /// no cenario. Quem foi atingido o servidor ja feriu; aqui e so a pena.
        /// </summary>
        private IEnumerator OwlPena(Vector3 a, Vector3 vel)
        {
            if (vel.sqrMagnitude < 1f) yield break;
            OwlPenasVoando++;
            var go = Make("fx_pena_mae");
            float scale = 2.5f;
            if (!go) { go = Make("fx_pena_gelo"); scale = 2.6f; }
            if (!go) yield break;
            go.transform.SetPositionAndRotation(a, Quaternion.LookRotation(vel.normalized));
            go.transform.localScale = Vector3.one * scale;
            if (Time.time >= _nextWhistle)
            {
                _nextWhistle = Time.time + 0.12f;
                ModSounds.PlayPitched("gelo_assobio", a, 0.8f, 0.85f, 20f, 160f);
            }
            float life = 160f / vel.magnitude;
            Vfx.Trail(go.transform, Vector3.zero, 0.35f, 0.25f, life, Vfx.Ice, true);
            var p = a;
            for (float t = 0f; t < life && go; t += Time.deltaTime)
            {
                var next = p + vel * Time.deltaTime;
                if (Physics.Linecast(p, next, out var hit, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                {
                    Vfx.Burst(hit.point, Vfx.Ice, 8, 2f, 7f, 0.3f, 0.7f, 0.14f, 12f, true, 0.6f);
                    Vfx.Burst(hit.point, Vfx.White, 6, 1f, 4f, 0.4f, 0.8f, 0.16f, 5f, false, 0.5f, 1.4f);
                    try { ModSounds.PlayAt("gelo_quebra", hit.point, 0.5f, AudioDistance.Medium); } catch { }
                    break;
                }
                p = next;
                go.transform.position = p;
                go.transform.Rotate(0f, 0f, 540f * Time.deltaTime, Space.Self); // gira em volta da raque
                yield return null;
            }
            if (go) Destroy(go);
        }

        // ------------------------------------------------------------------ Mergulho das Garras

        /// <summary>As garras cravam: cratera rachada, lascas de gelo brotando ate o raio de fora, neve para todo lado.</summary>
        private void OwlImpacto(Vector3 a, float core, float outer)
        {
            OwlImpactos++;
            var g = Ground(a);
            Shake(g, 2600f);
            Vfx.Ring(g, 1f, outer, 0.45f, 1.6f, 1.2f, Vfx.Ice);
            Vfx.Ring(g, 0.5f, core, 0.3f, 1.2f, 0.8f, Vfx.White, false);
            Vfx.Burst(g + Vector3.up * 0.5f, Vfx.White, 42, 6f, 18f, 0.6f, 1.4f, 0.4f, 8f, false, 0.7f, 1.5f);
            Vfx.Burst(g + Vector3.up, Vfx.Ice, 26, 6f, 16f, 0.4f, 0.9f, 0.22f, 16f, true, 0.8f);
            Vfx.Frost(g, outer, 6f, Vfx.Ice);
            Vfx.Flash(g + Vector3.up * 2f, Vfx.Ice, 40f, 0.3f, 12f);
            for (int i = 0; i < 26; i++)
            {
                float r = Mathf.Lerp(core * 0.6f, outer, Random.value);
                float ang = Random.Range(0f, Mathf.PI * 2f);
                var p = g + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                float h = Random.Range(1.2f, 2.8f), wd = Random.Range(0.5f, 0.85f), life = Random.Range(2.2f, 3.2f);
                Vfx.After(r / outer * 0.25f, () => Vfx.Spike(Ground(p), h, wd, life, Vfx.Ice, true, 28f));
            }
            var crater = Make("fx_garras_impacto");
            if (crater) StartCoroutine(Crater(crater, g, outer * 0.9f));
        }

        /// <summary>A marca das garras (modelo): as lascas brotam em 0,15 s, ficam 5 s e afundam.</summary>
        private IEnumerator Crater(GameObject go, Vector3 g, float r)
        {
            go.transform.SetPositionAndRotation(g + Vector3.up * 0.05f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            for (float t = 0f; t < 0.15f && go; t += Time.deltaTime)
            {
                go.transform.localScale = new Vector3(r, r * Mathf.SmoothStep(0f, 1f, t / 0.15f), r);
                yield return null;
            }
            if (!go) yield break;
            go.transform.localScale = Vector3.one * r;
            yield return new WaitForSeconds(5f);
            for (float t = 0f; t < 1f && go; t += Time.deltaTime)
            {
                go.transform.position = g + Vector3.up * (0.05f - 0.6f * t);
                go.transform.localScale = new Vector3(r, r * (1f - t), r);
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Ela decola das garras: as asas levantam uma roda de neve que empurra quem esta perto.</summary>
        private void OwlRajada(Vector3 a, float radius)
        {
            var g = Ground(a);
            Vfx.Ring(g, 2f, radius, 0.6f, 1.6f, 0.6f, Vfx.White, false);
            for (int i = 0; i < 12; i++)
            {
                float ang = i * Mathf.PI * 2f / 12f;
                var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vfx.Jet(Ground(g + d * 3f) + Vector3.up * 0.4f, d + Vector3.up * 0.2f, 15f, Vfx.White, 3, 10f, 18f, 0.5f, 1f, 0.3f, 2f, false, 2.5f);
            }
            Shake(g, 600f);
        }
    }
}
