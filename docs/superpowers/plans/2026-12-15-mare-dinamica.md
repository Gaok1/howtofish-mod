# Maré Invertida dinâmica Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Trocar a janela de tela da Maré Invertida por uma transformação de cenário em 3D: invocação de luz, sombra que engole a ilha, teleporte escondido num clarão e convés que se monta, com o jogador livre o tempo todo.

**Architecture:** O servidor continua dono das fases e do teleporte e passa a mandar o alcance da frente (`Reach`), teleportando cada jogador quando a frente o alcança. O cliente ganha `Arena.Sombra.cs` (efeitos da ilha, com relógio próprio para o recuo) e `Arena.Tide.cs` perde a janela e passa a montar o convés no mundo. A arte nova vem do Codex (`gpt-6.3-astra`, `high`), só modelagem e efeitos.

**Tech Stack:** C# 9, net472, Unity URP (só shaders do jogo), FishNet, Harmony, BepInEx, DevBridge; Blender 5.1 + `blender/htflib.py`.

**Spec:** `docs/superpowers/specs/2026-12-15-mare-dinamica-design.md` (e `2026-12-13-mare-invertida-design.md` para o resto da arena)

## Global Constraints

- Cerca de 4 s do clique ao convés fechado; `OpenTime = 2.4f`, `CloseTime = 2.6f`; invocação 0–0,6 s, sombra 0,6–2,2 s.
- Clarão de troca: no máximo 0,6 s na tela. Nenhuma imagem parada em tela cheia além dele.
- Convés continua em `origin + Vector3.up * 320`; piso, slots, colisores e regras não mudam.
- Objetos que sobem: só cópias visuais, no máximo 48, sem `isPartOfStaticBatch`, nada maior que 9 m, sem jogadores/barco/itens de rede; originais religados no fim.
- Luz e névoa restauradas exatamente aos valores do jogo depois do recuo.
- Textos novos em PT e EN (`ModText.Pick`).
- Build: `/nix/store/*-dotnet-sdk-wrapped-8.0.4xx/bin/dotnet build src/ArquipelagoPerdido/ArquipelagoPerdido.csproj -c Release -p:GameDir="$HOME/.local/share/Steam/steamapps/common/How to Fish/How to Fish"`. Nunca `build.ps1`.
- Não tocar nos arquivos do Museu em andamento (`VillageMarket*`, `DevBridge.Museu.cs`, `Progress*`, `ModContent.cs`). Sem commit: o usuário fecha a versão.
- Codex não escreve C#. Só `blender/props/mare_dinamica.py`, o brief e os `.htfm` listados.

## Review Focus

- Jogador já no barco ou dirigindo quando a frente chega: sai do volante e vai para o convés; na volta, reaparece no barco (`Home.OnBoat`). Teste: QA no barco do Recife.
- Prévia cancelada no meio da sombra (Desfazer domínio durante Opening): sem cópia de objeto sobrando, luz e névoa de volta. Teste: `qa_mare_cancela`.
- Duas prévias seguidas: o segundo ciclo não acumula cópias nem herda a névoa escurecida do primeiro. Teste: `qa_mare` roda o ciclo duas vezes.
- Ilha do jogo base com geometria em static batch: nenhuma exceção, e o log diz quantos objetos subiram. Teste: `qa_mare` numa ilha base.
- Cliente sai da sala (OnStopClient) no meio: `ClearRing` e o fim da sombra religam os originais. Teste: chamada direta de `Arena.DevClearAll()` no meio da sombra.

---

### Task 1: Arte da sombra (Codex)

**Files:**
- Create: `blender/props/BRIEF_mare_dinamica.md` (eu escrevo)
- Create (Codex): `blender/props/mare_dinamica.py`, `assets/models/fx_mare_{invocacao,choque,barreira,cheia,bolhas,redemoinho}.htfm`, `build/previews/mare_dinamica.png`

**Interfaces:**
- Produces: partes nomeadas que o C# anima. `fx_mare_invocacao`: `01_Coluna`, `02_Raios`, `03_Selo`, `04_Fagulhas`. `fx_mare_choque`: `01_Anel`, `02_Espuma`. `fx_mare_barreira`: `Painel_01`…`Painel_NN` (default, escuro) + `Veios` (glow) + `Borda` (glow), esfera de raio 1 m centrada na origem, de Y −0,3 a 1. `fx_mare_cheia`: `01_Agua` (glass), `02_Espuma` (glow), raio 1 m em Y 0. `fx_mare_bolhas`: `01_Bolhas`. `fx_mare_redemoinho`: `01_Espiral` (default), `02_Crista` (glow), raio 1 m, altura 1 m.

- [ ] **Step 1:** Escrever o brief, no padrão de `BRIEF_arena.md`: o uso no jogo, a tabela de partes, a escala nominal, a paleta, os limites de triângulos e a prévia.
- [ ] **Step 2:** Rodar em segundo plano: `codex exec -m gpt-6.3-astra -c model_reasoning_effort="high" -s workspace-write -C <repo> "<leia o brief>" -o ~/tmp/claude/2026-12-15-mare-dinamica/codex_final.md`.
- [ ] **Step 3: Verificar.** Um script em Python lista as partes, o material e os triângulos de cada `.htfm`. Esperado: todos os nomes acima presentes. Olhar a prévia com Read.

### Task 2: Servidor engole cada um na sua vez

**Files:**
- Modify: `src/ArquipelagoPerdido/Content/Arena.cs` (State: `Reach`; leitura e escrita)
- Modify: `src/ArquipelagoPerdido/Content/Arena.Client.cs` (`Seen.Reach`)
- Modify: `src/ArquipelagoPerdido/Content/Arena.Domain.cs` (tempos, `reach`, teleporte por jogador, yaw)
- Test: `src/ArquipelagoPerdido/Dev/DevBridge.Apostas.cs` (`qa_mare`)

**Interfaces:**
- Produces: `private static float FrontRadius(float age, float reach)`, em que age é o tempo desde o início da abertura e o retorno é `reach * SmoothStep(0,1,(age-.6f)/1.6f)`. `Seen.Reach`. `internal const float OpenTime=2.4f, CloseTime=2.6f`, públicos para o QA.

- [ ] **Step 1: Teste `qa_mare`.** Prévia na Recife. Aos 0,3 s da abertura: `Ok(Arena.Seen.Phase==Arena.Phase.Opening && Vector3.Distance(p.Transform.position,pos0)<3f,"ainda na ilha na invocação")`. Ao fim da abertura: `Ok(Mathf.Abs(p.Transform.position.y-Arena.Seen.Center.y)<12f,"no convés")` e `Ok(Mathf.Abs(Mathf.DeltaAngle(yaw0,p.CamObject.eulerAngles.y))<8f,"olhar mantido")`. Depois Cancel, e na volta `Ok(Vector3.Distance(p.Transform.position,pos0)<2f,"de volta")`.
- [ ] **Step 2:** Rodar e ver falhar o "olhar mantido", porque hoje `Move` vira o jogador para o centro.
- [ ] **Step 3: Implementar.** `reach` é calculado em `Prepare`: o máximo da distância XZ entre a origem e cada `Online`, mais 4, com mínimo 30. Na `Phase.Opening`, a cada tick, chamar `Move(p,!Active(p),keepYaw:true)` para quem tem `FrontRadius(age,reach) >= dist` e ainda não tem `h.Moved`. No fim, mover quem sobrou. `Move` ganha o parâmetro `bool keepYaw=false`.
- [ ] **Step 4:** Build, instalar e rodar `tools/qa.sh 90 "qa_reset" "qa_mare" "qa_resumo"`. Esperado: `RESUMO: N passou, 0 falhou`.

### Task 3: Sombra na ilha

**Files:**
- Create: `src/ArquipelagoPerdido/Content/Arena.Sombra.cs`
- Modify: `src/ArquipelagoPerdido/Content/Arena.Tide.cs` (`ClientTick` chama `SombraTick`, `ClearRing` chama `ClearSombra(true)`)
- Test: `DevBridge.Apostas.cs` (`qa_mare`, `qa_mare_cancela`)

**Interfaces:**
- Consumes: `FrontRadius`, `Seen.Reach/Origin/Phase/EndsAt`, `Model(id,parent)` (Tide).
- Produces: `private static void SombraTick()`, `private static void ClearSombra(bool now)`, `internal static int SombraLifted` (cópias vivas), `internal static bool SombraAlive`, `internal static void DevClearAll()`.

- [ ] **Step 1: Teste no `qa_mare`.** No meio da sombra (age 1,6 s): `Ok(Arena.SombraAlive,"sombra no mundo")`, `Log` de `SombraLifted`, `Ok(GameObject.Find("Maré")==null,"sem janela de tela")`. 2 s depois da volta: `Ok(!Arena.SombraAlive && Arena.SombraLifted==0,"sem cópia sobrando")`, `Ok(fog0==RenderSettings.fogColor && Mathf.Abs(sun0-sun.intensity)<1e-3f,"luz e névoa de volta")`. `qa_mare_cancela` pede Cancel aos 1,0 s e confere o mesmo.
- [ ] **Step 2:** Rodar e ver falhar `sombra no mundo`.
- [ ] **Step 3: Implementar.** Raiz `"Sombra da Maré"` na origem.
  - Mapa de alturas: grade de 2 m até `Reach+6`, com `Physics.Raycast` de cima na camada Level, feito uma vez quando aparece a fase Preparing ou Opening.
  - Mancha: malha polar de 128 raios × 20 anéis, recalculada por quadro a partir da grade, com borda em tentáculos `1+.06*sin(9a)+.04*sin(23a+age)`. A UV vai num pixel escuro da paleta (`Htfm` default).
  - Cúpula: `fx_mare_barreira` com escala de raio igual à frente e veios piscando.
  - Também: invocação de 0 a 0,6 s, choque, cheia subindo 1,5 m e gotas.
  - Objetos: os `MeshRenderer` ativos dentro de `Reach` (sem filhos de `Player`, `Boat`, `ItemObject` ou `NetworkObject`, sem static batch e com bounds ≤ 9 m), os 48 mais próximos. Quando a frente passa por um deles, esconde o original e solta uma cópia que sobe girando.
  - Luz: o sol (`RenderSettings.sun` ou o primeiro Directional) e a névoa interpolam até 35% e azul-escuro. O valor original é guardado na entrada.
  - Recuo: em `Closing` ou `None` com a sombra viva, inverte por 1,6 s, as cópias descem, e no fim `ClearSombra(true)`.
- [ ] **Step 4:** Build, instalar, `tools/qa.sh 120 "qa_reset" "qa_mare" "qa_mare_cancela" "qa_resumo"`. Esperado: 0 falhas. Olhar as fotos `mare_sombra_*`.

### Task 4: Convés que se abre e ruptura em 3D

**Files:**
- Modify: `src/ArquipelagoPerdido/Content/Arena.Tide.cs` (tirar `TideWindow`, `View`, `second`, `buffer`, `portal`; montar o convés, o clarão e a ruptura)
- Test: `DevBridge.Apostas.cs` (`qa_mare`)

**Interfaces:**
- Consumes: `fx_mare_barreira`, `fx_mare_redemoinho`, `fx_mare_bolhas` e as partes de `mare_conves`/`mare_plateia`.
- Produces: `private static void Flash(bool on)`, `internal static float FlashAlpha`, `private static void UnfoldTick(float since)`, em que `since` é o tempo desde a chegada do jogador local ao convés.

- [ ] **Step 1: Teste no `qa_mare`.** No convés aos 0,5 s da chegada: `Ok(Arena.UnfoldProgress>0 && Arena.UnfoldProgress<1,"convés se montando")`. Aos 3 s: `Ok(Arena.UnfoldProgress>=1,"convés fechado")`. No clarão: `Ok(Arena.FlashAlpha<=0.01f,"clarão some")` 0,8 s depois da troca. Um `Shot` em cada momento.
- [ ] **Step 2:** Rodar e ver falhar, porque `UnfoldProgress` ainda não existe.
- [ ] **Step 3: Implementar.**
  - A divisão em anéis (`02_Tabuado`, `03_Rosa_dos_ventos`, `06_Ferragens`, `04_Selos_de_espuma`) e setores (`03_Paineis`, `04_Vergas`, `05_Flamulas`, `06_Lampioes`, `07_Mare_viva`) é feita em código, pelo centroide de cada triângulo, com 6 anéis e 8 setores. As partes com colisor só têm o renderer escondido até o anel correspondente subir.
  - A barreira do convés tem raio 44 m e cada painel se afasta pela normal e encolhe.
  - O redemoinho sobe de Y 0 a 18 m.
  - O clarão é uma `Image` em canvas overlay. Entra em 0,1 s quando a frente alcança o jogador local e sai em 0,25 s quando ele está a mais de 100 m da origem, com teto de 0,6 s.
  - A ruptura reaproveita `crack` e `shards` sem câmera extra. Tem a água do `fx_mare_cheia` subindo no convés e um clarão quando faltam 0,15 s.
- [ ] **Step 4:** Build, instalar, `tools/qa.sh 120 "qa_reset" "qa_mare" "qa_resumo"`. Olhar todas as fotos com Read e iterar até o convés e a sombra ficarem legíveis.

### Task 5: Ilha base, barco e pacote

**Files:**
- Test: `DevBridge.Apostas.cs` (`qa_mare` com um argumento de ilha)
- Modify: `README.md` (uma linha nas novidades da arena)

- [ ] **Step 1:** Rodar `qa_mare` numa ilha do jogo base e registrar `SombraLifted`. Esperado: 0 falhas.
- [ ] **Step 2:** QA com o jogador no barco do Recife. Esperado: volta no barco.
- [ ] **Step 3:** Atualizar o README, reinstalar e devolver `AutoStart` vazio na config.
