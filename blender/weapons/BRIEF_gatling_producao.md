# Brief: gatling de arpões, PRODUÇÃO (conceito C + esteira) → arquivos do jogo

O usuário aprovou o **conceito C, Leque de porão, alimentado por esteira** (rodada 4:
`build/previews/gatling4/`, `conceito_c.blend`, `ossos_e_pivos.md`). Agora o trabalho é **levar isso para o jogo**:
peças no modelo do arpão, ossos e clipes no formato que o mod já lê. O Claude escreve o C# e integra. Você não
escreve C#.

## Como o arpão vira arquivo hoje (leia antes)
- `blender/weapons/anims_v2.py`, em `build_models`, constrói o arpão de `weapons_v2.arpao()`. Nele,
  `rule_arpao` troca peças de osso, e `arpao_mag.extra_model(w)` acrescenta o carregador (peças `weapon_arpao_mag_*`,
  osso `Ferrolho`). Depois exporta `assets/models/weapon_arpao.htfm` e roda `arpao_mag.split_closed_barrel`.
- `anims_v2_clips.py` monta os clipes, e `anims_v2.export_anims` assa tudo em `assets/anims/arpao.anim.json`, com
  `bones` (lp/lr por osso), `sounds` e `events`.
- **Ossos novos** (como `Ferrolho`) são criados pelo mod no C#, como **filhos de um osso do arpão com local
  identidade** (pose de descanso = a do pai). As chaves de um osso novo são relativas a essa identidade. Um giro em
  volta de um pivô vira translação + rotação nas chaves, como `arpao_mag.ferrolho_mat` faz com `Rpiv`.
- **Peças opcionais** viram renderers próprios, ligados e desligados pelo C#. Hoje são `weapon_arpao_cano` e
  `weapon_arpao_mag_*`. As peças da gatling vão se chamar **`weapon_arpao_gat_<peça>`**, e o C# vai tratá-las do mesmo
  jeito.

## O que entregar
1. **`blender/weapons/arpao_gatling.py`**, com `extra_model(w)`, chamado depois do `arpao_mag.extra_model` no `RULES`
   do `anims_v2.py`. Esta é a única mudança permitida no `anims_v2.py`: encadear a chamada. Ele acrescenta as peças do
   C:
   - as quatro pás duplas com os tubos, a luva e o tambor;
   - a boca, a estrela e a presilha;
   - o braço articulado da manivela e o pomo maior;
   - a escora, a corrediça e o que mais o C tiver.
   Cada uma vai como `weapon_arpao_gat_<nome>`, presa ao osso certo.
2. **Ossos novos** (o C# cria). Use exatamente estes nomes, com o pai entre parênteses:
   - `GatTambor` (Gun);
   - `GatPa1` a `GatPa4` (GatTambor);
   - `GatEstrela` (Gun);
   - `GatBraco` (Mag);
   - `GatDescida` (Gun);
   - `GatCaixa` (Gun), para a caixa do carregador sair.
   Se o C precisar de outro osso, use o prefixo `Gat` e documente.
3. **Marcadores** no `weapon_arpao.htfm` (referencial do arpão, como `M_muzzle`):
   - `M_gat_tambor`: pivô do tambor; o eixo de giro é +Y local do marcador;
   - `M_gat_estrela`: pivô da estrela, eixo +Y;
   - `M_gat_boca`: onde a esteira entra, com o +X local apontando para fora da boca, na direção de onde a esteira
     vem;
   - `M_gat_punho`: o pomo da manivela, onde a mão esquerda segura.
   O tambor, a estrela e a manivela (o carretel, osso `Mag`) giram **por código** durante o tiro e o pré-giro. Por
   isso os marcadores têm de estar exatos.
4. **Clipes novos** no `arpao.anim.json`, feitos em `anims_v2_clips.py`, no mesmo formato dos outros e com sons dos
   que já existem em `assets/sounds/` (`arpao_manivela`, `arpao_carretel`, `arpao_ferrolho_abre/fecha`,
   `arpao_recarga_a/b`, `arpao_corda`):
   - `GatMount` (1,2 s) e `GatMountMag` (1,2 s, com a caixa do carregador saindo pelo `GatCaixa`);
   - `GatUnmount` (1,0 s) e `GatUnmountMag` (1,0 s, com a caixa voltando);
   - `GatIdle` (curto, em laço): a pose montada parada;
   - `GatArm` (~0,5 s): a mão esquerda recebe a presilha e engata na boca;
   - **eventos** nos clipes de montar e tirar, que dizem a partir de quando as peças `gat` aparecem e quando somem,
     e quando a caixa some e volta, no formato dos eventos do carregador (`feed`, `chamber`...). Nomes sugeridos:
     `gat_show`, `gat_hide`, `mag_hide`, `mag_show`.
   - Mãos: `l_IK` e `r_IK` com dedos, como nos clipes do carregador.
5. Rode `anims_v2.py` para reexportar `weapon_arpao.htfm` e `arpao.anim.json`. **Os clipes que já existem têm de
   ficar idênticos**: `Idle`, `Fire`, `FireLast`, `Reload`, `ReloadLast`, `Inspect` e os `*Mag`. Há uma proteção no
   `export_anims` para isso. Confira.
6. Rode `tools/zfight.py` limpo no `weapon_arpao.htfm`.
7. Prévias em `build/previews/gatling5/`: as tiras dos clipes novos em primeira pessoa e de perfil, renderizadas **a
   partir dos arquivos exportados** (como as `anim_arpao_*.png`), não da cena de conceito.

## Limites
- Não mude o que o arpão é sem a gatling: as peças base, o carregador e os clipes existentes ficam idênticos.
- Mira livre, low poly no estilo do jogo, peças da gatling com até ~2.200 triângulos.
- Sem git e sem C#. Pode editar `anims_v2_clips.py` (só acrescentar o que é da gatling), criar
  `arpao_gatling.py` e encadear a chamada no `anims_v2.py`.

## No fim, responda
- A lista de peças `weapon_arpao_gat_*` e o osso de cada uma.
- Os ossos novos: pai e pose de descanso, que deve ser identidade.
- Os marcadores: posição e eixos no referencial do jogo.
- Os clipes: duração, eventos e sons.
- A prova de que os clipes antigos não mudaram.
- A saída do `zfight.py` e os caminhos das prévias.
