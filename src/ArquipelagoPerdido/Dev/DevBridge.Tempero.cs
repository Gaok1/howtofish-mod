using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Testes dos temperos (1.2.4), com veredito PASSOU/FALHOU como os outros qa_*. Rodar com tools/qa.sh.
    ///  qa_tempero_riscos  os 3 riscos do spec: (a) Faca do jogo a 7 m debaixo d'agua chega ao Melee.HitTarget num
    ///                     colisor Level; (b) a corda do arpao prende no mastro do naufragio grande a ate 25 m; (c) a grelha
    ///                     da 0,25 +- 0,03 de cozimento em 1 s. (a) e (c) na ilha atual (Recife se nao for ilha do mod),
    ///                     (b) no Cemiterio.
    ///  qa_tempero_itens   /spawn de cada ID novo (245-248): nome certo, ingrediente sem valor; o comprador da vila recusa
    ///                     os ingredientes; a picareta na estante da armaria da Geleira a $2.000. Roda na Geleira.
    ///  qa_tempero_rede    ida e volta local de cada mensagem do SpiceNet, com os campos iguais nos dois lados.
    ///  qa_tempero_grelha  temperar na grelha da ilha atual (Recife se nao for ilha do mod): o clique com a dose, as
    ///                     janelas de entrada e de saida de cada tempero, as recusas que gastam ou nao a dose, a dose no
    ///                     tick em que o colisor pisca, a saida por empurrao e o save com o tempero em curso. Salva o
    ///                     mundo (antes e depois, sem as sobras).
    ///  qa_tempero_coral   as 3 cabecas de coral do Recife assentam no chao; o golpe da Faca e o arpao de perto (3 m) e de
    ///                     longe; 6 golpes pelo broadcast dao 3 Cristais de Sal e 2 moreias; a moreia morta nao entra no
    ///                     inventario nem no save do jogador e some do ItemManager; o 7o golpe nao faz nada; com o
    ///                     relogio adiantado, o coral volta.
    ///  qa_tempero_faro [x] faro do pinguim domesticado na Geleira, com o relogio das coletas x vezes mais rapido (20): vai
    ///                     ao ponto, cisca e o monte nasce; Faca nao cava, picareta cava (3 Cristais Glaciais); o monte some
    ///                     sozinho em 120 s; com o dono a 20 m nao fareja; dono morto ou pinguim na mao cancelam sem erro.
    ///  qa_tempero_pimenta pimenteira no topo do mastro do Santa Bruma: some sem a nevoa verde e aparece com ela (forcada);
    ///                     fora da nevoa o E nao vale e avisa; E nas 3 pimentas da 3 Pimentas e 6 piranhas que somem
    ///                     mortas; a 4a tentativa nao faz nada e avisa; a proxima nevoa repoe as pimentas.
    /// </summary>
    internal sealed partial class DevBridge
    {
        // ------------------------------------------------------------------ comuns

        private static IEnumerable<Item> LiveItems() =>
            ItemManager.Items.Values.Where(i => i && !i.IsDestroying).Distinct().ToList();

        private static bool OnIsland(string key) =>
            ModIslands.CurDef != null && ModIslands.CurDef.Key == key && ModIslands.CurBuild != null && ModIslands.CurBuild.Root;

        /// <summary>Viaja para a ilha do mod (se ja nao estiver nela) e espera o jogador assentar.</summary>
        private IEnumerator GoIsland(string key)
        {
            if (OnIsland(key)) yield break;
            Log($"  indo para {key}");
            DazedCommands.IsServerCommand("/island " + key);
            for (float t = 0f; t < 60f && !(OnIsland(key) && !IslandManager.IsLoading && Player.LocalPlayer); t += 0.5f)
                yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForSecondsRealtime(3f);
            Ok(OnIsland(key), $"chegou na ilha {key}");
        }

        /// <summary>
        /// Roda 'body' e as corrotinas que ele chama (desaninhadas aqui, quadro a quadro), pegando a excecao de qualquer
        /// nivel. Na Unity, a excecao numa corrotina aninhada para a cadeia, e os finally de quem esperava por ela podem nao
        /// rodar: a limpeza do teste (relogio das coletas, nevoa forcada, godmode) ficava para tras ate reiniciar o jogo. Aqui
        /// a excecao vira FALHOU, os finally das corrotinas pendentes rodam (Dispose) e quem chamou segue para a limpeza.
        /// </summary>
        private static IEnumerator Guarded(IEnumerator body, string what)
        {
            var stack = new List<IEnumerator> { body }; // pilha (o fim da lista e o topo)
            while (stack.Count > 0)
            {
                object cur = null;
                bool next = false;
                Exception fail = null;
                var top = stack[stack.Count - 1];
                try
                {
                    next = top.MoveNext();
                    if (next) cur = top.Current;
                }
                catch (Exception e) { fail = e; }
                if (fail != null)
                {
                    Log("ERRO " + fail);
                    Ok(false, $"{what}: o teste caiu no meio ({fail.GetType().Name}: {fail.Message})");
                    for (int i = stack.Count - 1; i >= 0; i--)
                    {
                        try { (stack[i] as IDisposable)?.Dispose(); }
                        catch (Exception e) { Log("ERRO na limpeza: " + e.Message); }
                    }
                    yield break;
                }
                if (!next)
                {
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }
                // corrotina aninhada roda aqui dentro (as esperas da Unity, como WaitForSecondsRealtime, seguem para ela)
                if (cur is IEnumerator sub && !(cur is CustomYieldInstruction)) { stack.Add(sub); continue; }
                yield return cur;
            }
        }

        /// <summary>Desfaz no fim do bloco ('using var'), tambem quando o teste cai no meio (o Guarded chama o Dispose).</summary>
        private sealed class Undo : IDisposable
        {
            private Action _undo;
            internal Undo(Action undo) => _undo = undo;

            public void Dispose()
            {
                var u = _undo;
                _undo = null;
                u?.Invoke();
            }
        }

        /// <summary>Clique esquerdo pelo caminho do jogo (PlayerHolding: respeita BlockInputs e chama o PrimaryInput do item).</summary>
        private static void PressPrimary() =>
            AccessTools.Method(typeof(PlayerHolding), "PrimaryInput").Invoke(Player.LocalPlayer.Holding, new object[] { default(InputAction.CallbackContext) });

        private static void ReleasePrimary() =>
            AccessTools.Method(typeof(PlayerHolding), "PrimaryInputCanceled").Invoke(Player.LocalPlayer.Holding, new object[] { default(InputAction.CallbackContext) });

        /// <summary>Qa: o alvo que o golpe corpo a corpo do jogador local realmente acertou (Melee.HitTarget).</summary>
        [HarmonyPatch(typeof(Melee), "HitTarget")]
        private static class QaMeleeWatch
        {
            private static bool on;
            internal static Transform Target { get; private set; }

            internal static void Begin() { Target = null; on = true; }
            internal static void End() => on = false;

            private static void Prefix(Melee __instance, int side)
            {
                if (!on || !__instance || !Player.LocalPlayer || __instance.Holder != Player.LocalPlayer) return;
                var cur = R.Get<Transform[]>(typeof(Melee), __instance, "_curTarget");
                if (cur != null && side >= 0 && side < cur.Length && cur[side]) Target = cur[side];
            }
        }

        // ------------------------------------------------------------------ qa_tempero_riscos

        /// <summary>Profundidade da camera no teste (a): a das cabecas de coral (6-8 m).</summary>
        private const float QaDive = 7f;

        private IEnumerator QaTemperoRiscos()
        {
            Log("[qa] temperos: riscos do spec");
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode");
            try
            {
                yield return new WaitForSecondsRealtime(0.3f);
                if (ModIslands.CurDef == null) yield return GoIsland("recife");
                // cada risco a parte: um que cai nao pula os outros nem a limpeza
                yield return Guarded(RiskKnifeUnderwater(), "qa_tempero_riscos (a)");
                yield return Guarded(RiskGrill(), "qa_tempero_riscos (c)");
                yield return Guarded(RiskMast(), "qa_tempero_riscos (b)");
            }
            finally
            {
                // vale tambem se o teste cair no meio: sem corda presa, sem o vigia do golpe ligado e o godmode como estava
                QaMeleeWatch.End();
                HarpoonRope.Release();
                if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            }
        }

        /// <summary>(a) Faca do jogo a 7 m debaixo d'agua: o golpe chega ao Melee.HitTarget num colisor de teste Level.</summary>
        private IEnumerator RiskKnifeUnderwater()
        {
            var p = Player.LocalPlayer;
            yield return Exec("hold knife");
            var knife = p.Holding.HeldItem as Melee;
            var vanilla = FindItem("knife");
            Ok(knife && vanilla && knife.ID == vanilla.ID, "(a) segurando a Faca do jogo");
            if (!knife) yield break;
            if (!DeepSpot(QaDive + 2f, out var spot)) { Ok(false, "(a) achou agua com 9 m livres perto da ilha"); yield break; }

            var cam = p.Camera.CamTransform;
            var block = new GameObject("ArqQaAlvoLevel");
            block.layer = LayerMask.NameToLayer("Level");
            block.tag = "Level";
            block.AddComponent<BoxCollider>().size = Vector3.one * 0.6f;
            Transform got = null;
            float depth = 0f;
            for (int tries = 0; tries < 3 && got != block.transform; tries++)
            {
                p.LocalTeleport(spot, 0f, true);
                yield return new WaitForSecondsRealtime(0.3f);
                // o ponto do teleporte e o do corpo: desce mais o que faltar para a camera ficar a 7 m
                depth = WaterManager.GetWaterHeight(cam.position) - cam.position.y;
                if (depth < QaDive - 0.3f)
                {
                    spot.y -= QaDive - depth;
                    p.LocalTeleport(spot, 0f, true);
                    yield return new WaitForSecondsRealtime(0.3f);
                    depth = WaterManager.GetWaterHeight(cam.position) - cam.position.y;
                }
                block.transform.SetPositionAndRotation(cam.position + cam.forward * 1f, Quaternion.LookRotation(cam.forward));
                Physics.SyncTransforms();
                QaMeleeWatch.Begin();
                PressPrimary();
                yield return Until(() => QaMeleeWatch.Target, 1.5f);
                ReleasePrimary();
                QaMeleeWatch.End();
                got = QaMeleeWatch.Target;
                Log($"  tentativa {tries + 1}: camera a {depth:0.0} m da superficie; o golpe chegou em {(got ? $"'{got.name}' (tag {got.tag})" : "nada")}");
                yield return new WaitForSecondsRealtime(0.8f);
            }
            Ok(depth >= QaDive - 1f, $"(a) golpe dado a {depth:0.0} m de profundidade (pedido {QaDive:0} m)");
            Ok(got == block.transform, "(a) Faca debaixo d'agua chega ao Melee.HitTarget num colisor Level (senao: Coral aceita arpao a 3 m)");
            Object.Destroy(block);
            if (MarkerWorld("player_spawn", new Vector3(0f, 1.5f, 0f), out var land, out _)) p.LocalTeleport(land, 0f, true);
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Ponto na agua perto da ilha com 'depth' m de agua livre embaixo (sem terra, chao, pedra ou barco).</summary>
        private static bool DeepSpot(float depth, out Vector3 spot)
        {
            var b = ModIslands.CurBuild;
            var center = b != null && b.Root ? b.Root.position : Player.LocalPlayer.Transform.position;
            float water = WaterManager.WaterHeight;
            int mask = GameInfo.LevelLayer | GameInfo.BoatLayer;
            for (float r = 10f; r <= 120f; r += 6f)
                for (int i = 0; i < 24; i++)
                {
                    var top = center + Quaternion.Euler(0f, 15f * i, 0f) * Vector3.forward * r;
                    top.y = water + 40f;
                    // descendo do alto: bate em terra acima da agua ou em chao raso
                    if (Physics.SphereCast(top, 1f, Vector3.down, out _, 40f + depth, mask, QueryTriggerInteraction.Ignore)) continue;
                    spot = new Vector3(top.x, water - (depth - 2f), top.z);
                    return true;
                }
            spot = default;
            return false;
        }

        /// <summary>(c) Peixe abatido na grelha da ilha: +0,25 +- 0,03 de cozimento em 1 s.</summary>
        private IEnumerator RiskGrill()
        {
            var b = ModIslands.CurBuild;
            var box = b != null && b.Root ? b.Root.GetComponentsInChildren<GrillBox>(true).FirstOrDefault() : null;
            Ok(box, "(c) grelha ArqGrill na ilha");
            if (!box) yield break;
            if (!R.Get<bool>(box, "_isUnlocked"))
            {
                R.Set(box, "_isUnlocked", true);
                Log("  grelha trancada neste save (churrasqueiro do jogo): liberada so nesta grelha, para o teste");
            }
            float perTick = R.Get<float>(box, "_cookPerTick");
            Log($"  _cookPerTick {perTick:0.#####} por FixedUpdate, passo {Time.fixedDeltaTime:0.####} s, escala {Time.timeScale:0.##}: {perTick / Mathf.Max(1e-5f, Time.fixedDeltaTime):0.###}/s");

            var trig = box.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? box.GetComponentInChildren<Collider>(true);
            var at = trig ? trig.bounds.center : box.transform.position + Vector3.up * 0.3f;
            var def = ModContent.Creatures.FirstOrDefault(c => c.Prefab && c.Boss == BossType.None);
            Ok(def != null, "(c) peixe do mod para a grelha");
            if (def == null) yield break;
            var fish = Object.Instantiate((Item)def.Prefab, at, Quaternion.identity);
            fish.Creature.ServerKillOnSpawn();
            Server.Instance.Spawn(fish.gameObject);
            yield return Until(() => !fish || (fish.IsInteractable && fish.Creature.IsDead), 3f);
            if (!fish) { Ok(false, "(c) peixe de teste nasceu"); yield break; }
            fish.RigidbodySync.StartSimulateLocal();
            fish.transform.position = at;
            fish.Rig.position = at;
            fish.Rig.linearVelocity = Vector3.zero;
            var items = R.Get<List<Item>>(box, "_items");
            yield return Until(() => !fish || items.Contains(fish), 3f);
            if (fish && !items.Contains(fish))
            {
                items.Add(fish);
                Log("  o peixe nao entrou sozinho no gatilho da grelha: posto na lista dela");
            }
            float c0 = fish ? fish.Cookness : 0f;
            yield return new WaitForSeconds(1f);
            bool still = fish && items.Contains(fish);
            float gain = (fish ? fish.Cookness : c0) - c0;
            Ok(still, "(c) o peixe ficou na grelha o segundo inteiro");
            Ok(Mathf.Abs(gain - 0.25f) <= 0.03f, $"(c) grelha deu +{gain:0.###} de cozimento em 1 s (esperado 0,25 ± 0,03)");
            if (fish) fish.Despawn();
        }

        /// <summary>(b) Corda do arpao no mastro do naufragio grande do Cemiterio, a ate 25 m.</summary>
        private IEnumerator RiskMast()
        {
            yield return GoIsland("cemiterio");
            if (!OnIsland("cemiterio")) yield break;
            if (!FindMast(out var mast, out var top)) { Ok(false, "(b) achou o naufragio grande (Santa Bruma) com colisor"); yield break; }
            Log($"  mastro: topo em {top} ('{mast.name}', camada {LayerMask.LayerToName(mast.gameObject.layer)}, tag {mast.tag})");
            var p = Player.LocalPlayer;
            yield return Exec("hold arqarpao");
            Ok(p.Holding.HeldItem && p.Holding.HeldItem.ID == WeaponPowers.Arpao, "(b) segurando o arpao");
            var aim = top + Vector3.down * 0.8f;
            if (!MastStand(mast, aim, out var stand)) { Ok(false, "(b) achou de onde ver o mastro a ate 22 m"); yield break; }
            var look = aim - stand;
            p.LocalTeleport(stand, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, true);
            yield return new WaitForSecondsRealtime(1.5f);
            AimAt(aim);
            yield return new WaitForSecondsRealtime(0.3f);

            var cam = p.Camera.CamTransform;
            bool hit = Physics.Raycast(cam.position, cam.forward, out var h, 40f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore);
            Log($"  mira de {cam.position}: {(hit ? $"bate em '{h.collider.name}' a {h.distance:0.0} m, altura {h.point.y:0.0}" : "nada")}");
            bool onMast = hit && h.collider == mast && h.point.y >= top.y - 3f;
            Ok(onMast, "(b) a linha de tiro do arpao bate no mastro (camada de projetil)");
            if (!onMast) yield break;
            float dist = Vector3.Distance(WeaponPowers.OwnerPos(p), h.point);
            AccessTools.Method(typeof(WeaponPowers), "AnchorHarpoon").Invoke(null, new object[] { h });
            bool reel = HarpoonRope.TryReel();
            Ok(reel && HarpoonRope.Active, $"(b) a corda prende no mastro e recolhe ({dist:0.0} m)");
            Ok(dist <= HarpoonRope.MaxDist, $"(b) mastro a ate {HarpoonRope.MaxDist:0} m ({dist:0.0} m)");
            yield return Until(() => !HarpoonRope.Active, 3f);
            Log($"  depois de recolher: jogador a {Vector3.Distance(WeaponPowers.OwnerPos(p), h.point):0.0} m da ancora");
            HarpoonRope.Release();
        }

        /// <summary>Mastro do naufragio grande do Cemiterio (Santa Bruma): o colisor dele e o vertice mais alto.</summary>
        private static bool FindMast(out MeshCollider mast, out Vector3 top)
        {
            top = default;
            var b = ModIslands.CurBuild;
            mast = b != null && b.Root
                ? b.Root.GetComponentsInChildren<MeshCollider>(true).FirstOrDefault(c => c.name.StartsWith("Santa Bruma", StringComparison.Ordinal))
                : null;
            if (!mast || !mast.sharedMesh) return false;
            var m = mast.transform.localToWorldMatrix;
            float best = float.NegativeInfinity;
            foreach (var v in mast.sharedMesh.vertices)
            {
                var w = m.MultiplyPoint3x4(v);
                if (w.y > best) { best = w.y; top = w; }
            }
            return best > float.NegativeInfinity;
        }

        /// <summary>De onde atirar no mastro: no chao (ou boiando) a 9-16 m, com a linha ate 'aim' batendo no mastro.</summary>
        private static bool MastStand(Collider mast, Vector3 aim, out Vector3 stand)
        {
            float water = WaterManager.WaterHeight;
            foreach (float d in new[] { 12f, 9f, 16f })
                for (int i = 0; i < 16; i++)
                {
                    var flat = aim + Quaternion.Euler(0f, 22.5f * i, 0f) * Vector3.forward * d;
                    var from = new Vector3(flat.x, aim.y + 15f, flat.z);
                    float ground = Physics.Raycast(from, Vector3.down, out var g, 60f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) ? g.point.y : water;
                    float feet = Mathf.Max(ground, water); // chao debaixo d'agua: o jogador boia
                    if (feet > aim.y - 1f) continue;       // mais alto que o topo do mastro (rocha, outro casco)
                    var eye = new Vector3(flat.x, feet + 1.6f, flat.z);
                    if (!Physics.Raycast(eye, (aim - eye).normalized, out var h, 30f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore)) continue;
                    if (h.collider != mast || h.point.y < aim.y - 2.5f || Vector3.Distance(eye, h.point) > HarpoonRope.MaxDist - 3f) continue;
                    stand = new Vector3(flat.x, feet + 0.3f, flat.z);
                    return true;
                }
            stand = default;
            return false;
        }

        // ------------------------------------------------------------------ qa_tempero_itens

        private static readonly (byte id, string pt, string en)[] SpiceNames =
        {
            (245, "Picareta de Gelo", "Ice Pick"),
            (246, "Cristal de Sal de Coral", "Coral Salt Crystal"),
            (247, "Cristal Glacial", "Glacial Crystal"),
            (248, "Pimenta Amaldiçoada", "Cursed Pepper"),
        };

        private IEnumerator QaTemperoItens()
        {
            Log("[qa] temperos: itens");
            yield return GoIsland("geleira");
            if (!OnIsland("geleira")) yield break;
            var p = Player.LocalPlayer;
            var held = p.Holding.HeldItem;
            if (held) { held.Despawn(); yield return new WaitForSecondsRealtime(0.4f); }
            var nameTo = R.GetStatic<Dictionary<string, Item>>(typeof(GameInfo), "_nameToSpawnable");
            var spices = new List<Item>();
            foreach (var (id, pt, en) in SpiceNames)
            {
                var proto = GameInfo.GetSpawnable(id);
                Ok(proto, $"ID {id} registrado no jogo");
                if (!proto) continue;
                var key = nameTo.FirstOrDefault(kv => kv.Value == proto).Key;
                Ok(key != null, $"ID {id} tem nome para o /spawn ({key ?? "-"})");
                if (key == null) continue;
                var before = new HashSet<Item>(LiveItems().Where(i => i.ID == id));
                DazedCommands.IsServerCommand("/spawn " + key);
                Item got = null;
                for (float t = 0f; t < 3f && !got; t += 0.1f)
                {
                    yield return new WaitForSecondsRealtime(0.1f);
                    got = LiveItems().FirstOrDefault(i => i.ID == id && !before.Contains(i));
                }
                Ok(got, $"/spawn {key} criou o item {id}");
                if (!got) continue;
                var want = ModText.Pick(pt, en);
                Ok(got.GetName() == want, $"{id}: nome '{got.GetName()}' (esperado '{want}')");
                if (ModWeapons.IsPickaxe(got))
                {
                    var m = got.GetComponentInChildren<Melee>(true);
                    var arr = m ? R.Get<SharpnessUpgrade[]>(typeof(Melee), m, "_sharpnessUpgrades") : null;
                    Ok(got.Cost == 2000 && got.Currency == Currency.Dollar, $"picareta custa $2.000 ({got.Currency} {got.Cost})");
                    Ok(arr != null && arr.Length == 1 && m.GetNextSharpnessUpgrade() == null, $"picareta sem afiacao ({arr?.Length ?? 0} nivel)");
                    Log($"  picareta: dano {(arr != null && arr.Length > 0 ? arr[0].Damage : -1)} por golpe, valor {got.TotalWorth}");
                    got.Despawn();
                }
                else
                {
                    Ok(got.TotalWorth == 0, $"{id}: TotalWorth {got.TotalWorth} (esperado 0)");
                    Ok(SpiceItems.KindOf(got).HasValue, $"{id}: KindOf reconhece o ingrediente ({SpiceItems.KindOf(got)})");
                    Ok(!got.Creature && !got.IsQuestItem, $"{id}: nem criatura nem item de missao (nao vira ficha do caca-niquel)");
                    spices.Add(got);
                }
            }
            yield return BuyerRefuses(spices);
            foreach (var s in spices) if (s) s.Despawn();
            ShelfHasPickaxe();
        }

        /// <summary>O comprador da ilha recusa os ingredientes: pelo CanEat do jogo e jogados de verdade no balcao dele.</summary>
        private IEnumerator BuyerRefuses(List<Item> spices)
        {
            byte buyerId = (byte)(201 + 2 * (ModIslands.CurDef.Id - ModIslands.FirstId));
            var buyer = Object.FindObjectsByType<NPC>(FindObjectsInactive.Exclude).FirstOrDefault(n => n.ID == buyerId);
            Ok(buyer, $"comprador {buyerId} da ilha");
            if (!buyer || spices.Count == 0) yield break;
            var p = Player.LocalPlayer;
            // o NPC so considera item que ja passou pela mao (HasBeenHeld): pega e solta cada um
            foreach (var s in spices)
            {
                var prev = p.Holding.HeldItem;
                if (prev && prev != s) { prev.Despawn(); yield return new WaitForSecondsRealtime(0.3f); }
                s.PickUp(p, true, true);
                yield return Until(() => !s || p.Holding.HeldItem == s, 3f);
                yield return new WaitForSecondsRealtime(0.2f);
                if (s && s.Holder) s.Drop(true);
                yield return new WaitForSecondsRealtime(0.3f);
            }
            var canEat = AccessTools.Method(typeof(NPC), "CanEat");
            foreach (var s in spices)
            {
                if (!s) continue;
                bool any = buyer.Quests.Any(q => (bool)canEat.Invoke(buyer, new object[] { q, s }));
                Ok(s.HasBeenHeld && !any, $"comprador {buyerId} recusa {s.GetName()} (CanEat; ja segurado={s.HasBeenHeld})");
            }
            int money0 = MoneyManager.Money;
            var trig = buyer.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.isTrigger);
            var at = trig ? trig.bounds.center : buyer.transform.position + Vector3.up + buyer.transform.forward * 0.6f;
            foreach (var s in spices)
            {
                if (!s) continue;
                s.RigidbodySync.StartSimulateLocal();
                s.transform.position = at;
                s.Rig.position = at;
                s.Rig.linearVelocity = Vector3.zero;
            }
            yield return new WaitForSecondsRealtime(5f);
            int eaten = spices.Count(s => !s || s.IsDestroying || !s.gameObject.activeInHierarchy);
            Ok(eaten == 0 && MoneyManager.Money == money0, $"jogados no comprador {buyerId}: ninguem come, ninguem paga ({eaten} comidos, ${money0} -> ${MoneyManager.Money})");
        }

        /// <summary>A picareta na estante da armaria da Geleira, a $2.000.</summary>
        private static void ShelfHasPickaxe()
        {
            var b = ModIslands.CurBuild;
            var pick = ModWeapons.Get("picareta");
            Ok(pick, "picareta registrada");
            if (!pick || b == null || !b.Root) return;
            var shops = b.Root.GetComponentsInChildren<ItemPurchasable>(true)
                .Where(ip => R.Get<Item>(typeof(ItemPurchasable), ip, "_itemToPurchase") == pick).ToList();
            Ok(shops.Count == 1, $"a Geleira vende a picareta ({shops.Count} vitrine)");
            var shop = shops.FirstOrDefault();
            if (!shop) return;
            bool visible = shop.gameObject.activeInHierarchy && shop.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && r.gameObject.activeInHierarchy);
            Log($"  vitrine {PathOf(shop.transform)} (preco na placa {R.Get<int>(typeof(Purchasable), shop, "_customCost")})");
            Ok(visible, "vitrine da picareta visivel");
            Ok(pick.Cost == 2000 && pick.Currency == Currency.Dollar, $"vitrine da picareta a $2.000 ({pick.Currency} {pick.Cost})");
            Ok(PathOf(shop.transform).Contains("ArqGunShop"), "picareta na estante da armaria");
        }

        // ------------------------------------------------------------------ qa_tempero_rede

        private static bool Same(SpiceNet.NodeState a, SpiceNet.NodeState b) =>
            a.Node == b.Node && a.Kind == b.Kind && a.Pos == b.Pos && a.HitsLeft == b.HitsLeft && a.Ready == b.Ready && a.Mask == b.Mask;

        private static string Show(SpiceNet.NodeState s) => $"no {s.Node} tipo {s.Kind} em {s.Pos} golpes {s.HitsLeft} pronto {s.Ready} mascara {s.Mask}";

        private IEnumerator QaTemperoRede()
        {
            Log("[qa] temperos: rede (ida e volta local)");
            var p = Player.LocalPlayer;
            Ok(p && Server.Instance && Server.Instance.IsServerInitialized, "anfitriao com jogador local");
            if (!p) yield break;
            // IDs negativos: nenhum no, peixe ou dose de verdade tem esses numeros, entao quem escuta ignora

            // ---- cliente -> anfitriao
            Player hitFrom = null;
            SpiceNet.Hit? hit = null;
            Action<Player, SpiceNet.Hit> onHit = (pl, m) => { hitFrom = pl; hit = m; };
            SpiceNet.HitReceived += onHit;
            Ok(SpiceNet.SendHit(-9001, SpiceNet.ToolArpao), "Hit enviado");
            yield return Until(() => hit.HasValue, 3f);
            SpiceNet.HitReceived -= onHit;
            Ok(hit.HasValue && hit.Value.Node == -9001 && hit.Value.Tool == SpiceNet.ToolArpao && hitFrom == p,
                $"Hit: ida e volta com os campos iguais ({(hit.HasValue ? $"no {hit.Value.Node}, ferramenta {hit.Value.Tool}" : "nao chegou")})");

            Player useFrom = null;
            SpiceNet.Use? use = null;
            Action<Player, SpiceNet.Use> onUse = (pl, m) => { useFrom = pl; use = m; };
            SpiceNet.UseReceived += onUse;
            Ok(SpiceNet.SendUse(-9002, -9003), "Use enviado");
            yield return Until(() => use.HasValue, 3f);
            SpiceNet.UseReceived -= onUse;
            Ok(use.HasValue && use.Value.Fish == -9002 && use.Value.Dose == -9003 && useFrom == p,
                $"Use: ida e volta com os campos iguais ({(use.HasValue ? $"peixe {use.Value.Fish}, dose {use.Value.Dose}" : "nao chegou")})");

            Player pickFrom = null;
            SpiceNet.Pick? pick = null;
            Action<Player, SpiceNet.Pick> onPick = (pl, m) => { pickFrom = pl; pick = m; };
            SpiceNet.PickReceived += onPick;
            Ok(SpiceNet.SendPick(-9004, 2), "Pick enviado");
            yield return Until(() => pick.HasValue, 3f);
            SpiceNet.PickReceived -= onPick;
            Ok(pick.HasValue && pick.Value.Node == -9004 && pick.Value.Index == 2 && pickFrom == p,
                $"Pick: ida e volta com os campos iguais ({(pick.HasValue ? $"no {pick.Value.Node}, pimenta {pick.Value.Index}" : "nao chegou")})");

            // ---- anfitriao -> todos
            var sent = new SpiceNet.NodeState { Node = -9005, Kind = (byte)SpiceKind.Pimenta, Pos = new Vector3(1.25f, -3.5f, 7.75f), HitsLeft = 4, Ready = true, Mask = 0b101 };
            SpiceNet.NodeState? node = null;
            Action<SpiceNet.NodeState> onNode = m => { if (m.Node == sent.Node) node = m; };
            SpiceNet.NodeChanged += onNode;
            SpiceNet.Publish(sent);
            yield return Until(() => node.HasValue, 3f);
            Ok(node.HasValue && Same(node.Value, sent), $"NodeState: ida e volta com os campos iguais ({(node.HasValue ? Show(node.Value) : "nao chegou")})");
            Ok(SpiceNet.TryLast(sent.Node, out var last) && Same(last, sent), "NodeState guardado no cliente (TryLast)");
            node = null;
            SpiceNet.AskForNodes();
            yield return Until(() => node.HasValue, 3f);
            Ok(node.HasValue && Same(node.Value, sent), "NodeState reenviado a quem pede ao entrar");
            SpiceNet.Forget(sent.Node);
            node = null;
            SpiceNet.AskForNodes();
            yield return Until(() => node.HasValue, 1.5f);
            SpiceNet.NodeChanged -= onNode;
            Ok(!node.HasValue && !SpiceNet.TryLast(sent.Node, out _), "no esquecido (Forget) nao e reenviado");

            var seasonings = new[]
            {
                new SpiceNet.Seasoning { Fish = -9006, Kind = (sbyte)SpiceKind.Glacial, Bursts = 3, Done = false },
                new SpiceNet.Seasoning { Fish = -9007, Kind = -1, Bursts = 0, Done = true },
            };
            foreach (var want in seasonings)
            {
                SpiceNet.Seasoning? got = null;
                Action<SpiceNet.Seasoning> onSeason = m => { if (m.Fish == want.Fish) got = m; };
                SpiceNet.SeasoningChanged += onSeason;
                SpiceNet.Publish(want);
                yield return Until(() => got.HasValue, 3f);
                SpiceNet.SeasoningChanged -= onSeason;
                bool same = got.HasValue && got.Value.Fish == want.Fish && got.Value.Kind == want.Kind && got.Value.Bursts == want.Bursts && got.Value.Done == want.Done;
                Ok(same, $"Seasoning: ida e volta com os campos iguais ({(got.HasValue ? $"peixe {got.Value.Fish} tipo {got.Value.Kind} estouros {got.Value.Bursts} fim {got.Value.Done}" : "nao chegou")})");
            }

            // aviso do mundo (Service -1) e resposta da Temperaria (Service = Stall.Spice)
            var notices = new (string pt, string en, bool error, VillageMarket.Stall? stall)[]
            {
                ("Teste do tempero: só um aviso.", "Spice test: just a notice.", true, null),
                ("Teste do tempero: resposta da banca.", "Spice test: stall reply.", false, VillageMarket.Stall.Spice),
            };
            foreach (var (pt, en, error, stall) in notices)
            {
                SpiceNet.Notice? note = null;
                Action<SpiceNet.Notice> onNote = m => note = m;
                SpiceNet.Noticed += onNote;
                SpiceNet.Tell(p, pt, en, error, stall);
                yield return Until(() => note.HasValue, 3f);
                SpiceNet.Noticed -= onNote;
                int service = stall.HasValue ? (int)stall.Value : -1;
                Ok(note.HasValue && note.Value.Text == ModText.Pick(pt, en) && note.Value.Error == error && note.Value.Service == service,
                    $"Notice: ida e volta com os campos iguais ({(note.HasValue ? $"'{note.Value.Text}' erro {note.Value.Error} banca {note.Value.Service}" : "nao chegou")})");
            }

            // para onde o aviso vai: menu so se for o da banca que respondeu
            int spice = (int)VillageMarket.Stall.Spice, museum = (int)VillageMarket.Stall.Museum;
            Ok(!SpiceNet.ToMenu(-1, true, museum) && !SpiceNet.ToMenu(-1, true, spice), "aviso do mundo vai para o chat mesmo com menu aberto");
            Ok(!SpiceNet.ToMenu(spice, true, museum), "resposta da Temperaria com o menu do Museu aberto vai para o chat");
            Ok(SpiceNet.ToMenu(spice, true, spice) && !SpiceNet.ToMenu(spice, false, spice), "resposta da Temperaria vai para o menu dela so se ele estiver aberto");
        }

        // ------------------------------------------------------------------ qa_tempero_grelha

        /// <summary>O que os passos do teste da grelha dividem.</summary>
        private sealed class GrelhaQa
        {
            public GrillBox Box;
            public List<Item> Items;
            public CreatureDef Def;
            public Vector3 At, Away;
            public readonly List<SpiceNet.Notice> Notes = new List<SpiceNet.Notice>();
            public readonly List<Item> Made = new List<Item>();
            public bool Saved;
        }

        private static void SetCook(Item it, float v) =>
            R.Get<FishNet.Object.Synchronizing.SyncVar<float>>(typeof(Item), it, "_cookness").Value = v;

        private static void PlaceAt(Item it, Vector3 at)
        {
            it.RigidbodySync.StartSimulateLocal();
            it.transform.position = at;
            it.Rig.position = at;
            it.Rig.linearVelocity = Vector3.zero;
            it.Rig.angularVelocity = Vector3.zero;
        }

        private static Vector3 CenterOf(Item it) => it.Rig ? it.Rig.worldCenterOfMass : it.transform.position;

        /// <summary>O TotalWorth do jogo com outro multiplicador de aposta (mesma conta, mesmos arredondamentos).</summary>
        private static int WorthWith(Item it, float bet) =>
            (int)((float)(int)((float)it.DefaultWorth * it.RandomizedWeight * GameInfo.CooknessWorthCurve.Evaluate(it.Cookness) * bet) * it.KillScoreMultiplier);

        private static Vector3 GroundAt(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var h, 8f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore) ? h.point : at;

        private static bool Got(GrelhaQa q, (string pt, string en) msg) => q.Notes.Any(n => n.Error && n.Text == ModText.Pick(msg.pt, msg.en));

        private static string Said(GrelhaQa q) => q.Notes.Count == 0 ? "nenhum aviso" : string.Join(" | ", q.Notes.Select(n => (n.Error ? "erro: " : "") + n.Text));

        private IEnumerator QaTemperoGrelha()
        {
            Log("[qa] temperos: grelha");
            if (ModIslands.CurDef == null) yield return GoIsland("recife");
            var b = ModIslands.CurBuild;
            var q = new GrelhaQa();
            q.Box = b != null && b.Root ? b.Root.GetComponentsInChildren<GrillBox>(true).FirstOrDefault() : null;
            Ok(q.Box, "grelha ArqGrill na ilha");
            if (!q.Box) yield break;
            if (!R.Get<bool>(q.Box, "_isUnlocked"))
            {
                R.Set(q.Box, "_isUnlocked", true);
                Log("  grelha trancada neste save (churrasqueiro do jogo): liberada so nesta grelha, para o teste");
            }
            q.Items = R.Get<List<Item>>(q.Box, "_items");
            q.Def = ModContent.Creatures.FirstOrDefault(c => c.Prefab && c.Boss == BossType.None && c.Prefab.DefaultWorth > 0);
            Ok(q.Def != null, "peixe do mod com valor para a grelha");
            if (q.Def == null) yield break;

            // jogador ao lado da grelha, olhando para ela; o ponto 'Away' (no chao, fora do gatilho) guarda os peixes tirados
            var trig = q.Box.GetComponents<Collider>().FirstOrDefault(c => c.isTrigger) ?? q.Box.GetComponentInChildren<Collider>(true);
            q.At = trig ? trig.bounds.center : q.Box.transform.position + Vector3.up * 0.3f;
            float reach = trig ? Mathf.Max(trig.bounds.extents.x, trig.bounds.extents.z) : 0.5f;
            var p = Player.LocalPlayer;
            var side = Vector3.ProjectOnPlane(p.Transform.position - q.At, Vector3.up);
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.forward;
            var stand = GroundAt(q.At + side * (reach + 0.9f)) + Vector3.up * 0.3f;
            q.Away = GroundAt(q.At + side * (reach + 2.4f) + Vector3.Cross(Vector3.up, side) * 0.8f) + Vector3.up * 0.4f;
            var look = q.At - stand;
            p.LocalTeleport(stand, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, true);
            yield return new WaitForSecondsRealtime(1f);
            Log($"  grelha em {q.At} (gatilho {(trig ? trig.bounds.size.ToString() : "-")}), jogador em {p.Transform.position}, " +
                $"peixe tirado vai para {q.Away}{(trig && trig.bounds.Contains(q.Away) ? " (DENTRO do gatilho!)" : "")}; peixe de teste {q.Def.Key}");
            var held = p.Holding.HeldItem;
            if (held) { held.Drop(true); yield return new WaitForSecondsRealtime(0.4f); }

            Action<SpiceNet.Notice> onNote = n => q.Notes.Add(n);
            SpiceNet.Noticed += onNote;
            try { yield return Guarded(GrelhaCases(q), "qa_tempero_grelha"); }
            finally
            {
                // vale tambem se o teste cair no meio
                SpiceNet.Noticed -= onNote;
                foreach (var it in q.Made) if (it && !it.IsDestroying && !it.IsDeinitializing) it.Despawn();
            }

            // limpeza: tudo que o teste criou some e o save volta a ficar sem as sobras
            yield return new WaitForSecondsRealtime(0.6f);
            if (q.Saved) SaveManager.SaveServer();
        }

        private IEnumerator GrelhaCases(GrelhaQa q)
        {
            var p = Player.LocalPlayer;
            var sal = GrillSeasoning.Windows(SpiceKind.Sal);
            var glacial = GrillSeasoning.Windows(SpiceKind.Glacial);
            var pimenta = GrillSeasoning.Windows(SpiceKind.Pimenta);
            Item fish = null, dose = null;

            // ---- 1. Sal em 0,1, tirado em 1,0, pelo clique de verdade (Postfix do PrimaryInput + mira de 3 m)
            yield return GrFish(q, f => fish = f);
            var a = fish;
            if (!a) { Ok(false, "peixe de teste abatido na grelha"); yield break; }
            float betA = a.BettingMultiplier;
            float cru = a.DefaultWorth * a.RandomizedWeight * a.KillScoreMultiplier;
            yield return GrDose(q, SpiceKind.Sal, d => dose = d);
            if (!dose) { Ok(false, "dose de Sal na mão"); yield break; }
            int idA = a.ObjectId, idDose = dose.ObjectId;
            SetCook(a, 0.1f);
            AimAt(CenterOf(a));
            yield return new WaitForSecondsRealtime(0.3f);
            SpiceNet.Use? clicked = null;
            Action<Player, SpiceNet.Use> onUse = (pl, m) => { if (pl == p) clicked = m; };
            SpiceNet.UseReceived += onUse;
            q.Notes.Clear();
            PressPrimary();
            ReleasePrimary();
            yield return Until(() => clicked.HasValue, 1.5f);
            SpiceNet.UseReceived -= onUse;
            Ok(clicked.HasValue && clicked.Value.Fish == idA && clicked.Value.Dose == idDose,
                $"clique com a dose mirando o peixe manda o Use ({(clicked.HasValue ? $"peixe {clicked.Value.Fish}, dose {clicked.Value.Dose}; esperado {idA}, {idDose}" : "nada saiu")})");
            if (!clicked.HasValue)
            {
                // a mira falhou: segue pelo caminho da rede para os outros casos rodarem
                SetCook(a, 0.1f);
                yield return GrUse(q, a, dose);
            }
            else yield return Until(() => q.Notes.Count > 0, 3f);
            var gsA = a ? a.GetComponent<GrillSeasoning>() : null;
            Log($"  Sal: tempero em curso {(bool)gsA}, cozimento {(a ? a.Cookness : -1f):0.00}; {Said(q)}");
            yield return GrTakeOut(a, 1f);
            if (a)
            {
                var sc = a.GetComponent<SeasonedCatch>();
                float curve = GameInfo.CooknessWorthCurve.Evaluate(a.Cookness);
                int want = WorthWith(a, betA * sal.bonus);
                Ok(sc && sc.Kind == (int)SpiceKind.Sal && Mathf.Abs(a.BettingMultiplier - betA * sal.bonus) < 1e-3f && Mathf.Abs(a.TotalWorth - want) <= 1,
                    $"Sal em 0,1 tirado em {a.Cookness:0.00}: valor {a.TotalWorth} = cru {cru:0} × {curve:0.###} (curva) × 1,5 (esperado {want} ± 1; multiplicador {a.BettingMultiplier:0.###}, tempero {(sc ? sc.Kind.ToString() : "-")})");
                Ok(Mathf.Abs(GameInfo.CooknessWorthCurve.Evaluate(1f) - 1.5f) < 0.02f,
                    $"a curva do jogo dá ×1,5 no ponto ({GameInfo.CooknessWorthCurve.Evaluate(1f):0.###} em 1,0; {GameInfo.CooknessWorthCurve.Evaluate(0f):0.###} cru)");
            }
            else Ok(false, "Sal: o peixe sumiu antes da conferência");

            // ---- 2. Glacial em 0,2: fora da entrada (0,4-0,7), recusado e a dose gasta
            yield return GrFish(q, f => fish = f);
            var bFish = fish;
            if (!bFish) { Ok(false, "segundo peixe na grelha"); yield break; }
            float betB = bFish.BettingMultiplier;
            yield return GrDose(q, SpiceKind.Glacial, d => dose = d);
            if (!dose) { Ok(false, "dose Glacial na mão"); yield break; }
            SetCook(bFish, 0.2f);
            yield return GrUse(q, bFish, dose);
            bool spent = !dose || dose.IsDestroying;
            Ok(spent && !bFish.GetComponent<GrillSeasoning>() && Mathf.Abs(bFish.BettingMultiplier - betB) < 1e-3f && q.Notes.Any(n => n.Error),
                $"Glacial em 0,2 (entra {GrillSeasoning.Span(glacial.enter, true)}): recusado e dose gasta (gasta {spent}; {Said(q)})");

            // ---- 3. Pimenta em 0,9, tirada antes do 1o estouro: sem bonus. Sem depender do relogio: no MESMO quadro, aplica
            // (TryApply direto, no anfitriao), poe o cozimento em 1,0 (dentro da saida) e tira o peixe da grelha. O estouro
            // so acontece com o peixe na grelha (e 0,6 s depois de temperar, no minimo), entao a saida tem sempre 0
            // estouros; o cozimento na janela garante que so a regra do estouro pode negar o bonus.
            yield return GrDose(q, SpiceKind.Pimenta, d => dose = d);
            if (!dose) { Ok(false, "dose de Pimenta na mão"); yield break; }
            // o Until volta no mesmo quadro em que o peixe esta na lista (os gatilhos so mudam a lista no passo de fisica)
            yield return Until(() => !bFish || q.Items.Contains(bFish), 1f);
            if (!bFish) { Ok(false, "Pimenta: o peixe sumiu"); yield break; }
            SetCook(bFish, 0.9f);
            q.Notes.Clear();
            bool tookB = GrillSeasoning.TryApply(p, bFish, dose);
            var gsB = bFish.GetComponent<GrillSeasoning>();
            SetCook(bFish, 1f);
            q.Items.Remove(bFish);
            PlaceAt(bFish, q.Away);
            yield return Until(() => !bFish || !bFish.GetComponent<GrillSeasoning>(), 3f);
            var exitB = GrillSeasoning.LastExit;
            Ok(tookB && gsB && exitB.HasValue && exitB.Value.Fish == bFish.ObjectId && exitB.Value.Bursts == 0 &&
               GrillSeasoning.In(exitB.Value.Cook, pimenta.exit) && !exitB.Value.Hit &&
               !bFish.GetComponent<SeasonedCatch>() && Mathf.Abs(bFish.BettingMultiplier - betB) < 1e-3f,
                $"Pimenta tirada antes do 1º estouro: sem bônus (pegou na entrada {tookB}, saída {(exitB.HasValue ? $"{exitB.Value.Cook:0.00} com {exitB.Value.Bursts} estouros" : "-")}, multiplicador {bFish.BettingMultiplier:0.###}; {Said(q)})");

            // ---- 4. Pimenta com 1 estouro, tirada em 1,05: x2,5
            yield return GrFish(q, f => fish = f);
            var c = fish;
            if (!c) { Ok(false, "terceiro peixe na grelha"); yield break; }
            float betC = c.BettingMultiplier;
            yield return GrDose(q, SpiceKind.Pimenta, d => dose = d);
            if (!dose) { Ok(false, "dose de Pimenta na mão"); yield break; }
            SetCook(c, 0.9f);
            yield return GrUse(q, c, dose);
            var gsC = c.GetComponent<GrillSeasoning>();
            if (gsC) yield return Until(() => !gsC || gsC.Bursts >= 1, GrillSeasoning.BurstEveryMax + 1f);
            byte burstsC = gsC ? gsC.Bursts : (byte)0;
            yield return GrTakeOut(c, 1.05f);
            var exitC = GrillSeasoning.LastExit;
            var scC = c ? c.GetComponent<SeasonedCatch>() : null;
            int wantC = c ? WorthWith(c, betC * pimenta.bonus) : -1;
            Ok(c && scC && scC.Kind == (int)SpiceKind.Pimenta && burstsC >= 1 && exitC.HasValue && exitC.Value.Fish == c.ObjectId && exitC.Value.Hit &&
               Mathf.Abs(c.BettingMultiplier - betC * pimenta.bonus) < 1e-3f && Mathf.Abs(c.TotalWorth - wantC) <= 1,
                $"Pimenta com 1 estouro tirada em 1,05: ×2,5 (estouros {burstsC}, saída {(exitC.HasValue ? exitC.Value.Cook.ToString("0.00") : "-")}, multiplicador {(c ? c.BettingMultiplier : 0f):0.###}, valor {(c ? c.TotalWorth : 0)} de {wantC})");

            // ---- 5. segunda dose no peixe com SeasonedCatch (de volta na grelha, cozimento dentro da entrada do Sal)
            if (c && c.Holder) { c.Drop(true); yield return new WaitForSecondsRealtime(0.2f); }
            if (c) PlaceAt(c, q.At + Vector3.up * 0.1f);
            yield return Until(() => !c || q.Items.Contains(c), 3f);
            yield return GrDose(q, SpiceKind.Sal, d => dose = d);
            if (!dose || !c) { Ok(false, "dose de Sal na mão e peixe temperado na grelha"); yield break; }
            float betC2 = c.BettingMultiplier;
            SetCook(c, 0.1f);
            bool cOnGrill = q.Items.Contains(c);
            yield return GrUse(q, c, dose);
            Ok(cOnGrill && dose && !dose.IsDestroying && dose.SyncedHolder == p && !c.GetComponent<GrillSeasoning>() &&
               Mathf.Abs(c.BettingMultiplier - betC2) < 1e-3f && Got(q, GrillSeasoning.MsgSeasoned),
                $"segunda dose num peixe com SeasonedCatch: recusada, dose mantida (na grelha {cOnGrill}; {Said(q)})");

            // ---- 6. dose com o peixe fora da grelha (o da Pimenta sem bonus, no chao) e sem peixe na mira
            SetCook(bFish, 0.1f);
            bool bOff = !q.Items.Contains(bFish) && !bFish.SyncedHolder;
            yield return GrUse(q, bFish, dose);
            Ok(bOff && dose && !dose.IsDestroying && dose.SyncedHolder == p && !bFish.GetComponent<GrillSeasoning>() && Got(q, GrillSeasoning.MsgNotOnGrill),
                $"dose com o peixe fora da grelha: recusada, dose mantida (fora {bOff}; {Said(q)})");
            var cam = p.Camera.CamTransform;
            AimAt(cam.position + Vector3.up * 20f + cam.forward);
            yield return new WaitForSecondsRealtime(0.5f);
            clicked = null;
            SpiceNet.UseReceived += onUse;
            PressPrimary();
            ReleasePrimary();
            yield return Until(() => clicked.HasValue, 1f);
            SpiceNet.UseReceived -= onUse;
            Ok(!clicked.HasValue && dose && !dose.IsDestroying && dose.SyncedHolder == p,
                "clique com a dose sem peixe na mira: nada vai ao anfitrião e a dose fica na mão");

            // ---- 7. dose no tick em que o colisor pisca: pega; depois o peixe empurrado para fora da grelha (AddForce)
            // dentro da janela de saida: recebe o bonus
            yield return GrFish(q, f => fish = f);
            var e = fish;
            if (!e) { Ok(false, "quarto peixe na grelha"); yield break; }
            float betE = e.BettingMultiplier;
            yield return GrDose(q, SpiceKind.Glacial, d => dose = d);
            if (!dose) { Ok(false, "dose Glacial na mão"); yield break; }
            SetCook(e, 0.5f);
            // primeiro o colisor do peixe pisca (o OnTriggerExit de verdade da grelha tira o peixe da lista) e a dose chega
            // nesse mesmo tick: vale a grelha em que ele estava ha menos de 0,3 s; o proximo OnTriggerStay o poe de volta
            yield return Until(() => !e || q.Items.Contains(e), 1f);
            var colE = e ? e.GetComponentsInChildren<Collider>().FirstOrDefault(cl => ItemManager.Get(cl) == e) : null;
            if (colE) AccessTools.Method(typeof(GrillBox), "OnTriggerExit").Invoke(q.Box, new object[] { colE });
            bool blinked = colE && e && !q.Items.Contains(e);
            q.Notes.Clear();
            bool tookE = blinked && GrillSeasoning.TryApply(p, e, dose);
            Ok(blinked && tookE && e.GetComponent<GrillSeasoning>(),
                $"o colisor do peixe pisca fora da lista da grelha e a dose nesse tick pega (fora da lista {blinked}, pegou {tookE})");
            if (!tookE) yield return GrUse(q, e, dose); // segue pelo caminho da rede para o caso do empurrao rodar
            var gsE = e.GetComponent<GrillSeasoning>();
            SetCook(e, 1f);
            var push = Vector3.ProjectOnPlane(q.Away - q.At, Vector3.up).normalized * 6f + Vector3.up * 2.5f;
            e.RigidbodySync.StartSimulateLocal();
            e.Rig.AddForce(push, ForceMode.VelocityChange);
            yield return Until(() => !e || !e.GetComponent<GrillSeasoning>(), 3f);
            var exitE = GrillSeasoning.LastExit;
            var scE = e ? e.GetComponent<SeasonedCatch>() : null;
            Ok(gsE && e && scE && scE.Kind == (int)SpiceKind.Glacial && !q.Items.Contains(e) && !e.SyncedHolder &&
               Mathf.Abs(e.BettingMultiplier - betE * glacial.bonus) < 1e-3f,
                $"peixe empurrado para fora da grelha por AddForce na janela: recebe o bônus (saída {(exitE.HasValue ? exitE.Value.Cook.ToString("0.00") : "-")}, multiplicador {(e ? e.BettingMultiplier : 0f):0.###})");

            // ---- 8. salvar e carregar com o tempero em curso: sem erro, peixe sem bonus
            yield return GrFish(q, f => fish = f);
            var g = fish;
            if (!g) { Ok(false, "quinto peixe na grelha"); yield break; }
            float betG = g.BettingMultiplier;
            yield return GrDose(q, SpiceKind.Sal, d => dose = d);
            if (!dose) { Ok(false, "dose de Sal na mão"); yield break; }
            SetCook(g, 0.1f);
            yield return GrUse(q, g, dose);
            bool runningG = g.GetComponent<GrillSeasoning>();
            int idG = g.ObjectId;
            // quem entra no meio: o cliente que nao sabe do tempero pede o estado ao entrar e recebe o tempero em curso
            SpiceNet.Seasoning? resent = null;
            Action<SpiceNet.Seasoning> onSeason = m => { if (m.Fish == idG && !m.Done) resent = m; };
            SpiceNet.SeasoningChanged += onSeason;
            SpiceBar.Forget(idG);
            SpiceNet.AskForNodes();
            yield return Until(() => resent.HasValue, 3f);
            Ok(runningG && resent.HasValue && resent.Value.Kind == (sbyte)SpiceKind.Sal && SpiceBar.Running(idG) == SpiceKind.Sal,
                $"quem entra no meio recebe o tempero em curso e a barra volta a saber dele ({(resent.HasValue ? $"tipo {resent.Value.Kind}, estouros {resent.Value.Bursts}" : "nada reenviado")})");
            int errs = 0;
            Application.LogCallback cb = (msg, st, type) => { if (type == LogType.Exception || type == LogType.Error) errs++; };
            Application.logMessageReceived += cb;
            SaveManager.SaveServer();
            q.Saved = true;
            var saved = (SavedItem)AccessTools.Method(typeof(SaveManager), "ItemToSavedItem").Invoke(null, new object[] { (byte)0, g });
            bool inSave = SaveManager.CurServerSave?.WorldItems?.Any(w => w?.Item != null && w.Item.ItemID == g.ID && Mathf.Abs(w.Item.Cookness - g.Cookness) < 0.05f) ?? false;
            // "carregar": o mesmo caminho do jogo para item do mundo salvo
            var loaded = ItemManager.Instance.SpawnSavedItem(new SavedWorldItem
            {
                Item = saved, Position = q.Away + Vector3.up * 0.3f - Island.GetClosestIslandPos(Vector3.zero), Rotation = Quaternion.identity, IsDeadCreature = true,
            }, true);
            if (loaded) q.Made.Add(loaded);
            yield return new WaitForSecondsRealtime(1f);
            // e o mundo fechando: o peixe com o tempero em curso some
            g.Despawn();
            yield return new WaitForSecondsRealtime(0.6f);
            Application.logMessageReceived -= cb;
            resent = null;
            SpiceNet.AskForNodes();
            yield return Until(() => resent.HasValue, 1.5f);
            SpiceNet.SeasoningChanged -= onSeason;
            Ok(!resent.HasValue, "o tempero que acabou (peixe sumiu) sai do cache e não é reenviado a quem entra");
            Ok(runningG && errs == 0 && saved != null && Mathf.Abs(saved.BettingMultiplier - betG) < 1e-3f && loaded &&
               !loaded.GetComponent<SeasonedCatch>() && !loaded.GetComponent<GrillSeasoning>() && GrillSeasoning.Active(loaded) == null &&
               Mathf.Abs(loaded.BettingMultiplier - betG) < 1e-3f && SpiceBar.Running(idG) == null,
                $"salvar e carregar com tempero em curso: sem erro, peixe sem bônus ({errs} erros; tempero em curso {runningG}; no save {inSave}; " +
                $"multiplicador salvo {(saved != null ? saved.BettingMultiplier : -1f):0.###}, carregado {(loaded ? loaded.BettingMultiplier : -1f):0.###})");
        }

        /// <summary>Peixe do mod novo, abatido, posto no gatilho da grelha.</summary>
        private IEnumerator GrFish(GrelhaQa q, Action<Item> got)
        {
            var at = q.At + Vector3.up * 0.1f;
            Item fish = Object.Instantiate(q.Def.Prefab, at, Quaternion.identity);
            fish.Creature.ServerKillOnSpawn();
            Server.Instance.Spawn(fish.gameObject);
            q.Made.Add(fish);
            yield return Until(() => !fish || (fish.IsInteractable && fish.Creature.IsDead), 3f);
            if (!fish) { got(null); yield break; }
            PlaceAt(fish, at);
            yield return Until(() => !fish || q.Items.Contains(fish), 3f);
            if (fish && !q.Items.Contains(fish))
            {
                q.Items.Add(fish);
                Log("  o peixe nao entrou sozinho no gatilho da grelha: posto na lista dela");
            }
            got(fish);
        }

        /// <summary>Dose nova do tempero na mao do jogador (a mao livre antes).</summary>
        private IEnumerator GrDose(GrelhaQa q, SpiceKind kind, Action<Item> got)
        {
            var p = Player.LocalPlayer;
            yield return GrFreeHand(q);
            var dose = SpiceItems.Spawn(kind, p.Transform.position + p.Transform.forward * 0.6f + Vector3.up, 1).FirstOrDefault();
            if (!dose) { got(null); yield break; }
            q.Made.Add(dose);
            yield return Until(() => !dose || dose.IsInteractable, 2f);
            if (dose) dose.PickUp(p, true, true);
            yield return Until(() => !dose || (p.Holding.HeldItem == dose && dose.SyncedHolder == p), 3f);
            got(dose && p.Holding.HeldItem == dose && dose.SyncedHolder == p ? dose : null);
        }

        /// <summary>Mao livre: dose que sobrou some; peixe do teste vai para o chao, fora da grelha; o resto cai.</summary>
        private IEnumerator GrFreeHand(GrelhaQa q)
        {
            var held = Player.LocalPlayer.Holding.HeldItem;
            if (!held) yield break;
            if (held.IsDestroying)
            {
                // dose gasta ainda sumindo: espera sair da mao (pegar outra agora guardaria a que esta sumindo)
                yield return Until(() => !Player.LocalPlayer.Holding.HeldItem, 1f);
                yield break;
            }
            if (!q.Made.Contains(held)) held.Drop(true);
            else if (held.Creature)
            {
                held.Drop(true);
                yield return new WaitForSecondsRealtime(0.2f);
                if (held) PlaceAt(held, q.Away);
            }
            else held.Despawn();
            yield return new WaitForSecondsRealtime(0.4f);
        }

        /// <summary>Usa a dose pelo caminho da rede (o que o clique manda) e espera o aviso do anfitriao.</summary>
        private IEnumerator GrUse(GrelhaQa q, Item fish, Item dose)
        {
            q.Notes.Clear();
            SpiceNet.SendUse(fish ? fish.ObjectId : -1, dose ? dose.ObjectId : -1);
            yield return Until(() => q.Notes.Count > 0, 3f);
        }

        /// <summary>
        /// Tira o peixe da grelha com a mao, com o cozimento em 'cook', e espera o fim do tempero. Antes espera a dose gasta
        /// sair da mao (senao o SetItemHolder do jogo tenta guardar a dose que esta sumindo no inventario).
        /// </summary>
        private IEnumerator GrTakeOut(Item fish, float cook)
        {
            var p = Player.LocalPlayer;
            yield return Until(() => !p.Holding.HeldItem, 0.6f);
            if (!fish) yield break;
            SetCook(fish, cook);
            fish.PickUp(p, true, true);
            yield return Until(() => !fish || !fish.GetComponent<GrillSeasoning>(), 3f);
        }

        // ------------------------------------------------------------------ coletas (comuns)

        private static HashSet<Item> SpiceSnapshot() => new HashSet<Item>(LiveItems().Where(i => SpiceItems.KindOf(i).HasValue));

        private static List<Item> NewSpices(HashSet<Item> before, SpiceKind kind) =>
            LiveItems().Where(i => SpiceItems.KindOf(i) == kind && !before.Contains(i)).ToList();

        private static HashSet<Guardian> GuardSnapshot() => new HashSet<Guardian>(Guardian.Spawned.Where(g => g));

        private static List<Guardian> NewGuardians(HashSet<Guardian> before, string spawnName) =>
            Guardian.Spawned.Where(g => g && g.Item && !g.Item.IsDestroying && g.SpawnName == spawnName && !before.Contains(g)).ToList();

        private static bool InItemManager(Item it) => it && ItemManager.Items.Values.Contains(it);

        private static int Spawned(string spawnName) => Guardian.Spawns.TryGetValue(spawnName, out var n) ? n : 0;

        /// <summary>
        /// Mata as guardias ainda vivas com dano real (Server.HitCreature) e mede quanto os corpos levam para sair do
        /// ItemManager. 'items' sao os corpos pegos logo depois de nascer (uma que ja morreu e sumiu sozinha conta como sumida).
        /// </summary>
        private IEnumerator KillGuardians(List<Item> items, string what)
        {
            var p = Player.LocalPlayer;
            float t0 = Time.realtimeSinceStartup;
            foreach (var it in items)
                if (it && it.Creature && !it.Creature.IsDead)
                    Server.Instance.HitCreature(it.Creature, p, it.Creature.Hp + 10, it.transform.position, Vector3.up);
            bool died = false;
            float took = -1f;
            // quadro a quadro: o spec pede o corpo fora em ate 0,5 s
            for (float t = 0f; t < 2.5f; t = Time.realtimeSinceStartup - t0)
            {
                died |= items.All(i => !i || !i.Creature || i.Creature.IsDead);
                if (items.All(i => !InItemManager(i))) { took = t; break; }
                yield return null;
            }
            Ok(items.Count > 0 && died && took >= 0f && took <= 0.6f,
                $"{what}: {items.Count} mortas somem sem corpo e saem do ItemManager em {(took >= 0f ? took.ToString("0.00") : "mais de 2,5")} s (pedido 0,5 s, um quadro de folga)");
        }

        /// <summary>Onde o corpo do jogador fica para golpear o coral: na agua, 1,6 m talude abaixo do cristal.</summary>
        private static Vector3 CoralStand(SpiceNode node)
        {
            var away = Vector3.ProjectOnPlane(node.transform.up, Vector3.up);
            away = away.sqrMagnitude > 1e-3f ? away.normalized : Vector3.forward;
            return node.Aim + away * 1.6f + Vector3.up * 0.2f;
        }

        /// <summary>O coral assenta no chao (nem boiando nem enterrado) e a que profundidade.</summary>
        private static void CoralSeat(SpiceNode node)
        {
            var o = node.transform.position;
            var own = new HashSet<Collider>(node.GetComponentsInChildren<Collider>(true));
            var floor = Physics.RaycastAll(o + Vector3.up * 1.5f, Vector3.down, 4f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                .Where(h => !own.Contains(h.collider)).OrderBy(h => h.distance).Select(h => (RaycastHit?)h).FirstOrDefault();
            float water = WaterManager.GetWaterHeight(o);
            if (!floor.HasValue) { Ok(false, $"coral {node.Id} em {o}: sem chao embaixo"); return; }
            float sink = floor.Value.point.y - o.y; // positivo: a origem esta abaixo do chao
            Log($"  coral {node.Id} em {o}: chao a {water - floor.Value.point.y:0.00} m de fundo ({floor.Value.collider.name}), cristal a {water - node.Aim.y:0.00} m");
            Ok(sink >= -0.1f && sink <= 0.25f, $"coral {node.Id} assenta no chao (origem {sink * 100f:0} cm abaixo dele; modelador pede ~5)");
        }

        // ------------------------------------------------------------------ qa_tempero_coral

        private IEnumerator QaTemperoCoral()
        {
            Log("[qa] temperos: cabecas de coral do Recife");
            yield return GoIsland("recife");
            if (!OnIsland("recife")) yield break;
            yield return EnsureAlive();
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode"); // folego debaixo d'agua e moreia mordendo
            var p = Player.LocalPlayer;
            var made = new List<Item>();
            bool finished = false;
            try
            {
                yield return new WaitForSecondsRealtime(0.3f);
                var corals = SpiceNode.All.Where(n => n.Kind == SpiceKind.Sal).OrderBy(n => n.Id).ToList();
                Ok(corals.Count == SpiceSpots.Coral.Length, $"{SpiceSpots.Coral.Length} cabecas de coral no Recife ({corals.Count})");
                foreach (var n in corals) CoralSeat(n);
                if (corals.Count > 1) yield return Guarded(CoralRealHits(corals[1]), "qa_tempero_coral (Faca e arpao de verdade)");
                if (corals.Count > 0) yield return Guarded(CoralCases(corals[0], made), "qa_tempero_coral");
                finished = true;
            }
            finally
            {
                // vale tambem se o teste cair no meio: nada preso na corda, o que o teste soltou some e o godmode volta
                HarpoonRope.Release();
                foreach (var it in made) if (it && !it.IsDestroying && !it.IsDeinitializing) it.Despawn();
                foreach (var g in Guardian.Spawned.ToList()) if (g && g.Item && !g.Item.IsDestroying) g.Item.Despawn();
                if (!finished && !godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            }
            if (MarkerWorld("player_spawn", new Vector3(0f, 1.5f, 0f), out var land, out _)) p.LocalTeleport(land, 0f, true);
            yield return new WaitForSecondsRealtime(0.5f);
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        private IEnumerator CoralCases(SpiceNode node, List<Item> made)
        {
            var p = Player.LocalPlayer;
            node.DevReset();
            yield return new WaitForSecondsRealtime(0.2f);
            var stand = CoralStand(node);

            // ---- 6 golpes pelo caminho do broadcast: 3 Cristais de Sal e 2 moreias
            var spices0 = SpiceSnapshot();
            var guards0 = GuardSnapshot();
            int morays0 = Spawned("arqmoreia");
            var seq = new List<byte>();
            for (int i = 0; i < SpiceNode.MaxHits; i++)
            {
                p.LocalTeleport(stand, 0f, true); // o corpo boia: volta para perto antes de cada golpe
                yield return new WaitForSecondsRealtime(0.15f);
                SpiceNet.SendHit(node.Id, SpiceNet.ToolGolpe);
                yield return new WaitForSecondsRealtime(SpiceNode.HitEvery + 0.15f);
                seq.Add(node.HitsLeft);
            }
            Ok(string.Join(",", seq) == "5,4,3,2,1,0", $"cada golpe tira 1 do coral ({string.Join(",", seq)})");
            yield return Until(() => NewSpices(spices0, SpiceKind.Sal).Count >= SpiceNode.Yield && NewGuardians(guards0, "arqmoreia").Count >= 2, 3f);
            var sal = NewSpices(spices0, SpiceKind.Sal);
            var morays = NewGuardians(guards0, "arqmoreia").Select(g => g.Item).ToList();
            made.AddRange(sal);
            Ok(sal.Count == SpiceNode.Yield, $"6 golpes no coral dao {SpiceNode.Yield} Cristais de Sal ({sal.Count})");
            Ok(Spawned("arqmoreia") - morays0 == 2 && morays.Count == 2 && morays.All(m => m.Creature && !m.Creature.IsDead),
                $"6 golpes no coral soltam 2 moreias guardias vivas ({Spawned("arqmoreia") - morays0} nasceram, {morays.Count} vivas)");
            Ok(sal.All(s => s.transform.position.y > node.Aim.y - 0.1f), "os Cristais de Sal nascem acima do cristal (fora do coral)");

            // ---- a guardia morta nao entra no inventario nem vai para o save do jogador (guardada, voltava do save como
            // moreia comum vendavel)
            var m0 = morays.FirstOrDefault(m => m && m.Creature && !m.Creature.IsDead);
            if (m0)
            {
                m0.Creature.ServerChangeHp(m0.Creature.Hp + 10); // morta ja, no anfitriao: o Update a apaga em 0,25 s
                bool dead0 = m0.Creature.IsDead;
                try { m0.PutInInventory(); } // sem o patch, o jogo desativaria o corpo aqui e ele nao sumiria mais
                catch (Exception ex) { Log("  PutInInventory na guardia morta: " + ex.Message); }
                bool kept = !m0.IsInInventory && m0.gameObject.activeSelf;
                Item heldG = m0;
                var slotsG = new Dictionary<byte, Item> { { 0, m0 } };
                int stripped = Guardian.StripFromSave(ref heldG, slotsG);
                var savePatch = Harmony.GetPatchInfo(AccessTools.Method(typeof(SaveManager), nameof(SaveManager.SavePlayer)));
                bool patched = savePatch != null && savePatch.Prefixes.Any(px => px.owner == Plugin.Guid);
                Ok(dead0 && kept, $"a guardia morta nao entra no inventario (morta {dead0}, no inventario {m0.IsInInventory}, ativa {m0.gameObject.activeSelf})");
                Ok(patched && stripped == 2 && !heldG && slotsG.Count == 0,
                    $"a guardia na mao ou num slot nao vai para o save do jogador (patch no SavePlayer {patched}; {stripped} de 2 tiradas)");
            }
            else Ok(false, "moreia guardia viva para o teste do inventario");
            bool hidden = node.Crystal && !node.Crystal.activeSelf;
            Ok(!node.Ready && node.HitsLeft == 0 && hidden && Mathf.Abs(node.RespawnAt - (SpiceNode.Now + SpiceNode.CoralRespawn)) < 5f,
                $"coral apagado, sem o cristal, ate agora + {SpiceNode.CoralRespawn:0} s (falta {node.RespawnAt - SpiceNode.Now:0} s; cristal escondido {hidden})");

            // ---- a moreia morta some e nao fica no ItemManager
            yield return KillGuardians(morays, "moreias guardias");

            // ---- 7o golpe no coral apagado: nada
            var spices1 = SpiceSnapshot();
            int morays1 = Spawned("arqmoreia");
            float respawn = node.RespawnAt;
            p.LocalTeleport(stand, 0f, true);
            yield return new WaitForSecondsRealtime(0.15f);
            SpiceNet.SendHit(node.Id, SpiceNet.ToolGolpe);
            yield return new WaitForSecondsRealtime(0.8f);
            Ok(NewSpices(spices1, SpiceKind.Sal).Count == 0 && Spawned("arqmoreia") == morays1 && !node.Ready && node.HitsLeft == 0 &&
               Mathf.Approximately(node.RespawnAt, respawn), "7o golpe no coral apagado nao faz nada");

            // ---- com o tempo avancado, o no volta
            SpiceNode.DevAdvance(SpiceNode.CoralRespawn + 1f);
            yield return Until(() => node.Ready, 2f);
            Ok(node.Ready && node.HitsLeft == SpiceNode.MaxHits && node.Crystal && node.Crystal.activeSelf,
                "com o relogio adiantado 600 s, o coral volta inteiro e com o cristal");
        }

        /// <summary>
        /// (extra) O caminho do clique: Faca do jogo de verdade (Melee.HitTarget do jogador local) e arpao pelo
        /// AnchorHarpoon, a 1,6 m (conta) e a 5,5 m (nao conta). O soco/Faca debaixo d'agua e o risco (a): so loga.
        /// </summary>
        private IEnumerator CoralRealHits(SpiceNode node)
        {
            var p = Player.LocalPlayer;
            node.DevReset();
            var stand = CoralStand(node);
            SpiceNet.Hit? got = null;
            Action<Player, SpiceNet.Hit> onHit = (pl, m) => { if (pl == p && m.Node == node.Id) got = m; };
            SpiceNet.HitReceived += onHit;
            // vale tambem se o teste cair no meio (o Guarded chama o Dispose): sem o inscrito sobrando e sem corda presa
            using var undo = new Undo(() => { SpiceNet.HitReceived -= onHit; HarpoonRope.Release(); });
            yield return Exec("hold knife");
            for (int tries = 0; tries < 3 && !got.HasValue; tries++)
            {
                p.LocalTeleport(stand, 0f, true);
                yield return new WaitForSecondsRealtime(0.4f);
                AimAt(node.Aim);
                yield return new WaitForSecondsRealtime(0.2f);
                PressPrimary();
                yield return Until(() => got.HasValue, 1.5f);
                ReleasePrimary();
                yield return new WaitForSecondsRealtime(0.4f);
            }
            bool melee = got.HasValue && got.Value.Tool == SpiceNet.ToolGolpe;
            Log($"  Faca do jogo no coral a {WaterManager.GetWaterHeight(node.Aim) - node.Aim.y:0.0} m de fundo: {(melee ? "o golpe chegou ao anfitriao" : "nada (risco (a): vale o arpao)")}");

            yield return Exec("hold arqarpao");
            var away = Vector3.ProjectOnPlane(node.transform.up, Vector3.up);
            away = away.sqrMagnitude > 1e-3f ? away.normalized : Vector3.forward;
            var results = new List<(float dist, bool onNode, bool hit)>();
            foreach (float d in new[] { 1.6f, 5.5f })
            {
                got = null;
                HarpoonRope.Release();
                p.LocalTeleport(node.Aim + away * d + Vector3.up * 0.2f, 0f, true);
                yield return new WaitForSecondsRealtime(0.4f);
                AimAt(node.Aim);
                yield return new WaitForSecondsRealtime(0.2f);
                var cam = p.Camera.CamTransform;
                bool ray = Physics.Raycast(cam.position, cam.forward, out var h, 12f, GameInfo.ProjectileHitLayer, QueryTriggerInteraction.Ignore);
                bool onNode = ray && h.collider.GetComponentInParent<SpiceNode>() == node;
                if (onNode) AccessTools.Method(typeof(WeaponPowers), "AnchorHarpoon").Invoke(null, new object[] { h });
                yield return Until(() => got.HasValue, 1.2f);
                results.Add((ray ? h.distance : -1f, onNode, got.HasValue && got.Value.Tool == SpiceNet.ToolArpao));
            }
            HarpoonRope.Release();
            SpiceNet.HitReceived -= onHit;
            var near = results[0];
            var far = results[1];
            Ok(near.onNode && near.hit, $"arpao no coral a {near.dist:0.0} m (ate {SpiceNode.HarpoonReach:0} m) conta como golpe (mira no coral {near.onNode})");
            Ok(far.onNode && !far.hit, $"arpao no coral a {far.dist:0.0} m nao conta (mira no coral {far.onNode})");
            Ok(melee || near.hit, "o coral aceita o golpe corpo a corpo ou o arpao de perto (decisao para o risco (a))");
            node.DevReset();
        }

        // ------------------------------------------------------------------ qa_tempero_faro

        /// <summary>Chao seco e plano perto de 'at' (ou o proprio ponto).</summary>
        private static Vector3 DryGround(Vector3 at) => PenguinFlock.Ground(at) ?? at;

        /// <summary>
        /// Espera 'cond' com o dono acompanhando o pinguim (2,5 m ao lado dele, fora do caminho), como quem segue o faro.
        /// </summary>
        private IEnumerator Follow(PenguinLife life, PenguinSniff sniff, Func<bool> cond, float timeout)
        {
            var p = Player.LocalPlayer;
            for (float t = 0f; t < timeout && !cond(); t += 0.4f)
            {
                if (life && p && !p.Dying.IsDead)
                {
                    var pos = life.transform.position;
                    var way = sniff && sniff.Target.HasValue ? sniff.Target.Value - pos : p.Transform.position - pos;
                    way.y = 0f;
                    var side = way.sqrMagnitude > 1e-3f ? Vector3.Cross(Vector3.up, way.normalized) : Vector3.right;
                    var stand = DryGround(pos + side * 2.5f) + Vector3.up * 0.3f;
                    if (Flat(p.Transform.position - pos) > 4f) p.LocalTeleport(stand, 0f, true);
                }
                yield return new WaitForSecondsRealtime(0.4f);
            }
        }

        private IEnumerator QaTemperoFaro(float speed)
        {
            speed = Mathf.Clamp(speed, 1f, 100f);
            Log($"[qa] temperos: faro do pinguim na Geleira (relogio das coletas x{speed:0.#})");
            yield return GoIsland("geleira");
            if (!OnIsland("geleira")) yield break;
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            bool godWas = PlayerManager.InGodMode;
            if (godWas) DazedCommands.IsServerCommand("/godmode"); // o caso do dono morto precisa de dano
            var made = new List<Item>();
            float speed0 = SpiceNode.DevSpeed;
            bool finished = false;
            try
            {
                if (p.Holding.HeldItem) { p.Holding.HeldItem.Despawn(); yield return new WaitForSecondsRealtime(0.3f); }
                Ok(Penguins.Prefab, "prefab do pinguim registrado");
                if (!Penguins.Prefab) yield break;
                var flock = PenguinFlock.All.FirstOrDefault();
                var origin = DryGround(flock ? flock.Anchor : p.Transform.position);
                p.LocalTeleport(origin + Vector3.up * 0.3f, 0f, true);
                yield return new WaitForSecondsRealtime(0.5f);
                var item = Object.Instantiate(Penguins.Prefab, DryGround(origin + Vector3.right * 1.5f) + Vector3.up * Penguins.Center, Quaternion.identity);
                item.Creature.ServerKillOnSpawn();
                ExplosionManager.Instance.Spawn(item.gameObject);
                made.Add(item);
                yield return new WaitForSecondsRealtime(0.7f);
                var life = item.GetComponent<PenguinLife>();
                var pet = PenguinTaming.Pet(life);
                pet.Tamed = true;
                pet.Owner = p.SteamID;
                pet.PetName = "Faro QA";
                SpiceNode.DevSpeed = speed;
                float bornReal = Time.realtimeSinceStartup;
                yield return Until(() => item.GetComponent<PenguinSniff>(), 3f);
                var sniff = item.GetComponent<PenguinSniff>();
                Ok(sniff, "o pinguim domesticado ganha o faro no anfitriao");
                if (sniff) yield return Guarded(FaroCases(life, sniff, speed, bornReal, made), "qa_tempero_faro");
                finished = true;
            }
            finally
            {
                // vale tambem se o teste cair no meio: o relogio das coletas volta ao normal (senao, ate reiniciar o jogo, o
                // coral voltava em 30 s e o pinguim farejava a cada 15 s), os montes vencem e o pinguim de teste some
                SpiceNode.DevSpeed = speed0;
                foreach (var n in SpiceNode.All.Where(n => n.Kind == SpiceKind.Glacial)) n.DevExpire();
                foreach (var it in made) if (it && !it.IsDestroying && !it.IsDeinitializing) it.Despawn();
                if (!finished && godWas && !PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            }
            yield return EnsureAlive();
            if (godWas && !PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        private IEnumerator FaroCases(PenguinLife life, PenguinSniff sniff, float speed, float bornReal, List<Item> made)
        {
            var p = Player.LocalPlayer;
            var item = life.Item;
            int errs = 0;
            Application.LogCallback onLog = (msg, st, type) => { if (type == LogType.Exception || type == LogType.Error) errs++; };
            Application.logMessageReceived += onLog;
            var notes = new List<SpiceNet.Notice>();
            Action<SpiceNet.Notice> onNote = n => notes.Add(n);
            SpiceNet.Noticed += onNote;
            // sai do log e dos avisos no fim, tambem nas saidas antecipadas e se o teste cair no meio (Guarded)
            using var undo = new Undo(() => { Application.logMessageReceived -= onLog; SpiceNet.Noticed -= onNote; });

            // ---- 1. no intervalo, o pinguim vai ao ponto, cisca e o monte nasce
            float interval = PenguinSniff.Interval / speed;
            yield return Follow(life, sniff, () => sniff.Target.HasValue, interval + 5f);
            float began = Time.realtimeSinceStartup - bornReal;
            Ok(sniff.Target.HasValue && began >= interval - 1f && began <= interval + 2.5f,
                $"o faro comeca no intervalo ({began:0.0} s; {PenguinSniff.Interval:0} s no relogio x{speed:0.#} = {interval:0.0} s; ultimo motivo '{sniff.LastReason}')");
            if (!sniff.Target.HasValue) yield break;
            var target = sniff.Target.Value;
            float from = Flat(target - item.transform.position);
            Ok(from <= PenguinSniff.Radius + 0.5f && target.y > WaterManager.GetWaterHeight(target) + 0.2f,
                $"ponto do faro a {from:0.0} m (ate {PenguinSniff.Radius:0}), em chao {target.y - WaterManager.GetWaterHeight(target):0.0} m acima da agua");
            bool sawPeck = false;
            float peckAt = -1f, bornAt = -1f, penguinGap = -1f;
            int mounds0 = sniff.Mounds;
            yield return Follow(life, sniff, () =>
            {
                if (sniff.Pecking && peckAt < 0f) { sawPeck = true; peckAt = Time.realtimeSinceStartup; penguinGap = Flat(item.transform.position - target); }
                return sniff.Mounds > mounds0;
            }, PenguinSniff.GiveUp + 5f);
            bornAt = Time.realtimeSinceStartup;
            var mound = SpiceNode.Find(sniff.LastMound);
            Ok(mound && sniff.Mounds > mounds0 && Flat(mound.transform.position - target) < 0.05f && sawPeck && penguinGap >= 0f && penguinGap <= PenguinSniff.StopAt + 0.6f,
                $"o pinguim vai ao ponto (parou a {penguinGap:0.00} m), cisca e o monte nasce ali (monte {sniff.LastMound}; motivo '{sniff.LastReason}')");
            Ok(sawPeck && Mathf.Abs(bornAt - peckAt - PenguinSniff.PeckTime) <= 0.5f, $"ciscou {bornAt - peckAt:0.00} s (pedido {PenguinSniff.PeckTime:0.0} s)");
            if (!mound) yield break;
            int moundId = mound.Id;
            Vector3 MoundStand(SpiceNode m) => DryGround(m.Aim + m.transform.right * 1.8f) + Vector3.up * 0.3f;

            // ---- 2. 6 golpes com a Faca (sem picareta): nada, so o aviso
            yield return Exec("hold knife");
            var before = SpiceSnapshot();
            notes.Clear();
            p.LocalTeleport(MoundStand(mound), 0f, true);
            yield return new WaitForSecondsRealtime(0.4f);
            for (int i = 0; i < SpiceNode.MaxHits; i++)
            {
                SpiceNet.SendHit(moundId, SpiceNet.ToolGolpe);
                yield return new WaitForSecondsRealtime(SpiceNode.HitEvery + 0.15f);
            }
            // a ferramenta que o cliente diz nao basta: "picareta" com a Faca na mao tambem nao vale
            SpiceNet.SendHit(moundId, SpiceNet.ToolPicareta);
            yield return new WaitForSecondsRealtime(0.5f);
            bool told = notes.Any(n => n.Error && n.Text == ModText.Pick("O gelo é duro demais.", "The ice is too hard."));
            Ok(mound && mound.Ready && mound.HitsLeft == SpiceNode.MaxHits && NewSpices(before, SpiceKind.Glacial).Count == 0 && told,
                $"6 golpes de Faca sem picareta nao rendem nada (golpes que faltam {(mound ? mound.HitsLeft : -1)}, aviso '{(told ? "O gelo é duro demais." : "nenhum")}')");

            // ---- 3. 6 golpes de picareta: 3 Cristais Glaciais e o monte sai
            yield return Exec("hold arqpicareta");
            Ok(ModWeapons.IsPickaxe(p.Holding.HeldItem), "segurando a Picareta de Gelo");
            p.LocalTeleport(MoundStand(mound), 0f, true);
            yield return new WaitForSecondsRealtime(0.4f);
            var seq = new List<int>();
            for (int i = 0; i < SpiceNode.MaxHits; i++)
            {
                SpiceNet.SendHit(moundId, SpiceNet.ToolPicareta);
                yield return new WaitForSecondsRealtime(SpiceNode.HitEvery + 0.15f);
                seq.Add(SpiceNode.Find(moundId) ? SpiceNode.Find(moundId).HitsLeft : 0);
            }
            yield return Until(() => NewSpices(before, SpiceKind.Glacial).Count >= SpiceNode.Yield, 3f);
            var glacial = NewSpices(before, SpiceKind.Glacial);
            made.AddRange(glacial);
            Ok(glacial.Count == SpiceNode.Yield && !SpiceNode.Find(moundId) && string.Join(",", seq) == "5,4,3,2,1,0",
                $"6 golpes de picareta rendem {SpiceNode.Yield} Cristais Glaciais e o monte sai ({glacial.Count}; golpes {string.Join(",", seq)})");

            // ---- 4. outro faro: o golpe de picareta de verdade conta e o monte some sozinho em 120 s
            sniff.Next = SpiceNode.Now;
            int mounds1 = sniff.Mounds;
            yield return Follow(life, sniff, () => sniff.Mounds > mounds1, PenguinSniff.GiveUp + 10f);
            var m2 = SpiceNode.Find(sniff.LastMound);
            Ok(m2 && sniff.Mounds > mounds1, $"segundo faro, segundo monte (motivo '{sniff.LastReason}')");
            if (m2)
            {
                int id2 = m2.Id;
                float born2 = SpiceNode.Now;
                p.LocalTeleport(MoundStand(m2), 0f, true);
                yield return new WaitForSecondsRealtime(0.5f);
                AimAt(m2.Aim);
                yield return new WaitForSecondsRealtime(0.2f);
                PressPrimary();
                yield return Until(() => !m2 || m2.HitsLeft < SpiceNode.MaxHits, 1.5f);
                ReleasePrimary();
                Ok(m2 && m2.HitsLeft == SpiceNode.MaxHits - 1, $"golpe de picareta de verdade (Melee.HitTarget) conta no monte (faltam {(m2 ? m2.HitsLeft : -1)})");
                var before2 = SpiceSnapshot();
                float lived = -1f;
                for (float t = 0f; t < SpiceNode.MoundLife / speed + 4f; t += 0.05f)
                {
                    if (!SpiceNode.Find(id2)) { lived = SpiceNode.Now - born2; break; }
                    yield return new WaitForSecondsRealtime(0.05f);
                }
                Ok(lived >= 0f && Mathf.Abs(lived - SpiceNode.MoundLife) <= 1f + 0.1f * speed && NewSpices(before2, SpiceKind.Glacial).Count == 0,
                    $"o monte some sozinho em {SpiceNode.MoundLife:0} s sem render nada ({(lived >= 0f ? lived.ToString("0.0") : "nao sumiu")} s no relogio)");
            }

            // ---- 5. dono a 20 m: nao fareja
            var away = DryGround(item.transform.position + Vector3.forward * 20f);
            if (Flat(away - item.transform.position) < 19f) away = DryGround(item.transform.position - Vector3.forward * 20f);
            p.LocalTeleport(away + Vector3.up * 0.3f, 0f, true);
            yield return new WaitForSecondsRealtime(0.15f);
            float gap = Flat(p.Transform.position - item.transform.position);
            string why = sniff.TryBegin();
            sniff.Next = SpiceNode.Now;
            yield return new WaitForSecondsRealtime(0.1f);
            Ok(gap > PenguinSniff.OwnerRange && why == "dono longe" && !sniff.Target.HasValue,
                $"com o dono a {gap:0.0} m nao fareja ({why ?? "farejou"})");

            // ---- 6. matar o dono no meio do faro: cancela sem excecao
            yield return FaroStart(life, sniff);
            bool going = sniff.Target.HasValue;
            errs = 0;
            p.Vitals.TakeDamage(1000, default, default, true);
            yield return Until(() => p.Dying.IsDead, 3f);
            yield return new WaitForSecondsRealtime(0.4f);
            Ok(going && p.Dying.IsDead && !sniff.Target.HasValue && sniff.LastReason == "dono morreu" && errs == 0,
                $"matar o dono no meio do faro cancela sem excecao (faro em curso {going}, morto {p.Dying.IsDead}, motivo '{sniff.LastReason}', {errs} erros)");
            yield return EnsureAlive();

            // ---- 7. segurar o pinguim no meio do faro: cancela sem excecao
            if (p.Holding.HeldItem) { p.Holding.HeldItem.Despawn(); yield return new WaitForSecondsRealtime(0.3f); }
            yield return FaroStart(life, sniff);
            going = sniff.Target.HasValue;
            errs = 0;
            item.PickUp(p, true, true);
            yield return Until(() => life.IsHeld, 2f);
            yield return new WaitForSecondsRealtime(0.3f);
            Ok(going && life.IsHeld && !sniff.Target.HasValue && sniff.LastReason == "pinguim seguro na mao" && errs == 0,
                $"segurar o pinguim no meio do faro cancela sem excecao (faro em curso {going}, na mao {life.IsHeld}, motivo '{sniff.LastReason}', {errs} erros)");
            if (item && item.Holder) item.Drop(true);
            yield return new WaitForSecondsRealtime(0.3f);
        }

        /// <summary>Dono ao lado do pinguim e o faro ja: espera o ponto ser escolhido.</summary>
        private IEnumerator FaroStart(PenguinLife life, PenguinSniff sniff)
        {
            var p = Player.LocalPlayer;
            p.LocalTeleport(DryGround(life.transform.position + Vector3.right * 2f) + Vector3.up * 0.3f, 0f, true);
            yield return new WaitForSecondsRealtime(1f);
            sniff.Next = SpiceNode.Now;
            yield return Until(() => sniff.Target.HasValue, 3f);
            if (!sniff.Target.HasValue) Log($"  o faro nao comecou: {sniff.LastReason}");
        }

        // ------------------------------------------------------------------ qa_tempero_pimenta

        private IEnumerator QaTemperoPimenta()
        {
            Log("[qa] temperos: pimenteira do Cemiterio");
            yield return GoIsland("cemiterio");
            if (!OnIsland("cemiterio")) yield break;
            yield return EnsureAlive();
            bool godWas = PlayerManager.InGodMode;
            if (!godWas) DazedCommands.IsServerCommand("/godmode"); // cai do mastro e as piranhas mordem
            var p = Player.LocalPlayer;
            var made = new List<Item>();
            bool finished = false;
            try
            {
                yield return new WaitForSecondsRealtime(0.3f);
                var node = SpiceNode.All.FirstOrDefault(n => n.Kind == SpiceKind.Pimenta);
                Ok(node, "pimenteira montada no Cemiterio");
                if (node) yield return Guarded(PimentaCases(node, made), "qa_tempero_pimenta");
                finished = true;
            }
            finally
            {
                // vale tambem se o teste cair no meio: a nevoa volta ao relogio de rede (forcada, ficava ate reiniciar o
                // jogo), o que o teste soltou some e o godmode volta
                GreenFog.DevForce(null);
                foreach (var it in made) if (it && !it.IsDestroying && !it.IsDeinitializing) it.Despawn();
                foreach (var g in Guardian.Spawned.ToList()) if (g && g.Item && !g.Item.IsDestroying) g.Item.Despawn();
                if (!finished && !godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
            }
            if (MarkerWorld("player_spawn", new Vector3(0f, 1.5f, 0f), out var land, out _)) p.LocalTeleport(land, 0f, true);
            yield return new WaitForSecondsRealtime(0.5f);
            if (!godWas && PlayerManager.InGodMode) DazedCommands.IsServerCommand("/godmode");
        }

        private IEnumerator PimentaCases(SpiceNode node, List<Item> made)
        {
            var p = Player.LocalPlayer;
            var notes = new List<SpiceNet.Notice>();
            Action<SpiceNet.Notice> onNote = n => notes.Add(n);
            SpiceNet.Noticed += onNote;
            using var undo = new Undo(() => SpiceNet.Noticed -= onNote);
            bool Told((string pt, string en) msg) => notes.Any(n => n.Error && n.Text == ModText.Pick(msg.pt, msg.en));
            // no topo do mastro do Santa Bruma (o mesmo mastro do qa_tempero_riscos (b))
            if (FindMast(out var mast, out var tip))
            {
                bool onTop = Physics.Raycast(node.transform.position + Vector3.up * 0.3f, Vector3.down, out var mh, 1f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)
                             && mh.collider == mast;
                Log($"  pimenteira em {node.transform.position}; ponta do mastro em {tip}; agua das piranhas em {node.WaterBelow()}");
                Ok(onTop && Vector3.Distance(node.transform.position, tip) < 0.8f,
                    $"pimenteira no topo do mastro (raio para baixo bate no '{(onTop ? mh.collider.name : "-")}', {Vector3.Distance(node.transform.position, tip):0.00} m da ponta)");
            }
            else Ok(false, "achou o mastro do Santa Bruma");

            // ---- fora da nevoa: nao aparece, e a colheita nao vale
            GreenFog.DevForce(false);
            node.DevReset();
            yield return new WaitForSecondsRealtime(2f);
            bool anyShown = Enumerable.Range(0, 3).Any(node.PepperShown);
            Ok(!GreenFog.Active && !node.BushShown && !anyShown, $"fora da nevoa verde a pimenteira nao aparece (moita {node.BushShown}, pimentas {anyShown})");
            var before0 = SpiceSnapshot();
            var pep0 = node.Pepper(0);
            if (pep0) p.LocalTeleport(pep0.position + Vector3.right * 1.2f, 0f, true);
            notes.Clear();
            SpiceNet.SendPick(node.Id, 0);
            yield return new WaitForSecondsRealtime(0.6f);
            Ok(node.Mask == SpiceNode.PeppersFull && NewSpices(before0, SpiceKind.Pimenta).Count == 0 && Told(SpiceNode.MsgFogGone),
                $"colheita fora da nevoa nao vale e avisa que a nevoa passou ({(notes.Count > 0 ? notes[0].Text : "nenhum aviso")})");

            // ---- com a nevoa forcada: a moita aparece com 3 pimentas
            GreenFog.DevForce(true);
            yield return new WaitForSecondsRealtime(2.2f);
            bool allShown = Enumerable.Range(0, 3).All(node.PepperShown);
            Ok(GreenFog.Active && node.BushShown && allShown && node.Mask == SpiceNode.PeppersFull,
                $"com a nevoa forcada a pimenteira aparece com 3 pimentas (moita {node.BushShown}, pimentas {allShown}, mascara {node.Mask})");
            var pick0 = node.PepperPick(0);
            var col0 = pick0 ? pick0.GetComponent<BoxCollider>() : null;
            Ok(pick0 && col0 && Interactable.Get(col0) == pick0 && pick0.gameObject.layer == LayerMask.NameToLayer("Interactable"),
                "a pimenta entra no fluxo de interacao do jogo (Interactable registrado, camada Interactable)");

            // ---- E nas 3 pimentas: 3 Pimentas e 6 piranhas
            var spices = SpiceSnapshot();
            var guards = GuardSnapshot();
            int piranhas0 = Spawned("piranha");
            var bodies = new List<Item>();
            var perPick = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var pep = node.Pepper(i);
                if (!pep) continue;
                byte bit = (byte)(1 << i);
                var side = Vector3.ProjectOnPlane(pep.position - node.transform.position, Vector3.up);
                side = side.sqrMagnitude > 1e-3f ? side.normalized : Vector3.right;
                p.LocalTeleport(pep.position + side * 1.2f, 0f, true); // ainda no ar, como quem chega pela corda
                if (i == 0)
                {
                    AimAt(pep.position);
                    pick0.Interact(p); // o E (o mesmo que o PlayerHolding chama)
                }
                else SpiceNet.SendPick(node.Id, (byte)i);
                yield return Until(() => (node.Mask & bit) == 0, 1.5f);
                // as piranhas nascem no mesmo quadro da colheita: pega os corpos agora (uma pode morrer e sumir na praia)
                foreach (var g in NewGuardians(guards, "piranha")) if (!bodies.Contains(g.Item)) bodies.Add(g.Item);
                perPick.Add($"{i}:{NewSpices(spices, SpiceKind.Pimenta).Count}/{Spawned("piranha") - piranhas0}");
                yield return new WaitForSecondsRealtime(0.3f);
            }
            yield return Until(() => NewSpices(spices, SpiceKind.Pimenta).Count >= 3, 2f);
            var peppers = NewSpices(spices, SpiceKind.Pimenta);
            made.AddRange(peppers);
            int piranhas = Spawned("piranha") - piranhas0;
            Ok(peppers.Count == 3 && node.Mask == 0, $"E nas 3 pimentas da 3 Pimentas Amaldicoadas ({peppers.Count}; pimentas/piranhas a cada E {string.Join(" ", perPick)})");
            Ok(piranhas == 6 && bodies.Count == 6, $"cada pimenta solta 2 piranhas guardias: 6 ({piranhas} nasceram, {bodies.Count} corpos)");
            yield return KillGuardians(bodies, "piranhas guardias");

            // ---- 4a tentativa: nada
            var spices1 = SpiceSnapshot();
            int piranhas1 = Spawned("piranha");
            if (pep0) p.LocalTeleport(pep0.position + Vector3.right * 1.2f, 0f, true);
            notes.Clear();
            SpiceNet.SendPick(node.Id, 0);
            if (pick0) pick0.Interact(p);
            yield return new WaitForSecondsRealtime(0.8f);
            Ok(NewSpices(spices1, SpiceKind.Pimenta).Count == 0 && Spawned("piranha") == piranhas1 && node.Mask == 0 && Told(SpiceNode.MsgPicked),
                $"a 4a tentativa nao faz nada e avisa que a pimenta ja foi colhida ({(notes.Count > 0 ? notes[0].Text : "nenhum aviso")})");

            // ---- a proxima nevoa repoe as 3
            GreenFog.DevForce(false);
            yield return new WaitForSecondsRealtime(0.3f);
            GreenFog.DevForce(true);
            yield return Until(() => node.Mask == SpiceNode.PeppersFull, 2f);
            Ok(node.Mask == SpiceNode.PeppersFull, "a proxima nevoa verde repoe as 3 pimentas");
        }
    }
}
