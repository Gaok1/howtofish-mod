using System;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Localization;
using Random = UnityEngine.Random;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Vida dos NPCs das ilhas do mod (id 200 em diante). No jogo base o NPC so mexe olhos e boca; aqui o corpo ganha:
    ///  - parado: respiracao, troca de peso, cabeca acompanhando quem chega perto (ou olhando em volta), piscadas e
    ///    um tique de cada bicho (siri bate as garras, pinguim ginga e abana as asas, capitao balanca como no conves,
    ///    velho da Geleira treme de frio, papagaio mexe a cabeca aos trancos);
    ///  - falando: cabeca acena, o tronco inclina para quem ouve e as maos gesticulam, pelo tempo da frase
    ///    (a boca do jogo tambem mexe pelo tamanho da frase, em vez do "bla" curto de sempre);
    ///  - recebendo peixe: mastiga balancando a cabeca e da um pulinho de alegria.
    /// So mexe no proprio boneco e e local de cada jogador (nada passa pela rede): o jogo ja avisa todo mundo quando o
    /// NPC fala ou come. Esqueleto (o mesmo de todos os NPCs, conferido com npcrig): Character (escala 1.25) /
    /// Armature / Body (quadril; pai da cabeca, dos bracos e das pernas) / Head; as maos seguem alvos de IK
    /// (HandLeft/LeftHandBones/l_IK...) que ficam fora do Body, entao o tronco balanca com as maos paradas no balcao.
    /// </summary>
    internal sealed class NpcLife : MonoBehaviour
    {
        private sealed class Style
        {
            public string Name = "padrao";
            public float Breath = 1f, BreathRate = 0.23f;
            public float Sway = 1.3f, SwayRate = 0.09f;
            public float Waddle, WaddleRate = 0.55f;
            public float Rock, RockRate = 0.13f;
            public bool Shiver, Bird, Claws, Flap;
            public float Gesture = 1f, Nod = 1f, LookRate = 5f;
        }

        private static Style StyleFor(byte id)
        {
            switch (NpcSkins.ModelFor(id))
            {
                case "npc_pescadora": return new Style { Name = "pescadora", Gesture = 1.15f };
                case "npc_siri": return new Style { Name = "siri", Claws = true, Sway = 1.8f, SwayRate = 0.12f, Gesture = 0.9f };
                case "npc_velho_gelo": return new Style { Name = "velho", Shiver = true, BreathRate = 0.18f, Gesture = 0.7f, Nod = 0.8f, LookRate = 3f };
                case "npc_pinguim": return new Style { Name = "pinguim", Waddle = 4f, Flap = true, Sway = 0.5f, Gesture = 0.8f };
                case "npc_capitao_caveira": return new Style { Name = "capitao", Rock = 2.6f, Sway = 0.6f, Gesture = 1.2f };
                case "npc_papagaio": return new Style { Name = "papagaio", Bird = true, Flap = true, Breath = 1.4f, BreathRate = 0.45f, Nod = 1.3f, Gesture = 0.9f };
                case "npc_pirata_21": return new Style { Name = "crupie", Rock = 1.4f, Sway = 1.1f, Gesture = 1.3f, Nod = 1.1f };
                case "npc_mecanico": return new Style { Name = "mecanico", Shiver = true, Sway = 1.2f, Gesture = 1.4f, Nod = 1.2f, LookRate = 4f };
                default: return new Style();
            }
        }

        private const float LookDist = 7f, CullDist = 45f;

        private static readonly FieldInfo FTarget = AccessTools.Field(typeof(NPC), "_targetLookingAt");
        private static readonly FieldInfo FEyePos = AccessTools.Field(typeof(NPC), "_eyePos");
        private static readonly FieldInfo FEyeFwd = AccessTools.Field(typeof(NPC), "_defaultEyeForward");
        private static readonly FieldInfo FSpeak = AccessTools.Field(typeof(NPC), "_speakMovements");
        private static readonly FieldInfo FChew = AccessTools.Field(typeof(NPC), "_singleChewTime");
        private static readonly FieldInfo FChews = AccessTools.Field(typeof(NPC), "_chews");

        private NPC _npc;
        private Style _s;
        private bool _ok;
        private Transform _char, _body, _head, _legL, _legR, _armL, _armR, _handL, _handR, _ikL, _ikR;
        private Transform[] _eyes = new Transform[0];
        private GameObject _questGo;

        // pose de descanso: rotacoes relativas ao Character, posicoes locais
        private Quaternion _bodyRest, _headRest, _legLRest, _legRRest, _handL0, _handR0, _eyeRot0;
        private Vector3 _char0, _head0p, _legLP, _legRP, _armL0p, _armR0p, _ikL0, _ikR0;
        private Vector3[] _eyeScale0 = new Vector3[0];
        private bool _blink;

        private float _t, _seed;
        private float _yaw, _pitch, _tilt, _talkW, _eagerW, _gestL, _gestR, _busyR;
        private float _nextGlance, _glanceYaw, _glancePitch;
        private float _birdNext, _birdYaw, _birdPitch, _birdTilt;
        private float _nextBlink, _blinkStart = -9f, _blink2;
        private float _nextFidget, _fidgetStart = -9f, _fidgetSide = 1f;
        private float _nextShiver, _shiverStart = -9f;
        private float _talkUntil = -9f, _talkDur = 1.5f, _talkPhase;
        private float _eatStart = -9f, _chewDur = 0.75f, _chewTime = 0.075f;
        private float _pendingTalk;

        // para o teste (DevBridge)
        internal string StyleName => _s?.Name ?? "-";
        internal bool Ready => _ok;
        internal bool BlinkOn => _blink;
        internal float TalkWeight => _talkW;
        internal float TalkDuration => _talkDur;
        internal Transform Head => _head;
        internal Transform Body => _body;
        internal Transform CharRoot => _char;
        internal Transform IkLeft => _ikL;
        internal Transform IkRight => _ikR;
        internal Transform[] Eyes => _eyes;
        internal Transform HandBoneR => _handR;
        internal Transform HandBoneL => _handL;
        internal Transform ArmLowerR => _handR ? _handR.parent : null;
        internal Transform ArmLowerL => _handL ? _handL.parent : null;

        /// <summary>
        /// Pose de fora (o crupie da mesa de 21 dando as cartas): punhos e olhar no mundo e inclinacao/giro do tronco,
        /// misturados por cima da vida de sempre pelo peso (0 = so a vida, 1 = so a pose de fora).
        /// </summary>
        internal struct Acting
        {
            public float Weight;
            public bool HasR, HasL, HasLook;
            public Vector3 HandR, HandL, Look;
            public float Lean, Turn; // graus: + inclina para a frente, + gira para a direita dele
        }

        /// <summary>Quem dirige a pose de fora (nulo = nada). Chamado uma vez por quadro, no comeco do Update.</summary>
        internal Func<Acting> Act;
        private Vector3 _ikLOff, _ikROff;

        private void Start()
        {
            _npc = GetComponent<NPC>();
            try { _ok = Init(); }
            catch (Exception e) { Plugin.L.LogWarning($"[npc vida] {name}: {e.Message}"); _ok = false; }
            if (!_ok) enabled = false;
        }

        private bool Init()
        {
            if (!_npc || R.Get<bool>(typeof(NPC), _npc, "_forScreenshot")) return false;
            _s = StyleFor(_npc.ID);
            _char = transform.Find("Character");
            _body = _char ? _char.Find("Armature/Body") : null;
            if (!_body) { Plugin.L.LogWarning($"[npc vida] {name}: sem Character/Armature/Body"); return false; }
            _head = _body.Find("Head");
            _legL = _body.Find("LegUpper_L");
            _legR = _body.Find("LegUpper_R");
            _armL = _body.Find("ArmUpper_L");
            _armR = _body.Find("ArmUpper_R");
            _handL = _armL ? _armL.Find("ArmLower_L/Hand_L") : null;
            _handR = _armR ? _armR.Find("ArmLower_R/Hand_R") : null;
            if (!_head) { Plugin.L.LogWarning($"[npc vida] {name}: sem Head"); return false; }
            _ikL = _handL && _handL.GetComponent<IK>() is IK il ? il.Target : null;
            _ikR = _handR && _handR.GetComponent<IK>() is IK ir ? ir.Target : null;
            // o IK leva o punho ao alvo + giro do alvo * deslocamento: a pose de fora desconta isso
            try
            {
                if (_handL && _handL.GetComponent<IK>() is IK kl) _ikLOff = R.Get<Vector3>(typeof(IK), kl, "_targetOffset");
                if (_handR && _handR.GetComponent<IK>() is IK kr) _ikROff = R.Get<Vector3>(typeof(IK), kr, "_targetOffset");
            }
            catch { }
            _questGo = R.Get<Component>(typeof(NPC), _npc, "questInteractable") is Component q && q ? q.gameObject : null;
            _eyes = (R.Get<Transform[]>(typeof(NPC), _npc, "_eyes") ?? new Transform[0]).Where(e => e).ToArray();

            var inv = Quaternion.Inverse(_char.rotation);
            _bodyRest = inv * _body.rotation;
            _headRest = inv * _head.rotation;
            _legLRest = _legL ? inv * _legL.rotation : Quaternion.identity;
            _legRRest = _legR ? inv * _legR.rotation : Quaternion.identity;
            _legLP = _legL ? _char.InverseTransformPoint(_legL.position) : Vector3.zero;
            _legRP = _legR ? _char.InverseTransformPoint(_legR.position) : Vector3.zero;
            _char0 = _char.localPosition;
            _head0p = _head.localPosition;
            _armL0p = _armL ? _armL.localPosition : Vector3.zero;
            _armR0p = _armR ? _armR.localPosition : Vector3.zero;
            _ikL0 = _ikL ? _ikL.localPosition : Vector3.zero;
            _ikR0 = _ikR ? _ikR.localPosition : Vector3.zero;
            _handL0 = _handL ? _handL.localRotation : Quaternion.identity;
            _handR0 = _handR ? _handR.localRotation : Quaternion.identity;
            _eyeScale0 = _eyes.Select(e => e.localScale).ToArray();
            _eyeRot0 = _eyes.Length > 0 ? _eyes[0].localRotation : Quaternion.identity;
            if (FChew != null) _chewTime = (float)FChew.GetValue(_npc);
            if (FChews != null) _chewDur = (byte)FChews.GetValue(_npc) * 2 * _chewTime;

            var skin = _char.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "ArqSkin");
            _blink = _eyes.Length > 0 && _eyes.All(e => BlinkSafe(skin, e));

            _seed = Random.Range(0f, 100f);
            _t = Random.Range(0f, 10f);
            _nextBlink = _t + Random.Range(1f, 4f);
            _nextGlance = _t + Random.Range(0.5f, 3f);
            _nextFidget = _t + Random.Range(3f, 8f);
            _nextShiver = _t + Random.Range(4f, 10f);
            Plugin.L.LogInfo($"[npc vida] {name} ({_npc.ID}): jeito {_s.Name}, ik {(_ikL ? "E" : "-")}{(_ikR ? "D" : "-")}, " +
                             $"olhos {_eyes.Length}{(_blink ? " piscando" : " sem piscar")}");
            return true;
        }

        /// <summary>O olho so pisca (achatando o osso na vertical) se a geometria dele estiver em volta do osso: um olho na
        /// ponta de um pedunculo (siri) se esmagaria para baixo.</summary>
        private static bool BlinkSafe(SkinnedMeshRenderer skin, Transform eye)
        {
            if (!skin) return true; // boneco do jogo: olho de ponto em cima do osso
            var mesh = skin.sharedMesh;
            if (!mesh || !mesh.isReadable) return false;
            int idx = Array.IndexOf(skin.bones, eye);
            if (idx < 0 || idx >= mesh.bindposes.Length) return false;
            var bp = mesh.bindposes[idx];
            var bw = mesh.boneWeights;
            var v = mesh.vertices;
            float mn = float.MaxValue, mx = float.MinValue;
            int n = 0;
            for (int i = 0; i < v.Length && i < bw.Length; i++)
            {
                if (bw[i].boneIndex0 != idx || bw[i].weight0 < 0.5f) continue;
                float z = bp.MultiplyPoint3x4(v[i]).z; // eixo Z local do olho = vertical
                if (z < mn) mn = z;
                if (z > mx) mx = z;
                n++;
            }
            return n > 0 && Mathf.Abs((mn + mx) * 0.5f) < 0.03f && (mx - mn) < 0.12f;
        }

        // ------------------------------------------------------------------ eventos do jogo

        /// <summary>Antes da fala: a boca mexe pelo tamanho da frase (3 a 14 aberturas) e o corpo fala o mesmo tempo.</summary>
        internal void BeforeTalk(byte questIndex, byte lineIndex, QuestLineType lineType)
        {
            if (!_ok) return;
            int len = 40;
            try
            {
                var q = questIndex < _npc.Quests.Count ? _npc.Quests[questIndex] : null;
                LocalizedString[] lines = null;
                if (q)
                    switch (lineType)
                    {
                        case QuestLineType.Default: lines = q.Lines; break;
                        case QuestLineType.ItemReceived: lines = q.OnItemReceivedLines; break;
                        case QuestLineType.OnCompleted: lines = q.OnQuestCompletedLines; break;
                        case QuestLineType.HoldingItem: lines = q.HoldingItemLines; break;
                        case QuestLineType.AlreadyCompleted: lines = q.AlreadyCompletedLines; break;
                    }
                if (lines != null && lineIndex < lines.Length && lines[lineIndex] != null)
                    len = (lines[lineIndex].GetLocalizedString() ?? "").Length;
            }
            catch { }
            byte moves = (byte)Mathf.Clamp(Mathf.RoundToInt(len / 8f), 3, 14);
            FSpeak?.SetValue(_npc, moves);
            _pendingTalk = Mathf.Max(1.3f, moves * 2 * _chewTime + 0.6f);
        }

        internal void Talk()
        {
            if (!_ok) return;
            _talkDur = _pendingTalk > 0f ? _pendingTalk : 1.5f;
            _pendingTalk = 0f;
            bool wasTalking = _talkUntil > _t;
            _talkUntil = _t + _talkDur;
            if (wasTalking) return;
            _talkPhase = Random.Range(0f, 6.28f);
            float r = Random.value;
            _gestR = r < 0.45f ? 1f : r < 0.75f ? 0f : 0.8f;
            _gestL = r < 0.45f ? 0.25f : r < 0.75f ? 1f : 0.8f;
        }

        internal void Eat()
        {
            if (_ok) _eatStart = _t;
        }

        // ------------------------------------------------------------------ quadro a quadro

        private static float N(float x, float y) => Mathf.PerlinNoise(x, y) * 2f - 1f;
        private static float Smooth(float x) => x * x * (3f - 2f * x);

        private void Update()
        {
            var cam = GameInfo.CurCamera;
            if (cam && (cam.transform.position - _body.position).sqrMagnitude > CullDist * CullDist) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f) return;
            _t += dt;
            float t = _t;
            var s = _s;
            Acting act = default;
            if (Act != null)
            {
                try { act = Act(); }
                catch (Exception e) { Act = null; Plugin.L.LogWarning($"[npc vida] {name}: pose de fora: {e.Message}"); }
            }
            float aw = Mathf.Clamp01(act.Weight);
            const float Tau = Mathf.PI * 2f;

            // ---- pesos dos estados (sobem e descem suaves)
            bool talking = _talkUntil > t;
            _talkW = Mathf.MoveTowards(_talkW, talking ? 1f : 0f, dt / (talking ? 0.25f : 0.4f));
            var item = FTarget?.GetValue(_npc) as Transform;
            bool eager = item && item.gameObject.activeInHierarchy;
            _eagerW = Mathf.MoveTowards(_eagerW, eager ? 1f : 0f, dt / 0.35f);
            bool busyR = _questGo && _questGo.activeSelf; // mao direita estendida segurando a isca da missao
            _busyR = Mathf.MoveTowards(_busyR, busyR ? 1f : 0f, dt / 0.25f);
            float talkW = Smooth(_talkW), eagerW = Smooth(_eagerW);

            // ---- para onde olhar
            var headPos = _head.position;
            bool tracking = false;
            float wantYaw = 0f, wantPitch = 0f, wantTilt = 0f;
            Vector3 lookPos = default;
            if (eager) { lookPos = item.position; tracking = true; }
            else
            {
                var pl = PlayerManager.GetNearestAlivePlayer(headPos);
                if (pl && pl.CamObject && (pl.CamObject.position - headPos).sqrMagnitude < LookDist * LookDist)
                {
                    lookPos = pl.CamObject.position;
                    tracking = true;
                }
            }
            if (aw > 0.01f && act.HasLook) { lookPos = act.Look; tracking = true; }
            if (tracking)
            {
                var d = _char.InverseTransformDirection(lookPos - headPos);
                wantYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                wantPitch = Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                if (Mathf.Abs(wantYaw) > 115f) tracking = false; // atras dele: nao ve
                wantYaw = Mathf.Clamp(wantYaw, -65f, 65f);
                wantPitch = Mathf.Clamp(wantPitch, -25f, 30f);
            }
            if (!tracking)
            {
                if (t >= _nextGlance)
                {
                    _nextGlance = t + Random.Range(2.2f, 6f);
                    bool center = Random.value < 0.35f;
                    _glanceYaw = center ? 0f : Random.Range(-38f, 38f);
                    _glancePitch = center ? Random.Range(0f, 6f) : Random.Range(-6f, 14f);
                }
                wantYaw = _glanceYaw;
                wantPitch = _glancePitch;
            }
            if (!s.Bird)
            {
                // ninguem fica com a cabeca cravada: micro-movimentos lentos em volta do alvo
                wantYaw += N(t * 0.37f, _seed + 11f) * 3f;
                wantPitch += N(t * 0.31f, _seed + 23f) * 2f;
            }
            float lookRate = s.LookRate * (talking ? 1.6f : 1f);
            if (s.Bird)
            {
                // passaro: segura a cabeca parada e troca de posicao num tranco, inclinando de curiosidade
                if (t >= _birdNext)
                {
                    _birdNext = t + Random.Range(0.3f, 0.95f);
                    _birdYaw = wantYaw + Random.Range(-9f, 9f);
                    _birdPitch = wantPitch + Random.Range(-5f, 5f);
                    _birdTilt = Random.value < 0.45f ? Random.Range(-22f, 22f) : 0f;
                }
                wantYaw = _birdYaw; wantPitch = _birdPitch; wantTilt = _birdTilt;
                lookRate = 24f;
            }
            float k = 1f - Mathf.Exp(-lookRate * dt);
            _yaw = Mathf.Lerp(_yaw, wantYaw, k);
            _pitch = Mathf.Lerp(_pitch, wantPitch, k);
            _tilt = Mathf.Lerp(_tilt, wantTilt, k);

            // ---- tronco: respiracao, troca de peso, gingado/balanco, calafrio, inclinar para falar
            float breath = Mathf.Sin(t * Tau * s.BreathRate + _seed);
            float bodyPitch = breath * 0.8f * s.Breath + talkW * 2.5f + eagerW * 5f;
            float roll = N(t * s.SwayRate, _seed) * s.Sway * 1.4f
                         + Mathf.Sin(t * Tau * s.WaddleRate + _seed) * s.Waddle
                         + Mathf.Sin(t * Tau * s.RockRate + _seed * 0.7f) * s.Rock;
            if (s.Shiver)
            {
                if (t >= _nextShiver) { _shiverStart = t; _nextShiver = t + Random.Range(7f, 14f); }
                float sh = t - _shiverStart;
                if (sh < 0.9f) roll += Mathf.Sin(t * Tau * 13f) * 1.4f * Mathf.Sin(sh / 0.9f * Mathf.PI);
            }
            float bodyYaw = Mathf.Clamp(_yaw * 0.3f, -18f, 18f);

            // mastigar e pulinho de alegria quando come
            float ea = t - _eatStart, nod = 0f, hop = 0f;
            if (ea >= 0f && ea < _chewDur) nod += Mathf.Abs(Mathf.Sin(ea / _chewTime * Mathf.PI * 0.5f)) * 4f;
            else if (ea >= _chewDur && ea < _chewDur + 0.4f)
            {
                float u = (ea - _chewDur) / 0.4f;
                hop = Mathf.Sin(u * Mathf.PI) * 0.06f;
                bodyPitch -= Mathf.Sin(u * Mathf.PI) * 3f;
            }

            var sway = Quaternion.Euler(bodyPitch, 0f, roll);
            var bodyRel = Quaternion.Euler(0f, bodyYaw + act.Turn * aw, 0f) * Quaternion.Euler(act.Lean * aw, 0f, 0f) * sway;
            _char.localPosition = _char0 + Vector3.up * hop;
            var cr = _char.rotation;
            _body.rotation = cr * bodyRel * _bodyRest;
            // pernas presas ao chao: desfazem o giro do quadril
            if (_legL) { _legL.rotation = cr * _legLRest; _legL.position = _char.TransformPoint(_legLP); }
            if (_legR) { _legR.rotation = cr * _legRRest; _legR.position = _char.TransformPoint(_legRP); }
            float shrug = (breath * 0.5f + 0.5f) * 0.006f * s.Breath;
            if (_armL) _armL.localPosition = _armL0p + Vector3.up * shrug;
            if (_armR) _armR.localPosition = _armR0p + Vector3.up * shrug;

            // ---- cabeca: olhar + aceno de fala + mastigada, levando um pouco do balanco do corpo
            if (talkW > 0f)
            {
                nod += talkW * s.Nod * (N(t * 3.2f, _seed + 7f) * 5f + Mathf.Sin(t * Tau * 2.1f + _talkPhase) * 2f);
                wantTilt = talkW * Mathf.Sin(t * Tau * 0.45f + _talkPhase) * 4f;
            }
            else wantTilt = 0f;
            var look = Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Euler(_pitch + nod, 0f, _tilt + wantTilt);
            _head.rotation = cr * Quaternion.Slerp(Quaternion.identity, sway, 0.4f) * look * _headRest;
            _head.localPosition = _head0p + Vector3.up * (breath * 0.003f * s.Breath);

            // ---- maos: gestos de fala, tiques (garras, asas), "me da" quando ve o peixe, e o pulinho
            if (t >= _nextFidget && !talking)
            {
                _fidgetStart = t;
                _nextFidget = t + Random.Range(5f, 11f);
                _fidgetSide = Random.value < 0.5f ? -1f : 1f;
            }
            float fid = t - _fidgetStart;
            float flap = 0f, twistL = 0f, twistR = 0f;
            if (s.Flap)
            {
                if (fid >= 0f && fid < 0.8f) flap = Mathf.Sin(fid / 0.8f * Mathf.PI) * (0.5f + 0.5f * Mathf.Sin(fid * Tau * 4f));
                flap = Mathf.Max(flap, talkW * (0.45f + 0.55f * Mathf.Sin(t * Tau * 3.2f + _talkPhase)) * 0.8f);
            }
            if (s.Claws)
            {
                if (fid >= 0f && fid < 0.45f)
                {
                    float c = Mathf.Sin(fid / 0.225f * Mathf.PI) * 28f;
                    if (_fidgetSide < 0f) twistL = c; else twistR = c;
                }
                float snap = talkW * Mathf.Sin(t * Tau * 3f + _talkPhase) * 18f;
                twistL += snap; twistR -= snap;
            }
            if (s.Flap) { twistL += flap * 25f; twistR -= flap * 25f; }
            if (_handL) _handL.localRotation = _handL0 * Quaternion.Euler(0f, twistL, 0f);
            if (_handR) _handR.localRotation = _handR0 * Quaternion.Euler(0f, twistR, 0f);

            var hopW = transform.TransformVector(Vector3.up * hop);
            if (_ikL) _ikL.localPosition = _ikL0 + _ikL.parent.InverseTransformVector(_char.TransformVector(HandOffset(-1f, t, talkW * _gestL, eagerW, flap)) + hopW);
            if (_ikR)
            {
                float free = 1f - _busyR;
                var off = _char.TransformVector(HandOffset(1f, t, talkW * _gestR, eagerW, flap) * free) + hopW * free;
                _ikR.localPosition = _ikR0 + _ikR.parent.InverseTransformVector(off);
            }
            if (aw > 0f)
            {
                if (_ikR && act.HasR) _ikR.position = Vector3.Lerp(_ikR.position, act.HandR - _ikR.rotation * _ikROff, aw);
                if (_ikL && act.HasL) _ikL.position = Vector3.Lerp(_ikL.position, act.HandL - _ikL.rotation * _ikLOff, aw);
            }

            // ---- piscar (as vezes duas vezes)
            if (_blink)
            {
                if (t >= _nextBlink)
                {
                    _blinkStart = t;
                    _blink2 = Random.value < 0.18f ? 1f : 0f;
                    _nextBlink = t + Random.Range(2.2f, 5.5f);
                }
                float b = t - _blinkStart, f = 1f;
                if (b < 0.13f) f = 1f - 0.9f * Mathf.Sin(b / 0.13f * Mathf.PI);
                else if (_blink2 > 0f && b > 0.2f && b < 0.33f) f = 1f - 0.9f * Mathf.Sin((b - 0.2f) / 0.13f * Mathf.PI);
                for (int i = 0; i < _eyes.Length; i++)
                {
                    var sc = _eyeScale0[i];
                    sc.z *= f;
                    _eyes[i].localScale = sc;
                }
            }

            // ---- os olhos do jogo miram a partir da cabeca atual (o NPC guardou a posicao do Awake)
            if (_eyes.Length > 0 && FEyePos != null && FEyeFwd != null)
            {
                var c = Vector3.zero;
                foreach (var e in _eyes) c += e.position;
                c /= _eyes.Length;
                var fwd = _eyes[0].parent.rotation * (_eyeRot0 * Vector3.up);
                FEyePos.SetValue(_npc, c - fwd * 0.3f);
                FEyeFwd.SetValue(_npc, fwd);
            }
        }

        /// <summary>Deslocamento de uma mao (espaco do Character, metros antes da escala 1.25). side: -1 esquerda, +1 direita.</summary>
        private Vector3 HandOffset(float side, float t, float gest, float eager, float flap)
        {
            const float Tau = Mathf.PI * 2f;
            var o = Vector3.zero;
            float g = _s.Gesture;
            if (gest > 0f)
            {
                float ph = _talkPhase + (side > 0f ? 0f : 1.7f);
                o += new Vector3(
                    -side * (0.04f + 0.03f * N(t * 1.3f, _seed + side * 3f)),
                    0.15f + 0.05f * Mathf.Sin(t * Tau * 1.7f + ph),
                    0.09f + 0.03f * Mathf.Sin(t * Tau * 0.9f + ph)) * (gest * g);
            }
            if (eager > 0f) o += new Vector3(-side * 0.03f, 0.04f, 0.06f) * eager;
            if (flap > 0f) o += new Vector3(side * 0.11f, 0.07f, -0.01f) * flap;
            return o;
        }

        // ------------------------------------------------------------------ ganchos

        [HarmonyPatch(typeof(NPC), "Start")]
        private static class AttachPatch
        {
            private static void Postfix(NPC __instance)
            {
                try
                {
                    if (__instance && __instance.ID >= 200 && !__instance.GetComponent<NpcLife>())
                        __instance.gameObject.AddComponent<NpcLife>();
                }
                catch (Exception e) { Plugin.L.LogWarning("[npc vida] " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(NPC), nameof(NPC.SetNpcText))]
        private static class TalkPatch
        {
            private static void Prefix(NPC __instance, byte questIndex, byte lineIndex, QuestLineType lineType)
            {
                var life = __instance ? __instance.GetComponent<NpcLife>() : null;
                if (life) life.BeforeTalk(questIndex, lineIndex, lineType);
            }

            private static void Postfix(NPC __instance)
            {
                var life = __instance ? __instance.GetComponent<NpcLife>() : null;
                if (life) life.Talk();
            }
        }

        [HarmonyPatch(typeof(NPC), nameof(NPC.StartEatEffects))]
        private static class EatPatch
        {
            private static void Postfix(NPC __instance)
            {
                var life = __instance ? __instance.GetComponent<NpcLife>() : null;
                if (life) life.Eat();
            }
        }
    }
}
