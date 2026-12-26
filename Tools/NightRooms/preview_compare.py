# 공장 벽(부품 보관실 북쪽 벽, 높이 6 m)을 폐기 물품 칸과 같은 재질 · 빛 · 카메라 설정으로 찍는다
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy; bpy.ops.wm.read_factory_settings(use_empty=True)
from props import *
sc = bpy.context.scene; H = 6; wm = packset('w', (1, 1, 1), ('PaintedMetal012', .6, .4, .25)); fm = packset('f', (1, 1, 1), ('Concrete031', .8, .5, .35), True)
for i, x in enumerate((-4, 0, 4)):
    pack('Walls/WallBand_Straight', (x, 3.4, 0), -90, (4, .2, 3), wm); pack('Walls/' + ('TopCables' if i % 2 == 0 else 'TopSimple') + '_Straight', (x, 3.4, 3), -90, (4, 0 if i % 2 else .38, 3), wm); [pack('Platforms/Platform_Metal', (x, y, 0), 0, (4, 4, 0), fm) for y in (1.5, -2.5)]
bx((0, 3.28, .2), (12, .04, .4), 'DarkSteel', 0)
def L(p, w, s, t, s2=None):
    l = bpy.data.lights.new('L', 'AREA'); l.energy = w; l.color = (.97, .98, 1); l.shape = 'RECTANGLE'; l.size = s; l.size_y = s2 or s; o = bpy.data.objects.new('L', l); sc.collection.objects.link(o); o.location = p; o.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
L((.15, 1.0, 2.9), 60, 1.2, (.15, 1.0, 0), .12); L((-4, 1, 2.9), 60, 1.2, (-4, 1, 0), .12); L((4, 1, 2.9), 60, 1.2, (4, 1, 0), .12); L((.1, -1.6, 2.6), 60, 2.4, (0, 3, 1.6))
w = bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.7, .73, .76, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .5
c = bpy.data.cameras.new('C'); c.lens = 20; o = bpy.data.objects.new('C', c); sc.collection.objects.link(o); o.location = (.12, -1.6, 1.62); o.rotation_euler = (Vector((.02, 2.6, 1.6)) - o.location).to_track_quat('-Z', 'Y').to_euler(); sc.camera = o
sc.render.engine = 'CYCLES'; sc.cycles.samples = 20; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4; sc.render.resolution_x = 1280; sc.render.resolution_y = 720; sc.view_settings.view_transform = 'ACES 1.3'; sc.view_settings.exposure = .95; sc.render.filepath = sys.argv[1]; bpy.ops.render.render(write_still=True)
