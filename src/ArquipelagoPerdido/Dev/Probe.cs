using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>Relatorio dos dados do jogo (itens, iscas, criaturas, sons) para desenhar o conteudo do mod.</summary>
    internal static class Probe
    {
        public static void DumpAll()
        {
            string dir = System.IO.Path.Combine(Plugin.Dir, "dump");
            Directory.CreateDirectory(dir);
            Write(dir, "items.txt", DumpItems);
            Write(dir, "baits.txt", DumpBaits);
            Write(dir, "misc.txt", DumpMisc);
            Plugin.L.LogInfo("Relatorio gravado em " + dir);
        }

        private static void Write(string dir, string file, Action<StringBuilder> f)
        {
            var sb = new StringBuilder();
            try { f(sb); }
            catch (Exception e) { sb.AppendLine("ERRO: " + e); }
            File.WriteAllText(System.IO.Path.Combine(dir, file), sb.ToString());
        }

        private static void DumpItems(StringBuilder sb)
        {
            foreach (Item it in Resources.LoadAll<Item>("Items").OrderBy(i => i.ID))
            {
                sb.AppendLine($"=== [{it.ID}] {it.name}  ({it.GetType().Name})  nome='{SafeName(it)}' custo={it.Cost}{it.Currency} valor={it.DefaultWorth}");
                foreach (var c in it.GetComponents<MonoBehaviour>())
                {
                    if (c == null || c.GetType().Assembly != typeof(Item).Assembly) continue;
                    sb.AppendLine("  <" + c.GetType().Name + ">");
                    DumpFields(sb, c, c.GetType(), "    ", 0);
                }
                foreach (var r in it.GetComponentsInChildren<Renderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    var smr = r as SkinnedMeshRenderer;
                    Mesh m = mf ? mf.sharedMesh : smr ? smr.sharedMesh : null;
                    sb.AppendLine($"  render {TPath(r.transform, it.transform)} mesh={(m ? m.name + " v" + m.vertexCount + " b" + Fmt(m.bounds.size) : "-")} mats={string.Join(",", r.sharedMaterials.Select(x => x ? x.name + "/" + (x.shader ? x.shader.name : "?") : "null"))} lossy={Fmt(r.transform.lossyScale)}");
                }
                foreach (var a in it.GetComponentsInChildren<Animation>(true))
                {
                    sb.AppendLine($"  anim {TPath(a.transform, it.transform)}: " + string.Join(",", a.Cast<AnimationState>().Select(s => s.name + ":" + s.length.ToString("0.00"))));
                }
                foreach (var col in it.GetComponentsInChildren<Collider>(true))
                    sb.AppendLine($"  col {TPath(col.transform, it.transform)} {col.GetType().Name} trig={col.isTrigger} layer={LayerMask.LayerToName(col.gameObject.layer)}");
                foreach (var rb in it.GetComponentsInChildren<Rigidbody>(true))
                    sb.AppendLine($"  rig {TPath(rb.transform, it.transform)} mass={rb.mass}");
                var nob = it.GetComponent<FishNet.Object.NetworkObject>();
                if (nob) sb.AppendLine($"  nob prefabId={nob.PrefabId} spawnableCol={nob.SpawnableCollectionId} isGlobal={nob.IsGlobal}");
            }
        }

        private static void DumpBaits(StringBuilder sb)
        {
            foreach (var b in GameInfo.AllBaits)
            {
                if (b == null) { sb.AppendLine("null"); continue; }
                sb.AppendLine($"=== [{GameInfo.GetIndexOfBait(b)}] {b.name} custo={b.Cost} perda={b.LostOnBaitChance} tempo={b.CatchTimeMinMax} reel={b.RequireReelingToCatch} mesh={(b.Mesh ? b.Mesh.name : "-")}");
                foreach (var w in b.ItemWeights)
                    sb.AppendLine($"   {w.Weight,6:0.##}  {(w.Fishable ? w.Fishable.name : "null")} -> {(w.Fishable && w.Fishable.ItemToSpawn ? w.Fishable.ItemToSpawn.name + " #" + w.Fishable.ItemToSpawn.ID : "-")}");
            }
            sb.AppendLine();
            sb.AppendLine("Criaturas do diario:");
            for (int i = 0; i < GameInfo.AllCreatureCount; i++)
            {
                var c = GameInfo.GetCreature(i);
                sb.AppendLine($"  {i}: #{c.ID} {c.name} boss={c.BossType} valor={c.DefaultWorth}{c.Currency}");
            }
        }

        private static void DumpMisc(StringBuilder sb)
        {
            var nm = FishNet.InstanceFinder.NetworkManager;
            sb.AppendLine("SpawnablePrefabs: " + (nm ? nm.SpawnablePrefabs.GetObjectCount().ToString() : "sem NetworkManager"));
            if (nm)
            {
                for (int i = 0; i < nm.SpawnablePrefabs.GetObjectCount(); i++)
                {
                    var o = nm.SpawnablePrefabs.GetObject(true, i);
                    sb.AppendLine($"  {i}: {(o ? o.name : "null")}");
                }
            }
            sb.AppendLine();
            var ps = Resources.FindObjectsOfTypeAll<Player>();
            foreach (var p in ps.Take(1))
            {
                sb.AppendLine("Player prefab " + p.name);
                var inv = p.GetComponent<PlayerInventory>();
                if (inv) DumpFields(sb, inv, typeof(PlayerInventory), "  ", 0);
            }
            sb.AppendLine();
            sb.AppendLine("Sons (ClipsInPath):");
            try
            {
                var clips = SettingsInstance.Settings.ClipsInPath;
                foreach (var c in clips.Where(c => c)) sb.AppendLine($"  {c.name}  {c.length:0.00}s {c.frequency}Hz ch{c.channels}");
            }
            catch (Exception e) { sb.AppendLine("  " + e.Message); }
            sb.AppendLine();
            sb.AppendLine("Materiais carregados:");
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader && m.shader.name.StartsWith("Shader Graphs/")).OrderBy(m => m.name))
                sb.AppendLine($"  {m.name}  [{m.shader.name}]  props={string.Join(",", m.GetTexturePropertyNames())}");
            sb.AppendLine();
            sb.AppendLine("Camadas:");
            for (int i = 0; i < 32; i++) { var n = LayerMask.LayerToName(i); if (!string.IsNullOrEmpty(n)) sb.AppendLine($"  {i}: {n}"); }
        }

        internal static void DumpFields(StringBuilder sb, object o, Type t, string ind, int depth)
        {
            var seen = new HashSet<string>();
            for (var tt = t; tt != null && tt != typeof(MonoBehaviour) && tt != typeof(object) && tt.Name != "NetworkBehaviour" && tt != typeof(ScriptableObject); tt = tt.BaseType)
            {
                foreach (var f in tt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.Name.StartsWith("NetworkInitialize") || !seen.Add(f.Name)) continue;
                    bool ser = f.IsPublic || f.GetCustomAttributes(typeof(SerializeField), true).Length > 0;
                    if (!ser || f.IsNotSerialized) continue;
                    object v; try { v = f.GetValue(o); } catch { continue; }
                    sb.AppendLine(ind + f.Name + " = " + Fmt(v, ind, depth));
                }
            }
        }

        private static string Fmt(object v, string ind = "", int depth = 0)
        {
            if (v == null) return "null";
            if (v is UnityEngine.Object uo) return uo ? $"'{uo.name}'<{uo.GetType().Name}>" : "null";
            if (v is string s) return "\"" + s + "\"";
            if (v is Vector3 v3) return $"({v3.x:0.###},{v3.y:0.###},{v3.z:0.###})";
            if (v is Vector2 v2) return $"({v2.x:0.###},{v2.y:0.###})";
            var t = v.GetType();
            if (t.IsPrimitive || t.IsEnum || v is decimal) return v.ToString();
            if (t.Name.StartsWith("SyncVar")) { var p = t.GetProperty("Value"); return "sync:" + Fmt(p?.GetValue(v), ind, depth); }
            if (t.FullName != null && t.FullName.StartsWith("UnityEngine.Localization")) return "loc";
            if (v is IList list)
            {
                if (depth > 2) return $"[{list.Count}]";
                var parts = new List<string>();
                int n = 0;
                foreach (var e in list) { if (n++ >= 40) { parts.Add("..."); break; } parts.Add(Fmt(e, ind + "  ", depth + 1)); }
                return $"[{list.Count}] " + string.Join(" | ", parts);
            }
            if (t.IsSerializable && depth <= 2)
            {
                var sb = new StringBuilder("{");
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (f.GetCustomAttributes(typeof(SerializeField), true).Length == 0 && !f.IsPublic) continue;
                    object fv; try { fv = f.GetValue(v); } catch { continue; }
                    string fname = f.Name.Replace("<", "").Replace(">k__BackingField", "");
                    sb.Append(fname).Append('=').Append(Fmt(fv, ind, depth + 1)).Append(' ');
                }
                return sb.Append('}').ToString();
            }
            return v.ToString();
        }

        private static string Fmt(Vector3 v) => $"({v.x:0.###},{v.y:0.###},{v.z:0.###})";

        private static string TPath(Transform t, Transform root)
        {
            string p = t.name;
            while (t != root && t.parent != null) { t = t.parent; if (t != root) p = t.name + "/" + p; }
            return p;
        }

        private static string SafeName(Item it)
        {
            try { return it.GetName(); } catch { return "?"; }
        }
    }

    [HarmonyPatch(typeof(GameInfo), "Awake")]
    internal static class ProbeHook
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(GameInfo __instance)
        {
            if (!Plugin.DumpData.Value) return;
            __instance.StartCoroutine(Later());
        }

        private static IEnumerator Later()
        {
            yield return new WaitForSeconds(3f);
            Probe.DumpAll();
            if (Plugin.QuitAfterDump.Value) Application.Quit();
        }
    }
}
