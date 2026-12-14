# Temperos como desafio Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Trocar a Temperaria que vende tempero por dinheiro por uma coleta difícil em cada ilha mais uma habilidade na grelha, com o NPC da banca ensinando em vez de vender.

**Architecture:** Três ingredientes viram itens do mod (um item = uma dose). Cada ilha tem um ponto de coleta, controlado no anfitrião (`SpiceNode`).
A grelha do jogo continua igual. Um componente no peixe temperado (`GrillSeasoning`, no anfitrião) desacelera o `Item.CookItem` só daquele peixe e confere a janela de saída quando ele sai da grelha. O bônus entra por `Item.AddBetMultiplier`.
A rede usa broadcasts próprios (`SpiceNet`), no mesmo padrão de `Progress.Network.cs`. A barra de ponto perto da mira é só do cliente e lê o `Item.Cookness` sincronizado do jogo.

**Tech Stack:** Unity 6 Mono, BepInEx 5 + HarmonyX, FishNet, uGUI/TMP via `Util/GameUi`, modelos `.htfm` exportados pelo Blender (`blender/`), sons por `tools/sons.py` + `tools/escolher_sons.py`.

**Spec:** `docs/superpowers/specs/2026-12-14-temperos-desafio-design.md`

## Global Constraints
- Tudo que muda valor, cria item ou cria criatura roda no anfitrião (`Server.Instance.IsServerInitialized`). O cliente só pede por broadcast.
- IDs novos: Picareta de Gelo **245**; Cristal de Sal de Coral **246**; Cristal Glacial **247**; Pimenta Amaldiçoada **248**.
  Eles entram **depois dos peixes `Late`** e antes das iscas, em `ModContent.Register`.
- Nenhum tempero se compra com dinheiro. Saem `VillageMarket.Prices`, `Pepper`, `Season()` e o patch `Frozen`.
  O `SeasonedCatch` (com o save dele) continua e marca o peixe temperado com sucesso.
- O bônus do tempero multiplica **em cima** do ×1,5 do cozimento. Os bônus dos compradores continuam fora (`VillageMarket.NaturalWorth`).
- Valores do spec, copiados como estão. Cozimento de 0 a 2, ponto em 1,0, grelha a 0,25/s:

  | tempero | entra em | grelha × | sai em | bônus |
  |---|---|---|---|---|
  | Sal de Coral (0) | 0,0–0,3 | 0,5 | 0,9–1,2 | ×1,5 |
  | Cristal Glacial (1) | 0,4–0,7 | 0,25 | 0,85–1,35 | ×1,8 |
  | Pimenta Amaldiçoada (2) | 0,8–1,0 | 0,5 + estouros a cada 0,6–1,2 s de +0,05 a +0,15 | 0,95–1,15 | ×2,5 (exige ≥ 1 estouro) |
- Coletas, com os valores de partida do spec:
  - **Coral:** 3 cabeças a 6–8 m de fundo, 6 golpes corpo a corpo (soco serve), reaparece em 600 s, 2 moreias guardiãs.
  - **Monte de neve:** o pinguim domesticado fareja a cada 300 s, com o dono a ≤ 15 m e em terra, e escolhe um ponto a ≤ 30 m. O monte dura 120 s. São 6 golpes, só de Picareta.
  - **Pimenteira:** no topo do mastro, só durante a névoa verde (ciclo de 480 s, névoa nos últimos 120 s). Tem 3 pimentas, cada uma com 2 piranhas guardiãs.
- Coleta de coral e de monte rende **3 itens**; cada pimenta rende **1**.
- Guardiã não deixa corpo: morta, some no anfitrião em ≤ 0,5 s.
- Picareta: `BaseName = "Knife"`, $2.000, só na loja da Geleira, sem afiação e com dano mínimo em criatura (`DmgMul = 0.1f`).
- Versão: `Plugin.Version` = **"1.2.4"** (o zip 1.2.3 já existe). Changelog e README em português.
- Comentários e textos do jogo seguem o estilo do repo: comentário em português sem acento no C#, texto ao jogador com acento, `ModText.Make(pt, en)`.

## Review Focus
- O peixe sai da grelha por física (empurrão, explosão, gaivota): vale a mesma regra de quem tira com a mão, ou seja, bônus dentro da janela e dose perdida fora dela.
- Peixe já temperado (`SeasonedCatch`), ou com tempero em curso, recebe outra dose: recusa com aviso e a dose não é gasta.
- Dose usada com o peixe fora da grelha, sem peixe na mira ou fora da janela de entrada: na fora da janela a dose é gasta (spec); nos outros casos é recusada sem gastar, com o aviso dizendo qual foi.
- Cliente no co-op golpeia nó, usa dose ou colhe pimenta: o anfitrião aplica, e os dois veem o mesmo estado (nó quebrado, barra, bônus).
- Dono do pinguim morre, sai, segura o pinguim ou se afasta mais de 15 m durante o faro: o faro cancela sem erro, e o monte que já existe some sozinho em 120 s.

---

### Task 0: Corredor de QA no Linux e confirmação dos riscos
**Files:** Create `tools/qa.sh`; Create `src/ArquipelagoPerdido/Dev/DevBridge.Tempero.cs` (comandos `qa_tempero_*`, registrados no `switch` de `DevBridge.Qa.cs`)
**Produces:** `tools/qa.sh <timeout_s> "<cmd>" ...`. Escreve os comandos em `BepInEx/plugins/ArquipelagoPerdido/dev/cmd.txt`, espera `RESUMO:` em `dev/out/log.txt` e sai 0 só com `0 falhou`. O jogo precisa estar aberto (DevMode, `AutoStart = solo:<ilha>`).
- [ ] `qa_tempero_riscos` confere os três riscos do spec com `Check(cond, what)`:
  - (a) o Knife do jogo, segurado debaixo d'água a 7 m, acerta um colisor de teste na camada Level com tag "Level" (`Melee.HitTarget` chega a ele). Se falhar, o Coral passa a aceitar tiro de Arpão a ≤ 3 m (Task 4);
  - (b) a corda do arpão prende no mastro do naufrágio a ≤ 25 m (`HarpoonRope.Active` depois de `WeaponPowers.AnchorHarpoon` no colisor do mastro);
  - (c) um peixe na `ArqGrill` ganha 0,25 ± 0,03 de `Cookness` em 1 s.
- [ ] Rodar `tools/qa.sh 120 "qa_reset" "island recife" "qa_tempero_riscos" "qa_resumo"` e anotar o resultado de (a) no handoff `~/tmp/claude/howtofish-design-audit/temperos/README.md` (pasta nova com `resumo:`).

### Task 1: Itens novos (ingredientes e Picareta)
**Files:** Create `Content/SpiceItems.cs`; Modify `Content/ModContent.cs` (`Register`), `Content/ModWeapons.cs` (`WeaponDef.Late`, def da picareta, `Register(..., bool late)`), `Content/IslandContent.cs` (loja da Geleira)
**Produces:**
- `enum SpiceKind : byte { Sal = 0, Glacial = 1, Pimenta = 2 }` (igual ao índice da ilha);
- `SpiceItems.Register(allItems, idTo, nameTo, Action<NetworkObject>)`, `SpiceItems.KindOf(Item) : SpiceKind?`, `SpiceItems.Spawn(SpiceKind, Vector3 pos, int count)` (só no anfitrião);
- `ModWeapons.IsPickaxe(Item) : bool`.
- [ ] Ingredientes: clone de `"Pufferfish Fin"` (Item simples), `_worth` 0, nomes Pt/En do spec, modelos `item_sal_coral`, `item_cristal_glacial` e `item_pimenta` (Task 7). Na ordem: picareta (`late: true`), depois os 3 ingredientes, logo depois dos peixes `Late`.
- [ ] Picareta: `new WeaponDef { Key = "picareta", BaseName = "Knife", Id = 245, Pt = "Picareta de Gelo", En = "Ice Pick", Cost = 2000, DmgMul = 0.1f, Late = true }`. O `Tweak` corta `_sharpnessUpgrades` para o primeiro, e a loja da Geleira ganha `"picareta"` em `Weapons`.
- [ ] QA `qa_tempero_itens`: `/spawn` de cada ID cria o item com o nome certo e `TotalWorth == 0`; os compradores da vila recusam; a picareta aparece na prateleira da Geleira a $2.000. Rodar com `tools/qa.sh`.

### Task 2: SpiceNet (broadcasts)
**Files:** Create `Content/SpiceNet.cs`
**Produces** (registro em `[HarmonyPatch(typeof(ConnectionManager), "Awake")]`, como `Progress.Network.cs`):
- cliente → anfitrião: `Hit { int Node; byte Tool }`, onde Tool é 0 soco/corpo a corpo, 1 picareta ou 2 arpão; `Use { int Fish; int Dose }` (ObjectIds); `Pick { int Node; byte Index }`;
- anfitrião → todos: `NodeState { int Node; byte Kind; Vector3 Pos; byte HitsLeft; bool Ready; byte Mask }` (Mask diz que pimentas ainda estão no pé); `Seasoning { int Fish; sbyte Kind; byte Bursts; bool Done }`; `Notice { string Text; bool Error }` (vai para o chat ou para o menu da banca, como `VillageMarket.Tell`);
- `SpiceNet.SendHit/SendUse/SendPick` (cliente) e `SpiceNet.Publish(NodeState)/Publish(Seasoning)/Tell(Player, string pt, string en, bool error)` (anfitrião). O anfitrião reenvia todos os `NodeState` a quem entra (`Player.OnStartClient`, como o `ProgressRequest`).
- [ ] QA `qa_tempero_rede`: ida e volta local de cada mensagem, com os campos iguais nos dois lados.

### Task 3: Temperar na grelha
**Files:** Create `Content/GrillSeasoning.cs`, `Content/SpiceBar.cs`; Modify `Content/VillageMarket.cs` (tirar `Frozen`)
**Interfaces:** consome `SpiceItems.KindOf`, `SpiceNet.SendUse/Publish(Seasoning)/Tell`.
**Produces:** `GrillSeasoning.TryApply(Player p, Item fish, Item dose) : bool` (anfitrião), `GrillSeasoning.Active(Item) : SpiceKind?`, `GrillSeasoning.Windows(SpiceKind) : (Vector2 enter, Vector2 exit, float slow, float bonus)`.
- [ ] Usar a dose: Postfix em `Item.PrimaryInput` para item com `SpiceItems.KindOf != null`, só para o dono. Faz um raycast da câmera até 3 m, pega o `Item` com `Creature`, e manda `Use`. O peixe precisa estar no `_items` de algum `GrillBox` (`R.Get<List<Item>>`).
- [ ] `TryApply`:
  - recusa sem gastar a dose se o peixe estiver fora da grelha, já tiver `SeasonedCatch`, já tiver `GrillSeasoning` ou não for criatura morta;
  - fora da janela de entrada, gasta a dose sem efeito e avisa;
  - dentro, destrói a dose (`DestroyItem`) e adiciona `GrillSeasoning { Kind, Grill }`.
- [ ] `GrillSeasoning`:
  - um Prefix em `Item.CookItem` multiplica `amount` pelo `slow` do tipo;
  - na Pimenta, o `FixedUpdate` dá estouros de `CookItem(+0,05..0,15)` em intervalos de 0,6–1,2 s e conta `Bursts`;
  - quando o peixe some do `_items` da grelha, avalia a saída: dentro da janela (e com `Bursts ≥ 1` na Pimenta), chama `AddBetMultiplier(bonus)` e adiciona `SeasonedCatch { Kind }`; fora, só avisa;
  - em qualquer caso publica `Seasoning { Done = true }` e se remove.
- [ ] `SpiceBar` (cliente): aparece quando o jogador segura uma dose olhando para um peixe na grelha, ou olha para um peixe com tempero em curso. É uma barra de 0 a 2 perto da mira, montada com `GameUi`, com a janela de entrada (com dose na mão) ou a de saída marcadas. Ao entrar na janela de saída, toca um chiado (`Arq_tempero_chiado`) e o peixe brilha uma vez.
- [ ] QA `qa_tempero_grelha`, um caso por linha de `Check`:
  - Sal aplicado em 0,1 e retirado em 1,0: `TotalWorth` = cru × 1,5 (curva) × 1,5 (±1);
  - Glacial em 0,2: recusado, dose gasta;
  - Pimenta retirada antes do 1º estouro: sem bônus;
  - Pimenta com 1 estouro, retirada em 1,05: ×2,5;
  - segunda dose num peixe com `SeasonedCatch`: recusada, dose mantida;
  - dose sem peixe na grelha: recusada, dose mantida;
  - peixe empurrado para fora da grelha por `AddForce` dentro da janela: recebe o bônus;
  - salvar e carregar com tempero em curso: sem erro, peixe sem bônus.

### Task 4: Recife (cabeças de coral e moreias guardiãs)
**Files:** Create `Content/SpiceNode.cs`, `Content/SpiceSpots.cs`, `Content/Guardian.cs`; Modify `Islands/ModIslands.cs` (montar os nós no `Build`)
**Produces:**
- `SpiceNode` (MonoBehaviour no visual), com `Id`, `Kind`, `HitsLeft`, `Ready`, `RespawnAt` e `Hit(Player, byte tool)` (anfitrião);
- `SpiceSpots.Coral` (3 `Vector3` no espaço local da ilha, a 6–8 m de fundo, medidos com `where` na ponte e gravados como constantes com comentário);
- `Guardian.Spawn(string spawnName, Vector3 pos, Vector3 target)` (anfitrião; `spawnName` é a chave de `GameInfo._nameToSpawnable`: `"arqmoreia"`, `"piranha"`): `Instantiate` mais `Spawn`, como o `WeaponPowers.Blast`;
- `Guardian` em si: morta, `DestroyItem(Immediate)` em 0,5 s.
- [ ] Nó do coral:
  - colisor na camada Level com tag "Level", modelo `prop_coral_brilhante` (Task 7);
  - um Postfix em `Melee.HitTarget` e outro em `PlayerPunching.HitTarget` mandam `Hit` quando o golpe é do jogador local e o alvo tem `SpiceNode`;
  - se o risco (a) da Task 0 falhou, o acerto do arpão a ≤ 3 m também conta;
  - no 6º golpe: `SpiceItems.Spawn(Sal, pos, 3)`, 2 × `Guardian.Spawn("arqmoreia", ...)` e o nó apagado até `RespawnAt = now + 600`.
- [ ] QA `qa_tempero_coral`:
  - 6 golpes pelo caminho do broadcast dão 3 Cristais de Sal e 2 moreias;
  - a moreia morta some e não aparece em `ItemManager`;
  - o 7º golpe no nó apagado não faz nada;
  - com o tempo avançado, o nó volta.

### Task 5: Geleira (pinguim fareja, monte de neve)
**Files:** Create `Content/PenguinSniff.cs`; Modify `Content/PenguinLife.cs` (Wander do domesticado: alvo do faro no lugar do dono enquanto `PenguinSniff.Target` existir)
**Interfaces:** consome `SpiceNode` (Kind Glacial, criado e apagado em tempo de execução), `ModWeapons.IsPickaxe`, `SpiceNet`.
**Produces:** `PenguinSniff` (anfitrião, por pinguim), com `Next`, `Target : Vector3?` e `Cancel()`.
- [ ] A cada 300 s, se o dono estiver a ≤ 15 m, vivo e em terra, e o pinguim não estiver seguro na mão:
  - sortear um ponto a ≤ 30 m em chão Level acima da água (raio para baixo, como o `FindWater` do `PenguinLife`);
  - o pinguim anda até lá e cisca 1,5 s;
  - nasce um `SpiceNode` Glacial (`prop_monte_neve`), que some em 120 s se ninguém cavar.
- [ ] Golpe sem picareta: `Tell("O gelo é duro demais.", "The ice is too hard.")` e nada mais. No 6º golpe de picareta: `SpiceItems.Spawn(Glacial, pos, 3)`.
- [ ] QA `qa_tempero_faro`, com tempo acelerado por um parâmetro de dev:
  - o pinguim domesticado vai ao ponto e o monte nasce;
  - 6 golpes com Knife sem picareta não rendem nada;
  - 6 de picareta rendem 3;
  - o monte some sozinho em 120 s;
  - com o dono a 20 m, não fareja; matar o dono ou segurar o pinguim no meio do faro cancela sem exceção.

### Task 6: Cemitério (névoa verde, pimenteira)
**Files:** Create `Content/GreenFog.cs`; Modify `Content/GraveyardFog.cs` (tinta verde enquanto `GreenFog.Active`), `Content/SpiceSpots.cs` (`Mast`)
**Produces:** `GreenFog.Active : bool`. Sai do relógio de rede, sem mensagem: `(TimeManager.Tick / TickRate) % 480 >= 360`. `GreenFog.Remaining : float`.
- [ ] A névoa do Cemitério puxa para verde (`#3f8f4a` no lugar de `Mist`) enquanto `Active`, com transição de 4 s.
- [ ] Pimenteira:
  - um `SpiceNode` Pimenta em `SpiceSpots.Mast` (topo do mastro do naufrágio grande, medido na ponte), com modelo `prop_pimenteira` e 3 pimentas `prop_pimenta` como `Interactable` (E), no padrão do `StallInteractable`;
  - fica visível só com `Active`;
  - cada E manda `Pick`. O anfitrião dá `SpiceItems.Spawn(Pimenta, pos, 1)` e 2 × `Guardian.Spawn("piranha", água abaixo, jogador)`, com impulso balístico até o jogador;
  - a próxima névoa repõe as 3 pimentas.
- [ ] QA `qa_tempero_pimenta`:
  - com a névoa forçada, a pimenteira aparece; fora dela, não;
  - E nas 3 pimentas dá 3 Pimentas e 6 piranhas que somem mortas;
  - a 4ª tentativa não faz nada.

### Task 7: Modelos e sons
**Files:** Create `blender/props/temperos.py` (um script por família, kit `blender/peixes/plib.py` ou `lojas_kit.py`), os `assets/models/*.htfm` listados e `assets/sounds/Arq_tempero_*.ogg`
- [ ] Modelos low poly na paleta do mod, no nível do pinguim (`blender/peixes/BRIEF.md`) e sem faces coplanares (`build/besta-audit/coplanar.py` sai 0):
  - `prop_coral_brilhante` (com glow), `prop_monte_neve` (com brilho), `prop_pimenteira`, `prop_pimenta`;
  - `item_sal_coral`, `item_cristal_glacial`, `item_pimenta`;
  - `weapon_picareta`, com o rig do Knife como o `tridente`, e `assets/anims/picareta.anim.json`.
- [ ] Sons, pelo pipeline: `tempero_chiado`, `cristal_quebra`, `gelo_cava`, `pimenta_arranca`.
- [ ] Prévias em `build/previews/temperos/*.png` para o dono aprovar antes da Task 8.

### Task 8: Temperaria ensina, versão, documentação e teste final
**Files:** Modify `Content/VillageMarket.cs`, `Content/VillageMarket.Display.cs` (menu da banca Spice), `Plugin.cs`, `README.md`, `docs/LEIA-ME-INSTALAR.txt`
- [ ] Na banca Spice sai a compra. O menu mostra:
  - sem ingrediente na mão: onde nasce, que ferramenta levar e a janela, falando da barra ("tira quando ficar verde");
  - com ingrediente na mão: a dica da grelha;
  - 3 falas por ilha, que se alternam.
  O NPC da Geleira conta do faro do pinguim; o do Cemitério, do mastro na névoa.
- [ ] `Plugin.Version = "1.2.4"`; README com a seção nova de temperos (as coletas, a tabela das janelas e que não se compra mais) e o changelog 1.2.4.
- [ ] Rodar `tools/qa.sh 900 "qa_reset" "qa_tempero_itens" "qa_tempero_rede" "qa_tempero_grelha" "qa_tempero_coral" "qa_tempero_faro" "qa_tempero_pimenta" "qa_resumo"`. Resultado esperado: `RESUMO: N passou, 0 falhou`.
- [ ] Teste online com 2 jogadores (manual, roteiro no handoff): cliente quebra o coral, cliente tempera na grelha do anfitrião, cliente colhe a pimenta. Os dois veem nó, barra e bônus iguais.
- [ ] Montar o zip como no `build.ps1` (stage + `dist/ArquipelagoPerdido-1.2.4.zip`) e conferir com SHA-256 que é igual ao instalado.
