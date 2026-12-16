using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Oficina do Arpao (1.2.1): tres melhorias proprias do arpao, com tres niveis cada, compradas numa bancada na
    /// armaria das ilhas do mod (menu no estilo do jogo, como as bancas da vila).
    ///
    /// Os niveis moram NO ARPAO, como os upgrades do jogo: no SyncVar da aljava (Attachments._syncedQuiverIndex), que o
    /// jogo sincroniza e salva com o item e so le em arcos (o arpao nao usa aljava). Dois bits por melhoria.
    /// A compra vai ao anfitriao (broadcast), que confere o arpao na mao, cobra do bolso e grava o novo nivel.
    /// 1.2.3: quarta melhoria, o Carregador de mola (um nivel so, nos dois bits que sobravam): pente de 4 arpoes, culatra
    /// aberta e ferrolho (HarpoonMag). O tiro com municao ja alimenta o proximo; encher o carregador vazio demora.
    /// 1.2.5: quinta, a Gatling de manivela (HarpoonGatling), tambem de um nivel. Carregador e gatling dividem os dois
    /// bits de cima: carregador no bit 6 (os saves da 1.2.3 gravaram ali o nivel 1) e gatling no bit 7.
    /// </summary>
    internal static class HarpoonWorkshop
    {
        internal enum Up { Corda = 0, Farpa = 1, Carretel = 2, Carregador = 3, Gatling = 4 }
        internal const int Max = 3;
        internal const int MagSize = 4;

        internal static readonly string[] Names = { "Corda reforçada", "Farpa serrilhada", "Carretel rápido", "Carregador de mola", "Gatling de manivela" };
        internal static readonly int[][] Costs = { new[] { 6000, 12000, 20000 }, new[] { 8000, 15000, 25000 }, new[] { 7000, 14000, 22000 }, new[] { 30000 }, new[] { 35000 } };

        internal static int MaxOf(Up u) => Costs[(int)u].Length;

        /// <summary>Arpao com o carregador de mola comprado.</summary>
        internal static bool HasMag(Item it) => Level(it, Up.Carregador) > 0;

        /// <summary>Arpao com o kit da gatling comprado.</summary>
        internal static bool HasGatling(Item it) => Level(it, Up.Gatling) > 0;

        /// <summary>Posicao e mascara dos bits de cada melhoria no campo da aljava.</summary>
        private static (int shift, int mask) Bits(Up u) =>
            u == Up.Carregador ? (6, 1) : u == Up.Gatling ? (7, 1) : (2 * (int)u, 3);

        // ------------------------------------------------------------------ niveis e efeitos

        internal static int Level(Item it, Up u)
        {
            var a = it ? it.GetComponentInChildren<Attachments>(true) : null;
            if (!a || it.ID != WeaponPowers.Arpao) return 0;
            var (shift, mask) = Bits(u);
            return (a.QuiverIndex >> shift) & mask;
        }

        private static void SetLevel(Item it, Up u, int lvl)
        {
            var a = it.GetComponentInChildren<Attachments>(true);
            var (shift, mask) = Bits(u);
            int v = a.QuiverIndex & ~(mask << shift);
            a._syncedQuiverIndex.Value = (byte)(v | (Mathf.Clamp(lvl, 0, MaxOf(u)) << shift));
        }

        /// <summary>Alcance do puxao da corda: 25 m, +5 m por nivel.</summary>
        internal static float RopeRange(Item it) => HarpoonRope.MaxDist + 5f * Level(it, Up.Corda);

        /// <summary>Dano extra no alvo marcado: +30%, +5 pontos por nivel.</summary>
        internal static float MarkBonus(Item it) => HarpoonMark.Bonus + 0.05f * Level(it, Up.Farpa);

        /// <summary>Velocidade da recarga: +12% por nivel (2,4 s -> ~1,8 s no nivel 3).</summary>
        internal static float ReloadSpeed(Item it) => 1f + 0.12f * Level(it, Up.Carretel);

        internal static string Effect(Up u, int lvl)
        {
            switch (u)
            {
                case Up.Corda: return $"puxão até {HarpoonRope.MaxDist + 5f * lvl:0} m";
                case Up.Farpa: return $"marca +{(HarpoonMark.Bonus - 1f + 0.05f * lvl) * 100f:0}% de dano";
                case Up.Carregador: return lvl > 0 ? $"{MagSize} arpões, o tiro já arma o próximo" : "1 arpão por vez";
                case Up.Gatling: return lvl > 0 ? $"esteira de arpões, monta com {HarpoonGatling.KeyName}" : "sem o kit";
                default: return $"recarga {2.4f / (1f + 0.12f * lvl):0.0} s";
            }
        }

        // ------------------------------------------------------------------ bancada

        internal static void Build(Transform parent, Vector3 pos, Quaternion rot)
        {
            if (!Htfm.Exists("prop_oficina_arpao")) { Plugin.L.LogWarning("[oficina] modelo prop_oficina_arpao ausente"); return; }
            var go = Htfm.Spawn(Htfm.Load("prop_oficina_arpao"), parent, parent.gameObject.layer);
            go.name = "ArqOficinaArpao";
            go.transform.position = pos;
            go.transform.rotation = rot;
            var outline = go.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.gameObject).ToArray();
            var stall = StallInteractable.Create(go.transform, "Oficina do Arpão", outline, () => Open(go.transform));
            stall.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var box = stall.GetComponent<BoxCollider>();
            if (box) box.size = new Vector3(1.3f, 0.9f, 0.8f);
        }

        internal const int Service = 900;

        private static Item Held()
        {
            var p = Player.LocalPlayer;
            var h = p ? p.Holding.HeldItem : null;
            return h && h.ID == WeaponPowers.Arpao ? h : null;
        }

        internal static void Open(Transform counter)
        {
            string Body()
            {
                var h = Held();
                if (!h) return "Segure o Arpão na mão para melhorar.\n\nCorda reforçada: puxão mais longo.\nFarpa serrilhada: o alvo marcado toma mais dano.\nCarretel rápido: recarrega mais rápido.\nCarregador de mola: 4 arpões no pente; encher vazio demora.\nGatling de manivela: o arpão vira gatling; puxa arpões de um caixote.\n\n" + Feixes();
                var lines = new List<string> { "Melhorias deste arpão:" };
                foreach (Up u in Enum.GetValues(typeof(Up)))
                {
                    int l = Level(h, u);
                    lines.Add($"{Names[(int)u]}: nível {l}/{MaxOf(u)} ({Effect(u, l)})");
                }
                lines.Add("");
                lines.Add(Feixes());
                return string.Join("\n", lines);
            }
            var options = new List<(Func<string> label, Action act)>();
            foreach (Up u in Enum.GetValues(typeof(Up)))
            {
                var up = u;
                options.Add((() =>
                {
                    var h = Held();
                    int l = h ? Level(h, up) : 0;
                    if (h && l >= MaxOf(up)) return $"{Names[(int)up]}: {(MaxOf(up) == 1 ? "instalado" : "máximo")}";
                    var nome = MaxOf(up) == 1 ? Names[(int)up] : $"{Names[(int)up]} {l + 1}";
                    return $"{nome}: {Effect(up, l + 1)} (${Costs[(int)up][Mathf.Min(l, MaxOf(up) - 1)]:N0})".Replace(',', '.');
                }, () => Send(up)));
            }
            options.Add((() => $"Caixote de arpões: {HarpoonCrate.Size} para a gatling (${HarpoonCrate.Price:N0})".Replace(',', '.'), BuyCrate));
            HarpoonFeixes.Query(); // arpoes soltos atualizados ao abrir
            StallMenu.Show(counter, Service, "Oficina do Arpão", Body, options);
        }

        private static string Feixes() => HarpoonFeixes.Local > 0
            ? $"Arpões soltos guardados para a gatling: {HarpoonFeixes.Local}."
            : "Gatling: largue um Caixote de arpões no chão e aperte R perto dele.";

        /// <summary>Compra nativa do jogo: o caixote vai para a mao (o que estava nela vai para o inventario).</summary>
        private static void BuyCrate()
        {
            var p = Player.LocalPlayer;
            if (!p || !HarpoonCrate.Prefab) return;
            if (MoneyManager.Money < HarpoonCrate.Price) { StallMenu.SetStatus("Saldo insuficiente.", true); AudioManager.PlayGlobalClip("Error", variation: true, 0.3f); return; }
            // o jogo poe o item comprado na mao e guarda o da mao; sem bolso livre, larga o da mao no chao
            if (CrateWouldDrop(p.Holding.HeldItem, OpenSlot(p)))
            {
                StallMenu.SetStatus("Inventário cheio: libere um bolso antes (o que está na mão cairia no chão).", true);
                AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
                return;
            }
            Server.Instance.BuyItem(HarpoonCrate.Id, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity);
            StallMenu.SetStatus("Caixote de arpões na mão. Largue no chão e engate com R.", false);
            AudioManager.PlayGlobalClip("Click", variation: true, 0.4f);
        }

        internal static void TestBuyCrate() => BuyCrate();

        /// <summary>Comprar agora largaria o que esta na mao no chao.</summary>
        internal static bool CrateWouldDrop(bool holding, int openSlot) => holding && openSlot < 0;

        /// <summary>Primeiro bolso livre do jogador (-1 = inventario cheio), pela mesma conta do jogo.</summary>
        internal static int OpenSlot(Player p)
        {
            try { return p && p.Inventory ? Traverse.Create(p.Inventory).Method("GetOpenSlot", -1).GetValue<int>() : -1; }
            catch (Exception e) { Plugin.L.LogWarning("[gatling] bolso livre: " + e.Message); return 0; }
        }

        internal static void TestBuy(Up u) => Send(u);

        private static void Send(Up u)
        {
            var p = Player.LocalPlayer;
            var h = Held();
            if (!p) return;
            if (!h) { StallMenu.SetStatus("Segure o Arpão na mão.", true); AudioManager.PlayGlobalClip("Error", variation: true, 0.3f); return; }
            StallMenu.SetStatus("", false);
            p.NetworkManager.ClientManager.Broadcast(new Request { Upgrade = (int)u, ItemId = h.ObjectId });
        }

        // ------------------------------------------------------------------ rede

        private struct Request : IBroadcast { public int Upgrade, ItemId; }
        private struct Reply : IBroadcast { public string Text; public bool Error; }

        internal static void Register(NetworkManager net)
        {
            GenericWriter<Request>.SetWrite((w, m) => { w.WriteInt32(m.Upgrade); w.WriteInt32(m.ItemId); });
            GenericReader<Request>.SetRead(r => new Request { Upgrade = r.ReadInt32(), ItemId = r.ReadInt32() });
            GenericWriter<Reply>.SetWrite((w, m) => { w.WriteString(m.Text); w.WriteBoolean(m.Error); });
            GenericReader<Reply>.SetRead(r => new Reply { Text = r.ReadStringAllocated(), Error = r.ReadBoolean() });
            net.ServerManager.RegisterBroadcast<Request>(Handle);
            net.ClientManager.RegisterBroadcast<Reply>(Receive);
        }

        internal static void Unregister(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<Request>(Handle);
            net.ClientManager.UnregisterBroadcast<Reply>(Receive);
        }

        private static void Receive(Reply m, Channel channel)
        {
            if (m.Error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            else AudioManager.PlayGlobalClip("Click", variation: true, 0.4f);
            if (StallMenu.IsOpen && StallMenu.Service == Service) { StallMenu.SetStatus(m.Text, m.Error); StallMenu.Refresh(); }
            else ChatManager.ChatMessage(m.Text);
        }

        private static void Tell(Player p, string text, bool error) =>
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new Reply { Text = text, Error = error });

        private static void Handle(NetworkConnection sender, Request m, Channel channel)
        {
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == sender);
            if (!p || p.Dying.IsDead || p.IsDeinitializing) return;
            if (m.Upgrade < 0 || m.Upgrade >= Names.Length) return;
            var h = p.Holding.HeldItem;
            if (!h || h.ID != WeaponPowers.Arpao || h.ObjectId != m.ItemId) { Tell(p, "Segure o Arpão na mão.", true); return; }
            var u = (Up)m.Upgrade;
            int l = Level(h, u);
            if (l >= MaxOf(u)) { Tell(p, $"{Names[m.Upgrade]} já está no máximo.", true); return; }
            int cost = Costs[m.Upgrade][l];
            if (!PersonalWallet.TryPay(p, cost)) { Tell(p, "Saldo insuficiente.", true); return; }
            SetLevel(h, u, l + 1);
            Plugin.L.LogInfo($"[oficina] {p.name}: {Names[m.Upgrade]} nivel {l + 1} por ${cost}");
            Tell(p, MaxOf(u) == 1 ? $"{Names[m.Upgrade]} instalado: {Effect(u, l + 1)}." : $"{Names[m.Upgrade]} nível {l + 1}: {Effect(u, l + 1)}.", false);
        }

        // ------------------------------------------------------------------ carregador: pente de 4

        [HarmonyPatch(typeof(Attachments), nameof(Attachments.AmmoPerMag), MethodType.Getter)]
        private static class P_MagSize
        {
            private static void Postfix(Attachments __instance, ref int __result)
            {
                var it = __instance ? __instance.GetComponentInParent<Item>() : null;
                if (!it || it.ID != WeaponPowers.Arpao) return;
                if (HarpoonGatling.IsMounted(it)) __result = HarpoonGatling.BeltCap; // a esteira da gatling
                else if (HasMag(it)) __result = MagSize;
            }
        }

        // ------------------------------------------------------------------ carretel: recarga mais rapida

        [HarmonyPatch(typeof(Weapon), "Reload")]
        private static class P_ReloadSpeed
        {
            private static void Postfix(Weapon __instance)
            {
                try
                {
                    if (!__instance || __instance.ID != WeaponPowers.Arpao) return;
                    var anim = R.Get<Animation>(typeof(Weapon), __instance, "_anim");
                    var name = R.Get<string>(typeof(Weapon), __instance, "_activeReloadAnimName");
                    if (anim && !string.IsNullOrEmpty(name) && anim[name]) anim[name].speed = ReloadSpeed(__instance);
                }
                catch (Exception e) { Plugin.L.LogWarning("[oficina] recarga: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(Weapon), "GetReloadAudioSequenceSpeedMultiplier")]
        private static class P_ReloadSound
        {
            private static void Postfix(Weapon __instance, ref float __result)
            {
                if (__instance && __instance.ID == WeaponPowers.Arpao) __result *= ReloadSpeed(__instance);
            }
        }
    }
}
