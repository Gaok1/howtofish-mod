# Radar Náutico para How to Fish

O complemento usa o BepInEx. Ele lê os contatos do próprio radar, inclusive os que o Arquipélago Perdido adiciona. Com o Arquipélago Perdido, a carta só abre para quem tem um radar: o item Radar na mão ou na barra do inventário, guardado na mochila do mod que você carrega, a bordo do barco com o radar comprado ou dentro do avião do Hélio. Sem radar, M avisa no chat. M nunca dá dinheiro, nem no modo desenvolvedor.

## Controles

- **M** abre ou fecha a carta. **Esc** fecha sem abrir a pausa. Enquanto a carta está aberta, o tempo continua passando e o piloto deixa de acelerar.
- **Arraste com o botão esquerdo** para mover a carta e **gire a roda** para ajustar o zoom.
- **Clique no nome de uma ilha** na lista para ver o relevo. Na visão geral, também é possível clicar no desenho da ilha.
- **C** segue sua posição. **Home** volta ao arquipélago inteiro.
- **Botão direito** marca o destino. Clique de novo na marca ou use **Backspace** para apagar. O rumo parte do norte em sentido horário. A distância é em linha reta, sem desviar de obstáculos.
- A seta branca representa o jogador ou o barco; dentro do avião, ela vira o avião. A carta mantém o norte para cima. No radar pequeno, a orientação acompanha a câmera ou a proa.
- O avião do Hélio e o barco aparecem com ícone próprio, girando com o rumo, na carta e no radar pequeno. Os outros jogadores aparecem com o nome.
- Ao pilotar o barco ou o avião com um destino marcado, a seta amarela na borda do radar indica para que lado virar.

## Leitura da carta

Cada setor mede 500 m de lado. Os desenhos têm tamanho mínimo para continuar legíveis na visão geral. Amplie para ver a costa em escala e as alturas aproximadas em metros sobre o mar. O marcador usa as coordenadas do mundo. A visão geral encaixa o destino no centro da ilha ao clicar sobre ela.

O relevo das cinco ilhas originais e das três do mod foi medido a cada 0,5 m pelos colisores do terreno. O Arquipélago Perdido (1.3.0) troca o das três ilhas dele por uma medição nova, do mesmo jeito: a Geleira com a oficina do Hélio e a pista de gelo, o Recife e o Cemitério como estão hoje. Ampliando a Geleira, a oficina e a pista ganham nome. Algumas construções e pedras aparecem como elevações. Os nomes das ilhas iniciais são descritivos. As ilhotas temporárias são medidas durante o jogo. A carta e o destino são locais e não alteram o save.

## Instalação e manutenção

Com o BepInEx instalado, coloque apenas RadarNautico.dll na pasta BepInEx/plugins do jogo. Para remover o complemento, feche o jogo e retire essa DLL. Os outros mods não precisam ser alterados.

As texturas já estão incorporadas na DLL. O Arquipélago Perdido não mexe nela: a trava do M, os ícones e o relevo novo entram por fora, a partir do mod (`Islands/RadarCarta.cs`, `RadarRelevo.cs` e `RadarVeiculos.cs`; texturas em `art/radar`, geradas por `tools/radar_relevo.py` a partir da medição em jogo). Sem o Arquipélago Perdido, a carta se comporta como antes.

