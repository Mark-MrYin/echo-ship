"""Export the adjusted room kit and rebuilt bulkheads into Assets/Art."""
import shutil
import struct
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_bulkhead import FINISHES, WALL_PARTS, make_bulkhead_part


PARTS = (
    'BulkheadPanel', 'BulkheadInsideCorner', 'MaintenanceHatchBezel', 'MaintenanceHatchFace',
    'SlidingDoorFrame', 'SlidingDoorLeaf_L', 'SlidingDoorLeaf_R',
    'DoorStatusLight_Front', 'DoorStatusLight_Back', 'CeilingLightHousing', 'CeilingLightDiffuser',
)
TEXTURE_SETS = ('Bulkhead', 'InsideCorner', 'HatchInsert', 'DoorFrame', 'CeilingLight')
UNITY = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], dtype=np.float32)


def write_string(stream, value):
    raw = value.encode('utf8')
    stream.write(struct.pack('<i', len(raw)))
    stream.write(raw)


def pack_mesh(positions, normals, uvs, triangles):
    corners = triangles.ravel()
    data = np.column_stack((positions[corners], normals[corners], uvs[corners]))
    vertices, indices = np.unique(np.round(data, 6), axis=0, return_inverse=True)
    return (struct.pack('<ii', len(vertices), len(indices)) + vertices.astype('<f4').tobytes()
            + indices.astype('<i4').tobytes())


def write_part(stream, obj):
    if obj.name in WALL_PARTS:
        write_bulkhead_part(stream, obj.name)
        return
    mesh = obj.data
    mesh.calc_loop_triangles()
    transform = obj.matrix_local.copy()
    normal_matrix = transform.to_3x3().inverted().transposed()
    positions = np.array([transform @ mesh.vertices[loop.vertex_index].co for loop in mesh.loops]) @ UNITY.T
    normals = np.array([(normal_matrix @ cn.vector).normalized() for cn in mesh.corner_normals]) @ UNITY.T
    uv = (np.array([tuple(loop.vector) for loop in mesh.uv_layers.active.uv]) if mesh.uv_layers.active
          else np.zeros((len(mesh.loops), 2)))
    surfaces = {}
    for tri in mesh.loop_triangles:
        surfaces.setdefault(tri.material_index, []).append(tuple(tri.loops))
    write_string(stream, obj.name)
    stream.write(struct.pack('<i', len(surfaces)))
    for index, triangles in sorted(surfaces.items()):
        material = mesh.materials[index]
        bsdf = material.node_tree.nodes.get('Principled BSDF')
        write_string(stream, material.name.removeprefix('Echo_').split('.')[0])
        stream.write(struct.pack('<7f', *bsdf.inputs['Base Color'].default_value,
                                 bsdf.inputs['Metallic'].default_value, bsdf.inputs['Roughness'].default_value,
                                 bsdf.inputs['Emission Strength'].default_value))
        payload = pack_mesh(positions, normals, uv, np.array(triangles))
        stream.write(struct.pack('<i', len(payload)))
        stream.write(payload)


def write_bulkhead_part(stream, name):
    surfaces = make_bulkhead_part(name)
    write_string(stream, name)
    stream.write(struct.pack('<i', len(surfaces)))
    for finish, corners in surfaces.items():
        color, metallic, roughness, emission = FINISHES[finish]
        write_string(stream, finish)
        stream.write(struct.pack('<7f', *color, 1, metallic, roughness, emission))
        positions, normals, uvs = map(np.array, zip(*corners))
        triangles = np.arange(len(corners)).reshape(-1, 3)
        payload = pack_mesh(positions, normals, uvs, triangles)
        stream.write(struct.pack('<i', len(payload)))
        stream.write(payload)


def copy_textures(source, output):
    for name in TEXTURE_SETS:
        folder = source / name
        for channel in ('Color', 'Normal'):
            shutil.copyfile(folder / f'{name}_{channel}.png', output / f'Kit{name}_{channel}.png')
        data = []
        for channel in ('Metallic', 'Roughness'):
            image = bpy.data.images.load(str(folder / f'{name}_{channel}.png'), check_existing=False)
            image.colorspace_settings.name = 'Non-Color'
            values = np.empty(len(image.pixels), dtype=np.float32)
            image.pixels.foreach_get(values)
            size = tuple(image.size)
            data.append(values.reshape(-1, 4)[:, 0].copy())
            bpy.data.images.remove(image)
        packed = np.empty((len(data[0]), 4), dtype=np.float32)
        packed[:, :3] = data[0][:, None]
        packed[:, 3] = 1 - data[1]
        image = bpy.data.images.new(f'Kit{name} metallic / smoothness', *size, alpha=True, is_data=True)
        image.pixels.foreach_set(packed.ravel())
        image.filepath_raw = str(output / f'Kit{name}_Metallic.png')
        image.file_format = 'PNG'
        image.save()
        bpy.data.images.remove(image)


source, output = (Path(p).resolve() for p in sys.argv[sys.argv.index('--') + 1:])
with (output / 'EchoCommonKit.bytes').open('wb') as stream:
    stream.write(struct.pack('<Ii', 0x54494B45, len(PARTS)))
    for name in PARTS:
        write_part(stream, bpy.data.objects[name])
copy_textures(source, output)
print(f'Exported {len(PARTS)} kit parts and {len(TEXTURE_SETS)} material sets to {output}')
