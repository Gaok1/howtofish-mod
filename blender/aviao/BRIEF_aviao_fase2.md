# Brief: avião do Hélio, FASE 2 (variante escolhida → modelo final + inacabado + chaves)

Mesmo projeto e mesmas regras de `blender/aviao/BRIEF_aviao.md` (leia de novo as seções de estilo, eixos e o contrato da
seção 1). A fase 1 entregou `aviao_A/B/C.htfm` e depois `aviao_D/E/F.htfm` (4 lugares, `blender/aviao/variantes2.py`). O usuário
escolheu a **variante D (Baleeira voadora)**, **enfeitada com a coruja da variante C (Trenó-coruja)**: "eu quero uma
mistura de D com C".

**Base = D, sem mexer no que funciona:** casco largo de baleeira, as duas fileiras de dois em pé (`seat_0..3` nos mesmos
lugares ou com mais folga, nunca menos), asa parassol, motor em cima, flutuadores, esquis e as `aviao_col_*`.
**Da C, a coruja:** a máscara/cara de coruja na proa (olhos de gelo em `glow`, bico, "sobrancelhas" bravas; pode
ficar no lugar da baleia entalhada ou a baleia vai para o costado), as **pontas das asas em leque como asa de coruja**
(as primárias separadas como dedos, brancas com barras escuras), os montantes de **osso curvo**, penas em leque na
cauda/estabilizador, e as cores/detalhes que deram cara de coruja à C. O resultado tem de parecer a baleeira do Hélio
"vestida de coruja", não a C com outro casco. Não ponha nada novo dentro do volume em pé dos 4 lugares nem na frente
da vista do piloto.
O C# já está pronto e lê o contrato: não mude nomes de partes, `piv_*`/`eixo_*` nem marcadores, só o desenho.

## Requisitos novos do usuário (valem para o `aviao.htfm` final)

- **4 jogadores com conforto** (o co-op é de até 4): o cockpit do piloto + **3 lugares de passageiro** bem visíveis e
  com espaço (bancos, nichos, caixotes com peles), todos EM PÉ como o piloto (braçola a ~1,1 m do piso), sem um
  atravessar o outro (≥ 0,75 m entre os pés de dois lugares vizinhos e espaço para os ombros de 0,45 m). Marcadores de
  contrato: `seat_0` (= `piloto`) a `seat_3`, nos pés de cada lugar, rot 0; `olho_seat_N` = `seat_N` + 1,65 m em Z.
  Pontos de embarque: `embarque_l`, `embarque_r` e mais `embarque_traseiro` (perto dos lugares de trás). Mantenha
  `piloto` e `passageiro` (= `seat_1`) para compatibilidade.
- **Dá para subir e andar no avião** (como no convés do barco do jogo): exporte **malhas de colisão simplificadas** como
  partes separadas `aviao_col_<nome>` (o C# esconde o desenho delas e usa só para pisar), com `htf_col="mesh"` (ou
  `"box"` quando for uma caixa): casco (piso do cockpit e bordas, por dentro e por fora), asas (uma placa fina por cima
  de cada asa), flutuadores/boias, esquis, estabilizador, e um "degrau" para subir da água no flutuador ou no esqui.
  Formas grossas e convexas por pedaço (caixas e prismas de 4–12 faces), sem frestas onde o pé prenda, nada dentro do
  volume em pé dos 4 lugares. ≤ 1 500 triângulos somando todas as `aviao_col_*`. Faça uma prévia
  `build/previews/aviao/final/colisao.png` com as `aviao_col_*` em cor chapada por cima do avião.

- **Pista de gelo para pousar em terra**: a Geleira não tem trecho plano comprido livre (a faixa do noroeste tem ~25 m e
  gelo no caminho). Faça `assets/models/prop_pista_gelo.htfm`: uma placa de gelo/neve batida flutuante (como as placas
  de gelo da ilha), plana e lisa, **110 m x 16 m**, topo a +0,6 m acima da água, bordas chanfradas até a água para dar
  para subir nadando, bandeirinhas de pano (`windy`) e lanternas de cristal (`glow`) nas bordas a cada ~15 m, um "X" de
  neve na cabeceira. Colisão do topo `mesh` (é chão: `htf_mat="level"`). Marcadores `pista_ini` e `pista_fim` (no eixo
  da pista, no topo) e `pista_estacionar`. Escolha o lugar na água em volta da Geleira (perto da oficina, sem iceberg
  nem placa no caminho e com 150 m livres nas duas cabeceiras para aproximação) e diga a posição/rotY no espaço da ilha.
  Prévia `build/previews/aviao/final/pista.png` com a ilha, a oficina e a pista.

## Entregas

1. **`assets/models/aviao.htfm`** (script `blender/aviao/aviao.py` ou reaproveitando o da variante): a variante
   escolhida polida, no MESMO contrato. Aproveite para:
   - conferir o cockpit em primeira pessoa com a câmera do jogo (olho a 1,65 m acima de `piloto`, FOV vertical ~60°,
     olhando reto e 12° para baixo): nada da estrutura cortando o meio da vista, painel legível;
   - retorno do teste no jogo (feito com a variante A): voo, flutuação e as peças animadas funcionaram; o usuário
     achou que só cabiam 2 com conforto (por isso a D). Confira de novo com 4 bonecos de 1,8 m em pé nos `seat_*`
     (prévia `passageiros.png` e `vista_passageiro.png` na pasta `final/`) e que as `aviao_col_*` cobrem tudo onde
     dá para pisar (asas, flutuadores, casco, estabilizador), já que o jogador sobe no avião pela água.
2. **`assets/models/aviao_inacabado.htfm`** (seção 2 do brief da fase 1), feito A PARTIR do `aviao.htfm`: mesma origem
   e escala, sem as penas nas asas, motor na bancada, hélice no chão. Ele fica no marcador `aviao_inacabado` da oficina
   (`prop_hangar_aviao.htfm`), então confira numa cena com a oficina que cabe e assenta no cavalete.
3. **`assets/models/item_chave_aviao.htfm`**: as chaves que o Hélio estende na mão quando a missão acaba: chave de osso
   ou de ferro velho num chaveiro com uma pena de coruja pequena e um cristal (`glow` pouquinho). ~0,18 m de comprimento,
   origem no centro, axis `"world"`, ≤ 400 triângulos.
4. Prévias em `build/previews/aviao/final/`: `aviao_34.png`, `aviao_folha.png`, `aviao_escala.png`,
   `aviao_cockpit_fp.png`, `aviao_cockpit_34.png`, `aviao_pecas.png`, `aviao_giro.mp4` (8–10 s, 1280x720, hélice
   girando e superfícies mexendo), `aviao_inacabado.png` (oficina com o inacabado, o Hélio e o boneco), `chaves.png`,
   `passageiros.png` e `vista_passageiro.png` (4 bonecos nos `seat_*`), `colisao.png`, `pista.png` e
   `antes_depois.png` (a D da fase anterior ao lado da D vestida de coruja, mesma câmera).

## Saída final
Igual à fase 1: arquivos, triângulos, a tabela de `piv_*`/`eixo_*` e marcadores principais do `aviao.htfm`, e o que mudou
em relação à variante da fase 1.
