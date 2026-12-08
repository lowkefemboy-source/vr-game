"""The four buyable monsters, each remade from the rigged gorilla (same bones, so the game drives them all alike):
  saw    - RIPSAW: a stitched butcher with a chainsaw where his right hand was
  hammer - QUAKE: a magma rock brute with iron hammer blocks on both fists
  drill  - BORER: a starved deep-mine miner with a drill for a right arm and a helmet lamp
  claws  - STALKER: a black chitin hunter with long blade claws on every finger
usage: blender -b Ape_PlayerModel.blend -P monsters.py -- VARIANT OUT_DIR TEX_DIR [PREVIEW_PNG]"""
import sys, os, importlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
argv = sys.argv[sys.argv.index("--") + 1:]
VAR, OUT, TEXD = argv[0], argv[1], argv[2]
PREV = argv[3] if len(argv) > 3 else None
os.makedirs(OUT, exist_ok=True)
os.makedirs(TEXD, exist_ok=True)
import mcommon, mparts, mfinish
mfinish.TEXD, mfinish.OUT = TEXD, OUT
v = importlib.import_module("v_" + VAR)
v.build(TEXD, PREV)
print("MONSTER DONE", VAR, flush=True)
