"""Acha z-fighting num .htfm: faces de partes (ou da mesma parte) paralelas, sobrepostas e mais perto que o limite.

uso:  python tools/zfight.py assets/models/mare_conves.htfm [mais.htfm ...] [--limite 0.02] [--escala 1]
      blender --background --factory-startup --python tools/zfight.py -- <mesmos argumentos>   (Python com numpy)
Para cada par de partes mostra quantos triângulos de A têm, logo em cima ou embaixo, uma face de B virada para o
mesmo lado (|cos| > 0,95) a menos de --limite metros (no tamanho em que o jogo desenha: --escala multiplica tudo,
use o raio do efeito para os fx de raio nominal 1). Faces da mesma parte entram como par (P, P). Saída 0 = limpo.
"""
import argparse, json, sys
import numpy as np


def load(path):
    m = json.load(open(path))
    parts = []
    for p in m["parts"]:
        v = np.array(p["v"], dtype=np.float64).reshape(-1, 3)
        t = np.array(p["t"], dtype=np.int64).reshape(-1, 3)
        parts.append((p["name"], v[t]))  # (n, 3, 3)
    return parts


def geometry(tri):
    a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
    n = np.cross(b - a, c - a)
    area = np.linalg.norm(n, axis=1)
    ok = area > 1e-10
    n[ok] /= area[ok, None]
    return (a + b + c) / 3, n, ok, area


def inside(p, tri):
    """p projetado no plano do triângulo cai dentro dele (baricêntricas)."""
    a, b, c = tri
    v0, v1, v2 = b - a, c - a, p - a
    d00, d01, d11 = v0 @ v0, v0 @ v1, v1 @ v1
    d20, d21 = v2 @ v0, v2 @ v1
    den = d00 * d11 - d01 * d01
    if abs(den) < 1e-14: return False
    v = (d11 * d20 - d01 * d21) / den
    w = (d00 * d21 - d01 * d20) / den
    return v >= -1e-4 and w >= -1e-4 and v + w <= 1 + 1e-4


def check(path, limit, scale):
    parts = [(n, t * scale) for n, t in load(path)]
    geo = [geometry(t) for _, t in parts]
    cell = max(limit * 4, .25)
    grids = []
    for (name, tri), (cen, nor, ok, _) in zip(parts, geo):
        g = {}
        for i in np.nonzero(ok)[0]:
            g.setdefault(tuple(np.floor(cen[i] / cell).astype(int)), []).append(i)
        grids.append(g)
    hits = {}
    for ia, ((na, ta), (ca, nra, oka, _)) in enumerate(zip(parts, geo)):
        for ib, ((nb, tb), (cb, nrb, okb, _)) in enumerate(zip(parts, geo)):
            if ib < ia: continue
            gb = grids[ib]
            count, gaps = 0, []
            for i in np.nonzero(oka)[0]:
                key = np.floor(ca[i] / cell).astype(int)
                best = None
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        for dz in (-1, 0, 1):
                            for j in gb.get((key[0] + dx, key[1] + dy, key[2] + dz), ()):
                                if ia == ib and j == i: continue
                                if abs(nra[i] @ nrb[j]) < .95: continue
                                d = abs((ca[i] - tb[j][0]) @ nrb[j])
                                if ia == ib and d < 1e-6: continue  # a mesma face duplicada (dois lados)
                                if d >= limit or not inside(ca[i], tb[j]): continue
                                best = d if best is None else min(best, d)
                if best is not None:
                    count += 1; gaps.append(best)
            if count:
                hits[(na, nb)] = (count, min(gaps), max(gaps))
    return hits


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("files", nargs="+")
    ap.add_argument("--limite", type=float, default=.02)
    ap.add_argument("--escala", type=float, default=1)
    a = ap.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else None)
    dirty = False
    for f in a.files:
        hits = check(f, a.limite, a.escala)
        print(f"{f}: {'limpo' if not hits else f'{len(hits)} pares com faces a menos de {a.limite * 100:g} cm'}")
        for (x, y), (n, lo, hi) in sorted(hits.items(), key=lambda kv: -kv[1][0]):
            print(f"  {x} x {y}: {n} faces, folga {lo * 1000:.1f}–{hi * 1000:.1f} mm")
        dirty |= bool(hits)
    sys.exit(1 if dirty else 0)


if __name__ == "__main__":
    main()
