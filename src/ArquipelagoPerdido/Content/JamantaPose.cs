using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Poses da Jamanta (assets/anims/boss_204.anim.json, modo "hinge"; docs/boss_fights.md 8.3).
    /// So o servidor posa: as asas sao Rigidbodies com HingeJoint (Fish._joints) e o corpo e fisico; o RigidbodySync do
    /// jogo leva corpo e juntas para os clientes. Cada clipe tem, no tempo:
    ///  - hinge: angulo-alvo da mola de cada asa (graus, + = asa para cima), como BowheadWhale.ResetHingeRigidbody;
    ///  - root: [pitch, roll, yawRate] do corpo em relacao a direcao de viagem (pitch + = nariz para cima).
    /// O sinal de cada junta sai da geometria (eixo da junta x braco da asa contra o "para cima" do corpo).
    /// Jamanta (1.1.5): fora dos clipes as asas batem sem parar (Drive, chamado pelo cerebro a cada tick), com
    /// frequencia e amplitude pela velocidade; o alvo da mola anda no maximo 720 graus/s para nao estalar na troca.
    /// </summary>
    internal sealed class JamantaPose : MonoBehaviour
    {
        private sealed class Clip
        {
            public string Name;
            public float Length;
            public bool Loop;
            public Dictionary<string, List<Vector2>> Hinge = new Dictionary<string, List<Vector2>>();
            public List<(float t, float pitch, float roll, float yaw)> Root = new List<(float, float, float, float)>();
        }

        // um conjunto de clipes por chefe: boss_204.anim.json (Jamanta), boss_225.anim.json (Megalodon)
        private static readonly Dictionary<int, Dictionary<string, Clip>> All = new Dictionary<int, Dictionary<string, Clip>>();

        private Dictionary<string, Clip> Clips => ClipsFor(_id);

        private static Dictionary<string, Clip> ClipsFor(int id)
        {
            {
                if (All.TryGetValue(id, out var _clips)) return _clips;
                _clips = new Dictionary<string, Clip>();
                All[id] = _clips;
                try
                {
                    var f = Path.Combine(Plugin.Dir, "anims", $"boss_{id}.anim.json");
                    var j = JObject.Parse(File.ReadAllText(f));
                    foreach (var kv in (JObject)j["clips"])
                    {
                        var jc = (JObject)kv.Value;
                        var c = new Clip { Name = kv.Key, Length = (float)jc["length"], Loop = jc.Value<bool?>("loop") ?? false };
                        if (jc["hinge"] is JObject h)
                            foreach (var hk in h)
                                c.Hinge[hk.Key] = ((JArray)hk.Value).Select(k => new Vector2((float)k[0], (float)k[1])).ToList();
                        if (jc["root"] is JArray r)
                            foreach (var k in r) c.Root.Add(((float)k[0], (float)k[1], (float)k[2], (float)k[3]));
                        _clips[c.Name] = c;
                    }
                    Plugin.L.LogInfo($"[pose {id}] {_clips.Count} poses: {string.Join(", ", _clips.Keys)}");
                }
                catch (Exception e) { Plugin.L.LogWarning($"[pose] boss_{id}.anim.json: " + e.Message); }
                return _clips;
            }
        }

        private Creature _boss;
        private Rigidbody _rig;
        private int _id = 204;
        private readonly List<(HingeJoint j, string bone, float sign, bool limits)> _joints = new List<(HingeJoint, string, float, bool)>();
        private Clip _cur;
        private float _t, _rate = 1f;
        private bool _springsOn;

        // batida procedural (asas da Jamanta ou cauda do Megalodon): alvo = bias + amp*sen(fase) +- bank
        private float _hz, _amp, _bias, _bank, _phase, _drivenUntil;
        private const float MaxWingSpeed = 720f; // graus/s do alvo da mola

        public string Current => _cur?.Name;
        public int JointCount => _joints.Count;
        public static int Played;
        /// <summary>Batidas de asa completas desde o comeco da luta (teste).</summary>
        public static int Flaps;

        /// <summary>Seno da fase da batida (-1..1): o cerebro ondula o corpo com isto.</summary>
        public float Bob => Mathf.Sin(_phase);

        // Entre passos da física, a malha segue a mesma onda que move a junta.
        public float SwimPhase => _phase + Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime) * _hz * Mathf.PI * 2f;

        private void Awake()
        {
            var c = GetComponent<Creature>();
            if (c) _id = c.ID;
        }

        private void Start()
        {
            _boss = GetComponent<Creature>();
            _rig = _boss.Rig;
            var fish = _boss as Fish;
            var list = fish != null ? fish._joints : null;
            if (list == null) return;
            var up = _rig ? _rig.transform.up : transform.up;
            foreach (var j in list)
            {
                if (!j) continue;
                string n = j.gameObject.name.ToLowerInvariant();
                string bone = n.Contains("wing_r") || n.EndsWith("_r") || n.Contains("right") ? "wing_r"
                            : n.Contains("wing_l") || n.EndsWith("_l") || n.Contains("left") ? "wing_l" : null;
                if (_id != 204) bone = j.gameObject.name; // Megalodon: a junta da cauda leva o nome do osso (Bone.001)
                if (bone == null)
                {
                    // sem nome claro: o lado sai da posicao em relacao ao corpo
                    var side = Vector3.Dot(j.transform.position - (_rig ? _rig.worldCenterOfMass : transform.position), _rig ? _rig.transform.right : transform.right);
                    bone = side >= 0f ? "wing_r" : "wing_l";
                }
                var axisW = j.transform.TransformDirection(j.axis);
                var anchorW = j.transform.TransformPoint(j.anchor);
                var jr = j.GetComponent<Rigidbody>();
                var arm = (jr ? jr.worldCenterOfMass : j.transform.position) - anchorW;
                if (arm.sqrMagnitude < 1e-6f) arm = j.transform.position - (_rig ? _rig.worldCenterOfMass : transform.position);
                float s = Mathf.Sign(Vector3.Dot(Vector3.Cross(axisW, arm), up));
                if (s == 0f) s = 1f;
                _joints.Add((j, bone, s, j.useLimits));
                Plugin.L.LogInfo($"[pose {_id}] junta {j.gameObject.name} -> {bone}, sinal {s:+0;-0}, limites {(j.useLimits ? $"{j.limits.min:0}..{j.limits.max:0}" : "nao")}");
            }
        }

        public void Play(string name, float duration = 0f)
        {
            if (!Clips.TryGetValue(name, out var c)) return;
            _cur = c;
            _t = 0f;
            _rate = duration > 0f ? c.Length / duration : 1f;
            Played++;
        }

        public void Stop()
        {
            _cur = null;
            if (Time.time >= _drivenUntil) Springs(false);
        }

        /// <summary>
        /// Jamanta: batida de asas fora dos clipes. hz = batidas por segundo, amp = meia amplitude (graus), bias = angulo
        /// medio (+ = asas para cima), bank = diferenca entre as asas na curva (+ = direita sobe). Vale por 0,2 s.
        /// </summary>
        public void Drive(float hz, float amp, float bias, float bank)
        {
            _hz = hz; _amp = amp; _bias = bias; _bank = bank;
            _drivenUntil = Time.time + 0.2f;
        }

        private void Springs(bool on)
        {
            if (_springsOn == on) return;
            _springsOn = on;
            foreach (var (j, _, _, limits) in _joints)
            {
                if (!j) continue;
                j.useSpring = on;
                if (_id == 225)
                {
                    // A mola não deve deixar a cauda dobrar sobre o tronco em colisões.
                    var range = j.limits;
                    range.min = -42f;
                    range.max = 42f;
                    j.limits = range;
                    j.useLimits = true;
                }
                else j.useLimits = on ? false : limits;
                if (on)
                {
                    j.useMotor = false;
                    var sp = j.spring;
                    sp.spring = 4000f * Mathf.Max(1f, _rig ? _rig.mass / 50f : 1f);
                    sp.damper = 120f * Mathf.Max(1f, _rig ? _rig.mass / 50f : 1f);
                    j.spring = sp;
                }
            }
        }

        private static float Sample(List<Vector2> keys, float t)
        {
            if (keys == null || keys.Count == 0) return 0f;
            if (t <= keys[0].x) return keys[0].y;
            for (int i = 1; i < keys.Count; i++)
                if (t <= keys[i].x)
                {
                    var a = keys[i - 1]; var b = keys[i];
                    return Mathf.Lerp(a.y, b.y, (t - a.x) / Mathf.Max(1e-4f, b.x - a.x));
                }
            return keys[keys.Count - 1].y;
        }

        private (float pitch, float roll, float yaw) SampleRoot(float t)
        {
            var r = _cur.Root;
            if (r.Count == 0) return (0f, 0f, 0f);
            if (t <= r[0].t) return (r[0].pitch, r[0].roll, r[0].yaw);
            for (int i = 1; i < r.Count; i++)
                if (t <= r[i].t)
                {
                    var a = r[i - 1]; var b = r[i];
                    float k = (t - a.t) / Mathf.Max(1e-4f, b.t - a.t);
                    return (Mathf.Lerp(a.pitch, b.pitch, k), Mathf.Lerp(a.roll, b.roll, k), Mathf.Lerp(a.yaw, b.yaw, k));
                }
            var l = r[r.Count - 1];
            return (l.pitch, l.roll, l.yaw);
        }

        private void FixedUpdate()
        {
            if (!_boss || _boss.IsDead) { _drivenUntil = 0f; Stop(); return; }
            float dt = Time.fixedDeltaTime;
            bool driven = Time.time < _drivenUntil;
            if (driven)
            {
                _phase += dt * _hz * Mathf.PI * 2f;
                if (_phase > Mathf.PI * 2f) { _phase -= Mathf.PI * 2f; Flaps++; }
            }
            if (_cur != null)
            {
                _t += dt * _rate;
                if (_t > _cur.Length)
                {
                    if (_cur.Loop) _t %= _cur.Length;
                    else { _cur = null; if (!driven) { Springs(false); return; } }
                }
            }
            if (_cur == null && !driven) { Springs(false); return; }
            Springs(true);
            float flap = _amp * Mathf.Sin(_phase);
            foreach (var (j, bone, sign, _) in _joints)
            {
                if (!j) continue;
                float target;
                if (_id == 225 && driven)
                {
                    target = _bias + flap;
                    if (_cur != null && _cur.Hinge.TryGetValue(bone, out var accent))
                        target = Mathf.Lerp(target, Sample(accent, _t), .32f);
                }
                else if (_cur != null)
                {
                    if (!_cur.Hinge.TryGetValue(bone, out var keys)) continue;
                    target = Sample(keys, _t);
                }
                else target = _bias + flap + (bone == "wing_r" ? _bank : -_bank);
                target *= sign;
                var sp = j.spring;
                float speed = _id == 225 ? 315f : MaxWingSpeed;
                sp.targetPosition = Mathf.MoveTowards(sp.targetPosition, target, dt * speed);
                j.spring = sp;
            }
        }

        /// <summary>Atitude do clipe agora (pitch, roll, yawRate); zeros sem clipe. O cerebro do Megalodon orienta o corpo com isto.</summary>
        public (float pitch, float roll, float yaw) RootNow => _cur != null && _cur.Root.Count > 0 ? SampleRoot(_t) : (0f, 0f, 0f);
    }
}
