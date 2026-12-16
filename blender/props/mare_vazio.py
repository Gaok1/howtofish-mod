"""Mapas contínuos para a Maré. blender -b -t 4 -P blender/props/mare_vazio.py"""
from pathlib import Path
from math import tau
import struct
import zlib

import numpy as np

OUT = Path(__file__).resolve().parents[2] / "assets/art/mare_invertida"
rng = np.random.default_rng(703)


def save(name, rgb, alpha):
    # PNG RGBA com alfa reto (o Unlit multiplica a cor pelo alfa uma vez).
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    h, w = alpha.shape
    pixels = np.dstack((rgb, alpha)).clip(0, 255).astype('uint8')
    rows = b"".join(b"\0" + row.tobytes() for row in pixels)
    header = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    (OUT / (name + ".png")).write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                                         + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def noise(u, v, size, octaves=4):
    # Ruído periódico nos dois eixos. A emenda da longitude atravessa a câmera.
    result = 0
    for level in range(octaves):
        n = size << level
        table = rng.uniform(-1, 1, (n, 2*n)).astype('f')
        x, y = u*(2*n), v*n
        i, j = np.floor(x).astype(int), np.floor(y).astype(int)
        a, b = x-i, y-j
        a, b = a*a*(3-2*a), b*b*(3-2*b)
        low = (1-a)*table[j % n, i % (2*n)] + a*table[j % n, (i+1) % (2*n)]
        high = (1-a)*table[(j+1) % n, i % (2*n)] + a*table[(j+1) % n, (i+1) % (2*n)]
        result += (.53**level)*((1-b)*low+b*high)
    return result


def night():
    w, h = 1536, 768
    v, u = np.mgrid[0:h, 0:w].astype('f')
    u, v = u/w, v/h
    wave = v + .145*np.sin(2*tau*u) + .07*noise(u, v, 3)
    mist = noise(u, wave, 6, 6)
    eddy = noise(u + .045*mist, wave + .064*mist, 5, 6)
    band = np.exp(-23*(wave-.49)**2) * np.sin(np.pi*v)**2
    ribbon = band*(.28+.42*mist+.3*eddy + .36*np.exp(-abs(eddy-.15)*9)).clip(0, 1)
    hue = (.48+.68*noise(u, v, 3))[..., None].clip(0, 1)
    rgb = [4, 4, 22] + ribbon[..., None]*((1-hue)*[27, 223, 248]+hue*[185, 73, 254])
    rgb += band[..., None]*[9, 11, 40]
    # Estrelas de tamanhos distintos, algumas com raios de difração.
    for i in range(5600):
        x, y = rng.integers([0, 0], [w, h])
        if rng.random() > np.sin(np.pi*y/h):
            continue
        mag = rng.random()**5
        r = 15 if mag > .84 else 2
        j, k = np.mgrid[-r:r+1, -r:r+1]
        d = np.hypot(j, k)
        glow = np.exp(-d*d/(.36+1.4*mag))*(90+270*mag)
        if r > 2:
            glow += 98*np.exp(-d*.29) + 160*np.exp(-np.minimum(abs(j), abs(k))*4-d*.22)
        rgb[(y+j) % h, (x+k) % w] += glow[..., None]*([1, .72, .35] if i % 8 == 0 else [.64, .93, 1])
    save("mare_vazio", rgb, 216+rgb.max(axis=2)*.4)


def stream():
    # Filetes, espuma e halo num único gradiente transversal.
    w, h = 1024, 256
    v, u = np.mgrid[0:h, 0:w].astype('f')
    u, v = u/w, v/h
    n = noise(u, 3*v, 3, 5)
    d = v-.5+.027*n+.029*np.sin(u*tau*2)
    intensity = .46*np.exp(-abs(d)*11)+.83*np.exp(-abs(d)*110)
    for i in range(18):
        s = rng.uniform(-.32, .32)
        f = d-s-.06*np.sin(tau*(u*rng.integers(1, 5)+rng.random()))
        intensity += (.54-abs(s))*np.exp(-abs(f)*rng.uniform(80, 360))*(.45+.7*n).clip(0, 1)
    intensity *= (1+.5*n)*np.sin(np.pi*v)**2
    rgb = [68, 46, 215]+np.exp(-abs(d[..., None])*12)*[50, 182, 40]+intensity[..., None]*[119, 108, 50]
    save("mare_fluxo", rgb, intensity*255)


if __name__ == "__main__":
    night()
    stream()
