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
        /// Falas do mestre do tempero, por ilha (Recife, Geleira, Cemiterio): as dicas de onde nasce o ingrediente. No menu,
        /// uma por vez, trocando a cada vez que ele abre; na conversa com o vendedor, o NPC do jogo passa uma por conversa.
        /// </summary>
        private static readonly (string pt, string en)[][] SpiceTalk =
        {
            new[]
            {
                ("Sal eu não vendo mais. Quer? Mergulha. Tem coral brilhando lá na beira do recife, onde o fundo despenca.",
                 "I don't sell salt anymore. Want some? Dive for it. There's coral glowing out at the edge of the reef, where the bottom drops away."),
                ("Umas boas pancadas e o cristal solta. Vale até soco. Só não reclama das moreias depois.",
                 "A few good whacks and the crystal comes loose. Even your fists will do. Just don't complain about the morays afterwards."),
                ("Quebrou o coral? Dá um tempo pra ele. O mar devolve.",
                 "Broke the coral? Give it some time. The sea gives it back."),
                ("Uma pitada de sal num peixe morto e o comprador já abre a carteira. Cru, assado, tanto faz.",
                 "One pinch of salt on a dead fish and buyers start reaching for their wallets. Raw, grilled, doesn't matter."),
            },
            new[]
            {
                ("Cristal Glacial ninguém acha sozinho. Quem fareja é pinguim, e pinguim só segue quem dá peixe da geleira.",
                 "Nobody finds Glacial Crystal alone. Penguins sniff it out, and a penguin only follows whoever feeds it glacier fish."),
                ("Anda com o bicho pela neve e fica de olho. Quando ele sai andando e começa a ciscar, ali tem coisa.",
                 "Walk the critter through the snow and watch it. When it waddles off and starts pecking, there's something there."),
                ("Sem picareta você só arranha o gelo. A armaria aqui do lado tem uma boa.",
                 "Without a pick you'll only scratch the ice. The armory next door has a good one."),
                ("O monte não espera ninguém. Achou, cavou.",
                 "The mound won't wait for anyone. Find it, dig it."),
            },
            new[]
            {
                ("Quando a névoa fica verde, brota pimenta lá no alto do mastro maior. Passou o verde, sumiu.",
                 "When the fog turns green, peppers sprout high up on the tallest mast. Once the green's gone, so are they."),
                ("Escada não tem. Quem sobe lá vai pela corda do arpão.",
                 "There's no ladder. Anyone going up there climbs a harpoon rope."),
                ("Cada pimenta que você arranca, as piranhas sentem. Arranca e se segura.",
                 "Every pepper you pull, the piranhas feel it. Pull and hang on."),
                ("É a mais brava que eu conheço. Guarda pro peixe mais caro que você tiver.",
                 "Hottest thing I know. Save it for the priciest fish you've got."),
            },
        };

        /// <summary>O que o mestre diz ao ver a dose na mao, por SpiceKind (vale a dose de qualquer ilha).</summary>
        private static readonly (string pt, string en)[] SpiceTips =
        {
            ("Sal do coral! Joga num peixe abatido e vê o preço subir.",
             "Coral salt! Throw it on a dead fish and watch the price go up."),
            ("Cristal Glacial... teu pinguim é dos bons. Escolhe um peixe que valha e joga.",
             "Glacial Crystal... your penguin's a good one. Pick a fish worth it and throw it on."),
            ("Segurando pimenta amaldiçoada na mão? Corajoso. Gasta ela no teu melhor peixe.",
             "Holding cursed pepper bare-handed? Brave. Spend it on your best fish."),
        };

        private int spiceTalk;

        /// <summary>Peixe abatido na mao do jogador local (o mestre pode olhar se ele ja tem tempero).</summary>
        private static bool HoldsCatch()
        {
            var held = Player.LocalPlayer ? Player.LocalPlayer.Holding.HeldItem : null;
            return held && held.Creature && held.Creature.IsDead && !held.DeadPlayer;
        }

        /// <summary>
        /// Texto do menu da Temperaria (cliente, refeito a cada meio segundo): a fala do mestre e o tempero com o bonus.
        /// Com uma dose na mao, ele comenta a dose; sem, solta a fala da vez sobre o ingrediente da ilha. No Cemiterio, o
        /// relogio da nevoa verde.
        /// </summary>
        private string SpiceBody(int talk)
        {
            bool pt = ModText.IsPortuguese;
            var p = Player.LocalPlayer;
            var dose = SpiceItems.KindOf(p ? p.Holding.HeldItem : null);
            var kind = dose ?? (SpiceKind)island;
            var (linePt, lineEn) = dose.HasValue ? SpiceTips[(int)kind] : SpiceTalk[island][talk];
            var (namePt, nameEn) = FishSeasoning.Name(kind);
            string text = $"<i>{(pt ? linePt : lineEn)}</i>\n\n<b>{(pt ? namePt : nameEn)}</b>  ×{FishSeasoning.N(FishSeasoning.Bonus(kind), pt)}";
            return !dose.HasValue && kind == SpiceKind.Pimenta ? $"{text}\n<size=24>{FogClock(pt)}</size>" : text;
        }

        /// <summary>Quanto falta para a nevoa verde (ou para ela acabar), no relogio de rede que todo mundo ve igual.</summary>
        private static string FogClock(bool pt)
        {
            if (GreenFog.Active)
                return pt ? $"<b>Névoa verde agora</b> • {Clock(GreenFog.Remaining)}" : $"<b>Green fog now</b> • {Clock(GreenFog.Remaining)}";
            return pt ? $"Névoa verde em {Clock(GreenFog.UntilNext)}" : $"Green fog in {Clock(GreenFog.UntilNext)}";
        }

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
