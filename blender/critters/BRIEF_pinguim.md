# Brief: pinguim de praia (bichinho da Geleira) — mod "Arquipélago Perdido", jogo How to Fish

Leia antes: `blender/islands/BRIEF_COMMON.md` (seções "Ferramentas e regras" e "Estilo do jogo") e `blender/htflib.py`
inteiro. NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada.
Referências: o marisco do jogo (malha "Clam", 0.13 x 0.064 x 0.023 m; não há .json dele em `blender/ref`), `blender/ref/Character.json`
(boneco do jogo, 1.37 m, para escala) e o NPC pinguim do mod (`blender/npcs/bichos.py`, função `pinguim()`) só como
referência de estilo e cores — este é um pinguim **pequeno, selvagem, sem roupa**.

## O que é
Na Geleira, no lugar dos mariscos, aparece um bando de pinguinzinhos na praia. O jogador pode pegar um no colo (e comer,
ou vender). O plugin anima o bicho por código, girando cada parte em volta de um pivô: andar gingando, bater as asinhas,
virar a cabeça, pular na água e nadar. Por isso o modelo é feito de **partes rígidas separadas**, sem ossos.

## Formato
- Arquivo: `assets/models/critter_pinguim.htfm`, `htflib.export_model(path, objects=[...], axis="world")`.
- Origem (0,0,0) no chão, entre os pés. Bicho de pé, **olhando para +Y do Blender** (vira +Z no Unity).
  Lado esquerdo do bicho = -X, direito = +X.
- Altura total ~0.75 m (bico incluso; pedido do usuário). Esguio, silhueta ovalada tipo pinguim-de-adélia
  (sem barrigão), cabeça proporcional ao corpo, olhos de ponto brilhantes, bico laranja curto,
  costas e cabeça preto-azulado, barriga branca, pés laranja, asinhas curtas. Uma bochecha/sobrancelha clara opcional.
- Todas as partes: `htf_mat="default"`, `htf_col="none"` (o plugin cria a colisão). Cores só via paleta (`uv_for`).
- Orçamento: 500–1200 triângulos no total. Estilo do jogo: chanfrado, facetado, de brinquedo.

### Partes (objetos separados, nomes exatos)
| parte | conteúdo | gira em volta de |
|---|---|---|
| `corpo` | tronco, barriga, rabinho | origem |
| `cabeca` | cabeça, bico, olhos | `piv_cabeca` |
| `asa_e`, `asa_d` | asinha esquerda/direita, caídas junto do corpo | `piv_asa_e`, `piv_asa_d` (ombro) |
| `pe_e`, `pe_d` | pé esquerdo/direito (achatado, 3 dedos) | `piv_pe_e`, `piv_pe_d` (tornozelo, em cima do pé) |
| `olhos_x` | olhinhos em "X" do bicho desmaiado, no mesmo lugar dos olhos e um tiquinho para fora | `piv_cabeca` |

`olhos_x` fica escondido; o plugin mostra quando o bicho é abatido. Por isso os olhos normais precisam ser faces
separáveis: coloque-os numa parte própria `olhos` (gira com a cabeça, pivô `piv_cabeca`).

### Marcadores (`htflib.marker`)
`piv_cabeca` (pescoço), `piv_asa_e`, `piv_asa_d` (ombros), `piv_pe_e`, `piv_pe_d` (tornozelos), `bico` (ponta do bico),
`colo` (centro da barriga, onde a mão do jogador segura).

## Prévia
`build/previews/critter_pinguim.png`: três vistas (frente, 3/4, perfil) com o boneco do jogo (`Character.json` +
`CharacterHead.json`) ao lado para escala, fundo neutro (veja `blender/qa_sheet.py`).
Rode, OLHE a imagem (Read no PNG) e itere até ficar fofo e legível no estilo do jogo.
Valide no fim: imprima triângulos por parte, confira que todas as partes e marcadores existem com os nomes exatos e que
o pé fica em z≈0.

Script: `blender/critters/pinguim.py`. Responda no fim com: caminho do .htfm, triângulos por parte, posição de cada
marcador (no espaço do Unity, como gravado no arquivo) e o caminho da prévia.
