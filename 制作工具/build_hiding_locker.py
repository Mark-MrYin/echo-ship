"""Cut the original textured cabinet front into a fixed surround and two hinged leaves."""
from pathlib import Path
from math import radians
import struct
import sys

import bpy


ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / "Assets" / "Art"
source = (ART / "CrewLocker.bytes").read_bytes()
count, index_count = struct.unpack_from("<ii", source)
rows = list(struct.iter_unpack("<8f", source[8:8 + count * 32]))
indices = struct.unpack_from(f"<{index_count}i", source, 8 + count * 32)
LEFT, RIGHT = -.29, .29
BOTTOM, TOP = .080, .915
PEEK_HALF_WIDTH = .083
PEEK_HEIGHT = 1.64 / 2.10
PEEK_BOTTOM, PEEK_TOP = PEEK_HEIGHT - .011, PEEK_HEIGHT + .011
HINGE_DEPTH = .157


def mesh_object(name, vertices, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def export(obj, name):
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv = mesh.uv_layers.active
    rows, indices, seen = [], [], {}
    for triangle in mesh.loop_triangles:
        for index in triangle.loops:
            loop = mesh.loops[index]
            x, y, z = mesh.vertices[loop.vertex_index].co
            nx, ny, nz = mesh.corner_normals[index].vector
            tex = uv.data[index].uv if uv else (0, 0)
            row = (x, z, -y, nx, nz, -ny, *tex)
            if row not in seen:
                seen[row] = len(rows)
                rows.append(row)
            indices.append(seen[row])
    with (ART / f"{name}.bytes").open("wb") as stream:
        stream.write(struct.pack("<ii", len(rows), len(indices)))
        stream.writelines(struct.pack("<8f", *row) for row in rows)
        stream.write(struct.pack(f"<{len(indices)}i", *indices))


def clip(polygon, axis, edge, direction):
    """Keep one side of a plane and retain the texture and normals at each new edge."""
    if not polygon:
        return []
    result = []
    previous = polygon[-1]
    before = (previous[axis] - edge) * direction
    for current in polygon:
        after = (current[axis] - edge) * direction
        if (before < 0 < after) or (after < 0 < before):
            weight = before / (before - after)
            result.append(tuple(a + (b - a) * weight for a, b in zip(previous, current)))
        if after >= 0:
            result.append(current)
        previous, before = current, after
    return result


def artwork_part(name, polygons):
    vertices, faces, lookup = [], [], {}
    for polygon in polygons:
        face = []
        for row in polygon:
            row = tuple(round(value, 7) for value in row)
            if row not in lookup:
                lookup[row] = len(vertices)
                vertices.append(row)
            face.append(lookup[row])
        for index in range(1, len(face) - 1):
            triangle = (face[0], face[index], face[index + 1])
            if len(set(triangle)) == 3:
                faces.append(triangle)
    obj = mesh_object(name, [(x, -z, y) for x, y, z, *_ in vertices], faces)
    uv = obj.data.uv_layers.new()
    normals = []
    for loop in obj.data.loops:
        row = vertices[loop.vertex_index]
        uv.data[loop.index].uv = row[6:8]
        normals.append((row[3], -row[5], row[4]))
    obj.data.normals_split_custom_set(normals)
    return obj


def around_peek_slot(polygon):
    slot_height = clip(clip(polygon, 1, PEEK_BOTTOM, 1), 1, PEEK_TOP, -1)
    return (clip(polygon, 1, PEEK_BOTTOM, -1), clip(polygon, 1, PEEK_TOP, 1),
            clip(slot_height, 0, -PEEK_HALF_WIDTH, -1), clip(slot_height, 0, PEEK_HALF_WIDTH, 1))


bpy.ops.wm.read_factory_settings(use_empty=True)
frame_faces, left_faces, right_faces = [], [], []
for i in range(0, len(indices), 3):
    front = clip([rows[j] for j in indices[i:i + 3]], 2, .143, 1)
    if not front:
        continue
    middle = clip(clip(front, 1, BOTTOM, 1), 1, TOP, -1)
    frame_faces.extend([clip(front, 1, BOTTOM, -1), clip(front, 1, TOP, 1),
                        clip(middle, 0, LEFT, -1), clip(middle, 0, RIGHT, 1)])
    left_faces.extend(around_peek_slot(clip(clip(middle, 0, LEFT, 1), 0, 0, -1)))
    right_faces.extend(around_peek_slot(clip(clip(middle, 0, 0, 1), 0, RIGHT, -1)))

frame = artwork_part("Fixed original surround", frame_faces)
left = artwork_part("Left textured leaf", left_faces)
right = artwork_part("Right textured leaf", right_faces)


def box(name, center, size):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=True)
    return obj


def join(parts, name):
    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    parts[0].name = name
    return parts[0]


shell = join([
    box("Left", (-.354, .012, .50), (.034, .406, 1)),
    box("Right", (.354, .012, .50), (.034, .406, 1)),
    box("Back", (0, .200, .50), (.676, .038, 1)),
    box("Floor", (0, .012, .018), (.676, .406, .036)),
    box("Top", (0, .012, .980), (.676, .406, .040)),
], "Locker shell")
def lining(name, low_x, high_x, edge_x):
    def section(x_min, x_max, y_min, y_max):
        return box(name, ((x_min + x_max) / 2, -.139, (y_min + y_max) / 2),
                   (x_max - x_min, .018, y_max - y_min))

    outer_min, outer_max = sorted((edge_x, -PEEK_HALF_WIDTH if edge_x < 0 else PEEK_HALF_WIDTH))
    return join([section(low_x, high_x, BOTTOM, PEEK_BOTTOM),
                 section(low_x, high_x, PEEK_TOP, TOP),
                 section(outer_min, outer_max, PEEK_BOTTOM, PEEK_TOP)], name)


left_back = lining("Left door lining", LEFT, 0, LEFT)
right_back = lining("Right door lining", 0, RIGHT, RIGHT)
export(frame, "HidingLockerFrame")
export(left, "HidingLockerFace")
export(left_back, "HidingLockerDoor")
export(right, "HidingLockerRightFace")
export(right_back, "HidingLockerRightDoor")
export(shell, "HidingLockerShell")
if "--" in sys.argv:
    painted = bpy.data.materials.new("Original cabinet finish")
    painted.use_nodes = True
    color = painted.node_tree.nodes.new("ShaderNodeTexImage")
    color.image = bpy.data.images.load(str(ART / "CrewLocker_Color.png"))
    color.image.pack()
    shader = next(node for node in painted.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    painted.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
    for piece in (frame, left, right):
        piece.data.materials.append(painted)

    steel = bpy.data.materials.new("Interior steel")
    steel.diffuse_color = (.19, .23, .24, 1)
    shell.data.materials.append(steel)
    for name, x, angle, pieces in (("左柜门铰链", LEFT, -94, (left, left_back)),
                                    ("右柜门铰链", RIGHT, 94, (right, right_back))):
        pieces[1].data.materials.append(steel)
        hinge = bpy.data.objects.new(name, None)
        bpy.context.collection.objects.link(hinge)
        hinge.location = (x, -HINGE_DEPTH, 0)
        bpy.context.view_layer.update()
        for piece in pieces:
            piece.parent = hinge
            piece.matrix_parent_inverse = hinge.matrix_world.inverted()
        hinge.rotation_euler.z = 0
        hinge.keyframe_insert(data_path="rotation_euler", frame=1)
        hinge.rotation_euler.z = radians(angle)
        hinge.keyframe_insert(data_path="rotation_euler", frame=24)
    scene = bpy.context.scene
    scene.frame_end = 24
    scene.frame_set(24)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(sys.argv[sys.argv.index("--") + 1]).resolve()))
