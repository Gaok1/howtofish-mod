# Como criar uma ilha nova e os chefes dela

Guia do passo a passo usado no mod **Arquipélago Perdido** (How to Fish, BepInEx 5 + HarmonyX, Unity 6 Mono, rede
FishNet). Serve para refazer o processo numa ilha nova. A seção 13 conta como foi na prática com o **Recife Coral**
e a **Jamanta-Trovão**, incluindo o que deu errado.

Raiz do projeto: `D:\claude-play\howtofish-mod`. Tudo no disco D:.

---

## 1. Visão geral

| # | Etapa | Quem faz | Onde fica |
|---|---|---|---|
| 1 | Desenho da ilha e da progressão | Usuário + Claude | `docs/DESIGN.md` |
| 2 | Brief para o modelador | Claude | `blender/islands/BRIEF_COMMON.md`, `BRIEF_<ilha>.md` |
| 3 | Modelo da ilha (Blender) | Agente Fable | `blender/islands/<ilha>.py` → `assets/models/island_<ilha>.htfm` |
| 4 | Registrar a ilha no jogo | Claude (C#) | `Islands/ModIslands.cs`, `Islands/IslandPatches.cs`, `Islands/RadarPatch.cs` |
| 5 | Povoar: NPCs, lojas, cassino, churrasqueira | Claude (C#) | `Content/IslandContent.cs`, `Content/NpcSkins.cs` |
| 6 | Peixes e iscas | Fable (modelos) + Claude (registro) | `blender/fishgen.py`, `Content/ModContent.cs` |
| 7 | Corpo do chefe | Fable (modelo) + Claude (escala, vida) | `blender/bosses_v2.py`, `Content/ModContent.cs` |
| 8 | Luta do chefe | Fable (especificação, poses, efeitos) + Claude (código) | `docs/boss_fights.md`, `Content/<Chefe>Brain.cs`, `Content/BossFx.cs` |
| 9 | Sons | `tools/sons.py` (biblioteca do ElevenLabs) | `assets/sounds/` |
| 10 | Progressão (próxima ilha abre após o chefe) | Claude (C#) | `Content/Progress.cs`, `Content/Progress.Network.cs` |
| 11 | Testes dentro do jogo | Claude | `Dev/DevBridge.cs`, `Dev/DevBridge.Qa.cs` |
| 12 | Build e zip | Claude | `build.ps1` |

Divisão de trabalho que funcionou: **agentes Fable só modelam, animam e especificam**; o C# é sempre escrito pela
sessão principal. Cada agente recebe um brief completo e devolve arquivos e prévias, nunca código do mod.

---

## 2. Etapa 1 — Desenho

Antes de qualquer arquivo, decida e escreva em `docs/DESIGN.md`:

- **Tema e identidade** da ilha (Recife = coral e eletricidade; Geleira = gelo; Cemitério = navios e fantasmas).
- **Lugar na progressão.** As ilhas do mod vêm depois do Vulcão (a última do jogo base). A primeira abre quando o
  jogo base está completo; cada uma das seguintes abre quando o chefe da anterior morre.
- **Peixes** (3 a 6 comuns, 1 minichefe, 1 chefe), com a isca que pega cada um.
- **Armas da loja** da ilha.
- **O chefe:** base do jogo que ele vai clonar (arraia, albatroz, tubarão...), tamanho e como é chamado
  (isca de chefe ou ninho).

---

## 3. Etapa 2 — Brief para o modelador

O modelador (agente Fable) não conhece o mod. O brief é tudo que ele sabe. Dois arquivos:

**`blender/islands/BRIEF_COMMON.md`** (vale para todas as ilhas):
- Blender 4.5 headless: `D:\tools\blender\blender-4.5.17-windows-x64\blender.exe --background --factory-startup --python <script>`.
- Biblioteca obrigatória `blender/htflib.py` (não editar; vários agentes usam ao mesmo tempo).
- Paleta `blender/palette.png` (32×32): toda cor passa por `htflib.uv_for`.
- Estilo do jogo: low poly "de brinquedo", cilindros de 6 a 10 lados, cor chapada por face, sem subdivisão.
- Geometria:
  - nível do mar em z 0 e centro da ilha na origem;
  - praia em rampa até z ≈ −4;
  - píer com deque em z ≈ 0,6 até água com ≥ 2 m de fundo;
  - folhagem com material `windy`.
- Regras: nada no disco C:, sem commits, sem instalar nada.

**`blender/islands/BRIEF_<ilha>.md`** (o tema, o que precisa existir e onde).

### Os marcadores (o contrato entre o modelo e o C#)
O C# não sabe nada da geometria; ele só lê **marcadores** (pontos com nome e rotação) gravados no `.htfm`. Os nomes
são o contrato e não podem mudar sem mudar o código:

| Marcador | Para que serve |
|---|---|
| `player_spawn`, `boat_spawn` | Onde o jogador e o barco aparecem ao chegar |
| `bld_gunshop`, `bld_shop` | Prédios de loja do jogo (clonados da ilha 4) |
| `npc_main`, `npc_2`, `npc_3`, `npc_grill` | NPC da missão, comprador de peixe, crupiê, cozinheiro |
| `shop_1..8`, `bait_1..12`, `gun_*`, `att_*`, `store_*`, `rod_*` | Itens à venda nas bancas do kit |
| `dock_1..3`, `dock_radar` | Motores e radar do barco |
| `roulette`, `shop_8`, `grill` | Mesa do cassino, caça-níquel, churrasqueira |
| `boss_area`, `mini_1`, `mini_2` | Onde o chefe e os minichefes aparecem |
| `fish_1..3`, `spawn_beach_*`, `spawn_birds` | Pontos de peixe e de criaturas |
| `deco_nest` (só Geleira) | Ninho da coruja |

Regra aprendida: **cada marcador fica na altura do piso** onde a coisa vai ficar. O cassino "voava" porque o marcador
não estava no piso (seção 13).

---

## 4. Etapa 3 — Modelo da ilha

O agente Fable escreve `blender/islands/<ilha>.py`, que usa:
- `blender/htflib.py`: cores, colisores e exportação;
- `blender/islands/lojas_kit.py`: bancas, armaria, mercadinho, cassino e churrasqueira, compartilhados entre as ilhas.

O script:
1. Gera terreno, píer, prédios, decoração e os marcadores.
2. Exporta `assets/models/island_<ilha>.htfm`.
3. Renderiza prévias em `build/previews/` (ilha inteira, de cima, cassino, balcão). O agente olha cada prévia e itera.

### O formato `.htfm`
JSON lido por `Assets/Htfm.cs`:
- `parts`: lista de malhas com `v` (vértices), `n` (normais), `uv`, `t` (triângulos) e, nos modelos com ossos,
  `bw` (pesos).
  - Cada parte tem um `material`:
    - `level`: chão, que o jogo reconhece como terreno;
    - `default`;
    - `windy`: balança com o vento;
    - `glow`: emissivo via UV2;
    - `glass`: vidro do jogo.
  - E um `collider`: `mesh`, `box` ou `none`.
- `markers`: nome → posição e `rotY`.
- `bounds`, `axis` (`world` ou `mesh`).
- Modelos animados (armas, chefes, NPCs) têm também `skeleton`, `bones` e `bindposes`, para o C# ligar a malha nova
  aos ossos da criatura base.

### Orçamento
Ilhas ficaram entre 25 mil e 45 mil triângulos. Ilha útil de 45 a 65 m de diâmetro.

---

## 5. Etapa 4 — Registrar a ilha no jogo

### `Islands/ModIslands.cs` — a definição
Cada ilha é um `IslandDef`:

| Campo | O que é | Recife |
|---|---|---|
| `Id` | ID de ilha do jogo; as do mod começam em **40** (`FirstId`) | 40 |
| `Key` | Nome curto, usado nos arquivos (`island_<key>.htfm`) | `recife` |
| `NamePt`, `NameEn` | Nome exibido | Recife Coral |
| `WorldPos` | Onde fica no mar | (900, 0, 700) |
| `Size` | Raio da área da ilha (gatilho, descarga) | 80 |
| `NeedsMaxIsland` | Progresso mínimo do jogo base (5 = todas abertas) | 5 |
| `NeedsBoss` | ID do chefe do mod que precisa ter morrido (0 = nenhum) | 0 (Geleira = 204) |
| `DotColor` | Cor do ponto no radar | rosa |
| `Populate` | Função que monta NPCs e lojas (etapa 5) | `IslandContent.Recife` |

### `Islands/IslandPatches.cs` — como a ilha entra no jogo
O jogo carrega cada ilha como uma cena Unity. As do mod não têm cena; os patches enganam o jogo:
- `IslandManager.IsMainIsland` passa a aceitar IDs 40+.
- `IslandSpawner.OnTriggerEnter`: ao chegar perto da `WorldPos`, pede a ilha do mod.
- `IslandManager.ProcessRequest` é trocado por `ModProcess`, que faz a mesma sequência do jogo:
  1. descarrega a ilha atual;
  2. cria uma cena vazia (`SceneManager.CreateScene`);
  3. chama `ModIslands.BuildRoutine`, que instancia o `.htfm` (`Htfm.Spawn`), cria os colisores e roda o `Populate`;
  4. teleporta jogadores e barco se for o caso.
- `SpawnManager.TryGetInitialPlayerSpawn` usa o marcador `player_spawn`.

### Radar e aviso
- `Islands/RadarPatch.cs` cria um ponto por ilha do mod no radar do barco, com a `DotColor`, só quando ela está
  liberada (`ModIslands.IsUnlocked`).
- `Content/SavePronto.cs` → `IslandHints` avisa no chat a direção e a distância quando uma ilha nova abre.

---

## 6. Etapa 5 — Povoar a ilha (`Content/IslandContent.cs`)

`Populate` de cada ilha monta, nos marcadores:

- **NPC da missão** (`QuestNpc`, marcador `npc_main`): uma `NPCQuest` do jogo criada em código (`Quest(...)`), com os
  peixes aceitos, a quantidade, a recompensa (isca do chefe) e as falas.
  - As falas precisam dizer **quais peixes**, **com qual isca** e **como entregar** ("mate o peixe e largue aqui nos
    meus pés").
  - `Content/ArqQuestCount.cs` faz o NPC contar "1 de 3".
- **Comprador de peixe** (`BuyerNpc`, `npc_2`): missão do tipo `Money` que aceita qualquer criatura.
- **Visual dos NPCs**: `Content/NpcSkins.cs` troca a malha do NPC do jogo por um modelo do mod, ligado aos mesmos ossos.
- **Lojas**: os prédios `GunShop` e `Shop` da ilha 4 do jogo são **copiados inteiros** (`Building`), com cada item no
  lugar original. Três detalhes:
  - as armas do mod tomam o lugar da arma base;
  - as iscas mais caras viram iscas do mod;
  - os moldes vêm de `Content/Templates.cs`, que guarda cópias das ilhas do jogo carregadas uma vez.
- **Barco**: motores (`dock_1..3`, incluindo o motor pirata do mod), radar (`dock_radar`).
- **Cassino** (`roulette` + crupiê em `npc_3`), **caça-níquel** (`shop_8`), **churrasqueira** (`grill`).

---

## 7. Etapa 6 — Peixes e iscas (`Content/ModContent.cs`)

### Peixes (`CreatureDef`)
Cada peixe do mod é um **clone** de um peixe do jogo (herda nado, mordida, rede e física), com modelo, nome, valor e
tamanho próprios:

| Campo | O que é |
|---|---|
| `Key`, `Pt`, `En` | Nome interno e exibido |
| `BaseName` | Criatura do jogo que é clonada (`Red Snapper`, `Manta`, `Blue Shark`...) |
| `Id` | ID do mod: **200 a 229** criaturas, 230+ armas. Nunca reaproveitar |
| `Worth` | Valor de venda |
| `Boss` | `None`, `Mini` ou `Boss` |
| `ExtraScale`, `Fat` | Tamanho e grossura da colisão (chefes gigantes) |
| `HpMul` | Multiplicador da vida da base |
| `ModelFile` | Modelo (padrão `fish_<key>`; chefes `boss_<key>`) |

Os modelos saem de `blender/fishgen.py` e `blender/creatures.py` (Fable).

Ao clonar, `MakeCreature`:
- aplica o modelo como malha com ossos da base (`Skinned`);
- ajusta escala, vida e tipo de chefe;
- registra o clone como prefab de rede.

**A ordem de registro tem que ser a mesma em todos os computadores** (online), por isso as listas são fixas no código.

### Iscas (`BaitDef`)
- `BaseName`: a isca do jogo que serve de molde.
- `Cost` e `Lost`: preço e chance de perder a isca.
- `Weights`: tabela de quais peixes ela pega e com que peso.

Uma isca de chefe tem uma entrada só, o chefe, com peso 10.

### Equilíbrio de valor (lição)
Compare com a escada do jogo, que cresce ~5× por isca:

| Isca do jogo | Custo | Média por peixe |
|---|---|---|
| Iniciante | $3 | $13 |
| Padrão | $15 | $63 |
| Profissional | $50 | $323 |
| Científica | $500 | $1.528 |

Peixes de uma ilha posterior ao Vulcão precisam valer mais que isso.

Cuidado com a **moeda herdada**: Char e Manta são peixes em **euro** no jogo (a economia lateral do Vulcão, de 4 a 6 €
por peixe). Um clone deles pagava em euro com valor de dólar. Hoje `MakeCreature` força dólar.

---

## 8. Etapa 7 — Corpo do chefe

1. **Modelo** (Fable, `blender/bosses_v2.py`): malha com os **mesmos ossos** da criatura base
   (a arraia tem `body`, `wing_r`, `wing_l`), exportada como `boss_<key>.htfm`.
2. **Tamanho** (`ExtraScale`).
   - Grande o bastante para impressionar e pequeno o bastante para não travar nas ilhas: a Jamanta começou com 24 m de
     envergadura e desceu para ~18 m.
   - A coruja ficou menor de propósito (mais difícil de acertar).
3. **Vida** (`HpMul`). Referência do jogo:
   - Baleia Mutante (chefe do Vulcão): **38.000**.
   - Os chefes do mod: Jamanta **52.000**, Coruja **58.500**, Megalodon **72.450**.
   - O jogo soma +50% por jogador extra sozinho.
4. **Como é chamado**:
   - **por isca**: a isca de chefe faz o jogo sortear o chefe no `boss_area`;
   - **por ninho**: a coruja usa o `AlbatrossSpawner` do jogo, com comida (peixe-gelo) largada no `deco_nest`.
5. **Morte** (`Content/BossDrops.cs`).
   - Chefes do jogo não deixam corpo: explodem e soltam troféu e carne (`BossManager.SpawnBossTrophy`).
   - Bases como arraia e tubarão deixam o corpo, impossível de carregar com 18 m.
   - O mod imita os chefes do jogo: explosão, carne para carregar, corpo some.

---

## 9. Etapa 8 — A luta do chefe

### 9.1 Especificação (Fable)
Um agente Fable leu como o jogo faz os chefes dele (`BowheadWhale`, `Spidercrab`, `Albatross`, `Manta` no
decompilado) e escreveu `docs/boss_fights.md`:
- ataques, com estados, tempos, dano, alcance, recarga e contra-jogo;
- a fase 2 em 50% da vida;
- o que roda no servidor e o que roda nos clientes;
- poses em `assets/anims/boss_<id>.anim.json`;
- efeitos em `assets/models/fx_*.htfm` (círculos de aviso, raio, onda de choque);
- folha de sons em `assets/anims/boss_sfx.json`.

### 9.2 Arquitetura no código

| Peça | Arquivo | Onde roda |
|---|---|---|
| **Cérebro**: escolhe e executa os ataques, aplica o dano | `Content/JamantaBrain.cs` | Só no servidor (anfitrião) |
| **Canal de eventos**: avisa os clientes do que desenhar | `Content/BossFx.cs` (`Send` / `OnEvent`) | Todos |
| **Efeitos e sons** | `Content/BossFx.cs` | Todos |
| **Poses** (molas nas juntas + atitude do corpo) | `Content/JamantaPose.cs` | Só no servidor; o `RigidbodySync` do jogo leva para os clientes |
| **Morte e prêmio** | `Content/BossDrops.cs` | Servidor (prêmio) + todos (explosão) |

Pontos-chave:
- **O cérebro é ligado na hora da luta**: patch em `BossManager.InitializeBossFight` chama `JamantaBrain.Attach`,
  só no servidor.
- **Sem mensagem de rede nova.** O servidor reaproveita a RPC que toda criatura já tem,
  `Creature.ObserverHit(null, ponto, parâmetros, -código)`. Um prefixo Harmony desvia o "dano negativo" para
  `BossFx.OnEvent`. Os códigos seguem `1000 + ataque × 10 + etapa` (Jamanta: 1010 a 1050).
- **Dano sempre pelo jogo**: `Server.Instance.HitPlayer` com `BossManager.GetBossDamage` (escala por número de jogadores).
- **Telegrafia**: todo ataque mostra um círculo de aviso antes (amarelo = raio, vermelho = queda ou cauda).
  - Os círculos são **sem brilho** (UV2 zerado): com emissão, estouravam o bloom perto da câmera.
- **Fase 2**: em 50% da vida, `BossManager.ToggleImmortal(true)` por ~3 s, um ataque especial, e depois recargas
  menores.
- **Poses**: a arraia do jogo não tem `Animator`; as asas são corpos com `HingeJoint`.
  - O clipe dá o ângulo-alvo da mola de cada junta e a atitude do corpo.
  - O sinal de cada junta é calculado pela geometria (eixo da junta × braço da asa).

### 9.3 Afinação
Os números do spec são o ponto de partida; a afinação vem de jogar. Na Jamanta:
1. Primeiro a vida (8.400 → 52.000).
2. Depois a agressividade: recargas encurtadas, mais dano.
3. Depois o contrário: o usuário achou que ela "spammava" e as recargas dobraram.

Hoje: ~6,5 s entre ataques (4,5 s na fase 2); Tempestade 11 s, Mergulho 13 s, Descarga 11 s, Chicote 9 s.

---

## 10. Etapa 9 — Sons

- **Só** pela ferramenta `tools/sons.py` (busca e download na biblioteca Explorar do ElevenLabs, **sem gastar
  crédito**):
  - `buscar "<termos>"`;
  - `ouvir N`;
  - `baixar N <nome>`;
  - `saldo`: conferir antes e depois; tem que ficar igual.
- Nunca gerar som e nunca abrir o site no navegador.
- O download chega cru em `assets/sounds_src/` (estéreo, 48 kHz). O mod usa **mono, 44,1 kHz, PCM 16 bits**, com o
  silêncio das pontas cortado. Converta e grave em `assets/sounds/<nome>.wav`.
- `Content/ModSounds.cs` registra cada WAV como `Arq_<nome>` no dicionário de sons do jogo, então as sequências de som
  do jogo também tocam os do mod.
- Na folha `boss_sfx.json`, todo som novo tem um `substituto` (som do jogo ou do mod) usado enquanto o arquivo não existe.

---

## 11. Etapa 10 — Progressão

- `Content/Progress.cs`: patch em `BossManager.OnBossDeath` (servidor) grava o chefe morto por save, em
  `BepInEx/config/arquipelago_progresso.json`.
- `ModIslands.IsUnlocked`: a ilha abre quando o jogo base chegou em `NeedsMaxIsland` **e** o chefe `NeedsBoss` morreu.
- `Content/Progress.Network.cs`: no online, o anfitrião manda o progresso para os convidados (senão só o anfitrião via
  a ilha nova no radar).
- Save novo com o mesmo nome apaga o progresso daquele nome.

---

## 12. Etapa 11 — Testes dentro do jogo

### A ponte de teste (`Dev/DevBridge.cs`, só com `DevMode = true`)
- O mod lê comandos de `BepInEx/plugins/ArquipelagoPerdido/dev/cmd.txt` e escreve em `dev/out/log.txt`.
- Na config, `AutoStart = solo:<ilha>` abre um save de teste direto na ilha. `AutoStart = pronto` abre o save pronto.
- Comandos de câmera e jogador: `tp`, `tpm <marcador>`, `look`, `hold <item>`, `fire`, `spawn`, `where`.
- Fotos:
  - `shot <nome>`: o que o jogador vê;
  - `camm <marcador> dx dy dz pitch yaw <nome>`: câmera livre presa a um marcador;
  - `animshot`: congela um clipe de arma num instante.

### Testes com veredito (`Dev/DevBridge.Qa.cs`, PASSOU/FALHOU no log)
| Teste | O que confere |
|---|---|
| `qa_shop` | Cada loja da ilha tem item, vitrine e preço |
| `qa_bait <isca>` | A isca sorteia os peixes certos |
| `qa_npc <id> <peixe>` | O NPC come o peixe entregue e paga ou avança a missão |
| `qa_boss <chefe>` | O chefe aparece pelo gatilho real, morre e solta o prêmio |
| `qa_luta jamanta` | Cada ataque acontece, acerta, a fase 2 entra e sai, eventos chegam, morre sem corpo e solta carne |
| `qa_prog` | A morte do chefe libera a próxima ilha |

### Armadilhas dos testes
- **Foto debaixo d'água sai toda azul**: o filtro de água do jogo cobre qualquer câmera. Tire o jogador da água.
- **Monitor que espera "partida aberta" no log antigo**: o jogo recria o `LogOutput.log` ao abrir. Espere primeiro o
  `pronto` do `dev/out/log.txt` novo e só depois mande os comandos.
- **Teste que atira para olhar algo**: o canhão explodiu o próprio jogador de teste; o teste seguinte rodou com ele
  morto e falhou por isso. Mire longe e use `/godmode` (é um liga/desliga; confira `PlayerManager.InGodMode`).
- **Nunca rodar teste enquanto o usuário joga.** Se o jogo estiver aberto, é ele. Em teste estático, só ler e compilar.

---

## 13. Como foi na prática: Recife Coral e Jamanta-Trovão

Ordem real dos acontecimentos, com o que deu errado e como foi resolvido:

1. **Modelo da ilha** (Fable): primeira versão com ~44 × 34 m de areia.
2. **Lojas**: a primeira tentativa montava as lojas com peças avulsas. O usuário pediu o padrão do jogo (itens em
   quadros de madeira).
   - Passamos a copiar os prédios `GunShop` e `Shop` inteiros da ilha 4.
   - O `GunShop` do jogo é *static batched* (a malha real some e vira "Combined Mesh"). A malha certa saiu do
     `MeshCollider`.
   - O interior ficava escuro até a sonda de reflexo ser copiada junto.
3. **Armas**: as primeiras eram reskins, e o usuário rejeitou. Viraram modelos com ossos próprios, animações novas
   (Fable) e poderes.
4. **Peixes e iscas** (Fable + registro): três peixes, minichefe Barracuda-Rei, Isca de Coral, Ouriço-Isca e Isca Trovão.
5. **Jamanta, corpo**: clone da arraia, `ExtraScale` 4,6 (24 m).
6. **Jamanta, luta**:
   - o Fable especificou Tempestade, Mergulho-Trovão, Descarga, Cauda-Chicote e fase 2;
   - o código saiu em três rodadas: primeiro o canal de eventos e três ataques, depois o chicote e as poses.
   - Teste `qa_luta`: 15/15, depois 18/18, depois 20/20.
   - Problemas que os testes acharam:
     - os círculos de aviso brilhavam demais;
     - perto da praia ela parava de atacar (a regra exigia distância mínima);
     - a foto da descarga saía azul (jogador debaixo d'água).
7. **Primeira jogada do usuário**:
   - "Raia muito fraca": vida de 8.400 → 52.000.
   - "Não dá para pegar a Jamanta": o corpo de 24 m não era carregável → morte como a dos chefes do jogo.
   - "Mais agressiva e um pouco menor": 24 m → 18 m, recargas menores.
8. **Ilha apertada e poluída** (Fable, remodelagem):
   - areia de ~63 × 55 m, `Size` 60 → 80;
   - praça livre de 18 × 10 m, caminhos de 4,5 m+;
   - 40 a 50% menos enfeites.
9. **Cassino "voando"**: o marcador `roulette` não estava no piso. A remodelagem pôs um deque de 9 × 9 m no chão, com o
   marcador na cota do piso.
10. **Balcão de peixe com degrau**: o jogador escorregava. Agora é piso único com 3,5 m livres na frente (`apron` no
    `lojas_kit.py`).
11. **"Ela spamma ataques"**: as recargas dobraram.
12. **Missão pouco clara**: as falas passaram a nomear os peixes, a isca e como entregar, e o NPC conta as entregas.

---

## 14. Lições aprendidas (checklist da próxima ilha)

- [ ] Marcadores na altura do piso; piso plano de pelo menos 3 m na frente de cada balcão.
- [ ] Prédios do jogo clonados inteiros (cuidado com malha *static batched* e sonda de reflexo).
- [ ] Peixes clonados de base em **dólar**, e valores acima da Isca Científica (~$1.500 por peixe).
- [ ] Vida do chefe acima da Baleia Mutante (38.000) e crescendo a cada ilha.
- [ ] Chefe morre como os do jogo (explosão + carne), nunca deixando corpo gigante.
- [ ] Ataques com aviso visível, sem brilho perto da câmera, e recargas de pelo menos ~6 s.
- [ ] Toda posição de jogador por `Player.Transform` (o objeto `Player` fica parado; o corpo é o `Transform`).
- [ ] Sons só por `tools/sons.py`, saldo conferido antes e depois, convertidos para mono 44,1 kHz.
- [ ] Teste `qa_*` com PASSOU/FALHOU para cada coisa nova, e fotos olhadas antes de dizer que está pronto.
- [ ] Online: todos os jogadores na **mesma versão** do zip; dano sempre pelo servidor; efeitos por evento.
- [ ] Antes do zip: `DevMode = false` e `AutoStart` vazio na config.

## 15. Build e distribuição

- `.\build.ps1`: compila, monta a pasta do plugin (dll + `models`, `sounds`, `anims`) e **instala** no jogo.
  Recusa se o jogo estiver aberto.
- `.\build.ps1 -Models`: regera os modelos pelo Blender antes.
- `.\build.ps1 -Package`: também gera `dist\ArquipelagoPerdido-<versão>.zip` (BepInEx incluído).
- Para compilar sem tocar na instalação de quem está jogando, use o `dotnet build` direto
  (ver `docs/ESTADO-2026-12-12.md`, seção 1).
- A versão fica em `Plugin.cs` (`Version`); suba a cada zip enviado, porque todos precisam da mesma.
