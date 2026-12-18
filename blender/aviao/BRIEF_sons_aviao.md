# Brief: escolher os sons do avião do Hélio (mod "Arquipélago Perdido", How to Fish)

O avião é um bote de madeira transformado em hidroavião, rústico e gambiarra, da Geleira (gelo, frio, vento cortante).
Leia `blender/aviao/BRIEF_aviao.md` só pela seção "A história" para pegar o clima. O código C# já existe e toca os sons
pelos nomes abaixo; você só escolhe e copia os arquivos. Não mexa em C#, não faça commit, não instale nada.

## Candidatos

`/home/gaok1/tmp/claude/2026-12-18-aviao/sons_candidatos/<acao>/`: 4–5 candidatos por ação (`<acao>_<n>.wav`, já
normalizados: WAV PCM 16-bit 44,1 kHz, mono, pico -1 dB; os laços já vêm cortados com emenda sem clique, e o original
inteiro como `<acao>_<n>_orig.wav`). Cada pasta tem um `lista.md` com a descrição original, duração, se é laço e uma nota.
Ninguém ouviu os sons: decida pela descrição E pela análise do áudio (ffmpeg/ffprobe estão no PATH; pode usar Python
com o que tiver, como o venv em `sons_candidatos/_ferramentas/` se ele tiver numpy). Olhe envelope, espectro (gere
espectrogramas PNG com `ffmpeg -lavfi showspectrumpic` e OLHE), ruído de fundo, cliques, música/voz indesejada, se o laço
emenda bem (compare o fim com o começo) e se a rotação do motor fica estável no laço.

## O que cada ação precisa (e o nome final)

| ação (pasta) | arquivo final em `assets/sounds/` | como o jogo usa |
| --- | --- | --- |
| motor_partida | `aviao_motor_partida.wav` | uma vez, quando o motor engasga e pega (1,3 s de tosse antes) |
| motor_lenta | `aviao_motor_lenta.wav` | laço; pitch 0,75–1,05 conforme a rotação; volume cai quando acelera |
| motor_cheio | `aviao_motor_cheio.wav` | laço; pitch 0,8–1,2; cruza com o de lenta (os dois têm de soar como o MESMO motor) |
| motor_corta | `aviao_motor_corta.wav` | uma vez, ao desligar/sair |
| vento_voo | `aviao_vento.wav` | laço; volume e pitch sobem com a velocidade do ar (cockpit aberto) |
| estol_alarme | `aviao_estol.wav` | repetido a cada 0,55 s enquanto o avião está perto de estolar (é um sininho/apito no painel) |
| estol_tremor | `aviao_tremor.wav` | de tempos em tempos durante o estol (estrutura tremendo) |
| taxi_agua | `aviao_taxi_agua.wav` | laço; casco batendo na água taxiando |
| pouso_agua | `aviao_pouso_agua.wav` | uma vez, ao tocar a água |
| pouso_terra | `aviao_pouso_terra.wav` | uma vez, ao tocar a neve/chão com os esquis |
| esqui_neve | `aviao_esqui.wav` | laço; esquis deslizando |
| madeira_range | `aviao_range.wav` | de vez em quando em curva forte |
| batida | `aviao_batida.wav` | uma vez, quando o avião quebra |
| flap_manivela | `aviao_flap.wav` | uma vez, ao mexer na alavanca dos flaps |
| oficina_ambiente | `aviao_oficina.wav` | laço baixinho perto da oficina do Hélio |
| pena_brilho | `aviao_pena.wav` | tilintar de cristal de uma pena no chão (a cada 4–7 s) |
| desbloqueio | `aviao_desbloqueio.wav` | uma vez, quando o jogador pega as chaves do avião |

Prefira: som limpo, sem música, sem voz, sem passarinho; motor de cara rústica (motor de popa velho, monomotor antigo
pequeno), não jato nem carro moderno. Se o melhor candidato precisar de um ajuste leve (aparar silêncio, fade curto,
baixar o volume para não estourar perto dos outros do jogo em `assets/sounds/`), faça com ffmpeg e mantenha o formato
(WAV PCM 16-bit 44,1 kHz; mono, exceto o vento, que pode ser estéreo).

## Entregas

1. Copie o escolhido de cada ação para `assets/sounds/` com o nome final da tabela (17 arquivos).
2. Uma folha `build/previews/aviao/sons_escolhidos.png` com o espectrograma do escolhido de cada ação (uma linha por
   ação, com o nome).

## Saída final

No arquivo de saída (`-o`): uma linha por ação: escolhido, por quê (1 frase) e o segundo colocado. E qualquer ação em que
nenhum candidato presta.
