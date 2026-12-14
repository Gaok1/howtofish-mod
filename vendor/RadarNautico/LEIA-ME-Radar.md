# Radar Náutico para How to Fish

O complemento usa o BepInEx. Ele lê os contatos do próprio radar, inclusive os que o Arquipélago Perdido adiciona. A carta também abre a pé, sem a chave do barco e sem precisar equipar um item. No modo desenvolvedor, M passa a abrir a carta em vez de dar dinheiro.

## Controles

- **M** abre ou fecha a carta. **Esc** fecha sem abrir a pausa. Enquanto a carta está aberta, o tempo continua passando e o piloto deixa de acelerar.
- **Arraste com o botão esquerdo** para mover a carta e **gire a roda** para ajustar o zoom.
- **Clique no nome de uma ilha** na lista para ver o relevo. Na visão geral, também é possível clicar no desenho da ilha.
- **C** segue sua posição. **Home** volta ao arquipélago inteiro.
- **Botão direito** marca o destino. Clique de novo na marca ou use **Backspace** para apagar. O rumo parte do norte em sentido horário. A distância é em linha reta, sem desviar de obstáculos.
- A seta branca representa o jogador ou o barco. A carta mantém o norte para cima. No radar pequeno, a orientação acompanha a câmera ou a proa.
- Ao pilotar com um destino marcado, a seta amarela na borda do radar indica para que lado virar.

## Leitura da carta

Cada setor mede 500 m de lado. Os desenhos têm tamanho mínimo para continuar legíveis na visão geral. Amplie para ver a costa em escala e as alturas aproximadas em metros sobre o mar. O marcador usa as coordenadas do mundo. A visão geral encaixa o destino no centro da ilha ao clicar sobre ela.

O relevo das cinco ilhas originais e das três do mod foi medido a cada 0,5 m pelos colisores do terreno. Algumas construções e pedras aparecem como elevações. Os nomes das ilhas iniciais são descritivos. As ilhotas temporárias são medidas durante o jogo. A carta e o destino são locais e não alteram o save.

## Instalação e manutenção

Com o BepInEx instalado, coloque apenas RadarNautico.dll na pasta BepInEx/plugins do jogo. Para remover o complemento, feche o jogo e retire essa DLL. Os outros mods não precisam ser alterados.

O projeto fica em RadarNautico na raiz do jogo. Compile com dotnet build RadarNautico -c Release. A DLL sai em RadarNautico/bin/Release. As texturas já estão incorporadas. Para regenerá-las a partir das medições de Survey, execute relief.py dentro dessa pasta com NumPy, SciPy e Pillow instalados.

