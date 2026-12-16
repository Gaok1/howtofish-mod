# Brief: direção criativa da expansão de domínio (Maré Invertida) — liberdade total no visual

Você agora é o **diretor de arte e de efeitos** da expansão de domínio da Arena. O usuário pediu que você tenha
liberdade criativa ("Astra domina isso"). Nesta rodada você pode **modelar, gerar texturas, mexer no Blender e
escrever o C# da camada visual**. O Claude cuida do servidor, dos tempos, da rede e dos testes, e revisa o resultado.

## O que o usuário quer e por que o atual não serve
Referências: Gojo contra Jogo (*Jujutsu Kaisen*, ep. 7, Unlimited Void) e a sombra que envolve o mundo enquanto
transforma o lugar. Quem cria a arena invoca o domínio com uma luz envolvente, rápida e cheia de efeitos. Tem de
parecer **feitiço e realidade distorcendo, uma expansão do espaço-tempo**.

Reclamações do usuário depois de jogar:
- "dá pra ver que são modelos crus girando até na expansão de domínio";
- "a bola preta que faz o domínio... não quero um modelo sólido, quero que seja parecida de fato com uma expansão do espaço-tempo";
- "dá pra ver que o rachado na expansão não é real... é um objeto colocado lá";
- antes: "e os sons?" (já resolvido: sons novos em `assets/sounds/mare_*.wav`, ver abaixo).

Leia `docs/superpowers/specs/2026-12-15-mare-dinamica-design.md` e `2026-12-15-mare-capricho-design.md`. Eles
descrevem a sequência e o que já foi tentado. A sequência e os tempos ficam. **O visual é seu.**

## Sequência e tempos (não mude, é o servidor)
- Abertura `OpenTime = 2,4 s`.
  - 0 a 0,6 s: invocação no criador.
  - 0,6 a 2,2 s: a frente vai de 0 ao alcance (`FrontRadius(age, reach)` em `Arena.Domain.cs`).
- Cada jogador é teleportado ao convés (origem + 320 m) quando a frente o alcança, a partir de 14 m (`SwallowAt`).
  O jogador fica livre o tempo todo.
- No convés (`Phase.Countdown`/`Preview`), o convés se monta em cerca de 2 s e depois vem a contagem de 5 s.
- Ruptura `CloseTime = 2,6 s`, depois volta à ilha. A sombra recua na ilha por 1,6 s.

## Onde está o visual hoje (C#, em `src/ArquipelagoPerdido/Content/`)
| arquivo | o que faz |
|---|---|
| `Arena.Sombra.cs` | ilha: raiz `shade`, mancha no chão (malha gerada), cúpula `fx_mare_barreira`, invocação, choque, água subindo, casco, objetos que sobem (cópias visuais), escurecimento só do sol, recuo |
| `Arena.Feitico.cs` | Volume URP próprio (lente, aberração, bloom, vinheta), empurrão de FOV e tremor, materiais aditivos (`Energy`), runas, fitas, plâncton, colunas de água, raios (`Vfx.Bolt`), faíscas, ecos dos objetos, sons (`Cue`/`CueAt`), respingos do convés, cachoeiras e raios da ruptura |
| `Arena.Unfold.cs` | convés: tabuado e plateia divididos em pedaços que sobem, barreira do convés em painéis, redemoinho, bolhas, clarão (véu de UI curto) |
| `Arena.Tide.cs` | monta o convés (`BuildDeck`), céu (`Sky`), baleia e cardume, ruptura (`crack` = `fx_mare_ruptura`, `shards` = `fx_mare_estilhaco`) |
| `Arena.Vazio.cs` | **rascunho do Claude, não ligado**: bolha de espaço-tempo gerada em código (horizonte que encara a câmera, anel de luz, malha que ondula, céu de estrelas por dentro, rasgo no convés). Use, mude ou apague |
| `Vfx.cs`, `Assets/Htfm.cs`, `Assets/ModMaterials.cs` | utilitários: raios, anéis, partículas, respingos, carga de `.htfm`, materiais do jogo e paleta |

Modelos em `assets/models/` (`fx_mare_*`, `mare_*`). Sons prontos e normalizados:
`mare_invocacao`, `mare_sombra`, `mare_fechamento`, `mare_engolido`, `mare_distorce`, `mare_levita`, `mare_volta`,
`mare_conves`, `mare_racha`, `mare_torrente`, `mare_pilar`, além dos antigos `mare_abertura` e `mare_ruptura`. Pode
trocar onde e quando cada um toca.

## Limites técnicos (não negociáveis)
1. **Sem shader próprio**: o mod não compila shader nem carrega AssetBundle. Use o que existe:
   - `Universal Render Pipeline/Unlit` (opaco, transparente ou aditivo por `_Surface`/`_Blend`/`_SrcBlend`/`_DstBlend`; veja `Energy` e `Veil`);
   - `Universal Render Pipeline/Lit`;
   - os materiais do jogo (`ModMaterials`);
   - o pós-processamento URP **num Volume próprio**. Nunca altere `GameInfo.GlobalVolume.profile`; o Cemitério depende dele.

   Malhas e texturas geradas em C# em tempo de execução são permitidas e encorajadas, assim como animar vértices,
   UV e cor por quadro.
2. **Não mexa em servidor, rede, regras ou tempos**: `Arena.cs`, `Arena.Domain.cs` e `Arena.Client.cs`, exceto
   ler `Seen.*`. Não mexa nos colisores e marcadores de `mare_conves`/`mare_plateia`. Não toque em arquivos do Museu
   (`VillageMarket*`, `Progress*`, `ModContent.cs`, `DevBridge.Museu.cs`, `DevBridge.Qa.cs`) nem no README.
3. **Névoa e céu do jogo não se mexem** (o jogo e o Cemitério brigam por eles). O sol pode escurecer, como hoje.
4. **Tudo o que for criado em tempo de execução é destruído no fim.** Objetos, malhas, materiais, texturas não
   cacheadas, Volume. Os originais escondidos voltam. Nada de imagem parada em tela cheia (o véu do clarão tem no
   máximo 0,6 s). O jogador anda e olha o tempo todo.
5. **Sem z-fighting**: `blender --background --factory-startup --python tools/zfight.py -- <htfm> --limite 0.025 --escala <tamanho em jogo>` limpo
   em todo modelo novo ou mudado.
6. **Desempenho**: nada de alocação grande por quadro nem dezenas de milhares de raycasts por quadro. A abertura
   inteira não pode travar o jogo.
7. Textos novos em PT e EN (`ModText.Pick`), se houver.

## Contrato com os testes
`src/ArquipelagoPerdido/Dev/DevBridge.Apostas.cs` (`QaMare`, `QaMareFar`, `QaMareLeave`, `QaMareBroken`,
`QaMareBoat`) usa estes membros de `Arena`:
`SombraAlive, SombraLifted, LightOnEye, LightInfo, DevShowShade, DevClearAll, DevLiftedSources, DevCandidates,
DevRoofCells, SombraBegins, DevBreakSombra, SombraRadius, DevEndAbrupt, DevResetFlash, UnfoldProgress, UnfoldDrop,
FlashAlpha, FlashPeak, SpellAlive, SpellLens, SpellPieces, EchoCount, SpellMaterials, VoidLayers, SolidPanels,
DeckTear`.
- Mantenha as garantias:
  - limpeza total no fim;
  - perfil do jogo intacto;
  - névoa intacta e sol restaurado;
  - originais religados;
  - clarão curto;
  - convés montando de baixo;
  - sem laço em falha (uma tentativa por domínio).
- Se o seu desenho mudar o que um teste visual espera (por exemplo `SpellPieces`, `SolidPanels`, `DeckTear`,
  `EchoCount`), adapte o teste ao novo desenho no mesmo arquivo, **sem afrouxar as garantias acima**, e diga o que
  mudou.
- Pode acrescentar fotos (`Eye`, `Outside`, `PostCam`) em qualquer momento.

## Como compilar, instalar e testar (Linux)
- Compilar: `$(ls -d /nix/store/*-dotnet-sdk-wrapped-8.0.4*/bin/dotnet | sort | tail -1) build src/ArquipelagoPerdido/ArquipelagoPerdido.csproj -c Release -p:GameDir="$HOME/.local/share/Steam/steamapps/common/How to Fish/How to Fish"`
- Instalar e abrir: os roteiros `~/tmp/claude/2026-12-15-mare-dinamica/dev.sh` (compila e copia DLL e assets; o jogo
  tem de estar fechado) e `launch.sh` (abre pela Steam e espera a ponte do DevBridge).
  - Antes, ponha `AutoStart = solo:recife` na config `.../BepInEx/config/gaok1.howtofish.arquipelagoperdido.cfg`.
    As linhas terminam em CRLF: o sed tem de casar o `\r`.
- Testar: `tools/qa.sh 500 "qa_reset" "qa_mare" "qa_mare_cancela" "qa_mare_sai" "qa_mare_longe" "qa_mare_quebra" "qa_mare_barco" "qa_arena" "qa_resumo"`.
- Fotos em `.../BepInEx/plugins/ArquipelagoPerdido/dev/out/*.png`. **Olhe as fotos e itere** até ficar com cara de
  feitiço e espaço-tempo, de dentro e de fora, em cada momento: invocação, sombra, engolimento, convés se abrindo,
  ruptura e volta.
- No fim, faça sempre isto:
  - feche o jogo com `tools/qa.sh 20 "dominio quit"`;
  - volte a config para `AutoStart = ` (vazio, com `\r`);
  - confira em `~/.local/share/Steam/steamapps/compatdata/4001890/pfx/user.reg` que
    `Screenmanager Resolution Width_h182942802` e `Height_h2627697771` não ficaram em `00000001`.
    Se ficaram, volte para `00000780`/`00000438` e `Use Native` `00000001`, com o wineserver parado.
- Se o sandbox não deixar abrir o jogo, diga isso no relatório e entregue compilado, com as prévias do Blender.

## No fim, responda
- A direção visual escolhida, em poucas linhas: o que cada momento mostra.
- Arquivos mudados e criados.
- Resultado do QA (RESUMO) e lista de fotos.
- Saída do `zfight.py` dos modelos novos.
- Testes que mudaram de expectativa e por quê.
- O que não conseguiu fazer.
