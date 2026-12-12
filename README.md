# Arquipélago Perdido — mod para How to Fish

Três ilhas novas (Recife Coral, Geleira e Cemitério de Navios), com peixes, iscas e lojas. Também traz 6 armas
novas com poderes e 3 chefes com lutas próprias.

## Instalar (cada jogador)

1. Feche o jogo.
2. Extraia o zip **dentro da pasta do jogo**: a pasta onde fica o `How to Fish.exe`.
   (Steam → botão direito em How to Fish → Gerenciar → Procurar arquivos locais.)
3. Abra o jogo pela Steam.

O zip já traz o BepInEx. Para jogar online, **todos os jogadores precisam do mod**, na mesma versão.

## Bolsos e transferências

Cada jogador tem seu saldo de dólares e euros, salvo junto com a partida. Vendas entram no bolso de quem entregou o item e compras saem do bolso de quem comprou. Ao abrir um save antigo pela primeira vez, o saldo que era compartilhado vai para o anfitrião.

- Digite `/bolso` no chat para ver seu saldo e o ID dos amigos conectados.
- Digite `/pagar 2 500` para enviar $500 ao jogador #2, ou `/pagar 2 50 eur` para enviar €50.

## Começar rápido: save "Arquipelago - Pronto v4"

Na lista de partidas aparece **Arquipelago - Pronto v4**. Quem hospeda abre esse save.

- Você começa na Ilha do Vulcão, com todas as ilhas do jogo liberadas, $250.000 e €20.000.
- O barco já vem com o melhor motor (o pirata do mod), o radar e a churrasqueira.
- O kit traz bolsos extras, a isca-osso no máximo e armas com os upgrades no máximo.
- **No chão, perto de você**, ficam as armas da loja do Vulcão (com upgrades no máximo), uma vara de reserva e 3 peixes-gelo (a comida que chama a coruja). As armas do mod se compram nas lojas das ilhas novas.
- As ilhas novas aparecem no **radar do barco**, cada uma com a sua cor. É só pegar o barco e seguir.

## Ordem das ilhas e chefes

1. **Recife Coral**: chefe **Jamanta-Trovão**, chamada com a **Isca Trovão**.
2. **Geleira**: libera depois de vencer a Jamanta. Chefe **Coruja-das-Neves**: largue um peixe-gelo no ninho.
3. **Cemitério de Navios**: libera depois de vencer a Coruja. Chefe **Megalodon**, chamado com a **Carcaça de Baleia**.

### Pedidos de pesca

Nas três ilhas, fale com o cozinheiro da churrasqueira para trocar peixes locais por iscas de caça. O comprador da ilha paga 50% a mais pelas capturas indicadas.

| Ilha | Entregue ao cozinheiro | Isca recebida | Capturas com bônus |
|---|---|---|---|
| Recife Coral | 2 Moreias-pintadas | Ouriço-Isca | Barracuda-Rei |
| Geleira do Norte | 2 Tubarões-da-Groenlândia | Bola de Krill | Narval Bravo |
| Cemitério de Navios | 2 Peixes-Dobrão | Dobrão Amaldiçoado | Orca-Mirim ou Tubarão-Fantasma |

### Jamanta-Trovão: como lutar

- **Círculos amarelos no chão**: um raio cai ali em ~1 s. Saia do círculo.
- **Círculo vermelho com setas**: ela vai cair ali (mergulho) ou varrer com a cauda. Saia do círculo, ou pule
  na hora do giro da cauda.
- **Círculo grande em volta dela**: descarga elétrica. Afaste-se.
- Na metade da vida ela fica imortal por 3 s, solta um anel de raios e passa a atacar mais rápido.

## Armas novas

| Arma | Poder |
|---|---|
| Tridente | A estocada fura até 4 criaturas em fila e solta raio em cadeia. Botão direito arremessa: ele atravessa o que cruzar, crava com uma descarga de raio e volta (botão direito de novo com a mão vazia, ou sozinho em 8 s). Com ele na mão você respira debaixo d'água e nada rápido |
| Arpão | Marca o alvo: +30% de dano de todos por 6 s. Logo após acertar o chão, o barco ou um chefe, segure o botão direito para se puxar até lá (até 25 m). Puxa peixes; no mar aberto pode fisgar |
| Espada-Peixe | Investida |
| Escopeta Glacial | Congela |
| Garrucha Pirata | Tiro pesado |
| Canhão de Mão | Bala explosiva. Não explode a menos de 6 m de quem atirou |

## Desinstalar

**Antes de tirar o mod, largue no chão tudo que for do mod** (armas e peixes novos), no seu inventário e nas mãos.
Sem o mod o jogo não conhece esses itens e **para de carregar o inventário no primeiro que encontrar**: o que estiver
depois dele na lista some junto. Isso é do jogo, não dá para o mod consertar depois que ele é removido.

Depois apague a pasta `BepInEx\plugins\ArquipelagoPerdido`. Para tirar o BepInEx também, apague `winhttp.dll` e
`doorstop_config.ini` da pasta do jogo.

Um save feito numa ilha do mod volta para a Ilha 1 ao abrir sem o mod.

## Jogar junto

Todos precisam da **mesma versão** do mod. Versões diferentes trocam itens entre si (os IDs não batem) e a partida
dessincroniza. Ao atualizar, atualizem todos de uma vez.
