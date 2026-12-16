using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Área de acerto da Jamanta (204) colada na malha. As 9 caixas da Manta do jogo cobriam só 55% do corpo (a cauda,
    /// os chifres e as pontas das asas ficavam de fora) e, rígidas no osso da asa, descolavam da pele quando a asa batia,
    /// porque a malha dobra suave: o peso da asa sobe de 0 em |y| 0,15 até 0,98 na ponta (v2lib.w_manta).
    /// Agora a malha é amostrada em faixas de envergadura x células de corda, cada célula vira uma caixa no espaço do
    /// osso do corpo, e cada faixa segue a asa com o peso médio dela (rotação proporcional ao peso, como a pele).
    /// As caixas originais continuam fazendo a física e a massa, mas na camada Default, onde tiro, soco e explosão
    /// não as encontram.
    /// </summary>
    internal static class JamantaBody
    {
        /// <summary>Faixa de envergadura: caixas no espaço do osso do corpo e o quanto seguem a asa.</summary>
        internal sealed class Strip
        {
            public int Wing;                // índice do osso da asa no SkinnedMeshRenderer (0 = parada no corpo)
            public float W;                 // peso médio da asa na faixa
            public Vector3 Anchor;          // ponto onde a pose da faixa casa com a pele
            public readonly List<(Vector3 lo, Vector3 hi)> Boxes = new List<(Vector3, Vector3)>();
        }

        // medidas no espaço da malha (blender/bosses_v2.py, jamanta()): corda em x (nariz em -x), envergadura em y, cima em z
        private const float Step = 0.03f;           // espaçamento da amostra nos triângulos
        private const float Span = 0.12f;           // largura da faixa de envergadura
        private const float Chord = 0.25f, HeadChord = 0.125f, Head = -1f;     // células; a cabeça e os chifres mais finos
        private const float CrestR = 0.2f, CrestZ = 0.2f, CrestChord = 0.07f, CrestSlice = 0.08f;  // cristais da espinha
        private const float CrestFrom = -0.9f, CrestTo = 0.95f;
        private const float Grow = 0.025f;          // quanto uma célula pode engordar ao juntar com a vizinha

        private static readonly Dictionary<Mesh, Strip[]> Cache = new Dictionary<Mesh, Strip[]>();

        public static Strip[] For(Mesh mesh)
        {
            if (!mesh) return null;
            if (Cache.TryGetValue(mesh, out var s)) return s;
            s = Build(mesh.vertices, mesh.triangles, mesh.boneWeights, mesh.bindposes);
            Cache[mesh] = s;
            return s;
        }

        /// <summary>Na carga: calcula as caixas uma vez e põe o componente que monta a área de acerto em cada Jamanta.</summary>
        public static void Fit(Creature boss, Mesh mesh)
        {
            var strips = For(mesh);
            if (strips == null || strips.Length == 0) { Plugin.L.LogWarning("[jamanta] malha sem pesos: fica a área de acerto do jogo"); return; }
            if (!boss.GetComponent<JamantaHitbox>()) boss.gameObject.AddComponent<JamantaHitbox>();
            Plugin.L.LogInfo($"[jamanta] área de acerto: {strips.Sum(x => x.Boxes.Count)} caixas em {strips.Length} faixas ({strips.Count(x => x.W > 0f)} seguem as asas)");
        }

        private sealed class Cell
        {
            public Vector3 Lo = Vector3.positiveInfinity, Hi = Vector3.negativeInfinity;
            public int Slice, Count;
            public float Size, ChordSum;
        }

        private sealed class Group
        {
            public int Side, Index, Count;
            public float WeightSum;
            public readonly int[] Votes = new int[8];
            public readonly Dictionary<long, Cell> Cells = new Dictionary<long, Cell>();
        }

        /// <summary>Faixas da malha em repouso (só aritmética: dá para testar fora do jogo).</summary>
        internal static Strip[] Build(Vector3[] v, int[] tris, BoneWeight[] bw, Matrix4x4[] bind)
        {
            if (v == null || bw == null || bind == null || bw.Length != v.Length || bind.Length < 2) return new Strip[0];
            var toBody = bind[0];
            // eixo local do osso do corpo para corda, envergadura e cima da malha
            var axis = new int[3];
            var sign = new float[3];
            for (int k = 0; k < 3; k++)
            {
                int best = 0;
                for (int j = 1; j < 3; j++) if (Mathf.Abs(toBody[j, k]) > Mathf.Abs(toBody[best, k])) best = j;
                axis[k] = best;
                sign[k] = Mathf.Sign(toBody[best, k]);
            }
            int ch = axis[0], sp = axis[1], up = axis[2];

            var u = new Vector3[v.Length];
            var wing = new float[v.Length];
            var bone = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                u[i] = toBody.MultiplyPoint3x4(v[i]);
                var b = bw[i];
                float w = 0f, top = 0f;
                int bi = 0;
                void Add(int idx, float wt)
                {
                    if (idx == 0 || wt <= 0f) return;
                    w += wt;
                    if (wt > top) { top = wt; bi = idx; }
                }
                Add(b.boneIndex0, b.weight0); Add(b.boneIndex1, b.weight1); Add(b.boneIndex2, b.weight2); Add(b.boneIndex3, b.weight3);
                wing[i] = w;
                bone[i] = bi;
            }

            var groups = new Dictionary<int, Group>();
            void Sample(Vector3 p, float w, int b)
            {
                float c = p[ch] * sign[0], s = p[sp] * sign[1], z = p[up] * sign[2];
                float a = Mathf.Abs(s);
                int side = s >= 0f ? 1 : -1, strip = Mathf.FloorToInt(a / Span);
                bool crest = a < CrestR && z > CrestZ && c > CrestFrom && c < CrestTo;
                int slice = crest ? 1 + Mathf.FloorToInt((z - CrestZ) / CrestSlice) : 0;
                float size = crest ? CrestChord : c < Head ? HeadChord : Chord;
                int bin = Mathf.FloorToInt(c / size) + (crest ? 20000 : c < Head ? 10000 : 0);
                int gk = side * 1000 + strip;
                if (!groups.TryGetValue(gk, out var g)) groups[gk] = g = new Group { Side = side, Index = strip };
                g.Count++;
                g.WeightSum += w;
                if (b > 0 && b < g.Votes.Length) g.Votes[b]++;
                long ck = (long)slice * 100000 + bin;
                if (!g.Cells.TryGetValue(ck, out var cell)) g.Cells[ck] = cell = new Cell { Slice = slice, Size = size };
                cell.Lo = Vector3.Min(cell.Lo, p);
                cell.Hi = Vector3.Max(cell.Hi, p);
                cell.Count++;
                cell.ChordSum += c;
            }

            // amostra cada triângulo numa grade baricêntrica de passo <= Step
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector3 A = u[i0], B = u[i1], C = u[i2];
                float edge = Mathf.Max((A - B).magnitude, Mathf.Max((B - C).magnitude, (C - A).magnitude));
                int n = Mathf.Max(1, Mathf.CeilToInt(edge / Step));
                int b = wing[i0] >= wing[i1] && wing[i0] >= wing[i2] ? bone[i0] : wing[i1] >= wing[i2] ? bone[i1] : bone[i2];
                for (int i = 0; i <= n; i++)
                    for (int j = 0; j <= n - i; j++)
                    {
                        int k = n - i - j;
                        Sample((A * i + B * j + C * k) / n, (wing[i0] * i + wing[i1] * j + wing[i2] * k) / n, b);
                    }
            }

            var result = new List<Strip>();
            foreach (var g in groups.Values.OrderBy(x => x.Side).ThenBy(x => x.Index))
            {
                float w = g.WeightSum / g.Count;
                int wb = Array.IndexOf(g.Votes, g.Votes.Max());
                var strip = new Strip { Wing = w > 0.005f ? wb : 0, W = w > 0.005f ? w : 0f };
                var cells = g.Cells.Values.Where(c => c.Count >= 3).OrderBy(c => c.Slice).ThenBy(c => c.ChordSum / c.Count).ToList();
                // encosta as caixas na borda da célula: vizinhas ficam sem fresta (a amostra para a até Step da borda)
                float s0 = g.Index * Span, s1 = s0 + Span;
                if (g.Side < 0) { float t0 = -s1; s1 = -s0; s0 = t0; }
                foreach (var c in cells)
                {
                    Snap(c, sp, s0 * sign[1], s1 * sign[1]);
                    if (c.Slice != 0) continue;
                    float c0 = Mathf.Floor(c.ChordSum / c.Count / c.Size) * c.Size;
                    Snap(c, ch, c0 * sign[0], (c0 + c.Size) * sign[0]);
                }
                // junta vizinhas na corda quando a caixa unida não engorda nem alarga
                Cell cur = null;
                foreach (var c in cells)
                {
                    if (cur != null && cur.Slice == 0 && c.Slice == 0)
                    {
                        var lo = Vector3.Min(cur.Lo, c.Lo);
                        var hi = Vector3.Max(cur.Hi, c.Hi);
                        float grow = 0f;
                        foreach (int a in new[] { sp, up })
                            grow = Mathf.Max(grow, Mathf.Max(Mathf.Max(cur.Lo[a] - lo[a], hi[a] - cur.Hi[a]), Mathf.Max(c.Lo[a] - lo[a], hi[a] - c.Hi[a])));
                        if (grow <= Grow && hi[ch] - lo[ch] <= cur.Hi[ch] - cur.Lo[ch] + c.Hi[ch] - c.Lo[ch] + Step)
                        {
                            cur = new Cell { Lo = lo, Hi = hi, Count = cur.Count + c.Count };
                            continue;
                        }
                    }
                    if (cur != null) strip.Boxes.Add((cur.Lo, cur.Hi));
                    cur = c;
                }
                if (cur != null) strip.Boxes.Add((cur.Lo, cur.Hi));
                if (strip.Boxes.Count == 0) continue;
                var all = strip.Boxes.Aggregate((a, b) => (Vector3.Min(a.lo, b.lo), Vector3.Max(a.hi, b.hi)));
                strip.Anchor = (all.lo + all.hi) * 0.5f;
                result.Add(strip);
            }
            return result.ToArray();
        }

        private static void Snap(Cell c, int axis, float a, float b)
        {
            float lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            if (c.Lo[axis] - lo < Step) c.Lo[axis] = lo;
            if (hi - c.Hi[axis] < Step) c.Hi[axis] = hi;
        }
    }

    /// <summary>
    /// Monta, em cada Jamanta (servidor e clientes), as caixas de acerto de JamantaBody e as move com as asas.
    /// As caixas são sólidas para consultas (tiro, soco, explosão, mira) mas não encostam em nada (excludeLayers);
    /// a massa e a inércia do corpo ficam as do jogo. As caixas originais vão para a camada Default, com as mesmas
    /// colisões de ItemPart, e saem do alcance das consultas de acerto.
    /// </summary>
    internal sealed class JamantaHitbox : MonoBehaviour
    {
        private struct Moving { public Transform T, Bone; public Matrix4x4 Rest; public float W; public Vector3 Anchor; }

        private Transform _body;
        private Moving[] _moving = new Moving[0];
        private GameObject[] _solid = new GameObject[0];
        private Collider[] _mine = new Collider[0];
        public IReadOnlyList<Collider> Colliders => _mine;

        private void Awake()
        {
            try { Build(); }
            catch (Exception e) { Plugin.L.LogWarning("[jamanta] área de acerto: " + e); }
        }

        private void Build()
        {
            var item = GetComponent<Item>();
            var smr = GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.bones != null && r.bones.Length >= 3);
            var strips = smr ? JamantaBody.For(smr.sharedMesh) : null;
            if (!item || strips == null || strips.Length == 0) return;
            var bones = smr.bones;
            var bind = smr.sharedMesh.bindposes;
            _body = bones[0];
            var rig = GetComponent<Rigidbody>(); // item.Rig só existe depois do Awake do Item

            // massa e inércia de antes: as caixas novas não podem mexer no centro (o cérebro guia por ele) nem nas batidas
            Vector3 com = rig ? rig.centerOfMass : Vector3.zero, inertia = rig ? rig.inertiaTensor : Vector3.zero;
            var inertiaRot = rig ? rig.inertiaTensorRotation : Quaternion.identity;

            var world = R.Get<Collider[]>(typeof(Item), item, "_worldColliders") ?? new Collider[0];
            var pick = R.Get<Collider>(typeof(Item), item, "_pickUpCollider");
            // ItemPart encosta também em BoatItemCollider e SellTrigger, e Default em ItemInHand: iguala as duas
            int include = LayerMask.GetMask("BoatItemCollider", "SellTrigger"), exclude = LayerMask.GetMask("ItemInHand");
            _solid = world.Where(c => c && !c.isTrigger).Select(c => c.gameObject).Distinct().ToArray();
            foreach (var c in world)
            {
                if (!c || c.isTrigger) continue;
                c.includeLayers = include;
                c.excludeLayers = exclude;
            }

            int layer = LayerMask.NameToLayer("ItemPart");
            var mine = new List<Collider>();
            var moving = new List<Moving>();
            GameObject still = null;
            for (int i = 0; i < strips.Length; i++)
            {
                var s = strips[i];
                GameObject go;
                if (s.W <= 0f) go = still ?? (still = Child("AcertoCorpo"));
                else
                {
                    go = Child("AcertoAsa" + i);
                    // asa agora em relação a ela mesma no repouso, no espaço do corpo: corpo⁻¹ · asa · bind_asa · bind_corpo⁻¹
                    moving.Add(new Moving { T = go.transform, Bone = bones[s.Wing], Rest = bind[s.Wing] * bind[0].inverse, W = s.W, Anchor = s.Anchor });
                }
                go.layer = layer;
                foreach (var (lo, hi) in s.Boxes)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = (lo + hi) * 0.5f;
                    box.size = Vector3.Max(hi - lo, Vector3.one * 0.01f);
                    box.excludeLayers = ~0;
                    mine.Add(box);
                }
            }
            _mine = mine.ToArray();
            _moving = moving.ToArray();
            R.Set(typeof(Item), item, "_worldColliders", world.Concat(_mine).ToArray());
            ItemManager.Add(item, pick, _mine);

            if (rig && inertia.x > 0f && inertia.y > 0f && inertia.z > 0f && !float.IsNaN(com.x))
            {
                rig.centerOfMass = com;
                rig.inertiaTensor = inertia;
                rig.inertiaTensorRotation = inertiaRot;
            }
            else Plugin.L.LogWarning($"[jamanta] massa do corpo não lida no Awake (centro {com}, inércia {inertia}): fica automática");
            Solid();
            Pose();
        }

        private GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_body, false);
            return go;
        }

        private void OnEnable() => StartCoroutine(Follow());

        private IEnumerator Follow()
        {
            var wait = new WaitForFixedUpdate();
            while (true)
            {
                // depois do passo da física: a asa já está na pose nova; sincroniza antes das consultas do próximo passo
                yield return wait;
                Sync();
            }
        }

        internal void Sync()
        {
            Solid();
            if (Pose()) Physics.SyncTransforms();
        }

        private void LateUpdate() => Solid();

        /// <summary>O Item põe os colisores em ItemPart ao nascer/soltar; os da física voltam para Default.</summary>
        private void Solid()
        {
            foreach (var go in _solid)
                if (go && go.layer != 0) go.layer = 0;
        }

        /// <summary>Cada faixa gira com a asa na proporção do peso dela e casa com a pele no ponto de âncora.</summary>
        private bool Pose()
        {
            if (!_body || _moving.Length == 0) return false;
            var inv = _body.worldToLocalMatrix;
            foreach (var m in _moving)
            {
                if (!m.T || !m.Bone) continue;
                var rel = inv * m.Bone.localToWorldMatrix * m.Rest;
                var q = Quaternion.Slerp(Quaternion.identity, rel.rotation, m.W);
                var skin = Vector3.Lerp(m.Anchor, rel.MultiplyPoint3x4(m.Anchor), m.W);
                m.T.localRotation = q;
                m.T.localPosition = skin - q * m.Anchor;
            }
            return true;
        }
    }
}
