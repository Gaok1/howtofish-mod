# Besta, gelo e Coruja — design curto

Versão alvo: 1.2.3. Decisões do dono em 14/12/2026 (conversa), mais as minhas marcadas como tal.

## Armas da Geleira
- **Sai a Escopeta Glacial (233) e o Peixe-Espada Congelado (232), inclusive do registro e dos saves.** O dono
  confirmou que ninguém tem esses itens ("o jogo já tem uma 12, não precisa de outra no mesmo estilo"). Os IDs
  e a ordem de rede mudam: todo mundo atualiza junto, como sempre.
- **A Geleira vende só a Besta Baleeira** (assets prontos: `weapon_besta.htfm`, `proj_besta.htfm`,
  `besta.anim.json`, handoff em `~/tmp/claude/howtofish-design-audit/besta/HANDOFF.md`).
  Preço: ~$38.000 (~11 peixes da Geleira) — *decisão minha*.
- A Besta herda o papel de gelo da Escopeta: o virote congela a criatura atingida (mesma lógica de
  `WeaponPowers`, incluindo a carência em chefe).

## Gelo com cara de gelo
- Hoje o congelamento é um bloco de gelo parado em volta do bicho. Passa a ser: **o próprio peixe ganha shader
  de gelo** (azul-claro, brilho frio, geada) e **fica duro** — sem se debater, corpo rígido (juntas travadas),
  em vez do cubo. Ao descongelar, volta o material normal.

## Besta contra a Coruja
- **Não derruba** (com o grupo atirando, ela cairia toda hora).
- **Acerto deixa a Coruja mais lenta** por um tempo: é a janela para o grupo descarregar.
- Para compensar, **a Coruja fica mais rápida no normal** (voo, rasantes): ela não foi feita para esse debuff, e
  por ser menor já fica difícil de acertar.
- *Decisão minha (números de partida, para calibrar em jogo):* voo e rasantes +25% no normal; acerto da Besta
  deixa −40% por 4 s; depois disso ela fica 8 s imune à lentidão (senão o grupo deixaria ela lenta para sempre,
  igual ao problema que o gelo tinha nos chefes).

## Tempo da luta da Coruja
- `BossTime` 420 s → **360 s** ("o do Albatroz mais 1 minuto"; o Albatroz do jogo tem 300 s).
- Vida segue em 85.000 (correção de economia). Pela simulação do melhor kit, com 360 s ela usa ~34% da janela
  sozinho e ~26% em 4, antes de contar o voo mais rápido e as janelas de lentidão. Se no teste ficar apertado
  demais, o primeiro ajuste é baixar a vida para ~75.000.
