# Kraken e Leviatã (em pausa)

Conversa de 16/12/2026. Nada disto foi construído ainda. Os números são pontos de partida para ajustar jogando.

## A ideia

Dois arquipélagos pequenos e separados, um para cada chefe. Vencer o chefe dá a arma dele.

| Chefe | Arma | Upgrades |
|---|---|---|
| Kraken | Chicote feito de um tentáculo dele | Distância e dano |
| Leviatã | Escama do Leviatã (escudo de arremesso) | Resistência e Força |

## Chicote do Kraken

- Upgrades de distância e de dano (pedido).
- Sugestão, ainda sem resposta: acertar com a ponta dá mais dano, para a distância exigir mira.

## Escama do Leviatã

Pedido: defender enche a carga; com 100% o escudo brilha em ciano fluorescente e um aviso diz que está carregado; aí ele é arremessado bem rápido no chefe, com dano muito alto, e volta para a mão como o Tridente.

- Botão direito levanta o escudo. Bloqueia só o que vem pela frente, e o jogador anda mais devagar.
- Botão esquerdo arremessa. Gasta a carga toda. Com o escudo no ar, o jogador fica sem defesa.
- Escamas acendem do azul escuro ao ciano, com barra de porcentagem. Em 100%: pulso, som e "CARGA MÁXIMA".
- Ricochete em até 2 inimigos próximos, com menos dano. Em chefe sozinho, acerta na ida e na volta.
- Passar do limite quebra a guarda por alguns segundos.
- Visual próprio: redondo, de escamas sobrepostas, com um olho ou uma presa no centro.

### Balanceamento

Motivo: se não compensar o tempo sem atirar, ninguém usa. Referências do usuário: M4 com 100 a 120 por tiro, arpão com 1.150.

- M4 estimada em 700 de dano por segundo (a cadência é chute, falta medir).
- 12.000 de dano com 100%, até 16.000 com todos os upgrades. A Coruja tem 85.000 de vida.
- 25% de carga por golpe bloqueado, 50% no bloqueio perfeito. Ataque de vários acertos conta como um.
- Carga parcial rende menos: 50% dá cerca de 4.000.
- A carga continua no escudo ao trocar de arma e começa a cair depois de 20 s sem bloquear.
- Em 15 s: só M4 10.500; só defender 12.000; alternar os dois cerca de 17.000.

### Luta

- O Leviatã teria escamas que refletem dano por alguns segundos. Quando apagam, é a hora de bater.

## Perguntas em aberto

1. Os chefes vêm depois do Megalodon ou no meio do caminho? Define a vida deles e a força das armas.
2. O escudo alterna com a M4 ou é a arma principal da luta?
3. Arremessar a partir de 50% ou só com 100%?

## Onde mexer no código

- O dano dos chefes do mod no jogador passa por `Server.HitPlayer` (JamantaBrain, CorujaBrain, MegalodonBrain): é o ponto do bloqueio.
- Arremesso com volta: `src/ArquipelagoPerdido/Content/TridentThrow.cs`.
- Vida e valor das criaturas: `ModContent.cs`. Armas: `ModWeapons.cs`. Upgrades de arma em bancada: `HarpoonWorkshop.cs`.
