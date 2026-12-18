using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Coruja-mae: a segunda metade da luta da 214, so no servidor. Na metade da vida o filhote para no ar e chama a mae,
    /// chorando, e voa chorando para longe ate se perder na nevoa. Um piado gigante ecoa com ela ainda invisivel; depois a
    /// mae (a mesma criatura, 8x maior: CorujaMae cuida da escala, da silhueta e da nevoa em cada cliente) aparece no
    /// horizonte, a 300 m, e vem planando devagar com as asas erguidas ate a luta (~20 s; ~35 s do chamado ao rugido), e
    /// ruge. Imortal do chamado do filhote ate o rugido. Derrotar ela e o que conta como "Coruja derrotada" (e a mesma 214
    /// que morre).
    /// Ritmo da baleia mutante do Vulcao (BowheadWhale: sempre indo para o jogador, saltos e investidas, nunca parada):
    /// ela nao para de se mexer, rapida (~40 m/s), com guinadas bruscas a cada 1 a 2 s (troca o lado da volta, mergulha
    /// para perto do alvo e sai, abre para longe); so "para" nos avisos curtos. Um ataque a cada ~1,3 s e duas ameacas
    /// que nao param o voo, feitas para quem joga de longe:
    ///  - Granizo: a cada 7,5 s uma estalactite cai onde cada jogador vai estar (quem esta sob teto escapa);
    ///  - Penas soltas: a cada 5 s, tres penas de gelo em quem esta a mais de 38 m dela.
    /// Ataques: Rasante Colossal (2 a 3 passadas em X, faixa de 14 m e asas que varrem ate 17 m de cada lado),
    /// Mergulho das Garras (vem de onde estiver, crava no chao, onda de 11 m; fica presa 1,1 s), Grito Colossal (48 m com
    /// linha de visao, fere e deixa lento, as vezes emenda rasante), Nevasca de Estalactites (duas salvas em todo mundo) e
    /// Vendaval de Penas (tres batidas de asa, leque de 5 penas cada, com mira adiantada).
    /// Kar 98: a mae sente ~1/2 da lentidao no voo, e com ela lenta os avisos ficam 20% mais longos, as penas 15% mais
    /// lentas e o granizo e as penas soltas vem 25% mais espacados.
    /// </summary>
    internal sealed partial class CorujaBrain
    {
        // contadores para o teste (qa_luta coruja, qa_mae_longe)
        public static int Metas, MaeSwoops, Slams, SlamHits, MaeScreams, MaeRains, Volleys, Feathers, FeatherHits, Hails, WingHits, Gusts, MaeHits;
        public static float MaeTalon;

        private const float MaeAt = 0.5f;         // fracao da vida em que o filhote chama a mae
        private const float ArriveFrom = 300f, ArriveSpeed = 13f; // a mae nasce no horizonte e vem planando devagar (~20 s)
        private const float MaeGap = 1.3f;        // entre um ataque e outro
        private const float MaeSlowK = 0.55f;     // quanto da lentidao do Kar 98 ela sente no voo
        private const float Reach = 150f;         // quem conta para a luta (dela ou do ninho)
        // Rasante Colossal
        private const float MaeSwoopLen = 92f, MaeSwoopSpeed = 60f, MaeCore = 7f, MaeWing = 17f;
        private const int MaeSwoopDmg = 85, MaeWingDmg = 25;
        // Mergulho das Garras
        private const float SlamCore = 5f, SlamOuter = 11f, SlamSpeed = 66f;
        private const int SlamDmg = 80, SlamOuterDmg = 35;
        // Grito Colossal
        private const float MaeScreamR = 48f;
        private const int MaeScreamDmg = 38;
        // estalactites (Nevasca) e granizo
        private const float MaeIcicleR = 3.2f, HailR = 2.8f;
        private const int MaeIcicleDmg = 46, HailDmg = 40;
        // penas
        private const float FeatherSpeed = 40f, FeatherR = 1.25f, FeatherRange = 160f;
        private const int FeatherDmg = 26;

        private bool _mae;
        private float _talon;                      // garras abaixo da raiz, medido quando ela aparece
        private float _alone;
        private float _maeSwoopReady, _slamReady, _maeScreamReady, _maeRainReady, _volleyReady, _hailReady, _looseReady;
        private float _jukeAt, _jukeUntil;      // guinada brusca do voo (ritmo da baleia mutante)
        private Vector3 _juke;
        /// <summary>Teste: guinadas do voo da mae e a velocidade media dela fora dos ataques.</summary>
        public static int Jukes;

        private static void ResetMaeStats()
        {
            Metas = MaeSwoops = Slams = SlamHits = MaeScreams = MaeRains = Volleys = Feathers = FeatherHits = Hails = WingHits = Gusts = MaeHits = Jukes = 0;
            MaeTalon = 0f;
        }

        private static float S => CorujaMae.Scale;

        /// <summary>Hora em que a mae morreu (todo cliente; o premio do servidor vai para terra logo depois).</summary>
        internal static float MaeDiedAt = -99f;

        /// <summary>
        /// Chao firme mais perto de 'pos' no caminho para o centro da ilha, 2,5 m acima. A mae morre no ar e quase sempre por
        /// cima do mar (ela orbita a 44 m do alvo e a ilha tem ~60 m): sem isto a carne caia na agua.
        /// </summary>
        internal static Vector3 LandFor(Vector3 pos)
        {
            var center = BossFx.IslandCenter(pos);
            var flat = pos - center;
            flat.y = 0f;
            for (float k = 1f; k >= -0.001f; k -= 0.05f)
            {
                var p = center + flat * k;
                try
                {
                    if (Physics.Raycast(new Vector3(p.x, WaterManager.WaterHeight + 140f, p.z), Vector3.down, out var h, 220f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                        && h.point.y > WaterManager.WaterHeight + 0.5f)
                        return h.point + Vector3.up * 2.5f;
                }
                catch { }
            }
            return pos;
        }

        // ------------------------------------------------------------------ relogio da luta parado na troca

        private bool _clockHeld;
        private uint _clockTick0, _clockSpawn0;
        private float _clockT0, _clockNext;
        /// <summary>Teste: segundos que o relogio da luta ficou parado na ultima troca.</summary>
        public static float ClockHeld;

        /// <summary>
        /// Servidor: o relogio da luta (BossManager._bossSpawnTick, SyncVar: a barra de tempo de todo cliente e o fim da
        /// luta saem dele) anda junto com o tempo enquanto dura a troca, entao o tempo que falta fica parado. Atualiza a
        /// cada 0,25 s (pouca rede).
        /// </summary>
        private void HoldClock()
        {
            try
            {
                var bm = R.GetStatic<BossManager>(typeof(BossManager), "_instance");
                if (!bm || !bm.IsServerInitialized) return;
                uint tick = FishNet.InstanceFinder.TimeManager.Tick;
                if (!_clockHeld)
                {
                    _clockHeld = true;
                    _clockTick0 = tick;
                    _clockSpawn0 = bm._bossSpawnTick.Value;
                    _clockT0 = Time.time;
                    _clockNext = 0f;
                    return;
                }
                if (Time.time < _clockNext) return;
                _clockNext = Time.time + 0.25f;
                bm._bossSpawnTick.Value = _clockSpawn0 + (tick - _clockTick0);
            }
            catch (Exception e) { _clockHeld = false; Plugin.L.LogWarning("[coruja] relogio da troca: " + e.Message); }
        }

        /// <summary>Fim da troca: o relogio volta a andar de onde parou (e a conquista de luta rapida desconta a troca).</summary>
        private void ReleaseClock()
        {
            _clockHeld = false;
            try
            {
                var bm = R.GetStatic<BossManager>(typeof(BossManager), "_instance");
                if (!bm || !bm.IsServerInitialized) return;
                uint tick = FishNet.InstanceFinder.TimeManager.Tick;
                bm._bossSpawnTick.Value = _clockSpawn0 + (tick - _clockTick0);
                float held = Time.time - _clockT0;
                ClockHeld = held;
                R.SetStatic(typeof(BossManager), "_timeOfStartBoss", R.GetStatic<float>(typeof(BossManager), "_timeOfStartBoss") + held);
                Plugin.L.LogInfo($"[coruja] relogio da luta parado {held:0.0} s na troca");
            }
            catch (Exception e) { Plugin.L.LogWarning("[coruja] relogio da troca: " + e.Message); }
        }

        /// <summary>Chao mais alto no centro e sob o meio de cada asa (a mae tem ~39 m de envergadura).</summary>
        private float TopWide(Vector3 p)
        {
            var fw = FlatV(transform.forward);
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, fw.normalized) * 9f;
            return Mathf.Max(Top(p), Mathf.Max(Top(p + side), Top(p - side)));
        }

        /// <summary>O ceu acima do jogador esta aberto (sob teto o granizo nao pega: e a protecao de quem se esconde).</summary>
        private static bool OpenSky(Player p)
        {
            try { return !Physics.Raycast(p.Transform.position + Vector3.up * 2f, Vector3.up, 40f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore); }
            catch { return true; }
        }

        // ------------------------------------------------------------------ troca: o filhote some, vem a mae

        private IEnumerator Metamorphosis()
        {
            _changing = true;
            Phase2++;
            Metas++;
            Plugin.L.LogInfo("[coruja] o filhote some: vem a Coruja-mae");
            BossManager.ToggleImmortal(true);
            var players = Alive();
            var tgt = !Dead(_target) ? _target : (Visible(players) ?? players.FirstOrDefault());
            var c = tgt ? tgt.Transform.position : BossFx.IslandCenter(transform.position);
            // o filhote foge chorando para fora da ilha, do lado do alvo; a mae vem de la, do horizonte
            var away = FlatV(c - BossFx.IslandCenter(c));
            if (away.sqrMagnitude < 25f) away = FlatV(transform.position - c);
            if (away.sqrMagnitude < 1e-3f) away = FlatV(transform.forward);
            if (away.sqrMagnitude < 1e-3f) away = Vector3.forward;
            away.Normalize();

            // 1) o filhote para no ar, olha para o horizonte e chama a mae, chorando (clipe FilhoteChama, 2,6 s)
            BossFx.Send(_boss, BossFx.CorTroca, BossFx.Center(_boss), Vector3.zero);
            var v0 = _vel;
            for (float t = 0f; t < 2.6f && !Gone; t += Dt)
            {
                _vel = Vector3.Lerp(v0, Vector3.zero, Mathf.Clamp01(t / 0.7f));
                transform.position += _vel * Dt;
                _roll = Mathf.Lerp(_roll, 0f, 0.1f);
                Face(away, 3f);
                Anim(7);
                yield return new WaitForFixedUpdate();
            }
            // 2) voa chorando para longe, para o lado de onde a mae vai vir, e se perde na nevoa que chega
            float nextCry = 0f;
            for (float t = 0f; t < 6.5f && !Gone; t += Dt)
            {
                Fly(away * 22f + Vector3.up * 5f, 14f, 6f);
                Anim(4);
                if (t >= nextCry)
                {
                    nextCry = t + 1.6f;
                    BossFx.Send(_boss, BossFx.CorChoro, BossFx.Center(_boss), Vector3.zero);
                }
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;

            // 3) longe e dentro da nevoa ele some sem alarde; a mesma criatura, ja grande e escondida, espera no horizonte
            _mae = true;
            Anim(CorujaPose.Hidden);
            var from = c + away * ArriveFrom;
            from.y = Mathf.Max(Top(from) + 55f, c.y + 60f);
            var look = FlatV(c - from).normalized;
            transform.SetPositionAndRotation(from, Quaternion.LookRotation(look, Vector3.up));
            _lastPos = from;
            _vel = look * 6f;
            for (float t = 0f; t < 1.2f && !Gone; t += Dt) { transform.position = from; yield return new WaitForFixedUpdate(); }
            if (Gone) yield break;

            // 4) o piado gigante, com ela ainda invisivel: so depois da para ver ela vindo
            BossFx.Send(_boss, BossFx.CorPiado, from, Vector3.zero);
            for (float t = 0f; t < 2.6f && !Gone; t += Dt) { transform.position = from; yield return new WaitForFixedUpdate(); }
            if (Gone) yield break;

            // 5) aparece no horizonte e vem planando devagar, com as asas erguidas (modo 10, clipe MaeChegada): primeiro
            // uma silhueta gigante na nevoa, depois os detalhes; a nevoa engrossa conforme ela chega (Blizzard)
            Anim(CorujaPose.Chegada);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            MeasureTalons();
            BossFx.Send(_boss, BossFx.CorChegada, from, Vector3.zero);
            _vel = look * ArriveSpeed;
            float far = Mathf.Max(1f, Flat(from - c));
            for (float t = 0f; t < 40f && !Gone; t += Dt)
            {
                var tp = !Dead(tgt) ? tgt.Transform.position : c;
                var to = FlatV(tp - transform.position);
                float d = to.magnitude;
                if (d < 34f) break;
                // desce da altura do horizonte ate ~20 m acima do alvo
                float yWant = Mathf.Lerp(Mathf.Max(tp.y, TopAhead(transform.position)) + 20f + _talon, from.y, Mathf.Clamp01((d - 34f) / far));
                float vy = Mathf.Clamp((yWant - transform.position.y) * 0.5f, -4f, 5f);
                Fly(to.normalized * ArriveSpeed + Vector3.up * vy, 5f, 8f);
                Anim(CorujaPose.Chegada);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;

            // 6) chega rugindo (clipe MaeRugido): o bater das asas empurra quem esta perto
            BossFx.Send(_boss, BossFx.CorMae, BossFx.Center(_boss), Vector3.zero);
            var hold = transform.position;
            bool pushed = false;
            for (float t = 0f; t < 2.2f && !Gone; t += Dt)
            {
                var face = !Dead(tgt) ? FlatV(tgt.Transform.position - transform.position) : FlatV(transform.forward);
                Hover(hold, face, 5);
                if (!pushed && t > 1.2f)
                {
                    pushed = true;
                    var g = BossFx.Ground(BossFx.Center(_boss));
                    foreach (var p in Alive())
                    {
                        var d = FlatV(p.Transform.position - g);
                        if (d.magnitude > 30f) continue;
                        BossFx.Push(_boss, p, (d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward) * 9f + Vector3.up * 3f);
                    }
                }
                yield return new WaitForFixedUpdate();
            }
            BossManager.ToggleImmortal(false);
            _changing = false;
            _action = null;
            float now = Time.time;
            _nextAttack = now + 1.5f;
            _maeSwoopReady = now + 1.5f;
            _slamReady = now + 4f;
            _maeScreamReady = now + 6f;
            _maeRainReady = now + 5f;
            _volleyReady = now + 2.5f;
            _hailReady = now + 4f;
            _looseReady = now + 6f;
            Plugin.L.LogInfo($"[coruja] Coruja-mae na luta (garras {_talon:0.0} m abaixo da raiz, vida {_boss.Hp}/{MaxHp:0})");
        }

        /// <summary>Garras abaixo da raiz com o corpo ja grande (a pose roda no host); sem pose, pela proporcao do filhote.</summary>
        private void MeasureTalons()
        {
            float guess = 0.55f * S;
            float d = transform.position.y - CorujaPose.Talons(_boss).y;
            _talon = CorujaMae.SizeOf(_boss) > S * 0.9f && d > 0.3f ? Mathf.Clamp(d, 0.3f * S, 1.2f * S) : guess;
            MaeTalon = _talon;
        }

        // ------------------------------------------------------------------ voo e escolha

        /// <summary>
        /// Voo entre ataques, no ritmo da baleia mutante: volta rapida (40 m/s) em volta do alvo a ~38 m e ~16 m do chao, e
        /// a cada 1 a 2 s uma guinada brusca de 0,5 a 0,8 s a 56 m/s: troca o lado da volta, mergulha ate perto do alvo e
        /// sai, ou abre para longe. Nunca fica parada.
        /// </summary>
        private void MaeCruise(float now)
        {
            if (now >= _retarget || Dead(_target))
            {
                _retarget = now + 4f;
                var pick = PickMae(Alive());
                if (pick) _target = pick;
            }
            var p = transform.position;
            Vector3 c = !Dead(_target) ? _target.Transform.position : BossFx.IslandCenter(p);
            var rel = FlatV(p - c);
            float dist = rel.magnitude;
            var radial = dist > 0.5f ? rel / dist : FlatV(transform.forward).normalized;
            if (now >= _jukeAt)
            {
                _jukeAt = now + 1f + (float)_rng.NextDouble() * 1.2f;
                _jukeUntil = now + 0.5f + (float)_rng.NextDouble() * 0.3f;
                Jukes++;
                double r = _rng.NextDouble();
                if (r < 0.35) { _orbit = -_orbit; _juke = Vector3.Cross(Vector3.up, radial) * _orbit; }       // corta para o outro lado
                else if (r < 0.7) _juke = (-radial + Vector3.Cross(Vector3.up, radial) * _orbit * 0.4f).normalized; // mergulha no alvo e passa
                else _juke = (radial + Vector3.Cross(Vector3.up, radial) * _orbit * 0.6f).normalized;          // abre para longe
            }
            var tangent = Vector3.Cross(Vector3.up, radial) * _orbit;
            const float R = 38f, H = 16f, speed = 40f, burst = 56f;
            var dir = (tangent - radial * Mathf.Clamp((dist - R) / 10f, -1.3f, 1.3f)).normalized;
            bool juking = now < _jukeUntil;
            var flat = juking ? _juke * burst : dir * speed;
            float yWant = Mathf.Max(c.y, TopAhead(p)) + H + _talon + Mathf.Sin(now * 1.7f) * 4f; // sobe e desce sem parar
            float vy = Mathf.Clamp((yWant - p.y) * 0.9f, -12f, 12f);
            try
            {
                var fv = FlatV(_vel);
                if (fv.sqrMagnitude > 1f && Physics.SphereCast(p, 6f, fv.normalized, out _, fv.magnitude * 1.2f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    vy = 16f;
            }
            catch { }
            Fly(flat + Vector3.up * vy, juking ? 95f : 75f, 6f); // curva fechada a 40 m/s pede ~42 m/s2
            Anim(vy > 3f ? (byte)4 : (byte)1);
        }

        /// <summary>Metade das vezes o mais longe que ela enxerga (quem atira de longe tambem e cacado), metade o mais perto.</summary>
        private Player PickMae(List<Player> players)
        {
            var from = BossFx.Center(_boss);
            var vis = players.Where(p => Sees(from, p)).ToList();
            if (vis.Count == 0) return null;
            if (vis.Count == 1) return vis[0];
            var sorted = vis.OrderBy(p => (p.Transform.position - from).sqrMagnitude).ToList();
            return _rng.NextDouble() < 0.5 ? sorted[sorted.Count - 1] : sorted[0];
        }

        private string ChooseMae(float now, Player target)
        {
            if (!string.IsNullOrEmpty(Force)) { var f = Force; Force = null; return f; }
            bool far = Flat(target.Transform.position - transform.position) > 40f;
            var opts = new List<(string name, int w)>();
            if (now >= _maeSwoopReady) opts.Add(("rasante", 4));
            if (now >= _slamReady) opts.Add(("garras", far ? 4 : 2));
            if (now >= _maeScreamReady) opts.Add(("grito", far ? 1 : 3));
            if (now >= _maeRainReady) opts.Add(("chuva", Alive().Count > 1 ? 3 : 2));
            if (now >= _volleyReady) opts.Add(("penas", far ? 4 : 2));
            if (opts.Count == 0) return null;
            int total = opts.Sum(o => o.w), r = _rng.Next(total);
            foreach (var o in opts) { if (r < o.w) return o.name; r -= o.w; }
            return opts[0].name;
        }

        private void StartMae(string pick, Player target, float now)
        {
            Plugin.L.LogInfo($"[coruja] mae: {pick}");
            switch (pick)
            {
                case "rasante": _maeSwoopReady = now + 4f; _action = StartCoroutine(Run(MaeSwoop(target, false))); break;
                case "garras": _slamReady = now + 5f; _action = StartCoroutine(Run(MaeSlam(target))); break;
                case "grito": _maeScreamReady = now + 7f; _action = StartCoroutine(Run(MaeScream(target))); break;
                case "chuva": _maeRainReady = now + 6f; _action = StartCoroutine(Run(MaeRain(target))); break;
                case "penas": _volleyReady = now + 4.5f; _action = StartCoroutine(Run(MaeVolley(target))); break;
                case "granizo": _hailReady = 0f; _nextAttack = now; break;
                case "soltas": _looseReady = 0f; _nextAttack = now; break;
                default: _nextAttack = now; break;
            }
        }

        /// <summary>Circula rapido em volta de 'center' (raio 'r', 'speed' m/s), na altura dele.</summary>
        private void Circle(Vector3 center, float r, float speed, Vector3 look)
        {
            var rel = FlatV(transform.position - center);
            var radial = rel.sqrMagnitude > 0.25f ? rel.normalized : FlatV(transform.forward).normalized;
            var tangent = Vector3.Cross(Vector3.up, radial) * _orbit;
            var dir = (tangent - radial * Mathf.Clamp((rel.magnitude - r) / 6f, -1f, 1f)).normalized;
            float vy = Mathf.Clamp((center.y - transform.position.y) * 1f, -8f, 8f);
            Fly(dir * speed + Vector3.up * vy, 60f, 3f, FlatV(look - transform.position));
            Anim(4);
        }

        // ------------------------------------------------------------------ ameacas que nao param o voo

        private void MaePassives(float now)
        {
            float k = Slowed ? 1.25f : 1f;
            if (now >= _hailReady) { _hailReady = now + 7.5f * k; Hail(); }
            if (now >= _looseReady) { _looseReady = now + 5f * k; LooseFeathers(); }
        }

        /// <summary>Granizo: uma estalactite onde cada jogador vai estar daqui a ~1 s (quem esta sob teto escapa).</summary>
        private void Hail()
        {
            var players = Alive().Where(OpenSky).ToList();
            if (players.Count == 0) return;
            Hails++;
            foreach (var p in players) StartCoroutine(Icicle(Lead(p, 0.9f), 1.4f * (Slowed ? 1.2f : 1f), HailR, HailDmg, 1.9f));
        }

        /// <summary>Penas soltas: leque de 3 em quem esta longe (a mais de 38 m) e a vista.</summary>
        private void LooseFeathers()
        {
            var from = BossFx.Center(_boss);
            foreach (var p in Alive())
                if (Flat(p.Transform.position - from) > 38f && Sees(from, p))
                    Fan(p, 3, 8f);
        }

        // ------------------------------------------------------------------ penas

        private Vector3 FeatherOrigin() => BossFx.Center(_boss) + FlatV(transform.forward).normalized * (0.3f * S) - Vector3.up * (0.1f * S);

        /// <summary>Leque de 'count' penas com 'spread' graus entre elas, mirando onde o alvo vai estar quando elas chegarem.</summary>
        private void Fan(Player target, int count, float spread)
        {
            if (Dead(target)) return;
            float speed = FeatherSpeed * (Slowed ? 0.85f : 1f);
            var from = FeatherOrigin();
            var chest = target.Transform.position + Vector3.up * 1.0f;
            float tof = Mathf.Min((chest - from).magnitude / speed, 2.2f);
            var aim = Lead(target, tof) + Vector3.up * 1.0f;
            var dir = (aim - from).normalized;
            for (int i = 0; i < count; i++)
            {
                float a = (i - (count - 1) * 0.5f) * spread;
                var d = Quaternion.AngleAxis(a, Vector3.up) * dir;
                StartCoroutine(Feather(from + Vector3.Cross(Vector3.up, d).normalized * (a * 0.08f), d * speed));
            }
        }

        private static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return (a + ab * t - p).magnitude;
        }

        /// <summary>
        /// Uma pena de gelo: o servidor anda com ela em linha reta (o cliente desenha a mesma linha pelo evento 2081),
        /// para no cenario e fere o primeiro jogador que passar a ~1,25 m dela.
        /// </summary>
        private IEnumerator Feather(Vector3 origin, Vector3 vel)
        {
            Feathers++;
            BossFx.Send(_boss, BossFx.CorPena, origin, vel);
            var p = origin;
            float life = FeatherRange / Mathf.Max(1f, vel.magnitude);
            for (float t = 0f; t < life && !Gone; t += Dt)
            {
                var next = p + vel * Dt;
                if (Physics.Linecast(p, next, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) yield break;
                foreach (var pl in Alive())
                {
                    var feet = pl.Transform.position;
                    if (Mathf.Min(SegDist(feet + Vector3.up * 0.5f, p, next), SegDist(feet + Vector3.up * 1.4f, p, next)) > FeatherR) continue;
                    FeatherHits++;
                    Hit(pl, FeatherDmg, 2, vel.normalized * 5f + Vector3.up * 2f);
                    yield break;
                }
                p = next;
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ Rasante Colossal

        private IEnumerator MaeSwoop(Player target, bool chained)
        {
            int passes = chained ? 2 : (_rng.NextDouble() < 0.4 ? 3 : 2);
            Vector3 firstDir = Vector3.zero;
            for (int k = 0; k < passes && !Gone; k++)
            {
                if (Dead(target)) target = PickMae(Alive());
                if (!target) break;
                var tp = Lead(target, 0.35f);

                // direcao: dela para o alvo; as outras cruzam a primeira em X (70 a 110 graus)
                Vector3 dir;
                if (k == 0) dir = FlatV(tp - transform.position);
                else dir = Quaternion.Euler(0f, (_rng.Next(2) == 0 ? 1f : -1f) * (70f + (float)_rng.NextDouble() * 40f), 0f) * firstDir;
                if (dir.sqrMagnitude < 1f) dir = FlatV(transform.forward);
                dir.Normalize();
                if (k == 0) firstDir = dir;

                // arma o bote 18 m acima do inicio da linha (40 m antes do alvo)
                var startG = BossFx.Ground(tp - dir * 40f);
                var hover = startG + Vector3.up * (18f + _talon);
                hover.y = Mathf.Max(hover.y, tp.y + 18f + _talon);
                var d0 = dir;
                yield return FlyTo(() => hover, 60f, 8f, k == 0 ? 2.2f : 1.6f, () => d0, 4f);
                if (Gone) yield break;

                float warn = (k == 0 && !chained ? 1.1f : 0.8f) * (Slowed ? 1.2f : 1f);
                Swoops++;
                MaeSwoops++;
                LastWarn = startG;
                Plugin.L.LogInfo($"[coruja] Rasante Colossal ({k + 1}/{passes}), aviso {warn:0.0} s");
                BossFx.Send(_boss, BossFx.CorRasante, startG, new Vector3(dir.x * MaeSwoopLen, warn, dir.z * MaeSwoopLen));
                for (float t = 0f; t < warn && !Gone; t += Dt)
                {
                    Hover(hover + Vector3.up * (t / warn) * 3f, dir);
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;

                // passada: as garras rente ao chao, ate 46 m/s; o tronco (14 m) bate e as asas varrem ate 17 m
                Anim(2);
                var hit = new HashSet<Player>();
                float s = 0f, v = 14f;
                var from = transform.position;
                float h0 = _talon + 1.2f;
                while (s < MaeSwoopLen && !Gone)
                {
                    float slow = Slow;
                    v = Mathf.Min(MaeSwoopSpeed, v + 110f * Dt);
                    s += v * slow * Dt;
                    var g = BossFx.Ground(startG + dir * s);
                    float h = Mathf.Lerp(Mathf.Max(h0, from.y - g.y), h0, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / 16f)));
                    var aim = new Vector3(g.x, Mathf.Lerp(transform.position.y, g.y + h, 0.5f), g.z);
                    var pos = Vector3.MoveTowards(transform.position, aim, Mathf.Max(v, 22f) * 1.6f * slow * Dt);
                    _vel = (pos - transform.position) / Dt;
                    transform.position = pos;
                    _roll = Mathf.Lerp(_roll, 0f, 0.2f);
                    Face(_vel, 10f);
                    var B = BossFx.Center(_boss);
                    foreach (var p in Alive())
                    {
                        if (hit.Contains(p)) continue;
                        var rel = FlatV(p.Transform.position - B);
                        float along = Vector3.Dot(rel, dir);
                        if (Mathf.Abs(along) > 9f) continue;
                        var lat = rel - dir * along;
                        float py = p.Transform.position.y;
                        // o tronco pega quem esta embaixo dele, nao quem esta 20 m abaixo enquanto ela ainda desce
                        if (lat.magnitude <= MaeCore && py < B.y + 3f && py > g.y - 3f && py > B.y - _talon - 3f)
                        {
                            hit.Add(p);
                            _snatchHold = Time.time + 0.8f;
                            Hit(p, MaeSwoopDmg, 1, dir * 16f + Vector3.up * 6f);
                        }
                        else if (lat.magnitude <= MaeWing && Mathf.Abs(py + 1f - B.y) < 7f)
                        {
                            hit.Add(p);
                            WingHits++;
                            _snatchHold = Time.time + 0.8f;
                            var side = lat.sqrMagnitude > 0.01f ? lat.normalized : Vector3.Cross(Vector3.up, dir);
                            Hit(p, MaeWingDmg, 1, side * 12f + dir * 5f + Vector3.up * 4f);
                        }
                    }
                    if (TrySnatch(hit)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (hit.Count > 0) Plugin.L.LogInfo($"[coruja] rasante colossal acertou {hit.Count}");
                if (Gone) yield break;
                if (_carry != null) { yield return Carry(dir); yield break; }
                _vel = dir * MaeSwoopSpeed;

                // saida: sobe em arco para dentro da nevoa (janela de dano); entre as passadas e curta
                float outT = k + 1 < passes ? 0.6f : 1.1f;
                for (float t = 0f; t < outT && !Gone; t += Dt)
                {
                    Fly(dir * 34f + Vector3.up * 14f, 60f, 2f);
                    Anim(4);
                    if (TrySnatch(hit)) break;
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;
                if (_carry != null) { yield return Carry(dir); yield break; }
            }
        }

        // ------------------------------------------------------------------ Mergulho das Garras

        private IEnumerator MaeSlam(Player target)
        {
            Slams++;
            Alerts++;
            int hp0 = _boss.Hp;
            float warn = 1.0f * (Slowed ? 1.2f : 1f);
            Plugin.L.LogInfo("[coruja] Mergulho das Garras");
            BossFx.Send(_boss, BossFx.CorAlerta, target.Transform.position, new Vector3(0f, warn, 0f));
            // arma: sobe e vira para o alvo; se ele esta longe, ja vem chegando (nao ha distancia segura)
            for (float t = 0f; t < warn && !Gone; t += Dt)
            {
                if (Dead(target)) break;
                var tp = target.Transform.position;
                var to = FlatV(tp - transform.position);
                float d = to.magnitude;
                var hor = d > 35f ? to.normalized * 40f : -to.normalized * 4f;
                float vy = Mathf.Clamp((tp.y + 24f + _talon - transform.position.y) * 1.2f, -10f, 14f);
                Fly(hor + Vector3.up * vy, 60f, 4f, to);
                if (_vel.magnitude < 6f) Face(to, 8f);
                Anim(3);
                yield return new WaitForFixedUpdate();
            }
            if (Gone || Dead(target)) yield break;

            BossFx.Send(_boss, BossFx.CorGarras, target.Transform.position, new Vector3(0f, 1f, 0f));
            Anim(6);
            Vector3? locked = null;
            float speed = Mathf.Max(14f, _vel.magnitude);
            bool landed = false;
            var at = Vector3.zero;
            for (float t = 0f; t < 4.5f && !Gone; t += Dt)
            {
                if (Dead(target) && locked == null) locked = BossFx.Ground(transform.position + FlatV(_vel) * 0.5f);
                var tp = locked ?? target.Transform.position;
                var aimG = BossFx.Ground(tp);
                var talons = CorujaPose.Talons(_boss);
                var to = aimG + Vector3.up * 0.4f - talons;
                speed = Mathf.Min(SlamSpeed, speed + 70f * Dt);
                // trava o ponto a ~0,5 s do impacto: dá para sair correndo de lado no ultimo instante
                if (locked == null && to.magnitude / Mathf.Max(1f, speed * Slow) < 0.5f) locked = aimG;
                if (hp0 - _boss.Hp >= 3500)
                {
                    Plugin.L.LogInfo("[coruja] mergulho cancelado pelo dano");
                    BossFx.Send(_boss, BossFx.CorDor, transform.position, Vector3.zero);
                    break;
                }
                // alvo sob teto: desiste (pelo ceu em cima dele; a linha reta das garras ate ele pega morro no caminho e o
                // voo ja passa por cima do cenario)
                if (locked == null && !Dead(target) && !OpenSky(target)) break;
                if (talons.y - aimG.y < 1.8f && Flat(to) < 7f) { landed = true; at = aimG; break; }
                // chao desigual sob as asas segura a raiz mais alto: encostou no piso perto do ponto, crava
                if (transform.position.y - (TopWide(transform.position) + _talon) < 1.2f && Flat(to) < 8f) { landed = true; at = aimG; break; }
                // passou do ponto: crava onde estiver
                if (t > 0.6f && Vector3.Dot(_vel, to) < 0f && to.magnitude > 8f) { landed = true; at = BossFx.Ground(talons); break; }
                Fly(to.normalized * speed, 140f, 0.3f);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            var fw = FlatV(_vel.sqrMagnitude > 1f ? _vel : transform.forward);
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            fw.Normalize();
            if (landed)
            {
                SlamHits++;
                LastWarn = at;
                BossFx.Send(_boss, BossFx.CorImpacto, at, new Vector3(SlamCore, SlamOuter, 0f));
                int n = 0;
                foreach (var p in Alive())
                {
                    var d = p.Transform.position - at;
                    if (Mathf.Abs(d.y) > 5f) continue;
                    d.y = 0f;
                    var outw = d.sqrMagnitude > 0.01f ? d.normalized : fw;
                    if (d.magnitude <= SlamCore) { Hit(p, SlamDmg, 2, Vector3.up * 14f + outw * 6f); n++; }
                    else if (d.magnitude <= SlamOuter) { Hit(p, SlamOuterDmg, 1, outw * 12f + Vector3.up * 4f); n++; }
                }
                if (n > 0) Plugin.L.LogInfo($"[coruja] garras acertaram {n}");
                // presa no chao 0,8 s: a janela para quem luta de perto
                _vel = Vector3.zero;
                var sit = transform.position;
                for (float t = 0f; t < 0.8f && !Gone; t += Dt)
                {
                    Hover(sit, fw, 3);
                    yield return new WaitForFixedUpdate();
                }
                if (Gone) yield break;
                // decola com uma rajada das asas (empurra, sem dano)
                Gusts++;
                BossFx.Send(_boss, BossFx.CorRajada, at, new Vector3(16f, 0f, 0f));
                foreach (var p in Alive())
                {
                    var d = FlatV(p.Transform.position - at);
                    if (d.magnitude > 16f || Mathf.Abs(p.Transform.position.y - at.y) > 6f) continue;
                    BossFx.Push(_boss, p, (d.sqrMagnitude > 0.01f ? d.normalized : fw) * 9f + Vector3.up * 3f);
                }
            }
            for (float t = 0f; t < 0.9f && !Gone; t += Dt)
            {
                Fly(fw * 24f + Vector3.up * 18f, 80f, 1f);
                Anim(4);
                yield return new WaitForFixedUpdate();
            }
        }

        // ------------------------------------------------------------------ Grito Colossal

        private IEnumerator MaeScream(Player target)
        {
            var tp = target.Transform.position;
            var away = FlatV(transform.position - tp);
            if (away.sqrMagnitude < 1f) away = -FlatV(transform.forward);
            var spot = BossFx.Ground(tp + away.normalized * 26f);
            spot.y = Mathf.Max(spot.y, tp.y) + 16f + _talon;
            yield return FlyTo(() => spot, 55f, 7f, 2.2f, () => FlatV(tp - transform.position));
            if (Gone) yield break;

            Screams++;
            MaeScreams++;
            LastWarn = BossFx.Ground(transform.position);
            float warn = 1.3f * (Slowed ? 1.15f : 1f);
            Plugin.L.LogInfo("[coruja] Grito Colossal");
            BossFx.Send(_boss, BossFx.CorGritoMae, BossFx.Center(_boss), new Vector3(4.5f, warn, MaeScreamR));
            for (float t = 0f; t < warn && !Gone; t += Dt)
            {
                var face = !Dead(target) ? FlatV(target.Transform.position - transform.position) : FlatV(transform.forward);
                Hover(spot, face, 5);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            // golpe: fere quem ela ve a ate 48 m (a lentidao e de cada cliente)
            var c = BossFx.Center(_boss);
            foreach (var p in Alive())
                if (BossFx.ScreamReaches(c, p, MaeScreamR)) Hit(p, MaeScreamDmg, 0, Vector3.zero);
            for (float t = 0f; t < 0.3f && !Gone; t += Dt)
            {
                Hover(spot, FlatV(transform.forward), 5);
                yield return new WaitForFixedUpdate();
            }
            if (Gone) yield break;
            if (_rng.NextDouble() < 0.55)
            {
                var t2 = PickMae(Alive());
                if (t2) { _maeSwoopReady = Time.time + 7f; yield return MaeSwoop(t2, true); }
            }
        }

        // ------------------------------------------------------------------ Nevasca de Estalactites

        private IEnumerator MaeRain(Player target)
        {
            var tp0 = target.Transform.position;
            var hover = BossFx.Ground(tp0) + Vector3.up * (26f + _talon);
            hover.y = Mathf.Max(hover.y, tp0.y + 26f + _talon);
            yield return FlyTo(() => hover, 55f, 8f, 2.2f, () => FlatV(tp0 - transform.position));
            if (Gone) yield break;
            Rains++;
            MaeRains++;
            Plugin.L.LogInfo("[coruja] Nevasca de Estalactites");
            for (int v = 0; v < 2 && !Gone; v++)
            {
                if (Dead(target)) target = PickMae(Alive());
                var players = Alive();
                if (players.Count == 0) break;
                var tp = target ? target.Transform.position : tp0;
                var pts = new List<Vector3>();
                foreach (var p in players)
                {
                    if (OpenSky(p)) pts.Add(Lead(p, 0.9f));
                    if (v == 0)
                        for (int i = 0; i < 3; i++)
                        {
                            double ang = _rng.NextDouble() * Math.PI * 2, r = 3 + _rng.NextDouble() * 4;
                            pts.Add(p.Transform.position + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r)));
                        }
                }
                if (v == 1)
                    for (int i = 0; i < 6; i++)
                    {
                        double ang = _rng.NextDouble() * Math.PI * 2, r = _rng.NextDouble() * 10;
                        pts.Add(tp + new Vector3((float)(Math.Cos(ang) * r), 0f, (float)(Math.Sin(ang) * r)));
                    }
                float warn = (v == 0 ? 1.25f : 1.05f) * (Slowed ? 1.2f : 1f);
                if (pts.Count > 0) LastWarn = pts[0];
                foreach (var pt in pts) StartCoroutine(Icicle(pt, warn, MaeIcicleR, MaeIcicleDmg, 2.5f));
                for (float t = 0f; t < warn + 0.45f && !Gone; t += Dt)
                {
                    Circle(hover, 12f, 28f, tp);
                    yield return new WaitForFixedUpdate();
                }
            }
        }

        // ------------------------------------------------------------------ Vendaval de Penas

        private IEnumerator MaeVolley(Player target)
        {
            Volleys++;
            var tp = target.Transform.position;
            var back = FlatV(transform.position - tp);
            float keep = Mathf.Clamp(back.magnitude, 30f, 55f);
            if (back.sqrMagnitude < 1f) back = -FlatV(transform.forward);
            var spot = BossFx.Ground(tp + back.normalized * keep);
            spot.y = Mathf.Max(spot.y, tp.y) + 20f + _talon;
            yield return FlyTo(() => spot, 55f, 8f, 1.8f, () => FlatV(tp - transform.position));
            if (Gone) yield break;
            float warn = 0.8f * (Slowed ? 1.2f : 1f);
            Plugin.L.LogInfo("[coruja] Vendaval de Penas");
            BossFx.Send(_boss, BossFx.CorPenas, BossFx.Center(_boss), new Vector3(0f, warn, 0f));
            for (float t = 0f; t < warn && !Gone; t += Dt)
            {
                var face = !Dead(target) ? FlatV(target.Transform.position - transform.position) : FlatV(transform.forward);
                Hover(spot, face, 5);
                yield return new WaitForFixedUpdate();
            }
            for (int beat = 0; beat < 3 && !Gone; beat++)
            {
                if (Dead(target)) target = PickMae(Alive());
                if (!target) break;
                Fan(target, 5, 7f);
                // de lado a lado entre as batidas (alvo dificil para quem mira nela)
                var toT = FlatV(target.Transform.position - transform.position);
                var side = Vector3.Cross(Vector3.up, toT.sqrMagnitude > 1f ? toT.normalized : FlatV(transform.forward).normalized) * (beat % 2 == 0 ? 1f : -1f);
                for (float t = 0f; t < 0.55f && !Gone; t += Dt)
                {
                    Fly(side * 24f + Vector3.up * Mathf.Clamp((spot.y - transform.position.y) * 0.8f, -6f, 6f), 90f, 3f, FlatV(target.Transform.position - transform.position));
                    Anim(4);
                    yield return new WaitForFixedUpdate();
                }
            }
        }
    }
}
