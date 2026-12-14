using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Arremesso do tridente (botao direito com ele na mao). Voa reto e depois cai; a cada passo de fisica varre uma
    /// esfera de 0,8 m do ponto anterior ate o atual: o que ele cruza, acerta (1,5x), e ele ATRAVESSA as criaturas.
    /// Crava onde bater no chao/pedra/barco e solta uma descarga de raio de 3 m. Volta quando chamado (botao direito com
    /// a mao vazia), sozinho depois de 8 s ou a mais de 40 m, e acerta de novo no caminho (1x). Com a mao ocupada na
    /// chegada, cai aos pes. Toda a logica roda no cliente de quem arremessou (que simula o item); o dano vai pelo
    /// servidor (Server.HitCreature).
    /// </summary>
    internal sealed class TridentThrow : MonoBehaviour
    {
        public const float Radius = 0.8f, BurstRadius = 3f, AutoReturn = 8f, MaxDist = 40f;
        public static int Bursts, PierceHits, ReturnHits;

        private enum St { Flying, Stuck, Returning }

        private static readonly Dictionary<int, TridentThrow> ByPlayer = new Dictionary<int, TridentThrow>();
        private static readonly Vector2 UvBolt = new Vector2(0.51562f, 0.73438f);

        /// <summary>Direcao-marca da descarga: acerto silencioso (sem cadeia) que os outros clientes desenham.</summary>
        internal static readonly Vector3 BurstDir = new Vector3(0f, 0.002f, 0f);
        internal static bool IsBurstDir(Vector3 d) => d.x == 0f && d.z == 0f && Mathf.Abs(d.y - 0.002f) < 0.0004f;

        private static Vector3 _lastFxAt;
        private static float _lastFxTime = -99f;

        /// <summary>Clarao da descarga (estrela de raios + som). Uma vez por descarga em cada cliente.</summary>
        internal static void BurstFx(Vector3 at)
        {
            if (Time.time - _lastFxTime < 0.6f && (at - _lastFxAt).sqrMagnitude < 1f) return;
            _lastFxAt = at; _lastFxTime = Time.time;
            // mesma fita de raio do golpe em cadeia (LineRenderer), em estrela a partir do ponto
            var centro = at + Vector3.up * 0.2f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f + UnityEngine.Random.Range(-0.2f, 0.2f);
                WeaponPowers.Bolt(centro, at + new Vector3(Mathf.Cos(a), 0.25f, Mathf.Sin(a)) * BurstRadius);
            }
            // o mesmo peso do golpe na mao: tremor, faiscas e anel. Aqui a descarga sobe do chao, entao o eixo e Y.
            WeaponPowers.Impact(centro, null, Vector3.up, 1.4f);
            ModSounds.PlayAt("tridente_raio", at, 1f);
        }

        private Item _item;
        private Player _thrower;
        private Vector3 _axisLocal, _prev, _stuckAt, _stuckLocal;
        private Transform _stuckTo; // barco: o tridente cravado acompanha
        private float _t0, _retAt, _simAt;
        private St _st;
        private int _dmg;
        private readonly HashSet<Creature> _hitGo = new HashSet<Creature>();
        private readonly List<Collider> _solid = new List<Collider>();

        /// <summary>Tridente deste jogador que esta fora da mao (voando, cravado ou voltando).</summary>
        public static TridentThrow Out(Player p) =>
            p && ByPlayer.TryGetValue(p.GetInstanceID(), out var t) && t ? t : null;

        public static void Throw(Item item)
        {
            var p = item ? item.Holder : null;
            if (!p || !p.CamObject || item.GetComponent<TridentThrow>()) return;
            var cam = p.CamObject;
            var t = item.gameObject.AddComponent<TridentThrow>();
            t._item = item;
            t._thrower = p;
            t._axisLocal = item.transform.InverseTransformDirection(cam.forward).normalized; // em riste: a ponta segue o voo
            t._t0 = Time.time;
            t._dmg = WeaponPowers.TridentDamage(item);
            t._st = St.Flying;
            ByPlayer[p.GetInstanceID()] = t;
            item.transform.position = cam.position + cam.forward * 0.9f;
            t._prev = cam.position; // varre desde o olho: peixe colado em quem arremessa tambem conta
            item.Drop(true, cam.forward * 35f + Vector3.up * 0.8f, Vector3.zero);
            if (item.Rig) item.Rig.useGravity = false; // voa reto como dardo no comeco
            // atravessa tudo: os colisores solidos viram gatilho no voo; o chao e achado por raio
            foreach (var c in item.GetComponentsInChildren<Collider>(true))
                if (c && !c.isTrigger) { c.isTrigger = true; t._solid.Add(c); }
            ModSounds.PlayAt("espada_investida", cam.position, 0.9f);
            Plugin.L.LogInfo("[tridente] arremessado");
        }

        /// <summary>Chama o tridente de volta. Falso se nao ha tridente fora ou ele ja esta voltando.</summary>
        public static bool Recall(Player p)
        {
            var t = Out(p);
            if (!t || t._st == St.Returning) return false;
            t.StartReturn();
            return true;
        }

        private bool Mine => _thrower && _thrower.Owner != null && _thrower.Owner.IsLocalClient;

        private void Update()
        {
            // chamar de volta: botao direito com a mao vazia (com outra arma na mao o botao e dela)
            if (!Mine || _st == St.Returning || _thrower.Holding.HeldItem || Time.time - _t0 < 0.3f) return; // 0,3 s: o clique que arremessou nao chama de volta
            try
            {
                if (_thrower.BlockInputs) return;
                bool pressed;
                // a acao do jogo (vale para mouse e controle); se faltar, o botao direito do mouse
                try { pressed = GameInfo.Input.actions["PlayerRightClick"].WasPressedThisFrame(); }
                catch { var mouse = Mouse.current; pressed = mouse != null && mouse.rightButton.wasPressedThisFrame; }
                if (pressed) StartReturn();
            }
            catch { }
        }

        private void FixedUpdate()
        {
            if (!_item || !_item.Rig) { Destroy(this); return; }
            if (_item.Holder) { Destroy(this); return; }            // alguem pegou
            if (!_thrower || _thrower.Dying.IsDead) { End(true); return; } // quem arremessou morreu/saiu: vira item comum
            if (!Mine) return;                                        // os outros clientes so veem (RigidbodySync)
            // Mantem a simulacao com quem arremessou. Item parado devolve a simulacao ao host (RigidbodySync
            // .SendUpdateIfSimulating) e item parado na agua vira cinematico (flutuacao): nos dois casos o tridente
            // cravado cairia e a volta nao andaria. StartSimulateLocal renova o prazo e retoma a simulacao.
            var sync = _item.RigidbodySync;
            if (sync && (Time.time - _simAt > 0.3f || !sync.IsSimulatedLocal))
            {
                _simAt = Time.time;
                try { sync.StartSimulateLocal(); } catch { }
            }
            var rig = _item.Rig;
            var pos = rig.position;
            float age = Time.time - _t0;
            float far = Vector3.Distance(pos, WeaponPowers.OwnerPos(_thrower));

            switch (_st)
            {
                case St.Flying:
                {
                    if (rig.linearVelocity.sqrMagnitude > 4f)
                    {
                        var cur = _item.transform.TransformDirection(_axisLocal);
                        _item.transform.rotation = Quaternion.FromToRotation(cur, rig.linearVelocity.normalized) * _item.transform.rotation;
                        rig.angularVelocity = Vector3.zero;
                    }
                    if (age > 0.6f) rig.useGravity = true;
                    var d = pos - _prev;
                    if (d.sqrMagnitude > 1e-4f)
                    {
                        // chao/pedra/barco/NPC no caminho: crava ali (as criaturas ate la ainda contam).
                        // Sem a camada de NPC o tridente atravessava o vendedor como se ele nao existisse.
                        int ground = GameInfo.LevelLayer | GameInfo.BoatLayer | GameInfo.NpcLayer;
                        bool hitGround = Physics.Raycast(_prev, d.normalized, out var gh, d.magnitude + 0.2f, ground, QueryTriggerInteraction.Ignore);
                        float len = hitGround ? gh.distance : d.magnitude;
                        HitAlong(_prev, d.normalized, len, Mathf.RoundToInt(_dmg * 1.5f), false);
                        if (hitGround) { Stick(gh.point - d.normalized * 0.15f, gh.collider); break; }
                    }
                    _prev = pos;
                    if (age > AutoReturn || far > MaxDist) StartReturn();
                    break;
                }
                case St.Stuck:
                    rig.linearVelocity = Vector3.zero;
                    rig.angularVelocity = Vector3.zero;
                    if (_stuckTo) _stuckAt = _stuckTo.TransformPoint(_stuckLocal);
                    rig.position = _stuckAt;
                    if (age > AutoReturn || far > MaxDist) StartReturn();
                    break;
                case St.Returning:
                {
                    var target = WeaponPowers.OwnerPos(_thrower) + Vector3.up * 1.3f;
                    var to = target - pos;
                    if (Time.time - _retAt > 6f) { rig.position = target; to = Vector3.zero; } // nunca fica preso no caminho
                    if (to.magnitude < 1.6f) { Arrive(target); return; }
                    var d = pos - _prev;
                    if (d.sqrMagnitude > 1e-4f) HitAlong(_prev, d.normalized, d.magnitude, _dmg, true);
                    _prev = pos;
                    rig.useGravity = false;
                    rig.linearVelocity = to.normalized * Mathf.Min(30f, 10f + to.magnitude * 3f);
                    rig.angularVelocity = _item.transform.right * 18f; // gira voltando
                    break;
                }
            }
        }

        /// <summary>Acerta, uma vez por trecho (ida ou volta), cada criatura cruzada pela esfera de 0,8 m.</summary>
        private void HitAlong(Vector3 from, Vector3 dir, float len, int dmg, bool returning)
        {
            foreach (var (c, point, _) in TridentPierce.Sweep(from, dir, len, Radius))
            {
                if (!_hitGo.Add(c)) continue;
                try
                {
                    TridentPierce.Strike(c, _thrower, dmg, point, WeaponPowers.SilentDir);
                    if (returning) ReturnHits++; else PierceHits++;
                    ModSounds.PlayAt("tridente_hit", point, 1f);
                    Plugin.L.LogInfo($"[tridente] {(returning ? "volta" : "arremesso")} acertou {c.name} ({dmg})");
                }
                catch (Exception e) { Plugin.L.LogWarning("[tridente] arremesso: " + e.Message); }
            }
        }

        private void Stick(Vector3 at, Collider on)
        {
            _st = St.Stuck;
            _stuckAt = at;
            _stuckTo = null;
            try
            {
                // cravado no barco: guarda a posicao no barco para andar junto
                var boat = BoatManager.Boat;
                if (on && boat && boat.VisualBoat && ((1 << on.gameObject.layer) & GameInfo.BoatLayer) != 0)
                {
                    _stuckTo = boat.VisualBoat;
                    _stuckLocal = _stuckTo.InverseTransformPoint(at);
                }
            }
            catch { }
            var rig = _item.Rig;
            rig.useGravity = false;
            rig.linearVelocity = Vector3.zero;
            rig.angularVelocity = Vector3.zero;
            rig.position = at;
            // descarga de raio: 1x em cada criatura a ate 3 m. A direcao-marca faz os outros clientes desenharem o clarao.
            int n = 0;
            foreach (var (c, _, _) in TridentPierce.Sweep(at, Vector3.up, 0f, BurstRadius))
            {
                WeaponPowers.Bolt(at + Vector3.up * 0.3f, TridentPierce.Center(c));
                WeaponPowers.Envolve(c, 0.45f, 1f);
                try { TridentPierce.Strike(c, _thrower, _dmg, at, BurstDir); n++; } catch { }
            }
            BurstFx(at);
            Bursts++;
            Plugin.L.LogInfo($"[tridente] cravou em {at}; descarga acertou {n}");
        }

        private void StartReturn()
        {
            if (_st == St.Returning) return;
            _st = St.Returning;
            _retAt = Time.time;
            _hitGo.Clear(); // na volta cada criatura pode tomar de novo, uma vez
            _prev = _item.Rig ? _item.Rig.position : _item.transform.position;
            ModSounds.PlayAt("tridente_swing", _prev, 0.8f);
        }

        private void Arrive(Vector3 target)
        {
            var rig = _item.Rig;
            rig.linearVelocity = Vector3.zero;
            rig.angularVelocity = Vector3.zero;
            bool empty = !_thrower.Holding.HeldItem;
            if (!empty)
            {
                // mao ocupada: cai aos pes, um pouco a frente (nao dentro do corpo do jogador)
                var f = _thrower.CamObject ? _thrower.CamObject.forward : Vector3.forward;
                f.y = 0f;
                rig.position = target + (f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward) * 0.8f;
            }
            End(true);
            if (empty) _item.PickUp(_thrower, true, true); // volta pra mao em silencio, como pegar no jogo
        }

        /// <summary>Devolve o item ao normal (colisores solidos, gravidade) e encerra.</summary>
        private void End(bool gravity)
        {
            foreach (var c in _solid) if (c) c.isTrigger = false;
            _solid.Clear();
            if (_item && _item.Rig && gravity) _item.Rig.useGravity = true;
            Destroy(this);
        }

        private void OnDestroy()
        {
            foreach (var c in _solid) if (c) c.isTrigger = false;
            if (_item && _item.Rig) _item.Rig.useGravity = true; // inclusive quando alguem pega o tridente cravado
            if (_thrower && ByPlayer.TryGetValue(_thrower.GetInstanceID(), out var t) && t == this) ByPlayer.Remove(_thrower.GetInstanceID());
        }
    }

    /// <summary>Botao direito com o tridente na mao: arremessa.</summary>
    [HarmonyPatch(typeof(Item), nameof(Item.SecondaryInput))]
    internal static class P_TridentSecondary
    {
        static bool Prefix(Item __instance)
        {
            try
            {
                if (__instance.ID != WeaponPowers.Tridente || !__instance.Holder || !__instance.Holder.Owner.IsLocalClient) return true;
                TridentThrow.Throw(__instance);
                return false;
            }
            catch (Exception e) { Plugin.L.LogWarning("[tridente] arremesso: " + e.Message); return true; }
        }
    }
}
