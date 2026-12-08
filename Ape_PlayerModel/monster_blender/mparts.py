"""Mesh building for the monsters: skinned extras (follow the body) and rigid weapon parts (carried by one bone),
plus a material list that is exported next to the FBX so Unity can rebuild the same materials."""
import bpy, bmesh, math, os, json
import numpy as np
from mathutils import Vector, Matrix
import mcommon as C
from mcommon import smooth

MATS = {}            # name -> spec
ORDER = []


def mat(name, color=(0.5, 0.5, 0.5), rough=0.6, metal=0.0, tex=None, emit=None, emit_tex=None, clip=False, tile=1.0):
    """Register a material (Unity gets the same values)."""
    if name not in MATS:
        ORDER.append(name)
    MATS[name] = dict(color=list(color), rough=rough, metal=metal, tex=tex, emit=list(emit) if emit else None,
                      emit_tex=emit_tex, clip=clip, tile=tile)
    return name


def blender_mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    s = MATS[name]
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    bs = nt.nodes.get("Principled BSDF")
    bs.inputs["Base Color"].default_value = (*s["color"], 1)
    bs.inputs["Roughness"].default_value = s["rough"]
    bs.inputs["Metallic"].default_value = s["metal"]
    uvn = None
    if s["tex"]:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(s["tex"], check_existing=True)
        if s["tile"] != 1.0:
            uvn = nt.nodes.new("ShaderNodeMapping")
            uvn.inputs["Scale"].default_value = (s["tile"], s["tile"], 1)
            nt.links.new(nt.nodes.new("ShaderNodeTexCoord").outputs["UV"], uvn.inputs["Vector"])
            nt.links.new(uvn.outputs["Vector"], t.inputs["Vector"])
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = 'RGBA'
        mul.blend_type = 'MULTIPLY'
        mul.inputs["Factor"].default_value = 1.0
        mul.inputs[6].default_value = (*s["color"], 1)
        nt.links.new(t.outputs["Color"], mul.inputs[7])
        nt.links.new(mul.outputs[2], bs.inputs["Base Color"])
        if s["clip"]:
            nt.links.new(t.outputs["Alpha"], bs.inputs["Alpha"])
            try:
                m.blend_method = 'CLIP'
            except Exception:
                pass
    if s["emit"]:
        bs.inputs["Emission Color"].default_value = (*s["emit"], 1)
        bs.inputs["Emission Strength"].default_value = 1.0
        if s["emit_tex"]:
            e = nt.nodes.new("ShaderNodeTexImage")
            e.image = bpy.data.images.load(s["emit_tex"], check_existing=True)
            mul = nt.nodes.new("ShaderNodeMix")
            mul.data_type = 'RGBA'
            mul.blend_type = 'MULTIPLY'
            mul.inputs["Factor"].default_value = 1.0
            mul.inputs[6].default_value = (*s["emit"], 1)
            nt.links.new(e.outputs["Color"], mul.inputs[7])
            nt.links.new(mul.outputs[2], bs.inputs["Emission Color"])
    return m


# ------------------------------------------------------------------ tileable textures
def noise(h, w, cycles, seed, octaves=4):
    """Wrap-around fractal noise in 0..1 (tiles seamlessly)."""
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
    return np.asarray(a) + (np.asarray(b) - np.asarray(a)) * np.asarray(t)[..., None]


def save_png(path, rgb, alpha=None):
    h, w = rgb.shape[:2]
    a = np.ones((h, w)) if alpha is None else alpha
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True)
    img.colorspace_settings.name = 'sRGB'
    img.pixels.foreach_set(np.dstack([np.clip(rgb, 0, 1), np.clip(a, 0, 1)]).astype(np.float32)[::-1].ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    return path


# ------------------------------------------------------------------ the builder
class Build:
    """Collects geometry. skinned=True: every vertex gets skin weights (copied from the nearest body vertex or
    fully on one bone). skinned=False: a rigid part, exported as its own object."""

    def __init__(self, name, skinned=True):
        self.name, self.skinned = name, skinned
        self.bm = bmesh.new()
        self.dl = self.bm.verts.layers.deform.verify()
        self.slots = []
        self.uvscale = 0.25

    def slot(self, m):
        if m not in self.slots:
            self.slots.append(m)
        return self.slots.index(m)

    def v(self, co):
        return self.bm.verts.new(Vector(co))

    def f(self, vs, m, smooth=True):
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = self.slot(m)
        f.smooth = smooth
        return f

    def weigh(self, verts, how):
        """how: a bone name (rigid on it), an int (copy that body vertex), or None (nearest body vertex each)."""
        if not self.skinned:
            return
        for v in verts:
            if isinstance(how, str):
                v[self.dl][C.gidx[how]] = 1.0
                continue
            src = how if isinstance(how, int) else C.kd.find(v.co)[1]
            for gi, w in C.vgroups[src]:
                v[self.dl][gi] = w

    # -------------------------------------------------------------- shapes
    def ring_frame(self, d):
        d = Vector(d).normalized()
        x = d.orthogonal().normalized()
        return x, d.cross(x)

    def tube(self, pts, radii, m, ring=8, how=None, caps=True, squash=1.0, up=None, smooth=True):
        """A tube through points; radii per point. up: a fixed direction for the ring's x axis."""
        pts = [Vector(p) for p in pts]
        rings = []
        ups = up if isinstance(up, list) else None
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if ups is not None:
                u = Vector(ups[i])
                x = (u - d * u.dot(d)).normalized()
                y = d.cross(x)
            elif up is not None:
                x = (Vector(up) - d * Vector(up).dot(d)).normalized()
                y = d.cross(x)
            else:
                x, y = self.ring_frame(d)
            r = radii[i] if hasattr(radii, "__len__") else radii
            rings.append([self.v(p + (x * math.cos(a) * squash + y * math.sin(a)) * r) for a in
                          (2 * math.pi * k / ring for k in range(ring))])
        for k in range(len(rings) - 1):
            for i in range(ring):
                j = (i + 1) % ring
                self.f((rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]), m, smooth)
        if caps:
            self.f(rings[0][::-1], m, smooth)
            self.f(rings[-1], m, smooth)
        allv = [v for r in rings for v in r]
        self.weigh(allv, how)
        return rings

    def spike(self, base, d, length, r0, m, bend=(0, 0, 0), rings=6, ring=8, how=None, sharp=0.85):
        base, d, bend = Vector(base), Vector(d).normalized(), Vector(bend)
        x, y = self.ring_frame(d)
        rs = []
        for k in range(rings):
            t = k / rings
            c = base + d * length * t + bend * length * t * t
            r = r0 * (1 - t) ** sharp
            rs.append([self.v(c + (x * math.cos(a) + y * math.sin(a)) * r) for a in
                       (2 * math.pi * q / ring for q in range(ring))])
        tip = self.v(base + d * length + bend * length)
        for k in range(rings - 1):
            for i in range(ring):
                j = (i + 1) % ring
                self.f((rs[k][i], rs[k][j], rs[k + 1][j], rs[k + 1][i]), m)
        for i in range(ring):
            self.f((rs[-1][i], rs[-1][(i + 1) % ring], tip), m)
        self.f(rs[0][::-1], m)
        self.weigh([v for r in rs for v in r] + [tip], how)

    def blob(self, center, axes, m, seed=0, subdiv=2, rough=0.25, faceted=True, how=None, flat=None):
        """An irregular rock/lump. axes = three vectors (half sizes, oriented)."""
        rng = np.random.default_rng(seed)
        tmp = bmesh.new()
        bmesh.ops.create_icosphere(tmp, subdivisions=subdiv, radius=1.0)
        dirs = rng.normal(size=(6, 3))
        dirs /= np.linalg.norm(dirs, axis=1, keepdims=True)
        amps = rng.uniform(0.4, 1.0, 6)
        vmap = {}
        a0, a1, a2 = (Vector(a) for a in axes)
        for tv in tmp.verts:
            p = np.array(tv.co)
            k = 1.0 + rough * (np.sum(amps * np.maximum(0, p @ dirs.T) ** 3) - 0.5)
            k *= 1.0 + rough * 0.4 * rng.uniform(-1, 1)
            q = p * k
            if flat is not None:
                q[2] = max(q[2], -flat)
            vmap[tv] = self.v(Vector(center) + a0 * q[0] + a1 * q[1] + a2 * q[2])
        for tf in tmp.faces:
            self.f([vmap[x] for x in tf.verts], m, smooth=not faceted)
        tmp.free()
        self.weigh(list(vmap.values()), how)

    def box(self, center, ax, ay, az, m, bevel=0.0, how=None, smooth=False):
        """A box with half-extent vectors ax, ay, az; bevel rounds its edges (metres)."""
        ax, ay, az = Vector(ax), Vector(ay), Vector(az)
        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=2.0)
        for tv in tmp.verts:
            tv.co = Vector((tv.co.x * ax.length, tv.co.y * ay.length, tv.co.z * az.length))
        if bevel > 0:
            bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel, segments=2, affect='EDGES', profile=0.5,
                            offset_type='OFFSET', clamp_overlap=True)
        vmap = {}
        c = Vector(center)
        nx, ny, nz = ax.normalized(), ay.normalized(), az.normalized()
        for tv in tmp.verts:
            x, y, z = tv.co
            vmap[tv] = self.v(c + nx * x + ny * y + nz * z)
        for tf in tmp.faces:
            self.f([vmap[q] for q in tf.verts], m, smooth=smooth)
        tmp.free()
        self.weigh(list(vmap.values()), how)

    def lathe(self, origin, axis, profile, m, ring=16, how=None, ripple=None, cap0=True, cap1=True, smooth=True,
              ref=None):
        """Surface of revolution: profile = [(t metres along the axis, radius)]. ripple(t, angle) scales radius."""
        o, d = Vector(origin), Vector(axis).normalized()
        if ref is not None:
            x = (Vector(ref) - d * Vector(ref).dot(d)).normalized()
            y = d.cross(x)
        else:
            x, y = self.ring_frame(d)
        rings = []
        for t, r in profile:
            row = []
            for k in range(ring):
                a = 2 * math.pi * k / ring
                rr = r * (ripple(t, a) if ripple else 1.0)
                row.append(self.v(o + d * t + (x * math.cos(a) + y * math.sin(a)) * rr))
            rings.append(row)
        for k in range(len(rings) - 1):
            for i in range(ring):
                j = (i + 1) % ring
                self.f((rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]), m, smooth)
        if cap0 and profile[0][1] > 1e-5:
            self.f(rings[0][::-1], m, smooth)
        if cap1 and profile[-1][1] > 1e-5:
            self.f(rings[-1], m, smooth)
        self.weigh([v for r in rings for v in r], how)
        return rings

    def shell(self, center_fn, us, vs, m, how=None, thick=0.012, smooth=True):
        """A curved plate: center_fn(u, v) -> (point, normal) over a grid; given thickness."""
        top, bot = [], []
        for u in us:
            rt, rb = [], []
            for v in vs:
                p, nr = center_fn(u, v)
                p, nr = Vector(p), Vector(nr).normalized()
                rt.append(self.v(p + nr * thick * 0.5))
                rb.append(self.v(p - nr * thick * 0.5))
            top.append(rt)
            bot.append(rb)
        nu, nv = len(us), len(vs)
        for i in range(nu - 1):
            for j in range(nv - 1):
                self.f((top[i][j], top[i + 1][j], top[i + 1][j + 1], top[i][j + 1]), m, smooth)
                self.f((bot[i][j + 1], bot[i + 1][j + 1], bot[i + 1][j], bot[i][j]), m, smooth)
        edge = [(i, 0) for i in range(nu)] + [(nu - 1, j) for j in range(1, nv)] + \
               [(i, nv - 1) for i in range(nu - 2, -1, -1)] + [(0, j) for j in range(nv - 2, 0, -1)]
        for k in range(len(edge)):
            a, b = edge[k], edge[(k + 1) % len(edge)]
            self.f((top[a[0]][a[1]], bot[a[0]][a[1]], bot[b[0]][b[1]], top[b[0]][b[1]]), m, smooth)
        self.weigh([v for r in top + bot for v in r], how)

    # -------------------------------------------------------------- finish
    def uv_box(self):
        uv = self.bm.loops.layers.uv.verify()
        s = 1.0 / self.uvscale
        for f in self.bm.faces:
            nrm = f.normal if f.normal.length > 0 else Vector((0, 0, 1))
            ax = max(range(3), key=lambda i: abs(nrm[i]))
            a, b = [(1, 2), (0, 2), (0, 1)][ax]
            for lp in f.loops:
                lp[uv].uv = (lp.vert.co[a] * s, lp.vert.co[b] * s)

    def object(self, pivot=None, rot=None):
        """Make the Blender object. Rigid parts get their origin at pivot with rotation rot (a Matrix 3x3)."""
        self.bm.normal_update()
        for e in self.bm.edges:                          # hard edges stay crisp, curved surfaces stay smooth
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(50):
                e.smooth = False
        self.uv_box()
        flips = fix_winding(self.bm)
        if flips:
            print("turned", flips, "inside-out pieces outward in", self.name, flush=True)
        mesh = bpy.data.meshes.new(self.name)
        if pivot is not None and not self.skinned:
            T = Matrix.Translation(Vector(pivot)) @ (rot.to_4x4() if rot is not None else Matrix())
            self.bm.transform(T.inverted())
        self.bm.to_mesh(mesh)
        self.bm.free()
        ob = bpy.data.objects.new(self.name, mesh)
        C.sc.collection.objects.link(ob)
        for s in self.slots:
            mesh.materials.append(blender_mat(s))
        if self.skinned:
            for g in sorted(C.body.vertex_groups, key=lambda g: g.index):
                ob.vertex_groups.new(name=g.name)
        elif pivot is not None:
            ob.matrix_world = Matrix.Translation(Vector(pivot)) @ (rot.to_4x4() if rot is not None else Matrix())
        return ob


def join_into_body(obs):
    obs = [o for o in obs if o]
    if not obs:
        return
    with bpy.context.temp_override(active_object=C.body, object=C.body, selected_objects=[C.body] + obs,
                                   selected_editable_objects=[C.body] + obs):
        bpy.ops.object.join()


def eye_texture(T, name, sclera, iris, iris_hi, pupil=(0.0, 0.0, 0.0), pupil_r=0.04, veins=None, glow_sclera=0.0):
    """A monster eye in the gorilla eye's layout (pupil in the middle, iris ring, white round it). Returns the colour
    texture and a glow texture (iris bright, the rest dark) for emission."""
    n = 512
    yy, xx = np.mgrid[0:n, 0:n]
    u = (xx + 0.5) / n - 0.5
    v = (yy + 0.5) / n - 0.5
    r = np.hypot(u, v)
    ang = np.arctan2(v, u)
    nz = noise(n, n, 20, 77)
    col = np.zeros((n, n, 3)) + np.array(sclera, float)
    if veins is not None:
        vm = (np.abs(noise(n, n, 14, 78) - 0.5) < 0.012) & (r > 0.19)
        col = np.where(vm[..., None], np.array(veins, float), col)
        col = lerp(col, np.array(veins, float) * 0.7, smooth(0.3, 0.5, r) * 0.6)
    irm = smooth(0.18, 0.165, r)
    streak = 0.72 + 0.28 * np.sin(ang * 26 + nz * 7)
    ic = lerp(np.array(iris, float), np.array(iris_hi, float), smooth(0.16, 0.05, r)) * streak[..., None]
    col = lerp(col, ic, irm)
    col = lerp(col, np.array(iris, float) * 0.25, smooth(0.14, 0.175, r) * irm)
    pm = smooth(pupil_r, pupil_r - 0.012, r)
    col = lerp(col, np.array(pupil, float), pm)
    a = save_png(os.path.join(T, name + ".png"), col)
    glow = col * (irm * (1 - pm) + glow_sclera * (1 - irm))[..., None]
    g = save_png(os.path.join(T, name + "Glow.png"), glow)
    return a, g


def fix_winding(bm):
    """Turn every closed piece so its faces point outward. Blender draws both sides of a face, but the game only draws
    the outside, so an inside-out piece would simply vanish there."""
    bm.faces.index_update()
    seen = set()
    flips = 0
    for f0 in bm.faces:
        if f0.index in seen:
            continue
        island, stack = [], [f0]
        seen.add(f0.index)
        while stack:
            f = stack.pop()
            island.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in seen:
                        seen.add(g.index)
                        stack.append(g)
        if not all(len(e.link_faces) == 2 for f in island for e in f.edges):
            continue                                     # open pieces (the chain band) keep the side they were given
        vol = 0.0
        for f in island:
            vs = [v.co for v in f.verts]
            for i in range(1, len(vs) - 1):
                vol += vs[0].dot(vs[i].cross(vs[i + 1]))
        if vol < 0:
            bmesh.ops.reverse_faces(bm, faces=island)
            flips += 1
    return flips
