using System;
using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Aviao do Helio (Geleira):
    ///  aviao_estado | aviao_liberar | aviao_zerar | aviao_penas [n] | aviao_modelo A|B|C
    ///  aviao_entrar [0|1] | aviao_sair | aviao_cmd arf rol gui [acel flap freio] | aviao_solta
    ///  aviao_foto nome [fora]      foto da camera do jogador (dentro) ou de fora
    ///  qa_aviao                    missao inteira + voo: penas, chaves, embarque, taxi, decolagem, voo, estol, pouso
    ///                              na agua, pouso na neve (faixa noroeste), sair e o barco do jogo
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Aviao(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "aviao_estado": AviaoEstado(); return Nothing();
                case "aviao_liberar": AviaoRede.Liberar(true); return Esperar(1f);
                case "aviao_zerar": AviaoRede.Liberar(false); return Esperar(1f);
                case "aviao_penas": return AviaoPenas(a.Length > 1 ? int.Parse(a[1]) : 6);
                case "aviao_modelo":
                    AviaoModelo.Forcado = "aviao_" + (a.Length > 1 ? a[1].ToUpperInvariant() : "A");
                    Content.Aviao.Remontar();
                    return Esperar(1f);
                case "aviao_entrar": return AviaoEntrar((byte)(a.Length > 1 ? int.Parse(a[1]) : 0));
                case "aviao_sair": Content.Aviao.Instancia?.SairLocal(); return Esperar(1f);
                case "aviao_cmd":
                    Content.Aviao.QaComandos = new Vector3(F(a[1]), F(a[2]), F(a[3]));
                    if (Content.Aviao.Instancia?.F != null)
                    {
                        if (a.Length > 4) Content.Aviao.Instancia.F.Acelerador = F(a[4]);
                        if (a.Length > 5) Content.Aviao.Instancia.F.FlapAlvo = F(a[5]);
                        if (a.Length > 6) Content.Aviao.QaFreio = a[6] == "1";
                    }
                    return Nothing();
                case "aviao_solta": Content.Aviao.QaComandos = null; Content.Aviao.QaFreio = false; return Nothing();
                case "aviao_foto": return AviaoFoto(a.Length > 1 ? a[1] : "aviao", a.Length > 2 && a[2] == "fora");
                case "qa_aviao": return QaAviao(a.Length > 1 ? a[1] : "tudo");
                case "aviao_tremor": return AviaoTremor(a.Length > 1 ? F(a[1]) : 2f);
                case "aviao_corpo": AviaoCorpoDump(); return Nothing();
                case "aviao_maos_rig": AviaoMaosRig(); return Nothing();
                case "aviao_radar_dump": AviaoRadarDump(); return Nothing();
                case "aviao_radar_ligar": AviaoRadar.QaLigar = a.Length < 2 || a[1] != "0"; return Nothing();
                case "aviao_maofoto":
                {
                    // aviao_maofoto nome rxR ryR rzR rxL ryL rzL [pxR pyR pzR pxL pyL pzL]: ajusta as duas maos e fotografa do olho
                    AviaoCorpo.AjRotR = new Vector3(F(a[2]), F(a[3]), F(a[4]));
                    AviaoCorpo.AjRotL = new Vector3(F(a[5]), F(a[6]), F(a[7]));
                    if (a.Length > 13) { AviaoCorpo.AjPosR = new Vector3(F(a[8]), F(a[9]), F(a[10])); AviaoCorpo.AjPosL = new Vector3(F(a[11]), F(a[12]), F(a[13])); }
                    var av0 = Content.Aviao.Instancia;
                    return av0 ? FotoMaosDepois(av0, a[1]) : Nothing();
                }
                case "aviao_mao":
                {
                    // aviao_mao r|l px py pz [rx ry rz]: ajuste da pega (espaco do pivo do manche/acelerador)
                    bool dir = a.Length > 1 && a[1] == "r";
                    var pos = a.Length > 4 ? new Vector3(F(a[2]), F(a[3]), F(a[4])) : Vector3.zero;
                    var rot = a.Length > 7 ? new Vector3(F(a[5]), F(a[6]), F(a[7])) : Vector3.zero;
                    if (dir) { AviaoCorpo.AjPosR = pos; AviaoCorpo.AjRotR = rot; } else { AviaoCorpo.AjPosL = pos; AviaoCorpo.AjRotL = rot; }
                    Log($"  mao {(dir ? "direita" : "esquerda")}: pos {pos} rot {rot}");
                    return Nothing();
                }
                case "aviao_radar":
                    // aviao_radar [zoom 0-2] [destino x z | sem]
                    if (a.Length > 1) AviaoRadar.Zoom = int.Parse(a[1]);
                    if (a.Length > 3) AviaoRadar.QaDestino = new Vector3(F(a[2]), 0f, F(a[3]));
                    else if (a.Length > 2) AviaoRadar.QaDestino = null;
                    Log($"  alcance do radar {AviaoRadar.Zoom}, destino {AviaoRadar.QaDestino?.ToString() ?? "-"}");
                    return Nothing();
                default: return null;
            }
        }

        private static IEnumerator Esperar(float s) { yield return new WaitForSecondsRealtime(s); }

        /// <summary>
        /// Rig das maos de primeira pessoa (PlayerHands): malha com pesos e bindposes, ossos (local e mundo), a ordem dos
        /// dedos do PlayerHands, a pose de descanso relativa a camera e a pega do barco. Para o Astra posar as maos nos
        /// comandos do aviao. -> out/maos_rig.json
        /// </summary>
        private static void AviaoMaosRig()
        {
            var p = Player.LocalPlayer;
            if (!p || !p.Hands) { Log("  sem jogador"); return; }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string N(float f) => f.ToString("0.######", inv);
            string V3(Vector3 v) => $"[{N(v.x)},{N(v.y)},{N(v.z)}]";
            string Q(Quaternion q) => $"[{N(q.x)},{N(q.y)},{N(q.z)},{N(q.w)}]";
            string M(Matrix4x4 m) => "[" + string.Join(",", Enumerable.Range(0, 4).Select(r => $"[{N(m[r, 0])},{N(m[r, 1])},{N(m[r, 2])},{N(m[r, 3])}]")) + "]";
            var cam = p.Camera.CamTransform;
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"camera\":{\"world\":").Append(M(cam.localToWorldMatrix)).Append(",\"fov\":").Append(N(p.Camera.Cam ? p.Camera.Cam.fieldOfView : 60f)).Append("},");
            foreach (var lado in new[] { "right", "left" })
            {
                bool dir = lado == "right";
                var smr = R.Get<Renderer>(typeof(PlayerHands), p.Hands, dir ? "_handModelRight" : "_handModelLeft") as SkinnedMeshRenderer;
                var osso = R.Get<Transform>(typeof(PlayerHands), p.Hands, dir ? "_handBoneRight" : "_handBoneLeft");
                var dedos = R.Get<Transform[]>(typeof(PlayerHands), p.Hands, dir ? "_fingerTransformsRight" : "_fingerTransformsLeft");
                if (!smr || !osso) continue;
                sb.Append('"').Append(lado).Append("\":{");
                sb.Append("\"renderer\":\"").Append(PathOf(smr.transform)).Append("\",\"rendererWorld\":").Append(M(smr.transform.localToWorldMatrix));
                sb.Append(",\"ikBone\":\"").Append(osso.name).Append("\",\"ikWorld\":").Append(M(osso.localToWorldMatrix));
                sb.Append(",\"ikLossyScale\":").Append(V3(osso.lossyScale));
                // pose de descanso em primeira pessoa (relativa a camera)
                sb.Append(",\"restFP\":{\"pos\":").Append(V3(cam.InverseTransformPoint(osso.position))).Append(",\"rot\":").Append(Q(Quaternion.Inverse(cam.rotation) * osso.rotation)).Append("}");
                var mesh = smr.sharedMesh;
                Mesh m2 = mesh;
                bool legivel = mesh && mesh.isReadable;
                if (mesh && !legivel) { m2 = new Mesh(); smr.BakeMesh(m2); }
                sb.Append(",\"meshReadable\":").Append(legivel ? "true" : "false");
                if (m2)
                {
                    sb.Append(",\"mesh\":{\"name\":\"").Append(mesh ? mesh.name : "").Append("\",\"v\":[").Append(string.Join(",", m2.vertices.Select(V3))).Append("]");
                    sb.Append(",\"n\":[").Append(string.Join(",", m2.normals.Select(V3))).Append("]");
                    sb.Append(",\"t\":[").Append(string.Join(",", m2.triangles)).Append("]");
                    if (legivel)
                    {
                        sb.Append(",\"bw\":[").Append(string.Join(",", mesh.boneWeights.Select(b => $"[{b.boneIndex0},{N(b.weight0)},{b.boneIndex1},{N(b.weight1)},{b.boneIndex2},{N(b.weight2)},{b.boneIndex3},{N(b.weight3)}]"))).Append("]");
                        sb.Append(",\"bind\":[").Append(string.Join(",", mesh.bindposes.Select(M))).Append("]");
                    }
                    sb.Append(",\"bones\":[").Append(string.Join(",", smr.bones.Select(b => "\"" + (b ? b.name : "") + "\""))).Append("]");
                    sb.Append(",\"rootBone\":\"").Append(smr.rootBone ? smr.rootBone.name : "").Append("\"}");
                }
                sb.Append(",\"transforms\":[");
                var raiz = osso.parent ? osso.parent : osso;
                sb.Append(string.Join(",", raiz.GetComponentsInChildren<Transform>(true).Select(t =>
                    $"{{\"name\":\"{t.name}\",\"parent\":\"{(t == raiz ? "" : t.parent.name)}\",\"lp\":{V3(t.localPosition)},\"lr\":{Q(t.localRotation)},\"ls\":{V3(t.localScale)},\"world\":{M(t.localToWorldMatrix)}}}")));
                sb.Append("],\"fingerOrder\":[").Append(string.Join(",", (dedos ?? new Transform[0]).Select(d => "\"" + (d ? d.name : "") + "\""))).Append("]");
                var barco = BoatManager.Boat;
                var ht = barco ? (dir ? barco.HandTransformsRight : barco.HandTransformsLeft) : null;
                if (ht != null && ht.FingerRots != null) sb.Append(",\"gripBoat\":[").Append(string.Join(",", ht.FingerRots.Select(Q))).Append("]");
                var orig = R.Get<HandTransforms>(typeof(PlayerHands), p.Hands, dir ? "_handTransformsOrigRight" : "_handTransformsOrigLeft");
                if (orig != null && orig.FingerRots != null) sb.Append(",\"fingersRest\":[").Append(string.Join(",", orig.FingerRots.Select(Q))).Append("]");
                sb.Append("},");
            }
            sb.Append("\"defaultHandAngle\":").Append(N(R.Get<float>(typeof(PlayerHands), p.Hands, "_defaultHandAngle"))).Append(",\"camHeight\":").Append(N(p.Camera.CamHeight)).Append("}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Out, "maos_rig.json"), sb.ToString());
            Log("  rig das maos -> out/maos_rig.json");
        }

        /// <summary>Hierarquia do radar do barco (e do clone no painel do aviao) -> out/radar_barco.txt</summary>
        private static void AviaoRadarDump()
        {
            var sb = new System.Text.StringBuilder();
            void Arvore(Transform t, int nivel)
            {
                if (nivel > 8) return;
                var comps = t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c =>
                    c.GetType().Name + (c is Behaviour b && !b.enabled ? "(off)" : "") + (c is Renderer r && !r.enabled ? "(off)" : "")
                    + (c is Canvas cv ? "[" + cv.renderMode + "]" : "") + (c is UnityEngine.UI.Graphic g && g.material ? "{" + g.material.name + "/" + g.material.shader.name + "}" : ""));
                var rt = t as RectTransform;
                sb.Append(new string(' ', nivel * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [inativo]")
                  .Append(" lp=").Append(t.localPosition.ToString("F3")).Append(" ls=").Append(t.localScale.ToString("F4"))
                  .Append(rt ? " rect=" + rt.rect.size.ToString("F1") : "").Append(" lossy=").Append(t.lossyScale.ToString("F5"))
                  .Append(" | ").Append(string.Join(", ", comps)).Append('\n');
                for (int i = 0; i < t.childCount; i++) Arvore(t.GetChild(i), nivel + 1);
            }
            var barco = BoatManager.Boat;
            if (barco)
            {
                var holder = R.Get<GameObject>(typeof(Boat), barco, "_radarHolder");
                var ui = R.Get<RadarUI>(typeof(Boat), barco, "_radar");
                sb.Append("== barco: holder ").Append(holder ? PathOf(holder.transform) : "null").Append(", RadarUI ").Append(ui ? PathOf(ui.transform) : "null").Append('\n');
                if (holder) Arvore(holder.transform, 0);
                if (ui && holder && !ui.transform.IsChildOf(holder.transform)) Arvore(ui.transform, 0);
            }
            if (AviaoRadar.UiAviao)
            {
                var r = AviaoRadar.UiAviao.transform;
                while (r.parent && r.parent.name != "ArqAviao_aviao" && !r.parent.name.StartsWith("ArqAviao_")) r = r.parent;
                sb.Append("\n== clone no aviao: ").Append(PathOf(r)).Append('\n');
                Arvore(r, 0);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(Out, "radar_barco.txt"), sb.ToString());
            Log("  radar -> out/radar_barco.txt (clone " + (AviaoRadar.UiAviao ? "ok" : "nao") + ")");
        }

        /// <summary>Hierarquia do corpo "de outro" do jogador local (guardado) e dos ossos usados no aviao.</summary>
        private static void AviaoCorpoDump()
        {
            var p = Player.LocalPlayer;
            var sb = new System.Text.StringBuilder();
            void Arvore(Transform t, int nivel)
            {
                if (nivel > 9) return;
                var comps = t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c =>
                    c.GetType().Name + (c is Behaviour b && !b.enabled ? "(off)" : "") + (c is Renderer r && !r.enabled ? "(off)" : ""));
                sb.Append(new string(' ', nivel * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [inativo]")
                  .Append(" lp=").Append(t.localPosition.ToString("F2")).Append(" | ").Append(string.Join(", ", comps)).Append('\n');
                for (int i = 0; i < t.childCount; i++) Arvore(t.GetChild(i), nivel + 1);
            }
            if (!p) { Log("  sem jogador"); return; }
            sb.Append("== jogador local ").Append(p.name).Append('\n');
            Arvore(p.transform, 0);
            var pref = GameInfo.PlayerPrefab;
            if (pref)
            {
                sb.Append("\n== prefab: _otherObjects\n");
                foreach (var g in R.Get<System.Collections.Generic.List<GameObject>>(typeof(Player), pref, "_otherObjects")) sb.Append("  ").Append(g ? PathOf(g.transform) : "null").Append('\n');
                sb.Append("== prefab: _localObjects\n");
                foreach (var g in R.Get<System.Collections.Generic.List<GameObject>>(typeof(Player), pref, "_localObjects")) sb.Append("  ").Append(g ? PathOf(g.transform) : "null").Append('\n');
                sb.Append("== prefab: _disableWhenLocal\n");
                foreach (var c in R.Get<MonoBehaviour[]>(typeof(Player), pref, "_disableWhenLocal")) sb.Append("  ").Append(c ? c.GetType().Name + " em " + PathOf(c.transform) : "null").Append('\n');
                sb.Append("== prefab: _disableWhenOther\n");
                foreach (var c in R.Get<MonoBehaviour[]>(typeof(Player), pref, "_disableWhenOther")) sb.Append("  ").Append(c ? c.GetType().Name + " em " + PathOf(c.transform) : "null").Append('\n');
            }
            var h = p.Hands;
            if (h)
            {
                foreach (var n in new[] { "_handBoneRight", "_handBoneLeft" }) { var t = R.Get<Transform>(typeof(PlayerHands), h, n); sb.Append(n).Append(": ").Append(t ? PathOf(t) : "null").Append('\n'); }
                foreach (var n in new[] { "_handModelRight", "_handModelLeft" }) { var r = R.Get<Renderer>(typeof(PlayerHands), h, n); sb.Append(n).Append(": ").Append(r ? PathOf(r.transform) + (r.enabled ? "" : " (off)") : "null").Append('\n'); }
                var dedos = R.Get<Transform[]>(typeof(PlayerHands), h, "_fingerTransformsRight");
                sb.Append("dedos direita: ").Append(dedos?.Length ?? 0).Append(", pega do barco: ").Append(BoatManager.Boat && BoatManager.Boat.HandTransformsRight != null ? BoatManager.Boat.HandTransformsRight.FingerRots?.Length ?? -1 : -1).Append('\n');
            }
            if (p.Body) sb.Append("tronco: ").Append(p.Body.LowerBody ? PathOf(p.Body.LowerBody) : "null").Append(", cabeca: ").Append(p.Body.Head ? PathOf(p.Body.Head) : "null").Append('\n');
            if (p.Other) sb.Append("other.Transform: ").Append(p.Other.Transform ? PathOf(p.Other.Transform) : "null").Append(", camProxy: ").Append(p.Other.CamProxy ? PathOf(p.Other.CamProxy) : "null").Append('\n');
            sb.Append("corpo guardado: ").Append(AviaoCorpo.CorpoPecas).Append(" pecas, visivel ").Append(AviaoCorpo.CorpoVisivel).Append('\n');
            System.IO.File.WriteAllText(System.IO.Path.Combine(Out, "corpo_local.txt"), sb.ToString());
            Log($"  corpo: {AviaoCorpo.CorpoPecas} pecas guardadas, visivel {AviaoCorpo.CorpoVisivel} -> out/corpo_local.txt");
        }

        /// <summary>
        /// Mede o tremor da camera em relacao ao aviao e ao mundo, quadro a quadro: o olho tem de andar suave (sem ir e
        /// voltar) e ficar parado em relacao ao cockpit.
        /// </summary>
        private static readonly System.Collections.Generic.List<string> Saltos = new System.Collections.Generic.List<string>();

        private static IEnumerator AviaoTremor(float seg)
        {
            var p = Player.LocalPlayer;
            var av = Content.Aviao.Instancia;
            if (!p || !av) { Log("  sem aviao"); yield break; }
            yield return new WaitForEndOfFrame();
            var cam = p.Camera.CamTransform;
            Vector3 antCam = cam.position, antAv = av.transform.position, antVel = Vector3.zero;
            float jerkMax = 0f, relMax = 0f, rel0 = -1f, vMax = 0f;
            int quadros = 0, voltas = 0;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seg)
            {
                yield return new WaitForEndOfFrame();
                float dt = Mathf.Max(Time.deltaTime, 1e-4f);
                var vel = (cam.position - antCam) / dt;
                if (quadros > 1)
                {
                    // ida e volta: a velocidade da camera inverte de sentido de um quadro para o outro
                    if (Vector3.Dot(vel, antVel) < 0f && vel.magnitude > 2f) voltas++;
                    jerkMax = Mathf.Max(jerkMax, (vel - antVel).magnitude);
                }
                float rel = av.transform.InverseTransformPoint(cam.position).magnitude;
                if (Saltos.Count < 8 && (cam.position - antCam).magnitude > 1f)
                    Saltos.Add($"quadro {Time.frameCount}: camera {antCam} -> {cam.position}, aviao {av.transform.position}, assento {av.Assento(0)}, corpo {p.Transform.position}, fixos no quadro {Content.Aviao.PassosNoQuadro}, lugar {AviaoPiloto.Lugar}, 3p {AviaoPiloto.Terceira}");
                if (rel0 < 0f) rel0 = rel;
                relMax = Mathf.Max(relMax, Mathf.Abs(rel - rel0));
                vMax = Mathf.Max(vMax, vel.magnitude);
                antVel = vel; antCam = cam.position; quadros++;
            }
            Log($"  tremor: {quadros} quadros, vel max {vMax:0.0} m/s, idas-e-voltas {voltas}, salto de velocidade max {jerkMax:0.0} m/s, olho solto no cockpit {relMax:0.000} m");
            foreach (var l in Saltos) Log("    " + l);
            Saltos.Clear();
        }

        private static void AviaoEstado()
        {
            var e = AviaoRede.Atual;
            var av = Content.Aviao.Instancia;
            Log($"[aviao] estado={(AviaoRede.TemEstado ? "sim" : "nao")} liberado={e.Liberado} penas={e.Penas} lugares={e.Piloto},{e.P1},{e.P2},{e.P3} save={AviaoSave.Penas}/{AviaoSave.Liberado}");
            if (av)
                Log($"  aviao em {av.transform.position} rumo {av.transform.eulerAngles.y:0} V {av.Vel:0.0} alt {av.Alt:0.0} agua {av.NaAgua} chao {av.NoChao} motor {av.Motor} lugar local {AviaoPiloto.Lugar} massa {av.P.Massa:0} fixedDt {Time.fixedDeltaTime:0.000}");
        }

        private static NPC Helio() => Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(n => R.Get<byte>(typeof(NPC), n, "_id") == AviaoMissao.NpcId);

        private static IEnumerator AviaoPenas(int n)
        {
            var p = Player.LocalPlayer;
            if (!p || !AviaoMissao.PenaPrefab) { Log("  sem jogador/pena"); yield break; }
            for (int i = 0; i < n; i++)
            {
                var it = Object.Instantiate(AviaoMissao.PenaPrefab, p.Transform.position + p.Transform.forward * 2f + Vector3.up * (1f + 0.2f * i), Quaternion.identity);
                Server.Instance.Spawn(it.gameObject);
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private IEnumerator AviaoEntrar(byte lugar)
        {
            var av = Content.Aviao.Instancia;
            var p = Player.LocalPlayer;
            if (!av || !p) { Log("  sem aviao"); yield break; }
            var (o, r) = av.PoseVisual();
            var perto = o + r * (av.AssentoLocal(Mathf.Min(lugar, (byte)3)) + new Vector3(-2.4f, 0f, 0f));
            perto.y = Mathf.Max(perto.y, WaterManager.GetWaterHeight(perto)) + 0.4f;
            p.LocalTeleport(perto, r.eulerAngles.y + 90f, true);
            yield return new WaitForSecondsRealtime(0.6f);
            AviaoRede.PedirAssento(lugar, true);
            for (float t = 0; t < 3f && AviaoPiloto.Lugar != lugar; t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
        }

        private IEnumerator AviaoFoto(string nome, bool fora)
        {
            var p = Player.LocalPlayer;
            var av = Content.Aviao.Instancia;
            if (!p) yield break;
            if (!fora)
            {
                var c = p.Camera.CamTransform;
                yield return FreeCam(c.position, c.rotation, nome, 75f);
                yield break;
            }
            if (!av) yield break;
            var foco = av.transform.position + Vector3.up * 1.5f;
            var pos = foco - av.transform.forward * 13f + av.transform.right * 7f + Vector3.up * 5f;
            yield return FreeCam(pos, Quaternion.LookRotation(foco - pos), nome, 60f);
        }

        // ------------------------------------------------------------------ piloto automatico do teste

        private static void Segurar(AviaoFisica f, float arfAlvo, float incAlvo, float rumoAlvo = float.NaN)
        {
            float arf = f.Arfagem(), inc = f.Inclinacao();
            float qArf = -f.W.x * Mathf.Rad2Deg, pRol = -f.W.z * Mathf.Rad2Deg;
            float arfIn = Mathf.Clamp(0.08f * (arfAlvo - arf) - 0.03f * qArf, -1f, 1f);
            if (!float.IsNaN(rumoAlvo) && !(f.NaAgua || f.NoChao))
                incAlvo = Mathf.Clamp(Mathf.DeltaAngle(f.Rumo(), rumoAlvo) * 1.2f, -30f, 30f);
            float rolIn = Mathf.Clamp(0.05f * (incAlvo - inc) - 0.02f * pRol, -1f, 1f);
            float guiIn = Mathf.Clamp(0.04f * f.Beta * Mathf.Rad2Deg, -1f, 1f);
            if ((f.NaAgua || f.NoChao) && !float.IsNaN(rumoAlvo))
                guiIn = Mathf.Clamp(0.15f * Mathf.DeltaAngle(f.Rumo(), rumoAlvo) - 0.05f * f.W.y * Mathf.Rad2Deg, -1f, 1f);
            Content.Aviao.QaComandos = new Vector3(arfIn, rolIn, guiIn);
        }

        private static string Linha(AviaoFisica f) =>
            $"V {f.Vel.magnitude:0.0} m/s ({f.VelAr * 3.6f:0} km/h) alt {f.Altura:0.0} arf {f.Arfagem():0.0} inc {f.Inclinacao():0.0} rumo {f.Rumo():0} agua {f.FracaoAgua:0.00} chao {f.FracaoChao:0.00} motor {f.Rotacao:0.00}{(f.Estol ? " ESTOL" : "")}";

        /// <summary>Roda um controle a cada quadro ate 'fim' (ou o tempo); devolve se chegou ao fim sem bater.</summary>
        private static IEnumerator Voar(float seg, Action<AviaoFisica> ctl, Func<AviaoFisica, bool> fim, Action<bool> res, float logCada = 2f)
        {
            float t0 = Time.time, prox = 0f;
            bool ok = false;
            while (Time.time - t0 < seg)
            {
                var av = Content.Aviao.Instancia;
                if (!av || av.F == null) { Log("  (o aviao saiu do controle local: batida ou saida)"); break; }
                ctl(av.F);
                if (Time.time >= prox) { Log("  " + Linha(av.F)); prox = Time.time + logCada; }
                if (fim(av.F)) { ok = true; Log("  -> " + Linha(av.F)); break; }
                yield return null;
            }
            res(ok);
        }

        /// <summary>Acelerador do barco como se o motorista local apertasse W (o TickUpdate do jogo manda ao servidor).</summary>
        private static void BarcoComando(Boat b, float x, float y)
        {
            var f = typeof(Boat).GetField("_localDriveInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var h2 = f.FieldType;
            var h = h2.GetField("x").FieldType;
            f.SetValue(b, Activator.CreateInstance(h2, Activator.CreateInstance(h, x), Activator.CreateInstance(h, y)));
        }

        /// <summary>Fotos do corpo do jogador sentado (camera livre perto do cockpit: frente-esquerda e direita-tras).</summary>
        private IEnumerator FotoCorpo(Content.Aviao av, string nome)
        {
            var foco = av.transform.TransformPoint(av.AssentoLocal(0) + new Vector3(0f, 1.0f, 0.35f));
            var pos = av.transform.TransformPoint(av.AssentoLocal(0) + new Vector3(-1.9f, 2.1f, 2.1f));
            yield return FreeCam(pos, Quaternion.LookRotation(foco - pos), nome, 50f);
            pos = av.transform.TransformPoint(av.AssentoLocal(0) + new Vector3(1.5f, 2.3f, -1.4f));
            yield return FreeCam(pos, Quaternion.LookRotation(foco - pos), nome + "_tras", 50f);
        }

        private IEnumerator FotoMaosDepois(Content.Aviao av, string nome)
        {
            yield return new WaitForSecondsRealtime(0.3f);
            yield return FotoMaos(av, nome);
            var foco = av.transform.TransformPoint(av.Modelo.Marca("mao_manche", Vector3.zero));
            var pos = av.transform.TransformPoint(av.Modelo.Marca("mao_manche", Vector3.zero) + new Vector3(0.75f, 0.35f, 0.15f));
            yield return FreeCam(pos, Quaternion.LookRotation(foco - pos, av.transform.up), nome + "_lado", 50f);
        }

        /// <summary>Foto do olho do piloto olhando para as maos (manche e acelerador).</summary>
        private IEnumerator FotoMaos(Content.Aviao av, string nome)
        {
            var olho = av.transform.TransformPoint(av.Modelo.Marca("olho_piloto", new Vector3(-0.68f, 1.77f, 0.48f)));
            var m = av.transform.TransformPoint((av.Modelo.Marca("mao_manche", Vector3.zero) + av.Modelo.Marca("mao_acelerador", Vector3.zero)) * 0.5f);
            yield return FreeCam(olho, Quaternion.LookRotation(m - olho, av.transform.up), nome, 70f);
        }

        /// <summary>Foto de perto do radar do painel (do olho do piloto).</summary>
        private IEnumerator RadarFoto(Content.Aviao av, string nome)
        {
            var c = av.transform.TransformPoint(av.Modelo.Marca("radar_centro", new Vector3(-0.68f, 1.5f, 1.6f)));
            var olho = av.transform.TransformPoint(av.Modelo.Marca("olho_piloto", new Vector3(-0.68f, 1.77f, 0.48f)));
            var pos = Vector3.Lerp(olho, c, 0.45f);
            yield return FreeCam(pos, Quaternion.LookRotation(c - pos, av.transform.up), nome, 50f);
        }

        // ------------------------------------------------------------------ pancadas (resistencia do casco)

        /// <summary>Agua livre perto da Geleira: sem chao do Level num raio de 70 m e fundo bem abaixo da agua.</summary>
        private static Vector3 AguaLivre()
        {
            var c = new Vector3(ModIslands.ById[41].WorldPos.x, ModIslands.WaterY, ModIslands.ById[41].WorldPos.z);
            for (int r = 320; r <= 640; r += 80)
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * 30f * Mathf.Deg2Rad;
                    var pt = c + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * r;
                    pt.y = WaterManager.GetWaterHeight(pt);
                    if (Physics.CheckSphere(pt, 70f, GameInfo.LevelLayer | GameInfo.BoatLayer, QueryTriggerInteraction.Ignore)) continue;
                    return pt;
                }
            return c + new Vector3(0f, 0f, -500f);
        }

        private struct Caso
        {
            public string Nome; public float V, Desce, Arf, Inc, Beta; public bool Quebra, Quique, Objeto;
        }

        private static readonly Caso[] Casos =
        {
            new Caso { Nome = "pouso normal (86 km/h, desce 1,5 m/s)", V = 24f, Desce = 1.5f, Arf = 4f },
            new Caso { Nome = "pouso duro (100 km/h, desce 6 m/s)", V = 28f, Desce = 6f, Arf = 0f },
            new Caso { Nome = "pouso muito duro (100 km/h, desce 8 m/s)", V = 28f, Desce = 8f, Arf = 0f },
            new Caso { Nome = "quique (108 km/h, puxa e empurra 5 s)", V = 30f, Desce = 3f, Arf = 0f, Quique = true },
            new Caso { Nome = "entrada torta (94 km/h, deriva 15, asa 10)", V = 26f, Desce = 3f, Arf = 3f, Inc = 10f, Beta = 15f },
            new Caso { Nome = "nariz baixo -18 graus a 115 km/h", V = 32f, Desce = 6f, Arf = -18f },
            new Caso { Nome = "objeto de frente a 60 km/h", V = 16.7f, Objeto = true },
            new Caso { Nome = "mergulho de nariz -30 graus a 162 km/h", V = 45f, Desce = 22f, Arf = -30f, Quebra = true },
        };

        private IEnumerator Pancadas(Content.Aviao av)
        {
            Log("[qa] aviao: pancadas (o casco aguenta pouso duro, quique, entrada torta, objeto devagar; mergulho quebra)");
            AviaoPiloto.QaSemDano = true;
            var agua = AguaLivre();
            Log($"  agua livre em {agua}");
            int layerLevel = 0;
            for (int i = 0; i < 32; i++) if ((GameInfo.LevelLayer.value & (1 << i)) != 0) { layerLevel = i; break; }
            foreach (var c in Casos)
            {
                if (AviaoPiloto.Lugar != 0 || av.F == null)
                {
                    yield return new WaitForSecondsRealtime(2f);
                    av = Content.Aviao.Instancia;
                    if (!av) { Ok(false, "aviao voltou depois da batida"); break; }
                    yield return AviaoEntrar(0);
                    if (av.F == null) { Ok(false, "voltou a pilotar"); break; }
                }
                Content.Aviao.QaUltimaBatida = null;
                float rumo = 90f;
                var dirH = Quaternion.Euler(0f, rumo, 0f) * Vector3.forward;
                GameObject bloco = null;
                if (c.Objeto)
                {
                    // um bloco de gelo de teste 30 m a frente, na camada do chao (o casco ve como obstaculo)
                    bloco = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bloco.name = "QaBlocoAviao";
                    bloco.layer = layerLevel;
                    bloco.transform.position = agua + dirH * 30f + Vector3.up * 1f;
                    bloco.transform.rotation = Quaternion.Euler(0f, rumo, 0f);
                    bloco.transform.localScale = new Vector3(10f, 6f, 4f);
                    av.QaPor(agua, Quaternion.Euler(0f, rumo, 0f), dirH * c.V);
                }
                else
                {
                    var origem = agua + Vector3.up * (c.Desce > 15f ? 7f : 1.2f);
                    var rot = Quaternion.Euler(-c.Arf, rumo + c.Beta, -c.Inc);
                    av.QaPor(origem, rot, dirH * Mathf.Sqrt(Mathf.Max(0f, c.V * c.V - c.Desce * c.Desce)) + Vector3.down * c.Desce);
                }
                float vidaMin = 100f, t0 = Time.time;
                int pancadas = 0;
                float casco0 = 100f;
                while (Time.time - t0 < 10f && av && av.F != null)
                {
                    var f = av.F;
                    float t = Time.time - t0;
                    if (c.Objeto) Content.Aviao.QaComandos = Vector3.zero;
                    else if (c.Quique && t > 0.15f && t < 5f) { f.Acelerador = 1f; Content.Aviao.QaComandos = new Vector3((t % 1.2f) < 0.6f ? 1f : -0.7f, 0f, 0f); }
                    else if (f.FracaoAgua < 0.05f && t < 1f) Segurar(f, c.Arf, c.Inc);
                    else { f.Acelerador = 0f; Segurar(f, 4f, 0f); }
                    if (f.Vida < casco0 - 0.5f) pancadas++;
                    casco0 = f.Vida;
                    vidaMin = Mathf.Min(vidaMin, f.Vida);
                    if (t > 4f && f.Vel.magnitude < 1f) break;
                    yield return null;
                }
                bool quebrou = Content.Aviao.QaUltimaBatida != null;
                if (bloco) Object.Destroy(bloco);
                Content.Aviao.QaComandos = null;
                string res = quebrou ? "QUEBROU (" + Content.Aviao.QaUltimaBatida + ")" : $"inteiro, casco min {vidaMin:0}% ({pancadas} pancadas)";
                Ok(quebrou == c.Quebra, $"{c.Nome}: {res}");
                if (c.Objeto) Ok(vidaMin < 99f, "  o bloco foi atingido (casco perdeu vida)");
            }
            AviaoPiloto.QaSemDano = false;
            if (AviaoPiloto.Lugar != 0)
            {
                yield return new WaitForSecondsRealtime(2f);
                av = Content.Aviao.Instancia;
                if (av) yield return AviaoEntrar(0);
            }
        }

        // ------------------------------------------------------------------ qa_aviao

        private IEnumerator QaAviao(string parte)
        {
            var p = Player.LocalPlayer;
            Ok(p, "jogador local");
            if (!p) yield break;
            Ok(ModIslands.CurDef != null && ModIslands.CurDef.Key == "geleira", "estamos na Geleira");
            bool tudo = parte == "tudo";

            if (tudo || parte == "missao")
            {
                Log("[qa] aviao: missao das penas");
                AviaoRede.Liberar(false);
                yield return new WaitForSecondsRealtime(1.2f);
                Ok(AviaoRede.TemEstado && !AviaoRede.Atual.Liberado, "aviao trancado depois de zerar");
                Ok(!Content.Aviao.Instancia, "sem aviao pronto antes da missao");
                var helio = Helio();
                Ok(helio, "Helio (NPC 221) na oficina");
                if (!helio) yield break;
                var oficina = GameObject.Find("ArqOficinaAviao");
                Ok(oficina, "oficina montada");
                var inac = GameObject.Find("ArqAviaoInacabado");
                Ok(inac && inac.activeInHierarchy, "aviao inacabado na oficina");
                Ok(helio.Quests.Count > 0 && helio.Quests[0].Type == QuestType.GiveBait && helio.Quests[0].TotalItems == AviaoMissao.PenasPedidas, "Helio pede 6 penas");
                yield return FreeCam(helio.transform.position + helio.transform.forward * 7f + Vector3.up * 3.5f + helio.transform.right * 3f,
                    Quaternion.LookRotation(helio.transform.position + Vector3.up * 1.2f - (helio.transform.position + helio.transform.forward * 7f + Vector3.up * 3.5f + helio.transform.right * 3f)), "aviao_oficina", 60f);

                // a coruja "morre" perto da oficina: mesmo caminho do BossDrops (SoltarPenas)
                var queda = helio.transform.position + helio.transform.forward * 5f + Vector3.up * 2f;
                AviaoMissao.SoltarPenas(queda);
                yield return new WaitForSecondsRealtime(3f);
                var penas = Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(i => i && i.ID == AviaoMissao.PenaId && !i.IsDestroying).ToList();
                Ok(penas.Count >= AviaoMissao.PenasPedidas, $"a Coruja soltou as penas ({penas.Count})");
                if (penas.Count > 0) yield return Overhead(penas[0].transform.position, "aviao_penas_chao", 9f);
                var luz = penas.Count > 0 ? penas[0].GetComponentInChildren<Light>() : null;
                Ok(luz && luz.enabled, "pena no chao brilha (luz)");

                int antes = AviaoSave.Penas;
                foreach (var pena in penas.Take(AviaoMissao.PenasPedidas))
                {
                    if (!pena) continue;
                    pena.PickUp(p, true, true);
                    for (float t = 0; t < 3f && !pena.HasBeenHeld; t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
                    if (pena.Holder) pena.Drop(true);
                    yield return new WaitForSecondsRealtime(0.3f);
                    var trig = helio.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.isTrigger);
                    var at = trig ? trig.bounds.center : helio.transform.position + Vector3.up + helio.transform.forward * 0.6f;
                    pena.RigidbodySync.StartSimulateLocal();
                    pena.transform.position = at;
                    pena.Rig.position = at;
                    pena.Rig.linearVelocity = Vector3.zero;
                    for (float t = 0; t < 6f && pena && !pena.IsDestroying && pena.gameObject.activeInHierarchy; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                    yield return new WaitForSecondsRealtime(1.6f);
                    Log($"  penas no save: {AviaoSave.Penas}, liberado {AviaoSave.Liberado}");
                }
                Ok(AviaoSave.Liberado, $"6 penas entregues: aviao liberado (save tinha {antes})");
                yield return new WaitForSecondsRealtime(1f);
                Ok(AviaoRede.Atual.Liberado && Content.Aviao.Instancia, "aviao pronto apareceu");
                Ok(!(inac && inac.activeInHierarchy), "aviao inacabado sumiu");
                Ok(NPCManager.Instance.NpcIsHoldingItem(AviaoMissao.NpcId), "Helio segura as chaves");
                var qi = helio.GetComponentInChildren<QuestInteractable>(true);
                if (qi) qi.Interact(p);
                yield return new WaitForSecondsRealtime(1f);
                Ok(!NPCManager.Instance.NpcIsHoldingItem(AviaoMissao.NpcId), "chaves pegas");
                AviaoMissao.Tick();
                Ok(helio.Quests[0].Type == QuestType.Nothing, "Helio passa a dar dicas de voo");
                if (Content.Aviao.Instancia) yield return AviaoFoto("aviao_na_rampa", true);
            }

            if (!AviaoRede.Atual.Liberado) { AviaoRede.Liberar(true); yield return new WaitForSecondsRealtime(1.5f); }
            var av = Content.Aviao.Instancia;
            Ok(av, "aviao existe");
            if (!av) yield break;

            if (tudo || parte == "voo" || parte == "terra" || parte == "pancadas" || parte == "cockpit")
            {
                Log("[qa] aviao: embarque e voo");
                yield return AviaoEntrar(0);
                Ok(AviaoPiloto.Lugar == 0 && av.F != null, "entrou como piloto");
                var rig = R.Get<Rigidbody>(typeof(PlayerMovement), p.Movement, "_rig");
                Ok(rig && rig.isKinematic, "corpo preso no assento (cinematico)");
                yield return new WaitForSecondsRealtime(1f);
                Ok(Vector3.Distance(p.Transform.position, av.Assento(0)) < 1.6f, $"jogador no cockpit ({Vector3.Distance(p.Transform.position, av.Assento(0)):0.00} m do assento)");
                yield return AviaoFoto("aviao_cockpit_jogo", false);

                // camera de fora: sem maos/arma/soco de primeira pessoa
                AviaoPiloto.TrocarCamera();
                yield return new WaitForSecondsRealtime(0.4f);
                var maoD = R.Get<Renderer>(typeof(PlayerHands), p.Hands, "_handModelRight");
                var ossoD = R.Get<Transform>(typeof(PlayerHands), p.Hands, "_handBoneRight");
                bool itemNaCamera = p.Camera.CamTransform.GetComponentsInChildren<Renderer>(false).Any(x => x.enabled);
                Ok(AviaoPiloto.Terceira && !itemNaCamera, "camera de fora: nada preso na camera (item/arma escondidos)");
                Ok(AviaoCorpo.CorpoPecas == 0 ? (!maoD || !maoD.enabled) : (ossoD && Vector3.Distance(ossoD.position, av.Assento(0)) < 1.9f),
                    AviaoCorpo.CorpoPecas == 0 ? "camera de fora esconde as maos de primeira pessoa" : $"camera de fora: maos no corpo, perto do assento ({(ossoD ? Vector3.Distance(ossoD.position, av.Assento(0)) : -1f):0.00} m)");
                var soco = typeof(PlayerPunching).GetMethod("PunchInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var punch = p.GetComponentInChildren<PlayerPunching>(true);
                if (soco != null && punch)
                {
                    soco.Invoke(punch, new object[] { default(UnityEngine.InputSystem.InputAction.CallbackContext) });
                    yield return new WaitForSecondsRealtime(0.3f);
                    var ataque = R.Get<bool[]>(typeof(PlayerPunching), punch, "_isAttacking");
                    Ok(!R.Get<bool>(typeof(PlayerPunching), punch, "_holdingPunchInput") && (ataque == null || !ataque.Any(x => x)), "soco bloqueado dentro do aviao");
                }
                Ok(AviaoCorpo.CorpoVisivel, $"camera de fora mostra o corpo do jogador ({AviaoCorpo.CorpoPecas} pecas)");
                yield return AviaoFoto("aviao_3p_sem_maos", false);
                yield return FotoCorpo(av, "aviao_3p_corpo");
                AviaoPiloto.TrocarCamera();
                yield return new WaitForSecondsRealtime(0.3f);
                Ok(!AviaoPiloto.Terceira && (!maoD || maoD.enabled), "de volta para dentro: maos voltam");
                Ok(!AviaoCorpo.CorpoVisivel, "camera de dentro esconde o corpo de novo");
                // maos nos comandos: a direita no manche, a esquerda no acelerador, e acompanham os comandos
                var boneR = R.Get<Transform>(typeof(PlayerHands), p.Hands, "_handBoneRight");
                var boneL = R.Get<Transform>(typeof(PlayerHands), p.Hands, "_handBoneLeft");
                yield return new WaitForSecondsRealtime(0.9f);
                var gripR = av.transform.TransformPoint(av.Modelo.Marca("mao_manche", Vector3.zero));
                var gripL = av.transform.TransformPoint(av.Modelo.Marca("mao_acelerador", Vector3.zero));
                if (AviaoMaosAnim.Ok)
                {
                    // poses do Astra: o osso tem de estar na pose misturada pelos comandos (o punho, nao a palma)
                    gripR = AviaoMaosAnim.Manche(av, av.Prof, av.Ail).Pos;
                    gripL = AviaoMaosAnim.Manete(av, av.Acel).Pos;
                    Ok(true, $"maos do Astra: {AviaoMaosAnim.Poses.Count} poses, {AviaoMaosAnim.Clipes.Count} clipes");
                }
                Ok(boneR && Vector3.Distance(boneR.position, gripR) < 0.12f, $"mao direita no manche ({(boneR ? Vector3.Distance(boneR.position, gripR) : -1f):0.00} m)");
                Ok(boneL && Vector3.Distance(boneL.position, gripL) < 0.12f, $"mao esquerda no acelerador ({(boneL ? Vector3.Distance(boneL.position, gripL) : -1f):0.00} m)");
                yield return FotoMaos(av, "aviao_maos_repouso");
                var mR0 = boneR ? av.transform.InverseTransformPoint(boneR.position) : Vector3.zero;
                Content.Aviao.QaComandos = new Vector3(1f, 1f, 1f);
                av.F.Acelerador = 1f;
                yield return new WaitForSecondsRealtime(1.2f);
                var mR1 = boneR ? av.transform.InverseTransformPoint(boneR.position) : Vector3.zero;
                var l1 = boneL ? av.transform.InverseTransformPoint(boneL.position) : Vector3.zero;
                Ok((mR1 - mR0).magnitude > 0.08f, $"mao direita acompanha o manche ({(mR1 - mR0).magnitude:0.00} m)");
                yield return FotoMaos(av, "aviao_maos_comando");
                Content.Aviao.QaComandos = new Vector3(-1f, -1f, -1f);
                av.F.Acelerador = 0f;
                yield return new WaitForSecondsRealtime(1.2f);
                var l2 = boneL ? av.transform.InverseTransformPoint(boneL.position) : Vector3.zero;
                Ok((l2 - l1).magnitude > 0.05f, $"mao esquerda acompanha o acelerador ({(l2 - l1).magnitude:0.00} m)");
                yield return FotoMaos(av, "aviao_maos_comando2");
                // de fora com os comandos mexendo: o corpo acompanha
                AviaoPiloto.TrocarCamera();
                Content.Aviao.QaComandos = new Vector3(1f, -1f, 0f);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return FotoCorpo(av, "aviao_3p_corpo_comando");
                AviaoPiloto.TrocarCamera();
                Content.Aviao.QaComandos = null;
                av.F.Acelerador = 0f;
                yield return new WaitForSecondsRealtime(0.8f);
                // radar do painel
                var tela = av.GetComponentsInChildren<AviaoRadar>(true).FirstOrDefault();
                Ok(tela, "radar no painel");
                yield return RadarFoto(av, "aviao_radar_painel");
                // destino da carta: no alcance (ponto) e longe (seta na borda); a oficina do Helio e o Cemiterio
                Ok(AviaoRadar.UiAviao, "radar do barco (RadarUI do jogo) clonado no painel");
                // destino marcado na carta (Radar Nautico): seta amarela no radar do painel, como no barco
                var dPerto = av.transform.position + av.transform.right * 450f + av.transform.forward * 300f;
                RadarCarta.QaAlvo(new Vector2(dPerto.x, dPerto.z));
                AviaoRadar.QaDestino = dPerto;
                yield return new WaitForSecondsRealtime(0.6f);
                Ok(RadarVeiculos.QaSeta && RadarVeiculos.QaSeta.enabled && AviaoRadar.UiAviao && RadarVeiculos.QaSeta.transform.IsChildOf(AviaoRadar.UiAviao.transform),
                    "seta do destino no radar do painel");
                yield return RadarFoto(av, "aviao_radar_destino_perto");
                var cem = ModIslands.ById[ModIslands.ById.Keys.Max()].WorldPos;
                RadarCarta.QaAlvo(new Vector2(cem.x, cem.z));
                AviaoRadar.QaDestino = new Vector3(cem.x, 0f, cem.z);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return RadarFoto(av, "aviao_radar_destino_longe");
                RadarCarta.QaAlvo(null);
                AviaoRadar.QaDestino = null;
                float rumo0 = av.F.Rumo();
                bool ok = false;

                if (parte != "terra" && parte != "pancadas" && parte != "cockpit")
                {
                    // taxi
                    av.F.Acelerador = 0.3f;
                    yield return Voar(10f, f => Segurar(f, 0f, 0f, rumo0), f => false, r => ok = r);
                    Ok(av.F != null && av.F.Motor && av.F.NaAgua && av.F.Vel.magnitude > 1.5f, $"taxiou na agua ({av.F?.Vel.magnitude:0.0} m/s)");

                    // decolagem
                    av.F.FlapAlvo = 0.5f;
                    av.F.Acelerador = 1f;
                    float decT = Time.time;
                    yield return Voar(45f, f => Segurar(f, f.VelAr < 21f ? 2f : (f.Altura < 35f ? 9f : 5f), 0f, rumo0), f => f.Altura > 35f, r => ok = r);
                    Ok(ok, $"decolou e subiu a 35 m ({Time.time - decT:0} s)");
                    if (!ok) yield break;
                    yield return AviaoFoto("aviao_voo_fora", true);
                    AviaoPiloto.TrocarCamera();
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return AviaoFoto("aviao_voo_3p", false);
                    AviaoPiloto.TrocarCamera();

                    // voo nivelado, curva e velocidade
                    av.F.FlapAlvo = 0f;
                    yield return Voar(20f, f => Segurar(f, 1.5f + (45f - f.Altura) * 0.15f, 0f, rumo0), f => false, r => ok = r);
                    Ok(av.F != null && av.F.VelAr > 40f, $"rapido: {av.F?.VelAr * 3.6f:0} km/h nivelado (barco ~50)");
                    yield return AviaoFoto("aviao_voo_cockpit", false);
                    float r1 = av.F.Rumo();
                    yield return Voar(12f, f => { f.Acelerador = 0.8f; Segurar(f, 3f + (45f - f.Altura) * 0.12f, 30f); }, f => false, r => ok = r);
                    Ok(av.F != null && Mathf.Abs(Mathf.DeltaAngle(r1, av.F.Rumo())) > 40f, $"curva de 30 graus virou {Mathf.DeltaAngle(r1, av.F?.Rumo() ?? r1):0} graus");
                    yield return Voar(6f, f => Segurar(f, 3f + (45f - f.Altura) * 0.12f, 0f), f => false, r => ok = r);

                    // estol
                    bool aviso = false, estol = false;
                    yield return Voar(25f, f => { f.Acelerador = 0f; Segurar(f, 25f, 0f); aviso |= f.AvisoEstol; estol |= f.Estol; }, f => f.Estol, r => ok = r, 1f);
                    Ok(aviso, "sino do estol tocou antes do estol");
                    Ok(estol, "estolou com motor cortado e nariz alto");
                    yield return AviaoFoto("aviao_estol", false);
                    yield return Voar(15f, f => { f.Acelerador = 1f; Segurar(f, f.VelAr < 27f ? -15f : 4f, 0f); }, f => f.VelAr > 30f && f.Vel.y > -1f, r => ok = r, 1f);
                    Ok(ok, "saiu do estol (nariz para baixo e motor)");
                    yield return Voar(20f, f => Segurar(f, 3f + (40f - f.Altura) * 0.15f, 0f), f => f.Altura > 30f, r => ok = r);

                    // pouso na agua
                    yield return Voar(120f, f =>
                    {
                        f.FlapAlvo = 1f;
                        if (f.Altura > 1.5f && f.FracaoAgua < 0.01f)
                        {
                            float vyAlvo = f.Altura > 15f ? -3f : -1.2f;
                            f.Acelerador = Mathf.Clamp(0.35f + (24f - f.VelAr) * 0.12f, 0.1f, 1f);
                            Segurar(f, 2f + (vyAlvo - f.Vel.y) * 3f, 0f);
                        }
                        else { f.Acelerador = 0f; Segurar(f, 5f, 0f); }
                    }, f => f.FracaoAgua > 0.2f && f.Vel.magnitude < 3f, r => ok = r);
                    Ok(ok && av.F != null, "pousou na agua sem capotar");
                    yield return AviaoFoto("aviao_pousou_agua", true);
                }

                if (av.F != null && (tudo || parte == "pancadas")) yield return Pancadas(av);

                // pouso na neve: a faixa costeira do noroeste da Geleira (rumo 22), vindo do mar
                if (av.F != null && (tudo || parte == "terra"))
                {
                    var raiz = new Vector3(ModIslands.ById[41].WorldPos.x, ModIslands.WaterY, ModIslands.ById[41].WorldPos.z);
                    var ini = raiz + new Vector3(-42.01f, 0.86f, 7.41f);
                    var fimF = raiz + new Vector3(-32.65f, 1.00f, 30.59f);
                    bool temPista = AviaoMissao.Pista(out var pIni, out var pFim);
                    Ok(temPista && GameObject.Find("ArqPistaGelo"), "pista de gelo na Geleira");
                    if (temPista) { ini = pIni; fimF = pFim; }
                    var dir = (fimF - ini); dir.y = 0f; dir.Normalize();
                    float rumoPista = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    // a faixa tem so ~25 m: toque curto e lento (prova o contato dos esquis e o freio no chao do jogo);
                    // a aproximacao longa fica para a pista de gelo da fase 2
                    var toque = ini + dir * (temPista ? 12f : 2f);
                    float chaoIni = Physics.Raycast(ini + Vector3.up * 10f, Vector3.down, out var hIni, 30f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) ? hIni.point.y : ini.y;
                    toque.y = chaoIni;
                    var comeco = temPista ? toque - dir * 260f : ini - dir * 3f;
                    comeco.y = chaoIni + (temPista ? 26f : 1.0f);
                    av.QaTeleporte(comeco, rumoPista, temPista ? 24f : 15f);
                    if (!temPista) av.F.Acelerador = 0f;
                    yield return new WaitForSecondsRealtime(0.3f);
                    yield return Voar(60f, f =>
                    {
                        f.FlapAlvo = 1f;
                        var paraToque = toque - f.Origem; paraToque.y = 0f;
                        float dist = Vector3.Dot(paraToque, dir);
                        float hChao = f.Origem.y - toque.y;
                        if (dist > 3f && f.FracaoChao < 0.01f && hChao > 1.2f)
                        {
                            float altAlvo = dist * Mathf.Tan(5.5f * Mathf.Deg2Rad) + 0.8f;
                            float vyAlvo = Mathf.Clamp((altAlvo - hChao) * 0.6f - 2.3f, -4f, 1f);
                            f.Acelerador = Mathf.Clamp(0.35f + (21f - f.VelAr) * 0.12f, 0.05f, 1f);
                            Segurar(f, 2f + (vyAlvo - f.Vel.y) * 3f, 0f, rumoPista);
                        }
                        else { f.Acelerador = 0f; Segurar(f, 6f, 0f, rumoPista); Content.Aviao.QaFreio = f.FracaoChao > 0.2f; }
                    }, f => f.FracaoChao > 0.5f && f.Vel.magnitude < 1.5f, r => ok = r, 1f);
                    Content.Aviao.QaFreio = false;
                    Ok(ok && av.F != null && av.F.NoChao && !av.F.NaAgua, "pousou na neve, nos esquis");
                    yield return AviaoFoto("aviao_pousou_neve", true);
                }

                // sair
                Content.Aviao.QaComandos = null;
                if (av.F != null)
                {
                    av.F.Acelerador = 0f;
                    for (float t = 0; t < 8f && av.F != null && av.F.Vel.magnitude > 3.5f; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                }
                av.SairLocal();
                yield return new WaitForSecondsRealtime(1.5f);
                Ok(AviaoPiloto.Lugar < 0 && rig && !rig.isKinematic, "saiu do aviao (corpo solto)");
                Ok(AviaoRede.Atual.Piloto == AviaoRede.Ninguem, "anfitriao soltou o assento");

                // 4 lugares: entra em cada assento de passageiro e confere que o corpo fica preso nele
                for (byte l = 1; l < AviaoRede.Lugares; l++)
                {
                    yield return AviaoEntrar(l);
                    Ok(AviaoPiloto.Lugar == l && AviaoRede.AssentoDe(AviaoRede.Atual, p.ObjectId) == l, $"entrou no assento {l}");
                    yield return new WaitForSecondsRealtime(0.8f);
                    float d = Vector3.Distance(p.Transform.position - av.transform.up * 0.9f, av.Assento(l));
                    Ok(d < 0.6f, $"corpo no assento {l} ({d:0.00} m)");
                    yield return AviaoFoto("aviao_assento_" + l, false);
                    av.SairLocal();
                    yield return new WaitForSecondsRealtime(1f);
                    Ok(AviaoPiloto.Lugar < 0, $"saiu do assento {l}");
                }
                // embarque "qualquer": o primeiro livre e o do piloto
                AviaoRede.PedirAssento(AviaoRede.Qualquer, true);
                yield return new WaitForSecondsRealtime(1f);
                Ok(AviaoPiloto.Lugar == 0, "embarque pelo E vira piloto quando o cockpit esta livre");
                if (AviaoPiloto.Lugar >= 0) { av.SairLocal(); yield return new WaitForSecondsRealtime(1f); }
                Log($"  jogador em {p.Transform.position}, aviao em {av.transform.position}");
            }

            if (tudo || parte == "pisar")
            {
                Log("[qa] aviao: subir e andar no aviao (colisao pisavel)");
                if (AviaoPiloto.Lugar >= 0) { av.SairLocal(); yield return new WaitForSecondsRealtime(1f); }
                Ok(av.ColRaiz && av.ColRaiz.gameObject.activeInHierarchy && av.ColRaiz.childCount > 0, $"colisores do aviao ativos ({(av.ColRaiz ? av.ColRaiz.childCount : 0)})");
                int camada = av.ColRaiz ? av.ColRaiz.GetChild(0).gameObject.layer : 0;
                var cx = av.Modelo.Caixa;
                var lugares = new (string nome, Vector3 local)[]
                {
                    ("asa esquerda", new Vector3(cx.min.x * 0.55f, cx.max.y + 2f, av.Modelo.Marca("piv_aileron_l", Vector3.zero).z + 0.6f)),
                    ("boia esquerda", av.Modelo.Marca("apoio_boia_l", new Vector3(cx.min.x * 0.85f, 0f, 0f)) + Vector3.up * 3f),
                    ("casco (proa)", new Vector3(0f, cx.max.y + 2f, cx.max.z - 1.2f)),
                    ("cockpit (lugar 2)", av.AssentoLocal(2) + Vector3.up * 3f),
                };
                foreach (var (nome, local) in lugares)
                {
                    var de = av.transform.TransformPoint(local);
                    if (!Physics.Raycast(de, Vector3.down, out var hit, 12f, 1 << camada, QueryTriggerInteraction.Ignore))
                    {
                        Ok(false, $"{nome}: nenhuma superficie pisavel embaixo de {local}");
                        continue;
                    }
                    p.LocalTeleport(hit.point + Vector3.up * 1.2f, av.transform.eulerAngles.y, true);
                    yield return new WaitForSecondsRealtime(1.2f);
                    var chao = p.Movement.CurGroundTransform;
                    bool noAviao = p.Movement.Grounded && chao && chao.IsChildOf(av.ColRaiz);
                    Ok(noAviao, $"em pe na {nome} ({(chao ? chao.name : "nada")}, altura {p.Transform.position.y - hit.point.y:0.00} m acima)");
                    yield return Overhead(hit.point, "aviao_pisar_" + nome.Split(' ')[0], 7f);
                }
                // carona: em pe na asa com o aviao taxiando devagar, e caindo quando ele corre
                {
                    var local = new Vector3(cx.min.x * 0.55f, cx.max.y + 2f, av.Modelo.Marca("piv_aileron_l", Vector3.zero).z + 0.6f);
                    var de = av.transform.TransformPoint(local);
                    if (Physics.Raycast(de, Vector3.down, out var hit, 12f, 1 << camada, QueryTriggerInteraction.Ignore))
                    {
                        p.LocalTeleport(hit.point + Vector3.up * 1.2f, av.transform.eulerAngles.y, true);
                        yield return new WaitForSecondsRealtime(1.2f);
                        var rel0 = av.transform.InverseTransformPoint(p.Transform.position);
                        var vel = av.transform.forward * 3f;
                        float t0 = Time.time;
                        while (Time.time - t0 < 4f) { yield return new WaitForFixedUpdate(); av.QaArrastar(vel, Time.fixedDeltaTime); }
                        yield return new WaitForSecondsRealtime(0.3f);
                        var rel1 = av.transform.InverseTransformPoint(p.Transform.position);
                        Ok((rel1 - rel0).magnitude < 0.8f && p.Movement.Grounded, $"carona a 3 m/s: andou junto (desvio {(rel1 - rel0).magnitude:0.00} m em 12 m)");
                        vel = av.transform.forward * 20f;
                        t0 = Time.time;
                        while (Time.time - t0 < 1.5f) { yield return new WaitForFixedUpdate(); av.QaArrastar(vel, Time.fixedDeltaTime); }
                        av.Vel = 0f;
                        yield return new WaitForSecondsRealtime(1f);
                        var rel2 = av.transform.InverseTransformPoint(p.Transform.position);
                        Ok((rel2 - rel1).magnitude > 5f, $"a 20 m/s o aviao escorrega debaixo dos pes (ficou {(rel2 - rel1).magnitude:0.0} m para tras)");
                        Log($"  depois: jogador em {p.Transform.position}, na agua {p.Transform.position.y < WaterManager.GetWaterHeight(p.Transform.position) + 0.2f}");
                    }
                }
                AviaoRede.ResgatarNaRampa();
                yield return new WaitForSecondsRealtime(1f);
            }

            if (tudo || parte == "barco")
            {
                Log("[qa] o barco do jogo continua funcionando");
                var boat = BoatManager.Boat;
                Ok(boat, "barco existe");
                if (boat)
                {
                    p.LocalTeleport(boat.VisualBoat.position + Vector3.up * 1.5f, 0f, true);
                    yield return new WaitForSecondsRealtime(1f);
                    Server.Instance.SetDriver(p);
                    yield return new WaitForSecondsRealtime(1f);
                    Ok(boat.Driver == p, "pilotando o barco");
                    var b0 = boat.VisualBoat.position;
                    for (float t = 0; t < 5f; t += 0.1f) { BarcoComando(boat, 0f, 1f); yield return new WaitForSecondsRealtime(0.1f); }
                    Ok(Vector3.Distance(boat.VisualBoat.position, b0) > 2f, $"barco andou {Vector3.Distance(boat.VisualBoat.position, b0):0.0} m");
                    BarcoComando(boat, 0f, 0f);
                    yield return new WaitForSecondsRealtime(0.3f);
                    Server.Instance.SetDriver(null);
                    yield return new WaitForSecondsRealtime(1f);
                    Ok(boat.Driver == null, "saiu do barco");
                }
            }
        }
    }
}
