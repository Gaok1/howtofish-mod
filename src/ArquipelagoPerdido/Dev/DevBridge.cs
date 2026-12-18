using System;
using HarmonyLib;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Ponte de teste (so com DevMode): o mod le comandos de BepInEx/plugins/ArquipelagoPerdido/dev/cmd.txt,
    /// executa em ordem e responde em dev/out/log.txt; fotos vao para dev/out/*.png.
    /// Comandos (um por linha, # comenta):
    ///   wait s | game /comando | island recife|geleira|cemiterio
    ///   tp x y z [yaw] | tpm marcador [dx dy dz] [yaw] | look pitch yaw
    ///   hold nomeDoItem (de graca, na mao) | drop
    ///   shot nome [larguraMax]               foto da tela do jogo (com a arma na mao, UI...)
    ///   cam x y z pitch yaw nome [fov]       camera livre no mundo
    ///   camm marcador dx dy dz pitch yaw nome [fov]   camera livre relativa a um marcador da ilha do mod
    ///   studio item|obj|tmpl|model nome saida  copia so o visual num estudio no ceu e fotografa de 4 lados
    ///   find trecho | where | held
    /// </summary>
    internal sealed partial class DevBridge : MonoBehaviour
    {
        private static string Dir => Path.Combine(Plugin.Dir, "dev");
        private static string Out => Path.Combine(Dir, "out");
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private bool _busy;
        private float _next;

        public static void Ensure()
        {
            if (!Plugin.DevMode.Value || Runner.Instance.GetComponent<DevBridge>()) return;
            Directory.CreateDirectory(Out);
            Application.runInBackground = true;
            Runner.Instance.gameObject.AddComponent<DevBridge>();
            Log("pronto");
        }

        internal static void Trace(string s) => Log(s);

        private static void Log(string s)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {s}";
            Plugin.L.LogInfo("[devbridge] " + s);
            try { File.AppendAllText(Path.Combine(Out, "log.txt"), line + "\n", Encoding.UTF8); } catch { }
        }

        private void Update()
        {
            if (_busy || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            var f = Path.Combine(Dir, "cmd.txt");
            if (!File.Exists(f)) return;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(f);
                File.Delete(f);
            }
            catch { return; }
            StartCoroutine(RunAll(lines));
        }

        private IEnumerator RunAll(string[] lines)
        {
            _busy = true;
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                Log("> " + line);
                IEnumerator step = null;
                try { step = Exec(line); }
                catch (Exception e) { Log("ERRO " + e.Message); }
                if (step != null)
                {
                    while (true)
                    {
                        object cur;
                        try
                        {
                            if (!step.MoveNext()) break;
                            cur = step.Current;
                        }
                        catch (Exception e) { Log("ERRO " + e); break; }
                        yield return cur;
                    }
                }
            }
            Log("fim");
            _busy = false;
        }

        private static float F(string s) => float.Parse(s, Inv);

        private IEnumerator Exec(string line)
        {
            var a = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var p = Player.LocalPlayer;
            switch (a[0].ToLowerInvariant())
            {
                case "wait":
                    yield return new WaitForSecondsRealtime(F(a[1]));
                    break;
                case "game":
                    DazedCommands.IsServerCommand(line.Substring(5).Trim());
                    yield return null;
                    break;
                case "island":
                    DazedCommands.IsServerCommand("/island " + a[1]);
                    yield return new WaitForSecondsRealtime(4f);
                    break;
                case "islandid":
                    OnlineIslandManager.TpToSpecificIsland((byte)int.Parse(a[1]));
                    yield return new WaitForSecondsRealtime(F(a.Length > 2 ? a[2] : "8"));
                    break;
                case "tp":
                    p.LocalTeleport(new Vector3(F(a[1]), F(a[2]), F(a[3])), a.Length > 4 ? F(a[4]) : 0f, true);
                    yield return new WaitForSecondsRealtime(0.5f);
                    break;
                case "tpm":
                {
                    var off = a.Length > 4 ? new Vector3(F(a[2]), F(a[3]), F(a[4])) : Vector3.zero;
                    if (!MarkerWorld(a[1], off, out var pos, out var rot)) { Log("marcador nao achado"); yield break; }
                    float yaw = a.Length > 5 ? F(a[5]) : rot.eulerAngles.y;
                    p.LocalTeleport(pos, yaw, true);
                    yield return new WaitForSecondsRealtime(0.5f);
                    break;
                }
                case "lookm":
                {
                    // lookm marcador [dy]: vira a camera pro marcador da ilha
                    if (!MarkerWorld(a[1], new Vector3(0f, a.Length > 2 ? F(a[2]) : 0f, 0f), out var mpos, out _)) { Log("marcador nao achado"); break; }
                    var d = mpos - p.Camera.CamTransform.position;
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                    R.Set(typeof(PlayerCamera), p.Camera, "_rot", new Vector3(pitch, yaw, 0f));
                    yield return null;
                    break;
                }
                case "look":
                {
                    var pc = p.Camera;
                    R.Set(typeof(PlayerCamera), pc, "_rot", new Vector3(F(a[1]), F(a[2]), 0f));
                    yield return null;
                    break;
                }
                case "hold":
                {
                    var item = FindItem(a[1]);
                    if (!item) { Log("item nao achado: " + a[1]); yield break; }
                    // larga (apaga) o que estiver na mao: com a barra cheia o jogo nao troca
                    var prev = p.Holding.HeldItem;
                    if (prev)
                    {
                        prev.Despawn();
                        for (float t = 0f; t < 2f && p.Holding.HeldItem; t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
                    }
                    p.Hands.PrepareForItemPickup(item.ID);
                    Server.Instance.BuyItem(item.ID, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity, true);
                    // espera o item chegar na mao de verdade (dono local definido)
                    for (float t = 0f; t < 5f; t += 0.1f)
                    {
                        var hh = p.Holding.HeldItem;
                        if (hh && hh.ID == item.ID && R.Get<Player>(typeof(Item), hh, "_holder")) break;
                        yield return new WaitForSecondsRealtime(0.1f);
                    }
                    yield return new WaitForSecondsRealtime(0.5f);
                    Log("segurando " + (p.Holding.HeldItem ? p.Holding.HeldItem.name : "nada"));
                    break;
                }
                case "shot":
                    yield return new WaitForEndOfFrame();
                    Save(ScreenCapture.CaptureScreenshotAsTexture(), a[1], a.Length > 2 ? int.Parse(a[2]) : 1280);
                    break;
                case "cam":
                    yield return FreeCam(new Vector3(F(a[1]), F(a[2]), F(a[3])), Quaternion.Euler(F(a[4]), F(a[5]), 0), a[6], a.Length > 7 ? F(a[7]) : 60f);
                    break;
                case "camm":
                {
                    if (!MarkerWorld(a[1], new Vector3(F(a[2]), F(a[3]), F(a[4])), out var pos, out var rot)) { Log("marcador nao achado"); yield break; }
                    yield return FreeCam(pos, rot * Quaternion.Euler(F(a[5]), F(a[6]), 0), a[7], a.Length > 8 ? F(a[8]) : 60f);
                    break;
                }
                case "studio":
                    yield return Studio(a[1], a[2], a[3]);
                    break;
                case "find":
                    foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                                 .Where(t => t.name.IndexOf(a[1], StringComparison.OrdinalIgnoreCase) >= 0).Take(40))
                        Log($"  {PathOf(t)} pos={t.position} rot={t.eulerAngles} scale={t.lossyScale}");
                    break;
                case "near":
                {
                    // renderers perto de um ponto (ou de um objeto): o que compoe uma loja do jogo
                    Vector3 c;
                    float r;
                    if (a.Length >= 5) { c = new Vector3(F(a[1]), F(a[2]), F(a[3])); r = F(a[4]); }
                    else
                    {
                        var o = FindObj(a[1]);
                        if (!o) { Log("nao achei " + a[1]); break; }
                        c = o.position; r = a.Length > 2 ? F(a[2]) : 4f;
                    }
                    foreach (var rd in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                                 .Where(x => (x.bounds.ClosestPoint(c) - c).sqrMagnitude < r * r).Take(80))
                    {
                        var mf = rd.GetComponent<MeshFilter>();
                        Log($"  {PathOf(rd.transform)} mesh={(mf && mf.sharedMesh ? mf.sharedMesh.name : (rd is SkinnedMeshRenderer sk && sk.sharedMesh ? sk.sharedMesh.name : "-"))} pos={rd.transform.position} rot={rd.transform.eulerAngles} sc={rd.transform.lossyScale} caixa={rd.bounds.size} mats={string.Join(",", rd.sharedMaterials.Where(m => m).Select(m => m.name + "/" + m.shader.name))}");
                    }
                    break;
                }
                case "camat":
                {
                    // camat objeto dist pitch yaw nome [fov]: camera orbitando um objeto da cena
                    var o = FindObj(a[1]);
                    if (!o) { Log("nao achei " + a[1]); break; }
                    var rot = Quaternion.Euler(F(a[3]), F(a[4]), 0f);
                    yield return FreeCam(o.position - rot * Vector3.forward * F(a[2]), rot, a[5], a.Length > 6 ? F(a[6]) : 60f);
                    break;
                }
                case "fire":
                {
                    // dispara/golpeia com o item da mao (n vezes), como se apertasse o botao
                    var h = p.Holding.HeldItem;
                    int n = a.Length > 1 ? int.Parse(a[1]) : 1;
                    for (float t = 0f; t < 3f && h && !R.Get<Player>(typeof(Item), h, "_holder"); t += 0.1f)
                        yield return new WaitForSecondsRealtime(0.1f);
                    for (int i = 0; i < n && h; i++)
                    {
                        if (h is Weapon w) AccessTools.Method(typeof(Weapon), "Shoot").Invoke(w, null);
                        else if (h is Melee m) AccessTools.Method(typeof(Melee), "FindAttackTarget").Invoke(m, new object[] { false, 0 });
                        else Log("  item da mao nao e arma");
                        yield return new WaitForSecondsRealtime(a.Length > 2 ? F(a[2]) : 0.9f);
                    }
                    break;
                }
                case "rig":
                {
                    // rig item: hierarquia e pose de descanso dos ossos da arma (com as maos) + clipes do Animator -> json
                    var item = FindItem(a[1]);
                    if (!item) { Log("item nao achado"); break; }
                    var sb = new StringBuilder();
                    var smrs = item.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    var allBones = smrs.SelectMany(x => x.bones).Where(x => x).Distinct().ToList();
                    var root = allBones.Count > 0 ? allBones[0] : item.transform;
                    while (root.parent && root.parent != item.transform && allBones.Any(b => b.IsChildOf(root.parent))) root = root.parent;
                    sb.Append("{\"item\":\"").Append(item.name).Append("\",\"root\":\"").Append(root.name).Append("\",\"renderers\":[");
                    sb.Append(string.Join(",", smrs.Select(x => $"{{\"name\":\"{x.name}\",\"mesh\":\"{(x.sharedMesh ? x.sharedMesh.name : "")}\",\"rootBone\":\"{(x.rootBone ? x.rootBone.name : "")}\",\"bones\":[{string.Join(",", x.bones.Select(b => "\"" + (b ? b.name : "") + "\""))}]}}")));
                    sb.Append("],\"transforms\":[");
                    var all = root.GetComponentsInChildren<Transform>(true);
                    sb.Append(string.Join(",", all.Select(t => string.Format(Inv,
                        "{{\"name\":\"{0}\",\"parent\":\"{1}\",\"lp\":[{2},{3},{4}],\"lr\":[{5},{6},{7},{8}],\"ls\":[{9},{10},{11}],\"meshSpace\":[{12}]}}",
                        t.name, t == root ? "" : t.parent.name, t.localPosition.x, t.localPosition.y, t.localPosition.z,
                        t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w, t.localScale.x, t.localScale.y, t.localScale.z,
                        string.Join(",", MatrixRows(smrs.Length > 0 ? smrs[0].transform.worldToLocalMatrix * t.localToWorldMatrix : t.localToWorldMatrix))))));
                    // clipes legacy (Animation): Idle, Fire, Reload, Inspect... amostrados a 30 qps (pose local de cada osso)
                    sb.Append("],\"animationPath\":\"");
                    var an = item.GetComponentInChildren<Animation>(true);
                    sb.Append(an ? PathOf(an.transform) : "").Append("\",\"clips\":[");
                    var clips = new List<AnimationClip>();
                    if (an) foreach (AnimationState st in an) if (st.clip && !clips.Contains(st.clip)) clips.Add(st.clip);
                    var rest = all.Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToList();
                    bool firstClip = true;
                    foreach (var c in clips)
                    {
                        if (!firstClip) sb.Append(",");
                        firstClip = false;
                        string stateName = "";
                        foreach (AnimationState st in an) if (st.clip == c) { stateName = st.name; break; }
                        sb.Append(string.Format(Inv, "{{\"state\":\"{0}\",\"clip\":\"{1}\",\"length\":{2},\"wrap\":\"{3}\",\"frames\":[", stateName, c.name, c.length, c.wrapMode));
                        int nf = Mathf.Max(1, Mathf.CeilToInt(c.length * 30f));
                        for (int f = 0; f <= nf; f++)
                        {
                            float tt = Mathf.Min(c.length, f / 30f);
                            c.SampleAnimation(an.gameObject, tt);
                            if (f > 0) sb.Append(",");
                            sb.Append(string.Format(Inv, "{{\"t\":{0:0.###},\"b\":{{", tt));
                            sb.Append(string.Join(",", all.Where(t => t != root).Select(t => string.Format(Inv,
                                "\"{0}\":[{1:0.#####},{2:0.#####},{3:0.#####},{4:0.#####},{5:0.#####},{6:0.#####},{7:0.#####}]",
                                t.name, t.localPosition.x, t.localPosition.y, t.localPosition.z, t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w))));
                            sb.Append("}}");
                        }
                        sb.Append("]}");
                        foreach (var (t, lp, lr, ls) in rest) { t.localPosition = lp; t.localRotation = lr; t.localScale = ls; }
                    }
                    sb.Append("]}");
                    File.WriteAllText(System.IO.Path.Combine(Out, "rig_" + a[1] + ".json"), sb.ToString());
                    Log($"  rig {item.name}: {all.Length} transforms, {smrs.Length} renderers, {clips.Count} clipes [{string.Join(", ", clips.Select(c => c.name + " " + c.length.ToString("0.00", Inv) + "s"))}] em {(an ? PathOf(an.transform) : "-")}");
                    break;
                }
                case "inspect":
                {
                    // inspecao pelo caminho do jogo (animacao + sequencia de som), como apertar a tecla
                    var h = p.Holding.HeldItem as Tool;
                    if (!h) { Log("  item da mao nao e ferramenta"); break; }
                    AccessTools.Method(typeof(Tool), "PlayInspectAnim").Invoke(h, new object[] { true });
                    yield return null;
                    break;
                }
                case "chao":
                    yield return Content.SavePronto.Ground(p);
                    break;
                case "sndlog":
                    SoundTrace.On = a.Length < 2 || a[1] != "off";
                    Log("  rastreio de som " + (SoundTrace.On ? "ligado" : "desligado"));
                    break;
                case "animshot":
                {
                    // animshot Clipe t1,t2,... prefixo: congela o clipe da arma da mao em cada tempo e fotografa
                    var h = p.Holding.HeldItem;
                    var an = h ? h.GetComponentInChildren<Animation>(true) : null;
                    if (!an || !an[a[1]]) { Log("  sem clipe " + a[1]); break; }
                    var st = an[a[1]];
                    foreach (var ts in a[2].Split(','))
                    {
                        float t = F(ts);
                        an.Stop();
                        an.Play(a[1]);
                        st.time = t;
                        st.speed = 0f;
                        an.Sample();
                        yield return null;
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        Save(ScreenCapture.CaptureScreenshotAsTexture(), $"{a[3]}_{a[1]}_{t.ToString("0.00", Inv)}", 960);
                    }
                    st.speed = 1f;
                    an.Stop();
                    an.Play("Idle");
                    Log($"  {a[1]}: {a[2].Split(',').Length} fotos");
                    break;
                }
                case "anim":
                {
                    // anim Estado: toca um clipe da arma da mao (Inspect, Idle...)
                    var h = p.Holding.HeldItem;
                    var an = h ? h.GetComponentInChildren<Animation>(true) : null;
                    if (!an || !an[a[1]]) { Log("  sem clipe " + a[1]); break; }
                    an.Stop();
                    an.Play(a[1]);
                    Log($"  tocando {a[1]} ({an[a[1]].length:0.00}s)");
                    yield return null;
                    break;
                }
                case "throw":
                {
                    var h = p.Holding.HeldItem;
                    if (!h) { Log("  mao vazia"); break; }
                    Content.TridentThrow.Throw(h);
                    yield return null;
                    break;
                }
                case "raym":
                {
                    // raym marcador dy: raio para baixo a partir do marcador (o que tem de chao/colisao ali)
                    if (!MarkerWorld(a[1], new Vector3(0f, a.Length > 2 ? F(a[2]) : 5f, 0f), out var o, out _)) { Log("marcador nao achado"); break; }
                    foreach (var h in Physics.RaycastAll(o, Vector3.down, 60f, ~0, QueryTriggerInteraction.Collide).OrderBy(x => x.distance).Take(6))
                        Log($"  bate em {PathOf(h.collider.transform)} ({h.collider.GetType().Name}, trig={h.collider.isTrigger}, ativo={h.collider.enabled}) a {h.distance:0.0} m, y={h.point.y:0.0}");
                    var b = ModIslands.CurBuild;
                    if (b != null && b.Root)
                    {
                        var cols = b.Root.GetComponentsInChildren<Collider>(true);
                        Log($"  ilha {b.Def.Key}: {cols.Length} colisores ({cols.Count(c => c is MeshCollider)} de malha, {cols.Count(c => !c.enabled || !c.gameObject.activeInHierarchy)} desligados)");
                    }
                    break;
                }
                case "reload":
                {
                    // recarga como se apertasse R (a arma precisa ter atirado antes)
                    var h = p.Holding.HeldItem as Weapon;
                    if (!h) { Log("  item da mao nao e arma de fogo"); break; }
                    AccessTools.Method(typeof(Weapon), "LocalReload").Invoke(h, null);
                    yield return null;
                    break;
                }
                case "spawn":
                {
                    // spawn item dist: cria um item/criatura na frente do jogador (servidor)
                    var item = FindItem(a[1]);
                    if (!item) { Log("item nao achado: " + a[1]); break; }
                    var cam = p.Camera.CamTransform;
                    var fwd = cam.forward; fwd.y = 0; fwd.Normalize();
                    var pos = p.Transform.position + fwd * (a.Length > 2 ? F(a[2]) : 4f) + Vector3.up * (a.Length > 3 ? F(a[3]) : 0.5f);
                    var go = Object.Instantiate(item, pos, Quaternion.LookRotation(-fwd));
                    ExplosionManager.Instance.Spawn(go.gameObject);
                    Log($"  spawn {go.name} em {pos}");
                    yield return new WaitForSecondsRealtime(0.3f);
                    break;
                }
                case "mundo":
                {
                    // mundo aberto: ilhas carregadas, ativa, nevoa e corte da camera do jogador
                    Log($"  ativa={OnlineIslandManager.ActiveIsland} save={OnlineIslandManager.CurIsland} mini={OnlineIslandManager.CurMini} carregando={IslandManager.IsLoading}");
                    foreach (var s in Islands.OpenWorld.All)
                        Log($"  ilha {s.Id} em {s.Pos} tam {s.Size:0} spawn {(s.PlayerPoint ? s.PlayerPoint.position.ToString() : "-")} perto={(s == Islands.OpenWorld.Nearest(p.Transform.position))}");
                    Log($"  nevoa {RenderSettings.fog} {RenderSettings.fogMode} dens {RenderSettings.fogDensity:0.0000} cor {RenderSettings.fogColor} ini {RenderSettings.fogStartDistance} fim {RenderSettings.fogEndDistance}");
                    foreach (var dm in Object.FindObjectsByType<DecorationManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        Log($"  grama {dm.gameObject.scene.name}/{dm.name} ativo={dm.isActiveAndEnabled} dividido={R.Get<bool>(typeof(DecorationManager), dm, "_batchesSplit")} junta={Islands.OpenWorld.HasDecor(dm)}");
                    var cc = p.CurCam;
                    Log($"  camera {(cc ? cc.name : "-")} far {(cc ? cc.farClipPlane : 0):0} near {(cc ? cc.nearClipPlane : 0):0.00} jogador {p.Transform.position}");
                    break;
                }
                case "where":
                    Log($"  jogador {p.Transform.position} cam {p.Camera.CamTransform.position} {p.Camera.CamTransform.eulerAngles} ilha={(ModIslands.CurDef != null ? ModIslands.CurDef.Key : "-")}");
                    break;
                case "held":
                {
                    var h = p.Holding.HeldItem;
                    if (!h) { Log("  nada na mao"); break; }
                    var cam = p.Camera.CamTransform;
                    foreach (var r in h.GetComponentsInChildren<Renderer>(true))
                        Log($"  {PathOf(r.transform)} on={r.enabled && r.gameObject.activeInHierarchy} layer={LayerMask.LayerToName(r.gameObject.layer)} bounds(cam)={cam.InverseTransformPoint(r.bounds.center)} size={r.bounds.size}");
                    break;
                }
                default:
                {
                    var qa = Qa(a) ?? Ui(a) ?? Apostas(a) ?? Acerto(a) ?? Gatling(a) ?? Aviao(a) ?? Radar(a) ?? Mesa21(a);
                    if (qa == null) { Log("comando desconhecido"); break; }
                    yield return qa;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        private static string PathOf(Transform t)
        {
            var s = t.name;
            for (var x = t.parent; x; x = x.parent) s = x.name + "/" + s;
            return s;
        }

        private static IEnumerable<string> MatrixRows(Matrix4x4 m)
        {
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++) yield return m[r, c].ToString("0.#####", Inv);
        }

        private static Transform FindObj(string name) =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);

        private static Item FindItem(string name)
        {
            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            var k = name.Replace(" ", "").ToLowerInvariant();
            return nameTo.TryGetValue(k, out var it) ? it : nameTo.FirstOrDefault(kv => kv.Key.Contains(k)).Value;
        }

        private static bool MarkerWorld(string marker, Vector3 offset, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity;
            var b = ModIslands.CurBuild;
            if (b == null || !b.Root || !b.TryMarker(marker, out var lp, out var lr)) return false;
            rot = b.Root.rotation * lr;
            pos = b.Root.TransformPoint(lp) + rot * offset;
            return true;
        }

        private static void Save(Texture2D tex, string name, int maxW)
        {
            if (tex.width > maxW)
            {
                int h = Mathf.RoundToInt(tex.height * (maxW / (float)tex.width));
                var rt = RenderTexture.GetTemporary(maxW, h, 0);
                Graphics.Blit(tex, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var small = new Texture2D(maxW, h, TextureFormat.RGB24, false);
                small.ReadPixels(new Rect(0, 0, maxW, h), 0, 0);
                small.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(tex);
                tex = small;
            }
            var path = System.IO.Path.Combine(Out, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            Log("foto " + path);
        }

        private static Camera MakeCam(float fov)
        {
            var go = new GameObject("ArqDevCam");
            var cam = go.AddComponent<Camera>();
            var main = Player.LocalPlayer ? Player.LocalPlayer.CurCam : Camera.main;
            if (main) cam.CopyFrom(main);
            cam.fieldOfView = fov;
            cam.cullingMask = ~0;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 3000f;
            cam.enabled = false;
            return cam;
        }

        private static IEnumerator Render(Camera cam, int w, int h, Action<Texture2D> done)
        {
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.enabled = true;
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            // Na cópia de QA em segundo plano o Unity pode pular o desenho da câmera auxiliar.
            cam.enabled = false;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            Object.Destroy(rt);
            done(tex);
        }

        private static IEnumerator FreeCam(Vector3 pos, Quaternion rot, string name, float fov)
        {
            var cam = MakeCam(fov);
            cam.transform.SetPositionAndRotation(pos, rot);
            Texture2D tex = null;
            yield return Render(cam, 1280, 720, t => tex = t);
            Object.Destroy(cam.gameObject);
            Save(tex, name, 1280);
        }

        // ------------------------------------------------------------------ estudio

        private static readonly Vector3 StudioPos = new Vector3(0f, 600f, 0f);

        /// <summary>Copia so a parte visual (renderers) de um objeto, sem scripts, rede ou fisica.</summary>
        private static GameObject VisualCopy(GameObject src)
        {
            var holder = new GameObject("ArqStudioHolder");
            holder.SetActive(false);
            var copy = Object.Instantiate(src, holder.transform, false);
            for (int pass = 0; pass < 4; pass++)
                foreach (var c in copy.GetComponentsInChildren<Component>(true))
                {
                    if (!c || c is Transform || c is Renderer || c is MeshFilter) continue;
                    try { Object.DestroyImmediate(c); } catch { }
                }
            copy.transform.SetParent(null, false);
            copy.transform.SetPositionAndRotation(StudioPos, Quaternion.identity);
            Object.Destroy(holder);
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
            return copy;
        }

        private static IEnumerator Studio(string kind, string name, string outName)
        {
            GameObject src = null;
            switch (kind)
            {
                case "item":
                {
                    // como a vitrine da loja mostra: a malha do item (_mesh) no espaco da malha, com os materiais dela
                    var it = FindItem(name);
                    if (!it) break;
                    var mesh = R.Get<Mesh>(typeof(Item), it, "_mesh");
                    var rr = it.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r =>
                        (r is SkinnedMeshRenderer sk && sk.sharedMesh == mesh) || (r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh == mesh));
                    if (!mesh || !rr) { src = it.gameObject; break; }
                    var go = new GameObject("ArqStudioItem");
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = rr.sharedMaterials;
                    Log($"  malha {mesh.name} caixa {mesh.bounds.center} {mesh.bounds.size}");
                    src = go;
                    kind = "model";
                    break;
                }
                case "obj":
                    src = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .FirstOrDefault(t => t.name.Equals(name, StringComparison.OrdinalIgnoreCase) && t.gameObject.scene.IsValid())?.gameObject;
                    break;
                case "tmpl": { var t = Templates.Find(name); if (t) src = t.gameObject; break; }
                case "model":
                {
                    var go = new GameObject("ArqStudioModel");
                    Assets.Htfm.Spawn(Assets.Htfm.Load(name), go.transform, 0);
                    src = go;
                    break;
                }
            }
            if (!src) { Log("nao achei " + kind + " " + name); yield break; }
            var copy = kind == "model" ? src : VisualCopy(src);
            copy.transform.SetPositionAndRotation(StudioPos, Quaternion.identity);
            yield return null;

            var rs = copy.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (rs.Length == 0) { Log("sem renderers"); Object.Destroy(copy); yield break; }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            Log($"  estudio: {rs.Length} renderers, caixa centro {b.center - StudioPos} tamanho {b.size}");
            float radius = Mathf.Max(0.05f, b.extents.magnitude);
            var cam = MakeCam(35f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.78f, 0.80f, 0.82f);
            float dist = radius / Mathf.Sin(35f * 0.5f * Mathf.Deg2Rad) * 1.05f;
            var views = new[] { (10f, 0f), (20f, 45f), (10f, 90f), (60f, 180f) };
            const int S = 512;
            var sheet = new Texture2D(S * views.Length, S, TextureFormat.RGB24, false);
            for (int i = 0; i < views.Length; i++)
            {
                var rot = Quaternion.Euler(views[i].Item1, views[i].Item2, 0);
                cam.transform.SetPositionAndRotation(b.center - rot * Vector3.forward * dist, rot);
                Texture2D tex = null;
                yield return Render(cam, S, S, t => tex = t);
                sheet.SetPixels(i * S, 0, S, S, tex.GetPixels());
                Object.Destroy(tex);
            }
            sheet.Apply();
            Object.Destroy(cam.gameObject);
            Object.Destroy(copy);
            Save(sheet, outName, 4096);
        }
    }
}
