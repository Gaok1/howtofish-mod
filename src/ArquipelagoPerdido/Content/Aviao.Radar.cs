using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Islands;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Radar embutido no painel do aviao (a telinha redonda no meio do painel, moldura do modelo com os marcadores
    /// radar_centro / radar_cima / radar_direita). Igual ao radar do barco do jogo na leitura: disco verde com aneis,
    /// varredura girando e pontos que acendem quando a varredura passa. Nariz para cima (o mapa gira com o aviao), o
    /// aviao no centro, o norte marcado na borda, as ilhas do jogo e do mod (cada uma com a cor dela), a pista de gelo
    /// da Geleira, o barco e os outros jogadores. Ilha fora do alcance fica presa na borda (direcao). R troca o alcance.
    /// Desenhado na CPU numa textura 256x256 a ~15 quadros por segundo, so com alguem perto.
    /// </summary>
    internal sealed class AviaoRadar : MonoBehaviour
    {
        private const int Tam = 256;
        private const float Centro = (Tam - 1) * 0.5f, Raio = 124f;
        private static readonly float[] Alcances = { 600f, 1500f, 4000f };
        internal static int Zoom = 1;   // local: cada um escolhe o alcance que ve

        /// <summary>
        /// Destino marcado na carta (Radar Nautico, botao direito), no mundo. Quem liga e quem junta os dois mods;
        /// null ou sem valor: a telinha mostra so as ilhas e o rumo. Com destino: seta amarela na borda para o lado de
        /// virar (ou o ponto, se estiver no alcance) e a distancia.
        /// </summary>
        internal static Func<Vector3?> Destino = () => RadarDestino.Tem(out var m) ? m : (Vector3?)null;
        internal static Vector3? QaDestino;   // teste: destino fixo

        private Aviao _aviao;
        private Texture2D _tex;
        private Color32[] _base, _desligado, _px;
        private byte[] _ang;            // angulo de cada pixel (0..255, horario a partir do nariz)
        private float _prox, _varre, _varreAnt;
        private bool _ligadoAnt = true;
        private readonly Dictionary<int, float> _ping = new Dictionary<int, float>();
        private MeshRenderer _tela;

        internal static AviaoRadar Criar(Aviao a)
        {
            var m = a.Modelo;
            if (!m.Tem("radar_centro") || !m.Tem("radar_cima") || !m.Tem("radar_direita")) return null;
            var c = m.Marca("radar_centro", Vector3.zero);
            var cima = m.Marca("radar_cima", Vector3.zero) - c;
            var dir = m.Marca("radar_direita", Vector3.zero) - c;
            float r = cima.magnitude;
            if (r < 0.03f) return null;
            var u = cima / r;
            var rr = (dir - Vector3.Dot(dir, u) * u).normalized;
            var n = Vector3.Cross(rr, u).normalized;
            var olho = m.Marca("olho_piloto", c + Vector3.back);
            if (Vector3.Dot(n, olho - c) < 0f) n = -n;

            var go = new GameObject("ArqRadarTela");
            go.transform.SetParent(m.Raiz.transform, false);
            go.layer = m.Raiz.layer;
            var mesh = Disco(c + n * 0.002f, rr * r, u * r, 48);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var radar = go.AddComponent<AviaoRadar>();
            radar._aviao = a;
            radar._tela = mr;
            radar.Preparar();
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) { Destroy(go); return null; }
            var mat = new Material(sh) { name = "ArqRadarAviao" };
            mat.SetTexture("_BaseMap", radar._tex);
            mat.mainTexture = radar._tex;
            mat.SetFloat("_Cull", 0f);
            mr.sharedMaterial = mat;
            Plugin.L.LogInfo($"[aviao] radar do painel: tela de {r * 200f:0} cm em {c}");
            return radar;
        }

        /// <summary>Disco (leque) no plano dado: centro, semi-eixo direito e de cima; UV 0..1 no quadrado do disco.</summary>
        private static Mesh Disco(Vector3 c, Vector3 dir, Vector3 cima, int lados)
        {
            var v = new Vector3[lados + 1];
            var uv = new Vector2[lados + 1];
            var t = new int[lados * 3];
            v[0] = c; uv[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < lados; i++)
            {
                float a = i * Mathf.PI * 2f / lados;
                float x = Mathf.Cos(a), y = Mathf.Sin(a);
                v[i + 1] = c + dir * x + cima * y;
                uv[i + 1] = new Vector2(0.5f + 0.5f * x, 0.5f + 0.5f * y);
                t[i * 3] = 0; t[i * 3 + 1] = 1 + (i + 1) % lados; t[i * 3 + 2] = 1 + i;
            }
            var m = new Mesh { name = "ArqRadarDisco", vertices = v, uv = uv, triangles = t };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ fundo

        private static readonly Color32 Fundo0 = new Color32(10, 44, 36, 255), Fundo1 = new Color32(4, 24, 20, 255);
        private static readonly Color32 Anel = new Color32(46, 120, 92, 255), Cruz = new Color32(22, 70, 55, 255), Aro = new Color32(14, 16, 14, 255);

        private void Preparar()
        {
            _tex = new Texture2D(Tam, Tam, TextureFormat.RGBA32, false) { name = "ArqRadarAviao", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _base = new Color32[Tam * Tam];
            _desligado = new Color32[Tam * Tam];
            _px = new Color32[Tam * Tam];
            _ang = new byte[Tam * Tam];
            for (int y = 0; y < Tam; y++)
                for (int x = 0; x < Tam; x++)
                {
                    int i = y * Tam + x;
                    float dx = x - Centro, dy = y - Centro, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dx, dy) / (Mathf.PI * 2f);
                    if (a < 0f) a += 1f;
                    _ang[i] = (byte)(Mathf.FloorToInt(a * 256f) & 255);
                    if (d > Raio + 1f) { _base[i] = Aro; _desligado[i] = Aro; continue; }
                    var c = Color32.Lerp(Fundo0, Fundo1, (d / Raio) * (d / Raio));
                    // aneis a 1/3 e 2/3 do alcance e a borda, cruz fraca
                    float anel = Mathf.Min(Mathf.Abs(d - Raio / 3f), Mathf.Min(Mathf.Abs(d - Raio * 2f / 3f), Mathf.Abs(d - Raio + 1f)));
                    if (anel < 1.2f) c = Color32.Lerp(c, Anel, 1f - anel / 1.2f);
                    else if (Mathf.Abs(dx) < 0.7f || Mathf.Abs(dy) < 0.7f) c = Color32.Lerp(c, Cruz, 0.7f);
                    _base[i] = c;
                    _desligado[i] = Color32.Lerp(c, new Color32(3, 10, 9, 255), 0.8f);
                }
            _tex.SetPixels32(_desligado);
            _tex.Apply(false);
            _ligadoAnt = false;
        }

        // ------------------------------------------------------------------ quadro

        private void Update()
        {
            if (!_aviao || _tex == null) return;
            // o radar do jogo (clone do radar do barco) manda: a telinha desenhada aqui so fica de reserva
            RadarDoJogo();
            if (_ui) return;
            var cam = Player.LocalPlayer ? Player.LocalPlayer.Camera.CamTransform : null;
            if (!cam || (cam.position - transform.position).sqrMagnitude > 45f * 45f) return;
            if (Time.time < _prox) return;
            _prox = Time.time + 1f / 15f;

            bool ligado = _aviao.Motor || _aviao.Piloto != AviaoRede.Ninguem;
            if (!ligado)
            {
                if (_ligadoAnt) { _tex.SetPixels32(_desligado); _tex.Apply(false); }
                _ligadoAnt = false;
                return;
            }
            _ligadoAnt = true;

            // varredura: uma volta a cada 4 s (como o radar do barco)
            _varreAnt = _varre;
            _varre = (Time.time * 0.25f) % 1f;
            System.Array.Copy(_base, _px, _px.Length);
            int sv = Mathf.FloorToInt(_varre * 256f) & 255;
            for (int i = 0; i < _px.Length; i++)
            {
                int dlt = (sv - _ang[i]) & 255;
                if (dlt > 70) continue;
                var p = _px[i];
                if (p.r == Aro.r && p.g == Aro.g && p.b == Aro.b) continue;
                float k = dlt < 2 ? 1f : Mathf.Exp(-dlt / 16f) * 0.55f;
                _px[i] = new Color32((byte)Mathf.Min(255, p.r + 40 * k), (byte)Mathf.Min(255, p.g + 170 * k), (byte)Mathf.Min(255, p.b + 110 * k), 255);
            }

            var (o, r) = _aviao.PoseVisual();
            var fr = r * Vector3.forward; fr.y = 0f;
            if (fr.sqrMagnitude < 1e-4f) fr = Vector3.forward;
            fr.Normalize();
            var di = new Vector3(fr.z, 0f, -fr.x);
            float escala = Raio / Alcances[Mathf.Clamp(Zoom, 0, Alcances.Length - 1)];

            // pista de gelo da Geleira (traco claro)
            if (AviaoMissao.Pista(out var pIni, out var pFim))
            {
                var a = Para(pIni - o, di, fr, escala); var b = Para(pFim - o, di, fr, escala);
                if (a.sqrMagnitude < Raio * Raio && b.sqrMagnitude < Raio * Raio) Linha(a, b, new Color32(200, 236, 255, 255), 1.4f);
            }
            // ilhas (jogo e mod)
            foreach (var s in OpenWorld.All)
            {
                if (s == null || !s.Island) continue;
                Color cor = s.Build != null ? s.Build.Def.DotColor : s.IsMini ? new Color(0.8f, 0.85f, 1f) : new Color(0.93f, 0.9f, 0.68f);
                Ponto(s.Id + (s.IsMini ? 1000 : 0), s.Pos - o, di, fr, escala, cor, s.IsMini ? 3f : 4.6f, true);
            }
            // barco do jogo e os outros jogadores (quem nao esta no aviao)
            var barco = BoatManager.Boat;
            if (barco && barco.VisualBoat) Quadrado(Para(barco.VisualBoat.position - o, di, fr, escala), new Color32(255, 150, 60, 255), 2f);
            foreach (var p in PlayerManager.OtherPlayers)
            {
                if (!p || !p.Transform || System.Array.IndexOf(_aviao.Lugares, p.ObjectId) >= 0) continue;
                var q = Para(p.Transform.position - o, di, fr, escala);
                if (q.sqrMagnitude < (Raio - 4f) * (Raio - 4f)) Circulo(q, 1.8f, new Color32(235, 245, 255, 255));
            }
            // destino marcado na carta: ponto (no alcance) ou seta na borda, e a distancia
            Vector3? destino = QaDestino;
            if (!destino.HasValue && Destino != null) { try { destino = Destino(); } catch { destino = null; } }
            if (destino.HasValue)
            {
                var amarelo = new Color32(255, 214, 64, 255);
                var rel = destino.Value - o; rel.y = 0f;
                var q = Para(rel, di, fr, escala);
                if (q.magnitude <= Raio - 10f)
                {
                    for (float f = 0.12f; f < 0.95f; f += 0.12f) Circulo(q * f, 1f, new Color32(200, 168, 50, 255));
                    Losango(q, 5.5f, amarelo);
                }
                else
                {
                    var dq = q.normalized;
                    Triangulo(dq * (Raio - 12f), dq, 9f, amarelo);
                    for (float f = 0.15f; f < 0.8f; f += 0.13f) Circulo(dq * (Raio * f), 1f, new Color32(200, 168, 50, 255));
                }
                float dist = rel.magnitude;
                string dtxt = dist < 1000f ? Mathf.RoundToInt(dist / 10f) * 10 + "m" : (dist / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + "km";
                Texto(dtxt, new Vector2(0f, -Raio + 38f), amarelo, 2);
            }
            // norte na borda
            var norte = new Vector2(Vector3.Dot(Vector3.forward, di), Vector3.Dot(Vector3.forward, fr));
            var pn = norte.normalized * (Raio - 9f);
            Triangulo(pn, norte.normalized, 6f, new Color32(255, 92, 80, 255));
            Texto("N", pn - norte.normalized * 13f, new Color32(255, 120, 105, 255), 2);
            // o aviao no centro
            Triangulo(Vector2.zero, Vector2.up, 9.5f, new Color32(2, 12, 10, 255));
            Triangulo(Vector2.zero, Vector2.up, 8f, new Color32(255, 244, 205, 255));
            // alcance embaixo
            float alc = Alcances[Mathf.Clamp(Zoom, 0, Alcances.Length - 1)];
            string txt = alc < 1000f ? Mathf.RoundToInt(alc) + "m" : (alc / 1000f).ToString(alc % 1000f == 0 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + "km";
            Texto(txt, new Vector2(0f, -Raio + 18f), new Color32(120, 210, 170, 255), 2);

            _tex.SetPixels32(_px);
            _tex.Apply(false);
        }

        // ------------------------------------------------------------------ radar do jogo (o mesmo do barco)

        /// <summary>O RadarUI clonado do barco que esta no painel do aviao (o patch do Rotate usa o rumo do aviao).</summary>
        internal static RadarUI UiAviao;
        private RadarUI _ui;
        private float _proxTentativa;
        private bool _uiLigado;
        internal static bool QaLigar;   // teste: liga sem ninguem sentado

        /// <summary>
        /// Clona o radar do barco (o mesmo objeto com RadarUI que o barco liga quando o radar e comprado) e monta no
        /// painel, centrado na moldura do Astra e virado para o piloto. Por ser um RadarUI do jogo ganha os pontos das
        /// ilhas do mod (RadarPatch), o Radar Nautico e a seta do destino. Liga com alguem local sentado no aviao.
        /// </summary>
        private void RadarDoJogo()
        {
            if (!_ui)
            {
                if (Time.time < _proxTentativa) return;
                _proxTentativa = Time.time + 2f;
                try { Clonar(); }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] radar do jogo: " + e.Message); }
                if (!_ui) return;
            }
            bool on = (AviaoPiloto.Dentro || QaLigar) && Player.LocalPlayer;
            if (on != _uiLigado)
            {
                _uiLigado = on;
                _ui.ToggleIsOn(on, false);
            }
            // zoom como no barco: botao esquerdo aproxima, direito afasta (segurando)
            var mouse = UnityEngine.InputSystem.Mouse.current;
            bool entrada = on && AviaoPiloto.Dentro && mouse != null && Player.LocalPlayer && !Player.LocalPlayer.BlockInputs;
            _ui.ToggleIsZoomingIn(entrada && mouse.leftButton.isPressed);
            _ui.ToggleIsZoomingOut(entrada && mouse.rightButton.isPressed);
        }

        private void Clonar()
        {
            var barco = BoatManager.Boat;
            if (!barco) return;
            var holder = ArquipelagoPerdido.Util.R.Get<GameObject>(typeof(Boat), barco, "_radarHolder");
            var ui = ArquipelagoPerdido.Util.R.Get<RadarUI>(typeof(Boat), barco, "_radar");
            if (!ui) return;
            var fonte = holder && ui.transform.IsChildOf(holder.transform) ? holder : ui.gameObject;
            var m = _aviao.Modelo;
            var c = m.Marca("radar_centro", Vector3.zero);
            var cima = m.Marca("radar_cima", Vector3.zero) - c;
            var dir = m.Marca("radar_direita", Vector3.zero) - c;
            float raio = cima.magnitude;
            var u = cima.normalized;
            var rr = (dir - Vector3.Dot(dir, u) * u).normalized;
            var n = Vector3.Cross(rr, u).normalized;
            var olho = m.Marca("olho_piloto", c + Vector3.back);
            if (Vector3.Dot(n, olho - c) < 0f) n = -n;

            // clona debaixo de um pai desligado: o Awake do RadarUI so roda depois de montado
            var tmp = new GameObject("ArqRadarTmp");
            tmp.SetActive(false);
            var clone = Instantiate(fonte, tmp.transform);
            clone.name = "ArqRadarDoBarco";
            clone.SetActive(true);
            var cui = clone.GetComponentInChildren<RadarUI>(true);
            if (!cui) { Destroy(tmp); return; }
            // o que o mod pendurou no radar do barco (pontos das ilhas do mod, seta, barco/aviao) sai: o Awake do clone
            // e os patches poem de novo, registrados neste RadarUI
            foreach (var t in clone.GetComponentsInChildren<Transform>(true))
                if (t && t != clone.transform && t.name.StartsWith("Arq")) DestroyImmediate(t.gameObject);
            foreach (var col in clone.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var it in clone.GetComponentsInChildren<Interactable>(true)) Destroy(it);
            foreach (var au in clone.GetComponentsInChildren<AudioSource>(true)) au.enabled = false;
            ArquipelagoPerdido.Util.R.Set(typeof(RadarUI), cui, "_useBoatRotation", false);
            // a caixa 3D do radar do barco sai (a moldura e a do Astra); fica so a tela (Canvas)
            var canvas = cui.GetComponentInParent<Canvas>(true) ?? clone.GetComponentInChildren<Canvas>(true);
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
                if (!canvas || !r.transform.IsChildOf(canvas.transform)) r.enabled = false;
            // o fundo retangular da tela do barco passaria da abertura redonda da moldura
            var fundo = clone.transform.Find("MapCanvas/ScreenBackground");
            if (fundo && fundo.GetComponent<UnityEngine.UI.Graphic>()) fundo.GetComponent<UnityEngine.UI.Graphic>().enabled = false;

            // tamanho e lugar: o disco do mapa (pai do _mapRotation) do tamanho da abertura, virado para o piloto
            var mapa = ArquipelagoPerdido.Util.R.Get<RectTransform>(typeof(RadarUI), cui, "_mapRotation");
            var disco = mapa && mapa.parent is RectTransform pr ? pr : (mapa ? mapa : cui.transform as RectTransform);
            var raiz = clone.transform;
            raiz.SetParent(m.Raiz.transform, true);
            raiz.localPosition = Vector3.zero;
            raiz.localRotation = Quaternion.identity;
            raiz.localScale = Vector3.one;
            if (disco)
            {
                float larg = Mathf.Max(1e-4f, Mathf.Min(disco.rect.width, disco.rect.height) * disco.lossyScale.x / m.Raiz.transform.lossyScale.x);
                raiz.localScale = Vector3.one * (raio * 2f * 0.98f / larg);
                var alvoRot = m.Raiz.transform.rotation * Quaternion.LookRotation(-n, u);
                var relRot = Quaternion.Inverse(raiz.rotation) * disco.rotation;
                raiz.rotation = alvoRot * Quaternion.Inverse(relRot);
                var centroAgora = disco.TransformPoint(disco.rect.center);
                raiz.position += m.Raiz.transform.TransformPoint(c + n * 0.003f) - centroAgora;
            }
            Destroy(tmp);
            foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = m.Raiz.layer;
            _ui = cui;
            UiAviao = cui;
            _uiLigado = true;
            _ui.ToggleIsOn(false, false);
            _uiLigado = false;
            if (_tela) _tela.enabled = false;
            Plugin.L.LogInfo($"[aviao] radar do barco clonado no painel ({fonte.name}, disco {(disco ? disco.name : "-")}, escala {raiz.localScale.x:0.####})");
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<RadarUI, float> RCurRot = HarmonyLib.AccessTools.FieldRefAccess<RadarUI, float>("_curRot");
        private static readonly HarmonyLib.AccessTools.FieldRef<RadarUI, float> RCurRadarRot = HarmonyLib.AccessTools.FieldRefAccess<RadarUI, float>("_curRadarRot");
        private static readonly HarmonyLib.AccessTools.FieldRef<RadarUI, float> RRotSpeed = HarmonyLib.AccessTools.FieldRefAccess<RadarUI, float>("_radarRotSpeed");
        private static readonly HarmonyLib.AccessTools.FieldRef<RadarUI, Vector2> RSweep = HarmonyLib.AccessTools.FieldRefAccess<RadarUI, Vector2>("_radarSweepDir");
        private static readonly HarmonyLib.AccessTools.FieldRef<RadarUI, RectTransform> RMapa = HarmonyLib.AccessTools.FieldRefAccess<RadarUI, RectTransform>("_mapRotation");

        /// <summary>O radar do painel gira pelo rumo do aviao (o do barco usa o barco; o do mapa, a camera).</summary>
        [HarmonyLib.HarmonyPatch(typeof(RadarUI), "Rotate")]
        private static class GiraPeloAviao
        {
            private static bool Prefix(RadarUI __instance)
            {
                if (!UiAviao || __instance != UiAviao || !Aviao.Instancia) return true;
                float y = Aviao.Instancia.transform.eulerAngles.y;
                ref float cur = ref RCurRot(__instance);
                if (y != cur)
                {
                    ShaderManager.UpdatePlayerRotation(y);
                    var mapa = RMapa(__instance);
                    if (mapa) mapa.localRotation = Quaternion.Euler(0f, 0f, y);
                }
                cur = y;
                ref float rr = ref RCurRadarRot(__instance);
                rr += RRotSpeed(__instance) * Time.deltaTime;
                ShaderManager.UpdateRadarRotation(rr);
                float f = -rr * 2f * Mathf.PI;
                RSweep(__instance) = new Vector2(-Mathf.Sin(f), Mathf.Cos(f));
                return false;
            }
        }

        /// <summary>Mundo (relativo ao aviao) -> pixels relativos ao centro (nariz para cima).</summary>
        private static Vector2 Para(Vector3 rel, Vector3 di, Vector3 fr, float escala) =>
            new Vector2(Vector3.Dot(rel, di), Vector3.Dot(rel, fr)) * escala;

        private void Ponto(int chave, Vector3 rel, Vector3 di, Vector3 fr, float escala, Color cor, float raio, bool ping)
        {
            var q = Para(rel, di, fr, escala);
            bool fora = q.magnitude > Raio - 7f;
            if (fora) q = q.normalized * (Raio - 7f);
            // acende quando a varredura passa por cima e apaga devagar
            float a = Mathf.Atan2(q.x, q.y) / (Mathf.PI * 2f);
            if (a < 0f) a += 1f;
            bool passou = _varreAnt <= _varre ? a > _varreAnt && a <= _varre : a > _varreAnt || a <= _varre;
            if (passou)
            {
                _ping[chave] = Time.time;
                if (!fora && AviaoPiloto.Lugar >= 0) AudioManager.PlayClipAt("RadarPing", transform.position, false, AudioDistance.VeryShort, 0.05f);
            }
            float t = _ping.TryGetValue(chave, out var tp) ? Time.time - tp : 99f;
            float brilho = (fora ? 0.45f : 0.6f) + (fora ? 0.25f : 0.4f) * Mathf.Exp(-t / 1.6f);
            var c = new Color32((byte)(cor.r * 255f * brilho), (byte)(cor.g * 255f * brilho), (byte)(cor.b * 255f * brilho), 255);
            float rr = fora ? raio * 0.6f : raio;
            Circulo(q, rr + 1.3f, new Color32(2, 12, 10, 255));
            Circulo(q, rr, c);
        }

        // ------------------------------------------------------------------ desenho

        private void Pinta(int x, int y, Color32 c, float k)
        {
            if (x < 0 || y < 0 || x >= Tam || y >= Tam || k <= 0f) return;
            float dx = x - Centro, dy = y - Centro;
            if (dx * dx + dy * dy > Raio * Raio) return;
            int i = y * Tam + x;
            _px[i] = k >= 1f ? c : Color32.Lerp(_px[i], c, k);
        }

        private void Circulo(Vector2 q, float r, Color32 c)
        {
            float cx = Centro + q.x, cy = Centro + q.y;
            int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1), y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    Pinta(x, y, c, Mathf.Clamp01(r + 0.5f - d));
                }
        }

        private void Quadrado(Vector2 q, Color32 c, float r)
        {
            if (q.sqrMagnitude > (Raio - 4f) * (Raio - 4f)) return;
            int cx = Mathf.RoundToInt(Centro + q.x), cy = Mathf.RoundToInt(Centro + q.y), h = Mathf.CeilToInt(r);
            for (int y = cy - h - 1; y <= cy + h + 1; y++)
                for (int x = cx - h - 1; x <= cx + h + 1; x++)
                    Pinta(x, y, Mathf.Abs(x - cx) <= h && Mathf.Abs(y - cy) <= h ? c : new Color32(2, 12, 10, 255), 1f);
        }

        private void Linha(Vector2 a, Vector2 b, Color32 c, float larg)
        {
            float len = (b - a).magnitude;
            int n = Mathf.Max(2, Mathf.CeilToInt(len * 2f));
            for (int i = 0; i <= n; i++) Circulo(Vector2.Lerp(a, b, i / (float)n), larg * 0.5f, c);
        }

        /// <summary>Triangulo cheio apontando para 'dir', com a ponta a 'tam' do centro dele.</summary>
        private void Triangulo(Vector2 q, Vector2 dir, float tam, Color32 c)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector2.up;
            var lado = new Vector2(dir.y, -dir.x);
            Vector2 p0 = q + dir * tam, p1 = q - dir * tam * 0.7f + lado * tam * 0.75f, p2 = q - dir * tam * 0.7f - lado * tam * 0.75f;
            int x0 = Mathf.FloorToInt(Centro + Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x))) - 1, x1 = Mathf.CeilToInt(Centro + Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x))) + 1;
            int y0 = Mathf.FloorToInt(Centro + Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y))) - 1, y1 = Mathf.CeilToInt(Centro + Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y))) + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x - Centro, y - Centro);
                    float e0 = Aresta(p0, p1, p), e1 = Aresta(p1, p2, p), e2 = Aresta(p2, p0, p);
                    float dentro = Mathf.Min(e0, Mathf.Min(e1, e2));
                    Pinta(x, y, c, Mathf.Clamp01(dentro + 0.5f));
                }
        }

        private void Losango(Vector2 q, float r, Color32 c)
        {
            int x0 = Mathf.FloorToInt(Centro + q.x - r - 2), x1 = Mathf.CeilToInt(Centro + q.x + r + 2);
            int y0 = Mathf.FloorToInt(Centro + q.y - r - 2), y1 = Mathf.CeilToInt(Centro + q.y + r + 2);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Abs(x - Centro - q.x) + Mathf.Abs(y - Centro - q.y);
                    if (d <= r + 1.5f) Pinta(x, y, d <= r ? c : new Color32(2, 12, 10, 255), Mathf.Clamp01(r + 2f - d));
                }
        }

        private static float Aresta(Vector2 a, Vector2 b, Vector2 p)
        {
            var e = b - a;
            float l = e.magnitude;
            return l < 1e-5f ? -1f : ((p.x - a.x) * e.y - (p.y - a.y) * e.x) / l;
        }

        // fonte de 3x5 (5x5 para m e N), linhas de cima para baixo
        private static readonly Dictionary<char, string[]> Fonte = new Dictionary<char, string[]>
        {
            ['0'] = new[] { "111", "101", "101", "101", "111" }, ['1'] = new[] { "010", "110", "010", "010", "111" },
            ['2'] = new[] { "111", "001", "111", "100", "111" }, ['3'] = new[] { "111", "001", "111", "001", "111" },
            ['4'] = new[] { "101", "101", "111", "001", "001" }, ['5'] = new[] { "111", "100", "111", "001", "111" },
            ['6'] = new[] { "111", "100", "111", "101", "111" }, ['7'] = new[] { "111", "001", "001", "001", "001" },
            ['8'] = new[] { "111", "101", "111", "101", "111" }, ['9'] = new[] { "111", "101", "111", "001", "111" },
            [','] = new[] { "0", "0", "0", "1", "1" }, ['k'] = new[] { "100", "101", "110", "110", "101" },
            ['m'] = new[] { "00000", "11110", "10101", "10101", "10101" }, ['N'] = new[] { "10001", "11001", "10101", "10011", "10001" },
        };

        /// <summary>Texto centrado em q (pixels relativos ao centro), com sombra.</summary>
        private void Texto(string s, Vector2 q, Color32 c, int esc)
        {
            int larg = 0;
            foreach (var ch in s) larg += (Fonte.TryGetValue(ch, out var g) ? g[0].Length : 3) + 1;
            larg = (larg - 1) * esc;
            int x0 = Mathf.RoundToInt(Centro + q.x - larg * 0.5f), y0 = Mathf.RoundToInt(Centro + q.y + 2.5f * esc);
            var sombra = new Color32(2, 12, 10, 255);
            for (int passo = 0; passo < 2; passo++)
            {
                int x = x0 + (passo == 0 ? 1 : 0);
                int yb = y0 - (passo == 0 ? 1 : 0);
                foreach (var ch in s)
                {
                    if (!Fonte.TryGetValue(ch, out var g)) { x += 4 * esc; continue; }
                    for (int ly = 0; ly < 5; ly++)
                        for (int lx = 0; lx < g[ly].Length; lx++)
                            if (g[ly][lx] == '1')
                                for (int sy = 0; sy < esc; sy++)
                                    for (int sx = 0; sx < esc; sx++)
                                        Pinta(x + lx * esc + sx, yb - ly * esc - sy, passo == 0 ? sombra : c, 1f);
                    x += (g[0].Length + 1) * esc;
                }
            }
        }

        private void OnDestroy()
        {
            if (_tex) Destroy(_tex);
            if (_tela && _tela.sharedMaterial) Destroy(_tela.sharedMaterial);
        }
    }
}
