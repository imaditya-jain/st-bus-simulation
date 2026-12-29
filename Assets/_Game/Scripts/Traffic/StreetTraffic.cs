using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The cities' own traffic: cars, autos and bikes on the streets around the bus (StreetNet), keeping left, slowing for
/// the turns, waiting their turn at a junction (one vehicle in a junction at a time), stopping for whatever is in front
/// (another vehicle, the player's bus, the highway traffic at a mouth), and moving between the streets and our road:
/// at a street's mouth a vehicle waits at the stop line for a gap and turns left on to the road (TrafficManager takes it
/// over), and now and then one on the road turns left off it into a street. The vehicles are the TrafficManager's own
/// (borrowed from its pool), so one set of models, colours, people and sounds serves the road and the streets.
/// </summary>
public class StreetTraffic : MonoBehaviour
{
    public static StreetTraffic Instance { get; private set; }

    class Car
    {
        public TrafficVehicle v;
        public StreetNet net;
        public int edge; public bool fwd;          // the edge and which way (A to B)
        public float along, len;                  // metres from the node it set out from
        public int next = -1; public bool nextFwd;  // the edge after the node ahead (-1: none chosen / the road)
        public int prev = -1; public bool prevFwd; public float prevLen;
        public bool fromRoad; public Vector3 roadFrom, roadFromDir;   // turned in off our road (the curve starts on the road)
        public bool toRoad; public float roadS; public int roadDir;  // turning out on to our road at this mouth
        public float speed, cruise, lane, wait;
        public Vector3 pos, dir;
    }

    readonly List<Car> cars = new List<Car>();
    readonly Dictionary<(StreetNet, int), List<int>> adj = new Dictionary<(StreetNet, int), List<int>>();
    readonly Dictionary<(StreetNet, int), Car> junctionHeld = new Dictionary<(StreetNet, int), Car>();
    TrafficManager tm; BusController bus; RoadPath road;
    Rigidbody busBody;
    int targetDay = 12, targetNight = 5;
    float tick;
    const float R = 6f;                     // the turning curve: from 6 m before a node to 6 m after it

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        tm = FindAnyObjectByType<TrafficManager>();
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        if (tm == null || bus == null || road == null || StreetNet.All.Count == 0) { enabled = false; return; }
        busBody = bus.GetComponent<Rigidbody>();
        float level = GameSettings.TrafficMultiplier * GameSettings.TrafficScale;
        targetDay = Mathf.RoundToInt(targetDay * level); targetNight = Mathf.RoundToInt(targetNight * level);
        foreach (var n in StreetNet.All)
            for (int e = 0; e < n.EdgeCount; e++)
            {
                foreach (int node in new[] { n.edgeA[e], n.edgeB[e] })
                {
                    if (!adj.TryGetValue((n, node), out var l)) adj[(n, node)] = l = new List<int>();
                    l.Add(e);
                }
            }
    }

    int Target => Mathf.RoundToInt((DayNight.SunElevation < -4f ? targetNight : targetDay) * GameSettings.TrafficLoad);   // AdaptiveQuality may thin it

    // ------------------------------------------------------------------ geometry

    static float LaneFor(StreetNet n, int e, string type) => Mathf.Clamp(n.edgeHalf[e] * 0.5f, 1.1f, 2.2f) + (type == "bike" ? 0.6f : 0f);

    /// <summary>A point d metres along an edge from the node it is driven from, shifted to the left lane.</summary>
    static Vector3 At(StreetNet n, int e, bool fwd, float d, float lane, out Vector3 dir)
    {
        float len = n.edgeLen[e];
        n.PoseOn(e, fwd ? d : len - d, out var p, out var dAB);
        dir = fwd ? dAB : -dAB;
        var left = -Vector3.Cross(Vector3.up, dir);
        return p + left * lane;
    }

    int NodeAhead(Car c) => c.fwd ? c.net.edgeB[c.edge] : c.net.edgeA[c.edge];
    int NodeBehind(Car c) => c.fwd ? c.net.edgeA[c.edge] : c.net.edgeB[c.edge];

    static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, float t, out Vector3 dir)
    {
        float u = 1f - t;
        dir = 2f * u * (b - a) + 2f * t * (c - b); dir.y = 0f;
        dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    void Pose(Car c)
    {
        float lane = c.lane;
        float r = Mathf.Min(R, c.len * 0.45f);
        if (c.fromRoad && c.along < r)
        {
            var end = At(c.net, c.edge, c.fwd, r, lane, out _);
            var node = c.net.nodes[NodeBehind(c)];
            float t = Mathf.Clamp01((c.along + r) / (2f * r));
            c.pos = Bez(c.roadFrom, node, end, t, out c.dir);
            return;
        }
        if (c.prev >= 0 && c.along < r)
        {
            float pr = Mathf.Min(R, c.prevLen * 0.45f);
            var a = At(c.net, c.prev, c.prevFwd, c.prevLen - pr, lane, out var da);
            var b = At(c.net, c.edge, c.fwd, r, lane, out var db);
            var node = c.net.nodes[NodeBehind(c)];
            float t = 0.5f + 0.5f * Mathf.Clamp01(c.along / r);
            c.pos = Bez(a, node + Corner(da, db, lane), b, t, out c.dir);
            return;
        }
        if (c.along > c.len - r && (c.next >= 0 || c.toRoad))
        {
            var a = At(c.net, c.edge, c.fwd, c.len - r, lane, out var da);
            var node = c.net.nodes[NodeAhead(c)];
            Vector3 b, db;
            if (c.toRoad) { b = RoadPoint(c.roadS + c.roadDir * r, c.roadDir, out db); }
            else
            {
                float nr = Mathf.Min(R, c.net.edgeLen[c.next] * 0.45f);
                b = At(c.net, c.next, c.nextFwd, nr, lane, out db);
            }
            // (out on to the road the whole curve is driven before the road takes the vehicle over; into the next street
            // the second half is driven on that street, below)
            float t = c.toRoad ? Mathf.Clamp01((c.along - (c.len - r)) / (2f * r)) : 0.5f * Mathf.Clamp01((c.along - (c.len - r)) / r);
            c.pos = Bez(a, node + (c.toRoad ? Vector3.zero : Corner(da, db, lane)), b, t, out c.dir);
            return;
        }
        c.pos = At(c.net, c.edge, c.fwd, Mathf.Clamp(c.along, 0f, c.len), lane, out c.dir);
    }

    /// <summary>The lane's corner point at a node (the left lanes of the two streets meet inside the turn).</summary>
    static Vector3 Corner(Vector3 dIn, Vector3 dOut, float lane)
    {
        var l1 = -Vector3.Cross(Vector3.up, dIn); var l2 = -Vector3.Cross(Vector3.up, dOut);
        var m = l1 + l2;
        return m.sqrMagnitude > 0.01f ? m.normalized * lane : l1 * lane;
    }

    Vector3 RoadPoint(float s, int dir, out Vector3 d)
    {
        s = Mathf.Clamp(s, 0f, road.Length);
        road.PoseAt(s, road.LaneLateral(s, dir, 0), out var p, out var rot);
        d = rot * Vector3.forward * dir;
        return p;
    }

    // ------------------------------------------------------------------ choosing the way

    void ChooseNext(Car c)
    {
        c.next = -1; c.toRoad = false;
        int node = NodeAhead(c);
        float ms = c.net.nodeRoadS[node];
        if (ms >= 0f)
        {
            // a mouth on our road: out with a left turn (the side the street is on says which way that is)
            road.Project(c.net.nodes[node], out _, out float lat);
            c.toRoad = true; c.roadS = ms; c.roadDir = lat < 0f ? 1 : -1;
            return;
        }
        if (!adj.TryGetValue((c.net, node), out var list)) return;
        var options = new List<int>();
        foreach (int e in list) if (e != c.edge && c.net.edgeLen[e] > 4f) options.Add(e);
        if (options.Count == 0) return;                     // a dead end: it turns round there
        // mostly straight on or a gentle turn; main streets preferred
        int pick = options[0]; float best = float.MinValue;
        foreach (int e in options)
        {
            bool f = c.net.edgeA[e] == node;
            c.net.PoseOn(e, f ? 1f : c.net.edgeLen[e] - 1f, out _, out var d); if (!f) d = -d;
            At(c.net, c.edge, c.fwd, c.len - 1f, 0f, out var din);
            float score = Vector3.Dot(din, d) * 0.6f + c.net.edgeKind[e] * 0.35f + Random.value * 1.1f;
            if (score > best) { best = score; pick = e; }
        }
        c.next = pick; c.nextFwd = c.net.edgeA[pick] == node;
    }

    float TurnAngle(Car c)
    {
        if (c.next < 0 && !c.toRoad) return 180f;
        At(c.net, c.edge, c.fwd, c.len - 1f, 0f, out var din);
        Vector3 dout;
        if (c.toRoad) RoadPoint(c.roadS, c.roadDir, out dout);
        else At(c.net, c.next, c.nextFwd, 1f, 0f, out dout);
        return Vector3.Angle(din, dout);
    }

    // ------------------------------------------------------------------ the road hands one over (a left turn off it)

    /// <summary>
    /// Called by TrafficManager for a vehicle in the left lane that has just driven from s0 to s1: if a street's mouth on
    /// its left lies just ahead, it may turn in (then this takes it over and returns true).
    /// </summary>
    public bool TurnOff(TrafficVehicle v, float s0, float s1)
    {
        if (!enabled || road == null || tm == null || cars.Count >= Target + 3) return false;   // (not started yet: TrafficManager's FixedUpdate can come first)
        if (v.typeName != "car" && v.typeName != "auto" && v.typeName != "bike") return false;
        int dir = v.dir;
        foreach (var n in StreetNet.All)
            for (int i = 0; i < n.nodeRoadS.Length; i++)
            {
                float ms = n.nodeRoadS[i];
                if (ms < 0f) continue;
                float turnAt = ms - dir * R;                       // the curve starts 6 m before the mouth
                if (!((s0 - turnAt) * (s1 - turnAt) <= 0f)) continue;
                road.Project(n.nodes[i], out _, out float lat);
                bool left = dir > 0 ? lat < 0f : lat > 0f;
                if (!left || Random.value > 0.35f) continue;
                if (!adj.TryGetValue((n, i), out var list) || list.Count == 0) continue;
                int e = list[Random.Range(0, list.Count)];
                var c = new Car { v = v, net = n, edge = e, fwd = n.edgeA[e] == i, len = n.edgeLen[e], fromRoad = true };
                c.roadFrom = v.transform.position; c.roadFromDir = v.transform.forward;
                c.lane = LaneFor(n, e, v.typeName);
                c.along = -Mathf.Min(R, c.len * 0.45f);
                c.cruise = Cruise(n, e, v); c.speed = Mathf.Min(v.speed, 6f);
                ChooseNext(c);
                cars.Add(c);
                return true;
            }
        return false;
    }

    static float Cruise(StreetNet n, int e, TrafficVehicle v)
    {
        float kmh = n.edgeKind[e] == 2 ? 34f : n.edgeKind[e] == 1 ? 24f : 15f;
        if (v.typeName == "bike") kmh *= 1.1f; else if (v.typeName == "auto") kmh *= 0.85f;
        return kmh / 3.6f * Random.Range(0.8f, 1.1f);
    }

    // ------------------------------------------------------------------ per frame

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        var busPos = bus.transform.position;
        var busFwd = bus.transform.forward;
        junctionHeld.Clear();
        foreach (var c in cars)
        {
            // who is in a junction: within 9 m of a node, coming or going
            if (c.len - c.along < 9f) junctionHeld[(c.net, NodeAhead(c))] = c;
            else if (c.along < 4f && !c.fromRoad) junctionHeld[(c.net, NodeBehind(c))] = c;
        }
        var done = new List<Car>();
        foreach (var c in cars)
        {
            var v = c.v;
            float target = c.cruise;
            float r = Mathf.Min(R, c.len * 0.45f);
            // slow for the turn ahead
            if (c.len - c.along < 22f)
            {
                float ang = TurnAngle(c);
                float turnKmh = ang > 150f ? 8f : ang > 60f ? 14f : ang > 30f ? 20f : 99f;
                target = Mathf.Min(target, turnKmh / 3.6f + (c.len - c.along) * 0.35f);
            }
            float stopAt = float.MaxValue;              // metres ahead to stand at
            // its turn at the junction
            int ahead = NodeAhead(c);
            if (c.len - c.along < 12f && c.next >= 0 && junctionHeld.TryGetValue((c.net, ahead), out var holder) && holder != c && holder.len - holder.along < c.len - c.along)
                stopAt = Mathf.Min(stopAt, c.len - c.along - 8f);
            // out on to the road: wait at the stop line for a gap in the left lane
            if (c.toRoad && c.len - c.along < r + 4f && c.wait >= 0f)
            {
                if (tm.LaneFree(c.roadS, c.roadDir, 30f, 18f)) c.wait = -1f;          // committed
                else stopAt = Mathf.Min(stopAt, c.len - r - c.along - 0.5f);
            }
            // anything in front: another car, the bus, a highway vehicle
            float obstacle = Obstacle(c, busPos, busFwd);
            if (obstacle < float.MaxValue) stopAt = Mathf.Min(stopAt, obstacle - 3f);
            if (stopAt < float.MaxValue) target = Mathf.Min(target, Mathf.Max(0f, stopAt) * 0.8f);
            float brake = stopAt < 4f ? 12f : 6f;
            c.speed = Mathf.Max(0f, c.speed + Mathf.Clamp(target - c.speed, -brake * dt, 2.4f * dt));
            c.along += c.speed * dt;
            v.speed = c.speed;

            // past the curve's middle into the next edge (or on to the road)
            if (c.along >= c.len)
            {
                if (c.toRoad)
                {
                    if (c.along >= c.len + Mathf.Min(R, c.len * 0.45f))
                    {
                        if (!tm.Adopt(v, Mathf.Clamp(c.roadS + c.roadDir * Mathf.Min(R, c.len * 0.45f), 0f, road.Length), c.roadDir, c.speed))
                            tm.GiveBack(v);                         // (by a bus stand, where the road keeps no traffic)
                        done.Add(c); continue;
                    }
                }
                else if (c.next >= 0)
                {
                    float over = c.along - c.len;
                    c.prev = c.edge; c.prevFwd = c.fwd; c.prevLen = c.len;
                    c.edge = c.next; c.fwd = c.nextFwd; c.len = c.net.edgeLen[c.edge]; c.along = over;
                    c.fromRoad = false; c.lane = LaneFor(c.net, c.edge, v.typeName);
                    c.cruise = Cruise(c.net, c.edge, v);
                    ChooseNext(c);
                }
                else
                {
                    // a dead end: turn round
                    c.prev = -1; c.fromRoad = false; c.fwd = !c.fwd; c.along = 0f; c.speed = 0f;
                    ChooseNext(c);
                }
            }
            if (c.along > 0f && c.fromRoad && c.along > R) c.fromRoad = false;
            if (c.prev >= 0 && c.along > R) c.prev = -1;
            Pose(c);
            var p = c.pos; p.y += 0.03f;
            v.rb.MovePosition(p);
            v.rb.MoveRotation(Quaternion.LookRotation(c.dir));
            if (v.engine != null) v.UpdateEngine(dt, (p - busPos).sqrMagnitude < (v.sound.range + 5f) * (v.sound.range + 5f));
        }
        foreach (var c in done) cars.Remove(c);
    }

    /// <summary>Metres to the nearest thing in this car's way (within 25 m, overlapping its width), or MaxValue.</summary>
    float Obstacle(Car c, Vector3 busPos, Vector3 busFwd)
    {
        var p = c.pos; var f = c.dir; var right = Vector3.Cross(Vector3.up, f);
        float best = float.MaxValue;
        void Check(Vector3 q, float halfLen, float halfWid)
        {
            var d = q - p; d.y = 0f;
            float ahead = Vector3.Dot(d, f), side = Mathf.Abs(Vector3.Dot(d, right));
            if (ahead <= 0f || ahead > 25f + halfLen) return;
            if (side > c.v.halfWidth + halfWid + 0.4f) return;
            float gap = ahead - halfLen - c.v.halfLength;
            if (gap < best) best = gap;
        }
        Check(busPos, 5.6f, 1.3f);
        foreach (var o in cars) if (o != c) Check(o.pos, o.v.halfLength, o.v.halfWidth);
        if (tm != null) foreach (var w in tm.Active) if ((w.transform.position - p).sqrMagnitude < 900f) Check(w.transform.position, w.halfLength, w.halfWidth);
        return best;
    }

    void Update()
    {
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.5f;
        var busPos = bus.transform.position;
        // retire what is far behind
        for (int i = cars.Count - 1; i >= 0; i--)
        {
            var c = cars[i];
            if ((c.pos - busPos).sqrMagnitude > 330f * 330f) { tm.GiveBack(c.v); cars.RemoveAt(i); }
        }
        if (cars.Count < Target) Spawn(busPos);
    }

    void Spawn(Vector3 busPos)
    {
        var cam = Camera.main;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            var n = StreetNet.All[Random.Range(0, StreetNet.All.Count)];
            if (n.EdgeCount == 0) continue;
            int e = Random.Range(0, n.EdgeCount);
            if (n.edgeLen[e] < 20f) continue;
            float d = Random.Range(8f, n.edgeLen[e] - 8f);
            bool fwd = Random.value < 0.5f;
            n.PoseOn(e, d, out var p, out _);
            float dist = StreetNet.Flat(p, busPos);
            if (dist < 70f || dist > 260f) continue;
            // not popping up in plain sight
            if (cam != null && dist < 160f)
            {
                var vp = cam.WorldToViewportPoint(p);
                if (vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f) continue;
            }
            bool clear = true;
            foreach (var o in cars) if ((o.pos - p).sqrMagnitude < 15f * 15f) { clear = false; break; }
            if (!clear) continue;
            string type = n.edgeKind[e] == 0 ? (Random.value < 0.5f ? "bike" : Random.value < 0.6f ? "auto" : "car")
                                             : (Random.value < 0.55f ? "car" : Random.value < 0.5f ? "auto" : "bike");
            var v = tm.Borrow(type);
            if (v == null) v = tm.Borrow("car");
            if (v == null) return;
            var c = new Car { v = v, net = n, edge = e, fwd = fwd, len = n.edgeLen[e], along = fwd ? d : n.edgeLen[e] - d };
            c.lane = LaneFor(n, e, type);
            c.cruise = Cruise(n, e, v); c.speed = c.cruise * 0.7f;
            ChooseNext(c);
            Pose(c);
            var pp = c.pos; pp.y += 0.03f;
            v.transform.SetPositionAndRotation(pp, Quaternion.LookRotation(c.dir));
            v.rb.position = pp; v.rb.rotation = Quaternion.LookRotation(c.dir);
            cars.Add(c);
            return;
        }
    }

    public int Count => cars.Count;

    /// <summary>Back to the pool: every street vehicle whose body comes within `halfWidth` either side of a pose, from
    /// `behind` metres behind it to `ahead` metres in front, on the same level (TowService, as TrafficManager.ClearAround).</summary>
    public int ClearAround(Vector3 pos, Quaternion rot, float halfWidth, float behind, float ahead)
    {
        if (tm == null) return 0;
        var right = rot * Vector3.right; var fwd = rot * Vector3.forward;
        int n = 0;
        for (int i = cars.Count - 1; i >= 0; i--)
        {
            var c = cars[i];
            var d = c.pos - pos;
            float x = Mathf.Abs(Vector3.Dot(d, right)), z = Vector3.Dot(d, fwd);
            if (x < halfWidth + c.v.halfWidth && z > -behind - c.v.halfLength && z < ahead + c.v.halfLength && Mathf.Abs(d.y) < 6f)
            {
                tm.GiveBack(c.v); cars.RemoveAt(i); n++;
            }
        }
        return n;
    }
}
