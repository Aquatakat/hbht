"""Makes the test models here as an artist's Blender would: a person skinned to an armature, and a creature built of parts. Everything in them is made up here.

    blender --background --factory-startup --python make.py -- <folder> [person|creature|...]

Written for Blender 5.3. What it exports is checked in, so that the tests need no Blender.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

OUT = sys.argv[sys.argv.index("--") + 1]
ONLY = sys.argv[sys.argv.index("--") + 2:]
FPS = 30


def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS


def material(name, color, image=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    shader = m.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = 0.9
    if image:
        node = m.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = image
        m.node_tree.links.new(node.outputs["Color"], shader.inputs["Base Color"])
    return m


def cloth(name, a, b, size=32):
    """A woven check, drawn a pixel at a time."""
    image = bpy.data.images.new(name, size, size)
    pixels = []
    for y in range(size):
        for x in range(size):
            c = a if (x // 4 + y // 4) % 2 else b
            shade = 0.9 + 0.1 * ((x * 7 + y * 13) % 5) / 4
            pixels += [c[0] * shade, c[1] * shade, c[2] * shade, 1]
    image.pixels = pixels
    image.pack()
    return image


class Shape:
    """A mesh put together from tubes, each ring of which is weighted to bones."""

    def __init__(self):
        self.verts, self.faces, self.mats, self.uvs, self.weights = [], [], [], [], []

    def tube(self, rings, mat, sides=8, caps=True):
        """rings: (centre, radius across, radius deep, {bone: weight}), across and deep being X and the other way about the tube."""
        first = len(self.verts)
        centres = [Vector(r[0]) for r in rings]
        for i, (centre, wide, deep, weights) in enumerate(rings):
            along = (centres[min(i + 1, len(rings) - 1)] - centres[max(i - 1, 0)]).normalized()
            across = Vector((1, 0, 0)) if abs(along.x) < 0.8 else Vector((0, 0, 1))
            across = (across - along * across.dot(along)).normalized()
            other = along.cross(across)
            for s in range(sides):
                a = 2 * math.pi * s / sides
                self.verts.append(Vector(centre) + across * math.cos(a) * wide + other * math.sin(a) * deep)
                self.weights.append(weights)
        for i in range(len(rings) - 1):
            for s in range(sides):
                n = (s + 1) % sides
                a, b = first + i * sides, first + (i + 1) * sides
                self.faces.append((a + s, a + n, b + n, b + s))
                self.uvs.append([(s / sides * 2, i), ((s + 1) / sides * 2, i), ((s + 1) / sides * 2, i + 1), (s / sides * 2, i + 1)])
                self.mats.append(mat)
        if caps:
            for ring, turn in ((0, -1), (len(rings) - 1, 1)):
                at = first + ring * sides
                self.faces.append(tuple(at + s for s in range(sides))[::turn])
                self.uvs.append([(0.5 + 0.5 * math.cos(2 * math.pi * s / sides), 0.5 + 0.5 * math.sin(2 * math.pi * s / sides)) for s in range(sides)][::turn])
                self.mats.append(mat)

    def ball(self, centre, size, weights, mat, sides=10, rows=6):
        rings = []
        for r in range(rows + 1):
            a = math.pi * (0.06 + 0.88 * r / rows)
            rings.append(((centre[0], centre[1], centre[2] - math.cos(a) * size[2]), math.sin(a) * size[0], math.sin(a) * size[1], weights))
        self.tube(rings, mat, sides)

    def object(self, name, materials):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        layer = mesh.uv_layers.new(name="UVMap")
        for poly, uvs, mat in zip(mesh.polygons, self.uvs, self.mats):
            poly.material_index = mat
            poly.use_smooth = len(poly.vertices) == 4
            for loop, uv in zip(poly.loop_indices, uvs):
                layer.data[loop].uv = uv
        for m in materials:
            mesh.materials.append(m)
        mesh.update()
        mesh.validate()
        made = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(made)
        for v, weights in enumerate(self.weights):
            for bone, weight in weights.items():
                (made.vertex_groups.get(bone) or made.vertex_groups.new(name=bone)).add([v], weight, "REPLACE")
        return made


# ---- The person ----------------------------------------------------------------------------------------------------------

THIGH, SHIN, ANKLE = 0.40, 0.40, 0.08
HIP = THIGH + SHIN + ANKLE - 0.01
BONES = [  # name, head, tail, under
    ("hips", (0, 0, HIP), (0, 0, 1.0), None),
    ("spine", (0, 0, 1.0), (0, 0.005, 1.2), "hips"),
    ("chest", (0, 0.005, 1.2), (0, 0, 1.4), "spine"),
    ("neck", (0, 0, 1.4), (0, -0.01, 1.48), "chest"),
    ("head", (0, -0.01, 1.48), (0, -0.01, 1.7), "neck"),
]
for side, s in (("L", 1), ("R", -1)):
    BONES += [
        (f"upper_arm.{side}", (s * 0.17, 0, 1.36), (s * 0.36, 0.01, 1.18), "chest"),
        (f"forearm.{side}", (s * 0.36, 0.01, 1.18), (s * 0.53, -0.02, 1.0), f"upper_arm.{side}"),
        (f"hand.{side}", (s * 0.53, -0.02, 1.0), (s * 0.6, -0.035, 0.92), f"forearm.{side}"),
        (f"thigh.{side}", (s * 0.09, 0, HIP), (s * 0.09, 0, HIP - THIGH), "hips"),
        (f"shin.{side}", (s * 0.09, 0, HIP - THIGH), (s * 0.09, 0, HIP - THIGH - SHIN), f"thigh.{side}"),
        (f"foot.{side}", (s * 0.09, 0, HIP - THIGH - SHIN), (s * 0.09, -0.15, 0.02), f"shin.{side}"),
        # What an animator pulls the rig about by, which moves no vertex.
        (f"ik_foot.{side}", (s * 0.09, 0.1, 0.05), (s * 0.09, 0.3, 0.05), None),
    ]

# As many bones as a model made with care has: three to a finger, and those that share a limb's twist, a face's eyes and jaw, and the toes.
FINGERS = [("thumb", 0.45, -0.03, 0.022), ("index", 1.0, -0.026, 0.026), ("middle", 1.02, -0.009, 0.029), ("ring", 1.0, 0.008, 0.026), ("little", 0.95, 0.024, 0.02)]  # name, how far down the hand, how far aside, each joint's length
MORE = [("jaw", (0, -0.03, 1.55), (0, -0.1, 1.52), "head")]
for side, s in (("L", 1), ("R", -1)):
    MORE += [(f"eye.{side}", (s * 0.035, -0.08, 1.615), (s * 0.035, -0.12, 1.615), "head"), (f"clavicle.{side}", (s * 0.03, 0, 1.38), (s * 0.16, 0, 1.38), "chest"), (f"toes.{side}", (s * 0.09, -0.12, 0.03), (s * 0.09, -0.18, 0.03), f"foot.{side}")]
    for limb in ("upper_arm", "forearm", "thigh", "shin"):
        under = next(b for b in BONES if b[0] == f"{limb}.{side}")
        MORE.append((f"{limb}_twist.{side}", tuple((a + b) / 2 for a, b in zip(under[1], under[2])), under[2], f"{limb}.{side}"))
    start, end = Vector((s * 0.53, -0.02, 1.0)), Vector((s * 0.6, -0.035, 0.92))
    for finger, down, aside, length in FINGERS:
        along = (end - start).normalized() if finger != "thumb" else Vector((s * 0.35, -0.6, -0.72)).normalized()
        at, under = start.lerp(end, down) + Vector((0, aside, 0)), f"hand.{side}"
        for n in (1, 2, 3):
            MORE.append((f"{finger}{n}.{side}", tuple(at), tuple(at + along * length), under))
            at, under = at + along * length, f"{finger}{n}.{side}"


def with_hands(body, head):
    """The person's shapes with fingers on them, and what the more bones share with those the shapes were made for."""
    for name, start, end, under in MORE:
        if name[:-3] not in (f[0] for f in FINGERS):
            continue
        a, b = Vector(start), Vector(end)
        thick = 0.0095 if name[-3] != "3" else 0.008
        body.tube([(a, thick, thick, {name: 0.6, under: 0.4}), (a.lerp(b, 0.5), thick, thick, {name: 1}), (b, thick * 0.85, thick * 0.85, {name: 1})], 0, 6)
    twists = {b[3]: b[0] for b in MORE if "_twist" in b[0]}
    for weights in {id(w): w for w in body.weights}.values():
        for limb, twist in twists.items():
            if limb in weights:
                weights[twist] = weights[limb] = weights[limb] / 2
    for i, (vert, weights) in enumerate(zip(head.verts, head.weights)):
        if vert.y < -0.09 and vert.z > 1.6 and abs(vert.x) > 0.02:
            head.weights[i] = {"eye.L" if vert.x > 0 else "eye.R": 1}
        elif vert.y < -0.06 and vert.z < 1.54:
            head.weights[i] = {"head": 0.5, "jaw": 0.5}


def person_shapes():
    skin, tunic, hose, boot = range(4)
    body = Shape()
    # The tunic, from its hem to the neck.
    body.tube([((0, 0, 0.6), 0.25, 0.2, {"hips": 0.4, "thigh.L": 0.3, "thigh.R": 0.3}), ((0, 0, 0.78), 0.21, 0.165, {"hips": 0.8, "thigh.L": 0.1, "thigh.R": 0.1}), ((0, 0, 0.95), 0.155, 0.115, {"hips": 0.7, "spine": 0.3}),
               ((0, 0, 1.08), 0.135, 0.1, {"spine": 0.8, "hips": 0.2}), ((0, 0, 1.22), 0.165, 0.115, {"chest": 0.6, "spine": 0.4}), ((0, 0, 1.34), 0.18, 0.11, {"chest": 1}), ((0, 0, 1.42), 0.08, 0.07, {"chest": 0.7, "neck": 0.3})], tunic, 12)
    for side, s in (("L", 1), ("R", -1)):
        up, fore, hand = f"upper_arm.{side}", f"forearm.{side}", f"hand.{side}"
        body.tube([((s * 0.13, 0, 1.37), 0.06, 0.065, {"chest": 0.7, up: 0.3}), ((s * 0.19, 0, 1.34), 0.06, 0.065, {up: 1}), ((s * 0.33, 0.01, 1.208), 0.05, 0.05, {up: 0.75, fore: 0.25}),
                   ((s * 0.4, 0.005, 1.14), 0.047, 0.047, {fore: 0.8, up: 0.2}), ((s * 0.49, -0.01, 1.045), 0.05, 0.05, {fore: 1})], tunic)
        body.tube([((s * 0.47, -0.01, 1.065), 0.03, 0.03, {fore: 1}), ((s * 0.53, -0.02, 1.0), 0.03, 0.03, {fore: 0.5, hand: 0.5}), ((s * 0.56, -0.028, 0.965), 0.042, 0.03, {hand: 1}), ((s * 0.6, -0.035, 0.92), 0.025, 0.02, {hand: 1})], skin)
        thigh, shin, foot = f"thigh.{side}", f"shin.{side}", f"foot.{side}"
        body.tube([((s * 0.075, 0, 0.88), 0.07, 0.08, {thigh: 0.6, "hips": 0.4}), ((s * 0.085, 0, 0.7), 0.068, 0.075, {thigh: 1}), ((s * 0.09, 0, HIP - THIGH + 0.04), 0.06, 0.062, {thigh: 0.7, shin: 0.3}),
                   ((s * 0.09, 0, HIP - THIGH - 0.04), 0.057, 0.06, {shin: 0.7, thigh: 0.3}), ((s * 0.09, 0.005, 0.3), 0.055, 0.06, {shin: 1})], hose)
        body.tube([((s * 0.09, 0.005, 0.34), 0.064, 0.068, {shin: 1}), ((s * 0.09, 0, 0.14), 0.05, 0.055, {shin: 0.8, foot: 0.2}), ((s * 0.09, 0, 0.07), 0.052, 0.06, {foot: 0.8, shin: 0.2})], boot)
        body.tube([((s * 0.09, 0.07, 0.045), 0.045, 0.045, {foot: 1}), ((s * 0.09, -0.02, 0.05), 0.05, 0.05, {foot: 1}), ((s * 0.09, -0.12, 0.035), 0.048, 0.035, {foot: 1}), ((s * 0.09, -0.16, 0.03), 0.03, 0.025, {foot: 1})], boot)
    body.tube([((0, 0, 1.38), 0.05, 0.05, {"neck": 1}), ((0, -0.005, 1.5), 0.045, 0.05, {"neck": 0.5, "head": 0.5})], skin)
    head = Shape()
    head.ball((0, -0.015, 1.59), (0.085, 0.1, 0.12), {"head": 1}, 0)
    head.tube([((0, -0.105, 1.6), 0.012, 0.012, {"head": 1}), ((0, -0.135, 1.575), 0.018, 0.012, {"head": 1})], 0, 6)
    for s in (1, -1):
        head.ball((s * 0.035, -0.103, 1.615), (0.012, 0.008, 0.014), {"head": 1}, 2, 6, 4)
    head.ball((0, 0.012, 1.62), (0.098, 0.105, 0.1), {"head": 1}, 1)
    head.ball((0, 0.12, 1.6), (0.05, 0.05, 0.05), {"head": 1}, 1)
    return body, head


# ---- Her face ------------------------------------------------------------------------------------------------------------

FACE = [("jaw", (0, -0.03, 1.55), (0, -0.1, 1.52), "head")]
for side, s in (("L", 1), ("R", -1)):
    FACE += [(f"eye.{side}", (s * 0.034, -0.088, 1.615), (s * 0.034, -0.13, 1.615), "head"), (f"brow.{side}", (s * 0.034, -0.105, 1.65), (s * 0.06, -0.1, 1.65), "head")]


def face_shape():
    """A head with eyes that turn, lids over them, brows and a mouth, and what each shape key does to its vertices."""
    skin, hair, white, dark, lips = range(5)
    head, keys = Shape(), {k: {} for k in ("blink.L", "blink.R", "smile", "frown.L", "frown.R", "mouth_open")}
    head.ball((0, -0.015, 1.59), (0.085, 0.1, 0.12), {"head": 1}, skin, 20, 12)
    head.tube([((0, -0.108, 1.6), 0.011, 0.011, {"head": 1}), ((0, -0.135, 1.575), 0.016, 0.011, {"head": 1})], skin, 8)
    head.ball((0, 0.022, 1.63), (0.098, 0.105, 0.1), {"head": 1}, hair, 16, 8)
    head.ball((0, 0.13, 1.6), (0.05, 0.05, 0.05), {"head": 1}, hair)
    ball = 0.024
    for side, s in (("L", 1), ("R", -1)):
        middle = Vector((s * 0.034, -0.088, 1.615))
        on = lambda up, across, by: middle + Vector((math.cos(up) * math.sin(across), -math.cos(up) * math.cos(across), math.sin(up))) * by
        # The white, and the iris on it, are the eye bone's.
        head.ball(middle, (ball, ball, ball), {f"eye.{side}": 1}, white, 14, 10)
        first = len(head.verts)
        for ring in (0, 0.2, 0.4):
            for i in range(12):
                a = 2 * math.pi * i / 12
                head.verts.append(on(ring * math.sin(a), ring * math.cos(a), ball * 1.03))
                head.weights.append({f"eye.{side}": 1})
        for ring in (0, 1):
            for i in range(12):
                a, b = first + 12 * ring + i, first + 12 * ring + (i + 1) % 12
                head.faces.append((a, b, b + 12, a + 12) if ring else (a, b + 12, a + 12))
                head.uvs.append([(0, 0)] * len(head.faces[-1]))
                head.mats.append(dark)
        # The lids, which are the head's, and come down and up over the ball.
        for top, open_, shut in ((True, 38, -12), (False, -42, -12)):
            first, rows, sides = len(head.verts), 4, 10
            for row in range(rows + 1):
                for i in range(sides + 1):
                    across = math.radians(-80 + 160 * i / sides)
                    far = 85 if top else -85
                    up = lambda edge: math.radians(far + (edge - far) * row / rows)
                    head.verts.append(on(up(open_), across, ball * 1.12))
                    head.weights.append({"head": 1})
                    keys[f"blink.{side}"][len(head.verts) - 1] = on(up(shut), across, ball * 1.12) - head.verts[-1]
            for row in range(rows):
                for i in range(sides):
                    a, b = first + row * (sides + 1) + i, first + (row + 1) * (sides + 1) + i
                    head.faces.append((a, b, b + 1, a + 1) if top else (a, a + 1, b + 1, b))
                    head.uvs.append([(0, 0)] * 4)
                    head.mats.append(skin)
        brow = {f"brow.{side}": 1}
        head.tube([((s * 0.014, -0.118, 1.653), 0.004, 0.004, brow), ((s * 0.034, -0.115, 1.658), 0.005, 0.005, brow), ((s * 0.056, -0.1, 1.653), 0.004, 0.004, brow)], hair, 6)
    # A mouth of two lips, whose lower goes with the jaw.
    for lower in (False, True):
        first, count = len(head.verts), 8
        for row in (0, 1):
            for i in range(count + 1):
                x = -0.03 + 0.06 * i / count
                at = Vector((x, -0.119 + 9 * x * x, 1.538 + (0.004 if not lower else -0.004) * (row if not lower else 1 - row)))
                head.verts.append(at)
                head.weights.append({"head": 1} if not lower else {"head": 0.4, "jaw": 0.6})
                v, out = len(head.verts) - 1, (x / 0.03) ** 2
                keys["smile"][v] = Vector((x * 0.25, 0.006 * out, 0.016 * out - 0.004 * (1 - out)))
                keys["frown.L" if x > 0 else "frown.R"][v] = Vector((0, 0.002 * out, -0.014 * out + 0.004 * (1 - out)))
                keys["mouth_open"][v] = Vector((-x * 0.2, 0, (-0.02 if lower else 0.003) * (1 - out)))
        for i in range(count):
            a, b = first + i, first + count + 1 + i
            head.faces.append((a, a + 1, b + 1, b))
            head.uvs.append([(0, 0)] * 4)
            head.mats.append(lips)
    return head, keys


def face_of(rig, head, keys):
    """Gives a head its shape keys, and one that moves by itself as she talks."""
    head.shape_key_add(name="Basis")
    for name, moves in keys.items():
        key = head.shape_key_add(name=name)
        key.value = 0
        for v, by in moves.items():
            key.data[v].co = head.data.vertices[v].co + by
    said = bpy.data.actions.new("Talk")
    head.data.shape_keys.animation_data_create().action = said
    opened = head.data.shape_keys.key_blocks["mouth_open"]
    for frame, much in ((1, 0), (5, 0.9), (9, 0.2), (14, 1), (19, 0.1), (24, 0.8), (29, 0), (35, 0.7), (40, 0.3), (45, 0)):
        opened.value = much
        opened.keyframe_insert("value", frame=frame)
    opened.value = 0
    track = head.data.shape_keys.animation_data.nla_tracks.new()
    track.name = "Talk"
    track.strips.new("Talk", 1, said)
    track.mute = True
    head.data.shape_keys.animation_data.action = None


def expressions(animator):
    """Poses of her face, each an animation of one frame."""
    for name, inner, up, jaw in (("Angry", 24, -0.006, 0), ("Sad", -22, 0.004, 0), ("Surprised", -4, 0.016, 16), ("Smirk", 0, 0, 0)):
        for bone in animator.rig.pose.bones:
            bone.matrix_basis = Matrix()
        made = bpy.data.actions.new(name)
        animator.rig.animation_data.action = made
        for side, s in (("L", 1), ("R", -1)):
            if name == "Smirk" and side == "R":
                continue
            bone = animator.rig.pose.bones[f"brow.{side}"]
            rest = bone.bone.matrix_local.to_quaternion()
            turn = Quaternion((0, 1, 0), math.radians(-s * (inner if name != "Smirk" else 14)))
            bone.rotation_quaternion = rest.inverted() @ turn @ rest
            bone.location = rest.inverted() @ Vector((0, 0, up if name != "Smirk" else 0.012))
            bone.keyframe_insert("rotation_quaternion", frame=1)
            bone.keyframe_insert("location", frame=1)
        if jaw:
            bone = animator.rig.pose.bones["jaw"]
            rest = bone.bone.matrix_local.to_quaternion()
            bone.rotation_quaternion = rest.inverted() @ Quaternion((1, 0, 0), math.radians(jaw)) @ rest
            bone.keyframe_insert("rotation_quaternion", frame=1)
        track = animator.rig.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 1, made)
        track.mute = True
        animator.rig.animation_data.action = None
    for bone in animator.rig.pose.bones:
        bone.matrix_basis = Matrix()


def person(name, holder=None, hands=False, grips=False, face=False, **export):
    """The person, with the armature standing as holder has it: its bones and its mesh made the other way, as a rig brought from another program is."""
    fresh()
    weave = cloth("weave", (0.55, 0.12, 0.1), (0.42, 0.08, 0.07))
    materials = [material("Skin", (0.62, 0.36, 0.24)), material("Tunic", (1, 1, 1), weave), material("Hose", (0.13, 0.12, 0.17)), material("Boots", (0.09, 0.05, 0.03))]
    body, head = person_shapes()
    if hands:
        with_hands(body, head)
    if face:
        head, keys = face_shape()
    body = body.object("Body", materials)
    head = head.object("Head", [materials[0], material("Hair", (0.16, 0.07, 0.03))] + ([material("White", (0.85, 0.83, 0.78))] if face else []) + [material("Eyes", (0.01, 0.01, 0.02))] + ([material("Lips", (0.4, 0.09, 0.08))] if face else []))
    more = (MORE if hands else []) + (FACE if face else [])

    armature = bpy.data.armatures.new("Mira")
    rig = bpy.data.objects.new("Mira", armature)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for bone, start, end, under in BONES + more:
        made = armature.edit_bones.new(bone)
        made.head, made.tail = start, end
        made.parent = armature.edit_bones[under] if under else None
        made.use_deform = not bone.startswith("ik_")
    bpy.ops.object.mode_set(mode="OBJECT")
    for mesh in (body, head):
        mesh.parent = rig
        mesh.modifiers.new("Armature", "ARMATURE").object = rig

    # Where a weapon goes, blade up its Z, set by the author on the fist.
    grip = bpy.data.objects.new("weapon", None)
    grip.empty_display_size = 0.1
    bpy.context.collection.objects.link(grip)

    if holder:
        armature.transform(holder.inverted())
        rig.matrix_world = holder
        for mesh in (body, head):
            mesh.data.transform(holder.inverted())
    # Its bones are where they've been put only once the pose is worked out again.
    armature.update_tag()
    rig.update_tag()
    bpy.context.view_layer.update()
    grip.parent, grip.parent_type, grip.parent_bone = rig, "BONE", "hand.R"
    bpy.context.view_layer.update()
    grip.matrix_world = Matrix.Translation((-0.565, -0.03, 0.96)) @ Quaternion((1, 0, 0), math.radians(75)).to_matrix().to_4x4()
    animator = Animator(rig, holder, open_hands=grips)
    animator.all()
    if grips:
        animator.grips()
    if face:
        face_of(rig, head, keys)
        expressions(animator)
    bpy.context.view_layer.update()
    save(name, **export)


class Animator:
    def __init__(self, rig, holder, open_hands=False):
        self.rig = rig
        self.right = 14 if open_hands else 62
        self.turned = (holder or Matrix()).to_quaternion()
        self.size = (holder or Matrix()).to_scale().x
        for bone in rig.pose.bones:
            bone.rotation_mode = "QUATERNION"

    def key(self, frame, turns, hips=(0, 0, 0)):
        """turns: a bone's turn from how it rests, in the world's axes as they are for what it's under, as (x, y, z) in degrees."""
        # The right hand is closed on what it holds, but in a model whose grips do that, and the left hangs open.
        turns = {f"{f}{n}.{side}": (0, s * bend, 0) for side, s, bend in (("L", 1, 14), ("R", -1, self.right)) for f, *_ in FINGERS[1:] for n in (1, 2, 3)} | {f"thumb{n}.R": (0, -35 if self.right > 14 else 0, 0) for n in (2, 3)} | turns
        for bone in self.rig.pose.bones:
            if bone.name.startswith("ik_"):
                continue
            x, y, z = (math.radians(a) for a in turns.get(bone.name, (0, 0, 0)))
            q = Quaternion((0, 0, 1), z) @ Quaternion((0, 1, 0), y) @ Quaternion((1, 0, 0), x)
            q = self.turned.inverted() @ q @ self.turned
            rest = bone.bone.matrix_local.to_quaternion()
            bone.rotation_quaternion = rest.inverted() @ q @ rest
            bone.keyframe_insert("rotation_quaternion", frame=frame)
        bone = self.rig.pose.bones["hips"]
        bone.location = bone.bone.matrix_local.to_quaternion().inverted() @ (self.turned.inverted() @ Vector(hips)) / self.size
        bone.keyframe_insert("location", frame=frame)

    def action(self, name, frames):
        for bone in self.rig.pose.bones:
            bone.matrix_basis = Matrix()
        made = bpy.data.actions.new(name)
        self.rig.animation_data_create().action = made
        for frame, turns, hips in frames:
            self.key(frame, turns, hips)
        # Its own strip, as an animator pushes one down to begin the next.
        track = self.rig.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 1, made)
        track.mute = True
        self.rig.animation_data.action = None

    @staticmethod
    def leg(side, forward, up, dropped, foot=0):
        """The hip's and the knee's turns that put an ankle so far forward and up, with the hips so much lower."""
        down = HIP - dropped - ANKLE - up
        reach = min(math.hypot(forward, down), THIGH + SHIN - 0.0005)
        bend = math.pi - math.acos((THIGH ** 2 + SHIN ** 2 - reach ** 2) / (2 * THIGH * SHIN))
        lead = math.acos((THIGH ** 2 + reach ** 2 - SHIN ** 2) / (2 * THIGH * reach))
        # Forward is -Y, which a leg hanging down goes to by turning back about X.
        thigh, shin = -math.degrees(math.atan2(forward, down) + lead), math.degrees(bend)
        return {f"thigh.{side}": (thigh, 0, 0), f"shin.{side}": (shin, 0, 0), f"foot.{side}": (foot - thigh - shin, 0, 0)}

    ARMS = {"upper_arm.L": (0, 38, 0), "upper_arm.R": (0, -38, 0), "forearm.L": (-12, 0, 0), "forearm.R": (-12, 0, 0)}

    def gait(self, seconds, stride, stance, drop, lift, lean, swing, elbow, carried=0):
        """A step of each leg in place, each foot on the ground for a share of it, going back by stride as it is."""
        count = round(seconds * FPS)
        for f in range(count + 1):
            t = f / count
            low = drop + 0.012 * math.cos(4 * math.pi * t)
            turns = {"spine": (lean / 2, 0, 0), "chest": (lean / 2, 0, 6 * math.sin(2 * math.pi * t)), "head": (-lean * 0.8, 0, -4 * math.sin(2 * math.pi * t))}
            for side, phase in (("L", 0), ("R", 0.5)):
                p = (t + phase) % 1
                if p < stance:
                    forward, up, foot = stride * (0.5 - p / stance), 0, 0
                else:
                    u = (p - stance) / (1 - stance)
                    forward, up, foot = stride * (-0.5 + u * u * (3 - 2 * u)), lift * math.sin(math.pi * u), 25 * math.sin(math.pi * u) * (1 - u)
                turns |= self.leg(side, forward, up, low, foot)
                a = swing * math.sin(2 * math.pi * (p + 0.25 - stance / 2 + 0.25))
                s = 1 if side == "L" else -1
                turns |= {f"upper_arm.{side}": (a, s * 36, 0), f"forearm.{side}": (-elbow - 8 * math.sin(2 * math.pi * p), 0, 0)}
            yield f + 1, turns, (0, -carried * t, -low)

    def all(self):
        stand = lambda low=0.012: self.leg("L", 0.02, 0, low) | self.leg("R", -0.02, 0, low)
        self.action("Idle", [(f, self.ARMS | stand(low) | {"chest": (tilt, 0, 0), "head": (-tilt, 0, look)}, (0, 0, -low)) for f, tilt, look, low in ((1, 0, 0, 0.012), (31, 2, 6, 0.018), (61, 0, 0, 0.012), (91, 2, -6, 0.018), (121, 0, 0, 0.012))])
        self.action("Walk", list(self.gait(1.0, 0.72, 0.6, 0.045, 0.09, 4, 22, 14)))
        self.action("Run", list(self.gait(0.6, 0.86, 0.35, 0.09, 0.2, 14, 42, 80)))
        self.action("Talk", [(f, self.ARMS | stand() | {"upper_arm.R": (-20 - 15 * k, -30, 0), "forearm.R": (-60 - 30 * k, 0, 15 * k), "upper_arm.L": (-10, 32, 0), "forearm.L": (-30 - 25 * (1 - k), 0, 0), "head": (6 * k, 0, 5 - 8 * k)}, (0, 0, -0.012))
                             for f, k in ((1, 0), (10, 1), (20, 0.2), (32, 1), (45, 0))])
        ready = {"upper_arm.R": (-160, -15, 0), "forearm.R": (-50, 0, 0), "chest": (-6, 0, -25), "upper_arm.L": (-30, 25, 0), "forearm.L": (-50, 0, 0)}
        struck = {"upper_arm.R": (-55, -25, 25), "forearm.R": (-10, 0, 0), "chest": (18, 0, 30), "upper_arm.L": (25, 30, 0), "forearm.L": (-40, 0, 0)}
        lunge = self.leg("L", 0.22, 0, 0.06) | self.leg("R", -0.2, 0, 0.06)
        self.action("Attack", [(1, self.ARMS | stand(), (0, 0, -0.012)), (12, self.ARMS | lunge | ready, (0, 0, -0.06)), (18, self.ARMS | lunge | struck, (0, -0.06, -0.06)), (24, self.ARMS | lunge | struck, (0, -0.06, -0.06)), (38, self.ARMS | stand(), (0, 0, -0.012))])
        self.action("Hit", [(1, self.ARMS | stand(), (0, 0, -0.012)), (5, self.ARMS | stand(0.04) | {"chest": (-18, 0, 15), "head": (-12, 0, 0)}, (0, 0.06, -0.04)), (18, self.ARMS | stand(), (0, 0, -0.012))])
        knees = self.ARMS | {"thigh.L": (-60, 0, 0), "shin.L": (118, 0, 0), "thigh.R": (-55, 0, 0), "shin.R": (112, 0, 0), "chest": (20, 0, 0), "head": (25, 0, 0)}
        flat = {"hips": (-88, 0, 0), "upper_arm.L": (-15, -20, 0), "upper_arm.R": (-15, 20, 0), "thigh.L": (-8, 8, 0), "thigh.R": (-3, -8, 0), "shin.L": (8, 0, 0), "head": (6, 0, 20)}
        self.action("Die", [(1, self.ARMS | stand(), (0, 0, -0.012)), (10, self.ARMS | stand(0.1) | {"chest": (24, 0, 0)}, (0, 0, -0.1)), (22, knees, (0, 0.1, -0.4)), (36, flat, (0, 0.3, -0.74)), (45, flat, (0, 0.3, -0.755))])
        for bone in self.rig.pose.bones:
            bone.matrix_basis = Matrix()


    def grips(self):
        """How the fingers hold things, each an action of one frame that keys them alone, and each told from the others at a glance: a bow with the first finger straight, a shield with the last."""
        def pose(name, sides, bends, thumb=(0, -35, -35), apart=None):
            made = bpy.data.actions.new(name)
            for bone in self.rig.pose.bones:
                bone.matrix_basis = Matrix()
            self.rig.animation_data_create().action = made
            for side in sides:
                s = 1 if side == "L" else -1
                for f, *_ in FINGERS:
                    for n in (1, 2, 3):
                        bend = s * -thumb[n - 1] if f == "thumb" else s * (apart or {}).get(f, bends)[n - 1]
                        self.turn(f"{f}{n}.{side}", bend)
            track = self.rig.animation_data.nla_tracks.new()
            track.name = name
            track.strips.new(name, 1, made)
            track.mute = True
            self.rig.animation_data.action = None

        pose("Grip Hilt", "LR", (66, 78, 45), (0, -40, -40))
        pose("Grip Haft", "LR", (48, 62, 40), (0, -20, -20))
        pose("Grip Bow.L", "L", (52, 66, 40), (0, -30, -30), {"index": (8, 6, 4)})
        pose("Grip Shield.L", "L", (60, 70, 40), (0, -30, -30), {"little": (8, 6, 4)})

    def turn(self, name, about_y):
        bone = self.rig.pose.bones[name]
        q = self.turned.inverted() @ Quaternion((0, 1, 0), math.radians(about_y)) @ self.turned
        rest = bone.bone.matrix_local.to_quaternion()
        bone.rotation_quaternion = rest.inverted() @ q @ rest
        bone.keyframe_insert("rotation_quaternion", frame=1)


# ---- The creature --------------------------------------------------------------------------------------------------------


def creature(name, apart=False, **export):
    """A beetle of parts, each an object moved by itself, all by one action, or each by its own as Blender has long done it."""
    fresh()
    shell, limb, eye = material("Shell", (0.05, 0.16, 0.12)), material("Limb", (0.04, 0.03, 0.03)), material("Eye", (0.6, 0.35, 0.02))
    parts = {}

    def part(called, shape, materials, at, under=None):
        made = shape.object(called, materials)
        made.vertex_groups.clear()
        made.rotation_mode = "XYZ"
        made.parent = parts.get(under)
        made.location = Vector(at) - (Vector(home[under]) if under else Vector())
        parts[called], home[called] = made, at

    home = {}
    s = Shape()
    s.ball((0, 0.05, 0.02), (0.36, 0.5, 0.26), {}, 0, 12, 6)
    part("Body", s, [shell], (0, 0, 0.42))
    s = Shape()
    s.ball((0, -0.12, 0), (0.2, 0.18, 0.15), {}, 0)
    for x in (1, -1):
        s.ball((x * 0.12, -0.22, 0.06), (0.04, 0.04, 0.04), {}, 1, 6, 4)
    part("head", s, [shell, eye], (0, -0.42, 0.42), "Body")
    for side, x in (("L", 1), ("R", -1)):
        s = Shape()
        s.tube([((0, 0, 0), 0.04, 0.04, {}), ((x * 0.03, -0.14, -0.02), 0.03, 0.03, {}), ((-x * 0.05, -0.24, -0.03), 0.008, 0.008, {})], 0, 6)
        part(f"Jaw.{side}", s, [limb], (x * 0.09, -0.68, 0.36), "head")
        for n, y in enumerate((-0.28, 0.02, 0.32)):
            s = Shape()
            s.tube([((0, 0, 0), 0.045, 0.045, {}), ((x * 0.24, 0, 0.12), 0.04, 0.04, {}), ((x * 0.42, 0, -0.36), 0.018, 0.018, {})], 0, 6)
            part(f"Leg{n + 1}.{side}", s, [limb], (x * 0.26, y, 0.36), "Body")

    def action(called, frames):
        """frames: (frame, {part: ((x, y, z) degrees, (x, y, z) moved)})"""
        together = None if apart else bpy.data.actions.new(called)
        touched = [p for p in parts if any(p in turns for _, turns in frames)]
        for p in touched:
            o = parts[p]
            rest = o.location.copy()
            data = o.animation_data_create()
            data.action = bpy.data.actions.new(f"{p}_{called}") if apart else together
            if not apart:
                data.action_slot = together.slots.new("OBJECT", p)
            for frame, turns in frames:
                turn, moved = turns.get(p, ((0, 0, 0), (0, 0, 0)))
                o.rotation_euler = [math.radians(a) for a in turn]
                o.location = rest + Vector(moved)
                o.keyframe_insert("rotation_euler", frame=frame)
                o.keyframe_insert("location", frame=frame)
            track = data.nla_tracks.new()
            track.name = called
            slot = data.action_slot
            strip = track.strips.new(called, 1, data.action)
            strip.action_slot = slot
            track.mute = True
            data.action = None
            o.rotation_euler, o.location = (0, 0, 0), rest

    legs = [(f"Leg{n}.{side}", x, 0 if (n + (x > 0)) % 2 else 0.5) for n in (1, 2, 3) for side, x in (("L", 1), ("R", -1))]
    still = {p: ((0, 0, 0), (0, 0, 0)) for p in parts}
    action("Idle", [(1, still), (30, still | {"Body": ((0, 0, 0), (0, 0, 0.02)), "Jaw.L": ((0, 0, 8), (0, 0, 0)), "Jaw.R": ((0, 0, -8), (0, 0, 0))}), (60, still)])
    walk = []
    for f in range(21):
        frame = dict(still)
        for p, x, phase in legs:
            t = (f / 20 + phase) % 1
            sweep, up = (22 * (1 - 4 * t), 0) if t < 0.5 else (22 * (4 * t - 3), 18 * math.sin(2 * math.pi * (t - 0.5)))
            frame[p] = ((0, -x * up, -x * sweep), (0, 0, 0))
        walk.append((f + 1, frame))
    action("Walk", walk)
    action("Bite", [(1, still), (8, still | {"head": ((-20, 0, 0), (0, 0.05, 0)), "Jaw.L": ((0, 0, 35), (0, 0, 0)), "Jaw.R": ((0, 0, -35), (0, 0, 0))}), (12, still | {"head": ((12, 0, 0), (0, -0.12, 0)), "Jaw.L": ((0, 0, -12), (0, 0, 0)), "Jaw.R": ((0, 0, 12), (0, 0, 0))}), (24, still)])
    curled = {p: ((0, x * 60, 0), (0, 0, 0)) for p, x, _ in legs}
    action("Death", [(1, still), (10, still | {"Body": ((0, 90, 0), (0, 0, 0.1))}), (18, still | curled | {"Body": ((0, 176, 0), (0, 0, -0.14))}), (30, still | curled | {"Body": ((0, 180, 0), (0, 0, -0.14))})])
    save(name, **export)


def save(name, **export):
    path = os.path.join(OUT, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", **export)
    print("wrote", path, os.path.getsize(path))


MADE = {
    "person": lambda: person("person"),
    # As a rig from another program: a hundredth the size and lying down, with its strips as the animations.
    "person_cm": lambda: person("person_cm", Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Scale(0.01, 4), export_animation_mode="NLA_TRACKS"),
    # With fingers, and near enough as many bones as anyone gives a person in a game.
    "person_hands": lambda: person("person_hands", hands=True),
    # The same with both hands open in every animation, and poses of the fingers for holding things.
    "person_grips": lambda: person("person_grips", hands=True, grips=True),
    # With eyes that turn, lids, brows, a jaw and shape keys, a Talk that moves her mouth, and poses of her face by name.
    "person_face": lambda: person("person_face", face=True),
    "creature": lambda: creature("creature"),
    "creature_apart": lambda: creature("creature_apart", apart=True),
}
for made in ONLY or MADE:
    MADE[made]()
