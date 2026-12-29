using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tiny runtime mesh builder: boxes and x-axis cylinders (wheels), flat shaded. One sub-mesh only: the "slot" of a part
/// (0 body, 1 glass, 2 tyre, 3 headlight, 4 tail light, 5 accent) picks a cell of a 8x1 palette texture through the UVs,
/// so a whole vehicle is a single draw call.
/// </summary>
public class ProcMesh
{
    public const int PaletteCells = 8;
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> tris = new List<int>();

    public ProcMesh(int slots) { }

    void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) { var t = b; b = c; c = t; }
        int s = v.Count;
        v.Add(a); v.Add(b); v.Add(c);
        var cell = new Vector2((sub + 0.5f) / PaletteCells, 0.5f);
        uv.Add(cell); uv.Add(cell); uv.Add(cell);
        tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
    }

    void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
    {
        Tri(sub, a, b, c, outward);
        Tri(sub, a, c, d, outward);
    }

    public void Box(Vector3 centre, Vector3 size, int sub)
    {
        var h = size * 0.5f;
        Vector3 P(int sx, int sy, int sz) => centre + new Vector3(sx * h.x, sy * h.y, sz * h.z);
        Quad(sub, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.forward);     // front
        Quad(sub, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), Vector3.back);    // back
        Quad(sub, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), Vector3.up);          // top
        Quad(sub, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.down);    // bottom
        Quad(sub, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), Vector3.right);       // right
        Quad(sub, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), Vector3.left);    // left
    }

    /// <summary>Cylinder lying along the x axis (a wheel), 10 sides.</summary>
    public void WheelX(Vector3 centre, float radius, float width, int sub, int sides = 10)
    {
        float hw = width * 0.5f;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i / (float)sides * Mathf.PI * 2f, a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
            var p0 = new Vector3(0f, Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius);
            var p1 = new Vector3(0f, Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius);
            var mid = new Vector3(0f, Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f));
            Quad(sub, centre + p0 + Vector3.left * hw, centre + p0 + Vector3.right * hw,
                      centre + p1 + Vector3.right * hw, centre + p1 + Vector3.left * hw, mid);
            Tri(sub, centre + Vector3.right * hw, centre + p0 + Vector3.right * hw, centre + p1 + Vector3.right * hw, Vector3.right);
            Tri(sub, centre + Vector3.left * hw, centre + p0 + Vector3.left * hw, centre + p1 + Vector3.left * hw, Vector3.left);
        }
    }

    public Mesh Build(string name)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
