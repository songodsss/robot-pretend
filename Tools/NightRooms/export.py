# 밤 방 네 곳을 게임용 FBX로 내보낸다: python3 export.py
# 방마다 메시 하나(재질 이름 = RoomLayoutBuilder 재질 이름)와 기준점 세 개(Mark_O 원점, Mark_R 오른쪽 1 m, Mark_F 안쪽 1 m).
# 유니티는 기준점을 보고 크기와 방향을 맞추므로 FBX 축 설정에 기대지 않는다.
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
import props, rooms
from mathutils import Matrix
OUT = os.path.join(props.ART, 'Models/NightRooms'); os.makedirs(OUT, exist_ok=True)
def export(name, fn, mirror=False):
    bpy.ops.wm.read_factory_settings(use_empty=True); props.MATS.clear(); fn(); sc = bpy.context.scene; bpy.context.view_layer.update()
    obs = [o for o in sc.objects if o.type == 'MESH']; bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in obs]; bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True); bpy.ops.object.join(); o = bpy.context.view_layer.objects.active; o.name = o.data.name = name
    b = bmesh.new(); b.from_mesh(o.data)
    if mirror: bmesh.ops.transform(b, matrix=Matrix.Diagonal((-1, 1, 1, 1)), verts=b.verts); bmesh.ops.reverse_faces(b, faces=b.faces)
    bmesh.ops.triangulate(b, faces=b.faces); b.to_mesh(o.data); b.free()
    for k, p in (('Mark_O', (0, 0, 0)), ('Mark_R', (1, 0, 0)), ('Mark_F', (0, 1, 0))): e = bpy.data.objects.new(k, None); sc.collection.objects.link(e); e.location = p; e.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx', use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE', bake_anim=False)
    v = o.data.vertices; print('EXPORT', name, len(o.data.polygons), 'tris', [tuple(round(f(q.co[i] for q in v), 2) for f in (min, max)) for i in range(3)], sorted(m.name for m in o.data.materials))
for n, (fn, *_) in rooms.ROOMS.items(): export(n, fn)
export('night_repair_m', rooms.ROOMS['night_repair'][0], True)    # 남쪽에 붙은 정비실은 좌우가 반대다
