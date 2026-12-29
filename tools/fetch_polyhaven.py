#!/usr/bin/env python3
"""
Downloads the CC0 Poly Haven textures the game uses (colour and OpenGL normal maps, 2k JPEG) into
Assets/_Game/Textures/PolyHaven as <id>_diff_2k.jpg and <id>_nor_gl_2k.jpg. The builders (RoadBuilder.PH) use the 2k
version when it is there and the 1k one otherwise. Poly Haven assets are CC0 (public domain): no attribution is required,
they are still listed in CREDITS.md.

    python3 tools/fetch_polyhaven.py            # fetch what is missing
    python3 tools/fetch_polyhaven.py --list     # show the ids
"""
import json
import os
import sys
import urllib.request

OUT = os.path.join("Assets", "_Game", "Textures", "PolyHaven")
RES = "2k"

# id: what it is used for
TEXTURES = {
    "asphalt_02": "road surface",
    "concrete_pavement": "cement-concrete highway lanes (old, staggered pavers: replaced by brushed_concrete_04)",
    "brushed_concrete_04": "Samruddhi cement-concrete lanes (tined grooves; tools/make_road_textures.py adds the slab joints)",
    "gravel_road": "gravel shoulders",
    "red_laterite_soil_stones": "murrum road works and verges",
    "brushed_concrete": "bridge decks, piers",
    "brushed_concrete_2": "New-Jersey crash barriers",
    "concrete_panels": "flyover reinforced-earth retaining walls",
    "concrete_pavers": "footpaths beside the service roads",
    "aerial_grass_rock": "terrain: dry grass",
    "leafy_grass": "terrain: green crop fields (cotton, tur, soybean, cane)",
    "farm_soil": "terrain: ploughed fields, median soil",
    "dry_mud_field_001": "terrain: dry fields",
    "dry_ground_01": "terrain: bare ground",
    "forest_leaves_02": "terrain: forest floor",
    "rock_face_03": "terrain: ghat rock",
    "corrugated_iron_02": "tin roofs, stand sheds",
}

UA = {"User-Agent": "st-bus-sim-asset-fetch/1.0"}


def get_json(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
        return json.load(r)


def download(url, path):
    tmp = path + ".part"
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=300) as r, open(tmp, "wb") as f:
        while True:
            chunk = r.read(1 << 16)
            if not chunk:
                break
            f.write(chunk)
    os.replace(tmp, path)


def main():
    if "--list" in sys.argv:
        for k, v in TEXTURES.items():
            print(f"{k:28s} {v}")
        return
    os.makedirs(OUT, exist_ok=True)
    for tid, use in TEXTURES.items():
        files = get_json(f"https://api.polyhaven.com/files/{tid}")
        for key, name in (("Diffuse", "diff"), ("nor_gl", "nor_gl")):
            dest = os.path.join(OUT, f"{tid}_{name}_{RES}.jpg")
            if os.path.exists(dest):
                continue
            try:
                url = files[key][RES]["jpg"]["url"]
            except KeyError:
                print(f"  {tid}: no {key} {RES} jpg")
                continue
            print(f"  {tid} {name} ({use})")
            download(url, dest)
    print("done")


if __name__ == "__main__":
    main()
