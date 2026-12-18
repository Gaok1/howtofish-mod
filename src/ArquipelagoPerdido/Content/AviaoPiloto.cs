using System;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// O jogador local dentro do aviao. Como no barco do jogo (PlayerMovement.SetDriver), o corpo fica cinematico e e
    /// posto no assento a cada passo; aqui o movimento normal (andar, pular, pegar item) fica desligado. A camera em
    /// primeira pessoa e presa ao aviao: o olhar do mouse vira relativo ao cockpit (inclina e rola junto). C troca por
    /// uma camera de fora que orbita o aviao.
    /// </summary>
    internal static class AviaoPiloto
    {
        internal static int Lugar = -1;   // -1 fora, 0 piloto, 1 passageiro
        internal static bool Terceira;
        internal static float DicasAte;
        private static float _pes = 0.9f, _entrouT, _tremer, _tremerAte;
        private static Vector3 _entrouDe;
        private static Vector3 _camSuave;
        private static bool _camIniciada;
        private static RigidbodyInterpolation _interpAntes;

        private static readonly AccessTools.FieldRef<PlayerMovement, Rigidbody> Rig = AccessTools.FieldRefAccess<PlayerMovement, Rigidbody>("_rig");
        private static readonly AccessTools.FieldRef<PlayerMovement, CapsuleCollider> Col = AccessTools.FieldRefAccess<PlayerMovement, CapsuleCollider>("_col");
        private static readonly AccessTools.FieldRef<PlayerCamera, Vector3> Olhar = AccessTools.FieldRefAccess<PlayerCamera, Vector3>("_rot");

        internal static bool Dentro => Lugar >= 0 && Aviao.Instancia;

        /// <summary>Olhar do mouse relativo ao aviao (o mesmo da camera de dentro).</summary>
        internal static Quaternion OlharRelativo()
        {
            var p = Player.LocalPlayer;
            if (!p || !p.Camera) return Quaternion.identity;
            var o = Olhar(p.Camera);
            return Quaternion.Euler(Mathf.Clamp(o.x, -80f, 80f), Mathf.Clamp(Mathf.DeltaAngle(0f, o.y), -165f, 165f), 0f);
        }

        internal static void Dicas() => DicasAte = Time.time + 14f;

        internal static void Aviso(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return;
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            ChatManager.ChatMessage(texto);
        }

        internal static void Tremer(float s)
        {
            _tremer = Mathf.Max(_tremer, 1f);
            _tremerAte = Time.time + s;
        }

        internal static void TrocarCamera()
        {
            Terceira = !Terceira;
            _camIniciada = false;
            var p = Player.LocalPlayer;
            // de fora: as maos (as mesmas do corpo) ficam visiveis no manche quando o corpo aparece; o item preso na
            // camera continua escondido
            MaosVisiveis(p ? p.Camera : null, !Terceira, AviaoCorpo.CorpoPecas == 0);
            AviaoCorpo.Atualizar();
        }

        internal static void Entrar(int lugar)
        {
            var p = Player.LocalPlayer;
            var a = Aviao.Instancia;
            if (!p || !a) return;
            var mv = p.Movement;
            var rig = Rig(mv);
            var col = Col(mv);
            _pes = col ? col.height * 0.5f * Mathf.Abs(col.transform.lossyScale.y) : 0.9f;
            mv.SetBoat(false);
            if (rig)
            {
                if (!rig.isKinematic) rig.linearVelocity = Vector3.zero;
                rig.isKinematic = true;
                _interpAntes = rig.interpolation;
                rig.interpolation = RigidbodyInterpolation.None;
                _entrouDe = rig.position;
            }
            _entrouT = Time.time;
            // o olhar passa a ser relativo ao aviao (sem tranco na tela)
            var cam = p.Camera;
            if (cam)
            {
                ref var olhar = ref Olhar(cam);
                float yaw = a.transform.eulerAngles.y;
                olhar.y = Mathf.DeltaAngle(yaw, olhar.y);
            }
            Lugar = lugar;
            Terceira = false;
            _camIniciada = false;
            Plugin.L.LogInfo($"[aviao] {p.name} entrou (lugar {lugar}), pes {_pes:0.00}, fixedDt {Time.fixedDeltaTime:0.000}");
        }

        internal static void Sair(Vector3 onde, bool mover)
        {
            var p = Player.LocalPlayer;
            int era = Lugar;
            Lugar = -1;
            Terceira = false;
            MaosVisiveis(null, true);
            AviaoCorpo.Atualizar();
            if (!p || era < 0) return;
            var mv = p.Movement;
            var rig = Rig(mv);
            var cam = p.Camera;
            if (cam && Aviao.Instancia)
            {
                ref var olhar = ref Olhar(cam);
                olhar.y = Aviao.Instancia.transform.eulerAngles.y + olhar.y;
            }
            else if (cam) Olhar(cam).y = cam.CamTransform.eulerAngles.y;
            if (rig) { rig.isKinematic = false; rig.interpolation = _interpAntes; }
            if (mover) mv.Teleport(onde + Vector3.up * _pes, true);
            mv.SetVel(Vector3.zero);
            Plugin.L.LogInfo($"[aviao] {p.name} saiu do aviao em {onde}");
        }

        /// <summary>
        /// Batida: quem estava dentro e jogado para fora no lugar do acidente e leva o tranco (dano pela velocidade
        /// do impacto: devagar so assusta, rapido pode matar). O aviao ja foi rebocado pelo Helio para a ilha mais perto.
        /// </summary>
        /// <summary>Teste: batida sem tirar vida do jogador.</summary>
        internal static bool QaSemDano;

        internal static void Ejetar(Vector3 onde, byte forca)
        {
            var p = Player.LocalPlayer;
            if (!p) { Lugar = -1; return; }
            float agua = WaterManager.GetWaterHeight(onde);
            var pt = onde + Vector3.up * 1.2f;
            if (pt.y < agua + 0.5f) pt.y = agua + 0.5f;
            Sair(pt, true);
            int dano = QaSemDano ? 0 : Mathf.Clamp(Mathf.RoundToInt((forca - 8f) * 4.5f), 0, 150);
            if (dano > 0 && Server.Instance) Server.Instance.HitPlayer(p, dano, Vector3.up * 4f, onde, 0);
            Tremer(1.2f);
            Plugin.L.LogInfo($"[aviao] ejetado na batida ({forca} m/s): dano {dano}");
        }

        /// <summary>Onde o corpo fica (posicao do rigidbody) no assento.</summary>
        private static Vector3 PosicaoCorpo()
        {
            var a = Aviao.Instancia;
            var pes = a.Assento(Lugar);
            var alvo = pes + a.VisRot * Vector3.up * _pes;
            // entrada: desliza do lugar de onde veio ate o assento em 0,4 s
            float k = Mathf.Clamp01((Time.time - _entrouT) / 0.4f);
            return k < 1f ? Vector3.Lerp(_entrouDe, alvo, k * k * (3f - 2f * k)) : alvo;
        }

        private static void Colocar(PlayerMovement mv)
        {
            var rig = Rig(mv);
            if (!rig) return;
            if (!rig.isKinematic) rig.isKinematic = true;
            var pos = PosicaoCorpo();
            rig.position = pos;
            rig.transform.position = pos;
        }

        private static bool Local(PlayerMovement mv) => Player.LocalPlayer && mv == Player.LocalPlayer.Movement;

        // ------------------------------------------------------------------ ganchos

        [HarmonyPatch(typeof(PlayerMovement), "FixedUpdate")]
        private static class SemAndar
        {
            private static bool Prefix(PlayerMovement __instance)
            {
                if (!Dentro || !Local(__instance)) return true;
                try
                {
                    Colocar(__instance);
                    Player.LocalPlayer.Camera.SetMoveValues(0f, 0f, 0f);
                }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] corpo: " + e.Message); }
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayerMovement), "LateUpdate")]
        private static class NoAssento
        {
            private static void Postfix(PlayerMovement __instance)
            {
                if (!Dentro || !Local(__instance)) return;
                try
                {
                    Colocar(__instance);
                    var cam = Player.LocalPlayer.Camera;
                    if (cam) Posicionar(cam);
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerMovement), "JumpInput")]
        private static class SemPular
        {
            private static bool Prefix() => !Dentro;
        }

        /// <summary>E (pegar/interagir) nao faz nada dentro do aviao (o E e o pedal direito).</summary>
        [HarmonyPatch(typeof(PlayerHolding), "PickUpInput")]
        private static class SemPegar
        {
            private static bool Prefix() => !Dentro;
        }

        /// <summary>
        /// Sentado no aviao nao se tira item do inventario nem se usa item (clique): a arma na mao aparecia "em
        /// primeira pessoa" na camera de fora (o modelo da mao e filho da camera do jogador).
        /// </summary>
        [HarmonyPatch]
        private static class SemItem
        {
            private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var n in new[] { "SelectSlotInput", "ScrollSlotInput", "DeselectSlotInput" })
                {
                    var m = AccessTools.Method(typeof(PlayerInventory), n);
                    if (m != null) yield return m;
                }
                foreach (var n in new[] { "PrimaryInput", "SecondaryInput" })
                {
                    var m = AccessTools.Method(typeof(PlayerHolding), n);
                    if (m != null) yield return m;
                }
                // o soco tem a propria tecla (o jogo so bloqueia para quem pilota o barco)
                var soco = AccessTools.Method(typeof(PlayerPunching), "PunchInput");
                if (soco != null) yield return soco;
            }

            private static bool Prefix() => !Dentro;
        }

        private static readonly System.Collections.Generic.List<Renderer> _escondidos = new System.Collections.Generic.List<Renderer>();

        /// <summary>Na camera de fora, as maos/arma presas na camera ficam escondidas (voltam na de dentro).</summary>
        private static void MaosVisiveis(PlayerCamera cam, bool visiveis, bool tambemMaos = true)
        {
            if (visiveis)
            {
                foreach (var r in _escondidos) if (r) r.enabled = true;
                _escondidos.Clear();
                return;
            }
            if (!cam) return;
            foreach (var r in cam.CamTransform.GetComponentsInChildren<Renderer>(false))
                if (r.enabled) { r.enabled = false; _escondidos.Add(r); }
            // as maos de primeira pessoa nao sao filhas da camera
            var maos = Player.LocalPlayer ? Player.LocalPlayer.Hands : null;
            if (maos && tambemMaos)
                foreach (var nome in new[] { "_handModelRight", "_handModelLeft" })
                {
                    var r = R.Get<Renderer>(typeof(PlayerHands), maos, nome);
                    if (r && r.enabled) { r.enabled = false; _escondidos.Add(r); }
                }
        }

        [HarmonyPatch(typeof(PlayerCamera), "SetCamPosRot")]
        private static class Camera
        {
            private static void Postfix(PlayerCamera __instance)
            {
                if (!Dentro || !Player.LocalPlayer || __instance != Player.LocalPlayer.Camera) return;
                try { Posicionar(__instance); }
                catch (Exception e) { Plugin.L.LogWarning("[aviao] camera: " + e.Message); }
            }
        }

        private static void Posicionar(PlayerCamera cam)
        {
            var a = Aviao.Instancia;
            var (o, r) = a.PoseVisual();
            ref var olhar = ref Olhar(cam);
            if (!Terceira) olhar.y = Mathf.Clamp(Mathf.DeltaAngle(0f, olhar.y), -165f, 165f);
            var t = cam.CamTransform;
            // tremor: estol, batida, agua batendo no casco
            // tremor so no estol e na batida: lento e pequeno (o resto do balanco ja vem da fisica do aviao)
            float tr = Time.time < _tremerAte ? _tremer * Mathf.Clamp01((_tremerAte - Time.time) / 0.5f) : 0f;
            if (a.Estol) tr = Mathf.Max(tr, 0.5f);
            var sacode = tr > 0f ? Quaternion.Euler((Mathf.PerlinNoise(Time.time * 6f, 1f) - 0.5f) * 1.6f * tr, (Mathf.PerlinNoise(Time.time * 5f, 5f) - 0.5f) * 1f * tr, 0f) : Quaternion.identity;
            if (!Terceira)
            {
                var corpo = PosicaoCorpo();
                t.position = corpo + r * Vector3.up * cam.CamHeight;
                t.rotation = r * Quaternion.Euler(olhar.x, olhar.y, 0f) * sacode;
                return;
            }
            // de fora: orbita o aviao com o mouse, atras e acima
            var foco = o + Vector3.up * 2f;
            var rumo = Quaternion.Euler(0f, a.transform.eulerAngles.y, 0f);
            var orbita = rumo * Quaternion.Euler(Mathf.Clamp(olhar.x + 14f, -10f, 80f), olhar.y, 0f);
            var alvo = foco + orbita * new Vector3(0f, 0f, -15f);
            float agua = WaterManager.GetWaterHeight(alvo);
            if (alvo.y < agua + 1f) alvo.y = agua + 1f;
            if (!_camIniciada) { _camSuave = alvo; _camIniciada = true; }
            _camSuave = Vector3.Lerp(_camSuave, alvo, 1f - Mathf.Exp(-10f * Time.deltaTime));
            t.position = _camSuave;
            t.rotation = Quaternion.LookRotation(foco - _camSuave, Vector3.up) * sacode;
        }
    }

    /// <summary>Embarque: olhar para o cockpit mostra "Pilotar [E]" (ou "Ir de passageiro"); E pede o assento ao anfitriao.</summary>
    internal sealed class AviaoEmbarque : Interactable
    {
        private Aviao _a;
        private string _texto;
        private BoxCollider _caixa;

        internal static AviaoEmbarque Criar(Aviao a)
        {
            var go = new GameObject("ArqAviaoEmbarque");
            go.SetActive(false);
            go.transform.SetParent(a.transform, false);
            var b = new Bounds(a.AssentoLocal(0), Vector3.zero);
            for (int i = 1; i < AviaoRede.Lugares; i++) b.Encapsulate(a.AssentoLocal(i));
            go.transform.localPosition = b.center + Vector3.up * 0.9f;
            go.layer = LayerMask.NameToLayer("Interactable");
            go.tag = "Interactable";
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Mathf.Max(1.9f, b.size.x + 1.2f), 1.6f, b.size.z + 1.8f);
            var e = go.AddComponent<AviaoEmbarque>();
            e._a = a;
            e._caixa = box;
            R.Set(typeof(Interactable), e, "_interactCol", box);
            R.Set(typeof(Interactable), e, "_modelsToOutline", new GameObject[0]);
            R.Set(typeof(Interactable), e, "_textTarget", go.transform);
            go.SetActive(true);
            return e;
        }

        public override bool InteractableWhenHoldingItem => true;

        private string Texto()
        {
            bool pt = ModText.IsPortuguese;
            if (_a.Piloto == AviaoRede.Ninguem) return pt ? "Pilotar o avião" : "Fly the plane";
            int livres = AviaoRede.Lugares - _a.Ocupantes;
            if (livres > 0) return pt ? $"Embarcar ({livres} lugar{(livres > 1 ? "es" : "")})" : $"Board ({livres} seat{(livres > 1 ? "s" : "")} left)";
            return pt ? "Avião lotado" : "Plane is full";
        }

        internal void Atualizar()
        {
            bool livre = AviaoPiloto.Lugar < 0 && _a.Ocupantes < AviaoRede.Lugares;
            if (_caixa && _caixa.enabled != livre) _caixa.enabled = livre;
        }

        public override void Hover()
        {
            if (!_isHovering)
            {
                _texto = Texto() + "\n" + SpriteManager.GetPickUpInput();
                PlayerUI.SetLookAtText(_texto, TextTarget);
            }
            base.Hover();
        }

        public override void UnHover()
        {
            PlayerUI.HideLookAtText(_texto);
            base.UnHover();
        }

        public override void Interact(Player player)
        {
            base.Interact(player);
            PlayerUI.HideLookAtText(_texto);
            if (AviaoPiloto.Lugar >= 0) return;
            if (player.Holding && player.Holding.HeldItem)
            {
                AviaoPiloto.Aviso(ModText.Pick("Guarde o que está na mão para entrar no avião.", "Put away what you're holding to board the plane."));
                return;
            }
            if (BoatManager.Boat && BoatManager.Boat.Driver == player) return;
            if (_a.Ocupantes >= AviaoRede.Lugares) return;
            AviaoRede.PedirAssento(AviaoRede.Qualquer, true);
        }
    }
}
