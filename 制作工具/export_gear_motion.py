"""Sample the CC0 Quaternius UAL1 Pistol_Shoot and Interact upper-body motions."""
import math
import struct
import sys
from pathlib import Path

import bpy


source, output = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=source)
rig = next(obj for obj in bpy.context.scene.objects if obj.type == 'ARMATURE')
scene = bpy.context.scene
animation = rig.animation_data
animation.use_nla = False

with Path(output).open('wb') as file:
    file.write(struct.pack('<4s', b'GEAR'))
    for name in ('Pistol_Shoot', 'Interact'):
        action = bpy.data.actions[name]
        animation.action = action
        animation.action_slot = action.slots[0]
        start, end = action.frame_range
        count = math.ceil((end - start) / scene.render.fps * 60) + 1
        file.write(struct.pack('<i', count))
        for i in range(count):
            time = start + (end - start) * i / (count - 1)
            scene.frame_set(math.floor(time), subframe=time % 1)
            for side in ('l', 'r'):
                shoulder, elbow, wrist = [rig.pose.bones[f'{name}_{side}'].head
                                         for name in ('upperarm', 'lowerarm', 'hand')]
                for direction in ((elbow - shoulder).normalized(), (wrist - elbow).normalized()):
                    file.write(struct.pack('<3f', -direction.x, direction.z, -direction.y))
        print(f'{name}: {count} poses', flush=True)
