"""Shared tools for the buyable monsters (monsters.py): the rigged gorilla's vertex data, ways to reshape it,
parts that are skinned to the rig or carried rigidly by one bone, procedural textures, export and preview.
Every monster keeps the gorilla's bones, so the game animates them all the same way."""
import bpy, bmesh, math, os, json, random
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

sc = bpy.context.scene
rig = bpy.data.objects["Ape_Rig"]
body = bpy.data.objects["Ape_Body"]
for ob in list(bpy.data.objects):                       # only the rig and the full body are used
    if ob not in (rig, body):
        bpy.data.objects.remove(ob, do_unlink=True)
me = body.data
mw = body.matrix_world.copy()
mwi = mw.inverted()
names = [m.name if m else "" for m in me.materials]
R = random.Random(7)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def gauss(x, c, w):
    return np.exp(-((x - c) / w) ** 2)


def bone(name):
    b = rig.data.bones.get(name)
    return (rig.matrix_world @ b.head_local, rig.matrix_world @ b.tail_local) if b else None


# ------------------------------------------------------------------ vertex data
eye_slots = [i for i, s in enumerate(names) if "Eye" in s]
teeth_slots = [i for i, s in enumerate(names) if "Teeth" in s]
skin_slots = [i for i, s in enumerate(names) if "Skin" in s]


def wsum(test):
    out = np.zeros(n)
    for nm, w in W.items():
        if test(nm):
            out += w
    return np.clip(out, 0, 1)


def load():
    """(Re)read the body: positions, normals, skin weights and region masks. Call again after deleting vertices."""
    global n, P, N, W, vmat, soft, arm, fore, hand, fing, head, jaw, torso, X, Y, Z, D, P2, vgroups
    n = len(me.vertices)
    P = np.array([tuple(mw @ v.co) for v in me.vertices])
    N = np.array([tuple((mw.to_3x3() @ v.normal).normalized()) for v in me.vertices])
    gname = {g.index: g.name for g in body.vertex_groups}
    W = {}
    for v in me.vertices:
        for g in v.groups:
            W.setdefault(gname[g.group], np.zeros(n))[v.index] = g.weight
    vmat = np.full(n, -1)
    for poly in me.polygons:
        for vi in poly.vertices:
            vmat[vi] = poly.material_index
    soft = (~np.isin(vmat, eye_slots + teeth_slots)).astype(float)
    arm = wsum(lambda s: s.startswith("upper_arm") or s.startswith("shoulder"))
    fore = wsum(lambda s: s.startswith("forearm"))
    hand = wsum(lambda s: s.startswith("hand"))
    fing = wsum(lambda s: any(s.startswith(d) for d in ("thumb", "index", "middle")))
    head = wsum(lambda s: s.startswith("head") or "jaw" in s or s.startswith("eye"))
    jaw = wsum(lambda s: s == "jaw")
    torso = np.clip(1 - (arm + fore + hand + fing + head), 0, 1)
    X, Y, Z = P[:, 0], P[:, 1], P[:, 2]
    D = np.zeros((n, 3))
    P2 = P.copy()
    vgroups = [[(g.group, g.weight) for g in v.groups] for v in me.vertices]


n = 0
W = {}
load()
eL, eR = bone("eye.L"), bone("eye.R")
EYE = (eL[0] + eR[0]) / 2
SL, SR = bone("upper_arm.L"), bone("upper_arm.R")
SZ = SL[0].z


def side_w(prefixes, s):
    return wsum(lambda nm: nm.endswith("." + s) and any(nm.startswith(p) for p in prefixes)) * soft


def frame(bname):
    """Per vertex: how far along a bone (0 head .. 1 tail), the direction out from it, how much that direction
    faces the front / the top of the limb, the angle around it and the distance from it."""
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
    if k < 0.4:
        top, _ = square((1.0 if d[0] >= 0 else -1.0, 0.0, 0.0))
    side = np.cross(d, front)
    return u, rh, rh @ front, rh @ top, np.arctan2(rh @ side, rh @ front), rad


def limb(bname, s, prefixes, fn):
    """Push a limb's surface out from its bone by fn(u, cf, ct, ang, rad) metres."""
    F = frame("%s.%s" % (bname, s))
    if F:
        u, rh, cf, ct, ang, rad = F
        D[:] += rh * (fn(u, cf, ct, ang, rad) * side_w(prefixes, s))[:, None]


def scale_about(mask, center, k):
    """Scale part of the body about a point (k can be a 3-vector)."""
    c = np.array(center, float)
    D[:] += (P - c) * (np.asarray(k, float) - 1.0) * mask[:, None]


def apply_shape():
    global P2
    P2 = P + D * soft[:, None]
    for i, v in enumerate(me.vertices):
        v.co = mwi @ Vector(P2[i])
    me.update()
    try:
        with bpy.context.temp_override(object=body, active_object=body, selected_objects=[body]):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    except Exception as e:
        print("no custom normals cleared:", e)
    build_lookup()


bvh = kd = None
gidx = {g.name: g.index for g in body.vertex_groups}


def build_lookup():
    global bvh, kd
    polys = [tuple(p.vertices) for p in me.polygons]
    bvh = BVHTree.FromPolygons([tuple(p) for p in P2], polys)
    kd = KDTree(n)
    for i in range(n):
        kd.insert(P2[i], i)
    kd.balance()


def surface(origin, direction, dist=3.0):
    hit = bvh.ray_cast(Vector(origin), Vector(direction).normalized(), dist)
    return (hit[0], hit[1]) if hit[0] is not None else (None, None)


def delete_verts(mask):
    """Remove part of the body (a hand that a weapon replaces)."""
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    gone = [bm.verts[i] for i in np.where(mask)[0]]
    bmesh.ops.delete(bm, geom=gone, context='VERTS')
    bm.to_mesh(me)
    bm.free()
    me.update()
    print("deleted", len(gone), "verts", flush=True)


def hand_frame(s):
    """The hand at rest: wrist position, F = toward the fingers, Pm = out of the palm, S = F x Pm."""
    h = bone("hand." + s)[0]
    m1 = bone("middle_01." + s)[0]
    F = (m1 - h).normalized()
    a, b, c = bone("index_01." + s)[0], bone("index_02." + s)[0], bone("index_03." + s)[0]
    t = bone("index_03." + s)[1]
    curve = ((t - c).normalized() - (b - a).normalized())     # fingers bend toward the palm
    Pm = (curve - F * curve.dot(F)).normalized()
    S = F.cross(Pm).normalized()
    return h, F, Pm, S


def menace(frown=0.012, brow=0.012, nose=0.0):
    """Turn the gorilla's friendly face mean: mouth corners pulled down, inner brows lowered, the snout flattened."""
    E = EYE
    hw = head * soft
    band = (jaw > 0.25) & (jaw < 0.75) & (Y < E.y - 0.01)
    zm = float(np.median(Z[band])) if np.any(band) else E.z - 0.08
    corner = gauss(np.abs(X), 0.042, 0.016) * gauss(Z, zm, 0.022) * smooth(E.y + 0.03, E.y - 0.01, Y)
    D[:, 2] -= frown * corner * hw
    inner = gauss(Z, E.z + 0.028, 0.02) * smooth(0.055, 0.0, np.abs(X)) * smooth(E.y + 0.05, E.y - 0.01, Y)
    D[:, 2] -= brow * inner * hw
    D[:, 1] -= brow * 0.6 * inner * hw
    if nose:
        snout = gauss(Z, E.z - 0.03, 0.022) * smooth(E.y + 0.02, E.y - 0.03, Y) * smooth(0.06, 0.02, np.abs(X))
        D[:, 1] += nose * snout * hw * (1 - jaw)
