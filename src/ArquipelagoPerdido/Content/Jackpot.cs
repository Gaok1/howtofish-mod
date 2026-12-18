using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Máquina de Jackpot de peixe, no padrão da roleta do jogo: a aposta são os peixes mortos em cima da bandeja.
    /// Puxar a alavanca (olhar + E) gira três rolos com os peixes da ilha e o Dobrão. Par: peixes valem ×1,5;
    /// trinca: ×5; três Dobrões: ×10 e o pote do mundo vai para o bolso de quem puxou. Nada: os peixes somem e 20% do
    /// valor deles entra no pote. O pote é um só no mundo (as três ilhas mostram o mesmo) e fica salvo na partida.
    /// O sorteio e as mudanças nos peixes acontecem no servidor; os clientes só animam.
    /// </summary>
    internal sealed class Jackpot : MonoBehaviour
    {
        internal enum Kind { Nothing, Pair, Triple, Jackpot }
        private const long Seed = 2000;
        private const float JackpotChance = 1f / 120f, TripleChance = .07f, PairChance = .28f, PotShare = .2f;
        private const float SpinSeconds = 3.4f;
        private const int Coin = 5, Symbols = 6;
        private static readonly float[] Multipliers = { 0f, 1.5f, 5f, 10f };

        private struct Pull : IBroadcast { public int Island; }

        private struct Spin : IBroadcast
        {
            public int Island, S0, S1, S2, Kind, Roller, Bet, Payout;
        }

        private struct Info : IBroadcast
        {
            public int Island, Bet, BetEuro, Pot;
        }

        // ------------------------------------------------------------------ pote (servidor) e o que o cliente vê
        private static readonly Dictionary<string, long> SavedPots = new Dictionary<string, long>();
        private static long pot = Seed;
        private static int seenPot = (int)Seed;
        private static Jackpot current;
        /// <summary>Maquina de cada ilha (ID 40..42): no mundo aberto (1.3.0) as tres ficam montadas.</summary>
        private static readonly Dictionary<int, Jackpot> machines = new Dictionary<int, Jackpot>();
        private static NetworkManager net;
        internal static int MachineCount => machines.Values.Count(m => m);

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;
        private static string T(string pt, string en) => ModText.Pick(pt, en);

        internal static void StartWorld(SaveManager.ServerSaveObject save)
        {
            pot = save != null && SavedPots.TryGetValue(save.Name, out var saved) ? Math.Max(Seed, saved) : Seed;
        }

        internal static void ReadSave(JObject save)
        {
            if (save["Name"] != null && save["ArqJackpot"] != null && long.TryParse(save["ArqJackpot"].ToString(), out long value))
                SavedPots[save["Name"].ToString()] = value;
        }

        internal static void WriteSave(JObject save)
        {
            save["ArqJackpot"] = pot;
            if (save["Name"] != null) SavedPots[save["Name"].ToString()] = pot;
        }

        // ------------------------------------------------------------------ a máquina numa ilha
        private int island;
        private Transform lever, tray, front;
        private readonly Transform[] reels = new Transform[3];
        private TextMeshPro sign, betLabel;
        private Mesh[] symbolMeshes;

        // servidor
        private bool spinning;
        private float spinEnds;
        private Kind result;
        private Player roller;
        private readonly List<Item> bet = new List<Item>();
        private int lastBet = -1, lastEuro = -1;
        private long lastPot = -1;
        private float nextScan;

        // cliente
        private int seenBet, seenEuro;
        private float animStart = -1;
        private readonly int[] targets = new int[3];
        private readonly float[] from = new float[3];
        private string afterText;
        private Kind afterKind;
        private bool afterMine;

        // para os testes (DevBridge): resultado forçado e leitura do estado
        internal static Kind? ForceNext;
        /// <summary>A maquina mais perto do jogador local (ferramentas de teste).</summary>
        internal static Jackpot Current
        {
            get
            {
                var p = Player.LocalPlayer;
                if (!p || !p.Transform) return current;
                return machines.Values.Where(m => m).OrderBy(m => (m.transform.position - p.Transform.position).sqrMagnitude).FirstOrDefault() ?? current;
            }
        }
        internal static long Pot => pot;
        internal static int SeenPot => seenPot;
        internal int SeenBet => seenBet;
        internal Transform Front => front;
        internal Transform Tray => tray;
        internal Transform Lever => lever;
        internal bool Spinning => spinning;
        internal bool Animating => animStart >= 0;
        internal int[] Faces3 => (int[])targets.Clone();
        internal void DevPull() => AskPull();
        internal IReadOnlyList<Item> Bet => bet;

        private void OnEnable()
        {
            current = this;
            machines[island] = this;
        }

        private void OnDisable()
        {
            if (current == this) current = null;
            if (machines.TryGetValue(island, out var m) && m == this) machines.Remove(island);
        }

        private static Jackpot Machine(int island) => machines.TryGetValue(island, out var m) && m ? m : null;

        /// <summary>Monta a máquina perto da roleta da ilha, num lugar livre e plano.</summary>
        internal static void Build(IslandBuild b)
        {
            if (!b.TryMarker("roulette", out var roulettePos, out _)) return;
            // o chão da ilha só responde a raios depois que ela fica ativa: procura o lugar no primeiro quadro dela
            var placer = b.Root.gameObject.AddComponent<Placer>();
            placer.Island = b.Def.Id;
            placer.Key = b.Def.Key;
            placer.Roulette = roulettePos;
        }

        private sealed class Placer : MonoBehaviour
        {
            public byte Island;
            public string Key;
            public Vector3 Roulette;

            private System.Collections.IEnumerator Start()
            {
                for (int i = 0; i < 60 && IslandManager.IsLoading; i++) yield return null;
                yield return null;
                var near = transform.TransformPoint(Roulette);
                if (!FindSpot(near, out var spot, out var rotation))
                {
                    Plugin.L.LogWarning($"[jackpot] {Key}: sem lugar livre perto da roleta");
                    Destroy(this);
                    yield break;
                }
                var go = new GameObject("ArqJackpot");
                go.SetActive(false);
                go.transform.SetParent(transform, true);
                go.transform.SetPositionAndRotation(spot, rotation);
                var machine = go.AddComponent<Jackpot>();
                machine.island = Island;
                try { machine.Assemble(); }
                catch (Exception e) { Plugin.L.LogError($"[jackpot] {Key}: montagem: {e}"); }
                go.SetActive(true);
                Plugin.L.LogInfo($"[jackpot] {Key}: máquina em {spot} virada para {rotation.eulerAngles.y:0}° (roleta em {near})");
                Destroy(this);
            }
        }

        private static bool FindSpot(Vector3 near, out Vector3 spot, out Quaternion rotation)
        {
            Physics.SyncTransforms();
            int mask = GameInfo.LevelLayer | (1 << LayerMask.NameToLayer("Default"));
            int noGround = 0, height = 0, blocked = 0, slope = 0;
            var blockers = new HashSet<string>();
            foreach (float distance in new[] { 4.5f, 6f, 7.5f, 9f, 11f, 13f })
            {
                for (int i = 0; i < 24; i++)
                {
                    var probe = near + Quaternion.Euler(0, i * 15f, 0) * Vector3.forward * distance;
                    // o chão mais alto sob o ponto que não seja teto: desce de 2,5 m acima da roleta
                    if (!Physics.Raycast(new Vector3(probe.x, near.y + 2.5f, probe.z), Vector3.down, out var hit, 5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                    { noGround++; continue; }
                    if (Mathf.Abs(hit.point.y - near.y) > 1.2f) { height++; continue; }
                    var look = near - hit.point;
                    look.y = 0;
                    rotation = Quaternion.LookRotation(look);
                    // chão sob os quatro cantos e no meio da bandeja
                    // (o modelo vai de x -2,90 a 0,84 e z -0,77 a 0,89; mais ~0,8 m na frente para quem puxa)
                    float low = hit.point.y, top = hit.point.y;
                    bool ground = true;
                    foreach (var corner in new[] { new Vector3(-2.9f, 0, -.7f), new Vector3(.85f, 0, -.7f), new Vector3(-2.9f, 0, 1.5f),
                                                   new Vector3(.85f, 0, 1.5f), new Vector3(-1.8f, 0, 0) })
                    {
                        var c = hit.point + rotation * corner;
                        if (!Physics.Raycast(new Vector3(c.x, hit.point.y + 1.5f, c.z), Vector3.down, out var h, 3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                        { ground = false; break; }
                        low = Mathf.Min(low, h.point.y);
                        top = Mathf.Max(top, h.point.y);
                    }
                    if (!ground || top - low > .6f) { slope++; continue; }
                    // nada em pé no espaço da máquina (paredes, pedras, mesas): a caixa começa acima do chão mais alto
                    var floor = new Vector3(hit.point.x, top, hit.point.z);
                    var box = floor + rotation * new Vector3(-1.03f, 1.3f, .4f);
                    var half = new Vector3(1.95f, 1.0f, 1.15f);
                    if (Physics.CheckBox(box, half, rotation, mask, QueryTriggerInteraction.Ignore))
                    {
                        blocked++;
                        if (blockers.Count < 6)
                            foreach (var col in Physics.OverlapBox(box, half, rotation, mask, QueryTriggerInteraction.Ignore).Take(2))
                                blockers.Add(col.name);
                        continue;
                    }
                    spot = new Vector3(hit.point.x, (low + top) / 2, hit.point.z);
                    return true;
                }
            }
            Plugin.L.LogWarning($"[jackpot] nenhum ponto serviu: sem chão {noGround}, altura {height}, desnível {slope}, ocupado {blocked} ({string.Join(", ", blockers)})");
            spot = near;
            rotation = Quaternion.identity;
            return false;
        }

        private Vector3 Mark(HtfmModel model, string name, Vector3 fallback) =>
            model != null && model.TryMarker(name, out var m) ? m.Pos : fallback;

        private void Assemble()
        {
            const string file = "prop_jackpot";
            HtfmModel model = Htfm.Exists(file) ? Htfm.Load(file) : null;
            int level = LayerMask.NameToLayer("Level");
            Transform body;
            if (model != null) body = Htfm.Spawn(model, transform, level).transform;
            else body = Fallback(level);

            // rolos com os peixes da ilha
            symbolMeshes = SymbolMeshes(island - ModIslands.FirstId);
            var drumMesh = Drum();
            for (int i = 0; i < 3; i++)
            {
                var holder = new GameObject("Rolo " + (i + 1)).transform;
                holder.SetParent(transform, false);
                holder.localPosition = Mark(model, "rolo_" + (i + 1), new Vector3(-.27f + .27f * i, 1.27f, .28f));
                var drum = new GameObject("Tambor").transform;
                drum.SetParent(holder, false);
                drum.gameObject.AddComponent<MeshFilter>().sharedMesh = drumMesh;
                drum.gameObject.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.Default;
                for (int s = 0; s < Symbols; s++)
                {
                    var slot = new GameObject("Símbolo " + s).transform;
                    slot.SetParent(drum, false);
                    var turn = Quaternion.Euler(-s * 60f, 0, 0);
                    slot.localRotation = turn;
                    slot.localPosition = turn * Vector3.forward * .15f;
                    var shown = new GameObject("Modelo").transform;
                    shown.SetParent(slot, false);
                    var mesh = symbolMeshes[s];
                    if (!mesh) continue;
                    var size = mesh.bounds.size;
                    var face = s == Coin ? Quaternion.Euler(0, 90, 0) : Quaternion.Euler(-90, 0, 0);
                    var rotated = face * size;
                    float scale = .21f / Mathf.Max(.001f, Mathf.Abs(rotated.x), Mathf.Abs(rotated.y) * 1.6f);
                    shown.localRotation = face;
                    shown.localScale = Vector3.one * scale;
                    shown.localPosition = -(face * mesh.bounds.center) * scale + Vector3.forward * .01f;
                    shown.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    shown.gameObject.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.Default;
                }
                reels[i] = drum;
                Show(i, UnityEngine.Random.Range(0, Symbols));
            }

            // alavanca: gira em volta da dobradiça
            var pivot = new GameObject("Dobradiça").transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = Mark(model, "alavanca", new Vector3(.6f, 1.25f, 0));
            var arm = body.Find("alavanca");
            if (arm) arm.SetParent(pivot, true);
            lever = pivot;

            tray = new GameObject("Bandeja").transform;
            tray.SetParent(transform, false);
            tray.localPosition = Mark(model, "bandeja", new Vector3(-1.65f, .45f, 0));

            var signAt = new GameObject("Letreiro").transform;
            signAt.SetParent(transform, false);
            signAt.localPosition = Mark(model, "letreiro", new Vector3(0, 1.88f, .39f)) + Vector3.forward * .01f;
            sign = GameUi.WorldText(signAt, "JACKPOT", 3f, new Color(1f, .85f, .3f));
            sign.rectTransform.sizeDelta = new Vector2(.95f, .34f);
            sign.enableAutoSizing = true;
            sign.fontSizeMin = .5f;
            sign.fontSizeMax = 3f;

            var betAt = new GameObject("Aposta").transform;
            betAt.SetParent(transform, false);
            betAt.localPosition = Mark(model, "aposta", new Vector3(0, .95f, .39f)) + Vector3.forward * .01f;
            betLabel = GameUi.WorldText(betAt, "", 1.5f, Color.white);
            betLabel.rectTransform.sizeDelta = new Vector2(.9f, .16f);
            betLabel.enableAutoSizing = true;
            betLabel.fontSizeMin = .3f;
            betLabel.fontSizeMax = 1.5f;
            Labels();

            // olhar para a máquina + E puxa a alavanca
            front = new GameObject("Frente").transform;
            front.SetParent(transform, false);
            front.localPosition = new Vector3(0, .85f, .7f);
            var outline = body.GetComponentsInChildren<MeshRenderer>().Select(r => r.gameObject).ToArray();
            StallInteractable.Create(front, T("Jackpot • puxar a alavanca", "Jackpot • pull the lever"), outline, AskPull);
        }

        private Transform Fallback(int level)
        {
            // sem o modelo: gabinete e bandeja em caixas, nas medidas do brief, para a máquina funcionar igual
            var root = new GameObject("prop_jackpot (caixas)").transform;
            root.SetParent(transform, false);
            void Block(string name, Vector3 at, Vector3 size, Vector2 color, bool solid = true)
            {
                var go = new GameObject(name) { layer = level };
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                go.transform.localScale = size;
                go.AddComponent<MeshFilter>().sharedMesh = Cube(color);
                go.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.Default;
                if (solid) go.AddComponent<BoxCollider>();
            }
            Block("gabinete", new Vector3(0, 1.05f, 0), new Vector3(1f, 2.1f, .75f), Vfx.Pal(0, 9));
            Block("bandeja", new Vector3(-1.65f, .22f, 0), new Vector3(2f, .45f, 1.4f), Vfx.Pal(2, 10));
            Block("alavanca", new Vector3(.6f, 1.55f, 0), new Vector3(.08f, .6f, .08f), Vfx.Pal(7, 8), false);
            return root;
        }

        private static readonly Dictionary<Vector2, Mesh> cubes = new Dictionary<Vector2, Mesh>();

        private static Mesh Cube(Vector2 color)
        {
            if (cubes.TryGetValue(color, out var mesh) && mesh) return mesh;
            var v = new List<Vector3>();
            var t = new List<int>();
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                var u = Vector3.Cross(n, Mathf.Abs(n.y) > .5f ? Vector3.forward : Vector3.up) * .5f;
                var w = Vector3.Cross(n, u);
                int k = v.Count;
                v.Add(n * .5f - u - w); v.Add(n * .5f + u - w); v.Add(n * .5f + u + w); v.Add(n * .5f - u + w);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            mesh = new Mesh { name = "Caixa" };
            mesh.SetVertices(v);
            mesh.SetUVs(0, Enumerable.Repeat(color, v.Count).ToList());
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            MeshFix.Finish(mesh);
            return cubes[color] = mesh;
        }

        /// <summary>Tambor creme de 12 lados atrás dos símbolos (eixo X).</summary>
        private static Mesh drum;

        private static Mesh Drum()
        {
            if (drum) return drum;
            var v = new List<Vector3>();
            var t = new List<int>();
            var uv = new List<Vector2>();
            const int sides = 12;
            const float r = .135f, half = .11f;
            var cream = Vfx.Pal(31, 1);
            var rim = Vfx.Pal(7, 8);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                var p0 = new Vector3(0, Mathf.Sin(a0), Mathf.Cos(a0)) * r;
                var p1 = new Vector3(0, Mathf.Sin(a1), Mathf.Cos(a1)) * r;
                int k = v.Count;
                v.Add(p0 + Vector3.left * half); v.Add(p1 + Vector3.left * half); v.Add(p1 + Vector3.right * half); v.Add(p0 + Vector3.right * half);
                for (int j = 0; j < 4; j++) uv.Add(cream);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
                foreach (float side in new[] { -1f, 1f })
                {
                    int c = v.Count;
                    v.Add(Vector3.right * side * half); v.Add(p0 + Vector3.right * side * half); v.Add(p1 + Vector3.right * side * half);
                    for (int j = 0; j < 3; j++) uv.Add(rim);
                    t.AddRange(side > 0 ? new[] { c, c + 1, c + 2 } : new[] { c, c + 2, c + 1 });
                }
            }
            drum = new Mesh { name = "Tambor do jackpot" };
            drum.SetVertices(v);
            drum.SetUVs(0, uv);
            drum.SetTriangles(t, 0);
            drum.RecalculateNormals();
            drum.RecalculateBounds();
            MeshFix.Finish(drum);
            return drum;
        }

        private static readonly Dictionary<int, Mesh[]> symbolCache = new Dictionary<int, Mesh[]>();

        /// <summary>Os cinco peixes da ilha nos rolos: peixes comuns primeiro, depois minichefes e o chefe.</summary>
        private static List<CreatureDef> IslandFish(int index) =>
            ModContent.Creatures.Where(c => c.Reels && c.Id >= 200 + index * 10 && c.Id < 210 + index * 10)
                .OrderBy(c => (int)c.Boss == (int)BossType.None ? 0 : c.Boss == BossType.Mini ? 1 : 2).ThenBy(c => c.Id)
                .Take(Coin).ToList();

        private static Mesh[] SymbolMeshes(int index)
        {
            if (symbolCache.TryGetValue(index, out var cached)) return cached;
            var meshes = new Mesh[Symbols];
            for (int s = 0; s < Coin; s++)
            {
                var fish = IslandFish(index).ElementAtOrDefault(s);
                if (fish == null) continue;
                string file = fish.ModelFile ?? "fish_" + fish.Key;
                if (Htfm.Exists(file)) meshes[s] = Htfm.Load(file).Combined(1f, null, false);
            }
            if (Htfm.Exists("bait_moeda")) meshes[Coin] = Htfm.Load("bait_moeda").Combined(1f, null, false);
            return symbolCache[index] = meshes;
        }

        private static string SymbolName(int index, int s)
        {
            if (s == Coin) return T("Dobrão", "Doubloon");
            var fish = IslandFish(index - ModIslands.FirstId).ElementAtOrDefault(s);
            return fish == null ? "?" : T(fish.Pt, fish.En);
        }

        private void Show(int reel, int symbol)
        {
            from[reel] = symbol * 60f;
            reels[reel].localRotation = Quaternion.Euler(from[reel], 0, 0);
        }

        private void Labels()
        {
            if (sign)
            {
                string text = $"JACKPOT\n<size=70%>${seenPot:N0}</size>";
                if (sign.text != text) sign.text = text;
            }
            if (betLabel)
            {
                string text = seenBet <= 0 && seenEuro <= 0
                    ? T("Ponha peixes na bandeja", "Put fish on the tray")
                    : T("Aposta", "Bet") + " " + (seenBet > 0 ? $"${seenBet:N0}" : "") + (seenBet > 0 && seenEuro > 0 ? " · " : "") + (seenEuro > 0 ? $"€{seenEuro:N0}" : "");
                if (betLabel.text != text) betLabel.text = text;
            }
        }

        // ------------------------------------------------------------------ rede

        internal static void Register(NetworkManager manager)
        {
            net = manager;
            GenericWriter<Pull>.SetWrite((w, m) => w.WriteInt32(m.Island));
            GenericReader<Pull>.SetRead(r => new Pull { Island = r.ReadInt32() });
            GenericWriter<Spin>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Island); w.WriteInt32(m.S0); w.WriteInt32(m.S1); w.WriteInt32(m.S2);
                w.WriteInt32(m.Kind); w.WriteInt32(m.Roller); w.WriteInt32(m.Bet); w.WriteInt32(m.Payout);
            });
            GenericReader<Spin>.SetRead(r => new Spin
            {
                Island = r.ReadInt32(), S0 = r.ReadInt32(), S1 = r.ReadInt32(), S2 = r.ReadInt32(),
                Kind = r.ReadInt32(), Roller = r.ReadInt32(), Bet = r.ReadInt32(), Payout = r.ReadInt32(),
            });
            GenericWriter<Info>.SetWrite((w, m) => { w.WriteInt32(m.Island); w.WriteInt32(m.Bet); w.WriteInt32(m.BetEuro); w.WriteInt32(m.Pot); });
            GenericReader<Info>.SetRead(r => new Info { Island = r.ReadInt32(), Bet = r.ReadInt32(), BetEuro = r.ReadInt32(), Pot = r.ReadInt32() });
            manager.ServerManager.RegisterBroadcast<Pull>(HandlePull);
            manager.ClientManager.RegisterBroadcast<Spin>(ReceiveSpin);
            manager.ClientManager.RegisterBroadcast<Info>(ReceiveInfo);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<Pull>(HandlePull);
            manager.ClientManager.UnregisterBroadcast<Spin>(ReceiveSpin);
            manager.ClientManager.UnregisterBroadcast<Info>(ReceiveInfo);
        }

        private void AskPull()
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            if (animStart >= 0)
            {
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                return;
            }
            if (seenBet <= 0 && seenEuro <= 0)
            {
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                ChatManager.ChatMessage(T("Ponha peixes abatidos na bandeja ao lado da máquina para apostar.",
                    "Put dead fish on the tray next to the machine to bet."));
                return;
            }
            Plugin.L.LogInfo($"[jackpot] pedindo para puxar (ilha {island}, aposta ${seenBet})");
            p.NetworkManager.ClientManager.Broadcast(new Pull { Island = island });
        }

        private static void ChatTo(Player p, string text)
        {
            // o jogo não tem mensagem de chat para um jogador só: reaproveita o aviso da arena
            Arena.TellPlayer(p, text);
        }

        private static void HandlePull(NetworkConnection connection, Pull message, Channel channel)
        {
            try { Pulled(connection, message); }
            catch (Exception e) { Plugin.L.LogError("[jackpot] alavanca: " + e); }
        }

        private static void Pulled(NetworkConnection connection, Pull message)
        {
            Plugin.L.LogInfo($"[jackpot] servidor recebeu a alavanca (ilha {message.Island}) de {connection.ClientId}");
            var machine = Machine(message.Island);
            if (!ServerReady || !machine || IslandManager.IsLoading)
            {
                Plugin.L.LogInfo($"[jackpot] pedido ignorado: máquina {(machine ? machine.island : -1)} ≠ {message.Island} ou ilha carregando");
                return;
            }
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p || !p.Transform || p.Dying.IsDead)
            {
                Plugin.L.LogInfo($"[jackpot] alavanca sem jogador vivo (achou {(p ? p.name : "ninguém")}, morto={(p && p.Dying.IsDead)})");
                return;
            }
            float distance = Vector3.Distance(p.Transform.position, machine.front.position);
            if (distance > 4.5f)
            {
                Plugin.L.LogInfo($"[jackpot] {PersonalWallet.NameOf(p)} longe da alavanca ({distance:0.0} m)");
                return;
            }
            if (machine.spinning) { ChatTo(p, T("A máquina já está girando.", "The machine is already spinning.")); return; }
            machine.Scan();
            if (machine.bet.Count == 0)
            {
                Plugin.L.LogInfo("[jackpot] alavanca sem peixe na bandeja");
                ChatTo(p, T("Ponha peixes abatidos na bandeja para apostar.", "Put dead fish on the tray to bet."));
                return;
            }
            machine.Roll(p);
        }

        private void Scan()
        {
            bet.Clear();
            var center = tray.position + transform.up * .55f;
            var hits = Physics.OverlapBox(center, new Vector3(1.05f, .6f, .75f), transform.rotation, GameInfo.ItemLayer, QueryTriggerInteraction.Collide);
            foreach (var hit in hits)
            {
                if (!hit.transform.CompareTag("Item")) continue;
                var item = ItemManager.Get(hit);
                if (!item || bet.Contains(item) || item.DeadPlayer || item.IsDestroying || !item.Creature || !item.Creature.IsDead) continue;
                if (item.ID == Penguins.Id) continue; // O pinguim de praia usa a base do marisco, mas nao e uma aposta.
                if (item.SyncedHolder || item.TotalWorth <= 0) continue;
                bet.Add(item);
            }
        }

        private void Roll(Player p)
        {
            float r = UnityEngine.Random.value;
            result = r < JackpotChance ? Kind.Jackpot : r < JackpotChance + TripleChance ? Kind.Triple :
                     r < JackpotChance + TripleChance + PairChance ? Kind.Pair : Kind.Nothing;
            if (ForceNext.HasValue && Plugin.DevMode.Value) { result = ForceNext.Value; ForceNext = null; }
            var s = Faces(result);
            spinning = true;
            spinEnds = Time.time + SpinSeconds;
            roller = p;
            int worth = bet.Where(i => i.Currency != Currency.Euro).Sum(i => i.TotalWorth);
            foreach (var item in bet) item.ToggleInteractable(false);
            Plugin.L.LogInfo($"[jackpot] {PersonalWallet.NameOf(p)} puxou: {bet.Count} peixes, ${worth} → {result} ({s[0]},{s[1]},{s[2]})");
            net.ServerManager.Broadcast(new Spin
            {
                Island = island, S0 = s[0], S1 = s[1], S2 = s[2], Kind = (int)result,
                Roller = p.Owner.ClientId, Bet = worth, Payout = result == Kind.Jackpot ? (int)Math.Min(int.MaxValue, pot) : 0,
            });
        }

        /// <summary>Símbolos que combinam com o resultado já sorteado.</summary>
        private static int[] Faces(Kind kind)
        {
            var rnd = new System.Random();
            switch (kind)
            {
                case Kind.Jackpot: return new[] { Coin, Coin, Coin };
                case Kind.Triple: { int f = rnd.Next(Coin); return new[] { f, f, f }; }
                case Kind.Pair:
                {
                    int f = rnd.Next(Coin);
                    int other;
                    do other = rnd.Next(Symbols); while (other == f);
                    var faces = new[] { f, f, f };
                    faces[rnd.Next(3)] = other;
                    return faces;
                }
                default:
                {
                    var all = Enumerable.Range(0, Symbols).OrderBy(_ => rnd.Next()).Take(3).ToArray();
                    return all;
                }
            }
        }

        private void Settle()
        {
            spinning = false;
            float mult = Multipliers[(int)result];
            long lost = 0;
            foreach (var item in bet)
            {
                if (!item || item.IsDestroying) continue;
                if (result == Kind.Nothing)
                {
                    if (item.Currency != Currency.Euro) lost += item.TotalWorth;
                    item.DestroyItem(0);
                }
                else
                {
                    item.ToggleInteractable(true);
                    item.AddBetMultiplier(mult);
                }
            }
            bet.Clear();
            if (result == Kind.Nothing) pot = Math.Min(int.MaxValue, pot + (long)(lost * PotShare));
            if (result == Kind.Jackpot)
            {
                long prize = pot;
                pot = Seed;
                if (roller) PersonalWallet.Give(roller, prize);
                Plugin.L.LogInfo($"[jackpot] JACKPOT de ${prize} para {PersonalWallet.NameOf(roller)}");
            }
            lastPot = -1; // força o envio do pote novo
        }

        internal static void Tick()
        {
            if (machines.Count == 0) return;
            foreach (var machine in machines.Values.ToList())
            {
                if (!machine) continue;
                if (ServerReady) machine.ServerUpdate();
                machine.ClientUpdate();
            }
        }

        private void ServerUpdate()
        {
            if (spinning && Time.time >= spinEnds) Settle();
            if (spinning || Time.time < nextScan) return;
            nextScan = Time.time + .5f;
            Scan();
            int dollars = bet.Where(i => i.Currency != Currency.Euro).Sum(i => i.TotalWorth);
            int euros = bet.Where(i => i.Currency == Currency.Euro).Sum(i => i.TotalWorth);
            if (dollars == lastBet && euros == lastEuro && pot == lastPot) return;
            lastBet = dollars;
            lastEuro = euros;
            lastPot = pot;
            net.ServerManager.Broadcast(new Info { Island = island, Bet = dollars, BetEuro = euros, Pot = (int)Math.Min(int.MaxValue, pot) });
        }

        private static void ReceiveInfo(Info info, Channel channel)
        {
            seenPot = info.Pot;
            var machine = Machine(info.Island);
            if (machine)
            {
                machine.seenBet = info.Bet;
                machine.seenEuro = info.BetEuro;
            }
            // o pote e um so para as tres maquinas
            foreach (var m in machines.Values)
                if (m) m.Labels();
        }

        private static void ReceiveSpin(Spin spin, Channel channel)
        {
            var machine = Machine(spin.Island);
            if (!machine) return;
            machine.targets[0] = spin.S0;
            machine.targets[1] = spin.S1;
            machine.targets[2] = spin.S2;
            machine.animStart = Time.time;
            machine.afterKind = (Kind)spin.Kind;
            bool mine = Player.LocalPlayer && Player.LocalPlayer.Owner.ClientId == spin.Roller;
            machine.afterMine = mine;
            string who = PlayerName(spin.Roller);
            string faces = $"{SymbolName(spin.Island, spin.S0)} · {SymbolName(spin.Island, spin.S1)} · {SymbolName(spin.Island, spin.S2)}";
            switch ((Kind)spin.Kind)
            {
                case Kind.Jackpot:
                    machine.afterText = T($"JACKPOT! {who} levou ${spin.Payout:N0} e os peixes valem ×10!", $"JACKPOT! {who} won ${spin.Payout:N0} and the fish are worth ×10!");
                    break;
                case Kind.Triple:
                    machine.afterText = mine ? T($"{faces}: trinca! Seus peixes valem ×5.", $"{faces}: three of a kind! Your fish are worth ×5.") : null;
                    break;
                case Kind.Pair:
                    machine.afterText = mine ? T($"{faces}: par! Seus peixes valem ×1,5.", $"{faces}: a pair! Your fish are worth ×1.5.") : null;
                    break;
                default:
                    machine.afterText = mine ? T($"{faces}: não deu. Os peixes foram para a casa.", $"{faces}: no luck. The house keeps the fish.") : null;
                    break;
            }
            AudioManager.PlayRandomClipAt("CasinoStart_0", 1, 3, machine.lever.position, false, AudioDistance.Short);
            AudioManager.PlayClipAt("CasinoRoll", machine.transform.position, false, AudioDistance.Short, .6f);
            LeanTween.cancel(machine.lever.gameObject);
            LeanTween.rotateLocal(machine.lever.gameObject, new Vector3(65, 0, 0), .25f).setEaseInOutExpo()
                .setOnComplete(() => LeanTween.rotateLocal(machine.lever.gameObject, Vector3.zero, .45f).setEaseOutBack());
        }

        private static string PlayerName(int client)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner.ClientId == client);
            return p ? PersonalWallet.NameOf(p) : "#" + client;
        }

        private void ClientUpdate()
        {
            if (animStart < 0) return;
            float t = Time.time - animStart;
            bool done = true;
            for (int i = 0; i < 3; i++)
            {
                float stop = 1.6f + i * .75f; // cada rolo para um pouco depois do anterior
                float end = targets[i] * 60f + 360f * (4 + i);
                if (t >= stop)
                {
                    if (!Mathf.Approximately(from[i], targets[i] * 60f))
                    {
                        Show(i, targets[i]);
                        AudioManager.PlayClipAt("Click", reels[i].position, false, AudioDistance.Short, .8f);
                    }
                    continue;
                }
                done = false;
                float k = t / stop;
                float eased = 1f - Mathf.Pow(1f - k, 3f);
                float start = from[i];
                reels[i].localRotation = Quaternion.Euler(Mathf.Lerp(start, end, eased), 0, 0);
            }
            if (!done) return;
            animStart = -1;
            switch (afterKind)
            {
                case Kind.Jackpot:
                    AudioManager.PlayClipAt("CasinoWinEpic", transform.position, false, AudioDistance.Medium, 1f);
                    AudioManager.PlayClipAt("Confetti", transform.position, false, AudioDistance.Medium, 1f);
                    Arena.Big("JACKPOT!", 3.5f);
                    break;
                case Kind.Triple:
                case Kind.Pair:
                    AudioManager.PlayClipAt("CasinoWinGrey", transform.position, false, AudioDistance.Short, .9f);
                    break;
                default:
                    if (afterMine) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                    break;
            }
            if (!string.IsNullOrEmpty(afterText)) ChatManager.ChatMessage(afterText);
        }
    }
}
