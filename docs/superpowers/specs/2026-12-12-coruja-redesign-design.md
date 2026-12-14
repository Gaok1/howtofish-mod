# Coruja-das-Neves (214): redesign 1.1.5

Aprovado pelo usuário em 12/12/2026 ("Aprovo, pode fazer").

## Por quê

- **Voo:** a Coruja não era fluida. Entre os ataques, quem voava era a IA do albatroz do jogo (dava voltas no céu), e na troca o corpo virava de uma vez. As poses eram só as 4 do albatroz.
- **Som:** os gritos eram do albatroz. O jogo toca um a cada 2–5 s e a cada troca de pose, e três ataques ainda usavam gritos dele.
- **Gelo:** o efeito era fraco ("paia"): um cone azul parado, círculos azuis grandes e uma faixa de 40 m no chão.
- **Aviso no chão:** o usuário pediu "faça para a coruja" depois do redesign da Jamanta, então a Coruja também fica sem marcação no chão.

## Objetivos

- **Caçadora silenciosa.** O cérebro dela controla o voo o tempo todo: curvas inclinadas, planeio longo, batida de asa só para subir ou frear, e pairar antes de atacar.
- **Animação procedural.** Os 10 ossos do esqueleto do albatroz (body, tail, wing/wing2 r/l, foot r/l, head, beak) são animados em todos os clientes:
  - batida e planeio;
  - pairar com o corpo em pé e a cabeça estável;
  - mergulho com as asas encolhidas e as garras para a frente;
  - grito com o peito estufado, o bico aberto e as asas abertas;
  - cabeça que segue e trava no alvo.
- **Ataques com o mesmo alcance e dano** da 1.1.4, todos sem marca no chão:
  - **Rasante:** ela paira de frente para a linha, grita, e o vento levanta neve na direção da passada. Na passada há geada nas pontas das asas e neve levantando por baixo.
  - **Chuva:** a estalactite se forma no céu, 14 m acima do ponto, crescendo e brilhando, com farelo de neve caindo dela até o chão. Ela cai, estilhaça em lascas e deixa uma geada no chão. A cravada se quebra depois de 6 s.
  - **Grito:** primeiro ela inspira, com vapor no bico e o peito estufado. Depois uma onda de geada corre pelo chão e brotam espinhos de gelo. Quem fica lento ganha uma crosta de gelo, visível para todos.
  - **Garras:** a cabeça trava no alvo e o olho dela brilha. O mergulho é silencioso, só com um assobio de vento.
  - **Fase 2** (pedido do usuário durante o plano): **nevasca com fog alto** cobre a arena. Ela some no céu; você só
    ouve os pios e as asas (som 3D) e do nada ela afunda em você. Para ser justo, todo mergulho vem com um grito curto
    da direção dela ~1 s antes (evento 2060), e os olhos brilham quando ela sai da neblina. O fog é o do RenderSettings
    (exponencial), com neve soprada em volta da câmera e vento em laço. Volta ao valor do jogo quando ela morre, some ou
    o jogador se afasta, e nunca mexe no fog de debaixo d'água. Na fase 2 as Garras saem mais vezes.
- **Sons próprios** no lugar de todo som do albatroz:
  - pio grave de coruja-das-neves como chamado parado;
  - grito, asas macias e alerta para as Garras;
  - gelo se formando, assobio de queda, estilhaço e onda de geada;
  - vento de nevasca na fase 2.
  - Origem: biblioteca Explorar do ElevenLabs, que não gasta crédito (`tools/sons.py`). Eu escolho, e `assets/sounds_cand/escolher.html` fica pronto para o usuário trocar algum som.

## Fora do escopo

- Modelo 3D novo.
- Mudar tamanho, vida, dano ou alcance.
- Mexer na Jamanta ou no Megalodon (o Megalodon mantém os círculos).

## Restrições

- **Versão 1.1.5**, junto com a Jamanta. Não instalar no jogo do usuário. Testar só na cópia de QA.
- **Servidor decide, clientes desenham.** Só o servidor decide e fere. Pose e efeitos rodam em cada cliente, a partir de `_animState` (SyncVar byte, que agora é o modo da pose) e dos eventos 20xx.
- **Chegada pelo albatroz.** Enquanto ela voa até a comida do ninho, quem voa ainda é o albatroz do jogo. A troca para o cérebro herda a direção e a velocidade, sem tranco.

## Abordagens consideradas

1. **Pose procedural nos ossos que já existem.** Escolhida: fluida, combina modos e não exige modelo novo.
2. **Tocar os clipes de osso de `boss_214.anim.json`.** Esses clipes nunca foram vistos no jogo e não se misturam com a batida de asa nem com a cabeça seguindo o alvo.
3. **Modelo novo com mais ossos (Fable).** É caro, e o esqueleto atual já tem cabeça, garras, asas em dois segmentos e cauda.

## Decisões técnicas

- **Pose.** `CorujaPose`, em todo cliente:
  - desliga o Animator do albatroz e calcula a pose de descanso pelos bindposes da malha;
  - gira cada osso em torno de eixos do corpo da ave, convertidos para o espaço do pai;
  - mira a cabeça em espaço de mundo, com limite de ±75° de giro e ±45° de inclinação.
- **Silêncio do albatroz.** Prefixos em `Albatross.MakeNoise` e `Albatross.OnAnimStateChange` deixam a 214 muda e sem gatilhos do Animator. O chamado parado passa a ser um timer próprio, de 6 a 11 s.
- **Voo.** O servidor escreve `transform.position` e `rotation` com velocidade suavizada. A curva tem taxa limitada, e a inclinação vem da taxa de curva.
  - A altura segue o terreno, olhando o chão à frente.
  - A órbita fica em volta do alvo, a 16–22 m do chão, com raio de 20–26 m.
- **Valores de `_animState`:**

  | Valor | Modo |
  |---|---|
  | 1 | voo |
  | 2 | mergulho |
  | 3 | pairar |
  | 4 | subir batendo asa |
  | 5 | grito |
  | 6 | garras |
  | 7 | giro da fase 2 |

## O que fica para quem constrói

Tempos finos de pose, números de efeito e volumes, conferidos no QA por foto e por GIF.
