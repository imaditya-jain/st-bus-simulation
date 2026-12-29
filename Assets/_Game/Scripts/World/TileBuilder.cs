using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds one terrain tile (512 m square, 4 m height samples) of the corridor at run time from the TerrainField:
/// heights, four surface layers (dry grass, green crop, soil / murrum, forest floor or rock), trees by zone
/// (avenue trees with painted trunks along the road, trees on the field bunds, dense teak forest with bamboo,
/// village neem and mango), and instanced crops and grass (cotton, soybean, jowar, sugarcane, wild grass).
/// The work is split into steps so the streamer can spread it over several frames.
/// </summary>
public static class TileBuilder
{
    public const float Size = 512f;
    public const int HRes = 129, Coarse = 17;
    const int ARes = 128, DRes = 128;

    public class Result { public GameObject go; public string step = ""; }

    public static IEnumerator Build(WorldStreamer ws, int ix, int iz, Result result)
    {
        var field = ws.Field; var g = field.g; var spec = ws.spec; var assets = ws.assets;
        var origin = new Vector3(ix * Size, 0f, iz * Size);
        float cell = Size / (HRes - 1);

        // ---- nearest road point: a coarse grid of exact searches, refined for every height sample
        var coarse = new int[Coarse, Coarse];
        float cc = Size / (Coarse - 1);
        // every loop below yields as soon as the frame's streaming slice is spent (StreamClock), so a tile never takes a
        // frame of its own
        result.step = "nearest";
        for (int z = 0; z < Coarse; z++)
        {
            for (int x = 0; x < Coarse; x++)
            {
                int i = ws.road.NearestIndex(new Vector3(origin.x + x * cc, 0f, origin.z + z * cc), 4000f);
                coarse[z, x] = i < 0 ? 0 : i;
                if (StreamClock.Over) yield return null;          // a far corner's search is the longest single piece
            }
        }
        yield return null;
        result.step = "heights";

        var idx = new int[HRes * HRes];
        var dist = new float[HRes * HRes];
        var lat = new float[HRes * HRes];
        var hts = new float[HRes * HRes];
        float minH = float.MaxValue, maxH = float.MinValue;
        for (int z = 0; z < HRes; z++)
        {
            for (int x = 0; x < HRes; x++)
            {
                float wx = origin.x + x * cell, wz = origin.z + z * cell;
                int guess = coarse[Mathf.Clamp(Mathf.RoundToInt(z * cell / cc), 0, Coarse - 1), Mathf.Clamp(Mathf.RoundToInt(x * cell / cc), 0, Coarse - 1)];
                field.Refine(wx, wz, guess, out int id, out float d, out float l);
                int k = z * HRes + x;
                idx[k] = id; dist[k] = d; lat[k] = l;
                float h = field.Height(wx, wz, id, d, l) - field.StreetBed(wx, wz);
                hts[k] = h;
                if (h < minH) minH = h;
                if (h > maxH) maxH = h;
                if ((x & 7) == 7 && StreamClock.Over) yield return null;
            }
            if (StreamClock.Over) yield return null;
        }

        float baseY = minH - 2f, sizeY = Mathf.Max(12f, maxH - minH + 4f);
        var heights = new float[HRes, HRes];
        for (int z = 0; z < HRes; z++)
            for (int x = 0; x < HRes; x++) heights[z, x] = (hts[z * HRes + x] - baseY) / sizeY;

        var td = new TerrainData();
        td.heightmapResolution = HRes;
        td.size = new Vector3(Size, sizeY, Size);
        td.SetHeights(0, 0, heights);
        // holes at the tunnel portals (the cells where the land steps up over the bore)
        if (spec.tunnels != null && spec.tunnels.Length > 0)
        {
            int hr = HRes - 1;
            var solid = new bool[hr, hr];
            bool any = false;
            for (int z = 0; z < hr; z++)
                for (int x = 0; x < hr; x++)
                {
                    bool hole = false;
                    for (int c = 0; c < 4 && !hole; c++)
                    {
                        int k = (z + (c >> 1)) * HRes + x + (c & 1);
                        hole = field.TunnelHole(idx[k], dist[k]);
                    }
                    solid[z, x] = !hole; any |= hole;
                }
            if (any) td.SetHoles(0, 0, solid);
        }
        yield return null;

        // ---- surface layers
        result.step = "splat";
        td.alphamapResolution = ARes;
        td.terrainLayers = assets.layers;
        var alpha = new float[ARes, ARes, 4];
        float acell = Size / ARes;
        for (int z = 0; z < ARes; z++)
            for (int x = 0; x < ARes; x++)
            {
                if ((x & 15) == 0 && (x | z) != 0 && StreamClock.Over) yield return null;
                float fx = (x + 0.5f) * acell / cell, fz = (z + 0.5f) * acell / cell;
                int hx = Mathf.Clamp(Mathf.RoundToInt(fx), 0, HRes - 1), hz = Mathf.Clamp(Mathf.RoundToInt(fz), 0, HRes - 1);
                int k = hz * HRes + hx;
                float sx = (hts[hz * HRes + Mathf.Min(HRes - 1, hx + 1)] - hts[hz * HRes + Mathf.Max(0, hx - 1)]) / (2f * cell);
                float sz = (hts[Mathf.Min(HRes - 1, hz + 1) * HRes + hx] - hts[Mathf.Max(0, hz - 1) * HRes + hx]) / (2f * cell);
                float slope = Mathf.Sqrt(sx * sx + sz * sz);
                var w = field.Splat(origin.x + (x + 0.5f) * acell, origin.z + (z + 0.5f) * acell, idx[k], dist[k], lat[k], slope);
                alpha[z, x, 0] = w.x; alpha[z, x, 1] = w.y; alpha[z, x, 2] = w.z; alpha[z, x, 3] = w.w;
            }
        yield return null;
        result.step = "setsplat";
        td.SetAlphamaps(0, 0, alpha);
        yield return null;
        result.step = "trees";

        // ---- trees
        var rnd = new System.Random(spec.seed * 7919 + ix * 104729 + iz * 1299709);
        var trees = new List<TreeInstance>(512);
        var near = new List<NearTree>(128);
        if (assets.trees != null && assets.trees.Length > 0)
        {
            var protos = new TreePrototype[assets.trees.Length];
            for (int p = 0; p < protos.Length; p++) protos[p] = new TreePrototype { prefab = ws.TerrainTree(p) };
            td.treePrototypes = protos;
            var plant = PlantTrees(ws, origin, cell, idx, dist, lat, hts, baseY, sizeY, rnd, trees, near);
            while (plant.MoveNext()) yield return null;
            result.step = "settrees";
            td.SetTreeInstances(trees.ToArray(), false);
        }
        yield return null;

        // ---- crops and grass (instanced terrain details)
        if (assets.details != null && assets.details.Length > 0 && GameSettings.Graphics != GameSettings.Preset.Low)
        {
            result.step = "details";
            var place = PlaceDetails(ws, td, origin, cell, idx, dist, lat, rnd);
            while (place.MoveNext()) yield return null;
            yield return null;
        }
        result.step = "terrain";

        // put together switched off, switched on a step later, the collider a step after that (Terrain.CreateTerrainGameObject
        // did all three at once: one 15-30 ms step on a phone)
        var go = new GameObject($"Tile_{ix}_{iz}");
        go.SetActive(false);
        go.transform.position = new Vector3(origin.x, baseY, origin.z);
        go.transform.SetParent(ws.TileRoot, true);
        var t = go.AddComponent<Terrain>();
        t.terrainData = td;
        t.groupingID = 7;
        t.allowAutoConnect = true;
        t.drawInstanced = true;
        t.heightmapPixelError = GameSettings.TerrainPixelError;
        t.basemapDistance = 220f;
        t.treeDistance = GameSettings.TreeDistance;
        // the preset's values (GameSettings.Apply sets the same on every tile when they change)
        t.treeBillboardDistance = GameSettings.TreeDistance * 0.5f;
        t.treeMaximumFullLODCount = GameSettings.FullTrees;
        t.detailObjectDistance = GameSettings.DetailDistance;
        t.detailObjectDensity = GameSettings.DetailDensity;
        t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (ws.terrainMaterial != null) t.materialTemplate = ws.terrainMaterial;
        if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
        yield return null;
        result.step = "activate";
        go.SetActive(true);
        yield return null;
        result.step = "collider";
        go.AddComponent<TerrainCollider>().terrainData = td;        // its trees have no colliders in play (TerrainTree)
        // capsules for the trees within 40 m of the road (the ones a bus can reach), 8 at a time
        if (Application.isPlaying && near.Count > 0 && ws.TreeCapsules != null)
        {
            yield return null;
            result.step = "treecolliders";
            var holder = new GameObject("TreeColliders");
            holder.transform.SetParent(go.transform, false);
            var at = go.transform.position;
            for (int i = 0; i < near.Count; i++)
            {
                var nt = near[i];
                var cap = ws.TreeCapsules[nt.proto];
                if (cap.y <= 0f) continue;
                var capsule = holder.AddComponent<CapsuleCollider>();
                capsule.center = nt.pos - at + new Vector3(0f, cap.x * nt.h, 0f);
                capsule.radius = cap.y * nt.w;
                capsule.height = cap.z * nt.h;
                if ((i & 7) == 7 && StreamClock.Over) yield return null;
            }
        }
        result.go = go;
    }

    /// <summary>A tree within 40 m of the road: where it stands, its kind and its scale (for its capsule).</summary>
    public struct NearTree { public Vector3 pos; public int proto; public float w, h; }

    // ------------------------------------------------------------------ trees

    static IEnumerator PlantTrees(WorldStreamer ws, Vector3 origin, float cell, int[] idx, float[] dist, float[] lat, float[] hts, float baseY, float sizeY,
                           System.Random rnd, List<TreeInstance> trees, List<NearTree> near)
    {
        bool nearRoad = false;                       // the sample being planted lies within 40 m of the road's edge
        var field = ws.Field; var g = field.g; var spec = ws.spec; var assets = ws.assets;
        var byRole = new List<int>[6];
        for (int r = 0; r < 6; r++) byRole[r] = new List<int>();
        for (int p = 0; p < assets.trees.Length; p++) byRole[Mathf.Clamp(assets.treeRole[p], 0, 5)].Add(p);
        int Pick(int role, int fallback) { var l = byRole[role].Count > 0 ? byRole[role] : byRole[fallback]; return l.Count > 0 ? l[rnd.Next(l.Count)] : 0; }
        float density = GameSettings.Graphics == GameSettings.Preset.Low ? 0.45f : GameSettings.Graphics == GameSettings.Preset.Medium ? 0.75f : 1f;

        void Add(float wx, float wz, int proto, float scale)
        {
            float nx = (wx - origin.x) / Size, nz = (wz - origin.z) / Size;
            if (nx < 0f || nx >= 1f || nz < 0f || nz >= 1f) return;
            float fx = nx * (HRes - 1), fz = nz * (HRes - 1);
            int x0 = Mathf.Min(HRes - 2, (int)fx), z0 = Mathf.Min(HRes - 2, (int)fz);
            float tx = fx - x0, tz = fz - z0;
            float h = Mathf.Lerp(Mathf.Lerp(hts[z0 * HRes + x0], hts[z0 * HRes + x0 + 1], tx), Mathf.Lerp(hts[(z0 + 1) * HRes + x0], hts[(z0 + 1) * HRes + x0 + 1], tx), tz);
            float s = scale * (0.85f + (float)rnd.NextDouble() * 0.35f);
            float tint = 0.88f + (float)rnd.NextDouble() * 0.12f;
            trees.Add(new TreeInstance
            {
                position = new Vector3(nx, (h - baseY - 0.05f) / sizeY, nz),
                prototypeIndex = proto, widthScale = s, heightScale = s * (0.9f + (float)rnd.NextDouble() * 0.25f),
                rotation = (float)rnd.NextDouble() * Mathf.PI * 2f, color = new Color(tint, tint, tint, 1f), lightmapColor = Color.white,
            });
            if (nearRoad) near.Add(new NearTree { pos = new Vector3(wx, h - 0.05f, wz), proto = proto, w = s, h = trees[trees.Count - 1].heightScale });
        }

        // sample on a jittered grid; the zone decides how dense and which kinds
        const float step = 7f;
        int n = Mathf.CeilToInt(Size / step);
        for (int gz = 0; gz < n; gz++)
            for (int gx = 0; gx < n; gx++)
            {
                if ((gx & 7) == 0 && (gx | gz) != 0 && StreamClock.Over) yield return null;
                float wx = origin.x + (gx + (float)rnd.NextDouble()) * step, wz = origin.z + (gz + (float)rnd.NextDouble()) * step;
                int hx = Mathf.Clamp(Mathf.RoundToInt((wx - origin.x) / cell), 0, HRes - 1), hz = Mathf.Clamp(Mathf.RoundToInt((wz - origin.z) / cell), 0, HRes - 1);
                int k = hz * HRes + hx;
                field.Refine(wx, wz, idx[k], out int id, out float d, out float l);
                nearRoad = d - g.outer[id] < 40f;
                float s = g.cum[id];
                if (d > 900f) continue;
                if (field.Blocked(wx, wz, id, d, 3.5f)) continue;
                if (spec.InCity(s) && d < 60f) continue;                   // the city's own trees and buildings are there
                if (ws.NearVillageHouses(wx, wz)) continue;
                int zone = field.ZoneAt(s, l, wx, wz);
                double r = rnd.NextDouble();
                // groves: dense clumps of mixed trees on both sides of the road (the jungle look of the Vidarbha highways)
                float grove = Grove(s, l, d - g.outer[id], spec.seed);
                if (grove > 0f && !spec.InCity(s) && zone != 4)
                {
                    if (r < 0.62 * density * grove) Add(wx, wz, rnd.NextDouble() < 0.5 ? Pick(3, 2) : rnd.NextDouble() < 0.5 ? Pick(0, 2) : Pick(4, 2), 1f + 0.15f * (float)rnd.NextDouble());
                    continue;
                }
                // the paved edge here: the shoulder, plus a stop's lay-by (left) or a U-turn widening
                float o = g.outer[id] + (l < 0f ? CorridorBuilder.LaybyWidth(ws, id, -1) : 0f) + CorridorBuilder.LoonWidth(ws, id);
                // avenue: a row each side, 6-10 m from the edge, a tree every 11-19 m (not on expressways' edges, not in towns)
                if (d < o + 11f)
                {
                    if (d < o + 5.5f || spec.InCity(s) || ws.NearDhaba(s, l)) continue;
                    if (r < (spec.expressway ? 0.12 : 0.36) * density) Add(wx, wz, r < 0.2 ? Pick(1, 0) : Pick(0, 2), 1.05f);
                    continue;
                }
                switch (zone)
                {
                    case 2:   // forest: teak and mixed trees, bamboo clumps; thick near the road
                        if (d > 420f && r > 0.35) break;
                        if (r < (d < 200f ? 0.8 : 0.6) * density) Add(wx, wz, rnd.NextDouble() < 0.12 ? Pick(5, 3) : Pick(3, 2), 1f);
                        break;
                    case 1:   // farm: trees on the bunds, now and then a big one in a field
                    {
                        field.Parcel(s, l, out float bund);
                        if (bund > 0.5f && r < 0.10 * density) Add(wx, wz, Pick(2, 0), 0.95f);
                        else if (r < 0.006 * density) Add(wx, wz, Pick(4, 2), 1.25f);
                        break;
                    }
                    case 3: if (r < 0.35 * density) Add(wx, wz, Pick(4, 2), 0.8f); break;          // orchard
                    case 4: if (r < 0.07 * density) Add(wx, wz, Pick(4, 0), 1f); break;            // village and town edges
                    default: if (r < 0.03 * density) Add(wx, wz, Pick(2, 0), 0.9f); break;          // scrub: babool and the odd neem
                }
            }
    }

    /// <summary>
    /// 0..1 inside a grove: every 110 m along each side of the road about half the stretches hold a clump of trees 12 to 55 m
    /// out from the edge, 10 - 24 m across (deterministic, so tiles rebuilt later match).
    /// </summary>
    static float Grove(float s, float lat, float fromEdge, int seed)
    {
        if (fromEdge < 9f || fromEdge > 90f) return 0f;
        int side = lat < 0f ? -1 : 1;
        int cell = Mathf.FloorToInt(s / 110f);
        float best = 0f;
        for (int c = cell - 1; c <= cell + 1; c++)
        {
            float h = TerrainField.Hash(c * 1.37f + side * 7.1f, seed * 0.013f + side);
            if (h > 0.52f) continue;
            float cs = c * 110f + 20f + 70f * TerrainField.Hash(c * 3.1f, side * 2.3f + seed * 0.01f);
            float co = 12f + 43f * TerrainField.Hash(c * 5.7f + side, 1.9f);
            float rad = 10f + 14f * TerrainField.Hash(c * 2.9f, side * 4.4f);
            float dd = Mathf.Sqrt((s - cs) * (s - cs) + (fromEdge - co) * (fromEdge - co));
            best = Mathf.Max(best, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rad * 0.6f, rad, dd)));
        }
        return best;
    }

    // ------------------------------------------------------------------ crops and grass

    static IEnumerator PlaceDetails(WorldStreamer ws, TerrainData td, Vector3 origin, float cell, int[] idx, float[] dist, float[] lat, System.Random rnd)
    {
        var field = ws.Field; var g = field.g; var spec = ws.spec; var kinds = ws.assets.details;
        var protos = new DetailPrototype[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
        {
            var k = kinds[i];
            var p = new DetailPrototype
            {
                minWidth = k.minW, maxWidth = k.maxW, minHeight = k.minH, maxHeight = k.maxH,
                healthyColor = k.healthy, dryColor = k.dry, noiseSpread = 0.3f,
            };
            if (k.mesh != null)
            {
                p.prototype = k.mesh; p.usePrototypeMesh = true; p.renderMode = DetailRenderMode.VertexLit; p.useInstancing = true;
            }
            else
            {
                p.prototypeTexture = k.texture; p.usePrototypeMesh = false; p.renderMode = DetailRenderMode.Grass; p.useInstancing = false;
            }
            protos[i] = p;
        }
        td.detailPrototypes = protos;
        td.SetDetailResolution(DRes, 16);
        var layers = new int[kinds.Length][,];
        for (int i = 0; i < kinds.Length; i++) layers[i] = new int[DRes, DRes];
        int Layer(int role) { for (int i = 0; i < kinds.Length; i++) if (kinds[i].role == role) return i; return -1; }
        int grass = Layer(0), cotton = Layer(1), soy = Layer(2), jowar = Layer(3), cane = Layer(4), under = Layer(5);
        float dcell = Size / DRes;
        for (int z = 0; z < DRes; z++)
            for (int x = 0; x < DRes; x++)
            {
                if ((x & 15) == 0 && (x | z) != 0 && StreamClock.Over) yield return null;
                float wx = origin.x + (x + 0.5f) * dcell, wz = origin.z + (z + 0.5f) * dcell;
                int hx = Mathf.Clamp(Mathf.RoundToInt((x + 0.5f) * dcell / cell), 0, HRes - 1), hz = Mathf.Clamp(Mathf.RoundToInt((z + 0.5f) * dcell / cell), 0, HRes - 1);
                int k = hz * HRes + hx;
                int id = idx[k]; float d = dist[k], l = lat[k];
                if (d > 380f) continue;                                       // crops and grass only where the eye can see them
                if (field.Blocked(wx, wz, id, d, 1.5f)) continue;
                float s = g.cum[id];
                int zone = field.ZoneAt(s, l, wx, wz);
                float n = Mathf.PerlinNoise(wx * 0.09f, wz * 0.09f);
                if (d < g.outer[id] + 9f) { if (grass >= 0) layers[grass][z, x] = n > 0.45f ? 3 : 1; continue; }
                switch (zone)
                {
                    case 1:
                    {
                        int parcel = field.Parcel(s, l, out float bund);
                        if (bund > 0.4f) { if (grass >= 0) layers[grass][z, x] = 3; break; }
                        if (parcel == TerrainField.FarmGreen)
                        {
                            // cotton in most green fields, soybean in the others
                            bool isCotton = TerrainField.Hash(Mathf.Floor(s / 90f), Mathf.Floor(Mathf.Abs(l) / 50f)) < 0.6f;
                            int layer = isCotton ? cotton : soy;
                            if (layer >= 0) layers[layer][z, x] = isCotton ? 6 : 9;
                        }
                        else if (parcel == TerrainField.FarmJowar) { if (jowar >= 0) layers[jowar][z, x] = 10; }
                        else if (parcel == TerrainField.FarmCane) { if (cane >= 0) layers[cane][z, x] = 5; }
                        else if (parcel == TerrainField.FarmStubble) { if (grass >= 0) layers[grass][z, x] = n > 0.6f ? 2 : 0; }
                        break;
                    }
                    case 2: if (under >= 0) layers[under][z, x] = n > 0.35f ? 4 : 1; if (grass >= 0) layers[grass][z, x] = 2; break;
                    case 3: if (grass >= 0) layers[grass][z, x] = 3; break;
                    case 4: if (grass >= 0 && n > 0.55f) layers[grass][z, x] = 2; break;
                    default: if (grass >= 0) layers[grass][z, x] = n > 0.3f ? 4 : 1; break;
                }
            }
        yield return null;
        for (int i = 0; i < kinds.Length; i++) td.SetDetailLayer(0, 0, i, layers[i]);
    }
}
