# Museu de troféus como coleção (1.2.4)

## Por quê

O Museu de troféus de cada ilha era decoração fixa: na montagem da ilha punha nas prateleiras os peixes de ID
200+10·ilha+0..5, sem olhar o save. A Jamanta aparecia no Recife sem nunca ter sido derrotada, e os peixes da 1.2.0
(Borboleta, Trombeta, Garoupa) e da 1.2.3 (18) não apareciam. O usuário quer que a vitrine mostre o que foi pescado.

## O que muda

- **Coleção.** Cada espécie da ilha (comuns, minichefes e chefe) tem sua vaga. A peça só aparece depois que a espécie
  foi vendida (o registro `records` de `VillageMarket.Save`, que já vai no save do mundo). O chefe aparece depois de
  derrotado (`Progress.Killed`, o mesmo que libera as ilhas). Espécie que falta: vaga vazia.
- **Vagas.** O expositor em degraus tem `gun_1..gun_10` (5 degraus × 2 colunas; `gun_5`/`gun_10` no degrau de cima) e o
  balcão lateral tem `att_1..att_6`, `upg_sharp`, `upg_ammo` (livres quando a ilha usa os prédios do jogo, que é o caso
  das três). Cada ilha tem 12 ou 13 espécies.
  - chefe em `gun_10`; minichefes em `gun_5` e, no Cemitério, `gun_9`;
  - comuns pelo valor, do mais barato para o mais caro, nas vagas restantes do expositor de baixo para cima, e o que
    sobrar no balcão lateral, menores;
  - vagas do balcão que sobrarem ficam com os potes dourados "Troféu" de antes.
- **Rede.** O anfitrião manda a lista das espécies vendidas (máscara de bits por `Id - 200`) quando o cliente entra e
  quando alguém vende uma espécie nova. A vitrine se refaz sozinha quando a lista ou o progresso dos chefes muda, com a
  ilha carregada.
- **Menu.** O texto do Museu ganha "Coleção: N de M" acima das maiores capturas.

## Abordagens

- **Coleção sincronizada (escolhida):** a vitrine reflete o que foi feito no save, igual para todos.
- **Vitrine completa com o chefe escondido:** sem mensagem de rede nova, mas continua mostrando peixe que ninguém pegou,
  o mesmo problema da Jamanta.

## Fora do escopo

- Contar a captura na hora de pescar (continua sendo na venda).
- Silhueta ou plaquinha nas vagas vazias.
- Texto em inglês no Museu (as falas do Museu já são só em português).

## Decisões do construtor

- Tamanho das peças: comuns ~0,6 no expositor, ~0,4 no balcão; minichefe ~0,86; chefe ~1,15 (os de antes).
- Peças criadas todas na montagem e ligadas/desligadas (`SetActive`), para o contorno da banca (`_modelsToOutline`)
  nunca apontar para objeto destruído.
