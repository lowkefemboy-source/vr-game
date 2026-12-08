"""RIPSAW: a patchwork creature sewn together from many bodies. His right hand was cut off and a red chainsaw is
clamped to the stump, fed by hoses from an engine strapped to his back, which smokes through two stacks behind his
shoulders. A bolted plate on his skull, a lens ring round one eye, an underbite of yellow tusks."""
import math, os
import numpy as np
from mathutils import Vector, Matrix
import mcommon as C
import mparts as MP
import mfinish as F
from mcommon import smooth, gauss, limb, scale_about

PAINT, STEEL, DARK, CHAIN = "Saw_Paint", "Saw_Steel", "Saw_Dark", "Saw_Chain"
STRAP, TEETH, EYE = "Saw_Strap", "Saw_Teeth", "Saw_Eye"


def textures(T):
    h = w = 512
    n1, n2, n3 = MP.noise(h, w, 6, 1), MP.noise(h, w, 26, 2), MP.noise(h, w, 60, 3, 2)
    col = MP.lerp([0.5, 0.07, 0.03], [0.74, 0.16, 0.05], n1 * 0.7 + n3 * 0.3)
    chip = smooth(0.66, 0.7, n2 * 0.7 + n3 * 0.3)
    col = MP.lerp(col, [0.13, 0.12, 0.11], chip)
    rust = smooth(0.7, 0.8, MP.noise(h, w, 9, 4))
    col = MP.lerp(col, [0.28, 0.11, 0.05], rust * 0.8)
    col *= (0.82 + 0.25 * n3)[..., None]
    MP.save_png(os.path.join(T, "Saw_Paint.png"), col)
    lea = MP.lerp([0.12, 0.075, 0.05], [0.22, 0.14, 0.085], MP.noise(h, w, 14, 5))
    scratch = (np.abs(MP.noise(h, w, 30, 6) - 0.5) < 0.01)
    lea = np.where(scratch[..., None], lea * 0.6, lea)
    blood = smooth(0.64, 0.7, MP.noise(h, w, 7, 7) * 0.75 + n3 * 0.25)
    lea = MP.lerp(lea, [0.18, 0.01, 0.01], blood * 0.9)
    MP.save_png(os.path.join(T, "Saw_Strap.png"), lea)
    st = MP.lerp([0.5, 0.51, 0.53], [0.68, 0.69, 0.72], MP.noise(h, w, 3, 8) * 0.4 + np.abs(np.sin(np.arange(w)[None, :] * 0.9)) * 0.1 + n3 * 0.2)
    bl = smooth(0.58, 0.64, MP.noise(h, w, 8, 9) * 0.7 + n3 * 0.3)
    st = MP.lerp(st, [0.22, 0.01, 0.01], bl)
    st = MP.lerp(st, [0.1, 0.004, 0.004], smooth(0.7, 0.74, MP.noise(h, w, 8, 9)))
    MP.save_png(os.path.join(T, "Saw_Steel.png"), st)
    # the chain: links along the inside, a cutter tooth on every link (alpha = shape), four links per tile
    H, Wd = 64, 512
    r = np.arange(H)[:, None] + 0.5
    c = np.arange(Wd)[None, :] + 0.5
    vv = 1.0 - r / H
    uu = (c / Wd * 4.0) % 1.0
    link = (vv > 0.05) & (vv < 0.46) & (np.abs(uu - 0.5) < 0.47)
    rivet = ((uu - 0.22) ** 2 + ((vv - 0.25) * 0.6) ** 2 < 0.004) | ((uu - 0.78) ** 2 + ((vv - 0.25) * 0.6) ** 2 < 0.004)
    top = 0.98 - 0.5 * np.clip((uu - 0.14) / 0.62, 0, 1)
    tooth = (vv >= 0.4) & (uu > 0.12) & (uu < 0.8) & (vv < top)
    gullet = ((uu - 0.86) ** 2 + ((vv - 0.58) * 0.8) ** 2) < 0.012
    tooth &= ~gullet
    edge = tooth & (uu < 0.22)
    rgb = np.zeros((H, Wd, 3)) + 0.3
    rgb = np.where(link[..., None], [0.3, 0.3, 0.32], rgb)
    rgb = np.where(rivet[..., None], [0.6, 0.6, 0.62], rgb)
    rgb = np.where(tooth[..., None], [0.8, 0.8, 0.82], rgb)
    rgb = np.where(edge[..., None], [0.97, 0.97, 0.99], rgb)
    MP.save_png(os.path.join(T, "Saw_Chain.png"), rgb, (link | tooth).astype(float))


def stump():
    """The right hand and fingers come off; the saw's clamp covers the wrist."""
    gone = C.wsum(lambda nm: nm.endswith(".R") and nm.startswith(("hand", "thumb", "index", "middle"))) > 0.45
    F_ = C.frame("forearm.R")
    gone |= (F_[0] > 0.97) & (C.side_w(("forearm", "hand"), "R") > 0.2)
    C.delete_verts(gone)


def shape():
    D = C.D
    tz = C.P[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    front = np.clip(-C.N[:, 1], 0, 1)
    D += C.N * (0.05 * gauss(C.Z, z_lo + 0.13, 0.11) * front ** 1.2 * C.torso)[:, None]        # gut
    D += C.N * (0.03 * gauss(C.Z, C.SZ - 0.1, 0.1) * C.torso)[:, None]
    trap = gauss(C.Z, C.SZ + 0.03, 0.07) * smooth(0.05, 0.14, np.abs(C.X)) * smooth(0.3, 0.16, np.abs(C.X))
    D[:, 2] += 0.055 * trap * (C.torso + C.arm * 0.5)                                         # shoulders up round the head
    back = np.clip(C.N[:, 1], 0, 1) * gauss(C.Z, C.SZ + 0.0, 0.11) * smooth(0.22, 0.0, np.abs(C.X))
    D += C.N * (0.075 * back * C.torso)[:, None]                                              # hump
    for s, k in (("R", 1.4), ("L", 1.0)):
        limb("upper_arm", s, ("upper_arm",), lambda u, cf, ct, a, r, k=k: k * (
            0.03 + 0.06 * gauss(u, 0.5, 0.25) * np.clip(cf, 0, 1) + 0.05 * gauss(u, 0.45, 0.3) * np.clip(-cf, 0, 1)
            + 0.07 * gauss(u, 0.08, 0.14)))
        limb("forearm", s, ("forearm",), lambda u, cf, ct, a, r, k=k: k * (
            0.05 * gauss(u, 0.3, 0.3) + 0.04 * gauss(u, 0.25, 0.22) * np.clip(ct, 0, 1)) - 0.012 * smooth(0.75, 1.0, u))
    limb("hand", "L", ("hand",), lambda u, cf, ct, a, r: 0.25 * r)
    E = C.EYE
    scale_about(C.head * C.soft * (1 - C.jaw), Vector((0, E.y + 0.1, E.z)), 0.92)
    jw = C.jaw * C.soft
    D[:, 1] -= 0.035 * jw                                                                     # underbite
    D[:, 2] -= 0.012 * jw
    D[:, 0] += np.sign(C.X) * 0.016 * jw
    nose = gauss(C.Z, E.z - 0.03, 0.022) * smooth(E.y + 0.02, E.y - 0.03, C.Y) * smooth(0.06, 0.02, np.abs(C.X))
    D[:, 1] += 0.022 * nose * (1 - C.jaw) * C.soft                                            # flat, broken nose
    brow = gauss(C.Z, E.z + 0.03, 0.02) * smooth(E.y + 0.05, E.y - 0.01, C.Y)
    D[:, 1] -= 0.016 * brow * C.head * C.soft
    top = smooth(E.z + 0.04, E.z + 0.15, C.Z)
    D += C.N * (0.012 * top * C.head * np.sin(C.X * 60 + 1) * np.sin(C.Y * 55))[:, None]
    eyes = np.isin(C.vmat, C.eye_slots).astype(float)
    scale_about(eyes * (C.X > 0), C.eL[0], 0.8)                                               # one shrunken eye
    C.menace(frown=0.014, brow=0.014)
    C.apply_shape()


def forearm_radius(s, u):
    Fr = C.frame("forearm." + s)
    near = (np.abs(Fr[0] - u) < 0.05) & (C.side_w(("forearm",), s) > 0.5)
    return float(np.median(Fr[5][near])) if np.any(near) else 0.06


def ring_around(B, center, axis, r, thick, m, how, k=18):
    x, y = B.ring_frame(axis)
    pts = [center + (x * math.cos(a) + y * math.sin(a)) * r for a in np.linspace(0, 2 * math.pi, k + 1)]
    B.tube(pts, thick, m, ring=6, how=how, caps=False)
    return x, y


def wrap(center, axis_dirs, off, skip_head=True, torso_only=False):
    """Points where rays toward center (from each direction) meet the body, lifted off it by off."""
    out = []
    for d in axis_dirs:
        d = Vector(d).normalized()
        hit, nrm = C.surface(center + d * 0.8, -d)
        if hit is None:
            continue
        vi = C.kd.find(hit)[1]
        if skip_head and C.head[vi] > 0.3:
            continue
        if torso_only and C.torso[vi] < 0.5:
            continue
        out.append(hit + nrm * off)
    return out


def extras():
    B = MP.Build("SawBits")
    fh, ft = C.bone("forearm.R")
    fd = (ft - fh).normalized()
    for u in (0.5, 0.85):                                    # clamps biting into the saw arm, with bolts
        c = fh.lerp(ft, u)
        r = forearm_radius("R", u) * 0.96 + 0.004
        x, y = ring_around(B, c, fd, r, 0.012, DARK, "forearm.R")
        for a in (0.4, 2.5, 4.6):
            dv = x * math.cos(a) + y * math.sin(a)
            B.spike(c + dv * (r + 0.008), dv, 0.022, 0.011, STEEL, rings=2, ring=6, how="forearm.R", sharp=0.2)
    # engine on the back: block, fins, two smoking stacks rising behind the shoulders
    hit, nrm = C.surface(Vector((0.0, 1.0, C.SZ - 0.05)), (0, -1, 0))
    eng = hit + Vector((0, 0.075, 0))
    B.box(eng, Vector((0.13, 0, 0)), Vector((0, 0.07, 0)), Vector((0, 0, 0.1)), PAINT, bevel=0.03, how="chest", smooth=True)
    B.box(eng + Vector((0, -0.07, 0)), Vector((0.15, 0, 0)), Vector((0, 0.012, 0)), Vector((0, 0, 0.12)), DARK,
          bevel=0.008, how="chest")
    for k in range(6):
        B.box(eng + Vector((-0.1 + k * 0.04, 0.072, 0.0)), Vector((0.006, 0, 0)), Vector((0, 0.012, 0)),
              Vector((0, 0, 0.085)), DARK, how="chest")
    for s in (-1, 1):
        base = eng + Vector((s * 0.085, 0.02, 0.09))
        stack = [base, base + Vector((s * 0.02, 0.03, 0.12)), base + Vector((s * 0.045, 0.06, 0.26)),
                 base + Vector((s * 0.06, 0.08, 0.34))]
        B.tube(stack, [0.026, 0.024, 0.022, 0.024], DARK, ring=10, how="chest")
        B.lathe(stack[-1] + Vector((0, 0, -0.01)), (s * 0.15, 0.2, 1), [(0, 0.03), (0.05, 0.034), (0.05, 0.022),
                                                                         (0.012, 0.02)], STEEL, ring=10, how="chest",
                cap1=False)
    # straps holding the engine: over each shoulder and round the waist
    tz = C.P2[C.torso > 0.6, 2]
    z_lo = np.percentile(tz, 4)
    yc = float(np.median(C.P2[C.torso > 0.6, 1]))
    belt = wrap(Vector((0, yc, z_lo + 0.13)), [(math.cos(a), math.sin(a), 0) for a in np.linspace(0, 2 * math.pi, 25)], 0.012, torso_only=True)
    if len(belt) > 6:
        B.tube(belt + belt[:1], 0.016, STRAP, ring=4, how=None, caps=False, squash=0.45, up=(0, 0, 1))
    for s in (-1, 1):
        sh = (C.SL if s > 0 else C.SR)[0]
        c0 = Vector((s * 0.12, yc, C.SZ - 0.12))
        dirs = [(s * math.sin(a) * 0.35, -math.cos(a), math.sin(a)) for a in np.linspace(0.15, math.pi - 0.15, 12)]
        strap = wrap(c0, dirs, 0.011)
        if len(strap) > 4:
            B.tube(strap, 0.017, STRAP, ring=4, how=None, caps=False, squash=0.4)
    # hoses from the engine over the shoulder and along the arm into the saw
    uh, ut = C.bone("upper_arm.R")
    for k, side in enumerate((-0.03, 0.0, 0.03)):
        path = [eng + Vector((-0.12, 0.0, 0.03 + side))]
        for t in (0.05, 0.35, 0.65, 0.95):
            hit, nrm = C.surface(uh.lerp(ut, t) + Vector((side, 0.4, 0.3)), Vector((0, -0.8, -0.6)))
            if hit:
                path.append(hit + nrm * 0.02)
        for t in (0.2, 0.5, 0.8):
            hit, nrm = C.surface(fh.lerp(ft, t) + Vector((side, 0.4, 0.2)), Vector((0, -0.85, -0.5)))
            if hit:
                path.append(hit + nrm * 0.022)
        path.append(ft + Vector((0, 0.04, 0.035)) + fd * 0.03)
        B.tube(path, 0.013 if k != 1 else 0.008, DARK if k != 1 else PAINT, ring=7, how=None)
    # bolted plate on the skull, a lens ring round the big eye, staples on the scalp seams
    E = C.EYE

    def plate(u, v):
        p0 = Vector((0.005 + u * 0.1, E.y + 0.03 + v * 0.15, E.z + 0.5))
        hit, nrm = C.surface(p0, (0, 0, -1))
        if hit is None:
            return Vector((p0.x, p0.y, E.z + 0.1)), Vector((0, 0, 1))
        return hit + nrm * 0.006, nrm
    B.shell(plate, np.linspace(0, 1, 4), np.linspace(0, 1, 5), DARK, how="head", thick=0.01)
    for u, v in ((0.15, 0.1), (0.85, 0.12), (0.15, 0.9), (0.85, 0.88), (0.5, 0.5)):
        p, nr = plate(u, v)
        B.spike(p + nr * 0.004, nr, 0.012, 0.009, STEEL, rings=2, ring=6, how="head", sharp=0.2)
    ev = (np.isin(C.vmat, C.eye_slots)) & (C.X < 0)
    ec = Vector(C.P2[ev].mean(axis=0)) if np.any(ev) else C.eR[0]
    front = Vector(C.P2[ev][np.argmin(C.P2[ev][:, 1])]) if np.any(ev) else ec
    ring_around(B, front + Vector((0, 0.004, 0)), (0, 1, 0), 0.03, 0.007, STEEL, "head", k=16)
    for dg in ("thumb", "index", "middle"):                  # left hand: black hooked nails
        h, t = C.bone("%s_03.L" % dg)
        d = (t - h).normalized()
        B.spike(t - d * 0.012, d + Vector((0, 0, -0.3)), 0.07, 0.015, DARK, bend=(0, 0, -0.4), how="%s_03.L" % dg)
    tv = np.where(np.isin(C.vmat, C.teeth_slots))[0]          # the underbite tusks
    if len(tv):
        TP = C.P2[tv]
        low = tv[TP[:, 2] < np.median(TP[:, 2])]
        for s in (-1, 1):
            side = low[(C.P2[low, 0] * s) > 0]
            if len(side):
                vi = side[np.argmax(np.abs(C.P2[side, 0]))]
                B.spike(Vector(C.P2[vi]) + Vector((0, -0.008, 0)), (s * 0.15, -0.35, 1), 0.055, 0.013, TEETH, how=int(vi))
    return B.object()


def slab(B, outline, o, ux, uy, nz, thick, m):
    top = [B.v(o + ux * a + uy * b + nz * thick / 2) for a, b in outline]
    bot = [B.v(o + ux * a + uy * b - nz * thick / 2) for a, b in outline]
    B.f(top, m, smooth=False)
    B.f(bot[::-1], m, smooth=False)
    for i in range(len(outline)):
        j = (i + 1) % len(outline)
        B.f((top[i], bot[i], bot[j], top[j]), m, smooth=False)


def bar_outline(L, h0, h1, seg=10):
    r = h1 / 2
    pts = [(0.0, -h0 / 2), (L - r, -r)]
    for k in range(1, seg):
        a = -math.pi / 2 + math.pi * k / seg
        pts.append((L - r + math.cos(a) * r, math.sin(a) * r))
    return pts + [(L - r, r), (0.0, h0 / 2)]


def saw():
    h, Fd, Pm, S = C.hand_frame("R")
    rot = Matrix((Fd, Pm, S)).transposed()
    B = MP.Build("W_hand.R_Saw", skinned=False)
    eng = h + Fd * 0.07 - Pm * 0.015
    B.box(eng, Fd * 0.105, Pm * 0.085, S * 0.078, PAINT, bevel=0.028, smooth=True)
    B.box(eng - Pm * 0.087 + Fd * 0.01, Fd * 0.07, Pm * 0.012, S * 0.05, DARK, bevel=0.008)
    for k in range(5):
        B.box(eng - Pm * 0.1 + Fd * (-0.04 + k * 0.02), Fd * 0.004, Pm * 0.006, S * 0.045, DARK)
    B.lathe(eng + S * 0.078, S, [(0, 0.07), (0.018, 0.068), (0.026, 0.05), (0.03, 0.0)], DARK, ring=20,
            ripple=lambda t, a: 1.0 + 0.08 * (math.cos(a * 10) > 0.3))
    loop = [eng + Fd * 0.04 + (-Pm) * (0.085 + 0.055 * math.sin(a)) + S * (0.095 * math.cos(a))
            for a in np.linspace(0, math.pi, 9)]
    B.tube(loop, 0.014, DARK, ring=8)
    ex = eng - S * 0.07 + Fd * 0.06 - Pm * 0.03
    B.tube([ex, ex - S * 0.04, ex - S * 0.05 - Pm * 0.025], 0.014, STEEL, ring=8)
    B.lathe(h - Fd * 0.04, Fd, [(0, 0.076), (0.05, 0.076), (0.05, 0.06), (0.07, 0.06)], STEEL, ring=16, cap0=False)
    for a in range(4):
        q = h - Fd * 0.015 + (Pm * math.cos(a * 1.57) + S * math.sin(a * 1.57)) * 0.08
        B.box(q, Fd * 0.01, Pm * 0.01, S * 0.01, DARK)
    L, root = 0.58, h + Fd * 0.16 + Pm * 0.01
    slab(B, bar_outline(L, 0.1, 0.082), root, Fd, S, Pm, 0.012, STEEL)
    B.box(root + Fd * 0.02, Fd * 0.03, S * 0.06, Pm * 0.02, DARK, bevel=0.006)
    saw_ob = B.object(pivot=h, rot=rot)
    Cb = MP.Build("W_hand.R_Chain", skinned=False)          # the chain band: teeth are in its texture
    ring_pts = [(0.03, -0.053)] + bar_outline(L + 0.004, 0.106, 0.088, seg=16)[1:-1] + [(0.03, 0.053)]
    pitch = 0.026 * 4
    arc = [0.0]
    for i in range(1, len(ring_pts)):
        arc.append(arc[-1] + math.dist(ring_pts[i], ring_pts[i - 1]))
    uvl = Cb.bm.loops.layers.uv.verify()
    for side in (-1, 1):
        prev = None
        for i, (a, b) in enumerate(ring_pts):
            j0, j1 = max(i - 1, 0), min(i + 1, len(ring_pts) - 1)
            ta = (ring_pts[j1][0] - ring_pts[j0][0], ring_pts[j1][1] - ring_pts[j0][1])
            ln = math.hypot(*ta) or 1.0
            nx, ny = ta[1] / ln, -ta[0] / ln
            if nx * (a - L / 2) + ny * b < 0:
                nx, ny = -nx, -ny
            base = root + Fd * a + S * b + Pm * side * 0.0075
            vin = Cb.v(base + (Fd * nx + S * ny) * -0.004)
            vout = Cb.v(base + (Fd * nx + S * ny) * 0.036)
            if prev:
                quad = (prev[0], vin, vout, prev[1]) if side > 0 else (prev[1], vout, vin, prev[0])
                f = Cb.f(quad, CHAIN, smooth=False)
                if f:
                    for lp in f.loops:
                        k = 0 if lp.vert in (prev[0], prev[1]) else 1
                        lp[uvl].uv = (arc[i - 1 + k] / pitch, 0.0 if lp.vert in (prev[0], vin) else 1.0)
            prev = (vin, vout)
    Cb.uv_box = lambda: None
    return [saw_ob, Cb.object(pivot=h, rot=rot)]


def flesh(nb, warm, src, raw_ok=True):
    co = nb.warp(nb.co, 0.05, 3.0)
    cells = nb.voronoi(co, 2.7, 'F1')
    cid = nb.sep(cells["Color"])[0]                                          # one random number per patch
    tone = nb.ramp(cid, [(0.0, (0.27, 0.15, 0.12)), (0.22, (0.14, 0.16, 0.09)), (0.45, (0.2, 0.12, 0.16)),
                         (0.62, (0.2, 0.02, 0.015) if raw_ok else (0.27, 0.15, 0.12)), (0.7, (0.3, 0.17, 0.1)),
                         (0.88, (0.17, 0.12, 0.16))], 'CONSTANT')
    tone = nb.mix(tone, (0.28 * warm, 0.15, 0.12), 0.12)
    mott = nb.ramp(nb.noise(co, 11.0), [(0.25, (0.78, 0.74, 0.74)), (0.75, (1.08, 1.04, 1.02))])
    col = nb.mix(tone, mott, 1.0, 'MULTIPLY')
    fib = nb.noise(nb.mul3(nb.co, 6, 6, 60), 4.0, 2.0)                       # muscle fibre stripes on raw patches
    raw = nb.math('LESS_THAN', nb.math('ABSOLUTE', nb.math('SUBTRACT', cid, 0.66, clamp=False), clamp=False), 0.04)
    if raw_ok:
        col = nb.mix(col, nb.ramp(fib, [(0.3, (0.1, 0.008, 0.008)), (0.7, (0.3, 0.035, 0.025))]), raw)
    edge = nb.voronoi(co, 2.7, 'DISTANCE_TO_EDGE')["Distance"]
    col = nb.mix(col, (0.24, 0.06, 0.05), nb.math('MULTIPLY', nb.smoothstep(edge, 0.045, 0.012), 0.7))
    seam = nb.math('LESS_THAN', edge, 0.009)
    dots = nb.voronoi(nb.co, 70.0, 'F1')["Distance"]
    stitch = nb.math('MULTIPLY', nb.math('LESS_THAN', edge, 0.03), nb.math('LESS_THAN', dots, 0.3))
    col = nb.mix(col, (0.018, 0.006, 0.005), nb.math('MAXIMUM', seam, stitch))
    veins = nb.band(nb.noise(co, 12.0, 2.0), 0.5, 0.01)
    col = nb.mix(col, (0.09, 0.05, 0.11), nb.math('MULTIPLY', veins, 0.5))
    x, y, z = nb.sep(nb.co)
    sawside = nb.smoothstep(x, -0.35, -0.75)                                  # splashed on the saw arm
    blood = nb.smoothstep(nb.noise(co, 6.0, 3.0), 0.66, 0.7)
    col = nb.mix(col, (0.09, 0.004, 0.004), nb.math('MULTIPLY', nb.math('MAXIMUM', blood, nb.math('MULTIPLY', sawside,
                                                    nb.smoothstep(nb.noise(co, 9.0), 0.45, 0.6))), 0.85))
    if src:
        col = nb.mix(col, nb.mix((0.9, 0.9, 0.9), nb.image(src), 0.3), 1.0, 'MULTIPLY')
    return nb.shade(col, 0.6, 0.07)


def build(T, prev):
    textures(T)
    MP.mat(PAINT, (1, 1, 1), rough=0.45, metal=0.1, tex=os.path.join(T, "Saw_Paint.png"))
    MP.mat(STEEL, (1, 1, 1), rough=0.32, metal=0.6, tex=os.path.join(T, "Saw_Steel.png"))
    MP.mat(DARK, (0.07, 0.065, 0.062), rough=0.68)
    MP.mat(CHAIN, (1, 1, 1), rough=0.3, metal=0.5, tex=os.path.join(T, "Saw_Chain.png"), clip=True)
    MP.mat(STRAP, (1, 1, 1), rough=0.75, tex=os.path.join(T, "Saw_Strap.png"))
    MP.mat(TEETH, (0.62, 0.52, 0.3), rough=0.45)
    ea, eg = MP.eye_texture(T, "Saw_EyeTex", (0.4, 0.3, 0.11), (1.0, 0.5, 0.04), (1.0, 0.92, 0.45), veins=(0.42, 0.04, 0.03))
    MP.mat(EYE, (1, 1, 1), rough=0.15, tex=ea, emit=(2.4, 2.4, 2.4), emit_tex=eg)
    stump()
    C.load()
    shape()
    fur_slot = next(i for i, s in enumerate(C.names) if "Fur" in s)
    skin_slot = C.skin_slots[0]
    fur_src, skin_src = F.source_image("furgray"), F.source_image("skin")
    paths = F.bake({fur_slot: ("Saw_Flesh", lambda nb: flesh(nb, 1.0, fur_src)),
                    skin_slot: ("Saw_Face", lambda nb: flesh(nb, 1.08, skin_src, raw_ok=False))})
    MP.mat("Saw_Flesh", (1, 1, 1), rough=0.6, tex=paths[fur_slot])
    MP.mat("Saw_Face", (1, 1, 1), rough=0.55, tex=paths[skin_slot])
    F.set_body_material(fur_slot, "Saw_Flesh")
    F.set_body_material(skin_slot, "Saw_Face")
    for i, s in enumerate(C.names):
        if "Eye" in s:
            F.set_body_material(i, EYE)
        elif "Teeth" in s:
            F.set_body_material(i, TEETH)
    MP.join_into_body([extras()])
    F.export("Monster_Saw.fbx", saw())
    if prev:
        F.preview(prev, [((-1.7, -3.1, 1.0), (-0.15, 0, 0.4)), ((-3.6, -0.5, 0.8), (-0.3, 0, 0.35)),
                         ((1.6, 2.9, 1.2), (0, 0, 0.45))],
                  close=[((-2.1, -1.4, 0.55), (-1.15, 0.0, -0.1), 50), ((-0.9, -1.3, 1.25), (-0.05, -0.1, 0.95), 50)])
