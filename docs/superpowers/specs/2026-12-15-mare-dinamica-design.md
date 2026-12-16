# Maré Invertida dinâmica

Revisão da expansão de domínio da Arena, combinada em conversa em 15/12/2026. Substitui as seções "O momento da expansão" e o critério visual de `2026-12-13-mare-invertida-design.md`. O resto daquele desenho (convés, plateia, fluxo da rodada, regras, recuperação) continua valendo.

## Por quê

Hoje a abertura e a ruptura são uma janela na tela: uma segunda câmera parada no lugar do convés e um círculo que cresce num `RawImage` em tela cheia (`Arena.Tide.cs`). O corpo continua na ilha e anda, mas a imagem por cima não acompanha nem o olhar nem o passo. O jogador sente que está travado vendo um print. O usuário quer uma transformação de cenário com efeito especial: dinâmica, mexendo com o mapa e com os objetos em volta, com todo mundo livre para andar e olhar.

Referência pedida: a expansão de domínio do Gojo, em que o criador invoca uma sombra que envolve o mundo em volta e transforma o lugar ao mesmo tempo. O criador abre a arena com uma luz envolvente, rápida e cheia de efeitos.

## Referências

- Domínio com barreira (Gojo e Jogo, JJK ep. 7): a barreira escura nasce do criador e fecha todos dentro, e o interior já é o domínio.
- Santuário Malevolente (Sukuna): o domínio é pintado por cima do cenário real, e o que está no raio é destruído. Inspira a ilha se desfazendo antes de a barreira fechar.
- Jujutsu Shenanigans (Roblox): a esfera preta se expande em 1,25 s e engole quem está perto. Prova que o efeito pode ser rápido sem travar ninguém.
- Titanfall 2, *Effect and Cause*: duas versões da fase, uma sobre a outra, com teleporte entre elas. É o nosso convés a 320 m. A troca precisa ser instantânea e escondida.
- Doutor Estranho, dimensão espelhada: a cidade dobra em volta dos personagens. Inspira os objetos da ilha subindo e girando.

## Experiência

Cerca de 4 s do clique até o convés fechado. Todos continuam com movimento e câmera livres o tempo todo.

| Etapa | Onde | O que acontece |
| --- | --- | --- |
| Invocação, 0 a 0,6 s | ilha | Luz explode em volta do criador: coluna ciano, raios, selo no chão, fagulhas e anel de choque. O mundo escurece (sol e névoa puxam para azul-escuro). Gotas sobem. Todos veem de onde vem. |
| Sombra, 0,6 a cerca de 2,2 s | ilha | A barreira escura se espalha a partir do criador. No chão, a mancha preta acompanha o relevo. A cúpula sobe com veios de luz. Dentro dela a ilha já muda: a água sobe do chão, objetos próximos se soltam e sobem girando, e o casco aparece invertido. A frente ajusta a velocidade para alcançar até o jogador mais distante. |
| Engolido | ilha → convés | Quando a frente alcança alguém, o servidor o teleporta para o convés. O cliente cobre a troca com um clarão ciano-branco curto (no máximo 0,6 s), seguido de bolhas em volta da câmera. A direção do olhar é mantida. |
| Domínio se abre, cerca de 2 s | convés | O convés chega coberto pela mesma barreira escura, que racha em painéis e revela o oceano invertido. Tábuas e destroços emergem em anéis a partir do centro, a arquibancada sobe por setores, um redemoinho de água sobe pela borda e a baleia passa. Depois vem a contagem normal. |
| Ruptura | convés → ilha | O teto racha em 3D, estilhaços caem em volta, a água invade o convés. Clarão, retorno à origem. Na ilha a sombra recua para o ponto do criador, a água escoa e os objetos caem de volta no lugar. |

## Decisões tomadas na conversa

- A transformação é de cenário, com efeitos 3D no mundo. Não sobra nenhuma imagem parada em tela cheia. O clarão do teleporte dura no máximo 0,6 s.
- O jogador não ganha ação nova durante a expansão. Só fica livre para andar e olhar.
- O convés continua isolado a 320 m acima da origem, porque o piso tem de ser igual em qualquer ilha.

## Abordagens

1. **Sombra no mundo e teleporte escondido no clarão (escolhida).** Os efeitos da ilha e do convés são malhas e luzes reais. A troca de lugar acontece no instante em que a frente passa por cada jogador. Usa apenas os shaders do URP que o jogo já tem.
2. **Domínio no próprio lugar, sem barreira, como o Sukuna.** Monta o convés na ilha. Foi descartada porque árvores, casas e relevo furam o convés, os colisores da ilha interferem na luta e o piso mudaria de ilha para ilha.
3. **Janela de tela que acompanha a câmera.** Uma segunda câmera copiaria o movimento da principal. É a mais barata, mas continua sendo uma tela e não transforma o cenário. Descartada.

Recorte por pixel (máscara esférica de shader) ficou de fora: o mod só usa `Universal Render Pipeline/Lit`, `Unlit` e materiais do próprio jogo.

## Partes

### Servidor (`Arena.Domain.cs`)
- `OpenTime` passa para 2,4 s. O servidor calcula `reach` como a maior distância horizontal entre a origem e quem está na sala, mais 4 m e no mínimo 30 m, e manda no estado.
- A frente tem raio `reach * SmoothStep(0, 1, (t - 0,6) / 1,6)`. Cada jogador é teleportado quando a frente passa por ele. Quem sobrar vai no fim da abertura.
- O teleporte mantém o olhar do jogador (yaw da câmera) em vez de virá-lo para o centro.
- A ruptura passa para 2,6 s. O retorno continua no fim dela.

### Cliente, ilha (`Arena.Sombra.cs`, novo)
- Raiz própria de efeitos com relógio próprio. Ela continua viva por cerca de 1,6 s depois da volta para fazer o recuo.
- Malha de chão gerada em código: anéis polares sobre um mapa de alturas amostrado por raycast uma vez na preparação, com borda irregular de tentáculos.
- Cúpula `fx_mare_barreira` escalada com a frente, além de anel de choque, invocação, água subindo (`fx_mare_cheia`) e gotas.
- Objetos que sobem: só cópias visuais. Pega renderers soltos perto da origem (sem jogadores, barco, itens de mão, terreno ou peças maiores que 9 m, e sem malhas de *static batch*), esconde o original, faz a cópia subir girando e no fim religa o original. Nada muda em colisor, posição de rede ou save. No máximo 48 objetos.
- Escurecimento: luz direcional e névoa interpoladas e restauradas, no padrão da nevasca da Coruja (`OwlFx`).

### Cliente, convés (`Arena.Tide.cs`)
- Sai `TideWindow`, a segunda câmera e o `RenderTexture`.
- Na chegada: a barreira em volta do convés se abre em painéis, o tabuado e a plateia são divididos em anéis e setores (em código, pelo centroide de cada triângulo) e sobem escalonados. Colisores (`01_Conves`, `05_Destrocos`, `01_Galeria`, `02_Parapeitos`) não se movem, só o visual. Redemoinho `fx_mare_redemoinho` na borda.
- O clarão é uma `Image` de UI que aparece quando a frente chega ao jogador local e some quando ele já está no destino.

### Arte (Codex, só modelagem e efeitos)
Brief em `blender/props/BRIEF_mare_dinamica.md`, roteiro `blender/props/mare_dinamica.py`, prévia `build/previews/mare_dinamica.png`.

| Arquivo | Uso |
| --- | --- |
| `fx_mare_invocacao` | coluna de luz, raios, selo de chão e fagulhas do criador |
| `fx_mare_choque` | anel de choque no chão, raio nominal 1 m |
| `fx_mare_barreira` | cúpula escura em painéis separados com veios de luz, raio nominal 1 m |
| `fx_mare_cheia` | superfície de água alagando, raio nominal 1 m |
| `fx_mare_bolhas` | bolhas para o engolimento e para a água da ilha |
| `fx_mare_redemoinho` | espiral de água subindo em volta do convés |

## Fora do escopo

- Selo de mão ou pose do criador: exige animar o boneco do jogador.
- Mudanças em regras, carteira, pote ou plateia.

## Para quem implementa

Curvas, cores exatas, número de painéis e anéis, sons (reusar `mare_abertura` e `mare_ruptura`), quantos objetos sobem, e o ajuste fino dos tempos dentro do total de cerca de 4 s.

## Como validar

- Prévia solo no Recife: fotos no meio da sombra (ilha e cúpula juntas), no clarão, no convés abrindo e na ruptura. Andar e girar a câmera durante tudo, e conferir que a posição e a vista mudam.
- Depois da prévia: objetos da ilha de volta, luz e névoa iguais às de antes, sem cópia sobrando, carteira igual.
- Repetir numa ilha do jogo base e registrar quantos objetos subiram.
