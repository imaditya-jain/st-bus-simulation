#!/usr/bin/env python3
"""
Weathers the town's drawn wall pictures with a real plaster photograph (Poly Haven, CC0), baked into the textures so the
phone pays nothing for it (user, 2026-12-17: "not a single thing feels real"; the flat vector-drawn walls read as toys):
  plaster   the photo's light-and-shade (its luminance, centred on 1) multiplied over the paint: the trowel marks, patches
            and pores of a real rendered wall
  tone      a large, soft variation of the paint (sun-faded and monsoon-darkened areas)
  streaks   faint vertical rain streaks from the top of each tile
Glass (bluish, dark panes) gets a quarter of it. The drawn originals are kept once in Staging/walls_clean and every run
starts from them (idempotent). Usage:
    python3 tools/weather_walls.py [plaster.jpg]      (default Staging/polyhaven_walls/plastered_wall_diff_1k.jpg)
"""
import os, random, shutil, sys
from PIL import Image, ImageChops, ImageFilter, ImageStat

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "Assets", "_Game", "Art", "Town")
CLEAN = os.path.join(ROOT, "Staging", "walls_clean")
PLASTER = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "Staging", "polyhaven_walls", "plastered_wall_diff_1k.jpg")


def detail_map(size, tile_px, strength, seed):
    """The plaster's luminance as a multiplier around 1.0, tiled every tile_px pixels over an image of `size`."""
    src = Image.open(PLASTER).convert("L")
    src = src.resize((tile_px, tile_px), Image.LANCZOS).filter(ImageFilter.GaussianBlur(1.6))
    mean = ImageStat.Stat(src).mean[0]
    std = max(1.0, ImageStat.Stat(src).stddev[0])
    lut = [max(0, min(255, int(128 + (v - mean) / std * 128 * strength))) for v in range(256)]
    src = src.point(lut)
    w, h = size
    out = Image.new("L", size)
    rnd = random.Random(seed)
    ox, oy = rnd.randrange(tile_px), rnd.randrange(tile_px)
    for y in range(-oy, h, tile_px):
        for x in range(-ox, w, tile_px):
            out.paste(src, (x, y))
    return out


def tone_map(size, seed, amount):
    """A large soft variation (fade and damp), as a multiplier image around 128."""
    w, h = size
    rnd = random.Random(seed)
    small = Image.new("L", (max(2, w // 28), max(2, h // 28)))
    small.putdata([max(0, min(255, int(128 + rnd.uniform(-1, 1) * 128 * amount))) for _ in range(small.size[0] * small.size[1])])
    return small.resize(size, Image.BICUBIC).filter(ImageFilter.GaussianBlur(max(2, w // 90)))


def streak_map(size, tile_h, seed, amount):
    """Faint vertical rain streaks, darker at the top of each tile row and fading down."""
    w, h = size
    rnd = random.Random(seed)
    img = Image.new("L", size, 128)
    px = img.load()
    for _ in range(int(w / 6)):
        x0 = rnd.randrange(w); width = rnd.randint(1, 4); dark = rnd.uniform(0.3, 1.0) * amount
        row0 = rnd.randrange(0, h, tile_h) if tile_h < h else 0
        length = int(tile_h * rnd.uniform(0.2, 0.7))
        for y in range(row0, min(h, row0 + length)):
            f = 1 - (y - row0) / max(1, length)
            for x in range(x0, min(w, x0 + width)):
                px[x, y] = max(0, int(128 - 128 * dark * f))
    return img.filter(ImageFilter.GaussianBlur(1.2))


def multiply_centered(base, mult_l, glass_mask):
    """base * (mult/128), where the glass mask is white the effect is quartered."""
    r, g, b = base.split()
    m = mult_l
    if glass_mask is not None:
        quarter = mult_l.point(lambda v: int(128 + (v - 128) * 0.25))
        m = Image.composite(quarter, mult_l, glass_mask)
    # (v * m / 128) for each channel
    out = []
    for c in (r, g, b):
        prod = ImageChops.multiply(c, m)          # c*m/255
        out.append(prod.point(lambda v: min(255, int(v * 255 / 128))))
    return Image.merge("RGB", out)


def glass_of(img):
    """White where a pixel is window glass (bluish and darker than the walls)."""
    r, g, b = img.split()
    px_r, px_g, px_b = r.load(), g.load(), b.load()
    w, h = img.size
    mask = Image.new("L", img.size, 0)
    pm = mask.load()
    for y in range(h):
        for x in range(w):
            R, G, B = px_r[x, y], px_g[x, y], px_b[x, y]
            if B > R + 18 and B >= G - 10 and (R + G + B) < 560:
                pm[x, y] = 255
    return mask.filter(ImageFilter.GaussianBlur(1))


def weather(path, tile_px, tile_h, seed, plaster=0.15, tone=0.07, streaks=0.10):
    name = os.path.basename(path)
    clean = os.path.join(CLEAN, name)
    if not os.path.exists(clean):
        os.makedirs(CLEAN, exist_ok=True)
        shutil.copyfile(path, clean)
    base = Image.open(clean).convert("RGB")
    glass = glass_of(base)
    m = detail_map(base.size, tile_px, plaster, seed)
    out = multiply_centered(base, m, glass)
    out = multiply_centered(out, tone_map(base.size, seed + 1, tone), glass)
    out = multiply_centered(out, streak_map(base.size, tile_h, seed + 2, streaks), glass)
    out.save(path)
    print("  weathered", name)


def main():
    if not os.path.exists(PLASTER):
        sys.exit(f"no plaster photo at {PLASTER} (tools/fetch_polyhaven.py or Staging/polyhaven_walls)")
    for k in range(8):
        p = os.path.join(ART, f"wall_tile_{k}.png")
        if os.path.exists(p):
            weather(p, tile_px=384, tile_h=512, seed=100 + k, plaster=0.06 if k not in (1, 3) else 0.03, tone=0.10, streaks=0.08)
    atlas = os.path.join(ART, "town_atlas.png")
    if os.path.exists(atlas):
        # the atlas is 8 x 8 cells of 256 px: the plaster at about a cell, the streaks from each cell's top
        weather(atlas, tile_px=256, tile_h=256, seed=7, plaster=0.05, tone=0.09, streaks=0.06)
    print("done")


if __name__ == "__main__":
    main()
