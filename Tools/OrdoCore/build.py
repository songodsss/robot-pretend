# 오르도 코어(챕터 8, 지하 2층) 모델. 컷신 "오르도의 기억" 영상의 코어를 따라 만든다.
#   python3 build.py                 → 게임용 FBX와 녹슨 철 텍스처
#   python3 build.py preview out.png [asleep|climb|burst|awake] [room|close]  → Blender 미리보기
# 좌표: 원점 = 코어 가운데 바닥, 앞(눈) = -y, 위 = z, 1 = 1 m. 방 높이 10 m.
# 눈동자, 번개, 빛 고리는 모델에 없다. 게임에서 Scripts/World/OrdoCore.cs가 그린다 (눈 자리 = EYE).
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, '../NightRooms'))
import bpy, bmesh, numpy as np
import props
from props import bx, prism, mesh, R
from mathutils import Vector, Matrix
OUT = os.path.join(props.ART, 'Models/OrdoCore'); TEX = os.path.join(OUT, 'CoreSteel.png')
EYE = (0, -2.52, 5.5)      # 눈 유리 가운데 (OrdoCore.cs의 EyeY, EyeZ와 같아야 한다)
EYE_R = 1.0
props.UNITY['CoreSteel'] = (1, 1, 1, .38, .45)
props.UNITY['Void'] = (.01, .01, .01, 0, 0)
props.GLOW['RedGlow'] = (1, .12, .08, 2.6)

def steel_texture(size=1024):
    """이어 붙는 녹슨 철판: 어두운 철 + 갈색 녹 얼룩 + 긁힌 자국."""
    rng = np.random.default_rng(7); f = np.fft.fftfreq(size) * size; k = np.hypot(*np.meshgrid(f, f)); k[0, 0] = 1
    def noise(p, lo=1):
        a = np.fft.ifft2(np.fft.fft2(rng.standard_normal((size, size))) * np.where(k >= lo, k ** -p, 0)).real; return (a - a.mean()) / a.std()
    big, fine, grain = noise(1.7, 2), noise(1.1, 12), noise(.5, 60)
    rust = np.clip((big + .45 * fine - 1.05) * 1.5, 0, 1)[..., None]; pale = np.clip((-big + .4 * fine - 1.2) * 1.2, 0, 1)[..., None]
    base = np.array([.255, .262, .275]); c = base * (1 + .10 * big + .06 * fine + .035 * grain)[..., None]
    c = c * (1 - pale * .5) + np.array([.37, .37, .36]) * pale * .5
    r = np.array([.36, .235, .165]) * (1 + .16 * fine + .07 * grain)[..., None]; c = c * (1 - rust * .85) + r * rust * .85
    im = bpy.data.images.new('CoreSteel', size, size); px = np.ones((size, size, 4), np.float32); px[..., :3] = np.clip(c, 0, 1); im.pixels.foreach_set(px.ravel()); im.filepath_raw = TEX; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

def pol(a, r, z): a = R(a); return Vector((r * math.sin(a), -r * math.cos(a), z))      # 각도 0 = 앞, + = 오른쪽
def panel(a0, a1, z0, z1, r, t=.09, m='CoreSteel', ch=.045, r1=None):
    """몸통에 붙는 휜 철판. 가장자리를 비스듬히 깎는다. r = 안쪽 반지름, t = 두께, r1 = 윗변 반지름."""
    r1 = r if r1 is None else r1; n = max(1, round(abs(a1 - a0) / 9)); da = math.degrees(ch / r); v = []
    for (o, inset) in ((-.05, 0), (t - ch * .7, 0), (t, 1)):
        for z, rr in ((z0 + ch * inset, r), (z1 - ch * inset, r1)):
            for i in range(n + 1): v.append(pol(a0 + da * inset + (a1 - a0 - 2 * da * inset) * i / n, rr + o, z))
    k = n + 1; L = lambda l, j, i: (l * 2 + j) * k + i; f = [(L(2, 0, i), L(2, 0, i + 1), L(2, 1, i + 1), L(2, 1, i)) for i in range(n)]
    for l in (0, 1):
        f += [(L(l, 0, i), L(l, 0, i + 1), L(l + 1, 0, i + 1), L(l + 1, 0, i)) for i in range(n)] + [(L(l, 1, i), L(l + 1, 1, i), L(l + 1, 1, i + 1), L(l, 1, i + 1)) for i in range(n)]
        f += [(L(l, 0, 0), L(l + 1, 0, 0), L(l + 1, 1, 0), L(l, 1, 0)), (L(l, 0, n), L(l, 1, n), L(l + 1, 1, n), L(l + 1, 0, n))]
    f += [(L(0, 0, i), L(0, 1, i), L(0, 1, i + 1), L(0, 0, i + 1)) for i in range(n)]; return mesh(v, f, m)
def rivet(a, z, r, s=.032): return prism([(s, 0), (s * .8, s * .6)], 'DarkSteel', 6, pol(a, r, z), (R(90), 0, R(a)))
def riveted(a0, a1, z0, z1, r, t=.09, **k):
    panel(a0, a1, z0, z1, r, t, **k); d = math.degrees(.13 / r)
    for a in (a0 + d, a1 - d):
        for z in (z0 + .13, z1 - .13): rivet(a, z, r + t)
def box_at(a, r, z, s, m, ch=None): return bx(pol(a, r, z), s, m, ch, rot=(0, 0, R(a)))
def tube(pts, r, m, n=8, steps=7):
    """점들을 부드럽게 지나는 둥근 관 (캣멀롬)."""
    P = [Vector(p) for p in pts]; P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]; C = []
    for i in range(1, len(P) - 2):
        a, b, c, d = P[i - 1:i + 3]
        for s in range(steps): t = s / steps; C.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    C.append(P[-2]); v = []; u = Vector((0, 0, 1))
    for i, p in enumerate(C):
        t = (C[min(i + 1, len(C) - 1)] - C[max(i - 1, 0)]).normalized(); s = t.cross(u if abs(t.dot(u)) < .95 else Vector((1, 0, 0))).normalized(); u = s.cross(t).normalized()
        v += [p + (s * math.cos(2 * math.pi * k / n) + u * math.sin(2 * math.pi * k / n)) * r for k in range(n)]
    q = len(C); return mesh(v, [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(q - 1) for k in range(n)] + [tuple(range(n)), tuple((q - 1) * n + k for k in range(n))], m)
def clamp(p, q, r): d = (Vector(q) - Vector(p)).normalized(); o = prism([(r, -.05), (r, .05)], 'DarkSteel', 8); o.data.transform(Matrix.Translation(p) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()); return o
def lathe(prof, m, n=40, c=(0, 0, 0), rot=(0, 0, 0)): return prism(prof, m, n, c, rot)

def core():
    # ---- 받침 (0 ~ 1 m, 부딪히는 원기둥 반지름 3.2)
    lathe([(3.15, 0), (3.15, .3), (3.0, .42), (2.75, .42), (2.6, .95), (2.45, 1.0)], 'DarkSteel')
    for a in range(0, 360, 45):
        if a: bx(pol(a, 2.78, .5), (.85, .7, 1.0), 'CoreSteel', .06, rot=(0, 0, R(a)), top=(.72, .45), shift=(0, .18))
        panel(a + 13, a + 32, .47, .9, 2.68, .05, 'CoreSteel')
    bx((0, -2.85, .42), (1.25, .5, .84), 'CoreSteel', .06, top=(.9, .6), shift=(0, .1)); bx((0, -3.08, .4), (.8, .06, .4), 'DarkSteel', .02)
    # ---- 속 몸통
    lathe([(2.0, .9), (2.0, 3.55), (1.72, 3.62), (1.72, 4.0), (1.95, 4.08), (1.95, 7.6), (1.75, 7.9), (1.75, 9.3)], 'Rubber')
    # ---- 아래 통: 앞판(환기구) + 양옆 불빛 기둥 + 철판
    r = 2.0
    riveted(-20, 20, 1.05, 3.5, r, .11); panel(-9.5, 9.5, 1.95, 2.85, r + .1, .05, 'DarkSteel'); panel(-7.8, 7.8, 2.05, 2.75, r + .11, .045, 'Rubber', .01)
    for i in range(6): box_at(0, r + .17, 2.12 + i * .112, (.5, .07, .05), 'DarkSteel', .012)
    for s in (-1, 1):
        lo, hi = sorted((s * 21, s * 33)); panel(lo, hi, 1.05, 3.5, r - .02, .04, 'Rubber', .02)
        for i in range(12):
            if i % 4 != 3: box_at(s * 27, r + .05, 1.42 + i * .17, (.24, .05, .055), 'RedGlow', 0)
        for z in (1.2, 3.38): box_at(s * 27, r + .05, z, (.38, .1, .16), 'DarkSteel', .03)
    for a0, a1 in ((34, 66), (67, 113), (114, 150), (151, 209), (210, 246), (247, 293), (294, 326)):
        riveted(a0, a1, 1.05, 2.22, r, .11); riveted(a0, a1, 2.26, 3.5, r, .11 if a1 - a0 < 40 else .15)
    for a in (90, 180, 270):
        panel(a - 12, a + 12, 2.45, 3.3, r + .14, .05, 'DarkSteel'); [box_at(a, r + .22, 2.56 + i * .13, (.66, .07, .055), 'Rubber', .01) for i in range(6)]
    # ---- 잘록한 목: 세로 갈비
    for a in range(0, 360, 15): box_at(a, 1.8, 3.8, (.16, .2, .44), 'DarkSteel', .03)
    lathe([(2.1, 3.5), (2.16, 3.54), (2.16, 3.62), (2.05, 3.66)], 'DarkSteel'); lathe([(2.0, 3.96), (2.14, 4.0), (2.14, 4.1), (2.0, 4.14)], 'DarkSteel')
    # ---- 위 통: 눈 둘레 철판 + 옆판
    r = 1.95
    for s in (-1, 1):
        for a0, a1, z0, z1 in ((13, 36, 4.16, 4.72), (37, 60, 4.16, 5.2), (37, 60, 5.24, 6.75), (13, 36, 6.6, 7.5), (37, 60, 6.79, 7.5)): lo, hi = sorted((s * a0, s * a1)); riveted(lo, hi, z0, z1, r, .12)
        for a0, a1 in ((114, 146), (147, 179)): lo, hi = sorted((s * a0, s * a1)); riveted(lo, hi, 4.16, 5.8, r, .1); riveted(lo, hi, 5.84, 7.5, r, .12)
        # 양옆에 튀어나온 상자(귀)와 굽은 관
        lo, hi = sorted((s * 62, s * 112)); riveted(lo, hi, 4.16, 7.5, r, .08)
        o = bx((s * 2.28, 0, 5.75), (.62, 1.5, 1.9), 'CoreSteel', .14); bx((s * 2.6, 0, 5.75), (.08, .95, 1.3), 'DarkSteel', .03); [bx((s * 2.65, 0, 5.3 + i * .18), (.06, .8, .07), 'Rubber', .01) for i in range(6)]
        bx((s * 2.3, 0, 6.85), (.45, 1.1, .35), 'DarkSteel', .06); bx((s * 2.3, 0, 4.65), (.45, 1.1, .35), 'DarkSteel', .06)
        # 눈을 잡아 주는 집게
        bx((s * 1.52, -1.98, 5.5), (.5, .62, .75), 'CoreSteel', .09, rot=(0, 0, R(s * 30))); bx((s * 1.36, -2.32, 5.5), (.3, .3, .42), 'DarkSteel', .05, rot=(0, 0, R(s * 24)))
        for y, k in ((-1.0, 1), (.95, 1.1)):
            p = [(s * 1.85, y, 4.45), (s * 2.32 * k, y * 1.15, 4.35), (s * 2.42 * k, y * 1.2, 3.7), (s * 2.3 * k, y * 1.15, 3.1), (s * 1.9, y, 2.95)]; tube(p, .12, 'Rubber'); clamp(p[2], p[3], .165); clamp(p[1], p[0], .165)
        # 바닥으로 내려가는 굵은 관: 앞, 옆, 뒤
        for a, zz, b, l in ((44, 1.75, 50, 4.15), (74, 1.5, 78, 4.3), (125, 1.7, 122, 4.3), (158, 1.5, 152, 4.2)):
            a *= s; b *= s; p = [pol(a, 1.95, zz), pol(a, 2.5, zz + .06), pol((a + b) / 2, 3.08, zz - .45), pol(b, 3.42, .55), pol(b + s * 3, 3.75, .17), pol(b + s * 9, l, .13)]
            tube(p, .15, 'Rubber'); clamp(p[0], p[1], .26); clamp(p[1], p[2], .195); clamp(p[3], p[4], .195)
    panel(-12, 12, 4.16, 4.36, r, .1); panel(-12, 12, 6.86, 7.5, r, .16); bx((0, -2.12, 4.28), (.62, .2, .3), 'DarkSteel', .05); bx((0, -2.13, 6.98), (.75, .2, .34), 'CoreSteel', .05)
    # ---- 눈 테두리: 두꺼운 고리 (유리는 게임이 그린다)
    def ring(prof, m, n=48):
        k = len(prof); v = [(EYE[0] + q * math.cos(2 * math.pi * i / n), y, EYE[2] + q * math.sin(2 * math.pi * i / n)) for i in range(n) for q, y in prof]
        return mesh(v, [(i * k + j, i * k + (j + 1) % k, ((i + 1) % n) * k + (j + 1) % k, ((i + 1) % n) * k + j) for i in range(n) for j in range(k)], m)
    ring([(1.0, -1.7), (1.0, -2.6), (1.07, -2.68), (1.2, -2.68), (1.4, -2.42), (1.46, -2.3), (1.46, -1.4), (1.0, -1.4)], 'CoreSteel')
    ring([(.985, -2.54), (.985, -2.63), (1.045, -2.66), (1.045, -2.54)], 'DarkSteel')
    lathe([(1.02, 0), (1.02, .05)], 'Void', 48, (0, -2.45, EYE[2]), (R(90), 0, 0))
    for i in range(8): a = math.pi * (i + .5) / 4; prism([(.055, 0), (.045, .035)], 'DarkSteel', 6, (1.3 * math.cos(a), -2.54, EYE[2] + 1.3 * math.sin(a)), (R(90), 0, 0))
    # ---- 어깨와 뚜껑
    for a in range(0, 360, 36): panel(a + .8, a + 35.2, 7.56, 8.3, 1.97, .1, r1=1.66); box_at(a, 1.98, 7.95, (.12, .16, .8), 'DarkSteel', .03)
    lathe([(1.82, 8.28), (1.86, 8.34), (1.86, 8.5), (1.7, 8.56)], 'DarkSteel')
    for a in range(0, 360, 20): box_at(a, 1.62, 8.75, (.2, .22, .42), 'DarkSteel', .03)
    lathe([(1.95, 8.95), (2.05, 9.03), (2.05, 9.5), (1.85, 9.72), (1.6, 10.0)], 'CoreSteel')
    for a in range(0, 360, 60): box_at(a + 30, 2.03, 9.25, (.36, .16, .52), 'DarkSteel', .04)
    # 천장으로 휘어 올라가는 케이블
    for a, q in ((28, 3.6), (68, 4.1), (112, 3.7), (155, 4.2), (205, 3.7), (248, 4.2), (292, 3.8), (332, 3.6)):
        tube([pol(a, 1.75, 8.1), pol(a, 2.35, 8.0), pol(a + 4, (q + 2.4) / 2, 8.5), pol(a + 7, q, 10.02)], .085, 'Rubber', 6, 6)

def finish(name):
    """한 메시로 합치고 UV: 옆면은 원통, 나머지는 위에서 본 판 (4 m에 텍스처 한 장)."""
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']; bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in obs]; bpy.context.view_layer.objects.active = obs[0]; bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = o.data.name = name; b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.triangulate(b, faces=b.faces); uv = b.loops.layers.uv.verify()
    for f in b.faces:
        c = f.calc_center_median(); n = f.normal; a0 = math.atan2(c.x, -c.y); side = abs(n.z) < .7; front = c.y < -2.0 and abs(c.x) < 1.6 and 4 < c.z < 7
        for l in f.loops:
            p = l.vert.co
            if front: q = (p.x, p.z)
            elif side: a = math.atan2(p.x, -p.y); a += 2 * math.pi * round((a0 - a) / (2 * math.pi)); q = (a * 2.0, p.z)
            else: q = (p.x, p.y)
            l[uv].uv = (q[0] / 4, q[1] / 4)
    b.to_mesh(o.data); b.free(); return o

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True); bpy.ops.wm.read_factory_settings(use_empty=True)
    if 'preview' in sys.argv:
        import core_preview; core(); o = finish('ordo_core'); core_preview.run(o, sys.argv, EYE, EYE_R, TEX); sys.exit()
    steel_texture(); core(); o = finish('ordo_core'); sc = bpy.context.scene; o.select_set(True)
    for k, p in (('Mark_O', (0, 0, 0)), ('Mark_R', (1, 0, 0)), ('Mark_F', (0, 1, 0))): e = bpy.data.objects.new(k, None); sc.collection.objects.link(e); e.location = p; e.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/ordo_core.fbx', use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE', bake_anim=False)
    print('EXPORT', len(o.data.polygons), 'tris', [tuple(round(f(q.co[i] for q in o.data.vertices), 2) for f in (min, max)) for i in range(3)], sorted(m.name for m in o.data.materials))
