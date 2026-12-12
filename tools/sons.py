"""Usa o explorar.py do nabla-zero (Explorar do ElevenLabs: busca e download sem gastar credito), mas grava os
arquivos, a ultima busca e o lote em assets/sounds_src deste mod e usa o ffmpeg de D:\\ferramentas.
uso: python tools/sons.py buscar "..." | ouvir N | baixar N nome | saldo"""
import importlib.util, pathlib, sys
NZ = pathlib.Path(r"D:\nabla-zero\shared\sfx\eleven_explore\explorar.py")
OUT = pathlib.Path(__file__).resolve().parents[1] / "assets" / "sounds_src"
spec = importlib.util.spec_from_file_location("explorar", NZ)
m = importlib.util.module_from_spec(spec)
sys.argv[0] = str(NZ)
spec.loader.exec_module(m)
m.FF, m.FP = r"D:\ferramentas\ffmpeg.exe", r"D:\ferramentas\ffprobe.exe"
m.HERE = OUT
m.ROOT = OUT.parents[1]  # so o print do baixar mostra o caminho relativo ao mod (antes quebrava com ValueError)
m.ULTIMA = OUT / ".ultima_busca.json"
OUT.mkdir(parents=True, exist_ok=True)
m.main()
