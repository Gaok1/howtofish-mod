# Arquipélago Perdido — mod para How to Fish

Três ilhas novas (Recife Coral, Geleira e Cemitério de Navios), com peixes, iscas e lojas. Também traz 5 armas
novas com poderes e 3 chefes com lutas próprias.

## Mundo aberto (1.3.0)

Todas as ilhas liberadas ficam no mapa ao mesmo tempo: as 5 do jogo e as 3 do mod. Chegar numa ilha não faz mais as
outras sumirem.

- **Cada um vai para onde quiser**, de barco ou a nado, sem esperar o grupo. O aviso de que o grupo precisa estar junto saiu.
- Uma ilha recém-liberada (missão do jogo ou chefe do mod) entra no mapa na hora, sem tela de carregamento.
- **Morreu?** Você volta no cais da ilha mais perto de onde caiu.
- A partida abre na última ilha em que alguém chegou.
- Lojas, roleta, caça-níquel, Jackpot, mesa de 21, mercado e museu funcionam em todas as ilhas ao mesmo tempo.
- **Chefes:** um por vez no mundo todo, como no jogo. A luta só conta quem está a até 300 m: quem está em outra ilha não
  vira alvo, e se todo mundo que está perto morrer, o chefe vai embora.
- **Névoa do mar:** a névoa do jogo apaga o mar a uns 200 m, e as ilhas ficam a mais de 800 m umas das outras, então de
  uma ilha não se vê a outra. O ajuste fica em `AlcanceDaNevoa`, na seção `[Jogo]` da config. Mais alto mostra as ilhas
  como silhuetas de mais longe, mas pesa mais.
- A mini ilha aleatória continua aparecendo quando o grupo navega junto, longe das ilhas.
- O barco continua um só, como no jogo.

## Novidades da 1.2.4

- **Tempero novo, como desafio.** A Temperaria não vende mais tempero, e a Pimenta não sorteia mais o multiplicador. Cada
  ilha tem a sua coleta: o coral brilhante no fundo do Recife, o monte de neve que o pinguim domesticado fareja na Geleira
  e a pimenteira no topo do mastro do Cemitério, que só brota na névoa verde (a cada 8 min, por 2 min). A dose vai em
  qualquer peixe abatido que estiver na sua frente, sem precisar de grelha. Veja **Temperos**.
- **Picareta de Gelo** ($2.000, só na armaria da Geleira): a ferramenta que cava o monte de neve.
- **Radar Náutico:** texto da carta aparece no Linux/Proton.
- Peixes temperados em saves antigos continuam com o bônus que já tinham. O temperado com Cristal Glacial na 1.2.3 não
  cozinha mais devagar: fica só com o bônus.

## Instalar (cada jogador)

1. Feche o jogo.
2. Extraia o zip **dentro da pasta do jogo**: a pasta onde fica o `How to Fish.exe`.
   (Steam → botão direito em How to Fish → Gerenciar → Procurar arquivos locais.)
3. Abra o jogo pela Steam.

O zip já traz o BepInEx e o **Radar Náutico** (tecla M; veja `LEIA-ME-Radar.md`). Para jogar online, **todos os jogadores
precisam do mod**, na mesma versão. Extraia direto na pasta do jogo, sem criar uma subpasta nova (o `LEIA-ME-INSTALAR.txt`
do zip explica como conferir).

## Carta náutica (tecla M)

O zip traz o complemento **Radar Náutico** (`LEIA-ME-Radar.md`): **M** abre a carta das ilhas em tela cheia.

- **Precisa de um radar.** A carta abre com o item **Radar** na mão ou na barra do inventário, guardado na **mochila**
  que você carrega, a bordo do **barco** com o radar comprado (pilotando ou não) ou dentro do **avião** do Hélio. Sem
  nenhum deles, M só avisa no chat (e não dá dinheiro, nem no modo de desenvolvedor). Com o radar só na mochila, quem
  não é o anfitrião espera um instante na primeira vez: o jogo pergunta ao anfitrião o que tem dentro.
- **Avião e barco:** aparecem na carta e no radar pequeno (o item Radar e o do leme) com ícone próprio, girando com o
  rumo, onde estiverem. No radar pequeno ficam sempre acesos; longe demais, vão para a borda. Dentro do avião, a seta
  "você" da carta vira o avião.
- **Outros jogadores** aparecem com o nome (no mundo aberto cada um pode estar numa ilha).
- **Relevo novo** das ilhas do mod, medido de novo pelos colisores: a Geleira com a oficina do Hélio e a pista de gelo
  (ampliando, os dois ganham nome), o Recife e o Cemitério como estão hoje.
- **Destino:** botão direito na carta marca o destino. Pilotando o barco ou o avião, a seta amarela na borda do radar
  pequeno aponta para ele.

## Bolsos e transferências

Cada jogador tem seu saldo de dólares e euros, salvo junto com a partida. Vendas entram no bolso de quem entregou o item e compras saem do bolso de quem comprou. Ao abrir um save antigo pela primeira vez, o saldo que era compartilhado vai para o anfitrião.

- Digite `/bolso` no chat para ver seu saldo e o ID dos amigos conectados.
- Digite `/pagar 2 500` para enviar $500 ao jogador #2, ou `/pagar 2 50 eur` para enviar €50.

## Árvore de habilidades (1.2.50)

Aperte **F8** para abrir. Cada jogador tem a sua, salva junto com a partida.

- **XP:** vender peixe dá XP igual à raiz quadrada de (valor natural ÷ 10). O valor natural é o preço do peixe cru com o peso dele.
- **Nível:** cada nível dá 1 ponto, até 15. O primeiro pede 75 XP e cada um seguinte pede 25 a mais.
- **Dinheiro a mais:** conta só sobre o valor natural. Cozimento, tempero e aposta não aumentam o bônus.

| Habilidade | Níveis | Efeito | Libera com |
|---|---|---|---|
| Boa Lábia | 5 | +4% por nível em toda venda de peixe | 0 pontos |
| Freguesia Fiel | 3 | +5% por nível em encomendas e peixes em destaque | 3 pontos gastos |
| Grande Negócio | 1 | 10% de chance de ganhar de novo o valor natural | 8 pontos gastos |

Os números ficam em `src/ArquipelagoPerdido/Content/SkillRules.cs`.

## Mesa de 21 (1.2.90)

Ao lado da roleta, no cassino das três ilhas do mod. Um pirata crupiê dá as cartas, e você aposta o dinheiro do seu bolso.
Olhe para a mesa e aperte **E** para sentar: a câmera vai para cima da mesa e o jogo é feito nas cartas e fichas.

| O que fazer | Mouse | Teclado | Controle |
|---|---|---|---|
| Apostar | clicar nas pilhas de fichas na sua frente | 1 a 5 ($100 a $10.000) | direcional + A |
| Tirar a última ficha | clicar na aposta ou botão direito | Backspace | B |
| Dar as cartas / de novo | clicar no sapato (caixa do baralho) | Espaço | A no sapato |
| Pedir carta | clicar no sapato | H | X |
| Parar | clicar nas suas cartas | S | Y |
| Dobrar | clicar no anel x2 | D | RB |
| Levantar | — | Esc ou E | Select |

Passar o mouse numa peça contorna ela e mostra o que ela faz. Os totais das mãos aparecem ao lado das cartas.

- **Aposta:** de $100 a $50.000 por mão.
- **Suas jogadas:** pedir, parar ou dobrar (dobra a aposta, recebe uma carta só, que cai deitada de lado, e para). Não tem
  dividir par nem seguro.
- **O pirata** embaralha, tira as cartas do sapato e desliza até você, compra até 17 e para em qualquer 17. A segunda carta
  dele fica virada até você parar. No fim ele paga ou puxa as fichas e recolhe as cartas.
- **Pagamento:** vitória paga o valor apostado, vinte-e-um nas duas primeiras cartas paga 3 para 2, e empate devolve a aposta.
- **Com amigos:** a mesa tem 3 lugares, e cada um joga a própria mão contra o pirata, que dá as cartas na fileira de cada
  lugar. Quem está perto vê as cartas e as fichas de todo mundo na mesa. Ganhos de $10.000 ou mais aparecem no chat.
- **Saiu no meio:** a mão (e o lugar) espera você voltar à mesa. Se a sua conexão cair por mais de 30 s, ela é encerrada
  como "parar". Se o mundo for fechado, a aposta em aberto volta para o seu bolso.

## Kar 98 da Coruja (1.2.80)

Entra no lugar da Besta Baleeira, que saiu do jogo. **Quem já tinha a besta recebe a Kar 98 no lugar dela**, com o mesmo
nível de munição, esteja ela na mão, no chão ou na mochila.

- **Luneta de fábrica** (botão direito). Pente de 5 balas, 1 s entre os tiros. A armaria vende só a melhoria de munição.
- **Dano por tiro:** 406 ao comprar, 1.015 no último nível do jogo e, nos níveis extras das ilhas, 1.218, 1.462, 1.754
  e 2.105. No mesmo nível, dá 13% a mais que o Arpão.
- **Lentidão:** a Coruja voa 35% mais devagar por 3 s, inclusive no rasante e no bote de garras. Peixes e criaturas ficam
  lentos por 4 s. Acertar de novo renova o tempo, sem somar. Cristais de gelo em volta do alvo mostram o efeito.

## Mochila (1.2.70)

É um item de verdade: ocupa um espaço do inventário, dá para largar e pegar, e guarda peixe abatido, tempero, arma e outros itens. É vendida numa banca perto do mercadinho, nas três vilas do mod.

| Tamanho | Espaços | Preço |
|---|---|---|
| Pequena | 6 | $15.000 |
| Média | 12 | + $35.000 |
| Grande | 18 | + $80.000 |

- **Abrir:** clique com ela na mão, ou aperte **F9** com ela no bolso. Para aumentar, leve a sua até a banca.
- **Morreu:** a mochila cai junto com os outros itens, com tudo dentro. Quem pegar pode abrir.
- **Na água** ela boia até alguém pegar.
- **Sumiu?** Se ela for destruída ou ficar para trás (lava, roleta, troca de ilha), reaparece com tudo dentro perto de quem segurou por último, uns 10 segundos depois.
- O item volta como entrou: peso, cozimento, tempero, skin, mira, pente e melhorias. A arma volta carregada.
- Não entram: bicho vivo, explosivo, o corpo de outro jogador e outra mochila.
- Com ela no bolso, os outros jogadores a veem nas suas costas.

Espaços e preços ficam em `src/ArquipelagoPerdido/Content/BackpackData.cs`. Os modelos saem de `blender/props/mochila.py`.

## Lojas das vilas (1.1.0)

Aproxime-se do balcão e aperte **E** para abrir o menu da banca.

| Ilha | Ingrediente do restaurante | Velocidade |
|---|---|---|
| Recife Coral | Peixe-leão | +15% |
| Geleira | Peixe-gelo | +20% |
| Cemitério de Navios | Piranha-Esqueleto | +25% |

- **Temperaria** — O mestre do tempero dá as dicas de onde achar o ingrediente da ilha (veja **Temperos**). Mostre um peixe abatido e ele diz se já tem tempero.
- **Restaurante** — Consome o peixe indicado na mão, recupera 40 de saciedade e aumenta a velocidade por dois minutos. Uma nova refeição substitui o efeito da anterior.
- **Peixaria** — Mostra a encomenda da vez. Entregue a espécie pedida ao comprador local para receber o dobro do valor.
- **Mercado clandestino** — Compra e equipa a isca anunciada com 25% de desconto. A oferta e a encomenda da peixaria mudam a cada cinco minutos.
- **Museu de troféus** — A coleção da ilha. Cada espécie entra na vitrine na primeira vez que alguém vende uma neste mundo, e o chefe entra depois de derrotado. O menu mostra quantas espécies você já tem e os três maiores recordes de peso.

## Temperos (1.2.4)

Tempero **não se compra mais**. Cada ilha tem um ingrediente que nasce num lugar difícil e pede uma ferramenta. Depois
é só usar a dose no peixe, onde ele estiver. O ingrediente vai para o inventário, e cada item é uma dose. O mestre da **Temperaria** de cada ilha explica tudo no balcão e na conversa.

### Onde nasce cada ingrediente

- **Sal de Coral (Recife Coral).** Três corais brilhantes no fundo, na beira do recife, onde o chão cai para o mar aberto
  (uns 3,6 m de fundo). Seis golpes corpo a corpo quebram o cristal (soco serve; tiro de arpão a até 3 m também conta).
  Saem 3 cristais, que sobem boiando, e 2 moreias guardiãs das tocas. Cada coral volta em 10 min.
- **Cristal Glacial (Geleira).** Precisa de um pinguim domesticado (veja **Pinguins da Geleira**) e da **Picareta de
  Gelo** ($2.000, só na armaria da Geleira). Com o pinguim solto no chão, você a até 15 m dele e em terra, a cada 5 min ele
  fareja, anda até um ponto a até 30 m e cisca. Ali nasce um monte de neve brilhante. Seis golpes de picareta e saem 3
  cristais; sem ela, "o gelo é duro demais". O monte some em 2 min se ninguém cavar. Se você ficar a mais de 15 m do
  pinguim e do ponto, ele desiste do faro.
- **Pimenta Amaldiçoada (Cemitério de Navios).** A cada 8 min a névoa do Cemitério fica verde por 2 min. Só nessa hora
  brota uma pimenteira no topo do mastro mais alto, com 3 pimentas. Suba pela corda do **Arpão** (acerte o mastro e
  segure o botão direito). Arranque cada pimenta com **E**: cada uma é 1 dose e faz 2 piranhas guardiãs pularem da água
  em você. A pimenteira volta cheia na névoa seguinte. O menu da Temperaria do Cemitério mostra quanto falta para a névoa.

As moreias e piranhas guardiãs não deixam corpo para vender ou entregar: morta, a guardiã some (e o corpo não entra no
inventário), e viva ela vai embora sozinha em 3 min.

O save do mundo guarda as coletas: o coral quebrado continua quebrado (e volta no tempo que faltava) e a pimenteira
colhida continua colhida até a primeira névoa verde depois de abrir o mundo.

### Temperar

Segure a dose, olhe para um peixe abatido a até 3 m e aperte o botão esquerdo. Vale com o peixe em qualquer lugar: no
chão, na grelha, boiando na água, cru ou assado (vale também para minichefe e carne de chefe). A dose some, o peixe chia e
brilha, e o valor de venda ganha o bônus na hora. O peixe fica marcado, à vista de todos: grãos cor-de-rosa no Sal, lascas de
gelo e geada no Cristal Glacial, flocos vermelhos e verdes soltando faísca na Pimenta.

| Tempero | Bônus no valor de venda |
|---|---|
| Sal de Coral | ×1,5 |
| Cristal Glacial | ×1,8 |
| Pimenta Amaldiçoada | ×2,5 |

O bônus vem **em cima** do cozimento: o ×1,5 do peixe no ponto continua valendo, antes ou depois do tempero. Exemplo no
ponto: um peixe de $2.000 vai a $3.000 só cozido e a $4.500 com Sal; um Tubarão-Fantasma de $24.000 vai a $90.000 com
Pimenta.

- Sem peixe abatido na mira, com o peixe vivo, longe ou já temperado, a dose é recusada e **não** se gasta.
- Um tempero por peixe. O tempero fica salvo no peixe.
- Os bônus dos compradores (+50% da espécie em destaque e o dobro da encomenda) contam sobre o valor sem tempero.

## Começar rápido: save "Arquipelago - Pronto v4"

Na lista de partidas aparece **Arquipelago - Pronto v4**. Quem hospeda abre esse save.

- Você começa na Ilha do Vulcão, com todas as ilhas do jogo liberadas, $250.000 e €20.000.
- O barco já vem com o melhor motor (o pirata do mod), o radar e a churrasqueira.
- O kit traz bolsos extras, a isca-osso no máximo e armas com os upgrades no máximo.
- **No chão, perto de você**, ficam as armas da loja do Vulcão (com upgrades no máximo), uma vara de reserva e 3 peixes-gelo (a comida que chama a coruja). As armas do mod se compram nas lojas das ilhas novas.
- As ilhas novas aparecem no **radar do barco**, cada uma com a sua cor. É só pegar o barco e seguir.

## Pinguins da Geleira (1.1.5)

Na praia da Geleira, no lugar dos mariscos, andam dois bandos de pinguins (5 em cada).

- **Domesticar (1.1.7):** segure um peixe abatido da Geleira (qualquer espécie da ilha, inclusive o Narval Bravo; a Coruja não), olhe de perto para um pinguim e aperte **F7** para oferecer. Cada tentativa consome o peixe. Quanto maior o valor dele, maior a chance: em média, cerca de **10–15 peixes**, sem garantia de aceitar no 15º.
- Quando ele aceitar, escreva o nome no menu e confirme. Ele segue quem o domesticou e mostra o nome sobre a cabeça. **F7** permite mudar o nome depois. Nome e dono ficam salvos, inclusive se outra pessoa guardar o pinguim no inventário.
- Domesticar **não impede ninguém de pegar, guardar, vender ou comer** o pinguim. Enquanto está na mão ou no inventário ele para de seguir; solto no chão, volta a acompanhar o dono.
- **Pegar e comer:** pegue um pinguim como pegava o marisco e coma com o botão esquerdo (enche mais a barriga).
- **Vender:** desde a 1.2.3 o pinguim **não vale nada** no comerciante (o bando nasce sozinho na praia).
- **Cuidado com o bando:** se um pinguim **vir você comendo** outro, o bando inteiro corre para a água, nada para longe
  e só volta para a praia depois de uns 45–75 s. Coma escondido (atrás de pedra ou casa) ou longe deles.
- Pinguim solto da mão rola, levanta e sai correndo um pouco antes de voltar para o bando.
- Pinguins comidos ou levados embora voltam a aparecer na praia aos poucos (um bando por vez, a cada ~45 s).
- **Faro (1.2.4):** o pinguim domesticado acha o Cristal Glacial do tempero (veja **Temperos**).

Os NPCs das ilhas novas também ganharam animação: respiram, olham para quem chega, piscam, gesticulam ao falar e dão
um pulinho quando recebem peixe.

## Lore da Geleira

A Geleira do Norte é o último pedaço de terra antes de o mar congelar de vez. Ali sopra o **Cortante**, o vento do norte
que congela em segundos tudo o que tenta voar: lona endurece, corda vira vidro, asa de pano racha. Só a
**Coruja-das-Neves** voa dentro da nevasca. As penas dela são **penas de geada**: nas barbas crescem cristais de gelo
finos, alinhados como escamas de peixe, que se fecham com o frio. A pena é leve como neve, não encharca, não congela
(o gelo novo escorrega dos cristais) e não rasga.

**Hélio Asa-Torta** era mecânico de barco. O barco dele ficou preso no gelo (o mastro congelado da ilha é o que sobrou).
Em vez de esperar o degelo, ele serrou o casco, montou um cockpit, amarrou o motor de popa num cavalete e fez asas. A
lona congelou no primeiro voo e ele caiu no lago, duas vezes. Agora ele sabe que só asa forrada com pena da Coruja
aguenta o Cortante, mas não tem coragem de enfrentar a bicha.

## Avião do Hélio

Na praia leste da Geleira fica a oficina do Hélio, com o avião sem as asas forradas.

- **Missão:** derrote a Coruja. Ela solta **6 penas de geada**, que brilham e tilintam no chão e boiam na água. Largue
  as 6 aos pés do Hélio (como os peixes das outras missões). A contagem fica salva no save. Na sexta ele entrega as
  **chaves** e o avião aparece na água, na ponta da rampa. Depois disso a Coruja solta só 1 pena, de troféu.
- **Embarcar (até 4):** olhe para o cockpit e aperte **E** (mãos vazias). O primeiro vira piloto e os outros três vão
  de passageiro, todos em pé no cockpit aberto. Sentado não dá para tirar item do inventário nem dar soco. **F** sai, só
  com o avião parado na água ou no chão. Cheio ele fica mais pesado: corre mais para decolar e estola mais cedo.
- **Subir no avião:** dá para pisar no casco, nas asas, nas boias e nos esquis (e pular deles para subir da água). Quem
  está em pé vai junto com o avião parado ou taxiando devagar; se ele acelerar (ou voar), escorrega debaixo dos pés.
- **Comandos (meio realistas, de propósito):** **W/S** nariz (W empurra para baixo, S puxa), **A/D** inclina,
  **Q/E** leme, **Shift/Ctrl** acelerador (segure para mover a alavanca), **X** flaps (0, meio, todo), **Espaço** freio
  (garras de gelo nos esquis, âncora de lona na água), **R** alcance do radar, **C** câmera de dentro/de fora. O mouse
  olha em volta no cockpit. As mãos do piloto ficam no manche e no acelerador e andam com eles (a direita vai na
  alavanca quando mexe nos flaps), os pés nos pedais. Na câmera de fora dá para ver o próprio corpo no cockpit.
- **Radar no painel:** a telinha redonda no meio do painel funciona como o radar do barco: o avião no centro com o
  nariz para cima, o norte marcado na borda, as ilhas do jogo e as do mod (cada uma com a cor dela), a pista de gelo da
  Geleira, o barco e os outros jogadores. Ilha fora do alcance fica na borda, apontando a direção. **R** troca o
  alcance (600 m, 1,5 km, 4 km).
- **Como voa:** o motor engasga um pouco antes de pegar. Na água ele sobe na "rampa" do casco e decola com meio flap
  perto de **95 km/h**, puxando de leve. Chega a ~**190 km/h** (o barco do jogo anda bem menos). Com motor cortado e
  nariz alto ele **estola** perto de 65 km/h: o sino do painel toca antes, o avião treme e uma asa cai. Saia com nariz
  para baixo e motor.
- **Pouso:** na água, com flap todo, devagar e o nariz um pouco para cima. Em terra ele pousa nos **esquis** e
  escorrega bastante (use o freio).
- **Casco resistente:** é uma baleeira, feita para a água. Pouso duro, quique, entrar torto ou rápido na água, raspar a
  ponta da asa na neve e encostar devagar numa pedra ou iceberg não quebram: o casco range, dá um tranco e perde
  velocidade, e o painel mostra **CASCO %**. Pancadas fortes tiram mais, e o casco se recupera devagar (uns 36% por
  minuto); só uma sequência de pancadas fortes ou uma muito forte quebra. Quebra de uma vez: cair na água descendo a mais
  de ~40 km/h na vertical, mergulhar de nariz (mais de 25 graus para baixo acima de ~80 km/h), bater na água acima de
  ~140 km/h descendo forte, virar de lado na água, nariz enfiado na neve acima de ~100 km/h ou bater de frente acima de
  ~85 km/h. Na batida quem estava dentro é jogado para fora ali mesmo e leva o tranco (rápido demais, pode morrer), e o
  Hélio leva o avião para a água perto da ilha mais próxima.
- **Largou longe?** Fale com o Hélio que ele vai buscar (o avião volta para a rampa).
- **Co-op:** quem pilota calcula o voo e manda a posição aos outros; o passageiro vai junto. Todos precisam do mod na
  mesma versão.

## Ordem das ilhas e chefes

1. **Recife Coral**: chefe **Jamanta-Trovão**, chamada com a **Isca Trovão**.
2. **Geleira**: libera depois de vencer a Jamanta. Chefe **Coruja-das-Neves**: largue um peixe-gelo no ninho.
3. **Cemitério de Navios**: libera depois de vencer a Coruja. O arco do cais é a mandíbula do **Espectro do Megalodon**. Entregue 5 peixes amaldiçoados ao pescador ou compre a **Carcaça Assombrada** (antiga Carcaça de Baleia). Lance a isca no mar junto ao cais. A Isca Fantasma continua servindo para pescar as espécies locais.

### Pedidos de pesca

Nas três ilhas, fale com o cozinheiro da churrasqueira para trocar peixes locais por iscas de caça. O comprador da ilha paga 50% a mais pelas capturas indicadas.

| Ilha | Entregue ao cozinheiro | Isca recebida | Capturas com bônus |
|---|---|---|---|
| Recife Coral | 2 Moreias-pintadas | Ouriço-Isca | Barracuda-Rei |
| Geleira do Norte | 2 Tubarões-da-Groenlândia | Bola de Krill | Narval Bravo |
| Cemitério de Navios | 2 Peixes-Dobrão | Dobrão Amaldiçoado | Orca-Mirim ou Tubarão-Fantasma |

### Jamanta-Trovão: como lutar

Desde a 1.1.5 ela é menor (uns 7 m) e muito mais rápida. Ela passa raspando, salta por cima do barco e **não marca no
chão** onde vai atacar. Fique de olho nos detalhes:

- **Faíscas miúdas na água**: um raio vai cair ali.
- **Faíscas correndo pelo corpo e asas subindo, tremendo**: vem uma descarga em volta dela, que corre pela água até ~11 m.
- **Estalos na ponta da cauda**: a cauda solta raios para trás. Saia de trás dela ou pule.
- **Salto alto com o nariz virando para você**: ela vai mergulhar ali e explodir.
- Na metade da vida ela fica imortal por uns segundos, solta um anel de raios e passa a atacar mais rápido.

### Coruja-das-Neves: como lutar

A luta dura até **7 minutos** e tem duas metades. A coruja que chega ao ninho é o **filhote**. Quando ele perde metade da
vida, para no ar e chama a mãe, depois foge chorando para o horizonte. A névoa começa a engrossar. Um grito gigante ecoa
pela ilha, mas ninguém vê de onde vem. A **Coruja-mãe**, 8 vezes maior (uns 39 m de asa), vem do horizonte dentro da
névoa. Você ouve as batidas das asas e só vê o vulto delas quando ela já está perto. Ela grita de novo ao chegar, e a
tempestade fecha: a vista cai para uns 3 m até ela morrer. Na troca ninguém toma dano e o relógio da luta fica parado.
Vencer a mãe é o que conta: é ela que solta a carne, entra no museu e libera o Cemitério.

Se um rasante matar alguém, a coruja (filhote ou mãe) leva o corpo até o ninho e o solta lá. Os amigos podem ir ao ninho
reviver o jogador. Se todos morrerem, ela entrega o corpo e vai embora antes de a luta acabar.

**Filhote.** É uma caçadora silenciosa: plana em círculos em cima de você, com a cabeça virada para quem vai pegar, e
**não marca no chão** onde vai atacar. Um ataque a cada ~4 s. O rasante causa 80 de dano, cada estalactite 44 e as garras
60 (antes dos multiplicadores de dificuldade).

- **Ela paira de frente, grita, e o vento levanta neve rente ao chão numa direção**: o rasante vem por essa linha. Saia
  para o lado.
- **Estalactites se formando no céu, brilhando e soltando farelo de neve**: olhe para cima, porque elas caem exatamente
  embaixo de onde estão.
- **Ela estufa o peito e puxa vapor gelado pelo bico**: vem o Grito. Uma onda de geada corre até ~16 m e deixa lento quem
  estiver à vista. Fique atrás de pedra ou parede, ou saia de perto enquanto ela inspira.
- **Grito curto e seco, cabeça virada para alguém**: ela vai mergulhar com as garras em ~1 s. Desvie para o lado na última
  hora.

**Coruja-mãe.** Na tempestade você não vê o corpo dela, só ouve. Quando ela chega perto, dois olhos azuis aparecem na
névoa, sempre te encarando, e aí dá para ver o tamanho dela. Ela não para: voa rápido em volta de você, muda de direção
de repente e ataca a cada ~1,3 s, inclusive quem atira de longe. Os ataques se anunciam pelo som: grito, batida de asa e o
vento do mergulho.

- **Granizo**: a cada ~7 s, uma estalactite se forma em cima de cada jogador e cai onde ele vai estar (40 de dano). Não
  fique parado. Debaixo de um teto ela não pega.
- **Penas soltas**: quem fica a mais de ~40 m dela leva leques de penas de gelo (26 cada). Elas voam retas e assobiam:
  mude de direção.
- **Rasante Colossal**: o vento varre o chão numa linha e ela vem rente, duas ou três vezes em X. O tronco pega uma faixa de
  ~14 m (85 de dano) e as asas varrem até ~17 m de cada lado (25 e um empurrão).
- **Mergulho das Garras**: grito curto e cabeça travada em alguém. Ela vem de onde estiver, crava as garras no chão (80
  no centro, 35 até ~11 m) e fica presa menos de 1 s. É a hora de bater de perto. Ao decolar, as asas empurram quem
  estiver perto.
- **Grito Colossal**: ela inspira mais tempo, e a onda de geada vai até ~48 m. Fere (38) e deixa lento quem estiver à
  vista. Às vezes emenda um rasante.
- **Nevasca de Estalactites**: duas salvas de estalactites grandes em todo mundo, em qualquer distância.
- **Vendaval de Penas**: o sopro das asas e o assobio das penas: três batidas com leques de 5 penas, mirando onde você
  vai estar, com ela indo de um lado para o outro.
- **Kar 98**: o tiro deixa a mãe mais lenta (ela sente só parte, porque é enorme). Lenta, ela demora mais para avisar e
  soltar as penas, e o granizo e as penas soltas vêm mais espaçados.

### Espectro do Megalodon (1.1.8)

A névoa verde toma o Cemitério de Navios antes de você lançar a Carcaça Assombrada. Não há alertas no chão. Siga a dorsal e ouça o que vem debaixo da areia.

- **Emboscada** — Ao ouvir o rosnado, mude de direção. Ele calcula onde você vai estar e emerge de boca aberta.
- **Corte rasante** — Quando o focinho surgir de lado com espuma verde nos dentes, saia da linha da boca. Ele atravessa a praia de uma ponta à outra, inclusive no raso.
- **Caudada** — Ele vira de lado e a cauda brilha antes de varrer um arco. Recue ou passe para o lado da cabeça.
- **Dentes espectrais** — A boca acende e dispara cinco dentes em leque. Afaste-se para abrir espaço entre eles e passe por uma brecha.
- **Bote** — Ele afunda e salta alto. Troque o sentido da corrida depois que ele sair da água. A queda atinge quem estiver a até oito metros.
- **Mordida e rugido** — Em mar aberto, nade de lado quando ele alinhar o focinho para evitar o arrasto. Se ele levantar a cabeça e rugir, prepare-se para as piranhas.

Com metade da vida, a **Fúria** acelera o combate. O leque passa a ter sete dentes. Ele pode repetir o salto ou emendar uma caudada se errar a queda e você estiver por perto.

O gelo só prende o Espectro nos intervalos entre ataques. Aproveite as brechas depois de uma esquiva. No Cemitério, dá pra melhorar a munição e a afiação mais dois níveis além do limite da Geleira.

## Economia e progressão (1.2.1)

As três ilhas só abrem depois do Vulcão, então tudo nelas vale mais que no Vulcão e sobe de ilha em ilha.

| | Recife Coral | Geleira do Norte | Cemitério de Navios |
|---|---|---|---|
| Isca da ilha | Isca de Coral $700 | Isca Congelada $1.400 | Isca Fantasma $2.500 |
| Peixes comuns | Peixe-coral Deformado $1.300, Cirurgião $1.400, Borboleta $1.600, Leão $1.900, Trombeta $2.100, Peixe-pedra-de-coral $2.100, Moreia $2.400, **Estrela-do-mar Giratória** $2.500, Garoupa $2.800 | Bacalhau-do-Ártico $2.400, Gelo $2.600, Barriga-de-Brasa $2.800, Linguado-polar $3.000, Pinguim $3.200, Peixe-lanterna-ártico $3.600, **Peixe-Patinador** $3.800, Peixe-lobo $4.000, Groenlândia $4.200 | Bacalhau-Zumbi $3.600, Pirata $3.800, Peixe-na-Garrafa $4.000, Linguado-Remendado $4.400, Esqueleto $4.500, Peixe-Fantasma $5.000, Enguia-Corrente $5.200, Lanterna-Abissal $5.600, **Baiacu-Mina** $6.000, Dobrão $7.500 |
| Peixe raro | Dragão-marinho-folhado $4.200 | Truta-de-cristal $6.500 | — |
| Média por peixe com a isca da ilha | ~$2.000 | ~$3.400 | ~$5.300 |
| Minichefes e isca | Barracuda $6.000 (Ouriço-Isca $3.000) | Narval $14.000 (Bola de Krill $6.000) | Orca $16.000 e Tubarão-Fantasma $24.000 (Dobrão Amaldiçoado $12.000) |
| Chefe e isca | Jamanta $30.000 (Isca Trovão $8.000) | Coruja $50.000 (peixe-gelo no ninho) | Megalodon $90.000 (Carcaça $20.000) |

Para comparar: no Vulcão a Isca Científica ($500) rende uns $1.500 por peixe e o Fuzil de Assalto custa $20.000. Os valores
acima são a base; o peso do peixe muda o preço de venda.

- **Recife com mais peixes (1.2.1):** Peixe-borboleta, Peixe-trombeta e Garoupa-coral, todos na Isca de Coral. As iscas do
  mod pescam só peixes da própria ilha (sem os peixes baratos do jogo no meio).
- **Peixes novos nas três ilhas (1.2.3):** 4 no Recife, 7 na Geleira e 7 no Cemitério, todos na isca comum da ilha
  (Coral, Congelada e Fantasma), que continua rendendo o mesmo por peixe. Cada ilha tem um peixe que faz algo próprio:
  - **Estrela-do-mar Giratória** (Recife): pula no jogador girando como uma estrela ninja, e o acerto dói mais que o
    dos outros peixes do recife.
  - **Peixe-Patinador** (Geleira): solto em terra ou no gelo, sai deslizando até a água mais próxima. Se chegar, foge.
  - **Baiacu-Mina** (Cemitério): solto do anzol, incha por uns 4 segundos até virar uma mina espetada. Se não morrer
    antes, explode (60 de dano em quem estiver a até 4,5 m) e some. Morto antes, fica o corpo normal.
- **Lojas das ilhas novas (1.2.3):** não vendem mais iscas do jogo, que pescavam peixe de fora da ilha. Fica só o
  Cachorro-quente, da vara de caranguejo.
- **Missões (1.2.3):** os peixes novos também contam nas missões do NPC principal de cada ilha.
- **Armarias:** como no jogo, cada armaria vende as armas das ilhas anteriores: todas as do jogo (faca, soco-inglês,
  pistola, espingarda, submetralhadora, sniper e o Fuzil de Assalto do Vulcão) e as do mod até aquela ilha, numa estante
  na parede em frente às armas do jogo.

## Armas novas

| Arma | Ilha | Preço | Poder |
|---|---|---|---|
| Tridente | Recife | $22.000 | A estocada fura até 4 criaturas em fila e solta raio em cadeia. Botão direito arremessa: ele atravessa o que cruzar, crava com uma descarga de raio e volta (botão direito de novo com a mão vazia, ou sozinho em 8 s). Com ele na mão você respira debaixo d'água e nada rápido |
| Arpão | Recife | $25.000 | Marca o alvo: +30% de dano de todos por 6 s. Logo após acertar o chão, o barco ou um chefe, segure o botão direito para se puxar até lá (até 25 m). Puxa peixes; no mar aberto pode fisgar |
| Kar 98 da Coruja | Geleira | $38.000 | Fuzil de ferrolho com luneta de fábrica e pente de 5. O acerto deixa o alvo lento: 4 s nas criaturas, 3 s nos chefes. Veja **Kar 98 da Coruja** |
| Garrucha Pirata | Cemitério | $50.000 | Tiro pesado |
| Canhão de Mão | Cemitério | $70.000 | Bala explosiva. Não explode a menos de 6 m de quem atirou |
| Picareta de Gelo | Geleira | $2.000 | Ferramenta (1.2.4): só ela cava o monte de neve do Cristal Glacial. Quase não fere criaturas e não tem afiação |

### Mira do arpão (1.2.1)

O arpão tem alça de mira própria: anel atrás e um túnel com uma conta verde na frente. Segure o botão direito, ponha a
conta no meio do anel e em cima do alvo: o arpão vai exatamente para lá. Red dot, luneta e laser da armaria também servem
no arpão. Com o laser, o ponto vermelho mostra onde o tiro bate, mesmo sem mirar.

### Oficina do Arpão (1.2.1)

Na armaria das ilhas do mod há uma bancada de madeira, a **Oficina do Arpão**. Segure o arpão, olhe para a bancada e
aperte **E**. As melhorias ficam no próprio arpão (como os upgrades do jogo) e são salvas com ele.

| Melhoria | Nível 1 | Nível 2 | Nível 3 |
|---|---|---|---|
| Corda reforçada (alcance do puxão) | 30 m, $6.000 | 35 m, $12.000 | 40 m, $20.000 |
| Farpa serrilhada (dano extra no alvo marcado) | +35%, $8.000 | +40%, $15.000 | +45%, $25.000 |
| Carretel rápido (recarga) | 2,1 s, $7.000 | 1,9 s, $14.000 | 1,8 s, $22.000 |

### Gatling de manivela (1.2.5)

Melhoria da Oficina do Arpão: **$35.000**, compra única, salva no próprio arpão. Depois da compra, a gatling fica
guardada no arpão, dobrada embaixo da ponta. Montada, ela transforma o arpão numa gatling de arpõezinhos: as pás de tubos
se abrem na ponta, e a manivela do carretel vira a manivela da gatling. Serve para acertar quem só se mostra por um
instante, como a Jamanta-Trovão entre um mergulho e outro.

- **Montar e tirar:** com o arpão na mão, aperte **Y** (troque em `TeclaGatling` no `.cfg` do mod; teclas do jogo e de
  cheat como G, H e T são recusadas). A transformação leva ~1,2 s, e nesse tempo não dá para atirar. Se o arpão tiver o
  Carregador de mola, a caixa desce para um gancho na montagem e volta quando você recolhe a gatling.
- **Girar e atirar:** segure o botão direito para girar o tambor sem atirar (você não corre enquanto mira). Com o tambor
  embalado, o botão esquerdo sai a **8 tiros/s**. Sem girar antes, começa a 3 tiros/s e acelera em meio segundo.
- **Dano:** cada arpãozinho vale ~16% de um tiro do arpão; atirando sem parar, dá ~3 vezes o dano do arpão normal. A
  gatling **não marca** o alvo, **não puxa** nem prende a corda e **não pesca**.
- **Munição:** o **Caixote de arpões** ($5.000, na mesma bancada) traz uma esteira de **60 arpõezinhos**. Largue o
  caixote no chão, chegue perto com a gatling montada e aperte **R**: a ponta da esteira engata no arpão. Conforme você
  anda, a esteira sai do caixote e depois vem arrastando atrás de você; cada tiro come um elo, então o tamanho do rabo é
  a munição que sobrou. Dá para emendar um segundo caixote (até 120).
- A esteira é do arpão: tirar a gatling enrola a esteira no carretel (volta quando monta de novo), e se você morrer o
  arpão cai com a esteira presa. Ao salvar o mundo, o que sobra nas esteiras vira **arpão solto**: depois, R com a
  gatling montada e sem caixote por perto usa esses arpões. `/bolso` mostra quantos você tem.

## Desinstalar

**Antes de tirar o mod, largue no chão tudo que for do mod** (armas, Picareta de Gelo, ingredientes de tempero, peixes
novos e pinguins), no seu inventário e nas mãos.
Sem o mod o jogo não conhece esses itens e **para de carregar o inventário no primeiro que encontrar**: o que estiver
depois dele na lista some junto. Isso é do jogo, não dá para o mod consertar depois que ele é removido.

Depois apague a pasta `BepInEx\plugins\ArquipelagoPerdido`. Para tirar o BepInEx também, apague `winhttp.dll` e
`doorstop_config.ini` da pasta do jogo.

Um save feito numa ilha do mod volta para a Ilha 1 ao abrir sem o mod.

## Jogar junto

Todos precisam da **mesma versão** do mod. Versões diferentes trocam itens entre si (os IDs não batem) e a partida
dessincroniza. Ao atualizar, atualizem todos de uma vez.

O mod confere isso sozinho: cada jogador diz ao anfitrião a sua versão ao entrar. Se alguém estiver com outra versão (ou com
um mod muito antigo, que nem responde), o anfitrião vê um aviso no chat e o registro (`BepInEx\LogOutput.log`) diz quem é. A
**Arena** só abre com todos na mesma versão; se não carregar para alguém, a mensagem de devolução das entradas diz para quem.
Na luta da arena o fogo amigo vale só entre os lutadores, mesmo com o fogo amigo desligado no servidor.
