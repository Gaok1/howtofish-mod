# Coruja leva o corpo pro ninho — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
> Execução: nativa (o agente principal escreve o C#; `memory/fable-models-claude-codes.md`).

**Goal:** Rasante que mata agarra o `DeadPlayer`, voa fluido até o ninho e larga lá; dano da Coruja 2x.

**Architecture:** Tudo no servidor dentro do `CorujaBrain` (corrotina nova `Carry`), com um ajudante `OwlCarry` que
segura o ragdoll por velocidade (como o `Item` faz com `BirdHolder`). A pose nova (modo 8) e o evento de largar
(2043) rodam em todo cliente. Um prefixo em `BossManager.OnPlayerCountChange` adia o fim da luta enquanto ela
carrega.

**Tech Stack:** C# net472, BepInEx + Harmony, FishNet (jogo How to Fish), Unity physics.

**Spec:** `docs/superpowers/specs/2026-12-13-coruja-leva-corpo-design.md`

## Global Constraints
- Versão 1.1.6. Nunca `build.ps1`; compilar numa cópia privada (`tmp/coruja-build`) e instalar só em `tmp/boss-qa-game`.
- Outra sessão edita a 1.1.6 (apostas: MoneyMenu, PersonalWallet*, StallMenu). Não tocar nesses arquivos.
- Sem marcação no chão (`memory/boss-no-ground-markers.md`).
- Dano: Rasante 80, Estalactite 44, Grito 20, Garras 30.
- Sem commit (o usuário não pediu).

## Review Focus
- O dono do corpo é cliente remoto: o corpo tem que ser simulado pelo servidor durante o voo (`StartSimulateLocal`).
- Limite de velocidade do item (`GameInfo.MaxItemVel`, e `_maxVel` dos membros) mais baixo que o voo: o corpo ficaria
  para trás. Medir no jogo e levantar só enquanto carrega.
- Último vivo morre: o chefe não pode sumir antes de largar; e tem que sumir depois (nada de chefe preso sem ninguém).
- Chefe morre / corpo some / jogador pega o corpo no meio do voo: soltar e restaurar limites, sem exceção no log.
- Troca de fase (50%) durante o voo: esperar largar.

---

### Task 1: Dano 2x e versão
**Files:** `src/ArquipelagoPerdido/Content/CorujaBrain.cs:41-44`, `src/ArquipelagoPerdido/Plugin.cs:16` (só se ainda 1.1.5).
- [ ] `SwoopDmg = 80, IcicleDmg = 44, ScreamDmg = 20, ClawDmg = 30`; comentário diz "1.1.6: dano 2x".

### Task 2: `OwlCarry` (segurar o ragdoll)
**Files:** Create `src/ArquipelagoPerdido/Content/OwlCarry.cs`.
**Produces:**
- `sealed class OwlCarry { OwlCarry(DeadPlayer body); DeadPlayer Body; bool Alive; float Lag; void Step(Vector3 grip, Quaternion owlRot, float strength); void Release(Vector3 vel); }`
- `static bool OwlCarry.Carried(Item it)`; Harmony postfix `RigidbodySync.SetMaxVel` → `maxLinearVelocity = 80` no corpo e membros carregados.
- [ ] `Step`: se `!RigidbodySync.IsSimulatedLocal` → `StartSimulateLocal()`; `Rig.linearVelocity = (grip - Rig.position) * 25 * strength + ownerVel*(1-strength)`; rotação por `DazedUtils.GetAngularVelocityToTarget` para "deitado, de bruços, na direção do voo"; `Lag = |grip - Rig.position|`.
- [ ] `Alive` = corpo existe, não destruindo, sem `Holder`, jogador com vida 0.
- [ ] `Release`: tira do conjunto, restaura `maxLinearVelocity` dos membros (valor lido no começo), dá `vel` ao corpo.

### Task 3: Cérebro — agarrar, voar, largar, segurar o fim
**Files:** `src/ArquipelagoPerdido/Content/CorujaBrain.cs`.
**Consumes:** `OwlCarry`, `CorujaPose.Talons(Creature)` (Task 4), `BossFx.CorNinho` (Task 4).
**Produces:** contadores `Snatches, Drops, FlyAways`, `MaxCarryLag`, `LastDropDist`; `bool HoldsEnd`; `static Vector3? Nest()`.
- [ ] No laço da passada: guardar atingidos; se algum tem `Dying.DeadPlayer` (servidor) e `Nest()` existe → `_carry = new OwlCarry(...)`, `BossFx.Send(CorPegou)`, termina a passada levando o corpo (força cresce 0→1 em 0,25 s) e sai para `Carry`.
- [ ] `Carry()`: sobe em arco 1 s (modo 8); `Fly` com aceleração 14 até 14 m acima do ninho a 20 m/s seguindo `TopAhead`; perto (≤ 9 m no plano) desce pairando até 3 m do chão do ninho (modo 3); solta, `CorNinho` + `CorujaPose.Puff`; paira 1,3 s. Limite 20 s. Corpo inválido → solta e segue.
- [ ] Depois de largar: ninguém vivo → sobe/afasta 4 s (modo 4) e `_boss.DestroyItem(0)`; senão volta à luta.
- [ ] `HoldsEnd` = rasante acertou alguém há < 0,8 s ou carregando ou indo embora. Prefixo em `BossManager.OnPlayerCountChange`: se chefe é 214 com `HoldsEnd` e `AlivePlayers.Count <= 0` → marca `_endPending` e pula. No `FixedUpdate`: `_endPending && !HoldsEnd && AlivePlayers.Count <= 0` → `DestroyItem(0)`.
- [ ] Troca de fase só quando não carrega; `OnDestroy` solta o corpo.

### Task 4: Pose "carregando" e evento do ninho
**Files:** `Content/CorujaPose.cs`, `Content/BossFx.More.cs`, `Content/OwlFx.cs`.
- [ ] Modo 8: batida forte (hz 2.4, amp 42), corpo inclinado (pitch -24), garras para baixo (foot -40), cabeça para a frente; som de asa como no 3/4.
- [ ] `public static Vector3 CorujaPose.Talons(Creature c)`: meio dos ossos foot r/l, um pouco abaixo; sem pose → `Center - up*1.5`.
- [ ] `BossFx.CorNinho = 2043` → `OwlNest(a)`: pio alto (`coruja_pio` 1.4, Long) + penas.

### Task 5: Teste `qa_leva` e prévia
**Files:** `Dev/DevBridge.QaChefes.cs` (+ case em `DevBridge.Qa.cs`).
- [ ] Loga `GameInfo.MaxItemVel` e os rigs do `DeadPlayer`; chama a coruja, campo aberto, vida 1, sem godmode, força rasante com jogador parado.
- [ ] Ok: morreu; `Snatches` subiu; chefe vivo enquanto carrega; `MaxCarryLag < 2,5 m`; `LastDropDist < 4 m`; chefe sumiu depois (sem morrer); jogador renasce.
- [ ] Grava tomada (`Rec`) seguindo coruja+corpo; folha de contatos (`sheet.py`) e mp4 de prévia em `dist/`.
- [ ] Rodar: compila em `tmp/coruja-build`, instala na QA, `run-qa.sh 200 "qa_leva"`; todos Ok, log sem exceção.
