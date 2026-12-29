using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A city's drivable street network as CityBuilder built it (only the streets that are really there, joined up and
/// reachable from our road): nodes at junctions, dead ends and the mouths on our road; edges along the streets between
/// them, each a polyline at the street's surface height with its class, half width and name. Baked into the scene.
///
/// Read by the Navigator (a route from wherever the bus is, over the streets and our road, to the next stop), by
/// StreetTraffic (cars, autos and bikes on the city's streets) and by TowService (a bus on a street is on a road).
/// </summary>
public class StreetNet : MonoBehaviour
{
    public static readonly List<StreetNet> All = new List<StreetNet>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { All.Clear(); }

    public string cityId;
    public Vector3[] nodes = new Vector3[0];        // world position (on the street surface)
    public float[] nodeRoadS = new float[0];        // a mouth on our road: distance along it (-1 elsewhere)
    public int[] edgeA = new int[0], edgeB = new int[0];
    public int[] edgeStart = new int[0], edgeCount = new int[0];   // the edge's polyline in pts (both end nodes included)
    public Vector3[] pts = new Vector3[0];
    public byte[] edgeKind = new byte[0];           // 0 lane / service, 1 local, 2 main
    public float[] edgeHalf = new float[0];         // half the carriageway's width
    public float[] edgeLen = new float[0];
    public string[] edgeName = new string[0];

    // run time: segments in a coarse grid for "which street is this point on"
    const float Cell = 40f;
    Dictionary<long, List<int>> segIndex;           // segment = index into pts of its first point (edge's points only)
    int[] segEdge;                                  // edge of the segment starting at pts[i] (-1 = none)

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public int EdgeCount => edgeA.Length;

    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    void EnsureIndex()
    {
        if (segIndex != null) return;
        segIndex = new Dictionary<long, List<int>>();
        segEdge = new int[pts.Length];
        for (int i = 0; i < segEdge.Length; i++) segEdge[i] = -1;
        for (int e = 0; e < edgeA.Length; e++)
            for (int k = 0; k < edgeCount[e] - 1; k++)
            {
                int i = edgeStart[e] + k;
                segEdge[i] = e;
                var a = pts[i]; var b = pts[i + 1];
                float pad = edgeHalf[e] + 4f;
                int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - pad) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + pad) / Cell);
                int z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - pad) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + pad) / Cell);
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long kk = Key(x, z);
                        if (!segIndex.TryGetValue(kk, out var l)) segIndex[kk] = l = new List<int>();
                        l.Add(i);
                    }
            }
    }

    /// <summary>
    /// The street nearest to a point within maxDistance (across, from its centre line): the edge, how far along it (m from
    /// node A), the distance across, and the point on its centre line.
    /// </summary>
    public bool Nearest(Vector3 p, float maxDistance, out int edge, out float along, out float across, out Vector3 onLine)
    {
        EnsureIndex();
        int bestEdge = -1, bestSeg = -1; float bestT = 0f, best = maxDistance;
        int cx = Mathf.FloorToInt(p.x / Cell), cz = Mathf.FloorToInt(p.z / Cell);
        int rings = Mathf.Clamp(Mathf.CeilToInt(maxDistance / Cell), 0, 10);
        for (int ring = 0; ring <= rings; ring++)
        {
            if (bestEdge >= 0 && best < (ring - 1) * Cell) break;      // nothing in a further ring can be nearer
            for (int x = cx - ring; x <= cx + ring; x++)
                for (int z = cz - ring; z <= cz + ring; z++)
                {
                    if (Mathf.Abs(x - cx) != ring && Mathf.Abs(z - cz) != ring) continue;     // this ring's cells only
                    if (!segIndex.TryGetValue(Key(x, z), out var list)) continue;
                    foreach (int i in list)
                    {
                        var a = pts[i]; var b = pts[i + 1];
                        var ab = new Vector2(b.x - a.x, b.z - a.z); float len2 = ab.sqrMagnitude; if (len2 < 1e-4f) continue;
                        float t = Mathf.Clamp01(((p.x - a.x) * ab.x + (p.z - a.z) * ab.y) / len2);
                        float dx = p.x - (a.x + ab.x * t), dz = p.z - (a.z + ab.y * t);
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d >= best) continue;
                        best = d; bestEdge = segEdge[i]; bestSeg = i; bestT = t;
                    }
                }
        }
        edge = bestEdge; across = bestEdge >= 0 ? best : float.MaxValue; along = 0f; onLine = p;
        if (bestEdge < 0) return false;
        onLine = Vector3.Lerp(pts[bestSeg], pts[bestSeg + 1], bestT);
        for (int k = edgeStart[bestEdge]; k < bestSeg; k++) along += Flat(pts[k], pts[k + 1]);
        along += Flat(pts[bestSeg], pts[bestSeg + 1]) * bestT;
        return true;
    }

    /// <summary>True if the point is on a street's carriageway (plus a margin).</summary>
    public bool OnStreet(Vector3 p, float margin)
    {
        return Nearest(p, 30f, out int e, out _, out float across, out _) && across < edgeHalf[e] + margin;
    }

    /// <summary>The point and direction (from A towards B) at a distance along an edge.</summary>
    public void PoseOn(int e, float along, out Vector3 pos, out Vector3 dir)
    {
        int s = edgeStart[e], n = edgeCount[e];
        float run = 0f;
        for (int k = 0; k < n - 1; k++)
        {
            var a = pts[s + k]; var b = pts[s + k + 1];
            float seg = Flat(a, b);
            if (run + seg >= along || k == n - 2)
            {
                float t = seg > 1e-4f ? Mathf.Clamp01((along - run) / seg) : 0f;
                pos = Vector3.Lerp(a, b, t);
                dir = b - a; dir.y = 0f; dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
                return;
            }
            run += seg;
        }
        pos = pts[s]; dir = Vector3.forward;
    }

    public static float Flat(Vector3 a, Vector3 b) { float dx = b.x - a.x, dz = b.z - a.z; return Mathf.Sqrt(dx * dx + dz * dz); }

    /// <summary>Any city's street under this point (TowService, the navigator).</summary>
    public static bool OnAnyStreet(Vector3 p, float margin)
    {
        foreach (var n in All) if (n.OnStreet(p, margin)) return true;
        return false;
    }
}
