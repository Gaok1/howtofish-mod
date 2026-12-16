# Brief: gatling de arpões, rodada de conceitos (3 ideias, liberdade criativa)

Você é o **diretor de arte** desta rodada. O usuário pediu **três ideias diferentes** e vai escolher a melhor. A
liberdade criativa é sua: silhueta, mecanismo, materiais e piadas visuais. **Só modelo, prévia e storyboard. Nada
de C#**, porque o Claude integra tudo depois, na ideia escolhida.

## O que é
O **Arpão Baleeiro** (id 231, a arma de fogo do mod, base Sniperrifle) ganha um **modo gatling**. É um kit que o
jogador **monta em cima do arpão e tira quando quiser** (toggle), com animação de colocar e de tirar. Montado, o
arpão dispara uma chuva de arpõezinhos (cada um vale ~1/4 do arpão normal, ~8 tiros por segundo).

**Por quê:** a Jamanta-Trovão (chefe do Recife) só fica parada na superfície por 0,45 a 0,9 s depois de cada
mergulho. O arpão dá um tiro a cada ~2,4 s e quase sempre perde a janela. A gatling deixa acertar nesse tempo, sem
nerfar a chefe.

## O que o usuário imagina (respeite)
- **Uma manivela que gira um tambor, e o tambor vai disparando** conforme gira.
- **Cara de gambiarra, de engenhoca**: improvisada, amarrada e pregada no arpão por um baleeiro maluco. Nada de
  arma industrial limpa.
- **Munição comprável**: um **feixe** de arpõezinhos **amarrados lado a lado (em paralelo)** com corda. Cada feixe
  é um item do inventário, a gatling consome o feixe, e tem de dar pra ver como ele entra ou alimenta o tambor.

## O que entregar, por ideia (A, B e C, bem diferentes entre si)
1. **O kit montado sobre o arpão atual.** Construa o arpão no Blender como ele é hoje: `arpao()` em
   `blender/weapons/weapons_v2.py`, e o carregador em `blender/weapons/arpao_mag.py`. Monte o kit em cima e mostre
   como ele se prende (abraçadeiras, corda, pregos, cinta de couro, o que você quiser).
2. **O feixe** (a munição) como modelo à parte, do jeito que fica no chão ou no inventário.
3. **O ciclo de tiro em 4 quadros:** a manivela gira, o tambor avança e um arpãozinho sai. Diga onde a **mão
   esquerda** fica enquanto gira a manivela (a direita segue no punho e no gatilho).
4. **A montagem em 4 a 6 quadros:** o kit sai de algum lugar (costas, cinto, caixote, o que achar engraçado),
   encaixa no arpão e trava. A **desmontagem** pode ser o inverso, ou outra coisa se for mais divertida.
5. **Quantos arpõezinhos o feixe leva** no seu desenho (algo entre 8 e 16) e como o feixe vazio sai.

Prévias em `build/previews/gatling/` (crie a pasta):
- `conceito_<a|b|c>_perfil.png`: perfil da arma com o kit, fundo neutro;
- `conceito_<a|b|c>_fp.png`: **vista de primeira pessoa**, como o jogador vê; copie a câmera de
  `render_arpao_models` em `blender/weapons/anims_v2.py`, que gerou `build/previews/model_arpao_mag_fp.png`;
- `conceito_<a|b|c>_feixe.png`: o feixe;
- `conceito_<a|b|c>_tiro.png` e `conceito_<a|b|c>_montagem.png`: tiras de quadros (storyboard). Um GIF é bônus.
- `comparacao.png`: as três lado a lado, em perfil e em primeira pessoa, com o nome de cada uma escrito.

Rode, **olhe as imagens e itere** até cada ideia ficar legível e com graça.

## Limites (não negociáveis)
- **A mira não pode sumir.** O jogo não tem retícula na tela: quem mira é a alça do arpão, um anel atrás e um
  túnel com conta na frente, no topo do cano (`src/ArquipelagoPerdido/Content/HarpoonSight.cs`, modelos
  `assets/models/sight_arpao_*.htfm`). A linha da câmera por cima do cano até a alça da frente tem de ficar livre.
  A vista em primeira pessoa precisa mostrar isso.
- **Primeira pessoa legível:** o kit pode ser grande e ridículo, mas não pode tapar o centro da tela.
- **Estilo do jogo:** low poly facetado, cores chapadas da paleta (`blender/palette.png`, `htflib.palette()`),
  formas gordinhas e legíveis. Referências em `build/previews/ref_fish.png`, `ref_boat.png` e
  `model_arpao_mag_perfil.png`.
- **Orçamento:** até ~1.500 triângulos no kit e ~400 no feixe. Peças que se mexem (manivela, tambor, trava etc.) ficam
  como objetos separados, com nomes claros, porque depois vão para ossos.
- **Escala:** o arpão tem ~1,3 m. Use metros, com +Y para a frente (cano) e +Z para cima, como em `arpao_mag.py`.
- **Só arquivos novos:** `blender/weapons/gatling_conceitos.py` (e ajudantes `gatling_*.py`, se precisar) e
  `build/previews/gatling/`. **Não** edite `htflib.py`, `weapons_v2.py`, `arpao_mag.py`, `anims_v2.py` nem nada
  em `src/`, `assets/` ou `docs/`. Não exporte `.htfm` nesta rodada. Sem git.
- **Ambiente:** Linux, com o Blender 5.1 no PATH (`blender --background --factory-startup --python <script>`).
  Ignore os caminhos `D:\` e `C:\` de `blender/islands/BRIEF_COMMON.md`, mas leia as seções "Ferramentas e regras" e
  "Estilo do jogo" dele, e leia `blender/htflib.py` inteiro.

## No fim, responda (em português)
Para cada ideia:
- nome e pitch em 2 ou 3 linhas;
- como prende no arpão;
- o ciclo de tiro;
- onde fica a mão esquerda;
- a montagem e a desmontagem;
- o feixe (quantos arpões, como entra, como sai vazio);
- peças móveis;
- triângulos;
- caminhos das imagens.

Depois diga qual você recomenda e por quê, e o que ficou difícil ou de fora.
