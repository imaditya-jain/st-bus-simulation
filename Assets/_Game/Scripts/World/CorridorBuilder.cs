using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds one chunk (about 200 m) of the road corridor at run time:
///   surface     carriageway(s) in asphalt or cement concrete, paved or gravel shoulders, the earth skirt into the terrain,
///               bus lay-bys at the stops (taper in, bay, taper out), U-turn widening at the median gaps, gravel road works
///   markings    edge lines, dashed centre line (double yellow on bridges and sharp curves), lane lines, median edge lines,
///               lay-by bay lines, zebra crossings at village stops
///   median      black-and-yellow kerbs with soil and shrubs (gaps for crossings and U-turns) or crash barriers
///   bridges     deck, parapets with railings, piers and abutments, the river below, or the railway / road under an over-bridge,
///               a level crossing, a railway bridge above the road; name boards in Marathi and English
///   roadside    electricity poles and wires, signs and milestones, dhabas, speed breakers or rumble strips, potholes and
///               patches, ghat parapets, cones and barricades with a road roller at road works, street lights at median gaps
/// Every collider the bus can hit is here too (road, kerbs, median wall, barriers, parapets).
/// </summary>
public static class CorridorBuilder
{
    public const int ChunkLength = 200;

    static Font font;

    /// <summary>One road chunk at once (the start area, the editor's preview and check pictures).</summary>
    public static GameObject Build(WorldStreamer ws, int chunk)
    {
        var res = new ChunkResult();
        var job = BuildSteps(ws, chunk, res);
        while (job.MoveNext()) { }
        return res.go;
    }

    public class ChunkResult { public GameObject go; public string step = ""; }

    /// <summary>
    /// A road chunk one part a step (surface, markings, median, barriers, bridges, flyovers, ... villages, farms), so the
    /// streamer spreads the 200 m over frames (StreamClock) instead of building it all in one frame while the bus drives.
    /// The parts are built in the same order with the same random numbers as before, so the chunk comes out the same.
    /// result.go is the chunk's root from the first step, so a chunk no longer wanted can be dropped half built.
    /// </summary>
    public static IEnumerator BuildSteps(WorldStreamer ws, int chunk, ChunkResult result)
    {
        var g = ws.Geo; var spec = ws.spec;
        int from = g.Index(chunk * ChunkLength), to = g.Index(Mathf.Min(g.Length, (chunk + 1) * ChunkLength));
        if (to <= from) yield break;
        var root = new GameObject("Chunk_" + chunk);
        root.transform.SetParent(ws.ChunkRoot, false);
        if (!Application.isPlaying) root.hideFlags = HideFlags.DontSave;
        result.go = root;
        var rnd = new System.Random(spec.seed * 31 + chunk * 977);
        var t = root.transform;

        Surface(ws, t, from, to); result.step = "Surface"; yield return null;
        Markings(ws, t, from, to); result.step = "Markings"; yield return null;
        if (HasMedian(ws, from, to)) { Median(ws, t, from, to); result.step = "Median"; yield return null; }
        Barriers(ws, t, from, to); result.step = "Barriers"; yield return null;
        Bridges(ws, t, from, to, chunk); result.step = "Bridges"; yield return null;
        FlyoverBuilder.Build(ws, t, from, to); result.step = "Flyovers"; yield return null;
        Tunnels(ws, t, from, to); result.step = "Tunnels"; yield return null;
        if (spec.poles) { Poles(ws, t, from, to); result.step = "Poles"; yield return null; }
        Signs(ws, t, from, to); result.step = "Signs"; yield return null;
        Dhabas(ws, t, from, to); result.step = "Dhabas"; yield return null;
        RoadsideBuilder.Build(ws, t, from, to); result.step = "Roadside"; yield return null;
        Breakers(ws, t, from, to); result.step = "Breakers"; yield return null;
        RoundaboutIslands(ws, t, from, to); result.step = "Roundabouts"; yield return null;
        if (spec.potholes) { Potholes(ws, t, from, to, rnd); result.step = "Potholes"; yield return null; }
        RoadWorks(ws, t, from, to, rnd); result.step = "RoadWorks"; yield return null;
        GapLights(ws, t, from, to); result.step = "GapLights"; yield return null;
        VillageBuilder.BuildIn(ws, t, g.cum[from], g.cum[to], rnd); result.step = "Village"; yield return null;
        FarmBuilder.Build(ws, t, from, to, rnd); result.step = "Farms";
    }

    // ------------------------------------------------------------------ cross-section helpers

    static bool Divided(WorldStreamer ws, int i) => ws.Geo.medianHalf[i] > 0.35f;
    /// <summary>The median has been widened for a town flyover rising out of it (FlyoverBuilder builds it there).</summary>
    static bool UnderTownFlyover(WorldStreamer ws, int i) => ws.Geo.medianHalf[i] > ws.spec.median * 0.5f + 0.4f && ws.spec.MidFlyoverAt(ws.Geo.cum[i], 200f) != null;
    static bool HasMedian(WorldStreamer ws, int from, int to) { for (int i = from; i <= to; i += 10) if (Divided(ws, i)) return true; return Divided(ws, to); }
    static bool Wide(WorldStreamer ws, int i) => ws.Geo.carriage[i] - ws.Geo.medianHalf[i] > 5.5f;
    static byte Surf(WorldStreamer ws, int i) => ws.spec.surface != null && ws.spec.surface.Length == ws.Geo.N ? ws.spec.surface[i] : (byte)0;

    /// <summary>Extra width of a lay-by beyond the left shoulder at point i (0 elsewhere).</summary>
    public static float LaybyWidth(WorldStreamer ws, int i, int side) => LaybyWidth(ws.Geo, ws.spec, i, side);

    public static float LaybyWidth(RoadGeo g, WorldSpec spec, int i, int side)
    {
        float s = g.cum[i], w = 0f;
        foreach (var l in spec.laybys)
        {
            if (l.side != side) continue;
            float d = s - l.s;
            float half = l.bay * 0.5f;
            if (d < -half - l.taperIn || d > half + l.taperOut) continue;
            float f = d < -half ? Mathf.SmoothStep(0f, 1f, (d + half + l.taperIn) / l.taperIn) : d > half ? Mathf.SmoothStep(0f, 1f, 1f - (d - half) / l.taperOut) : 1f;
            w = Mathf.Max(w, l.width * f);
        }
        return w;
    }

    /// <summary>Paved widening beside the median gaps of divided roads, so a bus can make a U-turn.</summary>
    public static float LoonWidth(WorldStreamer ws, int i) => LoonWidth(ws.Geo, ws.spec, i);

    public static float LoonWidth(RoadGeo g, WorldSpec spec, int i)
    {
        if (g.medianHalf[i] <= 0.35f || spec.InCity(g.cum[i])) return 0f;
        float s = g.cum[i], w = 0f;
        foreach (var gp in spec.gaps)
        {
            float d = Mathf.Abs(s - gp.s);
            if (d > gp.half + 45f) continue;
            w = Mathf.Max(w, 3.5f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(gp.half + 8f, gp.half + 45f, d))));
        }
        return w;
    }

    static float Edge(WorldStreamer ws, int i, int side) => ws.Geo.outer[i] + (side < 0 ? LaybyWidth(ws, i, -1) : LaybyWidth(ws, i, 1)) + LoonWidth(ws, i);

    // ------------------------------------------------------------------ surface

    static void Surface(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets; var spec = ws.spec;
        // 0 carriageway, 1 gravel shoulder and skirt, 2 unpaved road works, 3 bridge deck, 4 paved shoulder / lay-by
        var mk = new MeshKit(5);
        float uTile = spec.concrete ? spec.laneWidth : 7f, vTile = spec.concrete ? 4.5f : 7f;
        foreach (var (a0, b0) in RoadGeo.Ranges(from, to, i => true))
        {
            foreach (byte kind in new byte[] { 0, 1, 2, 3 })
                foreach (var (r0, r1) in RoadGeo.Spans(a0, b0, i => Surf(ws, i) == kind))
                {
                    // a bridge deck carries the road's own wearing course (the same asphalt or concrete lanes as the road on
                    // either side): drawn in the bridge concrete it had turned the carriageway sand-brown on every bridge
                    int sub = kind == 2 ? 2 : 0;
                    float ut = kind == 2 ? 6f : uTile, vt = kind == 2 ? 6f : vTile;
                    // carriageways, and the paved strip across a median gap
                    foreach (var (c0, c1) in RoadGeo.Spans(r0, r1, i => Divided(ws, i)))
                    {
                        // concrete slabs (Samruddhi): one slab per lane, the joints on the lane lines, so u starts at the median's edge
                        float slabOff = spec.concrete && sub == 0 ? spec.median * 0.5f : 0f;
                        g.Ribbon(mk, sub, c0, c1, i => -g.carriage[i], 0f, i => -g.medianHalf[i], 0f, ut, vt, 2, 0f, 1f, -slabOff);
                        g.Ribbon(mk, sub, c0, c1, i => g.medianHalf[i], 0f, i => g.carriage[i], 0f, ut, vt, 2, 0f, 1f, slabOff);
                        foreach (var (p0, p1) in RoadGeo.Spans(c0, c1, i => spec.InGap(g.cum[i])))
                            g.Ribbon(mk, sub, p0, p1, i => -g.medianHalf[i], 0f, i => g.medianHalf[i], 0f, ut, vt);
                    }
                    foreach (var (c0, c1) in RoadGeo.Spans(r0, r1, i => !Divided(ws, i)))
                        g.Ribbon(mk, sub, c0, c1, i => -g.carriage[i], 0f, i => g.carriage[i], 0f, ut, vt);

                    // shoulders: paved on wide roads and lay-bys, gravel on two-lane roads; deck shoulders on bridges
                    bool deck = kind == 3;
                    // (in a town the shoulder is paved up to the kerb: a murrum strip had run across every street's mouth)
                    bool paved = !deck && kind != 2 && (Wide(ws, r0) || spec.InCity(g.cum[r0]));
                    int ss = deck ? (Wide(ws, r0) ? 0 : 3) : kind == 2 ? 2 : paved ? 0 : 1;
                    g.Ribbon(mk, ss, r0, r1, i => -Edge(ws, i, -1), deck ? 0f : -0.02f, i => -g.carriage[i], 0f, deck ? ut : 4f, deck ? vt : 4f);
                    g.Ribbon(mk, ss, r0, r1, i => g.carriage[i], 0f, i => Edge(ws, i, 1), deck ? 0f : -0.02f, deck ? ut : 4f, deck ? vt : 4f);
                    if (!deck)
                        foreach (var (k0, k1) in RoadGeo.Spans(r0, r1, i => ws.Field.RampWall(g.cum[i], i) < 0.05f))
                        {
                            // earth skirt down into the terrain (hides the seam); ramps have retaining walls instead
                            g.Ribbon(mk, 1, k0, k1, i => -Edge(ws, i, -1) - 2.2f, -1.0f, i => -Edge(ws, i, -1), -0.02f, 4f, 4f);
                            g.Ribbon(mk, 1, k0, k1, i => Edge(ws, i, 1), -0.02f, i => Edge(ws, i, 1) + 2.2f, -1.0f, 4f, 4f);
                        }
                }
        }
        // lay-bys and loons are paved: overlay their area with asphalt slightly above the shoulder
        foreach (var (l0, l1) in RoadGeo.Ranges(from, to, i => LaybyWidth(ws, i, -1) > 0.05f && Surf(ws, i) != 3))
            g.Ribbon(mk, 4, l0, l1, i => -Edge(ws, i, -1), 0.005f, i => -g.outer[i] + 0.3f, 0.005f, 7f, 7f);
        foreach (var (l0, l1) in RoadGeo.Ranges(from, to, i => LoonWidth(ws, i) > 0.05f && Surf(ws, i) != 3))
        {
            g.Ribbon(mk, 4, l0, l1, i => -Edge(ws, i, -1), 0.005f, i => -g.carriage[i], 0.005f, 7f, 7f);
            g.Ribbon(mk, 4, l0, l1, i => g.carriage[i], 0.005f, i => Edge(ws, i, 1), 0.005f, 7f, 7f);
        }
        var go = mk.Emit(parent, "Road", new[] { spec.concrete ? a.concrete : a.asphalt, a.shoulder, a.gravel, a.bridgeConcrete, a.asphalt }, true, false);
        if (go != null) go.GetComponent<MeshRenderer>().receiveShadows = true;
    }

    // ------------------------------------------------------------------ markings

    static float Curvature(RoadGeo g, int i)
    {
        int a = Mathf.Max(0, i - 15), b = Mathf.Min(g.N - 1, i + 15);
        var t1 = g.Tangent(a); var t2 = g.Tangent(b);
        float ang = Vector3.Angle(t1, t2) * Mathf.Deg2Rad;
        return ang / Mathf.Max(1f, g.cum[b] - g.cum[a]);
    }

    static void Markings(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var spec = ws.spec;
        var mk = new MeshKit(2);
        const float y = 0.025f;
        bool Painted(int i) => Surf(ws, i) != 2;
        foreach (var (a0, b0) in RoadGeo.Ranges(from, to, Painted))
        {
            // edge lines (broken where a lay-by opens)
            foreach (var (e0, e1) in RoadGeo.Ranges(a0, b0, i => LaybyWidth(ws, i, -1) < 0.3f))
                g.Ribbon(mk, 0, e0, e1, i => -g.carriage[i] + 0.1f, y, i => -g.carriage[i] + 0.25f, y, 0f, 4f);
            foreach (var (e0, e1) in RoadGeo.Ranges(a0, b0, i => LaybyWidth(ws, i, -1) >= 0.3f))
                for (int i = e0; i < e1; i++) if ((i % 6) < 3) g.Ribbon(mk, 0, i, i + 1, -g.carriage[i] + 0.1f, y, -g.carriage[i] + 0.25f, y, 0f, 4f, 1);
            g.Ribbon(mk, 0, a0, b0, i => g.carriage[i] - 0.25f, y, i => g.carriage[i] - 0.1f, y, 0f, 4f);

            // divided: yellow median edge lines (none across the gaps)
            foreach (var (d0, d1) in RoadGeo.Ranges(a0, b0, i => Divided(ws, i) && !spec.InGap(g.cum[i])))
            {
                g.Ribbon(mk, 1, d0, d1, i => -g.medianHalf[i] - 0.3f, y, i => -g.medianHalf[i] - 0.15f, y, 0f, 4f);
                g.Ribbon(mk, 1, d0, d1, i => g.medianHalf[i] + 0.15f, y, i => g.medianHalf[i] + 0.3f, y, 0f, 4f);
            }
            // undivided: dashed white centre line; double yellow (no overtaking) on bridges, sharp curves and near stops
            foreach (var (u0, u1) in RoadGeo.Ranges(a0, b0, i => !Divided(ws, i)))
            {
                foreach (var (n0, n1) in RoadGeo.Ranges(u0, u1, i => NoOvertaking(ws, i)))
                {
                    g.Ribbon(mk, 1, n0, n1, -0.25f, y, -0.12f, y, 0f, 4f);
                    g.Ribbon(mk, 1, n0, n1, 0.12f, y, 0.25f, y, 0f, 4f);
                }
                for (int i = u0; i < u1; i++)
                    if (!NoOvertaking(ws, i) && (Mathf.FloorToInt(g.cum[i]) % 9) < 4) g.Ribbon(mk, 0, i, i + 1, -0.08f, y, 0.08f, y, 0f, 4f, 1);
                // lanes of a wide undivided street
                int lanes = ws.road.LanesAt(g.cum[u0]);
                for (int k = 1; k < lanes; k++)
                    for (int i = u0; i < u1; i++)
                    {
                        if ((Mathf.FloorToInt(g.cum[i]) % 8) >= 3) continue;
                        float off = g.carriage[i] * k / lanes;
                        g.Ribbon(mk, 0, i, i + 1, -off - 0.075f, y, -off + 0.075f, y, 0f, 4f, 1);
                        g.Ribbon(mk, 0, i, i + 1, off - 0.075f, y, off + 0.075f, y, 0f, 4f, 1);
                    }
            }
            // lane lines of divided roads (3 m dash, 5 m gap); none on a roundabout's ring
            foreach (var (d0, d1) in RoadGeo.Ranges(a0, b0, i => Divided(ws, i) && spec.RoundaboutAt(g.cum[i], -WorldSpec.RoundFlare * 0.5f) < 0))
            {
                int lanes = ws.road.LanesAt(g.cum[d0]);
                for (int k = 1; k < lanes; k++)
                    for (int i = d0; i < d1; i++)
                    {
                        if ((Mathf.FloorToInt(g.cum[i]) % 8) >= 3) continue;
                        float lane = (g.carriage[i] - g.medianHalf[i]) / lanes;
                        float off = g.medianHalf[i] + k * lane;
                        g.Ribbon(mk, 0, i, i + 1, -off - 0.075f, y, -off + 0.075f, y, 0f, 4f, 1);
                        g.Ribbon(mk, 0, i, i + 1, off - 0.075f, y, off + 0.075f, y, 0f, 4f, 1);
                    }
            }
        }
        // lay-by: bay outline and a yellow "keep clear" box
        foreach (var l in spec.laybys)
        {
            int i0 = g.Index(l.s - l.bay * 0.5f), i1 = g.Index(l.s + l.bay * 0.5f);
            if (i1 < from || i0 > to) continue;
            i0 = Mathf.Max(i0, from); i1 = Mathf.Min(i1, to);
            g.Ribbon(mk, 1, i0, i1, i => -Edge(ws, i, -1) + 0.3f, y, i => -Edge(ws, i, -1) + 0.45f, y, 0f, 4f);
            for (int i = i0; i < i1; i += 3)
                g.Ribbon(mk, 1, i, Mathf.Min(i1, i + 1), j => -Edge(ws, j, -1) + 0.5f, y, j => -g.outer[j] - 0.1f, y, 0f, 4f, 1);
        }
        // zebra crossings beside village stops
        foreach (var l in spec.laybys)
        {
            float zs = l.s + l.bay * 0.5f + l.taperOut + 12f;
            int zi = g.Index(zs);
            if (zi < from || zi + 4 > to) continue;
            for (float x = -g.carriage[zi] + 0.4f; x < g.carriage[zi] - 0.4f; x += 1.0f)
                g.Ribbon(mk, 0, zi, zi + 4, x, y, x + 0.5f, y, 0f, 4f, 1);
        }
        var go = mk.Emit(parent, "Markings", new[] { ws.assets.marking, ws.assets.markingYellow }, false, false);
        if (go != null) go.GetComponent<MeshRenderer>().receiveShadows = true;
    }

    static bool NoOvertaking(WorldStreamer ws, int i)
    {
        var g = ws.Geo; float s = g.cum[i];
        if (ws.spec.BridgeAt(s, 40f) != null) return true;
        if (Curvature(g, i) > 1f / 300f) return true;
        foreach (var l in ws.spec.laybys) if (Mathf.Abs(s - l.s) < 90f) return true;
        return false;
    }

    // ------------------------------------------------------------------ median

    static void Median(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets; var spec = ws.spec;
        var mk = new MeshKit(2);
        var wall = new MeshKit(1);
        bool hasShrubs = a.shrubs != null && a.shrubs.Length == 3 && a.shrubs[0] != null;
        var shrubs = new MeshKit(hasShrubs ? 3 : 1);
        bool city = spec.InCity(g.cum[(from + to) / 2]);
        foreach (var (m0, m1) in RoadGeo.Ranges(from, to, i => Divided(ws, i) && !spec.InGap(g.cum[i]) && Surf(ws, i) != 2 && !UnderTownFlyover(ws, i)))
        foreach (bool ring in new[] { false, true })
        foreach (var (a0, b0) in RoadGeo.Ranges(m0, m1, i => (spec.RoundaboutAt(g.cum[i]) >= 0) == ring))
        {
            // a roundabout's island and splitter islands: a raised kerb (black and yellow, as at every town circle) round
            // the soil, no crash barriers and no hedge (RoundaboutIsland plants and lights it)
            bool barrier = spec.medianType == 2 && !city && !ring;
            float kh = barrier ? 0f : city ? 0.3f : 0.25f;
            if (!barrier)
            {
                g.Ribbon(mk, 0, a0, b0, i => -g.medianHalf[i], 0f, i => -g.medianHalf[i] + 0.15f, kh, 0f, 1f);
                g.Ribbon(mk, 1, a0, b0, i => -g.medianHalf[i] + 0.15f, kh, i => g.medianHalf[i] - 0.15f, kh, 2f, 2f);
                g.Ribbon(mk, 0, a0, b0, i => g.medianHalf[i] - 0.15f, kh, i => g.medianHalf[i], 0f, 0f, 1f);
            }
            // the planting, as on Maharashtra's highway dividers: a continuous hedge of oleander (kaner, pink and white) and
            // bougainvillea, changing every few dozen metres; low and trimmed on town dividers; between the crash barriers on
            // the expressway; none on bridges
            float room = barrier ? g.medianHalf[(a0 + b0) / 2] - 0.9f : g.medianHalf[(a0 + b0) / 2] - 0.2f;
            if (room > 0.35f && !ring)
            {
                int step = 2;                                            // close planted: a continuous hedge
                for (int i = a0 + 2; i < b0 - 1; i += step)
                {
                    if (Surf(ws, i) == 3) continue;
                    float r = Mathf.Min(city ? 0.5f : 0.95f, (barrier ? g.medianHalf[i] - 0.9f : g.medianHalf[i] - 0.2f));
                    if (r < 0.35f) continue;
                    int band = Mathf.FloorToInt(g.cum[i] / 28f);
                    float pick = Mathf.Repeat(band * 0.618034f, 1f);
                    int kind = !hasShrubs ? 0 : pick < 0.45f ? 0 : pick < 0.7f ? 1 : 2;
                    float h = city ? 0.9f : 1.5f + 0.3f * Mathf.Repeat(i * 0.37f, 1f);
                    Shrub(shrubs, kind, g.Pt(i, 0f, kh), r, h, i);
                }
            }
            // trees on the wide medians: Ashoka columns on highways, palms in towns; clear of the gaps and of bridges
            var tree = city ? a.medianPalm : a.medianTree;
            if (tree != null && !ring && g.medianHalf[(a0 + b0) / 2] >= 1.1f)
                for (int i = a0 + 30; i < b0 - 30; i += city ? 26 : 38)
                {
                    if (Surf(ws, i) == 3 || g.medianHalf[i] < 1.1f) continue;
                    var t = UnityEngine.Object.Instantiate(tree, g.Pt(i, 0f, kh), Quaternion.Euler(0f, (i * 47) % 360, 0f), parent);
                    t.transform.localScale = Vector3.one * (0.85f + 0.3f * Mathf.Repeat(i * 0.29f, 1f));
                }
            // invisible wall: vehicles cannot cross the median except at the gaps
            g.Ribbon(wall, 0, a0, b0, 0f, 0f, 0f, 1.4f, 0f, 1f);
            g.Ribbon(wall, 0, a0, b0, 0f, 1.4f, 0f, 0f, 0f, 1f);
        }
        mk.Emit(parent, "Median", new[] { a.kerb, a.medianGround }, true, false);
        shrubs.Emit(parent, "MedianShrubs", hasShrubs ? a.shrubs : new[] { a.bush }, false, false);
        if (!wall.Empty)
        {
            var w = new GameObject("MedianWall");
            w.transform.SetParent(parent, false);
            ColliderBaker.Add(w, wall.ToMesh("MedianWall", true));
        }
    }

    /// <summary>A shrub: a mound of leaf-cluster cards (two crossed upright cards and a flat one at each spot) with normals
    /// pointing out of the middle, so the cards light like one rounded, leafy bush. Its foot sits on the median soil.</summary>
    static void Shrub(MeshKit mk, int sub, Vector3 foot, float radius, float height, int seed)
    {
        var rnd = new System.Random(seed * 7919 + 17);
        float R() => (float)rnd.NextDouble();
        var centre = foot + Vector3.up * height * 0.55f;
        int start = mk.Count;
        for (int k = 0; k < 18; k++)
        {
            var d = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f);
            if (d.sqrMagnitude > 1f) d.Normalize();
            var p = centre + new Vector3(d.x * radius * 0.75f, d.y * height * 0.36f, d.z * radius * 0.75f);
            float size = radius * (0.95f + 0.5f * R());
            float yaw = R() * 180f, tilt = (R() - 0.5f) * 30f;
            for (int q = 0; q < 2; q++)
            {
                var rot = Quaternion.Euler(tilt, yaw + q * 90f, 0f);
                var rx = rot * Vector3.right * size * 0.5f; var uy = rot * Vector3.up * size * 0.5f;
                mk.Quad(sub, p - rx - uy, p + rx - uy, p + rx + uy, p - rx + uy, Vector2.zero, Vector2.one);
            }
            var hr = Quaternion.Euler(0f, yaw, 0f);
            Vector3 ha = hr * new Vector3(-size * 0.45f, 0f, -size * 0.45f), hb = hr * new Vector3(size * 0.45f, 0f, -size * 0.45f);
            mk.Quad(sub, p + ha, p + hb, p - ha, p - hb, Vector2.zero, Vector2.one);
        }
        mk.NormalsAwayFrom(centre - Vector3.up * height * 0.3f, mk.Count - start);
    }

    // ------------------------------------------------------------------ roundabouts

    static Material islandLawn, islandStone, islandBand;

    /// <summary>
    /// A roundabout's central island (the median's kerbed circle, WorldSpec.Bulge): a lawn inside the kerb, a ring of
    /// oleander and bougainvillea, four palms, a fountain basin with a white obelisk banded in saffron at its middle, and a
    /// high-mast lamp (the eight-lamp masts that light every Indian town circle). Built by the chunk holding its centre.
    /// </summary>
    static void RoundaboutIslands(WorldStreamer ws, Transform parent, int from, int to)
    {
        var spec = ws.spec; var g = ws.Geo; var a = ws.assets;
        if (spec.roundabouts == null) return;
        foreach (var r in spec.roundabouts)
        {
            int ic = g.Index(r.x);
            if (ic < from || ic >= to) continue;
            if (islandLawn == null)
            {
                Texture grassTex = null;
                if (a.layers != null) foreach (var l in a.layers) if (l != null && l.diffuseTexture != null && l.diffuseTexture.name.Contains("grass")) { grassTex = l.diffuseTexture; break; }
                islandLawn = new Material(a.medianGround) { name = "Island_Lawn" };
                if (grassTex != null) { islandLawn.SetTexture("_BaseMap", grassTex); islandLawn.SetTextureScale("_BaseMap", Vector2.one * 0.25f); }
                islandLawn.SetColor("_BaseColor", new Color(0.55f, 0.78f, 0.42f));
                islandStone = new Material(a.bridgeConcrete) { name = "Island_Stone" }; islandStone.SetColor("_BaseColor", new Color(0.95f, 0.94f, 0.91f));
                islandBand = new Material(a.bridgeConcrete) { name = "Island_Band" }; islandBand.SetColor("_BaseColor", new Color(0.95f, 0.5f, 0.12f));
            }
            const float kh = 0.25f;                                   // the median soil's height (kerbed median)
            var c = g.Pt(ic, 0f, kh);
            var fwd = g.Tangent(ic); var right = g.right[ic];
            float R = r.y;
            var root = new GameObject("RoundaboutIsland").transform;
            root.SetParent(parent, false);
            var lawn = new MeshKit(1); var stone = new MeshKit(3);  // 0 white stone, 1 saffron band, 2 water
            var steel = new MeshKit(2);                                // 0 mast, 1 lamps
            Vector3 P(float x, float z, float y) => c + right * x + fwd * z + Vector3.up * y;
            const int N = 48;
            // the lawn, a hand's breadth above the soil, inside the kerb
            for (int k = 0; k < N; k++)
            {
                float a0 = k * Mathf.PI * 2f / N, a1 = (k + 1) * Mathf.PI * 2f / N;
                float rr = R - 0.9f;
                Vector3 p0 = P(Mathf.Cos(a0) * rr, Mathf.Sin(a0) * rr, 0.04f), p1 = P(Mathf.Cos(a1) * rr, Mathf.Sin(a1) * rr, 0.04f), cc = P(0f, 0f, 0.04f);
                lawn.Tri(0, cc, p0, p1);
            }
            // the fountain: a basin ring 6 m across with water, the obelisk on a stepped plinth in it
            for (int k = 0; k < N; k++)
            {
                float a0 = k * Mathf.PI * 2f / N, a1 = (k + 1) * Mathf.PI * 2f / N;
                Vector3 O(float rad, float ang, float y) => P(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, y);
                stone.Quad(0, O(6f, a0, 0f), O(6f, a1, 0f), O(6f, a1, 0.65f), O(6f, a0, 0.65f), Vector2.zero, Vector2.one);          // outer wall
                stone.Quad(0, O(5.6f, a0, 0.65f), O(6f, a0, 0.65f), O(6f, a1, 0.65f), O(5.6f, a1, 0.65f), Vector2.zero, Vector2.one);   // coping
                stone.Quad(0, O(5.6f, a0, 0.65f), O(5.6f, a1, 0.65f), O(5.6f, a1, 0.2f), O(5.6f, a0, 0.2f), Vector2.zero, Vector2.one); // inner wall
                stone.Tri(2, P(0f, 0f, 0.5f), O(5.6f, a0, 0.5f), O(5.6f, a1, 0.5f));                                                    // water
            }
            stone.Box(0, P(0f, 0f, 0.9f), Quaternion.LookRotation(fwd), new Vector3(3.2f, 1.0f, 3.2f));
            stone.Box(0, P(0f, 0f, 1.7f), Quaternion.LookRotation(fwd), new Vector3(2.2f, 0.6f, 2.2f));
            stone.Tube(0, P(0f, 0f, 2f), P(0f, 0f, 9.5f), 0.85f, 0.55f, 4);
            stone.Tube(1, P(0f, 0f, 9.5f), P(0f, 0f, 10.4f), 0.6f, 0.6f, 4);
            stone.Tube(0, P(0f, 0f, 10.4f), P(0f, 0f, 13.2f), 0.55f, 0.02f, 4);
            // the high mast on the island's far side: a 20 m tapered pole and a ring of eight lamps
            var mast = P(-R * 0.55f, 0f, 0f);
            steel.Tube(0, mast, mast + Vector3.up * 20f, 0.28f, 0.12f, 10);
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.PI / 4f;
                var d = right * Mathf.Cos(ang) + fwd * Mathf.Sin(ang);
                steel.Box(1, mast + Vector3.up * 19.6f + d * 0.75f, Quaternion.LookRotation(d), new Vector3(0.45f, 0.18f, 0.6f));
            }
            steel.Box(0, mast + Vector3.up * 19.75f, Quaternion.LookRotation(fwd), new Vector3(1.7f, 0.12f, 1.7f));
            lawn.Emit(root, "IslandLawn", new[] { islandLawn }, false, false);
            stone.Emit(root, "IslandFountain", new[] { islandStone, islandBand, a.water }, true, true);
            steel.Emit(root, "IslandMast", new[] { a.steel, a.lamp }, true, true);
            // a ring of oleander and bougainvillea just inside the kerb, and four palms round the fountain
            bool hasShrubs = a.shrubs != null && a.shrubs.Length == 3 && a.shrubs[0] != null;
            var hedge = new MeshKit(hasShrubs ? 3 : 1);
            int n = Mathf.RoundToInt(2f * Mathf.PI * (R - 2.2f) / 3.2f);
            for (int k = 0; k < n; k++)
            {
                float ang = k * Mathf.PI * 2f / n;
                Shrub(hedge, hasShrubs ? (k / 3) % 3 : 0, P(Mathf.Cos(ang) * (R - 2.2f), Mathf.Sin(ang) * (R - 2.2f), 0.04f), 1.0f, 1.3f, ic * 31 + k);
            }
            hedge.Emit(root, "IslandHedge", hasShrubs ? a.shrubs : new[] { a.bush }, false, false);
            if (a.medianPalm != null)
                for (int k = 0; k < 4; k++)
                {
                    float ang = Mathf.PI * 0.25f + k * Mathf.PI * 0.5f;
                    var t = UnityEngine.Object.Instantiate(a.medianPalm, P(Mathf.Cos(ang) * 9.5f, Mathf.Sin(ang) * 9.5f, 0.04f), Quaternion.Euler(0f, k * 83f, 0f), root);
                    t.transform.localScale = Vector3.one * (1.05f + 0.1f * k);
                }
        }
    }

    // ------------------------------------------------------------------ barriers and parapets

    static void Barriers(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets; var spec = ws.spec;
        var mk = new MeshKit(1);
        var par = new MeshKit(1);
        void Rail(int a0, int b0, Func<int, float> off, float face)
        {
            Func<int, float> o2 = i => off(i) + 0.06f * face;
            g.Ribbon(mk, 0, a0, b0, face > 0 ? off : o2, 0.85f, face > 0 ? o2 : off, 0.85f, 0f, 2f);
            if (face > 0) g.Ribbon(mk, 0, a0, b0, off, 0.45f, off, 0.85f, 0f, 2f); else g.Ribbon(mk, 0, a0, b0, off, 0.85f, off, 0.45f, 0f, 2f);
            if (face > 0) g.Ribbon(mk, 0, a0, b0, o2, 0.85f, o2, 0.45f, 0f, 2f); else g.Ribbon(mk, 0, a0, b0, o2, 0.45f, o2, 0.85f, 0f, 2f);
            for (int i = a0 - a0 % 4 + 4; i <= b0; i += 4)
                mk.Box(0, g.Pt(i, off(i) + 0.12f * face, 0.38f), g.Rot(i), new Vector3(0.12f, 0.8f, 0.12f));
        }
        bool city(int i) => spec.InCity(g.cum[i]);
        if (spec.medianType == 2)
            foreach (var (a0, b0) in RoadGeo.Ranges(from, to, i => Divided(ws, i) && !city(i) && !spec.InGap(g.cum[i]) && !UnderTownFlyover(ws, i) && spec.RoundaboutAt(g.cum[i], 4f) < 0))
            {
                Rail(a0, b0, i => -g.medianHalf[i] + 0.5f, 1f);
                Rail(a0, b0, i => g.medianHalf[i] - 0.5f, -1f);
            }
        // edge barriers, open at the pumps' and hotels' entrances on their side (the forecourt can be driven into)
        if (spec.edgeBarriers)
            foreach (int sd in new[] { -1, 1 })
                foreach (var (a0, b0) in RoadGeo.Ranges(from, to, i => !city(i) && Surf(ws, i) != 3 && LaybyWidth(ws, i, -1) < 0.05f && LoonWidth(ws, i) < 0.05f && ws.Field.RampWall(g.cum[i], i) < 0.05f && !SiteEntrance(ws, g.cum[i], sd) && !spec.InTunnel(g.cum[i], 1f) && spec.RoundaboutAt(g.cum[i], 30f) < 0))
                {
                    if (sd < 0) Rail(a0, b0, i => -g.outer[i] + 0.35f, -1f);
                    else Rail(a0, b0, i => g.outer[i] - 0.35f, 1f);
                }
        // high embankments and curves on two-lane roads get guard rails on the outside of the bend
        if (!spec.edgeBarriers)
            foreach (var (a0, b0) in RoadGeo.Ranges(from, to, i => !city(i) && Surf(ws, i) != 3 && ws.Field.RampWall(g.cum[i], i) < 0.05f && LaybyWidth(ws, i, -1) < 0.05f && g.pts[i].y - ws.Field.Height(g.Pt(i, g.outer[i] + 4f, 0f).x, g.Pt(i, g.outer[i] + 4f, 0f).z, i, g.outer[i] + 4f, g.outer[i] + 4f) > 2.5f))
                if (b0 - a0 > 10) Rail(a0, b0, i => g.outer[i] - 0.3f, 1f);
        // ghat: white and red stone parapets on both edges
        if (spec.ghatFrom >= 0f)
        {
            float end = spec.cityEnd > 0f ? spec.cityEnd - 40f : g.Length - 60f;
            foreach (var (a0, b0) in RoadGeo.Ranges(from, to, i => g.cum[i] > spec.ghatFrom - 20f && g.cum[i] < end && Surf(ws, i) != 3 && LaybyWidth(ws, i, -1) < 0.05f))
            {
                g.Beam(par, 0, a0, b0, i => -g.outer[i] - 0.45f, i => -g.outer[i] + 0.05f, -0.3f, 0.75f, false);
                g.Beam(par, 0, a0, b0, i => g.outer[i] - 0.05f, i => g.outer[i] + 0.45f, -0.3f, 0.75f, false);
            }
        }
        mk.Emit(parent, "Barriers", new[] { a.steel }, true, false);
        par.Emit(parent, "Parapets", new[] { a.parapet }, true, false);
    }

    // ------------------------------------------------------------------ tunnels

    static Material tunWall, tunArch, tunLamp, tunSos;

    /// <summary>
    /// The tunnel bores (TunnelSpec): one bore over each carriageway of a divided road (the rock between them over the
    /// median), lined with light wall panels to 4 m and a grey shotcrete arch to the crown, a raised walkway along each
    /// wall, two continuous lamp lines along the arch, jet fans hung under the crown every 120 m and green SOS cabinets
    /// every 150 m; at each end a concrete portal headwall with the bores' arches cut through it, the tunnel's name board
    /// over the opening and a concrete apron in front. The hill above is the terrain (TerrainField.TunnelGround).
    /// </summary>
    static void Tunnels(WorldStreamer ws, Transform parent, int from, int to)
    {
        var spec = ws.spec; var g = ws.Geo; var a = ws.assets;
        if (spec.tunnels == null || spec.tunnels.Length == 0) return;
        float c0 = g.cum[from], c1 = g.cum[to];
        if (tunWall == null)
        {
            tunWall = new Material(a.bridgeConcrete) { name = "Tunnel_Wall" }; tunWall.color = new Color(0.93f, 0.93f, 0.9f);
            tunArch = new Material(a.bridgeConcrete) { name = "Tunnel_Arch" }; tunArch.color = new Color(0.42f, 0.42f, 0.42f);
            tunLamp = new Material(a.lamp) { name = "Tunnel_Lamp" }; tunLamp.EnableKeyword("_EMISSION"); tunLamp.SetColor("_EmissionColor", new Color(1f, 0.93f, 0.78f) * 2.2f);
            tunSos = new Material(a.signGreen) { name = "Tunnel_SOS" };
        }
        var mk = new MeshKit(5);         // 0 wall panels, 1 arch, 2 lamps, 3 steel (fans), 4 SOS green
        var portal = new MeshKit(1);
        foreach (var t in spec.tunnels)
        {
            if (t.s1 + 2f < c0 || t.s0 - 2f > c1) continue;
            int i0 = Mathf.Max(from, g.Index(t.s0 - 1f)), i1 = Mathf.Min(to, g.Index(t.s1 + 1f));
            if (i1 <= i0) continue;
            int im = g.Index((t.s0 + t.s1) * 0.5f);
            bool divided = g.medianHalf[im] > 0.35f;
            // the bores: (centre, half width of the road in it) across the road
            var bores = new List<(float c, float half)>();
            if (divided)
            {
                float mh = g.medianHalf[im], o = g.outer[im];
                bores.Add((-(mh + o) * 0.5f, (o - mh) * 0.5f));
                bores.Add(((mh + o) * 0.5f, (o - mh) * 0.5f));
            }
            else bores.Add((0f, g.outer[im]));
            foreach (var (bc, bh) in bores)
            {
                float hw = bh + 1.2f;                                   // the lining stands beyond a 1.2 m walkway
                float crown = TerrainField.TunnelCrown, spring = 4.0f;
                // walkways and walls (inside faces): right side up, then the arch over to the left, then down the left wall
                var wallR = new[] { new Vector2(bh, -0.02f), new Vector2(bh, 0.3f), new Vector2(hw, 0.3f), new Vector2(hw, spring) };
                var wallL = new[] { new Vector2(-hw, spring), new Vector2(-hw, 0.3f), new Vector2(-bh, 0.3f), new Vector2(-bh, -0.02f) };
                var arch = new Vector2[13];
                for (int k = 0; k <= 12; k++)
                {
                    float th = Mathf.PI * k / 12f;
                    arch[k] = new Vector2(hw * Mathf.Cos(th), spring + (crown - spring) * Mathf.Sin(th));
                }
                g.Extrude(mk, 0, i0, i1, wallR, i => bc, i => 0f, 3f);
                g.Extrude(mk, 0, i0, i1, wallL, i => bc, i => 0f, 3f);
                g.Extrude(mk, 1, i0, i1, arch, i => bc, i => 0f, 4f);
                // two lamp lines high on the arch, facing down into the bore
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * hw * 0.62f, y = spring + (crown - spring) * Mathf.Sin(Mathf.Acos(0.62f)) - 0.12f;
                    g.Ribbon(mk, 2, i0, i1, i => bc + x + 0.18f, y, i => bc + x - 0.18f, y, 0f, 6f);
                }
                // jet fans (pairs under the crown) and SOS cabinets on the left wall
                for (float sf = Mathf.Ceil((t.s0 + 60f) / 120f) * 120f; sf < t.s1 - 40f; sf += 120f)
                {
                    if (sf < c0 || sf >= c1) continue;
                    int fi = g.Index(sf);
                    var rot = g.Rot(fi); var fwd = g.Tangent(fi);
                    foreach (float fx in new[] { -1.4f, 1.4f })
                    {
                        var cpos = g.Pt(fi, bc + fx, crown - 1.05f);
                        mk.Tube(3, cpos - fwd * 1.6f, cpos + fwd * 1.6f, 0.55f, 0.55f, 10);
                        mk.Box(3, cpos + Vector3.up * 0.7f, rot, new Vector3(0.12f, 0.6f, 0.12f));
                    }
                }
                for (float sf = Mathf.Ceil((t.s0 + 75f) / 150f) * 150f; sf < t.s1 - 40f; sf += 150f)
                {
                    if (sf < c0 || sf >= c1) continue;
                    int fi = g.Index(sf);
                    mk.Box(4, g.Pt(fi, bc - hw + 0.12f, 1.6f), g.Rot(fi), new Vector3(0.25f, 1.6f, 0.9f));
                    mk.Box(2, g.Pt(fi, bc - hw + 0.12f, 2.6f), g.Rot(fi), new Vector3(0.28f, 0.3f, 0.6f));      // its lit "SOS" lamp
                }
            }
            // portals: a headwall with the bores' arches through it, a cap back into the hill, the apron in front
            foreach (var (ps, dir) in new[] { (t.s0 - 1f, 1f), (t.s1 + 1f, -1f) })
            {
                if (ps < c0 || ps >= c1) continue;
                int pi = g.Index(ps);
                var basePt = g.pts[pi]; var r = g.right[pi]; var fwd = g.Tangent(pi) * dir;
                float half = ws.Field.TunnelHalf(pi), wallHalf = half + 6f, top = TerrainField.TunnelCrown + 7.5f;
                // edges of openings across the wall (lateral, from right to left in the wall's own frame)
                var cuts = new List<(float l, float rr)>();
                foreach (var (bc, bh) in bores) cuts.Add((bc - bh - 1.2f, bc + bh + 1.2f));
                cuts.Sort((x, y) => x.l.CompareTo(y.l));
                Vector3 W(float lat, float h) => basePt + r * lat + Vector3.up * (h - 0.6f);
                // piers between and beside the openings (full height), facing out of the tunnel
                float prev = -wallHalf;
                foreach (var (l, rr) in cuts) { if (l > prev) FaceQuad(portal, W(prev, 0f), W(l, 0f), W(l, top), W(prev, top), fwd); prev = rr; }
                if (wallHalf > prev) FaceQuad(portal, W(prev, 0f), W(wallHalf, 0f), W(wallHalf, top), W(prev, top), fwd);
                // the spandrel over each arch
                foreach (var (bc, bh) in bores)
                {
                    float hw = bh + 1.2f, spring = 4.0f, crown = TerrainField.TunnelCrown;
                    FaceQuad(portal, W(bc - hw, 0f), W(bc - hw, 0f), W(bc - hw, top), W(bc - hw, spring), fwd);
                    for (int k = 0; k < 12; k++)
                    {
                        float t0 = Mathf.PI * (12 - k) / 12f, t1 = Mathf.PI * (11 - k) / 12f;
                        float x0 = bc + hw * Mathf.Cos(t0), x1 = bc + hw * Mathf.Cos(t1);
                        float y0 = spring + (crown - spring) * Mathf.Sin(t0), y1 = spring + (crown - spring) * Mathf.Sin(t1);
                        FaceQuad(portal, W(x0, y0), W(x1, y1), W(x1, top), W(x0, top), fwd);
                    }
                }
                // the cap back over the hole in the land, the wall's top and ends
                var back = fwd * 9f; var front = -fwd * 0.6f;
                UpQuad(portal, W(-wallHalf, top) + front, W(-wallHalf, top) + back, W(wallHalf, top) + back, W(wallHalf, top) + front);
                // concrete apron in front of the portal over the land's hole beside the road
                foreach (float sd in new[] { -1f, 1f })
                {
                    float x0 = sd * g.outer[pi], x1 = sd * (half + 5.5f);
                    var p0 = W(Mathf.Min(x0, x1), 0.62f) - fwd * 9f; var p1 = W(Mathf.Max(x0, x1), 0.62f) - fwd * 9f;
                    var p2 = W(Mathf.Max(x0, x1), 0.62f) + fwd * 1f; var p3 = W(Mathf.Min(x0, x1), 0.62f) + fwd * 1f;
                    UpQuad(portal, p0, p1, p2, p3);
                }
                // the name board over the first opening
                if (t.board >= 0 && a.boards != null)
                {
                    // over the bore the traffic enters at this end (keeping left: the left bore at the start portal)
                    var (bc, _) = bores[dir > 0f ? 0 : bores.Count - 1];
                    var bp = W(bc, TerrainField.TunnelCrown + 2.6f) - fwd * 0.08f;
                    BoardQuad(parent, ws, t.board, bp, Quaternion.LookRotation(fwd, Vector3.up), 6.4f, 2.8f);
                }
            }
        }
        if (mk.v.Count > 0) mk.Emit(parent, "Tunnel", new[] { tunWall, tunArch, tunLamp, a.steel, tunSos }, true, false);
        if (portal.v.Count > 0) portal.Emit(parent, "TunnelPortals", new[] { a.bridgeConcrete }, true, true);
    }

    /// <summary>A name board from the route's atlas on a wall: the picture on a green backing, facing -z of rot.</summary>
    static void BoardQuad(Transform parent, WorldStreamer ws, int cell, Vector3 centre, Quaternion rot, float w, float h)
    {
        var a = ws.assets;
        if (a.boards == null || a.boardCells == null || cell < 0 || cell >= a.boardCells.Length) return;
        var t = new GameObject("TunnelBoard").transform;
        t.SetParent(parent, false); t.SetPositionAndRotation(centre, rot);
        Part(t, new Vector3(0f, 0f, 0.04f), new Vector3(w + 0.2f, h + 0.2f, 0.06f), a.signGreen);
        var c = a.boardCells[cell];
        var mk = new MeshKit(1);
        mk.Quad(0, new Vector3(w * 0.5f, -h * 0.5f, -0.01f), new Vector3(-w * 0.5f, -h * 0.5f, -0.01f), new Vector3(-w * 0.5f, h * 0.5f, -0.01f), new Vector3(w * 0.5f, h * 0.5f, -0.01f),
                new Vector2(c.x, c.y), new Vector2(c.z, c.w));
        mk.Emit(t, "Face", new[] { a.boards }, false, false);
    }

    /// <summary>A level quad wound to face up, whichever way round its corners come.</summary>
    static void UpQuad(MeshKit mk, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        // (MeshKit.Quad shows the side from which a-b-c-d run counter-clockwise: its normal is -cross(b - a, c - a))
        if (Vector3.Cross(b - a, c - a).y <= 0f) mk.Quad(0, a, b, c, d); else mk.Quad(0, b, a, d, c);
    }

    /// <summary>A quad in a portal's face (corners in order bottom-left, bottom-right, top-right, top-left seen from outside),
    /// wound so it shows towards -fwd (out of the tunnel).</summary>
    static void FaceQuad(MeshKit mk, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 fwd)
    {
        var n = -Vector3.Cross(b - a, d - a);                // the side MeshKit.Quad shows
        if (Vector3.Dot(n, -fwd) >= 0f) mk.Quad(0, a, b, c, d); else mk.Quad(0, b, a, d, c);
    }

    // ------------------------------------------------------------------ bridges

    /// <summary>Within a pump's or a hotel's entrance on that side (its forecourt runs 26 m either side of its centre).</summary>
    static bool SiteEntrance(WorldStreamer ws, float s, int side)
    {
        if (ws.spec.roadside == null) return false;
        foreach (var site in ws.spec.roadside)
            if (site.kind != 2 && site.side == side && Mathf.Abs(site.s - s) < (site.kind == 3 ? RoadsideBuilder.HaltHalf + 4f : 30f)) return true;
        return false;
    }

    static void Bridges(WorldStreamer ws, Transform parent, int from, int to, int chunk)
    {
        var g = ws.Geo; var a = ws.assets; var spec = ws.spec;
        float s0c = g.cum[from], s1c = g.cum[to];
        var deck = new MeshKit(3);       // 0 concrete, 1 railing steel, 2 expansion joints (dark steel)
        var under = new MeshKit(4);      // 0 concrete piers, 1 rails, 2 sleepers / ballast, 3 asphalt
        var water = new MeshKit(1);
        var nums = new MeshKit(1);       // the piers' numbers (PierNumbers)
        PierNumbers.QuadFn numQ = (qa, qb, qc, qd, u0, u1) => nums.Quad(0, qa, qb, qc, qd, u0, u1);
        foreach (var b in spec.bridges)
        {
            if (b.s1 < s0c - 1f || b.s0 > s1c + 1f) continue;
            int bi = System.Array.IndexOf(spec.bridges, b);
            int i0 = Mathf.Max(from, g.Index(b.s0)), i1 = Mathf.Min(to, g.Index(b.s1));
            bool roadBridge = b.Water || b.Over;
            if (roadBridge && i1 > i0)
            {
                // deck slab underside and edge beams
                g.Beam(deck, 0, i0, i1, i => -g.outer[i] - 0.45f, i => g.outer[i] + 0.45f, -1.5f, -0.05f, true);
                // crash-barrier parapets (concrete) with a steel railing on top, one road point past each end of the deck so they
                // overlap the approach barriers (meeting at a point left the last segment with no barrier at all)
                int p0 = Mathf.Max(from, i0 - 1), p1 = Mathf.Min(to, i1 + 1);
                g.Beam(deck, 0, p0, p1, i => -g.outer[i] - 0.45f, i => -g.outer[i], -0.05f, 0.85f, false);
                g.Beam(deck, 0, p0, p1, i => g.outer[i], i => g.outer[i] + 0.45f, -0.05f, 0.85f, false);
                g.Beam(deck, 1, p0, p1, i => -g.outer[i] - 0.3f, i => -g.outer[i] - 0.18f, 1.05f, 1.13f, true);
                g.Beam(deck, 1, p0, p1, i => g.outer[i] + 0.18f, i => g.outer[i] + 0.3f, 1.05f, 1.13f, true);
                for (int i = i0 - i0 % 2 + 2; i <= i1; i += 2)
                {
                    deck.Box(1, g.Pt(i, -g.outer[i] - 0.24f, 0.97f), g.Rot(i), new Vector3(0.06f, 0.25f, 0.06f));
                    deck.Box(1, g.Pt(i, g.outer[i] + 0.24f, 0.97f), g.Rot(i), new Vector3(0.06f, 0.25f, 0.06f));
                }
                // the median across a divided bridge: on the expressway the full median width is a raised concrete deck (kerb
                // height) between the crash barriers, so the median runs on unbroken from the land onto the bridge and there is
                // no open strip between the two carriageways; elsewhere a concrete parapet down the middle
                foreach (var (m0, m1) in RoadGeo.Ranges(i0, i1, i => Divided(ws, i)))
                {
                    if (spec.medianType == 2)
                    {
                        g.Beam(deck, 0, m0, m1, i => -g.medianHalf[i], i => g.medianHalf[i], -0.05f, 0.18f, false);
                        g.Beam(deck, 0, m0, m1, i => -0.3f, i => 0.3f, 0.18f, 0.95f, false);           // New Jersey barrier down the middle
                    }
                    else g.Beam(deck, 0, m0, m1, i => -Mathf.Min(0.3f, g.medianHalf[i]), i => Mathf.Min(0.3f, g.medianHalf[i]), 0f, 0.8f, false);
                }
                // piers every ~24 m (and abutment walls at the ends)
                int spans = PierNumbers.Spans(b);
                for (int k = 0; k <= spans; k++)
                {
                    float ps = Mathf.Lerp(b.s0, b.s1, k / (float)spans);
                    if (ps < s0c || ps >= s1c) continue;
                    int pi = g.Index(ps);
                    float top = g.pts[pi].y - 1.5f;
                    float ground = ws.Field.Height(g.pts[pi].x, g.pts[pi].z, pi, 0f, 0f) - 1.5f;
                    bool end = k == 0 || k == spans;
                    var rot = g.Rot(pi);
                    float wid = g.outer[pi] * 2f + 0.9f;
                    if (end) under.Box(0, (g.Pt(pi, 0f, 0f) + Vector3.up * ((top + ground) * 0.5f - g.pts[pi].y)), rot, new Vector3(wid, Mathf.Max(0.5f, top - ground), 1.6f));
                    else
                    {
                        under.Box(0, g.Pt(pi, 0f, -1.85f), rot, new Vector3(wid - 0.6f, 0.7f, 1.4f));                      // pier cap
                        int cols = Divided(ws, pi) ? 4 : 2;
                        for (int c = 0; c < cols; c++)
                        {
                            float x = Mathf.Lerp(-g.outer[pi] + 1.2f, g.outer[pi] - 1.2f, cols == 1 ? 0.5f : c / (float)(cols - 1));
                            var foot = g.Pt(pi, x, 0f); foot.y = ground;
                            under.Post(0, foot, Mathf.Max(0.5f, top - 0.35f - ground), 0.55f, 10);
                            // its number on both sides (seen from the banks, from the road or railway under it): over water
                            // just under the cap, clear of the river; on land at a driver's eye
                            float colH = Mathf.Max(0.5f, top - 0.35f - ground);
                            float plateY = b.Water ? foot.y + Mathf.Max(colH * 0.5f, colH - 1.3f) : foot.y + Mathf.Min(PierNumbers.Height, colH * 0.5f);
                            foreach (float sd in new[] { -1f, 1f }) PierNumbers.OnRound(numQ, $"B{bi}-{k}", foot, 0.55f, g.right[pi] * sd, plateY);
                        }
                    }
                }
                // expansion joints: a narrow dark steel strip across the carriageways at each end of the deck (a wide shiny
                // band there read as a gap in the road)
                foreach (float js in new[] { b.s0, b.s1 })
                    if (js >= s0c && js < s1c)
                    {
                        int ji = g.Index(js);
                        var fwd = g.Tangent(ji) * 0.125f;
                        Vector3 l = g.Pt(ji, -g.carriage[ji], 0.012f), r = g.Pt(ji, g.carriage[ji], 0.012f);
                        deck.Quad(2, l - fwd, r - fwd, r + fwd, l + fwd, Vector2.zero, Vector2.one);
                    }
            }
            // name boards at both ends (built with the chunk holding that end)
            if (b.board >= 0 && (b.kind == "river" || b.kind == "canal"))
            {
                foreach (var (bs, side) in new[] { (b.s0 - 18f, -1), (b.s1 + 18f, 1) })
                    if (bs >= s0c && bs < s1c) AtlasBoard(ws, parent, bs, side < 0 ? -1 : 1, b.board, side > 0);
            }
            // the river (only from the chunk holding the bridge's centre)
            if (b.Water && b.Centre >= s0c && b.Centre < s1c) RiverWater(ws, water, b);
            if (b.Centre >= s0c && b.Centre < s1c)
            {
                if (b.kind == "rail") Railway(ws, under, b, false);
                else if (b.kind == "road") CrossRoad(ws, under, b);
                else if (b.kind == "flyover") CrossRoad(ws, under, b, g.outer[g.Index(b.Centre)] + 0.3f);
                else if (b.kind == "level_crossing") { Railway(ws, under, b, true); LevelCrossingGates(ws, parent, b); }
                else if (b.kind == "rail_over") RailOverBridge(ws, under, b, numQ, bi);
            }
        }
        deck.Emit(parent, "BridgeDeck", new[] { a.bridgeConcrete, a.railing, a.wire }, true, true);
        under.Emit(parent, "BridgeUnder", new[] { a.bridgeConcrete, a.rail, a.sleeper, a.asphalt }, true, true);
        water.Emit(parent, "River", new[] { a.water }, false, false);
        if (a.pierNumbers != null) nums.Emit(parent, "PierNumbers", new[] { a.pierNumbers }, false, false);
    }

    static void RiverWater(WorldStreamer ws, MeshKit mk, BridgeSpec b)
    {
        var g = ws.Geo;
        int ic = g.Index(b.Centre);
        var o = g.pts[ic]; var across = g.right[ic]; var along = g.Tangent(ic);
        float y = Mathf.Min(g.pts[g.Index(b.s0)].y, g.pts[g.Index(b.s1)].y) - (b.kind == "river" ? 9.5f : b.kind == "canal" ? 5.5f : 4.5f) + (b.kind == "river" ? 3.2f : 1.6f);
        if (b.kind == "nala" && b.s1 - b.s0 <= 25f) return;
        // the water reaches under the banks, 4 m past where they rise out of it (its sheet had ended 2 to 10 m short of
        // them, its edge standing up to 1.6 m clear of the bed); the last 9 m are shallows (vertex colour, STBus/Water)
        int k0 = 0;
        foreach (var other in ws.spec.bridges) { if (other == b) break; if (other.Water) k0++; }
        float shore = ws.Field.RiverShore(k0), width = shore + 4f, deep = Mathf.Max(shore * 0.35f, shore - 5f);
        int start = mk.v.Count;
        mk.UseColours();
        void Across(Vector3 c, Vector3 side, float along)
        {
            foreach (float d in new[] { width, deep, -deep, -width })
            {
                mk.v.Add(c + side * d); mk.uv.Add(new Vector2(along / 25f, 1f - d / width));
                mk.col.Add(Mathf.Abs(d) < width ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255));
            }
        }
        // in a town, along the river's real course (the terrain's channel follows it: TerrainField.RiverAt)
        int run = ws.spec.CityFactor(b.Centre) < 0.5f ? ws.spec.WaterRunNear(new Vector2(o.x, o.z), 80f) : -1;
        if (run >= 0)
        {
            var W = ws.spec.waterLine; int a0 = ws.spec.waterRuns[run], a1 = ws.spec.WaterRunEnd(run);
            float acc = 0f;
            for (int i = a0; i < a1; i++)
            {
                if (i > a0) acc += (W[i] - W[i - 1]).magnitude;
                var t2 = (W[Mathf.Min(a1 - 1, i + 1)] - W[Mathf.Max(a0, i - 1)]).normalized;
                Across(new Vector3(W[i].x, y, W[i].y), new Vector3(-t2.y, 0f, t2.x), acc);
            }
        }
        else
        for (float u = -650f; u <= 650.1f; u += 10f)
        {
            float wig = 16f * Mathf.Sin(u / 85f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 120f, Mathf.Abs(u)));
            var c = o + across * u + along * wig; c.y = y;
            Across(c, along, u);
        }
        for (int k = 0; k < (mk.v.Count - start) / 4 - 1; k++)
            for (int j = 0; j < 3; j++)
            {
                int a0 = start + 4 * k + j, b0 = a0 + 1, a1 = a0 + 4, b1 = a0 + 5;
                mk.tris[0].AddRange(new[] { a0, a1, b0, b0, a1, b1 });
            }
    }

    /// <summary>A double-track railway passing under the bridge (or across the road at a level crossing): ballast, sleepers, rails, overhead masts.</summary>
    static void Railway(WorldStreamer ws, MeshKit mk, BridgeSpec b, bool atGrade)
    {
        var g = ws.Geo;
        int ic = g.Index(b.Centre);
        var o = atGrade ? g.pts[ic] : new Vector3(g.pts[ic].x, g.Ground(ic) - 0.25f, g.pts[ic].z);
        var dir = g.right[ic]; var side = g.Tangent(ic);
        float len = atGrade ? g.outer[ic] + 40f : 160f;
        foreach (float track in new[] { -2.4f, 2.4f })
        {
            var c = o + side * track;
            if (!atGrade) mk.Box(2, c + Vector3.up * 0.05f, Quaternion.LookRotation(dir), new Vector3(3.4f, 0.4f, len * 2f));   // ballast
            for (float u = -len; u <= len; u += 0.65f) mk.Box(2, c + dir * u + Vector3.up * (atGrade ? 0.03f : 0.28f), Quaternion.LookRotation(dir), new Vector3(2.5f, 0.12f, 0.22f));
            foreach (float r in new[] { -0.75f, 0.75f })
                mk.Beam(1, c + side * r - dir * len + Vector3.up * (atGrade ? 0.08f : 0.4f), c + side * r + dir * len + Vector3.up * (atGrade ? 0.08f : 0.4f), 0.07f, 0.14f);
        }
        if (!atGrade)
            for (float u = -len + 10f; u <= len; u += 45f)
            {
                var foot = o + side * 5.2f + dir * u;
                mk.Post(0, foot, 7.2f, 0.16f, 6);
                mk.Beam(0, foot + Vector3.up * 7f, foot + Vector3.up * 7f - side * 8f, 0.12f);
            }
    }

    /// <summary>The town's road crossing under the bridge (150 m each way); at grade (a junction) it starts beyond our road's edge.</summary>
    static void CrossRoad(WorldStreamer ws, MeshKit mk, BridgeSpec b, float clear = 0f)
    {
        var g = ws.Geo;
        int ic = g.Index(b.Centre);
        var o = new Vector3(g.pts[ic].x, g.Ground(ic) - (clear > 0f ? 0.01f : 0.2f), g.pts[ic].z);
        var dir = g.right[ic]; var side = g.Tangent(ic);
        if (clear <= 0f)
        {
            var a = o - dir * 150f; var c = o + dir * 150f;
            mk.Quad(3, a - side * 3.6f, a + side * 3.6f, c + side * 3.6f, c - side * 3.6f, Vector2.zero, new Vector2(1f, 40f));
            return;
        }
        foreach (int sgn in new[] { -1, 1 })
        {
            var a = o + dir * (sgn * clear); var c = o + dir * (sgn * 150f);
            if (sgn > 0) mk.Quad(3, a - side * 3.6f, a + side * 3.6f, c + side * 3.6f, c - side * 3.6f, Vector2.zero, new Vector2(1f, 40f));
            else mk.Quad(3, c - side * 3.6f, c + side * 3.6f, a + side * 3.6f, a - side * 3.6f, Vector2.zero, new Vector2(1f, 40f));
        }
    }

    static void RailOverBridge(WorldStreamer ws, MeshKit mk, BridgeSpec b, PierNumbers.QuadFn numQ, int bi)
    {
        // a railway (or metro) bridge high above the road: two steel girders on piers beside the road
        var g = ws.Geo;
        int ic = g.Index(b.Centre);
        var o = g.pts[ic] + Vector3.up * 6.8f;
        var dir = g.right[ic]; var side = g.Tangent(ic);
        float span = g.outer[ic] + 4f;
        mk.Box(0, o, Quaternion.LookRotation(dir), new Vector3(7f, 1.4f, span * 2f + 4f));
        foreach (float sgn in new[] { -1f, 1f })
        {
            var foot = g.pts[ic] + dir * (span * sgn) + Vector3.down * 2f;
            mk.Box(0, foot + Vector3.up * 4.5f, Quaternion.LookRotation(side), new Vector3(7.5f, 9f, 1.6f));
            // the pier's number (1 left of the road, 2 right) on its faces, at a driver's eye above the road
            PierNumbers.OnBox(numQ, $"B{bi}-{(sgn < 0f ? 1 : 2)}", foot, Quaternion.LookRotation(side), 7.5f, 1.6f, g.pts[ic].y + PierNumbers.Height);
        }
        for (float u = -span - 2f; u <= span + 2f; u += 0.65f)
            mk.Box(2, o + dir * u + Vector3.up * 0.78f, Quaternion.LookRotation(dir), new Vector3(2.5f, 0.12f, 0.22f));
    }

    static void LevelCrossingGates(WorldStreamer ws, Transform parent, BridgeSpec b)
    {
        var g = ws.Geo; var a = ws.assets;
        int ic = g.Index(b.Centre);
        var mk = new MeshKit(2);
        foreach (float ds in new[] { -9f, 9f })
        {
            int i = g.Index(b.Centre + ds);
            float side = ds < 0 ? -1f : 1f;
            var pivot = g.Pt(i, side * (g.outer[i] + 0.8f), 0f);
            mk.Post(0, pivot, 1.3f, 0.15f, 8);
            // boom raised (road open), striped red and white
            var top = pivot + Vector3.up * 1.2f;
            mk.Beam(1, top, top + Vector3.up * 6f + g.right[i] * (-side * 0.6f), 0.12f);
        }
        mk.Emit(parent, "LevelCrossing", new[] { a.post, a.signRed }, true, false);
        Warning(ws, parent, b.Centre - 120f, -1, "warn_rail", "LEVEL CROSSING");
    }

    // ------------------------------------------------------------------ poles and wires

    static void Poles(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var spec = ws.spec;
        var mk = new MeshKit(2);
        const float spacing = 45f;
        bool Skip(float s) => spec.InCity(s) || spec.BridgeAt(s, 30f) != null || spec.OverRampAt(s, 90f) != null || spec.MidFlyoverAt(s, 200f) != null || NearLayby(spec, s, 60f) || NearVillageRoad(ws, s);
        Vector3 Top(float s, out Quaternion rot)
        {
            int i = g.Index(s);
            rot = g.Rot(i);
            var p = g.Pt(i, Edge(ws, i, 1) + 4.2f, 0f);
            p.y = Mathf.Max(p.y, g.pts[i].y) + 8.6f;
            return p;
        }
        float first = Mathf.Ceil(g.cum[from] / spacing) * spacing;
        for (float s = first; s < g.cum[to]; s += spacing)
        {
            if (Skip(s)) continue;
            var top = Top(s, out var rot);
            int i = g.Index(s);
            float groundY = ws.Field.Height(top.x, top.z, i, Edge(ws, i, 1) + 4.2f, Edge(ws, i, 1) + 4.2f);
            mk.Box(0, new Vector3(top.x, (groundY - 0.5f + top.y) * 0.5f, top.z), rot, new Vector3(0.22f, top.y - groundY + 0.5f, 0.22f));
            mk.Box(0, top + Vector3.up * 0.05f, rot, new Vector3(1.8f, 0.12f, 0.12f));
            if (Skip(s + spacing)) continue;
            var next = Top(s + spacing, out var rot2);
            var r1 = rot * Vector3.right; var r2 = rot2 * Vector3.right;
            foreach (float x in new[] { -0.75f, 0f, 0.75f })
            {
                var p0 = top + r1 * x + Vector3.up * 0.12f; var p1 = next + r2 * x + Vector3.up * 0.12f;
                var mid = (p0 + p1) * 0.5f + Vector3.down * 0.7f;
                mk.Beam(1, p0, mid, 0.025f); mk.Beam(1, mid, p1, 0.025f);
            }
        }
        mk.Emit(parent, "Poles", new[] { ws.assets.poleConcrete, ws.assets.wire }, true, false);
    }

    static bool NearLayby(WorldSpec spec, float s, float d) { foreach (var l in spec.laybys) if (Mathf.Abs(s - l.s) < d + l.bay) return true; return false; }
    static bool NearVillageRoad(WorldStreamer ws, float s) { foreach (var v in ws.spec.villages) if (v.side > 0 && Mathf.Abs(s - v.s) < 12f) return true; return false; }

    // ------------------------------------------------------------------ signs

    static Transform SignRoot(WorldStreamer ws, Transform parent, float s, float lateral, string name)
    {
        var g = ws.Geo;
        int i = g.Index(s);
        // never on the paved road: at least 1.5 m beyond the shoulder, a stop's lay-by or a U-turn widening here
        float paved = ws.Field.PavedHalf(i, lateral);
        if (Mathf.Abs(lateral) < paved + 1.5f) lateral = Mathf.Sign(lateral == 0f ? -1f : lateral) * (paved + 1.5f);
        var t = new GameObject("Sign_" + name).transform;
        t.SetParent(parent, false);
        var p = g.Pt(i, lateral, 0f);
        float ground = ws.Field.Height(p.x, p.z, i, Mathf.Abs(lateral), lateral);
        p.y = Mathf.Min(p.y, ground) - 0.25f;
        // signs face the traffic they are for: left-side signs face +s traffic
        var fwd = g.Tangent(i);
        t.SetPositionAndRotation(p, Quaternion.LookRotation(lateral < 0f ? fwd : -fwd));
        return t;
    }

    static void Signs(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; float s0 = g.cum[from], s1 = g.cum[to];
        foreach (var sg in ws.spec.signs)
        {
            if (sg.s < s0 || sg.s >= s1) continue;
            switch (sg.kind)
            {
                case SignSpec.Kind.Plate: Plate(ws, parent, sg); break;
                case SignSpec.Kind.Warning: Warning(ws, parent, sg.s, sg.lateral < 0f ? -1 : 1, sg.texture, sg.text); break;
                case SignSpec.Kind.Wide: Wide(ws, parent, sg); break;
                case SignSpec.Kind.Gantry: Gantry(ws, parent, sg); break;
                case SignSpec.Kind.Milestone: Milestone(ws, parent, sg); break;
                case SignSpec.Kind.BoardAtlas: AtlasBoard(ws, parent, sg.s, sg.lateral < 0f ? -1 : 1, sg.cell, false); break;
                case SignSpec.Kind.RoadWorks: Warning(ws, parent, sg.s, sg.lateral < 0f ? -1 : 1, sg.texture, sg.text); break;
                case SignSpec.Kind.LaneLimits: LaneGantry(ws, parent, sg); break;
            }
        }
    }

    public static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
    }

    /// <summary>A primitive part of a roadside object; solid (with its collider) unless `solid` is false.</summary>
    public static GameObject Part(Transform p, Vector3 local, Vector3 size, Material m, bool cylinder = false, bool solid = true)
    {
        var go = GameObject.CreatePrimitive(cylinder ? PrimitiveType.Cylinder : PrimitiveType.Cube);
        if (!solid) Kill(go.GetComponent<Collider>());
        go.transform.SetParent(p, false);
        go.transform.localPosition = local;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    static void Face(WorldStreamer ws, Transform p, string key, Vector3 local, float w, float h)
    {
        var m = ws.assets.Sign(key);
        if (m == null) return;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Kill(q.GetComponent<Collider>());
        q.transform.SetParent(p, false);
        q.transform.localPosition = local;
        q.transform.localScale = new Vector3(w, h, 1f);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    public static TextMesh Text(Transform parent, string text, float letterHeight, Color color, Vector3 local)
    {
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font; tm.text = text; tm.fontSize = 120; tm.characterSize = letterHeight * 10f / 120f;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
        go.GetComponent<MeshRenderer>().sharedMaterial = Gfx.Lettering(font.material);
        return tm;
    }

    static void Plate(WorldStreamer ws, Transform parent, SignSpec sg)
    {
        var a = ws.assets;
        var t = SignRoot(ws, parent, sg.s, sg.lateral, sg.texture);
        const float w = 3.6f, h = 2.3f, cy = 3.6f;
        foreach (float x in new[] { -w * 0.5f + 0.3f, w * 0.5f - 0.3f }) Part(t, new Vector3(x, 1.25f, 0.08f), new Vector3(0.12f, 1.25f, 0.12f), a.post, true);
        Part(t, new Vector3(0f, cy, 0.02f), new Vector3(w, h, 0.06f), a.signGreen);
        Face(ws, t, sg.texture, new Vector3(0f, cy + 0.38f, -0.02f), 3.3f, 1.29f);
        if (!string.IsNullOrEmpty(sg.text)) Text(t, sg.text, 0.42f, Color.white, new Vector3(0f, cy - 0.72f, -0.03f));
    }

    static void Warning(WorldStreamer ws, Transform parent, float s, int side, string texture, string text)
    {
        var a = ws.assets; var g = ws.Geo;
        int i = g.Index(s);
        var t = SignRoot(ws, parent, s, side * (g.outer[i] + 1.6f), texture ?? "warn");
        Part(t, new Vector3(0f, 1.2f, 0.08f), new Vector3(0.1f, 1.2f, 0.1f), a.post, true);
        Part(t, new Vector3(0f, 2.9f, 0.02f), new Vector3(1.9f, 1.05f, 0.05f), a.signYellow);
        if (texture != null && a.Sign(texture) != null) Face(ws, t, texture, new Vector3(0f, 2.9f, -0.01f), 1.86f, 1.02f);
        else if (!string.IsNullOrEmpty(text)) Text(t, text, 0.2f, Color.black, new Vector3(0f, 2.9f, -0.04f));
    }

    static void Wide(WorldStreamer ws, Transform parent, SignSpec sg)
    {
        var a = ws.assets;
        var t = SignRoot(ws, parent, sg.s, sg.lateral, sg.texture);
        foreach (float x in new[] { -1.9f, 1.9f }) Part(t, new Vector3(x, 1.4f, 0.08f), new Vector3(0.12f, 1.4f, 0.12f), a.post, true);
        Part(t, new Vector3(0f, 3.6f, 0.02f), new Vector3(4.6f, 1.35f, 0.06f), a.signGreen);
        Face(ws, t, sg.texture, new Vector3(0f, 3.6f, -0.02f), 4.5f, 1.27f);
    }

    static void Gantry(WorldStreamer ws, Transform parent, SignSpec sg)
    {
        var a = ws.assets; var g = ws.Geo;
        int i = g.Index(sg.s);
        var t = new GameObject("Gantry").transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(g.Pt(i, 0f, 0f), g.Rot(i));
        float span = g.outer[i] + 0.8f;
        var mk = new MeshKit(1);
        foreach (float x in new[] { -span, span }) mk.Box(0, new Vector3(x, 3.6f, 0f), Quaternion.identity, new Vector3(0.45f, 7.2f, 0.45f));
        mk.Box(0, new Vector3(0f, 7.0f, 0f), Quaternion.identity, new Vector3(span * 2f, 0.5f, 0.5f));
        var go = mk.Emit(t, "GantryFrame", new[] { a.steel }, true, false);
        float mid = -(g.medianHalf[i] + (g.carriage[i] - g.medianHalf[i]) * 0.5f);
        Part(t, new Vector3(mid, 6.2f, -0.3f), new Vector3(7.4f, 2.2f, 0.08f), a.signBlue);
        Face(ws, t, "gantry_samruddhi", new Vector3(mid - 1.6f, 6.2f, -0.35f), 4.0f, 1.13f);
        if (!string.IsNullOrEmpty(sg.texture)) Face(ws, t, sg.texture, new Vector3(mid + 2.3f, 6.45f, -0.35f), 2.6f, 1.0f);
        if (!string.IsNullOrEmpty(sg.text)) Text(t, sg.text, 0.42f, Color.white, new Vector3(mid + 2.3f, 5.6f, -0.36f));
    }

    /// <summary>
    /// The lane-wise speed limit gantry over our carriageway (Samruddhi): one board spanning the lanes with a limit over each
    /// lane (80 left, 100 middle, 120 by the median), on a portal from the median to the verge, 5.5 m clear above the road.
    /// </summary>
    static void LaneGantry(WorldStreamer ws, Transform parent, SignSpec sg)
    {
        var a = ws.assets; var g = ws.Geo;
        int i = g.Index(sg.s);
        var t = new GameObject("LaneLimitGantry").transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(g.Pt(i, 0f, 0f), g.Rot(i));
        float inner = -Mathf.Max(0.6f, g.medianHalf[i] - 1.4f), outer = -(g.outer[i] + 0.8f);
        float lanes = Mathf.Max(3.5f, g.carriage[i] - g.medianHalf[i]);
        float mid = -(g.medianHalf[i] + lanes * 0.5f), w = lanes, h = w * 600f / 2048f, y = 5.55f + h * 0.5f;
        var mk = new MeshKit(1);
        foreach (float x in new[] { inner, outer }) mk.Box(0, new Vector3(x, (y + 0.4f) * 0.5f, 0f), Quaternion.identity, new Vector3(0.4f, y + 0.4f, 0.4f));
        mk.Box(0, new Vector3((inner + outer) * 0.5f, y + 0.2f, 0.1f), Quaternion.identity, new Vector3(Mathf.Abs(inner - outer) + 0.4f, 0.35f, 0.35f));
        mk.Box(0, new Vector3((inner + outer) * 0.5f, y - h * 0.3f, 0.1f), Quaternion.identity, new Vector3(Mathf.Abs(inner - outer) + 0.4f, 0.25f, 0.25f));
        mk.Emit(t, "GantryFrame", new[] { a.steel }, true, false);
        Part(t, new Vector3(mid, y, -0.12f), new Vector3(w + 0.2f, h + 0.2f, 0.08f), a.signBlue);
        Face(ws, t, sg.texture, new Vector3(mid, y, -0.17f), w, h);
    }

    static void Milestone(WorldStreamer ws, Transform parent, SignSpec sg)
    {
        var a = ws.assets;
        var t = SignRoot(ws, parent, sg.s, sg.lateral, "Milestone");
        Part(t, new Vector3(0f, 0.4f, 0f), new Vector3(0.45f, 0.8f, 0.2f), a.stone);
        Part(t, new Vector3(0f, 0.9f, 0f), new Vector3(0.45f, 0.2f, 0.2f), a.stoneTop);
        var tm = Text(t, sg.text, 0.07f, Color.black, new Vector3(0f, 0.42f, -0.11f));
        tm.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
    }

    /// <summary>A green name board from the route's board atlas (village names, river names, chowks), Marathi above English.</summary>
    public static void AtlasBoard(WorldStreamer ws, Transform parent, float s, int side, int cell, bool facesBack)
    {
        var a = ws.assets; var g = ws.Geo;
        if (a.boards == null || a.boardCells == null || cell < 0 || cell >= a.boardCells.Length) return;
        int i = g.Index(s);
        var t = SignRoot(ws, parent, s, side * (g.outer[i] + 2.2f), "Board");
        if (facesBack) t.rotation *= Quaternion.Euler(0f, 180f, 0f);
        const float w = 3.4f, h = 1.7f;
        foreach (float x in new[] { -w * 0.5f + 0.25f, w * 0.5f - 0.25f }) Part(t, new Vector3(x, 1.4f, 0.06f), new Vector3(0.1f, 1.4f, 0.1f), a.post, true);
        Part(t, new Vector3(0f, 3.1f, 0.03f), new Vector3(w + 0.1f, h + 0.1f, 0.05f), a.signGreen);
        var c = a.boardCells[cell];
        var mk = new MeshKit(1);
        // quad facing -z (towards the traffic)
        mk.Quad(0, new Vector3(w * 0.5f, 3.1f - h * 0.5f, -0.01f), new Vector3(-w * 0.5f, 3.1f - h * 0.5f, -0.01f), new Vector3(-w * 0.5f, 3.1f + h * 0.5f, -0.01f), new Vector3(w * 0.5f, 3.1f + h * 0.5f, -0.01f),
                new Vector2(c.x, c.y), new Vector2(c.z, c.w));
        mk.Emit(t, "Face", new[] { a.boards }, false, false);
    }

    // ------------------------------------------------------------------ dhabas

    static readonly string[] DhabaNames = { "HOTEL SAI\nCHAHA NASHTA", "JAI MALHAR\nDHABA", "AMRUTTULYA\nTEA", "HOTEL\nVIDARBHA", "SHIVNERI\nFAMILY DHABA", "MAULI\nTEA STALL" };

    static void Dhabas(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets;
        for (int k = 0; k < ws.spec.dhabas.Length; k++)
        {
            float s = ws.spec.dhabas[k];
            if (s < g.cum[from] || s >= g.cum[to]) continue;
            int i = g.Index(s);
            var root = new GameObject("Dhaba_" + k).transform;
            root.SetParent(parent, false);
            var p = g.Pt(i, -g.outer[i] - 9f, 0f);
            p.y = ws.Field.Height(p.x, p.z, i, g.outer[i] + 9f, -g.outer[i] - 9f) - 0.1f;
            root.SetPositionAndRotation(p, g.Rot(i));
            var walls = new[] { a.wallBlue, a.wallOchre, a.wallCream };
            var mk = new MeshKit(4);
            mk.Box(0, new Vector3(-2.5f, 1.4f, 0f), Quaternion.identity, new Vector3(5f, 3.4f, 8f));
            mk.Box(1, new Vector3(-1.2f, 3.15f, 0f), Quaternion.identity, new Vector3(8.2f, 0.12f, 9f));
            foreach (float z in new[] { -4.2f, 4.2f }) mk.Post(2, new Vector3(2.6f, 0f, z), 3.1f, 0.07f, 6);
            foreach (float z in new[] { -2.5f, 0f, 2.5f })
            {
                mk.Box(3, new Vector3(1.2f, 0.75f, z), Quaternion.identity, new Vector3(0.9f, 0.08f, 1.6f));
                mk.Box(3, new Vector3(1.9f, 0.45f, z), Quaternion.identity, new Vector3(0.35f, 0.08f, 1.6f));
                foreach (float x in new[] { 0.85f, 1.55f }) foreach (float dz in new[] { -0.7f, 0.7f }) mk.Box(3, new Vector3(x, 0.37f, z + dz), Quaternion.identity, new Vector3(0.06f, 0.74f, 0.06f));
            }
            // charpais (string cots) in front, a favourite of truck drivers
            foreach (float z in new[] { -1.4f, 1.4f }) mk.Box(3, new Vector3(4.0f, 0.5f, z), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.9f, 0.1f, 0.9f));
            mk.Emit(root, "Dhaba", new[] { walls[k % 3], a.tin, a.post, a.wood }, true, true);
            var board = new GameObject("Board").transform;
            board.SetParent(root, false);
            board.localPosition = new Vector3(4.6f, 3.6f, 0f);
            board.localRotation = Quaternion.Euler(0f, 90f, 0f);
            foreach (float z in new[] { -1.4f, 1.4f }) Part(root, new Vector3(4.6f, 1.6f, z), new Vector3(0.1f, 1.6f, 0.1f), a.post, true);
            Part(board, Vector3.zero, new Vector3(3.4f, 1.2f, 0.08f), k % 2 == 0 ? a.signRed : a.signYellow);
            Text(board, DhabaNames[k % DhabaNames.Length], 0.34f, k % 2 == 0 ? Color.white : Color.black, new Vector3(0f, 0f, 0.06f)).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            // a parked truck or two in front, as at every highway dhaba
            if (k % 2 == 0) ws.ParkedTruck(root, new Vector3(9.5f, 0f, -3f), Quaternion.identity);
        }
    }

    // ------------------------------------------------------------------ breakers, potholes, road works, lights

    static void Breakers(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets;
        var mk = new MeshKit(1);
        var humps = ws.spec.humps ?? new float[0];
        foreach (float z in ws.spec.speedBreakers) Breaker(ws, mk, from, to, z, false);
        foreach (float z in humps) Breaker(ws, mk, from, to, z, true);
        mk.Emit(parent, "Breakers", new[] { ws.assets.breaker }, true, false);
    }

    /// <summary>Rumble strips across a divided road, or a speed hump (3.7 m, 10 cm, circular, black and yellow) across every lane.</summary>
    static void Breaker(WorldStreamer ws, MeshKit mk, int from, int to, float z, bool hump)
    {
        var g = ws.Geo;
        {
            int i = g.Index(z);
            if (i < from || i >= to) return;
            var br = ws.spec.BridgeAt(z, 10f);
            if (br != null && (br.Water || br.Over)) return;
            if (!hump && Divided(ws, i))
            {
                // rumble strips: raised white bars across both carriageways
                for (int bar = 0; bar < 6; bar++)
                {
                    int j = g.Index(z + bar * 1.2f);
                    if (j + 1 >= g.N) break;
                    g.Ribbon(mk, 0, j, j + 1, -g.carriage[j] + 0.3f, 0.03f, -g.medianHalf[j] - 0.3f, 0.03f, 0f, 1f, 1);
                    g.Ribbon(mk, 0, j, j + 1, g.medianHalf[j] + 0.3f, 0.03f, g.carriage[j] - 0.3f, 0.03f, 0f, 1f, 1);
                }
                return;
            }
            // a hump 3.7 m long, 10 cm high (IRC 99), striped; on divided roads one across each carriageway (and the lay-by)
            float edgeL = -Edge(ws, i, -1) + 0.2f, edgeR = Edge(ws, i, 1) - 0.2f;
            var spans = Divided(ws, i) && !ws.spec.InGap(z)
                ? new[] { (edgeL, -g.medianHalf[i]), (g.medianHalf[i], edgeR) }
                : new[] { (edgeL, edgeR) };
            foreach (var (x0, x1) in spans)
            {
                const int steps = 12;
                int start = mk.v.Count;
                for (int k = 0; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    int j = g.Index(z + (t - 0.5f) * 3.7f);
                    float y = 0.10f * Mathf.Cos((t - 0.5f) * Mathf.PI) + 0.005f;
                    mk.v.Add(g.Pt(j, x0, y)); mk.uv.Add(new Vector2(x0 * 0.5f, t));
                    mk.v.Add(g.Pt(j, x1, y)); mk.uv.Add(new Vector2(x1 * 0.5f, t));
                }
                for (int k = 0; k < steps; k++)
                {
                    int a0 = start + 2 * k, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                    mk.tris[0].AddRange(new[] { a0, a1, b0, b0, a1, b1 });
                }
            }
        }
    }

    static void Potholes(WorldStreamer ws, Transform parent, int from, int to, System.Random rnd)
    {
        var g = ws.Geo;
        var mk = new MeshKit(2);
        for (float s = g.cum[from] + 5f; s < g.cum[to] - 5f; s += 14f + (float)rnd.NextDouble() * 30f)
        {
            int i = g.Index(s);
            if (ws.spec.InCity(s) || Surf(ws, i) >= 2) continue;
            float lat = ((float)rnd.NextDouble() * 2f - 1f) * (g.carriage[i] - 0.8f);
            if (Divided(ws, i) && Mathf.Abs(lat) < g.medianHalf[i] + 0.4f) continue;
            bool hole = rnd.NextDouble() < 0.3;
            float w = hole ? 0.5f + (float)rnd.NextDouble() * 0.5f : 1.2f + (float)rnd.NextDouble() * 2.2f;
            float l = hole ? 0.4f + (float)rnd.NextDouble() * 0.6f : 1.5f + (float)rnd.NextDouble() * 4f;
            int j = g.Index(s + l);
            if (j <= i || j > to) continue;
            g.Ribbon(mk, hole ? 1 : 0, i, j, lat - w * 0.5f, hole ? 0.008f : 0.012f, lat + w * 0.5f, hole ? 0.008f : 0.012f, 0f, 3f, 1);
        }
        mk.Emit(parent, "Patches", new[] { ws.assets.patch, ws.assets.hole }, false, false);
    }

    static void RoadWorks(WorldStreamer ws, Transform parent, int from, int to, System.Random rnd)
    {
        var g = ws.Geo; var a = ws.assets;
        foreach (var u in ws.spec.unpaved)
        {
            if (u.y < g.cum[from] || u.x > g.cum[to]) continue;
            var mk = new MeshKit(3);
            // cones along the right edge, barricades at both ends, gravel heaps and a road roller
            for (float s = Mathf.Max(u.x, g.cum[from]); s < Mathf.Min(u.y, g.cum[to]); s += 9f)
            {
                int i = g.Index(s);
                var p = g.Pt(i, g.carriage[i] + 0.4f, 0f);
                mk.Tube(0, p, p + Vector3.up * 0.75f, 0.2f, 0.03f, 8);
                mk.Box(0, p + Vector3.up * 0.02f, g.Rot(i), new Vector3(0.45f, 0.04f, 0.45f));
            }
            foreach (float es in new[] { u.x - 4f, u.y + 4f })
            {
                if (es < g.cum[from] || es >= g.cum[to]) continue;
                int i = g.Index(es);
                for (float x = -g.outer[i] - 0.5f; x < -g.outer[i] + 3.2f; x += 1.6f)
                    mk.Box(1, g.Pt(i, x, 0.55f), g.Rot(i), new Vector3(1.5f, 0.35f, 0.08f));
            }
            float mid = (u.x + u.y) * 0.5f;
            if (mid >= g.cum[from] && mid < g.cum[to])
            {
                int i = g.Index(mid);
                var heap = g.Pt(i, g.outer[i] + 6f, -0.3f);
                for (int k = 0; k < 3; k++) mk.Tube(2, heap + g.Tangent(i) * (k * 5f), heap + g.Tangent(i) * (k * 5f) + Vector3.up * 1.2f, 2.2f, 0.2f, 9);
                ws.RoadRoller(parent, g.Pt(i, g.outer[i] + 6f, 0f) + g.Tangent(i) * -12f, g.Rot(i));
            }
            mk.Emit(parent, "RoadWorks", new[] { a.cone, a.barricade, a.gravel }, true, false);
        }
    }

    static void GapLights(WorldStreamer ws, Transform parent, int from, int to)
    {
        var g = ws.Geo; var a = ws.assets;
        var mk = new MeshKit(2);
        var heads = new List<Vector3>();
        // a lamp at the roadside: pole beyond the paved edge, the arm reaching over the outer lane
        void SideLamp(float s, int side)
        {
            int i = g.Index(s);
            if (i < from || i >= to || ws.spec.InCity(s) || ws.spec.BridgeAt(s, 10f) != null || ws.spec.OverRampAt(s, 10f) != null) return;
            float off = side * (Edge(ws, i, side) + 0.8f);
            var foot = g.Pt(i, off, 0f);
            foot.y = Mathf.Min(foot.y, ws.Field.Height(foot.x, foot.z, i, Mathf.Abs(off), off)) - 0.1f;
            float top = g.pts[i].y + 9f;
            mk.Post(0, foot, top - foot.y, 0.12f, 8);
            var arm = new Vector3(foot.x, top, foot.z) - g.right[i] * (side * 2.6f);
            mk.Beam(0, new Vector3(foot.x, top - 0.2f, foot.z), arm, 0.08f);
            mk.Box(1, arm + Vector3.down * 0.1f, g.Rot(i), new Vector3(0.7f, 0.12f, 0.32f));
            heads.Add(arm + Vector3.down * 0.2f);
        }
        // at every stop's lay-by and where a village road joins (outside the towns, the highway is lit only there)
        foreach (var l in ws.spec.laybys) foreach (float ds in new[] { -l.bay * 0.5f - 6f, 0f, l.bay * 0.5f + 6f }) SideLamp(l.s + ds, l.side);
        foreach (var v in ws.spec.villages) foreach (float ds in new[] { -28f, 28f }) SideLamp(v.s + ds, v.side);
        foreach (var gp in ws.spec.gaps)
        {
            if (gp.s < g.cum[from] || gp.s >= g.cum[to] || ws.spec.InCity(gp.s)) continue;
            foreach (float ds in new[] { -gp.half - 8f, gp.half + 8f })
            {
                int i = g.Index(gp.s + ds);
                var foot = g.Pt(i, 0f, 0f);
                mk.Post(0, foot, 9f, 0.12f, 8);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    var arm = foot + Vector3.up * 8.8f + g.right[i] * (sgn * 2.4f);
                    mk.Beam(0, foot + Vector3.up * 8.8f, arm, 0.08f);
                    mk.Box(1, arm + Vector3.down * 0.1f, g.Rot(i), new Vector3(0.7f, 0.12f, 0.32f));
                    heads.Add(arm + Vector3.down * 0.2f);
                }
            }
        }
        var go = mk.Emit(parent, "GapLights", new[] { a.post, a.lamp }, true, false);
        LampHeads.Attach(go, heads);
    }
}
