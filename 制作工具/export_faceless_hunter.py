"""Export the faceless hunter mesh, walk, wide claw rake and stagger."""
import math
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector


STATURE = 2.47
TRIANGLE_BUDGET = 46000
SAMPLE_COUNT = 48
ATTACK_DURATION = .86
ATTACK_RELEASE = .24
ATTACK_CONTACT = .38
AXES = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
INVERSE_AXES = AXES.inverted()
SIDES = ('L', 'R')

scene = bpy.context.scene
rig, = (obj for obj in scene.objects if obj.type == 'ARMATURE')
body, = (obj for obj in rig.children if obj.type == 'MESH')
pose = rig.pose.bones
bones = [bone for bone in rig.data.bones if bone.use_deform]
bone_ids = {bone.name: i for i, bone in enumerate(bones)}
height = max(vertex.co.z for vertex in body.data.vertices)
scale = STATURE / height
output = Path(sys.argv[sys.argv.index('--') + 1])
output.mkdir(parents=True, exist_ok=True)


def write_mesh():
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    modifier = body.modifiers.new('Runtime triangles', 'DECIMATE')
    modifier.ratio = TRIANGLE_BUDGET / len(body.data.polygons)
    bpy.ops.object.modifier_move_up(modifier=modifier.name)
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    mesh = body.data
    mesh.calc_loop_triangles()
    mesh.polygons.foreach_set('use_smooth', np.ones(len(mesh.polygons), dtype=np.bool_))
    verts = np.empty((len(mesh.vertices), 3), dtype=np.float32)
    normals = np.empty_like(verts)
    tris = np.empty((len(mesh.loop_triangles), 3), dtype=np.int32)
    loops = np.empty_like(tris)
    uv = np.empty((len(mesh.loops), 2), dtype=np.float32)
    mesh.vertices.foreach_get('co', verts.ravel())
    mesh.vertex_normals.foreach_get('vector', normals.ravel())
    mesh.loop_triangles.foreach_get('vertices', tris.ravel())
    mesh.loop_triangles.foreach_get('loops', loops.ravel())
    mesh.uv_layers.active.uv.foreach_get('vector', uv.ravel())

    source_vertex = tris.ravel()
    corner_uv = uv[loops.ravel()]
    split_keys = np.column_stack((source_vertex, np.round(corner_uv, decimals=6)))
    _, first, indices = np.unique(split_keys, axis=0, return_index=True, return_inverse=True)
    used = source_vertex[first]
    pos = verts[used][:, [0, 2, 1]] * scale
    nor = normals[used][:, [0, 2, 1]]
    pos[:, 2] *= -1
    nor[:, 2] *= -1
    rows = np.concatenate((pos, nor, corner_uv[first]), axis=1).astype('<f4')
    indices = indices.astype('<i4')
    with (output / 'FacelessHunter.bytes').open('wb') as file:
        file.write(struct.pack('<ii', len(rows), len(indices)))
        file.write(rows.tobytes())
        file.write(indices.tobytes())

    group_ids = {index: bone_ids[group.name] for index, group in enumerate(body.vertex_groups)}
    vertex_weights = np.zeros((len(verts), 8), dtype=np.uint8)
    for vertex in mesh.vertices:
        weights = sorted(((group_ids[group.group], group.weight) for group in vertex.groups if group.weight > 0),
                         key=lambda pair: -pair[1])[:4]
        if not weights:
            raise ValueError(f'Unbound vertex {vertex.index} after decimation')
        total = sum(weight for _, weight in weights)
        quantized = [round(weight / total * 255) for _, weight in weights]
        quantized[0] += 255 - sum(quantized)
        for slot, ((index, _), weight) in enumerate(zip(weights, quantized)):
            vertex_weights[vertex.index, slot] = index
            vertex_weights[vertex.index, slot + 4] = weight
    print(f'Faceless hunter: {len(tris):,} triangles, {len(rows):,} runtime vertices, {STATURE} m.', flush=True)
    return vertex_weights[used]


def write_textures():
    images = {im.name: im for im in bpy.data.images if im.packed_file}
    prefix = 'texture_pbr_20250901'
    def load(suffix, data=False):
        image = images[prefix + suffix + '.png']
        if data:
            image.colorspace_settings.name = 'Non-Color'
        image.scale(2048, 2048)
        return image
    def save(image, channel):
        image.filepath_raw = str(output / ('FacelessHunter_' + channel + '.png'))
        image.file_format = 'PNG'
        image.save()
    save(load(''), 'Color')
    save(load('_normal', data=True), 'Normal')
    def grayscale(suffix):
        image = load(suffix, data=True)
        a = np.empty(len(image.pixels), dtype=np.float32)
        image.pixels.foreach_get(a)
        return a[::4].copy()
    metal = grayscale('_metallic')
    packed = np.empty((len(metal), 4), dtype=np.float32)
    packed[:, :3] = metal[:, None]
    packed[:, 3] = 1 - grayscale('_roughness')
    image = bpy.data.images.new('Metal RGB and smoothness A', 2048, 2048, alpha=True, is_data=True)
    image.pixels.foreach_set(packed.ravel())
    save(image, 'Metallic')


def local_matrix(bone, rest=False):
    transform = lambda b: b.matrix_local if rest else pose[b.name].matrix
    parent = bone.parent
    matrix = transform(bone)
    if parent is not None and parent.name in bone_ids:
        matrix = transform(parent).inverted() @ matrix
    return AXES @ matrix @ INVERSE_AXES


def sample_pose():
    bpy.context.view_layer.update()
    return b''.join(write_transform(local_matrix(bone)) for bone in bones)


def write_transform(matrix):
    p, q, _ = matrix.decompose()
    return struct.pack('<7f', *(p * scale), q.x, q.y, q.z, q.w)


def move(name, delta):
    b = pose[name]
    b.location = b.bone.matrix_local.to_3x3().inverted() @ (Vector(delta) * height)


def tilt(name, x=0, y=0, z=0):
    b = pose[name]
    rest = b.bone.matrix_local.to_quaternion()
    twist = (Quaternion((0, 0, 1), math.radians(z)) @ Quaternion((0, 1, 0), math.radians(y))
             @ Quaternion((1, 0, 0), math.radians(x)))
    b.rotation_mode = 'QUATERNION'
    b.rotation_quaternion = rest.inverted() @ twist @ rest


def point_arm(name, direction, strength):
    bpy.context.view_layer.update()
    b = pose[name]
    world = b.matrix.copy()
    start = world.to_quaternion() @ Vector((0, 1, 0))
    end = start.lerp(Vector(direction).normalized(), strength).normalized()
    turned = start.rotation_difference(end).to_matrix().to_4x4() @ world
    turned.translation = world.translation
    b.matrix = turned


def smooth(start, end, value):
    v = max(0, min(1, (value - start) / (end - start)))
    return v * v * (3 - 2 * v)


def walking_clip(stride_scale, lift_scale):
    for i in range(SAMPLE_COUNT):
        scene.frame_set(i + 1)
        hips = pose['Hips']
        for side in SIDES:
            foot = pose['FootTarget.' + side]
            basis = foot.bone.matrix_local.to_3x3()
            displacement = basis @ foot.location
            displacement.y *= stride_scale
            displacement.z *= lift_scale
            foot.location = basis.inverted() @ displacement
        bpy.context.view_layer.update()
        # Lower the hips only where the longer gameplay stride needs more leg reach.
        drop = 0
        for side in SIDES:
            hip = pose['Thigh.' + side].head
            ankle = pose['FootTarget.' + side].head
            reach = (pose['Thigh.' + side].length + pose['Shin.' + side].length) * .992
            delta = hip - ankle
            limit = math.sqrt(max(0, reach * reach - delta.x * delta.x - delta.y * delta.y))
            drop = max(drop, delta.z - limit)
        hips.location += hips.bone.matrix_local.to_3x3().inverted() @ Vector((0, 0, -drop))
        yield sample_pose()


# Source time, body offset, body pitch/yaw, right wrist, right palm direction, finger hook.
CLAW_KEYS = (
    (.00, (0, 0, 0, 0, 0, -.111, 0, .357, -.02, 0, -1, 0)),
    (.12, (0, 0, 0, 0, 0, -.111, 0, .357, -.02, 0, -1, 0)),
    (.33, (-.014, .013, -.019, 3, -14, -.290, .128, .522, -.68, .10, -.40, .30)),
    (.59, (-.035, .025, -.038, -4, -34, -.468, .239, .895, -.75, .39, .38, .68)),
    (.67, (-.035, .021, -.040, -3, -36, -.483, .218, .938, -.75, .26, .39, .77)),
    (.75, (-.017, -.024, -.055, 11, -18, -.444, -.139, .898, -.42, -.60, .32, .95)),
    (.83, (.013, -.058, -.078, 20, 17, -.127, -.494, .747, .35, -.85, -.36, .98)),
    (.92, (.043, -.072, -.099, 29, 41, .249, -.465, .518, .55, -.32, -.73, 1)),
    (1.05, (.042, -.063, -.095, 28, 48, .364, -.293, .392, .58, -.19, -.82, .88)),
    (1.21, (.033, -.047, -.078, 20, 39, .291, -.261, .372, .35, -.15, -.86, .67)),
    (1.48, (.014, -.021, -.039, 10, 20, .069, -.219, .324, -.11, -.09, -1, .29)),
    (1.79, (.002, -.002, -.012, 3, 4, -.118, -.058, .344, -.04, -.04, -1, .09)),
    (2.10, (0, 0, 0, 0, 0, -.111, 0, .357, -.02, 0, -1, 0)),
)


def claw_values(time):
    for i, (end, following) in enumerate(CLAW_KEYS[1:]):
        if time <= end:
            start, current = CLAW_KEYS[i]
            fraction = (time - start) / (end - start)
            if not 4 <= i <= 7:
                fraction = smooth(start, end, time)
            return [(1 - fraction) * a + fraction * b for a, b in zip(current, following)]
    return CLAW_KEYS[-1][1]


def reach_arm(side, goal, bend_direction, blend):
    upper, forearm = pose['UpperArm.' + side], pose['Forearm.' + side]
    shoulder = upper.head.copy()
    delta = goal - shoulder
    axis = delta.normalized()
    a, b = upper.length, forearm.length
    reach = min(a + b - .003 * height, max(abs(a - b) + .003 * height, delta.length))
    along = (a*a + reach*reach - b*b) / (2 * reach)
    bend = Vector(bend_direction)
    bend = (bend - axis * axis.dot(bend)).normalized()
    elbow = shoulder + axis * along + bend * math.sqrt(max(0, a*a - along*along))
    wrist = shoulder + axis * reach
    point_arm('UpperArm.' + side, elbow - shoulder, blend)
    bpy.context.view_layer.update()
    point_arm('Forearm.' + side, wrist - forearm.head, blend)


def claw_pose(time):
    x, y, z, pitch, yaw, rx, ry, rz, hx, hy, hz, hook = claw_values(time)
    # Bake the reference against its original pelvis trajectory. The runtime layer starts at Spine.
    move('Hips', (x, y, z))
    tilt('Hips', x=pitch*.20, z=yaw*.24)
    tilt('Spine', x=pitch*.66, y=-yaw*.08, z=yaw*.32)
    tilt('Chest', x=pitch*.41, y=-yaw*.09, z=yaw*.44)
    tilt('Neck', x=-pitch*.34, y=yaw*.10, z=-yaw*.46)
    tilt('Head', x=-pitch*.20, z=-yaw*.15)
    bpy.context.view_layer.update()
    active = min(1, max(0, (time - .12) / .24)) * min(1, max(0, (2.10 - time) / .30))
    if active <= 0:
        return
    reach_arm('L', Vector((.153 + x, .115 + y*.22, .367 + z)) * height, (.40, .36, -.12), active*.78)
    reach_arm('R', Vector((rx, ry, rz)) * height, (-.45, .56, -.55), active)
    palm = Vector((hx, hy, hz)).normalized()
    point_arm('Hand.R', palm, active)
    curl = Vector((0, -.17, -1))
    curl = (curl - palm * curl.dot(palm)).normalized()
    point_arm('Fingers.R', palm + curl * (.95 * hook), active)


def reaction_clip(collapse):
    for i in range(SAMPLE_COUNT + 1):
        phase = i / SAMPLE_COUNT
        for bone in pose:
            bone.matrix_basis = Matrix.Identity(4)
        if collapse:
            move('Hips', (0, .09 * phase, -.25 * phase))
            tilt('Spine', x=21 * phase)
            tilt('Chest', x=18 * phase, y=-9 * phase)
            tilt('Neck', x=-27 * phase)
            for side in SIDES:
                sign = 1 if side == 'L' else -1
                point_arm('UpperArm.' + side, (sign * .48, -.20, -.85), phase)
                point_arm('Forearm.' + side, (sign * .2, -.63, -.75), phase)
        else:
            age = phase * ATTACK_DURATION
            time = np.interp(age, [0, ATTACK_RELEASE, ATTACK_CONTACT, .52, ATTACK_DURATION],
                             [0, .67, .85, 1.05, 2.10])
            claw_pose(time)
        yield sample_pose()



weights = write_mesh()
write_textures()
with (output / 'FacelessHunterRig.bytes').open('wb') as file:
    file.write(struct.pack('<4siii', b'FHNT', 1, len(bones), len(weights)))
    for bone in bones:
        name = bone.name.encode('ascii')
        file.write(struct.pack('<iB', bone_ids.get(bone.parent.name, -1) if bone.parent else -1, len(name)))
        file.write(name)
        file.write(write_transform(local_matrix(bone, rest=True)))
    file.write(weights.tobytes())
    for stride, height_scale in ((3.60, 1.08), (4.45, 1.40)):
        file.write(struct.pack('<if', SAMPLE_COUNT, .17 * stride * STATURE / .63))
        for sample in walking_clip(stride, height_scale):
            file.write(sample)
    rig.animation_data.action = None
    for collapse in (False, True):
        file.write(struct.pack('<if', SAMPLE_COUNT + 1, 0))
        for sample in reaction_clip(collapse):
            file.write(sample)
print('Baked longer patrol and chase strides, the wide claw rake, and stagger.', flush=True)


