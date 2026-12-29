using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Reads a route plan made by tools/fetch_real.py (tools/data/real/plan_&lt;id&gt;.json): the game road (real bends,
/// highway shortened, cities at full size), the real stops with their place along the road, and the two cities'
/// OpenStreetMap streets, buildings and named places in game metres.
/// </summary>
public class RealPlan
{
    public string id, from, to, road, kind, fromMr, toMr;
    public float realKm, busMinutes, length, cityStart, cityEnd, ghatFrom = -1f, compression, metresPerKm;
    public List<Vector2> points = new List<Vector2>();
    public List<float> elevation = new List<float>();            // real (SRTM) height profile of the road, metres
    public List<(string id, float s, float km)> stops = new List<(string, float, float)>();
    public List<Bridge> bridges = new List<Bridge>();
    public List<Bridge> tunnels = new List<Bridge>();      // s0, s1, name, mr (kind "tunnel")
    public List<Village> villages = new List<Village>();
    public List<(int left, int right)> zones = new List<(int, int)>();
    public float zoneStep = 25f;
    public List<float[]> ghatSides = new List<float[]>();         // s, then heights at -500 -250 -120 +120 +250 +500 m relative to the road
    public List<Vector2> unpaved = new List<Vector2>();
    public City start, end;
    public double originLat, originLon;                            // the start stand: the frame the plan's metres are measured in
    public Vector2 endOffset, shift;                               // the end city's offset (the road is shortened); the centring shift

    /// <summary>
    /// A real place (latitude, longitude) in game metres, as fetch_real.py places the cities' buildings: east and north of
    /// the plan's origin, plus the end city's offset when it belongs to the end city, plus the centring shift.
    /// </summary>
    public Vector2 ToGame(double lat, double lon, bool endCity)
    {
        const double R = 6371000.0, Deg = System.Math.PI / 180.0;
        double k = System.Math.Cos(originLat * Deg);
        var p = new Vector2((float)((lon - originLon) * Deg * R * k), (float)((lat - originLat) * Deg * R));
        return p + (endCity ? endOffset : Vector2.zero) + shift;
    }

    public class Bridge { public float s0, s1; public string kind, name, mr; public int realM; }
    public class Village { public float s, off; public int side; public string name, mr, kind; }
    public class Building { public List<Vector2> poly = new List<Vector2>(); public int levels; public string kind, name, mr, use; public Vector2 front; public string zone; }
    public class Street { public List<Vector2> line = new List<Vector2>(); public string type, name; }
    public class Place { public Vector2 xy; public string name, mr, type, religion; }
    public class Chowk { public Vector2 xy; public string name, mr; public bool roundabout; }
    public class Line { public List<Vector2> line = new List<Vector2>(); public string name, kind; public bool elevated; public int layer; }
    public class City
    {
        public List<Building> buildings = new List<Building>(); public List<Street> streets = new List<Street>(); public List<Place> places = new List<Place>();
        public List<Chowk> chowks = new List<Chowk>(); public List<Vector2> signals = new List<Vector2>();
        public List<Line> metro = new List<Line>(), flyovers = new List<Line>(); public List<Place> stations = new List<Place>();
        public List<Line> water = new List<Line>();      // rivers, streams and canals (tools/add_city_water.py)
    }

    public static string PathFor(string routeId) => Path.Combine("tools", "data", "real", $"plan_{routeId}.json");

    public static RealPlan Load(string routeId)
    {
        string path = PathFor(routeId);
        if (!File.Exists(path)) return null;
        var root = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8));
        var p = new RealPlan
        {
            id = S(root, "id"), from = S(root, "from"), to = S(root, "to"), road = S(root, "road"), kind = S(root, "kind"),
            fromMr = S(root, "fromName"), toMr = S(root, "toName"),
            realKm = F(root, "realKm"), busMinutes = F(root, "busMinutes"), length = F(root, "length"),
            cityStart = F(root, "cityStart"), cityEnd = F(root, "cityEnd"), ghatFrom = F(root, "ghatFrom"), compression = F(root, "compression"),
            metresPerKm = F(root, "metresPerKm"),
        };
        var org = L(root, "origin");
        if (org.Count >= 2) { p.originLat = (double)org[0]; p.originLon = (double)org[1]; }
        if (L(root, "endOffset").Count >= 2) p.endOffset = V(root["endOffset"]);
        if (L(root, "shift").Count >= 2) p.shift = V(root["shift"]);
        foreach (var pt in (List<object>)root["points"])
        {
            p.points.Add(V(pt));
            var l = (List<object>)pt;
            if (l.Count > 2) p.elevation.Add((float)(double)l[2]);
        }
        foreach (Dictionary<string, object> st in (List<object>)root["stops"]) p.stops.Add((S(st, "id"), F(st, "s"), F(st, "km")));
        foreach (var o in L(root, "bridges")) { var b = (Dictionary<string, object>)o; p.bridges.Add(new Bridge { s0 = F(b, "s0"), s1 = F(b, "s1"), kind = S(b, "kind"), name = S(b, "name"), mr = S(b, "mr") }); }
        foreach (var o in L(root, "tunnels")) { var b = (Dictionary<string, object>)o; p.tunnels.Add(new Bridge { s0 = F(b, "s0"), s1 = F(b, "s1"), kind = "tunnel", name = S(b, "name"), mr = S(b, "mr"), realM = (int)F(b, "realM") }); }
        foreach (var o in L(root, "villages")) { var v = (Dictionary<string, object>)o; p.villages.Add(new Village { s = F(v, "s"), off = F(v, "off"), side = (int)F(v, "side"), name = S(v, "name"), mr = S(v, "mr"), kind = S(v, "kind") }); }
        foreach (var o in L(root, "zones")) { var z = (List<object>)o; p.zones.Add(((int)(double)z[0], (int)(double)z[1])); }
        if (root.ContainsKey("zoneStep")) p.zoneStep = F(root, "zoneStep");
        foreach (var o in L(root, "ghatSides")) { var z = (List<object>)o; var arr = new float[z.Count]; for (int i = 0; i < z.Count; i++) arr[i] = (float)(double)z[i]; p.ghatSides.Add(arr); }
        foreach (var o in L(root, "unpaved")) p.unpaved.Add(V(o));
        p.start = ReadCity(root.TryGetValue("city_start", out var cs) ? cs as Dictionary<string, object> : null);
        p.end = ReadCity(root.TryGetValue("city_end", out var ce) ? ce as Dictionary<string, object> : null);
        return p;
    }

    static City ReadCity(Dictionary<string, object> c)
    {
        var city = new City();
        if (c == null) return city;
        foreach (Dictionary<string, object> b in (List<object>)c["buildings"])
        {
            var bb = new Building { levels = (int)F(b, "levels"), kind = S(b, "kind"), name = S(b, "name"), mr = S(b, "mr"), use = S(b, "use") };
            foreach (var pt in (List<object>)b["p"]) bb.poly.Add(V(pt));
            city.buildings.Add(bb);
        }
        foreach (Dictionary<string, object> s in (List<object>)c["streets"])
        {
            var ss = new Street { type = S(s, "type"), name = S(s, "name") };
            foreach (var pt in (List<object>)s["p"]) ss.line.Add(V(pt));
            city.streets.Add(ss);
        }
        foreach (Dictionary<string, object> pl in (List<object>)c["places"])
            city.places.Add(new Place { xy = V(pl["xy"]), name = S(pl, "name"), mr = S(pl, "mr"), type = S(pl, "type"), religion = S(pl, "religion") });
        foreach (var o in L(c, "chowks")) { var ch = (Dictionary<string, object>)o; city.chowks.Add(new Chowk { xy = V(ch["xy"]), name = S(ch, "name"), mr = S(ch, "mr"), roundabout = ch.TryGetValue("roundabout", out var rb) && rb is bool b && b }); }
        foreach (var o in L(c, "signals")) city.signals.Add(V(o));
        foreach (var o in L(c, "stations")) { var st = (Dictionary<string, object>)o; city.stations.Add(new Place { xy = V(st["xy"]), name = S(st, "name"), mr = S(st, "mr"), type = "metro" }); }
        foreach (var o in L(c, "metro")) city.metro.Add(ReadLine((Dictionary<string, object>)o));
        foreach (var o in L(c, "flyovers")) city.flyovers.Add(ReadLine((Dictionary<string, object>)o));
        foreach (var o in L(c, "water")) city.water.Add(ReadLine((Dictionary<string, object>)o));
        return city;
    }

    static Line ReadLine(Dictionary<string, object> d)
    {
        var l = new Line { name = S(d, "name"), kind = S(d, "kind"), elevated = !d.ContainsKey("elevated") || d["elevated"] is bool e && e, layer = (int)F(d, "layer") };
        foreach (var pt in (List<object>)d["p"]) l.line.Add(V(pt));
        return l;
    }

    static List<object> L(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is List<object> l ? l : new List<object>();

    static string S(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v != null ? v.ToString() : "";
    static float F(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is double x ? (float)x : 0f;
    static Vector2 V(object o) { var l = (List<object>)o; return new Vector2((float)(double)l[0], (float)(double)l[1]); }
}

/// <summary>A small JSON reader (objects, arrays, numbers, strings, true/false/null) for the editor tools.</summary>
public static class MiniJson
{
    public static object Parse(string s) { int i = 0; return Value(s, ref i); }

    static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

    static object Value(string s, ref int i)
    {
        Ws(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            var d = new Dictionary<string, object>(); i++;
            Ws(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i); string k = Str(s, ref i); Ws(s, ref i); i++;   // ':'
                d[k] = Value(s, ref i); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return d;                                           // '}'
            }
        }
        if (c == '[')
        {
            var l = new List<object>(); i++;
            Ws(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Value(s, ref i)); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return l;                                           // ']'
            }
        }
        if (c == '"') return Str(s, ref i);
        if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
        int st = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
    }

    static string Str(string s, ref int i)
    {
        var sb = new StringBuilder(); i++;
        while (s[i] != '"')
        {
            if (s[i] == '\\')
            {
                i++;
                char e = s[i];
                if (e == 'u') { sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; }
                else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
            }
            else sb.Append(s[i]);
            i++;
        }
        i++;
        return sb.ToString();
    }
}
