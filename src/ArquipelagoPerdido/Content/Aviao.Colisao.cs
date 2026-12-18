using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Colisao para PISAR no aviao (casco, asas, boias, esquis, cockpit), como no convés do barco do jogo. Os colisores
    /// ficam numa raiz separada, na camada do barco (o jogador pisa e pode pular dela, e a fisica de voo, que so olha a
    /// camada Level para o chao, nao bate nele mesmo), e andam no passo fisico, sem Rigidbody: quem estiver no caminho e
    /// so desempurrado, nunca arremessado com a velocidade do aviao.
    ///
    /// Quem esta em pe no aviao parado ou taxiando devagar acompanha o movimento (o deslocamento do passo e somado ao
    /// corpo, como o barco faz com AddBoatPos). Acima de ~14 m/s o aviao "escorrega" debaixo de quem esta em pe: cai.
    /// Acima de 30 m/s os colisores desligam (em voo ninguem fica em pe, e assim nada e empurrado no ar).
    /// Malhas: partes aviao_col_* do modelo (fase 2, simplificadas) ou, sem elas, as partes estaticas do desenho.
    /// </summary>
    internal sealed partial class Aviao
    {
        private Transform _colRaiz;
        internal Transform ColRaiz => _colRaiz;
        internal Vector3 ColPosAnt, ColPosAtu;
        internal Quaternion ColRotAnt = Quaternion.identity, ColRotAtu = Quaternion.identity;
        internal int ColPasso;
        internal const float VelCarrega = 14f, VelDesliga = 30f;

        private static readonly string[] NaoPisa = { "vidro", "gelo", "luz", "biruta", "glow", "helice", "penas_soltas" };

        private static int CamadaPisavel()
        {
            int pula = GameInfo.CanJumpOnLayers, barco = GameInfo.BoatLayer, level = GameInfo.LevelLayer;
            int mask = barco & pula;
            if (mask == 0) mask = pula & ~level;
            if (mask == 0) mask = barco;
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) return i;
            return 0;
        }

        private void CriarColisao()
        {
            var go = new GameObject("ArqAviaoColisao");
            DontDestroyOnLoad(go);
            _colRaiz = go.transform;
            int camada = CamadaPisavel();
            bool fase2 = Modelo.Model.Parts.Any(x => x.part.name.StartsWith("aviao_col"));
            int n = 0;
            foreach (var (part, mesh) in Modelo.Model.Parts)
            {
                bool usa = fase2 ? part.name.StartsWith("aviao_col")
                                 : part.material != "glow" && part.material != "glass" && part.material != "windy"
                                   && !AviaoModelo.Animadas.Contains(part.name) && !NaoPisa.Any(part.name.Contains);
                if (!usa) continue;
                var c = new GameObject(part.name);
                c.transform.SetParent(_colRaiz, false);
                c.layer = camada;
                if (part.collider == "box")
                {
                    var b = c.AddComponent<BoxCollider>();
                    b.center = mesh.bounds.center;
                    b.size = mesh.bounds.size;
                }
                else c.AddComponent<MeshCollider>().sharedMesh = MalhaDeUmLado(part, mesh);
                n++;
            }
            // as malhas so de colisao nao aparecem
            if (fase2)
                foreach (var r in Modelo.Raiz.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.StartsWith("aviao_col")) r.enabled = false;
            MundoJogo.Eu.Proprio = _colRaiz;
            var (o, rot) = PoseDoPasso();
            ColPosAnt = ColPosAtu = o;
            ColRotAnt = ColRotAtu = rot;
            _colRaiz.SetPositionAndRotation(o, rot);
            Plugin.L.LogInfo($"[aviao] colisao: {n} pecas pisaveis ({(fase2 ? "malhas aviao_col" : "malhas do desenho")}), camada {LayerMask.LayerToName(camada)} ({camada}); pula em {GameInfo.CanJumpOnLayers.value}, barco {GameInfo.BoatLayer.value}, level {GameInfo.LevelLayer.value}");
        }

        /// <summary>
        /// Malha de colisao com os triangulos do arquivo, de UM lado so. A malha de desenho foi duplicada com a face
        /// virada (MeshFix.DoubleSide); numa peca fina (asa, boia) as duas faces no mesmo lugar empurram para cima e
        /// para baixo ao mesmo tempo e o jogador atravessava.
        /// </summary>
        private static Mesh MalhaDeUmLado(ArquipelagoPerdido.Assets.HtfmPart part, Mesh desenho)
        {
            if (part.v == null || part.t == null) return desenho;
            int n = part.v.Length / 3;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = new Vector3(part.v[3 * i], part.v[3 * i + 1], part.v[3 * i + 2]);
            var m = new Mesh { name = "col_" + part.name };
            if (n > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = v;
            m.triangles = part.t;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>No passo fisico: a colisao vai para a pose do passo (uma vez por passo).</summary>
        private void MoverColisao()
        {
            if (!_colRaiz) return;
            var (o, r) = PoseDoPasso();
            ColPosAnt = ColPosAtu; ColRotAnt = ColRotAtu;
            ColPosAtu = o; ColRotAtu = r;
            ColPasso++;
            float v = F != null ? F.Vel.magnitude : Vel;
            bool liga = v < (_colRaiz.gameObject.activeSelf ? VelDesliga : VelDesliga - 5f);
            if (_colRaiz.gameObject.activeSelf != liga) _colRaiz.gameObject.SetActive(liga);
            _colRaiz.SetPositionAndRotation(o, r);
        }
    }

    /// <summary>Quem esta em pe no aviao acompanha o movimento dele (aviao parado, boiando ou taxiando devagar).</summary>
    [HarmonyPatch(typeof(PlayerMovement), "FixedUpdate")]
    internal static class AviaoCarona
    {
        private static int _ultimo = -1;
        private static readonly AccessTools.FieldRef<PlayerMovement, Rigidbody> Rig = AccessTools.FieldRefAccess<PlayerMovement, Rigidbody>("_rig");
        private static readonly AccessTools.FieldRef<PlayerCamera, Vector3> Olhar = AccessTools.FieldRefAccess<PlayerCamera, Vector3>("_rot");

        private static void Postfix(PlayerMovement __instance)
        {
            var a = Aviao.Instancia;
            if (!a || !a.ColRaiz || AviaoPiloto.Lugar >= 0) return;
            var p = Player.LocalPlayer;
            if (!p || __instance != p.Movement || !__instance.Grounded) return;
            var chao = __instance.CurGroundTransform;
            if (!chao || !chao.IsChildOf(a.ColRaiz)) return;
            if (a.ColPasso == _ultimo) return;
            _ultimo = a.ColPasso;
            float v = a.F != null ? a.F.Vel.magnitude : a.Vel;
            if (v > Aviao.VelCarrega) return;   // rapido demais: o aviao escorrega debaixo dos pes
            var rig = Rig(__instance);
            if (!rig || rig.isKinematic) return;
            var local = Quaternion.Inverse(a.ColRotAnt) * (rig.position - a.ColPosAnt);
            var novo = a.ColPosAtu + a.ColRotAtu * local;
            if ((novo - rig.position).sqrMagnitude > 4f) return;   // salto grande (teleporte do aviao): nao arrasta
            rig.MovePosition(novo);
            // gira o olhar junto com o aviao
            float giro = Mathf.DeltaAngle(Rumo(a.ColRotAnt), Rumo(a.ColRotAtu));
            if (Mathf.Abs(giro) > 1e-3f && p.Camera) Olhar(p.Camera).y += giro;
        }

        private static float Rumo(Quaternion q)
        {
            var f = q * Vector3.forward;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }
    }
}
