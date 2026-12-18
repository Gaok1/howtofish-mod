using System;
using System.Collections.Generic;
using System.IO;
using ArquipelagoPerdido.Assets;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Pecas da mesa de 21 feitas aqui: cartas (malha de canto redondo com a frente e o verso no atlas do Astra,
    /// art/mesa21/cartas.png: 13 x 5 celulas, linhas 0-3 = naipes, linha 4 = versos/lateral/preto), macos e fichas
    /// (prop_fichas21.htfm). Sem o atlas, um atlas simples e desenhado aqui; sem as fichas, cilindros de cor.
    /// O material e uma copia do Default do jogo com o atlas no lugar da paleta (luz e sombra do jogo); o UV2 (emissao)
    /// aponta para a celula preta.
    /// </summary>
    internal static class BlackjackVisual
    {
        internal const float CardW = .090f, CardL = .126f, CardT = .0008f, ChipR = .022f, ChipH = .0045f;
        private const int Cols = 13, Rows = 5;
        internal const int BackRecife = 0, BackGeleira = 1, BackCemiterio = 2, EdgeCell = 3, BlackCell = 12;

        private static Texture2D atlas;
        private static Material cardMat, chipFallbackMat;
        private static string atlasFrom = "";
        private static readonly Dictionary<int, Mesh> CardMeshes = new Dictionary<int, Mesh>();
        private static readonly Mesh[] ChipMeshes = new Mesh[5];
        private static Mesh deckMesh;
        private static bool chipsTried;

        /// <summary>Teste: de onde veio o atlas e o shader das cartas.</summary>
        internal static string Describe => $"atlas {atlasFrom} {(atlas ? atlas.width + "x" + atlas.height : "-")}, material {(cardMat ? cardMat.shader.name : "-")}, fichas {(ChipMeshes[0] ? ChipMeshes[0].name : "cilindro")}";

        /// <summary>Teste: troca o material das cartas para o Unlit do URP (comparar com o Default do jogo).</summary>
        internal static bool Unlit;

        /// <summary>Quanto a carta brilha com a propria arte (0 = so a luz da cena): legivel na sombra do pirata e no Cemiterio.</summary>
        internal static float Glow = .25f;

        internal static void SetGlow(float glow)
        {
            Glow = glow;
            if (cardMat && cardMat.HasProperty("_Emission")) cardMat.SetFloat("_Emission", glow);
        }

        // ------------------------------------------------------------------ atlas e material

        private static Texture2D Atlas()
        {
            if (atlas) return atlas;
            try
            {
                var path = Path.Combine(Plugin.Dir, "art", "mesa21", "cartas.png");
                var load = typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                if (load != null && File.Exists(path))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "ArqCartas21", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
                    if ((bool)load.Invoke(null, new object[] { tex, File.ReadAllBytes(path), false }))
                    {
                        tex.filterMode = FilterMode.Trilinear;
                        tex.Apply(true, true);
                        atlasFrom = "cartas.png";
                        return atlas = tex;
                    }
                    Object.Destroy(tex);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("[21] atlas das cartas: " + e.Message); }
            atlasFrom = "desenhado aqui";
            return atlas = DrawAtlas();
        }

        internal static Material CardMaterial
        {
            get
            {
                if (cardMat && (cardMat.shader.name.Contains("Unlit") == Unlit)) return cardMat;
                var tex = Atlas();
                var src = ModMaterials.Default;
                if (!Unlit && src && src.HasProperty("_Colors"))
                {
                    cardMat = new Material(src) { name = "ArqCartas21" };
                    cardMat.SetTexture("_Colors", tex);
                    LogShader(src.shader);
                    // o Default usa _Emission 15 com o UV2 num pixel aceso da paleta; aqui o UV2 e a propria carta, bem fraco
                    if (cardMat.HasProperty("_Emission")) cardMat.SetFloat("_Emission", Glow);
                }
                else
                {
                    var sh = Shader.Find("Universal Render Pipeline/Unlit");
                    cardMat = new Material(sh ? sh : src.shader) { name = "ArqCartas21Unlit" };
                    cardMat.SetTexture("_BaseMap", tex);
                    cardMat.mainTexture = tex;
                }
                Plugin.L.LogInfo("[21] cartas: " + Describe);
                return cardMat;
            }
        }

        private static bool shaderLogged;

        private static void LogShader(Shader sh)
        {
            if (shaderLogged || !sh) return;
            shaderLogged = true;
            try
            {
                var names = new List<string>();
                for (int i = 0; i < sh.GetPropertyCount(); i++) names.Add(sh.GetPropertyName(i) + ":" + sh.GetPropertyType(i));
                Plugin.L.LogInfo($"[21] shader {sh.name}: {string.Join(", ", names)}");
            }
            catch { }
        }

        /// <summary>Canto (u0, v0) e tamanho de uma celula do atlas (linha contada de cima).</summary>
        private static Rect Cell(int col, int row) => new Rect(col / (float)Cols, (Rows - 1 - row) / (float)Rows, 1f / Cols, 1f / Rows);

        private static Rect FaceCell(int card) => Cell(card % 13, card / 13);

        private static Vector2 BlackUv => Cell(BlackCell, 4).center;

        // ------------------------------------------------------------------ cartas

        /// <summary>
        /// Carta deitada: largura em X, comprimento em Z (topo da carta em +Z), frente em +Y e verso em -Y, origem no meio.
        /// Virada para baixo = girada 180 graus em volta de Z.
        /// </summary>
        internal static Mesh CardMesh(int card, int back)
        {
            int key = card * 8 + back;
            if (CardMeshes.TryGetValue(key, out var m) && m) return m;
            var outline = Outline(CardW, CardL, .0075f, 4);
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            var face = card >= 0 ? FaceCell(card) : Cell(back, 4);
            var backCell = Cell(back, 4);
            var edge = Cell(EdgeCell, 4).center;
            // frente (+Y)
            int c0 = v.Count;
            v.Add(new Vector3(0, CardT / 2, 0)); n.Add(Vector3.up); uv.Add(face.center);
            foreach (var p in outline)
            {
                v.Add(new Vector3(p.x, CardT / 2, p.y)); n.Add(Vector3.up);
                uv.Add(new Vector2(face.x + (p.x / CardW + .5f) * face.width, face.y + (p.y / CardL + .5f) * face.height));
            }
            for (int i = 0; i < outline.Count; i++) { t.Add(c0); t.Add(c0 + 1 + i); t.Add(c0 + 1 + (i + 1) % outline.Count); }
            // verso (-Y): espelhado em X, para ler certo depois do giro em Z
            int b0 = v.Count;
            v.Add(new Vector3(0, -CardT / 2, 0)); n.Add(Vector3.down); uv.Add(backCell.center);
            foreach (var p in outline)
            {
                v.Add(new Vector3(p.x, -CardT / 2, p.y)); n.Add(Vector3.down);
                uv.Add(new Vector2(backCell.x + (.5f - p.x / CardW) * backCell.width, backCell.y + (p.y / CardL + .5f) * backCell.height));
            }
            for (int i = 0; i < outline.Count; i++) { t.Add(b0); t.Add(b0 + 1 + (i + 1) % outline.Count); t.Add(b0 + 1 + i); }
            // borda
            for (int i = 0; i < outline.Count; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % outline.Count];
                var nn = new Vector3(-(b.y - a.y), 0, b.x - a.x).normalized; // contorno horario visto de cima: fora fica a esquerda
                int e0 = v.Count;
                v.Add(new Vector3(a.x, CardT / 2, a.y)); v.Add(new Vector3(b.x, CardT / 2, b.y));
                v.Add(new Vector3(b.x, -CardT / 2, b.y)); v.Add(new Vector3(a.x, -CardT / 2, a.y));
                for (int k = 0; k < 4; k++) { n.Add(nn); uv.Add(edge); }
                t.Add(e0); t.Add(e0 + 2); t.Add(e0 + 1); t.Add(e0); t.Add(e0 + 3); t.Add(e0 + 2);
            }
            m = new Mesh { name = "ArqCarta" + card + "_" + back };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            MeshFix.Finish(m);
            // emissao = a propria arte (fraca, pelo _Emission do material): a carta continua legivel na sombra
            m.SetUVs(2, uv);
            m.RecalculateBounds();
            return CardMeshes[key] = m;
        }

        /// <summary>Contorno de retangulo de canto redondo (sentido anti-horario visto de +Y... no plano XZ).</summary>
        private static List<Vector2> Outline(float w, float l, float r, int seg)
        {
            var pts = new List<Vector2>();
            var corners = new[] { new Vector2(w / 2 - r, l / 2 - r), new Vector2(-w / 2 + r, l / 2 - r), new Vector2(-w / 2 + r, -l / 2 + r), new Vector2(w / 2 - r, -l / 2 + r) };
            for (int c = 0; c < 4; c++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = (c * 90f + s * 90f / seg) * Mathf.Deg2Rad;
                    pts.Add(corners[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            pts.Reverse(); // horario visto de cima: a frente olha para +Y
            return pts;
        }

        /// <summary>Uma carta na cena (filha de parent), virada para cima ou para baixo.</summary>
        internal static GameObject Card(Transform parent, int card, int back)
        {
            var go = new GameObject(card >= 0 ? "ArqCarta_" + BlackjackRules.RankName(card) + card / 13 : "ArqCartaVirada");
            go.transform.SetParent(parent, false);
            go.layer = LayerMask.NameToLayer("Default");
            go.AddComponent<MeshFilter>().sharedMesh = CardMesh(card, back);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CardMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Troca o desenho da frente (a carta virada do pirata vira de verdade quando o valor chega).</summary>
        internal static void SetFace(GameObject go, int card, int back)
        {
            if (!go) return;
            var mf = go.GetComponent<MeshFilter>();
            if (mf) mf.sharedMesh = CardMesh(card, back);
            go.name = card >= 0 ? "ArqCarta_" + BlackjackRules.RankName(card) + card / 13 : "ArqCartaVirada";
        }

        /// <summary>Maco (caixa): topo com o verso, lados com a lateral listrada. Largura X, comprimento Z, altura Y, base em 0.</summary>
        internal static GameObject Deck(Transform parent, int back, float height)
        {
            if (!deckMesh || deckMesh.name != "ArqMaco" + back)
            {
                var mesh = new Mesh { name = "ArqMaco" + back };
                var top = Cell(back, 4);
                var edge = Cell(EdgeCell, 4);
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn, Rect r)
                {
                    int i = v.Count;
                    v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                    for (int k = 0; k < 4; k++) n.Add(nn);
                    uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMin, r.yMax));
                    t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2);
                }
                float x = CardW / 2, z = CardL / 2;
                Quad(new Vector3(-x, 1, -z), new Vector3(x, 1, -z), new Vector3(x, 1, z), new Vector3(-x, 1, z), Vector3.up, top);
                Quad(new Vector3(-x, 0, -z), new Vector3(x, 0, -z), new Vector3(x, 1, -z), new Vector3(-x, 1, -z), Vector3.back, edge);
                Quad(new Vector3(x, 0, z), new Vector3(-x, 0, z), new Vector3(-x, 1, z), new Vector3(x, 1, z), Vector3.forward, edge);
                Quad(new Vector3(x, 0, -z), new Vector3(x, 0, z), new Vector3(x, 1, z), new Vector3(x, 1, -z), Vector3.right, edge);
                Quad(new Vector3(-x, 0, z), new Vector3(-x, 0, -z), new Vector3(-x, 1, -z), new Vector3(-x, 1, z), Vector3.left, edge);
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
                MeshFix.Finish(mesh);
                var uv2 = new Vector2[v.Count];
                for (int i = 0; i < uv2.Length; i++) uv2[i] = BlackUv;
                mesh.SetUVs(2, uv2);
                mesh.RecalculateBounds();
                deckMesh = mesh;
            }
            var go = new GameObject("ArqMaco");
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(1, Mathf.Max(.002f, height), 1);
            go.AddComponent<MeshFilter>().sharedMesh = deckMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CardMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ fichas

        private static readonly Color[] ChipColors =
        {
            new Color(.10f, .10f, .12f), new Color(.18f, .55f, .30f), new Color(.17f, .25f, .52f), new Color(.72f, .18f, .18f), new Color(.93f, .88f, .76f),
        };

        private static void LoadChips()
        {
            if (chipsTried) return;
            chipsTried = true;
            try
            {
                if (!Htfm.Exists("prop_fichas21")) { Plugin.L.LogWarning("[21] prop_fichas21 ausente: fichas de cilindro"); return; }
                var model = Htfm.Load("prop_fichas21");
                foreach (var (part, mesh) in model.Parts)
                    for (int i = 0; i < BlackjackRules.ChipValues.Length; i++)
                        if (part.name == "ficha_" + BlackjackRules.ChipValues[i]) ChipMeshes[i] = mesh;
            }
            catch (Exception e) { Plugin.L.LogWarning("[21] fichas: " + e.Message); }
        }

        /// <summary>Uma ficha (indice de ChipValues), deitada, base em y = 0.</summary>
        internal static GameObject Chip(Transform parent, int index)
        {
            LoadChips();
            var go = new GameObject("ArqFicha" + BlackjackRules.ChipValues[index]);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            if (ChipMeshes[index])
            {
                mf.sharedMesh = ChipMeshes[index];
                mr.sharedMaterial = ModMaterials.Default;
            }
            else
            {
                mf.sharedMesh = FallbackChip(index);
                mr.sharedMaterial = ChipFallbackMaterial;
            }
            return go;
        }

        private static readonly Mesh[] FallbackChips = new Mesh[5];
        private static Texture2D chipTex;

        private static Material ChipFallbackMaterial
        {
            get
            {
                if (chipFallbackMat) return chipFallbackMat;
                chipTex = new Texture2D(8, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "ArqFichas21" };
                var px = new Color[8];
                for (int i = 0; i < 5; i++) px[i] = ChipColors[i];
                px[5] = new Color(.95f, .92f, .82f);
                px[6] = new Color(.94f, .73f, .31f);
                px[7] = Color.black;
                chipTex.SetPixels(px);
                chipTex.Apply();
                var src = ModMaterials.Default;
                if (src && src.HasProperty("_Colors")) { chipFallbackMat = new Material(src) { name = "ArqFichas21" }; chipFallbackMat.SetTexture("_Colors", chipTex); }
                else { chipFallbackMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "ArqFichas21" }; chipFallbackMat.SetTexture("_BaseMap", chipTex); }
                return chipFallbackMat;
            }
        }

        private static Mesh FallbackChip(int index)
        {
            if (FallbackChips[index]) return FallbackChips[index];
            const int seg = 14;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector2 Px(int i) => new Vector2((i + .5f) / 8f, .5f);
            int c = v.Count;
            v.Add(new Vector3(0, ChipH, 0)); n.Add(Vector3.up); uv.Add(Px(index));
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * ChipR, ChipH, Mathf.Sin(a) * ChipR)); n.Add(Vector3.up); uv.Add(Px(i % 2 == 0 ? index : 5));
            }
            for (int i = 0; i < seg; i++) { t.Add(c); t.Add(c + 1 + (i + 1) % seg); t.Add(c + 1 + i); }
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg, b = (i + 1) * Mathf.PI * 2 / seg;
                var pa = new Vector3(Mathf.Cos(a) * ChipR, 0, Mathf.Sin(a) * ChipR);
                var pb = new Vector3(Mathf.Cos(b) * ChipR, 0, Mathf.Sin(b) * ChipR);
                var nn = new Vector3(Mathf.Cos((a + b) / 2), 0, Mathf.Sin((a + b) / 2));
                int e = v.Count;
                v.Add(pa); v.Add(pb); v.Add(pb + Vector3.up * ChipH); v.Add(pa + Vector3.up * ChipH);
                for (int k = 0; k < 4; k++) { n.Add(nn); uv.Add(Px(i % 3 == 0 ? 5 : index)); }
                t.Add(e); t.Add(e + 3); t.Add(e + 2); t.Add(e); t.Add(e + 2); t.Add(e + 1);
            }
            var m = new Mesh { name = "ArqFichaCil" + index };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            MeshFix.Finish(m);
            var uv2 = new Vector2[v.Count];
            for (int i = 0; i < uv2.Length; i++) uv2[i] = Px(7);
            m.SetUVs(2, uv2);
            m.RecalculateBounds();
            return FallbackChips[index] = m;
        }

        // ------------------------------------------------------------------ atlas de reserva

        private static readonly string[] Glyphs =
        {
            // 5 x 7, de cima para baixo
            "A:01110100011000111111100011000110001", "2:01110100010000100110010001000011111", "3:11110000010000101110000010000111110",
            "4:00010001100101010010111110001000010", "5:11111100001111000001000011000101110", "6:00110010001000011110100011000101110",
            "7:11111000010001000100010000100001000", "8:01110100011000101110100011000101110", "9:01110100011000101111000010001001100",
            "1:00100011000010000100001000010001110", "0:01110100011001110101110011000101110", "J:00111000100001000010000101001001100",
            "Q:01110100011000110001101011001001101", "K:10001100101010011000101001001010001",
        };

        private static Dictionary<char, bool[]> font;

        private static bool Pixel(char ch, int x, int y)
        {
            if (font == null)
            {
                font = new Dictionary<char, bool[]>();
                foreach (var g in Glyphs)
                {
                    var bits = new bool[35];
                    for (int i = 0; i < 35; i++) bits[i] = g[2 + i] == '1';
                    font[g[0]] = bits;
                }
            }
            return font.TryGetValue(ch, out var b) && x >= 0 && x < 5 && y >= 0 && y < 7 && b[y * 5 + x];
        }

        /// <summary>Atlas simples (sem o do Astra): papel creme, indice no canto, naipe grande; versos vermelho/azul/verde.</summary>
        private static Texture2D DrawAtlas()
        {
            const int cw = 100, ch = 140;
            int w = cw * Cols, h = ch * Rows;
            var px = new Color32[w * h];
            var paper = new Color32(246, 236, 214, 255);
            var black = new Color32(28, 28, 34, 255);
            var red = new Color32(196, 40, 40, 255);
            var gold = new Color32(240, 186, 80, 255);
            Color32[] backs = { new Color32(150, 32, 36, 255), new Color32(60, 130, 190, 255), new Color32(30, 90, 60, 255) };
            void Put(int x, int y, Color32 c) { if (x >= 0 && x < w && y >= 0 && y < h) px[y * w + x] = c; }
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < Cols; col++)
                {
                    int x0 = col * cw, y0 = (Rows - 1 - row) * ch; // linha 0 em cima
                    bool card = row < 4, back = row == 4 && col <= 2;
                    var bg = card ? paper : back ? backs[col] : row == 4 && col == EdgeCell ? paper : new Color32(0, 0, 0, 255);
                    for (int y = 0; y < ch; y++)
                        for (int x = 0; x < cw; x++)
                        {
                            var c = bg;
                            bool border = x < 3 || y < 3 || x >= cw - 3 || y >= ch - 3;
                            if (card && border) c = new Color32(200, 190, 170, 255);
                            if (back && (border || (x > 8 && x < cw - 8 && y > 8 && y < ch - 8 && (x == 9 || y == 9 || x == cw - 9 || y == ch - 9)))) c = gold;
                            if (row == 4 && col == EdgeCell && y % 6 < 2) c = new Color32(150, 150, 150, 255);
                            px[(y0 + y) * w + x0 + x] = c;
                        }
                    if (back)
                        for (int y = 0; y < 60; y++)
                            for (int x = 0; x < 60; x++)
                                if (BlackjackRules.Ink(4, (x + .5f) / 30f - 1, (y + .5f) / 30f - 1)) Put(x0 + 20 + x, y0 + 40 + y, gold);
                    if (!card) continue;
                    int cardId = row * 13 + col;
                    var ink = BlackjackRules.Red(cardId) ? red : black;
                    string rank = BlackjackRules.RankName(cardId);
                    // indice no canto de cima (escala 3) e de baixo (invertido)
                    for (int k = 0; k < rank.Length; k++)
                        for (int gy = 0; gy < 7; gy++)
                            for (int gx = 0; gx < 5; gx++)
                            {
                                if (!Pixel(rank[k], gx, gy)) continue;
                                for (int sy = 0; sy < 3; sy++)
                                    for (int sx = 0; sx < 3; sx++)
                                    {
                                        int ux = 7 + k * 16 + gx * 3 + sx, uy = ch - 8 - (gy * 3 + sy);
                                        Put(x0 + ux, y0 + uy, ink);
                                        Put(x0 + cw - 1 - ux, y0 + ch - 1 - uy, ink);
                                    }
                            }
                    // naipe pequeno embaixo do indice e grande no meio
                    for (int y = 0; y < 18; y++)
                        for (int x = 0; x < 18; x++)
                            if (BlackjackRules.Ink(row, (x + .5f) / 9f - 1, (y + .5f) / 9f - 1)) { Put(x0 + 8 + x, y0 + ch - 50 + y, ink); Put(x0 + cw - 26 + x, y0 + 32 - y, ink); }
                    for (int y = 0; y < 54; y++)
                        for (int x = 0; x < 54; x++)
                            if (BlackjackRules.Ink(row, (x + .5f) / 27f - 1, (y + .5f) / 27f - 1)) Put(x0 + 23 + x, y0 + 43 + y, ink);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "ArqCartas21Reserva", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
