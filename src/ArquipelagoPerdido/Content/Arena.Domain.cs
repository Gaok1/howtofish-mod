using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal static partial class Arena
    {
        internal const float OpenTime = 2.4f, CloseTime = 2.6f;
        private static Vector3 origin;
        private static float reach;
        private static int serial;
        private static bool solo, stands;
        private sealed class Home
        {
            public Vector3 Pos, BoatLocal;
            public bool OnBoat, Moved;
            public float Yaw, LastMove;
            public int Hp, Fire, Poison, Hunger;
        }
        private static readonly Dictionary<int,Home> homes = new Dictionary<int,Home>();
        private static readonly HashSet<int> ready = new HashSet<int>();
        /// <summary>Raio da sombra aos <paramref name="age"/> s da abertura: parada na invocação, alcança <paramref name="reach"/> aos 2,2 s.</summary>
        private static float FrontRadius(float age, float reach) => reach * Mathf.SmoothStep(0, 1, (age - .6f) / 1.6f);
        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y; return Vector3.Distance(a, b); }
        private static readonly AccessTools.FieldRef<PlayerCamera, Vector3> LookRot = AccessTools.FieldRefAccess<PlayerCamera, Vector3>("_rot");
        /// <summary>Para onde o jogador olha, sem o tremor de câmera (que entra na rotação da câmera local).</summary>
        private static float LookYaw(Player p) => p == Player.LocalPlayer && p.Camera ? LookRot(p.Camera).y : p.CamObject.eulerAngles.y;
        private static bool Inside(Phase s) => s != Phase.None && s != Phase.Lobby;
        private static bool InPlay(Phase s) => s == Phase.Fight || s == Phase.Countdown || s == Phase.Preview;
        private static IEnumerable<Player> Online => PlayerManager.Players.Where(p => p && p.Owner.IsActive && !p.IsDeinitializing);
        private static void ResetDomain()
        {
            homes.Clear(); ready.Clear(); solo = stands = false; fee = 0;
        }
        private static void Preview(Player p)
        {
            if (phase != Phase.None || IsDead(p) || Online.Count() != 1)
            {
                Tell(p,"A prévia exige uma sala solo sem luta.", "Preview requires a solo room without a fight.",true);
                return;
            }
            solo = true; creator = p.SteamID; island = OnlineIslandManager.CurIsland;
            pot = fee = 0; radius = 24;
            fighters.Clear();
            fighters.Add(new Fighter { Steam = creator, Client = p.Owner.ClientId, Name = PersonalWallet.NameOf(p) });
            Prepare(p);
        }
        private static void Prepare(Player p)
        {
            origin = p.Transform.position;
            center = origin + Vector3.up * 320;
            serial++; homes.Clear(); ready.Clear(); stands = false;
            phase = Phase.Preparing; endsAt = Time.time + 18;
            foreach (var x in Online) Remember(x);
            Sync();
        }
        private static void Remember(Player p)
        {
            var t = p.Transform; var v = p.Vitals;
            bool boat = p.Movement.OnBoat && BoatManager.Boat;
            homes[p.Owner.ClientId] = new Home { Pos = t.position, Yaw = LookYaw(p),
                OnBoat = boat, BoatLocal = boat ? BoatManager.Boat.VisualBoat.InverseTransformPoint(t.position) : default,
                Hp = v.Health, Fire = v._syncedFire.Value, Poison = v._syncedPoison.Value, Hunger = v._syncedFullness.Value };
        }
        private static Vector3 Slot(Vector3 c, int client, int[] roster, bool seated)
        {
            int i = Array.IndexOf(roster,client);
            int n = roster.Length;
            float a = seated || i < 0 ? (client & 7) * Mathf.PI / 4 : i * Mathf.PI * 2 / Mathf.Max(n,1);
            float r = seated ? 27.58f : n == 2 ? 11.5f : 20;
            return c + new Vector3(Mathf.Cos(a)*r, seated ? 7.05f : 1.05f, Mathf.Sin(a)*r);
        }
        private static void Move(Player p, bool seated, bool keepYaw = false)
        {
            if (!homes.TryGetValue(p.Owner.ClientId,out var h) || IsDead(p)) return;
            var spot = Slot(center,p.Owner.ClientId,fighters.Select(f=>f.Client).ToArray(),seated);
            var d = center - spot;
            if (BoatManager.Boat && BoatManager.Boat.Driver == p) BoatManager.Boat.TrySetDriver(null);
            if (!h.Moved)
            {
                p.Vitals._syncedFire.Value = p.Vitals._syncedPoison.Value = 0;
                if (!seated) p.Vitals.Heal(100);
            }
            h.Moved = true; h.LastMove = Time.time;
            p.RPCTeleport(p.Owner,spot,keepYaw?LookYaw(p):Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
        }
        private static void ReturnAll()
        {
            foreach (var p in Online)
            {
                if (!homes.TryGetValue(p.Owner.ClientId,out var h) || !h.Moved) continue;
                var v=p.Vitals;
                if (v.Health>0 && h.Hp>0) v._syncedHealth.Value=h.Hp;
                v._syncedFire.Value=h.Fire; v._syncedPoison.Value=h.Poison; v._syncedFullness.Value=h.Hunger;
                if (IslandManager.IsLoading || OnlineIslandManager.CurIsland!=island) continue;
                var at=h.OnBoat && BoatManager.Boat ? BoatManager.Boat.VisualBoat.TransformPoint(h.BoatLocal) : h.Pos;
                p.RPCTeleport(p.Owner,at+Vector3.up*.12f,h.Yaw);
                h.Moved=false;
            }
        }
        private static void EndDomain()
        {
            ReturnAll(); ResetDomain(); phase = Phase.None; fighters.Clear(); creator=0; pot=0; Sync();
        }
        private static void CloseDomain()
        {
            if (phase==Phase.Closing) return;
            if (!homes.Values.Any(h=>h.Moved)) { EndDomain(); return; }
            phase=Phase.Closing; endsAt=Time.time+CloseTime; Sync();
        }
        private static bool DomainTick(float now)
        {
            if (phase==Phase.Closing) { if (now>=endsAt) EndDomain(); return true; }
            var players=Online.ToArray();
            if (solo && players.Length!=1) { EndDomain(); return true; }
            foreach (var p in players)
                if (!homes.ContainsKey(p.Owner.ClientId)) { Remember(p); Sync(); }
            if (!solo && phase!=Phase.Fight && fighters.Count(f=>f.Alive && !IsDead(Find(f)))<2)
            {
                Refund(T("Faltaram lutadores. Entradas devolvidas.","Not enough fighters. Entries refunded.")); return true;
            }
            if (phase==Phase.Preparing)
            {
                if (now>=endsAt)
                {
                    string slow=string.Join(", ",players.Where(x=>!ready.Contains(x.Owner.ClientId)).Select(x=>PersonalWallet.NameOf(x)+" (mod "+(Handshake.Of(x)??"sem resposta")+")"));
                    Plugin.L.LogWarning("[arena] a arena não carregou a tempo para: "+slow);
                    Refund(T($"A arena não carregou para {slow}. Entradas devolvidas.",$"The arena didn't load for {slow}. Entries refunded."));
                }
                else if (players.All(p=>ready.Contains(p.Owner.ClientId)))
                {
                    reach=Mathf.Max(30,players.Max(p=>Flat(p.Transform.position,origin))+4);
                    phase=Phase.Opening; endsAt=now+OpenTime; Sync();
                }
                return true;
            }
            if (phase==Phase.Opening)
            {
                float front=now<endsAt?FrontRadius(OpenTime-(endsAt-now),reach):float.MaxValue;
                foreach (var p in players)
                    if (!homes[p.Owner.ClientId].Moved && SwallowAt(Flat(p.Transform.position,origin))<front) Move(p,solo?stands:!Active(p),true);
                if (now<endsAt) return true;
                phase=solo?Phase.Preview:Phase.Countdown; endsAt=now+CountdownSeconds; lastCount=-1;
                Sync(); return true;
            }
            foreach (var p in players)
            {
                var h=homes[p.Owner.ClientId];
                if (!h.Moved && !IsDead(p)) { if(ready.Contains(p.Owner.ClientId)) Move(p,true); continue; }
                if (now-h.LastMove<.8f) continue;
                var delta=p.Transform.position-center;
                float y=delta.y;delta.y=0;
                bool seat=solo?stands:!Active(p);
                if (seat && (delta.magnitude<26.65f || delta.magnitude>35.95f || y<5.7f || y>15f)) Move(p,true);
                else if (!seat && (y < -1.5f || y>12 || delta.magnitude>26 || (phase==Phase.Countdown && delta.magnitude>24)))
                {
                    if (phase==Phase.Fight) Knockout(p); else Move(p,false);
                }
            }
            return solo;
        }
        private static bool Active(Player p) => fighters.Any(f=>f.Client==p.Owner.ClientId && f.Alive && f.Steam==p.SteamID);
        private static bool Shielded(Player p)
        {
            if (!p) return false;
            if (ServerReady) return Inside(phase) && (phase!=Phase.Fight || !Active(p));
            return Inside(Seen.Phase) && (Seen.Phase!=Phase.Fight || !Seen.IsAlive(p.Owner.ClientId));
        }
        private static void Knockout(Player p)
        {
            var f=fighters.FirstOrDefault(x=>x.Alive && x.Client==p.Owner.ClientId);
            if (f!=null) { Eliminate(f,T("nocauteado","knocked out")); dirty=true; }
        }
        [HarmonyPatch(typeof(PlayerVitals),nameof(PlayerVitals.TakeDamage))]
        private static class DomainDamage
        {
            static bool Prefix(PlayerVitals __instance,int amount,bool ignoreInvulnerability,float ____invulnerableUntil)
            {
                if (!ServerReady || !Inside(phase)) return true;
                var p=VitalsOwner(__instance);
                if (!p || Shielded(p)) return false;
                if ((!ignoreInvulnerability && Time.time<____invulnerableUntil) || PlayerManager.InGodMode) return true;
                if (Mathf.Abs((int)(amount*ServerSettings.DamageMultiplier))<__instance.Health) return true;
                Knockout(p);
                return false;
            }
        }
        [HarmonyPatch(typeof(PlayerVitals),"TickUpdate")]
        private static class DomainSuspend
        {
            static bool Prefix() => !Inside(phase);
        }
        [HarmonyPatch]
        private static class DomainInput
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var name in new[]{"PrimaryInput","SecondaryInput","DropInput","PickUpInput","ReloadInput","ScanForInteractable","ScanForGrabbableItem"})
                    yield return AccessTools.Method(typeof(PlayerHolding),name);
            }
            static bool Prefix(Player ____player) => !Shielded(____player);
        }
        [HarmonyPatch(typeof(PlayerMovement),nameof(PlayerMovement.Knockback))]
        private static class DomainForce
        {
            static bool Prefix(Player ____player) => !Shielded(____player);
        }
    }
}
