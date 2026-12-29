using System;
using UnityEngine;

/// <summary>A bridge on the road (metres along it), what it crosses and the name board.</summary>
[Serializable]
public class BridgeSpec
{
    public float s0, s1;
    public string kind;            // river, canal, nala (stream), rail (road over the railway), road (flyover carrying our road), rail_over (railway above
                                   // the road), level_crossing, flyover (a town flyover rising out of the median: our road stays at grade under it)
    public string name, mr;
    public int board = -1;         // cell of the name board in the route's board atlas (-1 none)
    public bool Water => kind == "river" || kind == "canal" || kind == "nala";
    public bool Over => kind == "rail" || kind == "road";
    public bool Mid => kind == "flyover";
    public float Centre => (s0 + s1) * 0.5f;

    /// <summary>
    /// Height of an over-bridge's (or town flyover's) deck above the ground line at s: the ramps rise 7.6 m over 210 m on a
    /// cosine (as tools/fetch_real.py builds the profile), level across the deck.
    /// </summary>
    public float Rise(float s)
    {
        if (s < s0 - WorldSpec.OverRamp || s > s1 + WorldSpec.OverRamp) return 0f;
        float t = s >= s0 && s <= s1 ? 1f : 1f - Mathf.Min(Mathf.Abs(s - s0), Mathf.Abs(s - s1)) / WorldSpec.OverRamp;
        return WorldSpec.OverRise * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(t)));
    }
}

/// <summary>
/// A road tunnel (OpenStreetMap tunnel=yes, the Samruddhi Mahamarg's bores through the Sahyadri at Igatpuri and Kasara):
/// metres along the road between the portals, its name and name board. The road runs through it on a straight grade, the
/// hill stays above it (TerrainField), each carriageway in its own lit bore (CorridorBuilder).
/// </summary>
[Serializable]
public class TunnelSpec
{
    public float s0, s1;
    public string name, mr;
    public int board = -1;
    public int realM;              // its real length (metres): the game shortens a long bore like the road
    public float Length => s1 - s0;
}

/// <summary>A village beside the road (OpenStreetMap place): where, which side, how far off, its name board.</summary>
[Serializable]
public class VillageSite
{
    public float s, off;
    public int side;               // -1 left, +1 right of the direction of travel
    public string name, mr, kind;
    public int board = -1;
}

/// <summary>A roadside sign or board, placed by the builder (direction boards, warnings, milestones, gantries).</summary>
[Serializable]
public class SignSpec
{
    public enum Kind { Plate, Warning, Wide, Gantry, Milestone, BoardAtlas, RoadWorks, LaneLimits }
    public Kind kind;
    public float s, lateral;       // lateral: metres right of the centre line (negative = left)
    public string texture;         // sign texture key (Art/Signs) or the board atlas cell for BoardAtlas
    public string text;            // printed text (distance, milestone numbers)
    public int cell = -1;
}

/// <summary>Ground made flat under something the builders placed (a stand, a stop, a side street).</summary>
[Serializable]
public class FlattenStamp
{
    public Vector3 origin;         // frame origin (world)
    public float yaw;              // frame rotation, degrees
    public Rect rect;              // in the frame's local x / z
    public float baseY, slope, blend;
}

/// <summary>An area kept free of trees and crops (buildings, stands).</summary>
[Serializable]
public class ClearRect
{
    public Vector3 origin;
    public float yaw;
    public Rect rect;
}

/// <summary>A place beside the highway: 0 petrol pump, 1 hotel / lodge, 2 hoarding (variant picks the board).</summary>
[Serializable]
public class RoadsideSite { public float s; public int side, kind, variant; }

/// <summary>A gap in the median (crossing and U-turn), centre and half length.</summary>
[Serializable]
public struct MedianGap { public float s, half; }

/// <summary>A bus lay-by beside a stop: the bay is widened off the shoulder with tapers in and out.</summary>
[Serializable]
public struct Layby { public float s; public int side; public float bay, taperIn, taperOut, width; }

/// <summary>
/// Everything needed to rebuild the open-road corridor of one route at run time: the road's extras along its length,
/// what lies beside it, and where the builders flattened ground. Saved in the route scene by RoadBuilder; read by
/// WorldStreamer, which builds terrain tiles and road chunks around the bus and drops them again behind it.
/// </summary>
[Serializable]
public class WorldSpec
{
    public string routeId, kind = "state";
    public int seed;
    public int lanesPerDir = 1, medianType;
    public float laneWidth = 3.5f, median, shoulder = 1.5f;
    public bool edgeBarriers, concrete, expressway, potholes, poles = true, metroStart, metroEnd;
    public float cityStart = -1f, cityEnd = -1f, ghatFrom = -1f, designKmh = 65f;

    [Header("Per road point")]
    public float[] groundY;        // ground under the road (the road minus an over-bridge's rise)
    public byte[] surface;         // 0 asphalt, 1 concrete, 2 unpaved (road works), 3 bridge deck

    [Header("Along the road")]
    public BridgeSpec[] bridges = new BridgeSpec[0];
    public TunnelSpec[] tunnels = new TunnelSpec[0];
    public MedianGap[] gaps = new MedianGap[0];
    public Layby[] laybys = new Layby[0];
    public VillageSite[] villages = new VillageSite[0];
    public float[] speedBreakers = new float[0];   // rumble strips on divided roads, humps on two-lane roads
    /// <summary>Roundabouts every vehicle drives round (RoadBuilder.Roundabouts): x = the centre (metres along the road),
    /// y = the central island's radius. The median opens into the island (Bulge), so the carriageways sweep round it.</summary>
    public Vector2[] roundabouts = new Vector2[0];
    /// <summary>The far land (FarTerrain): at game distances farS, the real land's height against the road at the offsets
    /// farLat either side (farL, farR: [sample * farLat.Length + offset]).</summary>
    public float[] farS = new float[0], farLat = new float[0], farL = new float[0], farR = new float[0];
    /// <summary>The towns' real rivers and canals (OpenStreetMap), as runs of points in world x/z: run k is
    /// waterLine[waterRuns[k] .. WaterRunEnd(k) - 1]. A town bridge's river follows the run passing under it.</summary>
    public Vector2[] waterLine = new Vector2[0];
    public int[] waterRuns = new int[0];
    public int WaterRunEnd(int k) => k + 1 < waterRuns.Length ? waterRuns[k + 1] : waterLine.Length;

    /// <summary>The run passing within `within` metres of p (the nearest), or -1.</summary>
    public int WaterRunNear(Vector2 p, float within)
    {
        int best = -1; float bd = within * within;
        if (waterRuns == null || waterLine == null) return -1;
        for (int k = 0; k < waterRuns.Length; k++)
            for (int i = waterRuns[k]; i < WaterRunEnd(k) - 1; i++)
            {
                Vector2 a = waterLine[i], ab = waterLine[i + 1] - a;
                float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d2 = (p - a - ab * t).sqrMagnitude;
                if (d2 < bd) { bd = d2; best = k; }
            }
        return best;
    }
    public float[] humps = new float[0];           // speed humps on every road (before and after the stops, at the town ends)
    public float[] dhabas = new float[0];
    public RoadsideSite[] roadside = new RoadsideSite[0];
    public SignSpec[] signs = new SignSpec[0];
    public Vector2[] unpaved = new Vector2[0];

    [Header("Beside the road")]
    public sbyte[] zoneL = new sbyte[0], zoneR = new sbyte[0];   // per zoneStep metres: -1 unknown, 0 open, 1 farm, 2 forest, 3 orchard, 4 village, 5 water
    public float zoneStep = 25f;
    public float[] ghatS = new float[0];                         // ghat valley and hillside across the road (SRTM), 6 offsets per sample
    public float[] ghatRel = new float[0];

    [Header("Builder edits")]
    public FlattenStamp[] flats = new FlattenStamp[0];
    public ClearRect[] clears = new ClearRect[0];
    // the city streets' beds: the terrain is let down under them (its 4 m heightmap, drawn flat between samples, had risen
    // through the streets wherever the ground curved), see TerrainField.StreetBed
    public ClearRect[] beds = new ClearRect[0];

    public static readonly float[] GhatOffsets = { -500f, -250f, -120f, 120f, 250f, 500f };

    /// <summary>Ramp length and rise of road over-bridges and flyovers (as in tools/fetch_real.py).</summary>
    public const float OverRamp = 210f, OverRise = 7.6f;
    /// <summary>Half width of a town flyover's deck (two lanes each way, central and edge crash barriers) and the half gap
    /// the carriageways at grade leave for it.</summary>
    public const float MidFlyHalf = 8.0f, MidFlyGap = 9.4f;
    /// <summary>Service roads at grade beside a road over-bridge: offset beyond the road's edge and width.</summary>
    public const float ServiceOffset = 2.0f, ServiceWidth = 7.0f;

    /// <summary>The town flyover around s (with its ramps and the taper before them), or null.</summary>
    public BridgeSpec MidFlyoverAt(float s, float pad = 0f)
    {
        foreach (var b in bridges) if (b.Mid && s >= b.s0 - OverRamp - pad && s <= b.s1 + OverRamp + pad) return b;
        return null;
    }

    /// <summary>The road over-bridge (ours, raised) around s including its ramps, or null.</summary>
    public BridgeSpec OverRampAt(float s, float pad = 0f)
    {
        foreach (var b in bridges) if (b.Over && s >= b.s0 - OverRamp - pad && s <= b.s1 + OverRamp + pad) return b;
        return null;
    }

    public bool InCity(float s) => cityStart >= 0f && (s < cityStart || s > cityEnd);

    public float CityFactor(float s)
    {
        if (cityStart < 0f) return 1f;
        return Mathf.Min(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cityStart, cityStart + 250f, s)),
                         Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cityEnd, cityEnd - 250f, s)));
    }

    public int Zone(float s, int side)
    {
        var arr = side < 0 ? zoneL : zoneR;
        if (arr == null || arr.Length == 0) return -1;
        return arr[Mathf.Clamp(Mathf.RoundToInt(s / zoneStep), 0, arr.Length - 1)];
    }

    public bool IsUnpaved(float s)
    {
        foreach (var u in unpaved) if (s >= u.x && s <= u.y) return true;
        return false;
    }

    /// <summary>The tunnel around s (pad metres either side of its portals), or null.</summary>
    public TunnelSpec TunnelAt(float s, float pad = 0f)
    {
        if (tunnels == null) return null;
        foreach (var t in tunnels) if (s >= t.s0 - pad && s <= t.s1 + pad) return t;
        return null;
    }

    public bool InTunnel(float s, float pad = 0f) => TunnelAt(s, pad) != null;

    public BridgeSpec BridgeAt(float s, float pad = 0f)
    {
        foreach (var b in bridges) if (s >= b.s0 - pad && s <= b.s1 + pad) return b;
        return null;
    }

    // ------------------------------------------------------------------ roundabouts

    /// <summary>Of the island's half-length, the part that follows its circle (the rest are the splitter islands'
    /// tapers, RoundFlare metres each side).</summary>
    public const float RoundArc = 0.7f, RoundFlare = 34f;

    /// <summary>Half the length of road a roundabout takes (island and tapers).</summary>
    public static float RoundHalf(float islandR) => (islandR + 1f) * RoundArc + RoundFlare;

    /// <summary>
    /// The median's half width at u metres from a roundabout's centre: the island's circle (radius R + 1 m to the kerb)
    /// through its middle, where the carriageways run round it, then a smooth taper (a Hermite curve, monotone) down to
    /// the ordinary median m0: the splitter islands. The circle runs 0.7 of the radius each side of the centre, so the lanes,
    /// drawn at 1 m steps along the road, stay smooth (at most 1 m across per metre along, 44 degrees, at the circle's ends).
    /// </summary>
    public static float Bulge(float u, float islandR, float m0)
    {
        float rm = islandR + 1f, au = Mathf.Abs(u), ua = rm * RoundArc;
        if (au <= ua) return Mathf.Max(m0, Mathf.Sqrt(rm * rm - u * u));
        if (au >= ua + RoundFlare) return m0;
        float p0 = Mathf.Sqrt(rm * rm - ua * ua), slope = -ua / p0, t = (au - ua) / RoundFlare;
        float t2 = t * t, t3 = t2 * t;
        float v = (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * slope * RoundFlare + (-2f * t3 + 3f * t2) * m0;
        return Mathf.Max(m0, v);
    }

    /// <summary>The roundabout whose island and tapers (plus pad metres) take in s, or -1.</summary>
    public int RoundaboutAt(float s, float pad = 0f)
    {
        if (roundabouts == null) return -1;
        for (int k = 0; k < roundabouts.Length; k++)
            if (Mathf.Abs(s - roundabouts[k].x) <= RoundHalf(roundabouts[k].y) + pad) return k;
        return -1;
    }

    /// <summary>Speed cap (m/s) for traffic at s moving dir (+1 along the road): about 27 km/h round the island, easing
    /// down over the 130 m before it; no cap elsewhere.</summary>
    public float RoundaboutSlow(float s, int dir)
    {
        if (roundabouts == null) return float.MaxValue;
        float cap = float.MaxValue;
        foreach (var r in roundabouts)
        {
            float half = RoundHalf(r.y), ahead = (r.x - s) * dir;       // metres to the centre, ahead of the vehicle
            if (ahead < -half || ahead > half + 130f) continue;
            float c = ahead <= half ? 7.5f : Mathf.Lerp(7.5f, 22f, (ahead - half) / 130f);
            cap = Mathf.Min(cap, c);
        }
        return cap;
    }

    public bool InGap(float s)
    {
        foreach (var g in gaps) if (Mathf.Abs(s - g.s) <= g.half) return true;
        return false;
    }
}

/// <summary>Detail (grass and crop) prototype for the terrain tiles.</summary>
[Serializable]
public class DetailKind
{
    public string name;
    public GameObject mesh;        // mesh detail (instanced), or null for a grass texture
    public Texture2D texture;
    public float minW = 0.6f, maxW = 1.1f, minH = 0.5f, maxH = 1f;
    public Color healthy = Color.white, dry = Color.white;
    public int role;               // 0 wild grass, 1 cotton, 2 soybean, 3 jowar / wheat, 4 sugarcane, 5 forest undergrowth
}

/// <summary>Materials and models the corridor is built from (made by the editor builders).</summary>
[Serializable]
public class WorldAssets
{
    public Material asphalt, concrete, gravel, shoulder, marking, markingYellow, kerb, medianGround, bush, steel, poleConcrete, wire;
    public Material bridgeConcrete, railing, water, breaker, stone, stoneTop, signGreen, signYellow, signBlue, signRed, post;
    public Material wallBlue, wallOchre, wallCream, tin, wood, parapet, patch, hole, rail, sleeper, cone, barricade, boards, facades, roofTiles, lamp;
    public Material reWall, jersey, footpath;                    // flyover retaining-wall panels, concrete crash barriers, footpaths
    public Material pierNumbers;                                 // the numbers painted on the bridges' columns (PierNumbers)
    public Material lampPool;                                    // soft pool of street light on the road at night (additive)
    public Material hay, thatch, cowWhite, cowBrown, mud;        // farms: haystacks, hut roofs, cattle, mud walls
    public TerrainLayer[] layers;
    public GameObject[] trees;     // tree prefabs (LODGroup)
    public Material[] shrubs;      // median shrubs: oleander (pink, white), bougainvillea (leaf-cluster cards)
    public GameObject medianTree, medianPalm;   // Ashoka on highway medians, palms on town medians
    public int[] treeRole;         // per prefab: 0 avenue, 1 painted avenue, 2 farm / boundary, 3 forest, 4 village, 5 bamboo
    public DetailKind[] details;
    public string[] signKeys;
    public Material[] signMats;
    public Vector4[] boardCells;   // board atlas cells (u0, v0, u1, v1)

    public Material Sign(string key)
    {
        if (signKeys == null) return null;
        int i = Array.IndexOf(signKeys, key);
        return i >= 0 ? signMats[i] : null;
    }
}
