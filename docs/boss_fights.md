# Lutas de chefe · Arquipélago Perdido

> **Estado da implementação (12/12/2026)**
> - Jamanta (204): implementada em `Content/JamantaBrain.cs` (servidor) e `Content/BossFx.cs` (clientes). Tem
>   Tempestade, Mergulho-Trovão com impacto, Descarga, raio solto e troca de fase. Teste `qa_luta jamanta`: 15/15.
> - Ajustes em relação a este texto:
>   - Descarga com raio de 13 m, e dispara de imediato com alguém a menos de 18 m do centro (o corpo tem 24 m).
>   - Mergulho permitido fora d'água.
>   - Explosão do mergulho com dano próprio (área + empurrão + barco), sem `ServerExplode`.
>   - Círculos de aviso sem emissão: com brilho, estouravam o bloom perto da câmera.
> - Falta: minichefes.
>
> **Coruja e Megalodon (12/12/2026, entram na 1.0.8)**
> - Coruja (214): `Content/CorujaBrain.cs`. Rasante, Chuva de Estalactites, Grito Gélido, Garras (fase 2) e troca de
>   fase. Teste `qa_luta coruja`: 18/18. Megalodon (225): `Content/MegalodonBrain.cs`. Cerco com barbatana, Bote,
>   Mordida que arrasta, Rugido e Fúria. Teste `qa_luta megalodon`: 27/27. Jamanta depois das mudanças: 20/20.
> - Lado cliente em `Content/BossFx.More.cs`; forças no jogador em `Content/BossForces.cs`; efeitos por código
>   (raio ramificado, clarão, anel, estilhaços, rastro) em `Content/Vfx.cs`.
> - Diferenças em relação a este texto:
>   - **Empurrão e arrasto são locais.** `RPCKnockback` e a força do `HitPlayer` não movem jogador vivo (o `Move` do
>     jogo corta a velocidade horizontal todo quadro). O servidor manda o evento 1900 (empurrão) ou 3021 (mordida) e o
>     cliente do jogador atingido aplica em si mesmo depois do `Move`.
>   - Estalactites com dano em área na queda (sem projétil do jogo, que desenharia cocô e decalque); a estalactite
>     cravada é só visual, sem colisão.
>   - Coruja usa os estados de animação do albatroz (`_animState`), não os clipes de osso de `boss_214`. O cocô do
>     albatroz fica desligado nela, e o corpo dela não empurra o jogador (carregava 30 m no rasante).
>   - Megalodon só ataca de perto (40 m); a Mordida só sai com água funda no caminho (as ilhas têm plataforma rasa
>     em volta), então perto da ilha ele usa o Bote, que cai na praia e o deixa encalhado se debatendo.
>   - Rugido invoca a Piranha do jogo (vale $4), não a Piranha-Esqueleto ($650), para não virar fonte de dinheiro.
>   - Recargas no ritmo afinado da Jamanta (~6,5 s entre ataques; 4,5 s na fase 2).
> - Não testado: online com dois jogadores (eventos e forças no cliente convidado) e equilíbrio de dano em partida real.

Especificação para implementar as lutas da **Jamanta-Trovão (204)**, **Coruja-das-Neves (214)** e **Megalodon (225)**,
mais ataques simples dos quatro minichefes. Feita lendo o código do jogo (`decomp/acs/*.cs`) e os valores dos prefabs
(`decomp/dump/items.txt`). Tudo aqui usa só mecânicas e RPCs que o jogo já tem (regra do `docs/DESIGN.md`: nada de
mensagem de rede nova).

Arquivos que acompanham este documento:

| O quê | Onde |
|---|---|
| Clipes/curvas de ataque | `assets/anims/boss_204.anim.json`, `boss_214.anim.json`, `boss_225.anim.json` |
| Modelos de efeito | `assets/models/fx_*.htfm` (13 arquivos, tabela na seção 7) |
| SFX por evento + sons a produzir | `assets/anims/boss_sfx.json` (seção 7.1) |
| Storyboards | `build/previews/boss_fights_jamanta.png`, `_coruja.png`, `_megalodon.png`, `_minis.png` |
| Folha dos efeitos | `build/previews/fx_boss.png` |
| Scripts | `blender/bosses/bosslib.py`, `fx.py`, `anims.py`, `storyboard.py`, `sfx.py` |

Nos storyboards cada **linha** é um ataque e as colunas são **aviso → golpe → recuperação**. O boneco laranja tem 1,8 m.

---

## 1. Como o jogo faz (o padrão a seguir)

### 1.1 Estrutura de um chefe

- Todo chefe é um `Creature` com `_bossType` (`BossType.Mini` ou `Boss`). Em `Creature.OnStartClient`, se
  `_bossType != None` e tem vida, chama `BossManager.InitializeBossFight(this)`: liga a barra de vida
  (`PlayerUI.ToggleBossUI`), a música (`BossFight1` para Boss, `BossFightMini` para Mini) e, no servidor, grava
  `_bossMaxHp` e o tick de início. O chefe some sozinho depois de `_bossTimeInSeconds` (`BossManager.TickUpdate`
  → `Boss.DestroyItem(0)`); Manta e Blue Shark têm 180 s, Albatross 300 s.
- Vida e dano escalam com jogadores: `BossManager.GetBossMaxHp(maxHp, 0.5)` (+50% por jogador extra) e
  `BossManager.GetBossDamage(base, 0.2)` (+20% por jogador extra). **Todo dano de chefe passa por `GetBossDamage`.**
- **Fases:** `OnHealthChange(prev, next, asServer)` compara `next / BossManager.BossMaxHp <= 0.5`
  (`BowheadWhale`, `Spidercrab`, `Pufferfish`, `Piranha`). Na troca o servidor liga
  `BossManager.ToggleImmortal(true)`, roda uma animação de ~3 s (`BowheadWhale.Animate`: flutua com
  `_animUpVel`, gira com `_animAngVel`) e desliga a imortalidade. Enquanto `BossManager.IsImmortal`,
  `Creature.LocalHit` e `ServerChangeHp` ignoram dano.
- **Morte e troféu:** flutua girando 1,5–6 s, depois `BossManager.SpawnBossTrophy(_spawnOnDeath, _meat, pos)` e
  `Despawn`. Em `OnStopClient` com `IsDead`: `BossManager.BossExplosion(pos)` (VFX `BossDeath`, tremor, sangue).
- **Quem simula:** `RigidbodySync`. Para `BossType.Boss` (e Mini vivo) o cliente é recusado em
  `StartSimulateLocal`, então **o servidor simula a física do chefe** e os clientes ficam cinemáticos
  (`Creature.OnStartClient` → `_rigSync.SetKinematic(true)`) recebendo posição/rotação do corpo e das juntas extras
  (`_extraHinges`). Toda IA roda atrás de `IsServerInitialized` ou `_rigSync.IsSimulatedLocal`.

### 1.2 Alvo

- `AttackingFish.FindTarget` / `SetNewTarget(random)`: `PlayerManager.GetNearestAlivePlayer(pos)` ou
  `GetRandomAlivePlayer()`, renovado a cada `_setNewTargetDelay` (4–5 s).
- `Albatross.FindTarget`: a cada 8–12 s (`_attackIntervalMinMax`) pega `PlayerManager.GetVisiblePlayer(pos)`
  (raycast em `GameInfo.LevelLayer`; quem está sob teto não é alvo).
- Sem jogador vivo o chefe é removido (`AttackingFish.OnPlayerAmountChange`, `BossManager.OnPlayerCountChange`).

### 1.3 Ataques que já existem

| Mecânica | Onde | Como |
|---|---|---|
| Investida/bote | `AttackingFish.AttackTarget` | soma velocidade na direção do alvo (`_towardsPlayerForce`, Blue Shark 24, Manta 50) a cada batida; com `_jumpOnWater` salta da água |
| Dano por contato | `AttackingFish.OnCollision` → `DamageOnCollision` | `Server.Instance.HitPlayer(player, GetBossDamage(_onHitDamage), vel * GameInfo.PlayerDeathForceMultiFromCreature, pos, 3)`; intervalo `_timeBetweenDamage` |
| Salto + planar | `Manta.Jump` / `Glide` | `_rig.linearVelocity = up * _flyForce (28)` (×1,5 saindo da água), depois plana até o alvo; estado em `_syncedCurState` (SyncVar byte) |
| Nadar em círculo | `Manta.Swim` | orbita o alvo entre `_swimDistanceSqr` (200) e `_maxSwimDistanceSqr` (260), por 3,5–7 s, depois salta |
| Salto com explosão | `BowheadWhale.Fly` / `SetFlying` / `OnLanded` | sobe, cai mirando o alvo, `ExplosionManager.ServerExplode(this, _info)`; fase 2 encadeia 3 saltos |
| Projéteis | `BowheadWhale.ShootLava`, `Albatross.Poop` | `ProjectileManager.Instance.AddProjectile(Player.LocalPlayer, info, isLocal: true, pos, vel, 0, 0, fromNpc: true)` |
| Poça de dano | `BowheadWhale.AddLavaPool` / `CheckLavaPools`, `Pufferfish.TryPlacePoison` | lista de pontos com tempo; `Physics.OverlapSphere(p, raio, GameInfo.PlayerLayers)` → `Vitals.ApplyNewFire()` / `ApplyNewPoison()` |
| Mergulho de ave | `Albatross.Move` | voa a `_attackingTargetSpeed` (36) até `_damageRange` (2 m) e dá `HitPlayer(alvo, GetBossDamage(45), zero, pos, 1)` |
| Invocar | `Piranha.SummonCreature` | `Instantiate(prefab)`, `Spawn(go)`, `RigidbodySync.StartSimulateLocal()`, `Rig.AddForce` |

Como o jogador toma dano: `Server.Instance.HitPlayer(player, dano, força, pos, tipo)` → `PlayerVitals.TakeDamage`
(invulnerável 0,25 s depois de cada golpe; vida 0–100) + `Vitals.ObserverHit` (efeito em todos; tipos em `DamageType`:
0 sem efeito, 1 genérico, 2 perfuração, 3 mordida). Empurrão: `player.Movement.RPCKnockback(player.Owner, força)`
(TargetRpc que já existe). O jogo **não tem lentidão nem atordoamento** de jogador.

### 1.4 Telegrafia no jogo

O jogo avisa pouco e sempre com o corpo e o som: a baleia sobe antes de cair, a jamanta salta e grita
(`MakeNoiseSound(Attack)`), o caranguejo trava a rotação antes do bote (`Spidercrab._attackTargetRot`), o albatroz grita
ao mergulhar (`AlbatrossScreamDive_0`). Não há marcador no chão. As nossas lutas mantêm o aviso corporal e sonoro e
**acrescentam** círculos de aviso, porque os chefes novos são 4–7× maiores e batem em área.

### 1.5 Como o jogo anima (decide o formato das animações)

| Base | Animação | Consequência |
|---|---|---|
| **Albatross** | `Animator` (`_anim`) com gatilhos `Searching`, `Diving`, `Flapping`, `FlappingUp`, escolhidos pela SyncVar `_animState` (byte). 10 ossos comuns (`Armature/body/{tail, wing_l/wing2_l, wing_r/wing2_r, foot_l, foot_r, head/beak}`), corpo cinemático movido por `transform.position +=` | **Clipes de osso** (`boss_214.anim.json`) |
| **Manta** | Sem Animator. `wing_l` e `wing_r` são Rigidbodies com `HingeJoint` (`Fish._joints`); `Fish.InitializeMovementBase` liga o motor com `targetVelocity` aleatória (`_rotForce` 1000) por `_motorTime` 0,15 s. Não existe osso de cauda | **Procedural**: mola das juntas + atitude do corpo |
| **Blue Shark** | Igual: uma junta (`Bone.001`, metade de trás) batida por motor (`_rotForce` 2500) | **Procedural** |

A baleia mostra como posar uma junta por código: `BowheadWhale.ResetHingeRigidbody` desliga o motor, liga
`useSpring` e escreve `spring.targetPosition`. É esse o método para a Jamanta e o Megalodon (seção 5.3).

---

## 2. Arquitetura comum (servidor × cliente)

### 2.1 Cérebro do chefe

- Um `MonoBehaviour` comum (não `NetworkBehaviour`) por chefe, adicionado ao prefab clonado em
  `ModContent.MakeCreature`: `JamantaBrain`, `CorujaBrain`, `MegalodonBrain`, derivados de `BossBrain`.
- **Servidor** (`creature.IsServerInitialized`): `FixedUpdate` roda a máquina de estados, escolhe ataques, move o
  corpo, aplica dano. **Todos os clientes** (inclusive o host): recebem eventos e desenham aviso, efeito, som e pose.
- Enquanto o cérebro está num ataque próprio, a IA do base fica parada por um prefixo Harmony que devolve `false`,
  do mesmo jeito que `P_FrozenMovement` já faz (`WeaponPowers.cs`):
  - Jamanta: `Manta.UpdateMovement` e `Manta.InitializeMovement`;
  - Megalodon: `Fish.UpdateMovement` (o Blue Shark é `AttackingFish` puro) quando `ID == 225`;
  - Coruja: `Albatross.Move`, `Albatross.FindTarget` e `Albatross.PoopInIntervals`.
- Nos estados "do base" o prefixo deixa passar e o chefe se comporta como hoje.

### 2.2 Canal de eventos (sem RPC nova)

Usar o `ObserversRpc` que toda criatura já tem: **`Creature.ObserverHit(Player playerWhoHit, Vector3 pos, Vector3 dir, int damage)`**.

- Servidor envia `boss.ObserverHit(null, a, b, -codigo)` com `codigo` de 1000 para cima. É confiável, chega a todos
  os observadores e também ao host.
- Um **prefixo** em `Creature.RpcLogic___ObserverHit___*` (o mod já tem um posfixo ali, `P_CreatureObserverHit`):
  se `damage < 0` → `BossFx.OnEvent(creature, -damage, pos, dir)` e devolve `false`. Sem o prefixo o original
  quebraria (`P_0.Owner` com jogador nulo), mas todo jogador tem o mod.
- Ajustar o posfixo `P_CreatureObserverHit` para sair cedo quando `damage < 0` (hoje ele chamaria
  `WeaponPowers.OnCreatureHit` com jogador nulo).
- Carga útil: dois `Vector3` e o código. Convenção: `codigo = 1000 + ataque * 10 + etapa`; `a` = ponto no mundo;
  `b` = (parâmetro 1, parâmetro 2, semente). Pontos aleatórios saem de `new System.Random(semente)` nos dois lados.
- **Estado contínuo** (para quem entra no meio): a fase não precisa de sincronização, cada cliente calcula
  `creature.Hp / BossManager.BossMaxHp <= 0.5`. Jamanta e Coruja ainda têm uma SyncVar byte livre para valores novos
  (`Manta._syncedCurState`, `Albatross._animState`), usada só para pose em laço (seções 3 e 4).
- **Latência:** o cliente começa o aviso quando o evento chega; o servidor aplica o golpe `aviso` segundos depois de
  enviar. Com 100 ms de ping o jogador vê 100 ms a menos de aviso. Os tempos de aviso (0,6–1,4 s) já contam com isso.

### 2.3 Receitas

| Preciso de | Uso exatamente |
|---|---|
| Dano em jogador | `Server.Instance.HitPlayer(p, BossManager.GetBossDamage(dano), força, p.Transform.position, tipo)` |
| Dano em área | laço em `PlayerManager.AlivePlayers`, distância até `p.Transform.position` (com o mesmo raio do aviso) |
| Empurrão | `p.Movement.RPCKnockback(p.Owner, força)` (m/s somados à velocidade) |
| Explosão com tremor e empurrão no barco | `ExplosionManager.ServerExplode(boss, info)`; o cliente desenha em `ObserverExplode`, que pede `item.GetExplosionInfo()` → **posfixo em `Item.GetExplosionInfo`** devolvendo o `ExplosionInfo` do mod para os IDs 204 e 225 |
| `ExplosionInfo` próprio | `new ExplosionInfo()` + `R.Set` nos campos privados (`_damage`, `damageRadius`, `_forceRadius`, `_itemForce`, `_boatForce`, `_playerForce`, `_screenShakeAmount`, `_explosionParticleName`, `_explosionSoundName`, `_explosionSounds`). Sempre `_hasUnderwaterExplosion = false` (senão não fere quem está na água e ainda cria peixes mortos) e `_onlyExplodeOnce = false` |
| Projétil | `ProjectileManager.Instance.AddProjectile(Player.LocalPlayer, info, true, pos, vel, 0, 0, true)`; o `WeaponInfo` viaja inteiro na rede (`GWrite___WeaponInfo`) |
| Modelo próprio no projétil | `ProjectileVisuals.Track` já segue todo projétil; reconhecer os do chefe por `pr.FromNpc` e pelo valor de `pr.Force` (assinatura, tabela abaixo) |
| Empurrar o barco | `BoatManager.Boat.HiddenPhysicsRig.AddForceAtPosition(força, ponto)` (só servidor) |
| Invocar criatura | `Instantiate(GameInfo.GetSpawnable(id))`, `Server.Instance.Spawn(go)`, `RigidbodySync.StartSimulateLocal()`, `Rig.AddForce(...)` |
| Tremor de tela | `Player.LocalPlayer.ScreenShake.ShakeAt(pos, 1, quantidade)` no cliente, dentro do evento |
| Efeito de água pronto | `VFXManager.Play("WaterExplosion", pos, Vector3.zero)`, `VFXManager.Play("WaterSplash", pos, Vector3.zero)` |
| Altura da água | `WaterManager.GetWaterHeight(pos)` (ondas) ou `WaterManager.WaterHeight` |

Assinaturas de projétil (valor de `ProjectileForce`): estalactite `30.214`, pena de gelo `30.215`, lança do narval `30.213`.

**Lentidão** (não existe no jogo): efeito local. No evento, cada cliente testa o **próprio** jogador
(`Player.LocalPlayer`): distância e linha de visão (`Physics.Raycast` em `GameInfo.LevelLayer` do chefe até a cabeça).
Se pegou, guarda `lentoAte = Time.time + duração` e um posfixo em `PlayerMovement.UpdateMoveSpeed` multiplica o campo
privado `_curMoveSpeed` pelo fator. O movimento do jogador já é do próprio cliente, então não precisa de rede.

---

## 3. Jamanta-Trovão (204)

> **1.1.5 (12/12/2026):** ela foi refeita. Veja `docs/superpowers/specs/2026-12-12-jamanta-rapida-design.md`.
> - **Corpo e movimento:** `ExtraScale` 1,4 (~7 m). O cérebro move o corpo sozinho (rasantes a 18/22 m/s, saltos,
>   volta ao mar) e a IA `Manta` não roda mais (`P_JamantaBase`).
> - **Alcances:** iguais, mas cada ataque é uma onda ou projétil (anel da Descarga, meia-lua do Chicote, onda do
>   Mergulho).
> - **Sem marcação no chão:** as pistas são faíscas na água (raio e mergulho), no corpo (Descarga) e na cauda (Chicote).
>
> O texto abaixo é o desenho original de 1.0.x e fica como histórico.

Base `Manta`, `ExtraScale` 4,6 (envergadura ~23 m), 8400 de vida, contato 24. Arena: mar aberto do Recife, jogadores no
barco ou na praia. Identidade: **eletricidade em área**; pune quem fica parado e quem fica colado nela.

**Ajustes de prefab** (em `MakeCreature`, por causa da escala): `_swimDistanceSqr` 200 → **900** (órbita a 30 m),
`_maxSwimDistanceSqr` 260 → **1150**, `_bossTimeInSeconds` 180 → **300**, `_onHitDamage` 24 → **30**.

### 3.1 Máquina de estados (servidor)

```
Nadando (Manta.Swim, do base) ──a cada recarga──► escolhe ataque
   ├─ alvo a mais de 12 m ............ Tempestade (peso 3) | Mergulho-Trovão (peso 2)
   ├─ alguém a menos de 11 m por 1,5 s  Descarga (prioridade)
   └─ alguém atrás, a menos de 15 m .. Cauda-Chicote (prioridade)
Atacando em terra (do base) ──► Descarga / Cauda-Chicote pelas mesmas regras
Vida ≤ 50% ──► TrocaDeFase (3 s imortal) ──► volta para Nadando com números da fase 2
```

- Recarga global entre ataques próprios: **5 s** (fase 2: **3,5 s**). Cada ataque tem recarga própria.
- "Atrás" = `Vector3.Dot(boss.forward, (p − boss).normalized) < −0.3`.
- O salto aleatório do base (`Manta.Swim` → `Jump` depois de `_swimTimeMinMax`) fica desligado: zerar o sorteio com
  `_swimTimeMinMax = (999, 999)` e deixar o cérebro mandar saltar.

### 3.2 Ataques

| | Mergulho-Trovão | Tempestade | Descarga | Cauda-Chicote |
|---|---|---|---|---|
| Código do evento | 1010 aviso, 1011 impacto | 1020 | 1030 | 1040 |
| Aviso | salto + círculo vermelho | 1,4 s (F2: 1,0 s) | 1,0 s | 0,6 s |
| Dano base | 55 | 35 por raio | 30 | 28 |
| Área | raio 9 m | raio 3 m, 4 pontos (F2: 7) | raio 11 m | setor de 130° atrás, 5 a 15 m |
| Empurrão | 18 para fora (explosão) | 6 para cima | 14 para fora + 4 para cima | 16 na direção do giro + 5 para cima |
| Recarga | 10 s | 9 s | 9 s | 6 s |
| Recuperação | 1,2 s parada | 0,5 s | 0,8 s | 0,55 s |

**Mergulho-Trovão** (reusa `Manta.Jump`/`Glide`)
1. Servidor chama o `Jump(fromUnderwater: true)` do base (via reflexão) e envia `1010` com `a` = posição do alvo.
   Clipe `MergulhoSalto`.
2. Durante o voo o círculo `fx_aviso_impacto` (escala 9) segue o alvo; **trava 0,9 s antes do impacto** (o servidor
   reenvia `1010` com `b.x = 1` e o ponto final, e passa a planar para esse ponto fixo, não mais para o jogador).
   Clipe `MergulhoQueda` (asas em V, nariz 68° para baixo).
3. Ao tocar água ou chão (`Manta.OnLanded`, ou a entrada em `StartSwimming` vindo de `Gliding`):
   `ExplosionManager.ServerExplode(this, infoMergulho)` e evento `1011`.
   `infoMergulho`: dano 55, `damageRadius` 9, `_forceRadius` 14, `_playerForce` 18, `_boatForce` 12000,
   `_itemForce` 2000, tremor 2000, partícula `DustExplosion`, som `WhaleLanding_0` (3 variações).
4. Cliente no `1011`: `fx_onda_choque` crescendo de 1 a 14 m em 0,6 s e sumindo, `fx_respingo` (escala 6) por 0,8 s,
   `VFXManager.Play("WaterExplosion")`. Clipe `MergulhoImpacto`.
- Fase 2: **dois mergulhos seguidos** (o segundo em outro jogador, sorteado), como `_secondPhaseJumps` da baleia.
- Contra-jogo: sair do círculo depois que ele trava; no barco, acelerar. A barriga fica exposta no voo.

**Tempestade**
1. Servidor escolhe os pontos: um em cada jogador vivo (posição + velocidade × 0,5 s), o resto sorteado a até 12 m
   do alvo. Envia `1020` com `a` = centro, `b` = (quantidade, aviso em s, semente). Como os pontos dos jogadores não
   saem da semente, mandar **um evento por ponto** é mais simples: `a` = ponto, `b.y` = aviso.
2. Cliente: `fx_aviso_raio` (escala 3) na altura da água, piscando cada vez mais rápido; som `jamanta_carga`.
   A jamanta fica na superfície com o clipe `Tempestade`.
3. No fim do aviso: servidor fere quem está a até 3 m de cada ponto; cliente mostra `fx_raio` por 0,25 s (centro do
   modelo 12 m acima do ponto), clarão, `jamanta_raio`, tremor 600 e `WeaponPowers.Beam` opcional para faíscas.
- Fase 2: 7 pontos, aviso de 1,0 s e um **raio solto** a cada 6 s num jogador sorteado, mesmo fora da Tempestade.
- Contra-jogo: andar para fora do círculo; nunca ficar parado pescando.

**Descarga**
1. Gatilho: algum jogador a menos de 11 m do centro por 1,5 s acumulado (zera quando todos saem).
2. Evento `1030`. Cliente: `fx_aviso_raio` (escala 11) preso à jamanta, partes `glow` piscando, `jamanta_carga`.
   Clipe `Descarga` (asas sobem tremendo até 46°).
3. Em 1,0 s: asas batem para baixo; servidor fere a até 11 m; cliente mostra `fx_descarga` (escala 11) por 0,3 s,
   `jamanta_raio`, tremor 1200.
- Contra-jogo: recuar. Dá para bater de perto por ~2 s e sair, o que cria um ritmo para armas corpo a corpo.

**Cauda-Chicote**
1. Gatilho: jogador atrás a menos de 15 m. Evento `1040`. Clipe `Chicote` (corpo rola 24°).
2. Em 0,6 s o corpo gira 180° em 0,35 s: `_rig.angularVelocity = Vector3.up * 9 rad/s × lado`.
3. Dano: quem estiver no setor traseiro (5 a 15 m) **e** com os pés a menos de 1,5 m acima do plano do corpo.
- Contra-jogo: **pular** na hora do giro, ou ficar de frente ou de lado.

### 3.3 Fase 2 (≤ 50%)

`BossManager.ToggleImmortal(true)`, clipe `Fase2` por 3 s (flutua, gira, asas abrem), evento `1050`; no fim, anel de
8 raios a 14 m em volta dela (mesma regra da Tempestade, aviso de 1,2 s) e `ToggleImmortal(false)`.
Depois: recarga global 3,5 s, Tempestade com 7 pontos, mergulho duplo, raio solto a cada 6 s.

### 3.4 Sons

`MantaRayAttack_0` (1–4), `MantaRayIdle_0` (1–4), `MantaRayHurt_0` (1–2) do jogo; `jamanta_raio` (existe).
**Novos:** `jamanta_carga` (zumbido subindo, 1,4 s), `jamanta_mergulho` (assobio de queda), `jamanta_impacto`,
`jamanta_chicote`. Enquanto não existirem: `tridente_raio`, `WhaleLanding_0`, `canhao_agua`.

---

## 4. Coruja-das-Neves (214)

> **Filhote e Coruja-mãe (18/12/2026).** Pedido do usuário: os ovos do ninho são gigantes e a coruja é pequena. A
> coruja de antes vira o **filhote** (primeira metade da vida, com os 4 ataques da antiga fase 1, sem nevasca). Na
> metade surge a **Coruja-mãe**: a mesma criatura 214, 8x maior (~39 m de asa). Derrotar a mãe é a morte da 214 (carne,
> museu, Cemitério). Estrela-guia do usuário: "você nem consegue ver ela, aí dá medo; você ouve ela GRITAR e só vê os
> OLHOS quando ela está bem pertinho, e aí ela está GIGANTE".
> - **Troca (~35 s, imortal, relógio parado):** o filhote para e chama a mãe (clipe `FilhoteChama`, som
>   `coruja_filhote_chama`), foge chorando 6,5 s (2074, `coruja_filhote_chora`); escondida (modo 9) a 300 m, o grito
>   gigante (2072, `coruja_mae_piado`, alcance 1.500 m, quase sem direção); ela aparece (2075, `coruja_mae_chegada`) e vem
>   planando com as asas erguidas (modo 10, clipe `MaeChegada`) a 13 m/s; a 34 m grita de novo (2073, clipe `MaeRugido`,
>   `coruja_mae_rugido`) e a luta começa. O `_bossSpawnTick` (SyncVar do BossManager) anda junto com o tempo na troca,
>   então o tempo que falta para todo cliente fica parado.
> - **Névoa (Blizzard, direção do Astra em `blender/bosses/DIRECAO_tempestade_mae.md`, referência aprovada
>   `build/previews/coruja_mae_chegada_nevoa.mp4`):** do ambiente inteiro, clara, por linhas: chamado (vista do jogo),
>   grito 102 m, chegada 90 → 45 m pela distância dela, luta 3 m (fecha em 1,25 s no grito da chegada). O corpo dela pega
>   o fog inteiro (camuflagem; sem silhueta), e do grito em diante uma esfera na cor do fog troca o céu (senão o corpo
>   aparecia contra o degradê do céu). Na câmera: neve soprada sem fog (até 1.450 traços), planos da folha
>   `nevoa_volume.png` na tela (metade da opacidade do Astra, pedido do usuário) e véu. Vento `nevasca` com volume por
>   linha e abafado no grito da chegada.
> - **Olhos:** anéis presos ao osso da cabeça nos marcadores `olho_r`/`olho_l` (sem fog, misturados por alfa: somar azul
>   no fog claro dava branco), só de perto (inteiros até 45 m, somem aos 75 m), e um halo na tela por olho
>   (`olho_halo.png` do Astra) que espalha a luz na névoa, mais forte quanto mais densa. A cabeça gira como coruja (170
>   graus) e te encara o tempo todo.
> - **Ritmo (pedido: "rápida como a baleia mutante do Vulcão"):** voa a ~40 m/s em volta do alvo (38 m) com guinadas a 56
>   m/s a cada 1 a 2 s (troca de lado, mergulho no alvo, abre), um ataque a cada 1,3 s, avisos curtos; a chuva e as penas
>   são feitas em movimento.
> - **Animação:** clipes do Astra (`assets/anims/boss_214_mae.anim.json`, 18 clipes) tocados pela `CorujaPose`: um de base
>   por modo e um por ataque, esticado para caber no aviso; o voo (trajetória) é do cérebro.
> - **Sons:** escolhidos pelo Astra entre ~110 candidatos do Explorar (`assets/sounds_src/escolha_coruja_mae.md`),
>   tocados pela folha `boss_sfx.json` (campos novos `alcance`, `espaco`, `intervalo` e `so: mae|filhote`).
> - **Rede:** só o servidor decide (fase, posição, alvo, ataques, aleatoriedade: `CorujaBrain`, servidor). Os clientes
>   desenham pela posição sincronizada do jogo, pelo `_animState` (bit 0x80 = mãe, modo 9 escondida, 10 chegando) e
>   pelos eventos; névoa, pose, olhos e sons são só visuais.
> - **Ataques da mãe (servidor):** Rasante Colossal (2–3 passadas em X a 60 m/s, tronco 7 m de meia-largura com 85,
>   asas até 17 m com 25), Mergulho das Garras (crava: 80 até 5 m, 35 até 11 m; presa 0,8 s; desiste com 3.500 de dano ou
>   alvo sob teto), Grito Colossal (48 m com linha de visão, 38 e lentidão de 4,5 s), Nevasca de Estalactites (duas salvas,
>   raio 3,2 m, 46) e Vendaval de Penas (3 leques de 5 penas a 40 m/s, 26). Sem ocupar o corpo: Granizo (7,5 s, 40; sob
>   teto não pega) e Penas soltas (5 s, leque de 3 em quem está a mais de 38 m).
> - **Kar 98 na mãe:** voo a ~81% (ela sente 55% da lentidão), avisos 15–20% mais longos, penas 15% mais lentas e
>   granizo e penas soltas 25% mais espaçados.
> - **Mundo aberto:** só contam jogadores a até 150 m dela ou do ninho; sem ninguém vivo por perto por 3 s, ela vai embora.
> - **Eventos:** 2031 Grito Colossal, 2070 o filhote chama, 2072 grito gigante, 2073 a mãe entra na luta, 2074 o filhote
>   chora, 2075 ela aparece no horizonte, 2080 aviso das penas, 2081 uma pena (`a` origem, `b` velocidade), 2082 impacto
>   das garras, 2083 rajada da decolagem. O 2020 (estalactite) leva o tamanho em `b.x`.
> - **Teste:** `qa_luta coruja` (filhote, troca com fotos da tela do jogador no ninho, relógio parado, sons que tocaram e
>   o volume que chega, névoa por linha, olhos de frente/3/4/lado, os 5 ataques, ritmo e tomada de vídeo, Kar 98, morte
>   com carne e Cemitério liberado).

> **1.1.5 (12/12/2026): redesign.** Spec: `docs/superpowers/specs/2026-12-12-coruja-redesign-design.md`.
> - **Voo:** depois da chegada ao ninho, o `CorujaBrain` voa o corpo o tempo todo. Ela orbita o alvo planando
>   (22 m de raio a 17 m do chão; na fase 2, 26 m a 20 m). A altura segue o chão à frente, e os ataques entram e saem
>   em arco. Os prefixos seguram o `UpdateMovement`/`FindTarget` do albatroz sempre que o cérebro controla.
> - **Pose:** o `Content/CorujaPose.cs`, em todo cliente, desliga o Animator do albatroz e posa os 10 ossos pelos
>   bindposes. O modo vem de `_animState`:
>
>   | Valor | Modo |
>   |---|---|
>   | 1 | voo |
>   | 2 | mergulho |
>   | 3 | pairar |
>   | 4 | subir |
>   | 5 | grito |
>   | 6 | garras |
>   | 7 | giro |
>
>   A cabeça segue o jogador mais perto e trava no alvo. Os clipes de osso de `boss_214` continuam sem uso.
> - **Sem marca no chão.** Todo o lado cliente está em `Content/OwlFx.cs`:
>   - **Rasante:** vento levantando neve na direção da linha.
>   - **Chuva:** estalactite se formando 14 m acima do ponto, com farelo de neve caindo até o chão.
>   - **Grito:** vapor puxado para o bico, onda de geada com espinhos e crosta em quem ficou lento.
>   - **Garras:** a cabeça trava no alvo, o olho brilha e ela solta um grito curto.
> - **Eventos novos:**
>
>   | Código | Evento | Dados |
>   |---|---|---|
>   | 2041 | garras pegaram | |
>   | 2042 | dor | |
>   | 2060 | alerta das Garras | `a` = alvo; `b.y` = 1 s até o mergulho |
>
>   O aviso da Chuva passou a 1,3 s (fase 2: 1,1 s) porque a pista ficou mais sutil. Dano e alcance seguem iguais.
> - **Fase 2: nevasca com fog alto** (pedido do usuário):
>   - **Fog:** o `Blizzard` (cliente local) aumenta o `RenderSettings.fogDensity` (~30 m de visão) e clareia as cores
>     do skybox do jogo para a cor da neblina, senão ela aparece como silhueta contra o céu azul.
>   - **Neve e som:** neve soprada em volta da câmera e laço `nevasca`.
>   - **Volta ao normal** quando ela morre ou some, ou quando o jogador se afasta 180 m. Debaixo d'água não mexe no
>     fog: um posfixo em `ShaderManager.SetFog` guarda o que o jogo quer.
>   - **Garras:** na fase 2 têm peso 3 e recarga de 10 s.
> - **Sons:** nenhum som de albatroz toca para a 214:
>   - prefixos em `Albatross.MakeNoise`/`OnAnimStateChange` deixam o albatroz mudo;
>   - na morte, a gaivota do jogo vira `coruja_dor`.
>
>   Sons novos (`assets/sounds_cand/escolher.html` tem os candidatos):
>   - `coruja_pio`
>   - `coruja_alerta`
>   - `coruja_dor`
>   - `gelo_forma`
>   - `gelo_assobio`
>   - `gelo_onda`
>   - `gelo_estalos`
>   - `nevasca`
> - **Teste:** `qa_luta coruja` confere a pose, o voo, nenhuma marca (`BossFx.Marks`), a nevasca entrando e saindo e o
>   fog voltando ao do jogo.
> - **Ajustes depois de ver em jogo** (pedidos do usuário, 12/12):
>   - **Mais agressiva:**
>     - **Ritmo:** um ataque a cada 4 s (fase 2: 2,8 s), com recargas menores. As Garras também saem na fase 1.
>     - **Rasante:** 40 m/s, meia-largura de 4 m, aviso de 0,9 s; dá 2 passadas em 35% das vezes (na fase 2, 2 a 3).
>     - **Chuva:** 7 estalactites (fase 2: 12), raio de 2,5 m e mira 0,8 s à frente.
>     - **Garras:** 42 m/s e alcance de 3 m.
>     - **Órbita:** 18 m de raio a 14 m do chão (fase 2: 22 m a 16 m).
>     - O dano continua o da 1.1.4.
>   - **Nevasca mais fechada** (~15 m de visão):
>     - véu branco na tela pulsando com as rajadas, por baixo do HUD;
>     - 1000 flocos;
>     - sol e lua na cor da neblina, com a lua encolhida (com brilho 0 ela virava um disco preto);
>     - o som `nevasca` mais alto (antes não dava para ouvir).
>   - **Sem ponto vermelho:** o `CloseItemsUI` do jogo marca toda criatura viva menos o `Bird`. A coruja agora tem
>     `_ignoredByCloseDots`.
>   - **Rasante sem salto:** quando ela não chega ao ponto de partida, alcança a linha voando a no máximo 1,6x a velocidade
>     da passada.

Base `Albatross` (7800 de vida, mergulho de 45). Voa em círculo a `_flyHeight` 24 m em volta do ninho na Geleira.
Identidade: **controle de espaço em terra**; gelo que cai, lentidão e linhas de rasante.

Observação: o albatroz do jogo **não agarra jogador** (ele mergulha e bate; quem carrega coisas é o `Bird` comum, com
itens). O "agarrar e soltar" aqui é ataque novo, feito com `RPCKnockback`.

**Ajustes de prefab:** `_poopInfo` trocado por pena de gelo (`ProjectileType` 1, dano 12, força `30.215`, gravidade
0,5) para o ataque passivo do base virar "penas de gelo"; `_poopSound` → `gelo_quebra`.
`CreatureUtils.GetFlyDirection` usa `Player.LocalPlayer` do **host** como centro da órbita; para ela orbitar o ninho,
o cérebro corrige a direção quando não está atacando (ou aceita-se o comportamento do jogo).

### 4.1 Máquina de estados (servidor)

```
Orbitando (Albatross.Move, do base: orbita, mergulha, solta penas)
   └─ a cada 7 s (F2: 5 s) escolhe: Rasante (3) | Chuva (3) | Grito (2, só com alguém a ≤ 16 m do ponto) | Garras (F2, 2)
Rasante: Aviso 1,2 s → Passada (até 40 m) → Saída 2 s → Orbitando
Chuva:   Aviso 1,0 s → Solta (1,5 s; F2: 2,4 s) → Orbitando
Grito:   desce a 8 m → Aviso 0,8 s → Golpe → 0,5 s → Orbitando (F2: emenda Rasante)
Garras:  mergulho → pega → sobe 1 s → solta → Orbitando
Vida ≤ 50% → TrocaDeFase (3 s imortal)
```

O corpo da coruja é cinemático: mover como o base, com `transform.position += dir * vel * Time.fixedDeltaTime` e
`transform.forward = dir`.

### 4.2 Ataques

| | Rasante | Chuva de Estalactites | Grito Gélido | Garras (fase 2) |
|---|---|---|---|---|
| Código | 2010 | 2020 | 2030 | 2040 |
| Aviso | 1,2 s | 1,0 s | 0,8 s | mergulho (~1,0 s) |
| Dano base | 40 | 22 por estalactite | 0 (F2: 10) | 15 |
| Área | faixa de 6 × 40 m | 5 círculos de 2,2 m (F2: 9) | 16 m com linha de visão | alvo único, 2,5 m |
| Efeito | empurrão 14 na direção + 5 para cima | — | lento 50% por 3,5 s (F2: 4,5 s) | arremesso para cima |
| Recarga | 8 s | 10 s | 12 s | 14 s |

**Rasante**
1. Servidor: alvo visível; linha = da projeção da coruja no chão até 40 m adiante, passando pelo alvo. Envia `2010`
   com `a` = início da linha no chão, `b` = direção × comprimento.
2. Aviso 1,2 s: coruja paira a 8 m no início da linha (clipe `RasanteAviso`, grito aos 0,45 s). Cliente:
   `fx_faixa_rasante` escalado para (6, 1, 40) no chão e `fx_sombra_rasante` (escala 7) no início.
3. Passada: desce a 2,5 m do chão e voa reto a 34 m/s (clipe `Rasante` em laço, garras para a frente). A sombra
   acompanha por baixo (raycast em `LevelLayer`). Dano: jogadores a até 3 m do corpo, uma vez cada.
4. Saída: clipe `RasanteSaida`, sobe a 6 m/s por 2 s de costas para os jogadores. **Janela de dano.**
- Fase 2: duas passadas em X (a segunda a 70–110° da primeira, com aviso de 0,8 s).
- Contra-jogo: sair de lado da faixa. Abaixar não adianta.

**Chuva de Estalactites**
1. Servidor escolhe os pontos (um por jogador, o resto a até 7 m do alvo) e envia um `2020` por ponto
   (`a` = ponto no chão, `b.y` = aviso).
2. Aviso: coruja paira em pé a 13–15 m (clipe `ChuvaAviso`). Cliente: `fx_aviso_gelo` (escala 2,2) por ponto.
3. Solta: para cada ponto um projétil a 14 m acima, velocidade `(0, −30, 0)`:
   `WeaponInfo { ProjectileType = 1, ProjectileDamage = 22, ProjectileForce = 30.214f, ProjectileGravity = 12, ShootVFX = "" }`.
   O dano vem do próprio sistema de projéteis (no host, `Hit` → `Vitals.LocalHit(..., fromNpc)` → `HitPlayer`).
   Clipe `Chuva` em laço; uma salva a cada 0,6 s (evento `chuva_salva` do clipe).
4. Cliente: `ProjectileVisuals` mostra `fx_estalactite` (escala 1,6) no projétil. Ao cair, deixar a estalactite
   cravada por 6 s (posfixo em `ProjectileManager.Hit`, que o mod já tem em `P_ProjectileHit`), com `gelo_quebra`.
   A estalactite cravada é só visual; se ganhar um `BoxCollider` na camada do nível vira **cobertura contra o Grito**.
- Fase 2: 9 pontos em duas salvas.

**Grito Gélido**
1. Coruja desce a 8 m, de frente para o alvo. Evento `2030` (`a` = posição da coruja). Clipe `Grito`
   (inspira até 0,8 s, golpe aos 0,9 s).
2. Aviso: `fx_aviso_gelo` (escala 16) no chão sob ela.
3. Golpe: cliente solta três `fx_grito` crescendo (escalas 2 → 9) na direção do bico, `coruja_grito`, tremor 800.
   Cada cliente aplica a lentidão em si mesmo (seção 2.3) se estiver a até 16 m e com linha de visão.
   Na fase 2 o servidor também dá 10 de dano (tipo 0) pela mesma regra.
- Contra-jogo: ficar atrás de pedra, iglu ou estalactite cravada; ou sair dos 16 m durante a inspiração.

**Garras** (fase 2)
1. Mergulha no alvo como o base (velocidade 36). Evento `2040`; cliente mostra `fx_aviso_impacto` (escala 2,5)
   seguindo o alvo.
2. A 2,5 m: `HitPlayer(alvo, GetBossDamage(15), zero, pos, 2)` e `alvo.Movement.RPCKnockback(alvo.Owner, up * 22 + frente * 6)`.
   Clipe `Garras`. A coruja sobe por 1 s.
3. O jogador cai sozinho. O jogo não tem dano de queda (não achei no código), então o castigo é ficar no ar e
   vulnerável à Chuva.
- Cancelar: se a coruja tomar 250 de dano durante o mergulho, aborta e toca `AlbatrossScreamTakeDamage`.
  Sob teto ela desiste sozinha (regra do base: raycast em `LevelLayer`).

### 4.3 Fase 2 (≤ 50%)

Imortal 3 s, clipe `Fase2` (gira subindo, grita aos 2,35 s), evento `2050`: Chuva de 9 pontos em volta dela ao
terminar. Depois: ataques a cada 5 s, Rasante em X, Garras liberado, Grito dá dano e emenda Rasante.

### 4.4 Sons

Do jogo: `AlbatrossScreamIdle_0` (1–2), `AlbatrossScreamDive_0` (1–2), `AlbatrossScreamTakeDamage`. Do mod:
`coruja_grito`, `gelo_congela`, `gelo_quebra`. **Novos:** `coruja_rasante_vento`, `coruja_asas`, `coruja_inspira`,
`coruja_garras`.

---

## 5. Megalodon (225)

Base `Blue Shark` (`AttackingFish` puro), `ExtraScale` 7 (~21 m), 9200 de vida, contato 36. Hoje ele só se debate na
direção do alvo a cada 0,2–0,3 s. Identidade: **predador de emboscada**; some, cerca, e sai da água em golpes grandes.

**Ajustes de prefab:** `_jumpOnWater` → `false` (senão `Fish.UpdateMovement` chama `InitializeMovement` em todo tick
embaixo d'água), `_bossTimeInSeconds` 180 → **360**, `_onHitDamage` 36 → **45**.

### 5.1 Máquina de estados (servidor)

```
Cerco (4–7 s; F2: 2,5–4 s) ──► Bote (3) | Mordida (3) | Rugido (1; só se houver menos de 3 invocados vivos)
Bote:    Aviso 1,3 s → Salto → Queda/explosão → 1,5 s parado → Cerco
Mordida: Aviso 0,9 s → Investida (30 m) → [pegou: Arrasto 1,2 s] → 2 s para virar → Cerco
Rugido:  2,0 s → Cerco
Encalhado (em terra ou no barco): comportamento do base (se debate) até voltar para a água; máx. 6 s, depois salta para o mar
Vida ≤ 50% → Fúria (3 s imortal)
```

**Cerco** (movimento novo, modelo em `Manta.Swim`): orbita o alvo a 22 m, com o corpo 3 m abaixo da água, a 9 m/s.
Direção = tangente ao alvo, corrigida para dentro ou para fora pelo raio (mesma conta de `Manta.Swim`: `Vector3.Cross(up, paraFora)`).
Escrever `_rig.linearVelocity` e `_rig.angularVelocity = DazedUtils.GetAngularVelocityToTarget(rot, alvo) * 6`.
Cauda: clipe `Cerco` (±18° a 1,25 Hz).

### 5.2 Ataques

| | Bote | Mordida que arrasta | Cerco (barbatanas) | Rugido |
|---|---|---|---|---|
| Código | 3010 aviso, 3011 queda | 3020 aviso, 3021 pegou | 3030 (iscas, F2) | 3040 |
| Aviso | 1,3 s | 0,9 s | barbatana afunda 1 s antes de qualquer ataque | 0,9 s |
| Dano base | contato 45 + explosão 60 | 35 + 3 × 8 | — | — |
| Área | explosão de 8 m | boca: 4 m de raio na frente | — | invoca |
| Empurrão | 15 (explosão), barco 14000 | arrasta 1,2 s e solta com 12 + 5 para cima | — | — |
| Recarga | 9 s | 8 s | — | 25 s |

**Bote**
1. Servidor trava o ponto (posição do alvo) e envia `3010`. O tubarão afunda a 8 m sob o ponto (clipe `BoteAviso`).
   Cliente: a barbatana afunda, `fx_aviso_impacto` (escala 8) na água, três `fx_respingo` pequenos como bolhas,
   `megalodon_bolhas`.
2. Em 1,3 s: `_rig.linearVelocity = up * 26 + paraOPonto * 6`, nariz a 62° (clipe `Bote`). `megalodon_rugido`;
   `VFXManager.Play("WaterExplosion")` e `fx_respingo` (escala 6) na saída.
3. Queda (`_rig.linearVelocity.y < −1` e toque em água ou chão, como `BowheadWhale.OnCollision`/`OnLanded`):
   `ExplosionManager.ServerExplode(this, infoBote)` + evento `3011` (onda de choque de 1 a 13 m e respingo).
   `infoBote`: dano 60, `damageRadius` 8, `_forceRadius` 13, `_playerForce` 15, `_boatForce` 14000, tremor 2000,
   som `WhaleLanding_0`. Clipe `BoteQueda`; fica 1,5 s parado na superfície.
- Fase 2: dois botes seguidos (o segundo com aviso de 0,9 s).
- Contra-jogo: tirar o barco do círculo. Caído de lado ele mostra a cabeça: melhor janela de dano da luta.

**Mordida que arrasta**
1. Vai à superfície de frente para o alvo; evento `3020` (`a` = alvo, `b` = direção). Clipe `MordidaAviso`
   (enrola a cauda 46° e rosna).
2. Investida: 20 m/s por 30 m (clipe `Mordida`). Corrige a direção só nos primeiros 40% do caminho.
3. Se alguém entrar a 4 m da boca (`rig.worldCenterOfMass + forward * metadeDoComprimento`):
   `HitPlayer(p, GetBossDamage(35), vel, pos, 3)`, evento `3021` e **Arrasto** por 1,2 s (clipe `Arrasto`):
   a cada 0,4 s, `HitPlayer(p, GetBossDamage(8), zero, pos, 3)` e `RPCKnockback(p.Owner, velDoTubarão − velEstimadaDoJogador)`
   para manter o jogador junto da boca; no fim, `RPCKnockback(p.Owner, forward * 12 + up * 5)`.
   Só um jogador por investida. Se o jogador morrer, solta.
4. Passa reto e leva 2 s para virar (velocidade angular limitada). Janela de dano pelas costas.
- Fase 2: depois de passar, **volta** uma vez (aviso de 0,6 s).
- Contra-jogo: andar de lado depois que ele dispara.

**Cerco / barbatanas** (visual, em todos os clientes)
- Enquanto o centro do corpo estiver a mais de 1,5 m abaixo da água, cada cliente desenha `fx_barbatana`
  (escala 1,6) em `(x, WaterManager.GetWaterHeight + 1,45, z)` do tubarão, virada para a velocidade. A linha d'água
  do modelo fica em y = −0,9 × escala.
- **A barbatana afunda 1 s antes de cada ataque** (evento de aviso do ataque): é a telegrafia comum de tudo.
- Fase 2, evento `3030` (`b.z` = semente): duas barbatanas falsas orbitam o mesmo alvo a 120° e 240° da real, com a
  mesma velocidade. As falsas usam o modelo sem a cicatriz clara (esconder as duas tiras claras, ou tingir). Quando a
  real afunda as falsas continuam 1 s e afundam também. Não têm colisão nem dano.

**Rugido**
1. Sobe com a cabeça fora d'água a 40° (clipe `Rugido`), evento `3040`; `megalodon_rugido`, tremor 1000, `fx_grito`
   (escala 5) na boca.
2. Aos 0,9 s invoca **Piranha-Esqueleto** (ID 220; a base `Piranha` do jogo é `AttackingFish`, 5 de vida, mordida 15
   — é o mesmo bicho que a `Piranha` gigante invoca): 4 (F2: 6), no máximo 8 vivas, uma a cada 0,15 s, a 6–10 m dele,
   com `Rig.AddForce(paraOAlvo * 5 + up * 4)`. Receita de `Piranha.SummonCreature`. Um `fx_respingo` (escala 1,1) por
   invocação. Não usar minichefe como invocado: `BossType.Mini` pega vida de chefe e mexe com `BossManager`.

### 5.3 Fase 2: Fúria (≤ 50%)

Imortal 3 s, clipe `Furia` (debate-se girando; onda de choque visual), evento `3050`. Depois: velocidade do Cerco e da
investida × 1,3, tempos de Cerco e recargas × 0,7, bote duplo, mordida com volta, barbatanas falsas.

### 5.4 Sons

Do jogo: `FishBite_V` (1–2), `WhaleLanding_0` (1–3), `ExplosionUnderwater_V` (1–3), `BaitLeaveWater_V` (1–3). Do mod:
`megalodon_rugido`. **Novos:** `megalodon_bolhas`, `megalodon_rosnado`, `megalodon_investida`,
`megalodon_salto_agua`, `megalodon_impacto`.

---

## 6. Minichefes (1–2 ataques simples)

Todos são `AttackingFish` com uma junta (`Bone.001`). Mesmo cérebro em versão curta: a cada recarga, um ataque;
fora disso, comportamento do base. Eventos na faixa 4000.

| Minichefe (base) | Ataque | Aviso | Golpe | Recarga | Fase 2 (≤ 50%) |
|---|---|---|---|---|---|
| **Barracuda-Rei** 203 (Tuna) | Flecha | 0,5 s tremendo, de frente para o alvo | dispara 18 m reto a 26 m/s; 22 de dano por contato | 5 s | três flechas seguidas, 0,4 s entre elas |
| **Narval Bravo** 213 (Goblin Shark) | Estocada | 0,7 s, chifre fora d'água, `fx_aviso_gelo` (1,6) no alvo | salto em arco no ponto; 30 de dano, tipo 2 | 6 s | — |
| | Lanças de gelo | junto do salto | leque de 3 projéteis (0°, ±18°): tipo 1, dano 14, força `30.213`, gravidade 4, modelo `proj_gelo` | 9 s | 5 lanças |
| **Orca-Mirim** 223 (Blue Shark) | Rabada | 0,7 s com a cauda levantada, `fx_aviso_impacto` (5) | `ServerExplode`: dano 25, raio 5, barco 8000; `fx_onda_choque` até 6 m | 7 s | duas rabadas |
| **Tubarão-Fantasma** 224 (Goblin Shark) | Lamento | 0,6 s, `fx_grito` | lento 30% por 2 s a até 8 m; depois fica invisível 2,5 s (renderers desligados em todos os clientes pelo evento; colisão e dano por contato desligados) | 10 s | — |
| | Emboscada | `fx_aviso_impacto` (1,4) atrás do alvo, 0,5 s | reaparece 3 m atrás do alvo (`RigidbodySync.TeleportToPosRot`) e morde: 28 de dano, tipo 3 | junto do Lamento | invisível 1,8 s |

---

## 7. Efeitos (`assets/models/fx_*.htfm`)

Todos em `axis: "world"`, origem no centro, frente = +Z do Unity. Partes `_glow` são emissivas. Vida curta: criar com
`Htfm.Spawn`, animar escala e destruir (como `ProjectileVisuals.Puff`).

| Modelo | Tamanho do arquivo | Uso | Escala em jogo |
|---|---|---|---|
| `fx_aviso_impacto` | raio 1 m, vermelho, setas para dentro | queda, bote, garras, rabada | × raio do golpe |
| `fx_aviso_raio` | raio 1 m, amarelo, raio no centro | Tempestade, Descarga | × 3 e × 11 |
| `fx_aviso_gelo` | raio 1 m, ciano, floco | Chuva, Grito, narval | × 2,2 e × 16 |
| `fx_raio` | 24 m de altura (y de −12 a 12) | raio caindo | 1; centro 12 m acima do ponto |
| `fx_onda_choque` | raio 1 m, 0,3 m de altura | impacto na água | X/Z de 1 ao raio final em 0,6 s; Y × 3–5 |
| `fx_descarga` | redoma de raio 1 m | Descarga | × 11, 0,3 s |
| `fx_estalactite` | 1,7 m, ponta para a frente | projétil da Chuva | × 1,6 |
| `fx_pena_gelo` | 1,0 m | projétil passivo da coruja | × 1,4 |
| `fx_sombra_rasante` | envergadura 1 m, chapa escura | sombra no chão | × 7 |
| `fx_faixa_rasante` | 1 × 1 m, divisas para a frente | faixa do rasante | (6, 1, 40) |
| `fx_barbatana` | 2,6 m de altura; linha d'água em y = −0,9 | Cerco | × 1,6 |
| `fx_respingo` | raio 1 m, ~1,9 m de altura | saída e queda na água | × 0,8 a 6 |
| `fx_grito` | 3 arcos, raio 1 m | Grito, Rugido, Lamento | × 2 a 9 |

Os círculos de aviso devem **piscar** (alternar escala 1,00/1,06 a 3 Hz, 6 Hz no último terço) e ficar 0,05 m acima
do chão ou da água.

---

## 7.1 SFX (`assets/anims/boss_sfx.json`)

Regra do jogo: som nunca viaja na rede; cada cliente toca ao receber o evento (`Albatross.OnAnimStateChange`,
`BowheadWhale.ObserverMakeNoiseSound`, `ModSounds.PlayAt`). Aqui é igual: **o evento do ataque (seção 2.2) dispara os
sons em todo cliente**. O arquivo `boss_sfx.json` tem, por código de evento, a lista pronta
(`t`, `name`, `vol`, `at`, `dist`), gerada e validada por `blender/bosses/sfx.py`.

- **Camadas de cada ataque:** (1) voz do chefe no aviso, (2) tique do círculo (`chefe_aviso`, repetindo e acelerando
  no último terço), (3) golpe, (4) água ou gelo no ponto do impacto, (5) retorno no jogador atingido (2D, só nele).
- `at`: `boss` = na posição do chefe; `point` = no ponto do evento (círculo, impacto); `local` = 2D no jogador local
  (`AudioManager.PlayGlobalClip`), usado com `when: "atingido"`.
- `dist`: `AudioDistance` do jogo. Voz e impacto de chefe em `Long`; tiques e respingos em `Medium`.
- `t` simbólico: `aviso` (fim do aviso daquele evento), `impacto` (projétil caiu), `pega` / `cancelado` (Garras).
- Nome terminado em `#n` = variação aleatória do jogo: `AudioManager.PlayRandomClipAt(base, 1, n, pos, ...)`.
  Os demais nomes do jogo vão por `AudioManager.PlayClipAt`; os do mod por `ModSounds.PlayAt`.
- **Laços** (`loops`): um `AudioSource` preso ao chefe, como `Manta._waterSource` (carga da Tempestade, vento do
  Rasante, água do Cerco e da investida). Ligar e desligar pelos eventos.
- Os clipes de animação também trazem `sounds` com os mesmos tempos; usar **uma** das fontes para não dobrar:
  `boss_sfx.json` é a referência, os `sounds` dos clipes servem para conferir o sincronismo com a pose.
- Volume: os valores acima de 1 seguem o que o jogo faz com chefes (`_attackVol`, `_noiseVol` 2). Registrar os sons
  novos de chefe em `ModSounds.DefaultDistance` como `Long`.

**Sons novos pedidos (14).** Todos têm um substituto que já existe, então a luta pode ser implementada e testada com
som desde o primeiro dia; quando o arquivo chegar em `assets/sounds/<nome>.wav`, ele passa a valer sozinho
(`ModSounds.Get(nome) ?? substituto`).

| Nome | Duração | Substituto atual | Como deve soar |
|---|---|---|---|
| `jamanta_carga` | 1,4 s | `tridente_raio` | zumbido elétrico subindo, com estalos |
| `jamanta_mergulho` | 0,9 s | `PunchSwoosh` | assobio grave de queda |
| `jamanta_impacto` | 1,6 s | `WhaleLanding_0#3` | pancada na água + trovão curto |
| `jamanta_chicote` | 0,6 s | `espada_swing` | chicotada grande |
| `coruja_rasante_vento` | 0,5 s (laço) | `AlbatrossScreamDive_0#2` | vento de passada rápida |
| `coruja_asas` | 0,8 s | `PunchSwoosh` | batidas de asa pesadas |
| `coruja_inspira` | 0,8 s | `AlbatrossScreamIdle_0#2` | inspiração funda antes do grito |
| `coruja_garras` | 0,5 s | `AlbatrossScreamTakeDamage` | garras fechando |
| `megalodon_bolhas` | 1,3 s | `BaitInWater` | bolhas subindo com ronco |
| `megalodon_rosnado` | 0,9 s | `WhaleNoise_0#6` | rosnado grave |
| `megalodon_investida` | 0,5 s (laço) | `BaitLeaveWater_V#3` | água cortada em velocidade |
| `megalodon_salto_agua` | 1,0 s | `ExplosionUnderwater_V#3` | estouro de água na saída |
| `megalodon_impacto` | 1,6 s | `WhaleLanding_0#3` | barrigada na água |
| `chefe_aviso` | 0,25 s | `RadarPing` | tique do círculo de aviso |

Os termos de busca para `tools/sons.py buscar "..."` estão no campo `busca` de cada item. **Nenhum som foi baixado
nesta etapa.**

---

## 8. Animações (`assets/anims/boss_<id>.anim.json`)

Formato igual ao das armas, com campos a mais:

```
{ "boss", "id", "base", "mode": "bones" | "hinge", "fps": 20, "interp": "linear",
  "parents": {osso: pai}, "rest": {osso: {"lp":[x,y,z], "lr":[x,y,z,w]}},
  "clips": { Nome: { "length", "loop", "bones": {osso: {"lp":[[t,x,y,z]], "lr":[[t,x,y,z,w]]}},
                     "sounds": [{t, name, vol}], "events": [{t, name}],
                     "hinge": {junta: [[t, graus]]}, "root": [[t, pitch, roll, yawRate]] } } }
```

`events` marca o instante do golpe dentro do clipe (ex.: `grito_golpe` aos 0,9 s); o servidor usa os mesmos tempos.
Nomes de som terminados em `#` são clipes aleatórios do jogo (`AudioManager.GetRandomClip`).

### 8.1 Clipes

| Chefe | Clipes |
|---|---|
| 204 Jamanta | `MergulhoSalto`, `MergulhoQueda` (laço), `MergulhoImpacto`, `Tempestade`, `Descarga`, `Chicote`, `Fase2` |
| 214 Coruja | `RasanteAviso`, `Rasante` (laço), `RasanteSaida`, `ChuvaAviso`, `Chuva` (laço), `Grito`, `Garras`, `Fase2` |
| 225 Megalodon | `Cerco` (laço), `BoteAviso`, `Bote`, `BoteQueda`, `MordidaAviso`, `Mordida` (laço), `Arrasto`, `Rugido`, `Furia` |

### 8.2 Coruja: clipes de osso

- O `Animator` do albatroz reescreve os ossos todo quadro. Para tocar um clipe do mod: aplicar a pose em
  **`LateUpdate`** (depois do Animator), amostrando `lr` com `Quaternion.Slerp` entre as chaves. Não precisa
  desligar o Animator; misturar por 0,15 s na entrada e na saída com a pose que o Animator deixou.
- As poses locais foram calculadas das bindposes do base (`blender/ref/Albatross.json`) e da hierarquia real
  (`Albatross/Armature/body/...`). Para não depender do transform do `Armature`, que não está na referência, aplicar
  como **delta sobre a pose de descanso do prefab**:
  `osso.localRotation = descansoDoPrefab * Quaternion.Inverse(rest.lr) * lr`
  (`descansoDoPrefab` = `localRotation` lida uma vez do prefab antes de qualquer animação). Para os ossos filhos
  `rest.lr` deve bater com o prefab; se não bater, logar. `lp` é constante em todos os clipes (só rotação), pode ignorar.
- Em todos os clientes. Qual clipe tocar: o evento do ataque (seção 2.2) dá o início; clipes em laço
  (`Rasante`, `Chuva`) ficam até o evento seguinte ou até `_animState` voltar a um valor do jogo (1–4).
- `root` (só em `Fase2`): rolagem do corpo inteiro em graus; aplicar no servidor girando `transform` em torno de
  `forward`.

### 8.3 Jamanta e Megalodon: procedural

Só o **servidor** posa; os clientes recebem pelas juntas sincronizadas do `RigidbodySync`.

- **`hinge`**: ângulo-alvo por junta. Como em `BowheadWhale.ResetHingeRigidbody`: `joint.useMotor = false`,
  `joint.useSpring = true`, `spring.targetPosition = graus` (mola ~ 4000, amortecimento ~ 120, ajustar no jogo; os
  limites da junta podem precisar abrir: `joint.limits`). Jamanta: positivo = asa para cima nas duas asas. O sinal de
  cada junta depende do eixo do `HingeJoint` no prefab: **calibrar uma vez** (pose de teste de +30° e olhar) e guardar
  um multiplicador ±1 por junta. Megalodon: só importa alternar os lados.
- **`root`**: `pitch` e `roll` são a atitude desejada em relação à direção de viagem; montar a rotação-alvo e usar
  `_rig.angularVelocity = DazedUtils.GetAngularVelocityToTarget(_rig.rotation, alvo) * 6` (mesma chamada de
  `Manta.Swim` e `Glide`). `yawRate` (graus/s) é giro em torno do eixo vertical somado direto à velocidade angular
  (chicote, fúria).
- Ao sair do ataque: `useSpring = false` e devolver `_useMotor` como o base deixa.
- `bones` também vem nesses arquivos (mesma pose em rotação local), para o caso de se preferir posar os ossos direto
  nos clientes cinemáticos. Não é necessário se as juntas sincronizarem bem.

---

## 9. Ordem de implementação (maior efeito, menor risco primeiro)

1. **Canal de eventos + `BossFx`** (prefixo em `RpcLogic___ObserverHit`, guarda no posfixo existente): criar círculo
   de aviso, tocar os sons do evento lidos de `boss_sfx.json` (com substituto), destruir. Testar com um evento de depuração. Tudo depende disto.
2. **Tempestade da Jamanta** (círculos + `fx_raio` + dano em área). Não mexe na física do chefe; já muda a luta.
3. **Descarga** e **raio solto da fase 2** (mesma base do item 2).
4. **Explosão na queda**: posfixo em `Item.GetExplosionInfo` + `ServerExplode` no pouso da Jamanta (o salto já existe
   no base) → Mergulho-Trovão completo com círculo que trava.
5. **Troca de fase** comum (imortal 3 s + giro), copiando `BowheadWhale.StartAnimating`/`Animate`.
6. **Coruja: Chuva de Estalactites** (projéteis do jogo + `ProjectileVisuals`) e penas de gelo no lugar do cocô.
7. **Coruja: Rasante** (movimento cinemático simples, faixa e sombra).
8. **Lentidão local** + **Grito Gélido**.
9. **Megalodon: Cerco** (movimento novo; desligar `_jumpOnWater`) + barbatana.
10. **Megalodon: Bote** (reusa explosão do item 4) e **Rugido** (invocação).
11. **Megalodon: Mordida que arrasta** (o arrasto por `RPCKnockback` é a parte mais incerta).
12. **Poses**: clipes de osso da coruja em `LateUpdate`; molas das juntas na Jamanta e no Megalodon.
13. **Cauda-Chicote**, **Garras**, barbatanas falsas, minichefes.

## 10. Incertezas (conferir no jogo)

- **Sinal e limites das juntas** (`HingeJoint.axis`, `limits`) da Manta e do Blue Shark: não estão no dump.
  Com escala 4,6/7 a mola pode precisar de muito mais força.
- **`Armature` do albatroz**: transform desconhecido; por isso a regra do delta (8.2). A hierarquia dos pés
  (`foot_l`/`foot_r` e `head` filhos de `body`, `beak` filho de `head`) foi **suposta**; só as asas e a cauda aparecem no dump.
- **Tipo de projétil 1** (o do cocô): é o único comprovadamente não instantâneo com gravidade livre, mas cai com
  decalque e som de cocô, e o jogo ainda desenha a malha dele junto do nosso modelo. Alternativa: tipo 3 (flecha).
  Não conferi se o tipo 0 é `IsHitScan`.
- Projéteis de NPC pertencem ao jogador do **host** (`Player.LocalPlayer`): somem se passarem do alcance máximo
  medido a partir do host (`_maxProjectileRange`), como já acontece com o albatroz do jogo.
- **`ExplosionManager.ServerExplode`** também fere criaturas no raio (dano + 5% da vida máxima) e empurra itens; as
  piranhas invocadas morrem no bote do próprio Megalodon. Parece aceitável.
- **`RPCKnockback`** soma velocidade uma vez; jogador no barco ou nadando pode reagir diferente. O Arrasto e as
  Garras precisam de teste a dois.
- **Dano de queda**: não encontrei no código; se existir, baixar o arremesso das Garras.
- **Tempo de chefe** (`_bossTimeInSeconds`): com fases e avisos as lutas ficam mais longas; os valores propostos
  (300/300/360 s) são estimativa.
- Números de dano foram postos ao lado dos do jogo (contato 24–36, mergulho do albatroz 45, queda da baleia 60–80,
  vida do jogador 100) e **não foram testados em jogo**.
- Os storyboards mostram poses e efeitos em escala, não o jogo rodando.
