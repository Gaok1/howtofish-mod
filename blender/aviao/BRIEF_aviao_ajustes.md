# Brief: avião do Hélio, AJUSTES (sem olhos na coruja + telinha de radar no painel + pontos das mãos)

Mesmo projeto e mesmas regras de `blender/aviao/BRIEF_aviao.md` e `blender/aviao/BRIEF_aviao_fase2.md` (estilo, eixos,
contrato). O modelo final é o de `blender/aviao/fase2.py` (função `plane()`, que exporta `assets/models/aviao.htfm`, e
`unfinished()`, que exporta `assets/models/aviao_inacabado.htfm`). O C# já lê o contrato: **não mude nomes de partes,
`piv_*`/`eixo_*` nem os marcadores existentes** (posições iguais). Só pode ACRESCENTAR as partes e marcadores pedidos
abaixo. O `assert data['markers']==old['markers']` do `plane()` vira "todo marcador antigo continua igual" (os novos
entram por cima).

## 1. Tirar os olhos da coruja (pedido do usuário)

Na máscara de proa (`mask()` em `fase2.py`) os olhos são: a íris de gelo em `glow` (o `lathe` SKY/ICE), a pupila (`rod`
INK) e o brilho (`oval` FUR em `glow`). Tire os três dos dois lados. O disco facial (`lathe` BONE/SNOW/DOWN/NAVY/BR) tem
um furo no meio onde ficava a íris: feche esse furo com penas (o disco continua até o centro, DOWN/SNOW, um leve
afundado), para a cara não ficar com dois buracos. Mantenha o resto da cara (disco facial, "sobrancelhas" bravas, bico,
penas da máscara). Se a cara sem olhos ficar estranha (parecer careca, assustadora, ou sem leitura de coruja), diga
isso claramente na saída final e proponha uma alternativa (por exemplo olhos fechados em traço, feitos de penas, sem
brilho), mas entregue a versão sem olhos mesmo assim.

No `aviao_inacabado.htfm` (função `unfinished()`) os mesmos olhos entram como a parte `obra_olhos`: tire também
(a parte pode sumir).

## 2. Telinha de radar no painel do cockpit

O piloto vai ter um radar embutido no painel, como o radar do barco do jogo: o C# desenha a imagem (ilhas, avião,
varredura) numa textura e põe na tela. Você faz a MOLDURA e a caixa, eu faço a imagem.

- Estilo rústico do Hélio: caixa de madeira escura ou lata velha com rebites, aro de latão/ferro, gelo nas quinas, um
  parafuso de ajuste, um pequeno quebra-luz em cima (aba de couro ou lata) para a tela não lavar com o sol. Nada de
  plástico ou tecnologia limpa.
- Tela REDONDA, **26 a 30 cm de diâmetro útil**, inclinada de frente para o olho do piloto (`olho_piloto`), legível a
  partir dali sem ser tapada pela cabeça do manche, pela mão no manche (a mão direita fica no topo do manche), pela mão
  esquerda no acelerador, pelo sino nem pelo pinguim pendurado. Pode ficar acima do painel no centro (no lugar da
  lamparina pequena de cima, se ela sair) ou numa extensão do painel entre o piloto e o copiloto (`seat_1`), virada
  para o piloto; você escolhe pela vista em primeira pessoa. Não esconda os dois mostradores nem a bússola e não
  cubra o horizonte no meio da vista.
- **Não desenhe a superfície da tela**: deixe a abertura redonda do aro com um fundo escuro (vidro fosco escuro,
  material `default`) **8 mm atrás** do plano da tela. Eu crio o disco da tela no plano dos marcadores abaixo.
- Moldura e caixa: parte nova `aviao_radar` (material `default`, sem colisão `none`). Se quiser uma luzinha de
  "ligado" no aro, ela vai numa parte nova `aviao_radar_luz` (`glow`).
- Marcadores novos (no plano da frente da tela, que é onde vou pôr o disco):
  - `radar_centro`: centro da tela;
  - `radar_cima`: ponto na borda de cima da área útil (define o "cima" da imagem e o raio);
  - `radar_direita`: ponto na borda direita da área útil, vista do piloto (define o lado e, junto com os outros, a
    normal da tela, que aponta para o piloto).
- ≤ 600 triângulos para `aviao_radar` + `aviao_radar_luz`.

## 3. Pontos das mãos e dos pés do piloto

O C# vai pôr as mãos do jogador nos comandos (IK procedural). Preciso de marcadores na pose de repouso (manche e
acelerador em zero):

- `mao_manche`: centro da palma da mão direita fechada na empunhadura do manche (no meio da pega, onde os dedos
  fecham);
- `mao_acelerador`: centro da palma da mão esquerda na manopla do acelerador;
- `mao_flap`: idem, na manopla da alavanca dos flaps (mão direita, quando o piloto mexe nos flaps);
- `pe_pedal_l` e `pe_pedal_r`: centro da sola do pé esquerdo/direito em cima de cada pedal.

Se a pega do manche ou a manopla do acelerador forem pequenas demais para uma mão (o jogo usa mãos de ~10 cm de
largura), engorde a pega um pouco, sem mudar os `piv_*`/`eixo_*`.

## Entregas

1. `assets/models/aviao.htfm` e `assets/models/aviao_inacabado.htfm` regenerados (mesmo contrato + o que foi pedido).
2. Prévias em `build/previews/aviao/ajustes/`:
   - `cara_antes_depois.png`: a cara da coruja antes e depois, mesma câmera, perto (3/4 de frente);
   - `aviao_34.png` (o avião inteiro, mesma câmera do `final/aviao_34.png`);
   - `cockpit_fp.png`: vista do piloto (olho a 1,65 m acima de `piloto`, FOV vertical 60°, olhando reto e 12° para baixo)
     com uma imagem de radar de teste na tela (disco verde-escuro com anéis, uma linha de varredura e 3 pontos coloridos,
     pode ser uma textura que você mesmo gera) para conferir a legibilidade;
   - `cockpit_34.png`: o painel de fora, mostrando a moldura do radar;
   - `maos.png`: os marcadores `mao_*` e `pe_*` como esferinhas coloridas no cockpit.
3. Saída final curta: o que mudou, posição dos marcadores novos (`radar_*`, `mao_*`, `pe_*`), triângulos, e se a cara
   sem olhos ficou boa ou estranha.
