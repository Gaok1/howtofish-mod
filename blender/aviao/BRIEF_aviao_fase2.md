# Brief: avião do Hélio, FASE 2 (variante escolhida → modelo final + inacabado + chaves)

Mesmo projeto e mesmas regras de `blender/aviao/BRIEF_aviao.md` (leia de novo as seções de estilo, eixos e o contrato da
seção 1). A fase 1 entregou `aviao_A/B/C.htfm`; o usuário escolheu a **variante {{LETRA}}** {{AJUSTES}}.
O C# já está pronto e lê o contrato: não mude nomes de partes, `piv_*`/`eixo_*` nem marcadores, só o desenho.

## Entregas

1. **`assets/models/aviao.htfm`** (script `blender/aviao/aviao.py` ou reaproveitando o da variante): a variante
   escolhida polida, no MESMO contrato. Aproveite para:
   - conferir o cockpit em primeira pessoa com a câmera do jogo (olho a 1,65 m acima de `piloto`, FOV vertical ~60°,
     olhando reto e 12° para baixo): nada da estrutura cortando o meio da vista, painel legível;
   - {{RETORNO_QA}}
2. **`assets/models/aviao_inacabado.htfm`** (seção 2 do brief da fase 1), feito A PARTIR do `aviao.htfm`: mesma origem
   e escala, sem as penas nas asas, motor na bancada, hélice no chão. Ele fica no marcador `aviao_inacabado` da oficina
   (`prop_hangar_aviao.htfm`), então confira numa cena com a oficina que cabe e assenta no cavalete.
3. **`assets/models/item_chave_aviao.htfm`**: as chaves que o Hélio estende na mão quando a missão acaba: chave de osso
   ou de ferro velho num chaveiro com uma pena de coruja pequena e um cristal (`glow` pouquinho). ~0,18 m de comprimento,
   origem no centro, axis `"world"`, ≤ 400 triângulos.
4. Prévias em `build/previews/aviao/final/`: `aviao_34.png`, `aviao_folha.png`, `aviao_escala.png`,
   `aviao_cockpit_fp.png`, `aviao_cockpit_34.png`, `aviao_pecas.png`, `aviao_giro.mp4` (8–10 s, 1280x720, hélice
   girando e superfícies mexendo), `aviao_inacabado.png` (oficina com o inacabado, o Hélio e o boneco), `chaves.png`.

## Saída final
Igual à fase 1: arquivos, triângulos, a tabela de `piv_*`/`eixo_*` e marcadores principais do `aviao.htfm`, e o que mudou
em relação à variante da fase 1.
