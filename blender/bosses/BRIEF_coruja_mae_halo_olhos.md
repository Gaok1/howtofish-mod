# BRIEF: halo dos olhos da Coruja-mãe na névoa (Astra)

Estrela-guia do usuário para a fase da mãe: "Você nem consegue ver ela, aí dá medo. Você não está vendo o bicho, está
ouvindo ele GRITAR, e só vê os OLHOS quando ela está bem pertinho — e aí ela está GIGANTE."

Pedido: o brilho dos olhos na névoa tem que ficar mais bonito e parecer que REFLETE/ESPALHA NA NÉVOA — um halo suave de
luz difusa em volta de cada olho, como farol em neblina (glow fraco que vai se dissolvendo na névoa ao redor), mantendo
o núcleo do olho como no vídeo aprovado `build/previews/coruja_mae_chegada_nevoa.mp4` (não fortalecer o olho em si).

## Como o jogo vai usar (o Claude integra)

- Um sprite por olho, desenhado NA TELA (por cima do mundo e da névoa da câmera, por baixo do HUD), centrado na posição
  do olho (marcadores `olho_r`/`olho_l`), sempre de frente para a câmera. Tamanho na tela proporcional à distância
  (raio ~6 a 10x o da íris, que tem ~0,86 m na mãe; os dois olhos ficam a ~3 m um do outro, então os halos se tocam).
- Cor multiplicada por ciano gelo (~#7FE0FF) e opacidade de 0 a ~0,35 (mais forte quanto mais densa a névoa; some
  quando ela está longe ou atrás de algo). Mistura por alfa (não aditiva: a névoa é clara, somar dava branco).
- Fundo é névoa clara (#C6D6E2 a #D3E3EF). O corpo dela fica escondido na névoa; o halo não pode desenhar o corpo.

## Entregas

1. `assets/art/coruja_mae/olho_halo.png`: 256x256 RGBA 8 bits, alfa reto, RGB branco (o código tinge). Glow difuso:
   miolo pequeno e mais denso, queda longa e macia até 0 bem antes da borda (≥ 20 px de margem), com uma leve textura de
   névoa espalhando a luz (fiapos/variação suave, nada de raios de lente nem estrela), levemente mais largo que alto
   (~1,2:1, a luz escorre de lado na neblina). Sem borda visível em nenhuma opacidade.
2. Prévias em `build/previews/`:
   - `coruja_mae_halo_folha.png`: o sprite sobre xadrez e sobre fundo de névoa clara.
   - `coruja_mae_halo_olhos.png`: dois olhos (núcleo como no vídeo aprovado) com o halo, numa névoa clara densa, a ~20 m
     e a ~45 m, sem o corpo dela aparecer (ou só um vulto quase invisível a 20 m).

## Regras

- Não mexa em C#, json, htfm, `nevoa_tufos.png`, `nevoa_volume.png`, nem em scripts existentes. Script novo em
  `blender/bosses/halo_mae.py` se precisar.
- Uma rodada, objetiva. Ao terminar, liste os arquivos.
