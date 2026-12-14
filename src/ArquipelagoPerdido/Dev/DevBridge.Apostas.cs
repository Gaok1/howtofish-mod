using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using ArquipelagoPerdido.Islands;
using ArquipelagoPerdido.Util;
using TMPro;
using UnityEngine;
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
