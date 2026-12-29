#!/usr/bin/env python3
"""
Lit windows that make the city look lived in after dark (user, 2026-12-18: "No light through building window so building
feels abandoned so fix this"). The night pictures had been one emission picture per wall picture, repeated on every
floor and bay of every building: a window lit on one floor was lit on all of them, a wall picture whose windows had all
drawn "dark" (wall 7: both its windows) left every building of that kind black, and a facade cell with both windows dark
left a whole front black.

  walls     wall_tile_<k>_2x2.png + _2x2_emit.png: the day picture as a 2 x 2 block of the same tile (the look unchanged; the
            materials tile it at 0.5), its night picture four tiles each lit on its own - ~60% of the windows, at least one
            per block, warm bulbs, tube lights, a dim back room, a TV's blue - so floors and bays differ.
  facades   town_atlas_emit.png and Resources/NightWindows/town_atlas_emit_v1.png, _v2.png: the facade cells' windows lit
            anew, at least one per cell, three different draws (DayNight gives each part of a city one of them); signs,
            shop interiors and the public buildings' boards are kept as they are.
  kit       the downloaded buildings' photographed facades (b_commercial, b_school): each window found in the photo (dark
            glass panes grouped into windows) and ~60% of them lit; *_emit.png beside the texture.

Glass is lit pane by pane through its own picture (frames, bars and mullions stay dark). Deterministic (seeded).
Usage: python3 tools/night_windows.py [out_root]   (default: the project; a staging folder mirrors Assets/_Game/...)
"""
import os, random, sys
from collections import deque
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))
import make_wall_emit as mwe                                     # glass_mask, components (the wall pictures' windows)

ART = os.path.join(ROOT, "Assets", "_Game", "Art", "Town")
CLEAN = os.path.join(ROOT, "Staging", "walls_clean")
KIT = os.path.join(ROOT, "Assets", "_Game", "Models", "Incoming")
CELL, PAD = 256, 6

WARM, WARM2, COOL, DIM, TV = (255, 200, 130), (255, 222, 165), (222, 236, 255), (150, 116, 84), (140, 160, 230)


def lit_colour(rnd):
    u = rnd.random()
    c = WARM if u < 0.46 else WARM2 if u < 0.66 else COOL if u < 0.86 else DIM if u < 0.95 else TV
    k = rnd.uniform(0.78, 1.0)
    return tuple(int(v * k) for v in c)


def luma(p):
    return 0.3 * p[0] + 0.59 * p[1] + 0.11 * p[2]


def out_path(out_root, *parts):
    p = os.path.join(out_root, *parts)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    return p


# ----------------------------------------------------------------------------------------------------------- walls

def wall_windows(k):
    """The wall picture's windows: lists of glass pixels (a big glass front split into room-sized blocks)."""
    src = os.path.join(CLEAN, f"wall_tile_{k}.png")
    if not os.path.exists(src):
        src = os.path.join(ART, f"wall_tile_{k}.png")
    img = Image.open(src).convert("RGB")
    w, h = img.size
    glass = mwe.glass_mask(img)
    gimg = Image.new("L", (w, h), 0); gp = gimg.load()
    for y in range(h):
        for x in range(w):
            if glass[y][x]: gp[x, y] = 255
    grown = gimg.filter(ImageFilter.MaxFilter(9)).load()
    comps_grown = mwe.components([[grown[x, y] > 0 for x in range(w)] for y in range(h)])
    label = {}
    for ci, pts in enumerate(comps_grown):
        for p in pts: label[p] = ci
    comps = [[] for _ in comps_grown]
    for y in range(h):
        for x in range(w):
            if glass[y][x] and (x, y) in label: comps[label[(x, y)]].append((x, y))
    windows = []
    for pts in comps:
        if len(pts) < 40: continue
        xs = [p[0] for p in pts]; ys = [p[1] for p in pts]
        if (max(xs) - min(xs)) > 300 and (max(ys) - min(ys)) > 300:      # a whole glass front: lit room by room
            blocks = {}
            for p in pts: blocks.setdefault((p[0] // 128, p[1] // 128), []).append(p)
            windows.extend(b for b in blocks.values() if len(b) >= 40)
        else:
            windows.append(pts)
    return img, windows


def make_walls(out_root):
    for k in range(8):
        clean, windows = wall_windows(k)
        day = Image.open(os.path.join(ART, f"wall_tile_{k}.png")).convert("RGB")
        w, h = day.size
        big = Image.new("RGB", (w * 2, h * 2))
        for sx in (0, 1):
            for sy in (0, 1): big.paste(day, (sx * w, sy * h))
        night = Image.new("RGB", (w * 2, h * 2), (0, 0, 0)); po = night.load(); cp = clean.load()
        rnd = random.Random(7100 + k)
        plan = {}
        for sx in (0, 1):
            for sy in (0, 1):
                for wi in range(len(windows)):
                    plan[(sx, sy, wi)] = lit_colour(rnd) if rnd.random() < 0.6 else None
        if windows and all(v is None for v in plan.values()):
            plan[(rnd.randrange(2), rnd.randrange(2), rnd.randrange(len(windows)))] = lit_colour(rnd)
        lit = 0
        for (sx, sy, wi), c in plan.items():
            if c is None: continue
            lit += 1
            pts = windows[wi]
            ls = [luma(cp[x, y]) for (x, y) in pts]; lo, hi = min(ls), max(ls)
            for (x, y), l in zip(pts, ls):
                shade = 0.7 + 0.3 * ((l - lo) / (hi - lo) if hi > lo else 1.0)    # the glass's own reflections, softly
                po[sx * w + x, sy * h + y] = tuple(int(v * shade) for v in c)
        night = night.filter(ImageFilter.GaussianBlur(0.6))
        big.save(out_path(out_root, "Assets", "_Game", "Art", "Town", f"wall_tile_{k}_2x2.png"))
        night.save(out_path(out_root, "Assets", "_Game", "Art", "Town", f"wall_tile_{k}_2x2_emit.png"))
        print(f"  wall {k}: {len(windows)} windows a tile, {lit} of {len(plan)} lit in the 2x2 block")


# ----------------------------------------------------------------------------------------------------------- facades

def cell_box(col, row):
    return (col * CELL + PAD, row * CELL + PAD, (col + 1) * CELL - PAD, (row + 1) * CELL - PAD)


def facade_windows():
    """(cell, rect) of every window in the atlas: two per upper-floor bay (rows 0-1), one per village house (row 6)."""
    for k in range(16):
        col, row = k % 8, k // 8
        x0, y0, x1, y1 = cell_box(col, row)
        for wx in (0, 1):
            ax = x0 + 26 + wx * 118; ay = y0 + 50
            yield ("bay", k), (ax, ay, ax + 81, ay + 121)
    for k in range(8):
        x0, y0, x1, y1 = cell_box(k, 6)
        yield ("house", k), (x0 + 140, y0 + 90, x0 + 211, y0 + 161)


def make_facades(out_root):
    day = Image.open(os.path.join(ART, "town_atlas.png")).convert("RGB")
    template = Image.open(os.path.join(ART, "town_atlas_emit.png")).convert("RGB")     # signs, shops, public buildings
    dp = day.load()
    wins = list(facade_windows())
    for v in range(3):
        night = template.copy(); po = night.load()
        rnd = random.Random(8800 + v * 101)
        plan = [(cell, rect, lit_colour(rnd) if rnd.random() < (0.62 if cell[0] == "bay" else 0.66) else None) for cell, rect in wins]
        # never a whole bay dark: one of its two windows lit
        by_cell = {}
        for i, (cell, rect, c) in enumerate(plan): by_cell.setdefault(cell, []).append(i)
        for cell, idx in by_cell.items():
            if cell[0] == "bay" and all(plan[i][2] is None for i in idx):
                i = rnd.choice(idx); plan[i] = (plan[i][0], plan[i][1], lit_colour(rnd))
        lit = 0
        for cell, (x0, y0, x1, y1), c in plan:
            ls = [luma(dp[x, y]) for y in range(y0, y1) for x in range(x0, x1)]
            hi = max(ls)
            for y in range(y0, y1):
                for x in range(x0, x1):
                    if c is None: po[x, y] = (0, 0, 0); continue
                    # the glass lit through its own picture: the grille bars and frames (darker than the glass) stay dark
                    l = luma(dp[x, y]); s = max(0.15, min(1.0, l / hi if hi > 0 else 1.0)) ** 1.5
                    po[x, y] = tuple(int(q * (0.35 + 0.65 * s)) for q in c)
            if c is not None: lit += 1
        if v == 0:
            dst = out_path(out_root, "Assets", "_Game", "Art", "Town", "town_atlas_emit.png")
        else:
            dst = out_path(out_root, "Assets", "_Game", "Resources", "NightWindows", f"town_atlas_emit_v{v}.png")
        night.save(dst)
        print(f"  facades v{v}: {lit} of {len(plan)} windows lit -> {os.path.relpath(dst, out_root)}")


# ----------------------------------------------------------------------------------------------------------- kit

def components(mask, w, h):
    lab = [-1] * (w * h); res = []
    for i in range(w * h):
        if not mask[i] or lab[i] >= 0: continue
        cid = len(res); q = deque([i]); lab[i] = cid; pts = []
        while q:
            j = q.popleft(); pts.append(j); x, y = j % w, j // w
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if 0 <= nx < w and 0 <= ny < h:
                    k = ny * w + nx
                    if mask[k] and lab[k] < 0: lab[k] = cid; q.append(k)
        res.append(pts)
    return res


def make_kit_facade(out_root, model, tex, min_area, seed):
    path = os.path.join(KIT, model, "Textures", tex)
    im = Image.open(path).convert("RGB")
    im = im.resize((im.width // 2, im.height // 2))
    w, h = im.size
    px = im.load()
    mask = []
    for y in range(h):
        for x in range(w):
            r, g, b = px[x, y]; l = 0.3 * r + 0.59 * g + 0.11 * b
            mask.append(l < 85 and (b >= r + 6 or l < 55))
    panes = []
    for pts in components(mask, w, h):
        if len(pts) < min_area: continue
        xs = [p % w for p in pts]; ys = [p // w for p in pts]
        bw = max(xs) - min(xs) + 1; bh = max(ys) - min(ys) + 1
        if len(pts) / (bw * bh) > 0.35 and 0.25 < bh / bw < 5 and bw < w * 0.4 and bh < h * 0.4:
            panes.append((pts, (min(xs) - 8, min(ys) - 8, max(xs) + 8, max(ys) + 8)))
    # panes of one window together (their grown boxes overlap)
    parent = list(range(len(panes)))
    def find(i):
        while parent[i] != i: parent[i] = parent[parent[i]]; i = parent[i]
        return i
    for i in range(len(panes)):
        for j in range(i + 1, len(panes)):
            a, b = panes[i][1], panes[j][1]
            if a[0] <= b[2] and b[0] <= a[2] and a[1] <= b[3] and b[1] <= a[3]: parent[find(i)] = find(j)
    groups = {}
    for i in range(len(panes)): groups.setdefault(find(i), []).append(i)
    rnd = random.Random(seed)
    night = Image.new("RGB", (w, h), (0, 0, 0)); po = night.load()
    lit = 0
    for g in groups.values():
        x0 = min(panes[i][1][0] for i in g) + 8; y0 = min(panes[i][1][1] for i in g) + 8
        x1 = max(panes[i][1][2] for i in g) - 8; y1 = max(panes[i][1][3] for i in g) - 8
        shop = y0 > h * 0.66                              # the ground floor's shop windows: a lit shop, more often
        if rnd.random() >= (0.8 if shop else 0.6): continue
        c = WARM2 if shop else lit_colour(rnd); lit += 1
        if shop:
            # the whole shop window lit, its reflections faintly through it (only the reflections' outlines had been
            # found as "glass" in the photograph)
            for y in range(max(0, y0), min(h, y1 + 1)):
                for x in range(max(0, x0), min(w, x1 + 1)):
                    l = luma(px[x, y]) / 255.0
                    po[x, y] = tuple(int(q * (0.55 + 0.25 * l)) for q in c)
            continue
        for i in g:
            for p in panes[i][0]:
                x, y = p % w, p // w
                po[x, y] = c
    night = night.filter(ImageFilter.GaussianBlur(0.8))
    base, _ = os.path.splitext(tex)
    dst = out_path(out_root, "Assets", "_Game", "Models", "Incoming", model, "Textures", f"{base}_emit.png")
    night.save(dst)
    print(f"  kit {model}: {len(groups)} windows found, {lit} lit -> {os.path.relpath(dst, out_root)}")


def main():
    out_root = sys.argv[1] if len(sys.argv) > 1 else ROOT
    make_walls(out_root)
    make_facades(out_root)
    make_kit_facade(out_root, "b_commercial", "texture.jpg", 400, 501)
    make_kit_facade(out_root, "b_school", "LPB_03.jpg", 400, 502)
    print("night_windows done")


if __name__ == "__main__":
    main()
