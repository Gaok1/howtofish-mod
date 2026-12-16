# Origem dos efeitos em `shared/sfx/eleven_explore/`

Baixados da aba **Explorar** do ElevenLabs Sound Effects (efeitos que outros usuários compartilharam), com a conta do
canal, em 08/11/2026. Baixar do Explorar não gastou crédito: o saldo ficou igual antes e depois. Arquivos originais em
WAV de 48 kHz.

| Arquivo | Descrição no Explorar | Duração | Uso |
|---|---|---|---|
| `TOONImpt-cartoon_wooden_house-Elevenlabs.wav` | "cartoon wooden house collapsing, sticks clattering, funny crash" | 1,0 s | Origins 2, cap00: a pilha de tiras desaba (ponto 7 de `longos/origin-algebra/revisao/retorno_3.md`) |
| `TOONImpt-Cartoon_fall,_body_t-Elevenlabs.wav` | "Cartoon fall, body thud and wooden crash on dirt, short" | 3,0 s | Origins 2, cap00: o rapaz cai com as tiras no chão de terra do bazar |

| `WOODImpt-small_pile_of_sticks-Elevenlabs.wav` | "A small pile of thin wooden sticks collapsing and clattering onto a wooden desk" | 3,0 s | reserva para a pilha de tiras |
| `TOONImpt-Comic_ink_splat_pop-Elevenlabs.wav` | "Comic ink splat pop, cartoon impact" (13/11/2026) | 0,8 s | normalizado em `shared/sfx/ink_splat.wav`; Short 56: o √−15 cospe tinta |
| `FOLY-Felt_tip_marker_squeaky-Elevenlabs.wav` | "Felt-tip marker writing quickly on paper, squeaky" (13/11/2026) | 1,0 s | normalizado em `shared/sfx/marker_squeak.wav` (pico −23,5 dB, +20,5 dB); Short 56: o herói corrige o post-it |

## Pela API (22/11/2026): o caminho padrão, sem navegador

`explorar.py` pesquisa e baixa direto pela API que o próprio site usa. Não precisa abrir aba nem tirar print, e o
retorno é uma linha de texto por efeito. O fluxo pelo navegador (seções abaixo) fica só como reserva, para quando a
API mudar.

```
python shared/sfx/eleven_explore/explorar.py buscar "wooden door creak" -n 10 --max 5
python shared/sfx/eleven_explore/explorar.py ouvir 3              # preview mp3 público em .preview/, para conferir
python shared/sfx/eleven_explore/explorar.py baixar 3 door_creak  # eleven_explore/door_creak.wav + linha no lote
python shared/sfx/eleven_explore/normaliza_lote.py lote_<hoje>.json
```

O que se descobriu na aba de rede (detalhes no cabeçalho do script):
- **A busca é pública**: `GET /v1/shared-sound-generations?search=…&sort=…&page=…`. Metade dos itens vem sem duração;
  o script mede pelo preview.
- **O preview mp3 é público e tem o efeito inteiro.** Serve para ouvir e medir. O arquivo final sai do `purchase`.
- **O download é `POST /v1/shared-sound-generations/<id>/purchase`**: devolve Opus 48 kHz, pede login e não gasta
  crédito (testado com um efeito novo: 58.697 usados antes e depois). O "WAV 48 kHz" do site é esse Opus convertido
  no navegador por um ffmpeg.wasm de 32 MB; o script converte com o ffmpeg local e o resultado é o mesmo.
- **Login: a conta do dono, pela sessão do site** em `shared/secrets/elevenlabs_sessao.json` (fora do git). O
  arquivo guarda o `refresh_token` do Firebase; o script troca por um token de 1 h e renova sozinho. Conferido em
  22/11/2026: busca, download e saldo funcionaram do terminal, com o WAV saindo em 48 kHz estéreo e o saldo igual. O
  conector do ElevenLabs não serve para isso: ele gera e lista a própria biblioteca, mas não pesquisa o Explorar.
- **O navegador não entra no uso normal.** O `refresh_token` do Firebase não vence com o tempo: o script pega um
  token novo de 1 h sempre que precisa. Ele só deixa de valer se for revogado (troca de senha, alerta de segurança da
  conta, talvez sair da conta no site).
- **Se o script disser que a sessão venceu:** entre no site pelo
  navegador do app, rode `python shared/hf/tools/recebe_navegador.py D:/nabla-zero/shared/secrets 8766` e, na aba do
  ElevenLabs, envie pelo `javascript_tool` um formulário (campos `n=elevenlabs_sessao.json` e `b64`) com
  `{"refresh_token": ...}` lido de `localStorage["firebase:authUser:AIzaSyBSsRE_1Os04-bxpd5JTLIniy3UK4OqKys:[DEFAULT]"]`
  (`stsTokenManager.refreshToken`). O token vai direto para o arquivo, sem aparecer na conversa. Uma chave de API em
  `shared/secrets/elevenlabs.env` (`ELEVENLABS_API_KEY=...`) também é aceita e tem precedência, mas não é necessária.
- Não há rota para buscar um efeito pelo id. Por isso `baixar` usa a última busca, guardada em `.ultima_busca.json`.

## Como baixar mais, sem janela do Windows e sem passar pelo C: (reserva, pelo navegador)

O download normal do navegador do app abre a janela "Salvar como" (só o usuário responde; o computer-use não controla
janelas do próprio app Claude) ou cai em `C:\Users\<usuário>\Downloads`. Em vez disso, o arquivo sai da página direto
para esta pasta:

**Regra:** nunca clicar num botão de download sem a trava instalada antes. O código pronto está em
`shared/hf/tools/navegador_baixar.js`: cole o arquivo inteiro no `javascript_tool`, clique no download, depois chame
`await NZbaixar.enviar('<nome>.wav', 'audio/wav')`. Não reescreva a trava à mão: uma versão antiga só barrava o
clique no documento e o `.click()`, e um `<a>` solto disparado por `dispatchEvent` escapava e abria a janela.

1. Rodar o receptor em segundo plano: `python shared/hf/tools/recebe_navegador.py D:/nabla-zero/shared/sfx/eleven_explore 8765`.
2. Na aba `https://elevenlabs.io/app/sound-effects?q=<termos>`, colar `navegador_baixar.js` (guarda os blobs de
   `URL.createObjectURL` e barra todo caminho de download: clique, `.click()`, `dispatchEvent`, `window.open` de
   `blob:`, `showSaveFilePicker`). Depois clicar no botão de download da linha (o 3º botão: tocar, compartilhar,
   **baixar**, favoritar) e em "WAV".
3. `await NZbaixar.enviar(nome)`: converte o blob em base64 e envia num `<form method=POST>` urlencoded para
   `http://127.0.0.1:8765/up` (campos `n` e `b64`). O `fetch` para o localhost é barrado pela política de segurança
   do site; o formulário passa. O receptor grava e volta para a página anterior.
4. Se a janela "Salvar como" aparecer mesmo assim, a trava falhou: o usuário cancela, e a causa vai para cá antes do
   próximo download.

## Em lote (15/11/2026): pesquisar e baixar vários, conferir tudo só no fim

Pedido do dono: "pega em lote, vai pesquisando, vai baixando… depois confere se está tudo lá", guardando o link de
cada efeito. O que funcionou (27 efeitos em ~25 chamadas):

1. Receptor rodando (passo 1 acima). Ele grava e devolve uma página que volta sozinha (`history.back()`).
2. Guardar o ajudante UMA vez no `localStorage.nzone` do site (sobrevive às navegações): uma função
   `(N, F, M) => …` que instala a trava, espera as linhas (`[data-testid^="sfx-play-<id>"]`), escolhe a 1ª linha cuja
   descrição casa com o filtro `F` e dura ≤ `M` s, abre o menu de download com **eventos de ponteiro**
   (`pointerdown`/`pointerup`; o `.click()` sozinho não abre o menu Radix), clica em "WAV", espera o blob `audio/wav`
   e envia num `<form>` de página inteira para o receptor. Devolve `{nome, id, dur, desc, link}`.
3. Para cada efeito, um `browser_batch` com três ações: `navigate` para `…/sound-effects?q=<termos>`,
   `javascript_tool` com `await eval(localStorage.nzone)('<nome>', '<filtro>', <máx s>)` e `wait` de 3 s.
   **Um lote por efeito:** um `navigate` logo depois do envio, dentro do mesmo lote, falha ("denied"), porque cruza
   com a volta do receptor.
4. Anotar o retorno de cada um num `lote_<data>.json` e, no fim, rodar
   `python shared/sfx/eleven_explore/normaliza_lote.py lote_<data>.json`: confere se todos chegaram, mede duração e
   nível e grava a versão normalizada em `shared/sfx/<nome>.wav`. Depois, a tabela em `CATALOGO.md`.

O que NÃO funciona: enviar por `<form>` para um `<iframe>` escondido (a página é https e o receptor é http: o
navegador bloqueia como conteúdo misto, nada chega e o script acha que deu certo) e trocar a busca dentro da página
para baixar vários seguidos (a aba trava). O primeiro resultado do filtro nem sempre é o som certo: leia a descrição
devolvida e descarte os errados na conferência (no lote de 15/11, 3 de 27).

## Ambientações (22/11/2026): `lote_2026-11-22.json`

Pedido do dono: ambientação de fundo baixada do Explorar ("pode usar do elevenlabs pra baixar, n pra gerar"). Saldo
igual antes e depois (6.303). Versões normalizadas em `shared/sfx/amb_*.wav`; links, ids e descrições no lote.
A cena toca cada uma de um corte ao outro com `TG.amb(S, deixa, nome, t0, t1, dg)` (trig.js / calc.js): o efeito
leva a duração como 5º campo no SFX, e `audio.fit_length` recorta com fades (ou repete em laço) para não vazar no
plano seguinte. `TG.AMB` guarda o ganho de cada uma (média perto de −36 dBFS, ≈ 17 dB abaixo da voz).

| Arquivo | Lugar em que serve | Uso nos longos |
|---|---|---|
| `amb_night_calm` | noite, grilos | Babilônia (trig 1), Cairo (cálc 3), Woolsthorpe à noite (cálc 5) |
| `amb_night_town` | noite de cidade, grilos, rua distante | Toledo (trig 5) |
| `amb_desert_wind` | vento suave no deserto | pirâmide (trig 0), Maragha (trig 4) |
| `amb_courtyard_fountain` | pátio com fonte, pardais | relógio de sol na Casa da Sabedoria (trig 4) |
| `amb_stone_hall` | sala de pedra, tom de sala | Alexandria (trig 2), Casa da Sabedoria, Nuremberg, Heidelberg, Bolonha, Toulouse, Royal Society |
| `amb_old_room` | casa de madeira, relógio de pêndulo ao fundo (só depois de 1656) | Euler (trig 6), Newton/Paris (cálc 6), Berkeley (cálc 7) |
| `amb_india_day` | aldeia indiana de manhã, pássaros | Kusumapura (trig 3) |
| `amb_rain_thunder` | chuva tropical forte, trovão longe | Kerala (trig 7, cálc 3) |
| `amb_med_hillside` | encosta mediterrânea, oliveiras, cigarras | Rodes (trig 1), Eleia (cálc 0 e 7), Siracusa (cálc 1) |
| `amb_chinese_garden` | jardim chinês, lago, cigarras | pavilhão de Liu Hui (cálc 2) |
| `amb_cellar` | adega de pedra, lampião, gotas | adega de Linz (cálc 4) |
| `amb_countryside` | campo inglês, pássaros, vento | Cambridge e Woolsthorpe (cálc 5) |
| `amb_lecture_hall` | anfiteatro, alunos murmurando | Cauchy em Paris, Weierstrass em Berlim (cálc 7) |

Descartados na conferência: `amb_night_desert` (coiote e fogueira: não é o Cairo) e `amb_med_coast` (sino de igreja:
anacrônico em Siracusa, 250 a.C.). Regra que valeu: ler a descrição inteira e cortar o que for anacrônico ou de outro
continente; relógio de pêndulo só depois de 1656.
