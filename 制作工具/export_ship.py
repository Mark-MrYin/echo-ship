"""Export the evaluated geometry of the original Blender blockout for Unity."""
import struct
import sys
from collections import defaultdict
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
from layout_bulkheads import layout_bulkheads


TARGET = Path(sys.argv[sys.argv.index('--') + 1])
STATIC_SECTOR_SIZE = 7
CREW_POD_SOURCE = (5.7, 20.0)
ACTIVE_CLONE_POD = (40.1, 32.3)
SPARE_CLONE_POD = (44.8, 32.3)
POD_TRIM = ('Pod side brace', 'Pod status lamp')
SOLIDS = ('Bulkhead panel', 'Cargo access terminal base',
          'Containment control base', 'Console housing', 'Crew bench',
          'Medical clone pod plinth', 'Escape seat',
          'Security locker', 'Crew storage locker', 'Power console base',
          'Containment chamber plinth', 'Captain authorization base',
          'Isolation terminal base', 'Escape launch console',
          'Power cabinet panel', 'Medical worktop', 'Logistics charging bench')
REPLACED_VISUALS = (
    'Cargo access terminal', 'Containment control', 'Power console',
    'Captain authorization', 'Isolation terminal', 'Console housing', 'Console surface',
    'Recessed monitor bezel', 'Active monitor glass', 'Screen graphic', 'Console key',
    'Operator chair pedestal', 'Operator seat', 'Escape seat', 'Escape headrest',
    'Escape harness', 'Harness clasp', 'Escape launch console', 'Launch lever cover',
    'Cargo rack pallet', 'Cargo container', 'Container strap', 'Recessed cargo latch', 'Crate corner reinforcements',
    'Crew bench', 'Woven bench cushion', 'Woven bench back', 'Power cabinet panel',
    'Ceramic power relay', 'Conduit drop', 'Crew storage locker', 'Power component',
    'Security locker', 'Locker inset door', 'Locker grip', 'Locker vent',
    'Logistics charging bench', 'Charger top plate', 'Charger cradle', 'Charger socket',
    'Charging contact', 'Charger display frame', 'Charger status bar',
)
RETIRED_NET_PARTS = (
    'Net zone floor corner', 'Ceiling guide post', 'Ceiling guide rail',
    'Retracted net cassette', 'Warning indicator', 'Safe waiting marker',
)
BULKHEAD_VISUALS = {'Bulkhead panel', 'Kick plate', 'Hull top cap', 'Cable raceway', 'Panel joint'}
DOOR_VISUAL_SUFFIXES = (' Jamb', ' Header', ' Threshold', ' Status strip')
WALL_LAMP_VISUALS = {'Wall luminaire housing', 'Wall lamp diffuser'}


def point(v):
    return v.x, v.z, v.y


def prefix(obj):
    return obj.name.split('.')[0]


def write_string(file, value):
    encoded = value.encode('utf-8')
    file.write(struct.pack('<i', len(encoded)))
    file.write(encoded)


def is_at_pod(x, z, center):
    return abs(x - center[0]) < 1.02 and abs(z - center[1]) < .64


scene = bpy.context.scene
meshes = sorted((o for o in scene.objects if o.type == 'MESH'), key=lambda o: o.name)
deps = bpy.context.evaluated_depsgraph_get()
groups = defaultdict(list)
rects = []
doorways = []
wall_lamps = []

for original in meshes:
    obj = original.evaluated_get(deps)
    name = prefix(original)
    if name in RETIRED_NET_PARTS:
        continue
    if name.startswith(('Containment chamber', 'Pod side brace', 'Pod status lamp', 'Fractured glass vein')) and any(
        collection.name.startswith('G |') for collection in original.users_collection
    ):
        continue
    world = obj.matrix_world.copy()
    if name == 'Crew storage locker':
        # Clear the bench backrests while preserving the approach to the bridge gate.
        world.translation.y += .18
    sx, sz = world.translation.x, -world.translation.y
    width, depth = obj.dimensions.x, obj.dimensions.y
    if name.startswith(('Logistics clone pod', *POD_TRIM)) and any(
        is_at_pod(sx, sz, center) for center in (ACTIVE_CLONE_POD, SPARE_CLONE_POD)
    ):
        continue
    if name.startswith('Crew clone pod') or (name in POD_TRIM and is_at_pod(sx, sz, CREW_POD_SOURCE)):
        continue
    if name == 'Crew bench':
        # Both benches run along side walls, outside the bridge and cargo approaches.
        sx, sz = (3.48, 16.10) if sx < 8 else (12.52, 21.55)
        width, depth = depth, width
    if name == 'Security locker':
        # Group both cabinets against the south bulkhead of C, clear of the rack approaches.
        sx, sz = (22.45 if sx < 43 else 24.20), 24.83 - depth / 2
    if name == 'Logistics charging bench':
        width = 1.12
    foot = (name.endswith(' Floor') or name.startswith('Corridor ') and len(name) == 11)
    group = f'Static:{int(sx // STATIC_SECTOR_SIZE)},{int(sz // STATIC_SECTOR_SIZE)}'
    if foot or name in SOLIDS or name.endswith(' Jamb'):
        rects.append((name, 1 if foot else 0, sx, sz, width, depth))
    if name.endswith(' Header'):
        doorways.append((name.removesuffix(' Header'), sx, sz, width > depth))
    if name == 'Wall luminaire housing':
        wall_lamps.append((sx, sz, width > depth))
    if (name in BULKHEAD_VISUALS or name in WALL_LAMP_VISUALS or name.endswith(DOOR_VISUAL_SUFFIXES)
            or ' Leaf ' in name or name in ('Door impact bar', 'Door upper inset')
            or name.startswith(REPLACED_VISUALS)):
        continue

    mesh = obj.to_mesh()
    mesh.calc_loop_triangles()
    normal_matrix = world.to_3x3().inverted().transposed()
    for triangle in mesh.loop_triangles:
        material = mesh.materials[triangle.material_index]
        target = groups[group, material.name]
        for vertex_id, loop_id in zip(reversed(triangle.vertices), reversed(triangle.loops)):
            pos = point(world @ mesh.vertices[vertex_id].co)
            normal = point((normal_matrix @ mesh.corner_normals[loop_id].vector).normalized())
            target.append((*pos, *normal))
    obj.to_mesh_clear()

wall_placements = list(layout_bulkheads(rects))
with TARGET.open('wb') as file:
    file.write(struct.pack('<ii', len(groups), len(rects)))
    for (group, name), verts in sorted(groups.items()):
        material = bpy.data.materials[name]
        write_string(file, group)
        write_string(file, name)
        file.write(struct.pack('<4fi', *material.diffuse_color, len(verts)))
        file.write(b''.join(struct.pack('<6f', *vert) for vert in verts))
    for name, floor, x, z, width, depth in rects:
        write_string(file, name)
        file.write(struct.pack('<i4f', floor, x, z, width, depth))
    file.write(struct.pack('<Ii', 0x4C4C4157, len(wall_placements)))
    for placement in wall_placements:
        file.write(struct.pack('<i5f', *placement))
    file.write(struct.pack('<Ii', 0x524F4F44, len(doorways)))
    for name, x, z, horizontal in doorways:
        write_string(file, name)
        file.write(struct.pack('<2fi', x, z, horizontal))
    file.write(struct.pack('<Ii', 0x504D414C, len(wall_lamps)))
    for x, z, horizontal in wall_lamps:
        file.write(struct.pack('<2fi', x, z, horizontal))

print(f'Exported {len(groups)} mesh groups, {len(rects)} collision areas and '
      f'{len(wall_placements)} wall kit placements, {len(doorways)} doorways and '
      f'{len(wall_lamps)} wall fixture locations to {TARGET}')
