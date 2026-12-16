# Brief: gatling de arpões, rodada 3: o ARPÃO SE TRANSFORMA

Leia antes `BRIEF_gatling_conceitos.md` (rodada 1) e `BRIEF_gatling_conceitos2.md` (rodada 2). O que é, o porquê, os
limites técnicos (a mira livre, primeira pessoa, só arquivos novos, sem git), o encaixe com o carregador e o formato
da resposta continuam valendo. Veja o que você entregou em `build/previews/gatling2/comparacao.png`.

## O problema da rodada 2 (palavras do usuário)
"O arpão vira só um pão sem função. Os modelos da parte 2 são só um acoplamento em que o arpão em si não faz nada, aí
perde um pouco o sentido. A adaptação deve envolver a manivela do arpão: ele deve **se transformar** na gatling. Pode
mudar a manivela (como se fosse um acessório a mais) e modificar o cano do arpão, adicionando sei lá o quê. **Mas
quero animação de transição.**"

Ou seja, a gatling **não é uma máquina pendurada no arpão**. Ela **é o arpão reconfigurado**: as peças que ele já
tem mudam de função, e algumas peças novas se encaixam nelas. Quem olha tem de reconhecer o mesmo arpão,
transformado.

## As peças do arpão que você deve reaproveitar
Estão em `arpao()` de `blender/weapons/weapons_v2.py`, com os ossos entre parênteses:
- **Carretel de corda com manivela** (osso `Mag`): fica no lugar do pente, sob a caixa da culatra (y −0,093 a 0,008;
  z −0,115 a −0,02). A manivela é um braço de ferro com punho de madeira clara, do lado esquerdo (x −0,034 a −0,05),
  o lado da câmera.
  - **Esta é a manivela da gatling.** Pode ganhar um acessório (braço mais longo, punho maior, catraca, contrapeso),
    mas o eixo é o do carretel.
- **Corda:** ela já sai do carretel e vai até o **olhal sob a boca do cano**.
  - Sugestão do Claude, use se gostar: a corda (ou uma corrente que a substitua) vira a **correia de transmissão**.
    A manivela gira o carretel, e o carretel puxa a correia, que gira o conjunto de tubos na ponta, como uma polia.
- **Cano de latão** com aros de ferro e boca alargada, a **massa de mira** perto da boca e o **fuste de madeira**
  sob o cano, onde a mão esquerda apoia (y 0,03 a 0,25).
  - O cano vira o **eixo** ou o **núcleo** da gatling: tubos que se abrem em volta dele, uma luva que desliza do
    fuste para a frente e vira tambor, aros que giram, o que você inventar.
  - "**A roda na ponta**" (sugestão do usuário na rodada 2) continua bem-vinda.
- **Ferrolho** (osso `Bolt`), **trava do carretel** (`MagRelease`) e **gatilho** (`Trigger`): podem participar da
  transformação, como puxar a trava para soltar o mecanismo ou o ferrolho travar o tambor.
- **O arpão grande na boca** (parte `harpoon`, osso `Mag`): na transformação ele sai do caminho ou vira o eixo
  central.
- **O carregador de mola**, se comprado (`arpao_mag.py`, peças `weapon_arpao_mag_*`): sai ou se dobra na
  transformação e volta na volta.

## A animação de transição é o centro desta rodada
- **Arpão → gatling em ~1,2 s** e **gatling → arpão em ~1 s**, em primeira pessoa, com a mão esquerda trabalhando.
  Por exemplo: destravar, girar a manivela uma vez para armar e as peças se abrirem e travarem.
- Peças deslizam, giram em dobradiças e se encaixam. **Nada surge do nada nem some no ar.** Peças novas podem
  sair de dentro do fuste, de baixo do cano ou de um estojo preso na coronha, mas o caminho delas tem de ser visível.
- Duas variantes: **com** carregador (ele sai primeiro) e **sem**. O resultado final é o mesmo.
- Entregue **tiras de 6 a 8 quadros** da transformação e da volta, em primeira pessoa **e** em perfil, mais um GIF de
  cada. O GIF aqui é obrigatório.

## O que continua da crítica da rodada 2
- **Silhueta clara**, não uma pilha de peças: 2 ou 3 formas fortes, com o tambor de tubos na ponta lendo como
  gatling em meio segundo. Desenhe antes as silhuetas em preto chapado em `build/previews/gatling3/silhuetas.png`.
- **Primeira pessoa:** a manivela (a do carretel, transformada) e a mão nela são as estrelas, o tambor aparece na
  ponta e a mira fica livre.
- **Cor:** massa de ferro escuro, ferrugem como acento, metal gasto e claro onde encosta, e corda e madeira como
  alívio quente. Engenhoca, gambiarra, ferrugem. Nada fofo, nada de bicho.
- **O feixe** (a munição) é o carregador rápido do tambor: arpõezinhos amarrados lado a lado que entram nos tubos de
  uma vez, como speedloader de revólver.
- **Orçamento:** até ~2.200 triângulos nas peças novas da gatling e ~450 no feixe. Peças móveis ficam separadas e
  com nomes claros. Diga, para cada peça, em que osso do arpão ela vai ou se precisa de osso novo, e o pivô e o eixo
  de cada giro.

## Entregas
Três ideias de transformação (A, B e C), **bem diferentes no mecanismo**. Cada uma com:
- `heroi.png` (3/4, gatling montada);
- `perfil.png`;
- `fp.png`;
- `mira.png`;
- `feixe.png`;
- `tiro.png`;
- as tiras e os GIFs `transforma_com_carregador`, `transforma_sem` e `volta`.

No fim, `comparacao.png` e `silhuetas.png`. Pasta `build/previews/gatling3/`, script
`blender/weapons/gatling_conceitos3.py`.

Antes de entregar, pergunte a si mesmo: "**dá pra ver que é o mesmo arpão, e que cada peça dele mudou de função?**"
Se não der, continue.
