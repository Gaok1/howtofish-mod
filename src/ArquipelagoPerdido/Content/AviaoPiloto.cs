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

        private static readonly AccessTools.FieldRef<PlayerMovement, Rigidbody> Rig = AccessTools.FieldRefAccess<PlayerMovement, Rigidbody>("_rig");
        private static readonly AccessTools.FieldRef<PlayerMovement, CapsuleCollider> Col = AccessTools.FieldRefAccess<PlayerMovement, CapsuleCollider>("_col");
        private static readonly AccessTools.FieldRef<PlayerCamera, Vector3> Olhar = AccessTools.FieldRefAccess<PlayerCamera, Vector3>("_rot");

        internal static bool Dentro => Lugar >= 0 && Aviao.Instancia;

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
            Plugin.L.LogInfo($"[aviao] {p.name} entrou ({(lugar == 0 ? "piloto" : "passageiro")}), pes {_pes:0.00}");
        }

        internal static void Sair(Vector3 onde, bool mover)
        {
            var p = Player.LocalPlayer;
            int era = Lugar;
            Lugar = -1;
            Terceira = false;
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
            if (rig) rig.isKinematic = false;
            if (mover) mv.Teleport(onde + Vector3.up * _pes, true);
            mv.SetVel(Vector3.zero);
            Plugin.L.LogInfo($"[aviao] {p.name} saiu do aviao em {onde}");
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
                try { Colocar(__instance); } catch { }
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
            float tr = Time.time < _tremerAte ? _tremer : 0f;
            if (a.Estol) tr = Mathf.Max(tr, 0.6f);
            if (a.NaAgua && a.Vel > 8f) tr = Mathf.Max(tr, Mathf.InverseLerp(8f, 25f, a.Vel) * 0.35f);
            var sacode = tr > 0f ? Quaternion.Euler((Mathf.PerlinNoise(Time.time * 23f, 1f) - 0.5f) * 3f * tr, (Mathf.PerlinNoise(Time.time * 19f, 5f) - 0.5f) * 2f * tr, 0f) : Quaternion.identity;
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
            var pil = a.Modelo.Marca("piloto", new Vector3(0, 0.15f, 0.6f));
            var pas = a.Modelo.Marca("passageiro", new Vector3(0, 0.15f, -0.5f));
            go.transform.localPosition = (pil + pas) * 0.5f + Vector3.up * 0.9f;
            go.layer = LayerMask.NameToLayer("Interactable");
            go.tag = "Interactable";
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1.9f, 1.6f, Mathf.Abs(pil.z - pas.z) + 1.8f);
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
            if (_a.Passageiro == AviaoRede.Ninguem) return pt ? "Ir de passageiro" : "Ride as passenger";
            return pt ? "Avião lotado" : "Plane is full";
        }

        internal void Atualizar()
        {
            bool livre = AviaoPiloto.Lugar < 0 && (_a.Piloto == AviaoRede.Ninguem || _a.Passageiro == AviaoRede.Ninguem);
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
            byte lugar = (byte)(_a.Piloto == AviaoRede.Ninguem ? 0 : 1);
            if (lugar == 1 && _a.Passageiro != AviaoRede.Ninguem) return;
            AviaoRede.PedirAssento(lugar, true);
        }
    }
}
