using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Cerebro da Coruja-das-Neves (214), so no servidor. 1.1.5 (docs/superpowers/specs/2026-12-12-coruja-redesign-design.md):
    /// depois da chegada ao ninho (que ainda e do albatroz do jogo) o cerebro voa o corpo o tempo todo, como cacadora
    /// silenciosa: orbita o alvo planando em curvas inclinadas, a altura segue o chao adiante, e os ataques entram e saem
    /// em arco (sem o corpo virar de uma vez). Ataques com o mesmo dano e alcance da 1.1.4, sem marca no chao:
    /// Rasante, Chuva de Estalactites, Grito Gelido e, na fase 2 (nevasca com fog alto), Garras que saem da neblina.
    /// 1.1.6 (docs/superpowers/specs/2026-12-13-coruja-leva-corpo-design.md): dano 2x, e o Rasante que mata agarra o corpo
    /// (DeadPlayer) sem parar, voa com ele ate o ninho e larga la; se nao sobrou ninguem vivo, ela vai embora depois.
    /// O corpo do albatroz e cinematico: move-se escrevendo transform.position/rotation. O modo da pose vai em
    /// Albatross._animState (1 voo, 2 mergulho, 3 pairar, 4 subir, 5 grito, 6 garras, 7 filhote chamando, 8 carregando,
    /// 9 escondida, 10 a mae chegando), lido pela CorujaPose; o bit 0x80 marca a Coruja-mae.
    /// Coruja-mae: esta coruja pequena e o FILHOTE (so a primeira metade da vida, com os ataques da antiga fase 1).
    /// Na metade ele chama a mae e foge chorando, um piado gigante ecoa e a mesma criatura volta 8x maior, vindo do
    /// horizonte dentro de uma nevoa densa: a mae (CorujaBrain.Mae.cs) e agressiva como a Jamanta e ataca quem fica
    /// longe tambem.
    /// </summary>
    internal sealed partial class CorujaBrain : MonoBehaviour
    {
        // contadores para o teste (DevBridge qa_luta coruja, qa_leva)
        public static int Swoops, Rains, Icicles, Screams, Claws, Grabs, Phase2, Hits, Alerts, Stalls;
        public static int Snatches, Drops, FlyAways, EndHeld, LevelPassed;
        public static float MaxSpeed, DryClip, Flown, MaxCarryLag, LastDropDist, CarrySecs;
        public static Vector3 LastWarn;
        /// <summary>Teste: forca o proximo ataque ("rasante", "chuva", "grito", "garras").</summary>
        public static string Force;

        private Creature _boss;
        private Albatross _alb;
        private bool _changing, _busy, _controls;
        private float _nextAttack, _swoopReady, _rainReady, _screamReady, _clawReady;
        private float _started, _retarget, _flipAt, _stallT;
        private int _orbit = 1;
        private System.Random _rng;
        private Coroutine _action;
        private Player _target;
        private Vector3 _vel, _lastPos, _measured, _stallPos;
        private float _roll;

        // 1.1.6: o corpo nas garras, a hora em que agarrou, e o fim da luta segurado enquanto ela leva o corpo
        private OwlCarry _carry;
        private float _gripAt, _snatchHold;
        private bool _endPending, _leaving, _inCarry; // _inCarry: da agarrada ate o fim do grito no ninho
        private Vector3? _nest;
        private bool _nestLooked;

        // numeros (1.1.5, mais agressiva a pedido do usuario: "ataca pouco e e facil de escapar"): rasante mais rapido e
        // um pouco mais largo, estalactite um pouco maior, garras mais rapidas e com alcance maior.
        // 1.1.6: dano 2x ("achei que a coruja ta dando pouco dano ... 2x o dano")
        private const float SwoopLen = 40f, SwoopSpeed = 40f, SwoopHalfWidth = 4f;
        private const int SwoopDmg = 80, IcicleDmg = 44, ClawDmg = 60;
        private const float IcicleRadius = 2.5f, ClawSpeed = 42f, ClawReach = 3f;

        /// <summary>O cerebro esta movendo o corpo num ataque.</summary>
        public bool Busy => _busy || _changing;
        /// <summary>Depois da chegada o corpo e sempre do cerebro.</summary>
        public bool Controls => _controls;
        /// <summary>Ja e a Coruja-mae (segunda metade da luta).</summary>
        public bool IsMae => _mae;
        /// <summary>Carregando um corpo para o ninho (teste).</summary>
        public bool Carrying => _carry != null;
        public DeadPlayer CarriedBody => _carry != null ? _carry.Body : null;
        /// <summary>
        /// 1.1.6: um rasante acabou de acertar alguem (o corpo pode estar para aparecer), ela carrega um corpo ou esta
        /// indo embora: se o ultimo vivo morreu, a luta so acaba quando ela terminar (P_CorujaBase.PlayerCount).
        /// </summary>
        public bool HoldsEnd => _carry != null || _inCarry || _leaving || Time.time < _snatchHold;

        /// <summary>O jogo ia apagar o chefe (todos mortos), mas ela esta levando o corpo: fica para depois.</summary>
        public void HoldEnd() { _endPending = true; EndHeld++; }

        public static void Attach(Creature c)
        {
            if (!c || c.ID != 214 || !c.IsServerInitialized) return;
            if (!c.GetComponent<CorujaBrain>()) c.gameObject.AddComponent<CorujaBrain>();
        }

        private void Start()
        {
            Swoops = Rains = Icicles = Screams = Claws = Grabs = Phase2 = Hits = Alerts = Stalls = 0;
            Snatches = Drops = FlyAways = EndHeld = LevelPassed = 0;
            MaxSpeed = DryClip = Flown = MaxCarryLag = LastDropDist = CarrySecs = 0f;
            ResetMaeStats();
            Force = null;
            _boss = GetComponent<Creature>();
            _alb = _boss as Albatross;
            _rng = new System.Random(Environment.TickCount);
            float now = Time.time;
            _started = now;
            _nextAttack = now + 5f;
            _swoopReady = now + 5f;
            _rainReady = now + 7f;
            _screamReady = now + 9f;
            _clawReady = now + 10f;
            _flipAt = now + 14f;
            _lastPos = transform.position;
            _stallPos = transform.position;
            Plugin.L.LogInfo("[coruja] cerebro ligado (servidor)");
        }

        private float MaxHp => BossManager.BossMaxHp > 0 ? BossManager.BossMaxHp : Mathf.Max(1, _boss.MaxHp);
        private float Gap => _mae ? MaeGap * (Slowed ? 1.25f : 1f) : 4f;
        /// <summary>
        /// Kar 98: o filhote voa a 65% por 3 s. A mae e enorme e tem embalo: sente so parte (~81%), e alem disso os avisos
        /// dela ficam mais longos e as penas mais lentas (ver Slowed). A lentidao ajuda, mas nao deixa quem atira em paz.
        /// </summary>
        private float Slow => _mae ? Mathf.Lerp(1f, KarSlow.Factor(_boss), MaeSlowK) : KarSlow.Factor(_boss);
        /// <summary>Teste: fator de lentidao do voo no ultimo passo (1 = sem lentidao do Kar 98).</summary>
        public static float SlowNow = 1f;
        /// <summary>Teste: nenhum ataque novo ate esta hora (medir o voo entre ataques).</summary>
        internal static float QaNoAttackUntil;
        /// <summary>Teste: o voo fica parado ate esta hora (fotos dos olhos com a cabeca no lugar).</summary>
        internal static float QaFreezeUntil;
        /// <summary>Teste: chao do ninho da Geleira (null fora dela).</summary>
        internal Vector3? NestPoint => Nest();
        private bool Slowed => KarSlow.Factor(_boss) < 0.999f;
        private static float Dt => Time.fixedDeltaTime;

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { Destroy(this); return; }
            if (!_boss.IsServerInitialized || !_alb) return;
            float now = Time.time;
            var pos = transform.position;
            _measured = (pos - _lastPos) / Dt;
            _lastPos = pos;

            if (!_controls)
            {
                // chegada: o albatroz voa ate a comida do ninho (limite de 20 s); depois o corpo e do cerebro
                if (now - _started < 20f && HasStartingItem()) return;
                TakeOver();
            }
            Stats();
            // o relogio da luta para durante a troca (filhote chamando e indo embora, a mae chegando do horizonte)
            if (_changing) HoldClock();
            else if (_clockHeld) ReleaseClock();

            // fim da luta que ficou segurado: ela ja largou (ou nao chegou a agarrar) e continua sem ninguem vivo
            if (_endPending && !HoldsEnd)
            {
                _endPending = false;
                if (Alive().Count == 0)
                {
                    Plugin.L.LogInfo("[coruja] todos mortos: fim da luta");
                    _boss.DestroyItem(0);
                    return;
                }
            }

            // mundo aberto: gente viva em outra ilha nao segura a luta. Ninguem vivo por perto (morreram ou foram embora)
            // por 3 s: ela vai embora e o chefe some, como quando todos morrem
            if (!HoldsEnd && !_changing && Alive().Count == 0)
            {
                _alone += Dt;
                if (_alone > 3f)
                {
                    _alone = 0f;
                    if (_action != null) StopCoroutine(_action);
                    _busy = false;
                    Plugin.L.LogInfo("[coruja] ninguem vivo por perto: vai embora");
                    _action = StartCoroutine(Run(FlyAway()));
                    return;
                }
            }
            else _alone = 0f;

            // na metade da vida o filhote some e vem a mae; a troca espera ela largar o corpo
            if (!_mae && !_changing && _carry == null && !_inCarry && !_leaving && _boss.Hp <= MaxHp * MaeAt)
            {
                if (_action != null) StopCoroutine(_action);
                _busy = false;
                _action = StartCoroutine(Flat(Metamorphosis()));
                return;
            }
            // a mae ataca de longe sem parar o voo (granizo e penas soltas)
            if (_mae && !_changing && !_leaving && !_inCarry && _carry == null) MaePassives(now);
            if (Busy) return;

            if (_mae) MaeCruise(now);
            else Cruise(now);
            if (now < _nextAttack || now < QaNoAttackUntil) return;

            var players = Alive();
            if (players.Count == 0) return;
            var target = _mae ? PickMae(players) : Visible(players);
            if (!target) { _nextAttack = now + 1.5f; return; } // todos sob teto: espera

            string pick = _mae ? ChooseMae(now, target) : Choose(now, target);
            if (pick == null) { _nextAttack = now + 1f; return; }
            _nextAttack = now + Gap; // recontado no fim do ataque
            _target = target;
            if (_mae) { StartMae(pick, target, now); return; }
            switch (pick)
            {
                case "rasante": _swoopReady = now + 6f; _action = StartCoroutine(Run(Swoop(target, false))); break;
                case "chuva": _rainReady = now + 8f; _action = StartCoroutine(Run(Rain(target))); break;
                case "grito": _screamReady = now + 10f; _action = StartCoroutine(Run(Scream(target))); break;
                case "garras": _clawReady = now + 9f; _action = StartCoroutine(Run(ClawDive(target))); break;
            }
        }

        private void TakeOver()
        {
            _controls = true;
            try { _alb.ResetTarget(); } catch { }
            _vel = _measured.sqrMagnitude > 4f ? _measured : transform.forward * 10f;
            if (_vel.magnitude > 30f) _vel = _vel.normalized * 30f;
            Plugin.L.LogInfo($"[coruja] cerebro assume o voo ({_vel.magnitude:0.0} m/s)");
        }

        private void Stats()
        {
            float v = _vel.magnitude;
            MaxSpeed = Mathf.Max(MaxSpeed, v);
            SlowNow = Slow;
            Flown += v * Dt;
            try
            {
                // na mae, o miolo do tronco (o corpo tem 8 m)
                var at = _mae ? BossFx.Center(_boss) : transform.position;
                if (Physics.CheckSphere(at, _mae ? 2.5f : 0.6f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) DryClip += Dt;
            }
            catch { }
            // presa: andou menos de 2 m em 2 s inteiros fora de ataque (nao deveria acontecer voando); a janela recomeca
            // em todo quadro de ataque (o fim de um ataque parado no ar, como o grito, nao conta como empacar)
            if (Busy) { _stallPos = transform.position; _stallT = 0f; }
            _stallT += Dt;
            if (_stallT >= 2f)
            {
                if (!Busy && (transform.position - _stallPos).magnitude < 2f) { Stalls++; _vel += Vector3.up * 8f; }
                _stallPos = transform.position;
                _stallT = 0f;
            }
        }

        private string Choose(float now, Player target)
        {
            if (!string.IsNullOrEmpty(Force)) { var f = Force; Force = null; return f; }
            var opts = new List<(string name, int w)>();
            if (now >= _swoopReady) opts.Add(("rasante", 3));
            if (now >= _rainReady) opts.Add(("chuva", 3));
            if (now >= _screamReady && Flat(target.Transform.position - transform.position) < 45f) opts.Add(("grito", 2));
            if (now >= _clawReady) opts.Add(("garras", 2));
            if (opts.Count == 0) return null;
            int total = opts.Sum(o => o.w), r = _rng.Next(total);
            foreach (var o in opts) { if (r < o.w) return o.name; r -= o.w; }
            return opts[0].name;
        }

        /// <summary>Roda um ataque com o corpo na mao do cerebro; no fim ela segue voando com a velocidade que tinha.</summary>
        private IEnumerator Run(IEnumerator attack)
        {
            _busy = true;
            var it = Flat(attack);
            while (it.MoveNext()) yield return it.Current;
            _busy = false;
            _action = null;
            _nextAttack = Time.time + Gap;
        }

        /// <summary>
        /// Roda o ataque e os passos que ele chama (FlyTo, Swoop emendado...) aqui dentro, um nivel so. Um IEnumerator
        /// devolvido ao Unity vira outra coroutine, que o StopCoroutine do ataque nao para: o FlyTo seguia voando o corpo
        /// junto com a troca para a mae.
        /// </summary>
        private static IEnumerator Flat(IEnumerator root)
        {
            var stack = new List<IEnumerator> { root }; // pilha (o Stack<T> fica num assembly que o mod nao referencia)
            while (stack.Count > 0)
            {
                object cur;
                try
                {
                    var top = stack[stack.Count - 1];
                    if (!top.MoveNext()) { stack.RemoveAt(stack.Count - 1); continue; }
                    cur = top.Current;
                }
                catch (Exception e) { Plugin.L.LogWarning("[coruja] ataque: " + e); yield break; }
                if (cur is IEnumerator sub) { stack.Add(sub); continue; }
                yield return cur;
            }
        }

        // ------------------------------------------------------------------ ajuda

        private bool Gone => !_boss || _boss.IsDead;

        /// <summary>
        /// Vivos que contam para a luta: a ate 150 m dela ou do ninho (mundo aberto: quem esta em outra ilha nao e alvo
        /// nem segura a luta).
        /// </summary>
        private List<Player> Alive()
        {
            var me = transform.position;
            var nest = Nest();
            return PlayerManager.AlivePlayers.Where(p => p && p.Transform &&
                ((p.Transform.position - me).sqrMagnitude < Reach * Reach ||
                 (nest.HasValue && (p.Transform.position - nest.Value).sqrMagnitude < Reach * Reach))).ToList();
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        private static Vector3 FlatV(Vector3 v) { v.y = 0f; return v; }

        private static bool Dead(Player p) => !p || !p.Transform || (p.Dying && p.Dying.IsDead);

        private bool HasStartingItem()
        {
            try { return R.Get<Item>(typeof(Albatross), _alb, "_startingTargetItem"); }
            catch { return false; }
        }

        private static bool Sees(Vector3 from, Player p)
        {
            var d = p.Transform.position + Vector3.up - from;
            return !Physics.Raycast(from, d, d.magnitude - 0.2f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Um jogador que ela enxerga (nao esta sob teto), o mais perto.</summary>
        private Player Visible(List<Player> players)
        {
            var from = transform.position;
            return players.Where(p => Sees(from, p)).OrderBy(p => (p.Transform.position - from).sqrMagnitude).FirstOrDefault();
        }

        /// <summary>Modo da pose; na mae vai junto o bit 0x80 (todo cliente escala e poe a nevoa por ele).</summary>
        private void Anim(byte state)
        {
            if (_mae) state |= CorujaPose.MaeBit;
            try { if (_alb._animState.Value != state) _alb._animState.Value = state; }
            catch { }
        }

        /// <summary>Topo do que houver embaixo (chao, telhado, penhasco) ou a agua, o que for mais alto.</summary>
        private static float Top(Vector3 p)
        {
            float y = WaterManager.WaterHeight;
            try
            {
                if (Physics.Raycast(new Vector3(p.x, WaterManager.WaterHeight + 140f, p.z), Vector3.down, out var h, 220f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    y = Mathf.Max(y, h.point.y);
            }
            catch { }
            return y;
        }

        /// <summary>Chao mais alto no caminho dos proximos ~2 s de voo.</summary>
        private float TopAhead(Vector3 p)
        {
            var v = FlatV(_vel);
            float y = Top(p);
            y = Mathf.Max(y, Top(p + v * 0.6f));
            y = Mathf.Max(y, Top(p + v * 1.2f));
            y = Mathf.Max(y, Top(p + v * 2.0f));
            return y;
        }

        /// <summary>
        /// Um passo de voo: a velocidade vai ate 'want' com aceleracao limitada (isso faz as curvas), nunca abaixo de
        /// 'clear' m do chao. A inclinacao vem da curva. 'face' = para onde olhar quando quase parada (pairando).
        /// Na mae 'clear' conta das garras (que ficam metros abaixo da raiz) e o chao e olhado tambem sob as asas.
        /// </summary>
        private void Fly(Vector3 want, float accel, float clear, Vector3 face = default)
        {
            if (Time.time < QaFreezeUntil) { _vel = Vector3.zero; return; } // teste: parada para as fotos dos olhos
            var before = FlatV(_vel);
            float slow = Slow; // Kar 98: voa mais devagar, sem perder o rumo
            _vel = Vector3.MoveTowards(_vel, want, accel * slow * Dt);
            var p = transform.position + _vel * slow * Dt;
            float floor = _mae ? TopWide(p) + _talon + clear : Top(p) + clear;
            if (p.y < floor)
            {
                p.y = Mathf.Lerp(p.y, floor, 0.35f);
                if (_vel.y < 0f) _vel.y = Mathf.Lerp(_vel.y, 0f, 0.5f);
            }
            transform.position = p;
            var after = FlatV(_vel);
            float yawRate = before.sqrMagnitude > 1f && after.sqrMagnitude > 1f ? Vector3.SignedAngle(before, after, Vector3.up) / Dt : 0f;
            _roll = Mathf.Lerp(_roll, Mathf.Clamp(-yawRate * 0.5f, -42f, 42f), 1f - Mathf.Exp(-5f * Dt));
            var look = _vel.magnitude > 3f ? _vel : (face.sqrMagnitude > 1e-3f ? face : transform.forward);
            Face(look, _vel.magnitude > 3f ? 7f : 5f);
        }

        /// <summary>Gira suave para 'dir' (inclinacao de nariz limitada a 55 graus) com a rolagem da curva.</summary>
        private void Face(Vector3 dir, float rate)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            float pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float lim = Mathf.Clamp(pitch, -55f, 55f);
            var flat = FlatV(dir);
            if (flat.sqrMagnitude < 1e-4f) flat = FlatV(transform.forward);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            var want = Quaternion.LookRotation(flat.normalized, Vector3.up) * Quaternion.Euler(-lim, 0f, _roll);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-rate * Dt));
        }

        private void Hit(Player p, int baseDmg, byte type, Vector3 push)
        {
            try
            {
                Server.Instance.HitPlayer(p, BossManager.GetBossDamage(baseDmg), push, p.Transform.position, type);
                if (push.sqrMagnitude > 0.01f) BossFx.Push(_boss, p, push);
                Hits++;
                if (_mae) MaeHits++;
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] dano: " + e.Message); }
        }

        // ------------------------------------------------------------------ voo entre ataques

        /// <summary>Orbita o alvo planando: raio 18 m a 14 m do chao.</summary>
        private void Cruise(float now)
        {
            if (now >= _retarget || Dead(_target))
            {
                _retarget = now + 6f;
                var vis = Visible(Alive());
                if (vis) _target = vis;
            }
            if (now >= _flipAt) { _flipAt = now + 12f + (float)_rng.NextDouble() * 9f; _orbit = -_orbit; }
            var p = transform.position;
            Vector3 c = !Dead(_target) ? _target.Transform.position : BossFx.IslandCenter(p);
            var rel = FlatV(p - c);
            float dist = rel.magnitude;
            var radial = dist > 0.5f ? rel / dist : FlatV(transform.forward).normalized;
            var tangent = Vector3.Cross(Vector3.up, radial) * _orbit;
            const float R = 18f, H = 14f;
            var dir = (tangent - radial * Mathf.Clamp((dist - R) / 8f, -1.2f, 1.2f)).normalized;
            const float speed = 15f;
            float yWant = Mathf.Max(c.y, TopAhead(p)) + H;
            float vy = Mathf.Clamp((yWant - p.y) * 0.8f, -6f, 7f);
            // algo na frente (penhasco, torre): sobe forte
            try
            {
                var fv = FlatV(_vel);
                if (fv.sqrMagnitude > 1f && Physics.SphereCast(p, 1.5f, fv.normalized, out _, fv.magnitude * 1.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    vy = 10f;
            }
            catch { }
            Fly(dir * speed + Vector3.up * vy, 9f, 5f);
            Anim(vy > 2f ? (byte)4 : (byte)1);
        }

        /// <summary>Voa ate 'dest' (freando perto) e devolve ao chegar ou no tempo limite.</summary>
        private IEnumerator FlyTo(Func<Vector3> dest, float speed, float arrive, float maxTime, Func<Vector3> face, float clear = 3f)
        {
            for (float t = 0f; t < maxTime && !Gone; t += Dt)
            {
                var d = dest() - transform.position;
                float dist = d.magnitude;
                if (dist < arrive && _vel.magnitude < 6f) yield break;
                float want = Mathf.Min(speed, dist * 1.4f);
                Fly(d.normalized * want, 30f, clear, face());
                Anim(dist < 9f ? (byte)3 : d.y > 2f ? (byte)4 : (byte)1);
                yield return new WaitForFixedUpdate();
            }
        }

        /// <summary>Paira perto de 'point' olhando para 'face'.</summary>
        private void Hover(Vector3 point, Vector3 face, byte mode = 3)
        {
            var d = point - transform.position;
            Fly(Vector3.ClampMagnitude(d * 2f, 5f), 20f, 2f, face);
            if (_vel.magnitude < 3f) Face(face, 6f);
            Anim(mode);
        }

        // ------------------------------------------------------------------ Rasante

        private IEnumerator Swoop(Player target, bool chained)
        {
            int passes = chained ? 2 : (_rng.NextDouble() < 0.35 ? 2 : 1);
            Vector3 firstDir = Vector3.zero;
            for (int k = 0; k < passes && !Gone; k++)
            {
                if (Dead(target)) target = Visible(Alive());
                if (!target) break;
                var tp = target.Transform.position;

                // direcao: da coruja para o alvo; a segunda passada cruza a primeira em X (70 a 110 graus)
                Vector3 dir;
                if (k == 0) dir = FlatV(tp - transform.position);
                else dir = Quaternion.Euler(0f, (_rng.Next(2) == 0 ? 1f : -1f) * (70f + (float)_rng.NextDouble() * 40f), 0f) * firstDir;
                if (dir.sqrMagnitude < 1f) dir = FlatV(transform.forward);
                dir.Normalize();
                if (k == 0) firstDir = dir;

                // paira 8 m acima do inicio da linha, que passa pelo alvo (14 m antes dele)
                var startG = BossFx.Ground(tp - dir * 14f);
                var hover = startG + Vector3.up * 8f;
                hover.y = Mathf.Max(hover.y, tp.y + 8f);
                var d0 = dir;
                yield return FlyTo(() => hover, 34f, 2.5f, 3.5f, () => d0);
                if (Gone) yield break;

                // aviso: paira de frente para a linha, cabeca travada no alvo, grita (sem faixa no chao)
                float warn = k == 0 && !chained ? 0.9f : 0.6f;
                Swoops++;
                LastWarn = startG;
                Plugin.L.LogInfo($"[coruja] Rasante ({k + 1}/{passes}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.CorRasante, startG, new Vector3(dir.x * SwoopLen, warn, dir.z * SwoopLen));
                for (float t = 0f; t < warn && !Gone; t += Dt)
                {
                    Hover(hover + Vector3.up * (t / warn) * 1.2f, dir); // sobe um pouco: arma o bote
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // passada: reto ate 34 m/s, 2,5 m acima do chao (sobe por cima de pedra e telhado)
                Anim(2);
                var hit = new HashSet<Player>();
                float s = 0f, v = 10f;
                var from = transform.position;
                while (s < SwoopLen && !Gone)
                {
                    float slow = Slow;
                    v = Mathf.Min(SwoopSpeed, v + 90f * Dt);
                    s += v * slow * Dt;
                    var g = BossFx.Ground(startG + dir * s);
                    float h = Mathf.Lerp(Mathf.Max(2.5f, from.y - g.y), 2.5f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / 9f)));
                    var aim = new Vector3(g.x, Mathf.Lerp(transform.position.y, g.y + h, 0.5f), g.z);
                    // voa ate a linha: no maximo 1,6x a velocidade da passada (se nao chegou no ponto de partida, alcanca a
                    // linha em curva em vez de pular de uma vez)
                    var pos = Vector3.MoveTowards(transform.position, aim, Mathf.Max(v, 20f) * 1.6f * slow * Dt);
                    _vel = (pos - transform.position) / Dt;
                    transform.position = pos;
                    _roll = Mathf.Lerp(_roll, 0f, 0.2f);
                    Face(_vel, 14f);
                    foreach (var p in Alive())
                    {
                        if (hit.Contains(p)) continue;
                        var d = p.Transform.position + Vector3.up * 0.9f - pos;
                        if (Mathf.Abs(d.y) > 3.5f) continue;
                        d.y = 0f;
                        if (d.magnitude > SwoopHalfWidth) continue;
                        hit.Add(p);
                        _snatchHold = Time.time + 0.8f;
                        Hit(p, SwoopDmg, 1, dir * 14f + Vector3.up * 5f);
                    }
                    // 1.1.6: alguem morreu na passada: agarra o corpo sem parar e sai dali direto com ele
                    if (TrySnatch(hit)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (hit.Count > 0) Plugin.L.LogInfo($"[coruja] rasante acertou {hit.Count}");
                if (Gone) yield break;
                if (_carry != null) { yield return Carry(dir); yield break; }
                _vel = dir * SwoopSpeed;

                // saida: sobe em arco de costas para os jogadores (janela de dano); entre as passadas e curta
                float outT = k + 1 < passes ? 0.7f : 2f;
                for (float t = 0f; t < outT && !Gone; t += Dt)
                {
                    Fly(dir * 14f + Vector3.up * 9f, 30f, 2f);
                    Anim(4);
                    // o corpo pode aparecer no servidor um pouco depois do golpe: ainda agarra na saida
                    if (TrySnatch(hit)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;
                if (_carry != null) { yield return Carry(dir); yield break; }
            }
        }

        // ------------------------------------------------------------------ Leva o corpo para o ninho (1.1.6)

        /// <summary>Chao do ninho da Geleira (o AlbatrossSpawner "ArqOwlNest"); null fora da Geleira.</summary>
        private Vector3? Nest()
        {
            if (_nestLooked) return _nest;
            _nestLooked = true;
            try
            {
                var nest = FindObjectsByType<AlbatrossSpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .FirstOrDefault(s => s && s.name == "ArqOwlNest");
                if (!nest) return _nest = null;
                var trig = nest.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? nest.GetComponentInChildren<Collider>();
                var at = trig ? trig.bounds.center : nest.transform.position;
                if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out var h, 12f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    at = h.point;
                _nest = at;
                Plugin.L.LogInfo($"[coruja] ninho em {at}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] ninho: " + e.Message); _nest = null; }
            return _nest;
        }

        /// <summary>
        /// Algum atingido desta passada morreu (o servidor ja criou o DeadPlayer dele): comeca a carregar esse corpo.
        /// Um corpo por vez; sem ninho nao agarra.
        /// </summary>
        private bool TrySnatch(HashSet<Player> hit)
        {
            if (_carry != null) return true;
            if (hit.Count == 0 || Nest() == null) return false;
            foreach (var p in hit)
            {
                DeadPlayer body = null;
                try { body = p && p.Dying ? p.Dying.DeadPlayer : null; } catch { }
                if (!body || body.IsDestroying || body.Holder || !body.Rig) continue;
                _carry = new OwlCarry(body, _boss);
                _gripAt = Time.time;
                Snatches++;
                BossFx.Send(_boss, BossFx.CorPegou, body.transform.position, Vector3.zero);
                Plugin.L.LogInfo($"[coruja] agarrou o corpo de {body.GetName()} a {(body.transform.position - transform.position).magnitude:0.0} m");
                return true;
            }
            return false;
        }

        private bool Holding => _carry != null && _carry.Alive && !Gone;

        /// <summary>Um passo segurando: o tronco fica logo abaixo das garras; o puxao cresce em 0,25 s.</summary>
        private void Grip()
        {
            if (_carry == null) return;
            float since = Time.time - _gripAt;
            float k = Mathf.SmoothStep(0f, 1f, since / 0.25f);
            var fly = _vel.sqrMagnitude > 1f ? _vel : transform.forward;
            var grip = CorujaPose.Talons(_boss) - Vector3.up * 0.45f;
            _carry.Step(grip, _vel, fly, k);
            if (since > 0.6f) MaxCarryLag = Mathf.Max(MaxCarryLag, _carry.Lag);
            LevelPassed = Mathf.Max(LevelPassed, _carry.Passed);
        }

        /// <summary>Solta o corpo (se ainda segura) com 'vel'.</summary>
        private void LetGo(Vector3 vel)
        {
            if (_carry == null) return;
            CarrySecs = Time.time - _gripAt;
            _carry.Release(vel);
            _carry = null;
        }

        /// <summary>
        /// Sai da passada subindo com o corpo, voa em curva ate o ninho seguindo o relevo, desce pairando, larga e grita.
        /// Sem ninguem vivo depois disso, vai embora e a luta acaba.
        /// </summary>
        private IEnumerator Carry(Vector3 dir)
        {
            _inCarry = true;
            try
            {
                var inner = CarryRoute(dir);
                while (true)
                {
                    object cur;
                    try { if (!inner.MoveNext()) break; cur = inner.Current; }
                    catch (Exception e) { Plugin.L.LogWarning("[coruja] carregar: " + e); break; }
                    if (cur is IEnumerator sub) { while (sub.MoveNext()) yield return sub.Current; }
                    else yield return cur;
                }
            }
            finally
            {
                _inCarry = false;
                LetGo(_vel * 0.5f);
            }
        }

        private IEnumerator CarryRoute(Vector3 dir)
        {
            var nest = Nest() ?? transform.position;
            // a mae leva o corpo nas garras, metros abaixo da raiz: as alturas sobem junto (no filhote, as da 1.1.6)
            float lift = _mae ? Mathf.Max(0f, _talon - 0.6f) : 0f;
            float t0 = Time.time;
            Plugin.L.LogInfo($"[coruja] levando o corpo para o ninho ({Flat(nest - transform.position):0} m)");

            // 1) o embalo da passada vira a subida, ja inclinando para o lado do ninho (em rota desde a agarrada)
            for (float t = 0f; t < 0.8f && Holding; t += Dt)
            {
                var toNest = FlatV(nest - transform.position);
                var head = toNest.sqrMagnitude > 1f ? Vector3.Slerp(dir, toNest.normalized, Mathf.Clamp01(t / 0.8f) * 0.6f) : dir;
                Fly(head.normalized * 22f + Vector3.up * 9f, 32f, 3f);
                Anim(8);
                Grip();
                yield return new WaitForFixedUpdate();
            }

            // 2) rota: curva aberta ate ~14 m acima do ninho, freando ao chegar
            while (Holding && Time.time - t0 < 16f)
            {
                var p = transform.position;
                var flat = FlatV(nest - p);
                float d = flat.magnitude;
                if (d < 9f + lift * 0.5f) break;
                float speed = Mathf.Lerp(12f, 21f, Mathf.Clamp01((d - 10f) / 30f));
                float yWant = Mathf.Max(nest.y + 14f, TopAhead(p) + 9f) + lift;
                float vy = Mathf.Clamp((yWant - p.y) * 0.9f, -6f, 9f);
                try
                {
                    var fv = FlatV(_vel);
                    if (fv.sqrMagnitude > 1f && Physics.SphereCast(p, 1.5f, fv.normalized, out _, fv.magnitude * 1.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                        vy = 10f;
                }
                catch { }
                Fly(flat / d * speed + Vector3.up * vy, 20f, 6f);
                Anim(8);
                Grip();
                yield return new WaitForFixedUpdate();
            }

            // 3) desce pairando ate ~3 m do chao do ninho
            var drop = nest + Vector3.up * (3.2f + lift);
            for (float t = 0f; t < 4f && Holding; t += Dt)
            {
                var d = drop - transform.position;
                if (d.magnitude < 0.8f && _vel.magnitude < 2.5f) break;
                Fly(Vector3.ClampMagnitude(d * 1.6f, 9f), 16f, 2f, FlatV(transform.forward));
                Anim(d.magnitude < 4f ? (byte)3 : (byte)8);
                Grip();
                yield return new WaitForFixedUpdate();
            }

            // 4) larga e grita (se o corpo ainda era dela: alguem pode ter pego, ou ele reviveu)
            bool delivered = Holding;
            var body = _carry != null ? _carry.Body : null;
            LetGo(_vel * 0.5f + Vector3.down);
            if (Gone) yield break;
            if (delivered)
            {
                Drops++;
                BossFx.Send(_boss, BossFx.CorNinho, nest, Vector3.zero);
                Plugin.L.LogInfo($"[coruja] largou o corpo no ninho depois de {CarrySecs:0.0} s");
            }
            var over = transform.position;
            for (float t = 0f; t < 1.4f && !Gone; t += Dt)
            {
                Hover(over + Vector3.up * (t / 1.4f) * 0.8f, FlatV(transform.forward), delivered ? (byte)5 : (byte)3);
                yield return new WaitForFixedUpdate();
            }
            if (body) LastDropDist = Flat(body.transform.position - nest);
            if (Gone) yield break;

            // 5) ninguem vivo: vai embora com o fim da luta
            if (Alive().Count == 0) yield return FlyAway();
        }

        /// <summary>Sobe e se afasta da ilha por ~4,5 s e so entao apaga o chefe (o fim normal quando todos morrem).</summary>
        private IEnumerator FlyAway()
        {
            _leaving = true;
            FlyAways++;
            Plugin.L.LogInfo("[coruja] todos mortos: leva o corpo e vai embora");
            var away = FlatV(transform.position - BossFx.IslandCenter(transform.position));
            if (away.sqrMagnitude < 1f) away = FlatV(transform.forward);
            if (away.sqrMagnitude < 1e-3f) away = Vector3.forward;
            away.Normalize();
            for (float t = 0f; t < 4.5f && !Gone; t += Dt)
            {
                if (Alive().Count > 0) { _leaving = false; yield break; } // alguem voltou: a luta segue
                Fly(away * 24f + Vector3.up * 12f, 16f, 6f);
                Anim(t < 1.2f ? (byte)4 : (byte)1);
                yield return new WaitForFixedUpdate();
            }
            _leaving = false;
            if (!Gone && Alive().Count == 0)
            {
                _endPending = false;
                Plugin.L.LogInfo("[coruja] sumiu no ceu: fim da luta");
                _boss.DestroyItem(0);
            }
        }

        // ------------------------------------------------------------------ Chuva de Estalactites

        private IEnumerator Rain(Player target)
        {
            const int n = 7, volleys = 1;
            var tp0 = target.Transform.position;
            var hover = BossFx.Ground(tp0) + Vector3.up * 14f;
            hover.y = Mathf.Max(hover.y, tp0.y + 14f);
            yield return FlyTo(() => hover, 26f, 3f, 3f, () => FlatV(tp0 - transform.position));
            if (Gone) yield break;
            Rains++;
            Plugin.L.LogInfo($"[coruja] Chuva de Estalactites: {n} pontos em {volleys} salva(s)");
            for (int v = 0; v < volleys && !Gone; v++)
            {
                if (Dead(target)) target = Visible(Alive());
                if (!target) break;
                var tp = target.Transform.position;
                const int count = n;
                var pts = new List<Vector3>();
                if (v == 0)
                    foreach (var p in Alive())
                        if (Flat(p.Transform.position - tp) < 40f) pts.Add(Lead(p));
                while (pts.Count < count)
                {
                    double ang = _rng.NextDouble() * Math.PI * 2, r = 1.5 + _rng.NextDouble() * 4;
                    pts.Add(tp + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r)));
                }
                // a estalactite se forma no ceu acima do ponto: quem olha para cima ve onde cai
                const float warn = 1.3f;
                LastWarn = pts[0];
                foreach (var pt in pts) StartCoroutine(Icicle(pt, warn, IcicleRadius, IcicleDmg, 0f));
                for (float t = 0f; t < warn + (v + 1 < volleys ? 0.5f : 0.6f) && !Gone; t += Dt)
                {
                    Hover(hover, FlatV(tp - transform.position));
                    yield return new WaitForFixedUpdate();
                }
            }
        }

        private static Vector3 Lead(Player p, float secs = 0.8f)
        {
            var v = p.Movement ? p.Movement.Velocity : Vector3.zero;
            v.y = 0f;
            return p.Transform.position + v * secs;
        }

        /// <summary>
        /// Estalactite que se forma no ceu acima de 'pt' e cai em 'warn' s: fere quem estiver a ate 'radius' m.
        /// 'look' = tamanho dela no cliente (0 = o do filhote).
        /// </summary>
        private IEnumerator Icicle(Vector3 pt, float warn, float radius, int dmg, float look)
        {
            var g = BossFx.Ground(pt);
            Icicles++;
            BossFx.Send(_boss, BossFx.CorChuva, g, new Vector3(look, warn, 0f));
            yield return new WaitForSeconds(warn);
            if (Gone) yield break;
            foreach (var p in Alive())
            {
                var d = p.Transform.position - g;
                if (Mathf.Abs(d.y) > 4f) continue;
                d.y = 0f;
                if (d.magnitude > radius) continue;
                Hit(p, dmg, 2, Vector3.zero);
            }
        }

        // ------------------------------------------------------------------ Grito Gelido

        private IEnumerator Scream(Player target)
        {
            // desce a 8 m, a uns 9 m do alvo, de frente para ele
            var tp = target.Transform.position;
            var from = FlatV(transform.position - tp);
            if (from.sqrMagnitude < 1f) from = -FlatV(transform.forward);
            var spot = BossFx.Ground(tp + from.normalized * 9f);
            spot.y = Mathf.Max(spot.y, tp.y) + 8f; // alvo num penhasco: 8 m acima DELE, nao do mar la embaixo
            yield return FlyTo(() => spot, 28f, 2.5f, 2.8f, () => FlatV(tp - transform.position));
            if (Gone) yield break;

            Screams++;
            LastWarn = BossFx.Ground(transform.position);
            const float slow = 3.5f;
            Plugin.L.LogInfo("[coruja] Grito Gelido");
            BossFx.Send(_boss, BossFx.CorGrito, transform.position, new Vector3(slow, 0.8f, 0.5f));
            for (float t = 0f; t < 0.9f && !Gone; t += Dt)
            {
                var face = !Dead(target) ? FlatV(target.Transform.position - transform.position) : FlatV(transform.forward);
                Hover(spot, face, 5);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            // golpe: a lentidao e de cada cliente (o grito do filhote so deixa lento; o da mae tambem fere)
            for (float t = 0f; t < 0.5f && !Gone; t += Dt)
            {
                Hover(spot, FlatV(transform.forward), 5);
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ Garras

        private IEnumerator ClawDive(Player target)
        {
            Claws++;
            Alerts++;
            int hp0 = _boss.Hp;
            Plugin.L.LogInfo("[coruja] Garras");
            // alerta: a cabeca trava no alvo, o olho brilha e ela solta um grito curto da direcao dela (~1 s antes)
            BossFx.Send(_boss, BossFx.CorAlerta, target.Transform.position, new Vector3(0f, 1.0f, 0f));
            for (float t = 0f; t < 1.0f && !Gone; t += Dt)
            {
                if (Dead(target)) break;
                var away = FlatV(transform.position - target.Transform.position).normalized;
                Fly(away * 4f + Vector3.up * 3f, 18f, 4f, FlatV(target.Transform.position - transform.position)); // recua e sobe: arma
                if (_vel.magnitude < 6f) Face(FlatV(target.Transform.position - transform.position), 8f);
                Anim(3);
                yield return new WaitForFixedUpdate();
            }
            if (Gone || Dead(target)) yield break;

            BossFx.Send(_boss, BossFx.CorGarras, target.Transform.position, new Vector3(0f, 1.0f, 0f));
            Anim(6);
            bool got = false;
            for (float t = 0f; t < 3f && !Gone; t += Dt)
            {
                if (Dead(target)) break;
                var aim = target.Transform.position + Vector3.up * 1.2f;
                var to = aim - transform.position;
                // desiste: tomou 250 de dano no mergulho, ou o alvo entrou sob teto
                if (hp0 - _boss.Hp >= 250)
                {
                    Plugin.L.LogInfo("[coruja] garras canceladas pelo dano");
                    BossFx.Send(_boss, BossFx.CorDor, transform.position, Vector3.zero);
                    break;
                }
                if (Physics.Raycast(transform.position, to, to.magnitude - 0.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) break;
                if (to.magnitude < ClawReach) { got = true; break; }
                // passou do alvo (ele desviou): nao volta, segue e sobe
                if (t > 0.6f && Vector3.Dot(_vel, to) < 0f && to.magnitude > 4f) break;
                Fly(to.normalized * ClawSpeed, 95f, 0.6f);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            var fw = FlatV(_vel.sqrMagnitude > 1f ? _vel : transform.forward);
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            fw.Normalize();
            if (got && !Dead(target))
            {
                Grabs++;
                Hit(target, ClawDmg, 2, Vector3.up * 18f + fw * 6f); // arremesso para cima
                BossFx.Send(_boss, BossFx.CorPegou, target.Transform.position, Vector3.zero);
                Plugin.L.LogInfo("[coruja] garras pegaram");
            }
            // sobe por 1 s
            for (float t = 0f; t < 1f && !Gone; t += Dt)
            {
                Fly(fw * 8f + Vector3.up * 10f, 40f, 2f);
                Anim(4);
                yield return new WaitForFixedUpdate();
            }
        }

        private void OnDestroy()
        {
            // se morreu (ou sumiu) no meio da troca para a mae, nao deixa o proximo chefe imortal
            if (_changing) { try { BossManager.ToggleImmortal(false); } catch { } }
            // morreu (ou sumiu) carregando: o corpo cai de onde estava
            try { LetGo(_vel * 0.5f); } catch { }
        }
    }

    /// <summary>
    /// Coruja (214): o coco do albatroz fica desligado, e a IA do albatroz espera enquanto o cerebro voa (sempre, depois
    /// da chegada). UpdateMovement tambem cuida da animacao de morte, mas ai o cerebro ja se destruiu e nada e segurado.
    /// </summary>
    [HarmonyPatch]
    internal static class P_CorujaBase
    {
        private static bool Held(Albatross a)
        {
            if (a.ID != 214 || a.IsDead) return false;
            var b = a.GetComponent<CorujaBrain>();
            return b && (b.Controls || b.Busy);
        }

        [HarmonyPatch(typeof(Albatross), "UpdateMovement"), HarmonyPrefix]
        private static bool Movement(Albatross __instance) => !Held(__instance);

        [HarmonyPatch(typeof(Albatross), "FindTarget"), HarmonyPrefix]
        private static bool Target(Albatross __instance) => !Held(__instance);

        [HarmonyPatch(typeof(Albatross), "PoopInIntervals"), HarmonyPrefix]
        private static bool Poop(Albatross __instance) => __instance.ID != 214;

        /// <summary>
        /// 1.1.6: com todos mortos o jogo apaga o chefe na hora. Se a coruja esta levando um corpo (ou acabou de acertar o
        /// rasante que matou), o fim espera ela largar no ninho e ir embora (CorujaBrain.FlyAway apaga o chefe).
        /// </summary>
        [HarmonyPatch(typeof(BossManager), "OnPlayerCountChange"), HarmonyPrefix]
        private static bool PlayerCount()
        {
            try
            {
                var boss = BossManager.Boss;
                if (!boss || boss.ID != 214 || boss.IsDead || PlayerManager.AlivePlayers.Count > 0) return true;
                var b = boss.GetComponent<CorujaBrain>();
                if (!b || !b.HoldsEnd) return true;
                b.HoldEnd();
                Plugin.L.LogInfo("[coruja] todos mortos, mas ela esta levando o corpo: a luta acaba quando ela for embora");
                return false;
            }
            catch { return true; }
        }

        /// <summary>Premio da Coruja-mae em terra (ver CorujaBrain.LandFor): a morte de albatroz solta a carne onde o corpo esta.</summary>
        [HarmonyPatch(typeof(BossManager), nameof(BossManager.SpawnBossTrophy)), HarmonyPrefix]
        private static void Meat(ref Vector3 pos)
        {
            if (Time.time - CorujaBrain.MaeDiedAt > 5f) return;
            try { pos = CorujaBrain.LandFor(pos); } catch { }
        }
    }
}
