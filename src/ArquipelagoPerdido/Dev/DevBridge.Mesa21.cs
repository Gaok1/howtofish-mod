using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArquipelagoPerdido.Content;
using UnityEngine;
using Outcome = ArquipelagoPerdido.Content.BlackjackRules.Outcome;

namespace ArquipelagoPerdido.Dev
{
    /// <summary>
    /// qa_21: a mesa de 21 de verdade, numa partida solo, na mesa da ilha onde o jogador esta. Senta (camera de cima),
    /// aposta clicando nas fichas, e joga 4 maos com o baralho forcado: pedir + parar (vitoria), de novo + dobrar
    /// (vitoria dobrada, carta de lado), estourar (pirata cobra) e vinte-e-um de cara (3 para 2). Confere cartas na mesa,
    /// carta virada do pirata, totais na tela, contorno/dica do mouse, o bolso depois de cada mao, o pirata usando os
    /// clipes, levantar (camera volta, lugar livre, cartas recolhidas) e as outras mesas. Fotos da vista de cima e de 3/4.
    /// </summary>
    internal sealed partial class DevBridge
    {
        private IEnumerator Mesa21(string[] a)
        {
            switch (a[0].ToLowerInvariant())
            {
                case "qa_21": return Qa21();
                default: return null;
            }
        }

        private static int Card(int rank, int suit) => suit * 13 + rank; // rank 0 = as, 12 = rei; naipe 0 espadas, 1 copas, 2 ouros, 3 paus

        /// <summary>Baralho inteiro com estas cartas por cima (na ordem em que saem: jogador, pirata, jogador, pirata, pedidas...).</summary>
        private static int[] Deck(params int[] top) => top.Concat(Enumerable.Range(0, 52).Where(c => !top.Contains(c))).ToArray();

        private IEnumerator WaitIdle(float max = 15f)
        {
            yield return new WaitForSecondsRealtime(.3f);
            for (float t = 0; t < max && BlackjackSeat.IsBusy; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(.4f);
        }

        private IEnumerator WaitMoney(int expected, float max = 8f)
        {
            for (float t = 0; t < max && MoneyManager.Money != expected; t += .2f) yield return new WaitForSecondsRealtime(.2f);
        }

        private IEnumerator SeatPhoto(string name)
        {
            var cam = Player.LocalPlayer.Camera;
            yield return FreeCam(cam.CamTransform.position, cam.CamTransform.rotation, name, cam.Cam.fieldOfView);
        }

        private IEnumerator SidePhoto(BlackjackTable table, string name)
        {
            var tr = table.transform;
            var at = tr.TransformPoint(new Vector3(1.5f, 1.85f, 1.25f));
            var look = tr.TransformPoint(new Vector3(0, .95f, -.25f));
            yield return FreeCam(at, Quaternion.LookRotation(look - at), name, 55f);
        }

        private IEnumerator Qa21()
        {
            var p = Player.LocalPlayer;
            if (!p) { Ok(false, "jogador local"); yield break; }
            Log("[qa] mesa de 21");
            yield return EnsureAlive();
            var table = BlackjackTable.Tables.OrderBy(t => Vector3.Distance(t.transform.position, p.Transform.position)).FirstOrDefault();
            Ok(table, $"mesa de 21 na ilha ({BlackjackTable.Count} mesas no mundo)");
            if (!table) yield break;
            Log($"  {table.Describe}; {BlackjackVisual.Describe}");
            Ok(PirataClips.File != null && PirataClips.File.Clips.Count >= 21, $"clipes do pirata do Astra ({PirataClips.File?.Clips.Count ?? 0})");
            Ok(table.L.From.StartsWith("marcadores"), $"pontos da mesa pelos marcadores ({table.L.From})");
            Ok(table.Pirate, "pirata na mesa");
            if (table.Pirate)
            {
                var local = table.transform.InverseTransformPoint(table.Pirate.transform.position);
                Ok((local - table.L.Pirate).magnitude < .05f, $"pirata no marcador ({local})");
            }

            // de pe no lugar do meio, olhando para a mesa
            var stand = table.transform.TransformPoint(table.L.Stand[1]);
            var face = Quaternion.LookRotation(Vector3.ProjectOnPlane(table.transform.position - stand, Vector3.up)).eulerAngles.y;
            p.LocalTeleport(stand + Vector3.up * 1.1f, face, true); // o teleporte leva o centro do corpo
            yield return new WaitForSecondsRealtime(1.2f);
            Log($"  jogador a {Vector3.Distance(p.Transform.position, table.transform.position):0.00} m da mesa, morto={p.Dying.IsDead}");
            if (MoneyManager.Money < 100000) PersonalWallet.Give(p, 100000 - MoneyManager.Money);
            yield return new WaitForSecondsRealtime(.6f);
            yield return SidePhoto(table, "mesa21_34_vazia");
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), "mesa21_tela_em_pe", 1600);

            // sentar
            BlackjackSeat.AskToSit(table);
            for (float t = 0; t < 4f && !BlackjackSeat.Seated; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            Ok(BlackjackSeat.Seated && BlackjackSeat.Table == table, "sentou na mesa");
            if (!BlackjackSeat.Seated) yield break;
            int seat = BlackjackSeat.Index;
            Ok(seat == 1, $"pegou o lugar do meio, o mais perto ({seat})");
            BlackjackSeat.QaHold = true;
            yield return new WaitForSecondsRealtime(1.2f);
            var camT = p.Camera.CamTransform;
            Ok(BlackjackSeat.CameraWeight >= 1f, "camera chegou na vista de cima");
            Ok(Vector3.Dot(camT.forward, Vector3.down) > .99f, $"camera olha reto para baixo ({camT.forward})");
            Ok(Vector3.Dot(camT.up, -table.transform.forward) > .95f, "pirata no alto da tela");
            Ok(Cursor.visible || GameInfo.Input.currentControlScheme != "Keyboard", "cursor solto");
            Ok(p.BlockInputs, "jogador parado enquanto sentado");
            Log($"  camera {camT.position} fov {p.Camera.Cam.fieldOfView:0}; dicas: {BlackjackSeat.HintText}");
            yield return SeatPhoto("mesa21_cima_sentou");

            // apostar: 1.000 + 1.000 + 100
            int[] values = BlackjackRules.ChipValues;
            int i1000 = System.Array.IndexOf(values, 1000), i100 = System.Array.IndexOf(values, 100);
            Ok(BlackjackSeat.Click("chip:" + i1000) && BlackjackSeat.Click("chip:" + i1000) && BlackjackSeat.Click("chip:" + i100), "clicar nas fichas do ficheiro");
            yield return new WaitForSecondsRealtime(.5f);
            Ok(BlackjackSeat.LocalWager == 2100, $"aposta montada na mesa (${BlackjackSeat.LocalWager})");
            Ok(BlackjackSeat.HoverAt("Shoe") && BlackjackSeat.OutlinedCount > 0, "passar o mouse no sapato contorna a carta da boca");
            Log($"  dica: {BlackjackSeat.HoverLabel}");
            Ok(BlackjackSeat.HoverLabel.Contains("2.100") || BlackjackSeat.HoverLabel.Contains("2,100"), "dica do sapato mostra o valor da aposta");
            yield return SeatPhoto("mesa21_cima_aposta");
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), "mesa21_tela_aposta", 1600);

            // mao 1: 5 + 6, pede 9 = 20; pirata 10 + 7 = 17 -> vitoria
            int money0 = MoneyManager.Money;
            BlackjackSeat.LastResult = Outcome.None;
            Blackjack.StackNext = Deck(Card(4, 0), Card(9, 3), Card(5, 1), Card(6, 2), Card(8, 2));
            Ok(BlackjackSeat.Click("shoe"), "sapato: dar as cartas");
            yield return new WaitForSecondsRealtime(1.1f);
            yield return SidePhoto(table, "mesa21_34_dando");
            yield return WaitIdle();
            Ok(table.PlayerCardsOnTable(seat) == 2 && table.DealerCardsOnTable(seat) == 2, $"2 + 2 cartas na mesa ({table.PlayerCardsOnTable(seat)} + {table.DealerCardsOnTable(seat)})");
            var hole = table.DealerCardObjects(seat).ElementAtOrDefault(1);
            Ok(hole && Vector3.Dot(hole.transform.up, table.transform.up) < -.9f, "2a carta do pirata virada para baixo");
            Ok(MoneyManager.Money == money0 - 2100, $"aposta saiu do bolso ({money0} -> {MoneyManager.Money})");
            Ok(table.BetChipObjects(seat).Count(c => c) == 3, $"as fichas apostadas ficaram no circulo ({table.BetChipObjects(seat).Count(c => c)})");
            Log($"  tela: '{BlackjackSeat.MineText}' / '{BlackjackSeat.HisText}'");
            Ok(BlackjackSeat.MineText.Contains("11"), "total do jogador na tela (11)");
            Ok(BlackjackSeat.HisText.Contains("10") && BlackjackSeat.HisText.Contains("?"), "total do pirata na tela (10 + ?)");
            yield return SeatPhoto("mesa21_cima_cartas");
            // brilho proprio das cartas (comparacao na tela de verdade, com o pos-processamento do jogo)
            float glow0 = BlackjackVisual.Glow;
            foreach (float g in new[] { 0f, .25f, .5f })
            {
                BlackjackVisual.SetGlow(g);
                yield return new WaitForSecondsRealtime(.15f);
                yield return new WaitForEndOfFrame();
                Save(ScreenCapture.CaptureScreenshotAsTexture(), "mesa21_brilho_" + Mathf.RoundToInt(g * 100), 1600);
            }
            BlackjackVisual.SetGlow(glow0);
            Ok(BlackjackSeat.HoverAt("Cards") && BlackjackSeat.HoverLabel.Length > 0, $"passar o mouse nas cartas: '{BlackjackSeat.HoverLabel}'");
            yield return new WaitForSecondsRealtime(.2f);
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), "mesa21_tela_jogando", 1600);
            Ok(BlackjackSeat.Click("shoe"), "sapato: pedir");
            yield return WaitIdle();
            Ok(table.PlayerCardsOnTable(seat) == 3 && BlackjackSeat.MineText.Contains("20"), $"pediu: 3 cartas, 20 ({BlackjackSeat.MineText})");
            Ok(BlackjackSeat.Click("cards"), "clicar nas cartas: parar");
            yield return WaitIdle();
            yield return new WaitForSecondsRealtime(.6f);
            yield return WaitMoney(money0 + 2100);
            Ok(BlackjackSeat.LastResult == Outcome.Win, $"resultado: vitoria ({BlackjackSeat.LastResult})");
            Ok(hole && Vector3.Dot(hole.transform.up, table.transform.up) > .9f, "pirata virou a carta dele");
            Ok(MoneyManager.Money == money0 + 2100, $"vitoria paga 1 para 1 ({money0} -> {MoneyManager.Money})");
            Log($"  banner: {BlackjackSeat.BannerText}");
            yield return SeatPhoto("mesa21_cima_vitoria");
            yield return new WaitForEndOfFrame();
            Save(ScreenCapture.CaptureScreenshotAsTexture(), "mesa21_tela_vitoria", 1600);

            // mao 2: de novo (mesma aposta) e dobrar: 6 + 5 = 11, dobra e vem K = 21; pirata 10 + 8 = 18
            money0 = MoneyManager.Money;
            BlackjackSeat.LastResult = Outcome.None;
            Blackjack.StackNext = Deck(Card(5, 0), Card(9, 3), Card(4, 1), Card(7, 2), Card(12, 0));
            Ok(BlackjackSeat.Click("shoe"), "sapato: de novo");
            yield return WaitIdle(20f);
            Ok(table.PlayerCardsOnTable(seat) == 2, "mao nova na mesa (a anterior foi recolhida)");
            Ok(BlackjackSeat.Click("double"), "anel x2: dobrar");
            yield return WaitIdle();
            yield return new WaitForSecondsRealtime(.6f);
            yield return WaitMoney(money0 + 4200);
            var cards = table.PlayerCardObjects(seat);
            float side = cards.Count > 2 && cards[0] && cards[2] ? Vector3.Angle(cards[0].transform.forward, cards[2].transform.forward) : 0f;
            Ok(side > 75f && side < 105f, $"carta do dobro deitada de lado ({side:0} graus)");
            Ok(BlackjackSeat.LastResult == Outcome.Win && MoneyManager.Money == money0 + 4200, $"dobrou e ganhou o dobro ({money0} -> {MoneyManager.Money}, {BlackjackSeat.LastResult})");
            yield return SeatPhoto("mesa21_cima_dobro");

            // mao 3: 10 + 6, pede K = 26 (estourou): o pirata cobra
            money0 = MoneyManager.Money;
            BlackjackSeat.LastResult = Outcome.None;
            Blackjack.StackNext = Deck(Card(9, 0), Card(8, 3), Card(5, 1), Card(6, 3), Card(12, 1));
            Ok(BlackjackSeat.Click("shoe"), "sapato: de novo (2)");
            yield return WaitIdle(20f);
            BlackjackSeat.Click("shoe");
            yield return WaitIdle();
            yield return new WaitForSecondsRealtime(.6f);
            Ok(BlackjackSeat.LastResult == Outcome.Bust && MoneyManager.Money == money0 - 2100, $"estourou e perdeu a aposta ({money0} -> {MoneyManager.Money}, {BlackjackSeat.LastResult})");
            Ok(table.BetChipObjects(seat).Count(c => c) == 0, "o pirata puxou as fichas");

            // mao 4: as + rei de cara = vinte-e-um, paga 3 para 2
            money0 = MoneyManager.Money;
            BlackjackSeat.LastResult = Outcome.None;
            Blackjack.StackNext = Deck(Card(0, 0), Card(8, 3), Card(12, 2), Card(6, 3));
            Ok(BlackjackSeat.Click("shoe"), "sapato: de novo (3)");
            yield return WaitIdle(20f);
            yield return new WaitForSecondsRealtime(.8f);
            yield return WaitMoney(money0 + 3150);
            Ok(BlackjackSeat.LastResult == Outcome.Blackjack && MoneyManager.Money == money0 + 3150, $"vinte-e-um de cara paga 3 para 2 ({money0} -> {MoneyManager.Money}, {BlackjackSeat.LastResult})");
            Log($"  banner: {BlackjackSeat.BannerText}");
            yield return SeatPhoto("mesa21_cima_blackjack");
            yield return SidePhoto(table, "mesa21_34_blackjack");

            // outro jogador no lugar 0 (estado injetado como se viesse do anfitriao): quem esta perto ve a mao dele
            const int ghost = 9999;
            var other = new Blackjack.SeatState { Island = table.Island, Index = 0, Client = ghost, Number = 1, Player = new int[0], Dealer = new int[0] };
            table.Apply(other);
            other.Bet = 5000; other.InPlay = true; other.Player = new[] { Card(1, 2), Card(4, 0) }; other.Dealer = new[] { Card(12, 1), Blackjack.Hidden };
            table.Apply(other);
            yield return WaitIdleTable(table, 15f);
            Ok(table.PlayerCardsOnTable(0) == 2 && table.DealerCardsOnTable(0) == 2 && table.BetChipObjects(0).Count(c => c) > 0,
                $"mao de outro jogador aparece no lugar 0 ({table.PlayerCardsOnTable(0)} + {table.DealerCardsOnTable(0)}, fichas {table.BetChipObjects(0).Count(c => c)})");
            other.InPlay = false; other.Result = (int)Outcome.Lose; other.Payout = 0;
            other.Player = new[] { Card(1, 2), Card(4, 0), Card(12, 1) };
            other.Dealer = new[] { Card(12, 1), Card(6, 2), Card(1, 0) };
            table.Apply(other);
            yield return WaitIdleTable(table, 15f);
            Ok(table.PlayerCardsOnTable(0) == 3 && table.DealerCardsOnTable(0) == 3, $"outro jogador: pediu e o pirata comprou ({table.PlayerCardsOnTable(0)} + {table.DealerCardsOnTable(0)})");
            yield return SeatPhoto("mesa21_cima_dois_lugares");
            yield return SidePhoto(table, "mesa21_34_dois_lugares");
            table.Apply(new Blackjack.SeatState { Island = table.Island, Index = 0, Client = Blackjack.Nobody, Player = new int[0], Dealer = new int[0] });
            yield return WaitIdleTable(table, 8f);
            Ok(table.PlayerCardsOnTable(0) == 0 && !table.RackOf(0), "outro jogador levantou: cartas recolhidas, ficheiro sumiu");

            // levantar
            BlackjackSeat.QaHold = false;
            BlackjackSeat.Leave();
            yield return new WaitForSecondsRealtime(1.2f);
            Ok(!BlackjackSeat.Seated && BlackjackSeat.CameraWeight <= 0f, "levantou: camera voltou");
            Ok(Vector3.Dot(p.Camera.CamTransform.forward, Vector3.down) < .9f, "camera de volta ao olhar normal");
            Ok(!p.BlockInputs, $"jogador anda de novo (morto={p.Dying.IsDead}, pausa={PauseManager.IsPaused})");
            yield return WaitIdleTable(table, 6f);
            Ok(Blackjack.Seen.TryGetValue((table.Island, seat), out var st) && st.Client == Blackjack.Nobody, "lugar ficou livre no anfitriao");
            Ok(table.PlayerCardsOnTable(seat) == 0 && table.DealerCardsOnTable(seat) == 0, "pirata recolheu as cartas");
            yield return SidePhoto(table, "mesa21_34_recolheu");

            foreach (var t in BlackjackTable.Tables)
            {
                Ok(t.Pirate, $"mesa {t.Key} com pirata");
                Log("  " + t.Describe);
            }
        }

        private IEnumerator WaitIdleTable(BlackjackTable table, float max)
        {
            for (float t = 0; t < max && !table.Idle; t += .1f) yield return new WaitForSecondsRealtime(.1f);
            yield return new WaitForSecondsRealtime(.5f);
        }
    }
}
