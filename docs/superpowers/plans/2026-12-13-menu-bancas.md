# Menu das bancas (troca do F7) Implementation Plan

> **For agentic workers:** executado nativamente pelo agente principal (regra do projeto: o agente principal escreve o C#). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Trocar o F7 do mercado da vila por um menu de opções por banca, aberto com olhar + E, montado com peças clonadas da UI do jogo.

**Architecture:** `GameUi` clona do jogo (Pausa e balão de NPC) o painel, os textos e o botão, e monta canvases próprios.
`StallInteractable` (subclasse de `Interactable`) põe cada balcão no fluxo de olhar + E do jogo.
`StallMenu` é o menu (abre, bloqueia o jogador, solta o cursor e fecha com Esc, E, Sair ou distância).
`VillageMarket` monta o conteúdo de cada banca e manda as mesmas `Request` de hoje. A `Reply` ganha `Service` e `Error` e vai para o menu.

**Tech Stack:** Unity 6 Mono, BepInEx 5 + HarmonyX, FishNet, uGUI + TextMeshPro, LeanTween (firstpass).

**Spec:** `docs/superpowers/specs/2026-12-13-menu-bancas-design.md`

## Global Constraints
- Versão 1.1.5; nunca instalar na pasta do jogo do usuário. Compilar e testar só com `tmp/boss-qa-game/redeploy.ps1`.
- Visual só com peças do jogo: sprite `Ui` + material `UIBlur` + filho `Outline`, fontes `Latin_BD_Underdog` / `Latin_Underdog`, botão clonado do `ReturnButton` da Pausa.
- Nenhum `KeyCode.F7`, `Input.GetKeyDown` nem `OnGUI` no mercado.
- Regras de servidor inalteradas: balcão a ≤ 4,6 m, `PersonalWallet.TryPay`, período da oferta.

## Review Focus
- Menu aberto e o jogador aperta Esc: fecha o menu e **não** abre a Pausa.
- O mesmo E que abre não pode fechar o menu no mesmo frame.
- Afastar-se, morrer, carregar outra ilha ou pausar com o menu aberto: fecha e o cursor volta a travar.
- Clonagem: o `LocalizeStringEvent` não pode sobrescrever o texto ("Voltar"), e os ouvintes da Pausa não podem disparar.
- Resposta chegando com o menu já fechado: vai para o chat, sem erro.

---

### Task 1: GameUi (peças clonadas do jogo)
**Files:** Create `src/ArquipelagoPerdido/Util/GameUi.cs`
**Produces:** `GameUi.Ready : bool`, `Canvas GameUi.MakeCanvas(string name, int order)`,
`RectTransform Panel(Transform parent)`, `TextMeshProUGUI Title(Transform, string)`, `TextMeshProUGUI Body(Transform, string, float size = 28)`,
`Button MakeButton(Transform, string label, UnityAction onClick)`.
- [ ] Clonar via `PauseManager._instance._mainScreen` ("ReturnButton", "PausedText") e `PlayerUI._instance._npcUI` (`_npcBackground`, `_npcText`) para um suporte inativo, e remover `LocalizeStringEvent`, `ContentSizeFitter` e os ouvintes do `onClick`.

### Task 2: StallInteractable + StallMenu
**Files:** Create `Content/StallInteractable.cs`, `Content/StallMenu.cs`
**Produces:** `StallInteractable.Create(Transform counter, string title, GameObject[] outline, Action open)`;
`StallMenu.Show(Transform counter, int service, string title, Func<string> body, IList<(string, Action)> options)`,
`StallMenu.IsOpen`, `StallMenu.Service`, `StallMenu.SetBody(string)`, `StallMenu.SetStatus(string, bool error)`, `StallMenu.Close()`.
- [ ] Patches: getter `Player.BlockInputs` (true com o menu aberto), `PauseManager.PauseInput` (Esc fecha o menu), `PlayerThinking.ThinkingInput` (bloqueia), `PlayerCamera.ToggleMouse` (mantém o cursor solto).

### Task 3: VillageMarket usa o menu
**Files:** Modify `Content/VillageMarket.cs`, `Content/VillageMarket.Display.cs`, `Content/Runner.cs`
- [ ] Tirar o F7, o `Update` de proximidade e os `OnGUI`. Criar um `StallInteractable` por balcão, com o contorno nas peças expostas.
- [ ] Conteúdo do menu por banca conforme a tabela do spec. A `Reply` ganha `Service` e `Error`, e a resposta vai para o menu (ou para o chat).
- [ ] Plaquinhas e contador de refeição em uGUI com `GameUi`. Falas dos vendedores sem F7.

### Task 4: QA em jogo
**Files:** Create `Dev/DevBridge.Banca.cs` (comando `qa_banca`)
- [ ] Para cada banca: posicionar diante do balcão, conferir o hover do jogo, chamar `PlayerHolding.PickUpInput` (o E de verdade), conferir menu aberto e `BlockInputs`, tirar print, apertar o botão da ação, conferir status, testar Esc (menu fecha e a Pausa fica fechada).
- [ ] Rodar: `bash tmp/boss-qa-game/run-qa.sh 240 "qa_reset" "qa_banca" "qa_resumo"` → esperado `RESUMO: N passou, 0 falhou`, mais os prints.
