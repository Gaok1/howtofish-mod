# Arpão: deixar de ser "só uma sniper" — design curto

## Intenção
O arpão (id 231, base Sniperrifle) perde para a arma da própria ilha: recarrega devagar (~3,7 s contra ~1,2 s da sniper)
e o dano (1,35×) não compensa. O usuário quer que ele tenha função própria na luta e fique competitivo.

## Metas
- Um pouco mais de dano e um pouco menos de recarga.
- "Algo a mais no duelo": alvo marcado, que deixa a luta em grupo mais forte.
- Recolher a corda para se puxar até o ponto, como o arpão dos jogos de pirata.

## Fora do escopo
- Mudar o visual do arpão.
- Mudar a pesca no mar aberto (continua com 45% de chance).

## Anti-metas
- Virar um "voo livre": o puxão é curto e limitado.
- Dessincronizar online.
- Quebrar a luta de chefe com o bônus da marca.

## Abordagens consideradas
1. **Alvo marcado** (escolhida): a criatura arpoada fica marcada por um tempo e toma mais dano de todos. É a abertura da luta em dupla.
2. Recolher a corda causando dano contínuo: prende o jogador parado no meio da luta.
3. Sangramento: só mais dano, não muda o jeito de jogar.

O usuário aprovou a 1 e acrescentou o puxão do jogador ("te trazer").

## Design aprovado
1. **Números**:
   - Dano de 1,35× para **1,8×** a sniper.
   - Recarga de ~3,7 s para **~2,4 s**: os tempos do clipe Reload/ReloadLast e dos sons dele são escalados juntos (×0,65), para continuarem casados.
2. **Alvo marcado**:
   - Criatura atingida pelo arpão fica marcada por **6 s**.
   - Fica uma corda visível dela até o atirador.
   - Toma **+30% de dano** de qualquer jogador.
   - O dano extra é aplicado no servidor pelo caminho normal (Server.HitCreature).
3. **Recolher a corda** (segurar o botão direito com o arpão na mão, depois de um acerto):
   - Acertou **chão, pedra, barco ou um chefe**: o próprio jogador é puxado até o ponto (no máximo **25 m**, no máximo **2 s**). O movimento é local do dono, como é o do jogador no jogo.
   - Acertou **peixe ou criatura pequena**: ela vem até o jogador (o puxão que já existe).
   - Soltar o botão, ou passar o tempo, solta a corda.
4. **Mantido**: a pesca no mar aberto (45%) e o puxão atual de criatura.

## Decisões do Claude (o usuário pode corrigir)
- 6 s de marca e +30% de dano.
- Puxão de até 25 m por até 2 s.
- O jogador puxado vai a ~14 m/s, freia perto do ponto e cancela se encostar em algo.
- Corda visível com o mesmo Beam já usado nos poderes.
