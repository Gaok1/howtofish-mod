# Maré Invertida

Desenho da expansão de domínio da Arena de Arquipélago Perdido, aprovado em conversa em 13/12/2026.

## Experiência

Quando o criador inicia a luta, a ilha cede lugar a um convés de 48 m de diâmetro sob um oceano invertido. A sala inteira presencia a transformação. Entram de dois a oito lutadores. As oito vagas da sala incluem quem assiste. No duelo, a primeira derrota desfaz o domínio. Com mais gente, cada eliminado vai para a arquibancada até sobrar o vencedor.

O domínio ocupa uma área isolada na mesma cena da ilha. Assim o piso, as posições e as coberturas são os mesmos em qualquer partida. O jogador vê uma substituição contínua do espaço, sem carregar outra ilha.

## O momento da expansão

1. **Suspensão.** O ruído do mar se apaga, gotas param no ar e sobem. Um anel luminoso nasce nos pés do criador. A câmera mantém a direção em que cada jogador olhava.
2. **Avanço.** A borda do anel atravessa o cenário. À frente ainda há praia. Atrás dela, as tábuas do convés já ocupam o chão. Durante a passagem, um casco cenográfico aparece metade na água e metade de cabeça para baixo no céu. Usar um casco próprio preserva a embarcação real da partida.
3. **Fechamento.** O horizonte se curva e o oceano cobre o céu. Uma sombra gigantesca cruza a água acima da arquibancada. O impacto grave marca o fechamento. As partículas se dissipam antes da contagem e o ambiente permanece claro para a luta.
4. **Ruptura.** Assim que a rodada se decide, o combate para. O teto de água racha e cada jogador vê pelas frestas o seu lugar de origem. A água despenca, o som da ilha volta e aparece o resultado. Na prévia, a ruptura acontece ao sair e não há vencedor.

O critério visual principal é conseguir pausar a passagem e identificar a ilha e o domínio juntos, separados pela borda que avança. Mesmo quem está longe do criador vê a borda chegar da direção dele. Comprimir a distância visual para a frente alcançar todos na mesma janela de tempo. A transição deve continuar visível de costas para o criador. Um corte para preto perderia esse efeito.

A referência de [Gojo contra Jogo](https://www.youtube.com/watch?v=c9oj5AdfsR4) orienta a troca de um espaço pelo outro. A [paisagem de Dagon](https://www.crunchyroll.com/news/features/2023/11/6/recap-jujutsu-kaisen-shibuya-incident-arc-episode-15) inspira a escala do ambiente marinho. A direção de arte usa madeira, ferragens, cordas, destroços e fauna do arquipélago.

## Convés e plateia

O disco tem raio de 24 m, oito posições de partida distribuídas ao redor e cobertura simétrica de destroços. Distribuir os inscritos de forma equilibrada, voltados para dentro. No duelo, usar pontos opostos mais próximos do centro. Manter o piso e os obstáculos idênticos para todos. A borda visível indica o limite da luta.

A arquibancada elevada circunda o convés. Espectadores podem andar por ela e olhar a luta. A separação física impede descer ou bloquear a visão dos lutadores. O servidor também impede dano, colisões, empurrões, uso de itens, poderes e interações que afetem a luta em qualquer sentido. Projéteis e efeitos anteriores à entrada ou ao nocaute perdem a capacidade de interferir. Entrar tarde ou reconectar durante a rodada dá acesso à plateia, sem cobrança nem direito de voltar à disputa.

## Fluxo da rodada

| Etapa | Comportamento |
| --- | --- |
| Fila | Em Pausa → Arena, o criador define a entrada. Só os inscritos pagam. Sair da fila devolve a entrada. O domínio ainda não aparece e o terreno local não limita o tamanho. |
| Preparação | O criador inicia com pelo menos dois inscritos. O servidor fecha a lista, registra a origem de cada pessoa e distribui papéis. Cada cliente prepara a área isolada e confirma que o piso está pronto. |
| Expansão | O servidor sincroniza o início da onda. Durante a passagem, os inscritos vão para o convés e os demais para a arquibancada. A proteção começa antes da transferência. |
| Contagem | Com todos prontos e posicionados, os lutadores têm vida cheia e cinco segundos protegidos. O painel indica vivos, pote e tempo. |
| Luta | Só lutadores ativos podem se enfrentar. O servidor converte uma derrota em nocaute antes da morte normal, sem criar um corpo nem abrir a tela de renascimento. Desistir, desconectar ou ficar mais de quatro segundos fora do limite também elimina. |
| Resultado | O último sobrevivente leva o pote. Aos três minutos, os sobreviventes dividem. Se todos caírem juntos, manter a regra existente de dividir entre os últimos eliminados numa janela de meio segundo. O servidor liquida o pote uma única vez. |
| Retorno | A ruptura acompanha a volta de cada pessoa à posição e orientação anteriores. Restaurar estado de exploração, câmera, áudio, iluminação e controles. Remover o cenário depois de todos saírem dele. |

Quem entrou durante a luta usa como origem o ponto seguro de entrada na ilha. Para uma origem que deixou de ser válida, usar o barco na posição atual ou o ponto seguro da ilha. Evitar gravar coordenadas do domínio no salvamento.

## Responsabilidades e falhas

- **Servidor e rede.** Manter as inscrições e o pote em `Arena.cs` e `PersonalWallet`. Identificar cada rodada e sincronizar fase, instante da transição, centro, papéis, posições e resultado via FishNet. Ignorar confirmações de rodadas antigas. Participantes atrasados recebem a fase vigente sem reiniciar a animação dos demais.
- **Ambiente.** Construir o convés, as colisões e a arquibancada com a mesma geometria em todas as instâncias. Separar a montagem física da transição visual. Preparar a vista do destino antes de revelar a nova área e compor as duas vistas pela fronteira de expansão. Liberar os recursos temporários ao concluir ou interromper a transição.
- **Cliente.** `Arena.Client.cs` apresenta fila, prévia, papel, contagem e resultado em português e inglês. O cliente restringe controles da plateia e o servidor valida os efeitos. A prévia e a rodada usam o mesmo cenário e a mesma sequência visual.
- **Recuperação.** Se faltar confirmação dentro do prazo de abertura ou restarem menos de dois lutadores antes da luta, cancelar e devolver as entradas. Preservar o cancelamento autorizado, a devolução ao trocar de ilha e o encerramento do servidor. Após o pagamento, uma falha visual só exige limpeza e retorno. Se o criador for eliminado durante a luta, a rodada continua com os demais. Desconexão e reconexão não podem duplicar pagamentos nem inscrições.

## Prévia dentro do mod

Com a sala vazia exceto pelo próprio jogador e sem rodada ativa, Pausa → Arena → **Ver expansão** abre a experiência solo. O jogador pode explorar o convés, alternar entre convés e arquibancada e escolher **Desfazer domínio**. A prévia dispensa aposta, adversário, placar, premiação e contagem de combate. Se outra pessoa entrar na sala, encerrar a prévia com retorno seguro. A partida normal continua exigindo pelo menos dois lutadores.

## Como validar

- **Prévia solo.** Registrar no jogo a praia e o convés coexistindo, o casco invertido, o fechamento, a visão da plateia e as frestas na saída. Repetir a prévia e conferir carteira, som, câmera e posição antes e depois.
- **Duelo.** Começar em terreno pequeno e depois em outra ilha. Conferir o mesmo piso de 48 m, a proteção inicial, a vitória na primeira derrota, a entrega única do pote e o retorno de ambos.
- **Sala cheia.** Testar oito lutadores e depois seis com dois espectadores. Conferir posições livres, visão das arquibancadas e transferência imediata após nocaute. Tentar interferir em ambas as direções, inclusive com efeitos já ativos.
- **Rede.** Testar um jogador distante, outro no barco, chegada tardia, queda do criador, reconexão, carregamento incompleto e troca de ilha. Conferir a origem de cada pessoa e a ausência de cenário residual.
- **Resultado.** Simular desistência, empate simultâneo, tempo esgotado, cancelamento e fechamento do servidor. Comparar saldos totais antes e depois. Distinguir testes simulados de sessões reais no relato de validação.
