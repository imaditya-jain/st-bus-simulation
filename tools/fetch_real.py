#!/usr/bin/env python3
"""
Downloads the real-world data the routes are built from (run rarely; results are cached in tools/data/real):
  places   town centres (Nominatim geocoder)                                       - OpenStreetMap, ODbL
  stands   the MSRTC bus station of each town (amenity=bus_station, Overpass)     - OpenStreetMap, ODbL
  routes   the real driving route between two stands through the real stops (OSRM) - OpenStreetMap, ODbL
  cities   streets, building footprints (with floor counts) and named shops / landmarks within ~1 km of each
           stand along the route (Overpass)                                         - OpenStreetMap, ODbL
Then compresses each route for the game: the city parts stay at full size (real streets), the highway between
them is shortened (keeping its real bends) and corners are rounded so a bus can take them.
The game credits must say "Map data © OpenStreetMap contributors".
Usage: python3 tools/fetch_real.py [--offline]     (--offline: only recompute the game plans from the cache)
"""
import json, math, os, sys, time, urllib.parse, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.join(HERE, "data", "real")
os.makedirs(CACHE, exist_ok=True)
UA = "st-bus-sim-tools/1.0 (offline map data for a bus simulator)"
OFFLINE = "--offline" in sys.argv
OVERPASS = ["https://overpass-api.de/api/interpreter", "https://overpass.private.coffee/api/interpreter"]

# ----------------------------------------------------------------------------- what to fetch
# approximate centres (lat, lon); refined to the town's OpenStreetMap place node (name, within 25 km)
APPROX = {
    "NAGPUR": (21.146, 79.088), "WARDHA": (20.745, 78.602), "AMRAVATI": (20.937, 77.779), "BUTIBORI": (20.93, 78.94),
    "SELOO": (20.83, 78.71), "KONDHALI": (21.14, 78.64), "KARANJA_GHADGE": (21.07, 78.37), "TALEGAON": (21.02, 78.25),
    "PULGAON": (20.726, 78.318), "DHAMANGAON": (20.79, 78.13), "HINGANGHAT": (20.548, 78.84), "JAM": (20.66, 78.88),
    "AKOLA": (20.702, 77.008), "BADNERA": (20.856, 77.733), "MURTIZAPUR": (20.733, 77.367), "WASHIM": (20.11, 77.135),
    "KARANJA": (20.482, 77.489), "MANGRULPIR": (20.31, 77.34), "MANORA": (20.22, 77.55), "MALEGAON": (20.26, 77.0),
    "RISOD": (19.97, 76.78), "MEDSHI": (20.327, 76.942), "PARATWADA": (21.30, 77.51), "CHIKHALDARA": (21.40, 77.32),
    "PUNE": (18.501, 73.863), "LONAVALA": (18.75, 73.41), "KHOPOLI": (18.79, 73.34), "TALEGAON_DABHADE": (18.734, 73.673),
    "KHANDALA": (18.755, 73.377),
    # Samruddhi Mahamarg towns west of Vidarbha
    "MEHKAR": (20.150, 76.570), "JALNA": (19.841, 75.886), "SAMBHAJINAGAR": (19.877, 75.330),
    "SHIRDI": (19.766, 74.477), "IGATPURI": (19.695, 73.563), "THANE": (19.186, 72.976),
}
# the name to look for in OpenStreetMap (regular expression)
OSM_NAME = {"KARANJA_GHADGE": "Karanja", "TALEGAON": "Talegaon", "DHAMANGAON": "Dhamangaon", "KARANJA": "Karanja",
            "MALEGAON": "Malegaon", "PUNE": "Swargate", "TALEGAON_DABHADE": "Talegaon Dabhade", "SELOO": "(Seloo|Selu)$",
            "JAM": "Jam$", "MURTIZAPUR": "(Murtizapur|Murtajapur|Murtijapur)", "MANGRULPIR": "(Mangrulpir|Mangrul Pir|Mangrulpeer|Mangarulpir)",
            "SAMBHAJINAGAR": "(Chhatrapati Sambhajinagar|Sambhajinagar|Aurangabad)$", "JALNA": "Jalna$", "MEHKAR": "Mehkar$",
            "SHIRDI": "Shirdi$", "IGATPURI": "Igatpuri$", "THANE": "Thane$"}

TOWNS = {  # id: (search text, Marathi)
    "NAGPUR": ("Nagpur", "नागपूर"), "WARDHA": ("Wardha", "वर्धा"), "AMRAVATI": ("Amravati", "अमरावती"),
    "BUTIBORI": ("Butibori", "बुटीबोरी"), "SELOO": ("Seloo, Wardha", "सेलू"), "KONDHALI": ("Kondhali", "कोंढाळी"),
    "KARANJA_GHADGE": ("Karanja Ghadge", "कारंजा (घाडगे)"), "TALEGAON": ("Talegaon Shyamji Pant", "तळेगाव"),
    "PULGAON": ("Pulgaon", "पुलगाव"), "DHAMANGAON": ("Dhamangaon Railway", "धामणगाव"),
    "HINGANGHAT": ("Hinganghat", "हिंगणघाट"), "JAM": ("Jam, Wardha", "जाम"),
    "AKOLA": ("Akola", "अकोला"), "BADNERA": ("Badnera", "बडनेरा"), "MURTIZAPUR": ("Murtizapur", "मूर्तिजापूर"),
    "WASHIM": ("Washim", "वाशिम"), "KARANJA": ("Karanja Lad", "कारंजा (लाड)"), "MANGRULPIR": ("Mangrulpir", "मंगरूळपीर"),
    "MANORA": ("Manora, Washim", "मानोरा"), "MALEGAON": ("Malegaon Jahangir, Washim", "मालेगाव"), "RISOD": ("Risod", "रिसोड"),
    "MEDSHI": ("Medshi", "मेडशी"), "PARATWADA": ("Paratwada", "परतवाडा"), "CHIKHALDARA": ("Chikhaldara", "चिखलदरा"),
    "PUNE": ("Swargate, Pune", "पुणे"), "LONAVALA": ("Lonavala", "लोणावळा"), "KHOPOLI": ("Khopoli", "खोपोली"),
    "TALEGAON_DABHADE": ("Talegaon Dabhade", "तळेगाव दाभाडे"), "KHANDALA": ("Khandala", "खंडाळा"),
    "MEHKAR": ("Mehkar", "मेहकर"), "JALNA": ("Jalna", "जालना"), "SAMBHAJINAGAR": ("Chhatrapati Sambhajinagar", "छत्रपती संभाजीनगर"),
    "SHIRDI": ("Shirdi", "शिर्डी"), "IGATPURI": ("Igatpuri", "इगतपुरी"), "THANE": ("Thane", "ठाणे"),
}

# id, from, to, stops on the way (also OSRM via points), real road name, kind, city metres kept full size at each end
ROUTES = [
    ("nagpur_wardha", "NAGPUR", "WARDHA", ["BUTIBORI", "SELOO"], "State road", "state", 1100),
    ("nagpur_wardha_samruddhi", "NAGPUR", "WARDHA", [], "Samruddhi Mahamarg", "expressway", 1100),
    # the Samruddhi Mahamarg on from Wardha, west across Vidarbha (past Pulgaon) to the Karanja (Lad) interchange
    ("wardha_karanja_samruddhi", "WARDHA", "KARANJA", [], "Samruddhi Mahamarg", "expressway", 1000),
    # on west into Marathwada: past the Malegaon and Mehkar interchanges to Jalna, then to Chhatrapati Sambhajinagar
    ("karanja_jalna_samruddhi", "KARANJA", "JALNA", [], "Samruddhi Mahamarg", "expressway", 1000),
    ("jalna_sambhajinagar_samruddhi", "JALNA", "SAMBHAJINAGAR", [], "Samruddhi Mahamarg", "expressway", 1100),
    # west to the Shirdi interchange, down the Sahyadri edge to Igatpuri, then through the Kasara ghat tunnels to Thane
    ("sambhajinagar_shirdi_samruddhi", "SAMBHAJINAGAR", "SHIRDI", [], "Samruddhi Mahamarg", "expressway", 1000),
    ("shirdi_igatpuri_samruddhi", "SHIRDI", "IGATPURI", [], "Samruddhi Mahamarg", "expressway", 1000),
    ("igatpuri_thane_samruddhi", "IGATPURI", "THANE", [], "Samruddhi Mahamarg", "expressway", 1200),
    ("nagpur_amravati", "NAGPUR", "AMRAVATI", ["KONDHALI", "KARANJA_GHADGE", "TALEGAON"], "NH 53 (old NH 6)", "nh4", 1100),
    ("wardha_amravati", "WARDHA", "AMRAVATI", ["PULGAON", "DHAMANGAON"], "State road", "state", 1000),
    ("nagpur_hinganghat", "NAGPUR", "HINGANGHAT", ["BUTIBORI", "JAM"], "NH 44 (old NH 7)", "nh4", 1000),
    ("amravati_akola", "AMRAVATI", "AKOLA", ["BADNERA", "MURTIZAPUR"], "NH 53 (old NH 6)", "nh4", 1000),
    ("amravati_karanja", "AMRAVATI", "KARANJA", ["BADNERA"], "State road via Badnera", "state", 900),
    ("akola_washim", "AKOLA", "WASHIM", ["MEDSHI", "MALEGAON"], "NH 161", "state", 900),
    ("karanja_washim", "KARANJA", "WASHIM", ["MANGRULPIR"], "State road", "state", 800),
    ("washim_risod", "WASHIM", "RISOD", [], "State road", "rural", 800),
    ("karanja_manora", "KARANJA", "MANORA", [], "District road", "rural", 700),
    ("amravati_chikhaldara", "AMRAVATI", "CHIKHALDARA", ["PARATWADA"], "Melghat ghat road", "ghat", 900),
    ("pune_khopoli", "PUNE", "KHOPOLI", ["TALEGAON_DABHADE", "LONAVALA", "KHANDALA"], "Old Mumbai-Pune highway (Khandala ghat)", "ghat", 1100),
]

# ----------------------------------------------------------------------------- http helpers
def get_json(url, data=None, tries=6):
    wait = 4
    for t in range(tries):
        try:
            req = urllib.request.Request(url, data=data, headers={"User-Agent": UA})
            with urllib.request.urlopen(req, timeout=180) as r:
                txt = r.read().decode("utf-8")
            return json.loads(txt)
        except Exception as e:
            print(f"   retry {t + 1} after {wait}s: {str(e)[:80]}")
            time.sleep(wait); wait = min(wait * 2, 60)
    raise RuntimeError("failed: " + url[:100])

def overpass(query):
    body = urllib.parse.urlencode({"data": query}).encode()
    last = None
    for attempt in range(3):
        for url in OVERPASS:
            try:
                return get_json(url, body, tries=2)
            except Exception as e:
                last = e
        time.sleep(20)
    raise last

def cached(name, make):
    p = os.path.join(CACHE, name)
    if os.path.exists(p): return json.load(open(p, encoding="utf-8"))
    if OFFLINE: raise RuntimeError("not cached: " + name)
    v = make()
    json.dump(v, open(p, "w", encoding="utf-8"), ensure_ascii=False)
    return v

# ----------------------------------------------------------------------------- geometry
R_EARTH = 6371000.0
def enu(lat0, lon0):
    k = math.cos(math.radians(lat0))
    return lambda lat, lon: ((lon - lon0) * math.radians(1) * R_EARTH * k, (lat - lat0) * math.radians(1) * R_EARTH)

def dist(a, b): return math.hypot(a[0] - b[0], a[1] - b[1])

def resample(pts, step):
    out = [pts[0]]; carry = 0.0
    for i in range(1, len(pts)):
        a, b = pts[i - 1], pts[i]; seg = dist(a, b)
        t = step - carry
        while t <= seg and seg > 0:
            out.append((a[0] + (b[0] - a[0]) * t / seg, a[1] + (b[1] - a[1]) * t / seg)); t += step
        carry = seg - (t - step)
    return out

def rdp(pts, tol):
    if len(pts) < 3: return pts
    a, b = pts[0], pts[-1]; dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy)
    idx, dm = 0, 0.0
    for i in range(1, len(pts) - 1):
        p = pts[i]
        d = abs(dy * p[0] - dx * p[1] + b[0] * a[1] - b[1] * a[0]) / L if L > 1e-9 else dist(p, a)
        if d > dm: idx, dm = i, d
    if dm > tol: return rdp(pts[:idx + 1], tol)[:-1] + rdp(pts[idx:], tol)
    return [a, b]

def fillet(W, radius_of):
    """Round every corner of polyline W; radius_of(i) gives the wanted radius at corner i."""
    out = [W[0]]
    for i in range(1, len(W) - 1):
        P = W[i]; a = (P[0] - W[i - 1][0], P[1] - W[i - 1][1]); b = (W[i + 1][0] - P[0], W[i + 1][1] - P[1])
        la, lb = math.hypot(*a), math.hypot(*b)
        if la < 1e-6 or lb < 1e-6: continue
        a = (a[0] / la, a[1] / la); b = (b[0] / lb, b[1] / lb)
        th = math.acos(max(-1, min(1, a[0] * b[0] + a[1] * b[1])))
        if th < 0.01: out.append(P); continue
        R = radius_of(i)
        T = min(R * math.tan(th / 2), la * 0.5, lb * 0.5)
        r = T / math.tan(th / 2)
        p1 = (P[0] - a[0] * T, P[1] - a[1] * T); p2 = (P[0] + b[0] * T, P[1] + b[1] * T)
        d = b[0] * a[0] + b[1] * a[1]; n = (b[0] - d * a[0], b[1] - d * a[1]); ln = math.hypot(*n); n = (n[0] / ln, n[1] / ln)
        c = (p1[0] + n[0] * r, p1[1] + n[1] * r)
        u1 = ((p1[0] - c[0]) / r, (p1[1] - c[1]) / r); u2 = ((p2[0] - c[0]) / r, (p2[1] - c[1]) / r)
        ang = math.atan2(u1[0] * u2[1] - u1[1] * u2[0], u1[0] * u2[0] + u1[1] * u2[1])
        a0 = math.atan2(u1[1], u1[0]); steps = max(2, int(abs(ang) * r / 1.0))
        out.append(p1)
        for k in range(1, steps): t = a0 + ang * k / steps; out.append((c[0] + r * math.cos(t), c[1] + r * math.sin(t)))
        out.append(p2)
    out.append(W[-1])
    return out

def cumulative(pts):
    c = [0.0]
    for i in range(1, len(pts)): c.append(c[-1] + dist(pts[i - 1], pts[i]))
    return c

def nearest_along(pts, cum, q):
    best, bi = 1e18, 0
    for i, p in enumerate(pts):
        d = (p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2
        if d < best: best, bi = d, i
    return cum[bi], math.sqrt(best)

# ----------------------------------------------------------------------------- fetching
def geocode_all():
    """Town centres = the OpenStreetMap place node of that name closest to the approximate centre (one query)."""
    def make():
        names = sorted({OSM_NAME.get(t, TOWNS[t][0].split(",")[0]).replace("$", "") for t in TOWNS})
        regex = "^(" + "|".join(names) + ")"
        q = f'[out:json][timeout:120];node["place"~"^(city|town|village|suburb|neighbourhood|quarter)$"]["name"~"{regex}"](17.5,72.5,22.3,81.0);out;'
        els = overpass(q).get("elements", [])
        print(f"   {len(els)} place nodes")
        rank = {"city": 0, "town": 1, "suburb": 2, "village": 3, "quarter": 3, "neighbourhood": 4}
        out = {}
        import re
        for tid in TOWNS:
            alat, alon = APPROX[tid]
            pat = re.compile("^(" + OSM_NAME.get(tid, TOWNS[tid][0].split(",")[0]) + ")", re.I)
            best, bs = None, 1e18
            for e in els:
                if not pat.match(e.get("tags", {}).get("name", "")): continue
                d = dist(enu(alat, alon)(e["lat"], e["lon"]), (0, 0))
                if d > 25000: continue
                sc = d + 3000 * rank.get(e["tags"].get("place"), 5)
                if sc < bs: best, bs = e, sc
            if best is None:
                out[tid] = {"lat": alat, "lon": alon, "name": "(approximate)"}
            else:
                out[tid] = {"lat": best["lat"], "lon": best["lon"], "name": best["tags"].get("name", "") + " / " + best["tags"].get("place", "")}
            print("  ", tid, round(out[tid]["lat"], 4), round(out[tid]["lon"], 4), out[tid]["name"])
        return out
    v = cached("places.json", make)
    # towns added since the cache was made: looked up and merged in (the towns already there stay exactly as they were)
    missing = [t for t in TOWNS if t not in v]
    if missing and not OFFLINE:
        fresh = make()
        for t in missing: v[t] = fresh[t]
        json.dump(v, open(os.path.join(CACHE, "places.json"), "w", encoding="utf-8"), ensure_ascii=False)
    return v

# corrections where the map's own tags pick the wrong station (e.g. a city-bus stop instead of the MSRTC stand)
STAND_OVERRIDE = {"NAGPUR": {"lat": 21.13907, "lon": 79.09668, "name": "Nagpur Main Bus Stand (Ganeshpeth)"}}

def stands(places, ids):
    st = _stands(places, ids)
    st.update(STAND_OVERRIDE)
    return st

def _stands(places, ids):
    def make(ids=ids):
        out = {}
        for tid in ids:
            p = places[tid]
            q = f'[out:json][timeout:60];nwr["amenity"="bus_station"](around:4500,{p["lat"]},{p["lon"]});out center tags;'
            els = overpass(q).get("elements", [])
            best, score = None, -1e9
            for e in els:
                c = e.get("center") or {"lat": e.get("lat"), "lon": e.get("lon")}
                if c["lat"] is None: continue
                name = (e.get("tags", {}).get("name", "") + " " + e.get("tags", {}).get("operator", "")).lower()
                s = -dist(enu(p["lat"], p["lon"])(c["lat"], c["lon"]), (0, 0)) / 1000.0
                for w, kw in ((3, "msrtc"), (2, "main bus"), (2, "bus stand"), (2, "st stand"), (2, "cbs"), (2, "central"), (1, "bus station"), (3, "ganeshpeth"), (3, "swargate")):
                    if kw in name: s += w
                if "private" in name or "travels" in name: s -= 4
                if s > score: best, score = {"lat": c["lat"], "lon": c["lon"], "name": e.get("tags", {}).get("name", "")}, s
            out[tid] = best or {"lat": p["lat"], "lon": p["lon"], "name": ""}
            print("   stand", tid, out[tid]["name"], round(out[tid]["lat"], 5), round(out[tid]["lon"], 5))
            time.sleep(2)
        return out
    v = cached("stands.json", make)
    # stands of towns added since the cache was made: found and merged in (the others stay as they were)
    missing = [t for t in ids if t not in v]
    if missing and not OFFLINE:
        v.update(make(missing))
        json.dump(v, open(os.path.join(CACHE, "stands.json"), "w", encoding="utf-8"), ensure_ascii=False)
    return v

def samruddhi_vias():
    def make():
        q = '[out:json][timeout:90];way["highway"="motorway"](20.70,78.55,21.15,79.10);out geom;'
        pts = []
        for e in overpass(q).get("elements", []):
            if "samruddhi" not in json.dumps(e.get("tags", {})).lower(): continue
            g = e.get("geometry", [])
            if len(g) < 2 or g[0]["lon"] <= g[-1]["lon"]: continue        # westbound carriageway only (Nagpur -> Wardha)
            pts += [(p["lat"], p["lon"]) for p in g]
        pts.sort(key=lambda x: -x[1])           # east (Nagpur) to west
        if not pts: return []
        pick = [pts[int(len(pts) * f)] for f in (0.15, 0.5, 0.85)]
        print("   samruddhi via points", pick)
        return pick
    return cached("samruddhi_vias.json", make)

def samruddhi_route_vias(rid, a, b):
    """Via points on the Samruddhi Mahamarg between two towns (a, b: (lat, lon)), on the carriageway that runs from a to
    b, spread along it, so the driving route joins the expressway at the interchange nearest a and leaves it at the one
    nearest b (tools/data/real/samruddhi_vias_<rid>.json). Each via is (lat, lon, bearing): the carriageway's direction
    of travel there (motorway ways are drawn in their one-way direction), passed to OSRM so it snaps the via to that
    carriageway (a via snapped to the other one sent the route on to the next interchange and back: U-turn detours)."""
    def make():
        pad = 0.18
        s0, w0, n0, e0 = min(a[0], b[0]) - pad, min(a[1], b[1]) - pad, max(a[0], b[0]) + pad, max(a[1], b[1]) + pad
        q = f'[out:json][timeout:120];way["highway"="motorway"]({s0},{w0},{n0},{e0});out geom;'
        k = math.cos(math.radians((a[0] + b[0]) * 0.5))
        ab = ((b[1] - a[1]) * k, b[0] - a[0])
        pts = []
        for e in overpass(q).get("elements", []):
            if "samruddhi" not in json.dumps(e.get("tags", {})).lower(): continue
            g = e.get("geometry", [])
            for i in range(len(g) - 1):
                d = ((g[i + 1]["lon"] - g[i]["lon"]) * k, g[i + 1]["lat"] - g[i]["lat"])
                L = math.hypot(*d)
                if L < 1e-6: continue
                # the carriageway heading from a towards b here (its direction against the a -> b line)
                if (d[0] * ab[0] + d[1] * ab[1]) / (L * math.hypot(*ab)) < 0.35: continue
                brg = (math.degrees(math.atan2(d[0], d[1])) + 360.0) % 360.0
                pts.append((g[i]["lat"], g[i]["lon"], round(brg)))
        # keep what lies between the two towns along the line a -> b, ordered from a
        ax, ay = a[1], a[0]; dx, dy = b[1] - a[1], b[0] - a[0]; L2 = dx * dx + dy * dy
        proj = [(((p[1] - ax) * dx + (p[0] - ay) * dy) / L2, p) for p in pts]
        proj = sorted([q for q in proj if 0.06 < q[0] < 0.94])
        if not proj: return []
        pick = [proj[int(len(proj) * f)][1] for f in (0.1, 0.3, 0.5, 0.7, 0.9)]
        print("   samruddhi via points", pick)
        return pick
    return cached(f"samruddhi_vias_{rid}.json", make)

def osrm(points):
    """points: (lat, lon) or (lat, lon, bearing) - a bearing makes OSRM snap that point to a road heading that way."""
    coords = ";".join(f"{p[1]:.6f},{p[0]:.6f}" for p in points)
    url = f"https://router.project-osrm.org/route/v1/driving/{coords}?overview=full&geometries=geojson"
    if any(len(p) > 2 for p in points):
        url += "&bearings=" + ";".join(f"{int(p[2])},40" if len(p) > 2 else "" for p in points)
    r = get_json(url)
    rt = r["routes"][0]
    return {"km": rt["distance"] / 1000.0, "minutes": rt["duration"] / 60.0, "coords": rt["geometry"]["coordinates"]}

def city(tid, stand, route_ll, which):
    """Streets, buildings and named places within ~900 m of the stand, near the route's first/last kilometre."""
    def make():
        lat, lon = stand["lat"], stand["lon"]
        q = (f'[out:json][timeout:120];('
             f'way["building"](around:900,{lat},{lon});'
             f'way["highway"~"^(trunk|primary|secondary|tertiary|unclassified|residential|living_street)$"](around:1000,{lat},{lon});'
             f'nwr["name"]["shop"](around:900,{lat},{lon});nwr["name"]["amenity"](around:900,{lat},{lon});'
             f'nwr["name"]["tourism"](around:1200,{lat},{lon});nwr["name"]["historic"](around:1200,{lat},{lon});'
             f'nwr["name"]["leisure"](around:900,{lat},{lon});'
             f');out geom tags;')
        els = overpass(q).get("elements", [])
        print(f"   city {tid}: {len(els)} map elements")
        time.sleep(3)
        return els
    return cached(f"city_{tid}.json", make)

# ----------------------------------------------------------------------------- game plan
import real_world as RW

M_PER_KM = 180.0          # game metres per real kilometre overall (open road about 1:8); cities, ghats, bridges, stops are 1:1
CITY_FULL = {"NAGPUR": 3600, "PUNE": 3400, "AMRAVATI": 2600, "AKOLA": 2300, "WARDHA": 1900, "WASHIM": 1600,
             "HINGANGHAT": 1600, "KARANJA": 1300, "KHOPOLI": 1100, "THANE": 2600, "SHIRDI": 1400, "IGATPURI": 1100}
GHAT_FULL = 7500.0        # the last part of a ghat route kept at full size (the climb / descent)
STOP_FULL = 280.0         # each side of a stop on the way
BRIDGE_PAD = 80.0         # approach kept at full size each side of a bridge
OVER_RAMP = 210.0         # ramps of a road over-bridge (railway or road below): 7.5 m rise at about 3.6 %
# IRC-style geometry by road class: ruling radius, smoothing tolerance (game metres) and minimum straight between curves
KIND_RADIUS = {"expressway": 700.0, "nh4": 380.0, "state": 240.0, "rural": 200.0, "ghat": 230.0}
KIND_TOL = {"expressway": 24.0, "nh4": 16.0, "state": 12.0, "rural": 9.0, "ghat": 10.0}
CITY_RADIUS, GHAT_RADIUS, MIN_STRAIGHT = 36.0, 32.0, 70.0   # town corners 36 m: two 12 m buses can turn side by side
GRADE = {"road": 0.045, "ghat": 0.075, "city": 0.035}
MAX_COMPRESSION = 9.0


class Ranges:
    def __init__(self, rs):
        rs = sorted([list(r) for r in rs if r[1] > r[0]])
        out = []
        for a, b in rs:
            if out and a <= out[-1][1]: out[-1][1] = max(out[-1][1], b)
            else: out.append([a, b])
        self.r = out

    def has(self, d): return any(a <= d <= b for a, b in self.r)
    def total(self, lo, hi): return sum(max(0.0, min(b, hi) - max(a, lo)) for a, b in self.r)


def interp(xs, ys, x):
    if x <= xs[0]: return ys[0]
    if x >= xs[-1]: return ys[-1]
    lo, hi = 0, len(xs) - 1
    while hi - lo > 1:
        m = (lo + hi) // 2
        if xs[m] <= x: lo = m
        else: hi = m
    t = (x - xs[lo]) / max(xs[hi] - xs[lo], 1e-9)
    return ys[lo] + (ys[hi] - ys[lo]) * t


def corner_tangent(W, i, R):
    P = W[i]; a = (P[0] - W[i - 1][0], P[1] - W[i - 1][1]); b = (W[i + 1][0] - P[0], W[i + 1][1] - P[1])
    la, lb = math.hypot(*a), math.hypot(*b)
    if la < 1e-6 or lb < 1e-6: return 0.0, 0.0
    c = max(-1.0, min(1.0, (a[0] * b[0] + a[1] * b[1]) / (la * lb)))
    th = math.acos(c)
    return R * math.tan(th / 2), th


def smooth_route(game, zone, kind):
    """
    Curvature-limited alignment: each zone run is simplified (tight tolerance in cities and on ghats, wide on the
    highway so small wiggles vanish), then corners that cannot be rounded to the ruling radius with a minimum straight
    between them are merged, then every corner is filleted to its radius. Returns points at 2 m spacing.
    """
    runs, i0 = [], 0
    for i in range(1, len(game) + 1):
        if i == len(game) or zone[i] != zone[i0]:
            runs.append((i0, i - 1, zone[i0])); i0 = i
    W, Z = [], []
    for a, b, z in runs:
        tol = 3.0 if z == "city" else 2.5 if z == "ghat" else KIND_TOL[kind]
        seg = rdp(game[a:b + 1], tol) if b > a else [game[a]]
        if W: seg = seg[1:]
        W += seg; Z += [z] * len(seg)

    def radius(z): return CITY_RADIUS if z == "city" else GHAT_RADIUS if z == "ghat" else KIND_RADIUS[kind]

    # drop near-straight vertices on the open road
    k = 1
    while k < len(W) - 1:
        if Z[k] == "road":
            _, th = corner_tangent(W, k, 1.0)
            if th < math.radians(1.2): del W[k]; del Z[k]; continue
        k += 1
    # merge corners that do not fit
    for _ in range(20000):
        worst, wk = 0.0, -1
        for j in range(len(W) - 1):
            Tj = corner_tangent(W, j, radius(Z[j]))[0] if 0 < j < len(W) - 1 else 0.0
            Tk = corner_tangent(W, j + 1, radius(Z[j + 1]))[0] if 0 < j + 1 < len(W) - 1 else 0.0
            need = Tj + Tk + (MIN_STRAIGHT if Z[j] == "road" or Z[j + 1] == "road" else 4.0)
            over = need - dist(W[j], W[j + 1])
            if over <= 0: continue
            cands = [c for c in (j, j + 1) if 0 < c < len(W) - 1]
            if not cands: continue
            c = min(cands, key=lambda c: corner_tangent(W, c, 1.0)[1])
            if over > worst: worst, wk = over, c
        if wk < 0: break
        del W[wk]; del Z[wk]
    out = fillet(W, lambda i: radius(Z[i]))
    out = resample(out, 2.0)
    worst = 1e9
    for i in range(5, len(out) - 5, 3):
        a, b, c = out[i - 5], out[i], out[i + 5]
        v1 = (b[0] - a[0], b[1] - a[1]); v2 = (c[0] - b[0], c[1] - b[1])
        ang = abs(math.atan2(v1[0] * v2[1] - v1[1] * v2[0], v1[0] * v2[0] + v1[1] * v2[1]))
        if ang > 1e-4: worst = min(worst, 10.0 / ang)
    print(f"   tightest curve radius {worst:.0f} m")
    return out


def moving_average(vals, half):
    n = len(vals); pre = [0.0]
    for v in vals: pre.append(pre[-1] + v)
    out = []
    for i in range(n):
        h = half[i] if isinstance(half, list) else half
        a, b = max(0, i - h), min(n - 1, i + h)
        out.append((pre[b + 1] - pre[a]) / (b - a + 1))
    return out


def plan_route(rid, a, b, stops, road_name, kind, places, stand_ll, raw):
    lat0, lon0 = stand_ll[a]["lat"], stand_ll[a]["lon"]
    P = enu(lat0, lon0); Pinv = RW.inv_enu(lat0, lon0)
    real = resample([P(c[1], c[0]) for c in raw["coords"]], 5.0)
    route = RW.Polyline(real)
    L = route.length
    city0 = min(CITY_FULL.get(a, 1000.0), L * 0.2)
    city1 = min(CITY_FULL.get(b, 1000.0) * (0.8 if b in ("MANORA", "RISOD", "CHIKHALDARA") else 1.0), L * 0.2)
    ghat0 = L - city1 - GHAT_FULL if kind == "ghat" else None

    els = RW.corridor(rid, raw["coords"])
    bridges = [br for br in RW.find_bridges(els, P, route) if br["d1"] > 30 and br["d0"] < L - 30]
    tunnels = [t for t in RW.find_tunnels(els, P, route) if t["d1"] > 200 and t["d0"] < L - 200]
    bridges = [br for br in bridges if not any(t["d0"] - 20 < br["d0"] and br["d1"] < t["d1"] + 20 for t in tunnels)]
    if tunnels: print("   tunnels", [(round(t["d0"]), round(t["d1"] - t["d0"])) for t in tunnels])
    stop_d = []
    for sid in stops:
        if sid not in places: continue
        pr = route.project(P(places[sid]["lat"], places[sid]["lon"]), 6000)
        if pr is None or pr[2] > 4000: print(f"   ! {sid} is far from the route, skipped"); continue
        stop_d.append((sid, pr[0]))

    def zone_of(d):
        if d <= city0 or d >= L - city1: return "city"
        if ghat0 and d >= ghat0: return "ghat"
        return "road"

    full = [[0, city0], [L - city1, L]]
    if ghat0: full.append([ghat0, L - city1])
    for _, d in stop_d: full.append([d - STOP_FULL, d + STOP_FULL])
    # the longest flyovers on the open road keep their full-size ramps; short unexplained road bridges are minor
    # bridges over an unmapped stream or drain
    flyovers = sorted([br for br in bridges if br["kind"] == "road" and br["d1"] - br["d0"] >= 60.0 and zone_of(br["d0"]) == "road"],
                      key=lambda br: -(br["d1"] - br["d0"]))
    for br in flyovers[5:]: br["kind"] = "nala"
    # state and national highways cross railways on bridges: an unexplained crossing is a rail under-bridge there
    if kind != "rural":
        for br in bridges:
            if br["kind"] == "level_crossing": br["kind"] = "rail_over"
    for br in bridges:
        if br["kind"] == "road" and br["d1"] - br["d0"] < 60.0: br["kind"] = "nala"
        major = br["kind"] in ("river", "rail", "road", "canal") or br["d1"] - br["d0"] >= 60.0
        pad = (BRIDGE_PAD if major else 10.0) + (OVER_RAMP if br["kind"] in ("rail", "road") else 0.0)
        if br["d1"] - br["d0"] > 400.0 and zone_of(br["d0"]) == "road":
            # a long viaduct: its ends (ramps and abutments) at full size, the middle shortened like the road
            full.append([br["d0"] - pad, br["d0"] + 120.0]); full.append([br["d1"] - 120.0, br["d1"] + pad])
        else:
            full.append([br["d0"] - pad, br["d1"] + pad])
    for t in tunnels:
        # the portals and the first 150 m inside at full size (the cutting, the portal face, the eye adjusting); the bore
        # between them is shortened like the road
        if t["d1"] - t["d0"] > 500.0:
            full.append([t["d0"] - 160.0, t["d0"] + 150.0]); full.append([t["d1"] - 150.0, t["d1"] + 160.0])
        else:
            full.append([t["d0"] - 160.0, t["d1"] + 160.0])
    fullR = Ranges(full)
    full_len = fullR.total(0, L)
    print(f"   full-size parts {full_len / 1000:.1f} km of {L / 1000:.1f} km")
    if os.environ.get("PLAN_DEBUG"):
        for r0, r1 in fullR.r:
            if r1 - r0 > 250: print(f"      full {r0 / 1000:.2f}-{r1 / 1000:.2f} km ({r1 - r0:.0f} m)", [br["kind"] + ":" + str(round(br["d1"] - br["d0"])) for br in bridges if br["d1"] > r0 and br["d0"] < r1])
    # never shorten the open road more than 9x (sharper than that, real bends become wiggles): long trips instead
    target = max(M_PER_KM * L / 1000.0, full_len + 1500.0, full_len + (L - full_len) / MAX_COMPRESSION)
    k = max(1.0, (L - full_len) / max(target - full_len, 1.0))

    game, dreal, zone = [real[0]], [0.0], ["city"]
    for i in range(1, len(real)):
        dm = 0.5 * (route.cum[i - 1] + route.cum[i])
        f = 1.0 if fullR.has(dm) else 1.0 / k
        st = (real[i][0] - real[i - 1][0], real[i][1] - real[i - 1][1])
        game.append((game[-1][0] + st[0] * f, game[-1][1] + st[1] * f))
        dreal.append(route.cum[i]); zone.append(zone_of(route.cum[i]))
    gcum = cumulative(game)
    smooth = smooth_route(game, zone, kind)
    scum = cumulative(smooth)
    S = scum[-1]; G = gcum[-1]
    to_pre = S / G
    def game_s(d): return interp(dreal, gcum, d) * to_pre             # real metres along -> final game metres
    def real_d(s): return interp(gcum, dreal, s / to_pre)
    def f_at(d): return 1.0 if fullR.has(d) else 1.0 / k

    # ---- elevation: real SRTM profile, grades kept (heights scale with the road where it is shortened)
    step = 150.0
    ds = [min(L, i * step) for i in range(int(L // step) + 2)]
    ll = []
    for d in ds:
        p, _ = route.at(d); ll.append(Pinv(p[0], p[1]))
    hs = RW.elevations(rid, ll)
    yg = [0.0]
    for j in range(1, len(ds)):
        yg.append(yg[-1] + (hs[j] - hs[j - 1]) * f_at(0.5 * (ds[j - 1] + ds[j])))
    pt_d = [real_d(s) for s in scum]
    ys = [interp(ds, yg, d) for d in pt_d]
    zs = [zone_of(d) for d in pt_d]
    half = [15 if z == "ghat" else 90 if z == "city" else 45 for z in zs]          # 2 m points: 60 m / 360 m / 180 m windows
    ys = moving_average(moving_average(ys, half), half)
    sb = []
    for br in bridges:
        s0, s1 = game_s(br["d0"]), game_s(br["d1"])
        sb.append((s0, s1, br))
        i0, i1 = _idx(scum, s0 - 10), _idx(scum, s1 + 10)
        if br["kind"] in ("rail", "road"):
            for i in range(len(scum)):
                s = scum[i]
                if s < s0 - OVER_RAMP or s > s1 + OVER_RAMP: continue
                t = 1.0 if s0 <= s <= s1 else (1.0 - min(abs(s - s0), abs(s - s1)) / OVER_RAMP)
                ys[i] += 7.6 * (0.5 - 0.5 * math.cos(math.pi * max(0.0, t)))
        elif i1 > i0:                                                               # level deck across the valley
            for i in range(i0, i1 + 1):
                t = (scum[i] - scum[i0]) / max(scum[i1] - scum[i0], 1e-6)
                ys[i] = ys[i0] + (ys[i1] - ys[i0]) * t
    tunnels_out = []
    for t in tunnels:
        # through the bore the road runs on a straight grade from portal to portal (the hill stays above it)
        s0, s1 = game_s(t["d0"]), game_s(t["d1"])
        tunnels_out.append({"s0": round(s0, 1), "s1": round(s1, 1), "name": t["name"] or f"T{len(tunnels_out) + 1}", "mr": t["mr"],
                            "realM": round(t["d1"] - t["d0"])})
        i0, i1 = _idx(scum, s0), _idx(scum, s1)
        for i in range(i0, i1 + 1):
            ys[i] = ys[i0] + (ys[i1] - ys[i0]) * (scum[i] - scum[i0]) / max(scum[i1] - scum[i0], 1e-6)
    for _ in range(2):                                                              # grade limits, both ways
        for i in range(1, len(ys)):
            g = GRADE[zs[i]] * (scum[i] - scum[i - 1]); ys[i] = max(ys[i - 1] - g, min(ys[i - 1] + g, ys[i]))
        for i in range(len(ys) - 2, -1, -1):
            g = GRADE[zs[i]] * (scum[i + 1] - scum[i]); ys[i] = max(ys[i + 1] - g, min(ys[i + 1] + g, ys[i]))
    base = min(ys)
    ys = [y - base + 14.0 for y in ys]

    # ---- ghat: the real valley and hillside across the road (SRTM), relative to the road
    ghat_sides = []
    if ghat0:
        offs = [-500.0, -250.0, -120.0, 120.0, 250.0, 500.0]
        samples, lls = [], []
        d = ghat0 - 600.0
        while d < L - city1 * 0.5:
            p, dv = route.at(d); r = (dv[1], -dv[0])
            lls.append(Pinv(p[0], p[1]))
            for o in offs: lls.append(Pinv(p[0] + r[0] * o, p[1] + r[1] * o))
            samples.append(d); d += 100.0
        hh = RW.elevations(rid + "_ghat", lls)
        for j, d in enumerate(samples):
            c = hh[j * 7]
            ghat_sides.append([round(game_s(d), 1)] + [round(hh[j * 7 + 1 + m] - c, 1) for m in range(6)])

    # ---- stops, villages, land use, bridges, unpaved road works
    stops_out = [{"id": sid, "km": round(d / 1000.0, 1), "s": round(game_s(d), 1)} for sid, d in stop_d]
    skip = [[0, city0 + 200], [L - city1 - 200, L]] + [[d - 700, d + 700] for _, d in stop_d] + [[t["d0"] - 500, t["d1"] + 500] for t in tunnels]
    vil = []
    for v in RW.find_villages(els, P, route, skip):
        s = game_s(v["d"]); f = f_at(v["d"])
        if vil and s - vil[-1]["s"] < 380: continue
        off = max(38.0, min(150.0, abs(v["lateral"]) * f)) if f < 1 else max(38.0, min(260.0, abs(v["lateral"])))
        vil.append({"s": round(s, 1), "side": 1 if v["lateral"] > 0 else -1, "off": round(off, 1), "name": v["name"], "mr": v["mr"], "kind": v["kind"]})
    zrows = RW.land_zones(els, P, route, 100.0)
    zones = []
    for s in range(0, int(S) + 1, 25):
        d = real_d(s); row = zrows[min(len(zrows) - 1, int(d // 100.0))]
        zones.append([RW.ZONE.get(row[0], -1) if row[0] else -1, RW.ZONE.get(row[1], -1) if row[1] else -1])
    bridges_out = [{"s0": round(s0, 1), "s1": round(s1, 1), "kind": br["kind"], "name": br["name"], "mr": br["mr"]} for s0, s1, br in sb]
    unpaved = []
    if kind in ("state", "rural", "nh4"):
        want = 2 if kind != "nh4" else 1
        length = 330.0 if kind != "nh4" else 260.0
        busy = [[0, game_s(city0) + 500], [game_s(L - city1) - 500, S]] + [[x["s"] - 450, x["s"] + 450] for x in stops_out]
        busy += [[b["s0"] - 350, b["s1"] + 350] for b in bridges_out] + [[v["s"] - 160, v["s"] + 160] for v in vil]
        busy += [[t["s0"] - 400, t["s1"] + 400] for t in tunnels_out]
        if ghat0: busy.append([game_s(ghat0) - 300, S])
        cand = []
        for i in range(0, len(scum) - 1, 25):
            s = scum[i]
            if any(x0 <= s <= x1 or x0 <= s + length <= x1 for x0, x1 in busy): continue
            j = _idx(scum, s + length)
            a0 = math.atan2(smooth[min(i + 5, j)][1] - smooth[i][1], smooth[min(i + 5, j)][0] - smooth[i][0])
            a1 = math.atan2(smooth[j][1] - smooth[max(j - 5, i)][1], smooth[j][0] - smooth[max(j - 5, i)][0])
            cand.append((abs(math.atan2(math.sin(a1 - a0), math.cos(a1 - a0))), s))
        for frac in ([0.33, 0.7] if want == 2 else [0.55])[:want]:
            pool = sorted(cand, key=lambda c: c[0] + abs(c[1] - S * frac) / S)
            if pool:
                s = pool[0][1]; unpaved.append([round(s, 1), round(s + length, 1)])
                cand = [c for c in cand if abs(c[1] - s) > 2000]

    end_offset = (game[-1][0] - real[-1][0], game[-1][1] - real[-1][1])
    return {
        "id": rid, "from": a, "to": b, "road": road_name, "kind": kind,
        "realKm": round(raw["km"], 1), "carMinutes": round(raw["minutes"]), "busMinutes": round(raw["km"] / 38.0 * 60),
        "origin": [lat0, lon0], "endOffset": [round(end_offset[0], 2), round(end_offset[1], 2)],
        "cityStart": round(game_s(city0), 1), "cityEnd": round(game_s(L - city1), 1),
        "ghatFrom": round(game_s(ghat0), 1) if ghat0 else -1,
        "length": round(S, 1), "compression": round(k, 2), "metresPerKm": round(S / (L / 1000.0), 1),
        "points": [[round(p[0], 2), round(p[1], 2), round(y, 2)] for p, y in zip(smooth, ys)],
        "stops": stops_out, "bridges": bridges_out, "tunnels": tunnels_out, "villages": vil, "zones": zones, "zoneStep": 25,
        "ghatSides": ghat_sides, "unpaved": unpaved,
        "mapLine": [[round(c[1], 4), round(c[0], 4)] for c in rdp([(c[0], c[1]) for c in raw["coords"]], 0.004)],
        "_city": (city0, city1, L),
    }


def _idx(cum, s):
    lo, hi = 0, len(cum) - 1
    while lo < hi:
        m = (lo + hi) // 2
        if cum[m] < s: lo = m + 1
        else: hi = m
    return lo


METRO_WORDS = ("metro", "मेट्रो")


def city_out(els, origin, offset):
    """Map elements to game metres (route frame of the start stand, plus the end-city offset)."""
    P = enu(origin[0], origin[1])
    def xy(lat, lon):
        x, y = P(lat, lon); return [round(x + offset[0], 2), round(y + offset[1], 2)]
    out = {"buildings": [], "streets": [], "places": [], "chowks": [], "signals": [], "metro": [], "stations": [], "flyovers": []}
    seen_b, seen_c = set(), set()
    for e in els:
        t = e.get("tags", {})
        geo = e.get("geometry")
        if e["type"] == "way" and "building" in t and geo:
            if e["id"] in seen_b: continue
            seen_b.add(e["id"])
            poly = [xy(g["lat"], g["lon"]) for g in geo]
            lv = t.get("building:levels", "")
            try: levels = max(1, min(25, int(float(lv))))
            except ValueError: levels = 0
            out["buildings"].append({"p": poly, "levels": levels, "kind": t.get("building", "yes"), "name": t.get("name", ""),
                                     "mr": t.get("name:mr", ""), "use": t.get("shop") or t.get("amenity") or t.get("religion") or ""})
            continue
        if e["type"] == "way" and t.get("railway") in ("subway", "light_rail", "monorail", "rail") and geo:
            nm = (t.get("name", "") + " " + t.get("operator", "") + " " + t.get("network", "")).lower()
            if t.get("railway") != "rail" or any(w in nm for w in METRO_WORDS):
                out["metro"].append({"p": [xy(g["lat"], g["lon"]) for g in geo], "elevated": t.get("bridge", "") in ("yes", "viaduct") or t.get("layer", "0") not in ("0", "-1"),
                                     "name": t.get("name", "")})
            continue
        if e["type"] == "way" and "highway" in t and t.get("bridge") and t.get("layer", "0") not in ("0", "") and geo:
            try: layer = int(t.get("layer", "1"))
            except ValueError: layer = 1
            if layer > 0:
                out["flyovers"].append({"p": [xy(g["lat"], g["lon"]) for g in geo], "lanes": t.get("lanes", "2"), "name": t.get("name", ""), "layer": layer})
                continue
        if e["type"] == "way" and "highway" in t and geo:
            out["streets"].append({"p": [xy(g["lat"], g["lon"]) for g in geo], "type": t["highway"], "name": t.get("name", "")})
            continue
        c = e.get("center") or ({"lat": e["lat"], "lon": e["lon"]} if "lat" in e else None)
        if c is None and geo:
            c = {"lat": sum(p["lat"] for p in geo) / len(geo), "lon": sum(p["lon"] for p in geo) / len(geo)}
        if c is None: continue
        name = t.get("name", "")
        if t.get("railway") in ("station", "halt") and (t.get("station") in ("subway", "light_rail") or any(w in (name + t.get("operator", "")).lower() for w in METRO_WORDS)):
            out["stations"].append({"xy": xy(c["lat"], c["lon"]), "name": name, "mr": t.get("name:mr", "")})
            continue
        if t.get("highway") == "traffic_signals":
            out["signals"].append(xy(c["lat"], c["lon"]))
        low = name.lower()
        if name and (t.get("junction") or any(w in low for w in ("chowk", "square", "circle", "chauk", "chauraha", "naka", "phata", "sq.")) or "चौक" in name):
            if low not in seen_c and not t.get("shop") and t.get("amenity") not in ("restaurant", "cafe", "hospital", "clinic", "bank", "atm", "pharmacy", "school"):
                seen_c.add(low)
                out["chowks"].append({"xy": xy(c["lat"], c["lon"]), "name": name, "mr": t.get("name:mr", ""), "roundabout": t.get("junction") == "roundabout"})
                continue
        if name and any(k in t for k in ("shop", "amenity", "tourism", "historic", "leisure")):
            out["places"].append({"xy": xy(c["lat"], c["lon"]), "name": name, "mr": t.get("name:mr", ""),
                                  "type": t.get("shop") or t.get("amenity") or t.get("tourism") or t.get("historic") or t.get("leisure"),
                                  "religion": t.get("religion", "")})
    return out


# towns joined on the map by their real road (besides the playable routes), so every town is connected
MAP_LINKS = [("WARDHA", "HINGANGHAT"), ("AMRAVATI", "KARANJA"), ("AKOLA", "KARANJA"), ("MANORA", "WASHIM"), ("AKOLA", "PARATWADA"),
             ("WASHIM", "RISOD"), ("NAGPUR", "KONDHALI"), ("AKOLA", "PUNE"), ("WARDHA", "PULGAON"), ("MURTIZAPUR", "KARANJA"),
             ("HINGANGHAT", "JAM"), ("BADNERA", "KARANJA"), ("PUNE", "TALEGAON_DABHADE")]


def shift_plan(plan, shift):
    sx, sy = shift
    plan["points"] = [[p[0] + sx, p[1] + sy, p[2]] for p in plan["points"]]
    for which in ("city_start", "city_end"):
        c = plan[which]
        for bd in c["buildings"]: bd["p"] = [[q[0] + sx, q[1] + sy] for q in bd["p"]]
        for key in ("streets", "metro", "flyovers"):
            for st in c[key]: st["p"] = [[q[0] + sx, q[1] + sy] for q in st["p"]]
        for key in ("places", "chowks", "stations"):
            for pl in c[key]: pl["xy"] = [pl["xy"][0] + sx, pl["xy"][1] + sy]
        c["signals"] = [[q[0] + sx, q[1] + sy] for q in c["signals"]]
    plan["shift"] = [round(sx, 2), round(sy, 2)]


def main():
    RW.OFFLINE = OFFLINE
    print("places"); places = geocode_all()
    ends = sorted({r[1] for r in ROUTES} | {r[2] for r in ROUTES})
    print("stands"); st = stands(places, ends)
    vias = samruddhi_vias() if not OFFLINE or os.path.exists(os.path.join(CACHE, "samruddhi_vias.json")) else []
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    plans = []
    for rid, a, b, stops, road, kind, _city_m in ROUTES:
        print("route", rid)
        def make(a=a, b=b, stops=stops, rid=rid):
            pts = [(st[a]["lat"], st[a]["lon"])]
            if rid == "nagpur_wardha_samruddhi": pts += [tuple(v) for v in vias]
            elif "samruddhi" in rid:
                pts += [tuple(v) for v in samruddhi_route_vias(rid, (st[a]["lat"], st[a]["lon"]), (st[b]["lat"], st[b]["lon"]))]
            pts += [(places[s]["lat"], places[s]["lon"]) for s in stops if s in places]
            pts.append((st[b]["lat"], st[b]["lon"]))
            r = osrm(pts); time.sleep(1.5)
            print(f"   {r['km']:.1f} km, {r['minutes']:.0f} min by car")
            return r
        raw = cached(f"route_{rid}.json", make)
        if only and rid not in only:
            p = json.load(open(os.path.join(CACHE, f"plan_{rid}.json"), encoding="utf-8"))
            plans.append({k: p[k] for k in ("id", "from", "to", "road", "kind", "realKm", "busMinutes", "length", "stops", "mapLine")})
            continue
        plan = plan_route(rid, a, b, stops, road, kind, places, st, raw)
        city0, city1, L = plan.pop("_city")
        plan["fromName"] = TOWNS[a][1]; plan["toName"] = TOWNS[b][1]
        # the two cities at full size, with a corridor along the city part of the road
        P = RW.inv_enu(plan["origin"][0], plan["origin"][1])
        Pf = enu(plan["origin"][0], plan["origin"][1])
        real = resample([Pf(c[1], c[0]) for c in raw["coords"]], 5.0)
        route = RW.Polyline(real)
        for which, tid, off, d0, d1 in (("start", a, (0.0, 0.0), 0.0, city0 + 350.0), ("end", b, plan["endOffset"], L - city1 - 350.0, L)):
            line = []
            d = d0
            while d <= d1:
                p, _ = route.at(d); line.append(P(p[0], p[1])); d += 60.0
            els = RW.city_corridor(f"{rid}_{which}", st[tid], line)
            plan["city_" + which] = city_out(els, plan["origin"], off)
        xs = [p[0] for p in plan["points"]]; ys = [p[1] for p in plan["points"]]
        shift_plan(plan, (-(min(xs) + max(xs)) * 0.5, -(min(ys) + max(ys)) * 0.5))      # centre the world on 0,0 (float precision)
        json.dump(plan, open(os.path.join(CACHE, f"plan_{rid}.json"), "w", encoding="utf-8"), ensure_ascii=False)
        cs, ce = plan["city_start"], plan["city_end"]
        print(f"   game road {plan['length'] / 1000:.1f} km ({plan['metresPerKm']} m per real km, x1/{plan['compression']} between),"
              f" stops {[s['id'] for s in plan['stops']]}, {len(plan['bridges'])} bridges {[b['kind'] for b in plan['bridges']]},"
              f" {len(plan['villages'])} villages, {len(plan['unpaved'])} road works,"
              f" cities {len(cs['buildings'])}+{len(ce['buildings'])} buildings, chowks {[c['name'] for c in cs['chowks'] + ce['chowks']][:12]},"
              f" metro {len(cs['metro']) + len(ce['metro'])}, flyovers {len(cs['flyovers']) + len(ce['flyovers'])}")
        plans.append({k: plan[k] for k in ("id", "from", "to", "road", "kind", "realKm", "busMinutes", "length", "stops", "mapLine")})
    links = []
    for x, y in MAP_LINKS:
        if x not in places or y not in places: continue
        pa = (st[x]["lat"], st[x]["lon"]) if x in st else (places[x]["lat"], places[x]["lon"])
        pb = (st[y]["lat"], st[y]["lon"]) if y in st else (places[y]["lat"], places[y]["lon"])
        try:
            r = RW.osrm_link(x, y, pa, pb)
        except Exception as e:
            print("   link failed", x, y, e); continue
        links.append({"from": x, "to": y, "km": round(r["km"], 1), "ref": r["ref"],
                      "line": [[round(c[1], 4), round(c[0], 4)] for c in rdp([(c[0], c[1]) for c in r["coords"]], 0.003)]})
    json.dump({"towns": {k: {"mr": v[1], "lat": places[k]["lat"], "lon": places[k]["lon"]} for k, v in TOWNS.items() if k in places},
               "routes": plans, "links": links}, open(os.path.join(CACHE, "network.json"), "w", encoding="utf-8"), ensure_ascii=False)
    print("done")


if __name__ == "__main__":
    main()
