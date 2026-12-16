using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// Testes da 1.1.6 (apostas), numa partida solo:
    ///   qa_pausa            botões "Transferir dinheiro" e "Arena" na pausa abrem os menus certos (prints)
    ///   qa_jackpot          máquina perto da roleta; força nada/par/trinca/jackpot com peixes na bandeja e confere
    ///                       o que aconteceu com os peixes, o pote e o bolso (prints)
    ///   qa_arena            monta a arena (cobra a entrada), confere o ringue, recusa começar sozinho e desmonta
    ///                       (devolve a entrada) (prints de cima)
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Apostas(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_pausa": return QaPausa();
                case "qa_jackpot": return QaJackpot(a.Length > 1 ? a[1] : "todos");
                case "qa_arena": return QaArena();
                case "dominio": return DomainQA(a[1]);
                case "qa_mare": return QaMare(false);
                case "qa_mare_cancela": return QaMare(true);
                case "qa_mare_barco": return QaMareBoat();
                case "qa_mare_sai": return QaMareLeave();
                case "qa_mare_longe": return QaMareFar();
                case "qa_mare_quebra": return QaMareBroken();
                default: return null;
            }
        }

        /// <summary>O save de teste às vezes abre com o jogador morto ou com fome: renasce, enche a vida e a barriga.</summary>
        private IEnumerator EnsureAlive()
        {
            var p = Player.LocalPlayer;
            if (!p) yield break;
            if (p.Dying.IsDead)
            {
                Log("  jogador estava morto: renascendo");
                Server.Instance.RespawnPlayer(p, p.Transform.position, p.Transform.rotation);
                for (float t = 0; t < 8f && p.Dying.IsDead; t += .25f) yield return new WaitForSecondsRealtime(.25f);
            }
            p.Vitals.RestoreFullness(100);
            p.Vitals.Heal(100);
            yield return new WaitForSecondsRealtime(.5f);
            Log($"  jogador vivo={!p.Dying.IsDead} vida={p.Vitals.Health}");
        }

        private static string Texts(Transform root) =>
            string.Join(" | ", root.GetComponentsInChildren<TMP_Text>(true).Where(t => t.gameObject.activeInHierarchy).Select(t => t.text.Replace("\n", " / ")));

        private IEnumerator QaPausa()
        {
            PauseManager.TogglePause(true);
            yield return new WaitForSecondsRealtime(.5f);
            var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(b => b.gameObject.activeInHierarchy).ToList();
            Button Find(string label) => buttons.FirstOrDefault(b => b.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text == label));
            var transfer = Find(ModText.Pick("Transferir dinheiro", "Send money"));
            var arena = Find("Arena");
            Ok(transfer, "pausa tem o botão Transferir dinheiro");
            Ok(arena, "pausa tem o botão Arena");
            foreach (var b in buttons)
            {
                var r = (RectTransform)b.transform;
                Log($"  botão '{Texts(b.transform)}' em {r.position} tamanho {r.rect.size}");
            }
            yield return Shot("pausa_botoes");
            if (transfer)
            {
                transfer.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.6f);
                Ok(StallMenu.IsOpen && StallMenu.Service == MoneyMenu.TransferService && !PauseManager.IsPaused,
                    "Transferir fecha a pausa e abre o menu de transferência");
                Log($"  texto: {StallMenu.BodyText.Replace("\n", " / ")}");
                Log($"  botões: {string.Join(" | ", StallMenu.Buttons.Select(b => b.GetComponentInChildren<TMP_Text>().text))}");
                yield return Shot("transferir_menu");
                PressEscape();
                yield return new WaitForSecondsRealtime(.4f);
                Ok(!StallMenu.IsOpen && !PauseManager.IsPaused, "Esc fecha o menu de transferência");
            }
            if (arena)
            {
                PauseManager.TogglePause(true);
                yield return new WaitForSecondsRealtime(.4f);
                arena.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.6f);
                Ok(StallMenu.IsOpen && StallMenu.Service == Arena.ArenaService, "Arena abre o menu da arena");
                Log($"  texto: {StallMenu.BodyText.Replace("\n", " / ")}");
                Log($"  botões: {string.Join(" | ", StallMenu.Buttons.Select(b => b.GetComponentInChildren<TMP_Text>().text))}");
                // +1.000 duas vezes: a entrada sobe de 1.000 para 3.000
                var plus = StallMenu.Buttons.FirstOrDefault(b => b.GetComponentInChildren<TMP_Text>().text == "+1.000");
                if (plus) { plus.onClick.Invoke(); plus.onClick.Invoke(); }
                yield return new WaitForSecondsRealtime(.3f);
                Ok(StallMenu.BodyText.Contains("3,000") || StallMenu.BodyText.Contains("3.000"), "botões de valor mudam a entrada na hora");
                yield return Shot("arena_menu");
                StallMenu.Close();
            }
        }

        private static List<Item> DropFish(Jackpot machine, int count)
        {
            var list = new List<Item>();
            var def = ModIslands.CurDef;
            int index = def != null ? def.Id - ModIslands.FirstId : 0;
            for (int i = 0; i < count; i++)
            {
                var fish = ModContent.Creatures.FirstOrDefault(c => c.Id == 200 + index * 10 + (i % 3));
                if (fish?.Prefab == null) continue;
                var at = machine.Tray.position + machine.transform.right * (-.5f + i * .5f) + Vector3.up * .7f;
                var c = Object.Instantiate(fish.Prefab, at, machine.transform.rotation * Quaternion.Euler(0, 90, 0));
                c.ServerKillOnSpawn();
                ExplosionManager.Instance.Spawn(c.gameObject);
                var item = c.GetComponent<Item>();
                if (item) list.Add(item);
            }
            return list;
        }

        private IEnumerator QaJackpot(string which)
        {
            var machine = Jackpot.Current;
            Ok(machine, "máquina de jackpot nesta ilha");
            if (!machine) yield break;
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            Log($"  máquina em {machine.transform.position} frente {machine.transform.forward} pote ${Jackpot.Pot}");
            foreach (var old in machine.Bet.ToList()) if (old) old.DestroyItem(0); // sobras de testes antigos salvas no save
            yield return new WaitForSecondsRealtime(1f);

            // na frente da máquina, olhando para ela
            var stand = machine.Front.position + machine.transform.forward * 1.1f;
            if (Physics.Raycast(stand + Vector3.up * 2f, Vector3.down, out var gh, 5f, GameInfo.LevelLayer, QueryTriggerInteraction.Ignore)) stand = gh.point;
            var face = -machine.transform.forward;
            Log($"  ponto na frente {stand} (chão achado: {gh.collider?.name ?? "-"})");
            p.LocalTeleport(stand + Vector3.up * 1.05f, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, true);
            yield return new WaitForSecondsRealtime(1.2f);
            Log($"  jogador agora em {p.Transform.position}, {Vector3.Distance(p.Transform.position, machine.Front.position):0.0} m da alavanca");
            yield return FreeCam(machine.transform.position + machine.transform.forward * 3.6f + machine.transform.right * -.9f + Vector3.up * 1.9f,
                Quaternion.LookRotation(machine.transform.position + Vector3.up * 1.1f + machine.transform.right * -.8f -
                    (machine.transform.position + machine.transform.forward * 3.6f + machine.transform.right * -.9f + Vector3.up * 1.9f)), "jackpot_frente", 55f);

            var kinds = which == "todos"
                ? new[] { Jackpot.Kind.Nothing, Jackpot.Kind.Pair, Jackpot.Kind.Triple, Jackpot.Kind.Jackpot }
                : new[] { (Jackpot.Kind)System.Enum.Parse(typeof(Jackpot.Kind), which, true) };
            foreach (var kind in kinds)
            {
                Log($"[qa] jackpot forçado: {kind}");
                var fish = DropFish(machine, 3);
                for (float t = 0; t < 6f && machine.SeenBet <= 0; t += .25f) yield return new WaitForSecondsRealtime(.25f);
                yield return new WaitForSecondsRealtime(1.5f); // o peso sorteado do peixe chega um pouco depois
                yield return new WaitForSecondsRealtime(1f);
                int worth = fish.Where(f => f).Sum(f => f.TotalWorth);
                Log($"  {fish.Count} peixes na bandeja, valem ${worth}; máquina mostra aposta ${machine.SeenBet}");
                Ok(machine.SeenBet > 0 && machine.SeenBet == worth, $"{kind}: letreiro mostra a aposta dos peixes da bandeja");
                long pot0 = Jackpot.Pot;
                int money0 = MoneyManager.Money;
                Jackpot.ForceNext = kind;
                machine.DevPull();
                yield return new WaitForSecondsRealtime(1.1f);
                Ok(machine.Animating, $"{kind}: rolos girando");
                if (kind == Jackpot.Kind.Nothing || kind == Jackpot.Kind.Jackpot)
                    yield return FreeCam(machine.transform.position + machine.transform.forward * 1.5f + Vector3.up * 1.35f,
                        Quaternion.LookRotation(-machine.transform.forward), "jackpot_girando_" + kind.ToString().ToLowerInvariant(), 50f);
                for (float t = 0; t < 6f && (machine.Animating || machine.Spinning); t += .25f) yield return new WaitForSecondsRealtime(.25f);
                yield return new WaitForSecondsRealtime(.6f);
                var faces = machine.Faces3;
                Log($"  símbolos {faces[0]},{faces[1]},{faces[2]}; pote ${pot0} -> ${Jackpot.Pot}; bolso ${money0} -> ${MoneyManager.Money}");
                yield return FreeCam(machine.transform.position + machine.transform.forward * 1.5f + Vector3.up * 1.35f,
                    Quaternion.LookRotation(-machine.transform.forward), "jackpot_" + kind.ToString().ToLowerInvariant(), 50f);
                var alive = fish.Where(f => f && !f.IsDestroying).ToList();
                switch (kind)
                {
                    case Jackpot.Kind.Nothing:
                        Ok(alive.Count == 0, "nada: os peixes somem");
                        Ok(Jackpot.Pot == pot0 + (long)(worth * .2f), $"nada: 20% do valor entra no pote (+${Jackpot.Pot - pot0})");
                        Ok(faces.Distinct().Count() == 3, "nada: três símbolos diferentes");
                        break;
                    case Jackpot.Kind.Pair:
                    case Jackpot.Kind.Triple:
                    {
                        float mult = kind == Jackpot.Kind.Pair ? 1.5f : 5f;
                        int now = alive.Sum(f => f.TotalWorth);
                        Ok(alive.Count == fish.Count, $"{kind}: peixes continuam");
                        Ok(Mathf.Abs(now - worth * mult) <= fish.Count * 2, $"{kind}: valor ×{mult} (${worth} -> ${now})");
                        Ok(alive.All(f => f.IsInteractable), $"{kind}: peixes voltam a ser pegáveis");
                        Ok(faces.Distinct().Count() == (kind == Jackpot.Kind.Pair ? 2 : 1), $"{kind}: símbolos combinam");
                        break;
                    }
                    case Jackpot.Kind.Jackpot:
                        Ok(MoneyManager.Money == money0 + (int)pot0, $"jackpot: o pote (${pot0}) foi para o bolso");
                        Ok(Jackpot.Pot == 2000, "jackpot: pote volta para $2.000");
                        Ok(faces.All(f => f == 5), "jackpot: três dobrões");
                        Ok(Jackpot.SeenPot == 2000, "jackpot: letreiro mostra o pote novo");
                        break;
                }
                foreach (var f in alive) f.DestroyItem(0);
                yield return new WaitForSecondsRealtime(1f);
            }
            // sem peixe na bandeja: a máquina recusa
            foreach (var old in machine.Bet.ToList()) if (old) old.DestroyItem(0);
            yield return new WaitForSecondsRealtime(1.2f);
            Jackpot.ForceNext = null;
            machine.DevPull();
            yield return new WaitForSecondsRealtime(1f);
            Ok(!machine.Animating, "sem peixe na bandeja a alavanca não gira");
        }

        private IEnumerator DomainQA(string action)
        {
            if(action=="quit") { Application.Quit(); yield break; }
            if(action=="Preview") yield return EnsureAlive();
            if(action=="status") { Log($"[dominio] {Arena.Seen.Phase} pos={Player.LocalPlayer.Transform.position} saldo={MoneyManager.Money}"); yield break; }
            Arena.DevRequest(action);
        }

        /// <summary>
        /// Maré Invertida dinâmica: prévia solo. A invocação acontece com o jogador ainda na ilha, a frente o engole
        /// mantendo o olhar, e a ruptura o devolve à origem. Com cancela, desfaz o domínio no meio da sombra.
        /// </summary>
        private IEnumerator QaMare(bool cancelEarly)
        {
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            if (Arena.Seen.Phase != Arena.Phase.None)
            {
                Arena.DevRequest("cancel");
                for (float t = 0; t < 6f && Arena.Seen.Phase != Arena.Phase.None; t += .2f) yield return new WaitForSecondsRealtime(.2f);
            }
            yield return new WaitForSecondsRealtime(2.5f);
            // começa sempre do mesmo chão plano da Recife (o jogo às vezes abre o jogador noutro lugar)
            var root = ModIslands.CurBuild?.Root;
            var start = root ? root.position + new Vector3(0, 2.2f, -24.6f) : p.Transform.position + Vector3.up * .1f;
            p.LocalTeleport(start, 30f, true);
            p.RPCTeleport(p.Owner, start, 30f);
            yield return new WaitForSecondsRealtime(1.5f);
            var pos0 = p.Transform.position;
            float yaw0 = p.CamObject.eulerAngles.y;
            var fog0 = RenderSettings.fogColor;
            float dens0 = RenderSettings.fogDensity, sun0 = Sun();
            Log($"  origem {pos0} olhar {yaw0:0} névoa {dens0:0.0000} sol {sun0:0.00}");
            var missing = MareSounds.Where(n => !ModSounds.Get(n)).ToList();
            Ok(missing.Count == 0, "sons da Maré carregados" + (missing.Count > 0 ? ": faltam " + string.Join(", ", missing) : ""));
            profile0 = GameProfile();
            Arena.DevRequest("Preview");
            for (float t = 0; t < 20f && Arena.Seen.Phase != Arena.Phase.Opening; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            Ok(Arena.Seen.Phase == Arena.Phase.Opening, "abertura começou");
            if (Arena.Seen.Phase != Arena.Phase.Opening) yield break;
            float Age() => Arena.OpenTime - (Arena.Seen.EndsAt - Time.time);
            while (Age() < .3f) yield return null;
            Ok(Arena.Seen.Phase == Arena.Phase.Opening && Vector3.Distance(p.Transform.position, pos0) < 3f, "ainda na ilha na invocação");
            yield return Eye("mare_invocacao");
            while (Age() < .7f) yield return null;
            Log("  coluna: " + Arena.LightInfo);
            Ok(Age() < 1.2f && !Arena.LightOnEye, $"a coluna de luz já subiu e não cobre a vista do criador (aos {Age():0.00} s)");
            yield return Outside(pos0, "mare_invocacao_fora");
            while (Age() < 1f) yield return null;
            Ok(Arena.SombraAlive, "sombra no mundo");
            Ok(!GameObject.Find("Maré"), "sem janela de tela");
            Ok(RenderSettings.fogColor == fog0 && Mathf.Abs(RenderSettings.fogDensity - dens0) < 1e-5f, $"névoa do jogo intocada ({RenderSettings.fogDensity:0.0000})");
            Ok(Sun() < sun0 * .6f, $"sol escurecido ({Sun():0.00})");
            int level = LayerMask.NameToLayer("Level");
            Ok(!Arena.DevCandidates.Any(r => r && r.gameObject.layer == level && r.GetComponent<Collider>()), "nenhum pedaço de terreno com colisor entre os soltos");
            Ok(Arena.DevRoofCells == 0, $"mancha no chão, não em telhados ({Arena.DevRoofCells} células)");
            Ok(Arena.SpellAlive && Arena.SpellLens < -.05f, $"realidade distorcida na sombra (lente {Arena.SpellLens:0.00})");
            Ok(Arena.SpellPieces >= 4, $"runas, fitas, plâncton e colunas no mundo ({Arena.SpellPieces})");
            Ok(Arena.VoidLayers >= 3 && !Arena.SolidPanels, $"bolha de espaço-tempo, sem painel sólido ({Arena.VoidLayers} camadas)");
            Ok(Arena.VoidHasBounds, "nebulosa ativa com textura e volume visível");
            while (Age() < 1.22f) yield return null;
            if (Arena.SombraLifted > 0) Ok(Arena.EchoCount > 0, $"ecos dos objetos tomados ({Arena.EchoCount})");
            else Log("  nenhum objeto perto do ponto de partida para ecoar");
            Log($"  aos {Age():0.00} s: objetos subindo: {Arena.SombraLifted}, névoa {RenderSettings.fogDensity:0.0000}, sol {Sun():0.00}");
            yield return Eye("mare_sombra");
            yield return Outside(pos0, "mare_sombra_fora");
            if (cancelEarly)
            {
                Arena.DevRequest("cancel");
                while (Arena.Seen.Phase == Arena.Phase.Opening) yield return null;
                yield return null;
                float r0 = Arena.SombraRadius, grew = 0;
                for (float t = 0; t < .6f; t += Time.deltaTime) { grew = Mathf.Max(grew, Arena.SombraRadius - r0); yield return null; }
                Ok(grew < .05f, $"a sombra só recua depois de cancelar (cresceu {grew:0.00} m)");
                for (float t = 0; t < 8f && Arena.Seen.Phase != Arena.Phase.None; t += .1f) yield return new WaitForSecondsRealtime(.1f);
                yield return new WaitForSecondsRealtime(2.5f);
                Ok(Arena.Seen.Phase == Arena.Phase.None, "cancelado no meio da sombra");
                Ok(Vector3.Distance(p.Transform.position, pos0) < 2f, $"de volta ({Vector3.Distance(p.Transform.position, pos0):0.0} m)");
                Restored(fog0, dens0, sun0);
                yield break;
            }
            Arena.DevShowShade = true;
            while (Age() < 1.55f) yield return null;
            yield return Eye("mare_engolido");
            Log($"  olhar ao chegar {p.CamObject.eulerAngles.y:0}");
            while (Age() < 2.25f) yield return null;
            yield return Outside(pos0, "mare_sombra_cheia");
            Arena.DevShowShade = false;
            for (float t = 0; t < Arena.OpenTime + 3f && Arena.Seen.Phase != Arena.Phase.Preview; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            Ok(Arena.UnfoldProgress > 0 && Arena.UnfoldProgress < 1, $"convés se montando ({Arena.UnfoldProgress:0.00})");
            Ok(Arena.UnfoldDrop > .5f, $"peças ainda subindo de baixo ({Arena.UnfoldDrop:0.0} m)");
            Ok(Arena.DeckTear > 0 && Arena.DeckTear < 1, $"o vazio se rasga sobre o convés ({Arena.DeckTear:0.00})");
            Ok(Arena.FlashPeak > .8f, $"clarão cobriu a troca (pico {Arena.FlashPeak:0.00})");
            yield return Eye("mare_conves_abrindo");
            var high = Arena.Seen.Center + new Vector3(0, 16, -21);
            yield return PostCam(high, Quaternion.LookRotation(Arena.Seen.Center - high), "mare_conves_alto", 75f);
            Ok(Arena.FlashAlpha <= .01f, $"clarão já sumiu ({Arena.FlashAlpha:0.00})");
            yield return new WaitForSecondsRealtime(.4f);
            Ok(Mathf.Abs(p.Transform.position.y - Arena.Seen.Center.y) < 12f, $"no convés (y {p.Transform.position.y:0.0})");
            yield return Eye("mare_conves");
            Log($"  olhar durante a montagem {p.CamObject.eulerAngles.y:0}");
            yield return new WaitForSecondsRealtime(3f);
            // medido depois que os tremores de câmera assentam (o tremor entra na rotação da câmera)
            Ok(Mathf.Abs(Mathf.DeltaAngle(yaw0, p.CamObject.eulerAngles.y)) < 8f, $"olhar mantido ({yaw0:0} -> {p.CamObject.eulerAngles.y:0})");
            Ok(Arena.UnfoldProgress >= 1, "convés fechado");
            Ok(!Arena.SpellAlive, "tela limpa para a luta (sem volume do feitiço)");
            yield return Eye("mare_conves_fechado");
            Arena.DevRequest("cancel");
            for (float t = 0; t < 3f && Arena.Seen.Phase != Arena.Phase.Closing; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            var up = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            yield return new WaitForSecondsRealtime(.54f);
            yield return PostCam(Arena.Seen.Center + Vector3.up * 4, up, "mare_fissura", 102f);
            yield return new WaitForSecondsRealtime(.56f);
            Ok(Arena.OceanSplit, "o próprio oceano se partiu e expôs as bordas das fendas");
            yield return Eye("mare_ruptura");
            yield return PostCam(Arena.Seen.Center + Vector3.up * 4, up, "mare_ruptura_alto", 102f);
            yield return new WaitForSecondsRealtime(.52f);
            yield return PostCam(high, Quaternion.LookRotation(Arena.Seen.Center + Vector3.up * 18 - high), "mare_torrente", 90f);
            while (Arena.Seen.Phase != Arena.Phase.None) yield return null;
            yield return null;
            Ok(Mathf.Abs(Sun() - sun0) < 1e-3f, $"volta do convés sem escurecer de novo (sol {Sun():0.00})");
            yield return new WaitForSecondsRealtime(.6f);
            Ok(Vector3.Distance(p.Transform.position, pos0) < 2f, $"de volta ({Vector3.Distance(p.Transform.position, pos0):0.0} m)");
            yield return Eye("mare_recuo");
            yield return Outside(pos0, "mare_recuo_fora");
            yield return new WaitForSecondsRealtime(2.5f);
            Restored(fog0, dens0, sun0);
        }

        /// <summary>Quem está no barco quando a sombra chega volta para o barco no fim.</summary>
        private IEnumerator QaMareBoat()
        {
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            var boat = BoatManager.Boat;
            Ok(boat, "barco na ilha");
            if (!boat) yield break;
            var land = p.Transform.position;
            p.LocalTeleport(boat.VisualBoat.TransformPoint(Vector3.up * 2.2f), 30f, true);
            for (float t = 0; t < 4f && !p.Movement.OnBoat; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(.8f);
            Ok(p.Movement.OnBoat, "jogador em cima do barco");
            var local0 = boat.VisualBoat.InverseTransformPoint(p.Transform.position);
            Arena.DevRequest("Preview");
            for (float t = 0; t < 20f && Arena.Seen.Phase != Arena.Phase.Preview; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            Ok(Mathf.Abs(p.Transform.position.y - Arena.Seen.Center.y) < 12f, "do barco para o convés");
            yield return new WaitForSecondsRealtime(1.5f);
            Arena.DevRequest("cancel");
            for (float t = 0; t < 8f && Arena.Seen.Phase != Arena.Phase.None; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(1.5f);
            float off = Vector3.Distance(boat.VisualBoat.InverseTransformPoint(p.Transform.position), local0);
            Ok(off < 2.5f && p.Movement.OnBoat, $"de volta ao barco ({off:0.0} m do lugar, no barco={p.Movement.OnBoat})");
            yield return Eye("mare_barco_volta");
            p.LocalTeleport(land + Vector3.up * .2f, 30f, true);
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Sair da sala no meio da sombra religa tudo o que ela escondeu e devolve a luz.</summary>
        private IEnumerator QaMareLeave()
        {
            yield return EnsureAlive();
            var fog0 = RenderSettings.fogColor;
            float dens0 = RenderSettings.fogDensity, sun0 = Sun();
            Arena.DevRequest("Preview");
            for (float t = 0; t < 20f && Arena.Seen.Phase != Arena.Phase.Opening; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            while (Arena.FlashAlpha < .3f && Arena.Seen.Phase == Arena.Phase.Opening) yield return null;
            var hidden = Arena.DevLiftedSources.ToList();
            var gameHid = Arena.DevCandidates.Except(hidden).FirstOrDefault(r => r && r.enabled);
            if (gameHid) gameHid.enabled = false;
            Log($"  objetos escondidos pela sombra: {hidden.Count}, clarão {Arena.FlashAlpha:0.00}");
            Arena.DevClearAll();
            Ok(Arena.FlashAlpha == 0, "clarão apagado ao sair da sala");
            yield return null;
            Ok(hidden.Count > 0 && hidden.All(r => !r || r.enabled), "originais religados ao sair");
            Ok(gameHid && !gameHid.enabled, "o que a sombra não escondeu continua como estava");
            if (gameHid) gameHid.enabled = true;
            Restored(fog0, dens0, sun0);
            Arena.DevRequest("cancel");
            for (float t = 0; t < 8f && Arena.Seen.Phase != Arena.Phase.None; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(2.5f);
            Restored(fog0, dens0, sun0);
        }

        /// <summary>Quem foge para além do alcance é levado no fim da abertura, também atrás de um clarão; e um fim abrupto também clareia.</summary>
        private IEnumerator QaMareFar()
        {
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            var land = p.Transform.position;
            Arena.DevRequest("Preview");
            for (float t = 0; t < 20f && Arena.Seen.Phase != Arena.Phase.Opening; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            while (Arena.OpenTime - (Arena.Seen.EndsAt - Time.time) < .4f) yield return null;
            p.LocalTeleport(Arena.Seen.Origin + new Vector3(42, 3, 0), 30f, true);
            for (float t = 0; t < 4f && Arena.Seen.Phase != Arena.Phase.Preview; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            yield return new WaitForSecondsRealtime(.4f);
            Ok(Mathf.Abs(p.Transform.position.y - Arena.Seen.Center.y) < 12f, $"levado ao convés no fim da abertura (y {p.Transform.position.y:0.0})");
            Ok(Arena.FlashPeak > .8f, $"com clarão (pico {Arena.FlashPeak:0.00})");
            yield return new WaitForSecondsRealtime(2.5f);
            Arena.DevResetFlash();
            Arena.DevEndAbrupt();
            float peak = 0;
            for (float t = 0; t < .5f; t += Time.deltaTime) { peak = Mathf.Max(peak, Arena.FlashAlpha); yield return null; }
            Ok(peak > .5f, $"fim abrupto também clareia (pico {peak:0.00})");
            yield return new WaitForSecondsRealtime(2.5f);
            p.LocalTeleport(land + Vector3.up * .2f, 30f, true);
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Uma falha montando a sombra não vira laço: tenta uma vez por domínio.</summary>
        private IEnumerator QaMareBroken()
        {
            yield return EnsureAlive();
            Arena.SombraBegins = 0;
            Arena.DevBreakSombra = true;
            Arena.DevRequest("Preview");
            for (float t = 0; t < 20f && Arena.Seen.Phase != Arena.Phase.Opening; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            yield return new WaitForSecondsRealtime(.8f);
            Ok(Arena.SombraBegins == 1, $"uma tentativa só ({Arena.SombraBegins})");
            Arena.DevBreakSombra = false;
            for (float t = 0; t < 4f && Arena.Seen.Phase != Arena.Phase.Preview; t += .05f) yield return new WaitForSecondsRealtime(.05f);
            Ok(Arena.FlashPeak > .8f, "o clarão funciona mesmo sem a sombra");
            Arena.DevRequest("cancel");
            for (float t = 0; t < 8f && Arena.Seen.Phase != Arena.Phase.None; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(2.5f);
        }

        private static IEnumerator Eye(string name)
        {
            var c = Player.LocalPlayer.Camera.Cam;
            yield return PostCam(c.transform.position, c.transform.rotation, name, c.fieldOfView);
        }

        private static IEnumerator Outside(Vector3 at, string name)
        {
            var eye = at + new Vector3(-30, 19, -30);
            yield return PostCam(eye, Quaternion.LookRotation(at + Vector3.up * 4 - eye), name, 62f);
        }

        /// <summary>Como o FreeCam, mas com o pós-processamento da câmera do jogador (o feitiço distorce a tela).</summary>
        private static IEnumerator PostCam(Vector3 pos, Quaternion rot, string name, float fov)
        {
            var cam = MakeCam(fov);
            cam.transform.SetPositionAndRotation(pos, rot);
            try
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.volumeLayerMask = Player.LocalPlayer.Camera.Cam.GetUniversalAdditionalCameraData().volumeLayerMask;
            }
            catch { }
            Texture2D tex = null;
            yield return Render(cam, 1280, 720, t => tex = t);
            Object.Destroy(cam.gameObject);
            Save(tex, name, 1280);
        }

        private static readonly string[] MareSounds = { "mare_invocacao", "mare_sombra", "mare_fechamento", "mare_engolido", "mare_distorce",
            "mare_levita", "mare_volta", "mare_conves", "mare_racha", "mare_torrente", "mare_pilar" };
        private static string profile0;

        /// <summary>Resumo do perfil de pós-processamento do jogo: tipo, override e valores de cada efeito.</summary>
        private static string GameProfile()
        {
            var v = GameInfo.GlobalVolume;
            if (!v || !v.profile) return "sem perfil";
            return string.Join(";", v.profile.components.Select(c => c.GetType().Name + ":" + c.active + ":" +
                string.Join(",", c.parameters.Select(p => p.overrideState + "=" + p.GetType().GetProperty("value")?.GetValue(p)))));
        }

        private static float Sun()
        {
            var sun = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).FirstOrDefault(l => l.type == LightType.Directional && l.isActiveAndEnabled);
            return sun ? sun.intensity : -1f;
        }

        private static void Restored(Color fog0, float dens0, float sun0)
        {
            Ok(!Arena.SombraAlive && Arena.SombraLifted == 0, $"sem sombra nem cópia sobrando ({Arena.SombraLifted})");
            Ok(!Arena.SpellAlive && Arena.SpellMaterials == 0 && Arena.VoidLayers == 0, $"sem volume, vazio nem materiais do feitiço sobrando ({Arena.SpellMaterials})");
            if (profile0 != null) Ok(GameProfile() == profile0, "pós-processamento do jogo intacto");
            Ok(RenderSettings.fogColor == fog0 && Mathf.Abs(RenderSettings.fogDensity - dens0) < 1e-5f && Mathf.Abs(Sun() - sun0) < 1e-3f,
                $"luz e névoa de volta (névoa {RenderSettings.fogDensity:0.0000}, sol {Sun():0.00})");
        }

        private IEnumerator QaArena()
        {
            yield return EnsureAlive();
            var p = Player.LocalPlayer;
            for (int i = 0; i < 3 && MoneyManager.Money < 5000; i++)
            {
                DazedCommands.IsServerCommand("/addmoney");
                yield return new WaitForSecondsRealtime(.3f);
            }
            if (Arena.Seen.Phase != Arena.Phase.None) { Arena.DevRequest("cancel"); yield return new WaitForSecondsRealtime(1f); }
            int money0 = MoneyManager.Money;
            Log($"  jogador em {p.Transform.position}, bolso ${money0}");
            Arena.OpenMenu();
            yield return new WaitForSecondsRealtime(.4f);
            Arena.DevRequest("create", 1000);
            for (float t = 0; t < 3f && Arena.Seen.Phase == Arena.Phase.None; t += .2f) yield return new WaitForSecondsRealtime(.2f);
            Log($"  status do menu: {StallMenu.StatusText}");
            Ok(Arena.Seen.Phase == Arena.Phase.Lobby, "arena montada (fila aberta)");
            if (Arena.Seen.Phase != Arena.Phase.Lobby) { StallMenu.Close(); yield break; }
            yield return new WaitForSecondsRealtime(.6f);
            Ok(MoneyManager.Money == money0 - 1000, $"entrada cobrada (${money0} -> ${MoneyManager.Money})");
            Ok(Arena.Seen.Pot == 1000 && Arena.Seen.Fighters.Length == 1, "pote $1.000 com o criador na fila");
            Log($"  centro {Arena.Seen.Center} raio {Arena.Seen.Radius}");
            Log($"  menu: {StallMenu.BodyText.Replace("\n", " / ")}");
            Log($"  botões: {string.Join(" | ", StallMenu.Buttons.Select(b => b.GetComponentInChildren<TMP_Text>().text))}");
            yield return Shot("arena_fila_menu");
            Ok(!Arena.Ring,"fila sem ringue");
            Arena.DevRequest("start");
            yield return new WaitForSecondsRealtime(1f);
            Log($"  status ao começar sozinho: {StallMenu.StatusText}");
            Ok(Arena.Seen.Phase == Arena.Phase.Lobby, "sozinho não começa");
            StallMenu.Close();
            yield return new WaitForSecondsRealtime(.5f);
            yield return Shot("arena_hud");

            Arena.DevRequest("cancel");
            for (float t = 0; t < 3f && Arena.Seen.Phase != Arena.Phase.None; t += .2f) yield return new WaitForSecondsRealtime(.2f);
            yield return new WaitForSecondsRealtime(.6f);
            Ok(Arena.Seen.Phase == Arena.Phase.None, "desmontou");
            Ok(MoneyManager.Money == money0, $"entrada devolvida (${MoneyManager.Money})");
        }
    }
}
