using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Maos do piloto nos comandos com as poses e clipes do Astra (assets/anims/aviao_maos.anim.json):
    /// cada pose e a do osso r_IK/l_IK no espaco do pivo da peca (manche, acelerador, alavanca dos flaps, partida) mais
    /// os 15 dedos. Aqui so se mistura: manche bilinear pelas 9 poses (prof, ail), acelerador e flap lineares, aperto
    /// por cima no tranco/estol, e os clipes pegar/soltar, flap ida/volta e partida (com a peca da partida junto).
    /// </summary>
    internal static class AviaoMaosAnim
    {
        internal sealed class Pose
        {
            public bool Direita;
            public string Peca;
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            public Quaternion[] Dedos;
        }

        internal sealed class Chave { public float T, Peso; public string Pose; }

        internal sealed class Clipe
        {
            public bool Direita;
            public float Duracao;
            public readonly List<Chave> Chaves = new List<Chave>();
            public string PecaChave;
            public readonly List<(float t, float graus)> Giro = new List<(float, float)>();
            public readonly List<(float t, Vector3 d)> Desliza = new List<(float, Vector3)>();
        }

        internal static readonly Dictionary<string, Pose> Poses = new Dictionary<string, Pose>();
        internal static readonly Dictionary<string, Clipe> Clipes = new Dictionary<string, Clipe>();
        private static string[] _nomesR = new string[0], _nomesL = new string[0];
        private static bool _carregado;

        internal static bool Ok => Carregar() && Poses.ContainsKey("manche_0") && Poses.ContainsKey("manete_0");

        internal static bool Carregar()
        {
            if (_carregado) return Poses.Count > 0;
            _carregado = true;
            var file = Path.Combine(Plugin.Dir ?? "", "anims", "aviao_maos.anim.json");
            if (!File.Exists(file)) { Plugin.L.LogInfo("[aviao] maos: sem aviao_maos.anim.json (pega procedural)"); return false; }
            try
            {
                var j = JObject.Parse(File.ReadAllText(file));
                if (j["dedos"] is JObject d)
                {
                    _nomesR = (d["r"] as JArray)?.ToObject<string[]>() ?? _nomesR;
                    _nomesL = (d["l"] as JArray)?.ToObject<string[]>() ?? _nomesL;
                }
                if (j["poses"] is JObject ps)
                    foreach (var kv in ps)
                    {
                        var jp = (JObject)kv.Value;
                        var p = new Pose { Direita = (string)jp["mao"] != "l", Peca = (string)jp["peca"] ?? "" };
                        if (jp["pos"] is JArray a) p.Pos = new Vector3((float)a[0], (float)a[1], (float)a[2]);
                        if (jp["rot"] is JArray r) p.Rot = Norm(new Quaternion((float)r[0], (float)r[1], (float)r[2], (float)r[3]));
                        if (jp["dedos"] is JArray dd)
                        {
                            p.Dedos = new Quaternion[dd.Count];
                            for (int i = 0; i < dd.Count; i++) { var q = (JArray)dd[i]; p.Dedos[i] = Norm(new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3])); }
                        }
                        Poses[kv.Key] = p;
                    }
                if (j["clipes"] is JObject cs)
                    foreach (var kv in cs)
                    {
                        var jc = (JObject)kv.Value;
                        var c = new Clipe { Direita = (string)jc["mao"] != "l", Duracao = jc.Value<float?>("duracao") ?? 0.4f };
                        if (jc["chaves"] is JArray ch)
                            foreach (JObject k in ch) c.Chaves.Add(new Chave { T = k.Value<float?>("t") ?? 0f, Peso = k.Value<float?>("peso") ?? 1f, Pose = (string)k["pose"] });
                        c.Chaves.Sort((x, y) => x.T.CompareTo(y.T));
                        if (jc["peca"] is JObject pc)
                        {
                            c.PecaChave = (string)pc["chave"];
                            if (pc["giro"] is JArray g) foreach (JArray k in g) c.Giro.Add(((float)k[0], (float)k[1]));
                            if (pc["desliza"] is JArray ds) foreach (JArray k in ds) c.Desliza.Add(((float)k[0], new Vector3((float)k[1], (float)k[2], (float)k[3])));
                        }
                        if (c.Duracao <= 0f && c.Chaves.Count > 0) c.Duracao = c.Chaves[c.Chaves.Count - 1].T;
                        Clipes[kv.Key] = c;
                    }
                Plugin.L.LogInfo($"[aviao] maos: {Poses.Count} poses e {Clipes.Count} clipes do Astra ({string.Join(", ", Clipes.Keys)})");
            }
            catch (Exception e) { Plugin.L.LogWarning("[aviao] maos: json invalido: " + e.Message); Poses.Clear(); Clipes.Clear(); }
            return Poses.Count > 0;
        }

        /// <summary>Indices dos dedos do PlayerHands na ordem do arquivo (pelo nome).</summary>
        internal static int[] Mapa(Transform[] dedos, bool direita)
        {
            var nomes = direita ? _nomesR : _nomesL;
            var m = new int[nomes.Length];
            for (int i = 0; i < nomes.Length; i++)
            {
                m[i] = -1;
                if (dedos == null) continue;
                for (int k = 0; k < dedos.Length; k++) if (dedos[k] && dedos[k].name == nomes[i]) { m[i] = k; break; }
            }
            return m;
        }

        // ------------------------------------------------------------------ pose no mundo

        /// <summary>Pose resolvida no mundo (osso IK) + dedos locais.</summary>
        internal struct Mundo
        {
            public Vector3 Pos;
            public Quaternion Rot;
            public Quaternion[] Dedos;
            public bool Valida;
        }

        private static Transform Pivo(Aviao a, string peca)
        {
            if (string.IsNullOrEmpty(peca)) return a.Modelo.Raiz ? a.Modelo.Raiz.transform : a.transform;
            return a.Modelo.Pecas.TryGetValue(peca, out var p) ? p.Pivo : null;
        }

        private static Mundo NoMundo(Aviao a, Vector3 pos, Quaternion rot, Quaternion[] dedos, string peca)
        {
            var pv = Pivo(a, peca);
            if (!pv) return default;
            return new Mundo { Pos = pv.TransformPoint(pos), Rot = pv.rotation * rot, Dedos = dedos, Valida = true };
        }

        /// <summary>Mistura ponderada de poses (mesma peca): pos linear, rot e dedos por soma de quaternions.</summary>
        private static Mundo Misturar(Aviao a, params (string nome, float w)[] itens)
        {
            Vector3 pos = Vector3.zero; Vector4 rot = Vector4.zero; Vector4[] dd = null; float wt = 0f; string peca = null;
            Quaternion ref0 = Quaternion.identity;
            foreach (var (nome, w) in itens)
            {
                if (w <= 1e-4f || !Poses.TryGetValue(nome, out var p)) continue;
                if (peca == null) { peca = p.Peca; ref0 = p.Rot; }
                pos += p.Pos * w;
                rot += Alinhado(p.Rot, ref0) * w;
                if (p.Dedos != null)
                {
                    if (dd == null) dd = new Vector4[p.Dedos.Length];
                    for (int i = 0; i < dd.Length && i < p.Dedos.Length; i++) dd[i] += Alinhado(p.Dedos[i], p.Dedos[i]) * w;
                }
                wt += w;
            }
            if (wt <= 1e-4f || peca == null) return default;
            Quaternion[] dedos = null;
            if (dd != null) { dedos = new Quaternion[dd.Length]; for (int i = 0; i < dd.Length; i++) dedos[i] = Norm(V2Q(dd[i])); }
            return NoMundo(a, pos / wt, Norm(V2Q(rot)), dedos, peca);
        }

        private static Vector4 Alinhado(Quaternion q, Quaternion r)
        {
            var v = new Vector4(q.x, q.y, q.z, q.w);
            return Quaternion.Dot(q, r) < 0f ? -v : v;
        }

        private static Quaternion V2Q(Vector4 v) => new Quaternion(v.x, v.y, v.z, v.w);

        private static Quaternion Norm(Quaternion q)
        {
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return n > 1e-6f ? new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n) : Quaternion.identity;
        }

        /// <summary>Manche: bilinear no quadrante de (ail, prof) entre centro, bordas e canto.</summary>
        internal static Mundo Manche(Aviao a, float prof, float ail)
        {
            string fb = prof < 0f ? "frente" : "tras", lr = ail < 0f ? "esq" : "dir";
            float v = Mathf.Clamp01(Mathf.Abs(prof)), u = Mathf.Clamp01(Mathf.Abs(ail));
            string canto = "manche_" + fb + "_" + lr;
            if (!Poses.ContainsKey(canto)) canto = null;
            return Misturar(a, ("manche_0", (1 - u) * (1 - v)), ("manche_" + lr, u * (1 - v)), ("manche_" + fb, (1 - u) * v), (canto ?? "manche_0", u * v));
        }

        internal static Mundo Manete(Aviao a, float acel) => Misturar(a, ("manete_0", 1f - acel), ("manete_1", acel));

        internal static Mundo Flap(Aviao a, float flap) =>
            Poses.ContainsKey("flap_0") ? Misturar(a, ("flap_0", 1f - flap), ("flap_1", flap)) : default;

        /// <summary>Aperto por cima: dedos (e um pouco o punho) em direcao a pose de aperto.</summary>
        internal static Mundo Apertar(Aviao a, Mundo m, string aperto, string neutro, float w)
        {
            if (w <= 0f || !m.Valida || !Poses.TryGetValue(aperto, out var ap) || !Poses.TryGetValue(neutro, out var nt)) return m;
            var pv = Pivo(a, ap.Peca);
            if (pv) m.Pos += pv.TransformVector(ap.Pos - nt.Pos) * w;
            m.Rot = m.Rot * Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(nt.Rot) * ap.Rot, w);
            if (m.Dedos != null && ap.Dedos != null)
            {
                var d = new Quaternion[m.Dedos.Length];
                for (int i = 0; i < d.Length; i++) d[i] = i < ap.Dedos.Length ? Quaternion.Slerp(m.Dedos[i], ap.Dedos[i], w) : m.Dedos[i];
                m.Dedos = d;
            }
            return m;
        }

        /// <summary>Pose estatica pelo nome no mundo.</summary>
        internal static Mundo Estatica(Aviao a, string nome) =>
            Poses.TryGetValue(nome, out var p) ? NoMundo(a, p.Pos, p.Rot, p.Dedos, p.Peca) : default;

        // ------------------------------------------------------------------ clipes

        /// <summary>
        /// Clipe no tempo t: pose (mundo) e peso (0 = a mao onde o jogo deixa). Nomes "manche*", "manete*" e "flap*" sao
        /// trocados pela pose viva (misturada pelos comandos agora), para o fim do clipe casar com a mistura.
        /// </summary>
        internal static bool Amostrar(Aviao a, Clipe c, float t, Func<string, Mundo> viva, out Mundo m, out float peso)
        {
            m = default; peso = 0f;
            if (c == null || c.Chaves.Count == 0) return false;
            int i = 0;
            while (i < c.Chaves.Count - 1 && c.Chaves[i + 1].T <= t) i++;
            var k0 = c.Chaves[i];
            var k1 = i + 1 < c.Chaves.Count ? c.Chaves[i + 1] : k0;
            float s = k1.T > k0.T ? Mathf.Clamp01((t - k0.T) / (k1.T - k0.T)) : 1f;
            s = s * s * (3f - 2f * s);
            var m0 = viva(k0.Pose);
            var m1 = viva(k1.Pose);
            if (!m0.Valida && !m1.Valida) return false;
            if (!m0.Valida) m0 = m1;
            if (!m1.Valida) m1 = m0;
            m.Pos = Vector3.Lerp(m0.Pos, m1.Pos, s);
            m.Rot = Quaternion.Slerp(m0.Rot, m1.Rot, s);
            if (m0.Dedos != null && m1.Dedos != null)
            {
                m.Dedos = new Quaternion[Mathf.Min(m0.Dedos.Length, m1.Dedos.Length)];
                for (int d = 0; d < m.Dedos.Length; d++) m.Dedos[d] = Quaternion.Slerp(m0.Dedos[d], m1.Dedos[d], s);
            }
            else m.Dedos = m0.Dedos ?? m1.Dedos;
            m.Valida = true;
            peso = Mathf.Lerp(k0.Peso, k1.Peso, s);
            return true;
        }

        /// <summary>Peca do clipe (partida): giro e deslize no tempo t.</summary>
        internal static void PecaDoClipe(Aviao a, Clipe c, float t)
        {
            if (c == null || string.IsNullOrEmpty(c.PecaChave)) return;
            if (c.Giro.Count > 0) a.Modelo.Girar(c.PecaChave, Trilha(c.Giro, t));
            if (c.Desliza.Count > 0) a.Modelo.Deslizar(c.PecaChave, TrilhaV(c.Desliza, t));
        }

        private static float Trilha(List<(float t, float v)> k, float t)
        {
            if (t <= k[0].t) return k[0].v;
            for (int i = 0; i < k.Count - 1; i++)
                if (t < k[i + 1].t) return Mathf.Lerp(k[i].v, k[i + 1].v, Mathf.SmoothStep(0f, 1f, (t - k[i].t) / Mathf.Max(1e-4f, k[i + 1].t - k[i].t)));
            return k[k.Count - 1].v;
        }

        private static Vector3 TrilhaV(List<(float t, Vector3 v)> k, float t)
        {
            if (t <= k[0].t) return k[0].v;
            for (int i = 0; i < k.Count - 1; i++)
                if (t < k[i + 1].t) return Vector3.Lerp(k[i].v, k[i + 1].v, Mathf.SmoothStep(0f, 1f, (t - k[i].t) / Mathf.Max(1e-4f, k[i + 1].t - k[i].t)));
            return k[k.Count - 1].v;
        }
    }
}
