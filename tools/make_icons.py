#!/usr/bin/env python3
"""
HUD control icons in the style of real vehicle dashboard symbols (ISO 2575), white on transparent, 128 px, written to
Assets/_Game/Resources/Icons. The HUD tints them (white normally, dark on a lit button).

    python3 tools/make_icons.py
"""
import math
import os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(PROJECT, "Assets", "_Game", "Resources", "Icons")
S = 512                     # drawn at 4x, saved at 128 px (smooth edges)
W = (255, 255, 255, 255)
LATIN = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")


def canvas():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def save(img, name):
    os.makedirs(OUT, exist_ok=True)
    img.resize((128, 128), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))
    print("  ", name)


def lamp(d, cx=300, cy=256, r=110, width=30):
    """The headlamp: a 'D' with its flat side towards the beams (left)."""
    d.arc([cx - r, cy - r, cx + r, cy + r], -90, 90, fill=W, width=width)
    d.line([(cx, cy - r), (cx, cy + r)], fill=W, width=width)
    # a few short strokes inside (the lens) keep it reading as a lamp at small size
    for k in (-1, 1):
        d.line([(cx + 30, cy + k * 40), (cx + 70, cy + k * 40)], fill=W, width=18)


def low_beam():
    img, d = canvas()
    lamp(d)
    for k in range(5):
        y = 150 + k * 52
        d.line([(250, y), (80, y + 55)], fill=W, width=26)            # dipped: the beams slant down
    save(img, "lowbeam")


def high_beam():
    img, d = canvas()
    lamp(d)
    for k in range(5):
        y = 150 + k * 52
        d.line([(250, y), (70, y)], fill=W, width=26)                 # main beam: straight ahead
    save(img, "highbeam")


def hazard():
    img, d = canvas()
    def tri(r, w):
        pts = [(256 + r * math.sin(a), 280 - r * math.cos(a)) for a in (0, 2 * math.pi / 3, 4 * math.pi / 3)]
        d.line(pts + [pts[0]], fill=W, width=w, joint="curve")
    tri(210, 34)
    tri(95, 28)
    save(img, "hazard")


def arrow(left):
    img, d = canvas()
    pts = [(70, 256), (250, 90), (250, 190), (440, 190), (440, 322), (250, 322), (250, 422)]
    if not left:
        pts = [(S - x, y) for x, y in pts]
    d.polygon(pts, fill=W)
    save(img, "indicator_left" if left else "indicator_right")


def wiper():
    img, d = canvas()
    # windscreen: an arched outline
    d.arc([40, 90, 472, 520], 195, 345, fill=W, width=30)
    d.line([(68, 360), (444, 360)], fill=W, width=30)
    # the wiper: pivot at the bottom, the arm and blade swept up to the left
    d.ellipse([236, 340, 276, 380], fill=W)
    d.line([(256, 360), (140, 190)], fill=W, width=26)
    d.line([(118, 210), (170, 160)], fill=W, width=22)
    # spray
    for x, y in ((330, 210), (370, 260), (300, 270)):
        d.ellipse([x - 14, y - 22, x + 14, y + 14], fill=W)
    save(img, "wiper")


def horn():
    img, d = canvas()
    # air horn: mouthpiece and a flaring trumpet, sound waves out of the bell
    d.rectangle([60, 226, 140, 286], fill=W)
    d.polygon([(140, 236), (300, 160), (300, 352), (140, 276)], fill=W)
    for k, r in enumerate((60, 110, 160)):
        d.arc([300 - r, 256 - r, 300 + r, 256 + r], -45, 45, fill=W, width=26)
    save(img, "horn")


def door():
    img, d = canvas()
    # a bus doorway with two folding leaves and the step
    d.rectangle([130, 60, 382, 440], outline=W, width=28)
    d.line([(256, 74), (256, 426)], fill=W, width=18)
    for x in (193, 319):
        d.rectangle([x - 34, 110, x + 34, 230], outline=W, width=14)     # glass panes
    d.rectangle([90, 440, 422, 470], fill=W)                             # step
    # arrows: opening outwards
    for sgn in (-1, 1):
        x0 = 256 + sgn * 160
        d.polygon([(x0 + sgn * 70, 330), (x0, 290), (x0, 370)], fill=W)
    save(img, "door")


def park_brake():
    img, d = canvas()
    d.ellipse([136, 136, 376, 376], outline=W, width=28)
    for sgn in (-1, 1):                                                  # the arcs either side: "( (P) )"
        box = [256 - 200, 70, 256 + 200, 442]
        d.arc(box, 120 if sgn < 0 else -60, 240 if sgn < 0 else 60, fill=W, width=24)
    f = ImageFont.truetype(LATIN, 200)
    d.text((256, 262), "P", font=f, fill=W, anchor="mm")
    save(img, "parkbrake")


def tow():
    img, d = canvas()
    # tow truck: cab, bed, wheels, the crane boom and hook
    d.rectangle([260, 210, 380, 330], fill=W)                            # cab
    d.polygon([(380, 250), (440, 270), (450, 330), (380, 330)], fill=W)  # bonnet
    d.rectangle([60, 290, 270, 330], fill=W)                             # bed
    for cx in (130, 370):
        d.ellipse([cx - 50, 300, cx + 50, 400], fill=(0, 0, 0, 0), outline=W, width=24)
    d.line([(200, 290), (90, 140)], fill=W, width=26)                    # boom
    d.line([(90, 140), (90, 220)], fill=W, width=12)                     # cable
    d.arc([60, 200, 120, 260], 0, 200, fill=W, width=14)                 # hook
    save(img, "tow")


# ---------------------------------------------------------------- the gearbox (drawn at 800 px, saved at 400 px)
# Slot positions are GearKnobUI's constants (fractions of the gate): manual columns at 15 %, 38.3 %, 61.7 %, 85 % of the
# width, the top and bottom rows 29 % from the edges, the neutral channel across the middle; automatic P R N D down the
# middle from 15 % to 85 %. The gear letters are live labels (the selected one lights up), so none are drawn here: the
# manual labels sit above / below the slot ends, the automatic ones in the indicator strip on the right.
COL = (0.15, 0.3833, 0.6167, 0.85)
ROW = 0.29
AUTO = 0.15


def _plate(size):
    """A leather gear boot on a trim plate: radial shading, leather grain, a chrome rim and a stitched seam."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    px = img.load()
    c = size / 2
    m = 70
    for y in range(size):
        for x in range(size):
            dx = max(m - x, 0, x - (size - 1 - m)); dy = max(m - y, 0, y - (size - 1 - m))
            if dx * dx + dy * dy > m * m: continue
            r = ((x - c) ** 2 + (y - c * 0.8) ** 2) ** 0.5 / (size * 0.72)
            g = int(50 - 28 * min(1.0, r))
            n = ((x * 7919 + y * 104729) % 23) - 11                      # leather grain
            v = max(8, min(70, g + n // 4))
            px[x, y] = (v, v, int(v * 1.05), 255)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([4, 4, size - 5, size - 5], 66, outline=(150, 152, 160, 255), width=8)        # chrome rim
    d.rounded_rectangle([12, 12, size - 13, size - 13], 58, outline=(16, 16, 18, 255), width=3)
    # stitching: short dashes along a rounded rectangle just inside the rim
    inset, rad = 24, 50
    def dash_line(a, b):
        L = ((b[0] - a[0]) ** 2 + (b[1] - a[1]) ** 2) ** 0.5
        k = 0.0
        while k < L - 10:
            t0, t1 = k / L, min(1.0, (k + 11) / L)
            d.line([(a[0] + (b[0] - a[0]) * t0, a[1] + (b[1] - a[1]) * t0), (a[0] + (b[0] - a[0]) * t1, a[1] + (b[1] - a[1]) * t1)], fill=(160, 128, 84, 255), width=3)
            k += 22
    lo, hi = inset, size - 1 - inset
    dash_line((lo + rad, lo), (hi - rad, lo)); dash_line((lo + rad, hi), (hi - rad, hi))
    dash_line((lo, lo + rad), (lo, hi - rad)); dash_line((hi, lo + rad), (hi, hi - rad))
    return img, d


def _slot(d, a, b, w=46):
    """A machined slot from point a to point b (rounded ends, dark inside, a lit lower lip)."""
    d.line([a, b], fill=(4, 4, 5, 255), width=w)
    for p in (a, b): d.ellipse([p[0] - w / 2, p[1] - w / 2, p[0] + w / 2, p[1] + w / 2], fill=(4, 4, 5, 255))
    d.line([(a[0] + 3, a[1] + w / 2 - 4), (b[0] + 3, b[1] + w / 2 - 4)], fill=(60, 60, 66, 255), width=3)


def gear_gate_auto():
    S2 = 800
    img, d = _plate(S2)
    x = S2 / 2
    ys = [S2 * (AUTO + k * (1 - 2 * AUTO) / 3) for k in range(4)]         # P R N D, top to bottom
    _slot(d, (x, ys[0]), (x, ys[3]))
    for y in ys:
        d.line([(x - 170, y), (x - 120, y)], fill=(130, 130, 138, 255), width=7)              # detent marks
    # the recessed indicator strip the P R N D lamps sit in
    d.rounded_rectangle([S2 * 0.68, S2 * 0.06, S2 * 0.92, S2 * 0.94], 28, fill=(8, 8, 10, 255), outline=(70, 72, 78, 255), width=3)
    img.resize((400, 400), Image.LANCZOS).save(os.path.join(OUT, "gear_gate_auto.png"))
    print("   gear_gate_auto")


def gear_gate_manual():
    S2 = 800
    img, d = _plate(S2)
    cols = [S2 * f for f in COL]
    top, mid, bot = S2 * ROW, S2 * 0.5, S2 * (1 - ROW)
    _slot(d, (cols[0], mid), (cols[3], mid))                     # the neutral channel
    _slot(d, (cols[0], top), (cols[0], mid))                     # reverse (top only)
    for x in cols[1:]: _slot(d, (x, top), (x, bot))
    img.resize((400, 400), Image.LANCZOS).save(os.path.join(OUT, "gear_gate_manual.png"))
    print("   gear_gate_manual")


def gear_knob():
    """A leather gear knob seen from above: spherical shading, a highlight, a chrome collar, the shift pattern on top,
    and a soft shadow under it."""
    S2 = 720
    img = Image.new("RGBA", (S2, S2), (0, 0, 0, 0))
    c = S2 / 2; R = S2 * 0.42
    sh = Image.new("L", (S2, S2), 0)
    ImageDraw.Draw(sh).ellipse([c - R + 18, c - R + 30, c + R + 18, c + R + 30], fill=170)
    sh = sh.filter(ImageFilter.GaussianBlur(18))
    shadow = Image.new("RGBA", (S2, S2), (0, 0, 0, 0)); shadow.putalpha(sh)
    img = Image.alpha_composite(img, shadow)
    px = img.load()
    for y in range(S2):
        for x in range(S2):
            dx, dy = (x - c) / R, (y - c) / R
            rr = dx * dx + dy * dy
            if rr > 1: continue
            z = (1 - rr) ** 0.5
            lx, ly, lz = -0.45, -0.55, 0.7                                     # light from the upper left
            diff = max(0.0, dx * lx + dy * ly + z * lz)
            spec = max(0.0, diff) ** 28
            base = 30 + 62 * diff
            v = int(min(255, base + 210 * spec))
            px[x, y] = (v, v, int(min(255, v * 1.03)), 255)
    d = ImageDraw.Draw(img)
    d.ellipse([c - R, c - R, c + R, c + R], outline=(176, 178, 186, 255), width=18)                    # chrome collar
    d.ellipse([c - R + 18, c - R + 18, c + R - 18, c + R - 18], outline=(70, 72, 78, 255), width=4)
    g = (150, 152, 160, 255)                                                  # the shift pattern engraved on top
    xs = [c - 84, c - 28, c + 28, c + 84]
    d.line([(xs[0], c), (xs[3], c)], fill=g, width=8)
    for x in xs: d.line([(x, c - 64), (x, c + 64 if x != xs[0] else c)], fill=g, width=8)
    img.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, "gear_knob.png"))
    print("   gear_knob")


def main():
    low_beam(); high_beam(); hazard(); arrow(True); arrow(False); wiper(); horn(); door(); park_brake(); tow()
    gear_gate_auto(); gear_gate_manual(); gear_knob()


if __name__ == "__main__":
    main()
