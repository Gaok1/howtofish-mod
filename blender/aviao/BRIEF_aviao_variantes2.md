# Brief: avião do Hélio, NOVAS variantes (D, E, F) para 4 jogadores

Mesmo projeto, mesmas regras e MESMO contrato de `blender/aviao/BRIEF_aviao.md` (leia de novo: história, estilo, eixos,
seção 1 inteira com as peças animadas `piv_*`/`eixo_*` e os marcadores). Você já fez `aviao_A/B/C` (fase 1): o usuário
viu e **quer outros modelos**, porque esses só acomodam bem 2 pessoas ("o segundo lá atrás fica ruim"). O co-op do jogo
é de até **4 jogadores**: o avião tem de levar **4 pessoas com conforto**. Não mexa em `aviao_A/B/C.htfm`.

## O que muda em relação à fase 1

1. **4 lugares confortáveis e bem visíveis**: o piloto + 3 passageiros, todos EM PÉ (o boneco do jogo não senta), cada
   um com o seu "poço"/nicho/banco de pé, borda (braçola) a ~1,05–1,15 m do piso, peito e cabeça para fora. Pense o
   avião A PARTIR dos 4 lugares: por exemplo duas fileiras de dois lado a lado, ou um "U" em volta do piloto, ou dois
   cascos com dois em cada. Regras: ≥ 0,8 m entre os pés de dois lugares vizinhos, espaço para ombros de 0,5 m, ninguém
   atravessando estrutura, montante, asa ou hélice; quem está atrás enxerga por cima/do lado de quem está na frente;
   cada passageiro tem onde segurar (alça, corda, barra) e algo legal para ver (uma janelinha de gelo, um instrumento,
   um amuleto). Nada a menos de 2,25 m acima do piso em cima de qualquer lugar (a cabeça passa).
2. **Marcadores novos** (além dos da fase 1): `seat_0` (= `piloto`) a `seat_3`, nos PÉS de cada lugar, rot 0;
   `olho_seat_0`..`olho_seat_3` (= `seat_N` + 1,65 m em Z); `embarque_l`, `embarque_r`, `embarque_traseiro`.
   Mantenha `piloto` (= `seat_0`) e `passageiro` (= `seat_1`).
3. **Colisão para pisar** (o jogador sobe e anda no avião como no convés do barco): partes separadas
   `aviao_col_<nome>`, só de colisão (o C# esconde o desenho delas), `htf_col="mesh"` (ou `"box"` para caixas): piso e
   bordas do(s) cockpit(s) por dentro e por fora, casco(s), uma placa fina por cima de cada asa, boias/flutuadores,
   esquis, estabilizador e um degrau para subir da água. Formas grossas e convexas por pedaço (caixas e prismas de
   4–12 faces), sem fresta onde o pé prenda, NADA dentro do volume em pé dos 4 lugares (um cilindro de 0,3 m de raio e
   1,9 m de altura em cada `seat_N`). ≤ 1 500 triângulos somando todas as `aviao_col_*`.
4. Envelope: pode ser maior que A/B/C (mais gente): envergadura 12–15 m, comprimento 8–10 m. Hélice ≥ 0,6 m acima da
   água e longe de todas as cabeças. Esquis para terra, casco/boias para a água. Orçamento ≤ 18 000 triângulos (sem
   contar as `aviao_col_*`), cockpit(s) por dentro ≤ 7 000.

## As variantes

Faça **pelo menos 3 conceitos novos, D, E e F, bem diferentes entre si E diferentes de A/B/C**, todos rústicos,
gambiarra e cultura do gelo, anfíbios, com o mesmo cuidado no painel do piloto (velocímetro, altímetro, bússola no pote,
inclinômetro, sino do estol, amuleto, lanterna de cristal). Sugestões (pode propor outras):
- **D — "Baleeira voadora"**: uma baleeira larga (bote de caça à baleia) com duas fileiras de dois, asa alta
  parassol forrada de penas, motor em cima.
- **E — "Catamarã de gelo"**: dois botes/canoas lado a lado ligados por uma plataforma de tábuas, dois lugares em cada
  casco (ou o piloto no meio e três em volta), asa por cima de tudo, hélice atrás.
- **F — algo bem da Geleira**: por exemplo um trenó de carga grande com patins de osso de baleia e asas em leque de
  coruja, ou uma "casinha de pesca no gelo" com asas (a cabana de pesca do lago que criou asas), ou um bote com uma
  "varanda" em volta.

Cada variante sai como `assets/models/aviao_D.htfm`, `aviao_E.htfm`, `aviao_F.htfm` (scripts em `blender/aviao/`),
todas no contrato completo (peças animadas, `piv_*`/`eixo_*`, marcadores da fase 1 + os novos, `aviao_col_*`).

## Prévias (em `build/previews/aviao/variante_D/` etc.)

Para cada variante: `externo_34.png` (boiando, com **4 bonecos de 1,8 m em pé nos 4 lugares**), `externo_folha.png`,
`escala.png` (ao lado do barco do jogo e de um boneco), `em_terra.png`, `cockpit_fp.png` (vista do piloto, como na fase
1), `passageiros.png` (vista de cima e 3/4 mostrando os 4 lugares ocupados, com folga entre eles), `vista_passageiro.png`
(primeira pessoa de quem vai no `seat_3`, o pior lugar: ele tem de ver o mundo e o voo), `colisao.png` (as `aviao_col_*`
em cor chapada por cima do avião) e `pecas.png` (superfícies e manche na deflexão máxima). E uma
`build/previews/aviao/variantes2_lado_a_lado.png` com D, E, F e também A, B, C na mesma escala.

## Saída final

Um parágrafo por variante (conceito, como os 4 vão, destaques, pontos fracos), triângulos de cada `.htfm` e das
`aviao_col_*`, a posição dos `seat_0..3`, e as dimensões (envergadura, comprimento, altura, calado).
