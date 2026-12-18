# BRIEF: névoa volumosa da Coruja-mãe (Astra)

Contexto: a Coruja-mãe (`assets/models/boss_coruja_mae.htfm`, 8x o filhote, ~39 m de envergadura) luta dentro de uma
névoa densa. Hoje a névoa em volta dela usa `assets/art/coruja_mae/nevoa_tufos.png` (4 tufos de cúmulo) e o usuário
reprovou: "os tufos/névoa em volta dela não estão convencendo; tem que parecer uma névoa densa e volumosa que envolve o
corpo gigante, não tufos soltos/recortados". A distribuição e o movimento são do código (Claude); a textura é sua.

## Como o jogo usa a textura (para você acertar o desenho)

- ~110 billboards virados para a câmera (quads em pé), material "Universal Render Pipeline/Unlit" transparente, mistura
  alfa normal (SrcAlpha, OneMinusSrcAlpha), sem cor de vértice. Cor do material ~(0.86, 0.90, 0.95) multiplicando o RGB
  da textura. O fog do jogo (exp2, claro) entra por cima.
- Cada billboard é baixo em opacidade (0,25 a 0,5) e eles se sobrepõem em camadas: o volume vem da soma. Tamanho de
  8 a 25 m (raio), presos aos ossos (corpo, asas, cauda, cabeça), giro aleatório no plano da tela, girando devagar e
  "respirando" (escala oscilando). Os de asa se arrastam atrás dela.
- O código recorta a folha em N células quadradas iguais numa linha só (N = largura / altura), reduz cada célula para
  128 px e replica em 10 níveis de opacidade (o Unlit do URP ignora cor de vértice). Então: sem textos, sem margens
  entre células, sem padding fora do quadrado.

## Entregas

1. `assets/art/coruja_mae/nevoa_volume.png` — uma linha de 6 células quadradas de 256x256 (1536x256), RGBA 8 bits,
   alfa reto (não pré-multiplicado).
   - Células 1 a 4: massas de névoa espessa, volumosas, de contorno orgânico (fbm com 3 a 5 oitavas), densidade interna
     variando (miolo mais denso, buracos e veios mais ralos). Um pouco mais clara em cima e um cinza claro embaixo, para
     ler como volume (RGB sempre entre 0,72 e 1,0; nunca escuro).
   - Células 5 e 6: fiapos alongados (proporção ~3:1, deitados na horizontal) para o rastro atrás das asas.
   - O que fazia os tufos antigos parecerem recortados e precisa sumir: borda nítida, silhueta de recorte, disco
     redondo, cúmulo com contorno de desenho. Aqui o alfa cai em gradiente suave e longo (pense em fumaça/neblina
     fotografada, não em nuvem de desenho), sem nenhuma aresta visível em nenhum nível de opacidade.
   - Alfa chega a exatamente 0 pelo menos 28 px antes da borda da célula, em todos os lados (sem corte, sem borda
     retangular, também depois de mipmap). Pico de alfa ~0,9 no miolo; cobertura média ~40%.
   - RGB preenchido também onde o alfa é 0 (repita a cor vizinha), para não aparecer franja escura com filtro bilinear.
2. Prévias em `build/previews/`:
   - `coruja_mae_nevoa_volume_folha.png`: a folha sobre fundo xadrez e sobre fundo cinza-azulado escuro.
   - `coruja_mae_nevoa_volume.png`: a mãe (htfm, rig Albatross, asas abertas) dentro de ~110 desses billboards em
     camadas (alfa 0,25 a 0,5, tamanhos 8 a 25 m, presos em volta do corpo e das asas como descrito acima), vista de
     ~60 m e de ~25 m, sobre fundo de névoa clara. É só para conferir que a soma lê como névoa densa e volumosa
     envolvendo o corpo; o resultado no jogo é do código.

## Regras

- Não mexa em C#, em `nevoa_tufos.png`, em nenhum htfm/anim.json existente nem em `bosslib.py`, `anims.py`,
  `htflib.py`, `v2lib.py`. Script novo, se precisar, em `blender/bosses/nevoa_mae.py`.
- Seja objetivo: uma rodada de geração + conferência das prévias. Ao terminar, liste os arquivos gerados.
