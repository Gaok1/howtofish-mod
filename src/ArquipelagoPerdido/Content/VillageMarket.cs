using System;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Serializing;
using FishNet.Transporting;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed partial class VillageMarket : MonoBehaviour
    {
        internal enum Stall { Spice, Fish, Dealer, Kitchen, Museum }
        private static VillageMarket current;
        /// <summary>Mercado de cada ilha (0 recife, 1 geleira, 2 cemiterio): no mundo aberto (1.3.0) os tres ficam montados.</summary>
        private static readonly Dictionary<int, VillageMarket> markets = new Dictionary<int, VillageMarket>();
        private int island;
        internal static int MarketCount => markets.Values.Count(m => m);
        private static readonly string[] Spices = { "Sal de Coral", "Cristal Glacial", "Pimenta Amaldiçoada" };
        private static readonly string[] Meals = { "Moqueca de coral", "Caldo polar", "Ensopado do capitão" };
        private static readonly string[][] Offers =
        {
            new[] { "ourico", "trovao", "krill" },
            new[] { "krill", "moeda", "trovao" },
            new[] { "moeda", "carcaca", "krill" }
        };
        private int Period => (int)(InstanceFinder.TimeManager.Tick / (300u * InstanceFinder.TimeManager.TickRate));
        private CreatureDef Catch(int index) => ModContent.Creatures.First(c => c.Id == 200 + island * 10 + index);
        /// <summary>O mercado mais perto do jogador local (ferramentas de teste).</summary>
        internal static VillageMarket Current
        {
            get
            {
                var p = Player.LocalPlayer;
                if (!p || !p.Transform) return current;
                return markets.Values.Where(m => m).OrderBy(m => (m.transform.position - p.Transform.position).sqrMagnitude).FirstOrDefault() ?? current;
            }
        }
        internal IReadOnlyDictionary<Stall, Transform> Counters => counters;
        internal CreatureDef KitchenFish => Catch(0);
        private CreatureDef Order => Catch(Period % 3);
        private BaitInfo Offer => ModContent.Bait(Offers[island][Period % 3]);
        private static int Price(BaitInfo bait) => bait.Cost * 3 / 4;
        private static float mealUntil;
        private static float mealSpeed;

        private static RectTransform mealBox;
        private static TextMeshProUGUI mealText;

        /// <summary>Contador da refeição no canto da tela, no painel de vidro do jogo.</summary>
        internal static void UpdateMeal()
        {
            var p = Player.LocalPlayer;
            if (mealUntil <= Time.time || !p || p.BlockInputs)
            {
                if (mealBox) mealBox.gameObject.SetActive(false);
                return;
            }
            if (!mealBox)
            {
                if (!GameUi.Ready) return;
                var hud = GameUi.MakeCanvas("ArqRefeicao", -1);
                mealBox = GameUi.Panel(hud.transform);
                mealBox.anchorMin = mealBox.anchorMax = mealBox.pivot = Vector2.one;
                mealBox.anchoredPosition = new Vector2(-20, -123);
                mealText = GameUi.Body(mealBox, "", 26);
            }
            mealBox.gameObject.SetActive(true);
            string text = $"Refeição • +{Mathf.RoundToInt((mealSpeed-1)*100)}% • {Mathf.CeilToInt(mealUntil-Time.time)} s";
            if (mealText.text == text) return;
            mealText.text = text;
            var size = mealText.GetPreferredValues(text);
            mealText.rectTransform.sizeDelta = size;
            mealBox.sizeDelta = size + new Vector2(30, 14);
        }

        private struct Request : IBroadcast
        {
            public int Island, Service, ItemId, Period;
        }

        private struct Reply : IBroadcast
        {
            public string Text;
            public int Meal, Service;
            public bool Error;
        }

        internal static void Register(NetworkManager net)
        {
            GenericWriter<Request>.SetWrite((w, m) =>
            {
                w.WriteInt32(m.Island);
                w.WriteInt32(m.Service);
                w.WriteInt32(m.ItemId);
                w.WriteInt32(m.Period);
            });
            GenericReader<Request>.SetRead(r => new Request
            {
                Island = r.ReadInt32(), Service = r.ReadInt32(), ItemId = r.ReadInt32(), Period = r.ReadInt32()
            });
            GenericWriter<Reply>.SetWrite((w, m) =>
            {
                w.WriteString(m.Text);
                w.WriteInt32(m.Meal);
                w.WriteInt32(m.Service);
                w.WriteBoolean(m.Error);
            });
            GenericReader<Reply>.SetRead(r => new Reply
            {
                Text = r.ReadStringAllocated(), Meal = r.ReadInt32(), Service = r.ReadInt32(), Error = r.ReadBoolean()
            });
            net.ServerManager.RegisterBroadcast<Request>(Handle);
            net.ClientManager.RegisterBroadcast<Reply>(Receive);
            RegisterMuseum(net);
        }

        internal static void Unregister(NetworkManager net)
        {
            net.ServerManager.UnregisterBroadcast<Request>(Handle);
            net.ClientManager.UnregisterBroadcast<Reply>(Receive);
            UnregisterMuseum(net);
        }

        private static void Receive(Reply message, Channel channel)
        {
            if (message.Meal > 0)
            {
                mealSpeed = 1f + message.Meal / 100f;
                mealUntil = Time.time + 120f;
            }
            if (message.Error) AudioManager.PlayGlobalClip("Error", variation: true, 0.3f);
            // resposta da banca vai para o menu dela; se ele já fechou (ou é aviso de venda), para o chat
            if (StallMenu.IsOpen && message.Service >= 0 && StallMenu.Service == message.Service)
            {
                if (message.Service == (int)Stall.Museum) StallMenu.SetBody(message.Text);
                else StallMenu.SetStatus(message.Text, message.Error);
                return;
            }
            ChatManager.ChatMessage(message.Text);
        }

        private static void Tell(Player player, string text, Stall? service = null, bool error = false, int meal = 0) =>
            player.NetworkManager.ServerManager.Broadcast(player.Owner,
                new Reply { Text = text, Meal = meal, Service = service.HasValue ? (int)service.Value : -1, Error = error });

        private static void Handle(NetworkConnection sender, Request message, Channel channel)
        {
            if (!markets.TryGetValue(message.Island, out var market) || !market || IslandManager.IsLoading) return;
            var p = PlayerManager.Players.FirstOrDefault(x => x && x.Owner == sender);
            if (!p || !p.Transform || p.Dying.IsDead || p.IsDeinitializing) return;
            var service = (Stall)message.Service;
            if (!market.counters.TryGetValue(service, out var counter) ||
                Vector3.Distance(counter.position, p.Transform.position) > 4.6f) return;

            if (service == Stall.Museum) { Tell(p, market.Exhibit(), service); return; }
            if (service == Stall.Fish)
            {
                if (market.orderPeriod != market.Period) { market.orderPeriod = market.Period; market.ordersDone = 0; }
                int left = OrderLimit - market.ordersDone;
                Tell(p, left > 0
                    ? $"Encomenda de {market.Order.Pt}! Entregue ao comprador da ilha e receba o dobro (faltam {left} de {OrderLimit} neste turno)."
                    : $"A encomenda de {market.Order.Pt} já foi atendida. Volte no próximo turno.", service);
                return;
            }
            if (service == Stall.Dealer)
            {
                if (message.Period != market.Period) { Tell(p, "A oferta mudou. Confira o novo preço.", service, true); return; }
                var bait = market.Offer;
                byte index = bait ? GameInfo.GetIndexOfBait(bait) : (byte)0;
                if (index == 0 || index > p.Inventory._ownedBaits.Count) { Tell(p, "Sem estoque agora.", service, true); return; }
                if (!PersonalWallet.TryPay(p, Price(bait))) { Tell(p, "Saldo insuficiente.", service, true); return; }
                p.Inventory.ServerBoughtBait(index);
                p.Inventory.ServerSetCurBait(index);
                Tell(p, $"Você levou {bait.NameLocalized.GetLocalizedString()} por ${Price(bait)}.", service);
                return;
            }

            var fish = p.Holding.HeldItem;
            if (!fish || fish.ObjectId != message.ItemId || fish.SyncedHolder != p || fish.IsDestroying ||
                fish.IsDeinitializing || !fish.IsInteractable || !fish.Creature || !fish.Creature.IsDead || fish.DeadPlayer)
            {
                Tell(p, "Segure um peixe abatido na mão.", service, true);
                return;
            }
            if (service == Stall.Spice) { Inspect(p, fish); return; }
            if (service == Stall.Kitchen)
            {
                if (fish.ID != market.Catch(0).Id)
                {
                    Tell(p, $"Para este prato, traga {market.Catch(0).Pt}.", service, true);
                    return;
                }
                int speed = 15 + market.island * 5;
                fish.DestroyItem(3);
                p.Vitals.RestoreFullness(40);
                Tell(p, $"{Meals[market.island]} • +40 saciedade e +{speed}% de velocidade por 2 min.", service, false, speed);
            }
        }

        /// <summary>
        /// 1.2.4: a Temperaria nao vende mais tempero (ele sai das coletas e vai no peixe pela dose, FishSeasoning). Com um peixe
        /// abatido na mao, o mestre so diz se ele ja tem tempero: o SeasonedCatch existe so no anfitriao. Nada e cobrado.
        /// </summary>
        private static void Inspect(Player p, Item fish)
        {
            if (fish.TryGetComponent<SeasonedCatch>(out var seasoned))
            {
                var (pt, en) = FishSeasoning.Name((SpiceKind)Mathf.Clamp(seasoned.Kind, 0, 2));
                SpiceNet.Tell(p, $"Esse já leva {pt}. Mais que isso estraga.",
                    $"This one already has {en}. Any more would ruin it.", false, Stall.Spice);
                return;
            }
            SpiceNet.Tell(p, "Tá sem tempero nenhum. Peixe bom desses, que desperdício.",
                "No spice on it at all. A fine fish like that, what a waste.", false, Stall.Spice);
        }

        /// <summary>Entregas com o dobro por turno de 5 min (antes nao tinha limite: dava para estocar peixe morto e vender
        /// tudo a x2 quando a encomenda chegava).</summary>
        private const int OrderLimit = 3;
        private int orderPeriod = -1, ordersDone;

        /// <summary>Valor do peixe sem multiplicadores de aposta/tempero (os bonus dos compradores valem sobre ele).</summary>
        internal static int NaturalWorth(Item item) => Mathf.RoundToInt(item.TotalWorth / Mathf.Max(1f, item.BettingMultiplier));

        internal static int OrderBonus(Item item, byte buyer)
        {
            // comprador 201, 203, 205: um por ilha
            int at = buyer - 201;
            if (at < 0 || at % 2 != 0 || !markets.TryGetValue(at / 2, out var market) || !market || item.ID != market.Order.Id) return 0;
            if (market.orderPeriod != market.Period) { market.orderPeriod = market.Period; market.ordersDone = 0; }
            if (market.ordersDone >= OrderLimit)
            {
                if (item.LastHolder) Tell(item.LastHolder, $"A encomenda de {market.Order.Pt} deste turno já foi atendida.");
                return 0;
            }
            market.ordersDone++;
            if (item.LastHolder) Tell(item.LastHolder, $"Encomenda entregue ({market.ordersDone} de {OrderLimit}) • {market.Order.Pt} vendido pelo dobro!");
            return NaturalWorth(item);
        }

        [HarmonyPatch(typeof(PlayerMovement), "UpdateMoveSpeed")]
        private static class MealSpeed
        {
            private static void Prefix(PlayerMovement __instance, ref float ____walkSpeed, ref float ____sprintSpeed,
                out (float walk, float sprint) __state)
            {
                __state = (____walkSpeed, ____sprintSpeed);
                if (Time.time >= mealUntil || !Player.LocalPlayer || Player.LocalPlayer.Movement != __instance) return;
                ____walkSpeed *= mealSpeed;
                ____sprintSpeed *= mealSpeed;
            }

            private static void Postfix(ref float ____walkSpeed, ref float ____sprintSpeed, (float walk, float sprint) __state)
            {
                ____walkSpeed = __state.walk;
                ____sprintSpeed = __state.sprint;
            }
        }

        [HarmonyPatch(typeof(Server), nameof(Server.OnStopClient))]
        private static class StopMeal
        {
            private static void Prefix() => mealUntil = 0;
        }
    }

    /// <summary>Peixe temperado (1.2.4: com a dose usada no peixe; antes, comprado na Temperaria). Kind = SpiceKind. Vai no save
    /// (VillageMarket.Save) e impede um segundo tempero.</summary>
    internal sealed class SeasonedCatch : MonoBehaviour
    {
        public int Kind;
        /// <summary>Os clientes ja sabem (o tempero posto agora avisa com o chiado; o que volta do save avisa aqui, quieto).</summary>
        public bool Announced;

        /// <summary>Anfitriao: todos os peixes temperados, para reenviar a quem entra (SpiceNet).</summary>
        internal static readonly HashSet<SeasonedCatch> All = new HashSet<SeasonedCatch>();

        private void Awake() => All.Add(this);

        private void OnDestroy() => All.Remove(this);

        private void Update()
        {
            if (Announced) { enabled = false; return; }
            var it = GetComponent<Item>();
            if (!it || !it.IsSpawned) return;
            Announced = true;
            enabled = false;
            SpiceNet.Publish(new SpiceNet.Seasoned { Fish = it.ObjectId, Kind = (sbyte)Kind, Quiet = true });
        }
    }
}
