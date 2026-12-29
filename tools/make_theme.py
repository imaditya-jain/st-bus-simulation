#!/usr/bin/env python3
"""
The menu and HUD theme: a 2027 open-world look (big italic type, sunset gradients, dark glass) with a Maharashtrian touch
(the Paithani sari's gold zari border, saffron and kumkum, rangoli, Marathi lettering). Written to
Assets/_Game/Resources/UI (UiKit.ThemeSprite) and Assets/_Game/Resources/Marathi (UiKit.Devanagari).

Unity's built-in text cannot shape Devanagari (conjuncts, the i-matra before its consonant), so every Marathi string the
UI shows is drawn here with HarfBuzz shaping (PIL + raqm, Noto Sans Devanagari Bold, SIL OFL) into its own picture. The
strings are collected from the C# sources (UiKit.Devanagari("...") calls; at present none: the user wants no Marathi on
the entry screen or in the menus, so Marathi stays in the voice announcements and the roadside boards); a picture's
name is "mr_" + the FNV-1a hash of the string's UTF-8 bytes, the same hash UiKit uses to find it.

    python3 tools/make_theme.py
"""
import math
import os
import random
import re
import glob
from PIL import Image, ImageDraw, ImageFilter, ImageFont, features

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UI = os.path.join(PROJECT, "Assets", "_Game", "Resources", "UI")
MR = os.path.join(PROJECT, "Assets", "_Game", "Resources", "Marathi")
BOLD = os.path.join(PROJECT, "Assets/_Game/Resources/Fonts/Rajdhani-Bold.ttf")
DEVA = "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf"

SAFFRON = (255, 138, 0)
KUMKUM = (224, 17, 95)
VIOLET = (123, 44, 191)
GOLD = (222, 176, 72)
MAROON = (96, 10, 34)
PEACOCK = (0, 110, 110)


def save(img, folder, name):
    os.makedirs(folder, exist_ok=True)
    img.save(os.path.join(folder, name + ".png"))
    print("  ", name, img.size)


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def sunset(t):
    """Saffron -> kumkum -> violet."""
    return lerp(SAFFRON, KUMKUM, t * 2) if t < 0.5 else lerp(KUMKUM, VIOLET, (t - 0.5) * 2)


def gradient_h(w, h, fn):
    img = Image.new("RGBA", (w, h))
    px = img.load()
    for x in range(w):
        c = fn(x / (w - 1)) + (255,)
        for y in range(h):
            px[x, y] = c
    return img


# ------------------------------------------------------------------------------------------------ Marathi lettering

def fnv1a(s):
    h = 0x811C9DC5
    for b in s.encode("utf-8"):
        h ^= b
        h = (h * 0x01000193) & 0xFFFFFFFF
    return h


def marathi(text, size=72):
    """White lettering with a soft dark edge (tinted in the game), shaped by HarfBuzz."""
    f = ImageFont.truetype(DEVA, size, layout_engine=ImageFont.Layout.RAQM)
    box = f.getbbox(text, language="mr")
    w, h = box[2] - box[0] + 24, box[3] - box[1] + 24
    img = Image.new("RGBA", (w, h), (255, 255, 255, 0))
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).text((12 - box[0], 12 - box[1]), text, font=f, fill=255, language="mr")
    edge = mask.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(2))
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out.putalpha(edge.point(lambda v: int(v * 0.55)))
    white = Image.new("RGBA", (w, h), (255, 255, 255, 0)); white.putalpha(mask)
    return Image.alpha_composite(out, white)


def collect_strings():
    pats = [re.compile(r'UiKit\.Devanagari\([^"]*"([^"]+)"')]
    found = set()
    for path in glob.glob(os.path.join(PROJECT, "Assets/_Game/Scripts/**/*.cs"), recursive=True):
        src = open(path, encoding="utf-8").read()
        for p in pats:
            for m in p.finditer(src):
                s = m.group(1)
                if re.search("[ऀ-ॿ]", s): found.add(s)
    return sorted(found)


def lettering():
    if not features.check("raqm"):
        raise SystemExit("PIL was built without raqm: Devanagari cannot be shaped")
    os.makedirs(MR, exist_ok=True)
    keep = set()
    for s in collect_strings():
        name = "mr_%08x" % fnv1a(s)
        keep.add(name + ".png")
        save(marathi(s), MR, name)
    for old in os.listdir(MR):                          # pictures of strings no longer used
        if old.endswith(".png") and old not in keep:
            os.remove(os.path.join(MR, old))
            meta = os.path.join(MR, old + ".meta")
            if os.path.exists(meta): os.remove(meta)


# ------------------------------------------------------------------------------------------------ logo

def logo():
    W, H = 1800, 640
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    f = ImageFont.truetype(BOLD, 330)
    text = "ST BUS SIM"
    # the letters, slanted forward like a racing title
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).text((W / 2, 205), text, font=f, fill=255, anchor="mm")
    shear = 0.22
    mask = mask.transform((W, H), Image.AFFINE, (1, shear, -shear * 205, 0, 1, 0), resample=Image.BICUBIC)
    # a thick white outline, a long soft shadow, the sunset fill with a light top half
    outline = mask.filter(ImageFilter.MaxFilter(17))
    shadow = outline.filter(ImageFilter.GaussianBlur(18)).transform((W, H), Image.AFFINE, (1, 0, -10, 0, 1, -16))
    sh = Image.new("RGBA", (W, H), (20, 0, 20, 0)); sh.putalpha(shadow.point(lambda v: int(v * 0.75)))
    ol = Image.new("RGBA", (W, H), (255, 246, 232, 0)); ol.putalpha(outline)
    fill = gradient_h(W, H, lambda t: sunset(min(1.0, max(0.0, (t - 0.12) / 0.76))))
    fp = fill.load()
    for y in range(H):                                   # a sheen across the top of the letters
        k = 1.0 + 0.32 * max(0.0, 1 - abs(y - 140) / 70.0)
        for x in range(W):
            r, g, b, a = fp[x, y]
            fp[x, y] = (min(255, int(r * k)), min(255, int(g * k)), min(255, int(b * k)), 255)
    fill.putalpha(mask)
    out = Image.alpha_composite(sh, ol)
    out = Image.alpha_composite(out, fill)
    save(out.crop((0, 0, W, 430)), UI, "logo")                 # (English only: no Marathi on the entry screen or menus)


# ------------------------------------------------------------------------------------------------ patterns

def paithani():
    """The Paithani border: gold zari 'narali' (coconut) triangles and a peacock-green line on maroon silk, tileable."""
    P, H = 64, 48                                         # one repeat is 64 px wide
    S = 4
    img = Image.new("RGBA", (P * S * 4, H * S), MAROON + (255,))
    d = ImageDraw.Draw(img)
    W = img.width
    d.rectangle([0, 0, W, 5 * S], fill=GOLD + (255,))                       # zari edges
    d.rectangle([0, H * S - 5 * S, W, H * S], fill=GOLD + (255,))
    d.rectangle([0, 8 * S, W, 10 * S], fill=PEACOCK + (255,))
    d.rectangle([0, H * S - 10 * S, W, H * S - 8 * S], fill=PEACOCK + (255,))
    for k in range(4 * 2):                                                     # narali triangles, alternating
        x0 = k * P * S / 2
        up = k % 2 == 0
        top, bot = 13 * S, H * S - 13 * S
        if up: d.polygon([(x0 + 4 * S, bot), (x0 + P * S / 2 - 4 * S, bot), (x0 + P * S / 4, top)], fill=GOLD + (255,))
        else:  d.polygon([(x0 + 4 * S, top), (x0 + P * S / 2 - 4 * S, top), (x0 + P * S / 4, bot)], fill=(176, 128, 40, 255))
        cx = x0 + P * S / 4
        d.ellipse([cx - 2.2 * S, H * S / 2 - 2.2 * S, cx + 2.2 * S, H * S / 2 + 2.2 * S], fill=KUMKUM + (255,))
    img = img.resize((P * 4, H), Image.LANCZOS)
    save(img, UI, "tile_paithani")


def rangoli():
    """A rangoli: rings of petals and dots in saffron, white and kumkum (a decoration at low opacity)."""
    N = 1024
    S = 2
    img = Image.new("RGBA", (N * S, N * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    c = N * S / 2
    def petal_ring(n, r, length, width, col, rot=0.0):
        for k in range(n):
            a = rot + k * 2 * math.pi / n
            pts = []
            for t in range(13):
                u = t / 12
                w = math.sin(math.pi * u) * width
                along = r + u * length
                pts.append((c + math.cos(a) * along - math.sin(a) * w, c + math.sin(a) * along + math.cos(a) * w))
            for t in range(12, -1, -1):
                u = t / 12
                w = -math.sin(math.pi * u) * width
                along = r + u * length
                pts.append((c + math.cos(a) * along - math.sin(a) * w, c + math.sin(a) * along + math.cos(a) * w))
            d.polygon(pts, fill=col)
    def dots(n, r, size, col, rot=0.0):
        for k in range(n):
            a = rot + k * 2 * math.pi / n
            x, y = c + math.cos(a) * r, c + math.sin(a) * r
            d.ellipse([x - size, y - size, x + size, y + size], fill=col)
    petal_ring(16, 300 * S, 180 * S, 34 * S, SAFFRON + (255,))
    petal_ring(16, 330 * S, 120 * S, 16 * S, (255, 236, 200, 255), math.pi / 16)
    dots(48, 500 * S, 9 * S, (255, 255, 255, 255))
    petal_ring(8, 120 * S, 160 * S, 40 * S, KUMKUM + (255,))
    petal_ring(8, 140 * S, 110 * S, 18 * S, GOLD + (255,), math.pi / 8)
    dots(24, 100 * S, 8 * S, (255, 255, 255, 255))
    d.ellipse([c - 60 * S, c - 60 * S, c + 60 * S, c + 60 * S], fill=SAFFRON + (255,))
    d.ellipse([c - 30 * S, c - 30 * S, c + 30 * S, c + 30 * S], fill=(255, 255, 255, 255))
    img = img.resize((512, 512), Image.LANCZOS)
    save(img, UI, "rangoli")


def gradients():
    save(gradient_h(512, 8, sunset), UI, "grad_sunset")
    # vertical: transparent at the top, dark at the bottom (text over the 3D backdrop stays readable)
    v = Image.new("RGBA", (8, 256))
    for y in range(256):
        a = int(235 * (y / 255) ** 1.6)
        for x in range(8): v.putpixel((x, y), (6, 4, 12, a))
    save(v, UI, "fade_bottom")
    hz = Image.new("RGBA", (256, 8))
    for x in range(256):
        a = int(220 * (1 - x / 255) ** 1.4)
        for y in range(8): hz.putpixel((x, y), (6, 4, 12, a))
    save(hz, UI, "fade_left")


if __name__ == "__main__":
    lettering()
    logo()
    paithani()
    rangoli()
    gradients()
