# Apostas entre amigos: transferência pelo menu, Jackpot de peixe e Arena — design (1.1.6)

O usuário (13/12): "mais maneiras de apostar o dinheiro · arena pra competir dinheiro com os amigos em gun fight ·
poder transferir dinheiro pra algum player pelo menu do game", depois "mais jogos de aposta... tipo jackpot",
"o jackpot seria sobre peixe tmb... seguindo o padrao" e, por fim, `/goal implemente` (sem mais perguntas: as
decisões abaixo marcadas como **minhas** podem ser vetadas).

Versão: **1.1.6**. Compilar só com `dotnet build` (nunca `build.ps1`, que instala no jogo do usuário) e testar
nas cópias de `tmp/`. Ver `memory/version-parity-coop.md`.

## Por quê
Hoje o dinheiro de cada um (bolsos pessoais desde a 1.0.8) só sai em lojas. Os amigos querem disputar dinheiro
entre si. O jogo base tem cassino, mas a roleta aceita só itens e o caça-níquel dá skins.

## A. Transferência pelo menu de pausa
- O menu de pausa ganha dois botões clonados do "Voltar": **Transferir dinheiro** e **Arena**.
- Transferir: escolhe o amigo (lista dos conectados) → monta o valor com botões (+100, +1.000, +10.000,
  +100.000, Zerar, Tudo), troca a moeda ($/€) → Enviar. Resultado na linha de status do menu, recebedor é avisado
  no chat. Usa a mensagem `WalletRequest` do `/pagar` (servidor valida saldo e destinatário). `/pagar` continua.
- Menu no mesmo `StallMenu` das bancas, sem balcão (não fecha por distância).

## B. Jackpot de peixe (seguindo o padrão da roleta)
- Uma máquina por ilha do mod, perto da roleta. Modelo `prop_jackpot.htfm` (Fable): gabinete, alavanca, bandeja.
- Aposta = peixes mortos sobre a bandeja (mesma regra da `CasinoBox`: item, não `DeadPlayer`, criatura morta).
  Olhar a alavanca + **E** puxa (precisa de aposta > 0 e máquina parada).
- Rolos 3D com os peixes da ilha + o Dobrão como símbolo de jackpot. Resultado sorteado no servidor:

| resultado | chance | efeito nos peixes |
|---|---|---|
| JACKPOT (3 dobrões) | 1/120 | valor ×10 **e** o pote vai para o bolso de quem puxou |
| trinca de peixe | 7% | valor ×5 |
| par | 28% | valor ×1,5 |
| nada | ~64% | peixes somem; **20% do valor** entra no pote |

  Retorno médio ≈ 98% (85% nos peixes + 13% que volta pelo pote). **Minha decisão.**
- **Pote único do mundo** (as três máquinas mostram o mesmo), salvo no save (`ArqJackpot`), começa em $2.000 e
  volta a $2.000 depois de pago. Letreiro mostra pote e aposta; jackpot é anunciado no chat de todos.

## C. Arena portátil de tiro
- **Minha decisão:** a arena é montada onde o criador estiver (em terra firme), porque a partida inteira está
  sempre na mesma ilha; assim ninguém precisa viajar e funciona em qualquer ilha, inclusive as do jogo base.
- Pausa → Arena → "Montar arena aqui" com entrada escolhida (+/−; padrão $1.000). Ringue de raio 16 m com
  estacas e corda, 4 tochas, placa "ARENA" com o pote, 4 barricadas (modelos `prop_arena_*.htfm`, Fable).
- Entrar paga a entrada (fica retida no servidor); sair da fila devolve; o criador pode cancelar (devolve tudo).
- Criador começa com ≥ 2 lutadores: todos são levados para pontos na borda do ringue, vida cheia,
  contagem de 5 s sem dano, depois luta.
- Dano: lutador↔lutador sempre vale (mesmo com fogo amigo desligado); lutador↔quem está fora é bloqueado.
- Sai da luta: morreu, ficou > 4 s fora do ringue, desconectou. O último vivo leva o pote. Limite de 3 min:
  o pote é dividido entre os vivos.
- HUD no alto da tela (vivos, tempo, pote) e aviso de "volte para a arena".

## Não-objetivos
- Apostas de quem assiste à arena e outros jogos de cassino além do jackpot (o usuário disse "etc." sem nomear).
- Não muda a roleta e o caça-níquel do jogo base.
- Não impede que a arma caia ao morrer (regra do jogo); quem morre pode voltar e pegar depois da luta.

## Fica para quem implementa
Posição exata da máquina em cada ilha, layout dos botões, sons (usar clipes do jogo: `CasinoStart_*`,
`CasinoRoll`, `CasinoWinEpic`, `Error`), cores do texto.
