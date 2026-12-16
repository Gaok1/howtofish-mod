# Gatling do Arpão (16/12/2026)

## Por quê
A Jamanta-Trovão só fica parada na superfície por **0,45 s** entre os dois mergulhos e por **0,9 s** depois do último
(`JamantaBrain.cs`, `rest`). O Arpão dá um tiro a cada ~2,4 s e quase sempre perde essa janela. O usuário não quer
nerfar a chefe. Quer **facilitar o acerto dentro da janela**.

## O que é
O Arpão (231) ganha um **modo gatling**:
- **O kit:** uma engenhoca de gambiarra montada em cima do arpão. Liga e desliga por tecla, com animação de colocar e
  de tirar.
- **O disparo:** uma manivela gira um tambor, e o tambor cospe arpõezinhos.
- **A munição:** feixes de arpões amarrados em paralelo, comprados.

## Metas
- **Chuva de agulha:** muitos tiros fracos. Cada arpãozinho vale **~0,16 do tiro do arpão**, a cadência cheia é
  **8 tiros/s**, e o DPS fica em **~3× o do arpão normal** se todos acertarem.
- **Pré-giro** (estilo minigun): segurar o botão direito, a mira do jogo, gira o tambor sem atirar.
  - O tambor leva ~0,5 s até a cadência cheia e desacelera por ~0,8 s depois de soltar.
  - Atirar sem pré-giro começa a 3 tiros/s e chega a 8 tiros/s em 0,5 s.
  - Mirar já deixa o jogador mais lento no jogo, e isso serve de custo do pré-giro.
- **Munição comprada:**
  - o feixe é um **estoque por jogador**, salvo no mundo como o bolso de dinheiro;
  - a recarga em modo gatling gasta 1 feixe do estoque, no servidor;
  - sem feixe, não recarrega e aparece um aviso.
- **Online sincronizado:**
  - todos veem o kit montado, a animação de montar e tirar, o tambor girando e os arpõezinhos voando;
  - quem entra no meio vê o estado atual.
- **Preços:**
  - o kit custa **$35.000**, compra única na Oficina do Arpão, e fica gravado no arpão;
  - o preço do feixe é calibrado para uma luta da Jamanta custar **~$5–8 mil** em munição.

## Fora do escopo e anti-metas
- **No modo gatling não há marca**: o arpãozinho não dá os +30% ao grupo. O usuário pediu para tirar.
- **No modo gatling não há corda** (nem puxão, nem âncora) e **não há pesca**: os 45% no mar aberto a 8 tiros/s viram
  fazenda de peixe.
- Nada muda no arpão sem o kit montado.
- Não vira a melhor arma contra tudo de graça: o freio é o preço do feixe.

## Abordagens consideradas
1. **Escolhida: modo dentro do próprio Arpão (231), no padrão do `HarpoonMag`.**
   - Peças e ossos extras no prefab, ligados por instância, e clipes próprios para montar, tirar e recarregar.
   - Cadência automática por instância (`_fullAuto`, `_timeBetweenShots`, `_spread`) e dano por patch em
     `GetShotDamage`.
   - A munição é o `Ammo` do jogo, com o pente do tamanho do feixe.
   - Mira, red dot, laser e as melhorias da Oficina continuam no mesmo item.
2. **Arma separada que troca de lugar com o arpão.** Daria stats limpos, mas trocar o item na mão é frágil online, a
   animação de montar atravessaria dois itens, e as melhorias, a mira e o laser teriam de ser copiados a cada troca.
3. **Feixe como item de inventário (descartada na implementação).**
   - Cada feixe dura ~1,5 s de tiro, então uma luta gastaria dezenas de feixes, e cada item ocupa um bolso.
   - O estoque comprado tem a mesma ideia (munição paga e gasta) sem lotar o inventário.
   - O feixe físico aparece na animação de recarga.

## Como funciona
- **Kit comprado:** fica no **bit 7** do `Attachments._syncedQuiverIndex` do arpão, que o jogo sincroniza e salva. O
  carregador passa a ler só o bit 6, porque ele só tem um nível.
- **Montado:**
  - o estado de montagem é do servidor e vai por broadcast a todos, com a lista inteira para quem entra no meio;
  - não é salvo: ao abrir o mundo, o kit volta desmontado e o tambor vazio;
  - o que sobra no tambor fica guardado por instância enquanto o mundo está aberto.
- **Tecla:** **G**, configurável no `.cfg` (`Jogo/TeclaGatling`). Montar ou tirar leva ~1,2 s sem atirar. Montar não
  mexe no carregador comprado: a caixa só sai de vista enquanto o kit está montado.
- **Giro:**
  - o dono simula o giro e manda só as transições (girando ou parado) por broadcast, e os outros simulam a mesma rampa;
  - o tambor e a manivela giram por código (pivô e eixo dos marcadores do modelo);
  - a mão esquerda (`l_IK`) segue o punho da manivela enquanto gira.
- **Tiro:**
  - é o `Shoot` do jogo, com `_timeBetweenShots = 1 / cadência(giro)`;
  - o clipe `Fire` não toca no modo gatling: o coice é procedural;
  - o arpãozinho voando é o visual do arpão (`ProjectileVisuals.Harpoon`) em escala menor.
- **Recarga:**
  - o dono pede ao servidor, que confere o estoque, gasta 1 feixe e responde;
  - só com a resposta OK a recarga começa (clipe próprio, ou o clipe do arpão se faltar);
  - o pente tem o tamanho do feixe.
- **Oficina:**
  - linha nova "Gatling de manivela" ($35.000), com o arpão na mão;
  - linhas "1 feixe" e "5 feixes", que funcionam sem o arpão na mão;
  - o menu mostra o estoque.
- **Estoque:** fica no save, no campo `ArqFeixes`, por Steam ID, salvo e lido nos mesmos ganchos do `PersonalWallet`.
  `/bolso` também mostra os feixes.

## Arte (Codex Astra, gpt-6.3-astra high)
A rodada 1 (boia, baiacu e lula) foi recusada como "bonitinha". A rodada 2 tem três conceitos de **engenhoca,
gambiarra e ferrugem**, integrados ao carregador:
- o kit substitui a caixa do carregador na montagem;
- há duas variantes da animação, com e sem carregador;
- o tambor vai na ponta.

O usuário escolhe um, e então vem a rodada de produção:
- as peças `weapon_arpao_gat_*` no `weapon_arpao.htfm`, presas a ossos novos criados pelo mod;
- os marcadores do pivô do tambor, da manivela e do punho;
- os clipes `GatMount`, `GatMountMag`, `GatUnmount`, `GatUnmountMag` e `GatReload` em `arpao.anim.json`, com sons.

O código funciona **sem** a arte (kit invisível e clipes do arpão), para o QA das mecânicas vir antes.

## Ficam com quem constrói
- Os números finos: rampa, spread (~0,8°) e dano exato.
- O preço do feixe, medido em jogo com a vida da Jamanta e o dano real.
- O texto dos avisos.
- O tamanho do feixe, que sai do conceito escolhido (8–16; provisório 12).

## Revisão (16/12, depois da rodada 3 da arte): munição em ESTEIRA puxada de um caixote
O usuário trocou a munição. Esta seção **substitui** o estoque de feixes e a recarga de tambor descritos acima.
- **Caixote de arpões** (item novo, id 250 (o 249 ficou com a Mochila da 1.2.70), comprado na Oficina pela compra nativa do jogo, que põe o item na mão):
  um caixote enferrujado com uma esteira de **60 arpõezinhos** presos lado a lado entre correntes.
- **Engatar:**
  - com a gatling montada, R perto de um caixote no chão (até ~2,5 m) engata a ponta da esteira na boca da roda;
  - o anfitrião some com o caixote e soma 60 na esteira do arpão;
  - a esteira vai até **120** (dois caixotes emendados); passar disso é recusado;
  - sem caixote por perto, R usa os **arpões soltos** guardados (abaixo); se não houver, aparece um aviso.
- **Esteira:**
  - a contagem é o `Ammo` do jogo, com pente de 120 enquanto montada, e cada tiro come um elo;
  - não existe mais a recarga de tambor (o clipe de recarga do jogo nunca toca montado);
  - o tambor vazio com o gatilho apertado tenta engatar sozinho.
- **Visual (todos os clientes):**
  - uma corrente de elos (`fx_esteira_elo`) simulada que sai da boca da roda;
  - enquanto ainda tem esteira dentro do caixote, a cauda fica presa no lugar dele e vai saindo conforme o jogador
    anda; depois de sair inteira, arrasta no chão (e boia na água) atrás do jogador;
  - o comprimento mostra a munição.
- **A esteira é do arpão, não do jogador:**
  - desmontar com G enrola a esteira no carretel (a contagem fica guardada no anfitrião) e montar de novo a devolve;
  - morrer larga o arpão na mão onde o jogador caiu (o jogo já faz isso), com a esteira junto no chão, e quem pegar o
    arpão continua.
- **Mundo salvo:** a contagem da esteira não cabe no save do item. Ao salvar, o que sobra nas esteiras vira **arpões
  soltos** do último dono no save (campo `ArqFeixes`, por Steam ID), sem mexer no que está em jogo. Depois de abrir o
  mundo, R com a gatling usa esses arpões soltos.
- **Preço do caixote:** calibrado para a luta da Jamanta custar $5–8 mil (provisório $5.000).
- O kit, a tecla G, o pré-giro, a cadência, o dano, o coice, a ausência de marca, corda e pesca, e a rede de montagem
  ficam como estão.
