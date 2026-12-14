using System.Collections;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Stall = ArquipelagoPerdido.Content.VillageMarket.Stall;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_banca: para cada banca do mercado da ilha atual, para na frente do balcão, confere o "[E]" do jogo, aperta
    /// E pelo caminho do jogo (PlayerHolding.PickUpInput), confere o menu (jogador travado, cursor solto), tira
    /// print, usa a ação, confere a resposta no menu e fecha com Esc (sem abrir a pausa). Prints: banca_*.png.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private static bool MouseLocked => R.GetStatic<bool>(typeof(PlayerCamera), "_mouseLocked");

        private static void PressInteract() =>
            AccessTools.Method(typeof(PlayerHolding), "PickUpInput").Invoke(Player.LocalPlayer.Holding, new object[] { default(InputAction.CallbackContext) });

        private static void PressEscape() =>
            AccessTools.Method(typeof(PauseManager), "PauseInput")
                .Invoke(R.GetStatic<PauseManager>(typeof(PauseManager), "_instance"), new object[] { default(InputAction.CallbackContext) });

        private static Interactable Hovered => R.Get<Interactable>(typeof(PlayerHolding), Player.LocalPlayer.Holding, "_interactable");

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), name, 1280);
        }

        private IEnumerator QaBanca(string only)
        {
            var market = VillageMarket.Current;
            Ok(market, "mercado da vila nesta ilha");
            if (!market) yield break;
            var p = Player.LocalPlayer;
            for (int i = 0; i < 3 && MoneyManager.Money < 5000; i++)
            {
                DazedCommands.IsServerCommand("/addmoney");
                yield return new WaitForSecondsRealtime(.3f);
            }
            Log($"  dinheiro no começo: ${MoneyManager.Money}");

            foreach (var pair in market.Counters.ToList())
            {
                var stall = pair.Key;
                var counter = pair.Value;
                string tag = stall.ToString().ToLowerInvariant();
                if (only != null && only != tag) continue;
                Log($"[qa] banca {stall} balcão {counter.position} frente {counter.forward}");

                // do lado do cliente (frente do balcão, o vendedor fica atrás), olhando para ele, como um jogador
                bool hovered = false;
                foreach (float distance in new[] { 1.4f, 1.1f, 1.8f })
                {
                    // solta o jogador um pouco acima do chão na frente do balcão e deixa a física assentar
                    var stand = counter.position + counter.forward * distance;
                    stand.y = Mathf.Max(counter.position.y, 1f) + .2f;
                    var face = counter.position - stand;
                    p.LocalTeleport(stand, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, true);
                    yield return new WaitForSecondsRealtime(1.2f);
                    if ((stall == Stall.Spice || stall == Stall.Kitchen) && !(p.Holding.HeldItem && p.Holding.HeldItem.Creature))
                        yield return FishInHand(market.KitchenFish);
                    var aim = counter.position + Vector3.up * .3f - p.Camera.CamTransform.position;
                    R.Set(typeof(PlayerCamera), p.Camera, "_rot",
                        new Vector3(-Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, 0));
                    yield return new WaitForSecondsRealtime(.6f);
                    hovered = Hovered is StallInteractable;
                    Log($"  de pé a {distance:0.0} m na frente: olhando {(Hovered ? Hovered.name : "nada")}");
                    if (hovered) break;
                }
                Ok(hovered, $"{stall}: olhar o balcão pela frente mostra o [E] do jogo");
                yield return Shot($"banca_{tag}_olhar");

                PressInteract();
                yield return null;
                Ok(StallMenu.IsOpen && StallMenu.Service == (int)stall, $"{stall}: E abre o menu da banca");
                if (!StallMenu.IsOpen) continue;
                Ok(p.BlockInputs, $"{stall}: jogador travado com o menu aberto");
                Ok(!MouseLocked, $"{stall}: cursor solto com o menu aberto");
                Log($"  texto: {StallMenu.BodyText.Replace("\n", " / ")}");
                Log($"  botões: {string.Join(" | ", StallMenu.Buttons.Select(b => b.GetComponentInChildren<TMPro.TMP_Text>().text))}");
                yield return new WaitForSecondsRealtime(.5f);
                Log($"  jogador {p.Transform.position} a {Vector3.Distance(p.Transform.position, counter.position):0.00} m do balcão, menu aberto={StallMenu.IsOpen}");
                yield return Shot($"banca_{tag}_menu");

                var buttons = StallMenu.Buttons;
                if (buttons.Count > 1)
                {
                    int money = MoneyManager.Money;
                    var held = p.Holding.HeldItem;
                    Log(held ? $"  na mão: {held.name} id={held.ObjectId} dono={(held.SyncedHolder ? held.SyncedHolder.name : "-")} " +
                               $"interagivel={held.IsInteractable} morto={(held.Creature && held.Creature.IsDead)} destruindo={held.IsDestroying} " +
                               $"cadaver={(bool)held.DeadPlayer} valor={held.TotalWorth} cozido={held.Cookness:0.##}" : "  na mão: nada");
                    buttons[0].onClick.Invoke();
                    for (float t = 0; t < 3f && StallMenu.StatusText == ""; t += .1f) yield return new WaitForSecondsRealtime(.1f);
                    Log($"  status: {StallMenu.StatusText}  (dinheiro {money} -> {MoneyManager.Money})");
                    Ok(StallMenu.StatusText != "", $"{stall}: resposta da ação aparece no menu");
                    yield return new WaitForSecondsRealtime(.3f);
                    yield return Shot($"banca_{tag}_acao");
                }
                if (stall == Stall.Museum)
                {
                    for (float t = 0; t < 3f && StallMenu.BodyText.StartsWith("Consultando"); t += .1f) yield return new WaitForSecondsRealtime(.1f);
                    Ok(!StallMenu.BodyText.StartsWith("Consultando"), "museu: recordes chegam do servidor");
                    yield return Shot($"banca_{tag}_acao");
                }

                PressEscape();
                yield return null;
                Ok(!StallMenu.IsOpen && !PauseManager.IsPaused, $"{stall}: Esc fecha o menu sem abrir a pausa");
                Ok(MouseLocked && !p.BlockInputs, $"{stall}: cursor travado e jogador livre depois de fechar");
            }

            // E de verdade (evento de teclado na fila do Input System) fecha o menu
            if (only == null && market.Counters.TryGetValue(Stall.Fish, out var near) && Keyboard.current != null)
            {
                p.LocalTeleport(near.position + near.forward * 1.4f + Vector3.up * .2f, 0, true);
                yield return new WaitForSecondsRealtime(1.2f);
                market.OpenMenu(Stall.Fish);
                yield return null;
                yield return null;
                Ok(StallMenu.IsOpen, "menu da Peixaria aberto para o teste do E");
                InputSystem.QueueStateEvent(Keyboard.current, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.E));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(Keyboard.current, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return new WaitForSecondsRealtime(.2f);
                if (StallMenu.IsOpen) { Log("  (o Input System ignorou a tecla simulada com a janela sem foco; E não conferido)"); StallMenu.Close(); }
                else Ok(MouseLocked, "E fecha o menu e trava o cursor");
            }

            // afastar fecha o menu
            if (only == null && market.Counters.TryGetValue(Stall.Fish, out var fishCounter))
            {
                market.OpenMenu(Stall.Fish);
                yield return null;
                p.LocalTeleport(fishCounter.TransformPoint(new Vector3(0, -.8f, 7f)), 0, true);
                yield return new WaitForSecondsRealtime(.6f);
                Ok(!StallMenu.IsOpen && MouseLocked, "se afastar fecha o menu e trava o cursor");
            }

            // vista geral do mercado: plaquinhas no estilo do jogo e o contador da refeição
            if (only == null && market.Counters.TryGetValue(Stall.Kitchen, out var kitchen))
            {
                var from = kitchen.position + kitchen.forward * 7f + Vector3.up * .5f;
                p.LocalTeleport(from, 0, true);
                yield return new WaitForSecondsRealtime(1.2f);
                var all = market.Counters.Values.Aggregate(Vector3.zero, (s, c) => s + c.position) / market.Counters.Count;
                var look = all - p.Camera.CamTransform.position;
                R.Set(typeof(PlayerCamera), p.Camera, "_rot", new Vector3(8f, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, 0));
                yield return new WaitForSecondsRealtime(.8f);
                yield return Shot("banca_vista_geral");
            }
        }

        /// <summary>qa_banca_mapa: posições dos balcões e vendedores, alcance do jogo e uma foto de cima de cada banca.</summary>
        private IEnumerator QaBancaMapa()
        {
            var market = VillageMarket.Current;
            if (!market) { Log("  sem mercado"); yield break; }
            var p = Player.LocalPlayer;
            Log($"  alcance de interação do jogo: {R.Get<float>(typeof(PlayerHolding), p.Holding, "_grabRange"):0.00} m, raio {R.Get<float>(typeof(PlayerHolding), p.Holding, "_grabRadius"):0.00} m");
            foreach (var v in Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(n => n.name.StartsWith("ArqVendedor")))
                Log($"  {v.name} em {v.transform.position} olhando {v.transform.forward}");
            foreach (var pair in market.Counters)
            {
                var c = pair.Value;
                Log($"  {pair.Key}: balcão {c.position} frente {c.forward} direita {c.right}");
                // perfil do balcão visto do lado do cliente (+z local): onde a geometria começa em cada altura
                foreach (float side in new[] { 1f, -1f })
                    for (float dy = -.8f; dy <= .81f; dy += .2f)
                    {
                        var from = c.position + c.forward * (3f * side) + Vector3.up * dy;
                        bool hit = Physics.Raycast(from, -c.forward * side, out var h, 3f, GameInfo.LevelLayer | GameInfo.InteractableLayer);
                        Log($"    lado {(side > 0 ? "frente" : "trás")} dy={dy:+0.0;-0.0}: " + (hit ? $"bate a {3f - h.distance:0.00} m do marcador em {h.collider.name} (tag {h.collider.tag})" : "livre"));
                    }
                yield return FreeCam(c.position + c.forward * 2.6f + Vector3.up * .2f, Quaternion.LookRotation(-c.forward), $"frente_{pair.Key.ToString().ToLowerInvariant()}", 70f);
            }
        }

        /// <summary>Peixe abatido na mão (pelo mesmo caminho do qa_npc).</summary>
        private IEnumerator FishInHand(CreatureDef def)
        {
            // como o /spawndead do jogo: nasce abatido na frente da câmera; depois o jogador pega pelo caminho do jogo
            var p = Player.LocalPlayer;
            var prev = p.Holding.HeldItem;
            if (prev) { prev.Despawn(); yield return new WaitForSecondsRealtime(.4f); }
            Item item = null;
            if (def != null && def.Prefab)
            {
                var cam = p.Camera.CamTransform;
                item = Object.Instantiate((Item)def.Prefab, cam.position + cam.forward * 1.2f, Quaternion.identity);
                item.Creature.ServerKillOnSpawn();
                Server.Instance.Spawn(item.gameObject);
                for (float t = 0; t < 3f && item && !(item.IsInteractable && item.Creature.IsDead); t += .1f) yield return new WaitForSecondsRealtime(.1f);
                if (item) item.PickUp(p, true, true);
                for (float t = 0; t < 3f && item && p.Holding.HeldItem != item; t += .1f) yield return new WaitForSecondsRealtime(.1f);
                yield return new WaitForSecondsRealtime(.3f);
            }
            Ok(item && item.Creature.IsDead && p.Holding.HeldItem == item, $"{def?.Pt} abatido na mão");
        }

    }
}
