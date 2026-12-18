# Brief: ícones do avião e do barco na Carta Náutica (Radar Náutico)

Projeto: mod "Arquipélago Perdido" do jogo How to Fish (Unity). Raiz = esta pasta do repositório (worktree). Linux:
ignore caminhos `D:\` de outros briefs. Não faça commits git, não instale nada, não mexa em `.cs`. Só escreva em
`assets/art/radar/`, `blender/radar/` e `build/previews/radar/`.

## O que é

O complemento "Radar Náutico" (tecla M) abre uma carta náutica em tela cheia (IMGUI do Unity) e desenha os ícones por
cima do relevo das ilhas. O C# do mod (já feito por outro agente) vai desenhar dois ícones novos, na carta e no radar
pequeno do item Radar:

1. **O avião do Hélio** (anfíbio de 4 lugares: casco de baleeira, asa parassol com motor em cima, flutuadores e esquis,
   pontas das asas em leque de pena de coruja). Modelo final: `assets/models/aviao.htfm` (script de origem em
   `blender/aviao/fase2.py` / `blender/aviao/aviao.py`; `blender/htflib.py` lê e escreve o formato).
2. **O barco do jogador** (barco de pesca pequeno do jogo, com cabine/leme no meio; o skin pirata do mod é
   `assets/models/boat_pirata.htfm`).

Os dois giram com o rumo do veículo e aparecem onde ele estiver, pequenos.

## Referências (abra e olhe antes)

`build/radar_ref/`: `boat.png` (a seta do jogador/barco, 512x512), `player.png` (os outros jogadores), `pin.png`,
`ring.png`, `rose.png`, `sonar.png`, `screen.png` (fundo da carta, 768x768), `land41.png`/`land40.png` (relevo da
Geleira e do Recife como aparecem na carta) e `blip41.png` (o mesmo no radar pequeno).

Estilo dos ícones do Radar Náutico (siga à risca): vetorial chapado, cantos vivos com antialias, **contorno escuro
grosso** cor `#04241E` (~5 % do lado da imagem), **miolo claro** `#ECFFF6`, **um tom de destaque** verde-água
`#37C995` (na seta, metade direita) ou turquesa `#31E8D2` (no jogador). Sem brilho, sem sombra, sem gradiente,
fundo transparente.

## Entregas

- `assets/art/radar/aviao.png`: 512x512 RGBA. Silhueta do avião **vista de cima**, **nariz para CIMA** (norte da imagem
  = frente). O centro da imagem é o ponto do avião no mundo (o giro é em volta dele): centralize pelo meio do avião,
  não pela caixa. Tamanho: a envergadura ocupa ~88 % da largura. Tirada da vista de cima do modelo real (proporções
  da asa, casco e cauda), simplificada para ler a 20–40 px: asa reta comprida com as pontas em leque (3–4 "dedos"),
  casco/fuselagem no meio, estabilizador atrás, dois flutuadores sob a asa (pode ser só um traço claro). Contorno
  escuro em volta de tudo, miolo claro, destaque verde-água num detalhe (motor/cockpit ou metade como na seta).
- `assets/art/radar/barco.png`: 512x512 RGBA. Casco do barco **visto de cima**, **proa para CIMA**, centro da imagem no
  meio do barco. Comprimento ~86 % da altura, boca ~40 % da largura, proa em ponta, popa reta, cabine/leme no meio em
  destaque. Mesmo contorno e mesmas cores. Tem de ser diferente da seta (`boat.png`) e do avião a 20 px.
- Script que gera os dois (`blender/radar/icones.py`, rodando com Blender 5.1 headless `blender --background
  --factory-startup --python ...`, ou Python com Pillow via
  `nix-shell -p "python3.withPackages (ps: [ ps.numpy ps.pillow ])" --run "python3 ..."`), para dar para refazer.

## Prévias (obrigatórias) em `build/previews/radar/`

- `icones.png`: os dois ícones sobre `screen.png`, em 512, 96, 40, 24 e 18 px, retos e girados 45°, ao lado da seta
  (`boat.png`) e do `player.png` nos mesmos tamanhos.
- `icones_carta.png`: um recorte da carta: `land41.png` em 520 px com o avião (32 px) e o barco (28 px) girados em cima,
  a seta (34 px) e um `player.png` (18 px) perto, para ver se tudo se distingue.
- `aviao_topo.png`: a vista de cima do modelo real ao lado do ícone, para conferir proporção.

Confira as prévias você mesmo (olhe as imagens) e ajuste até que, a 24 px, o avião se leia como avião (asa em cruz)
e o barco como barco (casco comprido em ponta), sem confundir com a seta.

No fim, escreva em poucas linhas o que entregou e os caminhos.
