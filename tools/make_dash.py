#!/usr/bin/env python3
"""
The bus dashboard, drawn like the real thing (Leyland / Tata instrument clusters): chrome-bezel gauges with white ticks
on black faces, tapered orange needles, a domed centre cap and a glass glare; small fuel and air-pressure gauges; the
multi-information LCD; rocker switches; a leather steering wheel; rubber-and-steel pedals; the spring-brake lever; metal
push buttons. Written to Assets/_Game/Resources/Dash (the HUD loads them with UiKit.DashSprite).

Drawn at twice the size and scaled down (smooth edges). Pure PIL.

    python3 tools/make_dash.py            # everything
    python3 tools/make_dash.py gauges     # one group: gauges, lcd, switches, wheel, pedals, lever, buttons
"""
import math
import os
import random
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageChops

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(PROJECT, "Assets", "_Game", "Resources", "Dash")
BOLD = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")
SEMI = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-SemiBold.ttf")
HALF = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
LIGHT = (-0.45, -0.62, 0.64)          # light from the upper left, towards the viewer (image y points down)


def save(img, name, size):
    os.makedirs(OUT, exist_ok=True)
    img.resize(size, Image.LANCZOS).save(os.path.join(OUT, name + ".png"))
    print("  ", name, size)


def norm(v):
    l = math.sqrt(sum(c * c for c in v)) or 1.0
    return tuple(c / l for c in v)


L = norm(LIGHT)
H = norm((L[0], L[1], L[2] + 1.0))     # Blinn half vector (viewer straight on)


def shade(n, base, diff=1.0, spec=0.0, power=40):
    """Lambert + Blinn on a unit normal; base is an (r, g, b) at full light."""
    d = max(0.0, n[0] * L[0] + n[1] * L[1] + n[2] * L[2])
    s = max(0.0, n[0] * H[0] + n[1] * H[1] + n[2] * H[2]) ** power
    amb = 0.32
    return tuple(int(max(0, min(255, c * (amb + (1 - amb) * d * diff) + 255 * spec * s))) for c in base)


def conic_metal(ang, r01):
    """Brushed chrome: bright and dark bands around the ring (as a polished bezel reflects the room)."""
    v = 0.55 + 0.30 * math.cos(2 * (ang + 0.8)) + 0.12 * math.cos(6 * ang + 0.3) + 0.08 * (0.5 - r01)
    return max(0.05, min(1.0, v))


def ring(px, c, r0, r1, fn):
    """Calls fn(dx, dy, dist, ang) for every pixel between radii r0 and r1; fn returns an RGBA tuple or None."""
    cx, cy = c
    for y in range(int(cy - r1) - 1, int(cy + r1) + 2):
        for x in range(int(cx - r1) - 1, int(cx + r1) + 2):
            dx, dy = x + 0.5 - cx, y + 0.5 - cy
            d = math.hypot(dx, dy)
            if d < r0 - 1 or d > r1 + 1:
                continue
            col = fn(dx, dy, d, math.atan2(dy, dx))
            if col is None:
                continue
            a = 1.0
            if d > r1: a = max(0.0, 1.0 - (d - r1))           # anti-aliased edges
            if d < r0: a = max(0.0, 1.0 - (r0 - d))
            if len(col) == 3: col = col + (255,)
            col = col[:3] + (int(col[3] * a),)
            if col[3] <= 0: continue
            if col[3] < 255:
                old = px[x, y]
                t = col[3] / 255.0
                oa = old[3] / 255.0
                na = t + oa * (1 - t)
                if na <= 0: continue
                px[x, y] = tuple(int((col[i] * t + old[i] * oa * (1 - t)) / na) for i in range(3)) + (int(na * 255),)
            else:
                px[x, y] = col


def font(path, size):
    return ImageFont.truetype(path, size)


# ------------------------------------------------------------------------------------------------ gauges

def bezel(img, c, r_out, r_in):
    """A polished chrome bezel ring with a dark lip inside it."""
    px = img.load()
    width = r_out - r_in

    def f(dx, dy, d, ang):
        t = (d - r_in) / width                                     # 0 inside .. 1 outside
        # a rounded profile: the normal tilts outwards across the ring
        nr = (t - 0.5) * 1.7
        nz = math.sqrt(max(0.0, 1 - min(0.95, nr * nr)))
        n = norm((nr * dx / d, nr * dy / d, nz))
        m = conic_metal(ang, t)
        base = tuple(int(70 + 175 * m) for _ in range(3))
        col = shade(n, base, 0.9, 0.55, 30)
        if t < 0.08 or t > 0.94:                                   # dark seams at both edges
            col = tuple(int(c_ * 0.35) for c_ in col)
        return col
    ring(px, c, r_in, r_out, f)
    # the black lip between bezel and face
    ring(px, c, r_in - 0.035 * r_out, r_in, lambda dx, dy, d, a: (8, 8, 10, 255))


def face(img, c, r, centre=(30, 32, 36), edge=(12, 12, 14)):
    px = img.load()

    def f(dx, dy, d, ang):
        t = (d / r) ** 1.6
        return tuple(int(centre[i] * (1 - t) + edge[i] * t) for i in range(3)) + (255,)
    ring(px, c, 0, r, f)


def polar(c, r, a_deg):
    """Point on the dial: a_deg measured from straight up, counter-clockwise positive (as the needle's z rotation)."""
    a = math.radians(a_deg)
    return (c[0] - r * math.sin(a), c[1] - r * math.cos(a))


def arc_band(d, c, r0, r1, a0, a1, col, steps=160):
    """A filled band between radii r0 and r1 from angle a0 to a1 (degrees, as polar())."""
    pts = [polar(c, r1, a0 + (a1 - a0) * k / steps) for k in range(steps + 1)]
    pts += [polar(c, r0, a1 + (a0 - a1) * k / steps) for k in range(steps + 1)]
    d.polygon(pts, fill=col)


def tick(d, c, r0, r1, a, w, col):
    d.line([polar(c, r0, a), polar(c, r1, a)], fill=col, width=w)


def lcd_window(d, box, radius=18):
    x0, y0, x1, y1 = box
    d.rounded_rectangle([x0 - 6, y0 - 6, x1 + 6, y1 + 6], radius + 6, fill=(54, 56, 62, 255))
    d.rounded_rectangle([x0 - 2, y0 - 2, x1 + 2, y1 + 2], radius + 2, fill=(4, 5, 6, 255))
    d.rounded_rectangle(box, radius, fill=(10, 18, 16, 255))


def big_gauge(name, vmax, major, minor, sub, label, red_from=None, eco=None, numerals=None, lcd=True):
    N = 1024
    c = (N / 2, N / 2)
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    bezel(img, c, 506, 452)
    face(img, c, 436)
    d = ImageDraw.Draw(img)
    sweep = 240.0
    A = lambda v: 120.0 - v / vmax * sweep
    # coloured bands under the ticks
    if red_from is not None: arc_band(d, c, 398, 420, A(red_from), A(vmax), (205, 32, 28, 255))
    if eco is not None: arc_band(d, c, 398, 420, A(eco[0]), A(eco[1]), (46, 170, 84, 255))
    # ticks
    v = 0.0
    while v <= vmax + 1e-6:
        if abs(v / major - round(v / major)) < 1e-6:
            tick(d, c, 362, 424, A(v), 11, (240, 240, 236, 255))
        elif abs(v / minor - round(v / minor)) < 1e-6:
            tick(d, c, 386, 424, A(v), 7, (214, 214, 210, 255))
        else:
            tick(d, c, 402, 424, A(v), 4, (170, 170, 168, 255))
        v += sub
    # numerals
    f = font(BOLD, 92)
    for val in (numerals or [major * k for k in range(int(vmax / major) + 1)]):
        x, y = polar(c, 292, A(val))
        col = (240, 70, 60, 255) if red_from is not None and val > red_from else (240, 240, 236, 255)
        d.text((x, y), str(int(val)), font=f, fill=col, anchor="mm")
    d.text((c[0], c[1] + 132), label, font=font(SEMI, 50), fill=(170, 172, 176, 255), anchor="mm")
    if lcd:
        lcd_window(d, (c[0] - 118, c[1] + 182, c[0] + 118, c[1] + 290))
    save(img, name, (512, 512))


def small_gauge(name, kind):
    """Fuel (E - F) or air pressure (0 - 10 bar) on a 100 degree arc across the top."""
    N = 512
    c = (N / 2, N / 2)
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    bezel(img, c, 252, 222)
    face(img, c, 214)
    d = ImageDraw.Draw(img)
    A = lambda t: 50.0 - 100.0 * t                       # 0 at upper left, 1 at upper right
    if kind == "fuel":
        arc_band(d, c, 160, 176, A(0.0), A(0.12), (205, 32, 28, 255))
        for k in range(9):
            t = k / 8
            tick(d, c, 150 if k % 4 == 0 else 166, 182, A(t), 9 if k % 4 == 0 else 5, (240, 240, 236, 255))
        f = font(BOLD, 64)
        half = font(HALF, 46) if os.path.exists(HALF) else f                # Rajdhani has no "½"
        for t, s, col in ((0.0, "E", (240, 70, 60, 255)), (0.5, "½", (240, 240, 236, 255)), (1.0, "F", (240, 240, 236, 255))):
            x, y = polar(c, 112, A(t)); d.text((x, y), s, font=half if s == "½" else f, fill=col, anchor="mm")
        pump(d, c[0], c[1] + 82, 1.0)
    else:
        arc_band(d, c, 160, 176, A(0.0), A(0.55), (205, 32, 28, 255))
        for k in range(11):
            t = k / 10
            tick(d, c, 150 if k % 5 == 0 else 166, 182, A(t), 9 if k % 5 == 0 else 5, (240, 240, 236, 255))
        f = font(BOLD, 60)
        for t, s in ((0.0, "0"), (0.5, "5"), (1.0, "10")):
            x, y = polar(c, 112, A(t)); d.text((x, y), s, font=f, fill=(240, 240, 236, 255), anchor="mm")
        d.text((c[0], c[1] + 70), "AIR", font=font(BOLD, 58), fill=(200, 202, 206, 255), anchor="mm")
        d.text((c[0], c[1] + 118), "bar", font=font(SEMI, 40), fill=(150, 152, 156, 255), anchor="mm")
    save(img, "gauge_" + kind, (256, 256))


def pump(d, x, y, s):
    """The fuel-pump pictogram."""
    w = (200, 202, 206, 255)
    d.rounded_rectangle([x - 34 * s, y - 40 * s, x + 14 * s, y + 40 * s], 6, fill=w)
    d.rectangle([x - 26 * s, y - 30 * s, x + 6 * s, y - 8 * s], fill=(20, 20, 22, 255))
    d.line([(x + 14 * s, y - 24 * s), (x + 32 * s, y - 10 * s), (x + 32 * s, y + 24 * s)], fill=w, width=int(8 * s))
    d.rectangle([x - 42 * s, y + 40 * s, x + 22 * s, y + 48 * s], fill=w)


def needle(name, length, base_w, tail, size):
    """A tapered needle pointing up; the pivot is at (0.5, tail / total) of the picture."""
    W = 64
    total = length + tail
    img = Image.new("RGBA", (W, total), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    cx = W / 2
    piv = length                                           # y of the pivot (image coordinates)
    body = [(cx - base_w / 2, piv), (cx - 3, 6), (cx + 3, 6), (cx + base_w / 2, piv), (cx + base_w * 0.42, piv + tail), (cx - base_w * 0.42, piv + tail)]
    d.polygon(body, fill=(236, 74, 26, 255))
    # the lit edge and a darker edge (a slightly folded needle)
    d.polygon([(cx, 6), (cx + 3, 6), (cx + base_w / 2, piv), (cx, piv)], fill=(198, 46, 18, 255))
    d.line([(cx - 1, 10), (cx - 1, piv - 10)], fill=(255, 190, 150, 255), width=3)
    d.rectangle([cx - base_w * 0.42, piv + 6, cx + base_w * 0.42, piv + tail], fill=(30, 30, 32, 255))     # black tail
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    save(img, name, size)
    return piv / total


def cap():
    N = 256
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    px = img.load()
    c = (N / 2, N / 2)

    def dome(dx, dy, d, ang):
        r = 96.0
        t = d / r
        nz = math.sqrt(max(0.0, 1 - t * t * 0.85))
        n = norm((dx / r, dy / r, nz))
        return shade(n, (60, 62, 66), 1.0, 0.7, 60)
    ring(px, c, 0, 96, dome)

    def chrome(dx, dy, d, ang):
        t = (d - 96) / 26
        nr = (t - 0.5) * 1.6
        n = norm((nr * dx / d, nr * dy / d, math.sqrt(max(0.05, 1 - min(0.95, nr * nr)))))
        m = conic_metal(ang, t)
        return shade(n, tuple(int(80 + 170 * m) for _ in range(3)), 0.9, 0.6, 30)
    ring(px, c, 96, 122, chrome)
    save(img, "gauge_cap", (64, 64))


def glass(name, n_out):
    """Glare on the gauge glass: a soft highlight across the upper left, a dark rim shadow."""
    N = 1024
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    hl = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(hl)
    d.ellipse([90, 40, 760, 560], fill=70)
    d.ellipse([200, 260, 980, 980], fill=0)                 # carve it into a crescent
    hl = hl.filter(ImageFilter.GaussianBlur(40))
    mask = Image.new("L", (N, N), 0)
    ImageDraw.Draw(mask).ellipse([60, 60, N - 60, N - 60], fill=255)
    hl = ImageChops.multiply(hl, mask)
    white = Image.new("RGBA", (N, N), (255, 255, 255, 0))
    white.putalpha(hl)
    # rim shadow inside the bezel
    sh = Image.new("L", (N, N), 0)
    ds = ImageDraw.Draw(sh)
    ds.ellipse([66, 66, N - 66, N - 66], fill=110)
    ds.ellipse([96, 96, N - 96, N - 96], fill=0)
    sh = sh.filter(ImageFilter.GaussianBlur(14))
    sh = ImageChops.multiply(sh, mask)
    black = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    black.putalpha(sh)
    img = Image.alpha_composite(black, white)
    save(img, name, (n_out, n_out))


def gauges():
    big_gauge("gauge_speed", 120, 20, 10, 5, "km/h", red_from=80)
    big_gauge("gauge_rpm", 30, 5, 1, 1, "x100 r/min", red_from=25, eco=(11, 18))
    small_gauge("gauge_fuel", "fuel")
    small_gauge("gauge_air", "air")
    print("   needle pivot", needle("needle", 420, 30, 90, (32, 255)))
    print("   needle_small pivot", needle("needle_small", 190, 24, 50, (32, 120)))
    cap()
    glass("gauge_glass", 512)


# ------------------------------------------------------------------------------------------------ LCD and panel

def lcd():
    W, Hh = 720, 260
    img = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, W - 1, Hh - 1], 34, fill=(60, 62, 68, 255))           # chrome-grey bezel
    d.rounded_rectangle([5, 5, W - 6, Hh - 6], 30, fill=(18, 19, 22, 255))
    d.rounded_rectangle([18, 18, W - 19, Hh - 19], 20, fill=(6, 12, 14, 255))         # the screen
    px = img.load()
    for y in range(20, Hh - 20):                                                     # faint scan lines, a cool tint
        for x in range(20, W - 20):
            r, g, b, a = px[x, y]
            if a == 0: continue
            k = 1.0 + 0.6 * (1 - y / Hh)
            if y % 4 == 0: k *= 0.82
            px[x, y] = (int(r * k), int(g * k + 3), int(b * k + 5), a)
    glare = Image.new("L", (W, Hh), 0)
    ImageDraw.Draw(glare).polygon([(18, 18), (W * 0.55, 18), (W * 0.35, Hh * 0.5), (18, Hh * 0.62)], fill=26)
    glare = glare.filter(ImageFilter.GaussianBlur(10))
    wl = Image.new("RGBA", (W, Hh), (255, 255, 255, 0)); wl.putalpha(glare)
    img = Image.alpha_composite(img, wl)
    save(img, "lcd", (360, 130))


def panel():
    """The instrument binnacle: dark textured plastic, a hood over each dial, a lit top edge."""
    W, Hh = 2200, 620
    img = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    m = Image.new("L", (W, Hh), 0)
    d = ImageDraw.Draw(m)
    # body: a low wide shape with two hoods (over the speedometer and the tachometer) and a lower middle
    d.rounded_rectangle([0, 150, W, Hh + 80], 90, fill=255)
    for cx in (W * 0.5 - 680, W * 0.5 + 680):
        d.ellipse([cx - 330, 0, cx + 330, 660], fill=255)
    d.rounded_rectangle([W * 0.5 - 420, 90, W * 0.5 + 420, Hh + 80], 120, fill=255)
    m = m.filter(ImageFilter.GaussianBlur(2))
    rnd = random.Random(7)
    tex = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    px = tex.load()
    mp = m.load()
    for y in range(Hh):
        for x in range(W):
            a = mp[x, y]
            if a == 0: continue
            g = int(30 + 10 * (1 - y / Hh) + rnd.randint(-3, 3))                     # grain
            px[x, y] = (g, g, int(g * 1.06), a)
    # a lit rim: the mask's top edge, blurred into a soft highlight
    edge = ImageChops.subtract(m, m.transform((W, Hh), Image.AFFINE, (1, 0, 0, 0, 1, -10)))
    edge = edge.filter(ImageFilter.GaussianBlur(5))
    hl = Image.new("RGBA", (W, Hh), (190, 192, 200, 0)); hl.putalpha(edge.point(lambda v: int(v * 0.55)))
    tex = Image.alpha_composite(tex, hl)
    save(tex, "dash_panel", (1100, 310))


def console():
    """The switch console between the dials: dark textured plastic, a lit top edge, a bevel and four screws."""
    W, Hh = 760, 624
    rnd = random.Random(5)
    img = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    m = Image.new("L", (W, Hh), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, W - 1, Hh + 60], 64, fill=255)
    px = img.load(); mp = m.load()
    for y in range(Hh):
        for x in range(W):
            a = mp[x, y]
            if a == 0: continue
            g = int(36 + 12 * (1 - y / Hh) + rnd.randint(-3, 3))
            e = min(x, W - 1 - x, y)
            if e < 10: g += int((10 - e) * 3.2)                     # bevel catching the light
            elif e < 18: g -= int((18 - e) * 1.4)                   # and its shadow just inside
            px[x, y] = (g, g, int(g * 1.06), a)
    d = ImageDraw.Draw(img)
    for sx, sy in ((34, 34), (W - 35, 34), (34, Hh - 30), (W - 35, Hh - 30)):
        d.ellipse([sx - 9, sy - 9, sx + 9, sy + 9], fill=(92, 94, 100, 255), outline=(20, 20, 22, 255), width=2)
        d.line([(sx - 6, sy), (sx + 6, sy)], fill=(30, 30, 33, 255), width=3)
    save(img, "console", (380, 312))


# ------------------------------------------------------------------------------------------------ switches and buttons

def rocker(on):
    W, Hh = 180, 250
    img = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, W - 1, Hh - 1], 26, fill=(70, 72, 78, 255))           # bezel
    d.rounded_rectangle([4, 4, W - 5, Hh - 5], 23, fill=(26, 27, 30, 255))
    d.rounded_rectangle([14, 14, W - 15, Hh - 15], 16, fill=(6, 6, 7, 255))          # well
    # the paddle: pressed at the bottom when on (top tilts towards the light), at the top when off
    paddle = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    pp = paddle.load()
    x0, x1, y0, y1 = 20, W - 21, 20, Hh - 21
    for y in range(y0, y1 + 1):
        t = (y - y0) / (y1 - y0)
        slope = (0.5 - t) if not on else (t - 0.5)          # how much this part faces up
        g = 34 + 46 * max(0.0, slope * 2) + 10 * (1 - abs(t - 0.5) * 2)
        if (not on and t > 0.5) or (on and t < 0.5): g *= 0.62
        for x in range(x0, x1 + 1):
            e = min(x - x0, x1 - x, y - y0, y1 - y)
            k = 1.0 if e > 6 else 0.75 + 0.04 * e
            pp[x, y] = (int(g * k), int(g * k), int(g * k * 1.05), 255)
    mask = Image.new("L", (W, Hh), 0)
    ImageDraw.Draw(mask).rounded_rectangle([x0, y0, x1, y1], 12, fill=255)
    img.paste(paddle, (0, 0), mask)
    d = ImageDraw.Draw(img)
    # the seam across the middle and the indicator window near the top
    d.line([(x0 + 6, Hh / 2), (x1 - 6, Hh / 2)], fill=(10, 10, 11, 255), width=3)
    d.rounded_rectangle([W / 2 - 34, 34, W / 2 + 34, 48], 6, fill=(16, 16, 18, 255))
    save(img, "rocker_on" if on else "rocker_off", (90, 125))


def button(name, lit):
    N = 512
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    px = img.load()
    c = (N / 2, N / 2)

    def chrome(dx, dy, d, ang):
        t = (d - 206) / 44
        nr = (t - 0.5) * 1.7
        n = norm((nr * dx / d, nr * dy / d, math.sqrt(max(0.05, 1 - min(0.95, nr * nr)))))
        return shade(n, tuple(int(70 + 175 * conic_metal(ang, t)) for _ in range(3)), 0.9, 0.55, 30)
    ring(px, c, 206, 250, chrome)
    if lit:
        ring(px, c, 192, 206, lambda dx, dy, d, a: (255, 160, 40, 255))
    else:
        ring(px, c, 192, 206, lambda dx, dy, d, a: (10, 10, 12, 255))

    def capf(dx, dy, d, ang):
        r = 192.0
        t = d / r
        n = norm((dx / r * 0.55, dy / r * 0.55, math.sqrt(max(0.0, 1 - 0.3 * t * t))))
        return shade(n, (44, 46, 50), 1.0, 0.45, 50)
    ring(px, c, 0, 192, capf)
    if lit:
        glow = Image.new("L", (N, N), 0)
        ImageDraw.Draw(glow).ellipse([40, 40, N - 40, N - 40], outline=200, width=26)
        glow = glow.filter(ImageFilter.GaussianBlur(14))
        g = Image.new("RGBA", (N, N), (255, 150, 30, 0)); g.putalpha(glow)
        img = Image.alpha_composite(g, img)
    save(img, name, (160, 160))


def switches():
    rocker(False); rocker(True)
    button("button", False); button("button_lit", True)


# ------------------------------------------------------------------------------------------------ steering wheel

def wheel():
    N = 1024
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    c = (N / 2, N / 2)
    R_out, R_in = 478.0, 410.0
    rm, rh = (R_out + R_in) / 2, (R_out - R_in) / 2
    # drop shadow
    sh = Image.new("L", (N, N), 0)
    ds = ImageDraw.Draw(sh)
    ds.ellipse([c[0] - R_out + 14, c[1] - R_out + 22, c[0] + R_out + 14, c[1] + R_out + 22], outline=150, width=int(R_out - R_in))
    ds.ellipse([c[0] - 160 + 14, c[1] - 160 + 22, c[0] + 160 + 14, c[1] + 160 + 22], fill=150)
    sh = sh.filter(ImageFilter.GaussianBlur(16))
    shadow = Image.new("RGBA", (N, N), (0, 0, 0, 0)); shadow.putalpha(sh)
    save(shadow, "steering_shadow", (256, 256))                # its own picture: it stays put while the wheel turns

    # spokes: left, right and bottom, satin dark plastic over a steel core
    sp = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    spd = ImageDraw.Draw(sp)
    for ang in (180, 0, 270):
        a = math.radians(ang)
        ux, uy = math.cos(a), -math.sin(a)
        vx, vy = -uy, ux
        def P(r, w): return (c[0] + ux * r + vx * w, c[1] + uy * r + vy * w)
        spd.polygon([P(120, -78), P(R_in + 10, -46), P(R_in + 10, 46), P(120, 78)], fill=(58, 60, 64, 255))
        spd.polygon([P(120, -78), P(R_in + 10, -46), P(R_in + 10, -30), P(120, -56)], fill=(92, 94, 100, 255))   # lit edge
        spd.line([P(150, 0), P(R_in - 10, 0)], fill=(36, 37, 40, 255), width=8)                                  # groove
    img = Image.alpha_composite(img, sp)

    px = img.load()
    rnd = random.Random(3)

    def rim(dx, dy, d, ang):
        t = (d - rm) / rh                                  # -1 inner .. 1 outer edge of the rim's cross-section
        t = max(-0.999, min(0.999, t))
        # finger grips on the inner side at ten and two o'clock
        deg = (math.degrees(-ang) + 360) % 360           # 90 = top (image y points down)
        grip = (110 < deg < 160 or 20 < deg < 70) and t < -0.1
        tt = t + (0.18 * math.sin(deg * math.radians(1) * 90) if grip else 0.0)
        nz = math.sqrt(max(0.0, 1 - tt * tt))
        n = norm((tt * dx / d, tt * dy / d, nz))
        base = (40, 40, 43)
        if abs(deg - 90) < 2.6: base = (255, 132, 20)    # the top marker
        col = shade(n, base, 1.0, 0.35, 24)
        g = rnd.randint(-3, 3)
        col = tuple(max(0, min(255, v + g)) for v in col)
        # stitching along the inner side
        if -0.62 < t < -0.5 and int(deg * 3) % 2 == 0:
            col = (118, 118, 122)
        return col
    ring(px, c, R_in, R_out, rim)

    def hub(dx, dy, d, ang):
        r = 150.0
        t = d / r
        n = norm((dx / r * 0.6, dy / r * 0.6, math.sqrt(max(0.0, 1 - 0.36 * t * t))))
        return shade(n, (46, 47, 51), 1.0, 0.4, 40)
    ring(px, c, 0, 150, hub)

    def chrome(dx, dy, d, ang):
        t = (d - 150) / 18
        nr = (t - 0.5) * 1.6
        n = norm((nr * dx / d, nr * dy / d, math.sqrt(max(0.05, 1 - min(0.95, nr * nr)))))
        return shade(n, tuple(int(80 + 170 * conic_metal(ang, t)) for _ in range(3)), 0.9, 0.6, 30)
    ring(px, c, 150, 168, chrome)
    # the pad's texture: a subtle embossed ring
    dd = ImageDraw.Draw(img)
    dd.ellipse([c[0] - 92, c[1] - 92, c[0] + 92, c[1] + 92], outline=(34, 35, 38, 255), width=4)
    save(img, "steering_wheel", (512, 512))


# ------------------------------------------------------------------------------------------------ pedals

def _poly_mask(size, pts):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    return m


def _vgrad(size, top, bottom):
    """A vertical gradient image (RGBA) from colour top to colour bottom."""
    W, H = size
    g = Image.new("RGBA", size)
    gp = g.load()
    for y in range(H):
        t = y / max(1, H - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,)
        for x in range(W):
            gp[x, y] = c
    return g


def _lerp(a, b, t):
    return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)


def pedal_art(kind, W, H, press):
    """A bus pedal as the driver sees it, in perspective: 'gas' a floor-hinged organ pedal (tall, narrower at the top,
    diamond-ribbed rubber in a steel rim, a chrome hinge barrel at the floor); 'brake' a wide pad on a steel lever arm
    coming down from the floor-board (horizontal ribs). press 0 = up, 1 = pushed down: the pad tilts away (shorter,
    narrower at the far edge) and falls into shadow."""
    S = 2                                   # drawn at twice the size, then scaled down: smooth edges
    W2, H2 = W * S, H * S
    img = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
    if kind == "gas":
        y1 = H2 * 0.88                                    # the hinge line (near edge, at the floor)
        y0 = H2 * (0.05 + 0.20 * press)                   # the far (top) edge comes down as it tilts away
        top_in, bot_in = W2 * (0.14 + 0.07 * press), W2 * 0.06
    else:
        y1 = H2 * 0.95
        y0 = H2 * (0.30 + 0.12 * press)
        top_in, bot_in = W2 * (0.07 + 0.05 * press), W2 * 0.03
    outer = [(top_in, y0), (W2 - top_in, y0), (W2 - bot_in, y1), (bot_in, y1)]
    # the brake's lever arm, from the top of the picture down to the pad
    if kind == "brake":
        aw = W2 * 0.11
        arm = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
        ad = ImageDraw.Draw(arm)
        for i in range(int(aw)):
            t = i / aw
            g = int(95 + 110 * math.sin(math.pi * t) ** 0.6)
            ad.line([(W2 / 2 - aw / 2 + i, 0), (W2 / 2 - aw / 2 + i, y0 + 6)], fill=(g, g, int(g * 1.04), 255))
        img.alpha_composite(arm)
    # drop shadow under the pad
    sh = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
    ImageDraw.Draw(sh).polygon([(x + 10, y + 16) for x, y in outer], fill=(0, 0, 0, 150))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(14)))
    # the steel rim: brushed, lit from above
    rim = _vgrad((W2, H2), (205, 208, 214), (112, 114, 120))
    rp = rim.load()
    rnd = random.Random(5)
    for y in range(0, H2, 2):
        n = rnd.randint(-10, 10)
        for x in range(W2):
            r_, g_, b_, a_ = rp[x, y]
            rp[x, y] = (max(0, min(255, r_ + n)), max(0, min(255, g_ + n)), max(0, min(255, b_ + n)), 255)
    img.paste(rim, (0, 0), _poly_mask((W2, H2), outer))
    d = ImageDraw.Draw(img)
    d.line([outer[0], outer[1]], fill=(245, 247, 250, 255), width=5)          # the lit far edge
    d.line([outer[3], outer[2]], fill=(70, 72, 78, 255), width=4)
    # the rubber pad inside the rim
    rt = 0.075 * min(W2, H2)
    inner = [(outer[0][0] + rt, outer[0][1] + rt * 0.8), (outer[1][0] - rt, outer[1][1] + rt * 0.8),
             (outer[2][0] - rt, outer[2][1] - rt), (outer[3][0] + rt, outer[3][1] - rt)]
    rub = _vgrad((W2, H2), (40, 41, 44), (16, 16, 18))
    ribs = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
    rd = ImageDraw.Draw(ribs)
    if kind == "gas":
        # diamond ribbing: diagonal ridges both ways, each with a lit upper side
        step = int(W2 * 0.16)
        for k in range(-H2, W2 + H2, step):
            rd.line([(k, 0), (k + H2, H2)], fill=(58, 60, 64, 255), width=6)
            rd.line([(k + 3, 0), (k + 3 + H2, H2)], fill=(92, 95, 101, 255), width=2)
            rd.line([(k, H2), (k + H2, 0)], fill=(54, 56, 60, 255), width=6)
    else:
        # horizontal ribs across the pad, following its perspective
        n = 9
        for i in range(1, n):
            t = i / n
            a = _lerp(inner[0], inner[3], t); b = _lerp(inner[1], inner[2], t)
            rd.line([(a[0] + 6, a[1]), (b[0] - 6, b[1])], fill=(60, 62, 66, 255), width=int(10 - 4 * (1 - t)))
            rd.line([(a[0] + 8, a[1] - 3), (b[0] - 8, b[1] - 3)], fill=(102, 105, 111, 255), width=2)
    rub.alpha_composite(ribs)
    img.paste(rub, (0, 0), _poly_mask((W2, H2), inner))
    # the gas pedal's hinge barrel at the floor
    if kind == "gas":
        hy = y1 - H2 * 0.015
        hh = H2 * 0.07
        bar = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
        bd = ImageDraw.Draw(bar)
        for i in range(int(hh)):
            t = i / hh
            g = int(110 + 120 * math.sin(math.pi * t) ** 0.5)
            bd.line([(bot_in + 4, hy - hh / 2 + i), (W2 - bot_in - 4, hy - hh / 2 + i)], fill=(g, g, int(g * 1.05), 255))
        img.alpha_composite(bar)
    # pressed down: in the shadow of the dashboard
    if press > 0:
        dark = Image.new("RGBA", (W2, H2), (0, 0, 0, int(95 * press)))
        img = Image.composite(Image.alpha_composite(img, dark), img, img.split()[3])
    return img


def pedals():
    for kind, name, (W, H), out in (("gas", "pedal_gas", (300, 600), (150, 300)), ("brake", "pedal_brake", (400, 380), (200, 190))):
        save(pedal_art(kind, W, H, 0.0), name, out)
        save(pedal_art(kind, W, H, 1.0), name + "_down", out)


# ------------------------------------------------------------------------------------------------ spring-brake lever

def lever():
    W, Hh = 168, 400
    img = Image.new("RGBA", (W, Hh), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, W - 1, Hh - 1], 30, fill=(66, 68, 74, 255))
    d.rounded_rectangle([5, 5, W - 6, Hh - 6], 26, fill=(30, 31, 35, 255))
    d.rounded_rectangle([W / 2 - 12, 40, W / 2 + 12, Hh - 40], 12, fill=(4, 4, 5, 255))           # the slot
    f = font(BOLD, 34)
    d.text((W / 2, 22), "RUN", font=f, fill=(150, 210, 150, 255), anchor="mm")
    d.text((W / 2, Hh - 20), "PARK", font=f, fill=(240, 90, 70, 255), anchor="mm")
    save(img, "lever_plate", (84, 200))
    # the knob: a red T-handle seen from the front, rounded and lit from above
    W2, H2 = 152, 124
    k = Image.new("RGBA", (W2, H2), (0, 0, 0, 0))
    kp = k.load()
    for y in range(H2):
        for x in range(W2):
            ex = (x - W2 / 2) / (W2 / 2 - 4); ey = (y - H2 / 2) / (H2 / 2 - 6)
            rr = ex ** 4 + ey ** 2
            if rr > 1: continue
            nz = math.sqrt(max(0.0, 1 - min(1.0, ey * ey)))
            n = norm((ex * 0.3, ey, nz))
            col = shade(n, (210, 36, 28), 1.0, 0.5, 30)
            kp[x, y] = col + (255,)
    kd = ImageDraw.Draw(k)
    for gx in range(30, W2 - 26, 16):
        kd.line([(gx, 30), (gx, H2 - 30)], fill=(150, 20, 16, 255), width=3)                          # grip lines
    save(k, "lever_knob", (76, 62))


# ------------------------------------------------------------------------------------------------

GROUPS = {"gauges": gauges, "lcd": lambda: (lcd(), console()), "switches": switches, "wheel": wheel, "pedals": pedals, "lever": lever}

if __name__ == "__main__":
    names = sys.argv[1:] or list(GROUPS)
    for n in names:
        GROUPS[n]()
