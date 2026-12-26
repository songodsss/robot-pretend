# 폐기 물품 칸 미리보기: python3 preview_room1.py <out.png> [샘플] [가로] [main,shelf,u07]
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy; bpy.ops.wm.read_factory_settings(use_empty=True)
from props import *
out = sys.argv[1]; spp = int(sys.argv[2]) if len(sys.argv) > 2 else 24; W = int(sys.argv[3]) if len(sys.argv) > 3 else 960; views = sys.argv[4].split(',') if len(sys.argv) > 4 else ['main']
sc = bpy.context.scene; D, H = 3.4, 2.8; room(4.0, D, H); at(strip(), (.15, 1.55, H - .25))
# 왼쪽 선반
SX = -1.48; L1, L2, L3 = .42, 1.08, 1.74; at(shelf(), (SX, 1.72, 0), 90)
def on(o, y, z, yaw=0, dx=0): return at(o, (SX + dx, y, z + .016), 90 + yaw)
on(suitcase('PipeGray', .5, .36, .2), .7, L1, 4); at(suitcase('Wood', .46, .32, .18), (SX + .03, 1.25, L1 + .02), 84, 0, 9); on(books(['TarpGreen', 'TarpBeige', 'ContainerRed']), 1.55, L1); on(duffel('PipeYellow'), 2.12, L1, 5); on(cloth('PipeGray', .42, .36, .12, 5), 2.74, L1)
on(backpack('PipeYellow', 'Rust'), .62, L2, -8); on(briefcase(), 1.1, L2, 6); on(mug(), 1.4, L2, 40, .13); on(lunchbox(), 1.63, L2, 14, .09); on(folded(['TarpBlue', 'TarpBeige', 'Rust']), 1.93, L2, 6, .0); on(bin_('PipeGray'), 2.32, L2); at(cap(), (SX + .02, 2.32, L2 + .2), 60); on(backpack('Grate', 'Rust'), 2.76, L2, 7)
on(radio(), .62, L3, 12); on(duffel('Rust'), 1.17, L3, -4); on(books(['ContainerRed', 'ContainerBlue', 'TarpBeige', 'TarpGreen', 'Wood']), 1.6, L3); on(carton(.4, .34, .28), 2.08, L3, 10); on(suitcase('TarpBeige', .5, .34, .2, 'Rust'), 2.66, L3, 3); at(lamp(), (SX + .14, 1.63, L3 - .015))
# 안쪽 벽: 기운 옷걸이 봉
T = 7.0; q = at(rail(), (-.2, 2.9, 1.86), 0, 0, T); rz = lambda x: 1.86 - (x + .14) * math.tan(R(T))
for c, L, x, y, r in (('ContainerBlue', .8, -.74, -14, 0), ('PipeGray', 1.0, .0, 10, 3), ('TarpBeige', 1.04, .42, 54, -3), ('Grate', .8, .7, 62, 4)): at(coat(c, L), (x - .06, 2.88, rz(x) - .02), y, 0, r)
at(cloth('Rust', .85, .55, .17, 3), (-.42, 2.55, 0), 20); at(cloth('PipeGray', .55, .45, .13, 6), (.12, 2.86, 0), -15)
for a, x, y, z, yaw, roll in ((('Wood', 'Rubber', 1), -.98, 2.72, 0, 18, 0), (('Wood', 'Rubber', 1), -.88, 2.36, .05, 75, 90), (('Rust',), .34, 2.55, 0, -14, 0), (('Rust',), .49, 2.6, 0, 8, 0), (('TarpBlue', 'OffWhite', 0, 'OffWhite'), -.02, 2.2, .054, 130, -90), (('TarpBlue', 'OffWhite', 0, 'OffWhite'), .28, 2.12, 0, -48, 0), (('DarkSteel',), .78, 2.75, .054, 30, 90)): at(shoe(*a), (x, y, z), yaw, 0, roll)
at(locker(), (1.32, 2.86, 0))
# 오른쪽 벽: 투입구와 넘친 더미
at(chute(), (1.8, 1.4, 0), -90); at(reader(), (1.74, .5, 1.42), -90)
at(suitcase('DarkSteel', .56, .38, .2, 'PipeGray'), (1.62, 1.78, .1), -72, -86); at(duffel('ContainerYellow'), (1.5, 1.05, 0), -65); at(briefcase('Rust'), (1.33, 1.68, .1), -35, -74); at(backpack('TarpGreen', 'Rust'), (1.52, 1.42, .2), -80, -26, 8)
at(open_case(), (.86, 1.98, 0), -26); at(carton(), (1.5, .55, 0), 24); at(umbrella('ContainerRed'), (1.42, .5, .02), 20, -14, 10); at(umbrella('ContainerBlue'), (1.58, .6, .02), 100, 9, 10); at(umbrella('DarkSteel'), (.42, 1.02, .043), 62, 90)
at(shoe('TarpBlue', 'OffWhite', 0, 'OffWhite'), (1.0, 1.1, .054), -120, 0, 90); at(bin_(), (-.92, 1.05, 0), 72); at(cloth('TarpBeige', .32, .28, .22, 7), (-.92, 1.05, .05), 30); at(thermos(), (-.42, 1.2, .043), 25, 90); at(drain(), (.05, 1.5, 0), 0)
for i, (x, y, a) in enumerate(((-.55, .7, 20), (-.3, 1.7, 70), (.55, 1.5, 130), (-.62, 1.95, 200), (.6, .7, 260), (-.1, .5, 300))): at(paper(.13 if i % 3 else .09), (x, y, .004 + .001 * i), a)
bar([(.95, 1.0, H), (.95, 1.0, 2.5), (.9, 1.06, 2.3), (.98, 1.1, 2.12)], .022, 'Rubber'); bar([(1.05, 1.1, H), (1.05, 1.1, 2.48), (1.1, 1.05, 2.36)], .014, 'ContainerRed')
if 'u07' in views:
    b = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath='/mnt/project-files/art/3d/u07/U07.glb'); n = [o for o in bpy.data.objects if o not in b]; e = bpy.data.objects.new('u', None); sc.collection.objects.link(e)
    for o in n:
        if o.parent is None: o.parent = e
    arm = [o for o in n if o.type == 'ARMATURE']
    if arm:
        for pb in arm[0].pose.bones:
            if 'UpperArm' in pb.name:
                Mx = arm[0].matrix_world @ pb.matrix; s = 1 if Mx.translation.x > 0 else -1; piv = Mx.translation.copy(); pb.matrix = arm[0].matrix_world.inverted() @ Matrix.Translation(piv) @ Matrix.Rotation(R(74 * s), 4, 'Y') @ Matrix.Translation(-piv) @ Mx
    e.location = (.2, 1.35, 0); e.rotation_euler = (0, 0, R(18))
def light(k, p, col, w, size=.1, tgt=None, s2=None):
    l = bpy.data.lights.new('L', k); l.energy = w; l.color = col
    if k == 'AREA': l.shape = 'RECTANGLE'; l.size = size; l.size_y = s2 or size
    else: l.shadow_soft_size = size
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = p
    if tgt: o.rotation_euler = (Vector(tgt) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
light('AREA', (.15, 1.55, H - .34), (.97, .98, 1), 60, 1.2, (.15, 1.55, 0), .12); light('AREA', (.1, -1.2, 2.1), (.9, .95, 1), 26, 1.8, (0, 2, .9)); light('POINT', (.2, 1.3, 1.95), (1, .98, .95), 7, .4); light('POINT', (SX + .25, 1.63, L3 - .2), (1, .7, .4), 4, .03); light('POINT', (1.7, .5, 1.48), (.25, .9, 1), .8, .06)
ambient(float(os.environ.get('AMB', '.8'))); w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.7, .73, .76, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .5
sc.render.engine = 'CYCLES'; sc.cycles.samples = spp; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4; sc.render.resolution_x = W; sc.render.resolution_y = W * 9 // 16; sc.view_settings.view_transform = os.environ.get('VT', 'ACES 1.3'); sc.view_settings.exposure = .95
V = {'main': ((.12, -1.25, 1.62), (.02, 2.6, 1.2), 20), 'u07': ((.12, -1.25, 1.62), (.02, 2.6, 1.2), 20), 'shelf': ((-.35, .95, 1.5), (-1.5, 1.75, 1.15), 26)}
for k in views:
    p, t, f = V[k]; c = bpy.data.cameras.new('C'); c.lens = f; c.clip_start = .02; o = bpy.data.objects.new('C', c); sc.collection.objects.link(o); o.location = p; o.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = o; sc.render.filepath = out.replace('.png', '_%s.png' % k); bpy.ops.render.render(write_still=True)
