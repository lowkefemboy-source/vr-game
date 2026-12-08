"""Helpers for the key art: the game's own models and materials brought into Blender, and bone posing."""
import bpy, json, math, os
from mathutils import Vector, Matrix, Quaternion

G = "C:/Users/lowke/vr game/Assets/Gorilla/"
AP = "C:/Users/lowke/vr game/Ape_PlayerModel/"


def img(path, noncolor=False):
    im = bpy.data.images.load(path, check_existing=True)
    if noncolor:
        im.colorspace_settings.name = "Non-Color"
    return im


def mat(name, tex=None, color=(1, 1, 1), rough=0.6, metal=0.0, clip=False, emit=None, emit_tex=None, normal=None,
        tile=1.0, strength=1.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    bs = nt.nodes["Principled BSDF"]
    bs.inputs["Roughness"].default_value = rough
    bs.inputs["Metallic"].default_value = metal
    bs.inputs["Base Color"].default_value = (*color[:3], 1)
    uv = None
    if tile != 1.0:
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (tile, tile, 1)
        nt.links.new(nt.nodes.new("ShaderNodeTexCoord").outputs["UV"], mp.inputs["Vector"])
        uv = mp.outputs["Vector"]

    def tnode(path, noncolor=False):
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = img(path, noncolor)
        if uv is not None:
            nt.links.new(uv, t.inputs["Vector"])
        return t
    if tex and os.path.exists(tex):
        t = tnode(tex)
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = 'RGBA'
        mul.blend_type = 'MULTIPLY'
        mul.inputs["Factor"].default_value = 1.0
        mul.inputs[6].default_value = (*color[:3], 1)
        nt.links.new(t.outputs["Color"], mul.inputs[7])
        nt.links.new(mul.outputs[2], bs.inputs["Base Color"])
        if clip:
            nt.links.new(t.outputs["Alpha"], bs.inputs["Alpha"])
    if normal and os.path.exists(normal):
        n = tnode(normal, True)
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.8
        nt.links.new(n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bs.inputs["Normal"])
    if emit:
        bs.inputs["Emission Strength"].default_value = strength
        if emit_tex and os.path.exists(emit_tex):
            e = tnode(emit_tex)
            mul = nt.nodes.new("ShaderNodeMix")
            mul.data_type = 'RGBA'
            mul.blend_type = 'MULTIPLY'
            mul.inputs["Factor"].default_value = 1.0
            mul.inputs[6].default_value = (*emit[:3], 1)
            nt.links.new(e.outputs["Color"], mul.inputs[7])
            nt.links.new(mul.outputs[2], bs.inputs["Emission Color"])
        else:
            bs.inputs["Emission Color"].default_value = (*emit[:3], 1)
    return m


def base_name(n):
    return n.split(".")[0]


# ------------------------------------------------------------------ the Big Forest
def forest():
    """Imports the forest's tree/rock/log models (P_<name>_L0) with their real textures. Returns {name: object}."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=G + "BigForest/BigForest.fbx")
    new = [o for o in bpy.data.objects if o not in before]
    specs = json.load(open(G + "BigForest/BigForest_Materials.json"))["items"]
    T = G + "BigForest/Textures/T_"
    mats = {}
    for s in specs:
        tex = T + s["tex"] + ".png" if s.get("tex") else None
        e = s.get("emission") or [0, 0, 0]
        mats[s["name"]] = mat(s["name"] + "_KA", tex, s["color"], rough=1 - s.get("smooth", 0.1), metal=s.get("metal", 0),
                              clip=s.get("mode") == "cutout", emit=e if sum(e) > 0 else None,
                              normal=(T + s["tex"] + "_N.png") if s.get("tex") else None, strength=3.0)
    protos = {}
    for o in new:
        if o.type == 'MESH' and o.name.startswith("P_") and o.name.endswith("_L0"):
            mw = o.matrix_world.copy()                  # free it from any parent before the rest is deleted
            o.parent = None
            o.matrix_world = mw
            for i, m in enumerate(o.data.materials):
                if m and base_name(m.name) in mats:
                    o.data.materials[i] = mats[base_name(m.name)]
            protos[o.name[2:-3]] = o
            o.hide_render = True
            o.hide_viewport = True
    for o in new:                                  # everything else from the map goes
        if o.name[2:-3] not in protos or not o.name.endswith("_L0"):
            if o.type in ('MESH', 'EMPTY', 'CURVE'):
                bpy.data.objects.remove(o, do_unlink=True)
    return protos, mats


def place(protos, name, x, y, z=0.0, yaw=0.0, scale=1.0):
    src = protos[name]
    o = src.copy()
    bpy.context.scene.collection.objects.link(o)
    o.hide_render = False
    o.hide_viewport = False
    base = src.matrix_world.copy()
    o.matrix_world = Matrix.Translation((x, y, z)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Scale(scale, 4) @ base
    return o


# ------------------------------------------------------------------ characters
def gorilla(name, fur=(1, 1, 1)):
    """The player gorilla straight from its .blend (full fur, skin and eye materials), fur tinted like in the game."""
    with bpy.data.libraries.load(AP + "Ape_PlayerModel.blend", link=False) as (src, dst):
        dst.objects = ["Ape_Rig", "Ape_Body"]
    rig, body = dst.objects
    for o in (rig, body):
        bpy.context.scene.collection.objects.link(o)
    rig.name, body.name = name + "_Rig", name + "_Body"
    body.data = body.data.copy()
    for i, m in enumerate(body.data.materials):
        if m and "Fur" in m.name:
            m2 = m.copy()
            body.data.materials[i] = m2
            for nd in m2.node_tree.nodes:
                if nd.bl_idname == "ShaderNodeBsdfPrincipled":
                    link = nd.inputs["Base Color"].links
                    if link:
                        mul = m2.node_tree.nodes.new("ShaderNodeMix")
                        mul.data_type = 'RGBA'
                        mul.blend_type = 'MULTIPLY'
                        mul.inputs["Factor"].default_value = 1.0
                        mul.inputs[6].default_value = (*fur, 1)
                        m2.node_tree.links.new(link[0].from_socket, mul.inputs[7])
                        m2.node_tree.links.new(mul.outputs[2], nd.inputs["Base Color"])
    return rig


def monster(fbx, json_path=None, beast=False):
    """A monster from its game FBX, materials rebuilt from the list it was exported with, weapons parented to bones."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=fbx)
    new = [o for o in bpy.data.objects if o not in before]
    rig = next(o for o in new if o.type == 'ARMATURE')
    mats = {}
    if json_path:
        T = os.path.dirname(fbx) + "/Textures/"
        for s in json.load(open(json_path))["materials"]:
            mats[s["name"]] = mat(s["name"] + "_KA", T + s["tex"] if s.get("tex") else None, s["color"], s["rough"],
                                  s["metal"], s["clip"], s["emit"], T + s["emit_tex"] if s.get("emit_tex") else None,
                                  strength=2.2)
    if beast:
        T = G + "Model/textures/"
        mats["Monster_Fur"] = mat("BeastFur_KA", T + "Monster_Fur.png", rough=0.8)
        mats["Monster_Skin"] = mat("BeastSkin_KA", T + "Monster_Skin.png", rough=0.55)
        mats["Monster_Eye"] = mat("BeastEye_KA", T + "Ape_Eye.png", (1, 0.4, 0.1), 0.1, emit=(3, 0.6, 0.08),
                                  emit_tex=T + "Ape_Eye.png", strength=2.2)
        mats["Monster_Teeth"] = mat("BeastTeeth_KA", None, (0.62, 0.55, 0.38), 0.4)
        mats["Monster_Bone"] = mat("BeastBone_KA", None, (0.4, 0.33, 0.23), 0.5)
    for o in new:
        if o.type == 'MESH':
            for i, m in enumerate(o.data.materials):
                if m and base_name(m.name) in mats:
                    o.data.materials[i] = mats[base_name(m.name)]
        if o.name.startswith("W_"):                     # weapon parts ride their bone
            rest = o.name[2:]
            bone = rest[:rest.rfind("_")]
            mw = o.matrix_world.copy()
            o.parent = rig
            o.parent_type = 'BONE'
            o.parent_bone = bone
            bpy.context.view_layer.update()
            o.matrix_world = mw
    return rig


# ------------------------------------------------------------------ posing
def upd():
    bpy.context.view_layer.update()


def bone_dir(rig, b):
    pb = rig.pose.bones[b]
    return ((rig.matrix_world @ pb.tail) - (rig.matrix_world @ pb.head)).normalized()


def rotate(rig, b, R):
    """Rotate a pose bone by a world-space rotation (3x3) about its head."""
    upd()
    pb = rig.pose.bones[b]
    M = rig.matrix_world @ pb.matrix
    h = M.translation.copy()
    M2 = Matrix.Translation(h) @ R.to_4x4() @ Matrix.Translation(-h) @ M
    pb.matrix = rig.matrix_world.inverted() @ M2
    upd()


def aim(rig, b, direction):
    d = Vector(direction).normalized()
    rotate(rig, b, bone_dir(rig, b).rotation_difference(d).to_matrix())


def turn(rig, b, axis, deg):
    rotate(rig, b, Matrix.Rotation(math.radians(deg), 3, Vector(axis)))


def arm_pose(rig, side, upper, fore, hand=None):
    """Directions in the body's own frame: x = outward from that side, y = backward (the model faces -y), z = up."""
    s = 1 if side == "L" else -1
    R = rig.matrix_world.to_3x3().normalized()
    f = lambda v: R @ Vector((v[0] * s, v[1], v[2]))
    aim(rig, "upper_arm." + side, f(upper))
    aim(rig, "forearm." + side, f(fore))
    if hand:
        aim(rig, "hand." + side, f(hand))


def jaw_open(rig, deg):
    """Open the mouth: hinge across the face (eye to eye), chin moving away from the eyes."""
    upd()
    eL = rig.matrix_world @ rig.pose.bones["eye.L"].head
    eR = rig.matrix_world @ rig.pose.bones["eye.R"].head
    axis = (eR - eL).normalized()
    for sgn in (1, -1):
        jb = rig.pose.bones["jaw"]
        before = rig.matrix_world @ jb.tail
        turn(rig, "jaw", axis, deg * sgn)
        after = rig.matrix_world @ rig.pose.bones["jaw"].tail
        mid = (eL + eR) / 2
        if (after - mid).length > (before - mid).length:
            return
        turn(rig, "jaw", axis, -deg * sgn)


def eyes(rig, k):
    for e in ("eye.L", "eye.R"):
        rig.pose.bones[e].scale = (k, k, k)


def hide_arm(rig, side):
    for b in ("upper_arm.", "forearm.", "hand."):
        rig.pose.bones[b + side].scale = (0.001, 0.001, 0.001)


def look(rig, deg_yaw, deg_pitch=0.0, chest=0.0):
    """Turn the head (and some of the chest) about the body's own up and side axes."""
    R = rig.matrix_world.to_3x3().normalized()
    up, side = R @ Vector((0, 0, 1)), R @ Vector((1, 0, 0))
    if chest:
        turn(rig, "chest", up, chest)
    turn(rig, "head", up, deg_yaw)
    if deg_pitch:
        turn(rig, "head", side, deg_pitch)
