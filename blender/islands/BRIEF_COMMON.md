# Brief comum: ilhas do mod "Arquipélago Perdido" (jogo How to Fish)

Você vai modelar UMA ilha nova para o jogo "How to Fish" (Unity, low poly, cores chapadas de paleta),
em Python para o Blender 4.5 rodando headless. O código C# do mod (feito por outro agente) carrega o
arquivo .htfm que você exportar e monta a ilha no jogo, com colisão, NPCs, loja e spawns nos marcadores.

## Ferramentas e regras
- Blender: `D:\tools\blender\blender-4.5.17-windows-x64\blender.exe --background --factory-startup --python <script>`
- Raiz do projeto: `D:\claude-play\howtofish-mod`. Biblioteca obrigatória: `blender/htflib.py` (LEIA ela inteira antes).
  Não edite htflib.py (outros agentes usam ao mesmo tempo); se precisar de helper, coloque no seu próprio script.
- Nada vai para o disco C:. Não faça commits git. Não instale nada.
- Paleta: `blender/palette.png` (32x32). Versão ampliada para você olhar: `decomp/palettes/Colors_big.png`.
  Toda cor passa por `htflib.uv_for` (pega o pixel mais próximo), então escolha hex que existam/estejam perto da paleta.
  Rode um teste e confira se as cores ficaram como pretendia (ex.: grama não pode virar areia).

## Estilo do jogo (siga à risca)
- Low poly "de brinquedo": formas grossas, chanfradas, poucas faces (cilindros de 6–10 lados), faces planas.
  Nada de subdivisão nem detalhe fino. Proporções fofas e exageradas, levemente tortas (use jitter).
- Cada face tem UMA cor da paleta (via `paint`/`set_color`). Variação: pinte por altura/normal (topo de rocha
  mais claro, paredes mais escuras, areia molhada perto da água).
- Ilhas do jogo base têm ~25–45 m. As nossas: diâmetro útil 45–60 m, tudo dentro de um raio de 32 m do centro.

## Geometria obrigatória
- Nível do mar = z 0. Origem (0,0,0) = centro da ilha no nível do mar.
- Terreno (`htf_mat="level"`, `htf_col="mesh"`): parte emersa + praia que desce em rampa suave até z ≈ -4 a
  ~8–10 m além da linha d'água (o jogador entra andando na água). Sem buracos no chão onde se anda.
  Altura máxima ~10–14 m (a Geleira pode ter um pico de até ~18 m). Caminhos andáveis com inclinação < 35°.
- Um píer/deque de madeira (`default`, `mesh`) saindo da praia até água com ≥ 2 m de profundidade, onde o
  barco atraca. Altura do deque ≈ z 0.6.
- Folhagem que balança: `htf_mat="windy"`, `htf_col="none"`. Troncos: `default` + `box` ou `mesh`.
- Coisas brilhantes (lanternas, cristais, corais): `htf_mat="glow"`, `htf_col="none"` (poucas, são destaque).
- Props grandes em que o jogador pode bater: `htf_col="box"` (caixa do objeto) ou `mesh` se for de entrar.
- Orçamento: ≤ 25 000 triângulos no total, ≤ 120 objetos. Junte (join) props repetidos do mesmo material/colisão
  para não estourar o número de objetos.

## Marcadores (use `htflib.marker(nome, (x,y,z), rot_graus)`; z = chão onde ficam)
Obrigatórios (nomes exatos):
- `player_spawn`: onde o jogador aparece ao chegar (no chão, perto do píer).
- `boat_spawn`: na água ao lado do píer (z 0), rot = proa apontando para o mar aberto.
- `npc_main`: NPC das missões, num lugar de destaque (rot = olhando para quem chega do píer).
- `npc_2`: segundo NPC (lojista), atrás do balcão da loja.
- `shop_1` … `shop_8`: 8 pontos no tampo do balcão/prateleiras da loja onde itens à venda ficam expostos
  (espaçados ≥ 0.8 m, todos alcançáveis por quem está na frente do balcão). A loja é uma barraca/balcão no estilo da ilha.
- `spawn_birds`: centro de uma área aérea (z ≈ 20) onde gaivotas/aves aparecem.
- `spawn_beach_1`, `spawn_beach_2`: pontos na areia onde aparecem mariscos/itens.
- `boss_area`: na água, a 35–45 m do centro, lado oposto ao píer (z 0) — arena do chefão.
- `mini_1`, `mini_2`: na água, 25–35 m do centro, em lados diferentes — minichefes.
- `sign`: onde fica uma placa com o nome da ilha (perto do píer).
- `fish_1`, `fish_2`, `fish_3`: pontos de pesca na água rasa/funda ao redor (z 0).
Opcionais: `deco_*` para coisas que o plugin pode animar, `chest` (baú/tesouro).

## Saída
- Script: `blender/islands/<id>.py` (importa htflib com `sys.path.insert(0, <pasta blender>)`).
- Modelo: `assets/models/island_<id>.htfm` via `htflib.export_model`.
- Prévias (sneak peek para o usuário, capriche no enquadramento):
  `build/previews/island_<id>_a.png` (vista 3/4 de cima, ilha inteira, dist ~85–100, elev ~30)
  `build/previews/island_<id>_b.png` (vista mais baixa e próxima mostrando o píer, a loja e o NPC)
  via `htflib.render_preview(path, target, dist, elev, azim, size=(1600,1000))`. Antes de renderizar,
  coloque cubos/cilindros temporários coloridos nos marcadores npc_main/npc_2/player_spawn (com nome começando
  por "_dbg") só para a prévia, e NÃO os exporte (exporte antes de criá-los, ou passe `objects=` filtrando).
- Rode o script, confira a saída `[htf] ...` e OLHE as prévias (abra a imagem). Itere até ficar bonito e
  coerente com o estilo. No fim, imprima um resumo: triângulos, objetos, marcadores e o que você modelou.
