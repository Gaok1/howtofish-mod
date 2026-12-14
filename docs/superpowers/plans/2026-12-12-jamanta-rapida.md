# Jamanta-Trovão rápida: plano de implementação

> Execução inline (o usuário aprovou "pode fazer"; regra do projeto: o agente principal escreve o C#).

**Goal:** Jamanta (204) com ~7 m, rasantes rápidos, voos, bater de asas contínuo e ataques com o mesmo alcance em
formato novo.

**Architecture:** `JamantaBrain` passa a mover o corpo sozinho (prefixo em `Manta.UpdateMovement` devolve `false`
enquanto o cérebro controla), escrevendo velocidade e atitude do Rigidbody como o `MegalodonBrain`. O `JamantaPose`
ganha uma camada procedural de batida de asas (alvo de mola das `HingeJoint`) quando nenhum clipe toca. O estado
do `Manta` (`_syncedCurState`) continua sendo trocado (Nadando/Planando) para o jogo tocar respingo, água e vozes
nos clientes. Os efeitos novos vão por `BossFx` (1041, 1061).

**Tech Stack:** C# (Unity 6 Mono), BepInEx 5 + HarmonyX, FishNet. QA pelo DevBridge da cópia
`tmp\boss-qa-game` (`redeploy.ps1 -Island recife`, `run-qa.sh`, `qa_luta jamanta`, `qa_trailer jamanta`).

**Spec:** `docs/superpowers/specs/2026-12-12-jamanta-rapida-design.md`

## Global Constraints

- `ExtraScale` 1,4, que dá ~7 m de envergadura.
- Velocidade de cruzeiro 18 m/s (22 na fase 2).
- Raios: Mergulho 9 m, Descarga 11,5 m, Chicote no setor de 130° atrás de 3 a 15 m, Tempestade 3 m por ponto.
  Danos de hoje.
- Versão 1.1.5. Nada é instalado na pasta do jogo do usuário. Sem commits (o repo não é git).
- Textos e logs em PT-BR.

## Review Focus

1. **Jogador na praia:** ela patrulha a costa (desvio), nunca rasteja.
   Se cair em terra (Mergulho na praia), volta ao mar em saltos em até ~3 s. QA: `DryTime` < 3 s durante a luta.
2. **Congelada pela Escopeta / Rigidbody cinemático:** o cérebro não escreve velocidade (`Stuck`).
3. **Morte no meio do voo ou da troca de fase:** o cérebro se destrói e não deixa `ToggleImmortal(true)` ligado.
4. **Teto de velocidade do jogo** (`GameInfo.MaxAliveCreatureVel`): medido em jogo, é 150 m/s.
   O postfix `P_JamantaMaxVel` saiu, porque não fazia falta.
5. **Spawn em água rasa:** o primeiro tick já verifica a profundidade e salta para a água funda.

---

### Task 1: Tamanho e controle do movimento
- `Content/ModContent.cs`: `ExtraScale = 1.4f` na `jamanta`.
- `Content/JamantaPose.cs`: remove `P_JamantaPoseRoot`/`AfterMovement`. Cria `P_JamantaBase`, um prefixo em
  `Manta.UpdateMovement` que pula o original na 204 viva com cérebro ativo, e `P_JamantaMaxVel`, um postfix em
  `RigidbodySync.SetMaxVel`.

### Task 2: Batida de asas procedural (`JamantaPose`)
- `public void Drive(float hz, float amp, float bias, float bank)` é chamado a cada tick pelo cérebro.
- Sem clipe: o alvo é `bias + amp*sin(fase) ± bank`. Com clipe: o clipe manda.
- O alvo da mola anda no máximo 720°/s, para não dar estalo entre clipe e batida.
- `public float Bob`: seno da fase, para o cérebro ondular o corpo.

### Task 3: Rasantes, voos e volta ao mar (`JamantaBrain`)
- Estados: `Rasante`, `Voo` (balístico, guiado), `Volta` (salto para a água funda, teletransporte se nada achar).
- Sondas `Seabed`/`Deep`/`Clear` como no Megalodon, com o fundo mínimo de 1,8 m.
- Contadores para o QA: `Passes`, `Leaps`, `Returns`, `MaxSpeed`, `DryTime`, `FlightHits`.
- `public static string Force` permite forçar o próximo ataque.

### Task 4: Ataques remodelados
- Mergulho voando até o ponto travado, onda de 9 m.
- Descarga com anel que corre até 11,5 m: o dano vale na passagem da frente da onda.
- Chicote com meia-lua de raios (evento 1041 com a direção de trás).
- Tempestade com salto.
- Cliente (`BossFx`): anel e faíscas da Descarga, meia-lua do Chicote, respingo de queda 1061 e onda do Mergulho
  com 9 m.
- `boss_sfx.json`: sons de 1041 e 1061.

### Task 5: QA e versão
- `qa_luta jamanta`: checa movimento (velocidade ≥ 15, rasantes ≥ 2, salto ≥ 1, `DryTime` < 3) e usa `Force` nos
  ataques.
- `qa_trailer jamanta` ganha a tomada `rasante`.
- `Plugin.Version` 1.1.5 + LEIA-ME/README + `docs/boss_fights.md` §3.
- Verificação: `redeploy.ps1 -Island recife`, depois `run-qa.sh 400 "qa_luta jamanta"` com tudo PASSOU.
  Depois `qa_trailer jamanta` e uma folha de contato (`sheet.py`) para conferir a fluidez a olho.
