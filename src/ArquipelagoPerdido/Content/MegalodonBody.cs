using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>Geometria do espectro. No espaço da malha, -X é o nariz e +Z é o dorso.</summary>
    internal static class MegalodonBody
    {
        public const float Scale = 9.5f;
        // Origem da malha no referencial do Rigidbody do Blue Shark, medida no prefab.
        public static Vector3 Local(float x, float z) => new Vector3(0, z * Scale - .488f, -x * Scale - 8.51f);
        public static readonly Vector3 JawCenter = Local(-.978f, -.092f);
        public static Vector3 Mouth(Creature boss) => boss.Rig.transform.TransformPoint(JawCenter);
        public static float Reach(Creature boss) => JawCenter.z - boss.Rig.centerOfMass.z;

        // Sonda curta sobre o piso da ilha: a plataforma submarina não é terra
        // e o teto da vila não deve puxar a dorsal para cima.
        public static float Floor(Vector3 p)
        {
            float water = WaterManager.WaterHeight;
            p.y = Mathf.Clamp(p.y + .6f, water + 4.5f, water + 6f);
            if (Physics.Raycast(p, Vector3.down, out var h, 7f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore))
                return Mathf.Max(water, h.point.y);
            return water;
        }

        // Distância ao segmento no espaço do elipsoide, inclusive em subidas íngremes.
        public static bool Bites(Vector3 from, Vector3 to, Quaternion rotation, Vector3 chest)
        {
            var inv = Quaternion.Inverse(rotation);
            var scale = new Vector3(1f / 2.9f, 1.35f / 2.9f, 1.22f / 2.9f);
            var delta = Vector3.Scale(inv * (chest - from), scale);
            var sweep = Vector3.Scale(inv * (to - from), scale);
            float u = Mathf.Clamp01(Vector3.Dot(delta, sweep) / Mathf.Max(.000001f, sweep.sqrMagnitude));
            return (delta - sweep * u).sqrMagnitude <= 1f;
        }

        // Preserva a lista de colisores e os corpos articulados que o jogo sincroniza.
        public static void Fit(Creature boss, Mesh mesh, BoxCollider pick)
        {
            if (pick)
            {
                pick.center = Local(.045f, .015f);
                pick.size = new Vector3(5.8f, 4.8f, 21.5f);
            }
            var binds = mesh.bindposes;
            foreach (var cap in boss.GetComponentsInChildren<CapsuleCollider>(true))
            {
                if (cap.isTrigger) continue;
                bool tail = cap.name == "Bone.001";
                if (!tail && cap.name != "Bone") continue;
                bool snout = !tail && cap.height > 1.1f;
                var midpoint = tail ? new Vector3(.65f,0,.04f) :
                    snout ? new Vector3(-.775f,0,.045f) : new Vector3(-.225f,0,.017f);
                // Só o espectro atravessa a ilha. As cápsulas continuam disponíveis
                // para consultas. Quem acerta o jogador é a boca ou o impacto do bote.
                cap.excludeLayers = cap.excludeLayers.value | GameInfo.LevelLayer.value | GameInfo.PlayerLayers.value;
                cap.center = binds[tail ? 1 : 0].MultiplyPoint3x4(midpoint);
                cap.radius = tail ? .108f : snout ? .174f : .249f;
                cap.height = tail ? 1.035f : snout ? .735f : 1.058f;
            }
        }

        // Material exclusivo do fóssil. O brilho da pele não se aplica aos ossos.
        private static Material _fossil;
        public static Material Fossil()
        {
            if (_fossil) return _fossil;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader || !shader.isSupported) return null;
            _fossil = new Material(shader) { name = "ArqOssoFossil" };
            _fossil.SetFloat("_Metallic", 0f);
            _fossil.SetFloat("_Smoothness", 0f);
            _fossil.SetFloat("_SpecularHighlights", 0f);
            _fossil.SetFloat("_EnvironmentReflections", 0f);
            _fossil.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            _fossil.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            // Mancha ocre, grão fino, poros escuros e fissuras. Uma única textura por sessão.
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ArqMarfimGasto" };
            var rng = new System.Random(225);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / 52f, v = y / 52f;
                float stain = Mathf.PerlinNoise(u + 6f, v);
                float grit = Mathf.PerlinNoise(u * 9f, v * 11f);
                float vein = Mathf.Abs(Mathf.PerlinNoise(u * 1.7f + .35f * grit, v * .8f + 4f) - .5f);
                float tone = .13f + stain * .75f + grit * .32f + (float)rng.NextDouble() * .09f;
                if (vein < .016f && stain < .46f) tone -= .35f;
                if (grit < .27f) tone -= .23f;
                pixels[y * size + x] = Color.Lerp(new Color(.24f,.145f,.084f), new Color(.94f,.87f,.71f), tone);
            }
            for (int i = 0; i < 335; i++)
            {
                int x = rng.Next(4, size-4), y = rng.Next(4, size-4);
                int radius = rng.Next(1,4);
                for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx*dx + dy*dy > radius*radius) continue;
                    int k = (y + dy) * size + x + dx;
                    pixels[k] = Color.Lerp(pixels[k], dy == radius ? new Color(.9f,.82f,.64f) :
                        new Color(.17f,.105f,.07f), dy == -radius ? .79f : .5f);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            _fossil.SetTexture("_BaseMap", tex);
            Plugin.L.LogInfo("[megalodon] osso fosco com textura porosa");
            return _fossil;
        }

        public static Vector2 FossilUV(Vector3 p, Vector3 n)
        {
            // Projeção pelo eixo dominante de cada face plana, escala aproximada de 1,4 m.
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            var uv = x > y && x > z ? new Vector2(p.y,p.z) : y > z ? new Vector2(p.x,p.z) : new Vector2(p.x,p.y);
            return uv * 6.6f;
        }

        // Projeção no corpo em repouso. Abre as peitorais no mapa abaixo do ventre.
        public static Vector2 ShroudUV(Vector3 p)
        {
            float h = p.z + .48f * Mathf.Abs(p.y) * Mathf.SmoothStep(0,1,(-p.x-.71f)*3f) - Mathf.Max(0, Mathf.Abs(p.y) - .335f) * .74f;
            return new Vector2((p.x + 1.2f) / 2.75f, (h + .7f) / 1.45f);
        }

        private static Material _shroud;
        public static Material Shroud()
        {
            if (_shroud) return _shroud;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader || !shader.isSupported) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader || !shader.isSupported) return null;
            _shroud = new Material(shader) { name = "ArqMortalha", renderQueue = 3000 };
            _shroud.SetOverrideTag("RenderType", "Transparent");
            _shroud.SetFloat("_Surface", 1f);
            _shroud.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _shroud.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _shroud.SetFloat("_ZWrite", 1f);
            _shroud.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _shroud.SetShaderPassEnabled("ShadowCaster", false);
            if (_shroud.HasProperty("_Smoothness")) _shroud.SetFloat("_Smoothness", 0f);

            // Turbilhões largos e véus finos esticados na direção do nado.
            // O rosto permanece sólido. As costelas aparecem entre as manchas e a cauda se dissipa.
            const int w = 512, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
                { name = "ArqNevoaDoNaufragio", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            // Mesma escala de verdes do Tubarão-Fantasma em bosses_v2.py.
            Color abyss = new Color32(15,43,44,255), dark = new Color32(63,179,154,255);
            Color mint = new Color32(127,230,196,255), light = new Color32(185,247,223,255);
            Color vapor = new Color32(228,255,244,255);
            for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                float x = (i + .5f) * 2.75f / w - 1.2f;
                float z = (j + .5f) * 1.45f / h - .7f;
                float u = x + 3f, v = z + 2f;
                float curl = Mathf.PerlinNoise(u * 3.2f, v * 4.1f) - .5f;
                float bend = v + .16f * curl + .043f * Mathf.PerlinNoise(u * 12f, v * 9f);
                float swell = Mathf.PerlinNoise(4.3f*u + curl, 8f*bend);
                float veil = Mathf.PerlinNoise(7f*u + swell, 23f*bend + 1.6f*swell);
                float grain = Mathf.PerlinNoise(18f*u, 52f*bend);
                float mist = .53f*swell + .34f*veil + .13f*grain;
                float body = Mathf.SmoothStep(0, 1, (x + .86f + .19f*curl) / .75f);
                float edge = Mathf.SmoothStep(0, 1, (Mathf.Abs(z) - .18f) * 2.6f);
                float fade = Mathf.Clamp01(.7f*edge + .72f*Mathf.SmoothStep(0,1,x-.42f));
                float belly = Mathf.SmoothStep(0,1, (.08f-z + .17f*curl)*3.8f);
                var c = Color.Lerp(dark, mint, Mathf.Clamp01(.62f - 2f*z + (mist-.5f)*2f));
                c = Color.Lerp(c, light, belly*.84f);
                c = Color.Lerp(abyss,c, Mathf.SmoothStep(0,1,(mist-.24f)*3.3f) * (.23f+.77f*body));
                c = Color.Lerp(c,vapor,Mathf.SmoothStep(0,1,(mist-.475f)*4.3f + .22f*edge)*(.1f+.9f*body));
                c.a = Mathf.Lerp(1f, Mathf.Clamp(.77f + 1.22f*(mist-.5f) - .38f*fade,.16f,.95f), body);
                pixels[j*w+i] = c;
            }
            tex.SetPixels32(pixels);
            tex.Apply(true,true);
            _shroud.SetTexture("_BaseMap",tex);
            Plugin.L.LogInfo("[megalodon] mortalha espectral / " + shader.name);
            return _shroud;
        }

        // O véu e a pele usam exatamente o mesmo deslocamento de cada vértice.
        public static Vector2 Flexion(float x) => new Vector2(
            Mathf.Sin(Mathf.PI * Mathf.InverseLerp(-.48f, .78f, x)) * .054f,
            Mathf.SmoothStep(0f, .11f, Mathf.InverseLerp(.65f, 1.33f, x)));

        // Ergue a dorsal em forma de foice com o espinho que a acompanha.
        // Os pontos de inserção ficam imóveis e o resto do corpo mantém a escala.
        public static Vector3 Dorsal(Vector3 p)
        {
            if (p.x < -.24f || p.x > .32f || Mathf.Abs(p.y) > .05f || p.z < .33f) return Vector3.zero;
            float k = Mathf.InverseLerp(.33f,.71f,p.z);
            // As duas bordas convergem na ponta. Abre a membrana atrás do
            // espinho quando a barbatana fica ereta, sem esticar o espinho.
            float front = Mathf.Lerp(-.19f,-.011f,Mathf.InverseLerp(.33f,.515f,p.z));
            if (p.z > .515f) front = Mathf.Lerp(-.011f,.08f,(p.z-.515f)/.078f);
            if (p.z > .593f) front = Mathf.Lerp(.08f,.2f,(p.z-.593f)/.09f);
            if (p.z > .683f) front = Mathf.Lerp(.2f,.252f,(p.z-.683f)/.027f);
            float chord = Mathf.Lerp(.075f,.018f,Mathf.InverseLerp(.515f,.683f,p.z));
            float edge = Mathf.SmoothStep(0f,1f,(p.x-front)/chord);
            return new Vector3((edge-.35f)*.245f*Mathf.Sin(k*Mathf.PI), p.y*.55f*k, .186f*k);
        }

        // Dois quadros angulares mantêm a mandíbula rígida também a meio caminho.
        public static void Frames(Mesh mesh, int start, int count, float scale,
            int ribStart, int ribCount, int pupilStart, int pupilCount)
        {
            // A outra sobrecarga usa ReadOnlySpan, ausente da BCL de referência do jogo.
            var add = typeof(Mesh).GetMethod("AddBlendShapeFrame", new[] {
                typeof(string), typeof(float), typeof(Vector3[]), typeof(Vector3[]), typeof(Vector3[]) });
            if (add == null) { Plugin.L.LogWarning("[megalodon] sem suporte à mandíbula móvel"); return; }
            var pivot = new Vector3(-.54f * scale, 0, 0);
            var v = mesh.vertices;
            var n = mesh.normals;
            var dv = new Vector3[v.Length];
            var dn = new Vector3[v.Length];
            for (int k = 1; k <= 2; k++)
            {
                var q = Quaternion.AngleAxis(-17f * k, Vector3.up);
                for (int i = start; i < start + count; i++)
                {
                    dv[i] = q * (v[i] - pivot) + pivot - v[i];
                    dn[i] = q * n[i] - n[i];
                }
                add.Invoke(mesh, new object[] { "Mandibula", k * 50f, dv, dn, null });
            }
            // Flexão entre o crânio rígido e a junta da cauda. A ponta
            // tem uma segunda onda, atrasada em relação à coluna.
            for (int part = 0; part < 2; part++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = 0; i < v.Length; i++)
                    {
                        float x = v[i].x / scale;
                        var flex = Flexion(x);
                        float bend = part == 0 ? flex.x : flex.y;
                        dv[i] = Vector3.up * (side * bend * scale);
                        dn[i] = Vector3.zero;
                    }
                    string shape = (part == 0 ? "Coluna" : "Caudal") + (side > 0 ? "D" : "E");
                    add.Invoke(mesh, new object[] { shape, 100f, dv, dn, null });
                }
            }
            for (int i=0;i<v.Length;i++) dv[i] = Dorsal(v[i]/scale)*scale;
            add.Invoke(mesh, new object[] { "Espreita", 100f, dv, dn, null });
            if (ribCount == 0 || pupilCount == 0) return;
            System.Array.Clear(dv, 0, dv.Length);
            System.Array.Clear(dn, 0, dn.Length);
            // Ossos branquiais abrem a partir de uma raiz fixa sob o flanco.
            for (int i = ribStart; i < ribStart + ribCount; i++)
            {
                float side = Mathf.Sign(v[i].y);
                var basePoint = new Vector3(0, .29f * side, -.11f) * scale;
                float strength = Mathf.SmoothStep(0f, 1f, (v[i].z / scale + .115f) / .31f);
                var q = Quaternion.AngleAxis(-32f * side * strength, Vector3.right);
                dv[i] = q * (v[i] - basePoint) + basePoint - v[i];
                dn[i] = q * n[i] - n[i];
            }
            add.Invoke(mesh, new object[] { "Guelras", 100f, dv, dn, null });

            System.Array.Clear(dv, 0, dv.Length);
            System.Array.Clear(dn, 0, dn.Length);
            for (int s = -1; s <= 1; s += 2)
            {
                var axis = new Vector3(.62f, .785f * s, .13f).normalized;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = pupilStart; i < pupilStart + pupilCount; i++)
                {
                    if (v[i].y * s < 0) continue;
                    float x = Vector3.Dot(v[i], axis);
                    lo = Mathf.Min(x, lo);
                    hi = Mathf.Max(x, hi);
                }
                for (int i = pupilStart; i < pupilStart + pupilCount; i++)
                    if (v[i].y * s >= 0)
                        dv[i] = axis * (((lo + hi) * .5f - Vector3.Dot(v[i], axis)) * .61f);
            }
            add.Invoke(mesh, new object[] { "Pupilas", 100f, dv, dn, null });
        }
    }
}
