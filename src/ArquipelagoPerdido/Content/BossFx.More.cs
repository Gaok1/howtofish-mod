using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Lado cliente da Coruja-das-Neves (2000) e do Megalodon (3000), mais o empurrao comum (1900).
    /// Mesma regra do resto do BossFx: aqui so se desenha e se mexe no PROPRIO jogador; o dano e do servidor.
    /// </summary>
    internal sealed partial class BossFx
    {
        public const int Empurrao = 1900;
        public const int CorRasante = 2010, CorChuva = 2020, CorGrito = 2030, CorGarras = 2040, CorFase2 = 2050;
        public const int MegBoteAviso = 3010, MegBoteQueda = 3011, MegMordidaAviso = 3020, MegMordidaPegou = 3021,
                         MegIscas = 3030, MegRugido = 3040, MegInvoca = 3041, MegFuria = 3050;

        public const float GritoRaio = 16f;

        // ------------------------------------------------------------------ servidor

        /// <summary>Servidor: empurra um jogador (o cliente dele aplica; ver BossForces).</summary>
        public static void Push(Creature boss, Player p, Vector3 v)
        {
            if (!p || !p.Transform) return;
            Send(boss, Empurrao, p.Transform.position, v);
        }

        /// <summary>Regra do Grito Gelido, igual no servidor (dano) e no cliente (lentidao): ate 16 m no plano e sem parede no meio.</summary>
        public static bool ScreamReaches(Vector3 from, Player p)
        {
            if (!p || !p.Transform) return false;
            var head = p.Transform.position + Vector3.up * 1.4f;
            var d = head - from;
            d.y = 0f;
            if (d.magnitude > GritoRaio) return false;
            try { return !Physics.Linecast(from, head, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore); }
            catch { return true; }
        }

        /// <summary>
        /// Centro da ilha onde a luta acontece. Numa ilha do mod vale a posicao da propria ilha: o Island.IslandPos do
        /// jogo pode estar com a ilha anterior.
        /// </summary>
        public static Vector3 IslandCenter(Vector3 near)
        {
            try
            {
                var d = Islands.ModIslands.CurDef;
                if (d != null && OnlineIslandManager.Instance && Islands.ModIslands.IsMod(OnlineIslandManager.CurIsland))
                    return new Vector3(d.WorldPos.x, WaterManager.WaterHeight, d.WorldPos.z);
            }
            catch { }
            return Island.GetClosestIslandPos(near);
        }

        // ------------------------------------------------------------------ nariz e boca (Megalodon)

        private static readonly Dictionary<int, float> Nose = new Dictionary<int, float>();

        /// <summary>Distancia do centro de massa ate a ponta do nariz (pelos colisores do corpo; +Z e o nariz).</summary>
        public static float NoseDist(Creature c)
        {
            if (!c) return 0f;
            int id = c.GetInstanceID();
            if (Nose.TryGetValue(id, out var d)) return d;
            d = 4f;
            try
            {
                var com = Center(c);
                var fw = c.Rig ? c.Rig.transform.forward : c.transform.forward;
                float best = 0f;
                foreach (var col in c.GetComponentsInChildren<Collider>())
                {
                    if (!col || col.isTrigger || !col.enabled) continue;
                    var far = col.ClosestPoint(com + fw * 200f);
                    best = Mathf.Max(best, Vector3.Dot(far - com, fw));
                }
                if (best > 0.5f) d = best;
            }
            catch { }
            if (Nose.Count > 32) Nose.Clear();
            Nose[id] = d;
            return d;
        }

        /// <summary>Ponto da boca: um pouco atras da ponta do nariz.</summary>
        public static Vector3 Mouth(Creature c)
        {
            if (!c) return Vector3.zero;
            var fw = c.Rig ? c.Rig.transform.forward : c.transform.forward;
            return Center(c) + fw * Mathf.Max(1f, NoseDist(c) - 1f);
        }

        // ------------------------------------------------------------------ recepcao (todos)

        private static bool LocalNear(Vector3 a, float radius)
        {
            var p = Player.LocalPlayer;
            if (!p || !p.Transform || (p.Dying && p.Dying.IsDead)) return false;
            return (p.Transform.position - a).sqrMagnitude < radius * radius;
        }

        private static Transform NearestPlayer(Vector3 a)
        {
            Transform best = null;
            float bd = float.MaxValue;
            foreach (var p in PlayerManager.AlivePlayers)
            {
                if (!p || !p.Transform) continue;
                float d = (p.Transform.position - a).sqrMagnitude;
                if (d < bd) { bd = d; best = p.Transform; }
            }
            return best;
        }

        private void OnEventMore(Creature boss, int code, Vector3 a, Vector3 b, float warn)
        {
            switch (code)
            {
                case Empurrao:
                    if (LocalNear(a, 3f)) BossForces.Push(b);
                    break;

                // ---------------------------------------------------------- Coruja
                case CorRasante:
                {
                    var d = new Vector3(b.x, 0f, b.z);
                    float len = d.magnitude;
                    if (len < 1f) break;
                    d /= len;
                    float w = warn > 0f ? warn : 1.2f;
                    Strip("fx_faixa_rasante", a, d, 6f, len, w + len / 34f * 0.7f);
                    StartCoroutine(ShadowRun(boss, w, len / 34f + 0.5f));
                    if (boss)
                    {
                        // riscos de vento gelado saindo das pontas das asas, so durante a passada
                        float pass = len / 34f + 0.4f;
                        StartCoroutine(After(w, () =>
                        {
                            if (!boss) return;
                            Vfx.Trail(boss.transform, new Vector3(2.4f, 0.2f, 0f), 0.45f, 0.45f, pass, Vfx.Ice, true);
                            Vfx.Trail(boss.transform, new Vector3(-2.4f, 0.2f, 0f), 0.45f, 0.45f, pass, Vfx.Ice, true);
                        }));
                    }
                    break;
                }
                case CorChuva:
                {
                    var g = Ground(a);
                    float w = warn > 0f ? warn : 1.0f;
                    Warn("fx_aviso_gelo", g, 2.2f, w, null);
                    StartCoroutine(StalactiteRun(g, w));
                    break;
                }
                case CorGrito:
                {
                    float w = (warn > 0f ? warn : 0.8f) + 0.1f; // golpe aos 0,9 s (clipe Grito)
                    Warn("fx_aviso_gelo", Ground(a), GritoRaio, w, boss ? boss.transform : null);
                    float secs = b.x > 0f ? b.x : 3.5f, factor = b.z > 0f ? b.z : 0.5f;
                    StartCoroutine(After(w, () => Scream(boss, a, secs, factor)));
                    break;
                }
                case CorGarras:
                    Warn("fx_aviso_impacto", Ground(a), 2.5f, warn > 0f ? warn : 1.0f, NearestPlayer(a));
                    break;
                case CorFase2:
                {
                    Shake(Center(boss), 800f);
                    Vfx.Flash(Center(boss), Vfx.Ice, 45f, 0.5f, 12f);
                    // ao fim do giro: nova de gelo em volta dela
                    StartCoroutine(After(2.5f, () =>
                    {
                        var c = Center(boss);
                        var g = Ground(c);
                        Vfx.Ring(g, 1f, 20f, 0.8f, 1.2f, 1.0f, Vfx.Ice);
                        Vfx.Burst(c, Vfx.White, 26, 6f, 16f, 0.6f, 1.3f, 0.2f, 4f, false, 0.1f, 1.5f);
                        Vfx.Burst(c, Vfx.Ice, 14, 8f, 18f, 0.5f, 1.0f, 0.16f, 6f, true, 0.1f);
                        Vfx.Flash(c, Vfx.Ice, 50f, 0.35f, 16f);
                    }));
                    break;
                }

                // ---------------------------------------------------------- Megalodon
                case MegBoteAviso:
                {
                    var g = Ground(a);
                    float w = warn > 0f ? warn : 1.3f;
                    Warn("fx_aviso_impacto", g, 8f, w, null);
                    for (int i = 0; i < 4; i++)
                    {
                        var off = new Vector3(UnityEngine.Random.Range(-4f, 4f), 0f, UnityEngine.Random.Range(-4f, 4f));
                        StartCoroutine(After(0.1f + (w - 0.2f) * i / 4f, () =>
                        {
                            Pulse("fx_respingo", g + off, 0.8f, 0.5f);
                            // bolhas subindo: a agua "ferve" onde ele vai sair
                            Vfx.Burst(g + off, Vfx.Foam, 6, 0.5f, 2.5f, 0.4f, 0.8f, 0.22f, -2f, false, 1f, 1f);
                            Vfx.Ring(g + off, 0.2f, 1.8f, 0.5f, 0.2f, 0.12f, Vfx.Foam, false);
                        }));
                    }
                    StartCoroutine(After(w, () =>
                    {
                        Pulse("fx_respingo", g, 6f, 0.9f);
                        try { VFXManager.Play("WaterExplosion", g, Vector3.zero); } catch { }
                        Vfx.Splash(g, 2.8f);
                        Shake(g, 900f);
                    }));
                    MegFin.Of(boss)?.Sink();
                    break;
                }
                case MegBoteQueda:
                {
                    var p = Ground(a);
                    Shockwave(p, 13f);
                    Pulse("fx_respingo", p, 6f, 0.8f);
                    try { VFXManager.Play("WaterExplosion", p, Vector3.zero); } catch { }
                    Vfx.Splash(p, 3.2f);
                    Vfx.Ring(p, 1f, 13f, 0.55f, 1.3f, 1.0f, Vfx.Foam, false);
                    Shake(p, 2000f);
                    break;
                }
                case MegMordidaAviso:
                {
                    var d = new Vector3(b.x, 0f, b.z);
                    float len = d.magnitude;
                    if (len < 1f) break;
                    d /= len;
                    float w = warn > 0f ? warn : 0.9f;
                    Strip("fx_faixa_rasante", a, d, 7f, len, w + 0.9f);
                    MegFin.Of(boss)?.Sink();
                    if (boss && boss.Rig)
                    {
                        float nose = NoseDist(boss);
                        StartCoroutine(After(w, () =>
                        {
                            if (!boss || !boss.Rig) return;
                            // esteira em V na linha d'agua e borrifo no focinho enquanto ele corta a agua
                            Vfx.Trail(boss.Rig.transform, new Vector3(0f, 0f, nose * 0.6f), 7f, 1.6f, 2.2f, Vfx.Foam, false, true);
                            StartCoroutine(SprayRun(boss, 2.0f));
                        }));
                    }
                    break;
                }
                case MegMordidaPegou:
                    Shake(a, 700f);
                    Vfx.Burst(a + Vector3.up * 0.8f, Vfx.Red, 12, 3f, 9f, 0.4f, 0.9f, 0.14f, 14f, false, 0.7f);
                    Vfx.Splash(Ground(a), 1.2f);
                    if (LocalNear(a, 3.5f)) BossForces.Drag(boss, b.x > 0f ? b.x : 1.2f);
                    break;
                case MegIscas:
                    MegFin.Of(boss)?.Fakes(NearestPlayer(a), b.x > 0f ? b.x : 4f);
                    break;
                case MegRugido:
                {
                    Shake(a, 1000f);
                    var fw = boss && boss.Rig ? boss.Rig.transform.forward : Vector3.forward;
                    StartCoroutine(GritoRun(a, fw, 0.1f, 5f));
                    StartCoroutine(GritoRun(a, fw, 0.25f, 8f));
                    Vfx.Splash(Ground(a), 1.6f);
                    Vfx.Ring(Ground(a), 1f, 14f, 0.7f, 0.9f, 0.5f, Vfx.Foam, false);
                    MegFin.Of(boss)?.Sink();
                    break;
                }
                case MegInvoca:
                {
                    var g = Ground(a);
                    Pulse("fx_respingo", g, 1.1f, 0.5f);
                    try { VFXManager.Play("WaterSplash", g, Vector3.zero); } catch { }
                    Vfx.Splash(g, 0.6f);
                    break;
                }
                case MegFuria:
                    Shake(Center(boss), 1200f);
                    Vfx.Flash(Center(boss) + Vector3.up * 3f, Vfx.Red, 50f, 0.6f, 12f);
                    // ele se debate girando: a agua espirra em volta ate a onda final
                    for (int i = 0; i < 6; i++)
                    {
                        float at = 0.3f + i * 0.4f;
                        StartCoroutine(After(at, () =>
                        {
                            var o = new Vector3(UnityEngine.Random.Range(-6f, 6f), 0f, UnityEngine.Random.Range(-6f, 6f));
                            Vfx.Splash(Ground(Center(boss) + o), 1.5f);
                        }));
                    }
                    StartCoroutine(After(2.6f, () =>
                    {
                        var c = Ground(Center(boss));
                        Shockwave(c, 16f);
                        Vfx.Ring(c, 1f, 18f, 0.7f, 1.5f, 1.3f, Vfx.Red);
                        Vfx.Splash(c, 3f);
                        Vfx.Flash(c + Vector3.up * 2f, Vfx.Red, 55f, 0.4f, 16f);
                        Shake(c, 1500f);
                    }));
                    break;
            }
        }

        // ------------------------------------------------------------------ efeitos

        /// <summary>Faixa de aviso no chao (rasante, investida): comeca em 'start' e vai 'len' metros em 'dir'.</summary>
        private void Strip(string model, Vector3 start, Vector3 dir, float width, float len, float dur)
        {
            var go = Make(model);
            if (!go) return;
            NoGlow(go);
            var mid = Ground(start + dir * (len * 0.5f));
            go.transform.position = mid + Vector3.up * 0.1f;
            go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            go.transform.localScale = new Vector3(width, 1f, len);
            StartCoroutine(StripRun(go, width, len, dur));
        }

        private IEnumerator StripRun(GameObject go, float width, float len, float dur)
        {
            float t = 0f;
            while (t < dur && go)
            {
                float hz = t > dur * 0.5f ? 6f : 3f;
                float s = (Mathf.Repeat(t * hz, 1f) < 0.5f) ? 1f : 1.06f;
                go.transform.localScale = new Vector3(width * s, 1f, len);
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Sombra da coruja no chao, por baixo dela, durante o rasante.</summary>
        private IEnumerator ShadowRun(Creature boss, float warn, float pass)
        {
            var go = Make("fx_sombra_rasante");
            if (!go) yield break;
            NoGlow(go);
            go.transform.localScale = Vector3.one * 7f;
            float t = 0f, puff = 0f;
            while (t < warn + pass && go && boss && !boss.IsDead)
            {
                var fw = boss.transform.forward; fw.y = 0f;
                var g = Ground(boss.transform.position);
                go.transform.position = g + Vector3.up * 0.05f;
                if (fw.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(fw.normalized, Vector3.up);
                // na passada ela voa rente ao chao e levanta neve por onde passa
                if (t > warn && boss.transform.position.y - g.y < 6f)
                {
                    puff -= Time.deltaTime;
                    if (puff <= 0f)
                    {
                        puff = 0.07f;
                        Vfx.Burst(g + Vector3.up * 0.2f, Vfx.White, 3, 2f, 6f, 0.35f, 0.7f, 0.2f, 7f, false, 0.8f, 1.4f);
                    }
                }
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Borrifo de espuma no focinho do Megalodon enquanto ele corta a agua na investida.</summary>
        private IEnumerator SprayRun(Creature boss, float dur)
        {
            float t = 0f, next = 0f;
            var last = boss ? Center(boss) : Vector3.zero;
            while (t < dur && boss && !boss.IsDead)
            {
                next -= Time.deltaTime;
                var c = Center(boss);
                float speed = (c - last).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                last = c;
                if (next <= 0f && speed > 6f)
                {
                    next = 0.08f;
                    var m = Mouth(boss);
                    float wy;
                    try { wy = WaterManager.GetWaterHeight(m); } catch { wy = WaterManager.WaterHeight; }
                    if (m.y < wy + 2.5f)
                    {
                        m.y = wy + 0.2f;
                        Vfx.Burst(m, Vfx.Foam, 4, 4f, 9f, 0.35f, 0.7f, 0.3f, 15f, false, 0.85f, 1.6f);
                    }
                }
                t += Time.deltaTime;
                yield return null;
            }
        }

        /// <summary>Estalactite: cai nos ultimos 0,45 s do aviso e fica cravada 6 s (so visual).</summary>
        private IEnumerator StalactiteRun(Vector3 g, float warn)
        {
            const float fall = 0.45f, scale = 1.6f;
            if (warn > fall) yield return new WaitForSeconds(warn - fall);
            var go = Make("fx_estalactite");
            if (!go) yield break;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // ponta (+Z) para baixo
            go.transform.localScale = Vector3.one * scale;
            var top = g + Vector3.up * 14f;
            var rest = g + Vector3.up * 1.0f; // 1,7 m x 1,6: a ponta fica enterrada
            float t = 0f;
            while (t < fall && go)
            {
                float k = t / fall;
                go.transform.position = Vector3.Lerp(top, rest, k * k);
                t += Time.deltaTime;
                yield return null;
            }
            if (!go) yield break;
            go.transform.position = rest;
            Shake(g, 300f);
            // crava: lascas de gelo, neve e uma onda de geada no chao
            Vfx.Burst(g + Vector3.up * 0.3f, Vfx.Ice, 10, 4f, 10f, 0.4f, 0.9f, 0.16f, 15f, true, 0.8f);
            Vfx.Burst(g + Vector3.up * 0.2f, Vfx.White, 8, 2f, 6f, 0.4f, 0.8f, 0.22f, 8f, false, 0.7f, 1.4f);
            Vfx.Ring(g, 0.3f, 2.2f, 0.3f, 0.3f, 0.3f, Vfx.Ice);
            Vfx.Flash(g + Vector3.up, Vfx.Ice, 9f, 0.2f, 5f);
            yield return new WaitForSeconds(6f);
            if (go) Vfx.Burst(go.transform.position, Vfx.Ice, 8, 2f, 6f, 0.4f, 0.8f, 0.18f, 14f, false, 0.6f);
            t = 0f;
            while (t < 0.4f && go)
            {
                go.transform.localScale = Vector3.one * scale * (1f - t / 0.4f);
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>Golpe do Grito: tres arcos crescendo na direcao do bico, tremor e lentidao em quem foi pego.</summary>
        private void Scream(Creature boss, Vector3 a, float slowSecs, float factor)
        {
            var pos = boss ? Center(boss) : a;
            var fw = boss ? boss.transform.forward : Vector3.forward;
            for (int i = 0; i < 3; i++) StartCoroutine(GritoRun(pos, fw, i * 0.12f, 2f + i * 3.5f));
            Shake(pos, 800f);
            // onda de geada no chao do tamanho do alcance (16 m), neve soprada e clarao frio
            var gg = Ground(pos);
            Vfx.Ring(gg, 1f, GritoRaio, 0.5f, 0.9f, 0.7f, Vfx.Ice);
            Vfx.Ring(gg, 0.5f, GritoRaio * 0.6f, 0.65f, 0.5f, 0.4f, Vfx.White, false);
            Vfx.Burst(pos, Vfx.White, 24, 6f, 15f, 0.5f, 1.1f, 0.18f, 3f, false, 0f, 1.5f);
            Vfx.Flash(pos, Vfx.Ice, 40f, 0.3f, 12f);
            var p = Player.LocalPlayer;
            if (p && p.Transform && !(p.Dying && p.Dying.IsDead) && ScreamReaches(pos, p))
            {
                BossForces.Slow(slowSecs, factor);
                try { ModSounds.PlayAt("gelo_congela", p.Transform.position, 0.8f); } catch { }
            }
        }

        private IEnumerator GritoRun(Vector3 pos, Vector3 dir, float delay, float scaleEnd)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            var go = Make("fx_grito");
            if (!go) yield break;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            go.transform.rotation = Quaternion.LookRotation(dir);
            const float life = 0.45f;
            float t = 0f;
            while (t < life && go)
            {
                float k = t / life;
                go.transform.position = pos + dir * (1.5f + scaleEnd * 0.8f * k);
                go.transform.localScale = Vector3.one * Mathf.Lerp(1f, scaleEnd, k);
                t += Time.deltaTime;
                yield return null;
            }
            if (go) Destroy(go);
        }
    }

    /// <summary>
    /// Coruja (214), em todo cliente: o corpo dela nao empurra o jogador local. O corpo do albatroz e cinematico e, no
    /// rasante (34 m/s) e nas garras (36 m/s), batia no jogador e o carregava 30 m para qualquer lado. Sem a colisao,
    /// quem move o jogador e so o empurrao do ataque (BossForces), que tem tamanho certo. Tiros continuam acertando:
    /// isto desliga so o par de colisores coruja x jogador local.
    /// </summary>
    internal sealed class OwlNoShove : MonoBehaviour
    {
        private float _next;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 214 || c.GetComponent<OwlNoShove>()) return;
            c.gameObject.AddComponent<OwlNoShove>();
        }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 2f; // de novo de tempos em tempos: o jogador pode renascer com colisores novos
            var p = Player.LocalPlayer;
            if (!p) return;
            try
            {
                var mine = GetComponentsInChildren<Collider>(true);
                foreach (var pc in p.GetComponentsInChildren<Collider>(true))
                {
                    if (!pc || pc.isTrigger) continue;
                    foreach (var oc in mine)
                        if (oc && !oc.isTrigger) Physics.IgnoreCollision(oc, pc, true);
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Barbatana do Megalodon (docs/boss_fights.md 5.2, Cerco): cada cliente desenha a barbatana na linha d'agua enquanto
    /// o corpo esta fundo. Ela afunda 1 s antes de todo ataque (e a telegrafia comum da luta) e volta depois.
    /// Na Furia, duas barbatanas falsas (menores) rodeiam o mesmo jogador a 120 e 240 graus da verdadeira.
    /// </summary>
    internal sealed class MegFin : MonoBehaviour
    {
        public static int ShownFrames; // teste

        private Creature _boss;
        private GameObject _fin;
        private readonly GameObject[] _fakes = new GameObject[2];
        private float _sinkAt = -99f, _fakeUntil;
        private Transform _fakeTarget;
        private Vector3 _last, _dir = Vector3.forward;
        private GameObject _wake;

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 225 || c.GetComponent<MegFin>()) return;
            c.gameObject.AddComponent<MegFin>();
        }

        public static MegFin Of(Creature c) => c ? c.GetComponent<MegFin>() : null;

        public void Sink() => _sinkAt = Time.time;

        public void Fakes(Transform target, float secs)
        {
            _fakeTarget = target;
            _fakeUntil = Time.time + secs;
        }

        private void Start()
        {
            _boss = GetComponent<Creature>();
            _last = BossFx.Center(_boss);
        }

        private static GameObject MakeFin(float scale)
        {
            if (!Assets.Htfm.Exists("fx_barbatana")) return null;
            var go = Assets.Htfm.Spawn(Assets.Htfm.Load("fx_barbatana"), null);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        /// <summary>Quanto a barbatana desceu (m) e se esta escondida, 'since' segundos depois de mandar afundar.</summary>
        private static float SinkOffset(float since, out bool hidden)
        {
            hidden = since >= 1f && since < 3.5f;
            if (since < 0f) return 0f;
            if (since < 1f) return since * 3f;
            if (since < 3.5f) return 3f;
            if (since < 4.2f) return Mathf.Lerp(3f, 0f, (since - 3.5f) / 0.7f);
            return 0f;
        }

        private void Update()
        {
            if (!_boss || _boss.IsDead) { Destroy(this); return; }
            var c = BossFx.Center(_boss);
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var vel = (c - _last) / dt;
            _last = c;
            vel.y = 0f;
            if (vel.sqrMagnitude > 1f) _dir = Vector3.Slerp(_dir, vel.normalized, 8f * dt);

            float water;
            try { water = WaterManager.GetWaterHeight(c); } catch { water = WaterManager.WaterHeight; }
            bool deep = c.y < water - 2.5f;
            float sink = SinkOffset(Time.time - _sinkAt, out bool hidden);
            bool show = deep && !hidden;

            if (!_fin) _fin = MakeFin(1.6f);
            if (_fin)
            {
                if (_fin.activeSelf != show) _fin.SetActive(show);
                if (show)
                {
                    ShownFrames++;
                    _fin.transform.position = new Vector3(c.x, water + 1.45f - sink, c.z);
                    _fin.transform.rotation = Quaternion.LookRotation(_dir, Vector3.up);
                    // esteira de espuma atras da barbatana
                    if (!_wake) _wake = Vfx.Trail(_fin.transform, Vector3.zero, 1.5f, 1.3f, 99999f, Vfx.Foam, false, true);
                }
            }

            // falsas: continuam 1 s depois que a verdadeira afunda, e afundam tambem
            float sinkF = SinkOffset(Time.time - _sinkAt - 1f, out bool hiddenF);
            bool fakes = deep && !hiddenF && Time.time < _fakeUntil && _fakeTarget;
            for (int k = 0; k < 2; k++)
            {
                if (!fakes)
                {
                    if (_fakes[k] && _fakes[k].activeSelf) _fakes[k].SetActive(false);
                    continue;
                }
                if (!_fakes[k]) _fakes[k] = MakeFin(1.35f);
                if (!_fakes[k]) continue;
                if (!_fakes[k].activeSelf) _fakes[k].SetActive(true);
                var rot = Quaternion.Euler(0f, 120f * (k + 1), 0f);
                var tp = _fakeTarget.position;
                var rel = c - tp; rel.y = 0f;
                var pos = tp + rot * rel;
                _fakes[k].transform.position = new Vector3(pos.x, water + 1.22f - sinkF, pos.z);
                _fakes[k].transform.rotation = Quaternion.LookRotation(rot * _dir, Vector3.up);
            }
        }

        private void OnDestroy()
        {
            if (_fin) Destroy(_fin);
            foreach (var f in _fakes) if (f) Destroy(f);
        }
    }
}
