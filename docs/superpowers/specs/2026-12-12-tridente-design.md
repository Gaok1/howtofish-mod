# Tridente com jogo próprio + missão do Recife clara — design curto

## Intenção
O usuário odeia reskin: hoje o Tridente de Coral (id 230, base Knife) é "só uma faca mais forte". As duas hitboxes
também incomodam:
- **Estocada:** usa a checagem da faca, uma varredura fina a partir da câmera que pega **um** alvo.
- **Arremesso:** não tem checagem própria. Só acerta se o colisor fino do modelo encostar na criatura.

À parte, a missão do Recife ("me traz 3 peixes do recife") não diz quais peixes, nem como entregar.

## Metas
- Na mão, o tridente fura **uma fila** de criaturas com uma hitbox larga.
- Arremessado, ele vira a arma principal: acerta o que cruza, atravessa, crava com raio e volta quando chamado.
- A missão do Recife diz o que fazer.

## Fora do escopo
- Mudar o modelo ou as animações do tridente.
- Upgrades próprios das armas do mod (próxima conversa).
- Reequilíbrio do valor dos peixes (tarefa pausada).

## Anti-metas
- Continuar exigindo precisão de faca.
- O arremesso passar por dentro de um peixe sem acertar.
- Ferir outros jogadores.
- Dessincronizar online.

## Abordagens consideradas
1. **Lança na mão:** só a estocada perfurante. O arremesso continua um truque à parte.
2. **Arma de arremesso:** só o arremesso completo. A estocada ganha apenas hitbox larga.
3. **As duas juntas** (escolhida pelo usuário): cada uma resolve uma das duas queixas, e as duas usam a mesma
   checagem de "varrer um volume largo".

## Design aprovado na conversa

### Estocada perfurante (botão esquerdo, com o tridente na mão)
- O golpe e a cadência continuam os do jogo (animação procedural da faca).
- No momento do golpe, uma varredura de **4,5 m de comprimento × 0,7 m de raio** sai da câmera na direção da mira.
- Acerta **até 4 criaturas** na fila, mais próximas primeiro, cada uma com o dano cheio do tridente.
- O raio em cadeia que já existe sai da **última** criatura acertada.
- O alvo que o jogo escolheu continua pelo caminho normal dele. As criaturas extras recebem dano pelo servidor
  (`Server.HitCreature`), como a cadeia já faz.

### Arremesso (botão direito, com o tridente na mão)
- Voa reto a ~35 m/s por 0,6 s, depois cai com gravidade (como hoje).
- **Hitbox:** a cada passo de física, varre uma esfera de **0,8 m de raio** da posição anterior até a atual.
  O que o tridente cruza, ele acerta.
- **Atravessa** todas as criaturas do caminho. Cada uma toma **1,5×** o dano do tridente, uma vez por ida.
- **Crava** onde bater no chão, na pedra ou no barco, e solta uma **descarga de raio de 3 m**: 1× de dano em cada
  criatura no raio, com raio visual e o som `tridente_raio`.
- **Volta** e acerta de novo no caminho (1× de dano, uma vez por criatura na volta).

### Chamar de volta
- Com a **mão vazia**, o botão direito chama o tridente de volta a qualquer momento (no voo ou cravado).
- Ele volta sozinho depois de **8 s**, ou se ficar a mais de **40 m**.
- Com a mão vazia ele entra na mão. Com a mão ocupada ele cai aos pés do jogador.

### Dom do mar (acréscimo do usuário: "deixar respirar na água e nadar rápido")
Vale só com o tridente **na mão** (no bolso não conta; arremessado também não, até ele voltar).
- **Respirar:** o jogo fere quem fica com a cabeça debaixo d'água por mais de 2 s (10 de dano a cada 0,5 s).
  Com o tridente na mão esse relógio não anda, então não há dano de afogamento.
- **Nadar rápido:** na água, a velocidade horizontal é **1,7×** a normal.
- **Nadar para onde olha:** com a cabeça debaixo d'água e andando para a frente, o jogador segue a direção da
  câmera (mergulha e sobe). Parado, não afunda.
- É tudo local do próprio jogador (o movimento do jogador é do cliente dono), então vale igual online.

### Rede
- A física do voo é de quem arremessou (como hoje).
- Todo dano passa pelo servidor.
- Os efeitos de raio são locais em cada cliente.

### Missão do Recife (NPC 200, churrasqueiro)
- Falas novas dizem:
  - os três peixes aceitos: Peixe-leão, Cirurgião-patela e Moreia-pintada;
  - a isca que pega os três: Isca de Coral, na loja da ilha;
  - como entregar: "mate o peixe e largue aqui nos meus pés".
- A cada entrega ele conta: "1 de 3", "2 de 3".
- A fala final continua dizendo para usar a Isca Trovão no círculo de pedras.

## Decisões do Claude (o usuário pode corrigir)
- Números: 4,5 m / 0,7 m / 4 alvos na estocada; 0,8 m no arremesso; 3 m na descarga; 8 s e 40 m para a volta sozinha.
- Arremesso 1,5×; descarga e volta 1×.
- O chamar de volta com o botão direito só vale com a mão vazia. Com outra arma na mão, o botão direito é dela.
- Chefes tomam o dano normalmente, e o tridente atravessa.
- Teste de jogo novo `qa_tridente` no DevBridge, com PASSOU/FALHOU:
  - fila de 3 tubarões para a estocada;
  - arremesso cruzando 2 tubarões;
  - descarga ao cravar;
  - chamar de volta.
