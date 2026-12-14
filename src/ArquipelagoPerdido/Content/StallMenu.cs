using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Menu de uma banca, montado com peças da interface do jogo (GameUi). Enquanto aberto o jogador fica parado e o
    /// cursor solto, como na pausa e no diário. Fecha com Esc (sem abrir a pausa), E, "Sair" ou ao se afastar.
    /// </summary>
    internal sealed class StallMenu : MonoBehaviour
    {
        private const float Width = 640, Inner = 560;
        private static StallMenu menu;
        private RectTransform panel;
        private TextMeshProUGUI body, status;
        private readonly List<(TMP_Text text, Func<string> label)> labels = new List<(TMP_Text, Func<string>)>();
        private Func<string> bodyText;
        private Transform counter;
        private int openFrame;
        private float nextRefresh;

        internal static bool IsOpen => menu && menu.panel;
        internal static RectTransform Content => IsOpen ? menu.panel : null;
        internal static int Service { get; private set; } = -1;
        internal static IReadOnlyList<Button> Buttons => IsOpen ? menu.panel.GetComponentsInChildren<Button>() : new Button[0];
        internal static string StatusText => IsOpen && menu.status.gameObject.activeSelf ? menu.status.text : "";
        internal static string BodyText => IsOpen ? menu.body.text : "";

        internal static void Show(Transform counter, int service, string title, Func<string> body,
            IList<(Func<string> label, Action act)> options)
        {
            if (!GameUi.Ready) { Plugin.L.LogWarning("[mercado] interface do jogo ainda não está pronta"); return; }
            var rows = new List<IList<(Func<string> label, Action act)>>();
            foreach (var option in options) rows.Add(new[] { option });
            Show(counter, service, title, body, rows);
        }

        /// <summary>
        /// Menu com fileiras de botões (uma fileira de um botão só ocupa a largura toda). Sem balcão
        /// (<paramref name="counter"/> nulo) o menu não fecha por distância: é o caso dos menus abertos pela pausa.
        /// Chamar de novo com o menu aberto troca o conteúdo sem repetir a animação de abrir.
        /// </summary>
        internal static void Show(Transform counter, int service, string title, Func<string> body,
            IList<IList<(Func<string> label, Action act)>> rows)
        {
            if (!GameUi.Ready) { Plugin.L.LogWarning("[mercado] interface do jogo ainda não está pronta"); return; }
            if (!menu)
            {
                var canvas = GameUi.MakeCanvas("ArqMenuBanca", 5);
                menu = canvas.gameObject.AddComponent<StallMenu>();
            }
            menu.Build(counter, service, title, body, rows, IsOpen);
        }

        /// <summary>Atualiza agora o texto e os rótulos, sem esperar o meio segundo do Update.</summary>
        internal static void Refresh()
        {
            if (!IsOpen) return;
            if (menu.bodyText != null) menu.body.text = menu.bodyText();
            foreach (var (text, label) in menu.labels)
                if (text) text.text = label();
        }

        private bool anchored;

        private void Build(Transform at, int service, string title, Func<string> text,
            IList<IList<(Func<string> label, Action act)>> rows, bool again)
        {
            if (panel) Destroy(panel.parent.gameObject);
            labels.Clear();
            counter = at;
            anchored = at;
            Service = service;
            bodyText = text;
            openFrame = Time.frameCount;

            // fundo preto translúcido como o da pausa do jogo (mais leve, para o mercado continuar à vista)
            var shade = new GameObject("Fundo", typeof(RectTransform)).AddComponent<Image>();
            shade.rectTransform.SetParent(transform, false);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.sizeDelta = Vector2.zero;
            shade.color = new Color(0, 0, 0, again ? .45f : 0);
            if (!again)
                LeanTween.value(shade.gameObject, 0f, .45f, .25f).setEase(LeanTweenType.easeOutQuart)
                    .setOnUpdate((float a) => { if (shade) shade.color = new Color(0, 0, 0, a); });

            panel = GameUi.Panel(shade.transform);
            panel.name = "Banca " + title;
            panel.sizeDelta = new Vector2(Width, 0);
            panel.anchoredPosition = new Vector2(0, -30);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(40, 40, 22, 34);
            layout.spacing = 12;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Fixed(GameUi.Title(panel, title).gameObject, Inner);
            body = GameUi.Body(panel, text?.Invoke() ?? "");
            Fixed(body.gameObject, Inner);
            status = GameUi.Body(panel, "", 26);
            Fixed(status.gameObject, Inner);
            status.gameObject.SetActive(false);
            foreach (var row in rows)
            {
                if (row == null || row.Count == 0) continue;
                if (row.Count == 1)
                {
                    var (label, act) = row[0];
                    var b = GameUi.MakeButton(panel, label(), () => act());
                    Fixed(b.gameObject, 470, 60);
                    labels.Add((b.GetComponentInChildren<TMP_Text>(true), label));
                    continue;
                }
                // fileira de botões menores lado a lado (valores, +/−)
                var line = new GameObject("Fileira", typeof(RectTransform)).GetComponent<RectTransform>();
                line.SetParent(panel, false);
                var h = line.gameObject.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 10;
                h.childAlignment = TextAnchor.MiddleCenter;
                h.childControlWidth = h.childControlHeight = true;
                h.childForceExpandWidth = h.childForceExpandHeight = false;
                Fixed(line.gameObject, Inner, 54);
                float w = (Inner - h.spacing * (row.Count - 1)) / row.Count;
                foreach (var (label, act) in row)
                {
                    var b = GameUi.MakeButton(line, label(), () => act());
                    Fixed(b.gameObject, w, 54);
                    var t = b.GetComponentInChildren<TMP_Text>(true);
                    if (t)
                    {
                        t.enableAutoSizing = true;
                        t.fontSizeMin = 18;
                        t.fontSizeMax = Mathf.Max(20, t.fontSize);
                        t.enableWordWrapping = false;
                    }
                    labels.Add((t, label));
                }
            }

            var group = panel.gameObject.AddComponent<CanvasGroup>();
            if (!again)
            {
                group.alpha = 0;
                panel.localScale = Vector3.one * .75f;
                LeanTween.value(panel.gameObject, 0f, 1f, .25f).setEase(LeanTweenType.easeOutQuart).setOnUpdate((float a) => { if (group) group.alpha = a; });
                LeanTween.scale(panel.gameObject, Vector3.one, .25f).setEase(LeanTweenType.easeOutQuart);
            }
            nextRefresh = Time.unscaledTime + .5f;
            PlayerCamera.ToggleMouse(true);
            // no controle não há cursor: já deixa o primeiro botão selecionado para navegar
            try
            {
                if (GameInfo.Input && GameInfo.Input.currentControlScheme != "Keyboard" && labels.Count > 0 && EventSystem.current)
                    EventSystem.current.SetSelectedGameObject(labels[0].text.GetComponentInParent<Button>().gameObject);
            }
            catch (Exception e) { Plugin.L.LogWarning("[mercado] seleção no controle: " + e.Message); }
        }

        private static void Fixed(GameObject go, float width, float height = -1)
        {
            var element = go.GetComponent<LayoutElement>();
            if (!element) element = go.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            if (height > 0) element.preferredHeight = height;
        }

        internal static void SetBody(string text)
        {
            if (!IsOpen) return;
            menu.bodyText = null;
            menu.body.text = text;
        }

        internal static void SetStatus(string text, bool error)
        {
            if (!IsOpen) return;
            menu.status.gameObject.SetActive(!string.IsNullOrEmpty(text));
            menu.status.text = text;
            menu.status.color = error ? GameInfo.RedColor : Color.white;
        }

        internal static void Close()
        {
            if (!IsOpen) return;
            var old = menu.panel.parent;
            LeanTween.cancel(menu.panel.gameObject);
            menu.panel = null;
            menu.counter = null;
            menu.anchored = false;
            Service = -1;
            LeanTween.cancel(old.gameObject);
            Destroy(old.gameObject);
            PlayerCamera.ToggleMouse(false);
        }

        private void Update()
        {
            if (!panel) return;
            var p = Player.LocalPlayer;
            string why = !p || !p.Transform || (anchored && !counter) ? "sem jogador/balcão" : p.Dying.IsDead ? "morreu" :
                PauseManager.IsPaused ? "pausa" : IslandManager.IsLoading ? "carregando ilha" :
                anchored && Vector3.Distance(p.Transform.position, counter.position) > 4.2f ? "se afastou" :
                Time.frameCount != openFrame && !panel.GetComponentInChildren<TMP_InputField>() && Pressed("PlayerPickUp") ? "E" : null;
            if (why != null)
            {
                Plugin.L.LogInfo("[mercado] menu fechado: " + why);
                Close();
                return;
            }
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .5f;
            if (bodyText != null) body.text = bodyText();
            foreach (var (text, label) in labels)
                if (text) text.text = label();
        }

        private static bool Pressed(string action)
        {
            try { return GameInfo.Input && GameInfo.Input.actions[action].WasPressedThisFrame(); }
            catch { return false; }
        }

        // Com o menu aberto o jogador local fica travado como na pausa (não anda, não mira, não atira, não pega).
        [HarmonyPatch(typeof(Player), nameof(Player.BlockInputs), MethodType.Getter)]
        private static class Block
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (!__result && IsOpen && __instance == Player.LocalPlayer) __result = true;
            }
        }

        // Esc fecha o menu em vez de abrir a pausa.
        [HarmonyPatch(typeof(PauseManager), "PauseInput")]
        private static class Escape
        {
            private static bool Prefix()
            {
                if (!IsOpen) return true;
                Close();
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerThinking), "ThinkingInput")]
        private static class Journal
        {
            private static bool Prefix() => !IsOpen;
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.ToggleMouse))]
        private static class MouseLock
        {
            private static void Prefix(ref bool unlock)
            {
                if (IsOpen) unlock = true;
            }
        }
    }
}
