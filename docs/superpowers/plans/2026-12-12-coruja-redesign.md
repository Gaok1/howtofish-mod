# Coruja-das-Neves redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Coruja (214) voa com cérebro próprio, tem pose procedural de coruja, ataques sem marcação no chão, gelo novo e sons próprios.

**Architecture:**
- **Servidor:** `CorujaBrain` move o corpo cinemático o tempo todo, menos na chegada ao ninho, e escreve o modo da pose em `_animState`.
- **Cliente:** `CorujaPose` (todo cliente) lê esse modo e a velocidade e posa os 10 ossos. `OwlFx` (todo cliente) desenha os eventos 2010–2050 e a nevasca.
- **Som:** `boss_sfx.json` liga os eventos aos sons. Prefixos calam o albatroz.

**Tech Stack:** Unity 6 Mono, BepInEx 5 + HarmonyX, FishNet; teste por DevBridge (`qa_luta coruja`, `qa_trailer coruja`) na cópia `tmp/boss-qa-game`.

**Spec:** `docs/superpowers/specs/2026-12-12-coruja-redesign-design.md`

## Global Constraints

- Versão 1.1.5. Nunca instalar no jogo do usuário. Compilar com `dotnet build -c Release` e testar com `tmp/boss-qa-game/redeploy.ps1` e `run-qa.sh`.
- Mesmo dano, alcance e recarga da 1.1.4:
  - Rasante: 40, faixa de 40 m × 3,5 m de meia-largura, 34 m/s.
  - Estalactite: 22, raio 2,2 m.
  - Grito: 16 m com linha de visão; lento 3,5 s (fase 2: 4,5 s); fase 2 também dá 10 de dano.
  - Garras: 15 a 2,5 m.
- Nenhum círculo, faixa ou sombra no chão antes de um ataque. Rastro e geada depois do golpe podem.
- Nenhum som `Albatross*` toca para a 214.

## Review Focus

- **Alvo some no meio do ataque** (morre ou entra sob teto). Ela desiste e volta a voar sem travar; o `qa_luta` mata o alvo durante as Garras.
- **Penhasco de gelo da Geleira no caminho.** A altura segue o chão adiante, então ela sobe por cima e não atravessa. No QA: `DryClip`, o tempo com o corpo dentro do nível, < 0,5 s.
- **Cliente sem o cérebro** (convidado). A pose só usa `_animState`, a posição e os eventos. No QA: a pose roda no host com o cérebro desligado do caminho, sem ler nada do cérebro.
- **Morte no meio da troca de fase.** A imortalidade é desligada em `OnDestroy`, como já era.
- **Animator desligado não volta a mexer os ossos.** No QA: os ossos mudam de rotação entre dois quadros só com a pose.

---

### Task 1: Pose procedural (`Content/CorujaPose.cs`, novo)

**Interfaces:**
- **Produz:**
  - `CorujaPose.Attach(Creature c)`, para todo cliente;
  - `public static int Frames` (contador para teste);
  - `public Transform Head`, `public float Look` (graus entre o bico e o alvo);
  - `public static void Lock(Creature boss, Vector3 near, float secs)` (cabeça trava no jogador mais perto de `near`);
  - `public static void Puff(Creature boss, float secs)` (peito estufa, bico abre).
- **Consome:** `_animState` (1 voo, 2 mergulho, 3 pairar, 4 subir, 5 grito, 6 garras, 7 giro).

- [ ] Ler os bindposes da malha, desligar o `Animator` e posar em `LateUpdate`. O cálculo está na seção "Decisões técnicas" da spec.
- [ ] Ligar em `P_BossCue` (`WeaponPowers.cs`) ao lado de `OwlNoShove.Attach`.
- [ ] Prefixos `Albatross.MakeNoise` e `Albatross.OnAnimStateChange`: retornam false para a 214.
- [ ] Verificar: `qa_luta coruja` registra `Frames` > 0, ossos mexendo e foto da pose (asas, cabeça).

### Task 2: Cérebro de voo e ataques (`Content/CorujaBrain.cs`, reescrito)

**Interfaces:**
- **Produz:**
  - os contadores atuais (`Swoops`, `Rains`, `Icicles`, `Screams`, `Claws`, `Grabs`, `Phase2`, `Hits`);
  - os novos `Glides`, `MaxSpeed`, `Stalls`, `DryClip`;
  - `Force`, como hoje.
- **Consome:** `BossFx.Send` com os códigos 2010–2050. O formato `a`/`b` é o mesmo de hoje, mais o 2060 (alerta das Garras, com `a` = alvo).

- [ ] Voo próprio depois da chegada: órbita suave, altura pelo terreno à frente, curva com inclinação e herança de velocidade na troca.
- [ ] Ataques com as mesmas regras de dano, entrada e saída em curva (sem `Step` reto teleguiado) e `_animState` coerente.
- [ ] Prefixos `UpdateMovement`/`FindTarget` seguram o albatroz sempre que o cérebro controla.
- [ ] Verificar: `qa_luta coruja` passa e registra `MaxSpeed` ≥ 14, `Stalls` = 0 e `DryClip` < 0,5 s.

### Task 3: Gelo e eventos sem marca (`Content/OwlFx.cs`, novo; `BossFx.More.cs`; `Vfx.cs`)

**Interfaces:**
- **Produz:** `Vfx.Spike(Vector3 ground, float height, float width, float life, Vector2 uv)` (espinho de gelo que brota e some) e `OwlFx.Blizzard(Creature boss)`.
- **Consome:** `CorujaPose.Lock` e `CorujaPose.Puff`.

- [ ] Trocar os casos 2010–2050 de `BossFx.More.cs` por chamadas de `OwlFx`, sem `Warn`/`Strip`/`ShadowRun`.
- [ ] Estalactite que se forma no céu, farelo de neve, queda com rastro, estilhaço, geada e quebra depois de 6 s.
- [ ] Grito com vapor no bico, onda de geada, espinhos e crosta de gelo em quem foi pego.
- [ ] Fase 2: `OwlFx.Blizzard` com fog alto (posfixo em `ShaderManager.SetFog` guarda o valor do jogo e restaura no
  fim), neve soprada e laço `nevasca`; pausa debaixo d'água. Garras com peso maior e grito-alerta 2060 ~1 s antes.
- [ ] Verificar: fotos do QA (`luta_chuva`, `luta_grito`) sem círculo no chão, e o contador de `Warn` da Coruja = 0.

### Task 4: Sons

- [ ] Buscar e baixar com `tools/sons.py`:
  - `coruja_pio`
  - `coruja_alerta`
  - `coruja_asas` (macio)
  - `coruja_dor`
  - `gelo_forma`
  - `gelo_assobio`
  - `gelo_onda`
  - `nevasca`
- [ ] Normalizar para `assets/sounds`, registrar em `boss_sfx.json` (cues 2010–2060, `novos`, `loops`) e tirar todo `Albatross*` e `chefe_aviso` da Coruja.
- [ ] Pio parado por timer próprio de 6 a 11 s no cliente (`CorujaPose`).
- [ ] Montar `assets/sounds_cand/escolher.html` com os candidatos novos.
- [ ] Verificar: log do QA sem `Albatross` tocado para a 214, e os arquivos novos carregados por `ModSounds`.

### Task 5: QA, trailer e docs

- [ ] `DevBridge.Qa.cs`, parte da Coruja: checagens novas (pose, voo, sem marca). `DevBridge.Rec.cs`: tomadas da Coruja com GIF.
- [ ] Rodar `qa_luta coruja` até tudo PASSOU. Gravar o `qa_trailer coruja` e mandar sneak peeks.
- [ ] README ("Coruja: como lutar"), `docs/boss_fights.md` §4 (nota 1.1.5) e memória `boss-no-ground-markers` (a Coruja também ficou sem marca).
