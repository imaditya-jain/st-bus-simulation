#!/usr/bin/env python3
"""
Surface masks for the town's drawn facades (physically based shading): plaster and brick stay matt, the window glass is
smooth and mirrors the sky, the shop signs are glossy sheet, and the window reveals are a little darker in the ambient
light. The glass is found by its colour, as tools/make_wall_emit.py does for the lit windows.

    wall_tile_<k>_2x2.png  ->  wall_tile_<k>_2x2_mask.png
    town_atlas.png         ->  town_atlas_mask.png            R metalness   G ambient occlusion   A smoothness  (URP Lit's packing)

    python3 -I tools/make_facade_masks.py
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

ART = os.path.join("Assets", "_Game", "Art", "Town")
# glass: how mirror-like (metalness lifts the sky's reflection seen square on, where plain glass shows its dark room)
GLASS_SMOOTH, GLASS_METAL = 0.90, 0.45


def grey(a, r):
    """A float picture softened by r pixels."""
    im = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(r))
    return np.asarray(im, dtype=np.float32) / 255.0


def clean(m, size=5):
    """Specks out, small holes (a frame's highlight) closed."""
    im = Image.fromarray((m * 255).astype(np.uint8), "L").filter(ImageFilter.MedianFilter(size))
    return np.asarray(im, dtype=np.float32) / 255.0


def glass(rgb):
    r, g, b = (rgb[..., i].astype(np.int32) for i in range(3))
    blue = (b > r + 18) & (b >= g - 10) & (r + g + b < 600)             # blue and slate panes
    teal = (g > r + 45) & (b > r + 35) & (r + g + b < 560)              # the green-tinted ones
    return (blue | teal).astype(np.float32)


def mask(rgb, pane, sign=None):
    lum = rgb.astype(np.float32).mean(axis=2) / 255.0
    fine = lum - grey(lum, 6)                                            # stains and grain vary the plaster's sheen
    smooth = np.clip(0.10 + fine * 0.5, 0.03, 0.22)
    metal = np.zeros_like(smooth)
    if sign is not None:
        smooth = smooth * (1 - sign) + 0.42 * sign
    smooth = smooth * (1 - pane) + GLASS_SMOOTH * pane
    metal = metal + GLASS_METAL * pane
    # the reveals: ambient light dies off beside and inside the window opening; plaster in the shade of a ledge
    around = grey(pane, 5) * (1 - pane)
    ao = np.clip(1.0 - 0.45 * around - 0.12 * pane + np.minimum(0, fine) * 0.8, 0.45, 1.0)
    return np.stack([metal, ao, np.zeros_like(ao), smooth], axis=-1)


def save(m, name):
    p = os.path.join(ART, name)
    Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(p)
    print("%-28s glass %4.1f%%  smooth %.2f  ao %.2f  %4d KB" % (name, (m[..., 0] > 0.2).mean() * 100, m[..., 3].mean(), m[..., 1].mean(), os.path.getsize(p) // 1024))


def main():
    if not os.path.isdir(ART):
        sys.exit("run this from the project's folder")
    for k in range(8):
        rgb = np.asarray(Image.open(os.path.join(ART, "wall_tile_%d_2x2.png" % k)).convert("RGB"))
        save(mask(rgb, clean(glass(rgb))), "wall_tile_%d_2x2_mask.png" % k)

    # the atlas: 8 x 8 cells. Rows 0-1 flats, 2-3 shops (sign above, open shelves below: no glass), 4-5 plain walls and
    # roofs, 6 village houses, 7 public buildings. Several flats are painted blue or teal, so here the windows are found
    # by where they are drawn in a cell and by being darker than the wall round them
    rgb = np.asarray(Image.open(os.path.join(ART, "town_atlas.png")).convert("RGB"))
    n = rgb.shape[0]
    cell = n // 8
    lum = rgb.astype(np.float32).mean(axis=2) / 255.0
    f = (np.arange(n) % cell + 0.5) / cell                                # where in its cell a pixel is, 0..1
    row = np.arange(n) // cell
    pane, sign = np.zeros((n, n), np.float32), np.zeros((n, n), np.float32)

    def area(rows, x0, x1, y0, y1):
        return (np.isin(row, rows) & (f > y0) & (f < y1))[:, None] & ((f > x0) & (f < x1))[None, :]

    for x0, x1 in ((0.11, 0.46), (0.56, 0.92)):
        pane[area((0, 1), x0, x1, 0.20, 0.71) & (lum < 0.42)] = 1
    pane[area((6,), 0.55, 0.87, 0.36, 0.67) & (lum < 0.33)] = 1
    shown = area((7,), 0.08, 0.93, 0.47, 0.985) & (lum < 0.42)
    shown[:, :cell] = False                                               # the temple: an open arch
    pane[shown] = 1
    sign[area((2, 3, 7), 0.0, 1.0, 0.03, 0.34)] = 1
    save(mask(rgb, pane, sign), "town_atlas_mask.png")


if __name__ == "__main__":
    main()
