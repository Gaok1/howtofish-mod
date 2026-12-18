using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Testes de jogo com veredito (PASSOU/FALHOU no log), usando os mesmos caminhos do jogo:
    ///  qa_reset | qa_resumo
    ///  qa_bait chave [n]      sorteia a isca pela funcao da pesca (CreatureManager.GetRandomItem) e cria um peixe de verdade
    ///  qa_boss chave          chama o chefe pelo gatilho real (isca de chefe / ninho da coruja), confere a luta, mata com
    ///                         dano real (Server.HitCreature), confere a morte, o fim da luta e o que caiu
    ///  qa_npc id peixe        pega o peixe na mao, mata, joga no NPC e confere se ele comeu e pagou/avancou a missao
    ///  qa_shop                confere todas as lojas da ilha atual (item, malha de vitrine, preco)
    ///  qa_buy item            compra de verdade (cobra) e confere dinheiro e item na mao
    /// </summary>
    internal sealed partial class DevBridge
    {
        private static int _pass, _fail;
        private static readonly List<string> Fails = new List<string>();

        private static void Ok(bool cond, string what)
        {
            if (cond) { _pass++; Log("  PASSOU " + what); }
            else { _fail++; Fails.Add(what); Log("  FALHOU " + what); }
        }

        private IEnumerator Qa(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_reset": _pass = _fail = 0; Fails.Clear(); MuteMouse = false; return Nothing();
                case "qa_resumo": return Resumo();
                case "qa_mundo": return QaMundo();
                case "qa_bait": return QaBait(a[1], a.Length > 2 ? int.Parse(a[2]) : 300);
                case "qa_boss": return QaBoss(a[1]);
                case "qa_luta": return QaLuta(a.Length > 1 ? a[1] : "jamanta");
                case "qa_leva": return QaLeva(a.Length > 1 && a[1] == "rec");
                case "qa_trailer": return QaTrailer(a.Length > 1 ? a[1] : "jamanta");
                case "qa_rec_arma": return QaRecArma(a.Length > 1 ? a[1] : "arqarpao");
                case "qa_ritmo": return QaRitmo(a.Length > 1 ? a[1] : "jamanta", a.Length > 2 ? F(a[2]) : 120f);
                case "vfx": return QaVfx(a.Length > 1 ? a[1] : "raio");
                case "qa_push": return QaPush(new Vector3(F(a[1]), F(a[2]), F(a[3])));
                case "qa_arpao": return QaArpao();
                case "qa_mira": return QaMira();
                case "qa_mira_ads": return QaMiraAds(a.Length > 1 ? a[1] : null);
                case "qa_mira_cal": return QaMiraCal();
                case "qa_mira_anda": return QaMiraAnda();
                case "qa_oficina": return QaOficina();
                case "qa_tridente": return QaTridente();
                case "qa_npc": return QaNpc((byte)int.Parse(a[1]), a[2]);
                case "qa_shop": return QaShop();
                case "qa_buy": return QaBuy(a[1]);
                case "qa_prog": return QaProg(a.Length > 1 ? a[1] : null);
                case "npcrig": return NpcRig((byte)int.Parse(a[1]));
                case "qa_npcvida": return QaNpcVida((byte)int.Parse(a[1]), a.Length > 2 && a[2] == "rec");
                case "qa_pinguins": return QaPinguins(a.Length > 1 && a[1] == "rec");
                case "qa_domesticar": return QaPet();
                case "qa_pet_save": return QaPetSave(false);
                case "qa_pet_load": return QaPetSave(true);
                case "pinguim_volta": PinguimVolta(); return Nothing();
                case "qa_tempero_riscos": return QaTemperoRiscos();
                case "qa_tempero_itens": return QaTemperoItens();
                case "qa_tempero_rede": return QaTemperoRede();
                case "qa_tempero_dose": return QaTemperoDose();
                case "qa_tempero_vitrine": return QaTemperoVitrine();
                case "qa_tempero_coral": return QaTemperoCoral();
                case "qa_tempero_faro": return QaTemperoFaro(a.Length > 1 ? F(a[1]) : 20f);
                case "qa_tempero_pimenta": return QaTemperoPimenta();
                case "qa_museu": return QaMuseu(a.Length > 1 ? a[1].ToLowerInvariant() : "recife");
                default: return null;
            }
        }

        private static IEnumerator Nothing() { yield break; }

        private static IEnumerator Resumo()
        {
            Log($"RESUMO: {_pass} passou, {_fail} falhou");
            foreach (var f in Fails) Log("  - falhou: " + f);
            yield break;
        }

        private static Vector3 WaterPoint()
        {
            if (MarkerWorld("fish_1", Vector3.zero, out var p, out _)) return p;
            var pl = Player.LocalPlayer;
            return pl ? pl.Transform.position + pl.Transform.forward * 8f : Vector3.zero;
        }

        private static BaitInfo FindBait(string key)
        {
            var b = ModContent.Bait(key);
            if (b) return b;
            var all = R.GetStatic<List<BaitInfo>>(typeof(GameInfo), "_allBaits");
            var k = key.Replace(" ", "").ToLowerInvariant();
            return all?.FirstOrDefault(x => x && x.name.Replace(" ", "").ToLowerInvariant().Contains(k));
        }

        private static string NameOf(Fishable f) => f && f.ItemToSpawn ? f.ItemToSpawn.name : "(nada)";
        private static bool IsMod(Item it) => it && ModContent.ById(it.ID) != null;

        // ------------------------------------------------------------------ isca

        private IEnumerator QaBait(string key, int n)
        {
            Log($"[qa] isca {key}");
            var info = FindBait(key);
            Ok(info, $"isca '{key}' existe");
            if (!info) yield break;
            var w = info.ItemWeights;
            Ok(w != null && w.Count > 0, $"isca '{key}' tem tabela de peixes ({w?.Count ?? 0} entradas)");
            if (w == null || w.Count == 0) yield break;
            bool bossBait = w[0].Fishable && w[0].Fishable.ItemToSpawn is Creature bc && bc.BossType != BossType.None;
            Log($"  isca de chefe: {(bossBait ? "sim, chama " + NameOf(w[0].Fishable) : "nao")}");

            var pos = WaterPoint();
            var cm = CreatureManager.Instance;
            var counts = new Dictionary<string, int>();
            Fishable sample = null;
            int nulls = 0, mods = 0;
            for (int i = 0; i < n; i++)
            {
                var f = cm.GetRandomItem(pos, w);
                if (!f || !f.ItemToSpawn) { nulls++; continue; }
                var nm = f.ItemToSpawn.name;
                counts[nm] = counts.TryGetValue(nm, out var c) ? c + 1 : 1;
                if (IsMod(f.ItemToSpawn)) mods++;
                if (!sample && f.ItemToSpawn is Creature cr && cr.BossType == BossType.None) sample = f;
            }
            foreach (var kv in counts.OrderByDescending(x => x.Value))
                Log($"    {kv.Key}: {kv.Value * 100f / n:0.#}%");
            Ok(nulls == 0, $"todo sorteio da isca da um peixe ({nulls} vazios em {n})");
            Ok(mods > 0 || !ModContent.Bait(key), $"isca do mod puxa peixe do mod ({mods}/{n})");

            if (sample)
            {
                // como um peixe recem-pescado: cai em terra na frente do jogador (vivo e solto na agua o jogo apaga)
                var pl = Player.LocalPlayer;
                var land = pl.Transform.position + pl.Transform.forward * 2f + Vector3.up * 1.5f;
                var it = Object.Instantiate(sample.ItemToSpawn, land, Quaternion.identity);
                ExplosionManager.Instance.Spawn(it.gameObject);
                yield return new WaitForSecondsRealtime(1.5f);
                var cr = it ? it.Creature : null;
                Ok(cr && !cr.IsDead && cr.Hp > 0, $"peixe sorteado ({sample.ItemToSpawn.name}) nasce vivo (pescado)");
                Ok(it && it.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.isVisible || r.enabled), $"peixe {sample.ItemToSpawn.name} tem modelo");
                if (it) it.Despawn();
            }
        }

        // ------------------------------------------------------------------ chefes

        private IEnumerator QaBoss(string key)
        {
            Log($"[qa] chefe {key}");
            var def = ModContent.C(key);
            Ok(def != null && def.Prefab, $"chefe '{key}' registrado");
            if (def == null || !def.Prefab) yield break;
            var p = Player.LocalPlayer;

            if (BossManager.Boss)
            {
                Log("  ja havia um chefe ativo: matando antes");
                yield return Kill(BossManager.Boss, 30f);
            }
            Ok(!BossManager.Boss, "nenhum chefe ativo antes do teste");

            Creature boss = null;
            if (key == "coruja")
            {
                var nest = Object.FindObjectsByType<AlbatrossSpawner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault();
                Ok(nest, "ninho da coruja existe na ilha");
                if (!nest) yield break;
                var food = ModContent.C("gelo")?.Prefab;
                Ok(food, "peixe-gelo (comida da coruja) existe");
                if (!food) yield break;
                var trig = nest.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? nest.GetComponentInChildren<Collider>();
                var at = trig ? trig.bounds.center : nest.transform.position;
                // larga de cima, logo acima do chao do ninho (como o jogador faz)
                if (Physics.Raycast(at + Vector3.up * 4f, Vector3.down, out var gh, 12f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) at = gh.point + Vector3.up * 0.6f;
                var fish = Object.Instantiate(food, at, Quaternion.identity);
                fish.ServerKillOnSpawn();
                ExplosionManager.Instance.Spawn(fish.gameObject);
                Physics.SyncTransforms();
                if (trig) Log($"  area do ninho: y {trig.bounds.min.y:0.0} a {trig.bounds.max.y:0.0}, centro {trig.bounds.center}");
                Log($"  peixe-gelo largado no ninho em {at} (gatilho {(trig ? trig.bounds.size.ToString() : "-")} em {(trig ? PathOf(trig.transform) : "-")})");
                for (float t = 0; t < 25f && !BossManager.Boss; t += 0.25f)
                {
                    if (Mathf.Abs(t % 3f) < 0.01f)
                    {
                        var bi = R.Get<Creature>(typeof(AlbatrossSpawner), nest, "_bossItem");
                        Log($"    ninho: comida={(bi ? bi.name : "nenhuma")} ticks={R.Get<uint>(typeof(AlbatrossSpawner), nest, "_ticksWithBossInZone")} peixe em {(fish ? fish.transform.position.ToString() : "sumiu")} interagivel={(fish && fish.IsInteractable)} dentro={(fish && trig && trig.bounds.Contains(fish.transform.position))}");
                    }
                    yield return new WaitForSecondsRealtime(0.25f);
                }
                boss = BossManager.Boss;
                Ok(boss && boss.ID == def.Id, $"coruja apareceu pelo ninho ({(boss ? boss.name : "nada")})");
            }
            else
            {
                // a isca de chefe do jogo: a primeira entrada da tabela e o chefe
                var bait = ModContent.Baits.FirstOrDefault(b => b.Info && b.Info.ItemWeights.Count > 0 && b.Info.ItemWeights[0].Fishable
                                                                 && b.Info.ItemWeights[0].Fishable.ItemToSpawn && b.Info.ItemWeights[0].Fishable.ItemToSpawn.ID == def.Id);
                Ok(bait != null, $"existe isca que chama o {key} ({bait?.Key ?? "-"})");
                if (bait == null) yield break;
                Fishable pick = null;
                for (int i = 0; i < 60 && !pick; i++)
                {
                    var f = CreatureManager.Instance.GetRandomItem(WaterPoint(), bait.Info.ItemWeights);
                    if (f && f.ItemToSpawn && f.ItemToSpawn.ID == def.Id) pick = f;
                }
                Ok(pick, $"sorteio da isca {bait.Key} da o chefe");
                if (!pick) yield break;
                if (!MarkerWorld("boss_area", Vector3.zero, out var bp, out _)) bp = WaterPoint();
                var it = Object.Instantiate(pick.ItemToSpawn, bp + Vector3.down * 1.5f, Quaternion.identity);
                ExplosionManager.Instance.Spawn(it.gameObject);
                for (float t = 0; t < 6f && !BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
                boss = BossManager.Boss;
                Ok(boss && boss.ID == def.Id, $"luta de chefe comecou ({(boss ? boss.name : "nada")})");
            }
            if (!boss) yield break;
            Log($"  vida {boss.Hp}/{boss.MaxHp}, valor {boss.TotalWorth}");
            // foto e tamanho real (metros) antes de matar
            yield return new WaitForSecondsRealtime(2f);
            var rs = boss.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length > 0)
            {
                var bb = rs[0].bounds;
                foreach (var r in rs) bb.Encapsulate(r.bounds);
                Log($"  tamanho do {key}: {bb.size.x:0.0} x {bb.size.y:0.0} x {bb.size.z:0.0} m (maior lado {Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z)):0.0} m)");
                float dist = Mathf.Max(6f, bb.extents.magnitude * 2.2f);
                var pl = Player.LocalPlayer;
                // do mar aberto para a ilha (a ilha nao fica na frente)
                var isl = ModIslands.CurBuild != null && ModIslands.CurBuild.Root ? ModIslands.CurBuild.Root.position : (pl ? pl.Transform.position : bb.center + Vector3.back);
                var side = bb.center - isl;
                side.y = 0f;
                if (side.sqrMagnitude < 1f) side = Vector3.back;
                var campos = bb.center + side.normalized * dist + Vector3.up * dist * 0.35f;
                campos.y = Mathf.Max(campos.y, WaterManager.WaterHeight + 3f);
                yield return FreeCam(campos, Quaternion.LookRotation(bb.center - campos), "chefe_" + key, 55f);
                if (pl) { var at = bb.center + side.normalized * (bb.extents.magnitude + 4f); at.y = Mathf.Max(at.y, WaterManager.WaterHeight + 1f); }
            }

            var before = new HashSet<int>(Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Select(i => i.GetInstanceID()));
            var deathPos = boss.transform.position;
            yield return Kill(boss, 45f);
            if (boss) deathPos = boss.transform.position;
            Ok(boss && boss.IsDead, "chefe morreu com dano de arma");
            yield return new WaitForSecondsRealtime(1f);
            Ok(!BossManager.Boss, "luta de chefe encerrou (UI/musica)");
            yield return new WaitForSecondsRealtime(3f);
            var drops = Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(i => !before.Contains(i.GetInstanceID()) && (i.transform.position - deathPos).sqrMagnitude < 60f * 60f).ToList();
            foreach (var d in drops) Log($"    caiu: {d.name} (valor {d.TotalWorth})");
            if (key == "coruja") Ok(drops.Count > 0, $"coruja soltou trofeu/carne ({drops.Count} itens)");
            else Ok(boss && boss.gameObject.activeInHierarchy, $"corpo do chefe ficou pra coletar (valor {(boss ? boss.TotalWorth : 0)})");
        }

        private IEnumerator Kill(Creature c, float timeout)
        {
            var p = Player.LocalPlayer;
            int dmg = Mathf.Max(400, c.MaxHp / 8);
            float last = 0f;
            for (float t = 0; t < timeout && c && !c.IsDead; t += 0.3f)
            {
                Server.Instance.HitCreature(c, p, dmg, c.transform.position, Vector3.up);
                if (t - last >= 2f) { last = t; Log($"    vida {c.Hp}/{c.MaxHp}"); }
                yield return new WaitForSecondsRealtime(0.3f);
            }
        }

        // ------------------------------------------------------------------ NPC

        private IEnumerator QaNpc(byte id, string fishKey)
        {
            Log($"[qa] npc {id} recebendo {fishKey}");
            var npc = Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(n => R.Get<byte>(typeof(NPC), n, "_id") == id);
            Ok(npc, $"NPC {id} existe na ilha");
            if (!npc) yield break;
            var quests = npc.Quests;
            Log($"  missao: {(quests.Count > 0 ? quests[0].Type.ToString() : "-")}, itens {(quests.Count > 0 ? quests[0].QuestItems.Count : 0)}");
            int money0 = MoneyManager.Money, euro0 = MoneyManager.Euro;
            int prog0 = (R.Get<byte[]>(typeof(NPC), npc, "_serverProgressions") ?? new byte[0]).Sum(b => (int)b);

            var p = Player.LocalPlayer;
            Item item = null;
            var proto = FindItem(fishKey);
            for (int tries = 0; tries < 3 && !(item && item.Creature) && proto; tries++)
            {
                var prev = p.Holding.HeldItem;
                if (prev) { prev.Despawn(); yield return new WaitForSecondsRealtime(0.4f); }
                p.Hands.PrepareForItemPickup(proto.ID);
                Server.Instance.BuyItem(proto.ID, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity, true);
                // peixe vivo se debate e escapa da mao: mata assim que chegar
                for (float t = 0; t < 3f; t += Time.unscaledDeltaTime)
                {
                    var h = p.Holding.HeldItem;
                    if (h && h.ID == proto.ID && h.Creature) { item = h; break; }
                    yield return null;
                }
            }
            Ok(item && item.Creature, $"peixe {fishKey} na mao");
            if (!item || !item.Creature) yield break;
            // o NPC so aceita peixe que ja passou pela mao (HasBeenHeld): espera o jogo marcar
            for (float t = 0; t < 3f && item && !item.HasBeenHeld; t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
            Log($"  ja segurado={item && item.HasBeenHeld}, ultimo dono={(item && item.LastHolder ? item.LastHolder.name : "-")}");
            // mata (o servidor ignora dano antes do peixe terminar de nascer: insiste por ate 3 s)
            for (float t = 0; t < 3f && item && !item.Creature.IsDead; t += 0.2f)
            {
                item.Creature.ServerChangeHp(999999);
                yield return new WaitForSecondsRealtime(0.2f);
            }
            Ok(item && item.Creature.IsDead, "peixe morto (NPC so aceita morto)");
            Log($"  valor do peixe {item.TotalWorth} (moeda {item.Currency})");
            if (item.Holder) item.Drop(true);
            yield return new WaitForSecondsRealtime(0.3f);
            var trig = npc.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.isTrigger);
            var at = trig ? trig.bounds.center : npc.transform.position + Vector3.up + npc.transform.forward * 0.6f;
            item.RigidbodySync.StartSimulateLocal();
            item.transform.position = at;
            item.Rig.position = at;
            item.Rig.linearVelocity = Vector3.zero;
            bool eaten = false;
            for (float t = 0; t < 8f; t += 0.2f)
            {
                if (!item || item.IsDestroying || !item.gameObject.activeInHierarchy) { eaten = true; break; }
                yield return new WaitForSecondsRealtime(0.2f);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            int money1 = MoneyManager.Money, euro1 = MoneyManager.Euro;
            int prog1 = (R.Get<byte[]>(typeof(NPC), npc, "_serverProgressions") ?? new byte[0]).Sum(b => (int)b);
            Ok(eaten, $"NPC {id} pegou/comeu o {fishKey}");
            bool money = quests.Count > 0 && quests[0].Type == QuestType.Money;
            if (money) Ok(money1 > money0 || euro1 > euro0, $"NPC {id} pagou (dolar {money0}->{money1}, euro {euro0}->{euro1})");
            Ok(prog1 > prog0, $"NPC {id} contou o peixe na missao (progresso {prog0}->{prog1})");
        }

        // ------------------------------------------------------------------ lojas

        private IEnumerator QaShop()
        {
            var b = ModIslands.CurBuild;
            Ok(b != null && b.Root, "ilha do mod montada");
            if (b == null || !b.Root) yield break;
            var ps = b.Root.GetComponentsInChildren<Purchasable>(true);
            Log($"[qa] lojas da ilha {b.Def.Key}: {ps.Length}");
            int bad = 0;
            foreach (var pu in ps)
            {
                string what = "-";
                bool ok = true;
                if (pu is ItemPurchasable ip)
                {
                    var it = R.Get<Item>(typeof(ItemPurchasable), ip, "_itemToPurchase");
                    ok = it; what = it ? $"{it.name} ${it.Cost}" : "SEM ITEM";
                }
                else if (pu is BaitPurchasable bp)
                {
                    var bi = R.Get<BaitInfo>(typeof(BaitPurchasable), bp, "_bait");
                    ok = bi; what = bi ? $"isca {bi.name} ${bi.Cost}" : "SEM ISCA";
                }
                else what = pu.GetType().Name;
                bool visible = pu.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && r.gameObject.activeInHierarchy);
                if (!ok || !visible) bad++;
                Log($"    {pu.name}: {what}{(visible ? "" : " (INVISIVEL)")}");
            }
            Ok(ps.Length >= 20, $"ilha tem lojas no padrao do jogo ({ps.Length})");
            Ok(bad == 0, $"toda loja tem item e vitrine visivel ({bad} com problema)");
            foreach (var w in ModWeapons.All)
                if (ps.Any(pu => pu is ItemPurchasable ip && R.Get<Item>(typeof(ItemPurchasable), ip, "_itemToPurchase") == w.Prefab))
                    Log($"    vende {w.Key}");
        }

        /// <summary>qa_prog [esperado]: regra de liberacao das ilhas sem o DevMode; esperado = "rgc" (r/g/c abertas) para conferir.</summary>
        private static IEnumerator QaProg(string expected)
        {
            var got = "";
            foreach (var d in ModIslands.All)
            {
                bool u = ModIslands.IsUnlocked(d, true);
                Log($"  {d.Key}: {(u ? "LIBERADA" : "trancada")} (precisa ilha {d.NeedsMaxIsland}, chefe {d.NeedsBoss}; jogo base em {OnlineIslandManager.MaxIslandUnlocked})");
                if (u) got += d.Key[0];
            }
            if (expected != null) Ok(got == (expected == "-" ? "" : expected), $"ilhas liberadas = '{got}' (esperado '{expected}')");
            yield break;
        }

        private IEnumerator QaBuy(string name)
        {
            var item = FindItem(name);
            Ok(item, $"item {name} existe");
            if (!item) yield break;
            var p = Player.LocalPlayer;
            DazedCommands.IsServerCommand("/addmoney " + (item.Cost + 1000));
            yield return new WaitForSecondsRealtime(0.5f);
            int m0 = MoneyManager.Money;
            var prev = p.Holding.HeldItem;
            if (prev) { prev.Despawn(); yield return new WaitForSecondsRealtime(0.5f); }
            p.Hands.PrepareForItemPickup(item.ID);
            Server.Instance.BuyItem(item.ID, p, p.Holding.HeldItem, p.Transform.position + Vector3.up, Quaternion.identity, false);
            yield return new WaitForSecondsRealtime(2f);
            var h = p.Holding.HeldItem;
            Ok(h && h.ID == item.ID, $"comprou {name} e esta na mao");
            Ok(MoneyManager.Money == m0 - item.Cost, $"cobrou o preco certo ({m0} -> {MoneyManager.Money}, preco {item.Cost})");
        }

        // ------------------------------------------------------------------ luta de chefe (ataques do cerebro)

        /// <summary>Mira a camera do jogador num ponto do mundo.</summary>
        private static void AimAt(Vector3 pt)
        {
            var p = Player.LocalPlayer;
            var cam = p.Camera.CamTransform;
            var d = pt - cam.position;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(d.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            R.Set(typeof(PlayerCamera), p.Camera, "_rot", new Vector3(pitch, yaw, 0f));
        }

        private IEnumerator Photo(string name)
        {
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), name, 1280);
        }

        private static Vector3 LastImpact(Creature boss) => boss ? BossFx.Ground(BossFx.Center(boss)) : JamantaBrain.LastWarn;

        /// <summary>Foto de fora, de cima e de lado, enquadrando o ponto (camera livre, nao mexe no jogador).</summary>
        private IEnumerator Overhead(Vector3 pt, string name, float dist = 30f)
        {
            var pos = pt + new Vector3(0f, dist * 0.75f, -dist * 0.8f);
            yield return FreeCam(pos, Quaternion.LookRotation(pt - pos), name, 60f);
        }

        /// <summary>
        /// qa_luta jamanta: chama o chefe pela isca, deixa a luta correr com o jogador imortal e confere cada ataque do
        /// cerebro (Tempestade, Mergulho com impacto, Descarga colado nela, fase 2 em 50%) e se os eventos chegam no cliente.
        /// Fotografa os avisos e mata no fim.
        /// </summary>
        private IEnumerator QaLuta(string key)
        {
            Log($"[qa] luta {key}");
            if (key == "coruja") { yield return QaLutaCoruja(); yield break; }
            if (key == "megalodon") { yield return QaLutaMegalodon(); yield break; }
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(PlayerManager.InGodMode, "jogador imortal durante o teste");
            int ev0 = BossFx.Received;

            // chama pelo mesmo caminho do qa_boss (isca), mas sem matar
            if (BossManager.Boss) yield return Kill(BossManager.Boss, 30f);
            var def = ModContent.C(key);
            var bait = ModContent.Baits.FirstOrDefault(b => b.Info && b.Info.ItemWeights.Count > 0 && b.Info.ItemWeights[0].Fishable
                                                             && b.Info.ItemWeights[0].Fishable.ItemToSpawn && b.Info.ItemWeights[0].Fishable.ItemToSpawn.ID == def.Id);
            Fishable pick = null;
            for (int i = 0; bait != null && i < 60 && !pick; i++)
            {
                var f = CreatureManager.Instance.GetRandomItem(WaterPoint(), bait.Info.ItemWeights);
                if (f && f.ItemToSpawn && f.ItemToSpawn.ID == def.Id) pick = f;
            }
            Ok(pick, "isca sorteou o chefe");
            if (!pick) yield break;
            if (!MarkerWorld("boss_area", Vector3.zero, out var bp, out _)) bp = WaterPoint();
            var it = Object.Instantiate(pick.ItemToSpawn, bp + Vector3.down * 1.5f, Quaternion.identity);
            ExplosionManager.Instance.Spawn(it.gameObject);
            for (float t = 0; t < 6f && !BossManager.Boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            var boss = BossManager.Boss;
            Ok(boss && boss.ID == def.Id, "luta comecou");
            if (!boss) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            Ok(boss.GetComponent<JamantaBrain>(), "cerebro da jamanta ligado no servidor");

            // 0) movimento (1.1.5): rasantes rapidos, asas batendo sem parar, saltos, nunca parada em terra
            int fl0 = JamantaPose.Flaps;
            bool shotLeap = false, shotPass = false;
            int lp0 = JamantaBrain.Leaps;
            for (float t = 0; t < 16f && boss && !boss.IsDead; t += 0.1f)
            {
                if (!shotLeap && JamantaBrain.Leaps > lp0) { yield return new WaitForSecondsRealtime(0.35f); yield return Overhead(BossFx.Center(boss), "luta_salto", 22f); shotLeap = true; }
                if (!shotPass && t > 5f) { yield return Overhead(BossFx.Center(boss), "luta_rasante", 22f); shotPass = true; }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            if (JamantaBrain.Leaps == lp0)
            {
                JamantaBrain.Force = "salto";
                for (float t = 0; t < 6f && JamantaBrain.Leaps == lp0; t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
                if (JamantaBrain.Leaps > lp0) { yield return new WaitForSecondsRealtime(0.35f); yield return Overhead(BossFx.Center(boss), "luta_salto", 22f); }
            }
            Log($"[qa] jamanta: vel max {JamantaBrain.MaxSpeed:0.0} m/s, rasantes {JamantaBrain.Passes}, saltos {JamantaBrain.Leaps}, " +
                $"voltas ao mar {JamantaBrain.Returns} (teleporte {JamantaBrain.Teleports}, empacou {JamantaBrain.Stalls}), em terra {JamantaBrain.DryTime:0.0} s, batidas {JamantaPose.Flaps - fl0}");
            Ok(JamantaBrain.MaxSpeed >= 15f, $"rasante rapido ({JamantaBrain.MaxSpeed:0.0} m/s)");
            Ok(JamantaBrain.Passes >= 2, $"passou pelo alvo e voltou ({JamantaBrain.Passes} rasantes)");
            Ok(JamantaPose.Flaps - fl0 >= 8, $"asas batendo fora dos ataques ({JamantaPose.Flaps - fl0} batidas)");
            Ok(JamantaBrain.Leaps > lp0, $"saltou para fora d'agua ({JamantaBrain.Leaps - lp0}x)");

            // 1) Tempestade e Mergulho (forcados: nao depende da distancia sorteada)
            int st0 = JamantaBrain.Storms, dv0 = JamantaBrain.Dives, im0 = JamantaBrain.Impacts;
            JamantaBrain.Force = "tempestade";
            for (float t = 0; t < 10f && JamantaBrain.Storms == st0; t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
            if (JamantaBrain.Storms > st0) { var w = JamantaBrain.LastWarn; yield return new WaitForSecondsRealtime(0.6f); yield return Overhead(w, "luta_tempestade_aviso", 26f); yield return new WaitForSecondsRealtime(0.7f); yield return Overhead(w, "luta_tempestade_raio", 34f); }
            Ok(JamantaBrain.Storms > st0, $"Tempestade aconteceu ({JamantaBrain.Storms - st0}x, {JamantaBrain.Bolts} raios)");
            yield return new WaitForSecondsRealtime(2.5f);
            JamantaBrain.Force = "mergulho";
            bool shotDive = false, shotImpact = false;
            for (float t = 0; t < 12f && boss && !boss.IsDead && JamantaBrain.Impacts == im0; t += 0.05f)
            {
                if (!shotDive && JamantaBrain.Dives > dv0) { yield return new WaitForSecondsRealtime(0.55f); yield return Overhead(BossFx.Center(boss), "luta_mergulho_salto", 30f); shotDive = true; }
                yield return new WaitForSecondsRealtime(0.05f);
            }
            if (JamantaBrain.Impacts > im0 && !shotImpact) { yield return new WaitForSecondsRealtime(0.1f); yield return Overhead(LastImpact(boss), "luta_mergulho_impacto", 30f); }
            Ok(JamantaBrain.Dives > dv0, $"Mergulho-Trovao aconteceu ({JamantaBrain.Dives - dv0}x)");
            Ok(JamantaBrain.Impacts > im0, $"mergulho explodiu ao cair ({JamantaBrain.Impacts - im0}x)");
            yield return new WaitForSecondsRealtime(3f);

            // 2) Descarga: carga de 1 s e anel ate 11,5 m
            int dc0 = JamantaBrain.Discharges;
            JamantaBrain.Force = "descarga";
            for (float t = 0; t < 8f && JamantaBrain.Discharges == dc0; t += 0.1f) yield return new WaitForSecondsRealtime(0.1f);
            if (JamantaBrain.Discharges > dc0) { yield return new WaitForSecondsRealtime(0.6f); yield return Overhead(BossFx.Center(boss), "luta_descarga_aviso", 26f); yield return new WaitForSecondsRealtime(0.45f); yield return Overhead(BossFx.Center(boss), "luta_descarga", 30f); }
            Ok(JamantaBrain.Discharges > dc0, "Descarga (anel eletrico)");
            yield return new WaitForSecondsRealtime(2f);
            Ok(JamantaBrain.Hits > 0, $"ataques acertaram o jogador ({JamantaBrain.Hits} acertos no servidor)");

            // Cauda-Chicote: meia-lua de raios no setor de tras
            int wh0 = JamantaBrain.Whips, ls0 = JamantaBrain.Lashes;
            JamantaBrain.Force = "chicote";
            for (float t = 0; t < 8f && JamantaBrain.Lashes == ls0; t += 0.05f) yield return new WaitForSecondsRealtime(0.05f);
            if (JamantaBrain.Lashes > ls0) { yield return new WaitForSecondsRealtime(0.05f); yield return Overhead(BossFx.Center(boss), "luta_chicote_raio", 28f); }
            Ok(JamantaBrain.Whips > wh0 && JamantaBrain.Lashes > ls0, "Cauda-Chicote soltou a meia-lua");
            yield return new WaitForSecondsRealtime(2f);
            Log($"[qa] jamanta depois dos ataques: em terra {JamantaBrain.DryTime:0.0} s no total, voltas {JamantaBrain.Returns}, teleportes {JamantaBrain.Teleports}, acertos de voo {JamantaBrain.FlightHits}");
            Ok(JamantaBrain.DryTime < 6f, $"nao fica rastejando em terra ({JamantaBrain.DryTime:0.0} s fora d'agua sem voar)");
            var pose = boss ? boss.GetComponent<JamantaPose>() : null;
            Ok(pose && pose.JointCount >= 2, $"poses: juntas das asas achadas ({(pose ? pose.JointCount : 0)})");
            Ok(JamantaPose.Played > 0, $"poses tocadas nos ataques ({JamantaPose.Played})");

            // 3) fase 2: baixa a vida para logo abaixo de 50%
            if (boss && !boss.IsDead)
            {
                int target = Mathf.Max(1, (int)(BossManager.BossMaxHp * 0.48f));
                int dmg = boss.Hp - target;
                if (dmg > 0) Server.Instance.HitCreature(boss, p, dmg, boss.transform.position, Vector3.up);
                for (float t = 0; t < 4f && JamantaBrain.Phase2 == 0; t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
                Ok(JamantaBrain.Phase2 > 0, $"fase 2 em 50% (vida {boss.Hp}/{BossManager.BossMaxHp})");
                yield return new WaitForSecondsRealtime(0.4f);
                Ok(BossManager.IsImmortal, "imortal durante a troca de fase");
                yield return new WaitForSecondsRealtime(2.4f);
                yield return Overhead(BossFx.Center(boss), "luta_fase2_anel", 48f);
                yield return new WaitForSecondsRealtime(1.5f);
                Ok(!BossManager.IsImmortal, "voltou a tomar dano depois da troca");
                int b0 = JamantaBrain.Bolts;
                yield return new WaitForSecondsRealtime(8f);
                Ok(JamantaBrain.Bolts > b0, $"fase 2 solta raios ({JamantaBrain.Bolts - b0} em 8 s)");
            }
            Ok(BossFx.Received > ev0, $"eventos chegaram no cliente ({BossFx.Received - ev0})");

            var lastPos = boss ? BossFx.Center(boss) : p.Transform.position;
            if (boss && !boss.IsDead) yield return Kill(boss, 30f);
            Ok(!boss || boss.IsDead, "chefe morreu no fim");
            // como os chefes do jogo: explode, solta carne para carregar e o corpo some
            for (float t = 0; t < 5f && boss; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Ok(!boss, "corpo do chefe sumiu (nao fica o corpo gigante)");
            yield return new WaitForSecondsRealtime(0.5f);
            var meats = Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(i => i && i.name.Replace(" ", "").ToLowerInvariant().StartsWith("whalemeat") && (i.transform.position - lastPos).sqrMagnitude < 60f * 60f).ToList();
            Ok(meats.Count >= 3, $"carne para carregar caiu ({meats.Count} pedacos, valor {meats.Sum(m => m.TotalWorth)})");
            if (meats.Count > 0) yield return Overhead(meats[0].transform.position, "luta_premio", 14f);
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        // ------------------------------------------------------------------ arpao (plano 2026-12-12-arpao)

        private static float BulletDmg(Item it)
        {
            var a = it ? it.GetComponentInChildren<Attachments>(true) : null;
            var arr = a ? R.Get<BulletUpgrade[]>(typeof(Attachments), a, "_bulletUpgrades") : null;
            return arr != null && arr.Length > 0 ? arr[0].Damage : 0f;
        }

        /// <summary>Direcao livre na frente do jogador (sem parede por 'dist' metros), girando de 45 em 45 graus.</summary>
        private static Vector3 ClearDir(Player p, float dist)
        {
            var fwd = p.Camera.CamTransform.forward; fwd.y = 0f; fwd.Normalize();
            var chest = p.Transform.position + Vector3.up * 1.2f;
            for (int i = 0; i < 8; i++)
            {
                var d = Quaternion.Euler(0f, 45f * i, 0f) * fwd;
                if (!Physics.Raycast(chest, d, dist, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) return d;
            }
            return fwd;
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        /// <summary>
        /// qa_arpao: confere o plano do arpao. Parte 1 = numeros (dano 1,8x, recarga ~2,4 s); parte 2 = alvo marcado
        /// (+30% por 6 s, qualquer arma, morte da marcada sem erro); parte 3 = recolher a corda (puxa ate 25 m, ancora
        /// vence em 2 s, cancela ao bater, tiro real no chao).
        /// </summary>
        private IEnumerator QaArpao()
        {
            Log("[qa] arpao");
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return Exec("hold arqarpao");
            var h = p.Holding.HeldItem;
            Ok(h && h.ID == WeaponPowers.Arpao, "segurando o arpao");
            if (!h) yield break;

            // ---- parte 1: numeros
            var an = h.GetComponentInChildren<Animation>(true);
            float rl = an && an["Reload"] ? an["Reload"].length : -1f;
            Ok(Mathf.Abs(rl - 2.4f) < 0.15f, $"recarga ~2,4 s ({rl:0.00} s)");
            float ratio = BulletDmg(h) / Mathf.Max(1f, BulletDmg(FindItem("sniperrifle")));
            Ok(Mathf.Abs(ratio - 1.8f) < 0.05f, $"dano 1,8x da sniper ({ratio:0.00}x)");

            // ---- parte 2: alvo marcado
            var fwd2 = ClearDir(p, 8f);
            var proto = FindItem("blueshark");
            var shark = proto ? Object.Instantiate(proto, p.Transform.position + fwd2 * 6f + Vector3.up, Quaternion.identity) as Creature : null;
            if (shark) ExplosionManager.Instance.Spawn(shark.gameObject);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(shark && !shark.IsDead, "tubarao vivo para marcar");
            if (shark)
            {
                yield return Exec("fire 1 0.1"); // a marca so vale logo depois de um tiro do arpao (ShotRecently)
                Server.Instance.HitCreature(shark, p, 1, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.5f);
                Ok(HarpoonMark.IsMarked(shark), "arpao marcou o tubarao");
                yield return Overhead(shark.transform.position, "arpao_marca", 10f);
                yield return Exec("hold knife");
                int hp0 = shark.Hp;
                Server.Instance.HitCreature(shark, p, 100, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.4f);
                int d1 = hp0 - shark.Hp;
                Ok(d1 == 130, $"marcado toma +30% de outra arma ({d1} de 100)");
                yield return new WaitForSecondsRealtime(HarpoonMark.Duration + 0.3f);
                Ok(!HarpoonMark.IsMarked(shark), "marca acaba em 6 s");
                hp0 = shark.Hp;
                Server.Instance.HitCreature(shark, p, 100, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.4f);
                int d2 = hp0 - shark.Hp;
                Ok(d2 == 100, $"sem marca volta ao normal ({d2} de 100)");

                // morre marcado: corda some sem erro
                yield return Exec("hold arqarpao");
                yield return Exec("fire 1 0.1");
                Server.Instance.HitCreature(shark, p, 1, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(0.4f);
                int errs = 0;
                Application.LogCallback cb = (msg, st, type) => { if (type == LogType.Exception || type == LogType.Error) errs++; };
                Application.logMessageReceived += cb;
                Server.Instance.HitCreature(shark, p, 99999, shark.transform.position, Vector3.forward);
                yield return new WaitForSecondsRealtime(1.5f);
                Application.logMessageReceived -= cb;
                Ok(errs == 0, $"marcado morre sem erro ({errs} erros)");
            }

            // ---- parte 3: recolher a corda
            yield return Exec("hold arqarpao");
            var dir = ClearDir(p, 16f);
            var start = p.Transform.position;
            HarpoonRope.SetAnchor(start + dir * 15f, null, true);
            Ok(HarpoonRope.TryReel(), "recolher aceita ancora a 15 m");
            yield return new WaitForSecondsRealtime(1.2f);
            float moved = Flat(start, start + dir * 15f) - Flat(p.Transform.position, start + dir * 15f);
            Ok(moved >= 6f, $"puxou o jogador ({moved:0.0} m)");
            HarpoonRope.Release();
            yield return new WaitForSecondsRealtime(0.5f);

            HarpoonRope.SetAnchor(p.Transform.position + dir * 40f, null, true);
            Ok(!HarpoonRope.TryReel(), "nao puxa alem de 25 m");

            HarpoonRope.SetAnchor(p.Transform.position + dir * 10f, null, true);
            yield return new WaitForSecondsRealtime(HarpoonRope.AnchorLife + 0.1f);
            Ok(!HarpoonRope.TryReel() && !HarpoonRope.Active, "ancora vence em 2 s");

            HarpoonRope.SetAnchor(p.Transform.position + dir * 10f, null, false);
            Ok(!HarpoonRope.TryReel(), "peixe pequeno nao puxa o jogador");

            // parede: direcao com colisao a ate 12 m; ancora 3 m atras dela (o puxao bate e tem que cancelar)
            var chest = p.Transform.position + Vector3.up * 1.2f;
            RaycastHit wall = default; bool hasWall = false; Vector3 wdir = Vector3.forward;
            for (int i = 0; i < 32 && !hasWall; i++)
            {
                wdir = Quaternion.Euler(0f, 11.25f * i, 0f) * Vector3.forward;
                hasWall = Physics.Raycast(chest, wdir, out wall, 12f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) && wall.normal.y < 0.5f;
            }
            Ok(hasWall, "achou parede para o teste de batida");
            if (hasWall)
            {
                HarpoonRope.SetAnchor(wall.point + wdir * 3f, null, true);
                HarpoonRope.TryReel();
                float tw = 0f;
                while (HarpoonRope.Active && tw < 2.5f) { tw += 0.1f; yield return new WaitForSecondsRealtime(0.1f); }
                Ok(!HarpoonRope.Active && tw < 2f, $"cancela ao bater na parede ({tw:0.0} s)");
                HarpoonRope.Release();
            }

            // tiro real no chao + recolher
            // chao de verdade (acima da agua) a 6-14 m, numa direcao sem parede no caminho
            var ground = Vector3.zero; bool okGround = false;
            var eye = p.Camera.CamTransform.position;
            for (int i = 0; i < 16 && !okGround; i++)
                for (float r = 7f; r <= 14f && !okGround; r += 3.5f)
                {
                    var d = Quaternion.Euler(0f, 22.5f * i, 0f) * Vector3.forward;
                    var top = p.Transform.position + d * r + Vector3.up * 10f;
                    if (!Physics.Raycast(top, Vector3.down, out var gh, 30f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) continue;
                    if (gh.point.y < WaterManager.WaterHeight + 0.3f) continue;
                    var to = gh.point - eye;
                    if (Physics.Raycast(eye, to.normalized, to.magnitude - 0.3f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) continue;
                    ground = gh.point; okGround = true;
                }
            Ok(okGround, "achou chao seco para o tiro real");
            AimAt(ground);
            yield return new WaitForSecondsRealtime(0.4f);
            Log($"  mirando o chao em {ground} (jogador em {p.Transform.position}, cam {p.Camera.CamTransform.forward})");
            var before = p.Transform.position;
            yield return Overhead(before, "arpao_puxao_antes", 12f);
            yield return Exec("fire 1 0.6");
            bool reel = HarpoonRope.TryReel();
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Overhead(p.Transform.position, "arpao_puxao_depois", 12f);
            float m2 = Flat(before, ground) - Flat(p.Transform.position, ground);
            Ok(reel && m2 >= 3f, $"tiro real no chao + recolher puxa ({m2:0.0} m)");
            HarpoonRope.Release();

            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        /// <summary>
        /// qa_mira: tiro sem luneta sai pelo FirePoint.forward do modelo (Weapon.Shoot). Nas armas do mod o osso Gun tem
        /// pose nova; o cano tem que apontar para o que a mira (centro da tela) mostra, senao o tiro vai para outro lugar.
        /// </summary>
        private IEnumerator QaMira()
        {
            Log("[qa] mira das armas do mod");
            var p = Player.LocalPlayer;
            foreach (var key in new[] { "arqarpao", "arqgarrucha", "arqcanhaomao", "arqescopetaglacial" })
            {
                yield return Exec("hold " + key);
                yield return new WaitForSecondsRealtime(1.5f); // pose de Idle assentada
                var w = p.Holding.HeldItem as Weapon;
                var fp = w && w.Attachments ? w.Attachments.FirePoint : null;
                if (!fp) { Ok(false, $"{key}: FirePoint"); continue; }
                var cam = p.Camera.CamTransform;
                var aim = Physics.Raycast(cam.position, cam.forward, out var hh, 200f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore) ? hh.point : cam.position + cam.forward * 100f;
                float ang = Vector3.Angle(fp.forward, aim - fp.position);
                Ok(ang < 3f, $"{key}: cano aponta para a mira ({ang:0.0} graus)");
            }
        }

        // ------------------------------------------------------------------ tridente (plano 2026-12-12-tridente)

        private readonly List<Creature> _qaSharks = new List<Creature>();

        /// <summary>Tubarao vivo, parado no ar no ponto (cinematico), para testes de hitbox.</summary>
        private Creature QaShark(Vector3 pos)
        {
            var proto = FindItem("blueshark");
            var c = proto ? Object.Instantiate(proto, pos, Quaternion.identity) as Creature : null;
            if (!c) return null;
            ExplosionManager.Instance.Spawn(c.gameObject);
            if (c.Rig) { c.Rig.isKinematic = true; }
            c.transform.position = pos;
            _qaSharks.Add(c);
            return c;
        }

        private IEnumerator QaClearSharks()
        {
            foreach (var c in _qaSharks) if (c) { try { c.Despawn(); } catch { } }
            _qaSharks.Clear();
            yield return new WaitForSecondsRealtime(0.4f);
        }

        /// <summary>Olho do jogador e uma direcao horizontal livre de paredes por 'dist' metros.</summary>
        private static void QaEye(Player p, float dist, out Vector3 eye, out Vector3 dir, out Vector3 right)
        {
            dir = ClearDir(p, dist);
            eye = p.Camera.CamTransform.position;
            right = Vector3.Cross(Vector3.up, dir);
        }

        private IEnumerator QaHoldTrident(Player p)
        {
            yield return Exec("hold arqtridente");
            yield return new WaitForSecondsRealtime(0.3f);
        }

        /// <summary>
        /// qa_tridente: estocada perfurante (fila, hitbox larga, alcance), arremesso (atravessa, hitbox larga, crava com
        /// descarga, chamar de volta, volta sozinho, mao ocupada), dom do mar (nao afoga) e missao do Recife (falas e contagem).
        /// </summary>
        private IEnumerator QaTridente()
        {
            Log("[qa] tridente");
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            yield return QaHoldTrident(p);
            var tri = p.Holding.HeldItem;
            Ok(tri && tri.ID == WeaponPowers.Tridente, "segurando o tridente");
            if (!tri) yield break;
            int D = WeaponPowers.TridentDamage(tri);
            int D15 = Mathf.RoundToInt(D * 1.5f);
            Log($"  dano do tridente {D} (arremesso {D15})");

            // ---- 1) estocada fura a fila
            QaEye(p, 8f, out var eye, out var dir, out var right);
            var s1 = QaShark(eye + dir * 1.6f); var s2 = QaShark(eye + dir * 2.8f); var s3 = QaShark(eye + dir * 4.0f);
            var far = QaShark(eye + dir * 6.0f);
            yield return new WaitForSecondsRealtime(0.6f);
            AimAt(eye + dir * 4f);
            yield return new WaitForSecondsRealtime(0.3f);
            int[] h0 = { s1.Hp, s2.Hp, s3.Hp, far.Hp };
            yield return Exec("fire 1 1.2");
            Ok(h0[0] - s1.Hp >= D && h0[1] - s2.Hp >= D && h0[2] - s3.Hp >= D, $"estocada fura a fila de 3 ({h0[0] - s1.Hp}/{h0[1] - s2.Hp}/{h0[2] - s3.Hp} de {D})");
            Ok(h0[3] - far.Hp == 0, $"estocada nao alcanca alem de 4,5 m ({h0[3] - far.Hp})");
            yield return QaClearSharks();

            // ---- 2) estocada com hitbox larga (0,5 m para o lado da mira)
            var side = QaShark(eye + dir * 3.0f + right * 0.5f);
            yield return new WaitForSecondsRealtime(0.6f);
            AimAt(eye + dir * 4f);
            yield return new WaitForSecondsRealtime(0.3f);
            int hs = side.Hp;
            yield return Exec("fire 1 1.2");
            Ok(hs - side.Hp >= D, $"estocada acerta 0,5 m ao lado da mira ({hs - side.Hp} de {D})");
            yield return QaClearSharks();

            // ---- 4/5) arremesso atravessa e tem hitbox larga
            var t1 = QaShark(eye + dir * 5.0f); var t2 = QaShark(eye + dir * 8.0f); var t3 = QaShark(eye + dir * 6.5f + right * 0.6f);
            yield return new WaitForSecondsRealtime(0.6f);
            AimAt(eye + dir * 10f);
            yield return new WaitForSecondsRealtime(0.3f);
            int a1 = t1.Hp, a2 = t2.Hp, a3 = t3.Hp;
            TridentThrow.Throw(p.Holding.HeldItem);
            yield return new WaitForSecondsRealtime(1.0f);
            Ok(a1 - t1.Hp >= D15 && a2 - t2.Hp >= D15, $"arremesso atravessa 2 tubaroes ({a1 - t1.Hp}/{a2 - t2.Hp} de {D15})");
            Ok(a3 - t3.Hp >= D15, $"arremesso acerta 0,6 m ao lado do voo ({a3 - t3.Hp} de {D15})");
            yield return QaClearSharks();
            // espera voltar (sozinho, ate 10 s)
            for (float t = 0; t < 10f && !(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente); t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Ok(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente, "tridente volta sozinho para a mao (ate 10 s)");
            if (!(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente)) yield return QaHoldTrident(p);

            // ---- 6/7) crava no chao com descarga e volta quando chamado
            var g = p.Transform.position + ClearDir(p, 10f) * 8f;
            if (Physics.Raycast(g + Vector3.up * 10f, Vector3.down, out var gh, 30f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) g = gh.point;
            AimAt(g);
            yield return new WaitForSecondsRealtime(0.3f);
            int b0 = TridentThrow.Bursts;
            TridentThrow.Throw(p.Holding.HeldItem);
            yield return new WaitForSecondsRealtime(1.5f);
            Ok(TridentThrow.Bursts > b0, "tridente crava no chao e solta a descarga");
            yield return Overhead(g, "tridente_cravado", 10f);
            bool rc = TridentThrow.Recall(p);
            for (float t = 0; t < 4f && !(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente); t += 0.2f) yield return new WaitForSecondsRealtime(0.2f);
            Ok(rc && p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente, "chamar de volta traz o tridente para a mao (ate 4 s)");
            Ok(!TridentThrow.Recall(p), "chamar de volta sem tridente fora nao faz nada");
            if (!(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Tridente)) yield return QaHoldTrident(p);

            // ---- 9) mao ocupada na volta: cai aos pes
            AimAt(g);
            yield return new WaitForSecondsRealtime(0.3f);
            var thrown = p.Holding.HeldItem;
            TridentThrow.Throw(thrown);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Exec("hold knife");
            for (float t = 0; t < 11f && thrown && TridentThrow.Out(p); t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            yield return new WaitForSecondsRealtime(0.8f);
            bool atFeet = thrown && !thrown.Holder && Vector3.Distance(thrown.transform.position, p.Transform.position) < 3f;
            Ok(atFeet, $"mao ocupada: tridente cai aos pes ({(thrown ? Vector3.Distance(thrown.transform.position, p.Transform.position).ToString("0.0") : "sumiu")} m)");

            // ---- 11/12) dom do mar: nao afoga com o tridente; afoga sem
            if (PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            yield return new WaitForSecondsRealtime(0.3f);
            var land = p.Transform.position;
            var sea = WaterPoint(); sea.y = WaterManager.WaterHeight - 2.5f;
            yield return QaHoldTrident(p);
            int hp0 = p.Vitals.Health;
            p.LocalTeleport(sea, 0f, true);
            yield return new WaitForSecondsRealtime(4f);
            int lostTri = hp0 - p.Vitals.Health;
            float depthTri = WaterManager.WaterHeight - p.Camera.CamTransform.position.y;
            Ok(lostTri == 0 && depthTri > 0f, $"com o tridente nao afoga em 4 s debaixo d'agua (perdeu {lostTri}, cabeca {depthTri:0.0} m abaixo)");
            Ok(TridentSea.Active(p), "dom do mar ativo com o tridente na mao");
            p.LocalTeleport(land, 0f, true);
            yield return new WaitForSecondsRealtime(1f);
            yield return Exec("hold knife");
            hp0 = p.Vitals.Health;
            p.LocalTeleport(sea, 0f, true);
            yield return new WaitForSecondsRealtime(3.2f);
            int lostKnife = hp0 - p.Vitals.Health;
            p.LocalTeleport(land, 0f, true);
            yield return new WaitForSecondsRealtime(0.5f);
            Ok(lostKnife > 0, $"sem o tridente afoga (controle: perdeu {lostKnife})");
            Ok(!TridentSea.Active(p), "dom do mar desligado sem o tridente");
            if (!PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");

            // ---- 13/14) missao do Recife
            var npc = Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(n => R.Get<byte>(typeof(NPC), n, "_id") == 200);
            Ok(npc, "NPC 200 (churrasqueiro) na ilha");
            if (npc && npc.Quests.Count > 0)
            {
                var all = string.Join(" | ", npc.Quests[0].Lines.Select(l => l.GetLocalizedString()));
                Ok((all.Contains("Peixe-leão") || all.Contains("Lionfish")) && (all.Contains("Isca de Coral") || all.Contains("Coral Lure")), "missao nomeia os peixes e a isca");
                Ok(all.Contains("nos meus pés") || all.Contains("at my feet"), "missao diz como entregar");
            }
            var cnt = ArqQuestCount.Text(200, 1);
            Ok(cnt.Contains("1 de 3") || cnt.Contains("1 of 3"), $"missao conta as entregas (\"{cnt}\")");

            if (godWas != PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }
    }
}
