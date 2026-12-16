# Brief: gatling de arpões, rodada 2 de conceitos (engenhoca, gambiarra, ferrugem)

Leia antes `blender/weapons/BRIEF_gatling_conceitos.md` (rodada 1). **O que é, o porquê, os limites e o formato da
resposta continuam valendo.** Este brief muda a direção de arte e acrescenta o encaixe com o carregador.

## O que o usuário achou da rodada 1
Ele recusou as três: boia, baiacu e lula. Nas palavras dele: "a inspiração é algo **engenhoca, gambiarra e
ferrugem**. **Nada de coisa bonitinha.**"
- **Nada de bicho**, rosto, olho, bochecha nem mascote. Nada de cor de brinquedo (rosa, turquesa, listras alegres).
- Pense em sucata de estaleiro: ferro enferrujado, chapa remendada e rebitada, parafusos desencontrados, solda feia,
  corrente, catraca, polia, engrenagem de guincho ou de cabrestante, cano velho, lata, arame, corda alcatroada e
  pano sujo. Tem de parecer feito na marra por um baleeiro numa oficina imunda, e **pesado**.
- Ferrugem da paleta: `RUST '#a85739'`, `RUST_D '#793e28'` e `RUST_O '#b34800'`, já usados em
  `blender/weapons/arpao_mag.py`. Junte os ferros e aços de `weapons_v2.py` (`IRON`, `STEEL`, `DARK`) e madeira
  velha (`DRIFT*`, `DWALNUT`). O latão do arpão pode ficar, mas o kit é ferro velho.
- Continua low poly facetado e legível, no estilo do jogo: "gambiarra" quer dizer forma e montagem tortas, **não**
  textura suja nem ruído de geometria miúda.

## Encaixe com a munição extra (o carregador de mola)
O arpão pode ter o **carregador de mola** (melhoria da Oficina): a caixa de ripas sob a metade da frente do cano, a
culatra aberta e o ferrolho (`blender/weapons/arpao_mag.py`, peças `weapon_arpao_mag_*`; a caixa vai de y ≈ 0,35 a
0,76, com a gaiola das pontas na frente da boca). Na rodada 1 o kit ficou só pendurado do lado dela, e ficou ruim.
O usuário quer integrar de verdade:
- "Pode ser algo que você tira, não tá usando mesmo." **Ao montar a gatling, o carregador sai**: a caixa é
  destravada e removida, e o kit ocupa o lugar dela. **Ao desmontar, a caixa volta.**
- **Duas versões da montagem e da desmontagem:** arpão **com** carregador (primeiro tira a caixa) e arpão **sem**
  carregador (vai direto). O kit montado tem de ficar igual nos dois casos.
- "**Coloca a roda na ponta?**" É a sugestão dele para o tambor (o conjunto que gira) ficar na ponta do cano. Use como
  ponto de partida. Você decide, mas explique por quê se mudar.
- O **feixe** (arpõezinhos enferrujados amarrados em paralelo com corda) tem de se encaixar no tambor de um jeito
  que faça sentido mecânico.

## Continua igual
- A manivela gira o tambor, e o tambor dispara. A mão direita fica no punho e no gatilho, a **esquerda gira a
  manivela**. No jogo, segurar o botão direito gira o tambor sem atirar (pré-giro, como minigun), então a manivela e
  o tambor precisam ler bem girando rápido.
- **A mira continua livre:** a linha da câmera do anel de trás até a conta da frente. Com o tambor na ponta, ele fica
  além da conta. Confira se nada sobe na linha, nem com o tambor girando.
- **Orçamento:** ~1.500 triângulos no kit e ~400 no feixe. Peças móveis ficam como objetos separados com nomes claros
  (manivela, tambor, trava, feixe, caixa do carregador saindo e qualquer prop da montagem).
- **Só arquivos novos:** `blender/weapons/gatling_conceitos2.py` (pode importar ou copiar de
  `gatling_conceitos.py`) e `build/previews/gatling2/`. Não edite mais nada. Não exporte `.htfm`. Sem git.
- Blender 5.1 no PATH. Se o Workbench travar, use o Cycles, como na rodada 1.

## Entregas, por ideia (A, B e C, bem diferentes entre si)
As mesmas da rodada 1:
- perfil, primeira pessoa, mira, feixe e tira de tiro;
- **duas** tiras de montagem: `conceito_<x>_montagem_com_carregador.png` e `conceito_<x>_montagem_sem.png`;
- GIF é bônus;
- no fim, `comparacao.png` com as três ideias.

**Olhe as imagens e itere.** Se alguma coisa ficar fofa, refaça.
