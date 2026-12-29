using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The land around the bus in the menu and the garage, which has no route to build it from: earth that rises and falls
/// away from the road with hills on the horizon (instead of one flat square), and the drive's own grass, shrubs, weeds and
/// stones near the bus. Placed once by a fixed seed; the plants follow the "Detail" setting like the drive's.
/// </summary>
[DefaultExecutionOrder(540)]
public class MenuGround : MonoBehaviour
{
    const float RoadX = -1.75f, RoadHalf = 5f;          // the menu's road (Day7Setup)

    class Kind { public Mesh mesh; public Material[] mats; public Matrix4x4 local; public readonly List<Matrix4x4> near = new List<Matrix4x4>(), far = new List<Matrix4x4>(); }
    readonly List<Kind> kinds = new List<Kind>();
    readonly List<Material> made = new List<Material>();
    static readonly Matrix4x4[] batch = new Matrix4x4[511];
    GfxDirector director;
    Mesh land;

    // name, how many on High, from and to (m from the paving's edge), size
    static readonly (string name, int count, float from, float to, float size)[] Plan =
    {
        ("grass_bermuda_01", 260, 0.1f, 14f, 1.5f), ("grass_medium_01", 260, 0.1f, 30f, 1.1f), ("weed_plant_02", 60, 0.5f, 16f, 1f),
        ("shrub_02", 26, 4f, 45f, 1f), ("shrub_03", 26, 4f, 45f, 1f), ("shrub_04", 22, 5f, 50f, 1f), ("shrub_sorrel_01", 26, 2f, 25f, 1f),
        ("flower_gazania", 24, 1f, 12f, 1f), ("dry_branches_medium_01", 8, 2f, 20f, 1f), ("stone_01", 26, 0.6f, 22f, 1f), ("rock_07", 7, 7f, 40f, 1f), ("rock_09", 7, 7f, 40f, 1f),
    };

    void Start()
    {
        director = GetComponent<GfxDirector>();
        var ground = GameObject.Find("Ground");
        if (ground == null) { enabled = false; return; }
        Land(ground);
        Settle();
        var rnd = new System.Random(11);
        float R() => (float)rnd.NextDouble();
        foreach (var p in Plan)
        {
            var prefab = Resources.Load<GameObject>("Vegetation/Verge/" + p.name);
            var mf = prefab != null ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
            var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mr == null || mf.sharedMesh == null) continue;
            var info = prefab.GetComponent<VergePlantInfo>(); float h0 = info != null ? info.h0 : 0.3f, h1 = info != null ? info.h1 : 0.5f;     // the models are kept one metre tall
            var k = new Kind { mesh = mf.sharedMesh, local = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix, mats = mr.sharedMaterials };
            for (int i = 0; i < k.mats.Length; i++)
            {
                if (k.mats[i] == null) continue;
                k.mats[i] = new Material(k.mats[i]) { enableInstancing = true };
                made.Add(k.mats[i]);
            }
            var ext = mf.sharedMesh.bounds; float wide = Mathf.Max(Mathf.Abs(ext.center.x) + ext.extents.x, Mathf.Abs(ext.center.z) + ext.extents.z);
            for (int i = 0; i < p.count; i++)
            {
                float side = R() < 0.5f ? -1f : 1f, off = Mathf.Lerp(p.from, p.to, R() * R());       // more of them near the road
                float size = p.size * Mathf.Lerp(h0, h1, R());
                off += size * wide;                                              // some models are a whole patch, metres across: none reaches onto the road
                var at = new Vector3(RoadX + side * (RoadHalf + off), 0f, (R() - 0.5f) * 90f);
                at.y = Height(at.x, at.z) - 0.02f;
                (i < p.count * 0.45f ? k.near : k.far).Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, R() * 360f, 0f), Vector3.one * size) * k.local);
            }
            kinds.Add(k);
        }
    }

    void OnDestroy()
    {
        foreach (var m in made) Destroy(m);
        if (land != null) Destroy(land);
    }

    /// <summary>Level beside the road, then swells, then the Sahyadri's flat-topped hills far off.</summary>
    static float Height(float x, float z)
    {
        float d = Mathf.Max(0f, Mathf.Abs(x - RoadX) - RoadHalf), away = Mathf.Sqrt(d * d + Mathf.Max(0f, Mathf.Abs(z) - 330f) * Mathf.Max(0f, Mathf.Abs(z) - 330f));
        float swell = (Mathf.PerlinNoise(x * 0.021f + 40f, z * 0.021f + 17f) - 0.42f) * 3.2f + (Mathf.PerlinNoise(x * 0.11f + 5f, z * 0.11f + 9f) - 0.5f) * 0.5f;
        float ridge = Mathf.PerlinNoise(x * 0.0062f + 11f, z * 0.0062f + 3f);
        float hill = Mathf.Min(1f, Mathf.Max(0f, ridge - 0.3f) * 2.6f) * (34f + 12f * Mathf.PerlinNoise(x * 0.03f, z * 0.03f));
        return -0.02f + swell * Gfx.Smooth(1.5f, 22f, d) - 0.10f * Gfx.Smooth(0f, 1.2f, d) + hill * Gfx.Smooth(110f, 300f, away);
    }

    void Land(GameObject ground)
    {
        // rows closer together near the road, where the eye is
        const int N = 121;
        var line = new float[N];
        for (int i = 0; i < N; i++) { float t = i / (N - 1f) * 2f - 1f; line[i] = Mathf.Sign(t) * (Mathf.Abs(t) * 90f + Mathf.Pow(Mathf.Abs(t), 3f) * 390f); }
        var v = new Vector3[N * N]; var uv = new Vector2[N * N]; var t3 = new int[(N - 1) * (N - 1) * 6];
        for (int j = 0, n = 0; j < N; j++)
            for (int i = 0; i < N; i++, n++)
            {
                float x = RoadX + line[i], z = line[j];
                v[n] = new Vector3(x, Height(x, z), z); uv[n] = new Vector2(x / 600f + 0.5f, z / 600f + 0.5f);       // the flat square's own mapping
            }
        for (int j = 0, n = 0; j < N - 1; j++)
            for (int i = 0; i < N - 1; i++)
            {
                int a = j * N + i;
                t3[n++] = a; t3[n++] = a + N; t3[n++] = a + 1; t3[n++] = a + 1; t3[n++] = a + N; t3[n++] = a + N + 1;
            }
        land = new Mesh { name = "MenuLand", vertices = v, uv = uv, triangles = t3 };
        land.RecalculateNormals(); land.RecalculateTangents(); land.RecalculateBounds();
        ground.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        ground.transform.localScale = Vector3.one;
        ground.GetComponent<MeshFilter>().sharedMesh = land;
    }

    /// <summary>The scene's trees stood on the flat square: down (or up) to the land under them.</summary>
    static void Settle()
    {
        foreach (var lod in FindObjectsByType<LODGroup>())
        {
            var t = lod.transform;
            if (t.parent != null || Mathf.Abs(t.position.x - RoadX) < RoadHalf + 1f) continue;
            var p = t.position; p.y = Height(p.x, p.z) - 0.05f; t.position = p;
        }
    }

    void LateUpdate()
    {
        int level = GameSettings.Level(GameSettings.Effect.Detail);
        if (level == 0 || director.Eye == null) return;
        var bounds = new Bounds(Vector3.zero, Vector3.one * 220f);
        foreach (var k in kinds)
            for (int sub = 0; sub < k.mesh.subMeshCount && sub < k.mats.Length; sub++)
            {
                if (k.mats[sub] == null) continue;
                var rp = new RenderParams(k.mats[sub]) { worldBounds = bounds, receiveShadows = true, shadowCastingMode = level > 1 ? ShadowCastingMode.On : ShadowCastingMode.Off };
                Draw(rp, k.mesh, sub, k.near);
                if (level > 1) Draw(rp, k.mesh, sub, k.far);
            }
    }

    static void Draw(RenderParams rp, Mesh mesh, int sub, List<Matrix4x4> list)
    {
        for (int i = 0; i < list.Count; i += batch.Length)
        {
            int n = Mathf.Min(batch.Length, list.Count - i);
            list.CopyTo(i, batch, 0, n);
            Graphics.RenderMeshInstanced(rp, mesh, sub, batch, n);
        }
    }
}
