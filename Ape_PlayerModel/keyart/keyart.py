"""Key art for RIPPS, built in Blender from the game's own models: a gorilla running for its life through the
Big Forest at night, looking back, while the five monsters come at it out of the fog (moonlight behind them, the
drill monster's helmet lamp cutting through the mist, a torn-up gorilla on the path).
usage: blender -b -P keyart.py -- OUT_PNG [draft|final|square]"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
MODE = argv[1] if len(argv) > 1 else "draft"
bpy.ops.wm.read_factory_settings(use_empty=True)
import kalib as K
sc = bpy.context.scene
rng = random.Random(11)
M = K.G + "Model/Monsters/"

# ------------------------------------------------------------------ the forest
protos, fmats = K.forest()
for name, x, y, yaw, s in (("Giant1", -6.8, 9.5, 0.4, 1.0), ("Giant2", 7.4, 11.5, 2.1, 1.05), ("Giant3", -2.0, 21.0, 1.0, 1.0),
                           ("Broad1", -9.5, 3.5, 0.7, 0.9), ("Snag2", 5.2, 6.4, 1.3, 0.9), ("Snag1", -4.2, 14.0, 2.6, 1.0),
                           ("Fir1", 3.5, 18.0, 0.0, 1.0), ("Fir2", -10.0, 16.0, 1.0, 1.1), ("Fir3", 10.5, 20.0, 2.0, 1.0),
                           ("Fir4", -6.0, 27.0, 0.5, 1.2), ("Fir1", 8.0, 30.0, 1.5, 1.1), ("Fir2", 0.5, 34.0, 2.5, 1.3),
                           ("Fir3", -14.0, 30.0, 0.3, 1.2), ("Fir4", 15.0, 28.0, 2.9, 1.1)):
    K.place(protos, name, x, y, -0.2, yaw, s)
K.place(protos, "RootWad", 6.3, 4.2, -0.1, 2.4, 0.8)
K.place(protos, "Rock1", 4.6, 8.5, -0.1, 1.0, 0.8)

def top_of(o):
    """Highest point of an object (for standing a monster on a rock)."""
    K.upd()
    return max((o.matrix_world @ Vector(c)).z for c in o.bound_box)


# ground: rolling, mossy, with a trodden path from the monsters to you
bpy.ops.mesh.primitive_grid_add(x_subdivisions=140, y_subdivisions=140, size=70, location=(0, 12, 0))
ground = bpy.context.active_object
for v in ground.data.vertices:
    x, y = v.co.x, v.co.y + 12
    v.co.z = 0.35 * math.sin(x * 0.31 + 1.0) * math.sin(y * 0.23) + 0.12 * math.sin(x * 1.3) * math.cos(y * 1.1) - 0.05
    if abs(x - 0.3 * math.sin(y * 0.4)) < 1.3 and y < 14:
        v.co.z *= 0.3
gm = bpy.data.materials.new("Ground_KA")
gm.use_nodes = True
nt = gm.node_tree
bs = nt.nodes["Principled BSDF"]
bs.inputs["Roughness"].default_value = 0.95
tc = nt.nodes.new("ShaderNodeTexCoord")


def gtex(name, scale):
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (scale, scale, scale)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = K.img(K.G + "BigForest/Textures/T_" + name + ".png")
    nt.links.new(mp.outputs["Vector"], t.inputs["Vector"])
    return t.outputs["Color"]


moss, dirt, path = gtex("MossGround", 0.35), gtex("Ground", 0.3), gtex("Path", 0.4)
nz = nt.nodes.new("ShaderNodeTexNoise")
nz.inputs["Scale"].default_value = 0.25
nt.links.new(tc.outputs["Object"], nz.inputs["Vector"])
mix1 = nt.nodes.new("ShaderNodeMix")
mix1.data_type = 'RGBA'
nt.links.new(nz.outputs["Fac"], mix1.inputs["Factor"])
nt.links.new(moss, mix1.inputs[6])
nt.links.new(dirt, mix1.inputs[7])
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
nt.links.new(tc.outputs["Object"], sep.inputs[0])
ab = nt.nodes.new("ShaderNodeMath")
ab.operation = 'ABSOLUTE'
nt.links.new(sep.outputs[0], ab.inputs[0])
pm = nt.nodes.new("ShaderNodeMapRange")
pm.inputs["From Min"].default_value = 1.2
pm.inputs["From Max"].default_value = 0.5
nt.links.new(ab.outputs[0], pm.inputs["Value"])
mix2 = nt.nodes.new("ShaderNodeMix")
mix2.data_type = 'RGBA'
nt.links.new(pm.outputs["Result"], mix2.inputs["Factor"])
nt.links.new(mix1.outputs[2], mix2.inputs[6])
nt.links.new(path, mix2.inputs[7])
dk = nt.nodes.new("ShaderNodeMix")
dk.data_type = 'RGBA'
dk.blend_type = 'MULTIPLY'
dk.inputs["Factor"].default_value = 1.0
dk.inputs[7].default_value = (0.72, 0.72, 0.72, 1)
nt.links.new(mix2.outputs[2], dk.inputs[6])
nt.links.new(dk.outputs[2], bs.inputs["Base Color"])
ground.data.materials.append(gm)
ground.data.polygons.foreach_set("use_smooth", [True] * len(ground.data.polygons))

# ferns, glowing mushrooms and blood
fern_mat = fmats["M_Fern"]
glow_cap = K.mat("GlowCap", None, (0.2, 0.75, 0.62), 0.4, emit=(0.05, 0.9, 0.7), strength=3.0)
stem = K.mat("Stem", None, (0.8, 0.75, 0.62), 0.6)
blood = K.mat("Blood_KA", K.G + "BigForest/Textures/T_Blood.png", (1.0, 0.9, 0.9), 0.78, clip=True)
blood.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0.15
bm = bmesh.new()
uvl = bm.loops.layers.uv.verify()
keep_clear = [(-0.9, 0.6, 1.2), (-3.0, 2.8, 1.2), (0.9, 5.4, 1.5), (3.65, 4.6, 1.2), (1.0, 3.25, 1.0), (-2.3, 11.8, 3.0),
              (1.2, 1.7, 1.1)]


def clear(x, y):
    return all((x - a) ** 2 + (y - b) ** 2 > r * r for a, b, r in keep_clear) and abs(x - 0.3 * math.sin(y * 0.4)) > 1.1


def ground_z(x, y):
    yy = y
    z = 0.35 * math.sin(x * 0.31 + 1.0) * math.sin(yy * 0.23) + 0.12 * math.sin(x * 1.3) * math.cos(yy * 1.1) - 0.05
    return z * (0.3 if abs(x - 0.3 * math.sin(yy * 0.4)) < 1.3 and yy < 14 else 1.0)


placed = 0
while placed < 95:
    x, y = (rng.uniform(-9, 9), rng.uniform(-2.5, 14)) if placed < 70 else (rng.choice((-1, 1)) * rng.uniform(1.6, 3.4), rng.uniform(-2.6, -0.8))
    if not clear(x, y):
        continue
    placed += 1
    z = ground_z(x, y)
    s = rng.uniform(0.6, 1.2)
    for k in range(7):
        a = k / 7 * 2 * math.pi + rng.uniform(0, 0.5)
        d = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-d.y, d.x, 0))
        root = Vector((x, y, z))
        L, w = 0.62 * s, 0.17 * s
        pts = [root + d * L * t + Vector((0, 0, 0.45 * L * math.sin(t * 2.4) - 0.1 * L * t * t)) for t in (0.0, 0.33, 0.66, 1.0)]
        row = [(bm.verts.new(p - side * w * k), bm.verts.new(p + side * w * k)) for p, k in zip(pts, (0.25, 1.0, 0.9, 0.2))]
        for q in range(3):                                         # the frond arcs up and droops (texture: base u=0, tip u=1)
            f = bm.faces.new((row[q][0], row[q][1], row[q + 1][1], row[q + 1][0]))
            for lp, uvv in zip(f.loops, ((q / 3, 0.0), (q / 3, 1.0), ((q + 1) / 3, 1.0), ((q + 1) / 3, 0.0))):
                lp[uvl].uv = uvv
ferns = bpy.data.meshes.new("Ferns")
bm.to_mesh(ferns)
bm.free()
fo = bpy.data.objects.new("Ferns", ferns)
sc.collection.objects.link(fo)
ferns.materials.append(fern_mat)
for (x, y, n) in ((-5.8, 8.6, 6), (6.6, 10.4, 5), (-2.4, -1.4, 4), (2.2, -1.6, 5), (4.2, 1.2, 4), (-3.9, 3.2, 4)):
    for k in range(n):
        px, py = x + rng.uniform(-0.6, 0.6), y + rng.uniform(-0.6, 0.6)
        h = rng.uniform(0.06, 0.16)
        bpy.ops.mesh.primitive_cylinder_add(radius=0.012, depth=h, location=(px, py, ground_z(px, py) + h / 2))
        bpy.context.active_object.data.materials.append(stem)
        bpy.ops.mesh.primitive_uv_sphere_add(radius=rng.uniform(0.045, 0.085), location=(px, py, ground_z(px, py) + h))
        cap = bpy.context.active_object
        cap.scale.z = 0.45
        cap.data.materials.append(glow_cap)
for (x, y, s, r) in ((-0.3, 1.8, 0.7, 0.3), (0.2, 3.0, 0.9, 1.4), (1.2, 1.7, 2.4, 0.4), (1.27, 1.3, 1.5, 2.4), (0.6, 1.0, 1.1, 1.1), (1.9, 1.4, 1.1, 1.0),
                     (-0.2, 0.7, 0.8, 2.0), (-0.9, -0.3, 0.6, 2.0), (0.2, -1.6, 0.5, 0.9)):
    bpy.ops.mesh.primitive_plane_add(size=s, location=(x, y, ground_z(x, y) + 0.012), rotation=(0, 0, r))
    bpy.context.active_object.data.materials.append(blood)

# big out-of-focus ferns framing the bottom corners, and dust drifting in the light
bm2 = bmesh.new()
uv2 = bm2.loops.layers.uv.verify()
for (fx, fy, fs) in ((-1.7, -1.5, 1.7), (1.8, -1.6, 1.8), (-1.25, -2.0, 1.3), (1.35, -2.1, 1.4), (-2.3, -0.7, 1.6), (2.4, -0.6, 1.7)):
    for k in range(9):
        a = k / 9 * 2 * math.pi + rng.uniform(0, 0.4)
        d = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-d.y, d.x, 0))
        root = Vector((fx, fy, ground_z(fx, fy)))
        L, w = 0.62 * fs, 0.17 * fs
        pts = [root + d * L * t + Vector((0, 0, 0.45 * L * math.sin(t * 2.4) - 0.1 * L * t * t)) for t in (0.0, 0.33, 0.66, 1.0)]
        row = [(bm2.verts.new(p - side * w * kk), bm2.verts.new(p + side * w * kk)) for p, kk in zip(pts, (0.25, 1.0, 0.9, 0.2))]
        for q in range(3):
            f = bm2.faces.new((row[q][0], row[q][1], row[q + 1][1], row[q + 1][0]))
            for lp, uvv in zip(f.loops, ((q / 3, 0.0), (q / 3, 1.0), ((q + 1) / 3, 1.0), ((q + 1) / 3, 0.0))):
                lp[uv2].uv = uvv
nf = bpy.data.meshes.new("NearFerns")
bm2.to_mesh(nf)
bm2.free()
nfo = bpy.data.objects.new("NearFerns", nf)
sc.collection.objects.link(nfo)
nf.materials.append(fern_mat)
mote = K.mat("Mote", None, (0.8, 0.9, 1.0), 0.5, emit=(0.7, 0.85, 1.0), strength=4.0)
for k in range(70):
    p = (rng.uniform(-3.5, 3.5), rng.uniform(2.0, 11.0), rng.uniform(0.4, 3.2))
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=rng.uniform(0.006, 0.014), location=p)
    bpy.context.active_object.data.materials.append(mote)

# ------------------------------------------------------------------ the gorillas and the monsters
hero = K.gorilla("Hero", fur=(0.7, 0.46, 0.3))
hero.location = (-0.9, 0.6, 0.0)
hero.rotation_euler = (math.radians(20), 0, math.radians(-38))           # leaning into the run, toward camera-left
K.upd()
K.arm_pose(hero, "R", (0.15, -0.85, -0.5), (0.0, -0.75, -0.66))          # leading arm reaching for the ground
K.arm_pose(hero, "L", (0.3, 0.7, -0.65), (0.15, 0.9, -0.4))            # trailing arm swung back
K.look(hero, 105, 12, chest=22)                                             # glancing back at what's coming
K.jaw_open(hero, 32)
K.eyes(hero, 1.3)                                                          # screaming: big eyes, like in the game
hb = bpy.data.objects["Hero_Body"]                                         # but not glowing like a lamp
for i, m in enumerate(hb.data.materials):
    if m and "Eye" in m.name:
        m2 = m.copy()
        hb.data.materials[i] = m2
        for nd in m2.node_tree.nodes:
            if nd.bl_idname == "ShaderNodeBsdfPrincipled":
                lk = nd.inputs["Base Color"].links
                mul = m2.node_tree.nodes.new("ShaderNodeMix")
                mul.data_type = 'RGBA'
                mul.blend_type = 'MULTIPLY'
                mul.inputs["Factor"].default_value = 1.0
                mul.inputs[6].default_value = (0.5, 0.48, 0.46, 1)
                if lk:
                    m2.node_tree.links.new(lk[0].from_socket, mul.inputs[7])
                else:
                    mul.inputs[7].default_value = nd.inputs["Base Color"].default_value
                m2.node_tree.links.new(mul.outputs[2], nd.inputs["Base Color"])
                nd.inputs["Emission Strength"].default_value = 0.0
                nd.inputs["Roughness"].default_value = max(nd.inputs["Roughness"].default_value, 0.35)

victim = K.gorilla("Victim", fur=(0.32, 0.52, 0.95))
victim.location = (1.2, 1.7, 0.28)
victim.rotation_euler = (math.radians(-80), 0, math.radians(150))        # thrown down on its back
K.upd()
K.hide_arm(victim, "L")                                                    # its arm is gone
K.arm_pose(victim, "R", (0.95, -0.1, 0.1), (0.6, -0.7, 0.1))
K.look(victim, 30)
K.jaw_open(victim, 18)

S = 1.35                                                                    # monsters are bigger than players
quake = K.monster(M + "Monster_Hammer.fbx", M + "Monster_Hammer.json")
quake.location, quake.scale = (0.9, 5.4, 0.0), (S, S, S)
quake.rotation_euler = (math.radians(6), 0, math.radians(4))
K.upd()
K.arm_pose(quake, "L", (0.55, -0.12, 0.82), (0.14, -0.38, 0.91))           # both fists up, about to slam
K.arm_pose(quake, "R", (0.55, -0.12, 0.82), (0.14, -0.38, 0.91))
K.look(quake, 0, -12)
K.jaw_open(quake, 26)

saw = K.monster(M + "Monster_Saw.fbx", M + "Monster_Saw.json")
saw.location, saw.scale = (-3.0, 2.8, 0.0), (S, S, S)
saw.rotation_euler = (math.radians(8), 0, math.radians(52))            # turned to the hero
K.upd()
K.arm_pose(saw, "R", (0.45, -0.25, 0.85), (-0.35, -0.3, 0.88))             # chainsaw swung up over his head
K.arm_pose(saw, "L", (0.35, -0.8, -0.3), (0.15, -0.95, -0.2))              # grabbing for the gorilla
K.look(saw, 10, -8)
K.jaw_open(saw, 22)

stalker = K.monster(M + "Monster_Claws.fbx", M + "Monster_Claws.json")
stalker.location, stalker.scale = (3.65, 4.6, 0.0), (S, S, S)
stalker.rotation_euler = (math.radians(24), 0, math.radians(-32))
K.upd()
K.arm_pose(stalker, "L", (0.7, -0.62, -0.25), (0.28, -0.82, -0.5))          # low, claws out, ready to pounce
K.arm_pose(stalker, "R", (0.7, -0.62, -0.25), (0.28, -0.82, -0.5))
K.look(stalker, -10, -12)
K.jaw_open(stalker, 26)

borer = K.monster(M + "Monster_Drill.fbx", M + "Monster_Drill.json")
borer.location, borer.scale = (1.0, 3.25, 0.0), (S, S, S)                 # over the downed gorilla, drilling
borer.rotation_euler = (math.radians(14), 0, math.radians(8))
K.upd()
K.arm_pose(borer, "R", (0.28, -0.78, -0.55), (0.05, -0.55, -0.83))          # drill driving down into the gorilla
K.look(borer, 0, 24)
K.arm_pose(borer, "L", (0.5, -0.25, -0.8), (0.3, -0.5, -0.8))
K.jaw_open(borer, 16)

beast = K.monster(K.G + "Model/Monster_PlayerModel.fbx", beast=True)
perch_k = K.place(protos, "Slab2", -2.3, 11.8, -0.3, 0.45, 1.15)         # the Beast roars from the high rock
beast.location, beast.scale = (-1.75, 11.0, top_of(perch_k) - 0.12), (S * 1.18, S * 1.18, S * 1.18)
beast.rotation_euler = (math.radians(6), 0, math.radians(4))
K.upd()
K.arm_pose(beast, "L", (0.8, -0.2, 0.48), (0.42, -0.32, 0.85))             # roaring, arms wide
K.arm_pose(beast, "R", (0.8, -0.2, 0.48), (0.42, -0.32, 0.85))
K.look(beast, 0, 12)
K.jaw_open(beast, 30)

# contact shadows: a soft dark pool under each body and each hand, so nothing floats
cm = bpy.data.materials.new("ContactShadow")
cm.use_nodes = True
cnt = cm.node_tree
cbs = cnt.nodes["Principled BSDF"]
cbs.inputs["Base Color"].default_value = (0.0, 0.0, 0.0, 1)
cbs.inputs["Roughness"].default_value = 1.0
cbs.inputs["Specular IOR Level"].default_value = 0.0
gr = cnt.nodes.new("ShaderNodeTexGradient")
gr.gradient_type = 'SPHERICAL'
mp = cnt.nodes.new("ShaderNodeMapping")
mp.inputs["Scale"].default_value = (2.0, 2.0, 2.0)
cnt.links.new(cnt.nodes.new("ShaderNodeTexCoord").outputs["Generated"], mp.inputs["Vector"])
mp.inputs["Location"].default_value = (-1.0, -1.0, -1.0)
cnt.links.new(mp.outputs["Vector"], gr.inputs["Vector"])
pw = cnt.nodes.new("ShaderNodeMath")
pw.operation = 'POWER'
pw.inputs[1].default_value = 1.6
cnt.links.new(gr.outputs["Fac"], pw.inputs[0])
op = cnt.nodes.new("ShaderNodeMath")
op.operation = 'MULTIPLY'
op.inputs[1].default_value = 0.62
cnt.links.new(pw.outputs[0], op.inputs[0])
cnt.links.new(op.outputs[0], cbs.inputs["Alpha"])


def contact(x, y, sx, sy, rot=0.0):
    bpy.ops.mesh.primitive_plane_add(size=1, location=(x, y, ground_z(x, y) + 0.008), rotation=(0, 0, rot))
    o = bpy.context.active_object
    o.scale = (sx, sy, 1)
    o.data.materials.append(cm)
    o.visible_shadow = False


K.upd()
for rig, body in ((hero, 1.0), (victim, 1.4), (quake, 1.6), (saw, 1.4), (stalker, 1.4), (borer, 1.3), (beast, 1.5)):
    hips = rig.matrix_world @ rig.pose.bones["hips"].head
    contact(hips.x, hips.y, body, body * 0.8, rig.rotation_euler.z)
    for side in ("L", "R"):
        hb = rig.pose.bones["hand." + side]
        if hb.scale.x < 0.01:
            continue
        hp = rig.matrix_world @ hb.tail
        if hp.z - ground_z(hp.x, hp.y) < 0.35:                 # only hands near the ground
            contact(hp.x, hp.y, 0.45, 0.45)

# ------------------------------------------------------------------ fog and light
world = bpy.data.worlds.new("Night")
sc.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.006, 0.012, 0.016, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 14, 5))
fog = bpy.context.active_object
fog.scale = (60, 60, 14)
fm = bpy.data.materials.new("Fog")
fm.use_nodes = True
fnt = fm.node_tree
for nd in list(fnt.nodes):
    if nd.bl_idname == "ShaderNodeBsdfPrincipled":
        fnt.nodes.remove(nd)
vol = fnt.nodes.new("ShaderNodeVolumePrincipled")
vol.inputs["Color"].default_value = (0.46, 0.7, 0.8, 1)
vol.inputs["Density"].default_value = 0.03
vol.inputs["Anisotropy"].default_value = 0.55
fnt.links.new(vol.outputs[0], fnt.nodes["Material Output"].inputs["Volume"])
fog.data.materials.append(fm)


def light(kind, name, loc, energy, color, size=1.0, aim_at=None, spot=None, fog=1.0, soft=None):
    ld = bpy.data.lights.new(name, kind)
    ld.energy = energy
    ld.color = color
    if kind == 'AREA':
        ld.size = size
    if kind == 'SPOT':
        ld.spot_size = math.radians(spot or 30)
        ld.spot_blend = 0.45
        ld.shadow_soft_size = 0.18
    try:
        ld.use_shadow_jitter = True                        # soft, clean shadows built up over the render samples
        ld.shadow_jitter_overblur = 4.0
    except Exception:
        pass
    if kind == 'SUN':
        ld.angle = math.radians(1.5)
    try:
        ld.volume_factor = fog                             # how much it lights the fog
    except Exception:
        pass
    if soft is not None:
        ld.shadow_soft_size = soft
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    if aim_at is not None:
        lo.rotation_euler = (Vector(aim_at) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(lo)
    return lo


light('SUN', "Moon", (7, 30, 13), 2.2, (0.62, 0.78, 1.0), aim_at=(0, 0, 0), fog=0.5)            # behind them: cool rims
light('SPOT', "Backlight", (1.0, 13.5, 1.6), 30000, (0.66, 0.8, 1.0), aim_at=(-0.8, -2.0, 0.3), spot=80, soft=0.3)  # low behind them: long shadows at you, shafts in the fog
light('AREA', "Haze Glow", (0.8, 19, 4.5), 2400, (0.6, 0.78, 1.0), size=8, aim_at=(0.4, 2, 1))
light('AREA', "Face Fill", (0.4, -2.6, 1.4), 150, (1.0, 0.8, 0.62), size=1.6, aim_at=(-0.9, 0.6, 0.95), fog=0.0)
light('SPOT', "Moon Front", (-4.5, -3.2, 6.0), 2200, (0.55, 0.72, 1.0), aim_at=(0.3, 4.0, 0.9), spot=55, fog=0.04)
light('AREA', "Hero Rim", (-2.6, 2.6, 2.2), 300, (0.7, 0.85, 1.0), size=1.0, aim_at=(-0.9, 0.6, 1.0), fog=0.0)
light('POINT', "Quake Glow", (0.6, 4.0, 1.3), 140, (1.0, 0.42, 0.08))
light('POINT', "Saw Blood Glow", (-2.7, 1.8, 1.3), 45, (1.0, 0.16, 0.08), fog=0.2)
light('POINT', "Victim Glow", (0.9, 0.9, 0.7), 70, (1.0, 0.3, 0.2))
K.upd()
eyes_mid = (borer.pose.bones["eye.L"].head + borer.pose.bones["eye.R"].head) / 2
lamp_at = borer.matrix_world @ (eyes_mid + Vector((0.0, -0.1, 0.075)))        # the lamp on the helmet's front
light('SPOT', "Helmet Lamp", tuple(lamp_at), 900, (1.0, 0.94, 0.78), aim_at=(1.2, 1.75, 0.5), spot=32, soft=0.02)
light('POINT', "Lamp Glow", tuple(lamp_at), 12, (1.0, 0.94, 0.78), fog=1.0)
light('POINT', "Mushroom Teal", (-5.8, 8.2, 0.4), 30, (0.3, 1.0, 0.85))

# the front lights only touch the characters: the ground keeps the backlight's long shadows
cast = bpy.data.collections.new("Cast")
sc.collection.children.link(cast)
for rig in (hero, victim, quake, saw, stalker, borer, beast):
    for o in [rig] + list(rig.children_recursive):
        if o.type == 'MESH' and o.name not in cast.objects:
            cast.objects.link(o)
for nm in ("Moon Front", "Face Fill", "Hero Rim"):
    lo = bpy.data.objects.get(nm)
    try:
        lo.light_linking.receiver_collection = cast
    except Exception as e:
        print("light linking skipped:", e)

# ------------------------------------------------------------------ camera and render
cd = bpy.data.cameras.new("Cam")
cam = bpy.data.objects.new("Cam", cd)
sc.collection.objects.link(cam)
sc.camera = cam
square = MODE in ("square", "squaredraft", "layoutsq")
cam.location = (0.0, -4.2 if not square else -3.7, 0.75 if not square else 0.8)
target = Vector((0.2, 4.0, 1.62 if not square else 1.7))
cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
cd.lens = 30 if not square else 23
cd.dof.use_dof = True
cd.dof.focus_distance = (Vector((-0.9, 0.6, 1.0)) - cam.location).length
cd.dof.aperture_fstop = 3.2
for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
    try:
        sc.render.engine = eng
        break
    except Exception:
        pass
ee = sc.eevee
draft = MODE in ("draft", "squaredraft")
for attr, val in (("taa_render_samples", 24 if draft else 160), ("volumetric_tile_size", '8' if draft else '4'),
                  ("volumetric_samples", 32 if draft else 128), ("use_volumetric_shadows", True),
                  ("volumetric_end", 70.0), ("use_shadows", True), ("use_raytracing", True),
                  ("shadow_resolution_scale", 1.0), ("shadow_ray_count", 3), ("shadow_step_count", 16),
                  ("shadow_pool_size", '1024'), ("volumetric_shadow_samples", 24 if draft else 64),
                  ("use_fast_gi", True), ("fast_gi_method", 'GLOBAL_ILLUMINATION'), ("fast_gi_distance", 0.8),
                  ("fast_gi_step_count", 8 if draft else 16), ("fast_gi_ray_count", 2 if draft else 4)):
    try:
        setattr(ee, attr, val)
    except Exception as e:
        print("eevee setting skipped:", attr, e)
sc.render.resolution_x, sc.render.resolution_y = ((720, 720) if square else (960, 540)) if draft else ((1440, 1440) if square else (2560, 1440))
sc.render.resolution_percentage = 100
try:
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Medium High Contrast'
except Exception as e:
    print("look skipped:", e)
if MODE.startswith("layout"):                                       # where everyone lands on screen (0..1, y up)
    from bpy_extras.object_utils import world_to_camera_view
    K.upd()
    dg = bpy.context.evaluated_depsgraph_get()
    for nm, rig in (("hero", hero), ("victim", victim), ("quake", quake), ("saw", saw), ("stalker", stalker), ("borer", borer), ("beast", beast)):
        pts = []
        for o in [rig] + list(rig.children_recursive):
            if o.type != 'MESH':
                continue
            ev = o.evaluated_get(dg)
            m = ev.to_mesh()
            for v in list(m.vertices)[::25]:
                pts.append(world_to_camera_view(sc, cam, ev.matrix_world @ v.co))
            ev.to_mesh_clear()
        xs, ys = [p.x for p in pts], [p.y for p in pts]
        print("LAYOUT %-8s x %.2f-%.2f  y %.2f-%.2f  depth %.1f" % (nm, min(xs), max(xs), min(ys), max(ys), sum(p.z for p in pts) / len(pts)), flush=True)
    raise SystemExit
sc.render.filepath = OUT
sc.render.image_settings.file_format = 'PNG'
bpy.ops.render.render(write_still=True)
print("KEYART", OUT, flush=True)
