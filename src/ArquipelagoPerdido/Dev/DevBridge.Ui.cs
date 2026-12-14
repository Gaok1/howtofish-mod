using System;
using System.Collections;
using System.Linq;
using System.Text;
using ArquipelagoPerdido.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Leitura da interface do jogo (so DevMode):
    ///   ui_tree nome [profundidade]   arvore de um objeto de UI (inclui inativos): imagens, fontes, cores, tamanhos
    ///   ui_pausa on|off               abre/fecha o menu de pausa do jogo
    ///   ui_fala texto...              mostra o balao de fala de NPC do jogo na frente da camera
    ///   ui_olhar texto...             mostra o texto de "olhar para" do jogo
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Ui(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_banca": return QaBanca(a.Length > 1 ? a[1].ToLowerInvariant() : null);
                case "qa_banca_mapa": return QaBancaMapa();                case "ui_tree": return UiTree(a[1], a.Length > 2 ? int.Parse(a[2]) : 6);
                case "ui_pausa": PauseManager.TogglePause(a.Length < 2 || a[1] != "off"); return Nothing();
                case "ui_fala":
                {
                    var cam = Player.LocalPlayer.Camera.CamTransform;
                    var go = new GameObject("DevFala");
                    go.transform.position = cam.position + cam.forward * 3f + cam.up * .4f;
                    Object.Destroy(go, 8f);
                    PlayerUI.SetNpcText(string.Join(" ", a.Skip(1)), go.transform);
                    return Nothing();
                }
                case "ui_olhar":
                {
                    var cam = Player.LocalPlayer.Camera.CamTransform;
                    var go = new GameObject("DevOlhar");
                    go.transform.position = cam.position + cam.forward * 2f;
                    Object.Destroy(go, 8f);
                    PlayerUI.SetLookAtText(string.Join(" ", a.Skip(1)).Replace("\\n", "\n"), go.transform);
                    return Nothing();
                }
                default: return null;
            }
        }

        private static IEnumerator UiTree(string name, int depth)
        {
            var roots = Resources.FindObjectsOfTypeAll<RectTransform>()
                .Where(t => t.gameObject.scene.IsValid() && t.name.Equals(name, StringComparison.OrdinalIgnoreCase)).Take(3).ToList();
            if (roots.Count == 0) Log("  nada com esse nome");
            foreach (var r in roots)
            {
                var sb = new StringBuilder();
                Dump(r, 0, depth, sb);
                Log("  " + PathOf(r) + "\n" + sb);
            }
            yield break;
        }

        private static void Dump(RectTransform t, int level, int depth, StringBuilder sb)
        {
            var pad = new string(' ', level * 2 + 2);
            sb.Append(pad).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)")
                .Append($" pos={t.anchoredPosition} size={t.sizeDelta} anc={t.anchorMin}-{t.anchorMax} piv={t.pivot} sc={t.localScale}");
            foreach (var c in t.GetComponents<Component>())
            {
                switch (c)
                {
                    case Image im:
                        sb.Append($" | Image sprite={(im.sprite ? im.sprite.name + " " + im.sprite.rect.size + " border=" + im.sprite.border : "-")} type={im.type} ppu={im.pixelsPerUnitMultiplier} cor={Hex(im.color)} mat={(im.material ? im.material.name : "-")}");
                        break;
                    case TMP_Text tx:
                        sb.Append($" | TMP fonte={(tx.font ? tx.font.name : "-")} mat={(tx.fontSharedMaterial ? tx.fontSharedMaterial.name : "-")} tam={tx.fontSize} auto={tx.enableAutoSizing} cor={Hex(tx.color)} estilo={tx.fontStyle} alin={tx.alignment} espaco={tx.characterSpacing}/{tx.lineSpacing} texto=\"{Short(tx.text)}\"");
                        break;
                    case RectTransform _:
                    case CanvasRenderer _:
                        break;
                    case Canvas cv:
                        sb.Append($" | Canvas modo={cv.renderMode} ordem={cv.sortingOrder} escala={cv.scaleFactor}");
                        break;
                    case CanvasScaler cs:
                        sb.Append($" | Scaler {cs.uiScaleMode} ref={cs.referenceResolution} match={cs.matchWidthOrHeight}");
                        break;
                    case LayoutGroup lg:
                        sb.Append($" | {lg.GetType().Name} pad={lg.padding} alin={lg.childAlignment}" + (lg is HorizontalOrVerticalLayoutGroup h ? $" esp={h.spacing}" : ""));
                        break;
                    case Shadow sh:
                        sb.Append($" | {sh.GetType().Name} cor={Hex(sh.effectColor)} dist={sh.effectDistance}");
                        break;
                    default:
                        sb.Append(" | ").Append(c ? c.GetType().Name : "?");
                        break;
                }
            }
            sb.Append('\n');
            if (level >= depth) return;
            foreach (Transform ch in t)
                if (ch is RectTransform rt) Dump(rt, level + 1, depth, sb);
        }

        private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);
        private static string Short(string s) => s == null ? "" : (s.Length > 40 ? s.Substring(0, 40) + "…" : s).Replace("\n", "\\n");
    }
}
