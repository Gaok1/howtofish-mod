# Brief: 3 peixes novos do Recife Coral (1.2.0)

Leia antes: `blender/islands/BRIEF_COMMON.md` (seções "Ferramentas e regras" e "Estilo do jogo"), `blender/htflib.py`,
`blender/fishgen.py` e `blender/creatures.py` inteiros. NÃO edite htflib.py nem fishgen.py. Nada no C:, sem git, sem
instalar nada. Seu único arquivo de código é `blender/creatures.py`: só ACRESCENTE funções e entradas. Não mude as
espécies que já existem, nem regenere os modelos delas.

## O que fazer
Acrescente 3 espécies no mesmo padrão de `sp_leao`, `sp_cirurgiao` e `sp_moreia`: um dict para o fishgen, com
`color(t, zr, part, c)` e `extras` se quiser. Depois inclua cada uma em `SPECIES` e em `FISH` (assim ganham a versão
`_drip`). Exporte só as 3:
`blender --background --factory-startup --python blender/creatures.py -- borboleta trombeta garoupa --preview build/previews/recife_novos.png`
(o Blender fica em `D:\tools\blender`).

Saída: `assets/models/fish_<id>.htfm` e `fish_<id>_drip.htfm`.

| id | nome | base (ref em `blender/ref/<base>.json`) | comprimento | ideia |
|---|---|---|---|---|
| `borboleta` | Peixe-borboleta | `Angelfish` | `ref_len("Angelfish") * 1.2` | corpo em disco, bem alto e achatado. Amarelo-ouro com faixa preta vertical no olho e um "falso olho" preto com borda branca perto da cauda. Focinho curto e pontudo, dorsal contínua |
| `trombeta` | Peixe-trombeta | `Gar` | `ref_len("Gar")` | corpo comprido e fino como tubo. Focinho em tubo longo (trombeta) com boquinha na ponta. Laranja-coral com faixas finas azuis/lilás e pintas escuras. Dorsal e anal pequenas lá atrás, perto da cauda arredondada |
| `garoupa` | Garoupa-coral | `Amberjack` | `ref_len("Amberjack")` | robusta, cabeça grande e boca larga, lábio inferior saliente. Vermelho-tomate com MUITAS pintas azul-elétrico pequenas. Cauda em leque reta, nadadeiras com borda azul. Parece o peixe "valioso" da ilha |

**Padrão de qualidade: o pinguim da Geleira** (`blender/critters/pinguim.py`, prévia `build/previews/critter_pinguim.png`),
que o usuário adorou. Abra os dois e siga o mesmo cuidado: chanfros, facetado de brinquedo, proporções fofas e
legíveis, detalhes que contam a espécie. Se o corpo gerado pelo fishgen ficar genérico demais, acrescente geometria própria
pelos `extras` (focinho em tubo, lábio, pintas em relevo, falso olho...). A exportação continua a de `make()` em
`creatures.py` (pesos de osso do peixe base via `bone_ref`), porque o jogo anima o peixe pelos ossos da base.

Regras do estilo: low poly e gordinho, como os peixes do jogo. Cores chapadas da paleta (o exportador acha o pixel mais
próximo). Silhuetas bem diferentes entre si e diferentes do Peixe-leão, do Cirurgião e da Moreia: dá pra reconhecer
cada um de longe, no chão. Na versão drip, use `F.drip_extras` como as outras espécies.

## Prévia
Olhe (Read) `build/previews/recife_novos.png` e repita até ficar bonito e legível. Compare também com a prévia das
espécies antigas do Recife (gere `leao cirurgiao moreia` com `--no-export --preview build/previews/recife_antigos.png`).

No fim, responda: arquivos gerados, triângulos de cada modelo e qualquer aviso do exportador.
