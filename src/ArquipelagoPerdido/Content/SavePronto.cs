using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;

namespace ArquipelagoPerdido.Content
{
    /// <summary>
    /// Save "Arquipélago - Pronto": o jogo base terminado ate a Ilha do Vulcao (todas as ilhas liberadas, barco com o
    /// melhor motor, radar, churrasqueira, dinheiro), para ir direto as ilhas novas. Criado pelo proprio sistema de save
    /// do jogo (aparece na lista de partidas). No primeiro carregamento entrega bolsos, isca-osso (wishbone) no maximo e
    /// um kit de armas/vara com os upgrades do jogo base, tudo pelas funcoes do jogo.
    /// </summary>
    internal static class SavePronto
    {
        public const string SaveName = "Arquipelago - Pronto v4"; // v4: armas da loja do Vulcao no chao + motor pirata (v1-v3 ja usados)

        /// <summary>Cria o save se ainda nao existir (chamado depois que o jogo le a lista de partidas).</summary>
        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.LoadAllServers))]
        private static class Ensure
        {
            private static void Postfix()
            {
                try
                {
                    if (!Plugin.SavePronto.Value) return;
                    if (SaveManager.ServerSaves.Any(s => s != null && s.Name == SaveName)) return;
                    var obj = new SaveManager.ServerSaveObject
                    {
                        Name = SaveName,
                        LastSave = DateTime.UtcNow.Ticks,
                        SpawnedIsland = 4,          // Ilha do Vulcao
                        MaxIsland = 5,              // todas as ilhas do jogo base liberadas -> as 3 novas tambem
                        Money = 250000,
                        Euro = 20000,
                        UnlockedGrill = true,
                        UnlockedBoat = true,
                        UnlockedBoatRadar = true,
                        MotorIndex = Upgrades.PirateMotor, // o melhor barco: motor pirata do mod (o do jogo vai ate o duplo, 2)
                        Difficulty = Difficulty.Default,
                        HasUpdatedWorldPositions = true,
                    };
                    var json = JsonUtility.ToJson(obj);
                    AccessTools.Method(AccessTools.TypeByName("SaveSystem"), "SaveServer").Invoke(null, new object[] { SaveName, json });
                    SaveManager.ServerSaves.Add(obj);
                    Plugin.L.LogInfo($"[save] criado '{SaveName}' (Ilha do Vulcao, tudo liberado)");
                }
                catch (Exception e) { Plugin.L.LogWarning("[save] nao criei o save pronto: " + e.Message); }
            }
        }

        private static bool _granted;

        /// <summary>Kit do jogador na primeira vez que entra no save pronto (Runner chama a cada segundo).</summary>
        public static IEnumerator Tick()
        {
            if (_granted || !Plugin.SavePronto.Value) yield break;
            var save = SaveManager.CurServerSave;
            var p = Player.LocalPlayer;
            if (save == null || save.Name != SaveName || !p || !Server.Instance || !Server.Instance.IsServerInitialized || IslandManager.IsLoading) yield break;
            if (p.Inventory.ExtraSlots > 0 || save.Playtime > 120f) { _granted = true; yield break; }
            _granted = true;
            Plugin.L.LogInfo("[save] entregando o kit do save pronto");

            // bolsos extras (todos) e isca-osso no maximo
            for (byte i = 0; i <= 5; i++)
                try { p.Inventory.UnlockExtraPocket(i); } catch { }
            try
            {
                var wish = R.Get<Array>(typeof(PlayerInventory), p.Inventory, "_wishboneUpgrades");
                if (wish != null && wish.Length > 0) p.Inventory._syncedWishboneIndex.Value = (byte)(wish.Length - 1);
            }
            catch { }

            // kit: vara e armas do jogo base com os upgrades do jogo base no maximo
            foreach (var name in new[] { "castfishingrod", "sniperrifle", "shotgun", "assaultrifle", "knife" })
            {
                var proto = Find(name);
                if (!proto) continue;
                var held = p.Holding.HeldItem;
                if (held && !p.Inventory.ServerTryStoreHeldItem(held)) break; // inventario cheio
                p.Hands.PrepareForItemPickup(proto.ID);
                Server.Instance.BuyItem(proto.ID, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity, true);
                for (float t = 0; t < 3f && !(p.Holding.HeldItem && p.Holding.HeldItem.ID == proto.ID); t += 0.1f)
                    yield return new WaitForSeconds(0.1f);
                var it = p.Holding.HeldItem;
                if (!it || it.ID != proto.ID) continue;
                var att = it.GetComponentInChildren<Attachments>(true);
                if (att) att._syncedBulletIndex.Value = (byte)Mathf.Min(Upgrades.BulletLast, ArrLen(typeof(Attachments), att, "_bulletUpgrades") - 1);
                var mel = it.GetComponentInChildren<Melee>(true);
                if (mel) mel._syncedSharpnessIndex.Value = (byte)Mathf.Min(Upgrades.SharpLast, ArrLen(typeof(Melee), mel, "_sharpnessUpgrades") - 1);
                yield return new WaitForSeconds(0.3f);
            }
            var last = p.Holding.HeldItem;
            if (last) p.Inventory.ServerTryStoreHeldItem(last);
            yield return new WaitForSeconds(0.5f);

            yield return Ground(p);
            yield return new WaitForSeconds(0.5f);
            SaveManager.SaveServer();
            ChatManager.ChatMessage("<b>Arquipélago Perdido</b>: save pronto! Você está na Ilha do Vulcão com tudo liberado. As armas da loja do Vulcão estão no chão perto de você. As ilhas novas estão no radar — pegue o barco.");
        }

        /// <summary>Itens do mod no chao plano mais perto do jogador (tambem usado pelo teste: DevBridge "chao").</summary>
        public static IEnumerator Ground(Player p)
        {
            // no chao perto do jogador: as armas da loja do Vulcao (upgrades no maximo), uma vara de reserva e 3 peixes-gelo (comida da coruja)
            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            var ground = VolcanoWeapons(nameTo);
            var rod = Find("castfishingrod");
            if (rod) ground.Add(rod);
            var gelo = ModContent.C("gelo")?.Prefab;
            for (int i = 0; i < 3 && gelo; i++) ground.Add(gelo);
            var fwd = p.Camera.CamTransform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = p.Transform.forward;
            fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            // o spawn do Vulcao e na encosta: procura o chao plano mais perto (senao os itens rolam morro abaixo)
            var center = FlatSpot(p.Transform.position, 25f) ?? (p.Transform.position + fwd * 3f);
            Plugin.L.LogInfo($"[save] itens no chao em {center} (jogador em {p.Transform.position})");
            for (int i = 0; i < ground.Count; i++)
            {
                float k = ground.Count > 1 ? (i / (float)(ground.Count - 1) - 0.5f) : 0f;
                var at = center + right * (k * 4.5f) + fwd * ((i % 2) * 0.8f);
                if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out var h, 10f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) at = h.point;
                at += Vector3.up * 0.4f;
                try
                {
                    var go = UnityEngine.Object.Instantiate(ground[i], at, Quaternion.LookRotation(right));
                    if (go is Creature cr) cr.ServerKillOnSpawn();
                    ExplosionManager.Instance.Spawn(go.gameObject);
                    // upgrades do jogo no maximo, como as do kit
                    var att = go.GetComponentInChildren<Attachments>(true);
                    if (att) att._syncedBulletIndex.Value = (byte)Mathf.Min(Upgrades.BulletLast, ArrLen(typeof(Attachments), att, "_bulletUpgrades") - 1);
                    var mel = go.GetComponentInChildren<Melee>(true);
                    if (mel) mel._syncedSharpnessIndex.Value = (byte)Mathf.Min(Upgrades.SharpLast, ArrLen(typeof(Melee), mel, "_sharpnessUpgrades") - 1);
                }
                catch (Exception e) { Plugin.L.LogWarning("[save] item no chao: " + e.Message); }
                yield return new WaitForSeconds(0.1f);
            }
            Plugin.L.LogInfo($"[save] {ground.Count} itens no chao");
        }

        /// <summary>Armas que a loja de armas da Ilha do Vulcao (ilha 4) vende, sem as do mod.</summary>
        private static List<Item> VolcanoWeapons(Dictionary<string, Item> nameTo)
        {
            var list = new List<Item>();
            try
            {
                var isl = Templates.Island(4);
                var shop = isl ? isl.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "GunShop") : null;
                if (isl)
                    foreach (var ip in isl.GetComponentsInChildren<ItemPurchasable>(true))
                    {
                        if (shop && (ip.transform.position - shop.transform.position).sqrMagnitude > 9f * 9f) continue;
                        var it = R.Get<Item>(typeof(ItemPurchasable), ip, "_itemToPurchase");
                        if (!it || it.ID >= 200) continue; // 200+ = mod
                        if (!it.GetComponentInChildren<Weapon>(true) && !it.GetComponentInChildren<Melee>(true)) continue;
                        if (list.All(x => x.ID != it.ID)) list.Add(it);
                    }
            }
            catch (Exception e) { Plugin.L.LogWarning("[save] armas da loja do Vulcao: " + e.Message); }
            if (list.Count == 0)
                foreach (var n in new[] { "pistol", "shotgun", "sniperrifle", "assaultrifle", "knife" })
                    if (nameTo.TryGetValue(n, out var it) && it) list.Add(it);
            Plugin.L.LogInfo("[save] armas da loja do Vulcao: " + string.Join(", ", list.Select(i => i.name)));
            return list;
        }

        /// <summary>Ponto de chao plano (normal quase vertical num quadrado de 3 x 3 m) mais perto do jogador, sem ser agua.</summary>
        private static Vector3? FlatSpot(Vector3 from, float maxR)
        {
            Vector3? best = null;
            float bestD = float.MaxValue;
            for (float x = -maxR; x <= maxR; x += 1.5f)
                for (float z = -maxR; z <= maxR; z += 1.5f)
                {
                    float d = x * x + z * z;
                    if (d > maxR * maxR || d >= bestD || d < 4f) continue;
                    var c = from + new Vector3(x, 0f, z);
                    if (!Flat(c, out var hit)) continue;
                    if (hit.y <= WaterManager.WaterHeight + 0.3f) continue;
                    if (Mathf.Abs(hit.y - from.y) > 6f) continue;
                    bool ok = true;
                    foreach (var o in new[] { new Vector3(2f, 0, 0), new Vector3(-2f, 0, 0), new Vector3(0, 0, 2f), new Vector3(0, 0, -2f) })
                        if (!Flat(c + o, out var h2) || Mathf.Abs(h2.y - hit.y) > 0.35f) { ok = false; break; }
                    if (!ok) continue;
                    best = hit; bestD = d;
                }
            return best;
        }

        private static bool Flat(Vector3 at, out Vector3 point)
        {
            point = at;
            if (!Physics.Raycast(at + Vector3.up * 8f, Vector3.down, out var h, 20f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) return false;
            point = h.point;
            return h.normal.y > 0.96f;
        }

        private static int ArrLen(Type t, object o, string f)
        {
            try { return R.Get<Array>(t, o, f)?.Length ?? 1; } catch { return 1; }
        }

        private static Item Find(string key)
        {
            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            return nameTo.TryGetValue(key, out var it) ? it : nameTo.FirstOrDefault(kv => kv.Key.Contains(key)).Value;
        }
    }

    /// <summary>
    /// Fluxo para as ilhas novas: quando o progresso do jogo libera uma ilha do mod, avisa no chat com a direcao a partir
    /// de onde o jogador esta (o radar do barco ja mostra o ponto da ilha).
    /// </summary>
    internal static class IslandHints
    {
        private static readonly HashSet<byte> Announced = new HashSet<byte>();
        private static float _next;

        public static void Tick()
        {
            if (Time.time < _next) return;
            _next = Time.time + 3f;
            var p = Player.LocalPlayer;
            if (!p || !OnlineIslandManager.Instance || IslandManager.IsLoading) return;
            var novas = new List<string>();
            foreach (var d in ModIslands.All)
            {
                if (Announced.Contains(d.Id) || !ModIslands.IsUnlocked(d)) continue;
                Announced.Add(d.Id);
                var to = d.WorldPos - p.Transform.position;
                to.y = 0f;
                novas.Add($"<b>{(ModText.IsPortuguese ? d.NamePt : d.NameEn)}</b> ({Dir(to)}, ~{Mathf.RoundToInt(to.magnitude / 10f) * 10} m)");
            }
            if (novas.Count == 0) return;
            ChatManager.ChatMessage((ModText.IsPortuguese ? "Ilhas novas no radar do barco: " : "New islands on the boat radar: ") + string.Join(", ", novas));
        }

        private static string Dir(Vector3 v)
        {
            float a = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            if (a < 0) a += 360f;
            string[] pt = { "norte", "nordeste", "leste", "sudeste", "sul", "sudoeste", "oeste", "noroeste" };
            string[] en = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };
            int i = Mathf.RoundToInt(a / 45f) % 8;
            return ModText.IsPortuguese ? pt[i] : en[i];
        }
    }
}
