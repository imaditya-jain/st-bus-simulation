using UnityEngine;

/// <summary>
/// The land beyond the streamed corridor, to the horizon: real SRTM heights 1.5 to 6.5 km either side of the road
/// (tools/fetch_far_terrain.py -> WorldSpec.far*), so the real hills of the route stand on the horizon instead of the land
/// stopping at the corridor's edge. One low mesh a side for the whole route, built once (a few thousand triangles), its
/// colour from height (dry fields low, scrub and woods up the slopes), drawn with its own lighter aerial haze
/// (STBus/FarLand) on its own layer, which the camera sees to 7 km while everything else is culled at 2.4 km (CameraRig).
/// It starts 1.1 km out, sunk under the streamed terrain, so the two never fight.
/// </summary>
public class FarTerrain : MonoBehaviour
{
    public const int Layer = 30;
    const float MaxOffset = 6500f;

    void Start()
    {
        var ws = FindAnyObjectByType<WorldStreamer>();
        if (ws == null || ws.spec == null || ws.road == null) return;
        var spec = ws.spec; var road = ws.road;
        int n = spec.farS != null ? spec.farS.Length : 0, m = spec.farLat != null ? spec.farLat.Length : 0;
        if (n < 3 || m < 2 || spec.farL == null || spec.farL.Length != n * m || spec.farR == null || spec.farR.Length != n * m) return;
        int use = 0; foreach (var o in spec.farLat) if (o <= MaxOffset) use++;
        if (use < 1) return;
        var mat = Resources.Load<Material>("Materials/FarLand");           // (RoadBuilder makes it; it keeps the shader in the build)
        if (mat == null) return;
        foreach (int side in new[] { -1, 1 })
        {
            var h = side < 0 ? spec.farL : spec.farR;
            int cols = use + 1;                                 // the inner edge (1.1 km, sunk) and the sampled offsets
            var v = new Vector3[n * cols]; var c = new Color[n * cols];
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Clamp(spec.farS[i], 0f, road.Length);
                var p = road.PointAt(s);
                // a heavily smoothed heading (1.2 km either side), so the ring does not fold on the road's bends
                var a = road.PointAt(Mathf.Clamp(s - 1200f, 0f, road.Length)); var b = road.PointAt(Mathf.Clamp(s + 1200f, 0f, road.Length));
                var t = b - a; t.y = 0f; if (t.sqrMagnitude < 1f) t = Vector3.forward; t.Normalize();
                var left = new Vector3(-t.z, 0f, t.x);
                for (int k = 0; k < cols; k++)
                {
                    float off = k == 0 ? 1100f : spec.farLat[k - 1];
                    float rel = k == 0 ? -6f : h[i * m + k - 1];
                    v[i * cols + k] = p + left * off * (side < 0 ? 1f : -1f) + Vector3.up * rel;     // left: farL, right: farR
                    float up = Mathf.InverseLerp(5f, 120f, rel);
                    var low = new Color(0.50f, 0.44f, 0.30f); var hill = new Color(0.28f, 0.34f, 0.20f);
                    float jitter = Mathf.Abs(Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.5453f) % 1f;
                    c[i * cols + k] = Color.Lerp(low, hill, up) * (0.9f + 0.2f * jitter);
                }
            }
            var tris = new int[(n - 1) * (cols - 1) * 6];
            int q = 0;
            for (int i = 0; i < n - 1; i++)
                for (int k = 0; k < cols - 1; k++)
                {
                    int a0 = i * cols + k, a1 = a0 + 1, b0 = a0 + cols, b1 = b0 + 1;
                    tris[q++] = a0; tris[q++] = b0; tris[q++] = a1; tris[q++] = a1; tris[q++] = b0; tris[q++] = b1;
                }
            var mesh = new Mesh { name = "FarLand" + side };
            mesh.vertices = v; mesh.colors = c; mesh.triangles = tris;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // the winding mirrors with the side: normals always up
            var nr = mesh.normals; float upSum = 0f; foreach (var x in nr) upSum += x.y;
            if (upSum < 0f) { for (int z = 0; z < nr.Length; z++) nr[z] = -nr[z]; mesh.normals = nr; }
            var go = new GameObject("FarLand" + (side < 0 ? "L" : "R"));
            go.transform.SetParent(transform, false);
            go.layer = Layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }
    }
}
