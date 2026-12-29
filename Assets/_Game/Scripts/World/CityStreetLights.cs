using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Street lights on the cities' electricity poles. CityBuilder stands a concrete pole every ~32 m along every colony and
/// main street (with its wires) but no lamp, so at night the cities' streets - all of Nagpur and Wardha off the main road -
/// were black (user, 2026-12-18: "at night city looks too dark ... no street lamp"). As in an Indian city, each pole gets
/// a steel bracket reaching over the street and an LED lamp head at its end, built once when the world loads from the
/// poles' own colliders (StreetPoleColliders) and the street network (which side the street is), in 250 m tiles (two
/// materials each: the bracket, the lens). The lenses glow from dusk to dawn (DayNight.LampsOn); every head is registered
/// (LampHeads) so the street light pool puts its soft pool of light on the street under the nearest ones and its real
/// down-lights on the six nearest.
/// </summary>
public class CityStreetLights : MonoBehaviour
{
    const float Tile = 250f;
    const float ArmLow = 7.05f, ArmHigh = 7.4f, Reach = 1.9f;
    static readonly Color LensOn = new Color(1f, 0.93f, 0.78f) * 3.2f, LensOff = new Color(0.62f, 0.63f, 0.62f);

    Material armMat, lensMat;
    bool? lit;
    public int Lamps { get; private set; }
    /// <summary>The lenses are lit (dusk to dawn).</summary>
    public bool Lit => lit == true;

    IEnumerator Start()
    {
        yield return null;                                   // the street networks registered (StreetNet.All)
        if (StreetNet.All.Count == 0) yield break;
        var feet = new List<Vector3>();
        foreach (var bc in FindObjectsByType<BoxCollider>())
        {
            if (bc.gameObject.name != "StreetPoleColliders") continue;
            var b = bc.bounds;
            feet.Add(new Vector3(b.center.x, b.min.y, b.center.z));
        }
        if (feet.Count == 0) yield break;

        var urpLit = Gfx.LitShader;
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (urpLit == null || unlit == null) yield break;
        armMat = new Material(urpLit) { name = "CityLamp_Bracket" };
        armMat.SetColor("_BaseColor", new Color(0.42f, 0.43f, 0.44f));
        if (armMat.HasProperty("_Metallic")) armMat.SetFloat("_Metallic", 0.6f);
        if (armMat.HasProperty("_Smoothness")) armMat.SetFloat("_Smoothness", 0.35f);
        Gfx.Made(armMat, "metal");
        lensMat = new Material(unlit) { name = "CityLamp_Lens" };
        lensMat.SetColor("_BaseColor", LensOff);

        // the lamps, tile by tile: a bracket from the pole over the street and the lamp head at its end
        var tiles = new Dictionary<(int, int), (Builder arms, Builder lenses, List<Vector3> heads)>();
        int k = 0;
        foreach (var f in feet)
        {
            if (++k % 150 == 0) yield return null;           // spread over a few frames while the world loads
            StreetNet best = null; float bestAcross = 25f; Vector3 bestOn = f;
            foreach (var n in StreetNet.All)
                if (n.Nearest(f, 25f, out _, out _, out float across, out var on) && across < bestAcross) { best = n; bestAcross = across; bestOn = on; }
            if (best == null || bestAcross < 1.5f) continue;
            var d = bestOn - f; d.y = 0f;
            if (d.sqrMagnitude < 0.01f) continue;
            d.Normalize();
            var key = (Mathf.FloorToInt(f.x / Tile), Mathf.FloorToInt(f.z / Tile));
            if (!tiles.TryGetValue(key, out var t)) { t = (new Builder(), new Builder(), new List<Vector3>()); tiles[key] = t; }
            var rot = Quaternion.LookRotation(d);
            var a0 = f + Vector3.up * ArmLow + d * 0.12f;
            var a1 = f + Vector3.up * ArmHigh + d * Reach;
            var mid = (a0 + a1) * 0.5f;
            var armRot = Quaternion.LookRotation(a1 - a0);
            t.arms.Box(mid, armRot, new Vector3(0.07f, 0.07f, (a1 - a0).magnitude));
            var head = f + Vector3.up * (ArmHigh - 0.06f) + d * (Reach - 0.2f);
            t.arms.Box(head + Vector3.up * 0.05f, rot, new Vector3(0.34f, 0.08f, 0.74f));      // the housing
            t.lenses.Box(head - Vector3.up * 0.02f, rot, new Vector3(0.28f, 0.05f, 0.62f));    // the LED panel under it
            t.heads.Add(head);
            Lamps++;
        }
        foreach (var kv in tiles)
        {
            var go = new GameObject($"CityLamps_{kv.Key.Item1}_{kv.Key.Item2}");
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = go.name };
            var all = new Builder();
            all.Append(kv.Value.arms); int split = all.Tris.Count; all.Append(kv.Value.lenses);
            mesh.SetVertices(all.V); mesh.SetNormals(all.N);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(all.Tris.GetRange(0, split), 0);
            mesh.SetTriangles(all.Tris.GetRange(split, all.Tris.Count - split), 1);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { armMat, lensMat };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            LampHeads.Attach(go, kv.Value.heads);
        }
        Debug.Log($"CityStreetLights: {Lamps} lamps on {feet.Count} city poles, {tiles.Count} tiles");
    }

    void Update()
    {
        if (lensMat == null) return;
        bool on = DayNight.LampsOn;
        if (lit == on) return;
        lit = on;
        lensMat.SetColor("_BaseColor", on ? LensOn : LensOff);
    }

    /// <summary>A few boxes in one mesh (24 vertices each, flat normals).</summary>
    class Builder
    {
        public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        public readonly List<int> Tris = new List<int>();

        public void Box(Vector3 c, Quaternion r, Vector3 size)
        {
            var h = size * 0.5f;
            void Face(Vector3 n, Vector3 u, Vector3 w)
            {
                int i = V.Count;
                var cn = c + r * Vector3.Scale(n, h);
                var ru = r * Vector3.Scale(u, h); var rw = r * Vector3.Scale(w, h); var rn = r * n;
                V.Add(cn - ru - rw); V.Add(cn + ru - rw); V.Add(cn + ru + rw); V.Add(cn - ru + rw);
                for (int q = 0; q < 4; q++) N.Add(rn);
                Tris.Add(i); Tris.Add(i + 2); Tris.Add(i + 1); Tris.Add(i); Tris.Add(i + 3); Tris.Add(i + 2);
            }
            // (a triangle (a, b, c) faces cross(b - a, c - a): here cross(w, u), which must be the face's normal)
            Face(Vector3.right, Vector3.forward, Vector3.up); Face(Vector3.left, Vector3.up, Vector3.forward);
            Face(Vector3.up, Vector3.right, Vector3.forward); Face(Vector3.down, Vector3.forward, Vector3.right);
            Face(Vector3.forward, Vector3.up, Vector3.right); Face(Vector3.back, Vector3.right, Vector3.up);
        }

        public void Append(Builder o)
        {
            int baseV = V.Count;
            V.AddRange(o.V); N.AddRange(o.N);
            foreach (int t in o.Tris) Tris.Add(baseV + t);
        }
    }
}
