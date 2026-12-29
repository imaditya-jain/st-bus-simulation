using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Nagpur Metro running on the viaducts as a real service: on every stretch of viaduct the city built (CityBuilder), each
/// track has trains running one way through it - a three-coach train every couple of minutes, already spread along the
/// line when the bus arrives - accelerating out of the stations, cruising at 60 km/h, braking to a stop at every
/// station's platform for 20 s, and running on out of the built town (taken back at the far end, out of sight in the
/// haze). White coaches with the orange band, lit saloons at night, a rumble as they pass over the bus. Built and moved
/// only while the bus is within 2 km of a stretch.
/// </summary>
public class MetroTrains : MonoBehaviour
{
    public Vector3[] points;               // track centre-line points (deck surface), all stretches one after another
    public int[] starts;                   // index of the first point of each stretch
    public Vector3[] stations;
    public Material body, stripe, glass, dark;

    const float CoachLength = 21f, Gap = 0.7f, TrackOffset = 1.45f, Cruise = 16.7f, Accel = 0.9f, Dwell = 20f, Headway = 150f;
    const int Coaches = 3;

    class Train { public float d, v, wait; public bool stopped; public int nextStation; public Transform[] coaches; }

    class Track
    {
        public List<Vector3> path; public float[] cum; public float length; public float[] stationDs;
        public readonly List<Train> running = new List<Train>();
        public float spawnTimer;
    }

    class Stretch { public Vector3 centre; public float radius; public readonly List<Track> tracks = new List<Track>(); }

    readonly List<Stretch> stretches = new List<Stretch>();
    readonly Stack<Transform[]> pool = new Stack<Transform[]>();
    Transform player;
    Mesh coachMesh;
    float TrainLength => Coaches * CoachLength + (Coaches - 1) * Gap;

    void Start()
    {
        var bus = FindAnyObjectByType<BusController>();
        player = bus != null ? bus.transform : null;
        if (points == null || starts == null || points.Length < 4) { enabled = false; return; }
        coachMesh = BuildCoach();
        for (int k = 0; k < starts.Length; k++)
        {
            int a = starts[k], b = k + 1 < starts.Length ? starts[k + 1] : points.Length;
            var line = new List<Vector3>();
            for (int i = a; i < b; i++) line.Add(points[i]);
            if (Length(line) < TrainLength + 60f) continue;
            var st = new Stretch();
            var bounds = new Bounds(line[0], Vector3.zero);
            foreach (var p in line) bounds.Encapsulate(p);
            st.centre = bounds.center; st.radius = bounds.extents.magnitude;
            foreach (int side in new[] { -1, 1 })
            {
                var path = Offset(line, side * TrackOffset);
                if (side > 0) path.Reverse();                  // trains keep left: each track runs one way
                var tr = new Track { path = path, cum = Cum(path) };
                tr.length = tr.cum[tr.cum.Length - 1];
                tr.stationDs = StationsOn(path, tr.cum);
                // the service already running: trains spread along the line a headway apart, one perhaps at a platform
                for (float d = Random.Range(0f, Headway * Cruise * 0.5f) + TrainLength; d < tr.length - 10f; d += Headway * Cruise * 0.6f)
                    tr.running.Add(new Train { d = d, v = Cruise * 0.8f, nextStation = NextStation(tr, d) });
                tr.spawnTimer = Random.Range(20f, Headway);
                st.tracks.Add(tr);
            }
            stretches.Add(st);
        }
    }

    static int NextStation(Track tr, float d)
    {
        for (int i = 0; i < tr.stationDs.Length; i++) if (tr.stationDs[i] > d + 1f) return i;
        return tr.stationDs.Length;
    }

    static float Length(List<Vector3> l) { float s = 0f; for (int i = 1; i < l.Count; i++) s += Vector3.Distance(l[i - 1], l[i]); return s; }
    static float[] Cum(List<Vector3> l) { var c = new float[l.Count]; for (int i = 1; i < l.Count; i++) c[i] = c[i - 1] + Vector3.Distance(l[i - 1], l[i]); return c; }

    static List<Vector3> Offset(List<Vector3> l, float off)
    {
        var o = new List<Vector3>(l.Count);
        for (int i = 0; i < l.Count; i++)
        {
            var t = l[Mathf.Min(l.Count - 1, i + 1)] - l[Mathf.Max(0, i - 1)]; t.y = 0f;
            var r = new Vector3(t.z, 0f, -t.x).normalized;
            o.Add(l[i] + r * off);
        }
        return o;
    }

    float[] StationsOn(List<Vector3> path, float[] cum)
    {
        var list = new List<float>();
        if (stations != null)
            foreach (var st in stations)
            {
                float best = float.MaxValue, at = -1f;
                for (int i = 0; i < path.Count; i++) { var dv = path[i] - st; dv.y = 0f; float dd = dv.sqrMagnitude; if (dd < best) { best = dd; at = cum[i]; } }
                // the train stops with its middle at the platform's middle
                if (best < 40f * 40f) list.Add(at + TrainLengthStatic * 0.5f);
            }
        list.Sort();
        return list.ToArray();
    }
    static float TrainLengthStatic => Coaches * CoachLength + (Coaches - 1) * Gap;

    static Vector3 At(Track t, float d, out Vector3 fwd)
    {
        d = Mathf.Clamp(d, 0f, t.length);
        int i = System.Array.BinarySearch(t.cum, d);
        if (i < 0) i = ~i;
        i = Mathf.Clamp(i, 1, t.cum.Length - 1);
        float f = Mathf.InverseLerp(t.cum[i - 1], t.cum[i], d);
        fwd = (t.path[i] - t.path[i - 1]).normalized;
        return Vector3.Lerp(t.path[i - 1], t.path[i], f);
    }

    Transform[] TakeCoaches()
    {
        if (pool.Count > 0) { var c = pool.Pop(); foreach (var x in c) x.gameObject.SetActive(true); return c; }
        var coaches = new Transform[Coaches];
        for (int c = 0; c < Coaches; c++)
        {
            var go = new GameObject("MetroCoach");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = coachMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { body, stripe, glass, dark };
            coaches[c] = go.transform;
        }
        return coaches;
    }

    void GiveBack(Train t)
    {
        if (t.coaches == null) return;
        foreach (var c in t.coaches) c.gameObject.SetActive(false);
        pool.Push(t.coaches); t.coaches = null;
    }

    void Update()
    {
        if (stretches.Count == 0) return;
        if (glass != null) glass.SetColor("_EmissionColor", DayNight.IsNight ? new Color(1f, 0.95f, 0.8f) * 0.8f : Color.black);
        float dt = Time.deltaTime, len = TrainLength;
        foreach (var st in stretches)
        {
            bool near = player == null || (player.position - st.centre).sqrMagnitude < (st.radius + 2000f) * (st.radius + 2000f);
            foreach (var tr in st.tracks)
            {
                // a new train comes in at the start of the line every headway (also while the bus is away: the timetable runs on)
                tr.spawnTimer -= dt;
                if (tr.spawnTimer <= 0f)
                {
                    tr.spawnTimer = Headway * Random.Range(0.85f, 1.15f);
                    if (tr.running.Count == 0 || tr.running[tr.running.Count - 1].d > len + 120f)
                        tr.running.Add(new Train { d = 0f, v = Cruise * 0.7f, nextStation = NextStation(tr, 0f) });
                }
                for (int k = tr.running.Count - 1; k >= 0; k--)
                {
                    var t = tr.running[k];
                    Move(tr, t, k > 0 ? tr.running[k - 1] : null, dt);
                    if (t.d - len > tr.length) { GiveBack(t); tr.running.RemoveAt(k); continue; }   // ran on out of the town
                    if (!near) { GiveBack(t); continue; }
                    if (t.coaches == null) t.coaches = TakeCoaches();
                    for (int c = 0; c < Coaches; c++)
                    {
                        float dc = t.d - (c * (CoachLength + Gap) + CoachLength * 0.5f);
                        if (dc < 0f || dc > tr.length) { t.coaches[c].gameObject.SetActive(false); continue; }   // still off the built viaduct
                        t.coaches[c].gameObject.SetActive(true);
                        var p = At(tr, dc, out var fwd);
                        t.coaches[c].SetPositionAndRotation(p, Quaternion.LookRotation(fwd, Vector3.up));
                    }
                }
            }
        }
    }

    /// <summary>One train's run: brake to stop at the next platform (the train ahead's tail too, keeping 150 m), wait, go.</summary>
    void Move(Track tr, Train t, Train ahead, float dt)
    {
        if (t.wait > 0f) { t.wait -= dt; t.v = 0f; return; }
        float limit = float.MaxValue;
        if (t.nextStation < tr.stationDs.Length) limit = tr.stationDs[t.nextStation] - t.d;
        if (ahead != null) limit = Mathf.Min(limit, ahead.d - TrainLength - 150f - t.d);
        float want = Mathf.Min(Cruise, Mathf.Sqrt(2f * Accel * Mathf.Max(0f, limit - 0.3f)));
        t.v = Mathf.MoveTowards(t.v, want, Accel * 1.2f * dt);
        t.d += t.v * dt;
        if (t.nextStation < tr.stationDs.Length && tr.stationDs[t.nextStation] - t.d < 0.5f && t.v < 0.4f)
        {
            t.d = tr.stationDs[t.nextStation]; t.v = 0f; t.wait = Dwell; t.nextStation++;
        }
    }

    /// <summary>One coach: body with a tapered nose at both ends, the orange band, a glass band, a roof, bogies and the shoes.</summary>
    static Mesh BuildCoach()
    {
        var mk = new MeshKit(4);
        float L = CoachLength, W = 2.9f;
        mk.Box(0, new Vector3(0f, 2.0f, 0f), Quaternion.identity, new Vector3(W, 2.6f, L - 1.2f));                    // body
        mk.Box(0, new Vector3(0f, 1.9f, L * 0.5f - 0.5f), Quaternion.Euler(-8f, 0f, 0f), new Vector3(W - 0.2f, 2.4f, 1.2f));  // ends, slightly raked
        mk.Box(0, new Vector3(0f, 1.9f, -L * 0.5f + 0.5f), Quaternion.Euler(8f, 0f, 0f), new Vector3(W - 0.2f, 2.4f, 1.2f));
        mk.Box(1, new Vector3(0f, 1.25f, 0f), Quaternion.identity, new Vector3(W + 0.02f, 0.35f, L - 1.0f));             // orange band
        mk.Box(2, new Vector3(0f, 2.45f, 0f), Quaternion.identity, new Vector3(W + 0.03f, 0.95f, L - 2.4f));             // windows
        mk.Box(2, new Vector3(0f, 2.3f, L * 0.5f - 0.02f), Quaternion.identity, new Vector3(W - 0.6f, 1.0f, 0.06f));     // cab glass
        mk.Box(2, new Vector3(0f, 2.3f, -L * 0.5f + 0.02f), Quaternion.identity, new Vector3(W - 0.6f, 1.0f, 0.06f));
        mk.Box(0, new Vector3(0f, 3.4f, 0f), Quaternion.identity, new Vector3(W - 0.4f, 0.25f, L - 2f));                 // roof
        foreach (float z in new[] { -L * 0.32f, L * 0.32f })
        {
            mk.Box(3, new Vector3(0f, 0.45f, z), Quaternion.identity, new Vector3(2.2f, 0.55f, 2.6f));                     // bogie
            foreach (float x in new[] { -0.75f, 0.75f }) foreach (float dz in new[] { -0.8f, 0.8f })
                mk.Tube(3, new Vector3(x - 0.1f, 0.42f, z + dz), new Vector3(x + 0.1f, 0.42f, z + dz), 0.42f, 0.42f, 10);
        }
        return mk.ToMesh("MetroCoach");
    }
}
