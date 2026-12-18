# BRIEF: escolher os sons da Coruja-mãe e do filhote (Astra)

O Claude baixou candidatos do Explorar do ElevenLabs para cada momento da luta, já normalizados (mono 48 kHz, começo
cortado, pico em −1 dB), em pastas por ação:

    /home/gaok1/tmp/claude/2026-12-18-coruja-mae/sons_candidatos/<acao>/<acao>_NN.wav
    /home/gaok1/tmp/claude/2026-12-18-coruja-mae/sons_candidatos/<acao>/bruto/lote.json   (id, descrição, link, busca)
    /home/gaok1/tmp/claude/2026-12-18-coruja-mae/sons_candidatos/<acao>/anterior_*.wav + anteriores.json
        (os que já estavam no jogo ou baixados antes; podem ganhar de novo se forem os melhores)

Sua tarefa: ESCOLHER o melhor de cada ação (ou uma mistura de dois, se ficar claramente melhor), preparar o arquivo final
e dizer por quê. Ouça/analise de verdade (duração, envelope, espectro, onde está o ataque, cauda, ruído, cliques, voz
humana indesejada, música). Se nenhum candidato servir para uma ação, pode buscar e baixar mais com
`python3 tools/sons.py buscar "..."` / `baixar N nome` (grava em assets/sounds_src; não gasta crédito).

Contexto: a Coruja-mãe é uma coruja-das-neves de 39 m de envergadura, dentro de uma nevasca densa; o filhote é a coruja
pequena (4,8 m) da primeira metade da luta. Jogo low-poly, tom de fantasia sombria, sem gore.

## Ações, o que cada uma pede e o arquivo final (nomes fixos: o código já usa esses nomes)

| ação (pasta) | momento no jogo | o que tem que ser | arquivo final em assets/sounds/ |
|---|---|---|---|
| filhote_chamado | o filhote para no ar e chama a mãe (clipe de 2,6 s) | chamado agudo, aflito, de filhote de ave de rapina; 2 a 4,5 s | coruja_filhote_chama.wav |
| filhote_choro | o filhote foge chorando; toca a cada 1,6 s, 4 vezes | choro/piado aflito curto, que não canse repetido; ≤ 2 s | coruja_filhote_chora.wav |
| mae_grito | O GRITO GIGANTE: com ela ainda invisível, a 300 m, antes de aparecer no horizonte | o som mais importante da luta: ALTO, GRAVE, de arrepiar, ouvido de longe; grito de ave colossal (não rugido de leão/dinossauro genérico), com corpo grave e cauda/eco longos; 4 a 8 s | coruja_mae_piado.wav |
| mae_grito (de novo) | ela entra na luta (chega e grita na cara do jogador) | o mesmo grito ou um irmão mais curto e mais agressivo; 2,5 a 5 s | coruja_mae_rugido.wav |
| mae_asas_chegada | ela aparece no horizonte e vem planando ~20 s | (a) 3 a 4 batidas pesadas e lentas ouvidas de longe, para o começo da chegada; (b) UMA batida grave isolada (≤ 1,5 s) que repete a cada 3 s na chegada e nas batidas dela na luta | (a) coruja_mae_chegada.wav, (b) coruja_mae_asas.wav |
| mae_rasante | a passada rasante (46 m/s) logo acima do jogador | vento pesado de corpo gigante passando, com cauda; 1,5 a 3 s | coruja_mae_rasante.wav |
| mae_garras_impacto | as garras cravam no gelo/neve | pancada grave + gelo rachando; 1 a 2 s | coruja_mae_impacto.wav |
| mae_decola | ela arranca as garras do chão e decola com rajada | rajada de asas gigantes; 1 a 2,5 s | coruja_mae_decola.wav |
| mae_grito_ataque | Grito Colossal: o golpe do grito (onda de geada até 48 m) | grito agressivo e cortante, curto, que funcione como golpe; 1,5 a 3 s | coruja_mae_grito_ataque.wav |
| mae_penas | Vendaval de Penas: 3 batidas de asa soltando leques de penas de gelo em 1,6 s | sopro + lâminas/penas assobiando; 1,5 a 3 s | coruja_mae_penas.wav |
| mae_chuva | Nevasca de Estalactites: cristais se formando no céu antes de cair | gelo se formando/estalando, grande; 1 a 2,5 s | coruja_mae_chuva.wav |
| mae_pio | o pio dela no voo, de tempos em tempos (é o que diz onde ela está na névoa) | pio de coruja enorme, grave e oco; 1 a 3 s | coruja_mae_pio.wav |
| mae_morte | ela morre e cai | grito de morte de ave gigante, que vai sumindo; 2 a 5 s | coruja_mae_morte.wav |

## Como entregar

- Prepare cada final com `python3 tools/prepara_som.py entrada.wav assets/sounds/<final>.wav` (mono 44,1 kHz PCM16,
  silêncio cortado, pico em −1 dB) ou `--mistura base camada saida --ganho G [--atraso-ms A] [--do-pico]`.
  Numpy: `PYTHONPATH=/nix/store/k2hrk2zc3sigr9scpyccivdnzxc63s64-python3.13-numpy-2.4.4/lib/python3.13/site-packages`.
  ffmpeg está no PATH (pode usar filtros como acompressor/alimiter/afade se ajudar).
- Os dois gritos da mãe (coruja_mae_piado e coruja_mae_rugido) têm que sair ALTOS: pico −1 dB e RMS de pelo menos
  −14 dB (comprima/limite se precisar, sem distorcer feio), graves presentes (abaixo de 300 Hz).
- Pode sobrescrever os coruja_mae_*/coruja_filhote_* que já existem em assets/sounds. Não mexa em nenhum outro som.
- Escreva `assets/sounds_src/escolha_coruja_mae.md`: uma linha por ação: momento → arquivo final → de onde veio
  (pasta/arquivo do candidato, id e descrição do Explorar, link) → por que ganhou (1 frase) → volume sugerido (0 a 1) e
  se precisa de distância longa no jogo. Copie também os originais escolhidos para assets/sounds_src/ com nome
  `escolha_<acao>.wav` (o arquivo de origem fica no repo).
- Não mexa em C#, boss_sfx.json, anim.json, htfm. Não apague as pastas de candidatos.
- Ao terminar, responda com a mesma tabela (momento → arquivo → origem → porquê).
