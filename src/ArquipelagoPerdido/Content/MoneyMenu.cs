using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Botões "Transferir dinheiro" e "Arena" no menu de pausa, e o menu de transferência: escolhe o amigo, monta o
    /// valor com botões e envia pelo mesmo pedido do /pagar (o servidor confere saldo e destinatário).
    /// </summary>
    internal static class MoneyMenu
    {
        internal const int TransferService = 100;
        private static int target = -1;
        private static string targetName = "";
        private static int amount;
        private static Currency currency = Currency.Dollar;
        private static float sentAt = -10;

        private static string T(string pt, string en) => ModText.Pick(pt, en);
        private static string Money(int value, Currency c) => (c == Currency.Euro ? "€" : "$") + value.ToString("N0");
        private static int Have => currency == Currency.Euro ? MoneyManager.Euro : MoneyManager.Money;

        // ------------------------------------------------------------------ botões da pausa

        [HarmonyPatch(typeof(PauseManager), "OnPause")]
        private static class PauseButtons
        {
            private static void Postfix()
            {
                try { Ensure(); }
                catch (Exception e) { Plugin.L.LogWarning("[pausa] botões do mod: " + e); }
            }
        }

        private static GameObject transferButton, arenaButton, column;

        private static void Ensure()
        {
            if (!PauseManager.IsPaused) return;
            bool inGame = Server.Instance && Player.LocalPlayer && !MainMenuManager.IsInMenu;
            if (!transferButton || !arenaButton)
            {
                if (!inGame || !GameUi.Ready) return;
                var pause = R.GetStatic<PauseManager>(typeof(PauseManager), "_instance");
                var main = pause ? R.Get<GameObject>(typeof(PauseManager), pause, "_mainScreen") : null;
                var back = main ? main.transform.Find("ReturnButton") : null;
                if (!back) { Plugin.L.LogWarning("[pausa] sem ReturnButton no menu de pausa"); return; }
                var parent = back.parent;
                if (parent.GetComponent<LayoutGroup>())
                {
                    // a tela principal empilha os botões sozinha: entram logo depois do "Voltar"
                    transferButton = GameUi.MakeButton(parent, T("Transferir dinheiro", "Send money"), OpenTransfer).gameObject;
                    arenaButton = GameUi.MakeButton(parent, T("Arena", "Arena"), Arena.OpenMenu).gameObject;
                    int at = back.GetSiblingIndex() + 1;
                    transferButton.transform.SetSiblingIndex(at);
                    arenaButton.transform.SetSiblingIndex(at + 1);
                    Plugin.L.LogInfo("[pausa] botões do mod no layout da pausa");
                }
                else
                {
                    // botões soltos: uma coluna própria, alinhada com o "Voltar", à esquerda dele
                    var back2 = (RectTransform)back;
                    var rect = new GameObject("ArqBotoesPausa", typeof(RectTransform)).GetComponent<RectTransform>();
                    rect.SetParent(parent, false);
                    rect.anchorMin = back2.anchorMin;
                    rect.anchorMax = back2.anchorMax;
                    rect.pivot = new Vector2(.5f, 1f);
                    rect.sizeDelta = new Vector2(back2.rect.width, back2.rect.height * 2 + 16);
                    rect.anchoredPosition = back2.anchoredPosition - new Vector2(0, back2.rect.height * (1 - back2.pivot.y) + 16);
                    var v = rect.gameObject.AddComponent<VerticalLayoutGroup>();
                    v.spacing = 16;
                    v.childControlWidth = v.childControlHeight = true;
                    v.childForceExpandWidth = v.childForceExpandHeight = true;
                    column = rect.gameObject;
                    transferButton = GameUi.MakeButton(rect, T("Transferir dinheiro", "Send money"), OpenTransfer).gameObject;
                    arenaButton = GameUi.MakeButton(rect, T("Arena", "Arena"), Arena.OpenMenu).gameObject;
                    Plugin.L.LogInfo($"[pausa] botões do mod numa coluna própria em {rect.anchoredPosition}");
                }
                foreach (Transform child in parent)
                    Plugin.L.LogInfo($"[pausa]   {child.name} ativo={child.gameObject.activeSelf} pos={((RectTransform)child).anchoredPosition} tam={((RectTransform)child).rect.size}");
            }
            transferButton.SetActive(inGame);
            arenaButton.SetActive(inGame);
            if (column) column.SetActive(inGame);
        }

        private static void Leave(Action open)
        {
            PauseManager.TogglePause(false);
            open();
        }

        // ------------------------------------------------------------------ transferência

        internal static void OpenTransfer() => Leave(() => { target = -1; amount = 0; Pick(); });

        private static List<Player> Others() =>
            PlayerManager.OtherPlayers.Where(p => p && p.Owner.IsActive).OrderBy(p => p.Owner.ClientId).ToList();

        private static IList<(Func<string>, Action)> Row(params (Func<string>, Action)[] buttons) => buttons;

        private static void Pick()
        {
            var others = Others();
            var rows = new List<IList<(Func<string>, Action)>>();
            foreach (var other in others)
            {
                int id = other.Owner.ClientId;
                string name = PersonalWallet.NameOf(other);
                rows.Add(Row((() => name, () => { target = id; targetName = name; amount = 0; Amount(); })));
            }
            rows.Add(Row((() => T("Sair", "Close"), StallMenu.Close)));
            StallMenu.Show(null, TransferService, T("Transferir dinheiro", "Send money"), () =>
                (others.Count == 0
                    ? T("Nenhum amigo conectado agora.", "No friends connected right now.")
                    : T("Para quem vai o dinheiro?", "Who gets the money?")) +
                $"\n<size=24>{T("Seu bolso", "Your wallet")}: ${MoneyManager.Money:N0} · €{MoneyManager.Euro:N0}</size>", rows);
        }

        private static void Add(int value)
        {
            long next = (long)amount + value;
            amount = (int)Math.Max(0, Math.Min(next, Have));
            if (value > 0 && next > Have) StallMenu.SetStatus(T("Esse é todo o seu saldo.", "That's your whole balance."), false);
            StallMenu.Refresh();
        }

        private static void Amount()
        {
            var rows = new List<IList<(Func<string>, Action)>>
            {
                Row((() => "+100", () => Add(100)), (() => "+1.000", () => Add(1000)),
                    (() => "+10.000", () => Add(10000)), (() => "+100.000", () => Add(100000))),
                Row((() => T("Zerar", "Clear"), () => { amount = 0; StallMenu.Refresh(); }),
                    (() => T("Metade", "Half"), () => { amount = Have / 2; StallMenu.Refresh(); }),
                    (() => T("Tudo", "All"), () => { amount = Have; StallMenu.Refresh(); }),
                    (() => currency == Currency.Euro ? T("Moeda: €", "Currency: €") : T("Moeda: $", "Currency: $"),
                     () => { currency = currency == Currency.Euro ? Currency.Dollar : Currency.Euro; amount = Math.Min(amount, Have); StallMenu.Refresh(); })),
                Row((() => amount > 0 ? T($"Enviar {Money(amount, currency)}", $"Send {Money(amount, currency)}") : T("Escolha o valor", "Pick an amount"), Send)),
                Row((() => T("Voltar", "Back"), Pick), (() => T("Sair", "Close"), StallMenu.Close)),
            };
            StallMenu.Show(null, TransferService, T("Transferir dinheiro", "Send money"), () =>
                T($"Para <b>{targetName}</b>", $"To <b>{targetName}</b>") +
                $"\n<size=44>{Money(amount, currency)}</size>" +
                $"\n<size=24>{T("Seu bolso", "Your wallet")}: ${MoneyManager.Money:N0} · €{MoneyManager.Euro:N0}</size>", rows);
        }

        private static void Send()
        {
            if (amount <= 0)
            {
                StallMenu.SetStatus(T("Escolha um valor maior que zero.", "Pick an amount above zero."), true);
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                return;
            }
            if (!Others().Any(p => p.Owner.ClientId == target))
            {
                StallMenu.SetStatus(T($"{targetName} saiu da partida.", $"{targetName} left the game."), true);
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                return;
            }
            if (Time.unscaledTime - sentAt < .4f) return; // clique duplo não manda duas vezes
            sentAt = Time.unscaledTime;
            StallMenu.SetStatus(T("Enviando...", "Sending..."), false);
            Plugin.L.LogInfo($"[bolso] menu: enviando {Money(amount, currency)} para #{target}");
            PersonalWallet.RequestTransfer(target, amount, currency);
        }

        /// <summary>Resposta do servidor: vai para o menu se ele estiver aberto (devolve false para cair no chat).</summary>
        internal static bool ShowTransferResult(string text, bool error)
        {
            if (!StallMenu.IsOpen || StallMenu.Service != TransferService) return false;
            if (error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            else
            {
                amount = 0;
                AudioManager.PlayGlobalClip("Click", variation: true, 0.5f);
            }
            StallMenu.SetStatus(text, error);
            StallMenu.Refresh();
            return true;
        }
    }
}
