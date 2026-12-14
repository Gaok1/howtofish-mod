using System;
using System.Collections.Generic;
using System.Globalization;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Object;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// 1.2.4: temperar na grelha. Com o peixe abatido cozinhando numa grelha, o jogador segura uma dose e clica olhando
    /// para ele (ate 3 m). Cada tempero tem uma janela de entrada e uma de saida no cozimento (0 a 2, ponto em 1,0):
    /// dentro da entrada a dose pega e o peixe passa a cozinhar mais devagar naquela grelha; fora dela a dose se perde.
    /// Quando o peixe sai da grelha (pela mao, por empurrao, explosao ou gaivota), vale o cozimento da saida: dentro da
    /// janela (e com pelo menos 1 estouro, na Pimenta) o valor ganha o bonus e o peixe fica com SeasonedCatch; fora dela
    /// so o aviso.
    ///
    /// O cliente so pede (SpiceNet.Use). Quem confere, gasta a dose e da o bonus e o anfitriao, que tem este componente
    /// no peixe enquanto o tempero esta em curso e avisa todos pelo SpiceNet.Seasoning (a barra e o chiado sao do
    /// SpiceBar, em cada cliente). O componente nao vai para o save: peixe salvo com tempero em curso volta sem bonus.
    /// </summary>
    internal sealed class GrillSeasoning : MonoBehaviour
    {
        // ------------------------------------------------------------------ valores do spec

        /// <summary>Por SpiceKind: entra com o cozimento em, sai com o cozimento em, grelha x, bonus no acerto.</summary>
        private static readonly (Vector2 enter, Vector2 exit, float slow, float bonus)[] Table =
        {
            (new Vector2(0f, 0.3f), new Vector2(0.9f, 1.2f), 0.5f, 1.5f),    // Sal de Coral
            (new Vector2(0.4f, 0.7f), new Vector2(0.85f, 1.35f), 0.25f, 1.8f), // Cristal Glacial
            (new Vector2(0.8f, 1f), new Vector2(0.95f, 1.15f), 0.5f, 2.5f),  // Pimenta Amaldicoada
        };

        /// <summary>Estouro de chama da Pimenta: +0,05 a +0,15 de cozimento de uma vez, a cada 0,6 a 1,2 s.</summary>
        internal const float BurstMin = 0.05f, BurstMax = 0.15f, BurstEveryMin = 0.6f, BurstEveryMax = 1.2f;

        /// <summary>Alcance da dose (da camera ate o peixe).</summary>
        internal const float Reach = 3f;

        /// <summary>Folga do anfitriao na distancia jogador-peixe (a camera fica acima dos pes e o peixe tem tamanho).</summary>
        private const float ReachSlack = 5f;

        /// <summary>
        /// Tempo fora da lista da grelha ate contar como "saiu". O GrillBox tira o item da lista quando QUALQUER colisor
        /// dele sai do gatilho e so poe de volta no proximo OnTriggerStay: peixe com varios colisores pisca na lista. Fora
        /// da grelha o peixe nao cozinha, entao esperar nao muda o cozimento da saida. Na mao (ou na gaivota) e na hora.
        /// </summary>
        private const float Grace = 0.3f;

        internal static (Vector2 enter, Vector2 exit, float slow, float bonus) Windows(SpiceKind kind) =>
            Table[Mathf.Clamp((int)kind, 0, Table.Length - 1)];

        /// <summary>Cozimento dentro da janela (bordas incluidas).</summary>
        internal static bool In(float cook, Vector2 window) => cook >= window.x - 1e-4f && cook <= window.y + 1e-4f;

        // ------------------------------------------------------------------ estado (anfitriao)

        public SpiceKind Kind;
        public GrillBox Grill;
        public byte Bursts;
        /// <summary>Quem temperou (recebe os avisos).</summary>
        public Player By;

        private Item item;
        private int fishId = -1;
        private float nextBurst, awaySince = -1f;
        private bool done;

        /// <summary>Estouro em andamento: o CookItem dele nao e desacelerado.</summary>
        private static bool bursting;

        /// <summary>Qa: o resultado da ultima saida da grelha avaliada neste anfitriao.</summary>
        internal struct Exit
        {
            public int Fish;
            public SpiceKind Kind;
            public float Cook;
            public byte Bursts;
            public bool Hit;
        }

        internal static Exit? LastExit { get; private set; }

        /// <summary>Tempero em curso no peixe: o componente no anfitriao, ou o ultimo Seasoning recebido no cliente.</summary>
        internal static SpiceKind? Active(Item fish)
        {
            if (!fish) return null;
            if (fish.TryGetComponent<GrillSeasoning>(out var gs) && !gs.done) return gs.Kind;
            return SpiceBar.Running(fish.ObjectId);
        }

        /// <summary>Estouros da Pimenta ate agora (componente no anfitriao, ultimo Seasoning no cliente).</summary>
        internal static byte BurstsOf(Item fish)
        {
            if (!fish) return 0;
            if (fish.TryGetComponent<GrillSeasoning>(out var gs) && !gs.done) return gs.Bursts;
            return SpiceBar.Flares(fish.ObjectId);
        }

        // ------------------------------------------------------------------ grelhas

        private static readonly AccessTools.FieldRef<GrillBox, List<Item>> ItemsOf = AccessTools.FieldRefAccess<GrillBox, List<Item>>("_items");
        private static readonly HashSet<GrillBox> Grills = new HashSet<GrillBox>();

        [HarmonyPatch(typeof(GrillBox), "Awake")]
        private static class RegisterGrill
        {
            private static void Postfix(GrillBox __instance) => Grills.Add(__instance);
        }

        [HarmonyPatch(typeof(GrillBox), "OnDestroy")]
        private static class ForgetGrill
        {
            private static void Postfix(GrillBox __instance) => Grills.Remove(__instance);
        }

        /// <summary>
        /// A grelha de onde o peixe saiu da lista por ultimo e quando (Time.time). E a piscada do colisor (ver Grace): o
        /// clique que chega nesse tick vale para a grelha em que o peixe estava ate Grace s atras.
        /// </summary>
        private static readonly Dictionary<Item, (GrillBox grill, float at)> LeftGrill = new Dictionary<Item, (GrillBox, float)>();
        private static readonly List<Item> LeftStale = new List<Item>();

        [HarmonyPatch(typeof(GrillBox), "OnTriggerExit")]
        private static class RememberExit
        {
            private static void Prefix(GrillBox __instance, Collider other, out Item __state)
            {
                __state = null;
                if (!IsHost) return; // so o anfitriao aplica a dose
                var it = other ? ItemManager.Get(other) : null;
                if (it && it.Creature && ItemsOf(__instance).Contains(it)) __state = it;
            }

            private static void Postfix(GrillBox __instance, Item __state)
            {
                if (!__state || ItemsOf(__instance).Contains(__state)) return;
                if (LeftGrill.Count >= 16)
                {
                    LeftStale.Clear();
                    foreach (var kv in LeftGrill) if (!kv.Key || Time.time - kv.Value.at > Grace) LeftStale.Add(kv.Key);
                    foreach (var k in LeftStale) LeftGrill.Remove(k);
                }
                LeftGrill[__state] = (__instance, Time.time);
            }
        }

        /// <summary>Grelha em que o peixe esteve ate Grace s atras (saiu da lista nesse tempo), ou null.</summary>
        private static GrillBox RecentGrill(Item fish)
        {
            if (!fish || !LeftGrill.TryGetValue(fish, out var last)) return null;
            return last.grill && last.grill.isActiveAndEnabled && Time.time - last.at <= Grace ? last.grill : null;
        }

        /// <summary>A grelha que esta cozinhando o peixe agora (o peixe esta no _items dela), ou null.</summary>
        internal static GrillBox GrillOf(Item fish)
        {
            if (!fish) return null;
            GrillBox found = null;
            bool stale = false;
            foreach (var g in Grills)
            {
                if (!g) { stale = true; continue; }
                if (!found && g.isActiveAndEnabled && ItemsOf(g).Contains(fish)) found = g;
            }
            if (stale) Grills.RemoveWhere(g => !g);
            return found;
        }

        /// <summary>Peixe esta na grelha e solto (nem na mao, nem no inventario, nem na gaivota)?</summary>
        private static bool OnGrill(Item fish, GrillBox grill) =>
            grill && fish && grill.isActiveAndEnabled && !Away(fish) && ItemsOf(grill).Contains(fish);

        private static bool Away(Item fish) => fish.SyncedHolder || fish.Holder || fish.IsInInventory || fish.BirdHolder;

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
            var to = fish.Rig ? fish.Rig.worldCenterOfMass : fish.transform.position;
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
                        LocalNotice("Mire num peixe na grelha, a até 3 m, para usar a dose.", "Aim at a fish on the grill, within 3 m, to use the dose.");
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
        /// Anfitriao: tenta temperar 'fish' com a dose que 'p' segura. Devolve true so quando o tempero pegou (entrou na
        /// janela). Recusa SEM gastar a dose: dose que nao esta na mao dele, sem peixe, peixe vivo, longe, fora da
        /// grelha, ja temperado ou com tempero em curso. Fora da janela de entrada a dose e gasta sem efeito.
        /// </summary>
        internal static bool TryApply(Player p, Item fish, Item dose)
        {
            if (!IsHost || !p) return false;
            var kind = SpiceItems.KindOf(dose);
            if (!kind.HasValue || dose.IsDestroying || dose.IsDeinitializing || dose.SyncedHolder != p)
            {
                Tell(p, "Segure a dose de tempero na mão.", "Hold the spice dose in your hand.", true);
                return false;
            }
            if (!fish || fish.IsDestroying || fish.IsDeinitializing)
            {
                Tell(p, "Mire num peixe na grelha para usar a dose.", "Aim at a fish on the grill to use the dose.", true);
                return false;
            }
            if (!fish.Creature || !fish.Creature.IsDead || fish.DeadPlayer)
            {
                Tell(p, "Só dá para temperar peixe abatido.", "You can only season a dead catch.", true);
                return false;
            }
            if (!p.Transform || Vector3.Distance(p.Transform.position, fish.transform.position) > ReachSlack)
            {
                Tell(p, "Chegue mais perto do peixe.", "Get closer to the fish.", true);
                return false;
            }
            // na lista agora ou ate Grace s atras: o colisor que pisca no quadro do clique nao recusa a dose
            GrillBox grill = null;
            if (!Away(fish))
            {
                grill = GrillOf(fish);
                if (!grill) grill = RecentGrill(fish);
            }
            if (!grill)
            {
                Tell(p, MsgNotOnGrill.pt, MsgNotOnGrill.en, true);
                return false;
            }
            if (fish.GetComponent<SeasonedCatch>())
            {
                Tell(p, MsgSeasoned.pt, MsgSeasoned.en, true);
                return false;
            }
            if (fish.TryGetComponent<GrillSeasoning>(out var running) && !running.done)
            {
                Tell(p, MsgRunning.pt, MsgRunning.en, true);
                return false;
            }

            var w = Windows(kind.Value);
            var (pt, en) = Name(kind.Value);
            float cook = fish.Cookness;
            dose.DestroyItem();
            if (!In(cook, w.enter))
            {
                Tell(p, $"Fora do ponto (cozimento {N(cook, true)}): {pt} entra com o cozimento entre {Span(w.enter, true)}. A dose se perdeu.",
                    $"Wrong moment (cooking {N(cook, false)}): {en} goes in with cooking between {Span(w.enter, false)}. The dose is lost.", true);
                Plugin.L.LogInfo($"[tempero] {kind.Value} fora da entrada ({cook:0.00}) por {p.name}: dose perdida");
                return false;
            }
            if (running) Destroy(running); // sobra de um tempero ja encerrado neste quadro
            var gs = fish.gameObject.AddComponent<GrillSeasoning>();
            gs.Begin(kind.Value, grill, p);
            // Pimenta: a dose posta no fim da faixa de entrada quase sempre passa do ponto no 1o estouro (o estouro e
            // obrigatorio e soma de uma vez), entao a dica e jogar logo no comeco da faixa
            Tell(p, kind.Value == SpiceKind.Pimenta
                    ? $"{pt} na grelha! Espere pelo menos um estouro e tire com o cozimento entre {Span(w.exit, true)}. " +
                      "Pimenta é sempre assim que a faixa amarela acender: mais tarde, o estouro passa do ponto."
                    : $"{pt} na grelha! Tire com o cozimento entre {Span(w.exit, true)}.",
                kind.Value == SpiceKind.Pimenta
                    ? $"{en} on the grill! Wait for at least one flare, then take it off with cooking between {Span(w.exit, false)}. " +
                      "Pepper always goes on as soon as the yellow strip lights up: any later and the flare overcooks it."
                    : $"{en} on the grill! Take it off with cooking between {Span(w.exit, false)}.", false);
            Plugin.L.LogInfo($"[tempero] {kind.Value} aplicado em {cook:0.00} por {p.name}");
            return true;
        }

        private void Begin(SpiceKind kind, GrillBox grill, Player by)
        {
            item = GetComponent<Item>();
            fishId = item ? item.ObjectId : -1;
            Kind = kind;
            Grill = grill;
            By = by;
            Bursts = 0;
            nextBurst = Time.time + UnityEngine.Random.Range(BurstEveryMin, BurstEveryMax);
            Publish(false);
        }

        // ------------------------------------------------------------------ na grelha (anfitriao)

        private void FixedUpdate()
        {
            if (done) return;
            if (!item || item.IsDestroying || item.IsDeinitializing || !item.IsServerInitialized) { Finish(); return; }
            if (OnGrill(item, Grill))
            {
                awaySince = -1f;
                if (Kind == SpiceKind.Pimenta && Time.time >= nextBurst) Burst();
                return;
            }
            if (!Away(item))
            {
                if (awaySince < 0f) awaySince = Time.time;
                if (Time.time - awaySince < Grace) return;
            }
            Evaluate();
        }

        /// <summary>Estouro de chama da Pimenta: cozimento de uma vez (sem a desaceleracao) e aviso a todos.</summary>
        private void Burst()
        {
            bursting = true;
            try { item.CookItem(UnityEngine.Random.Range(BurstMin, BurstMax)); }
            finally { bursting = false; }
            if (Bursts < byte.MaxValue) Bursts++;
            nextBurst = Time.time + UnityEngine.Random.Range(BurstEveryMin, BurstEveryMax);
            Publish(false);
        }

        /// <summary>O peixe saiu da grelha: bonus se o cozimento estiver na janela de saida (e com estouro, na Pimenta).</summary>
        private void Evaluate()
        {
            var w = Windows(Kind);
            var (pt, en) = Name(Kind);
            float cook = item.Cookness;
            bool inWindow = In(cook, w.exit);
            bool flared = Kind != SpiceKind.Pimenta || Bursts >= 1;
            // defesa: o TryApply ja recusa peixe com SeasonedCatch (inclusive o temperado na Temperaria da 1.2.3, que volta
            // do save com ele); aqui so pega se algo der o SeasonedCatch ao peixe durante o tempero
            bool already = item.GetComponent<SeasonedCatch>();
            bool hit = inWindow && flared && !already;
            var taker = item.SyncedHolder;
            if (hit)
            {
                item.AddBetMultiplier(w.bonus);
                item.gameObject.AddComponent<SeasonedCatch>().Kind = (int)Kind;
                TellBoth(taker, $"No ponto (cozimento {N(cook, true)})! {pt} pegou: valor ×{N(w.bonus, true)}.",
                    $"Spot on (cooking {N(cook, false)})! {en} took: value ×{N(w.bonus, false)}.", false);
            }
            else if (already)
                TellBoth(taker, "Esse peixe já tinha tempero: este não pegou.", "This fish was already seasoned: this one didn't take.", true);
            else if (!flared && inWindow)
                TellBoth(taker, $"{pt} não estourou nenhuma vez: não pegou. Espere a chama antes de tirar.",
                    $"{en} never flared: it didn't take. Wait for the flame before taking it off.", true);
            else if (cook < w.exit.x)
                TellBoth(taker, $"Cedo demais (cozimento {N(cook, true)}): {pt} não pegou. O ponto era entre {Span(w.exit, true)}.",
                    $"Too early (cooking {N(cook, false)}): {en} didn't take. The spot was between {Span(w.exit, false)}.", true);
            else
                TellBoth(taker, $"Passou do ponto (cozimento {N(cook, true)}): {pt} não pegou. O ponto era entre {Span(w.exit, true)}.",
                    $"Overcooked (cooking {N(cook, false)}): {en} didn't take. The spot was between {Span(w.exit, false)}.", true);
            LastExit = new Exit { Fish = fishId, Kind = Kind, Cook = cook, Bursts = Bursts, Hit = hit };
            Plugin.L.LogInfo($"[tempero] {Kind} saiu da grelha em {cook:0.00} ({Bursts} estouros): {(hit ? $"x{w.bonus}" : "sem bonus")}");
            Finish();
        }

        /// <summary>Avisa quem temperou e, se for outro, quem tirou o peixe.</summary>
        private void TellBoth(Player taker, string pt, string en, bool error)
        {
            if (By) Tell(By, pt, en, error);
            if (taker && taker != By) Tell(taker, pt, en, error);
        }

        /// <summary>Fim do tempero (saiu da grelha ou o peixe sumiu): avisa todos e tira o componente.</summary>
        private void Finish()
        {
            if (done) return;
            done = true;
            Publish(true);
            Destroy(this);
        }

        private void OnDisable()
        {
            // despawn com pool desativa em vez de destruir: acaba aqui (sem bonus) para nao sobrar no proximo peixe.
            // O inventario tambem desativa, mas ai o peixe continua spawnado e o tempero segue (avalia ao voltar).
            if (!done && item && (item.IsDeinitializing || !item.IsSpawned)) Finish();
        }

        private void OnDestroy()
        {
            // peixe despawnado ou mundo fechando com o tempero em curso: sem bonus, so o fim para os clientes
            if (done) return;
            done = true;
            try { Publish(true); }
            catch (Exception e) { Plugin.L.LogWarning("[tempero] fim do tempero: " + e.Message); }
        }

        private void Publish(bool end)
        {
            if (fishId < 0 || !IsHost) return;
            SpiceNet.Publish(new SpiceNet.Seasoning { Fish = fishId, Kind = (sbyte)Kind, Bursts = Bursts, Done = end });
        }

        /// <summary>Grelha x do tempero: so o cozimento da grelha (o estouro da Pimenta passa direto).</summary>
        [HarmonyPatch(typeof(Item), nameof(Item.CookItem))]
        private static class Slow
        {
            private static void Prefix(Item __instance, ref float amount)
            {
                if (amount > 0f && !bursting && __instance && __instance.TryGetComponent<GrillSeasoning>(out var gs) && !gs.done)
                    amount *= Windows(gs.Kind).slow;
            }
        }

        // ------------------------------------------------------------------ textos

        // recusas sem gastar a dose (o qa_tempero_grelha confere o motivo pelo texto)
        internal static readonly (string pt, string en) MsgNotOnGrill =
            ("O peixe precisa estar na grelha para temperar.", "The fish must be on the grill to season it.");
        internal static readonly (string pt, string en) MsgSeasoned = ("Esse peixe já recebeu tempero.", "This fish is already seasoned.");
        internal static readonly (string pt, string en) MsgRunning =
            ("Esse peixe já está temperando na grelha.", "This fish is already seasoning on the grill.");

        internal static (string pt, string en) Name(SpiceKind kind) => kind switch
        {
            SpiceKind.Sal => ("Sal de Coral", "Coral Salt"),
            SpiceKind.Glacial => ("Cristal Glacial", "Glacial Crystal"),
            _ => ("Pimenta Amaldiçoada", "Cursed Pepper"),
        };

        /// <summary>Numero do cozimento como o jogador le: virgula em portugues, ponto em ingles.</summary>
        internal static string N(float v, bool pt)
        {
            var s = v.ToString("0.0#", CultureInfo.InvariantCulture);
            return pt ? s.Replace('.', ',') : s;
        }

        internal static string Span(Vector2 w, bool pt) => pt ? $"{N(w.x, true)} e {N(w.y, true)}" : $"{N(w.x, false)} and {N(w.y, false)}";

        private static void Tell(Player p, string pt, string en, bool error) => SpiceNet.Tell(p, pt, en, error);

        // ------------------------------------------------------------------ registro

        /// <summary>Junto do registro das mensagens (SpiceNet): o anfitriao escuta o Use e o cliente liga a barra.</summary>
        [HarmonyPatch(typeof(ConnectionManager), "Awake")]
        private static class Hook
        {
            private static void Postfix()
            {
                SpiceNet.UseReceived -= OnUse;
                SpiceNet.UseReceived += OnUse;
                SpiceBar.Ensure();
            }
        }
    }
}
