# 밤 방 물건 (Blender 파이썬). U-07 · 공장 조각과 같은 규칙으로 만든다.
#  - 모양: 모서리를 한 번만 깎은 상자, 각기둥. 둥근 면 · 곡선 없음
#  - 재질: RoomLayoutBuilder.CreateMaterials 의 색 이름을 쓰되 U-07 원본 그림처럼 바래고 벗겨진 칠
# 좌표: x 옆, y 안쪽, z 위, 1 = 1 m. 물건은 앞이 -y를 본다.
import bpy, bmesh, math
from mathutils import Vector, Matrix
R = math.radians
# 이름: (sRGB, 매끈함, 금속) — 유니티 값 그대로
UNITY = {'Concrete': (.56, .56, .55, .1, 0), 'ConcreteDark': (.30, .31, .33, .1, 0), 'OffWhite': (.84, .82, .76, .2, 0), 'DarkSteel': (.22, .24, .27, .45, .6), 'Grate': (.33, .35, .38, .4, .5), 'PipeGray': (.58, .61, .65, .45, .4),
         'PipeYellow': (.52, .44, .28, .35, .35), 'Rust': (.48, .27, .17, .2, .3), 'Wood': (.62, .45, .28, .15, 0), 'Rubber': (.07, .07, .08, .1, 0), 'ContainerRed': (.62, .22, .18, .3, .3), 'ContainerYellow': (.56, .46, .28, .25, .3), 'ContainerBlue': (.24, .32, .46, .3, .3),
         'TarpGreen': (.36, .48, .34, .05, 0), 'TarpBlue': (.30, .42, .56, .05, 0), 'TarpBeige': (.78, .72, .58, .05, 0), 'U07_Mustard': (.865, .715, .35, .25, 0)}
GLOW = {'LightPanel': (.95, .97, 1, 5), 'CyanGlow': (.2, .92, 1, 2.4), 'BulbGlow': (1, .82, .5, 6)}
MATS = {}
CLOTH = {'TarpGreen', 'TarpBlue', 'TarpBeige', 'Concrete', 'ConcreteDark', 'Wood', 'Rubber'}
def M(n):
    """U-07 원본 그림의 재질: 무광 칠 + 모서리의 벗겨진 자국 + 드문 긁힘 + 구석의 때. (텍스처로 구울 수 있는 노드만)"""
    if n in MATS: return MATS[n]
    m = bpy.data.materials.new(n); m.use_nodes = True; nt = m.node_tree; bs = nt.nodes['Principled BSDF']; lin = lambda c: tuple(a ** 2.2 for a in c)
    if n in GLOW:
        c = GLOW[n]; bs.inputs['Base Color'].default_value = (*lin(c[:3]), 1); bs.inputs['Emission Color'].default_value = (*lin(c[:3]), 1); bs.inputs['Emission Strength'].default_value = c[3]; MATS[n] = m; return m
    c = UNITY[n]; g = .3 * c[0] + .59 * c[1] + .11 * c[2]; sat = 1 if n == 'U07_Mustard' else .6 if n == 'OffWhite' else .66   # 바랜 색
    col = lin([max(.02, (g + (a - g) * sat) * k * .93) for a, k in zip(c, (1.03, 1, .93))]); bs.inputs['Roughness'].default_value = max(.55, 1 - c[3]); bs.inputs['Metallic'].default_value = c[4] * .35
    N, L = nt.nodes.new, nt.links.new; geo = N('ShaderNodeNewGeometry')
    def rng(x, a, b, lo=0, hi=1): r = N('ShaderNodeMapRange'); L(x, r.inputs[0]); [setattr(r.inputs[k + 1], 'default_value', q) for k, q in enumerate((a, b, lo, hi))]; return r.outputs[0]
    def mul(a, b): q = N('ShaderNodeMath'); q.operation = 'MULTIPLY'; L(a, q.inputs[0]); (setattr(q.inputs[1], 'default_value', b) if isinstance(b, (int, float)) else L(b, q.inputs[1])); return q.outputs[0]
    def noise(sc, det=3, st=(1, 1, 1)): p = N('ShaderNodeMapping'); p.inputs['Scale'].default_value = st; L(geo.outputs['Position'], p.inputs[0]); q = N('ShaderNodeTexNoise'); q.inputs['Scale'].default_value = sc; q.inputs['Detail'].default_value = det; L(p.outputs[0], q.inputs['Vector']); return q.outputs[0]
    def blend(f, a, b): q = N('ShaderNodeMix'); q.data_type = 'RGBA'; L(f, q.inputs[0]); (setattr(q.inputs[6], 'default_value', (*a, 1)) if isinstance(a, tuple) else L(a, q.inputs[6])); q.inputs[7].default_value = (*b, 1); return q.outputs[2]
    out = blend(rng(noise(2.6, 4), .42, .62, 0, .5), tuple(col), tuple(a * .74 for a in col))                      # 넓고 옅은 바램
    out = blend(mul(rng(noise(9, 6, (1, 1, .3)), .57, .61), .5), out, tuple(a * .55 + b for a, b in zip(col, (.022, .013, .006))))   # 흘러내린 때
    ao = N('ShaderNodeAmbientOcclusion'); ao.samples = 8; ao.inputs['Distance'].default_value = .09; out = blend(rng(ao.outputs['AO'], .85, .3, 0, .7), out, (.022, .018, .014))
    bv = N('ShaderNodeBevel'); bv.inputs['Radius'].default_value = .007; bv.samples = 6; dot = N('ShaderNodeVectorMath'); dot.operation = 'DOT_PRODUCT'; L(bv.outputs[0], dot.inputs[0]); L(geo.outputs['Normal'], dot.inputs[1])
    chip = tuple(min(.75, a * 1.25 + (.05 if n in CLOTH else .16)) for a in col); amt = .45 if n in CLOTH else .85
    out = blend(mul(mul(rng(dot.outputs['Value'], .995, .965), rng(noise(16, 4), .46, .53)), amt), out, chip)
    if n not in CLOTH: out = blend(mul(rng(noise(30, 2, (.25, 1, 1)), .7, .72), .6), out, chip)                     # 긁힘
    sp = N('ShaderNodeSeparateXYZ'); L(geo.outputs['Normal'], sp.inputs[0]); out = blend(mul(rng(sp.outputs[2], .5, .95), rng(noise(5, 4), .42, .6, .08, .55)), out, (.20, .175, .135))   # 먼지
    L(out, bs.inputs['Base Color']); MATS[n] = m; return m
def mesh(v, f, m):
    me = bpy.data.meshes.new('m'); me.from_pydata([tuple(p) for p in v], [], f); me.update(); b = bmesh.new(); b.from_mesh(me); bmesh.ops.recalc_face_normals(b, faces=b.faces); b.to_mesh(me); b.free()
    o = bpy.data.objects.new('p', me); bpy.context.scene.collection.objects.link(o); me.materials.append(M(m)); return o
def bx(c, s, m, ch=None, rot=(0, 0, 0), top=(1, 1), shift=(0, 0)):
    """깎은 상자. ch = 깎는 폭(없으면 가장 짧은 변의 14%), top = 윗면 비율, shift = 윗면 밀기."""
    hx, hy, hz = s[0] / 2, s[1] / 2, s[2] / 2; v = [(x * (top[0] if z > 0 else 1) + (shift[0] if z > 0 else 0), y * (top[1] if z > 0 else 1) + (shift[1] if z > 0 else 0), z) for x in (-hx, hx) for y in (-hy, hy) for z in (-hz, hz)]
    o = mesh(v, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], m); w = min(s) * .14 if ch is None else ch
    if w > 0: b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.bevel(b, geom=list(b.edges), offset=min(w, min(s) * .45), segments=1, profile=.5, affect='EDGES', clamp_overlap=True); b.to_mesh(o.data); b.free()
    o.data.transform(Matrix.Translation(c) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')); return o
def prism(prof, m, n=6, c=(0, 0, 0), rot=(0, 0, 0)):
    """각기둥 쌓기: prof = [(반지름, 높이)...]"""
    v = [(r * math.cos(2 * math.pi * (k + .5) / n), r * math.sin(2 * math.pi * (k + .5) / n), z) for r, z in prof for k in range(n)]; f = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(prof) - 1) for k in range(n)]
    o = mesh(v, f + [tuple(range(n)), tuple((len(prof) - 1) * n + k for k in range(n))], m); o.data.transform(Matrix.Translation(c) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')); return o
def bar(pts, w, m, h=None):
    """꺾인 각목: 점마다 각지게 꺾인다."""
    h = h or w; P = [Vector(p) for p in pts]; v = []; n = len(P); ref = Vector((1, 0, 0)) if all(abs((P[i + 1] - P[i]).normalized().x) < .5 for i in range(n - 1)) else Vector((0, 1, 0))
    if all(abs((P[i + 1] - P[i]).normalized().dot(ref)) > .9 for i in range(n - 1)): ref = Vector((0, 0, 1))
    for i in range(n):
        a = (P[i] - P[i - 1]).normalized() if i else (P[1] - P[0]).normalized(); b = (P[i + 1] - P[i]).normalized() if i < n - 1 else a; t = (a + b).normalized(); k = 1 / max(.5, t.dot(a)); s = t.cross(ref).normalized(); u = s.cross(t).normalized()
        for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1)): v.append(P[i] + s * x * h / 2 * k + u * y * w / 2)
    f = [(i * 4 + k, i * 4 + (k + 1) % 4, (i + 1) * 4 + (k + 1) % 4, (i + 1) * 4 + k) for i in range(n - 1) for k in range(4)]; return mesh(v, f + [(0, 1, 2, 3), tuple(4 * (n - 1) + k for k in range(4))], m)
def join(obs, name):
    bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in obs]; bpy.context.view_layer.objects.active = obs[0]; bpy.ops.object.join(); obs[0].name = name; return obs[0]
def at(o, p, yaw=0, pitch=0, roll=0): o.location = p; o.rotation_euler = (R(pitch), R(roll), R(yaw)); return o
def tag(x, y, z): return [bx((x, y - .008, z - .05), (.07, .008, .11), 'U07_Mustard', .002), bx((x, y - .0135, z - .035), (.045, .004, .018), 'OffWhite', 0), bx((x, y - .0135, z - .07), (.045, .004, .022), 'DarkSteel', 0), bar([(x, y, z + .05), (x, y - .006, z)], .006, 'Rubber')]

# ------------------------------------------------------------ 사람들의 물건
def backpack(c='TarpGreen', d='Rust'):
    o = [bx((0, 0, .22), (.34, .2, .42), c, .04, top=(.86, .9)), bx((0, -.125, .14), (.25, .08, .2), c, .025), bx((0, -.03, .43), (.32, .24, .1), c, .03)]
    o += [bx((s * .195, 0, .12), (.07, .13, .17), c, .02) for s in (-1, 1)]
    for s in (-.085, .085): o += [bar([(s, -.153, .4), (s, -.17, .33), (s, -.17, .2)], .035, d, .012), bx((s, -.18, .23), (.045, .016, .035), 'PipeYellow', .004), bar([(s, .1, .42), (s * 1.2, .17, .33), (s * 1.3, .17, .14), (s * 1.4, .09, .06)], .045, d, .016)]
    return join(o + [bar([(-.05, .03, .47), (-.05, .03, .53), (.05, .03, .53), (.05, .03, .47)], .022, d)] + tag(.13, -.155, .4), 'Backpack')
def briefcase(c='Rust', d='DarkSteel'):
    o = [bx((0, 0, .15), (.44, .14, .3), c, .022), bx((0, -.066, .215), (.446, .03, .175), c, .01), bx((0, -.086, .125), (.07, .02, .055), 'PipeYellow', .006)] + [bx((s * .14, -.082, .16), (.035, .016, .26), d, .004) for s in (-1, 1)]
    return join(o + [bar([(-.08, 0, .295), (-.08, 0, .36), (.08, 0, .36), (.08, 0, .295)], .026, d)] + tag(.075, -.082, .28), 'Briefcase')
def duffel(c='ContainerRed', d='Rubber'):
    o = [prism([(.13, -.31), (.165, -.27), (.165, .27), (.13, .31)], c, 8, (0, 0, .153), (0, R(90), 0))] + [prism([(.17, s - .02), (.17, s + .02)], d, 8, (0, 0, .153), (0, R(90), 0)) for s in (-.14, .14)]
    o += [bar([(-.14, y, .3), (-.1, y * .7, .39), (.1, y * .7, .39), (.14, y, .3)], .022, d) for y in (-.06, .06)]; return join(o + [bx((0, 0, .309), (.5, .02, .012), 'PipeYellow', .002)] + tag(.22, -.158, .2), 'Duffel')
def suitcase(c='ContainerBlue', w=.52, h=.36, d=.18, t='DarkSteel'):
    o = [bx((0, 0, h / 2), (w, d, h), c, .028), bx((0, 0, h / 2), (w + .012, .016, h + .012), t, .003)] + [bx((s * w * .25, 0, h / 2), (.04, d + .014, h + .014), t, .006) for s in (-1, 1)]
    o += [bx((x * (w / 2 - .03), y * (d / 2 - .025), .03 if z == 0 else h - .03), (.075, .065, .075), t, .018) for x in (-1, 1) for y in (-1, 1) for z in (0, 1)]
    return join(o + [bar([(-.07, 0, h), (-.07, 0, h + .05), (.07, 0, h + .05), (.07, 0, h)], .024, t)] + tag(.0, -d / 2 - .004, h - .08), 'Suitcase')
def lunchbox():
    o = [bx((0, 0, .055), (.26, .17, .11), 'TarpBlue', .016), bx((0, 0, .13), (.27, .18, .04), 'OffWhite', .012), bx((0, -.093, .115), (.045, .014, .055), 'PipeYellow', .004), bar([(-.09, 0, .145), (-.09, 0, .2), (.09, 0, .2), (.09, 0, .145)], .016, 'DarkSteel'), bx((.075, -.098, .095), (.095, .004, .1), 'TarpBeige', 0, (0, R(6), 0))]
    return join(o + [bx((.07, -.1015, .125 - k * .02), (.06 - .02 * (k == 3), .002, .006), 'DarkSteel', 0, (0, R(6), 0)) for k in range(4)], 'LunchBox')
def thermos(): return join([prism([(.036, 0), (.043, .01), (.043, .19), (.032, .215)], 'ContainerRed', 8), prism([(.034, .21), (.034, .28), (.026, .29)], 'PipeGray', 8)], 'Thermos')
def shoe(c='Rust', sole='Rubber', boot=0, toe=None):
    o = [bx((0, 0, .015), (.108, .3, .03), sole, .008), bx((0, -.075, .06), (.098, .14, .07), c, .02, top=(.85, .75), shift=(0, .015)), bx((0, .06, .08), (.09, .16, .11), c, .016, top=(.86, .9)), bx((0, -.128, .045), (.1, .045, .045), toe or c, .014)]
    o += [bx((0, .07, .185), (.09, .125, .13), c, .014), bx((0, .07, .25), (.102, .137, .025), c, .007), bx((0, .07, .2635), (.06, .09, .004), 'Rubber', 0)] if boot else [bx((0, .07, .137), (.055, .1, .006), 'Rubber', 0)]
    return join(o + [bx((0, -.045 + k * .024 if not boot else -.008 + k * .002, .104 + k * (.012 if not boot else .034)), (.062, .012, .01), 'OffWhite', 0) for k in range(4 if boot else 3)], 'Shoe')
def umbrella(c='ContainerRed'):
    return join([prism([(.006, 0), (.008, .08)], 'PipeGray', 4), prism([(.012, .06), (.036, .3), (.042, .55), (.02, .68)], c, 6), prism([(.036, .57), (.036, .6)], 'Rubber', 6), prism([(.009, .66), (.009, .82)], 'PipeGray', 4), bar([(0, 0, .8), (0, 0, .93), (.03, 0, .96), (.075, 0, .96), (.1, 0, .93), (.1, 0, .88)], .026, 'Wood')], 'Umbrella')
def coat(c='ContainerBlue', L=.95, d='DarkSteel'):
    """옷걸이에 걸린 겉옷: U-07 몸통처럼 깎은 상자 몇 개. 원점 = 봉."""
    o = [bx((0, 0, -.19), (.43, .15, .14), c, .03, top=(.45, .7)), bx((0, 0, -.25 - .19), (.44, .17, .42), c, .03, top=(.98, .95))]
    h = L - .38; o.append(bx((0, 0, -.63 - h / 2), (.5, .2, h), c, .022, top=(.84, .84)))
    for s in (-1, 1):
        o += [bx((s * .255, 0, -.37), (.12, .14, .36), c, .026, (0, R(s * -7), 0)), bx((s * .29, -.03, -.66), (.112, .125, .28), c, .022, (R(-8), R(s * -2), 0)), bx((s * .293, -.05, -.8), (.124, .138, .05), d, .01, (R(-8), 0, 0))]
        o += [bx((s * .055, -.092, -.25), (.075, .026, .19), d, .008, (0, R(s * 20), 0)), bx((s * .135, -.106, -.75), (.13, .024, .035), d, .006)]
    o += [bx((.0, -.1, -.42 - L * .3), (.035, .02, L * .72), d, .004)] + [bx((.045, -.1 - .004 * k, -.4 - k * .14), (.026, .016, .026), 'PipeYellow', .005) for k in range(4)]
    return join(o + [bar([(0, 0, -.1), (0, 0, -.03), (.024, 0, -.012), (.024, 0, .018), (-.02, 0, .018)], .009, 'PipeGray')] + tag(-.14, -.1, -.45), 'Coat')
def cap(c='ContainerBlue'): return join([prism([(.105, 0), (.105, .05), (.075, .1), (.03, .115)], c, 8), bx((0, -.135, .008), (.17, .11, .016), c, .005)], 'Cap')
def cloth(c, w=.6, d=.45, h=.14, seed=0):
    """떨어진 옷 무더기: 크게 접힌 면 몇 개 (종이접기처럼)."""
    import random; r = random.Random(seed); n = 9; v = [(0, 0, h)]
    ring = lambda k, rad, z: (math.cos(2 * math.pi * k / n) * w / 2 * rad, math.sin(2 * math.pi * k / n) * d / 2 * rad, z)
    v += [ring(k + r.uniform(-.2, .2), r.uniform(.42, .6), h * (r.uniform(.75, 1.05) if k % 2 else r.uniform(.3, .5))) for k in range(n)] + [ring(k + r.uniform(-.25, .25), r.uniform(.8, 1.12), .012) for k in range(n)] + [ring(k, .8, 0) for k in range(n)]
    f = [(0, 1 + k, 1 + (k + 1) % n) for k in range(n)]
    for k in range(n): a, b, c1, d1 = 1 + k, 1 + (k + 1) % n, 1 + n + (k + 1) % n, 1 + n + k; f += [(a, d1, c1), (a, c1, b)]; e, g = c1 + n, d1 + n; f.append((d1, g, e, c1))
    o = mesh(v, f, c); s = bx((w * .32, -d * .3, .03), (w * .55, .11, .06), c, .02, (0, 0, R(-35 + 20 * (seed % 4)))); return join([o, s], 'Cloth')
def folded(cs, w=.3, d=.24): return join([bx((.008 * (-1) ** k, 0, .025 + .05 * k), (w - .014 * (k % 2), d, .048), c, .012) for k, c in enumerate(cs)], 'Folded')
def books(cs):
    o = []; x = 0
    for k, c in enumerate(cs): t = .032 + .012 * (k % 3); h = .2 + .03 * (k * 2 % 3); e = k == len(cs) - 1; q = (0, R(14), 0) if e else (0, 0, 0); X = x + t / 2 + .03 * e; o += [bx((X, 0, h / 2), (t, .15, h), c, .004, q), bx((X, -.0765, h * .7), (t * .65, .003, .03), 'OffWhite', 0, q)]; x += t + .002
    return join(o, 'Books')
def radio(): return join([bx((0, 0, .09), (.3, .11, .18), 'Rust', .016), bx((-.065, -.056, .088), (.13, .01, .125), 'DarkSteel', .004), bx((.075, -.056, .13), (.11, .01, .045), 'OffWhite', .003)] + [bx((-.065, -.063, .04 + k * .024), (.11, .005, .01), 'PipeGray', 0) for k in range(5)] + [prism([(.021, 0), (.018, .02)], 'PipeYellow', 6, (x, -.056, .06), (R(90), 0, 0)) for x in (.045, .105)] + [bar([(-.12, 0, .175), (-.12, 0, .23), (.12, 0, .23), (.12, 0, .175)], .018, 'DarkSteel'), bar([(.13, .03, .17), (.23, .03, .42)], .008, 'PipeGray')], 'Radio')
def mug(c='OffWhite'): return join([prism([(.04, 0), (.043, .09)], c, 8), prism([(.034, .0905), (.034, .092)], 'Rubber', 8), bar([(.036, 0, .075), (.07, 0, .075), (.07, 0, .025), (.036, 0, .025)], .014, c)], 'Mug')
def open_case(c='Wood', t='DarkSteel', seed=3):
    W, D, H = .6, .42, .11; o = []
    def tray(X):
        q = [bx((0, 0, .012), (W, D, .024), c, .005), bx((0, 0, .027), (W - .04, D - .04, .008), 'TarpBeige', 0)] + [bx((s * W / 2, 0, H / 2), (.024, D, H), c, .006) for s in (-1, 1)] + [bx((0, s * D / 2, H / 2), (W, .024, H), c, .006) for s in (-1, 1)] + [bx((x * (W / 2 - .012), y * (D / 2 - .012), H / 2), (.07, .07, H + .014), t, .014) for x in (-1, 1) for y in (-1, 1)]
        for a in q: a.data.transform(X)
        o.extend(q)
    tray(Matrix.Identity(4)); tray(Matrix.Translation((0, D / 2 + .012, H)) @ Matrix.Rotation(R(108), 4, 'X') @ Matrix.Translation((0, D / 2, 0)))
    for k, (cc, x, y, z, w, d) in enumerate((('OffWhite', -.13, .02, .03, .3, .32), ('TarpBlue', .14, -.05, .035, .28, .4), ('ContainerRed', .05, -.34, 0, .36, .26))): a = cloth(cc, w, d, .13, seed + k); a.data.transform(Matrix.Translation((x, y, z))); o.append(a)
    return join(o, 'OpenCase')
def carton(w=.42, d=.34, h=.3):
    o = [bx((0, 0, .01), (w, d, .014), 'Wood', 0)] + [bx((s * w / 2, 0, h / 2), (.014, d, h), 'Wood', 0) for s in (-1, 1)] + [bx((0, s * d / 2, h / 2), (w, .014, h), 'Wood', 0) for s in (-1, 1)] + [bx((0, -d / 2 - .009, h / 2), (.055, .003, h), 'TarpBeige', 0)]
    for y, a in ((-1, 40), (1, 62)): q = bx((0, y * d / 4, 0), (w, d / 2, .012), 'Wood', 0); q.data.transform(Matrix.Translation((0, y * d / 2, h)) @ Matrix.Rotation(R(-y * a), 4, 'X')); o.append(q)
    return join(o, 'Carton')
def paper(s=.13): return bx((0, 0, .003), (s, s * 1.35, .004), 'TarpBeige', 0)

# ------------------------------------------------------------ 설비
def shelf(w=2.7, d=.5, zs=(.42, 1.08, 1.74), h=2.25):
    o = [bx((x, y * (d / 2 - .03), h / 2), (.06, .06, h), 'DarkSteel', .009) for x in (-w / 2, 0, w / 2) for y in (-1, 1)]
    for z in zs: o += [bx((0, 0, z), (w, d - .02, .03), 'Grate', .005), bx((0, -d / 2, z), (w + .05, .03, .08), 'PipeGray', .009)] + [bx((-w / 2 + w * (k + .5) / 5, -d / 2 - .018, z), (.12, .008, .045), 'OffWhite', .002) for k in range(5)]
    o += [bar([(x, -d / 2 + .03, z), (x, d / 2 - .03, z + .85)], .02, 'DarkSteel') for x in (-w / 2, w / 2) for z in (.15, 1.15)]; return join(o, 'NightShelf')
def bin_(c='ContainerYellow'):
    W, D, H = .4, .36, .24; o = [bx((0, 0, .012), (W, D, .024), c, .005), bx((0, D / 2, H / 2), (W, .024, H), c, .006), bx((0, -D / 2, H * .36), (W, .024, H * .72), c, .006), bx((0, -D / 2 - .015, .095), (.14, .01, .06), 'OffWhite', .003)]
    return join(o + [bx((s * W / 2, 0, H / 2), (.024, D, H), c, .006) for s in (-1, 1)] + [bx((s * W / 2, 0, H), (.045, D + .03, .025), c, .006) for s in (-1, 1)], 'Bin')
def chute():
    """벽의 투입구: 끌려온 사람들의 짐이 떨어지던 곳. 원점 = 벽 면 바닥."""
    o = [bx((0, -.04, 1.55), (1.02, .12, .9), 'DarkSteel', .03), bx((0, -.1, 1.56), (.76, .02, .66), 'Rubber', 0), bx((0, -.12, 1.96), (1.0, .12, .11), 'OffWhite', .022)]
    for s in (-1, 1): o += [bx((s * .45, -.12, 1.53), (.11, .12, .78), 'OffWhite', .022), bx((s * .38, -.33, 1.22), (.03, .5, .2), 'PipeGray', .008, (R(24), 0, 0))]
    o += [bx((0, -.33, 1.14), (.76, .5, .03), 'Grate', .006, (R(24), 0, 0))] + [bx((-.3 + k * .12, -.125, 1.7 + .02 * (k % 2)), (.11, .016, .42), 'DarkSteel', .004, (R(-5 - 4 * (k % 3)), 0, 0)) for k in range(6)]
    return join(o + [bx((-.2, -.185, 1.96), (.2, .016, .045), 'Rubber', .003), bx((-.25, -.194, 1.96), (.03, .006, .02), 'BulbGlow', 0)], 'Chute')
def rail(w=2.15): return join([prism([(.022, -w / 2), (.022, w / 2)], 'PipeGray', 6, (0, 0, 0), (0, R(90), 0))] + [bx((x, .1, 0), (.05, .24, .04), 'DarkSteel', .008) for x in (-w / 2 + .06, 0, w / 2 - .06)] + [bx((x, .2, 0), (.1, .03, .17), 'DarkSteel', .008) for x in (-w / 2 + .06, 0, w / 2 - .06)], 'CoatRail')
def lamp(): return join([prism([(.028, 0), (.036, -.055)], 'DarkSteel', 6), prism([(.02, -.055), (.03, -.08), (.03, -.13), (.012, -.155)], 'BulbGlow', 6)] + [bar([(.034 * math.cos(a), .034 * math.sin(a), -.05), (.046 * math.cos(a), .046 * math.sin(a), -.1), (.012 * math.cos(a), .012 * math.sin(a), -.18)], .006, 'DarkSteel') for a in [math.pi * k / 2 for k in range(4)]], 'WorkLamp')
def drain(): return join([bx((0, 0, .004), (.62, .4, .014), 'DarkSteel', .004), bx((0, 0, .0085), (.54, .32, .008), 'Rubber', 0)] + [bx((-.25 + k * .0625, 0, .014), (.026, .32, .01), 'Grate', .002) for k in range(9)], 'Drain')
def reader():
    """투입구 옆 분류 단말기."""
    return join([bx((0, 0, 0), (.32, .13, .42), 'OffWhite', .024), bx((0, -.068, .07), (.24, .014, .17), 'DarkSteel', .005), bx((0, -.077, .07), (.2, .006, .13), 'CyanGlow', 0)] + [bx((-.07 + k * .07, -.07, -.1), (.048, .02, .04), ('U07_Mustard', 'PipeGray', 'PipeGray')[k], .005) for k in range(3)] + [bar([(.06, .02, -.2), (.06, .02, -1.36)], .03, 'DarkSteel')], 'TagReader')
def locker(w=.85, d=.6, h=2.0, c='TarpBlue'):
    o = [bx((0, 0, h / 2 + .04), (w, d, h - .08), c, .02), bx((0, -d / 2 - .01, h / 2 + .04), (w - .1, .03, h - .2), c, .01), bx((0, 0, .04), (w - .04, d - .04, .08), 'DarkSteel', .008), bx((0, -d / 2 - .03, 1.82), (.2, .012, .07), 'OffWhite', .003), bx((.28, -d / 2 - .034, 1.08), (.07, .03, .2), 'DarkSteel', .008)]
    return join(o + [bx((0, -d / 2 - .028, z + k * .055), (.4, .016, .026), 'DarkSteel', .003) for z in (1.52, .3) for k in range(4)], 'NightLocker')
def strip(): return join([bx((0, 0, 0), (1.3, .2, .08), 'DarkSteel', .02), bx((0, 0, -.045), (1.16, .11, .035), 'LightPanel', .01)], 'Strip')
def room(WX, D, H, front=-1.5):
    """공장 조각과 같은 벽: 오프화이트 판 + 어두운 강철 기둥 · 띠, 콘크리트 바닥 판."""
    o = []
    def wall(X, L, n):
        q = [bx((-L / 2 + L * (k + .5) / n, .06, z), (L / n - .014, .12, hh), 'OffWhite', .012) for k in range(n) for z, hh in ((.25 + .74, 1.48), (1.745 + (H - 1.745) / 2, H - 1.75))] + [bx((0, .04, .12), (L, .16, .24), 'DarkSteel', .012), bx((0, .13, H / 2), (L, .02, H), 'Rubber', 0)]
        q += [bx((x, -.01, H / 2), (.16, .14, H), 'DarkSteel', .016) for x in (-L / 2 + .06, L / 2 - .06)]
        for a in q: a.data.transform(X)
        o.extend(q)
    T = Matrix.Translation; Z = lambda a: Matrix.Rotation(R(a), 4, 'Z'); LL = D - front; wall(T((0, D, 0)), WX, 3); wall(T((-WX / 2, (D + front) / 2, 0)) @ Z(90), LL, 4); wall(T((WX / 2, (D + front) / 2, 0)) @ Z(-90), LL, 4)
    o += [bx((-WX / 2 + WX * (i + .5) / 3, front + LL * (j + .5) / 4, -.05), (WX / 3 - .014, LL / 4 - .014, .1), 'Concrete', .008) for i in range(3) for j in range(4)] + [bx((0, D / 2 - .6, -.12), (WX + 1, D + 3, .03), 'Rubber', 0), bx((0, D / 2 - .6, H + .05), (WX + .4, D + 3, .1), 'ConcreteDark', 0)]
    for y in (.6, 2.45): o += [bx((0, y, H - z), (WX, .15, .03), 'DarkSteel', .004) for z in (.03, .2)] + [bx((0, y, H - .115), (WX, .04, .16), 'DarkSteel', 0)]
    for x, r in ((-1.35, .07), (-1.15, .04), (1.5, .08)): o.append(prism([(r, -(D - .02)), (r, 1.2)], 'PipeGray', 8, (x, 0, H - .3), (R(90), 0, 0))); o += [bx((x, y, H - .25), (r * 2 + .07, .06, r * 2 + .16), 'DarkSteel', .01) for y in (.2, 1.5, 2.9)]
    o += [bx((0, D - .03, 2.24 + k * .06), (WX - .2, .035, .035), 'DarkSteel', .005) for k in range(2)] + [bx((x, D - .03, 2.27), (.06, .07, .16), 'PipeGray', .008) for x in (-1.2, -.1, 1.0)]
    return join(o, 'Room')
