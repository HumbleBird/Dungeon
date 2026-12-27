"""탐험 야영지 모델 만들기: python camp_models.py  →  Assets/Resources/DungeonDice/Camp/*.obj + camp_atlas.png + camp_glow.png
단위 1 = 한 칸, y가 위, 앞면은 +z. 모든 모델이 그림 한 장(아틀라스)을 같이 쓴다. numpy와 Pillow만 필요."""
import math, os, random
import numpy as np
from PIL import Image, ImageDraw

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/Resources/DungeonDice/Camp')
C = 64
CELLS = ['canvas', 'inner', 'banner', 'plank', 'bark', 'ring', 'stone', 'iron',
         'rope', 'sack', 'map', 'blanket', 'ember', 'glass', 'leather', 'green',
         'patch', 'roll', 'cream', 'soot']
W, H = 8 * C, 4 * C

# ── 그림 ────────────────────────────────────────────
rng = np.random.default_rng(7)
def noise(base, amp, block=2):
    n = rng.normal(0, amp, (C // block, C // block, 1)).repeat(block, 0).repeat(block, 1)
    return np.clip(np.array(base, float)[None, None] + n, 0, 255)
def cloth(base, amp=7):
    a = noise(base, amp)
    y = np.arange(C)[:, None, None]; x = np.arange(C)[None, :, None]
    a = a * (1 - 0.16 * (y / C) ** 2)                       # 아래로 갈수록 때가 탐
    a = a * (1 + 0.05 * np.sin(x / 5.0))                    # 옅은 주름
    a[(np.arange(C) % 21) == 0] *= 0.8                      # 천을 이은 솔기
    a[-6:] *= 0.72
    return np.clip(a, 0, 255)
def paint(name):
    r = random.Random(name)
    if name == 'canvas': return cloth((196, 164, 112))
    if name == 'inner': return cloth((92, 66, 44), 5)
    if name == 'green': return cloth((104, 112, 74))
    if name == 'patch': return cloth((150, 92, 58))
    if name == 'cream': return cloth((214, 200, 168), 5)
    if name == 'sack': return cloth((168, 138, 94), 10)
    if name == 'leather': return noise((112, 68, 40), 8)
    if name == 'soot': return noise((34, 28, 26), 6, 4)
    if name == 'iron':
        a = noise((82, 84, 92), 7); a[::16] *= 1.25; return np.clip(a, 0, 255)
    if name == 'stone': return noise((122, 116, 112), 13, 4)
    if name == 'rope':
        a = noise((178, 146, 92), 6); y, x = np.mgrid[:C, :C]; a[((x + y) // 4 % 2) == 0] *= 0.72; return a
    if name == 'plank':
        a = noise((138, 94, 56), 5)
        for i in range(0, C, 16):
            a[i:i + 16] *= r.uniform(0.85, 1.12); a[i:i + 2] *= 0.5
            for _ in range(3):
                y = i + r.randint(4, 14); x = r.randint(0, 40); a[y:y + 1, x:x + r.randint(10, 24)] *= 0.75
        return np.clip(a, 0, 255)
    if name == 'bark':
        a = noise((98, 66, 42), 9)
        for _ in range(26):
            x = r.randint(0, C - 3); y = r.randint(0, C - 1); a[y:y + r.randint(6, 26), x:x + 2] *= r.choice([0.65, 1.25])
        return np.clip(a, 0, 255)
    if name == 'ring':
        y, x = np.mgrid[:C, :C]; d = np.hypot(x - 31.5, y - 31.5)
        a = noise((190, 146, 92), 5); a[(d // 5 % 2) == 0] *= 0.8; a[d > 28] *= 0.55; return a
    if name == 'ember':
        a = noise((60, 22, 12), 8, 4); m = rng.random((C // 4, C // 4)).repeat(4, 0).repeat(4, 1)
        a[m > 0.45] = (214, 74, 20); a[m > 0.75] = (255, 176, 62); return a
    if name == 'glass':
        a = noise((255, 190, 88), 8, 4); a[:, :4] = (60, 48, 36); a[:, -4:] = (60, 48, 36); a[:, 30:34] = (90, 66, 40); return a
    if name == 'roll':
        a = noise((132, 52, 44), 5); a[8:14] = (206, 176, 120); a[48:54] = (206, 176, 120); return a
    if name == 'blanket':
        a = noise((52, 88, 92), 5)
        for y0 in (10, 44): a[y0:y0 + 4] = (206, 176, 120); a[y0 + 6:y0 + 8] = (150, 60, 48)
        return a
    if name == 'map':
        im = Image.fromarray(noise((222, 200, 150), 5).astype('uint8')); d = ImageDraw.Draw(im); ink = (92, 62, 40)
        d.rectangle((1, 1, 62, 62), outline=(150, 112, 70), width=2)
        for b in ((8, 8, 22, 20), (34, 10, 54, 24), (10, 36, 26, 54), (40, 38, 56, 54)): d.rectangle(b, outline=ink, width=2)
        for l in ((22, 14, 34, 14), (16, 20, 16, 36), (26, 46, 40, 46), (46, 24, 46, 30)): d.line(l, fill=ink, width=2)
        d.line((44, 42, 52, 50), fill=(178, 40, 30), width=3); d.line((52, 42, 44, 50), fill=(178, 40, 30), width=3)
        return np.array(im, float)
    if name == 'banner':
        im = Image.fromarray(cloth((142, 40, 36), 5).astype('uint8')); d = ImageDraw.Draw(im); g = (226, 180, 92)
        d.rectangle((3, 0, 60, 63), outline=g, width=2)
        d.polygon((20, 40, 32, 14, 44, 40), outline=g, fill=(188, 62, 40)); d.polygon((27, 38, 32, 24, 37, 38), fill=(250, 208, 110))   # 불꽃
        d.line((18, 50, 46, 42), fill=g, width=3); d.line((18, 42, 46, 50), fill=g, width=3)                                            # 장작
        return np.array(im, float)
def atlas():
    a = np.zeros((H, W, 3)); g = np.zeros((H, W, 3))
    for i, n in enumerate(CELLS):
        y, x = i // 8 * C, i % 8 * C
        a[y:y + C, x:x + C] = paint(n)
        if n == 'ember': c = a[y:y + C, x:x + C]; g[y:y + C, x:x + C] = np.where(c[..., :1] > 180, c, 0)
        if n == 'glass': g[y:y + C, x + 4:x + C - 4] = a[y:y + C, x + 4:x + C - 4]
    Image.fromarray(a.clip(0, 255).astype('uint8')).save(os.path.join(OUT, 'camp_atlas.png'))
    Image.fromarray(g.clip(0, 255).astype('uint8')).save(os.path.join(OUT, 'camp_glow.png'))

# ── 도형 ────────────────────────────────────────────
def V(*a): return np.array(a, float)
def rot(ax=0, ay=0, az=0):
    ax, ay, az = (math.radians(v) for v in (ax, ay, az)); c, s = math.cos, math.sin
    X = np.array([[1, 0, 0], [0, c(ax), -s(ax)], [0, s(ax), c(ax)]])
    Y = np.array([[c(ay), 0, s(ay)], [0, 1, 0], [-s(ay), 0, c(ay)]])
    Z = np.array([[c(az), -s(az), 0], [s(az), c(az), 0], [0, 0, 1]])
    return Y @ X @ Z
class Model:
    def __init__(s, name): s.name, s.faces, s.r = name, [], random.Random(name)
    def face(s, pts, cell, uv=None):
        """앞에서 볼 때 반시계 방향 점들."""
        n = len(pts)
        if uv is None: uv = [(0, 0), (1, 0), (1, 1), (0, 1)] if n == 4 else [(0, 0), (1, 0), (0.5, 1)] if n == 3 else [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)]
        s.faces.append(([np.asarray(p, float) for p in pts], uv, cell))
    def box(s, c, size, cell, R=None, top=None, uvs=1.0):
        R = np.eye(3) if R is None else R; h = np.array(size) / 2; c = np.array(c, float)
        P = lambda x, y, z: c + R @ (V(x, y, z) * h)
        for q, t in (([(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)], 0), ([(1, -1, -1), (-1, -1, -1), (-1, 1, -1), (1, 1, -1)], 0),
                     ([(1, -1, 1), (1, -1, -1), (1, 1, -1), (1, 1, 1)], 0), ([(-1, -1, -1), (-1, -1, 1), (-1, 1, 1), (-1, 1, -1)], 0),
                     ([(-1, 1, 1), (1, 1, 1), (1, 1, -1), (-1, 1, -1)], 1), ([(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)], 0)):
            s.face([P(*p) for p in q], top if t and top else cell, [(0, 0), (uvs, 0), (uvs, uvs), (0, uvs)])
    def rod(s, a, b, r0, r1, cell, n=6, cap=None, squash=1.0):
        a, b = np.array(a, float), np.array(b, float); d = (b - a) / np.linalg.norm(b - a)
        u = np.cross(d, V(0, 1, 0) if abs(d[1]) < 0.95 else V(1, 0, 0)); u /= np.linalg.norm(u); v = np.cross(u, d)
        ring = lambda c, r: [c + r * (math.cos(2 * math.pi * i / n) * u + squash * math.sin(2 * math.pi * i / n) * v) for i in range(n)]
        A, B = ring(a, r0), ring(b, max(r1, 1e-4))
        for i in range(n):
            j = (i + 1) % n; s.face([A[i], B[i], B[j], A[j]], cell, [(i / n, 0), (i / n, 1), ((i + 1) / n, 1), ((i + 1) / n, 0)])
        s.face(A, cap or cell); s.face(B[::-1], cap or cell)
    def lathe(s, c, prof, cell, n=8, R=None, wob=0.0):
        """prof = (반지름, 높이) 아래에서 위로."""
        R = np.eye(3) if R is None else R; c = np.array(c, float)
        k = [1 + s.r.uniform(-wob, wob) for _ in range(n)]
        rows = [[c + R @ V(r * k[i] * math.cos(2 * math.pi * i / n), y, r * k[i] * math.sin(2 * math.pi * i / n)) for i in range(n)] for r, y in prof]
        for a in range(len(rows) - 1):
            v0, v1 = a / (len(rows) - 1), (a + 1) / (len(rows) - 1)
            for i in range(n):
                j = (i + 1) % n; s.face([rows[a][j], rows[a][i], rows[a + 1][i], rows[a + 1][j]], cell, [((i + 1) / n, v0), (i / n, v0), (i / n, v1), ((i + 1) / n, v1)])
        s.face(rows[0], cell); s.face(rows[-1][::-1], cell)
    def sheet(s, grid, cell, back, thick=0.012):
        """점 격자(행 = 위로, 열 = 오른쪽으로)로 만든 천. 뒷면은 다른 그림."""
        g = np.array(grid, float); m, n = g.shape[:2]
        for a in range(m - 1):
            for b in range(n - 1):
                q = [g[a, b], g[a, b + 1], g[a + 1, b + 1], g[a + 1, b]]
                uv = [(b / (n - 1), a / (m - 1)), ((b + 1) / (n - 1), a / (m - 1)), ((b + 1) / (n - 1), (a + 1) / (m - 1)), (b / (n - 1), (a + 1) / (m - 1))]
                nn = np.cross(q[1] - q[0], q[3] - q[0]) + np.cross(q[3] - q[2], q[1] - q[2]); nn = nn / (np.linalg.norm(nn) + 1e-9) * thick
                s.face(q, cell, uv); s.face([p - nn for p in q[::-1]], back, uv[::-1])
    def stone(s, c, r, cell='stone'):
        s.lathe(c, [(r * 0.8, 0), (r, r * 0.45), (r * 0.72, r * 0.95), (r * 0.3, r * 1.12)], cell, 6, rot(0, s.r.uniform(0, 360)), 0.2)
    def save(s):
        o = ['# DungeonDice camp', 'o ' + s.name]; vs, ts, ns, fs = [], [], [], []; k = 1
        for pts, uv, cell in s.faces:
            i = CELLS.index(cell); cx, cy = i % 8, i // 8
            n = np.zeros(3)
            for a in range(len(pts)): p, q = pts[a], pts[(a + 1) % len(pts)]; n += np.cross(p, q)
            n /= np.linalg.norm(n) + 1e-12
            ns.append('vn %.4f %.4f %.4f' % tuple(n))
            for p, (u, v) in zip(pts, uv):
                u, v = 0.02 + 0.96 * min(max(u, 0), 1), 0.02 + 0.96 * min(max(v, 0), 1)
                vs.append('v %.5f %.5f %.5f' % tuple(p)); ts.append('vt %.5f %.5f' % ((cx + u) * C / W, 1 - (cy + 1 - v) * C / H))
            fs.append('f ' + ' '.join('%d/%d/%d' % (k + j, k + j, len(ns)) for j in range(len(pts)))); k += len(pts)
        open(os.path.join(OUT, s.name + '.obj'), 'w', newline='\n').write('\n'.join(o + vs + ts + ns + fs) + '\n')
        print(s.name, len(s.faces), 'faces')

# ── 소품 부품 ───────────────────────────────────────
def crate(m, c, s, yaw=0, lid=True):
    R = rot(0, yaw); c = np.array(c, float)
    m.box(c + V(0, s / 2, 0), (s * .94, s * .94, s * .94), 'plank', R)
    for x in (-1, 1):
        for z in (-1, 1): m.box(c + V(0, s / 2, 0) + R @ V(x * s * .46, 0, z * s * .46), (s * .12, s, s * .12), 'bark', R)
        for y in (.07, .93): m.box(c + R @ V(0, s * y, x * s * .47), (s, s * .1, s * .08), 'bark', R); m.box(c + R @ V(x * s * .47, s * y, 0), (s * .08, s * .1, s), 'bark', R)
def barrel(m, c, r, h):
    m.lathe(c, [(r * .8, 0), (r, h * .5), (r * .8, h)], 'plank', 9)
    for y, k in ((.18, .9), (.5, 1.03), (.82, .9)): m.lathe(np.array(c, float) + V(0, h * y - .015, 0), [(r * k, 0), (r * k, .035)], 'iron', 9)
def sack(m, c, r, lean=0):
    m.lathe(c, [(r * .8, 0), (r * 1.05, r * .5), (r * .9, r * 1.1), (r * .3, r * 1.5), (r * .42, r * 1.75)], 'sack', 7, rot(lean, m.r.uniform(0, 360), 0), .08)
def bedroll(m, c, yaw, l=.62, w=.3):
    R = rot(0, yaw); c = np.array(c, float)
    m.box(c + V(0, .03, 0), (w, .05, l), 'leather', R)
    m.box(c + R @ V(0, .065, .06), (w * .96, .04, l * .72), 'blanket', R)
    m.box(c + R @ V(0, .08, -l * .38), (w * .75, .07, l * .17), 'cream', R)
def lantern(m, c, s=1.0):
    c = np.array(c, float)
    m.lathe(c, [(.055 * s, 0), (.055 * s, .02 * s)], 'iron', 6); m.lathe(c + V(0, .02 * s, 0), [(.042 * s, 0), (.042 * s, .09 * s)], 'glass', 6)
    m.lathe(c + V(0, .11 * s, 0), [(.06 * s, 0), (.02 * s, .045 * s)], 'iron', 6)

# ── 모델 ────────────────────────────────────────────
def fire():
    m = Model('camp_fire')
    m.lathe((0, 0, 0), [(.37, 0), (.33, .025)], 'soot', 12); m.lathe((0, .02, 0), [(.2, 0), (.13, .04)], 'ember', 9)
    for i in range(10):
        a = 2 * math.pi * i / 10 + .1; m.stone((.33 * math.cos(a), 0, .33 * math.sin(a)), m.r.uniform(.075, .1))
    for i in range(6):
        a = 2 * math.pi * i / 6 + .3; d = V(math.cos(a), 0, math.sin(a)); m.rod(d * .25 + V(0, .05, 0), -d * .03 + V(0, .3, 0), .042, .034, 'bark', 6, 'ring')
    # 솥걸이와 솥
    for x in (-1, 1):
        m.rod((x * .43, 0, -.03), (x * .41, .8, 0), .028, .022, 'bark', 5, 'ring')
        m.rod((x * .41, .74, 0), (x * .47, .86, 0), .018, .012, 'bark', 5); m.rod((x * .41, .74, 0), (x * .36, .86, 0), .018, .012, 'bark', 5)
    m.rod((-.5, .8, 0), (.5, .81, 0), .02, .02, 'bark', 5, 'ring')
    m.rod((0, .8, 0), (0, .68, 0), .008, .008, 'iron', 4)
    m.lathe((0, .46, 0), [(.07, 0), (.125, .05), (.13, .11), (.1, .15), (.12, .17)], 'iron', 9); m.lathe((0, .61, 0), [(.095, 0), (.09, .022)], 'sack', 9)
    m.rod((-.115, .62, 0), (0, .7, 0), .007, .007, 'iron', 4); m.rod((.115, .62, 0), (0, .7, 0), .007, .007, 'iron', 4)
    m.save()
def tent(name, cell):
    m = Model(name); w, h, zf, zb = .43, .84, .4, -.4
    def side(x):
        g = []
        for k in range(5):
            t = k / 4; sag = .045 * math.sin(math.pi * t)
            row = [V(x * (w * (1 - t) - sag * .8), h * t - sag * .5 - .02 * math.sin(math.pi * j / 4) * t, zf + (zb - zf) * j / 4) for j in range(5)]
            g.append(row if x > 0 else row[::-1])
        m.sheet(g, cell, 'inner')
    side(1); side(-1)
    m.sheet([[V(w, 0, zb), V(-w, 0, zb)], [V(.012, h, zb), V(-.012, h, zb)]], cell, 'inner')
    # 젖혀 묶은 앞자락
    for x in (-1, 1):
        g = [[V(x * w, 0, zf), V(x * .27, .0, zf + .08)], [V(x * w * .52, h * .48, zf), V(x * .17, h * .46, zf + .05)], [V(0, h, zf), V(0, h * .97, zf + .012)]]
        m.sheet(g if x < 0 else [r[::-1] for r in g], cell, 'inner'); m.box((x * .23, h * .4, zf + .05), (.09, .03, .05), 'rope')
    m.rod((0, h + .005, zb - .06), (0, h + .005, zf + .08), .02, .02, 'bark', 5, 'ring')
    for z in (zf + .02, zb - .02):
        m.rod((-.045, h + .1, z), (.03, h - .1, z), .016, .016, 'bark', 5); m.rod((.045, h + .1, z), (-.03, h - .1, z), .016, .016, 'bark', 5)
    m.rod((0, 0, zf - .01), (0, h, zf - .01), .016, .016, 'bark', 5)
    for x in (-1, 1):
        for z in (zf - .06, zb + .06): m.rod((x * w * .5, h * .5, z), (x * .485, .02, z), .006, .006, 'rope', 3); m.rod((x * .485, 0, z), (x * .47, .07, z), .014, .01, 'bark', 4)
    # 덧댄 천
    n = V(h, w, 0) / math.hypot(h, w); c = V(w * .62, h * .33, -.12) + n * .004; u = V(-w, h, 0) / math.hypot(h, w); f = V(0, 0, -1)
    m.face([c - u * .09 - f * .09, c - u * .08 + f * .1, c + u * .1 + f * .08, c + u * .08 - f * .1], 'patch')
    c = V(-w * .4, h * .55, .1) + V(-n[0], n[1], 0) * .004; u = V(w, h, 0) / math.hypot(h, w); f = V(0, 0, 1)
    m.face([c - u * .07 - f * .08, c - u * .08 + f * .07, c + u * .07 + f * .08, c + u * .08 - f * .06], 'patch')
    bedroll(m, (-.12, 0, -.02), 180); lantern(m, (.16, 0, .12), 1.1)
    m.save()
def leanto():
    m = Model('camp_leanto'); w = .44
    g = [[V(w - 2 * w * j / 4, .02 + .74 * k / 4 - .05 * math.sin(math.pi * k / 4) - .025 * (k / 4) * math.sin(math.pi * j / 4), -.42 + .7 * k / 4) for j in range(5)] for k in range(5)]
    m.sheet(g, 'green', 'inner')
    for x in (-1, 1): m.rod((x * w, 0, .3), (x * w, .84, .28), .022, .018, 'bark', 5, 'ring'); m.rod((x * w, .78, .29), (x * .47, .02, .47), .006, .006, 'rope', 3)
    m.rod((-.5, .77, .28), (.5, .77, .28), .018, .018, 'bark', 5, 'ring')
    bedroll(m, (-.17, 0, .0), 180, .6, .27)
    m.rod((.04, .07, -.12), (.36, .07, -.12), .07, .07, 'roll', 8, 'ring')                       # 말아 둔 담요
    m.lathe((.2, 0, .14), [(.09, 0), (.12, .08), (.1, .2), (.06, .24)], 'leather', 7); m.box((.2, .12, .25), (.12, .1, .03), 'patch')   # 배낭
    m.save()
def supplies():
    m = Model('camp_supplies')
    crate(m, (-.24, 0, -.22), .36, 4); crate(m, (-.22, .36, -.24), .27, -14); barrel(m, (.2, 0, -.24), .17, .44)
    sack(m, (-.26, 0, .16), .13); sack(m, (-.03, 0, .1), .11, 8); crate(m, (.26, 0, .14), .22, 24)
    lantern(m, (.2, .44, -.24), 1.2)
    m.rod((.05, .0, -.02), (.09, .74, -.2), .014, .014, 'plank', 5); R = rot(-14, 0, 0)                 # 곡괭이
    m.rod((-.09, .66, -.17), (.09, .74, -.2), .008, .02, 'iron', 4); m.rod((.09, .74, -.2), (.27, .66, -.17), .02, .008, 'iron', 4)
    for k in range(3): m.lathe((.26, .22 + .022 * k, .14), [(.075, 0), (.085, .011), (.075, .022)], 'rope', 8)
    m.save()
def table():
    m = Model('camp_table')
    m.box((0, .37, 0), (.84, .045, .54), 'plank')
    for x in (-.34, .34): m.rod((x, 0, -.22), (x, .36, .2), .022, .022, 'bark', 5, 'ring'); m.rod((x, 0, .22), (x, .36, -.2), .022, .022, 'bark', 5, 'ring')
    m.rod((-.34, .18, 0), (.34, .18, 0), .016, .016, 'bark', 5)
    m.face([V(-.31, .397, .2), V(.2, .397, .22), V(.22, .397, -.19), V(-.29, .397, -.21)], 'map')
    m.rod((-.31, .405, .2), (-.29, .405, -.21), .018, .018, 'cream', 6); m.rod((.205, .405, .22), (.225, .405, -.19), .018, .018, 'cream', 6)
    m.lathe((.32, .39, -.12), [(.045, 0), (.045, .012)], 'iron', 7); m.lathe((.32, .4, -.12), [(.022, 0), (.02, .08)], 'cream', 6); m.lathe((.32, .48, -.12), [(.012, 0), (.014, .02), (.003, .05)], 'ember', 5)
    m.box((.31, .41, .12), (.12, .04, .16), 'roll', rot(0, 14)); m.box((.3, .445, .11), (.11, .03, .14), 'green', rot(0, -8))
    m.rod((.02, .5, .02), (.04, .4, .04), .012, .004, 'iron', 4); m.rod((.01, .56, .01), (.02, .5, .02), .013, .013, 'leather', 5); m.box((.02, .505, .02), (.07, .014, .02), 'iron')
    m.rod((-.24, .0, .42), (-.24, .2, .42), .1, .09, 'bark', 8, 'ring')                             # 그루터기 의자
    m.save()
def banner():
    m = Model('camp_banner')
    m.rod((0, 0, 0), (0, 1.42, 0), .026, .02, 'bark', 6, 'ring'); m.lathe((0, 1.42, 0), [(.012, 0), (.035, .04), (.004, .12)], 'iron', 5)
    for i in range(5): a = i * 1.257; m.stone((.09 * math.cos(a), 0, .09 * math.sin(a)), .055)
    m.rod((-.24, 1.3, .03), (.24, 1.3, .03), .014, .014, 'bark', 5, 'ring')
    g = [[V(-.2 + .4 * j / 4, 1.29 - .62 * (1 - k / 4) + (.07 * abs(j - 2) / 2 if k == 0 else 0), .05 + .022 * math.sin(k * 1.7 + j * .8)) for j in range(5)] for k in range(5)]
    m.sheet(g, 'banner', 'patch'); m.save()
def lamp():
    m = Model('camp_lantern')
    m.rod((0, 0, 0), (0, .92, 0), .026, .02, 'bark', 6, 'ring'); m.rod((0, .86, 0), (0, .9, .2), .016, .012, 'bark', 5); m.rod((0, .7, 0), (0, .87, .12), .012, .012, 'bark', 5)
    for i in range(4): a = i * 1.571 + .4; m.stone((.075 * math.cos(a), 0, .075 * math.sin(a)), .05)
    m.rod((0, .89, .18), (0, .79, .18), .005, .005, 'iron', 3); lantern(m, (0, .62, .18), 1.35); m.save()
def stakes():
    m = Model('camp_stakes')
    m.rod((-.46, .24, 0), (.46, .24, 0), .034, .034, 'bark', 6, 'ring')
    for i in range(6):
        x = -.38 + i * .152; s = 1 if i % 2 else -1; a, b = V(x, 0, -s * .17), V(x + m.r.uniform(-.03, .03), .5, s * .18); d = (b - a) / np.linalg.norm(b - a)
        m.rod(a, b, .028, .026, 'bark', 5, 'ring'); m.rod(b, b + d * .11, .026, .001, 'ring', 5); m.box((x, .25, 0), (.05, .08, .08), 'rope')
    m.save()
def rack():
    m = Model('camp_rack')
    for x in (-.36, .36): m.rod((x, 0, .12), (x, .62, -.02), .02, .018, 'bark', 5, 'ring'); m.rod((x, 0, -.14), (x, .62, .0), .02, .018, 'bark', 5, 'ring')
    m.rod((-.42, .58, 0), (.42, .58, 0), .018, .018, 'bark', 5, 'ring')
    for x, h in ((-.24, 1.0), (-.06, .92)): m.rod((x, 0, .16), (x, h, -.06), .012, .012, 'plank', 5); m.rod((x, h, -.06), (x, h + .14, -.09), .03, .001, 'iron', 4)
    m.box((.1, .38, .09), (.045, .52, .014), 'iron', rot(-14, 0, 0)); m.box((.1, .66, .02), (.15, .025, .03), 'leather', rot(-14)); m.rod((.1, .66, .02), (.1, .77, -.01), .013, .013, 'leather', 5)
    R = rot(-14, 0, 0); c = V(.27, .3, .1)
    m.rod(c, c + R @ V(0, 0, .035), .16, .13, 'plank', 9); m.rod(c + R @ V(0, 0, .03), c + R @ V(0, 0, .06), .05, .035, 'iron', 7); m.save()
def seat():
    m = Model('camp_bedroll'); bedroll(m, (0, 0, 0), 180, .74, .36); m.lathe((.3, 0, -.24), [(.04, 0), (.045, .08), (.04, .1)], 'iron', 7); m.save()

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True); atlas()
    fire(); tent('camp_tent', 'canvas'); leanto(); supplies(); table(); banner(); lamp(); stakes(); rack(); seat()
