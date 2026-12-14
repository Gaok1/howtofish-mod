# Brief: máquina de Jackpot de peixe (Arquipélago Perdido, How to Fish)

Leia antes: `blender/islands/BRIEF_COMMON.md` (só as seções "Ferramentas e regras" e "Estilo do jogo") e
`blender/htflib.py` inteiro. NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada. Outros agentes podem
estar mexendo em `blender/props/arena*` ao mesmo tempo: não toque neles.
Seus arquivos: `blender/props/jackpot.py` (e um `jackpotlib.py` se quiser).
Saída: `assets/models/prop_jackpot.htfm` (`htflib.export_model(path, objects=[...])`, eixo padrão "world").

## Como o jogo usa
Uma máquina caça-níquel de cassino pirata que fica numa vila das ilhas do mod, ao lado da roleta. O jogador põe
peixes mortos numa **bandeja/balança** ao lado da máquina (como a mesa da roleta do jogo), olha para a alavanca e
aperta E. Três rolos giram e mostram peixes; se der jackpot ela paga o pote acumulado.
O código C# (outro agente) carrega o .htfm com `Htfm.Spawn`, cria os **rolos** (tambores com peixes 3D) e os
**textos** (pote e aposta) nos marcadores, e gira a alavanca em volta do marcador dela. Você modela só o móvel.

## Origem, escala e orientação
- 1 unidade = 1 m. Origem (0,0,0) = chão, no centro da base do gabinete. z = 0 é o chão (não é o mar).
- A **frente** da máquina (onde o jogador fica) olha para **+Y do Blender**.
- Gabinete ~1,0 m de largura (X), ~0,75 m de profundidade (Y), ~2,1 m de altura até o topo do letreiro.

## Partes (objetos exportados; o nome do objeto vira o nome da parte, use exatamente estes)
| objeto | htf_mat | htf_col | o que é |
|---|---|---|---|
| `gabinete` | default | box | corpo da máquina: madeira escura de navio, cantos e frisos dourados, painéis vermelho-vinho, uma caveira dourada pequena no topo, pés grossos. Na frente, entre z 1,05 e 1,50, uma **janela escura e funda** (recuo de ~8 cm, fundo preto-azulado) onde ficarão os 3 rolos. Acima dela, entre z 1,70 e 2,05, um **painel do letreiro** plano e escuro (o texto é desenhado pelo código por cima), com moldura dourada |
| `lampadas` | glow | none | 10–16 bolinhas/lâmpadas amarelas em volta do letreiro (e algumas na moldura da janela) |
| `alavanca` | default | none | alavanca no lado direito (+X) do gabinete: haste metálica grossa saindo de um cubo-dobradiça e uma bola vermelha grande na ponta (~0,12 m de raio). Em repouso aponta para cima e levemente para a frente. A dobradiça é o pivô (veja marcador). |
| `bandeja` | default | mesh | balança/bandeja de apostas **à esquerda (−X)** da máquina, separada dela por ~0,15 m: plataforma baixa de madeira com borda (mureta) de ~8 cm, tampo útil de **2,0 m (X) × 1,4 m (Y)** com superfície em z ≈ 0,45. Peixes grandes (tubarões de 2–3 m) têm de caber deitados ou quase. Pés grossos ou um baú embaixo, um mostrador de balança redondo (estilo relógio de latão) na lateral voltada para a frente |

Orçamento total: ≤ 3 000 triângulos. Cilindros de 6–10 lados, chanfros, levemente torto/gordinho como o jogo.
Cores fortes e legíveis de longe (vermelho, dourado, madeira escura). Confira se o `uv_for` não trocou as cores.

## Marcadores (`htflib.marker(nome, (x,y,z), rot)`, rot 0 = olhando para +Y)
| marcador | onde |
|---|---|
| `M_rolo_1`, `M_rolo_2`, `M_rolo_3` | centro de cada rolo, da esquerda para a direita, dentro da janela. Rolos com eixo em X, raio 0,15 m, espaçados 0,27 m; o centro fica ~0,10 m atrás da face da janela, para o tambor aparecer só pela abertura |
| `M_letreiro` | centro da face frontal do painel do letreiro, 1 cm à frente dela |
| `M_aposta` | centro de uma faixa escura logo abaixo da janela (z ≈ 0,95), 1 cm à frente da face, onde o código escreve "Aposta $X" |
| `M_alavanca` | centro da dobradiça da alavanca (o código gira a parte `alavanca` em volta do eixo X que passa aqui) |
| `M_bandeja` | centro do tampo útil da bandeja, na altura da superfície (z ≈ 0,45) |
| `M_jogador` | no chão, ~0,9 m à frente da alavanca: onde o jogador fica para puxar |

Crie com `htflib.marker("rolo_1", ...)` (sem o `M_`: a função já põe o prefixo e o .htfm sai como `rolo_1`).

## Prévia
`build/previews/prop_jackpot.png` (`htflib.render_preview(..., water=False)`), vista 3/4 de frente, de perto,
mostrando máquina + bandeja. Antes de renderizar, ponha 3 cilindros temporários dourados nos rolos e um
peixe-caixa qualquer na bandeja (nomes começando por `_dbg`) e NÃO os exporte. OLHE a imagem e itere até ficar
bonito. No fim responda: arquivo, triângulos por parte, posição de cada marcador (espaço Unity, do `[htf]`/JSON).
