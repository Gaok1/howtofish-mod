using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Alca de mira propria do Arpao (1.2.0). O jogo nao tem reticula na tela: quem mira e a alca da arma. A sniper base
    /// tem a dela, mas o arpao usa outra pose, e a alca da sniper ficava torta e fora do centro ("perdidao").
    ///
    /// - No prefab: le a malha do arpao, acha o topo do cano e encaixa ali a alca traseira (anel) e a dianteira (tunel com
    ///   conta). As duas origens ficam na mesma reta, paralela ao cano (assets/models/sight_arpao_*.htfm).
    /// - Ao mirar (dono local): gira o osso Gun ate essa reta ficar paralela a camera e ajusta o deslocamento de mira
    ///   (Sight._adsPos) ate o anel cair no centro da tela. O AimConverge roda depois e manda o tiro para o centro: o que a
    ///   alca mostra e onde o arpao vai. Com o red dot comprado vale o mesmo, centrando a lente.
    /// - Laser comprado: aponta para o centro da tela e alcanca 80 m (o do jogo e 5 m), entao o ponto vermelho mostra
    ///   onde o tiro bate ate atirando do quadril.
    /// A luneta usa a tela de luneta do jogo, que ja atira do centro da camera.
    /// </summary>
    [DefaultExecutionOrder(-50)] // antes do AimConverge e do LaserSight (LateUpdate)
    internal sealed class HarpoonSight : MonoBehaviour
    {
        [SerializeField] private Transform _gun, _rear, _front;
        [SerializeField] private Vector3 _fwdL, _upL;

        private Weapon _w;
        private Attachments _a;
        private List<Sight> _sights;
        private Transform _laserLine;
        private bool _laserLong;

        private static readonly AccessTools.FieldRef<Weapon, float> AimPercent = AccessTools.FieldRefAccess<Weapon, float>("_aimPercent");
        private static readonly AccessTools.FieldRef<Sight, Vector3> AdsPos = AccessTools.FieldRefAccess<Sight, Vector3>("_adsPos");

        /// <summary>Monta a alca no prefab do arpao (uma vez, no registro). Os clones herdam tudo.</summary>
        public static void Setup(Item it, SkinnedMeshRenderer main, Mesh mesh)
        {
            var att = it.GetComponentInChildren<Attachments>(true);
            var fp = att ? att.FirePoint : null;
            var bones = main.bones;
            int gi = Array.FindIndex(bones, b => b && b.name == "Gun");
            if (!fp || gi < 0) { Plugin.L.LogWarning("[mira] arpao sem FirePoint/Gun: alca nao montada"); return; }
            var gun = bones[gi];
            if (!Htfm.Exists("sight_arpao_tras") || !Htfm.Exists("sight_arpao_frente")) { Plugin.L.LogWarning("[mira] modelos sight_arpao_* ausentes"); return; }

            var fpL = gun.InverseTransformPoint(fp.position);
            var fpFwd = gun.InverseTransformDirection(fp.forward).normalized;
            var fpUp = gun.InverseTransformDirection(fp.up).normalized;

            // malha no espaco do osso Gun
            var verts = mesh.vertices;
            var bw = mesh.boneWeights;
            var bps = mesh.bindposes;
            var raw = new List<Vector3>(verts.Length);
            var c = Vector3.zero;
            for (int i = 0; i < verts.Length; i++)
            {
                int b = bw[i].boneIndex0;
                if (b < 0 || b >= bones.Length || !bones[b] || b >= bps.Length) continue;
                var q = gun.InverseTransformPoint(bones[b].TransformPoint(bps[b].MultiplyPoint3x4(verts[i])));
                raw.Add(q); c += q;
            }
            if (raw.Count == 0) { Plugin.L.LogWarning("[mira] malha do arpao vazia"); return; }
            c /= raw.Count;
            // eixo do cano = direcao mais comprida da malha (componente principal), apontando para a boca (FirePoint)
            var fwdL = Principal(raw, c);
            if (Vector3.Dot(fpL - c, fwdL) < 0f) fwdL = -fwdL;
            // "cima": o do FirePoint, tirado o que for ao longo do cano
            var upL = fpUp - Vector3.Dot(fpUp, fwdL) * fwdL;
            if (upL.sqrMagnitude < 0.01f) upL = Vector3.Cross(fwdL, Vector3.right);
            upL.Normalize();
            var sideL = Vector3.Cross(upL, fwdL);
            Plugin.L.LogInfo($"[mira] arpao: eixo da malha {fwdL} (FirePoint {fpFwd}, {Vector3.Angle(fwdL, fpFwd):0.0} graus de diferenca), cima {upL}");

            // medido a partir da boca do cano (u = ao longo, h = altura, l = lado)
            var pts = new List<Vector3>(raw.Count);
            float umin = float.MaxValue, umax = float.MinValue;
            foreach (var p0 in raw)
            {
                var q = p0 - fpL;
                var r = new Vector3(Vector3.Dot(q, fwdL), Vector3.Dot(q, upL), Vector3.Dot(q, sideL));
                pts.Add(r);
                umin = Mathf.Min(umin, r.x); umax = Mathf.Max(umax, r.x);
            }
            float len = umax - umin;
            if (pts.Count == 0 || len <= 1e-4f) { Plugin.L.LogWarning("[mira] malha do arpao vazia"); return; }
            float Top(float u0, float u1)
            {
                float t = float.MinValue;
                foreach (var r in pts)
                    if (r.x >= u0 && r.x <= u1 && Mathf.Abs(r.z) < 0.06f * len) t = Mathf.Max(t, r.y);
                return t;
            }
            float uF = -0.09f * len, uR = -0.5f * len;
            float topF = Top(uF - 0.04f * len, uF + 0.04f * len);
            float topR = Top(uR - 0.06f * len, uR + 0.06f * len);
            float topMid = Top(uR, uF);
            // anel traseiro: raio 0,015 do comprimento; as pernas descem 0,07: a linha passa logo acima de tudo no meio
            float hl = Mathf.Max(topF, Mathf.Max(topR, topMid)) + 0.022f * len;
            if (float.IsInfinity(hl) || hl < -len) hl = 0.05f * len;

            int layer = main.gameObject.layer;
            var rot = Quaternion.LookRotation(fwdL, upL);
            Transform Put(string file, float u, string name)
            {
                var go = Htfm.Spawn(Htfm.Load(file), gun, layer);
                go.name = name;
                go.transform.localPosition = fpL + fwdL * u + upL * hl;
                go.transform.localRotation = rot;
                go.transform.localScale = Vector3.one * len;
                return go.transform;
            }
            var hs = it.gameObject.AddComponent<HarpoonSight>();
            hs._gun = gun; hs._fwdL = fwdL; hs._upL = upL;
            hs._rear = Put("sight_arpao_tras", uR, "ArqMiraTras");
            hs._front = Put("sight_arpao_frente", uF, "ArqMiraFrente");
            // o jogo liga/desliga os renderers do item pela lista (inventario, mao de outro jogador): a alca entra nela
            var list = R.Get<List<Renderer>>(typeof(Item), it, "_renderers");
            if (list != null)
                foreach (var t in new[] { hs._rear, hs._front })
                    list.AddRange(t.GetComponentsInChildren<Renderer>(true));
            Plugin.L.LogInfo($"[mira] arpao: cano {len:0.###} (osso), topo frente {topF:0.###}, tras {topR:0.###}, meio {topMid:0.###}, linha {hl:0.###}; alca montada");
        }

        /// <summary>Direcao de maior espalhamento dos pontos (iteracao de potencia na covariancia).</summary>
        private static Vector3 Principal(List<Vector3> pts, Vector3 c)
        {
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pts)
            {
                var d = p - c;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            var v = new Vector3(1f, 0.7f, 0.3f).normalized;
            for (int i = 0; i < 64; i++)
            {
                var n = new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
                if (n.sqrMagnitude < 1e-12f) break;
                v = n.normalized;
            }
            return v;
        }

        private void Awake()
        {
            _w = GetComponent<Weapon>();
            _a = _w ? _w.Attachments : GetComponentInChildren<Attachments>(true);
            _sights = _a ? R.Get<List<Sight>>(typeof(Attachments), _a, "_sights") : null;
            var ls = _a ? R.Get<LaserSight>(typeof(Attachments), _a, "_laserSight") : null;
            if (ls)
            {
                var line = R.Get<LineRenderer>(typeof(LaserSight), ls, "_line");
                _laserLine = line ? line.transform : null;
                R.Set(typeof(LaserSight), ls, "_laserLength", 80f);
                _laserLong = true;
            }
        }

        private void LateUpdate()
        {
            if (!_w || !_a || !_gun) return;
            bool iron = _a.Sight == 0;
            if (_rear && _rear.gameObject.activeSelf != iron) _rear.gameObject.SetActive(iron);
            if (_front && _front.gameObject.activeSelf != iron) _front.gameObject.SetActive(iron);
            if (!_w.Holder || _w.IsInInventory || !_w.Holder.Owner.IsLocalClient || !_w.Holder.Camera) return;
            var cam = _w.Holder.Camera.CamTransform;
            if (!cam) return;

            if (_laserLong && _laserLine && _a.LaserSight)
            {
                var from = cam.position + cam.forward * 0.6f;
                var aimPt = Physics.Raycast(from, cam.forward, out var h, 120f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore)
                    ? h.point : cam.position + cam.forward * 120f;
                var d = aimPt - _laserLine.position;
                if (d.sqrMagnitude > 0.25f) _laserLine.rotation = Quaternion.LookRotation(d, cam.up);
            }

            float aim = AimPercent(_w);
            if (aim <= 0.001f || _a.UseSniperUi) return;

            // 1) linha de visada paralela a camera. Alca propria: o eixo do cano (as duas pecas estao nele). Red dot: o eixo
            //    da propria mira (o ponto e desenhado em transform.up * 5 m), que difere ~3 graus do cano do arpao.
            var axis = _gun.TransformDirection(_fwdL);
            if (!iron && _sights != null && _a.Sight < _sights.Count && _sights[_a.Sight] is RedDotSight rd) axis = rd.transform.up;
            var turn0 = Quaternion.FromToRotation(axis, cam.forward);
            var upNow = turn0 * _gun.TransformDirection(_upL);
            var roll = Quaternion.FromToRotation(Vector3.ProjectOnPlane(upNow, cam.forward), Vector3.ProjectOnPlane(cam.up, cam.forward));
            _gun.rotation = Quaternion.Slerp(Quaternion.identity, roll * turn0, aim) * _gun.rotation;

            // 2) deslocamento de mira FIXO por mira (AdsFix, medido no jogo), como nas armas do jogo. A correcao automatica
            // so existe no modo de teste (qa_mira_cal), para medir esses valores: no jogo ela ia atras do balanco da
            // caminhada e empurrava a arma para o lado (relato do usuario na 1.2.0).
            if (!Calibrating || !Plugin.DevMode.Value) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float speed = (cam.position - _lastCamPos).magnitude / dt;
            float turn = Vector3.Angle(cam.forward, _lastCamFwd) / dt;
            _lastCamPos = cam.position; _lastCamFwd = cam.forward;
            _still = speed < 0.25f && turn < 25f ? _still + dt : 0f;
            if (aim < 0.97f || _still < 0.25f || _sights == null || _a.Sight >= _sights.Count) return;
            var s = _sights[_a.Sight];
            if (!s) return;
            Vector3 markPos;
            if (iron) { if (!_rear) return; markPos = _rear.position; }
            else
            {
                // red dot: o centro da lente (caixa do modelo), nao o pivo da mira, que fica la embaixo no trilho
                var r = s.GetComponentInChildren<MeshRenderer>();
                markPos = r ? r.bounds.center : s.transform.position;
            }
            var e = cam.InverseTransformPoint(markPos);
            if (e.z <= 0.02f) return;
            // red dot: a caixa inclui a base no trilho; ela fica abaixo do centro na sniper do jogo (RedDotBox, medido),
            // e a janela da lente e que fica no centro
            if (!iron) { e.x -= RedDotBox.x * e.z; e.y -= RedDotBox.y * e.z; }
            if (Mathf.Abs(e.x) < 0.0005f && Mathf.Abs(e.y) < 0.0005f) return;
            // o _adsPos soma no localPosition do _toolSwayTarget: o erro (no mundo, de lado/para cima) vai para o espaco
            // do pai dele, que e onde esse deslocamento vale
            var target = _w.Holder.ToolMovement ? R.Get<Transform>(typeof(PlayerToolMovement), _w.Holder.ToolMovement, "_toolSwayTarget") : null;
            if (!target || !target.parent) return;
            var errW = cam.TransformVector(new Vector3(e.x, e.y, 0f));
            // ganho baixo: a arma segue o alvo com uma mola (atraso); ganho alto passa do ponto e oscila
            var fix = target.parent.InverseTransformVector(-errW) * 0.04f;
            if (!_ads0.TryGetValue(s, out var ads0)) _ads0[s] = ads0 = AdsPos(s);
            var ads = AdsPos(s) + fix;
            var off = ads - ads0;
            if (off.magnitude > 0.5f) ads = ads0 + off.normalized * 0.5f; // nunca tira o arpao da tela
            AdsPos(s) = ads;
        }

        private readonly Dictionary<Sight, Vector3> _ads0 = new Dictionary<Sight, Vector3>();
        private Vector3 _lastCamPos, _lastCamFwd = Vector3.forward;
        private float _still;

        /// <summary>Modo de teste: liga a calibracao automatica (so com DevMode).</summary>
        internal static bool Calibrating;

        /// <summary>Onde o centro da caixa do red dot fica na tela com a SNIPER mirando (x/z, y/z no espaco da camera).</summary>
        internal static Vector2 RedDotBox = Vector2.zero;

        /// <summary>Somado ao _adsPos da sniper em cada mira do arpao: 0 = alca propria, 1 = red dot. Medido com qa_mira_cal.</summary>
        internal static readonly Vector3[] AdsFix = { new Vector3(0.0214f, 0.0273f, 0.0003f), new Vector3(0.0201f, 0.0330f, -0.0001f) }; // qa_mira_cal, 1.2.1 (red dot: eixo dele, janela da lente no centro como na sniper)

        private void ApplyFixedAds()
        {
            if (_sights == null) return;
            for (int i = 0; i < AdsFix.Length && i < _sights.Count; i++)
            {
                var s = _sights[i];
                if (!s) continue;
                if (!_ads0.TryGetValue(s, out var a0)) _ads0[s] = a0 = AdsPos(s);
                AdsPos(s) = a0 + AdsFix[i];
            }
        }

        /// <summary>Quanto a calibracao moveu cada mira (para gravar em AdsFix).</summary>
        internal string CalibrationReport()
        {
            var parts = new List<string>();
            for (int i = 0; i < 2 && _sights != null && i < _sights.Count; i++)
                if (_sights[i] && _ads0.TryGetValue(_sights[i], out var a0))
                {
                    var d = AdsPos(_sights[i]) - a0;
                    parts.Add($"mira {i}: new Vector3({F4(d.x)}f, {F4(d.y)}f, {F4(d.z)}f)");
                }
            if (_sights != null && _sights.Count > 1 && _sights[1] is RedDotSight rdx && _gun)
            {
                var ax = _gun.TransformDirection(_fwdL);
                var t = rdx.transform;
                parts.Add($"red dot: up {Vector3.Angle(t.up, ax):0.0}, forward {Vector3.Angle(t.forward, ax):0.0}, right {Vector3.Angle(t.right, ax):0.0} graus do cano");
            }
            return string.Join(" | ", parts);
        }

        private static string F4(float v) => v.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);

        private void Start()
        {
            ApplyFixedAds();
        }

        /// <summary>Erro atual (no espaco da camera) entre a marca da mira e o centro da tela; para o teste.</summary>
        internal Vector2 CenterError()
        {
            if (!_w || !_w.Holder || !_w.Holder.Camera) return Vector2.zero;
            var cam = _w.Holder.Camera.CamTransform;
            var s = _sights != null && _a.Sight < _sights.Count ? _sights[_a.Sight] : null;
            var rr = s ? s.GetComponentInChildren<MeshRenderer>() : null;
            Vector3? mp = _a.Sight == 0 ? (_rear ? _rear.position : (Vector3?)null) : rr ? rr.bounds.center : (Vector3?)null;
            if (mp == null) return Vector2.zero;
            var e = cam.InverseTransformPoint(mp.Value);
            // alca: a conta da frente; red dot: o ponto vermelho (desenhado em transform.up * _zeroDistance)
            var dotW = s is RedDotSight rds ? rds.transform.position + rds.transform.up * R.Get<float>(typeof(RedDotSight), rds, "_zeroDistance") : mp.Value;
            var f = cam.InverseTransformPoint(_front && _a.Sight == 0 ? _front.position : dotW);
            return new Vector2(Mathf.Atan2(Mathf.Abs(e.x) + Mathf.Abs(e.y), Mathf.Max(0.01f, e.z)) * Mathf.Rad2Deg,
                               Mathf.Atan2(Mathf.Abs(f.x) + Mathf.Abs(f.y), Mathf.Max(0.01f, f.z)) * Mathf.Rad2Deg);
        }
    }
}
