using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Gatling do arpao (1.2.5, melhoria da Oficina). Com o kit comprado (HarpoonWorkshop, bit 7), a tecla G monta e tira
    /// a gatling. Montada, o mesmo arpao vira uma chuva de arpoezinhos:
    ///  - tiro automatico do jogo (_fullAuto) com cadencia pelo giro do tambor: 3 a 8 tiros/s. O tambor gira com o botao
    ///    direito (a mira do jogo, que ja impede correr) ou com o esquerdo; sobe em 0,5 s e desce em 0,8 s;
    ///  - cada arpaozinho vale DmgMul do tiro do arpao, sem marca, corda nem pesca (WeaponPowers); coice x0,15 na
    ///    camera e no modelo, sem empurrar o jogador;
    ///  - a municao e uma esteira de arpoes presa ao arpao (HarpoonBelt), contada no Ammo do jogo (pente de BeltCap).
    ///    R perto de um caixote no chao (HarpoonCrate) engata mais um caixote na esteira; sem caixote, os arpoes soltos
    ///    guardados (HarpoonFeixes). O clipe de recarga do jogo nunca toca com a gatling montada.
    /// Quem manda no "montado" e o anfitriao (HarpoonGatling.Net); cada copia do arpao aplica o estado que chega, com
    /// animacao se for uma troca ao vivo. O giro e simulado em todo lugar e so as viradas (gira/para) viajam.
    /// O estado nao e salvo: ao abrir o mundo o arpao volta desmontado e com o tambor vazio.
    /// </summary>
    internal sealed partial class HarpoonGatling : MonoBehaviour
    {
        internal const float DmgMul = 0.16f, MinRate = 3f, MaxRate = 8f, SpinUp = 0.5f, SpinDown = 0.8f;
        internal const float MountTime = 1.2f, UnmountTime = 1.0f, Spread = 0.8f, RecoilMul = 0.15f, SoundMul = 0.55f;
        private const string ShotSound = "arpao_tiro2";
        /// <summary>Arpoes que cabem na esteira (dois caixotes emendados).</summary>
        internal const int BeltCap = 2 * HarpoonCrate.Size;
        /// <summary>Distancia ate o caixote para engatar com R (m).</summary>
        internal const float ArmReach = 2.5f;

        private static readonly AccessTools.FieldRef<Weapon, bool> FullAuto = AccessTools.FieldRefAccess<Weapon, bool>("_fullAuto");
        private static readonly AccessTools.FieldRef<Weapon, float> Between = AccessTools.FieldRefAccess<Weapon, float>("_timeBetweenShots");
        private static readonly AccessTools.FieldRef<Weapon, float> SpreadOf = AccessTools.FieldRefAccess<Weapon, float>("_spread");
        private static readonly AccessTools.FieldRef<Weapon, int> Knock = AccessTools.FieldRefAccess<Weapon, int>("_recoilKnockback");
        private static readonly AccessTools.FieldRef<Weapon, bool> Reloading = AccessTools.FieldRefAccess<Weapon, bool>("_isReloading");
        private static readonly AccessTools.FieldRef<Weapon, bool> Queued = AccessTools.FieldRefAccess<Weapon, bool>("_queueReload");
        private static readonly AccessTools.FieldRef<Weapon, bool> Refilled = AccessTools.FieldRefAccess<Weapon, bool>("_reloadAmmoRefilled");
        private static readonly AccessTools.FieldRef<Weapon, bool> HoldFire = AccessTools.FieldRefAccess<Weapon, bool>("_holdingFireInput");
        private static readonly AccessTools.FieldRef<Weapon, bool> HoldAds = AccessTools.FieldRefAccess<Weapon, bool>("_holdingAdsInput");
        private static readonly AccessTools.FieldRef<Tool, Animation> Anim = AccessTools.FieldRefAccess<Tool, Animation>("_anim");
        private static readonly AccessTools.FieldRef<Weapon, AudioSequence> FireSeq = AccessTools.FieldRefAccess<Weapon, AudioSequence>("_fireAudioSeq");
        private static readonly Action<Weapon, int> SetAmmo =
            AccessTools.MethodDelegate<Action<Weapon, int>>(AccessTools.PropertySetter(typeof(Weapon), nameof(Weapon.Ammo)));
        private static readonly Action<Weapon> CallReload = AccessTools.MethodDelegate<Action<Weapon>>(AccessTools.Method(typeof(Weapon), "LocalReload"));
        private static readonly Action<Tool> IdleAnim = AccessTools.MethodDelegate<Action<Tool>>(AccessTools.Method(typeof(Tool), "PlayIdleAnim"));

        private static readonly List<HarpoonGatling> Live = new List<HarpoonGatling>();

        [SerializeField] private Item _item;
        [SerializeField] private Weapon _weapon;

        private bool _mounted, _spinOn, _testSpin, _awaiting, _saved, _baseAuto;
        private float _spin, _busyUntil, _awaitT, _noStockT;
        private float _baseBetween, _baseSpread;
        private int _baseKnock, _version = -1, _id = -1;

        internal bool Mounted => _mounted;
        internal bool Busy => Time.time < _busyUntil;
        internal float Spin => _spin;

        internal static HarpoonGatling Of(Item it) => it && it.ID == WeaponPowers.Arpao ? it.GetComponent<HarpoonGatling>() : null;

        internal static bool IsMounted(Item it)
        {
            var g = Of(it);
            return g && g._mounted;
        }

        /// <summary>No prefab do arpao (uma vez, no registro). Os clones herdam.</summary>
        internal static void Setup(Item it)
        {
            var g = it.gameObject.GetComponent<HarpoonGatling>() ?? it.gameObject.AddComponent<HarpoonGatling>();
            g._item = it;
            g._weapon = it as Weapon;
            HarpoonBelt.Setup(it, g);
        }

        private void Awake() => Live.Add(this);

        private void OnDestroy()
        {
            Live.Remove(this);
            Forget(_id);
        }

        private bool LocalOwner
        {
            get
            {
                var h = _weapon ? _weapon.Holder : null;
                return h && h.Owner.IsLocalClient && h.Holding && h.Holding.HeldItem == _item && !_item.IsInInventory;
            }
        }

        // ------------------------------------------------------------------ por quadro

        private void Update()
        {
            if (!_weapon) return;
            if (_item.IsSpawned) _id = _item.ObjectId;
            ApplyState();
            bool owner = LocalOwner;
            if (owner && KeyPressed() && !StallMenu.IsOpen && !PauseManager.IsPaused && !ChatManager.IsTyping) RequestToggle();

            bool want;
            if (owner)
            {
                want = _mounted && !Busy && !Reloading(_weapon) && (_testSpin || HoldAds(_weapon) || HoldFire(_weapon));
                if (want != _spinOn) { _spinOn = want; SendSpin(_id, want); }
            }
            else
            {
                if (_spinOn) { _spinOn = false; SendSpin(_id, false); } // largou o arpao girando
                want = _mounted && RemoteSpin(_id);
            }
            _spin = Mathf.MoveTowards(_spin, want ? 1f : 0f, Time.deltaTime / (want ? SpinUp : SpinDown));
            if (_mounted) Between(_weapon) = 1f / Mathf.Lerp(MinRate, MaxRate, _spin);

            // esteira vazia e o botao apertado: tenta engatar (o jogo so recarrega sozinho quando o ultimo tiro esvazia)
            if (owner && _mounted && !Busy && _weapon.Ammo == 0 && HoldFire(_weapon) && !Reloading(_weapon) && !_awaiting && Time.time > _noStockT)
                CallReload(_weapon);
        }

        private static Key _key = GatlingRules.DefaultKey;
        private static string _keyName;

        /// <summary>A tecla que vale agora (a da config, ou a padrao se a da config for recusada).</summary>
        internal static string KeyName
        {
            get { Refresh(); return _key.ToString(); }
        }

        private static void Refresh()
        {
            var name = Plugin.GatlingKey.Value;
            if (name == _keyName) return;
            _keyName = name;
            _key = GatlingRules.ParseKey(name, out string why);
            if (why != null) Plugin.L.LogWarning($"[gatling] TeclaGatling '{name}' recusada ({why}): usando {_key}");
        }

        private static bool KeyPressed()
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            Refresh();
            return kb[_key].wasPressedThisFrame;
        }

        internal void TestToggle() => RequestToggle();
        internal void TestSpin(bool on) => _testSpin = on;

        private void RequestToggle()
        {
            if (Busy || _id < 0) return;
            if (!_mounted && !HarpoonWorkshop.HasGatling(_item))
            {
                Warn(ModText.Pick("Compre a Gatling de manivela na Oficina do Arpão.", "Buy the Crank Gatling at the Harpoon Workshop."));
                return;
            }
            SendToggle(_id, !_mounted, _mounted ? _weapon.Ammo : 0);
        }

        // ------------------------------------------------------------------ estado (chega do anfitriao)

        private void ApplyState()
        {
            if (_id < 0 || !ClientStates.TryGetValue(_id, out var st) || st.Version == _version) return;
            _version = st.Version;
            // id de rede reaproveitado por outro arpao, sem o kit: ignora
            bool mount = st.Mounted && HarpoonWorkshop.HasGatling(_item);
            if (mount == _mounted) return;
            bool anim = Time.time < st.AnimateUntil;
            if (mount) Mount(st.Drum, anim);
            else Unmount(anim);
        }

        private void Mount(int drum, bool anim)
        {
            if (!_saved)
            {
                _saved = true;
                _baseAuto = FullAuto(_weapon);
                _baseBetween = Between(_weapon);
                _baseSpread = SpreadOf(_weapon);
                _baseKnock = Knock(_weapon);
            }
            CancelReload();
            _mounted = true;
            _angle = 0f; // o GatMount sai da pose guardada: sem o giro antigo por cima
            FullAuto(_weapon) = true;
            SpreadOf(_weapon) = Spread;
            Knock(_weapon) = 0; // a 8 tiros/s, ate 15% do empurrao da sniper arrastava o jogador metros
            SetAmmo(_weapon, Mathf.Clamp(drum, 0, BeltCap));
            Reset(anim ? MountTime : 0f);
            if (anim) PlayClip(HarpoonWorkshop.HasMag(_item) ? "GatMountMag" : "GatMount");
            Plugin.L.LogInfo($"[gatling] {_item.name} #{_id}: montada (esteira {drum}{(anim ? "" : ", sem animacao")})");
        }

        private void Unmount(bool anim)
        {
            CancelReload();
            _mounted = false;
            if (_saved)
            {
                FullAuto(_weapon) = _baseAuto;
                Between(_weapon) = _baseBetween;
                SpreadOf(_weapon) = _baseSpread;
                Knock(_weapon) = _baseKnock;
            }
            SetAmmo(_weapon, _weapon.Attachments.AmmoPerMag); // o arpao recarrega de graca: volta cheio
            Reset(anim ? UnmountTime : 0f);
            if (anim) PlayClip(HarpoonWorkshop.HasMag(_item) ? "GatUnmountMag" : "GatUnmount");
            Plugin.L.LogInfo($"[gatling] {_item.name} #{_id}: desmontada");
        }

        private void Reset(float busy)
        {
            _spin = 0f;
            _awaiting = false;
            _busyUntil = busy > 0f ? Time.time + busy : 0f;
        }

        private void CancelReload()
        {
            if (!Reloading(_weapon) && !Queued(_weapon)) return;
            Reloading(_weapon) = false;
            Queued(_weapon) = false;
            Refilled(_weapon) = true;
            var an = Anim(_weapon);
            if (an && (an.IsPlaying("Reload") || an.IsPlaying("ReloadLast"))) IdleAnim(_weapon);
        }

        private void PlayClip(string name)
        {
            var an = Anim(_weapon);
            if (!an || !an.GetClip(name)) return; // sem a arte ainda: so o tempo de ocupado
            an.Stop();
            an.Play(name);
            PlaySounds(name);
        }

        /// <summary>
        /// Sons do clipe (arpao.anim.json -> WeaponAnims.ExtraSeqs). O jogo so toca as sequencias de Fire/Reload/Inspect;
        /// os clipes da gatling tocam por aqui, em todo cliente (a troca e o engate rodam em todos).
        /// </summary>
        private void PlaySounds(string clip)
        {
            if (!_weapon.Holder || !WeaponAnims.ExtraSeqs.TryGetValue((HarpoonMag.Key, clip), out var seq)) return;
            AudioSequenceManager.CancelAllActiveSequencesFromOwner(_weapon.gameObject);
            AudioSequenceManager.PlayPlayerSequence(seq, _weapon.Holder, _weapon.gameObject);
        }

        // ------------------------------------------------------------------ engate da esteira

        /// <summary>
        /// Dono: o R (e a recarga automatica do jogo) passa por aqui com a gatling montada. Nunca deixa o jogo recarregar:
        /// pede ao anfitriao para engatar o caixote mais perto, ou os arpoes soltos.
        /// </summary>
        private bool GateReload()
        {
            Queued(_weapon) = false; // o Update do jogo tentaria de novo a cada quadro
            if (Busy || _id < 0 || (_awaiting && Time.time - _awaitT < 2f)) return false;
            var p = _weapon.Holder;
            var crate = p ? HarpoonCrate.Nearest(WeaponPowers.OwnerPos(p), ArmReach) : null;
            if (crate)
            {
                if (_weapon.Ammo + HarpoonCrate.Size > BeltCap)
                {
                    Warn(ModText.Pick("A esteira já está comprida: atire antes de emendar outro caixote.", "The belt is already long: shoot before adding another crate."));
                    return false;
                }
                SendArm(_id, crate.ObjectId, _weapon.Ammo);
            }
            else if (HarpoonFeixes.Local > 0 && _weapon.Ammo < BeltCap) SendArm(_id, -1, _weapon.Ammo);
            else
            {
                _noStockT = Time.time + 1f;
                if (_weapon.Ammo == 0)
                    Warn(ModText.Pick("Sem esteira: largue um Caixote de arpões no chão e aperte R perto dele.", "No belt: drop a Harpoon Crate and press R next to it."));
                return false;
            }
            _awaiting = true;
            _awaitT = Time.time;
            return false;
        }

        /// <summary>Todos: a esteira deste arpao agora tem 'count' arpoes (anfitriao confirmou o engate).</summary>
        private void OnBelt(int count, Vector3 anchor, float yaw, bool fromCrate)
        {
            _awaiting = false;
            if (!_mounted) return;
            SetAmmo(_weapon, Mathf.Clamp(count, 0, BeltCap));
            var belt = GetComponent<HarpoonBelt>();
            if (belt) belt.Arm(anchor, yaw, fromCrate);
            PlayArm();
            if (fromCrate) ModSounds.PlayAt("arpao_carretel", anchor, 0.8f);
        }

        private void OnArmFailed(string text)
        {
            _awaiting = false;
            _noStockT = Time.time + 1f;
            if (!string.IsNullOrEmpty(text)) Warn(text);
        }

        private static float _warnT;

        private static void Warn(string text)
        {
            if (Time.time - _warnT < 1.5f) return;
            _warnT = Time.time;
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            ChatManager.ChatMessage(text);
        }

        // ------------------------------------------------------------------ patches

        private static bool Arpao(Weapon w) => w && w.ID == WeaponPowers.Arpao;

        [HarmonyPatch(typeof(Weapon), "Shoot")]
        private static class P_Shoot
        {
            private static bool Prefix(Weapon __instance)
            {
                if (!Arpao(__instance)) return true;
                var g = __instance.GetComponent<HarpoonGatling>();
                return !(g && g.Busy);
            }
        }

        [HarmonyPatch(typeof(Weapon), "LocalReload")]
        private static class P_Reload
        {
            private static bool Prefix(Weapon __instance)
            {
                if (!Arpao(__instance)) return true;
                var g = __instance.GetComponent<HarpoonGatling>();
                if (!g || (!g._mounted && !g.Busy)) return true;
                return g._mounted && g.GateReload();
            }
        }

        [HarmonyPatch(typeof(Weapon), "GetShotDamage")]
        private static class P_Damage
        {
            private static void Postfix(Weapon __instance, ref int __result)
            {
                if (Arpao(__instance) && IsMounted(__instance)) __result = Mathf.Max(1, Mathf.RoundToInt(__result * DmgMul));
            }
        }

        /// <summary>
        /// Sem a sequencia Fire (tiro + ferrolho + recarga do arpao) nem o clipe Fire: o tambor e a manivela giram pelo
        /// codigo. O som de tiro do arpao mora nessa sequencia (o da sniper base e calado em P_MuteBaseFireSound), entao
        /// cada arpaozinho toca o arpao_tiro2 sozinho, a SoundMul do tiro do arpao (o volume da sequencia, 2 na sniper).
        /// Roda em todo cliente, como o efeito de tiro do jogo. Pelo ModSounds: o clipe do mod esta no AudioManager como
        /// "Arq_arpao_tiro2" (sem o prefixo o jogo nao acha e cala).
        /// </summary>
        [HarmonyPatch(typeof(Weapon), "AfterShootEffects")]
        private static class P_ShotFx
        {
            private static bool Prefix(Weapon __instance)
            {
                if (!(Arpao(__instance) && IsMounted(__instance))) return true;
                var holder = __instance.Holder;
                if (holder)
                {
                    var seq = FireSeq(__instance);
                    float vol = (seq != null ? seq.Volume : 1f) * SoundMul * (holder.Owner.IsLocalClient ? 1f : 0.9f);
                    ModSounds.PlayPlayer(ShotSound, holder, vol, AudioDistance.Long, variation: true);
                }
                return false;
            }
        }

        private static bool Scaled(Attachments a)
        {
            var w = a ? a.Weapon : null;
            return Arpao(w) && IsMounted(w);
        }

        [HarmonyPatch(typeof(Attachments), nameof(Attachments.ScreenRecoilAmount), MethodType.Getter)]
        private static class P_ScreenRecoil
        {
            private static void Postfix(Attachments __instance, ref Vector2 __result) { if (Scaled(__instance)) __result *= RecoilMul; }
        }

        [HarmonyPatch(typeof(Attachments), nameof(Attachments.ModelRecoilPos), MethodType.Getter)]
        private static class P_ModelRecoilPos
        {
            private static void Postfix(Attachments __instance, ref Vector3 __result) { if (Scaled(__instance)) __result *= RecoilMul; }
        }

        [HarmonyPatch(typeof(Attachments), nameof(Attachments.ModelRecoilRot), MethodType.Getter)]
        private static class P_ModelRecoilRot
        {
            private static void Postfix(Attachments __instance, ref Vector2 __result) { if (Scaled(__instance)) __result *= RecoilMul; }
        }

        [HarmonyPatch(typeof(Attachments), nameof(Attachments.WeaponRecoilMulti), MethodType.Getter)]
        private static class P_WeaponRecoil
        {
            private static void Postfix(Attachments __instance, ref float __result) { if (Scaled(__instance)) __result *= RecoilMul; }
        }
    }
}
