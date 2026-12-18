using System;
using System.Runtime.CompilerServices;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Radar pequeno do jogo (o item Radar e o do leme do barco): o aviao do Helio e o barco aparecem com o icone da
    /// carta (art/radar), girando com o rumo, sempre visiveis (nao piscam com a varredura como os pontos do jogo). Longe
    /// demais, ficam na borda, menores, apontando para onde estao. O radar do barco nao mostra o proprio barco; quem
    /// esta no barco ou no aviao nao ve o icone dele em cima do proprio ponto.
    /// Pilotando o aviao com destino marcado na carta, a seta amarela da borda aponta para ele, igual a do leme do barco
    /// (Receiver.DrawHelmArrow do Radar Nautico, que so vale para o radar do barco).
    /// </summary>
    [HarmonyPatch(typeof(RadarUI), "Update")]
    internal static class RadarVeiculos
    {
        private sealed class Pontos
        {
            public Image Barco, Aviao, Seta;
            public bool DoBarco;
        }

        private static readonly ConditionalWeakTable<RadarUI, Pontos> Todos = new ConditionalWeakTable<RadarUI, Pontos>();
        private static Sprite aviao, barco;
        private static bool falhou;

        /// <summary>QA: quadro em que cada icone foi posto num radar pequeno; a ultima seta de destino do aviao.</summary>
        internal static int QuadroAviao = -1, QuadroBarco = -1, QuadroSeta = -1;
        internal static Image QaSeta;

        private static void Postfix(RadarUI __instance, Vector2 ____localPlayerPos, float ____mapScale, float ____zoomMultiplier,
            float ____maxPosDist, MapDot[] ____islandDots, RectTransform ____mapRotation)
        {
            if (falhou) return;
            try
            {
                Atualizar(__instance, ____localPlayerPos, ____mapScale * ____zoomMultiplier, ____maxPosDist, ____islandDots);
                if (Todos.TryGetValue(__instance, out var pts) && pts != null) Seta(pts, ____localPlayerPos, ____maxPosDist, ____mapRotation);
            }
            catch (Exception e)
            {
                falhou = true; // so visual: avisa uma vez e para
                Plugin.L.LogWarning("[radar] aviao/barco no radar pequeno: " + e);
            }
        }

        private static void Atualizar(RadarUI radar, Vector2 eu, float escala, float limite, MapDot[] ilhas)
        {
            if (!Todos.TryGetValue(radar, out var pts))
            {
                pts = Criar(radar, ilhas);
                Todos.Add(radar, pts);
            }
            if (pts == null) return;
            var p = Player.LocalPlayer;

            var b = BoatManager.Boat;
            bool noBarco = p && (Boat.IsDrivingLocally || (p.Movement && p.Movement.OnBoat));
            if (pts.Barco && Mostrar(pts.Barco, b && b.VisualBoat && !pts.DoBarco && !noBarco))
            {
                var rig = b.VisualPhysicsRig ? b.VisualPhysicsRig.transform : b.VisualBoat;
                Por(pts.Barco, b.VisualBoat.position, rig.eulerAngles.y, eu, escala, limite, 0.03f);
                QuadroBarco = Time.frameCount;
            }

            var av = Aviao.Instancia;
            if (pts.Aviao && Mostrar(pts.Aviao, av && !AviaoPiloto.Dentro))
            {
                var (o, r) = av.PoseVisual();
                Por(pts.Aviao, o, r.eulerAngles.y, eu, escala, limite, 0.036f);
                QuadroAviao = Time.frameCount;
            }
        }

        /// <summary>Mesma seta, cor, tamanho e conta do DrawHelmArrow do radar (filha do _mapRotation).</summary>
        private static void Seta(Pontos pts, Vector2 eu, float limite, RectTransform giro)
        {
            Vector2? alvo = null;
            if (!pts.DoBarco && giro && AviaoPiloto.Dentro && AviaoPiloto.Lugar == 0 && !RadarCarta.Aberta) alvo = RadarCarta.Alvo;
            var d = alvo.HasValue ? alvo.Value - eu : Vector2.zero;
            if (!alvo.HasValue || d.sqrMagnitude < 1f)
            {
                if (pts.Seta && pts.Seta.enabled) pts.Seta.enabled = false;
                return;
            }
            if (!pts.Seta)
            {
                var sprite = RadarCarta.SetaLeme;
                if (!sprite) return;
                var go = new GameObject("ArqHelmWaypointAviao", typeof(RectTransform), typeof(Image));
                go.layer = giro.gameObject.layer;
                go.transform.SetParent(giro, false);
                pts.Seta = go.GetComponent<Image>();
                pts.Seta.sprite = sprite;
                pts.Seta.color = new Color32(255, 214, 106, 255);
                pts.Seta.raycastTarget = false;
                pts.Seta.rectTransform.sizeDelta = Vector2.one * (limite * 0.37f);
            }
            var rt = pts.Seta.rectTransform;
            rt.localPosition = d.normalized * (limite * 0.8f);
            rt.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
            pts.Seta.enabled = true;
            QuadroSeta = Time.frameCount;
            QaSeta = pts.Seta;
        }

        private static bool Mostrar(Image img, bool sim)
        {
            if (img.enabled != sim) img.enabled = sim;
            return sim;
        }

        /// <summary>Mesma conta do MapDot.Move: (mundo - jogador) * escala, preso no circulo do radar.</summary>
        private static void Por(Image img, Vector3 mundo, float rumo, Vector2 eu, float escala, float limite, float tam)
        {
            var d = (new Vector2(mundo.x, mundo.z) - eu) * escala;
            bool fora = d.magnitude > limite * 0.9f;
            if (fora) d = d.normalized * (limite * 0.9f);
            var rt = img.rectTransform;
            rt.localPosition = d;
            rt.localRotation = Quaternion.Euler(0f, 0f, -rumo);
            rt.sizeDelta = Vector2.one * (fora ? tam * 0.7f : tam);
        }

        private static Pontos Criar(RadarUI radar, MapDot[] ilhas)
        {
            if (ilhas == null || ilhas.Length == 0) return null;
            var molde = R.Get<Image>(ilhas[0], "_dot");
            if (!molde) return null;
            var pts = new Pontos { DoBarco = radar.GetComponentInParent<Boat>() };
            pts.Barco = Novo(molde.transform.parent, "ArqRadarBarco", barco ? barco : barco = FazerSprite(RadarCarta.BarcoTex));
            pts.Aviao = Novo(molde.transform.parent, "ArqRadarAviao", aviao ? aviao : aviao = FazerSprite(RadarCarta.AviaoTex));
            return pts;
        }

        private static Sprite FazerSprite(Texture2D tex)
        {
            if (!tex) return null;
            var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        private static Image Novo(Transform pai, string nome, Sprite sprite)
        {
            if (!sprite) return null;
            var go = new GameObject(nome, typeof(RectTransform), typeof(Image));
            go.layer = pai.gameObject.layer;
            go.transform.SetParent(pai, false);
            go.transform.SetAsLastSibling(); // por cima das ilhas
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.enabled = false;
            return img;
        }
    }
}
