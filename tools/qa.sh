#!/usr/bin/env bash
# Corredor dos testes de jogo no Linux (ponte do DevBridge, so com DevMode=true).
#
#   tools/qa.sh <timeout_s> "<cmd>" ["<cmd>" ...]
#   ex.: tools/qa.sh 120 "qa_reset" "island recife" "qa_tempero_riscos" "qa_resumo"
#
# Escreve os comandos em BepInEx/plugins/ArquipelagoPerdido/dev/cmd.txt, mostra o que a ponte escreve em
# dev/out/log.txt a partir dali e espera o "RESUMO:" do qa_resumo (sem qa_resumo na lista, espera o "fim" do lote).
# O jogo tem de estar aberto, com DevMode e de preferencia AutoStart = solo:<ilha> na config do mod.
#
# Saida: 0 = "RESUMO: N passou, 0 falhou" (ou lote sem qa_resumo terminado); 1 = alguma falha; 2 = uso errado ou
# pasta do mod nao achada; 3 = a ponte nao pegou os comandos (jogo fechado ou DevMode desligado); 124 = tempo esgotado.
#
# Pasta do jogo: HTF_GAME_DIR, ou a do Steam no Linux.
set -euo pipefail

if [ $# -lt 2 ] || ! [[ "$1" =~ ^[0-9]+$ ]]; then
    sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'
    exit 2
fi
timeout_s=$1
shift

game="${HTF_GAME_DIR:-$HOME/.local/share/Steam/steamapps/common/How to Fish/How to Fish}"
dev="$game/BepInEx/plugins/ArquipelagoPerdido/dev"
cmd="$dev/cmd.txt"
log="$dev/out/log.txt"

if [ ! -d "$game/BepInEx/plugins/ArquipelagoPerdido" ]; then
    echo "qa: mod nao instalado em '$game' (use HTF_GAME_DIR)" >&2
    exit 2
fi
if [ ! -d "$dev" ]; then
    echo "qa: '$dev' nao existe: o jogo ainda nao abriu com DevMode=true" >&2
    exit 2
fi
if ! pgrep -f "How to Fish" >/dev/null 2>&1; then
    echo "qa: aviso: nenhum processo 'How to Fish' rodando; a ponte so le comandos com o jogo aberto" >&2
fi

# lote anterior ainda nao lido: espera ate 10 s em vez de passar por cima
for _ in $(seq 1 20); do
    [ -e "$cmd" ] || break
    sleep 0.5
done
if [ -e "$cmd" ]; then
    echo "qa: '$cmd' continua la (outro lote na fila ou jogo parado); nada enviado" >&2
    exit 3
fi

wants_resumo=0
for c in "$@"; do
    [ "${c%% *}" = "qa_resumo" ] && wants_resumo=1
done

# o log so cresce: le daqui para frente
mkdir -p "$dev/out"
start=0
[ -f "$log" ] && start=$(stat -c %s "$log")

# arquivo inteiro de uma vez (a ponte le cmd.txt a cada 0,5 s e apaga)
tmp="$dev/.cmd.$$.tmp"
printf '%s\n' "$@" > "$tmp"
mv -f "$tmp" "$cmd"

# a ponte apaga o cmd.txt quando pega o lote
for _ in $(seq 1 20); do
    [ -e "$cmd" ] || break
    sleep 0.5
done
if [ -e "$cmd" ]; then
    rm -f "$cmd"
    echo "qa: a ponte nao pegou os comandos em 10 s (jogo fechado, carregando ou DevMode desligado)" >&2
    exit 3
fi

# here-strings em vez de pipes: com pipefail, um grep -q que sai cedo derrubaria o pipe
printed=0
new=""
deadline=$((SECONDS + timeout_s))
while :; do
    size=0
    [ -f "$log" ] && size=$(stat -c %s "$log")
    [ "$size" -lt "$start" ] && start=0 # log apagado no meio: recomeca
    if [ "$size" -gt "$start" ]; then
        new=$(tail -c +"$((start + 1))" "$log")
        total=$(wc -l <<<"$new")
        if [ "$total" -gt "$printed" ]; then
            sed -n "$((printed + 1)),${total}p" <<<"$new"
            printed=$total
        fi
        # o lote acaba com "fim" (a lista de falhas do qa_resumo vem antes dele)
        grep -q '\] fim$' <<<"$new" && break
    fi
    if [ "$SECONDS" -ge "$deadline" ]; then
        echo "qa: tempo esgotado (${timeout_s} s) sem o fim do lote" >&2
        exit 124
    fi
    sleep 0.5
done

[ "$wants_resumo" -eq 0 ] && exit 0
resumo=$(grep 'RESUMO:' <<<"$new" | tail -n 1 || true)
if [ -z "$resumo" ]; then
    echo "qa: o lote acabou sem RESUMO (qa_resumo nao rodou?)" >&2
    exit 1
fi
grep -q ', 0 falhou' <<<"$resumo" && exit 0
exit 1
