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
    /// no ceu (com farelo de neve caindo dela) acima de onde vai cair e o vapor sendo puxado para o bico antes do Grito.
    /// A Coruja-mae (OwlFx.Mae.cs) usa os mesmos efeitos em tamanho de mae.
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
            float size = CorujaMae.SizeOf(boss);
            bool mae = size > 1.5f;
            float pass = len / (mae ? 40f : 34f) + 0.5f;
            CorujaPose.Lock(boss, a + d * (mae ? 40f : 14f), w + 0.2f);
            StartCoroutine(WindRun(a, d, w, mae ? 3.2f : 1f));
            StartCoroutine(SnowUnder(boss, w, pass, mae ? 3f : 1f));
            if (!boss) return;
            // geada nas pontas das asas (2,4 m no filhote; na mae as pontas ficam a ~19 m)
            float tip = 2.4f * size, wid = mae ? 0.55f : 0.4f; // na mae um fio fino de geada (a faixa larga parecia uma fita)
            StartCoroutine(After(w, () =>
            {
                if (!boss) return;
                Vfx.Trail(boss.transform, new Vector3(tip, 0.2f, 0f), wid, 0.5f, pass, Vfx.Ice, true);
                Vfx.Trail(boss.transform, new Vector3(-tip, 0.2f, 0f), wid, 0.5f, pass, Vfx.Ice, true);
            }));
        }

        /// <summary>
        /// Rajadas de neve rasteira saindo de baixo dela na direcao da passada: a unica pista da linha. 'big' > 1 (mae):
        /// faixa mais larga, rajadas maiores e ao longo dos primeiros 40 m da linha.
        /// </summary>
        private IEnumerator WindRun(Vector3 a, Vector3 d, float dur, float big = 1f)
        {
            for (float t = 0f; t < dur; t += 0.1f)
            {
                float k = t / dur;
                var off = UnityEngine.Random.insideUnitCircle * 2.5f * big;
                var along = big > 1f ? d * UnityEngine.Random.Range(0f, 40f) : Vector3.zero;
                var p = Ground(a + along + new Vector3(off.x, 0f, off.y)) + Vector3.up * 0.25f;
                int n = (k > 0.6f ? 3 : 2) * (big > 1f ? 2 : 1);
                Vfx.Jet(p, d + Vector3.up * 0.08f, 10f, Vfx.White, n, 7f * Mathf.Sqrt(big), 13f * Mathf.Sqrt(big), 0.5f, 0.9f, 0.09f * Mathf.Sqrt(big), 1.2f, false, 3.5f);
                yield return new WaitForSeconds(0.1f);
            }
        }

        /// <summary>Na passada ela voa rente ao chao e levanta neve por onde passa.</summary>
        private IEnumerator SnowUnder(Creature boss, float warn, float pass, float big = 1f)
        {
            float t = 0f, puff = 0f;
            while (t < warn + pass && boss && !boss.IsDead)
            {
                var g = Ground(boss.transform.position);
                if (t > warn && boss.transform.position.y - g.y < 6f * big)
                {
                    puff -= Time.deltaTime;
                    if (puff <= 0f)
                    {
                        puff = 0.06f;
                        if (big > 1f)
                        {
                            // a mae arrasta o chao inteiro embaixo das asas
                            var side = Vector3.Cross(Vector3.up, boss.transform.forward).normalized;
                            for (int i = -1; i <= 1; i++)
                                Vfx.Burst(Ground(boss.transform.position + side * (i * 6f * big)) + Vector3.up * 0.3f, Vfx.White, 5, 4f, 12f, 0.5f, 1.1f, 0.35f, 6f, false, 0.8f, 1.4f);
                        }
                        else Vfx.Burst(g + Vector3.up * 0.2f, Vfx.White, 4, 2f, 7f, 0.35f, 0.8f, 0.2f, 7f, false, 0.8f, 1.4f);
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
        /// fere) e deixa geada; a maior fica cravada 6 s e se quebra. 'scale' 1,6 = a do filhote; as da mae sao maiores e
        /// se formam mais alto.
        /// </summary>
        private IEnumerator IcicleSky(Vector3 g, float warn, float scale = 1.6f)
        {
            OwlIcicles++;
            const float fall = 0.42f;
            float big = scale / 1.6f, high = 14f + (scale - 1.6f) * 8f;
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
            var rest = g + Vector3.up * (1.0f * big); // 1,7 m x 1,6: a ponta fica enterrada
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
            Vfx.Ring(g, 0.3f, 2.6f * big, 0.35f, 0.35f, 0.25f, Vfx.Ice);
            Vfx.Frost(g, 2.3f * big, 5f, Vfx.Ice);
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
            float size = CorujaMae.SizeOf(boss);
            float w = size > 1.5f ? 0.5f : 0.3f, dur = size > 1.5f ? 3f : 1.4f;
            Vfx.Trail(boss.transform, new Vector3(1.5f * size, 0.3f, -0.4f * size), w, 0.35f, dur, Vfx.Ice, true);
            Vfx.Trail(boss.transform, new Vector3(-1.5f * size, 0.3f, -0.4f * size), w, 0.35f, dur, Vfx.Ice, true);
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
            if (!boss) return;
            float size = CorujaMae.SizeOf(boss);
            Vfx.Burst(Center(boss), Vfx.White, size > 1.5f ? 30 : 10, 2f * Mathf.Sqrt(size), 5f * Mathf.Sqrt(size), 0.8f, 1.3f, 0.18f * Mathf.Sqrt(size), 2.5f, false, 0.3f, 1.4f);
        }
    }

    /// <summary>
    /// Nevoa de tempestade da Coruja-mae, so no cliente local, e do AMBIENTE inteiro (direcao de arte do Astra:
    /// blender/bosses/DIRECAO_tempestade_mae.md; referencia aprovada: build/previews/coruja_mae_chegada_nevoa.mp4). Tudo
    /// sai de uma "linha" da tabela, fracionaria: 0 o filhote chamando, 1 o grito com ela invisivel, 2 a 5 ela chegando a
    /// 300/150/60/35 m (pela distancia horizontal ate a camera, so avancando), 6 a luta. De cada linha: vista do fog do
    /// mundo (RenderSettings, o mesmo do jogo: ilha, mar e o corpo dela somem juntos), cor do fog e do ceu, veu na tela,
    /// volume do vento, neve soprada na camera (sem fog) e planos de nevoa passando na frente da camera (folha
    /// nevoa_volume do Astra, na tela, por baixo do HUD). A nevoa engrossa desde o primeiro piado da troca; com ela
    /// chegando ainda se ve a sombra (CorujaMae); no rugido a tempestade fecha em 1,25 s ate ~3 m de vista e fica assim a
    /// luta toda. Sai em 3 s (a vista abre primeiro perto) quando ela morre, some ou o jogador se afasta (pela distancia:
    /// 250 m; 420 m enquanto ela chega), e devolve o fog e o ceu que o jogo tinha na hora (capturados no Begin e
    /// atualizados pelo SetFog do jogo). Debaixo d'agua nao mexe no fog e esconde a neve.
    /// </summary>
    internal sealed class Blizzard : MonoBehaviour
    {
        public static Blizzard Inst;
        public static int Started;
        public static float Peak, LastDensity;
        internal static float GameDensity = -1f, GameStart, GameEnd;
        internal static Color GameColor;
        internal static bool Underwater;

        // ------------------------------------------------------------------ tabela por linha (Astra)

        /// <summary>Vista do fog (m) por linha. A da chegada fica mais aberta que a do Astra para a sombra aparecer como no video aprovado.</summary>
        internal static readonly float[] RowVis = { 195f, 102f, 90f, 70f, 55f, 45f, 3f };
        // nevoa clara em todas as linhas, como no video aprovado: escurecer criava contraste e desenhava a silhueta dela de
        // longe ("ela tem que aparecer na sombra da nevoa")
        private static readonly Color[] RowFog = { Hex(0xD3E3EF), Hex(0xD0E0EC), Hex(0xCEDEEA), Hex(0xCCDCE8), Hex(0xCADAE6), Hex(0xC8D8E4), Hex(0xC6D6E2) };
        private static readonly Color[] RowSkyTop = { Hex(0xA9C3D8), Hex(0xC9DAE7), Hex(0xCEDEEA), Hex(0xCCDCE8), Hex(0xCADAE6), Hex(0xC8D8E4), Hex(0xC6D6E2) };
        // veu e planos na tela: metade da tabela do Astra (o usuario achou a nevoa "grudada na tela" forte demais)
        private static readonly float[] RowVeil = { 0.005f, 0.0125f, 0.0175f, 0.025f, 0.0325f, 0.04f, 0.06f };
        private static readonly float[] RowWind = { 0.14f, 0.085f, 0.29f, 0.43f, 0.56f, 0.68f, 0.85f };
        private static readonly float[] RowFlakes = { 95f, 215f, 330f, 520f, 780f, 990f, 1450f };
        private static readonly float[] RowFlakeSpeed = { 1.8f, 3.4f, 4.5f, 6f, 8f, 10f, 13f };
        private static readonly float[] RowStreak = { 0.025f, 0.04f, 0.05f, 0.07f, 0.10f, 0.13f, 0.17f };      // m
        private static readonly float[] RowStreakW = { 0.0065f, 0.0075f, 0.008f, 0.0085f, 0.0092f, 0.01f, 0.011f }; // m
        private static readonly float[] RowPlanes = { 3f, 6f, 8f, 10f, 12f, 14f, 18f };
        private static readonly float[] RowPlaneAlpha = { 0.045f, 0.085f, 0.105f, 0.13f, 0.15f, 0.17f, 0.215f };
        private static readonly float[] RowPlaneSpeed = { 1.2f, 2.3f, 2.8f, 3.6f, 4.4f, 5.2f, 6.6f };
        private static readonly float[] ArriveDist = { 300f, 150f, 60f, 35f }; // linhas 2 a 5
        private static readonly Color Flake = Hex(0xF7FCFF);

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        /// <summary>Valor da tabela na linha fracionaria 'row' (0 a 6), linear entre as linhas.</summary>
        private static float Row(float[] t, float row)
        {
            row = Mathf.Clamp(row, 0f, t.Length - 1);
            int i = Mathf.Min((int)row, t.Length - 2);
            return Mathf.Lerp(t[i], t[i + 1], row - i);
        }

        private static Color Row(Color[] t, float row)
        {
            row = Mathf.Clamp(row, 0f, t.Length - 1);
            int i = Mathf.Min((int)row, t.Length - 2);
            return Color.Lerp(t[i], t[i + 1], row - i);
        }

        // ------------------------------------------------------------------ estado

        public static float Level; // linha atual (teste)
        public static float Vis;   // vista atual do fog em metros (teste)
        public static float Mix;   // 0 fog do jogo .. 1 fog da tabela (entrada em 0,9 s, saida em 3 s) (teste)
        public static int FlakesShown, PlanesShown; // teste

        private Creature _boss;
        private float _k, _wind, _gust, _pulse, _level, _closeFrom = -1f, _closeT;
        private float _duck = 1f, _duckUntil, _duckLevel = 1f;
        private AudioSource _src;
        private UnityEngine.UI.Image _veil; // veu branco na tela, por baixo do HUD
        private GameObject _veilGo;

        // ceu (shader do jogo "SkyboxShader"): a base vai para a cor do fog, o topo para a cor da tabela, sol e lua somem
        private static readonly string[] SkyTop = { "_TopDayColor", "_TopNightColor" };
        private static readonly string[] SkyBottom = { "_BottomDayColor", "_BottomSunriseColor", "_BottomNightColor" };
        private static readonly string[] SkyGlow = { "_SunColor", "_MoonColor" };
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

        private void TintSky(float k, Color fog, Color top)
        {
            if (!_sky) return;
            foreach (var kv in _skyCols)
                _sky.SetColor(kv.Key, Color.Lerp(kv.Value, Array.IndexOf(SkyTop, kv.Key) >= 0 ? top : fog, k));
            foreach (var (n, to) in SkyFloat)
                if (_skyFloats.TryGetValue(n, out var v0)) _sky.SetFloat(n, Mathf.Lerp(v0, to, k));
        }

        public static void Begin(Creature boss)
        {
            bool fresh = !Inst;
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
            // quem chega no meio da luta recebe a tempestade direto
            if (fresh && Inst.Fighting) { Inst._level = 6f; Inst._closeFrom = 6f; Inst._closeT = 99f; }
            Plugin.L.LogInfo($"[coruja] nevoa da mae: fog {RenderSettings.fogMode} {GameDensity:0.0000}, ceu {(Inst._sky ? Inst._sky.shader.name : "nenhum")} ({Inst._skyCols.Count} cores), linha {Inst._level:0.0}");
        }

        public static bool Active => Inst && Inst._k > 0.05f;

        /// <summary>
        /// O vento abaixa por 'secs' s ate 'level' (ataque de 0,15 s, volta em 0,6 s): o rugido da mae passa por cima.
        /// O grito com ela invisivel ja tem o vento baixo na propria linha da tabela.
        /// </summary>
        public static void Duck(float secs, float level = 0.47f)
        {
            if (!Inst) return;
            Inst._duckUntil = Mathf.Max(Inst._duckUntil, Time.time + secs);
            Inst._duckLevel = level;
        }

        /// <summary>Rajada forte e breve (o piado da mae): veu e neve no maximo por um instante.</summary>
        public static void Pulse(float amount)
        {
            if (Inst) Inst._pulse = Mathf.Max(Inst._pulse, amount);
        }

        /// <summary>Quanto o fog atual deixa ver de algo a 'd' m (1 limpo, 0 sumido): mesma conta do fog do jogo.</summary>
        public static float FogSeen(float d)
        {
            if (!RenderSettings.fog) return 1f;
            switch (RenderSettings.fogMode)
            {
                case FogMode.ExponentialSquared: { float x = RenderSettings.fogDensity * d; return Mathf.Exp(-x * x); }
                case FogMode.Exponential: return Mathf.Exp(-RenderSettings.fogDensity * d);
                default: return Mathf.Clamp01((RenderSettings.fogEndDistance - d) / Mathf.Max(0.01f, RenderSettings.fogEndDistance - RenderSettings.fogStartDistance));
            }
        }

        /// <summary>Ate onde a nevoa vale para quem esta longe dela: 250 m, ou 420 m enquanto ela vem do horizonte.</summary>
        public static float Range(Creature boss)
        {
            byte mode = CorujaPose.ModeOf(boss);
            return CorujaPose.IsMae(boss) && (mode == CorujaPose.Hidden || mode == CorujaPose.Chegada) ? 420f : 250f;
        }

        /// <summary>A tempestade da luta: a mae ja chegou (nem escondida nem planando do horizonte) e esta viva.</summary>
        private bool Fighting => _boss && !_boss.IsDead && CorujaPose.IsMae(_boss)
                                 && CorujaPose.ModeOf(_boss) != CorujaPose.Hidden && CorujaPose.ModeOf(_boss) != CorujaPose.Chegada;

        private static float Dense(float vis)
        {
            switch (RenderSettings.fogMode)
            {
                case FogMode.ExponentialSquared: return 1.6f / vis;
                case FogMode.Exponential: return 2.5f / vis;
                default: return GameDensity;
            }
        }

        /// <summary>Vista (m) do fog que o jogo tinha (o mundo aberto pode ter outro).</summary>
        private static float GameVis()
        {
            switch (RenderSettings.fogMode)
            {
                case FogMode.ExponentialSquared: return GameDensity > 1e-5f ? 1.6f / GameDensity : 2000f;
                case FogMode.Exponential: return GameDensity > 1e-5f ? 2.5f / GameDensity : 2000f;
                default: return Mathf.Max(1f, GameEnd);
            }
        }

        /// <summary>Linha da tabela que a fase pede agora (so avanca na chegada; fecha a luta em 1,25 s).</summary>
        private void Advance(Transform cam, float dt)
        {
            if (!_boss || _boss.IsDead) return;
            if (!CorujaPose.IsMae(_boss))
            {
                // o filhote chama e foge: entra na linha 0 e, na fuga, chega perto da linha do grito
                _level = Mathf.MoveTowards(_level, 0.85f, dt / 9f);
                return;
            }
            byte mode = CorujaPose.ModeOf(_boss);
            if (mode == CorujaPose.Hidden) { _level = Mathf.MoveTowards(_level, 1f, dt); return; }
            if (mode == CorujaPose.Chegada)
            {
                float want = 2f;
                if (cam)
                {
                    var d3 = BossFx.Center(_boss) - cam.position;
                    float d = new Vector2(d3.x, d3.z).magnitude;
                    for (int i = 0; i < ArriveDist.Length - 1; i++)
                        if (d <= ArriveDist[i]) want = 2f + i + Mathf.Clamp01((ArriveDist[i] - d) / (ArriveDist[i] - ArriveDist[i + 1]));
                }
                // ao sair de escondida, chega na linha de 300 m em 0,65 s; depois so avanca (um passo para tras nao reabre o ceu)
                _level = Mathf.Max(_level, Mathf.MoveTowards(_level, want, dt / 0.65f));
                return;
            }
            // luta: do ponto em que estava ate a linha da luta em 1,25 s (o rugido coincide com a perda do horizonte)
            if (_closeFrom < 0f) { _closeFrom = Mathf.Min(_level, 5f); _closeT = 0f; }
            _closeT += dt;
            _level = Mathf.Lerp(_closeFrom, 6f, Mathf.SmoothStep(0f, 1f, _closeT / 1.25f));
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            var me = Player.LocalPlayer;
            float range = _boss ? Range(_boss) : 250f;
            bool on = _boss && !_boss.IsDead && me && me.Transform && (me.Transform.position - _boss.transform.position).sqrMagnitude < range * range;
            // entra em 0,9 s; sai em 3 s
            _k = Mathf.MoveTowards(_k, on ? 1f : 0f, dt / (on ? 0.9f : 3f));
            float k = Mathf.SmoothStep(0f, 1f, _k);
            Peak = Mathf.Max(Peak, _k);
            Mix = k;
            var camT = CorujaMae.PreviewEye ? CorujaMae.PreviewEye : (GameInfo.CurCamera ? GameInfo.CurCamera.transform : null);
            Advance(camT, dt);
            Level = _level;
            _pulse = Mathf.MoveTowards(_pulse, 0f, dt / 1.6f);

            // fog: a vista da linha (nunca mais aberta que a do jogo), misturada em escala log (a vista perto abre primeiro)
            float gameVis = GameVis();
            float rowVis = Mathf.Min(Row(RowVis, _level), gameVis);
            float vis = Mathf.Exp(Mathf.Lerp(Mathf.Log(gameVis), Mathf.Log(rowVis), k));
            Vis = vis;
            var fog = Row(RowFog, _level);
            if (!Underwater && GameDensity >= 0f)
            {
                if (RenderSettings.fogMode != FogMode.Linear) RenderSettings.fogDensity = Dense(vis);
                RenderSettings.fogColor = Color.Lerp(GameColor, fog, k);
                if (RenderSettings.fogMode == FogMode.Linear)
                {
                    RenderSettings.fogStartDistance = Mathf.Lerp(GameStart, 0.5f, k);
                    RenderSettings.fogEndDistance = Mathf.Lerp(GameEnd, vis * 1.2f, k);
                }
                LastDensity = RenderSettings.fogDensity;
            }
            TintSky(Underwater ? 0f : k, fog, Row(RowSkyTop, _level));

            if (_src)
            {
                bool ducked = Time.time < _duckUntil;
                _duck = Mathf.MoveTowards(_duck, ducked ? _duckLevel : 1f, dt / (ducked ? 0.15f : 0.6f));
                _src.volume = Row(RowWind, _level) * k * (Underwater ? 0.3f : 1f) * _duck;
                if (!_src.isPlaying && _k > 0.01f) _src.Play();
            }
            if (_veil) _veil.color = new Color(Snow.r, Snow.g, Snow.b, Underwater ? 0f : k * Row(RowVeil, _level) + 0.2f * _pulse * k);
            Flakes(camT, dt, k);
            Planes(camT, dt, k);
            Dome(camT, k);

            if (!on && _k <= 0f) Destroy(gameObject);
        }

        private static readonly Color Snow = new Color(0.84f, 0.89f, 0.94f);

        // ------------------------------------------------------------------ ceu na cor do fog (luta)

        private GameObject _dome;
        private Mesh _domeMesh;
        private Material _domeMat;
        public static float DomeAlpha; // teste

        /// <summary>
        /// Do grito em diante, uma esfera de 200 m em volta da camera na cor exata do fog (sem fog, sem luz), desenhada so
        /// onde nao ha nada mais perto (o ceu e o que esta alem): o ceu do jogo tem brilho e degrade proprios e o corpo
        /// dela, que pega o fog inteiro, aparecia contra ele. Com o ceu da mesma cor ela se disfarca na nevoa chegando e
        /// na luta (so o vulto das asas, perto, e os olhos).
        /// </summary>
        private void Dome(Transform camT, float k)
        {
            float a = camT && !Underwater && !CorujaMae.QaClear ? k * Mathf.SmoothStep(0f, 1f, _level - 0.85f) : 0f;
            DomeAlpha = a;
            if (a < 0.003f) { if (_dome) _dome.SetActive(false); return; }
            if (!_dome)
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (!sh || !sh.isSupported) return;
                _domeMat = new Material(sh) { name = "Ceu da nevasca", renderQueue = 2990 };
                _domeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _domeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _domeMat.SetInt("_ZWrite", 0);
                _domeMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                _domeMat.SetInt("_Cull", 0);
                var prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _domeMesh = Object.Instantiate(prim.GetComponent<MeshFilter>().sharedMesh);
                Object.Destroy(prim);
                var white = new Color32[_domeMesh.vertexCount];
                for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
                _domeMesh.colors32 = white; // o shader multiplica pela cor de vertice
                _dome = new GameObject("ArqNevascaCeu");
                Object.DontDestroyOnLoad(_dome);
                _dome.AddComponent<MeshFilter>().sharedMesh = _domeMesh;
                var mr = _dome.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _domeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _dome.SetActive(true);
            _dome.transform.SetPositionAndRotation(camT.position, Quaternion.identity);
            _dome.transform.localScale = Vector3.one * 400f; // raio de 200 m (a esfera do Unity tem raio 0,5)
            var c = RenderSettings.fogColor;
            c.a = a;
            _domeMat.SetColor("_Color", c);
        }

        // ------------------------------------------------------------------ neve soprada (em volta da camera, sem fog)

        private const int N = 1500;
        private const float Near0 = 1.4f, Deep = 8f; // os tracos ficam de 1,4 a 8 m da camera
        private GameObject _snowGo;
        private Mesh _mesh;
        private Material _snowMat;
        private readonly Vector3[] _p = new Vector3[N];
        private readonly float[] _size = new float[N], _spd = new float[N], _fall = new float[N], _alpha = new float[N];
        private Vector3[] _v;
        private Color[] _c;
        private bool _seeded;

        private void Start()
        {
            try
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (sh && sh.isSupported)
                {
                    _snowMat = new Material(sh) { name = "Neve da nevasca", renderQueue = 3070 };
                    _snowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _snowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _snowMat.SetInt("_ZWrite", 0);
                    _snowMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                    _snowMat.SetInt("_Cull", 0);
                    _snowMat.SetColor("_Color", Color.white);
                    _snowGo = Vfx.MeshObject("ArqNeve", out _mesh);
                    Object.DontDestroyOnLoad(_snowGo);
                    _snowGo.GetComponent<MeshRenderer>().sharedMaterial = _snowMat;
                    _v = new Vector3[N * 4];
                    _c = new Color[N * 4];
                    var tri = new int[N * 6];
                    for (int i = 0; i < N; i++)
                    {
                        int b = i * 4, t = i * 6;
                        tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2; tri[t + 3] = b; tri[t + 4] = b + 2; tri[t + 5] = b + 3;
                        _size[i] = UnityEngine.Random.Range(0.55f, 1.25f);
                        _spd[i] = UnityEngine.Random.Range(0.74f, 1.26f);
                        _fall[i] = UnityEngine.Random.Range(0.11f, 0.32f);
                        _alpha[i] = UnityEngine.Random.Range(0.19f, 0.76f);
                    }
                    _mesh.vertices = _v;
                    _mesh.colors = _c;
                    _mesh.triangles = tri;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] nevasca neve: " + e.Message); }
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

        /// <summary>
        /// Tracos de neve de 1,4 a 8 m da camera, carregados pelo vento (que gira devagar), sem fog (Internal-Colored): na
        /// tempestade de 3 m eles sao o que se move na frente de quem esta dentro dela. Quantidade, velocidade e tamanho da
        /// linha da tabela; alfa por floco caindo ate 55% a 8 m.
        /// </summary>
        private void Flakes(Transform camT, float dt, float k)
        {
            if (!_snowGo) return;
            bool show = camT && !Underwater && k > 0.01f && !CorujaMae.QaClear;
            _snowGo.SetActive(show);
            if (!show) { FlakesShown = 0; return; }
            var cam = camT.position;
            if (!_seeded)
            {
                _seeded = true;
                for (int i = 0; i < N; i++)
                    _p[i] = cam + new Vector3(UnityEngine.Random.Range(-Deep, Deep), UnityEngine.Random.Range(-3f, 5f), UnityEngine.Random.Range(-Deep, Deep));
            }
            _wind += dt * 4f;
            _gust = Mathf.SmoothStep(0f, 1f, Mathf.PerlinNoise(Time.time * 0.45f, 0.7f));
            var wdir = Quaternion.Euler(0f, _wind, 0f) * Vector3.forward;
            float speed = Row(RowFlakeSpeed, _level) * Mathf.Lerp(0.85f, 1.15f, _gust) * (1f + _pulse);
            float len0 = Row(RowStreak, _level), wid0 = Row(RowStreakW, _level);
            int count = Mathf.RoundToInt(Mathf.Min(N, Row(RowFlakes, _level) * k * (1f + 0.5f * _pulse)));
            FlakesShown = count;
            for (int i = 0; i < N; i++)
            {
                int b = i * 4;
                if (i >= count) { _v[b] = _v[b + 1] = _v[b + 2] = _v[b + 3] = cam; continue; }
                float lat = speed * _spd[i];
                var vel = wdir * lat + Vector3.down * (1.4f + _fall[i] * lat);
                var p = _p[i] + vel * dt;
                var rel = p - cam;
                if (rel.x > Deep) p.x -= 2f * Deep; else if (rel.x < -Deep) p.x += 2f * Deep;
                if (rel.z > Deep) p.z -= 2f * Deep; else if (rel.z < -Deep) p.z += 2f * Deep;
                if (rel.y < -3f) p.y += 8f; else if (rel.y > 5f) p.y -= 8f;
                _p[i] = p;
                var toCamV = cam - p;
                float dc = toCamV.magnitude;
                if (dc < Near0 || dc > Deep * 1.2f) { _v[b] = _v[b + 1] = _v[b + 2] = _v[b + 3] = p; continue; }
                var vdir = vel.normalized;
                var side = Vector3.Cross(vdir, toCamV / dc).normalized;
                float len = len0 * _size[i] * 0.5f, wid = wid0 * _size[i] * 0.5f;
                _v[b] = p - vdir * len; _v[b + 1] = p + side * wid; _v[b + 2] = p + vdir * len; _v[b + 3] = p - side * wid;
                var col = Flake;
                col.a = _alpha[i] * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((dc - Near0) / (Deep - Near0)));
                _c[b] = _c[b + 1] = _c[b + 2] = _c[b + 3] = col;
            }
            _mesh.vertices = _v;
            _mesh.colors = _c;
            _mesh.bounds = new Bounds(cam, new Vector3(Deep * 2.5f, 12f, Deep * 2.5f));
        }

        // ------------------------------------------------------------------ planos de nevoa na frente da camera (tela)

        private const int PlaneN = 18;
        private readonly UnityEngine.UI.RawImage[] _planes = new UnityEngine.UI.RawImage[PlaneN];
        private readonly float[] _pz = new float[PlaneN], _px = new float[PlaneN], _py = new float[PlaneN], _pw = new float[PlaneN], _ph = new float[PlaneN], _pv = new float[PlaneN];
        private readonly int[] _pc = new int[PlaneN];
        private int _shapes = 6, _wispCells;
        private bool _planesMade;

        /// <summary>
        /// Ate 18 planos da folha nevoa_volume do Astra, cada um a uma distancia z (2,6 a 6,2 m) na frente da camera, de
        /// 2,2 a 3,4 z de largura, andando da esquerda para a direita e caindo um pouco; reciclados fora do quadro. Feitos
        /// na tela (por baixo do veu e do HUD), entao nao pegam o fog uma segunda vez. Quantos, opacidade e velocidade da
        /// linha da tabela.
        /// </summary>
        private void Planes(Transform camT, float dt, float k)
        {
            bool show = camT && !Underwater && k > 0.01f && !CorujaMae.QaClear && _veilGo;
            if (!_planesMade && show) MakePlanes();
            int want = show ? Mathf.RoundToInt(Row(RowPlanes, _level)) : 0;
            float alpha = Row(RowPlaneAlpha, _level) * k, speed = Row(RowPlaneSpeed, _level);
            var cam = camT ? camT.GetComponent<Camera>() : null;
            float vfov = cam ? cam.fieldOfView : 70f, aspect = cam ? cam.aspect : 16f / 9f;
            float th = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), tw = th * aspect;
            PlanesShown = 0;
            for (int i = 0; i < PlaneN; i++)
            {
                var img = _planes[i];
                if (!img) continue;
                bool on = i < want;
                img.enabled = on;
                if (!on) continue;
                PlanesShown++;
                float z = _pz[i];
                _px[i] += speed * _pv[i] * dt;
                _py[i] -= 0.12f * speed * _pv[i] * dt;
                if (_px[i] > 2.3f * z) { _px[i] = -2.3f * z; _py[i] = UnityEngine.Random.Range(-0.63f, 0.63f) * z; }
                if (_py[i] < -1.2f * z) _py[i] = 1.2f * z;
                // metros na distancia z -> fracao da tela
                float sx = _px[i] / (z * tw), sy = _py[i] / (z * th);
                float w = _pw[i] * z / (z * tw), h = _ph[i] * z / (z * th);
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0.5f + 0.5f * (sx - w * 0.5f), 0.5f + 0.5f * (sy - h * 0.5f));
                rt.anchorMax = new Vector2(0.5f + 0.5f * (sx + w * 0.5f), 0.5f + 0.5f * (sy + h * 0.5f));
                img.color = new Color(1f, 1f, 1f, alpha);
            }
        }

        private void MakePlanes()
        {
            _planesMade = true;
            try
            {
                var tex = CorujaMae.FogAtlas(out _shapes, out _wispCells);
                int lv = CorujaMae.Levels - 1; // a linha de opacidade cheia da folha
                for (int i = 0; i < PlaneN; i++)
                {
                    var img = new GameObject("plano" + i).AddComponent<UnityEngine.UI.RawImage>();
                    img.transform.SetParent(_veilGo.transform, false);
                    img.transform.SetAsFirstSibling(); // o veu fica por cima
                    img.raycastTarget = false;
                    img.texture = tex;
                    // celulas em ciclo: quatro massas para dois fiapos
                    int c = _shapes >= 6 ? (i % 6 < 4 ? i % 6 % (_shapes - _wispCells) : (_shapes - _wispCells) + (i % 6 - 4) % Mathf.Max(1, _wispCells)) : i % _shapes;
                    _pc[i] = c;
                    img.uvRect = new Rect((float)c / _shapes, (float)lv / CorujaMae.Levels, 1f / _shapes, 1f / CorujaMae.Levels);
                    var rt = img.rectTransform; rt.offsetMin = rt.offsetMax = Vector2.zero;
                    _pz[i] = UnityEngine.Random.Range(2.6f, 6.2f);
                    _pw[i] = UnityEngine.Random.Range(2.2f, 3.4f);
                    _ph[i] = UnityEngine.Random.Range(0.85f, 1.6f);
                    _pv[i] = UnityEngine.Random.Range(0.78f, 1.18f);
                    _px[i] = UnityEngine.Random.Range(-2.3f, 2.3f) * _pz[i];
                    _py[i] = UnityEngine.Random.Range(-0.63f, 0.63f) * _pz[i];
                    img.enabled = false;
                    _planes[i] = img;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] nevasca planos: " + e.Message); }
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
            TintSky(0f, Snow, Snow);
            if (_snowGo) Destroy(_snowGo);
            if (_mesh) Destroy(_mesh);
            if (_snowMat) Destroy(_snowMat);
            if (_veilGo) Destroy(_veilGo);
            if (_dome) Destroy(_dome);
            if (_domeMesh) Destroy(_domeMesh);
            if (_domeMat) Destroy(_domeMat);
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
