#!/usr/bin/env python3
"""
Finds city-built geometry standing in our road (the bus's route) offline, from saved mesh assets: every triangle whose
centre lies over the carriageway (within `half` metres of the centre line, outside the median's `med` metres where the
viaduct and flyover columns stand) and lower than `clear` metres above the road. A flyover's ramp wall, a viaduct deck or
an island built across the lanes shows up here, grouped by 10 m of road.
    python3 tools/road_clearance.py tools/data/real/plan_<route>.json <mesh.asset> [...] [--half 9] [--med 1.6] [--clear 5]
(the road centre line and its height are the plan's points: x, z, y)
"""
import math, sys
from street_grade import load


def main():
    args = sys.argv[1:]
    opt = {"--half": 9.0, "--med": 1.6, "--clear": 5.0}
    files = []
    i = 0
    while i < len(args):
        if args[i] in opt: opt[args[i]] = float(args[i + 1]); i += 2
        else: files.append(args[i]); i += 1
    import json
    plan = json.load(open(files[0]))
    P = plan["points"]; cum = [0.0]
    for a, b in zip(P, P[1:]): cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    cells = {}
    for k, p in enumerate(P): cells.setdefault((int(p[0] // 16), int(p[1] // 16)), []).append(k)

    def near(x, z):
        cx, cz = int(x // 16), int(z // 16); best = None
        for gx in (cx - 1, cx, cx + 1):
            for gz in (cz - 1, cz, cz + 1):
                for k in cells.get((gx, gz), []):
                    d = (P[k][0] - x) ** 2 + (P[k][1] - z) ** 2
                    if best is None or d < best[0]: best = (d, k)
        if best is None: return None
        k = best[1]; a = P[max(0, k - 1)]; b = P[min(len(P) - 1, k + 1)]
        tx, tz = b[0] - a[0], b[1] - a[1]; L = math.hypot(tx, tz) or 1.0
        lat = ((x - P[k][0]) * tz - (z - P[k][1]) * tx) / L          # + right of the direction of travel
        return cum[k], lat, P[k][2], math.sqrt(best[0])

    for f in files[1:]:
        pos, subs = load(f)
        bins = {}
        for sub, ids in enumerate(subs):
            for t in range(0, len(ids) - 2, 3):
                a, b, c = pos[ids[t]], pos[ids[t + 1]], pos[ids[t + 2]]
                cx, cy, cz = (a[0] + b[0] + c[0]) / 3, (a[1] + b[1] + c[1]) / 3, (a[2] + b[2] + c[2]) / 3
                r = near(cx, cz)
                if r is None: continue
                s, lat, ry, d = r
                if d > opt["--half"] + 2 or abs(lat) > opt["--half"] or abs(lat) < opt["--med"]: continue
                if not (ry - 1.0 < cy < ry + opt["--clear"]): continue
                ux, uy, uz = b[0] - a[0], b[1] - a[1], b[2] - a[2]; vx, vy, vz = c[0] - a[0], c[1] - a[1], c[2] - a[2]
                nx, ny, nz = uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx
                area = 0.5 * math.sqrt(nx * nx + ny * ny + nz * nz)
                e = bins.setdefault(int(s // 10), [0.0, 1e9, -1e9, 1e9, -1e9, 0])
                e[0] += area; e[1] = min(e[1], lat); e[2] = max(e[2], lat); e[3] = min(e[3], cy - ry); e[4] = max(e[4], cy - ry); e[5] += 1
        print(f"{f.split('/')[-1]}: {len(bins)} stretches of 10 m with something in the lanes under {opt['--clear']:.0f} m")
        for k in sorted(bins):
            e = bins[k]
            if e[0] < 0.5: continue
            print(f"  s {k * 10}-{k * 10 + 10}: {e[0]:.0f} m2 in {e[5]} tris, lat {e[1]:.1f}..{e[2]:.1f}, height {e[3]:.1f}..{e[4]:.1f} m above the road")


if __name__ == "__main__":
    main()
