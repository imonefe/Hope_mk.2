"""
테트리니아 맵의 환경 도트(건물, 자원, 지형, 하늘)를 코드로 찍는다.
모든 색은 ArtRef/palette.png의 파스텔 32색만 쓴다. 크기는 ArtSpecs.cs와 같다 (16px = 1칸).
결과는 이미 정리된 도트라서 Assets/Resources/Art/<분류>/ 에 바로 넣는다 (ArtRaw 정리 도구를 거치지 않는다).
사용: python draw_env_art.py <출력 폴더>
"""
import math, random, sys, os
from PIL import Image

# ── 팔레트: 8가지 색 계열 × 4단계 밝기 (0 = 가장 어둡게) ──
PAL = {
 'blue':  [(43,48,72),(78,97,144),(138,166,214),(201,219,243)],
 'brown': [(59,42,42),(110,78,68),(169,131,113),(220,192,168)],
 'peach': [(156,107,94),(211,156,134),(240,197,174),(251,230,216)],
 'rose':  [(122,69,82),(184,111,124),(227,163,171),(246,211,212)],
 'gold':  [(138,106,69),(201,161,101),(236,209,147),(251,240,201)],
 'green': [(62,90,74),(111,147,115),(168,201,154),(220,235,200)],
 'purple':[(74,61,99),(125,106,160),(182,163,214),(227,216,242)],
 'gray':  [(61,58,66),(109,106,115),(165,162,171),(241,239,242)],
}
def C(name, i): r,g,b = PAL[name][i]; return (r,g,b,255)
T = (0,0,0,0)
OUT = C('brown',0)          # 기본 외곽선: 짙은 갈색
OUT_COOL = C('blue',0)      # 차가운 재질(돌, 철)의 외곽선

class Canvas:
    def __init__(s, w, h, fill=T):
        s.w, s.h = w, h
        s.im = Image.new('RGBA', (w, h), fill)
        s.p = s.im.load()
    def get(s, x, y):
        return s.p[x, y] if 0 <= x < s.w and 0 <= y < s.h else T
    def put(s, x, y, c):
        if 0 <= x < s.w and 0 <= y < s.h: s.p[x, y] = c
    def rect(s, x0, y0, x1, y1, c):           # x1, y1 미포함
        for y in range(max(0,y0), min(s.h,y1)):
            for x in range(max(0,x0), min(s.w,x1)): s.p[x, y] = c
    def box(s, x0, y0, x1, y1, fill, edge=OUT):  # 테두리 있는 사각형
        s.rect(x0, y0, x1, y1, edge); s.rect(x0+1, y0+1, x1-1, y1-1, fill)
    def hline(s, x0, x1, y, c):
        for x in range(x0, x1): s.put(x, y, c)
    def vline(s, x, y0, y1, c):
        for y in range(y0, y1): s.put(x, y, c)
    def line(s, x0, y0, x1, y1, c):
        n = max(abs(x1-x0), abs(y1-y0), 1)
        for i in range(n+1):
            s.put(round(x0 + (x1-x0)*i/n), round(y0 + (y1-y0)*i/n), c)
    def disc(s, cx, cy, r, c):
        for y in range(int(cy-r-1), int(cy+r+2)):
            for x in range(int(cx-r-1), int(cx+r+2)):
                if (x-cx)**2 + (y-cy)**2 <= r*r: s.put(x, y, c)
    def outline(s, c=OUT):
        """불투명한 영역의 바깥 가장자리 한 줄을 외곽선 색으로 바꾼다."""
        edge = []
        for y in range(s.h):
            for x in range(s.w):
                if s.p[x, y][3] == 0: continue
                for dx, dy in ((1,0),(-1,0),(0,1),(0,-1)):
                    if s.get(x+dx, y+dy)[3] == 0: edge.append((x, y)); break
        for e in edge: s.p[e] = c
    def save(s, path): s.im.save(path)

def bricks(cv, x0, y0, x1, y1, base, mortar, light, bw=8, bh=5):
    """돌 벽돌. 줄마다 엇갈리고, 벽돌 윗면 왼쪽을 밝게."""
    cv.rect(x0, y0, x1, y1, mortar)
    row = 0
    for y in range(y0, y1, bh):
        off = (bw // 2) if row % 2 else 0
        for x in range(x0 - off, x1, bw):
            bx0, bx1 = max(x0, x), min(x1, x + bw - 1)
            by1 = min(y1, y + bh - 1)
            if bx1 - bx0 < 2: continue
            cv.rect(bx0, y, bx1, by1, base)
            cv.hline(bx0, bx1 - 1, y, light)
        row += 1

def planks(cv, x0, y0, x1, y1, base, dark, light, ph=4, horizontal=True):
    """나무 판자. 판자 사이 이음매는 어둡게, 윗면은 밝게, 군데군데 나뭇결."""
    rnd = random.Random(x0 * 31 + y0)
    cv.rect(x0, y0, x1, y1, base)
    if horizontal:
        for y in range(y0, y1, ph):
            cv.hline(x0, x1, y, dark)
            if y + 1 < y1: cv.hline(x0, x1, y + 1, light)
            for _ in range((x1 - x0) // 14):
                gx = rnd.randrange(x0, x1 - 3)
                if y + 2 < y1: cv.hline(gx, gx + 3, y + 2, dark)
    else:
        for x in range(x0, x1, ph):
            cv.vline(x, y0, y1, dark)
            if x + 1 < x1: cv.vline(x + 1, y0, y1, light)

def window(cv, x0, y0, w, h, lit=True):
    """나무 창틀과 십자 살. 불이 켜져 있으면 따뜻한 노란빛."""
    cv.box(x0, y0, x0 + w, y0 + h, C('brown', 1))
    glass_hi = C('gold', 3) if lit else C('blue', 3)
    glass = C('gold', 2) if lit else C('blue', 2)
    cv.rect(x0 + 2, y0 + 2, x0 + w - 2, y0 + h - 2, glass)
    cv.rect(x0 + 2, y0 + 2, x0 + w // 2, y0 + h // 2, glass_hi)
    cv.vline(x0 + w // 2, y0 + 2, y0 + h - 2, C('brown', 1))
    cv.hline(x0 + 2, x0 + w - 2, y0 + h // 2, C('brown', 1))
    cv.hline(x0 - 1, x0 + w + 1, y0 + h, C('brown', 2))          # 창턱
    cv.hline(x0 - 1, x0 + w + 1, y0 + h + 1, OUT)

def door(cv, x0, y1, w, h, base=None):
    """둥근 윗부분이 있는 나무 문."""
    base = base or C('brown', 2)
    cx = x0 + w / 2 - 0.5; r = w / 2
    top = y1 - h
    for y in range(top, y1):
        for x in range(x0, x0 + w):
            if y < top + r and (x - cx) ** 2 + (y - (top + r)) ** 2 > r * r: continue
            cv.put(x, y, base)
    for x in range(x0 + 3, x0 + w - 2, 4): cv.vline(x, top + 2, y1, C('brown', 1))
    cv.put(x0 + w - 4, y1 - h // 2, C('gold', 2)); cv.put(x0 + w - 4, y1 - h // 2 + 1, C('gold', 1))
    # 문틀
    for y in range(top, y1):
        for x in range(x0 - 1, x0 + w + 1):
            if cv.get(x, y) == base or cv.get(x, y) == C('brown', 1): continue
            inside = (y >= top + r) and x0 <= x < x0 + w
            if not inside and any(cv.get(x + dx, y + dy) in (base, C('brown', 1)) for dx, dy in ((1,0),(-1,0),(0,1))):
                cv.put(x, y, OUT)

def roof_shingles(cv, x0, x1, y0, y1, slope, colors, edge=OUT):
    """사다리꼴 지붕. 위로 갈수록 좁아지고, 기와 줄이 엇갈린다."""
    dark, mid, light = colors
    for y in range(y0, y1):
        inset = int((y1 - 1 - y) * slope)
        a, b = x0 + inset, x1 - inset
        for x in range(a, b):
            row = (y - y0) // 4
            seam = (x + (2 if row % 2 else 0)) % 6 == 0
            c = mid
            if (y - y0) % 4 == 3: c = dark
            elif seam: c = dark
            elif (y - y0) % 4 == 0: c = light
            cv.put(x, y, c)
        cv.put(a, y, edge); cv.put(b - 1, y, edge)
    cv.hline(x0 + int((y1 - 1 - y0) * slope), x1 - int((y1 - 1 - y0) * slope), y0, edge)
    cv.hline(x0 - 1, x1 + 1, y1, edge)

# ───────────────────────── 지형 타일 ─────────────────────────

def tile_soil():
    """흙: 차분한 갈색 바탕에 어두운 흙덩이 몇 개, 밝은 점은 아주 조금. 반복해도 거슬리지 않게 대비를 낮춘다."""
    cv = Canvas(16, 16, C('brown', 2))
    for (x, y) in [(1, 2), (2, 2), (1, 3), (9, 5), (10, 5), (5, 10), (6, 10), (6, 11), (13, 12), (12, 13), (3, 14)]:
        cv.put(x, y, C('brown', 1))
    for (x, y) in [(2, 1), (10, 4), (6, 9), (13, 11)]:
        cv.put(x, y, C('peach', 0))
    for (x, y) in [(12, 2), (4, 6), (14, 8), (9, 14)]:
        cv.put(x, y, C('brown', 3))
    cv.put(8, 8, C('gray', 2)); cv.put(9, 8, C('gray', 3)); cv.put(8, 9, C('gray', 1)); cv.put(9, 9, C('gray', 2))
    return cv

def tile_grass_top():
    cv = Canvas(16, 8)
    drip = [4, 5, 4, 3, 4, 6, 5, 4, 4, 5, 3, 4, 5, 6, 4, 4]
    for x in range(16):
        for y in range(drip[x]):
            c = C('green', 2)
            if y == 0: c = C('green', 3) if x % 3 else C('green', 2)
            if y == drip[x] - 1: c = C('green', 1)
            cv.put(x, y, c)
        cv.put(x, drip[x], C('green', 0) if x % 2 == 0 else T)
    for x in (2, 7, 12): cv.put(x, 1, C('green', 3))
    return cv

def tile_cave_wall():
    rnd = random.Random(5)
    cv = Canvas(16, 16, C('purple', 0))
    for _ in range(22):
        x, y = rnd.randrange(16), rnd.randrange(16)
        cv.put(x, y, C('gray', 0))
    for (x, y) in [(3, 4), (11, 11), (7, 14)]:
        cv.put(x, y, C('purple', 1)); cv.put(x + 1, y, C('purple', 1)); cv.put(x, y + 1, C('gray', 0))
    for (x, y) in [(12, 3), (4, 9)]: cv.put(x, y, C('gray', 1))
    return cv

def tile_cave_floor():
    cv = Canvas(16, 4)
    for x in range(16):
        cv.put(x, 0, C('brown', 3) if x % 5 else C('brown', 2))
        cv.put(x, 1, C('brown', 2))
        cv.put(x, 2, C('brown', 1) if x % 4 else C('brown', 2))
        cv.put(x, 3, C('brown', 0))
    return cv

def tile_bedrock():
    rnd = random.Random(8)
    cv = Canvas(16, 16, C('blue', 0))
    for _ in range(18):
        x, y = rnd.randrange(16), rnd.randrange(16)
        cv.put(x, y, C('gray', 0))
    for (x, y) in [(4, 5), (12, 12)]:
        cv.put(x, y, C('blue', 1)); cv.put(x + 1, y, C('blue', 1))
    for i in range(5): cv.put(8 + i // 2, 2 + i, C('gray', 0))       # 금
    return cv

def tile_ladder():
    cv = Canvas(8, 16)
    for y in range(16):
        cv.put(0, y, OUT); cv.put(1, y, C('brown', 3)); cv.put(2, y, C('brown', 2))
        cv.put(5, y, C('brown', 2)); cv.put(6, y, C('brown', 1)); cv.put(7, y, OUT)
    for ry in (3, 11):
        cv.hline(2, 6, ry - 1, OUT)
        cv.hline(2, 6, ry, C('brown', 3))
        cv.hline(2, 6, ry + 1, C('brown', 1))
    return cv

# ───────────────────────── 하늘 ─────────────────────────

def sky_sun():
    cv = Canvas(24, 24)
    cv.disc(11.5, 11.5, 7.2, C('gold', 2))
    cv.disc(11.5, 11.5, 6.0, C('gold', 3))
    cv.disc(9.5, 9.5, 2.2, (255, 255, 255, 255) if False else C('gray', 3))
    for a in range(8):                                    # 짧은 빛살
        ang = a * math.pi / 4
        for r in (9.5, 10.5):
            cv.put(round(11.5 + math.cos(ang) * r), round(11.5 + math.sin(ang) * r), C('gold', 2))
    return cv

def sky_moon():
    cv = Canvas(16, 16)
    cv.disc(7.5, 7.5, 6.2, C('gray', 3))
    cv.disc(10.0, 6.0, 5.2, T)                            # 초승달
    for (x, y) in [(3, 7), (4, 10)]: cv.put(x, y, C('blue', 3))
    return cv

def bg_far():
    W, H = 640, 96
    cv = Canvas(W, H)
    def periodic(x, terms):
        return sum(a * math.sin(2 * math.pi * k * x / W + ph) for k, a, ph in terms)
    # 뒤쪽 산맥 (옅은 하늘빛)
    for x in range(W):
        top = int(28 + periodic(x, [(3, 12, 0.3), (7, 6, 1.1), (13, 3, 2.0)]))
        for y in range(max(0, top), H):
            c = C('blue', 3)
            if y < top + 2 and top < 22: c = C('gray', 3)   # 높은 봉우리에만 눈
            cv.put(x, y, c)
    # 가운데 산 (하늘빛 그림자)
    for x in range(W):
        top = int(50 + periodic(x, [(4, 9, 2.2), (9, 5, 0.7), (17, 2, 1.3)]))
        for y in range(max(0, top), H): cv.put(x, y, C('blue', 2))
    # 앞쪽 숲 언덕 (둥근 나무 머리가 이어진 실루엣)
    rnd = random.Random(3)
    crowns = []
    x = 0
    while x < W:
        r = rnd.randint(5, 9); crowns.append((x, r)); x += r + rnd.randint(2, 6)
    base = [int(74 + periodic(x, [(5, 4, 0.9), (11, 2, 0.1)])) for x in range(W)]
    for x in range(W):
        for y in range(base[x], H): cv.put(x, y, C('green', 2))
    for cx, r in crowns:
        for dx in range(-r, r + 1):
            xx = (cx + dx) % W
            top = int(base[xx] - math.sqrt(max(0, r * r - dx * dx)) * 0.9)
            for y in range(top, base[xx] + 1):
                cv.put(xx, y, C('green', 3) if y == top else C('green', 2))
    return cv

# ───────────────────────── 자원 ─────────────────────────

def res_tree():
    cv = Canvas(64, 96)
    # 줄기와 뿌리
    for y in range(52, 96):
        half = 5 + (max(0, y - 86) // 2)
        for x in range(32 - half, 32 + half):
            c = C('brown', 2)
            if x < 32 - half + 2: c = C('brown', 3)
            elif x >= 32 + half - 3: c = C('brown', 1)
            cv.put(x, y, c)
    for y in range(58, 90, 7): cv.hline(29, 33, y, C('brown', 1))
    # 잎: 둥근 덩어리 여러 개
    blobs = [(32, 30, 22), (16, 42, 13), (48, 42, 13), (22, 22, 13), (42, 20, 13), (32, 12, 11), (32, 46, 14)]
    leaf = Canvas(64, 96)
    for bx, by, r in blobs: leaf.disc(bx, by, r, C('green', 1))
    for bx, by, r in blobs: leaf.disc(bx - r * 0.25, by - r * 0.3, r * 0.68, C('green', 2))
    for bx, by, r in blobs: leaf.disc(bx - r * 0.4, by - r * 0.45, r * 0.3, C('green', 3))
    leaf.outline(C('green', 0))
    rnd = random.Random(2)
    for _ in range(40):                                      # 잎 무늬
        x, y = rnd.randrange(64), rnd.randrange(80)
        if leaf.get(x, y) == C('green', 2): leaf.put(x, y, C('green', 1))
    for (x, y) in [(20, 28), (40, 36), (30, 40), (46, 26)]:  # 작은 꽃
        if leaf.get(x, y)[3]: leaf.put(x, y, C('rose', 3))
    cv.outline()
    cv.im.alpha_composite(leaf.im)
    return cv

def rock_shape(cv, colors, edge):
    dark, mid, light, hi = colors
    shape = [(17, 18, 16, 11), (9, 19, 8, 7), (27, 19, 8, 7)]   # (중심 x, y, 반지름 x, y)
    for y in range(cv.h):
        for x in range(cv.w):
            inside = any(((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1 for cx, cy, rx, ry in shape)
            if inside and y < cv.h - 1: cv.put(x, y, mid)
    for y in range(cv.h):                                    # 왼쪽 위 밝게, 오른쪽 아래 어둡게
        for x in range(cv.w):
            if cv.get(x, y)[3] == 0: continue
            d = x / cv.w * 0.6 + y / cv.h
            if d < 0.55: cv.put(x, y, light)
            elif d > 1.12: cv.put(x, y, dark)
    for (x, y) in [(10, 9), (11, 9), (12, 8)]: cv.put(x, y, hi)
    cv.hline(0, cv.w, cv.h - 1, T)
    cv.outline(edge)

def res_rock():
    cv = Canvas(36, 24)
    rock_shape(cv, (C('gray', 1), C('gray', 2), C('gray', 3), C('gray', 3)), OUT_COOL)
    for (x, y) in [(19, 10), (20, 11), (20, 12), (21, 13), (13, 15), (14, 16)]: cv.put(x, y, C('gray', 1))
    return cv

def res_vein_stone():
    cv = Canvas(36, 24)
    rock_shape(cv, (C('brown', 1), C('brown', 2), C('brown', 3), C('brown', 3)), OUT)
    for (x, y, r) in [(11, 14, 2.6), (21, 11, 3.2), (27, 17, 2.2), (16, 19, 1.8)]:
        cv.disc(x, y, r, C('gray', 2)); cv.put(int(x - 1), int(y - 1), C('gray', 3)); cv.put(int(x + 1), int(y + 1), C('gray', 1))
    return cv

def res_vein_iron():
    cv = Canvas(36, 24)
    rock_shape(cv, (C('gray', 0), C('gray', 1), C('gray', 2), C('gray', 2)), OUT_COOL)
    for (x, y, h) in [(10, 15, 6), (19, 13, 8), (26, 16, 5)]:     # 푸른 결정
        for i in range(h):
            w = max(0, min(i, h - i) // 1)
            w = min(w, 2)
            for dx in range(-w, w + 1):
                cv.put(x + dx, y - i + h // 2, C('blue', 2) if dx <= 0 else C('blue', 1))
        cv.put(x - 1, y - h // 2 + 2, C('blue', 3)); cv.put(x, y - h // 2 + 1, C('blue', 3))
    for (x, y) in [(15, 6), (24, 8)]:                           # 반짝임
        cv.put(x, y, C('gray', 3))
    return cv

# ───────────────────────── 건물 ─────────────────────────

def bld_guild():
    W, H = 168, 112
    cv = Canvas(W, H)
    # 1층: 돌벽
    cv.rect(14, 60, W - 14, H, OUT_COOL)
    bricks(cv, 15, 61, W - 15, H - 1, C('gray', 2), C('gray', 1), C('gray', 3))
    # 2층: 하얀 회벽과 갈색 기둥
    cv.rect(18, 34, W - 18, 62, OUT)
    cv.rect(19, 35, W - 19, 61, C('gold', 3))
    for x in range(19, W - 19, 26): cv.rect(x, 35, x + 3, 61, C('brown', 1))
    cv.rect(19, 35, W - 19, 38, C('brown', 1)); cv.rect(19, 58, W - 19, 61, C('brown', 1))
    # 지붕: 하늘색 기와
    roof_shingles(cv, 6, W - 6, 6, 35, 0.9, (C('blue', 1), C('blue', 2), C('blue', 3)), OUT_COOL)
    # 굴뚝
    cv.box(122, 0, 132, 16, C('rose', 2), OUT)
    cv.rect(123, 1, 131, 3, C('rose', 3))
    # 2층 창문 3개
    for x in (34, 76, 118): window(cv, x, 41, 16, 13)
    # 1층 창문 2개
    for x in (28, 124): window(cv, x, 72, 18, 16)
    # 문과 계단
    door(cv, 72, H - 4, 24, 34)
    cv.box(66, H - 4, 102, H, C('gray', 2), OUT_COOL)
    cv.hline(67, 101, H - 3, C('gray', 3))
    # 문 위 방패 간판
    sx, sy = 84, 62
    for y in range(0, 14):
        half = 7 if y < 8 else 7 - (y - 7)
        for x in range(-half, half + 1):
            cv.put(sx + x, sy + y, C('rose', 2))
    for y in range(0, 14):
        half = 7 if y < 8 else 7 - (y - 7)
        cv.put(sx - half, sy + y, OUT); cv.put(sx + half, sy + y, OUT)
    cv.hline(sx - 7, sx + 8, sy, OUT); cv.put(sx, sy + 14, OUT)
    cv.vline(sx, sy + 3, sy + 11, C('gold', 3)); cv.hline(sx - 3, sx + 4, sy + 6, C('gold', 3))
    cv.rect(sx - 6, sy + 1, sx - 3, sy + 3, C('rose', 3))
    # 깃발 장식
    for fx in (16, W - 20):
        cv.vline(fx, 52, 72, OUT)
        cv.rect(fx + 1, 54, fx + 4, 66, C('purple', 2)); cv.rect(fx + 1, 54, fx + 4, 56, C('purple', 3))
    return cv

def bld_lodging():
    W, H = 144, 96
    cv = Canvas(W, H)
    # 나무 벽
    cv.rect(16, 44, W - 16, H, OUT)
    planks(cv, 17, 45, W - 17, H - 1, C('brown', 2), C('brown', 1), C('brown', 3))
    cv.rect(17, 45, 21, H - 1, C('brown', 1)); cv.rect(W - 21, 45, W - 17, H - 1, C('brown', 1))
    # 초가지붕: 둥근 볏짚 지붕
    for y in range(8, 48):
        t = (y - 8) / 40
        half = int(28 + 46 * math.sqrt(t))
        for x in range(W // 2 - half, W // 2 + half):
            c = C('gold', 2)
            if (x * 3 + y * 7) % 11 == 0: c = C('gold', 1)
            if (y - 8) % 6 == 0: c = C('gold', 3)
            if y >= 44: c = C('gold', 1)
            cv.put(x, y, c)
        cv.put(W // 2 - half, y, OUT); cv.put(W // 2 + half - 1, y, OUT)
    cv.hline(W // 2 - 28, W // 2 + 28, 8, OUT)
    cv.hline(W // 2 - 74, W // 2 + 74, 48, OUT)
    # 굴뚝
    cv.box(98, 2, 108, 20, C('gray', 2), OUT_COOL); cv.rect(99, 3, 107, 5, C('gray', 3))
    # 창문 2개와 꽃상자
    for x in (30, 96):
        window(cv, x, 56, 18, 16)
        cv.box(x - 2, 74, x + 20, 79, C('brown', 1))
        for fx in range(x, x + 18, 3): cv.put(fx, 73, C('rose', 2)); cv.put(fx + 1, 73, C('green', 2))
    door(cv, 62, H - 1, 20, 30, C('rose', 1))
    # 간판
    cv.box(84, 52, 94, 60, C('gold', 3)); cv.vline(89, 48, 52, OUT)
    cv.put(88, 55, C('rose', 1)); cv.put(89, 56, C('rose', 1)); cv.put(90, 55, C('rose', 1))
    return cv

def bld_training():
    W, H = 144, 96
    cv = Canvas(W, H)
    # 과녁
    cx, cy = 104, 52
    for r, c in ((15, OUT), (14, C('gold', 3)), (11, C('rose', 2)), (8, C('gold', 3)), (5, C('rose', 2)), (2, C('rose', 0))):
        cv.disc(cx, cy, r, c)
    cv.rect(cx - 2, cy + 14, cx + 2, H - 8, C('brown', 1)); cv.vline(cx - 2, cy + 14, H - 8, OUT); cv.vline(cx + 2, cy + 14, H - 8, OUT)
    # 허수아비
    sx = 40
    cv.rect(sx - 2, 30, sx + 2, H - 8, C('brown', 2)); cv.vline(sx - 2, 30, H - 8, OUT); cv.vline(sx + 2, 30, H - 8, OUT)
    cv.rect(sx - 20, 40, sx + 21, 44, C('brown', 2)); cv.hline(sx - 20, sx + 21, 39, OUT); cv.hline(sx - 20, sx + 21, 44, OUT)
    cv.disc(sx, 28, 8, OUT); cv.disc(sx, 28, 7, C('peach', 3))                          # 자루 머리
    cv.put(sx - 3, 27, C('brown', 0)); cv.put(sx + 3, 27, C('brown', 0)); cv.hline(sx - 2, sx + 3, 31, C('brown', 1))
    cv.rect(sx - 9, 17, sx + 10, 21, C('gold', 2)); cv.hline(sx - 9, sx + 10, 16, OUT)   # 밀짚모자
    cv.rect(sx - 5, 13, sx + 6, 17, C('gold', 2)); cv.hline(sx - 5, sx + 6, 12, OUT)
    body = [(sx - 10, 45, sx + 11, 66)]
    for (a, b, c2, d) in body:
        cv.box(a, b, c2, d, C('rose', 2))
        cv.hline(a + 1, c2 - 1, b + 6, C('rose', 1)); cv.vline(sx, b + 1, d - 1, C('rose', 3))
    for x in range(sx - 9, sx + 10, 3): cv.put(x, 66, C('gold', 2)); cv.put(x, 67, C('gold', 1))
    # 무기 거치대
    rx = 66
    cv.box(rx, 50, rx + 24, 54, C('brown', 2)); cv.box(rx, 74, rx + 24, 78, C('brown', 2))
    cv.rect(rx + 1, 54, rx + 3, H - 8, C('brown', 1)); cv.rect(rx + 21, 54, rx + 23, H - 8, C('brown', 1))
    for i, x in enumerate((rx + 6, rx + 12, rx + 18)):
        cv.vline(x, 36, 80, OUT); cv.vline(x + 1, 36, 80, C('gray', 3) if i != 1 else C('brown', 2))
        if i == 1: cv.rect(x - 1, 32, x + 3, 37, C('gray', 2))                           # 창끝
        else: cv.hline(x - 2, x + 4, 66, C('gold', 1))                                  # 칼자루 가드
    # 울타리
    for x in range(4, W - 4, 14):
        cv.box(x, H - 30, x + 5, H, C('brown', 2)); cv.put(x + 1, H - 29, C('brown', 3))
    for y in (H - 24, H - 12):
        cv.rect(4, y, W - 4, y + 4, C('brown', 2)); cv.hline(4, W - 4, y, OUT); cv.hline(4, W - 4, y + 4, OUT)
        cv.hline(4, W - 4, y + 1, C('brown', 3))
    return cv

def bld_cage():
    W, H = 144, 96
    cv = Canvas(W, H)
    # 받침대
    cv.rect(6, H - 14, W - 6, H, OUT)
    planks(cv, 7, H - 13, W - 7, H - 1, C('brown', 2), C('brown', 1), C('brown', 3), ph=5)
    # 지붕 들보
    cv.rect(8, 16, W - 8, 26, OUT)
    cv.rect(9, 17, W - 9, 25, C('brown', 2)); cv.hline(9, W - 9, 17, C('brown', 3))
    for x in range(14, W - 14, 18): cv.put(x, 21, C('gold', 1)); cv.put(x + 1, 21, C('gold', 2))   # 못
    # 쇠창살
    for x in range(16, W - 14, 9):
        cv.vline(x, 26, H - 14, OUT_COOL); cv.vline(x + 1, 26, H - 14, C('gray', 2)); cv.vline(x + 2, 26, H - 14, C('gray', 1))
        cv.put(x + 1, 30, C('gray', 3)); cv.put(x + 1, 31, C('gray', 3))
    cv.rect(10, 50, W - 10, 54, OUT_COOL); cv.rect(10, 51, W - 10, 53, C('gray', 2)); cv.hline(10, W - 10, 51, C('gray', 3))
    # 모서리 기둥
    for x in (8, W - 16):
        cv.box(x, 16, x + 8, H - 13, C('brown', 1)); cv.vline(x + 2, 17, H - 14, C('brown', 2))
    # 자물쇠
    lx = W // 2
    cv.box(lx - 5, 56, lx + 6, 66, C('gold', 2)); cv.rect(lx - 4, 57, lx + 5, 59, C('gold', 3))
    cv.put(lx, 61, OUT); cv.put(lx, 62, OUT)
    for x in range(lx - 3, lx + 4): cv.put(x, 54, OUT)
    return cv

def bld_relic():
    W, H = 112, 112
    cv = Canvas(W, H)
    cv.rect(12, 56, W - 12, H, OUT_COOL)
    bricks(cv, 13, 57, W - 13, H - 1, C('gray', 2), C('gray', 1), C('gray', 3), bw=10, bh=6)
    # 보라색 천막 지붕 (줄무늬)
    for y in range(10, 58):
        t = (y - 10) / 48
        half = int(4 + 50 * t)
        for x in range(W // 2 - half, W // 2 + half):
            stripe = ((x - W // 2) * 48 // max(1, half) // 12) % 2
            c = C('purple', 2) if stripe == 0 else C('purple', 3)
            if y >= 54: c = C('purple', 1)
            cv.put(x, y, c)
        cv.put(W // 2 - half, y, OUT); cv.put(W // 2 + half - 1, y, OUT)
    cv.hline(W // 2 - 54, W // 2 + 54, 58, OUT)
    for x in range(W // 2 - 52, W // 2 + 52, 6):                   # 천막 끝 술 장식
        cv.put(x, 59, C('gold', 2)); cv.put(x, 60, C('gold', 1))
    cv.vline(W // 2, 2, 10, OUT); cv.put(W // 2, 1, C('gold', 2))
    cv.rect(W // 2 + 1, 2, W // 2 + 8, 6, C('rose', 2))             # 꼭대기 깃발
    # 신비로운 문
    door(cv, 42, H - 1, 28, 38, C('purple', 1))
    for (x, y) in [(56, 84), (55, 85), (57, 85), (56, 86), (56, 92), (52, 96), (60, 96)]:
        cv.put(x, y, C('blue', 3))
    cv.hline(51, 62, 90, C('purple', 2))
    # 등불
    for lx in (26, 84):
        cv.vline(lx, 66, 70, OUT)
        cv.box(lx - 3, 70, lx + 4, 78, C('gold', 3)); cv.put(lx, 73, C('gold', 2))
    return cv

def bld_core():
    W, H = 48, 48
    cv = Canvas(W, H)
    # 돌 제단 (두 단)
    cv.box(6, 38, 42, 48, C('gray', 2), OUT_COOL); cv.hline(7, 41, 39, C('gray', 3))
    cv.box(12, 28, 36, 39, C('gray', 2), OUT_COOL); cv.hline(13, 35, 29, C('gray', 3))
    for x in (16, 24, 32): cv.vline(x, 30, 38, C('gray', 1))
    # 수정 (주황빛 복숭아색과 금빛)
    cx = 24
    for y in range(2, 29):
        if y < 14: half = (y - 2) * 7 // 12
        else: half = 7 - (y - 14) * 3 // 15
        for x in range(cx - half, cx + half + 1):
            c = C('peach', 2) if x < cx else C('peach', 1)
            if x == cx: c = C('peach', 3)
            cv.put(x, y, c)
        cv.put(cx - half - 1, y, C('rose', 0)); cv.put(cx + half + 1, y, C('rose', 0))
    cv.put(cx, 1, C('rose', 0))
    for (x, y) in [(21, 9), (21, 10), (22, 8)]: cv.put(x, y, C('gold', 3))
    for (x, y) in [(10, 8), (38, 14), (8, 20)]:                    # 빛 알갱이
        cv.put(x, y, C('gold', 3))
    return cv

ART = {
    'Tiles':     {'tile_soil': tile_soil, 'tile_grass_top': tile_grass_top, 'tile_cave_wall': tile_cave_wall,
                  'tile_cave_floor': tile_cave_floor, 'tile_bedrock': tile_bedrock, 'tile_ladder': tile_ladder},
    'Sky':       {'sky_sun': sky_sun, 'sky_moon': sky_moon, 'bg_far': bg_far},
    'Nodes':     {'res_tree': res_tree, 'res_rock': res_rock, 'res_vein_stone': res_vein_stone, 'res_vein_iron': res_vein_iron},
    'Buildings': {'bld_guild': bld_guild, 'bld_lodging': bld_lodging, 'bld_training': bld_training,
                  'bld_cage': bld_cage, 'bld_relic': bld_relic, 'bld_core': bld_core},
}

if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else 'out'
    allowed = {c for cols in PAL.values() for c in cols}
    for folder, items in ART.items():
        os.makedirs(os.path.join(out, folder), exist_ok=True)
        for name, fn in items.items():
            cv = fn()
            bad = {px[:3] for px in cv.im.get_flattened_data() if px[3] and px[:3] not in allowed}
            assert not bad, (name, bad)
            cv.save(os.path.join(out, folder, name + '.png'))
            print(folder, name, cv.im.size)
