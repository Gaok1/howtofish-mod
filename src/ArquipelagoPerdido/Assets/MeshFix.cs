using System.Collections.Generic;
using UnityEngine;

namespace ArquipelagoPerdido.Assets
{
    /// <summary>
    /// Completa as malhas do mod com os canais que os shaders do jogo esperam (iguais as malhas do jogo):
    ///  - tangentes (o normal map usa; sem elas a luz vira NaN e "explode" no bloom);
    ///  - UV1: projecao suave em volta de 0.5 (o jogo usa para o ruido/normal map);
    ///  - UV2: coordenada de EMISSAO na paleta ((0,0) = pixel preto = nao brilha). O farol do jogo brilha assim.
    /// </summary>
    internal static class MeshFix
    {
        public static void Finish(Mesh m, IList<bool> glowPerVertex = null, bool allGlow = false)
        {
            var verts = m.vertices;
            var norms = m.normals;
            if (norms == null || norms.Length != verts.Length) { m.RecalculateNormals(); norms = m.normals; }
            var uv0 = new List<Vector2>();
            m.GetUVs(0, uv0);
            int n = verts.Length;
            var tan = new Vector4[n];
            var uv1 = new Vector2[n];
            var uv2 = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                var nn = norms[i];
                var t = Vector3.Cross(nn, Vector3.up);
                if (t.sqrMagnitude < 1e-4f) t = Vector3.Cross(nn, Vector3.right);
                t.Normalize();
                tan[i] = new Vector4(t.x, t.y, t.z, 1f);
                var p = verts[i];
                uv1[i] = new Vector2(0.5f + (p.x + p.z) * 0.004f, 0.5f + p.y * 0.004f);
                bool g = allGlow || (glowPerVertex != null && i < glowPerVertex.Count && glowPerVertex[i]);
                uv2[i] = g && i < uv0.Count ? Dim(uv0[i]) : Vector2.zero;
            }
            m.tangents = tan;
            m.SetUVs(1, uv1);
            m.SetUVs(2, uv2);
        }

        /// <summary>Emissao mais contida: mesma cor, 3 tons mais escura na faixa da paleta (cada faixa = 8 linhas).</summary>
        private static Vector2 Dim(Vector2 uv)
        {
            int row = Mathf.Clamp(Mathf.FloorToInt((1f - uv.y) * 32f), 0, 31);
            int band = row / 8;
            int nr = Mathf.Min(row + 3, band * 8 + 7);
            return new Vector2(uv.x, 1f - (nr + 0.5f) / 32f);
        }

        /// <summary>Duplica os triangulos com a face invertida (folhas, velas, placas finas: visiveis dos dois lados).</summary>
        public static void DoubleSide(ref Vector3[] v, ref Vector3[] n, ref Vector2[] uv, ref int[] t, ref BoneWeight[] bw)
        {
            int nv = v.Length;
            var v2 = new Vector3[nv * 2]; var n2 = new Vector3[nv * 2]; var uv2 = new Vector2[nv * 2];
            BoneWeight[] bw2 = bw != null ? new BoneWeight[nv * 2] : null;
            for (int i = 0; i < nv; i++)
            {
                v2[i] = v2[i + nv] = v[i];
                n2[i] = n != null && i < n.Length ? n[i] : Vector3.up;
                n2[i + nv] = -n2[i];
                uv2[i] = uv2[i + nv] = uv[i];
                if (bw2 != null) bw2[i] = bw2[i + nv] = bw[i];
            }
            var t2 = new int[t.Length * 2];
            for (int i = 0; i < t.Length; i += 3)
            {
                t2[i] = t[i]; t2[i + 1] = t[i + 1]; t2[i + 2] = t[i + 2];
                t2[t.Length + i] = t[i] + nv; t2[t.Length + i + 1] = t[i + 2] + nv; t2[t.Length + i + 2] = t[i + 1] + nv;
            }
            v = v2; n = n2; uv = uv2; t = t2; bw = bw2;
        }
    }
}
