using UnityEngine;

/// <summary>
/// The ground beside the road as a function of position, the same every time (so tiles built and dropped and built again
/// match, and so the editor builders and the game agree): gentle fields near the road rising to low hills further out,
/// flat cities, the real valley and hillside of a ghat (SRTM samples across the road), river valleys under the bridges,
/// embankments and cuttings blending the land into the road at a 1:1.8 slope, flattened pads for stands and stops.
/// Also classifies the surface (dry grass, green crop, soil, forest floor or rock) and the farm parcels.
/// </summary>
public class TerrainField
{
    public readonly RoadGeo g;
    public readonly WorldSpec spec;
    readonly float sa, sb;
    readonly bool ghatRocks;

    struct River
    {
        public Vector2 o, along, across; public float bed, halfW, depth, waterY, inner, bank; public bool water;
        public bool line; public int l0, l1; public Vector4 box;      // a town river along its real course (spec.waterLine[l0..l1])
    }
    readonly float[] wcum;                                            // distance along spec.waterLine within each run
    /// <summary>Heights without the river valleys (CityBuilder lays the town's streets with it: a street crossing the river's
    /// channel keeps the ground's level and bridges it, instead of diving down to the water).</summary>
    public static bool IgnoreRivers;
    readonly River[] rivers;
    struct Crossing { public Vector2 o, dir; public float y, halfW, halfL; }
    readonly Crossing[] crossings;
    readonly BridgeSpec[] overs;          // road over-bridges carrying our road (retaining-wall ramps, service roads at grade)

    public TerrainField(RoadGeo geo, WorldSpec spec)
    {
        g = geo; this.spec = spec;
        sa = (spec.seed % 97) * 3.17f + 11.3f; sb = (spec.seed % 89) * 2.71f + 7.1f;
        ghatRocks = spec.ghatFrom >= 0f;
        var rl = new System.Collections.Generic.List<River>();
        var cl = new System.Collections.Generic.List<Crossing>();
        foreach (var b in spec.bridges)
        {
            int ic = g.Index(b.Centre);
            var o = new Vector2(g.pts[ic].x, g.pts[ic].z);
            var t = g.Tangent(ic); var r = g.right[ic];
            if (b.Water)
            {
                float depth = b.kind == "river" ? 9.5f : b.kind == "canal" ? 5.5f : 4.5f;
                float deck = Mathf.Min(g.pts[g.Index(b.s0)].y, g.pts[g.Index(b.s1)].y);
                // in a town the river runs in a narrow walled channel (the Nag in Nagpur): 16 m either side at most, steep banks
                bool urban = spec.CityFactor(b.Centre) < 0.5f;
                float hw = Mathf.Max(8f, (b.s1 - b.s0) * 0.5f);
                rl.Add(new River
                {
                    o = o, along = new Vector2(t.x, t.z), across = new Vector2(r.x, r.z), depth = depth,
                    halfW = urban ? Mathf.Min(hw, 16f) : hw, bed = deck - depth, water = b.kind != "nala" || b.s1 - b.s0 > 25f,
                    waterY = deck - depth + (b.kind == "river" ? 3.2f : 1.6f), inner = urban ? 0.8f : 0.5f, bank = urban ? 5f : 16f,
                });
            }
            else if (b.Over || b.Mid || b.kind == "rail_over" || b.kind == "level_crossing")
            {
                cl.Add(new Crossing { o = o, dir = new Vector2(r.x, r.z), y = g.Ground(ic) - 0.25f, halfW = b.kind == "road" ? 8f : 6f, halfL = 160f });
            }
        }
        rivers = rl.ToArray();
        // a town's river runs along its real course (spec.waterLine), not straight across the road
        var W = spec.waterLine ?? new Vector2[0];
        wcum = new float[W.Length];
        for (int k = 0; spec.waterRuns != null && k < spec.waterRuns.Length; k++)
            for (int i = spec.waterRuns[k] + 1; i < spec.WaterRunEnd(k); i++) wcum[i] = wcum[i - 1] + (W[i] - W[i - 1]).magnitude;
        for (int k = 0; k < rivers.Length; k++)
        {
            var rv = rivers[k];
            int run = rv.inner < 0.6f ? -1 : spec.WaterRunNear(rv.o, 80f);  // urban rivers only (inner 0.8)
            if (run < 0) continue;
            rv.line = true; rv.l0 = spec.waterRuns[run]; rv.l1 = spec.WaterRunEnd(run) - 1;
            float pad = rv.halfW + rv.bank + 4f;
            var box = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int i = rv.l0; i <= rv.l1; i++)
                box = new Vector4(Mathf.Min(box.x, W[i].x - pad), Mathf.Min(box.y, W[i].y - pad), Mathf.Max(box.z, W[i].x + pad), Mathf.Max(box.w, W[i].y + pad));
            rv.box = box;
            rivers[k] = rv;
        }
        crossings = cl.ToArray();
        overs = System.Array.FindAll(spec.bridges, b => b.Over);
        BuildIndex();
    }

    // ------------------------------------------------------------------ spatial index of the builders' pads and clear areas

    const float IndexCell = 64f;
    readonly System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> flatIndex = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
    readonly System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> clearIndex = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
    readonly System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> bedIndex = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
    public const float BedDepth = 0.25f;

    /// <summary>
    /// How far the terrain mesh is let down at (x, z) under a city street: the full depth under the street and its verge,
    /// less over the next 3 m (a shallow drain along it). Only the terrain tiles use it: everything placed on the ground,
    /// the streets themselves included, stands on Height, so a street always lies clear of the land around it.
    /// </summary>
    public float StreetBed(float x, float z)
    {
        if (spec.beds == null || spec.beds.Length == 0) return 0f;
        float best = 0f;
        foreach (int k in Near(bedIndex, x, z))
        {
            var r = spec.beds[k];
            if (InRect(x, z, r.origin, r.yaw, r.rect, 0f)) return BedDepth;
            if (InRect(x, z, r.origin, r.yaw, r.rect, 1.5f)) best = Mathf.Max(best, BedDepth * 0.6f);
            else if (InRect(x, z, r.origin, r.yaw, r.rect, 3f)) best = Mathf.Max(best, BedDepth * 0.25f);
        }
        return best;
    }
    static readonly System.Collections.Generic.List<int> None = new System.Collections.Generic.List<int>();
    static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

    static void Bounds(Vector3 origin, float yaw, Rect r, float grow, out Vector2 min, out Vector2 max)
    {
        float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
        min = new Vector2(float.MaxValue, float.MaxValue); max = new Vector2(float.MinValue, float.MinValue);
        foreach (var lx in new[] { r.xMin - grow, r.xMax + grow })
            foreach (var lz in new[] { r.yMin - grow, r.yMax + grow })
            {
                // local (x, z) to world: inverse of the rotation used in InRect
                float wx = lx * cy + lz * sy + origin.x, wz = -lx * sy + lz * cy + origin.z;
                min = Vector2.Min(min, new Vector2(wx, wz)); max = Vector2.Max(max, new Vector2(wx, wz));
            }
    }

    static void Insert(System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> index, Vector2 min, Vector2 max, int item)
    {
        for (int x = Mathf.FloorToInt(min.x / IndexCell); x <= Mathf.FloorToInt(max.x / IndexCell); x++)
            for (int z = Mathf.FloorToInt(min.y / IndexCell); z <= Mathf.FloorToInt(max.y / IndexCell); z++)
            {
                long k = CellKey(x, z);
                if (!index.TryGetValue(k, out var l)) index[k] = l = new System.Collections.Generic.List<int>();
                l.Add(item);
            }
    }

    void BuildIndex()
    {
        flatIndex.Clear(); clearIndex.Clear(); bedIndex.Clear();
        if (spec.beds != null) for (int i = 0; i < spec.beds.Length; i++) { var c = spec.beds[i]; Bounds(c.origin, c.yaw, c.rect, 3.5f, out var a, out var b); Insert(bedIndex, a, b, i); }
        for (int i = 0; i < spec.flats.Length; i++) { var f = spec.flats[i]; Bounds(f.origin, f.yaw, f.rect, f.blend + 2f, out var a, out var b); Insert(flatIndex, a, b, i); }
        for (int i = 0; i < spec.clears.Length; i++) { var c = spec.clears[i]; Bounds(c.origin, c.yaw, c.rect, 0.5f, out var a, out var b); Insert(clearIndex, a, b, i); }
    }

    System.Collections.Generic.List<int> Near(System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> index, float x, float z)
        => index.TryGetValue(CellKey(Mathf.FloorToInt(x / IndexCell), Mathf.FloorToInt(z / IndexCell)), out var l) ? l : None;

    /// <summary>How much (x, z) lies in a river valley under one of our bridges (0 dry land, 1 the river bed), as Height
    /// shapes it: the city builders keep buildings and plots out of it (they stood in the water).</summary>
    public float RiverMask(float x, float z)
    {
        var p = new Vector2(x, z);
        float m = 0f;
        for (int k = 0; k < rivers.Length; k++)
        {
            var rv = rivers[k];
            if (!RiverAt(rv, p, out float v, out float reach)) continue;
            m = Mathf.Max(m, (1f - SmoothStep(rv.halfW * rv.inner, rv.halfW + rv.bank, Mathf.Abs(v))) * reach);
        }
        return m;
    }

    /// <summary>Where p lies against a river: v its distance across the river from the river's course (signed for the
    /// straight valleys, unsigned along a town's real course), reach how much of the valley is there (fading at its ends).</summary>
    bool RiverAt(in River rv, Vector2 p, out float v, out float reach)
    {
        v = 0f; reach = 0f;
        if (rv.line)
        {
            if (p.x < rv.box.x || p.y < rv.box.y || p.x > rv.box.z || p.y > rv.box.w) return false;
            var W = spec.waterLine;
            float best = float.MaxValue, along = 0f;
            for (int i = rv.l0; i < rv.l1; i++)
            {
                Vector2 a = W[i], ab = W[i + 1] - a;
                float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / L2) : 0f;
                float d2 = (p - a - ab * t).sqrMagnitude;
                if (d2 < best) { best = d2; along = wcum[i] + (wcum[i + 1] - wcum[i]) * t; }
            }
            v = Mathf.Sqrt(best);
            reach = SmoothStep(0f, 140f, Mathf.Min(along - wcum[rv.l0], wcum[rv.l1] - along));
            return reach > 0f && v < rv.halfW + rv.bank + 2f;
        }
        var d = p - rv.o;
        float u = Vector2.Dot(d, rv.across);
        if (Mathf.Abs(u) > 700f) return false;
        v = Vector2.Dot(d, rv.along) - 16f * Mathf.Sin(u / 85f) * SmoothStep(20f, 120f, Mathf.Abs(u));
        reach = 1f - SmoothStep(550f, 700f, Mathf.Abs(u));
        return true;
    }

    public int RiverCount => rivers.Length;
    public float RiverWaterY(int i) => rivers[i].waterY;

    /// <summary>From the river's middle to where its bank rises out of the water (metres): the bank is a SmoothStep from the
    /// bed up to the land (Height), this is that curve turned round.</summary>
    public float RiverShore(int i)
    {
        var rv = rivers[i];
        float share = Mathf.Clamp01((rv.waterY - rv.bed) / Mathf.Max(0.1f, rv.depth));
        return Mathf.Lerp(rv.halfW * rv.inner, rv.halfW + rv.bank, 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * share) / 3f));
    }

    static float SmoothStep(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    // ------------------------------------------------------------------ nearest road point

    /// <summary>Exact nearest centre-line point near a guess (local search), with distance and signed lateral (+ right).</summary>
    public void Refine(float x, float z, int guess, out int idx, out float dist, out float lat)
    {
        int best = guess; float bd = float.MaxValue;
        int lo = Mathf.Max(0, guess - 48), hi = Mathf.Min(g.N - 1, guess + 48);
        for (int i = lo; i <= hi; i += 4)
        {
            float dx = g.pts[i].x - x, dz = g.pts[i].z - z, d = dx * dx + dz * dz;
            if (d < bd) { bd = d; best = i; }
        }
        lo = Mathf.Max(0, best - 4); hi = Mathf.Min(g.N - 1, best + 4);
        for (int i = lo; i <= hi; i++)
        {
            float dx = g.pts[i].x - x, dz = g.pts[i].z - z, d = dx * dx + dz * dz;
            if (d < bd) { bd = d; best = i; }
        }
        idx = best;
        var p = g.pts[best]; var r = g.right[best];
        float ox = x - p.x, oz = z - p.z;
        lat = ox * r.x + oz * r.z;
        dist = Mathf.Sqrt(bd);
    }

    // ------------------------------------------------------------------ the land's level between stretches of road

    /// <summary>
    /// The level the land is built from at (x, z), away from the road. Where the route bends back on itself (a town route
    /// round a block, a loop) the land in the bend lies about as far from two stretches, each with its own ground level;
    /// taken from the nearest point alone it stepped from one level to the other along the line half-way between them (a
    /// 6 m cliff in Nagpur, the streets on it an earth ramp). Here every stretch nearly as near as the nearest one counts,
    /// weighted down the further it lies beyond the nearest, so the land rises smoothly across the gap. Cached on a 32 m
    /// grid and interpolated between: it changes slowly, and a terrain tile asks it 16 641 times.
    /// </summary>
    public float BaseLevel(float x, float z)
    {
        float gx = x / LevelCell, gz = z / LevelCell;
        int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
        float fx = gx - ix, fz = gz - iz;
        float a = NodeLevel(ix, iz), b = NodeLevel(ix + 1, iz), c = NodeLevel(ix, iz + 1), d = NodeLevel(ix + 1, iz + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    const float LevelCell = 32f;
    const int LevelChunk = 16;
    readonly System.Collections.Generic.Dictionary<long, float> levelCache = new System.Collections.Generic.Dictionary<long, float>();
    Vector3[] levelChunks;               // per run of LevelChunk road points: centre x, centre z, radius
    readonly System.Collections.Generic.List<int> levelMins = new System.Collections.Generic.List<int>();
    readonly System.Collections.Generic.List<float> levelDist = new System.Collections.Generic.List<float>();

    float NodeLevel(int ix, int iz)
    {
        long key = CellKey(ix, iz);
        if (levelCache.TryGetValue(key, out float v)) return v;
        if (levelCache.Count > 250000) levelCache.Clear();
        float px = ix * LevelCell, pz = iz * LevelCell;
        int n = g.N;
        if (levelChunks == null)
        {
            levelChunks = new Vector3[(n + LevelChunk - 1) / LevelChunk];
            for (int c = 0; c < levelChunks.Length; c++)
            {
                int i0 = c * LevelChunk, i1 = Mathf.Min(n - 1, i0 + LevelChunk);
                float cx = 0.5f * (g.pts[i0].x + g.pts[i1].x), cz = 0.5f * (g.pts[i0].z + g.pts[i1].z), r = 0f;
                for (int i = i0; i <= i1; i++) r = Mathf.Max(r, new Vector2(g.pts[i].x - cx, g.pts[i].z - cz).magnitude);
                levelChunks[c] = new Vector3(cx, cz, r);
            }
        }
        // the nearest stretch is no further than the nearest chunk's far side; a stretch counts out to the nearest one's
        // distance plus the blend width, so only the chunks that can reach that far are searched
        float ub = float.MaxValue;
        foreach (var ch in levelChunks) ub = Mathf.Min(ub, new Vector2(px - ch.x, pz - ch.y).magnitude + ch.z);
        float cut = ub + BlendWidth(ub) + 4f, cut2 = cut * cut;
        levelMins.Clear(); levelDist.Clear();
        float D2(int i) { float dx = g.pts[i].x - px, dz = g.pts[i].z - pz; return dx * dx + dz * dz; }
        for (int c = 0; c < levelChunks.Length; c++)
        {
            var ch = levelChunks[c];
            if (new Vector2(px - ch.x, pz - ch.y).magnitude - ch.z > cut) continue;
            int i0 = c * LevelChunk, i1 = Mathf.Min(n - 1, i0 + LevelChunk - 1);
            for (int i = i0; i <= i1; i++)
            {
                // a stretch's nearest point: nearer than both neighbours (the route's two ends count as well)
                float di = D2(i);
                if (di > cut2) continue;
                if (i > 0 && D2(i - 1) < di) continue;
                if (i < n - 1 && D2(i + 1) <= di) continue;
                float dd = Mathf.Sqrt(di);
                // one stretch, one nearest point: a wiggle in the line within 30 m of road gives no second one
                int same = -1;
                for (int k = 0; k < levelMins.Count; k++) if (Mathf.Abs(g.cum[levelMins[k]] - g.cum[i]) < 30f) { same = k; break; }
                if (same >= 0) { if (dd < levelDist[same]) { levelMins[same] = i; levelDist[same] = dd; } continue; }
                levelMins.Add(i); levelDist.Add(dd);
            }
        }
        if (levelMins.Count == 0) { levelCache[key] = v = g.Ground(0); return v; }
        float dmin = float.MaxValue;
        for (int k = 0; k < levelDist.Count; k++) dmin = Mathf.Min(dmin, levelDist[k]);
        float bw = BlendWidth(dmin), wsum = 0f, acc = 0f;
        for (int k = 0; k < levelMins.Count; k++)
        {
            float w = 1f - SmoothStep(0f, bw, levelDist[k] - dmin);
            if (w <= 0f) continue;
            wsum += w; acc += w * g.Ground(levelMins[k]);
        }
        levelCache[key] = v = acc / wsum;
        return v;
    }

    /// <summary>How much further than the nearest stretch another may lie and still count: 80 % of the distance (by the road
    /// only the road the land meets counts), at most 220 m (a 6 m step spread over ~200 m is a 1 in 30 rise).</summary>
    static float BlendWidth(float nearest) => Mathf.Clamp(0.8f * nearest, 12f, 220f);

    // ------------------------------------------------------------------ height

    /// <summary>Ground height at (x, z), given the nearest road point (index, distance, signed lateral).</summary>
    public float Height(float x, float z, int idx, float dist, float lat)
    {
        float s = g.cum[idx];
        // the level of the land: the nearest road point's ground by the road, the stretches' blend further out (BaseLevel)
        float roadGround = dist <= 12f ? g.Ground(idx) : Mathf.Lerp(g.Ground(idx), BaseLevel(x, z), SmoothStep(12f, 40f, dist));
        float city = 1f - spec.CityFactor(s);
        float far = SmoothStep(35f, 420f, dist);
        float n1 = Mathf.PerlinNoise(x * 0.0032f + sa, z * 0.0032f + sb);
        float n2 = Mathf.PerlinNoise(x * 0.012f + sb, z * 0.012f + sa);
        float n3 = Mathf.PerlinNoise(x * 0.05f + 3.3f, z * 0.05f + 1.7f);
        float relief = (n1 - 0.42f) * 17f * far + (n2 - 0.5f) * 2.6f * SmoothStep(14f, 110f, dist) + (n3 - 0.5f) * 0.5f;
        float h = roadGround - 0.4f + relief * (1f - 0.85f * city);

        // ghat: the real hillside above and valley below the road
        if (spec.ghatS != null && spec.ghatS.Length > 1 && spec.ghatFrom >= 0f)
        {
            float gw = SmoothStep(spec.ghatS[0], spec.ghatS[0] + 500f, s) * (1f - SmoothStep(spec.ghatS[spec.ghatS.Length - 1] - 300f, spec.ghatS[spec.ghatS.Length - 1], s));
            if (gw > 0f)
            {
                float rel = GhatRel(s, lat, g.outer[idx]);
                float ridge = (Mathf.PerlinNoise(x * 0.008f + sa, z * 0.008f + sb) - 0.5f) * 14f * SmoothStep(60f, 300f, dist);
                h = Mathf.Lerp(h, roadGround - 0.4f + rel + ridge, gw);
            }
        }

        // river valleys under the bridges
        var p = new Vector2(x, z);
        float riverMask = 0f;
        for (int k = 0; k < (IgnoreRivers ? 0 : rivers.Length); k++)
        {
            var rv = rivers[k];
            if (!RiverAt(rv, p, out float v, out float reach)) continue;
            float mask = (1f - SmoothStep(rv.halfW * rv.inner, rv.halfW + rv.bank, Mathf.Abs(v))) * reach;
            if (mask <= 0f) continue;
            float bed = rv.bed + (Mathf.PerlinNoise(x * 0.05f, z * 0.05f) - 0.5f) * 0.8f;
            h = Mathf.Lerp(h, bed, mask);
            riverMask = Mathf.Max(riverMask, mask);
        }
        // the road or railway passing under an over-bridge
        for (int k = 0; k < crossings.Length; k++)
        {
            var c = crossings[k];
            var d = p - c.o;
            float along = Vector2.Dot(d, c.dir), across = Mathf.Abs(d.x * c.dir.y - d.y * c.dir.x);
            if (Mathf.Abs(along) > c.halfL + 20f) continue;
            float w = (1f - SmoothStep(c.halfW, c.halfW + 10f, across)) * (1f - SmoothStep(c.halfL, c.halfL + 20f, Mathf.Abs(along)));
            h = Mathf.Lerp(h, c.y, w);
        }

        // tunnels: the hill the bores go through stands over the road (no cutting down to it inside the bore)
        float tunNoCut = 0f;
        if (spec.tunnels != null && spec.tunnels.Length > 0) h = TunnelGround(h, s, idx, dist, x, z, out tunNoCut);

        // embankment or cutting into the road (not under a bridge deck), measured from the paved edge: the shoulder plus a
        // stop's lay-by or a U-turn widening, so the land never rises over the lay-by's asphalt
        float o = PavedHalf(idx, lat);
        float deck = DeckFactor(s);
        float edgeY = g.pts[idx].y + g.bank[idx] * Mathf.Clamp(lat, -g.outer[idx], g.outer[idx]) - 0.28f;
        float delta = edgeY - h;
        float blendW = Mathf.Clamp(5f + 1.8f * Mathf.Abs(delta), 6f, 48f);
        float wr = (1f - SmoothStep(o + 4.2f, o + 4.2f + blendW, dist)) * (1f - deck) * (1f - riverMask * 0.85f) * (1f - tunNoCut);
        // over-bridge ramps stand on vertical retaining walls (reinforced-earth panels), not on an earth fill: beside a raised
        // ramp the land stays at its own level, and town flyovers have a service road at grade on each side
        float wall = RampWall(s, idx);
        if (wall > 0f) wr *= 1f - wall;
        h = Mathf.Lerp(h, edgeY, wr);
        float svc = ServiceBand(s, idx, dist);
        if (svc > 0f) h = Mathf.Lerp(h, roadGround - 0.06f, svc);

        // pads the builders flattened (stands, stops, side streets)
        var flats = spec.flats;
        foreach (int k in Near(flatIndex, x, z))
        {
            var f = flats[k];
            float dx0 = x - f.origin.x, dz0 = z - f.origin.z;
            float cy = Mathf.Cos(f.yaw * Mathf.Deg2Rad), sy = Mathf.Sin(f.yaw * Mathf.Deg2Rad);
            float lx = dx0 * cy - dz0 * sy, lz = dx0 * sy + dz0 * cy;
            float ox = Mathf.Max(f.rect.xMin - lx, 0f, lx - f.rect.xMax), oz = Mathf.Max(f.rect.yMin - lz, 0f, lz - f.rect.yMax);
            float od = Mathf.Sqrt(ox * ox + oz * oz);
            if (od >= f.blend) continue;
            h = Mathf.Lerp(h, f.baseY + f.slope * lz, 1f - SmoothStep(0f, f.blend, od));
        }
        return h;
    }

    /// <summary>Half width of a tunnel's footprint across the road: both bores with their walkways and lining.</summary>
    public float TunnelHalf(int idx) => g.outer[idx] + 2.4f;
    /// <summary>Height of the bores' crown above the road (CorridorBuilder builds the lining up to it).</summary>
    public const float TunnelCrown = 7.6f;

    /// <summary>
    /// The hill over and around a tunnel: 14 m over the portal faces rising into the hillside (to 70 m), falling away over
    /// half a kilometre across the road and over 260 m beyond the portals (the slope the portals are cut into); over the
    /// bores the ground never comes lower than 3 m above their crown. noCut: 1 where the land is not cut down to the road
    /// (inside the bore; outside it the approach cutting's side slopes steepen into the portal face over the last 18 m,
    /// while the road itself stays open right up to the portal).
    /// </summary>
    float TunnelGround(float h, float s, int idx, float dist, float x, float z, out float noCut)
    {
        noCut = 0f;
        foreach (var t in spec.tunnels)
        {
            if (s < t.s0 - 300f || s > t.s1 + 300f) continue;
            float into = Mathf.Min(s - t.s0, t.s1 - s);        // > 0 inside the bore, < 0 before / after it
            float roadY = g.pts[idx].y;
            float cover = into >= 0f ? 14f + Mathf.Min(into * 0.45f, 56f) : 14f * (1f - SmoothStep(0f, 260f, -into));
            float ridge = (Mathf.PerlinNoise(x * 0.009f + sa, z * 0.009f + sb) - 0.5f) * 18f * SmoothStep(40f, 220f, dist);
            float hill = roadY + cover * (1f - SmoothStep(90f, 560f, dist)) + ridge * SmoothStep(-120f, 0f, into);
            h = Mathf.Max(h, hill);
            float half = TunnelHalf(idx);
            if (dist < half + 3f) noCut = Mathf.Max(noCut, into >= 0f ? 1f : 0f);
            else noCut = Mathf.Max(noCut, SmoothStep(-18f, -2f, into));
            if (into >= 0f) h = Mathf.Max(h, Mathf.Lerp(h, roadY + TunnelCrown + 3f, 1f - SmoothStep(half + 2f, half + 14f, dist)));
        }
        return h;
    }

    /// <summary>A terrain hole here: the cells over the road at a tunnel's portal (the land jumps from the cutting floor to
    /// over the bore's crown there, and its slanted cells would close the portal).</summary>
    public bool TunnelHole(int idx, float dist)
    {
        if (spec.tunnels == null || spec.tunnels.Length == 0) return false;
        float s = g.cum[idx];
        foreach (var t in spec.tunnels)
            if ((Mathf.Abs(s - t.s0) < 7f || Mathf.Abs(s - t.s1) < 7f) && dist < TunnelHalf(idx) + 4.5f) return true;
        return false;
    }

    /// <summary>1 where our road is raised on a ramp between retaining walls (more than about a metre above the ground line).</summary>
    public float RampWall(float s, int idx)
    {
        if (overs.Length == 0) return 0f;
        bool near = false;
        foreach (var b in overs) if (s > b.s0 - WorldSpec.OverRamp - 5f && s < b.s1 + WorldSpec.OverRamp + 5f) { near = true; break; }
        if (!near) return 0f;
        return SmoothStep(0.5f, 1.3f, g.pts[idx].y - g.Ground(idx));
    }

    /// <summary>The service road at grade beside a town over-bridge (kind road): 1 on its strip, blending out 8 m beyond.</summary>
    public float ServiceBand(float s, int idx, float dist)
    {
        foreach (var b in overs)
        {
            float ext = WorldSpec.OverRamp + FlyoverBuilder.SlipLength;
            if (b.kind != "road" || s < b.s0 - ext || s > b.s1 + ext) continue;
            float o = g.outer[idx];
            float inner = o + WorldSpec.ServiceOffset - 1.5f, outer = o + WorldSpec.ServiceOffset + WorldSpec.ServiceWidth + 2f;
            float across = dist < inner ? SmoothStep(o + 0.2f, inner, dist) : 1f - SmoothStep(outer, outer + 8f, dist);
            float along = Mathf.Min(SmoothStep(b.s0 - ext, b.s0 - ext + 25f, s), 1f - SmoothStep(b.s1 + ext - 25f, b.s1 + ext, s));
            return Mathf.Clamp01(across) * along;
        }
        return 0f;
    }

    /// <summary>1 under a bridge deck (no embankment there), 0 elsewhere, with short abutment transitions.</summary>
    public float DeckFactor(float s)
    {
        float f = 0f;
        foreach (var b in spec.bridges)
        {
            if (!(b.Water || b.Over)) continue;
            if (s < b.s0 - 4f || s > b.s1 + 4f) continue;
            f = Mathf.Max(f, Mathf.Min(SmoothStep(b.s0 - 1f, b.s0 + 5f, s), 1f - SmoothStep(b.s1 - 5f, b.s1 + 1f, s)));
        }
        return f;
    }

    float GhatRel(float s, float lat, float outer)
    {
        var S = spec.ghatS; var R = spec.ghatRel;
        int lo = 0, hi = S.Length - 1;
        if (s <= S[0]) hi = 0; else if (s >= S[hi]) lo = hi;
        else while (hi - lo > 1) { int m = (lo + hi) / 2; if (S[m] <= s) lo = m; else hi = m; }
        float t = hi == lo ? 0f : Mathf.InverseLerp(S[lo], S[hi], s);
        float a = AcrossRel(R, lo, lat, outer), b = AcrossRel(R, hi, lat, outer);
        return Mathf.Lerp(a, b, t);
    }

    static float AcrossRel(float[] R, int row, float lat, float outer)
    {
        var off = WorldSpec.GhatOffsets;
        int b = row * 6;
        if (Mathf.Abs(lat) <= outer + 2f) return 0f;
        if (lat < 0f)
        {
            float l = -lat;
            if (l <= 120f) return Mathf.Lerp(0f, R[b + 2], Mathf.InverseLerp(outer + 2f, 120f, l));
            if (l <= 250f) return Mathf.Lerp(R[b + 2], R[b + 1], Mathf.InverseLerp(120f, 250f, l));
            return Mathf.Lerp(R[b + 1], R[b + 0], Mathf.InverseLerp(250f, 500f, l));
        }
        if (lat <= 120f) return Mathf.Lerp(0f, R[b + 3], Mathf.InverseLerp(outer + 2f, 120f, lat));
        if (lat <= 250f) return Mathf.Lerp(R[b + 3], R[b + 4], Mathf.InverseLerp(120f, 250f, lat));
        return Mathf.Lerp(R[b + 4], R[b + 5], Mathf.InverseLerp(250f, 500f, lat));
    }

    // ------------------------------------------------------------------ surface

    public const int FarmGreen = 0, FarmPloughed = 1, FarmStubble = 2, FarmJowar = 3, FarmCane = 4;

    /// <summary>What lies here: 0 open, 1 farm, 2 forest, 3 orchard, 4 village, 5 water (OpenStreetMap where mapped, typical otherwise).</summary>
    public int ZoneAt(float s, float lat, float x, float z)
    {
        if (spec.InCity(s)) return 4;
        int zn = spec.Zone(s, lat < 0f ? -1 : 1);
        if (zn >= 0 && zn != 5) return zn;
        if (spec.ghatFrom >= 0f && s > spec.ghatFrom - 200f) return 2;
        if (spec.kind == "ghat") return Mathf.PerlinNoise(x * 0.002f + sa, z * 0.002f + sb) > 0.52f ? 2 : 1;
        float n = Mathf.PerlinNoise(x * 0.0016f + sb, z * 0.0016f + sa);
        return n > 0.66f ? 2 : n < 0.22f ? 0 : 1;            // Vidarbha: mostly cotton and soybean fields, scrub, plenty of forest patches
    }

    /// <summary>The farm parcel at a point (fields lie along the road): crop kind, and how close to a bund (0 inside .. 1 on it).</summary>
    public int Parcel(float s, float lat, out float bund)
    {
        float side = lat < 0f ? 1f : 2f;
        float al = Mathf.Abs(lat);
        float rowW = 46f + 18f * Hash(Mathf.Floor(s / 300f), side);
        float row = Mathf.Floor(al / rowW);
        float lenP = 55f + 40f * Hash(row, side * 7f);
        float col = Mathf.Floor((s + row * 31f) / lenP);
        float fu = Mathf.Repeat(al, rowW), fv = Mathf.Repeat(s + row * 31f, lenP);
        float e = Mathf.Min(Mathf.Min(fu, rowW - fu), Mathf.Min(fv, lenP - fv));
        bund = 1f - Mathf.Clamp01(e / 1.4f);
        float h = Hash(col * 1.37f + side, row * 2.91f + side * 5f);
        // December in Vidarbha: about a third of the plots green with rabi wheat and gram, the rest harvested cotton and
        // soybean (stubble), ploughed black soil, jowar and a little cane (58 % green had made the country a lawn)
        return h < 0.32f ? FarmGreen : h < 0.52f ? FarmPloughed : h < 0.78f ? FarmStubble : h < 0.92f ? FarmJowar : FarmCane;
    }

    public static float Hash(float a, float b) => Mathf.Abs(Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f) % 1f;

    /// <summary>Layer weights (dry grass, green, soil, forest floor or rock) at a point.</summary>
    public Vector4 Splat(float x, float z, int idx, float dist, float lat, float slope)
    {
        float s = g.cum[idx];
        float o = g.outer[idx];
        var w = Vector4.zero;
        int zone = ZoneAt(s, lat, x, z);
        float n = Mathf.PerlinNoise(x * 0.07f, z * 0.07f);
        // big patches, a few hundred metres across, drier or greener (a low field holding water, a dry upland): the same
        // mix everywhere had read as one lawn
        float patch = Mathf.PerlinNoise(x * 0.0035f + 17.3f, z * 0.0035f - 4.1f);
        float dryness = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, patch));
        switch (zone)
        {
            case 1:
            {
                int p = Parcel(s, lat, out float bund);
                // December: the rabi crops up and green (wheat, gram), a ploughed field greening at its edges, stubble and
                // fallow grassy; the bunds grassy
                Vector4 c = p == FarmGreen || p == FarmCane ? new Vector4(0f, 0.92f, 0.08f, 0f)
                          : p == FarmPloughed ? new Vector4(0.05f, 0.3f, 0.65f, 0f)
                          : p == FarmStubble ? new Vector4(0.4f, 0.4f, 0.2f, 0f) : new Vector4(0.42f, 0.5f, 0.08f, 0f);
                w = Vector4.Lerp(c, new Vector4(0.35f, 0.65f, 0f, 0f), bund);
                break;
            }
            case 2: w = new Vector4(0.15f + 0.25f * n, 0.1f, 0f, 0.75f - 0.25f * n); break;
            case 3: w = new Vector4(0.3f, 0.42f, 0.28f, 0f); break;
            // the town's open ground: dusty grass and trodden earth (bare soil all over had looked like ploughed fields)
            // (mostly grass now, a little trodden earth: the cracked dry soil had made the open ground of the cities look
            // like waste land between the buildings)
            // (layers: 0 dry cracked ground, 1 green grass, 2 black soil, 3 forest floor / rock)
            // (dusty now: trodden earth and dry grass with patchy green, not a lawn - user 2026-12-17)
            case 4: w = new Vector4(0.42f + 0.12f * n, 0.30f - 0.12f * n + 0.15f * (1f - dryness), 0.28f * (1f - n), 0f); break;
            // open land in winter: dry grass and scrub over the soil, a little green after the monsoon (the cracked mud
            // all over had read as sand)
            default: w = new Vector4(0.5f + 0.18f * n, 0.2f - 0.1f * n + 0.25f * (1f - dryness), 0.18f * (1f - n), 0.08f); break;
        }
        // the dry patches: the green gives way to dry grass and soil (towns and forest keep their own mix)
        if (zone == 0 || zone == 1) { float dry = 0.55f * dryness; w = new Vector4(w.x + w.y * dry * 0.7f, w.y * (1f - dry), w.z + w.y * dry * 0.3f, w.w); }
        // a thin murrum shoulder beside the road, grass growing into it (a 7 m band of bare red soil had lined every road)
        float verge = 1f - SmoothStep(o + 0.6f, o + 3.2f, dist);
        w = Vector4.Lerp(w, new Vector4(0.3f, 0.42f, 0.28f, 0f), verge);
        // steep cuttings and ghat slopes: bare rock (or soil on routes without rock)
        float steep = SmoothStep(0.55f, 0.9f, slope);
        if (steep > 0f) w = Vector4.Lerp(w, ghatRocks ? new Vector4(0f, 0f, 0.2f, 0.8f) : new Vector4(0.2f, 0f, 0.8f, 0f), steep);
        float sum = w.x + w.y + w.z + w.w;
        return sum > 0f ? w / sum : new Vector4(1f, 0f, 0f, 0f);
    }

    /// <summary>True where nothing should grow: the road and its verge, river channels, the builders' pads and buildings.</summary>
    /// <summary>Half width of the paved road on the side of `lat`: shoulder, plus a lay-by (left) or a U-turn widening.</summary>
    public float PavedHalf(int idx, float lat) => g.outer[idx] + (lat < 0f ? CorridorBuilder.LaybyWidth(g, spec, idx, -1) : 0f) + CorridorBuilder.LoonWidth(g, spec, idx);

    public bool Blocked(float x, float z, int idx, float dist, float margin) => BlockedWhy(x, z, idx, dist, margin) != 0;

    /// <summary>Why (x, z) is no place for a tree or a plant: 0 free, 1 the paved road (with its lay-bys and loons), 2 a
    /// service road, 3 a river, 4 a road or railway crossing under a bridge, 5 a builder's pad, 6 an area kept clear.</summary>
    public int BlockedWhy(float x, float z, int idx, float dist, float margin)
    {
        float lat = 0f;
        { var p0 = g.pts[idx]; var r0 = g.right[idx]; lat = (x - p0.x) * r0.x + (z - p0.z) * r0.z; }
        if (dist < PavedHalf(idx, lat) + margin) return 1;
        if (dist < g.outer[idx] + WorldSpec.ServiceOffset + WorldSpec.ServiceWidth + 4f && ServiceBand(g.cum[idx], idx, dist) > 0.1f) return 2;
        var p = new Vector2(x, z);
        foreach (var rv in rivers)
            if (RiverAt(rv, p, out float rvv, out float reach) && reach > 0.3f && Mathf.Abs(rvv) < rv.halfW * 0.7f) return 3;
        foreach (var c in crossings)
        {
            var d = p - c.o;
            if (Mathf.Abs(Vector2.Dot(d, c.dir)) < c.halfL && Mathf.Abs(d.x * c.dir.y - d.y * c.dir.x) < c.halfW + 3f) return 4;
        }
        foreach (int k in Near(flatIndex, x, z)) { var f = spec.flats[k]; if (InRect(x, z, f.origin, f.yaw, f.rect, 2f)) return 5; }
        foreach (int k in Near(clearIndex, x, z)) { var r = spec.clears[k]; if (InRect(x, z, r.origin, r.yaw, r.rect, 0f)) return 6; }
        return 0;
    }

    public static bool InRect(float x, float z, Vector3 origin, float yaw, Rect rect, float grow)
    {
        float dx0 = x - origin.x, dz0 = z - origin.z;
        float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
        float lx = dx0 * cy - dz0 * sy, lz = dx0 * sy + dz0 * cy;
        return lx >= rect.xMin - grow && lx <= rect.xMax + grow && lz >= rect.yMin - grow && lz <= rect.yMax + grow;
    }
}
