using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Assets;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Visual da gatling (arte do Astra, conceito C "Leque de porao"): pecas weapon_arpao_gat_* no modelo do arpao,
    /// presas aos ossos Gat* que o mod cria, e os clipes GatMount(Mag)/GatUnmount(Mag)/GatIdle/GatArm do arpao.anim.json.
    /// Comprada, a gatling fica sempre na arma: desmontada, na pose do clipe GatGuardada (os clipes base nao mexem nos
    /// Gat*); o T so desdobra e recolhe. Nada aparece nem some.
    ///  - Montar e tirar tocam o clipe; os eventos dele (gat_show/gat_hide, mag_hide/mag_show) dizem quando as pecas
    ///    da gatling e a caixa do carregador aparecem. Na troca com carregador, a caixa segue o osso GatCaixa.
    ///  - Montada, o "Idle" do jogo vira o GatIdle (a mao esquerda no pomo da manivela).
    ///  - Tambor, estrela e manivela (o carretel, osso Mag) giram por codigo com o giro, cada um no seu pivo (marcadores
    ///    gat_tambor, gat_estrela e a peca catraca); a mao esquerda (l_IK) acompanha o pomo.
    ///  - A esteira (HarpoonBelt) sai do marcador gat_boca.
    /// As pecas foram modeladas na pose montada (descanso dos ossos Gat* = identidade = montada).
    /// </summary>
    [DefaultExecutionOrder(50)] // depois do HarpoonMag, que liga e desliga as pecas do carregador a cada quadro
    internal sealed partial class HarpoonGatling
    {
        private static readonly string[] BonesUnderGun =
            { "GatTambor", "GatEstrela", "GatDescida", "GatCaixa", "GatBoca", "GatPresilha", "GatCorredica", "GatEscora", "GatIda", "GatVolta" };
        private static readonly string[] BonesUnderTambor = { "GatPa1", "GatPa2", "GatPa3", "GatPa4" };
        private static readonly string[] BoxParts = { "mag_box", "mag_gate", "mag_in_hand", "mag_round_1", "mag_round_2", "mag_round_3",
            "mag_follower_0", "mag_follower_1", "mag_follower_2", "mag_follower_3" };

        /// <summary>Graus de tambor por arpaozinho: 4 pas duplas = 8 tubos.</summary>
        private const float TubeStep = 360f / 8f;
        /// <summary>A estrela gira 4:3 do tambor (Astra); a manivela, uma volta por volta do tambor.</summary>
        private const float StarRatio = 4f / 3f, CrankRatio = 1f;

        [SerializeField] private List<Renderer> _gatParts = new List<Renderer>();
        [SerializeField] private List<SkinnedMeshRenderer> _boxParts = new List<SkinnedMeshRenderer>();
        [SerializeField] private Transform _gun, _trigger, _mag, _tambor, _estrela, _braco, _boca, _caixa, _lIK;
        [SerializeField] private Transform[] _gatBones = new Transform[0];
        [SerializeField] private Vector3 _tamborPivot, _tamborAxis, _estrelaPivot, _estrelaAxis, _magPivot, _magAxis, _bocaLocal, _bocaOut;
        [SerializeField] private AnimationClip _idleBase, _gatIdle;
        [SerializeField] private bool _visual;

        private float _angle;
        private bool _boxOnCaixa, _stowTried;
        private Vector3[] _stowP;
        private Quaternion[] _stowQ;
        private string _idleOn;
        private readonly Dictionary<Transform, (Vector3 p, Quaternion q, Vector3 wp, Quaternion wq)> _poses = new Dictionary<Transform, (Vector3, Quaternion, Vector3, Quaternion)>();
        private Transform[] _boxBones;
        private Transform[][] _boxBonesOnCaixa;

        // ------------------------------------------------------------------ montagem (no prefab)

        /// <summary>Cria os ossos Gat* (local identidade), antes dos clipes e do modelo, que resolvem ossos por nome.</summary>
        internal static void AddBones(Item it)
        {
            var baseMesh = Util.R.Get<Mesh>(typeof(Item), it, "_mesh");
            var main = it.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh == baseMesh);
            var gun = main ? main.bones.FirstOrDefault(b => b && b.name == "Gun") : null;
            var mag = main ? main.bones.FirstOrDefault(b => b && b.name == "Mag") : null;
            if (!gun || !mag) { Plugin.L.LogWarning("[gatling] ossos Gun/Mag nao achados: sem as pecas da gatling"); return; }
            Transform Bone(Transform parent, string name)
            {
                var t = parent.Find(name);
                if (t) return t;
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.localPosition = Vector3.zero;
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one;
                return t;
            }
            foreach (var n in BonesUnderGun) Bone(gun, n);
            var tambor = gun.Find("GatTambor");
            foreach (var n in BonesUnderTambor) Bone(tambor, n);
            Bone(mag, "GatBraco");
        }

        /// <summary>Liga as pecas e os pivos ao componente (depois do ApplyRigged, com os ossos e bindposes finais).</summary>
        internal static void SetupVisual(Item it, SkinnedMeshRenderer main, HtfmModel model, List<SkinnedMeshRenderer> extras)
        {
            var g = it.GetComponent<HarpoonGatling>();
            if (!g || !main) return;
            var bones = main.bones;
            var bind = main.sharedMesh.bindposes;
            Transform B(string n) => bones.FirstOrDefault(b => b && b.name == n);
            int I(string n) => System.Array.FindIndex(bones, b => b && b.name == n);
            g._gatParts = extras.Where(r => r && r.name.StartsWith(HideBaseParts.PartPrefix + "weapon_arpao_gat_")).Cast<Renderer>().ToList();
            g._boxParts = extras.Where(r => r && BoxParts.Any(n => r.name == HideBaseParts.PartPrefix + "weapon_arpao_" + n)).ToList();
            g._gun = B("Gun"); g._trigger = B("Trigger"); g._mag = B("Mag");
            g._tambor = B("GatTambor"); g._estrela = B("GatEstrela"); g._braco = B("GatBraco"); g._boca = B("GatBoca"); g._caixa = B("GatCaixa");
            g._lIK = it.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "l_IK");
            g._gatBones = bones.Where(b => b && b.name.StartsWith("Gat")).ToArray();
            if (g._gatParts.Count == 0 || !g._tambor || !g._estrela || !g._mag || !g._boca || !g._caixa)
            {
                Plugin.L.LogWarning($"[gatling] arte incompleta ({g._gatParts.Count} pecas, ossos {(g._tambor && g._estrela && g._boca ? "ok" : "faltando")}): gatling sem visual");
                return;
            }

            // pivos: marcadores e pecas no espaco da malha -> espaco local do osso (bindpose)
            Vector3 P(string bone, Vector3 mesh) => bind[I(bone)].MultiplyPoint3x4(mesh);
            Vector3 D(string bone, Vector3 mesh) => bind[I(bone)].MultiplyVector(mesh).normalized;
            var fwd = new Vector3(0f, -1f, 0f); // frente do arpao no espaco da malha (a boca fica em -y)
            if (model.TryMarker("gat_tambor", out var mt)) { g._tamborPivot = P("GatTambor", mt.Pos); g._tamborAxis = D("GatTambor", fwd); }
            if (model.TryMarker("gat_estrela", out var me)) { g._estrelaPivot = P("GatEstrela", me.Pos); g._estrelaAxis = D("GatEstrela", fwd); }
            if (model.TryMarker("gat_boca", out var mb))
            {
                g._bocaLocal = P("GatBoca", mb.Pos);
                g._bocaOut = D("GatBoca", Vector3.left); // a boca abre para o lado esquerdo (-X da malha, rotY 180 no marcador)
            }
            // eixo do carretel: centro da catraca (peca presa ao Mag), eixo X da malha (lado a lado)
            var catraca = model.Parts.Select(x => x.part).FirstOrDefault(p => p.name == "weapon_arpao_gat_catraca");
            if (catraca != null && catraca.v != null && catraca.v.Length >= 3)
            {
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                for (int i = 0; i + 2 < catraca.v.Length; i += 3)
                {
                    var v = new Vector3(catraca.v[i], catraca.v[i + 1], catraca.v[i + 2]);
                    min = Vector3.Min(min, v); max = Vector3.Max(max, v);
                }
                g._magPivot = P("Mag", (min + max) * 0.5f);
                g._magAxis = D("Mag", Vector3.right);
            }
            var an = it.GetComponentInChildren<Animation>(true);
            g._idleBase = an ? an.GetClip("Idle") : null;
            g._gatIdle = an ? an.GetClip("GatIdle") : null;
            foreach (var r in g._gatParts) r.forceRenderingOff = true;
            g._visual = g._gatIdle;
            Plugin.L.LogInfo($"[gatling] visual: {g._gatParts.Count} pecas, {g._gatBones.Length} ossos, caixa {g._boxParts.Count} pecas, l_IK {(g._lIK ? "ok" : "AUSENTE")}, clipes {(g._visual ? "ok" : "AUSENTES")}");
        }

        // ------------------------------------------------------------------ clipes

        private static readonly string[] Transitions = { "GatMount", "GatMountMag", "GatUnmount", "GatUnmountMag" };

        private string PlayingTransition(Animation an)
        {
            if (!an) return null;
            foreach (var n in Transitions) if (an.IsPlaying(n)) return n;
            return null;
        }

        internal bool HasVisual => _visual;
        internal bool GatShown => _gatParts.Any(r => r && !r.forceRenderingOff);
        internal bool BoxShown => _boxParts.Any(r => r && !r.forceRenderingOff);
        internal Transform TamborBone => _tambor;
        internal bool BoxOnCaixa => _boxOnCaixa;

        /// <summary>Ossos Gat* (menos o GatCaixa) na pose GatGuardada, e ela nao e o descanso.</summary>
        internal bool Stowed
        {
            get
            {
                if (_stowP == null) return false;
                bool off = false;
                for (int i = 0; i < _gatBones.Length; i++)
                {
                    var b = _gatBones[i];
                    if (!b || b == _caixa) continue;
                    if ((b.localPosition - _stowP[i]).sqrMagnitude > 1e-8f || Quaternion.Angle(b.localRotation, _stowQ[i]) > 0.05f) return false;
                    off |= _stowP[i] != Vector3.zero || _stowQ[i] != Quaternion.identity;
                }
                return off;
            }
        }
        internal Transform HandIK => _lIK;

        /// <summary>Tocando algum clipe da gatling (montar, tirar ou engatar).</summary>
        internal static bool PlayingGat(Item it)
        {
            var g = Of(it);
            var an = g ? Anim(g._weapon) : null;
            return an && (g.PlayingTransition(an) != null || an.IsPlaying("GatArm"));
        }

        /// <summary>Montada ou no meio da troca (o carregador deixa a gatling cuidar do ferrolho e da caixa).</summary>
        internal static bool IsActive(Item it)
        {
            var g = Of(it);
            return g && (g._mounted || g.Busy);
        }

        /// <summary>Montada: o Idle do jogo toca o GatIdle (mao no pomo); desmontada, o Idle de sempre.</summary>
        private void SetIdle(Animation an, bool gat)
        {
            var want = gat ? _gatIdle : _idleBase;
            if (!an || !want || _idleOn == want.name) return;
            if (an["Idle"]) an.RemoveClip("Idle");
            an.AddClip(want, "Idle");
            an["Idle"].wrapMode = gat ? WrapMode.Loop : want.wrapMode;
            _idleOn = want.name;
        }

        private void ResetGatBones()
        {
            foreach (var b in _gatBones)
            {
                if (!b) continue;
                b.localPosition = Vector3.zero;
                b.localRotation = Quaternion.identity;
            }
            _poses.Clear();
        }

        /// <summary>Pose guardada dos ossos Gat*, amostrada uma vez do clipe GatGuardada. Falso sem o clipe.</summary>
        private bool EnsureStow(Animation an)
        {
            if (_stowTried) return _stowP != null;
            _stowTried = true;
            var clip = an ? an.GetClip("GatGuardada") : null;
            if (!clip) { Plugin.L.LogWarning("[gatling] sem o clipe GatGuardada: a gatling so aparece montada"); return false; }
            var keepP = _gatBones.Select(b => b ? b.localPosition : Vector3.zero).ToArray();
            var keepQ = _gatBones.Select(b => b ? b.localRotation : Quaternion.identity).ToArray();
            clip.SampleAnimation(an.gameObject, 0f);
            _stowP = _gatBones.Select(b => b ? b.localPosition : Vector3.zero).ToArray();
            _stowQ = _gatBones.Select(b => b ? b.localRotation : Quaternion.identity).ToArray();
            for (int i = 0; i < _gatBones.Length; i++)
                if (_gatBones[i]) { _gatBones[i].localPosition = keepP[i]; _gatBones[i].localRotation = keepQ[i]; }
            return true;
        }

        private void ApplyStow()
        {
            for (int i = 0; i < _gatBones.Length; i++)
            {
                var b = _gatBones[i];
                if (!b) continue;
                bool caixa = b == _caixa; // a caixa so vai pelo GatCaixa montada ou na troca
                b.localPosition = caixa ? Vector3.zero : _stowP[i];
                b.localRotation = caixa ? Quaternion.identity : _stowQ[i];
            }
            _poses.Clear();
        }

        /// <summary>Montada ou na troca com carregador, a caixa (pesada no Gun/Trigger) segue o osso GatCaixa.</summary>
        private void SetBoxOnCaixa(bool on)
        {
            if (on == _boxOnCaixa || _boxParts.Count == 0) return;
            _boxOnCaixa = on;
            if (_boxBonesOnCaixa == null)
            {
                _boxBones = _boxParts[0].bones;
                _boxBonesOnCaixa = _boxParts.Select(r => r.bones.Select(b => b == _gun || b == _trigger ? _caixa : b).ToArray()).ToArray();
            }
            for (int i = 0; i < _boxParts.Count; i++)
                if (_boxParts[i]) _boxParts[i].bones = on ? _boxBonesOnCaixa[i] : _boxBones;
        }

        // ------------------------------------------------------------------ por quadro (depois da animacao)

        private void LateUpdate()
        {
            if (!_visual || !_weapon) return;
            var an = Anim(_weapon);
            var clip = PlayingTransition(an);

            bool owned = HarpoonWorkshop.HasGatling(_item);
            bool stow = owned && EnsureStow(an);
            bool show = owned && (stow || _mounted || clip != null);
            foreach (var r in _gatParts) if (r) r.forceRenderingOff = !show;
            SetBoxOnCaixa(owned && HarpoonWorkshop.HasMag(_item) && (_mounted || clip == "GatMountMag" || clip == "GatUnmountMag"));

            if (clip == null)
            {
                SetIdle(an, _mounted);
                if (!_mounted)
                {
                    if (stow) ApplyStow();
                    else if (_poses.Count > 0 || _tambor.localPosition != Vector3.zero) ResetGatBones();
                    return;
                }
                if (an && !an.isPlaying) an.Play("Idle"); // assenta a pose montada depois da troca ou de outro clipe
            }
            if (!_mounted) return;

            // giro: tambor, estrela e manivela, cada um no seu pivo, por cima da pose do clipe
            float rate = Mathf.Lerp(0f, MaxRate, _spin);
            _angle = Mathf.Repeat(_angle + rate * TubeStep * Time.deltaTime, 360f * 3f);
            Vector3 handOff = Vector3.zero;
            Quaternion handRot = Quaternion.identity;
            bool hand = _lIK && _braco;
            if (hand)
            {
                var (hp, hq) = Base(_lIK);
                var mb = Base(_mag);
                _mag.localPosition = mb.p; _mag.localRotation = mb.q; // manivela na pose do clipe para medir a mao
                var parent = _lIK.parent;
                var hw = parent ? parent.TransformPoint(hp) : hp;
                var hr = parent ? parent.rotation * hq : hq;
                handOff = _braco.InverseTransformPoint(hw);
                handRot = Quaternion.Inverse(_braco.rotation) * hr;
            }
            Turn(_tambor, _tamborPivot, _tamborAxis, _angle);
            Turn(_estrela, _estrelaPivot, _estrelaAxis, -_angle * StarRatio);
            Turn(_mag, _magPivot, _magAxis, _angle * CrankRatio);
            if (hand)
            {
                _lIK.position = _braco.TransformPoint(handOff);
                _lIK.rotation = _braco.rotation * handRot;
                Wrote(_lIK);
            }
        }

        /// <summary>Pose do osso dada pela animacao. Se ninguem escreveu desde o ultimo quadro, a guardada.</summary>
        private (Vector3 p, Quaternion q) Base(Transform t)
        {
            if (_poses.TryGetValue(t, out var s) && t.localPosition == s.wp && t.localRotation == s.wq) return (s.p, s.q);
            _poses[t] = (t.localPosition, t.localRotation, t.localPosition, t.localRotation);
            return (t.localPosition, t.localRotation);
        }

        private void Wrote(Transform t)
        {
            if (_poses.TryGetValue(t, out var s)) _poses[t] = (s.p, s.q, t.localPosition, t.localRotation);
        }

        /// <summary>Gira o osso 'deg' graus no eixo 'axis' pelo ponto 'pivot' (espaco local do osso), sobre a pose do clipe.</summary>
        private void Turn(Transform t, Vector3 pivot, Vector3 axis, float deg)
        {
            if (!t || axis == Vector3.zero) return;
            var (p, q) = Base(t);
            var r = Quaternion.AngleAxis(deg, axis);
            t.localRotation = q * r;
            t.localPosition = p + q * (pivot - r * pivot);
            Wrote(t);
        }

        /// <summary>Onde a esteira entra (mundo) e para onde ela sai da boca. Falso sem a arte.</summary>
        internal bool Feed(out Vector3 pos, out Vector3 outDir)
        {
            pos = outDir = Vector3.zero;
            if (!_visual || !_boca) return false;
            pos = _boca.TransformPoint(_bocaLocal);
            outDir = _boca.TransformDirection(_bocaOut).normalized;
            return true;
        }

        /// <summary>Engate de esteira: a mao recebe a presilha (clipe GatArm), em todo cliente.</summary>
        private void PlayArm()
        {
            var an = Anim(_weapon);
            if (_visual && an && an.GetClip("GatArm") && PlayingTransition(an) == null) { an.Stop(); an.Play("GatArm"); PlaySounds("GatArm"); }
        }
    }
}
