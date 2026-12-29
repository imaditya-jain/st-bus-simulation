using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Displacement terrain. The terrain's heights lie four metres apart, so soil, stones and tufts were only a picture on flat
/// ground. Over the 45 m round the camera (most of it ahead) this lays a fine grid whose points really stand up by the
/// height of what the terrain's layers show there: clods of black soil, stones and leaves on a forest floor, tufts of grass
/// (STBus/Ground; the heights come from tools/make_gfx_textures.py). It reads the terrain's own height, weight and normal
/// pictures on the graphics chip, so nothing has to be built as the bus drives: only a small picture of where the ground
/// may rise follows the camera - nowhere on the paving, in towns and villages, on the builders' pads, in rivers.
/// High: a point every half metre; Ultra: every quarter.
/// </summary>
[DefaultExecutionOrder(560)]
public class GroundPatch : MonoBehaviour
{
    const int Cells = 64;                       // the picture of where the ground may rise: 48 m, wrapped round as it moves
    const float Cell = 0.75f, Reach = 22.5f, Rim = 5f, Ahead = 12f;
    const int CellsPerFrame = 160;

    static readonly int PatchId = Shader.PropertyToID("_Patch"), TileId = Shader.PropertyToID("_Tile"), InfoId = Shader.PropertyToID("_TileInfo"),
                        TilingId = Shader.PropertyToID("_Tiling"), AmountId = Shader.PropertyToID("_Amount"), BumpId = Shader.PropertyToID("_BumpScales"),
                        ControlId = Shader.PropertyToID("_Control"), HeightId = Shader.PropertyToID("_HeightMap"), NormalId = Shader.PropertyToID("_LandNormal"),
                        FreeId = Shader.PropertyToID("_Free"), RaiseId = Shader.PropertyToID("_Raise");
    static readonly int[] SplatId = Ids("_Splat"), BumpMapId = Ids("_Normal"), MaskId = Ids("_Mask"), TintId = Ids("_Tint");
    static int[] Ids(string n) => new[] { Shader.PropertyToID(n + 0), Shader.PropertyToID(n + 1), Shader.PropertyToID(n + 2), Shader.PropertyToID(n + 3) };

    class Slot { public Terrain land; public readonly MaterialPropertyBlock set = new MaterialPropertyBlock(); public bool used; }

    GfxDirector director;
    Material mat;
    Mesh fine, coarse;
    Texture2D free;
    readonly byte[] open = new byte[Cells * Cells];
    readonly long[] held = new long[Cells * Cells];
    Slot[] slots = new Slot[0];                                             // made in Start: Unity allows property blocks no earlier
    readonly List<Terrain> lands = new List<Terrain>();
    int lastX = int.MinValue, lastZ = int.MinValue, openCells;
    bool pending = true;
    float look;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        mat = Gfx.Material("Ground");
        if (mat == null || !SystemInfo.supportsInstancing) { enabled = false; return; }        // the terrain keeps its normals on the chip only when drawn instanced
        slots = new[] { new Slot(), new Slot(), new Slot(), new Slot() };
        free = new Texture2D(Cells, Cells, TextureFormat.R8, false, true) { name = "GroundFree", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        for (int k = 0; k < held.Length; k++) held[k] = long.MinValue;
    }

    void OnDestroy()
    {
        if (fine != null) Destroy(fine);
        if (coarse != null) Destroy(coarse);
        if (free != null) Destroy(free);
    }

    void OnDisable() => Blunt();

    void LateUpdate()
    {
        int level = GameSettings.Level(GameSettings.Effect.Detail);
        if (level == 0 || !director.Ready || director.Eye == null) { Blunt(); return; }
        var eye = director.Eye.transform;
        var f = eye.forward; f.y = 0f;
        f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
        float step = level > 1 ? 0.25f : 0.5f;
        var c = eye.position + f * Ahead;
        c.x = Mathf.Round(c.x / step) * step; c.z = Mathf.Round(c.z / step) * step;
        Follow(c);
        if (openCells == 0) { Blunt(); return; }                            // a town, a wide road's middle: nothing to raise

        look -= Time.unscaledDeltaTime;
        if (look <= 0f) { look = 0.25f; Terrain.GetActiveTerrains(lands); }
        foreach (var s in slots) s.used = false;
        var mesh = level > 1 ? fine != null ? fine : fine = Grid(0.25f) : coarse != null ? coarse : coarse = Grid(0.5f);
        var at = new Vector4(c.x, c.z, 1f / (Cells * Cell), level > 1 ? 2.8f : 3.8f);
        foreach (var t in lands)
        {
            if (t == null || !t.isActiveAndEnabled || t.groupingID != 7 || t.terrainData == null) continue;     // the streamer's tiles
            var o = t.transform.position; float size = t.terrainData.size.x;
            if (c.x + Reach < o.x || c.x - Reach > o.x + size || c.z + Reach < o.z || c.z - Reach > o.z + size) continue;
            var slot = Take(t);
            if (slot == null || t.normalmapTexture == null || t.terrainData.heightmapTexture == null) continue;
            slot.set.SetTexture(NormalId, t.normalmapTexture);
            slot.set.SetVector(PatchId, at);
            var rp = new RenderParams(mat)
            {
                camera = director.Eye, matProps = slot.set, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off,
                worldBounds = new Bounds(new Vector3(c.x, eye.position.y, c.z), new Vector3(2f * Reach, 120f, 2f * Reach)),
            };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
            // the terrain itself drawn near its true shape here, so it stays under the raised ground
            float want = Mathf.Min(GameSettings.TerrainPixelError, 5f);
            if (t.heightmapPixelError > want + 0.01f) t.heightmapPixelError = want;
        }
        foreach (var s in slots) if (!s.used) Release(s);
    }

    void Blunt() { foreach (var s in slots) Release(s); }

    static void Release(Slot s)
    {
        if (s.land != null) s.land.heightmapPixelError = GameSettings.TerrainPixelError;
        s.land = null;
    }

    /// <summary>The slot holding this tile's pictures (filled in when the tile is new to it).</summary>
    Slot Take(Terrain t)
    {
        Slot spare = null;
        foreach (var s in slots)
        {
            if (s.land == t) { s.used = true; return s; }
            if (spare == null && s.land == null) spare = s;
        }
        if (spare == null) return null;
        var td = t.terrainData; var layers = td.terrainLayers;
        if (layers == null || layers.Length < 4 || td.alphamapTextureCount < 1) return null;
        for (int i = 0; i < 4; i++) if (layers[i] == null || layers[i].diffuseTexture == null) return null;
        var set = spare.set;
        set.Clear();
        var o = t.transform.position;
        set.SetVector(TileId, new Vector4(o.x, o.y, o.z, td.size.x));
        // heights are stored as 0 .. 32766 of 65535
        set.SetVector(InfoId, new Vector4(td.heightmapScale.y * 65535f / 32766f, td.heightmapResolution, td.alphamapResolution, 0f));
        set.SetTexture(HeightId, td.heightmapTexture);
        set.SetTexture(ControlId, td.GetAlphamapTexture(0));
        set.SetTexture(FreeId, free);
        bool rock = layers[3].name.Contains("Rock");
        var raise = Gfx.Picture(rock ? "ground_height_rock" : "ground_height_forest");
        if (raise != null) set.SetTexture(RaiseId, raise);
        set.SetVector(AmountId, new Vector4(0.045f, 0.055f, 0.095f, rock ? 0.10f : 0.065f));
        Vector4 tiling = default, bumps = default;
        for (int i = 0; i < 4; i++)
        {
            var l = layers[i];
            set.SetTexture(SplatId[i], l.diffuseTexture);
            if (l.normalMapTexture != null) set.SetTexture(BumpMapId[i], l.normalMapTexture);
            set.SetTexture(MaskId[i], l.maskMapTexture != null ? l.maskMapTexture : Texture2D.whiteTexture);
            tiling[i] = 1f / Mathf.Max(0.1f, l.tileSize.x); bumps[i] = l.normalMapTexture != null ? l.normalScale : 0f;
            var k = l.diffuseRemapMax - l.diffuseRemapMin; k.w = Mathf.Max(l.smoothness, l.maskMapTexture != null ? 0.17f : 0f);      // (the average of the land's own masks)
            set.SetVector(TintId[i], k);
        }
        set.SetVector(TilingId, tiling); set.SetVector(BumpId, bumps);
        spare.land = t; spare.used = true;
        return spare;
    }

    /// <summary>Pictures of a tile have changed (WetWorld changed the layers for the rain): fill the slots in again.</summary>
    public void Refresh() { foreach (var s in slots) Release(s); }

    // ------------------------------------------------------------------ where the ground may rise

    void Follow(Vector3 c)
    {
        int cx = Mathf.FloorToInt(c.x / Cell) - Cells / 2, cz = Mathf.FloorToInt(c.z / Cell) - Cells / 2;
        if (!pending && cx == lastX && cz == lastZ) return;
        // the view has jumped (a trip starts, the bus is put back on the road): the place on the road is looked up again and
        // everything found from the old place is forgotten - it had left earth lying on the paving
        if (lastX == int.MinValue || Mathf.Abs(cx - lastX) > 8 || Mathf.Abs(cz - lastZ) > 8)
        {
            director.Locate();
            for (int k = 0; k < held.Length; k++) { held[k] = long.MinValue; open[k] = 0; }
            free.SetPixelData(open, 0); free.Apply(false, false);
        }
        lastX = cx; lastZ = cz;
        int left = Time.timeSinceLevelLoad < 1f ? int.MaxValue : CellsPerFrame, guess = director.World.Geo.Index(director.S);
        bool changed = false;
        pending = false; openCells = 0;
        for (int z = 0; z < Cells; z++)
        {
            int wz = cz + Wrap(z - cz);
            for (int x = 0; x < Cells; x++)
            {
                int wx = cx + Wrap(x - cx), k = z * Cells + x;
                long key = ((long)wx << 32) ^ (uint)wz;
                if (held[k] != key)
                {
                    byte v = 0;
                    if (left > 0) { left--; v = Free((wx + 0.5f) * Cell, (wz + 0.5f) * Cell, guess); held[k] = key; }
                    else { pending = true; held[k] = long.MinValue; }        // flat until its turn comes
                    if (open[k] != v) { open[k] = v; changed = true; }
                }
                if (open[k] != 0) openCells++;
            }
        }
        if (changed) { Version++; free.SetPixelData(open, 0); free.Apply(false, false); }
    }

    /// <summary>Counts every change of the map of open earth.</summary>
    public int Version { get; private set; }

    /// <summary>Open earth, where something may grow (known within some 24 m of the patch's middle).</summary>
    public bool Open(float x, float z)
    {
        int wx = Mathf.FloorToInt(x / Cell), wz = Mathf.FloorToInt(z / Cell);
        if (wx < lastX || wz < lastZ || wx >= lastX + Cells || wz >= lastZ + Cells) return false;
        int k = Wrap(wz) * Cells + Wrap(wx);
        return open[k] != 0 && held[k] == (((long)wx << 32) ^ (uint)wz);
    }

    static int Wrap(int v) => v & (Cells - 1);

    byte Free(float x, float z, int guess)
    {
        var ws = director.World; var g = ws.Geo; var spec = ws.spec;
        ws.Field.Refine(x, z, guess, out int i, out float d, out float lat);
        float s = g.cum[i];
        if (spec.InCity(s) && d < 90f) return 0;
        if (ws.Field.Blocked(x, z, i, d, 1.1f)) return 0;
        if (spec.InTunnel(s, 12f) || spec.RoundaboutAt(s, 12f) >= 0 || (d < g.outer[i] + 9f && spec.BridgeAt(s, 8f) != null)) return 0;
        if (ws.NearVillageHouses(x, z) || ws.NearDhaba(s, lat)) return 0;
        return 255;
    }

    /// <summary>A flat grid over the reach, its y saying how far in from the rim a point is (1 inside, 0 at the edge).</summary>
    static Mesh Grid(float step)
    {
        int n = Mathf.RoundToInt(2f * Reach / step), row = n + 1;
        var v = new Vector3[row * row];
        for (int z = 0; z < row; z++)
            for (int x = 0; x < row; x++)
            {
                float px = -Reach + x * step, pz = -Reach + z * step;
                v[z * row + x] = new Vector3(px, Mathf.Clamp01((Reach - Mathf.Max(Mathf.Abs(px), Mathf.Abs(pz)) - step) / Rim), pz);
            }
        var t = new int[n * n * 6];
        int k = 0;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * row + x, b = a + row, c = b + 1, d = a + 1;      // clockwise from above
                if (((x + z) & 1) == 0) { t[k++] = a; t[k++] = b; t[k++] = c; t[k++] = a; t[k++] = c; t[k++] = d; }
                else { t[k++] = a; t[k++] = b; t[k++] = d; t[k++] = b; t[k++] = c; t[k++] = d; }
            }
        var m = new Mesh { name = "GroundPatch" };
        if (v.Length > 65000) m.indexFormat = IndexFormat.UInt32;
        m.vertices = v; m.triangles = t;
        m.bounds = new Bounds(Vector3.zero, new Vector3(2f * Reach, 200f, 2f * Reach));
        m.UploadMeshData(true);
        return m;
    }
}
