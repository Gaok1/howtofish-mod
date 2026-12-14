using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization.Components;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Util
{
    /// <summary>
    /// Peças da interface do próprio jogo, clonadas para os menus do mod: o botão "Voltar" e o título "Pausa" do menu
    /// de pausa, e o balão de fala dos NPCs (vidro fosco com borda branca, fonte Underdog). Os clones ficam num
    /// suporte inativo, sem tradução automática e sem os ouvintes do jogo.
    /// </summary>
    internal static class GameUi
    {
        private static Transform shelf;
        private static GameObject button, title, panel, body;

        internal static bool Ready
        {
            get
            {
                if (button && title && panel && body) return true;
                try { Capture(); }
                catch (Exception e) { Plugin.L.LogWarning("[ui] peças do jogo: " + e.Message); }
                return button && title && panel && body;
            }
        }

        private static void Capture()
        {
            if (!shelf)
            {
                var go = new GameObject("ArqUiMoldes");
                go.SetActive(false);
                Object.DontDestroyOnLoad(go);
                shelf = go.transform;
            }
            var pause = R.GetStatic<PauseManager>(typeof(PauseManager), "_instance");
            var main = pause ? R.Get<GameObject>(typeof(PauseManager), pause, "_mainScreen") : null;
            if (main && !button) button = Keep(main.transform.Find("ReturnButton"));
            if (main && !title) title = Keep(main.transform.Find("PausedText"));
            var ui = R.GetStatic<PlayerUI>(typeof(PlayerUI), "_instance");
            var npc = ui ? R.Get<NpcUI>(typeof(PlayerUI), ui, "_npcUI") : null;
            if (!npc) return;
            if (!body)
            {
                var text = R.Get<TextMeshProUGUI>(typeof(NpcUI), npc, "_npcText");
                body = Keep(text ? text.transform : null);
            }
            if (!panel)
            {
                var bg = R.Get<Image>(typeof(NpcUI), npc, "_npcBackground");
                panel = Keep(bg ? bg.transform : null);
                if (panel)
                    foreach (var t in panel.GetComponentsInChildren<TMP_Text>(true)) Object.DestroyImmediate(t.gameObject);
            }
        }

        private static GameObject Keep(Transform source)
        {
            if (!source) return null;
            var copy = Object.Instantiate(source.gameObject, shelf, false);
            copy.name = source.name;
            foreach (var c in copy.GetComponentsInChildren<LocalizeStringEvent>(true)) Object.DestroyImmediate(c);
            foreach (var c in copy.GetComponentsInChildren<ContentSizeFitter>(true)) Object.DestroyImmediate(c);
            foreach (var c in copy.GetComponentsInChildren<LayoutElement>(true)) Object.DestroyImmediate(c);
            foreach (var b in copy.GetComponentsInChildren<Button>(true)) b.onClick = new Button.ButtonClickedEvent();
            foreach (var u in copy.GetComponentsInChildren<UIButton>(true))
            {
                R.Set(typeof(UIButton), u, "_selectOnShow", false);
                R.Set(typeof(UIButton), u, "_selectOnSubmit", null);
            }
            var rect = (RectTransform)copy.transform;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            return copy;
        }

        /// <summary>Canvas de tela no mesmo padrão dos do jogo (1920×1080, casa pela altura).</summary>
        internal static Canvas MakeCanvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent) go.transform.SetParent(parent, false);
            else Object.DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static RectTransform Clone(GameObject source, Transform parent)
        {
            var copy = (RectTransform)Object.Instantiate(source, parent, false).transform;
            copy.name = source.name;
            copy.gameObject.SetActive(true);
            return copy;
        }

        /// <summary>Painel de vidro com borda (o fundo do balão de fala). A borda não entra no layout.</summary>
        internal static RectTransform Panel(Transform parent)
        {
            var rect = Clone(panel, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            foreach (Transform child in rect) child.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return rect;
        }

        internal static TextMeshProUGUI Title(Transform parent, string text, float size = 54)
        {
            var tmp = Clone(title, parent).GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            return tmp;
        }

        internal static TextMeshProUGUI Body(Transform parent, string text, float size = 28)
        {
            var tmp = Clone(body, parent).GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = true;
            var rect = tmp.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            return tmp;
        }

        /// <summary>
        /// Texto 3D no mundo (placas e letreiros) com a fonte Underdog do jogo. O texto fica virado para +Z do pai:
        /// lê quem está em +Z olhando para trás.
        /// </summary>
        internal static TextMeshPro WorldText(Transform parent, string text, float size, Color color)
        {
            var go = new GameObject("Texto");
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var tmp = go.AddComponent<TextMeshPro>();
            var source = Ready ? body.GetComponent<TMP_Text>() : null;
            if (source && source.font) tmp.font = source.font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.rectTransform.sizeDelta = new Vector2(4, 1);
            return tmp;
        }

        /// <summary>Botão do menu de pausa: mesmo brilho, escala e sons de passar o mouse e clicar.</summary>
        internal static Button MakeButton(Transform parent, string label, UnityAction onClick)
        {
            var rect = Clone(button, parent);
            var text = rect.GetComponentInChildren<TMP_Text>(true);
            if (text) text.text = label;
            var b = rect.GetComponent<Button>();
            b.onClick.AddListener(onClick);
            return b;
        }
    }
}
