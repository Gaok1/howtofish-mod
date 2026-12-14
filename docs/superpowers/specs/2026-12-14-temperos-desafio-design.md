# Temperos como desafio — design

Versão alvo: 1.2.3 (junto com a correção de economia). Ainda não implementado.

## Por quê

O dono do mod: hoje o tempero é "pagar para deixar mais caro", e isso tem retorno financeiro fácil demais (Pimenta
média ×2,6 por $3.000 lucra em qualquer peixe acima de ~$1.900; o Sal lucra em todo peixe do mod). Ele quer que o
tempero seja **um desafio**: "é igual cozinhar — cozinhar não dá um buff no preço do peixe? Quero tipo isso, só com
tempero e com um desafio maior". Cada ilha com **uma quest diferente**, e o tempero tem que ser **um recurso não tão
fácil de conseguir**. A recompensa continua sendo **vender mais caro**, e vale **tanto para peixe comum quanto para
troféu** (minichefe, carne de chefe).

Referência do jogo (medida nos assets): o cozimento vai de 0 a 2 (`Item._cookness`); a curva de valor
(`GameInfo._cooknessWorthCurve`) dá ×1,0 cru, **×1,5 no ponto (1,0)** e ×0,1 queimado (2,0). A grelha
(`GrillBox`) soma `_cookPerTick` = **0,0025 por FixedUpdate**, e o passo de física do jogo é de **100 Hz**
(medido nos assets: `globalgamemanagers` Fixed Timestep = 0,01 s; FishNet `_physicsMode` = Unity): **0,25 por
segundo, ponto em ~4 s, queimado em ~8 s**. Não custa dinheiro: o custo é atenção.

## Objetivos
- Conseguir o ingrediente exige ir a um lugar perigoso/difícil da ilha, com uma ferramenta, e cada ilha pede um
  desafio diferente.
- Aplicar o tempero é uma habilidade na grelha, com janela e risco, como acertar o ponto do cozimento.
- Ninguém fica no escuro: o NPC da Temperaria de cada ilha explica onde nasce, que ferramenta levar e a janela.
- O ganho compensa no troféu; no peixe comum é um extra modesto.

## Não-objetivos
- Comprar tempero com dinheiro (sai).
- Multiplicador sorteado da Pimenta (sai).
- Mexer no cozimento do jogo quando não há tempero.

## Anti-objetivos (seria fracasso mesmo funcionando)
- Virar máquina de dinheiro de novo (dá para temperar tudo sem esforço).
- Quest secreta: o jogador não descobre sozinho o que fazer.
- Depender de matar chefe para ter tempero.

## Abordagens consideradas
- **A. Ingrediente difícil + temperar na grelha — ESCOLHIDA.** Uma coleta diferente por ilha e uma mecânica única
  de grelha, fácil de aprender. Cobre "recurso difícil" e "igual cozinhar".
- B. O processo é o desafio, sem coleta (ritual no lugar certo, ex.: curar no varal com gaivotas roubando). Mais
  simples, mas "recurso difícil" vira só "lugar arriscado".
- C. Ingrediente da quest aplicado no balcão como hoje. Descartada: perde o "cozinhar".

## Desenho

### Ingredientes e coletas (uma por ilha)

| Ilha | Ingrediente | Onde / desafio | Ferramenta | Volta a aparecer |
|---|---|---|---|---|
| Recife Coral | Cristal de Sal de Coral | 3 cabeças de coral brilhante no fundo do recife, a ~6–8 m. Mergulhar (fôlego normal aperta; o Tridente deixa respirar) e quebrar o cristal com ~6 golpes corpo a corpo. Ao quebrar, 2 moreias-guardiãs saem do coral e atacam. | qualquer arma corpo a corpo (soco serve) | cada cabeça, ~10 min |
| Geleira do Norte | Cristal Glacial | O **pinguim domesticado fareja**: com o dono por perto (≤ 15 m) e em terra, a cada ~5 min ele anda até um ponto da geleira (até ~30 m) e cisca; ali aparece um monte de neve brilhando. ~6 golpes de **Picareta de Gelo** e sai o cristal. Sem picareta: "o gelo é duro demais". O monte some em ~2 min se ninguém cavar. | Picareta de Gelo (nova, vendida na loja da Geleira) + pinguim domesticado | por pinguim, ~5 min |
| Cemitério de Navios | Pimenta Amaldiçoada | Uma pimenteira brota no **topo do mastro** de um naufrágio, **só durante a névoa verde**, com 3 pimentas. Só se alcança com a **corda do Arpão** (o mastro tem que servir de âncora). Arrancar cada pimenta (E) faz 2 piranhas-guardiãs pularem da água no jogador. | Arpão | a cada névoa |

- Cada coleta rende **3 doses**: um Cristal de Sal = 3 doses; um Cristal Glacial = 3 doses; a pimenteira inteira
  (3 pimentas) = 3 doses, **1 por pimenta** (*decisão minha, item 5*: o tempero mais forte é o mais escasso).
  Foi apresentado ao dono como "um ingrediente rende 3 usos"; a forma de guardar fica com o builder.
- *Decisão minha (item 3):* moreias e piranhas que a coleta solta são **guardiãs**: variantes que atacam como as
  originais mas **não deixam corpo vendável** (somem ao morrer) e não contam para a quest do cozinheiro nem para o
  restaurante. Sem isso a coleta vira fazenda de dinheiro (anti-objetivo): 6 moreias de $2.400 a cada 10 min.
- O ingrediente é um item do mod (pode ir para o inventário). Só a coleta sai do mundo; o ingrediente não se compra.
- A Picareta de Gelo é ferramenta, não arma: dano mínimo em criatura e sem afiação. Preço baixo (~$2.000, *minha
  sugestão*).

### Temperar na grelha (igual em todas as ilhas)

Com um peixe (ou carne/minichefe) cozinhando numa grelha, o jogador segura uma dose e a usa olhando para o peixe.
Cada tempero tem uma **janela de entrada** e uma **janela de saída** no cozimento (0–2, ponto = 1,0):

| Tempero | Entra com o cozimento em | Efeito na grelha | Tirar com o cozimento em | Bônus no acerto |
|---|---|---|---|---|
| Sal de Coral | 0,0–0,3 (cru, ~1,2 s) | cozimento ×0,5 | 0,9–1,2 (~2,4 s) | ×1,5 |
| Cristal Glacial | 0,4–0,7 (~1,2 s) | cozimento ×0,25 (o "congelado") | 0,85–1,35 (~8 s, janela larga) | ×1,8 |
| Pimenta Amaldiçoada | 0,8–1,0 (~0,8 s) | cozimento ×0,5 + estouros de chama: a cada 0,6–1,2 s, +0,05 a +0,15 de uma vez | 0,95–1,15 (~1,6 s menos os estouros) | ×2,5 |

- *Decisão minha (revisor, item 1):* temperar desacelera só aquele peixe naquela grelha, para a janela de saída
  caber em tempo humano; peixe sem tempero cozinha como no jogo. A entrada roda na velocidade normal.
- *Decisão minha (item 4):* a Pimenta só vale se o peixe passar por **pelo menos 1 estouro** depois de temperado
  (senão daria para aplicar em 0,96 e tirar na hora, sem risco).
- *Decisão minha (item 2), como o jogador lê o ponto:* segurando uma dose e olhando para um peixe na grelha,
  aparece uma barra pequena perto da mira, no estilo da UI do jogo, com o cozimento e as janelas de entrada e de
  saída marcadas. No mundo, um chiado e um brilho quando o peixe entra na janela de saída. O NPC fala em termos da
  barra ("tira quando ficar verde").

- O bônus multiplica o valor de venda, **em cima** do ×1,5 do cozimento (aplicado pelo mesmo caminho de hoje,
  `Item.AddBetMultiplier`, quando o peixe sai da grelha dentro da janela).
- Entrou fora da janela, ou tirou fora da janela de saída: o tempero não pega e a dose é perdida (o peixe continua
  com o cozimento que tiver; passou de 1,2/1,35/1,15 ele já está a caminho de queimar).
- Um tempero por peixe (como hoje; `SeasonedCatch` já persiste no save).
- Os bônus dos compradores (+50% da espécie em destaque, dobro da encomenda) **não** multiplicam o tempero — já
  feito na correção de economia (`VillageMarket.NaturalWorth`).
- Ordem de grandeza (cozido no ponto): peixe comum do Recife $2.000 → +$1.500 com Sal; Tubarão-Fantasma $24.000
  com Pimenta → ~$90.000.

### NPC "mestre do tempero"

O balcão da Temperaria de cada ilha (menu de banca, E) deixa de vender e passa a ensinar:
- Sem ingrediente na mão: onde nasce, ferramenta necessária e a janela na grelha da ilha. Falas que variam.
- Com o ingrediente na mão: a dica da grelha ("joga o sal com o peixe ainda cru!").
- O pinguim farejar precisa ser dito pelo NPC da Geleira; o mastro só na névoa, pelo do Cemitério.

### Restrições
- Co-op: tudo que muda valor, cria item ou monstro roda no anfitrião; todos os jogadores com a mesma versão.
  O mod já usa broadcasts próprios do FishNet (`Progress.Network`, `PersonalWallet.Network`); dá para usar o mesmo.
- IDs novos de item no fim do registro de rede (ordem idêntica em todos os PCs). A besta (em produção) vai usar 236.
- Itens do mod no inventário somem ao desinstalar o mod (já avisado no README).
- Visual no estilo do mod (Blender low poly, paleta). Sons pelo pipeline `tools/sons.py` + `tools/escolher_sons.py`.

### O que fica com o builder
Posição exata das cabeças de coral, do monte e do mastro; número de golpes e tempos de reaparecer (valores acima
são ponto de partida); como a névoa verde vira evento periódico (hoje ela está ligada ao Megalodon — se não der
para separar, um ciclo próprio de ~8 min com 2 min de névoa); como guardar as 3 doses; o botão exato de usar a dose;
textos finais dos NPCs; modelos e sons.

### A testar no jogo (riscos)
- Se dá para bater corpo a corpo debaixo d'água (se não, quebrar o cristal com tiro de Arpão de perto).
- As janelas acima em tempo real (0,25/s medido nos assets): conferir na mão se a Pimenta não ficou só reflexo.
- Âncora do Arpão no mastro (a corda hoje só prende em chão/pedra/barco/chefe).
