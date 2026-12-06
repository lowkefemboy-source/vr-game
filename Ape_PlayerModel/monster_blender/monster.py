"""Monster player model: the rigged gorilla remade into an original horror creature.
Reshapes the skinned body (bulked shoulders/forearms, starved ribbed torso, spine ridge, long jaw,
heavy brow, stretched clawed fingers), adds horns, back/shoulder/elbow spikes, claws and fangs skinned
to the same rig, and makes rotten fur/skin textures. Same bones, so it animates exactly like the player.
usage: blender -b Ape_PlayerModel.blend -P monster.py -- OUT_FBX TEX_DIR [preview.png]"""
import bpy, bmesh, math, os, sys, random
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

argv = sys.argv[sys.argv.index("--") + 1:]
OUT_FBX, TEXD = argv[0], argv[1]
PREVIEW = argv[2] if len(argv) > 2 else None
R = random.Random(9)
sc = bpy.context.scene
rig = bpy.data.objects["Ape_Rig"]
body = bpy.data.objects["Ape_Body"]
me = body.data
mw = body.matrix_world.copy()
mwi = mw.inverted()
names = [m.name if m else "" for m in me.materials]
print("MATS", names, flush=True)
print("BONES", [b.name for b in rig.data.bones if b.use_deform], flush=True)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def bone(name):
    b = rig.data.bones.get(name)
    return (rig.matrix_world @ b.head_local, rig.matrix_world @ b.tail_local) if b else None


# ------------------------------------------------------------------ vertex data
n = len(me.vertices)
P = np.array([tuple(mw @ v.co) for v in me.vertices])
N = np.array([tuple((mw.to_3x3() @ v.normal).normalized()) for v in me.vertices])
gname = {g.index: g.name for g in body.vertex_groups}
W = {}
for v in me.vertices:
    for g in v.groups:
        W.setdefault(gname[g.group], np.zeros(n))[v.index] = g.weight


def wsum(test):
    out = np.zeros(n)
    for nm, w in W.items():
        if test(nm):
            out += w
    return np.clip(out, 0, 1)


vmat = np.full(n, -1)
for poly in me.polygons:
    for vi in poly.vertices:
        vmat[vi] = poly.material_index
eye_slots = [i for i, s in enumerate(names) if "Eye" in s]
teeth_slots = [i for i, s in enumerate(names) if "Teeth" in s]
soft = (~np.isin(vmat, eye_slots + teeth_slots)).astype(float)
arm = wsum(lambda s: s.startswith("upper_arm"))
fore = wsum(lambda s: s.startswith("forearm"))
hand = wsum(lambda s: s.startswith("hand"))
fing = wsum(lambda s: any(s.startswith(d) for d in ("thumb", "index", "middle")))
head = wsum(lambda s: s.startswith("head") or "jaw" in s or s.startswith("eye"))
torso = np.clip(1 - (arm + fore + hand + fing + head), 0, 1)
X, Y, Z = P[:, 0], P[:, 1], P[:, 2]
D = np.zeros((n, 3))

def gauss(x, c, w):
    return np.exp(-((x - c) / w) ** 2)


def frame(bname):
    """Per vertex: how far along a bone (0 head .. 1 tail), the direction out from it, and how much that
    direction faces the front / the top of the limb, plus the angle around it and the distance from it."""
    b = bone(bname)
    if not b:
        return None
    h, t = np.array(b[0]), np.array(b[1])
    L = np.linalg.norm(t - h)
    d = (t - h) / (L + 1e-9)
    rel = P - h
    u = rel @ d / (L + 1e-9)
    perp = rel - np.outer(u * L, d)
    rad = np.linalg.norm(perp, axis=1) + 1e-9
    rh = perp / rad[:, None]

    def square(v):
        v = np.array(v, float)
        v = v - d * np.dot(v, d)
        k = np.linalg.norm(v)
        return v / (k + 1e-9), k

    front, _ = square((0.0, -1.0, 0.0))
    top, k = square((0.0, 0.0, 1.0))
    if k < 0.4:                                     # limb hangs down: "top" is its outside
        top, _ = square((1.0 if d[0] >= 0 else -1.0, 0.0, 0.0))
    side = np.cross(d, front)
    cf, ct = rh @ front, rh @ top
    return u, rh, cf, ct, np.arctan2(rh @ side, cf), rad


# arms: sculpted muscle instead of plain tubes - a deltoid cap, biceps and triceps with a groove between
# them, a bony elbow point, huge forearms that taper to a corded wrist, and thick heavy hands and fingers
for s in ("L", "R"):
    def side_w(pre, s=s):
        return wsum(lambda nm: nm.endswith("." + s) and any(nm.startswith(p) for p in pre)) * soft
    U, F, H = frame("upper_arm." + s), frame("forearm." + s), frame("hand." + s)
    if U:
        u, rh, cf, ct, ang, rad = U
        print("ARM", s, "upper radius before %.3f" % np.median(rad[side_w(("upper_arm",)) > 0.8]), flush=True)
        bulge = (0.024
                 + 0.066 * gauss(u, 0.55, 0.22) * np.clip(cf, 0, 1) ** 1.5            # biceps
                 + 0.058 * gauss(u, 0.45, 0.26) * np.clip(-cf, 0, 1) ** 1.5           # triceps
                 + 0.062 * gauss(u, 0.10, 0.13) * (0.4 + 0.6 * np.clip(ct, 0, 1))     # deltoid cap
                 - 0.016 * gauss(cf, 0.0, 0.25) * gauss(u, 0.5, 0.3)                 # groove between them
                 + 0.034 * gauss(u, 0.98, 0.08) * np.clip(-cf, 0, 1) ** 2)            # bony elbow point
        D += rh * (bulge * side_w(("upper_arm",)))[:, None]
    if F:
        u, rh, cf, ct, ang, rad = F
        bulge = (0.046 * gauss(u, 0.28, 0.30)                                         # heavy forearm
                 + 0.058 * gauss(u, 0.25, 0.22) * np.clip(ct, 0, 1) ** 1.2            # big muscle on top
                 + 0.028 * gauss(u, 0.30, 0.25) * np.clip(-ct, 0, 1)                  # and underneath
                 - 0.022 * smooth(0.7, 1.0, u)                                        # narrow wrist
                 + 0.009 * np.clip(np.sin(6 * ang), 0, 1) ** 2 * smooth(0.55, 0.9, u))  # tendons
        D += rh * (bulge * side_w(("forearm",)))[:, None]
    if H:
        u, rh, cf, ct, ang, rad = H
        D += rh * (0.3 * rad * side_w(("hand",)))[:, None]                           # wider, thicker palm
    for dg in ("thumb", "index", "middle"):
        for seg in ("01", "02", "03"):
            G = frame("%s_%s.%s" % (dg, seg, s))
            wg = W.get("%s_%s.%s" % (dg, seg, s))
            if G and wg is not None:
                D += G[1] * (0.28 * G[5] * wg * soft)[:, None]                        # thicker fingers
SL, SR = bone("upper_arm.L"), bone("upper_arm.R")
for sh in (SL, SR):
    if sh:
        d = np.linalg.norm(P - np.array(sh[0]), axis=1)
        D += N * (0.032 * smooth(0.17, 0.04, d) * torso)[:, None]
sz = (SL[0].z if SL else Z.max() * 0.7)
tz = P[torso > 0.6, 2] if np.any(torso > 0.6) else Z
z_lo = np.percentile(tz, 4)
yc = np.median(P[torso > 0.6, 1]) if np.any(torso > 0.6) else 0.0

# starved torso with ribs and a sternum groove, vertebrae down the back
band = smooth(z_lo + 0.02, z_lo + 0.1, Z) * smooth(sz - 0.02, sz - 0.12, Z)
front_side = np.clip(-N[:, 1] * 1.4 + np.abs(N[:, 0]) * 0.6, 0, 1)
radial = np.stack([X, Y - yc, np.zeros(n)], 1)
radial /= np.linalg.norm(radial, axis=1, keepdims=True) + 1e-9
D -= radial * (0.02 * band * front_side * torso)[:, None]
chest = smooth(z_lo + 0.12, z_lo + 0.2, Z) * smooth(sz - 0.03, sz - 0.1, Z)
ribs = np.maximum(0, np.sin(2 * np.pi * (Z + 0.4 * np.abs(X)) / 0.046)) ** 3
D += N * (0.011 * ribs * chest * front_side * torso)[:, None]
D -= N * (0.006 * smooth(0.03, 0.0, np.abs(X)) * chest * (N[:, 1] < -0.3) * torso)[:, None]
back = (N[:, 1] > 0.35) * smooth(0.06, 0.0, np.abs(X)) * torso
D += N * (0.011 * np.maximum(0, np.sin(2 * np.pi * Z / 0.05)) ** 2 * back * smooth(z_lo, z_lo + 0.1, Z))[:, None]

# head: longer jaw/snout, heavy brow, hollow cheeks, lumpy skull
eL, eR = bone("eye.L"), bone("eye.R")
if eL and eR:
    E = (eL[0] + eR[0]) / 2
    hw = np.clip(head, 0, 1)
    below = smooth(E.z + 0.005, E.z - 0.07, Z)
    front = smooth(E.y + 0.06, E.y - 0.0, Y)
    D[:, 1] -= 0.048 * below * front * hw * soft
    D[:, 0] += np.sign(X) * 0.012 * below * front * hw * soft
    brow = np.exp(-((Z - (E.z + 0.035)) / 0.018) ** 2) * smooth(E.y + 0.05, E.y - 0.01, Y)
    D[:, 1] -= 0.02 * brow * hw * soft
    D[:, 2] -= 0.012 * brow * smooth(0.07, 0.0, np.abs(X)) * hw * soft    # angry V-shaped brow
    cheek = np.exp(-((Z - (E.z - 0.035)) / 0.02) ** 2) * smooth(0.04, 0.08, np.abs(X)) * smooth(E.y + 0.08, E.y + 0.02, Y)
    D[:, 0] -= np.sign(X) * 0.008 * cheek * hw * soft
    top = smooth(E.z + 0.05, E.z + 0.14, Z)
    D += N * (0.008 * top * hw * np.sin(X * 90) * np.sin(Y * 70))[:, None]

# fingers stretched into points
for s in ("L", "R"):
    for dg in ("thumb", "index", "middle"):
        b = bone("%s_03.%s" % (dg, s))
        w3 = W.get("%s_03.%s" % (dg, s))
        if not b or w3 is None:
            continue
        h, t = np.array(b[0]), np.array(b[1])
        L = np.linalg.norm(t - h)
        d = (t - h) / (L + 1e-9)
        proj = (P - h) @ d / (L + 1e-9)
        perp = (P - h) - np.outer(proj * L, d)
        D += np.outer(0.45 * L * smooth(0.2, 1.1, proj) * w3, d)
        D -= perp * (0.6 * smooth(0.45, 1.2, proj) * w3)[:, None]

P2 = P + D * soft[:, None]
for i, v in enumerate(me.vertices):
    v.co = mwi @ Vector(P2[i])
me.update()
try:
    with bpy.context.temp_override(object=body, active_object=body, selected_objects=[body]):
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
except Exception as e:
    print("no custom normals cleared:", e)

# ------------------------------------------------------------------ bony extras skinned to the rig
polys = [tuple(p.vertices) for p in me.polygons]
bvh = BVHTree.FromPolygons([tuple(p) for p in P2], polys)
kd = KDTree(n)
for i in range(n):
    kd.insert(P2[i], i)
kd.balance()
pb = bmesh.new()
dl = pb.verts.layers.deform.verify()
gidx = {g.name: g.index for g in body.vertex_groups}
vgroups = [[(g.group, g.weight) for g in v.groups] for v in me.vertices]
ANG = [2 * math.pi * k / 8 for k in range(8)]


def spike(base, d, length, r0, bend=(0, 0, 0), rings=6, src=None):
    base, d, bend = Vector(base), Vector(d).normalized(), Vector(bend)
    x = d.orthogonal().normalized()
    y = d.cross(x)
    rs = []
    for k in range(rings):
        t = k / rings
        c = base + d * length * t + bend * length * t * t
        r = r0 * (1 - t) ** 0.85
        rs.append([pb.verts.new(c + (x * math.cos(a) + y * math.sin(a)) * r) for a in ANG])
    tip = pb.verts.new(base + d * length + bend * length)
    for k in range(rings - 1):
        for i in range(8):
            j = (i + 1) % 8
            f = pb.faces.new((rs[k][i], rs[k][j], rs[k + 1][j], rs[k + 1][i]))
            f.smooth = True
    for i in range(8):
        f = pb.faces.new((rs[-1][i], rs[-1][(i + 1) % 8], tip))
        f.smooth = True
    pb.faces.new(rs[0][::-1])
    if src is None:
        src = kd.find(base)[1]
    ws = vgroups[src]
    for ring in rs + [[tip]]:
        for v in ring:
            for gi, w in ws:
                v[dl][gi] = w


def surface(origin, direction):
    hit = bvh.ray_cast(Vector(origin), Vector(direction).normalized(), 3.0)
    return (hit[0], hit[1], hit[2]) if hit[0] is not None else (None, None, None)


# horns
top_i = int(np.argmax(np.where(head > 0.5, Z, -1e9)))
T = Vector(P2[top_i])
for s in (-1, 1):
    p, nrm, _ = surface(T + Vector((s * 0.055, 0.0, 0.25)), (0, 0, -1))
    if p:
        spike(p - nrm * 0.012, (s * 0.6, 0.35, 0.75), 0.22, 0.03, bend=(s * 0.2, 0.7, -0.3))
# back spikes down the spine
for k in range(6):
    z = sz - 0.0 - k * 0.065
    p, nrm, _ = surface((0, 2.0, z), (0, -1, 0))
    if p:
        spike(p - nrm * 0.012, nrm + Vector((0, 0, 0.7)), 0.14 - k * 0.014, 0.022 - k * 0.002, bend=(0, 0.25, 0.1))
# shoulder and elbow spikes
for s, sh in (("L", SL), ("R", SR)):
    if not sh:
        continue
    h, t = sh
    for k, f in enumerate((0.15, 0.35, 0.55)):
        q = h.lerp(t, f)
        p, nrm, _ = surface(q + Vector((0, 0, 0.35)), (0, 0, -1))
        if p:
            side = 1 if s == "L" else -1
            spike(p - nrm * 0.01, nrm + Vector((side * 0.3, 0.25, 0.5)), 0.085 - k * 0.012, 0.016, bend=(0, 0.2, 0))
    fa = bone("forearm." + s)
    if fa:
        el = fa[0]
        p, nrm, _ = surface(el + Vector((0, 0.35, 0.05)), (0, -1, -0.1))
        if p:
            spike(p - nrm * 0.014, nrm + Vector((0, 0.6, 0.1)), 0.15, 0.03, bend=(0, 0.35, -0.2))   # elbow blade
        for f in (0.3, 0.55, 0.8):                                  # quills along the forearm
            q = fa[0].lerp(fa[1], f)
            p, nrm, _ = surface(q + Vector((0, 0.35, 0.12)), (0, -1, -0.35))
            if p:
                spike(p - nrm * 0.008, nrm + Vector((0, 0.5, 0.3)), 0.06, 0.012, bend=(0, 0.3, 0))
# claws on the fingertips
for s in ("L", "R"):
    for dg in ("thumb", "index", "middle"):
        b = bone("%s_03.%s" % (dg, s))
        if not b:
            continue
        h, t = b
        d = (t - h).normalized()
        tip_pos = t + d * (t - h).length * 0.35
        spike(tip_pos - d * 0.016, d + Vector((0, 0, -0.25)), 0.1, 0.018, bend=(0, 0, -0.5))
# fangs from the existing teeth
tv = np.where(np.isin(vmat, teeth_slots))[0]
if len(tv) > 4:
    TP = P2[tv]
    zmid = np.median(TP[:, 2])
    for upper in (True, False):
        rows = tv[(TP[:, 2] > zmid) == upper]
        if len(rows) == 0:
            continue
        RP = P2[rows]
        for s in (-1, 1):
            side = rows[(RP[:, 0] * s) > 0]
            if len(side) == 0:
                continue
            vi = side[np.argmax(np.abs(P2[side, 0]))]
            base = Vector(P2[vi])
            spike(base + Vector((0, -0.012, 0)), (0, -0.3, -1 if upper else 1), 0.065 if upper else 0.04, 0.011, src=vi)
        for k in range(8):
            vi = rows[R.randrange(len(rows))]
            spike(Vector(P2[vi]), (R.uniform(-0.2, 0.2), -0.2, -1 if upper else 1), R.uniform(0.012, 0.02), 0.005, src=vi)

sp_me = bpy.data.meshes.new("MonsterBits")
pb.to_mesh(sp_me)
pb.free()
sp = bpy.data.objects.new("MonsterBits", sp_me)
sc.collection.objects.link(sp)
for g in sorted(body.vertex_groups, key=lambda g: g.index):
    sp.vertex_groups.new(name=g.name)


# ------------------------------------------------------------------ textures + materials
def tex_images(m):
    return {nd.label: nd.image for nd in m.node_tree.nodes if nd.bl_idname == "ShaderNodeTexImage"} if m and m.node_tree else {}


def noise(h, w, cycles, seed, octaves=4):
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * h
    fx = np.fft.fftfreq(w)[None, :] * w
    r = np.sqrt(fx * fx + fy * fy)
    out = np.zeros((h, w))
    amp, c = 1.0, float(cycles)
    for _ in range(octaves):
        layer = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((h, w))) * np.exp(-(r / c) ** 2)))
        out += amp * layer / (layer.std() + 1e-9)
        amp *= 0.5
        c *= 2
    lo, hi = np.percentile(out, 1), np.percentile(out, 99)
    return np.clip((out - lo) / (hi - lo), 0, 1)


def lerp(a, b, t):
    return a + (np.asarray(b) - a) * np.asarray(t)[..., None]


def make_tex(name, src_img, kind):
    w, h = src_img.size
    px = np.array(src_img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    L = px[..., :3].mean(-1)
    if kind == "fur":
        base = lerp(np.array([0.02, 0.018, 0.02]), np.array([0.12, 0.1, 0.095]), np.clip(L * 1.3, 0, 1))
        streak = smooth(0.55, 0.8, noise(h, w, 18, 1)) * smooth(0.3, 0.8, noise(h, w, 4, 2))
        base = lerp(base, np.array([0.17, 0.03, 0.02]) * (0.6 + 0.6 * L[..., None]), streak * 0.75)
        patch = smooth(0.74, 0.79, noise(h, w, 9, 3))
        flesh = lerp(np.array([0.22, 0.03, 0.03]), np.array([0.4, 0.08, 0.06]), noise(h, w, 60, 4, 2))
        vein = (np.abs(noise(h, w, 24, 5) - 0.5) < 0.012)
        flesh = np.where(vein[..., None], np.array([0.08, 0.01, 0.015]), flesh)
        base = lerp(base, flesh, patch)
        base = lerp(base, np.array([0.05, 0.01, 0.01]), smooth(0.7, 0.74, noise(h, w, 9, 3)) * (1 - patch) * 0.9)
    else:
        base = lerp(np.array([0.08, 0.065, 0.07]), np.array([0.3, 0.24, 0.25]), np.clip(L * 1.2, 0, 1))
        mott = noise(h, w, 10, 6)
        base = lerp(base, np.array([0.3, 0.1, 0.12]), smooth(0.55, 0.85, mott) * 0.6)
        vein = (np.abs(noise(h, w, 30, 7) - 0.5) < 0.008) | (np.abs(noise(h, w, 14, 8) - 0.5) < 0.006)
        base = np.where(vein[..., None], base * np.array([0.45, 0.25, 0.4]), base)
        base *= (0.75 + 0.35 * noise(h, w, 80, 9, 2))[..., None]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.colorspace_settings.name = 'sRGB'
    img.pixels.foreach_set(np.dstack([np.clip(base, 0, 1), np.ones((h, w))]).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(TEXD, name + ".png")
    img.file_format = 'PNG'
    img.save()
    return img


def principled(name, color=(0.8, 0.8, 0.8), img=None, rough=0.6, emit=None):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    bs = m.node_tree.nodes.get("Principled BSDF")
    bs.inputs["Base Color"].default_value = (*color, 1)
    bs.inputs["Roughness"].default_value = rough
    if img:
        t = m.node_tree.nodes.new("ShaderNodeTexImage")
        t.image = img
        m.node_tree.links.new(t.outputs["Color"], bs.inputs["Base Color"])
    if emit:
        bs.inputs["Emission Color"].default_value = (*emit, 1)
        bs.inputs["Emission Strength"].default_value = 6.0
    return m


fur_src = next((im for m in me.materials for lb, im in tex_images(m).items() if lb == "furgray"), None)
skin_src = next((im for m in me.materials for lb, im in tex_images(m).items() if lb == "skin"), None)
fur_img = make_tex("Monster_Fur", fur_src, "fur") if fur_src else None
skin_img = make_tex("Monster_Skin", skin_src, "skin") if skin_src else None
new = {}
for i, nm in enumerate(names):
    if "Eye" in nm:
        new[i] = principled("Monster_Eye", (1.0, 0.25, 0.05), rough=0.1, emit=(1.0, 0.2, 0.02))
    elif "Teeth" in nm:
        new[i] = principled("Monster_Teeth", (0.62, 0.55, 0.38), rough=0.4)
    elif "Skin" in nm:
        new[i] = principled("Monster_Skin", img=skin_img, rough=0.55)
    else:
        new[i] = principled("Monster_Fur", img=fur_img, rough=0.8)
for i, m in new.items():
    me.materials[i] = m
sp_me.materials.append(principled("Monster_Bone", (0.4, 0.33, 0.23), rough=0.5))
with bpy.context.temp_override(active_object=body, object=body, selected_objects=[body, sp], selected_editable_objects=[body, sp]):
    bpy.ops.object.join()
print("MONSTER verts", len(body.data.vertices), flush=True)

# ------------------------------------------------------------------ export (same settings as the player model)
for ob in sc.objects:
    ob.select_set(ob in (rig, body))
bpy.context.view_layer.objects.active = rig
bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=True, object_types={'ARMATURE', 'MESH'}, use_mesh_modifiers=False,
                         mesh_smooth_type='FACE', use_tspace=True, add_leaf_bones=False, use_armature_deform_only=True,
                         bake_anim=False, path_mode='RELATIVE', embed_textures=False, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', primary_bone_axis='Y', secondary_bone_axis='X')
print("EXPORTED", OUT_FBX, flush=True)

# ------------------------------------------------------------------ preview
if PREVIEW:
    for ob in list(sc.objects):
        if ob not in (rig, body):
            ob.hide_render = True
    sc.render.engine = 'CYCLES'
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences
        pr.compute_device_type = 'OPTIX'
        pr.get_devices()
        for d in pr.devices:
            d.use = True
        sc.cycles.device = 'GPU'
    except Exception:
        pass
    sc.cycles.samples = 64
    sc.cycles.use_denoising = True
    w = bpy.data.worlds.new("Dark")
    sc.world = w
    try:
        w.use_nodes = True
        w.node_tree.nodes["Background"].inputs[0].default_value = (0.01, 0.01, 0.012, 1)
    except Exception:
        pass
    for nm, loc, e, col in (("Key", (1.2, -1.6, 1.8), 110, (1.0, 0.9, 0.85)), ("Rim", (-1.0, 1.5, 1.6), 220, (0.6, 0.7, 1.0)),
                            ("Low", (0.0, -1.2, 0.2), 20, (1.0, 0.3, 0.2))):
        ld = bpy.data.lights.new(nm, 'AREA')
        ld.energy, ld.color, ld.size = e, col, 1.0
        lo = bpy.data.objects.new(nm, ld)
        lo.location = loc
        lo.rotation_euler = (Vector((0, 0, 0.75)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.collection.objects.link(lo)
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 45
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 640, 800
    tiles = []
    for k, (eye, tgt) in enumerate((((1.3, -3.3, 1.1), (0, 0, 0.6)), ((-2.3, 2.3, 1.3), (0, 0, 0.6)))):
        cam.location = eye
        cam.rotation_euler = (Vector(tgt) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        p = os.path.join(os.path.dirname(PREVIEW), "monster_view%d.png" % k)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        tiles.append(np.array(bpy.data.images.load(p).pixels[:], dtype=np.float32).reshape(800, 640, 4))
    out = np.hstack(tiles)
    img = bpy.data.images.new("prev", out.shape[1], out.shape[0])
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = PREVIEW
    img.file_format = 'PNG'
    img.save()
print("MONSTER DONE", flush=True)
