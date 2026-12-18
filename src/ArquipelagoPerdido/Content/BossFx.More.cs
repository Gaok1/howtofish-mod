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
        public const int CorRasante = 2010, CorChuva = 2020, CorGrito = 2030, CorGarras = 2040;
        // 1.1.5: garras pegaram (a = alvo), grito de dor (garras canceladas), alerta das garras (a = alvo, b.y = tempo ate o mergulho)
        public const int CorPegou = 2041, CorDor = 2042, CorAlerta = 2060;
        // 1.1.6: largou o corpo no ninho (a = ponto do ninho)
        public const int CorNinho = 2043;
        // Coruja-mae: o filhote para e chama a mae (a = centro), o piado gigante com ela ainda invisivel (a = de onde ela
        // vem), a mae chega rugindo (a = centro), o filhote chora fugindo (a = centro) e ela aparece no horizonte e vem
        // planando (a = de onde vem)
        public const int CorTroca = 2070, CorPiado = 2072, CorMae = 2073, CorChoro = 2074, CorChegada = 2075;
        // Grito Colossal (a = centro, b = (lentidao s, aviso s, raio m)), Vendaval de Penas (a = centro, b.y = aviso),
        // uma pena (a = origem, b = velocidade), impacto das garras (a = chao, b = (raio do miolo, raio de fora)) e rajada da
        // decolagem (a = chao, b.x = raio)
        public const int CorGritoMae = 2031, CorPenas = 2080, CorPena = 2081, CorImpacto = 2082, CorRajada = 2083;
        public const int MegBoteAviso = 3010, MegBoteQueda = 3011, MegMordidaAviso = 3020, MegMordidaPegou = 3021,
                         MegIscas = 3030, MegRugido = 3040, MegInvoca = 3041, MegFuria = 3050, MegRetorno = 3051, MegDespertar = 3052;

        public const int MegHunt = 3060, MegSnap = 3061, MegCross = 3070, MegTail = 3071,
                         MegInhale = 3080, MegFangs = 3081, MegFrozen = 3090;

        public const float GritoRaio = 16f;

        // ------------------------------------------------------------------ servidor

        /// <summary>Servidor: empurra um jogador (o cliente dele aplica; ver BossForces).</summary>
        public static void Push(Creature boss, Player p, Vector3 v)
        {
            if (!p || !p.Transform) return;
            Send(boss, Empurrao, p.Transform.position, v);
        }

        /// <summary>Regra do Grito Gelido, igual no servidor (dano) e no cliente (lentidao): ate 16 m no plano e sem parede no meio.</summary>
        public static bool ScreamReaches(Vector3 from, Player p) => ScreamReaches(from, p, GritoRaio);

        /// <summary>O mesmo com outro alcance (Grito Colossal da mae: 48 m).</summary>
        public static bool ScreamReaches(Vector3 from, Player p, float radius)
        {
            if (!p || !p.Transform) return false;
            var head = p.Transform.position + Vector3.up * 1.4f;
            var d = head - from;
            d.y = 0f;
            if (d.magnitude > radius) return false;
            try { return !Physics.Linecast(from, head, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore); }
            catch { return true; }
        }

        /// <summary>
        /// Centro da ilha onde a luta acontece: a ilha mais perto de <paramref name="near"/>. No mundo aberto (1.3.0)
        /// todas as ilhas estao carregadas e a ilha ativa do jogo pode ser outra, a 1 km dali.
        /// </summary>
        public static Vector3 IslandCenter(Vector3 near) => Island.GetClosestIslandPos(near);

        /// <summary>Raio da luta: quem esta vivo ate aqui conta como lutador (as ilhas ficam a mais de 800 m uma da outra).</summary>
        public const float FightRadius = 300f;

        /// <summary>Jogadores vivos perto do chefe. Os de outras ilhas nao viram alvo nem seguram a luta aberta.</summary>
        public static List<Player> NearbyAlive(Vector3 center, float radius = FightRadius)
        {
            var list = new List<Player>();
            float r2 = radius * radius;
            foreach (var p in PlayerManager.AlivePlayers)
            {
                if (!p || !p.Transform) continue;
                var d = p.Transform.position - center;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) list.Add(p);
            }
            return list;
        }

        // ------------------------------------------------------------------ nariz e boca (Megalodon)

        private static readonly Dictionary<int, float> Nose = new Dictionary<int, float>();

        /// <summary>Distancia do centro de massa ate a ponta do nariz (pelos colisores do corpo; +Z e o nariz).</summary>
        public static float NoseDist(Creature c)
        {
            if (!c) return 0f;
            if (c.ID == 225 && c.Rig) return MegalodonBody.Reach(c) + 1.62f;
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
            if (c.ID == 225 && c.Rig) return MegalodonBody.Mouth(c);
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
            if (boss && boss.ID == 225) MegFin.Of(boss)?.Cue(code, warn);
            if (boss && boss.ID == 214 && code >= 2000 && code < 2100) CorujaPose.Cue(boss, code, b, warn); // clipes do Astra
            switch (code)
            {
                case Empurrao:
                    if (LocalNear(a, 3f)) BossForces.Push(b);
                    break;

                // ---------------------------------------------------------- Coruja (1.1.5: OwlFx.cs, sem marca no chao)
                case CorRasante: OwlRasante(boss, a, b, warn); break;
                case CorChuva: StartCoroutine(IcicleSky(Ground(a), warn > 0f ? warn : 1.3f, b.x > 0f ? b.x : 1.6f)); break;
                case CorGrito: OwlGrito(boss, a, b, warn); break;
                case CorAlerta: OwlAlert(boss, a, warn > 0f ? warn : 1f); break;
                case CorGarras: OwlDive(boss); break;
                case CorPegou: OwlGrab(a); break;
                case CorNinho: OwlNest(boss, a); break;
                case CorDor: OwlHurt(boss); break;
                // Coruja-mae (OwlFx.Mae)
                case CorTroca: OwlTroca(boss, a); break;
                case CorChoro: OwlChoro(boss, a); break;
                case CorPiado: OwlPiado(a); break;
                case CorChegada: OwlChegada(boss, a); break;
                case CorMae: OwlMaeChega(boss, a); break;
                case CorGritoMae: OwlGritoMae(boss, a, b, warn); break;
                case CorPenas: OwlPenas(boss, warn > 0f ? warn : 0.8f); break;
                case CorPena: StartCoroutine(OwlPena(a, b)); break;
                case CorImpacto: OwlImpacto(a, b.x > 0f ? b.x : 5f, b.y > 0f ? b.y : 11f); break;
                case CorRajada: OwlRajada(a, b.x > 0f ? b.x : 16f); break;

                // ---------------------------------------------------------- Megalodon
                case MegHunt:
                    ModSounds.PlayAt("megalodon_rosnado", a, 1.3f, AudioDistance.Long);
                    break;
                case MegCross:
                    ModSounds.PlayAt("megalodon_investida", a, 1.2f, AudioDistance.Long);
                    StartCoroutine(CrossFoam(boss, warn));
                    break;
                case MegTail:
                    ModSounds.PlayAt("megalodon_salto_agua", a, 1.1f, AudioDistance.Long);
                    StartCoroutine(TailWake(boss, warn));
                    break;
                case MegInhale:
                    ModSounds.PlayAt("megalodon_bolhas", a, 1.2f, AudioDistance.Long);
                    StartCoroutine(ChargeFangs(boss, warn));
                    break;
                case MegFangs:
                    ModSounds.PlayAt("megalodon_impacto", a, .95f, AudioDistance.Long);
                    Vfx.Flash(a, Vfx.Mint, 9f, .22f, 5f);
                    int half = Mathf.Clamp(Mathf.RoundToInt(b.magnitude), 2, 3);
                    for (int i = -half; i <= half; i++)
                        StartCoroutine(FlyingFang(boss, a, MegalodonBrain.FangDirection(b.normalized, i)));
                    break;
                case MegFrozen:
                    WeaponPowers.Freeze(boss, b.x);
                    break;
                case MegSnap:
                    ModSounds.PlayAt("megalodon_impacto", a, 1.2f, AudioDistance.Long);
                    Vfx.Flash(a, Vfx.Mint, 9f, .32f, 4f);
                    Vfx.Burst(a, Vfx.Mint, 34, 3f, 11f, .24f, .8f, .18f, 4f, true);
                    Shake(a, 1300f);
                    break;
                case MegBoteAviso:
                {
                    StartCoroutine(After(warn, () =>
                    {
                        if (!boss || boss.IsDead || BossManager.IsImmortal) return;
                        var g = Center(boss);
                        g.y = MegalodonBody.Floor(g);
                        Vfx.Splash(g, 2.8f, ring: false);
                        Shake(g, 900f);
                    }));
                    MegFin.Of(boss)?.Sink();
                    break;
                }
                case MegBoteQueda:
                {
                    var p = a;
                    Pulse("fx_respingo", p, 6f, 0.8f);
                    try { VFXManager.Play("WaterExplosion", p, Vector3.zero); } catch { }
                    Vfx.Splash(p, 3.2f, ring: false);
                    Shake(p, 2000f);
                    break;
                }
                case MegMordidaAviso:
                {
                    float w = warn > 0f ? warn : 0.9f;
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
                    Vfx.Splash(Ground(a), 1.2f, ring: false);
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
                    Vfx.Splash(Ground(a), 1.6f, ring: false);
                    MegFin.Of(boss)?.Sink();
                    break;
                }
                case MegInvoca:
                {
                    var g = Ground(a);
                    Pulse("fx_respingo", g, 1.1f, 0.5f);
                    try { VFXManager.Play("WaterSplash", g, Vector3.zero); } catch { }
                    Vfx.Splash(g, 0.6f, ring: false);
                    break;
                }
                case MegDespertar:
                    StartCoroutine(After(.66f, () =>
                    {
                        if (!boss || boss.IsDead) return;
                        var at = Mouth(boss);
                        var surface = Ground(at);
                        ModSounds.PlayAt("megalodon_rosnado", at, 1.05f, AudioDistance.Long);
                        Vfx.Splash(surface, 1.25f, ring: false);
                        Vfx.Flash(at, Vfx.Mint, 6f, .65f, 3f);
                    }));
                    break;
                case MegRetorno:
                    Vfx.Burst(a, Vfx.Mint, 32, 2f, 9f, .35f, .95f, .31f, -2f, true);
                    Vfx.Flash(a, Vfx.Mint, 9f, .48f, 5f);
                    Vfx.Burst(b, Vfx.Mint, 16, .8f, 5f, .35f, .8f, .21f, 3f, true);
                    break;
                case MegFuria:
                    Shake(Center(boss), 1200f);
                    Vfx.Flash(Center(boss) + Vector3.up * 3f, Vfx.Mint, 50f, 0.6f, 12f);
                    // ele se debate girando: a agua espirra em volta ate a onda final
                    for (int i = 0; i < 6; i++)
                    {
                        float at = 0.3f + i * 0.4f;
                        StartCoroutine(After(at, () =>
                        {
                            var o = new Vector3(UnityEngine.Random.Range(-6f, 6f), 0f, UnityEngine.Random.Range(-6f, 6f));
                            Vfx.Splash(Ground(Center(boss) + o), 1.5f, ring: false);
                        }));
                    }
                    StartCoroutine(After(2.6f, () =>
                    {
                        var c = Ground(Center(boss));
                        Vfx.Splash(c, 3f, ring: false);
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
            Marks++;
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
    /// Barbatana do Megalodon (docs/boss_fights.md 5.2, Cerco): a esteira acompanha a dorsal da malha.
    /// Na Furia, duas barbatanas falsas (menores) rodeiam o mesmo jogador a 120 e 240 graus da verdadeira.
    /// </summary>
    internal sealed class MegFin : MonoBehaviour
    {
        public static int ShownFrames; // teste

        private Creature _boss;
        private SkinnedMeshRenderer _skin;
        private int _jaw = -1, _pupils = -1, _ribs = -1;
        private Material _mist;
        private float _furyAt = float.PositiveInfinity;
        private float _open, _openAt, _closeAt, _rise, _hold;
        private readonly GameObject[] _fakes = new GameObject[2];
        private float _sinkAt = -99f, _fakeUntil;
        private Transform _fakeTarget;
        private Vector3 _last, _dir = Vector3.forward;
        private GameObject _wake;
        internal MegalodonWake Veil { get; private set; }
        private JamantaPose _pose;
        private Vector2 _flex;
        private float _swimPhase, _speed, _groundMix;
        private int _spineL, _spineR, _finL, _finR, _dorsal;
        internal float Stalk { get; private set; }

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
            _pose = GetComponent<JamantaPose>();
            foreach (var sm in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!sm.sharedMesh) continue;
                int i = sm.sharedMesh.GetBlendShapeIndex("Mandibula");
                if (i < 0) continue;
                _skin = sm;
                _jaw = i;
                _dorsal = sm.sharedMesh.GetBlendShapeIndex("Espreita");
                _spineL = sm.sharedMesh.GetBlendShapeIndex("ColunaE");
                _spineR = sm.sharedMesh.GetBlendShapeIndex("ColunaD");
                _finL = sm.sharedMesh.GetBlendShapeIndex("CaudalE");
                _finR = sm.sharedMesh.GetBlendShapeIndex("CaudalD");
                _ribs = sm.sharedMesh.GetBlendShapeIndex("Guelras");
                _pupils = sm.sharedMesh.GetBlendShapeIndex("Pupilas");
                if (sm.enabled) break;
            }
            if (_skin)
            {
                var mats = _skin.sharedMaterials;
                int index = Array.IndexOf(mats, MegalodonBody.Shroud());
                if (index >= 0 && mats[index])
                {
                    _mist = new Material(mats[index]) { name = "Megalodon / Mortalha" };
                    mats[index] = _mist;
                    _skin.sharedMaterials = mats;
                }
            }
            Veil = MegalodonWake.Create(_skin);
            WakeFossil();
        }

        private void WakeFossil()
        {
            if (Islands.ModIslands.NearestDef(_last)?.Key != "cemiterio") return;
            // Centro do arco fóssil em cemiterio.py, coordenadas locais da ilha.
            var gate = BossFx.IslandCenter(_last) + new Vector3(.1f, 2.9f, -20.6f);
            for (int j = 0; j <= 6; j++)
            {
                float a = j * Mathf.PI / 12f;
                var offset = new Vector3(2.49f * Mathf.Cos(a), 1.62f * Mathf.Sin(a) - .48f, 0);
                int count = j == 6 ? 1 : 2;
                Vfx.After(j * .09f, () =>
                {
                    if (!this || !_boss || _boss.IsDead) return;
                    for (int i = 0; i < count; i++)
                    {
                        var p = gate + new Vector3(i == 0 ? offset.x : -offset.x, offset.y, -.42f);
                        Vfx.Flash(p, Vfx.Mint, 3.1f, 1.6f, 4f);
                        Vfx.Burst(p, Vfx.Mint, 4, .3f, 1.25f, .5f, 1.3f, .07f, -.7f, true);
                    }
                });
            }
        }

        // Os clientes já recebem os avisos com a duração da preparação de cada ataque.
        public void Cue(int code, float warn)
        {
            float delay = 0f;
            switch (code)
            {
                case BossFx.MegCross: _rise = warn * .85f; _hold = 1.05f; break;
                case BossFx.MegInhale: _rise = warn * .7f; _hold = warn * .3f; break;
                case BossFx.MegFangs: _closeAt = Time.time; return;
                case BossFx.MegHunt: delay = Mathf.Max(0f, warn - .5f); _rise = .48f; _hold = .48f; break;
                case BossFx.MegSnap: _closeAt = Time.time + .09f; return;
                case BossFx.MegBoteAviso: delay = warn * .55f; _rise = .55f; _hold = 1.8f; break;
                case BossFx.MegMordidaAviso: _rise = Mathf.Max(.2f, warn * .88f); _hold = 1.7f; break;
                case BossFx.MegRugido: _rise = .62f; _hold = .91f; break;
                case BossFx.MegDespertar: delay = .36f; _rise = .53f; _hold = .53f; break;
                case BossFx.MegFuria: _furyAt = Time.time; WakeFossil(); _rise = .48f; _hold = 2.15f; break;
                case BossFx.MegMordidaPegou:
                case BossFx.MegBoteQueda:
                case BossFx.MegRetorno: _closeAt = Time.time; return;
                default: return;
            }
            _openAt = Time.time + delay;
            _closeAt = _openAt + _rise + _hold;
        }

        private void AnimateSkull(float now)
        {
            if (_ribs < 0 || _pupils < 0) return;
            float fury = Mathf.SmoothStep(0f, 1f, (now - _furyAt - .4f) / 1.65f);
            // Respiração lenta, que acelera junto com a abertura das guelras.
            if (_mist)
            {
                float elapsed = Mathf.Max(0f, now - _furyAt);
                float breath = .5f + .5f * Mathf.Sin(now * 1.86f + elapsed * 1.42f);
                var tint = Color.Lerp(new Color(1.04f,1.28f,1.18f), new Color(2.12f,1.36f,1.43f), fury);
                tint.a = Mathf.Lerp(.90f + .095f * breath, .63f + .16f * breath, fury);
                _mist.SetColor("_BaseColor", Color.Lerp(tint,new Color(.035f,.12f,.155f,1f),Stalk));
            }
            float flex = 6f + Mathf.Sin(now * 3.9f) * 3.5f;
            _skin.SetBlendShapeWeight(_ribs, Mathf.Lerp(flex + .29f * _open, 93f + flex * .6f, fury));
            _skin.SetBlendShapeWeight(_pupils, Mathf.Lerp(flex + .66f * _open, 96f, fury));
        }

        private void AnimateJaw()
        {
            if (!_skin || _jaw < 0) return;
            float now = Time.time;
            float target = now < _closeAt && now >= _openAt
                ? Mathf.SmoothStep(0f, 100f, (now - _openAt) / _rise)
                : 5f + 4f * Mathf.Sin(now * 2.7f);
            _open = Mathf.MoveTowards(_open, target, Time.deltaTime * (target < _open ? 760f : 340f));
            AnimateSkull(now);
            _skin.SetBlendShapeWeight(_jaw, _open);
        }

        private void Flex(float speed, bool land, float dt)
        {
            if (!_skin || _spineL < 0 || _finL < 0) return;
            _speed = Mathf.Lerp(_speed, Mathf.Min(speed, 38f), 1f - Mathf.Exp(-6f * dt));
            _groundMix = Mathf.MoveTowards(_groundMix, land ? 1f : 0f, 3.5f * dt);
            float effort = Mathf.InverseLerp(4f, 30f, _speed);
            // No host a fase vem da própria junta. Clientes recebem os ossos por
            // RigidbodySync e interpolam a flexão fina a partir da velocidade.
            if (_boss.IsServerInitialized && (_pose || TryGetComponent(out _pose)))
                _swimPhase = _pose.SwimPhase;
            else
                _swimPhase += dt * Mathf.PI * 2f * (Mathf.Lerp(.66f, 1.65f, effort) + .12f * _groundMix);
            float amp = Mathf.Lerp(34f, 90f, effort) + 9f * _groundMix;
            float bend = Mathf.Sin(_swimPhase) * amp;
            float tip = Mathf.Sin(_swimPhase - 1.65f) * amp;
            _flex = new Vector2(bend,tip)*.01f;
            _skin.SetBlendShapeWeight(_spineL, Mathf.Max(0f, -bend));
            _skin.SetBlendShapeWeight(_spineR, Mathf.Max(0f, bend));
            _skin.SetBlendShapeWeight(_finL, Mathf.Max(0f, -tip));
            _skin.SetBlendShapeWeight(_finR, Mathf.Max(0f, tip));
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
            float floor = MegalodonBody.Floor(c);
            bool land = floor > WaterManager.WaterHeight + .08f;
            bool deep = !land && c.y < water - 2.5f;
            // A barbatana é parte da própria pele. A mesma junta que move o
            // dorso a conduz nas curvas. Recolhe antes de a mandíbula sair.
            float stalk = land && _boss.Rig && _boss.Rig.transform.forward.y > -.4f
                && _boss.Rig.transform.forward.y < .35f && c.y < floor-3f ? 1f : 0f;
            Stalk = Mathf.MoveTowards(Stalk,stalk,dt*(stalk>0 ? 3.4f : 5.5f));
            if (_skin && _dorsal >= 0) _skin.SetBlendShapeWeight(_dorsal,Stalk*100f);
            Flex(vel.magnitude, land, dt);
            AnimateJaw();
            // A própria dorsal corta a superfície. Não desenhar uma segunda nadadeira solta.
            if (_boss.Rig)
            {
                var offset = MegalodonBody.Local(.085f, .55f);
                var tip = _boss.Rig.transform.TransformPoint(offset);
                if (deep && tip.y > water)
                {
                    ShownFrames++;
                    if (!_wake) _wake = Vfx.Trail(_boss.Rig.transform, offset, .62f, .63f, 360f, Vfx.Foam, false, true);
                }
                else if (_wake) Destroy(_wake);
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

        private void LateUpdate()
        {
            if (!_boss || _boss.IsDead || !_boss.Rig || Veil == null) return;
            var c = BossFx.Center(_boss);
            Veil.Tick(_boss.Rig,c,BossFx.Mouth(_boss),
                _flex,Time.time >= _furyAt,Time.deltaTime);
        }

        private void OnDestroy()
        {
            Veil?.Dispose();
            // BossDrops deixa o cadáver visível por mais 1,4 s. Devolva o
            // material compartilhado antes de liberar a instância da Fúria.
            if (_mist)
            {
                if (_skin)
                {
                    var mats = _skin.sharedMaterials;
                    int index = Array.IndexOf(mats,_mist);
                    if (index >= 0)
                    {
                        mats[index] = MegalodonBody.Shroud();
                        _skin.sharedMaterials = mats;
                    }
                }
                Destroy(_mist);
            }
            if (_wake) Destroy(_wake);
            foreach (var f in _fakes) if (f) Destroy(f);
        }
    }
}
