# Brief: modelos das iscas do mod (Arquipélago Perdido, How to Fish)

Leia antes: `blender/islands/BRIEF_COMMON.md` (seções "Ferramentas e regras" e "Estilo do jogo") e `blender/htflib.py`
inteiro. NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada. Outros agentes mexem em `blender/islands/*`,
`blender/npcs/*` e `blender/weapons/boat_pirata.py` ao mesmo tempo: não toque neles.
Seus arquivos: `blender/baits/baits.py` (uma função por isca) e, se quiser, `blender/baits/baitlib.py`.

## Como o jogo usa
A isca é UMA malha estática (sem ossos) que o jogo põe no anzol, na mão e no inventário, com o material padrão do
jogo (paleta, `htf_mat="default"`; `"glow"` só em detalhes que brilham). Cada isca do mod copia uma isca do jogo
(mesmo ponto do anzol), então **o modelo precisa ter o mesmo tamanho, orientação e origem da isca base**:

Caixas das iscas do jogo, no espaço da malha Unity (centro e meia-extensão em metros, eixos x, y, z):
| isca base | centro | meia-extensão |
|---|---|---|
| Standard Lure | (0, 0.001, -0.023) | (0.020, 0.024, 0.122) |
| Professional Lure | (0, 0.015, -0.016) | (0.021, 0.067, 0.135) |
| Scientific Lure | (0, -0.005, -0.012) | (0.020, 0.017, 0.112) |
| Standard Boss Lure (malha "Standard Lure") | igual Standard Lure | |
| Professional Boss Lure (malha "Professional Lure") | igual Professional Lure | |
| Coconut | (0, -0.003, -0.007) | (0.096, 0.101, 0.093) |
| CrabCarcass | (-0.017, -0.008, -0.008) | (0.110, 0.023, 0.090) |

Ou seja: iscas artificiais são compridas no eixo **Z da malha** (~0.24 m), finas em X/Y; a origem fica perto do centro.
Exporte com `htflib.export_model(path, objects=[...], axis="mesh")` (Blender (x,y,z) → malha (x,-y,z)): modele no
Blender com o comprimento em Z. Pode passar um pouco do tamanho (até +30%), nunca menos que 70%.
Orçamento: 150–700 triângulos. Formas legíveis de longe, cores fortes, chanfros, estilo gordinho do jogo.

## Iscas (saída `assets/models/bait_<id>.htfm`)
| id | nome | base | ideia |
|---|---|---|---|
| `coral` | Isca de Coral | Standard Lure | isca artificial feita de um galhinho de coral rosa/laranja com olhinho e garatéia |
| `ourico` | Ouriço-Isca | Standard Lure | ouriço-do-mar roxo com espinhos curtos, preso num arame (atrai a Barracuda-Rei) |
| `trovao` | Isca Trovão | Standard Boss Lure | água-viva azul elétrica com tentáculos em zigue-zague, núcleo `glow` amarelo |
| `congelada` | Isca Congelada | Professional Lure | camarão preso dentro de um cubo de gelo azul-claro facetado |
| `krill` | Bola de Krill | Professional Lure | bolota de krill rosa congelado com cristais de gelo (atrai o Narval Bravo) |
| `fantasma` | Isca Fantasma | Scientific Lure | peixinho-isca translúcido verde-água com esqueleto aparente e olhos `glow` verdes |
| `moeda` | Dobrão Amaldiçoado | Scientific Lure | moeda de ouro pirata grossa com caveira, furada no anzol, brilho `glow` verde fraco nas bordas (atrai Tubarão-Fantasma e Orca-Mirim) |
| `carcaca` | Carcaça de Baleia | CrabCarcass | pedaço de costela de baleia com carne vermelha e ossos brancos, mais alto que a CrabCarcass (atrai o Megalodon) |

## Prévia
`build/previews/baits.png`: as 8 iscas lado a lado, grandes, com o nome embaixo, no mesmo estilo de
`build/previews/weapons.png` (veja `blender/weapons/previews.py`). OLHE (Read) e itere até ficar bonito.
No fim responda: arquivos, triângulos e caixa (centro/meia-extensão no espaço da malha) de cada isca.
