"""BORER: a starved thing that has lived too long in the deepest mine. Pale blue skin over ribs, huge milky eyes and
bat ears, a dented yellow miner's helmet with a lamp still burning. His right hand is gone: a mining drill is bolted
onto the stump, its hoses running back to a tank on his back."""
import math, os
import numpy as np
from mathutils import Vector, Matrix
import mcommon as C
import mparts as MP
import mfinish as F
from mcommon import smooth, gauss, limb, scale_about

PAINT, STEEL, DARK, LAMP, EYE, TEETH = "Borer_Paint", "Borer_Steel", "Borer_Dark", "Borer_Lamp", "Borer_Eye", "Borer_Teeth"


def textures(T):
    h = w = 512
    n1, n2, n3 = MP.noise(h, w, 6, 21), MP.noise(h, w, 28, 22), MP.noise(h, w, 70, 23, 2)
    col = MP.lerp([0.62, 0.45, 0.03], [0.85, 0.66, 0.08], n1 * 0.6 + n3 * 0.4)
    chip = smooth(0.64, 0.69, n2 * 0.7 + n3 * 0.3)
    col = MP.lerp(col, [0.2, 0.19, 0.18], smooth(0.72, 0.76, n2 * 0.7 + n3 * 0.3))
    dirt = smooth(0.5, 0.9, MP.noise(h, w, 4, 24))
    col = MP.lerp(col, [0.25, 0.18, 0.08], dirt * 0.35)
    col *= (0.85 + 0.22 * n3)[..., None]
    MP.save_png(os.path.join(T, "Borer_Paint.png"), col)


def stump():
    gone = C.wsum(lambda nm: nm.endswith(".R") and nm.startswith(("hand", "thumb", "index", "middle"))) > 0.45
    F_ = C.frame("forearm.R")
    gone |= (F_[0] > 0.97) & (C.side_w(("forearm", "hand"), "R") > 0.2)
    C.delete_verts(gone)


def shape():
    D = C.D
    tz = C.P[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    yc = np.median(C.P[C.torso > 0.6, 1])
    band = smooth(z_lo + 0.0, z_lo + 0.1, C.Z) * smooth(C.SZ + 0.02, C.SZ - 0.1, C.Z)
    radial = np.stack([C.X, C.Y - yc, np.zeros(C.n)], 1)
    radial /= np.linalg.norm(radial, axis=1, keepdims=True) + 1e-9
    D -= radial * (0.035 * band * C.torso)[:, None]                         # starved: the torso pulled in
    front = np.clip(-C.N[:, 1] * 1.4 + np.abs(C.N[:, 0]) * 0.5, 0, 1)
    chest = smooth(z_lo + 0.1, z_lo + 0.18, C.Z) * smooth(C.SZ - 0.02, C.SZ - 0.1, C.Z)
    ribs = np.maximum(0, np.sin(2 * np.pi * (C.Z + 0.45 * np.abs(C.X)) / 0.05)) ** 3
    D += C.N * (0.024 * ribs * chest * front * C.torso)[:, None]
    D -= C.N * (0.01 * smooth(0.03, 0.0, np.abs(C.X)) * chest * (C.N[:, 1] < -0.3) * C.torso)[:, None]
    belly = gauss(C.Z, z_lo + 0.06, 0.06) * np.clip(-C.N[:, 1], 0, 1)
    D -= C.N * (0.025 * belly * C.torso)[:, None]                           # sunken belly
    spine = (C.N[:, 1] > 0.35) * smooth(0.05, 0.0, np.abs(C.X)) * C.torso
    D += C.N * (0.016 * np.maximum(0, np.sin(2 * np.pi * C.Z / 0.045)) ** 2 * spine)[:, None]
    for s in ("L", "R"):
        limb("upper_arm", s, ("upper_arm",), lambda u, cf, ct, a, r: -0.012 + 0.02 * gauss(u, 0.95, 0.07))
        limb("forearm", s, ("forearm",), (lambda u, cf, ct, a, r: 0.035 * gauss(u, 0.5, 0.35)) if s == "R" else
             (lambda u, cf, ct, a, r: -0.008 + 0.012 * gauss(u, 0.0, 0.08)))
    E = C.EYE
    eyes = np.isin(C.vmat, C.eye_slots).astype(float)
    for s, eb in ((1, C.eL), (-1, C.eR)):
        scale_about(eyes * (np.sign(C.X) == s), eb[0], 1.3)                 # huge cave eyes
    cheek = gauss(C.Z, E.z - 0.04, 0.025) * smooth(0.035, 0.075, np.abs(C.X)) * smooth(E.y + 0.09, E.y + 0.02, C.Y)
    D[:, 0] -= np.sign(C.X) * 0.014 * cheek * C.head * C.soft                 # hollow cheeks
    jw = C.jaw * C.soft
    D[:, 0] -= C.X * 0.12 * jw                                               # narrow chin
    D[:, 1] -= 0.012 * jw
    hv = (C.head > 0.6) & (C.soft > 0.5)
    xe = np.percentile(np.abs(C.X[hv]), 93)
    ears = hv & (C.Z > E.z - 0.07) & (C.Z < E.z + 0.08) & (C.Y > E.y + 0.05)
    em = ears.astype(float) * smooth(xe - 0.025, xe + 0.005, np.abs(C.X))
    up = smooth(E.z - 0.04, E.z + 0.06, C.Z)
    D[:, 0] += np.sign(C.X) * (0.06 + 0.04 * up) * em                         # big pointed bat ears
    D[:, 2] += 0.11 * em * up
    D[:, 1] += 0.035 * em * up
    for s in ("L",):                                                         # long bony fingers
        for dg in ("thumb", "index", "middle"):
            b = C.bone("%s_03.%s" % (dg, s))
            w3 = C.W.get("%s_03.%s" % (dg, s))
            if not b or w3 is None:
                continue
            h, t = np.array(b[0]), np.array(b[1])
            L = np.linalg.norm(t - h)
            d = (t - h) / (L + 1e-9)
            proj = (C.P - h) @ d / (L + 1e-9)
            D += np.outer(0.6 * L * smooth(0.2, 1.1, proj) * w3, d)
    C.menace(frown=0.016, brow=0.01, nose=0.02)
    C.apply_shape()


def head_dome():
    E = C.EYE
    hv = (C.head > 0.6) & (C.soft > 0.5) & (C.P2[:, 2] > E.z + 0.02)
    pts = C.P2[hv]
    cx, cy = float(np.median(pts[:, 0])), float(np.median(pts[:, 1]))
    top = float(pts[:, 2].max())
    core = pts[np.abs(pts[:, 0] - cx) < 0.085]
    r = float(np.percentile(np.hypot(core[:, 0] - cx, core[:, 1] - cy), 80))
    return Vector((cx, cy, E.z + 0.03)), r, top


def extras():
    B = MP.Build("BorerBits")
    B.uvscale = 0.08
    E = C.EYE
    base, r, top = head_dome()
    base = base + Vector((0, 0.01, 0.018))
    hgt = top - base.z + 0.012
    prof = [(0.0, r + 0.024), (0.007, r + 0.024), (0.011, r + 0.006)]
    for k in range(1, 9):
        a = k / 8 * math.pi / 2
        prof.append((0.011 + hgt * math.sin(a), (r + 0.006) * math.cos(a) + 0.004))
    axis = Vector((0, 0.18, 1)).normalized()                                 # tipped back a little
    B.lathe(base, axis, prof, PAINT, ring=20, how="head", cap0=False)
    B.lathe(base + axis * (hgt * 0.55), axis, [(0, r * 0.35), (0.004, r * 0.35)], PAINT, ring=10, how="head")
    for k in range(3):                                                       # a raised ridge front to back
        pass
    lamp_at = base + axis * (hgt * 0.45) + Vector((0, -(r + 0.01), 0))
    fwd = Vector((0, -1, 0.12)).normalized()
    B.lathe(lamp_at - fwd * 0.02, fwd, [(0, 0.03), (0.04, 0.032), (0.045, 0.036), (0.05, 0.036)], DARK, ring=14,
            how="head", cap1=False)
    B.lathe(lamp_at + fwd * 0.044, fwd, [(0, 0.03), (0.004, 0.026), (0.006, 0.0)], LAMP, ring=14, how="head", cap0=False)
    # chest harness: two crossing straps and a belt, the tank on the back
    tz = C.P2[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    yc = float(np.median(C.P2[C.torso > 0.6, 1]))

    def wrap(center, dirs, off):
        out, nr = [], []
        for d in dirs:
            d = Vector(d).normalized()
            hit, nrm = C.surface(center + d * 0.8, -d)
            if hit is None:
                continue
            vi = C.kd.find(hit)[1]
            if C.torso[vi] < 0.45:
                continue
            out.append(hit + nrm * off)
            nr.append(Vector(nrm))
        return out, nr
    for s in (-1, 1):
        c0 = Vector((0, yc, (C.SZ + z_lo) / 2))
        tilt = math.radians(38) * s
        dirs = [(math.cos(a) * math.cos(tilt), math.sin(a), math.cos(a) * math.sin(tilt)) for a in np.linspace(0, 2 * math.pi, 33)]
        loop, ln = wrap(c0, dirs, 0.008)
        if len(loop) > 6:
            B.tube(loop + loop[:1], 0.02, DARK, ring=4, how=None, caps=False, squash=0.3, up=ln + ln[:1])
    belt, bn = wrap(Vector((0, yc, z_lo + 0.07)), [(math.cos(a), math.sin(a), 0) for a in np.linspace(0, 2 * math.pi, 29)], 0.01)
    if len(belt) > 6:
        B.tube(belt + belt[:1], 0.024, DARK, ring=4, how=None, caps=False, squash=0.3, up=bn + bn[:1])
    hit, nrm = C.surface(Vector((0.0, 1.0, C.SZ - 0.12)), (0, -1, 0))
    tank = hit + Vector((0, 0.07, 0))
    B.lathe(tank - Vector((0, 0, 0.14)), (0, 0, 1), [(0, 0.0), (0.0, 0.05), (0.02, 0.065), (0.26, 0.065), (0.28, 0.05),
                                                      (0.3, 0.02), (0.32, 0.02), (0.32, 0.0)], PAINT, ring=16, how="chest")
    for z in (-0.08, 0.08):
        B.lathe(tank + Vector((0, 0, z)), (0, 0, 1), [(0, 0.068), (0.02, 0.068)], DARK, ring=16, how="chest")
    fh, ft = C.bone("forearm.R")
    fd = (ft - fh).normalized()
    uh, ut = C.bone("upper_arm.R")
    for k, side in enumerate((-0.025, 0.025)):
        path = [tank + Vector((-0.06, 0, 0.1 + side))]
        for t in (0.05, 0.4, 0.75):
            hit, nrm = C.surface(uh.lerp(ut, t) + Vector((side, 0.4, 0.3)), Vector((0, -0.8, -0.6)))
            if hit:
                path.append(hit + nrm * 0.018)
        for t in (0.25, 0.6, 0.9):
            hit, nrm = C.surface(fh.lerp(ft, t) + Vector((side, 0.4, 0.2)), Vector((0, -0.85, -0.5)))
            if hit:
                path.append(hit + nrm * 0.02)
        path.append(ft + Vector((0, 0.04, 0.03)) + fd * 0.03)
        B.tube(path, 0.011, DARK, ring=7, how=None)
    cable = [tank + Vector((0.05, 0, 0.16)), tank + Vector((0.08, -0.02, 0.3)), base + Vector((0.07, 0.07, 0.0))]
    B.tube(cable, 0.006, DARK, ring=5, how=None)
    # torn ears get a notch of dark, the left hand long black nails
    for dg in ("thumb", "index", "middle"):
        h, t = C.bone("%s_03.L" % dg)
        d = (t - h).normalized()
        B.spike(t + d * 0.02, d + Vector((0, 0, -0.2)), 0.05, 0.01, DARK, bend=(0, 0, -0.3), how="%s_03.L" % dg)
    return B.object()


def drill():
    h, Fd, Pm, S = C.hand_frame("R")
    rot = Matrix((Fd, Pm, S)).transposed()
    B = MP.Build("W_hand.R_Drill", skinned=False)
    B.lathe(h - Fd * 0.05, Fd, [(0, 0.074), (0.04, 0.074), (0.04, 0.064), (0.06, 0.064)], STEEL, ring=16, cap0=False)
    B.lathe(h + Fd * 0.01, Fd, [(0, 0.082), (0.02, 0.088), (0.17, 0.088), (0.19, 0.078), (0.21, 0.06)], PAINT, ring=20)
    for t in (0.06, 0.1, 0.14):                                             # rubber grip rings
        B.lathe(h + Fd * (0.01 + t), Fd, [(0, 0.091), (0.018, 0.091)], DARK, ring=20, cap0=False, cap1=False)
    for k in range(6):                                                      # vents
        a = k / 6 * 2 * math.pi
        q = h + Fd * 0.05 + (Pm * math.cos(a) + S * math.sin(a)) * 0.089
        B.box(q, Fd * 0.025, (Pm * math.cos(a) + S * math.sin(a)) * 0.004, (S * math.cos(a) - Pm * math.sin(a)) * 0.008, DARK)
    B.lathe(h + Fd * 0.22, Fd, [(0, 0.06), (0.03, 0.05), (0.05, 0.034), (0.07, 0.034)], STEEL, ring=16)
    B.tube([h + Fd * 0.04 - Pm * 0.09, h + Fd * 0.1 - Pm * 0.135, h + Fd * 0.18 - Pm * 0.09], 0.012, DARK, ring=8)
    body = B.object(pivot=h, rot=rot)
    root = h + Fd * 0.29
    Bb = MP.Build("W_hand.R_Bit", skinned=False)
    L = 0.42
    prof = [(0.0, 0.03), (0.03, 0.03)]
    for k in range(1, 37):
        t = 0.03 + (L - 0.03) * k / 36
        prof.append((t, 0.066 * (1 - (t - 0.03) / (L - 0.03)) ** 0.85 + 0.002))
    Bb.lathe(Vector((0, 0, 0)), Fd, prof, STEEL, ring=32,
             ripple=lambda t, a: 1.0 if t < 0.035 else 0.66 + 0.38 * (0.5 + 0.5 * math.cos(3 * a - t * 2 * math.pi / 0.11)) ** 2)
    Bb.lathe(Fd * (L - 0.03), Fd, [(0, 0.012), (0.04, 0.0)], DARK, ring=12)
    for v in Bb.bm.verts:                                                   # built at the origin: move to the bit's root
        v.co += root
    bit = Bb.object(pivot=root, rot=rot)
    return [body, bit]


def skin(nb, face, src):
    co = nb.warp(nb.co, 0.04, 3.0)
    base = nb.ramp(nb.noise(co, 8.0), [(0.25, (0.09, 0.11, 0.14) if not face else (0.1, 0.105, 0.125)),
                                        (0.75, (0.19, 0.22, 0.26) if not face else (0.19, 0.19, 0.22))])
    veins = nb.band(nb.noise(co, 9.0, 3.0), 0.5, 0.006)
    col = nb.mix(base, (0.04, 0.045, 0.1), nb.math('MULTIPLY', veins, 0.55))
    spots = nb.smoothstep(nb.voronoi(nb.co, 30.0, 'F1')["Distance"], 0.12, 0.05)
    col = nb.mix(col, (0.1, 0.06, 0.08), nb.math('MULTIPLY', spots, nb.smoothstep(nb.noise(co, 3.0), 0.5, 0.7)))
    x, y, z = nb.sep(nb.co)
    low = nb.smoothstep(z, 0.6, 0.15)
    dirt = nb.math('MULTIPLY', nb.smoothstep(nb.noise(co, 4.0, 4.0), 0.4, 0.75), nb.math('ADD', low, 0.35))
    col = nb.mix(col, (0.018, 0.014, 0.01), nb.math('MULTIPLY', dirt, 0.7))
    for ex in (C.eL[0], C.eR[0]):                                           # dark sunken sockets
        col = nb.mix(col, (0.025, 0.015, 0.025), nb.math('MULTIPLY', nb.smoothstep(dist_node(nb, nb.co, tuple(ex)), 0.07, 0.03), 0.85))
    E = C.EYE
    mouth = nb.smoothstep(dist_node(nb, nb.co, (0.0, E.y - 0.035, E.z - 0.075)), 0.055, 0.02)
    col = nb.mix(col, (0.11, 0.025, 0.035), nb.math('MULTIPLY', mouth, 0.8))
    if src:
        col = nb.mix(col, nb.mix((0.9, 0.9, 0.9), nb.lum(nb.image(src)), 0.3 if not face else 0.15), 1.0, 'MULTIPLY')
    return nb.shade(col, 0.6, 0.06)


def dist_node(nb, vec, point):
    nd = nb.nt.nodes.new("ShaderNodeVectorMath")
    nd.operation = 'DISTANCE'
    nb.link(vec, nd.inputs[0])
    nd.inputs[1].default_value = point
    return nd.outputs["Value"]


def build(T, prev):
    textures(T)
    MP.mat(PAINT, (1, 1, 1), rough=0.5, metal=0.05, tex=os.path.join(T, "Borer_Paint.png"))
    MP.mat(STEEL, (0.62, 0.63, 0.66), rough=0.3, metal=0.6)
    MP.mat(DARK, (0.06, 0.055, 0.05), rough=0.7)
    MP.mat(LAMP, (1.0, 0.95, 0.8), rough=0.1, emit=(4.0, 3.6, 2.6))
    ea, eg = MP.eye_texture(T, "Borer_EyeTex", (0.5, 0.56, 0.52), (0.72, 0.8, 0.74), (0.9, 0.96, 0.92),
                            pupil=(0.56, 0.62, 0.58), glow_sclera=0.55)
    MP.mat(EYE, (1, 1, 1), rough=0.08, tex=ea, emit=(0.8, 1.5, 1.05), emit_tex=eg)
    MP.mat(TEETH, (0.55, 0.52, 0.42), rough=0.45)
    stump()
    C.load()
    shape()
    fur_slot = next(i for i, s in enumerate(C.names) if "Fur" in s)
    skin_slot = C.skin_slots[0]
    fur_src, skin_src = F.source_image("furgray"), F.source_image("skin")
    paths = F.bake({fur_slot: ("Borer_Skin", lambda nb: skin(nb, False, fur_src)),
                    skin_slot: ("Borer_Face", lambda nb: skin(nb, True, skin_src))})
    MP.mat("Borer_Skin", (1, 1, 1), rough=0.78, tex=paths[fur_slot])
    MP.mat("Borer_Face", (1, 1, 1), rough=0.72, tex=paths[skin_slot])
    F.set_body_material(fur_slot, "Borer_Skin")
    F.set_body_material(skin_slot, "Borer_Face")
    for i, s in enumerate(C.names):
        if "Eye" in s:
            F.set_body_material(i, EYE)
        elif "Teeth" in s:
            F.set_body_material(i, TEETH)
    MP.join_into_body([extras()])
    F.export("Monster_Drill.fbx", drill())
    if prev:
        F.preview(prev, [((-1.7, -3.1, 1.0), (-0.15, 0, 0.4)), ((1.7, -3.0, 0.9), (0.1, 0, 0.45)),
                         ((1.6, 2.9, 1.2), (0, 0, 0.45))],
                  close=[((-2.0, -1.2, 0.35), (-1.25, 0.0, -0.18), 50), ((-0.7, -1.2, 1.2), (0.0, -0.1, 0.98), 45)])
