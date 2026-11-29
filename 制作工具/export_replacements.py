"""Split the six-piece prop sheet and import the textured suit for the Unity prototype."""
import math
import struct
import sys
from pathlib import Path

import bpy
import numpy as np


arguments = sys.argv[sys.argv.index('--') + 1:]
output = Path(arguments[-1]).resolve()
output.mkdir(parents=True, exist_ok=True)


def import_mesh(path, use_custom_normals=True):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path, use_image_search=False, use_custom_normals=use_custom_normals)
    obj, = (obj for obj in bpy.context.scene.objects if obj.type == 'MESH')
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


def texture_set(prefix, resize=False, stem='texture_pbr_20250901', extension='.png'):
    images = {im.name: im for im in bpy.data.images if im.packed_file}
    base = images[stem + extension]
    normal = images[f'{stem}_normal{extension}']
    for image, channel in ((base, 'Color'), (normal, 'Normal')):
        path = output / f'{prefix}_{channel}.png'
        if resize:
            if channel == 'Normal':
                image.colorspace_settings.name = 'Non-Color'
            image.scale(2048, 2048)
            image.filepath_raw = str(path)
            image.file_format = 'PNG'
            image.save()
        else:
            path.write_bytes(image.packed_file.data)

    def gray_image(suffix):
        im = images[f'{stem}_{suffix}{extension}']
        im.colorspace_settings.name = 'Non-Color'
        im.scale(2048, 2048)
        pixels = np.empty(len(im.pixels), dtype=np.float32)
        im.pixels.foreach_get(pixels)
        return pixels.reshape((-1, 4))[:, 0].copy()

    metallic = gray_image('metallic')
    roughness = gray_image('roughness')
    pixels = np.zeros((len(metallic), 4), dtype=np.float32)
    pixels[:, 0:3] = metallic[:, None]
    pixels[:, 3] = 1 - roughness
    packed = bpy.data.images.new('Metallic with smoothness alpha', 2048, 2048, alpha=True, is_data=True)
    packed.pixels.foreach_set(pixels.ravel())
    packed.filepath_raw = str(output / f'{prefix}_Metallic.png')
    packed.file_format = 'PNG'
    packed.save()
    return base


def cyan_emission(base, prefix):
    pixels = np.empty(len(base.pixels), dtype=np.float32)
    base.pixels.foreach_get(pixels)
    rgba = pixels.reshape((-1, 4))
    cyan = np.minimum(rgba[:, 1], rgba[:, 2]) - 1.3 * rgba[:, 0]
    mask = np.clip((cyan - .12) / .45, 0, 1)
    rgba[:, :3] = mask[:, None]
    rgba[:, 3] = 1
    glow = bpy.data.images.new('Cyan indicator mask', 2048, 2048, alpha=False, is_data=True)
    glow.pixels.foreach_set(pixels)
    glow.filepath_raw = str(output / f'{prefix}_Emission.png')
    glow.file_format = 'PNG'
    glow.save()


def arrays(mesh):
    mesh.calc_loop_triangles()
    verts = np.empty((len(mesh.vertices), 3), dtype=np.float32)
    tris = np.empty((len(mesh.loop_triangles), 3), dtype=np.int32)
    loops = np.empty_like(tris)
    uv = np.empty((len(mesh.loops), 2), dtype=np.float32)
    mesh.vertices.foreach_get('co', verts.ravel())
    mesh.loop_triangles.foreach_get('vertices', tris.ravel())
    mesh.loop_triangles.foreach_get('loops', loops.ravel())
    mesh.uv_layers.active.uv.foreach_get('vector', uv.ravel())
    return verts, tris, loops, uv


def decimate(obj, target):
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    obj.data.calc_loop_triangles()
    modifier = obj.modifiers.new('Runtime triangle budget', 'DECIMATE')
    modifier.ratio = min(1, target / len(obj.data.loop_triangles))
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    obj.data.polygons.foreach_set('use_smooth', np.ones(len(obj.data.polygons), dtype=bool))


def export(obj, name, stature=None):
    mesh = obj.data
    verts, triangles, loops, uv = arrays(mesh)
    lo, hi = verts.min(axis=0), verts.max(axis=0)
    if stature is not None:
        pivot = np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]], np.float32)
        verts = (verts - pivot) * (stature / (hi[2] - lo[2]))
    normals = np.empty((len(mesh.loops), 3), dtype=np.float32)
    mesh.corner_normals.foreach_get('vector', normals.ravel())
    corners = triangles.ravel()
    loop_indices = loops.ravel()
    pos = verts[corners][:, [0, 2, 1]]
    nor = normals[loop_indices][:, [0, 2, 1]]
    pos[:, 2] *= -1
    nor[:, 2] *= -1
    rows = np.concatenate((pos, nor, uv[loop_indices]), axis=1).astype('<f4')
    rows, indices = np.unique(np.round(rows, 6), axis=0, return_inverse=True)
    with (output / f'{name}.bytes').open('wb') as file:
        file.write(struct.pack('<ii', len(rows), len(indices)))
        file.write(rows.tobytes())
        file.write(indices.astype('<i4').tobytes())
    print(f'{name}: {len(triangles):,} triangles, runtime dimensions {np.ptp(pos, axis=0).round(4)}', flush=True)


def extract_region(name, budget, verts, tris, loops, uv, selected):
    corners = selected[tris]
    if np.any(corners.any(axis=1) != corners.all(axis=1)):
        raise RuntimeError(f'{name}: crop crosses source geometry.')
    included = corners[:, 0]
    indices, inverse = np.unique(tris[included].ravel(), return_inverse=True)
    if not len(indices):
        raise RuntimeError(f'{name}: no triangles in the selection.')
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts[indices].tolist(), [], inverse.reshape((-1, 3)).tolist())
    layer = mesh.uv_layers.new(name='AssetUV')
    layer.uv.foreach_set('vector', uv[loops[included].ravel()].ravel())
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    decimate(obj, budget)
    export(obj, name)


if arguments[0] == '--reviewed-props':
    assets = [('PowerModule', 16000), ('SampleIsolation', 42000), ('ClonePod', 42000)]
    if len(arguments) != len(assets) + 2:
        raise ValueError('Pass the power module, sample isolation terminal, and clone pod FBXs in that order.')
    for (name, budget), path in zip(assets, arguments[1:-1]):
        obj = import_mesh(path, use_custom_normals=False)
        decimate(obj, budget)
        export(obj, name, stature=1)
        base = texture_set(name, resize=True, stem='texture_pbr_20260108', extension='.jpeg')
        cyan_emission(base, name)
    sys.exit(0)


if arguments[0] in ('--compartment-props', '--utility-props'):
    assets = {
        '--compartment-props': ('CrewBench', 'CargoRack', 'PowerCabinet', 'CaptainPanel', 'EscapeSeat'),
        '--utility-props': ('CrewLocker', 'ModuleCabinet', 'EscapeConsole', 'StunCharger'),
    }[arguments[0]]
    if len(arguments) != len(assets) + 2:
        raise ValueError('Pass one FBX for each asset in this order: ' + ', '.join(assets))
    budget_overrides = {'CrewBench': 55000, 'CargoRack': 70000}
    for name, path in zip(assets, arguments[1:-1]):
        obj = import_mesh(path, use_custom_normals=False)
        decimate(obj, budget_overrides.get(name, 65000))
        export(obj, name, stature=1)
        base = texture_set(name, resize=True, stem='texture_pbr_20260108', extension='.jpeg')
        if name == 'CargoRack':
            cyan_emission(base, name)
    sys.exit(0)


if arguments[0] == '--cargo-rack':
    rack = import_mesh(arguments[1])
    decimate(rack, 32000)
    export(rack, 'CargoRack', stature=1)
    cyan_emission(texture_set('CargoRack', resize=True), 'CargoRack')
    sys.exit(0)


if arguments[0] == '--containment':
    for name, path in zip(('ContainmentPodA', 'ContainmentPodB'), arguments[1:3]):
        pod = import_mesh(path)
        decimate(pod, 32000)
        export(pod, name, stature=1)
        texture_set(name, resize=True)
    sys.exit(0)


if arguments[0] == '--equipment':
    source = import_mesh(arguments[1], use_custom_normals=False)
    texture_set('Equipment', resize=True)
    verts, tris, loops, uv = arrays(source.data)
    left = verts[:, 0] < -.15
    reader = left & (verts[:, 2] > .35)
    gun = left & (verts[:, 2] < .35)

    # The front-view reader has the flat mounting plate. Pivot it on the rear surface.
    lo, hi = verts[reader].min(axis=0), verts[reader].max(axis=0)
    pivot = (lo + hi) / 2
    pivot[1] = hi[1]
    extract_region('CardReader', 8500, (verts - pivot) * (.23 / (hi[2] - lo[2])),
                   tris, loops, uv, reader)

    # The profile model has a clean guard opening and straight grip. Pivot inside the grip.
    lo, hi = verts[gun].min(axis=0), verts[gun].max(axis=0)
    pivot = np.array([-.455, (lo[1] + hi[1]) / 2, .141])
    aligned = (verts - pivot)[:, [1, 0, 2]] * np.array([1, -1, 1])
    extract_region('StunDevice', 12500, aligned * (.255 / (hi[0] - lo[0])),
                   tris, loops, uv, gun)
    sys.exit(0)


if arguments[0] == '--broadcast':
    device = import_mesh(arguments[1], use_custom_normals=False)
    cyan_emission(texture_set('Broadcast', resize=True), 'Broadcast')
    decimate(device, 18000)
    mesh = device.data
    positions = np.empty((len(mesh.vertices), 3), dtype=np.float32)
    mesh.vertices.foreach_get('co', positions.ravel())
    lo, hi = positions.min(axis=0), positions.max(axis=0)
    depth = hi[1] - positions[:, 1]
    plate = positions[depth < .024]
    center = (plate.min(axis=0) + plate.max(axis=0)) * .5
    scale = .84 / (hi[0] - lo[0])
    positions[:, 0] = (center[0] - positions[:, 0]) * scale
    positions[:, 1] = np.interp(depth, [0, .042, .514, hi[1] - lo[1]], [0, .045, .235, .72])
    positions[:, 2] = (positions[:, 2] - center[2]) * scale
    mesh.vertices.foreach_set('co', positions.ravel())
    mesh.update()
    export(device, 'Broadcast')
    sys.exit(0)


if arguments[0] == '--pulse-turret':
    turret = import_mesh(arguments[1], use_custom_normals=False)
    cyan_emission(texture_set('PulseTurret', resize=True), 'PulseTurret')
    decimate(turret, 26000)

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE')
    bpy.ops.object.mode_set(mode='OBJECT')
    head, mount = sorted((obj for obj in bpy.context.scene.objects if obj.type == 'MESH'),
                         key=lambda obj: max(vertex.co.y for vertex in obj.data.vertices))

    mount_points, head_points = (np.array([vertex.co[:] for vertex in obj.data.vertices], np.float32)
                                 for obj in (mount, head))
    lo, hi = mount_points.min(axis=0), mount_points.max(axis=0)
    wall_pivot = (lo + hi) * .5
    wall_pivot[1] = hi[1]
    # The head's narrow top attachment sits below the end of the rigid mounting arm.
    head_pivot = np.array([wall_pivot[0], -.16, .407], np.float32)
    muzzle_face = head_points[head_points[:, 1] <= head_points[:, 1].min() + .008]
    muzzle = (muzzle_face.min(axis=0) + muzzle_face.max(axis=0)) * .5
    muzzle[1] = muzzle_face[:, 1].min()
    scale = .72 / (hi[0] - lo[0])

    for obj, name, points, pivot in ((mount, 'PulseTurretMount', mount_points, wall_pivot),
                                      (head, 'PulseTurretHead', head_points, head_pivot)):
        obj.data.vertices.foreach_set('co', ((points - pivot) * scale).ravel())
        obj.data.update()
        export(obj, name)

    def unity_offset(delta):
        return delta[0] * scale, delta[2] * scale, -delta[1] * scale

    anchors = (*unity_offset(head_pivot - wall_pivot), *unity_offset(muzzle - head_pivot))
    (output / 'PulseTurretAnchors.bytes').write_bytes(struct.pack('<I6f', 0x54534c50, *anchors))
    print('Pulse turret anchors (head, muzzle):', np.round(anchors, 4), flush=True)
    sys.exit(0)


if arguments[0] == '--monster':
    hunter = import_mesh(arguments[1])
    hunter.rotation_euler.z += math.pi / 2
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    texture_set('Hunter')
    decimate(hunter, 38000)
    export(hunter, 'Hunter', .93)
    sys.exit(0)

prop_source, suit_source, _ = arguments
props = import_mesh(prop_source)
texture_set('Deck')
verts, tris, loops, uv = arrays(props.data)
columns = np.digitize(verts[:, 0], [-.135, .175])
regions = columns + 3 * (verts[:, 2] < .301)
triangle_regions = regions[tris[:, 0]]
if np.any(regions[tris] != triangle_regions[:, None]):
    raise RuntimeError('Prop cut crossed source geometry; inspect atlas spacing.')

prop_regions = {
    0: ('BridgeDesk', 18000),
    1: ('Seat', 12000),
    3: ('AccessTerminal', 14000),
    4: ('PowerTerminal', 14000),
    5: ('Camera', 9000),
}
for region, (name, budget) in prop_regions.items():
    filtered = triangle_regions == region
    indices, inv = np.unique(tris[filtered].ravel(), return_inverse=True)
    if not len(indices):
        raise RuntimeError(f'Props are missing region {region}.')
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts[indices].tolist(), [], inv.reshape((-1, 3)).tolist())
    layer = mesh.uv_layers.new(name='AssetUV')
    layer.uv.foreach_set('vector', uv[loops[filtered].ravel()].ravel())
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    decimate(obj, budget)
    export(obj, name, 1)
    bpy.data.objects.remove(obj, do_unlink=True)

suit = import_mesh(suit_source)
texture_set('Suit')
decimate(suit, 46000)
export(suit, 'CrewSuit', 1.82)
