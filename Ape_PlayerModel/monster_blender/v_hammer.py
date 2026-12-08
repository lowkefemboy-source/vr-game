"""QUAKE: a hulking brute of black basalt. Lava glows through his cracks, hottest in a furnace core in his chest.
Slabs of rock grow out of his shoulders, back and forearms, and both fists are locked inside huge stone hammer
blocks bound with iron. A flat-topped head sunk between the shoulders, ember eyes and a molten mouth."""
import math, os
import numpy as np
from mathutils import Vector, Matrix
import mcommon as C
import mparts as MP
import mfinish as F
from mcommon import smooth, gauss, limb, scale_about

ROCK, IRON, EYE, TEETH = "Quake_Rock", "Quake_Iron", "Quake_Eye", "Quake_Teeth"


def periodic_voronoi(h, w, k, seed):
    rng = np.random.default_rng(seed)
    pts = rng.random((k, 2))
    yy, xx = np.mgrid[0:h, 0:w]
    uv = np.stack([(xx + 0.5) / w, (yy + 0.5) / h], -1)
    best1 = np.full((h, w), 9.0)
    best2 = np.full((h, w), 9.0)
    for p in pts:
        d = np.abs(uv - p)
        d = np.minimum(d, 1 - d)
        dist = np.sqrt((d ** 2).sum(-1))
        best2 = np.where(dist < best1, best1, np.minimum(best2, dist))
        best1 = np.minimum(best1, dist)
    return best1, best2 - best1


def textures(T):
    h = w = 512
    n1, n2, n3 = MP.noise(h, w, 5, 11), MP.noise(h, w, 24, 12), MP.noise(h, w, 70, 13, 2)
    rock = MP.lerp([0.05, 0.045, 0.043], [0.17, 0.155, 0.14], n1 * 0.5 + n2 * 0.3 + n3 * 0.2)
    f1, edge = periodic_voronoi(h, w, 16, 14)
    hot = smooth(0.45, 0.7, n1)
    crack = smooth(0.02, 0.006, edge)
    rock = MP.lerp(rock, [0.02, 0.018, 0.017], crack * (1 - hot))
    rock = MP.lerp(rock, [0.42, 0.09, 0.02], crack * hot)
    MP.save_png(os.path.join(T, "Quake_Rock.png"), rock)
    glow = (crack * hot)[..., None] * np.array([1.0, 0.42, 0.08]) + \
           (smooth(0.06, 0.0, edge) * hot * 0.22)[..., None] * np.array([1.0, 0.3, 0.05])
    MP.save_png(os.path.join(T, "Quake_RockGlow.png"), glow)
    iron = MP.lerp([0.09, 0.085, 0.085], [0.2, 0.185, 0.175], n2 * 0.6 + n3 * 0.4)
    rust = smooth(0.62, 0.75, MP.noise(h, w, 10, 15) * 0.7 + n3 * 0.3)
    iron = MP.lerp(iron, [0.28, 0.12, 0.05], rust)
    MP.save_png(os.path.join(T, "Quake_Iron.png"), iron)


def no_hands():
    gone = C.wsum(lambda nm: nm.startswith(("hand", "thumb", "index", "middle"))) > 0.45
    for s in ("L", "R"):
        F_ = C.frame("forearm." + s)
        gone |= (F_[0] > 0.98) & (C.side_w(("forearm", "hand"), s) > 0.2)
    C.delete_verts(gone)


def shape():
    D = C.D
    trap = gauss(C.Z, C.SZ + 0.04, 0.08) * smooth(0.04, 0.13, np.abs(C.X)) * smooth(0.34, 0.16, np.abs(C.X))
    D[:, 2] += 0.085 * trap * (C.torso + C.arm * 0.6)                         # shoulders up round a short neck
    back = np.clip(C.N[:, 1], 0, 1) * gauss(C.Z, C.SZ - 0.02, 0.12) * smooth(0.24, 0.0, np.abs(C.X))
    D += C.N * (0.06 * back * C.torso)[:, None]
    chest = np.clip(-C.N[:, 1], 0, 1) * gauss(C.Z, C.SZ - 0.1, 0.09)
    D += C.N * (0.05 * chest * C.torso)[:, None]                              # barrel chest
    tz = C.P[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    D -= C.N * (0.02 * gauss(C.Z, z_lo + 0.08, 0.07) * C.torso)[:, None]
    for s in ("L", "R"):
        limb("upper_arm", s, ("upper_arm",), lambda u, cf, ct, a, r: (
            0.045 + 0.07 * gauss(u, 0.5, 0.25) * np.clip(cf, 0, 1) + 0.06 * gauss(u, 0.45, 0.3) * np.clip(-cf, 0, 1)
            + 0.09 * gauss(u, 0.08, 0.15)))
        limb("forearm", s, ("forearm",), lambda u, cf, ct, a, r: (
            0.085 * gauss(u, 0.5, 0.35) + 0.06 * gauss(u, 0.45, 0.25) * np.clip(ct, 0, 1)) - 0.008 * smooth(0.9, 1.0, u))
    E = C.EYE
    hw = C.head * C.soft * (1 - C.jaw)
    scale_about(hw, Vector((0, E.y + 0.1, E.z - 0.02)), 0.88)
    flat = smooth(E.z + 0.04, E.z + 0.12, C.Z) * hw
    D[:, 2] -= (C.Z - (E.z + 0.04)) * 0.3 * flat                              # flat top of the skull
    jw = C.jaw * C.soft
    D[:, 0] += C.X * 0.2 * jw                                                 # square, wide jaw
    D[:, 1] -= 0.01 * jw
    brow = gauss(C.Z, E.z + 0.028, 0.018) * smooth(E.y + 0.05, E.y - 0.01, C.Y)
    D[:, 1] -= 0.032 * brow * C.head * C.soft                                 # a heavy brow ledge
    nose = gauss(C.Z, E.z - 0.03, 0.022) * smooth(E.y + 0.02, E.y - 0.03, C.Y) * smooth(0.06, 0.02, np.abs(C.X))
    D[:, 1] += 0.02 * nose * hw                                               # no snout: a flat stone face
    C.menace(frown=0.012, brow=0.018)
    C.apply_shape()


def place_rock(B, origin, direction, size, seed, sink=0.6, flat=0.5, stretch=1.0, spin=0.0):
    hit, nrm = C.surface(origin, direction)
    if hit is None:
        return None
    vi = C.kd.find(hit)[1]
    nrm = Vector(nrm).normalized()
    t1 = (Matrix.Rotation(seed * 1.7 + spin, 3, nrm) @ nrm.orthogonal()).normalized()
    t2 = nrm.cross(t1)
    B.blob(hit - nrm * size * flat * sink, (t1 * size * stretch, t2 * size * 0.85, nrm * size * flat), ROCK, seed=seed,
           subdiv=2, rough=0.22, faceted=True, how=int(vi))
    return hit


def extras():
    B = MP.Build("QuakeRocks")
    B.uvscale = 0.15
    k = 0
    for s, sh in ((1, C.SL), (-1, C.SR)):
        uh, ut = sh
        for t, size, st in ((0.02, 0.14, 1.5), (0.3, 0.1, 1.4)):
            k += 1
            place_rock(B, uh.lerp(ut, t) + Vector((s * 0.03, 0.03, 0.6)), (0, 0, -1), size, k, stretch=st)
        fh, ft = C.bone("forearm." + ("L" if s > 0 else "R"))
        for t, size in ((0.35, 0.1), (0.68, 0.09)):
            k += 1
            place_rock(B, fh.lerp(ft, t) + Vector((s * 0.35, 0.15, 0.3)), (-s * 0.6, -0.25, -0.5), size, k, stretch=1.5)
    for x, z, size in ((0.0, C.SZ + 0.0, 0.15), (-0.13, C.SZ - 0.13, 0.11), (0.13, C.SZ - 0.13, 0.11),
                       (0.0, C.SZ - 0.25, 0.09)):
        k += 1
        place_rock(B, Vector((x, 1.0, z)), (0, -1, 0.1), size, k, stretch=1.3)
    E = C.EYE
    for x, y, size in ((0.045, 0.02, 0.04), (-0.045, 0.02, 0.04), (0.0, 0.1, 0.06)):
        k += 1
        place_rock(B, Vector((x, E.y + y, E.z + 0.6)), (0, 0.05, -1), size, k, flat=0.6, sink=0.5)
    tv = np.where(np.isin(C.vmat, C.teeth_slots))[0]                          # molten fangs
    if len(tv):
        TP = C.P2[tv]
        for upper in (True, False):
            rows = tv[(TP[:, 2] > np.median(TP[:, 2])) == upper]
            for j in range(6):
                vi = rows[(j * 7919) % len(rows)]
                B.spike(Vector(C.P2[vi]), (0, -0.25, -1 if upper else 1), 0.032, 0.009, TEETH, how=int(vi))
    return B.object()


def hammers():
    out = []
    for s in ("L", "R"):
        h, Fd, Pm, S = C.hand_frame(s)
        B = MP.Build("W_hand.%s_Hammer" % s, skinned=False)
        B.uvscale = 0.12
        c = h + Fd * 0.14 - Pm * 0.01
        hx, hy, hz = 0.16, 0.11, 0.13
        B.box(c, Fd * hx, Pm * hy, S * hz, ROCK, bevel=0.045, smooth=True)
        rng = np.random.default_rng(3 if s == "L" else 4)
        for j in range(5):                                      # lumps so it reads as stone, not a crate
            a = rng.uniform(0, 2 * math.pi)
            q = c + Fd * rng.uniform(-0.08, 0.06) + (Pm * math.cos(a) * hy + S * math.sin(a) * hz) * 0.95
            nrm = (Pm * math.cos(a) + S * math.sin(a)).normalized()
            t1 = Fd
            B.blob(q, (t1 * 0.06, nrm.cross(t1) * 0.05, nrm * 0.03), ROCK, seed=10 + j, subdiv=1, rough=0.3)
        B.box(c - Fd * 0.06, Fd * 0.016, Pm * (hy + 0.012), S * (hz + 0.012), IRON, bevel=0.007)    # one iron band
        for j in range(4):                                      # four stone knuckles across the front
            q = c + Fd * (hx - 0.02) - Pm * (hy * 0.55) + S * (-0.09 + j * 0.06)
            B.blob(q, (Fd * 0.05, S * 0.034, Pm * 0.045), ROCK, seed=20 + j, subdiv=2, rough=0.12)
        B.blob(c + S * (hz * (1 if s == "L" else -1) * -0.9) + Fd * 0.05 + Pm * 0.04,
               (Fd * 0.07, Pm * 0.05, S * 0.04), ROCK, seed=30, subdiv=2, rough=0.15)          # the thumb
        kp = c + Fd * (hx + 0.012) - Pm * (hy * 0.55)           # iron knuckle-duster with spikes
        B.box(kp, Fd * 0.022, Pm * 0.04, S * (hz + 0.01), IRON, bevel=0.01)
        for j in range(4):
            B.spike(kp + Fd * 0.02 + S * (-0.09 + j * 0.06), (Fd - Pm * 0.25), 0.05, 0.02, IRON, rings=3, ring=8, sharp=0.7)
        B.lathe(h - Fd * 0.05, Fd, [(0, 0.074), (0.06, 0.08), (0.06, 0.066), (0.075, 0.066)], IRON, ring=14,
                cap0=False)                                       # wrist cuff
        out.append(B.object(pivot=h, rot=Matrix((Fd, Pm, S)).transposed()))
    return out


def dist_node(nb, vec, point):
    nd = nb.nt.nodes.new("ShaderNodeVectorMath")
    nd.operation = 'DISTANCE'
    nb.link(vec, nd.inputs[0])
    nd.inputs[1].default_value = point
    return nd.outputs["Value"]


def layers(nb):
    co = nb.warp(nb.co, 0.04, 3.0)
    core = nb.smoothstep(dist_node(nb, nb.co, (0.0, -0.18, C.SZ - 0.13)), 0.22, 0.04)     # furnace in the chest
    heat = nb.math('ADD', nb.smoothstep(nb.noise(co, 1.6, 2.0), 0.5, 0.72), core)
    big = nb.voronoi(co, 3.0, 'DISTANCE_TO_EDGE')["Distance"]
    small = nb.voronoi(co, 7.5, 'DISTANCE_TO_EDGE')["Distance"]
    c_big = nb.math('MULTIPLY', nb.smoothstep(big, 0.028, 0.007), nb.math('ADD', 0.3, nb.math('MULTIPLY', nb.smoothstep(heat, 0.12, 0.5), 0.7)))
    c_small = nb.math('MULTIPLY', nb.smoothstep(small, 0.014, 0.004), nb.smoothstep(heat, 0.65, 1.0))
    glow = nb.math('MAXIMUM', c_big, c_small)
    fissure = nb.smoothstep(small, 0.01, 0.002)
    return co, heat, glow, fissure, core


def body_albedo(nb):
    co, heat, glow, fissure, core = layers(nb)
    base = nb.ramp(nb.noise(co, 7.0, 6.0), [(0.25, (0.012, 0.011, 0.011)), (0.7, (0.055, 0.05, 0.046))])
    strata = nb.noise(nb.mul3(nb.co, 3, 3, 26), 3.0)
    base = nb.mix(base, nb.ramp(strata, [(0.4, (0.75, 0.75, 0.75)), (0.6, (1.2, 1.15, 1.1))]), 1.0, 'MULTIPLY')
    base = nb.mix(base, (0.003, 0.003, 0.003), nb.math('MULTIPLY', fissure, 0.8))
    base = nb.mix(base, (0.09, 0.03, 0.01), nb.math('MULTIPLY', nb.smoothstep(heat, 0.6, 1.2), 0.5))   # scorched near heat
    col = nb.mix(base, (0.35, 0.06, 0.01), glow)
    return nb.shade(col, 0.6, 0.07)


def body_glow(nb):
    co, heat, glow, fissure, core = layers(nb)
    hot = nb.mix((0, 0, 0), (1.0, 0.36, 0.05), glow)
    hot = nb.mix(hot, (1.0, 0.75, 0.3), nb.math('MULTIPLY', glow, core))     # white-hot in the core
    halo = nb.math('MULTIPLY', nb.smoothstep(heat, 0.7, 1.3), 0.12)
    return nb.mix(hot, (0.9, 0.22, 0.03), halo, 'ADD')


def build(T, prev):
    textures(T)
    MP.mat(ROCK, (1, 1, 1), rough=0.85, tex=os.path.join(T, "Quake_Rock.png"), emit=(1.6, 1.2, 1.0),
           emit_tex=os.path.join(T, "Quake_RockGlow.png"))
    MP.mat(IRON, (1, 1, 1), rough=0.5, metal=0.45, tex=os.path.join(T, "Quake_Iron.png"))
    ea, eg = MP.eye_texture(T, "Quake_EyeTex", (0.05, 0.035, 0.03), (1.0, 0.42, 0.04), (1.0, 0.9, 0.5), pupil_r=0.035)
    MP.mat(EYE, (1, 1, 1), rough=0.1, tex=ea, emit=(3.0, 3.0, 3.0), emit_tex=eg)
    MP.mat(TEETH, (0.9, 0.35, 0.05), rough=0.3, emit=(1.6, 0.45, 0.05))
    no_hands()
    C.load()
    shape()
    fur_slot = next(i for i, s in enumerate(C.names) if "Fur" in s)
    skin_slot = C.skin_slots[0]
    alb = F.bake({fur_slot: ("Quake_Body", body_albedo), skin_slot: ("Quake_Chest", body_albedo)})
    glo = F.bake({fur_slot: ("Quake_BodyGlow", body_glow), skin_slot: ("Quake_ChestGlow", body_glow)})
    MP.mat("Quake_Body", (1, 1, 1), rough=0.85, tex=alb[fur_slot], emit=(1.7, 1.25, 1.0), emit_tex=glo[fur_slot])
    MP.mat("Quake_Chest", (1, 1, 1), rough=0.8, tex=alb[skin_slot], emit=(1.9, 1.4, 1.1), emit_tex=glo[skin_slot])
    F.set_body_material(fur_slot, "Quake_Body")
    F.set_body_material(skin_slot, "Quake_Chest")
    for i, s in enumerate(C.names):
        if "Eye" in s:
            F.set_body_material(i, EYE)
        elif "Teeth" in s:
            F.set_body_material(i, TEETH)
    MP.join_into_body([extras()])
    F.export("Monster_Hammer.fbx", hammers())
    if prev:
        F.preview(prev, [((1.7, -3.1, 1.0), (0.1, 0, 0.4)), ((-1.8, -3.0, 0.9), (-0.1, 0, 0.4)),
                         ((1.6, 2.9, 1.2), (0, 0, 0.45))],
                  close=[((-1.8, -1.5, 0.45), (-1.1, -0.1, -0.05), 50), ((0.8, -1.3, 1.25), (0.0, -0.1, 0.92), 45)])
