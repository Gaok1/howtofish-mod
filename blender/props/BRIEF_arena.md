# Brief: peças da Arena de tiro (Arquipélago Perdido, How to Fish)

Leia antes: `blender/islands/BRIEF_COMMON.md` (só as seções "Ferramentas e regras" e "Estilo do jogo") e
`blender/htflib.py` inteiro. NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada. Outros agentes podem
estar mexendo em `blender/props/jackpot*` ao mesmo tempo: não toque neles.
Seus arquivos: `blender/props/arena.py` (e um `arenalib.py` se quiser).

## Como o jogo usa
Os amigos montam uma **arena portátil** em qualquer ilha para um tiroteio valendo dinheiro: quem montar a arena
define a entrada, todos pagam, lutam dentro do ringue e o último vivo leva o pote. O código C# (outro agente)
monta o ringue em volta do ponto escolhido, com raio ~16 m: **estacas** a cada ~3 m ligadas por corda (a corda é
desenhada pelo código entre os marcadores), 4 **tochas**, 1 **placa** grande na entrada e 4–5 **barricadas** de
cobertura espalhadas dentro. Cada peça é colocada sozinha e apoiada no chão por raycast, então cada uma é um
arquivo, com origem no pé e base que aguente terreno levemente inclinado (pés que "afundam" ~15 cm abaixo de z 0).
Estilo: arena pirata improvisada de vila de pescadores: madeira de navio, cordas, caveiras, barris, pólvora.

1 unidade = 1 m. Origem (0,0,0) = chão no centro da base da peça. A frente de cada peça olha para **+Y do
Blender** (o código vira +Y para o centro da arena).

## Arquivos (`htflib.export_model(path, objects=[...])`, eixo padrão "world")
| arquivo | partes (nome do objeto → htf_mat / htf_col) | descrição |
|---|---|---|
| `assets/models/prop_arena_estaca.htfm` | `estaca` → default / box | estaca de madeira grossa (~0,18 m), 1,3 m de altura, ponta lascada, uma argola de ferro na altura da corda. ≤ 120 tris |
| `assets/models/prop_arena_tocha.htfm` | `poste` → default / box; `chama` → glow / none | poste de 2,2 m com um braseiro/cesto de ferro no topo e a chama laranja-amarela low poly (2–3 lâminas) dentro. A chama é uma parte separada para o código piscar. ≤ 300 tris |
| `assets/models/prop_arena_placa.htfm` | `placa` → default / box; `luzes` → glow / none (opcional) | portal de entrada: dois postes grossos de 3,2 m e uma tábua larga (~3,6 m × 1,0 m) no alto, entre z 2,1 e 3,1, com um **painel central escuro e liso** (o código escreve "ARENA" e o pote por cima), duas pistolas cruzadas e uma caveira de madeira nas pontas. ≤ 700 tris |
| `assets/models/prop_arena_barricada.htfm` | `barricada` → default / box | cobertura para se esconder: pilha de 2 caixotes + 1 barril de pólvora com caveira + sacos de areia, ~2,0 m de largura (X), ~0,9 m de fundo, ~1,3 m de altura (o jogador agachado some atrás). ≤ 500 tris |

## Marcadores (`htflib.marker("nome", (x,y,z), rot)`; a função já põe o prefixo `M_`)
| arquivo | marcador | onde |
|---|---|---|
| estaca | `corda` | centro da argola, onde a corda passa |
| placa | `texto` | centro da face frontal do painel escuro, 1 cm à frente dela |

## Prévia
`build/previews/prop_arena.png` (`htflib.render_preview(..., water=False)`): as quatro peças lado a lado numa cena
só (para a prévia pode importar/duplicar; exporte cada arquivo antes de montar a cena) e, atrás delas, um arco de
6 estacas ligadas por cilindros finos de corda (temporários, nome começando por `_dbg`, não exportados), para ver
como o ringue fica. OLHE a imagem e itere até ficar bonito e legível de longe. No fim responda: arquivos,
triângulos por parte, caixas (min/max em espaço Unity) e posição dos marcadores.
