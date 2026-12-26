# 미리보기: 방은 회색 상자로 대신하고, 눈과 빛 효과는 OrdoCore.cs · OrdoEye/OrdoGlow 셰이더와 같은 식으로 흉내 낸다.
import bpy, math, random, os, numpy as np
from mathutils import Vector
from props import bx, prism, mesh, lin
def emit(name, col, k):
    m = bpy.data.materials.new(name); m.use_nodes = True; n = m.node_tree; b = n.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (0, 0, 0, 1); b.inputs['Emission Color'].default_value = (*lin(col), 1); b.inputs['Emission Strength'].default_value = k; return m
def eye_image(open_, look=(0, 0), n=512):
    y, x = np.mgrid[0:n, 0:n] / (n - 1) * 2 - 1; r = np.hypot(x, y); s = lambda a, b, v: (lambda t: t * t * (3 - 2 * t))(np.clip((v - a) / (b - a), 0, 1))
    qx, qy = x - look[0], y - look[1]; q = np.hypot(qx, qy); a = np.arctan2(qy, qx); pr = .09 + .25 * open_
    rim = s(.80, .87, r) * (1 - s(.94, .99, r)); fib = .72 + .28 * np.sin(a * 46 + 5 * np.sin(a * 7)) * np.sin(a * 17 + q * 9); iris = s(pr - .02, pr + .1, q) * (1 - s(.72, .86, r)) * fib * open_
    dot = (1 - s(.0, .16, q)) * (1 - open_); haze = (1 - s(.1, .95, r)) * .10
    c = np.array([1, .05, .035])[None, None] * (rim * (1.5 + open_) + dot * 2.2 + haze)[..., None] + (np.array([1, .11, .05]) * (.4 + .9 * s(.25, .8, q))[..., None]) * iris[..., None] * 1.5
    px = np.ones((n, n, 4), np.float32); px[..., :3] = c; im = bpy.data.images.new('eye', n, n, float_buffer=True); im.colorspace_settings.name = 'Non-Color'; im.pixels.foreach_set(px.ravel()); return im
def run(o, argv, EYE, ER, TEX):
    out = argv[argv.index('preview') + 1]; st = next((s for s in ('asleep', 'climb', 'burst', 'awake') if s in argv), 'awake'); close = 'close' in argv; sc = bpy.context.scene
    m = bpy.data.materials['CoreSteel']; N = m.node_tree; t = N.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(TEX); N.links.new(t.outputs[0], N.nodes['Principled BSDF'].inputs['Base Color'])
    op = {'asleep': 0, 'climb': 0, 'burst': .7, 'awake': 1}[st]
    e = mesh([(-ER, EYE[1], EYE[2] - ER), (ER, EYE[1], EYE[2] - ER), (ER, EYE[1], EYE[2] + ER), (-ER, EYE[1], EYE[2] + ER)], [(0, 1, 2, 3)], 'Rubber'); uv = e.data.uv_layers.new()
    for l in e.data.loops: v = e.data.vertices[l.vertex_index].co; uv.data[l.index].uv = ((v.x / ER + 1) / 2, (v.z - EYE[2]) / ER / 2 + .5)
    em = bpy.data.materials.new('eye'); em.use_nodes = True; nt = em.node_tree; nt.nodes.clear(); a = nt.nodes.new('ShaderNodeEmission'); im = nt.nodes.new('ShaderNodeTexImage'); im.image = eye_image(op, (0, -.08)); a.inputs[1].default_value = .62; nt.links.new(im.outputs[0], a.inputs[0]); q = nt.nodes.new('ShaderNodeOutputMaterial'); nt.links.new(a.outputs[0], q.inputs[0]); e.data.materials.clear(); e.data.materials.append(em)
    random.seed(4)
    if st == 'climb':
        bm = emit('bolt', (1, .25, .2), 14)
        for a0 in (-48, -14, 16, 47):
            pts = []; ang = a0
            for i in range(26):
                z = 1.1 + 3.4 * i / 25; ang += random.uniform(-5, 5) + (0 - ang) * .02; rr = 2.3; pts.append(Vector((rr * math.sin(math.radians(ang)), -rr * math.cos(math.radians(ang)), z)))
            for p, r in zip(pts, pts[1:]): d = r - p; c = prism([(.022, 0), (.022, d.length)], 'Rubber', 5); c.matrix_world = d.to_track_quat('Z', 'Y').to_matrix().to_4x4(); c.location = p; c.data.materials.clear(); c.data.materials.append(bm)
    if st == 'burst':
        n = 160; v = []
        for i in range(n):
            a = 2 * math.pi * i / n; w = .1 + .05 * math.sin(a * 9) * math.sin(a * 23)
            for rr in (3.1 - w * 2.2, 3.1 + .03): v.append((rr * math.cos(a), -4.2, EYE[2] + rr * math.sin(a)))
        w = mesh(v, [(2 * i, 2 * i + 1, (2 * i + 3) % (2 * n), (2 * i + 2) % (2 * n)) for i in range(n)], 'Rubber'); w.data.materials.clear(); w.data.materials.append(emit('wave', (1, .2, .14), 5))
    bpy.data.materials['RedGlow'].node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = 1.2
    # 방 20 x 18 x 10 (코어 = 가운데에서 북쪽), 둘레 캣워크
    for c, s, mt in (((0, -1, -.1), (20, 18, .2), 'ConcreteDark'), ((0, -1, 10.1), (20, 18, .2), 'DarkSteel'), ((0, 8.1, 5), (20, .2, 10), 'DarkSteel'), ((-10.1, -1, 5), (.2, 18, 10), 'DarkSteel'), ((10.1, -1, 5), (.2, 18, 10), 'DarkSteel'),
                     ((0, 6.25, 3.94), (20, 3.5, .12), 'Grate'), ((-7.75, 0, 3.94), (4.5, 9, .12), 'Grate'), ((7.75, 0, 3.94), (4.5, 9, .12), 'Grate')): bx(c, s, mt, 0)
    for x in (-9.6, 9.6):
        for y in (-6, 0, 6): bx((x, y, 5), (.8, .8, 10), 'ConcreteDark', .05)
    for z in (4.5, 5.0): [bx((x, 0, z), (.06, 9, .06), 'DarkSteel', 0) for x in (-5.5, 5.5)]
    def light(p, c, w, s=.3): l = bpy.data.lights.new('L', 'POINT'); l.energy = w; l.color = lin(c); l.shadow_soft_size = s; q = bpy.data.objects.new('L', l); sc.collection.objects.link(q); q.location = p
    light((0, -6.5, 8.6), (.62, .74, .9), 2600, 1.5); light((-7, -3, 7.5), (.5, .62, .8), 1300, 1); light((7, -3, 7.5), (.5, .62, .8), 1300, 1); light((0, EYE[1] - 1.6, EYE[2] - .2), (1, .16, .1), {'asleep': 160, 'climb': 260, 'burst': 2200, 'awake': 700}[st])
    if st == 'climb': light((0, -3, 2.2), (1, .16, .1), 420)
    w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.10, .13, .18, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 1.6
    cam = bpy.data.cameras.new('C'); cam.lens = 24 if close else 17; k = bpy.data.objects.new('C', cam); sc.collection.objects.link(k); A, B = (((1.8, -7.6, 5.5), (0, -1, 5.2)) if close else ((.0, -9.6, 1.65), (0, 0, 4.9)))
    if 'side' in argv: A, B = (8.6, -5.2, 5.5), (0, 0, 4.6)
    k.location = A; k.rotation_euler = (Vector(B) - Vector(A)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = k
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 14; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 3; sc.render.resolution_x = 960; sc.render.resolution_y = 540; sc.view_settings.view_transform = 'Standard'; sc.view_settings.exposure = .35; sc.render.filepath = os.path.abspath(out); bpy.ops.render.render(write_still=True)
