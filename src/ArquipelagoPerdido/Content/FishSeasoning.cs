using System;
using System.Globalization;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: temperar o peixe. O jogador segura uma dose, olha para um peixe abatido a ate 3 m (no chao, na grelha, na
    /// agua, onde ele estiver) e aperta o botao esquerdo: a dose some e o valor de venda ganha o bonus do tempero na hora.
    /// Nao depende da grelha nem do cozimento. Um tempero por peixe (SeasonedCatch, que vai no save).
    ///
    /// O cliente so pede (SpiceNet.Use). Quem confere, gasta a dose e da o bonus e o anfitriao, que avisa todos pelo
    /// SpiceNet.Seasoned: o chiado, o brilho e a marca do tempero no peixe (SpiceCrust).
    /// </summary>
    internal static class FishSeasoning
    {
        // ------------------------------------------------------------------ valores do spec

        /// <summary>Bonus no valor de venda, por SpiceKind: Sal de Coral, Cristal Glacial, Pimenta Amaldicoada.</summary>
        private static readonly float[] Bonuses = { 1.5f, 1.8f, 2.5f };

        internal static float Bonus(SpiceKind kind) => Bonuses[Mathf.Clamp((int)kind, 0, Bonuses.Length - 1)];

        /// <summary>Alcance da dose (da camera ate o peixe).</summary>
        internal const float Reach = 3f;

        /// <summary>Folga do anfitriao na distancia jogador-peixe (a camera fica acima dos pes e o peixe tem tamanho).</summary>
        internal const float ReachSlack = 5f;

        private const string Sizzle = "tempero_chiado";

        // ------------------------------------------------------------------ mira (cliente)

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private const float AimRadius = 0.15f;

        /// <summary>
        /// Criatura que o jogador mira a ate 3 m (pelo colisor de pegar, camada Item, como o jogo acha o item sob a mira;
        /// raio fino e, se nao achar nada, um tubo de 15 cm). Parede ou chao no meio bloqueia. Viva ou morta: quem confere
        /// e o anfitriao, que diz o motivo da recusa.
        /// </summary>
        internal static Item Aimed(Player p)
        {
            var cam = p && p.Camera ? p.Camera.CamTransform : null;
            if (!cam) return null;
            var from = cam.position;
            var dir = cam.forward;
            var fish = Nearest(Physics.RaycastNonAlloc(from, dir, Hits, Reach, GameInfo.ItemLayer, QueryTriggerInteraction.Collide));
            if (!fish) fish = Nearest(Physics.SphereCastNonAlloc(from, AimRadius, dir, Hits, Reach, GameInfo.ItemLayer, QueryTriggerInteraction.Collide));
            if (!fish) return null;
            var to = Center(fish);
            var line = to - from;
            if (Physics.Raycast(from, line, out var wall, line.magnitude, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) &&
                wall.transform.CompareTag("Level")) return null;
            return fish;
        }

        private static Item Nearest(int count)
        {
            Item best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var it = Hits[i].collider ? ItemManager.Get(Hits[i].collider) : null;
                if (!it || it.IsDestroying || !it.Creature || it.DeadPlayer || it.SyncedHolder || Hits[i].distance >= bestDist) continue;
                best = it;
                bestDist = Hits[i].distance;
            }
            return best;
        }

        private static Vector3 Center(Item fish) => fish.Rig ? fish.Rig.worldCenterOfMass : fish.transform.position;

        // ------------------------------------------------------------------ usar a dose (cliente)

        private static float nextUse;

        /// <summary>Clique esquerdo com a dose na mao (so o dono): mira o peixe e pede ao anfitriao.</summary>
        [HarmonyPatch(typeof(Item), nameof(Item.PrimaryInput))]
        private static class UseDose
        {
            private static void Postfix(Item __instance)
            {
                try
                {
                    if (!__instance || !SpiceItems.KindOf(__instance).HasValue) return;
                    var p = __instance.Holder;
                    if (!p || p != Player.LocalPlayer || p.Owner == null || !p.Owner.IsLocalClient) return;
                    if (Time.unscaledTime < nextUse) return;
                    nextUse = Time.unscaledTime + 0.35f;
                    var fish = Aimed(p);
                    if (!fish)
                    {
                        LocalNotice(MsgNoFish.pt, MsgNoFish.en);
                        return;
                    }
                    if (!SpiceNet.SendUse(fish.ObjectId, __instance.ObjectId))
                        LocalNotice("Sem conexão com o anfitrião.", "No connection to the host.");
                }
                catch (Exception e) { Plugin.L.LogWarning("[tempero] usar a dose: " + e.Message); }
            }
        }

        /// <summary>Aviso que nao passa pelo anfitriao (mesmo jeito do Notice: som de erro e chat).</summary>
        private static void LocalNotice(string pt, string en)
        {
            AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            ChatManager.ChatMessage(ModText.Pick(pt, en));
        }

        // ------------------------------------------------------------------ aplicar (anfitriao)

        private static bool IsHost => Server.Instance && Server.Instance.IsServerInitialized;

        /// <summary>Anfitriao: um jogador usou uma dose. IDs negativos ou desconhecidos (como os do qa_tempero_rede) sao ignorados.</summary>
        private static void OnUse(Player p, SpiceNet.Use m)
        {
            if (!IsHost || !p || m.Dose < 0 || m.Fish < 0) return;
            var dose = ById(m.Dose);
            if (!dose || !SpiceItems.KindOf(dose).HasValue) return;
            TryApply(p, ById(m.Fish), dose);
        }

        /// <summary>Item da rede pelo ObjectId (servidor e, se nao achar, cliente).</summary>
        internal static Item ById(int id)
        {
            if (id < 0) return null;
            NetworkObject nob = null;
            var sm = InstanceFinder.ServerManager;
            if (sm && sm.Started && sm.Objects != null) sm.Objects.Spawned.TryGetValue(id, out nob);
            var cm = InstanceFinder.ClientManager;
            if (!nob && cm && cm.Started && cm.Objects != null) cm.Objects.Spawned.TryGetValue(id, out nob);
            return nob ? nob.GetComponent<Item>() : null;
        }

        /// <summary>
        /// Anfitriao: tempera 'fish' com a dose que 'p' segura e devolve true quando pegou. Recusa SEM gastar a dose: dose
        /// que nao esta na mao dele, sem peixe, peixe vivo, longe ou ja temperado. Quando pega, a dose some e o valor de
        /// venda ganha o bonus na hora, em cima do que o cozimento der.
        /// </summary>
        internal static bool TryApply(Player p, Item fish, Item dose)
        {
            if (!IsHost || !p) return false;
            var kind = SpiceItems.KindOf(dose);
            if (!kind.HasValue || dose.IsDestroying || dose.IsDeinitializing || dose.SyncedHolder != p)
            {
                Tell(p, "Segure o tempero na mão.", "Hold the spice in your hand.", true);
                return false;
            }
            if (!fish || fish.IsDestroying || fish.IsDeinitializing || fish.IsInInventory)
            {
                Tell(p, MsgNoFish.pt, MsgNoFish.en, true);
                return false;
            }
            if (!fish.Creature || !fish.Creature.IsDead || fish.DeadPlayer)
            {
                Tell(p, MsgAlive.pt, MsgAlive.en, true);
                return false;
            }
            if (!p.Transform || Vector3.Distance(p.Transform.position, fish.transform.position) > ReachSlack)
            {
                Tell(p, MsgFar.pt, MsgFar.en, true);
                return false;
            }
            if (fish.GetComponent<SeasonedCatch>())
            {
                Tell(p, MsgSeasoned.pt, MsgSeasoned.en, true);
                return false;
            }

            float bonus = Bonus(kind.Value);
            var (pt, en) = Name(kind.Value);
            dose.DestroyItem();
            Season(fish, kind.Value);
            Tell(p, $"Temperado com {pt}! ×{N(bonus, true)}", $"Seasoned with {en}! ×{N(bonus, false)}", false);
            Plugin.L.LogInfo($"[tempero] {kind.Value} aplicado por {p.name} (cozimento {fish.Cookness:0.00}): x{bonus}");
            return true;
        }

        /// <summary>Anfitriao: o bonus, o SeasonedCatch e o aviso a todos (com o chiado). Quem chama ja conferiu tudo.</summary>
        internal static void Season(Item fish, SpiceKind kind)
        {
            fish.AddBetMultiplier(Bonus(kind));
            var sc = fish.gameObject.AddComponent<SeasonedCatch>();
            sc.Kind = (int)kind;
            sc.Announced = true;
            SpiceNet.Publish(new SpiceNet.Seasoned { Fish = fish.ObjectId, Kind = (sbyte)kind });
        }

        private static void Tell(Player p, string pt, string en, bool error) => SpiceNet.Tell(p, pt, en, error);

        // ------------------------------------------------------------------ chiado e brilho (todos)

        private static bool warnedSound;

        /// <summary>
        /// O anfitriao avisou que o peixe leva tempero: a marca (SpiceCrust) e, se nao for quieto, o chiado e um brilho (na
        /// Pimenta, tambem a chama).
        /// </summary>
        private static void OnSeasoned(SpiceNet.Seasoned m)
        {
            // IDs negativos (qa_tempero_rede) e tipos fora da tabela: nao sao peixe de verdade
            if (m.Fish < 0 || m.Kind < 0 || m.Kind > (sbyte)SpiceKind.Pimenta) return;
            var kind = (SpiceKind)m.Kind;
            SpiceCrust.Show(m.Fish, kind);
            if (m.Quiet) return;
            var fish = ById(m.Fish);
            if (!fish || fish.IsDestroying) return;
            var at = Center(fish);
            if (ModSounds.Get(Sizzle)) ModSounds.PlayAt(Sizzle, at, 0.9f, AudioDistance.Short);
            else
            {
                if (!warnedSound) { warnedSound = true; Plugin.L.LogWarning($"[tempero] som {ModSounds.Prefix}{Sizzle} ausente: chiado da grelha do jogo no lugar"); }
                AudioManager.PlayClipAt("Ignite", at, variation: true, AudioDistance.Short, 0.25f);
            }
            var uv = kind switch
            {
                SpiceKind.Sal => Vfx.Foam,
                SpiceKind.Glacial => Vfx.Ice,
                _ => Vfx.Red,
            };
            Vfx.Flash(at + Vector3.up * 0.15f, uv, 2.5f, 0.6f, 4f);
            Vfx.Burst(at, uv, 10, 0.8f, 2f, 0.3f, 0.6f, 0.04f, -0.5f, true, 0.9f, 1.5f);
            if (kind != SpiceKind.Pimenta) return;
            Vfx.Burst(at, Vfx.Orange, 8, 1.2f, 2.6f, 0.2f, 0.45f, 0.05f, -1f, true, 1f, 2.5f);
            Vfx.Flash(at + Vector3.up * 0.2f, Vfx.Orange, 2f, 0.25f, 2.5f);
        }

        // ------------------------------------------------------------------ textos

        // recusas sem gastar a dose (o qa_tempero_dose confere o motivo pelo texto)
        internal static readonly (string pt, string en) MsgNoFish = ("Mire num peixe abatido.", "Aim at a dead fish.");
        internal static readonly (string pt, string en) MsgAlive = ("Esse ainda tá vivo.", "It's still alive.");
        internal static readonly (string pt, string en) MsgFar = ("Longe demais.", "Too far.");
        internal static readonly (string pt, string en) MsgSeasoned = ("Esse já tá temperado.", "Already seasoned.");

        internal static (string pt, string en) Name(SpiceKind kind) => kind switch
        {
            SpiceKind.Sal => ("Sal de Coral", "Coral Salt"),
            SpiceKind.Glacial => ("Cristal Glacial", "Glacial Crystal"),
            _ => ("Pimenta Amaldiçoada", "Cursed Pepper"),
        };

        /// <summary>Numero como o jogador le: virgula em portugues, ponto em ingles.</summary>
        internal static string N(float v, bool pt)
        {
            var s = v.ToString("0.0#", CultureInfo.InvariantCulture);
            return pt ? s.Replace('.', ',') : s;
        }

        // ------------------------------------------------------------------ registro

        /// <summary>Junto do registro das mensagens (SpiceNet): o anfitriao escuta o Use e todos escutam o Seasoned.</summary>
        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class Hook
        {
            private static void Postfix()
            {
                SpiceNet.UseReceived -= OnUse;
                SpiceNet.UseReceived += OnUse;
                SpiceNet.SeasonedFish -= OnSeasoned;
                SpiceNet.SeasonedFish += OnSeasoned;
            }
        }
    }
}
