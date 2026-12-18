# Brief: Avião anfíbio do Hélio Asa-Torta (Geleira do Norte) — modelos, oficina, NPC, pena e prévias

Projeto: mod "Arquipélago Perdido" do jogo "How to Fish" (Unity, low poly, cores chapadas da paleta 32x32).
Raiz deste trabalho (worktree): a pasta onde este arquivo está, dois níveis acima (`blender/aviao/..` → raiz).
Blender 5.1 está no PATH (`blender --background --factory-startup --python <script> -- <args>`). Linux.
**Ignore qualquer caminho `D:\...`** que aparecer em briefs antigos (`blender/islands/BRIEF_COMMON.md`,
`blender/npcs/BRIEF_npcs.md`): aqui é Linux e a raiz é esta pasta. Leia esses dois briefs só pelas regras de estilo,
de paleta e de esqueleto.

Não instale nada, não faça commit, **não mexa em C# (`src/`), em `blender/htflib.py`, `blender/v2lib.py`,
`blender/bosses_v2.py`, `blender/npcs/npclib_humanos.py`, nem em nenhum `.htfm` que já existe**. Só crie os arquivos
listados em "Entregas" (scripts novos em `blender/aviao/`; pode importar o que quiser dos scripts existentes com
`sys.path.insert`). O Claude escreve o C# (física do voo, rede, quest) e lê os seus arquivos pelos nomes de contrato
abaixo: **nomes de partes e marcadores são contrato, siga à risca**.

## A história (para o visual ter alma)

A Geleira do Norte é o último pedaço de terra antes de o mar congelar de vez. Ali sopra o **Cortante**, o vento do
norte que congela em segundos tudo o que tenta voar: lona endurece, corda vira vidro, asa de pano racha. Só a
Coruja-das-Neves voa dentro da nevasca, porque as penas dela são **pena-de-geada**: nas barbas de cada pena crescem
cristais de gelo finíssimos, alinhados como escamas de peixe. Eles se fecham com o frio e o vento escorrega por cima;
a pena é leve como neve, não encharca, não congela (o gelo novo não gruda nos cristais) e não rasga.

**Hélio Asa-Torta** era mecânico de barco. O barco dele ficou preso no gelo da Geleira (o mastro congelado que já
existe na ilha é o que sobrou dele). Em vez de esperar o degelo, ele serrou o casco, montou um cockpit, enfiou o motor
de popa num cavalete em cima e fez asas. As asas de lona congelaram no primeiro voo e ele caiu no lago. Agora ele sabe:
só asa forrada com pena da Coruja aguenta o Cortante. Ele não tem coragem de enfrentar a bicha, então faz o trato:
"derrota a Coruja e me traz as penas dela; se você me ajudar, pode ficar com o avião".

O avião é **gambiarra de quem vive no gelo**: um barco a remo/bote de madeira adaptado, com tábuas remendadas,
cordas, pregos, peles, ossos de baleia como longarinas, gelo crescendo nas quinas, e as asas cobertas de penas brancas
barradas (escamas de pena sobrepostas, como telhas) com a borda de ataque cheia de cristais de gelo. Mesma estética e
paleta da **Kar 98 da Coruja** (`assets/models/weapon_kar98.htfm`, fonte `blender/weapons/kar98.py`): madeira de
nogueira gasta (`#8a5030 #6e4426 #5a3218 #4a2c1a #301c10`), ferro escuro/azulado (`#14181c #1e262c #343e46 #6c7c88`),
latão (`#c8923a #ffe08a #7a5428`), osso (`#f4e2c8 #c4b49c`), couro (`#7a5428 #4a2c1a`), pele/pelo branco-gelo
(`#eefcff #c4d4dc #a9bcc8`), cobre, vidro azul (`#5fb8e0`). Renderize a Kar 98 uma vez para ver o clima antes de
começar. A Coruja (`assets/models/boss_coruja.htfm`) mostra as penas brancas com barras escuras e o gelo ciano
(`#7fe8ff`) em `glow`.

## Estilo do jogo (resumo do BRIEF_COMMON)
Low poly "de brinquedo": formas grossas, chanfradas, poucas faces (cilindros de 6–12 lados), faces planas, levemente
tortas (jitter). Cada face tem UMA cor da paleta (`htflib.uv_for` pega o pixel mais próximo de `blender/palette.png`;
ampliada em `decomp/palettes/Colors_big.png`). Confira nas prévias se as cores saíram como você quis (branco não pode
virar cinza; madeira não pode virar laranja). Materiais do `.htfm`: `default`, `glow` (pouco, só destaque: cristais,
lanterna, olhos), `glass` (vidro/gelo translúcido do jogo: para-brisa, vidro dos mostradores), `windy` (balança com o
vento: bandeirinhas, panos), `level` (terreno). Colisão por parte: `htf_col` = `none` | `box` | `mesh`.

## Eixos, escala e convenções (valem para TODOS os modelos abaixo)
- Exporte com `htflib.export_model(path, objects=[...], axis="world")`: Blender (x, y, z) → Unity (x, z, y).
  **No Blender: +Y = frente (nariz do avião), +X = direita (asa direita do piloto), +Z = cima.**
- Metros reais. Jogador: **1,8 m** de altura, olhos a ~1,65 m dos pés, ombros ~0,45 m de largura. Use um boneco
  de 1,8 m nas prévias (pode montar um com caixas/cilindros ou usar `blender/ref/Character.json` escalado para 1,8 m).
- Barco do jogo (para comparar escala): `blender/ref/Boat2.json` (casco "Boat2", ~8,15 m x 3,17 m x 1,2 m no espaço da
  malha; X = comprimento com a proa em -X, Z = cima). Ponha ele de fantasma ao lado do avião na prévia de escala.
- **Marcadores**: `htflib.marker(nome, (x,y,z), rot_graus)` (vira `M_<nome>` no Blender e `<nome>` no JSON). Marcador
  só leva posição e giro em Z; por isso **todo eixo de giro vai como um par de marcadores** (veja abaixo).
- **Partes animadas por código**: cada uma é um objeto/parte separada do `.htfm`, com os vértices **no lugar de
  repouso, no espaço do modelo** (não mova a origem para o pivô; o C# cria o pivô pelos marcadores). Para cada peça
  `<p>` exporte `piv_<p>` (ponto do eixo, na dobradiça/cubo) e `eixo_<p>` (um ponto **1,0 m** adiante sobre o eixo de
  giro, no sentido indicado). O C# gira a peça em volta da reta piv→eixo. Depois de exportar, abra o JSON e confira os
  marcadores caindo na dobradiça certa (mesma convenção dos vértices).

## Duas fases (IMPORTANTE)

**Fase 1 (agora): três conceitos diferentes de avião, para o usuário escolher.** Faça **pelo menos 3 variantes**
(A, B, C) com diversidade de verdade, todas rústicas, gambiarra, cultura do gelo e anfíbias (pousam na água e em
terra/gelo). Sugestão (pode propor outras, desde que sejam bem diferentes entre si):
- **A — "barco com asas"**: o bote de madeira inteiro virou o casco, asa parassol forrada de penas, motor de popa no
  cavalete. É a descrição detalhada da seção 1 abaixo.
- **B — "monomotor de mato remendado"** (bush plane): fuselagem de monomotor de asa alta com nariz e motor na frente,
  tela remendada com peles e penas, gelo nas quinas, apoiado em **dois flutuadores** que são canoas/caiaques com
  esquis por baixo. O piloto em pé num cockpit aberto cortado no teto da cabine.
- **C — estranho/criativo**: algo que só existiria na Geleira (ex.: um trenó-barco com asas de penas em leque como asa
  de coruja, ou um biplano de ossos de baleia, ou um catamarã de dois botes com a asa no meio, ou asas que batem como
  as da coruja...). Tem de continuar pilotável como avião (hélice, asas, superfícies de comando) e anfíbio.

Cada variante sai como **`assets/models/aviao_A.htfm`, `aviao_B.htfm`, `aviao_C.htfm`** (scripts
`blender/aviao/aviao_A.py`… ou um script com uma função por variante), **todas seguindo o MESMO contrato** da seção 1
(nomes de partes animadas, `piv_*`/`eixo_*`, marcadores, origem na linha d'água, cockpit em pé, sem colisão). Assim o
Claude já testa o voo com qualquer uma enquanto o usuário escolhe. Pode ser um pouco menos detalhada que a versão final
(o polimento vem na fase 2), mas o **cockpit por dentro tem de ser mostrado em cada uma** (é o que o usuário mais quer
ver) e as proporções têm de valer (envergadura, altura da asa sobre o cockpit, hélice longe da água, esquis).

Prévias da fase 1, uma pasta por variante: `build/previews/aviao/variante_A/` (idem `_B`, `_C`), cada uma com:
`externo_34.png` (3/4 de cima, boiando, com o boneco de 1,8 m em pé no cockpit), `externo_folha.png` (frente / lado /
cima / 3/4 de baixo), `escala.png` (ao lado do barco do jogo e do boneco de 1,8 m), `em_terra.png` (pousado no
gelo/neve apoiado nos esquis), `cockpit_fp.png` (vista em primeira pessoa do piloto, veja a seção 6) e
`cockpit_34.png` (cockpit de perto, de cima e de lado). E uma `build/previews/aviao/variantes_lado_a_lado.png` com as
três juntas na mesma escala, mais um parágrafo curto por variante no resumo final (o conceito, o que tem de legal, o
que fica difícil).

Também na fase 1 (não dependem da escolha): **oficina (seção 3), NPC Hélio (seção 4), pena (seção 5)** e as prévias
delas. A oficina tem de caber qualquer uma das variantes (envergadura até ~13 m).

**NÃO faça na fase 1**: o `aviao.htfm` final, o `aviao_inacabado.htfm` (seção 2), o `aviao_giro.mp4` nem a
`aviao_pecas.png` da versão final. Isso é a **fase 2**, que vem num pedido separado depois que o usuário escolher (aí a
variante escolhida vira `aviao.htfm` polido + o inacabado dela). Para cada variante faça só uma `pecas.png` simples
(superfícies e manche na deflexão máxima) dentro da pasta da variante, para provar as dobradiças.

## Entregas

### 1. Avião pronto: `assets/models/aviao.htfm` (script `blender/aviao/aviao.py`) — contrato comum a todas as variantes

(Na fase 1, este contrato vale para `aviao_A/B/C.htfm`; a "forma geral" abaixo é a da variante A. As outras variantes
mudam a forma, mas mantêm o envelope: envergadura 10–13 m, comprimento 6–9 m, cockpit em pé com braçola a ~1,1 m do
piso, intradorso da asa ou qualquer estrutura acima do cockpit a ≥ 2,25 m do piso, hélice ≥ 0,6 m acima da água,
esquis para terra, boias/casco para a água.)

**Origem (0,0,0)** = no plano de simetria, embaixo do centro de gravidade, **na linha d'água**: o avião boiando parado
fica com z = 0 na superfície do mar. Tudo que fica submerso boiando (fundo do casco) vai abaixo de z 0 (calado
~0,25–0,35 m).

**Forma geral** (você decide os detalhes; estes números são o envelope que a física vai usar):
- **Casco = um bote de madeira adaptado** (barco voador): ~6,5–7,5 m de comprimento, boca ~1,4–1,7 m, quilha em V
  com um "degrau" no meio do fundo (como hidroavião), tábuas sobrepostas remendadas, proa alta, uma figura de proa
  pequena (pinguim ou peixe entalhado), lanterna na proa.
- **Cockpit aberto em "poço"** (sem teto), em tandem: piloto na frente, um passageiro atrás. **Os dois vão EM PÉ** (o
  boneco do jogo não senta): piso do cockpit baixo, borda (braçola) a ~1,05–1,15 m acima do piso, então peito e cabeça
  ficam para fora, como num cockpit de biplano antigo. Para-brisa pequeno na frente do piloto.
- **Asa alta "parassol"** sobre o cockpit, presa por montantes (remos, hastes de arpão, ossos de baleia) e estais de
  linha de pesca: envergadura **10–12 m**, corda ~1,6–1,9 m, intradorso a **≥ 2,25 m acima do piso do cockpit** (a
  cabeça e a vista do piloto passam por baixo). Recorte na borda de fuga em cima do cockpit para o piloto ver para cima.
  **Cobertura de penas**: escamas de pena brancas com barras escuras sobrepostas como telhas (do bordo de ataque para
  trás), a borda de ataque com uma fileira de cristais de gelo (pouca coisa em `glow`), costelas de madeira aparecendo
  nas pontas. Ponta de asa com um flutuador (barrilzinho ou caiaque pequeno) por baixo.
- **Motor**: o motor de popa do barco virado e amarrado num cavalete de madeira em cima da asa (centro), tocando uma
  **hélice de madeira entalhada** (2 ou 3 pás, ~1,8–2,1 m de diâmetro). Pode ser tratora (na frente da asa) ou
  propulsora (atrás); o disco da hélice tem de ficar **≥ 0,6 m acima da água** com o avião boiando, longe da cabeça dos
  dois em pé e fora do meio da vista do piloto para a frente (olhando reto para a frente em primeira pessoa o horizonte
  tem de aparecer limpo por cima do nariz). Escapamento torto com remendo (marcador `escape`). Use a malha
  `blender/ref/BigMotor.json` só como referência de forma.
- **Cauda**: lança (mastro/remo) saindo da popa até a empenagem: estabilizador horizontal (de uma porta ou tampa de
  mesa forrada de penas) e deriva com o **leme do próprio barco** reaproveitado. Cauda alta, longe da água.
- **Pouso em terra e no gelo**: dois **esquis/patins de trenó** de madeira com fio de ferro, presos ao casco por
  braçadeiras (o fundo dos esquis um pouco abaixo da quilha, ou no mesmo nível: o avião tem de assentar em terra
  apoiado nos esquis e na cauda/patim de cauda sem tombar). Em terra o avião fica **apoiado nos esquis + num patim de
  cauda** (cauda um pouco baixa, nariz um pouco alto, como avião de verdade).
- Detalhes de gambiarra: remendos de lata, cordas, pregos, peles de foca na borda do cockpit, penas enfiadas nas
  frestas, gelo crescendo nas quinas, uma biruta de peixe seco, pintura descascada com um peixe-esqueleto ou uma
  coruja pintada na lateral, número "41" pintado (pode ser feito em geometria grossa ou faixas de cor).

**O cockpit por dentro é o principal**: o jogador vê ele em primeira pessoa o voo todo. Tem de ser rústico, muito de
gelo e muito legível. Do olho do piloto (marcador `olho_piloto`) olhando para a frente e um pouco para baixo, ele vê:
- **painel** de madeira (tampa de caixote de peixe ou de barril) com, no mínimo: **velocímetro** (mostrador com arco
  verde/amarelo/vermelho e ponteiro), **altímetro** (mostrador com ponteiro), **bússola** num pote de vidro com água e
  um peixinho de agulha, um **nível de bolha/inclinômetro** (tubo curvo de vidro com uma bolinha), uma **lanterna
  com cristal de gelo** (`glow` azul) iluminando o painel, gelo crescendo nos cantos do painel, uma pena da coruja
  enfiada na moldura;
- **manche**: haste de arpão ou osso com empunhadura de pele, na frente do piloto, saindo do piso (topo a ~0,85–1,0 m
  do piso, onde a mão de quem está em pé alcança);
- **acelerador**: alavanca de latão com pomo de osso/dente, na borda esquerda do cockpit;
- **pedais** do leme: dois blocos de madeira com tiras de couro no piso;
- **sino do estol**: um sininho (ou apito de foca) pendurado na moldura do para-brisa (o código chacoalha quando o
  avião vai estolar);
- **amuleto** pendurado (peixe seco, pinguinzinho de pano ou crânio de pássaro) que o código balança com a inércia;
- para-brisa pequeno (moldura de osso/madeira, vidro `glass` meio congelado nas bordas), peles na braçola, cordas,
  um mapa preso com faca, alavanca dos flaps (manivela) à direita.
O cockpit do passageiro é mais simples (um banco/caixote, uma alça para segurar, peles).

**Peças animadas por código** (cada uma uma parte separada, com `piv_<p>` e `eixo_<p>`):

| parte (nome exato) | o que é | eixo (piv→eixo) | curso que o C# vai usar |
| --- | --- | --- | --- |
| `aviao_helice` | hélice (pás + cubo) | eixo do motor, apontando para a frente (+Y) | gira contínuo |
| `aviao_aileron_l` / `aviao_aileron_r` | ailerons (borda de fuga, perto das pontas) | ao longo da dobradiça, para +X | ±22° |
| `aviao_flap_l` / `aviao_flap_r` | flaps (borda de fuga, perto da raiz) | ao longo da dobradiça, para +X | 0 a 35° (só para baixo) |
| `aviao_profundor` | profundor (borda de fuga do estabilizador) | dobradiça, para +X | ±25° |
| `aviao_leme` | leme de direção (o leme do barco reaproveitado) | dobradiça vertical, para +Z | ±25° |
| `aviao_manche` | manche no cockpit | pivô na base; dois eixos: `eixo_manche` (para +X, arfagem) e `eixo_manche_rol` (para +Y, rolagem) | ±15° em cada |
| `aviao_acelerador` | alavanca do acelerador | pivô na base, para +X | 0 a 50° (0 = puxado para trás = motor em marcha lenta) |
| `aviao_alavanca_flap` | manivela/alavanca dos flaps | pivô na base, para +X | 0 a 40° |
| `aviao_pedal_l` / `aviao_pedal_r` | pedais | pivô na base, para +X | ±15° |
| `aviao_ponteiro_vel` | ponteiro do velocímetro | centro do mostrador, eixo = normal do mostrador saindo para o lado do piloto | 0 a 300° |
| `aviao_ponteiro_alt` | ponteiro do altímetro | idem | 0 a 360° (volta) |
| `aviao_bussola` | peixinho/agulha da bússola | centro do pote, para +Z | gira livre |
| `aviao_bolinha` | bolinha do inclinômetro | o C# **desliza** essa peça em X (no máximo ±0,05 m); exporte `piv_bolinha` no centro do tubo | — |
| `aviao_sino` | sino/apito do estol (corpo + badalo) | ponto de pendurar, para +X (balança para a frente/trás) | ±25° |
| `aviao_amuleto` | amuleto pendurado | ponto de pendurar, para +X; e `eixo_amuleto_rol` para +Y | ±35° |

Desenhe essas peças na **posição neutra** (superfícies retas, manche no meio, acelerador em 0, ponteiros no zero). As
dobradiças das superfícies precisam bater com o bordo da peça vizinha (nada de buraco nem atravessar a ±curso).
O resto do avião pode ser dividido em partes estáticas como você quiser, com prefixo `aviao_` (ex.: `aviao_casco`,
`aviao_asa`, `aviao_cockpit`, `aviao_glow`, `aviao_vidro`), juntando o que for do mesmo material.

**Colisão**: todas as partes com `htf_col="none"` (a física do avião é por código; o jogador fica em pé no cockpit sem
o colisor empurrar ele).

**Marcadores obrigatórios** do `aviao.htfm` (além dos `piv_*`/`eixo_*`):
- `piloto`: ponto no **piso** do cockpit onde ficam os pés do piloto, rot 0 (olhando para +Y);
- `olho_piloto`: o olho do piloto em pé (≈ `piloto` + 1,65 m em Z);
- `passageiro`: pés do passageiro no piso, rot 0;
- `embarque_l`, `embarque_r`: ponto no nível da água/chão ao lado do casco, perto do cockpit, onde o jogador fica para
  apertar o botão de entrar (a ~1,2 m do costado);
- `desembarque`: onde o piloto aparece ao sair em terra (ao lado do casco, no chão);
- `apoio_esqui_lf`, `apoio_esqui_rf`, `apoio_esqui_lt`, `apoio_esqui_rt`: os pontos mais baixos da frente e de trás de
  cada esqui (contato com o chão);
- `apoio_cauda`: ponto mais baixo do patim de cauda;
- `apoio_boia_l`, `apoio_boia_r`: ponto mais baixo de cada flutuador de ponta de asa;
- `quilha_degrau`: ponto mais baixo do casco no degrau (contato com a água);
- `escape`: boca do escapamento (fumaça);
- `respingo_l`, `respingo_r`: na linha d'água, no costado, perto da proa (respingos ao taxiar);
- `camera_3p`: sugestão de câmera em terceira pessoa (atrás e acima, ~9 m atrás, ~3,5 m acima da origem).

**Orçamento**: ≤ **16 000 triângulos** no total, sendo ≤ 6 000 no cockpit por dentro (painel, manche, pedais,
mostradores, amuleto). `glow` só em cristais, lanterna e pouco mais.

### 2. (FASE 2, não faça agora) Avião inacabado: `assets/models/aviao_inacabado.htfm` (script `blender/aviao/aviao_inacabado.py`)

O mesmo avião, na oficina, **sem as penas**: casco no cavalete de toras, asas só no esqueleto (costelas de madeira e
longarinas de osso de baleia, sem cobertura, com dois ou três pedaços de lona rasgada e congelada pendurados), hélice
encostada no chão, motor ainda numa bancada, cauda montada mas pelada, ferramentas espalhadas, uma escada. Mesma escala
e mesma origem do `aviao.htfm` (o C# troca um pelo outro no mesmo lugar). Colisão: `box` no casco e no cavalete (o
jogador esbarra), resto `none`. ≤ 12 000 triângulos.

### 3. Oficina/hangar: `assets/models/prop_hangar_aviao.htfm` (script `blender/aviao/hangar.py`)

Oficina do Hélio na beira d'água da Geleira, cultura do gelo: estrutura de madeira escura e ossos de baleia, paredes
baixas de blocos de gelo, telhado de tábuas com neve, peles e lonas penduradas (`windy`), uma bancada, um torno, lata
de óleo, varal com penas e lona, lanternas âmbar (`glow`), e uma **rampa de toras** descendo da oficina até a água (por
ela o avião sai para o mar). Aberta para o lado da água. Cabe o avião inacabado dentro (envergadura ~11 m).
Colisão: piso e rampa `mesh`, paredes/pilares `box` ou `mesh`, enfeites `none`. ≤ 10 000 triângulos.

Marcadores (espaço do prop, origem no nível do mar no pé da rampa ou onde fizer sentido; documente):
- `npc_mecanico`: onde o Hélio fica (no chão, rot olhando para quem chega);
- `aviao_inacabado`: origem + rot de onde o `aviao_inacabado.htfm` fica (dentro da oficina);
- `aviao_spawn`: origem + rot de onde o avião pronto aparece **na água**, na ponta da rampa, nariz para o mar aberto
  (z = 0; com ≥ 2 m de fundo e água livre na frente para decolar);
- `aviao_terra`: origem + rot de um lugar plano em terra/gelo onde dá para estacionar o avião (opcional);
- `placa`: placa da oficina.

**Onde fica na ilha**: estude `blender/islands/geleira.py` e `assets/models/island_geleira.htfm` (marcadores e terreno;
o píer e as lojas ficam no sul, perto de z ≈ -35 a -50 no Unity; o ninho no alto; há um **lago congelado** e placas de
gelo flutuando). Escolha um trecho de praia **livre** (sem atravessar loja, cabana, pinheiro, iglu, pedra) com água
funda e mar aberto na frente da rampa (≥ 60 m livres de iceberg/placa na direção da decolagem). Monte uma cena de
conferência com a ilha + a oficina no lugar escolhido e me diga no resumo a **posição (x, y, z) e rotY no espaço do
Unity da ilha** (mesmas coordenadas dos marcadores do `island_geleira.htfm`) para o C# colocar o prop. Diga também onde
há trechos planos ≥ 25 m em terra ou no gelo (o lago congelado? placas grandes?) bons para pousar, com as coordenadas.

### 4. NPC Hélio Asa-Torta: `assets/models/npc_mecanico.htfm` (script `blender/aviao/npc_mecanico.py`)

Mesmo contrato dos NPCs humanos (leia `blender/npcs/BRIEF_npcs.md` e `blender/npcs/humanos.py`, que faz o
`velho_gelo`; reaproveite `npclib_humanos.py` importando, sem editar). Skinado nos 18 ossos do `Character`, axis
`"mesh"`, 1 500–4 000 triângulos. Visual: mecânico-aviador do gelo, uns 50 anos, magro e torto, **gorro de aviador de
couro com protetor de orelha de pele**, **óculos de voo no alto da testa com lentes de gelo azul** (`glow` pouquinho),
cachecol comprido, parka de pele remendada e suja de óleo, cinto de ferramentas (chave inglesa, martelo), uma **pena da
coruja atrás da orelha**, luva grossa numa mão e a outra sem luva (dedos de fora), nariz vermelho de frio, bigode com
gelo. Diferente do `velho_gelo` à primeira vista.

### 5. Pena de coruja (item e troféu): `assets/models/item_pena_coruja.htfm` (script `blender/aviao/pena.py`)

A pena que a Coruja derrotada solta e que o jogador leva ao Hélio. Tem de ser **fácil de ver no chão e na água**
depois da luta, com cara de **troféu de gelo**: pena grande (~0,55 m de comprimento, ~0,16 m de largura), branca com 3–4
barras escuras, raque (haste) de osso, **barbas com cristais de gelo** na borda e na ponta (`glow` ciano `#7fe8ff`, um
pouco mais do que o normal: ela tem de chamar atenção no chão), um cristal maior no cálamo. Origem no centro do volume,
pena deitada no plano XY (comprimento em Y, ponta para +Y), levemente curvada. ≤ 600 triângulos. Exporte axis
`"world"`. O código faz ela boiar e girar devagar.

### 6. Prévias (em `build/previews/aviao/`; o usuário vai olhar todas)

(Na fase 1, as prévias do avião são as das pastas `variante_*` descritas em "Duas fases"; as regras de câmera abaixo
valem para elas: `cockpit_fp.png` = mesma câmera da `aviao_cockpit_fp.png`. A `aviao_inacabado.png` da fase 1 mostra
a oficina vazia com o Hélio, sem o avião inacabado. `aviao_giro.mp4`, `aviao_pecas.png` e o inacabado ficam para a
fase 2.)

- `aviao_34.png`: avião pronto boiando no mar, 3/4 de cima, com o boneco de 1,8 m em pé no cockpit (ombros para fora).
- `aviao_folha.png`: folha ortográfica frente / lado / cima / 3/4 de baixo (mostra esquis, degrau do casco e boias).
- `aviao_escala.png`: avião ao lado do barco do jogo (Boat2 fantasma) e de um boneco de 1,8 m.
- `aviao_cockpit_fp.png`: **a vista em primeira pessoa do piloto** (câmera em `olho_piloto`, olhando para a frente e
  ~12° para baixo, FOV horizontal ~80°, 1600x900): painel, manche, mãos não precisam aparecer; o horizonte tem de
  aparecer por cima do nariz.
- `aviao_cockpit_34.png`: o cockpit visto de cima e de lado, bem perto, mostrando todos os instrumentos.
- `aviao_pecas.png`: as peças animadas em deflexão máxima (ailerons um para cima e outro para baixo, flaps 35°,
  profundor e leme 25°, manche inclinado, acelerador no máximo), para provar que as dobradiças estão certas.
- `aviao_giro.mp4`: volta de 360° no avião pronto (8–10 s, 30 fps, 1280x720), com a hélice girando e as superfícies
  mexendo (renderize os quadros e junte com o ffmpeg do PATH, ou com o próprio Blender).
- `aviao_inacabado.png`: a oficina com o avião inacabado dentro, o Hélio na frente e o boneco de 1,8 m.
- `hangar_na_ilha.png`: a ilha inteira de cima com a oficina no lugar escolhido e uma seta/linha da rota de decolagem.
- `npc_mecanico.png`: o Hélio frente / 3/4 / perfil ao lado do boneco original do jogo (como `qa_npcs.png`).
- `pena.png`: a pena de perto e a pena no chão de neve e na água (escala de jogo, com o pé do boneco de 1,8 m perto).

Rode tudo, **OLHE cada imagem** (abra o PNG) e itere até ficar bonito, legível e coerente. Use o Workbench ou o Eevee,
o que ficar melhor; as prévias são para o usuário decidir.

## Saída final

Fase 1: além do que está abaixo (por variante), um parágrafo curto por variante (conceito, destaques, pontos fracos).
Escreva no arquivo de saída (`-o`) um resumo curto: arquivos criados, triângulos de cada `.htfm`, a lista de partes
animadas com `piv_*`/`eixo_*` (posições no JSON exportado), os marcadores principais (`piloto`, `olho_piloto`,
`passageiro`, `apoio_*`, `quilha_degrau`), envergadura/comprimento/altura do avião e calado, a posição/rotY escolhida
para a oficina na ilha e os trechos planos para pousar, e qualquer limitação. Não escreva relatório em outro lugar.
