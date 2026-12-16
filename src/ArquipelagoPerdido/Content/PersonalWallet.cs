using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ArquipelagoPerdido.Util;
using FishNet.Connection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Steamworks;

namespace ArquipelagoPerdido.Content
{
    internal static partial class PersonalWallet
    {
        private const string SaveField = "ArqWallets";
        private static readonly Dictionary<string, JObject> SavedWallets = new Dictionary<string, JObject>();
        private static readonly Dictionary<ulong, Balance> Wallets = new Dictionary<ulong, Balance>();
        private static ulong _hostId;
        private static string _saveName;
        private static bool _saving;

        private sealed class Balance
        {
            public int Dollars, Euros;

            public int Get(Currency currency) => currency == Currency.Euro ? Euros : Dollars;

            public void Set(Currency currency, int value)
            {
                if (currency == Currency.Euro) Euros = value;
                else Dollars = value;
            }
        }

        private static bool IsCurrency(Currency currency) => currency == Currency.Dollar || currency == Currency.Euro;
        private static bool ServerReady => MoneyManager.Instance && MoneyManager.Instance.IsServerInitialized;

        private static Balance GetWallet(ulong id)
        {
            if (!Wallets.TryGetValue(id, out var balance))
                Wallets.Add(id, balance = new Balance());
            return balance;
        }

        [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.OnStartServer))]
        private static class StartWallets
        {
            private static bool Prefix()
            {
                Wallets.Clear();
                VillageMarket.StartWorld(SaveManager.CurServerSave);
                SpiceNode.StartWorld(SaveManager.CurServerSave);
                Jackpot.StartWorld(SaveManager.CurServerSave);
                HarpoonFeixes.StartWorld(SaveManager.CurServerSave);
                HarpoonGatling.StartWorld();
                Skills.StartWorld(SaveManager.CurServerSave);
                Backpack.StartWorld(SaveManager.CurServerSave);
                Blackjack.StartWorld();
                Arena.StartWorld();
                Handshake.StartWorld();
                _hostId = SteamUser.GetSteamID().m_SteamID;
                var save = SaveManager.CurServerSave;
                _saveName = save?.Name;
                if (save != null && SavedWallets.TryGetValue(save.Name, out var entries))
                {
                    foreach (var entry in entries.Properties())
                    {
                        if (!ulong.TryParse(entry.Name, out ulong id) || !(entry.Value is JArray values) || values.Count != 2)
                            continue;
                        if (!int.TryParse(values[0].ToString(), out int dollars) || !int.TryParse(values[1].ToString(), out int euros))
                            continue;
                        Wallets[id] = new Balance { Dollars = Math.Max(0, dollars), Euros = Math.Max(0, euros) };
                    }
                }
                else
                {
                    var host = GetWallet(_hostId);
                    host.Dollars = Math.Max(0, save?.Money ?? (ClientSettings.CheatsEnabled ? 99999 : 0));
                    host.Euros = Math.Max(0, save?.Euro ?? (ClientSettings.CheatsEnabled ? 999 : 0));
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.LoadAllServers))]
        private static class ReadWallets
        {
            private static void Postfix(List<string> __result)
            {
                SavedWallets.Clear();
                VillageMarket.ClearSaves();
                SpiceNode.ClearSaves();
                HarpoonFeixes.ClearSaves();
                Skills.ClearSaves();
                Backpack.ClearSaves();
                foreach (var json in __result)
                {
                    try
                    {
                        var save = JObject.Parse(json);
                        VillageMarket.ReadSave(save);
                        SpiceNode.ReadSave(save);
                        Jackpot.ReadSave(save);
                        HarpoonFeixes.ReadSave(save);
                        Skills.ReadSave(save);
                        Backpack.ReadSave(save);
                        if (save[SaveField] is JObject entries && save["Name"] != null)
                            SavedWallets[save["Name"].ToString()] = entries;
                    }
                    catch (Exception e) { Plugin.L.LogWarning("[bolso] leitura do save: " + e.Message); }
                }
            }
        }

        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveServer))]
        private static class SavingWorld
        {
            private static void Prefix() => _saving = true;
            private static void Finalizer() => _saving = false;
        }

        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.SaveServer))]
        private static class WriteWallets
        {
            private static void Prefix(string name, ref string saveString)
            {
                if (!_saving || name != _saveName) return;

                var host = GetWallet(_hostId);
                // o que esta em jogo na mesa de 21 conta como do jogador: fechar o mundo no meio da mao devolve a aposta
                int Dollars(ulong id, Balance b) => (int)Math.Min(int.MaxValue, b.Dollars + Blackjack.Owed(id));
                var entries = new JObject();
                foreach (var wallet in Wallets)
                    entries[wallet.Key.ToString()] = new JArray { Dollars(wallet.Key, wallet.Value), wallet.Value.Euros };

                var save = JObject.Parse(saveString);
                VillageMarket.WriteSave(save, SaveManager.CurServerSave);
                SpiceNode.WriteSave(save, SaveManager.CurServerSave);
                Jackpot.WriteSave(save);
                HarpoonFeixes.WriteSave(save, name);
                Skills.WriteSave(save);
                Backpack.WriteSave(save);
                save[SaveField] = entries;
                save["Money"] = Dollars(_hostId, host);
                save["Euro"] = host.Euros;
                saveString = save.ToString(Newtonsoft.Json.Formatting.None);
                SavedWallets[name] = entries;
            }
        }

        private static readonly Action<MoneyManager, bool, Player> ObserverSound =
            AccessTools.MethodDelegate<Action<MoneyManager, bool, Player>>(AccessTools.Method(typeof(MoneyManager), "ObserverMoneySound"));
        private static readonly Action<MoneyManager, bool, Player> LocalSound =
            AccessTools.MethodDelegate<Action<MoneyManager, bool, Player>>(AccessTools.Method(typeof(MoneyManager), "MoneySound"));

        private static void ChangeBalance(long delta, Player player, Currency currency)
        {
            if (!ServerReady || !IsCurrency(currency) || delta == 0) return;
            var balance = GetWallet(player ? player.SteamID : _hostId);
            int current = balance.Get(currency);
            int next = (int)Math.Min(int.MaxValue, Math.Max(0L, current + delta));
            if (current == next) return;

            balance.Set(currency, next);
            if (!player) player = PlayerManager.Players.FirstOrDefault(p => p && p.SteamID == _hostId);
            if (!player || !player.Owner.IsActive) return;
            SendBalance(player, balance);
            ObserverSound(MoneyManager.Instance, delta > 0, player);
            LocalSound(MoneyManager.Instance, delta > 0, player);
        }

        internal static bool TryPay(Player player, int price) => TryTake(player, price, Currency.Dollar);

        /// <summary>Servidor: o jogador tem esse valor em dólares?</summary>
        internal static bool CanPay(Player player, int price) => ServerReady && player && GetWallet(player.SteamID).Dollars >= price;

        /// <summary>Servidor: tira <paramref name="amount"/> do bolso do jogador se ele tiver o valor inteiro.</summary>
        internal static bool TryTake(Player player, int amount, Currency currency)
        {
            if (!ServerReady || !player || amount <= 0 || !IsCurrency(currency) ||
                GetWallet(player.SteamID).Get(currency) < amount) return false;
            ChangeBalance(-amount, player, currency);
            return true;
        }

        /// <summary>Servidor: põe dinheiro no bolso do jogador (prêmios da arena e do jackpot, devoluções).</summary>
        internal static void Give(Player player, long amount, Currency currency = Currency.Dollar)
        {
            if (!player || amount <= 0) return;
            ChangeBalance(amount, player, currency);
        }

        /// <summary>Servidor: credita dólares pelo Steam ID, mesmo que o jogador já tenha saído da partida.</summary>
        internal static void GiveTo(ulong steamId, long amount)
        {
            if (!ServerReady || amount <= 0) return;
            var player = PlayerManager.Players.FirstOrDefault(p => p && p.SteamID == steamId);
            if (player) { ChangeBalance(amount, player, Currency.Dollar); return; }
            var balance = GetWallet(steamId);
            balance.Dollars = (int)Math.Min(int.MaxValue, balance.Dollars + amount);
        }

        internal static void Sell(Item item, int bonus = 0)
        {
            if (!item) return;
            var seller = item.SyncedHolder;
            if (!seller) seller = item.LastHolder;
            if (!seller) seller = item.LastPlayer;
            if (ServerReady && item.Creature) VillageMarket.Record(item);
            int skills = Skills.OnSale(item, seller, bonus > 0);
            ChangeBalance((long)item.TotalWorth + bonus + skills, seller, item.Currency);
        }

        [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.SellItem))]
        private static class SellItem
        {
            private static bool Prefix(Item item)
            {
                Sell(item);
                return false;
            }
        }

        [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.AddMoney))]
        private static class AddMoney
        {
            private static bool Prefix(int amount, Player player, Currency currency)
            {
                ChangeBalance(Math.Abs((long)amount), player, currency);
                return false;
            }
        }

        [HarmonyPatch(typeof(MoneyManager), nameof(MoneyManager.RemoveMoney))]
        private static class RemoveMoney
        {
            private static bool Prefix(int amount, Player player, Currency currency)
            {
                ChangeBalance(-Math.Abs((long)amount), player, currency);
                return false;
            }
        }

        private static bool CanAfford(int cost, Currency currency, Player player) =>
            ServerReady && player && (!_fromPurchaseRpc || player.Owner == _purchaseSender) &&
            IsCurrency(currency) && cost >= 0 && cost <= GetWallet(player.SteamID).Get(currency);

        private static readonly string[] Purchases =
        {
            "BuyItem", "UnlockPocket", "BuyBait", "BuyAttachment", "BuyBulletUpgrade",
            "BuyQuiverUpgrade", "BuySharpnessUpgrade", "BuyWishboneUpgrade", "BuyBoatMotor", "BuyBoatRadar",
        };

        private static IEnumerable<MethodBase> PurchaseMethods(string prefix) =>
            AccessTools.GetDeclaredMethods(typeof(Server)).Where(m => Purchases.Any(p => m.Name.StartsWith(prefix + p + "___", StringComparison.Ordinal)));

        [HarmonyPatch]
        private static class PurchaseBalance
        {
            // The matching client-side checks still read the local wallet. A server purchase
            // uses the wallet of the actor passed by that purchase's RPC logic.
            private static IEnumerable<MethodBase> TargetMethods() => PurchaseMethods("RpcLogic___");

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
            {
                var original = AccessTools.Method(typeof(MoneyManager), nameof(MoneyManager.CanAfford));
                var replacement = AccessTools.Method(typeof(PersonalWallet), nameof(CanAfford));
                var parameters = __originalMethod.GetParameters();
                var itemHolder = AccessTools.PropertyGetter(typeof(Item), nameof(Item.Holder));
                foreach (var instruction in instructions)
                {
                    if (!instruction.Calls(original))
                    {
                        yield return instruction;
                        continue;
                    }

                    var actor = new CodeInstruction(parameters[0].ParameterType == typeof(byte) ? OpCodes.Ldarg_2 : OpCodes.Ldarg_1);
                    actor.labels.AddRange(instruction.labels);
                    actor.blocks.AddRange(instruction.blocks);
                    yield return actor;
                    if (typeof(Item).IsAssignableFrom(parameters[0].ParameterType))
                    {
                        // The shop has already checked that the item exists.
                        yield return new CodeInstruction(OpCodes.Callvirt, itemHolder);
                    }
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
            }
        }

        private static bool _fromPurchaseRpc;
        private static NetworkConnection _purchaseSender;

        [HarmonyPatch]
        private static class PurchaseSender
        {
            private static IEnumerable<MethodBase> TargetMethods() => PurchaseMethods("RpcReader___");

            private static void Prefix(NetworkConnection conn, out (bool, NetworkConnection) __state)
            {
                __state = (_fromPurchaseRpc, _purchaseSender);
                _fromPurchaseRpc = true;
                _purchaseSender = conn;
            }

            private static void Finalizer((bool, NetworkConnection) __state) => (_fromPurchaseRpc, _purchaseSender) = __state;
        }
    }
}
