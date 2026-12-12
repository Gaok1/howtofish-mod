using System;
using System.Globalization;
using System.Linq;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;

namespace ArquipelagoPerdido.Content
{
    internal static partial class PersonalWallet
    {
        private enum Receipt { Balance, Initial, Sent, Received, PlayerGone, InvalidAmount, Insufficient, Full }

        private struct WalletRequest : IBroadcast
        {
            public int Recipient, Amount;
            public Currency Currency;
        }

        private struct WalletUpdate : IBroadcast
        {
            public int Dollars, Euros, Amount, Counterparty;
            public Currency Currency;
            public Receipt Result;
        }

        private static readonly Action<MoneyManager, int, int, bool> UpdateDollars =
            AccessTools.MethodDelegate<Action<MoneyManager, int, int, bool>>(AccessTools.Method(typeof(MoneyManager), "OnChangeMoney"));
        private static readonly Action<MoneyManager, int, int, bool> UpdateEuros =
            AccessTools.MethodDelegate<Action<MoneyManager, int, int, bool>>(AccessTools.Method(typeof(MoneyManager), "OnChangeEuro"));
        private static readonly Action<int> SetDollars =
            AccessTools.MethodDelegate<Action<int>>(AccessTools.PropertySetter(typeof(MoneyManager), nameof(MoneyManager.Money)));
        private static readonly Action<int> SetEuros =
            AccessTools.MethodDelegate<Action<int>>(AccessTools.PropertySetter(typeof(MoneyManager), nameof(MoneyManager.Euro)));

        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class RegisterWalletMessages
        {
            private static void Postfix(NetworkManager ____netMan)
            {
                GenericWriter<WalletRequest>.SetWrite((w, m) =>
                {
                    w.WriteInt32(m.Recipient);
                    w.WriteInt32(m.Amount);
                    w.WriteInt32((int)m.Currency);
                });
                GenericReader<WalletRequest>.SetRead(r => new WalletRequest
                {
                    Recipient = r.ReadInt32(),
                    Amount = r.ReadInt32(),
                    Currency = (Currency)r.ReadInt32(),
                });
                GenericWriter<WalletUpdate>.SetWrite((w, m) =>
                {
                    w.WriteInt32(m.Dollars);
                    w.WriteInt32(m.Euros);
                    w.WriteInt32(m.Amount);
                    w.WriteInt32(m.Counterparty);
                    w.WriteInt32((int)m.Currency);
                    w.WriteInt32((int)m.Result);
                });
                GenericReader<WalletUpdate>.SetRead(r => new WalletUpdate
                {
                    Dollars = r.ReadInt32(),
                    Euros = r.ReadInt32(),
                    Amount = r.ReadInt32(),
                    Counterparty = r.ReadInt32(),
                    Currency = (Currency)r.ReadInt32(),
                    Result = (Receipt)r.ReadInt32(),
                });
                ____netMan.ServerManager.RegisterBroadcast<WalletRequest>(ReceiveRequest);
                ____netMan.ClientManager.RegisterBroadcast<WalletUpdate>(ReceiveBalance);
            }
        }

        [HarmonyPatch(typeof(ConnectionManager), "OnDestroy")]
        private static class UnregisterWalletMessages
        {
            private static void Prefix(NetworkManager ____netMan)
            {
                if (!____netMan) return;
                ____netMan.ServerManager.UnregisterBroadcast<WalletRequest>(ReceiveRequest);
                ____netMan.ClientManager.UnregisterBroadcast<WalletUpdate>(ReceiveBalance);
            }
        }

        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class RequestInitialBalance
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.LocalPlayer) return;
                __instance.NetworkManager.ClientManager.Broadcast(new WalletRequest { Recipient = -1 });
            }
        }

        private static Player FindPlayer(int clientId) =>
            PlayerManager.Players.FirstOrDefault(p => p && p.Owner.IsActive && p.Owner.ClientId == clientId);

        private static void ReceiveRequest(NetworkConnection connection, WalletRequest request, Channel channel)
        {
            if (!ServerReady) return;
            var sender = FindPlayer(connection.ClientId);
            if (!sender || sender.Owner != connection) return;

            var from = GetWallet(sender.SteamID);
            if (request.Recipient == -1)
            {
                SendBalance(sender, from, Receipt.Initial);
                return;
            }

            var recipient = FindPlayer(request.Recipient);
            if (!recipient || recipient.SteamID == sender.SteamID)
            {
                SendBalance(sender, from, Receipt.PlayerGone);
                return;
            }
            if (request.Amount <= 0 || !IsCurrency(request.Currency))
            {
                SendBalance(sender, from, Receipt.InvalidAmount);
                return;
            }

            var to = GetWallet(recipient.SteamID);
            int available = from.Get(request.Currency);
            int destination = to.Get(request.Currency);
            if (available < request.Amount)
            {
                SendBalance(sender, from, Receipt.Insufficient);
                return;
            }
            if (int.MaxValue - destination < request.Amount)
            {
                SendBalance(sender, from, Receipt.Full);
                return;
            }

            from.Set(request.Currency, available - request.Amount);
            to.Set(request.Currency, destination + request.Amount);
            SendBalance(sender, from, Receipt.Sent, request, recipient.Owner.ClientId);
            SendBalance(recipient, to, Receipt.Received, request, sender.Owner.ClientId);
        }

        private static void SendBalance(Player player, Balance balance, Receipt result = Receipt.Balance,
            WalletRequest request = default, int counterparty = -1)
        {
            player.NetworkManager.ServerManager.Broadcast(player.Owner, new WalletUpdate
            {
                Dollars = balance.Dollars,
                Euros = balance.Euros,
                Currency = request.Currency,
                Amount = request.Amount,
                Counterparty = counterparty,
                Result = result,
            });
        }

        private static string NameFor(Player player, int id)
        {
            if (!player || string.IsNullOrWhiteSpace(player.SteamName)) return "#" + id;
            return player.SteamName.Replace('<', '‹').Replace('>', '›');
        }

        private static void ReceiveBalance(WalletUpdate update, Channel channel)
        {
            var money = MoneyManager.Instance;
            var player = Player.LocalPlayer;
            if (money && player && update.Result != Receipt.Initial)
            {
                if (MoneyManager.Money != update.Dollars) UpdateDollars(money, MoneyManager.Money, update.Dollars, false);
                if (MoneyManager.Euro != update.Euros) UpdateEuros(money, MoneyManager.Euro, update.Euros, false);
            }
            else
            {
                if (player && MoneyManager.Money != update.Dollars) PlayerUI.SetMoney(update.Dollars, update.Dollars, true);
                if (player && MoneyManager.Euro != update.Euros) PlayerUI.SetMoney(update.Euros, update.Euros, true, Currency.Euro);
                SetDollars(update.Dollars);
                SetEuros(update.Euros);
            }

            if (update.Result == Receipt.Balance || update.Result == Receipt.Initial) return;
            string name = NameFor(FindPlayer(update.Counterparty), update.Counterparty);
            string amount = (update.Currency == Currency.Euro ? "€" : "$") + update.Amount.ToString("N0");
            switch (update.Result)
            {
                case Receipt.Sent: Say($"Você enviou {amount} para {name}.", $"You sent {amount} to {name}."); break;
                case Receipt.Received: Say($"Você recebeu {amount} de {name}.", $"You received {amount} from {name}."); break;
                case Receipt.PlayerGone: Say("Escolha outro jogador conectado.", "Choose another connected player."); break;
                case Receipt.InvalidAmount: Say("Informe um valor inteiro positivo.", "Enter a positive whole amount."); break;
                case Receipt.Insufficient: Say("Saldo insuficiente.", "Insufficient funds."); break;
                case Receipt.Full: Say("O bolso do destinatário está cheio.", "The recipient's wallet is full."); break;
            }
        }

        private static void Say(string pt, string en) => ChatManager.ChatMessage(ModText.Pick(pt, en));

        [HarmonyPatch(typeof(DazedCommands), nameof(DazedCommands.IsServerCommand))]
        private static class WalletCommands
        {
            private static bool Prefix(string fullCommand, ref bool __result)
            {
                if (string.IsNullOrEmpty(fullCommand) || fullCommand[0] != '/') return true;
                var args = fullCommand.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                var command = args[0].ToLowerInvariant();
                bool balance = command == "/bolso" || command == "/wallet";
                if (!balance && command != "/pagar" && command != "/pay") return true;

                __result = true;
                var player = Player.LocalPlayer;
                if (!player || !Player.LocalPlayerEnabled)
                {
                    Say("Entre na partida para usar o bolso.", "Join a game to use your wallet.");
                    return false;
                }
                if (balance)
                {
                    Say($"Seu bolso · ${MoneyManager.Money:N0} · €{MoneyManager.Euro:N0}",
                        $"Your wallet · ${MoneyManager.Money:N0} · €{MoneyManager.Euro:N0}");
                    foreach (var other in PlayerManager.OtherPlayers.Where(p => p && p.Owner.IsActive))
                        ChatManager.ChatMessage($"#{other.Owner.ClientId} {NameFor(other, other.Owner.ClientId)}");
                    Usage();
                    return false;
                }

                if (args.Length < 3 || args.Length > 4 ||
                    !int.TryParse(args[1].TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
                    !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) || amount <= 0)
                {
                    Usage();
                    return false;
                }
                string unit = args.Length == 4 ? args[3].ToLowerInvariant() : "usd";
                if (unit != "usd" && unit != "eur" && unit != "$" && unit != "€")
                {
                    Usage();
                    return false;
                }

                player.NetworkManager.ClientManager.Broadcast(new WalletRequest
                {
                    Recipient = id,
                    Amount = amount,
                    Currency = unit == "eur" || unit == "€" ? Currency.Euro : Currency.Dollar,
                });
                return false;
            }

            private static void Usage() => Say("Use /pagar ID valor [usd|eur]. Veja os IDs com /bolso.",
                "Use /pay ID amount [usd|eur]. See player IDs with /wallet.");
        }
    }
}
