using UnityEngine;

/// <summary>
/// The numbers painted on the columns of the bridges, flyovers and metro viaducts, as on the real ones (P-245 on a Nagpur
/// Metro pier): a framed off-white plate with black stencil characters. A player reads the number and names the place;
/// Logs/piers_&lt;route&gt;.txt (PierTable, written with every route build) says where it stands. Codes: M-n metro piers, F-n the
/// city's flyovers, B&lt;bridge&gt;-&lt;pier&gt; the bridges and the town flyover on our road (the bridge's index in WorldSpec.bridges,
/// pier 1 nearest the start) and the railway bridges over it (1 left, 2 right).
/// A plate is a row of opaque cells from one glyph texture (Art/Piers/pier_glyphs.png, tools/make_pier_glyphs.py) laid
/// into the builder's own mesh: no alpha test, no draw call per pier.
/// </summary>
public static class PierNumbers
{
    /// <summary>The glyph texture's cells in order; then 18 blank, 19 the plate's left end, 20 its right end.</summary>
    public const string Glyphs = "0123456789-BFMPRTW";
    const int Cols = 8, Rows = 4;
    /// <summary>Height of a character cell on the column (the plate's height), m.</summary>
    public const float CharH = 0.46f;
    const float CellAspect = 0.5f;                // a cell is 64 x 128 px
    /// <summary>Height of a plate's centre above the ground at the column (a driver's eye by the road).</summary>
    public const float Height = 2.3f;
    const float Lift = 0.015f;                     // off a flat face

    /// <summary>A quad: a bottom-left, b bottom-right, c top-right, d top-left as seen from the front, uvMin at a, uvMax at c,
    /// as MeshKit.Quad takes it (CityBuilder's Mesh4.Quad takes bottom-right, bottom-left, top-left, top-right: its callers
    /// pass b, a, d, c).</summary>
    public delegate void QuadFn(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvMin, Vector2 uvMax);

    /// <summary>The spans of a bridge on our road between its ends (deck bridges ~24 m, the town flyover ~30 m); piers 1 to
    /// spans - 1 stand between the abutments. CorridorBuilder, FlyoverBuilder and the pier table all count by it.</summary>
    public static int Spans(BridgeSpec b) => Mathf.Max(1, Mathf.RoundToInt((b.s1 - b.s0) / (b.Mid ? 30f : 24f)));

    static void Cell(char ch, out Vector2 uv0, out Vector2 uv1, out float width)
    {
        int k; float u0 = 0f, u1 = 1f;                 // the part of the cell used, across
        if (ch == '<') { k = 19; u0 = 14f / 64f; u1 = 38f / 64f; }
        else if (ch == '>') { k = 20; u0 = 26f / 64f; u1 = 50f / 64f; }
        else
        {
            k = Glyphs.IndexOf(ch);
            if (k < 0) k = 18;
            if (ch == '-') { u0 = 0.2f; u1 = 0.8f; }
        }
        int cx = k % Cols, cy = k / Cols;
        // v runs up from the picture's bottom: its top row of cells is v 0.75 to 1
        uv0 = new Vector2((cx + u0) / Cols, 1f - (cy + 1f) / Rows);
        uv1 = new Vector2((cx + u1) / Cols, 1f - (float)cy / Rows);
        width = u1 - u0;
    }

    static float Width(string text)
    {
        float w = 0f;
        foreach (char ch in text) { Cell(ch, out _, out _, out float cw); w += cw; }
        return w * CharH * CellAspect;
    }

    /// <summary>A plate flat on a face: centre on the face, the face's outward direction (level), the face's width (a long
    /// number is scaled down to fit with 5 cm each side).</summary>
    public static void OnFace(QuadFn quad, string code, Vector3 centre, Vector3 outward, float faceWidth)
    {
        if (quad == null || string.IsNullOrEmpty(code)) return;
        outward.y = 0f;
        if (outward.sqrMagnitude < 1e-6f) return;
        outward.Normalize();
        var right = Vector3.Cross(outward, Vector3.up);          // the reader's right, facing the plate
        string text = "<" + code + ">";
        float w = Width(text), sc = Mathf.Min(1f, (faceWidth - 0.1f) / w);
        if (sc < 0.25f) return;
        float h = CharH * sc, x = -0.5f * w * sc;
        var o = centre + outward * Lift - Vector3.up * (0.5f * h);
        foreach (char ch in text)
        {
            Cell(ch, out var uv0, out var uv1, out float cw);
            float x1 = x + cw * CharH * CellAspect * sc;
            Vector3 bl = o + right * x, br = o + right * x1;
            quad(bl, br, br + Vector3.up * h, bl + Vector3.up * h, uv0, uv1);
            x = x1;
        }
    }

    /// <summary>Plates on the four faces of a box column. axis: a point on its vertical axis; rot: its heading (the yaw
    /// only); sizeX, sizeZ: its width across and along that heading; plateY: the plates' centre height.</summary>
    public static void OnBox(QuadFn quad, string code, Vector3 axis, Quaternion rot, float sizeX, float sizeZ, float plateY)
    {
        var fwd = rot * Vector3.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
        fwd.Normalize();
        var rgt = Vector3.Cross(Vector3.up, fwd);
        var c = new Vector3(axis.x, plateY, axis.z);
        OnFace(quad, code, c + fwd * (0.5f * sizeZ), fwd, sizeX);
        OnFace(quad, code, c - fwd * (0.5f * sizeZ), -fwd, sizeX);
        OnFace(quad, code, c + rgt * (0.5f * sizeX), rgt, sizeZ);
        OnFace(quad, code, c - rgt * (0.5f * sizeX), -rgt, sizeZ);
    }

    /// <summary>A plate painted round a round column, centred on the side facing `outward`, over at most a hundred degrees
    /// of it (a long number is scaled down to fit). axis: a point on the column's axis; plateY: the plate's centre height.</summary>
    public static void OnRound(QuadFn quad, string code, Vector3 axis, float radius, Vector3 outward, float plateY)
    {
        if (quad == null || string.IsNullOrEmpty(code)) return;
        outward.y = 0f;
        if (outward.sqrMagnitude < 1e-6f) return;
        outward.Normalize();
        var right = Vector3.Cross(outward, Vector3.up);
        string text = "<" + code + ">";
        float r = radius + 0.025f;                     // clear of the column's polygon sides
        float w = Width(text), sc = Mathf.Min(1f, r * 1.75f / w);
        float h = CharH * sc, x = -0.5f * w * sc;
        var c = new Vector3(axis.x, plateY, axis.z);
        Vector3 At(float arc, float dy) { float t = arc / r; return c + (outward * Mathf.Cos(t) + right * Mathf.Sin(t)) * r + Vector3.up * dy; }
        foreach (char ch in text)
        {
            Cell(ch, out var uv0, out var uv1, out float cw);
            float x1 = x + cw * CharH * CellAspect * sc;
            quad(At(x, -0.5f * h), At(x1, -0.5f * h), At(x1, 0.5f * h), At(x, 0.5f * h), uv0, uv1);
            x = x1;
        }
    }
}
