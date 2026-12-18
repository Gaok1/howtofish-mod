using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Le o .htfm do aviao (contrato em blender/aviao/BRIEF_aviao.md) e monta o visual: cada peca animada fica num pivo
    /// criado pelos marcadores piv_&lt;peca&gt; e eixo_&lt;peca&gt; (o eixo de giro e a reta piv -> eixo, no espaco do modelo).
    /// Tambem tira do modelo o que a fisica precisa: celulas de flutuacao (faces viradas para baixo perto da linha
    /// d'agua), pontos de apoio dos esquis, quinas que batem (nariz, pontas de asa, helice, cauda) e a envergadura.
    /// Modelo: "aviao" (final); enquanto o usuario escolhe a variante, "aviao_A/B/C".
    /// </summary>
    internal sealed class AviaoModelo
    {
        internal static readonly string[] Candidatos = { "aviao", "aviao_A", "aviao_B", "aviao_C", "aviao_D", "aviao_E", "aviao_F" };
        internal static string Forcado;   // dev: aviao_modelo X

        internal static string Escolher()
        {
            if (!string.IsNullOrEmpty(Forcado) && Htfm.Exists(Forcado)) return Forcado;
            return Candidatos.FirstOrDefault(Htfm.Exists);
        }

        public sealed class Peca
        {
            public string Nome;
            public Transform Pivo;
            public Vector3 Eixo = Vector3.right, Eixo2 = Vector3.zero;
            public Quaternion Base = Quaternion.identity;
            public Vector3 PosBase;
        }

        public HtfmModel Model;
        public GameObject Raiz;
        public readonly Dictionary<string, Peca> Pecas = new Dictionary<string, Peca>();
        public readonly Dictionary<string, Vector3> Marcas = new Dictionary<string, Vector3>();
        public Bounds Caixa;
        public float RaioHelice = 1f;

        public static readonly string[] Animadas =
        {
            "aviao_helice", "aviao_aileron_l", "aviao_aileron_r", "aviao_flap_l", "aviao_flap_r", "aviao_profundor",
            "aviao_leme", "aviao_manche", "aviao_acelerador", "aviao_alavanca_flap", "aviao_pedal_l", "aviao_pedal_r",
            "aviao_ponteiro_vel", "aviao_ponteiro_alt", "aviao_bussola", "aviao_bolinha", "aviao_sino", "aviao_amuleto",
            "aviao_partida",
        };

        public Vector3 Marca(string nome, Vector3 padrao) => Marcas.TryGetValue(nome, out var v) ? v : padrao;
        public bool Tem(string nome) => Marcas.ContainsKey(nome);

        public static AviaoModelo Montar(string nome, Transform pai, int layer)
        {
            var m = new AviaoModelo { Model = Htfm.Load(nome) };
            foreach (var kv in m.Model.Markers) m.Marcas[kv.Key] = kv.Value.Pos;
            m.Raiz = Htfm.Spawn(m.Model, pai, layer);
            m.Raiz.name = "ArqAviao_" + nome;

            // caixa do modelo inteiro
            bool primeiro = true;
            foreach (var (part, mesh) in m.Model.Parts)
            {
                if (primeiro) { m.Caixa = mesh.bounds; primeiro = false; }
                else m.Caixa.Encapsulate(mesh.bounds);
            }

            foreach (var nomePeca in Animadas)
            {
                var t = m.Raiz.transform.Find(nomePeca);
                if (!t) continue;
                string chave = nomePeca.Substring("aviao_".Length);
                if (!m.Marcas.TryGetValue("piv_" + chave, out var piv))
                {
                    piv = t.GetComponent<MeshFilter>()?.sharedMesh?.bounds.center ?? Vector3.zero;
                    Plugin.L.LogWarning($"[aviao] {nome}: peca {nomePeca} sem piv_{chave}; giro no centro dela");
                }
                var pivo = new GameObject("piv_" + chave).transform;
                pivo.SetParent(m.Raiz.transform, false);
                pivo.localPosition = piv;
                t.SetParent(pivo, false);
                t.localPosition = -piv;
                var p = new Peca { Nome = chave, Pivo = pivo, PosBase = piv };
                if (m.Marcas.TryGetValue("eixo_" + chave, out var e) && (e - piv).sqrMagnitude > 1e-4f) p.Eixo = (e - piv).normalized;
                else p.Eixo = PadraoEixo(chave);
                if (m.Marcas.TryGetValue("eixo_" + chave + "_rol", out var e2) && (e2 - piv).sqrMagnitude > 1e-4f) p.Eixo2 = (e2 - piv).normalized;
                else if (chave == "manche" || chave == "amuleto") p.Eixo2 = Vector3.forward;
                m.Pecas[chave] = p;
            }
            if (m.Pecas.TryGetValue("helice", out var h))
            {
                var mf = h.Pivo.GetComponentInChildren<MeshFilter>();
                if (mf && mf.sharedMesh)
                {
                    float r = 0f;
                    foreach (var v in mf.sharedMesh.vertices) r = Mathf.Max(r, Vector3.ProjectOnPlane(v - h.PosBase, h.Eixo).magnitude);
                    m.RaioHelice = Mathf.Clamp(r, 0.3f, 2.5f);
                }
            }
            Plugin.L.LogInfo($"[aviao] modelo {nome}: {m.Pecas.Count} pecas animadas, {m.Marcas.Count} marcadores, caixa {m.Caixa.size}");
            return m;
        }

        private static Vector3 PadraoEixo(string chave)
        {
            switch (chave)
            {
                case "helice": return Vector3.forward;
                case "leme": case "bussola": return Vector3.up;
                case "ponteiro_vel": case "ponteiro_alt": return Vector3.back;
                default: return Vector3.right;
            }
        }

        // ------------------------------------------------------------------ animacao

        public void Girar(string chave, float graus, float graus2 = 0f)
        {
            if (!Pecas.TryGetValue(chave, out var p) || !p.Pivo) return;
            var q = Quaternion.AngleAxis(graus, p.Eixo);
            if (graus2 != 0f && p.Eixo2 != Vector3.zero) q = Quaternion.AngleAxis(graus2, p.Eixo2) * q;
            p.Pivo.localRotation = q;
        }

        public void Deslizar(string chave, Vector3 desloc)
        {
            if (!Pecas.TryGetValue(chave, out var p) || !p.Pivo) return;
            p.Pivo.localPosition = p.PosBase + desloc;
        }

        // ------------------------------------------------------------------ fisica a partir do modelo

        /// <summary>Preenche celulas, apoios e quinas dos parametros a partir da malha e dos marcadores.</summary>
        public void Medir(AviaoParams P)
        {
            P.AlturaCG = Mathf.Clamp(Marca("cg", new Vector3(0, 0.6f, 0)).y, 0.2f, 1.4f);
            var cel = new Dictionary<(int, int), Vector4>();
            const float Lado = 0.7f;
            // dados crus do arquivo (a malha do Unity ja foi duplicada para dupla face) com as normais exportadas
            foreach (var part in Model.Raw.parts)
            {
                if (part.v == null || part.t == null || part.n == null) continue;
                Vector3 V(int i) => new Vector3(part.v[3 * i], part.v[3 * i + 1], part.v[3 * i + 2]);
                Vector3 N(int i) => new Vector3(part.n[3 * i], part.n[3 * i + 1], part.n[3 * i + 2]);
                var t = part.t;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = V(t[i]), b = V(t[i + 1]), c = V(t[i + 2]);
                    var n = (N(t[i]) + N(t[i + 1]) + N(t[i + 2])).normalized;
                    // so faces viradas para baixo (fundo do casco, esquis, boias) perto ou abaixo da linha d'agua
                    if (n.y > -0.25f) continue;
                    var cen = (a + b + c) / 3f;
                    if (cen.y > 0.45f) continue;
                    float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                    if (area < 1e-6f) continue;
                    float proj = area * -n.y;
                    var k = (Mathf.FloorToInt(cen.x / Lado), Mathf.FloorToInt(cen.z / Lado));
                    float ymin = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                    if (cel.TryGetValue(k, out var acc))
                        cel[k] = new Vector4(acc.x + cen.x * proj, Mathf.Min(acc.y, ymin), acc.z + cen.z * proj, acc.w + proj);
                    else
                        cel[k] = new Vector4(cen.x * proj, ymin, cen.z * proj, proj);
                }
            }
            // a area so vale como proporcao: a calibragem acerta o total para boiar na linha d'agua
            P.Celulas.Clear();
            foreach (var c in cel.Values)
                if (c.w > 0.02f) P.Celulas.Add(new Vector4(c.x / c.w, c.y, c.z / c.w, Mathf.Min(c.w, Lado * Lado)));
            if (P.Celulas.Count < 4)
            {
                Plugin.L.LogWarning($"[aviao] so {P.Celulas.Count} celulas de flutuacao: casco generico");
                P.Celulas.Clear();
                for (float z = -2.5f; z <= 2.5f; z += 0.7f)
                    for (float x = -0.6f; x <= 0.6f; x += 0.6f)
                        P.Celulas.Add(new Vector4(x, -0.25f + 0.15f * Mathf.Abs(x), z, 0.42f));
            }
            P.Calibrar();

            P.Apoios.Clear();
            foreach (var nome in new[] { "apoio_esqui_lf", "apoio_esqui_rf", "apoio_esqui_lt", "apoio_esqui_rt", "apoio_cauda", "apoio_boia_l", "apoio_boia_r", "quilha_degrau" })
                if (Marcas.TryGetValue(nome, out var p)) P.Apoios.Add(p);
            if (P.Apoios.Count < 3)
            {
                float yb = Caixa.min.y;
                P.Apoios.AddRange(new[] { new Vector3(-0.7f, yb, 1.5f), new Vector3(0.7f, yb, 1.5f), new Vector3(-0.7f, yb, -1f), new Vector3(0.7f, yb, -1f), new Vector3(0, yb + 0.4f, Caixa.min.z + 0.3f) });
            }

            // quinas: nariz, pontas das asas, ponta de baixo da helice, cauda
            P.Quinas.Clear();
            Vector3 nariz = Vector3.zero, cauda = Vector3.zero, pontaL = Vector3.zero, pontaR = Vector3.zero;
            float zMax = float.MinValue, zMin = float.MaxValue, xMin = float.MaxValue, xMax = float.MinValue;
            foreach (var (part, mesh) in Model.Parts)
                foreach (var v in mesh.vertices)
                {
                    if (v.z > zMax) { zMax = v.z; nariz = v; }
                    if (v.z < zMin) { zMin = v.z; cauda = v; }
                    if (v.x < xMin) { xMin = v.x; pontaL = v; }
                    if (v.x > xMax) { xMax = v.x; pontaR = v; }
                }
            P.Quinas.Add(nariz);
            P.Quinas.Add(pontaL);
            P.Quinas.Add(pontaR);
            P.Quinas.Add(cauda);
            if (Pecas.TryGetValue("helice", out var h)) P.Quinas.Add(h.PosBase + Vector3.down * RaioHelice);
            P.Nariz = new Vector3(0, Mathf.Max(nariz.y, 0.3f), zMax);
            float env = xMax - xMin;
            if (env > 7f && env < 16f) P.Envergadura = env;
            P.Helice = Pecas.TryGetValue("helice", out var hh) ? hh.PosBase : new Vector3(0, 2.5f, 0.5f);
            Plugin.L.LogInfo($"[aviao] fisica: {P.Celulas.Count} celulas (escala {P.EscalaArea:0.00}), {P.Apoios.Count} apoios, envergadura {P.Envergadura:0.0} m, CG {P.AlturaCG:0.00} m, helice r {RaioHelice:0.00}");
        }
    }
}
