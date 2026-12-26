# 밤 방 물건 (Blender 파이썬). 좌표: x 옆, y 안쪽(문에서 멀어짐), z 위. 1 = 1 m.
# 물건은 앞이 -y를 본다. 만든 뒤 at(ob, 위치, 돌림)으로 놓는다.
import bpy, math, random
from mathutils import Vector, Matrix, noise

MATS = {}
DUST = .5   # 0 = 깨끗함
INKCOL = (.018, .015, .013)
def tone(c, sat=1.02):
    """바랜 색: 채도를 낮추고 살짝 따뜻하게."""
    g = .3 * c[0] + .59 * c[1] + .11 * c[2]; w = (1.05, 1.0, .9); return tuple(max(0, (g + (a - g) * sat) * k) for a, k in zip(c, w))
def mat(name, col, rough=.85, metal=0.0, wear=.35, emit=None, mottled=.2, rust=0.0):
    """우리 그림체: 무광, 붓질한 듯한 얼룩, 구석은 어둡고 모서리는 닳음, 먼지. (텍스처로 구울 수 있는 노드만)"""
    if name in MATS: return MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; bs = nt.nodes['Principled BSDF']; m.use_backface_culling = False
    bs.inputs['Roughness'].default_value = max(rough, .72); bs.inputs['Metallic'].default_value = 0; bs.inputs['Specular IOR Level'].default_value = .22
    if emit:
        bs.inputs['Base Color'].default_value = (*col, 1); bs.inputs['Emission Color'].default_value = (*col, 1); bs.inputs['Emission Strength'].default_value = emit
        MATS[name] = m; return m
    if metal > .3: col = tuple(a * 1.25 for a in col)
    col = tone(col); N, L = nt.nodes.new, nt.links.new
    def rng(x, a, b, c=0, d=1): r = N('ShaderNodeMapRange'); L(x, r.inputs[0]); r.inputs[1].default_value = a; r.inputs[2].default_value = b; r.inputs[3].default_value = c; r.inputs[4].default_value = d; return r.outputs[0]
    def mth(op, a, b): q = N('ShaderNodeMath'); q.operation = op; L(a, q.inputs[0]); (L(b, q.inputs[1]) if not isinstance(b, (int, float)) else setattr(q.inputs[1], 'default_value', b)); return q.outputs[0]
    def blend(f, a, c): q = N('ShaderNodeMix'); q.data_type = 'RGBA'; L(f, q.inputs[0]); (L(a, q.inputs[6]) if not isinstance(a, tuple) else setattr(q.inputs[6], 'default_value', (*a, 1))); q.inputs[7].default_value = (*c, 1); return q.outputs[2]
    geo = N('ShaderNodeNewGeometry'); pos = geo.outputs['Position']
    def nz(sc, det=3, dist=0): n = N('ShaderNodeTexNoise'); L(pos, n.inputs['Vector']); n.inputs['Scale'].default_value = sc; n.inputs['Detail'].default_value = det; n.inputs['Distortion'].default_value = dist; return n.outputs[0]
    # 붓 자국: 경계가 살짝 또렷한 얼룩 두 겹
    big = rng(nz(5, 2, 1.2), .47, .53); small = rng(nz(17, 3, 1.5), .5, .56)
    out = blend(mth('MULTIPLY', big, .55), col, tuple(a * (1 - mottled * 1.5) for a in col))
    out = blend(mth('MULTIPLY', small, .35), out, tuple(min(1, a * (1 + mottled) + .012) for a in col))
    if rust: out = blend(mth('MULTIPLY', rng(nz(6, 6, .6), .56, .62), rust), out, (.17, .065, .022))
    if DUST > 0:
        sp = N('ShaderNodeSeparateXYZ'); L(geo.outputs['Normal'], sp.inputs[0])
        out = blend(mth('MULTIPLY', mth('MULTIPLY', rng(sp.outputs[2], .35, .9), rng(nz(4.5, 5, .5), .42, .55, .2, 1)), DUST), out, (.25, .22, .175))
    ao = N('ShaderNodeAmbientOcclusion'); ao.samples = 6; ao.inputs['Distance'].default_value = .07
    out = blend(rng(ao.outputs['AO'], .75, .25, 0, .75), out, INKCOL)
    if wear > 0:
        bv = N('ShaderNodeBevel'); bv.inputs['Radius'].default_value = .009; bv.samples = 4; dot = N('ShaderNodeVectorMath'); dot.operation = 'DOT_PRODUCT'; L(bv.outputs[0], dot.inputs[0]); L(geo.outputs['Normal'], dot.inputs[1])
        out = blend(mth('MULTIPLY', mth('MULTIPLY', rng(dot.outputs['Value'], .985, .9), rng(nz(22, 3), .44, .56)), wear * .8), out, tuple(min(1, a * 1.35 + .05) for a in col))
    L(out, bs.inputs['Base Color']); MATS[name] = m; return m

STEEL = lambda: mat('steel', (.05, .055, .06), .8, .6, .5, rust=.5)
GREY = lambda: mat('grey', (.13, .135, .135), .8, .5, .6, rust=.6)
WHITE = lambda: mat('white', (.42, .40, .34), .8, .1, .5, rust=.55)
MUST = lambda: mat('mustard', (.60, .33, .06), .8, .1, .6, rust=.45)
RUB = lambda: mat('rubber', (.02, .02, .023), .75, 0, .15)
BRASS = lambda: mat('brass', (.5, .33, .11), .35, .8, .2)
PAPER = lambda: mat('paper', (.36, .32, .23), .9, 0, 0)
TAG = lambda: mat('tag', (.62, .17, .035), .7, 0, .1)
INK = lambda: mat('ink', (.03, .03, .035), .8, 0, 0)

def finish(ob, m, smooth=40):
    ob.data.materials.clear(); ob.data.materials.append(m)
    ob.data.polygons.foreach_set('use_smooth', [False] * len(ob.data.polygons)); return ob
def meshob(verts, faces, m, smooth=40):
    me = bpy.data.meshes.new('m'); me.from_pydata([tuple(v) for v in verts], [], faces); me.validate(); me.update()
    ob = bpy.data.objects.new('p', me); bpy.context.scene.collection.objects.link(ob)
    import bmesh; b = bmesh.new(); b.from_mesh(me); bmesh.ops.recalc_face_normals(b, faces=b.faces); b.to_mesh(me); b.free()
    return finish(ob, m, smooth)
def facet(ob, ratio):
    """면을 줄여 각진 덩어리로."""
    m = ob.data.materials[0]; d = ob.modifiers.new('d', 'DECIMATE'); d.ratio = ratio; apply_mods(ob); return finish(ob, m)
def outline(ob, w=.0075):
    """어두운 윤곽선: 살짝 부푼 뒤집힌 껍데기 (유니티에서도 그대로 쓸 수 있다)."""
    if 'ink_line' not in MATS:
        m = bpy.data.materials.new('ink_line'); m.use_nodes = True; nt = m.node_tree; b = nt.nodes['Principled BSDF']; nt.nodes.remove(b); e = nt.nodes.new('ShaderNodeEmission'); e.inputs[0].default_value = (*INKCOL, 1); t = nt.nodes.new('ShaderNodeBsdfTransparent'); x = nt.nodes.new('ShaderNodeMixShader'); g = nt.nodes.new('ShaderNodeNewGeometry'); lp = nt.nodes.new('ShaderNodeLightPath'); inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1; nt.links.new(lp.outputs['Is Camera Ray'], inv.inputs[1]); mx = nt.nodes.new('ShaderNodeMath'); mx.operation = 'MAXIMUM'
        nt.links.new(g.outputs['Backfacing'], mx.inputs[0]); nt.links.new(inv.outputs[0], mx.inputs[1]); nt.links.new(mx.outputs[0], x.inputs[0]); nt.links.new(e.outputs[0], x.inputs[1]); nt.links.new(t.outputs[0], x.inputs[2]); nt.links.new(x.outputs[0], nt.nodes['Material Output'].inputs[0]); MATS['ink_line'] = m
    ob.data.materials.append(MATS['ink_line']); s = ob.modifiers.new('line', 'SOLIDIFY'); s.thickness = w; s.offset = 1; s.use_flip_normals = True; s.use_rim = False; s.material_offset = 99; return ob
def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg)); ob.modifiers.clear(); ob.data = me
def bx(c, s, m, bev=.008, rot=(0, 0, 0), seg=1):
    hx, hy, hz = s[0] / 2, s[1] / 2, s[2] / 2
    v = [(x, y, z) for x in (-hx, hx) for y in (-hy, hy) for z in (-hz, hz)]
    ob = meshob(v, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], m)
    if bev:
        b = ob.modifiers.new('b', 'BEVEL'); b.width = min(bev, min(s) * .49); b.segments = min(seg, 2); apply_mods(ob); finish(ob, m)
    ob.data.transform(Matrix.Translation(c) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')); return ob
def soft(c, s, m, r=.4, puff=.05, lump=.012, seed=0, taper=0.0):
    """천 · 가죽 덩어리: 둥근 상자 + 불룩함 + 우글거림. taper = 위로 갈수록 좁아짐."""
    n = 9; vs = []; fs = []; idx = {}
    def key(p):
        k = tuple(round(a, 5) for a in p)
        if k not in idx: idx[k] = len(vs); vs.append(Vector(p))
        return idx[k]
    for ax in range(3):
        for sg in (-1, 1):
            for i in range(n):
                for j in range(n):
                    q = []
                    for (a, b) in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                        p = [0, 0, 0]; p[ax] = sg; p[(ax + 1) % 3] = 2 * a / n - 1; p[(ax + 2) % 3] = 2 * b / n - 1; q.append(key(p))
                    fs.append(q)
    out = []; mn = min(s) / 2 * r * 2
    for p in vs:
        h = Vector((s[0] / 2, s[1] / 2, s[2] / 2)); rr = min(mn, min(h) * .98)
        w = Vector([p[i] * h[i] for i in range(3)]); core = Vector([max(-h[i] + rr, min(h[i] - rr, w[i])) for i in range(3)])
        d = w - core
        if d.length > 1e-6: w = core + d.normalized() * rr
        bulge = 1 + puff * (1 - p[0] ** 2) * (1 - p[2] ** 2); w.y *= bulge
        t = 1 - taper * (p[2] + 1) / 2; w.x *= t; w.y *= t
        w += Vector([noise.noise((w * 9 + Vector((seed * 7.1 + i * 31, 0, 0)))) * lump for i in range(3)])
        out.append(w + Vector(c))
    return facet(meshob(out, fs, m, 60), .3)
def lathe(c, prof, m, n=12, pleat=0, amp=0, smooth=40):
    v = []; f = []; n = min(n, 14) if not pleat else n
    for (r, z) in prof:
        for k in range(n):
            a = 2 * math.pi * k / n; q = r * (1 + (amp * math.cos(pleat * a) if pleat else 0)); v.append((c[0] + q * math.cos(a), c[1] + q * math.sin(a), c[2] + z))
    for i in range(len(prof) - 1):
        for k in range(n): f.append((i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k))
    f.append(tuple(range(n))); f.append(tuple((len(prof) - 1) * n + k for k in range(n))); return meshob(v, f, m, smooth)
def tube(pts, r, m, n=6, flat=1.0, sub=3):
    """점을 잇는 부드러운 관. flat < 1 이면 납작한 끈 (z 방향 두께)."""
    P = [Vector(p) for p in pts]; Q = []
    if len(P) > 2:
        for i in range(len(P) - 1):
            a, b, c, d = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, len(P) - 1)]
            for k in range(sub):
                t = k / sub; Q.append(.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
        Q.append(P[-1])
    else: Q = P
    v = []; f = []; up = None
    for i, q in enumerate(Q):
        t = (Q[min(i + 1, len(Q) - 1)] - Q[max(i - 1, 0)]).normalized()
        if up is None: up = t.orthogonal().normalized() if abs(t.x) > .9 or True else up; up = (Vector((1, 0, 0)) - t * t.x) if abs(t.x) < .8 else (Vector((0, 1, 0)) - t * t.y); up.normalize()
        up = (up - t * up.dot(t)).normalized(); s = t.cross(up)
        for k in range(n): a = 2 * math.pi * k / n; v.append(q + up * math.cos(a) * r + s * math.sin(a) * r * flat)
    for i in range(len(Q) - 1):
        for k in range(n): f.append((i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k))
    f.append(tuple(range(n))); f.append(tuple((len(Q) - 1) * n + k for k in range(n))); return meshob(v, f, m, 50)
def loft(rings, m, cap=True, smooth=60):
    n = len(rings[0]); v = [p for r in rings for p in r]; f = []
    for i in range(len(rings) - 1):
        for k in range(n): f.append((i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k))
    if cap: f.append(tuple(range(n))); f.append(tuple((len(rings) - 1) * n + k for k in range(n)))
    ob = meshob(v, f, m, smooth); return facet(ob, .3) if len(rings) * n > 150 else ob
def join(obs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]; bpy.ops.object.join(); obs[0].name = name; return obs[0] if name in ('Cobweb',) else outline(obs[0])
def at(ob, p, yaw=0, pitch=0, roll=0, s=1):
    ob.location = p; ob.rotation_mode = 'XYZ'; ob.rotation_euler = (math.radians(pitch), math.radians(roll), math.radians(yaw)); ob.scale = (s, s, s); return ob

# ------------------------------------------------------------ 물건
def tag(c, rot=0):
    """오르도가 붙인 분류표: 주황 꼬리표 + 막대 무늬."""
    x, y, z = c
    o = [tube([(x, y + .012, z + .07), (x + .006, y - .004, z + .035), (x, y - .004, z)], .0025, INK(), 5), bx((x, y - .006, z - .045), (.062, .004, .1), TAG(), .001)]
    for k, w in enumerate((.006, .003, .008, .004, .006)): o.append(bx((x - .02 + k * .01, y - .009, z - .06), (w, .002, .04), INK(), 0))
    o.append(bx((x, y - .009, z - .022), (.04, .002, .012), PAPER(), 0)); return o
def backpack(col, name='Backpack', seed=1):
    c = mat(name, col, .85, 0, .25); lea = mat('strapleather', (.16, .075, .03), .6)
    o = [soft((0, 0, .235), (.33, .19, .45), c, .42, .12, .02, seed, .12), soft((0, -.115, .15), (.25, .1, .21), c, .4, .15, .012, seed + 1),
         soft((-.185, 0, .13), (.07, .13, .17), c, .5, .1, .01, seed + 2), soft((.185, 0, .13), (.07, .13, .17), c, .5, .1, .01, seed + 3),
         soft((0, -.035, .405), (.32, .24, .11), c, .5, .1, .012, seed + 4)]
    for sx in (-.085, .085):
        o += [tube([(sx, -.06, .455), (sx, -.15, .42), (sx, -.17, .33), (sx, -.176, .2)], .017, lea, 8, .3), bx((sx, -.18, .245), (.045, .012, .035), BRASS(), .004)]
        o.append(tube([(sx, .085, .44), (sx * 1.2, .16, .36), (sx * 1.5, .15, .16), (sx * 1.6, .08, .05)], .024, c, 8, .3))
    o.append(tube([(-.05, .03, .455), (-.035, .03, .52), (.035, .03, .52), (.05, .03, .455)], .011, lea)); o += tag((.13, -.13, .33)); return join(o, name)
def briefcase(col=(.2, .075, .025)):
    c = mat('briefleather', col, .42, 0, .5); d = mat('briefdark', tuple(a * .55 for a in col), .45, 0, .4)
    o = [soft((0, 0, .15), (.42, .13, .29), c, .22, .1, .005, 3), soft((0, -.056, .205), (.425, .035, .19), d, .45, .1, .004, 4), bx((0, -.082, .125), (.06, .02, .05), BRASS(), .006), bx((0, -.093, .12), (.02, .006, .02), STEEL(), .002)]
    for sx in (-.13, .13): o += [tube([(sx, -.03, .3), (sx, -.082, .23), (sx, -.078, .05), (sx, -.02, .005)], .016, d, 8, .3), bx((sx, -.09, .15), (.04, .01, .03), BRASS(), .004)]
    o += [tube([(-.075, 0, .29), (-.065, 0, .345), (0, 0, .36), (.065, 0, .345), (.075, 0, .29)], .013, d)]; o += tag((.08, -.075, .27)); return join(o, 'Briefcase')
def duffel(col, seed=5):
    c = mat('duffel%d' % seed, col, .85, 0, .25); d = mat('duffelstrap', (.045, .04, .04), .8)
    rings = []
    for i in range(13):
        t = i / 12; x = -.3 + .6 * t; e = min(1, math.sin(math.pi * min(max(t, .035), .965)) * 3.2) ** .5
        rings.append([Vector((x, math.cos(a) * .15 * e * (1 + .05 * math.sin(3 * a + 9 * t)), .15 + math.sin(a) * .145 * e * (1 - .12 * (math.sin(math.pi * t)) * (math.sin(a) > 0)))) + Vector((0, 0, noise.noise(Vector((x * 8, a * 2, seed))) * .018)) for a in [2 * math.pi * k / 18 for k in range(18)]])
    o = [loft(rings, c)]
    for sx in (-.13, .13): o.append(tube([(sx + .0, .1 * math.cos(a) * 1.58, .15 + .155 * math.sin(a)) for a in [math.radians(q) for q in range(-60, 241, 30)]], .02, d, 8, .25))
    for sy in (-.1, .1): o.append(tube([(-.13, sy, .27), (-.09, sy * .6, .36), (.09, sy * .55, .37), (.13, sy, .27)], .011, d))
    o.append(tube([(-.27, 0, .245), (-.1, 0, .285), (.1, 0, .285), (.27, 0, .245)], .006, BRASS())); o += tag((.2, -.155, .2)); return join(o, 'Duffel')
def suitcase(col, w=.52, h=.36, d=.18, seed=0):
    """눕히지 않고 세운 여행 가방 (앞이 -y)."""
    c = mat('case%d' % seed, col, .45, 0, .5); t = mat('casetrim', (.13, .07, .035), .5, 0, .5)
    o = [bx((0, 0, h / 2), (w, d, h), c, .035, seg=4), bx((0, 0, h / 2), (w + .008, .014, h + .008), STEEL(), .005)]
    for sx in (-1, 1):
        for sz in (0, 1):
            for sy in (-1, 1): o.append(bx((sx * (w / 2 - .035), sy * (d / 2 - .03), h * sz + (.035 if sz == 0 else -.035)), (.082, .072, .082), t, .025, seg=3))
        o.append(bx((sx * w * .24, -.0, h / 2), (.035, d + .012, h + .012), t, .006)); o.append(bx((sx * w * .33, -.012, h + .006), (.05, .05, .02), BRASS(), .004))
    o.append(tube([(-.07, 0, h), (-.06, 0, h + .045), (.06, 0, h + .045), (.07, 0, h)], .012, t)); o += tag((.06, -d / 2 - .01, h - .05)); return join(o, 'Suitcase')
def lunchbox():
    c = mat('lunch', (.13, .27, .29), .35, .35, .8); d = mat('lunchlid', (.5, .48, .42), .35, .5, .6)
    o = [bx((0, 0, .055), (.25, .16, .11), c, .028, seg=4), bx((0, 0, .125), (.258, .168, .036), d, .017, seg=3), bx((0, -.087, .115), (.04, .012, .05), BRASS(), .004)]
    o.append(tube([(-.09, 0, .142), (-.085, 0, .195), (.085, 0, .195), (.09, 0, .142)], .007, STEEL()))
    n = bx((0, 0, 0), (.1, .1, .0015), PAPER(), 0); n.data.transform(Matrix.Translation((.055, -.092, .1)) @ Matrix.Rotation(math.radians(82), 4, 'X') @ Matrix.Rotation(math.radians(-7), 4, 'Z')); o.append(n)
    for k in range(4):
        l = bx((0, 0, 0), (.066 - (.03 if k == 3 else 0), .005, .001), INK(), 0); l.data.transform(Matrix.Translation((.055, -.0935, .1)) @ Matrix.Rotation(math.radians(82), 4, 'X') @ Matrix.Rotation(math.radians(-7), 4, 'Z') @ Matrix.Translation((0, .026 - k * .018, 0))); o.append(l)
    return join(o, 'LunchBox')
def thermos():
    c = mat('thermos', (.38, .07, .04), .35, .3, .6)
    return join([lathe((0, 0, 0), [(.036, 0), (.04, .006), (.04, .19), (.03, .215)], c), lathe((0, 0, .21), [(.031, 0), (.033, .005), (.033, .06), (.028, .068)], GREY())], 'Thermos')
def shoe(col, sole=(.05, .035, .025), boot=0, lace=(.6, .55, .45), toe=None, name='Shoe'):
    """한 짝, 앞코가 -y."""
    c = mat(name, col, .5 if not toe else .8, 0, .4); s = mat(name + 'sole', sole, .8, 0, .2)
    # (y, 반폭, 높이)
    P = [(-.145, .018, .035), (-.138, .032, .05), (-.115, .042, .062), (-.07, .048, .072), (-.03, .046, .092), (.01, .041, .112), (.06, .039, .115), (.105, .037, .118), (.13, .028, .118), (.138, .012, .112)]
    def ring(y, w, h, z0=.02):
        return [Vector((math.cos(a) * w * (1.0 if math.sin(a) < .2 else .9), y, z0 + max(0, .28 + .72 * math.sin(a)) * h if math.sin(a) > -.35 else z0)) for a in [2 * math.pi * k / 16 for k in range(16)]]
    o = [loft([ring(*p) for p in P], c, smooth=70)]
    outline = [(w * 1.13 + .003, y * 1.03) for (y, w, h) in P]; pts = [(x, y) for x, y in outline] + [(-x, y) for x, y in reversed(outline)]; n = len(pts)
    v = [(x, y, 0) for x, y in pts] + [(x, y, .026) for x, y in pts]
    o.append(meshob(v, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], s))
    o.append(bx((0, .095, .01), (.07, .08, .03), s, .008))
    if toe: o.append(soft((0, -.112, .045), (.085, .07, .05), mat(name + 'toe', toe, .7), .5, 0, 0))
    top = .118
    if boot:
        rs = []
        for z, w, d in ((.07, .041, .078), (.12, .043, .066), (.17, .046, .066), (.22, .05, .07), (.232, .053, .073)): rs.append([Vector((math.cos(a) * w, .06 + math.sin(a) * d + (.0 if z > .1 else -.01), z)) for a in [2 * math.pi * k / 16 for k in range(16)]])
        o.append(loft(rs, c)); o.append(lathe((0, .06, .2325), [(.035, 0), (.036, .002)], INK(), 14)); 
        for k in range(5): o.append(tube([(-.025, -.022 + k * .004, .115 + k * .024), (.025, -.026 + k * .004, .122 + k * .024)], .004, mat('lace', lace, .9), 6))
    else:
        op = bx((0, .062, .132), (.055, .12, .008), INK(), .003); o.append(op); o.append(tube([(.034, .01, .13), (.037, .06, .135), (.028, .125, .14), (0, .138, .143), (-.028, .125, .14), (-.037, .06, .135), (-.034, .01, .13)], .008, c))
        for k in range(4): o.append(tube([(-.024, -.045 + k * .016, .093 + k * .012), (.024, -.05 + k * .016, .095 + k * .012)], .004, mat('lace', lace, .9), 6))
    return join(o, name)
def umbrella(col, seed=0):
    c = mat('umb%d' % seed, col, .6, 0, .2); w = mat('umbwood', (.25, .11, .04), .4)
    o = [lathe((0, 0, 0), [(.004, 0), (.006, .07)], GREY(), 8), lathe((0, 0, 0), [(.01, .06), (.02, .1), (.034, .35), (.038, .52), (.026, .6), (.03, .66), (.012, .68)], c, 32, 8, .16), lathe((0, 0, 0), [(.031, .585), (.033, .59), (.033, .605), (.031, .61)], INK(), 16),
         tube([(0, 0, .66), (0, 0, .8)], .008, GREY()), tube([(0, 0, .78), (0, 0, .88), (.012, 0, .925), (.045, 0, .945), (.078, 0, .925), (.088, 0, .88)], .013, w)]
    return join(o, 'Umbrella')
def coat(col, L=.95, name='Coat', seed=0, vest=False):
    """옷걸이에 걸린 어른 겉옷. 원점 = 고리 (봉 위치)."""
    c = mat(name, col, .9, 0, .15); d = mat(name + 'dark', tuple(a * .55 for a in col), .9, 0, .1); n = 48; rs = []
    for i in range(15):
        t = i / 14; z = -.13 - L * t
        w = .05 + .175 * min(1, (t / .11)) ** .6 if t < .11 else .225 - .02 * math.sin(math.pi * min(1, (t - .11) / .5)) + .03 * t
        dp = .045 + .035 * min(1, t / .15) + .015 * t; amp = .016 * t + .003
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n; q = amp * (math.sin(9 * a + seed) + .6 * math.sin(14 * a + seed * 2.3)); e = .72
            x = math.copysign(abs(math.cos(a)) ** e, math.cos(a)) * (w + q * .4); y = math.copysign(abs(math.sin(a)) ** e, math.sin(a)) * (dp + q); zz = z + (.05 * (1 - abs(x) / max(w, .01)) if t < .12 else 0) + .008 * math.sin(3 * a + seed) * t
            ring.append(Vector((x, y, zz)))
        rs.append(ring)
    o = [loft(rs, c, smooth=70)]
    if not vest:
        for sx in (-1, 1):
            R = []
            for i in range(12):
                t = i / 11; cx = sx * (.2 + .062 * math.sin(min(1, t * 2.2) * math.pi / 2)); cz = -.185 - .56 * t; cy = -.012 - .03 * t * t; r = .058 - .012 * t; q = .006
                R.append([Vector((cx + math.cos(a) * r + q * math.sin(20 * t + seed) * .6, cy + math.sin(a) * r * 1.1, cz + math.cos(a) * sx * -.02 + q * math.sin(16 * t + 2 * a))) for a in [2 * math.pi * k / 14 for k in range(14)]])
            o.append(loft(R, c, smooth=70)); o.append(lathe((sx * .262, -.042, -.755), [(.05, 0), (.052, .01), (.052, .035), (.049, .045)], d, 14))
    # 앞섶, 단추, 깃, 주머니
    o.append(tube([(.004, -.055, -.2), (.006, -.094, -.35), (.01, -.1, -.13 - L * .6), (.012, -.112, -.12 - L)], .012, d, 8, .5))
    for k in range(4): o.append(lathe((0, 0, 0), [(.011, 0), (.011, .006)], BRASS(), 10)); o[-1].data.transform(Matrix.Translation((.03, -.093 - .004 * k, -.3 - k * .13 * L)) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    for sx in (-1, 1):
        o.append(tube([(sx * .015, .04, -.105), (sx * .062, .015, -.115), (sx * .07, -.04, -.15), (sx * .022, -.085, -.27)], .024, d, 8, .4))
        o.append(bx((sx * .115, -.098, -.13 - L * .62), (.12, .022, .018), d, .006, (0, sx * .1, 0)))
    # 옷걸이
    o += [tube([(0, 0, -.12), (0, 0, -.045), (.018, 0, -.02), (.016, 0, .012), (0, 0, .022), (-.016, 0, .012)], .004, GREY(), 6)]
    o += tag((-.15, -.105, -.42)); return join(o, name)
def cap(col=(.05, .09, .15)):
    c = mat('cap', col, .85, 0, .2)
    o = [lathe((0, 0, 0), [(.098, 0), (.102, .02), (.098, .06), (.075, .1), (.035, .12), (.006, .123)], c, 20)]
    b = soft((0, -.13, .008), (.16, .12, .014), c, .5, 0, .003); o.append(b); o.append(lathe((0, 0, .12), [(.01, 0), (.008, .01)], c, 8)); return join(o, 'Cap')

# ------------------------------------------------------------ 설비
def shelf(w=2.6, d=.5, zs=(.42, 1.08, 1.74), h=2.25):
    """x = 길이. 뒤가 +y."""
    o = []
    for sx in (-w / 2, 0, w / 2):
        for sy in (-d / 2 + .025, d / 2 - .025):
            o.append(bx((sx, sy, h / 2), (.05, .05, h), STEEL(), .006))
            if sy < 0:
                for k in range(int(h / .11)): o.append(bx((sx, sy - .0255, .08 + k * .11), (.012, .003, .04), INK(), 0))
        o.append(bx((sx, 0, .03), (.09, d + .04, .03), GREY(), .006))
    for z in zs:
        o.append(bx((0, 0, z), (w, d - .02, .03), GREY(), .005)); o.append(bx((0, -d / 2, z), (w + .03, .022, .075), GREY(), .007))
        for k in range(5): o.append(bx((-w / 2 + w * (k + .5) / 5, -d / 2 - .013, z), (.13, .006, .05), STEEL(), .002)); o.append(bx((-w / 2 + w * (k + .5) / 5 - .01, -d / 2 - .017, z), (.09, .003, .03), PAPER(), 0))
        for sx in (-w / 2, 0, w / 2): o.append(lathe((0, 0, 0), [(.011, 0), (.009, .008)], GREY(), 6)); o[-1].data.transform(Matrix.Translation((sx, -d / 2 - .011, z)) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    for sx in (-w / 2, w / 2): o.append(tube([(sx, -d / 2 + .03, .15), (sx, d / 2 - .03, 1.0)], .009, GREY(), 6)); o.append(tube([(sx, d / 2 - .03, 1.1), (sx, -d / 2 + .03, 2.0)], .009, GREY(), 6))
    return join(o, 'NightShelf')
def bin_(col=None):
    c = MUST() if col is None else mat('bin%d' % int(col[0] * 1000), col, .5, .1, .4); o = []
    W, D, H = .4, .36, .24
    for (p, s) in (((0, 0, .01), (W, D, .02)), ((-W / 2, 0, H / 2), (.018, D, H)), ((W / 2, 0, H / 2), (.018, D, H)), ((0, D / 2, H / 2), (W, .018, H)), ((0, -D / 2, H * .36), (W, .018, H * .72))): o.append(bx(p, s, c, .006))
    o += [bx((0, 0, H), (W + .03, .0, .0) if False else (.001, .001, .001), c, 0), bx((0, -D / 2 - .012, .1), (.14, .008, .07), STEEL(), .003), bx((0, -D / 2 - .017, .1), (.1, .003, .045), PAPER(), 0)]
    for sx in (-1, 1): o.append(bx((sx * W / 2, 0, H), (.034, D + .02, .02), c, .006))
    return join(o, 'Bin')
def chute():
    """벽에서 물건이 떨어지는 투입구. 원점 = 벽 면 바닥, 앞이 -y."""
    o = [bx((0, -.03, 1.55), (.98, .1, .86), STEEL(), .02), bx((0, -.085, 1.6), (.76, .03, .62), INK(), .01)]
    for sx in (-1, 1): o.append(bx((sx * .43, -.1, 1.55), (.09, .07, .84), WHITE(), .012)); o.append(bx((sx * .37, -.28, 1.25), (.025, .46, .2), GREY(), .006, (math.radians(24), 0, 0)))
    o += [bx((0, -.1, 1.95), (.95, .09, .09), WHITE(), .012), bx((0, -.29, 1.18), (.74, .5, .02), GREY(), .005, (math.radians(24), 0, 0))]
    for k in range(7): o.append(bx((-.33 + k * .11, -.115, 1.72), (.1, .012, .36), RUB(), .004, (math.radians(-6 - 3 * (k % 3)), 0, 0)))   # 고무 가림막
    for sx in (-.4, .4):
        for z in (1.2, 1.92): o.append(lathe((0, 0, 0), [(.016, 0), (.013, .012)], GREY(), 6)); o[-1].data.transform(Matrix.Translation((sx * 1.08, -.136, z)) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    o += [bx((.0, -.15, 1.95), (.3, .02, .05), INK(), .004), bx((-.1, -.162, 1.95), (.03, .006, .02), mat('led', (1, .25, .06), emit=4), .002)]
    return join(o, 'Chute')
def rail(w=2.2):
    o = [tube([(-w / 2, 0, 0), (w / 2, 0, 0)], .017, GREY(), 12)]
    for sx in (-w / 2 + .06, 0, w / 2 - .06): o += [bx((sx, .1, .0), (.05, .22, .035), STEEL(), .006), bx((sx, .2, .0), (.09, .02, .16), STEEL(), .006)]
    return join(o, 'CoatRail')
def lamp():
    """철망 달린 작업등."""
    o = [lathe((0, 0, 0), [(.022, 0), (.03, -.01), (.032, -.05), (.02, -.055)], STEEL(), 14), lathe((0, 0, -.055), [(.02, 0), (.03, -.03), (.03, -.07), (.015, -.1), (.004, -.105)], mat('bulb', (1, .62, .28), emit=14), 14)]
    for k in range(6): a = k * math.pi / 3; o.append(tube([(.032 * math.cos(a), .032 * math.sin(a), -.045), (.045 * math.cos(a), .045 * math.sin(a), -.09), (.03 * math.cos(a), .03 * math.sin(a), -.16), (0, 0, -.175)], .003, STEEL(), 5))
    return join(o, 'WorkLamp')

# ------------------------------------------------------------ 어질러진 것
_HEAPS = {}
def heap(col, w=.6, d=.45, h=.16, seed=0, name='ClothHeap'):
    """바닥에 떨어진 옷 무더기: 걸린 천을 떨어뜨리는 천 시뮬레이션 결과를 w x d x h 에 맞춘다."""
    sh = seed % 3
    if sh not in _HEAPS:
        nx, nz = 34, 46; W, Hh = .75, 1.05; v = []; f = []
        for k in range(nz + 1):
            for i in range(nx + 1):
                a = i / nx; z = .05 + Hh * k / nz
                v.append(((a - .5) * W * .7 + .1 * noise.noise(Vector((a * 3, z * 2, sh + .5))), .1 * math.sin(a * 11 + sh * 2 + z * 1.5) * (.6 + .4 * math.sin(z * 4)), z))
        for k in range(nz):
            for i in range(nx): f.append((k * (nx + 1) + i, k * (nx + 1) + i + 1, (k + 1) * (nx + 1) + i + 1, (k + 1) * (nx + 1) + i))
        ob = meshob(v, f, PAPER(), 180); sc = bpy.context.scene; fl = bx((0, 0, -.1), (4, 4, .2), PAPER(), 0); fl.modifiers.new('c', 'COLLISION'); fl.collision.thickness_outer = .006
        m = ob.modifiers.new('cloth', 'CLOTH'); st = m.settings; st.quality = 6; st.mass = .35; st.tension_stiffness = 12; st.compression_stiffness = 12; st.bending_stiffness = .6; st.air_damping = 1.5
        m.collision_settings.use_self_collision = True; m.collision_settings.self_distance_min = .008; m.collision_settings.distance_min = .006; m.point_cache.frame_end = 45
        for fr in range(1, 46): sc.frame_set(fr); bpy.context.view_layer.update(); bpy.context.evaluated_depsgraph_get()
        dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg)); sc.frame_set(1)
        _HEAPS[sh] = ([tuple(q.co) for q in me.vertices], f); bpy.data.objects.remove(ob); bpy.data.objects.remove(fl)
    v, f = _HEAPS[sh]; mn = [min(p[i] for p in v) for i in range(3)]; mx = [max(p[i] for p in v) for i in range(3)]; tz = max(h, .5 * h + .05)
    q = [((p[0] - (mn[0] + mx[0]) / 2) * w / (mx[0] - mn[0]), (p[1] - (mn[1] + mx[1]) / 2) * d / (mx[1] - mn[1]), .004 + (p[2] - mn[2]) * tz / (mx[2] - mn[2])) for p in v]
    ob = meshob(q, f, mat(name + str(seed), col, .9, 0, 0), 180); sb = ob.modifiers.new('s', 'SOLIDIFY'); sb.thickness = .006; ss = ob.modifiers.new('u', 'SUBSURF'); ss.levels = 1; ss.render_levels = 1; apply_mods(ob); return join([facet(ob, .12)], name)
def open_case(col, seed=20):
    """바닥에서 벌어진 가방 (뚜껑이 뒤로 젖혀지고 옷이 쏟아짐)."""
    c = mat('case%d' % seed, col, .5, 0, .5); t = mat('casetrim', (.13, .07, .035), .5, 0, .5); l = mat('lining', (.25, .19, .12), .95, 0, 0); W, D, H = .58, .42, .11; o = []
    def tray(M):
        for (p, s, m) in (((0, 0, .012), (W, D, .024), c), ((0, 0, .028), (W - .03, D - .03, .008), l), ((-W / 2, 0, H / 2), (.02, D, H), c), ((W / 2, 0, H / 2), (.02, D, H), c), ((0, -D / 2, H / 2), (W, .02, H), c), ((0, D / 2, H / 2), (W, .02, H), c)):
            q = bx(p, s, m, .007); q.data.transform(M); o.append(q)
        for sx in (-1, 1):
            for sy in (-1, 1): q = bx((sx * (W / 2 - .01), sy * (D / 2 - .01), H / 2), (.06, .06, H + .01), t, .018); q.data.transform(M); o.append(q)
    tray(Matrix.Identity(4)); tray(Matrix.Translation((0, D / 2 + .01, H)) @ Matrix.Rotation(math.radians(108), 4, 'X') @ Matrix.Translation((0, D / 2, -.0)))
    for k, (cc, x, y, z, w, d) in enumerate((((.36, .33, .27), -.12, .0, .06, .34, .34), ((.08, .13, .2), .15, -.08, .07, .3, .42), ((.26, .09, .06), .02, -.27, .0, .34, .3))):
        h = heap(cc, w, d, .13, seed + k, 'Clothes'); h.data.transform(Matrix.Translation((x, y, z))); o.append(h)
    return join(o, 'OpenCase')
def carton(w=.42, d=.34, h=.3, seed=0):
    c = mat('carton', (.38, .23, .11), .92, 0, .25); tp = mat('tape', (.42, .34, .2), .5, 0, 0); o = [bx((0, 0, .01), (w, d, .012), c, .002)]
    for (p, s) in (((-w / 2, 0, h / 2), (.01, d, h)), ((w / 2, 0, h / 2), (.01, d, h)), ((0, -d / 2, h / 2), (w, .01, h)), ((0, d / 2, h / 2), (w, .01, h))): o.append(bx(p, s, c, .002))
    for (px, py, sx, sy, ang, ax) in ((0, -d / 2, w, d / 2, 38, 'X'), (0, d / 2, w, d / 2, -62, 'X'), (-w / 2, 0, w / 2, d, -50, 'Y'), (w / 2, 0, w / 2, d, 25, 'Y')):
        q = bx((0, (-sy / 2 if py < 0 else sy / 2) if ax == 'X' else 0, 0) if ax == 'X' else ((-sx / 2 if px < 0 else sx / 2), 0, 0), (sx, sy, .008), c, .002); q.data.transform(Matrix.Translation((px, py, h)) @ Matrix.Rotation(math.radians(-ang if ax == 'X' else ang), 4, ax)); o.append(q)
    o.append(bx((0, -d / 2 - .006, h / 2), (.05, .002, h), tp, 0)); return join(o, 'Carton')
def paper(seed=0, s=.13):
    n = 6; v = []; f = []
    for i in range(n + 1):
        for j in range(n + 1): x, y = (i / n - .5) * s, (j / n - .5) * s * 1.35; v.append((x, y, .004 + .02 * abs(noise.noise(Vector((x * 14, y * 12, seed * 2.7))))))
    for i in range(n):
        for j in range(n): f.append((i * (n + 1) + j, (i + 1) * (n + 1) + j, (i + 1) * (n + 1) + j + 1, i * (n + 1) + j + 1))
    return meshob(v, f, PAPER(), 80)
def cobweb(c, d1, d2, d3, r=.4, seed=0):
    """모서리 c 에서 d1, d2, d3 쪽으로 친 거미줄."""
    m = mat('web', (.5, .5, .48), .9, 0, 0); rnd = random.Random(seed); c = Vector(c); D = [Vector(d1), Vector(d2), Vector(d3)]; o = []; sp = []
    for k in range(6): t = k / 5; q = (D[0].lerp(D[1], t) + D[2] * .55 * math.sin(math.pi * t)).normalized() * r * rnd.uniform(.75, 1.1); sp.append(q); o.append(tube([c, c + q], .0011, m, 4))
    for g in (.25, .42, .6, .78, .93):
        for k in range(5):
            if rnd.random() < .12: continue
            a, b = c + sp[k] * g, c + sp[k + 1] * g; o.append(tube([a, (a + b) / 2 + (c - (a + b) / 2) * .1 + Vector((0, 0, -.012)), b], .0008, m, 4, sub=3))
    return join(o, 'Cobweb')
def grime(p, sx, sy, rot=(0, 0, 0), col=(.03, .024, .018), scale=2.2, lo=.45, hi=.72, a=.8, stretch=(1, 1, 1), fade=False, name='Grime'):
    """때 · 물자국 데칼."""
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*col, 1); b.inputs['Roughness'].default_value = .85; N, L = nt.nodes.new, nt.links.new
    tc = N('ShaderNodeTexCoord'); mp = N('ShaderNodeMapping'); mp.inputs['Scale'].default_value = stretch; L(tc.outputs['Object'], mp.inputs[0]); n = N('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = scale; n.inputs['Detail'].default_value = 8; n.inputs['Roughness'].default_value = .62; L(mp.outputs[0], n.inputs['Vector'])
    r = N('ShaderNodeMapRange'); r.inputs[1].default_value = lo; r.inputs[2].default_value = hi; r.inputs[4].default_value = a; L(n.outputs[0], r.inputs[0]); q = r.outputs[0]
    if fade:
        s = N('ShaderNodeSeparateXYZ'); L(tc.outputs['Generated'], s.inputs[0]); k = N('ShaderNodeMath'); k.operation = 'MULTIPLY'; L(q, k.inputs[0]); L(s.outputs[1], k.inputs[1]); q = k.outputs[0]
    L(q, b.inputs['Alpha']); ob = meshob([(-sx / 2, -sy / 2, 0), (sx / 2, -sy / 2, 0), (sx / 2, sy / 2, 0), (-sx / 2, sy / 2, 0)], [(0, 1, 2, 3)], m); return at(ob, p, rot[2], rot[0], rot[1])

def locker():
    """기존 사물함 복도 그림의 파란 사물함 (앞이 -y)."""
    c = mat('lockerblue', (.085, .18, .27), .8, .1, .6, rust=.5); w, d, h = .8, .52, 2.0
    o = [bx((0, 0, h / 2 + .05), (w, d, h - .1), c, .008), bx((0, -d / 2 - .008, h / 2 + .05), (w - .06, .022, h - .17), c, .006)]
    for sx in (-1, 1):
        for sy in (-1, 1): o.append(bx((sx * (w / 2 - .05), sy * (d / 2 - .05), .05), (.07, .07, .1), c, .005))
    for z0 in (1.62, .32):
        for k in range(5): o.append(bx((0, -d / 2 - .024, z0 + k * .045), (.34, .02, .028), c, .004, (math.radians(28), 0, 0)))
    o += [bx((0, -d / 2 - .024, 1.9), (.16, .01, .055), WHITE(), .003), bx((.27, -d / 2 - .024, 1.08), (.085, .014, .2), GREY(), .006), bx((.27, -d / 2 - .034, 1.1), (.03, .02, .1), STEEL(), .004)]
    for z in (.5, 1.1, 1.7): o.append(bx((-w / 2 + .035, -d / 2 - .02, z), (.02, .02, .09), STEEL(), .003))
    return join(o, 'NightLocker')
def room(WX, D, H):
    """맨 콘크리트 방: 바랜 오프화이트 벽판, 기둥, 바닥 판, 천장 보와 배관."""
    wal = mat('concwall', (.52, .475, .375), .95, 0, .3, mottled=.13); low = mat('conclow', (.30, .275, .22), .95, 0, .3, mottled=.13); flo = mat('concfloor', (.36, .34, .295), .95, 0, .35, mottled=.14); cei = mat('concceil', (.26, .245, .21), .95, 0, .2, mottled=.12); parts = []
    def wallrun(M, L):
        n = max(1, round(L / 1.35)); q = L / n
        for k in range(n):
            x = -L / 2 + q * (k + .5)
            for (z, hh, m) in ((.17, .34, low), (1.52, 2.34, wal)): b = bx((x, .05, z), (q - .012, .1, hh - .012), m, .008); b.data.transform(M); parts.append(b)
        b = bx((0, .1, H / 2), (L, .02, H), INK(), 0); b.data.transform(M); parts.append(b)
        for x in (-L / 2 + .02, L / 2 - .02): b = bx((x, -.03, H / 2), (.22, .16, H), wal, .012); b.data.transform(M); parts.append(b)
    wallrun(Matrix.Translation((0, D, 0)), WX); wallrun(Matrix.Translation((-WX / 2, D / 2, 0)) @ Matrix.Rotation(math.radians(90), 4, 'Z'), D); wallrun(Matrix.Translation((WX / 2, D / 2, 0)) @ Matrix.Rotation(math.radians(-90), 4, 'Z'), D)
    for i in range(3):
        for j in range(3): parts.append(bx((-WX / 2 + WX * (i + .5) / 3, -.6 + (D + .6) * (j + .5) / 3, -.05), (WX / 3 - .012, (D + .6) / 3 - .012, .1), flo, .006))
    parts += [bx((sx * WX / 2, D / 2, -.02), (.3, D + 1, .03), INK(), 0) for sx in (-1, 1)] + [bx((0, D, -.02), (WX, .3, .03), INK(), 0)]
    parts += [bx((0, D / 2 - .3, -.11), (WX + 1, D + 2, .02), INK(), 0), bx((0, D / 2, H + .05), (WX, D + .4, .1), cei, 0)]
    for y in (.75, 2.35): parts += [bx((0, y, H - .035), (WX, .13, .02), STEEL(), .003), bx((0, y, H - .19), (WX, .13, .02), STEEL(), .003), bx((0, y, H - .11), (WX, .03, .15), STEEL(), .003)]
    o = join(parts, 'Room'); return o
