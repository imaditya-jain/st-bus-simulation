using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The small real things that make a road look built and used, near the camera only:
///   studs        raised reflectors (cat's eyes) between the lane dashes and along the edges of the highways, white on the
///                lanes, amber by the median, red at the left edge (IRC 35): dull by day, shining in the headlamps
///   guide posts  black and white posts with a reflector on the outside of bends and before bridges (IRC 79)
///   stones       loose stones and gravel along the paving's broken edge, fallen leaves where trees stand over the road
///   covers       iron manhole covers in the towns' lanes
/// Placed by a hash of the place, so they are the same on every drive. One small mesh, one batch of stones and one of
/// leaves, built again every ten metres; no colliders. High near, Ultra further and denser.
/// </summary>
[DefaultExecutionOrder(540)]
public class RoadDetail : MonoBehaviour
{
    static readonly int BeamAt = Shader.PropertyToID("_STBeamAt"), BeamDir = Shader.PropertyToID("_STBeamDir"), Lamps = Shader.PropertyToID("_STLamps");
    const float Every = 10f;

    GfxDirector director;
    BusLights headlamps;
    Material paint, stone, leaf;
    Mesh parts, litter;
    readonly MeshKit kit = new MeshKit(1), fallen = new MeshKit(1);
    readonly Mesh[] stones = new Mesh[3];
    readonly List<Matrix4x4>[] at = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
    static readonly Matrix4x4[] batch = new Matrix4x4[1023];
    Vector3 anchor, built = new Vector3(1e9f, 0f, 0f);
    int builtLevel = -1;
    bool half;

    static readonly Color32 White = new Color32(236, 236, 230, 0), Black = new Color32(28, 28, 30, 0), Yellow = new Color32(214, 160, 32, 0), Iron = new Color32(62, 60, 58, 0), Rust = new Color32(78, 68, 60, 0);
    static readonly Color32 Clear = new Color32(255, 250, 238, 110), Amber = new Color32(255, 150, 22, 110), Red = new Color32(230, 26, 18, 120);

    void Start()
    {
        director = GetComponent<GfxDirector>();
        paint = Gfx.Material("Reflector"); stone = Gfx.Material("Stones"); leaf = Gfx.Material("Leaves");
        if (paint == null && stone == null) { enabled = false; return; }
        if (stone != null) stone.enableInstancing = true;
        for (int k = 0; k < stones.Length; k++) stones[k] = Stone(k);
        if (director.Bus != null) headlamps = director.Bus.GetComponent<BusLights>();
    }

    void OnDestroy()
    {
        foreach (var m in stones) if (m != null) Destroy(m);
        if (parts != null) Destroy(parts);
        if (litter != null) Destroy(litter);
        Shader.SetGlobalVector(BeamAt, Vector4.zero); Shader.SetGlobalVector(Lamps, Vector4.zero);
    }

    void LateUpdate()
    {
        // what the reflectors answer to: the player's headlamps, and the bus's own marker lamps (BusDetail)
        Vector4 beam = Vector4.zero;
        if (headlamps != null)
        {
            if (headlamps.Beam(out var from, out var way, out float cone, out _))
            {
                beam = from; beam.w = headlamps.HighBeam ? 5f : 3.2f;
                Shader.SetGlobalVector(BeamDir, new Vector4(way.x, way.y, way.z, Mathf.Cos(cone * 0.5f * Mathf.Deg2Rad)));
            }
            Shader.SetGlobalVector(Lamps, new Vector4(headlamps.LampsLit ? 1f : 0f, 0f, 0f, 0f));
        }
        Shader.SetGlobalVector(BeamAt, beam);

        int level = GameSettings.Level(GameSettings.Effect.Detail);
        if (level == 0 || !director.Ready || director.Eye == null) return;
        var c = director.Eye.transform.position;
        if ((c - built).sqrMagnitude > Every * Every || level != builtLevel) { built = c; builtLevel = level; anchor = c; half = true; Fixtures(level); if (Time.timeSinceLevelLoad < 1f) { Loose(level); half = false; } }
        else if (half) { half = false; Loose(level); }                 // the loose stones a frame later: never both in one
        Draw();
    }

    void Draw()
    {
        var bounds = new Bounds(built, Vector3.one * 320f);
        if (parts != null && kit.Count > 0 && paint != null)
            Graphics.RenderMesh(new RenderParams(paint) { camera = director.Eye, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, worldBounds = bounds }, parts, 0, Matrix4x4.Translate(anchor));
        if (litter != null && fallen.Count > 0 && leaf != null)
            Graphics.RenderMesh(new RenderParams(leaf) { camera = director.Eye, receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off, worldBounds = bounds }, litter, 0, Matrix4x4.Translate(looseAt));
        if (stone == null) return;
        var rp = new RenderParams(stone) { camera = director.Eye, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, worldBounds = bounds };
        for (int k = 0; k < stones.Length; k++)
            for (int i = 0; i < at[k].Count; i += batch.Length)
            {
                int n = Mathf.Min(batch.Length, at[k].Count - i);
                at[k].CopyTo(i, batch, 0, n);
                Graphics.RenderMeshInstanced(rp, stones[k], 0, batch, n);
            }
    }

    static float Hash(float a, float b) => Mathf.Abs(Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f) % 1f;

    // ------------------------------------------------------------------ studs, guide posts, covers

    void Fixtures(int level)
    {
        kit.Clear(); kit.UseColours();
        var ws = director.World; var g = ws.Geo; var spec = ws.spec; var road = ws.road;
        float s0 = director.S, range = level > 1 ? 130f : 80f;
        bool wide = road.lanesPerDir > 1 || spec.expressway;

        // studs: every 16 m in the middle of the gap between two lane dashes, every 24 m on the edges
        for (float s = Mathf.Floor((s0 - 40f) / 8f) * 8f + 5.5f; s < s0 + range; s += 8f)
        {
            if (s < 20f || s > g.Length - 20f) continue;
            int i = g.Index(s), slot = Mathf.RoundToInt((s - 5.5f) / 8f);
            if (spec.IsUnpaved(s) || spec.RoundaboutAt(s, 2f) >= 0) continue;
            float mid = g.medianHalf[i], edge = g.carriage[i];
            bool divided = mid > 0.35f, city = spec.InCity(s);
            var way = g.Rot(i);
            if ((slot & 1) == 0 && (wide || divided))
            {
                int lanes = Mathf.Max(1, road.LanesAt(s));
                for (int k = 1; k < lanes; k++)
                {
                    float off = mid + (edge - mid) * k / lanes;
                    Stud(g, i, -off, way, Clear, Clear); Stud(g, i, off, way, Clear, Clear);
                }
            }
            if (slot % 3 == 0)
            {
                // a two-lane road has them on its centre line at bends and bridges, a highway along its edges
                if (!divided) { if (Bend(g, i) > 1f / 420f || spec.BridgeAt(s, 60f) != null) Stud(g, i, 0f, way, Amber, Amber); }
                else if (!spec.InGap(s)) { Stud(g, i, -mid - 0.42f, way, Amber, Amber); Stud(g, i, mid + 0.42f, way, Amber, Amber); }
                if ((wide || divided) && !city) { Stud(g, i, -edge + 0.42f, way, Red, Red); Stud(g, i, edge - 0.42f, way, Red, Red); }
            }
        }

        // guide posts: outside of the bends of the open road, and before a bridge's parapets
        for (float s = Mathf.Floor((s0 - 40f) / 12f) * 12f; s < s0 + range; s += 12f)
        {
            if (s < 40f || s > g.Length - 40f || spec.InCity(s) || spec.InTunnel(s, 6f) || spec.RoundaboutAt(s, 20f) >= 0 || spec.BridgeAt(s, 2f) != null || spec.OverRampAt(s, 4f) != null) continue;
            int i = g.Index(s);
            float bend = Bend(g, i);
            bool bridge = spec.BridgeAt(s, 40f) != null;
            if (bend < 1f / 500f && !bridge) continue;
            if (bend < 1f / 180f && !bridge && Mathf.RoundToInt(s / 12f) % 2 != 0) continue;        // closer together on a sharp bend
            int turn = BendSide(g, i);
            for (int side = -1; side <= 1; side += 2)
            {
                if (!bridge && side == turn) continue;                                    // the inside of the bend
                if (Beside(ws, s, side)) continue;
                float off = side * (ws.Field.PavedHalf(i, side) + 0.55f);
                Guide(Foot(ws, i, off), g.Rot(i), side);
            }
        }

        // manhole covers: in the towns, off the wheel paths' middle, some a little sunk
        for (float s = Mathf.Floor((s0 - 25f) / 23f) * 23f; s < s0 + Mathf.Min(range, 90f); s += 23f)
        {
            if (s < 5f || s > g.Length - 5f || !spec.InCity(s) || spec.BridgeAt(s, 6f) != null || spec.RoundaboutAt(s, 4f) >= 0) continue;
            if (Hash(s, 4.1f) > 0.55f) continue;
            int i = g.Index(s); float mid = g.medianHalf[i], edge = g.carriage[i];
            float across = Mathf.Lerp(mid + 0.9f, edge - 0.6f, Hash(s, 9.7f)) * (Hash(s, 2.2f) < 0.6f ? -1f : 1f);
            Cover(g.Pt(i, across, 0f), g.Rot(i), Hash(s, 6.6f) * 90f, g.bank[i]);
        }

        if (parts == null) { parts = new Mesh { name = "RoadDetail" }; parts.MarkDynamic(); }
        Fill(parts, kit);
    }

    /// <summary>Something stands beside the road here: a stop's bay, a dhaba, a pump's entrance, a village's houses.</summary>
    static bool Beside(WorldStreamer ws, float s, int side)
    {
        var spec = ws.spec;
        foreach (var l in spec.laybys) if (Mathf.Abs(s - l.s) < l.bay + 25f) return true;
        if (side < 0) foreach (var d in spec.dhabas) if (Mathf.Abs(s - d) < 20f) return true;
        foreach (var r in spec.roadside) if (r.side == side && Mathf.Abs(s - r.s) < 34f) return true;
        foreach (var v in spec.villages) if (v.side == side && Mathf.Abs(s - v.s) < 30f) return true;
        return false;
    }

    static float Bend(RoadGeo g, int i)
    {
        int a = Mathf.Max(0, i - 14), b = Mathf.Min(g.N - 1, i + 14);
        return Vector3.Angle(g.Tangent(a), g.Tangent(b)) * Mathf.Deg2Rad / Mathf.Max(1f, g.cum[b] - g.cum[a]);
    }

    static int BendSide(RoadGeo g, int i)
    {
        int a = Mathf.Max(0, i - 14), b = Mathf.Min(g.N - 1, i + 14);
        return Vector3.Dot(g.right[a], g.Tangent(b)) > 0f ? 1 : -1;
    }

    /// <summary>Where a thing beside the road stands: on the earth slope off the paving, or on the land where that is higher.</summary>
    static Vector3 Foot(WorldStreamer ws, int i, float off)
    {
        var g = ws.Geo; float paved = ws.Field.PavedHalf(i, off), over = Mathf.Abs(off) - paved;
        var p = g.Pt(i, off, -0.02f);
        if (over > 0f)
        {
            p.y -= Mathf.Min(over, 2.2f) / 2.2f * 0.98f;
            p.y = Mathf.Max(p.y, ws.Field.Height(p.x, p.z, i, Mathf.Abs(off), off));
        }
        return p;
    }

    void Part(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 colour) { kit.Quad(0, a, b, c, d); kit.SetLastColour(colour, 4); }

    /// <summary>A stud: 10 cm wide, 2 cm high, its two sloping faces the lenses (one for each way).</summary>
    void Stud(RoadGeo g, int i, float off, Quaternion way, Color32 ahead, Color32 back)
    {
        kit.m = Matrix4x4.TRS(g.Pt(i, off, 0f) - anchor, way, Vector3.one);
        const float w = 0.055f, l = 0.05f, t = 0.022f, h = 0.021f;
        Part(new Vector3(-w, 0f, -l), new Vector3(w, 0f, -l), new Vector3(w, h, -t), new Vector3(-w, h, -t), ahead);       // faces us
        Part(new Vector3(w, 0f, l), new Vector3(-w, 0f, l), new Vector3(-w, h, t), new Vector3(w, h, t), back);
        Part(new Vector3(-w, h, -t), new Vector3(w, h, -t), new Vector3(w, h, t), new Vector3(-w, h, t), White);
        kit.Tri(0, new Vector3(-w, 0f, l), new Vector3(-w, 0f, -l), new Vector3(-w, h, 0f)); kit.SetLastColour(White, 3);
        kit.Tri(0, new Vector3(w, 0f, -l), new Vector3(w, 0f, l), new Vector3(w, h, 0f)); kit.SetLastColour(White, 3);
    }

    void Block(Vector3 c, Vector3 size, Color32 colour) { kit.Box(0, c, Quaternion.identity, size); kit.SetLastColour(colour, 24); }

    void Guide(Vector3 foot, Quaternion way, int side)
    {
        float lean = (Hash(foot.x, foot.z) - 0.5f) * 9f;                 // knocked about over the years
        kit.m = Matrix4x4.TRS(foot - anchor, way * Quaternion.Euler(lean * 0.4f, 0f, lean), Vector3.one);
        Block(new Vector3(0f, 0.18f, 0f), new Vector3(0.115f, 0.56f, 0.075f), White);
        Block(new Vector3(0f, 0.58f, 0f), new Vector3(0.116f, 0.24f, 0.076f), Black);
        Block(new Vector3(0f, 0.76f, 0f), new Vector3(0.115f, 0.12f, 0.075f), White);
        // the reflector in the black band: white at our left, red at our right, the other way round for those coming back
        var near = side < 0 ? Clear : Red; var far = side < 0 ? Red : Clear;
        const float a = 0.034f, y0 = 0.50f, y1 = 0.66f;
        Part(new Vector3(-a, y0, -0.041f), new Vector3(a, y0, -0.041f), new Vector3(a, y1, -0.041f), new Vector3(-a, y1, -0.041f), near);
        Part(new Vector3(a, y0, 0.041f), new Vector3(-a, y0, 0.041f), new Vector3(-a, y1, 0.041f), new Vector3(a, y1, 0.041f), far);
    }

    void Cover(Vector3 p, Quaternion way, float turn, float bank)
    {
        kit.m = Matrix4x4.TRS(p - anchor, way * Quaternion.Euler(0f, 0f, Mathf.Atan(bank) * Mathf.Rad2Deg) * Quaternion.Euler(0f, turn, 0f), Vector3.one);
        const int n = 14; const float r = 0.31f, rim = 0.37f, y = 0.012f;
        for (int k = 0; k < n; k++)
        {
            float a = k * Mathf.PI * 2f / n, b = (k + 1) * Mathf.PI * 2f / n;
            var ua = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); var ub = new Vector3(Mathf.Sin(b), 0f, Mathf.Cos(b));
            kit.Tri(0, Vector3.up * y, ub * r + Vector3.up * y, ua * r + Vector3.up * y); kit.SetLastColour(Iron, 3);
            Part(ua * rim + Vector3.up * 0.002f, ua * r + Vector3.up * (y + 0.006f), ub * r + Vector3.up * (y + 0.006f), ub * rim + Vector3.up * 0.002f, Rust);
        }
        for (int k = -2; k <= 2; k++)                                     // the cast ribs
        {
            float half = Mathf.Sqrt(r * r - k * k * 0.0121f) * 0.86f;
            Block(new Vector3(k * 0.11f, y + 0.003f, 0f), new Vector3(0.022f, 0.008f, 2f * half), Rust);
        }
    }

    // ------------------------------------------------------------------ stones and leaves

    Vector3 looseAt;

    void Loose(int level)
    {
        foreach (var l in at) l.Clear();
        fallen.Clear(); fallen.UseColours(); fallen.m = Matrix4x4.identity;
        looseAt = anchor;
        var ws = director.World; var g = ws.Geo; var spec = ws.spec;
        float s0 = director.S, ahead = level > 1 ? 46f : 34f, step = level > 1 ? 0.45f : 0.8f;
        for (float s = Mathf.Floor((s0 - 8f) / step) * step; s < s0 + ahead; s += step)
        {
            if (s < 25f || s > g.Length - 25f || spec.InTunnel(s, 3f) || spec.RoundaboutAt(s, 6f) >= 0) continue;
            bool bridge = spec.BridgeAt(s, 3f) != null, city = spec.InCity(s);
            int i = g.Index(s);
            for (int side = -1; side <= 1; side += 2)
            {
                float h = Hash(s, side * 3.7f), h2 = Hash(s * 1.71f, side * 5.3f), h3 = Hash(s * 0.63f, side * 8.9f);
                float paved = ws.Field.PavedHalf(i, side);
                if (!bridge && !city && h < 0.85f)
                {
                    // most lie just off the edge, some rolled onto the shoulder; many small, few big
                    float off = side * (paved + Mathf.Lerp(-0.45f, 1.5f, h2 * h2 * 0.75f + h3 * 0.25f)), size = 0.022f + 0.085f * Mathf.Pow(h3, 3f);
                    if (h2 > 0.93f) size *= 1.9f;
                    var p = Foot(ws, i, off) + g.Tangent(i) * ((h - 0.4f) * step);
                    p.y += size * 0.22f;
                    at[(int)(h * 1000f) % stones.Length].Add(Matrix4x4.TRS(p, Quaternion.Euler(h2 * 40f - 20f, h3 * 360f, h * 40f - 20f), new Vector3(1f + 0.5f * h2, 0.62f + 0.3f * h, 1f) * size));
                }
                if (leaf == null) continue;
                int zone = spec.Zone(s, side);
                float leafy = zone == 2 ? 0.9f : zone == 3 ? 0.5f : zone == 4 || city ? 0.16f : 0.22f;
                if (Hash(s * 2.9f, side * 1.3f) > leafy) continue;
                float lo = side * Mathf.Lerp(paved + 0.5f, g.carriage[i] - 1.1f, Mathf.Pow(Hash(s * 4.1f, side * 6.1f), 1.7f));
                Leaf(Foot(ws, i, lo) + g.Tangent(i) * ((h2 - 0.5f) * step) - anchor, 0.075f + 0.085f * h3, h2 * 360f, Mathf.FloorToInt(h3 * 97f) & 3, h);
            }
        }
        if (litter == null) { litter = new Mesh { name = "FallenLeaves" }; litter.MarkDynamic(); }
        Fill(litter, fallen);
    }

    void Leaf(Vector3 p, float size, float turn, int cell, float h)
    {
        var way = Quaternion.Euler((h - 0.5f) * 26f, turn, 0f);
        Vector3 x = way * Vector3.right * size, z = way * Vector3.forward * size, up = Vector3.up * (0.012f + size * 0.12f);
        var uv = new Vector2((cell & 1) * 0.5f, (cell >> 1) * 0.5f);
        fallen.Quad(0, p - x - z + up, p + x - z + up, p + x + z + up, p - x + z + up, uv, uv + new Vector2(0.5f, 0.5f));
        byte b = (byte)(170 + 85 * h);
        fallen.SetLastColour(new Color32(b, b, b, 255), 4);
    }

    /// <summary>The kit's shape put into a mesh that is used again and again (no new mesh every ten metres).</summary>
    static void Fill(Mesh m, MeshKit k)
    {
        m.Clear();
        if (k.Count == 0) return;
        m.SetVertices(k.v); m.SetUVs(0, k.uv); m.SetColors(k.col);
        m.SetTriangles(k.tris[0], 0, false);
        m.RecalculateNormals();
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 320f);
    }

    /// <summary>A stone about 1 m across (scaled down when placed): a cube's corners and middles pushed about.</summary>
    static Mesh Stone(int seed)
    {
        var r = new System.Random(71 + seed * 13);
        float J() => 0.78f + 0.4f * (float)r.NextDouble();
        // an octahedron cut once more: 18 points, 32 faces
        var corner = new[] { Vector3.up * 0.42f * J(), Vector3.right * 0.5f * J(), Vector3.forward * 0.5f * J(), Vector3.left * 0.5f * J(), Vector3.back * 0.5f * J(), Vector3.down * 0.36f * J() };
        var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
        var mids = new Dictionary<int, Vector3>();
        Vector3 Mid(int a, int b)
        {
            int key = Mathf.Min(a, b) * 8 + Mathf.Max(a, b);
            if (!mids.TryGetValue(key, out var m)) { m = (corner[a] + corner[b]) * 0.5f; m = m.normalized * (m.magnitude * (1.16f + 0.22f * (float)r.NextDouble())); mids[key] = m; }
            return m;
        }
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
            int k = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(k); t.Add(k + 1); t.Add(k + 2);
            // each face shows its own piece of the gravel photo, small enough to be a stone's own grain
            var o = new Vector2((float)r.NextDouble(), (float)r.NextDouble());
            uv.Add(o); uv.Add(o + new Vector2(0.05f, 0f)); uv.Add(o + new Vector2(0.02f, 0.05f));
        }
        for (int k = 0; k < 4; k++)
        {
            int a = 1 + k, b = 1 + (k + 1) % 4;
            foreach (int pole in new[] { 0, 5 })
            {
                Vector3 pa = Mid(pole, a), pb = Mid(pole, b), ab = Mid(a, b);
                Face(corner[pole], pa, pb); Face(pa, corner[a], ab); Face(pb, ab, corner[b]); Face(pa, ab, pb);
            }
        }
        var m = new Mesh { name = "Stone" + seed };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        m.UploadMeshData(true);
        return m;
    }
}
