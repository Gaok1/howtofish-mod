# Brief: MÃOS DO PILOTO nos comandos do avião (poses e clipes)

Pedido do usuário: "essas mãos operando o avião estão uma porcaria, faça a animação direito". Animação é sua (regra do
usuário); o C# só mistura as suas poses pelos comandos e toca os seus clipes. Mesmo projeto e regras de
`blender/aviao/BRIEF_aviao.md` (eixos, estilo). Não mexa em C#, não faça commits.

## O que existe

- **Rig das mãos de 1ª pessoa do jogo** (as mesmas mãos aparecem no corpo dos outros jogadores):
  `blender/aviao/maos_rig.json`, tirado do jogo agora. Para cada lado (`right`/`left`):
  - `mesh` (`v`, `n`, `t`): a malha da mão **já deformada** na pose de descanso, no espaço do renderer
    (`rendererWorld` = matriz 4x4 do renderer no mundo, linhas). A malha do jogo não é legível, então **não há pesos
    nem bindposes**: refaça a pele no Blender (pesos automáticos ou pintados pelos ossos) só para as prévias.
  - `bones` (16 ossos: `r_IK` + 3 por dedo), `transforms` (cada osso com `lp`/`lr`/`ls` locais e `world` 4x4 no mundo,
    na mesma hora da malha), `ikWorld` e `ikLossyScale` (0,025: os ossos estão em centímetros escalados).
  - `fingerOrder`: a ORDEM dos 15 dedos que o jogo usa (`r_index_low, r_index_mid, r_index_tip, r_middle_low, ...`);
    `fingersRest`: rotações locais de descanso; `gripBoat`: rotações locais dos dedos que o jogo usa para segurar o leme
    do barco (referência de mão fechada, pode partir dela).
  - `restFP`: pose de descanso do osso `r_IK` relativa à câmera; `camera.fov` = 74 (vertical), `camHeight` 0,75.
  - Convenção Unity: mão esquerda, Y para cima, Z para a frente, quaternions xyzw.
- **Avião** `assets/models/aviao.htfm` (o de `blender/aviao/fase2.py`): peças animadas com pivô e eixo
  (`piv_<peça>`, `eixo_<peça>`), e os marcadores `mao_manche`, `mao_acelerador`, `mao_flap`, `pe_pedal_l/r`,
  `olho_piloto`. Como o C# gira as peças (espaço do avião, ângulos em graus, `AngleAxis` do Unity):
  - `manche`: `AngleAxis(-15*ail, +Z) * AngleAxis(-15*prof, +X)` em volta de `piv_manche`. `prof` +1 = puxado (S, nariz
    sobe: o topo vem para trás, para o piloto), −1 = empurrado (W). `ail` +1 = direita (D), −1 = esquerda (A).
  - `acelerador`: `AngleAxis(50*acel, +X)` em `piv_acelerador`, `acel` 0 (mínimo, Ctrl) a 1 (máximo, Shift).
  - `alavanca_flap`: `AngleAxis(40*flap, +X)` em `piv_alavanca_flap`, flap 0, 0,5, 1 (tecla X).
  - `pedal_l`/`pedal_r`: `AngleAxis(∓15*leme, +X)` (Q/E).
  O piloto fica em pé no `seat_0`, olho em `olho_piloto`. Mão direita no manche (pega em T), esquerda no acelerador,
  direita vai na alavanca dos flaps quando aperta X e volta.

## O que fazer

1. Monte no Blender a mão do jogo (as duas) a partir do `maos_rig.json` e o cockpit do avião, e **pose as mãos nos
   comandos de verdade**: dedos fechados em volta da pega do manche e da manopla do acelerador, polegar por cima ou do
   lado como uma mão de verdade, punho alinhado com a peça, **nada atravessando** a peça nem uma mão a outra. Se a pega
   for fina ou curta demais para a mão do jogo, engorde/alongue a pega no `fase2.py` (sem mudar `piv_*`/`eixo_*`).
2. Poses extremas para eu misturar pelo comando (o punho dobra um pouco além de só seguir a peça, para ficar vivo):
   - manche (mão direita): `manche_0` (neutro), `manche_frente`, `manche_tras`, `manche_esq`, `manche_dir` e os quatro
     cantos `manche_frente_esq`, `manche_frente_dir`, `manche_tras_esq`, `manche_tras_dir`, cada uma com o manche
     girado no extremo correspondente;
   - acelerador (mão esquerda): `manete_0` (mínimo) e `manete_1` (máximo);
   - flaps (mão direita): `flap_0` e `flap_1` (alavanca em 0 e em 40 graus);
   - aperto (tranco na batida, no estol): `manche_aperto` e `manete_aperto` (dedos apertando mais, punho tenso);
   - `aberta_r` e `aberta_l`: mão aberta um pouco antes de fechar na peça (para pegar/soltar).
3. Clipes (o C# toca e mistura por cima): `pegar_r`, `pegar_l` (da pose de descanso do jogo até fechar na peça, ~0,45 s,
   passando pela mão aberta), `soltar_r`, `soltar_l` (~0,35 s), `flap_ida` (do manche até a alavanca, ~0,25 s) e
   `flap_volta` (~0,3 s), e **`partida`** (~1,3 s, o motor engasga e pega nesse tempo): a mão esquerda solta o
   acelerador, dá a partida e volta. Para a partida, ponha no painel, à esquerda, uma peça nova pequena e rústica de dar
   partida (puxador de cordinha com argola de osso, ou chave/manivela de ferro), parte `aviao_partida` (`default`) com
   `piv_partida` e `eixo_partida`; o clipe diz como ela gira ou desliza.
4. Prévias em `build/previews/aviao/maos/` (eu copio para as notas): MP4 1280x720 da vista do piloto (olho em
   `olho_piloto`, FOV vertical 74, olhando ~25 graus para baixo para as mãos aparecerem) e de lado, mostrando: pegar,
   o manche passando pelos 9 extremos, acelerador do mínimo ao máximo, flap ida/volta, partida, aperto, soltar; e uma
   folha de quadros (`maos_folha.png`) com close das pegas (para ver que os dedos fecham e nada atravessa).

## Saída (contrato do C#)

`assets/anims/aviao_maos.anim.json`:

```json
{
  "versao": 1,
  "dedos": { "r": ["r_index_low", "..."], "l": ["l_index_low", "..."] },
  "poses": {
    "manche_0": { "mao": "r", "peca": "manche", "pos": [x, y, z], "rot": [x, y, z, w], "dedos": [[x, y, z, w], "... 15"] }
  },
  "clipes": {
    "pegar_r": { "mao": "r", "duracao": 0.45,
                 "chaves": [ { "t": 0.0, "pose": "aberta_r", "peso": 0.0 }, { "t": 0.25, "pose": "aberta_r", "peso": 1.0 },
                             { "t": 0.45, "pose": "manche_0", "peso": 1.0 } ] },
    "partida": { "mao": "l", "duracao": 1.3, "chaves": [ "..." ],
                 "peca": { "chave": "partida", "giro": [[0.0, 0.0], [0.5, 90.0]], "desliza": [[0.0, 0, 0, 0], [0.6, 0, 0, -0.25]] } }
  }
}
```

- `pos`/`rot`: pose do osso `r_IK` (ou `l_IK`) **no espaço do pivô da peça** (`piv_<peca>`: origem no marcador, eixos do
  avião, já girado como a peça está naquela pose). O C# faz `mundo = pivo.TransformPoint(pos)`,
  `rot_mundo = pivo.rotation * rot`. `peca: ""` = espaço do avião (origem do modelo). Para pegar/soltar, `peso` 0 = a
  pose de descanso do jogo (a mão onde o jogo deixa), 1 = a pose dada; entre chaves eu interpolo (pos linear, rot e
  dedos slerp) com suavização.
- `dedos`: rotação LOCAL de cada um dos 15 dedos, na ordem de `dedos.r`/`dedos.l` (= `fingerOrder`).
- Mistura do manche: bilinear por (prof, ail) entre as 9 poses; acelerador linear por acel; flap linear por flap.

Saída final curta: o que fez, lista de poses e clipes, peça nova (pivô/eixo) e onde estão as prévias.
