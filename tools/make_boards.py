#!/usr/bin/env python3
"""
Name boards for every route, from its real plan (tools/data/real/plan_<route>.json): the villages beside the road,
the rivers the bridges cross, the chowks (squares) and metro stations of the two cities. Marathi above English when
OpenStreetMap has the Marathi name (Unity's text cannot shape Devanagari, so the boards are pictures).
Writes Art/Boards/boards_<route>.png (cells of 512 x 224, four per row) and boards_<route>.json (key -> UV rectangle).
Keys: v:<village>, b:<river>, c:<chowk>, m:<metro station>, t:<tunnel> (the portal board: name and real length).
Usage: python3 tools/make_boards.py [art folder]   (default Assets/_Game/Art)
"""
import glob, json, os, sys
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.argv = [sys.argv[0]] + sys.argv[1:]
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(HERE), "Assets", "_Game", "Art")
sys.path.insert(0, HERE)
import make_art as A          # fonts and text helpers

CW, CH, COLS = 512, 224, 4
STYLE = {"v": ((6, 104, 58), (255, 255, 255)), "b": ((6, 104, 58), (255, 255, 255)),
         "c": ((14, 62, 150), (255, 255, 255)), "m": ((150, 30, 110), (255, 255, 255)), "t": ((6, 104, 58), (255, 255, 255))}

DEVA_DIGITS = str.maketrans("0123456789", "०१२३४५६७८९")


def has_deva(s): return any("ऀ" <= ch <= "ॿ" for ch in s)


def cell_image(kind, name, mr_name):
    bg, fg = STYLE[kind]
    img = Image.new("RGB", (CW, CH), bg); d = ImageDraw.Draw(img)
    d.rounded_rectangle([6, 6, CW - 6, CH - 6], 16, outline=fg, width=6)
    en_name = name
    if has_deva(en_name) and not mr_name: mr_name, en_name = en_name, ""
    if kind == "b":
        en_name = (en_name + " RIVER") if en_name and "river" not in en_name.lower() and "nadi" not in en_name.lower() else en_name
        if mr_name and "नदी" not in mr_name: mr_name += " नदी"
    if kind == "m":
        en_name = en_name + " METRO" if en_name and "metro" not in en_name.lower() else en_name
    if kind == "t":
        # mr_name carries the real length in metres for a tunnel: "बोगदा  ७.८ कि.मी." over "TUNNEL  7.8 KM"
        metres = int(mr_name.split("|")[1]) if "|" in mr_name else 0
        real_mr = mr_name.split("|")[0]
        km = f"{metres / 1000:.1f}" if metres >= 1000 else f"{metres}"
        unit_en, unit_mr = ("KM", "कि.मी.") if metres >= 1000 else ("M", "मी.")
        nm = "" if name.startswith("T") and name[1:].isdigit() else name.upper()
        mr_name = (real_mr + "  " if real_mr else "बोगदा  ") + km.translate(DEVA_DIGITS) + " " + unit_mr
        en_name = (nm if nm else "TUNNEL") + "  " + km + " " + unit_en
    en_up = en_name.upper()
    if mr_name and en_up:
        A.text_c(d, CW / 2, 80, mr_name, A.fit(d, mr_name, lambda s: A.mr(s), 76, CW - 50, "mr"), fg, "mr")
        A.text_c(d, CW / 2, 168, en_up, A.fit(d, en_up, lambda s: A.en(s), 62, CW - 50), fg)
    elif mr_name:
        A.text_c(d, CW / 2, CH / 2, mr_name, A.fit(d, mr_name, lambda s: A.mr(s), 90, CW - 50, "mr"), fg, "mr")
    else:
        A.text_c(d, CW / 2, CH / 2, en_up, A.fit(d, en_up, lambda s: A.en(s), 78, CW - 50), fg)
    return img


def main():
    os.makedirs(os.path.join(OUT, "Boards"), exist_ok=True)
    for path in sorted(glob.glob(os.path.join(HERE, "data", "real", "plan_*.json"))):
        plan = json.load(open(path, encoding="utf-8"))
        rid = plan["id"]
        items, seen = [], set()
        def add(kind, name, mr_name):
            key = f"{kind}:{name}"
            if not name or key in seen: return
            seen.add(key); items.append((kind, name, mr_name or ""))
        for v in plan.get("villages", []): add("v", v["name"], v.get("mr", ""))
        for b in plan.get("bridges", []):
            if b["kind"] in ("river", "canal") and b.get("name"): add("b", b["name"], b.get("mr", ""))
        for t in plan.get("tunnels", []): add("t", t["name"], (t.get("mr", "") or "") + "|" + str(int(t.get("realM", 0))))
        for which in ("city_start", "city_end"):
            c = plan.get(which, {})
            for ch in c.get("chowks", []): add("c", ch["name"], ch.get("mr", ""))
            for st in c.get("stations", []): add("m", st["name"], st.get("mr", ""))
        rows = max(1, (len(items) + COLS - 1) // COLS)
        H = 256
        while H < rows * CH: H *= 2
        atlas = Image.new("RGB", (CW * COLS, H), (20, 20, 20))
        cells = []
        for i, (kind, name, mr_name) in enumerate(items):
            x, y = (i % COLS) * CW, (i // COLS) * CH
            atlas.paste(cell_image(kind, name, mr_name), (x, y))
            u0, u1 = (x + 4) / atlas.width, (x + CW - 4) / atlas.width
            v1, v0 = 1 - (y + 4) / H, 1 - (y + CH - 4) / H
            cells.append({"key": f"{kind}:{name}", "uv": [round(u0, 5), round(v0, 5), round(u1, 5), round(v1, 5)]})
        atlas.save(os.path.join(OUT, "Boards", f"boards_{rid}.png"), optimize=True)
        json.dump({"cells": cells}, open(os.path.join(OUT, "Boards", f"boards_{rid}.json"), "w", encoding="utf-8"), ensure_ascii=False)
        print(f"   boards for {rid}: {len(items)} ({atlas.width}x{H})")


if __name__ == "__main__":
    main()
