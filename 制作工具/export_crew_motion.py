"""Sample two already licensed Mixamo loops without importing their source characters into the game."""
import math
import struct
import sys
from pathlib import Path

import bpy


JOINTS = (
    ('Hips', 'Neck'),
    *[(side + a, side + b) for a, b in (('UpLeg', 'Leg'), ('Leg', 'Foot'),
         ('Arm', 'ForeArm'), ('ForeArm', 'Hand'), ('Foot', 'ToeBase')) for side in ('Right', 'Left')],
    ('Neck', 'Head'),
)


def take(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path, use_anim=True, use_image_search=False)
    armature, = (ob for ob in bpy.context.scene.objects if ob.type == 'ARMATURE')
    action = armature.animation_data.action
    if not action or 'mixamo.com' not in action.name:
        raise ValueError(f'{path} has no Mixamo action')
    scene = bpy.context.scene
    start, end = action.frame_range
    duration = (end - start) / (scene.render.fps / scene.render.fps_base)
    count = math.ceil(duration * 60)
    frames = []
    sample_side = []

    def head(name):
        return armature.matrix_world @ armature.pose.bones['mixamorig:' + name].head

    for i in range(count):
        frame = start + (end - start) * i / count
        scene.frame_set(math.floor(frame), subframe=frame % 1)
        positions = {name: head(name) for name in {name for pair in JOINTS for name in pair}}
        hips = positions['Hips']
        sample_side.append(hips.x)
        feet = [min(positions[side + 'Foot'].z - .116, positions[side + 'ToeBase'].z - .02)
                for side in ('Right', 'Left')]
        directions = [(positions[b] - positions[a]).normalized() for a, b in JOINTS]
        frames.append((min(feet), directions))

    ground = sorted(frame[0] for frame in frames)[max(1, count // 10)]
    lateral_origin = sum(sample_side) / count
    data = [struct.pack('<if', count, duration)]
    for lateral, (bottom, pose) in zip(sample_side, frames):
        lift = min(.16, max(0, (bottom - ground - .02) * .85))
        data.append(struct.pack('<ff', lateral - lateral_origin, lift))
        for direction in pose:
            data.append(struct.pack('<3f', direction.x, direction.z, -direction.y))
    print(f'{Path(path).name}: {count} poses, {duration:.3f}s, {action.name}', flush=True)
    return b''.join(data)


walk, run, output = sys.argv[sys.argv.index('--') + 1:]
Path(output).write_bytes(struct.pack('<4sii', b'MOTN', 1, len(JOINTS)) + take(walk) + take(run))
