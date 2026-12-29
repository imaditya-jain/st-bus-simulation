#!/usr/bin/env python3
"""
Night lights for the city's wall pictures (user, 2026-12-17: "building lights in night"): for each Art/Town/wall_tile_<k>.png
an emission picture wall_tile_<k>_emit.png where its window glass lights up after dark - each window on its own: about two
in three lit, most in a warm bulb yellow, some in a tube light's cool white, a few dimmer (a TV, a back room), the rest dark;
a big glass front lit block by block (floor by floor, office by office) rather than as one sheet. Read from the drawn
originals (Staging/walls_clean, else the tiles themselves). DayNight turns the emission up at dusk.
Usage: python3 tools/make_wall_emit.py
"""
import os, random
from collections import deque
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "Assets", "_Game", "Art", "Town")
CLEAN = os.path.join(ROOT, "Staging", "walls_clean")
WARM, COOL, DIM = (255, 214, 150), (228, 240, 255), (150, 120, 92)
BLOCK = 128         # a curtain wall of glass is lit in blocks about a room's size


def glass_mask(img):
    w, h = img.size
    px = img.load()
    m = [[False] * w for _ in range(h)]
    for y in range(h):
        for x in range(w):
            r, g, b = px[x, y][:3]
            if b > r + 18 and b >= g - 10 and r + g + b < 600:
                m[y][x] = True
    return m


def components(m):
    h, w = len(m), len(m[0])
    lab = [[-1] * w for _ in range(h)]
    comps = []
    for y in range(h):
        for x in range(w):
            if not m[y][x] or lab[y][x] >= 0:
                continue
            cid = len(comps); pts = []
            q = deque([(x, y)]); lab[y][x] = cid
            while q:
                cx, cy = q.popleft(); pts.append((cx, cy))
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < w and 0 <= ny < h and m[ny][nx] and lab[ny][nx] < 0:
                        lab[ny][nx] = cid; q.append((nx, ny))
            comps.append(pts)
    return comps


def light(seed):
    rnd = random.Random(seed)
    u = rnd.random()
    if u < 0.34: return None                                  # dark
    if u < 0.74: c = WARM
    elif u < 0.92: c = COOL
    else: c = DIM
    k = rnd.uniform(0.75, 1.0)
    return tuple(int(v * k) for v in c)


def make(k):
    src = os.path.join(CLEAN, f"wall_tile_{k}.png")
    if not os.path.exists(src):
        src = os.path.join(ART, f"wall_tile_{k}.png")
    img = Image.open(src).convert("RGB")
    w, h = img.size
    out = Image.new("RGB", (w, h), (0, 0, 0))
    po = out.load()
    glass = glass_mask(img)
    # one window = its panes together: the glass mask grown over the frame bars (9 px) is labelled, every glass pixel
    # takes its grown window's label (two panes either side of a mullion had lit one and left the other dark)
    gimg = Image.new("L", (w, h), 0); gp = gimg.load()
    for y in range(h):
        for x in range(w):
            if glass[y][x]: gp[x, y] = 255
    grown = gimg.filter(ImageFilter.MaxFilter(9)).load()
    comps_grown = components([[grown[x, y] > 0 for x in range(w)] for y in range(h)])
    label = {}
    for ci, pts in enumerate(comps_grown):
        for p in pts: label[p] = ci
    comps = [[] for _ in comps_grown]
    for y in range(h):
        for x in range(w):
            if glass[y][x] and (x, y) in label: comps[label[(x, y)]].append((x, y))
    lit = 0
    for ci, pts in enumerate(comps):
        if len(pts) < 40:
            continue
        xs = [p[0] for p in pts]; ys = [p[1] for p in pts]
        big = (max(xs) - min(xs)) > 300 and (max(ys) - min(ys)) > 300          # a whole glass front, not a window
        for (x, y) in pts:
            key = (k * 1000 + ci) if not big else (k * 100000 + ci * 1000 + (x // BLOCK) * 31 + (y // BLOCK))
            c = light(key)
            if c is not None:
                po[x, y] = c
        lit += 1
    out = out.filter(ImageFilter.GaussianBlur(0.6))
    dst = os.path.join(ART, f"wall_tile_{k}_emit.png")
    out.save(dst)
    print(f"  wall_tile_{k}_emit.png: {lit} windows / panes")


def main():
    for k in range(8):
        make(k)
    print("done")


if __name__ == "__main__":
    main()
