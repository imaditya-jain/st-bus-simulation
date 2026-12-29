using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Satnav for the bus: the best way from wherever the bus is to the next stop, over our road and every street of the
/// cities that is really built (StreetNet), recomputed as the bus moves. Leave the suggested way (take a side street,
/// turn round, cut through the town) and the route is worked out again from where the bus now is: the map shows the new
/// way, its distance and arrival time, and the next turn. The driver is never sent back to the old route; the stops are
/// served wherever the bus reaches them. Up to two alternatives are shown where the streets offer a real choice (a
/// route sharing less than 70 % with the best, at most 60 % longer in time); the map's route chip picks between them.
///
/// The graph: our road as nodes every 60 m (plus one at each stop and each street mouth); the streets' own nodes and
/// edges; a short link from each mouth across to the road. Costs are travel times (km/h by class: the highway at its
/// design speed, 40 through a city, main streets 35, local 24, lanes 15); turning round where the bus faces the other
/// way costs 90 s. A* with the straight-line time to the stop as the estimate.
/// Added by GameSession.
/// </summary>
public class Navigator : MonoBehaviour
{
    public static Navigator Instance { get; private set; }

    public class Route
    {
        public readonly List<Vector3> pts = new List<Vector3>();
        public readonly List<int> edges = new List<int>();
        public float metres, seconds;
        public bool viaStreets;
        public string via = "";
    }

    public Route Best { get; private set; }
    public readonly List<Route> Alternatives = new List<Route>();
    public int Selected { get; private set; }                      // 0 the best, 1.. an alternative (the map's chip)
    public Route Shown => Selected > 0 && Selected <= Alternatives.Count ? Alternatives[Selected - 1] : Best;
    public bool OnOurRoad { get; private set; } = true;            // the bus is on our road (else a street or off any road)
    public bool OnAnyRoad { get; private set; } = true;
    public string TargetId { get; private set; }
    public string TargetName { get; private set; } = "";
    public string ManeuverText { get; private set; } = "";
    public string ManeuverGlyph { get; private set; } = "";
    public float ManeuverIn { get; private set; } = -1f;           // metres to the next turn (-1 none before the stop)
    public event Action<string> Rerouted;                           // a new way because the bus left the old one

    // turn glyphs (Material Icons)
    public const string GStraight = "", GLeft = "", GRight = "", GSlightLeft = "", GSlightRight = "",
        GUturn = "", GMerge = "", GFlag = "";

    struct Edge { public int a, b; public float len, cost; public byte kind; public StreetNet net; public int netEdge; public float s0, s1; public string name; }
    // kind: 0 lane, 1 local street, 2 main street, 3 our road, 4 a link between a mouth and the road

    BusController bus; RoadPath road; WorldStreamer ws;
    readonly List<Vector3> nodePos = new List<Vector3>();
    readonly List<List<int>> adj = new List<List<int>>();
    readonly List<Edge> edges = new List<Edge>();
    float[] roadS; int[] roadNode;                                  // our road's nodes, by distance along it
    float roadKmh = 60f;
    float timer, lastDeviation;
    Vector3 lastPos; float lastHeading;
    bool built;
    string lastTarget;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        if (bus == null || road == null || road.points == null || road.points.Length < 2) { enabled = false; return; }
        if (ws != null && ws.spec != null) roadKmh = Mathf.Clamp(ws.spec.designKmh * 0.85f, 35f, 100f);
        Build();
    }

    // ------------------------------------------------------------------ the graph

    float RoadKmhAt(float s) => ws != null && ws.spec != null && ws.spec.InCity(s) ? Mathf.Min(40f, roadKmh) : roadKmh;
    static float StreetKmh(byte kind) => kind == 2 ? 35f : kind == 1 ? 24f : kind == 4 ? 15f : 15f;

    int AddNode(Vector3 p) { nodePos.Add(p); adj.Add(new List<int>()); return nodePos.Count - 1; }

    void AddEdge(Edge e)
    {
        int id = edges.Count; edges.Add(e);
        adj[e.a].Add(id); adj[e.b].Add(id);
    }

    void Build()
    {
        float L = road.Length;
        var sList = new List<float>();
        for (float s = 0f; s < L; s += 60f) sList.Add(s);
        sList.Add(L);
        foreach (var z in FindObjectsByType<BusStop>()) { road.Project(z.transform.position, out float zs, out _); sList.Add(Mathf.Clamp(zs, 0f, L)); }
        foreach (var net in StreetNet.All) foreach (float ms in net.nodeRoadS) if (ms >= 0f) sList.Add(Mathf.Clamp(ms, 0f, L));
        sList.Sort();
        var uniq = new List<float>();
        foreach (float s in sList) if (uniq.Count == 0 || s - uniq[uniq.Count - 1] > 0.5f) uniq.Add(s);
        roadS = uniq.ToArray(); roadNode = new int[roadS.Length];
        for (int i = 0; i < roadS.Length; i++)
        {
            road.PoseAt(roadS[i], 0f, out var p, out _);
            roadNode[i] = AddNode(p);
            if (i > 0)
            {
                float len = roadS[i] - roadS[i - 1];
                float kmh = RoadKmhAt((roadS[i] + roadS[i - 1]) * 0.5f);
                AddEdge(new Edge { a = roadNode[i - 1], b = roadNode[i], len = len, cost = len / (kmh / 3.6f), kind = 3, s0 = roadS[i - 1], s1 = roadS[i], name = "" });
            }
        }
        foreach (var net in StreetNet.All)
        {
            int baseId = nodePos.Count;
            netBase[net] = baseId;
            for (int i = 0; i < net.nodes.Length; i++) AddNode(net.nodes[i]);
            for (int e = 0; e < net.EdgeCount; e++)
            {
                float len = Mathf.Max(0.5f, net.edgeLen[e]);
                AddEdge(new Edge { a = baseId + net.edgeA[e], b = baseId + net.edgeB[e], len = len, cost = len / (StreetKmh(net.edgeKind[e]) / 3.6f), kind = net.edgeKind[e], net = net, netEdge = e, name = net.edgeName[e] });
            }
            for (int i = 0; i < net.nodes.Length; i++)
            {
                if (net.nodeRoadS[i] < 0f) continue;
                int rn = RoadNodeAt(net.nodeRoadS[i]);
                float len = Mathf.Max(1f, StreetNet.Flat(net.nodes[i], nodePos[rn]));
                AddEdge(new Edge { a = baseId + i, b = rn, len = len, cost = len / (StreetKmh(4) / 3.6f) + 4f, kind = 4, name = "" });
            }
        }
        built = true;
        Debug.Log($"Navigator: {nodePos.Count} nodes, {edges.Count} edges ({StreetNet.All.Count} city street networks)");
    }

    int RoadNodeAt(float s)
    {
        int i = Array.BinarySearch(roadS, s);
        if (i < 0) { i = ~i; if (i >= roadS.Length) i = roadS.Length - 1; else if (i > 0 && s - roadS[i - 1] < roadS[i] - s) i--; }
        return roadNode[Mathf.Clamp(i, 0, roadNode.Length - 1)];
    }

    /// <summary>Index into roadS of the last road node at or before s.</summary>
    int RoadIndexBefore(float s)
    {
        int i = Array.BinarySearch(roadS, s);
        if (i >= 0) return i;
        return Mathf.Clamp(~i - 1, 0, roadS.Length - 1);
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        if (!built) return;
        timer -= Time.deltaTime;
        var pos = bus.transform.position;
        float heading = bus.transform.eulerAngles.y;
        // again every 1.5 s, sooner (but not more than twice a second) once the bus has gone 12 m or turned round
        bool moved = (pos - lastPos).sqrMagnitude > 144f || Mathf.Abs(Mathf.DeltaAngle(heading, lastHeading)) > 50f;
        if (timer <= 0f || (moved && timer < 1.0f))
        {
            timer = 1.5f; lastPos = pos; lastHeading = heading;
            Recompute(pos);
        }
        UpdateManeuver(pos);
    }

    /// <summary>The map's route chip: the next of the routes on offer.</summary>
    public void CycleRoute()
    {
        Selected = Alternatives.Count == 0 ? 0 : (Selected + 1) % (Alternatives.Count + 1);
        UpdateManeuver(bus != null ? bus.transform.position : Vector3.zero);
    }

    BusStop NextStop()
    {
        BusStop best = null; int order = int.MaxValue;
        foreach (var z in FindObjectsByType<BusStop>())
            if (z.order > 0 && !BusStop.IsServed(z.stopId) && z.order < order) { order = z.order; best = z; }
        return best;
    }

    // start candidates: (node, cost to reach it, the point the bus is at, the first bit of the way there)
    readonly List<(int node, float cost, List<Vector3> lead)> starts = new List<(int, float, List<Vector3>)>();

    void Starts(Vector3 pos, Vector3 fwd)
    {
        starts.Clear();
        const float Uturn = 90f;
        road.Project(pos, out float s, out float lat);
        float cs = Mathf.Clamp(s, 0f, road.Length);
        float half = road.HalfWidthAt(cs);
        OnOurRoad = s > -5f && s < road.Length + 5f && Mathf.Abs(lat) < half + 3f;
        StreetNet sn = null; int se = -1; float sAlong = 0f, sAcross = float.MaxValue; Vector3 sOn = pos;
        foreach (var n in StreetNet.All)
            if (n.Nearest(pos, 250f, out int e, out float al, out float ac, out var on) && ac < sAcross) { sn = n; se = e; sAlong = al; sAcross = ac; sOn = on; }
        bool onStreet = sn != null && sAcross < sn.edgeHalf[se] + 3f;
        OnAnyRoad = OnOurRoad || onStreet;
        float offRoadCostPerM = 1f / 3f;           // across open ground at a walking pace (a bad idea in a bus)

        void FromRoad(float extra)
        {
            int i = RoadIndexBefore(cs);
            int j = Mathf.Min(i + 1, roadS.Length - 1);
            road.PoseAt(cs, 0f, out var rp, out var rr);
            bool forward = Vector3.Dot(fwd, rr * Vector3.forward) >= 0f;
            float v = RoadKmhAt(cs) / 3.6f;
            starts.Add((roadNode[i], extra + (cs - roadS[i]) / v + (forward ? Uturn : 0f), new List<Vector3> { rp }));
            if (j != i) starts.Add((roadNode[j], extra + (roadS[j] - cs) / v + (forward ? 0f : Uturn), new List<Vector3> { rp }));
        }
        void FromStreet(float extra)
        {
            int baseId = BaseOf(sn);
            sn.PoseOn(se, sAlong, out _, out var dirAB);
            bool towardB = Vector3.Dot(fwd, dirAB) >= 0f;
            float v = StreetKmh(sn.edgeKind[se]) / 3.6f;
            starts.Add((baseId + sn.edgeA[se], extra + sAlong / v + (towardB ? Uturn : 0f), LeadOnStreet(sn, se, sAlong, false, sOn)));
            starts.Add((baseId + sn.edgeB[se], extra + (sn.edgeLen[se] - sAlong) / v + (towardB ? 0f : Uturn), LeadOnStreet(sn, se, sAlong, true, sOn)));
        }
        if (OnOurRoad) FromRoad(0f);
        else if (onStreet) FromStreet(0f);
        else
        {
            // off any road: back to the nearest road or street across the ground
            float roadGap = Mathf.Max(0f, Mathf.Abs(lat) - half);
            if (s > -5f && s < road.Length + 5f && roadGap < 400f) FromRoad(roadGap * offRoadCostPerM);
            if (sn != null) FromStreet(Mathf.Max(0f, sAcross - sn.edgeHalf[se]) * offRoadCostPerM);
        }
    }

    static List<Vector3> LeadOnStreet(StreetNet sn, int e, float along, bool towardB, Vector3 pos)
    {
        var l = new List<Vector3> { pos };
        int s = sn.edgeStart[e], n = sn.edgeCount[e];
        float run = 0f; int at = 0;
        for (int k = 0; k < n - 1; k++) { float seg = StreetNet.Flat(sn.pts[s + k], sn.pts[s + k + 1]); if (run + seg >= along) { at = k; break; } run += seg; at = k; }
        if (towardB) for (int k = at + 1; k < n; k++) l.Add(sn.pts[s + k]);
        else for (int k = at; k >= 0; k--) l.Add(sn.pts[s + k]);
        return l;
    }

    readonly Dictionary<StreetNet, int> netBase = new Dictionary<StreetNet, int>();
    int BaseOf(StreetNet net) => netBase.TryGetValue(net, out int b) ? b : 0;

    void Recompute(Vector3 pos)
    {
        var stop = NextStop();
        if (stop == null) { Best = null; Alternatives.Clear(); TargetId = null; TargetName = ""; ManeuverIn = -1f; ManeuverText = ""; return; }
        bool newTarget = stop.stopId != lastTarget;
        lastTarget = stop.stopId; TargetId = stop.stopId; TargetName = stop.displayName;
        road.Project(stop.transform.position, out float ts, out _);
        int goal = RoadNodeAt(Mathf.Clamp(ts, 0f, road.Length));
        var fwd = bus.transform.forward; fwd.y = 0f; fwd.Normalize();
        Starts(pos, fwd);
        if (starts.Count == 0) { Best = null; Alternatives.Clear(); return; }

        bool wasOnBest = Best != null && DistanceTo(Best, pos) < 25f;
        var prevBest = Best;
        Best = Search(goal, null);
        Alternatives.Clear();
        if (Best != null && Best.viaStreets || Best != null && AnyStreetsNear(pos))
        {
            var penalty = new Dictionary<int, float>();
            for (int k = 0; k < 2; k++)
            {
                foreach (var r in k == 0 ? new[] { Best } : new[] { Best, Alternatives.Count > 0 ? Alternatives[Alternatives.Count - 1] : null })
                    if (r != null) foreach (int e in r.edges) penalty[e] = 1.9f;
                var alt = Search(goal, penalty);
                if (alt == null || alt.seconds > Best.seconds * 1.6f + 60f) break;
                if (Overlap(alt, Best) > 0.7f) break;
                bool dup = false; foreach (var a in Alternatives) if (Overlap(alt, a) > 0.7f) dup = true;
                if (dup) break;
                Alternatives.Add(alt);
            }
        }
        if (Selected > Alternatives.Count) Selected = 0;
        // the bus left the way it was shown (and not because the stop changed): say so, once in a while
        if (!newTarget && prevBest != null && !wasOnBest && DistanceTo(prevBest, pos) > 30f && Time.time - lastDeviation > 8f && Best != null)
        {
            lastDeviation = Time.time;
            Selected = 0;
            Rerouted?.Invoke($"NEW ROUTE  {Km(Best.metres)}  ·  {Mathf.CeilToInt(Best.seconds / 60f)} MIN");
        }
    }

    bool AnyStreetsNear(Vector3 pos)
    {
        foreach (var n in StreetNet.All) if (n.Nearest(pos, 600f, out _, out _, out _, out _)) return true;
        return false;
    }

    public static string Km(float m) => m < 1000f ? $"{Mathf.RoundToInt(m / 10f) * 10} m" : $"{m / 1000f:0.0} km";

    static float DistanceTo(Route r, Vector3 p)
    {
        float best = float.MaxValue;
        for (int i = 1; i < r.pts.Count && i < 400; i++)
        {
            var a = r.pts[i - 1]; var b = r.pts[i];
            var ab = new Vector2(b.x - a.x, b.z - a.z); float l2 = ab.sqrMagnitude;
            float t = l2 > 1e-4f ? Mathf.Clamp01(((p.x - a.x) * ab.x + (p.z - a.z) * ab.y) / l2) : 0f;
            float d = new Vector2(p.x - (a.x + ab.x * t), p.z - (a.z + ab.y * t)).magnitude;
            if (d < best) best = d;
        }
        return best;
    }

    float Overlap(Route a, Route b)
    {
        var set = new HashSet<int>(b.edges);
        float shared = 0f, total = 0f;
        foreach (int e in a.edges)
        {
            if (edges[e].kind == 3) continue;                 // our road: every way to the stop ends on it
            total += edges[e].len; if (set.Contains(e)) shared += edges[e].len;
        }
        return total > 0f ? shared / total : 1f;
    }

    // ------------------------------------------------------------------ A*

    float[] g; int[] via; int[] stamp; int stampNow;
    readonly List<(float f, int node)> heap = new List<(float, int)>();

    void Push(float f, int n)
    {
        heap.Add((f, n)); int i = heap.Count - 1;
        while (i > 0) { int p = (i - 1) / 2; if (heap[p].f <= heap[i].f) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; }
    }
    (float f, int node) Pop()
    {
        var top = heap[0]; int last = heap.Count - 1; heap[0] = heap[last]; heap.RemoveAt(last);
        int i = 0;
        while (true)
        {
            int l = 2 * i + 1, r = l + 1, m = i;
            if (l < heap.Count && heap[l].f < heap[m].f) m = l;
            if (r < heap.Count && heap[r].f < heap[m].f) m = r;
            if (m == i) break;
            (heap[m], heap[i]) = (heap[i], heap[m]); i = m;
        }
        return top;
    }

    Route Search(int goal, Dictionary<int, float> penalty)
    {
        int n = nodePos.Count;
        if (g == null || g.Length != n) { g = new float[n]; via = new int[n]; stamp = new int[n]; stampNow = 0; }
        stampNow++;
        heap.Clear();
        var goalPos = nodePos[goal];
        float vmax = Mathf.Max(roadKmh, 40f) / 3.6f;
        float H(int node) => StreetNet.Flat(nodePos[node], goalPos) / vmax;
        var startLead = new Dictionary<int, List<Vector3>>();
        foreach (var (node, cost, lead) in starts)
        {
            if (stamp[node] == stampNow && g[node] <= cost) continue;
            stamp[node] = stampNow; g[node] = cost; via[node] = -1; startLead[node] = lead;
            Push(cost + H(node), node);
        }
        int expanded = 0;
        while (heap.Count > 0)
        {
            var (f, u) = Pop();
            if (f - H(u) > g[u] + 1e-3f) continue;              // stale
            if (u == goal) break;
            if (++expanded > 60000) return null;
            foreach (int e in adj[u])
            {
                var ed = edges[e];
                int v = ed.a == u ? ed.b : ed.a;
                float c = ed.cost * (penalty != null && penalty.TryGetValue(e, out float pm) ? pm : 1f);
                float ng = g[u] + c;
                if (stamp[v] == stampNow && ng >= g[v]) continue;
                stamp[v] = stampNow; g[v] = ng; via[v] = e;
                Push(ng + H(v), v);
            }
        }
        if (stamp[goal] != stampNow) return null;
        // walk back
        var path = new List<int>();
        int at = goal;
        while (via[at] >= 0) { int e = via[at]; path.Add(e); at = edges[e].a == at ? edges[e].b : edges[e].a; }
        path.Reverse();
        var r = new Route();
        if (startLead.TryGetValue(at, out var leadPts)) r.pts.AddRange(leadPts);
        int cur = at;
        float trueSeconds = 0f;
        foreach (int e in path)
        {
            var ed = edges[e];
            bool fwd = ed.a == cur;
            AppendEdge(r.pts, ed, fwd);
            r.edges.Add(e); r.metres += ed.len; trueSeconds += ed.cost;
            if (ed.kind <= 2) { r.viaStreets = true; if (string.IsNullOrEmpty(r.via) && !string.IsNullOrEmpty(ed.name)) r.via = ed.name; }
            cur = fwd ? ed.b : ed.a;
        }
        if (r.pts.Count == 0) r.pts.Add(nodePos[goal]);
        // the bit from the bus to the first node
        if (r.pts.Count > 1) r.metres += StreetNet.Flat(r.pts[0], r.pts[1]);
        float startCost = 0f; foreach (var st in starts) if (st.node == at) startCost = st.cost;
        r.seconds = trueSeconds + startCost;
        return r;
    }

    void AppendEdge(List<Vector3> pts, Edge ed, bool forward)
    {
        if (ed.kind == 3)
        {
            float a = forward ? ed.s0 : ed.s1, b = forward ? ed.s1 : ed.s0;
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(b - a) / 15f));
            for (int k = 0; k <= n; k++) { road.PoseAt(Mathf.Lerp(a, b, k / (float)n), 0f, out var p, out _); pts.Add(p); }
        }
        else if (ed.net != null)
        {
            int s = ed.net.edgeStart[ed.netEdge], c = ed.net.edgeCount[ed.netEdge];
            if (forward) for (int k = 0; k < c; k++) pts.Add(ed.net.pts[s + k]);
            else for (int k = c - 1; k >= 0; k--) pts.Add(ed.net.pts[s + k]);
        }
        else { pts.Add(nodePos[forward ? ed.a : ed.b]); pts.Add(nodePos[forward ? ed.b : ed.a]); }
    }

    // ------------------------------------------------------------------ the next turn

    void UpdateManeuver(Vector3 pos)
    {
        var r = Shown;
        if (r == null || r.pts.Count < 2) { ManeuverIn = -1f; ManeuverText = TargetName; ManeuverGlyph = GFlag; return; }
        // where on the route the bus is now (the nearest point among the first stretch)
        int seg = 0; float bestD = float.MaxValue, segT = 0f;
        for (int i = 1; i < r.pts.Count && i < 200; i++)
        {
            var a = r.pts[i - 1]; var b = r.pts[i];
            var ab = new Vector2(b.x - a.x, b.z - a.z); float l2 = ab.sqrMagnitude;
            float t = l2 > 1e-4f ? Mathf.Clamp01(((pos.x - a.x) * ab.x + (pos.z - a.z) * ab.y) / l2) : 0f;
            float d = new Vector2(pos.x - (a.x + ab.x * t), pos.z - (a.z + ab.y * t)).magnitude;
            if (d < bestD) { bestD = d; seg = i - 1; segT = t; }
        }
        // walk ahead looking for a real turn: the heading 15 m before a point against 15 m after it
        float run = StreetNet.Flat(r.pts[seg], r.pts[seg + 1]) * (1f - segT);
        for (int i = seg + 1; i < r.pts.Count - 1; i++)
        {
            if (Span(r.pts, i, -1) < 6f || Span(r.pts, i, 1) < 6f) { run += StreetNet.Flat(r.pts[i], r.pts[i + 1]); continue; }
            var inDir = Dir(r.pts, i, -1); var outDir = Dir(r.pts, i, 1);
            float ang = Vector2.SignedAngle(new Vector2(outDir.x, outDir.z), new Vector2(inDir.x, inDir.z));   // + = right
            float abs = Mathf.Abs(ang);
            if (abs > 25f)
            {
                ManeuverIn = run;
                string side = ang > 0f ? "RIGHT" : "LEFT";
                ManeuverGlyph = abs > 150f ? GUturn : abs > 45f ? (ang > 0f ? GRight : GLeft) : (ang > 0f ? GSlightRight : GSlightLeft);
                string onto = StreetNameNear(r.pts[Mathf.Min(i + 2, r.pts.Count - 1)]);
                ManeuverText = abs > 150f ? "TURN ROUND" : (abs > 45f ? "TURN " : "KEEP ") + side + (onto.Length > 0 ? "  ·  " + onto.ToUpperInvariant() : "");
                return;
            }
            run += StreetNet.Flat(r.pts[i], r.pts[i + 1]);
            if (run > 3000f) break;
        }
        ManeuverIn = -1f; ManeuverGlyph = GStraight;
        ManeuverText = "STRAIGHT ON TO " + TargetName.ToUpperInvariant();
    }

    static float Span(List<Vector3> pts, int i, int sign)
    {
        float got = 0f; int k = i;
        while (got < 15f && k + sign >= 0 && k + sign < pts.Count) { got += StreetNet.Flat(pts[k], pts[k + sign]); k += sign; }
        return got;
    }

    static Vector3 Dir(List<Vector3> pts, int i, int sign)
    {
        var p = pts[i]; float need = 15f; int k = i;
        while (need > 0f && k + sign >= 0 && k + sign < pts.Count) { need -= StreetNet.Flat(pts[k], pts[k + sign]); k += sign; }
        var d = sign > 0 ? pts[k] - p : p - pts[k]; d.y = 0f;
        return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
    }

    string StreetNameNear(Vector3 p)
    {
        if (road.ProjectNear(p, 30f, out float s, out float lat) && Mathf.Abs(lat) < road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 2f)
        {
            var route = BusCatalog.GetRoute(SessionConfig.RouteId);
            return route != null ? (route.road ?? "") : "";
        }
        foreach (var n in StreetNet.All)
            if (n.Nearest(p, 12f, out int e, out _, out _, out _)) return n.edgeName[e] ?? "";
        return "";
    }

    /// <summary>Arrival at the next stop on the game clock along the shown route.</summary>
    public string Eta()
    {
        var r = Shown; var gc = GameClock.Instance;
        if (r == null || gc == null) return "";
        float minutes = r.seconds * Mathf.Max(0.0001f, gc.gameMinutesPerRealSecond);
        float at = Mathf.Repeat(gc.MinutesOfDay + minutes, 1440f);
        return $"{(int)(at / 60f):00}:{(int)(at % 60f):00}";
    }
}
