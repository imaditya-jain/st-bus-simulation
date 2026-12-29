#!/usr/bin/env python3
"""
Real-world corridor data for a route (used by fetch_real.py; everything is cached in tools/data/real):
  elevation   SRTM 30 m heights along the road and, on ghats, across the valley (OpenTopoData)      - NASA SRTM, public domain
  corridor    bridges on the road, rivers / streams / railways it crosses, villages beside it,
              land use (farms, forest, orchards, settlements) on both sides (Overpass)              - OpenStreetMap, ODbL
  city        streets, buildings, named places, chowks (named squares and signals), metro viaducts
              and stations, flyovers, within a corridor along the full-size city part of the road  - OpenStreetMap, ODbL
  links       the real driving road between neighbouring towns, for the map (OSRM)
Geometry helpers turn these into game data: bridge ranges and kinds, land-use zones per side, villages with their side.
"""
import json, math, os, time, urllib.parse, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.join(HERE, "data", "real")
UA = "st-bus-sim-tools/1.0 (offline map data for a bus simulator)"
OVERPASS = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter"]
R_EARTH = 6371000.0
OFFLINE = False


def get_json(url, data=None, tries=6):
    wait = 4
    for t in range(tries):
        try:
            req = urllib.request.Request(url, data=data, headers={"User-Agent": UA})
            with urllib.request.urlopen(req, timeout=240) as r:
                return json.loads(r.read().decode("utf-8"))
        except Exception as e:
            print(f"   retry {t + 1} after {wait}s: {str(e)[:90]}")
            time.sleep(wait); wait = min(wait * 2, 60)
    raise RuntimeError("failed: " + url[:100])


def overpass(query):
    body = urllib.parse.urlencode({"data": query}).encode()
    last = None
    for attempt in range(4):
        for url in OVERPASS:
            try:
                return get_json(url, body, tries=2)
            except Exception as e:
                last = e
        time.sleep(30)
    raise last


def cached(name, make):
    p = os.path.join(CACHE, name)
    if os.path.exists(p):
        return json.load(open(p, encoding="utf-8"))
    if OFFLINE:
        raise RuntimeError("not cached: " + name)
    v = make()
    json.dump(v, open(p, "w", encoding="utf-8"), ensure_ascii=False)
    return v


# ----------------------------------------------------------------------------- geometry

def enu(lat0, lon0):
    k = math.cos(math.radians(lat0))
    return lambda lat, lon: ((lon - lon0) * math.radians(1) * R_EARTH * k, (lat - lat0) * math.radians(1) * R_EARTH)


def inv_enu(lat0, lon0):
    k = math.cos(math.radians(lat0))
    return lambda x, y: (lat0 + math.degrees(y / R_EARTH), lon0 + math.degrees(x / (R_EARTH * k)))


def dist(a, b):
    return math.hypot(a[0] - b[0], a[1] - b[1])


class Polyline:
    """A polyline with cumulative length and a coarse grid for fast nearest-point queries."""

    def __init__(self, pts, cell=200.0):
        self.p = pts
        self.cum = [0.0]
        for i in range(1, len(pts)):
            self.cum.append(self.cum[-1] + dist(pts[i - 1], pts[i]))
        self.cell = cell
        self.grid = {}
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            for gx in range(int(math.floor(min(a[0], b[0]) / cell)), int(math.floor(max(a[0], b[0]) / cell)) + 1):
                for gy in range(int(math.floor(min(a[1], b[1]) / cell)), int(math.floor(max(a[1], b[1]) / cell)) + 1):
                    self.grid.setdefault((gx, gy), []).append(i)

    @property
    def length(self):
        return self.cum[-1]

    def project(self, q, radius=None):
        """(along, signed lateral (+ right of travel), distance) of the closest point, searching rings of cells."""
        gx, gy = int(math.floor(q[0] / self.cell)), int(math.floor(q[1] / self.cell))
        best = (1e18, 0, 0.0)
        maxr = 60 if radius is None else int(radius / self.cell) + 1
        for r in range(0, maxr + 1):
            found = False
            for dx in range(-r, r + 1):
                for dy in range(-r, r + 1):
                    if max(abs(dx), abs(dy)) != r:
                        continue
                    for i in self.grid.get((gx + dx, gy + dy), ()):
                        a, b = self.p[i], self.p[i + 1]
                        ab = (b[0] - a[0], b[1] - a[1]); L2 = ab[0] ** 2 + ab[1] ** 2
                        t = 0.0 if L2 < 1e-9 else max(0.0, min(1.0, ((q[0] - a[0]) * ab[0] + (q[1] - a[1]) * ab[1]) / L2))
                        c = (a[0] + ab[0] * t, a[1] + ab[1] * t)
                        d2 = (q[0] - c[0]) ** 2 + (q[1] - c[1]) ** 2
                        if d2 < best[0]:
                            best = (d2, i, t); found = True
            if found and r > 0 and math.sqrt(best[0]) < (r - 1) * self.cell:
                break
        d2, i, t = best
        if d2 >= 1e17:
            return None
        a, b = self.p[i], self.p[i + 1]
        seg = dist(a, b)
        along = self.cum[i] + seg * t
        ab = ((b[0] - a[0]) / max(seg, 1e-9), (b[1] - a[1]) / max(seg, 1e-9))
        cross = ab[0] * (q[1] - a[1]) - ab[1] * (q[0] - a[0])         # + left of travel (x east, y north)
        return along, -cross, math.sqrt(d2)

    def at(self, s):
        s = max(0.0, min(self.length, s))
        lo, hi = 0, len(self.cum) - 1
        while lo < hi:
            mid = (lo + hi) // 2
            if self.cum[mid] < s: lo = mid + 1
            else: hi = mid
        i = max(1, lo)
        a, b = self.p[i - 1], self.p[i]
        seg = self.cum[i] - self.cum[i - 1]
        t = 0.0 if seg < 1e-9 else (s - self.cum[i - 1]) / seg
        d = ((b[0] - a[0]) / max(seg, 1e-9), (b[1] - a[1]) / max(seg, 1e-9))
        return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t), d


def seg_intersect(p1, p2, q1, q2):
    """Parameter t on p1-p2 where it crosses q1-q2, or None."""
    r = (p2[0] - p1[0], p2[1] - p1[1]); s = (q2[0] - q1[0], q2[1] - q1[1])
    den = r[0] * s[1] - r[1] * s[0]
    if abs(den) < 1e-12:
        return None
    qp = (q1[0] - p1[0], q1[1] - p1[1])
    t = (qp[0] * s[1] - qp[1] * s[0]) / den
    u = (qp[0] * r[1] - qp[1] * r[0]) / den
    return t if 0.0 <= t <= 1.0 and 0.0 <= u <= 1.0 else None


def decimate_ll(coords_lonlat, every_m):
    """Route coordinates (lon, lat) thinned to roughly one point per every_m metres, as (lat, lon)."""
    out = [(coords_lonlat[0][1], coords_lonlat[0][0])]
    acc = 0.0
    for i in range(1, len(coords_lonlat)):
        a, b = coords_lonlat[i - 1], coords_lonlat[i]
        k = math.cos(math.radians(a[1]))
        acc += math.hypot((b[0] - a[0]) * k, b[1] - a[1]) * 111320.0
        if acc >= every_m:
            out.append((b[1], b[0])); acc = 0.0
    last = (coords_lonlat[-1][1], coords_lonlat[-1][0])
    if out[-1] != last:
        out.append(last)
    return out


def around_line(latlons, radius):
    return f"around:{radius}," + ",".join(f"{lat:.5f},{lon:.5f}" for lat, lon in latlons)


# ----------------------------------------------------------------------------- elevation (SRTM)

def elevations(name, latlons):
    """SRTM 30 m elevation for each (lat, lon), 100 per request, 1 request a second (OpenTopoData public API)."""
    def make():
        out = []
        for k in range(0, len(latlons), 100):
            chunk = latlons[k:k + 100]
            locs = "|".join(f"{lat:.5f},{lon:.5f}" for lat, lon in chunk)
            r = get_json("https://api.opentopodata.org/v1/srtm30m?locations=" + urllib.parse.quote(locs, safe="|,."))
            vals = [res.get("elevation") for res in r.get("results", [])]
            out += [v if v is not None else (out[-1] if out else 0.0) for v in vals]
            time.sleep(1.1)
        print(f"   {len(out)} SRTM heights")
        return out
    return cached(f"elev_{name}.json", make)


# ----------------------------------------------------------------------------- corridor (Overpass)

def corridor(rid, coords_lonlat):
    """Bridges, crossings, villages and land use along the whole route."""
    def make():
        near = around_line(decimate_ll(coords_lonlat, 400), 30)
        mid = around_line(decimate_ll(coords_lonlat, 700), 350)
        wide = around_line(decimate_ll(coords_lonlat, 2000), 1600)
        q = (f'[out:json][timeout:600];('
             f'way["bridge"]["highway"]({near});'
             f'way["tunnel"]["highway"]({near});'
             f'way["waterway"~"^(river|stream|canal|drain)$"]({near});'
             f'way["railway"~"^(rail|light_rail|subway)$"]({near});'
             f');out geom tags qt;'
             f'node["place"~"^(village|hamlet|town|suburb)$"]({wide});out body qt;'
             f'(way["landuse"~"^(farmland|forest|orchard|meadow|residential|industrial|farmyard|grass|plantation)$"]({mid});'
             f'way["natural"~"^(wood|scrub|grassland|water|heath)$"]({mid});'
             f');out geom tags qt;')
        els = overpass(q).get("elements", [])
        print(f"   corridor {rid}: {len(els)} map elements")
        time.sleep(5)
        return els
    return cached(f"corridor_{rid}.json", make)


def city_corridor(key, stand, line_latlon):
    """Streets, buildings, named places, chowks, metro and flyovers along the full-size city part of the road."""
    def make():
        lat, lon = stand["lat"], stand["lon"]
        line = around_line(line_latlon, 380)
        wideline = around_line(line_latlon, 700)
        q = (f'[out:json][timeout:600];('
             f'way["building"]({line});way["building"](around:700,{lat},{lon});'
             f'way["highway"~"^(trunk|primary|secondary|tertiary|unclassified|residential|living_street|service)$"]({line});'
             f'way["highway"~"^(trunk|primary|secondary|tertiary|unclassified|residential|living_street)$"](around:900,{lat},{lon});'
             f'nwr["name"]["shop"]({line});nwr["name"]["amenity"]({line});nwr["name"]["amenity"](around:700,{lat},{lon});'
             f'nwr["name"]["tourism"]({wideline});nwr["name"]["historic"]({wideline});nwr["name"]["leisure"]({line});'
             f'node["highway"="traffic_signals"]({line});'
             f'nwr["name"~"(Chowk|Square|Circle|Chauk|Chauraha|Naka|Phata|Sq\\\\.|चौक)",i]({wideline});'
             f'nwr["junction"]["name"]({wideline});'
             f'way["railway"~"^(subway|light_rail|monorail|rail)$"]({wideline});'
             f'node["railway"~"^(station|halt)$"]({wideline});'
             f'way["highway"]["bridge"]["layer"]({wideline});'
             f');out geom tags qt;')
        els = overpass(q).get("elements", [])
        print(f"   city corridor {key}: {len(els)} map elements")
        time.sleep(5)
        return els
    return cached(f"citycorr_{key}.json", make)


def osrm_link(a, b, pa, pb):
    def make():
        url = (f"https://router.project-osrm.org/route/v1/driving/{pa[1]:.5f},{pa[0]:.5f};{pb[1]:.5f},{pb[0]:.5f}"
               f"?overview=full&geometries=geojson&steps=true")
        r = get_json(url)["routes"][0]
        refs = {}
        for leg in r["legs"]:
            for st in leg["steps"]:
                ref = st.get("ref") or ""
                if ref:
                    refs[ref] = refs.get(ref, 0.0) + st["distance"]
        time.sleep(1.5)
        return {"km": r["distance"] / 1000.0, "minutes": r["duration"] / 60.0, "coords": r["geometry"]["coordinates"],
                "ref": max(refs, key=refs.get) if refs else ""}
    return cached(f"link_{a}_{b}.json", make)


# ----------------------------------------------------------------------------- interpretation

def _tags(e):
    return e.get("tags", {})


def _geom_xy(e, P):
    return [P(g["lat"], g["lon"]) for g in e.get("geometry", [])]


def find_tunnels(els, P, route):
    """Road tunnels along the route (tunnel=yes / building_passage excluded): [{d0, d1, name, mr}] in real metres along it.
    Both carriageways' bores are mapped as separate ways: they merge into one range."""
    raw = []
    for e in els:
        t = _tags(e)
        if e.get("type") != "way" or "highway" not in t or t.get("tunnel") not in ("yes", "avalanche_protector"):
            continue
        g = _geom_xy(e, P)
        if len(g) < 2:
            continue
        pr = [route.project(p, 100) for p in g]
        if any(x is None or x[2] > 40 for x in pr):
            continue
        d0, d1 = min(x[0] for x in pr), max(x[0] for x in pr)
        L = sum(dist(g[i], g[i + 1]) for i in range(len(g) - 1))
        # (a way that projects onto two far-apart stretches of the route is not one tunnel along it)
        if d1 - d0 < 0.6 * L or d1 - d0 < 60 or d1 - d0 > 1.4 * L + 50:
            continue
        raw.append([d0, d1, t.get("tunnel:name", t.get("name", "")) if t.get("tunnel:name") else "", t.get("tunnel:name:mr", "")])
    raw.sort()
    out = []
    for d0, d1, name, mr in raw:
        if out and d0 - out[-1]["d1"] < 60:
            out[-1]["d1"] = max(out[-1]["d1"], d1)
            out[-1]["name"] = out[-1]["name"] or name; out[-1]["mr"] = out[-1]["mr"] or mr
        else:
            out.append({"d0": d0, "d1": d1, "name": name, "mr": mr})
    return out


def find_bridges(els, P, route):
    """Bridges along the road: (d0, d1, kind, name, nameMr) in real metres along the route."""
    raw = []
    for e in els:
        t = _tags(e)
        if e.get("type") != "way" or "bridge" not in t or "highway" not in t or t.get("bridge") == "no":
            continue
        g = _geom_xy(e, P)
        if len(g) < 2:
            continue
        pr = [route.project(p, 100) for p in g]
        if any(x is None or x[2] > 28 for x in pr):
            continue
        d0, d1 = min(x[0] for x in pr), max(x[0] for x in pr)
        L = sum(dist(g[i], g[i + 1]) for i in range(len(g) - 1))
        if d1 - d0 < 0.6 * L or d1 - d0 < 8:
            continue
        raw.append([d0, d1])
    raw.sort()
    merged = []
    for d0, d1 in raw:
        if merged and d0 - merged[-1][1] < 35:
            merged[-1][1] = max(merged[-1][1], d1)
        else:
            merged.append([d0, d1])

    # what each bridge crosses: rivers, streams, railways, another road
    crossings = []
    for e in els:
        t = _tags(e)
        kind = None
        if "waterway" in t:
            kind = "river" if t["waterway"] == "river" else "canal" if t["waterway"] == "canal" else "nala"
        elif t.get("railway") in ("rail", "light_rail", "subway"):
            kind = "rail"
        if kind is None or e.get("type") != "way":
            continue
        g = _geom_xy(e, P)
        for i in range(len(g) - 1):
            pr = route.project(g[i], 400)
            if pr is None or pr[2] > 400:
                continue
            j0 = max(0, _index_at(route, pr[0] - 500)); j1 = min(len(route.p) - 2, _index_at(route, pr[0] + 500))
            for j in range(j0, j1 + 1):
                tt = seg_intersect(route.p[j], route.p[j + 1], g[i], g[i + 1])
                if tt is not None:
                    d = route.cum[j] + tt * (route.cum[j + 1] - route.cum[j])
                    crossings.append((d, kind, t.get("name", ""), t.get("name:mr", ""), t.get("bridge", "") == "yes"))
    crossings.sort()
    rank = {"river": 0, "rail": 1, "canal": 2, "nala": 3}
    out = []
    for d0, d1 in merged:
        inside = [c for c in crossings if d0 - 25 <= c[0] <= d1 + 25 and not (c[1] == "rail" and c[4])]
        if inside:
            c = min(inside, key=lambda c: (rank[c[1]], -len(c[2])))
            out.append({"d0": d0, "d1": d1, "kind": c[1], "name": c[2], "mr": c[3]})
        else:
            out.append({"d0": d0, "d1": d1, "kind": "road", "name": "", "mr": ""})
    # named rivers the map crosses without a mapped road bridge: a bridge of a sensible length
    for d, kind, name, mr, _ in crossings:
        if kind not in ("river", "canal") or any(b["d0"] - 60 <= d <= b["d1"] + 60 for b in out):
            continue
        half = 45.0 if kind == "river" else 14.0
        out.append({"d0": d - half, "d1": d + half, "kind": kind, "name": name, "mr": mr})
    # railway lines crossed at grade or under a rail bridge (a rail over-bridge above the road)
    for d, kind, name, mr, rail_bridge in crossings:
        if kind != "rail" or any(b["d0"] - 40 <= d <= b["d1"] + 40 for b in out):
            continue
        out.append({"d0": d - 6, "d1": d + 6, "kind": "rail_over" if rail_bridge else "level_crossing", "name": name, "mr": mr})
    out.sort(key=lambda b: b["d0"])
    return out


def _index_at(route, s):
    lo, hi = 0, len(route.cum) - 1
    while lo < hi:
        mid = (lo + hi) // 2
        if route.cum[mid] < s: lo = mid + 1
        else: hi = mid
    return lo


def find_villages(els, P, route, skip_ranges):
    out, seen = [], set()
    for e in els:
        t = _tags(e)
        if e.get("type") != "node" or "place" not in t or not t.get("name"):
            continue
        q = P(e["lat"], e["lon"])
        pr = route.project(q, 2500)
        if pr is None or pr[2] > 1600:
            continue
        d, lat, off = pr
        if any(a <= d <= b for a, b in skip_ranges):
            continue
        key = t["name"].lower()
        if key in seen:
            continue
        seen.add(key)
        out.append({"d": d, "lateral": lat, "name": t["name"], "mr": t.get("name:mr", ""), "kind": t["place"]})
    out.sort(key=lambda v: v["d"])
    return out


ZONE = {"open": 0, "farm": 1, "forest": 2, "orchard": 3, "village": 4, "water": 5}


def _poly_class(t):
    lu, nat = t.get("landuse", ""), t.get("natural", "")
    if nat == "water": return "water"
    if lu in ("forest",) or nat == "wood": return "forest"
    if lu in ("orchard", "plantation"): return "orchard"
    if lu in ("farmland", "farmyard", "meadow"): return "farm"
    if lu in ("residential", "industrial"): return "village"
    if nat in ("scrub", "heath", "grassland") or lu == "grass": return "open"
    return None


def _inside(pt, poly):
    x, y = pt; inside = False
    n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]; x2, y2 = poly[(i + 1) % n]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1 + 1e-12) + x1:
            inside = not inside
    return inside


def land_zones(els, P, route, step=100.0):
    """Per `step` metres of real road: what lies on the left and right (farm, forest, orchard, village, water, open)."""
    polys = []
    cell = 500.0
    grid = {}
    for e in els:
        if e.get("type") != "way":
            continue
        c = _poly_class(_tags(e))
        if c is None:
            continue
        g = _geom_xy(e, P)
        if len(g) < 4:
            continue
        xs, ys = [p[0] for p in g], [p[1] for p in g]
        idx = len(polys)
        polys.append((c, g, (min(xs), min(ys), max(xs), max(ys))))
        for gx in range(int(min(xs) // cell), int(max(xs) // cell) + 1):
            for gy in range(int(min(ys) // cell), int(max(ys) // cell) + 1):
                grid.setdefault((gx, gy), []).append(idx)
    prio = {"water": 6, "village": 5, "forest": 4, "orchard": 3, "farm": 2, "open": 1}

    def classify(pt):
        best = None
        for idx in grid.get((int(pt[0] // cell), int(pt[1] // cell)), ()):
            c, g, bb = polys[idx]
            if not (bb[0] <= pt[0] <= bb[2] and bb[1] <= pt[1] <= bb[3]):
                continue
            if _inside(pt, g) and (best is None or prio[c] > prio[best]):
                best = c
        return best

    out = []
    s = 0.0
    while s <= route.length:
        p, d = route.at(s)
        right = (d[1], -d[0])
        row = []
        for side in (-1, 1):
            votes = {}
            for off in (45.0, 120.0, 220.0):
                c = classify((p[0] + right[0] * off * side, p[1] + right[1] * off * side))
                if c: votes[c] = votes.get(c, 0) + 1
            row.append(max(votes, key=votes.get) if votes else None)
        out.append(row)
        s += step
    return out
