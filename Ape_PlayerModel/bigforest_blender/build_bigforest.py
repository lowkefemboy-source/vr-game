"""Big Forest map for the gorilla VR game (Blender 5.2, headless):
    blender -b -P build_bigforest.py -- <Unity Assets/Gorilla/BigForest dir> [preview.png]
Writes Textures/T_*.png, BigForest.fbx (ground chunks S_Ground_*, set pieces S_*, tree/rock/log prototypes
P_<name>_L0/_L1/_COL, undergrowth chunks K_*, water, light shafts, markers), BigForest_Materials.json and
BigForest_Instances.json (where every tree, log and rock stands), read by Unity's BigForestSetup.
Blender is Z-up, metres; the map spans -140..140 on X (east) and Y (north). Foggy dusk, old-growth forest
after the reference photos: firs fading into fog, giant red-barked trees on root flares, dead snags, mossy
logs, boulders and roots, ferns, mushrooms, a creek with a plank bridge, and a few places to find."""
import bpy, bmesh, math, os, sys, json, random
import numpy as np
from mathutils import Vector, Matrix, noise as mn

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "school_blender"))
import forest_tex as FT
from school_tex import normal_from_height, noise as tnoise

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
PREVIEW = argv[1] if len(argv) > 1 else None
TEXDIR = os.path.join(OUT, "Textures")
os.makedirs(TEXDIR, exist_ok=True)
R = random.Random(4242)
bpy.ops.wm.read_factory_settings(use_empty=True)
HALF = 140.0
UP = Vector((0, 0, 1))
NORTH = Vector((0, 1, 0))
TAU = 2 * math.pi


def rnd(a, b):
    return R.uniform(a, b)


# ====================================================================== materials
def S(tex=None, color=(1, 1, 1), smooth=0.1, metal=0.0, mode="opaque", emit=None, collide=True, static=True,
      shader="standard", tile=(1.0, 1.0), layers=None, tiles=None):
    c = list(color) + ([1.0] if len(color) == 3 else [])
    return dict(tex=tex or "", color=c, smooth=smooth, metal=metal, mode=mode, emission=list(emit) if emit else [0.0, 0.0, 0.0],
                collide=collide, isStatic=static, shader=shader, tile=list(tile), layers=layers or [], tiles=list(tiles or []))


MATS = {
    "M_Ground": S("Ground", shader="ground", layers=["Ground", "MossGround", "Rock", "Path"], tiles=[4.0, 3.0, 5.0, 3.0]),
    "M_BarkRed": S("BarkRed", smooth=0.04, tile=(1.6, 3.2)), "M_BarkFir": S("BarkFir", smooth=0.05, tile=(1.2, 1.2)),
    "M_BarkGray": S("BarkGray", smooth=0.12, tile=(1.5, 1.5)), "M_Moss": S("Moss", smooth=0.02, tile=(1.0, 1.0)),
    "M_DeadWood": S("DeadWood", smooth=0.08, tile=(1.5, 1.5)), "M_Rock": S("Rock", smooth=0.14, tile=(2.5, 2.5)),
    "M_Planks": S("Planks", smooth=0.05, tile=(2.0, 2.0)), "M_Dirt": S("Path", smooth=0.02, tile=(2.0, 2.0)),
    "M_Needles": S("Needles", shader="foliage", mode="cutout"), "M_Leaves": S("Leaves", shader="foliage", mode="cutout"),
    "M_Fern": S("Fern", shader="foliage", mode="cutout"), "M_Grass": S("Grass", shader="foliage", mode="cutout"),
    "M_MushCap": S(None, (0.8, 0.38, 0.09), smooth=0.5), "M_MushStem": S(None, (0.82, 0.75, 0.6), smooth=0.2),
    "M_MushGlow": S(None, (0.5, 0.8, 0.72), smooth=0.4, emit=(0.18, 0.75, 0.6)),
    "M_Water": S(None, (0.02, 0.035, 0.035, 0.82), smooth=0.95, mode="transparent", collide=False, static=False),
    "M_Tent": S("Tent", smooth=0.05, tile=(2.0, 2.0)), "M_Char": S("Char", smooth=0.02, tile=(1.5, 1.5)),
    "M_Metal": S(None, (0.3, 0.19, 0.12), smooth=0.3, metal=0.5),
    "M_Shaft": S("Shaft", (1.0, 0.74, 0.46, 0.085), shader="shaft", collide=False, static=False),
    "M_Blood": S("Blood", smooth=0.6, mode="cutout", collide=False), "M_Black": S(None, (0.01, 0.01, 0.01), collide=False),
    "M_Paint": S(None, (0.82, 0.78, 0.66), smooth=0.1, collide=False), "M_Rope": S(None, (0.45, 0.37, 0.24), smooth=0.05, collide=False),
    "M_Lamp": S(None, (1.0, 0.75, 0.4), smooth=0.5, emit=(2.5, 1.5, 0.6), collide=False),
}
TILE = {k: v["tile"] for k, v in MATS.items()}


def save_textures():
    imgs = {}
    for name, (fn, strength) in FT.TEXTURES.items():
        rgb, alpha, height = fn()
        h, w = rgb.shape[:2]

        def write(fname, arr, color):
            img = bpy.data.images.new(fname, w, h, alpha=True)
            img.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
            img.pixels.foreach_set(arr.astype(np.float32).ravel())
            img.filepath_raw = os.path.join(TEXDIR, fname + ".png")
            img.file_format = 'PNG'
            img.save()
            return img
        a = alpha if alpha is not None else np.ones((h, w))
        img = write("T_" + name, np.dstack([np.clip(rgb, 0, 1), a]), True)
        nimg = None
        if height is not None and strength > 0:
            nimg = write("T_" + name + "_N", np.dstack([normal_from_height(height, strength), np.ones((h, w))]), False)
        imgs[name] = (img, nimg)
    return imgs


def build_materials(imgs):
    out = {}
    for name, sp in MATS.items():
        m = bpy.data.materials.new(name)
        try:
            m.use_nodes = True
        except Exception:
            pass
        nt = m.node_tree
        bsdf = nt.nodes.get("Principled BSDF")
        col = sp["color"]
        bsdf.inputs["Base Color"].default_value = (col[0], col[1], col[2], 1)
        bsdf.inputs["Roughness"].default_value = 1 - sp["smooth"]
        bsdf.inputs["Metallic"].default_value = sp["metal"]

        def tex_node(tex, tile):
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = imgs[tex][0]
            mp = nt.nodes.new("ShaderNodeMapping")
            mp.inputs["Scale"].default_value = (1.0 / tile[0], 1.0 / tile[1], 1)
            uv = nt.nodes.new("ShaderNodeUVMap")
            nt.links.new(uv.outputs["UV"], mp.inputs["Vector"])
            nt.links.new(mp.outputs["Vector"], t.inputs["Vector"])
            return t
        if sp["shader"] == "ground":
            ca = nt.nodes.new("ShaderNodeVertexColor")
            ca.layer_name = "Col"
            sep = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(ca.outputs["Color"], sep.inputs["Color"])
            cur = tex_node(sp["layers"][0], (sp["tiles"][0],) * 2).outputs["Color"]
            for k, chan in ((1, "Red"), (2, "Green"), (3, "Blue")):
                mix = nt.nodes.new("ShaderNodeMix")
                mix.data_type = 'RGBA'
                nt.links.new(sep.outputs[chan], mix.inputs["Factor"])
                nt.links.new(cur, mix.inputs["A"])
                nt.links.new(tex_node(sp["layers"][k], (sp["tiles"][k],) * 2).outputs["Color"], mix.inputs["B"])
                cur = mix.outputs["Result"]
            nt.links.new(cur, bsdf.inputs["Base Color"])
        elif sp["tex"] and sp["shader"] != "shaft":
            t = tex_node(sp["tex"], sp["tile"])
            nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
            if sp["mode"] == "cutout":
                nt.links.new(t.outputs["Alpha"], bsdf.inputs["Alpha"])
        if sp["mode"] == "transparent":
            bsdf.inputs["Alpha"].default_value = col[3]
        e = sp["emission"]
        if max(e) > 0:
            s = max(e)
            bsdf.inputs["Emission Color"].default_value = (e[0] / s, e[1] / s, e[2] / s, 1)
            bsdf.inputs["Emission Strength"].default_value = s * 2
        out[name] = m
    with open(os.path.join(OUT, "BigForest_Materials.json"), "w") as f:
        json.dump({"items": [dict(name=k, **v) for k, v in MATS.items()]}, f, indent=1)
    return out


# ====================================================================== geometry
class Geo:
    """One exported object: faces with per-face materials, metre UVs, optional vertex colours."""
    def __init__(self, name, colors=False):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.col = self.bm.loops.layers.color.new("Col") if colors else None
        self.mats = []
        self.vnormals = None

    def mi(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def face(self, mat, pts, uvs, cols=None, smooth=True, want=None):
        if want is not None:
            n = (Vector(pts[1]) - Vector(pts[0])).cross(Vector(pts[2]) - Vector(pts[0]))
            if n.dot(Vector(want)) < 0:
                pts, uvs = list(pts)[::-1], list(uvs)[::-1]
                cols = list(cols)[::-1] if cols else cols
        f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
        f.material_index = self.mi(mat)
        f.smooth = smooth
        for i, lp in enumerate(f.loops):
            lp[self.uv].uv = uvs[i]
            if self.col is not None:
                lp[self.col] = cols[i] if cols else (1, 1, 1, 1)
        return f

    def sheet(self, P, U, matf, closed=False, cols=None, flip=False):
        """Grid of shared vertices P[r][c] -> quads; matf(r, c, center, normal) picks each quad's material."""
        rows, ncol = len(P), len(P[0])
        V = [[self.bm.verts.new(P[r][c]) for c in range(ncol)] for r in range(rows)]
        cmax = ncol if closed else ncol - 1
        for r in range(rows - 1):
            for c in range(cmax):
                c2 = (c + 1) % ncol
                q = [V[r][c], V[r][c2], V[r + 1][c2], V[r + 1][c]]
                uq = [U[r][c], U[r][c2] if c2 > c else (U[r][c][0] + (U[r][1][0] - U[r][0][0]) * (c + 1 - c), U[r][c][1]),
                      U[r + 1][c2] if c2 > c else (U[r + 1][c][0] + (U[r + 1][1][0] - U[r + 1][0][0]), U[r + 1][c][1]), U[r + 1][c]]
                if flip:
                    q, uq = q[::-1], uq[::-1]
                try:
                    f = self.bm.faces.new(q)
                except ValueError:
                    continue
                center = sum((v.co for v in q), Vector()) / 4
                nrm = (q[1].co - q[0].co).cross(q[3].co - q[0].co)
                nrm = nrm.normalized() if nrm.length > 1e-9 else UP
                f.material_index = self.mi(matf(r, c, center, nrm) if callable(matf) else matf)
                f.smooth = True
                for i, lp in enumerate(f.loops):
                    lp[self.uv].uv = uq[i]
                    if self.col is not None:
                        lp[self.col] = cols[r + (1 if i >= 2 else 0)][c if i in (0, 3) else c2] if cols else (1, 1, 1, 1)
        return V


GEOS = {}


def geo(name, colors=False):
    if name not in GEOS:
        GEOS[name] = Geo(name, colors)
    return GEOS[name]


def frame(d):
    d = Vector(d).normalized()
    x = d.cross(UP) if abs(d.z) < 0.95 else d.cross(Vector((1, 0, 0)))
    x.normalize()
    return x, d.cross(x).normalized()


def tube(g, path, radii, mat, seg=8, cap_mat=None, uv_scale=1.0, matf=None, wobble=0.0, seed=0):
    """Smooth tube along a polyline (bark-textured limb/root/trunk). UVs in metres (around, along)."""
    P, U = [], []
    along = 0.0
    for i, p in enumerate(path):
        p = Vector(p)
        if i > 0:
            along += (p - Vector(path[i - 1])).length
        d = (Vector(path[min(i + 1, len(path) - 1)]) - Vector(path[max(i - 1, 0)]))
        x, y = frame(d if d.length > 1e-6 else UP)
        r = radii[i]
        ring, uring = [], []
        for k in range(seg + 1):
            a = TAU * k / seg
            w = 1 + wobble * mn.noise(Vector((math.cos(a) * 2, math.sin(a) * 2, along * 0.7 + seed)))
            ring.append(p + (x * math.cos(a) + y * math.sin(a)) * r * w)
            uring.append((a * r / uv_scale, along / uv_scale))
        P.append(ring)
        U.append(uring)
    g.sheet(P, U, matf or mat)
    if cap_mat:
        for end, sgn in ((0, -1), (len(path) - 1, 1)):
            c = Vector(path[end])
            ring = P[end][:seg]
            pts = [c] + ring
            for k in range(seg):
                tri = [c, ring[k], ring[(k + 1) % seg]] if sgn > 0 else [c, ring[(k + 1) % seg], ring[k]]
                g.face(cap_mat, tri, [((q - c).x * 0.6 + 0.5, (q - c).y * 0.6 + 0.5) for q in tri], smooth=False)


def card(g, mat, center, u_axis, v_axis, w, h, cols=None, uv=((0, 0), (1, 0), (1, 1), (0, 1)), bend=0.0):
    """A foliage card centred on 'center' (u along length w, v across h). bend droops the far end."""
    c, u, v = Vector(center), Vector(u_axis).normalized(), Vector(v_axis).normalized()
    p0 = c - u * w * 0.5 - v * h * 0.5
    pts = [p0, p0 + u * w, p0 + u * w + v * h, p0 + v * h]
    if bend:
        pts[1] = pts[1] - UP * bend
        pts[2] = pts[2] - UP * bend
    g.face(mat, pts, list(uv), cols, smooth=False)


# ====================================================================== terrain
N = 141
XS = np.linspace(-HALF, HALF, N)
GX, GY = np.meshgrid(XS, XS)          # [j (y), i (x)]
N1, N2, N3, NM = (tnoise(512, 512, c, s, 4) for c, s in ((7, 901), (26, 902), (80, 903), (14, 904)))


def nsample(grid, x, y):
    u = (np.asarray(x) + HALF) / (2 * HALF) * 511.0
    v = (np.asarray(y) + HALF) / (2 * HALF) * 511.0
    i0, j0 = np.floor(u).astype(int) % 512, np.floor(v).astype(int) % 512
    fu, fv = u - np.floor(u), v - np.floor(v)
    i1, j1 = (i0 + 1) % 512, (j0 + 1) % 512
    return (grid[j0, i0] * (1 - fu) * (1 - fv) + grid[j0, i1] * fu * (1 - fv) + grid[j1, i0] * (1 - fu) * fv + grid[j1, i1] * fu * fv)


def seg_dist(X, Y, pts):
    best = np.full(np.shape(X), 1e9)
    for (ax, ay), (bx, by) in zip(pts[:-1], pts[1:]):
        dx, dy = bx - ax, by - ay
        t = np.clip(((X - ax) * dx + (Y - ay) * dy) / (dx * dx + dy * dy), 0, 1)
        best = np.minimum(best, np.hypot(X - (ax + t * dx), Y - (ay + t * dy)))
    return best


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


CREEK = [(-145, -58), (-112, -50), (-82, -37), (-52, -30), (-22, -38), (0, -35), (22, -27), (50, -15), (80, -7), (110, 7), (145, 20)]
PATHS = [[(0, 0), (12, -14), (24, -30), (38, -42)],
         [(0, 0), (-5, -18), (0, -30), (0, -40), (-18, -50), (-46, -61), (-70, -67)],
         [(0, 0), (-16, 16), (-38, 38), (-56, 54)],
         [(0, 0), (18, 16), (36, 34), (46, 44)]]
POIS = {"spawn": ((0, 0), 16), "camp": ((38, -42), 10), "cabin": ((-72, -68), 11), "tower": ((-58, 56), 7)}
GIANTS = [(40, 40, 0), (52, 30, 1), (33, 54, 2), (58, 52, 0), (-30, -8, 1), (72, -52, 2), (-92, 18, 0), (96, 72, 1), (-20, 70, 0)]
GLADES = [(-26, 30, 11), (28, 6, 9), (-62, -22, 12), (64, 18, 11), (14, -62, 11), (-42, 88, 12), (92, -36, 12), (-100, 60, 12), (100, 104, 10)]


def in_glade(x, y, pad=0.0):
    return any(math.hypot(x - gx, y - gy) < gr + pad for gx, gy, gr in GLADES)


def heights():
    h = 10 * (nsample(N1, GX, GY) - 0.5) + 3.2 * (nsample(N2, GX, GY) - 0.5) + 0.7 * (nsample(N3, GX, GY) - 0.5)
    h += 17 * np.exp(-((GX - 82) ** 2 + (GY - 82) ** 2) / 45 ** 2) * (0.75 + 0.5 * nsample(N2, GX, GY))
    h += 7 * np.exp(-((GX + 92) ** 2 + (GY + 28) ** 2) / 34 ** 2)
    h += 15 * smoothstep(104, 140, np.maximum(np.abs(GX), np.abs(GY)))
    # creek: a channel cut into a heavily smoothed version of the land, so the water level only drifts gently
    k = 15
    pad = np.pad(h, k, mode="edge")
    cs = np.cumsum(np.cumsum(pad, 0), 1)
    cs = np.pad(cs, ((1, 0), (1, 0)))
    w = 2 * k + 1
    hs = (cs[w:, w:] - cs[:-w, w:] - cs[w:, :-w] + cs[:-w, :-w]) / (w * w)
    d = seg_dist(GX, GY, CREEK)
    h = h + (hs - 2.6 - h) * np.exp(-(d / 5.0) ** 2)
    for (cx, cy), r in POIS.values():
        dd = np.hypot(GX - cx, GY - cy)
        target = float(h[np.unravel_index(np.argmin(dd), dd.shape)])
        h = h + (target - h) * smoothstep(r, r * 0.55, dd)
    off = h[N // 2, N // 2]
    return h - off, hs - off, d


H, HS, CREEK_D = heights()
PATH_D = np.min([seg_dist(GX, GY, p) for p in PATHS], axis=0)


def hgt(x, y):
    u = (x + HALF) / (2 * HALF) * (N - 1)
    v = (y + HALF) / (2 * HALF) * (N - 1)
    i0, j0 = int(np.clip(math.floor(u), 0, N - 2)), int(np.clip(math.floor(v), 0, N - 2))
    fu, fv = u - i0, v - j0
    return float(H[j0, i0] * (1 - fu) * (1 - fv) + H[j0, i0 + 1] * fu * (1 - fv) + H[j0 + 1, i0] * (1 - fu) * fv + H[j0 + 1, i0 + 1] * fu * fv)


def hs_at(x, y):
    u = int(np.clip(round((x + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    v = int(np.clip(round((y + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    return float(HS[v, u])


GYd, GXd = np.gradient(H, XS[1] - XS[0])
SLOPE = np.hypot(GXd, GYd)
NRM = np.dstack([-GXd, -GYd, np.ones_like(H)])
NRM /= np.linalg.norm(NRM, axis=2, keepdims=True)


def slope_at(x, y):
    u = int(np.clip(round((x + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    v = int(np.clip(round((y + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    return float(SLOPE[v, u])


def grid_at(G, x, y):
    u = int(np.clip(round((x + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    v = int(np.clip(round((y + HALF) / (2 * HALF) * (N - 1)), 0, N - 1))
    return float(G[v, u])


def path_d(x, y):
    return grid_at(PATH_D, x, y)


def creek_d(x, y):
    return grid_at(CREEK_D, x, y)


def build_ground():
    pd = PATH_D
    rockw = smoothstep(0.55, 0.95, SLOPE) + 0.6 * smoothstep(0.62, 0.8, nsample(NM, GX * 1.7, GY * 1.7)) * np.exp(-((GX - 82) ** 2 + (GY - 82) ** 2) / 40 ** 2)
    mossw = smoothstep(0.3, 0.6, nsample(NM, GX, GY)) * 0.95 + 0.75 * np.exp(-(CREEK_D / 8) ** 2)
    for gx, gy, gr in GLADES:                                       # glades: soft green floors
        mossw = mossw + 0.6 * smoothstep(gr * 1.1, gr * 0.5, np.hypot(GX - gx, GY - gy))
    sd = np.hypot(GX, GY)                                           # the spawn clearing: a mossy ring round a trodden middle
    mossw = mossw + 0.7 * smoothstep(5.0, 9.0, sd) * smoothstep(18.0, 12.0, sd)
    pathw = smoothstep(2.4, 0.9, pd + 0.6 * (nsample(N3, GX, GY) - 0.5))
    rockw, mossw = np.clip(rockw, 0, 1), np.clip(mossw * (1 - rockw) * (1 - pathw), 0, 1)
    CH = 20
    for cj in range((N - 1) // CH):
        for ci in range((N - 1) // CH):
            g = geo("S_Ground_%d_%d" % (ci, cj), colors=True)
            js, is_ = range(cj * CH, cj * CH + CH + 1), range(ci * CH, ci * CH + CH + 1)
            P = [[Vector((XS[i], XS[j], H[j, i])) for i in is_] for j in js]
            U = [[(XS[i], XS[j]) for i in is_] for j in js]
            C = [[(float(mossw[j, i]), float(rockw[j, i]), float(pathw[j, i]), 1.0) for i in is_] for j in js]
            g.sheet(P, U, "M_Ground", cols=C)
            g.vnormals = [tuple(NRM[j, i]) for j in js for i in is_]
    # the creek: a dark water ribbon a little under the banks
    g = geo("W_Creek")
    pts = []
    for (ax, ay), (bx, by) in zip(CREEK[:-1], CREEK[1:]):
        n = max(2, int(math.hypot(bx - ax, by - ay) / 2.5))
        for k in range(n):
            pts.append((ax + (bx - ax) * k / n, ay + (by - ay) * k / n))
    pts.append(CREEK[-1])
    P, U = [], []
    for k, (x, y) in enumerate(pts):
        a, b = pts[max(k - 1, 0)], pts[min(k + 1, len(pts) - 1)]
        d = Vector((b[0] - a[0], b[1] - a[1], 0)).normalized()
        side = d.cross(UP)
        z = hs_at(x, y) - 2.0
        P.append([Vector((x, y, z)) + side * 4.6, Vector((x, y, z)) - side * 4.6])
        U.append([(k * 2.5 / 6, 0.0), (k * 2.5 / 6, 1.5)])
    g.sheet(P, U, "M_Water", flip=True)
    # invisible walls a little inside the rim hills
    w = geo("COL_Bounds")
    for sx, sy, lx, ly in ((137, 0, 1, 300), (-137, 0, 1, 300), (0, 137, 300, 1), (0, -137, 300, 1)):
        box(w, "M_Black", (sx, sy, 20), (lx, ly, 70))


def box(g, mat, c, size, M=None):
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    M = M if M is not None else Matrix.Translation(Vector(c))
    vs = [M @ Vector((sx * hx, sy * hy, sz * hz)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        pts = [vs[i] for i in q]
        n = (pts[1] - pts[0]).cross(pts[3] - pts[0])
        ax = max(range(3), key=lambda i: abs(n[i]))
        uvs = [((p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)) for p in pts]
        g.face(mat, pts, uvs, smooth=False)


# ====================================================================== tree prototypes
def furrowed_trunk(g, height, r0, r1, seg, ring_h, mat, flare=0.35, flare_h=1.5, lobes=0, lobe_amp=0.0, furrows=0,
                   furrow_amp=0.0, moss_h=1.5, seed=0, top_jag=0.0, hollow=None, lean=(0, 0), mfun=None):
    rings = max(3, int(height / ring_h) + 1)
    P, U = [], []
    for r_i in range(rings):
        t = r_i / (rings - 1)
        z = t * height
        if top_jag and r_i == rings - 1:
            z -= 0.0
        base = r0 + (r1 - r0) * (t ** 0.75)
        fl = 1 + flare * math.exp(-z / flare_h)
        ring, uring = [], []
        circ = TAU * base * fl
        for k in range(seg + 1):
            a = TAU * k / seg
            rr = base * fl
            if lobes:
                rr *= 1 + lobe_amp * math.exp(-z / (flare_h * 0.8)) * max(0.0, math.cos(a * lobes + seed)) ** 2
            if furrows:
                rr *= 1 + furrow_amp * (abs(math.sin(a * furrows * 0.5 + 0.6 * mn.noise(Vector((z * 0.2, seed, 0))))) ** 0.6 - 0.6)
            rr *= 1 + 0.05 * mn.noise(Vector((math.cos(a) * 1.5, math.sin(a) * 1.5, z * 0.3 + seed)))
            zz = z
            if top_jag and r_i == rings - 1:
                zz -= top_jag * (0.5 + 0.5 * mn.noise(Vector((a * 2, seed, 1.0))))
            off = Vector((lean[0] * z * z / height, lean[1] * z * z / height, 0))
            ring.append(Vector((math.cos(a) * rr, math.sin(a) * rr, zz)) + off)
            uring.append((a / TAU * circ, z))
        P.append(ring)
        U.append(uring)

    def matf(r, c, center, nrm):
        if hollow and center.z < hollow[1] + 0.3:
            pass
        mh = moss_h * (0.45 + 0.75 * max(0.0, nrm.dot(NORTH))) * (0.7 + 0.6 * (0.5 + 0.5 * mn.noise(center * 0.8 + Vector((seed, 0, 0)))))
        return "M_Moss" if center.z < mh else mat
    if hollow:          # a fire-scarred opening at the base you can climb into
        ang, top = hollow
        for r_i in range(len(P)):
            if P[r_i][0].z < top:
                pass
        hole_rings = [r_i for r_i in range(len(P)) if P[r_i][0].z <= top + 1e-3]
        V = g.sheet(P, U, matf)
        # remove the outer faces facing the opening
        kill = []
        for f in g.bm.faces:
            if f.material_index < 0:
                continue
        a0, a1 = ang - 0.55, ang + 0.55
        for f in list(g.bm.faces):
            c = f.calc_center_median()
            if c.z < top and math.hypot(c.x, c.y) > r0 * 0.8:
                a = math.atan2(c.y, c.x)
                if abs((a - ang + math.pi) % TAU - math.pi) < 0.55:
                    kill.append(f)
        bmesh.ops.delete(g.bm, geom=kill, context='FACES_ONLY')
        # inner charred shell and roof
        inner = r0 * 0.62
        Pi, Ui = [], []
        for zz in (0.0, top * 0.5, top + 0.4):
            ring, uring = [], []
            for k in range(seg + 1):
                a = TAU * k / seg
                ring.append(Vector((math.cos(a) * inner, math.sin(a) * inner, zz)))
                uring.append((a * inner, zz))
            Pi.append(ring)
            Ui.append(uring)
        g.sheet(Pi, Ui, "M_Char", flip=True)
        for k in range(seg):
            a, b = TAU * k / seg, TAU * (k + 1) / seg
            g.face("M_Char", [Vector((0, 0, top + 0.4)), Vector((math.cos(b) * inner, math.sin(b) * inner, top + 0.4)),
                              Vector((math.cos(a) * inner, math.sin(a) * inner, top + 0.4))], [(0, 0), (1, 0), (0, 1)], smooth=False, want=-UP)
        # jambs: walls joining the outer bark to the inner shell at both sides of the opening, and the lintel
        for side in (a0, a1):
            pts = [Vector((math.cos(side) * inner, math.sin(side) * inner, 0)), Vector((math.cos(side) * r0 * (1 + flare), math.sin(side) * r0 * (1 + flare), 0)),
                   Vector((math.cos(side) * r0 * 1.1, math.sin(side) * r0 * 1.1, top)), Vector((math.cos(side) * inner, math.sin(side) * inner, top))]
            if side == a1:
                pts = pts[::-1]
            g.face("M_Char", pts, [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)
        return V
    return g.sheet(P, U, mfun or matf)


def fir_crown(g, height, crown_base, max_len, tiers_step, seed, lod, mat="M_Needles", limb_mat="M_BarkFir", thick=1.0):
    rng = random.Random(seed)
    z = crown_base
    tier = 0
    climb = []
    while z < height * 0.97:
        t = (z - crown_base) / max(height - crown_base, 1e-3)
        L = max_len * (1 - t) ** 0.85 + 0.45
        n = rng.randint(5, 7) if lod == 0 else rng.randint(4, 5)
        off = rng.uniform(0, TAU)
        for b in range(n):
            a = off + TAU * b / n + rng.uniform(-0.25, 0.25)
            d = Vector((math.cos(a), math.sin(a), 0))
            rise = 0.25 - 0.55 * (1 - t)            # upper branches angle up, lower ones droop
            pts = []
            steps = 3
            for s in range(steps + 1):
                f = s / steps
                pts.append(Vector((0, 0, z)) + d * (L * f) + UP * (L * (rise * f - 0.35 * f * f * (1 - t))))
            if lod == 0:
                tube(g, pts, [0.06 * thick * (1 - t * 0.5), 0.035 * thick, 0.02 * thick, 0.008], limb_mat, seg=4)
                if tier < 3:
                    climb.append((pts[0], pts[2], 0.06 * thick))
            # sprays: two crossed cards per stretch of branch, drooping, darker inside
            k_cards = max(1, int(L / (1.15 if lod == 0 else 1.6)))
            for s in range(k_cards):
                f0 = (s + 0.5) / k_cards
                p = pts[0].lerp(pts[-1], f0) + UP * (-0.35 * f0 * f0 * (1 - t) * L * 0.2)
                along = (pts[-1] - pts[0]).normalized()
                side = along.cross(UP).normalized()
                size = (L / k_cards) * (1.7 if lod == 0 else 1.5) + 0.4
                wind = min(1.0, 0.25 + f0) * (0.4 + 0.6 * t + 0.2)
                ao = 0.55 + 0.45 * f0
                tint = rng.uniform(0, 1)
                cols = [(wind * 0.4, tint, ao * 0.85, 1), (wind, tint, ao, 1), (wind, tint, ao, 1), (wind * 0.4, tint, ao * 0.85, 1)]
                for tilt in ((-0.45, 0.45) if lod == 0 else (0.0,)):
                    v = (side * math.cos(tilt) + UP * math.sin(tilt)).normalized()
                    card(g, mat, p, along, v, size, size * 0.62, cols, bend=size * 0.12)
        z += tiers_step * rng.uniform(0.8, 1.2) * (1.0 if lod == 0 else 1.6)
        tier += 1
    # leader at the very top
    top = Vector((0, 0, height))
    for a in (0, math.pi / 2):
        d = Vector((math.cos(a), math.sin(a), 0))
        g.face(mat, [top - d * 0.5 - UP * 1.6, top + d * 0.5 - UP * 1.6, top + d * 0.12 + UP * 0.3, top - d * 0.12 + UP * 0.3],
               [(0, 0.2), (0, 0.8), (1, 0.55), (1, 0.45)], [(0.3, 0.5, 0.8, 1), (0.3, 0.5, 0.8, 1), (1, 0.5, 1, 1), (1, 0.5, 1, 1)], smooth=False)
    return climb


def collider_prism(g, path, radii, seg=6):
    tube(g, path, radii, "M_Black", seg=seg, cap_mat="M_Black")


def stubs(g, col, height_lo, height_hi, count, r_at, seed, mat="M_DeadWood", length=(0.4, 1.3)):
    rng = random.Random(seed)
    for _ in range(count):
        z = rng.uniform(height_lo, height_hi)
        a = rng.uniform(0, TAU)
        d = Vector((math.cos(a), math.sin(a), rng.uniform(-0.1, 0.25))).normalized()
        L = rng.uniform(*length)
        base = Vector((0, 0, z)) + Vector((d.x, d.y, 0)).normalized() * r_at(z) * 0.85
        pts = [base, base + d * L * 0.6, base + d * L + UP * rng.uniform(-0.1, 0.1)]
        tube(g, pts, [0.05, 0.035, 0.015], mat, seg=4)
        if col is not None:
            tube(col, pts, [0.06, 0.05, 0.03], "M_Black", seg=4)


PROTOS = []


def proto(name):
    PROTOS.append(name)
    return geo("P_%s_L0" % name, colors=True), geo("P_%s_L1" % name, colors=True), geo("P_%s_COL" % name)


def make_fir(name, seed, H_):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    r0 = 0.012 * H_ + rng.uniform(0.04, 0.12)
    cb = H_ * rng.uniform(0.2, 0.32)
    climb = []
    for g, seg, rh, lod in ((g0, 10, 1.6, 0), (g1, 6, 4.0, 1)):
        furrowed_trunk(g, H_, r0, 0.05, seg, rh, "M_BarkFir", flare=0.4, flare_h=1.2, moss_h=1.8, seed=seed)
        c = fir_crown(g, H_, cb, 0.17 * H_, 1.2, seed, lod)
        if lod == 0:
            climb = c
    stubs(g0, gc, 1.4, cb, 7, lambda z: r0 * (1 - z / H_), seed + 1)
    collider_prism(gc, [Vector((0, 0, -0.5)), Vector((0, 0, cb)), Vector((0, 0, H_ * 0.8))], [r0 * 1.2, r0 * 0.75, r0 * 0.3], 6)
    for (a, b, r) in climb:                              # the lowest branches are thick enough to climb on
        collider_prism(gc, [a, b], [max(r, 0.09), 0.06], 4)


def make_giant(name, seed, hollow=False):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    H_ = rng.uniform(42, 50)
    r0 = rng.uniform(1.7, 2.1)
    hol = (rng.uniform(0, TAU), 2.4) if hollow else None
    for g, seg, rh, lod in ((g0, 26, 1.2, 0), (g1, 12, 4.0, 1)):
        furrowed_trunk(g, H_, r0, 0.25, seg, rh, "M_BarkRed", flare=0.45, flare_h=3.0, lobes=7, lobe_amp=0.35 if lod == 0 else 0.2,
                       furrows=22 if lod == 0 else 0, furrow_amp=0.08, moss_h=3.2, seed=seed, hollow=hol if lod == 0 else None)
        c = fir_crown(g, H_, H_ * 0.45, 6.0, 1.05, seed, lod, thick=2.0, limb_mat="M_BarkRed")
        if lod == 0:
            for (a, b, r) in c:
                collider_prism(gc, [a, b], [r * 1.2, r * 0.6], 5)
        # buttress roots spreading into the ground, moss on top
        nroots = 7
        for k in range(nroots):
            a = TAU * k / nroots + seed * 0.3 + rng.uniform(-0.2, 0.2)
            if hol and abs((a - hol[0] + math.pi) % TAU - math.pi) < 0.6:
                continue
            d = Vector((math.cos(a), math.sin(a), 0))
            L = rng.uniform(3.2, 4.6)
            pts = [d * r0 * 0.75 + UP * 2.2, d * (r0 + 0.6) + UP * 1.0, d * (r0 + L * 0.55) + UP * 0.25, d * (r0 + L) - UP * 0.25]
            if lod == 0:
                tube(g, pts, [0.75, 0.6, 0.38, 0.12], "M_BarkRed", seg=8, wobble=0.12, seed=k,
                     matf=lambda r, c, cen, n: "M_Moss" if n.z > 0.35 else "M_BarkRed")
            else:
                tube(g, pts, [0.7, 0.55, 0.32, 0.1], "M_BarkRed", seg=5)
            if g is g0:
                tube(gc, pts, [0.65, 0.5, 0.3, 0.1], "M_Black", seg=5)
    # broken old limbs low enough to reach and climb on
    for k in range(4):
        z = rng.uniform(7, 15)
        a = rng.uniform(0, TAU)
        d = Vector((math.cos(a), math.sin(a), rng.uniform(0.05, 0.4))).normalized()
        L = rng.uniform(3, 6)
        base = Vector((0, 0, z)) + Vector((d.x, d.y, 0)) * r0 * 0.7
        pts = [base, base + d * L * 0.5, base + d * L]
        tube(g0, pts, [0.4, 0.3, 0.2], "M_BarkRed", seg=8, cap_mat="M_DeadWood",
             matf=lambda r, c, cen, n: "M_Moss" if n.z > 0.55 else "M_BarkRed")
        tube(g1, pts, [0.38, 0.28, 0.18], "M_BarkRed", seg=5)
        tube(gc, pts, [0.4, 0.3, 0.2], "M_Black", seg=5)
    if hollow:
        # collider with the opening: outer shell pieces left and right of the door + back, inner hollow free
        a0 = hol[0]
        for k in range(10):
            a = a0 + 0.8 + (TAU - 1.6) * (k + 0.5) / 10
            p = Vector((math.cos(a), math.sin(a), 0)) * r0 * 0.9
            collider_prism(gc, [p, p + UP * 2.6], [r0 * 0.28, r0 * 0.28], 5)
        collider_prism(gc, [Vector((0, 0, 2.6)), Vector((0, 0, H_ * 0.85))], [r0 * 1.05, r0 * 0.35], 10)
    else:
        collider_prism(gc, [Vector((0, 0, -0.5)), Vector((0, 0, 3)), Vector((0, 0, H_ * 0.85))], [r0 * 1.35, r0, r0 * 0.35], 10)


def make_broad(name, seed):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    H_ = rng.uniform(15, 20)
    r0 = rng.uniform(0.32, 0.42)
    split = rng.uniform(4.5, 6.5)
    for g, seg, rh in ((g0, 9, 1.2), (g1, 6, 3.0)):
        furrowed_trunk(g, split + 0.5, r0, r0 * 0.75, seg, rh, "M_BarkGray", flare=0.3, flare_h=0.8, moss_h=1.4, seed=seed)
    clusters = []

    def limb(base, d, L, r, depth, rng2):
        end = base + d * L
        mid = base + d * L * 0.5 + Vector((rng2.uniform(-0.3, 0.3), rng2.uniform(-0.3, 0.3), rng2.uniform(-0.1, 0.3)))
        tube(g0, [base, mid, end], [r, r * 0.8, r * 0.6], "M_BarkGray", seg=6 if depth < 2 else 4)
        if depth < 2:
            tube(g1, [base, mid, end], [r, r * 0.8, r * 0.6], "M_BarkGray", seg=4)
            tube(gc, [base, end], [r * 1.05, r * 0.7], "M_Black", seg=5)
        if depth >= 1:
            clusters.append((end, 1.8 + rng2.uniform(-0.2, 0.4)))
            clusters.append((mid, 1.4))
        if depth == 2:
            return
        for k in range(rng2.randint(2, 3)):
            nd = (d + Vector((rng2.uniform(-0.8, 0.8), rng2.uniform(-0.8, 0.8), rng2.uniform(0.0, 0.6)))).normalized()
            limb(end, nd, L * rng2.uniform(0.55, 0.75), r * 0.6, depth + 1, rng2)
    for k in range(3):
        a = TAU * k / 3 + rng.uniform(-0.3, 0.3)
        d = Vector((math.cos(a) * 0.6, math.sin(a) * 0.6, 0.8)).normalized()
        limb(Vector((0, 0, split)), d, (H_ - split) * 0.55, r0 * 0.6, 0, rng)
    for (c, rad) in clusters:
        for g, n in ((g0, 10), (g1, 3)):
            for _ in range(n):
                p = c + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.6, 0.8))) * rad * 0.55
                u = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.4, 0.4))).normalized()
                v = u.cross(Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))).normalized()
                ao = 0.6 + 0.4 * ((p - c).length / rad)
                cols = [(0.6, rng.uniform(0, 1), ao, 1)] * 4
                card(g, "M_Leaves", p, u, v, rad * 1.25, rad * 1.25, cols)
    collider_prism(gc, [Vector((0, 0, -0.4)), Vector((0, 0, split))], [r0 * 1.2, r0 * 0.8], 7)


def make_snag(name, seed):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    H_ = rng.uniform(9, 22)
    r0 = rng.uniform(0.28, 0.5)
    peel = lambda r, c, cen, n: ("M_DeadWood" if mn.noise(cen * 0.9 + Vector((seed, 0, 0))) > 0.12 else
                                 ("M_Moss" if cen.z < 1.2 + 0.8 * max(0.0, n.dot(NORTH)) else "M_BarkGray"))
    for g, seg, rh in ((g0, 9, 1.2), (g1, 6, 3.0)):
        furrowed_trunk(g, H_, r0, r0 * 0.35, seg, rh, "M_BarkGray", flare=0.3, flare_h=1.0, moss_h=1.2, seed=seed,
                       top_jag=1.4, mfun=peel)
    stubs(g0, gc, 2.0, H_ * 0.9, rng.randint(6, 11), lambda z: r0 * (1 - 0.65 * z / H_), seed + 3, length=(0.5, 2.6))
    # two twisted bare branches high up for a nasty silhouette
    for k in range(2):
        z = H_ * rng.uniform(0.55, 0.85)
        a = rng.uniform(0, TAU)
        pts = [Vector((0, 0, z))]
        d = Vector((math.cos(a), math.sin(a), 0.4)).normalized()
        for s in range(4):
            d = (d + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(-0.2, 0.4)))).normalized()
            pts.append(pts[-1] + d * rng.uniform(0.8, 1.4))
        tube(g0, pts, [0.12, 0.09, 0.06, 0.04, 0.015], "M_DeadWood", seg=4)
        tube(g1, pts[::2], [0.12, 0.06, 0.015], "M_DeadWood", seg=3)
    collider_prism(gc, [Vector((0, 0, -0.4)), Vector((0, 0, H_ - 1))], [r0 * 1.1, r0 * 0.4], 6)


def make_stump(name, seed):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    r0, h = rng.uniform(0.5, 0.9), rng.uniform(0.6, 1.3)
    for g, seg in ((g0, 12), (g1, 7)):
        furrowed_trunk(g, h, r0, r0 * 0.95, seg, 0.3, "M_BarkFir", flare=0.45, flare_h=0.3, lobes=5, lobe_amp=0.25, moss_h=0.9,
                       seed=seed, top_jag=0.35)
        top = Vector((0, 0, h - 0.2))
        for k in range(seg):
            a, b = TAU * k / seg, TAU * (k + 1) / seg
            g.face("M_DeadWood", [top, top + Vector((math.cos(a), math.sin(a), 0)) * r0 * 0.95, top + Vector((math.cos(b), math.sin(b), 0)) * r0 * 0.95],
                   [(0, 0), (math.cos(a) * r0, math.sin(a) * r0), (math.cos(b) * r0, math.sin(b) * r0)], smooth=False, want=UP)
    collider_prism(gc, [Vector((0, 0, -0.3)), Vector((0, 0, h - 0.15))], [r0 * 1.25, r0], 8)


def make_log(name, seed, L, r, bark="M_BarkFir"):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    path = [Vector((-L / 2 + L * k / 6, 0, r * 0.8 + 0.15 * math.sin(k * 0.9 + seed))) for k in range(7)]
    radii = [r * (1.05 - 0.15 * k / 6) for k in range(7)]
    mossy = lambda rr, c, cen, n: "M_Moss" if n.z > 0.32 + 0.25 * mn.noise(cen * 0.7 + Vector((seed, 0, 0))) else bark
    tube(g0, path, radii, bark, seg=12, cap_mat="M_DeadWood", matf=mossy, wobble=0.06, seed=seed)
    tube(g1, path[::3], radii[::3], bark, seg=6, cap_mat="M_DeadWood", matf=mossy)
    for k in range(rng.randint(2, 4)):          # broken branch stubs sticking out
        x = rng.uniform(-L * 0.35, L * 0.35)
        a = rng.uniform(0, math.pi)
        d = Vector((rng.uniform(-0.3, 0.3), math.cos(a), math.sin(a) * 0.8)).normalized()
        base = Vector((x, 0, r * 0.8)) + d * r * 0.8
        tube(g0, [base, base + d * rng.uniform(0.3, 0.9)], [0.07, 0.03], "M_DeadWood", seg=4)
    collider_prism(gc, path[::2], radii[::2], 8)


def make_hollow_log(name, seed):
    g0, g1, gc = proto(name)
    L, ro, ri = 15.0, 1.6, 1.2
    path = [Vector((-L / 2 + L * k / 8, 0, ro * 0.85)) for k in range(9)]
    mossy = lambda rr, c, cen, n: "M_Moss" if n.z > 0.25 else "M_BarkRed"
    for g, seg, st in ((g0, 20, 1), (g1, 10, 2)):
        tube(g, path[::st], [ro] * len(path[::st]), "M_BarkRed", seg=seg, matf=mossy, wobble=0.05, seed=seed)
        P, U = [], []
        for p in path[::st]:
            ring, ur = [], []
            for k in range(seg + 1):
                a = TAU * k / seg
                ring.append(p + Vector((0, math.cos(a), math.sin(a))) * ri)
                ur.append((a * ri, p.x))
            P.append(ring)
            U.append(ur)
        g.sheet(P, U, "M_DeadWood", flip=True)
        for end in (path[0], path[-1]):                      # thick rotten rims
            for k in range(seg):
                a, b = TAU * k / seg, TAU * (k + 1) / seg
                o1, o2 = Vector((0, math.cos(a), math.sin(a))), Vector((0, math.cos(b), math.sin(b)))
                g.face("M_DeadWood", [end + o1 * ri, end + o2 * ri, end + o2 * ro, end + o1 * ro],
                       [(0, 0), (1, 0), (1, 0.3), (0, 0.3)], smooth=False, want=Vector((1 if end.x > 0 else -1, 0, 0)))
    # collider: ring of slats so the inside stays open
    for k in range(12):
        a = TAU * (k + 0.5) / 12
        o = Vector((0, math.cos(a), math.sin(a))) * (ro + ri) * 0.5
        collider_prism(gc, [path[0] + o, path[-1] + o], [0.26, 0.26], 4)


def make_rootwad(name, seed):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    R0 = 2.4
    center = Vector((0, 0, R0 * 0.9))
    disc = lambda rr, c, cen, n: "M_Dirt"
    for g, seg in ((g0, 14), (g1, 8)):
        # the torn-up plate of soil and roots, standing on edge
        P, U = [], []
        for x in (-0.35, 0.35):
            ring, ur = [], []
            for k in range(seg + 1):
                a = TAU * k / seg
                rr = R0 * (1 + 0.18 * mn.noise(Vector((math.cos(a) * 2, math.sin(a) * 2, seed))))
                ring.append(center + Vector((x, math.cos(a) * rr, math.sin(a) * rr)))
                ur.append((a * R0, x))
            P.append(ring)
            U.append(ur)
        g.sheet(P, U, "M_Dirt")
        for x, sgn in ((-0.35, -1), (0.35, 1)):
            for k in range(seg):
                a, b = TAU * k / seg, TAU * (k + 1) / seg
                pa = center + Vector((x, math.cos(a) * R0, math.sin(a) * R0))
                pb = center + Vector((x, math.cos(b) * R0, math.sin(b) * R0))
                g.face("M_Dirt", [center + Vector((x, 0, 0)), pa, pb], [(0, 0), (1, 0), (0, 1)], smooth=False, want=Vector((sgn, 0, 0)))
        # the fallen trunk lying away from the plate
        trunk = [Vector((0.3, 0, 1.0)), Vector((5, 0, 0.9)), Vector((11, 0, 0.7))]
        tube(g, trunk, [0.75, 0.68, 0.6], "M_BarkFir", seg=10 if g is g0 else 6, cap_mat="M_DeadWood",
             matf=lambda rr, c, cen, n: "M_Moss" if n.z > 0.35 else "M_BarkFir")
    for k in range(14):                                       # roots sticking out of the plate
        a = rng.uniform(0, TAU)
        rr = rng.uniform(0.6, 1.0) * R0
        base = center + Vector((-0.4, math.cos(a) * rr * 0.6, math.sin(a) * rr * 0.6))
        d = Vector((-rng.uniform(0.3, 0.9), math.cos(a), math.sin(a))).normalized()
        pts = [base, base + d * 0.8, base + d * 1.6 + Vector((0, 0, -0.2))]
        tube(g0, pts, [0.12, 0.07, 0.02], "M_DeadWood", seg=4)
    collider_prism(gc, [center + Vector((-0.4, 0, 0)), center + Vector((0.4, 0, 0))], [R0, R0], 10)
    collider_prism(gc, [Vector((0.3, 0, 1.0)), Vector((11, 0, 0.7))], [0.75, 0.6], 8)


def make_rock(name, seed, scale=(1, 1, 0.8), detail=3):
    g0, g1, gc = proto(name)
    rng = random.Random(seed)
    for g, sub, mossok in ((g0, detail, True), (g1, max(1, detail - 1), True), (gc, 1, False)):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
        verts = []
        for v in bm.verts:
            p = v.co.copy()
            n1 = mn.fractal(p * 1.2 + Vector((seed, seed * 0.3, 0)), 0.5, 2.0, 3)
            n2 = mn.noise(p * 4.0 + Vector((0, seed, 0)))
            r = 1 + 0.32 * n1 + 0.08 * n2
            q = Vector((p.x * r * scale[0], p.y * r * scale[1], p.z * r * scale[2]))
            if q.z < -0.25 * scale[2]:
                q.z = -0.25 * scale[2] + (q.z + 0.25 * scale[2]) * 0.3
            verts.append(q)
        for f in bm.faces:
            pts = [verts[v.index] for v in f.verts]
            c = sum(pts, Vector()) / len(pts)
            n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
            mat = "M_Rock"
            if g is gc:
                mat = "M_Black"
            elif n.z > 0.45 - 0.25 * mn.noise(c * 0.9 + Vector((seed, 1, 0))):
                mat = "M_Moss"
            if g is gc:
                g.face(mat, pts, [(p.x, p.y) for p in pts], smooth=False)
            else:
                g.face(mat, pts, [((p.x + p.z * 0.5), (p.y + p.z * 0.5)) for p in pts], smooth=True)
        bm.free()
    # make the rock smooth-shaded: weld its loose faces
    for g in (g0, g1):
        bmesh.ops.remove_doubles(g.bm, verts=g.bm.verts, dist=1e-4)


# ====================================================================== undergrowth (merged per 40 m chunk)
def fern(g, base, size, rng):
    n = rng.randint(7, 9)
    off = rng.uniform(0, TAU)
    for k in range(n):
        a = off + TAU * k / n + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0))
        L = size * rng.uniform(0.75, 1.1)
        rise = rng.uniform(0.7, 1.0)
        pts = []
        for s in range(4):
            f = s / 3
            pts.append(base + d * L * f * 0.85 + UP * L * (rise * f - 1.05 * f * f) * 0.9)
        side = d.cross(UP).normalized()
        twist = rng.uniform(-0.3, 0.3)
        w = L * 0.36
        tint = rng.uniform(0, 1)
        for s in range(3):
            f0, f1 = s / 3, (s + 1) / 3
            w0, w1 = w * (1 - f0 * 0.75), w * (1 - f1 * 0.75)
            sv = (side + UP * twist).normalized()
            q = [pts[s] - sv * w0 * 0.5, pts[s + 1] - sv * w1 * 0.5, pts[s + 1] + sv * w1 * 0.5, pts[s] + sv * w0 * 0.5]
            uv = [(f0, 0.5 - 0.5 * (1 - f0 * 0.75)), (f1, 0.5 - 0.5 * (1 - f1 * 0.75)), (f1, 0.5 + 0.5 * (1 - f1 * 0.75)), (f0, 0.5 + 0.5 * (1 - f0 * 0.75))]
            cols = [(f0, tint, 0.55 + 0.45 * f0, 1), (f1, tint, 0.55 + 0.45 * f1, 1), (f1, tint, 0.55 + 0.45 * f1, 1), (f0, tint, 0.55 + 0.45 * f0, 1)]
            g.face("M_Fern", q, uv, cols, smooth=False)


def bush(g, base, size, rng):
    for _ in range(14):
        p = base + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(0.1, 1.0))) * size * 0.6
        u = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.3, 0.3))).normalized()
        v = u.cross(Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))).normalized()
        ao = 0.5 + 0.5 * (p.z - base.z) / size
        card(g, "M_Leaves", p, u, v, size * 0.9, size * 0.9, [(0.35, rng.uniform(0, 1), ao, 1)] * 4)


def grass(g, base, size, rng):
    for k in range(3):
        a = rng.uniform(0, math.pi)
        d = Vector((math.cos(a), math.sin(a), 0))
        q = [base - d * size * 0.5, base + d * size * 0.5, base + d * size * 0.5 + UP * size, base - d * size * 0.5 + UP * size]
        t = rng.uniform(0, 1)
        g.face("M_Grass", q, [(0, 0), (1, 0), (1, 1), (0, 1)], [(0, t, 0.6, 1), (0, t, 0.6, 1), (1, t, 1, 1), (1, t, 1, 1)], smooth=False)


def mushrooms(g, base, rng, glow=False):
    for _ in range(rng.randint(3, 6)):
        p = base + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0))
        h = rng.uniform(0.04, 0.12)
        r = rng.uniform(0.025, 0.055)
        tube(g, [p, p + UP * h], [r * 0.3, r * 0.25], "M_MushStem", seg=4)
        top = p + UP * h
        cap = "M_MushGlow" if glow else "M_MushCap"
        prev = None
        for ring in range(2):
            f = (ring + 1) / 2
            rr = r * math.sin(f * math.pi / 2 + 0.3)
            zz = h + r * 0.55 * math.cos(f * math.pi / 2)
            cur = [p + Vector((math.cos(TAU * k / 7) * rr, math.sin(TAU * k / 7) * rr, zz)) for k in range(7)]
            if prev is None:
                apex = p + UP * (h + r * 0.6)
                for k in range(7):
                    g.face(cap, [apex, cur[k], cur[(k + 1) % 7]], [(0.5, 1), (0, 0), (1, 0)], smooth=True)
            else:
                for k in range(7):
                    g.face(cap, [prev[k], cur[k], cur[(k + 1) % 7], prev[(k + 1) % 7]], [(0, 1), (0, 0), (1, 0), (1, 1)], smooth=True)
            prev = cur


def sticks(g, base, rng):
    for _ in range(rng.randint(1, 3)):
        a = rng.uniform(0, TAU)
        d = Vector((math.cos(a), math.sin(a), 0))
        L = rng.uniform(0.4, 1.6)
        tube(g, [base - d * L / 2 + UP * 0.03, base + d * L / 2 + UP * 0.03], [0.025, 0.015], "M_DeadWood", seg=4)


# ====================================================================== placement
INST = []
OCC = {}           # spatial hash of trunks: cell -> list of (x, y, r)


def free(x, y, r):
    cx, cy = int(x // 10), int(y // 10)
    for i in range(cx - 1, cx + 2):
        for j in range(cy - 1, cy + 2):
            for (ox, oy, orr) in OCC.get((i, j), ()):
                if math.hypot(x - ox, y - oy) < r + orr:
                    return False
    return True


def occupy(x, y, r):
    OCC.setdefault((int(x // 10), int(y // 10)), []).append((x, y, r))


def blocked(x, y, pad=0.0):
    if abs(x) > 138 or abs(y) > 138:
        return True
    for (cx, cy), r in POIS.values():
        if math.hypot(x - cx, y - cy) < r + pad:
            return True
    return path_d(x, y) < 2.6 + pad or creek_d(x, y) < 4.5 + pad * 0.5


def place(name, x, y, z=None, yaw=None, tilt=(0.0, 0.0), s=1.0, sink=0.0):
    if z is None:
        z = hgt(x, y) - sink
    yaw = rnd(0, TAU) if yaw is None else yaw
    M = Matrix.Rotation(yaw, 3, 'Z') @ Matrix.Rotation(tilt[1], 3, 'Y') @ Matrix.Rotation(tilt[0], 3, 'X')
    INST.append([PROTOS.index(name), round(x, 3), round(y, 3), round(z, 3)] + [round(M[r][c] * s, 4) for r in range(3) for c in range(3)])


def scatter():
    # giants first, then the forest around them
    for (x, y, v) in GIANTS:
        place("Giant%d" % (v + 1), x, y, sink=0.3)
        occupy(x, y, 7.5)
    tries = 0
    counts = {"fir": 0, "broad": 0, "snag": 0}
    goal = {"fir": 560, "broad": 120, "snag": 60}
    goal["snag"] = 85
    while tries < 120000 and any(counts[k] < goal[k] for k in counts):
        tries += 1
        x, y = rnd(-137, 137), rnd(-137, 137)
        dens = nsample(N2, x * 0.6, y * 0.6)
        near_creek = creek_d(x, y) < 22
        kind = "broad" if (near_creek and R.random() < 0.55) or R.random() < 0.08 else ("snag" if R.random() < 0.12 else "fir")
        keep = min(1.0, max(0.06, 1.7 * dens - 0.45))               # groves where the noise is high, gaps where it is low
        if counts[kind] >= goal[kind] or R.random() > keep or blocked(x, y, 0.5) or slope_at(x, y) > 1.1:
            continue
        if kind != "snag" and in_glade(x, y):
            continue
        rad = {"fir": 2.6, "broad": 3.6, "snag": 1.8}[kind]
        if not free(x, y, rad):
            continue
        occupy(x, y, rad)
        counts[kind] += 1
        if kind == "fir":
            lean = 0.2 if R.random() < 0.06 else 0.02                # now and then one leans hard
            place("Fir%d" % R.randint(1, 4), x, y, tilt=(rnd(-lean, lean), rnd(-lean, lean)), s=rnd(0.85, 1.2), sink=0.15)
        elif kind == "broad":
            place("Broad%d" % R.randint(1, 3), x, y, tilt=(rnd(-0.04, 0.04), rnd(-0.04, 0.04)), s=rnd(0.85, 1.15), sink=0.1)
        else:
            place("Snag%d" % R.randint(1, 3), x, y, tilt=(rnd(-0.08, 0.08), rnd(-0.08, 0.08)), s=rnd(0.8, 1.2), sink=0.1)
    print("TREES", counts, "giants", len(GIANTS), "tries", tries, flush=True)
    n = {"log": 0, "stump": 0, "wad": 0, "rock": 0}
    for _ in range(9000):
        x, y = rnd(-136, 136), rnd(-136, 136)
        if blocked(x, y, 0.0):
            continue
        k = R.random()
        if k < 0.12 and n["log"] < 55 and free(x, y, 3.5) and slope_at(x, y) < 0.35:
            a = rnd(0, TAU)
            v = R.randint(1, 3)
            L = (7, 11, 14)[v - 1]
            dz = hgt(x + math.cos(a) * L / 2, y + math.sin(a) * L / 2) - hgt(x - math.cos(a) * L / 2, y - math.sin(a) * L / 2)
            place("Log%d" % v, x, y, yaw=a, tilt=(0.0, -math.atan2(dz, L)), sink=0.25)
            occupy(x, y, 3.0)
            n["log"] += 1
        elif k < 0.22 and n["stump"] < 45 and free(x, y, 1.4):
            place("Stump%d" % R.randint(1, 2), x, y, s=rnd(0.8, 1.2), sink=0.1)
            occupy(x, y, 1.2)
            n["stump"] += 1
        elif k < 0.24 and n["wad"] < 9 and free(x, y, 6) and slope_at(x, y) < 0.3:
            place("RootWad", x, y, sink=0.2)
            occupy(x, y, 6)
            n["wad"] += 1
        elif n["rock"] < 300 and free(x, y, 1.0):
            ridge = math.exp(-((x - 82) ** 2 + (y - 82) ** 2) / 45 ** 2)
            if R.random() > 0.3 + ridge * 0.7 + (0.3 if creek_d(x, y) < 12 else 0):
                continue
            s = rnd(0.35, 1.0) * (1 + 1.8 * ridge * R.random())
            place("Rock%d" % R.randint(1, 6), x, y, s=s, sink=0.25 * s)
            occupy(x, y, 0.9 * s)
            n["rock"] += 1
    # stepping stones and boulders along the creek
    for k in range(0, len(CREEK) - 1):
        (ax, ay), (bx, by) = CREEK[k], CREEK[k + 1]
        for t in np.linspace(0.15, 0.85, 3):
            x, y = ax + (bx - ax) * t + rnd(-2.5, 2.5), ay + (by - ay) * t + rnd(-2.5, 2.5)
            if abs(x) < 137 and abs(y) < 137 and path_d(x, y) > 4:
                place("Rock%d" % R.randint(1, 6), x, y, s=rnd(0.6, 1.4), sink=0.3)
    # the ridge: big slabs, and two leaning together into a little cave
    for _ in range(22):
        x, y = 82 + rnd(-30, 30), 82 + rnd(-30, 30)
        if blocked(x, y) or not free(x, y, 3):
            continue
        place("Slab%d" % R.randint(1, 2), x, y, s=rnd(1.0, 1.8), tilt=(rnd(-0.15, 0.15), rnd(-0.2, 0.2)), sink=0.8)
        occupy(x, y, 3)
    cx, cy = 70.0, 66.0
    z = hgt(cx, cy)
    place("Slab1", cx - 2.2, cy, z + 1.2, yaw=0.0, tilt=(0.0, 0.55), s=1.6)
    place("Slab2", cx + 2.2, cy, z + 1.2, yaw=math.pi, tilt=(0.0, 0.55), s=1.6)
    place("Slab1", cx, cy + 1.5, z + 3.4, yaw=math.pi / 2, tilt=(0.1, 0.0), s=1.5)
    MARK["CAVE"] = Vector((cx, cy, z + 0.5))
    print("PROPS", n, "instances", len(INST), flush=True)


def undergrowth():
    CH = 40
    total = 0
    for ci in range(-3, 4):
        for cj in range(-3, 4):
            g = geo("K_%d_%d" % (ci + 3, cj + 3), colors=True)
            x0, y0 = ci * CH - CH / 2, cj * CH - CH / 2
            rng = random.Random(1000 + ci * 17 + cj)
            for _ in range(760):
                x, y = x0 + rng.uniform(0, CH), y0 + rng.uniform(0, CH)
                if abs(x) > 137 or abs(y) > 137 or path_d(x, y) < 1.4 or creek_d(x, y) < 3.2:
                    continue
                inpoi = any(math.hypot(x - cx, y - cy) < r * 0.7 for (cx, cy), r in POIS.values())
                if inpoi and math.hypot(x, y) > 8.5 and rng.random() < 0.5:    # ferns round the edge of the spawn
                    inpoi = False
                m = float(nsample(NM, x, y))
                glade = in_glade(x, y)
                if m < 0.3 and not glade and rng.random() < 0.55:          # bare litter between the patches
                    continue
                z = hgt(x, y)
                p = Vector((x, y, z - 0.03))
                roll = rng.random()
                if glade and roll < 0.55:
                    grass(g, p, rng.uniform(0.35, 0.7), rng)
                elif roll < (0.62 if m > 0.42 else 0.3) and not inpoi:
                    fern(g, p, rng.uniform(0.7, 1.5), rng)
                elif roll < 0.52 and not inpoi:
                    bush(g, p, rng.uniform(0.7, 1.3), rng)
                elif roll < 0.8:
                    grass(g, p, rng.uniform(0.3, 0.6), rng)
                elif roll < 0.83:
                    mushrooms(g, p, rng, glow=rng.random() < 0.3)
                else:
                    sticks(g, p, rng)
                total += 1
    print("UNDERGROWTH items", total, flush=True)


# ====================================================================== set pieces
MARK = {}


def plank_box(g, c, size, yaw=0.0, mat="M_Planks", pitch=0.0):
    M = Matrix.Translation(Vector(c)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Rotation(pitch, 4, 'X')
    box(g, mat, c, size, M)


def cabin():
    g = geo("S_Cabin")
    cx, cy = -72.0, -68.0
    z0 = hgt(cx, cy)
    yaw = 0.35
    Rz = Matrix.Rotation(yaw, 3, 'Z')

    def at(x, y, z=0.0):
        return Vector((cx, cy, z0)) + Rz @ Vector((x, y, z))
    W, D = 6.0, 5.0
    # floor
    plank_box(g, at(0, 0, 0.1), (W, D, 0.2), yaw)
    # log walls, some logs missing, a door gap and a window gap
    for course in range(9):
        zc = 0.35 + course * 0.32
        for side in range(4):
            horizontal = side % 2 == 0
            L = W if horizontal else D
            off = (D / 2 if side == 0 else -D / 2) if horizontal else (W / 2 if side == 1 else -W / 2)
            if (side == 2 and course in (3, 7)) or (side == 1 and course == 6) or (side == 3 and course == 2):
                continue
            gaps = []
            if side == 0:
                gaps = [(-0.6, 0.6)] if course < 7 else []          # door
            if side == 1 and 3 <= course <= 5:
                gaps = [(-0.7, 0.7)]                                # window
            spans = [(-L / 2 - 0.25, L / 2 + 0.25)]
            for (a, b) in gaps:
                new = []
                for (s0, s1) in spans:
                    if b <= s0 or a >= s1:
                        new.append((s0, s1))
                    else:
                        if a > s0:
                            new.append((s0, a))
                        if b < s1:
                            new.append((b, s1))
                spans = new
            for (s0, s1) in spans:
                if horizontal:
                    p0, p1 = at(s0, off, zc), at(s1, off, zc)
                else:
                    p0, p1 = at(off, s0, zc), at(off, s1, zc)
                tube(g, [p0, p1], [0.17, 0.16], "M_BarkFir", seg=7, cap_mat="M_DeadWood",
                     matf=lambda r, c, cen, n: "M_Moss" if n.z > 0.6 and course >= 7 else "M_BarkFir")
    # caved-in roof: one slope still up, the other fallen inside
    for k, (dy, pitch, dz) in enumerate(((1.4, 0.55, 3.75), (-1.0, -0.95, 1.6))):
        plank_box(g, at(0, dy, dz), (W + 0.6, 3.2, 0.12), yaw, pitch=pitch)
    plank_box(g, at(0, 1.4, 3.84), (W + 0.6, 3.2, 0.05), yaw, mat="M_Moss", pitch=0.55)
    # inside: table, chair, broken bed frame, a lantern still glowing, blood on the floor
    plank_box(g, at(1.6, -1.2, 0.95), (1.4, 0.8, 0.08), yaw)
    for lx, ly in ((1.0, -1.5), (2.2, -1.5), (1.0, -0.9), (2.2, -0.9)):
        plank_box(g, at(lx, ly, 0.55), (0.08, 0.08, 0.8), yaw)
    plank_box(g, at(0.6, -1.9, 0.35), (0.5, 0.5, 0.06), yaw, pitch=1.2)
    for lx in (-2.4, -0.6):
        tube(g, [at(lx, 1.2, 0.2), at(lx, 1.2, 0.7)], [0.03, 0.03], "M_Metal", seg=5)
        tube(g, [at(lx, 2.2, 0.2), at(lx, 2.2, 0.7)], [0.03, 0.03], "M_Metal", seg=5)
    tube(g, [at(-2.4, 1.2, 0.55), at(-0.6, 1.2, 0.55)], [0.025, 0.025], "M_Metal", seg=5)
    tube(g, [at(-2.4, 2.2, 0.55), at(-0.6, 2.2, 0.55)], [0.025, 0.025], "M_Metal", seg=5)
    lamp = at(1.9, -1.1, 1.2)
    tube(g, [lamp - UP * 0.2, lamp + UP * 0.05], [0.06, 0.05], "M_Lamp", seg=6)
    tube(g, [lamp + UP * 0.05, lamp + UP * 0.12], [0.065, 0.02], "M_Metal", seg=6)
    MARK["LAMP"] = lamp + UP * 0.1
    for (bx, by, s) in ((0.2, 0.3, 1.6), (-1.0, -1.4, 1.1), (0.0, -2.6, 0.9)):
        p = at(bx, by, 0.215)
        d = Rz @ Vector((s * 0.5, 0, 0))
        e = Rz @ Vector((0, s * 0.5, 0))
        g.face("M_Blood", [p - d - e, p + d - e, p + d + e, p - d + e], [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)
    MARK["AXE_3"] = at(-1.6, -1.6, 0.5)


def tower():
    g = geo("S_Tower")
    cx, cy = -58.0, 56.0
    z0 = hgt(cx, cy)
    Ht = 12.0
    legs = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            a = Vector((cx + sx * 2.1, cy + sy * 2.1, z0 - 0.4))
            b = Vector((cx + sx * 1.5, cy + sy * 1.5, z0 + Ht))
            legs.append((a, b))
            tube(g, [a, b], [0.2, 0.16], "M_DeadWood", seg=8)
    for lvl in range(3):                                   # X braces you can climb
        z1, z2 = lvl * 4.0 + 0.5, lvl * 4.0 + 4.0
        for k in range(4):
            (a0, b0), (a1, b1) = legs[[0, 1, 3, 2][k]], legs[[1, 3, 2, 0][k]]
            p = lambda leg, z: leg[0].lerp(leg[1], (z) / (Ht + 0.4))
            tube(g, [p((a0, b0), z1), p((a1, b1), z2)], [0.08, 0.08], "M_DeadWood", seg=6)
            tube(g, [p((a0, b0), z2), p((a1, b1), z1)], [0.08, 0.08], "M_DeadWood", seg=6)
    top = z0 + Ht
    for k in range(14):                                    # deck, with a couple of planks gone
        if k in (4, 9):
            continue
        plank_box(g, (cx - 1.8 + k * 0.26 + 0.13, cy, top + 0.08), (0.24, 3.8, 0.08))
    for sx in (-1, 1):
        for sy in (-1, 1):
            tube(g, [Vector((cx + sx * 1.75, cy + sy * 1.75, top)), Vector((cx + sx * 1.75, cy + sy * 1.75, top + 2.6))], [0.07, 0.07], "M_DeadWood", seg=6)
    for z in (top + 0.5, top + 1.05):
        for (a, b) in (((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1))):
            tube(g, [Vector((cx + a[0] * 1.75, cy + a[1] * 1.75, z)), Vector((cx + b[0] * 1.75, cy + b[1] * 1.75, z))], [0.04, 0.04], "M_DeadWood", seg=5)
    apex = Vector((cx, cy, top + 3.6))
    for k in range(4):
        a = Vector((cx + [-1, 1, 1, -1][k] * 2.1, cy + [-1, -1, 1, 1][k] * 2.1, top + 2.6))
        b = Vector((cx + [-1, 1, 1, -1][(k + 1) % 4] * 2.1, cy + [-1, -1, 1, 1][(k + 1) % 4] * 2.1, top + 2.6))
        g.face("M_Planks", [a, b, apex], [(0, 0), (2, 0), (1, 1.5)], smooth=False)
        g.face("M_Planks", [b, a, apex - UP * 0.06], [(0, 0), (2, 0), (1, 1.5)], smooth=False)
    # ladder up the south side, open at the deck (the missing planks)
    for x in (-0.25, 0.25):
        tube(g, [Vector((cx - 0.75 + x, cy - 2.25, z0 - 0.2)), Vector((cx - 0.75 + x, cy - 1.6, top + 1.0))], [0.04, 0.04], "M_DeadWood", seg=5)
    n = int((Ht + 1.0) / 0.4)
    for k in range(n):
        t = k / n
        p = Vector((cx - 0.75, cy - 2.25, z0 - 0.2)).lerp(Vector((cx - 0.75, cy - 1.6, top + 1.0)), t)
        tube(g, [p - Vector((0.25, 0, 0)), p + Vector((0.25, 0, 0))], [0.025, 0.025], "M_DeadWood", seg=4)


def bridge():
    g = geo("S_Bridge")
    cx, cy = 0.0, -35.0
    zb = max(hgt(cx, cy - 6), hgt(cx, cy + 6)) - 0.15
    for x in (-0.7, 0.7):
        tube(g, [Vector((cx + x, cy - 6.5, zb - 0.2)), Vector((cx + x, cy + 6.5, zb - 0.2))], [0.22, 0.22], "M_BarkFir", seg=8,
             cap_mat="M_DeadWood", matf=lambda r, c, cen, n: "M_Moss" if n.z > 0.5 else "M_BarkFir")
    for k in range(44):
        if k in (17, 18, 29):
            continue
        y = cy - 6.0 + k * 0.27
        tilt = 0.08 if k in (16, 19, 28) else 0.0
        plank_box(g, (cx + R.uniform(-0.05, 0.05), y, zb + 0.06), (2.1, 0.24, 0.06), R.uniform(-0.04, 0.04), pitch=tilt)
    for x in (-1.1, 1.1):
        for y in (-6.0, 0.0, 6.0):
            tube(g, [Vector((cx + x, cy + y, zb - 1.2)), Vector((cx + x, cy + y, zb + 1.1))], [0.08, 0.07], "M_DeadWood", seg=6)
        rope = [Vector((cx + x, cy - 6.0 + k * 1.0, zb + 1.0 - 0.18 * math.sin(math.pi * ((k % 6) / 6.0)))) for k in range(13)]
        tube(g, rope, [0.02] * len(rope), "M_Rope", seg=4)


def campsite():
    g = geo("S_Camp")
    cx, cy = 38.0, -42.0
    z0 = hgt(cx, cy)
    # torn A-frame tent
    tx, ty = cx - 3.5, cy + 2.0
    L, Wt, Ht = 2.4, 1.8, 1.3
    ridge0, ridge1 = Vector((tx - L / 2, ty, z0 + Ht)), Vector((tx + L / 2, ty, z0 + Ht))
    for sgn in (-1, 1):
        a0, a1 = Vector((tx - L / 2, ty + sgn * Wt / 2, z0 + 0.02)), Vector((tx + L / 2, ty + sgn * Wt / 2, z0 + 0.02))
        for k in range(6):
            if (sgn > 0 and k in (2, 3)) or (sgn < 0 and k == 4):
                continue                                      # torn open
            f0, f1 = k / 6, (k + 1) / 6
            q = [a0.lerp(a1, f0), a0.lerp(a1, f1), ridge0.lerp(ridge1, f1), ridge0.lerp(ridge1, f0)]
            if sgn < 0:
                q = q[::-1]
            g.face("M_Tent", q, [(p.x, p.z) for p in q], smooth=False)
            g.face("M_Tent", q[::-1], [(p.x, p.z) for p in q[::-1]], smooth=False)
        if sgn > 0:                                            # a flap hanging off the tear
            p0, p1 = a0.lerp(a1, 2 / 6).lerp(ridge0.lerp(ridge1, 2 / 6), 0.5), a0.lerp(a1, 3 / 6).lerp(ridge0.lerp(ridge1, 3 / 6), 0.5)
            flap = [p0, p1, p1 + Vector((0.1, 0.4, -0.55)), p0 + Vector((-0.05, 0.35, -0.6))]
            g.face("M_Tent", flap, [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)
            g.face("M_Tent", flap[::-1], [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)
    for p in (ridge0, ridge1):
        tube(g, [Vector((p.x, p.y, z0)), p + UP * 0.1], [0.025, 0.025], "M_Metal", seg=5)
    # fire ring with charred logs and ash, and a log bench
    for k in range(11):
        a = TAU * k / 11
        p = Vector((cx + math.cos(a) * 1.0, cy + math.sin(a) * 1.0, z0 + 0.05))
        plank_box(g, p, (0.32, 0.25, 0.22), a, mat="M_Rock")
    g.face("M_Char", [Vector((cx - 0.85, cy - 0.85, z0 + 0.03)), Vector((cx + 0.85, cy - 0.85, z0 + 0.03)),
                      Vector((cx + 0.85, cy + 0.85, z0 + 0.03)), Vector((cx - 0.85, cy + 0.85, z0 + 0.03))],
           [(0, 0), (1.2, 0), (1.2, 1.2), (0, 1.2)], smooth=False)
    for k in range(4):
        a = TAU * k / 4 + 0.4
        d = Vector((math.cos(a), math.sin(a), 0.35))
        tube(g, [Vector((cx, cy, z0 + 0.35)) - d * 0.05, Vector((cx, cy, z0 + 0.1)) + d * 0.55], [0.06, 0.05], "M_Char", seg=5)
    MARK["FIRE"] = Vector((cx, cy, z0 + 0.5))
    tube(g, [Vector((cx + 2.2, cy - 1.8, z0 + 0.3)), Vector((cx + 2.2, cy + 1.6, z0 + 0.3))], [0.3, 0.28], "M_BarkFir", seg=9,
         cap_mat="M_DeadWood", matf=lambda r, c, cen, n: "M_Moss" if n.z > 0.6 else "M_BarkFir")
    # gear left behind: a backpack, a bucket, a lantern on its side, and blood
    plank_box(g, (cx - 1.6, cy - 2.2, z0 + 0.25), (0.45, 0.3, 0.55), 0.6, mat="M_Tent")
    tube(g, [Vector((cx + 1.4, cy + 2.2, z0)), Vector((cx + 1.4, cy + 2.2, z0 + 0.35))], [0.17, 0.2], "M_Metal", seg=10)
    tube(g, [Vector((cx - 0.6, cy + 2.6, z0 + 0.1)), Vector((cx - 0.25, cy + 2.7, z0 + 0.1))], [0.08, 0.08], "M_Metal", seg=7)
    for (bx, by, s) in ((tx + 1.6, ty - 1.3, 1.4), (cx - 0.8, cy - 1.6, 0.9), (tx, ty, 1.0)):
        p = Vector((bx, by, hgt(bx, by) + 0.03))
        g.face("M_Blood", [p + Vector((-s / 2, -s / 2, 0)), p + Vector((s / 2, -s / 2, 0)), p + Vector((s / 2, s / 2, 0)), p + Vector((-s / 2, s / 2, 0))],
               [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)
    MARK["AXE_2"] = Vector((cx + 2.2, cy - 0.5, z0 + 0.75))


def spawn_area():
    g = geo("S_Spawn")
    z0 = hgt(0, 0)
    # a weathered trail sign: BIG FOREST
    sx, sy = 0.0, 9.5
    for x in (-1.2, 1.2):
        tube(g, [Vector((sx + x, sy, z0 - 0.3)), Vector((sx + x, sy, z0 + 2.4))], [0.09, 0.08], "M_DeadWood", seg=7)
    plank_box(g, (sx, sy, z0 + 1.9), (3.0, 0.1, 0.75))
    bpy.ops.object.text_add(location=(0, 0, 0))
    t = bpy.context.object
    t.data.body = "BIG FOREST"
    t.data.size = 0.42
    t.data.extrude = 0.012
    t.data.align_x = 'CENTER'
    t.data.align_y = 'CENTER'
    bpy.ops.object.convert(target='MESH')
    me = t.data
    for poly in me.polygons:
        pts = [Vector((me.vertices[i].co.x + sx, sy - 0.07 - me.vertices[i].co.z, z0 + 1.9 + me.vertices[i].co.y)) for i in poly.vertices]
        g.face("M_Paint", pts, [(p.x, p.z) for p in pts], smooth=False)
    bpy.data.objects.remove(t, do_unlink=True)
    # a ring of stumps to sit on, and the mirror frame
    MARK["SPAWN"] = Vector((0, 1.0, z0 + 0.15))
    MARK["SPAWN_LOOK"] = Vector((0, 9, z0 + 1.2))
    MARK["NPC"] = Vector((4.5, 5.5, hgt(4.5, 5.5)))
    MARK["NPC_LOOK"] = Vector((0, 1, hgt(0, 1)))
    MARK["PC"] = Vector((-4.0, 4.2, hgt(-4.0, 4.2)))
    MARK["PC_FACE"] = Vector((-4.0 + 0.6, 3.4, hgt(-4.0, 4.2)))
    MARK["MIRROR"] = Vector((4.2, 9.2, hgt(4.2, 9.2) + 1.6))
    MARK["MIRROR_N"] = Vector((3.6, 8.3, hgt(4.2, 9.2) + 1.6))
    MARK["AXE_1"] = Vector((-2.2, -3.0, hgt(-2.2, -3.0) + 0.9))
    for k in range(7):
        a = TAU * k / 7 + 0.3
        x, y = math.cos(a) * 11.5, math.sin(a) * 11.5
        if abs(a % TAU - math.pi / 2) < 0.3:
            continue
        place("Stump%d" % (1 + k % 2), x, y, s=0.9, sink=0.1)


def light_shafts():
    g = geo("X_Shafts", colors=False)
    sun = (MARK["SUN_B"] - MARK["SUN_A"]).normalized()
    spots = [(-6, 6), (5, -4), (-2, -9), (7, 9), (44, 44), (36, 36), (50, 36), (-40, 40), (-24, -6), (20, -20), (-60, -60), (10, 30), (60, -30)]
    spots += [(gx + 2, gy - 1) for gx, gy, gr in GLADES] + [(gx - 3, gy + 2) for gx, gy, gr in GLADES[:5]]
    for (x, y) in spots:
        z = hgt(x, y)
        top = Vector((x, y, z)) - sun * 26
        bottom = Vector((x, y, z - 1.0))
        side = sun.cross(UP).normalized()
        for w, off in ((2.4, 0.0), (1.4, 1.6)):
            o = side * off
            g.face("M_Shaft", [bottom - side * w + o, bottom + side * w + o, top + side * w * 1.4 + o, top - side * w * 1.4 + o],
                   [(0, 0), (1, 0), (1, 1), (0, 1)], smooth=False)


def markers_misc():
    MARK["SUN_A"] = Vector((0, 0, 0))
    MARK["SUN_B"] = Vector((math.cos(math.radians(-20)) * 0.93, math.sin(math.radians(-20)) * 0.93, -0.37))
    MARK["CAL_O"] = Vector((0, 0, 0))
    MARK["CAL_X"] = Vector((1, 0, 0))
    MARK["CAL_Y"] = Vector((0, 1, 0))
    MARK["CAL_Z"] = Vector((0, 0, 1))
    MARK["CAM_A"] = Vector((0, -3, hgt(0, -3) + 1.6))
    MARK["CAM_A_T"] = Vector((0, 12, hgt(0, 12) + 2.5))
    MARK["CAM_B"] = Vector((24, 22, hgt(24, 22) + 2.0))
    MARK["CAM_B_T"] = Vector((44, 44, hgt(44, 44) + 8))
    MARK["CAM_C"] = Vector((-3, -24, hgt(-3, -24) + 2.2))
    MARK["CAM_C_T"] = Vector((0, -35, hgt(0, -35) + 0.5))
    for k in range(4):                                       # probe heights follow the land
        pass


# ====================================================================== flush / export
def flush(mats):
    objs = []
    for name, g in GEOS.items():
        if not g.bm.faces:
            g.bm.free()
            continue
        me = bpy.data.meshes.new(name)
        g.bm.to_mesh(me)
        g.bm.free()
        for m in g.mats:
            me.materials.append(mats[m])
        if g.vnormals is not None and len(g.vnormals) == len(me.vertices):
            try:
                me.normals_split_custom_set_from_vertices(g.vnormals)
            except Exception as e:
                print("custom normals", name, e)
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        objs.append(ob)
    for k, p in MARK.items():
        e = bpy.data.objects.new(k, None)
        e.location = p
        bpy.context.scene.collection.objects.link(e)
    return objs


def preview(path):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'OPTIX'
        prefs.get_devices()
        for d in prefs.devices:
            d.use = True
        sc.cycles.device = 'GPU'
    except Exception as e:
        print("GPU setup failed", e)
    sc.cycles.samples = 48
    sc.cycles.use_denoising = True
    sc.view_settings.exposure = 1.1
    w = bpy.data.worlds.new("Dusk")
    sc.world = w
    w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.42, 0.44, 0.47, 1)
    bg.inputs[1].default_value = 1.4
    # fog: a big volume box
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 20))
    fog = bpy.context.object
    fog.scale = (300, 300, 60)
    fm = bpy.data.materials.new("Fog")
    fm.use_nodes = True
    nt = fm.node_tree
    nt.nodes.remove(nt.nodes["Principled BSDF"])
    vol = nt.nodes.new("ShaderNodeVolumePrincipled")
    vol.inputs["Density"].default_value = 0.018
    vol.inputs["Color"].default_value = (0.6, 0.62, 0.66, 1)
    nt.links.new(vol.outputs[0], nt.nodes["Material Output"].inputs["Volume"])
    fog.data.materials.append(fm)
    d = (MARK["SUN_B"] - MARK["SUN_A"]).normalized()
    sd = bpy.data.lights.new("Sun", 'SUN')
    sd.energy = 2.4
    sd.color = (1.0, 0.72, 0.45)
    sd.angle = math.radians(2)
    so = bpy.data.objects.new("Sun", sd)
    so.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(so)
    # instances as linked duplicates (preview only; the FBX only carries the prototypes)
    coll = sc.collection
    protos = {}
    for i, name in enumerate(PROTOS):
        protos[i] = bpy.data.objects.get("P_%s_L0" % name)
    for row in INST:
        src = protos[row[0]]
        if src is None:
            continue
        ob = bpy.data.objects.new("i", src.data)
        m = row[4:13]
        M = Matrix(((m[0], m[1], m[2], row[1]), (m[3], m[4], m[5], row[2]), (m[6], m[7], m[8], row[3]), (0, 0, 0, 1)))
        ob.matrix_world = M
        coll.objects.link(ob)
    for ob in bpy.data.objects:
        if ob.name.startswith(("P_", "COL_", "X_")) and ob.type == 'MESH':
            ob.hide_render = True
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 16
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    W_, H_ = 768, 480
    sc.render.resolution_x, sc.render.resolution_y = W_, H_
    tiles = []
    for k, c in enumerate(("CAM_A", "CAM_B", "CAM_C")):
        eye, tgt = MARK[c], MARK[c + "_T"]
        cam.location = eye
        cam.rotation_euler = (tgt - eye).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(os.path.dirname(path), "bigforest_view%d.png" % k)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(p)
        tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(H_, W_, 4))
    out = np.hstack(tiles)
    img = bpy.data.images.new("preview", out.shape[1], out.shape[0])
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


# ====================================================================== main
IMGS = save_textures()
MATS_B = build_materials(IMGS)
markers_misc()
build_ground()
for k, (name, h) in enumerate((("Fir1", 24), ("Fir2", 28), ("Fir3", 31), ("Fir4", 20))):
    make_fir(name, 11 + k * 7, h)
for k in range(3):
    make_giant("Giant%d" % (k + 1), 101 + k * 13, hollow=(k == 2))
for k in range(3):
    make_broad("Broad%d" % (k + 1), 201 + k * 5)
for k in range(3):
    make_snag("Snag%d" % (k + 1), 301 + k * 3)
for k in range(2):
    make_stump("Stump%d" % (k + 1), 401 + k)
for k, (L, r) in enumerate(((7, 0.4), (11, 0.6), (14, 0.85))):
    make_log("Log%d" % (k + 1), 501 + k, L, r, "M_BarkFir" if k < 2 else "M_BarkRed")
make_hollow_log("HollowLog", 601)
make_rootwad("RootWad", 701)
for k in range(6):
    make_rock("Rock%d" % (k + 1), 801 + k * 3, (rnd(0.9, 1.4), rnd(0.8, 1.2), rnd(0.55, 0.9)))
make_rock("Slab1", 851, (3.2, 1.8, 1.1), 3)
make_rock("Slab2", 857, (2.6, 2.2, 1.4), 3)
spawn_area()
cabin()
tower()
bridge()
campsite()
place("HollowLog", 18.0, -14.0, yaw=0.6, sink=0.5)
occupy(18.0, -14.0, 8.0)
scatter()
undergrowth()
light_shafts()
with open(os.path.join(OUT, "BigForest_Instances.json"), "w") as f:
    json.dump({"protos": PROTOS, "items": INST}, f, separators=(",", ":"))
objs = flush(MATS_B)


def export(fname, pick):
    for ob in bpy.data.objects:
        ob.select_set(pick(ob))
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, fname), use_selection=True, object_types={'MESH', 'EMPTY'},
                             use_mesh_modifiers=True, mesh_smooth_type='FACE', apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, add_leaf_bones=False, path_mode='STRIP',
                             colors_type='LINEAR')


export("BigForest.fbx", lambda ob: ob.type in ('MESH', 'EMPTY') and not ob.name.startswith("K_"))
export("BigForest_Undergrowth.fbx", lambda ob: ob.type == 'MESH' and ob.name.startswith("K_"))
tris = {}
for o in bpy.data.objects:
    if o.type == 'MESH':
        key = o.name.split("_")[0]
        tris[key] = tris.get(key, 0) + sum(len(p.vertices) - 2 for p in o.data.polygons)
print("BIGFOREST objects:", len(objs), "tris by kind:", tris, "instances:", len(INST), flush=True)
for name in PROTOS:
    o = bpy.data.objects.get("P_%s_L0" % name)
    o1 = bpy.data.objects.get("P_%s_L1" % name)
    print("  %-10s L0 %6d  L1 %5d" % (name, sum(len(p.vertices) - 2 for p in o.data.polygons) if o else 0,
                                      sum(len(p.vertices) - 2 for p in o1.data.polygons) if o1 else 0))
if PREVIEW:
    preview(PREVIEW)
print("BIGFOREST DONE")
