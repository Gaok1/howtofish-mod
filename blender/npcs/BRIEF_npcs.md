# Brief: NPCs das ilhas (mod "Arquipélago Perdido", jogo How to Fish)

Leia antes: `blender/islands/BRIEF_COMMON.md` (seções "Ferramentas e regras" e "Estilo do jogo") e `blender/htflib.py`
inteiro. NÃO edite htflib.py (outros agentes usam ao mesmo tempo). Nada no C:, sem git, sem instalar nada.
Referência visual: `build/previews/ref_fish.png`, `ref_boat.png` e as malhas do jogo em `blender/ref/*.json`
(`Character.json`, `CharacterHead.json`, `Shopkeeper.json`, `Sailor.json`, `Strawhat.json`, `Beard.json`,
`SailorHat.json`, `LighthouseKeeper.json`…). Para ver uma ref no Blender, siga `blender/view_ref.py`.

## Como o plugin usa o modelo
O plugin clona um NPC do jogo (mesmo esqueleto, mesmas animações de idle/falar/acenar) e TROCA todas as malhas
dele pela sua. Logo o modelo inteiro precisa estar **skinado no esqueleto do boneco do jogo**:

- Ossos (índices = ordem em `blender/ref/Character.json` → `"bones"`):
  `0 Body, 1 Head, 2 Eye_L, 3 Eye_R, 4 MouthUpper, 5 MouthLower, 6 ArmUpper_L, 7 ArmLower_L, 8 Hand_L,
   9 ArmUpper_R, 10 ArmLower_R, 11 Hand_R, 12 LegUpper_L, 13 LegLower_L, 14 Foot_L, 15 LegUpper_R, 16 LegLower_R, 17 Foot_R`
- `bindposes` estão no mesmo JSON (16 floats, linha a linha, matriz mundo→osso). A posição de cada osso no espaço
  da malha = translação da inversa do bindpose. Calcule e use para posicionar ombro, cotovelo, pescoço, boca etc.
- Espaço da malha (Unity) do Character: Z para cima (pés z≈0, topo ≈1.37 m), braços abertos em **T-pose** ao
  longo de X (±0.6 m), profundidade Y pequena. Exporte com `htflib.export_model(path, objects=[...], axis="mesh")`
  (Blender (x,y,z) → malha (x,-y,z)); confirme a frente do boneco comparando com a ref (rosto/barba do jogo).
- Cada parte exportada precisa de `bw` (8 valores por vértice: 4 índices de osso + 4 pesos). Duas formas:
  1. roupa/corpo humano colado ao corpo original: `htflib.BoneRef("blender/ref/Character.json")` passado em
     `export_model(..., bone_ref=ref)` (copia pesos do vértice original mais próximo);
  2. partes rígidas (olho, boca, garra, chapéu, nadadeira, rabo): peso 1 num osso só. Faça um helper no SEU
     script que exporta a parte e preenche `bw` com `[osso,0,0,0, 1,0,0,0]` por vértice (ex.: propriedade
     custom `htf_bone="Head"` no objeto e pós-processamento do dict retornado/gravado). Pode misturar as duas.
- Olhos: geometria dos olhos nos ossos `Eye_L`/`Eye_R` (o jogo pisca escalando esses ossos). Boca: lábio/bico de
  cima em `MouthUpper`, de baixo em `MouthLower` (o jogo abre a boca quando o NPC fala). Chapéu, cabelo e barba em `Head`.
- Material: `htf_mat="default"` (ou `"glow"` para pouquíssimos detalhes que brilham), `htf_col="none"` em tudo.
- Orçamento: 1500–4000 triângulos por NPC. Estilo do jogo: chanfrado, gordinho, cores chapadas da paleta (`uv_for`).
- Tamanho: humano com a mesma altura do boneco do jogo (±10%). Bichos podem ser um pouco maiores/menores, mas
  mantenha ombros/braços perto das posições dos ossos de braço, senão a animação deforma.

## Elenco (arquivo de saída `assets/models/npc_<id>.htfm`)
Humanos (missões) — corpo humano no estilo dos bonecos do jogo (cabeça grande, olhos de ponto, sem nariz grande),
roupa, chapéu e acessórios próprios:
1. `pescadora` (Recife Coral): pescadora bronzeada, chapéu de palha largo com fita coral, regata listrada
   azul/branca, bermuda, colar de conchas, pulseira. Simpática.
2. `velho_gelo` (Geleira do Norte): velho de barba branca enorme, gorro de pele com protetor de orelha, casaco de
   pele grosso com gola peluda, luvas, botas. Bochechas vermelhas.
3. `capitao_caveira` (Cemitério de Navios): capitão pirata caveira — crânio branco-osso, tapa-olho, chapéu
   tricórnio preto com caveirinha dourada, casaca vermelha desbotada com botões dourados, uma luzinha `glow`
   verde no olho vazio.

Bichos (compradores de peixe) — mesmos ossos, mas anatomia de bicho mapeada nos ossos:
4. `siri` (Recife): siri gigante em pé, carapaça laranja, garras enormes (garra = `Hand_*`, braço = `Arm*`),
   olhos em pedúnculo (`Eye_*`), boca/mandíbula (`Mouth*`), avental branco de vendedor, patinhas nas pernas.
5. `pinguim` (Geleira): pinguim comerciante gordinho, cachecol listrado vermelho, nadadeiras nos braços, bico
   em duas partes (`MouthUpper`/`MouthLower`), pés laranja (`Foot_*`).
6. `papagaio` (Cemitério): papagaio fantasma azulado e meio translúcido no visual (tons azul-claro/ciano, alguns
   detalhes `glow`), asas nos braços, bico curvo em duas partes, chapeuzinho pirata, perninhas finas.

## Prévias (o usuário pediu foto dos modelos juntos, de 3 ângulos — economize fotos)
- `build/previews/qa_npcs.png`: todos os NPCs feitos por você lado a lado, com o boneco original do jogo
  (`Character.json` + `CharacterHead.json`) como referência de escala, em 3 linhas: frente, 3/4 e perfil.
  Fundo neutro, bem enquadrado. Veja `blender/qa_sheet.py` como exemplo (câmera ortográfica Workbench).
- Rode, OLHE as imagens (Read no PNG) e itere até ficar bonito e legível no estilo do jogo.
- Valide no fim: todo vértice tem `bw` com pesos somando 1 e índices 0–17; imprima triângulos por modelo.
- Script: `blender/npcs/<id>.py` ou um `blender/npcs/npcs.py` com uma função por NPC (ok compartilhar helpers no
  seu próprio arquivo `blender/npcs/npclib.py`, se você for o único agente editando ele — veja abaixo).
