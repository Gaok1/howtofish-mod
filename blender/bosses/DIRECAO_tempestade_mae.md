# Coruja-mãe · A tempestade no ninho

O primeiro sinal é o piado no céu vazio. Somem os picos, a outra margem e depois os pinheiros. No espaço que ficou entre as árvores, duas manchas sobem e descem juntas. Só no fim da aproximação se lê a coroa. No rugido, a última referência é o gelo ao lado do jogador. Durante a luta, o vento continua atravessando o quadro mesmo quando a mãe passa por trás da câmera.

**Decisão central** — zero tufos nos ossos em todas as fases. A tempestade ocupa a ilha. A distância da mãe controla o avanço durante a chegada. Desde o primeiro rugido, a vista fica travada em **3 m** até a morte ou a partida, mesmo entre ataques.

## Mundo e som

Usar Exp2. Para um ponto a distância `r` da câmera, a contribuição do material é `T(r) = exp(−(ρ r)²)`, com `ρ = 1,6/V`. Em `V` ainda passa 7,73% do material. As cores são sRGB de referência. Aplicar a cor do fog também à base do céu. Tingir o topo de dia e de noite, apagar o contraste do sol e da lua e baixar o ruído do céu até zero aos 300 m.

| Fase | V (m) | ρ (m⁻¹) | Fog e horizonte | Topo do céu | Véu branco α | Volume do vento |
|---|---:|---:|---|---|---:|---:|
| Claro, referência da prévia | 420 | 0,00381 | `#D4EAFA` | `#4488B7` | 0 | 0 |
| Chamado do filhote | 195 | 0,00821 | `#D1E4F1` | `#739CBC` | 0,010 | 0,14 |
| Grito distante, mãe invisível | 102 | 0,01569 | `#C4D9E6` | `#A6BFD3` | 0,025 | 0,085 |
| 300 m | 74 | 0,02162 | `#BBD0DF` | `#B5CBDB` | 0,035 | 0,29 |
| 150 m | 40 | 0,04000 | `#B5CADB` | `#AFC4D6` | 0,050 | 0,43 |
| 60 m | 16 | 0,10000 | `#A9BFD1` | `#A3BACD` | 0,065 | 0,56 |
| 30 m, aplicar já na parada a 34–35 m | 8 | 0,20000 | `#9AB3C8` | `#94AEC4` | 0,080 | 0,68 |
| Luta | **3** | **0,53333** | `#91AABF` | `#91AABF` | 0,120 | 0,85 |
| Morte ou partida, em 3 s | 3 → original | 0,53333 → original | restaurar | restaurar | 0,120 → 0 | 0,85 → 0 |

- **Chamado e fuga** — guardar os valores reais do mundo antes de iniciar. Entrar na linha do chamado em 0,9 s. Durante a fuga do filhote aproximar-se da linha do grito. Ouvem-se o filhote e a primeira corrente de vento.
- **Grito** — manter a mãe inteira oculta em `Hidden`, inclusive sombra, cascas e olhos. Tocar `coruja_mae_piado` com o vento já reduzido. Preservar os 2,6 s de espera do jogo. Ao sair de `Hidden`, atingir a linha de 300 m e abrir o alfa da sombra em 0,65 s com SmoothStep.
- **Chegada** — usar distância horizontal ao jogador no ninho, em metros. Interpolar linearmente as linhas em 300 → 150 → 60 → 35, saturando abaixo de 35. Interpolar V antes de calcular ρ. Usar o maior avanço já atingido para evitar que um passo para trás reabra o céu. Tocar `coruja_mae_chegada` e acentuar as batidas de `MaeChegada` com `coruja_mae_asas`.
- **Fechamento** — na entrada de `MaeRugido`, fazer SmoothStep de 1,25 s da última linha de aproximação à linha de luta, inclusive para trocar as curvas da sombra. O golpe de asa e o rugido em 1,2 s coincidem com a perda do horizonte. Quem entra no meio da luta recebe os valores de luta diretamente.
- **Vento** — `nevasca.wav` em laço 2D. A coluna já inclui o recuo durante o piado. No rugido, multiplicar por 0,47 com ataque de 0,15 s, sustentar 0,8 s e voltar em 0,6 s. Evitar somar uma segunda redução. No rasante, `coruja_mae_rasante` entra antes dos olhos e continua depois da passagem.
- **Saída** — zerar a emissão dos olhos em 0,15 s e a sombra em 0,35 s. Desfazer vento, partículas, véu e tintas com `u = SmoothStep(0,1,t/3)`. Usar `V = 3 × (V_original/3)^u` para abrir primeiro o ninho. Ao fim, repor modo, densidade, distâncias, cores e propriedades do céu salvos e parar o laço. Cancelar a transição de chegada se a partida ocorrer antes da luta, partindo dos valores correntes.

## Sombra e olhos

Desenhar sobre a malha normal, que continua recebendo fog. Usar a mesma cor fria **`#182532`** no núcleo e nas três cópias infladas, sem luz e sem fog. Os alfas são individuais, na ordem núcleo, casca 1, 2 e 3. A última coluna de alfa mostra a cobertura combinada máxima antes das faixas de névoa e do véu.

| Fase | Inflação das cascas em metros | α núcleo · 1 · 2 · 3 | α combinado | Olhos, intensidade e alcance |
|---|---|---|---:|---|
| Chamado | desligadas | 0 · 0 · 0 · 0 | 0 | 0, desligados |
| Grito invisível | desligadas | 0 · 0 · 0 · 0 | 0 | 0, desligados |
| 300 m | 1,10 · 2,40 · 4,00 | 0,022 · 0,045 · 0,040 · 0,023 | 12,4% | 0 |
| 150 m | 0,95 · 2,00 · 3,30 | 0,035 · 0,067 · 0,054 · 0,030 | 17,4% | 0 |
| 60 m | 0,62 · 1,30 · 2,10 | 0,075 · 0,100 · 0,070 · 0,036 | 25,4% | 0 |
| 30–35 m | 0,28 · 0,64 · 1,10 | 0,145 · 0,115 · 0,068 · 0,032 | 31,7% | 0 |
| Luta, até 11 m do centro | 0,28 · 0,64 · 1,10 | 0,220 · 0,125 · 0,075 · 0,035 | 39,1% | 0,33 até 11 m da íris, zero a 16 m |
| Morte ou partida | manter até apagar | atuais → 0 | 0 em 0,35 s | 0 em 0,15 s |

**Distâncias em 3D.** Multiplicar cada alfa por `1 − T(d)`, onde `d` vai da câmera ao centro da mãe. Só na luta, multiplicar também por `S((43 − d)/32)`, com `S(x) = u²(3 − 2u)` e `u = clamp01(x)`. A cobertura conjunta é `1 − produto(1 − αᵢ)`. A 43, 35, 30, 20 e 10 m dá respectivamente 0%, 6,9%, 15,6%, 32,5% e 39,1%. Assim a mãe pode sumir no fim da chegada sem aliviar o fog. Na luta, o material comum contribui com 32% a 2 m, 7,7% a 3 m e menos de 0,1% a 5 m.

**Bordas.** Calcular a normal média por posição coincidente, ponderada pela área dos triângulos, para unir as divisões de cor da malha. Deslocar por essa normal em metros de mundo depois da pose ou compensar a escala ao gerar as cópias. Contar uma superfície por camada, com teste de profundidade contra o cenário. Não acumular transparência de cada pena sobreposta. A casca externa dá a largura da mancha, e o núcleo só assume o maior peso no fim. Não usar desfoque de tela.

**Olhos.** Usar os anéis aditivos existentes nos marcadores `olho_r` e `olho_l`, seguindo a cabeça, antes da névoa da câmera. Para cada íris a distância `e`, somar `(#64D8FF) × 0,33 × S((16 − e)/5)` no pico do anel. Raio local 0,093, avanço 0,014, perfil linear de intensidade 0 → 1 → 0 nos raios relativos 0,50 → 1 → 1,35. Desligar na face de trás. Nenhum ganho de tamanho à distância.

## Neve e névoa na câmera

Velocidades horizontais em m/s. Medidas dos flocos em cm, comprimento × largura. Para cada plano, sortear uma vez a distância frontal `z` entre **2,6 e 6,2 m**. Largura **2,2–3,4 × z** e altura **0,85–1,6 × z** em todas as fases ativas. Um plano a 4 m mede de 8,8 a 13,6 m de largura e de 3,4 a 6,4 m de altura.

| Fase | Flocos | m/s | Traço (cm) | Planos | α do plano | m/s |
|---|---:|---:|---|---:|---:|---:|
| Claro | 0 | 0 | 0 | 0 | 0 | 0 |
| Chamado | 95 | 1,8 | 2,5 × 0,65 | 3 | 0,09 | 1,2 |
| Grito | 215 | 3,4 | 4 × 0,75 | 6 | 0,17 | 2,3 |
| 300 m | 330 | 4,5 | 5 × 0,80 | 8 | 0,21 | 2,8 |
| 150 m | 520 | 6 | 7 × 0,85 | 10 | 0,26 | 3,6 |
| 60 m | 780 | 8 | 10 × 0,92 | 12 | 0,30 | 4,4 |
| 30–35 m | 990 | 10 | 13 × 1,00 | 14 | 0,34 | 5,2 |
| Luta | **1 450** | **13** | **17 × 1,10** | **18** | **0,43** | **6,6** |
| Morte ou partida | atual → 0 | → 0 | → 0 | atual → 0 | → 0 | → 0 |

1. Distribuir os planos **na câmera**, do mais distante ao mais próximo. Usar as seis células de `assets/art/coruja_mae/nevoa_volume.png` em ordem cíclica, quatro volumes para dois fiapos. RGB original, alfa reto multiplicado pela tabela. Sem segundo fog nos efeitos de câmera. Deslocar da esquerda para a direita com queda de 0,12 m por metro, velocidade × 0,78–1,18 e centro inicial em altura ±0,63 z. Reciclar de +2,3 z para −2,3 z, fora do quadro. Integrar o deslocamento sem reiniciar as posições na mudança de fase.
2. Espalhar os traços em profundidade de 1,4 a 8 m, com margem de reciclagem fora da tela. Cor `#F7FCFF`, alfa 0,19–0,76 reduzido linearmente até 55% desse valor a 8 m. Variar tamanho × 0,55–1,25 e velocidade × 0,74–1,26. Queda de 1,4 m/s mais 11–32% da velocidade lateral. Manter as sementes por partícula.
3. Cobrir com o véu branco uniforme abaixo do HUD. A tempestade deve atravessar os olhos e os espaços vazios com a mesma força.

## Conferência das prévias

Rodar da raiz com `blender -b --factory-startup --python-exit-code 1 -P blender/bosses/tempestade_mae.py`. Acrescentar `-- quadros` para gerar somente os PNGs. Saída em `build/previews/`, prefixo `coruja_mae_tempestade_`.

- **chegada.mp4** — 12 s. Claro em 0 s, chamado em 0,9 s, piado sem mãe em 2,4 s, 300 m em 3,9 s, 150 m em 6,6 s, 60 m em 8,6 s, 35 m em 10 s e fechamento completo em 11,25 s.
- **luta.mp4** — 6 s. O vento segue sozinho, a sombra cruza o campo, os olhos passam perto de 2,8 s e as garras saem do quadro. Distância mínima da câmera ao centro de 9,2 m.
- **PNG** — `claro`, `chamado`, `grito`, `300m`, `150m`, `60m`, `35m`, `fechamento`, `luta`, `olhos` e `rasante` são quadros dos filmes. `30m` testa o limite da tabela. `morte` mostra a metade da recuperação, com vista de 35,5 m. O fim coincide com `claro`.

A câmera só se inclina, com os olhos a 1,6 m. O cenário é uma ilha simplificada com o ninho original. O Blender renderiza a ilha e a profundidade em Cycles e posa o HTFM no Albatross a 8 × 1,15 com os clipes do JSON. O script projeta os triângulos das cascas e compõe as camadas em sRGB. Nas distâncias filmadas, o corpo sob a sombra é aproximado pela cor do fog. A aproximação foi condensada e o rasante desacelerado para 11 m/s no vídeo. Esses tempos de montagem não alteram as velocidades de jogo.
