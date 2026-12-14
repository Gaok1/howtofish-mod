using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: no de coleta de tempero, no visual: cabeca de coral (Sal, Recife), monte de neve (Glacial, Geleira, criado
    /// pelo faro do pinguim) e pimenteira (Pimenta, Cemiterio).
    ///  - O cliente so pede: o golpe corpo a corpo (Melee/PlayerPunching.HitTarget do jogador local), o tiro de arpao de
    ///    perto (WeaponPowers.AnchorHarpoon) e o E na pimenta viram SpiceNet.Hit/Pick.
    ///  - O anfitriao decide (Hit, Pick, reaparecer, sumir), cria os itens (SpiceItems.Spawn) e as guardias
    ///    (Guardian.Spawn), e publica o estado (SpiceNet.NodeState). Ele aplica o proprio estado direto no visual; os
    ///    outros aplicam pelo NodeChanged (o eco da mensagem no anfitriao e ignorado).
    ///  - O estado do anfitriao fica guardado por Id fora da ilha (Store): sair e voltar nao recarrega coral nem pimenta.
    /// Os tempos (reaparecer, faro, vida do monte) correm no relogio Now, que o QA acelera (DevSpeed) ou adianta (DevAdvance).
    /// </summary>
    internal sealed partial class SpiceNode : MonoBehaviour
    {
        // ------------------------------------------------------------------ regras

        /// <summary>Golpes para quebrar o coral ou o monte.</summary>
        internal const byte MaxHits = 6;
        /// <summary>Itens por coleta de coral e de monte (cada pimenta rende 1).</summary>
        internal const int Yield = 3;
        /// <summary>Coral: reaparece depois disto (s, relogio Now).</summary>
        internal const float CoralRespawn = 600f;
        /// <summary>Monte de neve: some sozinho depois disto, se ninguem cavar (s, relogio Now).</summary>
        internal const float MoundLife = 120f;
        /// <summary>Cliente: o tiro de arpao conta como golpe ate esta distancia da camera.</summary>
        internal const float HarpoonReach = 3f;
        /// <summary>Anfitriao: distancia maxima do corpo do jogador ao alvo do no para o golpe valer (corpo a corpo e arpao).</summary>
        internal const float HitReach = 5f;
        /// <summary>Anfitriao: distancia maxima do corpo do jogador a pimenta (ele chega pela corda, ainda no ar).</summary>
        internal const float PickReach = 6f;
        /// <summary>Anfitriao: golpes do mesmo jogador mais perto que isto nao contam (contra mensagem repetida).</summary>
        internal const float HitEvery = 0.2f;
        /// <summary>Piranha: tempo do pulo balistico da agua ate o jogador.</summary>
        internal const float PiranhaFlight = 1.1f;

        /// <summary>Ids fixos dos nos: corais 1-3, pimenteira 10; montes do faro a partir de 1000 (contador do anfitriao).</summary>
        internal const int CoralId = 1, PepperId = 10, MoundFirst = 1000;
        /// <summary>Pimenteira: as 3 pimentas no pe.</summary>
        internal const byte PeppersFull = 0b111;
        /// <summary>Monte ainda nao nascido (Ready = false): Mask 1 = o pinguim esta ciscando ali.</summary>
        internal const byte MaskPecking = 1;

        internal const string CoralModel = "prop_coral_brilhante", MoundModel = "prop_monte_neve",
            BushModel = "prop_pimenteira", PepperModel = "prop_pimenta";

        // ------------------------------------------------------------------ registro

        private static readonly Dictionary<int, SpiceNode> ById = new Dictionary<int, SpiceNode>();

        /// <summary>Nos montados agora (da ilha carregada).</summary>
        internal static IEnumerable<SpiceNode> All => ById.Values.Where(n => n).ToList();

        internal static SpiceNode Find(int id) => ById.TryGetValue(id, out var n) && n ? n : null;

        private static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        // ------------------------------------------------------------------ relogio das coletas

        /// <summary>
        /// QA: velocidade do relogio das coletas (1 = tempo real). Trocar fecha antes o trecho ja corrido na velocidade
        /// antiga (senao o tempo parado desde a ultima leitura entraria na velocidade nova).
        /// </summary>
        internal static float DevSpeed
        {
            get => devSpeed;
            set
            {
                _ = Now;
                devSpeed = Mathf.Max(0f, value);
            }
        }
        private static float devSpeed = 1f;
        private static float clock, lastReal = -1f;

        /// <summary>Relogio das coletas (s): segue o Time.time, vezes DevSpeed, mais o que o QA adiantou.</summary>
        internal static float Now
        {
            get
            {
                float t = Time.time;
                if (lastReal < 0f) lastReal = t;
                clock += Mathf.Max(0f, t - lastReal) * devSpeed;
                lastReal = t;
                return clock;
            }
        }

        /// <summary>QA: adianta o relogio das coletas.</summary>
        internal static void DevAdvance(float seconds)
        {
            float now = Now;
            clock = now + Mathf.Max(0f, seconds);
        }

        // ------------------------------------------------------------------ estado guardado (anfitriao)

        private sealed class Saved
        {
            public byte HitsLeft;
            public bool Ready;
            public float RespawnAt;
            public byte Mask;
            public int FogCycle;
        }

        private static readonly Dictionary<int, Saved> Store = new Dictionary<int, Saved>();
        private static int nextMound = MoundFirst;

        /// <summary>Anfitriao: Id novo para um monte de neve.</summary>
        internal static int NewMoundId() => nextMound++;

        private void Save()
        {
            if (!Store.TryGetValue(Id, out var s)) Store[Id] = s = new Saved();
            s.HitsLeft = HitsLeft; s.Ready = Ready; s.RespawnAt = RespawnAt; s.Mask = Mask; s.FogCycle = FogCycle;
        }

        private void Restore()
        {
            if (!Store.TryGetValue(Id, out var s) && !TakeSaved(Id, out s)) return;
            HitsLeft = s.HitsLeft; Ready = s.Ready; RespawnAt = s.RespawnAt; Mask = s.Mask; FogCycle = s.FogCycle;
        }

        // ------------------------------------------------------------------ estado do no

        /// <summary>Id do no (o mesmo em todas as maquinas).</summary>
        internal int Id { get; private set; }
        internal SpiceKind Kind { get; private set; }
        /// <summary>Golpes que faltam (anfitriao: o valor; cliente: o ultimo publicado).</summary>
        internal byte HitsLeft = MaxHits;
        /// <summary>Coral inteiro / monte de pe. A pimenteira fica sempre Ready (quem manda e a nevoa e a Mask).</summary>
        internal bool Ready = true;
        /// <summary>Coral quebrado: volta neste instante do relogio Now (anfitriao).</summary>
        internal float RespawnAt;
        /// <summary>Monte: some neste instante do relogio Now (anfitriao).</summary>
        internal float ExpireAt;
        /// <summary>Pimenteira: bit i = pimenta i no pe. Monte de pe: rumo do flanco ciscado (0-255 = 0-360 graus).</summary>
        internal byte Mask;
        /// <summary>Pimenteira (anfitriao): numero da nevoa que ja repos as pimentas.</summary>
        internal int FogCycle = int.MinValue;
        /// <summary>QA: coletas completas neste no (anfitriao).</summary>
        internal int Breaks, Picks;

        private Transform _aim;
        private GameObject _crystal, _bush;
        private readonly List<Transform> _tocas = new List<Transform>();
        private Transform[] _peppers;
        private SpicePepper[] _picks;
        private bool _live, _shownReady = true, _applied;
        private byte _shownHits = MaxHits, _shownMask = PeppersFull;
        private float _grow;
        private Vector3? _water;
        private readonly Dictionary<Player, float> _lastHit = new Dictionary<Player, float>();
        private readonly Dictionary<Player, (float at, string text)> _told = new Dictionary<Player, (float, string)>();

        /// <summary>Onde os golpes miram e os itens nascem (marcador 'cristal' do modelo).</summary>
        internal Vector3 Aim => _aim ? _aim.position : transform.position;
        /// <summary>Coral: a parte do cristal (some quando quebra).</summary>
        internal GameObject Crystal => _crystal;
        /// <summary>Pimenteira: a moita esta a mostra (so na nevoa).</summary>
        internal bool BushShown => _bush && _bush.activeInHierarchy;
        internal Transform Pepper(int i) => _peppers != null && i >= 0 && i < _peppers.Length ? _peppers[i] : null;
        internal SpicePepper PepperPick(int i) => _picks != null && i >= 0 && i < _picks.Length ? _picks[i] : null;
        internal bool PepperShown(int i) => Pepper(i) && Pepper(i).gameObject.activeInHierarchy;
        internal IReadOnlyList<Transform> Burrows => _tocas;

        private void Setup(int id, SpiceKind kind)
        {
            Id = id;
            Kind = kind;
            if (kind == SpiceKind.Pimenta) Mask = PeppersFull;
            ById[id] = this;
        }

        internal SpiceNet.NodeState State() => new SpiceNet.NodeState
        {
            Node = Id, Kind = (byte)Kind, Pos = transform.position, HitsLeft = HitsLeft, Ready = Ready, Mask = Mask,
        };

        // ------------------------------------------------------------------ montagem

        /// <summary>Monta os nos fixos da ilha (ModIslands.Build). A Geleira nao tem: o monte nasce do faro do pinguim.</summary>
        internal static void Build(IslandBuild b)
        {
            switch (b.Def.Key)
            {
                case "recife":
                    for (int i = 0; i < SpiceSpots.Coral.Length; i++) MakeCoral(b.Root, CoralId + i, i);
                    Plugin.L.LogInfo($"[tempero] {SpiceSpots.Coral.Length} cabecas de coral no Recife");
                    break;
                case "cemiterio":
                    MakeBush(b.Root);
                    Plugin.L.LogInfo("[tempero] pimenteira no mastro do Santa Bruma");
                    break;
            }
        }

        private static HtfmModel TryLoad(string name)
        {
            if (!Htfm.Exists(name))
            {
                Plugin.L.LogWarning($"[tempero] modelo {name} ausente: no com visual substituto");
                return null;
            }
            try { return Htfm.Load(name); }
            catch (Exception e) { Plugin.L.LogWarning($"[tempero] modelo {name}: {e.Message}; visual substituto"); return null; }
        }

        /// <summary>Filho vazio no marcador do modelo (ou no ponto padrao, sem o marcador).</summary>
        private static Transform Marker(Transform parent, HtfmModel model, string name, Vector3 pos, float rotY)
        {
            if (model != null && model.TryMarker(name, out var m)) { pos = m.Pos; rotY = m.rotY; }
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(0f, rotY, 0f);
            return t;
        }

        /// <summary>Colisores do no na camada Level com a tag "Level" (como o cenario): o golpe do jogo e o projetil acertam.</summary>
        private static void AsLevel(GameObject root)
        {
            int level = LayerMask.NameToLayer("Level");
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                col.gameObject.layer = level;
                col.gameObject.tag = "Level";
            }
        }

        /// <summary>Substituto de modelo ausente: primitivo com a cor da paleta do mod.</summary>
        private static GameObject Blob(string name, Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Vector2 uv, bool glow, bool collider)
        {
            var tmp = GameObject.CreatePrimitive(type);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            var mesh = new Mesh { name = "Arq" + name };
            Vfx.Fill(mesh, new List<Vector3>(src.vertices), new List<Vector3>(src.normals), new List<int>(src.triangles), uv, glow);
            Object.Destroy(tmp);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.Default;
            if (collider) go.AddComponent<BoxCollider>();
            return go;
        }

        private static void MakeCoral(Transform root, int id, int i)
        {
            var go = new GameObject("ArqCoral_" + (i + 1));
            go.transform.SetParent(root, false);
            go.transform.localPosition = SpiceSpots.Coral[i];
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, SpiceSpots.CoralUp[i]) * Quaternion.Euler(0f, SpiceSpots.CoralYaw[i], 0f);
            var node = go.AddComponent<SpiceNode>();
            node.Setup(id, SpiceKind.Sal);
            var model = TryLoad(CoralModel);
            if (model != null)
            {
                var vis = Htfm.Spawn(model, go.transform, LayerMask.NameToLayer("Level"));
                var crystal = vis.transform.Find(CoralModel + "_cristal");
                node._crystal = crystal ? crystal.gameObject : null;
                if (!node._crystal) Plugin.L.LogWarning($"[tempero] {CoralModel} sem a parte {CoralModel}_cristal: o coral quebrado nao muda");
            }
            else
            {
                Blob("Coral", go.transform, PrimitiveType.Sphere, new Vector3(0f, 0.4f, 0f), new Vector3(1.6f, 1.0f, 1.5f), Vfx.Red, false, true);
                node._crystal = Blob("Cristal", go.transform, PrimitiveType.Cube, new Vector3(0f, 1.0f, 0f), Vector3.one * 0.32f, Vfx.Foam, true, true);
            }
            node._aim = Marker(go.transform, model, "cristal", new Vector3(0f, 1.017f, 0f), 0f);
            node._tocas.Add(Marker(go.transform, model, "toca_1", new Vector3(0.45f, 0.23f, -0.63f), 136.7f));
            node._tocas.Add(Marker(go.transform, model, "toca_2", new Vector3(-0.80f, 0.23f, 0.32f), -73.7f));
            AsLevel(go);
        }

        /// <summary>Pimentas padrao (marcadores do prop_pimenteira), para a moita substituta.</summary>
        private static readonly (Vector3 pos, float rotY)[] DefaultPeppers =
        {
            (new Vector3(-0.003f, 0.607f, -0.358f), 90.5f),
            (new Vector3(0.340f, 0.643f, 0.160f), -25.2f),
            (new Vector3(-0.283f, 0.658f, 0.156f), -151.1f),
        };

        private static void MakeBush(Transform root)
        {
            var go = new GameObject("ArqPimenteira");
            go.transform.SetParent(root, false);
            go.transform.localPosition = SpiceSpots.Mast;
            go.transform.localRotation = Quaternion.identity;
            var node = go.AddComponent<SpiceNode>();
            node.Setup(PepperId, SpiceKind.Pimenta);

            // a moita deita com o mastro (as raizes descem pela madeira); as pimentas penduram no prumo
            var bush = new GameObject("Moita").transform;
            bush.SetParent(go.transform, false);
            bush.localRotation = Quaternion.FromToRotation(Vector3.up, SpiceSpots.MastAxis) * Quaternion.Euler(0f, SpiceSpots.MastYaw, 0f);
            var model = TryLoad(BushModel);
            if (model != null) Htfm.Spawn(model, bush);
            else Blob("Moita", bush, PrimitiveType.Sphere, new Vector3(0f, 0.55f, 0f), new Vector3(0.8f, 0.9f, 0.8f), Vfx.Mint, false, false);
            foreach (var col in bush.GetComponentsInChildren<Collider>(true)) Object.Destroy(col); // so visual
            node._bush = bush.gameObject;

            var pepper = TryLoad(PepperModel);
            node._peppers = new Transform[DefaultPeppers.Length];
            node._picks = new SpicePepper[DefaultPeppers.Length];
            for (int i = 0; i < DefaultPeppers.Length; i++)
            {
                var (pos, rotY) = DefaultPeppers[i];
                if (model != null && model.TryMarker("pimenta_" + (i + 1), out var m)) { pos = m.Pos; rotY = m.rotY; }
                var t = new GameObject("Pimenta_" + (i + 1)).transform;
                t.SetParent(go.transform, false);
                t.localPosition = bush.localRotation * pos;
                t.localRotation = Quaternion.Euler(0f, SpiceSpots.MastYaw + rotY, 0f);
                var vis = pepper != null
                    ? Htfm.Spawn(pepper, t)
                    : Blob("Pimenta", t, PrimitiveType.Capsule, new Vector3(0f, -0.09f, 0f), new Vector3(0.05f, 0.09f, 0.05f), Vfx.Red, true, false);
                // o E usa um gatilho proprio (maior, na camada Interactable); o box do modelo seria um colisor solido no ar
                foreach (var col in vis.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
                node._peppers[i] = t;
                node._picks[i] = SpicePepper.Create(t, node, (byte)i, vis);
            }
        }

        private static SpiceNode MakeMound(Transform root, int id, Vector3 pos, float yaw)
        {
            var go = new GameObject("ArqMonteNeve_" + id);
            go.SetActive(false);
            try
            {
                go.transform.SetParent(root, true);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                var node = go.AddComponent<SpiceNode>();
                node.Setup(id, SpiceKind.Glacial);
                var model = TryLoad(MoundModel);
                if (model != null) Htfm.Spawn(model, go.transform, LayerMask.NameToLayer("Level"));
                else Blob("Monte", go.transform, PrimitiveType.Sphere, new Vector3(0f, 0.15f, 0f), new Vector3(1.6f, 0.6f, 1.0f), Vfx.Foam, false, true);
                node._aim = Marker(go.transform, model, "cristal", new Vector3(0f, 0.48f, 0f), 0f);
                AsLevel(go);
                go.SetActive(true);
                return node;
            }
            catch
            {
                // monte pela metade (o Htfm.Spawn de um modelo quebrado, por exemplo): nao fica inativo no mundo nem no
                // registro (objeto que nunca ativou nao roda o OnDestroy, entao sai do ById aqui)
                if (ById.TryGetValue(id, out var n) && (!n || n.gameObject == go)) ById.Remove(id);
                Object.Destroy(go);
                throw;
            }
        }

        private static byte YawByte(float yaw) => (byte)Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 360f * 255f);
        private static float ByteYaw(byte b) => b / 255f * 360f;

        /// <summary>
        /// Anfitriao: o monte de neve nasce onde o pinguim ciscou ('yaw' vira o flanco -Z, o dos riscos, para o pinguim).
        /// Some em MoundLife se ninguem cavar.
        /// </summary>
        internal static SpiceNode CreateMound(int id, Vector3 pos, float yaw)
        {
            var b = ModIslands.CurBuild;
            if (!IsHost || b == null || !b.Root) return null;
            var node = MakeMound(b.Root, id, pos, yaw);
            try
            {
                node.HitsLeft = MaxHits;
                node.Ready = true;
                node.Mask = YawByte(yaw);
                node.ExpireAt = Now + MoundLife;
                node.Publish(true);
            }
            catch
            {
                if (node) Object.Destroy(node.gameObject); // ja ativo: o OnDestroy tira do registro e do cache de rede
                throw;
            }
            Plugin.L.LogInfo($"[tempero] monte de neve {id} em {pos}");
            return node;
        }

        /// <summary>
        /// Anfitriao: o pinguim comeca (on) ou desiste (off) de ciscar onde o monte 'id' vai nascer. Os clientes animam o
        /// pinguim mais perto e soltam neve; a desistencia some do cache de quem entra.
        /// </summary>
        internal static void PublishPeck(int id, Vector3 pos, bool on)
        {
            if (!IsHost) return;
            SpiceNet.Publish(new SpiceNet.NodeState { Node = id, Kind = (byte)SpiceKind.Glacial, Pos = pos, HitsLeft = MaxHits, Ready = false, Mask = on ? MaskPecking : (byte)0 });
            if (on) SnowPuff(pos, 6);
            else SpiceNet.Forget(id);
        }

        // ------------------------------------------------------------------ ciclo de vida

        private void Start()
        {
            if (IsHost)
            {
                if (_live) return; // monte recem-criado ja publicou
                Restore();
                Publish(false);
            }
            else if (SpiceNet.TryLast(Id, out var s)) ApplyState(s, false);
            else
            {
                ApplyVisual(State(), false);
                _applied = false; // o primeiro estado da rede (quem entra no meio) nao toca quebra nem colheita antigas
            }
        }

        private void OnDestroy()
        {
            if (ById.TryGetValue(Id, out var n) && (n == this || !n)) ById.Remove(Id);
            // o monte nao volta: sai do cache de quem entra (coral e pimenteira ficam, a ilha pode voltar)
            if (Kind == SpiceKind.Glacial && IsHost)
            {
                SpiceNet.Forget(Id);
                Store.Remove(Id);
            }
        }

        private void Update()
        {
            if (Kind == SpiceKind.Pimenta) ShowBush(Time.deltaTime);
            if (!IsHost || !_live) return;
            switch (Kind)
            {
                case SpiceKind.Sal:
                    if (!Ready && Now >= RespawnAt)
                    {
                        Ready = true;
                        HitsLeft = MaxHits;
                        Plugin.L.LogInfo($"[tempero] coral {Id} voltou");
                        Publish(true);
                    }
                    break;
                case SpiceKind.Glacial:
                    if (Ready && Now >= ExpireAt) Vanish(false);
                    break;
                case SpiceKind.Pimenta:
                    // a proxima nevoa repoe as 3 pimentas (uma vez por nevoa: sair e voltar na mesma nevoa nao repoe)
                    if (GreenFog.Active && GreenFog.CycleId != FogCycle)
                    {
                        FogCycle = GreenFog.CycleId;
                        Mask = PeppersFull;
                        Plugin.L.LogInfo($"[tempero] nevoa verde {FogCycle}: pimenteira com 3 pimentas");
                        Publish(true);
                    }
                    break;
            }
        }

        /// <summary>Anfitriao: guarda, publica para todos e aplica no proprio visual.</summary>
        private void Publish(bool fx)
        {
            _live = true;
            Save();
            var s = State();
            SpiceNet.Publish(s);
            ApplyVisual(s, fx);
        }

        /// <summary>QA (anfitriao): no inteiro de novo.</summary>
        internal void DevReset()
        {
            if (!IsHost) return;
            Ready = true;
            HitsLeft = MaxHits;
            if (Kind == SpiceKind.Pimenta) Mask = PeppersFull;
            _lastHit.Clear();
            Publish(false);
        }

        /// <summary>QA (anfitriao): o monte vence agora (some no proximo quadro, como se o tempo tivesse passado).</summary>
        internal void DevExpire()
        {
            if (IsHost && Kind == SpiceKind.Glacial && Ready) ExpireAt = Now;
        }

        // ------------------------------------------------------------------ anfitriao: golpe e colheita

        /// <summary>
        /// Anfitriao: golpe de 'p' com a ferramenta 'tool' (SpiceNet.Tool*). Coral: qualquer golpe (soco, arma corpo a
        /// corpo, arpao de perto). Monte: so Picareta de Gelo (conferida na mao do jogador); sem ela, o aviso e nada mais.
        /// No 6o golpe: coral solta 3 Cristais de Sal e 2 moreias e apaga ate RespawnAt; monte solta 3 Cristais Glaciais e
        /// some. Devolve true se o golpe contou.
        /// </summary>
        internal bool Hit(Player p, byte tool)
        {
            if (!IsHost || !p || !p.Transform || Kind == SpiceKind.Pimenta || !Ready || HitsLeft == 0) return false;
            float dist = Vector3.Distance(WeaponPowers.OwnerPos(p), Aim);
            if (dist > HitReach)
            {
                Plugin.L.LogInfo($"[tempero] golpe no no {Id} ignorado: jogador a {dist:0.0} m");
                Warn(p, "Longe demais: chegue mais perto para golpear.", "Too far: get closer to strike it.");
                return false;
            }
            if (Kind == SpiceKind.Glacial && !(tool == SpiceNet.ToolPicareta && HoldsPickaxe(p)))
            {
                Warn(p, "O gelo é duro demais.", "The ice is too hard.");
                return false;
            }
            if (_lastHit.TryGetValue(p, out var last) && Time.time - last < HitEvery) return false;
            _lastHit[p] = Time.time;
            HitsLeft--;
            if (HitsLeft > 0) { Publish(true); return true; }

            Breaks++;
            var at = Aim + Vector3.up * 0.45f; // acima do cristal: fora do coral (o item boia e sobe ate a superficie)
            if (Kind == SpiceKind.Sal)
            {
                Ready = false;
                RespawnAt = Now + CoralRespawn;
                Publish(true);
                SpiceItems.Spawn(SpiceKind.Sal, at, Yield);
                var body = WeaponPowers.OwnerPos(p) + Vector3.up * 0.6f;
                foreach (var toca in _tocas)
                {
                    if (!toca) continue;
                    var mouth = toca.position + toca.forward * 0.45f;
                    var way = (toca.forward + (body - toca.position).normalized).normalized;
                    Guardian.Spawn("arqmoreia", mouth, mouth + way * 2f);
                }
                Plugin.L.LogInfo($"[tempero] coral {Id} quebrado por {p.name}: volta em {CoralRespawn:0} s");
            }
            else
            {
                SpiceItems.Spawn(SpiceKind.Glacial, at, Yield);
                Plugin.L.LogInfo($"[tempero] monte {Id} cavado por {p.name}");
                Vanish(true);
            }
            return true;
        }

        // avisos de recusa da colheita (o qa_tempero_pimenta confere pelo texto)
        internal static readonly (string pt, string en) MsgFogGone =
            ("A névoa verde passou: a pimenteira sumiu.", "The green fog lifted: the pepper bush is gone.");
        internal static readonly (string pt, string en) MsgPicked = ("Essa pimenta já foi colhida.", "That pepper has already been picked.");

        /// <summary>
        /// Anfitriao: aviso curto de recusa a 'p' (golpe ou colheita que nao valeu). O mesmo aviso sai no maximo a cada
        /// 1,5 s por jogador neste no: o golpe e o E repetidos nao enchem o chat (outro motivo sai na hora).
        /// </summary>
        private void Warn(Player p, string pt, string en)
        {
            if (_told.TryGetValue(p, out var told) && told.text == pt && Time.time - told.at <= 1.5f) return;
            _told[p] = (Time.time, pt);
            SpiceNet.Tell(p, pt, en, true);
        }

        /// <summary>Anfitriao: a Picareta de Gelo esta na mao do jogador (nao no inventario)?</summary>
        internal static bool HoldsPickaxe(Player p)
        {
            if (!p) return false;
            var held = p.Holding ? p.Holding.HeldItem : null;
            if (held && held.SyncedHolder == p && ModWeapons.IsPickaxe(held)) return true;
            foreach (var it in ItemManager.Items.Values)
                if (it && it.SyncedHolder == p && !it.IsInInventory && ModWeapons.IsPickaxe(it)) return true;
            return false;
        }

        /// <summary>Anfitriao: o monte sai (cavado ou vencido): publica, esquece e apaga.</summary>
        private void Vanish(bool dug)
        {
            Ready = false;
            if (!dug) Plugin.L.LogInfo($"[tempero] monte {Id} sumiu sozinho");
            Publish(true);
            SpiceNet.Forget(Id);
            Store.Remove(Id);
        }

        /// <summary>
        /// Anfitriao: 'p' arranca a pimenta 'index' (so na nevoa verde, so se ela estiver no pe, so de perto; senao, um
        /// aviso curto). Solta 1 Pimenta Amaldicoada e 2 piranhas que pulam da agua embaixo do mastro direto no jogador.
        /// </summary>
        internal bool Pick(Player p, byte index)
        {
            if (!IsHost || Kind != SpiceKind.Pimenta || !p || !p.Transform || _peppers == null || index >= _peppers.Length) return false;
            // o relogio da nevoa do cliente pode estar uns ticks atras do anfitriao: o E chega com a nevoa ja acabada
            if (!GreenFog.Active)
            {
                Plugin.L.LogInfo($"[tempero] pimenta {index} ignorada: nevoa verde acabou");
                Warn(p, MsgFogGone.pt, MsgFogGone.en);
                return false;
            }
            byte bit = (byte)(1 << index);
            if ((Mask & bit) == 0)
            {
                Plugin.L.LogInfo($"[tempero] pimenta {index} ignorada: ja colhida");
                Warn(p, MsgPicked.pt, MsgPicked.en);
                return false;
            }
            if (!_peppers[index]) return false;
            var at = _peppers[index].position;
            float dist = Vector3.Distance(WeaponPowers.OwnerPos(p), at);
            if (dist > PickReach)
            {
                Plugin.L.LogInfo($"[tempero] pimenta {index} ignorada: jogador a {dist:0.0} m");
                Warn(p, "Longe demais: chegue mais perto da pimenta.", "Too far: get closer to the pepper.");
                return false;
            }
            Mask = (byte)(Mask & ~bit);
            Picks++;
            Publish(true);
            SpiceItems.Spawn(SpiceKind.Pimenta, at, 1);
            var water = WaterBelow();
            var body = WeaponPowers.OwnerPos(p) + Vector3.up * 0.8f;
            for (int i = 0; i < 2; i++)
            {
                var side = UnityEngine.Random.insideUnitCircle * 0.9f;
                Guardian.Spawn("piranha", water + new Vector3(side.x, 0f, side.y), body, PiranhaFlight);
            }
            Plugin.L.LogInfo($"[tempero] pimenta {index} colhida por {p.name} (sobram {Bits(Mask)})");
            return true;
        }

        private static int Bits(byte m) { int n = 0; for (; m != 0; m &= (byte)(m - 1)) n++; return n; }

        /// <summary>Agua funda (1,2 m ou mais) mais perto do pe do no, para as piranhas saltarem (achada uma vez).</summary>
        internal Vector3 WaterBelow()
        {
            if (_water.HasValue) return _water.Value;
            var c = transform.position;
            var spot = new Vector3(c.x, WaterManager.GetWaterHeight(c) - 0.7f, c.z);
            bool found = false;
            for (float r = 3f; r <= 24f && !found; r += 1.5f)
                for (int k = 0; k < 16 && !found; k++)
                {
                    var p = c + Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward * r;
                    float w = WaterManager.GetWaterHeight(p);
                    bool deep = !Physics.Raycast(new Vector3(p.x, w + 25f, p.z), Vector3.down, out var h, 60f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                                || h.point.y < w - 1.2f;
                    if (!deep) continue;
                    spot = new Vector3(p.x, w - 0.7f, p.z);
                    found = true;
                }
            if (!found) Plugin.L.LogWarning($"[tempero] no {Id}: sem agua funda a 24 m; piranhas saem embaixo do no");
            _water = spot;
            return spot;
        }

        // ------------------------------------------------------------------ visual (todos)

        private void ApplyState(SpiceNet.NodeState s, bool fx)
        {
            if (s.Kind != (byte)Kind) return;
            HitsLeft = s.HitsLeft;
            Ready = s.Ready;
            Mask = s.Mask;
            ApplyVisual(s, fx);
        }

        private void ApplyVisual(SpiceNet.NodeState s, bool fx)
        {
            // o primeiro estado so arruma o visual (o monte novo e a excecao: o nascer dele e o efeito)
            bool first = !_applied;
            if (first && Kind != SpiceKind.Glacial) fx = false;
            switch (Kind)
            {
                case SpiceKind.Sal:
                    if (_crystal) _crystal.SetActive(s.Ready);
                    if (fx && _shownReady && !s.Ready)
                    {
                        ModSounds.PlayAt("cristal_quebra", Aim, 1f);
                        Vfx.Flash(Aim, Vfx.Mint, 6f, 0.5f, 2.5f);
                        Vfx.Burst(Aim, Vfx.Foam, 16, 1.5f, 4f, 0.5f, 1.1f, 0.06f, 0.6f, true);
                    }
                    else if (fx && s.Ready && !_shownReady) Vfx.Burst(Aim, Vfx.Mint, 8, 0.4f, 1.2f, 0.6f, 1.2f, 0.04f, -0.3f, true);
                    else if (fx && s.Ready && s.HitsLeft < _shownHits) Vfx.Burst(Aim, Vfx.Foam, 5, 0.8f, 2f, 0.3f, 0.6f, 0.04f, 0.6f, true);
                    break;
                case SpiceKind.Glacial:
                    if (fx && first && s.Ready)
                    {
                        ModSounds.PlayAt("gelo_forma", Aim, 0.6f);
                        SnowPuff(transform.position, 10);
                    }
                    if (fx && s.HitsLeft < _shownHits)
                    {
                        ModSounds.PlayAt("gelo_cava", Aim, 0.9f);
                        SnowPuff(Aim, 5);
                    }
                    if (!s.Ready)
                    {
                        if (fx && s.HitsLeft == 0)
                        {
                            ModSounds.PlayAt("gelo_quebra", Aim, 0.9f);
                            Vfx.Burst(Aim, Vfx.Ice, 12, 1.5f, 3.5f, 0.4f, 0.9f, 0.05f, 6f, true);
                        }
                        else if (fx) SnowPuff(transform.position, 8);
                        Destroy(gameObject, 0.05f);
                    }
                    break;
                case SpiceKind.Pimenta:
                    for (int i = 0; fx && _peppers != null && i < _peppers.Length; i++)
                    {
                        byte bit = (byte)(1 << i);
                        if ((_shownMask & bit) == 0 || (s.Mask & bit) != 0 || !_peppers[i]) continue;
                        ModSounds.PlayAt("pimenta_arranca", _peppers[i].position, 1f);
                        Vfx.Burst(_peppers[i].position, Vfx.Orange, 6, 0.6f, 1.6f, 0.3f, 0.7f, 0.03f, 2f, true);
                    }
                    break;
            }
            _shownReady = s.Ready;
            _shownHits = s.HitsLeft;
            _shownMask = s.Mask;
            _applied = true;
            if (Kind == SpiceKind.Pimenta) ShowBush(0f);
        }

        /// <summary>Pimenteira: a moita cresce com a nevoa verde e some sem ela; as pimentas que ainda estao no pe aparecem com ela.</summary>
        private void ShowBush(float dt)
        {
            if (!_bush) return;
            bool fog = GreenFog.Active;
            _grow = dt > 0f ? Mathf.MoveTowards(_grow, fog ? 1f : 0f, dt / 1.5f) : _grow;
            bool on = _grow > 0f;
            if (_bush.activeSelf != on) _bush.SetActive(on);
            if (on) _bush.transform.localScale = Vector3.one * Mathf.SmoothStep(0.15f, 1f, _grow);
            for (int i = 0; _peppers != null && i < _peppers.Length; i++)
            {
                if (!_peppers[i]) continue;
                bool show = fog && _grow > 0.7f && (_shownMask & (1 << i)) != 0;
                if (_peppers[i].gameObject.activeSelf != show) _peppers[i].gameObject.SetActive(show);
            }
        }

        private static void SnowPuff(Vector3 at, int count) =>
            Vfx.Burst(at + Vector3.up * 0.1f, Vfx.Foam, count, 0.8f, 2.2f, 0.4f, 0.9f, 0.05f, 5f, false, 0.8f, 1.5f);

        /// <summary>Cliente: o pinguim mais perto do ponto cisca (o anfitriao comanda o proprio pinguim direto).</summary>
        private static void PeckNear(Vector3 at)
        {
            PenguinLife best = null;
            float bd = 2.5f * 2.5f;
            foreach (var l in PenguinLife.All)
            {
                if (!l || l.IsHeld) continue;
                var d = l.transform.position - at; d.y = 0f;
                if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = l; }
            }
            if (best) best.Peck(PenguinSniff.PeckTime);
        }

        // ------------------------------------------------------------------ rede

        private static void OnHit(Player p, SpiceNet.Hit m)
        {
            if (m.Node < 0) return; // qa_tempero_rede
            var n = Find(m.Node);
            if (n) n.Hit(p, m.Tool);
        }

        private static void OnPick(Player p, SpiceNet.Pick m)
        {
            if (m.Node < 0) return;
            var n = Find(m.Node);
            if (n) n.Pick(p, m.Index);
        }

        private static void OnNodeChanged(SpiceNet.NodeState s)
        {
            // o anfitriao ja aplicou o proprio estado; id negativo e do qa_tempero_rede
            if (IsHost || s.Node < 0) return;
            var n = Find(s.Node);
            if (n) { n.ApplyState(s, true); return; }
            if (s.Kind != (byte)SpiceKind.Glacial || s.Node < MoundFirst) return; // coral/pimenteira de ilha nao carregada: TryLast no Start
            if (!s.Ready)
            {
                if (s.Mask == MaskPecking) { PeckNear(s.Pos); SnowPuff(s.Pos, 6); }
                return;
            }
            var b = ModIslands.CurBuild;
            if (b == null || !b.Root || ModIslands.CurDef?.Key != "geleira") return;
            var mound = MakeMound(b.Root, s.Node, s.Pos, ByteYaw(s.Mask));
            mound.ApplyState(s, true);
        }

        // ------------------------------------------------------------------ cliente: golpes

        /// <summary>Cliente: o golpe do jogador local acertou 'target'; se for um no, pede o golpe ao anfitriao.</summary>
        internal static bool Strike(Transform target, byte tool)
        {
            if (!target) return false;
            var node = target.GetComponentInParent<SpiceNode>();
            if (!node || node.Kind == SpiceKind.Pimenta || !node._shownReady) return false;
            return SpiceNet.SendHit(node.Id, tool);
        }

        /// <summary>
        /// Cliente (WeaponPowers.AnchorHarpoon, tiro local): o arpao que acerta um no a ate HarpoonReach conta como golpe
        /// (o soco debaixo d'agua pode nao funcionar: risco (a) do spec) e a corda nao prende. Mais longe, segue a corda.
        /// </summary>
        internal static bool HarpoonStrike(RaycastHit hit)
        {
            var p = Player.LocalPlayer;
            if (!hit.collider || !p) return false;
            var node = hit.collider.GetComponentInParent<SpiceNode>();
            if (!node || node.Kind == SpiceKind.Pimenta) return false;
            var from = p.CamObject ? p.CamObject.position : WeaponPowers.OwnerPos(p);
            if (Vector3.Distance(from, hit.point) > HarpoonReach) return false;
            if (node._shownReady) SpiceNet.SendHit(node.Id, SpiceNet.ToolArpao);
            return true;
        }

        [HarmonyPatch(typeof(Melee), "HitTarget")]
        private static class MeleeStrike
        {
            private static readonly AccessTools.FieldRef<Melee, Transform[]> Cur = AccessTools.FieldRefAccess<Melee, Transform[]>("_curTarget");

            private static void Postfix(Melee __instance, int side)
            {
                try
                {
                    var p = Player.LocalPlayer;
                    if (!__instance || !p || __instance.Holder != p) return; // so o golpe do jogador local (o jogo roda o dos outros aqui tambem)
                    var cur = Cur(__instance);
                    if (cur == null || side < 0 || side >= cur.Length) return;
                    Strike(cur[side], ModWeapons.IsPickaxe(__instance) ? SpiceNet.ToolPicareta : SpiceNet.ToolGolpe);
                }
                catch (Exception e) { Plugin.L.LogWarning("[tempero] golpe: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(PlayerPunching), "HitTarget")]
        private static class PunchStrike
        {
            private static readonly AccessTools.FieldRef<PlayerPunching, Transform[]> Cur = AccessTools.FieldRefAccess<PlayerPunching, Transform[]>("_curTarget");
            private static readonly AccessTools.FieldRef<PlayerPunching, Player> Owner = AccessTools.FieldRefAccess<PlayerPunching, Player>("_player");

            private static void Postfix(PlayerPunching __instance, int side)
            {
                try
                {
                    var p = Player.LocalPlayer;
                    if (!__instance || !p || Owner(__instance) != p) return;
                    var cur = Cur(__instance);
                    if (cur == null || side < 0 || side >= cur.Length) return;
                    Strike(cur[side], SpiceNet.ToolGolpe);
                }
                catch (Exception e) { Plugin.L.LogWarning("[tempero] soco: " + e.Message); }
            }
        }

        /// <summary>Junto do registro das mensagens (SpiceNet): golpe e colheita no anfitriao, estado em todos.</summary>
        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class Hook
        {
            private static void Postfix()
            {
                SpiceNet.HitReceived -= OnHit;
                SpiceNet.HitReceived += OnHit;
                SpiceNet.PickReceived -= OnPick;
                SpiceNet.PickReceived += OnPick;
                SpiceNet.NodeChanged -= OnNodeChanged;
                SpiceNet.NodeChanged += OnNodeChanged;
                Store.Clear();
                nextMound = MoundFirst;
            }
        }

        /// <summary>Partida nova: coral, pimenteira e montes comecam do zero.</summary>
        [HarmonyPatch(typeof(Server), nameof(Server.OnStopServer))]
        private static class ForgetOnStopServer
        {
            private static void Prefix()
            {
                Store.Clear();
                nextMound = MoundFirst;
            }
        }
    }

    /// <summary>
    /// 1.2.4: uma pimenta da pimenteira no fluxo de interacao do jogo (como o StallInteractable): olhar mostra
    /// "Pimenta Amaldicoada [E]" e contorna a pimenta; o E pede a colheita ao anfitriao (SpiceNet.Pick).
    /// </summary>
    internal sealed class SpicePepper : Interactable
    {
        internal SpiceNode Node;
        internal byte Index;
        private string _hover;
        private float _askedAt = -9f;

        internal static SpicePepper Create(Transform pepper, SpiceNode node, byte index, GameObject vis)
        {
            var go = new GameObject("ArqPegarPimenta");
            go.SetActive(false); // o Awake do jogo registra o colisor: tudo pronto antes de ativar
            go.transform.SetParent(pepper, false);
            go.transform.localPosition = new Vector3(0f, -0.09f, 0f); // meio da vagem, que desce da origem
            go.layer = LayerMask.NameToLayer("Interactable");
            go.tag = "Interactable";
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = Vector3.one * 0.45f; // maior que a vagem: quem chega pela corda ainda esta no ar
            var it = go.AddComponent<SpicePepper>();
            it.Node = node;
            it.Index = index;
            R.Set(typeof(Interactable), it, "_interactCol", box);
            R.Set(typeof(Interactable), it, "_modelsToOutline", vis.GetComponentsInChildren<Renderer>(true).Select(r => r.gameObject).ToArray());
            R.Set(typeof(Interactable), it, "_textTarget", go.transform);
            go.SetActive(true);
            return it;
        }

        public override void Hover()
        {
            if (!_isHovering)
            {
                _hover = ModText.Pick("Pimenta Amaldiçoada", "Cursed Pepper") + "\n" + SpriteManager.GetPickUpInput();
                PlayerUI.SetLookAtText(_hover, TextTarget);
            }
            base.Hover();
        }

        public override void UnHover()
        {
            PlayerUI.HideLookAtText(_hover);
            base.UnHover();
        }

        public override void Interact(Player player)
        {
            base.Interact(player);
            PlayerUI.HideLookAtText(_hover);
            if (!Node || Time.time - _askedAt < 0.6f) return;
            _askedAt = Time.time;
            SpiceNet.SendPick(Node.Id, Index);
        }

        private void OnDisable()
        {
            if (_isHovering) UnHover();
        }
    }
}
