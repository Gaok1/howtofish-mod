# Brief: animações da Coruja-mãe e do filhote chamando a mãe

Continuação de `blender/bosses/BRIEF_coruja_mae.md` (leia ele primeiro: contexto, regras de pasta, Blender 5.1 no PATH,
Linux, ignorar caminhos `D:\`). Você já entregou `boss_coruja_mae.htfm`, efeitos e prévias. Agora o usuário quer que
**toda a pose do corpo nos ataques e na troca de fase venha de clipes seus**, não de pose procedural. O C# só cuida da
trajetória (para onde ela voa) e toca os clipes nos momentos certos.

Não mexa em C#, em `blender/bosses/anims.py`, `bosslib.py`, `bosses_v2.py`, `htflib.py`, `v2lib.py` nem em nenhum
`.anim.json` ou `.htfm` que já existe. Crie só o que está em "Entregas".

## Formato (o mesmo de `assets/anims/boss_214.anim.json`)

- Arquivo novo: **`assets/anims/boss_214_mae.anim.json`**, gerado por um script novo **`blender/bosses/anims_mae.py`**
  que importa `anims.py`/`bosslib.py` (`owl()`, `kf()`, `ss()`, `B.Rig("Albatross")`, a lógica de `export()`) e grava
  no mesmo formato: `boss`, `id` (214), `base` ("Albatross"), `mode` "bones", `fps` 20, `interp` "linear", `parents`,
  `rest`, `notes`, `clips`. Cada clipe: `length`, `loop`, `bones` (`lr` por osso, `lp` constante), `sounds`, `events`.
  Pode copiar a função `export()` para o seu script (ela está presa ao dicionário `BOSSES`), mas use o mesmo `Rig`, a
  mesma convenção de eixos e o mesmo `rest`: o C# aplica `final = descanso * inverse(rest.lr) * lr`.
- Só rotação nos 10 ossos (`body, tail, wing_r, wing2_r, foot_r, wing_l, wing2_l, foot_l, head, beak`).
- `sounds` pode ficar vazio (o C# toca os sons pelos eventos do servidor). `events` com os nomes abaixo, nos tempos
  abaixo: o servidor fere nesses instantes, então **os tempos são contrato**.

## A escala muda a leitura

A mãe aparece 8x maior que o filhote (~39 m de asa, tronco de ~8 m). Bicho desse tamanho se move **pesado e lento**:
batidas de asa largas e demoradas (~0,5 a 0,7 Hz no voo), antecipação clara antes de cada golpe, assentamento depois.
Nada de tremedeira rápida. As asas são o que mais se vê na névoa: silhueta de asa tem de ser forte em todo clipe.

## Clipes (nomes exatos, duração em segundos, laço, eventos)

| Clipe | Dur. | Laço | Eventos | O que mostra |
|---|---|---|---|---|
| `FilhoteChama` | 2.6 | não | `pio` 0.35, 1.15, 1.95 | **O filhote** (mesmo esqueleto, tamanho 1x) leva o golpe que tira metade da vida: trava no ar, ergue a cabeça com o bico para o céu e chama a mãe três vezes (bico abre em cada `pio`), desesperado: corpo tremendo, asas meio abertas batendo curto e descompassado. |
| `MaeChegada` | 3.0 | sim | `batida` 1.9 | **O ponto alto da luta.** A mãe vem do horizonte planando, **asas ERGUIDAS e enormes abertas em V alto** (pontas bem acima do corpo, primárias abertas como dedos), cabeça baixa e fixa à frente, garras recolhidas. Uma batida gigante e lenta por laço (desce em ~0,6 s a partir de 1,6 s, volta a erguer até o fim). |
| `MaeRugido` | 2.2 | não | `rugido` 1.2 | Ela chega e se impõe: freia em pé, asas se abrem por inteiro na horizontal, uma batida enorme, peito estufa, cabeça vai para trás e vem para a frente com o bico bem aberto no `rugido`. |
| `MaeVoo` | 4.0 | sim | — | Cruzeiro: planeio com duas batidas fundas e lentas por laço, corpo nivelado, cabeça estável. |
| `MaePairar` | 2.0 | sim | — | Pairando: corpo em pé (~50° nariz acima), uma batida larga por laço, garras penduradas, cauda aberta. |
| `MaeRasanteAviso` | 1.1 | não | `rasante_inicio` 1.1 | Arma o bote: empina, asas sobem para trás, cabeça travada para a frente; no fim fecha as asas para mergulhar. |
| `MaeRasante` | 1.0 | sim | — | Passada rente ao chão: asas varridas para trás meio abertas, garras projetadas à frente, leve balanço do corpo. |
| `MaeRasanteSaida` | 1.5 | não | — | Sai da passada subindo: uma batida enorme para baixo e o corpo inclina para cima. |
| `MaeGarrasAviso` | 1.0 | não | `mergulho` 1.0 | Cabeça trava no alvo, asas sobem altas, garras engatilhadas para trás. |
| `MaeGarrasMergulho` | 0.8 | sim | — | Mergulho: asas fechadas num V apertado para cima/trás, garras esticadas para a frente e para baixo. |
| `MaeGarrasImpacto` | 1.1 | não | `impacto` 0.05 | As garras cravam: asas se abrem e descem cobrindo o chão em volta (como a coruja cobrindo a presa), cabeça baixa e brava, corpo assenta. Fica assim (é a janela de dano). |
| `MaeDecola` | 1.3 | não | `rajada` 0.35 | Decola: asas sobem e dão uma batida gigante para baixo no `rajada`, corpo sobe. |
| `MaeGrito` | 1.9 | não | `grito_golpe` 1.4 | Inspira até 1.3 (peito estufado, cabeça para trás, asas meio erguidas) e grita de 1.3 a 1.9 (cabeça projetada, bico todo aberto, asas jogadas para fora). |
| `MaeChuva` | 1.4 | não | `chuva_solta` 1.2 | Chama o gelo: asas abertas e erguidas para o céu, cabeça para cima chamando. |
| `MaePenasAviso` | 0.8 | não | — | Asas sobem e vão para trás, enrolando como mola. |
| `MaePenas` | 0.55 | não | `penas_solta` 0.25 | Uma batida violenta para a frente que solta o leque de penas. O C# toca 3 vezes seguidas. |
| `MaePio` | 0.8 | não | `pio` 0.3 | Chamado em voo: um tranco de cabeça e o bico abre (o granizo cai depois dele). |
| `MaeMorte` | 3.0 | não | `queda` 1.2 | Leva o golpe final: cabeça para trás, asas se debatem, depois caem moles; termina mole e parada. |

Os clipes que não são laço começam e terminam numa pose que combina com `MaeVoo`/`MaePairar` (o C# mistura 0,15 s na
entrada e na saída). O C# pode tocar um clipe mais devagar quando o aviso do servidor fica mais longo.

## Entregas

1. `blender/bosses/anims_mae.py` e `assets/anims/boss_214_mae.anim.json` (todos os 18 clipes).
2. Prévias em `build/previews/`, renderizadas com `boss_coruja_mae.htfm` (e `boss_coruja` no `FilhoteChama`):
   - `coruja_mae_anim_<Clipe>.png`: folha com 8 quadros do clipe lado a lado (tempo escrito embaixo de cada um);
   - `coruja_mae_anim_<Clipe>.mp4` (ou `.gif`), curto, 20 fps, com `ffmpeg` (está no PATH), pelo menos para
     `MaeChegada`, `MaeRugido`, `FilhoteChama`, `MaeRasante*`, `MaeGarras*`, `MaeGrito`, `MaePenas`;
   - `coruja_mae_chegada_nevoa.png` (e `.mp4` se der): a `MaeChegada` vista do chão por alguém de 1,8 m, com névoa
     densa do Blender (volume ou mist), lendo primeiro como **silhueta gigante na névoa** e só depois os detalhes
     (olhos brilhando). Essa é a imagem que vende a luta: capriche.
3. No arquivo de saída (`-o`): lista dos clipes com duração e eventos como ficaram, caminhos das prévias e qualquer
   limitação. Nada de relatório em outro lugar.
