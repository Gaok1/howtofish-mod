# Brief: lojas no padrão do jogo nas 3 ilhas do mod

Leia antes: `BRIEF_COMMON.md`, `BRIEF_recife.md`, `BRIEF_geleira.md`, `BRIEF_cemiterio.md`, `../htflib.py` inteiro
e os scripts `recife.py`, `geleira.py`, `cemiterio.py` (são seus nesta tarefa: só você os edita).
NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada. Outros agentes mexem em `blender/npcs/*`,
`blender/weapons/boat_pirata.py` e `blender/baits/*` ao mesmo tempo: não toque neles.

## Por quê
Toda ilha do jogo vende ~35 coisas, separadas em **pontos de venda** com móveis próprios (prateleira, balcão,
parede de armas, píer). As nossas ilhas só têm uma fileira de 8 itens (`shop_1..8`), e isso não parece ilha do jogo.

Como o jogo faz (ilha 4 e 5, posições reais dos itens):
- **Balcão de iscas**: 8–10 iscas lado a lado/em degraus numa bancada pequena, perto do píer (itens a ~0.2–0.4 m
  um do outro, em 2 níveis).
- **Armaria**: armas deitadas numa parede/expositor (faca, soco-inglês, pistola, escopeta, SMG, rifle…) a
  ~0.4–0.6 m entre si, **mais** um balcão com acessórios (miras, carregador, supressor) e os dois upgrades
  (afiação e munição).
- **Mercadinho / quiosque**: rádio, cerveja, mapa, disco, bola, dinamite, varas de pescar (varas ficam em pé
  num suporte), ficha do caça-níquel.
- **Doca de motores**: 2–3 motores de popa expostos no píer, perto do barco, + radar do barco.
- Caça-níquel (máquina grande) e roleta (mesa ~3×2 m com espaço em volta) na área de cassino.
- Churrasqueira com o churrasqueiro (NPC parado do lado).

## O que fazer em CADA ilha (recife, geleira, cemiterio)
Mantenha tudo o que existe (inclusive `shop_1..8`, `npc_main`, `npc_2`, spawns, boss_area…). Acrescente
4 construções pequenas no tema da ilha, perto da área do píer/loja atual, com caminho andável entre elas
(o jogador anda; nada de degraus altos > 0.35 m sem rampa), e os marcadores abaixo **em cima** dos móveis
(a origem do marcador = ponto de apoio do item; o item é colocado ali exatamente, então a superfície tem que
estar na altura do marcador). `rot` = para onde o item "olha" (de frente para quem compra).

| Ponto | Móvel (no tema da ilha) | Marcadores |
|---|---|---|
| Balcão de iscas | bancada/barraca com 2 níveis | `bait_1` … `bait_12` (espaçamento ≥ 0.35 m) |
| Armaria | parede/expositor de armas + balcão | `gun_1` … `gun_10` (armas deitadas, espaçamento ≥ 0.55 m, item até 1.5 m de comprimento), `att_1` … `att_6` (acessórios, ≥ 0.3 m), `upg_sharp`, `upg_ammo` |
| Mercadinho | quiosque/balcão + suporte de varas | `store_1` … `store_8` (≥ 0.35 m), `rod_1`, `rod_2` (varas em pé, 2 m de altura livre) |
| Doca de motores | trecho do píer com cavaletes | `dock_1`, `dock_2`, `dock_3` (motores ~1 m, ≥ 1.2 m entre si) e `dock_radar` |
| Cassino | piso livre | `roulette` (centro de uma área livre de 5×4 m, plana) e `npc_3` (crupiê, ao lado da roleta) |
| Churrasco | churrasqueira no tema | `grill` (em cima da grelha) e `npc_grill` (no chão ao lado) |

Tema dos móveis: Recife = bambu, palha, tábuas claras, conchas; Geleira = madeira escura, neve no telhado,
blocos de gelo, peles; Cemitério = tábuas de navio, barris, caixotes, lanternas `glow` verdes, velas rasgadas.
Coloque placas simples (tábua com ícone, sem texto) em cada ponto: isca/anzol, arma, sacola, hélice, dados.

Colisão: móveis com `htf_col` igual aos outros prédios do script (o jogador não pode atravessar balcões).
Orçamento: a ilha pode crescer até ~+6000 triângulos.

## Saída
- Rode os 3 scripts e reexporte `assets/models/island_<id>.htfm` (mesmo nome, sobrescreve).
- Prévias: `build/previews/lojas_<id>.png` — vista 3/4 de cima mostrando os 4 pontos de venda com os
  marcadores visíveis (pequenas esferas/etiquetas só na prévia, não no modelo exportado).
- OLHE as prévias (Read) e itere até ficar bonito e legível.
- No fim responda: lista de marcadores novos por ilha (nome, posição, rot), triângulos antes/depois, e
  qualquer marcador antigo que tenha mudado de lugar.
