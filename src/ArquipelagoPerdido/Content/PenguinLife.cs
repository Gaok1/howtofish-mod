using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Um pinguim de praia. Duas metades:
    ///  - cerebro (so no servidor, e so enquanto o servidor simula o corpo): anda em bando atras do ponto de encontro do
    ///    PenguinFlock, para, olha quem chega perto; ao ver alguem comer um pinguim corre para a agua, nada para longe,
    ///    espera um tempo e volta para a praia. Solto da mao, rola, levanta e sai correndo um pouco.
    ///    O movimento e so velocidade no Rigidbody: o RigidbodySync do jogo leva a posicao para os outros jogadores.
    ///  - corpo (em todo mundo): gingado, passos, asas, cabeca, piscada, nado de barriga, desespero na mao do jogador e
    ///    olhos em X quando esta sendo comido. Tudo tirado da velocidade observada, sem nada novo na rede.
    /// </summary>
    internal sealed class PenguinLife : MonoBehaviour
    {
        internal static readonly List<PenguinLife> All = new List<PenguinLife>();

        private enum Mode { Wander, Flee, Swim, Sea, Return, Recover }

        public Item Item { get; private set; }
        private Rigidbody _rig;
        private RigidbodySync _sync;

        // ---- partes
        private Transform _vis, _body, _head, _wingL, _wingR, _footL, _footR;
        private GameObject _eyes, _eyesX;
        private Vector3 _footL0, _footR0;
        private Vector3 _eyes0, _eyesP0, _eyesC;
        private bool _parts;

        // ---- cerebro (servidor)
        internal PenguinFlock Flock;
        private Mode _mode = Mode.Wander;
        private Vector3 _offset, _home, _entry, _sea, _threat;
        private bool _hasHome;
        private float _nextOffset, _pauseUntil, _nextPause, _fleeAt = -1f, _seaUntil, _recoverStart, _stuck, _runUntil;
        private const float RunSpeed = 3.6f, SlideSpeed = 5.8f, SwimSpeed = 5.2f;
        private const float SlideDuration = 1.05f;
        private float _walkSpeed, _yawWant, _runUp, _slideUntil, _nextSlide;
        private bool Sliding => _mode == Mode.Flee && Time.time < _slideUntil;
        private float _fleeStart, _fleeProgress, _fleeBest;
        private bool _wasHeld, _standing = true;
        private Vector3 _lastPos;

        // ---- corpo (todos)
        private Vector3 _prevPos;
        private float _speed, _step, _stroke, _sampleTime, _seed;
        private float _headYaw, _headPitch, _headTilt, _lookYaw, _lookPitch, _nextLook;
        private float _nextBlink, _blinkStart = -9f;
        private float _nextFidget, _fidgetStart = -9f;
        private int _fidgetKind;
        private float _swimW, _slideW, _heldW;
        private bool _wasRunning, _inSurf;
        // ---- faro (1.2.4): o anfitriao cria o PenguinSniff no domesticado; o ciscar anima em todos
        private PenguinSniff _sniff;
        private float _peckUntil, _peckW;
        private const float SniffSpeed = 2.6f;

        public bool IsHeld => Item && (Item.Holder || Item.SyncedHolder || Item.IsInInventory);
        internal string ModeName => _mode.ToString();
        /// <summary>Ultimo passo da fisica (para os testes): velocidade pedida, no chao, na agua, distancia ao alvo.</summary>
        internal string Debug = "sem passo do servidor";
        internal float Speed => _speed;

        /// <summary>1.2.4: cisca por 'seconds' (0 para). O anfitriao chama pelo faro; o cliente, pelo estado do monte.</summary>
        internal void Peck(float seconds) => _peckUntil = seconds > 0f ? Time.time + seconds : 0f;

        /// <summary>Teste: quem esta fugindo ou no mar volta agora.</summary>
        internal void DevReturnNow()
        {
            _fleeAt = -1f;
            _seaUntil = Time.time;
            if (_mode == Mode.Flee || _mode == Mode.Swim) _mode = Mode.Sea;
        }

        private void Awake()
        {
            Item = GetComponent<Item>();
            _rig = GetComponent<Rigidbody>();
            _sync = GetComponent<RigidbodySync>();
            _vis = transform.Find("PinguimVis");
            var feet = _vis ? _vis.Find("Pes") : null;
            _body = feet ? feet.Find("corpo_piv") : null;
            _head = _body ? _body.Find("cabeca_piv") : null;
            _wingL = _body ? _body.Find("asa_e_piv") : null;
            _wingR = _body ? _body.Find("asa_d_piv") : null;
            _footL = feet ? feet.Find("pe_e_piv") : null;
            _footR = feet ? feet.Find("pe_d_piv") : null;
            _eyes = _head && _head.Find("olhos") ? _head.Find("olhos").gameObject : null;
            _eyesX = _head && _head.Find("olhos_x") ? _head.Find("olhos_x").gameObject : null;
            _parts = _body && _head && _wingL && _wingR && _footL && _footR;
            if (_footL) _footL0 = _footL.localPosition;
            if (_footR) _footR0 = _footR.localPosition;
            if (_eyes)
            {
                _eyes0 = _eyes.transform.localScale;
                _eyesP0 = _eyes.transform.localPosition;
                var mf = _eyes.GetComponent<MeshFilter>();
                _eyesC = mf && mf.sharedMesh ? mf.sharedMesh.bounds.center : Vector3.zero;
            }
            _seed = Random.Range(0f, 100f);
            _walkSpeed = Random.Range(0.5f, 0.75f);
            _offset = RandomOffset();
            _nextBlink = Time.time + Random.Range(1f, 4f);
            _nextFidget = Time.time + Random.Range(3f, 9f);
            _nextPause = Time.time + Random.Range(3f, 8f);
        }

        private void OnEnable()
        {
            All.Add(this);
            _prevPos = transform.position;
            _lastPos = transform.position;
            _sampleTime = _speed = _slideW = _swimW = _heldW = 0f;
            _step = _stroke = Mathf.Repeat(_seed, 1f);
            _inSurf = _wasRunning = false;
            _slideUntil = _nextSlide = _runUp = _stuck = 0f;
        }

        private void OnDisable() => All.Remove(this);

        private static Vector3 RandomOffset()
        {
            var r = Random.insideUnitCircle * 1.7f;
            return new Vector3(r.x, 0f, r.y);
        }

        // ================================================================== cerebro

        private bool ServerDrives =>
            Server.Instance && Server.Instance.IsServerInitialized && _sync && _sync.IsSimulatedLocal && !_rig.isKinematic;

        internal Vector3 EyePos => transform.position + transform.up * (Penguins.Height * 0.3f);

        /// <summary>Enxerga o ponto? (ate 18 m, sem pedra ou casa no meio)</summary>
        internal bool Sees(Vector3 p)
        {
            var e = EyePos;
            if ((p - e).sqrMagnitude > 18f * 18f) return false;
            return !Physics.Linecast(e, p, GameInfo.LevelLayer);
        }

        internal void StartFlee(Vector3 threat, float delay)
        {
            var pet = GetComponent<PenguinPet>();
            if (pet && pet.Tamed) return;
            // Novos avisos nao zeram a arrancada nem mudam o destino no meio da fuga.
            if (IsHeld || _fleeAt >= 0f || _mode == Mode.Flee || _mode == Mode.Swim) return;
            _threat = threat;
            _fleeAt = Time.time + delay;
        }

        private void FixedUpdate()
        {
            bool held = IsHeld;
            // em pe: so gira em volta do eixo vertical (quem simula aplica; nos outros o corpo e cinematico)
            _rig.constraints = !held && _standing ? RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ : RigidbodyConstraints.None;
            if (held) { _wasHeld = true; return; }
            var controlledPet = GetComponent<PenguinPet>();
            if (PenguinTaming.Ready && controlledPet && controlledPet.Tamed && _sync && !_sync.IsSimulatedLocal)
                _sync.StartSimulateLocal();
            if (!ServerDrives) return;
            float dt = Time.fixedDeltaTime;
            var pos = _rig.position;
            float water = WaterManager.GetWaterHeight(pos);
            bool inWater = pos.y < water + 0.05f;
            bool grounded = Physics.Raycast(pos, Vector3.down, Penguins.Center + 0.15f, GameInfo.LevelLayer | GameInfo.BoatLayer);

            if (_wasHeld)
            {
                // acabou de ser solto/jogado: deixa rolar e depois levanta
                _wasHeld = false;
                _mode = Mode.Recover;
                _standing = false;
                _recoverStart = Time.time;
                _threat = NearestPlayerPos(pos) ?? pos - transform.forward;
            }
            if (!_hasHome) { _home = pos; _hasHome = true; }
            if (!Flock) Flock = NearestFlock(pos);
            var companion = GetComponent<PenguinPet>();
            if (companion && companion.Tamed && _mode != Mode.Recover)
            {
                _mode = Mode.Wander;
                _fleeAt = -1f;
            }
            if (companion && companion.Tamed && !_sniff) _sniff = GetComponent<PenguinSniff>() ?? gameObject.AddComponent<PenguinSniff>();
            Vector3? smell = _sniff && companion && companion.Tamed ? _sniff.Target : null;
            if (_fleeAt >= 0f && Time.time >= _fleeAt && _mode != Mode.Recover)
            {
                _fleeAt = -1f;
                BeginFlee(pos);
            }

            Vector3 target = pos;
            float speed = 0f;
            switch (_mode)
            {
                case Mode.Recover:
                {
                    float t = Time.time - _recoverStart;
                    if (!_standing)
                    {
                        bool calm = _rig.linearVelocity.sqrMagnitude < 1f && (grounded || inWater);
                        if ((calm && t > 0.6f) || t > 4f)
                        {
                            // levanta: volta a ficar de pe, com o bico para onde estava virado
                            var f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                            if (f.sqrMagnitude < 0.01f) f = Vector3.ProjectOnPlane(transform.up, Vector3.up);
                            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
                            var up = Quaternion.LookRotation(f.normalized, Vector3.up);
                            _rig.MoveRotation(Quaternion.RotateTowards(_rig.rotation, up, 540f * dt));
                            _rig.angularVelocity = Vector3.zero;
                            if (Quaternion.Angle(_rig.rotation, up) < 3f)
                            {
                                _standing = true;
                                _runUntil = Time.time + (companion && companion.Tamed ? 0f : 2.2f);
                            }
                        }
                        return;
                    }
                    // de pe: corre um pouco para longe de quem pegou, depois volta ao que fazia
                    if (Time.time < _runUntil)
                    {
                        var away = pos - _threat; away.y = 0f;
                        if (away.sqrMagnitude < 0.01f) away = transform.forward;
                        target = pos + away.normalized * 3f;
                        speed = 2.6f;
                    }
                    else if (_seaUntil > Time.time) BeginFlee(pos); // estava fugindo: volta a fugir
                    else _mode = Mode.Wander;
                    break;
                }
                case Mode.Wander:
                {
                    if (companion && companion.Tamed)
                    {
                        var owner = companion.Leader;
                        if (!smell.HasValue && (!owner || !owner.Transform || owner.Dying.IsDead)) break;
                        // 1.2.4: farejando, vai ao ponto do faro (passo decidido, para o dono acompanhar) e para ali para ciscar
                        target = smell ?? owner.Transform.position - owner.Transform.forward * 1.8f;
                        var delta = target - pos; delta.y = 0f;
                        float distance = delta.magnitude;
                        if (smell.HasValue)
                        {
                            if (distance > PenguinSniff.StopAt && !_sniff.Pecking) speed = Mathf.Min(inWater ? SwimSpeed : SniffSpeed, 1.2f + distance * .35f);
                        }
                        else if (distance > 1.1f) speed = Mathf.Min(inWater ? SwimSpeed : 5.6f, 1.5f + distance * .55f);
                        // Contorna pedras e paredes sem atravessar o cenario.
                        var direction = delta.normalized;
                        if (speed > 0f && Blocked(pos, direction, 1.1f))
                        {
                            var best = Vector3.zero;
                            float score = -2f;
                            foreach (float angle in new[] { -45f, 45f, -90f, 90f, -135f, 135f })
                            {
                                var way = Quaternion.Euler(0, angle, 0) * direction;
                                if (Blocked(pos, way, 1.2f)) continue;
                                float dot = Vector3.Dot(way, direction);
                                if (dot > score) { score = dot; best = way; }
                            }
                            if (best != Vector3.zero) target = pos + best * 2f;
                            else speed = 0f;
                        }
                        break;
                    }
                    var anchor = Flock ? Flock.Anchor : _home;
                    if (Time.time >= _nextOffset) { _offset = RandomOffset(); _nextOffset = Time.time + Random.Range(6f, 14f); }
                    target = anchor + _offset;
                    if (Time.time >= _nextPause) { _pauseUntil = Time.time + Random.Range(1f, 3.5f); _nextPause = _pauseUntil + Random.Range(4f, 10f); }
                    var d = target - pos; d.y = 0f;
                    // longe do bando: anda ligeiro (sem parar) ate alcancar; perto: passeia e para de vez em quando
                    if (d.magnitude > 4f) speed = Mathf.Min(1.25f, _walkSpeed * 1.8f);
                    else if (d.magnitude > 0.45f && Time.time >= _pauseUntil) speed = _walkSpeed;
                    if (inWater && !grounded) { _mode = Mode.Return; }
                    break;
                }
                case Mode.Flee:
                {
                    target = _entry;
                    float dist = Flat(_entry - pos);
                    speed = RunSpeed;
                    // So desliza depois de pegar embalo em terra. A velocidade cai
                    // durante o deslize e a proxima arrancada exige novos passos.
                    var forward = Vector3.ProjectOnPlane(_entry - pos, Vector3.up).normalized;
                    float progress = Vector3.Dot(_rig.linearVelocity, forward);
                    if (!Sliding)
                    {
                        if (grounded && !inWater && progress > 2f && Time.time >= _nextSlide)
                            _runUp += dt;
                        else _runUp = 0f;
                        if (_runUp >= .36f && dist > .85f)
                        {
                            _slideUntil = Time.time + SlideDuration;
                            _nextSlide = _slideUntil + .28f;
                            _runUp = 0f;
                        }
                    }
                    if (Sliding)
                    {
                        if (progress < .55f || Vector3.Dot(transform.forward, forward) < .45f)
                            _slideUntil = 0f;
                        else speed = Mathf.Lerp(4.6f, SlideSpeed, (_slideUntil - Time.time) / SlideDuration);
                    }
                    if (dist < _fleeBest - 0.3f) { _fleeBest = dist; _fleeProgress = Time.time; }
                    if (Time.time - _fleeProgress > 1.6f)
                    {
                        // empacou (pedra, pier): tenta outra agua, de preferencia para o lado
                        var side = Vector3.Cross(Vector3.up, _entry - pos).normalized * (Random.value < 0.5f ? -1f : 1f);
                        if (FindWater(pos + side * 2f, side, out var e2, out var s2)) { _entry = e2; _sea = s2; }
                        _fleeBest = float.MaxValue;
                        _fleeProgress = Time.time;
                    }
                    if (inWater)
                    {
                        _mode = Mode.Swim;
                        target = _sea;
                        speed = SwimSpeed;
                    }
                    else if (dist < .6f || Time.time - _fleeStart > 14f)
                    {
                        // Uma entrada seca nao deve fazer o pinguim nadar na areia.
                        if (FindWater(pos, forward, out _entry, out _sea))
                        {
                            _fleeStart = _fleeProgress = Time.time;
                            _fleeBest = float.MaxValue;
                        }
                        else _mode = Mode.Wander;
                    }
                    break;
                }
                case Mode.Swim:
                    target = _sea;
                    speed = SwimSpeed;
                    if (Flat(_sea - pos) < 1.5f) _mode = Mode.Sea;
                    break;
                case Mode.Sea:
                {
                    // boia em roda, longe da praia; foge de quem nadar perto
                    float a = Time.time * 0.25f + _seed;
                    target = _sea + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 2f;
                    speed = 0.5f;
                    var near = NearestPlayerPos(pos);
                    if (near.HasValue && Flat(near.Value - pos) < 5f)
                    {
                        var away = pos - near.Value; away.y = 0f;
                        _sea = pos + away.normalized * 6f;
                        target = _sea;
                        speed = SwimSpeed;
                        _seaUntil = Mathf.Max(_seaUntil, Time.time + 15f);
                    }
                    if (Time.time >= _seaUntil) _mode = Mode.Return;
                    break;
                }
                case Mode.Return:
                {
                    var anchor = Flock ? Flock.Anchor : _home;
                    target = inWater ? (_entry != Vector3.zero ? _entry : anchor) : anchor + _offset;
                    speed = inWater ? 2.4f : _walkSpeed * 1.3f;
                    if (!inWater && grounded && Flat(anchor - pos) < 3f) _mode = Mode.Wander;
                    if (inWater && _entry != Vector3.zero && Flat(_entry - pos) < 1.2f) _entry = anchor;
                    break;
                }
            }

            // separacao: ninguem empilha
            var push = Vector3.zero;
            foreach (var o in All)
            {
                if (!o || o == this || o.IsHeld) continue;
                var d = pos - o.transform.position; d.y = 0f;
                float m = d.magnitude;
                if (m > 0.001f && m < 0.7f) push += d / m * (0.7f - m) * 2.5f;
            }

            if (Plugin.DevMode.Value) Debug = $"vel {speed:0.0} (real {Flat(_rig.linearVelocity):0.0}), chao {grounded}, agua {inWater}, alvo a {Flat(target - pos):0.0} m, damp {_rig.linearDamping:0.0}, massa {_rig.mass:0.0}, travas {_rig.constraints}, dorme {_rig.IsSleeping()}, rigs iguais {(_rig == GetComponent<Item>().Rig)}";
            var dir = target - pos; dir.y = 0f;
            var want = dir.sqrMagnitude > 0.0001f ? dir.normalized * speed : Vector3.zero;
            want += push;
            var v = _rig.linearVelocity;
            var h = new Vector3(v.x, 0f, v.z);
            if (inWater && !grounded)
            {
                // Compensa o arrasto do item sem alterar a fisica dos demais itens.
                h = Vector3.MoveTowards(h, want, 13f * dt);
                h /= Mathf.Max(.75f, 1f - _rig.linearDamping * dt);
                _stuck = 0f;
                // nada na superficie, com um balanco leve
                float surf = water - .035f + Mathf.Sin(Time.time * 2.2f + _seed) * .022f;
                v.y = Mathf.Clamp((surf - pos.y) * 4f, -2f, 2f);
                _rig.linearVelocity = new Vector3(h.x, v.y, h.z);
            }
            else if (grounded)
            {
                h = Vector3.MoveTowards(h, want, (speed > 1.5f ? 16f : 10f) * dt);
                _rig.linearVelocity = new Vector3(h.x, v.y, h.z);
                // Uma passada normal mede menos de 2 cm por tick. So tenta
                // vencer um degrau se quase parado e com obstaculo baixo real.
                float advance = Vector3.Dot(pos - _lastPos, want.normalized);
                if (want.sqrMagnitude > .1f && advance < .10f * dt) _stuck += dt;
                else _stuck = 0f;
                if (_stuck > .8f && !Sliding)
                {
                    var low = pos - Vector3.up * (Penguins.Center - .07f);
                    var front = want.normalized;
                    if (Physics.Raycast(low, front, .32f, GameInfo.LevelLayer) &&
                        !Physics.Raycast(pos, front, .38f, GameInfo.LevelLayer))
                        _rig.linearVelocity += Vector3.up * 2.1f + front * .6f;
                    _stuck = 0f;
                }
            }
            else _stuck = 0f;
            _lastPos = pos;

            // vira para onde anda; parado, para quem estiver olhando
            var face = h.sqrMagnitude > 0.04f ? h : Vector3.zero;
            if (face == Vector3.zero && smell.HasValue) face = smell.Value - pos; // parado no faro: de frente para o monte
            if (face == Vector3.zero)
            {
                var near = NearestPlayerPos(pos);
                if (near.HasValue && Flat(near.Value - pos) < 4f) face = near.Value - pos;
            }
            face.y = 0f;
            if (face.sqrMagnitude > 0.0001f) _yawWant = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, _yawWant, 0f);
            _rig.MoveRotation(Quaternion.RotateTowards(_rig.rotation, rot, (speed > 1.5f ? 540f : 220f) * dt));
            if (speed > 0f || push.sqrMagnitude > 0f) _rig.WakeUp();
        }

        private void BeginFlee(Vector3 pos)
        {
            var away = pos - _threat; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            away.Normalize();
            if (!FindWater(pos, away, out _entry, out _sea))
            {
                // sem agua por perto: so corre para longe
                _entry = pos + away * 8f;
                _sea = _entry;
            }
            _runUp = _slideUntil = _nextSlide = 0f;
            _mode = Mode.Flee;
            _standing = true;
            _seaUntil = Time.time + Random.Range(45f, 75f);
            _fleeStart = _fleeProgress = Time.time;
            _fleeBest = float.MaxValue;
        }

        /// <summary>Agua mais perto, de preferencia para o lado oposto da ameaca. entry: onde o chao some na agua; sea: 12 m adiante.</summary>
        private static bool FindWater(Vector3 from, Vector3 away, out Vector3 entry, out Vector3 sea)
        {
            entry = sea = Vector3.zero;
            float best = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                float ang = i * 15f * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                for (float r = 2f; r <= 32f; r += 1.5f)
                {
                    var p = from + d * r;
                    float w = WaterManager.GetWaterHeight(p);
                    bool water = !Physics.Raycast(p + Vector3.up * 15f, Vector3.down, out var hit, 40f, GameInfo.LevelLayer) || hit.point.y < w - 0.5f;
                    if (!water) continue;
                    float score = r - 7f * Vector3.Dot(d, away);
                    if (score < best)
                    {
                        best = score;
                        entry = new Vector3(p.x, w, p.z);
                        sea = entry + d * 12f;
                        sea.y = w;
                    }
                    break;
                }
            }
            return best < float.MaxValue;
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        /// <summary>
        /// Ha pedra ou parede na direcao? A esfera sai um pouco acima do centro e so conta superficie ingreme: rente ao
        /// chao ela batia na propria areia inclinada e o pinguim domesticado ficava desviando sem sair do lugar (1.2.1).
        /// </summary>
        private static bool Blocked(Vector3 pos, Vector3 dir, float dist) =>
            Physics.SphereCast(pos + Vector3.up * .2f, .22f, dir, out var hit, dist, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
            && hit.normal.y < .6f;

        private static Vector3? NearestPlayerPos(Vector3 pos)
        {
            var p = PlayerManager.GetNearestAlivePlayer(pos);
            return p ? p.transform.position : (Vector3?)null;
        }

        private static PenguinFlock NearestFlock(Vector3 pos)
        {
            PenguinFlock best = null;
            float bd = 40f * 40f;
            foreach (var f in PenguinFlock.All)
            {
                if (!f) continue;
                float d = (f.Home - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = f; }
            }
            return best;
        }

        // ================================================================== corpo

        private static float N(float x, float y) => Mathf.PerlinNoise(x, y) * 2f - 1f;

        private void Update()
        {
            if (!_parts) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var cam = GameInfo.CurCamera;
            if (cam && (cam.transform.position - transform.position).sqrMagnitude > 60f * 60f) return;
            const float Tau = Mathf.PI * 2f;
            float t = Time.time;

            var pos = transform.position;
            // Amostrar varios quadros evita alternar entre zero e um pico
            // de velocidade quando o desenho e a fisica tem taxas diferentes.
            _sampleTime += dt;
            if (_sampleTime >= .05f)
            {
                float hs = Flat(pos - _prevPos) / _sampleTime;
                _prevPos = pos;
                _speed = hs > 12f ? 0f : Mathf.Lerp(_speed, hs, 1f - Mathf.Exp(-16f * _sampleTime));
                _sampleTime = 0f;
            }

            var holder = Item.Holder ? Item.Holder : Item.SyncedHolder;
            bool held = holder || Item.IsInInventory;
            bool eaten = holder && holder.Eating && holder.Eating.EatPercent > 0.02f;
            float water = WaterManager.GetWaterHeight(pos);
            // Histerese na beira da agua. Um unico peso para a pose de barriga
            // permite continuar deitado ao sair do gelo direto para o mar.
            bool swimming = !held && pos.y < water + (_inSurf ? .16f : .055f) && pos.y > water - 1.5f;
            _inSurf = swimming;
            bool slide = !held && !swimming && (ServerDrives ? Sliding :
                (_swimW < .2f && _speed > (_slideW > .1f ? 3.85f : 4.15f)));
            _swimW = Mathf.MoveTowards(_swimW, swimming ? 1f : 0f, dt / .28f);
            _slideW = Mathf.MoveTowards(_slideW, slide ? 1f : 0f, dt / (swimming ? .28f : .22f));
            _heldW = Mathf.MoveTowards(_heldW, held ? 1f : 0f, dt / .2f);
            _peckW = Mathf.MoveTowards(_peckW, !held && t < _peckUntil ? 1f : 0f, dt / .15f);
            if (_eyesX && _eyesX.activeSelf != eaten) _eyesX.SetActive(eaten);
            if (_eyes && _eyes.activeSelf == eaten) _eyes.SetActive(!eaten);

            bool running = _speed > (_wasRunning ? 1.25f : 1.65f);
            if (running && !_wasRunning && !held && !swimming && _heldW < .1f && _swimW < .1f) Squawk(true);
            _wasRunning = running;

            float belly = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_slideW + _swimW)) * (1f - _heldW);
            float swim = belly * _swimW;
            float glide = belly - swim;
            float land = Mathf.Max(0f, 1f - belly - _heldW);
            float walk = Mathf.SmoothStep(0f, 1f, _speed / .48f) * land;
            float sprint = Mathf.InverseLerp(1.15f, RunSpeed, _speed);
            float run = sprint * walk;
            float effort = Mathf.InverseLerp(.45f, SwimSpeed, _speed);
            float cadence = Mathf.Clamp(_speed / .39f, 0f, 2.55f) + 2.15f * sprint;
            _step = Mathf.Repeat(_step + dt * cadence * land, 1f);
            _stroke = Mathf.Repeat(_stroke + dt * Mathf.Lerp(.7f, 2.65f, effort), 1f);
            float s = Mathf.Sin(_step * Tau);
            float c = Mathf.Cos(_step * Tau);
            float paddle = Mathf.Sin(_stroke * Tau);
            float sweep = Mathf.Cos(_stroke * Tau);

            // ---- tiques parado: alisar a asa com o bico, esticar e bater as asas, olhar em volta
            if (t >= _nextFidget && walk < 0.1f && !held && !swimming && !slide)
            {
                _fidgetStart = t;
                _fidgetKind = Random.Range(0, 3);
                _nextFidget = t + Random.Range(4f, 10f);
                // chamar o bando so quando ninguem chamou ha pouco (senao vira um coral do mesmo som)
                if (_fidgetKind == 2 && !Squawk(false)) _fidgetKind = Random.Range(0, 2);
            }
            float fid = t - _fidgetStart;
            if (walk > .35f || slide || swimming || held) fid = 10f;
            float preen = _fidgetKind == 0 && fid < 1.4f ? Mathf.Sin(fid / 1.4f * Mathf.PI) : 0f;
            float stretch = _fidgetKind == 1 && fid < 0.9f ? Mathf.Sin(fid / 0.9f * Mathf.PI) : 0f;
            float call = _fidgetKind == 2 && fid < 0.7f ? Mathf.Sin(fid / 0.7f * Mathf.PI) : 0f;

            // Apenas a malha desce ate a neve. O centro fisico, a coleta
            // e o ponto de rotacao do nado continuam no mesmo lugar.
            float pitch = 86f * glide + (80f + 2.5f * paddle * effort) * swim;
            float heldWiggle = _heldW * N(t * 6f, _seed) * 12f;
            float bob = s * s * (.009f * walk + .013f * run);
            // A caixa de colisao tem 96% da altura. Apoia o modelo na base
            // dela e amortece a descida durante a virada sobre os pes.
            float arc = Mathf.Sin(Mathf.PI * belly);
            float sole = .02f * Penguins.Height * (1f - _heldW - swim);
            _vis.localPosition = Vector3.up * (sole + bob - .215f * glide + .058f * arc);
            _vis.localRotation = Quaternion.Euler(pitch, heldWiggle * .5f, heldWiggle);

            // O peso passa para o pe apoiado. A cabeca compensa parte do giro.
            float breath = Mathf.Sin(t * Tau * .35f + _seed);
            float roll = -s * (6f * walk - 3f * run) + 2f * paddle * swim
                         + N(t * .2f, _seed) * 2f * (land - walk);
            float lean = walk * 4f + run * 14f + breath * .8f * land - call * 8f + 16f * _peckW;
            _body.localRotation = Quaternion.Euler(lean, 0f, roll);

            // Pe apoiado recua em relacao ao corpo. O outro avanca em arco.
            float stride = Mathf.Min(.071f, _speed / Mathf.Max(.1f, 4f * cadence)) * walk * land;
            var fold = (Vector3.up * .032f - Vector3.forward * .095f) * arc;
            float lift = .033f * walk + .032f * run;
            float kick = swim * Mathf.Sin(2f * Tau * _stroke) * (5f + 10f * effort)
                         + glide * paddle * 8f + _heldW * Mathf.Sin(t * Tau * 5f) * 30f;
            _footL.localPosition = _footL0 + fold - Vector3.forward * (c * stride)
                                   + Vector3.up * (Mathf.Max(0f, s) * lift - bob);
            _footR.localPosition = _footR0 + fold + Vector3.forward * (c * stride)
                                   + Vector3.up * (Mathf.Max(0f, -s) * lift - bob);
            float tuck = 75f * glide + 70f * swim - 44f * arc;
            _footL.localRotation = Quaternion.Euler(tuck - Mathf.Max(0f, s) * 16f * walk + kick, 0f, 0f);
            _footR.localRotation = Quaternion.Euler(tuck - Mathf.Max(0f, -s) * 16f * walk - kick, 0f, 0f);

            // Asas compridas equilibram a passada. Na agua a abertura e o
            // movimento para tras ficam defasados para desenhar uma remada.
            float open = 8f + 9f * walk + 27f * run + stretch * 70f + _heldW * 45f
                         + glide * 22f + swim * (34f + effort * 20f);
            float flap = run * c * 12f + stretch * Mathf.Sin(fid * Tau * 3.5f) * 25f
                         + _heldW * Mathf.Sin(t * Tau * 9f) * 40f * (eaten ? .15f : 1f)
                         + swim * sweep * (12f + 15f * effort);
            float row = swim * paddle * (18f + 23f * effort);
            if (eaten) open *= .2f;
            _wingL.localRotation = Quaternion.Euler(row + s * walk * 9f, 0f, -(open + flap));
            _wingR.localRotation = Quaternion.Euler(row - s * walk * 9f, 0f, open + flap);

            // ---- cabeca: olha quem chega perto, ou em volta; alisa a pena; chama o bando
            if (t >= _nextLook)
            {
                _nextLook = t + Random.Range(0.8f, 3.5f);
                _lookYaw = Random.Range(-55f, 55f);
                _lookPitch = Random.Range(-15f, 10f);
            }
            float wantYaw = _lookYaw, wantPitch = _lookPitch;
            var near = PlayerManager.GetNearestAlivePlayer(pos);
            if (near && near.CamObject && !held && (near.CamObject.position - pos).sqrMagnitude < 6f * 6f)
            {
                var d = transform.InverseTransformDirection(near.CamObject.position - _head.position);
                wantYaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -80f, 80f);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -40f, 25f);
            }
            if (held) { wantYaw = N(t * 2.5f, _seed + 3f) * 70f; wantPitch = -15f; }
            if (walk > 0.3f) { wantYaw *= 0.3f; wantPitch = 5f; }
            wantYaw = Mathf.Lerp(wantYaw, 75f, preen);
            wantPitch = Mathf.Lerp(wantPitch, 40f, preen) - call * 45f;
            wantPitch = Mathf.Lerp(wantPitch - run * 8f, -63f, belly);
            wantYaw *= 1f - .9f * belly;
            // 1.2.4: ciscando o monte de neve: bico na neve, aos trancos
            if (_peckW > 0f)
            {
                wantYaw *= 1f - _peckW;
                wantPitch = Mathf.Lerp(wantPitch, 50f + 22f * Mathf.Sin(t * Tau * 3.4f), _peckW);
            }
            // passaro: a cabeca anda aos trancos
            float k = 1f - Mathf.Exp(-(held ? 14f : 9f + 22f * belly) * dt);
            _headYaw = Mathf.Lerp(_headYaw, wantYaw, k);
            _headPitch = Mathf.Lerp(_headPitch, wantPitch, k);
            _headTilt = Mathf.Lerp(_headTilt, N(t * .3f, _seed + 9f) * 14f * (1f - belly) - roll * .6f, k);
            _head.localRotation = Quaternion.Euler(_headPitch, _headYaw, _headTilt);

            // ---- piscar
            if (_eyes && !eaten)
            {
                if (t >= _nextBlink) { _blinkStart = t; _nextBlink = t + Random.Range(1.8f, 5f); }
                float b = t - _blinkStart;
                // achata na vertical em volta do centro dos olhos (a malha esta no espaco do modelo, pes na origem)
                float f = b < 0.12f ? 1f - 0.9f * Mathf.Sin(b / 0.12f * Mathf.PI) : 1f;
                var sc = _eyes0; sc.y *= f;
                _eyes.transform.localScale = sc;
                _eyes.transform.localPosition = _eyesP0 + Vector3.up * (_eyesC.y * _eyes0.y * (1f - f));
            }
        }

        // um som de cada vez para todos os pinguins: um chamado a cada 6-14 s, um alarme por fuga
        private static float _nextChatter, _nextAlarm;
        private static int _lastCall = -1;
        private const int Calls = 6; // pinguim_grasna_1..6

        private bool Squawk(bool alarm)
        {
            float now = Time.time;
            // 1.3.0: a Geleira fica sempre carregada; pinguim longe de quem ouve nao gasta a vez dos que estao perto
            var me = Player.LocalPlayer;
            if (!me || !me.Transform || (me.Transform.position - transform.position).sqrMagnitude > 60f * 60f) return false;
            if (alarm)
            {
                if (now < _nextAlarm) return false;
                _nextAlarm = now + 6f;
                _nextChatter = Mathf.Max(_nextChatter, now + 4f);
            }
            else
            {
                if (now < _nextChatter) return false;
                _nextChatter = now + Random.Range(6f, 14f);
            }
            string clip = "pinguim_alarme";
            if (!alarm)
            {
                int i = Random.Range(0, Calls - 1);
                if (i >= _lastCall && _lastCall >= 0) i++; // nunca o mesmo duas vezes seguidas
                _lastCall = i;
                clip = "pinguim_grasna_" + (i + 1);
            }
            ModSounds.PlayAt(clip, transform.position, alarm ? 0.9f : 0.55f, AudioDistance.Medium, variation: true);
            return true;
        }
    }
}
