using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The small parts every bus on the road carries and the models leave out: amber marker lamps along both sides, white ones
/// at the roof's front corners and red ones at its back (lit with the bus's lamps, so its outline shows at night), red
/// reflectors and a strip of reflecting tape across the back, mud flaps behind the wheels. Each is set on the body's own
/// surface - found by looking for it from outside, triangle by triangle, a few looks a frame - so none hangs in the air on
/// any of the bodies; where nothing is found there, the part is left out.
/// </summary>
public class BusDetail : MonoBehaviour
{
    struct Shape { public Vector3[] v; public int[] t; public Bounds box; }

    static readonly Color32 Amber = new Color32(255, 140, 18, 255), White = new Color32(255, 244, 220, 255), Red = new Color32(255, 24, 12, 255);
    static readonly Color32 RedBack = new Color32(214, 20, 14, 120), Rubber = new Color32(22, 22, 23, 0), Case = new Color32(34, 34, 36, 0);
    static readonly Color32 RoofRib = new Color32(168, 166, 160, 0), RoofHatch = new Color32(196, 194, 186, 0), RoofRail = new Color32(120, 122, 125, 0);

    GfxDirector director;
    Transform bus;
    readonly List<Shape> shapes = new List<Shape>();
    readonly MeshKit kit = new MeshKit(1);
    Mesh mesh;

    GameObject made;

    void Start() => StartCoroutine(Fit());

    /// <summary>The bus has another body now (the garage): the parts are taken off and set on the new one.</summary>
    public void Refit()
    {
        StopAllCoroutines();
        if (made != null) { made.SetActive(false); Destroy(made); }
        if (mesh != null) { Destroy(mesh); mesh = null; }
        shapes.Clear();
        if (isActiveAndEnabled) StartCoroutine(Fit());
    }

    IEnumerator Fit()
    {
        director = GetComponent<GfxDirector>();
        var mat = Gfx.Material("Reflector");
        if (mat == null || director.BusBody == null) yield break;
        bus = director.BusBody;
        yield return new WaitForSeconds(0.6f);                              // dressed in its body by now (GameSession, BusSkin)
        if (bus == null || GameSettings.Level(GameSettings.Effect.Detail) == 0) yield break;
        if (!Body(out var box)) yield break;
        yield return null;

        kit.Clear(); kit.UseColours();
        float half = box.extents.x, front = box.max.z, rear = box.min.z, top = box.max.y;
        // along the sides, above the wheels
        const float y = 1.24f;
        int n = Mathf.Max(2, Mathf.RoundToInt((front - rear - 3.4f) / 2.3f));
        for (int side = -1; side <= 1; side += 2)
        {
            float flush = 0f;                                               // the side wall's own distance out: a look into a wheel arch or a door well goes deeper
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k <= n; k++)
                {
                    float z = Mathf.Lerp(rear + 1.5f, front - 1.9f, k / (float)n);
                    if (!Look(new Vector3(side * (half + 1f), y, z), Vector3.left * side, 1.7f, out var p, out var normal)) continue;
                    if (pass == 0) { flush = Mathf.Max(flush, Mathf.Abs(p.x)); if ((k & 1) == 1) yield return null; continue; }
                    if (Mathf.Abs(p.x) < flush - 0.05f || Mathf.Abs(normal.x) < 0.75f) continue;
                    Lamp(p, normal, new Vector2(0.085f, 0.034f), Amber);
                    if ((k & 1) == 1) yield return null;
                }
        }
        // the roof's corners, and the reflectors and the tape at the back
        for (int side = -1; side <= 1; side += 2)
        {
            if (Look(new Vector3(side * (half - 0.32f), top - 0.42f, front + 1f), Vector3.back, 2.2f, out var p, out var m) && m.z > 0.4f) Lamp(p, m, new Vector2(0.09f, 0.04f), White);
            if (Look(new Vector3(side * (half - 0.30f), top - 0.40f, rear - 1f), Vector3.forward, 2.2f, out p, out m) && m.z < -0.4f) Lamp(p, m, new Vector2(0.09f, 0.04f), Red);
            yield return null;
            if (Look(new Vector3(side * (half - 0.24f), 0.72f, rear - 1f), Vector3.forward, 1.8f, out p, out m) && m.z < -0.5f) Plate(p, m, new Vector2(0.075f, 0.075f), RedBack);
            yield return null;
        }
        const int strips = 6;
        for (int k = 0; k < strips; k++)
        {
            float x = Mathf.Lerp(-half + 0.42f, half - 0.42f, (k + 0.5f) / strips);
            if (Look(new Vector3(x, 0.94f, rear - 1f), Vector3.forward, 1.8f, out var p, out var m) && m.z < -0.75f) Plate(p, m, new Vector2((2f * half - 0.84f) / strips - 0.05f, 0.05f), RedBack);
            if ((k & 1) == 1) yield return null;
        }
        // the roof: pressed ribs across it, two ventilator hatches, a rail along each side (each only where the roof is found)
        for (int k = 0; k < 9; k++)
        {
            float z = Mathf.Lerp(rear + 1.0f, front - 1.6f, k / 8f);
            if (Look(new Vector3(0f, top + 1f, z), Vector3.down, 1.6f, out var p, out var m) && m.y > 0.9f)
            {
                bool hatch = k == 2 || k == 6;
                kit.Box(0, p + Vector3.up * 0.008f, Quaternion.identity, new Vector3(half * 1.45f, 0.022f, 0.05f)); kit.SetLastColour(RoofRib, 24);
                if (hatch)
                {
                    float hz = z + (front - rear) * 0.055f;
                    kit.Box(0, new Vector3(0f, p.y + 0.035f, hz), Quaternion.identity, new Vector3(0.78f, 0.07f, 0.78f)); kit.SetLastColour(Case, 24);
                    kit.Box(0, new Vector3(0f, p.y + 0.085f, hz), Quaternion.Euler(3f, 0f, 0f), new Vector3(0.70f, 0.04f, 0.70f)); kit.SetLastColour(RoofHatch, 24);
                }
            }
            if ((k & 1) == 1) yield return null;
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * half * 0.74f, len = (front - rear) * 0.6f, z = (front + rear) * 0.5f - 0.3f;
            if (!Look(new Vector3(x, top + 1f, z), Vector3.down, 1.8f, out var p, out var m) || m.y < 0.6f) continue;
            kit.Box(0, new Vector3(x, p.y + 0.13f, z), Quaternion.identity, new Vector3(0.035f, 0.035f, len)); kit.SetLastColour(RoofRail, 24);
            for (int k = 0; k < 7; k++) { kit.Box(0, new Vector3(x, p.y + 0.06f, z + len * (k / 6f - 0.5f)), Quaternion.identity, new Vector3(0.03f, 0.14f, 0.03f)); kit.SetLastColour(RoofRail, 24); }
            yield return null;
        }
        // mud flaps hung behind the wheels
        if (director.Bus != null && director.Bus.wheels != null)
            foreach (var w in director.Bus.wheels)
            {
                if (w.collider == null) continue;
                var at = bus.InverseTransformPoint(w.collider.transform.position);
                float r = w.collider.radius, x = Mathf.Sign(at.x) * Mathf.Min(Mathf.Abs(at.x), half - 0.26f);
                kit.Box(0, new Vector3(x, 0.44f, at.z - r - 0.13f), Quaternion.Euler(-5f, 0f, 0f), new Vector3(w.steer ? 0.34f : 0.50f, 0.42f, 0.012f)); kit.SetLastColour(Rubber, 24);
            }
        shapes.Clear();
        if (kit.Count == 0 || bus == null) yield break;
        mesh = kit.ToMesh("BusDetail");
        var go = made = new GameObject("BusDetail");
        go.transform.SetParent(bus, false);
        go.layer = bus.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void OnDestroy() { if (mesh != null) Destroy(mesh); }

    /// <summary>The visible body's meshes in the bus's own frame, and the size of its shell (without the mirrors).</summary>
    bool Body(out Bounds box)
    {
        box = default; bool any = false;
        var toBus = bus.worldToLocalMatrix;
        foreach (var mf in bus.GetComponentsInChildren<MeshFilter>())
        {
            var r = mf.GetComponent<MeshRenderer>(); var m = mf.sharedMesh;
            if (r == null || !r.enabled || m == null || !m.isReadable || m.vertexCount < 8) continue;
            string n = mf.name;
            if (n.Contains("Mirror") || n.Contains("Wheel") || n.Contains("Tyre") || n.Contains("Rim") || n.Contains("Hub") || n.Contains("Dest") || n.Contains("Beam") || n.Contains("Pool") || n.StartsWith("Ind_")) continue;
            var at = toBus * mf.transform.localToWorldMatrix;
            var v = m.vertices;
            var b = new Bounds(at.MultiplyPoint3x4(v[0]), Vector3.zero);
            for (int i = 0; i < v.Length; i++) { v[i] = at.MultiplyPoint3x4(v[i]); b.Encapsulate(v[i]); }
            shapes.Add(new Shape { v = v, t = m.triangles, box = b });
        }
        // the shell's width from what lies at the waist, not from what sticks out higher up
        float half = 0f, front = float.MinValue, rear = float.MaxValue, top = 0f;
        foreach (var s in shapes)
            foreach (var p in s.v)
            {
                if (p.y > 0.9f && p.y < 1.5f) { half = Mathf.Max(half, Mathf.Abs(p.x)); front = Mathf.Max(front, p.z); rear = Mathf.Min(rear, p.z); any = true; }
                if (Mathf.Abs(p.x) < 1f) top = Mathf.Max(top, p.y);
            }
        if (!any || half < 0.8f || front - rear < 5f) return false;
        box = new Bounds(new Vector3(0f, top * 0.5f, (front + rear) * 0.5f), new Vector3(2f * half, top, front - rear));
        return true;
    }

    /// <summary>The nearest triangle met going from `from` along `way` (in the bus's frame).</summary>
    bool Look(Vector3 from, Vector3 way, float far, out Vector3 at, out Vector3 normal)
    {
        at = default; normal = default;
        float best = far; bool found = false;
        var ray = new Ray(from, way);
        foreach (var s in shapes)
        {
            if (!s.box.IntersectRay(ray, out float enter) || enter > best) continue;
            var v = s.v; var t = s.t;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], e1 = v[t[i + 1]] - a, e2 = v[t[i + 2]] - a, h = Vector3.Cross(way, e2);
                float det = Vector3.Dot(e1, h);
                if (det > -1e-7f && det < 1e-7f) continue;
                float inv = 1f / det; var o = from - a;
                float u = inv * Vector3.Dot(o, h);
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(o, e1);
                float w = inv * Vector3.Dot(way, q);
                if (w < 0f || u + w > 1f) continue;
                float d = inv * Vector3.Dot(e2, q);
                if (d <= 0f || d >= best) continue;
                best = d; found = true;
                normal = Vector3.Cross(e1, e2).normalized;
                if (Vector3.Dot(normal, way) > 0f) normal = -normal;        // the side we look at
            }
        }
        at = from + way * best;
        return found;
    }

    void Frame(Vector3 at, Vector3 normal) => kit.m = Matrix4x4.TRS(at, Quaternion.LookRotation(normal, Vector3.up), Vector3.one);

    /// <summary>A lamp: a dark case on the body with the lens standing out of it.</summary>
    void Lamp(Vector3 at, Vector3 normal, Vector2 size, Color32 colour)
    {
        Frame(at, normal);
        kit.Box(0, new Vector3(0f, 0f, 0.003f), Quaternion.identity, new Vector3(size.x + 0.018f, size.y + 0.018f, 0.014f)); kit.SetLastColour(Case, 24);
        kit.Box(0, new Vector3(0f, 0f, 0.012f), Quaternion.identity, new Vector3(size.x, size.y, 0.018f)); kit.SetLastColour(colour, 24);
        kit.m = Matrix4x4.identity;
    }

    void Plate(Vector3 at, Vector3 normal, Vector2 size, Color32 colour)
    {
        Frame(at, normal);
        float x = size.x * 0.5f, y = size.y * 0.5f; const float z = 0.006f;
        kit.Quad(0, new Vector3(x, -y, z), new Vector3(-x, -y, z), new Vector3(-x, y, z), new Vector3(x, y, z)); kit.SetLastColour(colour, 4);
        kit.m = Matrix4x4.identity;
    }
}
