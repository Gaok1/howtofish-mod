using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using UnityEngine;
using Outcome = ArquipelagoPerdido.Content.BlackjackRules.Outcome;
using SeatState = ArquipelagoPerdido.Content.Blackjack.SeatState;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Uma mesa de 21 na ilha (uma por ilha do mod), em todo cliente: os pontos da mesa (marcadores do prop_mesa21),
    /// as cartas e fichas de verdade de cada lugar e o pirata dando as cartas. Cada estado novo de um lugar (do
    /// anfitriao) vira uma fila de passos (recolher, embaralhar, apostar, dar carta, virar, pagar...) que o pirata faz
    /// um de cada vez, com os clipes do Astra (PirataClips); a carta voando, virando e empilhando e feita aqui.
    /// Longe da mesa (ou numa ilha que ninguem ve) os passos acontecem na hora, sem animacao.
    /// </summary>
    internal sealed class BlackjackTable : MonoBehaviour
    {
        // ------------------------------------------------------------------ mesas

        private static readonly Dictionary<int, BlackjackTable> All = new Dictionary<int, BlackjackTable>();

        internal static int Count
        {
            get
            {
                foreach (var k in All.Where(kv => !kv.Value).Select(kv => kv.Key).ToList()) All.Remove(k);
                return All.Count;
            }
        }

        internal static IEnumerable<BlackjackTable> Tables => All.Values.Where(t => t);

        internal static BlackjackTable Find(int island) => All.TryGetValue(island, out var t) && t ? t : null;

        internal static BlackjackTable Nearest(Vector3 pos, float max)
        {
            BlackjackTable best = null;
            float bd = max;
            foreach (var t in Tables)
            {
                float d = Vector3.Distance(pos, t.transform.position);
                if (d <= bd) { bd = d; best = t; }
            }
            return best;
        }

        // ------------------------------------------------------------------ pontos da mesa (espaco da mesa)

        internal sealed class Layout
        {
            public float Felt = .8805f, Edge = -.46f;
            public Vector3 Pirate = new Vector3(0, 0, -.70f), ShoeMouth, Discard, Tray, Camera;
            public float PirateRot, ShoeRot;
            public readonly Vector3[] Bet = new Vector3[3], Double = new Vector3[3], Cards = new Vector3[3], Dealer = new Vector3[3], Rack = new Vector3[3], Stand = new Vector3[3];
            public readonly float[] CardRot = new float[3], DealerRot = new float[3], RackRot = new float[3];
            public string From = "";
        }

        internal Layout L = new Layout();
        internal int Island;
        internal string Key;
        private Transform pieces;

        /// <summary>Padrao (mesa antiga, sem marcadores): os 3 lugares no arco, a pista de cada um na frente do pirata.</summary>
        private static Layout Default()
        {
            var L = new Layout { From = "padrao" };
            float f = L.Felt;
            float[] ang = { 38f, 90f, 142f };
            for (int i = 0; i < 3; i++)
            {
                float a = ang[i] * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                var dir = new Vector3(c, 0, s);
                float top = Mathf.Atan2(-c, -s) * Mathf.Rad2Deg; // topo da carta aponta do lugar para o centro
                L.Bet[i] = new Vector3(.80f * c, f, L.Edge + .70f * s);
                L.Cards[i] = new Vector3(.50f * c, f, L.Edge + .46f * s);
                L.Double[i] = L.Bet[i] + Quaternion.Euler(0, top, 0) * Vector3.right * .10f;
                L.Rack[i] = new Vector3(.93f * c, f, L.Edge + .84f * s);
                L.Stand[i] = new Vector3(1.45f * c, 0, L.Edge + 1.35f * s);
                L.Dealer[i] = new Vector3(new[] { .34f, 0f, -.34f }[i], f, -.25f);
                L.CardRot[i] = top;
                L.DealerRot[i] = top;
                L.RackRot[i] = top;
                _ = dir;
            }
            L.ShoeMouth = new Vector3(.42f, f + .02f, -.33f);
            L.ShoeRot = 200f;
            L.Discard = new Vector3(-.44f, f, -.34f);
            L.Tray = new Vector3(-.22f, f + .02f, -.38f);
            L.Camera = new Vector3(0, f, -.05f);
            return L;
        }

        private static Layout FromModel(HtfmModel model)
        {
            var L = Default();
            int found = 0;
            bool M(string name, out Vector3 pos, out float rot)
            {
                pos = default; rot = 0;
                if (model == null || !model.TryMarker(name, out var m)) return false;
                pos = m.Pos; rot = m.rotY;
                found++;
                return true;
            }
            if (M("pirata", out var p, out var pr)) { L.Pirate = p; L.PirateRot = pr; }
            if (M("sapato_boca", out p, out pr)) { L.ShoeMouth = p; L.ShoeRot = pr; }
            if (M("descarte", out p, out _)) L.Discard = p;
            if (M("bandeja", out p, out _)) L.Tray = p;
            if (M("camera", out p, out _)) L.Camera = p;
            for (int i = 0; i < 3; i++)
            {
                if (M("aposta_" + i, out p, out _)) L.Bet[i] = p;
                if (M("dobro_" + i, out p, out _)) L.Double[i] = p;
                if (M("cartas_" + i, out p, out pr)) { L.Cards[i] = p; L.CardRot[i] = pr; }
                if (M("banca_" + i, out p, out pr)) { L.Dealer[i] = p; L.DealerRot[i] = pr; }
                if (M("ficheiro_" + i, out p, out pr)) { L.Rack[i] = p; L.RackRot[i] = pr; }
                if (M("lugar_" + i, out p, out _)) L.Stand[i] = p;
            }
            if (found > 0)
            {
                L.From = $"marcadores ({found})";
                L.Felt = L.Cards.Average(c => c.y);
            }
            return L;
        }

        /// <summary>Onde fica a carta k de uma mao (espaco da mesa): leque para a direita de quem le e para o topo.</summary>
        internal static (Vector3 pos, float yaw) SlotLocal(Layout L, int seat, bool dealer, int k, bool sideways = false)
        {
            var basePos = dealer ? L.Dealer[seat] : L.Cards[seat];
            float yaw = dealer ? L.DealerRot[seat] : L.CardRot[seat];
            var rot = Quaternion.Euler(0, yaw, 0);
            var pos = basePos + rot * new Vector3(.030f * k, 0, .020f * k) + Vector3.up * (.0006f + k * .0009f);
            if (sideways) pos += rot * new Vector3(.01f, 0, .01f) + Vector3.up * .001f;
            return (pos, yaw + (sideways ? 90f : 0f));
        }

        // ------------------------------------------------------------------ ritmo (o anfitriao usa para segurar o pagamento)

        internal static float DealSeconds => PirataClips.Length("Dar_1", .7f);
        internal static float FlipSeconds => PirataClips.Length("Virar_1", .9f);
        internal static float CollectSeconds => PirataClips.Length("Recolher_1", 1.1f);
        internal static float ShuffleSeconds => PirataClips.Length("Embaralhar", 2.6f);
        internal static bool ShuffleDue(int number) => number % 6 == 1;

        /// <summary>Quanto o pirata leva, a partir do pedido, para mostrar o resultado na mesa.</summary>
        internal static float SettleSeconds(int newCards, int dealerCards, int number, bool fresh)
        {
            float s = newCards * DealSeconds + FlipSeconds + Mathf.Max(0, dealerCards - 2) * DealSeconds + .3f;
            if (newCards >= 4) s += .35f + (fresh ? CollectSeconds : 0f) + (ShuffleDue(number) ? ShuffleSeconds : 0f);
            return s;
        }

        // ------------------------------------------------------------------ montagem

        private PirataClips clips, synthetic;
        private NPC pirate;
        private NpcLife life;
        private GameObject peek, discardPile;
        private int discardCount;
        private int back;

        internal NPC Pirate => pirate;
        internal string Describe => $"{Key}: pontos {L.From}, clipes {(clips != null && clips.FromFile ? "do Astra" : "simples")}, pirata {(life ? "vivo" : pirate ? "sem vida" : "-")}";

        internal void Init(HtfmModel model)
        {
            L = FromModel(model);
            All[Island] = this;
            back = Key == "geleira" ? BlackjackVisual.BackGeleira : Key == "cemiterio" ? BlackjackVisual.BackCemiterio : BlackjackVisual.BackRecife;
            pieces = new GameObject("ArqMesa21Pecas").transform;
            pieces.SetParent(transform, false);
            for (int i = 0; i < seats.Length; i++) seats[i] = new SeatView();
            clips = PirataClips.File;
            synthetic = PirataClips.Synthetic(L);
            try
            {
                // a carta de cima aparecendo na boca do sapato: e nela que o jogador clica para pedir
                peek = BlackjackVisual.Card(pieces, -1, back);
                peek.name = "ArqCartaDoSapato";
                peek.transform.localPosition = L.ShoeMouth + Vector3.up * .002f;
                peek.transform.localRotation = Quaternion.Euler(0, L.ShoeRot, 0) * Quaternion.Euler(0, 0, 180f);
                discardPile = BlackjackVisual.Deck(pieces, back, .001f);
                discardPile.name = "ArqDescarte";
                discardPile.transform.localPosition = L.Discard;
                discardPile.SetActive(false);
            }
            catch (Exception e) { Plugin.L.LogWarning("[21] pecas da mesa: " + e.Message); }
            Plugin.L.LogInfo("[21] mesa " + Describe + $", feltro {L.Felt:0.000}, sapato {L.ShoeMouth}, pirata {L.Pirate}");
        }

        internal void SetPirate(NPC npc)
        {
            pirate = npc;
            // o pirata vai para o lugar dele na mesa (perto o bastante para alcancar o feltro)
            npc.transform.position = transform.TransformPoint(L.Pirate);
            npc.transform.rotation = transform.rotation * Quaternion.Euler(0, L.PirateRot, 0);
        }

        private void OnDestroy()
        {
            if (All.TryGetValue(Island, out var t) && t == this) All.Remove(Island);
            if (life) life.Act = null;
        }

        // ------------------------------------------------------------------ lugares

        private sealed class SeatView
        {
            public int Client = Blackjack.Nobody, Number = -1;
            public bool Known;                   // ja recebeu algum estado deste lugar
            public SeatState Shown;
            public int PlayerQueued, DealerQueued;
            public bool BetQueued, DoubleQueued, SettleQueued;
            public readonly List<GameObject> PlayerCards = new List<GameObject>(), DealerCards = new List<GameObject>();
            public readonly List<GameObject> BetChips = new List<GameObject>(), DoubleChips = new List<GameObject>(), WinChips = new List<GameObject>();
            public GameObject Rack;
        }

        private readonly SeatView[] seats = new SeatView[Blackjack.Seats];

        internal int ClientAt(int seat) => seats[seat].Client;
        internal SeatState Shown(int seat) => seats[seat].Shown;
        internal int PlayerCardsOnTable(int seat) => seats[seat].PlayerCards.Count(c => c);
        internal int DealerCardsOnTable(int seat) => seats[seat].DealerCards.Count(c => c);
        internal IReadOnlyList<GameObject> PlayerCardObjects(int seat) => seats[seat].PlayerCards;
        internal IReadOnlyList<GameObject> DealerCardObjects(int seat) => seats[seat].DealerCards;
        internal IReadOnlyList<GameObject> BetChipObjects(int seat) => seats[seat].BetChips;
        internal GameObject RackOf(int seat) => seats[seat].Rack;
        internal GameObject Peek => peek;
        internal int Back => back;
        internal Transform Pieces => pieces;

        /// <summary>O lugar livre mais perto de quem quer sentar (-1: mesa cheia).</summary>
        internal int FreeSeatNear(Vector3 world, ICollection<int> taken)
        {
            var local = transform.InverseTransformPoint(world);
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < Blackjack.Seats; i++)
            {
                if (taken.Contains(i)) continue;
                float d = new Vector2(local.x - L.Stand[i].x, local.z - L.Stand[i].z).sqrMagnitude - (i == 1 ? .05f : 0f); // empate: o do meio
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>Cartas e fichas na mesa ou ainda na fila deste lugar (o jogador local espera o pirata acabar).</summary>
        internal bool Busy(int seat) => (step != null && step.Seat == seat && !step.Gesture) || queue.Any(s => s.Seat == seat && !s.Gesture);

        // ------------------------------------------------------------------ estado novo de um lugar

        private enum Kind { Collect, Shuffle, Bet, Double, Deal, Flip, Pay, Take, Return, Gesture }

        private sealed class Step
        {
            public Kind Kind;
            public int Seat = -1, Card, Slot;
            public bool Dealer, FaceUp, Sideways, Instant;
            public long Amount;
            public string Clip;
            public bool Gesture => Kind == Kind.Gesture;
        }

        private readonly List<Step> queue = new List<Step>();

        private void Enqueue(Step s) => queue.Add(s);

        internal void Apply(SeatState s)
        {
            if (s.Index < 0 || s.Index >= seats.Length) return;
            var v = seats[s.Index];
            int i = s.Index;
            // o primeiro estado de um lugar que ja tem cartas (quem chega no meio) aparece pronto, sem animacao
            bool first = !v.Known && s.HasCards;
            v.Known = true;
            bool newHand = s.Client != v.Client || s.Number != v.Number;
            if (newHand)
            {
                if (v.PlayerCards.Count > 0 || v.DealerCards.Count > 0 || v.BetChips.Count > 0 || v.WinChips.Count > 0 || queue.Any(q => q.Seat == i && !q.Gesture))
                    Enqueue(new Step { Kind = Kind.Collect, Seat = i, Clip = "Recolher_" + i, Instant = first });
                bool sat = v.Client != s.Client && s.Client != Blackjack.Nobody;
                v.Client = s.Client;
                v.Number = s.Number;
                v.PlayerQueued = v.DealerQueued = 0;
                v.BetQueued = v.DoubleQueued = v.SettleQueued = false;
                SetRack(i, s.Client != Blackjack.Nobody);
                if (sat && !first) Enqueue(new Step { Kind = Kind.Gesture, Seat = i, Clip = "Saudar" });
                if (sat && !first) Voice("pirata_saudacao", .44f);
            }
            v.Shown = s;
            if (s.Client == Blackjack.Nobody || !s.HasCards) return;
            bool instant = first;
            if (s.Over && step == null && queue.Count == 0 && v.PlayerQueued == 0 && Far) instant = true;

            if (newHand && ShuffleDue(s.Number) && !instant) Enqueue(new Step { Kind = Kind.Shuffle, Seat = -1, Clip = "Embaralhar" });
            if (!v.BetQueued)
            {
                Enqueue(new Step { Kind = Kind.Bet, Seat = i, Amount = s.Doubled ? s.Bet / 2 : s.Bet, Instant = instant });
                v.BetQueued = true;
            }
            // as duas primeiras de cada lado, intercaladas como na mesa de verdade
            while (v.PlayerQueued < 2 || v.DealerQueued < 2)
            {
                if (v.PlayerQueued <= v.DealerQueued && v.PlayerQueued < 2)
                {
                    Enqueue(new Step { Kind = Kind.Deal, Seat = i, Slot = v.PlayerQueued, Card = s.Player[v.PlayerQueued], FaceUp = true, Clip = "Dar_" + i, Instant = instant });
                    v.PlayerQueued++;
                }
                else
                {
                    int k = v.DealerQueued;
                    int card = k < s.Dealer.Length ? s.Dealer[k] : Blackjack.Hidden;
                    // a 2a do pirata cai virada; se a mao ja acabou (chegou tudo de uma vez) ela vira depois
                    bool up = k == 0;
                    Enqueue(new Step { Kind = Kind.Deal, Seat = i, Slot = k, Dealer = true, Card = up ? card : Blackjack.Hidden, FaceUp = up, Clip = "Dar_" + i, Instant = instant });
                    v.DealerQueued++;
                }
            }
            for (int k = v.PlayerQueued; k < s.Player.Length; k++)
            {
                bool dbl = s.Doubled && k == 2;
                if (dbl && !v.DoubleQueued)
                {
                    Enqueue(new Step { Kind = Kind.Double, Seat = i, Amount = s.Bet / 2, Instant = instant });
                    v.DoubleQueued = true;
                }
                Enqueue(new Step { Kind = Kind.Deal, Seat = i, Slot = k, Card = s.Player[k], FaceUp = true, Sideways = dbl, Clip = "Dar_" + i, Instant = instant });
                v.PlayerQueued = k + 1;
            }
            if (s.Over && !v.SettleQueued)
            {
                v.SettleQueued = true;
                if (s.Dealer.Length > 1) Enqueue(new Step { Kind = Kind.Flip, Seat = i, Slot = 1, Card = s.Dealer[1], Dealer = true, Clip = "Virar_" + i, Instant = instant });
                for (int k = 2; k < s.Dealer.Length; k++)
                    Enqueue(new Step { Kind = Kind.Deal, Seat = i, Slot = k, Dealer = true, Card = s.Dealer[k], FaceUp = true, Clip = "Dar_" + i, Instant = instant });
                v.DealerQueued = Mathf.Max(v.DealerQueued, s.Dealer.Length);
                long profit = s.Payout - s.Bet;
                switch ((Outcome)s.Result)
                {
                    case Outcome.Blackjack:
                        Enqueue(new Step { Kind = Kind.Gesture, Seat = i, Clip = "Espanto", Instant = instant, Amount = s.Result });
                        Enqueue(new Step { Kind = Kind.Pay, Seat = i, Amount = profit, Clip = "Pagar_" + i, Instant = instant });
                        Enqueue(new Step { Kind = Kind.Return, Seat = i, Instant = instant });
                        break;
                    case Outcome.Win:
                        Enqueue(new Step { Kind = Kind.Pay, Seat = i, Amount = profit, Clip = "Pagar_" + i, Instant = instant });
                        Enqueue(new Step { Kind = Kind.Return, Seat = i, Instant = instant });
                        Enqueue(new Step { Kind = Kind.Gesture, Seat = i, Clip = "Lamentar", Instant = instant, Amount = s.Result });
                        break;
                    case Outcome.Push:
                        Enqueue(new Step { Kind = Kind.Return, Seat = i, Instant = instant, Amount = -1 });
                        break;
                    default:
                        Enqueue(new Step { Kind = Kind.Take, Seat = i, Clip = "Cobrar_" + i, Instant = instant });
                        Enqueue(new Step { Kind = Kind.Gesture, Seat = i, Clip = "Rir", Instant = instant, Amount = s.Result });
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ quadro a quadro

        private Step step;
        private PirataClips.Clip clip;
        private float clipT, stepLen;
        private int nextEvent;
        private bool stepEnded;
        private GameObject inHand;          // carta presa na mao direita (de "pega" a "solta")
        private readonly List<GameObject> handChips = new List<GameObject>();
        private GameObject deckR, deckL;

        /// <summary>Longe da mesa nao anima nada: os passos acontecem na hora.</summary>
        private bool Far
        {
            get
            {
                var cam = GameInfo.CurCamera;
                return !cam || (cam.transform.position - transform.position).sqrMagnitude > 35f * 35f;
            }
        }

        internal bool Idle => step == null && queue.Count == 0;

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            TickFlights(dt);
            if (step != null && step.Gesture && queue.Count > 0 && queue[0].Kind != Kind.Gesture) EndStep(); // gesto cede a vez
            if (step == null && queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                BeginStep(next);
            }
            if (step == null) { TickIdle(dt); return; }
            clipT += dt;
            FireEvents();
            if (clipT >= stepLen) EndStep();
        }

        private void LateUpdate()
        {
            // a carta/fichas presas acompanham a mao depois do IK
            if (inHand) inHand.transform.position = HandPoint(true) + Vector3.down * .012f;
            for (int i = 0; i < handChips.Count; i++)
                if (handChips[i]) handChips[i].transform.position = HandPoint(true) + Vector3.down * (.02f - i * BlackjackVisual.ChipH);
            if (deckR) deckR.transform.position = HandPoint(true) + Vector3.down * .03f;
            if (deckL) deckL.transform.position = HandPoint(false) + Vector3.down * .03f;
        }

        private PirataClips.Clip ClipNamed(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (clips != null && clips.Clips.TryGetValue(name, out var c)) return c;
            return synthetic.Clips.TryGetValue(name, out c) ? c : null;
        }

        private PirataClips.Pose ReadyPose => clips != null && (clips.Ready.HasR || clips.Ready.HasL) ? clips.Ready : synthetic.Ready;

        private void BeginStep(Step s)
        {
            step = s;
            stepEnded = false;
            clipT = 0;
            nextEvent = 0;
            bool instant = s.Instant || Far || (!pirate && s.Clip != null);
            clip = instant ? null : ClipNamed(s.Clip);
            stepLen = clip != null ? clip.Length : instant ? 0f : s.Kind == Kind.Bet || s.Kind == Kind.Double ? .4f : s.Kind == Kind.Return ? .55f : 0f;
            if (clip != null) StartPose(clip);
            if (s.Kind == Kind.Gesture && !instant) Voice(s.Clip == "Rir" ? "pirata_riso" : s.Clip == "Lamentar" ? "pirata_lamenta" : s.Clip == "Espanto" ? "pirata_espanto" : null, .45f);
            if (s.Kind == Kind.Gesture && s.Seat >= 0 && s.Amount != 0 && !s.Instant) BlackjackSeat.OnResult(this, s.Seat, (Outcome)s.Amount);
            if (s.Kind == Kind.Return && s.Amount == -1 && !s.Instant) BlackjackSeat.OnResult(this, s.Seat, Outcome.Push);
            if (instant || clip == null)
            {
                // sem clipe: tudo que o passo faz acontece agora (com um deslize curto se estiver perto)
                RunAll(instant);
                if (stepLen <= 0f) EndStep();
            }
        }

        private void FireEvents()
        {
            if (clip == null) return;
            var ev = EventsOf(step, clip);
            while (nextEvent < ev.Count && ev[nextEvent].t <= clipT)
            {
                Do(ev[nextEvent].name, false);
                nextEvent++;
            }
        }

        /// <summary>Eventos do clipe, com os que faltarem postos em fracoes padrao do clipe.</summary>
        private static List<(float t, string name)> EventsOf(Step s, PirataClips.Clip c)
        {
            var ev = new List<(float t, string name)>(c.Events);
            void Need(string name, float frac) { if (!c.Has(name)) ev.Add((c.Length * frac, name)); }
            switch (s.Kind)
            {
                case Kind.Deal: Need("pega", .25f); Need("solta", .6f); break;
                case Kind.Flip: Need("vira", .5f); break;
                case Kind.Collect: Need("recolhe", .55f); break;
                case Kind.Pay: Need("pega_fichas", .3f); Need("solta_fichas", .7f); break;
                case Kind.Take: Need("puxa_fichas", .5f); break;
                case Kind.Shuffle: Need("maco_mao", .12f); Need("maco_junta", .7f); Need("maco_sapato", .88f); break;
            }
            ev.Sort((a, b) => a.t.CompareTo(b.t));
            return ev;
        }

        private void RunAll(bool instant)
        {
            switch (step.Kind)
            {
                case Kind.Deal: Do("pega", instant); Do("solta", instant); break;
                case Kind.Flip: Do("vira", instant); break;
                case Kind.Collect: Do("recolhe", instant); break;
                case Kind.Pay: Do("pega_fichas", instant); Do("solta_fichas", instant); break;
                case Kind.Take: Do("puxa_fichas", instant); break;
                case Kind.Shuffle: Do("maco_mao", instant); Do("maco_sapato", instant); break;
                case Kind.Bet: PlaceBet(step.Seat, step.Amount, false, instant); break;
                case Kind.Double: PlaceBet(step.Seat, step.Amount, true, instant); break;
                case Kind.Return: ReturnChips(step.Seat, instant); break;
            }
        }

        private void EndStep()
        {
            if (step == null || stepEnded) return;
            stepEnded = true;
            // o que o clipe nao chegou a fazer (cortado) acontece agora
            if (clip != null)
            {
                var ev = EventsOf(step, clip);
                for (; nextEvent < ev.Count; nextEvent++) Do(ev[nextEvent].name, false);
            }
            if (inHand) Do("solta", false);
            EndPose();
            step = null;
            clip = null;
        }

        // ------------------------------------------------------------------ o que cada evento faz

        private void Do(string ev, bool instant)
        {
            if (ev.StartsWith("som:", StringComparison.Ordinal)) { Sound(ev.Substring(4)); return; }
            var s = step;
            if (s == null) return;
            bool sounds = clip == null || !clip.HasSounds; // o clipe do Astra ja diz onde cai o som
            var v = s.Seat >= 0 ? seats[s.Seat] : null;
            switch (ev)
            {
                case "pega":
                    if (s.Kind != Kind.Deal || inHand) break;
                    var list = s.Dealer ? v.DealerCards : v.PlayerCards;
                    var card = BlackjackVisual.Card(pieces, s.FaceUp ? s.Card : Blackjack.Hidden, back);
                    // sai do sapato virada para baixo
                    card.transform.localPosition = L.ShoeMouth + Vector3.up * .004f;
                    card.transform.localRotation = Quaternion.Euler(0, L.ShoeRot, 0) * Quaternion.Euler(0, 0, 180f);
                    while (list.Count <= s.Slot) list.Add(null);
                    if (list[s.Slot]) Object.Destroy(list[s.Slot]);
                    list[s.Slot] = card;
                    if (!instant && pirate) inHand = card;
                    break;
                case "solta":
                    if (s.Kind != Kind.Deal) break;
                    var lst = s.Dealer ? v.DealerCards : v.PlayerCards;
                    var go = s.Slot < lst.Count ? lst[s.Slot] : null;
                    if (inHand == go) inHand = null;
                    if (!go) break;
                    var (pos, yaw) = SlotLocal(L, s.Seat, s.Dealer, s.Slot, s.Sideways);
                    yaw += UnityEngine.Random.Range(-3f, 3f);
                    if (instant) Place(go.transform, pos, yaw, s.FaceUp ? 0f : 180f);
                    else Fly(go.transform, pos, yaw, s.FaceUp ? 0f : 180f, .30f + .05f * s.Slot, .035f);
                    if (sounds && !instant) Sound("carta_desliza");
                    break;
                case "vira":
                    if (s.Kind != Kind.Flip) break;
                    var hole = s.Slot < v.DealerCards.Count ? v.DealerCards[s.Slot] : null;
                    if (!hole) break;
                    BlackjackVisual.SetFace(hole, s.Card, back);
                    var (hp, hy) = SlotLocal(L, s.Seat, true, s.Slot);
                    if (instant) Place(hole.transform, hp, hy, 0f);
                    else Fly(hole.transform, hp, hy, 0f, .32f, .06f, flipFrom: 180f);
                    if (sounds && !instant) Sound("carta_vira");
                    break;
                case "recolhe":
                    if (s.Kind != Kind.Collect) break;
                    var all = v.PlayerCards.Concat(v.DealerCards).Where(c => c).ToList();
                    v.PlayerCards.Clear();
                    v.DealerCards.Clear();
                    foreach (var c in v.BetChips.Concat(v.DoubleChips).Concat(v.WinChips)) if (c) Object.Destroy(c);
                    v.BetChips.Clear(); v.DoubleChips.Clear(); v.WinChips.Clear();
                    for (int k = 0; k < all.Count; k++)
                    {
                        var c = all[k];
                        if (instant) { Object.Destroy(c); AddDiscard(); continue; }
                        Fly(c.transform, L.Discard + Vector3.up * (.002f + (discardCount + k) * .0006f), L.ShoeRot + UnityEngine.Random.Range(-6f, 6f), 180f, .30f + k * .04f, .05f,
                            done: () => { if (c) Object.Destroy(c); AddDiscard(); });
                    }
                    if (sounds && !instant && all.Count > 0) Sound("carta_desliza");
                    break;
                case "maco_mao":
                    if (discardPile) discardPile.SetActive(false);
                    discardCount = 0;
                    if (!instant && pirate)
                    {
                        deckR = BlackjackVisual.Deck(pieces, back, .012f);
                        deckL = BlackjackVisual.Deck(pieces, back, .012f);
                        deckR.transform.localRotation = deckL.transform.localRotation = Quaternion.Euler(0, L.PirateRot, 0);
                    }
                    if (sounds && !instant) Sound("embaralhar");
                    break;
                case "maco_junta":
                    if (deckL) { Object.Destroy(deckL); deckL = null; }
                    if (deckR) deckR.transform.localScale = new Vector3(1, .024f, 1);
                    break;
                case "maco_sapato":
                    if (deckR) { Object.Destroy(deckR); deckR = null; }
                    if (deckL) { Object.Destroy(deckL); deckL = null; }
                    if (sounds && !instant) Sound("maco_bate");
                    break;
                case "pega_fichas":
                    if (s.Kind != Kind.Pay) break;
                    foreach (var c in v.WinChips) if (c) Object.Destroy(c);
                    v.WinChips.Clear();
                    var chips = BlackjackRules.Chips(s.Amount);
                    for (int k = 0; k < chips.Count; k++)
                    {
                        var chip = BlackjackVisual.Chip(pieces, chips[k]);
                        chip.transform.localPosition = L.Tray + Vector3.up * (k * BlackjackVisual.ChipH);
                        v.WinChips.Add(chip);
                        if (!instant && pirate && k < 6) handChips.Add(chip);
                    }
                    break;
                case "solta_fichas":
                    if (s.Kind != Kind.Pay) break;
                    handChips.Clear();
                    StackTo(v.WinChips, WinSpot(s.Seat), instant, .35f);
                    if (sounds && !instant) Sound("fichas");
                    break;
                case "puxa_fichas":
                    if (s.Kind != Kind.Take) break;
                    var lost = v.BetChips.Concat(v.DoubleChips).Where(c => c).ToList();
                    v.BetChips.Clear(); v.DoubleChips.Clear();
                    for (int k = 0; k < lost.Count; k++)
                    {
                        var c = lost[k];
                        if (instant) { Object.Destroy(c); continue; }
                        Fly(c.transform, L.Tray + Vector3.up * (k * BlackjackVisual.ChipH), 0, 0, .40f + k * .015f, .02f, done: () => { if (c) Object.Destroy(c); });
                    }
                    if (sounds && !instant && lost.Count > 0) Sound("fichas");
                    break;
            }
        }

        private void AddDiscard()
        {
            discardCount++;
            if (!discardPile) return;
            discardPile.SetActive(true);
            discardPile.transform.localScale = new Vector3(1, Mathf.Min(.03f, discardCount * .0006f), 1);
        }

        private Vector3 WinSpot(int seat)
        {
            var toPirate = Quaternion.Euler(0, L.CardRot[seat], 0) * Vector3.forward;
            return L.Bet[seat] + toPirate * .055f + Quaternion.Euler(0, L.CardRot[seat], 0) * Vector3.right * .03f;
        }

        /// <summary>A aposta (ou o dobro) do lugar: as fichas saem do ficheiro e empilham no circulo.</summary>
        private void PlaceBet(int seat, long amount, bool dbl, bool instant)
        {
            var v = seats[seat];
            var list = dbl ? v.DoubleChips : v.BetChips;
            // o jogador local ja empilhou as fichas dele no circulo: elas ficam
            var mine = dbl ? null : BlackjackSeat.TakeLocalChips(this, seat, amount);
            foreach (var c in list) if (c) Object.Destroy(c);
            list.Clear();
            if (mine != null && mine.Count > 0) { list.AddRange(mine); return; }
            var spot = dbl ? L.Double[seat] : L.Bet[seat];
            var chips = BlackjackRules.Chips(amount);
            for (int k = 0; k < chips.Count; k++)
            {
                var chip = BlackjackVisual.Chip(pieces, chips[k]);
                chip.transform.localPosition = L.Rack[seat] + Vector3.up * .03f;
                list.Add(chip);
            }
            StackTo(list, spot, instant, .30f);
            if (!instant) Sound("ficha_poe");
        }

        /// <summary>Fichas de volta para o jogador (empate, ou aposta + premio): deslizam ate o ficheiro e somem.</summary>
        private void ReturnChips(int seat, bool instant)
        {
            var v = seats[seat];
            var back = v.BetChips.Concat(v.DoubleChips).Concat(v.WinChips).Where(c => c).ToList();
            v.BetChips.Clear(); v.DoubleChips.Clear(); v.WinChips.Clear();
            for (int k = 0; k < back.Count; k++)
            {
                var c = back[k];
                if (instant) { Object.Destroy(c); continue; }
                Fly(c.transform, L.Rack[seat] + Vector3.up * (.01f + k * .001f), 0, 0, .40f + k * .012f, .02f, done: () => { if (c) Object.Destroy(c); });
            }
            if (!instant && back.Count > 0) Sound("fichas");
        }

        /// <summary>Empilha as fichas em ate 3 pilhas lado a lado (por valor) em volta de um ponto.</summary>
        internal void StackTo(List<GameObject> chips, Vector3 spot, bool instant, float dur)
        {
            var byValue = chips.Where(c => c).GroupBy(c => c.name).ToList();
            int col = 0;
            foreach (var g in byValue)
            {
                var off = new Vector3((col % 3 - 1) * .047f, 0, (col / 3) * .047f);
                int h = 0;
                foreach (var c in g)
                {
                    var to = spot + off + Vector3.up * (h * BlackjackVisual.ChipH + .0005f);
                    if (instant) Place(c.transform, to, 0, 0);
                    else Fly(c.transform, to, 0, 0, dur + h * .02f, .03f);
                    h++;
                }
                col++;
            }
        }

        // ------------------------------------------------------------------ ficheiro (as fichas do jogador sentado)

        private void SetRack(int seat, bool on)
        {
            var v = seats[seat];
            if (!on) { if (v.Rack) Object.Destroy(v.Rack); v.Rack = null; return; }
            if (v.Rack) return;
            v.Rack = new GameObject("ArqFicheiro" + seat);
            v.Rack.transform.SetParent(pieces, false);
            v.Rack.transform.localPosition = L.Rack[seat];
            v.Rack.transform.localRotation = Quaternion.Euler(0, L.RackRot[seat], 0);
            for (int d = 0; d < BlackjackRules.ChipValues.Length; d++)
            {
                var stack = new GameObject("Pilha" + BlackjackRules.ChipValues[d]);
                stack.transform.SetParent(v.Rack.transform, false);
                stack.transform.localPosition = RackSlotLocal(d);
                for (int k = 0; k < 6; k++)
                {
                    var c = BlackjackVisual.Chip(stack.transform, d);
                    c.transform.localPosition = Vector3.up * (k * BlackjackVisual.ChipH);
                    c.transform.localRotation = Quaternion.Euler(0, k * 37f, 0);
                }
            }
        }

        /// <summary>Pilha d do ficheiro no espaco do ficheiro (+X = direita de quem senta): da menor, a esquerda, para a maior.</summary>
        internal static Vector3 RackSlotLocal(int d) => new Vector3((2 - d) * .05f, 0, 0);

        /// <summary>Centro (espaco da mesa) da pilha d do ficheiro de um lugar.</summary>
        internal Vector3 RackSlot(int seat, int d) => L.Rack[seat] + Quaternion.Euler(0, L.RackRot[seat], 0) * RackSlotLocal(d);

        // ------------------------------------------------------------------ voo das pecas (espaco da mesa)

        private sealed class Flight
        {
            public Transform T;
            public Vector3 P0, P1;
            public Quaternion R0;
            public float Yaw1, Flip0, Flip1, Arc, Dur, Age;
            public bool UseFlip;
            public Action Done;
        }

        private readonly List<Flight> flights = new List<Flight>();

        internal void Place(Transform t, Vector3 pos, float yaw, float flip)
        {
            flights.RemoveAll(f => f.T == t);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, flip);
        }

        /// <summary>Leva a peca ate pos (espaco da mesa) num arco, girando ate o yaw e virando (flip 0 = para cima, 180 = para baixo).</summary>
        internal void Fly(Transform t, Vector3 pos, float yaw, float flip, float dur, float arc, Action done = null, float? flipFrom = null)
        {
            flights.RemoveAll(f => f.T == t);
            var r0 = t.localRotation;
            // virada de partida: pela normal da peca (para cima ou para baixo)
            float f0 = flipFrom ?? (Vector3.Dot(r0 * Vector3.up, Vector3.up) >= 0 ? 0f : 180f);
            flights.Add(new Flight { T = t, P0 = t.localPosition, P1 = pos, R0 = r0, Yaw1 = yaw, Flip0 = f0, Flip1 = flip, Arc = arc, Dur = Mathf.Max(.05f, dur), Done = done, UseFlip = f0 != flip });
        }

        private void TickFlights(float dt)
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var f = flights[i];
                if (!f.T) { flights.RemoveAt(i); continue; }
                f.Age += dt;
                float k = Mathf.Clamp01(f.Age / f.Dur);
                float e = 1f - (1f - k) * (1f - k) * (1f - k); // sai rapido e assenta devagar
                var p = Vector3.Lerp(f.P0, f.P1, e) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * f.Arc);
                f.T.localPosition = p;
                var target = Quaternion.Euler(0, f.Yaw1, 0);
                if (f.UseFlip)
                {
                    // vira em volta do comprimento da carta, no meio do caminho
                    float fk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .8f, k));
                    var yawNow = Quaternion.Slerp(Quaternion.Euler(0, YawOf(f.R0), 0), target, e);
                    f.T.localRotation = yawNow * Quaternion.Euler(0, 0, Mathf.Lerp(f.Flip0, f.Flip1, fk));
                }
                else f.T.localRotation = Quaternion.Slerp(f.R0, target * Quaternion.Euler(0, 0, f.Flip1), e);
                if (k >= 1f)
                {
                    flights.RemoveAt(i);
                    f.Done?.Invoke();
                }
            }
        }

        private static float YawOf(Quaternion q)
        {
            var fwd = q * Vector3.forward;
            fwd.y = 0;
            return fwd.sqrMagnitude < 1e-6f ? 0f : Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
        }

        // ------------------------------------------------------------------ o pirata

        private PirataClips.Pose poseFrom, poseNow;
        private float poseBlend = 1f, weight, idleT;
        private PirataClips.Clip idleClip;
        private bool acting;

        private void StartPose(PirataClips.Clip c)
        {
            poseFrom = poseNow;
            poseBlend = 0f;
            acting = true;
            Hook();
        }

        private void EndPose()
        {
            poseFrom = poseNow;
            poseBlend = 0f;
        }

        private void Hook()
        {
            if (!pirate) return;
            if (!life) life = pirate.GetComponent<NpcLife>();
            if (life && life.Act == null) life.Act = Acting;
        }

        /// <summary>Sem passo: segura a pose de pronto (e tamborila) com alguem sentado; sem ninguem, devolve o pirata a vida normal.</summary>
        private void TickIdle(float dt)
        {
            bool someone = seats.Any(s => s.Client != Blackjack.Nobody);
            bool waiting = seats.Any(s => s.Client != Blackjack.Nobody && s.Shown.InPlay);
            acting = someone;
            if (someone) Hook();
            var want = waiting ? ClipNamed("Esperar") : null;
            if (want != idleClip) { idleClip = want; idleT = 0; poseFrom = poseNow; poseBlend = 0f; }
            if (idleClip != null) idleT = (idleT + dt) % Mathf.Max(.1f, idleClip.Length);
        }

        private NpcLife.Acting Acting()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            weight = Mathf.MoveTowards(weight, acting ? 1f : 0f, dt / (acting ? .25f : .5f));
            poseBlend = Mathf.MoveTowards(poseBlend, 1f, dt / .15f);
            PirataClips.Pose target;
            if (step != null && clip != null) target = PirataClips.Sample(clip, Mathf.Min(clipT, clip.Length), ReadyPose);
            else if (idleClip != null) target = PirataClips.Sample(idleClip, idleT, ReadyPose);
            else target = ReadyPose;
            poseNow = poseBlend >= 1f ? target : PirataClips.Lerp(poseFrom, target, Mathf.SmoothStep(0f, 1f, poseBlend));
            if (weight <= 0f && !acting && life) { life.Act = null; }
            var tr = transform;
            return new NpcLife.Acting
            {
                Weight = weight,
                HasR = poseNow.HasR, HasL = poseNow.HasL, HasLook = poseNow.HasLook,
                HandR = tr.TransformPoint(poseNow.HandR), HandL = tr.TransformPoint(poseNow.HandL), Look = tr.TransformPoint(poseNow.Look),
                Lean = poseNow.Lean, Turn = poseNow.Turn,
            };
        }

        /// <summary>Onde a mao segura a carta: um pouco alem do punho, na direcao do antebraco.</summary>
        private Vector3 HandPoint(bool right)
        {
            if (life)
            {
                var hand = right ? life.HandBoneR : life.HandBoneL;
                var arm = right ? life.ArmLowerR : life.ArmLowerL;
                if (hand && arm) return hand.position + (hand.position - arm.position).normalized * .06f;
            }
            return transform.TransformPoint(right ? poseNow.HandR : poseNow.HandL);
        }

        // ------------------------------------------------------------------ sons

        private static readonly Dictionary<string, float> Volumes = new Dictionary<string, float>
        {
            { "embaralhar", .69f }, { "maco_bate", .49f }, { "carta_desliza", .42f }, { "carta_vira", .43f }, { "ficha_poe", .36f }, { "fichas", .32f },
        };

        private static readonly Dictionary<string, string> Files = new Dictionary<string, string>
        {
            { "embaralhar", "mesa21_embaralhar" }, { "maco_bate", "mesa21_maco" }, { "carta_desliza", "mesa21_carta" }, { "carta_vira", "mesa21_vira" },
            { "ficha_poe", "mesa21_ficha" }, { "fichas", "mesa21_fichas" }, { "pirata_riso", "mesa21_pirata_riso" }, { "pirata_lamenta", "mesa21_pirata_lamenta" },
            { "pirata_espanto", "mesa21_pirata_espanto" }, { "pirata_saudacao", "mesa21_pirata_saudacao" },
        };

        internal void Sound(string action, float vol = -1f)
        {
            if (string.IsNullOrEmpty(action) || !Files.TryGetValue(action, out var file)) return;
            if (vol < 0) vol = Volumes.TryGetValue(action, out var v) ? v : .5f;
            ModSounds.PlayAt(file, transform.TransformPoint(L.Camera), Mathf.Clamp01(vol * 1.6f), AudioDistance.Short);
        }

        private void Voice(string action, float vol)
        {
            if (string.IsNullOrEmpty(action) || !Files.TryGetValue(action, out var file)) return;
            var at = pirate ? pirate.transform.position + Vector3.up * 1.5f : transform.position;
            ModSounds.PlayAt(file, at, Mathf.Clamp01(vol * 1.6f), AudioDistance.Medium);
        }
    }
}
