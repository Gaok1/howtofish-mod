# Gatling do Arpão — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Modo gatling no Arpão (231): kit comprado na Oficina, montado e tirado pela tecla G, com tambor de
pré-giro e tiro automático fraco, munição em estoque de feixes comprados e sincronia online.

**Architecture:**
- **Estado e regras:** um componente `HarpoonGatling` no prefab do arpão guarda o estado por instância. Patches
  Harmony em `Weapon` e `Attachments` mudam o tiro, a munição, a recarga e o coice só quando o kit está montado.
- **Rede:** o servidor manda no "montado" e no estoque de feixes, e os broadcasts seguem o padrão de
  `HarpoonWorkshop`.
- **Arte:** entra por último, por nomes de contrato. O código roda sem ela.

**Tech Stack:** C# (BepInEx 5, Harmony, FishNet broadcasts), Unity legacy `Animation`, QA pelo DevBridge
(`tools/qa.sh`).

**Spec:** `docs/superpowers/specs/2026-12-16-arpao-gatling-design.md`

## Global Constraints
- Dano por arpãozinho: tiro do arpão × **0,16**. Cadência de 3 a **8 tiros/s** pelo giro. Spread de 0,8°.
- Giro: sobe de 0 a 1 em **0,5 s** e desce em **0,8 s**. Gira com botão direito (mira) ou esquerdo segurado.
- Kit **$35.000**, no bit 7 do `QuiverIndex`. O carregador passa a ler só o bit 6.
- Feixe: tamanho provisório **12**. Preço ajustado na Tarefa 4 para a luta da Jamanta custar **$5–8 mil**.
- Tecla **G** (`Jogo/TeclaGatling`). Montar e tirar levam ~**1,2 s**, sem atirar.
- No modo gatling não há **marca, corda, puxão, âncora, golpe em nó de tempero nem pesca**.
- O "montado" não é salvo: ao abrir o mundo, o kit volta desmontado e o tambor vazio. O estoque é salvo
  (`ArqFeixes`, por Steam ID).
- Não tocar nos arquivos do Museu, que estão em andamento por fora (`VillageMarket*`, `Progress*`, `ModContent.cs`).
  O `DevBridge.cs` só ganha `?? Gatling(a)`.

## Review Focus
- **Recarga com sobra no tambor:** apertar R com o tambor pela metade não pode gastar feixe. Só recarrega vazio.
  Teste em `qa_gatling`.
- **Cliente sem resposta do servidor:** sem resposta, a recarga não começa e o arpão não trava em "recarregando".
  `qa_gatling` confere `_isReloading == false` depois da recusa por falta de estoque.
- **Coice da sniper a 8 tiros/s:** câmera, modelo e empurrão do jogador ficam multiplicados por ≤ 0,2.
  `qa_gatling` mede o deslocamento do jogador numa rajada de 12 tiros (< 1 m).
- **Tirar o kit no meio da rajada ou da recarga:** o arpão volta ao normal com munição cheia e sem clipe preso.
  `qa_gatling` desmonta durante a recarga.
- **Carregador e gatling juntos:** sem o kit, o carregador continua com 4 arpões. Com o kit montado, o pente é de 12 e
  os clipes do carregador não brigam com os da gatling. `qa_gatling` compra os dois.

---

### Task 1: Oficina — kit no bit 7, estoque de feixes e menu

**Files:**
- Modify: `src/ArquipelagoPerdido/Content/HarpoonWorkshop.cs` (enum `Up`, `Level`/`SetLevel`, `Names`/`Costs`/`Effect`,
  menu)
- Create: `src/ArquipelagoPerdido/Content/HarpoonFeixes.cs` (estoque por jogador, save, rede)
- Modify: `src/ArquipelagoPerdido/Content/PersonalWallet.cs` (chamar Read/Write/StartWorld do estoque) e
  `PersonalWallet.Network.cs` (Register/Unregister; `/bolso` mostra feixes)
- Create: `src/ArquipelagoPerdido/Dev/DevBridge.Gatling.cs` (`Gatling(string[] a)`, `qa_gatling_compra`)

**Interfaces (produz):**
- `HarpoonWorkshop.Up.Gatling = 4`
- `HarpoonWorkshop.HasGatling(Item) : bool`
- `HarpoonFeixes.Size = 12`, `HarpoonFeixes.Price : int`
- `HarpoonFeixes.Local : int`: o estoque do jogador local, atualizado pelo servidor.
- `HarpoonFeixes.TryTake(Player) : bool` (servidor), `HarpoonFeixes.Buy(int count)` (cliente)
- `HarpoonFeixes.Register/Unregister(NetworkManager)`, `ReadSave(JObject)`, `WriteSave(JObject)`, `StartWorld(save)`

- [ ] **Teste `qa_gatling_compra`:**
  - sem o arpão na mão, comprar 1 feixe funciona: estoque +1 e saldo −`Price`;
  - comprar 5 feixes: estoque +5 e saldo −5×`Price`;
  - sem saldo, a compra é recusada sem mudar nada;
  - com o arpão, comprar o kit leva `Level(Gatling)` a 1 e cobra $35.000;
  - uma segunda compra do kit não cobra;
  - com o carregador já comprado, `HasMag` continua `true` e o `QuiverIndex` tem os bits 6 e 7.
- [ ] Rodar `tools/qa.sh 200 "qa_reset" "qa_gatling_compra" "qa_oficina" "qa_resumo"`. Antes de implementar, espera-se
  FALHA (comando desconhecido).
- [ ] **Implementar.**
  - `Level`: Carregador e Gatling são 1 bit cada (bits 6 e 7).
  - Opções novas do menu: o kit, pelo laço do enum, e "Feixe de arpões ×1" e "×5". O corpo do menu mostra o estoque.
  - Estoque: `Dictionary<ulong,int>` no servidor, com broadcasts `FeixeRequest{Count}` e
    `FeixeUpdate{Stock,Text,Error}`. Count 0 é só consulta, feita no `InitializePlayer` local.
- [ ] Rodar de novo: tudo OK, e o `qa_oficina` continua OK (o `q == 63` vale).

### Task 2: Modo gatling — montar, girar, atirar e recarregar com feixe

**Files:**
- Create: `src/ArquipelagoPerdido/Content/HarpoonGatling.cs` (componente, entrada, giro, patches de tiro, recarga e
  coice)
- Create: `src/ArquipelagoPerdido/Content/HarpoonGatling.Net.cs` (`Toggle`, `State`, `Spin`, `Feed`, `FeedReply` e a
  lista para quem entra)
- Modify: `src/ArquipelagoPerdido/Content/ModWeapons.cs` (`AddComponent<HarpoonGatling>` no prefab do arpão)
- Modify: `src/ArquipelagoPerdido/Content/HarpoonWorkshop.cs` (`P_MagSize`: montado → `HarpoonFeixes.Size`)
- Modify: `src/ArquipelagoPerdido/Content/HarpoonMag.cs` (montado → não troca clipe)
- Modify: `src/ArquipelagoPerdido/Plugin.cs` (`TeclaGatling`, padrão "G")
- Test: `qa_gatling` em `DevBridge.Gatling.cs`

**Interfaces (produz):**
- `HarpoonGatling.IsMounted(Item) : bool`, `HarpoonGatling.Of(Item) : HarpoonGatling`
- `bool Mounted`, `bool Busy`, `float Spin` (0..1)
- `HarpoonGatling.TestToggle()`, `HarpoonGatling.TestSpin(bool)`: QA pelo caminho de rede.
- `const float DmgMul = 0.16f, MinRate = 3f, MaxRate = 8f, SpinUp = 0.5f, SpinDown = 0.8f, MountTime = 1.2f, Spread = 0.8f`

- [ ] **Teste `qa_gatling`:**
  - sem o kit, G recusa;
  - com o kit, G monta: `Busy` por ~1,2 s e depois `Mounted`, com `Ammo == 0`;
  - recarregar com estoque 0 é recusado, `_isReloading == false` e nada se gasta;
  - com estoque 3, a recarga gasta 1 (estoque 2) e deixa `Ammo == 12`;
  - R com o tambor cheio ou pela metade não gasta;
  - `TestSpin(true)` por 0,6 s leva `Spin ≥ 0,95`;
  - uma rajada de 12 tiros leva ≤ 1,9 s, sai `Ammo == 0`, e o jogador se move < 1 m;
  - o dano por tiro é ≈ 0,16 × o do arpão desmontado (pelo `GetShotDamage`);
  - G desmonta: o arpão volta com `_fullAuto`, `_timeBetweenShots` e `_spread` originais, `Ammo == AmmoPerMag` e o
    pente de 4 com o carregador;
  - desmontar no meio da recarga não deixa clipe preso.
- [ ] Rodar `tools/qa.sh 300 "qa_reset" "qa_gatling" "qa_resumo"`. Antes de implementar, espera-se FALHA.
- [ ] **Implementar.**
  - **Entrada (dono):** G com o arpão na mão, sem menu nem chat.
  - **Montagem:** o servidor valida e manda `State` a todos. O cliente guarda os estados de itens que ainda não
    apareceram.
  - **Giro e cadência:**
    - o giro é simulado localmente;
    - o dono manda só as transições, e o servidor repassa aos outros;
    - `_timeBetweenShots = 1/lerp(MinRate,MaxRate,Spin)` e `_fullAuto = true`;
    - `_recoilKnockback`, `ScreenRecoilAmount`, `ModelRecoil*` e `WeaponRecoilMulti` ficam × 0,15.
  - **Efeitos de tiro:** o `AfterShootEffects` é substituído (sem a sequência da trava da sniper nem o clipe `Fire`)
    por um coice leve e pelo som `arpao_manivela` limitado a 1 a cada 0,25 s. O `GetFireSoundVolumeMultiplier`
    fica × 0,55.
  - **Recarga:**
    - um prefixo em `LocalReload` pede `Feed` ao servidor, que chama `HarpoonFeixes.TryTake`;
    - o OK libera um único `LocalReload`;
    - a recarga só acontece com `Ammo == 0`.
  - **Bloqueio:** o `Shoot` fica bloqueado enquanto `Busy`.

### Task 3: Desligar os poderes do arpão no modo gatling e o arpãozinho visual

**Files:**
- Modify: `src/ArquipelagoPerdido/Content/WeaponPowers.cs`:
  - `TrackSource` marca `ProjectileSource.Gatling`;
  - `OnCreatureHit`, `OnProjectileHit`, `OnHitScan` e `OnProjectileWater` pulam marca, puxão, âncora e pesca;
  - o visual usa a escala menor.
- Modify: `src/ArquipelagoPerdido/Content/ProjectileVisuals.cs` (`Harpoon(Vector3 from, Vector3 to, float scale = 1f)`)

- [ ] **Teste `qa_gatling_poderes`:**
  - tiro montado num tubarão de teste: ele **não** fica com `HarpoonMark` e não é puxado;
  - tiro no mar aberto a 20 m: nunca fisga em 30 tiros;
  - tiro no chão: `HarpoonRope` sem âncora;
  - desmontado, o mesmo tubarão é marcado.
- [ ] Rodar `tools/qa.sh 300 "qa_reset" "qa_gatling_poderes" "qa_arpao" "qa_resumo"`: OK.

### Task 4: Calibrar o preço do feixe na Jamanta

**Files:**
- Modify: `DevBridge.Gatling.cs` (`qa_gatling_jamanta`)
- Modify: `HarpoonFeixes.Price`

- [ ] `qa_gatling_jamanta` chama a Jamanta, lê a vida máxima e o dano real de um arpãozinho e calcula os feixes
  por luta com ~60% de acerto. Ele loga e grava o preço sugerido: 6.500 / feixes, arredondado em $50.
- [ ] Fixar `Price` e rodar o `qa_gatling_compra` de novo.

### Task 5: Arte — rodada de produção do Astra e integração

**Depende da escolha do usuário entre os conceitos da rodada 2** (`build/previews/gatling2/comparacao.png`).

**Files:**
- Create: `blender/weapons/BRIEF_gatling_producao.md`. O contrato:
  - peças `weapon_arpao_gat_*` no `weapon_arpao.htfm`;
  - ossos criados pelo mod (`GatKit` sob `Gun`; `GatTambor` e `GatManivela` sob `GatKit`) e o osso `MagCaixa` para a
    caixa sair;
  - marcadores `M_gat_tambor`, `M_gat_manivela` e `M_gat_punho`;
  - clipes `GatMount`, `GatMountMag`, `GatUnmount`, `GatUnmountMag` e `GatReload` em `assets/anims/arpao.anim.json`,
    com sons e eventos.
- Modify: `ModWeapons.ApplyRigged` (`Optional` aceita `weapon_arpao_gat_`) e `HarpoonMag.AddBone` (ossos novos)
- Create: `src/ArquipelagoPerdido/Content/HarpoonGatling.Visual.cs`:
  - peças ligadas por instância;
  - tambor e manivela girando pelo giro (pivô dos marcadores);
  - `l_IK` no punho;
  - clipes trocados.

- [ ] Rodar `qa_gatling` com fotos de primeira pessoa (montando, girando, recarregando) e de terceira pessoa de um
  segundo ângulo. Olhar as fotos.
- [ ] Rodar `zfight.py` limpo no `weapon_arpao.htfm`.

### Task 6: README e entrega

- [ ] Fazer a seção "Gatling do Arpão" no README: compra, tecla G, pré-giro, feixes, o que não faz (marca, corda,
  pesca) e o preço.
- [ ] Compilar, instalar, rodar o QA completo do arpão (`qa_oficina`, `qa_arpao`, `qa_gatling*`) e restaurar a
  config e o `user.reg`.
