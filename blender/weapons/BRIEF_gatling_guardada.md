# Brief: gatling de arpões, rodada 6: a gatling GUARDADA na arma

Continua a produção da rodada 5 (`BRIEF_gatling_producao.md`, `arpao_gatling.py`, `build/previews/gatling5/`). O C#
já está integrado e testado no jogo. Ignore os caminhos `D:\` do BRIEF_COMMON; o Blender 5.1 está no PATH.

## O que o dono pediu

> "a gatling fica lá na arma depois da compra da melhoria. não quero ela spawnando só quando vc ativa..."

Hoje as peças `weapon_arpao_gat_*` ficam escondidas com o arpão normal e **surgem do nada** no evento `gat_show` do
`GatMount`. Também somem no `gat_hide` do `GatUnmount`. O pedido muda isso: **depois de comprar a melhoria, a gatling
está sempre na arma.** No modo arpão ela fica **recolhida**, dobrada e guardada no corpo do arpão, com cara de engenhoca
enferrujada que faz parte da arma, e não de acoplamento solto. O toggle (tecla T) **desdobra** a gatling até a pose
montada de hoje (`GatIdle`), e o toggle de volta a **recolhe**. Nada aparece nem some: a transição é só movimento.

## O que entregar

1. **Pose guardada.** Uma pose dos ossos `Gat*` em que as peças da gatling ficam recolhidas no arpão, com estas
   condições:
   - a mira fica livre;
   - as peças não atravessam as peças base, o carregador (`weapon_arpao_mag_*`) nem as mãos;
   - vale **com e sem** o carregador.
   Atenção: os clipes base (`Idle`, `Fire`, `FireLast`, `Reload`, `ReloadLast`, `Inspect` e os `*Mag`) tocam com a
   gatling guardada e **não podem mudar**. A pose tem de conviver com todos eles. Isso inclui a mão esquerda na manivela
   na recarga, o ferrolho e a catraca (osso `Mag`, que gira, e o `GatBraco`, que vai junto).
2. **Clipe novo `GatGuardada`**: curto, de 1 quadro ou laço de ~0,1 s, só com chaves nos ossos `Gat*` (não em
   `GatCaixa`). Como os clipes base não têm chaves nos `Gat*`, o C# aplica essa pose por cima sempre que a gatling está
   comprada e desmontada. Ou seja, `GatGuardada` é a fonte da verdade da pose guardada.
3. **Refazer `GatMount`, `GatMountMag`, `GatUnmount` e `GatUnmountMag`**:
   - os de montar começam exatamente na pose `GatGuardada` e terminam exatamente na pose `GatIdle`;
   - os de desmontar fazem o inverso;
   - **sem** os eventos `gat_show` e `gat_hide`;
   - mesmas durações (1,2 s para montar e 1,0 s para desmontar), mãos com dedos e transformação com movimento de
     gambiarra: destrava, gira, encaixa, bate.
4. **A caixa do carregador.** Siga o mesmo espírito: de preferência, ela também não some.
   - Se couber com a gatling montada, deixe a caixa no lugar e tire os eventos `mag_hide` e `mag_show`.
   - Se não couber, ela sai do caminho **visivelmente** pelo osso `GatCaixa` (gira para o lado, pendura num gancho...) e
     **fica lá** enquanto a gatling está montada: na pose final do `GatMountMag`, no `GatIdle` e no `GatArm`. Escreva o
     que escolheu. O C# passa a prender a caixa ao `GatCaixa` o tempo todo em que a gatling está montada.
   - `mag_hide` e `mag_show` só ficam se não houver outro jeito. Nesse caso, explique por quê.
5. **Sons**: mantenha os sons que já existem (`ferrolho_abre`, `manivela`, `ferrolho_fecha` e os de recarga) nos
   instantes certos da animação nova. O som principal da montagem vem do ElevenLabs e o Claude encaixa depois. Liste os
   instantes dos impactos principais (destrava, encaixe final) de cada clipe para ele.
6. Reexporte com `anims_v2.py` (`models anims arpao`). **Os clipes antigos ficam idênticos**: confira pela proteção do
   `export_anims`. Rode o `tools/zfight.py` (o kit sozinho tem de sair limpo, inclusive na pose guardada).
7. Gere as prévias em `build/previews/gatling6/`, renderizadas **a partir dos arquivos exportados**:
   - a pose guardada em primeira pessoa e de perfil, com e sem carregador;
   - a pose guardada por cima de um quadro de cada clipe base (Idle, Reload e ReloadMag), para provar que convivem;
   - as tiras dos quatro clipes de transição.

## Limites

- Low poly no estilo do jogo. Não mude as peças base nem os clipes base. Sem git e sem C#.
- Pode editar `arpao_gatling.py` e a parte da gatling em `anims_v2_clips.py`.

## No fim, responda

- A pose guardada: onde cada peça fica e por quê.
- A escolha da caixa (fica, ou vai pelo `GatCaixa`) e os eventos que sobraram.
- A duração, os eventos e os sons de cada clipe, com os instantes dos impactos.
- A prova de que os clipes antigos não mudaram, a saída do `zfight.py` e os caminhos das prévias.
