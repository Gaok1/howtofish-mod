using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Projeteis visiveis das armas do mod (so visual, cada cliente desenha os projeteis que ja recebe do jogo):
    /// bala de canhao e virote da besta seguem o projetil do jogo; o arpao (tiro instantaneo) voa ate o alvo;
    /// fumaca na boca da garrucha e do canhao.
    /// </summary>
    internal sealed class ProjectileVisuals : MonoBehaviour
    {
        private static ProjectileVisuals _inst;
        private static readonly Dictionary<Projectile, (GameObject go, float seen)> Live = new Dictionary<Projectile, (GameObject, float)>();
        private static readonly Dictionary<string, HtfmModel> Models = new Dictionary<string, HtfmModel>();

        private static ProjectileVisuals Inst
        {
            get
            {
                if (_inst) return _inst;
                var go = new GameObject("ArqProjectileVisuals");
                Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<ProjectileVisuals>();
                return _inst;
            }
        }

        private static GameObject Make(string model, float scale = 1f)
        {
            if (!Models.TryGetValue(model, out var m))
            {
                m = Htfm.Exists(model) ? Htfm.Load(model) : null;
                Models[model] = m;
            }
            if (m == null) return null;
            var go = Htfm.Spawn(m, null);
            go.transform.localScale = Vector3.one * scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static string ModelFor(byte id)
        {
            switch (id)
            {
                case WeaponPowers.Canhao: return "proj_bala_canhao";
                case WeaponPowers.Besta: return "proj_besta";
                default: return null;
            }
        }

        public static void Track(Projectile pr)
        {
            if (pr == null) return;
            if (Live.TryGetValue(pr, out var v))
            {
                if (v.go)
                {
                    v.go.transform.position = pr.Position;
                    if (pr.Velocity.sqrMagnitude > 1e-4f) v.go.transform.rotation = Quaternion.LookRotation(pr.Velocity);
                }
                Live[pr] = (v.go, Time.time);
                return;
            }
            var model = ModelFor(WeaponPowers.ShotId(pr));
            if (model == null) { Live[pr] = (null, Time.time); return; }
            var go = Make(model);
            if (go)
            {
                go.transform.position = pr.Position;
                if (pr.Velocity.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(pr.Velocity);
            }
            Live[pr] = (go, Time.time);
            _ = Inst;
        }

        private static readonly List<GameObject> Stuck = new List<GameObject>();
        private const int StuckMax = 24;
        private const float StuckLife = 45f;

        /// <summary>
        /// Besta: o peixe-virote fica cravado onde caiu (no lugar da flecha espetada do Arco), preso ao que acertou
        /// (chao, barco, bicho), com o bico enterrado. Some depois de StuckLife s; no maximo StuckMax no mundo.
        /// </summary>
        public static void StuckBolt(Vector3 pos, Vector3 dir, Transform parent)
        {
            if (dir.sqrMagnitude < 1e-6f) return;
            var go = Make("proj_besta");
            if (!go) return;
            go.transform.SetPositionAndRotation(pos + dir.normalized * 0.12f, Quaternion.LookRotation(dir));
            if (parent) go.transform.SetParent(parent, true);
            Object.Destroy(go, StuckLife);
            Stuck.RemoveAll(x => !x);
            Stuck.Add(go);
            while (Stuck.Count > StuckMax) { if (Stuck[0]) Object.Destroy(Stuck[0]); Stuck.RemoveAt(0); }
        }

        /// <summary>
        /// Arpao: voa da boca ate o ponto atingido em ~0,12 s e fica cravado um instante. 'scale' menor que 1 e o
        /// arpaozinho da gatling (1.2.5), que fica cravado menos tempo (sao 8 por segundo).
        /// </summary>
        public static void Harpoon(Vector3 from, Vector3 to, float scale = 1f)
        {
            var go = Make("proj_arpao");
            if (!go) return;
            if (scale != 1f) go.transform.localScale *= scale;
            Inst.StartCoroutine(Fly(go, from, to, 0.12f, scale < 1f ? 0.2f : 0.45f));
        }

        private static System.Collections.IEnumerator Fly(GameObject go, Vector3 a, Vector3 b, float dur, float stay)
        {
            var rot = (b - a).sqrMagnitude > 1e-4f ? Quaternion.LookRotation(b - a) : Quaternion.identity;
            for (float t = 0; t < dur && go; t += Time.deltaTime)
            {
                go.transform.SetPositionAndRotation(Vector3.Lerp(a, b, t / dur), rot);
                yield return null;
            }
            if (go) go.transform.SetPositionAndRotation(b, rot);
            yield return new WaitForSeconds(stay);
            if (go) Object.Destroy(go);
        }

        /// <summary>Nuvem de fumaca que cresce e some.</summary>
        public static void Smoke(Vector3 pos, Vector3 dir, float size)
        {
            var go = Make("fx_fumaca");
            if (!go) return;
            go.transform.position = pos;
            go.transform.rotation = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : Quaternion.identity;
            Inst.StartCoroutine(Puff(go, dir, size));
        }

        private static System.Collections.IEnumerator Puff(GameObject go, Vector3 dir, float size)
        {
            const float dur = 0.9f;
            var start = go.transform.position;
            for (float t = 0; t < dur && go; t += Time.deltaTime)
            {
                float k = t / dur;
                go.transform.localScale = Vector3.one * size * Mathf.Lerp(0.3f, 1.4f, Mathf.Sqrt(k)) * (1f - k * k * 0.9f);
                go.transform.position = start + dir.normalized * (0.6f * k) + Vector3.up * (0.4f * k);
                yield return null;
            }
            if (go) Object.Destroy(go);
        }

        private void LateUpdate()
        {
            if (Live.Count == 0) return;
            var dead = Live.Where(kv => Time.time - kv.Value.seen > 0.15f).Select(kv => kv.Key).ToList();
            foreach (var p in dead)
            {
                if (Live[p].go) Object.Destroy(Live[p].go);
                Live.Remove(p);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "UpdateProjectilePos")]
    internal static class P_ProjectileVisual
    {
        static void Postfix(Projectile projectile)
        {
            try { ProjectileVisuals.Track(projectile); }
            catch (Exception e) { Plugin.L.LogWarning("[projetil] " + e.Message); }
        }
    }

    /// <summary>Fumaca na boca da garrucha e do canhao (todos os clientes, junto do efeito de tiro do jogo).</summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.ShootEffects))]
    internal static class P_MuzzleSmoke
    {
        static void Postfix(Weapon __instance)
        {
            try
            {
                if (__instance.ID != WeaponPowers.Garrucha && __instance.ID != WeaponPowers.Canhao) return;
                var fp = __instance.Attachments ? __instance.Attachments.FirePoint : null;
                if (!fp) return;
                ProjectileVisuals.Smoke(fp.position, fp.forward, __instance.ID == WeaponPowers.Canhao ? 1.4f : 0.8f);
            }
            catch { }
        }
    }
}

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Armas do mod tem o proprio som de tiro (sequencia Fire/FireLast): cala o tiro da arma base do jogo
    /// (pistola/espingarda/sniper), que tocava junto e embolava os dois.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(Attachments), nameof(Attachments.FireSoundVolume), HarmonyLib.MethodType.Getter)]
    internal static class P_MuteBaseFireSound
    {
        static void Postfix(Attachments __instance, ref float __result)
        {
            try
            {
                var it = __instance.GetComponentInParent<Item>();
                if (it && it.ID >= WeaponPowers.Tridente && it.ID <= WeaponPowers.Canhao) __result = 0f;
            }
            catch { }
        }
    }
}
