using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    // Chegada ao convés: o clarão cobre a troca de lugar, o vazio se abre pelo zênite, o tabuado sobe em anéis e a
    // arquibancada por setores. Na ruptura a água invade o convés e um clarão cobre a volta.
    internal static partial class Arena
    {
        private const float UnfoldTime = 2.2f;
        private sealed class Piece
        {
            public Transform T;
            public Vector3 Home;
            public float Delay, Length, Depth;
        }
        private static readonly List<Piece> pieces = new List<Piece>();
        private static readonly List<Renderer> waiting = new List<Renderer>();
        private static readonly Dictionary<Mesh,Mesh[]> splits = new Dictionary<Mesh,Mesh[]>();
        private static GameObject swirl, bubbles, deckFlood;
        private static float arrivedAt = -1, flashOn = -1, flashHold, flashA, peak;
        private static bool onDeck, unfolded;
        private static Image flashImage;

        internal static float UnfoldProgress => arrivedAt < 0 ? 0 : Mathf.Clamp01((Time.time - arrivedAt) / UnfoldTime);
        internal static float FlashAlpha => flashA;
        internal static float FlashPeak => peak;
        /// <summary>QA: quanto a peça mais funda do convés ainda está abaixo do lugar dela (m).</summary>
        internal static float UnfoldDrop
        {
            get
            {
                float most = 0;
                foreach (var p in pieces) if (p.T && p.T.gameObject.activeSelf) most = Mathf.Max(most, p.Home.y - p.T.localPosition.y);
                return most;
            }
        }
        internal static void DevResetFlash() => peak = 0;

        /// <summary>Apaga o clarão e esquece a chegada (saída da sala).</summary>
        private static void ResetFlash()
        {
            flashA = 0; flashOn = -1; flashHold = 0; onDeck = false; arrivedAt = -1;
            if (flashImage) Object.Destroy(flashImage.transform.parent.gameObject);
            flashImage = null;
        }

        /// <summary>Divide as partes visuais do convés e da plateia em pedaços que sobem um de cada vez.</summary>
        private static void PrepareUnfold(GameObject deck, GameObject stands)
        {
            pieces.Clear(); waiting.Clear(); arrivedAt = -1; unfolded = false; peak = 0;
            ResetDeckCues();
            foreach (var name in new[] { "01_Conves", "02_Tabuado", "03_Rosa_dos_ventos", "04_Selos_de_espuma", "05_Destrocos", "06_Ferragens" })
                Break(deck.transform.Find(name), 6, v => Mathf.Min(5, (int)(new Vector2(v.x, v.z).magnitude / 4.2f)), k => .12f + k * .17f, 3.5f);
            foreach (var name in new[] { "01_Galeria", "02_Parapeitos", "03_Paineis", "04_Vergas", "05_Flamulas", "06_Lampioes", "07_Mare_viva" })
                Break(stands.transform.Find(name), 8, v => (int)((Mathf.Atan2(v.z, v.x) + Mathf.PI) / (2 * Mathf.PI) * 8) % 8, k => .35f + k * .11f, 9);
            BeginDeckVoid();
            swirl = EnergyModel("fx_mare_redemoinho", ring.transform, deckMats, new Color(.6f, .9f, 1, .17f));
            swirl.SetActive(false);
            deckFlood = Model("fx_mare_cheia", ring.transform);
            deckFlood.SetActive(false);
            SetUnfold(0);
        }

        private static void Break(Transform part, int bins, Func<Vector3,int> bin, Func<int,float> delay, float depth)
        {
            var r = part ? part.GetComponent<MeshRenderer>() : null;
            var mf = part ? part.GetComponent<MeshFilter>() : null;
            if (!r || !mf || !mf.sharedMesh) return;
            if (!splits.TryGetValue(mf.sharedMesh, out var meshes)) splits[mf.sharedMesh] = meshes = Split(mf.sharedMesh, bins, bin);
            for (int k = 0; k < meshes.Length; k++)
            {
                if (!meshes[k]) continue;
                var go = new GameObject(part.name + " " + k);
                go.transform.SetParent(part.parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = meshes[k];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = r.sharedMaterials; mr.shadowCastingMode = r.shadowCastingMode;
                pieces.Add(new Piece { T = go.transform, Home = go.transform.localPosition, Delay = delay(k), Length = .6f, Depth = depth });
            }
            r.enabled = false;
            waiting.Add(r);
        }

        /// <summary>Uma malha por grupo de triângulos (pelo centroide), com os canais de UV que o shader do jogo usa.</summary>
        private static Mesh[] Split(Mesh src, int bins, Func<Vector3,int> bin)
        {
            var v = src.vertices; var n = src.normals; var t = src.triangles;
            var uv = new List<Vector2>[3];
            for (int c = 0; c < 3; c++) { uv[c] = new List<Vector2>(); src.GetUVs(c, uv[c]); }
            var maps = new Dictionary<int,int>[bins];
            var vs = new List<Vector3>[bins]; var ns = new List<Vector3>[bins]; var ts = new List<int>[bins];
            var us = new List<Vector2>[bins, 3];
            for (int k = 0; k < bins; k++)
            {
                maps[k] = new Dictionary<int,int>(); vs[k] = new List<Vector3>(); ns[k] = new List<Vector3>(); ts[k] = new List<int>();
                for (int c = 0; c < 3; c++) us[k, c] = new List<Vector2>();
            }
            for (int i = 0; i < t.Length; i += 3)
            {
                int k = Mathf.Clamp(bin((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3), 0, bins - 1);
                for (int j = 0; j < 3; j++)
                {
                    int src0 = t[i + j];
                    if (!maps[k].TryGetValue(src0, out int at))
                    {
                        at = maps[k][src0] = vs[k].Count;
                        vs[k].Add(v[src0]);
                        if (n.Length == v.Length) ns[k].Add(n[src0]);
                        for (int c = 0; c < 3; c++) if (uv[c].Count == v.Length) us[k, c].Add(uv[c][src0]);
                    }
                    ts[k].Add(at);
                }
            }
            var result = new Mesh[bins];
            for (int k = 0; k < bins; k++)
            {
                if (ts[k].Count == 0) continue;
                var m = new Mesh { name = src.name + "#" + k };
                if (vs[k].Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(vs[k]);
                if (ns[k].Count == vs[k].Count) m.SetNormals(ns[k]);
                for (int c = 0; c < 3; c++) if (us[k, c].Count == vs[k].Count) m.SetUVs(c, us[k, c]);
                m.SetTriangles(ts[k], 0);
                m.RecalculateBounds();
                result[k] = m;
            }
            return result;
        }

        private static void SetUnfold(float since)
        {
            foreach (var p in pieces)
            {
                if (!p.T) continue;
                float u = Mathf.Clamp01((since - p.Delay) / p.Length);
                float w = u - 1, back = 1 + 2.70158f * w * w * w + 1.70158f * w * w;
                p.T.localPosition = p.Home + Vector3.down * p.Depth * (1 - back);
                p.T.gameObject.SetActive(u > 0);
            }
        }

        private static void UnfoldTick()
        {
            if (arrivedAt < 0 || unfolded || !ring) return;
            float since = Time.time - arrivedAt;
            SetUnfold(since);
            DeckCues(since);
            if (fracture == null) DeckVoidTick(since);
            swirl.SetActive(since < 2.8f);
            float s = Mathf.SmoothStep(0, 1, since / 1.5f), fade = 1 - Mathf.SmoothStep(0, 1, (since - 1.9f) / .9f);
            swirl.transform.localScale = new Vector3(40 * (1 + .1f * s), 46 * s * fade + .01f, 40 * (1 + .1f * s));
            swirl.transform.localRotation = Quaternion.Euler(0, since * 31, 0);
            if (bubbles)
            {
                bubbles.transform.position += Vector3.up * Time.deltaTime * 3;
                if (since > 1.4f) Object.Destroy(bubbles);
            }
            if (since < UnfoldTime + .9f) return;
            foreach (var p in pieces) if (p.T) Object.Destroy(p.T.gameObject);
            foreach (var r in waiting) if (r) r.enabled = true;
            if (swirl) Object.Destroy(swirl);
            pieces.Clear(); waiting.Clear();
            unfolded = true;
        }

        /// <summary>Chegada e saída do convés, e o clarão que cobre cada troca. Roda sempre, mesmo fora da arena.</summary>
        private static void FlashTick()
        {
            var me = Player.LocalPlayer;
            if (!me) { if (flashA > 0 || onDeck) ResetFlash(); return; }
            float now = Time.time;
            bool deck = Inside(Seen.Phase) && ring && (me.Transform.position - Seen.Center).sqrMagnitude < 150 * 150;
            if (deck != onDeck)
            {
                onDeck = deck;
                // troca prevista: o clarão já está aceso e segura um instante; troca sem aviso (fim abrupto): acende depois
                flashHold = now + (flashA > .5f ? .1f : .2f);
                if (deck)
                {
                    if (arrivedAt < 0 && !unfolded)
                    {
                        arrivedAt = now;
                        var cam = me.Camera.Cam.transform;
                        bubbles = EnergyModel("fx_mare_bolhas", ring.transform, deckMats, new Color(.5f, .95f, 1, .23f));
                        bubbles.transform.position = cam.position + cam.forward * .6f;
                        Vfx.Ring(Seen.Center + Vector3.up * .96f, 2, 26, .9f, .16f, .1f, Vfx.Cyan);
                        Pulse(1, 16, 600);
                        Cue("mare_engolido"); Cue("mare_distorce", .8f);
                    }
                }
                else
                {
                    Vfx.Splash(me.Transform.position, 1.2f);
                    Pulse(.7f, 10, 500);
                    Cue("mare_volta");
                }
            }
            // acende um pouco antes do teleporte do servidor e segura um instante depois dele
            bool want = now < flashHold;
            if (Seen.Phase == Phase.Opening && !deck && Seen.Reach > 0)
                want |= FrontRadius(OpenTime - (Seen.EndsAt - now) + .12f, Seen.Reach) > SwallowAt(Flat(me.Transform.position, Seen.Origin))
                        || Seen.EndsAt - now < .12f; // quem ficou além do alcance vai no fim da abertura
            else if (Seen.Phase == Phase.Closing && deck)
                want |= Seen.EndsAt - now < .15f;
            if (!want) flashOn = -1;
            else if (flashOn < 0) { flashOn = now; if (Seen.Phase == Phase.Closing) Pulse(1, 14, 800); }
            // véu curto: a troca fica por conta da distorção e do bloom, o véu só esconde o corte
            float target = want && now - flashOn < .37f ? .85f : 0;
            flashA = Mathf.MoveTowards(flashA, target, Time.deltaTime / (target > flashA ? .1f : .25f));
            peak = Mathf.Max(peak, flashA);
            if (flashA <= 0)
            {
                if (flashImage) Object.Destroy(flashImage.transform.parent.gameObject);
                flashImage = null;
                return;
            }
            if (!flashImage)
            {
                var canvas = new GameObject("Clarão", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 190;
                Object.DontDestroyOnLoad(canvas.gameObject);
                flashImage = new GameObject("Luz", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<Image>();
                flashImage.transform.SetParent(canvas.transform, false);
                flashImage.raycastTarget = false;
                var rt = flashImage.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            flashImage.color = new Color(.7f, 1, 1, flashA);
            flashImage.enabled = flashA > 0;
        }

        /// <summary>Na ruptura a água sobe pelo convés antes da volta.</summary>
        private static void FloodDeck(float t)
        {
            if (!deckFlood) return;
            float rise = Mathf.SmoothStep(0, 1, (t - .3f) / .7f);
            deckFlood.SetActive(rise > 0);
            deckFlood.transform.localPosition = Vector3.up * Mathf.Lerp(-.6f, 2.6f, rise);
            deckFlood.transform.localScale = new Vector3(37, 1, 37);
        }
    }
}
