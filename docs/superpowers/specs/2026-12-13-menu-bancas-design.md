# Menu das bancas do mercado (troca do F7) — design curto

Versão: 1.1.5 (não lançada). Testes só na cópia `tmp/boss-qa-game`.

## Por quê
O usuário: "o game n tem essa parada de apertar F7". O mercado da vila (5 bancas por ilha) só funciona com F7,
mostra uma caixa cinza de IMGUI embaixo da tela e responde no chat. Ele quer um menu de opções por banca,
"no estilo exato do game".

## Objetivos
- Nenhuma mecânica depende de F7 nem de tecla que o jogo não usa.
- Abrir: olhar para a banca e apertar **E** (ação `PlayerPickUp` do jogo), com o texto de "olhar" do próprio jogo
  (`PlayerUI.SetLookAtText`: "Temperaria\n[E]") e o contorno do jogo nos objetos da banca.
- Menu com as peças reais da UI do jogo, clonadas em tempo de execução:
  - painel: sprite `Ui` fatiado + material `UIBlur` + filho `Outline` (`Ui_outline`), como o balão de NPC e os
    painéis de Opções;
  - título: fonte `Latin_BD_Underdog`, branca, como "Pausa";
  - texto: fonte `Latin_Underdog` 28, como a fala de NPC;
  - botões: clone do `ReturnButton` do menu de pausa (Button + UIButton: mesmo brilho, escala 1.1 e sons
    Hover/Click do jogo), com os ouvintes e o LocalizeStringEvent removidos;
  - canvas próprio Screen Space Overlay, escala 1920×1080 com match 1, abaixo da pausa.
- Cursor solto e jogador parado enquanto aberto (como a pausa/diário). Fecha com Esc (sem abrir a pausa),
  E de novo, botão "Sair", ou ao se afastar.
- Resultado da ação aparece no próprio menu (linha de status; vermelho do jogo `GameInfo.RedColor` quando falha),
  com som "Error" do jogo ao falhar. Sem chat para o mercado.

## Conteúdo por banca
| Banca | Texto | Botões |
|---|---|---|
| Temperaria | efeito do tempero da ilha | "Temperar peixe em mãos • $preço", Sair |
| Peixaria | encomenda da vez (peixe, paga 2×, quando troca) | Sair |
| Mercado clandestino | isca da vez, 25% off, troca a cada 5 min | "Comprar <isca> • $preço", Sair |
| Restaurante | prato, peixe exigido, efeito | "Comer <prato>", Sair |
| Museu de troféus | 3 maiores pesos vendidos (pedido ao servidor ao abrir) | Sair |

## Não-objetivos / anti-objetivos
- Não mudar regras, preços nem a checagem do servidor (distância ao balcão, carteira pessoal, período da oferta).
- Não inventar visual próprio (cores, fontes, caixas cinza) — anti-objetivo explícito do usuário.
- Não mexer nos NPCs "Falar [E]" das bancas (continuam dizendo a fala deles, que deixa de citar F7).

## Abordagens consideradas
1. **Olhar + E, sem menu** (ação direta, como as lojas do jogo) — recusada pelo usuário: prefere menu de opções.
2. **Menu por banca** — escolhida pelo usuário.
3. **Menu único do mercado** — recusada: bancas virariam cenário e cairia a checagem de balcão no servidor.

## Decisões minhas (o usuário pode vetar)
- As plaquinhas cinza com o nome das bancas e o contador "Refeição" (IMGUI) passam para o mesmo visual do jogo
  (painel de vidro + fonte Underdog), já que destoam igual à caixa do F7.
- Falas dos vendedores trocam "aperte F7" por "olhe a banca e aperte E".
- Rede: mesmas mensagens `Request`/`Reply` de hoje; a resposta vai para o menu aberto (ou para o chat se ele já
  tiver fechado).

## Fica a critério de quem implementa
Posição/tamanho exatos do painel, animação de abrir (LeanTween como o balão de NPC), largura dos botões.
