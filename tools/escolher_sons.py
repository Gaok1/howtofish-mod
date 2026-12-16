"""Formulario local para escolher os sons do mod (Arquipelago Perdido).

uso:  python tools/escolher_sons.py [porta] [som ...]   (padrao 8765; com sons, a pagina mostra so eles)  ->  abra http://127.0.0.1:8765/

Le assets/sounds_cand/candidatos.json (candidatos de cada som, em assets/sounds_cand/<som>/<arquivo>.wav).
Cada clique ja salva sozinho em assets/sounds_cand/escolhas.json e escolhas.txt (o Claude le o txt):
  legais = quais candidatos voce gostou, usar = qual vai para o jogo, mais = quer mais amostras, nota = comentario.
So escuta em 127.0.0.1 (nao aparece na rede). Ctrl+C para parar.
"""
import datetime as dt
import html
import json
import pathlib
import re
import sys
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = pathlib.Path(__file__).resolve().parents[1]
CAND = ROOT / "assets" / "sounds_cand"
LOCK = threading.Lock()

# sons da Coruja 1.1.5 (no topo, com o papel de cada um na luta)
CORUJA = [
    ("coruja_pio", "pio parado: toca sozinho de tempos em tempos; na nevasca diz onde ela esta"),
    ("coruja_alerta", "grito curto ~1 s antes das Garras (tem que cortar a nevasca)"),
    ("coruja_dor", "dor: garras canceladas pelo dano e morte"),
    ("coruja_asas", "asas: pairando e passando perto de voce"),
    ("gelo_forma", "estalactite se formando no ceu (~1 s)"),
    ("gelo_assobio", "estalactite caindo (bate no chao ~0,4 s depois)"),
    ("gelo_onda", "onda de geada do Grito Gelido"),
    ("gelo_estalos", "espinhos de gelo brotando no Grito"),
    ("nevasca", "vento da nevasca, em laco, a fase 2 inteira"),
]
# papel de cada som das armas e chefes (aparece no card)
PAPEL = {
    "tridente_swing": "golpe no ar", "tridente_hit": "acerto do golpe", "tridente_raio": "raio em cadeia (zap eletrico)",
    "tridente_equip": "pegar/equipar o tridente", "tridente_arremesso": "arremesso da lanca", "tridente_volta": "tridente voltando para a mao",
    "espada_swing": "golpe no ar", "espada_hit": "acerto gelado", "espada_investida": "investida (dash)", "espada_equip": "equipar",
    "arpao_tiro2": "disparo", "arpao_corda": "corda disparando e puxando o peixe (NOVO: antes tocava o som do carretel)",
    "arpao_carretel": "carretel te puxando (botao direito)", "arpao_manivela": "manivela do carretel na recarga e ao inspecionar", "arpao_recarga_a": "recarga: arpao deslizando", "arpao_recarga_b": "recarga: trava",
    "arpao_fisgou": "peixe arrancado da agua",
    "arpao_gat_monta": "GATLING (nova): o arpao vira a gatling, pecas encaixando (clipe de 1,2 s; hoje toca so ferrolho + manivela)",
    "arpao_gat_desmonta": "GATLING (nova): a gatling sai e o arpao volta (clipe de 1,0 s)",
    "arpao_ferrolho_abre": "CARREGADOR (novo): puxar o ferrolho para tras, abre a culatra (clique) [previa publica; o arquivo final baixa depois]",
    "besta_manivela": "BESTA (nova): sarilho/catraca enquanto carrega a corda (~1 s) [previa publica]",
    "besta_tiro": "BESTA (nova): corda estala e lanca o peixe-espada [previa publica]",
    "arpao_ferrolho_fecha": "CARREGADOR (novo): empurrar o ferrolho, fecha o cano e trava (clique) [previa publica; o arquivo final baixa depois]", "escopeta_tiro2": "disparo (dois canos, gelado)", "escopeta_abre": "abrir a arma",
    "escopeta_cartucho": "cartuchos entrando", "escopeta_fecha": "fechar (snap)", "gelo_congela": "congelar (estalos de gelo)",
    "gelo_quebra": "gelo quebrando", "garrucha_tiro2": "disparo (pederneira + tiro); os COMPOSTOS juntam clique + chiado + tiro",
    "garrucha_cao": "engatilhar o cao", "garrucha_vareta": "vareta socando", "canhao_tiro2": "disparo", "canhao_pavio": "pavio chiando",
    "canhao_recarga": "bala entrando na boca", "canhao_agua": "explosao debaixo d'agua", "jamanta_raio": "jamanta: trovao",
    "coruja_grito": "coruja: grito (entrada da luta, rasante, grito gelido)", "megalodon_rugido": "megalodon: rugido",
}
GRUPOS = [("besta", "Besta Baleeira"), ("tridente", "Tridente"), ("espada", "Espada de gelo"), ("arpao", "Arpao"), ("escopeta", "Escopeta de gelo"),
          ("gelo", "Gelo"), ("garrucha", "Garrucha"), ("canhao", "Canhao"), ("jamanta", "Chefes"), ("coruja", "Chefes"),
          ("megalodon", "Chefes")]


def load_json(p, default):
    try:
        return json.loads(p.read_text(encoding="utf-8"))
    except Exception:
        return default


def card(name, role, entries):
    novos = sum(1 for e in entries if e.get("novo"))
    badge = f'<span class="tag novo">{novos} {"nova" if novos == 1 else "novas"}</span>' if novos else ""
    out = [f'<section class="card{" temnovo" if novos else ""}" data-som="{name}"><div class="head"><h3>{name}</h3>{badge}'
           f'<div class="role">{html.escape(role)}</div></div>']
    for e in entries:
        f = e["file"]
        tags = []
        if e.get("escolhido") or e.get("atual"): tags.append('<span class="tag nojogo">no jogo agora</span>')
        if e.get("novo"): tags.append('<span class="tag novo">novo</span>')
        if e.get("antigo"): tags.append('<span class="tag antigo">versao anterior</span>')
        desc = html.escape(e.get("title", ""), quote=True)
        out.append(
            f'<div class="cand" data-file="{html.escape(f)}">'
            f'<audio controls preload="none" src="/a/{name}/{html.escape(f)}"></audio>'
            f'<div class="info"><div class="top"><b>{html.escape(f[:-4])}</b>{"".join(tags)}'
            f'<span class="dur">{e.get("duration", 0):.2f} s</span></div><div class="desc" title="{desc}">{desc}</div></div>'
            f'<label class="btn legal"><input type="checkbox" class="ck"><span>👍 legal</span></label>'
            f'<label class="btn usar"><input type="radio" name="usar_{name}" class="rd"><span>★ usar</span></label></div>')
    out.append(f'<div class="extra"><label class="btn mais"><input type="checkbox" class="mais"><span>🔎 quero mais amostras</span></label>'
               f'<input class="nota" placeholder="comentario (opcional)"></div></section>')
    return "".join(out)


# sons passados na linha de comando: a pagina mostra SO eles (o resto nao aparece)
SO = []


def page():
    cands = load_json(CAND / "candidatos.json", {})
    papel = dict(CORUJA); papel.update(PAPEL)
    if SO:
        pend = [n for n in SO if n in cands]
        top = "".join(card(n, papel.get(n, ""), cands[n]) for n in pend)
        p = PAGE.replace("{{PEND}}", top).replace("{{N}}", str(len(pend)))
        p = p.replace('<details><summary>Já decididos na rodada 1 (para revisar, se quiser)</summary>{{RESTO}}</details>', "")
        p = p.replace("escolher sons (rodada 2)", "escolher sons")
        return re.sub(r'<p class="sub">.*?</p>', '<p class="sub">Só os sons que faltam decidir. Ouça, marque <b>👍 legal</b> nos que prestam e <b>★ usar</b> no '
                      'que vai para o jogo; se nenhum servir, <b>🔎 quero mais amostras</b>. Cada clique já é salvo sozinho; '
                      'no fim clique em <b>Terminei</b>.</p>',
                      p, count=1, flags=re.S)
    order = [n for n, _ in CORUJA] + [n for n in cands if n not in dict(CORUJA)]
    pend = [n for n in order if n in cands and any(e.get("novo") for e in cands[n])]
    top = "".join(card(n, papel.get(n, ""), cands[n]) for n in pend)
    rest_groups = {}
    for n in order:
        if n not in cands or n in pend: continue
        g = "Coruja-das-Neves (1.1.5)" if n in dict(CORUJA) else next((lab for pre, lab in GRUPOS if n.startswith(pre)), "Outros")
        rest_groups.setdefault(g, []).append(card(n, papel.get(n, ""), cands[n]))
    rest = "".join(f'<h2>{html.escape(g)}</h2><div class="grid">{"".join(cs)}</div>' for g, cs in rest_groups.items())
    return PAGE.replace("{{PEND}}", top).replace("{{N}}", str(len(pend))).replace("{{RESTO}}", rest)


def save(state):
    now = dt.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    with LOCK:
        (CAND / "escolhas.json").write_text(json.dumps(state, ensure_ascii=False, indent=1), encoding="utf-8")
        lines = [f"Escolhas de som (formulario) - salvo em {now}", ""]
        order = [n for n, _ in CORUJA] + sorted(k for k in state if k not in dict(CORUJA) and not k.startswith("_"))
        for n in order:
            s = state.get(n)
            if not s: continue
            legal = s.get("legal") or []
            if not legal and not s.get("usar") and not s.get("mais") and not s.get("nota"): continue
            lines.append(f"{n}:")
            lines.append(f"  usar no jogo: {s.get('usar') or '-'}")
            lines.append(f"  legais: {', '.join(legal) if legal else '-'}")
            if s.get("mais"): lines.append("  quer mais amostras: sim")
            if s.get("nota"): lines.append(f"  nota: {s['nota']}")
        if state.get("_pronto"): lines += ["", f"PRONTO (o usuario terminou) em {state['_pronto']}"]
        (CAND / "escolhas.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return now


class H(BaseHTTPRequestHandler):
    def log_message(self, *a): pass

    def send(self, code, body, ctype, extra=None):
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        for k, v in (extra or {}).items(): self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        path = self.path.split("?")[0]
        if path in ("/", "/index.html"):
            return self.send(200, page().encode("utf-8"), "text/html; charset=utf-8")
        if path == "/estado":
            return self.send(200, json.dumps(load_json(CAND / "escolhas.json", {})).encode("utf-8"), "application/json")
        if path.startswith("/a/"):
            rel = pathlib.PurePosixPath(path[3:])
            f = (CAND / rel).resolve()
            if CAND.resolve() not in f.parents or f.suffix.lower() != ".wav" or not f.is_file():
                return self.send(404, b"nao achei", "text/plain")
            data = f.read_bytes()
            rng = self.headers.get("Range")
            if rng and rng.startswith("bytes="):
                a, _, b = rng[6:].partition("-")
                start = int(a or 0); end = int(b) if b else len(data) - 1
                end = min(end, len(data) - 1)
                return self.send(206, data[start:end + 1], "audio/wav",
                                 {"Content-Range": f"bytes {start}-{end}/{len(data)}", "Accept-Ranges": "bytes"})
            return self.send(200, data, "audio/wav", {"Accept-Ranges": "bytes"})
        self.send(404, b"nao achei", "text/plain")

    def do_POST(self):
        if self.path != "/salvar": return self.send(404, b"", "text/plain")
        n = int(self.headers.get("Content-Length", 0))
        try:
            state = json.loads(self.rfile.read(n).decode("utf-8"))
            when = save(state)
            self.send(200, json.dumps({"ok": True, "quando": when}).encode("utf-8"), "application/json")
        except Exception as e:
            self.send(400, json.dumps({"ok": False, "erro": str(e)}).encode("utf-8"), "application/json")


PAGE = """<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><title>Arquipelago Perdido - sons, rodada 2</title>
<style>
:root{--bg:#111418;--card:#1a1f26;--line:#2a313b;--txt:#e6e9ee;--mut:#8b95a3;--acc:#4fc3f7;--ok:#43a047;--star:#ffb74d}
*{box-sizing:border-box} body{margin:0;background:var(--bg);color:var(--txt);font:14px/1.4 system-ui,Segoe UI,sans-serif;padding:24px 28px 90px}
h1{margin:0 0 4px;font-size:22px} p.sub{color:var(--mut);margin:0 0 18px;max-width:900px}
h2{margin:28px 0 10px;font-size:17px;color:var(--acc);border-bottom:1px solid var(--line);padding-bottom:4px}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(520px,1fr));gap:14px}
.card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:12px 14px}
.card.feito{border-color:#2e7d5b} .head{display:flex;align-items:baseline;gap:10px;margin-bottom:6px}
h3{margin:0;font-size:15px} .role{color:var(--mut);font-size:12px}
.cand{display:grid;grid-template-columns:230px 1fr auto auto;gap:8px;align-items:center;padding:6px;border-radius:7px}
.cand:hover{background:#212833} .cand.legal{background:#16301f} .cand.usar{outline:1px solid var(--star)}
audio{width:230px;height:30px} .top{display:flex;gap:6px;align-items:center} .dur{color:var(--mut);margin-left:auto;font-variant-numeric:tabular-nums}
.desc{color:var(--mut);font-size:12px;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.tag{font-size:11px;padding:1px 6px;border-radius:9px} .tag.nojogo{background:#3b2f14;color:var(--star)} .tag.novo{background:#123447;color:var(--acc)} .tag.antigo{background:#2a2a2a;color:var(--mut)}
body.sonovos .card:not(.temnovo){display:none} body.sonovos h2:not(.fixo){display:none}
#filtro{display:inline-flex;gap:6px;align-items:center;cursor:pointer}
.btn{display:inline-flex;align-items:center;gap:4px;border:1px solid var(--line);border-radius:8px;padding:4px 9px;cursor:pointer;user-select:none;white-space:nowrap}
.btn input{display:none} .btn:hover{border-color:#3d4652}
.btn.legal:has(input:checked){background:var(--ok);border-color:var(--ok);color:#fff}
.btn.usar:has(input:checked){background:var(--star);border-color:var(--star);color:#222}
.btn.mais:has(input:checked){background:#1565c0;border-color:#1565c0;color:#fff}
.extra{display:flex;gap:8px;margin-top:8px} .nota{flex:1;background:#12161b;border:1px solid var(--line);border-radius:8px;color:var(--txt);padding:5px 8px}
details{margin-top:26px} summary{cursor:pointer;color:var(--acc);font-size:15px}
#barra{position:fixed;left:0;right:0;bottom:0;background:#0c0f13;border-top:1px solid var(--line);padding:10px 28px;display:flex;gap:14px;align-items:center}
#st{color:var(--mut)} #st.ok{color:#81c784} #st.err{color:#e57373}
#pronto{margin-left:auto;background:var(--acc);color:#06222e;border:0;border-radius:8px;padding:8px 16px;font-weight:600;cursor:pointer}
</style></head><body>
<h1>Arquipelago Perdido - escolher sons (rodada 2)</h1>
<p class="sub"><b>Rodada 2.</b> Aqui estão só os {{N}} sons que ganharam opções novas. O que você descartou na rodada 1 saiu da lista,
e o que você curtiu continua marcado. Ouça, marque <b>👍 legal</b> nos que prestam e <b>★ usar</b> no que vai para o jogo; se nenhum servir,
<b>🔎 quero mais amostras</b>. Cada clique já é salvo sozinho. No fim, clique em <b>Terminei</b> e me avise no chat.</p>
<h2 class="fixo">Falta decidir</h2><div class="grid">{{PEND}}</div>
<details><summary>Já decididos na rodada 1 (para revisar, se quiser)</summary>{{RESTO}}</details>
<div id="barra"><span id="st">carregando...</span><button id="pronto">Terminei</button></div>
<script>
let state = {};
const st = document.getElementById("st");
function collect() {
  const s = {};
  document.querySelectorAll(".card").forEach(c => {
    const n = c.dataset.som, o = {legal: [], usar: null, mais: false, nota: ""};
    c.querySelectorAll(".cand").forEach(r => {
      const f = r.dataset.file;
      const lg = r.querySelector(".ck").checked, us = r.querySelector(".rd").checked;
      if (lg) o.legal.push(f);
      if (us) o.usar = f;
      r.classList.toggle("legal", lg); r.classList.toggle("usar", us);
    });
    o.mais = c.querySelector("input.mais").checked;
    o.nota = c.querySelector(".nota").value.trim();
    c.classList.toggle("feito", !!o.usar || o.legal.length > 0 || o.mais);
    if (o.legal.length || o.usar || o.mais || o.nota) s[n] = o;
  });
  if (state._pronto) s._pronto = state._pronto;
  return s;
}
let timer = null;
function salvar(now) {
  clearTimeout(timer);
  timer = setTimeout(async () => {
    state = collect();
    st.className = ""; st.textContent = "salvando...";
    try {
      const r = await fetch("/salvar", {method: "POST", headers: {"Content-Type": "application/json"}, body: JSON.stringify(state)});
      const j = await r.json();
      if (!j.ok) throw new Error(j.erro);
      st.className = "ok"; st.textContent = "salvo ✓ " + j.quando.slice(11);
    } catch (e) { st.className = "err"; st.textContent = "não salvou: " + e.message + " (o servidor está aberto?)"; }
  }, now ? 0 : 250);
}
async function carregar() {
  try { state = await (await fetch("/estado")).json(); } catch (e) { state = {}; }
  document.querySelectorAll(".card").forEach(c => {
    const o = state[c.dataset.som]; if (!o) return;
    c.querySelectorAll(".cand").forEach(r => {
      r.querySelector(".ck").checked = (o.legal || []).includes(r.dataset.file);
      r.querySelector(".rd").checked = o.usar === r.dataset.file;
    });
    c.querySelector("input.mais").checked = !!o.mais;
    c.querySelector(".nota").value = o.nota || "";
  });
  collect();
  st.className = "ok"; st.textContent = "pronto: cada clique salva sozinho";
}
document.addEventListener("change", e => {
  const r = e.target.closest(".cand");
  if (r && e.target.classList.contains("rd") && e.target.checked) r.querySelector(".ck").checked = true; // usar = tambem e legal
  salvar(false);
});
document.addEventListener("input", e => { if (e.target.classList.contains("nota")) salvar(false); });
document.addEventListener("play", e => document.querySelectorAll("audio").forEach(a => { if (a !== e.target) a.pause(); }), true);
document.getElementById("pronto").onclick = () => { state._pronto = new Date().toLocaleString("pt-BR"); salvar(true);
  document.getElementById("pronto").textContent = "Terminei ✓"; };
carregar();
</script></body></html>"""


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8765
    SO[:] = sys.argv[2:]
    srv = ThreadingHTTPServer(("127.0.0.1", port), H)
    print(f"formulario de sons em http://127.0.0.1:{port}/  (salva em {CAND / 'escolhas.txt'})", flush=True)
    srv.serve_forever()
