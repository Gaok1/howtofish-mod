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
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Skill = ArquipelagoPerdido.Content.SkillRules.Skill;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Árvore de habilidades (F8). Vender peixe dá XP, cada nível dá um ponto, e o ponto sobe uma habilidade.
    /// A XP e os níveis são de cada jogador e ficam no save da partida, por Steam ID, como o bolso.
    /// O anfitrião faz as contas e confere as compras; o cliente só mostra e pede.
    /// Os números ficam em SkillRules.
    /// </summary>
    internal static class Skills
    {
        private const string SaveField = "ArqSkills";
        internal const int Service = 120;

        private enum Event { Sync, Sale, Bought, Refused }

        private struct SkillRequest : IBroadcast { public int Skill; }

        private struct SkillUpdate : IBroadcast
        {
            public int Xp, Levels, LevelUps, Lucky;
            public long Earned;
            public Event Event;
        }

        private sealed class Progress
        {
            public int Xp, Levels;
            public long Earned; // dólares que as habilidades já renderam
        }

        private static string T(string pt, string en) => ModText.Pick(pt, en);

        // ------------------------------------------------------------------ anfitrião

        private static readonly Dictionary<string, JObject> Saves = new Dictionary<string, JObject>();
        private static readonly Dictionary<ulong, Progress> All = new Dictionary<ulong, Progress>();

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;

        private static Progress Of(ulong id)
        {
            if (!All.TryGetValue(id, out var progress)) All.Add(id, progress = new Progress());
            return progress;
        }

        internal static void ClearSaves() => Saves.Clear();

        internal static void ReadSave(JObject save)
        {
            if (save[SaveField] is JObject data && save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        internal static void StartWorld(SaveManager.ServerSaveObject world)
        {
            All.Clear();
            if (world == null || !Saves.TryGetValue(world.Name, out var data)) return;
            foreach (var entry in data.Properties())
            {
                if (!ulong.TryParse(entry.Name, out ulong id) || !(entry.Value is JArray v) || v.Count != 3 ||
                    !int.TryParse(v[0].ToString(), out int xp) || !int.TryParse(v[1].ToString(), out int levels) ||
                    !long.TryParse(v[2].ToString(), out long earned)) continue;
                xp = Math.Max(0, Math.Min(SkillRules.MaxXp, xp));
                All[id] = new Progress { Xp = xp, Levels = SkillRules.Sanitize(xp, levels), Earned = Math.Max(0, earned) };
            }
        }

        internal static void WriteSave(JObject save)
        {
            var data = new JObject();
            foreach (var entry in All)
                data[entry.Key.ToString()] = new JArray { entry.Value.Xp, entry.Value.Levels, entry.Value.Earned };
            save[SaveField] = data;
            if (save["Name"] != null) Saves[save["Name"].ToString()] = data;
        }

        /// <summary>
        /// Anfitrião: uma venda. Dá a XP e devolve o dinheiro a mais das habilidades de quem vendeu.
        /// <paramref name="special"/>: encomenda da peixaria ou peixe em destaque do comprador.
        /// Um erro aqui não pode impedir a venda: ela segue sem o bônus.
        /// </summary>
        internal static int OnSale(Item item, Player seller, bool special)
        {
            try
            {
                if (!ServerReady || !seller || !item || !item.Creature || item.DeadPlayer) return 0;
                // valor natural = preço base x peso (TotalWorth ainda leva cozimento, tempero, aposta e abate)
                int natural = Mathf.RoundToInt(item.DefaultWorth * item.RandomizedWeight);
                if (natural <= 0) return 0;

                var me = Of(seller.SteamID);
                bool lucky = SkillRules.Get(me.Levels, (int)Skill.GrandeNegocio) > 0 && UnityEngine.Random.value < SkillRules.LuckyChance;
                int extra = SkillRules.SaleBonus(natural, me.Levels, special, lucky);
                bool euro = item.Currency == Currency.Euro;
                if (!euro) me.Earned += extra;

                int before = SkillRules.LevelOf(me.Xp);
                me.Xp = Math.Min(SkillRules.MaxXp, me.Xp + SkillRules.XpGain(euro ? natural * SkillRules.EuroInDollars : natural));
                Send(seller, me, Event.Sale, SkillRules.LevelOf(me.Xp) - before, lucky && !euro ? natural : 0);
                return extra;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning("[habilidades] venda: " + e);
                return 0;
            }
        }

        private static void Send(Player player, Progress me, Event what, int levelUps = 0, int lucky = 0)
        {
            if (!player || !player.Owner.IsActive) return;
            player.NetworkManager.ServerManager.Broadcast(player.Owner, new SkillUpdate
            {
                Xp = me.Xp, Levels = me.Levels, Earned = me.Earned, Event = what, LevelUps = levelUps, Lucky = lucky,
            });
        }

        private static void ReceiveRequest(NetworkConnection connection, SkillRequest request, Channel channel)
        {
            if (!ServerReady) return;
            var player = PlayerManager.Players.FirstOrDefault(p => p && p.Owner == connection);
            if (!player) return;
            var me = Of(player.SteamID);
            if (request.Skill < 0) { Send(player, me, Event.Sync); return; }
            if (!SkillRules.CanBuy(me.Xp, me.Levels, request.Skill)) { Send(player, me, Event.Refused); return; }
            me.Levels = SkillRules.Add(me.Levels, request.Skill);
            Plugin.L.LogInfo($"[habilidades] {PersonalWallet.NameOf(player)}: {(Skill)request.Skill} {SkillRules.Get(me.Levels, request.Skill)}");
            Send(player, me, Event.Bought);
        }

        // ------------------------------------------------------------------ rede

        internal static void Register(NetworkManager manager)
        {
            GenericWriter<SkillRequest>.SetWrite((w, m) => w.WriteInt32(m.Skill));
            GenericReader<SkillRequest>.SetRead(r => new SkillRequest { Skill = r.ReadInt32() });
            GenericWriter<SkillUpdate>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Xp);
                w.WriteInt32(m.Levels);
                w.WriteInt32(m.LevelUps);
                w.WriteInt32(m.Lucky);
                w.WriteInt64(m.Earned);
                w.WriteInt32((int)m.Event);
            });
            GenericReader<SkillUpdate>.SetRead(r => new SkillUpdate
            {
                Xp = r.ReadInt32(),
                Levels = r.ReadInt32(),
                LevelUps = r.ReadInt32(),
                Lucky = r.ReadInt32(),
                Earned = r.ReadInt64(),
                Event = (Event)r.ReadInt32(),
            });
            manager.ServerManager.RegisterBroadcast<SkillRequest>(ReceiveRequest);
            manager.ClientManager.RegisterBroadcast<SkillUpdate>(ReceiveUpdate);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<SkillRequest>(ReceiveRequest);
            manager.ClientManager.UnregisterBroadcast<SkillUpdate>(ReceiveUpdate);
        }

        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskProgress
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.LocalPlayer) return;
                mine = new Progress();
                __instance.NetworkManager.ClientManager.Broadcast(new SkillRequest { Skill = -1 });
            }
        }

        // ------------------------------------------------------------------ cliente

        private static Progress mine = new Progress();
        private static float askedAt = -10;

        private static void ReceiveUpdate(SkillUpdate update, Channel channel)
        {
            mine = new Progress { Xp = update.Xp, Levels = update.Levels, Earned = update.Earned };
            int free = SkillRules.Free(mine.Xp, mine.Levels);
            if (update.Lucky > 0)
                ChatManager.ChatMessage(T($"Grande negócio! +${update.Lucky:N0} nessa venda.", $"Big deal! +${update.Lucky:N0} on that sale."));
            if (update.LevelUps > 0)
                ChatManager.ChatMessage(T($"Você subiu para o nível {SkillRules.LevelOf(mine.Xp)}! Aperte F8 para usar o ponto.",
                    $"You reached level {SkillRules.LevelOf(mine.Xp)}! Press F8 to spend the point."));
            else if (update.Event == Event.Sync && free > 0)
                ChatManager.ChatMessage(T($"Pontos de habilidade para gastar: {free} (F8).", $"Skill points to spend: {free} (F8)."));

            if (!StallMenu.IsOpen || StallMenu.Service != Service) return;
            Open(); // remonta com os níveis novos
            if (update.Event == Event.Bought) AudioManager.PlayGlobalClip("Click", variation: true, 0.5f);
            if (update.Event == Event.Refused) Deny(T("Não deu para usar o ponto agora.", "Couldn't spend the point right now."));
        }

        private static void Deny(string text)
        {
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            StallMenu.SetStatus(text, true);
        }

        /// <summary>Todo quadro (Runner): F8 abre e fecha.</summary>
        internal static void Tick()
        {
            if (Keyboard.current == null || !Keyboard.current.f8Key.wasPressedThisFrame) return;
            if (StallMenu.IsOpen)
            {
                if (StallMenu.Service == Service) StallMenu.Close();
                return;
            }
            var p = Player.LocalPlayer;
            if (!p || !p.Transform || p.Dying.IsDead || p.BlockInputs || IslandManager.IsLoading || PauseManager.IsPaused ||
                ChatManager.IsTyping || PlayerThinking.IsThinking) return;
            Open();
        }

        // ------------------------------------------------------------------ menu

        private static string NameOf(int skill)
        {
            switch ((Skill)skill)
            {
                case Skill.Labia: return T("Boa Lábia", "Smooth Talker");
                case Skill.Freguesia: return T("Freguesia Fiel", "Loyal Customers");
                default: return T("Grande Negócio", "Big Deal");
            }
        }

        private static string EffectOf(int skill, int level)
        {
            switch ((Skill)skill)
            {
                case Skill.Labia:
                    int a = Mathf.RoundToInt(SkillRules.LabiaPerLevel * 100 * level);
                    return T($"+{a}% em toda venda de peixe", $"+{a}% on every fish sale");
                case Skill.Freguesia:
                    int b = Mathf.RoundToInt(SkillRules.FreguesiaPerLevel * 100 * level);
                    return T($"+{b}% em encomendas e peixes em destaque", $"+{b}% on orders and featured fish");
                default:
                    int c = Mathf.RoundToInt(SkillRules.LuckyChance * 100);
                    return T($"{c}% de chance de ganhar de novo o valor do peixe", $"{c}% chance to earn the fish's value again");
            }
        }

        private static string Label(int skill)
        {
            int level = SkillRules.Get(mine.Levels, skill), max = SkillRules.Max[skill];
            string head = $"{NameOf(skill)}  {level}/{max}";
            string effect = EffectOf(skill, Math.Min(max, level + 1));
            if (level >= max) return $"<color=#FFD35A>{head}</color>\n<size=70%>{EffectOf(skill, max)}</size>";
            if (!SkillRules.Unlocked(mine.Levels, skill))
                return $"<color=#9A9A9A>{head}\n<size=70%>{T($"Libera com {SkillRules.Needs[skill]} pontos gastos", $"Unlocks at {SkillRules.Needs[skill]} points spent")} · {effect}</size></color>";
            return $"{head}\n<size=70%>{T("Próximo", "Next")}: {effect}</size>";
        }

        private static string BodyText()
        {
            int level = SkillRules.LevelOf(mine.Xp), free = SkillRules.Free(mine.Xp, mine.Levels);
            string xp = level >= SkillRules.MaxLevel
                ? T("nível máximo", "max level")
                : $"{mine.Xp - SkillRules.XpTo(level)}/{SkillRules.XpOfLevel(level + 1)} XP";
            return $"{T("Nível", "Level")} {level} · {xp}\n" +
                   $"<size=34>{T("Pontos para gastar", "Points to spend")}: {free}</size>\n" +
                   $"<size=22>{T("Ramo do Comerciante · já rendeu", "Merchant branch · earned so far")} ${mine.Earned:N0}</size>";
        }

        private static void Pick(int skill)
        {
            int level = SkillRules.Get(mine.Levels, skill);
            if (level >= SkillRules.Max[skill]) { Deny(T("Essa já está no máximo.", "That one is maxed out.")); return; }
            if (!SkillRules.Unlocked(mine.Levels, skill))
            {
                Deny(T($"Gaste {SkillRules.Needs[skill]} pontos no ramo para liberar.", $"Spend {SkillRules.Needs[skill]} points in this branch first."));
                return;
            }
            if (SkillRules.Free(mine.Xp, mine.Levels) <= 0) { Deny(T("Sem pontos. Venda peixes para subir de nível.", "No points. Sell fish to level up.")); return; }
            var p = Player.LocalPlayer;
            if (!p || Time.unscaledTime - askedAt < .3f) return; // clique duplo não gasta dois pontos
            askedAt = Time.unscaledTime;
            p.NetworkManager.ClientManager.Broadcast(new SkillRequest { Skill = skill });
        }

        internal static void Open()
        {
            var options = new List<(Func<string> label, Action act)>();
            for (int i = 0; i < SkillRules.Count; i++)
            {
                int skill = i;
                options.Add((() => Label(skill), () => Pick(skill)));
            }
            options.Add((() => T("Sair", "Close"), StallMenu.Close));
            StallMenu.Show(null, Service, T("Habilidades", "Skills"), BodyText, options);
            if (!StallMenu.IsOpen || StallMenu.Service != Service) return;
            try { Decorate(); }
            catch (Exception e) { Plugin.L.LogWarning("[habilidades] menu: " + e); }
        }

        /// <summary>Botões altos de duas linhas, a barra de XP e os traços que ligam uma habilidade à outra.</summary>
        private static void Decorate()
        {
            var panel = StallMenu.Content;
            var buttons = StallMenu.Buttons;
            for (int i = 0; i < SkillRules.Count && i < buttons.Count; i++)
            {
                var element = buttons[i].GetComponent<LayoutElement>();
                if (element) { element.preferredWidth = 560; element.preferredHeight = 86; }
                var text = buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (!text) continue;
                if (text.transform.parent == buttons[i].transform)
                {
                    var rect = text.rectTransform;
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = new Vector2(12, 4);
                    rect.offsetMax = new Vector2(-12, -4);
                }
                text.richText = true;
                text.alignment = TextAlignmentOptions.Center;
                text.textWrappingMode = TextWrappingModes.Normal;
                text.enableAutoSizing = true;
                text.fontSizeMin = 16;
                text.fontSizeMax = 30;
            }

            // de baixo para cima, para os índices dos de cima continuarem valendo
            for (int i = Math.Min(SkillRules.Count, buttons.Count) - 1; i > 0; i--)
            {
                bool open = SkillRules.Unlocked(mine.Levels, i);
                Block(panel, buttons[i].transform.GetSiblingIndex(), 6, 16, open ? new Color(1f, .83f, .35f) : new Color(1, 1, 1, .25f));
            }

            if (buttons.Count == 0) return;
            int level = SkillRules.LevelOf(mine.Xp);
            float part = level >= SkillRules.MaxLevel ? 1f
                : Mathf.Clamp01((mine.Xp - SkillRules.XpTo(level)) / (float)SkillRules.XpOfLevel(level + 1));
            var bar = Block(panel, buttons[0].transform.GetSiblingIndex(), 470, 16, new Color(0, 0, 0, .5f));
            var fill = new GameObject("XP", typeof(RectTransform)).AddComponent<Image>();
            fill.raycastTarget = false;
            fill.color = new Color(1f, .83f, .35f);
            fill.rectTransform.SetParent(bar, false);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(part, 1);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        }

        private static RectTransform Block(RectTransform panel, int index, float width, float height, Color color)
        {
            var image = new GameObject("Traço", typeof(RectTransform)).AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            image.rectTransform.SetParent(panel, false);
            image.transform.SetSiblingIndex(index);
            var element = image.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = height;
            return image.rectTransform;
        }
    }
}
