#!/usr/bin/env python3
"""
Road surface textures made from CC0 Poly Haven photographs (tools/fetch_polyhaven.py downloads them first):

  samruddhi_concrete   the Samruddhi Mahamarg's cement-concrete lanes. From brushed_concrete_04 (tined grooves across the
                       lane): neutral light grey as the real slabs look in daylight, one tile = one slab (the road builder
                       maps it lane width x 4.5 m), a sealed saw-cut transverse joint along the top edge and the longitudinal
                       joint along the left edge, two darker tyre tracks and a faint oil line between them.

Written next to the Poly Haven files (Assets/_Game/Textures/PolyHaven/<id>_diff_2k.jpg and _nor_gl_2k.jpg) so they get the
same import settings (repeat wrap, 2k, normal map) and RoadBuilder.PH / WithNormal find them by name.

    python3 tools/make_road_textures.py
"""
import os
import sys

from PIL import Image, ImageFilter

DIR = os.path.join("Assets", "_Game", "Textures", "PolyHaven")


def concrete():
    src = os.path.join(DIR, "brushed_concrete_04_diff_2k.jpg")
    nsrc = os.path.join(DIR, "brushed_concrete_04_nor_gl_2k.jpg")
    if not os.path.exists(src):
        sys.exit("missing " + src + " (run tools/fetch_polyhaven.py)")
    im = Image.open(src).convert("RGB")
    w, h = im.size
    lum = im.convert("L")
    px = lum.load()
    mean = sum(lum.resize((64, 64)).getdata()) / 4096.0
    out = Image.new("RGB", (w, h))
    o = out.load()
    target, contrast = 152.0, 1.25

    def band(u, a, b, soft):
        # 1 inside [a, b], smooth falloff over `soft` either side
        if u < a - soft or u > b + soft:
            return 0.0
        if u < a:
            return (u - (a - soft)) / soft
        if u > b:
            return ((b + soft) - u) / soft
        return 1.0

    tracks = [band(x / w, 0.2, 0.36, 0.06) + band(x / w, 0.64, 0.8, 0.06) for x in range(w)]
    oil = [band(x / w, 0.47, 0.53, 0.04) for x in range(w)]
    for y in range(h):
        for x in range(w):
            g = target + (px[x, y] - mean) * contrast
            g *= 1.0 - 0.07 * tracks[x] - 0.05 * oil[x]
            # sealed joints: transverse along the top edge (5 px), longitudinal along the left edge (3 px)
            if y < 5:
                g *= 0.42 if 1 <= y <= 3 else 0.7
            elif x < 3:
                g *= 0.55
            g = max(0.0, min(255.0, g))
            o[x, y] = (int(min(255, g * 1.01)), int(g), int(g * 0.965))
    out.save(os.path.join(DIR, "samruddhi_concrete_diff_2k.jpg"), quality=90)

    n = Image.open(nsrc).convert("RGB")
    nl = n.load()
    for y in range(h):
        for x in range(w):
            if y < 5:            # the joint: a groove across (normal tilted towards +v on one side, -v on the other)
                nl[x, y] = (128, 70 if y < 2 else 186, 230)
            elif x < 3:
                nl[x, y] = (90 if x < 1 else 166, 128, 230)
    n.save(os.path.join(DIR, "samruddhi_concrete_nor_gl_2k.jpg"), quality=92)
    print("samruddhi_concrete: diff + nor_gl written")


if __name__ == "__main__":
    concrete()
