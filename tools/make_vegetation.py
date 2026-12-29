#!/usr/bin/env python3
"""
Leaf-cluster and crop textures (RGBA, alpha-cut) for the generated trees and field crops:
  Art/Vegetation/leaves_<species>.png   512 x 512, a cluster of leaves drawn leaf by leaf in the species' shape and colours
                                        (neem, banyan, mango, tamarind, teak, babool, eucalyptus, bamboo, palm)
  Art/Vegetation/crop_<kind>.png        512 x 512 plant cards (cotton with white bolls, soybean, jowar with grain heads,
                                        sugarcane, wild grass tufts, forest undergrowth)
Drawn at 4x and downsampled for clean edges. Usage: python3 tools/make_vegetation.py [out_dir]
"""
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "_Game", "Art", "Vegetation")
os.makedirs(OUT, exist_ok=True)
S = 4          # supersampling
N = 512


def jitter(c, rnd, amt):
    return tuple(max(0, min(255, int(v + rnd.uniform(-amt, amt)))) for v in c[:3]) + (255,)


def leaf_poly(cx, cy, length, width, angle, shape, rnd):
    """Outline of one leaf: shape 'oval', 'lance' (long and pointed), 'needle', 'round', 'serrate' (neem leaflet)."""
    pts = []
    n = 14
    for k in range(n + 1):
        t = k / n
        if shape == "round": w = math.sin(math.pi * t) ** 0.7
        elif shape == "lance": w = math.sin(math.pi * t ** 0.8) * (1 - 0.35 * t)
        elif shape == "needle": w = math.sin(math.pi * t) * 0.6
        else: w = math.sin(math.pi * t) ** 0.85
        if shape == "serrate": w *= 0.85 + 0.15 * (k % 2)
        pts.append((t, w))
    out = []
    ca, sa = math.cos(angle), math.sin(angle)
    for t, w in pts:
        x, y = t * length, w * width * 0.5
        out.append((cx + x * ca - y * sa, cy + x * sa + y * ca))
    for t, w in reversed(pts):
        x, y = t * length, -w * width * 0.5
        out.append((cx + x * ca - y * sa, cy + x * sa + y * ca))
    return out


def flower5(d, x, y, r, col, centre, rnd):
    """A five-petalled flower (oleander) seen at an angle: petals around a darker throat."""
    a0 = rnd.uniform(0, 2 * math.pi)
    sq = rnd.uniform(0.55, 1.0)                     # foreshortened
    for k in range(5):
        a = a0 + k * 2 * math.pi / 5
        px, py = x + math.cos(a) * r * 0.62, y + math.sin(a) * r * 0.62 * sq
        pr = r * 0.52
        d.ellipse([px - pr, py - pr * sq, px + pr, py + pr * sq], fill=jitter(col, rnd, 14))
    cr = r * 0.22
    d.ellipse([x - cr, y - cr, x + cr, y + cr], fill=centre)


def bracts(d, x, y, r, col, rnd):
    """A bougainvillea bract cluster: three papery heart-shaped bracts around tiny white flowers."""
    a0 = rnd.uniform(0, 2 * math.pi)
    for k in range(3):
        a = a0 + k * 2 * math.pi / 3
        px, py = x + math.cos(a) * r * 0.45, y + math.sin(a) * r * 0.45
        d.polygon(leaf_poly(px, py, r * 0.95, r * 0.8, a, "round", rnd), fill=jitter(col, rnd, 16))
    d.ellipse([x - r * 0.12, y - r * 0.12, x + r * 0.12, y + r * 0.12], fill=(246, 240, 220, 255))


def cluster(name, colours, shape, leaf_len, leaf_w, count, seed, twigs=True, flowers=None, droop=0.0, spread=0.42, bloom=None):
    rnd = random.Random(seed)
    W = N * S
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    cx = cy = W / 2
    R = W * spread
    # twigs radiating from the centre (the cluster is seen as a mass of leaves on small branches)
    tips = []
    for k in range(9 if twigs else 0):
        a = rnd.uniform(0, 2 * math.pi); r = R * rnd.uniform(0.5, 0.95)
        ex, ey = cx + math.cos(a) * r, cy + math.sin(a) * r + droop * r * 0.4
        d.line([(cx, cy), (ex, ey)], fill=(70, 52, 36, 255), width=int(S * rnd.uniform(2, 4)))
        tips.append((ex, ey, a))
    # a few lumpy sub-clumps of different sizes, so the card has an irregular outline with gaps (not a disc)
    clumps = []
    for k in range(rnd.randint(5, 8)):
        a = rnd.uniform(0, 2 * math.pi); r = R * rnd.uniform(0.15, 0.62)
        clumps.append((cx + math.cos(a) * r, cy + math.sin(a) * r, R * rnd.uniform(0.22, 0.42)))
    for k in range(count):
        # denser towards each clump's centre, darker underneath (bottom of the card), lighter on top
        ccx, ccy, cr = clumps[rnd.randrange(len(clumps))]
        rr = cr * math.sqrt(rnd.random())
        a = rnd.uniform(0, 2 * math.pi)
        x, y = ccx + math.cos(a) * rr, ccy + math.sin(a) * rr
        if not (S * 6 < x < W - S * 6 and S * 6 < y < W - S * 6): continue
        shade = 0.72 + 0.38 * (1 - (y / W)) + rnd.uniform(-0.08, 0.08)
        base = colours[rnd.randrange(len(colours))]
        col = tuple(max(0, min(255, int(c * shade))) for c in base) + (255,)
        ang = a + rnd.uniform(-0.9, 0.9) + droop * (math.pi / 2 - a) * 0.3
        L = leaf_len * S * rnd.uniform(0.7, 1.2); Wd = leaf_w * S * rnd.uniform(0.75, 1.15)
        poly = leaf_poly(x, y, L, Wd, ang, shape, rnd)
        d.polygon(poly, fill=jitter(col, rnd, 10))
        # midrib
        if L > 40 * S / 4:
            d.line([poly[0], ((poly[7][0] + poly[-8][0]) / 2, (poly[7][1] + poly[-8][1]) / 2)], fill=jitter(tuple(int(c * 0.8) for c in col), rnd, 5), width=max(1, S // 2))
    if flowers:
        fc, fr, fn = flowers
        for k in range(fn):
            rr = R * math.sqrt(rnd.random()); a = rnd.uniform(0, 2 * math.pi)
            x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr
            r = fr * S * rnd.uniform(0.7, 1.3)
            d.ellipse([x - r, y - r, x + r, y + r], fill=jitter(fc, rnd, 12))
    if bloom:
        # flower heads at the outside of the clumps (oleander trusses, bougainvillea bracts), lit on top
        kind, fcol, fsize, fnum = bloom
        for k in range(fnum):
            ccx, ccy, cr = clumps[rnd.randrange(len(clumps))]
            rr = cr * (0.55 + 0.45 * math.sqrt(rnd.random()))
            a = rnd.uniform(-math.pi, 0.25 * math.pi) if rnd.random() < 0.7 else rnd.uniform(0, 2 * math.pi)
            x, y = ccx + math.cos(a) * rr, ccy + math.sin(a) * rr
            if not (S * 10 < x < W - S * 10 and S * 10 < y < W - S * 10): continue
            r = fsize * S * rnd.uniform(0.75, 1.25)
            shade = 0.8 + 0.3 * (1 - y / W)
            c = tuple(max(0, min(255, int(v * shade))) for v in fcol) + (255,)
            if kind == "oleander":
                # a truss: three to five flowers together
                for j in range(rnd.randint(3, 5)):
                    fx, fy = x + rnd.uniform(-1.2, 1.2) * r, y + rnd.uniform(-1.0, 1.0) * r
                    flower5(d, fx, fy, r, c, tuple(int(v * 0.7) for v in c[:3]) + (255,), rnd)
            else:
                for j in range(rnd.randint(2, 4)):
                    bracts(d, x + rnd.uniform(-1.3, 1.3) * r, y + rnd.uniform(-1.0, 1.0) * r, r, c, rnd)
    img = img.resize((N, N), Image.LANCZOS)
    # bleed colour into transparent pixels (no dark fringes when mip-mapped)
    bg = img.filter(ImageFilter.GaussianBlur(6)).copy()
    bg.putalpha(0)
    out = Image.alpha_composite(bg, img)
    out.save(os.path.join(OUT, name + ".png"))
    print("  ", name)


def palm(name, seed):
    rnd = random.Random(seed)
    W = N * S
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    cx, cy = W / 2, W * 0.55
    for k in range(16):
        a = -math.pi / 2 + rnd.uniform(-1.6, 1.6)
        L = W * rnd.uniform(0.38, 0.47)
        pts = []
        for t in [i / 20 for i in range(21)]:
            x = cx + math.cos(a) * L * t
            y = cy + math.sin(a) * L * t + (L * 0.55) * t * t      # fronds arch and droop
            pts.append((x, y))
        d.line(pts, fill=(96, 92, 50, 255), width=S * 3)
        for i in range(2, 21):
            x, y = pts[i]
            for sgn in (-1, 1):
                la = a + sgn * 1.2 + (i / 20) * 0.5 * sgn
                ln = S * rnd.uniform(28, 46) * (1 - i / 30)
                d.line([(x, y), (x + math.cos(la) * ln, y + math.sin(la) * ln + ln * 0.4)], fill=jitter((70, 112, 44), rnd, 18), width=S * 2)
    img.resize((N, N), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))
    print("  ", name)


def plant(name, seed, kind):
    """A plant card seen from the side: stems from the ground (bottom of the card) and leaves; the card is planted upright."""
    rnd = random.Random(seed)
    W = N * S
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    ground = W - S * 4
    if kind == "grass" or kind == "under":
        for k in range(110 if kind == "grass" else 70):
            x0 = W * rnd.uniform(0.15, 0.85); h = W * rnd.uniform(0.35, 0.95) * (0.7 if kind == "under" else 1)
            bend = rnd.uniform(-0.25, 0.25) * W
            col = jitter((150, 140, 70) if rnd.random() < 0.55 else (96, 120, 52), rnd, 20) if kind == "grass" else jitter((60, 92, 40), rnd, 20)
            pts = [(x0 + bend * (t ** 2), ground - h * t) for t in [i / 10 for i in range(11)]]
            for i in range(10):
                d.line([pts[i], pts[i + 1]], fill=col, width=max(1, int(S * 3 * (1 - i / 11))))
        if kind == "under":
            for k in range(60):
                x = W * rnd.uniform(0.1, 0.9); y = ground - W * rnd.uniform(0.05, 0.6)
                d.polygon(leaf_poly(x, y, S * 60, S * 28, rnd.uniform(-2.6, -0.5), "oval", rnd), fill=jitter((52, 86, 36), rnd, 16))
    elif kind == "cotton":
        for k in range(5):
            x0 = W * rnd.uniform(0.3, 0.7)
            top = ground - W * rnd.uniform(0.55, 0.85)
            d.line([(x0, ground), (x0 + rnd.uniform(-30, 30) * S, top)], fill=(92, 70, 48, 255), width=S * 4)
        for k in range(140):
            x = W * rnd.uniform(0.12, 0.88); y = ground - W * rnd.uniform(0.15, 0.85)
            d.polygon(leaf_poly(x, y, S * 42, S * 38, rnd.uniform(0, 6.28), "round", rnd), fill=jitter((58, 104, 44), rnd, 18))
        for k in range(46):                                   # the white bolls
            x = W * rnd.uniform(0.15, 0.85); y = ground - W * rnd.uniform(0.25, 0.85); r = S * rnd.uniform(9, 15)
            d.ellipse([x - r, y - r, x + r, y + r], fill=jitter((242, 240, 232), rnd, 10))
    elif kind == "soy":
        for k in range(200):
            x = W * rnd.uniform(0.08, 0.92); y = ground - W * rnd.uniform(0.02, 0.6)
            d.polygon(leaf_poly(x, y, S * 34, S * 22, rnd.uniform(0, 6.28), "oval", rnd), fill=jitter((84, 128, 46), rnd, 20))
    elif kind == "jowar":
        for k in range(16):
            x0 = W * rnd.uniform(0.1, 0.9); h = W * rnd.uniform(0.7, 0.95); bend = rnd.uniform(-40, 40) * S
            top = (x0 + bend, ground - h)
            d.line([(x0, ground), top], fill=(150, 136, 72, 255), width=S * 4)
            for j in range(5):                                  # long leaves
                t = rnd.uniform(0.2, 0.8); px, py = x0 + bend * t, ground - h * t
                d.polygon(leaf_poly(px, py, S * 120, S * 16, rnd.choice([-0.6, -2.5]) + rnd.uniform(-0.3, 0.3), "lance", rnd), fill=jitter((128, 132, 62), rnd, 16))
            r = S * 16                                          # the grain head
            d.ellipse([top[0] - r, top[1] - r * 2.4, top[0] + r, top[1] + r * 0.6], fill=jitter((176, 120, 64), rnd, 14))
    elif kind == "cane":
        for k in range(14):
            x0 = W * rnd.uniform(0.1, 0.9); h = W * rnd.uniform(0.75, 0.98)
            d.line([(x0, ground), (x0 + rnd.uniform(-10, 10) * S, ground - h)], fill=(120, 140, 70, 255), width=S * 6)
            for j in range(7):
                t = rnd.uniform(0.35, 1.0); px, py = x0, ground - h * t
                d.polygon(leaf_poly(px, py, S * 150, S * 12, rnd.choice([-0.4, -2.7]) + rnd.uniform(-0.4, 0.4), "lance", rnd), fill=jitter((70, 124, 50), rnd, 18))
    img = img.resize((N, N), Image.LANCZOS)
    bg = img.filter(ImageFilter.GaussianBlur(5)).copy(); bg.putalpha(0)
    Image.alpha_composite(bg, img).save(os.path.join(OUT, name + ".png"))
    print("  ", name)


def main():
    print("vegetation textures ->", OUT)
    # (name, leaf colours, shape, leaf length, width, count, seed, ...)
    cluster("leaves_neem", [(46, 92, 40), (58, 104, 44), (38, 80, 34)], "serrate", 26, 8, 2600, 1)
    cluster("leaves_banyan", [(34, 76, 34), (44, 88, 38), (60, 96, 44)], "oval", 46, 28, 900, 2)
    cluster("leaves_mango", [(30, 66, 32), (40, 78, 36), (88, 70, 40)], "lance", 62, 16, 900, 3, droop=0.6)
    cluster("leaves_tamarind", [(84, 120, 52), (96, 132, 58), (72, 108, 46)], "needle", 14, 5, 4200, 4)
    cluster("leaves_teak", [(86, 108, 46), (104, 116, 50), (122, 110, 56)], "round", 110, 80, 160, 5)
    cluster("leaves_babool", [(76, 100, 48), (90, 112, 54)], "needle", 10, 4, 3600, 6, flowers=((236, 200, 40), 4, 220))
    cluster("leaves_eucalyptus", [(104, 124, 96), (92, 116, 86), (120, 132, 104)], "lance", 64, 10, 1300, 7, droop=1.2)
    cluster("leaves_bamboo", [(92, 132, 56), (110, 146, 64), (78, 118, 48)], "lance", 70, 9, 1600, 8, droop=0.9)
    cluster("leaves_peepal", [(46, 96, 44), (62, 110, 50)], "round", 40, 34, 1000, 9)
    palm("leaves_palm", 10)
    # the median: Ashoka (Polyalthia longifolia: long, wavy, glossy leaves hanging down), oleander (kaner) in pink and white,
    # bougainvillea in magenta, as planted on the dividers of Maharashtra's highways
    cluster("leaves_ashoka", [(26, 66, 28), (34, 80, 34), (22, 56, 24)], "lance", 84, 11, 1500, 11, droop=1.8)
    cluster("leaves_oleander_pink", [(36, 74, 34), (46, 88, 40), (30, 64, 30)], "lance", 60, 9, 1700, 12, droop=0.3,
            bloom=("oleander", (236, 112, 156), 12, 26))
    cluster("leaves_oleander_white", [(36, 74, 34), (46, 88, 40), (30, 64, 30)], "lance", 60, 9, 1700, 13, droop=0.3,
            bloom=("oleander", (244, 240, 228), 12, 24))
    cluster("leaves_bougainvillea", [(44, 92, 38), (56, 104, 44), (38, 80, 34)], "oval", 30, 20, 1300, 14,
            bloom=("bract", (214, 36, 132), 14, 30))
    # the flowering avenue trees of Vidarbha's roads in the hot months: gulmohar (Delonix regia: fine fern-like leaves under
    # scarlet-orange flower trusses) and amaltas (Cassia fistula: oval leaves, hanging golden-yellow flower chains); they
    # replace the two downloaded flowering trees whose 400k-triangle leaves could not be brought to a phone's budget
    cluster("leaves_gulmohar", [(74, 116, 48), (88, 128, 54), (62, 102, 42)], "needle", 15, 5, 3200, 15,
            bloom=("oleander", (226, 58, 28), 11, 42))
    cluster("leaves_amaltas", [(54, 104, 40), (68, 116, 46), (46, 92, 36)], "oval", 34, 15, 950, 16, droop=0.9,
            bloom=("oleander", (248, 206, 36), 9, 60))
    plant("crop_cotton", 21, "cotton")
    plant("crop_soy", 22, "soy")
    plant("crop_jowar", 23, "jowar")
    plant("crop_cane", 24, "cane")
    plant("grass_tuft", 25, "grass")
    plant("undergrowth", 26, "under")
    print("done")


if __name__ == "__main__":
    main()


def clouds(path, size=256, seed=31):
    """Tileable fractal noise for the sky's clouds (value noise on a periodic lattice, 6 octaves)."""
    rnd = random.Random(seed)
    img = Image.new("L", (size, size))
    octaves = []
    for o in range(6):
        cells = 4 * (2 ** o)
        grid = [[rnd.random() for _ in range(cells)] for _ in range(cells)]
        octaves.append((cells, grid, 0.55 ** o))
    norm = sum(a for _, _, a in octaves)
    px = img.load()
    for y in range(size):
        for x in range(size):
            v = 0.0
            for cells, grid, amp in octaves:
                fx, fy = x / size * cells, y / size * cells
                x0, y0 = int(fx) % cells, int(fy) % cells
                x1, y1 = (x0 + 1) % cells, (y0 + 1) % cells
                tx, ty = fx - int(fx), fy - int(fy)
                tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
                a = grid[y0][x0] + (grid[y0][x1] - grid[y0][x0]) * tx
                b = grid[y1][x0] + (grid[y1][x1] - grid[y1][x0]) * tx
                v += (a + (b - a) * ty) * amp
            px[x, y] = int(max(0, min(255, (v / norm) * 255)))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save(path)
    print("  ", path)


if __name__ == "__main__" and "--clouds" in sys.argv:
    clouds(os.path.join(os.path.dirname(OUT), "Sky", "clouds.png"))
