"""STALKER: a lean hunter in glossy black-violet chitin, its skull swept back into horns, a row of blades down its
spine, six glowing eyes. Every finger ends in a long curved bone claw that curls when it grabs."""
import math, os
import numpy as np
from mathutils import Vector, Matrix
import mcommon as C
import mparts as MP
import mfinish as F
from mcommon import smooth, gauss, limb, scale_about

PLATE, CLAW, EYE, TEETH = "Stalker_Plate", "Stalker_Claw", "Stalker_Eye", "Stalker_Teeth"


def textures(T):
    h = w = 512
    n1, n2, n3 = MP.noise(h, w, 5, 31), MP.noise(h, w, 20, 32), MP.noise(h, w, 64, 33, 2)
    col = MP.lerp([0.03, 0.02, 0.04], [0.13, 0.07, 0.17], n1 * 0.6 + n2 * 0.25 + n3 * 0.15)
    ridge = np.abs(np.sin((np.arange(h)[:, None] / h) * 2 * np.pi * 6 + n1 * 3))
    col *= (0.75 + 0.4 * ridge ** 4)[..., None]
    MP.save_png(os.path.join(T, "Stalker_Plate.png"), col)


def shape():
    D = C.D
    tz = C.P[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    yc = np.median(C.P[C.torso > 0.6, 1])
    radial = np.stack([C.X, C.Y - yc, np.zeros(C.n)], 1)
    radial /= np.linalg.norm(radial, axis=1, keepdims=True) + 1e-9
    waist = gauss(C.Z, z_lo + 0.1, 0.1)
    D -= radial * (0.05 * waist * C.torso)[:, None]                          # wasp waist
    sh = gauss(C.Z, C.SZ - 0.02, 0.08) * smooth(0.08, 0.2, np.abs(C.X))
    D[:, 0] += np.sign(C.X) * 0.03 * sh * (C.torso + C.arm * 0.5)           # wide, sharp shoulders
    D[:, 2] += 0.02 * sh * (C.torso + C.arm * 0.5)
    chest = np.clip(-C.N[:, 1], 0, 1) * gauss(C.Z, C.SZ - 0.08, 0.08)
    D += C.N * (0.02 * chest * C.torso)[:, None]
    for s in ("L", "R"):
        limb("upper_arm", s, ("upper_arm",), lambda u, cf, ct, a, r: -0.01 + 0.03 * gauss(u, 0.1, 0.12))
        limb("forearm", s, ("forearm",), lambda u, cf, ct, a, r: -0.004 + 0.018 * gauss(u, 0.15, 0.15))
        for dg in ("thumb", "index", "middle"):                              # long fingers
            for seg, k in (("02", 0.35), ("03", 0.5)):
                b = C.bone("%s_%s.%s" % (dg, seg, s))
                w3 = C.W.get("%s_%s.%s" % (dg, seg, s))
                if not b or w3 is None:
                    continue
                h, t = np.array(b[0]), np.array(b[1])
                L = np.linalg.norm(t - h)
                d = (t - h) / (L + 1e-9)
                proj = (C.P - h) @ d / (L + 1e-9)
                D += np.outer(k * L * smooth(0.0, 1.0, proj) * w3, d)
    E = C.EYE
    hw = C.head * C.soft * (1 - C.jaw)
    behind = smooth(E.y + 0.04, E.y + 0.2, C.Y) * smooth(E.z - 0.02, E.z + 0.08, C.Z)
    D[:, 1] += 0.09 * behind * hw                                            # the skull swept back...
    D[:, 2] += 0.05 * behind * hw                                            # ...and up into a crest
    D[:, 0] -= C.X * 0.25 * behind * hw                                      # narrow at the back
    cheek = gauss(C.Z, E.z - 0.035, 0.02) * smooth(0.04, 0.08, np.abs(C.X)) * smooth(E.y + 0.08, E.y + 0.02, C.Y)
    D[:, 0] -= np.sign(C.X) * 0.012 * cheek * C.head * C.soft
    jw = C.jaw * C.soft
    D[:, 1] -= 0.03 * jw * smooth(E.y + 0.05, E.y - 0.05, C.Y)               # a longer, pointed jaw
    D[:, 0] -= C.X * 0.15 * jw
    brow = gauss(C.Z, E.z + 0.03, 0.02) * smooth(E.y + 0.05, E.y - 0.01, C.Y)
    D[:, 2] -= 0.01 * brow * C.head * C.soft * smooth(0.0, 0.06, np.abs(C.X))   # angled brow
    C.menace(frown=0.01, brow=0.014, nose=0.024)
    C.apply_shape()


def blade(B, path, r0, up, m, how, squash=0.28, ring=6):
    """A flat tapering blade along a path (thin across 'up')."""
    n = len(path)
    radii = [r0 * (1 - k / (n - 1)) ** 0.9 + 0.0015 for k in range(n)]
    B.tube(path, radii, m, ring=ring, how=how, caps=True, squash=squash, up=up)


def extras():
    B = MP.Build("StalkerBits")
    E = C.EYE
    # spine blades from the back of the skull to the lower back
    tz = C.P2[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    for k in range(8):
        z = C.SZ + 0.06 - k * 0.062
        hit, nrm = C.surface(Vector((0, 1.0, z)), (0, -1, 0))
        if hit is None:
            continue
        nrm = Vector(nrm)
        L = 0.22 - k * 0.014
        up = Vector((1, 0, 0))
        d = (nrm + Vector((0, 0, 0.9))).normalized()
        path = [hit - nrm * 0.012 + d * L * t + Vector((0, 0.35, -0.1)) * L * t * t for t in np.linspace(0, 1, 7)]
        blade(B, path, 0.05 - k * 0.003, up, PLATE, int(C.kd.find(hit)[1]), squash=0.22, ring=8)
    # swept-back horns from the crest
    hv = (C.head > 0.6) & (C.soft > 0.5)
    for s in (-1, 1):
        cand = hv & (np.sign(C.X) == s) & (np.abs(C.X) > 0.025) & (np.abs(C.X) < 0.07)
        if not np.any(cand):
            continue
        idx = np.where(cand)[0]
        vi = idx[np.argmax(C.P2[idx, 1] + C.P2[idx, 2] * 0.6)]
        p0 = Vector(C.P2[vi])
        d = Vector((s * 0.25, 0.85, 0.45)).normalized()
        B.spike(p0 - d * 0.03, d, 0.32, 0.034, PLATE, bend=(s * 0.1, 0.25, -0.45), rings=8, ring=10, how="head")
    # shoulder guards: layered blades sweeping up and back from the top of each shoulder
    for s, shb in ((1, C.SL), (-1, C.SR)):
        uh, ut = shb
        for j, (t, L, r0) in enumerate(((0.0, 0.25, 0.065), (0.16, 0.21, 0.058), (0.32, 0.16, 0.048))):
            q = uh.lerp(ut, t)
            hit, nrm = C.surface(q + Vector((0, 0.02, 0.5)), (0, 0, -1))
            if hit is None:
                continue
            d = Vector((s * 0.35, 0.75, 0.55)).normalized()
            path = [hit - Vector(nrm) * 0.012 + d * L * k + Vector((0, 0.04, -0.03)) * k * k for k in np.linspace(0, 1, 7)]
            blade(B, path, r0, Vector((0, 0, 1)).cross(d).normalized(), PLATE, int(C.kd.find(hit)[1]), squash=0.3, ring=8)
        fh, ft = C.bone("forearm." + ("L" if s > 0 else "R"))     # elbow spurs and a fin down the forearm
        hit, nrm = C.surface(fh + Vector((0, 0.4, 0.05)), (0, -1, -0.1))
        if hit:
            d = (Vector(nrm) * 0.6 + (fh - ft).normalized() * 0.8).normalized()
            path = [hit - Vector(nrm) * 0.01 + d * 0.16 * t for t in np.linspace(0, 1, 6)]
            blade(B, path, 0.03, (ft - fh).normalized().cross(Vector(nrm)), PLATE, "forearm." + ("L" if s > 0 else "R"))
    # a chitin plate over the snout, brow to lip (no more gorilla nose)
    def snout(u, v):
        x = (u - 0.5) * (0.075 - 0.03 * v)
        z = E.z + 0.035 - v * 0.085
        hit, nrm = C.surface(Vector((x, E.y - 0.5, z)), (0, 1, 0))
        if hit is None:
            return Vector((x, E.y - 0.05, z)), Vector((0, -1, 0))
        return hit + Vector(nrm) * (0.007 + 0.006 * math.sin(v * math.pi)), Vector(nrm)
    B.shell(snout, np.linspace(0, 1, 6), np.linspace(0, 1, 7), PLATE, how="head", thick=0.01)
    for s in (-1, 1):                                        # ridges from the plate over the brows
        p0, n0 = snout(0.5 + s * 0.45, 0.05)
        B.spike(p0, Vector((s * 0.6, 0.3, 0.7)), 0.07, 0.012, PLATE, bend=(s * 0.2, 0.4, 0.1), rings=5, ring=6, how="head")
    # mandible tusks at the corners of the jaw (they move with it)
    tv = np.where(np.isin(C.vmat, C.teeth_slots))[0]
    if len(tv):
        low = tv[C.P2[tv, 2] < np.median(C.P2[tv, 2])]
        for s in (-1, 1):
            side = low[(C.P2[low, 0] * s) > 0]
            if len(side):
                vi = side[np.argmax(np.abs(C.P2[side, 0]))]
                p0 = Vector(C.P2[vi]) + Vector((s * 0.01, 0.0, -0.005))
                B.spike(p0, (s * 0.35, -0.8, 0.15), 0.1, 0.018, CLAW, bend=(-s * 0.4, -0.1, 0.3), rings=7, ring=8, how=int(vi))
    # four extra eyes over the real ones (they swell with the real ones when it screams)
    for s, eb in ((1, C.eL), (-1, C.eR)):
        ev = np.isin(C.vmat, C.eye_slots) & (np.sign(C.X) == s)
        if not np.any(ev):
            continue
        front = Vector(C.P2[ev][np.argmin(C.P2[ev][:, 1])])
        for dx, dz, rr in ((0.012, 0.035, 0.011), (-0.018, 0.05, 0.008)):
            c = front + Vector((s * dx, 0.012, dz))
            hit, nrm = C.surface(c + Vector((0, -0.3, 0)), (0, 1, 0))
            if hit:
                c = hit + Vector(nrm) * rr * 0.3
            B.blob(c, (Vector((rr, 0, 0)), Vector((0, rr, 0)), Vector((0, 0, rr))), EYE, seed=1, subdiv=2, rough=0.0,
                   faceted=False, how="eye." + ("L" if s > 0 else "R"))
    return B.object()


def claws():
    out = []
    for s in ("L", "R"):
        h, Fd, Pm, S = C.hand_frame(s)
        for dg in ("thumb", "index", "middle"):
            b0, b1 = C.bone("%s_03.%s" % (dg, s))
            d = (b1 - b0).normalized()
            pm = (Pm - d * Pm.dot(d)).normalized()
            side = d.cross(pm).normalized()
            L = 0.32 if dg == "thumb" else 0.47
            tip = b1 + d * 0.012
            B = MP.Build("W_%s_03.%s_Claw" % (dg, s), skinned=False)
            B.lathe(b1 - d * 0.03, d, [(0, 0.017), (0.035, 0.019), (0.045, 0.016)], PLATE, ring=10, cap0=True)
            path = [tip + d * L * t + pm * L * 0.42 * t * t for t in np.linspace(0, 1, 10)]
            radii = [0.025 * (1 - t) ** 0.8 + 0.0012 for t in np.linspace(0, 1, 10)]
            B.tube(path, radii, CLAW, ring=8, squash=0.38, up=side)
            out.append(B.object(pivot=b0, rot=Matrix((d, pm, side)).transposed()))
    return out


def chitin(nb, belly, src):
    co = nb.warp(nb.co, 0.05, 2.5)
    cells = nb.voronoi(co, 4.2, 'F1')
    edge = nb.voronoi(co, 4.2, 'DISTANCE_TO_EDGE')["Distance"]
    shade = nb.smoothstep(edge, 0.0, 0.09)                                  # plates swell toward their middle
    cid = nb.sep(cells["Color"])[0]
    base = nb.ramp(cid, [(0.0, (0.016, 0.01, 0.022)), (0.5, (0.035, 0.018, 0.05)), (1.0, (0.022, 0.012, 0.03))])
    col = nb.mix((0.003, 0.002, 0.004), base, shade)
    sheen = nb.math('MULTIPLY', nb.smoothstep(edge, 0.05, 0.12), nb.smoothstep(nb.noise(co, 3.0), 0.5, 0.75))
    col = nb.mix(col, (0.09, 0.04, 0.12), nb.math('MULTIPLY', sheen, 0.6))
    seam = nb.math('LESS_THAN', edge, 0.007)
    col = nb.mix(col, (0.3, 0.015, 0.12), nb.math('MULTIPLY', seam, nb.smoothstep(nb.noise(co, 6.0), 0.55, 0.65)))
    if belly:
        x, y, z = nb.sep(nb.co)
        bands = nb.math('SINE', nb.math('MULTIPLY', z, 90.0, clamp=False), clamp=False)
        col = nb.mix(col, (0.06, 0.035, 0.07), nb.math('MULTIPLY', nb.smoothstep(bands, 0.2, 0.9), 0.55))
    if src:
        col = nb.mix(col, nb.mix((0.92, 0.92, 0.92), nb.image(src), 0.25), 1.0, 'MULTIPLY')
    return nb.shade(col, 0.5, 0.06)


def build(T, prev):
    textures(T)
    MP.mat(PLATE, (0.55, 0.55, 0.55), rough=0.28, metal=0.1, tex=os.path.join(T, "Stalker_Plate.png"))
    MP.mat(CLAW, (0.86, 0.82, 0.72), rough=0.25, metal=0.05)
    ea, eg = MP.eye_texture(T, "Stalker_EyeTex", (0.012, 0.004, 0.014), (0.95, 0.1, 0.6), (1.0, 0.65, 0.95), pupil_r=0.03)
    MP.mat(EYE, (1, 1, 1), rough=0.05, tex=ea, emit=(2.8, 2.8, 2.8), emit_tex=eg)
    MP.mat(TEETH, (0.8, 0.76, 0.66), rough=0.3)
    shape()
    fur_slot = next(i for i, s in enumerate(C.names) if "Fur" in s)
    skin_slot = C.skin_slots[0]
    fur_src, skin_src = F.source_image("furgray"), F.source_image("skin")
    paths = F.bake({fur_slot: ("Stalker_Chitin", lambda nb: chitin(nb, False, fur_src)),
                    skin_slot: ("Stalker_Belly", lambda nb: chitin(nb, True, skin_src))})
    MP.mat("Stalker_Chitin", (1, 1, 1), rough=0.36, metal=0.1, tex=paths[fur_slot])
    MP.mat("Stalker_Belly", (1, 1, 1), rough=0.38, metal=0.05, tex=paths[skin_slot])
    F.set_body_material(fur_slot, "Stalker_Chitin")
    F.set_body_material(skin_slot, "Stalker_Belly")
    for i, s in enumerate(C.names):
        if "Eye" in s:
            F.set_body_material(i, EYE)
        elif "Teeth" in s:
            F.set_body_material(i, TEETH)
    MP.join_into_body([extras()])
    F.export("Monster_Claws.fbx", claws())
    if prev:
        F.preview(prev, [((1.7, -3.1, 1.0), (0.1, 0, 0.45)), ((-3.4, -0.8, 1.0), (-0.2, 0, 0.5)),
                         ((1.6, 2.9, 1.3), (0, 0, 0.5))],
                  close=[((1.9, -1.4, 0.4), (1.15, -0.1, -0.12), 50), ((-0.8, -1.2, 1.25), (0.0, -0.05, 1.0), 45)])
