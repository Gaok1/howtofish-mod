# Maré Invertida: capricho de efeitos, sons e textura piscando

Adendo a `2026-12-15-mare-dinamica-design.md`, combinado em conversa em 15/12/2026, depois de o usuário jogar a primeira versão.

## Por quê

O usuário disse: "dá pra ver que são modelos crus girando até na expansão de domínio, onde deveria parecer feitiço e realidade distorcendo com ricos EFX". Também perguntou "e os sons?" e avisou que tem "textura piscando na arena".

Diagnóstico:

- **Objetos que sobem.** São cópias simples girando. Não há brilho, rastro nem dissolução.
- **Cúpula.** É uma malha com o material comum. De fora, parece um globo cinza.
- **Clarão.** É um retângulo branco de interface.
- **Tela.** Não sente o feitiço.
- **Sons.** Nenhum novo. Só `mare_abertura` e `mare_ruptura`, que já existiam.
- **Textura piscando.** O `tools/zfight.py` acha faces paralelas a 1–20 mm umas das outras:
  - `mare_conves`: rosa dos ventos, tabuado e ferragens contra si mesmos, tabuado contra o piso e selos contra a rosa;
  - `mare_plateia`: galeria contra painéis, a 12 mm;
  - `mare_firmamento`: correntes.

  É z-fighting das próprias malhas.

## Decisões

O usuário aprovou a proposta em conversa e pediu sons selecionados pela busca do ElevenLabs, "deixando profissional".

1. **Realidade distorcendo.** Um Volume URP próprio, global e de prioridade alta, com perfil próprio:
   - Lens Distortion, Chromatic Aberration, Bloom, Vignette e Color Adjustments, com o peso animado em cada momento.
   - O perfil do jogo (`GameInfo.GlobalVolume`) nunca é alterado. O Cemitério já usa esse perfil e o restaura sozinho.
   - O Volume some no fim.
   - Somam-se um empurrão de FOV e um tremor de câmera na invocação, no fechamento, no engolimento e na ruptura.
   - Intensidade moderada, sem enjoo.
2. **Feitiço.** Arte nova do Codex:
   - selos rúnicos em camadas, girando em sentidos opostos;
   - fitas de energia subindo pela cúpula;
   - colunas de água subindo do mar ao céu;
   - cachoeiras caindo das rachaduras na ruptura;
   - nuvem de plâncton brilhante.

   No código:
   - raios entre o chão e a cúpula (`Vfx.Bolt`);
   - pele de energia aditiva pulsando sobre a cúpula;
   - orla do chão soltando faíscas.
3. **Objetos tomados.** Cada objeto ganha uma casca ciano aditiva e três ecos que ficam para trás, como imagens residuais. Ele estica e se desfaz em faíscas puxadas para a parede da cúpula. Na volta, as faíscas recompõem o objeto e ele cai no lugar.
4. **Convés.**
   - Cada anel do tabuado que sobe solta um respingo e um anel de espuma.
   - Os painéis da barreira se desfazem em faíscas, em vez de só encolher.
   - O clarão branco chapado dá lugar a um pico de distorção, aberração e bloom, com um véu ciano curto de alfa máximo 0,85.
5. **Sons.** Vêm do Explorar do ElevenLabs (`tools/sons.py`, sem gastar crédito) e são preparados com `tools/prepara_som.py`: mono, 44,1 kHz, silêncio cortado, pico em −1 dB. São um por momento:

   | Momento | Som |
   | --- | --- |
   | Invocação | carga e explosão |
   | Sombra | estrondo grave que se espalha |
   | Fechamento | batida grave |
   | Engolimento | mergulho abafado |
   | Convés | madeira rangendo e respingo |
   | Objetos | brilho de levitação |
   | Ruptura | vidro rachando e água despencando |
   | Volta | respingo |

   A escolha é minha, pelas descrições e pela medição. O formulário `tools/escolher_sons.py` fica disponível para o usuário trocar.
6. **Textura piscando.** O Codex reexporta `mare_conves`, `mare_plateia` e `mare_firmamento`, e os efeitos que usam escala grande, até passarem em `tools/zfight.py --limite 0.025`, medido no tamanho em que o jogo desenha.
   - Nomes, materiais, colisores e marcadores continuam os mesmos.
   - As partes com colisor não se movem. Sobem as camadas visuais.

## Abordagens

- **Escolhida:** Volume URP próprio, mais arte nova e materiais aditivos do `Universal Render Pipeline/Unlit` (`_Surface` transparente, `_SrcBlend` SrcAlpha, `_DstBlend` One), tudo com shaders do jogo.
- **Descartada: shader de distorção próprio.** O mod não compila shader.
- **Descartada: mexer no perfil de pós-processamento do jogo.** Briga com o Cemitério, como aconteceu com a névoa.

## Como validar

- QA no jogo:
  - o Volume existe e pesa durante a sombra, e some no fim;
  - o perfil do jogo fica igual antes e depois;
  - ecos e faíscas existem durante a subida e nada sobra no fim;
  - os sons novos estão registrados no `ModSounds`.
- Fotos do olho do jogador e de fora em cada momento.
- `tools/zfight.py` limpo nos modelos reexportados.
