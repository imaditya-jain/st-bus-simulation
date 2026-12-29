using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The round entry and exit points of the Samruddhi Mahamarg: a cloverleaf interchange just past each toll plaza (as at the
/// real Nagpur and Wardha (Selu) interchanges). A cross road climbs on embankments to a two-span bridge over the
/// expressway; four loop ramps, one in each quadrant, turn 270 degrees from the expressway's edge up to the cross road, and
/// four outer slip ramps run outside them; each loop rises on a grassed embankment with crash barriers along both edges,
/// and the lawn inside every loop is a laid-out garden (a ring path, a hedge, trees), as in the aerial photographs.
/// Scenery only (the bus stays on the expressway); built while the bus is within 1.4 km, like the toll plazas.
/// Set up by GameSession on expressway routes, after TollPlaza.PlanTrip.
/// </summary>
public class Interchange : MonoBehaviour
{
    public float S { get; private set; }
    RoadPath road; WorldStreamer ws; BusController bus;
    GameObject props;
    Material asphalt, concrete, steel, grass, lawn, path, hedge, marking;

    const float Deck = 7.6f, Ramp = 120f, CrossHalf = 5.5f, LoopR = 40f, LoopHalf = 3.4f, Gap = 7f;

    public static void PlanTrip(RoadPath road, WorldStreamer ws)
    {
        // Retired: the cloverleaf was scenery on an assumed straight road (its loops and slip ramps ended at the crash
        // barrier or in the fields where the expressway curves, its grassed banks hung over the carriageway, its cross road
        // led nowhere, and at Nagpur it stood past the zero-point toll where the real road has no interchange). The bus and
        // the traffic now drive round a real roundabout on the town side of each toll (RoadBuilder.Roundabouts).
        if (road != null) return;
        if (ws == null || ws.spec == null || !ws.spec.expressway) return;
        foreach (var plaza in TollPlaza.All)
        {
            float s = ClearOfBridges(ws.spec, plaza.S + (plaza.Entry ? 400f : -400f), 90f, 900f, plaza.Entry ? 1 : -1);
            if (s < 0f || s < 300f || s > road.Length - 300f) continue;
            var go = new GameObject(plaza.Entry ? "Interchange_Entry" : "Interchange_Exit");
            go.AddComponent<Interchange>().S = s;
        }
    }

    /// <summary>The first place from s (moving dir: +1 along the road, -1 back) within maxShift with no bridge within pad
    /// metres, or -1.</summary>
    public static float ClearOfBridges(WorldSpec spec, float s, float pad, float maxShift, int dir)
    {
        for (float d = 0f; d <= maxShift; d += 10f)
            if (spec.BridgeAt(s + dir * d, pad) == null && !spec.InTunnel(s + dir * d, pad + 150f)) return s + dir * d;
        return -1f;
    }

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        bus = FindAnyObjectByType<BusController>();
        if (road == null || bus == null || ws == null) { enabled = false; return; }
        var a = ws.assets;
        asphalt = a.asphalt; concrete = a.bridgeConcrete; steel = a.steel; marking = a.marking;
        grass = Mat(new Color(0.36f, 0.42f, 0.2f), 0.05f);
        lawn = Mat(new Color(0.24f, 0.46f, 0.16f), 0.1f);
        path = Mat(new Color(0.78f, 0.72f, 0.62f), 0.1f);
        hedge = Mat(new Color(0.13f, 0.33f, 0.12f), 0.15f);
    }

    void Update()
    {
        road.Project(bus.transform.position, out float bs, out _);
        bool near = Mathf.Abs(S - bs) < 1400f;
        if (near && props == null) Build();
        else if (!near && props != null) { Destroy(props); props = null; }
    }

    // ------------------------------------------------------------------ geometry helpers (world space, in the road's frame at S)

    Vector3 origin, right, fwd; float baseY, outer;

    Vector3 P(float x, float z, float y) => origin + right * x + fwd * z + Vector3.up * y;

    float Ground(float x, float z)
    {
        var p = P(x, z, 0f);
        if (ws.Field == null || ws.Geo == null) return 0f;
        // the road runs nearly straight through an interchange: its point S + z and the offset x stand in for a projection
        int idx = ws.Geo.Index(Mathf.Clamp(S + z, 0f, road.Length));
        return ws.Field.Height(p.x, p.z, idx, Mathf.Abs(x), Mathf.Abs(x)) - baseY;
    }

    /// <summary>Height of the cross road above the expressway's level at x (deck over the road, ramps down to the ground).</summary>
    float CrossY(float x)
    {
        float ax = Mathf.Abs(x), deckEnd = outer + 14f;
        if (ax <= deckEnd) return Deck;
        float t = Mathf.Clamp01((ax - deckEnd) / Ramp);
        float ground = Ground(x, 0f);
        return Mathf.Lerp(Deck, ground + 0.15f, 0.5f - 0.5f * Mathf.Cos(Mathf.PI * t));
    }

    static void Quad(MeshKit mk, int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 face)
    {
        int i = mk.v.Count;
        mk.v.Add(a); mk.v.Add(b); mk.v.Add(c); mk.v.Add(d);
        mk.uv.Add(ua); mk.uv.Add(ub); mk.uv.Add(uc); mk.uv.Add(ud);
        if (mk.col.Count > 0) while (mk.col.Count < mk.v.Count) mk.col.Add(new Color32(255, 255, 255, 255));
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), face) < 0f;
        var t = mk.tris[sub];
        if (!flip) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
        else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
    }

    /// <summary>
    /// A ramp along a centre line (points with heights): the carriageway, edge lines, a W-beam barrier on both edges, and
    /// (where it stands above the ground) a grassed embankment slope down to the land on both sides.
    /// </summary>
    void Strip(MeshKit road_, MeshKit bank, MeshKit rail, List<Vector3> c, float half, bool onBridge = false)
    {
        float dist = 0f;
        for (int k = 0; k < c.Count - 1; k++)
        {
            Vector3 a = c[k], b = c[k + 1];
            var d = b - a; d.y = 0f;
            var dPrev = k > 0 ? c[k] - c[k - 1] : d; dPrev.y = 0f;
            var dNext = k < c.Count - 2 ? c[k + 2] - c[k + 1] : d; dNext.y = 0f;
            var sa = Vector3.Cross(Vector3.up, (dPrev.normalized + d.normalized).normalized);
            var sb = Vector3.Cross(Vector3.up, (d.normalized + dNext.normalized).normalized);
            float len = d.magnitude;
            Quad(road_, 0, a - sa * half, a + sa * half, b + sb * half, b - sb * half,
                 new Vector2(0f, dist / 7f), new Vector2(half * 2f / 7f, dist / 7f), new Vector2(half * 2f / 7f, (dist + len) / 7f), new Vector2(0f, (dist + len) / 7f), Vector3.up);
            // white edge lines
            foreach (float e in new[] { -1f, 1f })
            {
                float o0 = half - 0.45f, o1 = half - 0.3f;
                Quad(road_, 1, a + sa * e * o0 + Vector3.up * 0.01f, a + sa * e * o1 + Vector3.up * 0.01f, b + sb * e * o1 + Vector3.up * 0.01f, b + sb * e * o0 + Vector3.up * 0.01f,
                     Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
            }
            // barriers (a rail band on posts look: one solid band 0.45-0.85 m, both faces)
            foreach (float e in new[] { -1f, 1f })
            {
                Vector3 pa = a + sa * e * (half + 0.1f), pb = b + sb * e * (half + 0.1f);
                Quad(rail, 0, pa + Vector3.up * 0.45f, pb + Vector3.up * 0.45f, pb + Vector3.up * 0.85f, pa + Vector3.up * 0.85f, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, sa * -e);
                Quad(rail, 0, pa + Vector3.up * 0.45f, pb + Vector3.up * 0.45f, pb + Vector3.up * 0.85f, pa + Vector3.up * 0.85f, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, sa * e);
            }
            // embankment slopes (1:2) down to the ground on both sides, or bridge-like side walls
            foreach (float e in new[] { -1f, 1f })
            {
                if (onBridge) break;                           // the deck slab is under it (Build)
                Vector3 ta = a + sa * e * (half + 0.4f), tb = b + sb * e * (half + 0.4f);
                float ha = ta.y - (baseY + GroundAt(ta)), hb = tb.y - (baseY + GroundAt(tb));
                if (ha < 0.2f && hb < 0.2f) continue;
                Vector3 fa = ta + sa * e * (Mathf.Max(0f, ha) * 2f), fb = tb + sb * e * (Mathf.Max(0f, hb) * 2f);
                fa.y = baseY + GroundAt(fa) - 0.3f; fb.y = baseY + GroundAt(fb) - 0.3f;
                Quad(bank, 0, ta, tb, fb, fa, Vector2.zero, new Vector2(len / 6f, 0f), new Vector2(len / 6f, 1f), new Vector2(0f, 1f), Vector3.up);
            }
            dist += len;
        }
    }

    float GroundAt(Vector3 world)
    {
        var rel = world - origin;
        return Ground(Vector3.Dot(rel, right), Vector3.Dot(rel, fwd));
    }

    // ------------------------------------------------------------------ the interchange

    void Build()
    {
        props = new GameObject("InterchangeProps");
        props.transform.SetParent(transform, false);
        road.PoseAt(S, 0f, out origin, out var rot);
        right = rot * Vector3.right; fwd = rot * Vector3.forward;
        baseY = origin.y;
        outer = road.HalfWidthAt(S) + 1.5f;
        var surface = new MeshKit(2);     // 0 asphalt, 1 markings
        var bank = new MeshKit(2);        // 0 grass embankments, 1 concrete walls
        var rail = new MeshKit(1);
        var deck = new MeshKit(1);        // bridge deck, piers, abutments
        var garden = new MeshKit(3);      // 0 lawn, 1 path, 2 hedge

        // the cross road: from the land on one side, up over the expressway on a bridge, down to the land on the other
        float dEnd = outer + 14f, far = dEnd + Ramp + 110f;
        foreach (float sgn in new[] { -1f, 1f })
        {
            var approach = new List<Vector3>();
            for (float x = far; x >= dEnd - 0.1f; x -= 6f) approach.Add(P(sgn * x, 0f, x <= dEnd + Ramp ? CrossY(sgn * x) : Ground(sgn * x, 0f) + 0.15f));
            if (sgn < 0f) approach.Reverse();
            Strip(surface, bank, rail, approach, CrossHalf);
            // the abutment: a wall closing the embankment's end facing the expressway
            float g0 = Ground(sgn * dEnd, 0f);
            deck.Box(0, P(sgn * (dEnd + 0.5f), 0f, (Deck + g0) * 0.5f - 0.3f), rot, new Vector3(1.0f, Deck - g0 + 0.6f, CrossHalf * 2f + 4f * Deck + 2f));
        }
        var span = new List<Vector3>();
        for (float x = -dEnd; x <= dEnd + 0.1f; x += 6f) span.Add(P(x, 0f, Deck));
        Strip(surface, bank, rail, span, CrossHalf, true);
        // the deck slab under the road over the expressway, and three piers (both verges and the median) with their caps
        deck.Box(0, P(0f, 0f, Deck - 0.75f), rot, new Vector3(dEnd * 2f + 1f, 1.4f, CrossHalf * 2f + 1.6f));
        foreach (float x in new[] { -(outer + 2.5f), 0f, outer + 2.5f })
        {
            float g = Ground(x, 0f) - 0.5f;
            float hgt = Deck - 1.5f - g;
            deck.Box(0, P(x, 0f, g + hgt * 0.5f), rot, new Vector3(1.3f, hgt, CrossHalf * 2f - 1f));
            deck.Box(0, P(x, 0f, Deck - 1.75f), rot, new Vector3(1.8f, 0.7f, CrossHalf * 2f + 1.2f));
        }

        // four loops and four outer slip ramps
        foreach (int qx in new[] { -1, 1 })
            foreach (int qz in new[] { -1, 1 })
            {
                float cx = qx * (outer + LoopR + Gap), cz = qz * (LoopR + CrossHalf + Gap);
                // 270 degrees from the expressway side (the circle's point nearest the road) round the far side to the point
                // nearest the cross road
                float a0 = qx > 0 ? 180f : 0f;                     // nearest the expressway
                float a1 = qz > 0 ? 270f : 90f;                    // nearest the cross road
                float sweep = 270f * (qx * qz > 0 ? -1f : 1f);
                if (Mathf.Abs(Mathf.DeltaAngle(a0 + sweep, a1)) > 1f) sweep = -sweep;
                var loop = new List<Vector3>();
                const int N = 54;
                float yEnd = CrossY(cx) - 0.05f;
                for (int k = 0; k <= N; k++)
                {
                    float t = k / (float)N, ang = (a0 + sweep * t) * Mathf.Deg2Rad;
                    float x = cx + Mathf.Cos(ang) * LoopR, z = cz + Mathf.Sin(ang) * LoopR;
                    float y = Mathf.Lerp(0.05f, yEnd, Mathf.SmoothStep(0f, 1f, t));
                    loop.Add(P(x, z, y));
                }
                // tapers: from the expressway's edge into the loop (behind its start, along its direction) and from the loop's
                // end into the cross road's edge
                var t0 = (loop[1] - loop[0]); t0.y = 0f; t0.Normalize();
                Vector3 Local(Vector3 w) { var r = w - origin; return new Vector3(Vector3.Dot(r, right), 0f, Vector3.Dot(r, fwd)); }
                var l0 = Local(loop[0]); var dirL = new Vector3(Vector3.Dot(t0, right), 0f, Vector3.Dot(t0, fwd));
                var taper = new List<Vector3> { P(qx * (outer - 1.5f), l0.z - dirL.z * 50f, 0.03f), P(qx * (outer + Gap * 0.45f), l0.z - dirL.z * 22f, 0.04f), loop[0] };
                Strip(surface, bank, rail, taper, LoopHalf);
                Strip(surface, bank, rail, loop, LoopHalf);
                var t1 = loop[N] - loop[N - 1]; t1.y = 0f; t1.Normalize();
                var lN = Local(loop[N]); float dx = Vector3.Dot(t1, right);
                float xa = lN.x + dx * 22f, xb = lN.x + dx * 50f;
                var merge = new List<Vector3> { loop[N], P(xa, qz * (CrossHalf + LoopHalf * 0.9f + Gap * 0.45f), CrossY(xa) - 0.04f), P(xb, qz * (CrossHalf + LoopHalf - 1.2f), CrossY(xb) - 0.03f) };
                Strip(surface, bank, rail, merge, LoopHalf);
                Garden(garden, cx, cz);

                // the outer slip ramp: from the expressway further out, curving out to meet the cross road beyond the loop
                var slip = new List<Vector3>();
                Vector3 s0 = new Vector3(qx * (outer + 1f), 0.03f, cz + qz * (LoopR + 70f));
                Vector3 s1 = new Vector3(qx * (outer + 2f * LoopR + Gap + 26f), 0f, cz + qz * (LoopR + 40f));
                Vector3 s2 = new Vector3(qx * (outer + 2f * LoopR + Gap + 34f), 0f, qz * (CrossHalf + LoopHalf + 1f));
                float yS2 = Mathf.Abs(s2.x) <= outer + 14f + Ramp ? CrossY(s2.x) - 0.05f : Ground(s2.x, 0f) + 0.1f;
                for (int k = 0; k <= 30; k++)
                {
                    float t = k / 30f;
                    var q = (1 - t) * (1 - t) * s0 + 2 * (1 - t) * t * s1 + t * t * s2;
                    slip.Add(P(q.x, q.z, Mathf.Lerp(0.04f, yS2, Mathf.SmoothStep(0f, 1f, t))));
                }
                Strip(surface, bank, rail, slip, LoopHalf);
            }

        var root = props.transform;
        surface.Emit(root, "InterchangeRoads", new[] { asphalt, marking }, false, false);
        bank.Emit(root, "InterchangeBanks", new[] { grass, concrete }, false, false);
        rail.Emit(root, "InterchangeBarriers", new[] { steel }, false, false);
        deck.Emit(root, "InterchangeBridge", new[] { concrete }, true, true);
        garden.Emit(root, "InterchangeGardens", new[] { lawn, path, hedge }, false, false);
    }

    /// <summary>The garden inside a loop: a lawn, a ring path, a ring of hedge and a star of paths, as MSRDC laid them out.</summary>
    void Garden(MeshKit mk, float cx, float cz)
    {
        const int N = 40;
        float rLawn = LoopR - LoopHalf - 2f;
        for (int k = 0; k < N; k++)
        {
            float a0 = k * Mathf.PI * 2f / N, a1 = (k + 1) * Mathf.PI * 2f / N;
            Vector3 Pt(float r, float a, float lift) { float x = cx + Mathf.Cos(a) * r, z = cz + Mathf.Sin(a) * r; return P(x, z, Ground(x, z) + lift); }
            var c = P(cx, cz, Ground(cx, cz) + 0.08f);
            int i = mk.v.Count;
            // lawn (a fan of triangles)
            Quad(mk, 0, c, Pt(rLawn, a0, 0.08f), Pt(rLawn, a1, 0.08f), c, Vector2.zero, Vector2.right, Vector2.one, Vector2.zero, Vector3.up);
            // ring path and hedge
            Quad(mk, 1, Pt(rLawn * 0.62f, a0, 0.1f), Pt(rLawn * 0.7f, a0, 0.1f), Pt(rLawn * 0.7f, a1, 0.1f), Pt(rLawn * 0.62f, a1, 0.1f), Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
            Quad(mk, 2, Pt(rLawn * 0.86f, a0, 0.09f), Pt(rLawn * 0.86f, a0, 0.9f), Pt(rLawn * 0.86f, a1, 0.9f), Pt(rLawn * 0.86f, a1, 0.09f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right, Pt(rLawn, a0, 0f) - c);
            Quad(mk, 2, Pt(rLawn * 0.86f, a0, 0.9f), Pt(rLawn * 0.92f, a0, 0.9f), Pt(rLawn * 0.92f, a1, 0.9f), Pt(rLawn * 0.86f, a1, 0.9f), Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
            Quad(mk, 2, Pt(rLawn * 0.92f, a0, 0.09f), Pt(rLawn * 0.92f, a0, 0.9f), Pt(rLawn * 0.92f, a1, 0.9f), Pt(rLawn * 0.92f, a1, 0.09f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right, c - Pt(rLawn, a0, 0f));
        }
        // eight spokes of path from the ring to the centre
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = new Vector3(-dir.z, 0f, dir.x) * 0.6f;
            Vector3 L(float r, Vector3 o) { float x = cx + dir.x * r + o.x, z = cz + dir.z * r + o.z; return P(x, z, Ground(x, z) + 0.11f); }
            Quad(mk, 1, L(1.5f, -side), L(1.5f, side), L(rLawn * 0.62f, side), L(rLawn * 0.62f, -side), Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
        }
    }

    static Material Mat(Color c, float smooth)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        return m;
    }
}
