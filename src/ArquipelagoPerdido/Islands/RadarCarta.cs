using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArquipelagoPerdido.Islands
{
    /// <summary>
    /// Carta do Radar Nautico (complemento do zip, so a DLL; descompilado em decomp/radar). Os patches saem daqui, sem
    /// mexer na DLL, e so no Start do plugin: o radar carrega depois deste, entao no Awake o tipo dele ainda nao existe.
    ///  - M so abre a carta para quem tem um radar: o item Radar (Map) na mao ou na barra, guardado na mochila que
    ///    carrega, o barco com o radar comprado (pilotando ou a bordo) ou dentro do aviao. Sem radar, M avisa no chat e
    ///    continua sem dar dinheiro (o proprio radar segura o atalho do MoneyManager). A dica "[M] CARTA" do canto
    ///    tambem some sem radar. O radar so abre a carta no quadro em que closedFrame != quadro: e por ai que se segura.
    ///  - Mochila no cliente: o conteudo e do anfitriao. Quem abriu a mochila ja sabe (cada BagUpdate traz os itens);
    ///    senao M pergunta (Backpack.PeekRadar) e a carta abre quando a resposta chega.
    ///  - O aviao e o barco aparecem na carta com icone proprio (art/radar/aviao.png e barco.png, do Astra), girando com
    ///    o rumo; os outros jogadores ganham o nome; na Geleira ampliada, a oficina e a pista ganham nome. Dentro do
    ///    aviao a seta "voce" vira o aviao e o rumo e o do aviao.
    /// </summary>
    internal static class RadarCarta
    {
        private const string RadarGuid = "local.howtofish.radarnautico";

        private static object chart;
        private static FieldInfo fOpen, fClosed, fMap, fCenter, fZoom, fUnit, fArrow, fHeading, fTarget;
        private static PropertyInfo pHelmArrow;
        private static MethodInfo mShow, mClose, mBadge, mOnGui;
        private static Texture2D seta, aviaoTex, barcoTex;
        private static bool arteLida;
        private static bool falhou;

        private static bool pendente, viaMochila, livre;
        private static float pendenteAte, proximoAviso, proximaVigia;

        /// <summary>QA: quantas vezes o aviso saiu, quando os icones foram desenhados e um M de mentira.</summary>
        internal static int Avisos;
        internal static int QuadroAviao = -1, QuadroBarco = -1, Nomes;
        internal static bool QaM;

        internal static bool Pronta => chart != null;
        internal static bool Aberta => chart != null && (bool)fOpen.GetValue(chart);

        /// <summary>Destino marcado na carta (x, z do mundo), ou null. Ver RadarDestino.</summary>
        internal static Vector2? Alvo => chart != null && fTarget != null ? (Vector2?)fTarget.GetValue(chart) : null;

        /// <summary>A seta amarela do leme do radar (Chart.HelmArrow), para a mesma seta no aviao.</summary>
        internal static Sprite SetaLeme => pHelmArrow?.GetValue(null) as Sprite;

        internal static void QaAlvo(Vector2? alvo) { if (chart != null && fTarget != null) fTarget.SetValue(chart, alvo); }

        internal static void Install()
        {
            try
            {
                if (!Chainloader.PluginInfos.TryGetValue(RadarGuid, out var info) || !info.Instance || !info.Instance.enabled) return;
                var t = info.Instance.GetType();
                var recv = AccessTools.TypeByName("RadarNautico.Receiver");
                fOpen = AccessTools.Field(t, "open");
                fClosed = AccessTools.Field(t, "closedFrame");
                fMap = AccessTools.Field(t, "map");
                fCenter = AccessTools.Field(t, "center");
                fZoom = AccessTools.Field(t, "zoom");
                fUnit = AccessTools.Field(t, "unit");
                fArrow = AccessTools.Field(t, "boat");
                fTarget = AccessTools.Field(t, "target");
                pHelmArrow = AccessTools.Property(t, "HelmArrow");
                fHeading = recv != null ? AccessTools.Field(recv, "Heading") : null;
                mShow = AccessTools.Method(t, "Show");
                mClose = AccessTools.Method(t, "Close");
                mBadge = AccessTools.Method(t, "Badge");
                mOnGui = AccessTools.Method(t, "OnGUI");
                var late = AccessTools.Method(t, "LateUpdate");
                var drawMap = AccessTools.Method(t, "DrawMap");
                var frame = AccessTools.Method(t, "DrawFrame");
                if (fOpen == null || fClosed == null || mShow == null || mClose == null || late == null)
                {
                    Plugin.L.LogWarning("[radar] Radar Nautico de outra versao (sem open/closedFrame/Show/Close/LateUpdate): a carta abre sem radar");
                    return;
                }
                chart = info.Instance;
                seta = fArrow?.GetValue(chart) as Texture2D;

                var h = new Harmony(Plugin.Guid + ".carta");
                h.Patch(late, prefix: new HarmonyMethod(typeof(RadarCarta), nameof(AntesDoQuadro)));
                if (mOnGui != null) h.Patch(mOnGui, prefix: new HarmonyMethod(typeof(RadarCarta), nameof(AntesDoDesenho)));
                bool icones = drawMap != null && fMap != null && fCenter != null && fZoom != null;
                if (icones) h.Patch(drawMap, postfix: new HarmonyMethod(typeof(RadarCarta), nameof(DepoisDoMapa)));
                if (frame != null) h.Patch(frame, transpiler: new HarmonyMethod(typeof(RadarCarta), nameof(Rotulo)));
                mBox = AccessTools.Method(t, "Box", new[] { typeof(Rect), typeof(Color) });
                mLabel = AccessTools.Method(t, "Label");
                if (RadarNauticoFont.Trocada && mBadge != null && mBox != null && mLabel != null && mLabel.GetParameters().Length == 6)
                    h.Patch(mBadge, prefix: new HarmonyMethod(typeof(RadarCarta), nameof(EtiquetaLarga)));
                Plugin.L.LogInfo($"[radar] carta presa ao radar (icones {(icones ? "sim" : "nao")}, aviao {(AviaoTex ? "sim" : "nao")}, barco {(BarcoTex ? "sim" : "nao")})");
            }
            catch (Exception e)
            {
                chart = null;
                Plugin.L.LogError("[radar] carta: " + e);
            }
        }

        /// <summary>Icones do Astra (art/radar), lidos uma vez; tambem servem ao radar pequeno (RadarVeiculos).</summary>
        internal static Texture2D AviaoTex { get { LerArte(); return aviaoTex; } }
        internal static Texture2D BarcoTex { get { LerArte(); return barcoTex; } }

        private static void LerArte()
        {
            if (arteLida) return;
            arteLida = true;
            try { aviaoTex = Arte("aviao"); barcoTex = Arte("barco"); }
            catch (Exception e) { Plugin.L.LogWarning("[radar] icones: " + e.Message); }
        }

        private static Texture2D Arte(string nome)
        {
            var path = Path.Combine(Plugin.Dir, "art", "radar", nome + ".png");
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!Png(tex, File.ReadAllBytes(path))) { UnityEngine.Object.Destroy(tex); return null; }
            tex.name = "arq_" + nome;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            return tex;
        }

        // o LoadImage(byte[]) por reflexao, como o proprio radar faz: a sobrecarga com ReadOnlySpan nao compila na BCL do jogo
        private static readonly MethodInfo LoadImage =
            typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });

        internal static bool Png(Texture2D tex, byte[] bytes) => (bool)LoadImage.Invoke(null, new object[] { tex, bytes, true });

        // ------------------------------------------------------------------ quem tem radar

        private static bool IsRadar(Item it) => it && it is Map;

        /// <summary>Radar que o jogador local tem sem perguntar a ninguem: mao, barra, barco com radar ou aviao.</summary>
        internal static bool RadarLocal(Player p, out string onde)
        {
            onde = null;
            if (!p) return false;
            if (p.Holding && IsRadar(p.Holding.HeldItem)) { onde = "mao"; return true; }
            if (p.Inventory)
                foreach (var slot in p.Inventory._items)
                    if (IsRadar(slot.Value)) { onde = "barra"; return true; }
            var barco = BoatManager.Boat;
            if (barco && barco.BoatRadarUnlocked && (Boat.IsDrivingLocally || (p.Movement && p.Movement.OnBoat))) { onde = "barco"; return true; }
            if (AviaoPiloto.Dentro) { onde = "aviao"; return true; }
            return false;
        }

        private static int quadroVisto = -1;
        private static bool? temVisto;
        private static string ondeVisto;

        /// <summary>Tem radar agora (null = so a mochila pode ter, e o anfitriao ainda nao respondeu). Uma conta por quadro.</summary>
        internal static bool? TemRadar(Player p, out string onde)
        {
            if (quadroVisto == Time.frameCount && p == Player.LocalPlayer) { onde = ondeVisto; return temVisto; }
            bool? tem;
            if (RadarLocal(p, out onde)) tem = true;
            else
            {
                tem = Backpack.CarriesRadar();
                if (tem == true) onde = "mochila";
            }
            if (p == Player.LocalPlayer) { quadroVisto = Time.frameCount; temVisto = tem; ondeVisto = onde; }
            return tem;
        }

        internal static void QaEsquecer() => quadroVisto = -1;

        /// <summary>As mesmas condicoes em que a carta abriria com M (Chart.LateUpdate).</summary>
        private static bool PodeAbrir(Player p) =>
            p && p.Transform && IslandManager.IsInitialized && OnlineIslandManager.Instance && !IslandManager.IsLoading &&
            !p.Dying.IsDead && !PauseManager.IsPaused && !PlayerThinking.IsThinking && !ChatManager.IsTyping &&
            !ChatManager.IsTypingDelayed && !SelfDrivingBoat.IsDriving && !p.BlockInputs;

        private static void Avisar()
        {
            Avisos++;
            if (Time.unscaledTime < proximoAviso) return;
            proximoAviso = Time.unscaledTime + 1.5f;
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            ChatManager.ChatMessage(ModText.Pick("Você precisa de um radar para abrir a carta.", "You need a radar to open the chart."));
        }

        // ------------------------------------------------------------------ trava do M (prefixo do Chart.LateUpdate)

        private static void AntesDoQuadro()
        {
            try { Quadro(); }
            catch (Exception e)
            {
                if (falhou) return;
                falhou = true;
                Plugin.L.LogWarning("[radar] trava da carta: " + e);
            }
        }

        private static void Quadro()
        {
            var p = Player.LocalPlayer;
            if ((bool)fOpen.GetValue(chart))
            {
                pendente = QaM = false;
                if (!livre) Vigiar(p);
                return;
            }
            livre = false;
            if (pendente)
            {
                // cliente: esperando o anfitriao dizer o que tem na mochila
                var bolsa = Backpack.CarriesRadar();
                if (bolsa == true || bolsa == false || Time.unscaledTime > pendenteAte)
                {
                    pendente = false;
                    if (!PodeAbrir(p)) return;
                    if (bolsa == true) { viaMochila = true; mShow.Invoke(chart, null); }
                    else Avisar();
                    return;
                }
            }
            var kb = Keyboard.current;
            bool apertou = QaM || (kb != null && kb.mKey.wasPressedThisFrame && !kb.ctrlKey.isPressed);
            bool qa = QaM;
            QaM = false;
            if (!apertou || (int)fClosed.GetValue(chart) == Time.frameCount || !PodeAbrir(p)) return;

            var tem = TemRadar(p, out string onde);
            if (tem == true)
            {
                viaMochila = onde == "mochila";
                if (qa) mShow.Invoke(chart, null); // o M de mentira nao chega no teclado que o radar le
                return;                            // senao o proprio radar abre neste quadro
            }
            fClosed.SetValue(chart, Time.frameCount); // segura o M deste quadro
            if (tem == null)
            {
                Backpack.PeekRadar();
                pendente = true;
                pendenteAte = Time.unscaledTime + 2.5f;
                return;
            }
            Avisar();
        }

        /// <summary>Carta aberta e o radar sumiu (bateu o aviao, largou a mochila...): fecha.</summary>
        private static void Vigiar(Player p)
        {
            if (Time.unscaledTime < proximaVigia) return;
            proximaVigia = Time.unscaledTime + 0.5f;
            if (!p || RadarLocal(p, out _)) return;
            var bolsa = Backpack.CarriesRadar();
            if (bolsa == true || (bolsa == null && viaMochila)) return;
            mClose.Invoke(chart, null);
            Plugin.L.LogInfo("[radar] carta fechada: o radar nao esta mais com o jogador");
        }

        // ------------------------------------------------------------------ desenho

        /// <summary>Prefixo do Chart.OnGUI: sem radar, nem a dica do canto; no aviao, a seta vira o aviao.</summary>
        private static bool AntesDoDesenho()
        {
            try
            {
                if (Event.current.type != EventType.Repaint) return true;
                var p = Player.LocalPlayer;
                if (!(bool)fOpen.GetValue(chart)) return TemRadar(p, out _) == true;
                bool aviao = AviaoPiloto.Dentro && AviaoTex;
                if (fArrow != null && seta) fArrow.SetValue(chart, aviao ? AviaoTex : seta);
                if (aviao && fHeading != null)
                {
                    var unit = fUnit?.GetValue(chart);
                    if (unit != null) fHeading.SetValue(unit, Aviao.Instancia.transform.eulerAngles.y);
                }
            }
            catch (Exception e)
            {
                if (!falhou) { falhou = true; Plugin.L.LogWarning("[radar] desenho da carta: " + e); }
            }
            return true;
        }

        /// <summary>No cabecalho da carta, "VOCE" vira "AVIAO" dentro do aviao.</summary>
        private static IEnumerable<CodeInstruction> Rotulo(IEnumerable<CodeInstruction> codigo)
        {
            bool trocou = false;
            foreach (var c in codigo)
            {
                if (c.opcode == OpCodes.Ldstr && c.operand is string s && s == "VOCÊ")
                {
                    trocou = true;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RadarCarta), nameof(Quem))).MoveLabelsFrom(c);
                    continue;
                }
                yield return c;
            }
            if (!trocou) Plugin.L.LogWarning("[radar] cabecalho da carta sem \"VOCÊ\": fica como esta");
        }

        private static string Quem() => AviaoPiloto.Dentro ? "AVIÃO" : "VOCÊ";

        private static MethodInfo mBox, mLabel;

        /// <summary>
        /// Chart.Badge mede a etiqueta em 0,57 da letra (Consolas). Com a fonte trocada no Linux (Courier New, 0,6) os
        /// nomes saiam cortados nas pontas ("Ilha do Vulcãc"): a mesma etiqueta, um pouco mais larga.
        /// </summary>
        private static bool EtiquetaLarga(object __instance, Vector2 pos, string value, int size, Color color)
        {
            try
            {
                float w = value.Length * size * 0.63f + 16f, hgt = size + 6;
                var r = new Rect(pos.x - w / 2f, pos.y - hgt / 2f, w, hgt);
                mBox.Invoke(null, new object[] { r, new Color(0.01f, 0.09f, 0.07f, 0.88f) });
                mLabel.Invoke(__instance, new object[] { r, value, size, color, TextAnchor.MiddleCenter, true });
                return false;
            }
            catch { return true; }
        }

        private static Rect map;
        private static Vector2 centro;
        private static float escala;

        private static Vector2 Projetar(Vector3 mundo) => map.center + new Vector2(mundo.x - centro.x, centro.y - mundo.z) * escala;

        private static void DepoisDoMapa()
        {
            try { Icones(); }
            catch (Exception e)
            {
                if (falhou) return;
                falhou = true;
                Plugin.L.LogWarning("[radar] icones da carta: " + e);
            }
        }

        /// <summary>Depois do DrawMap (fora do grupo dele, na escala da carta) e antes da seta do jogador e da moldura.</summary>
        private static void Icones()
        {
            map = (Rect)fMap.GetValue(chart);
            centro = (Vector2)fCenter.GetValue(chart);
            escala = map.height / 3000f * (float)fZoom.GetValue(chart);
            var p = Player.LocalPlayer;
            var cor = GUI.color;
            var texto = new Color32(222, 255, 232, 255);
            try
            {
                // Geleira ampliada: onde ficam a oficina do Helio e a pista de gelo
                if (escala >= 1.6f && ModIslands.ById.TryGetValue(41, out var gel) && ModIslands.IsUnlocked(gel))
                {
                    var raiz = new Vector3(gel.WorldPos.x, 0f, gel.WorldPos.z);
                    Rotular(raiz + AviaoMissao.OficinaLocal + new Vector3(0f, 0f, -9f), ModText.Pick("Oficina do Hélio", "Helio's Workshop"), texto);
                    if (AviaoMissao.Pista(out var ini, out var fim))
                        Rotular((ini + fim) * 0.5f + Vector3.right * 14f, ModText.Pick("Pista de gelo", "Ice runway"), texto);
                }

                // o barco (menos quando o jogador esta nele: ai a seta ja e ele)
                var barco = BoatManager.Boat;
                bool noBarco = p && (Boat.IsDrivingLocally || (p.Movement && p.Movement.OnBoat));
                if (BarcoTex && barco && barco.VisualBoat && !noBarco)
                {
                    var rig = barco.VisualPhysicsRig ? barco.VisualPhysicsRig.transform : barco.VisualBoat;
                    if (Icone(BarcoTex, Projetar(barco.VisualBoat.position), rig.eulerAngles.y, 28f)) QuadroBarco = Time.frameCount;
                }

                // o aviao do Helio (dentro dele, a seta do jogador vira o aviao)
                var av = Aviao.Instancia;
                if (AviaoTex && av && !AviaoPiloto.Dentro)
                {
                    var (o, r) = av.PoseVisual();
                    if (Icone(AviaoTex, Projetar(o), r.eulerAngles.y, 34f)) QuadroAviao = Time.frameCount;
                }

                // nome dos outros jogadores (o ponto o radar ja desenha)
                if (mBadge != null)
                    foreach (var outro in PlayerManager.OtherPlayers)
                    {
                        if (!outro || !outro.Transform) continue;
                        var at = Projetar(outro.Transform.position);
                        if (!map.Contains(at)) continue;
                        string nome = string.IsNullOrEmpty(outro.SteamName) ? outro.name : outro.SteamName;
                        if (nome.Length > 16) nome = nome.Substring(0, 14) + "..";
                        mBadge.Invoke(chart, new object[] { at + new Vector2(0f, -20f), nome, 13, (Color)texto });
                        Nomes++;
                    }
            }
            finally { GUI.color = cor; }
        }

        private static void Rotular(Vector3 mundo, string texto, Color cor)
        {
            var at = Projetar(mundo);
            if (mBadge != null && map.Contains(at)) mBadge.Invoke(chart, new object[] { at, texto, 14, cor });
        }

        /// <summary>Icone girado pelo rumo (graus a partir do norte, sentido horario), como a seta do radar.</summary>
        private static bool Icone(Texture2D tex, Vector2 pos, float rumo, float tam)
        {
            if (!map.Contains(pos)) return false;
            var m = GUI.matrix;
            GUI.matrix = m * Matrix4x4.TRS(pos, Quaternion.Euler(0f, 0f, rumo), Vector3.one);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(-tam * 0.5f, -tam * 0.5f, tam, tam), tex);
            GUI.matrix = m;
            return true;
        }

        // ------------------------------------------------------------------ QA

        /// <summary>Abre ou fecha direto (QA), sem passar pela trava.</summary>
        internal static void QaFechar() { if (Aberta) mClose.Invoke(chart, null); }
        internal static void QaAbrir()
        {
            if (chart == null || Aberta) return;
            mShow.Invoke(chart, null);
            livre = true; // aberta pelo teste: a vigia nao fecha por falta de radar
        }

        /// <summary>A seta do jogador na carta esta com o icone do aviao.</summary>
        internal static bool QaSetaAviao() => fArrow != null && aviaoTex && fArrow.GetValue(chart) == (object)aviaoTex;

        internal static void QaVer(Vector2 centroMundo, float zoom)
        {
            if (chart == null) return;
            fCenter.SetValue(chart, centroMundo);
            fZoom.SetValue(chart, zoom);
        }

        /// <summary>Desenha a carta numa RenderTexture (a foto da tela sai vazia com a janela em segundo plano).</summary>
        internal static Texture2D QaFoto()
        {
            if (chart == null || mOnGui == null) return null;
            int w = Screen.width, h = Screen.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var antes = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                GL.Clear(true, true, new Color(0.02f, 0.05f, 0.05f, 1f));
                mOnGui.Invoke(chart, null);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
            }
            finally
            {
                RenderTexture.active = antes;
                RenderTexture.ReleaseTemporary(rt);
            }
            return tex;
        }
    }
}
