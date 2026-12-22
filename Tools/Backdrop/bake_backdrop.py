"""
바깥 풍경용 가벼운 모델 굽기 (Blender bpy).
무료 팩 원본(Kenney City Kit Industrial, Quaternius Stylized Nature MegaKit, 둘 다 CC0)에서 풍경에 쓸 모델만 골라
  1) 텍스처 색을 꼭짓점 색으로 굽고 (Kenney: UV 위치의 colormap 색 / 자연: 재질마다 텍스처 평균색)
  2) 멀리서만 보이니 면 수를 줄이고 (나무 3,000 → 약 300)
  3) Assets/RobotPretend/Art/Packs/Backdrop/{이름}.fbx 로 내보낸다.
Unity의 Editor/Backdrop.cs가 이 메시들을 한 덩어리로 합쳐 RobotPretend/Backdrop 셰이더로 그린다.

실행: python3 bake_backdrop.py <kenney 폴더> <nature 폴더> <출력 폴더>
  kenney 폴더 = 압축을 푼 "Models/FBX format", nature 폴더 = 압축을 푼 팩의 맨 위 (FBX (Unity), Textures 가 들어 있는 곳)
"""
import bpy, sys, os, math

KENNEY = {  # 이름: 목표 삼각형 수
    **{f"building-{c}": 700 for c in "abcdefghijklmnopqrst"},
    "chimney-large": 160, "chimney-medium": 160, "chimney-basic": 120,
    "detail-tank-large": 200, "water-tower": 260,
}
NATURE = {"CommonTree_1": 320, "CommonTree_2": 320, "CommonTree_3": 320, "Pine_1": 260, "Pine_2": 260, "Pine_3": 260, "Bush_Common": 120}
NATURE_TEX = {"Bark_NormalTree": "Bark_NormalTree.png", "Leaves_NormalTree": "Leaves_NormalTree.png", "Leaves_Pine": "Leaf_Pine.png",
              "Leaves": "Leaves.png", "Bark_DeadTree": "Bark_DeadTree.png", "Leaves_TwistedTree": "Leaves_TwistedTree.png"}

def load_pixels(path):
    img = bpy.data.images.load(path, check_existing=True)
    w, h = img.size
    return w, h, list(img.pixels)

def sample(px, u, v):
    w, h, p = px
    x = min(w - 1, max(0, int((u % 1.0) * w))); y = min(h - 1, max(0, int((v % 1.0) * h)))
    i = (y * w + x) * 4
    return p[i], p[i + 1], p[i + 2]

def average(px):
    w, h, p = px
    r = g = b = n = 0.0
    for i in range(0, len(p), 4 * 7):  # 7픽셀마다 (빠르게)
        a = p[i + 3]
        if a < 0.5: continue
        r += p[i]; g += p[i + 1]; b += p[i + 2]; n += 1
    return (r / n, g / n, b / n) if n else (0.5, 0.5, 0.5)

def bake(src, name, target, colors_for, out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=src)
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    me = o.data
    ca = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    uv = me.uv_layers.active.data if me.uv_layers.active else None
    for poly in me.polygons:
        mat = me.materials[poly.material_index].name if me.materials else ""
        for li in poly.loop_indices:
            u, v = (uv[li].uv[0], uv[li].uv[1]) if uv else (0.5, 0.5)
            r, g, b = colors_for(mat, u, v)
            ca.data[li].color = (r, g, b, 1.0)
    me.color_attributes.active_color = ca
    # 재질은 필요 없다 (Unity에서 풍경 셰이더 하나로 그린다)
    me.materials.clear()
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    if tris > target:
        m = o.modifiers.new("dec", "DECIMATE"); m.ratio = max(0.02, target / tris)
        bpy.ops.object.modifier_apply(modifier="dec")
    after = sum(len(p.vertices) - 2 for p in o.data.polygons)
    dims = [round(x, 2) for x in o.dimensions]
    bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + ".fbx"), use_selection=True, colors_type="SRGB",
                             apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
                             mesh_smooth_type="FACE", add_leaf_bones=False, path_mode="STRIP")
    print(f"{name}: {tris} -> {after} tris, size {dims}")

def main():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    kdir, ndir, out = a[0], a[1], a[2]
    os.makedirs(out, exist_ok=True)
    cmap = load_pixels(os.path.join(kdir, "Textures", "colormap.png"))
    for name, t in KENNEY.items():
        bake(os.path.join(kdir, name + ".fbx"), name, t, lambda mat, u, v: sample(cmap, u, v), out)
    avg = {}
    for mat, f in NATURE_TEX.items():
        p = os.path.join(ndir, "Textures", f)
        if os.path.exists(p): avg[mat] = average(load_pixels(p))
    def nat_col(mat, u, v):
        for k, c in avg.items():
            if mat.startswith(k): return c
        return (0.3, 0.45, 0.22) if "Leaf" in mat or "Leaves" in mat else (0.35, 0.26, 0.18)
    for name, t in NATURE.items():
        bake(os.path.join(ndir, "FBX (Unity)", name + ".fbx"), name, t, nat_col, out)

if __name__ == "__main__":
    main()
