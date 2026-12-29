#!/usr/bin/env python3
"""
Weathers the town facade atlas the way Maharashtra's walls weather, and makes its normal map:
  - paint faded and uneven (low-frequency blotches), sun-bleached towards the top of each wall,
  - monsoon rain streaks running down from every window sill, AC unit and balcony,
  - grime and splash-back along the foot of each wall,
  - a height map (window openings set back, frames and grills standing out, the plaster's own relief) turned into an
    OpenGL normal map, so the facades catch the low sun instead of reading as flat paint.
Rows of the atlas (8 x 8 cells of 256 px): 0-1 upper floors, 2-3 shop fronts, 4 plain walls, 5 roofs (left alone),
6 village houses, 7 public buildings.

    python3 tools/weather_atlas.py <town_atlas.png> <out_albedo.png> <out_normal.png>
"""
import random
import sys
from PIL import Image, ImageChops, ImageFilter

src, out_a, out_n = sys.argv[1], sys.argv[2], sys.argv[3]
A = Image.open(src).convert("RGB")
W, H = A.size
C = W // 8
rnd = random.Random(23)
lum = A.convert("L")

# ---- uneven, faded paint: blotches (a few cells across, smooth) and bleaching towards each wall's top
blot = Image.new("L", (32, 32))
blot.putdata([int(232 + 23 * rnd.random()) for _ in range(32 * 32)])
blot = blot.resize((W, H), Image.BICUBIC).filter(ImageFilter.GaussianBlur(18))
A = ImageChops.multiply(A, Image.merge("RGB", (blot, blot, blot)))
fade = Image.new("L", (1, C))
fade.putdata([int(255 - 18 * (1 - y / C)) for y in range(C)])        # a touch lighter at the top: sun-bleached
fade = fade.resize((W, C))
bleach = Image.new("L", (W, H))
for r in range(8):
    bleach.paste(fade, (0, r * C))
A = ImageChops.screen(A, Image.merge("RGB", [ImageChops.invert(bleach)] * 3))

# ---- grime at the foot of every wall (not the roofs)
grime = Image.new("L", (1, C))
grime.putdata([255 if y < C * 0.8 else int(255 - 70 * ((y - C * 0.8) / (C * 0.2)) ** 1.4) for y in range(C)])
grime = grime.resize((W, C))
mask = Image.new("L", (W, H), 255)
for r in range(8):
    if r != 5:
        mask.paste(grime, (0, r * C))
A = ImageChops.multiply(A, Image.merge("RGB", (mask, mask, mask)))

# ---- rain streaks below the dark features (window sills, AC units, grills): from the lowest dark pixel of a column run
px = A.load(); lp = lum.load()
streaks = Image.new("L", (W, H), 255)
sp = streaks.load()
for r in range(8):
    if r == 5:
        continue
    y0 = r * C
    for x in range(0, W, 2):
        if rnd.random() > 0.55:
            continue
        low = -1
        for y in range(y0 + 4, y0 + C - 8):
            if lp[x, y] < 70:
                low = y
        if low < 0:
            continue
        length = rnd.randint(18, 90); strength = 40 + rnd.randint(0, 50); width = rnd.choice((2, 2, 4, 6))
        for y in range(low + 2, min(y0 + C - 2, low + 2 + length)):
            k = 1.0 - (y - low) / length
            v = int(255 - strength * k * (0.7 + 0.3 * rnd.random()))
            for dx in range(width):
                if x + dx < W and lp[x + dx, y] >= 70:
                    sp[x + dx, y] = min(sp[x + dx, y], v)
streaks = streaks.filter(ImageFilter.GaussianBlur(1.2))
A = ImageChops.multiply(A, Image.merge("RGB", (streaks, streaks, streaks)))
A.save(out_a)

# ---- the height map and its normal map
h = lum.filter(ImageFilter.GaussianBlur(1.5))
win = lum.point(lambda v: 0 if v < 60 else 255).filter(ImageFilter.GaussianBlur(2.5))   # window openings set back
h = ImageChops.multiply(h, win)
g = h.filter(ImageFilter.GaussianBlur(1.0))
right = ImageChops.offset(g, -1, 0); left = ImageChops.offset(g, 1, 0)
down = ImageChops.offset(g, 0, -1); up = ImageChops.offset(g, 0, 1)
dx = ImageChops.subtract(right, left, scale=1.0, offset=128)        # (h(x+1) - h(x-1)) / 1 + 128
dy = ImageChops.subtract(up, down, scale=1.0, offset=128)           # OpenGL: +y up, the image's rows run down
k = 2.2
R = dx.point(lambda v: max(0, min(255, int(128 - (v - 128) * k))))
G = dy.point(lambda v: max(0, min(255, int(128 - (v - 128) * k))))
B = Image.new("L", (W, H), 235)
Image.merge("RGB", (R, G, B)).save(out_n)
print("weathered", out_a, "normal", out_n)
