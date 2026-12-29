#!/usr/bin/env python3
"""
Checks a route's pier table (Logs/piers_<route>.txt, written by PierTable with every route build): how many numbered
piers of each kind, and how many pairs of columns stand within 4 m of each other although they are not neighbours in
their own numbering (two viaducts or flyovers built in one place: the metro had been built once per OpenStreetMap track).
    python3 tools/pier_check.py Logs/piers_<route>.txt
"""
import math, sys


def main():
    rows = [l.rstrip("\n").split("\t") for l in open(sys.argv[1]) if l.strip() and not l.startswith("#") and not l.startswith("code")]
    piers = []
    for r in rows:
        code = r[0]
        kind = code.split("-")[0] if code[0] in "MF" else "B"
        piers.append((code, kind, float(r[1]), float(r[3]), float(r[4])))
    kinds = {}
    for p in piers: kinds[p[1]] = kinds.get(p[1], 0) + 1

    def num(code):
        try: return int(code.split("-")[-1])
        except ValueError: return -1
    cells = {}
    for i, p in enumerate(piers): cells.setdefault((int(p[3] // 8), int(p[4] // 8)), []).append(i)
    doubled = []
    for i, a in enumerate(piers):
        if a[1] == "B": continue
        cx, cz = int(a[3] // 8), int(a[4] // 8)
        for x in (cx - 1, cx, cx + 1):
            for z in (cz - 1, cz, cz + 1):
                for j in cells.get((x, z), []):
                    if j <= i: continue
                    b = piers[j]
                    if b[1] == "B" or (a[1] == b[1] and abs(num(a[0]) - num(b[0])) <= 1): continue
                    d = math.hypot(a[3] - b[3], a[4] - b[4])
                    if d < 4: doubled.append((d, a[0], b[0], a[2]))
    doubled.sort()
    print(f"{len(piers)} numbered piers ({', '.join(f'{k} {v}' for k, v in sorted(kinds.items()))}); "
          f"{len(doubled)} pairs closer than 4 m" + (": " + " ".join(f"{a}/{b}@s{s:.0f}" for d, a, b, s in doubled[:5]) if doubled else ""))


if __name__ == "__main__":
    main()
