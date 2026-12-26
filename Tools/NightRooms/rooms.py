# 밤 방 네 곳의 물건 배치. 좌표 = 방문 가운데가 원점, x 오른쪽, y 안쪽, z 위 (문에서 들어갈 때 기준).
# 숨는 칸 · 선반 · 단서 · 등 · 창살 칸은 게임 쪽(rooms_gen.py, World.cs)에서 놓으므로 여기서는 만들지 않는다.
# 벽판이 벽에서 .26 m 나와 있어 벽에 붙는 물건은 그만큼 안쪽에 둔다.
from props import *
SKIN = .26
SHELF_Z = [z * 2.3 / 2.67 for z in (.48, 1.21, 1.94)]    # Prop_Shelves_*Tall 를 높이 2.3 m로 맞췄을 때 칸 높이

# ------------------------------------------------------------ 글자 (각진 막대 숫자)
SEG = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '7': 'abc', '8': 'abcdefg', '9': 'abcdfg', 'U': 'bcdef', '-': 'g', 'B': 'cdefg'}
def digits(text, h, m='DarkSteel'):
    """앞(-y)을 보는 막대 글자. 원점 = 글자 가운데."""
    w = h * .55; t = h * .16; o = []; step = w * 1.45; x0 = -(len(text) - 1) * step / 2
    P = {'a': (0, h / 2, 1), 'g': (0, 0, 1), 'd': (0, -h / 2, 1), 'f': (-w / 2, h / 4, 0), 'b': (w / 2, h / 4, 0), 'e': (-w / 2, -h / 4, 0), 'c': (w / 2, -h / 4, 0)}
    for i, ch in enumerate(text):
        for s in SEG[ch]: x, z, hor = P[s]; o.append(bx((x0 + i * step + x, 0, z), (w + t, .004, t) if hor else (t, .004, h / 2 + t), m, 0))
    return o
def moved(obs, p):
    for o in obs: o.data.transform(Matrix.Translation(p))
    return obs

# ------------------------------------------------------------ 1. 폐기 물품 칸 (4.0 x 3.4 x 2.8)
def belongings():
    D, H = 3.4, 2.8; SX = -1.48; L1, L2, L3 = SHELF_Z; at(strip(), (0, 1.87, H - .1))
    def on(o, y, z, yaw=0, dx=0): return at(o, (SX + dx, y, z + .004), 90 + yaw)
    on(suitcase('PipeGray', .5, .36, .2), .72, L1, 4); at(suitcase('Wood', .46, .32, .18), (SX + .03, 1.27, L1 + .01), 84, 0, 9); on(books(['TarpGreen', 'TarpBeige', 'ContainerRed']), 1.57, L1); on(duffel('PipeYellow'), 2.12, L1, 5); on(cloth('PipeGray', .42, .36, .12, 5), 2.74, L1)
    on(backpack('PipeYellow', 'Rust'), .66, L2, -8); on(briefcase(), 1.14, L2, 6); on(folded(['TarpBlue', 'TarpBeige', 'Rust']), 1.5, L2, 6); on(mug(), 1.72, L2, 40, .13); on(lunchbox(), 1.95, L2, 14, .09); on(bin_('PipeGray'), 2.36, L2); at(cap(), (SX + .02, 2.36, L2 + .18), 60); on(backpack('Grate', 'Rust'), 2.76, L2, 7)
    on(radio(), .66, L3, 12); on(duffel('Rust'), 1.2, L3, -4); on(books(['ContainerRed', 'ContainerBlue', 'TarpBeige', 'TarpGreen', 'Wood']), 1.66, L3); on(carton(.4, .34, .28), 2.12, L3, 10); on(suitcase('TarpBeige', .5, .34, .2, 'Rust'), 2.68, L3, 3); at(lamp(), (SX + .14, 1.93, L3 - .02))
    T = 7.0; X = -.24; at(rail(1.9), (X, 2.9, 1.82), 0, 0, T); rz = lambda x: 1.82 - (x - X) * math.tan(R(T))
    for c, L, x, y, r in (('ContainerBlue', .8, -.78, -14, 0), ('PipeGray', 1.0, -.1, 10, 3), ('TarpBeige', 1.04, .28, 54, -3), ('Grate', .8, .54, 62, 4)): at(coat(c, L), (x - .06, 2.88, rz(x) - .02), y, 0, r)
    at(cloth('Rust', .85, .55, .17, 3), (-.42, 2.5, 0), 20); at(cloth('PipeGray', .55, .45, .13, 6), (.12, 2.84, 0), -15)
    for a, x, y, z, yaw, roll in ((('Wood', 'Rubber', 1), -.98, 2.72, 0, 18, 0), (('Wood', 'Rubber', 1), -.88, 2.36, .05, 75, 90), (('Rust',), .34, 2.55, 0, -14, 0), (('Rust',), .49, 2.6, 0, 8, 0), (('TarpBlue', 'OffWhite', 0, 'OffWhite'), -.02, 2.2, .054, 130, -90), (('TarpBlue', 'OffWhite', 0, 'OffWhite'), .28, 2.12, 0, -48, 0), (('DarkSteel',), .74, 2.75, .054, 30, 90)): at(shoe(*a), (x, y, z), yaw, 0, roll)
    # 오른쪽 벽: 투입구와 그 아래 쏟아진 더미 (숨는 칸 앞 y 1.7~2.7은 비워 둔다)
    W = 2 - SKIN; at(chute(), (W, 1.0, 0), -90); at(reader(), (W - .06, 1.72, 1.42), -90)
    at(suitcase('DarkSteel', .56, .38, .2, 'PipeGray'), (1.5, 1.36, .1), -72, -86); at(duffel('ContainerYellow'), (1.42, .66, 0), -65); at(briefcase('Rust'), (1.24, 1.26, .1), -35, -74); at(backpack('TarpGreen', 'Rust'), (1.42, 1.02, .2), -80, -26, 8)
    at(carton(), (1.5, .28, 0), 14); at(umbrella('ContainerRed'), (1.12, .3, .02), 20, -14, 10); at(umbrella('ContainerBlue'), (1.2, .42, .02), 100, 9, 10)
    at(open_case(), (.62, 1.72, 0), -26); at(umbrella('DarkSteel'), (.1, 1.0, .043), 62, 90); at(shoe('TarpBlue', 'OffWhite', 0, 'OffWhite'), (.95, .95, .054), -120, 0, 90); at(bin_(), (-.92, .55, 0), 72); at(cloth('TarpBeige', .32, .28, .22, 7), (-.92, .55, .05), 30); at(thermos(), (-.5, 1.2, .043), 25, 90); at(drain(), (-.05, 1.5, 0), 0)
    for i, (x, y, a) in enumerate(((-.55, .7, 20), (-.4, 1.75, 70), (.3, 1.3, 130), (-.62, 1.98, 200), (.6, .7, 260), (-.1, .5, 300))): at(paper(.13 if i % 3 else .09), (x, y, .004 + .001 * i), a)
    bar([(.95, .9, H), (.95, .9, 2.5), (.9, .96, 2.3), (.98, 1.0, 2.12)], .022, 'Rubber'); bar([(1.05, 1.0, H), (1.05, 1.0, 2.48), (1.1, .95, 2.36)], .014, 'ContainerRed')

# ------------------------------------------------------------ 2. 냉장 칸 (4.2 x 4.0 x 2.8)
def can(no, lit=True):
    """영양액 통: 모서리를 깎은 네모 통 + 어두운 뚜껑 + 우윳빛 창 + 유닛 번호판. 높이 .66, 앞은 -y."""
    o = [bx((0, 0, .29), (.44, .44, .5), 'PipeWhite', .07), bx((0, 0, .035), (.4, .4, .07), 'DarkSteel', .02), bx((0, 0, .565), (.34, .34, .07), 'DarkSteel', .025), bx((0, 0, .61), (.22, .22, .03), 'PipeGray', .008), bar([(-.09, 0, .6), (-.09, 0, .655), (.09, 0, .655), (.09, 0, .6)], .025, 'DarkSteel')]
    o += [bx((-.12, -.222, .3), (.075, .014, .32), 'DarkSteel', .004), bx((-.12, -.23, .3), (.045, .008, .28), 'FrostGlow', .002), bx((.055, -.224, .36), (.2, .012, .1), 'OffWhite', .004), bx((.055, -.224, .22), (.2, .012, .05), 'PipeGray', .004), bx((.12, -.232, .22), (.03, .008, .02), 'CyanGlow' if lit else 'Rubber', 0)]
    return join(o + moved(digits('U-' + no, .048), (.055, -.232, .36)), 'NutrientCan')
def can_rack(n, step, top):
    """통 줄의 받침틀. 원점 = 줄 가운데 바닥, 길이는 x."""
    L = n * step + .02; o = []
    for z in ((.03, .755) if top else (.03,)): o += [bx((0, y, z), (L, .04, .05), 'DarkSteel', .008) for y in (-.2, .2)] + [bx((-L / 2 + L * k / n, 0, z), (.035, .44, .035), 'PipeGray', .006) for k in range(n + 1)]
    if top: o += [bx((x, y, .4), (.035, .035, .74), 'DarkSteel', .006) for x in (-L / 2, L / 2) for y in (-.2, .2)] + [bx((0, -.235, 1.0), (L, .02, .03), 'PipeGray', .005)]
    return join(o, 'CanRack')
def cooler():
    """벽에 거는 큰 냉각기. 원점 = 뒷면 아래 가운데."""
    o = [bx((0, -.22, .28), (2.1, .44, .56), 'PipeWhite', .05), bx((0, -.45, .28), (1.94, .03, .44), 'DarkSteel', .01)]
    for s in (-.5, .5):
        o += [bx((s, -.465, .28), (.84, .02, .38), 'Rubber', .004)] + [bx((s, -.485, .13 + k * .06), (.84, .05, .018), 'PipeGray', .003, (R(32), 0, 0)) for k in range(6)]
        o += [bx((s + d, -.21, -.012), (.26, .26, .03), 'DarkSteel', .006) for d in (-.2, .2)]
    o += [bx((0, -.475, .5), (.1, .02, .03), 'CyanGlow', 0)] + [bx((x, -.4, -.05 - h / 2), (.025, .025, h), 'IcePale', .008, (0, 0, .4), (.3, .3)) for x, h in ((-.86, .12), (-.8, .2), (-.72, .09), (.35, .1), (.42, .17), (.78, .13), (.9, .22))]
    return join(o, 'Cooler')
def frost(w, d, seed=0):
    """바닥 · 벽에 낀 성에 조각."""
    import random; r = random.Random(seed); n = 7; pts = [(w / 2 * r.uniform(.6, 1) * math.cos(6.283 * k / n), d / 2 * r.uniform(.6, 1) * math.sin(6.283 * k / n)) for k in range(n)]
    return mesh([(x, y, .003) for x, y in pts] + [(x * .7, y * .7, .014) for x, y in pts], [tuple(range(n)), tuple(range(n, 2 * n))] + [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)], 'IcePale')
def can_lift():
    """통을 지하 2층으로 내려 보내는 작은 승강기. 원점 = 벽 면 바닥."""
    o = [bx((0, -.06, .82), (.96, .14, 1.64), 'DarkSteel', .03), bx((0, -.135, .78), (.7, .02, 1.02), 'Rubber', 0)] + [bx((s * .42, -.16, .8), (.12, .12, 1.3), 'OffWhite', .022) for s in (-1, 1)] + [bx((0, -.16, 1.42), (.96, .13, .16), 'OffWhite', .022), bx((0, -.18, .17), (.96, .2, .1), 'PipeGray', .015)]
    o += [bx((0, -.155, 1.14 + .05 * k), (.72, .03, .042), 'PipeGray', .006) for k in range(4)] + [bx((s * .05, -.232, 1.42), (.11, .01, .025), 'CyanGlow', 0, (0, R(40 * s), 0)) for s in (-1, 1)]
    return join(o + moved(digits('B2', .07), (.25, -.23, 1.42)) + [bx((.42, -.23, 1.0), (.07, .02, .13), 'DarkSteel', .005), bx((.42, -.243, 1.025), (.035, .012, .035), 'CyanGlow', 0)], 'CanLift')
def dolly():
    o = [bx((0, 0, .15), (.56, .56, .04), 'PipeGray', .01), bar([(-.22, .26, .16), (-.22, .32, .98), (.22, .32, .98), (.22, .26, .16)], .035, 'DarkSteel')] + [bx((x, y, .065), (.05, .1, .1), 'Rubber', .02) for x in (-.21, .21) for y in (-.21, .21)]
    return join(o + [bx((x, y, .125), (.03, .06, .04), 'DarkSteel', .004) for x in (-.21, .21) for y in (-.21, .21)], 'CanDolly')
def thermo():
    return join([bx((0, -.03, 0), (.34, .06, .46), 'OffWhite', .02), bx((0, -.064, .06), (.26, .012, .24), 'DarkSteel', .004)] + [bx((-.09 + .045 * k, -.072, .06 - .05 + .045 * [1, 2, 1, 0, 1][k] / 2), (.028, .006, .06 + .045 * [1, 2, 1, 0, 1][k]), 'CyanGlow', 0) for k in range(5)] + [bx((-.07 + .07 * k, -.066, -.14), (.045, .02, .045), 'PipeGray', .006) for k in range(3)], 'ColdPanel')
def cold():
    D, H = 4.0, 2.8; W = 2.1 - SKIN; B = D - SKIN; at(strip(), (0, 2.2, H - .1)); no = iter(('12', '31', '04', '18', '26', '09', '33', '15', '22', '02', '28', '11', '19', '05', '24', '30', '07', '16', '08', '21', '13', '27'))
    X = W - .27; at(can_rack(6, .52, True), (X, 1.95, 0), -90)
    for j in range(6):
        for z in (.055, .78): at(can(next(no), (j * 3 + (z > .5)) % 5 != 0), (X, .65 + .52 * j, z), -90)
    at(can_rack(3, .52, True), (-X, 1.1, 0), 90)
    for j in range(3):
        for z in (.055, .78): at(can('07' if (j, z) == (2, .78) else next(no).replace('07', '03')), (-X, .58 + .52 * j, z), 90)
    at(can_lift(), (-.42, B, 0)); at(can('14'), (-.42, B - .42, .0), 0) ; at(can_rack(2, .5, False), (.62, B - .26, 0))
    for k, x in enumerate((.37, .87)): at(can(('23', '10')[k]), (x, B - .26, .055))
    at(cooler(), (.35, B, 1.78)); at(dolly(), (.55, 2.2, 0), 24); at(can('06', False), (.55, 2.2, .17), 24); at(thermo(), (-W, 2.35, 1.5), 90); at(drain(), (0, 1.35, 0))
    for i, (x, y, w, d) in enumerate(((.5, 3.0, 1.3, .5), (-.35, 2.75, .6, .34), (.95, 2.72, .5, .3), (.05, 2.35, .3, .2), (1.1, 1.2, .3, .5))): at(frost(w, d, i + 3), (x, y, 0), i * 40)
    for z, y in ((2.42, 0), (2.56, .12)): bar([(-1.2, .1 + y, z), (-1.2, 3.2 + y, z), (-.7, 3.4 + y, z)], .07, 'PipeGray')
    [bx((-1.2, y, 2.62), (.06, .3, .36), 'DarkSteel', .008) for y in (.6, 1.9, 3.0)]

# ------------------------------------------------------------ 3. 면회실 (4.4 x 3.6 x 2.8)
def table():
    o = [bx((0, 0, .735), (.8, 1.1, .05), 'Wood', .012), bx((0, 0, .68), (.66, .96, .06), 'DarkSteel', .01)] + [bx((x, y, .33), (.055, .055, .66), 'DarkSteel', .01) for x in (-.32, .32) for y in (-.46, .46)]
    return join(o + [bx((0, y, .12), (.6, .035, .035), 'DarkSteel', .006) for y in (-.46, .46)], 'VisitTable')
def chair(tagged=False):
    """앞이 -y. 비닐도 안 뜯은 새 의자."""
    o = [bx((0, 0, .45), (.44, .44, .06), 'TarpBlue', .015), bx((0, .215, .74), (.42, .05, .36), 'TarpBlue', .015, (R(-8), 0, 0))] + [bar([(x, -.19, 0), (x, -.18, .42)], .035, 'DarkSteel') for x in (-.19, .19)] + [bar([(x, .22, 0), (x, .19, .42), (x, .25, .9)], .035, 'DarkSteel') for x in (-.19, .19)]
    o += [bx((0, 0, .41), (.38, .38, .03), 'DarkSteel', .005)] + [bx((x, y, .012), (.055, .055, .024), 'TarpBeige', .004) for x in (-.19, .19) for y in (-.19, .22)]
    return join(o + (moved(tag(0, 0, 0), (.12, -.235, .42)) if tagged else []), 'VisitChair')
def clock():
    """벽시계. 11시 59분에 멈춰 있다."""
    o = [prism([(.2, 0), (.2, .05)], 'DarkSteel', 8, (0, 0, 0), (R(90), 0, 0)), prism([(.172, .05), (.172, .056)], 'OffWhite', 8, (0, 0, 0), (R(90), 0, 0))]
    o += [bx((.142 * math.sin(math.pi * k / 6), -.059, .142 * math.cos(math.pi * k / 6)), (.012, .004, .03 if k % 3 else .045), 'DarkSteel', 0, (0, math.pi * k / 6, 0)) for k in range(12)]
    return join(o + [bx((-.022, -.064, .04), (.018, .005, .1), 'DarkSteel', 0, (0, R(-28), 0)), bx((-.006, -.068, .062), (.012, .005, .14), 'DarkSteel', 0, (0, R(-6), 0)), bx((0, -.07, 0), (.03, .01, .03), 'ContainerRed', .004)], 'VisitClock')
def notice():
    o = [bx((0, -.02, 0), (.92, .04, .66), 'DarkSteel', .01), bx((0, -.043, 0), (.84, .01, .58), 'TarpBeige', 0), bx((-.2, -.05, .05), (.3, .006, .4), 'OffWhite', 0), bx((.2, -.05, .1), (.28, .006, .3), 'OffWhite', 0)]
    o += [bx((x, -.056, z), (.03, .012, .03), 'ContainerRed', .004) for x, z in ((-.2, .225), (.2, .225))] + [bx((-.2, -.054, .17 - .05 * k), (.22, .003, .012), 'PipeGray', 0) for k in range(6)]
    return join(o, 'VisitNotice')
def bench(L=1.3):
    o = [bx((0, y, .44), (L, .13, .04), 'Wood', .008) for y in (-.15, 0, .15)] + [bx((0, .24, z), (L, .035, .12), 'Wood', .008) for z in (.66, .82)]
    return join(o + [bar([(x, .24, .9), (x, .2, .42), (x, -.2, .42), (x, -.2, 0)], .04, 'DarkSteel') for x in (-L / 2 + .15, L / 2 - .15)] + [bar([(x, .2, .42), (x, .24, 0)], .04, 'DarkSteel') for x in (-L / 2 + .15, L / 2 - .15)], 'VisitBench')
def plant():
    import random; r = random.Random(4); o = [bx((0, 0, .2), (.34, .34, .4), 'OffWhite', .03, top=(1.12, 1.12)), bx((0, 0, .395), (.3, .3, .03), 'Rust', .004)]
    for k in range(9):
        a = 2.4 * k; l = .34 + .1 * (k % 3); e = R(38 + 13 * (k % 4)); d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))); s = Vector((-math.sin(a), math.cos(a), 0)) * .07; b = Vector((0, 0, .42)); m = b + d * l * .6; t = b + d * l * 1.3 - Vector((0, 0, .08)); u = d.cross(s).normalized() * .012
        o.append(mesh([b, m + s, t, m - s, m + u * 2.5, m - u * 2.5], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)], 'TarpGreen'))
    return join(o, 'VisitPlant')
def water():
    o = [bx((0, 0, .5), (.34, .34, 1.0), 'OffWhite', .025), bx((0, -.172, .72), (.26, .02, .26), 'DarkSteel', .006), bx((0, -.2, .605), (.24, .08, .025), 'PipeGray', .005), prism([(.1, 1.0), (.14, 1.05), (.14, 1.34), (.1, 1.38)], 'IcePale', 8)]
    o += [bx((x, -.2, .79), (.035, .05, .04), c, .005) for x, c in ((-.06, 'ContainerBlue'), (.06, 'ContainerRed'))] + [bx((.2, -.02, .84), (.08, .08, .3), 'TarpBeige', .01)]
    return join(o, 'WaterStand')
def tissue(): return join([bx((0, 0, .045), (.22, .12, .09), 'TarpBlue', .01), bx((0, 0, .092), (.1, .03, .004), 'OffWhite', 0), bx((0, 0, .115), (.06, .02, .05), 'OffWhite', .004, (0, .2, .3), (1.5, .3))], 'Tissue')
def flower():
    o = [prism([(.035, 0), (.045, .06), (.025, .13), (.032, .15)], 'OffWhite', 6), bar([(0, 0, .12), (.01, .01, .24), (.03, 0, .31)], .008, 'TarpGreen')]
    return join(o + [bx((.03 + .028 * math.cos(a), .028 * math.sin(a), .325), (.04, .028, .012), 'ContainerRed', .003, (0, -.5, a)) for a in [6.283 * k / 5 for k in range(5)]] + [bx((.03, 0, .33), (.02, .02, .02), 'TagYellow', .003)], 'PaperFlower')
def cup(): return prism([(.036, 0), (.03, .08)], 'OffWhite', 8)
def visiting():
    D, H = 3.6, 2.8; W = 2.2 - SKIN; B = D - SKIN; at(strip(), (0, 1.98, H - .1)); at(bx((0, 0, .006), (2.5, 1.7, .012), 'TarpGreen', .004), (0, 1.9, 0)); at(bx((0, 0, .008), (2.3, 1.5, .012), 'TarpBeige', .004), (0, 1.9, 0))
    at(table(), (0, 1.9, .014)); at(chair(True), (-.82, 1.9, .014), 90); at(chair(), (.82, 1.9, .014), -90); T = .776
    at(flower(), (0, 2.2, T)); at(tissue(), (.02, 1.56, T), 80); at(cup(), (-.2, 1.84, T)); at(cup(), (.2, 1.96, T))
    at(clock(), (-.62, B, 1.72)); at(notice(), (.35, B, 1.5)); at(bench(), (-W + .3, 1.75, 0), 90); at(folded(['OffWhite', 'OffWhite', 'PipeGray']), (-W + .3, 2.15, .46), 96); at(plant(), (-W + .3, 2.98, 0)); at(water(), (-W + .24, .6, 0), 90)
    # 문 옆 접수대: 한 장도 안 뽑힌 번호표
    o = [bx((0, 0, .5), (.42, .3, 1.0), 'PipeGray', .02), bx((0, -.02, 1.04), (.46, .34, .08), 'DarkSteel', .015), bx((0, -.05, 1.16), (.24, .18, .16), 'OffWhite', .02), bx((0, -.145, 1.12), (.12, .02, .02), 'Rubber', 0), bx((0, -.16, 1.085), (.09, .004, .08), 'OffWhite', 0)]
    at(join(o + moved(digits('001', .035), (0, -.164, 1.08)), 'TicketStand'), (W - .2, .62, 0), -90)

# ------------------------------------------------------------ 4. 정비실 (8.0 x 3.9 x 3.4). 오른쪽 x 1.0~3.8은 창살 칸 자리
def workbench():
    o = [bx((0, 0, .87), (2.2, .78, .07), 'Wood', .012), bx((0, -.4, .87), (2.22, .03, .09), 'DarkSteel', .006), bx((0, .05, .16), (2.0, .6, .035), 'Grate', .006)] + [bx((x, y, .42), (.08, .08, .84), 'DarkSteel', .012) for x in (-1.02, 1.02) for y in (-.32, .32)]
    o += [bx((.62, -.02, .6), (.66, .68, .46), 'PipeGray', .015)] + [z for k in range(3) for z in (bx((.62, -.37, .75 - .15 * k), (.6, .03, .13), 'OffWhite', .008), bx((.62, -.395, .765 - .15 * k), (.2, .025, .025), 'DarkSteel', .004))]
    return join(o, 'RepairBench')
def arm():
    """작업대 위 예비 팔 (U-07과 같은 모양). 길이는 x."""
    o = [bx((-.34, 0, .09), (.2, .19, .17), 'TagYellow', .035), bx((-.1, 0, .08), (.3, .13, .13), 'OffWhite', .025), bx((.08, 0, .075), (.09, .1, .1), 'DarkSteel', .015), bx((.27, 0, .08), (.31, .14, .14), 'OffWhite', .028), bx((.46, 0, .075), (.08, .09, .08), 'DarkSteel', .012), bx((.54, 0, .07), (.1, .12, .06), 'DarkSteel', .014)]
    return join(o + [bar([(.58, y, .07), (.66, y * 1.1, .085), (.71, y * 1.1, .06)], .024, 'DarkSteel') for y in (-.045, 0, .045)] + [bar([(.52, .06, .07), (.57, .11, .07), (.62, .11, .06)], .024, 'DarkSteel')], 'SpareArm')
def head(c='OffWhite'):
    """예비 머리: U-07 머리 껍데기, 눈은 꺼져 있다."""
    o = [bx((0, 0, .16), (.34, .3, .25), c, .035), bx((0, -.145, .165), (.27, .03, .11), 'DarkSteel', .012), bx((0, -.163, .165), (.23, .008, .075), 'Rubber', .003), bx((0, 0, .02), (.18, .18, .05), 'DarkSteel', .01)]
    return join(o + [bx((s * .18, 0, .16), (.035, .11, .11), 'DarkSteel', .012) for s in (-1, 1)], 'SpareHead')
def toolboard():
    o = [bx((0, -.02, 0), (2.2, .04, .86), 'PipeGray', .012), bx((0, -.045, -.36), (2.1, .05, .05), 'DarkSteel', .008)] + [bx((x, -.042, 0), (.02, .008, .8), 'DarkSteel', 0) for x in (-.55, 0, .55)]
    for k in range(4): x = -.96 + .11 * k; h = .3 + .05 * k; o += [bx((x, -.06, .28 - h / 2), (.03, .014, h), 'DarkSteel', .004), bx((x, -.06, .3), (.07, .016, .06), 'DarkSteel', .008), bx((x, -.06, .26 - h), (.055, .016, .05), 'DarkSteel', .008)]
    for k, c in enumerate(('ContainerRed', 'TagYellow', 'TarpBlue')): x = -.4 + .14 * k; o += [bx((x, -.07, .2), (.045, .045, .15), c, .012), bx((x, -.07, .02), (.014, .014, .22), 'DarkSteel', .002)]
    for x, w in ((.18, .16), (.4, .13)): o += [bx((x, -.07, .05), (.035, .03, .46), 'Wood', .006), bx((x, -.075, .3), (w, .06, .07), 'DarkSteel', .012)]
    o += [bx((.8, -.06, .1), (.34, .03, .03), 'DarkSteel', .004), bx((.95, -.06, .16), (.05, .04, .16), 'ContainerRed', .01), bx((.8, -.06, .02), (.32, .008, .05), 'PipeGray', 0), bar([(.72, -.07, -.1), (.68, -.07, -.28), (.78, -.07, -.33), (.88, -.07, -.28), (.84, -.07, -.1), (.72, -.07, -.1)], .025, 'Rubber')]
    return join(o, 'ToolBoard')
def magnifier():
    return join([bx((0, 0, .02), (.16, .16, .04), 'DarkSteel', .008), bar([(0, 0, .04), (-.08, 0, .42), (.2, -.12, .62)], .025, 'PipeGray'), bx((.25, -.14, .6), (.22, .1, .05), 'DarkSteel', .012, (0, .25, 0)), bx((.243, -.14, .572), (.18, .07, .012), 'LightPanel', 0, (0, .25, 0))], 'BenchLamp')
def toolbox():
    return join([bx((0, 0, .1), (.42, .22, .2), 'ContainerRed', .018), bx((0, 0, .2), (.43, .23, .03), 'DarkSteel', .006), bar([(-.12, 0, .21), (-.12, 0, .29), (.12, 0, .29), (.12, 0, .21)], .026, 'DarkSteel')] + [bx((x, -.115, .17), (.04, .015, .06), 'PipeGray', .004) for x in (-.13, .13)], 'ToolBox')
def vise(): return join([bx((0, 0, .03), (.18, .2, .06), 'DarkSteel', .012), bx((0, .05, .12), (.2, .07, .14), 'ContainerBlue', .015), bx((0, -.08, .12), (.2, .06, .14), 'ContainerBlue', .015), bx((0, -.16, .1), (.03, .14, .03), 'PipeGray', .005), bx((0, -.23, .1), (.18, .02, .02), 'PipeGray', .004)], 'Vise')
def stool(): return join([bx((0, 0, .52), (.36, .36, .07), 'Rust', .02), bx((0, 0, .2), (.3, .3, .025), 'DarkSteel', .005)] + [bar([(sx * .19, sy * .19, 0), (sx * .13, sy * .13, .49)], .032, 'DarkSteel') for sx in (-1, 1) for sy in (-1, 1)], 'Stool')
def limb_rack():
    """앞벽의 걸이: 예비 팔 · 다리가 가지런히 걸려 있다. 앞은 -y, 원점 = 뒷면 바닥."""
    o = [bx((0, -.06, 1.72), (1.7, .06, .09), 'DarkSteel', .012), bx((0, -.06, .12), (1.7, .06, .07), 'DarkSteel', .01)] + [bx((x, -.06, .9), (.07, .07, 1.72), 'DarkSteel', .012) for x in (-.82, .82)]
    for k in range(5):
        x = -.62 + .31 * k; leg = k in (1, 3); o += [bx((x, -.13, 1.68), (.03, .12, .03), 'PipeGray', .004), bx((x, -.2, 1.56), (.17, .17, .18), 'TagYellow' if not leg else 'OffWhite', .032), bx((x, -.2, 1.32), (.13, .13, .28), 'OffWhite', .025), bx((x, -.2, 1.14), (.1, .1, .08), 'DarkSteel', .014), bx((x, -.2, .95), (.14, .14, .28), 'OffWhite', .028)]
        o += [bx((x, -.24, .74), (.15, .25, .1), 'DarkSteel', .02), bx((x, -.2, 1.13), (.12, .13, .05), 'TagYellow', .01)] if leg else [bx((x, -.2, .77), (.09, .09, .07), 'DarkSteel', .012), bx((x, -.2, .67), (.1, .06, .1), 'DarkSteel', .014)] + [bx((x - .035 + .035 * j, -.2, .59), (.022, .03, .08), 'DarkSteel', .004) for j in range(3)]
        o += moved(tag(0, 0, 0), (x + .05, -.29, 1.3))
    return join(o, 'LimbRack')
def cart():
    o = [bx((0, 0, z), (.66, .44, .03), 'PipeGray', .006) for z in (.2, .5, .8)] + [bx((x, y, .5), (.03, .03, .66), 'DarkSteel', .005) for x in (-.31, .31) for y in (-.2, .2)] + [bx((x, y, .06), (.04, .1, .1), 'Rubber', .02) for x in (-.28, .28) for y in (-.18, .18)]
    o += [bar([(.33, -.18, .8), (.42, -.18, .9), (.42, .18, .9), (.33, .18, .8)], .025, 'DarkSteel'), bx((-.12, 0, .86), (.3, .24, .09), 'TarpBlue', .012), bx((.16, .05, .85), (.12, .12, .07), 'TagYellow', .01), bx((0, 0, .59), (.44, .3, .15), 'OffWhite', .015), bx((-.1, 0, .28), (.3, .3, .13), 'Rust', .012), bx((.18, 0, .26), (.14, .2, .09), 'DarkSteel', .01)]
    return join(o, 'PartCart')
def batteries():
    return join([z for k in range(3) for z in (bx((-.27 + .27 * k, 0, .17), (.22, .26, .34), ('DarkSteel', 'PipeGray', 'DarkSteel')[k], .018), bx((-.27 + .27 * k, 0, .355), (.16, .1, .03), 'Rubber', .006), bx((-.27 + .27 * k, -.133, .24), (.12, .01, .03), 'CyanGlow' if k != 1 else 'Rubber', 0))], 'Batteries')
def repair():
    D, H = 3.9, 3.4; W = 4.0 - SKIN; B = D - SKIN; SX = -W + .28; L1, L2, L3 = SHELF_Z; at(strip(), (0, 2.145, H - .1))
    BY = B - .42; at(workbench(), (-2.6, BY, 0)); at(toolboard(), (-2.6, B, 1.75)); T = .908; at(arm(), (-2.72, BY - .1, T), 8); at(magnifier(), (-3.42, BY + .16, T)); at(toolbox(), (-1.78, BY + .16, T), -8); at(vise(), (-1.72, BY - .22, T)); at(mug('TarpBlue'), (-3.1, BY + .2, T), 60); at(paper(.2), (-2.25, BY + .05, T), 14); at(stool(), (-2.45, 2.42, 0), 20)
    for k, z in enumerate(SHELF_Z):
        for j in range(3):
            y = .92 + .58 * j; m = (k + j) % 4
            if m < 2: at(head(), (SX, y, z), 90 + (6, -4, 3)[j])
            elif m == 2: at(bin_(('PipeGray', 'ContainerYellow', 'TarpBlue')[k]), (SX, y, z), 90)
            else: at(batteries(), (SX, y, z), 90) if k < 2 else at(carton(.4, .34, .28), (SX, y, z), 84)
    at(limb_rack(), (-2.2, .27, 0), 180); at(cart(), (-.72, 2.75, 0), 68)
    at(batteries(), (-1.0, .42, 0), 180) if False else None
    at(bx((0, 0, .006), (2.1, .9, .012), 'Rubber', .004), (-2.6, 2.35, 0)); at(drain(), (-1.3, 1.5, 0))
    # 벽의 전선관과 공구용 공기 호스
    bar([(-1.3, B - .03, H - .7), (-1.3, B - .03, 1.5)], .05, 'PipeGray'); bx((-1.3, B - .06, 1.4), (.2, .1, .26), 'DarkSteel', .015); bx((-1.3, B - .115, 1.45), (.05, .012, .03), 'CyanGlow', 0)
    bar([(-1.35, B - .06, 1.28), (-1.32, B - .1, 1.02), (-1.5, B - .16, .95), (-1.56, B - .3, .93)], .022, 'ContainerRed')
    # 창살 칸 바깥 바닥의 대기선
    for k in range(7): at(bx((0, 0, .003), (.12, .3, .006), 'TagYellow', 0), (.86, .5 + .5 * k, 0))
ROOMS = {'night_belongings': (belongings, 4.0, 3.4, 2.8), 'night_cold': (cold, 4.2, 4.0, 2.8), 'night_visiting': (visiting, 4.4, 3.6, 2.8), 'night_repair': (repair, 8.0, 3.9, 3.4)}
