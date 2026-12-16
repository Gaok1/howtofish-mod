# Brief: gatling de arpões, rodada 4: conceito C (Leque de porão) alimentado por ESTEIRA de um caixote

Leia antes os briefs das rodadas 1 a 3 (`BRIEF_gatling_conceitos*.md`) e o que você entregou na rodada 3
(`build/previews/gatling3/`, `ossos_e_pivos.md`, `blender/weapons/gatling_conceitos3.py`). Os limites técnicos
continuam valendo: mira livre, primeira pessoa legível, estilo do jogo, nada fofo, sem git, e não mexer em C#,
`htflib.py` nem nos scripts antigos.

## Decisão do usuário
- A arma é o **conceito C, Leque de porão**: os quatro pares de tubos ficam recolhidos junto ao fuste, avançam e se
  abrem em leque na ponta, e a manivela do carretel ganha o braço articulado. A transformação e a volta continuam como
  você fez na rodada 3 (`conceito_c.blend`, ossos `Tambor` e `Pa1` a `Pa4`).
  - Nota: uma versão anterior deste brief dizia "B". O usuário escolheu o **C**. Se você já começou algo do B nesta
    pasta, descarte e refaça no C.
- A munição **muda inteira**. O "feixe" em coroa (speedloader de 8) **sai**: era pouca munição e a roda não puxava nada
  de lugar nenhum. A culpa foi do brief, não sua.

## A munição nova (ideia do usuário)
- **"Caixote de arpões"**, item comprado (um item, um bolso): um caixote enferrujado e remendado. Dentro, dobrada em
  zigue-zague, vem uma **esteira de ~60 arpõezinhos presos lado a lado** entre duas correntes (ou corrente e corda
  alcatroada), como uma fita de metralhadora, só que de arpões.
- **Engatar:** com a gatling montada, o jogador chega perto do caixote no chão e aperta R. A ponta da esteira (com um
  gancho ou presilha) pula para a **boca de alimentação** da roda.
- **Andar:** o caixote fica parado e a esteira vai saindo dele, chacoalhando atrás do jogador. Quando sai inteira,
  vira um **rabo de arpões arrastando no chão** atrás dele. "Ele vai ficar sendo seguido por um feixe de arpão."
- **Atirar:** cada tiro come um elo do lado da arma, e o rabo encolhe. A munição que sobra se vê pelo tamanho do
  rabo. Não há mais recarga de tambor.
- **A esteira é do arpão:** ao morrer, o arpão cai no chão com a esteira presa (o rabo fica estendido no chão junto
  dele), e quem pegar o arpão continua. Ao desmontar, a esteira enrola no carretel e volta quando monta de novo.

## O que muda na arma C
- **Boca de alimentação do lado esquerdo** (lado da câmera), na traseira do conjunto de tubos. Tem uma **estrela dentada** (roda de
  dentes) que morde os elos e puxa a esteira enquanto a roda gira.
  - Os arpões da esteira entram **paralelos ao cano**, como cartuchos numa metralhadora de fita. A esteira corre de
    lado, perpendicular ao cano, e entra pela boca.
  - Peça móvel `Estrela`, que gira com o tambor (diga a relação de giro).
- Em primeira pessoa, a esteira tem de aparecer **entrando na boca** e os arpões sumindo dentro da roda: é o melhor
  momento visual da arma. A mira continua livre.
- **Os tubos do leque continuam**, porque o conjunto gira e dispara por eles. Mas agora a esteira alimenta o conjunto.
- Ajuste em `ossos_e_pivos.md` o que mudar no C: a estrela, a boca e o pivô da ponta da esteira presa na boca.

## Modelos para EXPORTAR já nesta rodada
(Você já exportou uma primeira versão dos três às 17:47, ainda pensando no B. Revise-os para o C: a presilha da ponta
tem de casar com a boca do C. Se já estiverem bons, mantenha.)
Os três são simples e não dependem do esqueleto da arma. Use `htflib.export_model`, com `htf_mat="default"`,
`htf_col="none"` e metros reais de jogo (a escala do arpão em jogo; confira pelo `weapon_arpao.htfm` ou pelas
prévias). Vão para `assets/models/` (só estes três arquivos, nada mais nessa pasta):
1. **`item_caixote_arpoes.htfm`**: o caixote com a esteira dobrada dentro, sem tampa ou com a tampa aberta presa por
   corda, para dar para ver os arpões. A ponta da esteira pende pela borda, com a presilha. Por volta de 0,5 × 0,35 ×
   0,3 m (ajuste ao que ficar bom ao lado do jogador). Origem no centro do fundo. **Até ~900 triângulos.**
2. **`fx_esteira_elo.htfm`**: **um elo**, isto é, um arpãozinho com os dois pedaços de corrente que o ligam ao
   próximo.
   - O jogo enfileira dezenas deles por código ao longo de uma corrente simulada, então ele **tem de ser barato**:
     **≤ 60 triângulos**.
   - Eixos do elo: origem no centro do elo; **+Y = ponta do arpão**; **+X = direção do próximo elo** (passo da
     esteira); **+Z = cima** (a esteira deitada no chão).
   - Os mesmos arpõezinhos que saem da roda (mesmo tamanho e cara).
   - **Informe o passo** (distância entre elos, em m) e o comprimento do arpão.
3. **`fx_esteira_ponta.htfm`**: a ponta da esteira (presilha ou gancho que engata na boca), nos mesmos eixos do elo,
   com origem no ponto de engate. Até ~80 triângulos.

Rode `blender --background --factory-startup --python tools/zfight.py -- <htfm> --limite 0.025 --escala <tamanho>` nos
três e mostre a saída.

## Prévias (`build/previews/gatling4/`, script `blender/weapons/gatling_conceitos4.py`)
- `heroi.png`: a arma C montada, com a esteira entrando pela boca e descendo para trás.
- `fp_tiro.gif`: primeira pessoa atirando, com a manivela girando, a roda girando e a esteira correndo para dentro da
  boca, elo por elo.
- `engatar.gif`: primeira pessoa olhando o caixote no chão; aperta R, e a ponta da esteira pula para a boca.
- `rabo.png` e `rabo.gif`: terceira pessoa. Use um boneco simples (cápsula ou bonequinho low poly) segurando a arma,
  andando e arrastando o rabo de arpões. O caixote fica para trás, e a esteira sai dele até soltar.
- `caido.png`: o arpão caído no chão com o rabo de esteira estendido, como fica quando o jogador morre.
- `caixote.png`, `elo.png` e `ponta.png`: os três modelos exportados, de perto.
- `comparacao.png`: uma prancha com tudo.

Olhe tudo e itere. Antes de entregar, pergunte a si mesmo: "dá vontade de sair arrastando esse rabo de arpões?"
Se não der, continue.

## No fim, responda
- O que mudou no C e onde ficam a boca e a estrela (pivô e eixo).
- Os três modelos exportados: caminho, triângulos, tamanho, origem e eixos. Do elo, o **passo** e o comprimento.
- A saída do `zfight.py`.
- Os caminhos das imagens.
- O que ficou difícil ou de fora.
