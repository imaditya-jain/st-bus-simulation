#!/usr/bin/env python3
"""Shop names lit at night (user, 2026-12-18: "shop names must have lights so looks in night").

The town atlas's night map (town_atlas_emit.png) had each signboard as one flat colour block: after dark the board glowed
but its Marathi and English name - painted only on the day picture (town_atlas.png) - vanished into it. Here each
signboard's own picture (board colour and lettering, as weathered in the day picture) becomes its night glow, like a
backlit sign: the shop rows (2-3) and the public buildings' boards (row 7). Same cells as tools/make_art.py make_town()
(CELL 256, PAD 6). Idempotent. Usage: python3 tools/lit_signs.py [Assets/_Game/Art/Town]
"""
import sys
from PIL import Image

CELL, PAD = 256, 6


def cell_box(col, row):
    return (col * CELL + PAD, row * CELL + PAD, (col + 1) * CELL - PAD, (row + 1) * CELL - PAD)


def boards():
    """(left, top, right, bottom) crop boxes (right/bottom exclusive) of every signboard in the atlas."""
    for k in range(16):                                   # rows 2-3: shop fronts, board [x0, y0+4 .. x1, y0+78]
        x0, y0, x1, y1 = cell_box(k % 8, 2 + k // 8)
        yield (x0, y0 + 4, x1 + 1, y0 + 79)
    for k in range(8):                                    # row 7: temple, petrol pump, bank, ... board [x0, y0+6 .. x1, y0+92]
        x0, y0, x1, y1 = cell_box(k, 7)
        yield (x0, y0 + 6, x1 + 1, y0 + 93)


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else "Assets/_Game/Art/Town"
    day = Image.open(f"{folder}/town_atlas.png").convert("RGB")
    night = Image.open(f"{folder}/town_atlas_emit.png").convert("RGB")
    if day.size != (CELL * 8, CELL * 8) or night.size != day.size:
        sys.exit(f"unexpected atlas size {day.size} / {night.size}")
    n = 0
    for box in boards():
        night.paste(day.crop(box), box[:2])
        n += 1
    night.save(f"{folder}/town_atlas_emit.png")
    print(f"lit_signs: {n} signboards lit with their own lettering in {folder}/town_atlas_emit.png")


if __name__ == "__main__":
    main()
