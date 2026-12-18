# BRIEF: escolher os sons da Mesa de 21 do pirata (Astra)

O Claude baixou candidatos do Explorar do ElevenLabs para cada ação da mesa, em pastas por ação:

    /home/gaok1/tmp/claude/2026-12-18-21/sons_candidatos/<acao>/<nome>.wav        (original, 48 kHz)
    /home/gaok1/tmp/claude/2026-12-18-21/sons_candidatos/<acao>/norm/<nome>.wav   (mono 44,1 kHz, silêncio cortado, pico −1 dB)
    /home/gaok1/tmp/claude/2026-12-18-21/sons_candidatos/<acao>/indice.txt        (arquivo, duração, descrição, link)
    /home/gaok1/tmp/claude/2026-12-18-21/sons_candidatos/<acao>/lote.json         (id, descrição, link)

Sua tarefa: ESCOLHER o melhor de cada ação (ou uma mistura de dois, se ficar claramente melhor), preparar o arquivo final
e dizer por quê. Analise de verdade (duração, envelope, espectro, onde está o ataque, cauda, ruído, cliques, música ou
voz indesejada, se é uma batida só ou várias). Se nenhum candidato servir, pode buscar e baixar mais com
`python3 tools/sons.py buscar "..."` / `baixar N nome` (grava em assets/sounds_src; não gasta crédito).

Contexto: mesa de 21 (blackjack) num cassino pirata de ilha tropical/gelada/fantasma, jogo low-poly e bem-humorado.
O crupiê é um pirata de um olho só, barbudo, debochado. A câmera fica bem em cima da mesa (sons de perto, secos). Os sons
de carta e de ficha **repetem muito** (cada carta dada, cada ficha posta): têm de ser curtos, limpos e não cansar.

## Ações e arquivo final (nomes fixos: o código usa esses nomes)

| ação (pasta) | momento no jogo | o que tem que ser | arquivo final em assets/sounds/ |
|---|---|---|---|
| embaralhar | o pirata embaralha (riffle) antes de dar as cartas, ~1 vez a cada 5 mãos | riffle + ponte, rápido; 0,8 a 1,6 s | mesa21_embaralhar.wav |
| maco_bate | o maço é batido/acertado na mesa e posto no sapato | 1 ou 2 batidinhas secas; ≤ 0,8 s | mesa21_maco.wav |
| carta_desliza | cada carta tirada do sapato e deslizada no feltro (repete 4+ vezes por mão, a ~0,5 s) | um "fff-tac" curto e macio; 0,2 a 0,5 s; ataque logo no começo | mesa21_carta.wav |
| carta_vira | o pirata vira a carta dele / a carta vira ao cair | estalo de papel curto; 0,2 a 0,5 s | mesa21_vira.wav |
| ficha_poe | o jogador clica e põe UMA ficha na aposta (repete muito, às vezes 10 em 2 s) | um "clac" de ficha de argila sobre ficha; ≤ 0,3 s | mesa21_ficha.wav |
| fichas_pilha | o pirata empurra o pagamento / puxa a aposta perdida / o jogador recolhe o ganho | pilha de fichas deslizando e tilintando; 0,4 a 1,0 s | mesa21_fichas.wav |
| vitoria | o jogador ganhou a mão | jingle curto e alegre, cassino/pirata, sem voz; 0,6 a 1,3 s | mesa21_vitoria.wav |
| blackjack | vinte-e-um de cara (paga 3:2) | o grande: fanfarra de tesouro pirata com moedas; 1,2 a 3 s | mesa21_blackjack.wav |
| derrota | o jogador perdeu/passou de 21 | "uá-uá" cômico curto, não triste demais; 0,6 a 1,8 s | mesa21_derrota.wav |
| pirata_riso | a casa ganhou: o pirata gargalha | risada de pirata velho, rouca, "har har"; 1 a 2,5 s; sem música | mesa21_pirata_riso.wav |
| pirata_lamenta | o jogador ganhou: o pirata resmunga | grunhido/resmungo frustrado ("arrgh", "hmpf"); 0,6 a 1,5 s | mesa21_pirata_lamenta.wav |
| pirata_espanto | vinte-e-um de cara: o pirata se espanta | exclamação de espanto rouca; 0,5 a 1,4 s | mesa21_pirata_espanto.wav |
| pirata_saudacao | alguém senta à mesa | "Arrr!" / "Ahoy!" de boas-vindas; 0,6 a 1,6 s | mesa21_pirata_saudacao.wav |

As 4 vozes do pirata têm de parecer **a mesma pessoa** (mesmo timbre, mais ou menos); se não der, priorize riso e
saudação. Sem palavras em outra língua.

## Como entregar

- Prepare cada final com `python3 tools/prepara_som.py entrada.wav assets/sounds/<final>.wav` (mono 44,1 kHz PCM16,
  silêncio cortado, pico em −1 dB) ou `--mistura base camada saida --ganho G [--atraso-ms A] [--do-pico]`.
  Numpy: `PYTHONPATH=/nix/store/k2hrk2zc3sigr9scpyccivdnzxc63s64-python3.13-numpy-2.4.4/lib/python3.13/site-packages`.
  ffmpeg está no PATH (pode cortar com atrim/afade se um candidato tiver duas batidas e você só quiser uma).
- Não mexa em nenhum outro som de assets/sounds, nem em C#, htfm, anim.json.
- Escreva `assets/sounds_src/escolha_21.md`: uma tabela, uma linha por ação: momento → arquivo final (duração) → de onde
  veio (pasta/arquivo do candidato, id e descrição do Explorar, link) → por que ganhou (1 frase) → volume sugerido
  (0 a 1). Copie também os originais escolhidos para `assets/sounds_src/escolha_21_<acao>.wav`.
- Não apague as pastas de candidatos.
- Ao terminar, responda com a mesma tabela.
