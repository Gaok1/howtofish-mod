# Coruja: leva o corpo pro ninho + dano 2x (1.1.6)

Pedido do usuário (13/12): "se ela fizer o rasante no player e ele morrer, ela pega o corpo dele e leva pro ninho
kkk. tipo avança, pega o corpo no ataque, voa com ele em rota já pro ninho. tem que deixar a animação fluida" e
"achei que a coruja ta dando pouco dano, pode aumentar bastante, 2x o dano". Quando o último vivo morre: "Sim, leva
e vai embora".

Versão **1.1.6** (junto com as apostas de outra sessão). Compilar fora da árvore compartilhada e testar só na cópia
`tmp/boss-qa-game`; nunca instalar no jogo do usuário (`memory/version-parity-coop.md`).

## Por quê
Mais personalidade e peso no Rasante: morrer pra ela vira um momento (a câmera de morte do jogo segue o corpo, então
quem morreu assiste a viagem), e no co-op vira objetivo: os amigos têm que ir ao ninho reviver no tapa (mecânica do
jogo: o corpo é o item `DeadPlayer`). E ela estava fraca.

## Como o jogo funciona hoje (o que isso toca)
- Morte: `PlayerVitals.TakeDamage` no servidor chama `PlayerDying.ServerDie`, que cria o `DeadPlayer` (Item com
  ragdoll, simulado pelo servidor, posição replicada pelo `RigidbodySync`) na posição do jogador com a força do golpe.
- Todos mortos: `BossManager.OnPlayerCountChange` apaga o chefe na hora (`Boss.DestroyItem(0)`).
- Durante chefe, morto não pode "desistir" (respawn); depois do chefe sumir, pode.
- Ninho: o `AlbatrossSpawner` "ArqOwlNest" da Geleira (área de gatilho alinhada ao chão do ninho).

## Design
1. **Gatilho.** Numa passada do Rasante (inclusive o emendado do Grito na fase 2), se um jogador atingido morre (o
   `DeadPlayer` dele aparece no servidor em até ~0,6 s), ela agarra esse corpo. Um corpo por vez; as passadas que
   faltavam são canceladas. Sem ninho na ilha: não agarra (comportamento antigo).
2. **Agarrar sem parar.** A passada segue a linha; o corpo é puxado para as garras por uma mola de velocidade que
   cresce em ~0,25 s (puxão, não teletransporte), como o jogo faz com a gaivota carregando peixe. Efeito de garras
   (penas, gelo, tremor) no ponto.
3. **Voo até o ninho.** Sai da passada subindo em arco, batendo asa forte (pose nova "carregando": garras para baixo
   segurando, corpo inclinado de esforço). Voa com curva de aceleração limitada (o mesmo voo dela) até ~14 m acima
   do ninho, seguindo o relevo, e desce pairando. O ragdoll pende das garras sozinho.
4. **Larga no ninho.** Pairando a ~3 m do chão do ninho, solta o corpo, grita (peito estufado + pio) com penas.
5. **Depois.** Alguém vivo: volta pra luta. Ninguém vivo: sobe e some no céu (~4 s) e só então o chefe é apagado
   (mesmo fim do jogo). Para isso o patch em `BossManager.OnPlayerCountChange` adia o fim enquanto ela está num
   rasante que acertou alguém ou carregando.
6. **Dano 2x:** Rasante 40→80, Estalactite 22→44, Grito 10→20, Garras 15→30 (a escala do jogo por número de
   jogadores continua por cima).

## Segurança da mecânica (minhas decisões)
- Enquanto carrega: o servidor retoma a simulação do corpo se perder; o limite de velocidade do corpo (e dos membros)
  sobe e volta ao normal ao soltar.
- Solta na hora se: um jogador pegar o corpo, o corpo sumir (reviveu/saiu), ela morrer, ou passar 20 s.
- A troca para a fase 2 espera ela largar o corpo.

## Fora do escopo
- Soltar o corpo ao tomar dano no voo (ideia possível depois).
- Garras/Grito/Chuva não carregam corpo.
- Megalodon e Jamanta.

## Teste (cópia de QA, solo)
Comando `qa_leva`: chama a coruja, deixa o jogador com pouca vida em campo aberto, força o Rasante, confere morte →
agarrou → corpo perto das garras no voo → corpo no ninho → chefe só some depois de largar. Grava tomadas para folha
de contatos e uma prévia em vídeo para o usuário ver a fluidez. O caminho "alguém vivo, volta pra luta" não dá para
provar no solo; fica conferido pelo código.
