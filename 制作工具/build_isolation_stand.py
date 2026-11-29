"""Model, render and export the sample isolation stand in Blender."""
from math import pi
from pathlib import Path
import sys

import bpy
from mathutils import Vector


output = Path(sys.argv[sys.argv.index('--') + 1])
output.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
model = bpy.data.collections.new('隔离台底座｜可编辑零件')
studio = bpy.data.collections.new('预览摄影棚')
scene.collection.children.link(model)
scene.collection.children.link(studio)


def material(name, color, metallic, roughness, emission=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = (*color, 1)
    shader.inputs['Metallic'].default_value = metallic
    shader.inputs['Roughness'].default_value = roughness
    if emission:
        shader.inputs['Emission Color'].default_value = (*color, 1)
        shader.inputs['Emission Strength'].default_value = emission
    return mat


shell = material('IS_Anthracite', (.068, .083, .099), .52, .40)
alloy = material('IS_Alloy', (.17, .21, .24), .68, .34)
ceramic = material('IS_Ceramic', (.49, .50, .47), .19, .39)
nickel = material('IS_Nickel', (.40, .44, .46), .77, .27)
recess = material('IS_Recess', (.026, .034, .043), .15, .53)
cyan = material('IS_Cyan', (.037, .47, .49), .18, .31, 1.25)
amber = material('IS_Amber', (.77, .31, .033), .22, .40, .55)


def move_to(obj, collection):
    for parent in list(obj.users_collection):
        parent.objects.unlink(obj)
    collection.objects.link(obj)
    return obj


def finish(obj, mat, bevel, collection=model):
    obj.data.materials.append(mat)
    if bevel:
        chamfer = obj.modifiers.new('Machined edge radius', 'BEVEL')
        chamfer.width = bevel
        chamfer.segments = 3
        chamfer.harden_normals = True
        normal = obj.modifiers.new('Weighted hard-surface normals', 'WEIGHTED_NORMAL')
        normal.keep_sharp = True
    return move_to(obj, collection)


def block(name, location, size, mat, bevel=.008, collection=model):
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(obj, mat, bevel, collection)


def loft(name, levels, mat, bevel=.006):
    vertices = []
    for z, width, depth, cut in levels:
        x, y = width / 2, depth / 2
        vertices.extend([
            (-x + cut, -y, z), (x - cut, -y, z), (x, -y + cut, z), (x, y - cut, z),
            (x - cut, y, z), (-x + cut, y, z), (-x, y - cut, z), (-x, -y + cut, z),
        ])
    lift = len(vertices) - 8
    faces = [tuple(reversed(range(8))), tuple(range(lift, lift + 8))]
    for base in range(0, lift, 8):
        for i in range(8):
            j = (i + 1) % 8
            faces.append((base + i, base + j, base + j + 8, base + i + 8))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    return finish(bpy.data.objects.new(name, mesh), mat, bevel)


def panel(name, location, width, height, thickness, clip, mat):
    obj = loft(name, [(-thickness / 2, width, height, clip), (thickness / 2, width, height, clip)], mat, .003)
    obj.location = location
    obj.rotation_euler.x = pi / 2
    return obj


def cylinder(name, location, radius, depth, mat, direction=(0, 0, 1), sides=20):
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=radius, depth=depth, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.rotation_euler = Vector(direction).to_track_quat('Z', 'Y').to_euler()
    return finish(obj, mat, min(.0018, depth * .22))


def tube(name, points, radius, mat):
    curve = bpy.data.curves.new(name, 'CURVE')
    curve.dimensions = '3D'
    curve.bevel_depth = radius
    curve.resolution_u = 12
    curve.bevel_resolution = 3
    spline = curve.splines.new('BEZIER')
    spline.bezier_points.add(len(points) - 1)
    for knot, co in zip(spline.bezier_points, points):
        knot.co = co
        knot.handle_left_type = knot.handle_right_type = 'AUTO'
    return finish(bpy.data.objects.new(name, curve), mat, 0)


loft('倒角落地底盘', [(.024, .81, .64, .085), (.079, .81, .64, .085), (.135, .69, .55, .071)], shell)
loft('底盘拉丝护边', [(.075, .816, .646, .086), (.094, .816, .646, .086), (.113, .76, .60, .083)], alloy, .003)
loft('中空机柜壳体', [(.118, .61, .52, .045), (.26, .58, .47, .048), (.72, .58, .47, .047),
                     (.864, .68, .54, .058), (.92, .70, .56, .061)], shell)
loft('加宽台面承托领', [(.847, .69, .55, .057), (.913, .83, .655, .075),
                      (.939, .83, .655, .075)], alloy)
loft('台面减振密封圈', [(.937, .772, .596, .07), (.95, .772, .596, .07)], recess, .003)
for side in (-1, 1):
    for fore in (-1, 1):
        tag = f'{side:+d}/{fore:+d}'
        block('减振支脚 ' + tag, (side * .286, fore * .211, .022), (.133, .132, .044), recess, .016)
        cylinder('甲板固定螺栓 ' + tag, (side * .323, fore * .239, .101), .014, .014, nickel, sides=6)
    beam = loft(f'承重护轨 {side:+d}', [(.146, .106, .28, .028), (.244, .087, .27, .023), (.705, .087, .27, .023),
                                      (.837, .109, .30, .029), (.887, .12, .32, .030)], alloy)
    beam.location = (side * .291, -.013, 0)
    block(f'陶瓷护轨面板 {side:+d}', (side * .323, -.162, .537), (.068, .041, .482), ceramic, .015)
    block(f'护轨端部撞角 {side:+d}', (side * .317, -.176, .802), (.111, .069, .105), ceramic, .016)
    block(f'侧壁散热框 {side:+d}', (side * .298, .048, .50), (.025, .223, .216), alloy, .009)
    for i in range(4):
        z = .435 + .045 * i
        block(f'侧通风缝 {side:+d}/{i + 1}', (side * .313, .048, z), (.009, .153, .018), recess, .003)
        block(f'侧百叶片 {side:+d}/{i + 1}', (side * .320, .048, z + .006), (.008, .145, .005), nickel, .001)
    block(f'脚部琥珀检修标 {side:+d}', (side * .257, -.306, .104), (.06, .01, .016), amber, .003)
    tube(f'后置电缆护套 {side:+d}', [(side * .162, .243, .206), (side * .175, .301, .282),
         (side * .136, .296, .674), (side * .162, .255, .743)], .013, recess)
    for z in (.206, .743):
        cylinder(f'线束锁紧头 {side:+d}/{z}', (side * .162, .252, z), .022, .034, nickel, (0, 1, 0), 12)

panel('检修舱深色凹框', (0, -.234, .455), .479, .493, .031, .044, recess)
panel('内凹的可拆检修门', (0, -.251, .453), .420, .424, .022, .035, alloy)
panel('上部状态面板', (0, -.255, .721), .426, .124, .046, .020, recess)
block('收容状态光带', (0, -.281, .730), (.155, .010, .017), cyan, .003)
for side in (-1, 1):
    for z in (.286, .619):
        cylinder(f'检修门埋头螺钉 {side:+d}/{z}', (side * .166, -.265, z), .011, .010, nickel, (0, -1, 0), 12)
    block(f'设备通电指示 {side:+d}', (side * .137, -.281, .730), (.029, .010, .012), cyan, .002)
    block(f'抠手内凹阴影 {side:+d}', (side * .088, -.264, .535), (.102, .011, .036), recess, .006)
    block(f'嵌入检修门拉手 {side:+d}', (side * .088, -.272, .542), (.077, .016, .013), nickel, .003)
for i in range(3):
    block(f'前壁泄压格栅 {i + 1}', (0, -.267, .335 + .034 * i), (.220, .011, .012), recess, .002)
panel('后部布线盖', (0, .234, .458), .362, .393, .025, .033, alloy).rotation_euler.x = -pi / 2

floor = material('Studio floor', (.073, .083, .095), .10, .62)
block('Photography deck', (0, 0, -.037), (200, 200, .07), floor, 0, studio)
scene.world = bpy.data.worlds.new('Cool studio')
scene.world.use_nodes = True
scene.world.node_tree.nodes.get('Background').inputs['Strength'].default_value = .35


def light(name, position, power, size, color):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy, data.shape, data.size, data.color = power, 'DISK', size, color
    obj = bpy.data.objects.new(name, data)
    studio.objects.link(obj)
    obj.location = position
    obj.rotation_euler = (Vector((0, 0, .50)) - obj.location).to_track_quat('-Z', 'Y').to_euler()


light('Key', (-2.7, -3.5, 4.6), 740, 3.7, (1, .94, .85))
light('Fill', (3, -2.0, 2.4), 390, 2.6, (.79, .87, 1))
light('Edge', (1.1, 2.5, 3.0), 610, 2.2, (.78, .88, 1))
cam = bpy.data.objects.new('Three-quarter camera', bpy.data.cameras.new('Stand camera'))
studio.objects.link(cam)
cam.location = (2.8, -4.6, 2.4)
cam.rotation_euler = (Vector((0, 0, .48)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = 1.46
scene.camera = cam
scene.render.engine = 'CYCLES'
scene.cycles.samples = 18
scene.cycles.use_denoising = True
scene.render.resolution_x, scene.render.resolution_y = 1100, 1100
scene.render.image_settings.file_format = 'PNG'
scene.render.filepath = str(output / '样品隔离台底座_建模预览.png')
bpy.ops.wm.save_as_mainfile(filepath=str(output / '样品隔离台底座.blend'))
bpy.ops.render.render(write_still=True)

# Leave the source editable. Combine evaluated meshes only for Unity's import.
bpy.ops.object.select_all(action='DESELECT')
deps = bpy.context.evaluated_depsgraph_get()
parts = []
for source in list(model.objects):
    mesh = bpy.data.meshes.new_from_object(source.evaluated_get(deps), depsgraph=deps)
    copy = bpy.data.objects.new(source.name, mesh)
    scene.collection.objects.link(copy)
    copy.matrix_world = source.matrix_world
    copy.select_set(True)
    parts.append(copy)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
obj = bpy.context.object
obj.name = 'SampleIsolationStand'
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
lo = Vector(tuple(min(v.co[i] for v in obj.data.vertices) for i in range(3)))
hi = Vector(tuple(max(v.co[i] for v in obj.data.vertices) for i in range(3)))
assert lo.z > -.001 and abs(hi.z - .95) < .002 and hi.x - lo.x < .86 and hi.y - lo.y < .68
obj.data.calc_loop_triangles()
print(f'Isolation stand: {len(obj.data.loop_triangles):,} triangles, {tuple(round(v, 3) for v in hi-lo)} m', flush=True)
bpy.ops.export_scene.fbx(filepath=str(output / 'SampleIsolationStand.fbx'), use_selection=True,
                         object_types={'MESH'}, axis_forward='-Z', axis_up='Y', add_leaf_bones=False)
