# Maré Invertida • Arte para o SOL

O arquivo editável é `blender/props/Mare_Invertida.blend` (Blender 4.5). A câmera principal abre no quadro 103. Para ver a transformação, use Cycles com os materiais e o compositor ativos. A ilha do Recife ao fundo serve de referência e já existe no mod. A sequência visual dura 192 quadros a 24 fps, sem som. O tempo em que a arena permanece aberta no jogo é livre.

## Montagem em metros

Os 11 modelos de `assets/models` usam eixos de mundo do projeto, Y para cima no Unity. Aplicar escala 1 e usar o mesmo centro para convés, plateia e firmamento. As coordenadas e a orientação dos marcadores já estão em Unity. Os pontos indicam onde os pés tocam o piso.

| Modelo HTFM | Conteúdo e encaixe | Triângulos |
| --- | --- | ---: |
| mare_conves | Disco de 48 m, piso contínuo, oito destroços curvos, quatro pares de caixotes e rosa dos ventos. `centro`, `lutador_1` a `lutador_8` a 20 m do centro e `duelo_1` e `duelo_2` a 11,5 m | 11.442 |
| mare_plateia | Seis patamares entre 26,7 e 35,88 m de raio. `plateia_1` a `plateia_8` ficam no primeiro patamar, raio 27,58 m, Y 6 m. Parapeito de 62 cm e mastros com velas | 16.304 |
| mare_firmamento | Abóbada, corrente, plâncton e astrolábio. Aproximadamente 81 m de raio, de Y −26 até Y 49 m | 3.584 |
| mare_baleia | Baleia da Lua voltada para +X. No quadro 103, o centro fica próximo de (1, 22, 16). Mover o corpo e a constelação juntos | 1.308 |
| mare_cardume | Grupo de 23 peixes. Na prévia, seis instâncias passam acima das velas, em torno da baleia | 184 |
| mare_proa | Metade dianteira com vela coral. Origem na fenda do casco, aponta para +X | 992 |
| mare_popa | Metade traseira com vela turquesa. Mesma origem e mesma orientação da proa enquanto estiverem unidas | 974 |
| fx_mare_onda | Crista, espuma e filete de luz. Raio nominal 24 m. Aumentar X e Z juntos e controlar a altura em Y separadamente | 2.880 |
| fx_mare_gotas | Gotas com cauda. Sobem antes da expansão e voltam a cair na saída | 1.590 |
| fx_mare_ruptura | Fendas curvas com o centro a 42 m de altura. Origem no centro do convés. Abrir de dentro para fora | 1.196 |
| fx_mare_estilhaco | Estilhaço de água com borda brilhante. Na prévia, 46 cópias de tamanhos diferentes caem e giram | 32 |

As 11 malhas compostas somam 40.486 triângulos de origem. A contagem exclui cópias e faces reversas adicionadas pelo carregador. Só o convés e a plateia têm colisores, em quatro partes `level`. Os bancos, tecidos, ferragens e efeitos são decorativos. Os parapeitos fazem parte do cenário. A contenção do público e as regras da partida ficam com o SOL.

## Direção da animação

| Quadros | Ação |
| --- | --- |
| 1–14 | Mostrar a ilha e o casco inteiro. As primeiras gotas se desprendem da água. |
| 15–44 | O raio passa de 0 a 24 m. A onda revela o convés enquanto a ilha permanece visível ao redor. A proa gira primeiro. |
| 45–72 | A onda passa pela arquibancada. A proa fica de cabeça para baixo e o teto de água cobre o céu. |
| 73–134 | Manter a arena legível. Os cardumes cruzam as laterais e a baleia passa acima das velas. |
| 135–158 | O teto racha a partir do centro. Mostrar o cenário de origem entre os fragmentos. |
| 159–192 | Os estilhaços e a água caem. A ilha reaparece, o casco se recompõe e o cenário retorna ao início. |

## Materiais e mapas

O grupo de nós **Maré • Frente de expansão em metros** compara a distância ao centro com o raio animado. As duas saídas separam o interior e o filete de luz. A ilha recebe a máscara invertida. Na ruptura, um Voronoi afasta as bordas das células. O material **05 • Oceano suspenso** combina um gradiente de altura com as cáusticas em movimento. A cauda da baleia tem uma chave de forma, **Impulso da cauda**.

| Mapa na pasta deste guia | Uso |
| --- | --- |
| mare_oceano_4k.png | Panorama equirretangular 4096 × 2048 em sRGB. Contém apenas a água. Usar na parte `01_Abobada` com projeção por direção ou como fundo panorâmico. As outras três partes do firmamento ficam livres para girar. |
| mare_mascaras.png | 1024 × 1024, repetível, dados lineares. Vermelho para cáusticas, verde para espuma e azul para fissuras. |
| mare_corrente.png | 1024 × 1024, repetível, dados lineares. Vermelho e verde para deslocamento horizontal e vertical com ponto neutro 0,5. Azul para ondulação. |

O HTFM mantém a paleta e o brilho do jogo. Os nós animados, as chaves de forma e a composição ficam no Blender. A projeção do panorama usa a direção de visão porque o UV do HTFM aponta para a paleta. A montagem no Unity, os materiais de execução e a sincronização do multiplayer ainda dependem da integração do SOL.

