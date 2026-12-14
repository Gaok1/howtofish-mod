# Peixes novos das ilhas — design

Versão alvo: 1.2.3. Elenco aprovado pelo dono em 14/12/2026 ("gostei, tá tudo legal").

## Por quê
O dono: as ilhas do mod têm pouco peixe (Recife 6, Geleira 3, Cemitério 3; o jogo tem 10/11/13/6 por ilha), e
ele pesca peixe que não é da ilha. Cada ilha do jogo traz peixes novos com comportamento marcante. Ele quer bicho
esquisito: peixe de coral deformado, estrela-do-mar que ataca girando.

## Decisão (aprovada)
- **Mistura de B com C:** um peixe **assinatura** por ilha, com comportamento próprio (código novo); o resto é
  **reskin** dos comportamentos do jogo (o que se debate — `Fish` — e o que avança mordendo — `AttackingFish`).
- Meta: **~10 peixes comuns por ilha** (média das ilhas do jogo).
- **Sem peixe de fora da ilha:** as lojas do mod deixam de vender iscas do jogo (fica só o Cachorro-quente dos
  caranguejos). As iscas do mod já só pescam peixes da própria ilha.

## Regras de número (da correção de economia)
- Média ponderada do valor da isca comum de cada ilha mantida (~$2.000 Recife, ~$3.400 Geleira, ~$5.300 Cemitério).
- Vida ~0,45 × valor; o raro é frágil (~0,15 × valor), como o Peixe-anão do Vulcão.
- Valores e pesos abaixo são ponto de partida; o builder recalcula a média e ajusta.

## Elenco

Base = peixe do jogo clonado (dá o esqueleto, a animação e o comportamento). ⭐ = assinatura.

### Recife Coral (6 existentes + 4)
| id | Nome | Base | Papel | Valor / peso | Ideia visual |
|---|---|---|---|---|---|
| `estrela` | ⭐ Estrela-do-mar Giratória | `Sea Urchin` (AttackingFish) | assinatura | $2.600 / 5 | estrela de 5 braços laranja-coral com pintas, ventosas embaixo, carinha brava; **ataca girando no próprio eixo como shuriken** |
| `coral_deformado` | Peixe-coral Deformado | `Bass` | se debate | $1.500 / 10 | corpo encaroçado, coral rosa/roxo brotando das costas e da cabeça, um olho maior que o outro |
| `pedra_coral` | Peixe-pedra-de-coral | `Stonefish` | morde | $2.300 / 7 | peixe-pedra coberto de coral e alga, quase uma pedra viva, boca enorme |
| `dragao_folhado` | Dragão-marinho-folhado | `Seahorse` (malha `Horse`) | raro | $4.200 / 3 | cavalo-marinho com abas de folha verde-amarela pelo corpo todo |

### Geleira do Norte (3 existentes + 7)
| id | Nome | Base | Papel | Valor / peso | Ideia visual |
|---|---|---|---|---|---|
| `patinador` | ⭐ Peixe-Patinador | `Dripper` (RunningFish; malha `DripFish`, rígida) | assinatura | $3.800 / 5 | peixe achatado azul-gelo com barriga lisa de "patins"; **solto no gelo, sai deslizando como disco de hóquei de volta para a água**; patins de gelo no lugar do tênis do Dripper |
| `bacalhau_artico` | Bacalhau-do-Ártico | `Cod` | se debate | $2.400 / 12 | bacalhau prata-azulado com geada nas nadadeiras |
| `salvelino` | Salvelino-ártico | `Salmon` | se debate | $2.800 / 10 | barriga laranja-vivo, costas verde-escuras com pintas claras |
| `linguado_polar` | Linguado-polar | `Halibut` | se debate | $3.000 / 9 | linguado branco-neve, olhos dos dois do mesmo lado, manchas cinza |
| `peixe_lobo` | Peixe-lobo | `Anglerfish` | morde | $4.000 / 7 | cabeção, dentes de lobo para fora, cinza-azulado com listras |
| `lanterna_artico` | Peixe-lanterna-ártico | `Piranha` | morde | $3.600 / 6 | pequeno, escuro, pontinhos `glow` ciano pelo corpo |
| `truta_cristal` | Truta-de-cristal | `Pike` | raro | $6.500 / 3 | truta translúcida de gelo facetado, `glow` suave |

### Cemitério de Navios (3 existentes + 7)
| id | Nome | Base | Papel | Valor / peso | Ideia visual |
|---|---|---|---|---|---|
| `baiacu_mina` | ⭐ Baiacu-Mina | `Pufferfish` | assinatura | $6.000 / 5 | baiacu verde-musgo com cracas e rebites; **incha até virar uma mina naval espetada e explode se não morrer a tempo** |
| `peixe_garrafa` | Peixe-na-Garrafa | `Bluegill` | se debate | $4.000 / 10 | peixinho dentro de uma garrafa de rum verde com rolha |
| `linguado_remendado` | Linguado-Remendado | `Halibut` | se debate | $4.400 / 9 | linguado costurado com remendos de pano e um tapa-olho |
| `bacalhau_zumbi` | Bacalhau-Zumbi | `Cod` | se debate | $3.600 / 10 | bacalhau verde-podre com costelas à mostra num lado |
| `lanterna_abissal` | Lanterna-Abissal | `Anglerfish` | morde | $5.600 / 7 | peixe-pescador com lanterna de navio (verde) na antena |
| `enguia_corrente` | Enguia-Corrente | `Eel` | morde | $5.200 / 7 | enguia enrolada em corrente enferrujada, elos no corpo |
| `peixe_fantasma` | Peixe-Fantasma | `Gar` | morde | $5.000 / 6 | translúcido verde-fantasma, contorno brilhante |

Existentes continuam (Recife: leão, cirurgião, moreia, borboleta, trombeta, garoupa; Geleira: gelo, pinguim,
groenlândia; Cemitério: esqueleto, pirata, dobrão).

## Assinaturas (código novo, lado C#)
- **Estrela Giratória:** no ataque (pulo do `AttackingFish`), o modelo gira rápido no eixo vertical; acerto com
  dano um pouco maior que a média dos mordedores da ilha. Só visual + dano; a física do pulo é a do jogo.
- **Peixe-Patinador:** solto em terra/gelo, desliza (atrito baixo, velocidade de corrida do `RunningFish`) em
  direção à água mais próxima; se chegar, foge (some). O jogador tem que pegar ou matar antes.
- **Baiacu-Mina:** depois de fisgado/solto, incha em ~4 s (escala + espinhos); se não morrer até o fim, explode
  com a explosão do mod (`WeaponPowers.Blast`, sem os 5% e sem peixes) e some. Morto antes, fica o corpo normal.
  Se a classe `Pufferfish` do jogo (feita para chefe) não servir para peixe comum, usar `AttackingFish` + escala.

## Modelos (o que os agentes de modelagem entregam)
- Padrão de qualidade: o pinguim da Geleira (`blender/critters/pinguim.py`), não os peixes atuais do mod — o dono
  achou estes com cara de IA genérica. Brief completo: `blender/peixes/BRIEF.md`; kit comum:
  `blender/peixes/plib.py` (ferramentas do pinguim adaptadas, olho, exportação com ossos, folha de comparação com o
  peixe do jogo). Os peixes novos não usam `fishgen.py`.
- Saídas: `assets/models/fish_<id>.htfm` e `fish_<id>_drip.htfm`; um script por espécie em `blender/peixes/<id>.py`;
  folhas em `build/previews/peixes/`.
- **Drip = piada própria da espécie**, como no jogo (Gar-drip é um carrinho, Pike-drip uma bicicleta, Clownfish-drip
  tem peruca de palhaço), e não óculos + corrente para todos.
- Malhas do jogo conferidas nos assets: o Seahorse usa a malha `Horse` (com ossos); o Ouriço (`SeaUrchin`) e o
  Dripper (`DripFish` + tênis `ShoeL`/`ShoeR`) são **rígidos** (MeshFilter). Refs extraídas para `blender/ref/`.
  O Patinador troca o tênis do Dripper por **patins de gelo**.
- *Lado C# (builder):* o `ApplyModel` de hoje só troca SkinnedMeshRenderer; Estrela e Patinador precisam de um
  caminho para MeshFilter (corpo + patins no lugar de `ShoeL`/`ShoeR`). O Baiacu-Mina traz os chifres da mina numa
  parte própria, mostrada ao inflar.

## O que fica com o builder
IDs novos (há vagas em 208–209, 216–219, 226–229, 237+); pesos finais; números das assinaturas (tempos, dano,
velocidade); a lista exata de iscas vanilla que sai de cada loja.
