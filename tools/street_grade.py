#!/usr/bin/env python3
"""
Measures the slopes of a city's street surface offline, from its saved mesh asset (Assets/_Game/Models/City/
<route>_<CITY>_Streets.asset, text YAML: 32-bit indices, position float3 at offset 0 of a 32-byte vertex).
CityBuilder's STREETGRADE line counts triangles; a hair-thin sliver between two strips at slightly different heights
counts as much as a real ramp there. This weighs them by area and groups them by 20 m cell, so a ramp you can see from
the bus (square metres of street tilted more than 1 in 8) is told apart from slivers (a few square centimetres).
    python3 tools/street_grade.py <Streets.asset> [submeshes, default 0,1] [min area m2 per cell, default 2]
"""
import math, re, struct, sys


def hexonly(h):
    """The hex digits of a YAML byte string (Unity can leave a stray character at its end), whole bytes only."""
    h = re.sub(r"[^0-9a-f]", "", h)
    return h[: len(h) // 2 * 2]


def load(path):
    subs, idx_hex, vtx_hex, stride, fmt32 = [], None, None, 32, True
    cur = None
    with open(path) as f:
        for line in f:
            t = line.strip()
            if t.startswith("- serializedVersion: 2") and idx_hex is None:
                cur = {}; subs.append(cur)
            elif cur is not None and idx_hex is None and ":" in t:
                k, _, v = t.partition(":")
                if k in ("firstByte", "indexCount", "baseVertex"): cur[k] = int(v)
            if t.startswith("m_IndexFormat:"): fmt32 = t.split()[1] == "1"
            elif t.startswith("m_IndexBuffer:"): idx_hex = t.split(None, 1)[1] if " " in t else ""
            elif t.startswith("_typelessdata:") and vtx_hex is None: vtx_hex = t.split(None, 1)[1]
    ib = bytes.fromhex(hexonly(idx_hex)); vb = bytes.fromhex(hexonly(vtx_hex))
    n = len(vb) // stride
    pos = [struct.unpack_from("<3f", vb, i * stride) for i in range(n)]
    isz = 4 if fmt32 else 2
    out = []
    for s in subs:
        if "indexCount" not in s: continue
        cnt, fb, bv = s["indexCount"], s["firstByte"], s.get("baseVertex", 0)
        ids = struct.unpack_from("<%d%s" % (cnt, "I" if fmt32 else "H"), ib, fb)
        out.append([i + bv for i in ids])
    return pos, out


def main():
    # the streets are saved in tiles (<route>_<CITY>_Streets_<x>_<z>.asset): every .asset given is read
    files = [a for a in sys.argv[1:] if a.endswith(".asset")]
    rest = [a for a in sys.argv[1:] if not a.endswith(".asset")]
    path = files[0] if len(files) == 1 else f"{len(files)} tiles of {files[0].split('/')[-1].rsplit('_', 2)[0]}"
    want = [int(x) for x in (rest[0] if len(rest) > 0 else "0,1").split(",")]
    min_area = float(rest[1]) if len(rest) > 1 else 2.0
    cells = {}
    tot = sliver = 0
    for f in files:
      pos, subs = load(f)
      for sub in want:
        if sub >= len(subs): continue
        ids = subs[sub]
        for i in range(0, len(ids) - 2, 3):
            a, b, c = pos[ids[i]], pos[ids[i + 1]], pos[ids[i + 2]]
            u = (b[0] - a[0], b[1] - a[1], b[2] - a[2]); v = (c[0] - a[0], c[1] - a[1], c[2] - a[2])
            nx, ny, nz = u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]
            ln = math.sqrt(nx * nx + ny * ny + nz * nz)
            if ln < 1e-9: continue
            area = 0.5 * ln; plan = 0.5 * abs(ny)
            slope = math.sqrt(max(0.0, 1 - (ny / ln) ** 2)) / max(0.05, abs(ny / ln))
            if slope < 0.125: continue
            tot += 1
            rise = max(a[1], b[1], c[1]) - min(a[1], b[1], c[1])
            if area < 0.05: sliver += 1
            cx, cz = (a[0] + b[0] + c[0]) / 3, (a[2] + b[2] + c[2]) / 3
            k = (sub, int(cx // 20), int(cz // 20))
            e = cells.setdefault(k, [0.0, 0.0, 0.0, 0, (cx, cz)])
            e[0] += area; e[1] = max(e[1], slope); e[2] = max(e[2], rise); e[3] += 1
    big = sorted(((v[0], k, v) for k, v in cells.items() if v[0] >= min_area), reverse=True)
    print(f"{path.split('/')[-1]}: {tot} steep triangles (>1 in 8), {sliver} of them slivers < 0.05 m2; "
          f"{len(big)} cells of 20 m with >= {min_area} m2 of steep street")
    for area, k, v in big[:25]:
        print(f"  sub {k[0]} at ({v[4][0]:.0f},{v[4][1]:.0f}): {area:.1f} m2 in {v[3]} tris, worst {v[1] * 100:.0f}%, rise {v[2]:.2f} m")


if __name__ == "__main__":
    main()
