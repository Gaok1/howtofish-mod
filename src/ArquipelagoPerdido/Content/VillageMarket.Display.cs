using System;
using System.Collections.Generic;
using ArquipelagoPerdido.Assets;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using FishNet;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    internal sealed partial class VillageMarket
    {
        private static readonly string[] Names = { "Temperaria", "Peixaria", "Mercado clandestino", "Restaurante", "Museu de troféus" };
        private readonly Dictionary<Stall, Transform> counters = new Dictionary<Stall, Transform>();
        private readonly Dictionary<Stall, List<GameObject>> displays = new Dictionary<Stall, List<GameObject>>();
        private readonly List<Mesh> jars = new List<Mesh>();
        private static readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>();
        private Canvas signCanvas;
        private readonly List<(Transform counter, RectTransform sign)> signs = new List<(Transform, RectTransform)>();

        internal static void Build(IslandBuild b)
        {
            var market = b.Root.gameObject.AddComponent<VillageMarket>();
            market.island = b.Def.Id - 40;
            market.Counter(b, Stall.Spice, "bait_3", "bait_4");
            market.Counter(b, Stall.Fish, "shop_4", "shop_5");
            market.Counter(b, Stall.Dealer, "store_2", "store_3");
            market.Counter(b, Stall.Kitchen, "grill", "grill");
            market.Counter(b, Stall.Museum, "gun_1", "gun_6");
            market.Stock(b);
            foreach (var pair in market.counters)
            {
                var stall = pair.Key;
                var outline = market.displays.TryGetValue(stall, out var shown) ? shown.ToArray() : new GameObject[0];
                StallInteractable.Create(pair.Value, Names[(int)stall], outline, () => market.OpenMenu(stall));
            }
            // 1.2.4: o vendedor da Temperaria ensina (as mesmas 3 falas do menu, uma por conversa)
            if (market.counters.TryGetValue(Stall.Spice, out var spice))
                IslandContent.Vendor(b, spice, (byte)(212 + 2*market.island), "Slots NPC", SpiceTalk[market.island]);
            if (market.counters.TryGetValue(Stall.Dealer, out var dealer))
                IslandContent.Vendor(b, dealer, (byte)(213 + 2*market.island), "StoreClerc NPC",
                    ("Tem isca rara por aqui. Dá uma olhada no balcão. A oferta muda a cada cinco minutos.",
                     "Rare bait, fresh off the boat. Check the counter. The deal changes every five minutes."));
        }

        private void OnEnable() => current = this;

        private void OnDestroy()
        {
            if (current == this) current = null;
            if (StallMenu.IsOpen) StallMenu.Close();
            if (signCanvas) Destroy(signCanvas.gameObject);
            foreach (var mesh in jars) Destroy(mesh);
        }

        private void Counter(IslandBuild b, Stall service, string first, string last)
        {
            if (!b.TryMarker(first, out var a, out _) || !b.TryMarker(last, out var z, out _)) return;
            var counter = b.At(first, Names[(int)service]);
            counter.localPosition = (a + z) / 2;
            counters[service] = counter;
        }

        private void Stock(IslandBuild b)
        {
            var tint = island == 0 ? Vfx.Foam : island == 1 ? Vfx.IceDeep : Vfx.Red;
            var jar = Jar(tint);
            for (int i = 1; i <= 6; i++)
                if (b.TryMarker("bait_" + i, out _, out _))
                    Shown(Stall.Spice, Show(b.At("bait_" + i, Spices[island]), jar, i % 2 == 0 ? .27f : .33f));
            for (int i = 1; i <= 8; i++)
            {
                var bait = ModContent.Bait(Offers[island][(i - 1) % 3]);
                if (bait && bait.Mesh && b.TryMarker("store_" + i, out _, out _))
                    Shown(Stall.Dealer, Show(b.At("store_" + i, bait.name), bait.Mesh, .32f));
            }
            for (int i = 0; i < 3; i++)
            {
                Shown(Stall.Fish, Fish(b, "shop_" + (i + 1), Catch(i), .6f));
                Shown(Stall.Fish, Fish(b, "shop_" + (i + 5), Catch(2 - i), .6f));
                Shown(Stall.Museum, Fish(b, "gun_" + (1 + i * 2), Catch(i), .77f));
            }
            Shown(Stall.Museum, Fish(b, "gun_6", Catch(3), .86f));
            Shown(Stall.Museum, Fish(b, "gun_9", Catch(island == 2 ? 5 : 4), 1.15f));
            if (island == 2) Shown(Stall.Museum, Fish(b, "gun_7", Catch(4), .84f));
            var gold = Jar(Vfx.Orange);
            for (int i = 1; i <= 6; i++)
                if (b.TryMarker("att_" + i, out _, out _))
                    Shown(Stall.Museum, Show(b.At("att_" + i, "Troféu"), gold, .25f));
        }

        /// <summary>Peças expostas de cada banca: o jogo as contorna quando você olha para o balcão.</summary>
        private void Shown(Stall stall, GameObject display)
        {
            if (!display) return;
            if (!displays.TryGetValue(stall, out var list)) displays[stall] = list = new List<GameObject>();
            list.Add(display);
        }

        private Mesh Jar(Vector2 tint)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Vector2>();
            var triangles = new List<int>();
            float[] y = { 0, .03f, .20f, .245f, .27f, .31f, .31f };
            float[] r = { .085f, .11f, .11f, .07f, .07f, .078f, 0 };
            for (int j = 0; j < y.Length - 1; j++)
            {
                var color = j == 1 ? tint : j == 2 ? Vfx.Yellow : Vfx.Pal(5, 25);
                for (int i = 0; i < 8; i++)
                {
                    var a = Quaternion.Euler(0, 45*i, 0) * Vector3.forward;
                    var b = Quaternion.Euler(0, 45*(i+1), 0) * Vector3.forward;
                    int n = vertices.Count;
                    vertices.Add(a*r[j] + Vector3.up*y[j]);
                    vertices.Add(b*r[j] + Vector3.up*y[j]);
                    vertices.Add(b*r[j+1] + Vector3.up*y[j+1]);
                    vertices.Add(a*r[j+1] + Vector3.up*y[j+1]);
                    for (int k = 0; k < 4; k++) colors.Add(color);
                    triangles.AddRange(new[] { n,n+1,n+2,n,n+2,n+3 });
                }
            }
            var mesh = new Mesh { name = "Pote de especiarias" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, colors);
            mesh.SetTriangles(triangles, 0);
            MeshFix.Finish(mesh);
            jars.Add(mesh);
            return mesh;
        }

        private static GameObject Fish(IslandBuild b, string marker, CreatureDef fish, float width)
        {
            string file = fish.ModelFile ?? "fish_" + fish.Key;
            if (!b.TryMarker(marker, out _, out _) || !Htfm.Exists(file)) return null;
            if (!models.TryGetValue(file, out var mesh) || !mesh)
                models[file] = mesh = Htfm.Load(file).Combined(1f, null, false);
            return Show(b.At(marker, fish.Pt), mesh, width, Quaternion.Euler(-90, 0, 0));
        }

        private static GameObject Show(Transform shelf, Mesh mesh, float width, Quaternion? turn = null)
        {
            var display = new GameObject("Mostruário").transform;
            display.SetParent(shelf, false);
            display.localRotation = turn ?? Quaternion.identity;
            var size = mesh.bounds.size;
            float scale = width / Mathf.Max(.001f, size.x, size.y, size.z);
            display.localScale = Vector3.one * scale;
            float height = turn.HasValue ? size.z : size.y;
            display.localPosition = Vector3.up * (height * scale * .5f + .015f) - display.localRotation * mesh.bounds.center * scale;
            display.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            display.gameObject.AddComponent<MeshRenderer>().sharedMaterial = ModMaterials.Default;
            return display.gameObject;
        }

        // ------------------------------------------------------------------ menu de cada banca

        private string OfferName => Offer ? Offer.NameLocalized.GetLocalizedString() : "";

        /// <summary>Tempo até a próxima troca de oferta/encomenda (a cada 5 min de partida).</summary>
        private static string Left()
        {
            var time = InstanceFinder.TimeManager;
            uint period = 300u * time.TickRate;
            int seconds = Mathf.CeilToInt((period - time.Tick % period) / (float)time.TickRate);
            return $"{seconds / 60}:{seconds % 60:00}";
        }

        internal void OpenMenu(Stall stall)
        {
            if (!counters.TryGetValue(stall, out var counter)) return;
            var options = new List<(Func<string> label, Action act)>();
            Func<string> body;
            switch (stall)
            {
                case Stall.Spice:
                    // 1.2.4: nao vende mais; ensina. A fala muda a cada vez que o menu abre.
                    int talk = spiceTalk++ % SpiceTalk[island].Length;
                    body = () => SpiceBody(talk);
                    if (HoldsCatch())
                        options.Add((() => ModText.Pick("Mostrar o peixe em mãos", "Show the fish in hand"), () => Send(stall)));
                    break;
                case Stall.Fish:
                    body = () => $"Encomenda da vez: <b>{Order.Pt}</b>\nEntregue ao comprador da ilha e receba o dobro.\nNova encomenda em {Left()}.";
                    break;
                case Stall.Dealer:
                    body = () => Offer ? $"Oferta da vez: <b>{OfferName}</b>\n25% de desconto. Nova oferta em {Left()}." : "Sem estoque agora.";
                    options.Add((() => Offer ? $"Comprar {OfferName} • ${Price(Offer)}" : "Sem estoque", () => Send(stall)));
                    break;
                case Stall.Kitchen:
                    body = () => $"<b>{Meals[island]}</b>: usa 1 {Catch(0).Pt} em mãos.\n+40 saciedade e +{15 + island*5}% de velocidade por 2 min.";
                    options.Add((() => $"Comer {Meals[island]}", () => Send(stall)));
                    break;
                default:
                    body = () => "Consultando a coleção…";
                    break;
            }
            options.Add((() => "Sair", StallMenu.Close));
            StallMenu.Show(counter, (int)stall, Names[(int)stall], body, options);
            if (stall == Stall.Museum) Send(stall);
        }

        private void Send(Stall stall)
        {
            var p = Player.LocalPlayer;
            if (!p) return;
            var held = p.Holding.HeldItem;
            StallMenu.SetStatus("", false);
            p.NetworkManager.ClientManager.Broadcast(new Request
            {
                Island = island, Service = (int)stall, Period = Period, ItemId = held ? held.ObjectId : -1
            });
        }

        // ------------------------------------------------------------------ Temperaria (1.2.4: o mestre do tempero ensina)

        /// <summary>
        /// Falas do mestre do tempero, 3 por ilha (Recife, Geleira, Cemiterio). No menu, uma por vez, trocando a cada vez
        /// que ele abre; na conversa com o vendedor, o NPC do jogo passa uma por conversa. O da Geleira conta do faro do
        /// pinguim e o do Cemiterio, do mastro na nevoa verde.
        /// </summary>
        private static readonly (string pt, string en)[][] SpiceTalk =
        {
            new[]
            {
                ("Sal eu não vendo mais: quem quer, busca. Ele nasce no coral brilhante lá no fundo, na beira do recife.",
                 "I don't sell salt anymore: if you want it, go get it. It grows on the glowing coral down deep, at the edge of the reef."),
                ("Seis pancadas no cristal e ele se solta e sobe boiando. Soco serve! Só que as moreias da toca não gostam nada.",
                 "Six hits on the crystal and it breaks loose and floats up. Fists work! The morays living there won't like it, though."),
                ("O sal vai com o peixe ainda cru, logo que ele cai na grelha. Aí espera a barrinha ficar verde e tira.",
                 "Salt goes on while the fish is still raw, right as it hits the grill. Then wait for the bar to turn green and take it off."),
            },
            new[]
            {
                ("Quem acha o Cristal Glacial é pinguim domesticado. Anda com o seu pela geleira: de tempos em tempos ele fareja e sai andando.",
                 "Tamed penguins are the ones who find Glacial Crystals. Walk the glacier with yours: every so often it sniffs and waddles off."),
                ("Onde o pinguim ciscar, nasce um monte de neve brilhando. Sem Picareta de Gelo nem tenta: o gelo é duro demais.",
                 "Wherever the penguin pecks, a glowing snow mound appears. Don't even try without an Ice Pick: the ice is too hard."),
                ("O cristal entra com o peixe já dourando e segura o fogo. Calma, dá tempo: tira quando a barrinha ficar verde.",
                 "The crystal goes on once the fish starts browning, and it holds back the fire. Easy, there's time: take it off when the bar turns green."),
            },
            new[]
            {
                ("Quando a névoa fica verde, brota uma pimenteira lá no topo do mastro mais alto. A névoa passou, a pimenteira some.",
                 "When the fog turns green, a pepper bush sprouts atop the tallest mast. Once the fog lifts, the bush is gone."),
                ("Lá em cima só se chega com a corda do arpão. E cada pimenta que você arranca, duas piranhas pulam da água atrás.",
                 "Only a harpoon rope gets you up there. And for every pepper you pull, two piranhas leap out of the water after you."),
                ("Pimenta vai assim que a faixa amarela acender, sem enrolar: ela cospe fogo e o peixe passa do ponto num instante. Espera um estouro e tira quando a barrinha ficar verde.",
                 "Pepper goes on as soon as the yellow strip lights up, no dawdling: it spits fire and the fish overcooks in a flash. Wait for a flare, then take it off when the bar turns green."),
            },
        };

        /// <summary>Dica da grelha com a dose na mao, por SpiceKind (vale a dose de qualquer ilha).</summary>
        private static readonly (string pt, string en)[] SpiceTips =
        {
            ("Joga o sal com o peixe ainda cru, assim que ele cair na grelha!",
             "Throw the salt on while the fish is still raw, as soon as it hits the grill!"),
            ("Espera o peixe começar a dourar e joga o cristal. Ele segura o fogo: tira sem pressa, no verde.",
             "Wait for the fish to start browning, then add the crystal. It holds back the fire: take it off on green, no rush."),
            ("Joga a pimenta assim que a faixa amarela acender, sem esperar: ela cospe fogo e passa do ponto rapidinho. Deixa estourar uma vez e tira no verde!",
             "Throw the pepper on as soon as the yellow strip lights up, no waiting: it spits fire and overcooks fast. Let it flare once and take it off on green!"),
        };

        private int spiceTalk;

        /// <summary>Peixe abatido na mao do jogador local (o mestre pode olhar se ele ja tem tempero).</summary>
        private static bool HoldsCatch()
        {
            var held = Player.LocalPlayer ? Player.LocalPlayer.Holding.HeldItem : null;
            return held && held.Creature && held.Creature.IsDead && !held.DeadPlayer;
        }

        /// <summary>
        /// Texto do menu da Temperaria (cliente, refeito a cada meio segundo). Com uma dose na mao: a dica da grelha
        /// daquele tempero. Sem dose: a fala da vez e o cartao da ilha (onde nasce, o que levar e a janela da grelha). Os
        /// numeros vem das constantes da coleta (SpiceNode, PenguinSniff, GreenFog) e da tabela do GrillSeasoning.
        /// </summary>
        private string SpiceBody(int talk)
        {
            bool pt = ModText.IsPortuguese;
            var p = Player.LocalPlayer;
            var dose = SpiceItems.KindOf(p ? p.Holding.HeldItem : null);
            if (dose.HasValue) return SpiceTip(dose.Value, pt);

            var kind = (SpiceKind)island;
            var w = GrillSeasoning.Windows(kind);
            var (namePt, nameEn) = GrillSeasoning.Name(kind);
            var (linePt, lineEn) = SpiceTalk[island][talk];
            string head = pt
                ? $"<b>{namePt}</b> • ×{GrillSeasoning.N(w.bonus, true)} na venda • não se compra"
                : $"<b>{nameEn}</b> • ×{GrillSeasoning.N(w.bonus, false)} sale value • not for sale";
            string where, bring;
            switch (kind)
            {
                case SpiceKind.Sal:
                    where = pt
                        ? $"Onde: 3 corais brilhantes no fundo, na beira do recife. Voltam em {Minutes(SpiceNode.CoralRespawn)} min."
                        : $"Where: 3 glowing corals on the bottom, at the edge of the reef. They grow back in {Minutes(SpiceNode.CoralRespawn)} min.";
                    bring = pt
                        ? $"Leve: qualquer arma corpo a corpo (ou só o soco) ou o arpão, atirando a até {SpiceNode.HarpoonReach:0} m. " +
                          $"{SpiceNode.MaxHits} golpes: {SpiceNode.Yield} doses e 2 moreias."
                        : $"Bring: any melee weapon (or just your fists) or the harpoon, shooting within {SpiceNode.HarpoonReach:0} m. " +
                          $"{SpiceNode.MaxHits} hits: {SpiceNode.Yield} doses and 2 morays.";
                    break;
                case SpiceKind.Glacial:
                    where = pt
                        ? $"Onde: ande pela geleira com o pinguim solto, a até {PenguinSniff.OwnerRange:0} m dele e em terra. " +
                          $"A cada {Minutes(PenguinSniff.Interval)} min ele fareja e cisca um monte de neve brilhante, que some em {Minutes(SpiceNode.MoundLife)} min."
                        : $"Where: walk the glacier with the penguin loose, within {PenguinSniff.OwnerRange:0} m of it and on land. " +
                          $"Every {Minutes(PenguinSniff.Interval)} min it sniffs and pecks out a glowing snow mound, which vanishes after {Minutes(SpiceNode.MoundLife)} min.";
                    bring = pt
                        ? $"Leve: um pinguim domesticado (F7 com peixe da Geleira, na praia) e a Picareta de Gelo, da armaria daqui. " +
                          $"{SpiceNode.MaxHits} golpes: {SpiceNode.Yield} doses."
                        : $"Bring: a tamed penguin (F7 with a Glacier fish, on the beach) and an Ice Pick, from this island's armory. " +
                          $"{SpiceNode.MaxHits} hits: {SpiceNode.Yield} doses.";
                    break;
                default:
                    where = pt
                        ? $"Onde: topo do mastro mais alto, só na névoa verde (a cada {Minutes(GreenFog.Cycle)} min, dura {Minutes(GreenFog.Cycle - GreenFog.Start)}). " +
                          $"3 pimentas, 1 dose cada.\n{FogClock(true)}"
                        : $"Where: atop the tallest mast, only in the green fog (every {Minutes(GreenFog.Cycle)} min, lasts {Minutes(GreenFog.Cycle - GreenFog.Start)}). " +
                          $"3 peppers, 1 dose each.\n{FogClock(false)}";
                    bring = pt
                        ? "Leve: Arpão, para subir pela corda. Cada pimenta solta 2 piranhas."
                        : "Bring: a Harpoon, to climb up on its rope. Each pepper sets off 2 piranhas.";
                    break;
            }
            return $"<i>{(pt ? linePt : lineEn)}</i>\n\n{head}\n<size=24>{where}\n{bring}\n{GrillLine(kind, pt)}</size>";
        }

        /// <summary>Com a dose na mao: como usar na grelha, falando da barra (SpiceBar).</summary>
        private static string SpiceTip(SpiceKind kind, bool pt)
        {
            var w = GrillSeasoning.Windows(kind);
            var (namePt, nameEn) = GrillSeasoning.Name(kind);
            var (tipPt, tipEn) = SpiceTips[(int)kind];
            bool flare = kind == SpiceKind.Pimenta;
            return pt
                ? $"<i>{tipPt}</i>\n\n<b>{namePt}</b> na mão • ×{GrillSeasoning.N(w.bonus, true)} na venda\n<size=24>" +
                  $"Com o peixe abatido na grelha, olhe para ele e aperte o botão esquerdo com o cozimento em {Span(w.enter, true)}: " +
                  "a agulha fica verde na faixa amarela" + (flare ? " (jogue assim que ela acender: no fim da faixa, o estouro passa do ponto)" : "") +
                  $". Tire o peixe quando a barra ficar verde ({Span(w.exit, true)})" +
                  (flare ? ", depois de pelo menos 1 estouro de chama" : "") + ". Fora da janela, a dose se perde. Um tempero por peixe.</size>"
                : $"<i>{tipEn}</i>\n\n<b>{nameEn}</b> in hand • ×{GrillSeasoning.N(w.bonus, false)} sale value\n<size=24>" +
                  $"With the dead fish on the grill, look at it and press the left button while cooking is at {Span(w.enter, false)}: " +
                  "the needle turns green on the yellow strip" + (flare ? " (add it as soon as it lights up: late in the strip, the flare overcooks it)" : "") +
                  $". Take the fish off when the bar turns green ({Span(w.exit, false)})" +
                  (flare ? ", after at least 1 flare" : "") + ". Outside the window the dose is lost. One spice per fish.</size>";
        }

        /// <summary>A janela da grelha do tempero da ilha, em uma linha.</summary>
        private static string GrillLine(SpiceKind kind, bool pt)
        {
            var w = GrillSeasoning.Windows(kind);
            // a Pimenta vai no comeco da faixa: dose posta no fim dela quase sempre passa do ponto no 1o estouro
            if (kind == SpiceKind.Pimenta)
                return pt
                    ? $"Na grelha: use a dose logo no começo da faixa amarela ({GrillSeasoning.N(w.enter.x, true)}), espere 1 estouro de chama e tire quando a barra ficar verde ({Span(w.exit, true)})."
                    : $"On the grill: use the dose right at the start of the yellow strip ({GrillSeasoning.N(w.enter.x, false)}), wait for 1 flare and take it off when the bar turns green ({Span(w.exit, false)}).";
            return pt
                ? $"Na grelha: use a dose com o cozimento em {Span(w.enter, true)} e tire quando a barra ficar verde ({Span(w.exit, true)})."
                : $"On the grill: use the dose with cooking at {Span(w.enter, false)} and take it off when the bar turns green ({Span(w.exit, false)}).";
        }

        /// <summary>Quanto falta para a nevoa verde (ou para ela acabar), no relogio de rede que todo mundo ve igual.</summary>
        private static string FogClock(bool pt)
        {
            if (GreenFog.Active)
                return pt ? $"<b>Névoa verde agora!</b> Faltam {Clock(GreenFog.Remaining)}." : $"<b>Green fog now!</b> {Clock(GreenFog.Remaining)} left.";
            return pt ? $"Próxima névoa verde em {Clock(GreenFog.UntilNext)}." : $"Next green fog in {Clock(GreenFog.UntilNext)}.";
        }

        private static string Span(Vector2 w, bool pt) => $"{GrillSeasoning.N(w.x, pt)}–{GrillSeasoning.N(w.y, pt)}";

        private static int Minutes(float seconds) => Mathf.RoundToInt(seconds / 60f);

        private static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        // ------------------------------------------------------------------ plaquinhas com o nome das bancas

        private void LateUpdate()
        {
            var player = Player.LocalPlayer;
            var camera = player ? player.CurCam : null;
            if (!signCanvas)
            {
                if (!camera || !GameUi.Ready) return;
                signCanvas = GameUi.MakeCanvas("ArqPlacasMercado", -2, transform);
                foreach (var pair in counters)
                {
                    var sign = GameUi.Panel(signCanvas.transform);
                    var text = GameUi.Body(sign, Names[(int)pair.Key], 24);
                    var size = text.GetPreferredValues(text.text);
                    text.rectTransform.sizeDelta = size;
                    sign.sizeDelta = size + new Vector2(28, 12);
                    signs.Add((pair.Value, sign));
                }
            }
            bool hidden = !camera || player.BlockInputs || IslandManager.IsLoading;
            foreach (var (counter, sign) in signs)
            {
                var point = hidden || !counter ? Vector3.zero : camera.WorldToScreenPoint(counter.position + Vector3.up * 1.25f);
                // de perto o próprio jogo já mostra o nome com o [E]: a plaquinha serve para achar a banca de longe
                bool on = !hidden && counter && point.z > 3f && point.z < 16f && point.x > 0 && point.x < Screen.width;
                if (sign.gameObject.activeSelf != on) sign.gameObject.SetActive(on);
                if (on) sign.position = new Vector3(point.x, point.y, 0);
            }
        }
    }
}
