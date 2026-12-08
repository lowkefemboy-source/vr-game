"""Gore textures for the torn-in-half gorilla (plain Python 3 + numpy/scipy/Pillow):
    python make_gore_tex.py [<Assets/Gorilla/Model/textures dir>] [preview.png]
Writes, in the style of the neck-stump cross-section (Ape_Wound_Neck.png):
  Ape_Wound_Torso.png    body cross-section down the middle, u = back -> front, v = bottom -> top
                         (v 0..0.70 torso up to the neck, 0.70..1 the head), alpha = wetness
  Ape_Wound_Torso_N.png  its normal map
  Ape_Wound_Torso_H.png  its relief, small, read by the game to make the cut surface lumpy
  Gore_Organ_*.png       lung, heart, liver, kidney, stomach, gut (wrap around in u), alpha = wetness
  Gore_Tissue_N.png      wet tissue bumps for the organs
  Gore_Fiber.png / _N    stringy fibres (grey, tinted per strand) for tissue strings
The cut face's skin edge and fat layer are drawn by the Gorilla/Meat shader from the mesh, not painted here."""
import os, sys
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "school_blender"))
from school_tex import noise, normal_from_height  # noqa: E402

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "Assets", "Gorilla", "Model", "textures")
PREVIEW = sys.argv[2] if len(sys.argv) > 2 else None
os.makedirs(OUT, exist_ok=True)
RNG = np.random.default_rng(77)


def C(r, g, b):
    return np.array([r, g, b], dtype=np.float64)


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def save_rgb(name, rgb, alpha=None):
    a = np.clip(rgb, 0, 1)
    if alpha is not None:
        img = Image.fromarray((np.dstack([a, np.clip(alpha, 0, 1)]) * 255 + 0.5).astype(np.uint8), "RGBA")
    else:
        img = Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGB")
    img.save(os.path.join(OUT, name))
    return img


def save_normal(name, height, strength):
    save_rgb(name, normal_from_height(height, strength))


# ====================================================================== the cross-section
N = 1024
YS, XS = np.mgrid[0:N, 0:N]
U = (XS + 0.5) / N
V = 1.0 - (YS + 0.5) / N
NECK = 0.70
ALB = np.zeros((N, N, 3))
HGT = np.full((N, N), 0.5)
WET = np.full((N, N), 0.7)


_w1, _w2 = noise(N, N, 9, 501), noise(N, N, 9, 502)
_w3, _w4 = noise(N, N, 40, 503, 2), noise(N, N, 40, 504, 2)
WU = U + (_w1 - 0.5) * 0.014 + (_w3 - 0.5) * 0.004
WV = V + (_w2 - 0.5) * 0.014 + (_w4 - 0.5) * 0.004


def ellipse(cu, cv, ru, rv, ang=0.0):
    du, dv = WU - cu, WV - cv
    c, s = np.cos(ang), np.sin(ang)
    x, y = (du * c + dv * s) / ru, (-du * s + dv * c) / rv
    return (np.sqrt(x * x + y * y) - 1.0) * min(ru, rv)


def rrect(cu, cv, hu, hv, r, ang=0.0):
    du, dv = WU - cu, WV - cv
    c, s = np.cos(ang), np.sin(ang)
    x, y = np.abs(du * c + dv * s) - hu + r, np.abs(-du * s + dv * c) - hv + r
    return np.sqrt(np.maximum(x, 0) ** 2 + np.maximum(y, 0) ** 2) + np.minimum(np.maximum(x, y), 0) - r


def inside(sd, soft=0.0016):
    return sstep(soft, -soft, sd)


def paint(m, color, h=None, w=None):
    m3 = m[..., None]
    ALB[:] = ALB * (1 - m3) + np.asarray(color) * m3
    if h is not None:
        HGT[:] = HGT * (1 - m) + h * m
    if w is not None:
        WET[:] = WET * (1 - m) + w * m


n_lo = noise(N, N, 5, 1)
n_mid = noise(N, N, 22, 2)
n_hi = noise(N, N, 90, 3)
n_pore = noise(N, N, 200, 4, 2)

# --- muscle: bundles outlined by pale connective tissue, fine fibres running a different way in each bundle
pts = np.column_stack([RNG.uniform(0, N, 170), RNG.uniform(0, N, 170)])
tree = cKDTree(pts)
_qx = XS + (noise(N, N, 7, 511) - 0.5) * 70
_qy = YS + (noise(N, N, 7, 512) - 0.5) * 70
d, idx = tree.query(np.column_stack([_qx.ravel(), _qy.ravel()]), k=2)
d1, d2 = d[:, 0].reshape(N, N), d[:, 1].reshape(N, N)
cell = idx[:, 0].reshape(N, N)
border = d2 - d1
ang = RNG.uniform(0, np.pi, len(pts))[cell]
fib = 0.5 + 0.5 * np.sin((XS * np.cos(ang) + YS * np.sin(ang)) / 1.9 + n_mid * 7 + n_hi * 3)
shade = RNG.uniform(0.82, 1.12, len(pts))[cell]
fascia = sstep(1.9, 0.4, border + (n_hi - 0.5) * 2.0) * sstep(0.35, 0.6, noise(N, N, 14, 513))
seam = sstep(4.5, 1.5, border) * sstep(0.62, 0.75, noise(N, N, 6, 514))       # a few thicker fatty seams
muscle = (C(0.36, 0.018, 0.035) * (1 - n_lo[..., None] * 0.65) + C(0.62, 0.085, 0.09) * (n_lo[..., None] * 0.65))
muscle = muscle * (shade * (0.86 + 0.18 * fib))[..., None]
muscle = muscle * (0.7 + 0.3 * sstep(0.15, 0.5, n_mid))[..., None]          # darker, bloodier patches
ALB[:] = muscle * (1 - fascia[..., None] * 0.5) + C(0.8, 0.55, 0.52) * fascia[..., None] * 0.5
ALB[:] = ALB * (1 - seam[..., None] * 0.7) + C(0.86, 0.72, 0.5) * seam[..., None] * 0.7
HGT[:] = 0.5 + 0.12 * sstep(0, 18, border) - 0.06 * fascia - 0.05 * seam + (fib - 0.5) * 0.05 + (n_mid - 0.5) * 0.08
WET[:] = 0.68 + 0.14 * n_hi


def bone_fill(sd, rim=0.0045, h=0.66):
    """Cut bone: a hard pale rim round spongy bone with red marrow in the holes."""
    m = inside(sd)
    spong = n_pore > 0.6
    col = np.where(spong[..., None], C(0.66, 0.3, 0.24), C(0.87, 0.8, 0.66))
    col = col * (0.92 + 0.12 * n_hi)[..., None]
    paint(m, col, h - 0.05 * spong, 0.42)
    paint(m * sstep(-rim, -rim * 0.4, sd), C(0.94, 0.9, 0.8), h + 0.02, 0.5)


def cartilage(sd, h=0.6):
    paint(inside(sd), C(0.78, 0.82, 0.86) * (0.95 + 0.08 * n_mid)[..., None], h, 0.62)


def fat(m, h=0.55):
    col = C(0.9, 0.76, 0.42) * (0.88 + 0.18 * n_hi)[..., None]
    col = col * (1 - 0.25 * sstep(0.6, 0.8, n_mid))[..., None] + C(0.6, 0.12, 0.08) * (0.25 * sstep(0.6, 0.8, n_mid))[..., None]
    paint(m, col, h + 0.05 * (n_hi - 0.5), 0.6)


def tube(sd_wall, sd_lumen, wall, lumen=C(0.2, 0.02, 0.03)):
    paint(inside(sd_wall), wall * (0.92 + 0.12 * n_hi)[..., None], 0.62, 0.8)
    paint(inside(sd_lumen), lumen, 0.32, 0.9)


# --- back muscles are already there; the spine: vertebral bodies and discs stacked up the back
SPU = 0.235
verts = []
v = 0.07
while v < NECK + 0.02:
    small = 0.8 if v > 0.6 else 1.0
    verts.append((v, small))
    v += 0.054 * small
for v, small in verts:
    bone_fill(rrect(SPU, v, 0.05 * small, 0.0195 * small, 0.008))
    cartilage(rrect(SPU, v + 0.027 * small, 0.046 * small, 0.0055 * small, 0.004))
    paint(inside(ellipse(SPU, v + 0.027 * small, 0.016 * small, 0.004 * small)), C(0.8, 0.6, 0.6), 0.58, 0.7)
    bone_fill(ellipse(0.112, v - 0.006, 0.042 * small, 0.0075 * small, -0.38))      # spike out the back
    if 0.4 < v < 0.66:
        bone_fill(ellipse(0.318, v + 0.008, 0.0105, 0.0145))                        # rib heads beside it
# spinal cord in its canal, up into the brain stem
canal = rrect(0.158, 0.43, 0.024, 0.37, 0.02)
paint(inside(canal), C(0.3, 0.02, 0.04), 0.36, 0.9)
cord = rrect(0.158, 0.43, 0.0155, 0.365, 0.015)
paint(inside(cord), C(0.93, 0.8, 0.74) * (0.95 + 0.07 * n_hi)[..., None], 0.62, 0.72)
paint(inside(rrect(0.158, 0.43, 0.0025, 0.36, 0.002)), C(0.78, 0.5, 0.52), 0.58)

# --- chest: lungs filling it, the heart low and to the front, the aorta arching over to the spine
chest = ellipse(0.59, 0.52, 0.27, 0.13)
lung = C(0.82, 0.52, 0.55) * (0.82 + 0.3 * noise(N, N, 50, 11))[..., None]
lung = np.where((n_pore > 0.68)[..., None], C(0.5, 0.18, 0.22), lung)
blot = sstep(0.62, 0.78, noise(N, N, 12, 13))
lung = lung * (1 - blot[..., None] * 0.45) + C(0.5, 0.1, 0.14) * blot[..., None] * 0.45
paint(inside(chest, 0.003), lung, None, 0.62)
HGT[:] = np.where(inside(chest) > 0.5, 0.63 + 0.07 * (n_mid - 0.5) - 0.06 * (n_pore > 0.68), HGT)
for _ in range(9):                                                                  # bronchi and vessels
    cu, cv = 0.59 + RNG.uniform(-0.2, 0.2), 0.52 + RNG.uniform(-0.09, 0.09)
    r = RNG.uniform(0.007, 0.013)
    if RNG.random() < 0.5:
        tube(ellipse(cu, cv, r, r * 0.85), ellipse(cu, cv, r * 0.55, r * 0.45), C(0.9, 0.86, 0.84), C(0.12, 0.03, 0.04))
    else:
        tube(ellipse(cu, cv, r, r), ellipse(cu, cv, r * 0.7, r * 0.7), C(0.55, 0.06, 0.08), C(0.22, 0.0, 0.02))
heart = ellipse(0.665, 0.462, 0.13, 0.082, -0.45)
myo = C(0.5, 0.045, 0.07) * (0.88 + 0.2 * fib)[..., None]
paint(inside(heart, 0.003), myo, 0.66, 0.8)
fat(inside(heart) * sstep(-0.02, -0.006, heart) * sstep(0.44, 0.5, V) * sstep(0.35, 0.65, n_mid + 0.3))
for (cu, cv, ru, rv) in ((0.625, 0.477, 0.05, 0.034), (0.712, 0.447, 0.044, 0.03)):
    paint(inside(ellipse(cu, cv, ru, rv, -0.45)), C(0.2, 0.0, 0.02), 0.33, 0.94)
ac = np.hypot(U - 0.5, (V - 0.565) * 1.2)
arc = (np.arctan2(V - 0.565, U - 0.5) > -0.1) & (U < 0.66)
paint(inside(np.abs(ac - 0.085) - 0.012) * arc, C(0.88, 0.7, 0.66), 0.62, 0.8)
paint(inside(np.abs(ac - 0.085) - 0.0065) * arc, C(0.22, 0.0, 0.02), 0.34, 0.92)
# front of the chest: breastbone and rib cartilage
bone_fill(rrect(0.925, 0.53, 0.017, 0.12, 0.012))
cartilage(rrect(0.912, 0.395, 0.012, 0.02, 0.008))
for k in range(5):
    cartilage(ellipse(0.884, 0.45 + 0.045 * k, 0.0085, 0.012))
# diaphragm: a dome of dark muscle under the lungs and heart
dline = 0.384 + 0.036 * np.sin(np.clip((U - 0.3) / 0.62, 0, 1) * np.pi)
dia = sstep(0.009, 0.006, np.abs(V - dline)) * (U > 0.3) * (U < 0.92)
paint(dia, C(0.38, 0.025, 0.045) * (0.85 + 0.25 * fib)[..., None], 0.58, 0.7)

# --- belly: liver under the diaphragm, stomach, a kidney at the back, the rest coils of gut in fat
below = sstep(0.0, -0.01, V - (dline - 0.008))
liver = ellipse(0.665, 0.315, 0.24, 0.056, 0.06)
lc = C(0.36, 0.07, 0.06) * (0.86 + 0.24 * noise(N, N, 120, 21))[..., None]
paint(inside(liver, 0.003) * below, lc, 0.62, 0.9)
for _ in range(6):
    cu, cv = 0.665 + RNG.uniform(-0.18, 0.18), 0.315 + RNG.uniform(-0.03, 0.03)
    r = RNG.uniform(0.005, 0.01)
    tube(ellipse(cu, cv, r, r), ellipse(cu, cv, r * 0.6, r * 0.6), C(0.62, 0.3, 0.3), C(0.18, 0.0, 0.02))
stom = ellipse(0.445, 0.255, 0.075, 0.036, 0.3)
paint(inside(stom, 0.003), C(0.88, 0.56, 0.48), 0.62, 0.86)
folds = 0.5 + 0.5 * np.sin((U * np.cos(0.3) + V * np.sin(0.3)) * 260 + n_mid * 9)
inner = inside(stom + 0.01)
paint(inner, (C(0.82, 0.44, 0.44) * folds[..., None] + C(0.58, 0.2, 0.24) * (1 - folds[..., None])), 0.58 + 0.06 * folds, 0.9)
fat(inside(ellipse(0.352, 0.235, 0.047, 0.062)))
kid = ellipse(0.352, 0.235, 0.034, 0.049)
rays = 0.5 + 0.5 * np.sin(np.arctan2(V - 0.235, U - 0.352) * 9)
paint(inside(kid), C(0.5, 0.17, 0.13) * (1 - 0.3 * rays[..., None] * inside(kid + 0.012)[..., None]), 0.63, 0.8)
paint(inside(ellipse(0.344, 0.235, 0.01, 0.018)), C(0.86, 0.76, 0.66), 0.55, 0.7)

gut_zone = (inside(ellipse(0.62, 0.15, 0.305, 0.115)) * sstep(0.245, 0.225, V) * (1 - inside(ellipse(0.352, 0.235, 0.05, 0.065)))
            * (1 - inside(stom + 0.004)))
fat(gut_zone, 0.52)
gpts = []
for _ in range(20000):
    cu, cv = RNG.uniform(0.3, 0.95), RNG.uniform(0.02, 0.26)
    if gut_zone[min(int((1 - cv) * N), N - 1), min(int(cu * N), N - 1)] < 0.5:
        continue
    if any((cu - a) ** 2 + (cv - b) ** 2 < 0.034 ** 2 for a, b in gpts):
        continue
    gpts.append((cu, cv))
gtree = cKDTree(np.array(gpts) * N)
gq = np.column_stack([(WU * N).ravel(), ((V + (_w2 - 0.5) * 0.02) * N).ravel()])
gd, gi = gtree.query(gq, k=2)
g1, g2 = gd[:, 0].reshape(N, N), gd[:, 1].reshape(N, N)
gcell = gi[:, 0].reshape(N, N)
gb = g2 - g1                                                   # distance to the seam between loops
grad = RNG.uniform(19, 27, len(gpts))[gcell]                   # loop radius in pixels
inner = np.clip(1 - g1 / grad, 0, 1)                           # 1 at the middle of a loop, 0 at its edge
loop = gut_zone * sstep(0.0, 0.08, inner) * sstep(0.5, 2.5, gb)   # round where free, squashed flat where loops press together
gap = gut_zone * (1 - loop)
paint(gap * sstep(0.55, 0.7, noise(N, N, 30, 515)), C(0.86, 0.72, 0.44) * (0.85 + 0.2 * n_hi)[..., None], 0.5, 0.6)
paint(gap * sstep(0.7, 0.55, noise(N, N, 30, 515)), C(0.16, 0.0, 0.02), 0.4, 0.95)   # dark wet gaps between coils
dome = np.sqrt(np.clip(inner * 1.8, 0, 1))
wall = C(0.9, 0.6, 0.53) * (0.82 + 0.2 * n_hi)[..., None] * (0.62 + 0.38 * dome)[..., None]
paint(loop, wall, 0.46 + 0.36 * dome, 0.9)
muc = loop * sstep(0.34, 0.42, inner)
paint(muc, C(0.72, 0.3, 0.33) * (0.85 + 0.25 * n_mid)[..., None], 0.5 + 0.32 * dome, 0.92)
lum = loop * sstep(0.7, 0.78, inner + (n_mid - 0.5) * 0.3)
paint(lum, C(0.28, 0.07, 0.05), 0.47, 0.96)
circles = gpts
print("gut loops", len(circles))
# front wall of the belly: a thin fat line under the muscle
fat(sstep(0.006, 0.003, np.abs(U - 0.9 + 0.01 * np.sin(V * 40))) * (V > 0.05) * (V < 0.37))

# --- neck: windpipe with its cartilage rings at the front, gullet behind it
paint(inside(rrect(0.7, 0.665, 0.011, 0.05, 0.01)), C(0.82, 0.5, 0.5), 0.6, 0.85)
paint(inside(rrect(0.7, 0.665, 0.002, 0.045, 0.002)), C(0.45, 0.12, 0.14), 0.5)
paint(inside(rrect(0.795, 0.665, 0.02, 0.055, 0.014)), C(0.12, 0.02, 0.03), 0.33, 0.9)
for j in range(9):
    cartilage(ellipse(0.82, 0.62 + 0.0115 * j, 0.0075, 0.0042))

# --- head: brain in its skull at the back and top, the face at the front (nose, tongue, jaw, teeth)
H0 = NECK


def hv(t):
    return H0 + (1 - H0) * t


skull = ellipse(0.4, hv(0.71), 0.35, (1 - H0) * 0.29)
bone_fill(skull, 0.005)
brain = ellipse(0.4, hv(0.71), 0.33, (1 - H0) * 0.262)
g = noise(N, N, 26, 31, 3)
sulci = np.exp(-((np.mod(g * 7 + (n_mid - 0.5) * 0.6, 1.0) - 0.5) ** 2) / 0.004)
grey = C(0.8, 0.6, 0.6) * (0.92 + 0.1 * n_hi)[..., None]
grey = grey * (1 - 0.6 * sulci[..., None]) + C(0.42, 0.12, 0.16) * 0.6 * sulci[..., None]
paint(inside(brain, 0.003), grey, 0.64 - 0.12 * sulci, 0.8)
paint(inside(ellipse(0.45, hv(0.64), 0.15, (1 - H0) * 0.07), 0.012) * 0.75, C(0.88, 0.78, 0.74) * (0.95 + 0.06 * n_hi)[..., None], 0.62, 0.75)
cer = ellipse(0.17, hv(0.27), 0.085, (1 - H0) * 0.15)
leaves = 0.5 + 0.5 * np.sin(np.hypot(U - 0.2, V - hv(0.3)) * 520 + n_mid * 4)
paint(inside(cer), C(0.8, 0.62, 0.62) * (0.8 + 0.25 * leaves[..., None]), 0.6 + 0.05 * leaves, 0.78)
paint(inside(rrect(0.2, hv(0.16), 0.03, (1 - H0) * 0.17, 0.02, 0.25)), C(0.93, 0.8, 0.74), 0.62, 0.72)
paint(inside(ellipse(0.82, hv(0.46), 0.12, (1 - H0) * 0.1)), C(0.15, 0.03, 0.04), 0.3, 0.9)    # nose
for k in range(3):
    paint(inside(ellipse(0.79 + 0.02 * k, hv(0.39 + 0.07 * k), 0.07, (1 - H0) * 0.022, 0.12)), C(0.86, 0.55, 0.55), 0.6, 0.85)
bone_fill(rrect(0.78, hv(0.34), 0.16, (1 - H0) * 0.02, 0.004))                                 # palate
tongue = ellipse(0.73, hv(0.23), 0.17, (1 - H0) * 0.09)
tc = C(0.8, 0.32, 0.34) * (0.85 + 0.2 * fib)[..., None]
tc = np.where((n_pore > 0.72)[..., None], C(0.9, 0.55, 0.55), tc)
paint(inside(tongue, 0.003), tc, 0.62, 0.85)
bone_fill(rrect(0.74, hv(0.07), 0.2, (1 - H0) * 0.045, 0.012))                                  # jaw
for (tv, th) in ((0.31, 0.09), (0.14, 0.08)):
    paint(inside(rrect(0.96, hv(tv), 0.022, (1 - H0) * th, 0.006)), C(0.95, 0.93, 0.86), 0.68, 0.7)
paint(inside(rrect(0.93, hv(0.3), 0.012, (1 - H0) * 0.12, 0.005)), C(0.93, 0.9, 0.82), 0.68, 0.7)

# --- blood over everything: pooled in the hollows, darker and wetter
pool = sstep(0.58, 0.78, noise(N, N, 9, 41)) * 0.55 + sstep(0.47, 0.4, gaussian_filter(HGT, 3)) * 0.5
pool = np.clip(pool, 0, 0.85)
ALB[:] = ALB * (1 - pool[..., None]) + (ALB * C(0.55, 0.12, 0.14) + C(0.12, 0.0, 0.01)) * pool[..., None]
WET[:] = np.clip(WET * (1 - pool) + 0.95 * pool, 0, 1)
HGT[:] = HGT - 0.03 * pool

# brighter and juicier, like the neck stump: lift the reds, keep the darks
lum = ALB.mean(axis=2, keepdims=True)
ALB[:] = np.clip(lum + (ALB - lum) * 1.12, 0, 1) * 1.2 + 0.008
H_s = gaussian_filter(HGT, 1.2)
save_rgb("Ape_Wound_Torso.png", ALB, np.clip(WET * 1.05, 0, 1))
save_normal("Ape_Wound_Torso_N.png", H_s, 9.0)
small = Image.fromarray((np.clip(gaussian_filter(HGT, 6), 0, 1) * 255).astype(np.uint8), "L").resize((128, 128), Image.BILINEAR)
small.save(os.path.join(OUT, "Ape_Wound_Torso_H.png"))

# ====================================================================== organs (wrap around in u)
M = 256
oy, ox = np.mgrid[0:M, 0:M]
ov = 1.0 - (oy + 0.5) / M


def onoise(c, s, o=4):
    return noise(M, M, c, s, o)


def veins(seed, count=7, width=1.4):
    """Branching dark lines running down the organ (a cheap fractal)."""
    out = np.zeros((M, M))
    rng = np.random.default_rng(seed)
    wob = onoise(10, seed + 5)
    for _ in range(count):
        x0, w0 = rng.uniform(0, M), width * rng.uniform(0.7, 1.4)
        drift = rng.uniform(-0.6, 0.6)
        xs = x0 + drift * oy + (wob[:, int(x0) % M][:, None] - 0.5) * 30
        dx = np.abs((ox - xs + M / 2) % M - M / 2)
        out = np.maximum(out, sstep(w0 + 1.0, w0 * 0.3, dx) * sstep(rng.uniform(0, 0.6), 1.0, ov))
    return out


organs = {}
lo1, hi1, pore = onoise(5, 101), onoise(40, 102), onoise(120, 103, 2)
c = C(0.88, 0.56, 0.58) * (0.85 + 0.3 * lo1)[..., None]
c = np.where((pore > 0.75)[..., None], C(0.62, 0.26, 0.3), c)
c = c * (1 - 0.3 * sstep(0.66, 0.82, onoise(8, 104)))[..., None]
c = c * (1 - 0.5 * veins(105, 5, 1.0))[..., None] + C(0.4, 0.05, 0.08) * (0.5 * veins(105, 5, 1.0))[..., None]
organs["Lung"] = (c, 0.5)
c = C(0.47, 0.05, 0.07) * (0.85 + 0.25 * lo1)[..., None]
fatband = sstep(0.68, 0.8, ov + (hi1 - 0.5) * 0.25)
c = c * (1 - fatband[..., None]) + C(0.9, 0.76, 0.42) * (0.9 + 0.2 * hi1)[..., None] * fatband[..., None]
vv = veins(106, 6, 1.6)
c = c * (1 - 0.7 * vv[..., None]) + C(0.3, 0.0, 0.03) * 0.7 * vv[..., None]
organs["Heart"] = (c, 0.85)
c = C(0.34, 0.065, 0.055) * (0.85 + 0.25 * onoise(90, 107))[..., None] * (0.9 + 0.15 * lo1)[..., None]
organs["Liver"] = (c, 0.92)
c = C(0.46, 0.13, 0.1) * (0.88 + 0.2 * lo1)[..., None]
organs["Kidney"] = (c, 0.86)
c = C(0.88, 0.56, 0.5) * (0.88 + 0.2 * lo1)[..., None]
vv = veins(108, 9, 1.0)
c = c * (1 - 0.6 * vv[..., None]) + C(0.55, 0.06, 0.1) * 0.6 * vv[..., None]
organs["Stomach"] = (c, 0.88)
c = C(0.9, 0.6, 0.54) * (0.88 + 0.18 * lo1)[..., None]
fatb = sstep(0.66, 0.8, onoise(6, 109))
c = c * (1 - 0.6 * fatb[..., None]) + C(0.9, 0.76, 0.44) * 0.6 * fatb[..., None]
vv = veins(110, 10, 1.0)
c = c * (1 - 0.65 * vv[..., None]) + C(0.6, 0.05, 0.08) * 0.65 * vv[..., None]
organs["Gut"] = (c, 0.92)
for name, (col, wet) in organs.items():
    save_rgb("Gore_Organ_%s.png" % name, col, np.full((M, M), wet) * (0.9 + 0.1 * hi1))
tissue_h = 0.6 * onoise(30, 120) + 0.4 * onoise(80, 121, 2)
save_normal("Gore_Tissue_N.png", gaussian_filter(tissue_h, 0.8), 3.0)

# fibres: fine streaks along v (tiles both ways), grey so each strand can tint it
F = 128
fy, fx = np.mgrid[0:F * 2, 0:F]
st = noise(16, F, 26, 130, 3)
streak = st[(fy * 16 // (F * 2)) % 16, fx]
fine = noise(F * 2, F, 60, 131, 2)
fh = 0.55 * streak + 0.45 * fine
save_rgb("Gore_Fiber.png", np.dstack([0.72 + 0.4 * fh] * 3), 0.75 + 0.2 * fine)
save_normal("Gore_Fiber_N.png", fh, 2.5)

if PREVIEW:
    tiles = [Image.open(os.path.join(OUT, "Ape_Wound_Torso.png")).convert("RGB").resize((512, 512))]
    tiles.append(Image.open(os.path.join(OUT, "Ape_Wound_Torso_N.png")).convert("RGB").resize((512, 512)))
    sheet = Image.new("RGB", (512 * 2 + 256 * 2, 512), (30, 30, 30))
    sheet.paste(tiles[0], (0, 0))
    sheet.paste(tiles[1], (512, 0))
    for k, name in enumerate(organs):
        im = Image.open(os.path.join(OUT, "Gore_Organ_%s.png" % name)).convert("RGB").resize((128, 128))
        sheet.paste(im, (1024 + (k % 4) * 128, (k // 4) * 128))
    sheet.paste(Image.open(os.path.join(OUT, "Gore_Fiber.png")).convert("RGB").resize((64, 128)), (1024, 256))
    sheet.paste(Image.open(os.path.join(OUT, "Ape_Wound_Torso_H.png")).convert("RGB").resize((256, 256)), (1024 + 256, 256))
    sheet.save(PREVIEW)
print("GORE TEX DONE")
