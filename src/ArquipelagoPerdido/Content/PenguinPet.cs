using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ArquipelagoPerdido.Content
{
    internal sealed class PenguinPet : MonoBehaviour
    {
        internal bool Tamed;
        internal ulong Owner;
        internal string PetName = "";
        private TextMeshPro tag;
        private float nextTag;
        internal Player Leader => Tamed ? PlayerManager.Players.FirstOrDefault(p => p && !p.IsDeinitializing && p.SteamID == Owner) : null;

        private void LateUpdate()
        {
            if (!Tamed) { if (tag) tag.gameObject.SetActive(false); return; }
            var life = GetComponent<PenguinLife>();
            if (Time.unscaledTime >= nextTag)
            {
                nextTag = Time.unscaledTime + .25f;
                if (!tag && GameUi.Ready)
                {
                    tag = GameUi.WorldText(transform, "", 2.4f, Color.white);
                    tag.richText = false;
                }
                if (tag)
                {
                    tag.text = string.IsNullOrEmpty(PetName) ? "Pinguim" : PetName;
                    tag.gameObject.SetActive(life && !life.IsHeld);
                }
            }
            if (tag && tag.gameObject.activeSelf)
            {
                tag.transform.position = transform.position + Vector3.up * .7f;
                var cam = Player.LocalPlayer ? Player.LocalPlayer.CurCam : Camera.main;
                if (cam) tag.transform.rotation = cam.transform.rotation;
            }
        }
    }

    internal static class PenguinTaming
    {
        internal const int NameService = 110;
        private static NetworkManager net;
        private static float nextSync;
        private static string hint;
        private static readonly Dictionary<int, float> feedTimes = new Dictionary<int, float>();
        private struct Request : IBroadcast { public int Penguin, Fish; public bool Rename; public string Name; }
        private struct State : IBroadcast { public int Penguin; public bool Tamed; public ulong Owner; public string Name; }
        private struct Reply : IBroadcast { public string Text; public int Penguin; public bool NameMenu; }
        private static string T(string pt, string en) => ModText.Pick(pt, en);
        internal static bool Ready => Server.Instance && Server.Instance.IsServerInitialized;
        // Geometric expectation: 1 / p, from 15 fish at the low end to 10 at the high end.
        // 1.2.0: peixes da Geleira valem ~5x mais; a meia-chance foi de 700 para 3500 para manter os mesmos 10-15 peixes em media
        internal static float Chance(int worth) => 1f / 15f + (1f / 10f - 1f / 15f) * (Math.Max(0, worth) / (Math.Max(0, worth) + 3500f));
        // 1.2.3: qualquer peixe da Geleira (os novos tambem), menos a Coruja
        internal static bool IceFish(Item fish) => fish && ModContent.ById(fish.ID) is CreatureDef d && d.IslandIndex == 1 && d.Boss != BossType.Boss &&
                                                   fish.Creature && fish.Creature.IsDead && !fish.DeadPlayer;
        internal static PenguinLife Find(int id) => PenguinLife.All.FirstOrDefault(p => p && p.Item && p.Item.ObjectId == id);
        internal static PenguinPet Pet(PenguinLife life) => life.GetComponent<PenguinPet>() ?? life.gameObject.AddComponent<PenguinPet>();

        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class Register
        {
            private static void Postfix(NetworkManager ____netMan)
            {
                net = ____netMan;
                feedTimes.Clear(); nextSync = 0f;
                GenericWriter<Request>.SetWrite((w, m) => { w.WriteInt32(m.Penguin); w.WriteInt32(m.Fish); w.WriteBoolean(m.Rename); w.WriteString(m.Name); });
                GenericReader<Request>.SetRead(r => new Request { Penguin = r.ReadInt32(), Fish = r.ReadInt32(), Rename = r.ReadBoolean(), Name = r.ReadStringAllocated() });
                GenericWriter<State>.SetWrite((w, m) => { w.WriteInt32(m.Penguin); w.WriteBoolean(m.Tamed); w.WriteUInt64(m.Owner); w.WriteString(m.Name); });
                GenericReader<State>.SetRead(r => new State { Penguin = r.ReadInt32(), Tamed = r.ReadBoolean(), Owner = r.ReadUInt64(), Name = r.ReadStringAllocated() });
                GenericWriter<Reply>.SetWrite((w, m) => { w.WriteString(m.Text); w.WriteInt32(m.Penguin); w.WriteBoolean(m.NameMenu); });
                GenericReader<Reply>.SetRead(r => new Reply { Text = r.ReadStringAllocated(), Penguin = r.ReadInt32(), NameMenu = r.ReadBoolean() });
                net.ServerManager.RegisterBroadcast<Request>(Receive);
                net.ClientManager.RegisterBroadcast<State>(ReceiveState);
                net.ClientManager.RegisterBroadcast<Reply>(ReceiveReply);
            }
        }

        [HarmonyPatch(typeof(ConnectionManager), "OnDestroy")]
        private static class Unregister
        {
            private static void Prefix(NetworkManager ____netMan)
            {
                if (!____netMan) return;
                ____netMan.ServerManager.UnregisterBroadcast<Request>(Receive);
                ____netMan.ClientManager.UnregisterBroadcast<State>(ReceiveState);
                ____netMan.ClientManager.UnregisterBroadcast<Reply>(ReceiveReply);
                net = null; feedTimes.Clear(); HideHint();
            }
        }

        private static void Tell(Player p, string text, PenguinLife life = null, bool menu = false) =>
            net.ServerManager.Broadcast(p.Owner, new Reply { Text = text, Penguin = life ? life.Item.ObjectId : -1, NameMenu = menu });
        private static void ReceiveReply(Reply msg, Channel channel)
        {
            if (!string.IsNullOrEmpty(msg.Text)) ChatManager.ChatMessage(msg.Text);
            if (msg.NameMenu) OpenName(msg.Penguin);
        }
        private static void ReceiveState(State msg, Channel channel)
        {
            if (Ready) return; // The host already owns the authoritative state.
            var life = Find(msg.Penguin);
            if (!life) return; // A complete snapshot is sent again every second, including on late join.
            var pet = Pet(life); pet.Tamed = msg.Tamed; pet.Owner = msg.Owner; pet.PetName = msg.Name ?? "";
        }
        private static void Sync(PenguinLife life)
        {
            var pet = life.GetComponent<PenguinPet>();
            net.ServerManager.Broadcast(new State { Penguin = life.Item.ObjectId, Tamed = pet && pet.Tamed, Owner = pet ? pet.Owner : 0, Name = pet ? pet.PetName : "" });
        }

        private static void Receive(NetworkConnection sender, Request msg, Channel channel)
        {
            if (!Ready || IslandManager.IsLoading) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == sender);
            var life = Find(msg.Penguin);
            if (!p || !p.Transform || p.IsDeinitializing || p.Dying.IsDead || !life || !life.Item || life.Item.IsDestroying || life.Item.IsDeinitializing) return;
            if (msg.Rename)
            {
                if (!Rename(p, life, msg.Name)) { Tell(p, T("Escolha um nome de 1 a 24 caracteres.", "Choose a name of 1 to 24 characters.")); return; }
                Sync(life);
                Tell(p, T($"{Pet(life).PetName} agora segue você!", $"{Pet(life).PetName} now follows you!"));
                return;
            }
            var pet = life.GetComponent<PenguinPet>();
            if (pet && pet.Tamed)
            {
                if (pet.Owner == p.SteamID) Tell(p, "", life, true);
                else Tell(p, T("Esse pinguim já tem dono.", "This penguin already has an owner."));
                return;
            }
            if (feedTimes.TryGetValue(sender.ClientId, out float at) && Time.unscaledTime - at < .75f) return;
            feedTimes[sender.ClientId] = Time.unscaledTime;
            var fish = p.Holding.HeldItem;
            if (!fish || fish.ObjectId != msg.Fish) return;
            int outcome = Feed(p, life, fish, UnityEngine.Random.value);
            if (outcome < 0) { Tell(p, T("Aproxime-se com um peixe abatido da Geleira na mão.", "Come closer with a dead Glacier fish in your hand.")); return; }
            if (outcome == 0) Tell(p, T("Ele comeu o peixe, mas ainda não confia em você.", "It ate the fish, but still doesn't trust you."));
            else { Sync(life); Tell(p, T("Ele gostou de você! Escolha um nome.", "It likes you! Choose a name."), life, true); }
        }

        // Returns -1 rejected, 0 ate but stayed wild, 1 tamed. The random roll is always chosen by the server.
        internal static int Feed(Player p, PenguinLife life, Item fish, float roll)
        {
            if (!Ready || IslandManager.IsLoading || !p || !p.Transform || p.Dying.IsDead || !life || !life.Item || life.IsHeld ||
                life.Item.IsDestroying || life.Item.IsDeinitializing || !life.Item.IsInteractable ||
                Vector3.Distance(p.Transform.position, life.transform.position) > 3.8f ||
                !IceFish(fish) || fish.IsDestroying || fish.IsDeinitializing || !fish.IsInteractable || fish.TotalWorth <= 0 ||
                p.Holding.HeldItem != fish || fish.SyncedHolder != p ||
                Physics.Linecast(p.Transform.position + Vector3.up, life.EyePos, GameInfo.LevelLayer)) return -1;
            var pet = Pet(life);
            if (pet.Tamed) return -1;
            float chance = Chance(fish.TotalWorth);
            fish.DestroyItem(3);
            if (roll >= chance) return 0;
            pet.Tamed = true; pet.Owner = p.SteamID; pet.PetName = "";
            return 1;
        }

        internal static string CleanName(string name)
        {
            if (name == null || name.Length > 96) return "";
            name = new string(name.Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return name.Length > 0 && name.Length <= 24 ? name : "";
        }
        internal static bool Rename(Player p, PenguinLife life, string name)
        {
            if (!Ready || !p || !life) return false;
            var pet = life.GetComponent<PenguinPet>();
            name = CleanName(name);
            if (!pet || !pet.Tamed || pet.Owner != p.SteamID || name.Length == 0) return false;
            pet.PetName = name;
            return true;
        }

        internal static TMP_InputField NameInput;
        private static int nameSubmittedFrame = -10;
        [HarmonyPatch(typeof(ChatManager), "Update")]
        private static class NameTyping
        {
            private static bool Prefix() => !(StallMenu.IsOpen && StallMenu.Service == NameService) && Time.frameCount > nameSubmittedFrame + 1;
        }
        internal static void Offer(PenguinLife life)
        {
            var p = Player.LocalPlayer;
            if (!net || !p || !life) return;
            var fish = p.Holding.HeldItem;
            net.ClientManager.Broadcast(new Request { Penguin = life.Item.ObjectId, Fish = fish ? fish.ObjectId : -1, Name = "" });
        }
        internal static void OpenName(int id)
        {
            var life = Find(id);
            if (!life || !Player.LocalPlayer || !GameUi.Ready) return;
            var pet = life.GetComponent<PenguinPet>();
            if (pet && pet.Tamed && pet.Owner != Player.LocalPlayer.SteamID) return;
            Action save = () =>
            {
                var name = NameInput ? CleanName(NameInput.text) : "";
                if (name.Length == 0) { StallMenu.SetStatus(T("Digite um nome de até 24 caracteres.", "Enter a name of up to 24 characters."), true); return; }
                net.ClientManager.Broadcast(new Request { Penguin = id, Rename = true, Name = name });
                nameSubmittedFrame = Time.frameCount;
                StallMenu.Close();
            };
            StallMenu.Show(null, NameService, T("Nome do pinguim", "Penguin name"), () => "",
                new List<(Func<string>, Action)> { (() => T("Confirmar", "Confirm"), save) });
            var parent = StallMenu.Content;
            if (!parent) return;
            var box = new GameObject("Nome", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            box.transform.SetParent(parent, false); box.transform.SetSiblingIndex(2);
            box.GetComponent<Image>().color = new Color(0, 0, 0, .5f);
            var layout = box.GetComponent<LayoutElement>(); layout.preferredWidth = 470; layout.preferredHeight = 64;
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(box.transform, false); viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one; viewport.offsetMin = new Vector2(16, 8); viewport.offsetMax = new Vector2(-16, -8);
            var text = GameUi.Body(viewport, "", 30); text.richText = false; text.alignment = TextAlignmentOptions.MidlineLeft;
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one; text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            NameInput = box.AddComponent<TMP_InputField>(); NameInput.textViewport = viewport; NameInput.textComponent = text;
            NameInput.targetGraphic = box.GetComponent<Image>();
            NameInput.characterLimit = 24; NameInput.lineType = TMP_InputField.LineType.SingleLine;
            NameInput.text = pet ? pet.PetName : ""; NameInput.onSubmit.AddListener(_ => save());
            NameInput.onValueChanged.AddListener(_ => StallMenu.SetStatus("", false));
            NameInput.ActivateInputField(); NameInput.Select();
        }

        private static PenguinLife LookAt(Player p)
        {
            if (!p.CamObject) return null;
            return PenguinLife.All.Where(l => l && l.Item && !l.Item.IsDestroying && !l.IsHeld &&
                Vector3.Distance(p.Transform.position, l.transform.position) <= 3.5f &&
                Vector3.Dot(p.CamObject.forward, (l.EyePos - p.CamObject.position).normalized) > .94f &&
                !Physics.Linecast(p.CamObject.position, l.EyePos, GameInfo.LevelLayer))
                .OrderBy(l => Vector3.Angle(p.CamObject.forward, l.EyePos - p.CamObject.position)).FirstOrDefault();
        }
        private static void HideHint() { if (hint != null) PlayerUI.HideLookAtText(hint); hint = null; }
        internal static void Tick()
        {
            if (!net) return;
            if (Ready && Time.unscaledTime >= nextSync)
            {
                nextSync = Time.unscaledTime + 1f;
                foreach (var life in PenguinLife.All.ToArray()) if (life && life.Item && life.Item.IsServerInitialized && !life.Item.IsDestroying) Sync(life);
            }
            var p = Player.LocalPlayer;
            if (!p || !p.Transform || p.Dying.IsDead || IslandManager.IsLoading || StallMenu.IsOpen || PauseManager.IsPaused || ChatManager.IsTyping)
            { HideHint(); return; }
            var lifeTarget = LookAt(p);
            if (!lifeTarget) { HideHint(); return; }
            var pet = lifeTarget.GetComponent<PenguinPet>();
            string line = pet && pet.Tamed ? (pet.Owner == p.SteamID ? T("F7 · Dar nome", "F7 · Name") : "") : T("F7 · Oferecer peixe da Geleira", "F7 · Offer a Glacier fish");
            if (line.Length == 0) { HideHint(); return; }
            hint = (pet && !string.IsNullOrEmpty(pet.PetName) ? pet.PetName : T("Pinguim", "Penguin")) + "\n" + line;
            PlayerUI.SetLookAtText(hint, lifeTarget.transform);
            if (Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame)
            {
                Offer(lifeTarget);
            }
        }

        [HarmonyPatch(typeof(Item), nameof(Item.GetName))]
        private static class NamedItem
        {
            private static void Postfix(Item __instance, ref string __result)
            {
                if (__instance.ID != Penguins.Id) return;
                var pet = __instance.GetComponent<PenguinPet>();
                if (pet && pet.Tamed && !string.IsNullOrEmpty(pet.PetName)) __result = pet.PetName;
            }
        }
    }
}
