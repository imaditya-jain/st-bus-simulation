using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Mesh building at run time (and in the editor): vertices, UVs and one triangle list per material.
/// Shared by the world streamer (road chunks, bridges, villages) and the editor builders.
/// </summary>
public class MeshKit
{
    public readonly List<Vector3> v = new List<Vector3>(1024);
    public readonly List<Vector2> uv = new List<Vector2>(1024);
    public readonly List<Color32> col = new List<Color32>();
    readonly List<Vector3> nrm = new List<Vector3>();     // explicit normals (zero = work it out from the faces)
    public readonly List<int>[] tris;
    public Matrix4x4 m = Matrix4x4.identity;
    bool colours;

    public MeshKit(int subs)
    {
        tris = new List<int>[subs];
        for (int i = 0; i < subs; i++) tris[i] = new List<int>(2048);
    }

    public int Count => v.Count;
    public bool Empty => v.Count == 0;

    public void Clear()
    {
        v.Clear(); uv.Clear(); col.Clear(); nrm.Clear(); colours = false;
        foreach (var t in tris) t.Clear();
        m = Matrix4x4.identity;
    }

    int Add(Vector3 p, Vector2 u)
    {
        v.Add(m.MultiplyPoint3x4(p)); uv.Add(u);
        if (colours) col.Add(new Color32(255, 255, 255, 255));
        return v.Count - 1;
    }

    /// <summary>Vertex colours for the next vertices (used by the tree and vegetation meshes for wind weights).</summary>
    public void UseColours() { if (!colours) { colours = true; while (col.Count < v.Count) col.Add(new Color32(255, 255, 255, 255)); } }
    public void SetLastColour(Color32 c, int count) { for (int i = v.Count - count; i < v.Count; i++) col[i] = c; }

    /// <summary>Foliage: the last `count` vertices get normals pointing away from `centre` (bent a little upwards), so a
    /// mass of leaf cards lights like one rounded bush instead of flat cards.</summary>
    public void NormalsAwayFrom(Vector3 centre, int count, float up = 0.35f)
    {
        var c = m.MultiplyPoint3x4(centre);
        while (nrm.Count < v.Count) nrm.Add(Vector3.zero);
        for (int i = v.Count - count; i < v.Count; i++)
        {
            var d = v[i] - c;
            nrm[i] = (d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.up) + Vector3.up * up;
            nrm[i] = nrm[i].normalized;
        }
    }

    /// <summary>Quad a-b-c-d listed counter-clockwise as seen from the visible side (a bottom-left, b bottom-right, c top-right, d top-left).</summary>
    public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvMin, Vector2 uvMax)
    {
        int s = Add(a, uvMin); Add(b, new Vector2(uvMax.x, uvMin.y)); Add(c, uvMax); Add(d, new Vector2(uvMin.x, uvMax.y));
        var t = tris[sub];
        t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s); t.Add(s + 3); t.Add(s + 2);
    }

    public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Quad(sub, a, b, c, d, Vector2.zero, Vector2.one);

    /// <summary>Double-sided quad (leaf cards, wires seen from both sides).</summary>
    public void Quad2(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvMin, Vector2 uvMax)
    {
        Quad(sub, a, b, c, d, uvMin, uvMax);
        Quad(sub, b, a, d, c, new Vector2(uvMax.x, uvMin.y), new Vector2(uvMin.x, uvMax.y));
    }

    public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
    {
        int s = Add(a, Vector2.zero); Add(b, Vector2.right); Add(c, Vector2.up);
        tris[sub].Add(s); tris[sub].Add(s + 2); tris[sub].Add(s + 1);
    }

    /// <summary>An oriented box (6 faces). UVs tile per metre when uvScale > 0.</summary>
    public void Box(int sub, Vector3 centre, Quaternion rot, Vector3 size, float uvScale = 0f)
    {
        var h = size * 0.5f;
        Vector3 P(float x, float y, float z) => centre + rot * new Vector3(x * h.x, y * h.y, z * h.z);
        Vector2 U(float a, float b) => uvScale > 0f ? new Vector2(a * uvScale, b * uvScale) : new Vector2(a, b);
        // front (+z), back, left, right, top, bottom
        Quad(sub, P(1, -1, 1), P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), Vector2.zero, uvScale > 0f ? U(size.x, size.y) : Vector2.one);
        Quad(sub, P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), Vector2.zero, uvScale > 0f ? U(size.x, size.y) : Vector2.one);
        Quad(sub, P(-1, -1, 1), P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), Vector2.zero, uvScale > 0f ? U(size.z, size.y) : Vector2.one);
        Quad(sub, P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), Vector2.zero, uvScale > 0f ? U(size.z, size.y) : Vector2.one);
        Quad(sub, P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector2.zero, uvScale > 0f ? U(size.x, size.z) : Vector2.one);
        Quad(sub, P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), P(-1, -1, -1), Vector2.zero, uvScale > 0f ? U(size.x, size.z) : Vector2.one);
    }

    /// <summary>A box spanning two points (a beam, a wire, a rail), with a square cross-section of `thick`.</summary>
    public void Beam(int sub, Vector3 a, Vector3 b, float thick, float height = -1f)
    {
        var d = b - a; float len = d.magnitude;
        if (len < 1e-4f) return;
        Box(sub, (a + b) * 0.5f, Quaternion.LookRotation(d / len, Mathf.Abs(d.y / len) > 0.95f ? Vector3.forward : Vector3.up), new Vector3(thick, height > 0f ? height : thick, len));
    }

    /// <summary>A tapered tube from a (radius r0) to b (radius r1), capped at the top. u around, v along (per metre).</summary>
    public void Tube(int sub, Vector3 a, Vector3 b, float r0, float r1, int sides, float vScale = 1f, bool cap = true)
    {
        var axis = b - a; float len = axis.magnitude;
        if (len < 1e-4f) return;
        var dir = axis / len;
        var side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        var up = Vector3.Cross(side, dir);
        int start = v.Count;
        for (int k = 0; k <= sides; k++)
        {
            float ang = k / (float)sides * Mathf.PI * 2f;
            var n = side * Mathf.Cos(ang) + up * Mathf.Sin(ang);
            Add(a + n * r0, new Vector2(k / (float)sides, 0f));
            Add(b + n * r1, new Vector2(k / (float)sides, len * vScale));
        }
        var t = tris[sub];
        for (int k = 0; k < sides; k++)
        {
            int a0 = start + 2 * k, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
            t.Add(a0); t.Add(b0); t.Add(a1); t.Add(b0); t.Add(b1); t.Add(a1);
        }
        if (cap && r1 > 0.001f)
        {
            int c = Add(b, new Vector2(0.5f, len * vScale));
            for (int k = 0; k < sides; k++) { t.Add(c); t.Add(start + 2 * k + 3); t.Add(start + 2 * k + 1); }
        }
    }

    /// <summary>A vertical cylinder (post, pier) standing on `foot`.</summary>
    public void Post(int sub, Vector3 foot, float height, float radius, int sides = 8) => Tube(sub, foot, foot + Vector3.up * height, radius, radius, sides);

    public Mesh ToMesh(string name, bool readable = false)
    {
        var mesh = new Mesh { name = name };
        if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        if (colours && col.Count == v.Count) mesh.SetColors(col);
        int used = 0;
        foreach (var t in tris) if (t.Count > 0) used++;
        mesh.subMeshCount = tris.Length;
        for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i, false);
        mesh.RecalculateNormals();
        if (nrm.Count > 0)
        {
            var n = mesh.normals;
            for (int i = 0; i < nrm.Count && i < n.Length; i++) if (nrm[i] != Vector3.zero) n[i] = nrm[i];
            mesh.normals = n;
        }
        mesh.RecalculateBounds();
        if (!readable) mesh.UploadMeshData(true);
        return mesh;
    }

    /// <summary>A child object drawing this mesh; with a collider when asked (the collider needs a readable mesh).</summary>
    public GameObject Emit(Transform parent, string name, Material[] mats, bool collider, bool shadows = true)
    {
        if (Empty) return null;
        var mesh = ToMesh(name, collider);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        if (collider) ColliderBaker.Add(go, mesh);              // cooked off the main thread while the streamer builds
        return go;
    }
}

/// <summary>
/// The built road's geometry for the corridor builders: points every metre, right vectors, the cross-section per point,
/// and ribbons (strips) between two lateral offsets, following the superelevation.
/// </summary>
public class RoadGeo
{
    public readonly Vector3[] pts;
    public readonly float[] cum, carriage, medianHalf, outer, bank, groundY;
    public readonly Vector3[] right;
    public readonly int N;
    public readonly RoadPath road;

    public RoadGeo(RoadPath road, WorldSpec spec)
    {
        this.road = road;
        pts = road.points; cum = road.cumulative; N = pts.Length;
        carriage = road.carriage; medianHalf = road.medianHalf; outer = road.outer;
        bank = road.bank != null && road.bank.Length == N ? road.bank : new float[N];
        groundY = spec.groundY != null && spec.groundY.Length == N ? spec.groundY : null;
        right = new Vector3[N];
        for (int i = 0; i < N; i++)
        {
            var a = pts[Mathf.Max(0, i - 1)]; var b = pts[Mathf.Min(N - 1, i + 1)];
            var t = b - a; t.y = 0f; t.Normalize();
            right[i] = new Vector3(t.z, 0f, -t.x);
        }
    }

    public float Length => cum[N - 1];

    public int Index(float s)
    {
        int lo = 0, hi = N - 1;
        while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < s) lo = mid + 1; else hi = mid; }
        return Mathf.Clamp(lo, 0, N - 1);
    }

    /// <summary>A point `off` metres right of the centre line (negative = left), `dy` above the banked road surface.</summary>
    public Vector3 Pt(int i, float off, float dy)
    {
        float lim = outer[i];
        return pts[i] + right[i] * off + Vector3.up * (dy + bank[i] * Mathf.Clamp(off, -lim, lim));
    }

    public Vector3 Tangent(int i)
    {
        var t = pts[Mathf.Min(N - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]; t.y = 0f;
        return t.normalized;
    }

    public Quaternion Rot(int i) => Quaternion.LookRotation(Tangent(i), Vector3.up);

    public float Ground(int i) => groundY != null ? groundY[i] : pts[i].y;

    /// <summary>Samples every `stride` metres from `from` to `to`, always including `to`.</summary>
    public IEnumerable<int> Steps(int from, int to, int stride)
    {
        for (int i = from; i < to; i += stride) yield return i;
        yield return to;
    }

    /// <summary>Strip between lateral offsets offA and offB (functions of the point) over [from, to]; faces up when B is right of A.
    /// u = (lateral - uOff) / uTile, v = distance / vTile (or fixed uA / uB when uTile is 0). uOff lines a texture up with
    /// something off the centre line (concrete slabs start at the median's edge).</summary>
    public void Ribbon(MeshKit mk, int sub, int from, int to, Func<int, float> offA, float dyA, Func<int, float> offB, float dyB,
                       float uTile, float vTile, int stride = 2, float uA = 0f, float uB = 1f, float uOff = 0f)
    {
        if (to <= from) return;
        int start = mk.v.Count, rows = 0;
        foreach (int i in Steps(from, to, stride))
        {
            float a = offA(i), b = offB(i);
            mk.v.Add(Pt(i, a, dyA)); mk.uv.Add(new Vector2(uTile > 0f ? (a - uOff) / uTile : uA, cum[i] / vTile));
            mk.v.Add(Pt(i, b, dyB)); mk.uv.Add(new Vector2(uTile > 0f ? (b - uOff) / uTile : uB, cum[i] / vTile));
            rows++;
        }
        if (mk.col.Count > 0) while (mk.col.Count < mk.v.Count) mk.col.Add(new Color32(255, 255, 255, 255));
        var t = mk.tris[sub];
        for (int k = 0; k < rows - 1; k++)
        {
            int a0 = start + 2 * k, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
            t.Add(a0); t.Add(a1); t.Add(b0);
            t.Add(b0); t.Add(a1); t.Add(b1);
        }
    }

    /// <summary>
    /// A strip between two lateral offsets at absolute heights (retaining walls down to the ground, service roads at grade).
    /// UVs in metres / scale: along the road and up the wall when `vertical`, across and along otherwise. The visible side is
    /// on the left of the A-to-B direction in the (lateral, height) plane, as for Ribbon.
    /// </summary>
    public void RibbonY(MeshKit mk, int sub, int from, int to, Func<int, float> offA, Func<int, float> yA, Func<int, float> offB, Func<int, float> yB,
                        float scale, bool vertical, int stride = 2)
    {
        if (to <= from) return;
        int start = mk.v.Count, rows = 0;
        foreach (int i in Steps(from, to, stride))
        {
            float a = offA(i), b = offB(i);
            var pa = pts[i] + right[i] * a; pa.y = yA(i);
            var pb = pts[i] + right[i] * b; pb.y = yB(i);
            mk.v.Add(pa); mk.v.Add(pb);
            if (vertical) { mk.uv.Add(new Vector2(cum[i] / scale, pa.y / scale)); mk.uv.Add(new Vector2(cum[i] / scale, pb.y / scale)); }
            else { mk.uv.Add(new Vector2(a / scale, cum[i] / scale)); mk.uv.Add(new Vector2(b / scale, cum[i] / scale)); }
            rows++;
        }
        if (mk.col.Count > 0) while (mk.col.Count < mk.v.Count) mk.col.Add(new Color32(255, 255, 255, 255));
        var t = mk.tris[sub];
        for (int k = 0; k < rows - 1; k++)
        {
            int a0 = start + 2 * k, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
            t.Add(a0); t.Add(a1); t.Add(b0);
            t.Add(b0); t.Add(a1); t.Add(b1);
        }
    }

    /// <summary>
    /// Extrudes a cross-section profile along the road (crash barriers): profile points are (lateral, height) relative to
    /// base(i) across and dy(i) above the banked surface, listed clockwise so every face shows outwards; the last edge (the
    /// bottom) is left open. The texture runs around the profile (u) and along the road (v, per vTile metres).
    /// </summary>
    public void Extrude(MeshKit mk, int sub, int from, int to, Vector2[] profile, Func<int, float> baseOff, Func<int, float> dy, float vTile = 2f, int stride = 2)
    {
        float perim = 0f;
        var u = new float[profile.Length];
        for (int k = 1; k < profile.Length; k++) { perim += Vector2.Distance(profile[k - 1], profile[k]); u[k] = perim; }
        for (int k = 0; k < profile.Length - 1; k++)
        {
            var p = profile[k]; var q = profile[k + 1];
            float ua = u[k] / Mathf.Max(perim, 0.01f), ub = u[k + 1] / Mathf.Max(perim, 0.01f);
            Ribbon(mk, sub, from, to, i => baseOff(i) + p.x, 0f, i => baseOff(i) + q.x, 0f, 0f, vTile, stride, ua, ub);
            // Ribbon takes one dy for each side: lift the two edges of this face afterwards
            int n = 0; foreach (int _ in Steps(from, to, stride)) n++;
            int first = mk.v.Count - 2 * n, idx = 0;
            foreach (int i in Steps(from, to, stride))
            {
                float d = dy(i);
                mk.v[first + 2 * idx] += Vector3.up * (d + p.y);
                mk.v[first + 2 * idx + 1] += Vector3.up * (d + q.y);
                idx++;
            }
        }
    }

    public void Ribbon(MeshKit mk, int sub, int from, int to, float offA, float dyA, float offB, float dyB, float uTile, float vTile, int stride = 2)
        => Ribbon(mk, sub, from, to, _ => offA, dyA, _ => offB, dyB, uTile, vTile, stride);

    /// <summary>A rectangular beam along the road between two lateral offsets and heights (kerbs, parapets, walls).</summary>
    public void Beam(MeshKit mk, int sub, int from, int to, Func<int, float> x0, Func<int, float> x1, float y0, float y1, bool bottom, int stride = 2, float vTile = 2f)
    {
        Ribbon(mk, sub, from, to, x0, y1, x1, y1, 0f, vTile, stride);                 // top
        Ribbon(mk, sub, from, to, x0, y0, x0, y1, 0f, vTile, stride);                 // left face
        Ribbon(mk, sub, from, to, x1, y1, x1, y0, 0f, vTile, stride);                 // right face
        if (bottom) Ribbon(mk, sub, from, to, x1, y0, x0, y0, 0f, vTile, stride);
    }

    /// <summary>
    /// For cutting one strip of road into parts that must meet (the surface by its kind, divided or not): each step from
    /// point i to i+1 belongs to the part its first point is in, so a part runs on to the first point of the next and every
    /// step is drawn exactly once. (Ranges gives each part its own first and last point, which leaves the step between two
    /// parts in neither: drawn by Ranges, the road had a hole one step long right across it at both ends of every bridge,
    /// at road works and where a divided road became a single carriageway.)
    /// </summary>
    public static List<(int, int)> Spans(int from, int to, Func<int, bool> ok)
    {
        var list = new List<(int, int)>();
        int start = -1;
        for (int i = from; i < to; i++)
        {
            if (ok(i)) { if (start < 0) start = i; }
            else if (start >= 0) { list.Add((start, i)); start = -1; }
        }
        if (start >= 0) list.Add((start, to));
        return list;
    }

    /// <summary>Contiguous index ranges inside [from, to] where a condition holds.</summary>
    public static List<(int, int)> Ranges(int from, int to, Func<int, bool> ok)
    {
        var list = new List<(int, int)>();
        int start = -1;
        for (int i = from; i <= to; i++)
        {
            if (ok(i)) { if (start < 0) start = i; }
            else if (start >= 0) { if (i - 1 > start) list.Add((start, i - 1)); start = -1; }
        }
        if (start >= 0 && to > start) list.Add((start, to));
        return list;
    }
}
