using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.1.6: a Coruja segura o corpo (DeadPlayer) nas garras, so no servidor. O corpo e um Item com ragdoll simulado
    /// pelo servidor e replicado pelo RigidbodySync, entao basta mover o tronco por velocidade (como o jogo faz com a
    /// gaivota carregando peixe, Item.BirdHolder): bracos e pernas pendem sozinhos e todos os clientes veem igual.
    /// Enquanto segura, o limite de velocidade do corpo e dos membros sobe (senao ele fica para tras no voo) e o corpo
    /// nao colide com ela. Release devolve tudo.
    /// </summary>
    internal sealed class OwlCarry
    {
        internal const float MaxVel = 80f;
        internal static readonly HashSet<Rigidbody> Lifted = new HashSet<Rigidbody>();

        public readonly DeadPlayer Body;
        private readonly Player _owner;
        private readonly Rigidbody[] _limbs;
        private readonly float[] _limbMax;
        private readonly Collider[] _bodyCols, _owlCols;
        private readonly Rigidbody _rig;
        private readonly float _rigMax;

        /// <summary>Distancia do tronco ate o ponto das garras no ultimo passo.</summary>
        public float Lag { get; private set; }
        public bool Released { get; private set; }

        public OwlCarry(DeadPlayer body, Creature owl)
        {
            Body = body;
            _owner = body.Player;
            _rig = body.Rig;
            _rigMax = _rig ? _rig.maxLinearVelocity : 0f;
            _limbs = (body.ExtraRigs ?? new ItemExtraRigidbody[0]).Where(e => e && e.Rig).Select(e => e.Rig).ToArray();
            _limbMax = _limbs.Select(r => r.maxLinearVelocity).ToArray();
            if (_rig) { Lifted.Add(_rig); _rig.maxLinearVelocity = MaxVel; }
            foreach (var r in _limbs) { Lifted.Add(r); r.maxLinearVelocity = MaxVel; }
            _bodyCols = body.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToArray();
            _owlCols = owl ? owl.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToArray() : new Collider[0];
            Ignore(true);
        }

        /// <summary>O corpo ainda e dela: existe, ninguem pegou e o dono continua morto.</summary>
        public bool Alive
        {
            get
            {
                if (Released || !Body || !_rig || Body.IsDestroying || Body.IsDeinitializing || Body.Holder) return false;
                try { return _owner && _owner.Vitals && _owner.Vitals.Health <= 0; }
                catch { return false; }
            }
        }

        /// <summary>
        /// Um passo de fisica: o tronco vai para 'grip' (velocidade da coruja + mola), deitado de brucos na direcao do voo.
        /// 'strength' de 0 a 1 mistura com o movimento livre (o puxao do agarrar cresce em ~0,25 s).
        /// </summary>
        public void Step(Vector3 grip, Vector3 owlVel, Vector3 flyDir, float strength)
        {
            if (!Alive) return;
            var sync = Body.RigidbodySync;
            if (sync && !sync.IsSimulatedLocal) { try { sync.StartSimulateLocal(); } catch { } }
            if (_rig.isKinematic) return;
            PassThroughLevel();
            var to = grip - _rig.position;
            Lag = to.magnitude;
            var want = Vector3.ClampMagnitude(owlVel + to * 12f, MaxVel);
            strength = Mathf.Clamp01(strength);
            _rig.linearVelocity = Vector3.Lerp(_rig.linearVelocity, want, strength);
            // de brucos: a frente do corpo (rosto) para baixo, a cabeca para onde ela voa
            flyDir.y = 0f;
            if (flyDir.sqrMagnitude < 1e-3f) flyDir = Body.transform.up;
            flyDir.y = 0f;
            if (flyDir.sqrMagnitude < 1e-3f) flyDir = Vector3.forward;
            var target = Quaternion.LookRotation(Vector3.down, flyDir.normalized);
            var spin = DazedUtils.GetAngularVelocityToTarget(_rig.rotation, target) * 6f;
            _rig.angularVelocity = Vector3.Lerp(_rig.angularVelocity, Vector3.ClampMagnitude(spin, 12f), strength * 0.5f);
        }

        /// <summary>Solta: devolve limites e colisao, e o corpo sai com 'vel'.</summary>
        public void Release(Vector3 vel)
        {
            if (Released) return;
            Released = true;
            if (_rig) { Lifted.Remove(_rig); _rig.maxLinearVelocity = _rigMax; }
            for (int i = 0; i < _limbs.Length; i++)
            {
                if (!_limbs[i]) continue;
                Lifted.Remove(_limbs[i]);
                _limbs[i].maxLinearVelocity = _limbMax[i];
            }
            Ignore(false);
            try
            {
                if (Body && _rig && !_rig.isKinematic)
                {
                    _rig.linearVelocity = vel;
                    foreach (var r in _limbs) if (r && !r.isKinematic) r.linearVelocity = vel;
                }
            }
            catch { }
        }

        private void Ignore(bool on)
        {
            foreach (var a in _bodyCols)
            {
                foreach (var b in _owlCols)
                    if (a && b) { try { Physics.IgnoreCollision(a, b, on); } catch { } }
                if (!on)
                    foreach (var c in _passed)
                        if (a && c) { try { Physics.IgnoreCollision(a, c, false); } catch { } }
            }
            if (!on) _passed.Clear();
        }

        /// <summary>Cenario atravessado no voo (teste).</summary>
        public int Passed => _passed.Count;
        private readonly HashSet<Collider> _passed = new HashSet<Collider>();
        private static readonly Collider[] Near = new Collider[16];

        /// <summary>
        /// O rasante passa rente ao chao: arrastado, o corpo enroscava no cenario (banca da vila, pedra) e ficava para tras
        /// com os membros esticados. Enquanto ela segura, o corpo atravessa o cenario que encostar; Release devolve.
        /// </summary>
        private void PassThroughLevel()
        {
            PassNear(_rig, 0.8f);
            foreach (var r in _limbs) if (r && r != _rig) PassNear(r, 0.45f);
        }

        private void PassNear(Rigidbody r, float radius)
        {
            int n = Physics.OverlapSphereNonAlloc(r.position, radius, Near, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Near[i];
                if (!c || !_passed.Add(c)) continue;
                foreach (var b in _bodyCols) if (b) { try { Physics.IgnoreCollision(b, c, true); } catch { } }
            }
        }
    }

    /// <summary>O RigidbodySync reescreve o limite de velocidade a cada passo: mantem o do voo no corpo carregado.</summary>
    [HarmonyPatch]
    internal static class P_OwlCarry
    {
        [HarmonyPatch(typeof(RigidbodySync), "SetMaxVel"), HarmonyPostfix]
        private static void KeepMaxVel(Rigidbody ____rig, Rigidbody[] ____extraHinges)
        {
            if (OwlCarry.Lifted.Count == 0 || !____rig || !OwlCarry.Lifted.Contains(____rig)) return;
            ____rig.maxLinearVelocity = OwlCarry.MaxVel;
            if (____extraHinges != null) foreach (var h in ____extraHinges) if (h) h.maxLinearVelocity = OwlCarry.MaxVel;
        }
    }
}
