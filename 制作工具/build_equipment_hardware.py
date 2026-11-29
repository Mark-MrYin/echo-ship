"""Build the editable equipment mounts and export their individual FBXs."""
from math import pi
from pathlib import Path
import sys

import bpy
from mathutils import Vector


source, output = map(Path, sys.argv[sys.argv.index('--') + 1:])
output.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
names = ('IS_Anthracite', 'IS_Alloy', 'IS_Ceramic', 'IS_Nickel', 'IS_Recess', 'IS_Cyan', 'IS_Amber')
with bpy.data.libraries.load(str(source), link=False) as (available, library):
    library.materials = [name for name in names if name in available.materials]
assert len(library.materials) == len(names)
shell, alloy, ceramic, steel, recess, cyan, amber = [bpy.data.materials[name] for name in names]


def collection(name):
    group = bpy.data.collections.new(name)
    scene.collection.children.link(group)
    return group


def finish(obj, name, material, radius):
    obj.name = name
    obj.data.materials.append(material)
    for old in list(obj.users_collection):
        old.objects.unlink(obj)
    group.objects.link(obj)
    if radius:
        bevel = obj.modifiers.new('Edge radius', 'BEVEL')
        bevel.width = radius
        bevel.segments = 3
        bevel.harden_normals = True
        obj.modifiers.new('Weighted normals', 'WEIGHTED_NORMAL')
    return obj


def block(name, at, size, material, bevel=.006):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at)
    obj = bpy.context.object
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(obj, name, material, bevel)


def stud(name, at, size=.008, plane=(0, 0, 1)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=size, depth=size * .52, location=at)
    obj = bpy.context.object
    obj.rotation_euler = Vector(plane).to_track_quat('Z', 'Y').to_euler()
    return finish(obj, name, steel, .0008)


def mesh_part(name, vertices, faces, material, bevel):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    return finish(bpy.data.objects.new(name, mesh), name, material, bevel)


def loft(name, levels, material, bevel=.005):
    vertices = []
    for z, w, d, c in levels:
        x, y = w / 2, d / 2
        vertices.extend([(-x+c,-y,z), (x-c,-y,z), (x,-y+c,z), (x,y-c,z),
                         (x-c,y,z), (-x+c,y,z), (-x,y-c,z), (-x,-y+c,z)])
    n = len(vertices) - 8
    faces = [tuple(reversed(range(8))), tuple(range(n, n+8))]
    for base in range(0,n,8):
        for i in range(8):
            j = (i+1) % 8
            faces.append((base+i, base+j, base+j+8, base+i+8))
    return mesh_part(name, vertices, faces, material, bevel)


def indicator(name, x, y, z, width, height, shade):
    block(name + '灯座', (x, y+.002, z), (width+.012, .010, height+.009), recess, .003)
    block(name, (x, y-.003, z), (width, .006, height), shade, .002)


group = fixed = collection('C｜固定导轨')
for side in (-1, 1):
    x = side * .177
    block('固定导轨安装座', (x, .01, .020), (.107, .65, .04), shell)
    block('双侧折边槽外壁', (x + side*.032, .01, .039), (.036, .63, .052), alloy, .003)
    block('双侧折边槽内壁', (x - side*.034, .01, .034), (.027, .63, .038), alloy, .003)
    block('低摩擦滚道接触面', (x, .01, .042), (.035, .625, .009), recess, .002)
    block('限位端头', (x, .300, .031), (.098, .057, .062), ceramic, .009)
    indicator('锁止指示', x, .330, .034, .031, .010, cyan)
    for y in (-.228, -.06, .11, .27):
        stud('轨道埋头固定件', (x + side*.042, y, .065), .006)
for y in (-.25, .254):
    block('双轨定位横梁', (0, y, .016), (.375, .064, .032), shell)
    block('横梁倒角加劲板', (0, y, .036), (.22, .038, .011), alloy, .003)

group = carriage = collection('C｜可伸缩内轨')
for side in (-1, 1):
    x = side * .177
    block('伸缩内轨腹板', (x, 0, .055), (.036, .69, .022), alloy, .003)
    block('滚动导向亮边', (x, 0, .071), (.026, .685, .014), steel, .003)
    block('前端防脱滑块', (x, .322, .068), (.044, .050, .020), shell, .003)
    for stage, y in enumerate((.30 - .55/3, .30 - .55*2/3), 1):
        block(f'止退齿 {stage}', (x+side*.014, y, .054), (.020, .029, .020), amber, .002)
for y in (-.092, .095):
    block('模块支承垫', (0, y, .070), (.352, .049, .016), recess, .005)
    for x in (-.128, .128):
        block('模块接触垫', (x, y, .075), (.055, .037, .006), alloy, .002)

group = dock = collection('D｜模块插座与侧托架')
plate_top = .152
pad_top, pad_depth = .16, .012
loft('下斜支承梁', [(0,.32,.25,.047), (.055,.38,.28,.040), (.115,.466,.348,.041)], shell)
loft('模块插座铣削座', [(.102,.441,.32,.042), (.143,.475,.353,.044), (plate_top,.472,.347,.038)], alloy)
# Keep the module's contact height and seat the pad slightly into the machined plate.
block('插座承托防震垫', (0,0,pad_top - pad_depth / 2), (.409,.269,pad_depth), recess, .005)
block('接入终端的侧壁法兰', (.254,.012,.105), (.11,.218,.114), shell, .013)
block('法兰护板', (.245,-.094,.105), (.088,.029,.079), ceramic, .007)
block('后侧接插件排', (0,.163,.153), (.293,.038,.032), recess, .003)
for x in (-.223,.223):
    for y in (-.125,.12):
        stud('插座固定螺钉', (x,y,plate_top + .0005), .006)
for x in (-.095,-.047,0,.047,.095):
    block('铜合金接点', (x,.145,.165), (.019,.020,.010), amber, .002)
indicator('模块通电灯', .0,-.176,.126,.092,.014,cyan)
for x in (-.135,.135):
    indicator('插座安全状态', x,-.173,.124,.041,.010,amber)

group = captain = collection('G｜舰长授权面板落地座')
loft('护角落地盘', [(0,.674,.509,.074), (.066,.674,.509,.074), (.105,.589,.445,.061)], shell)
loft('镍钢护边', [(.057,.685,.517,.073), (.073,.685,.517,.073), (.1,.614,.463,.062)], alloy)
loft('前倾承重机壳', [(.086,.521,.374,.044), (.31,.454,.319,.045), (.476,.48,.345,.047), (.58,.608,.439,.052)], shell)
loft('授权面板承托圈', [(.55,.597,.426,.065), (.607,.706,.515,.065), (.643,.707,.517,.064)], alloy)
loft('顶板隔振围边', [(.642,.642,.462,.054), (.65,.642,.462,.054)], recess, .002)
block('嵌入式检修舱', (0,-.170,.32), (.363,.034,.298), recess, .015)
block('检修门', (0,-.187,.318), (.326,.026,.257), alloy, .016)
for x in (-.209,.209):
    block('面板侧加强肋', (x,-.175,.338), (.063,.046,.342), ceramic, .013)
    for z in (.235,.405):
        stud('舱门防松螺钉', (x*.65,-.202,z), .008,(0,-1,0))
    for y in (-.155,.155):
        stud('甲板固定螺钉', (x*1.28,y,.095), .012)
    indicator('底座检修标', x,-.253,.056,.05,.01,amber)
for i in range(3):
    block('低区散热槽', (0,-.202,.268+i*.027), (.151,.010,.011), recess, .003)
indicator('低压供电状态', 0,-.204,.454,.094,.013,cyan)

group = reader = collection('B｜舰桥刷卡器立座')
loft('刷卡器锚固脚', [(.0,.262,.218,.032), (.031,.262,.218,.032), (.074,.203,.171,.028)], shell)
loft('带倒角的立柱', [(.062,.140,.116,.020), (.35,.113,.104,.014), (1.157,.105,.096,.012),
                  (1.245,.146,.114,.018)], alloy)
loft('读卡头装配肩', [(1.198,.129,.102,.018), (1.273,.157,.132,.019), (1.357,.157,.132,.019)], shell)
block('刷卡头背部垫片', (0,.010,1.321), (.14,.043,.107), alloy, .008)
block('走线侧槽', (.0,.054,.697), (.049,.034,1.05), recess, .005)
for x in (-.056,.056):
    block('立柱陶瓷防撞条', (x,-.043,.676), (.029,.019,.96), ceramic, .005)
    for y in (-.068,.068):
        stud('落地机座螺钉', (x*1.73,y,.05), .010)
indicator('读卡器柱脚通电灯', 0,-.064,.161,.049,.016,cyan)

# Space the assemblies in the editable file. C rails share an origin for fit checks.
assemblies = [
    ('ModuleRailFixed', fixed, -1.65), ('ModuleRailCarriage', carriage, -1.65), ('ModuleDock', dock, -.55),
    ('CaptainPanelStand', captain, .55), ('BridgeReaderStand', reader, 1.53),
]
for _, parts, x in assemblies:
    for obj in parts.objects:
        obj.location.x += x
scene.unit_settings.system = 'METRIC'
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == 'VIEW_3D':
            viewport = area.spaces.active
            viewport.region_3d.view_location = Vector((0, 0, .46))
            viewport.region_3d.view_rotation = Vector((3, -7, 3.8)).to_track_quat('Z', 'Y')
            viewport.region_3d.view_distance = 5.3
            viewport.shading.color_type = 'MATERIAL'
bpy.ops.wm.save_as_mainfile(filepath=str(output / '设备滑轨与机座.blend'))

# Only the exported copies are combined, so every authored part remains editable.
for name, parts, x in assemblies:
    deps = bpy.context.evaluated_depsgraph_get()
    bpy.ops.object.select_all(action='DESELECT')
    copies = []
    for item in parts.objects:
        mesh = bpy.data.meshes.new_from_object(item.evaluated_get(deps), depsgraph=deps)
        copy = bpy.data.objects.new(item.name, mesh)
        scene.collection.objects.link(copy)
        copy.matrix_world = item.matrix_world
        copy.location.x -= x
        copy.select_set(True)
        copies.append(copy)
    bpy.context.view_layer.objects.active = copies[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.data.calc_loop_triangles()
    size = tuple(round(axis, 4) for axis in obj.dimensions)
    print(f'{name}: {len(obj.data.loop_triangles):,} triangles, {size} m', flush=True)
    bpy.ops.export_scene.fbx(filepath=str(output / f'{name}.fbx'), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', add_leaf_bones=False)
    bpy.data.objects.remove(obj, do_unlink=True)
