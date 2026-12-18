# Brief: Mesa de 21 de verdade — cartas, fichas, mesa e animações do pirata crupiê

Projeto: mod "Arquipélago Perdido" do jogo "How to Fish" (Unity, low poly, cores chapadas da paleta 32x32).
Raiz deste trabalho (worktree): dois níveis acima deste arquivo (`blender/props/..` → raiz). Linux; Blender 5.1 está
no PATH (`blender --background --factory-startup --python <script> -- <args>`); ffmpeg também.
**Ignore qualquer caminho `D:\...`** dos briefs antigos (`blender/islands/BRIEF_COMMON.md`, `blender/npcs/BRIEF_npcs.md`):
leia esses dois só pelas regras de estilo, de paleta e de esqueleto.

Não instale nada, não faça commit, **não mexa em C# (`src/`), em `blender/htflib.py`, `blender/v2lib.py`,
`blender/npcs/npclib_humanos.py`, `blender/npcs/humanos.py` nem em nenhum `.htfm` que não esteja em "Entregas"**.
Você PODE reescrever `blender/props/mesa21.py` (ele gera `assets/models/prop_mesa21.htfm`) e criar scripts novos em
`blender/props/` (ex.: `mesa21_cartas.py`, `mesa21_fichas.py`, `mesa21_anims.py`, `mesa21_previas.py`). O Claude escreve
o C# (rede, regras, câmera, cliques, trajetória das cartas) e lê os seus arquivos pelos **nomes de contrato abaixo:
nomes de partes, marcadores, células do atlas, clipes, canais e eventos são contrato, siga à risca**.

## O que muda (para você entender o todo)

Hoje a mesa de 21 do pirata (ao lado da roleta, uma em cada uma das 3 ilhas do mod) é um menu na tela. Agora o jogo
vai ser **na mesa**: o jogador senta, a câmera vai para uma **vista vertical de cima** da mesa (top-down, olhando reto
para baixo, com o pirata no alto da tela e o jogador embaixo), e ele joga clicando nas coisas da mesa: fichas para
apostar, o sapato (caixa do baralho) para pedir carta, as próprias cartas para parar, o anel "x2" para dobrar.
O **pirata crupiê** (NPC do jogo com o visual `assets/models/npc_pirata_21.htfm`) embaralha, tira as cartas do sapato e
as desliza até os lugares, vira a carta dele, paga ou recolhe as fichas e recolhe as cartas no fim. A carta voando
(trajetória, virar no ar, empilhar), as fichas voando, a câmera e os cliques são código do Claude; **o que é visual é
seu: as cartas (arte), as fichas (modelos), a mesa nova (layout do feltro + marcadores) e as animações do pirata.**

Regras do 21 que valem aqui: o pirata dá 2 cartas para o jogador (abertas) e 2 para ele (a 1ª aberta, a 2ª virada para
baixo); o jogador pede/para/dobra; depois o pirata vira a carta dele e compra até 17; paga 1:1, vinte-e-um de cara
paga 3:2. **Cada jogador joga contra o pirata numa mão só dele**: a mesa tem **3 lugares** (0, 1, 2), e para cada lugar
o pirata tem a **sua própria fileira de cartas** ("pista" do lugar) na frente dele. Com um jogador só (o caso comum), ele
senta no lugar 1, no meio.

## Eixos, escala e convenções

- Exporte com `htflib.export_model(path, objects=[...], axis="world")`: Blender (x, y, z) → Unity (x, z, y). Marcador:
  `htflib.marker(nome, (x,y,z), rot_graus)`; rot 0 = apontando para +Y do Blender, positivo = anti-horário visto de cima.
- **Mesa no Blender (igual ao `mesa21.py` atual):** jogadores em **+Y**, pirata em **−Y**, Z para cima, origem no chão.
  Tampo em D: borda reta do lado do pirata em y = −0,46, curva até y = +0,46, x de −1,02 a +1,02. Feltro em
  z ≈ 0,8805 (`TOP + 0.0205`). **Lado +X do Blender = direita do pirata = esquerda de quem joga.**
- Metros reais. **Carta: 0,090 m × 0,126 m** (proporção 5:7), deitada no feltro. **Ficha: raio 0,022 m, 0,0045 m de
  espessura.**
- **O pirata no jogo:** o NPC fica com os pés no marcador `pirata` (sugestão: (0, −0,70, 0), olhando para +Y; hoje ele
  fica em −0,95, longe demais para alcançar o feltro). O boneco é o `Character` do jogo (`blender/ref/Character.json`,
  18 ossos, bindposes) com **escala 1,25**: em pé, ombros a **1,25 m** do chão e a **x = ±0,125 m**, braço
  0,316 m + antebraço 0,284 m = **0,60 m** do ombro ao punho (osso `Hand_*`); quadril (osso `Body`, pai do tronco,
  cabeça e braços) a 0,6125 m do chão. Os ossos da malha estão em `npc_pirata_21.htfm` (axis "mesh", pesos `bw`) e as
  posições de repouso saem das bindposes (veja `BRIEF_npcs.md`). O que ele alcança: com o tronco inclinado 15° para a
  frente o ombro vai ~0,16 m para a frente; o punho tem de ficar a ≤ 0,58 m do ombro (no jogo o IK estica o braço até
  lá). **Tudo que o pirata toca (sapato, a fileira de cada lugar, o descarte, a bandeja de fichas) tem de estar ao
  alcance** com no máximo ~20° de inclinação. Confira isso numa prévia com o pirata posado.

## Entregas

### 1. Mesa nova: `assets/models/prop_mesa21.htfm` (reescreva `blender/props/mesa21.py`)

Mantenha a cara da mesa atual (barris, corda grossa, bandeira com caveira e "21", feltro verde-petróleo com arcos
dourados, castiçal de caveira com vela, garrafa de rum): o usuário gosta dela. Mude o tampo para o jogo de verdade:

- **Tire as cartas e fichas falsas** que hoje ficam nos lugares dos jogadores e na frente do pirata (o código põe as de
  verdade). Os enfeites que ficam (garrafa, castiçal, dobrões soltos, faca cravada, bandeja de fichas do pirata) vão
  para fora das áreas de jogo e **não podem tapar nada na vista de cima**.
- **Marcações no feltro** (faixas finas douradas/creme, como os arcos de hoje), para cada lugar `i`: o círculo da
  aposta, um anel menor "x2" ao lado (dobrar), o retângulo onde caem as cartas do jogador, e na frente do pirata a
  pista daquele lugar (retângulo das cartas do pirata para esse lugar). Pode escrever em blocos, se couber e ficar
  bonito, algo como "21 PAGA 3 PARA 2" e "O PIRATA COMPRA ATÉ 17" no arco (opcional; a escrita lida por quem joga).
- **Sapato** (caixa do baralho, à direita do pirata, +X), **descarte** (bandejinha/caixa onde as cartas usadas ficam,
  à esquerda do pirata, −X) e a **bandeja de fichas do pirata** (de onde saem os pagamentos), ao alcance dele.
- Os lugares: lugar 0 em +X (ângulo ~38° no arco, a esquerda de quem olha do meio), lugar 1 no meio (90°), lugar 2
  em −X (~142°); você pode ajustar ângulos e raios para caber tudo. Cada lugar tem na borda curva, do lado do jogador,
  um **espaço livre para o fichário** do jogador (5 pilhas de fichas lado a lado que o código põe ali).
- Partes (nomes exatos): `mesa` (corpo + feltro + marcações, `htf_col="box"` como hoje), `mostra_jogo` (sapato,
  descarte, bandeja do pirata, garrafa, castiçal, enfeites: o jogo contorna essa parte quando o jogador olha para a
  mesa; `htf_col="none"`), `luz` (chama da vela, `glow`). ≤ 6 000 triângulos no total.
- **Marcadores** (contrato; posição na altura em que a coisa fica, `rot` como dito):

| marcador | onde | rot |
|---|---|---|
| `pirata` | pés do pirata (chão) | 0 (olha para +Y) |
| `sapato_boca` | centro da carta de cima no momento em que ela sai do sapato, na altura dela | para onde a carta sai |
| `descarte` | centro da base da pilha de descarte (cartas caem viradas para baixo, empilhando para cima) | qualquer |
| `bandeja` | onde o pirata pega as fichas do pagamento (topo da pilha da bandeja) | qualquer |
| `aposta_0..2` | centro do círculo de aposta do lugar, na altura do feltro | topo da carta (ver abaixo) |
| `dobro_0..2` | centro do anel "x2" do lugar, no feltro | idem |
| `cartas_0..2` | centro da **1ª carta do jogador** do lugar, no feltro | **rot = direção para onde aponta o TOPO da carta** (a base fica virada para o jogador do lugar; no lugar 1, rot 180) |
| `banca_0..2` | centro da **1ª carta do pirata** na pista desse lugar, no feltro | idem (as cartas do pirata também ficam de frente para o jogador daquele lugar) |
| `ficheiro_0..2` | centro do fichário do jogador do lugar (5 pilhas lado a lado ao longo da borda), no feltro | topo apontando para o pirata |
| `lugar_0..2` | no chão, onde o jogador daquele lugar fica em pé (~0,45 m fora da borda) | olhando para a mesa |
| `camera` | centro da área que a câmera de cima tem de mostrar, na altura do feltro | 0 |

As cartas seguintes de cada mão o código espalha em leque a partir da 1ª (cada uma ~0,03 m para a direita de quem lê
e ~0,02 m para o topo), até 6–7 cartas: deixe espaço para isso nos retângulos (≈ 0,30 m × 0,17 m por mão) sem
encostar na mão vizinha. A carta do "dobrar" o código põe deitada de lado (girada 90°) em cima da mão.

### 2. Cartas: `assets/art/mesa21/cartas.png` (script `blender/props/mesa21_cartas.py`; pode desenhar em Python puro, com o
Blender, com o que preferir que já esteja instalado)

Atlas **2600 × 1400 px**, **13 colunas × 5 linhas, célula 200 × 280 px** (a carta inteira, de borda a borda, sem
transparência: os cantos arredondados são cortados pela malha no código, então deixe o que importa a ≥ 14 px da borda).
Linhas contadas **de cima para baixo na imagem**:

- linhas 0–3 = naipes na ordem do código: **0 espadas ♠, 1 copas ♥, 2 ouros ♦, 3 paus ♣**; coluna 0–12 = **A, 2, 3, …,
  10, J, Q, K** (carta `c` do jogo = linha `c / 13`, coluna `c % 13`);
- linha 4: coluna 0 = **verso Recife** (pirata: caveira e ossos cruzados, vermelho e dourado, como a bandeira da mesa),
  coluna 1 = **verso Geleira** (gelo: coruja/cristais, azul-gelo e branco), coluna 2 = **verso Cemitério** (fantasma:
  verde-espectral e preto, navio afundado/caveira), coluna 3 = **lateral do baralho** (listras finas creme e cinza, como
  a borda de um maço visto de lado: o código usa nos lados do maço e do sapato), colunas 4–11 livres (cor sólida
  qualquer), **coluna 12 = preto puro #000000** (o shader do jogo lê a emissão ali: tem de ser preto).

Tem de ser **legível de cima no jogo**: a carta aparece com ~95–110 px de altura na tela (1080p). Índice de canto grande
(número/letra + naipe, no canto superior esquerdo e repetido de cabeça para baixo no inferior direito) com ≥ 22% da
altura da carta; naipes do meio no arranjo clássico (2–10), um naipe grande no Ás. Valetes, damas e reis com **figuras
de pirata** (J = grumete/marujo, Q = rainha pirata, K = capitão; desenho simples e chapado, de brinquedo, combinando com
o jogo), grandes e com o índice bem visível. Papel creme levemente envelhecido (não branco puro), tinta vermelha e preta
fortes. Estilo plano/vetorial, sem degradê fotográfico. Se usar fonte, use uma que já exista no sistema (ex.: DejaVu) ou
desenhe os números em geometria.

### 3. Fichas: `assets/models/prop_fichas21.htfm` (script `blender/props/mesa21_fichas.py`)

Uma ficha por parte, todas no mesmo lugar: **centro na origem, deitada (face para +Z), base em z = 0, topo em
z = 0,0045, raio 0,022**. Partes (nomes exatos): `ficha_100`, `ficha_500`, `ficha_1000`, `ficha_5000`, `ficha_10000`.
Cada uma ≤ 64 triângulos (o código empilha dezenas). Cara de ficha de cassino pirata legível **de cima**: cor do corpo
forte e diferente por valor, listras/insertos na borda que aparecem também como um anel de retângulos no topo, um miolo
de outra cor. Sugestão: 100 creme com listras vermelhas, 500 vermelho, 1.000 azul-marinho, 5.000 verde, 10.000 preto com
dourado (dobrão). `htf_mat="default"`, `htf_col="none"`. Confira as cores depois do `uv_for` (creme não pode virar cinza).

### 4. Animações do pirata: `assets/anims/npc_pirata_21.anim.json` (script `blender/props/mesa21_anims.py`)

No jogo o corpo do NPC é mexido por código (respiração, olhar, falar) e **as mãos seguem alvos de IK** (o braço é
resolvido pelo IK do jogo). Por isso a animação **não** é por osso: ela dá, ao longo do tempo, **onde ficam os punhos,
para onde ele olha e quanto o tronco inclina/gira**, tudo no **espaço da mesa no Unity** (metros; x = direita do pirata,
y = altura a partir do chão, z = para o lado dos jogadores; é o Blender (x, y, z) da mesa convertido para (x, z, y)).
Monte no Blender um boneco com os ossos do `Character` (bindposes × 1,25) e a malha do `npc_pirata_21.htfm`, IK de 2
ossos nos braços, a mesa nova em volta, anime e exporte os canais. Formato:

```json
{"npc": "pirata_21", "space": "mesa", "fps": 30,
 "pronto": {"mao_d": [x,y,z], "mao_e": [x,y,z], "olhar": [x,y,z], "tronco": [inclina, gira]},
 "clips": {
   "Dar_1": {"length": 0.75, "loop": false,
             "mao_d": [[t, x, y, z], ...], "mao_e": [[t, x, y, z], ...],
             "olhar": [[t, x, y, z], ...], "tronco": [[t, inclina, gira], ...],
             "dedos_d": [[t, f], ...], "dedos_e": [[t, f], ...],
             "eventos": [[t, "pega"], [t, "solta"], [t, "som:carta_desliza"]]},
   ...}}
```

- `mao_d`/`mao_e`: posição do **osso `Hand_R`/`Hand_L` (o punho)**; os dedos ficam ~0,06 m além, na direção do
  antebraço. `olhar`: ponto para onde a cabeça aponta. `tronco`: graus; `inclina` + = para a frente (sobre a mesa),
  `gira` + = para a direita dele (+x). `dedos_*` (opcional, 0 = mão aberta, 1 = fechada/pinça) para a pose da mão.
  Chaves a cada ~1/30 s ou só nas poses (o código interpola linear; mande chaves suficientes para a curva ficar boa).
- **Pose `pronto`**: as duas mãos apoiadas na borda do lado dele, perto do centro, olhando para a mesa. **Todo clipe
  começa e termina perto da pose `pronto`** (o código encadeia os clipes e mistura 0,15 s nas pontas).
- Clipes (nomes exatos; `N` = 0, 1, 2 é o lugar) e eventos (o código faz a coisa no instante do evento):

| clipe | duração | o que é | eventos |
|---|---|---|---|
| `Embaralhar` | 2,5–3,5 s | pega o maço do descarte/sapato, embaralha (riffle com as duas mãos, ponte) e põe no sapato | `maco_mao` (maço aparece dividido nas duas mãos), `maco_junta`, `maco_sapato` (o maço volta para o sapato), sons |
| `Dar_N` | ~0,7 s | tira a carta de cima do sapato e a lança/desliza para a pista do lugar N (o código leva a carta até a mão do jogador ou até a fileira do pirata) | `pega` (a carta aparece presa na mão direita), `solta` (a carta sai voando sozinha) |
| `Virar_N` | ~0,9 s | leva a mão até a carta virada dele na pista N (2ª carta, em `banca_N` + um passo do leque) e vira | `vira` (o código vira a carta) |
| `Recolher_N` | ~1,1 s | varre as cartas do lugar N na direção dele e joga no descarte | `recolhe` (as cartas do lugar vão para o descarte) |
| `Pagar_N` | ~1,1 s | pega fichas na bandeja e empurra até a aposta do lugar N | `pega_fichas`, `solta_fichas` |
| `Cobrar_N` | ~1,0 s | estica a mão para a aposta perdida do lugar N e puxa para a bandeja | `puxa_fichas` |
| `Saudar` | ~1,8 s | alguém sentou: toca a aba do lenço/viseira, abre os braços, "senta aí, marujo" | — |
| `Rir` | ~2,0 s | a casa ganhou: gargalhada, mão na barriga, esfrega as mãos | — |
| `Lamentar` | ~2,0 s | o jogador ganhou: tapa na testa, ombros caídos, dá de ombros | — |
| `Espanto` | ~2,0 s | vinte-e-um de cara: mãos para cima, recua o tronco, olha para a carta do jogador | — |
| `Esperar` | ~3,0 s, `loop: true` | vez do jogador: tamborila os dedos na borda, olha para o jogador e para as cartas | — |

  Eventos de som: `"som:<acao>"` com `<acao>` ∈ `embaralhar`, `carta_desliza`, `carta_vira`, `fichas`, `maco_bate`
  (ponha onde o som cai no movimento; o código toca o som escolhido para a ação). O pirata não pode atravessar a mesa
  com as mãos (punho ≥ 0,03 m acima do feltro, exceto encostando nas coisas), nem esticar além do alcance.

### 5. Prévias (em `build/previews/mesa21/`; o usuário vai olhar todas)

- `mesa_cima.png`: **a vista do jogo**: câmera perspectiva olhando reto para baixo, no centro do marcador `camera`,
  1,25 m acima do feltro, FOV vertical 60°, 1600 × 900, pirata no alto da imagem; com uma partida montada: no lugar 1
  um 10♥ e um A♠ do jogador e o pirata com 7♣ aberto + 1 virada, uma pilha de 1.700 em fichas na aposta, o fichário
  com as 5 pilhas, e no lugar 0 uma mão de 3 cartas (2♦ 5♠ K♥) — para conferir legibilidade e que nada se tapa.
- `mesa_34.png`: a mesa nova 3/4 de frente, com o pirata em pé na posição `pirata` e um boneco de 1,8 m num lugar.
- `cartas_folha.png`: o atlas inteiro e, ao lado, 6 cartas no tamanho em que aparecem no jogo (~100 px de altura).
- `fichas.png`: as 5 fichas de cima e de lado, e pilhas de 1, 5 e 20.
- `alcance.png`: o pirata posado alcançando o sapato, a pista 0, a pista 2 e a bandeja (4 quadros).
- Para cada clipe: uma folha de quadros `clipe_<Nome>.png` (6–8 quadros, 3/4 de frente) e, para `Embaralhar`, `Dar_1`,
  `Virar_1`, `Pagar_1`, `Recolher_1`, `Rir`, `Lamentar`, `Espanto` e `Saudar`, um `clipe_<Nome>.mp4` (30 fps, 960 × 540,
  3/4 de frente, mostrando a carta/fichas de mentira nos eventos para ver se casa).

Rode tudo, **OLHE cada imagem** (abra o PNG) e itere até ficar bonito, legível e coerente com o jogo.

## Saída final

Escreva no arquivo de saída (`-o`) um resumo curto: arquivos criados; triângulos de cada parte; **a posição (Unity) e
rot de cada marcador da mesa** (copie do JSON exportado); a pose `pronto`; a lista de clipes com duração e os instantes
dos eventos; e qualquer limitação ou coisa que o código precise saber (ex.: a altura certa de uma carta saindo do
sapato). Não escreva relatório em outro lugar.
