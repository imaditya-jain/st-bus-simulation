using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A city's real street network for the GPS map (Minimap): every OpenStreetMap street of the city as a polyline in world
/// x/z, its class (lane, local street, main road) and its bounding box, baked into the scene by CityBuilder. The map draws
/// the ones in view in grey under the bus's route, so the city reads as a city of many roads with the way to go marked.
/// </summary>
public class MapStreets : MonoBehaviour
{
    public static readonly List<MapStreets> All = new List<MapStreets>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { All.Clear(); }

    public Vector2[] points = new Vector2[0];      // world x, z
    public int[] starts = new int[0];              // index of each street's first point (the next street's start ends it)
    public byte[] kinds = new byte[0];             // 0 lane / service, 1 residential / local, 2 main (tertiary and above)
    public Vector4[] boxes = new Vector4[0];       // x min, z min, x max, z max of each street

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public int Count => starts.Length;
    public int End(int street) => street + 1 < starts.Length ? starts[street + 1] : points.Length;

    /// <summary>Filled by the editor's city builder from the street polylines.</summary>
    public void Set(List<(List<Vector2> line, byte kind)> streets)
    {
        var pts = new List<Vector2>(); var st = new List<int>(); var kd = new List<byte>(); var bx = new List<Vector4>();
        foreach (var (line, kind) in streets)
        {
            if (line == null || line.Count < 2) continue;
            st.Add(pts.Count); kd.Add(kind);
            var b = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (var p in line) { pts.Add(p); b.x = Mathf.Min(b.x, p.x); b.y = Mathf.Min(b.y, p.y); b.z = Mathf.Max(b.z, p.x); b.w = Mathf.Max(b.w, p.y); }
            bx.Add(b);
        }
        points = pts.ToArray(); starts = st.ToArray(); kinds = kd.ToArray(); boxes = bx.ToArray();
    }
}
