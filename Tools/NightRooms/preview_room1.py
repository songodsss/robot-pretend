# 폐기 물품 칸 미리보기: python3 preview_room1.py out.png [샘플] [가로]
import sys, os, math; sys.path[:0] = [os.path.dirname(os.path.abspath(__file__))]
import bpy; bpy.ops.wm.read_factory_settings(use_empty=True)
from props import *
R = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '../..')) + '/Assets/RobotPretend/Art/Packs/'
Q = R + 'Quaternius_SciFi/'; T = Q + 'Textures/'
out = sys.argv[1]; spp = int(sys.argv[2]) if len(sys.argv) > 2 else 48; W = int(sys.argv[3]) if len(sys.argv) > 3 else 960
sc = bpy.context.scene
def tex(name, base, nrm, tint, rough, metal):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(T + base, check_existing=True); x = nt.nodes.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = 1; x.inputs[7].default_value = (*tint, 1)
    nt.links.new(t.outputs[0], x.inputs[6]); nt.links.new(x.outputs[2], b.inputs['Base Color'])
    n = nt.nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(T + nrm, check_existing=True); n.image.colorspace_settings.name = 'Non-Color'; nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(n.outputs[0], nm.inputs[1]); nt.links.new(nm.outputs[0], b.inputs['Normal']); return m
CLEAR = bpy.data.materials.new('clear'); CLEAR.use_nodes = True; CLEAR.node_tree.nodes['Principled BSDF'].inputs['Alpha'].default_value = 0
def packmats(tint, key):
    s = lambda t: tuple(a * b for a, b in zip(t, tint))
    return {'MI_Trim_01': tex(key + '1', 'T_Trim_01_BaseColor.png', 'T_Trim_01_Normal.png', s((.93, .91, .86)), .5, .25), 'MI_Trim_02': tex(key + '2', 'T_Trim_02_BaseColor.png', 'T_Trim_02_Normal.png', s((.93, .91, .86)), .55, .15),
            'Trim_03': tex(key + '3', 'T_Trim_03_BaseColor.png', 'T_Trim_03_Normal.png', s((.55, .56, .58)), .5, .4), 'Decal': CLEAR, 'M_Light': mat('packlight', (.95, .93, .85), emit=5)}
def pack(path, c, yaw, fit=None, sc3=(1, 1, 1), mats=None, anchor='bottom'):
    """c = 바운딩 박스 바닥(또는 top: 위) 가운데. fit = 돌린 뒤 크기."""
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=path); new = [o for o in bpy.data.objects if o not in before]; ms = [o for o in new if o.type == 'MESH']
    for o in ms:
        for s in o.material_slots:
            for k, v in mats.items():
                if s.material and k in s.material.name: s.material = v; break
    bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in ms]; bpy.context.view_layer.objects.active = ms[0]
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    if len(ms) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; bpy.ops.object.transform_apply()
    o.data.transform(Matrix.Rotation(math.radians(yaw), 4, 'Z') @ Matrix.Diagonal((*sc3, 1)))
    bb = lambda: ([min(v.co[i] for v in o.data.vertices) for i in range(3)], [max(v.co[i] for v in o.data.vertices) for i in range(3)])
    if fit: a, b = bb(); o.data.transform(Matrix.Diagonal([(fit[i] / max(1e-4, b[i] - a[i])) if fit[i] else 1 for i in range(3)] + [1]))
    a, b = bb(); o.location = (c[0] - (a[0] + b[0]) / 2, c[1] - (a[1] + b[1]) / 2, c[2] - (a[2] if anchor == 'bottom' else b[2])); return o
# ---- 방 껍데기: 게임의 자동 꾸미기(ArtPass)와 같은 팩 벽 · 바닥 · 천장
WX, D, H = 4.0, 3.4, 2.8
wm = packmats((1, 1, 1), 'w'); cm = packmats((.32, .33, .36), 'c')
wall = Q + 'Walls/WallBand_Straight.fbx'
pack(wall, (-WX / 2 + .06, D / 2, 0), 0, (.2, D, H), mats=wm); pack(wall, (WX / 2 - .06, D / 2, 0), 180, (.2, D, H), mats=wm); pack(wall, (0, D - .06, 0), -90, (WX, .2, H), mats=wm)
pack(Q + 'Platforms/Platform_Metal.fbx', (0, D / 2 - .5, 0), 0, (WX, D + 1.4, 0), mats=wm); pack(Q + 'Platforms/Platform_DarkPlates.fbx', (0, D / 2, H), 0, (WX, D, 0), mats=cm)
bx((0, -.6, 1.4), (6, .05, 3), STEEL()); bx((-2.0, D / 2, .2), (.42, D, .4), STEEL(), .01) ; bx((2.0, D / 2, .2), (.42, D, .4), STEEL(), .01); bx((0, D, .2), (WX, .42, .4), STEEL(), .01)
pack(Q + 'Props/Prop_Light_Wide.fbx', (.35, 1.75, H - .02), 0, None, (.5, .7, .7), mats=wm, anchor='top')
pack(Q + 'Props/Prop_Vent_Wide.fbx', (1.72, 2.0, 2.3), 90, (.08, .8, .35), mats=wm) if False else None
for x, r in ((-1.25, .05), (-1.1, .03), (1.45, .06)): tube([(x, .0, H - .13), (x, D - .1, H - .13)], r, GREY() if r > .04 else STEEL(), 14); [bx((x, y, H - .1), (r * 2 + .06, .05, .16), STEEL(), .006) for y in (.5, 1.6, 2.8)]
# ---- 왼쪽 선반: 분류가 끝난 물건
SX = -1.52; at(shelf(2.7, .5), (SX, 1.72, 0), 90)
def on(ob, y, z, yaw=0, dx=0): return at(ob, (SX + dx, y, z + .016), 90 + yaw)
L1, L2, L3 = .42, 1.08, 1.74
on(suitcase((.09, .17, .2), .5, .36, .2, 1), .72, L1, 4); at(suitcase((.30, .16, .06), .46, .32, .18, 2), (SX + .03, 1.28, L1 + .02), 84, 0, 13); on(duffel((.10, .13, .07), 5), 2.0, L1, 6); on(heap((.2,.2,.2), .5, .4, .14, 12), 2.7, L1)
on(backpack((.17, .19, .10), 'BackpackOlive'), .62, L2, -8); on(briefcase(), 1.1, L2, 6); on(lunchbox(), 1.62, L2, 14, .08); on(bin_((.16, .18, .2)), 2.2, L2); on(backpack((.07, .12, .2), 'BackpackBlue', 9), 2.72, L2, 7)
on(bin_((.16, .18, .2)), .62, L3); on(duffel((.22, .07, .05), 8), 1.3, L3, -4); on(carton(.4, .34, .28), 2.02, L3, 12); on(suitcase((.24, .21, .15), .5, .34, .2, 3), 2.62, L3, 3)
at(cap(), (SX + .02, 2.2, L2 + .25), 60); at(lamp(), (SX + .12, 1.62, L3 - .03), 0)
# ---- 안쪽 벽: 한쪽이 빠져 기운 옷걸이 봉, 쏠린 외투들, 흩어진 신발
RY, TILT = 2.92, 7.0; Lr = rail(2.15); at(Lr, (-.12, RY, 1.84)); Lr.rotation_euler = (0, math.radians(TILT), 0)
rz = lambda x: 1.84 - (x + .12) * math.tan(math.radians(TILT))
coats = [((.09, .12, .16), .8, 'CoatNavy', -.72, -16), ((.17, .17, .18), .98, 'CoatGrey', .02, 12), ((.30, .21, .11), 1.02, 'CoatCamel', .4, 52), ((.11, .14, .09), .78, 'CoatOlive', .66, 60)]
for i, (c, L, n, x, yaw) in enumerate(coats): at(coat(c, L, n, i * 1.7), (x, RY - .02 * (i % 2), rz(x) - .012), yaw, 0, (0, 4, -3, 5)[i])
at(heap((.27, .08, .05), .85, .55, .2, 3, 'FallenCoat'), (-.45, 2.55, 0), 20); at(heap((.12, .14, .16), .6, .5, .15, 6), (.1, 2.85, 0), -15)
T_, B_, S_, K_ = [dict(col=c, sole=s, boot=b, toe=t, name=n) for c, b, t, n, s in (((.30, .15, .045), 1, None, 'BootTan', (.05, .035, .025)), ((.07, .03, .018), 0, None, 'ShoeBrown', (.03, .02, .02)), ((.10, .16, .25), 0, (.7, .68, .6), 'SneakerBlue', (.65, .62, .55)), ((.025, .024, .026), 0, None, 'ShoeBlack', (.02, .02, .02)))]
for kw, x, y, z, yaw, roll in ((T_, -1.0, 2.72, 0, 18, 0), (T_, -.86, 2.42, .055, 75, 84), (B_, .33, 2.62, 0, -14, 0), (B_, .47, 2.66, 0, 6, 0), (S_, -.02, 2.3, .045, 130, -82), (S_, .3, 2.2, 0, -48, 0), (K_, .78, 2.72, .045, 30, 80), (K_, .66, 2.36, 0, 160, 0)): at(shoe(**kw), (x, y, z), yaw, 0, roll)
pack(R + 'Quaternius_Essentials/Prop_Locker.fbx', (1.4, 2.93, 0), 0, (.8, .5, 2.0), mats=wm)
# ---- 오른쪽 벽: 물건이 떨어지던 투입구와 넘친 더미
at(chute(), (1.84, 1.35, 0), -90)
at(suitcase((.10, .10, .11), .56, .38, .2, 4), (1.42, 1.72, .1), -72, -84); at(duffel((.24, .18, .09), 11), (1.45, 1.05, .0), -65); at(briefcase((.05, .035, .03)), (1.25, 1.62, .21), -40, -78); at(backpack((.25, .07, .05), 'BackpackRed', 13), (1.42, 1.34, .24), -80, -28, 8)
at(heap((.33, .30, .24), .7, .5, .16, 9), (1.2, 1.2, 0), 40); at(open_case((.20, .11, .05)), (.88, 1.92, 0), -28)
at(carton(), (1.5, .55, 0), 24); at(umbrella((.32, .035, .03), 0), (1.42, .5, .06), 20, -14, 10); at(umbrella((.04, .10, .22), 1), (1.55, .6, .05), 100, 10, 14); at(umbrella((.03, .03, .033), 2), (.55, 1.12, .04), 62, 90)
at(shoe((.10, .16, .25), (.65, .62, .55), 0, toe=(.7, .68, .6), name='SneakerBlue'), (1.0, .92, .045), -120, 0, 80)
# ---- 버려진 티: 넘어진 바구니, 종이, 거미줄, 때, 늘어진 전선
at(bin_(), (-.86, 1.5, .2), -62, 0, 90); at(carton(.36, .3, .26), (-1.0, .32, .13), 15, 0, 90); at(thermos(), (-.5, 1.42, .04), 25, 90)
for i, (x, y, a) in enumerate(((-.55, .85, 20), (-.3, 1.05, 70), (.15, 1.55, 130), (-.6, 1.75, 200), (.5, .75, 260), (-.12, .5, 300), (.75, 1.4, 15), (-.35, 1.95, 95))): at(paper(i, .13 if i % 3 else .08), (x, y, .006), a)
cobweb((-1.85, 3.2, 2.72), (1, 0, 0), (0, 0, -1), (0, -.5, 0), .55, 1); cobweb((1.84, 3.2, 2.72), (-1, 0, 0), (0, -1, 0), (0, 0, -.8), .5, 2); cobweb((-1.72, .42, 2.2), (0, 1, 0), (0, 0, -1), (.5, 0, 0), .42, 3); cobweb((1.0, 2.68, 1.98), (-1, 0, .25), (0, 0, -1), (0, -.2, 0), .32, 4)
grime((0, 1.6, .012), 3.7, 3.6, scale=1.6, lo=.42, hi=.7, a=.75); grime((0, 1.6, .014), 3.7, 3.6, col=(.20, .165, .12), scale=3.2, lo=.44, hi=.66, a=.6)
grime((.1, 3.195, 1.6), 3.6, 2.3, (90, 0, 0), (.045, .026, .013), 1.6, .46, .7, .85, (3.2, .35, 1), True); grime((1.835, 1.7, 1.6), 3.2, 2.3, (90, 0, -90), (.045, .026, .013), 1.6, .46, .7, .8, (3.2, .35, 1), True)
tube([(.9, 1.2, 2.72), (.86, 1.26, 2.3), (.95, 1.35, 1.98), (1.12, 1.4, 2.06)], .011, RUB()); tube([(.94, 1.2, 2.72), (1.0, 1.15, 2.42), (.95, 1.1, 2.24)], .007, mat('redwire', (.3, .03, .02), .5))
# ---- 빛
def light(kind, p, col, w, size=.1, tgt=None, spot=None, s2=None):
    l = bpy.data.lights.new('L', kind); l.energy = w; l.color = col
    if kind == 'AREA': l.size = size; l.shape = 'RECTANGLE'; l.size_y = s2 or size
    else: l.shadow_soft_size = size
    if spot: l.spot_size = math.radians(spot); l.spot_blend = .7
    o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = p
    if tgt: o.rotation_euler = (Vector(tgt) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
light('AREA', (.35, 1.75, H - .16), (.90, .95, 1), 60, 1.2, (.35, 1.75, 0), s2=.2)
light('POINT', (SX + .2, 1.62, L3 - .2), (1, .6, .27), 7, .03); light('SPOT', (.1, 1.7, 2.6), (1, .82, .58), 70, .08, (-.15, 2.95, .8), 75)
light('POINT', (1.5, 1.35, 1.1), (1, .4, .15), 1.2, .05); light('AREA', (0, -.3, 2.0), (.55, .72, 1), 9, 1.4, (0, 2, .8))
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.5, .55, .62, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .22
sc.render.engine = 'CYCLES'; sc.cycles.samples = spp; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 5; sc.render.resolution_x = W; sc.render.resolution_y = W * 9 // 16
sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'; sc.view_settings.exposure = .75
V = {'main': ((.35, -.35, 1.58), (-.12, 2.6, 1.05), 18), 'shelf': ((-.35, .95, 1.5), (-1.5, 1.75, 1.15), 26), 'coats': ((.45, .9, 1.35), (-.25, 2.95, .85), 24)}
for k in (sys.argv[4].split(',') if len(sys.argv) > 4 else ['main']):
    p, t, f = V[k]; cam = bpy.data.cameras.new('C'); cam.lens = f; cam.clip_start = .02; c = bpy.data.objects.new('C', cam); sc.collection.objects.link(c); c.location = p; c.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = c
    sc.render.filepath = out.replace('.png', '_%s.png' % k); bpy.ops.render.render(write_still=True)
