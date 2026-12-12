# Brief: armas novas + kit pirata do barco (mod "Arquipélago Perdido", jogo How to Fish)

Leia antes: `blender/islands/BRIEF_COMMON.md` (seções "Ferramentas e regras" e "Estilo do jogo" valem aqui também)
e `blender/htflib.py` inteiro. NÃO edite htflib.py. Nada no C:, sem git, sem instalar nada.
Referência visual do estilo do jogo: `build/previews/ref_fish.png` e `build/previews/ref_boat.png`
(low poly facetado, cores chapadas da paleta, formas gordinhas e legíveis).

Cada arma é um modelo ESTÁTICO (sem ossos) que o plugin prende na mão do jogador no lugar da arma original
(as animações de atirar/recarregar da arma base continuam). Peças móveis: faça como objetos separados, com nome
indicado abaixo, que o plugin pode animar; o resto pode ser um objeto só.

## Referencial das armas (obrigatório)
- Metros. Origem (0,0,0) = ponto onde a mão direita segura (centro do punho/cabo).
- +Y Blender = para frente (cano / ponta da lâmina), +Z = para cima. Simétrica em X quando fizer sentido.
- Exporte com `htflib.export_model(path, objects=[...])` (axis padrão "world").
- Marcadores: `M_muzzle` na boca do cano (armas de fogo) ou `M_tip` na ponta (corpo a corpo). `M_left_hand` onde a
  mão esquerda apoiaria (armas de duas mãos).
- `htf_mat="default"` (ou "glow" para partes que brilham), `htf_col="none"` em tudo.
- Orçamento: 300–1500 triângulos por arma. Faces chapadas, chanfros, nada de detalhe minúsculo.

## Armas (arquivo de saída `assets/models/weapon_<id>.htfm`, script `blender/weapons/weapons.py` com uma função por arma)
1. `tridente` — Tridente de Coral (corpo a corpo, ~1.5 m): cabo de madeira clara enrolado com corda, três pontas
   de coral rosa/laranja com farpas, uma pérola azul `glow` na junção. Segurado a 1/3 do cabo (origem lá).
2. `espada_peixe` — Peixe-Espada Congelado (corpo a corpo, ~1.2 m): um peixe-espada inteiro congelado num bloco
   de gelo azul-claro facetado, o "bico" do peixe é a lâmina; cabo = rabo do peixe enrolado em pano. Pedacinhos de
   gelo `glow` ciano claro. Engraçado e bonito.
3. `arpao` — Arpão (arma de fogo, ~1.3 m): arma de arpão de mergulho/baleeiro, coronha de madeira, cano de metal,
   arpão farpado visível na frente (objeto separado `harpoon_bolt`, o plugin esconde quando dispara), carretel de corda.
4. `escopeta_glacial` — Escopeta Glacial (~1.0 m): espingarda de cano duplo com coronha de madeira escura,
   canos cobertos de gelo/cristais azuis `glow`, gelo escorrendo. Peça separada `barrels` (canos+telha) se possível.
5. `garrucha` — Garrucha Pirata (~0.45 m): pistola de pederneira pirata, cabo curvo de madeira com aplicações de
   latão dourado, cano de boca de sino, cão (`hammer`, objeto separado). Caveirinha gravada no cabo.
6. `canhao_mao` — Canhão de Mão (~1.1 m, absurdo e divertido): um canhão de navio de ferro escuro em miniatura com
   alças de madeira e um pavio aceso na traseira (ponta do pavio `glow` laranja), aros de latão. Apoiado no ombro:
   origem no punho de baixo.

## Kit Pirata do barco (`assets/models/boat_pirata.htfm`, script `blender/weapons/boat_pirata.py`)
É um "visual" que aparece no barco do jogador quando ele compra o motor nível 4. O barco original do jogo
(veja `build/previews/ref_boat.png`, o primeiro, "Boat2") tem, no espaço da malha: comprimento X de -4.1 a +4.1
(PROA = -X, POPA = +X, onde fica o motor de popa), largura Y -1.6 a +1.6, fundo z≈-0.1, borda do casco z≈1.1.
A malha original pode ser carregada com `htflib.BoneRef` não — use o script `blender/view_ref.py` como exemplo de
como ler `blender/ref/Boat2.json` (v/t/uv em espaço de malha Unity; Blender = (x, -y, z)) para ter o casco original
como fantasma de alinhamento.
- Modele SOBRE o casco original (o casco original continua lá; o kit envolve/adiciona): costado de galeão por
  fora (pranchas escuras, faixa dourada, janelinhas de popa), castelo de popa baixo na traseira (sem atrapalhar
  o motor em x≈+4.1), carranca de sereia/caveira na proa, um mastro central (~6 m) com vela quadrada branca
  remendada e bandeira pirata no topo (vela e bandeira: objetos separados `sail` e `flag` com `htf_mat="windy"`),
  lanternas `glow` na popa, dois canhõezinhos decorativos nas laterais.
- O jogador anda dentro do barco: NÃO coloque nada no interior entre z 0.3 e 2.2 exceto o mastro (raio ≤ 0.15 m,
  em x≈-0.5). Mantenha tudo dentro de |y| ≤ 2.0.
- Exporte com `axis="mesh"`: `htflib.export_model(path, objects=[...], axis="mesh")`. Modele no Blender com
  X = comprimento (proa em -X), Z = para cima, Y = largura.

## Prévias (sneak peek para o usuário — capriche)
- `build/previews/weapons.png`: todas as 6 armas lado a lado, deitadas/de perfil, fundo neutro, bem enquadradas
  (pode usar `htflib.render_preview(..., water=False)` com a câmera de lado).
- `build/previews/boat_pirata.png`: o barco com o kit (casco original como fantasma incluído na imagem, no mar).
- Rode, OLHE as imagens e itere até ficar bonito. No fim imprima um resumo (triângulos por modelo, marcadores).
