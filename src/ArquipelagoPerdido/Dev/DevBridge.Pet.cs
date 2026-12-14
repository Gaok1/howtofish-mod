using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    internal sealed partial class DevBridge
    {
        private IEnumerator PetFish(byte id)
        {
            var p = Player.LocalPlayer;
            if (p.Holding.HeldItem) { p.Holding.HeldItem.Despawn(); yield return new WaitForSecondsRealtime(.2f); }
            p.Hands.PrepareForItemPickup(id);
            Server.Instance.BuyItem(id, p, null, p.Transform.position + Vector3.up, Quaternion.identity, true);
            yield return Until(() => p.Holding.HeldItem && p.Holding.HeldItem.ID == id, 3f);
            if (p.Holding.HeldItem && p.Holding.HeldItem.Creature && !p.Holding.HeldItem.Creature.IsDead)
                p.Holding.HeldItem.Creature.ServerKillOnSpawn();
            yield return new WaitForSecondsRealtime(.2f);
        }

        private IEnumerator QaPet()
        {
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            yield return Until(() => PenguinLife.All.Count > 0, 15f);
            Ok(Penguins.Prefab, "prefab do pinguim registrado");
            if (!Penguins.Prefab) yield break;
            var flock = PenguinFlock.All.FirstOrDefault();
            var origin = flock ? flock.Anchor : p.Transform.position;
            p.LocalTeleport(origin + Vector3.up * .2f, 0f, true);
            yield return new WaitForSecondsRealtime(.4f);
            var at = PenguinFlock.Ground(origin + Vector3.right * 2f) ?? origin + Vector3.right * 2f;
            var item = Object.Instantiate(Penguins.Prefab, at + Vector3.up * Penguins.Center, Quaternion.identity);
            item.Creature.ServerKillOnSpawn();
            ExplosionManager.Instance.Spawn(item.gameObject);
            yield return new WaitForSecondsRealtime(.7f);
            var life = item.GetComponent<PenguinLife>();
            var pet = PenguinTaming.Pet(life);
            Ok(!pet.Tamed, "novo pinguim começa selvagem");

            // Cheap/expensive fish should both average 10-15 offers. Fixed-seed Monte Carlo checks the distribution.
            var random = new System.Random(117);
            foreach (int worth in new[] { 100, 300, 450, 700, 7000, 50000 })
            {
                double count = 0; const int Trials = 20000;
                float chance = PenguinTaming.Chance(worth);
                for (int trial = 0; trial < Trials; trial++)
                {
                    int n = 1;
                    while (random.NextDouble() >= chance) n++;
                    count += n;
                }
                double mean = count / Trials;
                Ok(mean >= 9.7 && mean <= 15.3, $"valor ${worth}: media {mean:0.00} peixes (chance {chance:P2})");
            }
            Ok(PenguinTaming.Chance(300) < PenguinTaming.Chance(700) && PenguinTaming.Chance(700) < PenguinTaming.Chance(7000), "peixe mais caro aumenta a chance");

            yield return PetFish(200);
            var wrong = p.Holding.HeldItem;
            PenguinTaming.Offer(life);
            yield return new WaitForSecondsRealtime(1f);
            Ok(wrong && !wrong.IsDestroying && p.Holding.HeldItem == wrong && !pet.Tamed, "peixe de outra ilha recusado sem consumo (pedido real de rede)");

            int offers = 0;
            for (; offers < 100 && !pet.Tamed; offers++)
            {
                // Keep a wandering wild bird nearby without changing the actual feeding/ownership checks.
                item.Rig.position = at + Vector3.up * Penguins.Center;
                item.Rig.linearVelocity = Vector3.zero;
                yield return PetFish(210);
                var fish = p.Holding.HeldItem;
                if (!fish) { Ok(false, "peixe na mão para alimentar"); yield break; }
                PenguinTaming.Offer(life);
                yield return new WaitForSecondsRealtime(.9f);
                Ok(!fish || fish.IsDestroying, $"oferta {offers + 1}: consumiu exatamente o peixe oferecido");
            }
            Ok(pet.Tamed && pet.Owner == p.SteamID, $"domesticado pelo servidor apos {offers} peixes");
            Ok(StallMenu.IsOpen && StallMenu.Service == PenguinTaming.NameService && PenguinTaming.NameInput, "aceitou: abriu menu com campo de nome");
            if (!pet.Tamed || !PenguinTaming.NameInput) yield break;
            PenguinTaming.NameInput.text = "";
            StallMenu.Buttons[0].onClick.Invoke();
            Ok(StallMenu.IsOpen && StallMenu.StatusText.Length > 0, "nome vazio mantém o menu com aviso");
            PenguinTaming.NameInput.text = "Picolé 117";
            yield return new WaitForSecondsRealtime(.4f);
            yield return Shot("pinguim_nome_menu");
            StallMenu.Buttons[0].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.5f);
            Ok(pet.PetName == "Picolé 117" && item.GetName() == "Picolé 117" && !StallMenu.IsOpen, "confirmar salva o nome via rede e fecha o menu");
            Ok(!ChatManager.IsTyping, "confirmar não abre o chat");
            Ok(PenguinTaming.CleanName("<b>Fofo</b>\n") == "bFofo/b" && PenguinTaming.CleanName(new string('a', 25)) == "", "nome sem tags, quebras de linha ou comprimento abusivo");

            pet.Owner = p.SteamID + 1;
            Ok(!PenguinTaming.Rename(p, life, "Roubei"), "outro jogador não pode renomear o pet");
            pet.Owner = p.SteamID;

            // ponto seco com uma linha caminhavel de 9 m (chao a cada metro, sem degrau alto, nada na altura do pinguim).
            // O pinguim do teste nasce 2 m ao lado do bando, as vezes na beira da agua, encostado em marisco e pedra.
            var way = Vector3.forward;
            Vector3? start = null;
            foreach (float r in new[] { 0f, 3f, 6f, 9f, 12f })
            {
                for (int a = 0; a < 12 && start == null; a++)
                {
                    var c0 = PenguinFlock.Ground(origin + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * r);
                    if (c0 == null || c0.Value.y < WaterManager.WaterHeight + .3f) continue;
                    for (int k = 0; k < 16 && start == null; k++)
                    {
                        var w = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
                        bool ok = !Physics.SphereCast(c0.Value + Vector3.up * (Penguins.Center + .1f), .3f, w, out _, 9f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore);
                        float lastY = c0.Value.y;
                        for (int s = 1; s <= 9 && ok; s++)
                        {
                            var g = PenguinFlock.Ground(c0.Value + w * s);
                            ok = g != null && g.Value.y > WaterManager.WaterHeight + .2f && Mathf.Abs(g.Value.y - lastY) < .35f;
                            if (ok) lastY = g.Value.y;
                        }
                        if (ok) { start = c0; way = w; }
                    }
                }
                if (start != null) break;
            }
            Log($"    ponto do teste de seguir: {(start.HasValue ? start.Value + " indo para " + way : "nenhum (fica onde esta)")}");
            if (start.HasValue)
            {
                item.Rig.position = start.Value + Vector3.up * (Penguins.Center + .05f);
                item.Rig.linearVelocity = Vector3.zero;
                p.LocalTeleport(start.Value - way * 1.5f + Vector3.up * .2f, 0f, true);
                yield return new WaitForSecondsRealtime(1.5f);
            }
            var before = item.transform.position;
            var target = PenguinFlock.Ground(before + way * 8f) ?? before + way * 8f;
            p.LocalTeleport(target + Vector3.up * .2f, 0f, true);
            float d0 = Flat(item.transform.position - p.Transform.position);
            yield return new WaitForSecondsRealtime(4f);
            float d1 = Flat(item.transform.position - p.Transform.position);
            Ok(d1 < d0 - 2f, $"segue o dono andando ({d0:0.0} m -> {d1:0.0} m, modo {life.ModeName}, na mao {(item.SyncedHolder ? item.SyncedHolder.name : "ninguem")}, rig {(item.Rig ? (item.Rig.isKinematic ? "cinematico" : "fisica") : "-")}, {life.Debug})");
            if (d1 >= d0 - 2f && item.Rig)
            {
                // diagnostico: o corpo sai do lugar com um empurrao direto? quem esta por perto?
                var r0 = item.Rig.position; var t0 = item.transform.position;
                item.Rig.linearVelocity = Vector3.up * 3f;
                yield return new WaitForSecondsRealtime(.25f);
                Log($"    empurrao: rig {Vector3.Distance(item.Rig.position, r0):0.00} m, transform {Vector3.Distance(item.transform.position, t0):0.00} m; rig em {item.Rig.position}, transform em {item.transform.position}, rig no objeto {item.Rig.gameObject.name}");
                foreach (var col in Physics.OverlapSphere(item.Rig.position, .6f))
                    if (col.attachedRigidbody != item.Rig) Log($"    encostado em {col.name} (camada {LayerMask.LayerToName(col.gameObject.layer)})");
            }
            life.StartFlee(p.Transform.position, 0f);
            yield return new WaitForSecondsRealtime(.3f);
            Ok(life.ModeName == "Wander", "domesticado continua com o dono em vez de fugir com o bando");
            yield return Photo("pinguim_domesticado");

            // Round-trip actual SavedItem plus JSON metadata, as an inventory item of another player.
            var saved = (SavedItem)AccessTools.Method(typeof(SaveManager), "ItemToSavedItem").Invoke(null, new object[] { (byte)0, item });
            var world = new SaveManager.ServerSaveObject { Name = "PetRoundTrip", LastSave = 117,
                Players = new List<SavedPlayer> { new SavedPlayer { SteamID = p.SteamID + 1, HeldItem = new SavedItem(), InventoryItems = new List<SavedItem> { saved } } },
                WorldItems = new List<SavedWorldItem>() };
            var metadata = PenguinPetSave.Store(world);
            var world2 = JsonUtility.FromJson<SaveManager.ServerSaveObject>(JsonUtility.ToJson(world));
            PenguinPetSave.Restore(world2, JObject.Parse(metadata.ToString()));
            var restored = Object.Instantiate(Penguins.Prefab, item.transform.position + Vector3.right * 2f, Quaternion.identity);
            restored.LoadFromSave(world2.Players[0].InventoryItems[0]);
            var pet2 = restored.GetComponent<PenguinPet>();
            Ok(pet2 && pet2.Tamed && pet2.Owner == p.SteamID && pet2.PetName == pet.PetName, "nome e dono sobrevivem ao JSON no inventário de outro jogador");
            Object.Destroy(restored.gameObject);

            p.LocalTeleport(item.transform.position + Vector3.back, 0f, true);
            p.Hands.PrepareForItemPickup(Penguins.Id);
            p.Holding.PickUpItem(item, true);
            Server.Instance.SetItemHolder(item, p, null);
            yield return new WaitForSecondsRealtime(.7f);
            Ok(p.Holding.HeldItem == item && life.IsHeld, "domesticado ainda pode ser pego normalmente");
            bool stored = p.Inventory.ServerTryStoreHeldItem(item);
            yield return new WaitForSecondsRealtime(.4f);
            Ok(stored && item.IsInInventory, "domesticado ainda pode ir ao inventário");
            // Select the stored item again through the game's inventory flow, then eat it normally.
            int slot = -1;
            foreach (var pair in p.Inventory._items) if (pair.Value == item) slot = pair.Key;
            if (slot >= 0) p.Inventory.ApplySlot(slot);
            yield return Until(() => p.Holding.HeldItem == item && !item.IsInInventory, 3f);
            Ok(p.Holding.HeldItem == item && !item.IsInInventory, "selecionar slot traz o pet de volta à mão");
            if (p.Holding.HeldItem != item) yield break;
            AccessTools.Method(typeof(PlayerEating), "StartEating").Invoke(p.Eating, null);
            yield return Until(() => !item || item.IsDestroying, 8f);
            Ok(!item || item.IsDestroying, "pet continua comestível pelo caminho normal do jogo");
        }

        private IEnumerator QaPetSave(bool load)
        {
            if (load)
            {
                yield return Until(() => PenguinLife.All.Any(l => l && l.GetComponent<PenguinPet>() && l.GetComponent<PenguinPet>().PetName == "Salvo 117"), 12f);
                var life = PenguinLife.All.FirstOrDefault(l => l && l.GetComponent<PenguinPet>() && l.GetComponent<PenguinPet>().PetName == "Salvo 117");
                Ok(life && PenguinTaming.Pet(life).Tamed && PenguinTaming.Pet(life).Owner == Player.LocalPlayer.SteamID, "save real: nome e dono voltaram após encerrar e reabrir o jogo");
                if (life) life.Item.Despawn();
                yield break;
            }
            var p = Player.LocalPlayer;
            var ground = PenguinFlock.Ground(p.Transform.position + Vector3.right * 2f) ?? p.Transform.position;
            var item = Object.Instantiate(Penguins.Prefab, ground + Vector3.up * Penguins.Center, Quaternion.identity);
            item.Creature.ServerKillOnSpawn(); ExplosionManager.Instance.Spawn(item.gameObject);
            var pet = PenguinTaming.Pet(item.GetComponent<PenguinLife>());
            pet.Tamed = true; pet.Owner = p.SteamID; pet.PetName = "Salvo 117";
            yield return new WaitForSecondsRealtime(.5f);
            SaveManager.SaveServer();
            Ok(SaveManager.CurServerSave.WorldItems.Any(w => w.Item != null && w.Item.ItemID == Penguins.Id), "save real: pinguim incluído nos itens salvos do mundo");
        }
    }
}
