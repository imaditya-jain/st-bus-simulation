using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shaped models of the vehicles on Maharashtra's roads, made in code (no third-party models needed), each a single mesh
/// coloured through a palette texture so a whole vehicle is one draw call:
///   cars       hatchback, sedan and SUV with lofted, rounded bodies, a glasshouse narrowing to the roof, wheels with
///              alloy rims, head and tail lamps, grille, mirrors and number plates
///   auto       the three-wheeler: rounded front fairing, black canvas hood, open sides, bench seat
///   truck      the Indian goods truck: bonnet-less cab with a big windscreen and a painted visor, chrome grille,
///              high wooden load body (sometimes under a tarpaulin), six wheels
///   bus        a private / ST-style bus with a window band
///   tractor    with big rear wheels, mudguards and a trolley
///   bike       commuter motorcycle with foot pegs for the rider and the pillion
///   tow truck  for the breakdown service: cab, boom, hook and amber beacons
/// Closed vehicles have a cabin behind see-through glass (the glass is submesh 1, for a transparent material): a dark
/// lining, seats, a dashboard and the steering wheel on the right. The people themselves are added by Occupants.
/// +z is the nose, the ground is y = 0, 1 unit = 1 m.
/// </summary>
public static class VehicleKit
{
    // palette cells
    public const int Cells = 12;
    public const int Body = 0, Glass = 1, Tyre = 2, Head = 3, Tail = 4, Accent = 5, Chrome = 6, Plate = 7, Trim = 8, Inside = 9, Rim = 10, Cargo = 11;

    class VB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();
        static Vector2 C(int cell) => new Vector2((cell + 0.5f) / Cells, 0.5f);

        public int V(Vector3 p, int cell) { v.Add(p); uv.Add(C(cell)); return v.Count - 1; }
        public void Tri(int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }

        /// <summary>Quad from four points, flipped if needed so it faces `outward`.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) { var tmp = b; b = d; d = tmp; }
            int i0 = V(a, cell), i1 = V(b, cell), i2 = V(c, cell), i3 = V(d, cell);
            Tri(i0, i1, i2); Tri(i0, i2, i3);
        }

        public void Box(Vector3 c, Vector3 size, int cell, Quaternion? rot = null)
        {
            var r = rot ?? Quaternion.identity; var h = size * 0.5f;
            Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), cell, r * Vector3.forward);
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), cell, r * Vector3.back);
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), cell, r * Vector3.left);
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), cell, r * Vector3.right);
            Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), cell, r * Vector3.up);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), cell, r * Vector3.down);
        }

        /// <summary>A cylinder along x (a wheel): tyre tread and sidewalls, a rim disc with spokes, a hub.</summary>
        public void Wheel(Vector3 c, float radius, float width, int sides = 14, bool dual = false)
        {
            float hw = width * 0.5f;
            int start = v.Count;
            for (int k = 0; k <= sides; k++)
            {
                float a = k / (float)sides * Mathf.PI * 2f;
                var n = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                V(c + n * radius + Vector3.left * hw * 0.85f, Tyre); V(c + n * radius + Vector3.right * hw * 0.85f, Tyre);
            }
            for (int k = 0; k < sides; k++) { int a0 = start + 2 * k; Tri(a0, a0 + 2, a0 + 1); Tri(a0 + 1, a0 + 2, a0 + 3); }
            foreach (float sgn in new[] { -1f, 1f })
            {
                // sidewall ring, then the rim face
                int ring = v.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f;
                    var n = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                    V(c + n * radius + Vector3.right * hw * 0.85f * sgn, Tyre);
                    V(c + n * radius * 0.66f + Vector3.right * hw * sgn, Tyre);
                }
                for (int k = 0; k < sides; k++)
                {
                    int a0 = ring + 2 * k;
                    if (sgn > 0) { Tri(a0, a0 + 2, a0 + 1); Tri(a0 + 1, a0 + 2, a0 + 3); } else { Tri(a0, a0 + 1, a0 + 2); Tri(a0 + 1, a0 + 3, a0 + 2); }
                }
                int centre = V(c + Vector3.right * (hw * 0.95f) * sgn, Rim);
                int rim0 = v.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f;
                    V(c + new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)) * radius * 0.66f + Vector3.right * hw * sgn, Rim);
                }
                for (int k = 0; k < sides; k++) { if (sgn > 0) Tri(centre, rim0 + k, rim0 + k + 1); else Tri(centre, rim0 + k + 1, rim0 + k); }
                // hub cap
                Box(c + Vector3.right * (hw + 0.01f) * sgn, new Vector3(0.03f, radius * 0.3f, radius * 0.3f), Chrome);
            }
            if (dual) Wheel(c + Vector3.right * Mathf.Sign(c.x) * (width + 0.02f), radius, width, sides);
        }

        /// <summary>A flat elliptical lamp facing `dir`.</summary>
        public void Lamp(Vector3 c, Vector3 dir, float w, float h, int cell, int sides = 10)
        {
            var right = Vector3.Cross(Vector3.up, dir).normalized; if (right.sqrMagnitude < 0.1f) right = Vector3.right;
            var up = Vector3.Cross(dir, right).normalized;
            int centre = V(c, cell);
            int s0 = v.Count;
            for (int k = 0; k <= sides; k++) { float a = k / (float)sides * Mathf.PI * 2f; V(c + right * Mathf.Cos(a) * w * 0.5f + up * Mathf.Sin(a) * h * 0.5f, cell); }
            for (int k = 0; k < sides; k++) Tri(centre, s0 + k, s0 + k + 1);
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv);
            // the glass is its own submesh (see-through material: the people inside show), everything else submesh 0
            var body = new List<int>(t.Count); var glass = new List<int>();
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                bool g = IsGlass(t[i]) && IsGlass(t[i + 1]) && IsGlass(t[i + 2]);
                var list = g ? glass : body;
                list.Add(t[i]); list.Add(t[i + 1]); list.Add(t[i + 2]);
            }
            m.subMeshCount = glass.Count > 0 ? 2 : 1;
            m.SetTriangles(body, 0);
            if (glass.Count > 0) m.SetTriangles(glass, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        bool IsGlass(int i) => Mathf.FloorToInt(uv[i].x * Cells) == Glass;
    }

    /// <summary>True if the mesh has a separate glass submesh (index 1) that takes the see-through glass material.</summary>
    public static bool HasGlass(Mesh m) => m != null && m.subMeshCount > 1;

    // ------------------------------------------------------------------ lofted body

    /// <summary>Side profile of a car body: at station z (front +), the sill, the belt line, the top, and the half width.</summary>
    delegate void Profile(float z, out float bottom, out float belt, out float top, out float half, out bool glasshouse);

    /// <summary>
    /// Where the lofted body (Loft's stations, straight between them) reaches lateral offset x at one end (end +1 front,
    /// -1 back): its z there and the outward normal in plan. Lamps, grilles, plates and bumpers sit on this surface: put at
    /// the full width at the very tip they floated beside the narrower rounded ends ("tail lamps outside the body").
    /// </summary>
    static float SurfZ(Profile prof, float z0, float z1, int stations, float x, int end, out Vector3 normal)
    {
        var zs = new float[stations + 1]; var ws = new float[stations + 1];
        for (int i = 0; i <= stations; i++)
        {
            zs[i] = Mathf.Lerp(z0, z1, 0.5f - 0.5f * Mathf.Cos(i / (float)stations * Mathf.PI));
            prof(zs[i], out _, out _, out _, out ws[i], out _);
        }
        int from = end > 0 ? 0 : stations, step = end > 0 ? 1 : -1;
        normal = new Vector3(0f, 0f, end);
        for (int i = from; i + step >= 0 && i + step <= stations; i += step)
        {
            if (ws[i] >= x && ws[i + step] < x)
            {
                float t = (ws[i] - x) / Mathf.Max(1e-4f, ws[i] - ws[i + step]);
                float slope = (ws[i + step] - ws[i]) / (zs[i + step] - zs[i]);          // dW/dz
                normal = new Vector3(1f, 0f, -slope).normalized;
                if (Mathf.Sign(normal.z) != end && Mathf.Abs(normal.z) > 0.01f) normal.z = -normal.z;
                return Mathf.Lerp(zs[i], zs[i + step], t);
            }
        }
        return end > 0 ? z1 : z0;
    }

    /// <summary>The body's half-width at z (between Loft's stations).</summary>
    static float HalfAt(Profile prof, float z0, float z1, int stations, float z)
    {
        float prevZ = z0, prevW = 0f;
        for (int i = 0; i <= stations; i++)
        {
            float zi = Mathf.Lerp(z0, z1, 0.5f - 0.5f * Mathf.Cos(i / (float)stations * Mathf.PI));
            prof(zi, out _, out _, out _, out float wi, out _);
            if (i > 0 && zi >= z) return Mathf.Lerp(prevW, wi, Mathf.InverseLerp(prevZ, zi, z));
            prevZ = zi; prevW = wi;
        }
        return prevW;
    }

    /// <summary>A lamp on the body's end surface at lateral x, facing out along the surface.</summary>
    static void EndLamp(VB b, Profile prof, float z0, float z1, int stations, float x, float y, int end, float w, float h, int cell)
    {
        float z = SurfZ(prof, z0, z1, stations, Mathf.Abs(x) + w * 0.25f, end, out var n);
        n.x *= Mathf.Sign(x);
        b.Lamp(new Vector3(x, y, z) + n * 0.012f, n, w, h, cell);
    }

    /// <summary>
    /// Builds a closed, smooth body from cross-sections along z: a rounded lower body up to the belt line, then (where
    /// there is a cabin) the glass band leaning inwards to the roof, and the roof. Front and back are capped.
    /// </summary>
    static void Loft(VB b, float z0, float z1, int stations, Profile prof, float tumble = 0.84f, bool inner = false)
    {
        var rings = new List<Vector3[]>(); var glass = new List<bool>();
        for (int i = 0; i <= stations; i++)
        {
            float t = i / (float)stations;
            float z = Mathf.Lerp(z0, z1, 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI));        // denser at the ends
            prof(z, out float yb, out float ybelt, out float ytop, out float w, out bool gh);
            float r = Mathf.Min(0.12f, w * 0.25f);
            float roofW = gh ? w * tumble : w - 0.04f;
            var pts = new[]
            {
                new Vector3(0f, yb, z), new Vector3(w - r, yb, z), new Vector3(w, yb + r, z),
                new Vector3(w, ybelt - 0.06f, z), new Vector3(w - 0.015f, ybelt, z),
                new Vector3(roofW, Mathf.Max(ybelt + 0.01f, ytop - 0.07f), z), new Vector3(roofW - 0.12f, ytop, z), new Vector3(0f, ytop + 0.015f, z),
            };
            rings.Add(pts); glass.Add(gh);
        }
        Shell(b, rings, glass, false);
        if (!inner) return;
        // the cabin seen through the glass: the same body 4 cm further in, facing inwards, dark, open where the glass is
        var inside = new List<Vector3[]>();
        for (int i = 0; i < rings.Count; i++)
        {
            var src = rings[i]; var pts = new Vector3[src.Length];
            float mid = (src[0].y + src[src.Length - 1].y) * 0.5f;
            for (int k = 0; k < src.Length; k++)
            {
                var p = src[k];
                pts[k] = new Vector3(Mathf.Max(0f, p.x - 0.04f), p.y + Mathf.Sign(mid - p.y) * 0.03f, p.z + (i == 0 ? 0.04f : i == rings.Count - 1 ? -0.04f : 0f));
            }
            inside.Add(pts);
        }
        Shell(b, inside, glass, true);
    }

    /// <summary>The two sides of a lofted body and its end caps. inward: faces point in (the cabin lining), Inside colour, no glass band.</summary>
    static void Shell(VB b, List<Vector3[]> rings, List<bool> glass, bool inward)
    {
        int n = rings[0].Length;
        foreach (float sgn in new[] { 1f, -1f })
        {
            bool flip = (sgn > 0) == inward;
            for (int seg = 0; seg < n - 1; seg++)
            {
                int start = b.v.Count;
                for (int i = 0; i < rings.Count; i++)
                {
                    int cell = inward ? Inside : seg == 4 && glass[i] ? Glass : seg == 0 ? Trim : Body;
                    var a = rings[i][seg]; var c = rings[i][seg + 1];
                    b.V(new Vector3(a.x * sgn, a.y, a.z), cell); b.V(new Vector3(c.x * sgn, c.y, c.z), cell);
                }
                for (int i = 0; i < rings.Count - 1; i++)
                {
                    if (inward && seg == 4 && (glass[i] || glass[i + 1])) continue;       // the window stays open
                    int a0 = start + 2 * i, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    if (!flip) { b.Tri(a0, a1, b0); b.Tri(a1, b1, b0); } else { b.Tri(a0, b0, a1); b.Tri(a1, b0, b1); }
                }
            }
        }
        // end caps
        foreach (int end in new[] { 0, rings.Count - 1 })
        {
            var ring = rings[end];
            var outward = (end == 0 ? Vector3.back : Vector3.forward) * (inward ? -1f : 1f);
            var centre = Vector3.zero; foreach (var p in ring) centre += p; centre /= ring.Length; centre.x = 0f;
            int cell = inward ? Inside : Body;
            int ci = b.V(centre, cell);
            var all = new List<Vector3>();
            foreach (var p in ring) all.Add(p);
            for (int k = ring.Length - 1; k >= 0; k--) all.Add(new Vector3(-ring[k].x, ring[k].y, ring[k].z));
            int s0 = b.v.Count;
            foreach (var p in all) b.V(p, cell);
            for (int k = 0; k < all.Count - 1; k++)
            {
                var n2 = Vector3.Cross(all[k] - centre, all[k + 1] - centre);
                if (Vector3.Dot(n2, outward) >= 0f) b.Tri(ci, s0 + k, s0 + k + 1); else b.Tri(ci, s0 + k + 1, s0 + k);
            }
        }
    }

    static float Smooth01(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    // ------------------------------------------------------------------ cars

    /// <summary>The driver's seat (H-point: where the hip joint goes) of each car style; the front passenger mirrors it in x.</summary>
    public static Vector3 CarSeats(int style) => style == 0 ? new Vector3(0.36f, 0.55f, -0.15f) : style == 1 ? new Vector3(0.37f, 0.53f, 0f) : new Vector3(0.40f, 0.78f, 0.40f);

    /// <summary>style 0 hatchback (Swift / WagonR), 1 sedan (Dzire / City), 2 SUV (Bolero / Scorpio / Innova).</summary>
    public static Mesh Car(int style)
    {
        var b = new VB();
        float L = style == 0 ? 3.8f : style == 1 ? 4.35f : 4.55f, W = style == 2 ? 0.9f : 0.84f, wheelR = style == 2 ? 0.36f : 0.31f;
        float hz = L * 0.5f;
        float roofY = style == 0 ? 1.5f : style == 1 ? 1.45f : 1.86f, beltY = style == 2 ? 1.1f : 0.92f, hoodY = style == 2 ? 1.05f : 0.82f;
        // stations: front bumper, hood to windscreen base, roof front, roof back, rear window base, rear
        float wsBase = style == 2 ? hz - 1.05f : hz - 1.15f, roofF = style == 2 ? hz - 1.55f : hz - 1.95f;
        float roofB = style == 0 ? -hz + 0.35f : style == 1 ? -hz + 1.25f : -hz + 0.25f;
        float rwBase = style == 0 ? -hz + 0.12f : style == 1 ? -hz + 0.7f : -hz + 0.1f;
        Profile prof = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float endF = Mathf.Abs(z) / hz;
            half = W * Mathf.Sqrt(Mathf.Max(0.05f, 1f - Mathf.Pow(endF, 8f)));
            yb = 0.24f + 0.12f * Smooth01(0.8f, 1f, endF);
            gh = z < wsBase && z > rwBase;
            if (z >= wsBase) { ybelt = Mathf.Lerp(hoodY, 0.62f, Smooth01(wsBase, hz, z)); ytop = ybelt + 0.03f; }
            else if (z <= rwBase) { ybelt = Mathf.Lerp(style == 1 ? 0.98f : beltY, 0.7f, Smooth01(rwBase, -hz, z)); ytop = ybelt + 0.03f; }
            else
            {
                ybelt = beltY;
                if (z > roofF) ytop = Mathf.Lerp(roofY, beltY + 0.05f, Smooth01(roofF, wsBase, z));
                else if (z < roofB) ytop = Mathf.Lerp(roofY, beltY + 0.05f, Smooth01(roofB, rwBase, z));
                else ytop = roofY;
            }
        };
        Loft(b, -hz, hz, 30, prof, 0.84f, true);
        // cabin: dashboard, the steering wheel on the right (India drives on the left), front seats, rear bench
        var seat = CarSeats(style);
        b.Box(new Vector3(0f, beltY - 0.14f, wsBase - 0.16f), new Vector3(W * 2f - 0.16f, 0.24f, 0.34f), Inside);
        b.Lamp(new Vector3(seat.x, seat.y + 0.22f, seat.z + 0.48f), new Vector3(0f, 0.45f, -1f).normalized, 0.36f, 0.36f, Trim);
        foreach (float sx in new[] { -seat.x, seat.x })
        {
            b.Box(new Vector3(sx, seat.y - 0.13f, seat.z + 0.08f), new Vector3(0.48f, 0.12f, 0.5f), Inside);
            b.Box(new Vector3(sx, seat.y + 0.24f, seat.z - 0.22f), new Vector3(0.48f, 0.66f, 0.12f), Inside, Quaternion.Euler(-12f, 0f, 0f));
        }
        foreach (float rz in style == 2 ? new[] { -0.45f, -1.3f } : new[] { style == 0 ? -0.95f : -0.85f })
        {
            b.Box(new Vector3(0f, seat.y - 0.1f, rz + 0.08f), new Vector3(W * 2f - 0.3f, 0.12f, 0.5f), Inside);
            b.Box(new Vector3(0f, seat.y + 0.27f, rz - 0.22f), new Vector3(W * 2f - 0.3f, 0.64f, 0.12f), Inside, Quaternion.Euler(-10f, 0f, 0f));
        }
        float wb = L * (style == 0 ? 0.33f : 0.32f);
        foreach (float x in new[] { -W + 0.12f, W - 0.12f })
            foreach (float z in new[] { -wb, wb }) b.Wheel(new Vector3(x, wheelR, z), wheelR, style == 2 ? 0.24f : 0.2f);
        // lamps, grille, plates, mirrors, bumpers
        foreach (float sgn in new[] { -1f, 1f })
        {
            EndLamp(b, prof, -hz, hz, 30, sgn * W * 0.6f, 0.74f, 1, 0.3f, 0.14f, Head);
            EndLamp(b, prof, -hz, hz, 30, sgn * W * 0.62f, style == 1 ? 0.88f : 0.95f, -1, 0.22f, 0.16f, Tail);
            b.Box(new Vector3(sgn * (W + 0.06f), beltY + 0.12f, wsBase - 0.1f), new Vector3(0.1f, 0.09f, 0.16f), Body);     // mirror
        }
        // grille, bumpers and plates on the rounded ends (as wide as the body is where they sit)
        b.Box(new Vector3(0f, 0.6f, SurfZ(prof, -hz, hz, 30, W * 0.45f, 1, out _) + 0.01f), new Vector3(W * 0.9f, 0.16f, 0.03f), Trim);
        float bw = HalfAt(prof, -hz, hz, 30, hz - 0.16f) * 2f - 0.02f;
        b.Box(new Vector3(0f, 0.38f, hz - 0.07f), new Vector3(bw, 0.16f, 0.16f), Trim);
        b.Box(new Vector3(0f, 0.4f, -hz + 0.07f), new Vector3(bw, 0.16f, 0.16f), Trim);
        b.Box(new Vector3(0f, 0.47f, SurfZ(prof, -hz, hz, 30, 0.27f, 1, out _) + 0.03f), new Vector3(0.5f, 0.12f, 0.01f), Plate);
        b.Box(new Vector3(0f, 0.62f, SurfZ(prof, -hz, hz, 30, 0.27f, -1, out _) - 0.03f), new Vector3(0.5f, 0.12f, 0.01f), Plate);
        if (style == 2) b.Box(new Vector3(0f, roofY + 0.06f, -0.1f), new Vector3(1.2f, 0.05f, 1.6f), Trim);            // roof rails
        return b.Build(style == 0 ? "Car_Hatch" : style == 1 ? "Car_Sedan" : "Car_SUV");
    }

    // ------------------------------------------------------------------ auto-rickshaw

    public static Mesh Auto()
    {
        var b = new VB();
        // front fairing: lofted nose around the handlebar and the single front wheel
        Profile nose = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float t = Mathf.InverseLerp(0.55f, 1.35f, z);
            half = Mathf.Lerp(0.62f, 0.22f, t * t);
            yb = 0.32f + 0.1f * t; ybelt = Mathf.Lerp(1.05f, 0.7f, t); ytop = ybelt + 0.03f; gh = false;
        };
        Loft(b, 0.55f, 1.35f, 8, nose);
        // cabin floor and rear body
        b.Box(new Vector3(0f, 0.42f, -0.45f), new Vector3(1.3f, 0.2f, 2.0f), Body);
        b.Box(new Vector3(0f, 0.75f, -1.3f), new Vector3(1.3f, 0.5f, 0.3f), Body);                         // engine cover behind the seat
        b.Box(new Vector3(0f, 0.72f, -0.75f), new Vector3(1.16f, 0.12f, 0.55f), Inside);                    // passenger seat
        b.Box(new Vector3(0f, 1.0f, -1.0f), new Vector3(1.16f, 0.45f, 0.08f), Inside);
        b.Box(new Vector3(0f, 0.85f, 0.25f), new Vector3(0.4f, 0.1f, 0.35f), Inside);                       // driver seat
        // windscreen, frame posts and the canvas hood
        b.Quad(new Vector3(-0.6f, 1.05f, 0.62f), new Vector3(0.6f, 1.05f, 0.62f), new Vector3(0.58f, 1.6f, 0.52f), new Vector3(-0.58f, 1.6f, 0.52f), Glass, Vector3.forward);
        foreach (var p in new[] { new Vector3(-0.64f, 0, 0.55f), new Vector3(0.64f, 0, 0.55f), new Vector3(-0.64f, 0, -1.3f), new Vector3(0.64f, 0, -1.3f) })
            b.Box(new Vector3(p.x, 1.15f, p.z), new Vector3(0.04f, 0.9f, 0.04f), Trim);
        Profile hood = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            half = 0.68f; yb = 1.55f; ybelt = 1.62f; ytop = 1.72f + 0.05f * Mathf.Sin(Mathf.InverseLerp(-1.4f, 0.6f, z) * Mathf.PI); gh = false;
        };
        var hb = new VB();
        Loft(hb, -1.42f, 0.62f, 8, hood);
        int off = b.v.Count;
        for (int i = 0; i < hb.v.Count; i++) b.V(hb.v[i], Accent);
        foreach (int i in hb.t) b.t.Add(i + off);
        // wheels
        b.Wheel(new Vector3(0f, 0.22f, 1.15f), 0.22f, 0.12f, 12);
        foreach (float x in new[] { -0.62f, 0.62f }) b.Wheel(new Vector3(x, 0.22f, -0.75f), 0.22f, 0.13f, 12);
        b.Lamp(new Vector3(0f, 0.9f, 1.33f), Vector3.forward, 0.18f, 0.18f, Head);
        foreach (float x in new[] { -0.5f, 0.5f }) b.Lamp(new Vector3(x, 0.65f, -1.46f), Vector3.back, 0.12f, 0.1f, Tail);
        b.Box(new Vector3(0f, 0.55f, -1.47f), new Vector3(0.4f, 0.12f, 0.01f), Plate);
        return b.Build("Auto");
    }

    // ------------------------------------------------------------------ goods truck

    /// <summary>The truck driver's H-point (right-hand drive); the cleaner sits mirrored on the left.</summary>
    public static readonly Vector3 TruckSeat = new Vector3(0.55f, 1.75f, 3.45f);

    /// <summary>The Tata / Ashok Leyland style goods truck: a flat-fronted cab, painted visor, high load body; tarpaulin when covered.</summary>
    public static Mesh Truck(bool covered)
    {
        var b = new VB();
        const float hz = 4.3f;
        // cab: rounded box with a sloping lower front, big split windscreen
        Profile cab = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float t = Mathf.InverseLerp(2.6f, hz, z);
            half = 1.18f * Mathf.Sqrt(Mathf.Max(0.76f, 1f - Mathf.Pow(t, 10f)));            // flat front, chamfered corners
            yb = 0.75f; ybelt = Mathf.Lerp(1.75f, 1.65f, t); ytop = Mathf.Lerp(2.85f, 2.6f, Mathf.Pow(t, 3f)); gh = z > 2.75f && z < 4.15f;
        };
        Loft(b, 2.55f, hz, 12, cab, 0.94f, true);
        b.Quad(new Vector3(-0.98f, 1.8f, hz + 0.01f), new Vector3(0.98f, 1.8f, hz + 0.01f), new Vector3(0.94f, 2.5f, hz - 0.1f), new Vector3(-0.94f, 2.5f, hz - 0.1f), Glass, Vector3.forward);
        // cab: dashboard, wheel on the right, the driver's and the cleaner's seats
        b.Box(new Vector3(0f, 1.62f, hz - 0.32f), new Vector3(2.1f, 0.3f, 0.3f), Inside);
        b.Lamp(new Vector3(TruckSeat.x, TruckSeat.y + 0.25f, TruckSeat.z + 0.5f), new Vector3(0f, 0.6f, -1f).normalized, 0.44f, 0.44f, Trim);
        foreach (float sx in new[] { -TruckSeat.x, TruckSeat.x })
        {
            b.Box(new Vector3(sx, TruckSeat.y - 0.13f, TruckSeat.z + 0.08f), new Vector3(0.5f, 0.12f, 0.5f), Inside);
            b.Box(new Vector3(sx, TruckSeat.y + 0.28f, TruckSeat.z - 0.24f), new Vector3(0.5f, 0.7f, 0.12f), Inside, Quaternion.Euler(-10f, 0f, 0f));
        }
        b.Box(new Vector3(0f, 2.68f, hz - 0.02f), new Vector3(2.04f, 0.22f, 0.35f), Accent, Quaternion.Euler(-12f, 0f, 0f));  // painted visor
        b.Box(new Vector3(0f, 1.25f, hz + 0.02f), new Vector3(1.3f, 0.45f, 0.05f), Chrome);                                   // grille
        b.Box(new Vector3(0f, 0.72f, hz + 0.02f), new Vector3(2.1f, 0.3f, 0.16f), Trim);                                       // bumper
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Lamp(new Vector3(sgn * 0.85f, 1.05f, hz + 0.05f), Vector3.forward, 0.28f, 0.22f, Head);
            b.Box(new Vector3(sgn * 1.32f, 2.0f, hz - 0.3f), new Vector3(0.06f, 0.4f, 0.2f), Trim);                            // mirror
        }
        b.Box(new Vector3(0f, 0.52f, hz + 0.11f), new Vector3(0.52f, 0.12f, 0.01f), Plate);
        // chassis and load body (wooden sides painted, sometimes a tarpaulin over the load)
        b.Box(new Vector3(0f, 0.75f, -0.4f), new Vector3(1.4f, 0.28f, 7.6f), Trim);
        b.Box(new Vector3(0f, 1.05f, -1.55f), new Vector3(2.46f, 0.12f, 5.6f), Cargo);
        foreach (float sgn in new[] { -1f, 1f }) b.Box(new Vector3(sgn * 1.2f, 1.75f, -1.55f), new Vector3(0.08f, 1.3f, 5.6f), Cargo);
        b.Box(new Vector3(0f, 1.75f, -4.32f), new Vector3(2.46f, 1.3f, 0.08f), Cargo);
        b.Box(new Vector3(0f, 2.0f, 1.25f), new Vector3(2.46f, 1.8f, 0.1f), Cargo);                                            // head board
        if (covered)
        {
            Profile tarp = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
            { half = 1.2f; yb = 2.3f; ybelt = 2.45f; ytop = 3.25f; gh = false; };
            var tb = new VB(); Loft(tb, -4.3f, 1.2f, 6, tarp, 0.7f);
            int off = b.v.Count;
            for (int i = 0; i < tb.v.Count; i++) b.V(tb.v[i], Accent);
            foreach (int i in tb.t) b.t.Add(i + off);
        }
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Lamp(new Vector3(sgn * 0.95f, 0.9f, -4.37f), Vector3.back, 0.22f, 0.16f, Tail);
            b.Box(new Vector3(sgn * 1.05f, 0.75f, -4.3f), new Vector3(0.36f, 0.42f, 0.02f), Trim);                             // mud flaps
        }
        b.Box(new Vector3(0f, 0.95f, -4.37f), new Vector3(0.52f, 0.14f, 0.01f), Plate);
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Wheel(new Vector3(sgn * 1.0f, 0.52f, 3.1f), 0.52f, 0.28f, 14);
            b.Wheel(new Vector3(sgn * 0.88f, 0.52f, -2.4f), 0.52f, 0.26f, 14, true);
        }
        return b.Build(covered ? "Truck_Tarp" : "Truck_Open");
    }

    // ------------------------------------------------------------------ bus

    /// <summary>The bus driver's H-point and the passenger rows (front row, back row, pitch along z) of VehicleKit.Bus.</summary>
    public static readonly Vector3 BusSeat = new Vector3(0.75f, 1.45f, 4.5f);
    public const float BusRowFront = 3.3f, BusRowBack = -4.5f, BusRowPitch = 0.78f;

    public static Mesh Bus()
    {
        var b = new VB();
        const float hz = 5.5f;
        Profile body = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float endF = Mathf.Abs(z) / hz;
            half = 1.25f * Mathf.Sqrt(Mathf.Max(0.74f, 1f - Mathf.Pow(endF, 20f)));         // flat ends, chamfered corners
            yb = 0.45f; ybelt = 1.75f; ytop = 3.05f; gh = Mathf.Abs(z) < hz - 0.25f;
        };
        Loft(b, -hz, hz, 16, body, 0.98f, true);
        b.Quad(new Vector3(-1.0f, 1.6f, hz + 0.01f), new Vector3(1.0f, 1.6f, hz + 0.01f), new Vector3(0.98f, 2.75f, hz - 0.03f), new Vector3(-0.98f, 2.75f, hz - 0.03f), Glass, Vector3.forward);
        // saloon: dashboard, the driver's wheel on the right, rows of 2 + 2 seat backs (what shows above the window line)
        b.Box(new Vector3(0f, 1.55f, hz - 0.35f), new Vector3(2.3f, 0.4f, 0.35f), Inside);
        b.Lamp(new Vector3(BusSeat.x, BusSeat.y + 0.25f, BusSeat.z + 0.5f), new Vector3(0f, 0.7f, -1f).normalized, 0.5f, 0.5f, Trim);
        b.Box(new Vector3(BusSeat.x, BusSeat.y + 0.3f, BusSeat.z - 0.25f), new Vector3(0.5f, 0.7f, 0.12f), Inside);
        for (float z = BusRowFront; z >= BusRowBack - 0.01f; z -= BusRowPitch)
            foreach (float sx in new[] { -0.695f, 0.695f })
                b.Box(new Vector3(sx, 1.82f, z - 0.27f), new Vector3(0.88f, 0.7f, 0.1f), Inside);
        b.Box(new Vector3(0f, 2.9f, hz + 0.01f), new Vector3(1.8f, 0.22f, 0.04f), Head);                                      // destination board glows
        foreach (float sgn in new[] { -1f, 1f })
        {
            EndLamp(b, body, -hz, hz, 16, sgn * 0.82f, 0.95f, 1, 0.3f, 0.2f, Head);
            EndLamp(b, body, -hz, hz, 16, sgn * 0.86f, 1.0f, -1, 0.25f, 0.25f, Tail);
            b.Wheel(new Vector3(sgn * 1.05f, 0.5f, 3.3f), 0.5f, 0.28f, 14);
            b.Wheel(new Vector3(sgn * 0.92f, 0.5f, -3.0f), 0.5f, 0.26f, 14, true);
        }
        // the livery stripe along the full-width part of the sides (at the chamfered corners it stood out in the air)
        float stripeZ = SurfZ(body, -hz, hz, 16, 1.24f, 1, out _);
        b.Box(new Vector3(0f, 1.2f, 0f), new Vector3(2.52f, 0.2f, stripeZ * 2f), Accent);
        b.Box(new Vector3(0f, 0.7f, hz - 0.02f), new Vector3(HalfAt(body, -hz, hz, 16, hz - 0.14f) * 2f, 0.3f, 0.16f), Trim);
        return b.Build("Bus");
    }

    // ------------------------------------------------------------------ AC coach and sleeper

    /// <summary>The AC coach's driver H-point and its passenger rows (front, back, pitch): the floor is high over the luggage bays.</summary>
    public static readonly Vector3 CoachSeat = new Vector3(0.75f, 1.55f, 5.05f);
    public const float CoachRowFront = 3.9f, CoachRowBack = -4.9f, CoachRowPitch = 0.82f, CoachHip = 1.95f;

    /// <summary>
    /// The premium AC coach (Shivneri / Shivshahi / a private Volvo-style coach), 12 m: a tall body over luggage bays, a big
    /// raked windscreen, one continuous tinted window band down each side (passengers show through it), a roof AC pod, the
    /// engine at the back; 2 + 2 reclining seats on a high floor.
    /// </summary>
    public static Mesh Coach()
    {
        var b = new VB();
        const float hz = 6.0f;
        Profile body = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float endF = Mathf.Abs(z) / hz;
            half = 1.27f * Mathf.Sqrt(Mathf.Max(0.74f, 1f - Mathf.Pow(endF, 18f)));         // flat ends, chamfered corners
            float nose = Mathf.Clamp01((z - (hz - 0.9f)) / 0.9f);                                    // the roof curves down to the windscreen
            yb = 0.38f; ybelt = 1.58f; ytop = Mathf.Lerp(3.45f, 3.25f, nose * nose); gh = z > -hz + 0.35f && z < hz - 0.35f;
        };
        Loft(b, -hz, hz, 20, body, 0.97f, true);
        // the raked windscreen, down to just above the bumper
        b.Quad(new Vector3(-1.02f, 1.15f, hz + 0.02f), new Vector3(1.02f, 1.15f, hz + 0.02f), new Vector3(1.0f, 3.05f, hz - 0.45f), new Vector3(-1.0f, 3.05f, hz - 0.45f), Glass, Vector3.forward);
        b.Box(new Vector3(0f, 3.12f, hz - 0.5f), new Vector3(1.9f, 0.18f, 0.06f), Head);                                     // LED destination strip
        // cab: dashboard, wheel on the right, the driver's seat; the saloon's seat backs on the high floor
        b.Box(new Vector3(0f, 1.3f, hz - 0.55f), new Vector3(2.3f, 0.35f, 0.4f), Inside);
        b.Lamp(new Vector3(CoachSeat.x, CoachSeat.y + 0.25f, CoachSeat.z + 0.5f), new Vector3(0f, 0.6f, -1f).normalized, 0.5f, 0.5f, Trim);
        b.Box(new Vector3(CoachSeat.x, CoachSeat.y + 0.3f, CoachSeat.z - 0.25f), new Vector3(0.5f, 0.7f, 0.12f), Inside);
        b.Box(new Vector3(0f, 1.42f, -0.4f), new Vector3(2.4f, 0.04f, 9.4f), Inside);                                         // the raised floor
        for (float z = CoachRowFront; z >= CoachRowBack - 0.01f; z -= CoachRowPitch)
            foreach (float sx in new[] { -0.7f, 0.7f })
                b.Box(new Vector3(sx, 2.12f, z - 0.3f), new Vector3(0.9f, 0.82f, 0.12f), Inside, Quaternion.Euler(-9f, 0f, 0f));
        // roof AC pod, luggage-bay doors, lamps, bumpers, wheels
        b.Box(new Vector3(0f, 3.58f, -0.8f), new Vector3(1.9f, 0.28f, 3.6f), Trim);
        b.Box(new Vector3(0f, 3.49f, -0.8f), new Vector3(2.05f, 0.1f, 3.8f), Body);
        foreach (float sgn in new[] { -1f, 1f })
        {
            for (float z = -2.6f; z <= 2.0f; z += 1.55f)
                b.Box(new Vector3(sgn * 1.275f, 0.9f, z), new Vector3(0.02f, 0.75f, 1.4f), Trim);                            // bay doors (dark seams)
            b.Box(new Vector3(sgn * 1.276f, 1.48f, 0f), new Vector3(0.02f, 0.07f, SurfZ(body, -hz, hz, 20, 1.265f, 1, out _) * 2f), Accent);   // a livery line under the glass
            EndLamp(b, body, -hz, hz, 20, sgn * 0.8f, 0.85f, 1, 0.42f, 0.16f, Head);
            EndLamp(b, body, -hz, hz, 20, sgn * 0.96f, 1.6f, -1, 0.18f, 0.9f, Tail);                                         // tall rear lamps
            b.Wheel(new Vector3(sgn * 1.06f, 0.5f, 4.3f), 0.5f, 0.3f, 16);
            b.Wheel(new Vector3(sgn * 0.93f, 0.5f, -2.9f), 0.5f, 0.28f, 16, true);
        }
        b.Box(new Vector3(0f, 0.55f, hz - 0.02f), new Vector3(HalfAt(body, -hz, hz, 20, hz - 0.14f) * 2f, 0.32f, 0.16f), Trim);
        b.Box(new Vector3(0f, 0.55f, -hz + 0.02f), new Vector3(HalfAt(body, -hz, hz, 20, hz - 0.14f) * 2f, 0.32f, 0.16f), Trim);
        b.Box(new Vector3(0f, 2.3f, -hz - 0.03f), new Vector3(1.8f, 0.9f, 0.04f), Accent);                                    // engine-bay grille panel
        return b.Build("Coach");
    }

    /// <summary>The sleeper's driver H-point; its berth windows (curtains drawn) are opaque, only the cab shows through glass.</summary>
    public static readonly Vector3 SleeperSeat = new Vector3(0.75f, 1.5f, 5.0f);

    /// <summary>
    /// The AC sleeper coach (Shayanyaan / a private sleeper), 12 m and tall: two rows of small berth windows down each side
    /// (lower and upper berths, curtains drawn), a glazed cab at the front, roof AC pod, luggage bays, rear engine.
    /// </summary>
    public static Mesh Sleeper()
    {
        var b = new VB();
        const float hz = 6.0f;
        Profile body = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float endF = Mathf.Abs(z) / hz;
            half = 1.27f * Mathf.Sqrt(Mathf.Max(0.74f, 1f - Mathf.Pow(endF, 18f)));         // flat ends, chamfered corners
            float nose = Mathf.Clamp01((z - (hz - 0.8f)) / 0.8f);
            yb = 0.38f; ybelt = 1.5f; ytop = Mathf.Lerp(3.75f, 3.5f, nose * nose); gh = z > hz - 1.7f && z < hz - 0.3f;   // glass only by the cab
        };
        Loft(b, -hz, hz, 20, body, 0.97f, true);
        b.Quad(new Vector3(-1.02f, 1.15f, hz + 0.02f), new Vector3(1.02f, 1.15f, hz + 0.02f), new Vector3(1.0f, 3.0f, hz - 0.4f), new Vector3(-1.0f, 3.0f, hz - 0.4f), Glass, Vector3.forward);
        b.Box(new Vector3(0f, 3.3f, hz - 0.35f), new Vector3(1.9f, 0.2f, 0.06f), Head);                                      // LED destination strip
        b.Box(new Vector3(0f, 1.3f, hz - 0.55f), new Vector3(2.3f, 0.35f, 0.4f), Inside);
        b.Lamp(new Vector3(SleeperSeat.x, SleeperSeat.y + 0.25f, SleeperSeat.z + 0.5f), new Vector3(0f, 0.6f, -1f).normalized, 0.5f, 0.5f, Trim);
        b.Box(new Vector3(SleeperSeat.x, SleeperSeat.y + 0.3f, SleeperSeat.z - 0.25f), new Vector3(0.5f, 0.7f, 0.12f), Inside);
        // berth windows: lower and upper rows, curtains drawn (dark panels with a light frame)
        foreach (float sgn in new[] { -1f, 1f })
        {
            for (float z = 3.6f; z >= -5.0f; z -= 1.9f)
                foreach (float y in new[] { 1.75f, 2.95f })
                {
                    b.Box(new Vector3(sgn * 1.276f, y, z), new Vector3(0.02f, 0.62f, 1.55f), Chrome);                      // frame
                    b.Box(new Vector3(sgn * 1.284f, y, z), new Vector3(0.02f, 0.52f, 1.42f), Inside);                       // curtained glass
                }
            b.Box(new Vector3(sgn * 1.28f, 2.35f, 0f), new Vector3(0.02f, 0.16f, SurfZ(body, -hz, hz, 20, 1.265f, 1, out _) * 2f), Accent);   // livery band between the decks
            for (float z = -2.6f; z <= 2.0f; z += 1.55f)
                b.Box(new Vector3(sgn * 1.275f, 0.85f, z), new Vector3(0.02f, 0.7f, 1.4f), Trim);                             // luggage bay doors
            EndLamp(b, body, -hz, hz, 20, sgn * 0.8f, 0.85f, 1, 0.42f, 0.16f, Head);
            EndLamp(b, body, -hz, hz, 20, sgn * 0.96f, 1.7f, -1, 0.18f, 1.0f, Tail);
            b.Wheel(new Vector3(sgn * 1.06f, 0.5f, 4.3f), 0.5f, 0.3f, 16);
            b.Wheel(new Vector3(sgn * 0.93f, 0.5f, -2.9f), 0.5f, 0.28f, 16, true);
        }
        b.Box(new Vector3(0f, 3.88f, -0.8f), new Vector3(1.9f, 0.28f, 3.6f), Trim);                                           // roof AC pod
        b.Box(new Vector3(0f, 0.55f, hz - 0.02f), new Vector3(HalfAt(body, -hz, hz, 20, hz - 0.14f) * 2f, 0.32f, 0.16f), Trim);
        b.Box(new Vector3(0f, 0.55f, -hz + 0.02f), new Vector3(HalfAt(body, -hz, hz, 20, hz - 0.14f) * 2f, 0.32f, 0.16f), Trim);
        b.Box(new Vector3(0f, 2.4f, -hz - 0.03f), new Vector3(1.8f, 0.9f, 0.04f), Accent);
        return b.Build("Sleeper");
    }

    // ------------------------------------------------------------------ tractor with trolley

    public static Mesh Tractor()
    {
        var b = new VB();
        Profile bonnet = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float t = Mathf.InverseLerp(0.2f, 1.9f, z);
            half = Mathf.Lerp(0.42f, 0.36f, t); yb = 0.75f; ybelt = Mathf.Lerp(1.45f, 1.3f, t); ytop = ybelt + 0.06f; gh = false;
        };
        Loft(b, 0.2f, 1.9f, 8, bonnet);
        b.Box(new Vector3(0f, 1.25f, 1.92f), new Vector3(0.6f, 0.4f, 0.04f), Chrome);
        b.Box(new Vector3(0f, 1.05f, -0.2f), new Vector3(0.8f, 0.5f, 0.9f), Body);
        b.Box(new Vector3(0f, 1.45f, -0.5f), new Vector3(0.45f, 0.1f, 0.4f), Inside);              // seat
        b.Box(new Vector3(0f, 1.7f, 0.35f), new Vector3(0.05f, 0.5f, 0.05f), Trim);               // steering column
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Wheel(new Vector3(sgn * 0.95f, 0.72f, -0.3f), 0.72f, 0.42f, 16);
            b.Wheel(new Vector3(sgn * 0.72f, 0.4f, 1.45f), 0.4f, 0.2f, 12);
            b.Box(new Vector3(sgn * 0.95f, 1.5f, -0.3f), new Vector3(0.5f, 0.06f, 1.4f), Body);   // mudguards
            b.Lamp(new Vector3(sgn * 0.35f, 1.3f, 1.93f), Vector3.forward, 0.16f, 0.16f, Head);
        }
        // trolley on a draw bar, loaded
        b.Box(new Vector3(0f, 0.7f, -1.4f), new Vector3(0.1f, 0.1f, 1.0f), Trim);
        b.Box(new Vector3(0f, 1.05f, -3.3f), new Vector3(1.9f, 0.12f, 3.2f), Accent);
        foreach (float sgn in new[] { -1f, 1f }) b.Box(new Vector3(sgn * 0.93f, 1.4f, -3.3f), new Vector3(0.06f, 0.6f, 3.2f), Accent);
        b.Box(new Vector3(0f, 1.4f, -4.88f), new Vector3(1.9f, 0.6f, 0.06f), Accent);
        b.Box(new Vector3(0f, 1.6f, -3.3f), new Vector3(1.8f, 0.9f, 3.1f), Cargo);                // the load (cane, cotton, fodder)
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Wheel(new Vector3(sgn * 0.98f, 0.42f, -3.4f), 0.42f, 0.25f, 12);
            b.Lamp(new Vector3(sgn * 0.8f, 1.1f, -4.92f), Vector3.back, 0.14f, 0.12f, Tail);
        }
        return b.Build("Tractor");
    }

    // ------------------------------------------------------------------ motorbike with rider

    public static Mesh Bike()
    {
        var b = new VB();
        b.Wheel(new Vector3(0f, 0.3f, 0.68f), 0.3f, 0.1f, 14);
        b.Wheel(new Vector3(0f, 0.3f, -0.68f), 0.3f, 0.11f, 14);
        Profile tank = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float t = Mathf.InverseLerp(-0.75f, 0.55f, z);
            half = Mathf.Lerp(0.1f, 0.17f, Mathf.Sin(t * Mathf.PI)); yb = 0.45f; ybelt = Mathf.Lerp(0.82f, 0.92f, Mathf.Sin(t * Mathf.PI)); ytop = ybelt + 0.03f; gh = false;
        };
        Loft(b, -0.75f, 0.55f, 8, tank);
        b.Box(new Vector3(0f, 0.92f, -0.35f), new Vector3(0.26f, 0.08f, 0.55f), Inside);                 // seat
        b.Box(new Vector3(0f, 0.55f, 0.6f), new Vector3(0.05f, 0.55f, 0.05f), Chrome, Quaternion.Euler(-25f, 0f, 0f));   // fork
        b.Box(new Vector3(0f, 1.0f, 0.5f), new Vector3(0.62f, 0.03f, 0.03f), Trim);                       // handlebar
        b.Lamp(new Vector3(0f, 0.95f, 0.62f), Vector3.forward, 0.16f, 0.16f, Head);
        b.Lamp(new Vector3(0f, 0.75f, -0.82f), Vector3.back, 0.1f, 0.06f, Tail);
        b.Box(new Vector3(0.15f, 0.4f, -0.45f), new Vector3(0.08f, 0.08f, 0.6f), Chrome);                  // silencer
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Box(new Vector3(sgn * 0.17f, 0.42f, -0.1f), new Vector3(0.12f, 0.03f, 0.05f), Trim);           // rider's foot pegs
            b.Box(new Vector3(sgn * 0.19f, 0.5f, -0.5f), new Vector3(0.1f, 0.03f, 0.05f), Trim);             // pillion's pegs
            b.Box(new Vector3(sgn * 0.33f, 1.02f, 0.48f), new Vector3(0.1f, 0.04f, 0.04f), Inside);          // grips
        }
        b.Box(new Vector3(0f, 0.98f, -0.78f), new Vector3(0.3f, 0.03f, 0.16f), Chrome);                    // grab rail
        // the rider and the pillion are people (Occupants), not part of the bike
        return b.Build("Bike");
    }

    // ------------------------------------------------------------------ tow truck

    /// <summary>The tow-van driver's H-point; the mechanic sits mirrored on the left.</summary>
    public static readonly Vector3 TowSeat = new Vector3(0.5f, 1.6f, 2.3f);

    public static Mesh TowTruck()
    {
        var b = new VB();
        const float hz = 3.2f;
        Profile cab = (float z, out float yb, out float ybelt, out float ytop, out float half, out bool gh) =>
        {
            float t = Mathf.InverseLerp(1.4f, hz, z);
            half = 1.1f * Mathf.Sqrt(Mathf.Max(0.76f, 1f - Mathf.Pow(t, 10f)));             // flat front, chamfered corners
            yb = 0.7f; ybelt = 1.6f; ytop = Mathf.Lerp(2.6f, 2.4f, t * t * t); gh = z > 1.55f && z < 3.05f;
        };
        Loft(b, 1.35f, hz, 10, cab, 0.94f, true);
        b.Box(new Vector3(0f, 1.15f, hz + 0.02f), new Vector3(1.2f, 0.4f, 0.05f), Chrome);
        b.Box(new Vector3(0f, 1.5f, hz - 0.3f), new Vector3(2.0f, 0.28f, 0.3f), Inside);                    // dashboard
        b.Lamp(new Vector3(TowSeat.x, TowSeat.y + 0.24f, TowSeat.z + 0.5f), new Vector3(0f, 0.6f, -1f).normalized, 0.42f, 0.42f, Trim);
        foreach (float sx in new[] { -TowSeat.x, TowSeat.x })
            b.Box(new Vector3(sx, TowSeat.y + 0.26f, TowSeat.z - 0.24f), new Vector3(0.48f, 0.68f, 0.12f), Inside, Quaternion.Euler(-10f, 0f, 0f));
        b.Box(new Vector3(0f, 0.7f, hz + 0.02f), new Vector3(1.94f, 0.3f, 0.16f), Trim);
        foreach (float sgn in new[] { -1f, 1f }) b.Lamp(new Vector3(sgn * 0.74f, 1.0f, hz + 0.02f), Vector3.forward, 0.26f, 0.2f, Head);
        b.Box(new Vector3(0f, 2.72f, 2.1f), new Vector3(1.3f, 0.12f, 0.25f), Tail);                     // amber beacon bar (lit at night)
        b.Box(new Vector3(0f, 0.75f, -1.2f), new Vector3(1.3f, 0.28f, 5.0f), Trim);
        b.Box(new Vector3(0f, 1.05f, -1.4f), new Vector3(2.3f, 0.14f, 4.4f), Accent);                    // deck
        // the boom: a strong arm leaning back over the tail, and the hook
        b.Box(new Vector3(0f, 2.15f, -2.2f), new Vector3(0.32f, 0.32f, 3.6f), Accent, Quaternion.Euler(-18f, 0f, 0f));
        b.Box(new Vector3(0f, 1.6f, -0.6f), new Vector3(0.5f, 1.1f, 0.5f), Accent);
        b.Box(new Vector3(0f, 1.95f, -4.0f), new Vector3(0.05f, 1.2f, 0.05f), Trim);
        b.Box(new Vector3(0f, 1.35f, -4.0f), new Vector3(0.4f, 0.18f, 0.18f), Chrome);
        foreach (float sgn in new[] { -1f, 1f })
        {
            b.Wheel(new Vector3(sgn * 0.98f, 0.48f, 2.1f), 0.48f, 0.26f, 14);
            b.Wheel(new Vector3(sgn * 0.86f, 0.48f, -2.2f), 0.48f, 0.24f, 14, true);
            b.Lamp(new Vector3(sgn * 0.95f, 0.9f, -3.72f), Vector3.back, 0.2f, 0.15f, Tail);
        }
        return b.Build("TowTruck");
    }

    // ------------------------------------------------------------------ palette

    /// <summary>A Cells x 1 texture: one flat colour per cell.</summary>
    public static Texture2D Palette(Color body, Color accent, Color cargo)
    {
        var cells = new Color[Cells];
        cells[Body] = body; cells[Glass] = new Color(0.10f, 0.14f, 0.18f); cells[Tyre] = new Color(0.06f, 0.06f, 0.06f);
        cells[Head] = new Color(0.85f, 0.85f, 0.78f); cells[Tail] = new Color(0.55f, 0.05f, 0.04f); cells[Accent] = accent;
        cells[Chrome] = new Color(0.78f, 0.79f, 0.80f); cells[Plate] = new Color(0.95f, 0.93f, 0.85f); cells[Trim] = new Color(0.12f, 0.12f, 0.13f);
        cells[Inside] = new Color(0.20f, 0.18f, 0.17f); cells[Rim] = new Color(0.62f, 0.63f, 0.65f); cells[Cargo] = cargo;
        var tex = new Texture2D(Cells, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "VehiclePalette" };
        tex.SetPixels(cells); tex.Apply(false, true);
        return tex;
    }

    /// <summary>Emission: only the lamps light up at night.</summary>
    public static Texture2D EmissionPalette()
    {
        var cells = new Color[Cells];
        cells[Head] = new Color(1f, 0.95f, 0.78f); cells[Tail] = new Color(1f, 0.1f, 0.05f);
        var tex = new Texture2D(Cells, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "VehicleEmission" };
        tex.SetPixels(cells); tex.Apply(false, true);
        return tex;
    }
}
