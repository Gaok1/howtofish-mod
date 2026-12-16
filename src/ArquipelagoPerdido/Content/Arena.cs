using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using Steamworks;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    // Servidor e carteira da Maré Invertida. A geometria é comum a todos os clientes.
    internal static partial class Arena
    {
        internal enum Phase { None, Lobby, Countdown, Fight, Preparing, Opening, Preview, Closing }
        private enum Act { Ask, Create, Join, Leave, Start, Cancel, Preview, Switch, Ready, Failed }

        private struct Request : IBroadcast
        {
            public int Act, Fee;
        }

        private struct State : IBroadcast
        {
            public int Phase, Fee, Pot, Creator;
            public Vector3 Center, Origin;
            public int Serial;
            public bool Solo, Stands;
            public float Radius, TimeLeft, Reach;
            public int[] Fighters;
            public bool[] Alive;
        }

        private struct Notice : IBroadcast
        {
            public string Text;
            public bool Error, Big, Menu;
        }

        internal const float CountdownSeconds = 5f, FightSeconds = 180f, OutGrace = 4f;
        private const int MaxFighters = 8, MaxFee = 1000000;

        private sealed class Fighter
        {
            public ulong Steam;
            public int Client;
            public string Name;
            public bool Alive = true;
            public float OutSince = -1, DiedAt;
        }

        // ------------------------------------------------------------------ estado do servidor
        private static Phase phase;
        private static Vector3 center;
        private static float radius;
        private static int fee;
        private static long pot;
        private static ulong creator;
        private static readonly List<Fighter> fighters = new List<Fighter>();
        private static float endsAt, nextSync;
        private static int lastCount;
        private static byte island;
        private static bool dirty;
        private static NetworkManager net;

        private static bool ServerReady => Server.Instance && Server.Instance.IsServerInitialized;
        private static string T(string pt, string en) => ModText.Pick(pt, en);

        private static Player Find(Fighter f) =>
            PlayerManager.Players.FirstOrDefault(p => p && p.Owner.IsActive && p.SteamID == f.Steam);

        private static bool IsDead(Player p) => !p || p.Vitals.Health <= 0 || p.Dying.DeadPlayer || p.IsDeinitializing;

        private static float Water(Vector3 at)
        {
            try { return WaterManager.GetWaterHeight(at); }
            catch { return WaterManager.WaterHeight; }
        }

        /// <summary>Servidor recém-aberto: nenhuma arena.</summary>
        internal static void StartWorld()
        {
            ResetDomain();
            phase = Phase.None;
            fighters.Clear();
            pot = 0;
            creator = 0;
        }

        // ------------------------------------------------------------------ rede

        internal static void Register(NetworkManager manager)
        {
            net = manager;
            GenericWriter<Request>.SetWrite((w, m) => { w.WriteInt32(m.Act); w.WriteInt32(m.Fee); });
            GenericReader<Request>.SetRead(r => new Request { Act = r.ReadInt32(), Fee = r.ReadInt32() });
            GenericWriter<State>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Phase);
                w.WriteInt32(m.Fee);
                w.WriteInt32(m.Pot);
                w.WriteInt32(m.Creator);
                w.WriteVector3(m.Center); w.WriteVector3(m.Origin); w.WriteInt32(m.Serial); w.WriteBoolean(m.Solo); w.WriteBoolean(m.Stands);
                w.WriteSingle(m.Radius);
                w.WriteSingle(m.TimeLeft);
                w.WriteSingle(m.Reach);
                int n = m.Fighters?.Length ?? 0;
                w.WriteInt32(n);
                for (int i = 0; i < n; i++)
                {
                    w.WriteInt32(m.Fighters[i]);
                    w.WriteBoolean(m.Alive[i]);
                }
            });
            GenericReader<State>.SetRead(r =>
            {
                var s = new State
                {
                    Phase = r.ReadInt32(), Fee = r.ReadInt32(), Pot = r.ReadInt32(), Creator = r.ReadInt32(),
                    Center = r.ReadVector3(), Origin = r.ReadVector3(), Serial = r.ReadInt32(), Solo = r.ReadBoolean(), Stands = r.ReadBoolean(), Radius = r.ReadSingle(), TimeLeft = r.ReadSingle(), Reach = r.ReadSingle(),
                };
                int n = Mathf.Clamp(r.ReadInt32(), 0, 64);
                s.Fighters = new int[n];
                s.Alive = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    s.Fighters[i] = r.ReadInt32();
                    s.Alive[i] = r.ReadBoolean();
                }
                return s;
            });
            GenericWriter<Notice>.SetWrite((w, m) =>
            {
                w.WriteString(m.Text);
                w.WriteBoolean(m.Error);
                w.WriteBoolean(m.Big);
                w.WriteBoolean(m.Menu);
            });
            GenericReader<Notice>.SetRead(r => new Notice
            {
                Text = r.ReadStringAllocated(), Error = r.ReadBoolean(), Big = r.ReadBoolean(), Menu = r.ReadBoolean(),
            });
            manager.ServerManager.RegisterBroadcast<Request>(Handle);
            manager.ClientManager.RegisterBroadcast<State>(ReceiveState);
            manager.ClientManager.RegisterBroadcast<Notice>(ReceiveNotice);
        }

        internal static void Unregister(NetworkManager manager)
        {
            manager.ServerManager.UnregisterBroadcast<Request>(Handle);
            manager.ClientManager.UnregisterBroadcast<State>(ReceiveState);
            manager.ClientManager.UnregisterBroadcast<Notice>(ReceiveNotice);
        }

        /// <summary>Para os testes (DevBridge): manda um pedido como se fosse pelo menu.</summary>
        internal static void DevRequest(string act, int value = 0) => Send((Act)Enum.Parse(typeof(Act), act, true), value);

        internal static GameObject Ring => ring;

        private static void Send(Act act, int value = 0)
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            p.NetworkManager.ClientManager.Broadcast(new Request { Act = (int)act, Fee = value });
        }

        private static void Tell(Player p, string pt, string en, bool error = false, bool big = false, bool menu = true)
        {
            if (!p || !p.Owner.IsActive) return;
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new Notice { Text = T(pt, en), Error = error, Big = big, Menu = menu });
        }

        /// <summary>Servidor: mensagem no chat de um jogador só (o jogo só tem chat para todos).</summary>
        internal static void TellPlayer(Player p, string text)
        {
            if (!p || !p.Owner.IsActive) return;
            p.NetworkManager.ServerManager.Broadcast(p.Owner, new Notice { Text = text });
        }

        private static void TellAll(string pt, string en, bool big = false)
        {
            if (!net) return;
            net.ServerManager.Broadcast(new Notice { Text = T(pt, en), Big = big });
        }

        private static void TellFighters(string text, bool big)
        {
            foreach (var f in fighters)
            {
                var p = Find(f);
                if (p) p.NetworkManager.ServerManager.Broadcast(p.Owner, new Notice { Text = text, Big = big });
            }
        }

        private static State Snapshot() => new State
        {
            Phase = (int)phase,
            Fee = fee,
            Pot = (int)Math.Min(int.MaxValue, pot),
            Creator = fighters.FirstOrDefault(f => f.Steam == creator)?.Client ?? -1,
            Center = center, Origin = origin, Serial = serial, Solo = solo, Stands = stands,
            Radius = radius,
            TimeLeft = Inside(phase) ? Mathf.Max(0, endsAt - Time.time) : 0,
            Reach = reach,
            Fighters = fighters.Select(f => f.Client).ToArray(),
            Alive = fighters.Select(f => f.Alive).ToArray(),
        };

        private static void Sync()
        {
            dirty = false;
            nextSync = Time.time + 1f;
            if (net) net.ServerManager.Broadcast(Snapshot());
        }

        [HarmonyPatch(typeof(Player), "InitializePlayer")]
        private static class AskOnJoin
        {
            private static void Postfix(Player __instance)
            {
                if (__instance == Player.LocalPlayer) Send(Act.Ask);
            }
        }

        // ------------------------------------------------------------------ pedidos

        private static void Handle(NetworkConnection connection, Request request, Channel channel)
        {
            if (!ServerReady) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == connection);
            if (!p) return;
            try
            {
                switch ((Act)request.Act)
                {
                    case Act.Ask: p.NetworkManager.ServerManager.Broadcast(p.Owner, Snapshot()); break;
                    case Act.Create: Create(p, request.Fee); break;
                    case Act.Join: Join(p); break;
                    case Act.Leave: Leave(p); break;
                    case Act.Start: Begin(p); break;
                    case Act.Cancel: Cancel(p); break;
                    case Act.Preview: Preview(p); break;
                    case Act.Switch: if (phase == Phase.Preview && creator == p.SteamID) { stands = !stands; Move(p, stands); Sync(); } break;
                    case Act.Ready: if (request.Fee == serial && Inside(phase)) ready.Add(p.Owner.ClientId); break;
                    case Act.Failed: if (request.Fee == serial && Inside(phase) && phase != Phase.Closing && homes.ContainsKey(p.Owner.ClientId))
                        {
                            string who = PersonalWallet.NameOf(p);
                            Plugin.L.LogWarning($"[arena] {who} (mod {Handshake.Of(p) ?? "sem resposta"}) falhou ao montar a arena: {Handshake.FaultOf(p) ?? "(sem detalhe)"}");
                            Refund(T($"A arena falhou para {who}. Entradas devolvidas.", $"The arena failed for {who}. Entries refunded."));
                        }
                        break;
                }
            }
            catch (Exception e) { Plugin.L.LogError("[arena] pedido " + (Act)request.Act + ": " + e); }
        }

        private static void Create(Player p, int wanted)
        {
            if (phase != Phase.None) { Tell(p, "Já tem uma arena montada. Entre nela ou espere acabar.", "There's already an arena. Join it or wait.", true); return; }
            if (IsDead(p)) return;
            if (Outdated(p)) return;
            int price = Mathf.Clamp(wanted, 0, MaxFee);
            if (price > 0 && !PersonalWallet.TryTake(p, price, Currency.Dollar))
            {
                Tell(p, "Você não tem a entrada no bolso.", "You can't cover the entry fee.", true);
                return;
            }
            phase = Phase.Lobby;
            island = OnlineIslandManager.CurIsland;
            origin = p.Transform.position;
            center = origin + Vector3.up * 320f;
            radius = 24f;
            fee = price;
            pot = price;
            creator = p.SteamID;
            fighters.Clear();
            fighters.Add(new Fighter { Steam = p.SteamID, Client = p.Owner.ClientId, Name = PersonalWallet.NameOf(p) });
            Plugin.L.LogInfo($"[arena] {PersonalWallet.NameOf(p)} montou a arena em {center} (raio {radius}, entrada ${price})");
            TellAll($"{PersonalWallet.NameOf(p)} montou uma arena! Entrada ${price:N0}. Pausa → Arena para entrar.",
                $"{PersonalWallet.NameOf(p)} set up an arena! Entry ${price:N0}. Pause → Arena to join.");
            Sync();
        }

        /// <summary>Quem está na sala com outra versão do mod (ou sem o mod) não consegue entrar na arena: avisa quem pediu.</summary>
        private static bool Outdated(Player asker)
        {
            var bad = Handshake.Outdated();
            if (bad.Count == 0) return false;
            string list = string.Join(", ", bad);
            Plugin.L.LogWarning("[arena] recusada: versão diferente do mod em " + list);
            Tell(asker, $"A arena precisa de todos com o mod {Plugin.Version}. Fora de versão: {list}.",
                $"Everyone needs mod {Plugin.Version} for the arena. Out of date: {list}.", true);
            return true;
        }

        private static void Join(Player p)
        {
            if (phase != Phase.Lobby) { Tell(p, "Não tem fila aberta agora.", "No open queue right now.", true); return; }
            if (fighters.Any(f => f.Steam == p.SteamID)) return;
            if (fighters.Count >= MaxFighters) { Tell(p, "A arena está cheia.", "The arena is full.", true); return; }
            if (fee > 0 && !PersonalWallet.TryTake(p, fee, Currency.Dollar))
            {
                Tell(p, "Você não tem a entrada no bolso.", "You can't cover the entry fee.", true);
                return;
            }
            pot += fee;
            fighters.Add(new Fighter { Steam = p.SteamID, Client = p.Owner.ClientId, Name = PersonalWallet.NameOf(p) });
            TellAll($"{PersonalWallet.NameOf(p)} entrou na arena. Pote ${pot:N0}.", $"{PersonalWallet.NameOf(p)} joined the arena. Pot ${pot:N0}.");
            Sync();
        }

        private static void Leave(Player p)
        {
            var f = fighters.FirstOrDefault(x => x.Steam == p.SteamID);
            if (f == null) return;
            if (phase == Phase.Lobby)
            {
                if (f.Steam == creator) { Cancel(p); return; }
                fighters.Remove(f);
                pot -= fee;
                PersonalWallet.Give(p, fee);
                Tell(p, $"Você saiu da fila. ${fee:N0} de volta.", $"You left the queue. ${fee:N0} back.");
                Sync();
                return;
            }
            if (phase==Phase.Fight && f.Alive) Eliminate(f, T("desistiu", "gave up"));
        }

        private static void Begin(Player p)
        {
            if (phase != Phase.Lobby) return;
            if (p.SteamID != creator) { Tell(p, "Só quem montou a arena começa a luta.", "Only the arena's owner can start.", true); return; }
            DropMissing();
            if (fighters.Count < 2) { Tell(p, "Precisa de pelo menos dois lutadores.", "You need at least two fighters.", true); return; }
            if (Outdated(p)) return;

            Prepare(p);
        }

        private static void Cancel(Player p)
        {
            if (phase == Phase.None || phase == Phase.Closing) return;
            if (solo && p.SteamID == creator) { CloseDomain(); return; }
            bool host = p.SteamID == SteamUser.GetSteamID().m_SteamID;
            if (p.SteamID != creator && !host)
            {
                Tell(p, "Só quem montou a arena (ou o anfitrião) pode desmontar.", "Only the owner (or the host) can take it down.", true);
                return;
            }
            Refund(T($"{PersonalWallet.NameOf(p)} desmontou a arena. As entradas voltaram para os bolsos.",
                $"{PersonalWallet.NameOf(p)} took the arena down. Entry fees were refunded."));
        }

        /// <summary>Devolve a entrada de cada lutador e encerra a arena.</summary>
        private static void Refund(string message)
        {
            if (phase == Phase.Closing || phase == Phase.None) return;
            if (!solo) foreach (var f in fighters) PersonalWallet.GiveTo(f.Steam, fee);
            if (net) net.ServerManager.Broadcast(new Notice { Text = message });
            pot = 0; fee = 0;
            CloseDomain(); // quem já está no convés volta pela ruptura, não num corte seco
        }

        /// <summary>Antes de salvar ao fechar o servidor: o dinheiro retido volta para os bolsos.</summary>
        [HarmonyPatch(typeof(Server), nameof(Server.OnStopServer))]
        private static class RefundOnStop
        {
            private static void Prefix()
            {
                if (phase == Phase.None) return;
                if (!solo && phase != Phase.Closing) foreach (var f in fighters) PersonalWallet.GiveTo(f.Steam, fee);
                ReturnAll();
                ResetDomain();
                phase = Phase.None;
                fighters.Clear();
                pot = 0;
            }
        }

        private static void DropMissing()
        {
            foreach (var f in fighters.ToList())
            {
                if (Find(f)) continue;
                fighters.Remove(f);
                pot -= fee;
                PersonalWallet.GiveTo(f.Steam, fee);
                dirty = true;
            }
        }

        // ------------------------------------------------------------------ luta

        internal static void ServerTick()
        {
            if (phase == Phase.None || !ServerReady) return;
            float now = Time.time;
            if (IslandManager.IsLoading || OnlineIslandManager.CurIsland != island)
            {
                if (phase == Phase.Closing) { EndDomain(); return; }
                Refund(T("A partida mudou de ilha. A arena foi desmontada e as entradas voltaram.",
                    "The game moved to another island. The arena was taken down and fees refunded."));
                return;
            }
            if (Inside(phase) && DomainTick(now)) return;
            if (phase == Phase.Lobby)
            {
                if (!fighters.Any(f => f.Steam == creator && Find(f)))
                {
                    Refund(T("Quem montou a arena saiu. As entradas voltaram para os bolsos.", "The arena's owner left. Entry fees were refunded."));
                    return;
                }
                DropMissing();
            }
            else
            {
                foreach (var f in fighters)
                    if (f.Alive && !Find(f)) Eliminate(f, T("saiu da partida", "left the game"));
            }

            if (phase == Phase.Countdown)
            {
                int left = Mathf.CeilToInt(endsAt - now);
                if (left != lastCount && left > 0 && left <= 3)
                {
                    lastCount = left;
                    TellFighters(left.ToString(), true);
                }
                if (now >= endsAt)
                {
                    phase = Phase.Fight;
                    endsAt = now + FightSeconds;
                    TellFighters(T("LUTA!", "FIGHT!"), true);
                    dirty = true;
                }
            }
            else if (phase == Phase.Fight)
            {
                foreach (var f in fighters)
                {
                    if (!f.Alive) continue;
                    var p = Find(f);
                    if (!p) continue;
                    if (IsDead(p)) { Eliminate(f, T("caiu", "went down")); continue; }
                    var d = p.Transform.position - center;
                    d.y = 0;
                    if (d.magnitude <= radius + .75f) { f.OutSince = -1; continue; }
                    if (f.OutSince < 0)
                    {
                        f.OutSince = now;
                        Tell(p, $"Volte para a arena! {OutGrace:0} s", $"Get back in the arena! {OutGrace:0} s", true, false, false);
                    }
                    else if (now - f.OutSince > OutGrace) Eliminate(f, T("saiu do ringue", "left the ring"));
                }
                int alive = fighters.Count(f => f.Alive);
                if (alive <= 1) { Finish(false); return; }
                if (now >= endsAt) { Finish(true); return; }
            }
            if (dirty || (phase != Phase.Lobby && now >= nextSync)) Sync();
        }

        private static void Eliminate(Fighter f, string why)
        {
            if (!f.Alive) return;
            f.Alive = false;
            f.DiedAt = Time.time;
            var eliminated = Find(f);
            if (eliminated && InPlay(phase)) Move(eliminated, true);
            int left = fighters.Count(x => x.Alive);
            Plugin.L.LogInfo($"[arena] {f.Name} fora ({why}); restam {left}");
            TellAll($"{f.Name} está fora da arena ({why}). Restam {left}.", $"{f.Name} is out of the arena ({why}). {left} left.");
            dirty = true;
        }

        private static void Finish(bool timeUp)
        {
            var winners = fighters.Where(f => f.Alive).ToList();
            if (winners.Count == 0 && fighters.Count > 0)
            {
                // todos caíram juntos (explosão): quem caiu por último divide
                float last = fighters.Max(f => f.DiedAt);
                winners = fighters.Where(f => f.DiedAt >= last - .5f).ToList();
            }
            long share = winners.Count > 0 ? pot / winners.Count : 0;
            for (int i = 0; i < winners.Count; i++)
                PersonalWallet.GiveTo(winners[i].Steam, share + (i == 0 ? pot - share * winners.Count : 0));
            string names = string.Join(", ", winners.Select(w => w.Name));
            Plugin.L.LogInfo($"[arena] fim ({(timeUp ? "tempo" : "último vivo")}): {names} levam ${pot}");
            if (winners.Count == 1)
                TellAll($"{names} venceu a arena e levou ${pot:N0}!", $"{names} won the arena and took ${pot:N0}!", true);
            else if (winners.Count > 1)
                TellAll($"Fim do tempo! {names} dividem ${pot:N0}.", $"Time's up! {names} split ${pot:N0}.", true);
            pot = 0; fee = 0;
            CloseDomain();
        }

        private static bool? forced;

        /// <summary>
        /// true: o tiro vale mesmo sem fogo amigo (lutador contra lutador); false: não vale (lutador contra quem
        /// está fora, ou qualquer tiro de/para lutador na contagem); null: regra normal do jogo.
        /// </summary>
        internal static bool? Rule(Player victim, Player attacker)
        {
            if (!victim || !attacker || victim == attacker) return null;
            Phase now;
            bool v, a;
            if (ServerReady)
            {
                now = phase;
                v = fighters.Any(f => f.Alive && f.Steam == victim.SteamID);
                a = fighters.Any(f => f.Alive && f.Steam == attacker.SteamID);
            }
            else
            {
                now = Seen.Phase;
                v = Seen.IsAlive(victim.Owner.ClientId);
                a = Seen.IsAlive(attacker.Owner.ClientId);
            }
            if (Inside(now)) return now == Phase.Fight && v && a;
            return null;
        }

        [HarmonyPatch(typeof(ServerSettings), nameof(ServerSettings.UseFriendlyFire), MethodType.Getter)]
        private static class FriendlyFire
        {
            private static bool Prefix(ref bool __result)
            {
                if (!forced.HasValue) return true;
                __result = forced.Value;
                return false;
            }
        }

        private static readonly AccessTools.FieldRef<PlayerVitals, Player> VitalsOwner =
            AccessTools.FieldRefAccess<PlayerVitals, Player>("_player");

        [HarmonyPatch(typeof(PlayerVitals), nameof(PlayerVitals.LocalHit))]
        private static class ClientHit
        {
            private static void Prefix(PlayerVitals __instance, Player playerWhoHit, bool fromNpc) =>
                forced = fromNpc ? null : Rule(VitalsOwner(__instance), playerWhoHit);

            private static void Finalizer() => forced = null;
        }

        [HarmonyPatch]
        private static class ServerHit
        {
            private static MethodBase TargetMethod() =>
                AccessTools.GetDeclaredMethods(typeof(Server)).First(m => m.Name.StartsWith("RpcLogic___HitPlayer___", StringComparison.Ordinal));

            private static bool Prefix(object[] __args)
            {
                var victim = __args.Length > 0 ? __args[0] as Player : null;
                var attacker = __args.Length > 5 ? __args[5] as Player : null;
                forced = Rule(victim, attacker);
                return forced != false && !Shielded(victim) && !Shielded(attacker);
            }

            private static void Finalizer() => forced = null;
        }
    }
}
