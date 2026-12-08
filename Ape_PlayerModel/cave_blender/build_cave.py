"""The mine under the Big Forest (Blender 5.2, headless):
    blender -b -P build_cave.py -- <Unity Assets/Gorilla/Cave dir> [preview.png]
Writes Textures/T_*.png, Cave.fbx (rock chunks S_Rock_*, props S_Props_<area>, crystals S_Crystal_*, lava W_Lava,
daylight X_Day, ore prototypes P_Ore_<Type> and P_OreStub, markers) and Cave_Layout.json (ore spots, lights,
gates, crawler paths), read by Unity's CaveSetup.
Blender is Z-up, metres; the hub is at the origin. Four areas, each opened by a level:
  0 MINE      timber-propped tunnels with rails, carts and lanterns round a hub (crusher, stash, shop) - coal, iron
  1 CRYSTALS  a big natural cavern full of glowing cyan and purple crystals - gold, crystal
  2 LAVA      black basalt, a lava river with a stone bridge - ruby, gold
  3 DEEP      a huge dark cavern, a giant fossil skeleton in the wall, glowing fungi - diamond, fossil, bones
The rock is carved from a signed distance field (chambers, tunnels, flat floors, noise) and meshed with surface
nets, so the walls are smooth, lumpy and closed."""
import bpy, bmesh, math, os, sys, json, random
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "school_blender"))
sys.path.insert(0, os.path.join(HERE, "..", "bigforest_blender"))
from school_tex import C, lerp, smooth, noise as tnoise, normal_from_height, painted_metal, metal as tmetal  # noqa: E402
import forest_tex as FT  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
PREVIEW = argv[1] if len(argv) > 1 else None
TEXDIR = os.path.join(OUT, "Textures")
os.makedirs(TEXDIR, exist_ok=True)
R = random.Random(777)
bpy.ops.wm.read_factory_settings(use_empty=True)
UP = Vector((0, 0, 1))
TAU = 2 * math.pi
MINE, CRYSTALS, LAVA, DEEP = 0, 1, 2, 3
ORES = ["Coal", "Iron", "Gold", "Crystal", "Ruby", "Diamond", "Fossil", "Bones"]


def rnd(a, b):
    return R.uniform(a, b)


# ====================================================================== textures
def cave_rock(n=512):
    """Layered grey-brown rock with strata, cracks and mineral flecks (texture = 3 m)."""
    yy = np.mgrid[0:n, 0:n][0] / n
    warp = tnoise(n, n, 3, 401, 3)
    strata = 0.5 + 0.5 * np.sin((yy * 9 + warp * 1.6) * TAU)
    base = lerp(C(0.27, 0.25, 0.23), C(0.42, 0.39, 0.35), strata * 0.6 + tnoise(n, n, 8, 402, 4) * 0.4)
    crack = smooth(0.035, 0.0, np.abs(tnoise(n, n, 5, 403, 4) - 0.5))
    base *= (1 - 0.65 * crack)[..., None]
    fleck = tnoise(n, n, 110, 404, 2)
    base = lerp(base, C(0.58, 0.55, 0.5), smooth(0.78, 0.9, fleck) * 0.6)
    base = lerp(base, C(0.36, 0.26, 0.18), smooth(0.66, 0.8, tnoise(n, n, 6, 405, 3)) * 0.5)   # rusty seams
    height = strata * 0.3 + tnoise(n, n, 8, 402, 4) * 0.5 - crack * 0.6 + fleck * 0.1
    return np.clip(base, 0, 1), None, height


def basalt(n=512):
    """Black volcanic rock with glassy flecks and fine red-hot cracks near the lava."""
    base = C(0.09, 0.085, 0.085) * (0.7 + 0.6 * tnoise(n, n, 7, 411, 4))[..., None]
    fleck = tnoise(n, n, 140, 412, 2)
    base = lerp(base, C(0.25, 0.24, 0.26), smooth(0.8, 0.92, fleck) * 0.7)
    col = np.abs(tnoise(n, n, 4, 413, 3) - 0.5)
    joints = smooth(0.03, 0.0, col)
    base *= (1 - 0.7 * joints)[..., None]
    height = tnoise(n, n, 7, 411, 4) * 0.6 - joints * 0.7 + fleck * 0.15
    return np.clip(base, 0, 1), None, height


def timber(n=512):
    rgb, a, h = FT.dead_wood(n)
    lum = rgb.mean(axis=2, keepdims=True)
    return np.clip(lum * C(1.25, 0.92, 0.62) * 0.95, 0, 1), a, h


def paint_red(n=512):
    """Red machine paint, worn to rust at the edges, with rows of rivet heads (for the crusher)."""
    rgb, a, h = painted_metal(n, C(0.56, 0.12, 0.07), 501)
    yy, xx = np.mgrid[0:n, 0:n]
    rivet = (((xx % 64) - 32) ** 2 + ((yy % 128) - 10) ** 2) < 30
    rgb = np.where(rivet[..., None], rgb * 1.25 + 0.04, rgb)
    seam = (yy % 128) < 3
    rgb = np.where(seam[..., None], rgb * 0.45, rgb)
    hh = (h if np.ndim(h) else np.full((n, n), float(h))) + rivet * 0.6 - seam * 0.5
    return np.clip(rgb, 0, 1), a, hh


def hazard(n=256):
    """Yellow and black warning stripes, scuffed."""
    yy, xx = np.mgrid[0:n, 0:n]
    band = ((xx + yy) // (n // 4)) % 2 == 0
    rgb = np.where(band[..., None], C(0.95, 0.72, 0.08), C(0.05, 0.05, 0.05))
    dirt = tnoise(n, n, 10, 511, 3)
    rgb = rgb * (0.75 + 0.3 * dirt)[..., None]
    scuff = smooth(0.8, 0.9, tnoise(n, n, 40, 512, 2))
    rgb = lerp(rgb, C(0.35, 0.33, 0.3), scuff * 0.6)
    return np.clip(rgb, 0, 1), None, dirt * 0.3 - scuff * 0.2


def iron(n=512):
    """Dark, worn iron with brighter rubbed edges (bands, wheels, rollers)."""
    rgb, _, _ = tmetal(n)
    rgb = rgb * 0.45
    rub = smooth(0.7, 0.9, tnoise(n, n, 20, 521, 3))
    rgb = lerp(rgb, C(0.5, 0.5, 0.52), rub * 0.4)
    return np.clip(rgb, 0, 1), None, tnoise(n, n, 30, 522, 3) * 0.4


TEXTURES = {"CaveRock": (cave_rock, 5.0), "Basalt": (basalt, 4.0), "Timber": (timber, 3.0),
            "Moss": (FT.moss, 4.0), "Paint": (paint_red, 3.0), "Hazard": (hazard, 1.5), "Iron": (iron, 2.0)}


def save_textures():
    for name, (fn, strength) in TEXTURES.items():
        rgb, alpha, height = fn()
        h, w = rgb.shape[:2]
        for fname, arr, color in (("T_" + name, np.dstack([np.clip(rgb, 0, 1), np.ones((h, w))]), True),
                                  ("T_" + name + "_N", None, False)):
            if arr is None:
                if height is None or strength <= 0:
                    continue
                arr = np.dstack([normal_from_height(height, strength), np.ones((h, w))])
            img = bpy.data.images.new(fname, w, h, alpha=True)
            img.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
            img.pixels.foreach_set(arr.astype(np.float32).ravel())
            img.filepath_raw = os.path.join(TEXDIR, fname + ".png")
            img.file_format = 'PNG'
            img.save()


# ====================================================================== layout
# chambers: (name, centre x, y, floor z, radii x, y, z, area, roughness)
CHAMBERS = [
    ("HUB", 0, 0, 0, 14, 11, 7, MINE, 0.9),
    ("NORTH", -9, 27, 0.4, 7, 6.5, 4.5, MINE, 1.0),
    ("EAST", 25, 13, 0.2, 8, 7, 4.8, MINE, 1.0),
    ("SOUTH", 5, -27, -1.0, 7, 7.5, 4.8, MINE, 1.0),
    ("CRYSTAL", 60, 46, -4, 19, 15, 10, CRYSTALS, 1.6),
    ("CRYSTAL2", 82, 22, -5, 11, 10, 7, CRYSTALS, 1.5),
    ("LAVA", 30, -72, -12, 23, 15, 11, LAVA, 1.5),
    ("DEEP", 86, -98, -22, 22, 19, 14, DEEP, 1.8),
    ("ARRIVE", -46, 0, 1.5, 4.5, 4.5, 3.6, MINE, 0.6),
]
CH = {c[0]: c for c in CHAMBERS}
# tunnels: (from, to, radius, area, mine-style (timber, rails), roughness)
TUNNELS = [
    ("ARRIVE", "HUB", 2.3, MINE, True, 0.7),
    ("HUB", "NORTH", 2.2, MINE, True, 0.7),
    ("HUB", "EAST", 2.2, MINE, True, 0.7),
    ("HUB", "SOUTH", 2.2, MINE, True, 0.7),
    ("EAST", "CRYSTAL", 2.4, CRYSTALS, False, 1.0),
    ("CRYSTAL", "CRYSTAL2", 2.6, CRYSTALS, False, 1.1),
    ("SOUTH", "LAVA", 2.4, LAVA, False, 1.0),
    ("LAVA", "DEEP", 2.6, DEEP, False, 1.1),
]
# the gates: where each locked area starts (fraction along its tunnel), the level that opens it
GATES = [(1, ("EAST", "CRYSTAL"), 0.3), (2, ("SOUTH", "LAVA"), 0.28), (3, ("LAVA", "DEEP"), 0.3)]
# a lava river across the lava cavern (a trench in the floor) and where the bridge crosses it
LAVA_RIVER = [(8, -60), (20, -66), (30, -72), (40, -78), (54, -84)]


def chamber_center(c):
    return Vector((c[1], c[2], c[3] + c[6] * 0.42))


def tunnel_points(t):
    a, b = CH[t[0]], CH[t[1]]
    pa = Vector((a[1], a[2], a[3]))
    pb = Vector((b[1], b[2], b[3]))
    return pa, pb


def tunnel_path(t):
    """The tunnel's floor line: from one chamber to the other, bending a little on the way (mine galleries less)."""
    pa, pb = tunnel_points(t)
    d = pb - pa
    L = Vector((d.x, d.y)).length
    side = Vector((d.x, d.y, 0)).normalized().cross(UP)
    rng = random.Random(hash(t[0] + t[1]) & 0xFFFF)
    n = max(1, int(L / 14))
    pts = [pa]
    for k in range(1, n + 1):
        f = k / (n + 1)
        sway = rng.uniform(-1, 1) * (1.6 if t[4] else 3.2) * math.sin(f * math.pi)
        pts.append(pa.lerp(pb, f) + side * sway)
    pts.append(pb)
    return pts


def path_at(pts, frac):
    """The point a fraction of the way along a polyline."""
    lens = [(b - a).length for a, b in zip(pts[:-1], pts[1:])]
    goal = sum(lens) * frac
    for (a, b), L in zip(zip(pts[:-1], pts[1:]), lens):
        if goal <= L:
            return a.lerp(b, goal / max(L, 1e-6)), (b - a).normalized()
        goal -= L
    return pts[-1], (pts[-1] - pts[-2]).normalized()


# ====================================================================== the rock: SDF on a grid
H = 0.5                                             # grid spacing (m)
X0, X1, Y0, Y1, Z0, Z1 = -54.0, 112.0, -122.0, 66.0, -40.0, 12.0
NX, NY, NZ = int((X1 - X0) / H) + 1, int((Y1 - Y0) / H) + 1, int((Z1 - Z0) / H) + 1


def vnoise3(P, seed, freq):
    """Smooth value noise in -1..1 for points P (N,3)."""
    q = P * freq
    i = np.floor(q).astype(np.int64)
    f = (q - i).astype(np.float32)
    f = f * f * (3 - 2 * f)

    def h(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761)
        n = (n ^ (n >> 13)) * 1274126177
        n = n ^ (n >> 16)
        return ((n & 0xFFFF).astype(np.float32) / 32767.5) - 1.0
    x, y, z = i[:, 0], i[:, 1], i[:, 2]
    fx, fy, fz = f[:, 0], f[:, 1], f[:, 2]
    c00 = h(x, y, z) * (1 - fx) + h(x + 1, y, z) * fx
    c10 = h(x, y + 1, z) * (1 - fx) + h(x + 1, y + 1, z) * fx
    c01 = h(x, y, z + 1) * (1 - fx) + h(x + 1, y, z + 1) * fx
    c11 = h(x, y + 1, z + 1) * (1 - fx) + h(x + 1, y + 1, z + 1) * fx
    return (c00 * (1 - fy) + c10 * fy) * (1 - fz) + (c01 * (1 - fy) + c11 * fy) * fz


def fbm(P, seed):
    return vnoise3(P, seed, 0.13) * 0.6 + vnoise3(P, seed + 1, 0.31) * 0.3 + vnoise3(P, seed + 2, 0.8) * 0.12


def element_sdfs():
    """(sdf function over points, aabb, area, roughness) for every chamber, tunnel and the lava trench."""
    els = []
    for c in CHAMBERS:
        cen, r, floor = chamber_center(c), Vector((c[4], c[5], c[6])), c[3]

        def f(P, cen=cen, r=r, floor=floor):
            q = (P - np.array(cen, np.float32)) / np.array(r, np.float32)
            d = (np.linalg.norm(q, axis=1) - 1.0) * min(r)
            return d, floor - P[:, 2]
        lo = cen - r - Vector((3, 3, 3))
        hi = cen + r + Vector((3, 3, 3))
        els.append((f, (lo, hi), c[7], c[8], c[0]))
    for t in TUNNELS:
      path = tunnel_path(t)
      for pa, pb in zip(path[:-1], path[1:]):
        rad, mine = t[2], t[4]

        def f(P, pa=pa, pb=pb, rad=rad, mine=mine):
            a, b = np.array(pa, np.float32), np.array(pb, np.float32)
            ab = b - a
            L2 = float(ab @ ab)
            tt = np.clip(((P - a) @ ab) / L2, 0, 1)
            floor = a[2] + (b[2] - a[2]) * tt
            c = a + tt[:, None] * ab
            c[:, 2] = floor + rad * 0.72                       # the tube's middle rides above the floor
            dv = P - c
            if mine:                                          # squarer mine galleries
                side = np.linalg.norm(dv[:, :2], axis=1)
                d = np.maximum(side - rad, np.abs(dv[:, 2]) - rad * 0.95) * 0.85 + np.linalg.norm(dv, axis=1) * 0.15 - rad * 0.12
            else:
                d = np.linalg.norm(dv * np.array([1, 1, 1.15], np.float32), axis=1) - rad
            return d, floor - P[:, 2]
        lo = Vector((min(pa.x, pb.x), min(pa.y, pb.y), min(pa.z, pb.z))) - Vector((rad + 3, rad + 3, 2))
        hi = Vector((max(pa.x, pb.x), max(pa.y, pb.y), max(pa.z, pb.z))) + Vector((rad + 3, rad + 3, rad * 2.5 + 3))
        els.append((f, (lo, hi), t[3], t[5], t[0] + "-" + t[1]))
    # the lava trench: a channel 1.6 m below the cavern floor along the river
    floor = CH["LAVA"][3]
    pts = [Vector((x, y, floor - 1.6)) for x, y in LAVA_RIVER]
    for pa, pb in zip(pts[:-1], pts[1:]):
        def f(P, pa=pa, pb=pb):
            a, b = np.array(pa, np.float32), np.array(pb, np.float32)
            ab = b - a
            tt = np.clip(((P - a) @ ab) / float(ab @ ab), 0, 1)
            c = a + tt[:, None] * ab
            dv = P - c
            d = np.maximum(np.linalg.norm(dv[:, :2], axis=1) - 2.4, np.abs(dv[:, 2] - 1.6) - 1.6)
            return d, pa.z - P[:, 2]
        lo = Vector((min(pa.x, pb.x), min(pa.y, pb.y), pa.z)) - Vector((5, 5, 1))
        hi = Vector((max(pa.x, pb.x), max(pa.y, pb.y), pa.z)) + Vector((5, 5, 5))
        els.append((f, (lo, hi), LAVA, 0.5, "trench"))
    return els


ELEMENTS = element_sdfs()


def grid_slice(lo, hi):
    i0 = max(0, int((lo.x - X0) / H)); i1 = min(NX, int((hi.x - X0) / H) + 2)
    j0 = max(0, int((lo.y - Y0) / H)); j1 = min(NY, int((hi.y - Y0) / H) + 2)
    k0 = max(0, int((lo.z - Z0) / H)); k1 = min(NZ, int((hi.z - Z0) / H) + 2)
    return i0, i1, j0, j1, k0, k1


def build_field():
    D = np.full((NX, NY, NZ), 6.0, np.float32)        # rock everywhere
    for f, (lo, hi), area, rough, name in ELEMENTS:
        i0, i1, j0, j1, k0, k1 = grid_slice(lo, hi)
        if i1 <= i0 or j1 <= j0 or k1 <= k0:
            continue
        gx = X0 + np.arange(i0, i1, dtype=np.float32) * H
        gy = Y0 + np.arange(j0, j1, dtype=np.float32) * H
        gz = Z0 + np.arange(k0, k1, dtype=np.float32) * H
        P = np.stack(np.meshgrid(gx, gy, gz, indexing="ij"), -1).reshape(-1, 3)
        cav, flo = f(P)
        n = fbm(P, 11)
        d = np.maximum(cav + rough * n, flo + 0.16 * n)        # bumpy walls and roof, a floor you can walk on
        D[i0:i1, j0:j1, k0:k1] = np.minimum(D[i0:i1, j0:j1, k0:k1], d.reshape(i1 - i0, j1 - j0, k1 - k0))
    # stalactites hanging from the roofs of the natural caverns
    rng = np.random.default_rng(5)
    for name in ("CRYSTAL", "CRYSTAL2", "LAVA", "DEEP"):
        c = CH[name]
        for _ in range(28):
            a = rng.uniform(0, TAU)
            rr = math.sqrt(rng.uniform(0, 1)) * 0.75
            x, y = c[1] + math.cos(a) * c[4] * rr, c[2] + math.sin(a) * c[5] * rr
            i, j = int((x - X0) / H), int((y - Y0) / H)
            k = int((c[3] + c[6] * 0.42 - Z0) / H)
            if not (0 <= i < NX and 0 <= j < NY and 0 <= k < NZ) or D[i, j, k] >= 0:
                continue
            while k < NZ - 1 and D[i, j, k] < 0:
                k += 1
            roof = Z0 + k * H
            ln, w = rng.uniform(1.0, 3.2), rng.uniform(0.3, 0.75)
            apex = roof - ln
            i0, i1, j0, j1, k0, k1 = grid_slice(Vector((x - w - 1, y - w - 1, apex - 0.5)), Vector((x + w + 1, y + w + 1, roof + 1.5)))
            gx = X0 + np.arange(i0, i1, dtype=np.float32) * H
            gy = Y0 + np.arange(j0, j1, dtype=np.float32) * H
            gz = Z0 + np.arange(k0, k1, dtype=np.float32) * H
            P = np.stack(np.meshgrid(gx, gy, gz, indexing="ij"), -1).reshape(-1, 3)
            t = np.clip((P[:, 2] - apex) / ln, 0, 1)
            cone = np.hypot(P[:, 0] - x, P[:, 1] - y) - w * t ** 0.8
            sub = D[i0:i1, j0:j1, k0:k1].reshape(-1)
            sub = np.where(P[:, 2] >= apex, np.maximum(sub, -cone), sub)
            D[i0:i1, j0:j1, k0:k1] = sub.reshape(i1 - i0, j1 - j0, k1 - k0)
    return D


def sample(D, P):
    """Trilinear sample of the field at points P (N,3)."""
    g = (P - np.array([X0, Y0, Z0], np.float32)) / H
    i = np.clip(np.floor(g).astype(np.int64), 0, np.array([NX - 2, NY - 2, NZ - 2]))
    f = np.clip(g - i, 0, 1).astype(np.float32)
    x, y, z = i[:, 0], i[:, 1], i[:, 2]
    fx, fy, fz = f[:, 0], f[:, 1], f[:, 2]
    c00 = D[x, y, z] * (1 - fx) + D[x + 1, y, z] * fx
    c10 = D[x, y + 1, z] * (1 - fx) + D[x + 1, y + 1, z] * fx
    c01 = D[x, y, z + 1] * (1 - fx) + D[x + 1, y, z + 1] * fx
    c11 = D[x, y + 1, z + 1] * (1 - fx) + D[x + 1, y + 1, z + 1] * fx
    return (c00 * (1 - fy) + c10 * fy) * (1 - fz) + (c01 * (1 - fy) + c11 * fy) * fz


def gradient(D, P):
    e = H * 0.5
    gx = sample(D, P + [e, 0, 0]) - sample(D, P - [e, 0, 0])
    gy = sample(D, P + [0, e, 0]) - sample(D, P - [0, e, 0])
    gz = sample(D, P + [0, 0, e]) - sample(D, P - [0, 0, e])
    g = np.stack([gx, gy, gz], 1)
    return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-6)


def surface_nets(D):
    inside = D < 0
    s = inside.astype(np.uint8)
    tot = (s[:-1, :-1, :-1] + s[1:, :-1, :-1] + s[:-1, 1:, :-1] + s[1:, 1:, :-1] +
           s[:-1, :-1, 1:] + s[1:, :-1, 1:] + s[:-1, 1:, 1:] + s[1:, 1:, 1:])
    active = (tot > 0) & (tot < 8)
    cells = np.argwhere(active)
    vid = np.full(active.shape, -1, np.int32)
    vid[active] = np.arange(len(cells), dtype=np.int32)
    corner = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0], [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1]])
    vals = np.stack([D[cells[:, 0] + o[0], cells[:, 1] + o[1], cells[:, 2] + o[2]] for o in corner], 1)
    edges = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7)]
    acc = np.zeros((len(cells), 3), np.float32)
    cnt = np.zeros(len(cells), np.float32)
    for a, b in edges:
        va, vb = vals[:, a], vals[:, b]
        m = (va < 0) != (vb < 0)
        t = np.where(m, va / np.where(m, va - vb, 1), 0)
        p = corner[a] + t[:, None] * (corner[b] - corner[a])
        acc += p * m[:, None]
        cnt += m
    local = acc / np.maximum(cnt, 1)[:, None]
    V = np.array([X0, Y0, Z0], np.float32) + (cells + local) * H
    quads = []
    for axis in range(3):
        sl0 = [slice(None)] * 3
        sl1 = [slice(None)] * 3
        sl0[axis] = slice(0, -1)
        sl1[axis] = slice(1, None)
        diff = inside[tuple(sl0)] != inside[tuple(sl1)]
        e = np.argwhere(diff)
        o1, o2 = [(1, 2), (0, 2), (0, 1)][axis]
        ok = (e[:, o1] >= 1) & (e[:, o2] >= 1) & (e[:, o1] < inside.shape[o1] - 1) & (e[:, o2] < inside.shape[o2] - 1)
        e = e[ok]
        start_air = inside[e[:, 0], e[:, 1], e[:, 2]]

        def cellat(d1, d2):
            c = e.copy()
            c[:, o1] -= d1
            c[:, o2] -= d2
            return vid[c[:, 0], c[:, 1], c[:, 2]]
        q = np.stack([cellat(1, 1), cellat(0, 1), cellat(0, 0), cellat(1, 0)], 1)
        good = np.all(q >= 0, axis=1)
        q, start_air = q[good], start_air[good]
        want = np.zeros((len(q), 3), np.float32)               # the face must look into the air
        want[:, axis] = np.where(start_air, -1.0, 1.0)
        n = np.cross(V[q[:, 2]] - V[q[:, 0]], V[q[:, 3]] - V[q[:, 1]])
        flip = np.einsum("ij,ij->i", n, want) < 0
        q[flip] = q[flip][:, ::-1]
        quads.append(q)
    return V, np.concatenate(quads)


# ====================================================================== mesh helpers
MATS = {}
MAT_SPECS = {
    "M_CaveRock": dict(color=(0.36, 0.33, 0.3), tex="CaveRock"), "M_Timber": dict(color=(0.45, 0.32, 0.2), tex="Timber"),
    "M_Rail": dict(color=(0.32, 0.22, 0.16), metal=0.6, smooth=0.35), "M_Cart": dict(color=(0.3, 0.2, 0.13), metal=0.4, smooth=0.25),
    "M_Lantern": dict(color=(1.0, 0.78, 0.45), emit=(3.0, 1.8, 0.7)), "M_LanternIron": dict(color=(0.12, 0.11, 0.1), metal=0.7, smooth=0.3),
    "M_CrystalCyan": dict(color=(0.35, 0.9, 1.0), emit=(0.4, 1.6, 2.2), smooth=0.9), "M_CrystalPurple": dict(color=(0.72, 0.42, 1.0), emit=(1.2, 0.5, 2.2), smooth=0.9),
    "M_Lava": dict(color=(1.0, 0.4, 0.08), emit=(4.0, 1.2, 0.2)), "M_Bone": dict(color=(0.86, 0.82, 0.7), smooth=0.25, emit=(0.16, 0.15, 0.12)),
    "M_Fungus": dict(color=(0.4, 1.0, 0.85), emit=(0.3, 1.6, 1.2)), "M_Day": dict(color=(0.85, 0.92, 1.0), emit=(2.5, 2.8, 3.2)),
    "M_OreRock": dict(color=(0.56, 0.52, 0.47), tex="CaveRock"), "M_Coal": dict(color=(0.03, 0.03, 0.035), smooth=0.9),
    "M_Iron": dict(color=(0.7, 0.36, 0.17), metal=0.15, smooth=0.4, emit=(0.09, 0.035, 0.012)), "M_Gold": dict(color=(1.0, 0.8, 0.3), metal=0.35, smooth=0.75, emit=(0.5, 0.36, 0.06)),
    "M_Ruby": dict(color=(0.85, 0.05, 0.12), emit=(1.0, 0.02, 0.08), smooth=0.95), "M_Diamond": dict(color=(0.9, 0.97, 1.0), emit=(0.7, 0.85, 1.0), smooth=0.98),
    "M_Basalt": dict(color=(0.12, 0.11, 0.11), tex="Basalt"), "M_Black": dict(color=(0.01, 0.01, 0.01)),
}


def build_materials():
    for name, sp in MAT_SPECS.items():
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        c = sp["color"]
        b.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
        b.inputs["Metallic"].default_value = sp.get("metal", 0.0)
        b.inputs["Roughness"].default_value = 1 - sp.get("smooth", 0.1)
        if "emit" in sp:
            e = sp["emit"]
            s = max(e)
            b.inputs["Emission Color"].default_value = (e[0] / s, e[1] / s, e[2] / s, 1)
            b.inputs["Emission Strength"].default_value = s
        MATS[name] = m
    with open(os.path.join(OUT, "Cave_Materials.json"), "w") as f:
        json.dump({"items": [dict(name=k, color=list(v["color"]), tex=v.get("tex", ""), metal=v.get("metal", 0.0),
                                  smooth=v.get("smooth", 0.1), emission=list(v.get("emit", (0, 0, 0)))) for k, v in MAT_SPECS.items()]}, f, indent=1)


class Geo:
    """Faces with a material, UVs and vertex colours, turned into one mesh object at the end."""
    def __init__(self, name):
        self.name, self.V, self.F, self.M, self.UV, self.COL, self.mats = name, [], [], [], [], [], []

    def mi(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def face(self, mat, pts, uvs=None, col=(1, 1, 1, 1)):
        base = len(self.V)
        self.V.extend(pts)
        self.F.append(list(range(base, base + len(pts))))
        self.M.append(self.mi(mat))
        self.UV.append(uvs or [(p.x + p.z, p.y + p.z) for p in pts])
        self.COL.append([col] * len(pts))

    def box(self, mat, M, size, col=(1, 1, 1, 1)):
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        vs = [M @ Vector((sx * hx, sy * hy, sz * hz)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            pts = [vs[i] for i in q]
            n = (pts[1] - pts[0]).cross(pts[3] - pts[0])
            ax = max(range(3), key=lambda i: abs(n[i]))
            uvs = [((p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)) for p in pts]
            self.face(mat, pts, uvs, col)

    def prism(self, mat, base, axis, radius, length, sides=6, tip=0.0, col=(1, 1, 1, 1), radius_top=None):
        axis = axis.normalized()
        side = axis.cross(Vector((0.31, 0.77, 0.55))).normalized()
        side2 = axis.cross(side)
        rt = radius if radius_top is None else radius_top
        ring0 = [base + (side * math.cos(TAU * k / sides) + side2 * math.sin(TAU * k / sides)) * radius for k in range(sides)]
        top = base + axis * length
        ring1 = [top + (side * math.cos(TAU * k / sides) + side2 * math.sin(TAU * k / sides)) * rt for k in range(sides)]
        for k in range(sides):
            k2 = (k + 1) % sides
            self.face(mat, [ring0[k], ring0[k2], ring1[k2], ring1[k]], [(k / sides, 0), ((k + 1) / sides, 0), ((k + 1) / sides, 1), (k / sides, 1)], col)
        if tip > 0:
            apex = top + axis * tip
            for k in range(sides):
                self.face(mat, [ring1[k], ring1[(k + 1) % sides], apex], [(0, 0), (1, 0), (0.5, 1)], col)
        else:
            self.face(mat, ring1, None, col)
        self.face(mat, ring0[::-1], None, col)

    def build(self, smooth_shade=False):
        if not self.F:
            return None
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(v) for v in self.V], [], self.F)
        for m in self.mats:
            me.materials.append(MATS[m])
        me.polygons.foreach_set("material_index", self.M)
        uv = me.uv_layers.new(name="UVMap")
        flat_uv = [c for face in self.UV for uvv in face for c in uvv]
        uv.data.foreach_set("uv", flat_uv)
        ca = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
        ca.data.foreach_set("color", [c for face in self.COL for cc in face for c in cc])
        me.polygons.foreach_set("use_smooth", [smooth_shade] * len(self.F))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob


MARK = {}


def mark(name, p):
    MARK[name] = Vector(p)


# ====================================================================== build
def build_rock(D):
    V, Q = surface_nets(D)
    print("ROCK verts", len(V), "quads", len(Q), flush=True)
    N = -gradient(D, V)                                   # pointing into the air
    ao = np.clip(sample(D, V + N * 1.3) / 1.3, 0, 1) * 0.7 + np.clip(sample(D, V + N * 0.5) / 0.5, 0, 1) * 0.3
    # which area each vertex belongs to (soft): the nearest elements
    w = np.zeros((len(V), 4), np.float32)
    for f, (lo, hi), area, rough, name in ELEMENTS:
        cav, flo = f(V)
        w[:, area] += np.exp(-np.maximum(np.maximum(cav, flo), 0) / 2.0)
    w /= np.maximum(w.sum(1, keepdims=True), 1e-6)
    col = np.stack([w[:, LAVA], w[:, CRYSTALS], w[:, DEEP], ao], 1)
    # chunks of 24 m by face centre
    cen = (V[Q[:, 0]] + V[Q[:, 2]]) * 0.5
    ci = np.floor((cen[:, 0] - X0) / 24).astype(int)
    cj = np.floor((cen[:, 1] - Y0) / 24).astype(int)
    objs = []
    for key in sorted(set(zip(ci.tolist(), cj.tolist()))):
        sel = (ci == key[0]) & (cj == key[1])
        q = Q[sel]
        used, inv = np.unique(q.ravel(), return_inverse=True)
        me = bpy.data.meshes.new("S_Rock_%d_%d" % key)
        me.from_pydata(V[used].tolist(), [], inv.reshape(-1, 4).tolist())
        me.validate()
        me.materials.append(MATS["M_CaveRock"])
        me.polygons.foreach_set("use_smooth", [True] * len(q))
        ca = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
        loop_v = np.zeros(len(me.loops), np.int64)
        me.loops.foreach_get("vertex_index", loop_v)
        ca.data.foreach_set("color", col[used][loop_v].ravel())
        uv = me.uv_layers.new(name="UVMap")
        lv = V[used][loop_v]
        uv.data.foreach_set("uv", np.stack([lv[:, 0] + lv[:, 2] * 0.5, lv[:, 1] + lv[:, 2] * 0.5], 1).ravel() / 3.0)
        try:
            me.normals_split_custom_set_from_vertices([tuple(n) for n in N[used]])
        except Exception as e:
            print("normals", e)
        ob = bpy.data.objects.new(me.name, me)
        bpy.context.scene.collection.objects.link(ob)
        objs.append(ob)
    return V, N, w


def floor_point(x, y, D, z_hint):
    """The floor under (x, y): first rock below z_hint."""
    z = z_hint
    for _ in range(60):
        if sample(D, np.array([[x, y, z]], np.float32))[0] > 0:
            return z
        z -= 0.2
    return z_hint


def mine_props(D):
    props = Geo("S_Props_Mine")
    lights = []
    for t in TUNNELS:
      if not t[4]:
          continue
      path = tunnel_path(t)
      for pa, pb in zip(path[:-1], path[1:]):
        d = pb - pa
        L = d.length
        flat = Vector((d.x, d.y, 0)).normalized()
        side = flat.cross(UP).normalized()
        n = int(L / 3.2)
        for k in range(1, n):
            f = k / n
            p = pa.lerp(pb, f)
            # inside a chamber the frames stop (they only prop the galleries)
            if any((Vector((p.x, p.y, 0)) - Vector((c[1], c[2], 0))).length < max(c[4], c[5]) * 0.85 for c in CHAMBERS):
                continue
            yaw = math.atan2(flat.y, flat.x)
            Mrot = Matrix.Rotation(yaw, 4, 'Z')
            hgt = t[2] * 1.65
            for s in (-1, 1):
                base = p + side * s * (t[2] * 0.82)
                props.box("M_Timber", Matrix.Translation(base + UP * hgt * 0.5) @ Mrot @ Matrix.Rotation(rnd(-0.03, 0.03), 4, 'X'), (0.24, 0.24, hgt))
            props.box("M_Timber", Matrix.Translation(p + UP * (hgt + 0.1)) @ Mrot @ Matrix.Rotation(math.pi / 2, 4, 'Z'), (t[2] * 1.9, 0.26, 0.24))
            if k % 2 == 1:                                        # a lantern hanging off every other frame
                lp = p + UP * (hgt - 0.35) + side * 0.4
                props.box("M_LanternIron", Matrix.Translation(lp + UP * 0.2), (0.03, 0.03, 0.3))
                props.box("M_LanternIron", Matrix.Translation(lp + UP * 0.12) @ Mrot, (0.2, 0.2, 0.04))
                props.box("M_Lantern", Matrix.Translation(lp) @ Mrot, (0.15, 0.15, 0.2))
                props.box("M_LanternIron", Matrix.Translation(lp - UP * 0.12) @ Mrot, (0.2, 0.2, 0.04))
                lights.append([0, lp.x, lp.y, lp.z, 1.0, 0.68, 0.36, 9.0, 2.1])
        # rails with sleepers along the gallery floor
        for s in (-0.42, 0.42):
            for k in range(n * 2):
                p0, p1 = pa.lerp(pb, k / (n * 2)), pa.lerp(pb, (k + 1) / (n * 2))
                mid = (p0 + p1) * 0.5 + side * s + UP * 0.07
                props.box("M_Rail", Matrix.Translation(mid) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, 'Z') @ Matrix.Rotation(-math.atan2(d.z, Vector((d.x, d.y)).length), 4, 'Y'),
                          ((p1 - p0).length + 0.02, 0.06, 0.08))
        for k in range(int(L / 0.7)):
            p = pa.lerp(pb, k / int(L / 0.7)) + UP * 0.03
            props.box("M_Timber", Matrix.Translation(p) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, 'Z'), (0.16, 1.3, 0.06))
    # mine carts: one in each side gallery's chamber, one by the hub, heaped with coal
    for name, off in (("NORTH", (1.5, -2.0)), ("EAST", (-2.0, 1.5)), ("SOUTH", (2.0, 2.0)), ("HUB", (-7, -6))):
        c = CH[name]
        p = Vector((c[1] + off[0], c[2] + off[1], c[3]))
        yaw = rnd(0, TAU)
        Mrot = Matrix.Rotation(yaw, 4, 'Z')
        props.box("M_Cart", Matrix.Translation(p + UP * 0.55) @ Mrot, (1.4, 0.9, 0.08))
        for sx, sy, w_, h_ in ((0.7, 0, 0.08, 0.9), (-0.7, 0, 0.08, 0.9), (0, 0.45, 1.4, 0.08), (0, -0.45, 1.4, 0.08)):
            props.box("M_Cart", Matrix.Translation(p + UP * 0.85) @ Mrot @ Matrix.Translation(Vector((sx, sy, 0))), (w_ if w_ > 0.1 else 0.08, h_ if h_ > 0.1 else 0.08, 0.6))
        for wx in (-0.5, 0.5):
            for wy in (-0.5, 0.5):
                props.prism("M_LanternIron", p + Mrot.to_3x3() @ Vector((wx, wy, 0.22)), Mrot.to_3x3() @ Vector((0, 1, 0)), 0.2, 0.06, 8)
        for _ in range(9):
            q = p + Mrot.to_3x3() @ Vector((rnd(-0.55, 0.55), rnd(-0.32, 0.32), rnd(0.95, 1.2)))
            props.box("M_Coal", Matrix.Translation(q) @ Matrix.Rotation(rnd(0, 3), 4, Vector((rnd(-1, 1), rnd(-1, 1), 1)).normalized()), (rnd(0.15, 0.3),) * 3)
    # the way out: a bright slit of daylight at the end of the arrival tunnel
    a = CH["ARRIVE"]
    day = Geo("X_Day")
    p = Vector((a[1] - a[4] * 0.95, a[2], a[3] + 1.6))
    day.face("M_Day", [p + Vector((0, -1.4, -1.6)), p + Vector((0, 1.4, -1.6)), p + Vector((0, 1.4, 1.6)), p + Vector((0, -1.4, 1.6))])
    lights.append([4, p.x + 1.5, p.y, p.z, 0.8, 0.88, 1.0, 10.0, 1.6])
    mark("EXIT", p + Vector((1.2, 0, -1.0)))
    mark("ARRIVE", Vector((a[1] - 1.0, a[2], a[3] + 0.2)))
    mark("ARRIVE_LOOK", Vector((a[1] + 6, a[2], a[3] + 1.2)))
    # the hub: a ring of hanging lanterns on chains so the whole chamber is warm and readable
    h = CH["HUB"]
    for k in range(7):
        a = TAU * k / 7 + 0.4
        x, y = h[1] + math.cos(a) * h[4] * 0.5, h[2] + math.sin(a) * h[5] * 0.5
        top = h[3] + h[6] * 1.25
        z = h[3] + 3.2
        props.box("M_LanternIron", Matrix.Translation(Vector((x, y, (z + top) / 2 + 0.2))), (0.03, 0.03, top - z))
        props.box("M_LanternIron", Matrix.Translation(Vector((x, y, z + 0.16))), (0.24, 0.24, 0.04))
        props.box("M_Lantern", Matrix.Translation(Vector((x, y, z))), (0.18, 0.18, 0.26))
        props.box("M_LanternIron", Matrix.Translation(Vector((x, y, z - 0.15))), (0.24, 0.24, 0.04))
        lights.append([0, x, y, z - 0.35, 1.0, 0.7, 0.4, 13.0, 2.6])
    # spots for the crusher, the stash chest, the shop board and the pickaxe rack (Unity builds those)
    for name, (x, y), face in (("CRUSHER", (6.5, 6.0), (2.5, 0.5)), ("STASH", (10.0, 0.5), (4.0, -0.5)), ("SHOP", (-5.0, 7.5), (-3.0, 1.0)), ("RACK", (-9.5, 3.0), (-3.5, 0.0))):
        z = floor_point(x, y, D, h[3] + 2.0)
        mark(name, Vector((x, y, z)))
        mark(name + "_F", Vector((face[0], face[1], z)))
    props.build()
    day.build()
    return lights


def crystal_props(Vr, Nr, w, D):
    g = {"M_CrystalCyan": Geo("S_Crystal_Cyan"), "M_CrystalPurple": Geo("S_Crystal_Purple")}
    lights = []
    rng = np.random.default_rng(21)
    idx = np.where(w[:, CRYSTALS] > 0.75)[0]
    rng.shuffle(idx)
    placed = []
    for i in idx[:2500]:
        p, n = Vector(Vr[i].tolist()), Vector(Nr[i].tolist())
        if any((p - q).length < 1.6 for q in placed):
            continue
        placed.append(p)
        mat = "M_CrystalCyan" if rng.random() < 0.6 else "M_CrystalPurple"
        big = rng.random() < 0.22
        for k in range(rng.integers(4, 10)):
            ax = (n + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(-0.3, 0.5)))).normalized()
            r = rng.uniform(0.06, 0.16) * (2.6 if big else 1.0)
            ln = rng.uniform(0.4, 1.3) * (3.0 if big else 1.0)
            g[mat].prism(mat, p - n * 0.15 + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0)), ax, r, ln, 6, tip=r * 1.6)
        if big or len(placed) % 4 == 0:
            q = p + n * 0.8
            c = (0.35, 0.85, 1.0) if mat == "M_CrystalCyan" else (0.7, 0.4, 1.0)
            lights.append([1, q.x, q.y, q.z, c[0], c[1], c[2], 8.0 if big else 5.5, 1.5 if big else 1.0])
        if len(placed) >= 150:
            break
    for geo in g.values():
        geo.build()
    return lights


def lava_props(D):
    lights = []
    lava = Geo("W_Lava")
    floor = CH["LAVA"][3]
    pts = [Vector((x, y, floor - 1.05)) for x, y in LAVA_RIVER]
    for pa, pb in zip(pts[:-1], pts[1:]):
        d = (pb - pa)
        side = Vector((d.x, d.y, 0)).normalized().cross(UP) * 2.9
        n = max(2, int(d.length / 2))
        for k in range(n):
            q0, q1 = pa.lerp(pb, k / n), pa.lerp(pb, (k + 1) / n)
            lava.face("M_Lava", [q0 + side, q1 + side, q1 - side, q0 - side],
                      [(1, k / n * d.length / 4), (1, (k + 1) / n * d.length / 4), (0, (k + 1) / n * d.length / 4), (0, k / n * d.length / 4)])
        for k in range(n):
            q = pa.lerp(pb, (k + 0.5) / n) + UP * 1.6
            lights.append([2, q.x, q.y, q.z, 1.0, 0.42, 0.12, 11.0, 2.8])
    # a rough stone bridge over the river in the middle of the cavern
    props = Geo("S_Props_Lava")
    b = Vector((30, -72, floor))
    d = (pts[3] - pts[1]).normalized()
    across = Vector((d.x, d.y, 0)).cross(UP).normalized()
    for k in range(9):
        t = (k - 4) / 4
        p = b + across * t * 3.6 + UP * (0.25 - 0.45 * t * t)
        props.box("M_Basalt", Matrix.Translation(p) @ Matrix.Rotation(math.atan2(across.y, across.x), 4, 'Z') @ Matrix.Rotation(rnd(-0.06, 0.06), 4, 'X'), (0.95, 2.4, 0.5))
    mark("BRIDGE", b)
    lava.build()
    props.build()
    return lights


def deep_props(Vr, Nr, w, D):
    lights = []
    bones = Geo("S_Props_Deep")
    c = CH["DEEP"]
    # the giant fossil: a curved spine with ribs and a long skull along the cavern's far wall
    wall = Vector((c[1] + 4, c[2] - c[5] * 0.82, c[3] + 4.5))
    for k in range(22):
        t = k / 21
        p = wall + Vector((-15 + 30 * t, 1.6 * math.sin(t * 3.0), 3.2 * math.sin(t * math.pi)))
        bones.box("M_Bone", Matrix.Translation(p), (0.85, 0.9, 0.75))
        bones.box("M_Bone", Matrix.Translation(p + UP * 0.7), (0.22, 0.45, 0.9))
        if 3 < k < 17:
            for s in (-1, 1):
                prev = p
                for j in range(6):
                    a = j / 5
                    q = p + Vector((0, s * 0.6 + s * 3.9 * math.sin(a * 1.6), -0.45 - 3.6 * a * a))
                    bones.prism("M_Bone", prev, (q - prev), 0.16 * (1 - a * 0.5), (q - prev).length, 5)
                    prev = q
    skull = wall + Vector((17, 1.2, 3.0))
    bones.box("M_Bone", Matrix.Translation(skull) @ Matrix.Rotation(0.2, 4, 'Y'), (4.8, 2.4, 2.1))
    bones.box("M_Bone", Matrix.Translation(skull + Vector((2.7, 0, -1.05))) @ Matrix.Rotation(0.35, 4, 'Y'), (3.6, 1.8, 0.5))
    for k in range(9):
        bones.prism("M_Bone", skull + Vector((0.9 + k * 0.5, -0.8, -0.9)), Vector((0.1, 0, -1)), 0.09, 0.55, 5, tip=0.15)
    mark("FOSSIL", wall)
    # glowing fungus clumps on the floor and low walls
    rng = np.random.default_rng(31)
    idx = np.where(w[:, DEEP] > 0.7)[0]
    rng.shuffle(idx)
    placed = []
    for i in idx[:1500]:
        p, n = Vector(Vr[i].tolist()), Vector(Nr[i].tolist())
        if n.z < 0.3 or any((p - q).length < 3.0 for q in placed):
            continue
        placed.append(p)
        for k in range(rng.integers(4, 9)):
            q = p + Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0))
            h = rng.uniform(0.06, 0.2)
            bones.prism("M_Bone", q, UP, 0.015, h, 5)
            bones.prism("M_Fungus", q + UP * h, UP, rng.uniform(0.04, 0.09), 0.03, 7, tip=0.03)
        if len(placed) % 2 == 0:
            lights.append([3, p.x, p.y, p.z + 0.6, 0.35, 1.0, 0.8, 8.5, 2.4])
        if len(placed) >= 30:
            break
    bones.build()
    return lights


def ore_spots(Vr, Nr, w):
    """Places for ore on the walls, within reach of the floor, a few metres apart."""
    rng = np.random.default_rng(41)
    plan = {MINE: (46, [("Coal", 0.6), ("Iron", 0.35), ("Bones", 0.05)]),
            CRYSTALS: (34, [("Crystal", 0.45), ("Gold", 0.4), ("Iron", 0.15)]),
            LAVA: (28, [("Ruby", 0.45), ("Gold", 0.35), ("Crystal", 0.2)]),
            DEEP: (26, [("Diamond", 0.35), ("Fossil", 0.3), ("Bones", 0.25), ("Gold", 0.1)])}
    spots = []
    for area, (count, mix) in plan.items():
        idx = np.where((w[:, area] > 0.8) & (np.abs(Nr[:, 2]) < 0.5))[0]
        rng.shuffle(idx)
        got = []
        for i in idx:
            p = Vector(Vr[i].tolist())
            # within reach above the floor nearby
            floor_z = p.z
            for k in range(1, 12):
                if sample(DF, np.array([[p.x + Nr[i][0] * 0.6, p.y + Nr[i][1] * 0.6, p.z - k * 0.25]], np.float32))[0] > 0:
                    floor_z = p.z - k * 0.25
                    break
            if not (0.35 < p.z - floor_z < 2.2):
                continue
            if any((p - q).length < 2.6 for q in got):
                continue
            # keep the hub's machine corners clear
            if area == MINE and any((p - MARK[m]).length < 3.5 for m in ("CRUSHER", "STASH", "SHOP", "RACK") if m in MARK):
                continue
            got.append(p)
            r = rng.random()
            acc = 0
            kind = mix[0][0]
            for name, frac in mix:
                acc += frac
                if r <= acc:
                    kind = name
                    break
            n = Nr[i]
            spots.append([ORES.index(kind), round(p.x, 3), round(p.y, 3), round(p.z, 3), round(float(n[0]), 3), round(float(n[1]), 3), round(float(n[2]), 3), area])
            if len(got) >= count:
                break
        print("ORE area", area, len(got), flush=True)
    return spots


def ore_prototypes():
    """One rock lump per ore type (about 0.8 m across, flat side against the wall, facing +X), and a stub for a
    mined-out spot."""
    rng = np.random.default_rng(51)

    def lump(g, scale, mat, seed):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        r2 = np.random.default_rng(seed)
        offs = r2.uniform(-1, 1, 3)
        for v in bm.verts:
            p = v.co
            n = 1 + 0.22 * math.sin(p.x * 3.1 + offs[0]) * math.sin(p.y * 2.7 + offs[1]) * math.sin(p.z * 3.3 + offs[2])
            q = Vector((p.x * scale[0] * n, p.y * scale[1] * n, p.z * scale[2] * n))
            if q.x < -0.1 * scale[0]:
                q.x = -0.1 * scale[0] + (q.x + 0.1 * scale[0]) * 0.25         # flat against the wall
            v.co = q
        for f in bm.faces:
            g.face(mat, [v.co.copy() for v in f.verts], None, (0, 0, 0, 1))
        bm.free()

    protos = {}
    for kind in ORES:
        g = Geo("P_Ore_" + kind)
        lump(g, (0.32, 0.45, 0.38), "M_OreRock", 7 + ORES.index(kind))
        out = Vector((1, 0, 0))
        if kind in ("Coal", "Iron", "Gold"):
            mat = {"Coal": "M_Coal", "Iron": "M_Iron", "Gold": "M_Gold"}[kind]
            for k in range({"Coal": 9, "Iron": 11, "Gold": 8}[kind]):
                a = rng.uniform(0, TAU)
                rr = math.sqrt(rng.uniform(0, 1)) * 0.3
                y, z = math.cos(a) * rr, math.sin(a) * rr * 0.85
                # sits on the lump's face (which bulges out to about 0.32 m in the middle)
                x = 0.3 * math.sqrt(max(0.0, 1 - (y / 0.45) ** 2 - (z / 0.38) ** 2)) - 0.02
                s_ = rng.uniform(0.07, 0.13) * (1.25 if kind == "Coal" else 1.0)
                M = Matrix.Translation(Vector((x, y, z))) @ Matrix.Rotation(rng.uniform(-0.6, 0.6), 4, 'Z') @ Matrix.Rotation(rng.uniform(0, 3.1), 4, 'X')
                g.box(mat, M, (s_ * 0.7, s_ * 1.4, s_), (0, 0, 0, 1))
        elif kind in ("Crystal", "Ruby", "Diamond"):
            mat = {"Crystal": "M_CrystalCyan", "Ruby": "M_Ruby", "Diamond": "M_Diamond"}[kind]
            for k in range(6 if kind != "Diamond" else 5):
                ax = (out + Vector(rng.uniform(-0.7, 0.7, 3))).normalized()
                base = Vector((0.15, rng.uniform(-0.25, 0.25), rng.uniform(-0.2, 0.2)))
                r = rng.uniform(0.04, 0.08) * (1.4 if kind == "Crystal" else 1.0)
                g.prism(mat, base, ax, r, rng.uniform(0.15, 0.35) * (1.3 if kind == "Crystal" else 1.0), 6 if kind != "Diamond" else 4, tip=r * 1.8)
        elif kind == "Fossil":                       # a coiled shell pressed into the rock
            prev = None
            for k in range(26):
                a = k * 0.42
                rr = 0.05 + 0.011 * k
                p = Vector((0.27, math.cos(a) * rr, math.sin(a) * rr))
                if prev is not None:
                    g.prism("M_Bone", prev, (p - prev), 0.02 + 0.0022 * k, (p - prev).length, 6)
                prev = p
        else:                                        # bones: a ribcage and a skull half out of the rock
            for k in range(5):
                base = Vector((0.2, -0.2 + k * 0.1, -0.15))
                g.prism("M_Bone", base, Vector((0.35, 0.05, 1)), 0.022, 0.38, 5)
            g.box("M_Bone", Matrix.Translation(Vector((0.26, 0.18, 0.12))), (0.16, 0.2, 0.17))
        protos[kind] = g.build(smooth_shade=False)
    stub = Geo("P_OreStub")
    lump(stub, (0.15, 0.3, 0.22), "M_OreRock", 99)
    stub.build()
    return protos


def gates_and_paths(D):
    gates = []
    for level, (a, b), frac in GATES:
        t = next(t for t in TUNNELS if t[0] == a and t[1] == b)
        p, d = path_at(tunnel_path(t), frac)
        z = floor_point(p.x, p.y, D, p.z + 2.5)
        f = Vector((d.x, d.y, 0)).normalized()
        gates.append([level, round(p.x, 3), round(p.y, 3), round(z, 3), round(f.x, 3), round(f.y, 3), 0.0, round(t[2] * 2.6, 2), round(t[2] * 2.4, 2)])
    # crawler paths: chamber middles and points every 4 m along the tunnels, on the floor
    nodes, edges = [], []
    index = {}
    for c in CHAMBERS:
        index[c[0]] = len(nodes)
        nodes.append([c[1], c[2], round(floor_point(c[1], c[2], D, c[3] + 2) + 0.3, 2), c[7]])
    for t in TUNNELS:
        path = tunnel_path(t)
        total = sum((b - a).length for a, b in zip(path[:-1], path[1:]))
        n = max(2, int(total / 4))
        prev = index[t[0]]
        for k in range(1, n):
            p, _ = path_at(path, k / n)
            nodes.append([round(p.x, 2), round(p.y, 2), round(floor_point(p.x, p.y, D, p.z + 2) + 0.3, 2), t[3]])
            edges.append([prev, len(nodes) - 1])
            prev = len(nodes) - 1
        edges.append([prev, index[t[1]]])
    return gates, {"nodes": nodes, "edges": edges}


def markers_misc():
    mark("CAL_O", (0, 0, 0))
    mark("CAL_X", (1, 0, 0))
    mark("CAL_Y", (0, 1, 0))
    mark("CAL_Z", (0, 0, 1))
    for name, (eye, tgt) in {"CAM_HUB": ((-9, -7, 1.4), (6, 5, 1.2)), "CAM_MINE": ((-30, 0, 2.6), (0, 0, 2.0)),
                             "CAM_CRYSTAL": ((50, 40, -1.5), (68, 52, -0.5)), "CAM_LAVA": ((22, -64, -10.2), (40, -80, -12.5)),
                             "CAM_DEEP": ((70, -86, -19), (92, -110, -16))}.items():
        mark(name, eye)
        mark(name + "_T", tgt)


def flush_markers():
    for k, p in MARK.items():
        e = bpy.data.objects.new(k, None)
        e.location = p
        bpy.context.scene.collection.objects.link(e)


def preview(path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'MATERIAL'
    sc.render.resolution_x, sc.render.resolution_y = 640, 400
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 14
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    tiles = []
    for c in ("CAM_HUB", "CAM_MINE", "CAM_CRYSTAL", "CAM_LAVA", "CAM_DEEP"):
        eye, tgt = MARK[c], MARK[c + "_T"]
        cam.location = eye
        cam.rotation_euler = (tgt - eye).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(os.path.dirname(path), "cave_view_%s.png" % c)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(p)
        tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(400, 640, 4))
    while len(tiles) % 3:
        tiles.append(np.zeros((400, 640, 4), np.float32))
    rows = [np.hstack(tiles[i:i + 3]) for i in range(0, len(tiles), 3)]
    out = np.vstack(rows[::-1])
    img = bpy.data.images.new("cave_preview", out.shape[1], out.shape[0])
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


# ====================================================================== main
save_textures()
build_materials()
markers_misc()
DF = build_field()
print("FIELD", DF.shape, "air cells", int((DF < 0).sum()), flush=True)
VR, NR, WR = build_rock(DF)
LIGHTS = mine_props(DF)
LIGHTS += crystal_props(VR, NR, WR, DF)
LIGHTS += lava_props(DF)
LIGHTS += deep_props(VR, NR, WR, DF)
ORE = ore_spots(VR, NR, WR)
ore_prototypes()
GATE_LIST, PATHS = gates_and_paths(DF)
flush_markers()
with open(os.path.join(OUT, "Cave_Layout.json"), "w") as f:
    json.dump({"ores": ORE, "oreTypes": ORES, "lights": LIGHTS, "gates": GATE_LIST, "paths": PATHS}, f, separators=(",", ":"))
for ob in bpy.data.objects:
    ob.select_set(ob.type in ('MESH', 'EMPTY'))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Cave.fbx"), use_selection=True, object_types={'MESH', 'EMPTY'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, add_leaf_bones=False, path_mode='STRIP',
                         colors_type='LINEAR')
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
print("CAVE objects", len(bpy.data.objects), "tris", tris, "ores", len(ORE), "lights", len(LIGHTS), "gates", len(GATE_LIST),
      "path nodes", len(PATHS["nodes"]), flush=True)
if PREVIEW:
    preview(PREVIEW)
print("CAVE DONE", flush=True)
