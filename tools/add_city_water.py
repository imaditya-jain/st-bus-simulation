#!/usr/bin/env python3
"""
Adds each town's real rivers, streams and canals (OpenStreetMap waterways from corridor_<route>.json) to the route plan,
in the same frame as the town's streets and buildings (fetch_real.city_out: east/north metres from the plan's origin, plus
the end town's offset, plus the plan's shift). The game lays the town's river channel and its water along these lines,
so the Nag runs where Nagpur's streets expect it (beside its embankment roads, under its bridges) instead of straight
across the road.
    python3 tools/add_city_water.py [route ...]      (all plans when none are given; idempotent)
"""
import glob, json, math, os, sys

R_EARTH = 6371000.0
DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "data", "real")


def enu(lat0, lon0):
    k = math.cos(math.radians(lat0))
    return lambda lat, lon: ((lon - lon0) * math.radians(1) * R_EARTH * k, (lat - lat0) * math.radians(1) * R_EARTH)


def seg_dist(p, a, b):
    ax, ay = b[0] - a[0], b[1] - a[1]
    L = ax * ax + ay * ay
    t = 0.0 if L == 0 else max(0.0, min(1.0, ((p[0] - a[0]) * ax + (p[1] - a[1]) * ay) / L))
    return math.hypot(p[0] - a[0] - ax * t, p[1] - a[1] - ay * t)


def main():
    only = set(sys.argv[1:])
    for path in sorted(glob.glob(os.path.join(DIR, "plan_*.json"))):
        rid = os.path.basename(path)[5:-5]
        if only and rid not in only: continue
        corr = os.path.join(DIR, f"corridor_{rid}.json")
        if not os.path.exists(corr): continue
        plan = json.load(open(path, encoding="utf-8"))
        if "city_start" not in plan: continue
        els = json.load(open(corr, encoding="utf-8"))
        P = enu(plan["origin"][0], plan["origin"][1])
        sx, sy = plan.get("shift", [0.0, 0.0])
        pts = plan["points"]
        cum = [0.0]
        for i in range(1, len(pts)): cum.append(cum[-1] + math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]))
        L = cum[-1]
        report = []
        for which, off, s0, s1 in (("city_start", (0.0, 0.0), 0.0, plan["cityStart"] + 350.0),
                                   ("city_end", plan["endOffset"], plan["cityEnd"] - 350.0, L)):
            road = [pts[i][:2] for i in range(len(pts)) if s0 <= cum[i] <= s1][::2]
            out = []
            for e in els:
                t = e.get("tags", {})
                ww = t.get("waterway")
                if ww not in ("river", "stream", "canal", "drain") or not e.get("geometry"): continue
                line = [[round(P(g["lat"], g["lon"])[0] + off[0] + sx, 2), round(P(g["lat"], g["lon"])[1] + off[1] + sy, 2)] for g in e["geometry"]]
                # keep the runs within 1.4 km of the town's part of the road
                run = []
                for q in line:
                    near = min(math.hypot(q[0] - r[0], q[1] - r[1]) for r in road) < 1400.0
                    if near: run.append(q)
                    elif run:
                        if len(run) > 1: out.append({"p": run, "kind": ww, "name": t.get("name", "")})
                        run = []
                if len(run) > 1: out.append({"p": run, "kind": ww, "name": t.get("name", "")})
            plan[which]["water"] = out
            for w in out:
                # where (if anywhere) it crosses our road: the nearest approach to the town's part of the road
                best = min((seg_dist(r, w["p"][k], w["p"][k + 1]), i) for k in range(len(w["p"]) - 1) for i, r in enumerate(road))
                report.append(f"{which[5:]}: {w['kind']} {w['name'] or '-'} {len(w['p'])} pts, nearest the road {best[0]:.0f} m")
        json.dump(plan, open(path, "w", encoding="utf-8"), ensure_ascii=False)
        print(rid, "|", "; ".join(report) if report else "no town waterways")


if __name__ == "__main__":
    main()
