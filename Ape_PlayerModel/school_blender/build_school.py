"""Horror school map for the gorilla VR game (Blender 5.2, headless):
    blender -b -P build_school.py -- <Unity Assets/Gorilla/School dir> [preview.png]
Writes Textures/T_*.png, School.fbx and School_Materials.json (read by Unity's SchoolSetup).
Blender is Z-up, metres. Hall runs along X; classroom and bathroom are north (+Y) of it."""
import bpy, bmesh, math, os, sys, json, random
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import school_tex as TX

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
PREVIEW = argv[1] if len(argv) > 1 else None
TEXDIR = os.path.join(OUT, "Textures")
os.makedirs(TEXDIR, exist_ok=True)
R = random.Random(1313)
bpy.ops.wm.read_factory_settings(use_empty=True)
UP = Vector((0, 0, 1))
I4 = Matrix.Identity(4)


def T(*v):
    return Matrix.Translation(Vector(v[0] if len(v) == 1 else v))


def Rz(a):
    return Matrix.Rotation(a, 4, 'Z')


def Rx(a):
    return Matrix.Rotation(a, 4, 'X')


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


# ====================================================================== materials
def S(tex=None, color=(1, 1, 1), smooth=0.2, metal=0.0, mode="opaque", emit=None, collide=True, static=True):
    c = list(color) + ([1.0] if len(color) == 3 else [])
    return dict(tex=tex or "", color=c, smooth=smooth, metal=metal, mode=mode,
                emission=list(emit) if emit else [0.0, 0.0, 0.0], collide=collide, isStatic=static)


MATS = {
    "M_FloorHall": S("FloorHall", smooth=0.5), "M_FloorBath": S("FloorBath", smooth=0.55),
    "M_WallHall": S("WallHall", smooth=0.12), "M_WallClass": S("WallClass", smooth=0.1),
    "M_WallBath": S("WallBath", smooth=0.45), "M_Ceiling": S("Ceiling", smooth=0.04),
    "M_WoodLight": S("WoodLight", smooth=0.4), "M_WoodDark": S("WoodDark", smooth=0.35),
    "M_Locker": S("LockerMetal", smooth=0.38, metal=0.3), "M_LockerDoor": S("LockerDoor", smooth=0.38, metal=0.3, collide=False),
    "M_Metal": S("Metal", smooth=0.45, metal=0.6), "M_Radiator": S("Metal", (0.78, 0.74, 0.62), smooth=0.3, metal=0.3),
    "M_Stall": S("Metal", (0.5, 0.58, 0.5), smooth=0.35, metal=0.2), "M_DoorMetal": S("Metal", (0.36, 0.45, 0.4), smooth=0.35, metal=0.4),
    "M_Counter": S("Concrete", (0.95, 0.92, 0.88), smooth=0.5), "M_Chalkboard": S("Chalkboard", smooth=0.08),
    "M_Chalk": S(None, (0.85, 0.85, 0.8), smooth=0.0, collide=False), "M_Cork": S("Cork", smooth=0.0),
    "M_Paper": S("Paper", smooth=0.05, collide=False), "M_Poster": S("Poster", smooth=0.05, collide=False),
    "M_BloodSplat": S("BloodSplat", smooth=0.65, mode="cutout", collide=False),
    "M_BloodSmear": S("BloodSmear", smooth=0.65, mode="cutout", collide=False),
    "M_BloodHand": S("BloodHand", smooth=0.6, mode="cutout", collide=False),
    "M_BloodDrip": S("BloodDrip", smooth=0.65, mode="cutout", collide=False),
    "M_Puddle": S("BloodSplat", (0.25, 0.25, 0.25), smooth=0.95, mode="cutout", collide=False),
    "M_BloodWrite": S(None, (0.3, 0.01, 0.01), smooth=0.55, collide=False), "M_Porcelain": S("Porcelain", smooth=0.8),
    "M_Glass": S(None, (0.05, 0.07, 0.08, 0.3), smooth=0.95, mode="transparent", collide=False, static=False),
    "M_LightOn": S(None, (0.9, 0.9, 0.9), smooth=0.5, emit=(2.2, 2.3, 2.1)), "M_LightOff": S(None, (0.45, 0.46, 0.44), smooth=0.3),
    "M_Plank": S("Plank", smooth=0.05), "M_Plastic": S(None, (0.62, 0.3, 0.1), smooth=0.35),
    "M_Rubber": S(None, (0.04, 0.04, 0.04), smooth=0.15), "M_Black": S(None, (0.02, 0.02, 0.02), smooth=0.2, collide=False),
    "M_ExitBox": S(None, (0.8, 0.8, 0.76), smooth=0.4), "M_ExitText": S(None, (1.0, 0.15, 0.08), emit=(3.0, 0.25, 0.1), collide=False),
    "M_Concrete": S("Concrete", smooth=0.05), "M_Outside": S("Outside", smooth=0.0), "M_Void": S(None, (0.0, 0.0, 0.0), smooth=0.0),
    "M_Chrome": S(None, (0.75, 0.75, 0.75), smooth=0.85, metal=0.9), "M_Rust": S("Rust", smooth=0.25, metal=0.4),
    "M_Fence": S("Fence", smooth=0.4, metal=0.5, mode="cutout"), "M_ClockFace": S("ClockFace", smooth=0.3),
    "M_Bark": S(None, (0.1, 0.085, 0.075), smooth=0.05), "M_BookA": S(None, (0.45, 0.08, 0.06), smooth=0.25),
    "M_BookB": S(None, (0.1, 0.18, 0.4), smooth=0.25), "M_BookC": S(None, (0.15, 0.32, 0.12), smooth=0.25),
    "M_Red": S(None, (0.6, 0.04, 0.03), smooth=0.6, metal=0.2),
}
UVSCALE = {"M_FloorHall": (2.4, 2.4), "M_FloorBath": (1.2, 1.2), "M_WallHall": (4.0, 3.2), "M_WallClass": (4.0, 3.2),
           "M_WallBath": (4.0, 3.2), "M_Ceiling": (4.8, 4.8), "M_Concrete": (2.0, 2.0), "M_Outside": (5.0, 5.0),
           "M_Counter": (1.5, 1.5)}


def save_textures():
    imgs = {}
    for name, (fn, strength) in TX.TEXTURES.items():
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
            nimg = write("T_" + name + "_N", np.dstack([TX.normal_from_height(height, strength), np.ones((h, w))]), False)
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
        if sp["tex"]:
            img, nimg = imgs[sp["tex"]]
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = img
            nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
            if sp["mode"] == "cutout":
                nt.links.new(t.outputs["Alpha"], bsdf.inputs["Alpha"])
            if nimg is not None:
                tn = nt.nodes.new("ShaderNodeTexImage")
                tn.image = nimg
                nm = nt.nodes.new("ShaderNodeNormalMap")
                nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
                nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
        if sp["mode"] == "transparent":
            bsdf.inputs["Alpha"].default_value = col[3]
        e = sp["emission"]
        if max(e) > 0:
            s = max(e)
            bsdf.inputs["Emission Color"].default_value = (e[0] / s, e[1] / s, e[2] / s, 1)
            bsdf.inputs["Emission Strength"].default_value = s * 3
        out[name] = m
    with open(os.path.join(OUT, "School_Materials.json"), "w") as f:
        json.dump({"items": [dict(name=k, **v) for k, v in MATS.items()]}, f, indent=1)
    return out


# ====================================================================== geometry accumulators
ROOM = ["Hall"]
ACC = {}


def room(r):
    ROOM[0] = r


def acc(mat, bevel=False, rm=None):
    key = (rm or ROOM[0], mat, bevel)
    if key not in ACC:
        bm = bmesh.new()
        ACC[key] = (bm, bm.loops.layers.uv.new("UVMap"))
    return ACC[key]


def world_uv(f, uvl, mat):
    su, sv = UVSCALE.get(mat, (1.0, 1.0))
    n = f.normal
    ax = max(range(3), key=lambda i: abs(n[i]))
    for lp in f.loops:
        p = lp.vert.co
        lp[uvl].uv = (p.x / su, p.y / su) if ax == 2 else ((p.y / su, p.z / sv) if ax == 0 else (p.x / su, p.z / sv))


def poly(mat, pts, nrm=None, uvs=None, smooth=False, bevel=False, rm=None):
    bm, uvl = acc(mat, bevel, rm)
    pts = [Vector(p) for p in pts]
    if nrm is not None and (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(Vector(nrm)) < 0:
        pts = pts[::-1]
        uvs = uvs[::-1] if uvs else None
    f = bm.faces.new([bm.verts.new(p) for p in pts])
    f.smooth = smooth
    f.normal_update()
    if uvs:
        for lp, uv in zip(f.loops, uvs):
            lp[uvl].uv = uv
    else:
        world_uv(f, uvl, mat)
    return f


def box(mat, c=None, size=(1, 1, 1), M=None, bevel=True, rm=None):
    bm, uvl = acc(mat, bevel, rm)
    M = M if M is not None else T(c)
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    vs = [bm.verts.new(M @ Vector((sx * hx, sy * hy, sz * hz))) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        f = bm.faces.new([vs[i] for i in q])
        f.smooth = bevel
        f.normal_update()
        world_uv(f, uvl, mat)


def cyl(mat, a, b, r, seg=10, caps=True, smooth=True, r2=None, rm=None):
    bm, uvl = acc(mat, False, rm)
    a, b = Vector(a), Vector(b)
    z = (b - a).normalized()
    x = z.orthogonal().normalized()
    y = z.cross(x)
    r2 = r if r2 is None else r2
    ang = [2 * math.pi * i / seg for i in range(seg)]
    ra = [bm.verts.new(a + (x * math.cos(t) + y * math.sin(t)) * r) for t in ang]
    rb = [bm.verts.new(b + (x * math.cos(t) + y * math.sin(t)) * r2) for t in ang]
    L = (b - a).length
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((ra[i], ra[j], rb[j], rb[i]))
        f.smooth = smooth
        for lp, uv in zip(f.loops, ((i / seg, 0), ((i + 1) / seg, 0), ((i + 1) / seg, L), (i / seg, L))):
            lp[uvl].uv = uv
    if caps:
        for ring in (rb, ra[::-1]):
            f = bm.faces.new(ring)
            f.normal_update()
            world_uv(f, uvl, mat)


def lathe(mat, prof, M=I4, seg=20, smooth=True, rm=None):
    """Revolve profile [(r, z), ...] (bottom to top) around local Z, then transform by M."""
    bm, uvl = acc(mat, False, rm)
    rings = []
    for (r, z) in prof:
        if r < 1e-5:
            v = bm.verts.new(M @ Vector((0, 0, z)))
            rings.append([v] * seg)
        else:
            rings.append([bm.verts.new(M @ Vector((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), z))) for i in range(seg)])
    vacc = 0.0
    for k in range(len(prof) - 1):
        dv = math.hypot(prof[k + 1][0] - prof[k][0], prof[k + 1][1] - prof[k][1])
        for i in range(seg):
            j = (i + 1) % seg
            q = [rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]]
            uvq = [(i / seg, vacc), ((i + 1) / seg, vacc), ((i + 1) / seg, vacc + dv), (i / seg, vacc + dv)]
            keep = [n for n in range(4) if q[n] not in q[:n]]
            if len(keep) < 3:
                continue
            f = bm.faces.new([q[n] for n in keep])
            f.smooth = smooth
            for lp, n in zip(f.loops, keep):
                lp[uvl].uv = uvq[n]
        vacc += dv


def torus(mat, c, U, V, Rr, r, seg=10, rseg=6, rm=None):
    bm, uvl = acc(mat, False, rm)
    c, U, V = Vector(c), Vector(U).normalized(), Vector(V).normalized()
    N = U.cross(V)
    rings = []
    for i in range(seg):
        t = 2 * math.pi * i / seg
        d = U * math.cos(t) + V * math.sin(t)
        rings.append([bm.verts.new(c + d * Rr + (d * math.cos(s) + N * math.sin(s)) * r) for s in (2 * math.pi * k / rseg for k in range(rseg))])
    for i in range(seg):
        for k in range(rseg):
            i2, k2 = (i + 1) % seg, (k + 1) % rseg
            f = bm.faces.new((rings[i][k], rings[i2][k], rings[i2][k2], rings[i][k2]))
            f.smooth = True
            f.normal_update()
            t = 2 * math.pi * (i + 0.5) / seg
            if f.normal.dot(f.calc_center_median() - (c + (U * math.cos(t) + V * math.sin(t)) * Rr)) < 0:
                f.normal_flip()


def decal(mat, c, right, up, w, h, off=0.004, rot=0.0, rm=None):
    right, up = Vector(right).normalized(), Vector(up).normalized()
    n = right.cross(up)
    if rot:
        q = Matrix.Rotation(rot, 3, n)
        right, up = q @ right, q @ up
    c = Vector(c) + n * off
    r, u = right * w / 2, up * h / 2
    poly(mat, [c - r - u, c + r - u, c + r + u, c - r + u], nrm=n, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)], rm=rm)


def floor_decal(mat, x, y, w, h, rot=None, z=0.002):
    a = R.uniform(0, 2 * math.pi) if rot is None else rot
    decal(mat, (x, y, z), (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0), w, h, off=0.0)


def wall_frame(n):
    n = Vector(n)
    return UP.cross(n), UP.copy()


def text(mat, s, origin, right, up, size, jitter=0.15, drips=0, spacing=0.68, rm=None):
    right, up = Vector(right).normalized(), Vector(up).normalized()
    nrm = right.cross(up)
    rot = Matrix((right, up, nrm)).transposed().to_4x4()
    bm, uvl = acc(mat, False, rm)
    x = -spacing * size * (len(s) - 1) / 2
    for ch in s:
        if ch != ' ':
            cu = bpy.data.curves.new("t", 'FONT')
            cu.body = ch
            cu.align_x = 'CENTER'
            cu.align_y = 'CENTER'
            cu.size = size * R.uniform(1 - jitter * 0.5, 1 + jitter * 0.5)
            ob = bpy.data.objects.new("t", cu)
            bpy.context.scene.collection.objects.link(ob)
            dg = bpy.context.evaluated_depsgraph_get()
            me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
            while me.uv_layers:
                me.uv_layers.remove(me.uv_layers[0])
            base = Vector(origin) + right * x + up * (R.uniform(-1, 1) * jitter * 0.12 * size) + nrm * 0.003
            me.transform(T(base) @ rot @ Rz(R.uniform(-1, 1) * jitter * 0.4))
            bm.from_mesh(me)
            bpy.data.objects.remove(ob)
            bpy.data.curves.remove(cu)
            bpy.data.meshes.remove(me)
            for _ in range(drips and R.randint(0, drips)):
                top = Vector(origin) + right * (x + R.uniform(-0.3, 0.3) * size) - up * size * 0.3
                L, wd = R.uniform(0.04, 0.3), R.uniform(0.006, 0.014)
                p = top + nrm * 0.0035
                poly(mat, [p - right * wd / 2, p - right * wd * 0.35 - up * L, p - up * (L + wd * 0.7), p + right * wd * 0.35 - up * L, p + right * wd / 2],
                     nrm=nrm, uvs=[(0, 0)] * 5, rm=rm)
        x += spacing * size


SOLO = []


def solo(name, mat, faces):
    """Separate object (flicker tubes, invisible colliders, probe volumes)."""
    bm = bmesh.new()
    for pts in faces:
        bm.faces.new([bm.verts.new(p) for p in pts])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(MAT[mat])
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    SOLO.append(ob)
    return ob


def solo_box(name, mat, lo, hi):
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    v = [Vector((x, y, z)) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    return solo(name, mat, [[v[i] for i in q] for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))])


MARK = {}


def marker(name, p):
    e = bpy.data.objects.new(name, None)
    e.location = p
    e.empty_display_size = 0.2
    bpy.context.scene.collection.objects.link(e)
    MARK[name] = Vector(p)


# ====================================================================== architecture
def wall(axis, t0, t1, a0, a1, z0, z1, holes=(), neg=None, pos=None, reveal=None):
    """Wall slab. axis 'x' runs along X (thickness y=t0..t1); 'y' runs along Y (thickness x=t0..t1).
    holes: (a0, a1, z0, z1). neg/pos: (material, room) of the face looking toward -/+ thickness, or None."""
    xs = sorted({a0, a1} | {h[0] for h in holes} | {h[1] for h in holes})
    zs = sorted({z0, z1} | {h[2] for h in holes} | {h[3] for h in holes})

    def P(a, t, z):
        return (a, t, z) if axis == 'x' else (t, a, z)
    nn = Vector((0, -1, 0)) if axis == 'x' else Vector((-1, 0, 0))
    for i in range(len(xs) - 1):
        for k in range(len(zs) - 1):
            am, zm = (xs[i] + xs[i + 1]) / 2, (zs[k] + zs[k + 1]) / 2
            if any(h[0] < am < h[1] and h[2] < zm < h[3] for h in holes):
                continue
            A, B, Z0, Z1 = xs[i], xs[i + 1], zs[k], zs[k + 1]
            if neg:
                poly(neg[0], [P(A, t0, Z0), P(B, t0, Z0), P(B, t0, Z1), P(A, t0, Z1)], nrm=nn, rm=neg[1])
            if pos:
                poly(pos[0], [P(A, t1, Z0), P(B, t1, Z0), P(B, t1, Z1), P(A, t1, Z1)], nrm=-nn, rm=pos[1])
    m = reveal or neg or pos
    da = Vector((1, 0, 0)) if axis == 'x' else Vector((0, 1, 0))
    for (ha, hb, hz0, hz1) in holes:
        poly(m[0], [P(ha, t0, hz0), P(ha, t1, hz0), P(ha, t1, hz1), P(ha, t0, hz1)], nrm=da, rm=m[1])
        poly(m[0], [P(hb, t0, hz0), P(hb, t1, hz0), P(hb, t1, hz1), P(hb, t0, hz1)], nrm=-da, rm=m[1])
        poly(m[0], [P(ha, t0, hz1), P(hb, t0, hz1), P(hb, t1, hz1), P(ha, t1, hz1)], nrm=(0, 0, -1), rm=m[1])
        if hz0 > z0 + 1e-4:
            poly(m[0], [P(ha, t0, hz0), P(hb, t0, hz0), P(hb, t1, hz0), P(ha, t1, hz0)], nrm=(0, 0, 1), rm=m[1])
    # solid ends, so a wall that stops (a doorway, where halls meet) never shows a hollow gap
    for a, sgn in ((a0, -1), (a1, 1)):
        poly(m[0], [P(a, t0, z0), P(a, t1, z0), P(a, t1, z1), P(a, t0, z1)], nrm=da * sgn, rm=m[1])


def floor(mat, x0, x1, y0, y1, z=0.0, rm=None):
    poly(mat, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], nrm=(0, 0, 1), rm=rm)


G = 0.6


def ceiling(x0, x1, y0, y1, z, holes=(), fixtures=()):
    skip = set(holes)
    for (xc, yc, *_rest) in fixtures:
        i = round(xc / G)
        skip |= {(i - 1, math.floor(yc / G)), (i, math.floor(yc / G))}
    for i in range(math.floor(x0 / G), math.ceil(x1 / G)):
        for j in range(math.floor(y0 / G), math.ceil(y1 / G)):
            if (i, j) in skip:
                continue
            ax, bx, ay, by = max(x0, i * G), min(x1, (i + 1) * G), max(y0, j * G), min(y1, (j + 1) * G)
            if bx - ax > 1e-4 and by - ay > 1e-4:
                poly("M_Ceiling", [(ax, ay, z), (bx, ay, z), (bx, by, z), (ax, by, z)], nrm=(0, 0, -1))
    for (xc, yc, state, *rest) in fixtures:
        fixture(xc, yc, z, state, rest[0] if rest else None)


LIGHTS_ON, LIGHTS_FLICK = [], []


def fixture(xc, yc, z, state, ident=None):
    hang = state == "hang"
    M = T(xc + 0.6, yc, z) @ Ry(math.radians(-28) if hang else 0) @ T(-0.6, 0, 0)
    box("M_Metal", size=(1.2, 0.6, 0.03), M=M @ T(0, 0, 0.015), bevel=False)
    quad = [M @ Vector(p) for p in ((-0.57, -0.27, -0.004), (0.57, -0.27, -0.004), (0.57, 0.27, -0.004), (-0.57, 0.27, -0.004))]
    down = (M.to_3x3() @ Vector((0, 0, -1))).normalized()
    if state == "flick":
        q = quad if (quad[1] - quad[0]).cross(quad[2] - quad[0]).dot(down) > 0 else quad[::-1]
        solo("FLICK_" + ident, "M_LightOn", [q])
        LIGHTS_FLICK.append((ident, Vector((xc, yc, z - 0.15))))
        marker("LF_" + ident, (xc, yc, z - 0.15))
    else:
        poly("M_LightOn" if state == "on" else "M_LightOff", quad, nrm=down, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
        if state == "on":
            LIGHTS_ON.append((ident, Vector((xc, yc, z - 0.02))))
            marker("LA_" + ident, (xc, yc, z - 0.02))
            marker("LA_" + ident + "_X", (xc + 0.5, yc, z - 0.02))
    if hang:
        end = M @ Vector((-0.6, 0, 0))
        for dy in (-0.2, 0.2):
            cyl("M_Black", (xc - 0.6, yc + dy, z), end + Vector((0, dy, 0)), 0.004, seg=4, caps=False)


def baseboard(axis, t, a0, a1, side, gaps=(), mat="M_Rubber", h=0.1, d=0.012, z=0.0):
    cuts = sorted(gaps)
    segs, s = [], a0
    for g0, g1 in cuts:
        if g0 > s:
            segs.append((s, g0))
        s = max(s, g1)
    if a1 > s:
        segs.append((s, a1))
    for s0, s1 in segs:
        c = (s0 + s1) / 2
        L = s1 - s0
        if axis == 'x':
            box(mat, (c, t + side * d / 2, z + h / 2), (L, d, h), bevel=False)
        else:
            box(mat, (t + side * d / 2, c, z + h / 2), (d, L, h), bevel=False)


def casing(axis, t, a0, a1, top, side, mat="M_WoodDark"):
    """Door casing on the wall face at t (side = +1/-1 direction it sticks out)."""
    w, d = 0.07, 0.025
    if axis == 'x':
        box(mat, (a0 - w / 2, t + side * d / 2, top / 2), (w, d, top + w))
        box(mat, (a1 + w / 2, t + side * d / 2, top / 2), (w, d, top + w))
        box(mat, ((a0 + a1) / 2, t + side * d / 2, top + w / 2), (a1 - a0 + 2 * w, d, w))


def door(hinge, width, height, yaw, open_deg, mat="M_WoodDark", window=False, rm=None):
    M = T(hinge) @ Rz(yaw + math.radians(open_deg))
    box(mat, size=(width, 0.045, height), M=M @ T(width / 2, 0, height / 2), rm=rm)
    for sgn in (-1, 1):
        cyl("M_Chrome", M @ Vector((width - 0.08, sgn * 0.0225, 1.0)), M @ Vector((width - 0.08, sgn * 0.07, 1.0)), 0.012, seg=8, rm=rm)
        cyl("M_Chrome", M @ Vector((width - 0.08, sgn * 0.07, 1.0)), M @ Vector((width - 0.2, sgn * 0.07, 1.0)), 0.01, seg=8, rm=rm)
        if window:
            n = (M.to_3x3() @ Vector((0, sgn, 0))).normalized()
            c = M @ Vector((width / 2, sgn * 0.0235, 1.6))
            r, u = (M.to_3x3() @ Vector((1, 0, 0))).normalized(), Vector((0, 0, 1))
            pts = [c - r * 0.18 - u * 0.3, c + r * 0.18 - u * 0.3, c + r * 0.18 + u * 0.3, c - r * 0.18 + u * 0.3]
            poly("M_Void", pts, nrm=n, uvs=[(0, 0)] * 4, rm=rm)
            poly("M_Glass", [p + n * 0.002 for p in pts], nrm=n, uvs=[(0, 0)] * 4, rm=rm)


def window(axis, t0, t1, a0, a1, z0, z1, inward, kind="intact"):
    """Window in a wall hole: frame, mullions, glass; 'broken' leaves shards, 'boarded' nails planks over it."""
    tm = (t0 + t1) / 2

    def P(a, t, z):
        return Vector((a, t, z)) if axis == 'x' else Vector((t, a, z))
    fw, fd = 0.05, 0.06
    am = (a0 + a1) / 2
    for (a, z, la, lz) in ((a0 + fw / 2, (z0 + z1) / 2, fw, z1 - z0), (a1 - fw / 2, (z0 + z1) / 2, fw, z1 - z0),
                           (am, z0 + fw / 2, a1 - a0, fw), (am, z1 - fw / 2, a1 - a0, fw),
                           (am, (z0 + z1) / 2, 0.035, z1 - z0), (am, z0 + (z1 - z0) * 0.62, a1 - a0, 0.035)):
        size = (la, fd, lz) if axis == 'x' else (fd, la, lz)
        box("M_Metal", P(a, tm, z), size)
    n = Vector(inward)
    zs = (z0 + fw, z0 + (z1 - z0) * 0.62 - 0.0175, z0 + (z1 - z0) * 0.62 + 0.0175, z1 - fw)
    panes = [(a0 + fw, am - 0.0175, zs[0], zs[1]), (am + 0.0175, a1 - fw, zs[0], zs[1]),
             (a0 + fw, am - 0.0175, zs[2], zs[3]), (am + 0.0175, a1 - fw, zs[2], zs[3])]
    for k, (pa, pb, pz0, pz1) in enumerate(panes):
        if kind == "broken" and k in (0, 3):
            cx, cz = (pa + pb) / 2 + R.uniform(-0.05, 0.05), (pz0 + pz1) / 2 + R.uniform(-0.05, 0.05)
            corners = [(pa, pz0), (pb, pz0), (pb, pz1), (pa, pz1)]
            for c in range(4):
                (ua, va), (ub, vb) = corners[c], corners[(c + 1) % 4]
                f = R.uniform(0.25, 0.6)
                mid = (ua + (ub - ua) * R.uniform(0.3, 0.7), va + (vb - va) * R.uniform(0.3, 0.7))
                tip = (ua + (cx - ua) * f, va + (cz - va) * f)
                poly("M_Glass", [P(ua, tm, va), P(mid[0], tm, mid[1]), P(tip[0], tm, tip[1])], nrm=n, uvs=[(0, 0)] * 3)
            continue
        poly("M_Glass", [P(pa, tm, pz0), P(pb, tm, pz0), P(pb, tm, pz1), P(pa, tm, pz1)], nrm=n, uvs=[(0, 0)] * 4)
    if kind == "broken":
        for _ in range(9):
            a = R.uniform(a0, a1)
            t = tm + n.dot(Vector((0, 1, 0)) if axis == 'x' else Vector((1, 0, 0))) * R.uniform(0.2, 0.9)
            p = P(a, t, 0.003)
            s = R.uniform(0.03, 0.09)
            poly("M_Glass", [p, p + Vector((s, R.uniform(-s, s), 0)), p + Vector((R.uniform(-s, s), s, 0))], nrm=(0, 0, 1), uvs=[(0, 0)] * 3)
    if kind in ("broken", "boarded"):
        right, up = wall_frame(n)
        c = P(am, tm, (z0 + z1) / 2) + n * 0.09
        for k in range(4):
            ang = R.uniform(-0.35, 0.35)
            dz = (k - 1.5) * (z1 - z0) / 4.2
            rot = Matrix.Rotation(ang, 3, n)
            M = Matrix.Translation(c + up * dz) @ Matrix((rot @ right, rot @ up, n)).transposed().to_4x4()
            box("M_Plank", size=(a1 - a0 + 0.35, 0.14, 0.03), M=M)
            for s in (-1, 1):
                box("M_Rust", M=M @ T(s * (a1 - a0 + 0.2) / 2, 0, 0.02), size=(0.012, 0.012, 0.012), bevel=False)


# ====================================================================== props
def lockers(x0, n, yw, open_doors, missing=()):
    w, d, h = 0.38, 0.45, 1.85
    box("M_Locker", ((x0 + x0 + n * w) / 2, yw + d / 2, 0.05), (n * w, d - 0.04, 0.1))
    box("M_Locker", ((x0 + x0 + n * w) / 2, yw + d / 2 - 0.01, 1.975), (n * w + 0.02, d + 0.02, 0.05))
    for i in range(n):
        xc = x0 + (i + 0.5) * w
        box("M_Locker", (xc, yw + d / 2, 0.1 + h / 2), (w - 0.006, d, h))
        a = open_doors.get(i, 0.0)
        if i in missing:
            M = T(xc + R.uniform(-0.3, 0.3), yw + d + 0.45, 0.012) @ Rz(R.uniform(-0.4, 0.4)) @ Rx(-math.pi / 2)
            M = M @ T(-0.17, 0, 0)
        else:
            M = T(xc - 0.17, yw + d, 0.13) @ Rz(math.radians(a))
        box("M_Locker", size=(0.34, 0.02, 1.72), M=M @ T(0.17, 0.01, 0.86))
        poly("M_LockerDoor", [M @ Vector(p) for p in ((0.003, 0.0205, 0.003), (0.337, 0.0205, 0.003), (0.337, 0.0205, 1.717), (0.003, 0.0205, 1.717))],
             nrm=M.to_3x3() @ Vector((0, 1, 0)), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
        box("M_Chrome", size=(0.03, 0.02, 0.1), M=M @ T(0.29, 0.03, 0.86))
        if a > 0 or i in missing:
            poly("M_Void", [(xc - 0.17, yw + d + 0.001, 0.14), (xc + 0.17, yw + d + 0.001, 0.14), (xc + 0.17, yw + d + 0.001, 1.9), (xc - 0.17, yw + d + 0.001, 1.9)],
                 nrm=(0, 1, 0), uvs=[(0, 0)] * 4)
            box("M_Locker", (xc, yw + d - 0.2, 1.62), (0.33, 0.38, 0.015), bevel=False)
            if R.random() < 0.6:
                box(R.choice(["M_BookA", "M_BookB", "M_BookC"]), (xc, yw + d - 0.15, 0.2), (0.24, 0.18, 0.04))


def desk(c, yaw, fallen=False):
    M = (T(Vector(c) + Vector((0, 0, 0.3))) @ Rz(yaw) @ Rx(math.pi / 2)) if fallen else (T(c) @ Rz(yaw))
    box("M_WoodLight", size=(0.45, 0.6, 0.03), M=M @ T(0, 0, 0.735))
    for sx in (-1, 1):
        for sy in (-1, 1):
            cyl("M_Metal", M @ Vector((sx * 0.19, sy * 0.26, 0)), M @ Vector((sx * 0.19, sy * 0.26, 0.72)), 0.013, seg=6)
    box("M_Metal", size=(0.34, 0.5, 0.09), M=M @ T(0.03, 0, 0.62))


def chair(c, yaw, fallen=False, mat="M_Plastic"):
    M = (T(Vector(c) + Vector((0, 0, 0.2))) @ Rz(yaw) @ Ry(math.pi / 2)) if fallen else (T(c) @ Rz(yaw))
    box(mat, size=(0.38, 0.38, 0.025), M=M @ T(0, 0, 0.44))
    box(mat, size=(0.025, 0.38, 0.26), M=M @ T(0.2, 0, 0.7) @ Ry(-0.12))
    for sx in (-1, 1):
        for sy in (-1, 1):
            cyl("M_Metal", M @ Vector((sx * 0.16, sy * 0.16, 0)), M @ Vector((sx * 0.16, sy * 0.16, 0.43)), 0.011, seg=6)
    for sy in (-1, 1):
        cyl("M_Metal", M @ Vector((0.17, sy * 0.16, 0.44)), M @ Vector((0.22, sy * 0.16, 0.82)), 0.01, seg=6)


def books(c, yaw, count):
    x = -count * 0.025
    for k in range(count):
        h, d = R.uniform(0.18, 0.26), R.uniform(0.13, 0.18)
        w = R.uniform(0.025, 0.05)
        box(R.choice(["M_BookA", "M_BookB", "M_BookC"]), size=(w, d, h), M=T(c) @ Rz(yaw) @ T(x + w / 2, 0, h / 2) @ Ry(R.uniform(-0.08, 0.08)))
        x += w + 0.003


def poster(c, right, up, missing=True):
    right, up = Vector(right).normalized(), Vector(up).normalized()
    n = right.cross(up)
    decal("M_Poster", c, right, up, 0.42, 0.6, off=0.003, rot=R.uniform(-0.05, 0.05))
    if missing:
        text("M_Black", "MISSING", Vector(c) + up * 0.21 + n * 0.001, right, up, 0.06, jitter=0.0, spacing=0.72)
        text("M_Black", "HAVE YOU SEEN ME?", Vector(c) - up * 0.21 + n * 0.001, right, up, 0.022, jitter=0.0, spacing=0.72)


def toilet(c, yaw):
    M = T(c) @ Rz(yaw)
    lathe("M_Porcelain", [(0, 0), (0.13, 0), (0.12, 0.2), (0.16, 0.3), (0.2, 0.38), (0.2, 0.4), (0.16, 0.41), (0.14, 0.36), (0.07, 0.26), (0, 0.25)],
          M @ Matrix.Diagonal((1.25, 1, 1, 1)), seg=18)
    lathe("M_Porcelain", [(0.14, 0.41), (0.2, 0.41), (0.205, 0.425), (0.14, 0.425), (0.14, 0.41)], M @ Matrix.Diagonal((1.25, 1, 1, 1)), seg=18)
    box("M_Porcelain", size=(0.18, 0.44, 0.38), M=M @ T(-0.33, 0, 0.62))
    box("M_Porcelain", size=(0.2, 0.46, 0.03), M=M @ T(-0.33, 0, 0.825))


def vessel_sink(c):
    lathe("M_Porcelain", [(0, 0), (0.08, 0), (0.17, 0.06), (0.2, 0.14), (0.19, 0.15), (0.16, 0.07), (0.07, 0.02), (0, 0.02)], T(c), seg=20)


def dead_tree(base, height, seed):
    rng = random.Random(seed)

    def branch(p, d, L, r, depth):
        q = p + d * L
        cyl("M_Bark", p, q, r, seg=6, caps=False, r2=r * 0.62)
        if depth == 0:
            return
        for _ in range(rng.randint(2, 3)):
            nd = (d + Vector((rng.uniform(-0.9, 0.9), rng.uniform(-0.9, 0.9), rng.uniform(-0.1, 0.6)))).normalized()
            branch(q, nd, L * rng.uniform(0.5, 0.75), r * 0.62, depth - 1)
    branch(Vector(base) - Vector((0, 0, 0.1)), Vector((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), 1)).normalized(), height * 0.42, height * 0.035, 3)


def fence(x0, x1, y):
    n = max(1, round((x1 - x0) / 2.5))
    for k in range(n + 1):
        x = x0 + (x1 - x0) * k / n
        cyl("M_Metal", (x, y, -0.03), (x, y, 2.1), 0.03, seg=6)
    cyl("M_Metal", (x0, y, 2.05), (x1, y, 2.05), 0.02, seg=6, caps=False)
    for side in (1, -1):
        pts = [(x0, y, 0.0), (x1, y, 0.0), (x1, y, 2.05), (x0, y, 2.05)]
        poly("M_Fence", pts, nrm=(0, side, 0), uvs=[(0, 0), ((x1 - x0) / 1.0, 0), ((x1 - x0) / 1.0, 2.05), (0, 2.05)])


def radiator(c, length=1.4):
    fins = int(length / 0.06)
    for i in range(fins):
        box("M_Radiator", (c[0] - length / 2 + (i + 0.5) * 0.06, c[1], 0.45), (0.035, 0.16, 0.6))
    for z in (0.17, 0.73):
        cyl("M_Radiator", (c[0] - length / 2, c[1], z), (c[0] + length / 2, c[1], z), 0.03, seg=8)
    for s in (-1, 1):
        cyl("M_Radiator", (c[0] + s * length * 0.45, c[1], 0), (c[0] + s * length * 0.45, c[1], 0.15), 0.025, seg=6)


def trash_can(c, fallen=False):
    M = (T(Vector(c) + Vector((0, 0, 0.2))) @ Rz(R.uniform(0, 6)) @ Ry(math.pi / 2)) if fallen else T(c)
    lathe("M_Metal", [(0, 0.005), (0.16, 0.005), (0.19, 0.6), (0.2, 0.62), (0.185, 0.62), (0.15, 0.03), (0, 0.03)], M, seg=16)


def clock(c, right, up):
    right, up = Vector(right).normalized(), Vector(up).normalized()
    n = right.cross(up)
    c = Vector(c)
    seg = 24
    rim = [c + (right * math.cos(2 * math.pi * i / seg) + up * math.sin(2 * math.pi * i / seg)) * 0.18 + n * 0.03 for i in range(seg)]
    bm, uvl = acc("M_ClockFace")
    cv = bm.verts.new(c + n * 0.03)
    vs = [bm.verts.new(p) for p in rim]
    for i in range(seg):
        f = bm.faces.new((cv, vs[i], vs[(i + 1) % seg]))
        if f.normal_update() or f.normal.dot(n) < 0:
            f.normal_flip()
        for lp in f.loops:
            d = lp.vert.co - c
            lp[uvl].uv = (0.5 + d.dot(right) / 0.36, 0.5 + d.dot(up) / 0.36)
    lathe("M_Black", [(0.18, 0.0), (0.2, 0.0), (0.2, 0.045), (0.18, 0.045)], Matrix((right, up, n)).transposed().to_4x4().copy() if False else T(c) @ Matrix((right, up, n)).transposed().to_4x4(), seg=24)
    for ang, L, w in ((math.radians(-106.5), 0.1, 0.012), (math.radians(-198), 0.15, 0.007)):
        d = right * math.sin(-ang) + up * math.cos(-ang)
        d = (right * math.sin(ang) * -1 + up * math.cos(ang))
        p0, p1 = c + n * 0.034, c + n * 0.034 + d * L
        side = d.cross(n) * w / 2
        poly("M_Black", [p0 - side, p0 + side, p1 + side * 0.4, p1 - side * 0.4], nrm=n, uvs=[(0, 0)] * 4)


# ====================================================================== the school
def build():
    # ------------------------------------------------------------ hall
    room("Hall")
    floor("M_FloorHall", -13.0, 13.0, -1.75, 1.75)
    floor("M_FloorHall", -4.6, -3.6, 1.75, 1.95)
    floor("M_FloorBath", 1.8, 2.8, 1.75, 1.95, rm="Bath")
    floor("M_Concrete", -13.2, -13.0, -1.0, 1.0)
    ceiling(-13.0, 13.0, -1.75, 1.75, 3.0, holes={(-15, -2), (7, 1), (10, 0), (10, -1), (-20, -1)},
            fixtures=[(-10.8, 0.3, "on", "H1"), (-6.6, 0.3, "flick", "Hall"), (-2.4, 0.3, "off"), (2.4, 0.3, "on", "H2"),
                      (7.2, 0.3, "hang"), (11.4, 0.3, "on", "H3")])
    M = T(-11.4, -0.6, 3.0) @ Ry(math.radians(-62))                                   # ceiling tile hanging by one edge
    poly("M_Ceiling", [M @ Vector(p) for p in ((-0.6, 0, 0), (0, 0, 0), (0, 0.6, 0), (-0.6, 0.6, 0))], nrm=M.to_3x3() @ Vector((0, 0, -1)))
    poly("M_Ceiling", [M @ Vector(p) for p in ((-0.6, 0, 0.012), (0, 0, 0.012), (0, 0.6, 0.012), (-0.6, 0.6, 0.012))], nrm=M.to_3x3() @ Vector((0, 0, 1)))
    hallw, out = ("M_WallHall", "Hall"), ("M_Concrete", "Out")
    wall('x', -1.95, -1.75, -13.2, 13.2, 0, 3.6, holes=[(2.6, 4.4, 1.0, 2.5), (5.6, 7.4, 1.0, 2.5), (8.6, 10.4, 1.0, 2.5)], neg=out, pos=hallw, reveal=hallw)
    wall('x', 1.75, 1.95, -13.2, -11.8, 0, 3.6, neg=hallw, pos=out)
    wall('x', 1.75, 1.95, -11.8, -2.6, 0, 3.6, holes=[(-4.6, -3.6, 0, 2.2)], neg=hallw, pos=("M_WallClass", "Class"), reveal=("M_WoodDark", "Hall"))
    wall('x', 1.75, 1.95, -2.6, 1.2, 0, 3.6, neg=hallw, pos=out)
    wall('x', 1.75, 1.95, 1.2, 7.0, 0, 3.6, holes=[(1.8, 2.8, 0, 2.2)], neg=hallw, pos=("M_WallBath", "Bath"), reveal=("M_WoodDark", "Hall"))
    wall('x', 1.75, 1.95, 7.0, 13.2, 0, 3.6, neg=hallw, pos=("M_WallClass", "Lib"))
    wall('y', -13.2, -13.0, -1.95, 1.95, 0, 3.6, holes=[(-1.0, 1.0, 0, 2.4)], neg=("M_Concrete", "Stair"), pos=hallw, reveal=("M_Concrete", "Stair"))
    floor("M_FloorHall", 13.0, 13.2, -1.75, 1.75)                                    # opens into the east hall
    baseboard('x', -1.75, -13.0, 13.0, 1)
    baseboard('x', 1.75, -13.0, 13.0, -1, gaps=[(-4.67, -3.53), (1.73, 2.87)])
    for t, side, gaps in ((-1.75, 1, [(2.6, 4.4), (5.6, 7.4), (8.6, 10.4)]), (1.75, -1, [(-4.67, -3.53), (-1.6, -0.6), (1.73, 2.87), (9.55, 10.55)])):
        baseboard('x', t, -13.0, 13.0, side, gaps=gaps, mat="M_WoodDark", h=0.05, d=0.02, z=0.98)
    casing('x', 1.75, -4.6, -3.6, 2.2, -1)
    casing('x', 1.75, 1.8, 2.8, 2.2, -1)
    door((-4.58, 1.85, 0.0), 0.96, 2.18, 0.0, 78, window=True)
    door((1.82, 1.85, 0.0), 0.96, 2.18, 0.0, 33)
    door((-1.55, 1.72, 0.0), 0.9, 2.15, 0.0, 0)                                      # janitor (shut)
    casing('x', 1.75, -1.55, -0.65, 2.15, -1)
    door((9.62, 1.72, 0.0), 0.9, 2.15, 0.0, 0, window=True)                          # room 104 (shut)
    casing('x', 1.75, 9.62, 10.52, 2.15, -1)
    r, u = wall_frame((0, -1, 0))
    for txt, x, z, s in (("103", -3.3, 1.65, 0.07), ("BOYS", 3.25, 1.62, 0.07), ("JANITOR", -1.1, 2.33, 0.06), ("104", 10.8, 1.65, 0.07)):
        box("M_Chrome", (x, 1.745, z), (len(txt) * s * 0.75 + 0.06, 0.008, s * 1.6), bevel=False)
        text("M_Black", txt, (x, 1.74, z), r, u, s, jitter=0.0)
    lockers(-11.2, 30, -1.75, {3: 95, 11: 70, 12: 110, 19: 40, 26: 85}, missing={22})
    box("M_Cork", (-8.7, 1.738, 1.6), (2.2, 0.025, 0.9))
    for x in (-9.85, -7.55):
        box("M_WoodDark", (x, 1.73, 1.6), (0.05, 0.04, 1.0))
    for z in (1.13, 2.07):
        box("M_WoodDark", (-8.7, 1.73, z), (2.35, 0.04, 0.05))
    for k in range(7):
        decal("M_Paper", (-9.55 + k * 0.29 + R.uniform(-0.04, 0.04), 1.72, 1.6 + R.uniform(-0.25, 0.25)), r, u, 0.2, 0.26, off=0.0, rot=R.uniform(-0.15, 0.15))
    poster((-6.3, 1.75, 1.5), r, u)
    poster((5.2, 1.75, 1.55), r, u)
    rs, us = wall_frame((0, 1, 0))
    poster((-2.3, -1.2785, 1.45), rs, us)
    box("M_Metal", (-2.6, 1.6, 0.9), (0.45, 0.3, 0.22))                               # water fountain
    lathe("M_Chrome", [(0, 0), (0.12, 0.0), (0.16, 0.05), (0.15, 0.055), (0.11, 0.01), (0, 0.01)], T(-2.6, 1.55, 1.01), seg=16)
    cyl("M_Chrome", (-2.6, 1.68, 1.02), (-2.6, 1.62, 1.08), 0.01, seg=6)
    box("M_Metal", (0.3, 1.72, 1.3), (0.4, 0.06, 0.75))                               # extinguisher cabinet
    cyl("M_Red", (0.3, 1.66, 1.0), (0.3, 1.66, 1.5), 0.07, seg=12)
    poly("M_Glass", [(0.12, 1.685, 0.95), (0.48, 1.685, 0.95), (0.48, 1.685, 1.65), (0.12, 1.685, 1.65)], nrm=(0, -1, 0), uvs=[(0, 0)] * 4)
    for x in (3.5, 6.5, 9.5):
        radiator((x, -1.62))
    window('x', -1.95, -1.75, 2.6, 4.4, 1.0, 2.5, (0, 1, 0), "intact")
    window('x', -1.95, -1.75, 5.6, 7.4, 1.0, 2.5, (0, 1, 0), "broken")
    window('x', -1.95, -1.75, 8.6, 10.4, 1.0, 2.5, (0, 1, 0), "intact")
    trash_can((5.0, 1.2, 0), fallen=True)
    # (the chained exit moved to the far end of the new east hall, see build_wing)
    # barricade in front of the stairwell
    for k in range(4):
        desk((R.uniform(-12.7, -12.0), R.uniform(-1.0, 1.0), R.choice([0.0, 0.0, 0.35])), R.uniform(0, 6), fallen=R.random() < 0.6)
    for k in range(5):
        chair((R.uniform(-12.8, -11.8), R.uniform(-1.3, 1.3), R.choice([0.0, 0.0, 0.5])), R.uniform(0, 6), fallen=R.random() < 0.5)
    rw, uw = wall_frame((1, 0, 0))
    for k in range(5):
        ang = R.uniform(-0.45, 0.45)
        rot = Matrix.Rotation(ang, 3, Vector((1, 0, 0)))
        M = T(-12.97, R.uniform(-0.3, 0.3), 0.4 + k * 0.42) @ Matrix((rot @ rw, rot @ uw, Vector((1, 0, 0)))).transposed().to_4x4()
        box("M_Plank", size=(2.5, 0.15, 0.03), M=M)
    for k in range(10):
        box(R.choice(["M_Ceiling", "M_Concrete"]), (R.uniform(-12.8, -10.5), R.uniform(-1.6, 1.6), 0.02),
            (R.uniform(0.1, 0.45), R.uniform(0.1, 0.45), R.uniform(0.015, 0.06)))
    box("M_Metal", (0, -0.9, 3.3), (26.0, 0.6, 0.35), bevel=False)                     # duct above the ceiling
    cyl("M_Rust", (-13.0, 1.2, 3.42), (13.0, 1.2, 3.42), 0.06, seg=8)
    cyl("M_Rust", (-13.0, 1.45, 3.4), (13.0, 1.45, 3.4), 0.035, seg=8)
    # blood + papers in the hall
    floor_decal("M_BloodSplat", -7.3, -0.5, 1.1, 1.1)
    floor_decal("M_BloodSplat", -6.6, -1.2, 0.5, 0.5)
    for k in range(7):
        a, b = Vector((-7.0, -0.4)), Vector((1.9, 1.35))
        p = a + (b - a) * (k + 0.5) / 7
        d = (b - a).normalized()
        floor_decal("M_BloodSmear", p.x, p.y, 1.4, 0.45, rot=math.atan2(d.y, d.x) + math.pi + R.uniform(-0.1, 0.1), z=0.0025 + k * 0.0001)
    decal("M_BloodHand", (1.68, 1.75 - 0.03, 1.25), r, u, 0.22, 0.22, rot=0.3)
    decal("M_BloodHand", (3.1, 1.75, 0.95), r, u, 0.22, 0.22, rot=-0.5)
    decal("M_BloodSplat", (-7.6, -1.2785, 1.2), rs, us, 0.8, 0.8)
    decal("M_BloodDrip", (-7.6, -1.2785, 1.0), rs, us, 0.6, 0.9)
    decal("M_BloodHand", (-5.5, -1.2785, 1.35), rs, us, 0.22, 0.22, rot=0.2)
    for k in range(18):
        floor_decal("M_Paper", R.uniform(-11.5, 12.0), R.uniform(-1.2, 1.5), 0.21, 0.28, z=0.003 + k * 0.0001)
    floor_decal("M_Puddle", 9.5, 0.4, 1.4, 1.0)

    # ------------------------------------------------------------ classroom
    room("Class")
    floor("M_FloorHall", -11.8, -2.6, 1.95, 10.2)
    ceiling(-11.8, -2.6, 1.95, 10.2, 3.0, holes={(-12, 15), (-17, 14)},
            fixtures=[(-9.6, 4.5, "on", "C1"), (-5.4, 4.5, "flick", "Class"), (-9.6, 7.5, "off"), (-5.4, 7.5, "off")])
    clw = ("M_WallClass", "Class")
    wall('y', -12.0, -11.8, 1.75, 10.4, 0, 3.6, neg=out, pos=clw)
    wall('x', 10.2, 10.4, -12.0, -2.4, 0, 3.6, holes=[(-11.0, -9.2, 0.9, 2.5), (-8.0, -6.2, 0.9, 2.5), (-5.0, -3.2, 0.9, 2.5)], neg=clw, pos=out, reveal=clw)
    wall('y', -2.6, -2.4, 1.75, 10.4, 0, 3.6, neg=clw, pos=out)
    baseboard('y', -11.8, 1.95, 10.2, 1)
    baseboard('y', -2.6, 1.95, 10.2, -1)
    baseboard('x', 10.2, -11.8, -2.6, -1)
    baseboard('x', 1.95, -11.8, -2.6, 1, gaps=[(-4.67, -3.53)])
    window('x', 10.2, 10.4, -11.0, -9.2, 0.9, 2.5, (0, -1, 0), "intact")
    window('x', 10.2, 10.4, -8.0, -6.2, 0.9, 2.5, (0, -1, 0), "broken")
    window('x', 10.2, 10.4, -5.0, -3.2, 0.9, 2.5, (0, -1, 0), "intact")
    rw, uw = wall_frame((1, 0, 0))
    yb, zb, wb, hb = 6.0, 1.5, 4.2, 1.2                                                  # chalkboard
    poly("M_Chalkboard", [(-11.78, yb - wb / 2, zb - hb / 2), (-11.78, yb + wb / 2, zb - hb / 2), (-11.78, yb + wb / 2, zb + hb / 2), (-11.78, yb - wb / 2, zb + hb / 2)],
         nrm=(1, 0, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for (y, z, ly, lz) in ((yb - wb / 2 - 0.03, zb, 0.06, hb + 0.12), (yb + wb / 2 + 0.03, zb, 0.06, hb + 0.12),
                           (yb, zb + hb / 2 + 0.03, wb + 0.12, 0.06), (yb, zb - hb / 2 - 0.03, wb + 0.12, 0.06)):
        box("M_WoodDark", (-11.77, y, z), (0.04, ly, lz))
    box("M_WoodDark", (-11.72, yb, zb - hb / 2 - 0.05), (0.08, wb, 0.025))
    for k in range(4):
        box("M_Chalk", (-11.7, yb - 1.2 + k * 0.5, zb - hb / 2 - 0.03), (0.012, 0.07, 0.012), bevel=False)
    text("M_Chalk", "HE IS STILL HERE", (-11.775, yb - 0.4, zb + 0.38), rw, uw, 0.11, jitter=0.25)
    text("M_Chalk", "RUN", (-11.775, yb - 0.9, zb - 0.05), rw, uw, 0.36, jitter=0.3)
    text("M_Chalk", "DONT LOOK BEHIND YOU", (-11.775, yb + 0.25, zb - 0.38), rw, uw, 0.075, jitter=0.25)
    for g in range(5):                                                               # tally marks
        for k in range(5):
            y0 = yb + 0.75 + g * 0.24 + k * 0.035
            if k < 4:
                box("M_Chalk", (-11.776, y0, zb + 0.05), (0.002, 0.008, 0.16), bevel=False)
            else:
                box("M_Chalk", size=(0.002, 0.008, 0.2), M=T(-11.776, y0 - 0.07, zb + 0.05) @ Rx(1.0), bevel=False)
    clock((-11.8, yb, 2.55), rw, uw)
    teach = (-10.3, 3.4)
    Mt = T(teach[0], teach[1], 0)
    box("M_WoodDark", size=(0.8, 1.6, 0.04), M=Mt @ T(0, 0, 0.76))
    for s in (-1, 1):
        box("M_WoodDark", size=(0.7, 0.42, 0.72), M=Mt @ T(0, s * 0.58, 0.37))
        for k in range(3):
            box("M_WoodDark", size=(0.02, 0.38, 0.2), M=Mt @ T(-0.36, s * 0.58, 0.13 + k * 0.23))
            box("M_Chrome", size=(0.02, 0.12, 0.02), M=Mt @ T(-0.38, s * 0.58, 0.18 + k * 0.23))
    box("M_WoodDark", size=(0.03, 0.75, 0.5), M=Mt @ T(0.33, 0, 0.5))
    chair((-10.95, 3.4, 0), math.pi, mat="M_Rubber")
    books((-10.3, 2.95, 0.78), 0.3, 5)
    decal("M_Paper", (-10.25, 3.6, 0.781), (0, 1, 0), (-1, 0, 0), 0.21, 0.28, off=0.0, rot=0.3)
    decal("M_Paper", (-10.35, 3.85, 0.782), (0, 1, 0), (-1, 0, 0), 0.21, 0.28, off=0.0, rot=-0.4)
    lathe("M_Plastic", [(0, 0), (0.035, 0.005), (0.04, 0.05), (0.035, 0.09), (0, 0.095)], T(-10.15, 3.95, 0.78), seg=12)    # mug
    lathe("M_BookA", [(0, 0), (0.03, 0.01), (0.04, 0.04), (0.03, 0.07), (0.0, 0.075)], T(-10.45, 4.0, 0.78), seg=12)       # rotten apple
    for i, x in enumerate((-8.6, -7.1, -5.6, -4.1)):
        for j, y in enumerate((3.4, 5.0, 6.6, 8.2)):
            jx, jy, jr = R.uniform(-0.08, 0.08), R.uniform(-0.08, 0.08), R.uniform(-0.12, 0.12)
            if (i, j) == (3, 3):
                jr, jx = 0.6, 0.15
            desk((x + jx, y + jy, 0), jr, fallen=(i, j) == (1, 2))
            if (i, j) in ((0, 3), (3, 1)):
                continue
            chair((x + jx + 0.48, y + jy + R.uniform(-0.05, 0.05), 0), jr + R.uniform(-0.2, 0.2), fallen=(i, j) == (2, 0))
    box("M_WoodDark", (-7.2, 9.93, 0.41), (8.6, 0.5, 0.82))                              # cabinet under the windows
    box("M_WoodLight", (-7.2, 9.91, 0.835), (8.7, 0.58, 0.03))
    for k in range(9):
        box("M_Black", (-11.2 + k * 1.0, 9.675, 0.41), (0.01, 0.005, 0.75), bevel=False)
    books((-11.0, 9.93, 0.85), 0.0, 9)
    books((-6.2, 9.93, 0.85), 0.0, 6)
    lathe("M_BookB", [(0, 0), (0.12, 0.03), (0.16, 0.16), (0.12, 0.29), (0, 0.32)], T(-3.6, 9.93, 0.98), seg=16)          # globe
    cyl("M_Metal", (-3.6, 9.93, 0.85), (-3.6, 9.93, 0.98), 0.015, seg=6)
    lathe("M_Metal", [(0, 0), (0.09, 0), (0.08, 0.02), (0, 0.02)], T(-3.6, 9.93, 0.85), seg=12)
    re, ue = wall_frame((-1, 0, 0))
    box("M_Cork", (-2.615, 5.9, 1.6), (0.025, 3.4, 1.0))
    for z in (1.08, 2.12):
        box("M_WoodDark", (-2.63, 5.9, z), (0.04, 3.5, 0.05))
    for k in range(9):
        decal("M_Paper", (-2.6, 4.4 + k * 0.37 + R.uniform(-0.05, 0.05), 1.6 + R.uniform(-0.25, 0.25)), re, ue, 0.21, 0.28, off=0.031, rot=R.uniform(-0.2, 0.2))
    poster((-2.63, 7.2, 1.5), re, ue)
    text("M_BloodWrite", "HELP US", (-2.6, 5.9, 0.62), re, ue, 0.16, jitter=0.35, drips=2)
    trash_can((-11.2, 2.4, 0))
    for k in range(14):
        floor_decal("M_Paper", R.uniform(-11.2, -3.0), R.uniform(2.3, 9.5), 0.21, 0.28, z=0.003 + k * 0.0001)
    for k in range(5):
        a, b = Vector((-4.1, 2.2)), Vector((-6.4, 6.3))
        p = a + (b - a) * (k + 0.5) / 5
        d = (b - a).normalized()
        floor_decal("M_BloodSmear", p.x, p.y, 1.3, 0.4, rot=math.atan2(d.y, d.x) + R.uniform(-0.15, 0.15), z=0.0025 + k * 0.0001)
    floor_decal("M_BloodSplat", -6.4, 6.4, 1.2, 1.2)
    floor_decal("M_BloodSplat", -10.0, 3.0, 0.6, 0.6)
    rn, un = wall_frame((0, -1, 0))
    decal("M_BloodHand", (-10.5, 10.28, 1.6), rn, un, 0.2, 0.2, off=-0.02, rot=0.2)
    decal("M_BloodHand", (-10.2, 10.28, 1.75), rn, un, 0.2, 0.2, off=-0.02, rot=-0.3)

    # ------------------------------------------------------------ bathroom
    room("Bath")
    floor("M_FloorBath", 1.2, 7.0, 1.95, 7.3)
    ceiling(1.2, 7.0, 1.95, 7.3, 2.9, holes={(9, 11)}, fixtures=[(4.2, 3.9, "flick", "Bath"), (4.2, 6.3, "off")])
    bw = ("M_WallBath", "Bath")
    wall('y', 1.0, 1.2, 1.75, 7.5, 0, 3.6, neg=out, pos=bw)
    wall('y', 7.0, 7.2, 1.75, 7.5, 0, 3.6, neg=bw, pos=out)
    wall('x', 7.3, 7.5, 1.0, 7.2, 0, 3.6, neg=bw, pos=out)
    stalls = ((3.1, 4.05), (4.05, 5.0), (5.0, 5.95))
    for y in (3.1, 4.05, 5.0, 5.95):
        box("M_Stall", (1.925, y, 1.05), (1.45, 0.03, 1.8))
    for k, (y0, y1) in enumerate(stalls):
        for (ya, yb2) in ((y0, y0 + 0.175), (y1 - 0.175, y1)):
            box("M_Stall", (2.65, (ya + yb2) / 2, 1.0), (0.03, yb2 - ya, 2.0))
        yc = (y0 + y1) / 2
        ang = (0, 70, 25)[k]
        M = T(2.65, y0 + 0.175, 0.25) @ Rz(math.pi / 2 + math.radians(ang)) @ (Rx(math.radians(12)) if k == 2 else I4)
        box("M_Stall", size=(0.6, 0.025, 1.65), M=M @ T(0.3, 0, 0.825))
        toilet((1.55, yc, 0), 0.0)
        cyl("M_Chrome", (1.2, yc + 0.32, 0.7), (1.3, yc + 0.32, 0.7), 0.015, seg=8)
    cyl("M_Chrome", (2.66, 3.1, 2.0), (2.66, 5.95, 2.0), 0.02, seg=8)
    rb, ub = wall_frame((1, 0, 0))
    decal("M_BloodHand", (2.69, 3.4, 1.3), (0, 1, 0), (0, 0, 1), 0.2, 0.2, off=0.0, rot=0.4)
    box("M_Counter", (6.72, 4.5, 0.84), (0.56, 3.1, 0.05))
    box("M_Counter", (6.45, 4.5, 0.6), (0.03, 3.1, 0.45))
    for y in (3.6, 4.5, 5.4):
        vessel_sink((6.72, y, 0.865))
        cyl("M_Chrome", (6.96, y, 0.865), (6.96, y, 1.08), 0.015, seg=8)
        cyl("M_Chrome", (6.96, y, 1.07), (6.82, y, 1.05), 0.012, seg=8)
        cyl("M_Chrome", (6.72, y, 0.82), (6.72, y, 0.35), 0.02, seg=8)
        cyl("M_Chrome", (6.72, y, 0.35), (7.0, y, 0.35), 0.02, seg=8)
    re, ue = wall_frame((-1, 0, 0))
    for (y, z, ly, lz) in ((3.25, 1.65, 0.04, 1.04), (5.75, 1.65, 0.04, 1.04), (4.5, 2.15, 2.54, 0.04), (4.5, 1.15, 2.54, 0.04)):
        box("M_Chrome", (6.985, y, z), (0.03, ly, lz))
    marker("MIRROR", (6.99, 4.5, 1.65))
    marker("MIRROR_N", (5.99, 4.5, 1.65))
    text("M_BloodWrite", "BEHIND YOU", (6.997, 4.5, 2.45), re, ue, 0.17, jitter=0.3, drips=3)
    decal("M_BloodHand", (6.995, 5.95, 1.5), re, ue, 0.2, 0.2, off=0.0, rot=-0.3)
    box("M_Metal", (6.9, 6.5, 1.35), (0.2, 0.3, 0.4))
    trash_can((6.75, 6.6, 0))
    rn2, un2 = wall_frame((0, -1, 0))
    for x in (4.6, 5.5):
        box("M_Porcelain", (x, 7.15, 0.85), (0.36, 0.3, 0.62))
        poly("M_Void", [(x - 0.13, 6.995, 0.65), (x + 0.13, 6.995, 0.65), (x + 0.13, 6.995, 1.05), (x - 0.13, 6.995, 1.05)], nrm=(0, -1, 0), uvs=[(0, 0)] * 4)
        cyl("M_Chrome", (x, 7.28, 1.16), (x, 7.28, 1.5), 0.015, seg=8)
    floor_decal("M_Puddle", 6.2, 4.4, 1.5, 1.1)
    floor_decal("M_BloodSplat", 2.4, 5.4, 1.0, 1.0)
    for k in range(4):
        a, b = Vector((2.3, 2.2)), Vector((2.5, 5.3))
        p = a + (b - a) * (k + 0.5) / 4
        floor_decal("M_BloodSmear", p.x, p.y, 1.0, 0.38, rot=math.atan2(b.y - a.y, b.x - a.x) + math.pi, z=0.0025 + k * 0.0001)
    for k in range(6):
        floor_decal("M_Paper", R.uniform(3.0, 6.3), R.uniform(2.3, 6.8), 0.18, 0.22, z=0.003 + k * 0.0001)

    # ------------------------------------------------------------ stairwell behind the barricade
    room("Stair")
    st = ("M_Concrete", "Stair")
    floor("M_Concrete", -14.0, -13.2, -1.2, 1.2)
    wall('x', -1.4, -1.2, -16.4, -13.2, -1.8, 3.6, neg=out, pos=st)
    wall('x', 1.2, 1.4, -16.4, -13.2, -1.8, 3.6, neg=st, pos=out)
    wall('y', -16.4, -16.2, -1.4, 1.4, -1.8, 3.6, neg=out, pos=st)
    for k in range(8):
        z = -0.18 * (k + 1)
        box("M_Concrete", (-14.125 - 0.25 * k, 0, (z - 1.8) / 2), (0.25, 2.4, z + 1.8), bevel=False)
    floor("M_Void", -16.2, -16.0, -1.2, 1.2, z=-1.44)

    # ------------------------------------------------------------ outside + roof
    room("Out")
    floor("M_Outside", -34, 46, -52, 30, z=-0.03)
    for (x, y0, y1, x1) in ((-13.2, -1.95, 1.95, 13.2), (-12.0, 1.95, 10.4, -2.4), (1.0, 1.95, 7.5, 7.2), (-16.4, -1.4, 1.4, -13.2)):
        box("M_Concrete", ((x + x1) / 2, (y0 + y1) / 2, 3.7), (x1 - x, y1 - y0, 0.2), bevel=False)
    for p, h, s in (((-9.5, 14.0, 0), 7.5, 1), ((-4.5, 17.5, 0), 9.0, 2), ((-13.5, 19.0, 0), 8.0, 3), ((-1.5, 13.6, 0), 6.0, 4),
                    ((-7.0, 22.0, 0), 10.0, 5), ((4.5, -6.5, 0), 7.0, 6), ((10.5, -9.5, 0), 8.5, 7), ((1.0, -11.5, 0), 6.5, 8)):
        dead_tree(p, h, s)
    fence(-17.0, 3.0, 12.5)
    fence(-5.5, 6.0, -8.0)

    # ------------------------------------------------------------ markers
    marker("SPAWN", (-10.2, 0.25, 0.0))
    marker("SPAWN_LOOK", (-6.0, 0.25, 0.0))
    marker("NPC", (-7.4, -0.55, 0.0))
    marker("NPC_LOOK", (-10.2, 0.0, 0.0))
    marker("MOON_A", (-20.0, 40.0, 35.0))
    marker("PC", (-11.05, 1.05, 0.0))
    marker("PC_FACE", (-11.05, 0.05, 0.0))
    marker("AXE_1", (-8.7, -0.95, 0.0))
    marker("AXE_2", (-9.2, 3.0, 0.0))
    marker("AXE_3", (5.6, 3.3, 0.0))
    for k, (eye, tgt) in enumerate((((-9.0, 0.9, 1.5), (5.0, -0.5, 1.0)), ((14.95, 12.6, 1.6), (14.95, -10.0, 1.2)), ((-4.6, -25.2, 1.8), (12.0, -36.0, 0.9)))):
        marker("CAM_%s" % "ABC"[k], eye)
        marker("CAM_%s_T" % "ABC"[k], tgt)
    marker("MOON_B", (-7.0, 6.0, 0.0))
    for name, lo, hi in (("VOL_Hall", (-13.0, -1.75, 0.0), (13.0, 1.75, 3.0)), ("VOL_Class", (-11.8, 1.95, 0.0), (-2.6, 10.2, 3.0)),
                         ("VOL_Bath", (1.2, 1.95, 0.0), (7.0, 7.3, 2.9))):
        solo_box(name, "M_Void", lo, hi)
    for i, (lo, hi) in enumerate((((2.6, -1.95, 1.0), (4.4, -1.75, 2.5)), ((5.6, -1.95, 1.0), (7.4, -1.75, 2.5)), ((8.6, -1.95, 1.0), (10.4, -1.75, 2.5)),
                                  ((-11.0, 10.2, 0.9), (-9.2, 10.4, 2.5)), ((-8.0, 10.2, 0.9), (-6.2, 10.4, 2.5)), ((-5.0, 10.2, 0.9), (-3.2, 10.4, 2.5)),
                                  ((-13.25, -1.0, 0.0), (-12.95, 1.0, 2.4)))):
        solo_box("COL_%d" % i, "M_Void", lo, hi)


def flush():
    for (rm, mat, bev), (bm, uvl) in ACC.items():
        if not bm.faces:
            continue
        name = "S_%s_%s%s" % (rm, mat, "_b" if bev else "")
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        me.materials.append(MAT[mat])
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        if bev:
            md = ob.modifiers.new("Bevel", 'BEVEL')
            md.width = 0.005
            md.segments = 1
            md.limit_method = 'ANGLE'
            md.angle_limit = math.radians(40)
            md.harden_normals = True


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
    sc.cycles.samples = 64
    sc.cycles.use_denoising = True
    sc.view_settings.exposure = 0.8
    w = bpy.data.worlds.new("Night")
    sc.world = w
    try:
        w.use_nodes = True
        w.node_tree.nodes["Background"].inputs[0].default_value = (0.004, 0.005, 0.011, 1)
    except Exception:
        w.color = (0.004, 0.005, 0.011)

    def light(name, kind, p, energy, color, rot=None, **kw):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        for k, v in kw.items():
            setattr(ld, k, v)
        ob = bpy.data.objects.new(name, ld)
        ob.location = p
        if rot is not None:
            ob.rotation_euler = rot
        sc.collection.objects.link(ob)
    for ident, p in LIGHTS_ON:
        light("A" + ident, 'AREA', p, 70, (0.85, 1.0, 0.9), shape='RECTANGLE', size=1.1, size_y=0.5)
    for ident, p in LIGHTS_FLICK:
        light("F" + ident, 'POINT', p, 45, (0.85, 0.95, 1.0))
    light("Exit", 'POINT', MARK["LX_Exit"], 12, (1.0, 0.1, 0.05))
    d = (MARK["MOON_B"] - MARK["MOON_A"]).normalized()
    light("Moon", 'SUN', MARK["MOON_A"], 0.35, (0.6, 0.7, 1.0), rot=d.to_track_quat('-Z', 'Y').to_euler())
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 15
    cd.clip_start = 0.05
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 768, 480
    tiles = []
    for k, (eye, tgt) in enumerate(((MARK["CAM_" + c], MARK["CAM_" + c + "_T"]) for c in "ABC")):
        cam.location = eye
        cam.rotation_euler = (Vector(tgt) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(os.path.dirname(path), "view%d.png" % k)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(p)
        tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(480, 768, 4))
    out = np.hstack(tiles)
    img = bpy.data.images.new("preview", out.shape[1], out.shape[0])
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


# ====================================================================== the new wing (3x the school)
def casing_y(t, a0, a1, top, side, mat="M_WoodDark"):
    """Door casing on a wall that runs along Y (face at x = t, sticking out toward side)."""
    w, d = 0.07, 0.025
    box(mat, (t + side * d / 2, a0 - w / 2, top / 2), (d, w, top + w))
    box(mat, (t + side * d / 2, a1 + w / 2, top / 2), (d, w, top + w))
    box(mat, (t + side * d / 2, (a0 + a1) / 2, top + w / 2), (d, a1 - a0 + 2 * w, w))


def shelf(c, yaw, length=1.8, height=2.1, fallen=False):
    M = (T(Vector(c) + Vector((0, 0, 0.18))) @ Rz(yaw) @ Rx(math.radians(-84))) if fallen else (T(c) @ Rz(yaw))
    d = 0.36
    for k in range(5):
        z = 0.04 + k * (height - 0.08) / 4
        box("M_WoodDark", size=(length, d, 0.025), M=M @ T(0, 0, z))
        if k < 4 and not fallen:
            x = -length / 2 + 0.04
            while x < length / 2 - 0.08:
                w, h = R.uniform(0.025, 0.06), R.uniform(0.2, 0.31)
                if R.random() < 0.85:
                    box(R.choice(["M_BookA", "M_BookB", "M_BookC"]), size=(w, d * 0.8, h),
                        M=M @ T(x + w / 2, 0, z + 0.0125 + h / 2) @ Ry(R.uniform(-0.07, 0.07)), bevel=False)
                x += w + 0.004
    for s in (-1, 1):
        box("M_WoodDark", size=(0.03, d, height), M=M @ T(s * length / 2, 0, height / 2))
    box("M_WoodDark", size=(length, 0.02, height), M=M @ T(0, d / 2, height / 2))
    if fallen:
        for _ in range(26):
            p = Vector(c) + Vector((R.uniform(-1.4, 1.4), R.uniform(-1.2, 1.2), 0))
            box(R.choice(["M_BookA", "M_BookB", "M_BookC"]), size=(0.17, 0.24, 0.04), M=T(p.x, p.y, 0.02) @ Rz(R.uniform(0, 6.3)), bevel=False)


def cafe_table(c, yaw, fallen=False):
    M = (T(Vector(c) + Vector((0, 0, 0.38))) @ Rz(yaw) @ Rx(math.pi / 2)) if fallen else (T(c) @ Rz(yaw))
    box("M_WoodLight", size=(2.8, 0.75, 0.04), M=M @ T(0, 0, 0.74))
    for sx in (-1.25, 1.25):
        box("M_Metal", size=(0.06, 0.55, 0.7), M=M @ T(sx, 0, 0.37))
    for sy in (-0.62, 0.62):
        box("M_Plastic", size=(2.8, 0.3, 0.04), M=M @ T(0, sy, 0.45))
        for sx in (-1.2, 1.2):
            box("M_Metal", size=(0.04, 0.26, 0.43), M=M @ T(sx, sy, 0.22))


def cot(c, yaw):
    M = T(c) @ Rz(yaw)
    box("M_Porcelain", size=(1.9, 0.8, 0.12), M=M @ T(0, 0, 0.62))
    box("M_Metal", size=(1.95, 0.82, 0.03), M=M @ T(0, 0, 0.55))
    for sx in (-0.92, 0.92):
        for sy in (-0.37, 0.37):
            cyl("M_Chrome", M @ Vector((sx, sy, 0)), M @ Vector((sx, sy, 0.56)), 0.015, seg=6)
    box("M_Chrome", size=(0.03, 0.82, 0.45), M=M @ T(-0.97, 0, 0.8))


def build_wing():
    """East hall (north-south, 40 m) from the old exit, a south hall with lockers, two more classrooms around a
    courtyard, a big cafeteria, a library, the principal's office and the nurse's room. The chained exit is
    now at the far north end of the east hall."""
    out = ("M_Concrete", "Out")
    hb, hc = ("M_WallHall", "HallB"), ("M_WallHall", "HallC")
    lib, off, nur, cafe = ("M_WallClass", "Lib"), ("M_WallClass", "Office"), ("M_WallBath", "Nurse"), ("M_WallBath", "Cafe")
    c5, c6 = ("M_WallClass", "C105"), ("M_WallClass", "C106")
    win = (1.0, 2.5)

    # ------------------------------------------------------------ east hall (B)
    room("HallB")
    floor("M_FloorHall", 13.0, 16.7, -24.0, 14.0)
    ceiling(13.0, 16.7, -24.0, 14.0, 3.0, holes={(25, 6), (26, -12), (24, -30)},
            fixtures=[(14.95, 11.4, "on", "B1"), (14.95, 7.2, "off"), (14.95, 3.0, "on", "B2"), (14.95, -1.2, "flick", "HallB"),
                      (14.95, -5.4, "off"), (14.95, -9.6, "hang"), (14.95, -13.8, "on", "B3"), (14.95, -18.0, "off"), (14.95, -22.2, "on", "B4")])
    wall('y', 13.0, 13.2, 1.95, 14.2, 0, 3.6, holes=[(7.6, 8.6, 0, 2.2)], neg=lib, pos=hb, reveal=("M_WoodDark", "HallB"))
    wall('y', 13.0, 13.2, -12.1, -1.95, 0, 3.6, holes=[(-10.5, -8.5) + win, (-6.5, -4.5) + win], neg=out, pos=hb, reveal=hb)
    wall('y', 13.0, 13.2, -20.3, -12.1, 0, 3.6, neg=c6, pos=hb)
    wall('y', 16.7, 16.9, -24.2, -12.2, 0, 3.6, holes=[(-20.5, -18.5) + win, (-16.5, -14.5) + win], neg=hb, pos=out, reveal=hb)
    wall('y', 16.7, 16.9, -12.2, -3.8, 0, 3.6, holes=[(-6.5, -5.5, 0, 2.2)], neg=hb, pos=nur, reveal=("M_WoodDark", "HallB"))
    wall('y', 16.7, 16.9, -3.8, 2.8, 0, 3.6, neg=hb, pos=out)
    wall('y', 16.7, 16.9, 2.8, 10.2, 0, 3.6, holes=[(4.0, 5.0, 0, 2.2)], neg=hb, pos=off, reveal=("M_WoodDark", "HallB"))
    wall('y', 16.7, 16.9, 10.2, 14.2, 0, 3.6, holes=[(11.2, 13.0) + win], neg=hb, pos=out, reveal=hb)
    wall('x', 14.0, 14.2, 13.0, 16.9, 0, 3.6, neg=hb, pos=out)
    for (y0, y1) in ((-24.0, -20.5), (-12.1, -1.95), (1.95, 7.6), (8.6, 14.0)):
        baseboard('y', 13.2, y0, y1, 1)
    baseboard('y', 16.7, -24.0, 14.0, -1, gaps=[(-6.57, -5.43), (3.93, 5.07)])
    for (y0, y1) in ((-12.1, -10.5), (-8.5, -6.5), (-4.5, -1.95)):
        baseboard('y', 13.2, y0, y1, 1, mat="M_WoodDark", h=0.05, d=0.02, z=0.98)
    casing_y(13.2, 7.6, 8.6, 2.2, 1)
    casing_y(16.7, -6.5, -5.5, 2.2, -1)
    casing_y(16.7, 4.0, 5.0, 2.2, -1)
    door((13.1, 7.62, 0.0), 0.96, 2.18, math.pi / 2, -60, window=True)
    door((16.8, -6.48, 0.0), 0.96, 2.18, math.pi / 2, 110)
    door((16.8, 4.02, 0.0), 0.96, 2.18, math.pi / 2, 0, window=True)
    window('y', 13.0, 13.2, -10.5, -8.5, 1.0, 2.5, (1, 0, 0), "intact")
    window('y', 13.0, 13.2, -6.5, -4.5, 1.0, 2.5, (1, 0, 0), "broken")
    window('y', 16.7, 16.9, -20.5, -18.5, 1.0, 2.5, (-1, 0, 0), "boarded")
    window('y', 16.7, 16.9, -16.5, -14.5, 1.0, 2.5, (-1, 0, 0), "intact")
    window('y', 16.7, 16.9, 11.2, 13.0, 1.0, 2.5, (-1, 0, 0), "broken")
    rw, uw = wall_frame((1, 0, 0))
    re, ue = wall_frame((-1, 0, 0))
    for txt, y, z, s, frame_n, x in (("LIBRARY", 8.1, 2.33, 0.06, (1, 0, 0), 13.205), ("NURSE", -6.0, 2.33, 0.06, (-1, 0, 0), 16.695),
                                     ("PRINCIPAL", 4.5, 2.33, 0.05, (-1, 0, 0), 16.695)):
        r_, u_ = wall_frame(frame_n)
        box("M_Chrome", (x + frame_n[0] * 0.003, y, z), (0.008, len(txt) * s * 0.75 + 0.06, s * 1.6), bevel=False)
        text("M_Black", txt, (x + frame_n[0] * 0.006, y, z), r_, u_, s, jitter=0.0)
    # trophy case where the old hall comes in
    box("M_WoodDark", (16.45, -0.5, 0.45), (0.45, 4.0, 0.9))
    box("M_WoodDark", (16.45, -0.5, 2.25), (0.45, 4.0, 0.06))
    for y in (-2.5, 1.5):
        box("M_WoodDark", (16.45, y, 1.6), (0.45, 0.05, 1.3))
    poly("M_Glass", [(16.22, -2.47, 0.92), (16.22, 1.47, 0.92), (16.22, 1.47, 2.22), (16.22, -2.47, 2.22)], nrm=(-1, 0, 0), uvs=[(0, 0)] * 4)
    for k in range(7):
        y = -2.1 + k * 0.55
        lathe("M_Chrome", [(0, 0), (0.06, 0), (0.05, 0.03), (0.02, 0.06), (0.02, 0.14), (0.08, 0.2), (0.09, 0.3), (0, 0.3)], T(16.5, y, 0.9), seg=12)
    box("M_Glass", (16.45, -0.5, 1.55), (0.4, 3.9, 0.012), bevel=False)
    text("M_BloodWrite", "HE TOOK THEM ALL", (16.68, -0.5, 2.6), re, ue, 0.14, jitter=0.3, drips=2)
    poster((13.22, 11.0, 1.5), rw, uw)
    poster((16.68, -9.0, 1.5), re, ue)
    box("M_Cork", (13.215, -16.0, 1.6), (0.025, 2.4, 0.9))
    for k in range(6):
        decal("M_Paper", (13.235, -16.9 + k * 0.36, 1.6 + R.uniform(-0.25, 0.25)), rw, uw, 0.21, 0.28, off=0.0, rot=R.uniform(-0.2, 0.2))
    for y in (-14.5, 6.0):                                            # benches
        box("M_WoodLight", (13.45, y, 0.45), (0.4, 1.6, 0.05))
        for dy in (-0.7, 0.7):
            box("M_Metal", (13.45, y + dy, 0.22), (0.35, 0.05, 0.44))
    trash_can((16.3, -13.0, 0), fallen=True)
    trash_can((13.5, 2.6, 0))
    for k in range(12):
        box(R.choice(["M_Ceiling", "M_Concrete"]), (R.uniform(13.5, 16.3), R.uniform(-14.0, -6.0), 0.02),
            (R.uniform(0.1, 0.45), R.uniform(0.1, 0.45), R.uniform(0.015, 0.05)))
    for k in range(9):                                                # something was dragged into the nurse's room
        a, b = Vector((14.2, -18.0)), Vector((16.4, -6.0))
        p = a + (b - a) * (k + 0.5) / 9
        d = (b - a).normalized()
        floor_decal("M_BloodSmear", p.x, p.y, 1.4, 0.45, rot=math.atan2(d.y, d.x) + R.uniform(-0.12, 0.12), z=0.0025 + k * 0.0001)
    floor_decal("M_BloodSplat", 14.2, -18.4, 1.3, 1.3)
    decal("M_BloodHand", (16.68, -7.0, 1.2), re, ue, 0.22, 0.22, rot=0.4)
    decal("M_BloodHand", (16.68, -6.9, 0.9), re, ue, 0.22, 0.22, rot=-0.2)
    for k in range(16):
        floor_decal("M_Paper", R.uniform(13.4, 16.4), R.uniform(-23.0, 13.0), 0.21, 0.28, z=0.003 + k * 0.0001)
    floor_decal("M_Puddle", 15.2, 9.0, 1.2, 1.6)
    box("M_Metal", (14.95, -6.0, 3.3), (0.6, 38.0, 0.35), bevel=False)
    # the exit, chained shut, now at the far end
    for s in (-1, 1):
        box("M_DoorMetal", (14.95 + s * 0.46, 13.975, 1.15), (0.9, 0.05, 2.3))
        cyl("M_Chrome", (14.95 + s * 0.08, 13.93, 1.05), (14.95 + s * 0.8, 13.93, 1.05), 0.022, seg=8)
        for xx in (0.08, 0.8):
            cyl("M_Chrome", (14.95 + s * xx, 13.95, 1.05), (14.95 + s * xx, 13.93, 1.05), 0.03, seg=8)
    box("M_DoorMetal", (14.95, 13.99, 2.33), (1.9, 0.03, 0.06))
    for k in range(13):
        x = 14.95 - 0.42 + k * 0.07
        z = 1.05 - 0.09 * math.sin(math.pi * k / 12)
        torus("M_Rust", (x, 13.9, z), (1, 0, 0), (0, 0, 1) if k % 2 else (0, 1, 0), 0.035, 0.008)
    box("M_Rust", (14.95, 13.89, 0.88), (0.07, 0.04, 0.09))
    rn, un = wall_frame((0, -1, 0))
    box("M_ExitBox", (14.95, 13.94, 2.62), (0.55, 0.08, 0.22))
    text("M_ExitText", "EXIT", (14.95, 13.895, 2.62), rn, un, 0.13, jitter=0.0, spacing=0.75)
    marker("LX_Exit", (14.95, 13.6, 2.55))
    text("M_BloodWrite", "NO WAY OUT", (14.95, 13.948, 1.6), rn, un, 0.2, jitter=0.25, drips=2)

    # ------------------------------------------------------------ south hall (C) with lockers
    room("HallC")
    floor("M_FloorHall", -6.0, 13.0, -24.0, -20.5)
    ceiling(-6.0, 13.0, -24.0, -20.5, 3.0, holes={(2, -38), (11, -37)},
            fixtures=[(-3.6, -22.25, "on", "C1"), (0.6, -22.25, "off"), (4.8, -22.25, "on", "C2"), (9.0, -22.25, "hang")])
    wall('x', -20.5, -20.3, -6.2, 3.5, 0, 3.6, holes=[(-2.2, -1.2, 0, 2.2)], neg=hc, pos=c5, reveal=("M_WoodDark", "HallC"))
    wall('x', -20.5, -20.3, 3.5, 13.2, 0, 3.6, holes=[(7.8, 8.8, 0, 2.2)], neg=hc, pos=c6, reveal=("M_WoodDark", "HallC"))
    wall('x', -24.2, -24.0, -6.2, 16.9, 0, 3.6, holes=[(1.0, 3.0, 0, 2.4), (9.0, 11.0, 0, 2.4)], neg=cafe, pos=hc, reveal=hc)
    wall('y', -6.2, -6.0, -24.2, -20.3, 0, 3.6, holes=[(-23.2, -21.4, 1.0, 2.4)], neg=out, pos=hc, reveal=hc)
    window('y', -6.2, -6.0, -23.2, -21.4, 1.0, 2.4, (1, 0, 0), "boarded")
    baseboard('x', -20.5, -6.0, 13.0, -1, gaps=[(-2.27, -1.13), (7.73, 8.87)])
    baseboard('x', -24.0, -6.0, 16.7, 1, gaps=[(1.0, 3.0), (9.0, 11.0)])
    casing('x', -20.5, -2.2, -1.2, 2.2, -1)
    casing('x', -20.5, 7.8, 8.8, 2.2, -1)
    door((-2.18, -20.4, 0.0), 0.96, 2.18, 0.0, -75, window=True)
    door((7.82, -20.4, 0.0), 0.96, 2.18, 0.0, 0, window=True)
    for x0, x1 in ((1.0, 3.0), (9.0, 11.0)):                          # cafeteria double doors, one hanging open
        door((x0, -24.1, 0.0), 0.98, 2.3, 0.0, 80 if x0 < 5 else 0, mat="M_DoorMetal", window=True)
        door((x1, -24.1, 0.0), 0.98, 2.3, math.pi, -95 if x0 < 5 else 0, mat="M_DoorMetal", window=True)
    lockers(-5.6, 16, -24.0, {2: 100, 9: 60, 13: 85}, missing={6})
    lockers(3.3, 14, -24.0, {4: 95, 10: 40}, missing={12})
    lockers(11.3, 4, -24.0, {1: 70})
    rn, un = wall_frame((0, -1, 0))
    rs, us = wall_frame((0, 1, 0))
    for txt, x, s in (("105", -0.9, 0.07), ("106", 9.1, 0.07)):
        box("M_Chrome", (x, -20.505, 1.65), (len(txt) * s * 0.75 + 0.06, 0.008, s * 1.6), bevel=False)
        text("M_Black", txt, (x, -20.51, 1.65), rn, un, s, jitter=0.0)
    poster((-4.0, -20.53, 1.5), rn, un)
    poster((5.5, -20.53, 1.5), rn, un)
    text("M_BloodWrite", "LUNCH IS OVER", (6.0, -23.53, 2.25), rs, us, 0.15, jitter=0.3, drips=2)
    for k in range(12):
        floor_decal("M_Paper", R.uniform(-5.5, 12.5), R.uniform(-23.4, -20.9), 0.21, 0.28, z=0.003 + k * 0.0001)
    floor_decal("M_BloodSplat", 2.0, -22.5, 1.0, 1.0)

    # ------------------------------------------------------------ classroom 105
    room("C105")
    floor("M_FloorHall", -6.0, 3.4, -20.3, -12.3)
    ceiling(-6.0, 3.4, -20.3, -12.3, 3.0, holes={(-3, -32)},
            fixtures=[(-3.6, -17.4, "on", "D1"), (0.8, -17.4, "off"), (-3.6, -14.7, "off"), (0.8, -14.7, "on", "D2")])
    wall('y', -6.2, -6.0, -20.5, -12.1, 0, 3.6, holes=[(-19.0, -17.2, 0.9, 2.5), (-15.0, -13.2, 0.9, 2.5)], neg=out, pos=c5, reveal=c5)
    wall('x', -12.3, -12.1, -6.2, 3.5, 0, 3.6, holes=[(-4.6, -2.8, 0.9, 2.5), (-0.8, 1.0, 0.9, 2.5)], neg=c5, pos=out, reveal=c5)
    wall('y', 3.4, 3.6, -20.3, -12.3, 0, 3.6, neg=c5, pos=c6)
    window('y', -6.2, -6.0, -19.0, -17.2, 0.9, 2.5, (1, 0, 0), "intact")
    window('y', -6.2, -6.0, -15.0, -13.2, 0.9, 2.5, (1, 0, 0), "broken")
    window('x', -12.3, -12.1, -4.6, -2.8, 0.9, 2.5, (0, -1, 0), "intact")
    window('x', -12.3, -12.1, -0.8, 1.0, 0.9, 2.5, (0, -1, 0), "intact")
    re, ue = wall_frame((-1, 0, 0))
    yb, zb, wb, hb_ = -16.3, 1.5, 4.0, 1.2
    poly("M_Chalkboard", [(3.38, yb + wb / 2, zb - hb_ / 2), (3.38, yb - wb / 2, zb - hb_ / 2), (3.38, yb - wb / 2, zb + hb_ / 2), (3.38, yb + wb / 2, zb + hb_ / 2)],
         nrm=(-1, 0, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    box("M_WoodDark", (3.33, yb, zb - hb_ / 2 - 0.05), (0.08, wb, 0.025))
    text("M_Chalk", "WHERE IS EVERYONE", (3.375, yb, zb + 0.3), re, ue, 0.12, jitter=0.25)
    text("M_Chalk", "HIDE", (3.375, yb + 0.9, zb - 0.2), re, ue, 0.3, jitter=0.3)
    for i, x in enumerate((-4.4, -2.9, -1.4, 0.1)):
        for j, y in enumerate((-14.0, -15.6, -17.2)):
            jr = R.uniform(-0.15, 0.15)
            desk((x + R.uniform(-0.1, 0.1), y + R.uniform(-0.1, 0.1), 0), math.pi + jr, fallen=(i, j) in ((2, 1), (0, 2)))
            if (i, j) != (3, 0):
                chair((x - 0.48, y, 0), math.pi + jr + R.uniform(-0.3, 0.3), fallen=(i, j) == (1, 1))
    box("M_WoodDark", (2.3, -19.3, 0.76), (1.4, 0.8, 0.04))
    box("M_WoodDark", (2.3, -19.3, 0.37), (1.3, 0.7, 0.72))
    books((2.0, -19.3, 0.78), 0.0, 6)
    clock((3.38, -14.0, 2.55), re, ue)
    trash_can((-5.5, -19.8, 0))
    floor_decal("M_BloodSplat", -1.0, -16.0, 1.4, 1.4)
    for k in range(10):
        floor_decal("M_Paper", R.uniform(-5.5, 2.8), R.uniform(-19.8, -12.8), 0.21, 0.28, z=0.003 + k * 0.0001)

    # ------------------------------------------------------------ classroom 106 (barricaded)
    room("C106")
    floor("M_FloorHall", 3.6, 13.0, -20.3, -12.3)
    ceiling(3.6, 13.0, -20.3, -12.3, 3.0, holes={(14, -31), (15, -31), (16, -26)},
            fixtures=[(6.0, -17.4, "off"), (10.4, -17.4, "on", "E1"), (6.0, -14.7, "hang"), (10.4, -14.7, "off")])
    wall('x', -12.3, -12.1, 3.5, 13.2, 0, 3.6, holes=[(5.0, 6.8, 0.9, 2.5), (9.0, 10.8, 0.9, 2.5)], neg=c6, pos=out, reveal=c6)
    window('x', -12.3, -12.1, 5.0, 6.8, 0.9, 2.5, (0, -1, 0), "boarded")
    window('x', -12.3, -12.1, 9.0, 10.8, 0.9, 2.5, (0, -1, 0), "broken")
    rw, uw = wall_frame((1, 0, 0))
    poly("M_Chalkboard", [(3.62, -18.3, 0.9), (3.62, -14.3, 0.9), (3.62, -14.3, 2.1), (3.62, -18.3, 2.1)], nrm=(1, 0, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for g in range(7):
        for k in range(5):
            y0 = -18.0 + g * 0.3 + k * 0.04
            if k < 4:
                box("M_Chalk", (3.625, y0, 1.6), (0.002, 0.008, 0.18), bevel=False)
            else:
                box("M_Chalk", size=(0.002, 0.008, 0.22), M=T(3.625, y0 - 0.08, 1.6) @ Rx(1.0), bevel=False)
    text("M_Chalk", "DAY 23", (3.625, -15.3, 1.9), rw, uw, 0.12, jitter=0.2)
    for k in range(9):                                                # desks piled against the door
        desk((R.uniform(7.0, 9.6), R.uniform(-19.9, -18.3), R.choice([0.0, 0.0, 0.0, 0.4])), R.uniform(0, 6.3), fallen=R.random() < 0.6)
    for k in range(6):
        chair((R.uniform(6.5, 10.0), R.uniform(-19.8, -17.8), R.choice([0.0, 0.0, 0.45])), R.uniform(0, 6.3), fallen=R.random() < 0.5)
    for i, x in enumerate((5.2, 7.0, 8.8, 10.6)):
        for j, y in enumerate((-13.6, -15.2)):
            desk((x, y, 0), R.uniform(-0.2, 0.2), fallen=(i, j) == (1, 0))
    box("M_Porcelain", (11.2, -14.6, 0.08), (1.9, 0.8, 0.16))         # a sleeping bag / someone hid here
    floor_decal("M_BloodSplat", 11.0, -14.4, 1.6, 1.4)
    floor_decal("M_Puddle", 6.0, -16.5, 1.3, 1.0)

    # ------------------------------------------------------------ cafeteria
    room("Cafe")
    floor("M_FloorHall", -6.0, 16.7, -38.0, -24.2)
    fx = []
    for i, x in enumerate((-3.0, 2.4, 7.8, 13.2)):
        for j, y in enumerate((-27.0, -31.4, -35.6)):
            st = "on" if (i + j) % 3 == 0 else ("flick" if (i, j) == (2, 1) else ("hang" if (i, j) == (3, 2) else "off"))
            fx.append((x, y, st, "Cafe" if st == "flick" else "F%d%d" % (i, j)) if st in ("on", "flick") else (x, y, st))
    ceiling(-6.0, 16.7, -38.0, -24.2, 3.0, holes={(-1, -50), (0, -50), (20, -60), (26, -44)}, fixtures=fx)
    wall('y', -6.2, -6.0, -38.2, -24.2, 0, 3.6, holes=[(-35.0, -33.0) + win, (-30.0, -28.0) + win], neg=out, pos=cafe, reveal=cafe)
    wall('y', 16.7, 16.9, -38.2, -24.2, 0, 3.6, holes=[(-35.0, -33.0) + win, (-30.0, -28.0) + win], neg=cafe, pos=out, reveal=cafe)
    wall('x', -38.2, -38.0, -6.2, 16.9, 0, 3.6, holes=[(-2.0, 0.0) + win, (3.0, 5.0) + win, (8.0, 10.0) + win, (13.0, 15.0) + win], neg=out, pos=cafe, reveal=cafe)
    for (a, b) in ((-35.0, -33.0), (-30.0, -28.0)):
        window('y', -6.2, -6.0, a, b, 1.0, 2.5, (1, 0, 0), "intact")
        window('y', 16.7, 16.9, a, b, 1.0, 2.5, (-1, 0, 0), "broken" if a < -32 else "intact")
    for k, (a, b) in enumerate(((-2.0, 0.0), (3.0, 5.0), (8.0, 10.0), (13.0, 15.0))):
        window('x', -38.2, -38.0, a, b, 1.0, 2.5, (0, 1, 0), ("intact", "boarded", "intact", "broken")[k])
    for i, x in enumerate((1.5, 9.5)):
        for j, y in enumerate((-27.5, -30.6, -33.7)):
            cafe_table((x, y, 0), 0.0 + R.uniform(-0.08, 0.08), fallen=(i, j) in ((0, 2), (1, 0)))
    box("M_Counter", (-5.3, -31.0, 0.45), (0.9, 9.0, 0.9))           # serving counter and sneeze guard
    box("M_Metal", (-5.3, -31.0, 0.92), (0.95, 9.1, 0.04))
    poly("M_Glass", [(-4.82, -35.4, 1.05), (-4.82, -26.6, 1.05), (-4.82, -26.6, 1.45), (-4.82, -35.4, 1.45)], nrm=(1, 0, 0), uvs=[(0, 0)] * 4)
    for k in range(9):
        box("M_Metal", (-5.3, -34.8 + k * 0.95, 0.96), (0.5, 0.8, 0.05))
    box("M_Red", (15.9, -37.2, 0.95), (0.9, 0.7, 1.9))                # vending machine with a dead glow
    box("M_LightOff", (15.44, -37.2, 1.25), (0.02, 0.55, 0.9))
    for _ in range(22):                                               # trays and plates on the floor
        p = Vector((R.uniform(-3.5, 15.5), R.uniform(-37.4, -24.8)))
        box(R.choice(["M_Plastic", "M_Metal"]), size=(0.45, 0.32, 0.02), M=T(p.x, p.y, 0.012) @ Rz(R.uniform(0, 6.3)), bevel=False)
    rs, us = wall_frame((0, 1, 0))
    box("M_Chalkboard", (5.3, -37.97, 2.0), (3.0, 0.03, 1.0))
    text("M_Chalk", "MENU", (5.3, -37.95, 2.3), rs, us, 0.16, jitter=0.1)
    text("M_Chalk", "TUESDAY: YOU", (5.3, -37.95, 1.85), rs, us, 0.12, jitter=0.25)
    text("M_BloodWrite", "SECONDS?", (-5.98, -29.0, 2.2), wall_frame((1, 0, 0))[0], wall_frame((1, 0, 0))[1], 0.18, jitter=0.3, drips=3)
    for k in range(8):
        a, b = Vector((2.0, -25.0)), Vector((12.0, -35.0))
        p = a + (b - a) * (k + 0.5) / 8
        d = (b - a).normalized()
        floor_decal("M_BloodSmear", p.x, p.y, 1.5, 0.5, rot=math.atan2(d.y, d.x) + R.uniform(-0.12, 0.12), z=0.0025 + k * 0.0001)
    floor_decal("M_BloodSplat", 12.4, -35.4, 2.2, 2.0)
    floor_decal("M_Puddle", 4.0, -32.0, 2.0, 1.4)
    marker("AXE_4", (-5.2, -29.5, 1.0))

    # ------------------------------------------------------------ library
    room("Lib")
    floor("M_FloorHall", 7.7, 13.0, 1.95, 14.0)
    ceiling(7.7, 13.0, 1.95, 14.0, 3.0, holes={(17, 16)}, fixtures=[(9.6, 5.0, "on", "L1"), (9.6, 9.0, "off"), (9.6, 12.4, "on", "L2")])
    wall('y', 7.5, 7.7, 1.75, 14.2, 0, 3.6, neg=out, pos=lib)
    wall('x', 14.0, 14.2, 7.5, 13.2, 0, 3.6, holes=[(8.5, 10.0) + win, (11.0, 12.5) + win], neg=lib, pos=out, reveal=lib)
    window('x', 14.0, 14.2, 8.5, 10.0, 1.0, 2.5, (0, -1, 0), "intact")
    window('x', 14.0, 14.2, 11.0, 12.5, 1.0, 2.5, (0, -1, 0), "boarded")
    for k, y in enumerate((3.4, 5.4, 7.4, 9.6, 11.6)):
        shelf((9.0, y, 0.0), 0.0, length=2.3, fallen=(k == 2))
    for y in (3.0, 6.5, 10.5):
        shelf((7.9, y, 0.0), -math.pi / 2, length=2.4)
    box("M_WoodLight", (11.7, 12.6, 0.75), (1.4, 0.8, 0.04))
    box("M_WoodDark", (11.7, 12.6, 0.37), (1.3, 0.7, 0.72))
    books((11.5, 12.6, 0.77), 0.3, 7)
    rw, uw = wall_frame((1, 0, 0))
    text("M_BloodWrite", "QUIET", (7.71, 8.5, 2.5), rw, uw, 0.22, jitter=0.3, drips=2)
    floor_decal("M_BloodSplat", 10.8, 7.6, 1.2, 1.2)
    marker("AXE_5", (11.4, 12.4, 1.0))

    # ------------------------------------------------------------ principal's office
    room("Office")
    floor("M_FloorHall", 16.9, 23.0, 3.0, 10.0)
    ceiling(16.9, 23.0, 3.0, 10.0, 3.0, fixtures=[(19.4, 6.5, "on", "O1")])
    wall('x', 2.8, 3.0, 16.7, 23.2, 0, 3.6, neg=out, pos=off)
    wall('x', 10.0, 10.2, 16.7, 23.2, 0, 3.6, holes=[(19.0, 21.0) + win], neg=off, pos=out, reveal=off)
    wall('y', 23.0, 23.2, 2.8, 10.2, 0, 3.6, neg=off, pos=out)
    window('x', 10.0, 10.2, 19.0, 21.0, 1.0, 2.5, (0, -1, 0), "intact")
    box("M_WoodDark", (21.0, 6.5, 0.76), (1.0, 2.0, 0.05))
    box("M_WoodDark", (21.0, 6.5, 0.37), (0.95, 1.9, 0.72))
    chair((21.8, 6.5, 0), 0.0, mat="M_Rubber")
    box("M_Black", (20.8, 6.0, 0.8), (0.2, 0.3, 0.06))                # phone
    for k in range(3):
        box("M_Locker", (22.7, 3.6 + k * 0.6, 0.7), (0.5, 0.55, 1.4))
    poster((22.98, 8.6, 1.6), *wall_frame((-1, 0, 0)), missing=False)
    decal("M_BloodHand", (21.0, 6.0, 0.787), (1, 0, 0), (0, 1, 0), 0.22, 0.22, off=0.0)
    for k in range(10):
        floor_decal("M_Paper", R.uniform(17.3, 22.5), R.uniform(3.4, 9.6), 0.21, 0.28, z=0.003 + k * 0.0001)

    # ------------------------------------------------------------ nurse's room
    room("Nurse")
    floor("M_FloorBath", 16.9, 23.0, -12.0, -4.0)
    ceiling(16.9, 23.0, -12.0, -4.0, 3.0, fixtures=[(19.4, -6.5, "off"), (19.4, -10.0, "on", "N1")])
    wall('x', -12.2, -12.0, 16.7, 23.2, 0, 3.6, neg=out, pos=nur)
    wall('x', -4.0, -3.8, 16.7, 23.2, 0, 3.6, neg=nur, pos=out)
    wall('y', 23.0, 23.2, -12.2, -3.8, 0, 3.6, holes=[(-9.0, -7.0) + win], neg=nur, pos=out, reveal=nur)
    window('y', 23.0, 23.2, -9.0, -7.0, 1.0, 2.5, (-1, 0, 0), "boarded")
    for y in (-5.2, -7.6, -10.6):
        cot((21.6, y, 0.0), 0.0)
    box("M_Metal", (17.3, -11.4, 1.0), (0.5, 0.9, 2.0))               # medicine cabinet
    poly("M_Glass", [(17.56, -11.8, 1.1), (17.56, -11.0, 1.1), (17.56, -11.0, 1.9), (17.56, -11.8, 1.9)], nrm=(1, 0, 0), uvs=[(0, 0)] * 4)
    re, ue = wall_frame((-1, 0, 0))
    text("M_Red", "+", (22.98, -5.2, 2.2), re, ue, 0.4, jitter=0.0)
    floor_decal("M_BloodSplat", 21.4, -7.6, 1.8, 1.6)
    floor_decal("M_BloodSplat", 18.2, -6.2, 1.0, 1.0)
    decal("M_BloodHand", (22.98, -7.0, 1.1), re, ue, 0.22, 0.22, rot=0.3)

    # ------------------------------------------------------------ outside: roofs over the new wing, courtyard
    room("Out")
    for (x0, y0, x1, y1) in ((13.0, -24.2, 16.9, 14.2), (-6.2, -24.2, 13.2, -20.3), (-6.2, -20.5, 13.2, -12.1), (-6.2, -38.2, 16.9, -24.0),
                             (7.5, 1.75, 13.2, 14.2), (16.7, 2.8, 23.2, 10.2), (16.7, -12.2, 23.2, -3.8)):
        box("M_Concrete", ((x0 + x1) / 2, (y0 + y1) / 2, 3.7), (x1 - x0, y1 - y0, 0.2), bevel=False)
    for p, h, s in (((26.0, -20.0, 0), 8.0, 21), ((28.0, 4.0, 0), 9.0, 22), ((-10.0, -30.0, 0), 7.5, 23), ((22.0, -44.0, 0), 8.5, 24),
                    ((-12.0, -44.0, 0), 7.0, 25), ((30.0, 16.0, 0), 7.0, 26)):
        dead_tree(p, h, s)

    # ------------------------------------------------------------ probes, light volumes, window blockers
    for name, lo, hi in (("VOL_HallB", (13.0, -24.0, 0.0), (16.7, 14.0, 3.0)), ("VOL_HallC", (-6.0, -24.0, 0.0), (13.0, -20.5, 3.0)),
                         ("VOL_C105", (-6.0, -20.3, 0.0), (3.4, -12.3, 3.0)), ("VOL_C106", (3.6, -20.3, 0.0), (13.0, -12.3, 3.0)),
                         ("VOL_Cafe", (-6.0, -38.0, 0.0), (16.7, -24.2, 3.0)), ("VOL_Lib", (7.7, 1.95, 0.0), (13.0, 14.0, 3.0)),
                         ("VOL_Office", (16.9, 3.0, 0.0), (23.0, 10.0, 3.0)), ("VOL_Nurse", (16.9, -12.0, 0.0), (23.0, -4.0, 3.0))):
        solo_box(name, "M_Void", lo, hi)
    blockers = [((13.0, a, 1.0), (13.2, b, 2.5)) for a, b in ((-10.5, -8.5), (-6.5, -4.5))] + \
               [((16.7, a, 1.0), (16.9, b, 2.5)) for a, b in ((-20.5, -18.5), (-16.5, -14.5), (11.2, 13.0))] + \
               [((-6.2, -23.2, 1.0), (-6.0, -21.4, 2.4)), ((-6.2, -19.0, 0.9), (-6.0, -17.2, 2.5)), ((-6.2, -15.0, 0.9), (-6.0, -13.2, 2.5))] + \
               [((a, -12.3, 0.9), (b, -12.1, 2.5)) for a, b in ((-4.6, -2.8), (-0.8, 1.0), (5.0, 6.8), (9.0, 10.8))] + \
               [((-6.2, a, 1.0), (-6.0, b, 2.5)) for a, b in ((-35.0, -33.0), (-30.0, -28.0))] + \
               [((16.7, a, 1.0), (16.9, b, 2.5)) for a, b in ((-35.0, -33.0), (-30.0, -28.0))] + \
               [((a, -38.2, 1.0), (b, -38.0, 2.5)) for a, b in ((-2.0, 0.0), (3.0, 5.0), (8.0, 10.0), (13.0, 15.0))] + \
               [((a, 14.0, 1.0), (b, 14.2, 2.5)) for a, b in ((8.5, 10.0), (11.0, 12.5))] + \
               [((19.0, 10.0, 1.0), (21.0, 10.2, 2.5)), ((23.0, -9.0, 1.0), (23.2, -7.0, 2.5))]
    for i, (lo, hi) in enumerate(blockers):
        solo_box("COL_W%d" % i, "M_Void", lo, hi)


IMGS = save_textures()
MAT = build_materials(IMGS)
build()
build_wing()
flush()
for ob in bpy.data.objects:
    ob.select_set(ob.type in ('MESH', 'EMPTY'))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "School.fbx"), use_selection=True, object_types={'MESH', 'EMPTY'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, add_leaf_bones=False, path_mode='STRIP')
print("SCHOOL objects:", len([o for o in bpy.data.objects if o.type == 'MESH']),
      "tris:", sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == 'MESH'))
if PREVIEW:
    preview(PREVIEW)
print("SCHOOL DONE")
