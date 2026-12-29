#!/usr/bin/env python3
"""
Checks the painted pier numbers of a built city mesh (Assets/_Game/Models/City/<route>_Towns_*PierNumbers_*.asset) without
the game: the plates of one pier rebuilt as pictures from the glyph texture (to read the number) and each plate's facing
from its triangles' winding (the side Unity draws must face away from the column; a plate facing in is culled, invisible).
    python3 tools/pier_plates.py <PierNumbers.asset> <x> <z> [out.png]      (x, z: the column, from Logs/piers_<route>.txt)
Exit status 1 when a plate faces into its column or none is found.
"""
import math, os, re, struct, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from street_grade import load, hexonly
from PIL import Image

GLYPHS = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets/_Game/Art/Piers/pier_glyphs.png")


def main():
    asset, px, pz = sys.argv[1], float(sys.argv[2]), float(sys.argv[3])
    out = sys.argv[4] if len(sys.argv) > 4 else None
    txt = open(asset).read()
    vb = bytes.fromhex(hexonly(re.search(r"_typelessdata: ([0-9a-f]+)", txt).group(1)))
    n = len(vb) // 32                                        # position 0, normal 12, uv 24
    pos = [struct.unpack_from("<3f", vb, i * 32) for i in range(n)]
    uv = [struct.unpack_from("<2f", vb, i * 32 + 24) for i in range(n)]
    _, subs = load(asset)
    ids = subs[0]
    glyph = Image.open(GLYPHS).convert("RGB"); GW, GH = glyph.size
    faces = {}
    for t in range(0, len(ids) - 5, 6):                      # a quad: triangles (s, s+2, s+1), (s, s+3, s+2)
        s = ids[t]
        v0, v1, v2 = pos[ids[t]], pos[ids[t + 1]], pos[ids[t + 2]]
        cx, cz = (pos[s][0] + pos[s + 2][0]) / 2, (pos[s][2] + pos[s + 2][2]) / 2
        if math.hypot(cx - px, cz - pz) > 4: continue
        # the side Unity draws: (v1 - v0) x (v2 - v0) of the first triangle
        e1 = [v1[k] - v0[k] for k in range(3)]; e2 = [v2[k] - v0[k] for k in range(3)]
        nx, nz = e1[1] * e2[2] - e1[2] * e2[1], e1[0] * e2[1] - e1[1] * e2[0]
        out_dir = (cx - px, cz - pz)
        L = math.hypot(nx, nz) or 1.0
        key = (round(nx / L, 1), round(nz / L, 1))
        faces.setdefault(key, []).append((s, out_dir, (nx, nz)))
    if not faces:
        print("no plates near the column"); sys.exit(1)
    pics, bad = [], 0
    for key, qs in faces.items():
        ox = sum(q[1][0] for q in qs) / len(qs); oz = sum(q[1][1] for q in qs) / len(qs)
        facing_out = key[0] * ox + key[1] * oz > 0
        bad += 0 if facing_out else 1
        # the cells in reading order: along the reader's right (u grows to the right on an upright plate)
        cells = []
        for (s, _, _) in qs:
            u0, v0_ = uv[s]; u1, v1_ = uv[s + 2]
            box = (int(min(u0, u1) * GW), int((1 - max(v0_, v1_)) * GH), int(max(u0, u1) * GW), int((1 - min(v0_, v1_)) * GH))
            a, b = pos[s], pos[s + 1]
            # where the cell lies across the face, seen from outside: to the right of the face's centre
            rx, rz = -key[1], key[0]                          # the reader's right for a plate facing (key)
            along = ((a[0] + b[0]) / 2) * rx + ((a[2] + b[2]) / 2) * rz
            flip = (b[0] - a[0]) * rx + (b[2] - a[2]) * rz < 0 # a cell drawn right-to-left reads mirrored
            img = glyph.crop(box).resize((40, 80))
            if flip: img = img.transpose(Image.FLIP_LEFT_RIGHT)
            cells.append((along, img))
        cells.sort(key=lambda c: c[0])
        strip = Image.new("RGB", (40 * len(cells), 80), (90, 90, 90))
        for i, (_, im) in enumerate(cells): strip.paste(im, (40 * i, 0))
        pics.append(strip)
        print(f"plate facing ({key[0]:+.1f},{key[1]:+.1f}): {len(cells)} cells, {'faces out' if facing_out else 'FACES INTO THE COLUMN'}")
    if out:
        W = sum(p.width for p in pics) + 20 * len(pics)
        sheet = Image.new("RGB", (W, 80), (40, 40, 40)); x = 0
        for p in pics: sheet.paste(p, (x, 0)); x += p.width + 20
        sheet.save(out)
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
