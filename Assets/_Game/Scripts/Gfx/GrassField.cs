using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Grass that stands on the land round the camera: clumps of real blades (no see-through cards, which are slow on a phone),
/// every clump its own size, turn, lean and green, bending in the wind (STBus/Foliage). It grows where GroundPatch says the
/// earth is open - never on the paving, in towns, rivers or tunnels - thick in some patches and bare in others, and gets
/// smaller towards the edge of its circle, so none pops up. Part of Settings > EFFECTS > "Ground and road detail".
/// </summary>
[DefaultExecutionOrder(565)]            // after GroundPatch has looked at the ground
public class GrassField : MonoBehaviour
{
    const float Cell = 0.75f;
    GfxDirector director;
    GroundPatch ground;
    Material mat;
    readonly Mesh[] kinds = new Mesh[3];
    readonly List<Matrix4x4>[] at = { new List<Matrix4x4>(2048), new List<Matrix4x4>(2048), new List<Matrix4x4>(2048) };
    readonly List<Terrain> lands = new List<Terrain>();
    static readonly Matrix4x4[] batch = new Matrix4x4[500];
    Vector3 built = new Vector3(1e9f, 0f, 0f), way;
    int seen = -1; float again;

    void Start()
    {
        director = GetComponent<GfxDirector>(); ground = GetComponent<GroundPatch>();
        mat = Gfx.Material("Grass");
        if (mat == null || ground == null || !SystemInfo.supportsInstancing) { enabled = false; return; }
        mat.enableInstancing = true;
        for (int k = 0; k < kinds.Length; k++) kinds[k] = Clump(k);
    }

    void OnDestroy() { foreach (var m in kinds) if (m != null) Destroy(m); }

    void LateUpdate()
    {
        int level = GameSettings.Level(GameSettings.Effect.Detail);
        if (level == 0 || !director.Ready || director.Eye == null || !ground.enabled) return;
        var eye = director.Eye.transform; var f = eye.forward; f.y = 0f; f.Normalize();
        again -= Time.deltaTime;
        if ((eye.position - built).sqrMagnitude > 2.2f * 2.2f || Vector3.Dot(f, way) < 0.97f || again <= 0f && ground.Version != seen) Grow(eye.position, f, level);
        for (int k = 0; k < kinds.Length; k++)
        {
            var rp = new RenderParams(mat) { camera = director.Eye, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, worldBounds = new Bounds(built, Vector3.one * 90f) };
            for (int i = 0; i < at[k].Count; i += batch.Length)
            {
                int n = Mathf.Min(batch.Length, at[k].Count - i);
                at[k].CopyTo(i, batch, 0, n);
                Graphics.RenderMeshInstanced(rp, kinds[k], 0, batch, n);
            }
        }
    }

    static float Rnd(int x, int z, int k)
    {
        uint h = (uint)(x * 374761393 + z * 668265263 + k * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
        return (h & 0xffffff) / 16777216f;
    }

    void Grow(Vector3 eye, Vector3 f, int level)
    {
        built = eye; way = f; seen = ground.Version; again = 0.3f;
        foreach (var l in at) l.Clear();
        Terrain.GetActiveTerrains(lands);
        // Medium: a short, thinner ring; High: fuller; Ultra: to the edge of the ground patch
        var preset = GameSettings.Graphics;
        float reach = preset >= GameSettings.Preset.Ultra ? 34f : preset == GameSettings.Preset.High ? 28f : 21f;
        int most = preset >= GameSettings.Preset.Ultra ? 3 : preset == GameSettings.Preset.High ? 2 : 1;
        var mid = eye + f * (reach * 0.45f);
        int cx = Mathf.FloorToInt(mid.x / Cell), cz = Mathf.FloorToInt(mid.z / Cell), r = Mathf.CeilToInt(reach / Cell);
        Terrain land = null;
        for (int z = cz - r; z <= cz + r; z++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                float wx = (x + 0.5f) * Cell, wz = (z + 0.5f) * Cell, dx = wx - eye.x, dz = wz - eye.z;
                float along = dx * f.x + dz * f.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                if (along < -2f || along < d * 0.45f - 1.5f || !ground.Open(wx, wz)) continue;      // behind, or off to the side
                float edge = 1f - Mathf.InverseLerp(reach * 0.75f, reach * 1.4f, d);
                if (edge <= 0f) continue;
                // thick here, bare there
                float patch = Mathf.PerlinNoise(wx * 0.085f + 31f, wz * 0.085f + 7f) * 0.65f + Mathf.PerlinNoise(wx * 0.31f, wz * 0.31f) * 0.5f;
                for (int k = 0; k < most; k++)
                {
                    if (Rnd(x, z, k) > Mathf.InverseLerp(0.30f, 0.72f, patch)) continue;
                    float px = wx + (Rnd(x, z, k + 10) - 0.5f) * Cell, pz = wz + (Rnd(x, z, k + 20) - 0.5f) * Cell;
                    if (land == null || !On(land, px, pz)) { land = null; foreach (var t in lands) if (t.groupingID == 7 && On(t, px, pz)) { land = t; break; } }
                    if (land == null) continue;
                    float y = land.transform.position.y + land.SampleHeight(new Vector3(px, 0f, pz)) - 0.015f;
                    float size = (0.55f + 0.75f * Rnd(x, z, k + 30)) * Mathf.Lerp(0.75f, 1.2f, patch) * Mathf.Sqrt(edge);
                    int kind = Mathf.Min(2, (int)(Rnd(x, z, k + 40) * 3f));
                    at[kind].Add(Matrix4x4.TRS(new Vector3(px, y, pz), Quaternion.Euler(0f, Rnd(x, z, k + 50) * 360f, 0f), new Vector3(size * 1.15f, size, size * 1.15f)));
                }
            }
    }

    static bool On(Terrain t, float x, float z)
    {
        if (t == null || t.terrainData == null) return false;
        var o = t.transform.position; var s = t.terrainData.size;
        return x >= o.x && x < o.x + s.x && z >= o.z && z < o.z + s.z;
    }

    /// <summary>A clump of blades, each three triangles bending outwards; u: which green, v: up the blade.</summary>
    static Mesh Clump(int seed)
    {
        const int blades = 11;
        var rnd = new System.Random(91 + seed); float R() => (float)rnd.NextDouble();
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int b = 0; b < blades; b++)
        {
            float a = R() * Mathf.PI * 2f, from = R() * 0.16f, tall = 0.18f + 0.24f * R(), lean = tall * (0.25f + 0.6f * R()), wide = 0.009f + 0.007f * R(), turn = R() * Mathf.PI * 2f, u = (b % 8 + 0.5f) / 8f;
            var foot = new Vector3(Mathf.Cos(a) * from, 0f, Mathf.Sin(a) * from); var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var s = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * wide;
            int i = v.Count;
            var mid = foot + Vector3.up * (tall * 0.55f) + o * (lean * 0.3f); var tip = foot + Vector3.up * tall + o * lean;
            v.Add(foot - s); v.Add(foot + s); v.Add(mid - s * 0.8f); v.Add(mid + s * 0.8f); v.Add(tip);
            var up = (Vector3.up + o * 0.35f).normalized;                    // lit as the land is, a little rounder
            for (int k = 0; k < 5; k++) { n.Add(up); uv.Add(new Vector2(u, k < 2 ? 0.03f : k < 4 ? 0.55f : 0.97f)); }
            t.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3, i + 2, i + 4, i + 3 });
        }
        var m = new Mesh { name = "GrassClump" + seed };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(true);
        return m;
    }
}
