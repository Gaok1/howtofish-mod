# Brief: capricho da Maré Invertida — z-fighting e efeitos de feitiço (Arquipélago Perdido, How to Fish)

Você é o artista. Só modela e faz efeitos visuais. **Não escreva nem edite C#.** Outro agente (Claude) integra tudo
no jogo e anima as peças por código.

Leia antes, inteiros:
- `blender/props/BRIEF_mare_dinamica.md`: o brief anterior, que você já cumpriu. As regras da máquina e de estilo continuam valendo.
- `docs/superpowers/specs/2026-12-15-mare-capricho-design.md`: o porquê.
- `blender/htflib.py`.
- `tools/zfight.py`: o detector de z-fighting, que é o seu critério de aceite.

## Regras desta máquina
- Linux, Blender 5.1 no PATH. Raiz do projeto: `/home/gaok1/Pessoal/howtofish-mod`. Sem git, sem instalar nada,
  sem editar `htflib.py`.
- Seus arquivos:
  - `blender/props/mare_capricho.py`, e um `mare_capricho_lib.py` se quiser;
  - `blender/props/Mare_Invertida.blend`, se precisar editar a fonte;
  - os `.htfm` listados abaixo;
  - `build/previews/mare_capricho*.png`.

  Não toque em outros `.htfm`.

## Parte A — textura piscando (z-fighting)
No jogo, o convés pisca: faces paralelas sobrepostas a 1–20 mm uma da outra. Rode:
`blender --background --factory-startup --python tools/zfight.py -- assets/models/mare_conves.htfm assets/models/mare_plateia.htfm assets/models/mare_firmamento.htfm --limite 0.025`

Reexporte os três modelos para que esse comando saia limpo, com código de saída 0 e a palavra "limpo" em cada arquivo.
Regras:
- **Mesmos nomes de parte, mesmos `htf_mat` e `htf_col`, mesmos marcadores**, com posição e rotação idênticas.
  O código depende disso.
- **Partes com colisor não se movem:** `01_Conves`, `05_Destrocos`, `01_Galeria` e `02_Parapeitos`. Quem sobe são
  as camadas visuais por cima delas. Tabuado, rosa, selos e ferragens ficam a pelo menos 2,5 cm uns dos outros e do
  piso. Painéis ficam a 2,5 cm da galeria e dos parapeitos.
- Dentro da mesma parte, camadas empilhadas (a rosa dos ventos tem várias) também ficam a 2,5 cm. Se uma face
  estiver inteira escondida por baixo de outra, pode apagar.
- Pode trabalhar a partir de `blender/props/Mare_Invertida.blend` ou lendo e reescrevendo o próprio `.htfm` com um
  script seu, desde que o formato continue o de `htflib.export_model`.
- Confira também os seus efeitos anteriores no tamanho em que o jogo os usa e corrija o que falhar:
  - `fx_mare_cheia.htfm --escala 37`
  - `fx_mare_barreira.htfm --escala 44`
  - `fx_mare_choque.htfm --escala 40`
  - `fx_mare_redemoinho.htfm --escala 40`
  - `fx_mare_invocacao.htfm`
- Prévia: `build/previews/mare_capricho_conves.png` com o convés e a plateia, para conferir que nada mudou de lugar a olho.

## Parte B — efeitos de feitiço (arquivos novos)
O domínio tem que parecer **feitiço e realidade distorcendo**, no clima de Jujutsu Kaisen (Unlimited Void), mas no
estilo low poly chanfrado e de cores chapadas da Maré. O código desenha estas peças com material **aditivo**: a cor
da paleta soma luz, e preto fica invisível. Por isso use as cores claras e saturadas da paleta: ciano, turquesa,
branco-espuma e um pouco de coral.

| arquivo (`assets/models/…`) | partes → htf_mat | escala e forma | tris máx. |
|---|---|---|---|
| `fx_mare_runas.htfm` | `Anel_1`, `Anel_2`, `Anel_3`, `Glifos` → glow | **Nominal:** raio 1 (o código escala para 4–12 m). Três anéis concêntricos no chão (raios 1,0 / 0,72 / 0,46), finos (largura 0,02–0,04), com dentes, marcas de bússola e 12 glifos de onda e gota recortados em cada anel. Alturas 0,004 / 0,008 / 0,012. Glifos: 16 placas de glifo soltas, flutuando em volta (raio 1,1–1,25, altura 0,05–0,35), viradas para fora | 3000 |
| `fx_mare_fitas.htfm` | `Fita_1` a `Fita_4` → glow | **Nominal:** raio 1, altura 1. Quatro fitas de energia em hélice, cada uma com 1,25 volta e defasada 90°, largura 0,035 afinando nas pontas, com um miolo mais claro. Cada fita é um objeto, para o código defasar o brilho | 2400 |
| `fx_mare_pilar.htfm` | `01_Coluna` → default; `02_Espuma` → glow; `03_Respingo` → default | **Nominal:** raio 1, altura 1. Coluna de água torcida subindo do mar, mais grossa embaixo, com 2 voltas de torção e borda ondulada. Espuma em espiral na superfície. Respingo: coroa de gotas e espuma na base, em z 0 a 0,15. O código usa raio de 2–4 m e altura de 40–70 m | 1800 |
| `fx_mare_cascata.htfm` | `01_Agua` → default; `02_Espuma` → glow | **Nominal:** 1 de largura (X) e 1 de altura, o topo em z 1 e a base em z 0. Cortina de água despencando, com 3–4 filetes ondulados que se abrem embaixo. Espuma nas bordas e uma nuvem de respingo na base | 1500 |
| `fx_mare_plancton.htfm` | `01_Pontos` → glow | **Nominal:** esfera de raio 1. 140 losangos minúsculos (0,006–0,02) espalhados entre os raios 0,3 e 1, alguns em pequenos cachos | 1200 |

Para cada efeito, a origem é o centro na base, como nos anteriores. Uma cor por face, da paleta.

## Prévias
- `build/previews/mare_capricho.png`: os cinco efeitos lado a lado, escalados como no jogo, sobre um fundo escuro.
- `build/previews/mare_capricho_conves.png`: o convés da Parte A.

OLHE as imagens e itere até ficar bonito, legível de longe e com cara de feitiço.

## No fim, responda
- Arquivos gerados e reexportados.
- A saída do `zfight.py` para cada modelo da Parte A e para os fx conferidos.
- Partes e triângulos de cada arquivo novo.
- Qualquer aviso do exportador.
