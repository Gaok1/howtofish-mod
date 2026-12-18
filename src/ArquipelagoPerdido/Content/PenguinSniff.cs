using ArquipelagoPerdido.Islands;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: o faro do pinguim domesticado (so no anfitriao, um por pinguim). A cada Interval, na Geleira, com o dono vivo,
    /// em terra e a ate OwnerRange, e o pinguim solto (fora da mao e do inventario), ele sorteia um ponto de chao Level
    /// acima da agua a ate Radius, anda ate la (o PenguinLife troca o dono por Target enquanto ele existir), cisca
    /// PeckTime e ali nasce um monte de neve (SpiceNode Glacial) que so a Picareta de Gelo cava.
    /// O faro cancela sem erro se o dono morrer, sair, se afastar (mais de OwnerRange do pinguim e do ponto) ou segurar o
    /// pinguim; o monte que ja nasceu some sozinho no tempo dele. Intervalos no relogio SpiceNode.Now (o QA acelera).
    /// </summary>
    internal sealed class PenguinSniff : MonoBehaviour
    {
        /// <summary>Intervalo entre faros (s, relogio SpiceNode.Now).</summary>
        internal const float Interval = 300f;
        /// <summary>Dono a no maximo isto do pinguim para ele farejar (e do pinguim ou do ponto, durante o faro).</summary>
        internal const float OwnerRange = 15f;
        /// <summary>Ponto sorteado a no maximo isto do pinguim (spec: "ate ~30 m").</summary>
        internal const float Radius = 30f;
        /// <summary>
        /// Ponto sorteado a no minimo isto do pinguim (decisao do G3, fora do spec). O faro e o pinguim "andar ate um ponto"
        /// com o dono atras: um ponto a 1-2 m vira ciscar no pe do dono, sem caminhada para seguir. E o domesticado anda a
        /// ~1,8 m atras do dono, e o monte tem 1,70 x 1,04 m de colisor: perto demais, ele nasce em cima do dono ou do
        /// pinguim e a fisica empurra os dois. Com 6 m a caminhada a 2,6 m/s dura uns 2,5 s, o bastante para se ver.
        /// </summary>
        internal const float MinRadius = 6f;
        /// <summary>Quanto tempo ele cisca antes de o monte nascer (s, tempo real).</summary>
        internal const float PeckTime = 1.5f;
        /// <summary>Para a esta distancia do centro do monte (o flanco dele fica a ~0,5 m do centro).</summary>
        internal const float StopAt = 0.95f;
        /// <summary>Condicao que falhou: tenta de novo depois disto (s, relogio Now).</summary>
        internal const float Retry = 5f;
        /// <summary>Faro cancelado: tenta de novo depois disto (s, relogio Now).</summary>
        internal const float AfterCancel = 30f;
        /// <summary>Nao chegou ao ponto neste tempo (s, tempo real): desiste.</summary>
        internal const float GiveUp = 40f;

        /// <summary>Instante (relogio SpiceNode.Now) do proximo faro.</summary>
        internal float Next;
        /// <summary>Ponto do faro em curso (null = sem faro): o pinguim anda ate ele no lugar de seguir o dono.</summary>
        internal Vector3? Target { get; private set; }
        /// <summary>Esta ciscando (parado no ponto).</summary>
        internal bool Pecking => _peckUntil > 0f;
        /// <summary>QA: por que o ultimo faro nao comecou ou foi cancelado ("" = comecou).</summary>
        internal string LastReason = "";
        /// <summary>QA: faros comecados, cancelados e montes nascidos; Id do ultimo monte.</summary>
        internal int Sniffs, Cancels, Mounds, LastMound = -1;

        private PenguinLife _life;
        private PenguinPet _pet;
        private float _startedAt, _peckUntil;
        private int _pending = -1;

        private static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        private void Awake()
        {
            _life = GetComponent<PenguinLife>();
            Next = SpiceNode.Now + Interval;
        }

        private void FixedUpdate()
        {
            if (!IsHost || !_life) return;
            if (!_pet) _pet = GetComponent<PenguinPet>();
            if (!_pet || !_pet.Tamed)
            {
                if (Target.HasValue) Cancel("pinguim sem dono");
                return;
            }
            if (!Target.HasValue)
            {
                if (SpiceNode.Now < Next) return;
                var why = TryBegin();
                if (why != null)
                {
                    LastReason = why;
                    Next = SpiceNode.Now + Retry;
                }
                return;
            }
            var stop = StillOk();
            if (stop != null) { Cancel(stop); return; }
            if (_peckUntil > 0f)
            {
                if (Time.time >= _peckUntil) Finish();
                return;
            }
            var d = Target.Value - transform.position; d.y = 0f;
            if (d.magnitude <= StopAt + 0.1f) BeginPeck();
            else if (Time.time - _startedAt > GiveUp) Cancel("nao chegou ao ponto");
        }

        /// <summary>Tenta comecar um faro; devolve null se comecou ou o motivo de nao ter comecado.</summary>
        internal string TryBegin()
        {
            if (!IsHost || !_life || !_pet || !_pet.Tamed) return "pinguim sem dono";
            if (ModIslands.NearestDef(transform.position)?.Key != "geleira") return "fora da Geleira";
            var owner = _pet.Leader;
            if (!owner || !owner.Transform || owner.IsDeinitializing) return "dono fora do jogo";
            if (owner.Dying.IsDead) return "dono morto";
            if (_life.IsHeld) return "pinguim seguro na mao";
            var pos = transform.position;
            if (Flat(owner.Transform.position - pos) > OwnerRange) return "dono longe";
            if (!OnLand(owner)) return "dono fora de terra";
            for (int i = 0; i < 24; i++)
            {
                var r = Random.insideUnitCircle.normalized * Random.Range(MinRadius, Radius);
                var g = Ground(pos + new Vector3(r.x, 0f, r.y), pos.y);
                if (!g.HasValue || Flat(g.Value - pos) > Radius) continue;
                // caminho reto livre (sem casa, pedra ou serac no meio) e longe de outro monte
                if (Physics.Linecast(pos + Vector3.up * 0.4f, g.Value + Vector3.up * 0.4f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) continue;
                bool crowded = false;
                foreach (var n in SpiceNode.All)
                    if (n.Kind == SpiceKind.Glacial && Flat(n.transform.position - g.Value) < 2.5f) { crowded = true; break; }
                if (crowded) continue;
                Target = g.Value;
                _startedAt = Time.time;
                _peckUntil = 0f;
                Sniffs++;
                LastReason = "";
                Plugin.L.LogInfo($"[tempero] pinguim farejou um ponto a {Flat(g.Value - pos):0.0} m: {g.Value}");
                return null;
            }
            return "sem chao livre por perto";
        }

        /// <summary>Durante o faro: null se pode seguir, ou o motivo para cancelar.</summary>
        private string StillOk()
        {
            var owner = _pet.Leader;
            if (!owner || !owner.Transform || owner.IsDeinitializing) return "dono saiu";
            if (owner.Dying.IsDead) return "dono morreu";
            if (_life.IsHeld) return "pinguim seguro na mao";
            var o = owner.Transform.position;
            if (Mathf.Min(Flat(o - transform.position), Flat(o - Target.Value)) > OwnerRange) return "dono se afastou";
            return null;
        }

        private void BeginPeck()
        {
            _peckUntil = Time.time + PeckTime;
            _pending = SpiceNode.NewMoundId();
            _life.Peck(PeckTime);
            SpiceNode.PublishPeck(_pending, Target.Value, true);
        }

        private void Finish()
        {
            var at = Target.Value;
            var face = at - transform.position; face.y = 0f;
            float yaw = face.sqrMagnitude > 1e-4f ? Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg : transform.eulerAngles.y;
            int id = _pending;
            // o faro fecha antes de montar o monte: com o modelo quebrado (ou outra falha), o Finish rodava de novo a cada
            // FixedUpdate, com um erro e um monte pela metade por volta. Agora e um aviso, e o proximo faro vem no intervalo.
            _pending = -1;
            Target = null;
            _peckUntil = 0f;
            Next = SpiceNode.Now + Interval;
            SpiceNode mound = null;
            try { mound = SpiceNode.CreateMound(id, at, yaw); }
            catch (System.Exception e)
            {
                Plugin.L.LogWarning($"[tempero] o monte de neve {id} nao nasceu: {e.Message}");
                LastReason = "monte nao nasceu";
            }
            if (mound) { Mounds++; LastMound = mound.Id; }
            else SpiceNode.PublishPeck(id, at, false);
        }

        /// <summary>Cancela o faro em curso (sem erro; nada nasce).</summary>
        internal void Cancel() => Cancel("cancelado");

        private void Cancel(string why)
        {
            if (!Target.HasValue) return;
            if (_pending >= 0) SpiceNode.PublishPeck(_pending, Target.Value, false);
            if (_life) _life.Peck(0f);
            Plugin.L.LogInfo($"[tempero] faro do pinguim cancelado: {why}");
            _pending = -1;
            Target = null;
            _peckUntil = 0f;
            LastReason = why;
            Cancels++;
            Next = SpiceNode.Now + AfterCancel;
        }

        private void OnDisable()
        {
            // pinguim guardado no inventario ou despawnado no meio do faro
            if (Target.HasValue && IsHost) Cancel("pinguim sumiu");
        }

        /// <summary>
        /// Chao Level seco e plano embaixo do ponto (raio para baixo, como o FindWater do PenguinLife), na altura do pinguim
        /// (de 3 m acima a 6 m abaixo dele: telhado e topo de pedra ficam de fora).
        /// </summary>
        private static Vector3? Ground(Vector3 p, float refY)
        {
            var from = new Vector3(p.x, refY + 3f, p.z);
            if (!Physics.Raycast(from, Vector3.down, out var hit, 9f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) return null;
            if (!hit.collider.CompareTag("Level") || hit.collider.GetComponentInParent<SpiceNode>()) return null;
            if (hit.point.y < WaterManager.GetWaterHeight(hit.point) + 0.25f || hit.normal.y < 0.8f) return null;
            return hit.point;
        }

        /// <summary>Dono em terra: pes acima da agua e chao Level logo embaixo (nao nadando, nao no barco).</summary>
        internal static bool OnLand(Player p)
        {
            var pos = p.Transform.position;
            if (pos.y < WaterManager.GetWaterHeight(pos) + 0.2f) return false;
            return Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, 3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    }
}
