# 팩 모델 크기 재기 (Unity 축). 사용: python3 measure_blender.py -- ids.json sizes.json
import bpy,sys,json,mathutils
import os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import fbx_path
ids=json.load(open(sys.argv[-2])); out={}
for mid in ids:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path(mid))
    mn=mathutils.Vector((1e9,)*3);mx=-mn
    for o in bpy.data.objects:
        if o.type!='MESH':continue
        for v in o.data.vertices:
            w=o.matrix_world@v.co; mn=mathutils.Vector(map(min,mn,w)); mx=mathutils.Vector(map(max,mx,w))
    # unity axes: x=-Bx, y=Bz, z=-By
    out[mid]=[round(mx.x-mn.x,3),round(mx.z-mn.z,3),round(mx.y-mn.y,3)]
json.dump(out,open(sys.argv[-1],'w'),indent=0)
