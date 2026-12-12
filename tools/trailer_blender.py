# -*- coding: utf-8 -*-
"""
Montagem do trailer no editor de video do Blender (chamado por tools/trailer.py):
    blender --background --factory-startup --python trailer_blender.py -- montagem.json

Linha do tempo: abertura (cartao preto com o titulo) -> para cada chefe: cartao com o nome e a ilha, depois as tomadas
com a legenda do ataque no canto -> cartao final. Saida em MP4 (H.264 + AAC).
"""
import json
import os
import sys

import bpy

edl = json.load(open(sys.argv[sys.argv.index("--") + 1], encoding="utf-8"))
FPS = edl["fps"]

scene = bpy.context.scene
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
scene.render.resolution_percentage = 100
scene.render.fps = FPS
scene.sequence_editor_create()
se = scene.sequence_editor
strips = se.strips if hasattr(se, "strips") else se.sequences

CH_VIDEO, CH_PRETO, CH_TEXTO, CH_TEXTO2, CH_SOM, CH_SOM2 = 1, 2, 3, 4, 5, 6


def preto(nome, f0, f1, canal=CH_PRETO):
    s = strips.new_effect(name=nome, type="COLOR", channel=canal, frame_start=f0, frame_end=f1)
    s.color = (0.0, 0.0, 0.0)
    return s


def some(strip, f0, f1, de, para):
    """Anima a opacidade do strip de 'de' em f0 ate 'para' em f1."""
    strip.blend_type = "ALPHA_OVER"
    strip.blend_alpha = de
    strip.keyframe_insert("blend_alpha", frame=f0)
    strip.blend_alpha = para
    strip.keyframe_insert("blend_alpha", frame=f1)


def texto(nome, txt, f0, f1, tamanho, y, canal=CH_TEXTO, x=0.5, alinhar="CENTER", cor=(1, 1, 1, 1), fade=6):
    s = strips.new_effect(name=nome, type="TEXT", channel=canal, frame_start=f0, frame_end=f1)
    s.text = txt
    s.font_size = tamanho
    s.location = (x, y)
    s.color = cor
    for attr, val in (("anchor_x", alinhar), ("align_x", alinhar), ("alignment_x", alinhar), ("anchor_y", "CENTER")):
        if hasattr(s, attr):
            try:
                setattr(s, attr, val)
            except Exception:
                pass
    s.use_shadow = True
    if hasattr(s, "shadow_color"):
        s.shadow_color = (0, 0, 0, 1)
    s.blend_type = "ALPHA_OVER"
    if fade and f1 - f0 > fade * 2:
        s.blend_alpha = 0.0
        s.keyframe_insert("blend_alpha", frame=f0)
        s.blend_alpha = 1.0
        s.keyframe_insert("blend_alpha", frame=f0 + fade)
        s.keyframe_insert("blend_alpha", frame=f1 - fade)
        s.blend_alpha = 0.0
        s.keyframe_insert("blend_alpha", frame=f1)
    return s


def som(nome, caminho, f0, canal=CH_SOM, volume=1.0):
    if not caminho or not os.path.exists(caminho):
        return None
    s = strips.new_sound(name=nome, filepath=caminho, channel=canal, frame_start=f0)
    s.volume = volume
    return s


def cartao(nome, linhas, f0, dur, som_caminho=None):
    f1 = f0 + dur
    preto(nome + "_fundo", f0, f1, CH_VIDEO)
    texto(nome + "_1", linhas[0], f0, f1, 92, 0.56, CH_TEXTO)
    if len(linhas) > 1:
        texto(nome + "_2", linhas[1], f0 + 6, f1, 40, 0.40, CH_TEXTO2, cor=(0.75, 0.9, 1.0, 1.0))
    som(nome + "_som", som_caminho, f0 + 2, CH_SOM2, 0.9)
    return f1


f = 1
f = cartao("abertura", edl["abertura"], f, int(2.6 * FPS))

n = 0
for sec in edl["secoes"]:
    f = cartao("chefe%d" % n, [sec["titulo"], sec["ilha"]], f, int(1.7 * FPS), sec.get("som"))
    primeiro = True
    for t in sec["tomadas"]:
        q = t["quadros"]
        s = strips.new_image(name=t["nome"], filepath=q[0], channel=CH_VIDEO, frame_start=f)
        for extra in q[1:]:
            s.elements.append(os.path.basename(extra))
        if primeiro:
            # a primeira tomada do chefe entra saindo do preto
            p = preto(t["nome"] + "_entra", f, f + 8)
            some(p, f, f + 8, 1.0, 0.0)
            primeiro = False
        som(t["nome"] + "_som", t.get("audio"), f, CH_SOM, 1.0)
        if t.get("legenda"):
            texto(t["nome"] + "_leg", t["legenda"], f + 3, f + min(len(q), int(2.2 * FPS)), 46, 0.10, CH_TEXTO, x=0.05, alinhar="LEFT")
        f += len(q)
    n += 1

f = cartao("fim", edl["fim"], f, int(2.6 * FPS))

scene.frame_start = 1
scene.frame_end = f - 1
r = scene.render
r.use_sequencer = True
r.image_settings.file_format = "FFMPEG"
r.ffmpeg.format = "MPEG4"
r.ffmpeg.codec = "H264"
r.ffmpeg.constant_rate_factor = "HIGH"
r.ffmpeg.ffmpeg_preset = "GOOD"
r.ffmpeg.gopsize = FPS
r.ffmpeg.audio_codec = "AAC"
r.ffmpeg.audio_bitrate = 192
r.ffmpeg.audio_mixrate = 48000
r.filepath = edl["saida"]
r.use_file_extension = False
print("montagem: %d quadros (%.1f s) -> %s" % (f - 1, (f - 1) / FPS, edl["saida"]))
bpy.ops.render.render(animation=True)
