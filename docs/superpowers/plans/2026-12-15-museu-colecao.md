# Museu como coleção — plano

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** a vitrine do Museu de troféus mostra só as espécies da ilha já vendidas (e o chefe só depois de derrotado), com todos os peixes da ilha, igual para todos os jogadores.

**Architecture:** um parcial novo `VillageMarket.Museum.cs` guarda o estado da coleção (registro do anfitrião + máscara recebida pelos clientes), a mensagem de rede e a montagem das prateleiras. As peças nascem todas na montagem e são ligadas/desligadas quando um contador de versão muda (venda de espécie nova, progresso de chefe, mundo novo, máscara recebida).

**Tech Stack:** C# (BepInEx/Harmony), FishNet broadcasts, testes de jogo pela ponte do DevBridge (`tools/qa.sh`).

**Spec:** `docs/superpowers/specs/2026-12-15-museu-colecao-design.md`

## Global Constraints

- Sem commit: o usuário pede quando quiser.
- Textos do Museu em português, como os de hoje.
- Build: `dotnet` do nix (memória `linux-build-qa-zip`), Release, `-p:GameDir=...`.

## Review Focus

- Cliente que entra com a ilha já carregada: a vitrine tem de se refazer quando a máscara chega (versão muda).
- Chefe morto com a ilha carregada: a peça do chefe acende sem recarregar a ilha (Progress avisa o Museu).
- Peça que nunca é destruída: o contorno da banca guarda as referências (`_modelsToOutline`).
- Ilha com 13 espécies (Cemitério, 2 minichefes) cabe nas vagas.
- Venda de peixe já registrado não manda mensagem de rede.

---

### Task 1: estado da coleção, rede e texto

**Files:**
- Create: `src/ArquipelagoPerdido/Content/VillageMarket.Museum.cs`
- Modify: `src/ArquipelagoPerdido/Content/VillageMarket.Save.cs` (`Record`, `StartWorld`, `Exhibit`)
- Modify: `src/ArquipelagoPerdido/Content/VillageMarket.cs` (`Register`/`Unregister`)
- Modify: `src/ArquipelagoPerdido/Content/Progress.cs` (`MarkKilled`), `Progress.Network.cs` (`ReceiveUpdate`)

**Interfaces (produz):**
- `internal static bool Collected(CreatureDef c)`: chefe (`BossType.Boss`) → `Progress.Killed((byte)c.Id)`; resto → anfitrião `records.ContainsKey`, cliente bit `c.Id - 200` da máscara recebida.
- `internal static int MuseumVersion` e `internal static void MuseumChanged()`.
- `internal static long MuseumMask()` (anfitrião, bits de `records`).
- broadcasts `MuseumRequest { int Unused }` (cliente → anfitrião, no `Player.InitializePlayer` do jogador local) e `MuseumUpdate { long Mask }` (anfitrião → um ou todos).
- `internal string Exhibit()` começa com `Coleção: N de M` (M = espécies da ilha em `ModContent.Creatures`).

- [ ] Implementar; `Record` chama `MuseumChanged()` + manda a todos só quando a espécie é nova; `StartWorld`, `MarkKilled` e `ReceiveUpdate` chamam `MuseumChanged()`.
- [ ] Build Release: `0 Erro(s)`.

### Task 2: prateleiras e teste de jogo

**Files:**
- Modify: `src/ArquipelagoPerdido/Content/VillageMarket.Display.cs` (`Stock`: troca o bloco do Museu por `MuseumShelves(b)`; `LateUpdate`: refaz quando `MuseumVersion` muda)
- Create: `src/ArquipelagoPerdido/Dev/DevBridge.Museu.cs` (`qa_museu`), ligar em `DevBridge.Qa.cs`

**Interfaces (produz):** `internal IReadOnlyList<(CreatureDef fish, GameObject piece)> MuseumPieces`; `internal static void DevRecord(byte id, float kg)` / `DevForget(byte id)` para o teste.

Vagas: chefe `gun_10` (1,15); minichefes `gun_5`, `gun_9` (0,86); comuns por `Worth` crescente em `gun_1, gun_6, gun_2, gun_7, gun_3, gun_8, gun_4, gun_9` (as livres, 0,6) e depois `att_1..att_6, upg_sharp, upg_ammo` (0,42); vagas do balcão que sobram ganham o pote dourado "Troféu".

- [ ] `qa_museu` (no Recife):
  - `Ok(pieces.Count == espécies da ilha)` e ids 205–209, 237, 238 presentes;
  - para cada peça: `piece.activeSelf == Collected(fish)`;
  - peça da Jamanta: `activeSelf == Progress.Killed(204)`;
  - `DevForget(200)` → um frame → peça 200 apagada e bit 200 fora de `MuseumMask()`; `DevRecord(200, 5)` → um frame → peça acesa, bit presente; restaura o estado de antes;
  - `Exhibit()` começa com `Coleção: `;
  - `FreeCam` de frente para o expositor (`museu.png`).
- [ ] Build, instalar (jogo fechado), `tools/qa.sh 180 "qa_reset" "qa_museu" "qa_resumo"`: `RESUMO: N passou, 0 falhou`; olhar `museu.png`.
- [ ] Refazer o zip 1.2.4.
