#!/usr/bin/env python3
"""
Downloads the CC0 Poly Haven 3D models the towns use (FBX at 1k texture resolution, the right size for a phone) into
Assets/_Game/Models/PolyHaven/<id>/: the FBX and the textures it references, at the relative paths the FBX expects, so
Unity's model importer finds them. Poly Haven assets are CC0 (public domain); they are listed in CREDITS.md all the same.

    python3 tools/fetch_polyhaven_models.py            # fetch what is missing
    python3 tools/fetch_polyhaven_models.py --list     # show the ids
"""
import json
import os
import sys
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "_Game", "Models", "PolyHaven")
RES = "1k"
UA = {"User-Agent": "st-bus-sim-asset-fetch/1.0"}

# id: what it is used for (TownBuilder / CityBuilder place them)
MODELS = {
    "rollershutter_door": "rolling shutters on the shop fronts (closed shops)",
    "rollershutter_window_01": "small rolling shutters (kiosks, closed counters)",
    # roadside ground cover (VergePlants): photoscanned plants, rocks and grass clumps along the verges and field edges
    "shrub_02": "verge shrub",
    "shrub_03": "verge shrub (small)",
    "shrub_04": "verge shrub",
    "fern_02": "fern by drains and shade",
    "weed_plant_02": "roadside weed clump",
    "nettle_plant": "tall weeds at field edges",
    "shrub_sorrel_01": "low leafy ground cover",
    "flower_empodium": "small yellow wild flowers",
    "flower_gazania": "orange wild flowers",
    "dry_branches_medium_01": "dry branches on the verge (dry season)",
    "wild_rooibos_bush": "dry scrub bush",
    "grass_medium_01": "grass clumps",
    "grass_bermuda_01": "short grass tufts",
    "rock_07": "basalt rock (Deccan trap outcrops)",
    "rock_09": "basalt rock",
    "stone_01": "stones by the verge",
    "tree_stump_01": "tree stump at field edges",
}


def get_json(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
        return json.load(r)


def download(url, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".part"
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=300) as r, open(tmp, "wb") as f:
        while True:
            chunk = r.read(1 << 16)
            if not chunk:
                break
            f.write(chunk)
    os.replace(tmp, path)


def main():
    global OUT
    # --dest DIR: download somewhere else (outside Assets while a Unity batch run is going), copy in afterwards
    if "--dest" in sys.argv:
        OUT = os.path.abspath(sys.argv[sys.argv.index("--dest") + 1])
    only = sys.argv[sys.argv.index("--only") + 1].split(",") if "--only" in sys.argv else None
    if "--list" in sys.argv:
        for k, v in MODELS.items():
            print(f"{k:28s} {v}")
        return
    for mid, use in MODELS.items():
        if only and mid not in only:
            continue
        files = get_json(f"https://api.polyhaven.com/files/{mid}")
        try:
            fbx = files["fbx"][RES]["fbx"]
        except KeyError:
            print(f"  {mid}: no {RES} fbx")
            continue
        folder = os.path.join(OUT, mid)
        dest = os.path.join(folder, f"{mid}_{RES}.fbx")
        if not os.path.exists(dest):
            print(f"  {mid} ({use})")
            download(fbx["url"], dest)
        for rel, info in fbx.get("include", {}).items():
            # textures/<name>.jpg next to the FBX, exactly where it looks for them
            tp = os.path.normpath(os.path.join(folder, rel))
            if not tp.startswith(folder):
                continue                       # never write outside the model's folder
            if not os.path.exists(tp):
                download(info["url"], tp)
    print("done ->", OUT)


if __name__ == "__main__":
    main()
