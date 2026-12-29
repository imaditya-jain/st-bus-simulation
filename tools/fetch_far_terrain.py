#!/usr/bin/env python3
"""
The far land either side of a route, for the hills on the horizon (FarTerrain): real SRTM 30 m heights 1.5 to 10 km out
on both sides of the real road, every 700 m along it, as heights relative to the road there, placed at the game road's
distance for that real distance (the plan's stops map real km to game metres). Cached in tools/data/real.

    python3 tools/fetch_far_terrain.py nagpur_wardha nagpur_wardha_samruddhi
writes tools/data/real/far_<route>.json: {"s": [game metres], "lat": [offsets m], "left": [[h per offset] per s], "right": ...}
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import real_world as RW

DATA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "data", "real")
OFFSETS = [1500.0, 2500.0, 4000.0, 6500.0, 10000.0]
STEP = 700.0


def hav(a, b):
    R = 6371000.0
    la1, lo1, la2, lo2 = map(math.radians, (a[0], a[1], b[0], b[1]))
    d = math.sin((la2 - la1) / 2) ** 2 + math.cos(la1) * math.cos(la2) * math.sin((lo2 - lo1) / 2) ** 2
    return 2 * R * math.asin(math.sqrt(d))


def main(rid):
    route = json.load(open(os.path.join(DATA, f"route_{rid}.json")))
    plan = json.load(open(os.path.join(DATA, f"plan_{rid}.json")))
    ll = [(c[1], c[0]) for c in route["coords"]]            # (lat, lon)
    cum = [0.0]
    for i in range(1, len(ll)):
        cum.append(cum[-1] + hav(ll[i - 1], ll[i]))
    L = cum[-1]
    # real metres -> game metres, through the stops (and the two ends)
    pairs = [(0.0, 0.0)] + sorted((st["km"] * 1000.0, st["s"]) for st in plan.get("stops", [])) + [(plan["realKm"] * 1000.0, plan["length"])]
    def game_s(d):
        d = d * (plan["realKm"] * 1000.0) / L                   # the plan's km are of its own real length
        for (d0, s0), (d1, s1) in zip(pairs, pairs[1:]):
            if d <= d1:
                return s0 + (s1 - s0) * (d - d0) / max(1.0, d1 - d0)
        return pairs[-1][1]

    def at(d):
        i = max(1, min(len(cum) - 1, next((k for k in range(1, len(cum)) if cum[k] >= d), len(cum) - 1)))
        t = (d - cum[i - 1]) / max(1e-6, cum[i] - cum[i - 1])
        lat = ll[i - 1][0] + (ll[i][0] - ll[i - 1][0]) * t
        lon = ll[i - 1][1] + (ll[i][1] - ll[i - 1][1]) * t
        return lat, lon

    samples, pts = [], []
    d = 400.0
    while d < L - 400.0:
        lat, lon = at(d)
        # the road's heading from 1 km either side (smooth), its left normal
        a = at(max(0.0, d - 1000.0)); b = at(min(L, d + 1000.0))
        kx = math.cos(math.radians(lat)) * 111320.0; ky = 110540.0
        dx, dy = (b[1] - a[1]) * kx, (b[0] - a[0]) * ky
        n = math.hypot(dx, dy) or 1.0
        nx, ny = -dy / n, dx / n                                 # left of the direction of travel
        row = [(lat, lon)]
        for side in (1.0, -1.0):
            for o in OFFSETS:
                row.append((lat + ny * side * o / ky, lon + nx * side * o / kx))
        samples.append(game_s(d)); pts.extend(row)
        d += STEP
    hs = RW.elevations(f"far_{rid}", pts)
    per = 1 + 2 * len(OFFSETS)
    left, right = [], []
    for k in range(len(samples)):
        h = hs[k * per:(k + 1) * per]
        base = h[0]
        left.append([round(v - base, 1) for v in h[1:1 + len(OFFSETS)]])
        right.append([round(v - base, 1) for v in h[1 + len(OFFSETS):]])
    out = {"s": [round(x, 1) for x in samples], "lat": OFFSETS, "left": left, "right": right}
    json.dump(out, open(os.path.join(DATA, f"far_{rid}.json"), "w"))
    rel = [v for r in left + right for v in r]
    print(f"{rid}: {len(samples)} places, far land from {min(rel):.0f} to {max(rel):.0f} m against the road")


if __name__ == "__main__":
    for r in sys.argv[1:]:
        main(r)
