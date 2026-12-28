"""Builds the camera's move that the tests read (camera.glb and camera_apart.glb, with camera.json for what Blender had it be), of nothing of the game's:

blender --background --factory-startup --python make_camera.py
"""
import json
import math
import os

import bpy
from mathutils import Matrix, Quaternion, Vector

OUT = os.path.dirname(os.path.abspath(__file__))
FPS, FRAMES = 24, 25
# Blender's axes to glTF's.
AXES = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps, scene.frame_start, scene.frame_end = FPS, 1, FRAMES


def put(o, under=None):
    scene.collection.objects.link(o)
    o.parent = under
    return o


# As a shot is written out: an empty by its name, which has been moved and turned out of the way, with one in it that says which way is up.
shot = put(bpy.data.objects.new("mymod:shot/walk", None))
shot.location, shot.rotation_euler = (5, -3, 1), (0, 0, 0.7)
put(bpy.data.objects.new("up", None), shot).location = (0, 0, 1)
rig = put(bpy.data.objects.new("crane", None), shot)
lens = bpy.data.cameras.new("lens")
camera = put(bpy.data.objects.new("film camera", lens), rig)
scene.camera = camera

for frame, turn, place in ((1, 0, (4, -4, 0)), (13, 0.9, (5, -4, 0.5)), (25, 1.4, (6, -3, 2))):
    rig.location, rig.rotation_euler = place, (0, 0, turn)
    rig.keyframe_insert("location", frame=frame)
    rig.keyframe_insert("rotation_euler", frame=frame)
camera.location, camera.rotation_mode = (0, -3, 1.5), "QUATERNION"
for frame, tip, lean in ((1, 80, 0), (15, 70, 25), (25, 88, -12)):
    camera.rotation_quaternion = Quaternion((1, 0, 0), math.radians(tip)) @ Quaternion((0, 0, 1), math.radians(lean))
    camera.keyframe_insert("rotation_quaternion", frame=frame)
for frame, length in ((1, 28), (25, 85)):
    lens.lens = length
    lens.keyframe_insert("lens", frame=frame)

was = []
for tick in range(math.floor(60 / FPS), math.ceil(60 * FRAMES / FPS) + 1):
    frame = max(1, min(FRAMES, tick * FPS / 60))
    scene.frame_set(int(frame), subframe=frame - int(frame))
    m = AXES @ shot.matrix_world.inverted() @ camera.matrix_world
    turn = m.to_3x3()
    # The lens is by the longer side of the picture.
    seen = 2 * math.atan(math.tan(lens.angle / 2) * scene.render.resolution_y / scene.render.resolution_x)
    was.append([round(v, 6) for v in (*m.translation, *(turn @ Vector((0, 0, -1))), *(turn @ Vector((0, 1, 0))), math.degrees(seen))])
with open(os.path.join(OUT, "camera.json"), "w", encoding="utf-8", newline="\n") as file:
    file.write("[\n" + ",\n".join(json.dumps(row) for row in was) + "\n]\n")

for name, mode in (("camera", "ACTIVE_ACTIONS"), ("camera_apart", "ACTIONS")):
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + ".glb"), export_cameras=True, export_pointer_animation=True, export_animation_mode=mode)
