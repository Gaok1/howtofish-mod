using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Move = ArquipelagoPerdido.Content.Blackjack.Move;
using Refusal = ArquipelagoPerdido.Content.Blackjack.Refusal;
using Outcome = ArquipelagoPerdido.Content.BlackjackRules.Outcome;
using SeatState = ArquipelagoPerdido.Content.Blackjack.SeatState;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// O jogador local sentado na mesa de 21: a camera vai para a vista de cima (reto para baixo, pirata no alto da tela),
    /// o cursor fica solto e o jogo e na mesa. Apostar: clicar nas pilhas do ficheiro (1-5) empilha fichas no circulo;
    /// clicar na aposta (ou botao direito) tira a ultima. Sapato: dar as cartas / pedir / de novo (Espaco, H). As
    /// proprias cartas: parar (S). Anel x2: dobrar (D). Passar o mouse contorna a peca e mostra o que ela faz; a barra
    /// de baixo mostra as teclas. No controle o direcional escolhe a peca e A usa. Esc ou E levanta.
    /// </summary>
    internal static class BlackjackSeat
    {
        private const float CamFov = 55f, EnterSeconds = .6f, LeaveDistance = 6f;

        internal static BlackjackTable Table { get; private set; }
        internal static int Index { get; private set; } = -1;
        internal static bool Seated => Table && Index >= 0;
        private static BlackjackTable camTable;
        private static float camW, sitFrame;
        private static bool asking;
        private static float askedAt, waitingSince = -1;
        private static int seatNumber = -1;

        private static string T(string pt, string en) => ModText.Pick(pt, en);

        // ------------------------------------------------------------------ sentar e levantar

        /// <summary>E na mesa: pede um lugar ao anfitriao.</summary>
        internal static void AskToSit(BlackjackTable table)
        {
            if (Seated || !table) return;
            if (asking && Time.unscaledTime - askedAt < 2f) return;
            asking = true;
            askedAt = Time.unscaledTime;
            Blackjack.Request(Move.Sit);
        }

        internal static void OnReply(Move move, Refusal refusal, int island, int index)
        {
            if (move == Move.Sit)
            {
                asking = false;
                if (refusal == Refusal.None)
                {
                    var table = BlackjackTable.Find(island);
                    if (table && !Seated) Enter(table, index);
                    return;
                }
                Deny(refusal == Refusal.Full ? T("A mesa está cheia: espere um lugar vagar.", "The table is full: wait for a seat.")
                    : refusal == Refusal.Elsewhere ? T("Sua mão ainda está aberta na mesa de outra ilha.", "Your hand is still open at another island's table.")
                    : T("Chegue mais perto da mesa.", "Get closer to the table."), true);
                return;
            }
            waitingSince = -1;
            switch (refusal)
            {
                case Refusal.Money: Deny(T("Você não tem esse dinheiro.", "You don't have that much money.")); ClearLocalChips(true); break;
                case Refusal.Bet: Deny(T($"A mesa aceita de ${BlackjackRules.MinBet:N0} a ${BlackjackRules.MaxBet:N0}.", $"The table takes ${BlackjackRules.MinBet:N0} to ${BlackjackRules.MaxBet:N0}.")); ClearLocalChips(true); break;
                case Refusal.Far: Deny(T("Chegue mais perto da mesa.", "Get closer to the table.")); break;
                case Refusal.NoSeat: Deny(T("Sente-se primeiro.", "Sit down first.")); Leave(false); break;
            }
        }

        /// <summary>Estado de um lugar (todos recebem): o do jogador local libera o pedido; lugar perdido levanta.</summary>
        internal static void OnSeat(SeatState s)
        {
            if (!Seated || s.Island != Table.Island || s.Index != Index) return;
            waitingSince = -1;
            if (s.Client == Blackjack.Nobody) { Leave(false); return; }
            if (s.Number != seatNumber && s.HasCards) { seatNumber = s.Number; ClearBanner(); }
        }

        private static void Enter(BlackjackTable table, int index)
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            if (StallMenu.IsOpen) StallMenu.Close();
            Table = camTable = table;
            Index = index;
            sitFrame = Time.frameCount;
            seatNumber = table.Shown(index).Number;
            waitingSince = -1;
            Hands(p, false);
            PlayerCamera.ToggleMouse(true);
            BuildUi();
            Plugin.L.LogInfo($"[21] sentou na mesa {table.Key}, lugar {index}");
        }

        /// <summary>Levanta (Esc, E, morreu, se afastou...). A mao aberta espera no anfitriao.</summary>
        internal static void Leave(bool tell = true)
        {
            if (!Seated) return;
            if (tell) Blackjack.Request(Move.Leave);
            ClearLocalChips(false);
            Unhover();
            Table = null;
            Index = -1;
            DestroyUi();
            PlayerCamera.ToggleMouse(false);
            Plugin.L.LogInfo("[21] levantou da mesa");
        }

        // ------------------------------------------------------------------ aposta montada aqui (antes de dar as cartas)

        private static readonly List<GameObject> localChips = new List<GameObject>();
        private static readonly List<int> localValues = new List<int>();
        private static int lastWager;

        private static int Wager => localValues.Sum(i => BlackjackRules.ChipValues[i]);

        private static void AddChip(int index)
        {
            int value = BlackjackRules.ChipValues[index];
            if (Wager + value > BlackjackRules.MaxBet) { Deny(T($"A aposta máxima é ${BlackjackRules.MaxBet:N0}.", $"The maximum bet is ${BlackjackRules.MaxBet:N0}.")); return; }
            if (Wager + value > MoneyManager.Money) { Deny(T("Você não tem esse dinheiro.", "You don't have that much money.")); return; }
            var chip = BlackjackVisual.Chip(Table.Pieces, index);
            chip.transform.localPosition = Table.RackSlot(Index, index) + Vector3.up * .03f;
            localChips.Add(chip);
            localValues.Add(index);
            Restack(false);
            Table.Sound("ficha_poe");
        }

        private static void RemoveChip()
        {
            if (localChips.Count == 0) return;
            int last = localChips.Count - 1;
            var chip = localChips[last];
            int index = localValues[last];
            localChips.RemoveAt(last);
            localValues.RemoveAt(last);
            if (chip && Table) Table.Fly(chip.transform, Table.RackSlot(Index, index) + Vector3.up * .03f, 0, 0, .25f, .03f, () => { if (chip) Object.Destroy(chip); });
            else if (chip) Object.Destroy(chip);
            Restack(false);
            if (Table) Table.Sound("ficha_poe", .25f);
        }

        private static void Restack(bool instant)
        {
            if (!Table) return;
            // a ordem dos nomes garante as maiores primeiro: as pilhas ficam no mesmo lugar enquanto se aposta
            var ordered = localChips.Select((c, k) => (c, v: localValues[k])).OrderBy(x => x.v).Select(x => x.c).ToList();
            Table.StackTo(ordered, Table.L.Bet[Index], instant, .22f);
        }

        /// <summary>O pirata vai mostrar a aposta deste lugar: as fichas que o jogador local empilhou viram as da mesa.</summary>
        internal static List<GameObject> TakeLocalChips(BlackjackTable table, int seat, long amount)
        {
            if (table != Table || seat != Index || localChips.Count == 0) return null;
            if (Wager != amount) { ClearLocalChips(false); return null; }
            var taken = localChips.Where(c => c).ToList();
            localChips.Clear();
            localValues.Clear();
            return taken;
        }

        private static void ClearLocalChips(bool fly)
        {
            for (int k = 0; k < localChips.Count; k++)
            {
                var c = localChips[k];
                if (!c) continue;
                if (fly && Table) Table.Fly(c.transform, Table.RackSlot(Index, localValues[k]) + Vector3.up * .03f, 0, 0, .3f, .03f, () => { if (c) Object.Destroy(c); });
                else Object.Destroy(c);
            }
            localChips.Clear();
            localValues.Clear();
        }

        /// <summary>"De novo": monta a mesma aposta da ultima mao (as fichas voam do ficheiro) e pede as cartas.</summary>
        private static void Again()
        {
            int amount = Mathf.Min(lastWager, BlackjackRules.MaxBet);
            if (amount < BlackjackRules.MinBet) return;
            if (amount > MoneyManager.Money) { Deny(T("Você não tem esse dinheiro.", "You don't have that much money.")); return; }
            foreach (int index in BlackjackRules.Chips(amount))
            {
                var chip = BlackjackVisual.Chip(Table.Pieces, index);
                chip.transform.localPosition = Table.RackSlot(Index, index) + Vector3.up * .03f;
                localChips.Add(chip);
                localValues.Add(index);
            }
            Restack(false);
            Table.Sound("ficha_poe");
            Deal();
        }

        private static void Deal()
        {
            int amount = Wager;
            if (amount < BlackjackRules.MinBet) { Deny(T($"Aposte pelo menos ${BlackjackRules.MinBet:N0}.", $"Bet at least ${BlackjackRules.MinBet:N0}.")); return; }
            if (amount > MoneyManager.Money) { Deny(T("Você não tem esse dinheiro.", "You don't have that much money.")); return; }
            lastWager = amount;
            Send(Move.Deal, amount);
        }

        private static void Send(Move move, int bet = 0)
        {
            if (waitingSince >= 0 && Time.unscaledTime - waitingSince < 2.5f) return; // clique duplo nao vira duas cartas
            waitingSince = Time.unscaledTime;
            AudioManager.PlayGlobalClip("Click", variation: true, .35f);
            Blackjack.Request(move, bet);
        }

        // ------------------------------------------------------------------ o que da para clicar agora

        private enum SpotKind { Chip, Bet, Shoe, Cards, Double }

        private sealed class Spot
        {
            public SpotKind Kind;
            public int Arg;
            public Vector3 Local;
            public float Radius;
            public string Label, Key, Pad;
            public Action Act;
            public GameObject[] Outline = new GameObject[0];
        }

        private static readonly List<Spot> spots = new List<Spot>();
        private static Spot hover;
        private static int focus;
        private static readonly List<(GameObject go, int layer)> outlined = new List<(GameObject, int)>();

        private static SeatState Mine => Table.Shown(Index);
        private static bool Waiting => waitingSince >= 0 && Time.unscaledTime - waitingSince < 2.5f;
        private static bool Busy => Table.Busy(Index) || Waiting;
        private static bool Playing => Mine.InPlay;

        private static string Pad => GameInfo.Input && GameInfo.Input.currentControlScheme != "Keyboard" ? "pad" : null;
        private static bool UsingPad => Pad != null;

        private static void BuildSpots()
        {
            spots.Clear();
            if (Busy) return;
            var L = Table.L;
            var s = Mine;
            if (!Playing)
            {
                for (int k = BlackjackRules.ChipValues.Length - 1; k >= 0; k--)
                {
                    int index = k;
                    int value = BlackjackRules.ChipValues[k];
                    var rack = Table.RackOf(Index);
                    var stack = rack ? rack.transform.Find("Pilha" + value) : null;
                    spots.Add(new Spot
                    {
                        Kind = SpotKind.Chip, Arg = k, Local = Table.RackSlot(Index, k), Radius = .026f,
                        Label = T($"Apostar ${value:N0}", $"Bet ${value:N0}"), Key = (5 - k).ToString(), Pad = "A",
                        Act = () => AddChip(index), Outline = stack ? new[] { stack.gameObject } : new GameObject[0],
                    });
                }
                if (localChips.Count > 0)
                    spots.Add(new Spot
                    {
                        Kind = SpotKind.Bet, Local = L.Bet[Index], Radius = .06f, Label = T("Tirar a última ficha", "Take back the last chip"),
                        Key = T("Botão dir. / Backspace", "Right click / Backspace"), Pad = "B", Act = RemoveChip, Outline = localChips.ToArray(),
                    });
                bool again = localChips.Count == 0 && lastWager >= BlackjackRules.MinBet && s.Over;
                if (Wager >= BlackjackRules.MinBet || again)
                    spots.Add(new Spot
                    {
                        Kind = SpotKind.Shoe, Local = L.ShoeMouth, Radius = .10f,
                        Label = again ? T($"De novo (${lastWager:N0})", $"Again (${lastWager:N0})") : T($"Dar as cartas (${Wager:N0})", $"Deal (${Wager:N0})"),
                        Key = T("Espaço", "Space"), Pad = "A", Act = again ? (Action)Again : Deal, Outline = Table.Peek ? new[] { Table.Peek } : new GameObject[0],
                    });
                return;
            }
            spots.Add(new Spot
            {
                Kind = SpotKind.Shoe, Local = L.ShoeMouth, Radius = .10f, Label = T("Pedir carta", "Hit"), Key = "H", Pad = "X",
                Act = () => Send(Move.Hit), Outline = Table.Peek ? new[] { Table.Peek } : new GameObject[0],
            });
            var cards = Table.PlayerCardObjects(Index).Where(c => c).ToArray();
            int n = Mathf.Max(1, s.Player.Length);
            var mid = (BlackjackTable.SlotLocal(L, Index, false, 0).pos + BlackjackTable.SlotLocal(L, Index, false, n - 1).pos) / 2f;
            spots.Add(new Spot
            {
                Kind = SpotKind.Cards, Local = mid, Radius = .085f + .012f * n, Label = T("Parar", "Stand"), Key = "S", Pad = "Y",
                Act = () => Send(Move.Stand), Outline = cards,
            });
            if (s.Player.Length == 2 && !s.Doubled)
                spots.Add(new Spot
                {
                    Kind = SpotKind.Double, Local = L.Double[Index], Radius = .05f,
                    Label = T($"Dobrar (+${s.Bet:N0}, uma carta só)", $"Double (+${s.Bet:N0}, one card only)"), Key = "D", Pad = "RB",
                    Act = () =>
                    {
                        if (MoneyManager.Money < s.Bet) Deny(T($"Para dobrar faltam ${s.Bet - MoneyManager.Money:N0}.", $"You need ${s.Bet - MoneyManager.Money:N0} more to double."));
                        else Send(Move.Double);
                    },
                    Outline = Table.BetChipObjects(Index).Where(c => c).ToArray(),
                });
        }

        /// <summary>A peca sob o cursor (ponto do feltro onde o raio da camera cai).</summary>
        private static Spot UnderMouse()
        {
            var p = Player.LocalPlayer;
            var cam = p && p.Camera ? p.Camera.Cam : null;
            var mouse = Mouse.current;
            if (!cam || mouse == null) return null;
            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            var tr = Table.transform;
            var plane = new Plane(tr.up, tr.TransformPoint(new Vector3(0, Table.L.Felt, 0)));
            if (!plane.Raycast(ray, out float d)) return null;
            var local = tr.InverseTransformPoint(ray.GetPoint(d));
            Spot best = null;
            float bd = float.MaxValue;
            foreach (var s in spots)
            {
                float dist = new Vector2(local.x - s.Local.x, local.z - s.Local.z).magnitude;
                if (dist <= s.Radius && dist / s.Radius < bd) { bd = dist / s.Radius; best = s; }
            }
            return best;
        }

        private static void SetHover(Spot s)
        {
            if (hover != null && s != null && hover.Kind == s.Kind && hover.Arg == s.Arg && hover.Outline.SequenceEqual(s.Outline)) { hover = s; return; }
            Unhover();
            hover = s;
            if (s == null) return;
            int layer = LayerMask.NameToLayer("OutlinedObject");
            if (layer < 0) return;
            foreach (var go in s.Outline)
                if (go)
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                    {
                        outlined.Add((r.gameObject, r.gameObject.layer));
                        r.gameObject.layer = layer;
                    }
            AudioManager.PlayGlobalClip("Click", variation: true, .12f);
        }

        private static void Unhover()
        {
            foreach (var (go, layer) in outlined) if (go) go.layer = layer;
            outlined.Clear();
            hover = null;
        }

        // ------------------------------------------------------------------ quadro a quadro

        internal static void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            camW = Mathf.MoveTowards(camW, Seated ? 1f : 0f, dt / EnterSeconds);
            if (camW <= 0f && camTable && !Seated)
            {
                camTable = null;
                Hands(Player.LocalPlayer, true);
            }
            if (!Seated) return;
            var p = Player.LocalPlayer;
            string why = !p || !p.Transform || !Table ? "sem jogador/mesa" : p.Dying.IsDead ? "morreu" : IslandManager.IsLoading ? "carregando ilha" :
                Vector3.Distance(p.Transform.position, Table.transform.position) > LeaveDistance ? "se afastou" : null;
            if (why != null) { Plugin.L.LogInfo("[21] levantou: " + why); Leave(); return; }
            try
            {
                BuildSpots();
                ReadInput();
                UpdateUi();
            }
            catch (Exception e) { Plugin.L.LogError("[21] mesa: " + e); }
        }

        private static float padRepeat;

        private static void ReadInput()
        {
            if (QaHold) return;
            if (ChatManager.IsTyping || PauseManager.IsPaused) { SetHover(null); return; }
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            bool fresh = Time.frameCount > sitFrame + 1;

            if (UsingPad)
            {
                // direcional: a peca mais perto na direcao apertada
                Vector2 dir = Vector2.zero;
                if (pad != null)
                {
                    var stick = pad.leftStick.ReadValue() + pad.dpad.ReadValue();
                    if (stick.magnitude > .6f && Time.unscaledTime >= padRepeat) { dir = stick.normalized; padRepeat = Time.unscaledTime + .22f; }
                    if (stick.magnitude < .3f) padRepeat = 0f;
                }
                if (spots.Count > 0)
                {
                    focus = Mathf.Clamp(focus, 0, spots.Count - 1);
                    if (hover == null) focus = Mathf.Max(0, spots.FindIndex(s => s.Kind == SpotKind.Shoe));
                    if (dir != Vector2.zero) focus = Neighbor(focus, dir);
                    SetHover(spots[focus]);
                }
                else SetHover(null);
                if (pad == null) return;
                if (pad.buttonSouth.wasPressedThisFrame && hover != null && fresh) hover.Act?.Invoke();
                if (pad.buttonEast.wasPressedThisFrame && !Playing) RemoveChip();
                if (Playing && pad.buttonWest.wasPressedThisFrame) Shortcut(SpotKind.Shoe);
                if (Playing && pad.buttonNorth.wasPressedThisFrame) Shortcut(SpotKind.Cards);
                if (Playing && pad.rightShoulder.wasPressedThisFrame) Shortcut(SpotKind.Double);
                if (pad.selectButton.wasPressedThisFrame) Leave();
                return;
            }

            SetHover(UnderMouse());
            if (mouse != null && fresh)
            {
                if (mouse.leftButton.wasPressedThisFrame && hover != null) hover.Act?.Invoke();
                if (mouse.rightButton.wasPressedThisFrame && !Playing) RemoveChip();
            }
            if (kb == null || !fresh) return;
            if (!Playing && !Busy)
            {
                Key[] digits = { Key.Digit5, Key.Digit4, Key.Digit3, Key.Digit2, Key.Digit1 };
                for (int k = 0; k < digits.Length; k++) if (kb[digits[k]].wasPressedThisFrame) AddChip(k);
                if (kb.backspaceKey.wasPressedThisFrame) RemoveChip();
                if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) Shortcut(SpotKind.Shoe);
            }
            if (Playing && kb.hKey.wasPressedThisFrame) Shortcut(SpotKind.Shoe);
            if (Playing && kb.sKey.wasPressedThisFrame) Shortcut(SpotKind.Cards);
            if (Playing && kb.dKey.wasPressedThisFrame) Shortcut(SpotKind.Double);
            if (kb.eKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame) Leave();
        }

        private static void Shortcut(SpotKind kind)
        {
            var s = spots.FirstOrDefault(x => x.Kind == kind);
            s?.Act?.Invoke();
        }

        private static int Neighbor(int from, Vector2 dir)
        {
            var cam = Player.LocalPlayer.Camera.Cam;
            Vector2 Screen(Spot s) => cam.WorldToScreenPoint(Table.transform.TransformPoint(s.Local));
            var a = Screen(spots[from]);
            int best = from;
            float bs = float.MaxValue;
            for (int i = 0; i < spots.Count; i++)
            {
                if (i == from) continue;
                var d = Screen(spots[i]) - a;
                float along = Vector2.Dot(d, dir);
                if (along <= 1f) continue;
                float score = d.magnitude * (1f + 2f * (1f - along / d.magnitude));
                if (score < bs) { bs = score; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ resultado

        /// <summary>A mesa chegou no resultado de uma mao (gesto do pirata): banner, jingle e a frase dele.</summary>
        internal static void OnResult(BlackjackTable table, int seat, Outcome result)
        {
            if (!Seated || table != Table || seat != Index) return;
            var s = Mine;
            long profit = s.Payout - s.Bet;
            string line;
            string jingle;
            switch (result)
            {
                case Outcome.Blackjack: line = $"<color=#FFD35A>{T("VINTE-E-UM!", "BLACKJACK!")} +${profit:N0}</color>"; jingle = "mesa21_blackjack"; break;
                case Outcome.Win: line = $"<color=#7CE08A>{T("Você ganhou", "You won")} ${profit:N0}</color>"; jingle = "mesa21_vitoria"; break;
                case Outcome.Push: line = T("Empate: a aposta voltou", "Push: your bet is back"); jingle = null; break;
                case Outcome.Bust: line = $"<color=#FF7A6B>{T("Passou de 21. Perdeu", "Over 21. You lost")} ${s.Bet:N0}</color>"; jingle = "mesa21_derrota"; break;
                default: line = $"<color=#FF7A6B>{T("O pirata venceu. Perdeu", "The pirate wins. You lost")} ${s.Bet:N0}</color>"; jingle = "mesa21_derrota"; break;
            }
            Banner(line);
            Quip(result);
            LastResult = result;
            if (jingle != null) ModSounds.PlayAt(jingle, Player.LocalPlayer.Camera.CamTransform.position, result == Outcome.Blackjack ? .7f : .6f, AudioDistance.Short);
        }

        /// <summary>Teste: ultimo resultado mostrado ao jogador sentado.</summary>
        internal static Outcome LastResult;

        private static void Quip(Outcome result)
        {
            string[] lines;
            switch (result)
            {
                case Outcome.Blackjack: lines = new[] { T("Pelas barbas do Kraken! De cara?!", "By the Kraken's beard! Right off the deal?!"), T("Vira essa manga aí, deixa eu ver...", "Roll up that sleeve, let me see...") }; break;
                case Outcome.Win: lines = new[] { T("Sorte de marinheiro de primeira viagem.", "Beginner's luck, sailor."), T("Leva, leva. O mar devolve pra mim.", "Take it. The sea always pays me back."), T("Hmpf. Mais uma?", "Hmph. One more?") }; break;
                case Outcome.Push: lines = new[] { T("Nem pra mim, nem pra você.", "Neither yours nor mine."), T("Empate não enche baú.", "A tie fills no chest.") }; break;
                case Outcome.Bust: lines = new[] { T("Olho grande afunda navio!", "Greed sinks ships!"), T("Uma carta a mais, um dobrão a menos.", "One card too many, one doubloon less.") }; break;
                default: lines = new[] { T("A casa agradece, marujo.", "The house thanks you, sailor."), T("Meu baú ficou mais pesado, hehe.", "My chest just got heavier, heh."), T("Um olho só e enxergo melhor que você.", "One eye and I still see better than you.") }; break;
            }
            Say(lines[UnityEngine.Random.Range(0, lines.Length)]);
        }

        // ------------------------------------------------------------------ tela

        private static Canvas canvas;
        private static TextMeshProUGUI info, hints, tip, mine, his, banner, quip, status;
        private static RectTransform tipBox, quipBox, statusBox, mineBox, hisBox;
        private static float bannerUntil, quipUntil, statusUntil;

        private static void BuildUi()
        {
            DestroyUi();
            if (!GameUi.Ready) return;
            canvas = GameUi.MakeCanvas("ArqMesa21Tela", 4);
            var root = canvas.transform;
            // canto de cima a direita: o da esquerda e do HUD do jogo (nome do lugar)
            info = Text(root, 26, new Vector2(1, 1), new Vector2(-40, -36), TextAlignmentOptions.TopLeft, 520, Panel(root, new Vector2(1, 1), new Vector2(-24, -22), new Vector2(430, 150)));
            var hintBox = Panel(root, new Vector2(.5f, 0), new Vector2(0, 26), new Vector2(1500, 64));
            hints = Text(hintBox, 24, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 1460);
            statusBox = Panel(root, new Vector2(.5f, 0), new Vector2(0, 104), new Vector2(900, 52));
            status = Text(statusBox, 24, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 880);
            statusBox.gameObject.SetActive(false);
            tipBox = Panel(root, new Vector2(.5f, .5f), Vector2.zero, new Vector2(380, 70));
            tip = Text(tipBox, 25, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 370);
            tipBox.gameObject.SetActive(false);
            quipBox = Panel(root, new Vector2(.5f, 1), new Vector2(0, -40), new Vector2(760, 70));
            quip = Text(quipBox, 26, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 740);
            quipBox.gameObject.SetActive(false);
            mineBox = Panel(root, new Vector2(.5f, .5f), Vector2.zero, new Vector2(170, 96));
            mine = Text(root, 26, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 160, mineBox);
            hisBox = Panel(root, new Vector2(.5f, .5f), Vector2.zero, new Vector2(170, 96));
            his = Text(root, 26, new Vector2(.5f, .5f), Vector2.zero, TextAlignmentOptions.Center, 160, hisBox);
            banner = GameUi.Title(root, "", 64);
            banner.raycastTarget = false;
            banner.enableWordWrapping = false;
            banner.rectTransform.anchorMin = banner.rectTransform.anchorMax = banner.rectTransform.pivot = new Vector2(.5f, .5f);
            banner.rectTransform.anchoredPosition = new Vector2(0, 40);
            banner.rectTransform.sizeDelta = new Vector2(1400, 120);
            banner.gameObject.SetActive(false);
        }

        private static RectTransform Panel(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var r = GameUi.Panel(parent);
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            foreach (var g in r.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            return r;
        }

        private static TextMeshProUGUI Text(Transform parent, float size, Vector2 anchor, Vector2 pos, TextAlignmentOptions align, float width, RectTransform box = null)
        {
            var t = GameUi.Body(box ? (Transform)box : parent, "", size);
            t.raycastTarget = false;
            t.alignment = align;
            t.enableWordWrapping = false;
            var r = t.rectTransform;
            if (box) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = box.sizeDelta - new Vector2(24, 12); }
            else { r.anchorMin = r.anchorMax = r.pivot = anchor; r.anchoredPosition = pos; r.sizeDelta = new Vector2(width, 60); }
            return t;
        }

        private static void DestroyUi()
        {
            if (canvas) Object.Destroy(canvas.gameObject);
            canvas = null;
        }

        private static void Banner(string text)
        {
            if (!banner) return;
            banner.text = text;
            banner.gameObject.SetActive(true);
            bannerUntil = Time.unscaledTime + 3.5f;
        }

        private static void ClearBanner()
        {
            bannerUntil = 0;
            if (banner) banner.gameObject.SetActive(false);
        }

        private static void Say(string text)
        {
            if (!quip) return;
            quip.text = "“" + text + "”";
            quipBox.gameObject.SetActive(true);
            quipUntil = Time.unscaledTime + 4f;
        }

        /// <summary>Recusa: no chat (fora da mesa) ou na linha de aviso (sentado).</summary>
        private static void Deny(string text, bool chat = false)
        {
            AudioManager.PlayGlobalClip("Error", variation: true, .3f);
            if (chat || !status) { ChatManager.ChatMessage(text); return; }
            status.text = $"<color=#FF8A7A>{text}</color>";
            statusBox.gameObject.SetActive(true);
            statusUntil = Time.unscaledTime + 2.8f;
        }

        private static Vector2 CanvasPoint(Vector3 world)
        {
            var cam = Player.LocalPlayer.Camera.Cam;
            var sp = cam.WorldToScreenPoint(world);
            float k = 1080f / Mathf.Max(1, Screen.height);
            return new Vector2((sp.x - Screen.width / 2f) * k, (sp.y - Screen.height / 2f) * k);
        }

        private static void UpdateUi()
        {
            if (!canvas) { BuildUi(); if (!canvas) return; }
            var s = Mine;
            var L = Table.L;
            var tr = Table.transform;
            string bet = Playing || s.Over ? $"${s.Bet:N0}{(s.Doubled ? T(" (dobrada)", " (doubled)") : "")}" : $"${Wager:N0}";
            info.text = $"<size=30><color=#FFD35A>{T("Mesa de 21", "Blackjack")}</color></size>\n{T("Bolso", "Pocket")}: ${MoneyManager.Money:N0}\n{T("Aposta", "Bet")}: {bet}";

            // totais em cima das maos
            int pc = Table.PlayerCardsOnTable(Index), dc = Table.DealerCardsOnTable(Index);
            var shownMine = s.Player.Take(pc).Where(c => c >= 0).ToList();
            mineBox.gameObject.SetActive(shownMine.Count > 0);
            if (shownMine.Count > 0)
            {
                var (p0, _) = BlackjackTable.SlotLocal(L, Index, false, 0);
                // ao lado das cartas (embaixo fica o ficheiro)
                var left = Quaternion.Euler(0, L.CardRot[Index], 0) * Vector3.left;
                mineBox.anchoredPosition = CanvasPoint(tr.TransformPoint(p0 + left * .16f));
                mine.text = $"{T("Você", "You")}\n<size=40><color=#FFD35A>{BlackjackRules.Label(shownMine)}</color></size>";
            }
            var dealer = Table.DealerCardObjects(Index);
            var shownHis = new List<int>();
            bool hidden = false;
            for (int k = 0; k < dc && k < s.Dealer.Length; k++)
            {
                var go = k < dealer.Count ? dealer[k] : null;
                bool faceUp = go && Vector3.Dot(go.transform.up, tr.up) > 0;
                if (faceUp && s.Dealer[k] >= 0) shownHis.Add(s.Dealer[k]); else hidden = true;
            }
            hisBox.gameObject.SetActive(dc > 0);
            if (dc > 0)
            {
                var (d0, _) = BlackjackTable.SlotLocal(L, Index, true, 0);
                var leftD = Quaternion.Euler(0, L.DealerRot[Index], 0) * Vector3.left;
                hisBox.anchoredPosition = CanvasPoint(tr.TransformPoint(d0 + leftD * .16f));
                his.text = $"{T("Pirata", "Pirate")}\n<size=40><color=#FFD35A>{(shownHis.Count > 0 ? BlackjackRules.Total(shownHis).ToString() : "?")}{(hidden ? " + ?" : "")}</color></size>";
            }

            // dica da peca sob o cursor
            tipBox.gameObject.SetActive(hover != null);
            if (hover != null)
            {
                tip.text = $"{hover.Label}  <color=#FFD35A>[{(UsingPad ? hover.Pad : hover.Key)}]</color>";
                tipBox.sizeDelta = new Vector2(Mathf.Max(220, tip.preferredWidth + 40), 64);
                tip.rectTransform.sizeDelta = tipBox.sizeDelta - new Vector2(20, 8);
                // acima da peca, fora dela (o raio dela na tela)
                var at = CanvasPoint(tr.TransformPoint(hover.Local));
                float rad = Mathf.Abs(CanvasPoint(tr.TransformPoint(hover.Local + Vector3.forward * hover.Radius)).y - at.y);
                tipBox.anchoredPosition = at + new Vector2(0, rad + 46);
            }

            // barra de teclas
            hints.text = Hints();
            banner.gameObject.SetActive(Time.unscaledTime < bannerUntil);
            quipBox.gameObject.SetActive(Time.unscaledTime < quipUntil);
            statusBox.gameObject.SetActive(Time.unscaledTime < statusUntil);
        }

        private static string K(string kb, string pad) => $"<color=#FFD35A>[{(UsingPad ? pad : kb)}]</color>";

        private static string Hints()
        {
            string leave = $"{K("Esc", "Select")} {T("levantar", "stand up")}";
            if (Busy) return $"{T("O pirata está na vez...", "The pirate is dealing...")}   {leave}";
            var s = Mine;
            if (Playing)
                return $"{K("H", "X")} {T("pedir (sapato)", "hit (shoe)")}   {K("S", "Y")} {T("parar (suas cartas)", "stand (your cards)")}" +
                       (s.Player.Length == 2 && !s.Doubled ? $"   {K("D", "RB")} {T("dobrar (x2)", "double (x2)")}" : "") + $"   {leave}";
            string chips = UsingPad ? $"{K("", "A")} {T("pôr a ficha escolhida", "place the chosen chip")}   {K("", "B")} {T("tirar", "remove")}"
                : $"{K("Clique / 1-5", "")} {T("pôr ficha", "place chip")}   {K(T("Botão dir.", "Right click"), "")} {T("tirar", "remove")}";
            string deal = Wager >= BlackjackRules.MinBet ? $"   {K(T("Espaço", "Space"), "A")} {T("dar as cartas (sapato)", "deal (shoe)")}"
                : lastWager >= BlackjackRules.MinBet && s.Over ? $"   {K(T("Espaço", "Space"), "A")} {T($"de novo (${lastWager:N0})", $"again (${lastWager:N0})")}" : "";
            return chips + deal + "   " + leave;
        }

        // ------------------------------------------------------------------ camera e maos

        private static readonly List<Renderer> hiddenHands = new List<Renderer>();

        /// <summary>Na vista de cima a mao/arma presa na camera some (volta ao levantar).</summary>
        private static void Hands(Player p, bool visible)
        {
            if (visible)
            {
                foreach (var r in hiddenHands) if (r) r.enabled = true;
                hiddenHands.Clear();
                return;
            }
            if (!p || !p.Camera) return;
            foreach (var r in p.Camera.CamTransform.GetComponentsInChildren<Renderer>(false))
                if (r.enabled) { r.enabled = false; hiddenHands.Add(r); }
            if (p.Hands)
                foreach (var n in new[] { "_handModelRight", "_handModelLeft" })
                {
                    var r = R.Get<Renderer>(typeof(PlayerHands), p.Hands, n);
                    if (r && r.enabled) { r.enabled = false; hiddenHands.Add(r); }
                }
        }

        /// <summary>A pose da camera de cima: reto para baixo, o pirata no alto da tela, a mesa inteira no quadro.</summary>
        internal static (Vector3 pos, Quaternion rot) TopDown(BlackjackTable table, Camera cam)
        {
            var tr = table.transform;
            var center = tr.TransformPoint(table.L.Camera);
            float vt = Mathf.Tan(CamFov * .5f * Mathf.Deg2Rad);
            float aspect = cam ? Mathf.Max(.5f, cam.aspect) : 16f / 9f;
            // a mesa tem ~2,1 m x 1,15 m; com folga para as maos do pirata no alto e o ficheiro embaixo
            float h = Mathf.Max(1.10f / (vt * aspect), .60f / vt);
            return (center + tr.up * h, Quaternion.LookRotation(-tr.up, -tr.forward));
        }

        internal static float CameraWeight => camW;

        [HarmonyPatch(typeof(PlayerCamera), "SetCamPosRot")]
        private static class CameraPatch
        {
            private static void Postfix(PlayerCamera __instance)
            {
                if (camW <= 0f || !camTable || !Player.LocalPlayer || __instance != Player.LocalPlayer.Camera) return;
                try
                {
                    var t = __instance.CamTransform;
                    var (pos, rot) = TopDown(camTable, __instance.Cam);
                    float k = Mathf.SmoothStep(0f, 1f, camW);
                    t.position = Vector3.Lerp(t.position, pos, k);
                    t.rotation = Quaternion.Slerp(t.rotation, rot, k);
                }
                catch (Exception e) { Plugin.L.LogWarning("[21] camera: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(PlayerCamera), "SetFov")]
        private static class FovPatch
        {
            private static void Postfix(PlayerCamera __instance)
            {
                if (camW <= 0f || !Player.LocalPlayer || __instance != Player.LocalPlayer.Camera) return;
                var cam = __instance.Cam;
                if (cam) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, CamFov, Mathf.SmoothStep(0f, 1f, camW));
            }
        }

        // Sentado: o jogador fica parado como no menu (nao anda, nao mira, nao atira, nao pega).
        [HarmonyPatch(typeof(Player), nameof(Player.BlockInputs), MethodType.Getter)]
        private static class Block
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (!__result && Seated && __instance == Player.LocalPlayer) __result = true;
            }
        }

        // Esc levanta da mesa em vez de abrir a pausa.
        [HarmonyPatch(typeof(PauseManager), "PauseInput")]
        private static class Escape
        {
            private static bool Prefix()
            {
                if (!Seated) return true;
                Leave();
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerThinking), "ThinkingInput")]
        private static class Journal
        {
            private static bool Prefix() => !Seated;
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ToggleMouse))]
        private static class MouseLock
        {
            private static void Prefix(ref bool unlock)
            {
                if (Seated) unlock = true;
            }
        }

        // ------------------------------------------------------------------ teste (DevBridge)

        internal static string HoverLabel => hover?.Label ?? "";
        internal static int SpotCount => spots.Count;
        internal static string HintText => hints ? hints.text : "";
        internal static string InfoText => info ? info.text : "";
        internal static string MineText => mineBox && mineBox.gameObject.activeSelf ? mine.text : "";
        internal static string HisText => hisBox && hisBox.gameObject.activeSelf ? his.text : "";
        internal static string BannerText => banner && banner.gameObject.activeSelf ? banner.text : "";
        internal static bool IsBusy => Seated && Busy;
        internal static int LocalWager => Wager;

        /// <summary>Teste: clica numa peca pelo tipo ("chip:N", "bet", "shoe", "cards", "double"), como o mouse faria.</summary>
        internal static bool Click(string what)
        {
            if (!Seated) return false;
            BuildSpots();
            var parts = what.Split(':');
            if (!Enum.TryParse<SpotKind>(parts[0], true, out var kind))
                kind = parts[0] == "ficha" ? SpotKind.Chip : parts[0] == "aposta" ? SpotKind.Bet : parts[0] == "sapato" ? SpotKind.Shoe : parts[0] == "cartas" ? SpotKind.Cards : SpotKind.Double;
            int arg = parts.Length > 1 ? int.Parse(parts[1]) : -1;
            var s = spots.FirstOrDefault(x => x.Kind == kind && (arg < 0 || x.Arg == arg));
            if (s == null) return false;
            SetHover(s);
            s.Act?.Invoke();
            return true;
        }

        /// <summary>Teste: o ponto da tela de uma peca (para conferir a dica e o contorno).</summary>
        internal static bool HoverAt(string what)
        {
            if (!Seated) return false;
            BuildSpots();
            var s = spots.FirstOrDefault(x => x.Kind.ToString().Equals(what, StringComparison.OrdinalIgnoreCase));
            SetHover(s);
            UpdateUi();
            return s != null;
        }

        internal static int OutlinedCount => outlined.Count;

        /// <summary>Teste: segura a peca escolhida pelo teste (o mouse de verdade nao mexe).</summary>
        internal static bool QaHold;
    }
}
