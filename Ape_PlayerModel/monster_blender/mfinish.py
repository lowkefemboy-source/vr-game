"""Monster finishing: bake procedural skins into the body textures, export the FBX + material list, render previews."""
import bpy, math, os, json
import numpy as np
from mathutils import Vector
import mcommon as C
import mparts as MP


class NB:
    """A tiny node-graph helper for bake materials (object-space procedural textures)."""

    def __init__(self, name):
        self.m = bpy.data.materials.new(name)
        try:
            self.m.use_nodes = True
        except Exception:
            pass
        self.nt = self.m.node_tree
        for nd in list(self.nt.nodes):
            self.nt.nodes.remove(nd)
        self.outn = self.nt.nodes.new("ShaderNodeOutputMaterial")
        self.em = self.nt.nodes.new("ShaderNodeEmission")
        self.nt.links.new(self.em.outputs[0], self.outn.inputs[0])
        tc = self.nt.nodes.new("ShaderNodeTexCoord")
        self.co = tc.outputs["Object"]
        self.uv = tc.outputs["UV"]

    def link(self, a, b):
        self.nt.links.new(a, b)

    def val(self, x):
        nd = self.nt.nodes.new("ShaderNodeValue")
        nd.outputs[0].default_value = x
        return nd.outputs[0]

    def scale(self, vec, s):
        nd = self.nt.nodes.new("ShaderNodeVectorMath")
        nd.operation = 'SCALE'
        self.link(vec, nd.inputs[0])
        nd.inputs["Scale"].default_value = s
        return nd.outputs[0]

    def warp(self, vec, amount, scale=3.0):
        """Wobble coordinates so patterns aren't too regular."""
        nz = self.nt.nodes.new("ShaderNodeTexNoise")
        self.link(vec, nz.inputs["Vector"])
        nz.inputs["Scale"].default_value = scale
        sub = self.nt.nodes.new("ShaderNodeVectorMath")
        sub.operation = 'SUBTRACT'
        self.link(nz.outputs["Color"], sub.inputs[0])
        sub.inputs[1].default_value = (0.5, 0.5, 0.5)
        sc = self.scale(sub.outputs[0], amount)
        add = self.nt.nodes.new("ShaderNodeVectorMath")
        add.operation = 'ADD'
        self.link(vec, add.inputs[0])
        self.link(sc, add.inputs[1])
        return add.outputs[0]

    def noise(self, vec, scale, detail=4.0, rough=0.55):
        nd = self.nt.nodes.new("ShaderNodeTexNoise")
        self.link(vec, nd.inputs["Vector"])
        nd.inputs["Scale"].default_value = scale
        nd.inputs["Detail"].default_value = detail
        nd.inputs["Roughness"].default_value = rough
        return nd.outputs["Fac"]

    def voronoi(self, vec, scale, feature='F1', rand=1.0):
        nd = self.nt.nodes.new("ShaderNodeTexVoronoi")
        nd.feature = feature
        self.link(vec, nd.inputs["Vector"])
        nd.inputs["Scale"].default_value = scale
        nd.inputs["Randomness"].default_value = rand
        return nd.outputs

    def ramp(self, fac, stops, interp='LINEAR'):
        nd = self.nt.nodes.new("ShaderNodeValToRGB")
        cr = nd.color_ramp
        cr.interpolation = interp
        while len(cr.elements) > len(stops):
            cr.elements.remove(cr.elements[-1])
        while len(cr.elements) < len(stops):
            cr.elements.new(0.5)
        for el, (pos, col) in zip(cr.elements, stops):
            el.position = pos
            el.color = (*col, 1) if len(col) == 3 else col
        self.link(fac, nd.inputs["Fac"])
        return nd.outputs["Color"]

    def mix(self, a, b, fac, blend='MIX'):
        nd = self.nt.nodes.new("ShaderNodeMix")
        nd.data_type = 'RGBA'
        nd.blend_type = blend
        for sock, v in ((nd.inputs["Factor"], fac), (nd.inputs[6], a), (nd.inputs[7], b)):
            if isinstance(v, (int, float)):
                sock.default_value = v
            elif isinstance(v, tuple):
                sock.default_value = (*v, 1) if len(v) == 3 else v
            else:
                self.link(v, sock)
        return nd.outputs[2]

    def math(self, op, a, b=0.0, clamp=True):
        nd = self.nt.nodes.new("ShaderNodeMath")
        nd.operation = op
        nd.use_clamp = clamp
        for sock, v in ((nd.inputs[0], a), (nd.inputs[1], b)):
            if isinstance(v, (int, float)):
                sock.default_value = v
            else:
                self.link(v, sock)
        return nd.outputs[0]

    def band(self, fac, center, width):
        """1 where fac is near center (thin lines from noise)."""
        d = self.math('SUBTRACT', fac, center, clamp=False)
        d = self.math('ABSOLUTE', d, clamp=False)
        return self.math('LESS_THAN', d, width)

    def smoothstep(self, fac, e0, e1):
        nd = self.nt.nodes.new("ShaderNodeMapRange")
        nd.interpolation_type = 'SMOOTHSTEP'
        self.link(fac, nd.inputs["Value"])
        nd.inputs["From Min"].default_value = e0
        nd.inputs["From Max"].default_value = e1
        return nd.outputs["Result"]

    def sep(self, vec):
        """x, y, z of a vector (object space = model space here)."""
        nd = self.nt.nodes.new("ShaderNodeSeparateXYZ")
        self.link(vec, nd.inputs[0])
        return nd.outputs[0], nd.outputs[1], nd.outputs[2]

    def mul3(self, vec, sx, sy, sz):
        nd = self.nt.nodes.new("ShaderNodeVectorMath")
        nd.operation = 'MULTIPLY'
        self.link(vec, nd.inputs[0])
        nd.inputs[1].default_value = (sx, sy, sz)
        return nd.outputs[0]

    def ao(self, distance=0.06):
        """Baked ambient occlusion (creases, ribs, under rocks) as 0..1."""
        nd = self.nt.nodes.new("ShaderNodeAmbientOcclusion")
        nd.samples = 16
        nd.inputs["Distance"].default_value = distance
        return nd.outputs["AO"]

    def shade(self, col, ao_amount=0.55, distance=0.06):
        """Darken a colour in the creases."""
        return self.mix(col, (0.0, 0.0, 0.0), self.math('MULTIPLY', self.math('SUBTRACT', 1.0, self.ao(distance)), ao_amount))

    def image(self, img):
        nd = self.nt.nodes.new("ShaderNodeTexImage")
        nd.image = img
        self.link(self.uv, nd.inputs["Vector"])
        return nd.outputs["Color"]

    def lum(self, color):
        nd = self.nt.nodes.new("ShaderNodeRGBToBW")
        self.link(color, nd.inputs[0])
        return nd.outputs[0]

    def out(self, color):
        self.link(color, self.em.inputs["Color"])


def source_image(label):
    for m in C.me.materials:
        if m and m.node_tree:
            for nd in m.node_tree.nodes:
                if nd.bl_idname == "ShaderNodeTexImage" and nd.label == label and nd.image:
                    return nd.image
    return None


def bake(slot_recipes, size=1024):
    """slot_recipes: {slot index: (out_name, fn(nb) -> color socket)}. Bakes each body material slot's recipe into
    its own image (object space, so there are no seams) and returns {slot: png path}."""
    sc = C.sc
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
    sc.cycles.samples = 16
    keep = list(C.me.materials)
    paths, imgs = {}, {}
    for slot in range(len(keep)):
        if slot in slot_recipes:
            nm, fn = slot_recipes[slot]
            nb = NB("bake_" + nm)
            nb.out(fn(nb))
            img = bpy.data.images.new(nm, size, size, alpha=False)
            tn = nb.nt.nodes.new("ShaderNodeTexImage")
            tn.image = img
            nb.nt.nodes.active = tn
            C.me.materials[slot] = nb.m
            imgs[slot] = img
        else:                                        # not baked: a dummy target so Cycles doesn't complain
            nb = NB("skip%d" % slot)
            tn = nb.nt.nodes.new("ShaderNodeTexImage")
            tn.image = bpy.data.images.new("skip%d" % slot, 8, 8)
            nb.nt.nodes.active = tn
            C.me.materials[slot] = nb.m
    for ob in sc.objects:
        ob.select_set(ob == C.body)
    bpy.context.view_layer.objects.active = C.body
    bpy.ops.object.bake(type='EMIT', margin=8, use_clear=True)
    for slot, img in imgs.items():
        p = os.path.join(TEXD, img.name + ".png")
        img.filepath_raw = p
        img.file_format = 'PNG'
        img.save()
        paths[slot] = p
    for i, m in enumerate(keep):
        C.me.materials[i] = m
    return paths


TEXD = "."
OUT = "."


def set_body_material(slot, name):
    C.me.materials[slot] = MP.blender_mat(name)


# ------------------------------------------------------------------ export
def export(fbx_name, rigid, markers=()):
    """rigid: Blender objects carried by one bone each (named W_<bone>_<part>)."""
    sc = C.sc
    keep = [C.rig, C.body] + list(rigid) + list(markers)
    for ob in sc.objects:
        ob.select_set(ob in keep)
    bpy.context.view_layer.objects.active = C.rig
    path = os.path.join(OUT, fbx_name)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
                             use_mesh_modifiers=False, mesh_smooth_type='FACE', use_tspace=True, add_leaf_bones=False,
                             use_armature_deform_only=True, bake_anim=False, path_mode='RELATIVE',
                             embed_textures=False, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z',
                             axis_up='Y', primary_bone_axis='Y', secondary_bone_axis='X')
    used = set()
    for ob in [C.body] + list(rigid):
        for m in ob.data.materials:
            if m:
                used.add(m.name)
    info = {"materials": []}
    for nm in MP.ORDER:
        if nm not in used:
            continue
        s = dict(MP.MATS[nm])
        for k in ("tex", "emit_tex"):
            if s[k]:
                s[k] = os.path.basename(s[k])
        s["name"] = nm
        info["materials"].append(s)
    info["rigid"] = [ob.name for ob in rigid]
    with open(path.replace(".fbx", ".json"), "w") as fh:
        json.dump(info, fh, indent=1)
    print("EXPORTED", path, "verts", len(C.body.data.vertices), "+", sum(len(o.data.vertices) for o in rigid),
          flush=True)


# ------------------------------------------------------------------ preview
EYE_TEX = os.path.join(os.path.dirname(bpy.data.filepath), "textures", "Ape_Eye.png")


def preview(path, views, size=(500, 700), close=None):
    """views: list of (eye, target). close: one or more (eye, target, lens) detail shots. Saves one wide sheet."""
    sc = C.sc
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
        try:
            sc.render.engine = eng
            break
        except Exception:
            pass
    sc.render.resolution_x, sc.render.resolution_y = size
    try:
        sc.view_settings.view_transform = 'AgX'
    except Exception:
        pass
    w = bpy.data.worlds.new("Dark")
    sc.world = w
    try:
        w.use_nodes = True
        w.node_tree.nodes["Background"].inputs[0].default_value = (0.03, 0.032, 0.04, 1)
    except Exception:
        pass
    for nm, loc, e, col, s in (("Key", (1.6, -2.2, 2.2), 260, (1.0, 0.92, 0.85), 1.6),
                               ("Rim", (-1.4, 1.8, 1.9), 380, (0.55, 0.65, 1.0), 1.2),
                               ("Fill", (-2.0, -1.6, 0.6), 90, (0.9, 0.8, 0.75), 2.0)):
        ld = bpy.data.lights.new(nm, 'AREA')
        ld.energy, ld.color, ld.size = e, col, s
        lo = bpy.data.objects.new(nm, ld)
        lo.location = loc
        lo.rotation_euler = (Vector((0, 0, 0.7)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.collection.objects.link(lo)
    fl = bpy.data.meshes.new("Floor")
    fl.from_pydata([(-6, -6, -0.62), (6, -6, -0.62), (6, 6, -0.62), (-6, 6, -0.62)], [], [(0, 1, 2, 3)])
    fo = bpy.data.objects.new("Floor", fl)
    fm = bpy.data.materials.new("FloorMat")
    fm.use_nodes = True
    fm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.09, 0.085, 0.08, 1)
    fl.materials.append(fm)
    sc.collection.objects.link(fo)
    cd = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    tiles = []
    if close and not isinstance(close[0][0], (int, float)):
        closes = list(close)
    else:
        closes = [close] if close else []
    shots = [(e, t, 50) for e, t in views] + closes
    for k, (eye, tgt, lens) in enumerate(shots):
        cd.lens = lens
        cam.location = eye
        cam.rotation_euler = (Vector(tgt) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        p = path.replace(".png", "_%d.png" % k)
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        tiles.append(np.array(bpy.data.images.load(p).pixels[:], dtype=np.float32).reshape(size[1], size[0], 4))
    out = np.hstack(tiles)
    img = bpy.data.images.new("sheet", out.shape[1], out.shape[0])
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    print("PREVIEW", path, flush=True)
