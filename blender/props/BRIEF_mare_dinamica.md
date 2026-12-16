# Brief: efeitos da Maré Invertida dinâmica (Arquipélago Perdido, How to Fish)

Você é o artista. Só modela e faz efeitos visuais. **Não escreva nem edite C#**. Outro agente (Claude) integra tudo
no jogo e anima as peças por código.

Leia antes, inteiros: `blender/htflib.py` e `blender/islands/BRIEF_COMMON.md` (só "Ferramentas e regras" e "Estilo do
jogo"), além de `docs/superpowers/specs/2026-12-15-mare-dinamica-design.md` (o porquê) e
`assets/art/mare_invertida/LEIA-ME.md` (a arte da Maré que já existe).
Para manter o estilo, olhe também os modelos atuais: rode um script seu que importe
`assets/models/fx_mare_onda.htfm`, `fx_mare_ruptura.htfm` e `mare_conves.htfm`, ou só leia o JSON deles.

## Regras desta máquina (valem mais que o BRIEF_COMMON)
- Linux. Blender 5.1 no PATH: `blender --background --factory-startup --python blender/props/mare_dinamica.py`.
  Raiz do projeto: `/home/gaok1/Pessoal/howtofish-mod`. Ignore os caminhos `D:\` e `C:` do BRIEF_COMMON.
- Não edite `htflib.py` nem nenhum arquivo fora da lista abaixo. Sem git. Não instale nada.
- Seus arquivos: `blender/props/mare_dinamica.py` (e um `mare_dinamica_lib.py` se quiser), os 6 `.htfm` da tabela e
  `build/previews/mare_dinamica*.png`. Não regenere nenhum `.htfm` que já existe.

## Como o jogo usa
A Arena virou uma "expansão de domínio" no estilo Jujutsu Kaisen (Gojo, Unlimited Void). Quem cria invoca uma
**luz envolvente, rápida e cheia de efeitos**. Daí uma **sombra/barreira escura** se espalha por cima da ilha
real, engole todo mundo e transforma o lugar. A ilha alaga, os objetos sobem e o oceano vira céu. Lá dentro todo
mundo continua andando. Tudo é 3D no mundo, nada de imagem na tela. O código escala, gira, pisca e separa as
**partes** de cada arquivo. Por isso os nomes das partes abaixo são contrato: use exatamente esses.

1 unidade = 1 m. Z para cima no Blender. Exportação com `htflib.export_model(path, objects=[...])`, eixo "world".
A origem (0,0,0) é o centro no chão. Paleta da Maré já usada: ciano/turquesa brilhante, azul-marinho,
branco-espuma, coral. Use hex perto da paleta (`blender/palette.png`; ampliada em `decomp/palettes/Colors_big.png`)
e confira as cores na prévia.

| arquivo (`assets/models/…`) | partes: nome → htf_mat | escala e forma | tris máx. |
|---|---|---|---|
| `fx_mare_invocacao.htfm` | `01_Coluna` → glow; `02_Raios` → glow; `03_Selo` → glow; `04_Fagulhas` → glow | **Tamanho real.** Coluna de luz ciano-branca, cone afinando de raio 1,0 m na base até 0,25 m a 22 m de altura, com 2–3 faixas em espiral mais claras. Raios: 14 lâminas de luz partindo de ~1,2 m de altura para fora e para cima, 3–5 m de comprimento, irregulares. Selo: círculo no chão de raio 3,2 m a z 0,03, anéis concêntricos, 8 glifos de onda/gota, marcas de bússola. Fagulhas: 70 losangos pequenos (5–15 cm) espalhados num cilindro de raio 2,5 m de z 0 a 10 m | 2500 |
| `fx_mare_choque.htfm` | `01_Anel` → glow; `02_Espuma` → default | **Nominal:** anel de raio 1 em XY, altura 1 em Z. O código escala XY pelo raio da frente (até 120 m) e Z em metros (0,5–2 m). Anel: faixa vertical fina (espessura radial 0,02), borda de cima ondulada. Espuma: dentes/respingos brancos do lado de fora do anel, até 0,6 de altura | 800 |
| `fx_mare_barreira.htfm` | `Painel_01`…`Painel_NN` → default (NN entre 24 e 40, cada painel um objeto); `Veios` → glow; `Borda` → glow | **Nominal:** esfera de raio 1 centrada na origem, cortada em z −0,3 (saia abaixo do chão para esconder desnível). Os painéis são cacos curvos (Voronoi ou geodésicos, tamanhos variados) que fecham a esfera **sem buracos**: é uma barreira opaca, preto-azulado quase tinta (o mais escuro da paleta, com 2–3 tons). Espessura 0,012. Veios: linhas ciano finas sobre as emendas e algumas fissuras ramificadas tipo raio. Borda: anel brilhante onde a esfera toca o chão (z 0) e uma névoa de dentes curtos. O código escala de 0 a ~120 m e, no convés, empurra cada painel para fora pela normal e encolhe, então cada painel precisa da origem no próprio centro (**aplique a origem no centro da geometria de cada painel**) | 4000 |
| `fx_mare_cheia.htfm` | `01_Agua` → glass; `02_Espuma` → glow | **Nominal:** disco de raio 1 em z 0 (o código escala XY e sobe em Z). Água azul-turquesa com ondulação baixa (≤ 0,01) em anéis concêntricos. Espuma: borda de espuma de 0,95 a 1,0 do raio, mais umas 20 manchas de espuma flutuando | 1500 |
| `fx_mare_bolhas.htfm` | `01_Bolhas` → glass; `02_Brilhos` → glow | **Tamanho real.** 50 bolhas (icosfera nível 1, raio 3–18 cm) numa esfera de raio 2,5 m, mais densas embaixo. Brilhos: um pontinho branco em cada bolha maior | 1200 |
| `fx_mare_redemoinho.htfm` | `01_Espiral` → default; `02_Crista` → glow | **Nominal:** raio 1 e altura 1 (o código escala para ~40 m de raio e 40 m de altura em volta da arquibancada). Três fitas de água em hélice dando 1,5 volta de z 0 a z 1, largura 0,06, onduladas, mais grossas embaixo e afinando em cima. Crista: espuma brilhante na borda de cima de cada fita, com gotas soltas | 2500 |

## Prévias
`build/previews/mare_dinamica.png` com `htflib.render_preview(...)` mostra uma cena de teste:
- uma areia (`_dbg_`, não exportada) com 5 árvores e caixotes falsos;
- a barreira escalada para raio 14 m, cobrindo metade da cena;
- a invocação no centro;
- o choque em raio 16 m e 1 m de altura;
- a cheia em raio 13 m, a 0,4 m;
- as bolhas flutuando perto de uma árvore.

`build/previews/mare_dinamica_b.png` mostra o redemoinho escalado (raio 12, altura 12) em volta de um disco que
representa o convés, e três painéis da barreira afastados, para ver os cacos soltos.

**OLHE as imagens** e itere até ficar bonito, legível de longe e no estilo dos modelos da Maré (low poly
chanfrado, cores chapadas).

## No fim, responda
Arquivos gerados, partes e triângulos de cada um, número de painéis da barreira, caixas (min/max em espaço
Unity) e qualquer aviso do exportador.
