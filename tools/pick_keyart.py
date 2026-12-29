#!/usr/bin/env python3
"""
Picks the key art the game's entry uses (Resources/UI/KeyArt/keyart_0..5.jpg: _0 the title, _1 the hub, _2 the mode
choice, all of them the loading screen) from Logs/shots/keyart_<route>_<n><a|b>.png.
A frame is left out when a flat block of one tone fills a side or the bottom (a pier, a wall, a car's roof right at the
lens) or when the picture is flat overall. Both roads are taken in turn. Names given on the command line (e.g. 0a 3b, or
route:3b) are used first, in that order.
    python3 tools/pick_keyart.py [pick ...]
"""
import glob, os, sys
from PIL import Image, ImageStat

ROUTES = ("nagpur_wardha_samruddhi", "nagpur_wardha")
OUT = "Assets/_Game/Resources/UI/KeyArt"


def ok(f):
    im = Image.open(f).convert("L").resize((234, 108))
    if ImageStat.Stat(im).stddev[0] < 28: return False
    for box in ((0, 0, 70, 108), (164, 0, 234, 108), (40, 80, 194, 108)):
        if ImageStat.Stat(im.crop(box)).stddev[0] < 9: return False
    return True


def main():
    picked = []
    for name in sys.argv[1:]:
        route, _, tag = name.rpartition(":")
        for r in ([route] if route else ROUTES):
            f = f"Logs/shots/keyart_{r}_{tag}.png"
            if os.path.exists(f) and f not in picked: picked.append(f); break
    for v in ("b", "a"):
        # keyart_<route>_<n><a|b>.png: a digit after the route's name, so "nagpur_wardha" does not take the files of
        # "nagpur_wardha_samruddhi" too (every picture had been picked twice)
        lists = [sorted(f for f in glob.glob(f"Logs/shots/keyart_{r}_[0-9]*{v}.png") if ok(f) and f not in picked) for r in ROUTES]
        while any(lists):
            for l in lists:
                if l:
                    f = l.pop(0)
                    if f not in picked: picked.append(f)
    picked = picked[:6]
    os.makedirs(OUT, exist_ok=True)
    for f in glob.glob(f"{OUT}/keyart_*.jpg*"): os.remove(f)
    for k, f in enumerate(picked):
        im = Image.open(f).convert("RGB"); im.thumbnail((1920, 1920))
        im.save(f"{OUT}/keyart_{k}.jpg", quality=88)
    print(len(picked), " ".join(os.path.basename(p)[7:-4] for p in picked))


if __name__ == "__main__":
    main()
