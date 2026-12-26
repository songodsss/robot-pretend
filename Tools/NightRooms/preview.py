# 밤 방 미리보기: python3 preview.py <방 이름> <out.png> [샘플] [가로] [u07]
# 벽 · 바닥은 ArtPass 와 같은 팩 판, 숨는 칸 · 선반 · 창살은 게임이 놓는 자리에 대신 세워 둔다.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy; bpy.ops.wm.read_factory_settings(use_empty=True)
from props import *; import rooms
name, out = sys.argv[1:3]; spp = int(sys.argv[3]) if len(sys.argv) > 3 else 16; W = int(sys.argv[4]) if len(sys.argv) > 4 else 960; u07 = 'u07' in sys.argv
fn, WX, D, H = rooms.ROOMS[name]; sc = bpy.context.scene; room(WX, D, H, -1.8); fn(); wm = packset('s', (1, 1, 1), None)
def shelf_pack(m, x, y, L): pack('../Quaternius_Essentials/Prop_Shelves_' + m, (x, y, 0), 90, (.55, L, 2.3), wm)
def closet(p, yaw):
    o = [bx((0, 0, 1.075), (1.1, .75, 2.15), 'PipeGray', .015), bx((0, -.385, 1.08), (1.02, .035, 2.0), 'PipeGray', .008), bx((0, -.405, 1.08), (.015, .01, 2.0), 'Rubber', 0)] + [bx((x, -.415, 1.05), (.03, .03, .18), 'DarkSteel', 0) for x in (-.08, .08)]; at(join(o, 'Closet'), p, yaw)
if name == 'night_belongings': shelf_pack('WideTall', -1.48, 1.72, 2.7); at(locker(), (1.5, 3.05, 0))
if name == 'night_cold': at(locker(), (-1.55, 3.25, 0))
if name == 'night_visiting': closet((1.65, 3.15, 0), 0)
if name == 'night_repair':
    shelf_pack('ThinTall', -3.46, 1.5, 1.8); x0, x1, y0, y1 = 1.075, 3.725, .325, 3.575
    for i in range(9): [bx((x0 + .1 + i * .3, y, 1.5), (.05, .05, 3), 'DarkSteel', 0) for y in (y0, y1)]
    for i in range(11): [bx((x, y0 + .1 + i * .3, 1.5), (.05, .05, 3), 'DarkSteel', 0) for x in (x0, x1)]
    bx((x0 - .15, 2.65, 1.1), (.12, .3, .4), 'DarkSteel', .01); bx((x0 - .22, 2.65, 1.15), (.02, .12, .12), 'CyanGlow', 0); at(join([bx((0, 0, .08), (.3, .2, .16), 'DarkSteel', .01), bx((.08, -.05, .17), (.06, .06, .03), 'CyanGlow', 0)], 'Rec'), (-1.25, 3.4, 0))
if u07:
    b = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath='/mnt/project-files/art/3d/u07/U07.glb'); e = bpy.data.objects.new('u', None); sc.collection.objects.link(e); n = [o for o in bpy.data.objects if o not in b and o != e]
    for o in n:
        if o.parent is None: o.parent = e
    arm = next(o for o in n if o.type == 'ARMATURE')
    for pb in arm.pose.bones:
        if 'UpperArm' in pb.name: X = arm.matrix_world @ pb.matrix; s = 1 if X.translation.x > 0 else -1; q = X.translation.copy(); pb.matrix = arm.matrix_world.inverted() @ Matrix.Translation(q) @ Matrix.Rotation(R(74 * s), 4, 'Y') @ Matrix.Translation(-q) @ X
    e.location = (.1, D * .42, 0); e.rotation_euler = (0, 0, R(18))
def light(k, p, col, w, size=.1, tgt=None, s2=None):
    l = bpy.data.lights.new('L', k); l.energy = w; l.color = col
    if k == 'AREA': l.shape = 'RECTANGLE'; l.size = size; l.size_y = s2 or size
    else: l.shadow_soft_size = size
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = p
    if tgt: o.rotation_euler = (Vector(tgt) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
c = (.8, .93, 1) if name == 'night_cold' else (1, .97, .92); k = WX * D / 13.6; y = D * .55
light('AREA', (0, y, H - .2), c, 60 * k, 1.2, (0, y, 0), .12); light('AREA', (0, -1.2, 2.1), (.9, .95, 1), 26 * k, 1.8, (0, 2, .9)); light('POINT', (.1, y - .4, 1.95), c, 7 * k, .4)
if name == 'night_belongings': light('POINT', (-1.2, 1.93, 1.5), (1, .7, .4), 4, .03)
ambient(.8); w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.7, .73, .76, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .5
sc.render.engine = 'CYCLES'; sc.cycles.samples = spp; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4; sc.render.resolution_x = W; sc.render.resolution_y = W * 9 // 16; sc.view_settings.view_transform = 'ACES 1.3'; sc.view_settings.exposure = .95
P = {'night_belongings': ((.1, -1.25, 1.62), (0, 2.6, 1.2), 20), 'night_cold': ((0, -1.4, 1.62), (0, 3, 1.15), 20), 'night_visiting': ((0, -1.5, 1.62), (0, 2.6, 1.05), 20), 'night_repair': ((-.3, -1.6, 1.7), (-.45, 3, 1.3), 15)}[name]
cam = bpy.data.cameras.new('C'); cam.lens = P[2]; o = bpy.data.objects.new('C', cam); sc.collection.objects.link(o); o.location = P[0]; o.rotation_euler = (Vector(P[1]) - Vector(P[0])).to_track_quat('-Z', 'Y').to_euler(); sc.camera = o; sc.render.filepath = os.path.abspath(out); bpy.ops.render.render(write_still=True)
