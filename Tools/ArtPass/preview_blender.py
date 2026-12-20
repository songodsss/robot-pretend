# 미리보기 렌더 (Blender 파이썬 bpy, Cycles CPU).
# 사용: python3 preview_blender.py -- <배치.json> <out.png> "<[[눈 위치],[바라볼 곳]] 목록 JSON>" [샘플]
# 작업대와 U-07은 project files의 glb를 쓴다 (없으면 그 줄을 지우면 된다).
import bpy, sys, os, json, math, mathutils
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import fbx_path, QTEX, KCOLOR
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[-3:]
data = json.load(open(args[0])); out = args[1]; views = json.loads(args[2])
QT = QTEX
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
def U2B(p): return mathutils.Vector((-p[0], -p[2], p[1]))

# ---------- materials (mirror the Unity ArtPass rules) ----------
def img(path):
    return bpy.data.images.load(path, check_existing=True)
def mk(name, base=None, tint=(1,1,1), normal=None, rough=0.55, metal=0.2, emit=None, alpha=False):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; bs = nt.nodes['Principled BSDF']
    bs.inputs['Roughness'].default_value = rough; bs.inputs['Metallic'].default_value = metal
    if base:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(base)
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1
        nt.links.new(t.outputs[0], mix.inputs[6]); mix.inputs[7].default_value = (*tint, 1)
        nt.links.new(mix.outputs[2], bs.inputs['Base Color'])
        if alpha: nt.links.new(t.outputs[1], bs.inputs['Alpha'])
    else:
        bs.inputs['Base Color'].default_value = (*tint, 1)
    if normal:
        n = nt.nodes.new('ShaderNodeTexImage'); n.image = img(normal); n.image.colorspace_settings.name = 'Non-Color'
        nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(n.outputs[0], nm.inputs[1]); nt.links.new(nm.outputs[0], bs.inputs['Normal'])
    if emit:
        bs.inputs['Emission Color'].default_value = (*emit[:3], 1); bs.inputs['Emission Strength'].default_value = emit[3]
    return m
OFF = (0.93, 0.91, 0.86)
MATS = {
    'MI_Trim_01': mk('Q_Trim01', QT+'T_Trim_01_BaseColor.png', OFF, QT+'T_Trim_01_Normal.png', 0.5, 0.25),
    'MI_Trim_02': mk('Q_Trim02', QT+'T_Trim_02_BaseColor.png', OFF, QT+'T_Trim_02_Normal.png', 0.55, 0.15),
    'MI_Trim_03': mk('Q_Trim03', QT+'T_Trim_03_BaseColor.png', (0.55,0.56,0.58), QT+'T_Trim_03_Normal.png', 0.5, 0.4),
    'MI_PaddedWall': mk('Q_Padded', QT+'T_PaddedWall_BaseColor.png', (1,0.92,0.7), QT+'T_PaddedWall_Normal.png', 0.6, 0.1),
    'M_Light': mk('Q_Light', None, (1,1,1), emit=(0.95,0.97,1.0,25)),
    'M_Decal': mk('Q_Decal', QT+'T_Decals.png', (1,1,1), alpha=True),
    'colormap': mk('K_Color', KCOLOR, (1,1,1), None, 0.45, 0.15),
}
GL = bpy.data.materials.new('glass'); GL.use_nodes = True
_b = GL.node_tree.nodes['Principled BSDF']; _b.inputs['Base Color'].default_value = (0.75, 0.88, 0.95, 1); _b.inputs['Alpha'].default_value = 0.14; _b.inputs['Roughness'].default_value = 0.05
MATS['M_Glass'] = GL
MATS['M_Black'] = mk('blk', None, (0.03, 0.03, 0.035), rough=0.4)
MATS['MI_Decal'] = MATS['M_Decal']
MATS['M_LightFade_Red'] = mk('red', None, (1, 0.15, 0.1), emit=(1, 0.15, 0.1, 3))
def pick(name):
    for k, v in MATS.items():
        if name.startswith(k): return v
    if 'Trim_03' in name or 'Cables' in name: return MATS['MI_Trim_03']
    return None

# ---------- import each model once ----------
lib = {}
for mid in sorted(set(i['m'] for i in data['items'] if 'm' in i)):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=fbx_path(mid))
    objs = [o for o in bpy.data.objects if o not in before]
    names = [o.name for o in objs]
    bpy.ops.object.select_all(action='DESELECT')
    meshes = [o for o in objs if o.type == 'MESH']
    for o in meshes:
        o.select_set(True)
        for s in o.material_slots:
            if s.material:
                r = pick(s.material.name)
                if r: s.material = r
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    if len(meshes) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for nm in names:
        x = bpy.data.objects.get(nm)
        if x is not None and x != o: bpy.data.objects.remove(x)
    o.name = 'SRC_' + mid; o.hide_render = True; o.hide_set(True)
    lib[mid] = o

def box(c, size, col, emit=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=U2B(c)); b = bpy.context.object
    b.scale = (size[0], size[2], size[1])
    b.data.materials.append(mk('box', None, col, rough=0.6, metal=0.1, emit=emit))
TINTED = {}
def tinted(m, tint):
    k = (m.name, tuple(tint))
    if k in TINTED: return TINTED[k]
    t = m.copy(); TINTED[k] = t
    for n in t.node_tree.nodes:
        if n.type == 'MIX': n.inputs[7].default_value = tuple(a * b for a, b in zip(n.inputs[7].default_value[:3], tint)) + (1,)
        if n.type == 'BSDF_PRINCIPLED' and not n.inputs['Base Color'].is_linked:
            c = n.inputs['Base Color'].default_value; n.inputs['Base Color'].default_value = (c[0]*tint[0], c[1]*tint[1], c[2]*tint[2], 1)
    return t
def place(mid, c, yaw, s, flip, tint=None):
    src = lib[mid]
    ob = src.copy(); sc.collection.objects.link(ob); ob.hide_render = False; ob.hide_set(False)
    if tint:
        ob.data = src.data.copy()
        for i, m in enumerate(ob.data.materials):
            if m: ob.data.materials[i] = tinted(m, tint)
    sv = s if isinstance(s, list) else [s, s, s]
    # unity scale (x,y,z) -> blender (x,z,y) axes
    ob.scale = (sv[0], sv[2], sv[1])
    rx = math.pi if flip else 0
    ob.rotation_euler = (rx, 0, -math.radians(yaw))
    ob.location = (0, 0, 0)
    bpy.context.view_layer.update()
    ws = [ob.matrix_world @ mathutils.Vector(v) for v in ob.bound_box]
    mn = mathutils.Vector([min(w[i] for w in ws) for i in range(3)]); mx = mathutils.Vector([max(w[i] for w in ws) for i in range(3)])
    tgt = U2B(c)
    ob.location = (tgt.x - (mn.x + mx.x) / 2, tgt.y - (mn.y + mx.y) / 2, tgt.z - mn.z)
NAMED = {'Mustard': (0.86, 0.62, 0.18), 'SafetyYellow': (0.95, 0.78, 0.2), 'DarkSteel': (0.2, 0.21, 0.23), 'OffWhite': (0.9, 0.88, 0.83)}
for it in data['items']:
    if 'box' in it:
        sx, sy, sz = it['box']; c = it['c']
        box((c[0], c[1], c[2]), (sx, sy, sz), NAMED.get(it['mat'], (0.5, 0.5, 0.5)))
        continue
    place(it['m'], it['c'], it.get('yaw', 0), it.get('s', 1), it.get('flip', False), it.get('tint'))

# ---------- stand-ins for things the Unity builder keeps ----------
WB = '/mnt/project-files/art/3d/factory-kit/glb/workbench.glb'
U7 = '/mnt/project-files/art/3d/u07/U07.glb'
def glb(path, c, yaw, h=None):
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    root = [o for o in new if o.parent is None]
    e = bpy.data.objects.new('g', None); sc.collection.objects.link(e)
    for r in root: r.parent = e
    e.rotation_euler = (0, 0, -math.radians(yaw)); bpy.context.view_layer.update()
    ws = [o.matrix_world @ mathutils.Vector(v) for o in new if o.type == 'MESH' for v in o.bound_box]
    mn = mathutils.Vector([min(w[i] for w in ws) for i in range(3)]); mx = mathutils.Vector([max(w[i] for w in ws) for i in range(3)])
    if h: e.scale = [h / (mx.z - mn.z)] * 3; bpy.context.view_layer.update(); ws = [o.matrix_world @ mathutils.Vector(v) for o in new if o.type == 'MESH' for v in o.bound_box]; mn = mathutils.Vector([min(w[i] for w in ws) for i in range(3)]); mx = mathutils.Vector([max(w[i] for w in ws) for i in range(3)])
    t = U2B(c); e.location = (t.x - (mn.x + mx.x) / 2, t.y - (mn.y + mx.y) / 2, t.z - mn.z)
for x in (-9, -5, -1, 3, 7):
    for z, yaw in ((-3.2, 0), (3.2, 180)):
        glb(WB, (x, 0, z), yaw)
for x, z, yaw in [(-9, -2.2, 0), (3, 2.2, 180), (7, -2.2, 0), (-1, 2.2, 180)]:
    glb(U7, (x, 0, z), yaw, 1.9)
box((-12.5, 1.5, 6.6), (2.7, 3, 0.05), (0.45, 0.12, 0.1))  # cage front
box((0, 1.95, -10.0), (28, 1.7, 0.02), (0.6, 0.7, 0.75))  # glass stand-in

# ---------- lights ----------
def plight(p, col, watts, radius=0.15):
    l = bpy.data.lights.new('L', 'POINT'); l.energy = watts; l.color = col; l.shadow_soft_size = radius
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = U2B(p)
for x in (-10.5, -3.5, 3.5, 10.5):
    for z in (-6.5, 0, 6.5):
        plight((x, 4.0, z), (0.92, 0.96, 1.0), 420, 0.6)
for z in (2.3, -2.3): plight((-3, 2.6, z), (1, 0.78, 0.4), 120)
for a in data['lights']['add']:
    plight(a['p'], a['color'], a['intensity'] * 80)
env = data['env']
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (*env['ambientEquator'], 1); w.node_tree.nodes['Background'].inputs[1].default_value = 0.6
# fog via volume scatter in a big cube
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 3)); fogb = bpy.context.object; fogb.scale = (60, 60, 8)
fm = bpy.data.materials.new('fog'); fm.use_nodes = True; nt = fm.node_tree; nt.nodes.remove(nt.nodes['Principled BSDF'])
vs = nt.nodes.new('ShaderNodeVolumeScatter'); vs.inputs['Density'].default_value = 0.006
nt.links.new(vs.outputs[0], nt.nodes['Material Output'].inputs['Volume']); fogb.data.materials.append(fm)

sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = int(args[3]) if len(args) > 3 else 48
sc.cycles.use_denoising = True; sc.render.resolution_x = 960; sc.render.resolution_y = 540
sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'
sc.cycles.max_bounces = 4
cam = bpy.data.cameras.new('C'); cam.lens = 18; co = bpy.data.objects.new('C', cam); sc.collection.objects.link(co); sc.camera = co
for i, v in enumerate(views):
    p = U2B(v[0]); t = U2B(v[1]); co.location = p
    d = t - p; co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = out.replace('.png', f'_{i}.png'); bpy.ops.render.render(write_still=True)
