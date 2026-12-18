# Brief: proa do avião SEM a cabeça de coruja (só um bico pintado)

Pedido do usuário (depois de ver a versão sem olhos): tirar a CABEÇA DE CORUJA da proa inteira, não só os olhos. No
lugar fica só um **bico de coruja pintado no casco** (nose art): pintura plana no costado/proa, sem volume de cabeça.
O tema coruja do avião fica só nas **penas** (pontas das asas em leque, cauda/estabilizador em leque, como está) e
nessa pintura do bico. Mesmas regras de `blender/aviao/BRIEF_aviao.md` e `BRIEF_aviao_ajustes.md`: não mude nomes de
partes, `piv_*`/`eixo_*` nem marcadores existentes (pode acrescentar). Não mexa em C#, não faça commits.

## O que fazer

1. Em `blender/aviao/fase2.py`, tire a máscara de proa inteira (`mask()`: disco facial, sobrancelhas, bico em volume,
   penas da máscara, "orelhas"). A proa volta a ser a proa da baleeira D, limpa (veja como era a D em
   `assets/models/aviao_D.htfm` / `variantes2.py`, sem a baleia entalhada se ela tinha saído por causa da cara).
2. Pinte um **bico de coruja** na proa, dos dois lados ou centrado no bico do casco: forma de bico (dourado/âmbar com
   contorno escuro), talvez com duas listras de penas brancas em "V" ao redor, estilo pintura de avião antigo (nose art),
   com um leve desgaste. Pintura = faces coladas no casco (1–2 mm para fora, sem z-fighting), sem volume.
3. Confira a colisão: as `aviao_col_*` da proa (`aviao_col_proa_m` e vizinhas) têm de continuar batendo com o casco
   sem a cabeça (nada de caixa de colisão sobrando no ar onde ficava a cabeça, nem buraco no casco). Ajuste se precisar.
4. Regenere `assets/models/aviao.htfm` e `assets/models/aviao_inacabado.htfm` (o inacabado sai do mesmo `plane()`;
   tire dele também o que vinha da máscara).
5. Prévias em `build/previews/aviao/proa/`: `proa_antes_depois.png` (mesma câmera, 3/4 de frente, antes = com a
   cabeça sem olhos, depois = bico pintado), `aviao_34.png` (mesma câmera de `final/aviao_34.png`), `colisao_proa.png`
   (as `aviao_col_*` em cor chapada por cima da proa) e `cockpit_fp.png` (vista do piloto, para ver que nada mudou no
   painel).

Saída final curta: o que mudou, triângulos, e se a colisão da proa precisou de ajuste.
