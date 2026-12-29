using System;
using UnityEngine;

/// <summary>
/// Over-bridge ramps and town flyovers for one road chunk, built the way Indian highway flyovers are:
///   our over-bridges   the approach ramps stand between vertical reinforced-earth (RE) walls of precast concrete panels, with
///                      New-Jersey concrete crash barriers on the edges; a town flyover (a road over-bridge) gets a two-lane
///                      service road at grade on each side, with a kerb, a footpath and street lights
///   town flyovers      (kind "flyover": a stop lies under it, so the bus serves the town at grade) the flyover rises out of the
///                      median between RE walls, crosses the town on a viaduct of single-column piers with hammerhead caps,
///                      with crash barriers, lane markings and lamp posts on top; the carriageways at grade split around it
/// Everything the bus can hit has a collider.
/// </summary>
public static class FlyoverBuilder
{
    // New-Jersey barrier (IRC): 810 mm high, sloped road face, listed clockwise (lateral, height) so every face shows outwards
    static readonly Vector2[] JerseyLeft = { new Vector2(-0.40f, -0.30f), new Vector2(-0.40f, 0.81f), new Vector2(-0.23f, 0.81f), new Vector2(-0.18f, 0.33f), new Vector2(0f, 0.075f), new Vector2(0f, -0.02f) };
    static readonly Vector2[] JerseyRight = { new Vector2(0f, -0.02f), new Vector2(0f, 0.075f), new Vector2(0.18f, 0.33f), new Vector2(0.23f, 0.81f), new Vector2(0.40f, 0.81f), new Vector2(0.40f, -0.30f) };
    static readonly Vector2[] JerseyDouble = { new Vector2(-0.30f, -0.02f), new Vector2(-0.30f, 0.075f), new Vector2(-0.12f, 0.33f), new Vector2(-0.075f, 0.81f), new Vector2(0.075f, 0.81f), new Vector2(0.12f, 0.33f), new Vector2(0.30f, 0.075f), new Vector2(0.30f, -0.02f) };

    const float LampSpacing = 36f;
    public const float SlipLength = 70f;               // service roads run this far past a ramp toe, joined to the highway there
    static readonly System.Collections.Generic.List<Vector3> heads = new System.Collections.Generic.List<Vector3>();

    public static void Build(WorldStreamer ws, Transform parent, int from, int to)
    {
        var spec = ws.spec;
        float s0c = ws.Geo.cum[from], s1c = ws.Geo.cum[to];
        bool any = false;
        foreach (var b in spec.bridges)
            if ((b.Over || b.Mid) && b.s1 + WorldSpec.OverRamp + 200f > s0c && b.s0 - WorldSpec.OverRamp - 200f < s1c) { any = true; break; }
        if (!any) return;

        var a = ws.assets;
        heads.Clear();
        var walls = new MeshKit(3);     // 0 RE wall panels, 1 jersey concrete, 2 coping / plain concrete
        var road = new MeshKit(4);      // 0 asphalt, 1 white paint, 2 kerb, 3 footpath
        var lamps = new MeshKit(2);     // 0 poles, 1 lamp heads
        var median = new MeshKit(2);    // 0 kerb, 1 soil
        var wallCol = new MeshKit(1);   // invisible median wall under a town flyover
        var nums = new MeshKit(1);      // the piers' numbers (PierNumbers)
        PierNumbers.QuadFn numQ = (qa, qb, qc, qd, u0, u1) => nums.Quad(0, qa, qb, qc, qd, u0, u1);
        foreach (var b in spec.bridges)
        {
            if (b.Over) OurRamps(ws, b, from, to, walls, road, lamps);
            else if (b.Mid) TownFlyover(ws, b, from, to, walls, road, lamps, median, wallCol, numQ);
        }
        var reWall = a.reWall != null ? a.reWall : a.bridgeConcrete;
        var jersey = a.jersey != null ? a.jersey : a.bridgeConcrete;
        walls.Emit(parent, "FlyoverWalls", new[] { reWall, jersey, a.bridgeConcrete }, true, true);
        var r = road.Emit(parent, "FlyoverRoads", new[] { a.asphalt, a.marking, a.kerb, a.footpath != null ? a.footpath : a.bridgeConcrete }, true, false);
        if (r != null) r.GetComponent<MeshRenderer>().receiveShadows = true;
        var lampGo = lamps.Emit(parent, "FlyoverLamps", new[] { a.post, a.lamp != null ? a.lamp : a.post }, true, true);
        LampHeads.Attach(lampGo, heads);   // the streamer lights the lamp material at dusk
        median.Emit(parent, "FlyoverMedian", new[] { a.kerb, a.medianGround }, true, false);
        if (a.pierNumbers != null) nums.Emit(parent, "PierNumbers", new[] { a.pierNumbers }, false, false);
        if (!wallCol.Empty)
        {
            var w = new GameObject("FlyoverMedianWall");
            w.transform.SetParent(parent, false);
            ColliderBaker.Add(w, wallCol.ToMesh("FlyoverMedianWall", true));
        }
    }

    // ------------------------------------------------------------------ our road's over-bridge ramps

    static void OurRamps(WorldStreamer ws, BridgeSpec b, int from, int to, MeshKit walls, MeshKit road, MeshKit lamps)
    {
        var g = ws.Geo; var f = ws.Field;
        int i0 = Mathf.Max(from, g.Index(b.s0 - WorldSpec.OverRamp)), i1 = Mathf.Min(to, g.Index(b.s1 + WorldSpec.OverRamp));
        if (i1 <= i0) return;
        float Raised(int i) => g.pts[i].y - g.Ground(i);
        // the walls run 4 m onto the deck's ends, overlapping its parapets and abutments: where they only met at a point, the
        // last road segment before the deck had neither, and the hollow inside the ramp showed through the opening
        bool OnDeck(int i) => g.cum[i] >= b.s0 + 4f && g.cum[i] <= b.s1 - 4f;

        // retaining walls and crash barriers on the ramps (the deck has its own parapets)
        foreach (var (w0, w1) in RoadGeo.Ranges(i0, i1, i => !OnDeck(i) && Raised(i) > 0.25f))
        {
            foreach (int side in new[] { -1, 1 })
            {
                Func<int, float> face = i => side * (g.outer[i] + 0.55f);
                Func<int, float> back = i => side * (g.outer[i] + 0.38f);
                Func<int, float> top = i => g.Pt(i, face(i), 0f).y;
                Func<int, float> foot = i => g.Ground(i) - 0.6f;
                // panel face down to the ground (visible from outside), coping strip on top
                if (side < 0) g.RibbonY(walls, 0, w0, w1, face, foot, face, top, 6f, true);
                else g.RibbonY(walls, 0, w0, w1, face, top, face, foot, 6f, true);
                if (side < 0) g.Ribbon(walls, 2, w0, w1, face, 0.02f, back, 0.02f, 0f, 2f);
                else g.Ribbon(walls, 2, w0, w1, back, 0.02f, face, 0.02f, 0f, 2f);
                g.Extrude(walls, 1, w0, w1, side < 0 ? JerseyLeft : JerseyRight, i => side * g.outer[i], i => 0f);
            }
        }
        // the ramp's ends at the toe: the barriers flare down into the ground
        // street lights on the left edge over the ramps and deck, every 36 m
        for (float s = Mathf.Ceil((b.s0 - WorldSpec.OverRamp + 30f) / LampSpacing) * LampSpacing; s < b.s1 + WorldSpec.OverRamp - 30f; s += LampSpacing)
        {
            int i = g.Index(s);
            if (i < from || i >= to) continue;
            Lamp(lamps, g, i, -(g.outer[i] + 0.2f), g.pts[i].y + g.bank[i] * -g.outer[i] + 0.8f, 1);
        }

        // service roads at grade beside a town flyover (a road over-bridge): two lanes, kerb, footpath, street lights; they run
        // 70 m past the ramp toes and a paved slip lane joins them to the highway there, so the bus can keep left under the
        // flyover instead of climbing it
        if (b.kind != "road") return;
        int j0 = Mathf.Max(from, g.Index(b.s0 - WorldSpec.OverRamp - SlipLength)), j1 = Mathf.Min(to, g.Index(b.s1 + WorldSpec.OverRamp + SlipLength));
        foreach (var (w0, w1) in RoadGeo.Ranges(j0, j1, i => Raised(i) < 0.22f))
            foreach (int side in new[] { -1, 1 })
            {
                Func<int, float> a0 = i => side * (g.outer[i] - 0.05f), a1 = i => side * (g.outer[i] + WorldSpec.ServiceOffset + 0.05f);
                Func<int, float> sy = i => Mathf.Max(g.Ground(i), g.Pt(i, a0(i), 0f).y) + 0.02f;
                if (side < 0) g.RibbonY(road, 0, w0, w1, a1, sy, a0, sy, 7f, false);
                else g.RibbonY(road, 0, w0, w1, a0, sy, a1, sy, 7f, false);
            }
        foreach (var (v0, v1) in RoadGeo.Ranges(j0, j1, i => true))
        {
            foreach (int side in new[] { -1, 1 })
            {
                float o0 = WorldSpec.ServiceOffset, o1 = WorldSpec.ServiceOffset + WorldSpec.ServiceWidth;
                Func<int, float> inner = i => side * (g.outer[i] + o0), outer = i => side * (g.outer[i] + o1);
                Func<int, float> gy = i => g.Ground(i) + 0.03f;
                Func<int, float> L(float d) => i => side * (g.outer[i] + d);
                if (side < 0) g.RibbonY(road, 0, v0, v1, outer, gy, inner, gy, 7f, false);
                else g.RibbonY(road, 0, v0, v1, inner, gy, outer, gy, 7f, false);
                // edge lines and a dashed centre line
                Func<int, float> py = i => g.Ground(i) + 0.05f;
                Paint(g, road, v0, v1, L(o0 + 0.25f), L(o0 + 0.4f), py, side);
                Paint(g, road, v0, v1, L(o1 - 0.4f), L(o1 - 0.25f), py, side);
                for (int i = v0; i < v1 - 1; i++)
                    if ((Mathf.FloorToInt(g.cum[i]) % 9) < 4) Paint(g, road, i, i + 1, L(o0 + WorldSpec.ServiceWidth * 0.5f - 0.07f), L(o0 + WorldSpec.ServiceWidth * 0.5f + 0.07f), py, side);
                // kerb and footpath on the outside
                Func<int, float> ky = i => g.Ground(i) + 0.18f;
                if (side < 0)
                {
                    g.RibbonY(road, 2, v0, v1, L(o1 + 0.2f), ky, L(o1), ky, 0.5f, false);
                    g.RibbonY(road, 2, v0, v1, L(o1), ky, L(o1), gy, 0.5f, true);
                    g.RibbonY(road, 3, v0, v1, L(o1 + 2.0f), ky, L(o1 + 0.2f), ky, 2f, false);
                }
                else
                {
                    g.RibbonY(road, 2, v0, v1, L(o1), ky, L(o1 + 0.2f), ky, 0.5f, false);
                    g.RibbonY(road, 2, v0, v1, L(o1), gy, L(o1), ky, 0.5f, true);
                    g.RibbonY(road, 3, v0, v1, L(o1 + 0.2f), ky, L(o1 + 2.0f), ky, 2f, false);
                }
                for (float s = Mathf.Ceil(g.cum[v0] / 40f) * 40f + 20f; s < g.cum[v1]; s += 40f)
                {
                    int i = g.Index(s);
                    Lamp(lamps, g, i, side * (g.outer[i] + o1 + 0.7f), g.Ground(i) + 0.18f, -side);
                }
            }
        }
    }

    static void Paint(RoadGeo g, MeshKit mk, int from, int to, Func<int, float> a, Func<int, float> b, Func<int, float> y, int side)
    {
        if (side < 0) g.RibbonY(mk, 1, from, to, b, y, a, y, 4f, false, 1);
        else g.RibbonY(mk, 1, from, to, a, y, b, y, 4f, false, 1);
    }

    // ------------------------------------------------------------------ town flyover rising out of the median

    static void TownFlyover(WorldStreamer ws, BridgeSpec b, int from, int to, MeshKit walls, MeshKit road, MeshKit lamps, MeshKit median, MeshKit wallCol, PierNumbers.QuadFn numQ)
    {
        var g = ws.Geo; var spec = ws.spec;
        const float H = WorldSpec.MidFlyHalf;
        const float taper = 170f;
        int i0 = Mathf.Max(from, g.Index(b.s0 - WorldSpec.OverRamp - taper)), i1 = Mathf.Min(to, g.Index(b.s1 + WorldSpec.OverRamp + taper));
        if (i1 <= i0) return;
        float Rise(int i) => b.Rise(g.cum[i]);
        bool OnDeck(int i) => g.cum[i] >= b.s0 && g.cum[i] <= b.s1;
        bool Gap(int i) => spec.InGap(g.cum[i]);

        // at grade, where the carriageways have moved apart and the flyover has not risen yet: the flyover's lanes are paved
        // straight on between them (they diverge from the inner lanes)
        float normalHalf = spec.median * 0.5f + 0.4f;
        foreach (var (p0, p1) in RoadGeo.Ranges(i0, i1, i => Rise(i) < 0.02f && g.medianHalf[i] > normalHalf && !Gap(i)))
            g.Ribbon(road, 0, p0, p1, i => -g.medianHalf[i], 0.004f, i => g.medianHalf[i], 0.004f, 7f, 7f);

        foreach (var (r0, r1) in RoadGeo.Ranges(i0, i1, i => Rise(i) >= 0.02f))
        {
            // the flyover's carriageway, markings and barriers
            g.Ribbon(road, 0, r0, r1, -H, 0f, H, 0f, 7f, 7f);
            LiftRows(road, r0, r1, g, Rise);
            foreach (int side in new[] { -1, 1 })
            {
                PaintRel(g, road, r0, r1, side * (H - 0.95f), side * (H - 0.8f), Rise, side);
                for (int i = r0; i < r1; i++)
                    if ((Mathf.FloorToInt(g.cum[i]) % 8) < 3) PaintRel(g, road, i, i + 1, side * 3.88f, side * 4.02f, Rise, side, 1);
                g.Extrude(walls, 1, r0, r1, side < 0 ? JerseyLeft : JerseyRight, i => side * (H - 0.4f), Rise);
            }
            g.Extrude(walls, 1, r0, r1, JerseyDouble, i => 0f, Rise);
        }

        // solid ramps between RE walls; a viaduct over the town between the abutments
        foreach (var (w0, w1) in RoadGeo.Ranges(i0, i1, i => Rise(i) >= 0.02f && !OnDeck(i)))
            foreach (int side in new[] { -1, 1 })
            {
                Func<int, float> face = i => side * H;
                Func<int, float> top = i => g.Pt(i, face(i), Rise(i)).y;
                Func<int, float> foot = i => g.Pt(i, face(i), -0.3f).y;
                if (side < 0) g.RibbonY(walls, 0, w0, w1, face, foot, face, top, 6f, true);
                else g.RibbonY(walls, 0, w0, w1, face, top, face, foot, 6f, true);
            }
        foreach (var (d0, d1) in RoadGeo.Ranges(i0, i1, OnDeck))
        {
            // deck slab and fascia beams
            g.Beam(walls, 2, d0, d1, i => -H - 0.15f, i => H + 0.15f, -1.6f, -0.02f, true);
            LiftRows(walls, d0, d1, g, Rise, 2, beamFaces: 4);
        }
        foreach (float es in new[] { b.s0, b.s1 })
        {
            int ei = g.Index(es);
            if (ei < from || ei >= to) continue;
            float rise = b.Rise(es);
            var c = g.Pt(ei, 0f, rise * 0.5f - 0.6f);
            walls.Box(2, c, g.Rot(ei), new Vector3(2f * H + 0.3f, rise + 0.6f, 1.6f), 0.5f);
        }
        // piers every ~30 m under the deck (not in the junction), single column with a hammerhead cap
        int spans = PierNumbers.Spans(b);
        int bi = System.Array.IndexOf(spec.bridges, b);
        for (int k = 1; k < spans; k++)
        {
            float ps = Mathf.Lerp(b.s0, b.s1, k / (float)spans);
            int pi = g.Index(ps);
            if (pi < from || pi >= to || spec.InGap(ps) || spec.InGap(ps - 8f) || spec.InGap(ps + 8f)) continue;
            float deckBottom = g.pts[pi].y + b.Rise(ps) - 1.6f;
            var rot = g.Rot(pi);
            walls.Box(2, new Vector3(g.pts[pi].x, deckBottom - 0.55f, g.pts[pi].z), rot, new Vector3(2f * H - 1.4f, 1.1f, 1.9f), 0.5f);
            var foot = g.pts[pi] + Vector3.down * 0.4f;
            walls.Post(2, foot, deckBottom - 1.1f - foot.y, 0.85f, 14);
            // its number on four sides: to the traffic coming either way and to each carriageway beside it
            foreach (var dv in new[] { g.Tangent(pi), -g.Tangent(pi), g.right[pi], -g.right[pi] })
                PierNumbers.OnRound(numQ, $"B{bi}-{k}", foot, 0.85f, dv, g.pts[pi].y + PierNumbers.Height);
        }

        // the median at grade under the ramps and the viaduct: low kerbs, soil under the deck, a wall vehicles cannot cross
        foreach (var (m0, m1) in RoadGeo.Ranges(i0, i1, i => Rise(i) >= 0.02f && !Gap(i)))
        {
            foreach (int side in new[] { -1, 1 })
            {
                if (side < 0) g.Ribbon(median, 0, m0, m1, i => -g.medianHalf[i], 0f, i => -g.medianHalf[i] + 0.25f, 0.22f, 0f, 1f);
                else g.Ribbon(median, 0, m0, m1, i => g.medianHalf[i] - 0.25f, 0.22f, i => g.medianHalf[i], 0f, 0f, 1f);
            }
            g.Ribbon(median, 1, m0, m1, i => -g.medianHalf[i] + 0.25f, 0.22f, i => g.medianHalf[i] - 0.25f, 0.22f, 2f, 2f);   // hidden inside the solid ramps
            foreach (var (u0, u1) in RoadGeo.Ranges(m0, m1, OnDeck))
            {
                g.Ribbon(wallCol, 0, u0, u1, 0f, 0f, 0f, 1.4f, 0f, 1f);
                g.Ribbon(wallCol, 0, u0, u1, 0f, 1.4f, 0f, 0f, 0f, 1f);
            }
        }

        // lamp posts on the central barrier, both ways
        for (float s = Mathf.Ceil((b.s0 - WorldSpec.OverRamp + 25f) / LampSpacing) * LampSpacing; s < b.s1 + WorldSpec.OverRamp - 25f; s += LampSpacing)
        {
            int i = g.Index(s);
            if (i < from || i >= to) continue;
            Lamp(lamps, g, i, 0f, g.pts[i].y + b.Rise(s) + 0.8f, 0);
        }
    }

    /// <summary>Raises the vertices of the last rows a ribbon added by Rise(i) (a ribbon adds 2 vertices per row; a beam 4 faces).</summary>
    static void LiftRows(MeshKit mk, int from, int to, RoadGeo g, Func<int, float> rise, int stride = 2, int beamFaces = 1)
    {
        int n = 0; foreach (int _ in g.Steps(from, to, stride)) n++;
        int first = mk.v.Count - 2 * n * beamFaces;
        for (int f = 0; f < beamFaces; f++)
        {
            int idx = 0;
            foreach (int i in g.Steps(from, to, stride))
            {
                float d = rise(i);
                mk.v[first + f * 2 * n + 2 * idx] += Vector3.up * d;
                mk.v[first + f * 2 * n + 2 * idx + 1] += Vector3.up * d;
                idx++;
            }
        }
    }

    static void PaintRel(RoadGeo g, MeshKit mk, int from, int to, float a, float b, Func<int, float> rise, int side, int stride = 2)
    {
        float lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
        g.Ribbon(mk, 1, from, to, lo, 0.02f, hi, 0.02f, 0f, 4f, stride);
        LiftRows(mk, from, to, g, rise, stride);
    }

    /// <summary>A street light: a 10 m pole with an arm and a lamp head reaching over the road (dir: -1 left, +1 right, 0 both ways).</summary>
    static void Lamp(MeshKit mk, RoadGeo g, int i, float lateral, float baseY, int dir)
    {
        var foot = g.pts[i] + g.right[i] * lateral; foot.y = baseY;
        mk.Post(0, foot, 10f, 0.11f, 8);
        foreach (int d in dir == 0 ? new[] { -1, 1 } : new[] { dir })
        {
            var tip = foot + Vector3.up * 9.8f + g.right[i] * (d * 2.2f);
            mk.Beam(0, foot + Vector3.up * 9.6f, tip, 0.08f);
            mk.Box(1, tip + Vector3.down * 0.12f, g.Rot(i), new Vector3(0.35f, 0.12f, 0.7f));
            heads.Add(tip + Vector3.down * 0.2f);
        }
    }
}
