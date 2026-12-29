using UnityEngine;

/// <summary>
/// The centre line of one built road, saved in the scene by the road builder, with its cross-section per point
/// (carriageway half-width including curve widening, median, shoulder edge, superelevation).
/// Later systems (traffic, bus stops, route progress, fares, the world streamer) read distances from here.
/// Queries use a spatial grid, so they stay cheap on roads of tens of kilometres.
/// </summary>
public class RoadPath : MonoBehaviour
{
    public string fromCity = "Nagpur";
    public string toCity = "Wardha";
    public float realKm = 78f;
    public float trafficSpeedScale = 1f;   // 1 = state road; national highways have faster traffic
    public Vector3[] points;       // 1 m spacing along the road, driving direction
    public float[] cumulative;     // metres from the start for each point

    [Header("Cross-section")]
    public string roadName = "State road";
    public int lanesPerDir = 1;    // 1 two-lane road, 2 four-lane highway, 3 six-lane expressway
    public float laneWidth = 3.5f;
    public float median;           // metres between the two carriageways (0 = undivided)
    public float shoulder = 1.5f;  // paved shoulder each side
    public float taper = 90f;      // metres over which a wide road narrows to two lanes
    public float taperStart = 20f; // distance from each end where the widening starts (the city's edge on real routes)
    public bool expressway;        // access-controlled: no two-wheelers, autos or tractors

    [Header("Per point (from the builder)")]
    public float[] carriage;       // centre line to the outer edge of the carriageway, curve widening included
    public float[] medianHalf;     // centre line to the median kerb
    public float[] outer;          // centre line to the outer edge of the shoulder
    public float[] bank;           // superelevation (rise per metre of width; + = the right edge is higher)
    public byte[] lanes;           // lanes each way at this point (city streets are wider than the highway they join)

    bool HasArrays => carriage != null && carriage.Length == points.Length;

    /// <summary>1 on the open road, 0 at the very ends (two lanes into the stand).</summary>
    public float TaperAt(float s)
    {
        if (lanesPerDir <= 1 && median <= 0f) return 1f;
        float d = Mathf.Min(s, Length - s);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(taperStart, taperStart + taper, d));
    }

    public float MedianAt(float s) => HasArrays ? medianHalf[IndexAt(s)] * 2f : median * TaperAt(s);
    /// <summary>Centre line to the outer edge of the carriageway.</summary>
    public float CarriageHalfAt(float s) => HasArrays ? carriage[IndexAt(s)] : Mathf.Lerp(3.5f, median * 0.5f + lanesPerDir * laneWidth, TaperAt(s));
    /// <summary>Centre line to the outer edge of the shoulder.</summary>
    public float HalfWidthAt(float s) => HasArrays ? outer[IndexAt(s)] : CarriageHalfAt(s) + shoulder;
    public float BankAt(float s) => HasArrays && bank != null && bank.Length == points.Length ? bank[IndexAt(s)] : 0f;

    /// <summary>
    /// Lateral position (right of the centre line is positive) of lane k for traffic going dir (+1 = increasing s).
    /// India keeps left: lane 0 is the outer (slow) lane, the highest lane is next to the median (overtaking).
    /// </summary>
    public float LaneLateral(float s, int dir, int k)
    {
        k = Mathf.Clamp(k, 0, lanesPerDir - 1);
        float off;
        if (HasArrays)
        {
            int i = IndexAt(s);
            int n = LanesAt(s);
            k = Mathf.Clamp(k, 0, n - 1);
            float m = medianHalf[i], c = carriage[i];
            float lane = (c - m) / n;
            off = m + lane * (n - k - 0.5f);
        }
        else
        {
            float full = median * 0.5f + laneWidth * (lanesPerDir - k - 0.5f);
            off = Mathf.Lerp(1.75f, full, TaperAt(s));
        }
        return dir > 0 ? -off : off;
    }

    /// <summary>Lanes each way at distance s.</summary>
    public int LanesAt(float s) => lanes != null && lanes.Length == points.Length ? Mathf.Max(1, (int)lanes[IndexAt(s)]) : lanesPerDir;

    public float Length => cumulative != null && cumulative.Length > 0 ? cumulative[cumulative.Length - 1] : 0f;
    public float MetresPerRealKm => Length / realKm;

    public float MetresToKm(float metres) => metres / MetresPerRealKm;

    public int IndexAt(float s)
    {
        int lo = 0, hi = cumulative.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (cumulative[mid] < s) lo = mid + 1; else hi = mid;
        }
        return Mathf.Clamp(lo, 0, points.Length - 1);
    }

    public Vector3 PointAt(float s) => points[IndexAt(s)];

    public Vector3 DirectionAt(float s)
    {
        int i = IndexAt(s);
        int a = Mathf.Max(0, i - 1), b = Mathf.Min(points.Length - 1, i + 1);
        var d = points[b] - points[a];
        d.y = 0f;
        return d.normalized;
    }

    /// <summary>Height of the road surface at distance s and lateral offset (superelevation included).</summary>
    public float SurfaceY(float s, float lateral)
    {
        PoseAt(s, 0f, out var p, out _);
        return p.y + BankAt(s) * lateral;
    }

    // ------------------------------------------------------------------ spatial index

    const float Cell = 32f;
    const int Step = 2;            // index every second point (2 m)
    System.Collections.Generic.Dictionary<long, int[]> grid;
    float gridX0, gridZ0;

    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    void BuildIndex()
    {
        var tmp = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
        gridX0 = float.MaxValue; gridZ0 = float.MaxValue;
        foreach (var p in points) { gridX0 = Mathf.Min(gridX0, p.x); gridZ0 = Mathf.Min(gridZ0, p.z); }
        gridX0 -= Cell; gridZ0 -= Cell;
        for (int i = 0; i < points.Length; i += Step)
        {
            long k = Key(Mathf.FloorToInt((points[i].x - gridX0) / Cell), Mathf.FloorToInt((points[i].z - gridZ0) / Cell));
            if (!tmp.TryGetValue(k, out var l)) tmp[k] = l = new System.Collections.Generic.List<int>();
            l.Add(i);
        }
        grid = new System.Collections.Generic.Dictionary<long, int[]>(tmp.Count);
        foreach (var kv in tmp) grid[kv.Key] = kv.Value.ToArray();
    }

    /// <summary>Index of the closest centre-line point (searching outwards ring by ring), -1 beyond maxDistance.</summary>
    public int NearestIndex(Vector3 world, float maxDistance = 1e9f)
    {
        if (points == null || points.Length == 0) return -1;
        if (grid == null) BuildIndex();
        int cx = Mathf.FloorToInt((world.x - gridX0) / Cell), cz = Mathf.FloorToInt((world.z - gridZ0) / Cell);
        int best = -1; float bestSq = float.MaxValue;
        int maxRing = Mathf.Min(4000, Mathf.CeilToInt(maxDistance / Cell) + 1);
        for (int r = 0; r <= maxRing; r++)
        {
            // only ring r's cells: whole columns at its two sides, the top and bottom cell between (the same cells in the
            // same order as walking the square and skipping its inside, which cost O(r^2) a ring)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r, dzStep = (dx == -r || dx == r) ? 1 : 2 * r; dz <= r; dz += dzStep)
                {
                    if (!grid.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
                    foreach (int i in list)
                    {
                        float ddx = points[i].x - world.x, ddz = points[i].z - world.z, sq = ddx * ddx + ddz * ddz;
                        if (sq < bestSq) { bestSq = sq; best = i; }
                    }
                }
            // a point found in ring r is exact once the next ring cannot be closer
            if (best >= 0 && Mathf.Sqrt(bestSq) <= r * Cell) break;
            if (r * Cell > maxDistance + Cell && best < 0) break;
        }
        if (best < 0) return -1;
        // refine between the indexed points
        int lo = Mathf.Max(0, best - Step), hi = Mathf.Min(points.Length - 1, best + Step);
        for (int i = lo; i <= hi; i++)
        {
            float ddx = points[i].x - world.x, ddz = points[i].z - world.z, sq = ddx * ddx + ddz * ddz;
            if (sq < bestSq) { bestSq = sq; best = i; }
        }
        return bestSq <= maxDistance * maxDistance ? best : -1;
    }

    /// <summary>Distance along the road of the closest centre-line point to a world position.</summary>
    public float DistanceAlong(Vector3 world)
    {
        int i = NearestIndex(world);
        return i < 0 ? 0f : cumulative[i];
    }

    /// <summary>
    /// Position and rotation at distance s along the road, `lateral` metres to the right of the centre line
    /// (negative = left), on the road surface. The rotation faces the +s direction (increasing distance from the start).
    /// </summary>
    public void PoseAt(float s, float lateral, out Vector3 pos, out Quaternion rot)
    {
        s = Mathf.Clamp(s, 0f, Length);
        int hi = Mathf.Clamp(IndexAt(s), 1, points.Length - 1);
        int lo = hi - 1;
        float span = Mathf.Max(0.0001f, cumulative[hi] - cumulative[lo]);
        float f = Mathf.Clamp01((s - cumulative[lo]) / span);
        var p = Vector3.Lerp(points[lo], points[hi], f);
        var t = points[hi] - points[lo];
        var flat = new Vector3(t.x, 0f, t.z).normalized;
        var right = new Vector3(flat.z, 0f, -flat.x);
        pos = p + right * lateral;
        if (HasArrays && bank != null && bank.Length == points.Length) pos.y += bank[hi] * Mathf.Clamp(lateral, -outer[hi], outer[hi]);
        rot = Quaternion.LookRotation(t.normalized, Vector3.up);
    }

    /// <summary>Where a world position sits relative to the road: distance along it and lateral offset (right is positive).</summary>
    /// <summary>Project only when the road is within maxDistance (false and nothing computed otherwise): the nearest-point
    /// search widens ring by ring, so a point kilometres off cost millions of cell visits (a city street builder sampling
    /// every 2 m of a large town's streets ran for half an hour).</summary>
    public bool ProjectNear(Vector3 world, float maxDistance, out float s, out float lateral)
    {
        s = 0f; lateral = 0f;
        int best = NearestIndex(world, maxDistance);
        if (best < 0) return false;
        int a = Mathf.Max(0, best - 1), b = Mathf.Min(points.Length - 1, best + 1);
        var t = points[b] - points[a]; t.y = 0f; t.Normalize();
        var right = new Vector3(t.z, 0f, -t.x);
        var off = world - points[best]; off.y = 0f;
        s = cumulative[best] + Vector3.Dot(off, t);
        lateral = Vector3.Dot(off, right);
        return true;
    }

    public void Project(Vector3 world, out float s, out float lateral)
    {
        int best = NearestIndex(world);
        if (best < 0) { s = 0f; lateral = 0f; return; }
        int a = Mathf.Max(0, best - 1), b = Mathf.Min(points.Length - 1, best + 1);
        var t = points[b] - points[a]; t.y = 0f; t.Normalize();
        var right = new Vector3(t.z, 0f, -t.x);
        var off = world - points[best]; off.y = 0f;
        s = cumulative[best] + Vector3.Dot(off, t);
        lateral = Vector3.Dot(off, right);
    }
}
