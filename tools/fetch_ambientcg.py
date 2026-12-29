#!/usr/bin/env python3
"""
Downloads the CC0 ambientCG textures the game uses (2K JPG: the colour map and the OpenGL normal map) into
Assets/_Game/Textures/AmbientCG as <id>_diff_2k.jpg and <id>_nor_gl_2k.jpg, the names RoadBuilder.PH / NormalFor read.
ambientCG assets are CC0 (public domain): no attribution is required, they are still listed in CREDITS.md.
The archive is unpacked in a temporary folder and only the two maps are taken from it.

    python3 tools/fetch_ambientcg.py            # fetch what is missing
    python3 tools/fetch_ambientcg.py --list     # show the ids
"""
import io
import json
import os
import sys
import urllib.request
import zipfile

OUT = os.path.join("Assets", "_Game", "Textures", "AmbientCG")
RES = "2K-JPG"
UA = {"User-Agent": "asset-fetch/1.0"}

# id: what it is used for
TEXTURES = {
    "Grass004": "terrain: green fields and grass (the rabi crops and the grass of a Vidarbha December)",
}


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120) as r:
        return r.read()


def fetch(tid):
    diff = os.path.join(OUT, f"{tid}_diff_2k.jpg"); nor = os.path.join(OUT, f"{tid}_nor_gl_2k.jpg")
    if os.path.exists(diff) and os.path.exists(nor):
        print(f"  have {tid}"); return
    meta = json.loads(get(f"https://ambientcg.com/api/v2/full_json?id={tid}&include=downloadData"))
    url = None
    for a in meta.get("foundAssets", []):
        for folder in a.get("downloadFolders", {}).values():
            for cat in folder.get("downloadFiletypeCategories", {}).values():
                for d in cat.get("downloads", []):
                    if d.get("attribute") == RES: url = d.get("fullDownloadPath") or d.get("downloadLink")
    if not url:
        raise SystemExit(f"{tid}: no {RES} download")
    z = zipfile.ZipFile(io.BytesIO(get(url)))
    names = z.namelist()
    pick = {"Color": diff, "NormalGL": nor}
    for key, dst in pick.items():
        src = next((n for n in names if n.lower().endswith(f"_{key.lower()}.jpg") and "/" not in n.strip("/")), None)
        if src is None:
            raise SystemExit(f"{tid}: no {key} map in {names}")
        with open(dst, "wb") as f: f.write(z.read(src))
    print(f"  fetched {tid} -> {diff}, {nor}")


def main():
    if "--list" in sys.argv:
        for k, v in TEXTURES.items(): print(f"{k:12s} {v}")
        return
    os.makedirs(OUT, exist_ok=True)
    for tid in TEXTURES: fetch(tid)


if __name__ == "__main__":
    main()
