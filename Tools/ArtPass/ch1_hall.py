"""챕터 1 조립 라인 홀(28 x 20, 가운데 원점) 아트 패스 배치 데이터.
Unity 좌표(1 = 1 m, y 위). 결과: Assets/RobotPretend/Data/ArtPass/ch1_hall.json
- items: 팩 모델 (m = 팩/경로, c = 바운딩 박스 바닥 가운데 목표 위치, yaw, s = 배율, flip = 위아래 뒤집기)
- hide: 이 영역 안에서 이름이 맞는 기존 상자 렌더러는 끈다 (충돌체는 그대로)
- lights: 기존 조명 이름 앞부분 → 세기·범위 다시 맞추기, add = 새 조명
사용: python3 Tools/ArtPass/ch1_hall.py [sizes.json]
"""
import json, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "../../Assets/RobotPretend/Data/ArtPass/ch1_hall.json")
SIZES_PATH = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "sizes.json")
SIZES = json.load(open(SIZES_PATH)) if os.path.exists(SIZES_PATH) else {}

items = []
def put(m, x, y, z, yaw=0, s=1, flip=False, mat=None, tint=None, col=False, face=None):
    """face = 벽 면이 볼 방향 [dx, dz]. 모델 원점은 늘 면 쪽에 있어서, Unity가 반대로 놓으면 180도 돌려 맞춘다.
    col = 바운딩 박스 충돌체를 붙인다 (기존 상자 충돌체가 없는 새 물건)."""
    sv = [s, s, s] if isinstance(s, (int, float)) else s
    it = {"m": m, "c": [round(x, 3), round(y, 3), round(z, 3)], "yaw": yaw, "s": [round(v, 3) for v in sv]}
    if tint: it["tint"] = tint
    if flip: it["flip"] = True
    if mat: it["mat"] = mat
    if col: it["col"] = True
    if face: it["face"] = face
    items.append(it)

def box(x, y, z, sx, sy, sz, mat, yaw=0):
    """단순 상자 (띠, 줄무늬). mat = 씬 빌더의 머티리얼 이름 (Mustard, SafetyYellow, DarkSteel ...)"""
    items.append({"box": [round(sx, 3), round(sy, 3), round(sz, 3)], "c": [round(x, 3), round(y, 3), round(z, 3)], "yaw": yaw, "mat": mat})

def size(m, yaw=0):
    sx, sy, sz = SIZES.get(m, [4, 3, 0.2])
    return (sz, sy, sx) if yaw % 180 == 90 else (sx, sy, sz)

W, D, WALL_T = 28.0, 20.0, 0.3
HX, HZ = W / 2, D / 2

# ---- 바닥: 4 m 판. 가운데 통로 줄은 어두운 판 ----
for ix in range(7):
    for iz in range(5):
        x, z = -12 + ix * 4, -8 + iz * 4
        put("Q/Platforms/Platform_DarkPlates" if iz == 2 else "Q/Platforms/Platform_Metal", x, 0.005, z)

# ---- 벽 ----
def wall_row(models, axis, line, inward_sign, coords, yaw, top=True, skip=()):
    for i, c in enumerate(coords):
        if c in skip: continue
        m = models[i % len(models)]
        t = size(m, yaw)
        thick = t[0] if axis == "x" else t[2]
        off = line - inward_sign * 0 + inward_sign * (WALL_T / 2 + thick / 2)
        f = [inward_sign, 0] if axis == "x" else [0, inward_sign]
        if axis == "x": put(m, off, 0, c, yaw, face=f)
        else: put(m, c, 0, off, yaw, face=f)
        if top:
            tm = "Q/Walls/TopCables_Straight" if i % 2 == 0 else "Q/Walls/TopSimple_Straight"
            tt = size(tm, yaw); tth = tt[0] if axis == "x" else tt[2]
            o2 = line + inward_sign * (WALL_T / 2 + tth / 2)
            if axis == "x": put(tm, o2, 3.0, c, yaw, face=f)
            else: put(tm, c, 3.0, o2, yaw, face=f)

xs = [-12, -8, -4, 0, 4, 8, 12]
zs = [-8, -4, 0, 4, 8]
# 북쪽 (z = +10), 안쪽은 -z. yaw -90 = 면이 -z
wall_row(["Q/Walls/WallBand_Straight", "Q/Walls/WallAstra_Straight"], "z", HZ, -1, xs, -90)
# 서쪽 (x = -14), 안쪽 +x. yaw 180
wall_row(["Q/Walls/WallAstra_Straight", "Q/Walls/WallBand_Straight"], "x", -HX, +1, zs, 180)
# 동쪽 (x = +14), 안쪽 -x. yaw 0. 가운데(z 0)는 창고 문
wall_row(["Q/Walls/WallBand_Straight", "Q/Walls/WallAstra_Straight"], "x", HX, -1, zs, 0, skip=(0,))
dt = size("Q/Platforms/Door_Frame_Square", 90)
put("Q/Platforms/Door_Frame_Square", HX - 0.05, 0, 0, 90)
# 남쪽 (z = -10) 관측창: 창문 벽. 면이 +z → yaw 90
wall_row(["Q/Walls/WallWindow_Straight"], "z", -HZ, +1, xs, 90)

# ---- 벽 아래 머스터드 띠 (1막 색) ----
box(0, 0.2, HZ - 0.32, W - 0.6, 0.4, 0.06, "Mustard")
box(-HX + 0.32, 0.2, 0, 0.06, 0.4, D - 0.6, "Mustard")
box(HX - 0.32, 0.2, -6.0, 0.06, 0.4, 7.4, "Mustard")
box(HX - 0.32, 0.2, 6.0, 0.06, 0.4, 7.4, "Mustard")
# 통로 바닥 안전선 (기존 Stripe는 끄고 굵게 다시)
for z in (1.75, -1.75):
    box(-1, 0.012, z, 25, 0.02, 0.16, "SafetyYellow")
# 컨베이어 앞 노란 경계선
for cz in (4.6, -4.6):
    for cx in (-6.5, 5.5):
        box(cx, 0.012, cz - (0.8 if cz > 0 else -0.8), 9.2, 0.02, 0.08, "SafetyYellow")

# ---- 기둥 4개 (숨을 곳) ----
for x, z in [(-3, 7.6), (5, 7.6), (-3, -7.6), (5, -7.6)]:
    put("Q/Columns/Column_Pipes", x, 0, z)
    box(x, 0.08, z, 0.98, 0.16, 0.98, "Mustard")

# ---- 천장: 5 m 높이, 판을 뒤집어 덮고 4 m마다 보 ----
for ix in range(7):
    for iz in range(5):
        put("Q/Platforms/Platform_Simple", -12 + ix * 4, 5.0, -8 + iz * 4, flip=True, tint=[0.32, 0.33, 0.36])
# ---- 컨베이어 (기존 위치: x -6.5 / 5.5, z ±4.6, 길이 9). 키트 조각 4개를 늘려서 ----
CONV = "K/conveyor-long-stripe-sides"
for cz in (4.6, -4.6):
    for cx in (-6.5, 5.5):
        for k in range(4):
            x = cx - 4.5 + 2.25 * (k + 0.5)
            put(CONV, x, 0, cz, 0, s=[1.125, 2.1, 1.2], tint=[0.6, 0.62, 0.66])
    # 줄 끝 기계 (부품이 나오고 들어가는 곳)
    put("K/machine-window", -12.2, 0, cz, 90, s=1.5, col=True)
    put("K/machine-connection-pipe", 11.4, 0, cz, -90, s=1.5, col=True)
# ---- 상자 · 통 (기존 crate_stack / crate_single 자리) ----
for x, z, yaw in [(-8.4, 7.4, 0), (-6, 7.4, 90), (1, 8.4, 0), (-6, -8.4, 0), (11.2, -7.2, 0)]:
    put("Q/Props/Prop_Crate4", x, 0, z, yaw, s=1.2)
    put("Q/Props/Prop_Crate4", x + 0.3, 1.34, z - 0.1, yaw + 20, s=1.0)
for x, z, yaw in [(9, 8.6, 15), (10.2, 8.4, -10), (8, -8.6, 30)]:
    put("K/box-large", x, 0, z, yaw, s=1.0, col=True)
for x, z in [(12.6, 8.8), (13.2, 8.0), (-13.0, -6.5), (12.8, -9.0)]:
    put("Q/Props/Prop_Barrel_Large", x, 0, z, 0, s=1.3, col=True)
put("Q/Props/Prop_Computer", 12.9, 0, 3.2, 90, col=True)
put("Q/Props/Prop_Computer", 12.9, 0, -3.2, 90, col=True)
for x in (-1.4, 0.4):
    put("K/warning-orange", x, 0, 1.4, 0)

# ---- 벽 위 배관 ----
for x in xs:
    put("Q/Props/Prop_PipeHolder", x, 3.6, HZ - 0.9, 0)

# ---- 천장 등: 기존 점광원 자리(x ±3.5/±10.5, z -6.5/0/6.5)에 등 모델 ----
for x in (-10.5, -3.5, 3.5, 10.5):
    for z in (-6.5, 0.0, 6.5):
        put("Q/Props/Prop_Light_Wide", x, 4.32, z, 0, s=1.2)

hide = {
    "region": {"center": [0, 3, 0], "size": [29.5, 7, 21.5]},
    "names": ["Floor_Hall", "Stripe_N", "Stripe_S", "Pillar", "Conveyor/Belt", "Conveyor/Body", "Conveyor/RailL", "Conveyor/RailR", "HallLamp_Panel", "HallLamp_Housing",
              "HallLamp_Cable", "WindowS_Low", "WindowS_Top", "WindowS_Mullion", "WindowS_Sill", "crate_stack", "crate_single"],
    "prefixes": ["Kit_Hall_"],
}
lights = {
    "set": [
        {"prefix": "HallLamp", "intensity": 5.0, "range": 12.0, "color": [0.92, 0.96, 1.0]},
        {"prefix": "TaskLight", "intensity": 3.0, "range": 6.0},
    ],
    "add": [
        # 벽에 닿는 낮은 머스터드 빛 (색 포인트), 기계 쪽 청록 표시등
        {"type": "point", "p": [-12.0, 1.4, 4.6], "color": [0.3, 0.9, 1.0], "intensity": 2.5, "range": 4.5},
        {"type": "point", "p": [-12.0, 1.4, -4.6], "color": [0.3, 0.9, 1.0], "intensity": 2.5, "range": 4.5},
        {"type": "point", "p": [11.4, 1.6, 4.6], "color": [1.0, 0.72, 0.3], "intensity": 2.5, "range": 4.5},
        {"type": "point", "p": [11.4, 1.6, -4.6], "color": [1.0, 0.72, 0.3], "intensity": 2.5, "range": 4.5},
        {"type": "point", "p": [-6.0, 3.0, 0.0], "color": [1.0, 0.25, 0.2], "intensity": 1.5, "range": 4.0},
        {"type": "point", "p": [6.0, 3.0, 0.0], "color": [1.0, 0.25, 0.2], "intensity": 1.5, "range": 4.0},
    ],
}
data = {"name": "ch1_hall", "sizes": {k: SIZES[k] for k in sorted(set(i["m"] for i in items if "m" in i)) if k in SIZES}, "items": items, "hide": hide, "lights": lights,
        "env": {"ambientSky": [0.36, 0.39, 0.44], "ambientEquator": [0.25, 0.26, 0.28], "ambientGround": [0.12, 0.12, 0.12],
                "fogColor": [0.11, 0.12, 0.14], "fogStart": 18, "fogEnd": 70, "sun": 0.15}}
if __name__ == "__main__":
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    json.dump(data, open(OUT, "w"), ensure_ascii=False, indent=1)
    print(len(items), "items;", len(set(i["m"] for i in items if "m" in i)), "models")
    json.dump(sorted(set(i["m"] for i in items if "m" in i)), open(os.path.join(HERE, "ids.json"), "w"))
