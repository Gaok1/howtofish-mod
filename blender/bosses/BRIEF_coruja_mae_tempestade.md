# BRIEF: direção de arte da chegada e da névoa de tempestade da Coruja-mãe (Astra)

O usuário reprovou a chegada atual: "a coruja ainda está muito visível; a chegada não está junto da névoa; não dá a
impressão de ver uma SOMBRA se aproximando; dá para ver que a névoa está só ao redor dela". Fotos da versão reprovada
(ponto de vista do jogador no ninho, 283 m, 164 m e 84 m):
`/home/gaok1/tmp/claude/2026-12-18-coruja-mae/qa3/coruja_mae_chegada_1.png`, `_2.png`, `_3.png` (e `coruja_mae_chega.png`
quando ela chega). Nelas: fog do mundo claro (~150 m de vista), silhueta escura nítida com todas as pontas de pena,
olhos acesos de longe e um bolo de tufos de névoa preso ao corpo dela.

## O que o usuário quer (na ordem)

1. O grito da mãe ao longe, com ela invisível (já existe).
2. A névoa ainda deixa ver uma SOMBRA chegando do horizonte: escura, gigante, sem cor nem detalhe, que vai ganhando
   forma conforme chega; o mundo vai sumindo na névoa junto com ela (a névoa é do AMBIENTE inteiro, não uma nuvem presa
   no corpo dela; nada de tufos/halo colado no corpo como efeito principal).
3. Quando ela chega e entra na luta, a névoa FECHA até ~3 m de visão: névoa de tempestade, neve soprada forte, vento,
   som de tempestade. Fica assim a luta inteira. Ela vira presença: sombra passando, vento das asas, sons, olhos fracos
   só de perto.
4. Volta ao normal quando ela morre ou vai embora.

## O que o jogo consegue fazer (as ferramentas do Claude)

- Fog do mundo: RenderSettings exp2 (fator visível = exp(-(densidade*d)^2); "vista" V em metros = 1,6/densidade),
  cor e céu tingidos para a cor da névoa. Todo material do jogo (ilha, mar, corpo dela) recebe esse fog.
- Uma camada de "sombra": a malha dela de novo, cor única sem luz e SEM fog, com alfa que o código escolhe por quadro
  (pela distância e pelo quanto o fog já escondeu o corpo). Dá para fazer bordas mais macias com 2 ou 3 cascas
  infladas, cada uma mais transparente. Cor e alfa são seus.
- Olhos: anel aditivo sem fog no plano dos olhos (já alinhado), intensidade e alcance por distância.
- Em volta da CÂMERA (não dela): flocos de neve soprados (até ~1500 tracinhos), véu branco na tela, e billboards de
  névoa que passam pela câmera com o vento (pode usar a sua folha `assets/art/coruja_mae/nevoa_volume.png` ou uma folha
  nova). Tufos presos ao corpo dela: só se você achar que ajudam como detalhe, nunca como efeito principal.
- Som: vento da nevasca em laço (volume por código), gritos e batidas já escolhidos.

## Entregas

1. `blender/bosses/DIRECAO_tempestade_mae.md`: os números que o Claude vai pôr no código, por fase (chamado do filhote,
   grito com ela invisível, chegada a 300 m / 150 m / 60 m / 30 m, luta, morte): vista do fog em metros, cor do fog e do
   céu, cor e alfa da sombra por distância, maciez da borda (cascas), olhos (intensidade e alcance), neve na câmera
   (quantidade, velocidade, tamanho), billboards de névoa na câmera (quantos, distância, tamanho, opacidade, velocidade),
   véu, volume do vento. Seja concreto (tabela).
2. Prévias em MP4 do ponto de vista do jogador parado perto do ninho (olhos a 1,6 m do chão, olhando para ela), no
   Blender, com o modelo da mãe (`assets/models/boss_coruja_mae.htfm`, rig Albatross; clipe MaeChegada de
   `assets/anims/boss_214_mae.anim.json` se quiser as asas mexendo) e uma ilha simples de neve em volta:
   - `build/previews/coruja_mae_tempestade_chegada.mp4` (~12 s): o mundo claro, a sombra aparecendo no horizonte a 300 m,
     vindo até ~35 m enquanto a névoa engrossa e o mundo some; a sombra só ganha forma muito perto; quando ela chega, a
     névoa fecha em ~3 m.
   - `build/previews/coruja_mae_tempestade_luta.mp4` (~6 s): a luta com ~3 m de vista: neve soprada, a sombra dela
     passando num rasante a ~10 m e os olhos fracos.
   - Quadros soltos em PNG de cada fase (`coruja_mae_tempestade_<fase>.png`).
   Use só o que o jogo consegue fazer (lista acima), para o Claude conseguir reproduzir.
3. Se precisar de textura nova (névoa/neve para a câmera), em `assets/art/coruja_mae/` com nome novo.

## Regras

- Não mexa em C#, json de sons/animações, htfm existentes, `bosslib.py`, `anims.py`, `htflib.py`, `v2lib.py`,
  `nevoa_tufos.png` nem `nevoa_volume.png`. Script novo em `blender/bosses/tempestade_mae.py`.
- Objetivo e rápido: uma rodada, prévias conferidas. Ao terminar, liste os arquivos e resuma a tabela.
