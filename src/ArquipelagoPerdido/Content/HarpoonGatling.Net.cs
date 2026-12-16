using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Util;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Rede da gatling. O anfitriao guarda, por arpao (ObjectId), se esta montada, quantos arpoes tem a esteira (na
    /// hora do ultimo engate ou de desmontar) e o ultimo dono (Steam ID, para o save); cada mudanca vai a todos (State).
    /// Quem entra no meio pede a lista (Snapshot) e aplica sem animacao. O giro so manda as viradas (Spin), repassadas
    /// aos outros. O R pede um engate (Arm): de um caixote no chao ou dos arpoes soltos; o resultado vai a todos (Belt).
    /// </summary>
    internal sealed partial class HarpoonGatling
    {
        private struct ClientState { public bool Mounted; public int Drum, Version; public float AnimateUntil; }

        private sealed class SrvState { public bool Mounted; public int Drum, Version; public ulong Owner; }

        private static readonly Dictionary<int, SrvState> ServerStates = new Dictionary<int, SrvState>();
        private static readonly Dictionary<int, ClientState> ClientStates = new Dictionary<int, ClientState>();
        private static readonly Dictionary<int, bool> ClientSpin = new Dictionary<int, bool>();
        private static readonly Dictionary<int, NetworkConnection> SpinBy = new Dictionary<int, NetworkConnection>();

        /// <summary>
        /// Anfitriao: a contagem da esteira em que da para acreditar. O cliente diz quanto tem; a copia do anfitriao
        /// desconta cada tiro que ve. Vale o menor: o cliente pode perder arpoes numa dessincronia, nunca ganhar.
        /// </summary>
        private static int Trusted(int id, int claimed)
        {
            int c = Mathf.Clamp(claimed, 0, BeltCap);
            var g = Live.FirstOrDefault(x => x && x._id == id);
            return g && g._mounted ? Mathf.Min(c, Mathf.Clamp(g._weapon.Ammo, 0, BeltCap)) : c;
        }
        private static int _serverVersion;

        private static bool RemoteSpin(int id) => id >= 0 && ClientSpin.TryGetValue(id, out bool on) && on;

        private static void Forget(int id)
        {
            if (id < 0) return;
            ClientStates.Remove(id);
            ClientSpin.Remove(id);
            ServerStates.Remove(id);
        }

        /// <summary>Anfitriao abrindo um mundo: nada montado.</summary>
        internal static void StartWorld()
        {
            ServerStates.Clear();
            SpinBy.Clear();
            GatlingRules.ClearSnapshots();
            _serverVersion = 0;
        }

        // ------------------------------------------------------------------ mensagens

        private struct Toggle : IBroadcast { public int ItemId, Drum; public bool Mount; }
        private struct State : IBroadcast { public int ItemId, Drum, Version; public bool Mounted, Animate; }
        private struct SpinMsg : IBroadcast { public int ItemId; public bool On; }
        private struct Arm : IBroadcast { public int ItemId, CrateId, Count; }
        private struct ArmFail : IBroadcast { public int ItemId; public string Text; }
        private struct Belt : IBroadcast { public int ItemId, Count; public Vector3 Anchor; public float Yaw; public bool FromCrate; }
        private struct Snapshot : IBroadcast { }

        private static NetworkManager Net => Player.LocalPlayer ? Player.LocalPlayer.NetworkManager : null;

        private static void SendToggle(int id, bool mount, int drum) => Net?.ClientManager.Broadcast(new Toggle { ItemId = id, Mount = mount, Drum = drum });
        private static void SendSpin(int id, bool on) { if (id >= 0) Net?.ClientManager.Broadcast(new SpinMsg { ItemId = id, On = on }); }
        private static void SendArm(int id, int crate, int count) => Net?.ClientManager.Broadcast(new Arm { ItemId = id, CrateId = crate, Count = count });

        /// <summary>Jogador local entrou: limpa o que sabia e pede a lista do anfitriao.</summary>
        internal static void RequestSnapshot()
        {
            ClientStates.Clear();
            ClientSpin.Clear();
            Net?.ClientManager.Broadcast(new Snapshot());
        }

        internal static void Register(NetworkManager net)
        {
            GenericWriter<Toggle>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteInt32(m.Drum); w.WriteBoolean(m.Mount); });
            GenericReader<Toggle>.SetRead(r => new Toggle { ItemId = r.ReadInt32(), Drum = r.ReadInt32(), Mount = r.ReadBoolean() });
            GenericWriter<State>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteInt32(m.Drum); w.WriteInt32(m.Version); w.WriteBoolean(m.Mounted); w.WriteBoolean(m.Animate); });
            GenericReader<State>.SetRead(r => new State { ItemId = r.ReadInt32(), Drum = r.ReadInt32(), Version = r.ReadInt32(), Mounted = r.ReadBoolean(), Animate = r.ReadBoolean() });
            GenericWriter<SpinMsg>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteBoolean(m.On); });
            GenericReader<SpinMsg>.SetRead(r => new SpinMsg { ItemId = r.ReadInt32(), On = r.ReadBoolean() });
            GenericWriter<Arm>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteInt32(m.CrateId); w.WriteInt32(m.Count); });
            GenericReader<Arm>.SetRead(r => new Arm { ItemId = r.ReadInt32(), CrateId = r.ReadInt32(), Count = r.ReadInt32() });
            GenericWriter<ArmFail>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteString(m.Text); });
            GenericReader<ArmFail>.SetRead(r => new ArmFail { ItemId = r.ReadInt32(), Text = r.ReadStringAllocated() });
            GenericWriter<Belt>.SetWrite((w, m) => { w.WriteInt32(m.ItemId); w.WriteInt32(m.Count); w.WriteVector3(m.Anchor); w.WriteSingle(m.Yaw); w.WriteBoolean(m.FromCrate); });
            GenericReader<Belt>.SetRead(r => new Belt { ItemId = r.ReadInt32(), Count = r.ReadInt32(), Anchor = r.ReadVector3(), Yaw = r.ReadSingle(), FromCrate = r.ReadBoolean() });
            GenericWriter<Snapshot>.SetWrite((w, m) => w.WriteBoolean(true));
            GenericReader<Snapshot>.SetRead(r => { r.ReadBoolean(); return new Snapshot(); });

            net.ServerManager.RegisterBroadcast<Toggle>(OnToggle);
            net.ServerManager.RegisterBroadcast<SpinMsg>(OnSpinServer);
            net.ServerManager.RegisterBroadcast<Arm>(OnArm);
            net.ServerManager.RegisterBroadcast<Snapshot>(OnSnapshot);
            net.ClientManager.RegisterBroadcast<State>(OnState);
            net.ClientManager.RegisterBroadcast<SpinMsg>(OnSpinClient);
            net.ClientManager.RegisterBroadcast<ArmFail>(OnArmFail);
            net.ClientManager.RegisterBroadcast<Belt>(OnBeltClient);
        }

        internal static void Unregister(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<Toggle>(OnToggle);
            net.ServerManager.UnregisterBroadcast<SpinMsg>(OnSpinServer);
            net.ServerManager.UnregisterBroadcast<Arm>(OnArm);
            net.ServerManager.UnregisterBroadcast<Snapshot>(OnSnapshot);
            net.ClientManager.UnregisterBroadcast<State>(OnState);
            net.ClientManager.UnregisterBroadcast<SpinMsg>(OnSpinClient);
            net.ClientManager.UnregisterBroadcast<ArmFail>(OnArmFail);
            net.ClientManager.UnregisterBroadcast<Belt>(OnBeltClient);
        }

        // ------------------------------------------------------------------ anfitriao

        private static Player Sender(NetworkConnection c) => PlayerManager.Players.FirstOrDefault(x => x && x.Owner == c && !x.IsDeinitializing);

        /// <summary>O arpao que o jogador segura, se for o do pedido.</summary>
        private static Item HeldArpao(Player p, int id)
        {
            var h = p && p.Holding ? p.Holding.HeldItem : null;
            return h && h.ID == WeaponPowers.Arpao && h.ObjectId == id && !h.IsDeinitializing ? h : null;
        }

        private static void OnToggle(NetworkConnection sender, Toggle m, Channel channel)
        {
            var p = Sender(sender);
            var h = HeldArpao(p, m.ItemId);
            if (!h) return;
            if (!ServerStates.TryGetValue(m.ItemId, out var cur)) ServerStates[m.ItemId] = cur = new SrvState();
            if (m.Mount && !HarpoonWorkshop.HasGatling(h)) return;
            if (m.Mount == cur.Mounted) { Publish(m.ItemId, false, sender); return; } // ja esta assim: so reenvia
            if (!m.Mount) cur.Drum = Trusted(m.ItemId, m.Drum); // a esteira enrola no carretel
            cur.Mounted = m.Mount;
            cur.Version = ++_serverVersion;
            cur.Owner = p.SteamID;
            Plugin.L.LogInfo($"[gatling] {p.name}: {(m.Mount ? "monta" : "tira")} a gatling do arpao #{m.ItemId} (esteira {cur.Drum})");
            Publish(m.ItemId, true, null);
        }

        /// <summary>Manda o estado de um arpao a todos (to = null) ou a uma conexao.</summary>
        private static void Publish(int id, bool animate, NetworkConnection to)
        {
            if (!ServerStates.TryGetValue(id, out var st)) return;
            var msg = new State { ItemId = id, Mounted = st.Mounted, Drum = st.Drum, Version = st.Version, Animate = animate };
            var net = InstanceFinderNet();
            if (!net) return;
            if (to != null) net.ServerManager.Broadcast(to, msg);
            else net.ServerManager.Broadcast(msg);
        }

        private static NetworkManager InstanceFinderNet() => FishNet.InstanceFinder.NetworkManager;

        private static void OnSnapshot(NetworkConnection sender, Snapshot m, Channel channel)
        {
            if (sender == null || !GatlingRules.AllowSnapshot(sender.ClientId, Time.unscaledTime)) return;
            foreach (var id in ServerStates.Keys.ToList())
            {
                // montada: a esteira de agora, nao a do ultimo engate
                var g = Live.FirstOrDefault(x => x && x._id == id);
                if (g && g._mounted) ServerStates[id].Drum = g._weapon.Ammo;
                Publish(id, false, sender);
            }
        }

        private static void OnSpinServer(NetworkConnection sender, SpinMsg m, Channel channel)
        {
            var p = Sender(sender);
            if (!p) return;
            // girar: so quem segura o arpao; parar: so quem fez girar (ou quem segura)
            if (m.On) { if (!HeldArpao(p, m.ItemId)) return; SpinBy[m.ItemId] = sender; }
            else if (!(SpinBy.TryGetValue(m.ItemId, out var by) && by == sender) && !HeldArpao(p, m.ItemId)) return;
            else SpinBy.Remove(m.ItemId);
            var net = InstanceFinderNet();
            if (!net) return;
            foreach (var c in net.ServerManager.Clients.Values)
                if (c != null && c != sender && c.IsActive) net.ServerManager.Broadcast(c, m);
        }

        private static void OnArm(NetworkConnection sender, Arm m, Channel channel)
        {
            var p = Sender(sender);
            if (!p) return;
            var h = HeldArpao(p, m.ItemId);
            if (!h || !ServerStates.TryGetValue(m.ItemId, out var st) || !st.Mounted) { Fail(sender, m.ItemId, ""); return; }
            int cur = Trusted(m.ItemId, m.Count), add;
            var anchor = Vector3.zero;
            float yaw = 0f;
            bool fromCrate = m.CrateId >= 0;
            if (fromCrate)
            {
                var net = InstanceFinderNet();
                Item crate = null;
                if (net && net.ServerManager.Objects.Spawned.TryGetValue(m.CrateId, out var nob) && nob) crate = nob.GetComponent<Item>();
                if (!HarpoonCrate.Is(crate) || crate.IsDeinitializing || crate.IsInInventory || crate.SyncedHolder ||
                    (crate.transform.position - WeaponPowers.OwnerPos(p)).sqrMagnitude > (ArmReach + 1.5f) * (ArmReach + 1.5f))
                { Fail(sender, m.ItemId, ModText.Pick("Chegue mais perto do caixote.", "Get closer to the crate.")); return; }
                if (cur + HarpoonCrate.Size > BeltCap)
                { Fail(sender, m.ItemId, ModText.Pick("A esteira já está comprida.", "The belt is already long.")); return; }
                add = HarpoonCrate.Size;
                anchor = crate.transform.position;
                yaw = crate.transform.eulerAngles.y;
                crate.Despawn();
            }
            else
            {
                add = HarpoonFeixes.TakeUpTo(p, BeltCap - cur);
                if (add <= 0) { Fail(sender, m.ItemId, ModText.Pick("Sem arpões soltos guardados.", "No loose harpoons stored.")); return; }
            }
            st.Drum = cur + add;
            st.Owner = p.SteamID;
            Plugin.L.LogInfo($"[gatling] {p.name}: engatou {add} arpoes {(fromCrate ? "do caixote" : "soltos")} no arpao #{m.ItemId} (esteira {st.Drum})");
            InstanceFinderNet()?.ServerManager.Broadcast(new Belt { ItemId = m.ItemId, Count = st.Drum, Anchor = anchor, Yaw = yaw, FromCrate = fromCrate });
        }

        private static void Fail(NetworkConnection to, int id, string text) =>
            InstanceFinderNet()?.ServerManager.Broadcast(to, new ArmFail { ItemId = id, Text = text });

        /// <summary>Anfitriao: arpoes nas esteiras de cada dono agora (para o save virar arpao solto).</summary>
        internal static Dictionary<ulong, int> BeltsByOwner()
        {
            var r = new Dictionary<ulong, int>();
            foreach (var kv in ServerStates)
            {
                if (kv.Value.Owner == 0) continue;
                var g = Live.FirstOrDefault(x => x && x._id == kv.Key);
                int n = g && g._mounted ? g._weapon.Ammo : kv.Value.Drum;
                if (n <= 0) continue;
                r[kv.Value.Owner] = (r.TryGetValue(kv.Value.Owner, out int had) ? had : 0) + n;
            }
            return r;
        }

        // ------------------------------------------------------------------ clientes

        private static void OnState(State m, Channel channel)
        {
            ClientStates[m.ItemId] = new ClientState { Mounted = m.Mounted, Drum = m.Drum, Version = m.Version, AnimateUntil = m.Animate ? Time.time + 0.5f : 0f };
            if (!m.Mounted) ClientSpin.Remove(m.ItemId);
        }

        private static void OnSpinClient(SpinMsg m, Channel channel) => ClientSpin[m.ItemId] = m.On;

        private static void OnArmFail(ArmFail m, Channel channel)
        {
            var g = Live.FirstOrDefault(x => x && x._id == m.ItemId);
            if (g) g.OnArmFailed(m.Text);
        }

        private static void OnBeltClient(Belt m, Channel channel)
        {
            var g = Live.FirstOrDefault(x => x && x._id == m.ItemId);
            if (g) g.OnBelt(m.Count, m.Anchor, m.Yaw, m.FromCrate);
        }
    }
}
