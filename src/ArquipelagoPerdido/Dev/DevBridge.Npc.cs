using System.Collections;
using System.Linq;
using System.Text;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    ///  npcrig id      hierarquia do NPC (componentes, pose local, IK e alvos, campos de olhos/boca/mao) no log
    /// </summary>
    internal sealed partial class DevBridge
    {
        private static NPC NpcById(byte id) =>
            Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(n => R.Get<byte>(typeof(NPC), n, "_id") == id);

        private static IEnumerator NpcRig(byte id)
        {
            var npc = NpcById(id);
            if (!npc) { Log($"  NPC {id} nao achado"); yield break; }
            var root = npc.transform;
            var sb = new StringBuilder();
            sb.AppendLine($"  NPC {id} {npc.name} pos={root.position} rot={root.eulerAngles}");
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var comps = string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name));
                sb.AppendLine($"    {Rel(t, root)} [{comps}] lp={t.localPosition:F3} le={t.localEulerAngles:F1} ls={t.localScale:F2} on={t.gameObject.activeSelf}");
            }
            foreach (var ik in root.GetComponentsInChildren<IK>(true))
            {
                var tgt = ik.Target;
                sb.AppendLine($"    IK em {Rel(ik.transform, root)} chain={R.Get<int>(typeof(IK), ik, "_chainLength")} alvo={(tgt ? PathOf(tgt) : "-")} " +
                              $"polo={(R.Get<Transform>(typeof(IK), ik, "_pole") is Transform po && po ? PathOf(po) : "-")} snap={R.Get<float>(typeof(IK), ik, "_snapBackStrength")}");
            }
            string F(string field) => R.Get<object>(typeof(NPC), npc, field) is Component c && c ? Rel(c.transform, root) : "-";
            sb.AppendLine($"    campos: handHolding={F("_handHoldingItem")} mouthLower={F("_mouthLower")} mouthUpper={F("_mouthUpper")} " +
                          $"head={F("_head")} outfit={F("_outfit")} handL={F("_handLeft")} handR={F("_handRight")} mouthPos={F("_mouthPosForItems")} " +
                          $"charInteract={F("_characterInteractable")} npcInteract={F("_npcInteractable")} quest={F("questInteractable")}");
            var eyes = R.Get<Transform[]>(typeof(NPC), npc, "_eyes");
            sb.AppendLine($"    olhos: {(eyes == null ? "-" : string.Join(",", eyes.Select(e => e ? Rel(e, root) : "null")))}");
            foreach (var an in root.GetComponentsInChildren<Animator>(true)) sb.AppendLine($"    Animator em {Rel(an.transform, root)} ctrl={(an.runtimeAnimatorController ? an.runtimeAnimatorController.name : "-")}");
            foreach (var an in root.GetComponentsInChildren<Animation>(true)) sb.AppendLine($"    Animation em {Rel(an.transform, root)}");
            Log(sb.ToString());
            yield break;
        }

        /// <summary>
        ///  qa_npcvida id [rec]   confere a animacao do NPC: parado (cabeca, tronco, piscada), falando pelo caminho do
        ///                        jogo (ServerOnClientSpokeToNpc: maos, aceno, boca) e comendo (pulinho). Com "rec" grava
        ///                        uma tomada de frente (dev/out/rec/npc_id).
        /// </summary>
        private IEnumerator QaNpcVida(byte id, bool rec)
        {
            Log($"[qa] vida do npc {id}");
            var npc = NpcById(id);
            Ok(npc, $"NPC {id} existe");
            if (!npc) yield break;
            var life = npc.GetComponent<Content.NpcLife>();
            Ok(life && life.Ready, $"NpcLife ligado ({(life ? life.StyleName : "-")})");
            if (!life || !life.Ready) yield break;

            // jogador de frente, a 2,4 m, para a cabeca acompanhar
            var p = Player.LocalPlayer;
            var front = npc.transform.position + npc.transform.forward * 2.4f;
            var dir = npc.transform.position - front; dir.y = 0f;
            p.LocalTeleport(front + Vector3.up * 0.2f, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, true);
            yield return new WaitForSecondsRealtime(1.2f);

            // parado
            var head0 = life.Head.localRotation;
            var body0 = life.Body.localRotation;
            float headMax = 0f, bodyMin = 999f, bodyMax = -999f, eyeMin = 9f;
            var bodyRef = life.Body.rotation;
            for (float t = 0f; t < 4f; t += Time.unscaledDeltaTime)
            {
                headMax = Mathf.Max(headMax, Quaternion.Angle(head0, life.Head.localRotation));
                float a = Quaternion.Angle(bodyRef, life.Body.rotation);
                bodyMin = Mathf.Min(bodyMin, a); bodyMax = Mathf.Max(bodyMax, a);
                foreach (var e in life.Eyes) eyeMin = Mathf.Min(eyeMin, e.localScale.z);
                yield return null;
            }
            Log($"  parado: cabeca variou {headMax:0.0} graus, tronco {bodyMin:0.0}-{bodyMax:0.0} graus, olho menor {eyeMin:0.00}");
            Ok(bodyMax - bodyMin > 0.4f, "tronco respira/balanca parado");
            Ok(headMax > 1f, "cabeca se mexe parado");
            if (life.BlinkOn) Ok(eyeMin < 0.5f, "piscou");
            else Log("  (este NPC nao pisca)");
            // cabeca virada para o jogador
            var toCam = p.CamObject.position - life.Head.position;
            Log($"  olhar: yaw cabeca->jogador {Vector3.SignedAngle(Vector3.ProjectOnPlane(life.CharRoot.forward, Vector3.up), Vector3.ProjectOnPlane(toCam, Vector3.up), Vector3.up):0.0} graus");

            // falando (caminho do jogo, como apertar E no NPC)
            var ikL0 = life.IkLeft ? life.IkLeft.position : Vector3.zero;
            var ikR0 = life.IkRight ? life.IkRight.position : Vector3.zero;
            var mouth = R.Get<Transform>(typeof(NPC), npc, "_mouthLower");
            float m0 = mouth ? mouth.localEulerAngles.x : 0f;
            NPCManager.Instance.ServerOnClientSpokeToNpc(id);
            yield return null;
            float talkMax = 0f, handMax = 0f, nodMin = 999f, nodMax = -999f, mouthMax = 0f, talkSecs = 0f;
            var h1 = life.Head.localRotation;
            for (float t = 0f; t < 3.5f; t += Time.unscaledDeltaTime)
            {
                talkMax = Mathf.Max(talkMax, life.TalkWeight);
                if (life.TalkWeight > 0.5f) talkSecs += Time.unscaledDeltaTime;
                if (life.IkLeft) handMax = Mathf.Max(handMax, (life.IkLeft.position - ikL0).magnitude);
                if (life.IkRight) handMax = Mathf.Max(handMax, (life.IkRight.position - ikR0).magnitude);
                float nod = Quaternion.Angle(h1, life.Head.localRotation);
                nodMin = Mathf.Min(nodMin, nod); nodMax = Mathf.Max(nodMax, nod);
                if (mouth) mouthMax = Mathf.Max(mouthMax, Mathf.Abs(Mathf.DeltaAngle(m0, mouth.localEulerAngles.x)));
                yield return null;
            }
            Log($"  falando: peso {talkMax:0.00} por {talkSecs:0.0}s (fala de {life.TalkDuration:0.0}s), mao andou {handMax * 100f:0} cm, " +
                $"cabeca {nodMin:0.0}-{nodMax:0.0} graus, boca abriu {mouthMax:0} graus");
            Ok(talkMax > 0.9f, "entrou no modo fala");
            Ok(handMax > 0.04f, "maos gesticulam ao falar");
            Ok(nodMax - nodMin > 3f, "cabeca acena ao falar");
            Ok(mouthMax > 5f, "boca mexe ao falar");
            yield return new WaitForSecondsRealtime(0.6f);

            // comendo
            var c0 = life.CharRoot.localPosition;
            npc.StartEatEffects();
            float hopMax = 0f;
            for (float t = 0f; t < 1.6f; t += Time.unscaledDeltaTime)
            {
                hopMax = Mathf.Max(hopMax, life.CharRoot.localPosition.y - c0.y);
                yield return null;
            }
            Ok(hopMax > 0.03f, $"pulinho ao comer ({hopMax * 100f:0} cm)");
            yield return new WaitForSecondsRealtime(0.5f);
            Ok((life.CharRoot.localPosition - c0).magnitude < 0.005f, "voltou ao chao depois do pulinho");

            if (rec)
            {
                var head = life.Head;
                var fwd = Vector3.ProjectOnPlane(npc.transform.forward, Vector3.up).normalized;
                var side = Vector3.Cross(Vector3.up, fwd);
                StartCoroutine(DoLater(1.6f, () => NPCManager.Instance.ServerOnClientSpokeToNpc(id)));
                StartCoroutine(DoLater(5.2f, () => npc.StartEatEffects()));
                yield return Rec("npc_" + id, "NPC " + id, 7.5f,
                    s => (head.position + fwd * 2.1f + side * 0.6f + Vector3.up * 0.05f, head.position - Vector3.up * 0.35f), 50f);
            }
        }

        private static string Rel(Transform t, Transform root)
        {
            if (t == root) return ".";
            if (!t.IsChildOf(root)) return "FORA:" + PathOf(t);
            var s = t.name;
            for (var p = t.parent; p && p != root; p = p.parent) s = p.name + "/" + s;
            return s;
        }
    }
}
