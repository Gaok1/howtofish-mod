# Brief: peixes novos das ilhas — mod "Arquipélago Perdido" (How to Fish)

Design aprovado: `docs/superpowers/specs/2026-12-14-peixes-ilhas-design.md` (elenco, papéis, peixe base, ideia
visual). Leia antes de começar. Este brief diz **como** modelar.

## O padrão é o pinguim, não os peixes atuais do mod

O dono do mod achou o pinguim da Geleira (`blender/critters/pinguim.py`, prévia em
`build/previews/critter_pinguim.png`) muito bem modelado, e os peixes atuais com cara de IA genérica. Os 18 peixes
novos têm de chegar no nível do pinguim. Leia o `pinguim.py` inteiro antes de começar: o método é o que importa.

O que faz o pinguim funcionar:
1. **Referência de verdade.** Antes da malha, o autor estudou o bicho real e anotou o que o distingue ("testa baixa,
   nuca quase reta, peito bem alto"; "ombro embutido, bordo de ataque longo, ponta curvada para trás"). Faça o mesmo
   para cada peixe: escreva no topo do script de 3 a 6 traços que tornam a espécie reconhecível (boca, olho, onde a
   nadadeira nasce, perfil da testa, pedúnculo da cauda) e modele esses traços.
2. **Corpo por seções medidas, à mão.** Tabelas de seções transversais em metros (`section_mesh`), com frente/costas
   e barriga/dorso **diferentes** (nada de elipse simétrica), mais anéis onde a silhueta muda (cabeça, opérculo,
   pedúnculo) e menos onde é reta.
3. **A cor segue a malha.** O peito branco do pinguim é escolhido por índice de face, e a malha foi feita com
   "quatro painéis de cada lado da divisão, para não formar degraus". Planeje os anéis para que faixas, manchas e
   a linha barriga/dorso caiam em arestas. Nada de cor por faixa de coordenada cortando faces no meio.
4. **Cada peça tem forma.** O bico do pinguim são duas mandíbulas com um friso salmão entre elas; o pé tem palma,
   membrana e unhas. Nos peixes: boca com lábios/mandíbula próprios, opérculo, nadadeiras com contorno desenhado
   (bordo de ataque, raios, recorte), espessura e encaixe no corpo, sem triângulo chapado espetado.
5. **Facetado de brinquedo, no orçamento do jogo.** Low poly com faces chapadas da paleta (`htflib.uv_for`). Mire
   0,7 a 1,5 vez os triângulos do peixe base do jogo (veja `blender/ref/_index.json`, campo `tris`).
6. **Iteração olhando.** O pinguim foi refeito até ficar fofo e legível. Gere a folha (`P.sheet`), **abra o PNG com
   o Read**, escreva o que está errado, corrija. No mínimo 3 rodadas por peixe. Pergunta final de cada peixe: "posto
   no jogo ao lado do peixe base, parece feito pelo mesmo artista? A silhueta em preto já diz que bicho é?"

### Proibido (é o que deixou os peixes atuais com cara de slop)
- Usar `fishgen.py` ou `creatures.py` para os peixes novos (o corpo-torpedo de 10 lados é o mesmo para tudo).
- Nadadeira = triângulo/losango plano espetado; espinho = cone solto; dente = palito flutuando.
- Listras por faixa de coordenada; pintinhas de cubo espalhadas.
- Olho de icosfera colada (use `P.eye`, que assenta o aro do pinguim na superfície; olho pequeno como os do jogo,
  grande só se for traço da espécie).
- Drip genérico de óculos escuros + corrente de ouro (veja abaixo).

## Drip (versão "estilosa", `_drip`): uma piada por espécie

No jogo, o "Drip" de cada peixe é uma **piada visual própria da espécie**, não um acessório genérico. Medido nos
assets: o Gar-drip é um carrinho com rodas, o Pike-drip é uma bicicleta (guidão e banco), o Clownfish-drip tem
peruca e nariz de palhaço, o Bass-drip carrega um subwoofer no flanco, o Stonefish-drip é uma pedra de verdade, o
Halibut-drip é coberto de olhos, o Cod-drip usa cachecol, a Piranha-drip é albina. Para ver:
`blender --background --factory-startup --python blender/view_ref.py -- saida.png GarDrip PikeDrip ClownfishDrip`.

Cada peixe novo ganha o seu drip com o mesmo cuidado do normal, ligado ao tema do peixe/ilha. Sugestões (troque se
tiver ideia melhor e diga por quê no handoff): estrela → faixa ninja na testa; coral deformado → castelinho de aquário
nas costas; peixe-pedra-de-coral → caranguejo-ermitão morando nas costas; dragão-folhado → dragão de ano-novo chinês
(bigodes, chifres, crina); patinador → jogador de hóquei (capacete e taco); bacalhau-do-ártico → gorro de lã com
pompom; salvelino → bandeja de supermercado com filme plástico e etiqueta; linguado-polar → snowboard com
fixações; peixe-lobo → touca e óculos da vovó (Chapeuzinho); lanterna-ártico → pisca-pisca de Natal enrolado;
truta-de-cristal → lustre de cristal; baiacu-mina → bomba de desenho com pavio aceso; peixe-na-garrafa → navio na
garrafa com o peixe de capitão; linguado-remendado → bandeira pirata no mastro; bacalhau-zumbi → Frankenstein
(parafusos e cicatriz costurada); lanterna-abissal → abajur de sala com cúpula franjada; enguia-corrente → enrolada
numa âncora inteira; peixe-fantasma → fantasma de lençol com dois furos.

O drip usa o mesmo peixe base e os mesmos ossos: o corpo continua no lugar, a piada vai presa nele.

## Técnica

Kit comum: `blender/peixes/plib.py` (ferramentas do pinguim adaptadas, olho, exportação com ossos, folha de
comparação). Leia-o. **Não edite** `plib.py`, `htflib.py`, `fishgen.py`, `creatures.py` (outros agentes usam em
paralelo); se precisar de outro helper, escreva no seu script. Se achar bug no kit, contorne e anote no handoff.

- Um script por espécie: `blender/peixes/<id>.py`. Ele monta o normal e o drip, exporta os dois e gera a folha.
  Rodar da raiz do repo: `blender --background --factory-startup --python-exit-code 1 --python blender/peixes/<id>.py`.
  Comece o script com `import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P`.
- Referencial: Blender X = comprimento, **cabeça em -X**, Z para cima, Y largura, metros. Tamanho: o do peixe base
  (`length=None`) salvo motivo forte (anote).
- Saídas: `assets/models/fish_<id>.htfm` e `fish_<id>_drip.htfm` (`P.export`), folha
  `build/previews/peixes/<id>.png` (`P.sheet([id])`: base do jogo em cima, novo e drip embaixo, perfil / 3/4 / cima,
  tamanho real).
- **Ossos:** os peixes base têm 2 ossos (`Bone`, `Bone.001`) e cada vértice novo copia o peso do vértice mais
  próximo do base. Então o corpo novo tem de ocupar **o mesmo trecho em X** que o base (cabeça onde está a cabeça,
  pedúnculo onde está o pedúnculo), senão dobra no lugar errado ao se debater. Use `P.measure(base)` e
  `P.ghost(base)` para alinhar; a forma em si é sua.
- **Bases rígidas (sem ossos):** `SeaUrchin` (estrela) e `DripFish` (patinador) são MeshFilter no jogo. O
  `P.export` detecta e exporta sem pesos. O Dripper do jogo é um peixe **de tênis**: `ShoeL`/`ShoeR` são peças
  separadas (refs `ShoeL.json`/`ShoeR.json`, com `chain` = transforms do prefab). O patinador troca o tênis por
  **patins de gelo**: exporte `parts={"patim_e": [...], "patim_d": [...]}` no espaço dos sapatos. O lado C# dessas
  duas ainda não existe (fica com o builder); você só entrega os modelos e anota no handoff o que o C# precisa.
- Materiais: `default`; `glow` (parte `<id>_glow`, a cor acende: pontos da lanterna, isca, contorno do fantasma);
  `glass` (parte `<id>_glass`, translúcido: gelo da truta, garrafa, corpo do fantasma). Prévia renderiza tudo opaco.
- Baiacu-Mina: no jogo ele incha até virar mina. Modele o baiacu normal e ponha os chifres/rebites da mina numa
  parte própria `parts={"baiacu_mina_mina": [...]}`, que o C# mostra ao inflar. Anote a escala de inflar sugerida.
- Cores da paleta do jogo (`blender/palette.png`): confira na prévia se a cor não caiu num tom vizinho estranho.
- Nada de git, nada no `C:`, não instale nada. Blender 5.1.1 já está no PATH.

## Ordem de trabalho e entrega
Um peixe por vez até o fim (normal + drip + 3 rodadas de folha) antes do próximo. Se o tempo apertar, entregue
menos peixes prontos em vez de todos pela metade, e diga quais faltaram.

Handoff: `~/tmp/claude/howtofish-design-audit/peixes/<grupo>.md` com, por peixe: arquivos, triângulos por parte,
traços da espécie que você modelou, a piada do drip, notas para o C# (partes, glow/glass, comportamento), e a sua
autocrítica honesta (o que ainda não está no nível do pinguim). Responda no fim com o caminho do handoff e das folhas.
