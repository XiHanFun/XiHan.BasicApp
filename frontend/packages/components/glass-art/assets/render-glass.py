# Copyright (c) 2021-Present XiHanFun and contributors.
# Licensed under the MIT License. See LICENSE in the project root for license information.

# 玻璃动图（新版欢迎页的章节屏、关于页的产品卡片）：Blender Cycles 渲染，24 帧每秒，正方形画面
# 整体从第 1 帧起匀速旋转：前 INTRO 帧是组装段（零件从画面外依次飞入落位，只播一次），之后是旋转段（无缝循环）；
# 四个物体都是四重对称的，旋转段转 90° 外观即复原
# 渲染：blender -b -P render-glass.py -- <场景 layers|pillars|panels|cube> <dark|light> <输出目录> [still|anim] [帧号]
# 渲出的是带底色的帧，同目录的 key-glass.py 再抠成透明底；整条流水线（渲染、抠底、压成 AVIF）用 build-glass.mjs 一次跑完
# 暗色版在黑底摄影棚里用亮灯打，亮色版在白底摄影棚里用深色挡板勾边
import bpy
import bmesh
from bpy_extras import anim_utils
import math
import os
import sys

argv = sys.argv[sys.argv.index('--') + 1:]
SCENE = argv[0]
THEME = argv[1]
OUT = argv[2]
MODE = argv[3] if len(argv) > 3 else 'still'
INTRO = 72
LOOP = 72
FRAMES = INTRO + LOOP
# 每帧转的角度：90° 分 72 帧，即每秒 30°
STEP = (math.pi / 2) / 72
STILL_FRAME = int(argv[4]) if len(argv) > 4 else INTRO + 1
WIDTH = HEIGHT = 640

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.frame_start = 1
scene.frame_end = FRAMES
scene.render.fps = 24


def set_input(node, names, value):
    for name in names:
        if name in node.inputs:
            node.inputs[name].default_value = value
            return True
    return False


def glass_material(name, tint=(0.9, 0.95, 1.0), film=320.0, dispersion=0.16):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (*tint, 1.0)
    bsdf.inputs['Roughness'].default_value = 0.015
    bsdf.inputs['IOR'].default_value = 1.5
    set_input(bsdf, ['Transmission Weight', 'Transmission'], 1.0)
    set_input(bsdf, ['Dispersion'], dispersion)
    set_input(bsdf, ['Thin Film Thickness'], film)
    set_input(bsdf, ['Thin Film IOR'], 1.38)
    return mat


def emission_material(name, color, strength):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    nodes.remove(nodes['Principled BSDF'])
    emit = nodes.new('ShaderNodeEmission')
    emit.inputs['Color'].default_value = (*color, 1.0)
    emit.inputs['Strength'].default_value = strength
    mat.node_tree.links.new(emit.outputs['Emission'], nodes['Material Output'].inputs['Surface'])
    return mat


def finish(obj, mat, bevel=0.035, segments=5):
    obj.data.materials.append(mat)
    mod = obj.modifiers.new('bevel', 'BEVEL')
    mod.width = bevel
    mod.segments = segments
    mod.limit_method = 'ANGLE'
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def box(name, size, location=(0, 0, 0), base_origin=False):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    mesh = obj.data
    for v in mesh.vertices:
        v.co.x *= size[0]
        v.co.y *= size[1]
        v.co.z *= size[2]
        if base_origin:
            v.co.z += size[2] / 2
    obj.location = location
    return obj


def pivot(name='pivot', location=(0, 0, 0)):
    empty = bpy.data.objects.new(name, None)
    empty.location = location
    scene.collection.objects.link(empty)
    return empty


glass = glass_material('glass')
FLY_IN = 26
target_z = 0.5
camera_distance = 9.0


def keys(obj, prop, frames_values, interpolation='BEZIER'):
    bpy.context.preferences.edit.keyframe_new_interpolation_type = interpolation
    for frame, value in frames_values:
        setattr(obj, prop, value)
        obj.keyframe_insert(prop, frame=frame)


def fly(obj, home, away, arrive, prop='location'):
    """首帧在 away，飞 FLY_IN 帧在 arrive 帧落到 home，之后不再动；飞行先快后慢，落位时收住"""
    start = max(1, arrive - FLY_IN)
    keys(obj, prop, [(1, away), (start, away), (arrive, home)])
    ad = obj.animation_data
    for fcurve in anim_utils.action_get_channelbag_for_slot(ad.action, ad.action_slot).fcurves:
        if fcurve.data_path != prop:
            continue
        for point in fcurve.keyframe_points:
            if round(point.co.x) == start:
                point.interpolation = 'QUART'
                point.easing = 'EASE_OUT'


def spin(obj):
    keys(obj, 'rotation_euler', [(1, (0.0, 0.0, 0.0)), (FRAMES + 1, (0.0, 0.0, STEP * FRAMES))], 'LINEAR')


root = pivot('root')
spin(root)

if SCENE == 'layers':
    slab = finish(box('slab-1', (2.5, 2.5, 0.28)), glass)
    slab.parent = root
    middle = finish(box('slab-2', (2.5, 2.5, 0.28)), glass)
    middle.parent = root
    # 顶层：一块薄板上排着 10 × 10 颗小方块
    top = pivot('top')
    top.parent = root
    plate = box('plate', (2.5, 2.5, 0.07), (0, 0, 0))
    finish(plate, glass, bevel=0.02).parent = top
    cell = 2.5 / 10
    cube = box('cell', (cell * 0.84, cell * 0.84, 0.14), (-1.25 + cell / 2, -1.25 + cell / 2, 0.045), base_origin=True)
    for axis in (0, 1):
        arr = cube.modifiers.new(f'array-{axis}', 'ARRAY')
        arr.count = 10
        arr.use_relative_offset = False
        arr.use_constant_offset = True
        offset = [0.0, 0.0, 0.0]
        offset[axis] = cell
        arr.constant_offset_displace = offset
    finish(cube, glass, bevel=0.014, segments=2).parent = top
    # 底板从下面升上来，中间与顶层从上面落下；落位时顺手转正
    for n, (part, home_z, away_z, twist) in enumerate([
        (slab, 0.14, -7.0, -0.9),
        (middle, 0.62, 8.0, 0.9),
        (top, 1.08, 10.0, -0.9),
    ]):
        arrive = 26 + n * 14
        fly(part, (0.0, 0.0, home_z), (0.0, 0.0, away_z), arrive)
        fly(part, (0.0, 0.0, 0.0), (0.0, 0.0, twist), arrive, prop='rotation_euler')
    target_z = 0.62
    camera_distance = 9.2

elif SCENE == 'pillars':
    # 风车式的高低：四角最矮、中间四根最高，两圈边柱一高一低交错，转 90° 看起来一样
    heights = [
        [0.9, 1.3, 1.6, 0.9],
        [1.6, 2.0, 2.0, 1.3],
        [1.3, 2.0, 2.0, 1.6],
        [0.9, 1.6, 1.3, 0.9],
    ]
    step = 0.66
    for i in range(4):
        for j in range(4):
            x = (j - 1.5) * step
            y = (i - 1.5) * step
            pillar = finish(box(f'pillar-{i}-{j}', (0.52, 0.52, heights[i][j]), base_origin=True), glass, bevel=0.03)
            pillar.parent = root
            rank = i + j
            # 沿对角线一波一波从空中落下
            fly(pillar, (x, y, 0.0), (x, y, 7.5), 24 + rank * 7)
    target_z = 0.9
    camera_distance = 9.0

elif SCENE == 'panels':
    # 中间两层圆盘从下面升起，四片弧形立板从上方落下围住它
    bpy.ops.mesh.primitive_cylinder_add(vertices=128, radius=0.95, depth=0.3, location=(0, 0, 0))
    disc = finish(bpy.context.active_object, glass, bevel=0.06, segments=6)
    disc.parent = root
    bpy.ops.mesh.primitive_cylinder_add(vertices=128, radius=0.62, depth=0.22, location=(0, 0, 0))
    disc2 = finish(bpy.context.active_object, glass, bevel=0.05, segments=6)
    disc2.parent = root
    fly(disc, (0.0, 0.0, 0.15), (0.0, 0.0, -6.0), 24)
    fly(disc2, (0.0, 0.0, 0.41), (0.0, 0.0, -6.0), 32)
    radius = 2.05
    half = math.radians(34)
    for k in range(4):
        mesh = bpy.data.meshes.new(f'panel-{k}')
        bm = bmesh.new()
        segments = 28
        rows = []
        for s in range(segments + 1):
            a = -half + 2 * half * s / segments
            bottom = bm.verts.new((radius * math.cos(a), radius * math.sin(a), 0.0))
            top_v = bm.verts.new((radius * math.cos(a), radius * math.sin(a), 1.75))
            rows.append((bottom, top_v))
        for s in range(segments):
            b0, t0 = rows[s]
            b1, t1 = rows[s + 1]
            bm.faces.new((b0, b1, t1, t0))
        bm.to_mesh(mesh)
        bm.free()
        panel = bpy.data.objects.new(f'panel-{k}', mesh)
        scene.collection.objects.link(panel)
        angle = math.pi / 4 + k * math.pi / 2
        panel.rotation_euler[2] = angle
        solid = panel.modifiers.new('solidify', 'SOLIDIFY')
        solid.thickness = 0.13
        solid.offset = 0
        finish(panel, glass, bevel=0.03, segments=4)
        panel.parent = root
        # 从各自正上方竖直落下：水平往外退的话后方那片离相机越远越靠近画面中央，开场就露在画里，前方那片又会擦过镜头
        fly(panel, (0.0, 0.0, 0.0), (0.0, 0.0, 7.5), 42 + k * 7)
    target_z = 0.8
    camera_distance = 11.2

elif SCENE == 'cube':
    size = 0.98
    order = 0
    for sz in (0, 1):
        for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            part = finish(box(f'cube-{sx}{sy}{sz}', (size, size, size)), glass, bevel=0.06, segments=6)
            part.parent = root
            home = (sx * (size / 2 + 0.02), sy * (size / 2 + 0.02), size / 2 + sz * (size + 0.04))
            # 八块从上方偏外侧依次落下拼成大立方，先底层四块、再上层四块；不从靠相机的一侧来，免得掠过镜头被放得很大
            away = (home[0] + sx * 2.5, home[1] + sy * 2.5, home[2] + 7.0)
            fly(part, home, away, 24 + order * 6)
            order += 1
    # 中间的核心是一团蓝光：强度压在各通道不超过 1 的范围，暗色版才不截成纯白，亮色版在白底上才是一块饱和的蓝
    if THEME == 'dark':
        core_material = emission_material('core', (0.15, 0.38, 1.0), 1.4)
    else:
        core_material = emission_material('core', (0.12, 0.38, 1.0), 0.85)
    core = finish(box('core', (0.46, 0.46, 0.46)), core_material, bevel=0.04)
    core.parent = root
    core.location = (0.0, 0.0, size + 0.02)
    fly(core, (1.0, 1.0, 1.0), (0.001, 0.001, 0.001), 28, prop='scale')
    target_z = 1.0
    camera_distance = 9.6

# 相机：斜上方俯视，略带透视
target = pivot('target', (0, 0, target_z))
cam_data = bpy.data.cameras.new('camera')
cam_data.lens = 70
camera = bpy.data.objects.new('camera', cam_data)
scene.collection.objects.link(camera)
azimuth = math.radians(-50)
elevation = math.radians(30)
camera.location = (
    camera_distance * math.cos(elevation) * math.cos(azimuth),
    camera_distance * math.cos(elevation) * math.sin(azimuth),
    target_z + camera_distance * math.sin(elevation),
)
track = camera.constraints.new('TRACK_TO')
track.target = target
track.track_axis = 'TRACK_NEGATIVE_Z'
track.up_axis = 'UP_Y'
scene.camera = camera


# 灯光：顶上一块大柔光、两侧条灯打边、背后两盏带色的轮廓光，玻璃的亮边与彩边都从这里来
def area(name, location, size, energy, color=(1, 1, 1), shape='RECTANGLE', size_y=None):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy = energy
    data.color = color
    data.shape = shape
    data.size = size
    if size_y is not None:
        data.size_y = size_y
    light = bpy.data.objects.new(name, data)
    light.location = location
    scene.collection.objects.link(light)
    aim = light.constraints.new('TRACK_TO')
    aim.target = target
    aim.track_axis = 'TRACK_NEGATIVE_Z'
    aim.up_axis = 'UP_Y'
    return light


def flag(name, location, size):
    """一块不反光的黑板：亮色版里让玻璃的边映出深色"""
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=location)
    plane = bpy.context.active_object
    plane.name = name
    plane.scale = (size[0], size[1], 1.0)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (0.22, 0.24, 0.28, 1.0)
    bsdf.inputs['Roughness'].default_value = 1.0
    plane.data.materials.append(mat)
    aim = plane.constraints.new('TRACK_TO')
    aim.target = target
    aim.track_axis = 'TRACK_Z'
    aim.up_axis = 'UP_Y'
    # 相机看不见挡板，只在玻璃里映出来
    plane.visible_camera = False
    return plane


world = bpy.data.worlds.new('world')
world.use_nodes = True
background = world.node_tree.nodes['Background']
scene.world = world

if THEME == 'dark':
    background.inputs['Color'].default_value = (0.0, 0.0, 0.0, 1.0)
    background.inputs['Strength'].default_value = 0.0
    area('softbox-back', (-1.0, 6.5, 5.5), 6.0, 1600, (1.0, 1.0, 1.0), size_y=3.0)
    area('key', (2.5, -3.0, 7.0), 5.0, 500, (1.0, 1.0, 1.0), size_y=3.0)
    area('strip-left', (-6.0, -1.0, 2.5), 0.6, 700, (0.8, 0.9, 1.0), size_y=7.0)
    area('strip-right', (2.0, -6.5, 2.0), 0.6, 520, (1.0, 0.97, 0.94), size_y=7.0)
    area('rim-blue', (-4.0, 4.5, 2.0), 3.0, 1500, (0.3, 0.5, 1.0))
    area('rim-violet', (4.5, 3.5, 1.5), 2.5, 700, (0.7, 0.45, 1.0))
    # 正面偏左右各一根竖条灯：弧面与侧面映出一道道高光
    area('strip-front-a', (7.0, -3.0, 3.5), 0.5, 650, (1.0, 1.0, 1.0), size_y=6.0)
    area('strip-front-b', (-1.5, -7.5, 3.5), 0.5, 450, (0.85, 0.92, 1.0), size_y=6.0)
    if SCENE == 'panels':
        bpy.ops.mesh.primitive_plane_add(size=1.0, location=(-4.6, 5.4, 1.6))
        glow = bpy.context.active_object
        glow.scale = (14.0, 7.0, 1.0)
        glow.data.materials.append(emission_material('backdrop', (0.75, 0.85, 1.0), 1.4))
        aim = glow.constraints.new('TRACK_TO')
        aim.target = target
        aim.track_axis = 'TRACK_Z'
        aim.up_axis = 'UP_Y'
        glow.visible_camera = False
else:
    background.inputs['Color'].default_value = (1.0, 1.0, 1.0, 1.0)
    background.inputs['Strength'].default_value = 1.0
    flag('flag-left', (-6.0, -1.0, 2.5), (1.2, 7.0))
    flag('flag-right', (2.0, -6.5, 2.0), (1.2, 7.0))
    area('rim-blue', (-4.0, 4.5, 2.0), 3.0, 420, (0.35, 0.55, 1.0))
    area('rim-violet', (4.5, 3.5, 1.5), 2.5, 260, (0.75, 0.5, 1.0))

# 渲染：Cycles，有 OptiX 用 OptiX，其次 CUDA，都没有就用 CPU
scene.render.engine = 'CYCLES'
prefs = bpy.context.preferences.addons['cycles'].preferences
for backend in ('OPTIX', 'CUDA'):
    try:
        prefs.compute_device_type = backend
        prefs.get_devices()
        devices = [d for d in prefs.devices if d.type == backend]
        if devices:
            for d in prefs.devices:
                d.use = d.type == backend
            scene.cycles.device = 'GPU'
            break
    except TypeError:
        continue
cycles = scene.cycles
cycles.samples = 56
cycles.use_adaptive_sampling = True
cycles.adaptive_threshold = 0.03
cycles.use_denoising = True
# 亮色版的光在挨着的玻璃块里来回折射，反弹上限低了会截断成黑块
cycles.max_bounces = 14 if THEME == 'dark' else 32
cycles.glossy_bounces = 6 if THEME == 'dark' else 12
cycles.transmission_bounces = 14 if THEME == 'dark' else 32
cycles.transparent_max_bounces = 8
cycles.caustics_reflective = False
cycles.caustics_refractive = False
# 不开透明底：底色留着，压缩时再按亮度或暗度换成透明通道
scene.render.film_transparent = False
scene.render.resolution_x = WIDTH
scene.render.resolution_y = HEIGHT
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
# 标准映射：黑底恰好是 0、白底恰好是 1，换透明通道才干净
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'


os.makedirs(OUT, exist_ok=True)
frames = [STILL_FRAME] if MODE == 'still' else range(1, FRAMES + 1)
for frame in frames:
    scene.frame_set(frame)
    path = os.path.join(OUT, f'{SCENE}-{THEME}-{frame:03d}.png')
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
