# Jamanta-Trovão rápida: design curto (aprovado em 12/12/2026)

## Por quê

O usuário achou a Jamanta (204) pouco fluida e com bugs de movimento por causa do tamanho. Hoje:

- **Tamanho:** `ExtraScale` 3,5 sobre a arraia do jogo (~5 m), ou seja, **17,6 m de envergadura**.
- **Movimento:** é a IA `Manta` do jogo: órbita lenta (`_swimForce` 11), saltos sorteados pelo cérebro e, em terra,
  o "debater" de peixe (motores das juntas + `AttackTarget`). Com esse corpo, é ali que ela trava.
- **Animação:** as asas só recebem mola durante os clipes de ataque. No resto do tempo ficam soltas.

Pedido: "uma jamanta normal, mas super rápida (tipo o baiacu), com alguns voos". O alcance dos ataques fica o mesmo,
mas o formato muda para o tamanho novo (nada de círculo gigante em volta de um bicho pequeno).

## Objetivos

- **Tamanho:** ~7 m de envergadura (`ExtraScale` 1,4).
- **Rasantes:** o cérebro assume todo o movimento, como no Megalodon, e a IA do jogo espera.
  - ~18 m/s, 22 m/s na fase 2.
  - Passa perto do alvo, passa direto 12 a 20 m e faz uma curva inclinada para voltar por outro ângulo.
- **Bater de asas contínuo:** procedural, com frequência e amplitude pela velocidade. O corpo inclina nas curvas e
  ondula de leve.
- **Voos:** saltos de locomoção no meio dos rasantes (também por cima do barco).
  - Plana de asas abertas e cai espirrando água.
  - Fere quem estiver no caminho do corpo.
- **Nunca rasteja em terra:** se cair na praia, volta para o mar com saltos em direção à água funda. Se ficar presa,
  recuo final por teletransporte com respingo, como o `ReturnToSea` do Megalodon.
- **Ataques com o mesmo alcance e formato novo:**

| Ataque | Alcance (igual) | Formato novo |
|---|---|---|
| Mergulho-Trovão | 9 m | Sobe, mergulha no ponto travado e solta uma onda elétrica que cresce até 9 m (o anel visual é o raio do dano). Fase 2: dois. |
| Descarga | 11,5 m | Para e carrega com faíscas no corpo. Solta um anel elétrico que corre pela água até 11,5 m em ~0,35 s, e o dano vale quando a frente da onda passa. |
| Cauda-Chicote | setor de 130° atrás, 3 a 15 m | Gira e a cauda lança uma meia-lua de raios pelo setor de trás. Pular por cima continua escapando. |
| Tempestade | raio 3 m por ponto | Salta e chama os raios lá do alto. Pontos, aviso e números continuam iguais. |
| Raio solto e anel da fase 2 | iguais | Sem mudança. |

## Mudança pedida durante a implementação

"Não deixe a boss fight óbvia de onde ele vai atacar, a graça é a surpresa e nos detalhes" (usuário, 12/12).
Saíram todos os círculos de aviso da Jamanta e o bipe `chefe_aviso` dos eventos 1010 e 1020. As pistas que ficam:

- **Raio e mergulho:** faíscas miúdas na água, no ponto onde o golpe cai.
- **Mergulho:** o nariz dela virando para o alvo no topo do salto.
- **Descarga:** faíscas no corpo e asas subindo.
- **Chicote:** estalos na ponta da cauda.

## Não-objetivos

- Modelo novo: a malha `boss_jamanta.htfm` continua, só muda a escala.
- Mexer em vida, tempo de luta, drops ou números de dano.

## Restrições

- Versão **1.1.5**. A instalação do usuário (1.1.4, igual ao zip dos amigos) não é tocada.
  Compilar e testar só na cópia `tmp\boss-qa-game`.
- Servidor decide e fere, e os clientes desenham pelos eventos de `BossFx`. Chefes são sempre simulados no servidor
  (`RigidbodySync.StartSimulateLocal` recusa cliente para `BossType.Boss`).
- As asas são Rigidbodies com `HingeJoint` (sincronizadas pelo `RigidbodySync`). A animação continua por alvo de mola
  (`JamantaPose`), que já viaja pela rede.

## Abordagens consideradas

1. **Cérebro com movimento próprio (escolhida):** o padrão do Megalodon, com prefixo que desliga o `UpdateMovement`
   do jogo enquanto o cérebro controla. Tem controle total da velocidade, das curvas e dos voos, e nunca entra no
   "debater".
2. **Ajustar os números da IA `Manta`:** é barato, mas continua com o `Glide`/`Jump` sorteado e o debater em terra.
   Não resolve o bug.
3. **Corpo cinemático animado por caminho:** fica liso, mas perde colisão física, empurrão e o sync do jogo.

## Fica com quem constrói

Raio de giro, profundidade do nado, gatilho dos voos, sons de salto e queda (usar os do jogo: `BaitLeaveWater_V`,
`WaterExplosion`, `MantaRayAttack_0`), os novos eventos de `BossFx` para o anel da Descarga e a meia-lua do Chicote,
e o QA (`qa_luta jamanta`) adaptado.
