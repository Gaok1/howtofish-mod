# Brief: Coruja-mãe (modelo, efeitos e prévias)

Projeto: mod "Arquipélago Perdido" do jogo "How to Fish" (Unity, low poly, cores chapadas da paleta 32x32).
Raiz deste trabalho (worktree): a pasta onde este arquivo está, dois níveis acima (`blender/bosses/..` → raiz).
Blender 5.1 está no PATH (`blender --background --factory-startup --python <script> -- <args>`). Linux.
Ignore qualquer caminho `D:\...` que aparecer em briefs antigos (`blender/islands/BRIEF_COMMON.md`): aqui é Linux e a raiz
é esta pasta. Não instale nada, não faça commit, **não mexa em C# (`src/`), em `blender/bosses_v2.py`, em `blender/htflib.py`,
em `blender/v2lib.py` nem em nenhum `.htfm` que já existe**. Só crie os arquivos listados em "Entregas".

## A luta (para entender o que você está desenhando)

A Coruja-das-Neves (chefe 214) tem um ninho na Geleira com ovos enormes (2,3 a 2,95 m de altura; veja `build_rookery` em
`blender/islands/geleira.py`). A coruja que existe hoje (`assets/models/boss_coruja.htfm`, feita por `coruja()` em
`blender/bosses_v2.py`) tem ~4,8 m de envergadura no jogo e passa a ser o **filhote**. Quando o jogador tira metade da
vida dela, o filhote some na neve, um piado gigante ecoa e surge a **Coruja-mãe**: a mesma criatura, mas o código escala
o esqueleto **8x** (envergadura ~39 m, tronco ~8 m). Ela vive dentro de uma névoa densa (feita por código) e de perto
ninguém consegue ver ela inteira; os dois olhos brilhando atravessam a névoa.

Pose e animação são procedurais em C# (asas batendo ±44°, ponta da asa dobrando, cabeça girando até ±75°, bico abrindo
32°, pés indo para a frente até -80°). Você só faz a malha com os pesos certos.

## Entregas

### 1. Modelo `assets/models/boss_coruja_mae.htfm` (script `blender/bosses/coruja_mae.py`)

- **Contrato de esqueleto = o do `boss_coruja`**: base `"Albatross"`, os mesmos 10 ossos e índices
  (`["body","tail","wing_r","wing2_r","foot_r","wing_l","wing2_l","foot_l","head","beak"]`), exportado com
  `axis="mesh"` pelo `Model` de `blender/v2lib.py`, sem `length_factor` (chefe). Use `coruja()` de `bosses_v2.py` como
  molde: importe o que precisar de lá (`feather`, `Model`, `Body`, `L.*`) com `sys.path.insert` para `blender/`; **não
  copie e cole o arquivo inteiro e não edite o original**.
- **Mesmo espaço e mesmo tamanho do filhote** (no Blender: cabeça em -Y, asas em X com pontas em ±2,0 a ±2,1, Z para
  cima; olhos perto de (±0,128, -0,735, 0,115)). Juntas nos mesmos lugares: raiz da asa, cotovelo (wing2), pescoço,
  pés e cauda têm de cair nos pivôs do albatroz (`L.find_ref_bone_pos("Albatross")`), senão a malha rasga na batida.
  Reaproveite as funções de peso do `coruja()` (`w_torso`, `w_wing`, `w_tail`, `HEAD`, `BEAK`, pés).
- **Aparência: fêmea adulta de coruja-das-neves, velha, enorme e brava.** Diferente do filhote à primeira vista:
  - muito mais **barrada**: listras/chevrons escuros (marrom-preto quase preto da paleta) em fileiras nas costas, asas,
    flancos e cauda; peito branco com barras finas; disco facial branco limpo;
  - tronco mais pesado e redondo, asas mais largas e arredondadas (asa de coruja), "dedos" das primárias bem marcados;
  - **gelo**: pontas das primárias e da cauda congeladas, **pingentes de gelo pendurados** na borda de ataque das asas e
    sob a cauda, cristais nos ombros, uma **coroa de gelo maior** (5 a 7 cristais, mais altos que os do filhote);
  - olhos grandes de gelo brilhando (`mat="glow"`, ciano do filhote `#7fe8ff` com aro escuro e pupila), sobrancelha
    angulosa e brava; bico preto mais grosso e curvo;
  - pernas emplumadas mais grossas e garras pretas enormes (4 por pé).
- Orçamento: **≤ 9 000 triângulos**; partes `glow` só nos olhos, coroa e gelo (destaque, não o corpo todo).
- Cores: hex perto da paleta (`blender/palette.png`; ampliada em `decomp/palettes/Colors_big.png`). Confira na prévia
  se o branco não virou cinza e se as barras escuras aparecem.
- **Marcadores** no htfm (espaço da malha, como o resto): `olho_r` e `olho_l` (centro da íris de cada olho, na frente) e
  `garras` (meio entre as pontas das garras dos dois pés, em repouso). Depois de exportar, abra o JSON e confira que os
  marcadores caem onde estão os olhos e as garras na malha exportada (mesma convenção dos vértices).
- Prova de deformação: renderize a pose de teste de `test_pose("coruja")` (`bosses_v2.py`) com a malha nova e confira
  que nada rasga nem atravessa (asas abertas/dobradas, cabeça virada, bico aberto, pés para a frente).

### 2. Efeitos (script `blender/bosses/fx_mae.py`, mesma convenção de `blender/bosses/fx.py`: `axis "world"`, origem
no centro, +Y do Blender = frente, +Z = cima)

- `assets/models/fx_pena_mae.htfm`: pena de gelo que a mãe atira (projétil). **1,2 m** de comprimento com a ponta para
  +Y (o código escala ~2,5x e aponta para onde ela voa), lâmina chata com farpas, mais afiada e maior que
  `fx_pena_gelo`, raque e gume em `glow`. ≤ 300 triângulos.
- `assets/models/fx_garras_impacto.htfm`: marca do golpe das garras no chão: cratera rasa de neve rachada com um anel de
  lascas de gelo pontudas saindo para fora e três sulcos de garra no meio. **Raio 1 m**, deitada em z = 0 (o código
  escala para 5 a 10 m e ergue as lascas brotando). ≤ 900 triângulos, lascas em `glow` só nas pontas.
- `assets/art/coruja_mae/nevoa_tufos.png`: folha de **4 tufos de névoa** lado a lado (1024x256, cada célula 256x256),
  RGBA com alfa reto (não pré-multiplicado). Cada tufo é um bloco de nuvem macia e irregular (cúmulo baixo), RGB branco
  com sombra fria muito leve embaixo, miolo quase opaco (alfa ~0,85) e borda sumindo até **alfa 0 antes da borda da
  célula** (nada encostando na borda). Os 4 com silhuetas diferentes. Gere por código (ruído no Python ou no Blender) e
  salve com o Blender (`bpy.data.images`).

### 3. Prévias (em `build/previews/`, para o usuário olhar)

- `coruja_mae_sheet_0..5.png`: folha do modelo como a `sheet()` do `bosses_v2.py`.
- `coruja_mae_deform.png`: a pose de teste.
- `coruja_mae_escala.png`: a mãe com escala 8 ao lado do ninho com os 3 ovos (pode reconstruir só o ninho e os ovos a
  partir de `build_rookery`), o filhote (`boss_coruja`, escala 1,15) pousado no ninho e um boneco de 1,8 m. Vista 3/4
  baixa, como quem está no chão olhando para cima.
- `coruja_mae_fx.png`: pena, cratera (com escala de jogo) e os 4 tufos sobre fundo escuro.

## Saída final

Escreva no arquivo de saída (`-o`) um resumo curto: arquivos criados, triângulos de cada htfm, posição dos marcadores
`olho_r`, `olho_l` e `garras` no JSON exportado, cores usadas e qualquer limitação. Não escreva relatório em outro lugar.
