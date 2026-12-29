#!/usr/bin/env python3
"""
Surface masks for the road and building materials (physically based shading): for each Poly Haven texture the game uses,
the photographed ambient-occlusion / roughness / metalness map ("arm") and the height map are fetched (CC0, 1k JPEG) and
packed into one PNG next to the colour map:

    Assets/_Game/Textures/PolyHaven/<id>_mask_1k.png     R metalness   G ambient occlusion   B height   A smoothness

the packing URP's Lit shader reads (metallic R, smoothness A; occlusion G) and STBus/Road adds the height to (water
gathers in the low spots). The Samruddhi slab (tools/make_road_textures.py: one tile = one slab with its sealed joints)
gets its mask from the same photograph as its colour, with the joints cut in.

    python3 -I tools/fetch_pbr.py            # what is missing
    python3 -I tools/fetch_pbr.py --all      # everything again
"""
import json
import os
import sys
import tempfile
import urllib.request
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image

OUT = os.path.join("Assets", "_Game", "Textures", "PolyHaven")
SIZE = 1024
# every download comes from Poly Haven over https and is checked to be the picture it should be before it is used
HOST = "https://dl.polyhaven.org/"
UA = {"User-Agent": "asset-fetch/1.0"}

TEXTURES = ["asphalt_02", "brushed_concrete_04", "brushed_concrete", "brushed_concrete_2", "concrete_panels", "concrete_pavers",
            "concrete_pavement", "corrugated_iron_02", "gravel_road", "red_laterite_soil_stones", "farm_soil",
            "leafy_grass", "dry_ground_01", "dry_mud_field_001", "forest_leaves_02", "rock_face_03", "aerial_grass_rock",
            "bark_brown_01", "bark_willow", "bark_bluegum"]


def get(url, limit=16 << 20):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
        data = r.read(limit + 1)
    if len(data) > limit:
        sys.exit("too large: " + url)
    return data


def picture(files, key, tid, work):
    url = files[key]["1k"]["jpg"]["url"]
    if not url.startswith(HOST):
        sys.exit("unexpected address " + url)
    path = os.path.join(work, tid + "_" + key + ".jpg")
    with open(path, "wb") as f:
        f.write(get(url))
    im = Image.open(path)
    if im.format != "JPEG" or im.size != (SIZE, SIZE):
        sys.exit("not the picture expected: %s %s" % (url, im.size))
    return np.asarray(im.convert("RGB" if key == "arm" else "L"), dtype=np.float32) / 255.0


def fetch(tid, work):
    """The arm and height pictures of a texture, as float arrays 0..1."""
    files = json.loads(get("https://api.polyhaven.com/files/" + tid))
    arm = picture(files, "arm", tid, work).copy()
    if arm[..., 1].mean() < 0.3:
        # nothing a road or a wall is made of is that smooth: the packed picture's roughness is broken (gravel_road's is
        # black: it would shine like a mirror), the texture's own roughness picture is right
        arm[..., 1] = picture(files, "Rough", tid, work)
        if arm[..., 1].mean() < 0.3:
            sys.exit("no usable roughness for " + tid)
    return arm, picture(files, "Displacement", tid, work)


def pack(arm, height):
    ao, rough, metal = arm[..., 0], arm[..., 1], arm[..., 2]
    # the height stretched to the full range (its middle at a half), so one threshold floods every surface alike
    lo, hi = np.percentile(height, 1.0), np.percentile(height, 99.0)
    h = np.clip((height - lo) / max(1e-4, hi - lo), 0, 1)
    return np.stack([metal, ao, h, 1.0 - rough], axis=-1)


def slab(m):
    """The Samruddhi slab: tyre tracks polished smoother, the sealed joints low, dark and a little glossy (bitumen)."""
    m = m.copy()
    n = m.shape[0]
    u = (np.arange(n) + 0.5) / n

    def band(a, b, soft):
        return np.clip(np.minimum((u - (a - soft)) / soft, ((b + soft) - u) / soft), 0, 1)

    tracks = band(0.2, 0.36, 0.06) + band(0.64, 0.8, 0.06)
    m[..., 3] = np.clip(m[..., 3] + 0.07 * tracks[None, :], 0, 1)
    t, l = 3, 2                                            # the joints' widths in this size (5 and 3 px at 2k)
    m[:t, :, 1], m[:t, :, 2], m[:t, :, 3] = 0.45, 0.0, 0.45
    m[:, :l, 1], m[:, :l, 2], m[:, :l, 3] = 0.55, 0.0, 0.45
    return m


def save(m, tid):
    path = os.path.join(OUT, tid + "_mask_1k.png")
    Image.fromarray((np.clip(m, 0, 1) * 255.0 + 0.5).astype(np.uint8), "RGBA").save(path)
    print("%-26s metal %.2f  ao %.2f  smooth %.2f (%.2f..%.2f)  %4d KB" % (tid, m[..., 0].mean(), m[..., 1].mean(), m[..., 3].mean(),
          np.percentile(m[..., 3], 2), np.percentile(m[..., 3], 98), os.path.getsize(path) // 1024))


def main():
    if not os.path.isdir(OUT):
        sys.exit("run this from the project's folder")
    again = "--all" in sys.argv
    todo = []
    for tid in TEXTURES:
        want = [tid] + (["samruddhi_concrete"] if tid == "brushed_concrete_04" else [])
        if again or not all(os.path.exists(os.path.join(OUT, w + "_mask_1k.png")) for w in want):
            todo.append(tid)
    with tempfile.TemporaryDirectory(prefix="pbr_") as work, ThreadPoolExecutor(4) as pool:
        for tid, (arm, height) in zip(todo, pool.map(lambda t: fetch(t, work), todo)):
            m = pack(arm, height)
            save(m, tid)
            if tid == "brushed_concrete_04":
                save(slab(m), "samruddhi_concrete")


if __name__ == "__main__":
    main()
