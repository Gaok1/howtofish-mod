using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet.Transporting;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Lado do cliente da arena: o que o servidor mandou, o ringue no mundo, o painel na tela e o menu.</summary>
    internal static partial class Arena
    {
        internal const int ArenaService = 101;

        /// <summary>Último estado da arena recebido do servidor.</summary>
        internal static class Seen
        {
            public static Phase Phase;
            public static Vector3 Center, Origin;
            public static int Serial;
            public static bool Solo, Stands;
            public static float Radius, EndsAt, Reach;
            public static int Fee, Pot, Creator = -1;
            public static int[] Fighters = new int[0];
            public static bool[] Alive = new bool[0];

            public static bool IsIn(int client) => Array.IndexOf(Fighters, client) >= 0;

            public static bool IsAlive(int client)
            {
                for (int i = 0; i < Fighters.Length; i++)
                    if (Fighters[i] == client) return Alive[i];
                return false;
            }

            public static int AliveCount => Alive.Count(a => a);
        }

        private static int wantFee = 1000;
        private static string menuStatus, menuKey;
        private static bool menuStatusError;

        private static int Me => Player.LocalPlayer ? Player.LocalPlayer.Owner.ClientId : -1;

        private static string Name(int client)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner.ClientId == client);
            return p ? PersonalWallet.NameOf(p) : "#" + client;
        }

        private static string Clock()
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(Seen.EndsAt - Time.time));
            return $"{s / 60}:{s % 60:00}";
        }

        private static void ReceiveState(State s, Channel channel)
        {
            bool transition=Seen.Phase!=(Phase)s.Phase || Seen.Stands!=s.Stands;
            Seen.Phase = (Phase)s.Phase;
            Seen.Center = s.Center;
            Seen.Origin=s.Origin; Seen.Serial=s.Serial; Seen.Solo=s.Solo; Seen.Stands=s.Stands;
            Seen.Radius = s.Radius; Seen.Reach = s.Reach;
            Seen.Fee = s.Fee;
            Seen.Pot = s.Pot;
            Seen.Creator = s.Creator;
            Seen.Fighters = s.Fighters ?? new int[0];
            Seen.Alive = s.Alive ?? new bool[0];
            Seen.EndsAt = Time.time + s.TimeLeft;
            if (StallMenu.IsOpen && StallMenu.Service == ArenaService)
            {
                if (transition && (Inside(Seen.Phase) || Seen.Phase==Phase.None)) { StallMenu.Close(); return; }
                if (Key() != menuKey) ShowMenu();
                else StallMenu.Refresh();
            }
        }

        private static void ReceiveNotice(Notice n, Channel channel)
        {
            if (n.Error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            if (n.Big)
            {
                Big(n.Text, n.Text.Length <= 6 ? 1.1f : 4f);
                if (n.Text.Length <= 2) AudioManager.PlayGlobalClip("Click", false, 0.8f);
                else if (n.Text.Length <= 6) AudioManager.PlayGlobalClip("Hitmarker", false, 1f);
                else AudioManager.PlayGlobalClip("Win", false, 0.8f);
                if (n.Text.Length > 6) ChatManager.ChatMessage(n.Text);
                return;
            }
            if (!n.Menu && n.Error) { outWarnedAt = Time.time; return; } // aviso de "volte para a arena": vai para o painel
            if (n.Menu && StallMenu.IsOpen && StallMenu.Service == ArenaService)
            {
                menuStatus = n.Text;
                menuStatusError = n.Error;
                StallMenu.SetStatus(n.Text, n.Error);
                return;
            }
            ChatManager.ChatMessage(n.Text);
        }

        [HarmonyPatch(typeof(Server), nameof(Server.OnStopClient))]
        private static class ClearOnLeave
        {
            private static void Prefix()
            {
                Seen.Phase = Phase.None;
                failed=-1;
                Seen.Fighters = new int[0];
                Seen.Alive = new bool[0];
                ClearRing(); ClearSombra(); ResetFlash(); ClearSpell();
            }
        }

        // ------------------------------------------------------------------ menu (pausa → Arena)

        private static IList<(Func<string>, Action)> Row(params (Func<string>, Action)[] buttons) => buttons;

        private static string Key()
        {
            int me = Me;
            return $"{Seen.Phase}|{Seen.IsIn(me)}|{Seen.IsAlive(me)}|{Seen.Creator == me}|{Seen.Fighters.Length >= 2}";
        }

        internal static void OpenMenu()
        {
            PauseManager.TogglePause(false);
            menuStatus = null;
            ShowMenu();
        }

        private static void Fee(int delta)
        {
            wantFee = Mathf.Clamp(wantFee + delta, 0, MaxFee);
            StallMenu.Refresh();
        }

        private static void Ask(Act act, int value = 0)
        {
            menuStatus = null;
            StallMenu.SetStatus(T("Um momento...", "One moment..."), false);
            Send(act, value);
        }

        private static void ShowMenu()
        {
            if (!Player.LocalPlayer) return;
            int me = Me;
            bool host = Server.Instance && Server.Instance.IsServerInitialized;
            var rows = new List<IList<(Func<string>, Action)>>();
            Func<string> body;
            switch (Seen.Phase)
            {
                case Phase.None:
                    body = () => T("Maré Invertida • A sala inteira entra. Só os lutadores pagam. O último vivo leva o pote.",
                                   "Inverted Tide • Everyone enters. Only fighters pay. Last one standing wins the pot.") +
                                 $"\n<size=40>{T("Entrada", "Entry")}: ${wantFee:N0}</size>" +
                                 $"\n<size=24>{T("Seu bolso", "Your wallet")}: ${MoneyManager.Money:N0}</size>";
                    rows.Add(Row((() => "−1.000", () => Fee(-1000)), (() => "+1.000", () => Fee(1000)),
                        (() => "+10.000", () => Fee(10000)), (() => T("Grátis", "Free"), () => { wantFee = 0; StallMenu.Refresh(); })));
                    rows.Add(Row((() => wantFee > 0 ? T($"Abrir fila • entrada ${wantFee:N0}", $"Create lobby • entry ${wantFee:N0}")
                                                     : T("Abrir fila • sem entrada", "Create lobby • free"), () => Ask(Act.Create, wantFee))));
                    if (PlayerManager.Players.Count == 1)
                        rows.Add(Row((() => T("Ver expansão", "Preview domain"), () => Ask(Act.Preview))));
                    break;
                case Phase.Lobby:
                    body = () => T($"Arena de <b>{Name(Seen.Creator)}</b> • entrada ${Seen.Fee:N0}", $"<b>{Name(Seen.Creator)}</b>'s arena • entry ${Seen.Fee:N0}") +
                                 $"\n<size=40>{T("Pote", "Pot")} ${Seen.Pot:N0}</size>" +
                                 $"\n<size=24>{T("Lutadores", "Fighters")} ({Seen.Fighters.Length}/{MaxFighters}): {string.Join(", ", Seen.Fighters.Select(Name))}</size>";
                    if (!Seen.IsIn(me))
                        rows.Add(Row((() => T($"Entrar na luta • ${Seen.Fee:N0}", $"Join the fight • ${Seen.Fee:N0}"), () => Ask(Act.Join))));
                    if (Seen.Creator == me)
                    {
                        rows.Add(Row((() => Seen.Fighters.Length >= 2 ? T("Começar a luta", "Start the fight") : T("Esperando outro lutador", "Waiting for a fighter"),
                            () => Ask(Act.Start))));
                        rows.Add(Row((() => T("Desmontar (devolve as entradas)", "Take down (refund all)"), () => Ask(Act.Cancel))));
                    }
                    else if (Seen.IsIn(me))
                        rows.Add(Row((() => T($"Sair da fila • devolve ${Seen.Fee:N0}", $"Leave queue • refund ${Seen.Fee:N0}"), () => Ask(Act.Leave))));
                    else if (host)
                        rows.Add(Row((() => T("Desmontar (anfitrião)", "Take down (host)"), () => Ask(Act.Cancel))));
                    break;
                case Phase.Preview:
                    body = () => T("Maré Invertida • Prévia gratuita","Inverted Tide • Free preview");
                    rows.Add(Row((() => Seen.Stands ? T("Voltar ao convés","Go to deck") : T("Ir à plateia","Go to stands"), () => Ask(Act.Switch))));
                    rows.Add(Row((() => T("Desfazer domínio","Close domain"), () => Ask(Act.Cancel))));
                    break;
                default:
                    body = () => (Seen.Phase == Phase.Countdown ? T("A luta vai começar!", "The fight is about to start!") : T("Luta em andamento", "Fight in progress")) +
                                 $"\n<size=40>{T("Pote", "Pot")} ${Seen.Pot:N0}</size>" +
                                 $"\n<size=24>{T("Vivos", "Alive")}: {string.Join(", ", Seen.Fighters.Where((f, i) => Seen.Alive[i]).Select(Name))} • {Clock()}</size>";
                    if (Seen.Phase==Phase.Fight && Seen.IsAlive(me)) rows.Add(Row((() => T("Desistir", "Give up"), () => Ask(Act.Leave))));
                    if (host || Seen.Creator == me)
                        rows.Add(Row((() => T("Encerrar e devolver as entradas", "End and refund everyone"), () => Ask(Act.Cancel))));
                    break;
            }
            rows.Add(Row((() => T("Sair", "Close"), StallMenu.Close)));
            StallMenu.Show(null, ArenaService, "Arena", body, rows);
            if (menuStatus != null) StallMenu.SetStatus(menuStatus, menuStatusError);
            menuKey = Key();
        }

        // ------------------------------------------------------------------ painel na tela

        private static RectTransform hudBox;
        private static TextMeshProUGUI hudText, bigText, warnText;
        private static float bigUntil, outWarnedAt = -10, outSince = -1;

        internal static void Big(string text, float seconds)
        {
            if (!EnsureHud()) return;
            bigText.text = text;
            bigText.gameObject.SetActive(true);
            bigUntil = Time.time + seconds;
            LeanTween.cancel(bigText.gameObject);
            bigText.transform.localScale = Vector3.one * 1.6f;
            LeanTween.scale(bigText.gameObject, Vector3.one, .3f).setEase(LeanTweenType.easeOutBack);
        }

        private static bool EnsureHud()
        {
            if (hudBox) return true;
            if (!GameUi.Ready) return false;
            var canvas = GameUi.MakeCanvas("ArqArenaHud", -1);
            hudBox = GameUi.Panel(canvas.transform);
            hudBox.anchorMin = hudBox.anchorMax = hudBox.pivot = new Vector2(.5f, 1f);
            hudBox.anchoredPosition = new Vector2(0, -24);
            hudText = GameUi.Body(hudBox, "", 26);
            bigText = GameUi.Title(canvas.transform, "", 130);
            bigText.rectTransform.anchorMin = bigText.rectTransform.anchorMax = new Vector2(.5f, .62f);
            bigText.rectTransform.sizeDelta = new Vector2(1600, 200);
            bigText.enableWordWrapping = true;
            bigText.gameObject.SetActive(false);
            warnText = GameUi.Title(canvas.transform, "", 64);
            warnText.rectTransform.anchorMin = warnText.rectTransform.anchorMax = new Vector2(.5f, .78f);
            warnText.rectTransform.sizeDelta = new Vector2(1400, 120);
            warnText.color = GameInfo.RedColor;
            warnText.gameObject.SetActive(false);
            return true;
        }

        private static void Hud()
        {
            var p = Player.LocalPlayer;
            bool show = Seen.Phase != Phase.None && p && !IslandManager.IsLoading && !PauseManager.IsPaused;
            if (!show && !hudBox) return;
            if (!EnsureHud()) return;
            if (bigText.gameObject.activeSelf && Time.time > bigUntil) bigText.gameObject.SetActive(false);
            if (bigText.gameObject.activeSelf)
            {
                float fade = Mathf.Clamp01((bigUntil - Time.time) / .35f);
                bigText.alpha = fade;
            }
            hudBox.gameObject.SetActive(show);
            int me = Me;
            bool fighting = Seen.Phase == Phase.Fight && Seen.IsAlive(me) && p;
            bool outside = false;
            if (fighting)
            {
                var d = p.Transform.position - Seen.Center;
                d.y = 0;
                outside = d.magnitude > Seen.Radius + .75f;
            }
            if (outside && outSince < 0) outSince = Time.time;
            if (!outside) outSince = -1;
            warnText.gameObject.SetActive(outside && show);
            if (outside)
                warnText.text = T($"Volte para a arena! {Mathf.Max(0, Mathf.CeilToInt(OutGrace - (Time.time - outSince)))}",
                                  $"Get back in the arena! {Mathf.Max(0, Mathf.CeilToInt(OutGrace - (Time.time - outSince)))}");
            if (!show) return;

            string text;
            switch (Seen.Phase)
            {
                case Phase.Lobby:
                    text = T($"ARENA • {Seen.Fighters.Length} na fila • pote ${Seen.Pot:N0}", $"ARENA • {Seen.Fighters.Length} queued • pot ${Seen.Pot:N0}") +
                           (Seen.IsIn(me) ? T(" • esperando começar", " • waiting to start") : T(" • pausa → Arena para entrar", " • pause → Arena to join"));
                    break;
                case Phase.Opening:
                case Phase.Closing:
                case Phase.Preparing:
                    text = T("MARÉ INVERTIDA", "INVERTED TIDE"); break;
                case Phase.Preview:
                    text = T("PRÉVIA  •  Pausa → Arena para trocar de lugar ou sair", "PREVIEW  •  Pause → Arena to switch or exit"); break;
                case Phase.Countdown:
                    text = T($"ARENA • começa em {Clock()} • pote ${Seen.Pot:N0}", $"ARENA • starts in {Clock()} • pot ${Seen.Pot:N0}");
                    break;
                default:
                    text = T($"ARENA • {Seen.AliveCount} vivos • {Clock()} • pote ${Seen.Pot:N0}", $"ARENA • {Seen.AliveCount} alive • {Clock()} • pot ${Seen.Pot:N0}");
                    break;
            }
            if (InPlay(Seen.Phase) && !Seen.Solo && !Seen.IsAlive(me)) text=T("PLATEIA • ","STANDS • ")+text;
            if (hudText.text == text) return;
            hudText.text = text;
            var size = hudText.GetPreferredValues(text);
            hudText.rectTransform.sizeDelta = size;
            hudBox.sizeDelta = size + new Vector2(34, 16);
        }

    }
}
