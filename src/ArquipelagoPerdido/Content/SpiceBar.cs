using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4, cliente: como o jogador le o ponto do tempero. Segurando uma dose e olhando para um peixe na grelha (ou
    /// olhando para um peixe com tempero em curso), aparece uma barra pequena abaixo da mira, no painel de vidro do jogo:
    /// o cozimento de 0 a 2, o ponto (1,0) e a janela de entrada (com a dose na mao) ou a de saida (tempero em curso).
    /// A agulha fica verde quando da para tirar.
    ///
    /// No mundo, para todo mundo perto: quando o peixe temperado entra na janela de saida (na Pimenta, depois do 1o
    /// estouro) toca um chiado e o peixe brilha uma vez; cada estouro da Pimenta solta uma chama. O estado vem do
    /// anfitriao pelo SpiceNet.Seasoning; o cozimento e a SyncVar do proprio peixe.
    /// </summary>
    internal sealed class SpiceBar : MonoBehaviour
    {
        private const string Sizzle = "tempero_chiado";

        private sealed class Track
        {
            public SpiceKind Kind;
            public byte Bursts;
            public Item Fish;
            public bool Ready;
            public float Since;
        }

        /// <summary>Temperos em curso que este cliente conhece, pelo ObjectId do peixe.</summary>
        private static readonly Dictionary<int, Track> Tracks = new Dictionary<int, Track>();
        private static readonly List<int> Gone = new List<int>();
        private static SpiceBar instance;
        private static bool warnedSound;

        /// <summary>Tempero em curso no peixe (pelo que o anfitriao avisou), ou null.</summary>
        internal static SpiceKind? Running(int fish) => Tracks.TryGetValue(fish, out var t) ? t.Kind : (SpiceKind?)null;

        /// <summary>Estouros da Pimenta que o anfitriao avisou para o peixe.</summary>
        internal static byte Flares(int fish) => Tracks.TryGetValue(fish, out var t) ? t.Bursts : (byte)0;

        /// <summary>Qa: esquece o tempero do peixe, como um cliente que entrou depois e ainda nao sabe dele.</summary>
        internal static void Forget(int fish) => Tracks.Remove(fish);

        internal static void Ensure()
        {
            SpiceNet.SeasoningChanged -= OnSeasoning;
            SpiceNet.SeasoningChanged += OnSeasoning;
            if (instance) return;
            var go = new GameObject("ArqTemperoBarra");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SpiceBar>();
        }

        private static void OnSeasoning(SpiceNet.Seasoning m)
        {
            // IDs negativos (qa_tempero_rede) e tipos fora da tabela: nao sao peixe de verdade
            if (m.Fish < 0) return;
            if (m.Done || m.Kind < 0 || m.Kind > (sbyte)SpiceKind.Pimenta) { Tracks.Remove(m.Fish); return; }
            if (!Tracks.TryGetValue(m.Fish, out var t))
                Tracks[m.Fish] = t = new Track { Kind = (SpiceKind)m.Kind, Bursts = m.Bursts, Since = Time.unscaledTime };
            if (m.Bursts > t.Bursts)
            {
                if (!t.Fish) t.Fish = GrillSeasoning.ById(m.Fish);
                if (t.Fish) Flare(t.Fish);
            }
            t.Kind = (SpiceKind)m.Kind;
            t.Bursts = m.Bursts;
        }

        [HarmonyPatch(typeof(Server), nameof(Server.OnStopClient))]
        private static class ForgetOnStopClient
        {
            private static void Prefix() => Tracks.Clear();
        }

        private void Update()
        {
            try { Cues(); }
            catch (Exception e) { Plugin.L.LogWarning("[tempero] chiado: " + e.Message); Tracks.Clear(); }
            try { Bar(); }
            catch (Exception e) { Plugin.L.LogWarning("[tempero] barra: " + e.Message); Hide(); }
        }

        // ------------------------------------------------------------------ mundo

        /// <summary>Pode tirar agora: na janela de saida e, na Pimenta, com pelo menos 1 estouro.</summary>
        private static bool Ready(Track t, float cook) =>
            GrillSeasoning.In(cook, GrillSeasoning.Windows(t.Kind).exit) && (t.Kind != SpiceKind.Pimenta || t.Bursts >= 1);

        private static void Cues()
        {
            if (Tracks.Count == 0) return;
            Gone.Clear();
            foreach (var kv in Tracks)
            {
                var t = kv.Value;
                if (!t.Fish) t.Fish = GrillSeasoning.ById(kv.Key);
                if (!t.Fish)
                {
                    // peixe que este cliente nao ve (ou ja sumiu sem o fim chegar)
                    if (Time.unscaledTime - t.Since > 10f) Gone.Add(kv.Key);
                    continue;
                }
                if (t.Fish.IsDestroying) { Gone.Add(kv.Key); continue; }
                bool ready = Ready(t, t.Fish.Cookness);
                if (ready && !t.Ready) Shine(t.Fish, t.Kind);
                t.Ready = ready;
            }
            foreach (var id in Gone) Tracks.Remove(id);
        }

        private static Vector3 Center(Item fish) => fish.Rig ? fish.Rig.worldCenterOfMass : fish.transform.position;

        private static Vector2 Uv(SpiceKind kind) => kind switch
        {
            SpiceKind.Sal => Vfx.Foam,
            SpiceKind.Glacial => Vfx.Ice,
            _ => Vfx.Red,
        };

        /// <summary>Entrou na janela de saida: chiado e um brilho so.</summary>
        private static void Shine(Item fish, SpiceKind kind)
        {
            var at = Center(fish);
            if (ModSounds.Get(Sizzle)) ModSounds.PlayAt(Sizzle, at, 0.9f, AudioDistance.Short);
            else
            {
                if (!warnedSound) { warnedSound = true; Plugin.L.LogWarning($"[tempero] som {ModSounds.Prefix}{Sizzle} ausente: chiado da grelha do jogo no lugar"); }
                AudioManager.PlayClipAt("Ignite", at, variation: true, AudioDistance.Short, 0.25f);
            }
            Vfx.Flash(at + Vector3.up * 0.15f, Uv(kind), 2.5f, 0.6f, 4f);
            Vfx.Burst(at, Uv(kind), 10, 0.8f, 2f, 0.3f, 0.6f, 0.04f, -0.5f, true, 0.9f, 1.5f);
        }

        /// <summary>Estouro de chama da Pimenta.</summary>
        private static void Flare(Item fish)
        {
            var at = Center(fish);
            AudioManager.PlayClipAt("Ignite", at, variation: true, AudioDistance.Short, 0.2f);
            Vfx.Burst(at, Vfx.Orange, 8, 1.2f, 2.6f, 0.2f, 0.45f, 0.05f, -1f, true, 1f, 2.5f);
            Vfx.Flash(at + Vector3.up * 0.2f, Vfx.Orange, 2f, 0.25f, 2.5f);
        }

        // ------------------------------------------------------------------ barra

        private const float TrackW = 360f, TrackH = 14f;
        private static readonly Color TrackColor = new Color(0f, 0f, 0f, 0.5f);
        private static readonly Color EnterColor = new Color(1f, 0.78f, 0.25f, 0.9f);
        private static readonly Color ExitColor = new Color(0.35f, 0.85f, 0.4f, 0.9f);
        private static readonly Color WaitColor = new Color(1f, 0.55f, 0.2f, 0.9f);
        private static readonly Color NeedleIdle = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color NeedleGood = new Color(0.45f, 1f, 0.5f, 1f);

        private RectTransform box, window, needle;
        private Image windowImage, needleImage;
        private TextMeshProUGUI label;

        private void Bar()
        {
            var p = Player.LocalPlayer;
            if (!p || p.BlockInputs || p.Dying.IsDead) { Hide(); return; }
            // sem tempero em curso conhecido e sem dose na mao nao ha barra: nem faz a consulta de fisica da mira
            var held = p.Holding ? p.Holding.HeldItem : null;
            if (Tracks.Count == 0 && !SpiceItems.KindOf(held).HasValue) { Hide(); return; }
            var fish = GrillSeasoning.Aimed(p);
            if (!fish) { Hide(); return; }

            bool exit;
            SpiceKind kind;
            var running = GrillSeasoning.Active(fish);
            if (running.HasValue) { kind = running.Value; exit = true; }
            else
            {
                var dose = SpiceItems.KindOf(held);
                if (!dose.HasValue || !fish.Creature.IsDead || !GrillSeasoning.GrillOf(fish)) { Hide(); return; }
                kind = dose.Value;
                exit = false;
            }
            if (!box && !Build()) return;

            var w = GrillSeasoning.Windows(kind);
            var span = exit ? w.exit : w.enter;
            float cook = fish.Cookness;
            bool inside = GrillSeasoning.In(cook, span);
            byte bursts = GrillSeasoning.BurstsOf(fish);
            bool waiting = exit && kind == SpiceKind.Pimenta && bursts == 0;

            window.anchorMin = new Vector2(Mathf.Clamp01(span.x / 2f), 0f);
            window.anchorMax = new Vector2(Mathf.Clamp01(span.y / 2f), 1f);
            windowImage.color = !exit ? EnterColor : waiting ? WaitColor : ExitColor;
            needle.anchorMin = needle.anchorMax = new Vector2(Mathf.Clamp01(cook / 2f), 0.5f);
            needleImage.color = inside && !waiting ? NeedleGood : NeedleIdle;

            bool pt = ModText.IsPortuguese;
            var (namePt, nameEn) = GrillSeasoning.Name(kind);
            // a Pimenta entra logo no comeco da faixa (no fim dela o 1o estouro quase sempre passa do ponto)
            bool early = !exit && kind == SpiceKind.Pimenta;
            string what = pt
                ? (early ? $"jogue logo em {GrillSeasoning.N(span.x, true)}" : !exit ? $"jogue em {Dash(span, true)}" : waiting ? "espere o estouro" : $"tire em {Dash(span, true)}")
                : (early ? $"add right at {GrillSeasoning.N(span.x, false)}" : !exit ? $"add at {Dash(span, false)}" : waiting ? "wait for a flare" : $"take off at {Dash(span, false)}");
            string text = $"{(pt ? namePt : nameEn)} • {what} • {GrillSeasoning.N(cook, pt)}";
            if (label.text != text) label.text = text;
            box.gameObject.SetActive(true);
        }

        private static string Dash(Vector2 w, bool pt) => $"{GrillSeasoning.N(w.x, pt)}–{GrillSeasoning.N(w.y, pt)}";

        private void Hide()
        {
            if (box) box.gameObject.SetActive(false);
        }

        /// <summary>Monta a barra com as pecas do jogo (painel de vidro e texto). false se a interface ainda nao existe.</summary>
        private bool Build()
        {
            if (!GameUi.Ready) return false;
            var canvas = GameUi.MakeCanvas("ArqTemperoBarraTela", -1, transform);
            box = GameUi.Panel(canvas.transform);
            box.name = "Tempero";
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = new Vector2(0f, -130f);
            box.sizeDelta = new Vector2(TrackW + 60f, 82f);

            label = GameUi.Body(box, "", 22);
            label.rectTransform.anchoredPosition = new Vector2(0f, 15f);
            label.rectTransform.sizeDelta = new Vector2(TrackW + 40f, 30f);

            var rail = Rect("Trilho", box, TrackColor, out _);
            rail.anchorMin = rail.anchorMax = rail.pivot = new Vector2(0.5f, 0.5f);
            rail.anchoredPosition = new Vector2(0f, -17f);
            rail.sizeDelta = new Vector2(TrackW, TrackH);

            window = Rect("Janela", rail, EnterColor, out windowImage);
            window.offsetMin = window.offsetMax = Vector2.zero;

            // o ponto (1,0): risco no meio
            var spot = Rect("Ponto", rail, new Color(1f, 1f, 1f, 0.45f), out _);
            spot.anchorMin = spot.anchorMax = spot.pivot = new Vector2(0.5f, 0.5f);
            spot.sizeDelta = new Vector2(2f, TrackH + 6f);

            needle = Rect("Agulha", rail, NeedleIdle, out needleImage);
            needle.pivot = new Vector2(0.5f, 0.5f);
            needle.sizeDelta = new Vector2(4f, TrackH + 12f);
            needle.anchoredPosition = Vector2.zero;

            box.gameObject.SetActive(false);
            return true;
        }

        private static RectTransform Rect(string name, Transform parent, Color color, out Image image)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }
    }
}
