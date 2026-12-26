# -*- coding: utf-8 -*-
"""
맵 그림(art/environment/*.png)을 보고 만든 방 배치 데이터 생성기.
실행: python3 Tools/Rooms/rooms_gen.py  ->  Assets/RobotPretend/Data/Rooms/rooms.json
Unity 메뉴 "Robot Pretend/3. 방 디자인 씬 만들기"가 이 JSON을 읽어 씬을 만든다.

좌표: 1 unit = 1 m. 방마다 origin(월드) 기준 로컬 좌표. x 0..w, z 0..d, 바닥 y=0.
층 높이: B2 -14, B1 -7, 1F 0, 2F 7, 3F 14, 옥상 21.
"""
import json, math, os

FLOOR = {"B2": -14, "B1": -7, "1F": 0, "2F": 7, "3F": 14, "R": 21, "T": 45}   # T = 방송탑 꼭대기

# ---------------------------------------------------------------- 기본 조각
def box(p, s, mat, r=None, col=True, name=""):
    e = {"t": "box", "p": list(p), "s": list(s), "mat": mat}
    if r: e["r"] = list(r)
    if not col: e["nocol"] = True
    if name: e["name"] = name
    return e

def cyl(p, radius, h, mat, axis="y", col=True, name=""):
    e = {"t": "cyl", "p": list(p), "s": [radius * 2, h, radius * 2], "mat": mat, "axis": axis}
    if not col: e["nocol"] = True
    if name: e["name"] = name
    return e

def kit(m, p, yaw=0, fb=(1, 1, 1)):
    return {"t": "kit", "m": m, "p": list(p), "r": [0, yaw, 0], "s": list(fb)}

def light(p, c=(1, .95, .85), rng=10, i=1.2, spot=None):
    e = {"t": "light", "p": list(p), "c": list(c), "range": rng, "i": i}
    if spot: e["kind"] = "spot"; e["r"] = list(spot)
    return e

def marker(kind, p, label="", yaw=0):
    return {"t": "marker", "kind": kind, "p": list(p), "r": [0, yaw, 0], "label": label}

WARM = (1, .82, .55); COOL = (.85, .93, 1); RED = (1, .2, .15); CYAN = (.3, .9, 1); ORANGE = (1, .55, .2)

# ---------------------------------------------------------------- 방 껍데기
def slab(cx, cy, cz, sx, sy, sz, mat, hole=None, name="Slab"):
    """판 하나. hole = (x, z, 폭, 깊이) 이면 그 자리를 비우고 네 조각으로 만든다."""
    if not hole: return [box((cx, cy, cz), (sx, sy, sz), mat, name=name)]
    hx, hz, hw, hd = hole
    x0, x1, z0, z1 = cx - sx / 2, cx + sx / 2, cz - sz / 2, cz + sz / 2
    a0, a1, b0, b1 = hx - hw / 2, hx + hw / 2, hz - hd / 2, hz + hd / 2
    o = []
    if a0 > x0: o.append(box(((x0 + a0) / 2, cy, cz), (a0 - x0, sy, sz), mat, name=name))
    if x1 > a1: o.append(box(((a1 + x1) / 2, cy, cz), (x1 - a1, sy, sz), mat, name=name))
    if b0 > z0: o.append(box((hx, cy, (z0 + b0) / 2), (hw, sy, b0 - z0), mat, name=name))
    if z1 > b1: o.append(box((hx, cy, (b1 + z1) / 2), (hw, sy, z1 - b1), mat, name=name))
    return o

def shell(w, d, h, doors=None, ceiling=True, wall="OffWhite", floor="Concrete", low=None,
          lights=True, lc=COOL, li=1.1, pil=True, ceil_hole=None, floor_hole=None):
    """doors: {"N"/"S"/"E"/"W": [(중심, 폭, 높이), ...]}  N = z=d 쪽, S = z=0, W = x=0, E = x=w.
    low: 낮은 벽(그림의 잘린 앞벽처럼 허리 높이) 대신 쓸 면 목록 — 게임에선 전부 막힌 벽이라 기본 None."""
    doors = doors or {}
    out = slab(w / 2, -0.15, d / 2, w + 0.6, 0.3, d + 0.6, floor, floor_hole, "Floor")
    T = 0.3
    for side in "NSWE":
        length = w if side in "NS" else d
        ops = sorted(doors.get(side, []))
        hh = h if not (low and side in low) else 1.2
        # 문 = (중심, 폭, 높이[, 바닥에서 띄운 높이]). 벽을 세로 띠로 잘라 문이 없는 부분만 세운다.
        ops = [tuple(o) + (0,) if len(o) == 3 else tuple(o) for o in ops]
        cuts = sorted({0.0, float(length)} | {max(0, min(length, c - ow / 2)) for (c, ow, oh, oy) in ops} | {max(0, min(length, c + ow / 2)) for (c, ow, oh, oy) in ops})
        segs = []
        for a, b in zip(cuts, cuts[1:]):
            m = (a + b) / 2
            holes = sorted((oy, min(hh, oy + oh)) for (c, ow, oh, oy) in ops if c - ow / 2 <= m <= c + ow / 2)
            y = 0.0
            for (h0, h1) in holes:
                if h0 > y: segs.append((a, b, y, h0))
                y = max(y, h1)
            if y < hh: segs.append((a, b, y, hh))
        ops = [(c, ow, oh) for (c, ow, oh, oy) in ops]
        for (a, b, y0, y1) in segs:
            if b - a < 0.05: continue
            mid = (a + b) / 2; L = b - a; H = y1 - y0
            if side == "S": p, s = (mid, y0 + H / 2, -T / 2), (L, H, T)
            elif side == "N": p, s = (mid, y0 + H / 2, d + T / 2), (L, H, T)
            elif side == "W": p, s = (-T / 2, y0 + H / 2, mid), (T, H, L)
            else: p, s = (w + T / 2, y0 + H / 2, mid), (T, H, L)
            out.append(box(p, s, wall, name="Wall_" + side))
            # 바닥 띠 (노랑/검정 경고선 느낌)
            if y0 == 0:
                if side == "S": bp, bs = (mid, 0.25, 0.02), (L, 0.5, 0.06)
                elif side == "N": bp, bs = (mid, 0.25, d - 0.02), (L, 0.5, 0.06)
                elif side == "W": bp, bs = (0.02, 0.25, mid), (0.06, 0.5, L)
                else: bp, bs = (w - 0.02, 0.25, mid), (0.06, 0.5, L)
                out.append(box(bp, bs, "Hazard", col=False, name="Stripe"))
        if pil and not (low and side in low):
            n = max(1, int(length // 4))
            for k in range(n + 1):
                q = min(length, k * length / n)
                if any(abs(q - c) < ow / 2 + 0.4 for (c, ow, oh) in ops): continue
                if side == "S": p = (q, hh / 2, 0.15)
                elif side == "N": p = (q, hh / 2, d - 0.15)
                elif side == "W": p = (0.15, hh / 2, q)
                else: p = (w - 0.15, hh / 2, q)
                out.append(box(p, (0.45, hh, 0.45), "DarkSteel", col=False, name="Pilaster"))
    if ceiling:
        out += slab(w / 2, h + 0.15, d / 2, w + 0.6, 0.3, d + 0.6, "ConcreteDark", ceil_hole, "Ceiling")
    if lights:
        nx, nz = max(1, round(w / 8)), max(1, round(d / 8))
        for i in range(nx):
            for j in range(nz):
                x = (i + .5) * w / nx; z = (j + .5) * d / nz
                if ceiling:
                    out.append(box((x, h - 0.08, z), (2.2, 0.12, 0.35), "LightPanel", col=False, name="LampStrip"))
                out.append(light((x, h - 0.6, z), lc, rng=max(9, h * 2), i=li))
    return out

def regrow(items, n_shell, new_shell, dx, dz, edge=1.2):
    """방 넓히기: 예전 벽(shell) 대신 새 벽을 쓰고, 나머지는 (dx, dz) 만큼 옮긴다.
    옮겨지는 서쪽/남쪽 벽에 붙어 있던 것(x 또는 z < edge)은 그 축으로는 옮기지 않는다."""
    out = list(new_shell)
    for e in items[n_shell:]:
        e = dict(e); p = list(e["p"])
        if dx and p[0] >= edge: p[0] += dx
        if dz and p[2] >= edge: p[2] += dz
        e["p"] = p; out.append(e)
    return out

def door_frame(side, c, w, d, ow=2.4, oh=3):
    """문 틀(머스터드) — shell 의 구멍과 맞춘다."""
    o = []
    if side in "NS":
        z = 0 if side == "S" else d
        o += [box((c - ow / 2 - .15, oh / 2, z), (.3, oh, .5), "Mustard", col=False), box((c + ow / 2 + .15, oh / 2, z), (.3, oh, .5), "Mustard", col=False),
              box((c, oh + .15, z), (ow + .6, .3, .5), "Mustard", col=False)]
    else:
        x = 0 if side == "W" else w
        o += [box((x, oh / 2, c - ow / 2 - .15), (.5, oh, .3), "Mustard", col=False), box((x, oh / 2, c + ow / 2 + .15), (.5, oh, .3), "Mustard", col=False),
              box((x, oh + .15, c), (.5, .3, ow + .6), "Mustard", col=False)]
    return o

def rail(a, b, y, mat="SafetyYellow"):
    """두 점 사이 난간 (높이 1.05)."""
    (x1, z1), (x2, z2) = a, b
    L = math.hypot(x2 - x1, z2 - z1); yaw = math.degrees(math.atan2(x2 - x1, z2 - z1))
    mx, mz = (x1 + x2) / 2, (z1 + z2) / 2
    o = [box((mx, y + 1.05, mz), (0.07, 0.07, L), mat, r=(0, yaw, 0), col=False),
         box((mx, y + 0.55, mz), (0.05, 0.05, L), mat, r=(0, yaw, 0), col=False),
         box((mx, y + 0.55, mz), (0.04, 1.1, L), "Invisible", r=(0, yaw, 0), name="RailBlock")]
    n = max(1, int(L // 1.5))
    for k in range(n + 1):
        t = k / n
        o.append(box((x1 + (x2 - x1) * t, y + .53, z1 + (z2 - z1) * t), (.07, 1.06, .07), mat, col=False))
    return o

def deck(x0, z0, x1, z1, y, mat="Grate", rails="NSWE", gap=None):
    """철망 발판(캣워크/중이층). gap: 난간을 비울 면과 구간 {"S":(a,b)}"""
    o = [box(((x0 + x1) / 2, y - 0.06, (z0 + z1) / 2), (x1 - x0, 0.12, z1 - z0), mat, name="Deck"),
         box(((x0 + x1) / 2, y - 0.2, (z0 + z1) / 2), (x1 - x0, 0.14, 0.15), "DarkSteel", col=False)]
    gap = gap or {}
    edges = {"S": ((x0, z0), (x1, z0)), "N": ((x0, z1), (x1, z1)), "W": ((x0, z0), (x0, z1)), "E": ((x1, z0), (x1, z1))}
    for s in rails:
        (a, b) = edges[s]
        if s in gap:
            g0, g1 = gap[s]
            if s in "NS":
                if g0 > x0: o += rail(a, (g0, a[1]), y)
                if g1 < x1: o += rail((g1, a[1]), b, y)
            else:
                if g0 > z0: o += rail(a, (a[0], g0), y)
                if g1 < z1: o += rail((a[0], g1), b, y)
        else:
            o += rail(a, b, y)
    return o

def posts(xs, zs, y_top, mat="Mustard", t=0.3):
    return [box((x, y_top / 2, z), (t, y_top, t), mat, name="Post") for x in xs for z in zs]

def stair(x, z, y0, y1, yaw, width=1.4):
    """계단: (x,z)에서 시작해 yaw 방향으로 올라간다. 경사 ~38도. 콜라이더는 매끈한 경사판."""
    H = y1 - y0; run = H / math.tan(math.radians(38)); L = math.hypot(run, H)
    dx, dz = math.sin(math.radians(yaw)), math.cos(math.radians(yaw))
    cx, cz = x + dx * run / 2, z + dz * run / 2
    ang = math.degrees(math.atan2(H, run))
    o = [box((cx, y0 + H / 2, cz), (width, 0.12, L), "Grate", r=(-ang, yaw, 0), name="StairRamp")]
    steps = int(H / 0.25)
    for k in range(steps):
        t = (k + .5) / steps
        o.append(box((x + dx * run * t, y0 + H * t + 0.04, z + dz * run * t), (width, 0.06, run / steps * 0.9), "DarkSteel",
                     r=(0, yaw, 0), col=False))
    # 양옆 난간
    px, pz = dz * width / 2, -dx * width / 2
    for sgn in (1, -1):
        o.append(box((cx + px * sgn, y0 + H / 2 + 1.0, cz + pz * sgn), (0.06, 0.06, L), "SafetyYellow", r=(-ang, yaw, 0), col=False))
    return o

def shelf_row(x, z, n, yaw=0, full=True):
    """선반 n칸 (kit 하나 2.4 m)"""
    o = []
    dx, dz = math.cos(math.radians(yaw)), -math.sin(math.radians(yaw))
    for k in range(n):
        o.append(kit("shelf_full" if (full and k % 3 != 2) else "shelf_empty", (x + dx * 2.45 * k, 0, z + dz * 2.45 * k), yaw, (2.4, 3, 1)))
    return o

def crates(x, z, pattern="sss"):
    o = []
    for k, c in enumerate(pattern):
        if c == "s": o.append(kit("crate_single", (x + k * 1.1, 0, z), 15 * k, (1, 1, 1)))
        if c == "S": o.append(kit("crate_stack", (x + k * 1.1, 0, z), 0, (2, 2, 1)))
        if c == "p": o.append(kit("pallet_boxes", (x + k * 1.3, 0, z), 0, (1.2, 1, 1)))
    return o

def pipe(a, b, r=0.22, mat="PipeGray"):
    """직선 배관 (축 정렬 a->b, 3D 점)"""
    ax = [abs(b[i] - a[i]) for i in range(3)]
    k = ax.index(max(ax)); L = ax[k]
    c = [(a[i] + b[i]) / 2 for i in range(3)]
    axis = "xyz"[k]
    o = [cyl(c, r, L, mat, axis=axis, col=False)]
    # 이음 고리
    n = int(L // 2.5)
    for j in range(1, n + 1):
        p = list(a); p[k] = a[k] + (b[k] - a[k]) * j / (n + 1)
        o.append(cyl(p, r * 1.18, 0.14, "DarkSteel", axis=axis, col=False))
    return o

def pipe_path(pts, r=0.22, mat="PipeGray"):
    o = []
    for i in range(len(pts) - 1): o += pipe(pts[i], pts[i + 1], r, mat)
    for p in pts[1:-1]: o.append({"t": "sphere", "p": list(p), "s": [r * 2.3] * 3, "mat": mat, "nocol": True})
    return o

def gate(kind, p, size, label):
    """능력 문: dash = 빠르게 닫히는 셔터, jam = 레이저 보안 격자, scan = 스캔 문. 둘러보기 메뉴에서 그 능력을 켜야 지나간다."""
    return {"t": "gate", "kind": kind, "p": list(p), "s": list(size), "label": label}

def alcove(x0, z0, x1, z1, h=2.6, mat="Concrete", open_side="E"):
    """방 바깥에 붙은 작은 비밀 칸 (벽, 바닥, 천장). open_side 는 방 쪽 (방 벽의 문으로 드나듦)."""
    T = 0.3; o = [box(((x0 + x1) / 2, -0.15, (z0 + z1) / 2), (x1 - x0, 0.3, z1 - z0), "ConcreteDark", name="AlcoveFloor"),
                  box(((x0 + x1) / 2, h + 0.15, (z0 + z1) / 2), (x1 - x0 + 0.6, 0.3, z1 - z0 + 0.6), "ConcreteDark", name="AlcoveCeiling")]
    if open_side != "W": o.append(box((x0 - T / 2, h / 2, (z0 + z1) / 2), (T, h, z1 - z0 + 0.6), mat))
    if open_side != "E": o.append(box((x1 + T / 2, h / 2, (z0 + z1) / 2), (T, h, z1 - z0 + 0.6), mat))
    o += [box(((x0 + x1) / 2, h / 2, z0 - T / 2), (x1 - x0, h, T), mat), box(((x0 + x1) / 2, h / 2, z1 + T / 2), (x1 - x0, h, T), mat)]
    o.append(light(((x0 + x1) / 2, h - 0.4, (z0 + z1) / 2), CYAN, 4, 0.8))
    return o

def cam(p, yaw, label="감시 카메라"):
    return [marker("camera", p, label, yaw)]

def ac_unit(x, z, y=0, yaw=0):
    return [kit("cooling_unit", (x, y, z), yaw, (2.6, 1.2, 1.2))]

def npc(x, z, yaw=0, y=0, pose="work", label=""):
    """작업 로봇 (U-07 모델). pose: work = 작업대 앞에서 손 움직임, stand = 가만히, sleep = 포드 안 정지"""
    e = {"t": "npc", "p": [x, y, z], "r": [0, yaw, 0], "kind": pose}
    if label: e["label"] = label
    return e

# ---------------------------------------------------------------- 방들
ROOMS = []

def room(id, name, act, floor, origin_xz, size, items, note="", fog=None, ambient=None, outdoor=False, spawn=None, hidden=False):
    x, z = origin_xz
    ROOMS.append({"id": id, "name": name, "act": act, "floor": floor,
                  "origin": [x, FLOOR[floor], z], "size": list(size), "note": note,
                  "fog": list(fog) if fog else None, "ambient": list(ambient) if ambient else None,
                  "outdoor": outdoor, "hidden": hidden, "spawn": list(spawn) if spawn else [size[0] / 2, 0.1, 1.5],
                  "items": items})

# ====================== 1막: 생산동 =========================================

# --- 충전 숙소 (3F, 스폰): 번호 붙은 충전 칸 112개가 빽빽하게. 남쪽은 점호 구역(로봇 무리 100대+ 자리)
def sign(text, p, yaw=0, size=0.05, c=(0.1, 0.1, 0.12)):
    """늘 보이는 글자판 (번호판, 이름표, 방송 문구). 앞뒤 양면이라 뒤집혀 보이지 않는다."""
    return {"t": "sign", "p": list(p), "r": [0, yaw, 0], "s": [size], "c": list(c), "label": text}

def ordo_ring(cx, cy, cz, normal, R=0.75, screen=(2.6, 1.9)):
    """오르도 방송 화면: 검은 화면 + 붉은 고리 (그림의 빨간 동그라미). normal: '+z' '-z' '+x' '-x' = 화면이 보는 쪽."""
    o, n = [], 18
    L = 2 * math.pi * R / n * 1.15
    sx = 1 if normal[0] == "+" else -1
    if normal[1] == "z":
        o.append(box((cx, cy, cz), (screen[0], screen[1], 0.12), "DarkSteel", col=False, name="OrdoScreenFrame"))
        o.append(box((cx, cy, cz + sx * 0.07), (screen[0] - 0.2, screen[1] - 0.2, 0.02), "Void", col=False, name="OrdoScreen"))
        for k in range(n):
            a = 2 * math.pi * k / n
            o.append(box((cx + R * math.cos(a), cy + R * math.sin(a), cz + sx * 0.09), (L, 0.13, 0.03), "RedGlow", r=(0, 0, math.degrees(a) + 90), col=False, name="OrdoRing"))
        o.append(light((cx, cy, cz + sx * 1.0), RED, 7, 0.9))
    else:
        o.append(box((cx, cy, cz), (0.12, screen[1], screen[0]), "DarkSteel", col=False, name="OrdoScreenFrame"))
        o.append(box((cx + sx * 0.07, cy, cz), (0.02, screen[1] - 0.2, screen[0] - 0.2), "Void", col=False, name="OrdoScreen"))
        for k in range(n):
            a = 2 * math.pi * k / n
            o.append(box((cx + sx * 0.09, cy + R * math.sin(a), cz + R * math.cos(a)), (0.03, 0.13, L), "RedGlow", r=(-(math.degrees(a) + 90), 0, 0), col=False, name="OrdoRing"))
        o.append(light((cx + sx * 1.0, cy, cz), RED, 7, 0.9))
    return o

def floor_square(x, z, size=0.7, t=0.06, mat="SafetyYellow", front=1):
    """점호 · 검사 발자리: 어두운 금속 발판 + 격자 안판 + 앞쪽 노란 표시 하나 (예전 네모 테두리 대신)."""
    return [box((x, 0.012, z), (size + 0.12, 0.024, size + 0.12), "DarkSteel", col=False, name="RollSpot"),
            box((x, 0.02, z), (size - 0.08, 0.02, size - 0.08), "Grate", col=False, name="RollSpot"),
            box((x, 0.026, z + front * (size / 2 - 0.02)), (size - 0.2, 0.02, 0.06), "CueYellow", col=False, name="RollSpotCue")]

def scan_gantries(x0, x1, zs, y=3.3, labels="ABCDEFGH", label_yaw=90):
    """검사 줄마다 위를 가로지르는 스캔 아치: 양끝 기둥 + 들보 + 아래로 향한 푸른 스캔 빛 줄. 콜라이더 없음 (줄 사이를 막지 않는다)."""
    o, L, cx = [], x1 - x0, (x0 + x1) / 2
    for i, z in enumerate(zs):
        for px in (x0, x1):
            o.append(box((px, y / 2, z), (0.16, y, 0.16), "DarkSteel", col=False, name="ScanArchPost"))
            o.append(box((px, 0.06, z), (0.36, 0.12, 0.36), "DarkSteel", col=False, name="ScanArchFoot"))
        o.append(box((cx, y, z), (L + 0.2, 0.2, 0.26), "DarkSteel", col=False, name="ScanArchBeam"))
        o.append(box((cx, y - 0.11, z), (L - 0.3, 0.025, 0.07), "CyanGlow", col=False, name="ScanArchStrip"))
        o.append(sign(labels[i % len(labels)], (x0 - 0.1, 2.2, z), label_yaw, 0.08, (1, 0.8, 0.35)))
    return o

def _rot(x, z, yaw, dx, dz):
    a = math.radians(yaw); c, s_ = math.cos(a), math.sin(a)
    # yaw 0 = 앞이 +z. 로컬 (dx 오른쪽, dz 앞) → 월드
    return x + dx * c + dz * s_, z - dx * s_ + dz * c

def stall(x, z, yaw, num, robot, mine=False):
    """서서 충전하는 칸: 뒤판(충전 플러그) · 양옆 칸막이 · 바닥판 · 머리 위 번호판. yaw = 칸이 열린 쪽."""
    o = []
    bx, bz = _rot(x, z, yaw, 0, -0.42)
    o += [box((bx, 1.2, bz), (1.1, 2.4, 0.12), "OffWhite", r=(0, yaw, 0), name="StallBack")]
    for sd in (-1, 1):
        sx, sz = _rot(x, z, yaw, sd * 0.55, -0.05)
        o.append(box((sx, 1.15, sz), (0.08, 2.3, 0.8), "OffWhite", r=(0, yaw, 0), name="StallSide"))
        o.append(box((sx, 1.05, sz), (0.1, 0.45, 0.82), "Mustard", r=(0, yaw, 0), col=False, name="StallBand"))
    o += [box((x, 0.03, z), (1.0, 0.06, 0.8), "DarkSteel", r=(0, yaw, 0), col=False, name="StallPlate")]
    px, pz = _rot(x, z, yaw, 0, -0.34)
    o += [box((px, 1.55, pz), (0.3, 0.12, 0.04), "CyanGlow" if robot or mine else "Screen", r=(0, yaw, 0), col=False, name="ChargePlug")]
    tx, tz = _rot(x, z, yaw, 0, 0.0)
    o += [box((tx, 2.45, tz), (1.2, 0.24, 0.92), "OffWhite", r=(0, yaw, 0), col=False, name="StallCap")]
    cx_, cz_ = _rot(x, z, yaw, 0, 0.47)
    o += [box((cx_, 2.36, cz_), (0.6, 0.07, 0.02), "CyanGlow", r=(0, yaw, 0), col=False, name="StallLamp")]
    nx, nz = _rot(x, z, yaw, 0, 0.47)
    o += [sign(("U-07" if mine else f"{num:03d}"), (nx, 2.5, nz), yaw + 180, 0.04, (0.3, 0.9, 1) if mine else (0.95, 0.85, 0.4))]
    if robot: o.append(npc(x, z - 0.0, yaw, 0.06, "sleep"))
    return o

def pod(x, z, face, robot, empty_door=False):
    """열린 수면 포드 (변환실에서 씀). face = +1 (앞이 +z) / -1 (앞이 -z)."""
    back = z - face * 0.55; front = z + face * 0.62
    o = [box((x, 1.25, back), (1.5, 2.5, 0.2), "OffWhite", name="PodBack"),
         box((x - 0.72, 1.25, z), (0.12, 2.5, 1.3), "OffWhite", name="PodSide"), box((x + 0.72, 1.25, z), (0.12, 2.5, 1.3), "OffWhite", name="PodSide"),
         box((x, 0.08, z), (1.5, 0.16, 1.3), "DarkSteel", name="PodBase"), box((x, 2.6, z), (1.6, 0.25, 1.45), "Mustard", name="PodRoof"),
         box((x, 2.25, back + face * 0.11), (0.5, 0.12, 0.04), "RedGlow", col=False), light((x, 2.3, z), RED, 2.5, 0.4)]
    if empty_door:
        o.append(box((x + 0.95, 1.3, front), (0.06, 2.0, 1.1), "Glass", r=(0, 70, 0), col=False, name="PodGlassOpen"))
    else:
        o += [box((x, 1.3, front), (1.3, 2.0, 0.05), "Glass", col=False, name="PodGlass"), box((x, 1.25, front), (1.3, 2.5, 0.05), "Invisible")]
    if robot: o.append(npc(x, z, 0 if face > 0 else 180, 0.16, "sleep"))
    return o

PLAYER_STALL = (0.55 + 0.45, 12.6 + 6 * 1.1)     # 서쪽 줄 7번 칸 (U-07)

def pods():
    w, d, h = 24, 30, 6
    it = shell(w, d, h, doors={"S": [(4, 2.4, 3)], "W": [(6, 3.0, 3.2)], "N": [(9, 2.4, 3)]})
    it += door_frame("S", 4, w, d) + door_frame("W", 6, w, d, 3.0, 3.2) + door_frame("N", 9, w, d)
    n = 0
    zs = [12.6 + k * 1.1 for k in range(14)]
    # 서쪽 벽 줄 (열린 쪽 +x)
    for k, z in enumerate(zs + [12.6 + 14 * 1.1]):
        n += 1; mine = (k == 6)
        it += stall(0.55, z, 90, n, robot=(not mine and n % 3 == 1), mine=mine)
    # 가운데 세 덩어리: 등을 맞댄 두 줄
    for cx in (6, 12, 18):
        for sd, yaw in ((-1, 270), (1, 90)):
            for z in zs:
                n += 1
                it += stall(cx + sd * 0.45, z, yaw, n, robot=(n % 3 == 1))
        it += [box((cx, 1.2, 12.6 + 6.5 * 1.1), (0.1, 2.4, 14 * 1.1), "DarkSteel", col=False, name="SpineWall")]
    # 동쪽 벽 줄 (열린 쪽 -x), 보급실 문 자리는 비운다
    for z in zs + [12.6 + 14 * 1.1]:
        if 18.6 < z < 21.5: continue
        n += 1
        it += stall(23.45, z, 270, n, robot=(n % 3 == 1))
    # 점호 구역: 바닥 발자리 점 (로봇 무리 100대+ 서는 자리)
    spots = 0
    for ix in range(17):
        for iz in range(8):
            x, z = 2.0 + ix * 1.25, 1.5 + iz * 1.25
            it += floor_square(x, z, front=-1); spots += 1
    it += scan_gantries(1.1, 22.9, [1.5 + iz * 1.25 for iz in range(8)])
    it += [light((x, 3.0, 5.9), (0.55, 0.9, 1.0), 6, 0.6) for x in (7, 17)]
    it += [
           marker("crowd", (12, 0.1, 3.0), f"점호 구역 · 로봇 무리 자리 ({spots}칸)", 0)]
    it += [marker("link", (0.8, 0.1, 6), "서쪽 문 → 조립홀 (출근길)", 270), marker("link", (9, 0.1, 29.2), "북쪽 문 → 보급실", 0)]
    # 오르도 방송 화면 (남쪽 벽, 점호 구역을 내려다본다)
    it += ordo_ring(14, 3.8, 0.08, "+z") + [sign("충전 4분. 오르도께 감사를.", (14, 2.55, 0.2), 180, 0.05, (1, 0.35, 0.3))]
    # 천장 철골 보
    it += [box((12, h - 0.7, z), (w, 0.35, 0.35), "DarkSteel", col=False) for z in (5, 12, 19, 26)]
    it += [box((x, h - 0.45, d / 2), (0.25, 0.25, d), "DarkSteel", col=False) for x in (3, 9, 15, 21)]
    it += [light((x, h - 1.0, z), (.85, .93, 1), 9, 0.9) for x in (3, 9, 15, 21) for z in (16, 23)]
    it += [kit("vent_grate", (3, 0, 11)), kit("vent_grate", (21, 0, 11))]
    it += cam((23.6, 5.3, 0.4), 315) + cam((0.4, 5.3, 29.6), 135)
    it += [marker("spawn", (PLAYER_STALL[0] + 0.6, 0.1, PLAYER_STALL[1]), "U-07 충전 칸 (시작 지점)", 90),
           marker("clue", (PLAYER_STALL[0], 2.9, PLAYER_STALL[1]), "튜토리얼: 머리 위 번호판 U-07 = 나")]
    return it
room("pods", "충전 숙소", 1, "1F", (28, 0), (24, 30, 6), pods(),
     "시작 지점. 번호 붙은 충전 칸 112개. 서쪽 문 → 조립홀 (출근길), 북쪽 문 → 보급실. 남쪽은 점호 구역(로봇 무리 자리).",
     spawn=(PLAYER_STALL[0] + 0.8, 0.1, PLAYER_STALL[1]))

# --- 보급실 (3F): 벽에 붙은 오일 배급기 5대, 짧은 U자 난간 줄, 오일 드럼, 오르도 화면 (그림 supply.png)
def supply():
    w, d, h = 16, 13, 5
    it = shell(w, d, h, doors={"S": [(7, 2.4, 3)]})
    it += door_frame("S", 7, w, d)
    # 벽 아래쪽 머스터드 띠
    it += [box((w / 2, 0.6, d - 0.02), (w, 1.2, 0.04), "Mustard", col=False, name="WallBand"),
           box((0.02, 0.6, d / 2 + 2.5), (0.04, 1.2, d - 5), "Mustard", col=False, name="WallBand"),
           box((w - 0.02, 0.6, d / 2), (0.04, 1.2, d), "Mustard", col=False, name="WallBand")]
    # 배급대 (위에 격자)
    it += [box((8.5, 0.5, d - 0.75), (12, 1.0, 1.1), "Rust", name="OilCounter"), box((8.5, 1.02, d - 0.75), (12.1, 0.05, 1.15), "DarkSteel")]
    it += [box((3.5 + k * 2.4, 1.06, d - 0.75), (1.9, 0.02, 0.8), "Grate", col=False, name="DripGrate") for k in range(5)]
    for k in range(5):                                                  # 벽걸이 배급기
        x = 3.5 + k * 2.4
        it += [box((x, 1.9, d - 0.3), (0.6, 0.8, 0.4), "PipeGray", name="OilDispenser"),
               box((x, 2.05, d - 0.09), (0.18, 0.18, 0.02), "RedGlow" if k == 3 else "GreenGlow", col=False),
               cyl((x + 0.12, 1.4, d - 0.25), 0.04, 0.3, "DarkSteel", col=False, name="Tap"),
               cyl((x, 2.9, d - 0.3), 0.07, 1.2, "PipeGray", col=False), cyl((x + 0.35, 3.5, d - 0.3), 0.07, 0.7, "PipeGray", axis="x", col=False),
               sign(f"{k + 1}", (x, 2.45, d - 0.09), 180, 0.04, (1, 1, 1))]
    it += pipe((1.5, 3.5, d - 0.3), (14.5, 3.5, d - 0.3), 0.08)
    def hoop(x, z):                                                     # 짧은 U자 난간
        return [cyl((x - 0.45, 0.5, z), 0.04, 1.0, "SafetyYellow", name="HoopPost"), cyl((x + 0.45, 0.5, z), 0.04, 1.0, "SafetyYellow", name="HoopPost"),
                cyl((x, 1.0, z), 0.04, 0.9, "SafetyYellow", axis="x", col=False)]
    for lane in range(3):
        for k in range(3):
            it += hoop(5.0 + lane * 2.6, 3.0 + k * 1.9)
    it += [box((3.5 + k * 2.4, 0.01, d - 2.0), (1.4, 0.02, 0.8), "Rubber", col=False, name="FloorMat") for k in range(5)]
    for (x, z) in [(1.0, 11.8), (1.7, 11.9), (14.6, 1.0), (15.2, 1.6)]:
        it.append(cyl((x, 0.6, z), 0.33, 1.2, "Rust", name="OilDrum"))
    it += [cyl((1.4, 0.33, 10.6), 0.33, 1.2, "Rust", axis="x", name="OilDrumDown"), cyl((13.8, 0.33, 2.4), 0.33, 1.2, "Rust", axis="z", name="OilDrumDown")]
    for (x, z) in [(5.0, 10.5), (5.0, 9.4), (7.6, 10.5), (10.2, 10.5), (10.2, 9.4), (10.2, 8.3)]:
        it.append(npc(x, z, 0, 0, "stand"))
    it += ordo_ring(0.08, 2.8, 8.5, "+x") + [sign("오늘의 효율 98.2% · 오르도께 감사를", (0.2, 1.55, 8.5), 90, 0.04, (1, 0.35, 0.3))]
    it += [box((x, h - 0.5, d - 1.2), (2.0, 0.12, 0.3), "LightPanel", col=False) for x in (5, 11)] + [light((x, h - 0.8, d - 2), WARM, 8, 1.0) for x in (5, 11)]
    it += [light((8, h - 0.6, 4), WARM, 8, 0.6)]
    it += cam((2.6, 4.3, d - 0.3), 160)
    it += [marker("clue", (7.6, 1.2, 9.6), "줄 선 로봇이 콧노래를 흥얼거린다 (인간의 흔적)")]
    return it
room("supply", "보급실", 1, "1F", (30, 30.3), (16, 13, 5), supply(), "오일 배급 창구와 오르도 방송 화면. 충전 숙소 북쪽 문.")

# --- 사물함 복도 (3F): 양쪽 파란 사물함, 가운데 고무 매트, 흩어진 종이, 끝벽 잠긴 하얀 문 (그림 lockers.png)
def lockers():
    w, d, h = 24, 3.6, 3.4
    it = shell(w, d, h, doors={"N": [(9, 2.4, 3)], "E": [(2.0, 2.2, 3)], "W": [(1.8, 2.0, 3)]})
    names = {3: "김지훈", 8: "박서연", 14: "이하늘", 19: "최민재", 23: "정다은", 31: "한도윤"}
    k = 0
    for side, zc in (("N", d - 0.28), ("S", 0.28)):
        for i in range(28):
            x = 0.5 + i * 0.8
            if side == "N" and 7.6 < x < 10.4: continue
            if x > w - 0.5: continue
            k += 1
            yaw = 180 if side == "N" else 0
            fz = zc + (-0.26 if side == "N" else 0.26)
            opened = k in (4, 9, 15, 33)
            it.append(box((x, 1.0, zc), (0.76, 2.0, 0.5), "ContainerBlue", name="Locker"))
            it += [box((x, 1.65, fz), (0.4, 0.12, 0.01), "DarkSteel", col=False, name="Vent"), box((x + 0.25, 1.05, fz), (0.08, 0.2, 0.02), "PipeGray", col=False, name="Handle")]
            if opened:
                it += [box((x + 0.42, 1.0, fz + (-0.32 if side == "N" else 0.32)), (0.04, 1.9, 0.7), "ContainerBlue", col=False, name="LockerDoorOpen"),
                       box((x, 1.45, fz), (0.3, 0.22, 0.03), "Wood", col=False, name="PhotoFrame"),
                       box((x - 0.1, 0.35, fz), (0.4, 0.3, 0.2), "TarpBeige", col=False, name="Bag"),
                       box((x + 0.05, 1.2, fz + (0.05 if side == "S" else -0.05)), (0.35, 0.7, 0.05), "TarpGreen", col=False, name="Jacket")]
            elif k % 3 == 0:
                it.append(box((x - 0.05, 1.35, fz + (0.01 if side == "S" else -0.01)), (0.22, 0.28, 0.01), "TarpBeige", col=False, name="TapedNote"))
            it.append(sign(f"{k:02d}", (x, 1.85, fz), yaw + 180, 0.03, (0.9, 0.9, 0.9)))
            if k in names: it.append(sign(names[k], (x - 0.05, 1.42, fz + (0.02 if side == "S" else -0.02)), yaw + 180, 0.022, (0.15, 0.15, 0.15)))
    it += [box((w / 2, 0.012, d / 2), (w - 1, 0.02, 1.1), "Rubber", col=False, name="RunnerMat")]
    import random
    rnd_ = random.Random(7)
    for _ in range(14):                                                 # 흩어진 종이
        it.append(box((rnd_.uniform(1, w - 1), 0.02, rnd_.uniform(0.9, d - 0.9)), (0.21, 0.01, 0.29), "OffWhite", r=(0, rnd_.uniform(0, 180), 0), col=False, name="Paper"))
    for x in (4, 12, 20):                                               # 갓 씌운 전구
        it += [{"t": "sphere", "p": [x, h - 0.5, d / 2], "s": [0.25, 0.32, 0.25], "mat": "BulbGlow", "nocol": True},
               box((x, h - 0.25, d / 2), (0.1, 0.4, 0.1), "DarkSteel", col=False), light((x, h - 0.6, d / 2), WARM, 6, 0.8)]
    it += [box((w / 2, h - 0.2, z), (w, 0.15, 0.15), "DarkSteel", col=False) for z in (0.6, d - 0.6)]
    it += [box((w - 0.25, 1.6, 2.0 + s * 1.4), (0.3, 3.2, 0.3), "Mustard", col=False) for s in (-1, 1)]
    it += cam((w - 0.4, 3.0, d - 0.3), 225)
    it += [marker("clue", (0.5 + 3 * 0.8, 1.2, d - 0.8), "사물함 속 가족사진 (사람이던 시절)"),
           gate("locked", (w - 0.05, 1.5, 2.0), (0.3, 3.0, 2.2), "변환실 · 평소 잠김 (3막에서 열림)")]
    return it
room("lockers", "사물함 복도", 3, "B2", (25.3, -8.2), (24, 3.6, 3.4), lockers(), "수용소에서 나온 사람이 자기 물건을 두고 가는 곳. 서쪽 문 ← 인간 수용소, 끝벽 하얀 문 → 변환실, 북쪽 문 → B2 복도.")

# --- 변환실 (3F): 하얀 입장 문 → 붉은 변환 게이트 → 포드 6개 → 사물함 복도로 출고. 오프닝 컷신 무대 (그림 conversion.png)
def conversion():
    w, d, h = 18, 14, 6
    it = shell(w, d, h, doors={"W": [(12.4, 2.2, 3)], "E": [(12.0, 2.4, 3)]}, wall="OffWhite", floor="LightPanel")
    it += door_frame("E", 12.0, w, d)
    # 하얀 벽 판넬 줄눈
    it += [box((x, h / 2, d - 0.03), (0.04, h, 0.04), "PipeGray", col=False) for x in (3, 6, 9, 12, 15)]
    it += [box((w / 2, 0.15, d - 0.05), (w, 0.3, 0.1), "DarkSteel", col=False), box((w / 2, 0.15, 0.05), (w, 0.3, 0.1), "DarkSteel", col=False)]
    # 서쪽 문: 사람이 들어오는 빛나는 하얀 문 (사물함 복도에서) + 하얀 길 → 게이트
    it += [box((0.15, 3.3, 12.4), (0.3, 0.5, 3.0), "LightPanel", col=False, name="WhiteDoorFrame"),
           box((0.15, 1.5, 11.0), (0.3, 3.0, 0.3), "LightPanel", col=False), box((0.15, 1.5, 13.8), (0.3, 3.0, 0.3), "LightPanel", col=False),
           sign("신규 인력 입장", (0.35, 4.0, 12.4), 90, 0.05, (0.2, 0.2, 0.22)), light((1.5, 2.5, 12.4), (1, 1, 1), 8, 1.4)]
    it += [box((1.6, 0.03, 9.8), (2.4, 0.03, 5.6), "OffWhite", col=False, name="WhitePath"), box((4.9, 0.03, 7), (6.2, 0.03, 2.4), "OffWhite", col=False, name="WhitePath")]
    # 동쪽 문: 로봇 출고 승강기 (→ 1F 충전 숙소)
    it += [box((w - 1.6, 0.03, 12.0), (2.6, 0.03, 1.2), "Hazard", col=False), sign("로봇 출고 승강기 → 충전 숙소", (w - 0.25, 3.5, 12.0), 270, 0.045, (0.95, 0.85, 0.4))]
    it += [gate("locked", (w - 0.2, 1.5, 12.0), (0.3, 3.0, 2.6), "변환실 동쪽 · 평소 잠김 (3막에서 열림)")]   # 출고 승강기로 돌아 들어오는 길도 막는다
    # 가운데: 변환 게이트 (검은 철골 + 붉은 빛)
    for zz in (4.7, 9.3):
        it += [box((9, 2.4, zz), (0.8, 4.8, 0.8), "DarkSteel", name="GatePost"), box((9, 0.15, zz), (1.4, 0.3, 1.4), "DarkSteel"),
               box((8.58, 2.3, zz), (0.06, 4.2, 0.18), "RedGlow", col=False)]
    it += [box((9, 4.95, 7), (0.9, 0.7, 5.4), "DarkSteel", name="GateTop"), box((8.53, 4.55, 7), (0.06, 0.12, 4.4), "RedGlow", col=False),
           box((9, 0.02, 7), (1.6, 0.03, 4.4), "RedGlow", col=False, name="GateFloorGlow"),
           box((6.2, 4.6, 7), (5.0, 0.4, 0.4), "DarkSteel", col=False, name="Truss"), light((9, 3, 7), RED, 9, 2.2), marker("ordo", (9, 5.5, 7), "변환 게이트", 270)]
    it += [box((9, 0.03, 7 + s * 2.9), (2.2, 0.03, 0.25), "Hazard", col=False) for s in (-1, 1)]
    # 북쪽 벽: 로봇이 나오는 포드 6개 (앞이 -z)
    for k, x in enumerate((4.2, 6.4, 8.6, 11.4, 13.6, 15.8)):
        it += pod(x, d - 1.2, -1, robot=(k != 3), empty_door=(k == 3))
    it += [box((10, 0.03, d - 2.4), (13.5, 0.03, 0.3), "Hazard", col=False)]
    it += ordo_ring(10, 4.2, d - 0.08, "-z", 0.65, (1.8, 1.8))
    # 출고 길: 포드 → 서쪽 문 (사물함 복도)
    it += [box((x, h - 0.08, z), (2.2, 0.08, 0.3), "LightPanel", col=False) for x in (4, 14) for z in (3, 11)]
    it += cam((w - 0.4, 5.3, 0.4), 315) + cam((0.4, 5.3, d - 0.4), 135)
    it += [marker("clue", (3, 1.2, 7), "오프닝 컷신 무대: 사람이 하얀 문으로 들어와 게이트를 지난다")]
    return it
room("conversion", "변환실", 3, "B2", (49.6, -18.6), (18, 14, 6), conversion(),
     "오프닝 컷신 무대. 사람이 서쪽 하얀 문으로 들어와 게이트를 지나고, 로봇이 포드에서 나와 동쪽 승강기로 숙소에 올라간다. 평소 잠김 (3막에서 열림).",
     ambient=(0.75, 0.75, 0.8), spawn=(1.6, 0.1, 12.4))

# --- 로봇 출고 승강기 (B2 → 1F): 변환실에서 나온 새 로봇이 타고 숙소 층으로 올라간다
def robot_lift():
    w, d, H = 4, 4, 17.6
    it = [box((w / 2, -0.15, d / 2), (w + 0.6, 0.3, d + 0.6), "Concrete", name="PitFloor")]
    doors = {"W": [(2.0, 2.2, 3, 0)], "N": [(2.0, 2.2, 3, 0), (2.0, 2.2, 3, 14)]}
    it += [e for e in shell(w, d, H, doors=doors, ceiling=True, wall="Concrete", lights=False, pil=False) if e.get("name") != "Floor"]
    it += [{"t": "lift", "p": [2, 0, 2], "s": [2.6, 3.0, 2.6], "stops": [0, 14], "speed": 2.5, "dwell": 5.0, "label": "로봇 출고 승강기 (B2 변환실 ↔ 1F)"}]
    for y, lbl in ((0, "B2 · 변환실 / B2 복도"), (14, "1F · 복도 → 충전 숙소")):
        it += [light((2, y + 3.0, 2), COOL, 6, 0.8), marker("link", (2, y + 0.1, 3.4), "로봇 출고 승강기 · " + lbl, 0),
               box((3.6, y + 1.4, d - 0.2), (0.25, 0.4, 0.08), "GreenGlow", col=False)]
    it += [box((1.0, 7.0, 0.3), (0.2, 14, 0.2), "DarkSteel", col=False), box((3.0, 7.0, 0.3), (0.2, 14, 0.2), "DarkSteel", col=False)]
    return it
room("robot_lift", "로봇 출고 승강기", 3, "B2", (68.0, -8.6), (4, 4, 17.6), robot_lift(), "변환실 동쪽 문. 새 로봇이 타고 1F로 올라간다. 1F에선 복도로 나와 충전 숙소로.", hidden=True)

# --- 조립홀 (1F): 조립 라인 3줄 + 북쪽 점호 구역 (로봇 무리 100대+)
def assembly():
    w, d, h = 27.7, 30, 6.5
    it = shell(w, d, h, doors={"S": [(6, 3.0, 3.2)], "E": [(6, 3.0, 3.2)]})
    it += door_frame("S", 6, w, d, 3.0, 3.2) + door_frame("E", 6, w, d, 3.0, 3.2)
    for li, z in enumerate((5.0, 10.5, 16.0)):
        it += [kit("conveyor_straight", (4 + 4 * k, 0, z), 0, (4, .9, 1.2)) for k in range(6)]
        for k in range(6):
            x = 4 + 4 * k
            for sd in (-1, 1):
                it += [kit("workbench", (x, 0, z + sd * 1.6), 0 if sd < 0 else 180, (2, 1.8, 1)),
                       npc(x + 0.6, z + sd * 2.6, 0 if sd < 0 else 180, 0, "work")]
        it += [sign(f"라인 {li + 1}", (1.2, 2.6, z), 90, 0.07, (0.95, 0.85, 0.4)), light((14, h - 0.6, z), WARM, 14, 1.4)]
    # 북쪽 점호 구역: 발자리 점 (로봇 무리 100대+)
    spots = 0
    for ix in range(20):
        for iz in range(5):
            it += floor_square(2.2 + ix * 1.25, 23.6 + iz * 1.25); spots += 1
    it += scan_gantries(1.3, 26.85, [23.6 + iz * 1.25 for iz in range(5)])
    it += [light((x, 3.0, 26.1), (0.55, 0.9, 1.0), 6, 0.6) for x in (8, 20)]
    it += [
           marker("crowd", (14, 0.1, 24), f"점호 구역 · 로봇 무리 자리 ({spots}칸)", 0)]
    it += ordo_ring(14, 4.0, d - 0.08, "-z", 0.9, (3.2, 2.4)) + [sign("점호 8:00 · 전수 검사 12:00", (14, 2.5, d - 0.2), 180, 0.06, (1, 0.35, 0.3))]
    it += [box((14, h - 0.5, z), (w, 0.35, 0.35), "DarkSteel", col=False) for z in (3, 8, 13, 18, 23, 28)]
    it += [light((x, h - 0.8, 24), (.85, .93, 1), 12, 1.0) for x in (5, 14, 23)]
    it += cam((0.4, 5.8, 0.4), 45) + cam((w - 0.4, 5.8, d - 0.4), 225) + cam((w - 0.4, 5.8, 0.4), 315)
    return it
room("assembly", "조립홀", 1, "1F", (0, 0), (27.7, 30, 6.5), assembly(), "조립 라인 3줄, 작업대 36개. 북쪽은 점호 구역 (로봇 무리 자리). 동쪽 문 → 충전 숙소.")

# --- 부품 보관실 (3F): 선반 미로, 천장 채광창, 바닥 리프트 구멍, 부품 터미널
def storage():
    w, d, h = 20, 16, 6
    it = shell(w, d, h, doors={"S": [(15, 2.4, 3)]}, ceil_hole=(10, 8, 2.4, 2.0))
    it += door_frame("S", 15, w, d)
    it += [kit("crate_stack", (10, 0, 8), 0, (2, 2, 1)), marker("secret", (10, 2.1, 8), "[슈퍼점프] 상자 위에서 뛰면 채광창 → 옥상 배관 지대", 0)]
    it += [marker("voicelog", (2.5, 3.4, 9.5), "[슈퍼점프] 숨은 기록 1-B · 배터리 용량 +", 0)]
    it += shelf_row(1.5, d - 1.2, 3) + shelf_row(10, d - 1.2, 3)
    it += shelf_row(2.5, 9.5, 2) + shelf_row(2.5, 6.5, 2, full=False)
    it += shelf_row(10.5, 9.5, 2) + shelf_row(10.5, 6.5, 2)
    it += [kit("shelf_full", (18.8, 0, 3.5), 90, (2.4, 3, 1)), kit("shelf_full", (18.8, 0, 6.5), 90, (2.4, 3, 1))]
    # 선반 번호판 (챕터 2 준비 단계: 기록 단말기에서 읽은 재고 번호로 선반을 찾는다)
    def shelf_plate(code, x, z, yaw=0):
        dz = -0.56 if yaw == 0 else 0
        dx = -0.56 if yaw == 90 else 0
        bw = (0.62, 0.3, 0.04) if yaw == 0 else (0.04, 0.3, 0.62)
        return [box((x + dx, 3.12, z + dz), bw, "DarkSteel", col=False, name="ShelfPlate"),
                sign(code, (x + dx * 1.08, 3.12, z + dz * 1.08), yaw, 0.045, (0.92, 0.93, 0.9))]
    for k, x in enumerate((1.5, 3.95, 6.4, 10, 12.45, 14.9)):
        it += shelf_plate(f"A-{k + 1}", x, d - 1.2)
    for k, x in enumerate((2.5, 4.95, 10.5, 12.95)):
        it += shelf_plate(f"B-{k + 1}", x, 9.5) + shelf_plate(f"C-{k + 1}", x, 6.5)
    it += shelf_plate("D-1", 18.8, 3.5, 90) + shelf_plate("D-2", 18.8, 6.5, 90)
    # 천장 채광창 (밤빛) — 슈퍼점프로 지붕 배관실(옥상)로
    it += [box((10, h + 0.1, 8 - 1.15), (3.0, 0.4, 0.3), "DarkSteel", col=False), box((10, h + 0.1, 8 + 1.15), (3.0, 0.4, 0.3), "DarkSteel", col=False),
           light((10, h - 1, 8), (.6, .7, 1), 8, 0.8)]
    # 바닥 화물 리프트 자리 (표시만). 문 바로 앞이라 난간을 두지 않는다: 난간의 투명 벽 때문에 점프해야 들어올 수 있었다
    it += [box((15.5, 0.02, 3.2), (3, 0.04, 3), "Hazard", col=False)]
    it += [kit("records_terminal", (5.5, 0, 2), 0, (.8, 2, .6)), marker("voicelog", (5.5, 1.3, 2.7), "음성 기록 #2 · 대시 해금", 0)]
    it += [npc(16, 13.6, 0)]
    it += crates(1.5, 2, "sS") + [kit("pallet_boxes", (8.5, 0, 2.2), 0, (1.2, 1, 1))]
    it += cam((19.6, 5.3, 15.6), 225)
    return it
room("storage", "부품 보관실", 1, "3F", (26, 0), (20, 16, 6), storage(), "선반 미로. 대시 해금 기록(#2). 채광창은 슈퍼점프 출구.")

# --- 감독관 캣워크 (2F): 높이 2.5 m 캣워크 + 관제 데스크, 아래 작업대/컨베이어, 계단
def catwalk():
    w, d, h = 20, 16, 7
    it = shell(w, d, h, doors={"S": [(16, 2.4, 3)], "W": [(10, 1.4, 2.2)]}, li=1.0)
    it += door_frame("S", 16, w, d)
    it += alcove(-3.6, 8.6, -0.3, 11.4) + [gate("dash", (-0.15, 1.1, 10), (0.3, 2.2, 1.4), "[대시] 2초마다 닫히는 셔터"),
           marker("voicelog", (-2, 1.0, 10), "[대시] 숨은 기록 2-B · 대시 거리 +", 90)]
    Y = 2.5
    it += deck(1, d - 4.5, 15, d - 0.4, Y, rails="S", gap={"S": (12.5, 14)})            # 뒤쪽 긴 캣워크
    it += deck(0.4, 4, 3.4, d - 4.5, Y, rails="E")                                     # 왼쪽 팔
    it += posts([1.2, 5, 9, 13.5], [d - 4.3], Y, "Mustard") + posts([3.2], [5, 8], Y, "Mustard")
    it += [box((6, Y + 0.6, d - 1.2), (4, 1.2, 0.9), "Mustard", name="SupervisorDesk"),
           box((6, Y + 1.5, d - 0.9), (3.6, 0.9, 0.1), "Screen", col=False),
           marker("camera", (8.5, Y + 2.5, d - 1), "감독관 시야", 180)]
    it += stair(13.3, d - 4.6 - 3.2, 0, Y, 0)                                          # 바닥 -> 캣워크
    # 아래층: 작업대 2줄 + 컨베이어
    it += [kit("conveyor_straight", (2.5, 0, 6.5), 0, (4, .9, 1.2)), kit("conveyor_straight", (6.5, 0, 6.5), 0, (4, .9, 1.2))]
    it += [kit("workbench", (5, 0, 4.4), 0, (2, 1.8, 1)), kit("workbench", (8, 0, 4.4), 0, (2, 1.8, 1)),
           kit("workbench", (13, 0, 3), 0, (2, 1.8, 1)), kit("workbench", (16, 0, 3), 0, (2, 1.8, 1))]
    it += crates(14, 9, "SSs") + crates(17.5, 12, "s")
    # 유리 패널 (튜토리얼 거울) — 계단 아래
    it += [npc(5, 3.6, 0), npc(8, 3.6, 0), npc(13, 2.2, 0), npc(16, 2.2, 0), npc(6, d - 1.9, 0, 2.5, "stand")]
    it += [marker("mirror", (18.9, 0, 8), "유리 패널 · 내 모습 확인", 270)]
    it += cam((0.4, 6.3, 0.4), 45) + cam((19.6, 6.3, 15.6), 225)
    it += [marker("link", (10, 0.1, d - 0.8), "위층 포드실 계단 (천장 구멍)", 0)]
    return it
room("catwalk", "감독관 캣워크", 1, "2F", (0, 0), (20, 16, 7), catwalk(), "중간 높이 2.5 m 층. 계단 아래 유리 패널이 튜토리얼 거울.")

# --- 도장 부스 (2F): 도장 터널(머스터드), 컨베이어, 노란 안개, 대형 환풍기, 유리 연결 통로 입구
def paint():
    w, d, h = 20, 14, 6
    it = shell(w, d, h, doors={"S": [(10, 2.4, 3)], "E": [(5, 3.0, 3.2)]}, wall="OffWhite")
    it += door_frame("S", 10, w, d) + door_frame("E", 5, w, d, 3.0, 3.2)
    it += [kit("conveyor_straight", (1 + 4 * k, 0, 7), 0, (4, .9, 1.2)) for k in range(5)]
    # 도장 터널
    it += [box((9.5, 2.6, 5.6), (6, 2.8, 0.25), "Mustard"), box((9.5, 2.6, 8.4), (6, 2.8, 0.25), "Mustard"),
           box((9.5, 4.1, 7), (6.4, 0.4, 3.2), "Mustard"), box((6.5, 2.6, 7), (0.25, 3.2, 3.2), "OffWhite", col=False, name="TunnelRib"),
           box((12.5, 2.6, 7), (0.25, 3.2, 3.2), "OffWhite", col=False, name="TunnelRib"),
           light((9.5, 3.2, 7), (1, .85, .35), 9, 1.6)]
    it += [{"t": "fx", "kind": "mist", "p": [9.5, 1.5, 7], "s": [9, 3, 6], "c": [0.95, 0.8, 0.25], "label": "도장 안개 (카메라 시야 차단)"}]
    for x in (3, 15):                                      # 도장 로봇 팔(상자 대용)
        it += [box((x, 0.6, 9), (0.8, 1.2, 0.8), "DarkSteel"), box((x, 1.7, 8.6), (0.3, 1.4, 0.3), "Mustard", col=False)]
    it += [box((x, 0.02, 8 + (x % 3)), (1.6, 0.02, 1.1), "PaintSplat", col=False) for x in (6, 11, 14)]
    for z in (3, 11):                                      # 벽 환풍기
        it += [cyl((0.35, 3.6, z), 1.0, 0.25, "DarkSteel", axis="x", col=False), cyl((0.45, 3.6, z), 0.85, 0.08, "PipeGray", axis="x", col=False)]
    it += [cyl((w - 0.35, 3.6, 11), 1.0, 0.25, "DarkSteel", axis="x", col=False)]
    it += [npc(4, 5.9, 0), npc(15, 5.9, 0)]
    it += [box((17, 1.0, 1.2), (2.4, 2, 0.6), "DarkSteel", name="SuitRack"), kit("shelf_empty", (1.5, 0, 12.6), 0, (2.4, 3, 1))]
    # 동쪽 유리 다리 시작
    it += cam((19.6, 5.3, 13.6), 225, "카메라 (안개 속에선 못 봄)")
    return it
room("paint", "도장 부스", 1, "2F", (22, 0), (20, 14, 6), paint(), "노란 도장 안개가 카메라를 가린다. 동쪽 문은 유리 연결 다리.",
     fog=(0.9, 0.82, 0.55))

# --- 불량품 처리장 (1F): 원형 슈트 구멍(서버실로), 파쇄기, 불량품 수레, 크레인 집게
def scrap():
    w, d, h = 20, 16, 6
    it = shell(w, d, h, doors={"N": [(14, 2.4, 3)]}, floor_hole=(6, 7, 2.4, 2.4))
    it += door_frame("N", 14, w, d)
    # 원형 슈트 (B2 서버실로 가는 길) — 둘레 경고선
    it += [box((6, 0.02, 7), (3.2, 0.04, 3.2), "Hazard", col=False)] + rail((4.4, 5.4), (7.6, 5.4), 0) + rail((7.6, 5.4), (7.6, 8.6), 0) + rail((4.4, 8.6), (7.6, 8.6), 0)
    it += [box((6, -0.4, 7 + s * 1.35), (2.7, 0.8, 0.3), "DarkSteel", name="ChuteWall") for s in (-1, 1)] + [box((6 + s * 1.35, -0.4, 7), (0.3, 0.8, 2.4), "DarkSteel", name="ChuteWall") for s in (-1, 1)]
    it += [marker("secret", (5, 0.2, 7), "[지름길] 슈트로 뛰어내리면 B2 인간 수용소 (한 방향, 불량품은 수용소로)", 270),
           box((3.4, 2.2, 8.6), (0.2, 3.6, 3.6), "Grate", r=(0, 30, 0), col=False, name="ChuteLid")]
    # 파쇄기
    it += [box((12, 1.5, 12), (3.2, 3, 2.6), "Mustard", name="Shredder"), box((12, 3.4, 12), (3.6, 0.8, 3.0), "DarkSteel"),
           box((12, 0.7, 10.3), (2.2, 0.6, 1.0), "DarkSteel", col=False), light((12, 4.5, 12), WARM, 6, 0.8)]
    for (x, z) in [(2.5, 13.5), (17, 13.5), (17.5, 7), (16, 2), (8.5, 2)]:           # 불량품 수레
        it += [box((x, 0.55, z), (1.8, 0.8, 1.2), "Mustard", name="ScrapCart"), box((x, 1.05, z), (1.5, 0.3, 0.9), "Scrap", col=False)]
    it += [npc(9.5, 3.6, 0), npc(14, 10.3, 0)]
    it += [box((9.5, 0.9, 4.5), (2.4, 0.1, 1.0), "DarkSteel"), box((9.5, 0.45, 4.5), (2.2, 0.9, 0.8), "DarkSteel", name="SortTable")]
    it += [box((10.5, h - 0.4, 7), (w - 2, 0.3, 0.3), "DarkSteel", col=False), box((10, h - 1.2, 7), (0.6, 1, 0.6), "Mustard", col=False, name="Hoist")]
    it += cam((0.4, 5.3, 0.4), 45)
    return it
room("scrap", "불량품 처리장", 1, "B1", (0, -20.6), (20, 16, 6), scrap(), "원형 슈트로 뛰어들면 B2 인간 수용소. 파쇄기 소음이 발소리를 덮는다.")

# --- 주조실 (B1): 용융 금속 수로(주황 빛), 프레스기 줄, 매달린 바가지, 금고형 문(주조 리프트)
def foundry():
    w, d, h = 22, 14, 6
    it = shell(w, d, h, doors={"S": [(11, 2.4, 3)]}, wall="Concrete", lc=WARM, li=0.8, floor_hole=(18.6, 10.5, 1.6, 1.6))
    it += door_frame("S", 11, w, d)
    # 슬래그 슈트 (ch8): 바닥 구멍 → 아래 B2 중앙 서버실 통로로 떨어진다
    it += [box((18.6, 0.04, 9.65), (1.9, 0.08, 0.1), "SafetyYellow", col=False, name="ChuteRim"), box((18.6, 0.04, 11.35), (1.9, 0.08, 0.1), "SafetyYellow", col=False, name="ChuteRim"),
           box((17.75, 0.04, 10.5), (0.1, 0.08, 1.9), "SafetyYellow", col=False, name="ChuteRim"), box((19.45, 0.04, 10.5), (0.1, 0.08, 1.9), "SafetyYellow", col=False, name="ChuteRim"),
           box((18.6, 1.6, 11.6), (1.9, 0.12, 0.12), "DarkSteel", col=False, name="ChuteHood"), sign("슬래그 슈트 ↓ 출입 금지", (18.6, 2.0, 11.65), 180, 0.035, (1, 0.6, 0.3))]
    # 용융 수로 (대각 느낌으로 두 조각)
    it += [box((8, 0.03, 6), (12, 0.06, 1.4), "Molten", col=False, name="MoltenChannel"), box((8, -0.25, 6), (12.4, 0.4, 1.8), "DarkSteel"),
           box((15.5, 0.03, 8.5), (1.4, 0.06, 6), "Molten", col=False), box((15.5, -0.25, 8.5), (1.8, 0.4, 6.4), "DarkSteel")]
    it += [light((x, 0.8, 6), ORANGE, 6, 1.8) for x in (4, 8, 12)] + [light((15.5, 0.8, 10), ORANGE, 6, 1.8)]
    for k in range(4):                                     # 프레스기 (수로 양쪽)
        x = 3 + k * 3.2
        it += [box((x, 0.8, 3.8), (1.8, 1.6, 1.4), "Mustard", name="Press"), box((x, 1.9, 3.8), (1.2, 0.6, 1.0), "DarkSteel", col=False),
               box((x + 1.2, 0.8, 8.3), (1.8, 1.6, 1.4), "Mustard", name="Press")]
    # 매달린 바가지 + 크레인 보
    it += [box((6, h - 0.5, 10), (w - 2, 0.35, 0.35), "DarkSteel", col=False), box((6, 3.6, 10.5), (3, 1.6, 2), "Rust", name="Bucket")]
    it += [box((6 + s, 4.8, 10.5), (0.05, 1.4, 0.05), "DarkSteel", col=False) for s in (-1.2, 1.2)]
    # 금고형 문 = 주조 리프트 (B2로)
    it += [cyl((16, 1.9, d - 0.2), 1.9, 0.4, "Rust", axis="z", col=False, name="VaultDoor"), cyl((16, 1.9, d - 0.45), 0.5, 0.2, "DarkSteel", axis="z", col=False),
           marker("link", (16, 0.1, d - 1), "주조 리프트 (B2 서버실 · 아직 잠김)", 0)]
    it += [npc(6.2, 2.6, 0), npc(12.6, 2.6, 0)]
    it += [box((20.5, 1.0, 3), (0.8, 2, 1.6), "DarkSteel", name="ControlBox"), box((20.1, 1.4, 3), (0.05, 0.6, 1.2), "Screen", col=False)]
    it += cam((21.6, 5.3, 0.4), 315)
    return it
room("foundry", "주조실", 1, "B1", (0, 0), (22, 14, 6), foundry(), "용융 수로 옆은 뜨거워서 배터리가 빨리 단다. 북쪽 리프트는 서버실로.",
     ambient=(0.35, 0.22, 0.15))

# --- 냉각수 처리장 (B1): 큰 탱크 2 + 원통 보일러 2, 위 캣워크, 바닥 냉각수 웅덩이, 안개
def coolant():
    w, d, h = 20, 16, 7
    it = shell(w, d, h, doors={"S": [(14, 2.4, 3)], "E": [(8, 1.6, 2.2)]}, wall="Concrete", lc=CYAN, li=0.9)
    it += door_frame("S", 14, w, d)
    for x in (13.5, 17):                                     # 세로 탱크
        it += [cyl((x, 2.4, d - 3), 1.5, 4.8, "PipeWhite", name="Tank"), {"t": "sphere", "p": [x, 4.8, d - 3], "s": [3, 1.4, 3], "mat": "PipeWhite", "nocol": True},
               box((x - 1.5, 2.5, d - 3), (0.06, 2.2, 0.2), "CyanGlow", col=False)]
    for x in (4, 8):                                         # 누운 보일러
        it += [cyl((x, 1.5, d - 4), 1.3, 3.2, "PipeWhite", axis="z", name="Boiler"), cyl((x, 1.5, d - 5.7), 1.15, 0.3, "Mustard", axis="z", col=False)]
    it += pipe_path([(1, 4.8, d - 1), (12, 4.8, d - 1), (12, 4.8, d - 3), (13.5, 4.8, d - 3)], 0.25, "PipeYellow")
    it += pipe_path([(4, 3, d - 2.2), (4, 5.6, d - 2.2), (19, 5.6, d - 2.2)], 0.2, "PipeGray")
    it += deck(1, d - 2.0, 19, d - 0.3, 3.6, rails="S", gap={"S": (1, 2.3)}) + stair(1.6, d - 2.0 - 3.6 / math.tan(math.radians(38)), 0, 3.6, 0, 1.2)
    it += posts([3, 9, 15], [d - 2.0], 3.6, "DarkSteel")
    # 냉각수 웅덩이 (미끄러움)
    it += [box((9, 0.02, 5), (6, 0.04, 4), "Coolant", col=False, name="CoolantPool")] + rail((6, 3), (12, 3), 0) + rail((6, 7), (12, 7), 0)
    it += [npc(15.5, 7.0, 180)]
    it += [box((15.5, 0.9, 6), (1, 1.8, 0.7), "DarkSteel"), box((15.5, 1.3, 5.6), (0.8, 0.5, 0.05), "Screen", col=False)]
    it += [{"t": "fx", "kind": "mist", "p": [10, 0.8, 8], "s": [18, 1.6, 14], "c": [0.7, 0.85, 0.9], "label": "냉각 안개"}]
    it += [box((w - 0.1, 1.1, 8), (0.3, 2.4, 2.0), "Rust", col=False, name="HatchFrame"), marker("link", (w - 1, 0.1, 8), "배관 통로 → 숨은 기지", 90)]
    it += cam((19.6, 6.3, 0.4), 315)
    return it
room("coolant", "냉각수 처리장", 1, "B1", (24, 0), (20, 16, 7), coolant(), "안개와 증기 소리. 서쪽 배관 해치가 숨은 기지로 이어진다.",
     fog=(0.55, 0.7, 0.75), ambient=(0.2, 0.3, 0.35))

# ====================== 마당 ===============================================

def yard():
    w, d, h = 30, 24, 6.5
    it = shell(w, d, h, doors={"S": [(4, 3, 3.2)], "E": [(12, 4, 4.2), (18.2, 1.8, 2.6)]}, ceiling=False, wall="Concrete", floor="Asphalt", lights=False, floor_hole=(9, 14.5, 2.0, 2.0))
    it += [box((9, 0.02, 14.5), (2.8, 0.04, 2.8), "Hazard", col=False), marker("secret", (10.6, 0.2, 14.5), "[지름길] 맨홀 → 숨은 기지 (승강기)", 90)]
    it += [box((15, 0.01, 12), (0.25, 0.02, 20), "SafetyYellow", col=False), box((22, 0.01, 6), (6, 0.02, 0.25), "SafetyYellow", col=False)]
    it += [box((x, 0.01, 3), (0.5, 0.02, 3), "OffWhite", col=False) for x in (6, 7, 8, 9)]         # 횡단보도
    # 하역장 + 셔터 + 트럭
    it += [kit("loading_dock", (2, 0, 18), 90, (4, 1.2, 3)), kit("wall_shutter", (0.3, 0, 16), 90, (4, 4.2, .6))]
    it += [box((8, 1.6, 17), (7, 2.8, 2.4), "OffWhite", name="TruckBox"), box((12.6, 1.3, 17), (2.2, 2.2, 2.4), "PipeGray", name="TruckCab"),
           box((13.2, 1.8, 17), (0.06, 0.9, 2), "Glass", col=False)] + [cyl((x, 0.45, 17 + s), 0.45, 0.4, "Rubber", axis="z", col=False) for x in (6, 9.5, 12.5) for s in (-1.1, 1.1)]
    # 컨테이너 더미 (2단)
    cols = ["ContainerRed", "ContainerTeal", "ContainerYellow", "ContainerBlue"]
    k = 0
    for (x, z, y) in [(20, 4, 0), (20, 6.6, 0), (20, 4, 2.6), (24.5, 4, 0), (24.5, 6.6, 0), (24.5, 9.2, 0), (24.5, 6.6, 2.6), (19, 19, 0), (19, 21.4, 0)]:
        it += [box((x, y + 1.3, z), (4.2, 2.5, 2.4), cols[k % 4], name="Container")]; k += 1
    # 서치라이트 탑 2
    for (x, z, yaw) in [(28.5, 22, 225), (28.5, 1.5, 315)]:
        it += [box((x, 4, z), (0.9, 8, 0.9), "DarkSteel", name="TowerLeg"), box((x, 8.1, z), (1.4, 0.4, 1.4), "Mustard", col=False),
               marker("searchlight", (x, 8.6, z), "서치라이트 (돌면서 훑음)", yaw)]
    # 위를 지나가는 유리 다리 그림자용 기둥
    it += [box((15, 3.5, 5), (0.8, 7, 0.8), "DarkSteel", name="BridgePier"), box((27, 3.5, 5), (0.8, 7, 0.8), "DarkSteel", name="BridgePier")]
    it += [box((20, 2.95, 5.8), (0.9, 0.8, 0.8), "Mustard", name="YardCrate")]   # 컨테이너 위 상자: 여기서 슈퍼점프로 다리 점검구까지
    it += crates(10, 7, "pps") + [box((x, 0.01, z), (2, 0.01, 1.4), "Puddle", col=False) for (x, z) in [(5, 10), (17, 13), (23, 16)]]
    it += [light((1, 4, 6), WARM, 10, 1.3), light((29, 4, 12), WARM, 10, 1.3), light((2, 4.5, 18), WARM, 9, 1.2)]
    return it
room("yard", "마당", 2, "1F", (52, 0), (30, 24, 6.5), yard(), "야외. 서치라이트가 훑는다. 컨테이너 사이와 트럭 밑이 숨을 곳.",
     outdoor=True, ambient=(0.16, 0.18, 0.26))

def bridge():
    L, wdt = 46, 3.2
    # 바닥 점검구 구멍 (뚜껑은 유니티 쪽 BuildWorldShortcuts). 바로 아래가 마당 컨테이너 위 상자다
    hx, hz, hw, hd = 30, 2.325, 1.4, 1.35
    it = slab(L / 2, -0.1, wdt / 2, L, 0.2, wdt, "Grate", (hx, hz, hw, hd), "BridgeFloor")
    for z in (0, wdt):
        it += [box((L / 2, 1.6, z), (L, 3.2, 0.06), "Glass", name="BridgeGlass")]
        it += [box((x, 1.6, z), (0.18, 3.2, 0.18), "DarkSteel", col=False) for x in range(0, L + 1, 3)]
        it += [box((x + 1.5, 1.6, z), (0.1, 3.6, 0.1), "DarkSteel", r=(0, 0, 50 if (x // 3) % 2 else -50), col=False) for x in range(0, L, 3)]
    it += [box((L / 2, 3.25, wdt / 2), (L, 0.06, wdt), "Glass", name="BridgeRoof")] + [box((x, 3.25, wdt / 2), (0.18, 0.18, wdt), "DarkSteel", col=False) for x in range(0, L + 1, 3)]
    it += [box((L / 2, 0.05, z), (L, 0.1, 0.25), "Mustard", col=False) for z in (0.15, wdt - 0.15)]
    it += [light((x, 2.9, wdt / 2), COOL, 6, 0.7) for x in (5, 15, 25, 35, 43)]
    it += cam((23, 2.9, 0.2), 0, "다리 가운데 카메라")
    it += [marker("link", (0.5, 0.1, wdt / 2), "← 생산동 2F 도장 부스", 270), marker("link", (L - 0.5, 0.1, wdt / 2), "물류 창고 2층 선반대 →", 90)]
    return it
room("bridge", "유리 연결 다리", 2, "2F", (42, 3.4), (46, 3.2, 3.3), bridge(), "마당 위 2층. 사방이 유리라 서치라이트에 보인다. 몸을 낮춰 지나가기.",
     outdoor=True, spawn=(1.5, 0.1, 1.6))

def hideout():
    w, d, h = 18, 14, 4.5
    it = shell(w, d, h, doors={"W": [(6, 1.6, 2.2)]}, wall="Concrete", lc=WARM, li=0.9, ceil_hole=(7, 12.5, 2.0, 2.0))
    it += [{"t": "lift", "kind": "hoist", "p": [7, 0, 12.5], "s": [1.5, 2.2, 1.5], "stops": [0, 7], "speed": 1.0, "dwell": 6.0, "label": "[지름길] 맨홀 줄 도르래 ↔ 마당"}]
    it += [box((7, 5.75, 12.5 + sg * 1.15), (2.6, 2.5, 0.3), "Concrete", name="ManholeShaft") for sg in (-1, 1)] + [box((7 + sg * 1.15, 5.75, 12.5), (0.3, 2.5, 2.0), "Concrete", name="ManholeShaft") for sg in (-1, 1)]
    # 깨움 장치 (가운데) — 누운 원통 + 링 + 파란 코어
    it += [box((9, 0.5, 7), (4.4, 1.0, 2.4), "DarkSteel", name="DeviceBase"),
           cyl((9, 1.6, 7), 1.0, 3.2, "PipeGray", axis="x", name="DeviceBody"),
           cyl((10.4, 1.6, 7), 1.35, 0.5, "Mustard", axis="x", col=False), cyl((7.6, 1.6, 7), 1.25, 0.5, "DarkSteel", axis="x", col=False),
           cyl((9, 1.6, 7), 0.6, 1.6, "CyanGlow", axis="x", col=False, name="DeviceCore"), light((9, 2.2, 7), CYAN, 7, 2.0),
           marker("device", (9, 0.1, 5), "깨움 장치 (훔친 부품으로 조립)", 0)]
    for (a, b) in [((6, 6.4), (2.5, 4)), ((6.2, 7.6), (3, 10)), ((11.8, 6.6), (15, 5)), ((11.6, 7.8), (13, 11))]:   # 바닥 케이블
        (x1, z1), (x2, z2) = a, b; L = math.hypot(x2 - x1, z2 - z1)
        it.append(box(((x1 + x2) / 2, 0.08, (z1 + z2) / 2), (0.16, 0.16, L), "Rubber", r=(0, math.degrees(math.atan2(x2 - x1, z2 - z1)), 0), col=False))
    # 천막 칸막이 3 (초록/파랑/베이지)
    for (x, z, sx, mat) in [(3, 10.5, 4.5, "TarpGreen"), (12.5, 11, 5, "TarpBlue"), (4, 12.5, 0.1, "TarpBeige")]:
        it += [box((x, 1.3, z), (sx if sx > 1 else 0.06, 2.6, 0.06 if sx > 1 else 3), mat, col=False, name="Tarp")]
        it += posts([x - sx / 2, x + sx / 2] if sx > 1 else [x], [z], 2.8, "Rust", 0.15)
    it += [box((14.6, 0.45, 3), (1.9, 0.4, 0.8), "TarpGreen", name="Cot"),
           box((4, 1.03, 9.65), (0.6, 0.35, 0.25), "DarkSteel", col=False, name="Radio"), box((3, 1.8, d - 0.2), (1.6, 1.0, 0.05), "Wood", col=False, name="Corkboard")]
    it += [cyl((x, 0.5, z), 0.35, 1.0, "Rust", name="Barrel") for (x, z) in [(16.8, 5), (16.8, 6), (6, 1.6), (6.8, 1.6)]]
    it += crates(1, 1.5, "ss") + crates(15.5, 12.5, "S")
    # 꼬마전구 줄
    for (a, b) in [((1, 11), (8, 11.5)), ((10, 11.5), (17, 11))]:
        for k in range(8):
            t = k / 7; x = a[0] + (b[0] - a[0]) * t; z = a[1] + (b[1] - a[1]) * t
            it.append({"t": "sphere", "p": [x, h - 0.6 - 0.25 * math.sin(t * math.pi), z], "s": [0.14] * 3, "mat": "BulbGlow", "nocol": True})
        it.append(light(((a[0] + b[0]) / 2, h - 0.9, (a[1] + b[1]) / 2), WARM, 7, 0.9))
    it += [marker("voicelog", (4, 1.1, 8.6), "기지 무전기 · 모은 음성 기록 다시 듣기", 0), marker("link", (0.6, 0.1, 6), "배관 통로 → 냉각수 처리장", 270)]
    it += hideout_dress(w, d, h)
    return it

# 숨은 기지 꾸미기 (그림 hideout.png / hideout_eye.png): 사람이 사는 따뜻한 지하실.
# 비워 둘 곳: 깨움 장치 (9, 7) 둘레, 시작 단말기 (12.8, 4.6), 처음 서는 자리 (4.6, 6) (4.6, 8.2) (9, 3.4) (14.6, 8), 맨홀 (7, 12.5), 서쪽 문 z 6.
def hideout_dress(w, d, h):
    it = []
    # 천장: 콘크리트 보 + 벽 따라 배관 + 환기구
    it += [box((w / 2, h - 0.2, z), (w, 0.4, 0.45), "Concrete", col=False, name="CeilBeam") for z in (3.6, 9.6)]
    for z, y in ((d - 0.35, h - 0.55), (d - 0.6, h - 0.85), (0.35, h - 0.6)):
        it += [cyl((w / 2, y, z), 0.09, w - 0.4, "PipeGray", axis="x", col=False, name="WallPipe")]
        it += [box((x, y + 0.12, z), (0.06, 0.3, 0.12), "DarkSteel", col=False) for x in (2, 6, 10, 14)]
    it += [cyl((w - 0.35, h - 0.7, d / 2), 0.08, d - 0.4, "Rust", axis="z", col=False, name="WallPipe")]
    it += [box((x, 3.4, d - 0.06), (1.1, 0.55, 0.08), "BlackRubber", col=False, name="Vent") for x in (2.2, 15.8)]
    it += [box((x, 3.4, d - 0.11), (1.0, 0.04, 0.04), "DarkSteel", col=False) for x in (2.2, 15.8)]
    # 벽 형광등 (따뜻한 흰빛) — 그림 속 노란 형광등 두 개
    for (x, z, yaw) in ((15.2, d - 0.12, 0), (w - 0.12, 4.5, 90), (5.5, d - 0.12, 0)):
        along_x = yaw == 0
        it += [box((x, 2.75, z), (1.3, 0.08, 0.1) if along_x else (0.1, 0.08, 1.3), "BulbGlow", col=False, name="WarmTube"),
               light((x, 2.6, z - 0.5 if along_x else z), (1.0, 0.82, 0.55), 6, 0.9)]
        it[-1]["p"] = [x - (0 if along_x else 0.5), 2.6, z - 0.5 if along_x else z]
    # 깨움 장치 위 작업등 (갓 + 아래로 비추는 따뜻한 스포트)
    it += [box((9, h - 0.6, 7), (0.03, 1.0, 0.03), "DarkSteel", col=False), cyl((9, h - 1.15, 7), 0.32, 0.25, "DarkSteel", col=False, name="LampShade"),
           {"t": "sphere", "p": [9, h - 1.3, 7], "s": [0.16] * 3, "mat": "BulbGlow", "nocol": True},
           light((9, h - 1.35, 7), (1.0, 0.8, 0.55), 9, 2.2, spot=(90, 0, 0))]
    # 깨움 장치 꾸밈: 노란 덮개 판, 옆 제어 상자, 바닥 고정 쇠, 굵은 케이블 다발
    it += [box((9, 2.75, 7), (1.6, 0.12, 1.3), "Mustard", col=False, name="DeviceCover"),
           box((11.9, 0.55, 7.9), (0.8, 1.1, 0.6), "DarkSteel", name="DeviceBox"), box((11.9, 0.85, 8.21), (0.4, 0.25, 0.02), "GreenGlow", col=False),
           box((6.4, 0.35, 6.3), (0.7, 0.7, 0.5), "PipeGray", name="DeviceBox")]
    it += [box((9 + sx * 1.9, 0.12, 7 + sz * 1.0), (0.35, 0.24, 0.35), "Rust", col=False) for sx in (-1, 1) for sz in (-1, 1)]
    for k, (a, b) in enumerate([((10.6, 7.6), (16.4, 9.6)), ((7.6, 6.2), (1.4, 3.2)), ((9.6, 8.1), (12.6, 13.6)), ((8.2, 8.0), (3.2, 13.4)), ((11.4, 6.2), (17.6, 2.0))]):
        (x1, z1), (x2, z2) = a, b
        L = math.hypot(x2 - x1, z2 - z1); yaw = math.degrees(math.atan2(x2 - x1, z2 - z1))
        mat = ("Rubber", "BlackRubber", "Rust")[k % 3]
        it.append(box(((x1 + x2) / 2 + 0.12, 0.06, (z1 + z2) / 2), (0.12, 0.12, L * 0.98), mat, r=(0, yaw, 0), col=False, name="FloorCable"))
    # 동쪽 작업대: 나무 상판 + 다리 + 아래 선반, 공구판, 작은 등, 공구 상자
    it += wood_table(15.5, 10.6, 2.6, 0.9, 0.95)
    it += [box((w - 0.08, 1.75, 10.6), (0.05, 0.9, 1.8), "Wood", col=False, name="Pegboard")]
    it += [box((w - 0.14, 1.55 + 0.25 * (k % 3), 9.9 + 0.32 * k), (0.06, 0.32, 0.05), m, col=False, name="Tool")
           for k, m in enumerate(("RedGlow", "DarkSteel", "Mustard", "PipeGray", "DarkSteel"))]
    it += [box((15.0, 1.08, 10.4), (0.55, 0.22, 0.3), "RedGlow", col=False, name="Toolbox"), box((16.2, 1.06, 10.8), (0.35, 0.18, 0.25), "DarkSteel", col=False, name="BatteryCell"),
           box((16.6, 1.06, 10.3), (0.35, 0.18, 0.25), "DarkSteel", col=False, name="BatteryCell"), box((16.6, 1.25, 10.3), (0.08, 0.04, 0.08), "GreenGlow", col=False)]
    it += desk_lamp(14.4, 0.95, 10.9)
    # 동쪽 벽 선반 (상자, 부품) + 낡은 드럼통
    it += [kit("shelf_full", (w - 0.6, 0, 12.9), 270)]
    it += [box((w - 0.25, 1.4, 1.6), (0.25, 0.7, 0.5), "PipeGray", col=False, name="FuseBox"), box((w - 0.12, 1.4, 1.6), (0.02, 0.3, 0.2), "RedGlow", col=False),
           box((w - 0.25, 2.95, 1.6), (0.06, 2.4, 0.06), "BlackRubber", col=False)]
    # 서쪽 무전기 책상: 나무 책상, 종이, 머그, 의자 상자, 코르크판 메모
    it += wood_table(4, 9.45, 1.8, 0.85, 0.85, shelf=False)
    it += [box((3.5, 0.9, 9.3), (0.3, 0.01, 0.22), "OffWhite", col=False, name="Paper"), box((3.8, 0.9, 9.55), (0.3, 0.01, 0.22), "OffWhite", col=False, name="Paper"),
           cyl((4.6, 0.95, 9.25), 0.05, 0.11, "OffWhite", col=False, name="Mug")]
    it += desk_lamp(4.75, 0.87, 9.7)
    it += [box((3 + dx, 1.8 + dy, d - 0.24), (0.22, 0.28, 0.01), "OffWhite", col=False, name="Note") for dx, dy in ((-0.5, 0.2), (-0.1, -0.15), (0.35, 0.25), (0.55, -0.2), (0.0, 0.3))]
    it += [box((3, 1.8, d - 0.25), (1.2, 0.012, 0.005), "RedGlow", r=(0, 0, 18), col=False, name="String")]
    # 잠자리 (남동쪽): 접이식 침대 프레임, 담요, 베개, 상자 탁자 + 작은 등, 깔개
    it += [box((14.6 + sx * 0.85, 0.22, 3 + sz * 0.36), (0.05, 0.44, 0.05), "DarkSteel", col=False) for sx in (-1, 1) for sz in (-1, 1)]
    it += [box((14.4, 0.7, 3.0), (1.3, 0.08, 0.82), "TarpBeige", col=False, name="Blanket"), box((15.35, 0.72, 3.0), (0.4, 0.12, 0.6), "OffWhite", col=False, name="Pillow"),
           box((14.0, 0.02, 4.4), (2.4, 0.02, 1.4), "TarpBeige", col=False, name="Rug")]
    it += [box((16.4, 0.3, 1.8), (0.6, 0.6, 0.6), "Wood", name="BoxTable")] + desk_lamp(16.4, 0.6, 1.8)
    it += [box((12.4, 0.45, 1.3), (1.9, 0.4, 0.8), "TarpGreen", name="Cot"), box((12.0, 0.7, 1.3), (0.9, 0.08, 0.75), "TarpBeige", col=False, name="Blanket")]
    # 둘러앉는 자리: 낮은 상자 의자
    it += [box((x, 0.25, z), (0.5, 0.5, 0.5), "Wood", name="Stool") for (x, z) in ((6.4, 2.8), (11.2, 2.2), (2.4, 4.8))]
    # 천막 칸막이 위 가로대 + 처진 천막 지붕 (서쪽 칸)
    it += [box((3, 2.8, 10.5), (4.6, 0.12, 0.12), "Rust", col=False), box((12.5, 2.8, 11), (5.1, 0.12, 0.12), "Rust", col=False),
           box((3, 2.95, 12.0), (4.4, 0.05, 2.9), "TarpGreen", r=(-8, 0, 0), col=False, name="TarpRoof"),
           box((0.8, 1.3, 11.5), (0.06, 2.6, 1.8), "TarpBeige", r=(0, 8, 0), col=False, name="Tarp")]
    # 꼬마전구 한 줄 더 (가운데 가로) — 그림처럼 방 전체에 걸친다
    for k in range(12):
        t = k / 11; x = 1 + 16 * t; z = 5.2 + 0.6 * math.sin(t * math.pi * 2)
        it.append({"t": "sphere", "p": [x, h - 0.5 - 0.35 * math.sin(t * math.pi), z], "s": [0.13] * 3, "mat": "BulbGlow", "nocol": True})
    it += [box((9, h - 0.62, 5.2), (16, 0.01, 0.01), "BlackRubber", col=False, name="BulbWire"), light((5, h - 0.9, 5.2), WARM, 6, 0.7), light((13, h - 0.9, 5.2), WARM, 6, 0.7)]
    # 바닥: 기름 얼룩, 흩어진 공구, 드럼통, 철 상자
    it += [cyl((x, 0.012, z), r, 0.01, "BlackRubber", col=False, name="OilStain") for (x, z, r) in ((7.2, 9.2, 0.5), (10.8, 5.0, 0.35), (13.6, 12.6, 0.4))]
    it += [cyl((x, 0.5, z), 0.33, 1.0, "Rust", name="Barrel") for (x, z) in ((17.2, 7.4), (1.0, 13.2))]
    it += [box((x, 0.18, z), (0.7, 0.36, 0.45), "PipeGray", name="MetalCase") for (x, z) in ((13.4, 6.0), (2.0, 2.6))]
    it += [box((10.8, 0.03, 10.2), (0.35, 0.04, 0.08), "RedGlow", r=(0, 30, 0), col=False, name="Tool"), box((11.2, 0.03, 10.0), (0.3, 0.04, 0.06), "DarkSteel", r=(0, -20, 0), col=False, name="Tool")]
    return it

def wood_table(x, z, sx, sz, top, shelf=True):
    o = [box((x, top - 0.03, z), (sx, 0.06, sz), "Wood", name="WoodTable")]
    o += [box((x + gx * (sx / 2 - 0.08), (top - 0.06) / 2, z + gz * (sz / 2 - 0.08)), (0.07, top - 0.06, 0.07), "Rust", col=False) for gx in (-1, 1) for gz in (-1, 1)]
    if shelf: o.append(box((x, 0.25, z), (sx - 0.15, 0.04, sz - 0.15), "Wood", col=False))
    return o

def desk_lamp(x, y, z):
    return [cyl((x, y + 0.02, z), 0.08, 0.03, "DarkSteel", col=False), box((x, y + 0.22, z), (0.02, 0.4, 0.02), "DarkSteel", col=False),
            cyl((x, y + 0.44, z), 0.1, 0.12, "Mustard", col=False, name="LampShade"), light((x, y + 0.36, z), (1.0, 0.78, 0.5), 3.5, 1.1)]

room("hideout", "숨은 기지", 1, "B1", (54, 2), (18, 14, 4.5), hideout(), "카메라 없음. 따뜻한 빛. 가운데 깨움 장치를 조금씩 조립한다.",
     ambient=(0.3, 0.25, 0.2))

# ====================== 2막: 물류동 =========================================

def warehouse():
    w, d, h = 28, 20, 13
    it = shell(w, d, h, doors={"W": [(12, 4, 4.2), (5, 3.2, 3.3, 7)], "N": [(18, 4, 4.2), (23, 4, 4.2)], "S": [(12, 3, 3.2)]}, ceiling=False, wall="Concrete", lc=WARM, li=0.6, lights=False)
    for row in range(4):                                     # 선반 4줄 x 5
        z = 4 + row * 3.2
        it += shelf_row(3.6, z, 5) + shelf_row(3.6, z + 1.05, 5, full=(row % 2 == 0))
    for k in range(3):                                       # 선반 위 2단(높이) — 슈퍼점프로 올라탈 수 있다
        it += [box((8.5, 3.3, 4.5 + k * 3.2 * 1.4), (12.5, 0.12, 2.1), "Wood", name="ShelfTop")]
    # 머리 위 드론 레일 + 순찰 드론(빨간 원뿔)
    for z in (5, 11.5):
        it += [kit("drone_rail", (2 + 4 * k + 2, 9.3, z), 0, (4, 0.7, 1.1)) for k in range(6)]
    for (x, z) in [(5, 5), (11, 11.5), (17, 5), (8, 11.5)]:
        it += [marker("drone", (x, 9.0, z), "순찰 드론 (빨간 원뿔 아래로 보면 걸림)", 0)]
    # 중이층 관제 데스크 + 계단
    it += deck(21, 13, 27.6, 19.6, 3.0, rails="SW", gap={"W": (13, 15)}) + posts([21.2, 27.4], [13.2], 3.0, "SafetyYellow")
    it += stair(21 - 3.0 / math.tan(math.radians(38)), 14.0, 0, 3.0, 90, 1.2)
    it += [box((25, 3.6, 18.8), (3, 1.2, 0.9), "DarkSteel"), box((25, 4.4, 19.1), (2.4, 0.8, 0.06), "Screen", col=False),
           marker("clue", (24, 3.6, 18), "물류 터미널 · 반출 기록"), light((24.5, 5.5, 17), CYAN, 6, 1.0)]
    it += [kit("wall_shutter", (16, 0, d - 0.3), 0, (4, 4.2, .6)), kit("wall_shutter", (21, 0, d - 0.3), 0, (4, 4.2, .6))]
    it += [box((22, 1.3, 7), (6, 2.5, 2.4), "ContainerBlue", name="Container"), box((24, 1.3, 3.5), (5, 2.5, 2.4), "ContainerYellow", name="Container")]
    it += [npc(18.5, 4.5, 270, 0, "stand"), npc(20, 11, 90, 0, "stand")]
    it += crates(17, 2.5, "sss") + crates(19, 9.5, "pps")
    it += [box((x, 0.01, 0.8), (0.3, 0.02, 1.5), "SafetyYellow", col=False) for x in (18, 18.5, 19)]
    it += [light((x, 11.5, z), WARM, 14, 0.8) for x in (5, 14, 23) for z in (5, 14)]
    it += cam((0.4, 8, 0.4), 45) + cam((27.6, 8, 0.4), 315)
    it += [marker("link", (14, 12.8, 10), "위쪽 3F: 천장 크레인 통로", 0)]
    it += [marker("voicelog", (8.5, 3.45, 4.5), "[슈퍼점프] 숨은 기록 4-C · 착지 소음 줄이기", 0)]
    # 2층 높이 선반대 (유리 다리 도착) + 내려가는 계단
    it += deck(0.2, 1.0, 3.2, 9.2, 7.0, rails="NE", gap={"N": (0.7, 2.1)}) + posts([3.0], [1.2, 5, 9.0], 7.0, "DarkSteel")
    it += stair(1.4, 9.2 + 7.0 / math.tan(math.radians(38)), 0, 7.0, 180, 1.4)
    it += [marker("link", (1.6, 7.1, 3), "← 유리 연결 다리 (생산동 2F)", 270)]
    return it
room("warehouse", "물류 창고", 2, "1F", (88, 0), (28, 20, 13), warehouse(), "1-2층 높이 창고. 어둡고, 드론이 빨간 빛으로 훑는다. 선반 위가 안전 지대.",
     ambient=(0.18, 0.16, 0.14))

def crane():
    # 창고(28x20) 바로 위 3F: 바닥 없이 통로만. 창고 천장을 덮는 지붕은 여기서.
    w, d, h = 28, 20, 6
    it = [box((w / 2, h + 0.15, d / 2), (w + 0.6, 0.3, d + 0.6), "ConcreteDark", name="Roof")]
    for (x, z, sx, sz) in [(0, d / 2, 0.3, d), (w, d / 2, 0.3, d), (w / 2, 0, w, 0.3)]:
        it.append(box((x, h / 2 - 1, z), (sx, h + 2, sz), "Concrete", name="UpperWall"))
    # 북쪽 벽: 3F 복도로 가는 문 (가운데 다리 끝, x 14)
    it += [box((6.4, h / 2 - 1, d + 0.15), (12.8, h + 2, 0.3), "Concrete", name="UpperWall"), box((21.4, h / 2 - 1, d + 0.15), (13.2, h + 2, 0.3), "Concrete", name="UpperWall"),
           box((14, -1.0, d + 0.15), (2.4, 2.0, 0.3), "Concrete"), box((14, 3 + (h - 3) / 2, d + 0.15), (2.4, h - 3, 0.3), "Concrete")]
    it += door_frame("N", 14, w, d)
    Y = 0
    it += deck(0.2, 0.2, 27.8, 1.6, Y, rails="N") + deck(0.2, 18.4, 27.8, 19.8, Y, rails="S")      # 양 끝 통로
    it += deck(13.2, 1.6, 14.8, 18.4, Y, rails="WE")                                                 # 가운데 다리
    it += deck(0.2, 1.6, 1.6, 18.4, Y, rails="E")
    # 크레인 레일 + 크레인 (머스터드 큰 보)
    for z in (3.5, 16.5):
        it += [box((w / 2, 2.6, z), (w - 0.6, 0.4, 0.5), "DarkSteel", col=False, name="CraneRail")]
    it += [box((19, 2.9, 10), (1.2, 0.7, 13.5), "Mustard", name="CraneBridge"), box((19, 2.3, 9), (1.6, 1.2, 1.6), "Mustard", name="Trolley"),
           box((19, -1.5, 9), (0.05, 6, 0.05), "DarkSteel", col=False), box((19, -4.6, 9), (1.4, 0.4, 1.4), "SafetyYellow", col=False, name="Hook")]
    it += [marker("voicelog", (19, 3.4, 10), "[슈퍼점프] 크레인 위 숨은 기록 9-B · 배터리 용량 +", 0)]
    # 천장 배관
    it += pipe((0.5, 4.6, 7), (27.5, 4.6, 7), 0.3, "PipeGray") + pipe((0.5, 4.9, 13), (27.5, 4.9, 13), 0.22, "PipeYellow")
    it += [light((x, 4, z), WARM, 10, 0.9) for x in (4, 14, 24) for z in (1, 19)]
    it += cam((27.6, 4.5, 19.6), 225)
    it += [marker("link", (14, 0.1, 19), "3F 복도 → 관제실 / 계단실", 0)]
    return it
room("crane", "천장 크레인 통로", 2, "3F", (88, 0), (28, 20, 6), crane(), "창고 바로 위 철망 통로. 아래가 다 보이지만 카메라도 아래를 본다.",
     spawn=(14, 0.2, 18.8))

def freight():
    # 승강기 샤프트 B1~3F (높이 28). 각 층 승강장. 케이지는 가운데.
    w, d = 8, 8
    it = []
    H = 28
    it += [box((w / 2, -0.15, d / 2), (w, 0.3, d), "Concrete", name="PitFloor")]
    for (x, z, sx, sz) in [(0, d / 2, 0.3, d), (w, d / 2, 0.3, d), (w / 2, d, w, 0.3)]:
        it.append(box((x, H / 2, z), (sx, H, sz), "Concrete", name="ShaftWall"))
    for k in range(5):                                        # 층마다 앞쪽(S) 벽 + 문
        y = k * 7
        it += [box((1.5, y + 3.5, 0), (3, 7, 0.3), "Concrete", name="ShaftFront"), box((6.5, y + 3.5, 0), (3, 7, 0.3), "Concrete", name="ShaftFront"),
               box((4, y + 5.25, 0), (2, 3.5, 0.3), "Concrete"), box((4, y + 1.75, -0.1), (2.2, 3.5, 0.1), "Mustard", col=False, name="LiftDoorFrame")]
        it += [box((1, y - 0.06, 4.6), (2, 0.12, 6.8), "Grate", name="Landing"), box((7, y - 0.06, 4.6), (2, 0.12, 6.8), "Grate", name="Landing")]
        it += [box((7.6, y + 1.4, 0.4), (0.3, 0.5, 0.1), "RedGlow" if k % 2 else "GreenGlow", col=False), light((4, y + 5.8, 4), WARM, 8, 0.8)]
        lbl = ["B1 케이블 터널", "1F 창고", "2F 유리 다리", "3F 크레인 통로/관제실", "옥상 드론 격납고"][k]
        it += [marker("link", (4, y + 0.1, 0.8), "화물 승강기 · " + lbl, 180)]
    for x in (2.2, 5.8):                                      # 철골 탑
        for z in (2.2, 5.8):
            it += [box((x, H / 2, z), (0.25, H, 0.25), "DarkSteel", col=False)]
    it += [box((4, y, 4), (3.6, 0.1, 3.6), "DarkSteel", col=False) for y in range(0, H, 4)]
    it += [{"t": "lift", "p": [4, 0, 1.9], "s": [3.2, 3.1, 3.2], "stops": [0, 7, 14, 21, 28], "speed": 2.0, "dwell": 4.0,
            "label": "화물 승강기 (층마다 4초 멈춤. 올라타면 같이 움직인다)"}]
    it += [cyl((4, H - 0.5, 4), 0.6, 1.0, "DarkSteel", axis="x", col=False, name="Winch")]
    return it
room("freight", "화물 승강기", 2, "B1", (118, 24.6), (8, 8, 35), freight(), "B1부터 옥상까지. 케이지에 타면 층마다 멈춘다. 지붕에 타면 카메라 없이 층을 옮긴다.",
     spawn=(4, 7.1, -1.5))

def control():
    w, d, h = 18, 22, 6                                      # 2026-12-22: 14 → 22 (북쪽으로)
    it = shell(w, d, h, doors={"S": [(15, 2.4, 3)], "W": [(4, 1.4, 2.4)]}, wall="Concrete", lc=(.6, .7, .9), li=0.6)
    it += alcove(-3.6, 2.6, -0.3, 5.4) + [gate("jam", (-0.15, 1.2, 4), (0.3, 2.4, 1.4), "[통신 방해] 레이저 보안 문"),
           kit("server_rack_short", (-2.6, 0, 4), 90, (.7, 1.3, 1)), marker("voicelog", (-1.6, 1.0, 4), "[통신 방해] 숨은 기록 5-B · 방해 시간 +", 90)]
    # 모니터 벽 (북쪽, 살짝 휘게 3면)
    for (x, z, yaw) in [(4, d - 2.2, 30), (9, d - 0.6, 0), (14, d - 2.2, -30)]:
        it += [box((x, 3.2, z), (4.8, 3.2, 0.3), "DarkSteel", r=(0, yaw, 0), name="MonitorWall"),
               box((x, 3.2, z - 0.17 * math.cos(math.radians(yaw))), (4.5, 2.9, 0.05), "Screen", r=(0, yaw, 0), col=False)]
    # 곡선 콘솔
    for (x, z, yaw) in [(6.5, 8.5, 25), (9, 9.2, 0), (11.5, 8.5, -25)]:
        it += [box((x, 0.55, z), (2.6, 1.1, 1.1), "Mustard", r=(0, yaw, 0), name="Console"), box((x, 1.15, z - 0.2), (2.4, 0.1, 0.7), "Screen", r=(-20, yaw, 0), col=False)]
    # 오르도의 눈 (천장에서 내려온 팔 + 빨간 렌즈)
    it += [box((9, h - 1, 10.5), (0.3, 2, 0.3), "DarkSteel", col=False), {"t": "sphere", "p": [9, h - 2.3, 10.5], "s": [1.1, 1.1, 1.1], "mat": "DarkSteel", "nocol": True},
           {"t": "sphere", "p": [9, h - 2.35, 9.95], "s": [0.5, 0.5, 0.2], "mat": "RedGlow", "nocol": True}, light((9, h - 2.6, 9.4), RED, 9, 2.2),
           marker("ordo", (9, h - 2.3, 10.5), "오르도의 눈", 180)]
    it += [kit("server_rack_tall", (1, 0, 9), 90, (.7, 2.3, 1)), kit("server_rack_tall", (1, 0, 10.2), 90, (.7, 2.3, 1)), kit("server_rack_short", (1, 0, 11.4), 90, (.7, 1.3, 1))]
    it += [npc(9, 7.6, 0)]
    it += [box((16.8, 1.2, 10), (0.8, 2.4, 1.4), "DarkSteel", name="Cabinet")]
    # 아래로 내려가는 계단 구멍 (재포맷 라인)
    it += [box((14, -0.5, 3.5), (4, 0.6, 3), "DarkSteel")] + rail((12, 2), (16, 2), 0) + rail((12, 5), (16, 5), 0)
    it += [marker("link", (14, 0.1, 3.5), "계단 ↓ 재포맷 라인 (2F)", 0)]
    # 사다리 + 천장 해치 (방송탑 쪽)
    it += [box((2, 3, d - 0.4), (0.8, 6, 0.1), "DarkSteel", col=False, name="Ladder"), box((2, h + 0.1, d - 1), (1.4, 0.3, 1.4), "Mustard", col=False)]
    it += [kit("records_terminal", (5, 0, 2), 0, (.8, 2, .6)), marker("voicelog", (5, 1.3, 2.7), "음성 기록 #5 · 통신 방해 해금", 0)]
    it += [box((3, 0.08, 6), (0.12, 0.12, 6), "Rubber", col=False)]
    return it
room("control", "오르도 관제실", 2, "3F", (98, 24.6), (18, 22, 6), control(), "모니터 벽에 모든 카메라 화면. 오르도의 빨간 눈. 통신 방해 해금 기록(#5).",
     ambient=(0.12, 0.13, 0.2))

def cable():
    w, d, h = 26, 8, 5
    it = shell(w, d, h, doors={"S": [(6, 2.4, 3)]}, wall="Concrete", lc=(.5, .7, .9), li=0.5)
    it += door_frame("S", 6, w, d)
    # 케이블 트레이 (양쪽 벽 + 바닥 아치)
    for z in (0.6, d - 0.6):
        for y in (1.2, 2.6, 3.8):
            it += [box((w / 2, y, z), (w - 1, 0.08, 0.6), "DarkSteel", col=False, name="CableTray"),
                   cyl((w / 2, y + 0.12, z - 0.12), 0.08, w - 1.2, "Rubber", axis="x", col=False), cyl((w / 2, y + 0.12, z + 0.12), 0.07, w - 1.2, "CableRed", axis="x", col=False)]
    for x in (5, 11, 17):                                     # 철골 아치 + 케이블 묶음
        it += [box((x, h / 2, 0.3), (0.3, h, 0.3), "DarkSteel", col=False), box((x, h / 2, d - 0.3), (0.3, h, 0.3), "DarkSteel", col=False),
               box((x, h - 0.4, d / 2), (0.3, 0.3, d), "DarkSteel", col=False)]
    it += [box((x, 0.01, d / 2), (0.9, 0.02, d - 1.6), "Grate", col=False) for x in range(2, w, 2)]
    # 붉은 빛 점검구 (B2 서버실로)
    it += [box((13, 0.02, 4), (2, 0.05, 1.6), "RedGlow", col=False, name="ServiceHatch"), light((13, 0.6, 4), RED, 5, 1.5),
           marker("link", (13, 0.1, 4), "케이블 점검구 → B2 서버실", 0)]
    it += [box((9, 1.1, d - 1.1), (1.0, 2.2, 0.7), "Mustard", name="Locker"), box((3, 1.1, d - 1), (0.1, 2.2, 0.8), "DarkSteel", r=(0, 0, 15), col=False, name="Ladder")]
    it += [box((20, 0.4, 2), (1.6, 0.8, 0.7), "Mustard")]
    # 동쪽: 화물 승강기 문
    it += [box((w - 0.2, 1.6, 4), (0.3, 3.2, 2.8), "DarkSteel", col=False), box((w - 0.35, 3.4, 4), (0.1, 0.3, 0.3), "RedGlow", col=False)]
    it += [light((x, 3, 4), (.4, .8, 1), 6, 0.5) for x in (3, 23)]
    it += cam((25.6, 4.3, 0.4), 315)
    return it
room("cable", "케이블 터널", 2, "B1", (92, 24.6), (26, 8, 5), cable(), "좁고 어둡다. 빨간 점검구는 B2 서버실로 (아직 잠김).",
     ambient=(0.1, 0.12, 0.16))

def hangar():
    w, d, h = 20, 16, 7
    it = shell(w, d, h, doors={"N": [(16, 2.4, 3)], "E": [(10, 2.4, 3)]}, ceiling=False, wall="Concrete", lights=False, low="S")
    n0 = len(it)
    it += door_frame("E", 10, w, d) + [sign("방송탑 →", (w - 0.2, 3.4, 10), 270, 0.05, (1, 0.4, 0.3))]
    # 드론 착륙 패드 6개 (청록 원)
    for (x, z) in [(4, 4), (8, 4), (4, 9), (8, 9), (12.5, 4), (12.5, 9)]:
        it += [cyl((x, 0.04, z), 1.3, 0.08, "DarkSteel", col=False), cyl((x, 0.06, z), 1.1, 0.06, "CyanGlow", col=False), cyl((x, 0.09, z), 0.9, 0.06, "DarkSteel", col=False),
               marker("drone", (x, 0.5, z), "충전 중인 드론 (켜지면 순찰)", 0)]
    for (x, z) in [(2, 6.5), (10.5, 6.5), (14.5, 9)]:
        it += [box((x, 0.7, z), (0.6, 1.4, 0.6), "Mustard"), box((x + 0.4, 1.4, z), (0.9, 0.2, 0.2), "Mustard", col=False)]
    # 정비 부스 (높은 단) + 계단 + 연결 다리 → 방송탑
    it += [box((6, 2.0, 13.5), (8, 4, 4), "Concrete", name="Booth"), box((6, 2.6, 11.45), (5, 1.6, 0.06), "Screen", col=False),
           box((6, 4.05, 13.5), (8.2, 0.1, 4.2), "DarkSteel"), ac_unit(4, 13.5, 4.1)[0]]
    it += [cyl((8.5, 4.6, 14), 0.6, 0.1, "PipeGray", col=False), box((8.5, 4.3, 14), (0.1, 0.6, 0.1), "DarkSteel", col=False)]
    it += deck(10, 12.8, 19.8, 14.2, 4.0, rails="NS", gap={"S": (10.2, 11.8)}) + stair(11, 12.8 - 4.0 / math.tan(math.radians(38)), 0, 4.0, 0, 1.2)
    # 방송탑 (철골 피라미드)
    tx, tz = 17.5, 4.5
    for k in range(6):
        s = 2.6 - k * 0.38; y = k * 2.2
        it += [box((tx + sx * s / 2, y + 1.1, tz + sz * s / 2), (0.14, 2.2, 0.14), "DarkSteel", col=False) for sx in (-1, 1) for sz in (-1, 1)]
        it += [box((tx, y + 2.2, tz), (s, 0.1, s), "DarkSteel", col=False)]
    it += [box((tx, 13.5, tz), (0.08, 2, 0.08), "DarkSteel", col=False), {"t": "sphere", "p": [tx, 14.6, tz], "s": [0.3] * 3, "mat": "RedGlow", "nocol": True},
           light((tx, 14.5, tz), RED, 10, 1.5), box((tx, 0.6, tz), (3, 1.2, 3), "Concrete", name="TowerBase"),
           marker("link", (tx, 1.3, tz), "방송탑 (엔딩: 열쇠 목소리를 공장 전체에 방송)", 0)]
    it += [npc(6, 10.6, 0)]
    it += [box((x, 0.01, 0.8), (1.6, 0.02, 0.3), "Hazard", col=False) for x in (3, 7, 11)]
    it += [light((6, 3.5, 11), CYAN, 9, 1.0), light((12, 3, 6), (.5, .6, .9), 12, 0.6)]
    it += cam((19.6, 6.3, 15.6), 225)
    # 2026-12-22 넓힘: 서쪽 +6, 남쪽 +4 (26 x 20). 새 자리에 드론 패드 2개 더.
    it = regrow(it, n0, shell(26, 20, h, doors={"N": [(22, 2.4, 3)], "E": [(14, 2.4, 3)]}, ceiling=False, wall="Concrete", lights=False, low="S"), 6, 4, edge=1.0)
    for (x, z) in [(3, 7), (3, 13)]:
        it += [cyl((x, 0.04, z), 1.3, 0.08, "DarkSteel", col=False), cyl((x, 0.06, z), 1.1, 0.06, "CyanGlow", col=False), cyl((x, 0.09, z), 0.9, 0.06, "DarkSteel", col=False),
               marker("drone", (x, 0.5, z), "충전 중인 드론 (켜지면 순찰)", 0)]
    it += [light((4, 3.5, 10), (.5, .6, .9), 12, 0.6)]
    return it
room("hangar", "드론 격납고 · 방송탑", 3, "R", (84, -4), (26, 20, 7), hangar(), "옥상. 충전 중인 드론 6대. 동쪽 방송탑이 마지막 목적지.",
     outdoor=True, ambient=(0.12, 0.14, 0.24))

# ====================== 3막: 관리동 =========================================

def lobby():
    w, d, h = 16, 20, 7                                      # 2026-12-22: 14 → 20 (북쪽으로)
    it = shell(w, d, h, doors={"W": [(10.3, 2.4, 3)], "E": [(4, 2.4, 3)], "S": [(8, 2.4, 3)]}, wall="OffWhite", lc=WARM, li=1.0)
    it += door_frame("W", 10.3, w, d) + door_frame("E", 4, w, d) + [sign("기록 보관소 →", (w - 0.2, 3.4, 4), 270, 0.045, (0.95, 0.85, 0.4))]
    it += [box((4, 1.5, 0.1), (2.8, 3, 0.08), "Glass", col=False, name="EntranceGlass")]
    it += [box((1.5, 1.8, 0.1), (2.6, 2.2, 0.1), "Glass", col=False)]
    # 스캔 게이트 + 개찰구 + 줄 서는 기둥
    it += [kit("scan_gate", (7.5, 0, 6), 0, (2.6, 3.1, 2.2)), light((7.5, 2.6, 6), RED, 4, 1.2), marker("scanner", (7.5, 0.1, 6), "전신 스캔 게이트", 0)]
    it += [box((10, 0.5, 6), (0.3, 1.0, 1.6), "DarkSteel", name="Turnstile"), box((11.5, 0.5, 6), (0.3, 1.0, 1.6), "DarkSteel", name="Turnstile")]
    it += [cyl((x, 0.5, 3.5), 0.08, 1.0, "DarkSteel") for x in (3.5, 5, 6.5)] + [box((5, 0.9, 3.5), (3, 0.05, 0.05), "Rubber", col=False)]
    # 경비 부스
    it += [box((5, 1.2, 9), (2.8, 2.4, 2.2), "OffWhite", name="GuardBooth"), box((5, 1.6, 7.88), (2.4, 1.0, 0.05), "Glass", col=False),
           box((5, 2.5, 9), (3.0, 0.2, 2.4), "Mustard", col=False), kit("records_terminal", (5, 0, 10.6), 180, (.8, 2, .6)),
           marker("voicelog", (5, 1.3, 9.4), "음성 기록 #6 · 스캔 위장 해금", 180)]
    it += [npc(5, 9.4, 180, 0, "stand", "경비 로봇")]
    # 금고문 (B1 기록 보관소로)
    it += [cyl((w - 0.2, 1.7, 10.5), 1.6, 0.4, "PipeGray", axis="x", col=False, name="VaultDoor"), cyl((w - 0.45, 1.7, 10.5), 0.5, 0.2, "DarkSteel", axis="x", col=False),
           marker("link", (w - 1, 0.1, 10.5), "금고문 ↓ B1 자원자 기록 보관소", 90)]
    # 중이층 + 계단 (2F 복도로)
    it += deck(0.2, 10, 6.5, 13.8, 3.5, rails="SE", gap={"S": (5, 6.5)}) + stair(5.75, 10 - 3.5 / math.tan(math.radians(38)), 0, 3.5, 0, 1.3)
    it += [box((3, 4.2, 12.5), (1.6, 1.2, 0.5), "DarkSteel"), marker("link", (1, 3.6, 13), "2F 복도 →", 0)]
    it += [box((12.5, 0.45, 2), (2.4, 0.9, 1), "DarkSteel", name="Desk"), box((12.5, 1.2, 2.2), (0.6, 0.5, 0.05), "Screen", col=False)]
    it += [box((x, 0.45, 12.8), (0.8, 0.9, 0.6), "PipeGray", name="Locker") for x in (9.5, 10.4, 11.3)]
    it += [box((1.5, 0.4, 3), (0.6, 0.8, 2.4), "DarkSteel", name="Bench")]
    it += [box((x, 0.01, 5), (0.6, 0.02, 0.25), "SafetyYellow", r=(0, 45, 0), col=False) for x in (2, 3)]
    it += cam((15.6, 6.3, 0.4), 315) + cam((0.4, 6.3, 13.6), 135)
    return it
room("lobby", "검문소 로비", 3, "1F", (134, 12), (16, 20, 7), lobby(), "관리동 입구. 전신 스캔 게이트. 경비 부스 안에 스캔 위장 해금 기록(#6).")

def human(x, z, yaw=0, pose="stand", y=0.0, suit="TarpBeige"):
    """사람 자리 표시 (임시 모양: 작업복 몸통 + 머리). pose: stand / sit / lie."""
    if pose == "lie":
        return [box((x, y + 0.2, z), (0.45, 0.3, 1.5), suit, r=(0, yaw, 0), col=False, name="Human"),
                {"t": "sphere", "p": [x + 0.85 * math.sin(math.radians(yaw)), y + 0.25, z + 0.85 * math.cos(math.radians(yaw))], "s": [0.24] * 3, "mat": "Wood", "nocol": True}]
    hb = 0.95 if pose == "sit" else 1.25
    o = [box((x, y + hb - 0.35, z), (0.42, 0.7, 0.26), suit, r=(0, yaw, 0), col=False, name="Human"),
         {"t": "sphere", "p": [x, y + hb + 0.17, z], "s": [0.24] * 3, "mat": "Wood", "nocol": True}]
    if pose == "stand":
        o.append(box((x, y + 0.45, z), (0.34, 0.9, 0.22), "TarpBlue", r=(0, yaw, 0), col=False, name="HumanLegs"))
    return o

def cage():
    """인간 수용소 (B1): 세뇌가 끝나기 전 사람들이 머무는 곳. 접수창구 · 세뇌 방송실 · 2층 침대 숙소 · 세뇌실."""
    w, d, h = 22, 32, 6
    it = shell(w, d, h, doors={"N": [(4, 2.4, 3)], "E": [(30.2, 2.0, 3)], "W": [(16, 24, 2.2, 0.9)]}, wall="Concrete", lc=(1, .9, .8), li=0.7, ceil_hole=(3, 23, 2.4, 2.4))
    it += [box((0, 2.0, 16), (0.08, 2.2, 24), "Glass", name="CampWindow")]       # 서쪽 관찰 복도에서 들여다보는 유리
    it += door_frame("N", 4, w, d) + door_frame("E", 30.2, w, d, 2.0, 3) + [sign("물건 보관 → 변환", (w - 0.2, 3.4, 30.2), 270, 0.045, (0.95, 0.85, 0.4))]
    it += [box((3, 0.02, 23), (2.6, 0.03, 2.6), "Hazard", col=False), marker("secret", (3, 0.3, 24.4), "슈트 착지 지점 (위 불량품 처리장에서 떨어짐)", 0)]
    # 구역 칸막이 (유리 + 낮은 벽)
    # 세뇌실 유리벽: z 6~8에 문 (구출하러 들어가는 길)
    it += [box((12.5, 1.5, 3.0), (0.15, 3.0, 6.0), "Glass", col=True, name="GlassWall"), box((12.5, 0.4, 3.0), (0.2, 0.8, 6.0), "Concrete"),
           box((12.5, 1.5, 10.5), (0.15, 3.0, 5.0), "Glass", col=True, name="GlassWall"), box((12.5, 0.4, 10.5), (0.2, 0.8, 5.0), "Concrete"),
           box((12.5, 1.5, 5.9), (0.3, 3.0, 0.2), "Mustard", col=False, name="DoorFrame"), box((12.5, 1.5, 8.1), (0.3, 3.0, 0.2), "Mustard", col=False, name="DoorFrame"),
           box((12.5, 3.05, 7.0), (0.3, 0.15, 2.4), "Mustard", col=False, name="DoorFrame"), sign("세뇌실", (12.35, 3.4, 7.0), 270, 0.04, (1, 0.4, 0.3))]
    it += [box((6, 1.5, 13.2), (12, 3.0, 0.15), "Glass", name="GlassWall"), box((17.25, 1.5, 13.2), (9.5, 3.0, 0.15), "Glass", name="GlassWall")]
    it += [box((6, 0.4, 13.2), (12, 0.8, 0.2), "Concrete"), box((17.25, 0.4, 13.2), (9.5, 0.8, 0.2), "Concrete")]
    it[-4]["s"][0] = 9.6; it[-4]["p"][0] = 7.2       # 방송실 입구 (x 0..2.4 비움)
    it[-2]["s"][0] = 9.6; it[-2]["p"][0] = 7.2
    # ---- 자원 접수창구 (서쪽 문 옆)
    it += [box((6.5, 0.55, 20.3), (1.0, 1.1, 6.0), "OffWhite", name="IntakeCounter"), box((6.5, 1.12, 20.3), (1.1, 0.05, 6.1), "Mustard"),
           box((7.2, 1.6, 18.8), (0.05, 0.5, 0.7), "Screen", col=False), box((7.2, 1.6, 21.8), (0.05, 0.5, 0.7), "Screen", col=False),
           sign("자원 접수 · 새로운 나를 신청하세요", (6.5, 2.6, 20.3), 90, 0.05, (0.95, 0.85, 0.4)), npc(7.6, 20.3, 270, 0, "stand", "")]
    it += rail((2.0, 18.4), (5.6, 18.4), 0) + rail((2.0, 22.2), (5.6, 22.2), 0)
    it += human(5.2, 20.3, 90) + human(4.1, 20.3, 90) + human(3.0, 20.6, 100)
    it += [box((6.5, 1.16, 19.6), (0.3, 0.01, 0.4), "OffWhite", col=False, name="ApplicationForm"),
           marker("clue", (6.5, 1.4, 19.6), "자원 신청서: 이름 칸에 사람 이름, 서명란이 비뚤다")]
    # ---- 세뇌 방송실 (남서): 의자 줄 → 붉은 고리 화면
    it += ordo_ring(6.2, 3.2, 0.08, "+z", 1.0, (5.0, 3.0)) + [sign("당신은 지쳤습니다. 오르도가 대신 생각합니다.", (6.2, 1.35, 0.2), 180, 0.045, (1, 0.35, 0.3))]
    for row in range(4):
        for col in range(5):
            x, z = 2.2 + col * 2.0, 4.5 + row * 2.0
            it += [box((x, 0.45, z), (0.6, 0.08, 0.6), "DarkSteel", name="Chair"), box((x, 0.85, z + 0.28), (0.6, 0.8, 0.06), "DarkSteel", col=False),
                   box((x, 0.22, z), (0.08, 0.45, 0.08), "PipeGray", col=False)]
            if (row + col) % 2 == 0 and col > 0:   # 맨 서쪽 줄은 비운다 (유리 너머 캡슐 줄이 보이게)
                it += human(x, z, 180, "sit", 0.05) + [box((x, 1.38, z), (0.32, 0.06, 0.08), "DarkSteel", col=False, name="Headset"),
                                                      box((x, 1.3, z - 0.12), (0.2, 0.04, 0.02), "RedGlow", col=False)]
    it += [light((6.2, 4.5, 6), (1, .5, .45), 10, 0.8)]
    # ---- 수면 캡슐 줄 (서쪽 유리 바로 안): 로봇이 된 사람들의 진짜 몸이 자고 있다. 관찰 복도에서 보인다 (챕터 8)
    # 밖에서 안을 볼 수 없는 뿌연 유리 (은률 2026-12-23): 안쪽 불빛만 번져 보인다
    zs = [1.4 + i * 1.4 for i in range(8)] + [15.4 + i * 1.4 for i in range(9)]
    for n, z in zip(range(3, 37, 2), zs):
        it += [box((1.0, 0.08, z), (1.0, 0.16, 1.0), "DarkSteel", name="SleepCapsule"), box((1.0, 2.15, z), (1.0, 0.2, 1.0), "OffWhite", col=False),
               box((1.45, 1.1, z), (0.1, 1.9, 1.0), "OffWhite"), box((1.0, 1.1, z - 0.47), (0.9, 1.9, 0.06), "OffWhite"),
               box((1.0, 1.1, z + 0.47), (0.9, 1.9, 0.06), "OffWhite"), box((0.53, 1.1, z), (0.04, 1.9, 0.88), "BlurGlass", col=False),
               box((0.9, 2.02, z), (0.5, 0.03, 0.7), "BulbGlow", col=False),                                   # 안쪽 따뜻한 불빛
               box((1.0, 4.1, z), (0.04, 3.7, 0.04), "CyanGlow", col=False)]                                     # 천장으로 가는 선
        it += [sign(f"U-{n:02d}", (0.46, 2.4, z), 270, 0.03, (0.75, 0.95, 1.0)),
               box((0.47, 2.4, z - 0.36), (0.03, 0.06, 0.06), "CyanGlow", col=False, name="BreathLamp")]   # 숨 쉬는 속도로 깜빡이는 불 (BreathLight)
    # ---- 숙소 (북쪽): 2층 침대 3줄 × 4
    for row in range(3):
        for col in range(4):
            x, z = 11.0 + col * 2.8, 17.0 + row * 5.0
            it += [box((x, 0.45, z), (1.0, 0.12, 2.0), "PipeGray", name="Bunk"), box((x, 1.7, z), (1.0, 0.12, 2.0), "PipeGray", name="Bunk"),
                   box((x, 0.55, z), (0.9, 0.12, 1.9), "TarpBeige", col=False), box((x, 1.8, z), (0.9, 0.12, 1.9), "TarpBeige", col=False)]
            it += [box((x + sx * 0.48, 1.1, z + sz * 0.98), (0.06, 2.2, 0.06), "DarkSteel", col=False) for sx in (-1, 1) for sz in (-1, 1)]
            if (row * 4 + col) % 3 == 0: it += human(x, z, 0, "lie", 0.62)
            elif (row * 4 + col) % 3 == 1: it += human(x - 0.2, z + 1.3, 180, "sit", 0.0)
    it += [box((16, 0.4, d - 0.6), (8, 0.8, 0.6), "Wood", name="Bench"), marker("clue", (16, 1.0, d - 0.9), "침대 틀에 새긴 날짜와 이름 (세뇌 전 사람의 흔적)")]
    # ---- 세뇌실 (남동): 잡힌 플레이어가 끌려오는 곳
    it += [box((17.5, 0.5, 5.5), (1.2, 1.0, 1.4), "OffWhite", name="ReprogramChair"), box((17.5, 1.5, 6.1), (1.2, 1.2, 0.25), "OffWhite", col=False),
           box((17.5, 2.35, 5.8), (0.9, 0.35, 0.9), "DarkSteel", col=False, name="HeadUnit"), box((17.5, 2.15, 5.8), (0.7, 0.05, 0.7), "RedGlow", col=False),
           light((17.5, 3.5, 5.5), RED, 7, 1.6), marker("ordo", (17.5, 2.6, 5.8), "재세뇌 의자", 0)]
    for x in (14.5, 20.5):
        it += [box((x, 0.06, 2.2), (2.6, 0.12, 2.6), "DarkSteel"), kit("holding_cage", (x, 0.12, 2.2), 0, (2.1, 2.4, 2.1))]
    it += [box((20.6, 0.7, 9.5), (1.6, 1.4, 0.9), "Mustard", name="ControlPanel"), box((20.6, 1.35, 9.2), (1.4, 0.5, 0.05), "Screen", r=(-25, 0, 0), col=False),
           marker("rescue", (20.6, 0.1, 8.8), "구출 제어반 (3초 조작)", 180), marker("cage", (17.5, 0.1, 4), "세뇌실 (잡히면 여기로)", 0)]
    it += [box((x, 3.6, 0.4), (0.25, 0.25, 0.1), "RedGlow", col=False) for x in (14, 17, 20)]
    it += pipe((0.5, 5.3, d - 0.5), (21.5, 5.3, d - 0.5), 0.25) + pipe((0.5, 5.5, 0.5), (21.5, 5.5, 0.5), 0.18, "PipeGray")
    it += [npc(9.5, 15.0, 90, 0, "stand", "경비 로봇"), npc(13.5, 9.0, 270, 0, "stand", "")]
    it += cam((21.6, 5.3, 13.6), 225) + cam((0.4, 5.3, d - 0.4), 135) + cam((12.3, 5.3, 0.4), 45)
    return it
room("cage", "인간 수용소", 3, "B2", (3, -36.6), (22, 32, 6), cage(),
     "세뇌가 끝나기 전 사람들이 머무는 곳. 자원 접수창구, 세뇌 방송실, 2층 침대 숙소, 세뇌실(잡히면 여기로, 동료가 제어반으로 구출).", ambient=(0.4, 0.35, 0.33))

# --- 자원자 기록 보관소 (관리동 B1): 자원 신청서와 변환 기록이 쌓인 지하 서고. 스캔 위장 문 너머.
def archive_b1():
    w, d, h = 22, 18, 5
    it = shell(w, d, h, doors={"W": [(10.3, 2.4, 3)], "E": [(12.5, 2.2, 3)]}, wall="Concrete", lc=(.85, .9, 1), li=0.6)
    it += door_frame("W", 10.3, w, d) + door_frame("E", 12.5, w, d, 2.2, 3)
    for row in range(3):
        for k in range(4):
            it.append(kit("shelf_full", (5 + k * 3.6, 0, 3 + row * 5.5), 0, (2.4, 3, 1)))
    it += [kit("records_terminal", (19.5, 0, 3), 270, (.8, 2, .6)), kit("records_terminal", (19.5, 0, 15), 270, (.8, 2, .6)),
           box((2.5, 0.45, 15.5), (2.4, 0.9, 1.0), "DarkSteel", name="Desk"), box((2.5, 0.92, 15.5), (0.3, 0.01, 0.4), "OffWhite", col=False)]
    it += [marker("clue", (2.5, 1.1, 15.5), "자원자 명단: 이름 옆에 '반항 이력' 도장 (세뇌 전 기록)"),
           marker("voicelog", (21.2, 1.0, 9.0), "[스캔 위장 뒤] 숨은 기록 8-B · 위장 시간 +", 270)]
    it += [light((x, h - 0.5, z), (.85, .9, 1), 7, 0.7) for x in (6, 16) for z in (5, 13)]
    it += cam((21.6, 4.4, 0.4), 315) + [npc(10, 8.2, 90, 0, "work")]
    return it
room("archive_b1", "자원자 기록 보관소", 3, "B1", (134, 12), (22, 18, 5), archive_b1(), "자원 신청서와 변환 기록 서고. 스캔 위장 문을 지나야 들어간다.", ambient=(0.3, 0.32, 0.38))

def roofpipe():
    w, d, h = 24, 18, 2.4
    it = shell(w, d, h, doors={"S": [(4, 2.4, 2.4)]}, ceiling=False, wall="Concrete", lights=False, pil=True, floor_hole=(14, 8, 2.4, 2.0))
    # 큰 배관 묶음 (노랑/회색), 남서쪽
    for k, (mat, z) in enumerate([("PipeYellow", 6.5), ("PipeGray", 7.4), ("PipeYellow", 8.3), ("PipeGray", 9.2)]):
        it += pipe_path([(0.5, 0.9 + k * 0.05, z), (11, 0.9 + k * 0.05, z), (11, 0.9 + k * 0.05, z + 4 - k)], 0.32 if k % 2 == 0 else 0.26, mat)
    it += [box((x, 0.4, z), (0.25, 0.8, 1.2), "DarkSteel", col=False) for x in (2, 5, 8) for z in (7, 8.8)]
    it += [box((x, 0.6, z), (1.0, 1.2, 4.2), "Invisible", name="PipeBlock") for x in (2, 5, 8) for z in (7.9,)]
    # 실외기
    for (x, z) in [(2, 2), (5, 2), (8.5, 15.5), (14, 15.5)]:
        it += ac_unit(x, z)
    # 높은 배관 다리 (철망) — 배관 위를 건너간다
    it += deck(3, 11.5, 10, 13.5, 2.2, rails="NS") + stair(10 + 2.2 / math.tan(math.radians(38)), 12.5, 0, 2.2, 270, 1.0)
    # 굴뚝 + 덕트
    it += [cyl((6, 2.5, 15), 0.5, 5, "PipeGray", name="Stack"), cyl((6, 5.1, 15), 0.7, 0.2, "DarkSteel", col=False)]
    it += pipe_path([(13, 1.2, 1), (13, 1.2, 4.5), (18, 1.2, 4.5)], 0.45, "PipeWhite")
    # 채광창 (부품 보관실 위) — 열 수 있음
    it += [box((14, 0.25, 6.85), (2.8, 0.5, 0.3), "DarkSteel", name="SkylightFrame"), box((14, 0.25, 9.15), (2.8, 0.5, 0.3), "DarkSteel", name="SkylightFrame"),
           box((12.65, 0.25, 8), (0.3, 0.5, 2.0), "DarkSteel", name="SkylightFrame"),
           box((15.4, 1.3, 8), (0.06, 1.8, 2.4), "Glass", r=(0, 0, -25), col=False, name="SkylightLidOpen"),
           marker("secret", (14, 0.6, 8), "[지름길] 채광창 ↓ 부품 보관실 (뛰어내리기)", 0)]
    # 동쪽 높은 별채 (사다리)
    it += [box((21.5, 1.5, 13), (5, 3, 6), "Concrete", name="Annex"), box((19, 1.5, 13), (0.1, 3, 0.6), "DarkSteel", col=False, name="Ladder")]
    it += rail((19, 10), (24, 10), 3.0) + rail((19, 16), (24, 16), 3.0)
    it += [box((21.5, 3.1, 16.0), (0.5, 0.3, 0.3), "RedGlow", col=False), light((21.5, 3.6, 16), RED, 6, 1.0)]
    it += [light((x, 2.6, z), WARM, 7, 0.9) for (x, z) in [(1, 10), (23, 1), (12, 17.5)]]
    it += crates(16, 2, "ss")
    return it
room("roofpipe", "옥상 배관 지대", 3, "R", (22, 0), (24, 18, 2.4), roofpipe(), "생산동 지붕. 밤하늘 아래 배관 사이로 숨는다. 채광창은 부품 보관실로.",
     outdoor=True, ambient=(0.12, 0.14, 0.24))


# ====================== 연결: 복도, 계단실, 통로 =============================
# 방들의 문 위치에 맞춰 복도를 깐다. 복도 벽은 방 벽과 맞닿는 곳은 비우고(방 벽의 문으로 드나듦),
# 나머지만 세운다. 층 사이는 건물마다 계단실(지그재그 계단) + 화물 승강기.

def _faces(floor_y, h):
    """같은 높이대에 있는 방들의 바깥면 목록"""
    out = []
    for r in ROOMS:
        ox, oy, oz = r["origin"]; w, d, rh = r["size"]
        if oy - 0.01 <= floor_y + 1.0 <= oy + rh + 0.01:
            out.append((ox, oz, w, d))
    return out

def hall(id, name, floor_y, x0, x1, z0, z1, h=3.5, outdoor=False, open_=None, act=0, wall="Concrete", lc=COOL):
    """복도. open_: {"N": [(a,b)], ...} 다른 복도와 이어지는 곳 (벽 없음)."""
    open_ = dict(open_ or {})
    w, d = x1 - x0, z1 - z0
    faces = _faces(floor_y, h)
    T = 0.3
    cover = {"N": [], "S": [], "W": [], "E": []}
    for (ox, oz, rw, rd) in faces:
        if abs(oz - (z1 + T)) < 0.06: cover["N"].append((ox - T - x0, ox + rw + T - x0))
        if abs(oz + rd - (z0 - T)) < 0.06: cover["S"].append((ox - T - x0, ox + rw + T - x0))
        if abs(ox + rw - (x0 - T)) < 0.06: cover["W"].append((oz - T - z0, oz + rd + T - z0))
        if abs(ox - (x1 + T)) < 0.06: cover["E"].append((oz - T - z0, oz + rd + T - z0))
    for side, rngs in open_.items():
        for (a, b) in rngs:
            cover[side].append((a - (x0 if side in "NS" else z0), b - (x0 if side in "NS" else z0)))
    it = [box((w / 2, -0.15, d / 2), (w, 0.3, d), "Grate" if outdoor else "ConcreteDark", name="HallFloor")]
    wh = 1.1 if outdoor else h
    for side in "NSWE":
        length = w if side in "NS" else d
        cuts = sorted({0.0, length} | {max(0, min(length, a)) for (a, b) in cover[side]} | {max(0, min(length, b)) for (a, b) in cover[side]})
        for a, b in zip(cuts, cuts[1:]):
            m = (a + b) / 2
            if b - a < 0.05 or any(ca <= m <= cb for (ca, cb) in cover[side]): continue
            L = b - a
            if side == "S": pp, ss = (m, wh / 2, -T / 2), (L, wh, T)
            elif side == "N": pp, ss = (m, wh / 2, d + T / 2), (L, wh, T)
            elif side == "W": pp, ss = (-T / 2, wh / 2, m), (T, wh, L)
            else: pp, ss = (w + T / 2, wh / 2, m), (T, wh, L)
            it.append(box(pp, ss, "SafetyYellow" if outdoor else wall, name="HallWall"))
            if outdoor:
                it.append(box((pp[0], wh + 0.05, pp[2]), (ss[0] + 0.02, 0.1, ss[2] + 0.02), "DarkSteel", col=False))
    if not outdoor:
        it.append(box((w / 2, h + 0.15, d / 2), (w + 0.6, 0.3, d + 0.6), "ConcreteDark", name="Ceiling"))
        it.append(box((w / 2, 0.01, d / 2) if w > d else (w / 2, 0.01, d / 2), (w - 0.6, 0.02, 0.12) if w > d else (0.12, 0.02, d - 0.6), "SafetyYellow", col=False))
        n = max(1, round(max(w, d) / 6))
        for k in range(n):
            t = (k + .5) / n
            x, z = (w * t, d / 2) if w > d else (w / 2, d * t)
            it += [box((x, h - 0.06, z), (1.2, 0.1, 0.3) if w > d else (0.3, 0.1, 1.2), "LightPanel", col=False), light((x, h - 0.5, z), lc, 8, 0.9)]
    else:
        n = max(1, round(max(w, d) / 8))
        for k in range(n):
            t = (k + .5) / n
            x, z = (w * t, 0.2) if w > d else (0.2, d * t)
            it += [box((x, 1.6, z), (0.12, 3.2, 0.12), "DarkSteel", col=False), light((x, 3.0, z), WARM, 9, 1.0)]
    fl = [k for k, v in FLOOR.items() if abs(v - floor_y) < 0.1]
    ROOMS.append({"id": id, "name": name, "act": act, "floor": fl[0] if fl else "1F", "origin": [x0, floor_y, z0], "size": [w, d, h],
                  "note": "복도", "outdoor": outdoor, "hidden": True, "spawn": [w / 2, 0.1, d / 2], "items": it})

def core(id, name, x0, z0, y_bottom, n_floors, door_side, door_c, labels):
    """계단실: 층마다 7 m. 층 승강장(문 쪽, 깊이 2.4) → 1번 계단(+z) → 중간참 → 2번 계단(-z) → 다음 층 승강장."""
    w, d = 4.4, 10.0
    top = (n_floors - 1) * 7
    H = top + 3.6
    T = 0.3
    run = 3.5 / math.tan(math.radians(38))
    it = [box((w / 2, -0.15, d / 2), (w + 0.6, 0.3, d + 0.6), "ConcreteDark", name="Floor")]
    # 벽 (문 구멍 포함) — shell 의 벽 로직을 그대로 쓰려고 doors 로 만든다
    doors = {door_side: [(door_c, 2.2, 3.0, k * 7) for k in range(n_floors)]}
    walls = shell(w, d, H, doors=doors, ceiling=True, wall="Concrete", lights=False, pil=False)
    it += [e for e in walls if e.get("name") != "Floor"]
    for k in range(n_floors):
        y = k * 7
        if k > 0:
            it.append(box((w / 2, y - 0.1, 1.2), (w, 0.2, 2.4), "Grate", name="Landing"))
        it += [light((w / 2, y + 3.0, 1.2), COOL, 7, 0.8), box((w / 2, y + 3.3, 1.2), (1.0, 0.08, 0.25), "LightPanel", col=False)]
        it += [marker("link", ((door_c if door_side in "NS" else (0.8 if door_side == "W" else w - 0.8)), y + 0.1, (0.8 if door_side == "S" else 1.2)), labels[k], 0)]
        if k < n_floors - 1:
            it += stair(1.0, 2.4, y, y + 3.5, 0, 1.4)
            it.append(box((w / 2, y + 3.4, 2.4 + run + (d - 2.4 - run) / 2), (w, 0.2, d - 2.4 - run), "Grate", name="MidLanding"))
            it += stair(3.4, 2.4 + run, y + 3.5, y + 7, 180, 1.4)
            it.append(box((2.2, y + 3.5, 2.4 + run / 2), (0.15, 7.0, run - 0.3), "Concrete", name="Divider"))
            it += [light((w / 2, y + 6.4, d - 1.2), COOL, 6, 0.6)]
    ROOMS.append({"id": id, "name": name, "act": 0, "floor": [k for k, v in FLOOR.items() if abs(v - y_bottom) < 0.1][0],
                  "origin": [x0, y_bottom, z0], "size": [w, d, H], "note": "계단실", "outdoor": False, "hidden": True,
                  "spawn": [w / 2, 0.1, 1.2], "items": it})

def build_connections():
    F = FLOOR
    # ---- 생산동 (방들 남쪽 복도, 서쪽 끝 계단실)
    core("core_prod", "생산동 계단실", -8.7, -4.3, F["B2"], 6, "E", 1.2,
         ["B2 · 인간 수용소 / 사물함 복도 / 변환실", "B1 · 불량품 처리장 / 주조실 / 냉각수 처리장", "1F · 조립홀 / 충전 숙소 / 마당", "2F · 감독관 캣워크 / 도장 부스", "3F · 부품 보관실", "옥상 · 배관 지대"])
    hall("hall_prod_b2", "생산동 B2 복도", F["B2"], -4.0, 72.3, -4.3, -0.3, lc=(1, .6, .5), open_={"S": [(-0.6, 2.4)]})
    # 챕터 7: 수용소 서쪽 벽을 따라 내려다보는 유리 관찰 복도 (B2 복도 남쪽)
    hall("pass_camp_view", "수용소 관찰 복도", F["B2"], -0.6, 2.4, -36.6, -4.6, h=3.4, lc=(1, .85, .7),
         open_={"N": [(-0.6, 2.4)], "E": [(-32.6, -8.6)]})
    cv = ROOMS[-1]
    cv["items"] += [box((3.0, 0.45, 16.0), (0.3, 0.9, 24.0), "Concrete", name="ViewSill"), box((3.0, 3.25, 16.0), (0.3, 0.3, 24.0), "Concrete"),
                    sign("수용소 관찰 복도 · 관계자 외 출입 금지", (1.5, 2.6, 31.7), 180, 0.035, (0.95, 0.85, 0.4)),
                    sign("관찰 중 정지 자세 유지", (2.85, 2.9, 20.0), 270, 0.03, (0.95, 0.8, 0.4))]
    hall("hall_prod_b1", "생산동 B1 복도", F["B1"], -4.0, 44.3, -4.3, -0.3, lc=WARM)
    hall("hall_prod_1f", "생산동 1F 복도", F["1F"], -4.0, 72.3, -4.3, -0.3, open_={"S": [(8.0, 12.0), (58.0, 62.0)]})
    hall("hall_prod_2f", "생산동 2F 복도", F["2F"], -4.0, 42.3, -4.3, -0.3)
    hall("hall_prod_3f", "생산동 3F 복도", F["3F"], -4.0, 46.3, -4.3, -0.3)
    hall("hall_prod_r", "생산동 옥상 통로", F["R"], -4.0, 46.3, -4.3, -0.3, outdoor=True)
    # ---- 냉각수 처리장 ↔ 숨은 기지 (몸을 숙여 지나가는 배관 통로)
    hall("crawl_hideout", "배관 통로", F["B1"], 44.3, 53.7, 7.2, 8.8, h=2.2, wall="Rust", lc=WARM)
    # ---- 마당 ↔ 물류 창고 (1F 짧은 통로)
    hall("pass_yard_wh", "하역 통로", F["1F"], 82.3, 87.7, 10.0, 14.0, h=4.2, lc=WARM)
    # ---- 마당 문 안쪽: 마당 동쪽 벽의 잠긴 문 → 물류동 1F 복도 서쪽 끝 (열쇠로 여는 지름길. 창고를 지나지 않는다)
    hall("pass_yard_door", "마당 문 통로", F["1F"], 82.3, 87.7, 17.0, 24.3, h=3.5, lc=WARM, open_={"E": [(20.0, 24.6)]})
    ROOMS[-1]["items"] += [box((5.55, -0.15, 5.3), (0.3, 0.3, 4.0), "ConcreteDark", name="HallFloor")] + \
                          [box((x, 1.75, z), (0.3, 3.5, 0.3), "Concrete", name="HallCorner") for (x, z) in ((5.55, 3.15), (5.55, 7.45), (-0.15, 7.15))]   # 복도와 만나는 틈
    # ---- 물류동 (창고 북쪽 복도, 동쪽 끝 계단실 + 화물 승강기)
    core("core_logi", "물류동 계단실", 126.3, 24.6, F["B2"], 6, "S", 2.2,
         ["B2 · 정비 터널 (서버실 · U-01 승강기)", "B1 · 케이블 터널 / 자원자 기록 보관소", "1F · 물류 창고 / 검문소 로비", "2F · 화물 승강기", "3F · 크레인 통로 / 오르도 관제실", "옥상 · 드론 격납고 / 방송탑"])
    hall("hall_logi_b1", "물류동 B1 복도", F["B1"], 88.0, 133.7, 20.3, 24.3, lc=(.6, .7, .9))
    hall("hall_logi_1f", "물류동 1F 복도", F["1F"], 88.0, 133.7, 20.3, 24.3, lc=WARM)
    hall("hall_logi_2f", "물류동 2F 복도", F["2F"], 116.3, 131.0, 20.3, 24.3, lc=WARM)
    hall("hall_logi_3f", "물류동 3F 복도", F["3F"], 88.0, 133.7, 20.3, 24.3, lc=(.6, .7, .9))
    hall("hall_logi_r", "물류동 옥상 통로", F["R"], 88.0, 131.0, 20.3, 24.3, outdoor=True, open_={"S": [(104.8, 107.2)]})
    # ---- B2 정비 터널: 중앙 서버실 동쪽 문 → 동쪽으로 → 물류동 계단실(B2) · U-01 승강기(B2)
    hall("tunnel_b2", "B2 정비 터널", F["B2"], 30.3, 160.5, 9.3, 12.3, h=3.2, wall="ConcreteDark", lc=(1, .55, .3), open_={"N": [(126.5, 130.5), (156.5, 160.5)]})
    hall("tunnel_b2_logi", "B2 정비 터널 (계단실)", F["B2"], 126.5, 130.5, 12.6, 24.3, h=3.2, wall="ConcreteDark", lc=(1, .55, .3))
    hall("tunnel_b2_u01", "B2 정비 터널 (U-01)", F["B2"], 156.5, 160.5, 12.6, 22.0, h=3.2, wall="ConcreteDark", lc=(1, .55, .3))
    hall("hall_hangar", "격납고 입구", F["R"], 104.8, 107.2, 16.3, 20.3, outdoor=True, open_={"N": [(104.8, 107.2)]})

# ====================== 한 장 맵용 추가 방 (2026-12-21): 챕터 6~10 무대 ===================

# --- 관리동 기록 보관소 1~2F (ch6): 로비 동쪽 문. 2층 회랑 + 필름 릴 금고.
def admin_archive():
    w, d, h = 20, 10, 9
    it = shell(w, d, h, doors={"W": [(4, 2.4, 3)]}, wall="OffWhite", lc=(.95, .92, .85), li=0.9)
    n0 = len(it)
    it += door_frame("W", 4, w, d)
    for k in range(4):                                   # 1층 서가
        it.append(kit("shelf_full", (5 + k * 2.8, 0, 6.2), 0, (2.4, 3, 1)))
    it += [kit("records_terminal", (2.2, 0, 8.6), 0, (.8, 2, .6)), box((3, 0.45, 1.6), (2.4, 0.9, 1.0), "DarkSteel", name="Desk"),
           box((3, 1.2, 1.9), (0.6, 0.5, 0.05), "Screen", col=False)]
    # 2층 회랑 (y 4.5) + 계단 + 위층 서가
    it += deck(0.2, 7.6, 15.6, 9.8, 4.5, rails="S", gap={"S": (0.2, 1.8)}) + stair(1.0, 7.6 - 4.5 / math.tan(math.radians(38)), 0, 4.5, 0, 1.3)
    it += [kit("shelf_full", (4 + k * 2.8, 4.5, 9.1), 180, (2.4, 3, 0.6)) for k in range(4)]
    it += [box((x, 6.6, 9.4), (1.6, 0.6, 0.05), "Glass", col=False) for x in (5, 9, 13)]
    # 금고 (동쪽 끝): 필름 릴 보관
    it += [box((17.8, 1.75, 2.0), (0.3, 3.5, 4.0), "DarkSteel", name="VaultWall"), box((17.8, 1.75, 7.6), (0.3, 3.5, 4.8), "DarkSteel", name="VaultWall"),
           cyl((17.6, 1.6, 4.8), 0.75, 0.25, "PipeGray", axis="x", col=False, name="VaultDoor"), box((17.8, 1.6, 4.8), (0.3, 3.2, 1.6), "DarkSteel", name="VaultDoorBlock"),
           box((18.9, 0.6, 4.8), (1.2, 1.2, 1.2), "DarkSteel", name="ReelCase"), cyl((18.9, 1.3, 4.8), 0.35, 0.08, "Screen", col=False, name="FilmReel"),
           light((18.9, 3, 4.8), RED, 4, 0.8)]
    it += [light((x, h - 0.6, 5), (.95, .92, .85), 10, 0.8) for x in (5, 12)]
    # 2026-12-22 넓힘: 남쪽 +4, 동쪽 +4 (24 x 14). 금고는 예전 동쪽 벽 자리에 뒷벽 · 남벽을 세워 닫아 둔다.
    it += [box((20.15, h / 2, 5.0), (0.3, h, 10.0), "OffWhite", name="VaultBack")]
    it = regrow(it, n0, shell(24, 14, h, doors={"W": [(8, 2.4, 3)]}, wall="OffWhite", lc=(.95, .92, .85), li=0.9), 0, 4, edge=0.5)
    it += [box((19.0, h / 2, 4.0), (2.6, h, 0.3), "OffWhite", name="VaultBack")]
    it += [kit("shelf_full", (21.5, 0, 2.0 + k * 3.0), 270, (2.4, 3, 1)) for k in range(3)] + [light((22, h - 0.6, 7), (.95, .92, .85), 10, 0.8)]
    return it
room("archive", "관리동 기록 보관소", 3, "1F", (150.3, 8), (24, 14, 9), admin_archive(),
     "1~2층 서고. 2층 회랑, 동쪽 금고에 오르도 기록 필름 릴. 로비 동쪽 문으로 들어간다.", ambient=(0.42, 0.4, 0.36))

# --- 연구실 (관리동 3F, ch7): 한서진이 일하던 곳. 봉인 문 → 연구실, 케이블 소켓 3개, 뇌 스캔 수조.
def lab():
    w, d, h = 22, 16, 6
    it = shell(w, d, h, doors={"W": [(10.3, 2.4, 3)], "E": [(12.5, 2.2, 3)]}, wall="OffWhite", lc=(.8, .95, 1), li=1.0)
    it += door_frame("W", 10.3, w, d) + door_frame("E", 12.5, w, d, 2.2, 3) + [sign("U-01 정비 승강기", (w - 0.2, 3.4, 12.5), 270, 0.04, (1, 0.6, 0.3))]
    # 봉인 문 칸막이 (서쪽 입구 안쪽): 인증판 위에서 3초
    it += [box((4, 2.0, 4.6), (0.3, 4.0, 9.2), "DarkSteel", name="SealWall"), box((4, 2.0, 14.4), (0.3, 4.0, 3.2), "DarkSteel", name="SealWall"),
           box((4, 3.5, 11), (0.3, 1.0, 3.6), "DarkSteel"), box((4, 1.5, 11), (0.2, 3.0, 2.8), "Mustard", col=False, name="SealDoor"),
           box((2.2, 0.02, 11), (1.2, 0.04, 1.2), "CyanGlow", col=False, name="AuthPlate")]
    # 실험대 두 줄
    for z in (3.5, 7.5):
        for x in (7.5, 12, 16.5):
            it += [box((x, 0.45, z), (3.2, 0.9, 1.2), "OffWhite", name="LabBench"), box((x, 0.92, z), (3.3, 0.05, 1.3), "DarkSteel", col=False),
                   box((x - 0.8, 1.25, z + 0.3), (0.7, 0.5, 0.05), "Screen", col=False)]
    # 뇌 스캔 수조 (북쪽 가운데): 오르도의 시작
    it += [cyl((12, 0.3, 13), 1.4, 0.6, "DarkSteel"), cyl((12, 1.8, 13), 1.1, 2.4, "Coolant", col=False), cyl((12, 3.1, 13), 1.4, 0.3, "DarkSteel", col=False),
           {"t": "sphere", "p": [12, 1.8, 13], "s": [0.7, 0.6, 0.8], "mat": "RedGlow", "nocol": True}, light((12, 2, 13), RED, 6, 1.0)]
    # 케이블 소켓 3개 (벽) — 연결하면 기억 장면
    for (x, z, yaw) in [(6.5, d - 0.25, 180), (17.5, d - 0.25, 180), (w - 0.25, 5, 270)]:
        it += [box((x, 1.3, z), (0.8, 1.0, 0.3) if yaw == 180 else (0.3, 1.0, 0.8), "DarkSteel", name="CableSocket"),
               box((x, 1.3, z - 0.16) if yaw == 180 else (x - 0.16, 1.3, z), (0.3, 0.3, 0.02) if yaw == 180 else (0.02, 0.3, 0.3), "CyanGlow", col=False)]
    it += pipe_path([(6.5, 1.0, d - 0.4), (12, 0.1, 14.3)], 0.08, "CableRed") + pipe_path([(17.5, 1.0, d - 0.4), (12, 0.1, 14.3)], 0.08, "CableRed")
    it += [box((19.5, 1.0, 1.2), (3, 2, 0.6), "PipeGray", name="Locker"), box((5.8, 0.45, 1.2), (1.6, 0.9, 0.8), "Wood", name="Desk"),
           box((5.8, 0.92, 1.2), (0.3, 0.01, 0.4), "OffWhite", col=False)]
    return it
room("lab", "연구실", 3, "3F", (134, 12), (22, 16, 6), lab(),
     "관리동 3F. 봉인 문을 지나면 한서진의 연구실. 케이블 소켓 3개, 뇌 스캔 수조. 동쪽에 U-01 정비 승강기.", ambient=(0.4, 0.44, 0.48))

# --- U-01 정비 승강기 (관리동 B1 ↔ 3F): 연구실 동쪽 → 아래 자원자 기록 보관소 동쪽.
def u01_lift():
    # B2(바닥) · B1(+7) · 3F(+28). B2 는 남쪽 문 → 정비 터널 → 중앙 서버실.
    w, d, H = 4.4, 4.4, 31.6
    it = [box((w / 2, -0.15, d / 2), (w + 0.6, 0.3, d + 0.6), "ConcreteDark", name="PitFloor")]
    walls = shell(w, d, H, doors={"W": [(2.2, 2.2, 3.0, 7), (2.2, 2.2, 3.0, 28)], "S": [(2.2, 2.2, 3.0, 0)]}, ceiling=True, wall="Concrete", lights=False, pil=False)
    it += [e for e in walls if e.get("name") != "Floor"]
    it += [{"t": "lift", "p": [2.4, 0, 2.2], "s": [3.0, 3.0, 3.4], "stops": [0, 7, 28], "speed": 2.5, "dwell": 5.0, "label": "U-01 정비 승강기"}]
    it += [light((2.2, 3.2, 2.2), ORANGE, 6, 0.8), light((2.2, 10.2, 2.2), ORANGE, 6, 0.8), light((2.2, 31.0, 2.2), ORANGE, 6, 0.8)]
    return it
room("u01_lift", "U-01 정비 승강기", 3, "B2", (156.3, 22.3), (4.4, 4.4, 31.6), u01_lift(), "B2 정비 터널 ↔ 자원자 기록 보관소(B1) ↔ 연구실(3F).", hidden=True)

# --- 중앙 서버실 (생산동 B2, ch8): B2 복도 북쪽. 서버 랙 줄, 냉각 장치.
def server():
    w, d, h = 24, 18, 6.5
    it = shell(w, d, h, doors={"S": [(6, 2.4, 3)], "N": [(12, 2.4, 3)], "E": [(10.8, 2.4, 3)]}, wall="Concrete", lc=(.6, .75, 1), li=0.7, ceil_hole=(12.6, 10.5, 1.6, 1.6))
    # 위 주조실 슬래그 슈트로 떨어지는 자리 (랙 사이 통로)
    it += [box((12.6, 0.015, 10.5), (1.8, 0.03, 1.8), "Hazard", col=False, name="ChuteLanding"), light((12.6, 5.5, 10.5), ORANGE, 4, 0.7)]
    it += door_frame("S", 6, w, d) + door_frame("N", 12, w, d) + door_frame("E", 10.8, w, d)
    for row, z in enumerate((4.5, 8.5, 12.5)):
        for k in range(5):
            it.append(kit("server_rack_tall" if (k + row) % 2 == 0 else "server_rack_short", (4 + k * 2.2, 0, z), 0 if row % 2 == 0 else 180, (1, 2.2, 1.2)))
            it.append(kit("server_rack_tall" if (k + row) % 2 else "server_rack_short", (14 + k * 2.2, 0, z), 0 if row % 2 == 0 else 180, (1, 2.2, 1.2)))
    it += [box((12, 0.01, z), (22, 0.02, 1.2), "Grate", col=False) for z in (6.5, 10.5)]
    it += ac_unit(2.0, 16.4, 0, 0) + ac_unit(22.0, 16.4, 0, 0) + ac_unit(22.0, 1.6, 0, 180)
    it += [box((20, 0.6, 2.2), (2.4, 1.2, 0.9), "Mustard", name="CoolingPanel"), box((20, 1.35, 1.9), (2.0, 0.5, 0.05), "Screen", r=(-25, 0, 0), col=False)]
    it += pipe((0.6, 5.8, 1.0), (23.4, 5.8, 1.0), 0.3, "PipeWhite") + pipe((0.6, 5.8, 17.0), (23.4, 5.8, 17.0), 0.3, "PipeWhite")
    it += [light((x, 3, z), CYAN, 6, 0.5) for x in (6, 18) for z in (6.5, 10.5)]
    return it
room("server", "중앙 서버실", 3, "B2", (6, 0), (24, 18, 6.5), server(), "생산동 B2 복도 북쪽. 랙을 식히며 지나간다. 북쪽 문 너머가 오르도 코어.",
     ambient=(0.22, 0.27, 0.38))

# --- 오르도 코어 (서버실 북쪽, ch8 끝): 가운데 거대한 코어 기둥, 둘레 캣워크.
def ordo_core():
    w, d, h = 20, 18, 10
    it = shell(w, d, h, doors={"S": [(10, 2.4, 3)]}, wall="DarkSteel", lights=False)
    it += door_frame("S", 10, w, d)
    cx, cz = 10, 10
    # 몸통 = 모델 (Art/Models/OrdoCore, Tools/OrdoCore/build.py), 눈과 빛 = Scripts/World/OrdoCore.cs. 여기는 부딪히는 자리만.
    it += [cyl((cx, 0.5, cz), 3.2, 1.0, "Invisible", name="CoreBase"), cyl((cx, 5.5, cz), 2.3, 9.0, "Invisible", name="CoreBody"),
           {"t": "model", "m": "ordo_core", "p": [cx, 0, cz], "r": [0, 0, 0], "name": "HL_ordo_core"}]
    # 어두운 방에서 녹슨 철판이 보이게 푸른 빛을 조금 (영상과 같은 색)
    it += [light((cx, 8.8, 2.5), (.62, .74, .95), 14, 1.5), light((3, 7.5, 6), (.5, .62, .85), 11, 1.0), light((17, 7.5, 6), (.5, .62, .85), 11, 1.0)]
    # 둘레 캣워크 (y 4): 벽에서 벽까지, 가운데 코어 자리만 비움. 남쪽 벽 따라 계단 → 문 위 발판.
    it += [box((10, 3.94, 4.25), (20, 0.12, 2.5), "Grate", name="Deck"), box((10, 3.94, 16.25), (20, 0.12, 3.5), "Grate", name="Deck"),
           box((2.25, 3.94, 10), (4.5, 0.12, 9), "Grate", name="Deck"), box((17.75, 3.94, 10), (4.5, 0.12, 9), "Grate", name="Deck"),
           box((8.8, 3.94, 1.95), (1.4, 0.12, 2.1), "Grate", name="Landing")]
    it += rail((4.5, 5.5), (15.5, 5.5), 4.0) + rail((4.5, 14.5), (15.5, 14.5), 4.0) + rail((4.5, 5.5), (4.5, 14.5), 4.0) + rail((15.5, 5.5), (15.5, 14.5), 4.0)
    it += rail((0.2, 3.0), (8.1, 3.0), 4.0) + rail((9.5, 3.0), (19.8, 3.0), 4.0)
    it += stair(3.0, 1.5, 0, 4.0, 90, 1.2)
    for (x, z) in [(3, 15.5), (17, 15.5), (17, 4.5)]:
        it += [box((x, 4.6, z), (1.2, 1.2, 0.8), "DarkSteel", name="CoreConsole"), box((x, 5.3, z), (1.0, 0.4, 0.05), "Screen", col=False)]
    it += pipe_path([(0.5, 8, 10), (8.4, 8, 10)], 0.35, "Rubber") + pipe_path([(19.5, 8, 10), (11.6, 8, 10)], 0.35, "Rubber")
    return it
room("ordo_core", "오르도 코어", 3, "B2", (8, 18.3), (20, 18, 10), ordo_core(), "서버실 북쪽. 붉은 눈의 코어 기둥과 둘레 캣워크 (y 4).",
     ambient=(0.25, 0.1, 0.1))

# --- 방송탑 (옥상, ch9): 격납고 동쪽 문. 층 발판 3개(6/12/18 m) + 계단, 가운데 승강기 → 꼭대기.
def tower():
    w, d, H = 14, 14, 24
    it = shell(w, d, H, doors={"W": [(8, 2.4, 3)]}, ceiling=False, wall="Concrete", lights=False, pil=True, floor="Grate")
    it += door_frame("W", 8, w, d)
    for k, y in enumerate((6, 12, 18)):
        # 둘레 발판 (가운데 승강기 자리 비움). 아래층에서 올라오는 계단 자리는 벽 쪽 띠를 비운다.
        cut_s, cut_n = y in (6, 18), y == 12
        it += [box((w / 2, y - 0.06, 2.75), (w, 0.12, 2.5), "Grate", name="Deck"), box((w / 2, y - 0.06, d - 2.75), (w, 0.12, 2.5), "Grate", name="Deck"),
               box((2.0, y - 0.06, d / 2), (4.0, 0.12, d - 8), "Grate", name="Deck"), box((w - 2.0, y - 0.06, d / 2), (4.0, 0.12, d - 8), "Grate", name="Deck")]
        it += [box(((8.9 + w) / 2, y - 0.06, 0.75), (w - 8.9, 0.12, 1.5), "Grate", name="Deck") if cut_s else box((w / 2, y - 0.06, 0.75), (w, 0.12, 1.5), "Grate", name="Deck"),
               box((5.1 / 2, y - 0.06, d - 0.75), (5.1, 0.12, 1.5), "Grate", name="Deck") if cut_n else box((w / 2, y - 0.06, d - 0.75), (w, 0.12, 1.5), "Grate", name="Deck")]
        it += rail((4.0, 4.0), (10.0, 4.0), y) + rail((4.0, 10.0), (10.0, 10.0), y) + rail((4.0, 4.0), (4.0, 10.0), y) + rail((10.0, 4.0), (10.0, 10.0), y)
        it += [box((w - 1.0, y + 0.6, 2.0 if k % 2 == 0 else d - 2.0), (1.2, 1.2, 1.0), "DarkSteel", name="FloorConsole"),
               box((w - 1.6, y + 1.3, 2.0 if k % 2 == 0 else d - 2.0), (0.05, 0.5, 0.9), "Screen", col=False), light((w / 2, y + 3.5, 2), (.5, .6, .9), 10, 0.7)]
        it += [box((x, y + 1.5, 0.15), (2.4, 1.2, 0.08), "Glass", col=False) for x in (3.5, 10.5)]
    # 계단: 0→6 (남쪽 벽 따라 +x), 6→12 (북쪽), 12→18 (남쪽)
    run = 6 / math.tan(math.radians(38))
    it += stair(1.0, 0.8, 0, 6, 90, 1.2) + stair(13.0, d - 0.8, 6, 12, 270, 1.2) + stair(1.0, 0.8, 12, 18, 90, 1.2)
    it += [{"t": "lift", "p": [w / 2, 0, d / 2], "s": [3.2, 3.1, 3.2], "stops": [0, 24], "speed": 3.0, "dwell": 5.0, "label": "방송탑 승강기 → 꼭대기 관제실"}]
    it += [box((x, H / 2, z), (0.3, H, 0.3), "DarkSteel", col=False) for x in (4.0, 10.0) for z in (4.0, 10.0)]
    it += [light((w / 2, 3, 2), (.5, .6, .9), 10, 0.8)]
    return it
room("tower", "방송탑", 3, "R", (110.3, 2), (14, 14, 24), tower(), "격납고 동쪽. 층 발판 6/12/18 m, 가운데 승강기가 꼭대기 관제실로 올라간다.",
     outdoor=True, ambient=(0.12, 0.14, 0.24))

# --- 방송탑 꼭대기 관제실 (ch10): 승강기 도착, 중계기 3대, 방송 콘솔, 사방 유리창.
def tower_top():
    """방송탑 꼭대기 (ch10, 2026-12-22 넓힘): 40 x 40 m 격자 데크 + 가운데 유리 관제실(위는 철망 지붕 데크) + 모서리 중계기 3대.
    엔딩 컷처럼 철골 트러스 난간, 격자 바닥, 가운데 안테나 철탑. 승강기는 데크 한가운데(20, 20)로 올라온다."""
    w, d, h = 40, 40, 8
    C = 20.0                                                 # 승강기 = 탑 중심
    it = shell(w, d, h, doors={}, ceiling=False, wall="DarkSteel", floor="Grate", lights=False, pil=False, floor_hole=(C, C, 3.4, 3.4))
    it = [e for e in it if not e.get("name", "").startswith("Wall")]
    # ---- 가장자리: 트러스 난간(1.2 m) + 사선 버팀 + 보이지 않는 막이(7 m, 뛰어내리기 방지)
    for side in "NSWE":
        along_x = side in "NS"
        fixed = (d if side == "N" else 0.0) if along_x else (w if side == "E" else 0.0)
        L = w if along_x else d
        def P(t, y):
            return (t, y, fixed) if along_x else (fixed, y, t)
        S = (lambda a, b, c: (a, b, c)) if along_x else (lambda a, b, c: (c, b, a))
        it += [box(P(L / 2, 1.2), S(L, 0.12, 0.12), "DarkSteel", name="TrussRail"),
               box(P(L / 2, 0.15), S(L, 0.3, 0.25), "DarkSteel", name="TrussBase"),
               box(P(L / 2, 3.5), S(L, 7.0, 0.1), "Invisible", name="BoundsBlock")]
        for k in range(9):
            t = 2.5 + k * (L - 5) / 8
            it.append(box(P(t, 0.65), (0.14, 1.1, 0.14), "DarkSteel", col=False, name="TrussPost"))
            if k < 8:
                seg = (L - 5) / 8
                ang = math.degrees(math.atan2(1.0, seg))
                it.append(box(P(t + seg / 2, 0.68), S(math.hypot(seg, 1.0), 0.07, 0.07), "DarkSteel",
                              r=((0, 0, ang) if along_x else (ang, 0, 0)), col=False, name="TrussBrace"))
    # 데크 아래로 보이는 철골 다리 (탑 몸통)
    it += [box((x, -12, z), (0.6, 24, 0.6), "DarkSteel", col=False, name="TowerLeg") for x in (6, 34) for z in (6, 34)]
    it += [box((C, -0.45, z), (w - 2, 0.5, 0.4), "DarkSteel", col=False, name="DeckBeam") for z in (6, 13, 27, 34)]
    it += [box((x, -0.45, C), (0.4, 0.5, d - 2), "DarkSteel", col=False, name="DeckBeam") for x in (6, 13, 27, 34)]
    # ---- 가운데 관제실 (x 13..27, z 14..27): 허리 벽 + 유리, 서·동에 문. 승강기 구멍은 안쪽 남쪽.
    x0, x1, z0, z1, H = 13.0, 27.0, 14.0, 27.0, 4.2
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    for (px, pz, sx, sz) in [((x0 + x1) / 2, z0, x1 - x0, 0.2), ((x0 + x1) / 2, z1, x1 - x0, 0.2)]:
        it += [box((px, 0.6, pz), (sx, 1.2, sz), "DarkSteel", name="CtrlWall"), box((px, 2.7, pz), (sx, 3.0, 0.08), "Glass", name="CtrlGlass")]
    for x in (x0, x1):                                      # 서·동 벽: 가운데 문 2.4 m
        for (za, zb) in ((z0, cz - 1.2), (cz + 1.2, z1)):
            it += [box((x, 0.6, (za + zb) / 2), (0.2, 1.2, zb - za), "DarkSteel", name="CtrlWall"),
                   box((x, 2.7, (za + zb) / 2), (0.08, 3.0, zb - za), "Glass", name="CtrlGlass")]
        it += [box((x, 3.6, cz), (0.25, 1.2, 2.4), "DarkSteel", name="CtrlWall")]
    it += [box((x, H / 2, z), (0.3, H, 0.3), "DarkSteel", col=False, name="CtrlPost") for x in (x0, x1) for z in (z0, z1)]
    # 지붕 = 위층 철망 데크 (둘레 1 m 더 넓게) + 난간, 동·서 바깥 계단
    it += deck(x0 - 1, z0 - 1, x1 + 1, z1 + 1, H + 0.12, rails="NSWE", gap={"W": (z0 + 1.0, z0 + 3.0), "E": (z1 - 3.0, z1 - 1.0)})
    run = (H + 0.12) / math.tan(math.radians(38))
    it += stair(x0 - 2.0, z0 + 2.0 - run, 0, H + 0.12, 0, 1.4)      # 서쪽: 남→북으로 올라 지붕 서남 모서리
    it += stair(x1 + 2.0, z1 - 2.0 + run, 0, H + 0.12, 180, 1.4)    # 동쪽: 북→남으로 올라 지붕 동북 모서리
    it += [box((x0 - 1.5, H + 0.06, z0 + 2.0), (1.2, 0.12, 2.4), "Grate", name="Deck"),
           box((x1 + 1.5, H + 0.06, z1 - 2.0), (1.2, 0.12, 2.4), "Grate", name="Deck")]
    # 안테나 철탑 (지붕 가운데, 꼭대기에 붉은 불)
    for (ox, oz) in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        it.append(box((cx + ox * 0.9, H + 7, cz + oz * 0.9), (0.18, 14, 0.18), "DarkSteel", col=False, name="AntennaLeg"))
    for k in range(7):
        it.append(box((cx, H + 1.5 + k * 2, cz), (2.0, 0.08, 2.0), "DarkSteel", col=False, name="AntennaRing"))
    it += [{"t": "sphere", "p": [cx, H + 14.6, cz], "s": [0.6] * 3, "mat": "RedGlow", "nocol": True}, light((cx, H + 14, cz), (1, .25, .2), 18, 1.2)]
    # 관제실 안: 방송 콘솔(북쪽 창가) + 승강기 구멍 난간 + 조명
    it += [box((cx, 0.55, z1 - 1.0), (6.0, 1.1, 1.2), "DarkSteel", name="BroadcastConsole"),
           box((cx, 1.5, z1 - 0.7), (5.6, 0.9, 0.05), "Screen", r=(-15, 0, 0), col=False),
           box((cx, 1.15, z1 - 1.4), (0.4, 0.06, 0.3), "RedGlow", col=False, name="BroadcastButton"),
           sign("방송 콘솔", (cx, 2.4, z1 - 0.3), 180, 0.045, (0.95, 0.92, 0.85))]
    it += rail((C - 2.0, C - 2.0), (C + 2.0, C - 2.0), 0) + rail((C - 2.0, C + 2.0), (C + 2.0, C + 2.0), 0) + rail((C - 2.0, C - 2.0), (C - 2.0, C + 2.0), 0)
    it += [light((cx, H - 0.4, z0 + 3), (.6, .7, 1), 9, 0.9), light((cx, H - 0.4, z1 - 3), (.6, .7, 1), 9, 0.9),
           box((cx, H - 0.05, z0 + 3), (3, 0.08, 0.3), "LightPanel", col=False), box((cx, H - 0.05, z1 - 3), (3, 0.08, 0.3), "LightPanel", col=False)]
    # ---- 중계기 3대 (서북 · 동북 · 남): 낮은 받침 + 철골 기둥 + 접시. 관제실에서 18~20 m.
    for (x, z, nm) in [(4.0, 33.0, "서"), (36.0, 33.0, "동"), (20.0, 4.0, "남")]:
        it += [box((x, 0.2, z), (4.0, 0.4, 4.0), "Grate", name="RelayPad"),
               box((x, 1.5, z), (1.0, 2.2, 1.0), "PipeGray", name="Relay"), box((x, 2.7, z), (0.4, 0.2, 0.4), "GreenGlow", col=False, name="RelayLamp"),
               box((x, 4.2, z), (0.2, 3.0, 0.2), "DarkSteel", col=False), cyl((x, 5.8, z), 1.0, 0.12, "OffWhite", col=False, name="RelayDish"),
               light((x, 3.0, z), (.4, 1, .5), 6, 0.8), sign("중계기 · " + nm, (x, 3.4, z - 2.1 if z > 20 else z + 2.1), 180 if z > 20 else 0, 0.04, (0.95, 0.92, 0.85))]
        it += rail((x - 2, z - 2), (x + 2, z - 2), 0.4) + rail((x - 2, z + 2), (x + 2, z + 2), 0.4)
    # ---- 데크 엄폐물: 케이블 드럼 · 배전함 · 장비 상자 (오르도 드론/노크에서 숨을 곳)
    for (x, z) in [(8, 10), (32, 10), (8, 22), (32, 22), (12, 33), (28, 33), (20, 9)]:
        it += [cyl((x, 0.7, z), 0.8, 1.4, "Rust", axis="z", name="CableDrum")]
    for (x, z) in [(6, 16), (34, 16), (16, 6), (24, 6), (20, 36)]:
        it += [box((x, 0.8, z), (1.6, 1.6, 0.9), "DarkSteel", name="GearBox")]
    # 데크 조명 (기둥 위)
    for (x, z) in [(3, 3), (37, 3), (3, 37), (37, 37), (20, 38), (3, 20), (37, 20)]:
        it += [box((x, 2.0, z), (0.15, 4.0, 0.15), "DarkSteel", col=False), light((x, 3.8, z), (.55, .6, .9), 14, 0.9)]
    return it
room("tower_top", "방송탑 꼭대기", 3, "T", (97.3, -11), (40, 40, 8), tower_top(),
     "방송탑 승강기로 올라온다. 넓은 격자 데크, 가운데 유리 관제실과 위층 지붕 데크, 모서리 중계기 3대(서북·동북·남).", outdoor=True, ambient=(0.2, 0.22, 0.32))


build_connections()

# ---------------------------------------------------------------- 직원 운반차 (챕터 4부터, 2026-12-22)
# 1F 남쪽 선로 하나로 생산동 · 마당 · 물류동 · 관리동을 잇는다. 운반차는 코드 쪽이 레일 위로 움직인다.
# 정류장 이름 TramStop_*, 레일 TramRail. 물류동 · 관리동 정류장 옆에 점호 자리(RollCallZone_*)와 작업대 4개.
TRAM_Z0, TRAM_Z1 = -13.2, -9.2
TRAM_STOPS = [("Prod", 10.0, "생산동 · 조립홀"), ("Yard", 60.0, "마당 · 하역장"), ("Logi", 100.0, "물류동 · 창고"), ("Admin", 142.0, "관리동 · 로비")]

def tram():
    F = FLOOR
    hall("tram_1f", "직원 운반차 선로", F["1F"], -4.0, 152.0, TRAM_Z0, TRAM_Z1, h=4.0, wall="ConcreteDark", lc=WARM,
         open_={"N": [(8.0, 12.0), (58.0, 62.0), (92.0, 108.0), (136.0, 148.0)]})
    hall("pass_tram_prod", "운반차 승강장 (생산동)", F["1F"], 8.0, 12.0, TRAM_Z1 + 0.3, -4.6, h=3.5, open_={"N": [(8.0, 12.0)], "S": [(8.0, 12.0)]})
    hall("pass_tram_yard", "운반차 승강장 (마당)", F["1F"], 58.0, 62.0, TRAM_Z1 + 0.3, -4.6, h=3.5, open_={"N": [(58.0, 62.0)], "S": [(58.0, 62.0)]})
    hall("pass_tram_logi", "물류동 작업 구역", F["1F"], 92.0, 108.0, TRAM_Z1 + 0.3, -0.3, h=4.0, open_={"N": [(98.5, 101.5)], "S": [(92.0, 108.0)]}, lc=WARM)
    hall("pass_tram_admin", "관리동 작업 구역", F["1F"], 136.0, 148.0, TRAM_Z1 + 0.3, 11.7, h=4.0, open_={"N": [(140.8, 143.2)], "S": [(136.0, 148.0)]}, lc=WARM)
    by = {r["id"]: r for r in ROOMS}
    t = by["tram_1f"]; L = t["size"][0]; D = TRAM_Z1 - TRAM_Z0
    zr = D * 0.42                                            # 레일은 남쪽, 승강장은 북쪽
    for dz in (-0.7, 0.7):
        t["items"].append(box((L / 2, 0.08, zr + dz), (L - 0.4, 0.16, 0.12), "DarkSteel", name="TramRail"))
    for k in range(int(L / 2)):
        t["items"].append(box((1 + k * 2, 0.03, zr), (0.25, 0.06, 2.0), "Rust", col=False))
    for key, x, label in TRAM_STOPS:
        lx = x - t["origin"][0]
        t["items"] += [box((lx, 0.15, D - 0.75), (8.0, 0.3, 1.5), "Concrete", name="TramStop_" + key),
                       box((lx, 0.31, D - 1.45), (8.0, 0.02, 0.12), "Hazard", col=False),
                       sign("운반차 · " + label, (lx, 3.2, D - 0.2), 0, 0.045, (0.95, 0.92, 0.85)),
                       sign("탑승 중 정지 자세 유지", (lx + 3.2, 2.2, D - 0.2), 0, 0.03, (0.95, 0.8, 0.4))]
    # 물류동 · 관리동 점호 자리 + 작업대 4개
    for rid, key in (("pass_tram_logi", "Logi"), ("pass_tram_admin", "Admin")):
        r = by[rid]; w, d = r["size"][0], r["size"][1]
        zx, zz, zw, zd = (4.0, d - 3.0, 6.0, 3.2) if key == "Logi" else (w / 2, d - 5.0, 6.0, 3.2)
        r["items"] += [box((zx, 0.006, zz), (zw, 0.012, zd), "ConcreteDark", col=False, name="RollCallZone_" + key)]
        for (a, b, c) in ((zx, zz - zd / 2, zw), (zx, zz + zd / 2, zw)):
            r["items"].append(box((a, 0.013, b), (c, 0.015, 0.12), "Hazard", col=False))
        for a in (zx - zw / 2, zx + zw / 2):
            r["items"].append(box((a, 0.013, zz), (0.12, 0.015, zd), "Hazard", col=False))
        r["items"].append(sign("점호 자리", (zx, 2.6, zz + zd / 2 + 0.3), 0, 0.045, (0.95, 0.85, 0.4)))
        bx = (w - 7.0) if key == "Logi" else 2.0
        bz = (d - 2.5) if key == "Logi" else 4.0
        for k in range(4):
            if key == "Logi":
                r["items"].append(kit("workbench", (bx + (k % 2) * 3.0, 0, bz - (k // 2) * 3.0), 180, (2, 1.8, 1)))
            else:
                r["items"].append(kit("workbench", (bx + (k // 2) * (w - 4.0), 0, bz + (k % 2) * 3.5), 90 if k < 2 else 270, (2, 1.8, 1)))
        r["items"].append(sign("임시 작업대 · 할당량 인정", ((w - 5.5) if key == "Logi" else w / 2, 2.6, 1.0 if key == "Logi" else 2.0), 0, 0.035, (0.92, 0.92, 0.88)))

tram()

def _room(i): return next(r for r in ROOMS if r["id"] == i)

# ---- 방마다 단서 최소 1개 (복도·계단·지나가는 길은 제외). 빈 방이 있으면 플레이어가 끝없이 뒤진다.
for _id, _p, _label in [
    ("assembly", (4.6, 1.0, 3.4), "내 작업대 서랍: 사람 글씨로 쓴 \"오늘 몇 개 했지?\" 메모"),
    ("paint", (17.5, 1.2, 12.5), "도료통 뒤 벽에 긁어 쓴 이름 (세뇌 전 반항의 흔적)"),
    ("scrap", (2.5, 1.3, 13.5), "불량품 수레 속 사원증 (사람이던 시절)"),
    ("foundry", (19.5, 1.2, 12.0), "주조 리프트 옆 점검표: \"U-01 담당\" 서명이 사람 필체"),
    ("coolant", (2.0, 1.0, 14.0), "배관에 묶인 낡은 녹음기 줄 (한서진이 다녀간 흔적)"),
    ("yard", (26.0, 1.0, 20.0), "컨테이너 틈 낙서: \"우리는 자원하지 않았다\" (반란 시절)"),
    ("cable", (22.0, 1.0, 4.0), "케이블에 감긴 경고 테이프: \"B2 출입 금지 · 오르도 코어\""),
    ("hangar", (10.0, 1.0, 16.0), "격납고 정비 기록: 방송탑 송신 시간표"),
    ("roofpipe", (6.0, 0.6, 14.0), "배관 위 바람에 날린 신문 조각: 공장 '자원 근로' 광고"),
    ("archive", (3.0, 1.1, 5.6), "기록 열람 책상: 반항 이력자 '우선 자원' 처리 지침"),
    ("lab", (5.8, 1.1, 1.2), "한서진의 책상 메모: \"안전장치는 목소리로. 천천히.\""),
    ("server", (20.0, 1.6, 2.0), "냉각 제어판 경고: 코어 과열 시 방송 기능 정지"),
    ("ordo_core", (17.0, 5.0, 4.5), "코어 콘솔 로그: 원본 뇌 패턴 '한서진' 일치율 99.2%"),
    ("tower", (13.0, 6.8, 2.0), "6 m 층 콘솔: 송신 출력 시험 기록"),
    ("tower_top", (20.0, 1.4, 25.6), "방송 콘솔 화면: 공장 전체 스피커 목록"),
]:
    _room(_id)["items"].append(marker("clue", _p, _label))
# 스캔 위장: 물류동 B1 복도 끝 (기록 보관소 앞). 검문소 로비에서 #6을 들은 뒤 통과.
_room("hall_logi_b1")["items"] += [gate("scan", (43.0, 1.75, 2.0), (0.3, 3.5, 4.0), "[스캔 위장] 전신 스캔 문 → 자원자 기록 보관소")]

# ---------------------------------------------------------------- 못 가는 곳 막기
# 은률 님 (2026-12-22): 옥상에서 다른 건물 위로 점프하는 것처럼 원하지 않는 곳으로 가지 못하게.
# 지붕이 없는 방(옥상 · 마당 · 격납고 · 옥상 통로 · 탑 꼭대기)의 둘레에
#   - 보이는 철망: 낮은 난간 위로 바닥에서 3.4 m까지 (막힌 이유가 눈에 보이게)
#   - 보이지 않는 벽: 바닥에서 12 m까지 (슈퍼점프 4.4 m + 소품 5 m 위에서도 못 넘게)
# 다른 방이 붙은 면은 그 방 지붕 높이까지 비우고 그 위만 막는다 (문 · 통로는 그대로 열림).
# 일부러 만든 길(채광창 ↔ 옥상 배관 지대, 맨홀)은 바닥 구멍이라 영향 없다.
FENCE_TOP, BLOCK_TOP, T_WALL = 3.4, 12.0, 0.3
LOW_SIDES = {"hangar": "S"}

def _open_top(r):
    return not any(it.get("name") in ("Ceiling", "HallCeiling") or (it.get("t") == "box" and it.get("name") == "Ceiling") for it in r["items"])

def _wall_top(r, side):
    if r["id"].startswith("hall_") or r["id"].startswith("pass_"): return 1.1
    if side in LOW_SIDES.get(r["id"], ""): return 1.2
    return r["size"][2]

def add_bounds():
    for r in ROOMS:
        if not _open_top(r) or r["floor"] in ("B1", "B2"): continue
        ox, oy, oz = r["origin"]; w, d, h = r["size"]
        for side in "NSWE":
            along_x = side in "NS"
            L = w if along_x else d
            # 이 면에 붙은 방들: (구간 시작, 끝, 그 방 꼭대기 높이 - 이 방 바닥)
            cover = []
            for b in ROOMS:
                if b is r: continue
                bx, by, bz = b["origin"]; bw, bd, bh = b["size"]
                if by + bh <= oy + 0.05 or by >= oy + BLOCK_TOP: continue
                if side == "S": touch = abs((bz + bd) - oz) < 0.75
                elif side == "N": touch = abs(bz - (oz + d)) < 0.75
                elif side == "W": touch = abs((bx + bw) - ox) < 0.75
                else: touch = abs(bx - (ox + w)) < 0.75
                if not touch: continue
                a0, a1 = (bx - ox, bx + bw - ox) if along_x else (bz - oz, bz + bd - oz)
                a0, a1 = max(0.0, a0 - T_WALL), min(L, a1 + T_WALL)
                if a1 - a0 > 0.05: cover.append((a0, a1, by + bh - oy + 0.3))
            cuts = sorted({0.0, L} | {c[0] for c in cover} | {c[1] for c in cover})
            wt = _wall_top(r, side)
            for a, b in zip(cuts, cuts[1:]):
                if b - a < 0.05: continue
                m = (a + b) / 2
                tops = [c[2] for c in cover if c[0] <= m <= c[1]]
                y0 = max(tops) if tops else 0.0
                if y0 >= BLOCK_TOP: continue
                seg = b - a
                def at(y_mid, hgt, off=0.0):
                    if side == "S": return (m, y_mid, -T_WALL / 2 - off), (seg, hgt, T_WALL)
                    if side == "N": return (m, y_mid, d + T_WALL / 2 + off), (seg, hgt, T_WALL)
                    if side == "W": return (-T_WALL / 2 - off, y_mid, m), (T_WALL, hgt, seg)
                    return (w + T_WALL / 2 + off, y_mid, m), (T_WALL, hgt, seg)
                pp, ss = at((y0 + BLOCK_TOP) / 2, BLOCK_TOP - y0)
                r["items"].append(box(pp, ss, "Invisible", name="BoundsBlock"))
                # 보이는 철망: 다른 방이 붙지 않은 곳, 난간이 낮은 곳만
                if not tops and wt < FENCE_TOP - 0.2:
                    fh = FENCE_TOP - wt
                    pp, ss = at(wt + fh / 2, fh)
                    thin = tuple(0.03 if v == T_WALL else v for v in ss)
                    r["items"].append(box(pp, thin, "FenceNet", col=False, name="BoundsFence"))
                    n = max(1, int(seg / 2.5))
                    for k in range(n + 1):
                        t = a + seg * k / n
                        q = (t, FENCE_TOP / 2, pp[2]) if along_x else (pp[0], FENCE_TOP / 2, t)
                        r["items"].append(box(q, (0.08, FENCE_TOP, 0.08), "DarkSteel", col=False, name="FencePost"))
                    top = (m, FENCE_TOP, pp[2]) if along_x else (pp[0], FENCE_TOP, m)
                    r["items"].append(box(top, (seg, 0.06, 0.06) if along_x else (0.06, 0.06, seg), "DarkSteel", col=False, name="FenceRail"))

add_bounds()

# ---------------------------------------------------------------- 챕터 3~10 4인 목표 장치 자리
# 이름(Cn_...)으로 코드 쪽이 찾는다. 위치는 방 모서리 기준 (x, y, z). 4명이 흩어지도록 서로 떨어뜨렸다.
STATIONS = [
    # ch3 감독관 캣워크 · 도장 부스
    ("paint", "C3_LightPanel", (0.15, 1.3, 1.5), "panel", "조명 분전반"),
    ("catwalk", "C3_DeckMonitor", (14.5, 2.5, 15.2), "console", "감독 모니터"),
    ("catwalk", "C3_KeyLocker", (0.4, 3.8, 6.5), "panel", "열쇠 사물함"),
    ("catwalk", "C3_HighLedge", (18.8, 5.0, 2.5), "ledge", "높은 선반"),
    ("paint", "C3_BoothValve", (19.85, 1.3, 12.0), "valve", "안개 차단 밸브"),
    ("paint", "C3_PartBin", (10.0, 0, 13.4), "cabinet", "노즐 보관함"),
    # ch4 마당 · 창고 · 크레인
    ("yard", "C4_SpotterPost", (28.3, 0, 22.3), "post", "감시 발판"),
    ("yard", "C4_SearchlightBox", (0.15, 1.3, 12.0), "panel", "탐조등 배전함"),
    ("crane", "C4_CraneCab", (26.5, 0, 18.6), "console", "크레인 조종석"),
    ("crane", "C4_DronePause", (1.5, 0, 1.4), "console", "드론 레일 점검"),
    ("warehouse", "C4_DockConsole", (27.85, 1.3, 2.0), "panel", "출고 문 제어"),
    # ch5 관제실 (+ 크레인 · 창고)
    ("control", "C5_ScheduleA", (1.2, 0, 20.8), "console", "카메라 시간표 A"),
    ("control", "C5_ScheduleB", (16.8, 0, 1.2), "console", "카메라 시간표 B"),
    ("crane", "C5_CameraFuse", (14.0, 1.3, 19.85), "panel", "카메라 퓨즈"),
    ("warehouse", "C5_SignalRelay", (0.15, 1.3, 16.0), "panel", "구출 신호 중계기"),
    # ch6 로비 · 기록 보관소 · 자원자 기록 보관소 (직원 파일 4개 = 금고 번호 4자리)
    ("lobby", "C6_StaffFile_1", (15.4, 0, 19.4), "cabinet", "직원 파일"),
    ("archive", "C6_StaffFile_2", (23.4, 0, 0.6), "cabinet", "직원 파일"),
    ("archive", "C6_StaffFile_3", (14.5, 4.5, 13.4), "cabinet", "직원 파일"),
    ("archive_b1", "C6_StaffFile_4", (21.4, 0, 0.6), "cabinet", "직원 파일"),
    ("archive_b1", "C6_VolunteerRecord", (20.8, 0, 17.2), "console", "자원자 기록"),
    ("lobby", "C6_GateOverride", (0.6, 0, 19.4), "console", "스캔 게이트 수동"),
    # ch7 연구실
    ("lab", "C7_BreakerA", (21.85, 1.3, 14.0), "panel", "봉인문 전원 A"),
    ("lab", "C7_BreakerB", (0.15, 1.3, 1.5), "panel", "봉인문 전원 B"),
    ("lab", "C7_CorridorMonitor", (11.0, 0, 15.4), "console", "복도 감시 화면"),
    ("lab", "C7_SampleFreezer", (21.4, 0, 1.0), "cabinet", "기억 샘플 냉동고"),
    # ch8 냉각수 · 주조실 · 서버실 · 불량품 처리장
    ("coolant", "C8_ValveA", (19.85, 1.3, 1.5), "valve", "냉각수 밸브 A"),
    ("foundry", "C8_ValveB", (21.85, 1.3, 1.5), "valve", "냉각수 밸브 B"),
    ("server", "C8_RackPanel", (0.15, 1.3, 16.5), "panel", "랙 잠금 해제"),
    ("scrap", "C8_ChuteWinch", (19.85, 1.3, 14.5), "panel", "슈트 덮개"),
    # ch9 격납고 · 방송탑
    ("hangar", "C9_LaunchConsole", (1.2, 0, 19.2), "console", "드론 출격 순서"),
    ("hangar", "C9_BayLock_1", (25.85, 1.3, 5.5), "panel", "격납 잠금 1"),
    ("hangar", "C9_BayLock_2", (0.15, 1.3, 5.5), "panel", "격납 잠금 2"),
    ("tower", "C9_TowerFuse", (13.85, 1.3, 1.0), "panel", "승강기 퓨즈"),
    # ch10 수용소 문 잠금 3곳 + 꼭대기 마이크
    ("cage", "C10_CampLock_1", (21.85, 1.3, 1.5), "panel", "수용소 잠금 1"),
    ("lockers", "C10_CampLock_2", (12.0, 1.3, 3.45), "panel", "수용소 잠금 2"),
    ("conversion", "C10_CampLock_3", (17.85, 1.3, 1.5), "panel", "수용소 잠금 3"),
    ("tower_top", "C10_TowerMic", (24.5, 4.32, 26.4), "console", "방송 마이크 (지붕)"),
]

def _wall(x, z, w, d):
    """가장 가까운 벽 → (안쪽을 보는 글자 yaw, 벽에 수직인 축이 x인가)."""
    m = min((x, 90, True), (w - x, 270, True), (z, 180, False), (d - z, 0, False))
    return m[1], m[2]

def station(name, p, kind, label, w, d):
    x, y, z = p
    yaw, nx = _wall(x, z, w, d)
    def S(a, b, c):                       # 벽 기준 (가로, 높이, 두께) → 월드 크기
        return (c, b, a) if nx else (a, b, c)
    inward = {90: (1, 0), 270: (-1, 0), 180: (0, 1), 0: (0, -1)}[yaw]
    def off(t):
        return (x + inward[0] * t, z + inward[1] * t)
    it = []
    if kind == "panel":
        it += [box((x, y, z), S(0.6, 0.8, 0.14), "DarkSteel", name=name)]
        ox, oz = off(0.08); it += [box((ox, y + 0.1, oz), S(0.4, 0.25, 0.02), "Screen", col=False)]
        top = y + 0.65
    elif kind == "valve":
        it += [box((x, 1.3, z), S(0.16, 2.6, 0.16), "PipeGray", col=False)]
        ox, oz = off(0.18); it += [cyl((ox, y, oz), 0.3, 0.06, "Mustard", axis="x" if nx else "z", name=name)]
        top = y + 0.6
    elif kind == "console":
        it += [box((x, y + 0.5, z), S(0.9, 1.0, 0.5), "DarkSteel", name=name),
               box((x, y + 1.1, z), S(0.8, 0.2, 0.35), "Screen", col=False)]
        top = y + 1.6
    elif kind == "cabinet":
        it += [box((x, y + 0.9, z), S(0.9, 1.8, 0.5), "OffWhite", name=name),
               box((x, y + 1.35, z), S(0.7, 0.04, 0.52), "DarkSteel", col=False), box((x, y + 0.75, z), S(0.7, 0.04, 0.52), "DarkSteel", col=False)]
        top = y + 2.1
    elif kind == "ledge":
        it += [box((x, y, z), S(3.0, 0.15, 2.2), "DarkSteel", name=name), box((x, y + 0.3, z), (0.5, 0.45, 0.5), "Wood", name=name + "_Crate")]
        top = y + 1.0
    elif kind == "post":
        it += [box((x, 1.2, z), (1.6, 2.4, 1.6), "Concrete", name=name)]
        for k in range(4):
            it += [box((x - 1.3 - k * 0.45, 0.3 + k * 0.6, z), (0.45, 0.6 + k * 1.2, 1.0), "Concrete", name=name + "_Step")]
        top = 3.0
    ox, oz = off(0.3 if kind in ("panel", "valve") else 0.0)
    it += [sign(label, (ox, top, oz), yaw, 0.035, (0.92, 0.92, 0.88))]
    return it

def add_stations():
    by = {r["id"]: r for r in ROOMS}
    for rid, name, p, kind, label in STATIONS:
        r = by[rid]; w, d = r["size"][0], r["size"][1]
        r["items"] += station(name, p, kind, label, w, d)
    # ch4 창고 선반 번호표 R-1..R-8 (선반 줄 머리)
    wh = by["warehouse"]
    for row in range(4):
        z = 4 + row * 3.2
        for k, zz in enumerate((z, z + 1.05)):
            wh["items"].append(sign(f"R-{row * 2 + k + 1}", (2.9, 2.6, zz), 90, 0.06, (0.95, 0.95, 0.9)))

add_stations()

# ------------------------------------------------------------------ 들어가 숨는 자리 (2026-12-22, 은률 님)
# 경비가 오면 들어가 숨는 칸. 방에 어울리는 모양 + 문틈 불빛으로 "들어갈 수 있는 칸"을 알아본다.
# 4명이 한곳에 다 숨지 않게 방마다 하나씩 흩어 놓는다. 들어가기 / 들키기 규칙은 코드 스레드 (HideSpot 컴포넌트).
HIDE_SIZE = {"locker": (0.85, 0.6, 2.0), "closet": (1.1, 0.75, 2.15), "stall": (1.2, 1.0, 2.3), "hatch": (1.0, 0.9, 1.05)}
HIDES = [
    # 생산동
    ("assembly", "W", 0.75, "locker"), ("pods", "S", 0.85, "stall"), ("catwalk", "N", 0.25, "closet"), ("storage", "E", 0.5, "locker"),
    ("scrap", "S", 0.6, "hatch"), ("foundry", "W", 0.5, "hatch"), ("hall_prod_1f", "S", 0.4, "closet"), ("hall_prod_3f", "N", 0.3, "locker"),
    # 물류동
    ("warehouse", "N", 0.15, "locker"), ("control", "S", 0.8, "closet"), ("hall_logi_b1", "N", 0.3, "hatch"), ("tunnel_b2", "N", 0.45, "hatch"),
    ("hall_logi_3f", "S", 0.6, "closet"),
    # 관리동 (엄폐물이 적어 더 챙긴다)
    ("lobby", "E", 0.75, "closet"), ("archive", "S", 0.35, "locker"), ("archive_b1", "E", 0.6, "hatch"), ("lab", "W", 0.7, "locker"),
    ("pass_tram_admin", "E", 0.5, "closet"),
    # 방송탑 가는 길
    ("hangar", "S", 0.5, "locker"), ("tower", "W", 0.3, "closet"),
    # 넓은 방에 하나씩 더 (도망 모드 수색이 35 m 안 같은 층 칸을 고른다). 이름 번호가 바뀌지 않게 늘 끝에 붙인다.
    ("assembly", "S", 0.3, "closet"), ("pods", "N", 0.3, "locker"), ("warehouse", "S", 0.7, "closet"), ("storage", "W", 0.3, "hatch"),
    ("server", "W", 0.5, "locker"), ("lab", "E", 0.4, "closet"), ("archive", "N", 0.7, "closet"), ("hangar", "N", 0.6, "hatch"),
    ("coolant", "S", 0.4, "hatch"), ("paint", "S", 0.5, "closet"), ("control", "N", 0.4, "locker"), ("lobby", "W", 0.3, "locker"),
]
SKIP_OVERLAP = ("Wall_", "HallWall", "HallFloor", "Stripe", "Pilaster", "Floor", "Ceiling", "LampStrip", "BoundsBlock", "BoundsFence", "FenceNet")

def _solid_items(r):
    for it in r["items"]:
        if it["t"] not in ("box", "cyl", "kit", "lift", "sphere", "hide"): continue
        n = it.get("name") or ""
        if n.startswith(SKIP_OVERLAP): continue
        if it["t"] == "box" and it.get("nocol") and min(it["s"]) < 0.08: continue   # 얇은 판 (글자, 줄)
        yield it

def add_hides():
    placed = []
    for rid, side, frac, kind in HIDES:
        r = _room(rid); w, d, h = r["size"]
        bw, bd, bh = HIDE_SIZE[kind]
        L = w if side in "NS" else d
        # 바닥에 닿은 벽 조각 (문이 없는 곳)
        segs = []
        def side_of(it):
            n = it.get("name") or ""
            if n.startswith("Wall_"): return n[5:]
            if n != "HallWall": return None
            (px, _, pz), (sx, _, sz) = it["p"], it["s"]
            if sx >= sz: return "S" if pz < d / 2 else "N"
            return "W" if px < w / 2 else "E"
        for it in r["items"]:
            if side_of(it) == side and abs(it["p"][1] - it["s"][1] / 2) < 0.05:
                c = it["p"][0] if side in "NS" else it["p"][2]; ln = it["s"][0] if side in "NS" else it["s"][2]
                segs.append((c - ln / 2, c + ln / 2))
        best = None
        for k in range(0, 80):
            q = frac * L + (k // 2 + 1) * 0.5 * (1 if k % 2 else -1) * (1 if k else 0)
            if not any(a + bw / 2 + 0.5 <= q <= b - bw / 2 - 0.5 for a, b in segs): continue
            inset = bd / 2 + 0.3   # 기둥 장식 앞
            if side == "S": x, z, yaw = q, inset, 0
            elif side == "N": x, z, yaw = q, d - inset, 180
            elif side == "W": x, z, yaw = inset, q, 90
            else: x, z, yaw = w - inset, q, 270
            fx, fz = (bw, bd) if side in "NS" else (bd, bw)
            hit = False
            for it in _solid_items(r):
                p, sz = it["p"], it.get("s", [1, 1, 1])
                if it["t"] == "lift": sz = [sz[0], 3, sz[2]]
                if p[1] - sz[1] / 2 > bh + 0.2 or p[1] + sz[1] / 2 < 0.05: continue
                if abs(p[0] - x) < (sz[0] + fx) / 2 + 0.35 and abs(p[2] - z) < (sz[2] + fz) / 2 + 0.35: hit = True; break
            if not hit: best = (x, z, yaw); break
        if best is None: print("hide: no room for", rid, side, kind); continue
        x, z, yaw = best
        e = {"t": "hide", "kind": kind, "p": [round(x, 2), 0, round(z, 2)], "r": [0, yaw, 0], "s": [bw, bh, bd], "name": "HideSpot_%s_%d" % (rid, len(placed) + 1)}
        r["items"].append(e); placed.append((rid, kind, e["p"]))
    print("hide spots:", len(placed))
    return placed

HIDE_PLACED = add_hides()

# ------------------------------------------------------------------ 숨은 기지 ↔ B2 정비 터널 개구멍 (2026-12-22)
# 처음엔 기지 가운데 기계 승강기였는데 은률 님: "기지에 승강기를 놓으면 너무 비밀기지가 아닌 것 같다".
# 그래서 동쪽 벽 옆, 세운 배관과 천막 뒤 좁은 바닥 구멍 + 손으로 만든 줄 도르래 판(hoist)으로 바꿨다.
# 바로 아래가 B2 정비 터널(월드 x 70.8, z 10.9) → 챕터 8 서버실 · u01 승강기(연구실) · 물류동 계단(탑)으로 이어진다.
def hideout_raid():
    """챕터 8 끝, 기지가 들킨 뒤 모습 (group "raid", 처음엔 꺼짐. 코드가 켜고 평소 등은 끈다)."""
    g = lambda e: dict(e, group="raid")
    RED = (1.0, 0.12, 0.08)
    o = [light((3, 3.6, 3), RED, 10, 2.2), light((14, 3.6, 11), RED, 10, 2.2), light((9, 3.2, 12.5), RED, 7, 1.6)]
    o += [box((9, 3.9, 12.2), (0.5, 0.2, 0.3), "RedGlow", col=False, name="AlarmLamp"), box((1.2, 2.9, 6), (0.4, 0.2, 0.25), "RedGlow", col=False, name="AlarmLamp")]
    # 쓰러진 가구 · 흩어진 것: 넘어진 의자 상자, 기운 탁자, 떨어진 천막, 흩어진 종이, 굴러간 드럼통
    o += [box((6.9, 0.25, 3.3), (0.5, 0.5, 0.5), "Wood", r=(0, 20, 90), col=False, name="Fallen"),
          box((3.2, 0.3, 4.4), (0.5, 0.5, 0.5), "Wood", r=(35, 0, 80), col=False, name="Fallen"),
          box((3.0, 0.45, 10.0), (4.4, 0.04, 2.0), "TarpGreen", r=(12, 0, 4), col=False, name="FallenTarp"),
          cyl((5.5, 0.33, 2.4), 0.33, 1.0, "Rust", axis="z", col=False, name="RolledBarrel")]
    o += [box((2 + 1.1 * k, 0.012, 7.5 + 0.9 * math.sin(k * 1.7)), (0.3, 0.01, 0.22), "OffWhite", r=(0, k * 37, 0), col=False, name="Paper") for k in range(9)]
    # 서쪽 문 쪽에 부서진 문짝 (경비가 들이닥친 입구)
    o += [box((1.3, 0.1, 5.6), (0.2, 0.15, 1.7), "DarkSteel", r=(0, 15, 80), col=False, name="BrokenDoor")]
    return [g(e) for e in o]

def hideout_tunnel_lift():
    hid, tun = _room("hideout"), _room("tunnel_b2")
    hx, hz = 16.8, 8.9                                   # 기지 안 자리 (동쪽 벽 옆). 경비가 들어오는 서쪽 문 · 북쪽 맨홀과 반대편
    tx, tz = hid["origin"][0] + hx - tun["origin"][0], hid["origin"][2] + hz - tun["origin"][2]
    def cut(room, name, hole):
        for i, it in enumerate(room["items"]):
            if it.get("name") == name and it["t"] == "box" and it["s"][0] > 5:
                (cx, cy, cz), (sx, sy, sz) = it["p"], it["s"]
                room["items"][i:i + 1] = slab(cx, cy, cz, sx, sy, sz, it["mat"], hole, name)
                return True
        raise SystemExit("no %s in %s" % (name, room["id"]))
    cut(hid, "Floor", (hx, hz, 1.6, 1.6))
    cut(tun, "Ceiling", (tx, tz, 1.6, 1.6))
    gap_top, gap_bot = -0.3, -7 + 3.2 + 0.3               # 기지 바닥 밑 ~ 터널 천장 위 (흙 속 통로 벽)
    gh = gap_top - gap_bot; gy = (gap_top + gap_bot) / 2
    it = [{"t": "lift", "kind": "hoist", "p": [hx, -7, hz], "s": [1.5, 2.2, 1.5], "stops": [0, 7], "speed": 1.0, "dwell": 6.0, "label": "줄 도르래 판 ↔ B2 정비 터널"}]
    it += [box((hx, gy, hz + sg * 0.95), (2.2, gh, 0.3), "Concrete", name="HoleShaft") for sg in (-1, 1)]
    it += [box((hx + sg * 0.95, gy, hz), (0.3, gh, 1.6), "Concrete", name="HoleShaft") for sg in (-1, 1)]
    # 가림막: 동쪽에 세운 배관 세 줄 + 늘어진 천막 (남쪽으로만 비집고 들어간다)
    it += [cyl((hx - 1.05, 2.2, hz - 0.3 + 0.45 * k), 0.09, 4.4, ("PipeGray", "Rust", "PipeGray")[k], col=True, name="RiserPipe") for k in range(3)]
    it += [box((hx - 1.2, 1.3, hz + 0.3), (0.04, 2.6, 1.4), "TarpBeige", r=(0, 4, 0), col=False, name="Tarp"),
           box((hx, 2.5, hz + 0.9), (1.6, 0.06, 0.06), "Rust", col=False)]
    # 구멍 테두리: 낡은 나무 판 몇 장을 옆에 치워 둔 모습 + 위에 매단 도르래
    it += [box((hx - 0.5 + 0.25 * k, 0.03, hz - 1.15), (0.2, 0.04, 0.9), "Wood", r=(0, 8 * k - 6, 0), col=False, name="Plank") for k in range(3)]
    it += [cyl((hx, 4.2, hz), 0.16, 0.12, "Rust", axis="z", col=False, name="Pulley"), box((hx, 4.38, hz), (0.08, 0.25, 0.08), "DarkSteel", col=False)]
    it += hideout_raid()
    hid["items"] += it
    # 터널 쪽: 천장 구멍 둘레의 녹슨 테두리 (점검구처럼 보인다)
    tun["items"] += [box((tx, 3.15, tz + sg * 0.86), (1.9, 0.12, 0.12), "Rust", col=False) for sg in (-1, 1)] + \
                    [box((tx + sg * 0.86, 3.15, tz), (0.12, 0.12, 1.9), "Rust", col=False) for sg in (-1, 1)]
hideout_tunnel_lift()

# ------------------------------------------------------------------ 밤에만 열리는 방 세 곳 (2026-12-25, 은률 님)
# 큰 방의 벽을 뚫고 바깥 빈자리에 작은 방을 붙인다. 문(NightDoor)은 챕터 씬을 만들 때 놓는다.
NIGHT_DOOR = (1.8, 2.4)   # 문 구멍 폭, 높이

def cut_wall(r, side, c, ow, oh, hidden=False):
    """방 r의 side 벽(과 같은 자리의 투명 벽, 바닥 띠)을 가운데 c, 폭 ow, 높이 oh 만큼 뚫는다.
    hidden = 낮에는 벽으로 보이는 문: 뚫은 벽(NightCut) 말고 안 뚫린 벽 모양(NightWhole, 보이기만)도 남긴다.
    유니티 쪽 HiddenDoor가 그 겉면을 문 모양대로 오려 문짝에 붙인다. 바닥 띠도 거기서 오린다."""
    w, d, h = r["size"]
    ax = 0 if side in "NS" else 2                     # 벽을 따라가는 축
    face = {"N": d, "S": 0, "E": w, "W": 0}[side]     # 벽 안쪽 면
    a, b, out, cut = c - ow / 2, c + ow / 2, [], 0
    for it in r["items"]:
        n = it.get("name") or ""
        on = n in ("Wall_" + side, "HallWall", "BoundsBlock", "Stripe", "Pilaster") and abs(it["p"][2 - ax] - face) < 0.3 and it["s"][2 - ax] < 0.5
        lo, hi = (it["p"][ax] - it["s"][ax] / 2, it["p"][ax] + it["s"][ax] / 2) if on else (0, 0)
        y0, y1 = (it["p"][1] - it["s"][1] / 2, it["p"][1] + it["s"][1] / 2) if on else (0, 0)
        if not on or hi <= a or lo >= b or y0 >= oh: out.append(it); continue
        if hidden and n == "Stripe": out.append(it); continue
        if n == "Pilaster": continue
        if hidden and n.startswith("Wall_"):
            out.append(dict(json.loads(json.dumps(it)), name="NightWhole", nocol=True))
            it = dict(it, name="NightCut")
        cut += n.startswith(("Wall_", "HallWall"))
        for (u0, u1, v0, v1) in ((lo, a, y0, y1), (b, hi, y0, y1), (max(lo, a), min(hi, b), oh, y1)):
            if u1 - u0 < 0.05 or v1 - v0 < 0.05: continue
            e = json.loads(json.dumps(it))
            e["p"][ax], e["s"][ax] = (u0 + u1) / 2, u1 - u0
            e["p"][1], e["s"][1] = (v0 + v1) / 2, v1 - v0
            out.append(e)
    assert cut == 1, (r["id"], side, cut)
    r["items"][:] = out

def annex(rid, side, c, w, d, h, wall, floor, lamp, things, door=NIGHT_DOOR):
    """rid 방의 N, S 또는 E 벽 바깥에 w x d x h 방을 붙인다. things(at) 는 (문 기준 옆, 깊이) 좌표로 물건을 놓는다."""
    r = _room(rid); W, D, _ = r["size"]; T = 0.3
    hidden = door is NIGHT_DOOR   # 낮에는 문이 있는 줄 모르게: 문틀도 표지판도 없다
    cut_wall(r, side, c, *door, hidden=hidden)
    def at(u, y, v):          # u = 문 가운데에서 옆으로, v = 큰 방 벽 바깥 면에서 안쪽으로
        if side == "S": return (c + u, y, -T - v)
        return (c + u, y, D + T + v) if side == "N" else (W + T + v, y, c + u)
    def dim(su, sy, sv): return (su, sy, sv) if side in "NS" else (sv, sy, su)
    def b(u, y, v, su, sy, sv, mat, col=True, name=""): return box(at(u, y, v), dim(su, sy, sv), mat, col=col, name=name)
    it = [b(0, -0.15, d / 2 + T / 2, w + 2 * T, 0.3, d + T, floor, name="Floor"),
          b(0, h + 0.15, d / 2 + T / 2, w + 2 * T, 0.3, d + T, "ConcreteDark", name="Ceiling"),
          b(-w / 2 - T / 2, h / 2, d / 2, T, h, d, wall, name="NightWall"), b(w / 2 + T / 2, h / 2, d / 2, T, h, d, wall, name="NightWall"),
          b(0, h / 2, d + T / 2, w + 2 * T, h, T, wall, name="NightWall")]
    # 문틀
    for sg in () if hidden else (-1, 1): it.append(b(sg * (door[0] / 2 + 0.07), door[1] / 2, -T - 0.03, 0.14, door[1], 0.08, "DarkSteel", col=False, name="NightFrame"))
    if not hidden: it.append(b(0, door[1] + 0.07, -T - 0.03, door[0] + 0.28, 0.14, 0.08, "DarkSteel", col=False, name="NightFrame"))
    it.append(light(at(0, h - 0.4, d * 0.55), lamp, 6, 1.3))
    it.append(b(0, h - 0.04, d * 0.55, 0.9, 0.06, 0.2, "LightPanel", col=False, name="LampStrip"))
    r["items"] += it + things(b, at)

def hide_at(rid, kind, p, yaw):
    bw, bd, bh = HIDE_SIZE[kind]
    return {"t": "hide", "kind": kind, "p": [p[0], 0, p[2]], "r": [0, yaw, 0], "s": [bw, bh, bd], "name": "HideSpot_%s_night" % rid}

def model(m, at, side):
    """방 하나의 물건 모델 (Art/Models/NightRooms, Tools/NightRooms/export.py). 원점 = 문 가운데, 큰 방 벽 바깥 면.
    보이기만 하고 부딪히지 않으므로, 몸이 닿는 물건 자리에는 Invisible 상자를 같이 놓는다."""
    return {"t": "model", "m": m, "p": list(at(0, 0, 0)), "r": [0, {"N": 0, "E": 90, "S": 180}[side], 0], "name": "HL_" + m}

def night_rooms():
    # 챕터 2: 보관실 옆 폐기 물품 칸. 끌려온 사람들의 물건. 관리가 안 되는 비밀 통로라 어질러져 있다
    def belongings(b, at):
        inv = lambda u, y, v, su, sy, sv: b(u, y, v, su, sy, sv, "Invisible", name="NightBlock")
        return [hide_at("storage", "locker", at(1.5, 0, 3.05), 180), model("night_belongings", at, "N"),
                b(-1.48, 1.15, 1.72, 0.55, 2.3, 2.7, "DarkSteel", name="NightShelf"),
                inv(1.42, 0.28, 0.9, 0.62, 0.56, 1.3), inv(1.52, 1.0, 1.0, 0.46, 2.0, 1.0), inv(0.62, 0.15, 1.72, 0.5, 0.3, 0.4),
                light(at(-1.15, 1.5, 1.93), (1, .7, .4), 1.6, 0.8)]   # 도시락통 위 작은 등
    annex("storage", "N", 18.1, 4.0, 3.4, 2.8, "OffWhite", "Concrete", WARM, belongings)

    # 챕터 4: 창고 옆 냉장 칸. 지하 2층으로 가는 영양액 통. 동쪽 벽이라 모델의 왼쪽 = +u
    def cold(b, at):
        inv = lambda u, y, v, su, sy, sv: b(u, y, v, su, sy, sv, "Invisible", name="NightBlock")
        return [hide_at("warehouse", "locker", at(1.55, 0, 3.25), 270), model("night_cold", at, "E"),
                inv(-1.57, 0.73, 1.95, 0.5, 1.46, 3.2), inv(1.57, 0.73, 1.1, 0.5, 1.46, 1.64), inv(0.42, 0.8, 3.65, 0.96, 1.6, 0.3), inv(0.42, 0.33, 3.32, 0.46, 0.66, 0.46),
                inv(-0.62, 0.36, 3.48, 1.04, 0.72, 0.46), inv(-0.55, 0.45, 2.2, 0.6, 0.9, 0.6), inv(-0.35, 2.06, 3.52, 2.1, 0.56, 0.46)]
    annex("warehouse", "E", 6.0, 4.2, 4.0, 2.8, "OffWhite", "ConcreteDark", (.6, .85, 1), cold)

    # 챕터 6: 로비 옆 면회실. 한 번도 안 쓰인 의자 두 개
    def visiting(b, at):
        inv = lambda u, y, v, su, sy, sv: b(u, y, v, su, sy, sv, "Invisible", name="NightBlock")
        return [hide_at("lobby", "closet", at(1.65, 0, 3.15), 180), model("night_visiting", at, "N"),
                inv(0, 0.39, 1.9, 0.8, 0.78, 1.1), inv(-0.85, 0.46, 1.9, 0.5, 0.92, 0.46), inv(0.85, 0.46, 1.9, 0.5, 0.92, 0.46), inv(-1.64, 0.45, 1.75, 0.55, 0.9, 1.3),
                inv(-1.64, 0.4, 2.98, 0.4, 0.8, 0.4), inv(-1.7, 0.69, 0.6, 0.38, 1.38, 0.36), inv(1.74, 0.62, 0.62, 0.36, 1.24, 0.46)]
    annex("lobby", "N", 8.0, 4.4, 3.6, 2.8, "OffWhite", "Concrete", WARM, visiting)

night_rooms()

def repair_rooms():
    """정비실: 챕터 7 반전 전까지 잡힌 유닛이 재점검을 기다리는 곳. 창살 칸, 제어판, 녹음은 유니티 쪽(MaintenanceCell)에서 놓는다.
    문이 없고 늘 열려 있다. 창살 칸 자리(문 기준 옆 1.0~3.8), 나오는 자리(옆 -0.2), 녹음 자리(옆 -1.25, 깊이 3.4)는 비워 둔다."""
    def things(yaw, side):
        def f(b, at):
            inv = lambda u, y, v, su, sy, sv: b(u, y, v, su, sy, sv, "Invisible", name="NightBlock")
            return [sign("정비실", at(0, 2.85, -0.36), yaw, 0.05, (0.92, 0.93, 0.9)), model("night_repair" if side == "N" else "night_repair_m", at, side),
                    b(-3.46, 1.15, 1.5, 0.55, 2.3, 1.8, "DarkSteel", name="NightShelf"),
                    inv(-2.6, 0.45, 3.22, 2.2, 0.9, 0.8), inv(-2.2, 0.9, 0.44, 1.7, 1.8, 0.36), inv(-1.95, 0.48, 1.5, 0.56, 0.96, 0.76), inv(-2.45, 0.28, 2.42, 0.4, 0.56, 0.4)]
        return f
    annex("hall_prod_1f", "S", 22.0, 8.0, 3.9, 3.4, "OffWhite", "Concrete", WARM, things(180, "S"), door=(2.0, 2.6))
    annex("hall_logi_1f", "N", 14.0, 8.0, 3.9, 3.4, "OffWhite", "Concrete", WARM, things(0, "N"), door=(2.0, 2.6))

repair_rooms()

# ---------------------------------------------------------------- 검사 + 출력
def check():
    # 같은 층에서 방이 겹치지 않는지 (crane은 warehouse 위라 제외)
    bad = []
    for i, a in enumerate(ROOMS):
        for b in ROOMS[i + 1:]:
            ax0, ay0, az0 = a["origin"]; bx0, by0, bz0 = b["origin"]
            ax1, ay1, az1 = ax0 + a["size"][0], ay0 + a["size"][2], az0 + a["size"][1]
            bx1, by1, bz1 = bx0 + b["size"][0], by0 + b["size"][2], bz0 + b["size"][1]
            if ax0 < bx1 and bx0 < ax1 and az0 < bz1 and bz0 < az1 and ay0 < by1 and by0 < ay1:
                bad.append((a["id"], b["id"]))
    return bad

if __name__ == "__main__":
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.normpath(os.path.join(here, "..", "..", "Assets", "RobotPretend", "Data", "Rooms", "rooms.json"))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    # 숫자 정리
    def rnd(o):
        if isinstance(o, float): return round(o, 3)
        if isinstance(o, list): return [rnd(x) for x in o]
        if isinstance(o, dict): return {k: rnd(v) for k, v in o.items() if v is not None}
        return o
    data = {"version": 1, "rooms": rnd(ROOMS)}
    json.dump(data, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
    n = sum(len(r["items"]) for r in ROOMS)
    print(f"{len(ROOMS)} rooms, {n} items -> {out}")
    print("overlaps:", check())
