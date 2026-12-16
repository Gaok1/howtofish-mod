"""Pesquisa e baixa efeitos do Explorar do ElevenLabs direto pela API do site, sem navegador e sem ler tela.

uso (qualquer Python 3; só biblioteca padrão + o ffmpeg de shared/ambiente/.cache/bin):
  python shared/sfx/eleven_explore/explorar.py buscar "wooden door creak" [-n 15] [--max 5] [--loop] [--ordem downloads]
  python shared/sfx/eleven_explore/explorar.py baixar 3 door_creak [--lote lote_2026-11-22.json]
  python shared/sfx/eleven_explore/explorar.py ouvir 3          # baixa só o preview mp3 público (sem login)
  python shared/sfx/eleven_explore/explorar.py saldo            # créditos usados/limite (confere que não gastou)

`buscar` imprime uma linha por efeito (nº, duração, downloads, id, descrição) e guarda o resultado em
.ultima_busca.json; `baixar <nº ou id> <nome>` usa essa busca para achar o efeito, grava eleven_explore/<nome>.wav
(WAV 48 kHz, como o botão "WAV" do site) e acrescenta {nome, id, dur, desc, link} ao lote (padrão: lote_<hoje>.json),
que depois segue para normaliza_lote.py.

API (descoberta em 22/11/2026 na aba de rede do site; não é documentada, pode mudar):
- busca: GET  https://api.us.elevenlabs.io/v1/shared-sound-generations?search=&sort=&page=&page_size=&loop=
         pública, sem login. sort ∈ trending_score | purchased_count | sharing_date_unix.
- preview: o campo preview_url (mp3 em storage.googleapis.com) é público e tem o efeito inteiro.
- arquivo: POST https://api.us.elevenlabs.io/v1/shared-sound-generations/<id>/purchase  (sem corpo) → audio/opus 48 kHz.
         Pede login. Não gasta crédito (testado: saldo igual antes e depois). O "WAV" do site é esse opus convertido
         no próprio navegador por um ffmpeg.wasm; aqui o ffmpeg local faz a mesma conversão.

Login, na ordem (arquivos em shared/secrets/, fora do git):
1. ELEVENLABS_API_KEY no ambiente ou em shared/secrets/elevenlabs.env (linha ELEVENLABS_API_KEY=...) → xi-api-key.
2. shared/secrets/elevenlabs_sessao.json {"refresh_token": "..."} — a sessão do site (Firebase). O script troca o
   refresh_token por um token de 1 h e guarda o token no mesmo arquivo até vencer.
"""
import argparse
import datetime as dt
import json
import os
import pathlib
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor

# Copia do nabla-zero (shared/sfx/eleven_explore, 14/12/2026) para o Arquipelago Perdido, adaptada ao Linux:
# segredos fora do repo (ELEVEN_SECRETS ou ~/.config/eleven_explore) e ffmpeg/ffprobe do PATH.
HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SECRETS = pathlib.Path(os.environ.get("ELEVEN_SECRETS", pathlib.Path.home() / ".config" / "eleven_explore"))
FF, FP = shutil.which("ffmpeg") or "ffmpeg", shutil.which("ffprobe") or "ffprobe"
API = "https://api.us.elevenlabs.io/v1"
FIREBASE_KEY = "AIzaSyBSsRE_1Os04-bxpd5JTLIniy3UK4OqKys"  # chave web pública do site (está no HTML)
ULTIMA = HERE / ".ultima_busca.json"
ORDENS = {"trending": "trending_score", "downloads": "purchased_count", "recentes": "sharing_date_unix"}
UA = {"User-Agent": "Mozilla/5.0", "Origin": "https://elevenlabs.io", "Referer": "https://elevenlabs.io/"}


def http(url, data=None, headers=None, method=None):
    req = urllib.request.Request(url, data=data, headers={**UA, **(headers or {})}, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            return r.status, r.headers.get("content-type", ""), r.read()
    except urllib.error.HTTPError as e:
        return e.code, e.headers.get("content-type", ""), e.read()


def auth_headers():
    key = os.environ.get("ELEVENLABS_API_KEY")
    env = SECRETS / "elevenlabs.env"
    if not key and env.exists():
        for ln in env.read_text(encoding="utf-8").splitlines():
            if ln.strip().startswith("ELEVENLABS_API_KEY="):
                key = ln.split("=", 1)[1].strip().strip('"')
    if key:
        return {"xi-api-key": key}
    ses = SECRETS / "elevenlabs_sessao.json"
    if not ses.exists():
        sys.exit("sem login: crie shared/secrets/elevenlabs.env (ELEVENLABS_API_KEY=...) ou elevenlabs_sessao.json "
                 "(ver ORIGEM.md, seção 'Pela API')")
    s = json.loads(ses.read_text(encoding="utf-8"))
    if s.get("id_token") and s.get("expira", 0) > time.time() + 120:
        return {"authorization": "Bearer " + s["id_token"]}
    st, _, body = http(f"https://securetoken.googleapis.com/v1/token?key={FIREBASE_KEY}",
                       data=urllib.parse.urlencode({"grant_type": "refresh_token",
                                                    "refresh_token": s["refresh_token"]}).encode(),
                       headers={"content-type": "application/x-www-form-urlencoded"})
    if st != 200:
        sys.exit(f"a sessão venceu ou foi revogada ({st}): exporte de novo (ORIGEM.md, 'Pela API'). {body[:200]!r}")
    j = json.loads(body)
    s.update(id_token=j["id_token"], refresh_token=j["refresh_token"], expira=time.time() + int(j["expires_in"]))
    ses.write_text(json.dumps(s), encoding="utf-8")
    return {"authorization": "Bearer " + s["id_token"]}


def duracao_preview(url):
    try:
        out = subprocess.run([FP, "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", url],
                             capture_output=True, text=True, timeout=30).stdout.strip()
        return round(float(out), 1)
    except (ValueError, subprocess.TimeoutExpired):
        return None


def buscar(a):
    itens, pag = [], a.pagina
    while len(itens) < a.n:
        q = {"search": a.termos, "sort": ORDENS[a.ordem], "page": pag, "page_size": 30,
             "loop": "true" if a.loop else "false"}
        st, ct, body = http(f"{API}/shared-sound-generations?" + urllib.parse.urlencode(q))
        if st != 200 or "json" not in ct:
            sys.exit(f"busca falhou ({st}): {body[:300]!r}")  # erro nunca vira "sem resultados"
        j = json.loads(body)
        itens += j["shared_sound_generations"]
        if not j.get("has_more"):
            break
        pag += 1
    sem = [x for x in itens if not x.get("audio_duration_seconds")]
    with ThreadPoolExecutor(8) as ex:  # metade vem sem duração: mede no preview público
        for x, d in zip(sem, ex.map(lambda x: duracao_preview(x["preview_url"]), sem)):
            x["audio_duration_seconds"] = d
    if a.max:
        itens = [x for x in itens if x["audio_duration_seconds"] is None or x["audio_duration_seconds"] <= a.max]
    itens = itens[:a.n]
    res = [{"n": i + 1, "id": x["generation_id"], "dur": x["audio_duration_seconds"], "downloads": x["purchased_count"],
            "loop": x.get("labels", {}).get("loop") == "true", "cat": x.get("category"), "desc": x["text"],
            "preview": x["preview_url"]} for i, x in enumerate(itens)]
    ULTIMA.write_text(json.dumps({"termos": a.termos, "itens": res}, ensure_ascii=False, indent=1), encoding="utf-8")
    for r in res:
        d = f"{r['dur']:5.1f}s" if r["dur"] else "    ?s"
        print(f"{r['n']:2d} {d} {r['downloads']:6d}↓ {'L' if r['loop'] else ' '} {r['id']}  {r['desc'][:a.largura]}")
    if not res:
        print("nenhum resultado (resposta válida e vazia)")


def achar(ref):
    if not ULTIMA.exists():
        sys.exit("rode `buscar` antes")
    u = json.loads(ULTIMA.read_text(encoding="utf-8"))
    for r in u["itens"]:
        if str(r["n"]) == ref or r["id"] == ref:
            return u["termos"], r
    sys.exit(f"{ref} não está na última busca ({u['termos']!r})")


def baixar(a):
    termos, r = achar(a.ref)
    destino = HERE / f"{a.nome}.wav"
    if destino.exists() and not a.sobrescrever:
        sys.exit(f"{destino.name} já existe (use --sobrescrever)")
    st, ct, body = http(f"{API}/shared-sound-generations/{r['id']}/purchase", data=b"", method="POST",
                        headers=auth_headers())
    if st != 200 or not ct.startswith("audio/"):
        sys.exit(f"download falhou ({st}, {ct}): {body[:300]!r}")
    subprocess.run([FF, "-v", "error", "-y", "-i", "pipe:0", "-ar", "48000", "-c:a", "pcm_s16le", str(destino)],
                   input=body, check=True)
    dur = duracao_preview(str(destino))
    lote = HERE / (a.lote or f"lote_{dt.date.today().isoformat()}.json")
    dados = json.loads(lote.read_text(encoding="utf-8")) if lote.exists() else []
    dados = [x for x in dados if x.get("nome") != a.nome]
    dados.append({"nome": a.nome, "id": r["id"], "dur": dur, "desc": r["desc"],
                  "link": f"https://elevenlabs.io/app/sound-effects?q={urllib.parse.quote_plus(termos)}#{r['id']}"})
    lote.write_text(json.dumps(dados, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"{destino.relative_to(ROOT)}  {dur}s  {len(body)} bytes opus → wav  (lote: {lote.name})")


def ouvir(a):
    _, r = achar(a.ref)
    st, _, body = http(r["preview"])
    if st != 200:
        sys.exit(f"preview falhou ({st})")
    p = HERE / ".preview" / f"{r['id']}.mp3"
    p.parent.mkdir(exist_ok=True)
    p.write_bytes(body)
    print(p)


def saldo(_):
    st, _, body = http(f"{API}/user/subscription", headers=auth_headers())
    j = json.loads(body) if st == 200 else sys.exit(f"falhou ({st}): {body[:200]!r}")
    print(f"usados {j['character_count']} de {j['character_limit']} (restam {j['character_limit'] - j['character_count']})")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("buscar")
    b.add_argument("termos")
    b.add_argument("-n", type=int, default=15)
    b.add_argument("--max", type=float, help="duração máxima em segundos")
    b.add_argument("--loop", action="store_true", help="só efeitos marcados como loop")
    b.add_argument("--ordem", choices=ORDENS, default="trending")
    b.add_argument("--pagina", type=int, default=1)
    b.add_argument("--largura", type=int, default=110, help="caracteres da descrição")
    b.set_defaults(f=buscar)
    d = sub.add_parser("baixar")
    d.add_argument("ref", help="nº da linha ou id da última busca")
    d.add_argument("nome", help="nome do arquivo, sem .wav")
    d.add_argument("--lote")
    d.add_argument("--sobrescrever", action="store_true")
    d.set_defaults(f=baixar)
    o = sub.add_parser("ouvir")
    o.add_argument("ref")
    o.set_defaults(f=ouvir)
    sub.add_parser("saldo").set_defaults(f=saldo)
    a = ap.parse_args()
    a.f(a)


if __name__ == "__main__":
    main()
