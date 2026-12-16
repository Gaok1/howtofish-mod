using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    // O feitiço da Maré. A tela distorce num Volume próprio (o perfil do jogo nunca é tocado), a câmera sente cada
    // golpe, e as peças de energia (runas, fitas, plâncton, colunas de água, raios, ecos) dão cara de magia ao que a
    // sombra faz. Peças da ilha morrem com a sombra; peças do convés, com o ringue.
    internal static partial class Arena
    {
        private static Volume spell;
        private static VolumeProfile spellProfile;
        private static LensDistortion lens;
        private static ChromaticAberration chroma;
        private static Bloom bloom;
        private static Vignette vignette;
        private static float spellSustain, spellPulse, fovKick, spellIdle, bloomBase, vignetteBase, chromaBase;
        private static readonly List<Material> shadeMats = new List<Material>(), deckMats = new List<Material>();
        private static readonly MaterialPropertyBlock tintBlock = new MaterialPropertyBlock();
        private static GameObject runes, plankton;
        private static readonly List<(Transform t, Vector3 at, float start, float height)> pillars = new List<(Transform, Vector3, float, float)>();
        private static Material ghostMat;
        private static float nextBolt, nextSpark;
        private static bool sombraCue, closeCue;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        internal static bool SpellAlive => spell;
        internal static bool SolidPanels => HasPanels(shade) || HasPanels(ring);
        private static bool HasPanels(GameObject root) => root && root.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.StartsWith("Painel_", StringComparison.Ordinal));
        internal static float SpellLens => lens ? lens.intensity.value : 0;
        internal static int SpellMaterials => shadeMats.Count(m => m) + deckMats.Count(m => m);
        internal static int SpellPieces => (runes && runes.activeInHierarchy ? 1 : 0) + (current != null && current.T.gameObject.activeInHierarchy ? 1 : 0)
            + (plankton && plankton.activeInHierarchy ? 1 : 0) + pillars.Count(p => p.t && p.t.gameObject.activeInHierarchy);
        internal static int EchoCount => lifts.Sum(l => l.Echoes == null ? 0 : l.Echoes.Count(e => e && e.gameObject.activeInHierarchy));

        // ------------------------------------------------------------------ tela e câmera

        /// <summary>Um golpe de distorção, FOV e tremor; some sozinho em meio segundo.</summary>
        private static void Pulse(float amount, float fov = 0, float shake = 0)
        {
            spellPulse = Mathf.Max(spellPulse, amount);
            fovKick = Mathf.Max(fovKick, fov);
            var me = Player.LocalPlayer;
            if (shake > 0 && me && me.ScreenShake) me.ScreenShake.ShakeAt(me.Transform.position, 1, shake, 10, 120);
        }

        private static void Cue(string name, float volume = 1)
        {
            if (ModSounds.Ready && ModSounds.Get(name)) AudioManager.PlayGlobalClip(ModSounds.Prefix + name, false, volume, .05f);
        }

        private static void CueAt(string name, Vector3 at, float volume = 1, AudioDistance distance = AudioDistance.Long)
        {
            if (ModSounds.Ready && ModSounds.Get(name)) AudioManager.PlayClipAt(ModSounds.Prefix + name, at, true, distance, volume, .05f);
        }

        /// <summary>Quanto o feitiço pesa na tela agora: a sombra em volta, o convés se abrindo e a ruptura.</summary>
        private static void FeiticoTick()
        {
            float sustain = shade && shade.activeSelf ? darkK : 0;
            if (onDeck && arrivedAt >= 0 && !unfolded) sustain = Mathf.Max(sustain, .55f * (1 - UnfoldProgress));
            if (onDeck && Seen.Phase == Phase.Closing) sustain = Mathf.Max(sustain, .7f);
            float dt = Time.deltaTime;
            spellPulse = Mathf.MoveTowards(spellPulse, 0, dt * 2.2f);
            fovKick = Mathf.MoveTowards(fovKick, 0, dt * 24);
            spellSustain = Mathf.MoveTowards(spellSustain, sustain, dt * 3);
            float k = spellSustain, p = spellPulse;
            if (k < .002f && p < .002f && fovKick <= 0)
            {
                if (spell && (spellIdle += dt) > .4f) ClearSpell();
                return;
            }
            spellIdle = 0;
            if (!spell) BuildSpell();
            if (!spell) return;
            lens.intensity.value = -(.16f * k + .5f * p);
            chroma.intensity.value = Mathf.Clamp01(chromaBase + .2f * k + .85f * p);
            bloom.intensity.value = bloomBase + .7f * k + 2.6f * p;
            vignette.intensity.value = Mathf.Clamp01(vignetteBase + .2f * k + .16f * p);
        }

        private static void BuildSpell()
        {
            var game = GameInfo.GlobalVolume;
            T Base<T>() where T : VolumeComponent => game && game.profile && game.profile.TryGet<T>(out var c) ? c : null;
            var b = Base<Bloom>(); var v = Base<Vignette>(); var c0 = Base<ChromaticAberration>();
            bloomBase = b && b.intensity.overrideState ? b.intensity.value : 0;
            vignetteBase = v && v.intensity.overrideState ? v.intensity.value : 0;
            chromaBase = c0 && c0.intensity.overrideState ? c0.intensity.value : 0;
            spellProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            lens = spellProfile.Add<LensDistortion>(); lens.intensity.overrideState = true;
            chroma = spellProfile.Add<ChromaticAberration>(); chroma.intensity.overrideState = true;
            bloom = spellProfile.Add<Bloom>(); bloom.intensity.overrideState = true;
            vignette = spellProfile.Add<Vignette>(); vignette.intensity.overrideState = true;
            vignette.color.overrideState = true; vignette.color.value = new Color(0, .06f, .14f);
            var go = new GameObject("Feitiço da Maré");
            Object.DontDestroyOnLoad(go);
            go.layer = game ? game.gameObject.layer : 0;
            spell = go.AddComponent<Volume>();
            spell.isGlobal = true; spell.priority = 500; spell.weight = 1;
            spell.sharedProfile = spellProfile;
        }

        private static void ClearSpell()
        {
            if (spell) Object.Destroy(spell.gameObject);
            if (spellProfile)
            {
                foreach (var c in spellProfile.components) if (c) Object.Destroy(c);
                Object.Destroy(spellProfile);
            }
            spell = null; spellProfile = null; lens = null; chroma = null; bloom = null; vignette = null;
            spellPulse = spellSustain = fovKick = 0;
        }

        [HarmonyPatch(typeof(PlayerCamera), "SetFov")]
        private static class SpellFov
        {
            private static void Postfix(Camera ____cam)
            {
                if (fovKick > 0 && ____cam) ____cam.fieldOfView += fovKick;
            }
        }

        // ------------------------------------------------------------------ materiais de energia

        /// <summary>Unlit aditivo do URP: a cor da paleta (ou o branco tingido) soma luz; preto some.</summary>
        private static Material Energy(List<Material> owner, Texture tex, Color tint)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Energia da Maré" };
            m.SetTexture("_BaseMap", tex ? tex : Texture2D.whiteTexture);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent + 20;
            owner.Add(m);
            return m;
        }

        private static GameObject EnergyModel(string id, Transform parent, List<Material> owner, Color tint)
        {
            if (!Htfm.Exists(id)) return null;
            var go = Model(id, parent);
            var mat = Energy(owner, ModMaterials.Palette, tint);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }

        private static void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(tintBlock);
            tintBlock.SetColor(BaseColor, c);
            r.SetPropertyBlock(tintBlock);
        }

        private static void DestroyMats(List<Material> list)
        {
            foreach (var m in list) if (m) Object.Destroy(m);
            list.Clear();
        }

        // ------------------------------------------------------------------ ilha: runas, fitas, plâncton, colunas, raios

        private static void BeginFeitico()
        {
            var cyan = new Color(.55f, 1, 1, 1);
            runes = EnergyModel("fx_mare_runas", shade.transform, shadeMats, cyan);
            plankton = EnergyModel("fx_mare_plancton", shade.transform, shadeMats, new Color(.8f, 1, 1, .9f));
            ghostMat = Energy(shadeMats, null, new Color(.4f, 1, 1, .5f));
            BeginVoid();
            pillars.Clear();
            if (Htfm.Exists("fx_mare_pilar"))
            {
                float ring = Mathf.Max(shadeReach * 1.25f, 42), sea = Water(shadeAt);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4 + .3f;
                    var at = new Vector3(shadeAt.x + Mathf.Cos(a) * ring, sea, shadeAt.z + Mathf.Sin(a) * ring);
                    var go = EnergyModel("fx_mare_pilar", shade.transform, shadeMats, new Color(.32f, .65f, 1, .14f));
                    go.transform.position = at;
                    go.SetActive(false);
                    pillars.Add((go.transform, at, .55f + i * .11f, 46 + 22 * Mathf.PerlinNoise(i * .7f, shadeSerial)));
                }
            }
            sombraCue = closeCue = false;
            nextBolt = nextSpark = 0;
            Pulse(.8f, 10, 900);
            Cue("mare_invocacao");
        }

        /// <summary>Sons e golpes da abertura, para todos, estejam na ilha ou já no convés.</summary>
        private static void FeiticoCues(float age)
        {
            if (recedeFrom >= 0) return;
            if (!sombraCue && age > .6f) { sombraCue = true; Cue("mare_sombra", .9f); Pulse(.35f, 4); }
            if (!closeCue && age > 2.2f) { closeCue = true; Cue("mare_fechamento"); Pulse(.65f, 7, 1400); }
        }

        private static void FeiticoIsland(float age, float r, float back)
        {
            float now = Time.time, fade = 1 - Mathf.SmoothStep(0, 1, back);
            if (runes)
            {
                float s = Mathf.SmoothStep(0, 1, age / .5f) * fade;
                runes.SetActive(s > .01f);
                runes.transform.localScale = new Vector3(9 * s, 1, 9 * s);
                runes.transform.localPosition = Vector3.up * .05f;
                Spin(runes, "Anel_1", age * 40); Spin(runes, "Anel_2", -age * 65); Spin(runes, "Anel_3", age * 110);
                var glyphs = runes.transform.Find("Glifos");
                if (glyphs) { glyphs.localRotation = Quaternion.Euler(0, -age * 25, 0); glyphs.localPosition = Vector3.up * (.03f * Mathf.Sin(age * 3)); }
                foreach (var mr in runes.GetComponentsInChildren<MeshRenderer>()) Tint(mr, new Color(.55f, 1, 1, (.75f + .25f * Mathf.Sin(age * 9)) * s));
            }
            VoidTick(r, age, back);
            if (plankton)
            {
                plankton.SetActive(r > 1);
                plankton.transform.localScale = Vector3.one * r * .92f;
                plankton.transform.localRotation = Quaternion.Euler(age * 7, age * 18, 0);
            }
            for (int i = 0; i < pillars.Count; i++)
            {
                var (t, at, start, height) = pillars[i];
                if (!t) continue;
                float u = Mathf.Clamp01((age - start) / 1.1f);
                bool show = u > 0 && fade > .01f;
                if (show && !t.gameObject.activeSelf)
                {
                    Vfx.Splash(at, 1.8f);
                    if (i % 3 == 0) CueAt("mare_pilar", at, .8f);
                }
                t.gameObject.SetActive(show);
                float h = height * Mathf.SmoothStep(0, 1, u) * fade;
                t.localScale = new Vector3(3.2f * fade + .01f, Mathf.Max(h, .01f), 3.2f * fade + .01f);
                t.localRotation = Quaternion.Euler(Mathf.Sin(age * 1.3f + i) * 4, age * 12 + i * 45, Mathf.Cos(age + i) * 4);
            }
            if (back > 0 || r < 3) return;
            if (now >= nextBolt)
            {
                nextBolt = now + UnityEngine.Random.Range(.05f, .12f);
                var flat = UnityEngine.Random.insideUnitCircle * r * .85f;
                var from = shadeAt + new Vector3(flat.x, Ground(flat.x, flat.y) + .2f, flat.y);
                var up = UnityEngine.Random.onUnitSphere; up.y = Mathf.Abs(up.y) + .25f;
                Vfx.Bolt(from, shadeAt + up.normalized * r * .98f, .16f, .16f, Vfx.Cyan, 2, .14f);
            }
            if (now >= nextSpark)
            {
                nextSpark = now + .05f;
                float a = UnityEngine.Random.value * Mathf.PI * 2;
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                p.y = Ground(p.x, p.z) + .3f;
                Vfx.Burst(shadeAt + p, Vfx.Cyan, 3, 3, 7, .3f, .7f, .14f, 2, true, .9f);
            }
        }

        private static void Spin(GameObject root, string part, float angle)
        {
            var t = root.transform.Find(part);
            if (t) t.localRotation = Quaternion.Euler(0, angle, 0);
        }

        // ------------------------------------------------------------------ objetos tomados

        /// <summary>Casca ciano e três ecos que seguem o objeto com atraso, como imagens residuais.</summary>
        private static void Haunt(Lift l)
        {
            var mesh = l.Copy.GetComponent<MeshFilter>().sharedMesh;
            Transform Make(string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(shade.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ghostMat; mr.shadowCastingMode = ShadowCastingMode.Off;
                return go.transform;
            }
            l.Shell = Make("Casca");
            l.Echoes = new[] { Make("Eco 1"), Make("Eco 2"), Make("Eco 3") };
            l.Trail = new List<(float t, Vector3 p, Quaternion q)>();
            CueAt("mare_levita", l.Pos, .55f, AudioDistance.Medium);
        }

        private static void HauntTick(Lift l, float now, float back)
        {
            var c = l.Copy;
            var scale = l.Src.transform.lossyScale;
            float u = now - l.At;
            // depois de subir, estica e se desfaz em faíscas puxadas para a parede; na volta se recompõe e cai
            float melt = back > 0 ? Mathf.Clamp01(1 - back * 3) * l.Melt : Mathf.Clamp01((u - 1.25f) / .7f);
            if (back <= 0) l.Melt = melt;
            if (back > 0 && back < .34f && l.Melt > .5f && !l.Reformed) { l.Reformed = true; Vfx.Burst(c.position, Vfx.Cyan, 12, 2, 6, .4f, .8f, .18f, 1, true, .5f); }
            if (melt > 0 && melt < .98f && back <= 0 && UnityEngine.Random.value < .35f) Vfx.Burst(c.position, Vfx.Cyan, 2, 4, 9, .3f, .6f, .12f, -2, true, .2f);
            var stretched = Vector3.Scale(scale, new Vector3(1 - .85f * melt, 1 + 1.1f * melt, 1 - .85f * melt));
            c.localScale = stretched;
            c.gameObject.SetActive(melt < .98f);
            l.Trail.Add((now, c.position, c.rotation));
            while (l.Trail.Count > 0 && now - l.Trail[0].t > .3f) l.Trail.RemoveAt(0);
            float pulse = .5f + .25f * Mathf.Sin(now * 14 + l.Spin);
            l.Shell.SetPositionAndRotation(c.position, c.rotation);
            l.Shell.localScale = stretched * 1.07f;
            l.Shell.gameObject.SetActive(melt < .98f);
            Tint(l.Shell.GetComponent<MeshRenderer>(), new Color(.4f, 1, 1, pulse * (1 - melt)));
            for (int i = 0; i < l.Echoes.Length; i++)
            {
                var e = l.Echoes[i];
                float ago = .07f * (i + 1);
                int index = l.Trail.Count - 1;
                while (index >= 0 && now - l.Trail[index].t < ago) index--;
                bool ok = index >= 0 && back <= 0 && melt < .98f;
                e.gameObject.SetActive(ok);
                if (!ok) continue;
                var s = l.Trail[index];
                e.SetPositionAndRotation(s.p, s.q);
                e.localScale = stretched * (1 + .05f * (i + 1));
                Tint(e.GetComponent<MeshRenderer>(), new Color(.35f + .18f*i, .94f - .29f*i, 1, (.25f - .08f * i) * (1 - melt)));
            }
        }

        // ------------------------------------------------------------------ convés

        private static readonly bool[] ringFired = new bool[6], sectorFired = new bool[8];

        private static void ResetDeckCues()
        {
            Array.Clear(ringFired, 0, ringFired.Length); Array.Clear(sectorFired, 0, sectorFired.Length);
        }

        /// <summary>Cada anel do tabuado sobe com respingo e rangido; cada setor da plateia, com espuma.</summary>
        private static void DeckCues(float since)
        {
            var c = Seen.Center;
            for (int k = 0; k < ringFired.Length; k++)
            {
                if (ringFired[k] || since < .12f + k * .17f) continue;
                ringFired[k] = true;
                float r0 = k * 4.2f;
                Vfx.Ring(c + Vector3.up * .97f, Mathf.Max(.5f, r0), r0 + 4.6f, .56f, .18f, .075f, Vfx.Cyan);
                for (int i = 0; i < 3 + k; i++)
                {
                    float a = UnityEngine.Random.value * Mathf.PI * 2;
                    Vfx.Splash(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r0 + 2) + Vector3.up * .9f, .55f, false);
                }
                Cue("mare_conves", .55f + .08f * k);
            }
            for (int k = 0; k < sectorFired.Length; k++)
            {
                if (sectorFired[k] || since < .35f + k * .11f) continue;
                sectorFired[k] = true;
                float a = -Mathf.PI + (k + .5f) * Mathf.PI / 4;
                var at = c + new Vector3(Mathf.Cos(a) * 31, 3, Mathf.Sin(a) * 31);
                Vfx.Splash(at, 1.1f);
                Vfx.Burst(at, Vfx.Cyan, 8, 4, 10, .5f, 1, .2f, 3, true, .6f);
            }
        }

        // ------------------------------------------------------------------ ruptura

        private static readonly Surface[] cascades = new Surface[7];
        private static float nextSkyBolt;

        private static void BeginRupture()
        {
            nextSkyBolt = 0;
            Cue("mare_racha"); Cue("mare_torrente", .9f);
            Pulse(.6f, 8, 1200);
            if (!ring) return;
            for (int i = 0; i < cascades.Length; i++)
            {
                float a = i * Tau / cascades.Length + .4f;
                var fall = new Surface(ring.transform, "Torrente", Energy(deckMats, streamMap, Color.white), 4, 2);
                fall.T.localRotation = Quaternion.Euler(0, a*Mathf.Rad2Deg, 0);
                fall.T.gameObject.SetActive(false);
                cascades[i] = fall;
            }
        }

        // A crista corre do céu ao convés. A corrente desvia e se espalha ao bater na água.
        private static void RuptureTick(float t)
        {
            for (int i = 0; i < cascades.Length; i++)
            {
                var fall = cascades[i];
                if (fall == null) continue;
                float u = Mathf.Clamp01((t - .11f - i*.034f) / .5f);
                if (u <= 0) continue;
                fall.T.gameObject.SetActive(true);
                float phase = i * 17.5f;
                float distance = 14 + 6 * Mathf.Sin(phase);
                for (int j = 0; j <= Surface.Segments; j++)
                {
                    float h = (float)j / Surface.Segments * u*u;
                    float wave = Mathf.Sin(h*11 - t*17 + phase);
                    float width = (7 + 6*h*h + wave) * Mathf.Clamp01(u*4) * Mathf.Clamp01((1-h)*22);
                    float x = 3 * Mathf.Sin(h*4 + phase) + .48f*wave;
                    float z = distance + 3 * Mathf.Sin(5*h - t*3 + phase);
                    for (int k = 0; k <= fall.Rows; k++)
                    {
                        float v = (float)k / fall.Rows - .5f;
                        fall.Points[fall.Index(j,k)] = new Vector3(x + width*v, 49 - 48*h, z + v*wave*4);
                    }
                }
                fall.Upload();
                fall.Flow(-t*4, .82f);
            }
            float now = Time.time;
            if (now < nextSkyBolt) return;
            nextSkyBolt = now + UnityEngine.Random.Range(.06f, .14f);
            var a = UnityEngine.Random.onUnitSphere; a.y = Mathf.Abs(a.y) * .5f + .5f;
            var b = UnityEngine.Random.onUnitSphere; b.y = Mathf.Abs(b.y) * .5f + .5f;
            Vfx.Bolt(Seen.Center + a * 34, Seen.Center + b * 34, .22f, .14f, Vfx.Cyan, 3, .16f);
        }

        private static void ClearFeiticoShade()
        {
            DestroyMats(shadeMats);
            ClearVoid();
            runes = plankton = null;
            pillars.Clear();
            ghostMat = null;
        }
    }
}
