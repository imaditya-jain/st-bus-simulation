using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The real cities at both ends of a route, from OpenStreetMap (© OpenStreetMap contributors, ODbL), at full size:
///   streets as they are, every building footprint within ~260 m of the bus's road, extruded to its floor count
///   (or a likely height), walls facing the road with shop fronts and detailed facades from the town atlas, real shop and
///   landmark names on signboards (Marathi when the map has it), temples / mosques / stupas, construction sites
///   (frame, scaffolding, tin barricades, a tower crane), a road-works zone, and the Nagpur Metro viaduct where it runs.
/// Walls away from the road use cheap tiling wall textures so a city stays light enough for a phone.
/// </summary>
public static class CityBuilder
{
    const string Art = "Assets/_Game/Art";
    const float Corridor = 400f;          // metres either side of the bus's road (the town had ended at 260 m)

    static RoadPath road;
    static RouteSpec S;
    static Material atlas, roof, signMat, concrete, bamboo, net, tin, crane, cone;
    static Material[] walls;
    static System.Random rnd;

    class Mesh4
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] t;
        public Mesh4(int subs) { t = new List<int>[subs]; for (int i = 0; i < subs; i++) t[i] = new List<int>(); }

        /// <summary>Quad seen from outside: bottom-right, bottom-left, top-left, top-right (clockwise), UVs unmirrored.</summary>
        public void Quad(int sub, Vector3 br, Vector3 bl, Vector3 tl, Vector3 tr, Vector2 uv0, Vector2 uv1)
        {
            int s = v.Count;
            v.Add(bl); v.Add(br); v.Add(tr); v.Add(tl);
            uv.Add(uv0); uv.Add(new Vector2(uv1.x, uv0.y)); uv.Add(uv1); uv.Add(new Vector2(uv0.x, uv1.y));
            t[sub].AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
        }

        /// <summary>Leaves out every triangle whose centre `on` picks (the vertices stay, unused); the count dropped.</summary>
        public int DropWhere(System.Func<Vector3, bool> on)
        {
            int dropped = 0;
            for (int sub = 0; sub < t.Length; sub++)
            {
                var keep = new List<int>(t[sub].Count);
                for (int i = 0; i + 2 < t[sub].Count; i += 3)
                {
                    var c = (v[t[sub][i]] + v[t[sub][i + 1]] + v[t[sub][i + 2]]) / 3f;
                    if (on(c)) { dropped++; continue; }
                    keep.Add(t[sub][i]); keep.Add(t[sub][i + 1]); keep.Add(t[sub][i + 2]);
                }
                t[sub].Clear(); t[sub].AddRange(keep);
            }
            return dropped;
        }

        public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, float uvScale)
        {
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            uv.Add(new Vector2(a.x, a.z) * uvScale); uv.Add(new Vector2(b.x, b.z) * uvScale); uv.Add(new Vector2(c.x, c.z) * uvScale);
            t[sub].AddRange(new[] { s, s + 1, s + 2 });
        }

        public void Box(int sub, Vector3 centre, Quaternion rot, Vector3 size, Vector2 uv0, Vector2 uv1)
        {
            var h = size * 0.5f;
            Vector3 P(float x, float y, float z) => centre + rot * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(sub, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), uv0, uv1);       // +z face
            Quad(sub, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), uv0, uv1);   // -z
            Quad(sub, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), uv0, uv1);   // -x
            Quad(sub, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), uv0, uv1);       // +x
            Quad(sub, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), uv0, uv1);       // top
            // the underside wherever it can be seen: a box whose bottom stands clear of the ground (the metro's box girder and
            // its pier caps, a station's platforms and concourse, walkways and stairs, canopies, balconies). Boxes had five
            // faces, so from the road under the metro its deck was not drawn at all - only the columns stood, "nothing on
            // the pillars" - while every picture from above showed it whole. A box standing on the ground keeps five.
            var under = P(0f, -1f, 0f);
            if (Lifted(under)) Quad(sub, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), uv0, uv1);   // bottom
        }

        public Mesh Save(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetUVs(0, uv);
            m.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) m.SetTriangles(t[i], i);
            m.RecalculateNormals(); m.RecalculateBounds();
            Directory.CreateDirectory("Assets/_Game/Models/City");
            AssetDatabase.CreateAsset(m, $"Assets/_Game/Models/City/{name}.asset");
            return m;
        }
    }

    // atlas cells (same layout as TownBuilder / tools/make_art.py)
    static Rect Cell(int col, int row)
    {
        float u0 = (col * 256 + 6) / 2048f, u1 = ((col + 1) * 256 - 6) / 2048f;
        float v1 = 1f - (row * 256 + 6) / 2048f, v0 = 1f - ((row + 1) * 256 - 6) / 2048f;
        return Rect.MinMaxRect(u0, v0, u1, v1);
    }

    static void Materials(string cityId)
    {
        atlas = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Town_Facades.mat");
        if (atlas == null) atlas = Day1Setup.Mat("Town_Facades", Color.white, 0.12f, 0f, AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Town/town_atlas.png"));
        FacadeMaps(atlas);
        walls = new Material[8];
        for (int k = 0; k < 8; k++)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Town/wall_tile_{k}.png");
            // (the glass styles a little glossier)
            walls[k] = Day1Setup.Mat("City_Wall" + k, Color.white, k == 3 || k == 1 ? 0.35f : 0.1f, 0f, tex);
            NightWindows(walls[k], k);
        }
        roof = Day1Setup.Mat("City_Roof", Color.white, 0.05f, 0f, AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Town/roof_tile.png"));
        var signs = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Town/signs_{cityId}.png");
        signMat = signs != null ? Day1Setup.Mat("Town_Facades_Signs_" + cityId, Color.white, 0.2f, 0f, signs) : null;
        if (signMat != null)
        {
            signMat.SetTexture("_EmissionMap", signs); signMat.EnableKeyword("_EMISSION"); signMat.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(signMat);
        }
        concrete = Day1Setup.Mat("City_Concrete", new Color(0.62f, 0.61f, 0.58f), 0.08f);
        bamboo = Day1Setup.Mat("City_Bamboo", new Color(0.55f, 0.42f, 0.24f), 0.15f);
        net = Day1Setup.Mat("City_GreenNet", new Color(0.10f, 0.42f, 0.18f), 0.05f);
        tin = Day1Setup.Mat("City_TinBarricade", new Color(0.15f, 0.33f, 0.58f), 0.18f, 0f);     // painted tin, matte (it had blazed in the headlights)
        crane = Day1Setup.Mat("City_Crane", new Color(0.95f, 0.72f, 0.08f), 0.35f, 0.3f);
        cone = Day1Setup.Mat("City_Cone", new Color(1f, 0.45f, 0.05f), 0.3f);
    }

    // ------------------------------------------------------------------ entry

    /// <summary>Builds one city (start or end of the route). occupied: places already taken (stands, stops) in TownBuilder.</summary>
    internal static int Build(Transform holder, RouteSpec spec, RealPlan.City city, bool start, System.Func<Vector3, Vector3, bool> free, List<Rect> treeClear)
    {
        S = spec;
        road = Object.FindAnyObjectByType<RoadPath>();
        string cityId = start ? spec.from.stopId : spec.to.stopId;
        rnd = new System.Random(cityId.GetHashCode() & 0x7fffffff);
        Materials(cityId);
        float L = road.Length;
        float s0 = start ? 0f : spec.cityEnd, s1 = start ? spec.cityStart : L;
        road.PoseAt(start ? 15f : L - 15f, 0f, out var cityPos, out _);
        float y = cityPos.y;                                      // only a fallback: everything sits on the real ground

        var root = new GameObject("City_" + cityId).transform;
        root.SetParent(holder, false);

        AtGradeBridges(city, s0, s1);
        Streets(root, cityId, city, y, s0, s1);
        // the whole street network for the GPS map (every street of the city, not only the ones beside our road), with
        // the flyovers drawn as main roads
        var net = new List<(List<Vector2>, byte)>();
        foreach (var f in city.flyovers) if (f.line.Count > 1 && PolyLength(f.line) >= 45f) net.Add((f.line, (byte)2));
        foreach (var st in city.streets)
        {
            string t = st.type ?? "";
            byte kind = t == "trunk" || t == "primary" || t == "secondary" || t == "tertiary" ? (byte)2 : t == "residential" || t == "unclassified" || t == "living_street" ? (byte)1 : (byte)0;
            net.Add((st.line, kind));
        }
        root.gameObject.AddComponent<MapStreets>().Set(net);
        int filled = FillFrontage(city, start, s0, s1);
        int blocks = FillBlocks(city, start, s0, s1);
        Debug.Log($"City {cityId}: {blocks} lots filled behind the frontage (buildings, gardens, playgrounds)");
        int n = Buildings(root, cityId, city, y, s0, s1, free, treeClear);
        Grounds(root, cityId);
        PlaceKit(root, cityId);
        Debug.Log($"City {cityId}: {filled} frontage plots added where the map has no buildings");
        RoadWorks(root, start, y, s0, s1);
        bool realMetro = RealMetro(root, city, s0, s1);
        if (spec.metro && start && !realMetro) Metro(root, y);
        Flyovers(root, city, s0, s1);
        Chowks(root, city, s0, s1);
        JunctionGaps(cityId, s0, s1);
        Landmarks(root, city, s0, s1, free, treeClear);
        // the city's famous monuments at their real places (Deekshabhoomi, Bibi Ka Maqbara, Shaniwar Wada ...)
        int mons = Monuments.Build(root, S.plan, !start, cityId, road, Ground);
        if (mons > 0) Debug.Log($"City {cityId}: {mons} monuments");
        // static batching for the drawn city; the kit buildings stay prefab instances (shared meshes, the SRP batcher draws
        // them cheaply) - batched, each copy's vertices were stored again in the scene (a hundred buildings a city)
        Audit(root, cityId);
        var kitRoot = root.Find("KitBuildings");
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            if (kitRoot != null && r.transform.IsChildOf(kitRoot)) continue;
            if (PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject) != null) continue;
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
        }
        return n;
    }

    /// <summary>
    /// The city checked as built, every route, every city (logged as CITYAUDIT, the RunAll log keeps it):
    ///   solid       anything big enough to drive into (over 2.5 m across and 1.5 m tall, standing above the ground) has a
    ///               collider on it or above it - a pass-through structure is named, and given a mesh collider here
    ///   upright     kit buildings stand straight (no model tipped over or upside down)
    ///   streets     dead ends that are not at the corridor's edge (a street that just stops in the town), pieces, length
    ///   in the way  nothing solid standing on a street's carriageway (a pole, a building corner, a tree's trunk)
    /// </summary>
    static void Audit(Transform root, string cityId)
    {
        int fixedSolid = 0, tilted = 0, blocking = 0, piersOnStreets = 0;
        var names = new List<string>();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            var b = r.bounds;
            if (b.size.y < 1.5f || Mathf.Max(b.size.x, b.size.z) < 2.5f) continue;
            string n = r.name;
            // (not the street and road markings - a collider over the carriageway is a bump under the wheels - nor the
            // rails on the metro's deck, nor the building facades, which have their collider beside them)
            if (n == "Streets" || n == "StreetPoles" || n == "Buildings" || n.StartsWith("Station") || n.Contains("Falsework") || n.Contains("Paint") || n.Contains("Lamps")
                || n.Contains("Signs") || n.Contains("Crossing") || n.Contains("Marking") || n.Contains("Track")) continue;
            if (r.GetComponentInParent<Collider>() != null || r.GetComponentInChildren<Collider>() != null) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            r.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            fixedSolid++; if (names.Count < 12) names.Add(n);
        }
        var kitRoot = root.Find("KitBuildings");
        if (kitRoot != null)
            foreach (Transform k in kitRoot)
                if (Vector3.Dot(k.up, Vector3.up) < 0.98f) { tilted++; k.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(k.forward, Vector3.up), Vector3.up); }
        int deadEnds = 0;
        if (builtNet != null)
        {
            var degree = new int[builtNet.nodes.Length];
            for (int e = 0; e < builtNet.EdgeCount; e++) { degree[builtNet.edgeA[e]]++; degree[builtNet.edgeB[e]]++; }
            for (int i = 0; i < degree.Length; i++)
            {
                if (degree[i] != 1 || builtNet.nodeRoadS[i] >= 0f) continue;
                var p = builtNet.nodes[i];
                if (road.ProjectNear(p, Corridor + 40f, out _, out float lat) && Mathf.Abs(lat) < Corridor - 25f) deadEnds++;
            }
            foreach (var col in root.GetComponentsInChildren<Collider>())
            {
                if (col == null) continue;                                         // taken off already with its object
                if (col is MeshCollider || col.GetComponentInParent<StreetNet>() != null) continue;
                var c = col.bounds.center;
                if (!builtNet.OnStreet(new Vector3(c.x, 0f, c.z), -0.3f)) continue;
                // a pier is part of its viaduct (the street passes between the piers in the real city): counted only;
                // anything small and standing on its own (a signal pole, a post) is taken off the street
                if (col.name.Contains("Pier")) { piersOnStreets++; continue; }
                if (col.bounds.size.x < 3f && col.bounds.size.z < 3f)
                {
                    blocking++;
                    // one of many on a shared object (the street poles' colliders): only it; a post of its own: all of it
                    if (col.GetComponents<Collider>().Length > 1) Object.DestroyImmediate(col); else Object.DestroyImmediate(col.gameObject);
                }
            }
        }
        Debug.Log($"CITYAUDIT {S.id} {cityId}: {fixedSolid} pass-through structures made solid{(names.Count > 0 ? " (" + string.Join(", ", names) + ")" : "")}, "
                  + $"{tilted} kit buildings stood up straight, {blocking} posts taken off street carriageways ({piersOnStreets} viaduct piers on streets), {deadEnds} dead-end streets inside the town"
                  + (builtNet != null ? $", network {builtNet.nodes.Length} nodes / {builtNet.EdgeCount} edges" : ""));
    }

    /// <summary>The ground at a map position, as the game builds it (TerrainField).</summary>
    static float Ground(Vector2 p) => RoadBuilder.GroundAt(new Vector3(p.x, 0f, p.y));

    /// <summary>A point more than 0.3 m over the ground (or over our road's surface): a box's underside there can be seen.</summary>
    static bool Lifted(Vector3 p)
    {
        try { return p.y > Ground(new Vector2(p.x, p.z)) + 0.3f; }
        catch (System.Exception) { return true; }
    }

    /// <summary>
    /// The road through a city keeps its frontage where OpenStreetMap has few buildings mapped (a town's outskirts, a small
    /// town): plots along both sides, each a rectangle facing the road 3 to 5.5 m back from its edge (the footpath and the
    /// parking in front), 6 to 14 m wide and 10 to 18 m deep; shop rows of two to four floors near the centre, houses of one
    /// or two further out. A plot is left empty where a mapped building stands, a street meets the road (its mouth stays
    /// open) or a chowk is; Buildings() then checks it like any mapped building (the footpath, the stands, the stops).
    /// </summary>
    /// <summary>Points in a uniform grid: "is any point within r of here" looks only at the nearby cells.</summary>
    class Grid2
    {
        readonly float cell; readonly Dictionary<(int, int), List<Vector2>> cells = new Dictionary<(int, int), List<Vector2>>();
        public Grid2(float cell) { this.cell = cell; }
        (int, int) Key(Vector2 p) => (Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell));
        public void Add(Vector2 p) { var k = Key(p); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Vector2>(); l.Add(p); }
        public bool AnyWithin(Vector2 p, float r)
        {
            int n = Mathf.CeilToInt(r / cell); var (cx, cy) = Key(p); float r2 = r * r;
            for (int x = cx - n; x <= cx + n; x++)
                for (int y = cy - n; y <= cy + n; y++)
                    if (cells.TryGetValue((x, y), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < r2) return true;
            return false;
        }
    }

    // downloaded buildings (CityKit) placed on frontage plots: prefab, centre, facing (away from the road), scale
    static readonly List<(GameObject prefab, Vector2 m, Vector2 outw, float scale)> kitPlaced = new List<(GameObject, Vector2, Vector2, float)>();
    static Dictionary<string, List<(GameObject prefab, Vector2 size)>> kit;

    /// <summary>A kit building of this role that fits a plot (width along the road, depth away from it), and its scale.</summary>
    static GameObject PickKit(string role, float w, float depth, System.Random rng, out float scale)
    {
        scale = 1f;
        if (kit == null)
        {
            kit = new Dictionary<string, List<(GameObject, Vector2)>>();
            foreach (var r in new[] { "shop", "office", "apartment", "house", "school", "stall" }) kit[r] = CityKit.Of(r);
        }
        if (!kit.TryGetValue(role, out var list) || list.Count == 0) return null;
        for (int tries = 0; tries < 4; tries++)
        {
            var (prefab, size) = list[rng.Next(list.Count)];
            float sc = Mathf.Clamp(w / Mathf.Max(1f, size.x), 0.8f, 1.2f);
            if (size.x * sc <= w + 2f && size.y * sc <= depth + 6f) { scale = sc; return prefab; }
        }
        return null;
    }

    // the gardens and school compounds FillFrontage laid out (centre, along the road, away from it, width, depth, school)
    static readonly List<(Vector2 m, Vector2 along, Vector2 outw, float w, float depth, bool school)> grounds = new List<(Vector2, Vector2, Vector2, float, float, bool)>();
    // the small things that fill a town between its buildings: house front yards and pockets of ground no house fits
    // (kind 0 lawn with a tree, 1 lawn, 2 paved, 3 a tree alone at the town's edge), and the compound walls round the yards
    static readonly List<(Vector2 m, Vector2 t, Vector2 n, float w, float d, int kind)> yards = new List<(Vector2, Vector2, Vector2, float, float, int)>();
    static readonly List<(Vector2 a, Vector2 b)> compoundWalls = new List<(Vector2, Vector2)>();
    // the avenue trees along the main streets (Nagpur's main roads are lined with them): chosen with the streets, so no
    // plot is laid on them, planted with the gardens
    static readonly List<Vector2> avenueTrees = new List<Vector2>();
    static readonly List<(Vector2 c, Vector2 t, float w)> gates = new List<(Vector2, Vector2, float)>();

    const int MaxKitFromMap = 30;
    static int kitFromMap;

    /// <summary>
    /// The footprint's best-fitting rectangle (its sides along one of its own edges, the smallest area); if the footprint
    /// is nearly that rectangle and a kit building of the right kind (by storeys: apartments from four up, shops and offices
    /// near the road, houses) fits it (front width within 20 %, depth not more than 35 % over), that building is put there,
    /// its front to the side facing our road. Returns false when nothing fits (the footprint is drawn as before).
    /// </summary>
    static bool KitForFootprint(List<Vector2> poly, int levels, float toRoad)
    {
        float area = Mathf.Abs(Area(poly));
        float best = float.MaxValue; Vector2 bu = Vector2.right, bv = Vector2.up; float bu0 = 0, bu1 = 0, bv0 = 0, bv1 = 0;
        for (int i = 0; i < poly.Count; i++)
        {
            var d = poly[(i + 1) % poly.Count] - poly[i];
            if (d.sqrMagnitude < 0.25f) continue;
            var u = d.normalized; var v = new Vector2(-u.y, u.x);
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var q in poly) { float a = Vector2.Dot(q, u), b = Vector2.Dot(q, v); u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); v0 = Mathf.Min(v0, b); v1 = Mathf.Max(v1, b); }
            float ar = (u1 - u0) * (v1 - v0);
            if (ar < best) { best = ar; bu = u; bv = v; bu0 = u0; bu1 = u1; bv0 = v0; bv1 = v1; }
        }
        if (best <= 0f || area / best < 0.82f) return false;
        var centre = bu * ((bu0 + bu1) * 0.5f) + bv * ((bv0 + bv1) * 0.5f);
        // which of the four sides faces our road: the side whose outward normal points most towards it
        var toward = FaceTowards(centre, out _);
        Vector2 outw; float frontW, depth;
        float du = bu1 - bu0, dv = bv1 - bv0;
        if (Mathf.Abs(Vector2.Dot(toward, bu)) > Mathf.Abs(Vector2.Dot(toward, bv))) { outw = -bu * Mathf.Sign(Vector2.Dot(toward, bu)); frontW = dv; depth = du; }
        else { outw = -bv * Mathf.Sign(Vector2.Dot(toward, bv)); frontW = du; depth = dv; }
        string role = levels >= 4 ? "apartment" : toRoad < 40f && levels >= 2 ? (rnd.NextDouble() < 0.6 ? "shop" : "school") : "house";
        if (kit == null)
        {
            kit = new Dictionary<string, List<(GameObject, Vector2)>>();
            foreach (var r in new[] { "shop", "office", "apartment", "house", "school", "stall" }) kit[r] = CityKit.Of(r);
        }
        // (an apartment block only where the map's building has three storeys or more: a tower on a warehouse or a hall's
        // footprint stood out across the town)
        foreach (var tryRole in new[] { role, role == "apartment" ? "shop" : levels >= 3 ? "apartment" : role, "house" })
        {
            if (!kit.TryGetValue(tryRole, out var list) || list.Count == 0) continue;
            int start = rnd.Next(list.Count);
            for (int k = 0; k < list.Count; k++)
            {
                var (prefab, size) = list[(start + k) % list.Count];
                float sc = frontW / Mathf.Max(1f, size.x);
                if (sc < 0.8f || sc > 1.25f || size.y * sc > depth * 1.35f || size.y * sc < depth * 0.45f) continue;
                kitPlaced.Add((prefab, centre, outw, sc));
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The city behind the frontage, as dense as an Indian town: everything already there is mapped on a 4 m grid (the
    /// real buildings and the frontage plots with a little room round them, every street at its width plus a footway, the
    /// chowks, our road, the river valley); then lots are laid in rows parallel to our road out to 200 m on both sides,
    /// with lanes between the rows. A free lot gets a building (two to five storeys towards the centre, one to three
    /// further out, shops where a street passes), now and then a garden or a playground. Bare land had stood between the
    /// mapped buildings wherever OpenStreetMap has none.
    /// </summary>
    static int FillBlocks(RealPlan.City city, bool start, float s0, float s1)
    {
        const float cell = 2f, reach = Corridor;
        float from = Mathf.Max(0f, s0) + 30f, to = Mathf.Min(road.Length, s1) - 30f;
        if (to - from < 60f) return 0;
        float bx0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue;
        for (float ss = from; ss <= to; ss += 20f)
            foreach (float lat in new[] { -reach - 20f, 0f, reach + 20f })
            {
                road.PoseAt(ss, lat, out var rp, out _);
                bx0 = Mathf.Min(bx0, rp.x); bz0 = Mathf.Min(bz0, rp.z); bx1 = Mathf.Max(bx1, rp.x); bz1 = Mathf.Max(bz1, rp.z);
            }
        int nx = Mathf.CeilToInt((bx1 - bx0) / cell) + 1, nz = Mathf.CeilToInt((bz1 - bz0) / cell) + 1;
        if ((long)nx * nz > 4000000) return 0;
        var occ = new bool[nx, nz];
        bool Busy(Vector2 p)
        {
            int ix = Mathf.FloorToInt((p.x - bx0) / cell), iz = Mathf.FloorToInt((p.y - bz0) / cell);
            return ix < 0 || iz < 0 || ix >= nx || iz >= nz || occ[ix, iz];
        }
        void MarkBox(Vector2 mn, Vector2 mx)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt((mn.x - bx0) / cell)), x1 = Mathf.Min(nx - 1, Mathf.FloorToInt((mx.x - bx0) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((mn.y - bz0) / cell)), z1 = Mathf.Min(nz - 1, Mathf.FloorToInt((mx.y - bz0) / cell));
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) occ[x, z] = true;
        }
        void MarkDisc(Vector2 c, float r) => MarkBox(c - Vector2.one * r, c + Vector2.one * r);
        void MarkPoly(List<Vector2> poly, float grow)
        {
            Vector2 mn = poly[0], mx = poly[0];
            foreach (var q in poly) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
            var c0 = Vector2.zero; foreach (var q in poly) c0 += q; c0 /= poly.Count;
            var grown = poly.ConvertAll(q => q + (q - c0).normalized * grow);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((mn.x - grow - bx0) / cell)), x1 = Mathf.Min(nx - 1, Mathf.FloorToInt((mx.x + grow - bx0) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((mn.y - grow - bz0) / cell)), z1 = Mathf.Min(nz - 1, Mathf.FloorToInt((mx.y + grow - bz0) / cell));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (Inside(grown, new Vector2(bx0 + (x + 0.5f) * cell, bz0 + (z + 0.5f) * cell))) occ[x, z] = true;
        }
        // what is there already
        // (each building's own outline and 1.5 m round it: its whole square box and 2.5 m had kept big and turned buildings
        // in wide rings of bare ground)
        foreach (var b in city.buildings) if (b.poly.Count >= 3) MarkPoly(b.poly, 1.5f);
        if (builtNet != null)
        {
            var deg = new int[builtNet.nodes.Length];
            for (int e = 0; e < builtNet.EdgeCount; e++) { deg[builtNet.edgeA[e]]++; deg[builtNet.edgeB[e]]++; }
            for (int i = 0; i < deg.Length; i++) if (deg[i] == 1 && builtNet.nodeRoadS[i] < 0f) MarkDisc(new Vector2(builtNet.nodes[i].x, builtNet.nodes[i].z), 9f);
        }
        // the streets as drawn (carriageway and verge), each step marked by its true distance: square stamps every 3 m
        // along the raw map lines had blocked half again as much beside a street running at an angle, and the map's pieces
        // that were never built (its copy of our road, dropped stubs) had blocked bands of empty ground
        void MarkSeg(Vector2 a, Vector2 b, float r)
        {
            Vector2 mn = Vector2.Min(a, b) - Vector2.one * r, mx = Vector2.Max(a, b) + Vector2.one * r;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((mn.x - bx0) / cell)), x1 = Mathf.Min(nx - 1, Mathf.FloorToInt((mx.x - bx0) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((mn.y - bz0) / cell)), z1 = Mathf.Min(nz - 1, Mathf.FloorToInt((mx.y - bz0) / cell));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (!occ[x, z] && DistToSeg(new Vector2(bx0 + (x + 0.5f) * cell, bz0 + (z + 0.5f) * cell), a, b) <= r) occ[x, z] = true;
        }
        if (builtNet != null)
            for (int e = 0; e < builtNet.EdgeCount; e++)
            {
                float r = builtNet.edgeHalf[e] + Verge(builtNet.edgeKind[e]) + 0.3f;
                for (int k = builtNet.edgeStart[e] + 1; k < builtNet.edgeStart[e] + builtNet.edgeCount[e]; k++)
                    MarkSeg(new Vector2(builtNet.pts[k - 1].x, builtNet.pts[k - 1].z), new Vector2(builtNet.pts[k].x, builtNet.pts[k].z), r);
            }
        foreach (var f in city.flyovers) for (int i = 1; i < f.line.Count; i++)
            {
                var a = f.line[i - 1]; var e = f.line[i]; float len = Vector2.Distance(a, e);
                for (float d = 0f; d <= len; d += 3f) MarkDisc(Vector2.Lerp(a, e, d / Mathf.Max(len, 0.01f)), 9f);
            }
        foreach (var ch in city.chowks) MarkDisc(ch.xy, 32f);
        foreach (var gd in grounds) MarkDisc(gd.m, Mathf.Max(gd.w, gd.depth) * 0.6f + 3f);
        foreach (var at in avenueTrees) MarkDisc(at, 1.6f);
        // our road, its footpaths and 2.5 m (the frontage along it is already in city.buildings, marked above)
        for (float ss = Mathf.Max(0f, s0); ss < Mathf.Min(road.Length, s1); ss += 3f)
        {
            road.PoseAt(ss, 0f, out var ra, out _); road.PoseAt(Mathf.Min(ss + 3f, road.Length), 0f, out var rb, out _);
            MarkSeg(new Vector2(ra.x, ra.z), new Vector2(rb.x, rb.z), road.HalfWidthAt(ss) + 2.5f);
        }
        // ---- the town by its streets, zoned: along every built street, plots facing it on both sides - shops on the main
        // roads and round the markets, houses with a front yard in the colonies on the local streets, small houses packed
        // along the lanes, here and there a colony of apartment blocks; a second row behind the first, back to back across
        // the block; then the ground left inside the blocks (and the outskirts the map has no streets for), each plot turned
        // to face its nearest street. (Lots had been laid in rows parallel to our road whatever the streets did: at odd angles
        // to the lanes, every one facing the main road, shops and houses mixed only by the distance from it.)
        var rng = new System.Random((start ? 41 : 43) + city.streets.Count * 3);
        float R() => (float)rng.NextDouble();
        int added = 0, gardens = 0, onStreets = 0, inBlocks = 0;
        var markets = new List<Vector2>();
        foreach (var pl in city.places)
            if (pl.type == "mall" || pl.type == "supermarket" || pl.type == "marketplace" || pl.type == "bank" || pl.type == "clothes"
                || pl.type == "hotel" || pl.type == "cinema" || pl.type == "retail" || pl.type == "department_store" || pl.type == "jewelry")
                markets.Add(pl.xy);
        // the parks the map has: kept open as lawns
        foreach (var pl in city.places)
            if ((pl.type == "park" || pl.type == "garden" || pl.type == "playground") && NearOurRoad(pl.xy, s0, s1, out _, out _) && !Busy(pl.xy))
            { grounds.Add((pl.xy, Vector2.right, Vector2.up, 36f, 36f, false)); MarkDisc(pl.xy, 20f); gardens++; }
        float CentreT(Vector2 q)
        {
            if (!road.ProjectNear(new Vector3(q.x, 0f, q.y), Corridor + 60f, out float qs, out _)) return 1f;
            return start ? Mathf.InverseLerp(0f, s1, qs) : Mathf.InverseLerp(road.Length, s0, qs);      // 0 centre .. 1 edge of town
        }
        bool NearMarket(Vector2 q) { foreach (var m in markets) if ((m - q).sqrMagnitude < 150f * 150f) return true; return false; }
        bool Colony(Vector2 q) => Mathf.PerlinNoise(q.x * 0.004f + (start ? 3.1f : 7.7f), q.y * 0.004f + 1.3f) > 0.62f;
        // one plot: f the middle of its front (on the street side), t along the street, n away from it
        bool Plot(Vector2 f, Vector2 t, Vector2 n, float w, float depth, string zone, int levels, string kind)
        {
            var m = f + n * (depth * 0.5f);
            Vector2 hw = t * (w * 0.5f), hd = n * (depth * 0.5f);
            Vector2 iw = t * Mathf.Max(0.5f, w * 0.5f - 1f), id = n * Mathf.Max(0.5f, depth * 0.5f - 1f);     // tested 1 m inside
            if (Busy(m) || Busy(m - iw - id) || Busy(m + iw - id) || Busy(m + iw + id) || Busy(m - iw + id) || Busy(m + iw) || Busy(m - iw) || Busy(m + id) || Busy(m - id)) return false;
            var corners = new List<Vector2> { m - hw - hd, m + hw - hd, m + hw + hd, m - hw + hd };
            if (!NearOurRoad(m, s0, s1, out _, out _) || InRiver(corners)) return false;
            if (Area(corners) < 0f) corners.Reverse();
            city.buildings.Add(new RealPlan.Building { kind = kind, levels = levels, poly = corners, front = -n, zone = zone });
            MarkPoly(corners, 0.8f);
            added++;
            return true;
        }
        // ---- the street rows: every drawn street taken whole (its edges joined through the two-way joins: a frontage had
        // stopped and restarted at every join, and a stretch under 16 m had none), from the corner of one junction to the
        // next, a plot after plot on both sides at one building line for its zone - shops at the footpath, houses 2.5 m
        // back behind a compound wall, flats 4 m back - a plot that does not fit tried narrower before the next metre
        if (builtNet != null)
        {
            int nn = builtNet.nodes.Length;
            var deg = new int[nn]; var nodeEdges = new List<int>[nn];
            for (int i = 0; i < nn; i++) nodeEdges[i] = new List<int>();
            for (int e = 0; e < builtNet.EdgeCount; e++) { deg[builtNet.edgeA[e]]++; deg[builtNet.edgeB[e]]++; nodeEdges[builtNet.edgeA[e]].Add(e); nodeEdges[builtNet.edgeB[e]].Add(e); }
            // how far a corner plot keeps from a junction: the widest street there and its verge
            var cornerClear = new float[nn];
            for (int i = 0; i < nn; i++) foreach (int e in nodeEdges[i]) cornerClear[i] = Mathf.Max(cornerClear[i], builtNet.edgeHalf[e] + Verge(builtNet.edgeKind[e]) + 0.8f);
            var usedE = new bool[builtNet.EdgeCount];
            var runs = new List<(List<Vector2> pts, int kind, float half, float trimA, float trimB)>();
            void AddPts(List<Vector2> dst, int e, bool forward)
            {
                int st = builtNet.edgeStart[e], c = builtNet.edgeCount[e];
                for (int k = 0; k < c; k++)
                {
                    var q = builtNet.pts[forward ? st + k : st + c - 1 - k]; var q2 = new Vector2(q.x, q.z);
                    if (dst.Count == 0 || (dst[dst.Count - 1] - q2).sqrMagnitude > 0.01f) dst.Add(q2);
                }
            }
            float Trim(int node) => builtNet.nodeRoadS[node] >= 0f ? 3f : deg[node] >= 3 ? cornerClear[node] : 0.5f;
            void WalkRun(int startNode, int e0)
            {
                var pts = new List<Vector2>(); int kindMax = 0; float halfMax = 0f;
                int node = startNode, e = e0;
                while (e >= 0 && !usedE[e])
                {
                    usedE[e] = true;
                    bool fwd = builtNet.edgeA[e] == node;
                    AddPts(pts, e, fwd);
                    kindMax = Mathf.Max(kindMax, builtNet.edgeKind[e]); halfMax = Mathf.Max(halfMax, builtNet.edgeHalf[e]);
                    node = fwd ? builtNet.edgeB[e] : builtNet.edgeA[e];
                    if (deg[node] != 2 || builtNet.nodeRoadS[node] >= 0f) break;
                    int nxt = nodeEdges[node][0] == e ? nodeEdges[node][1] : nodeEdges[node][0];
                    e = nxt;
                }
                if (pts.Count >= 2) runs.Add((pts, kindMax, halfMax, Trim(startNode), Trim(node)));
            }
            for (int i = 0; i < nn; i++)
                if (deg[i] != 2 || builtNet.nodeRoadS[i] >= 0f)
                    foreach (int e in nodeEdges[i]) if (!usedE[e]) WalkRun(i, e);
            for (int e = 0; e < builtNet.EdgeCount; e++) if (!usedE[e]) WalkRun(builtNet.edgeA[e], e);        // rings

            foreach (var (pts, kind, sHalf, trimA, trimB) in runs)
            {
                var cum = new float[pts.Count];
                for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
                float len = cum[pts.Count - 1];
                void PoseRun(float d, out Vector2 p, out Vector2 t)
                {
                    d = Mathf.Clamp(d, 0f, len);
                    int i = 1; while (i < pts.Count - 1 && cum[i] < d) i++;
                    float seg = Mathf.Max(1e-4f, cum[i] - cum[i - 1]);
                    p = Vector2.Lerp(pts[i - 1], pts[i], (d - cum[i - 1]) / seg);
                    t = (pts[i] - pts[i - 1]).normalized;
                }
                float half = sHalf + Verge(kind) + 0.3f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float d = trimA;
                    while (d < len - trimB - 4f)
                    {
                        PoseRun(d, out var p, out var t0);
                        float ct = CentreT(p);
                        bool market = (kind == 2 && ct < 0.85f) || NearMarket(p) || (kind >= 1 && ct < 0.2f);
                        string zone, bk; float w, depth, setback; int levels;
                        if (market) { zone = "commercial"; bk = "retail"; w = 6f + R() * 4f; depth = 12f + R() * 4f; setback = 0.3f; levels = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(4.2f, 2f, ct) + (R() - 0.5f) * 2f), 1, 6); }
                        else if (kind >= 1 && Colony(p)) { zone = "apartments"; bk = "apartments"; w = 18f + R() * 8f; depth = 16f + R() * 6f; setback = 4f; levels = 4 + rng.Next(5); }
                        else if (kind == 1) { zone = "residential"; bk = "house"; w = 9f + R() * 4f; depth = 11f + R() * 5f; setback = 2.5f; levels = 1 + rng.Next(3); }
                        else { zone = "residential"; bk = "house"; w = 6f + R() * 3f; depth = 9f + R() * 3f; setback = 0.3f; levels = 1 + rng.Next(2); }
                        bool ok = false; Vector2 pm = p, t = t0, n = Vector2.zero;
                        foreach (float ww in new[] { w, w * 0.7f, 4.5f })
                        {
                            if (ww < 4.5f || d + ww > len - trimB) continue;
                            PoseRun(d + ww * 0.5f, out pm, out t);
                            n = new Vector2(-t.y, t.x) * side;
                            if (Plot(pm + n * (half + setback), t, n, ww, depth, zone, levels, bk)) { ok = true; w = ww; break; }
                        }
                        if (!ok) { d += 1f; continue; }
                        onStreets++;
                        // the front yard behind its compound wall (a gate in the middle): lawn, or paved parking in front of
                        // a block of flats; now and then a tree in it
                        if (setback >= 2.5f)
                        {
                            var fw = pm + n * (half + 0.15f); float hw = w * 0.5f, yd = setback - 0.15f;
                            compoundWalls.Add((fw - t * hw, fw - t * 1.3f)); compoundWalls.Add((fw + t * 1.3f, fw + t * hw));
                            gates.Add((fw, t, 2.6f));
                            compoundWalls.Add((fw - t * hw, fw - t * hw + n * yd)); compoundWalls.Add((fw + t * hw, fw + t * hw + n * yd));
                            yards.Add((fw + n * (yd * 0.5f), t, n, w - 0.4f, yd - 0.2f, zone == "apartments" ? 2 : R() < 0.3f ? 0 : 1));
                        }
                        // back to back across the block: a second row behind, a metre between them
                        float back = half + setback + depth + 1f;
                        if (Plot(pm + n * back, t, n, w, depth * (0.8f + R() * 0.3f), zone == "commercial" ? "residential" : zone, Mathf.Max(1, levels - 1), zone == "commercial" ? "house" : bk)) onStreets++;
                        d += w + (zone == "commercial" ? 0.2f : R() < 0.06f ? 2.5f : 0.8f);      // now and then a gully between houses
                    }
                }
            }
        }
        // ---- the ground left inside the blocks, packed (a 22 m lattice with one try a point had left two thirds of every
        // block bare sand): points every 8 m (rows offset by half), each given the biggest plot of its zone that fits there,
        // lined up with its nearest street's direction (the line to the street's nearest corner had turned houses to odd
        // angles) or with our road; now and then a garden or playground first; a pocket no house fits becomes a yard with a
        // tree; the outermost 70 m thins out into trees, the town's edge
        var houseSizes = new[] { (13f, 14f), (11f, 12f), (9f, 10f), (7.5f, 8.5f), (6f, 7f), (4.5f, 5.5f) };      // the last a one-room shed
        var flatSizes = new[] { (22f, 18f), (18f, 16f), (14f, 13f) };
        int yardsMade = 0;
        bool Yard(Vector2 c, Vector2 tt, Vector2 nIn, float size, int kind)
        {
            float h = size * 0.5f;
            if (Busy(c) || Busy(c + tt * h) || Busy(c - tt * h) || Busy(c + nIn * h) || Busy(c - nIn * h)) return false;
            yards.Add((c, tt, nIn, size, size, kind)); MarkDisc(c, h); yardsMade++;
            return true;
        }
        int row = 0;
        for (float s = from; s < to; s += 8f, row++)
            foreach (int sideR in new[] { -1, 1 })
                for (float lat = road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 14f + (row % 2) * 4f; lat < Corridor - 6f; lat += 8f)
                {
                    road.PoseAt(s, sideR * lat, out var mp, out _);
                    var c = new Vector2(mp.x, mp.z);
                    if (Busy(c)) continue;
                    road.PoseAt(s, 0f, out var rp, out var rr);
                    var rf = rr * Vector3.forward;
                    Vector2 tt = new Vector2(rf.x, rf.z).normalized, toward = new Vector2(rp.x - c.x, rp.z - c.y);
                    if (builtNet != null && builtNet.Nearest(new Vector3(c.x, 0f, c.y), 70f, out int ne, out float nal, out float nacross, out var on) && nacross < lat)
                    {
                        builtNet.PoseOn(ne, nal, out _, out var st3);
                        if (new Vector2(st3.x, st3.z).sqrMagnitude > 1e-6f) { tt = new Vector2(st3.x, st3.z).normalized; toward = new Vector2(on.x - c.x, on.z - c.y); }
                    }
                    var nIn = new Vector2(-tt.y, tt.x); if (Vector2.Dot(nIn, toward) > 0f) nIn = -nIn;        // away from the street
                    float ct = CentreT(c);
                    float edgeT = Mathf.InverseLerp(Corridor - 76f, Corridor - 10f, lat);                   // 0 in town .. 1 at its edge
                    if (R() < edgeT * 0.75f) { Yard(c, tt, nIn, 6f, 3); continue; }
                    if (R() < 0.04f + 0.04f * ct && !Busy(c + nIn * 9f) && !Busy(c - nIn * 9f) && !Busy(c + tt * 9f) && !Busy(c - tt * 9f))
                    { grounds.Add((c, tt, nIn, 18f, 16f, R() < 0.25f)); MarkDisc(c, 10f); gardens++; continue; }
                    bool col = Colony(c);
                    bool placed = false;
                    foreach (var (w0, d0) in col ? flatSizes : houseSizes)
                    {
                        float w = w0 * (0.92f + R() * 0.16f), depth = d0 * (0.92f + R() * 0.16f);
                        int levels = col ? 4 + rng.Next(4) : w0 < 5f ? 1 : Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(3.2f, 1.4f, ct) + (R() - 0.5f) * 1.6f));
                        if (Plot(c - nIn * (depth * 0.5f), tt, nIn, w, depth, col ? "apartments" : "residential", levels, col ? "apartments" : "house")) { inBlocks++; placed = true; break; }
                    }
                    if (!placed && R() < 0.35f) Yard(c, tt, nIn, 4f, 3);           // a tree where no house fits (no loose lawn squares)
                }
        Debug.Log($"FillBlocks: {yardsMade} yards and pockets planted, {compoundWalls.Count} compound wall runs");
        Debug.Log($"FillBlocks: {added} lots - {onStreets} along the streets, {inBlocks} inside the blocks ({gardens} gardens and parks)");

        return added;
    }

    static int FillFrontage(RealPlan.City city, bool start, float s0, float s1)
    {
        grounds.Clear(); kitPlaced.Clear(); kit = null; yards.Clear(); compoundWalls.Clear(); gates.Clear();
        // the city stretch of our road, as a box (60 m round it): only what lies in it can touch the frontage
        float bx0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue;
        for (float ss = Mathf.Max(0f, s0); ss <= Mathf.Min(road.Length, s1); ss += 20f)
        {
            road.PoseAt(ss, 0f, out var rp, out _);
            bx0 = Mathf.Min(bx0, rp.x); bz0 = Mathf.Min(bz0, rp.z); bx1 = Mathf.Max(bx1, rp.x); bz1 = Mathf.Max(bz1, rp.z);
        }
        bx0 -= 60f; bz0 -= 60f; bx1 += 60f; bz1 += 60f;
        bool InBox(Vector2 q) => q.x >= bx0 && q.x <= bx1 && q.y >= bz0 && q.y <= bz1;
        // buildings and street points in a 20 m grid, so a plot looks only at its neighbours
        var cents = new Grid2(20f);
        foreach (var b in city.buildings)
        {
            if (b.poly.Count < 3) continue;
            var c = Vector2.zero; foreach (var q in b.poly) c += q; c /= b.poly.Count;
            if (InBox(c)) cents.Add(c);
        }
        // exact tests for a plot along our road: does it overlap a mapped building (by their outlines, 1.5 m apart) or a
        // drawn street with its verge. (A mapped building's middle anywhere within 12-20 m, or any point of the map's
        // streets within the plot's width and 6 m - the map's own copy of our road among them, a few metres beside it - had
        // turned most of the frontage away: the buildings had stood back from the road behind bare ground.)
        var mapped = new List<(List<Vector2> poly, Vector2 mn, Vector2 mx)>();
        var mcell = new Dictionary<(int, int), List<int>>();
        void AddMapped(List<Vector2> poly)
        {
            Vector2 mn = poly[0], mx = poly[0];
            foreach (var q in poly) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
            if (!InBox((mn + mx) * 0.5f)) return;
            int id = mapped.Count; mapped.Add((poly, mn, mx));
            for (int x = Mathf.FloorToInt(mn.x / 20f); x <= Mathf.FloorToInt(mx.x / 20f); x++)
                for (int z = Mathf.FloorToInt(mn.y / 20f); z <= Mathf.FloorToInt(mx.y / 20f); z++)
                {
                    if (!mcell.TryGetValue((x, z), out var l)) mcell[(x, z)] = l = new List<int>();
                    l.Add(id);
                }
        }
        foreach (var b in city.buildings) if (b.poly.Count >= 3) AddMapped(b.poly);
        foreach (var at in avenueTrees) AddMapped(new List<Vector2> { at + new Vector2(-1.2f, -1.2f), at + new Vector2(1.2f, -1.2f), at + new Vector2(1.2f, 1.2f), at + new Vector2(-1.2f, 1.2f) });
        bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float d1 = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x), d2 = (b.x - a.x) * (d.y - a.y) - (b.y - a.y) * (d.x - a.x);
            float d3 = (d.x - c.x) * (a.y - c.y) - (d.y - c.y) * (a.x - c.x), d4 = (d.x - c.x) * (b.y - c.y) - (d.y - c.y) * (b.x - c.x);
            return d1 * d2 < 0f && d3 * d4 < 0f;
        }
        bool Overlaps(Vector2 m, Vector2 along, Vector2 outw, float w, float depth, float grow)
        {
            Vector2 ha = along * (w * 0.5f + grow), hd = outw * (depth * 0.5f + grow);
            var rect = new List<Vector2> { m - ha - hd, m + ha - hd, m + ha + hd, m - ha + hd };
            Vector2 mn = rect[0], mx = rect[0];
            foreach (var q in rect) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
            var seen = new HashSet<int>();
            for (int x = Mathf.FloorToInt(mn.x / 20f); x <= Mathf.FloorToInt(mx.x / 20f); x++)
                for (int z = Mathf.FloorToInt(mn.y / 20f); z <= Mathf.FloorToInt(mx.y / 20f); z++)
                {
                    if (!mcell.TryGetValue((x, z), out var l)) continue;
                    foreach (int id in l)
                    {
                        if (!seen.Add(id)) continue;
                        var (poly, pmn, pmx) = mapped[id];
                        if (pmx.x < mn.x || pmn.x > mx.x || pmx.y < mn.y || pmn.y > mx.y) continue;
                        if (Inside(poly, m)) return true;
                        foreach (var q in rect) if (Inside(poly, q)) return true;
                        foreach (var q in poly) if (Inside(rect, q)) return true;
                        for (int i = 0; i < 4; i++) for (int j = 0; j < poly.Count; j++) if (Cross(rect[i], rect[(i + 1) % 4], poly[j], poly[(j + 1) % poly.Count])) return true;
                    }
                }
            return false;
        }
        bool OnAStreet(Vector2 m, Vector2 along, Vector2 outw, float w, float depth)
        {
            if (builtNet == null) return false;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    var q = m + along * (i * w * 0.5f) + outw * (j * depth * 0.5f);
                    if (builtNet.Nearest(new Vector3(q.x, 0f, q.y), 30f, out int e, out _, out float across, out _) && across < builtNet.edgeHalf[e] + Verge(builtNet.edgeKind[e]) + 0.5f) return true;
                }
            return false;
        }
        float L = road.Length, from = Mathf.Max(0f, s0) + 60f, to = Mathf.Min(L, s1) - 60f;
        int added = 0;
        var rng = new System.Random((start ? 17 : 29) + city.buildings.Count * 7);
        float R() => (float)rng.NextDouble();
        foreach (int side in new[] { -1, 1 })
        {
            float s = from;
            while (s < to)
            {
                float w = 6f + R() * 8f, depth = 10f + R() * 8f, gap = R() < 0.4f ? 0f : 0.3f + R() * 1.2f;
                float sc = 0f, back = 0f; Vector3 mid = Vector3.zero; Quaternion rot = Quaternion.identity;
                Vector2 m = Vector2.zero, along = Vector2.right, outw = Vector2.up;
                bool taken = true;
                float backStep = 2.5f + R() * 1.5f;                                  // one building line: the footpath and a little more
                foreach (float ww in new[] { w, Mathf.Max(4.5f, w * 0.6f) })
                {
                    sc = s + ww * 0.5f;
                    back = road.HalfWidthAt(sc) + backStep;
                    road.PoseAt(sc, side * (back + depth * 0.5f), out mid, out rot);
                    m = new Vector2(mid.x, mid.z);
                    along = new Vector2((rot * Vector3.forward).x, (rot * Vector3.forward).z).normalized;
                    outw = new Vector2((rot * Vector3.right).x, (rot * Vector3.right).z).normalized * side;
                    taken = Overlaps(m, along, outw, ww, depth, 1.2f) || OnAStreet(m, along, outw, ww, depth);
                    if (!taken) { w = ww; break; }
                }
                if (taken) { s += 2f; continue; }
                if (!taken) foreach (var ch in city.chowks) if ((ch.xy - m).sqrMagnitude < 45f * 45f) { taken = true; break; }
                if (!taken) { Vector2 ha = along * (w * 0.5f + 2f), hb = outw * (depth * 0.5f + 2f); taken = InRiver(new List<Vector2> { m - ha - hb, m + ha - hb, m + ha + hb, m - ha + hb }); }
                float roll = R();
                if (!taken && roll < 0.06f)
                {
                    // a public garden: lawn, paths, a low wall and trees (Grounds builds it)
                    grounds.Add((m, along, outw, w, depth, false));
                    cents.Add(m); added++;
                    s += w + gap;
                    continue;
                }
                if (!taken && roll < 0.09f)
                {
                    // a Zilla Parishad school: a wider, deeper plot; the two-storey building at the back, the playground in front
                    float sw = 30f, sd = 26f, sc2 = s + sw * 0.5f;
                    road.PoseAt(sc2, side * (back + sd * 0.5f), out var smid, out var srot);
                    var sm = new Vector2(smid.x, smid.z);
                    var al0 = new Vector2((srot * Vector3.forward).x, (srot * Vector3.forward).z).normalized;
                    var ow0 = new Vector2((srot * Vector3.right).x, (srot * Vector3.right).z).normalized * side;
                    bool clear = !Overlaps(sm, al0, ow0, sw, sd, 1.5f) && !OnAStreet(sm, al0, ow0, sw, sd);
                    if (clear)
                    {
                        var al = new Vector2((srot * Vector3.forward).x, (srot * Vector3.forward).z).normalized;
                        var ow = new Vector2((srot * Vector3.right).x, (srot * Vector3.right).z).normalized * side;
                        Vector2 bh = al * (sw * 0.5f - 2f), bd = ow * 4.5f, bc = sm + ow * (sd * 0.5f - 6f);
                        var schoolKit = PickKit("school", sw - 4f, 12f, rng, out float ssc);
                        if (schoolKit != null) kitPlaced.Add((schoolKit, sm + ow * (sd * 0.5f - 7f), ow, ssc));
                        else city.buildings.Add(new RealPlan.Building { kind = "school", levels = 2, poly = new List<Vector2> { bc - bh - bd, bc + bh - bd, bc + bh + bd, bc - bh + bd } });
                        grounds.Add((sm, al, ow, sw, sd, true));
                        cents.Add(sm); added++;
                        s += sw + 2f;
                        continue;
                    }
                }
                if (!taken)
                {
                    // how far out of town (0 the centre, 1 the edge of the city part of the road)
                    float t = start ? Mathf.InverseLerp(0f, s1, sc) : Mathf.InverseLerp(L, s0, sc);
                    bool shops = t < 0.65f || R() < 0.25f;
                    // a downloaded building (CityKit) on about a third of the plots: shop rows and offices near the centre,
                    // now and then an apartment block, houses further out
                    if (R() < 0.25f)
                    {
                        string role = shops ? (R() < 0.18f ? "apartment" : R() < 0.5f ? "office" : "shop") : "house";
                        var kp = PickKit(role, w, depth, rng, out float ksc) ?? (role != "shop" && shops ? PickKit("shop", w, depth, rng, out ksc) : null);
                        if (kp != null)
                        {
                            kitPlaced.Add((kp, m, outw, ksc));
                            // now and then a tea / vada-pav booth in front of a shop, on the plot's edge (never on the road)
                            if (role == "shop" && R() < 0.3f)
                            {
                                var stall = PickKit("stall", 3f, 3f, rng, out float stsc);
                                if (stall != null) kitPlaced.Add((stall, m - outw * (depth * 0.5f - 1.2f) + along * (w * 0.5f - 1.6f), outw, 1f));
                            }
                            cents.Add(m); added++;
                            s += w + gap;
                            continue;
                        }
                    }
                    var b = new RealPlan.Building
                    {
                        kind = shops ? "retail" : "house",
                        levels = shops ? 2 + rng.Next(3) : 1 + rng.Next(2),
                    };
                    Vector2 hw = along * (w * 0.5f), hd = outw * (depth * 0.5f);
                    b.poly = new List<Vector2> { m - hw - hd, m + hw - hd, m + hw + hd, m - hw + hd };
                    city.buildings.Add(b);
                    cents.Add(m);
                    added++;
                }
                s += w + gap;
            }
        }
        return added;
    }

    /// <summary>
    /// The gardens (lawn, two crossing paths, a low wall round three sides, trees) and the school compounds (a wall with a
    /// gate towards the road, a dirt playground, the flagpole with the tricolour) that FillFrontage laid out.
    /// </summary>
    static void Grounds(Transform root, string cityId)
    {
        if (grounds.Count == 0 && yards.Count == 0 && compoundWalls.Count == 0 && avenueTrees.Count == 0) return;
        var lawnMat = Day1Setup.Mat("City_Lawn", new Color(0.33f, 0.42f, 0.22f), 0.05f);
        var yardMat = Day1Setup.Mat("City_Courtyard", new Color(0.56f, 0.56f, 0.54f), 0.12f);
        var grillMat = Day1Setup.Mat("City_WallGrill", new Color(0.11f, 0.11f, 0.12f), 0.45f, 0.5f);
        var gateMat = Day1Setup.Mat("City_SteelGate", new Color(0.2f, 0.22f, 0.25f), 0.4f, 0.6f);
        var pathMat = Day1Setup.Mat("City_GardenPath", new Color(0.72f, 0.64f, 0.52f), 0.1f);
        var wallMat = Day1Setup.Mat("City_CompoundWall", new Color(0.9f, 0.86f, 0.74f), 0.08f);
        var groundMat = Day1Setup.Mat("City_Playground", new Color(0.62f, 0.46f, 0.32f), 0.05f);
        var flagMat = Day1Setup.Mat("City_FlagPole", new Color(0.85f, 0.86f, 0.88f), 0.5f, 0.6f);
        var saffron = Day1Setup.Mat("City_FlagSaffron", new Color(1f, 0.6f, 0.2f), 0.2f);
        var whiteF = Day1Setup.Mat("City_FlagWhite", new Color(0.97f, 0.97f, 0.95f), 0.2f);
        var green = Day1Setup.Mat("City_FlagGreen", new Color(0.07f, 0.53f, 0.03f), 0.2f);
        var mb = new Mesh4(11);       // 0 lawn, 1 path, 2 wall, 3 playground, 4 pole, 5 saffron, 6 white, 7 green, 8 courtyard, 9 grill, 10 gate
        var trees = TreePack.Trees();
        int ti = 0;
        Vector3 V(Vector2 p, float lift) => new Vector3(p.x, Ground(p) + lift, p.y);
        void Flat(int sub, Vector2 c, Vector2 a, Vector2 o, float hw, float hd, float lift)
        {
            Vector3 A = V(c + a * hw - o * hd, lift), B = V(c - a * hw - o * hd, lift), C = V(c - a * hw + o * hd, lift), D = V(c + a * hw + o * hd, lift);
            // both faces: which way round the corners go depends on the side of the road the plot is on
            mb.Quad(sub, A, B, C, D, Vector2.zero, new Vector2(hw * 0.4f, hd * 0.4f));
            mb.Quad(sub, B, A, D, C, Vector2.zero, new Vector2(hw * 0.4f, hd * 0.4f));
        }
        void Wall(Vector2 p0, Vector2 p1, float h, float th)
        {
            var d = (p1 - p0); float len = d.magnitude; if (len < 0.3f) return;
            var c = (p0 + p1) * 0.5f;
            var rot = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
            mb.Box(2, V(c, h * 0.5f), rot, new Vector3(th, h, len), Vector2.zero, new Vector2(1f, 1f));
        }
        foreach (var (m, a, o, w, depth, school) in grounds)
        {
            float hw = w * 0.5f, hd = depth * 0.5f;
            Vector2 fl = m - a * hw - o * hd, fr = m + a * hw - o * hd, bl = m - a * hw + o * hd, br = m + a * hw + o * hd;   // front = road side
            if (!school)
            {
                Flat(0, m, a, o, hw, hd, 0.07f);
                Flat(1, m, a, o, 0.8f, hd, 0.09f);                               // a path from the road to the back
                Flat(1, m, a, o, hw, 0.8f, 0.09f);                               // and one across
                Wall(fl, bl, 0.8f, 0.25f); Wall(bl, br, 0.8f, 0.25f); Wall(br, fr, 0.8f, 0.25f);
                Wall(fl, m - a * 1.2f - o * hd, 0.8f, 0.25f); Wall(m + a * 1.2f - o * hd, fr, 0.8f, 0.25f);      // the gate in the front wall
                if (trees.Count > 0)
                    foreach (var q in new[] { new Vector2(-0.55f, -0.5f), new Vector2(0.55f, -0.45f), new Vector2(-0.5f, 0.55f), new Vector2(0.5f, 0.5f) })
                    {
                        var tp = m + a * (q.x * hw) + o * (q.y * hd);
                        var pre = trees[(ti++) % trees.Count].prefab;
                        var tr = (GameObject)PrefabUtility.InstantiatePrefab(pre, root);
                        tr.transform.SetPositionAndRotation(V(tp, 0f), Quaternion.Euler(0f, ti * 77f, 0f));
                        tr.transform.localScale = Vector3.one * (0.55f + 0.2f * Mathf.Repeat(ti * 0.37f, 1f));
                    }
            }
            else
            {
                // the playground (the front two thirds), the compound wall with its gate, the flag
                Flat(3, m - o * (hd * 0.22f), a, o, hw - 0.4f, hd * 0.72f, 0.06f);
                Wall(fl, bl, 1.7f, 0.25f); Wall(bl, br, 1.7f, 0.25f); Wall(br, fr, 1.7f, 0.25f);
                Wall(fl, m - a * 2.5f - o * hd, 1.7f, 0.25f); Wall(m + a * 2.5f - o * hd, fr, 1.7f, 0.25f);
                var fp = m + a * (hw * 0.55f) - o * (hd * 0.55f);
                mb.Box(4, V(fp, 4f), Quaternion.identity, new Vector3(0.1f, 8f, 0.1f), Vector2.zero, Vector2.one);
                var fdir = new Vector3(a.x, 0f, a.y);
                var top = V(fp, 7.6f);
                for (int band = 0; band < 3; band++)
                {
                    var c = top + fdir * 0.75f - Vector3.up * (band * 0.33f + 0.165f);
                    mb.Box(5 + band, c, Quaternion.LookRotation(new Vector3(o.x, 0f, o.y)), new Vector3(1.5f, 0.33f, 0.02f), Vector2.zero, Vector2.one);
                }
            }
        }
        // the yards: lawn (a tree in some) or paved parking, and the compound walls in front of the houses
        int yardTrees = 0;
        foreach (var (m, t, n, w, d, kind) in yards)
        {
            if (kind != 3) Flat(kind == 2 ? 8 : 0, m, t, n, w * 0.5f, d * 0.5f, 0.06f);
            if ((kind != 0 && kind != 3) || trees.Count == 0 || yardTrees >= 650) continue;
            var pre = trees[(ti++) % trees.Count].prefab;
            var tr = (GameObject)PrefabUtility.InstantiatePrefab(pre, root);
            tr.transform.SetPositionAndRotation(V(m + t * (w * 0.15f), 0f), Quaternion.Euler(0f, ti * 77f, 0f));
            tr.transform.localScale = Vector3.one * (0.5f + 0.25f * Mathf.Repeat(ti * 0.37f, 1f));
            yardTrees++;
        }
        int avenue = 0;
        if (trees.Count > 0)
            foreach (var at in avenueTrees)
            {
                var pre = trees[(ti++) % trees.Count].prefab;
                var tr = (GameObject)PrefabUtility.InstantiatePrefab(pre, root);
                tr.transform.SetPositionAndRotation(V(at, 0f), Quaternion.Euler(0f, ti * 53f, 0f));
                tr.transform.localScale = Vector3.one * (0.7f + 0.25f * Mathf.Repeat(ti * 0.61f, 1f));
                avenue++;
            }
        foreach (var (wa, wb) in compoundWalls)
        {
            var dw = wb - wa; float lw = dw.magnitude; if (lw < 0.3f) continue;
            Wall(wa, wb, 1.1f, 0.2f);
            var rw = Quaternion.LookRotation(new Vector3(dw.x, 0f, dw.y));
            mb.Box(9, V((wa + wb) * 0.5f, 1.35f), rw, new Vector3(0.05f, 0.5f, lw), Vector2.zero, Vector2.one);       // the grill on top
            foreach (var q in new[] { wa, wb }) mb.Box(2, V(q, 0.8f), rw, new Vector3(0.34f, 1.6f, 0.34f), Vector2.zero, Vector2.one);   // pillars
        }
        foreach (var (gc, gt, gw) in gates)
            mb.Box(10, V(gc, 0.8f), Quaternion.LookRotation(new Vector3(gt.x, 0f, gt.y)), new Vector3(0.06f, 1.5f, gw), Vector2.zero, Vector2.one);
        // in 250 m tiles (one mesh for the whole city had been drawn whole by every camera that saw a corner of it)
        PutTiled(root, "GardensAndSchools", $"{S.id}_{cityId}_Grounds", mb,
                 new[] { lawnMat, pathMat, wallMat, groundMat, flagMat, saffron, whiteF, green, yardMat, grillMat, gateMat }, ShadowCastingMode.On);
        Debug.Log($"City {cityId}: {grounds.FindAll(g => !g.school).Count} gardens, {grounds.FindAll(g => g.school).Count} schools, {yards.Count} yards ({yardTrees} with a tree), {compoundWalls.Count} compound walls, {avenue} avenue trees on the main streets");
    }

    /// <summary>The kit buildings FillFrontage chose, each on its plot with its front (-z) towards the road.</summary>
    static void PlaceKit(Transform root, string cityId)
    {
        if (kitPlaced.Count == 0) return;
        var holder = new GameObject("KitBuildings").transform;
        holder.SetParent(root, false);
        int skipped = 0;
        foreach (var (prefab, m, outw, scale) in kitPlaced)
        {
            // its footprint (the prefab's collider box, scaled and turned) clear of the streets
            var box = prefab.GetComponent<BoxCollider>();
            if (box != null)
            {
                var fwd = outw.normalized; var side = new Vector2(fwd.y, -fwd.x);
                float hx = box.size.x * 0.5f * scale, hz = box.size.z * 0.5f * scale;
                var cc = m + (side * box.center.x + fwd * box.center.z) * scale;
                var fp = new List<Vector2> { cc - side * hx - fwd * hz, cc + side * hx - fwd * hz, cc + side * hx + fwd * hz, cc - side * hx + fwd * hz };
                if (OverStreet(fp)) { skipped++; continue; }
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
            float y = float.MaxValue;
            foreach (var q in new[] { m, m + outw * 4f, m - outw * 4f }) y = Mathf.Min(y, Ground(q));
            go.transform.SetPositionAndRotation(new Vector3(m.x, y - 0.05f, m.y), Quaternion.LookRotation(new Vector3(outw.x, 0f, outw.y)));
            go.transform.localScale = Vector3.one * scale;
        }
        Debug.Log($"City {cityId}: {kitPlaced.Count - skipped} kit buildings ({skipped} left out: on a street)");
    }

    static bool NearOurRoad(Vector2 p, float s0, float s1, out float lat, out float s)
    {
        if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), Corridor + 40f, out s, out lat)) { lat = 1e6f; return false; }
        return s >= s0 - 120f && s <= s1 + 120f && Mathf.Abs(lat) < Corridor;
    }

    // ------------------------------------------------------------------ streets

    static (Mesh4 mb, Mesh4[] plain) ChunkOf(Dictionary<(int, int), (Mesh4 mb, Mesh4[] plain)> chunks, Vector2 c)
    {
        var key = (Mathf.FloorToInt(c.x / 200f), Mathf.FloorToInt(c.y / 200f));
        if (!chunks.TryGetValue(key, out var ck))
        {
            var pl = new Mesh4[8]; for (int k = 0; k < 8; k++) pl[k] = new Mesh4(1);
            chunks[key] = ck = (new Mesh4(3), pl);
        }
        return ck;
    }

    /// <summary>Which way a building at c faces: towards the nearer of its nearest street and our road (unit vector).</summary>
    static Vector2 FaceTowards(Vector2 c, out float dist)
    {
        dist = float.MaxValue; var dir = Vector2.zero;
        if (road.ProjectNear(new Vector3(c.x, 0f, c.y), Corridor + 60f, out float s, out _))
        {
            road.PoseAt(Mathf.Clamp(s, 0f, road.Length), 0f, out var rp, out _);
            var d = new Vector2(rp.x - c.x, rp.z - c.y);
            dist = d.magnitude - road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)); dir = d;
        }
        if (builtNet != null && builtNet.Nearest(new Vector3(c.x, 0f, c.y), 80f, out int e, out _, out float across, out var on) && across - builtNet.edgeHalf[e] < dist)
        { dist = across - builtNet.edgeHalf[e]; dir = new Vector2(on.x - c.x, on.z - c.y); }
        return dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.up;
    }

    // the street network just built for this city (Streets): buildings and kit models are kept off its carriageways
    static StreetNet builtNet;

    /// <summary>True if a footprint stands on a built street's carriageway (its corners, edge middles or centre).</summary>
    static bool OverStreet(List<Vector2> poly)
    {
        if (builtNet == null || builtNet.EdgeCount == 0) return false;
        var c = Vector2.zero; foreach (var q in poly) c += q; c /= poly.Count;
        if (builtNet.OnStreet(new Vector3(c.x, 0f, c.y), 0.4f)) return true;
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            if (builtNet.OnStreet(new Vector3(a.x, 0f, a.y), 0.2f)) return true;
            var m = (a + b) * 0.5f;
            if (builtNet.OnStreet(new Vector3(m.x, 0f, m.y), 0.2f)) return true;
        }
        // inside the footprint every 3 m: a big building whose corners and edge middles all missed a street had stood
        // across one (a block of flats on a junction)
        Vector2 mn = poly[0], mx = poly[0];
        foreach (var q in poly) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
        if ((mx - mn).sqrMagnitude > 64f)
            for (float x = mn.x + 1.5f; x < mx.x; x += 3f)
                for (float z = mn.y + 1.5f; z < mx.y; z += 3f)
                {
                    var q = new Vector2(x, z);
                    if (Inside(poly, q) && builtNet.OnStreet(new Vector3(x, 0f, z), 0f)) return true;
                }
        return false;
    }

    /// <summary>A street segment between two of the map's junction points, as drawn and as driven.</summary>
    class StreetSeg { public List<Vector2> pts; public int kind; public bool cc; public float w; public bool roadA, roadB; public string name; public float len; }

    /// <summary>Segments joined end to end through two-way joins: one continuous strip from junction to junction.</summary>
    class StreetChain
    {
        public readonly List<Vector2> P = new List<Vector2>();
        public readonly List<float> W = new List<float>();
        public readonly List<int> kind = new List<int>();        // per step between points
        public readonly List<bool> cc = new List<bool>();        // per step: cement concrete (else bitumen)
        public float[] cum; public float L;
        public (int, int) kA, kB; public int armA = -1, armB = -1; public bool mouthA, mouthB;
    }

    /// <summary>2 main street, 1 local (colony) street, 0 lane or service way.</summary>
    static int StreetKind(string t) => t == "trunk" || t == "primary" || t == "secondary" || t == "tertiary" ? 2 : t == "residential" || t == "unclassified" || t == "living_street" ? 1 : 0;

    /// <summary>What lines a street beyond its carriageway: 1.8 m raised footpath (main), 1 m pavers (colony), 0.6 m murrum (lane).</summary>
    static float Verge(int kind) => kind == 2 ? 1.8f : kind == 1 ? 1.0f : 0.6f;

    /// <summary>
    /// A street's line between two junction points, its corners rounded (corner cutting, twice, at most 6 m either side of
    /// a corner, only where it turns by more than 8 degrees) and divided into steps of at most 3 m. Its two ends stay
    /// exactly where they were and keep their direction, so segments still meet at the junctions.
    /// </summary>
    internal static List<Vector2> SmoothRun(List<Vector2> src)
    {
        var p = new List<Vector2> { src[0] };
        for (int i = 1; i < src.Count; i++)
        {
            if ((src[i] - p[p.Count - 1]).sqrMagnitude > 0.04f) p.Add(src[i]);
            else if (i == src.Count - 1) { if (p.Count > 1) p[p.Count - 1] = src[i]; else p.Add(src[i]); }
        }
        for (int it = 0; it < 2 && p.Count >= 3; it++)
        {
            var o = new List<Vector2> { p[0] };
            for (int i = 1; i < p.Count - 1; i++)
            {
                Vector2 a = p[i - 1], b = p[i], c = p[i + 1], ab = b - a, bc = c - b;
                float lab = ab.magnitude, lbc = bc.magnitude;
                if (lab < 1e-3f || lbc < 1e-3f || Vector2.Angle(ab, bc) < 8f) { o.Add(b); continue; }
                float ca = Mathf.Min(lab * (i - 1 == 0 ? 0.5f : 0.25f), 6f), cb = Mathf.Min(lbc * (i + 1 == p.Count - 1 ? 0.5f : 0.25f), 6f);
                o.Add(b - ab / lab * ca); o.Add(b + bc / lbc * cb);
            }
            o.Add(p[p.Count - 1]);
            p = o;
        }
        var r = new List<Vector2> { p[0] };
        for (int i = 1; i < p.Count; i++)
        {
            float len = Vector2.Distance(p[i - 1], p[i]);
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f));
            for (int k = 1; k <= n; k++) r.Add(Vector2.Lerp(p[i - 1], p[i], k / (float)n));
        }
        return r;
    }

    /// <summary>Douglas-Peucker: the fewest points that stay within tol of the line.</summary>
    static List<Vector2> Simplify(List<Vector2> pts, float tol)
    {
        if (pts.Count < 3) return new List<Vector2>(pts);
        var keep = new bool[pts.Count]; keep[0] = keep[pts.Count - 1] = true;
        var stack = new Stack<(int, int)>(); stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            float best = -1f; int bi = -1;
            for (int i = a + 1; i < b; i++) { float d = DistToSeg(pts[i], pts[a], pts[b]); if (d > best) { best = d; bi = i; } }
            if (bi >= 0 && best > tol) { keep[bi] = true; stack.Push((a, bi)); stack.Push((bi, b)); }
        }
        var o = new List<Vector2>(); for (int i = 0; i < pts.Count; i++) if (keep[i]) o.Add(pts[i]);
        return o;
    }

    // carriageway widths: a bus and a car pass on a colony street (it had been 5.5 m, a living street 4.5 m: too narrow)
    static float StreetWidth(string type) => type == "trunk" ? 12f : type == "primary" ? 11f : type == "secondary" ? 10f : type == "tertiary" ? 9f : type == "residential" || type == "unclassified" ? 7.5f : 6.5f;

    /// <summary>
    /// The city's own streets, joined up the way a real town's are:
    ///  - each street is cement concrete or bitumen, as the municipality laid it (most lanes and many residential streets
    ///    cement, main roads mostly bitumen); main roads with a dashed centre line, kerbs and raised paver footpaths;
    ///  - where a street meets our road it is cut at the road's edge (the map's own copy of our road is left out), carried
    ///    right up to it (or on to it where the map's end stops short), brought up to the road's level over its last 12 m,
    ///    and opened out with rounded kerb flares, a stop line and, on a main street, a zebra crossing; the footpath along
    ///    our road is left open across the mouth;
    ///  - where streets meet each other (T, Y and cross junctions) the streets stop short of one junction surface with
    ///    rounded corners, the footpaths wrap round the corners, and main streets get zebra crossings at the junction.
    /// A gap had been left between the streets and our road, and junctions were streets crossing over each other.
    /// </summary>
    static void Streets(Transform root, string cityId, RealPlan.City city, float y, float s0, float s1)
    {
        // a street over the river's channel keeps the ground's level (a bridge), not the valley's
        TerrainField.IgnoreRivers = true;
        try { StreetsAtGrade(root, cityId, city, y, s0, s1); }
        finally { TerrainField.IgnoreRivers = false; }
    }

    static void StreetsAtGrade(Transform root, string cityId, RealPlan.City city, float y, float s0, float s1)
    {
        // 0 bitumen, 1 cement concrete, 2 footpath pavers, 3 kerb faces, 4 white paint, 5 murrum (red gravel) shoulders
        var mb = new Mesh4(6);
        // the zebra crossings drawn so far (centre, half width): one more where it would cross or overlap one is left out
        // (at Baidyanath Square a mouth's crossing and the next junction's lay over each other in a grid)
        var zebraC = new List<Vector2>(); var zebraR = new List<float>();
        bool ZebraFree(Vector2 zc, float zr)
        {
            for (int k = 0; k < zebraC.Count; k++) if (Vector2.Distance(zc, zebraC[k]) < 0.6f * (zr + zebraR[k]) + 1f) return false;
            zebraC.Add(zc); zebraR.Add(zr); return true;
        }
        Vector3 V(Vector2 p, float lift)
        {
            float gy = Ground(p) + lift;
            if (road.ProjectNear(new Vector3(p.x, 0f, p.y), 80f, out float ps, out float pl) && ps >= -5f && ps <= road.Length + 5f)
            {
                float cs = Mathf.Clamp(ps, 0f, road.Length), half = road.HalfWidthAt(cs), beyond = Mathf.Abs(pl) - half;
                if (beyond < 12f)
                {
                    road.PoseAt(cs, Mathf.Sign(pl) * Mathf.Min(Mathf.Abs(pl), half), out var rp, out _);
                    gy = Mathf.Lerp(rp.y + lift - 0.06f, gy, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(beyond / 12f)));
                }
            }
            return new Vector3(p.x, gy, p.y);
        }
        void Both(int sub, Vector3 a0, Vector3 b0, Vector3 c0, Vector3 d0)
        {
            mb.Quad(sub, a0, b0, c0, d0, Vector2.zero, Vector2.one);
            mb.Quad(sub, b0, a0, d0, c0, Vector2.zero, Vector2.one);
        }
        // a ground triangle facing up (Mesh4 shows the side from which its corners run clockwise)
        void Up(int sub, Vector3 a0, Vector3 b0, Vector3 c0, float uvScale = 1f / 7f)
        {
            if (Vector3.Cross(b0 - a0, c0 - a0).y >= 0f) mb.Tri(sub, a0, b0, c0, uvScale); else mb.Tri(sub, a0, c0, b0, uvScale);
        }
        bool OnRoad(Vector2 p)
        {
            if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), 40f, out float ps, out float pl)) return false;
            return ps >= -3f && ps <= road.Length + 3f && Mathf.Abs(pl) < road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length)) + 1f;
        }
        float EdgeGap(Vector2 p)       // metres beyond our road's edge (negative on it)
        {
            if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), 120f, out float ps, out float pl)) return 1e6f;
            return Mathf.Abs(pl) - road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length));
        }
        Vector2 RoadDir(Vector2 p)
        {
            if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), 200f, out float ps, out _)) return Vector2.right;
            road.PoseAt(Mathf.Clamp(ps, 0f, road.Length), 0f, out _, out var rr);
            var f = rr * Vector3.forward; return new Vector2(f.x, f.z).normalized;
        }
        static (int, int) Key(Vector2 p) => (Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.y * 2f));

        // ---- the junctions of the map: points shared by two ways or more (or met by a way's end mid-way along another)
        var uses = new Dictionary<(int, int), int>();
        foreach (var st in city.streets)
        {
            var seen = new HashSet<(int, int)>();
            foreach (var q in st.line) { var k = Key(q); if (seen.Add(k)) uses[k] = uses.TryGetValue(k, out int u) ? u + 1 : 1; }
        }

        // ---- pieces: the streets cut where they run on to our road (or leave the city corridor)
        // The map's own copy of our road is left out: on it (within its width), and also beside it - where the game's road
        // was smoothed a few metres off the mapped one, the mapped copy had stood as a separate strip of street alongside
        // (a slab of concrete in the dirt next to the road). A street that merges at a shallow angle (a Y) is cut where it
        // starts running alongside, and joined to the road's edge below.
        bool RoadCopy(Vector2 p, Vector2 dir)
        {
            if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), 40f, out float ps, out float pl)) return false;
            if (ps < -3f || ps > road.Length + 3f) return false;
            float gap = Mathf.Abs(pl) - road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length));
            if (gap > 9f) return false;
            return Mathf.Abs(Vector2.Dot(dir, RoadDir(p))) > 0.94f;
        }
        var pieces = new List<(List<Vector2> pts, string type, bool cc, bool roadA, bool roadB, bool nearA, bool nearB, string name)>();
        foreach (var st in city.streets)
        {
            if (st.line.Count < 2) continue;
            string t = st.type ?? "";
            bool main = t == "trunk" || t == "primary" || t == "secondary" || t == "tertiary";
            bool lane = !main && !(t == "residential" || t == "unclassified" || t == "living_street");
            float h = Mathf.Abs(Mathf.Sin(st.line[0].x * 12.9898f + st.line[0].y * 78.233f) * 43758.5453f) % 1f;
            bool cc = main ? h < 0.3f : lane ? h < 0.9f : h < 0.55f;
            var cur = new List<Vector2>(); bool startAtRoad = false, startNear = false;
            void Flush(bool endAtRoad, bool endNear)
            {
                if (cur.Count >= 2) pieces.Add((cur, t, cc, startAtRoad, endAtRoad, startNear, endNear, st.name ?? ""));
                cur = new List<Vector2>();
            }
            Vector2 prev = st.line[0];
            var d0 = (st.line[1] - st.line[0]).normalized;
            bool prevOnRoad = OnRoad(prev), prevCopy = !prevOnRoad && RoadCopy(prev, d0);
            bool prevOn = prevOnRoad || prevCopy || !NearOurRoad(prev, s0, s1, out _, out _);
            if (!prevOn) cur.Add(prev);
            for (int i = 1; i < st.line.Count; i++)
            {
                var a = st.line[i - 1]; var b = st.line[i]; float len = Vector2.Distance(a, b);
                if (len < 1e-3f) continue;
                var dir = (b - a) / len;
                int n = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
                for (int k = 1; k <= n; k++)
                {
                    var p = Vector2.Lerp(a, b, k / (float)n);
                    bool inCity = NearOurRoad(p, s0, s1, out _, out _);
                    bool on = OnRoad(p);
                    bool copy = !on && inCity && RoadCopy(p, dir);
                    bool skip = on || copy || !inCity;
                    if (!skip && prevOn)
                    {
                        // coming off our road (or its mapped copy, or into the corridor): the piece starts there
                        startAtRoad = false; startNear = false;
                        if (prevOnRoad) { cur.Add(EdgePoint(prev, p)); startAtRoad = true; }
                        else if (prevCopy) startNear = true;
                        if (cur.Count == 0) cur.Add(p);
                    }
                    if (skip && !prevOn)
                    {
                        if (on) { cur.Add(EdgePoint(p, prev)); Flush(true, false); }
                        else Flush(false, copy);
                    }
                    if (!skip && (k == n || uses.ContainsKey(Key(p)) && uses[Key(p)] > 1)) cur.Add(k == n ? b : p);
                    prev = p; prevOn = skip; prevOnRoad = on; prevCopy = copy;
                }
            }
            if (!prevOn) Flush(false, false);
        }
        // the point on our road's edge (just on it) between a point on the road and one off it
        Vector2 EdgePoint(Vector2 onP, Vector2 offP)
        {
            Vector2 lo = onP, hi = offP;
            for (int it = 0; it < 14; it++) { var m = (lo + hi) * 0.5f; if (EdgeGap(m) < -0.4f) lo = m; else hi = m; }
            return lo;
        }
        // a street whose mapped end stops just short of our road (the game road and the map differ by a few metres):
        // carried on to it; one cut where it began to run alongside the road (a Y merge) is joined across to the edge
        for (int pi = 0; pi < pieces.Count; pi++)
        {
            var pc = pieces[pi];
            foreach (bool atStart in new[] { true, false })
            {
                if (atStart ? pc.roadA : pc.roadB) continue;
                var pts = pc.pts;
                var end = atStart ? pts[0] : pts[pts.Count - 1];
                var inner = atStart ? pts[1] : pts[pts.Count - 2];
                bool near = atStart ? pc.nearA : pc.nearB;
                if (!near && uses.TryGetValue(Key(end), out int u) && u > 1) continue;              // a junction with another street
                float gap = EdgeGap(end);
                if (gap < 0f || gap > (near ? 14f : 22f)) continue;
                Vector2 q;
                if (near)
                {
                    // straight across to the road's edge (the street had been running alongside it)
                    if (!road.ProjectNear(new Vector3(end.x, 0f, end.y), 40f, out float es, out float el)) continue;
                    float cs = Mathf.Clamp(es, 0f, road.Length);
                    road.PoseAt(cs, Mathf.Sign(el) * (road.HalfWidthAt(cs) - 0.4f), out var ep, out _);
                    q = new Vector2(ep.x, ep.z);
                    if (Vector2.Distance(q, end) < 1f) continue;
                }
                else
                {
                    var d = (end - inner).normalized;
                    road.Project(new Vector3(end.x, 0f, end.y), out _, out float el);
                    var rr = RoadDir(end); var toRoad = new Vector2(rr.y, -rr.x) * -Mathf.Sign(el);    // across, towards the road
                    if (Vector2.Dot(d, toRoad) < 0.45f) continue;
                    q = end; float walked = 0f;
                    while (EdgeGap(q) > -0.4f && walked < 30f) { q += d * 0.5f; walked += 0.5f; }
                    if (walked >= 30f) continue;
                }
                if (atStart) { pts.Insert(0, q); pc.roadA = true; } else { pts.Add(q); pc.roadB = true; }
                pieces[pi] = pc;
            }
        }
        // only what can be reached: a group of streets joined to each other but to nothing on our road (cut off by the
        // corridor's edge, or a sliver of a street) stood alone in the dirt, a slab of road leading nowhere
        {
            var parent = new Dictionary<(int, int), (int, int)>();
            (int, int) Find((int, int) k)
            {
                if (!parent.ContainsKey(k)) return k;
                var r = k;
                while (!parent[r].Equals(r)) r = parent[r];
                while (!k.Equals(r)) { var nx = parent[k]; parent[k] = r; k = nx; }
                return r;
            }
            void Union((int, int) a, (int, int) b) { if (!parent.ContainsKey(a)) parent[a] = a; if (!parent.ContainsKey(b)) parent[b] = b; var ra = Find(a); var rb = Find(b); if (!ra.Equals(rb)) parent[ra] = rb; }
            foreach (var pc in pieces)
            {
                var k0 = Key(pc.pts[0]);
                if (!parent.ContainsKey(k0)) parent[k0] = k0;
                for (int i = 1; i < pc.pts.Count; i++) Union(k0, Key(pc.pts[i]));
            }
            var joined = new HashSet<(int, int)>();
            foreach (var pc in pieces) if (pc.roadA || pc.roadB) joined.Add(Find(Key(pc.pts[0])));
            int before = pieces.Count;
            float dropped = 0f;
            pieces.RemoveAll(pc =>
            {
                if (joined.Contains(Find(Key(pc.pts[0])))) return false;
                dropped += PolyLength(pc.pts); return true;
            });
            Debug.Log($"City {cityId} streets: {before - pieces.Count} pieces ({dropped:0} m) not joined to the road network dropped");
        }

        // ---- the ways to draw and to drive: every piece split at the map's junction points into segments, each one
        // smoothed between its two ends (a corner of the map's polyline rounded off, never the ends, so segments still meet
        // exactly at the junctions). The navigator, the city traffic and the drawn streets all use these same lines.
        var segs = new List<StreetSeg>();
        foreach (var pc in pieces)
        {
            int kind = StreetKind(pc.type);
            float w = StreetWidth(pc.type) * 0.5f;
            var cur = new List<Vector2> { pc.pts[0] };
            bool first = true;
            for (int i = 1; i < pc.pts.Count; i++)
            {
                cur.Add(pc.pts[i]);
                bool last = i == pc.pts.Count - 1;
                if (!last && !(uses.TryGetValue(Key(pc.pts[i]), out int u) && u > 1)) continue;
                var sm = SmoothRun(cur);
                if (sm.Count >= 2 && PolyLength(sm) > 0.5f)
                    segs.Add(new StreetSeg { pts = sm, kind = kind, cc = pc.cc, w = w, roadA = first && pc.roadA, roadB = last && pc.roadB, name = pc.name ?? "", len = PolyLength(sm) });
                first = false;
                cur = new List<Vector2> { pc.pts[i] };
            }
        }

        // ---- short spurs out: a stub under 25 m that leaves a street and stops inside the town (a driveway or a scrap of
        // mapping) had stood as a slab of road pointing into the sand
        bool AtTownEdge(Vector2 p) => !NearOurRoad(p, s0, s1, out float el, out float es) || Mathf.Abs(el) > Corridor - 30f || es < s0 - 90f || es > s1 + 90f;
        int spurs = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            var count = new Dictionary<(int, int), int>();
            foreach (var sg in segs)
                foreach (var q in new[] { sg.pts[0], sg.pts[sg.pts.Count - 1] }) { var k = Key(q); count[k] = count.TryGetValue(k, out int cn) ? cn + 1 : 1; }
            int removed = segs.RemoveAll(sg =>
            {
                if (sg.len >= 25f) return false;
                var pa = sg.pts[0]; var pb = sg.pts[sg.pts.Count - 1];
                bool joinedA = sg.roadA || count[Key(pa)] > 1, joinedB = sg.roadB || count[Key(pb)] > 1;
                bool deadA = !joinedA && !AtTownEdge(pa), deadB = !joinedB && !AtTownEdge(pb);
                return (deadA && joinedB) || (deadB && joinedA);
            });
            spurs += removed;
            if (removed == 0) break;
        }

        // ---- the ends meeting at each point: arms (one per direction leaving it), junctions (3+ arms), and two-way joins
        // where one street simply carries on as another (drawn straight through, not as two strips overlapping)
        var ends = new Dictionary<(int, int), List<(int seg, bool atStart)>>();
        var nodePos = new Dictionary<(int, int), Vector2>();
        for (int si = 0; si < segs.Count; si++)
            foreach (bool atStart in new[] { true, false })
            {
                var sp = segs[si].pts; var p = atStart ? sp[0] : sp[sp.Count - 1]; var k = Key(p);
                if (!ends.TryGetValue(k, out var l)) { ends[k] = l = new List<(int, bool)>(); nodePos[k] = p; }
                l.Add((si, atStart));
            }
        Vector2 EndDir(int si, bool atStart)       // the way leaving an end, pointing away from it
        {
            var sp = segs[si].pts;
            var d = atStart ? sp[1] - sp[0] : sp[sp.Count - 2] - sp[sp.Count - 1];
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.right;
        }
        var arms = new Dictionary<(int, int), List<(Vector2 d, float w, int kind, bool cc)>>();
        var armOf = new Dictionary<(int, bool), int>();
        foreach (var kv in ends)
        {
            if (kv.Value.Count < 2) continue;
            var list = new List<(Vector2 d, float w, int kind, bool cc)>();
            foreach (var (si, atStart) in kv.Value)
            {
                var d = EndDir(si, atStart); var sg = segs[si];
                int m = list.FindIndex(a => Vector2.Dot(a.d, d) > 0.995f);          // the same way mapped twice: one arm
                if (m < 0) list.Add((d, sg.w, sg.kind, sg.cc));
                else if (sg.w > list[m].w || sg.kind > list[m].kind) list[m] = (list[m].d, Mathf.Max(sg.w, list[m].w), Mathf.Max(sg.kind, list[m].kind), list[m].cc);
            }
            list.Sort((p, q) => Mathf.Atan2(p.d.y, p.d.x).CompareTo(Mathf.Atan2(q.d.y, q.d.x)));
            arms[kv.Key] = list;
            foreach (var (si, atStart) in kv.Value)
            {
                var d = EndDir(si, atStart); int best = -1; float bd = 0.9f;
                for (int m = 0; m < list.Count; m++) { float dd = Vector2.Dot(list[m].d, d); if (dd > bd) { bd = dd; best = m; } }
                armOf[(si, atStart)] = best;
            }
        }
        bool IsJunction((int, int) k) => arms.TryGetValue(k, out var al) && al.Count >= 3;
        bool PassThrough((int, int) k) => arms.TryGetValue(k, out var al) && al.Count == 2 && ends[k].Count == 2;

        // ---- chains: segments joined end to end through the two-way joins, from a junction, a dead end or a mouth on our
        // road to the next
        var usedSeg = new bool[segs.Count];
        var chainList = new List<List<(int seg, bool fwd)>>();
        void Walk(int si, bool fwd, List<(int seg, bool fwd)> chain)
        {
            while (si >= 0 && !usedSeg[si])
            {
                usedSeg[si] = true; chain.Add((si, fwd));
                var sp = segs[si].pts;
                var k = Key(fwd ? sp[sp.Count - 1] : sp[0]);
                if (!PassThrough(k)) break;
                int nx = -1; bool nxStart = false;
                foreach (var e in ends[k]) if (e.seg != si || e.atStart != !fwd) { nx = e.seg; nxStart = e.atStart; break; }
                si = nx; fwd = nxStart;
            }
        }
        foreach (var kv in ends)
        {
            if (PassThrough(kv.Key)) continue;
            foreach (var (si, atStart) in kv.Value)
                if (!usedSeg[si]) { var ch = new List<(int seg, bool fwd)>(); Walk(si, atStart, ch); chainList.Add(ch); }
        }
        for (int si = 0; si < segs.Count; si++)
            if (!usedSeg[si]) { var ch = new List<(int seg, bool fwd)>(); Walk(si, true, ch); chainList.Add(ch); }     // rings

        var chains = new List<StreetChain>();
        foreach (var chain in chainList)
        {
            var c = new StreetChain();
            var joints = new List<int>();
            foreach (var (si, fwd) in chain)
            {
                var sp = new List<Vector2>(segs[si].pts); if (!fwd) sp.Reverse();
                int from = 0;
                if (c.P.Count > 0) { from = 1; joints.Add(c.P.Count - 1); c.W[c.P.Count - 1] = Mathf.Max(c.W[c.P.Count - 1], segs[si].w); }
                for (int i = from; i < sp.Count; i++)
                {
                    c.P.Add(sp[i]); c.W.Add(segs[si].w);
                    if (c.P.Count >= 2) { c.kind.Add(segs[si].kind); c.cc.Add(segs[si].cc); }
                }
            }
            if (c.P.Count < 2) continue;
            c.cum = new float[c.P.Count];
            for (int i = 1; i < c.P.Count; i++) c.cum[i] = c.cum[i - 1] + Vector2.Distance(c.P[i - 1], c.P[i]);
            c.L = c.cum[c.P.Count - 1];
            // where one street carries on as a wider one, the width changes over 6 m, not in a step
            var w0 = c.W.ToArray();
            foreach (int j in joints)
                for (int i = 0; i < c.P.Count; i++)
                {
                    float dd = Mathf.Abs(c.cum[i] - c.cum[j]); if (dd >= 6f) continue;
                    c.W[i] = Mathf.Max(c.W[i], Mathf.Lerp(w0[j], w0[i], dd / 6f));
                }
            var (s0i, f0) = chain[0]; var (s1i, f1) = chain[chain.Count - 1];
            c.kA = Key(c.P[0]); c.kB = Key(c.P[c.P.Count - 1]);
            c.armA = IsJunction(c.kA) && armOf.TryGetValue((s0i, f0), out int aa) ? aa : -1;
            c.armB = IsJunction(c.kB) && armOf.TryGetValue((s1i, !f1), out int ab) ? ab : -1;
            c.mouthA = f0 ? segs[s0i].roadA : segs[s0i].roadB;
            c.mouthB = f1 ? segs[s1i].roadB : segs[s1i].roadA;
            chains.Add(c);
        }

        // ---- junction set-backs: each arm stops where its kerbs have curved round to the next arm's; the corners are where
        // one arm's edge meets the next one's (a straight edge where they are opposite, a short chamfer on the outside of a
        // bend in the arms), and an arm never stops further out than its street can give (two junctions close together)
        var setback = new Dictionary<((int, int), int), float>();
        var corner = new Dictionary<((int, int), int), (float ti, float uj, bool straight)>();
        foreach (var kv in arms)
        {
            var list = kv.Value; int n = list.Count; if (n < 3) continue;
            var sb = new float[n];
            for (int i = 0; i < n; i++) sb[i] = list[i].w + 0.6f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 di = list[i].d, dj = list[j].d, ni = new Vector2(-di.y, di.x), nj = new Vector2(-dj.y, dj.x);
                float gapDeg = Mathf.Repeat(Mathf.Atan2(dj.y, dj.x) - Mathf.Atan2(di.y, di.x), 2f * Mathf.PI) * Mathf.Rad2Deg;
                float ti, uj; bool straight = gapDeg > 172f;
                if (straight) ti = uj = Mathf.Max(list[i].w, list[j].w);
                else
                {
                    var rhs = -nj * list[j].w - ni * list[i].w;
                    float det = di.x * (-dj.y) - di.y * (-dj.x);
                    ti = (rhs.x * (-dj.y) - rhs.y * (-dj.x)) / det; uj = (di.x * rhs.y - di.y * rhs.x) / det;
                    ti = Mathf.Clamp(ti, 0.3f, 20f); uj = Mathf.Clamp(uj, 0.3f, 20f);
                }
                float r = list[i].kind == 2 || list[j].kind == 2 ? 4.5f : 2.5f;
                if (!straight) { sb[i] = Mathf.Max(sb[i], ti + r); sb[j] = Mathf.Max(sb[j], uj + r); }
                corner[(kv.Key, i)] = (ti, uj, straight);
            }
            for (int i = 0; i < n; i++) setback[(kv.Key, i)] = Mathf.Min(sb[i], 24f);
        }
        foreach (var c in chains)
        {
            float a = c.armA >= 0 ? setback[(c.kA, c.armA)] : 0f, b = c.armB >= 0 ? setback[(c.kB, c.armB)] : 0f;
            float room = Mathf.Max(0f, c.L - 1f);
            if (a + b <= room || a + b <= 0f) continue;
            float f = room / (a + b);
            if (c.armA >= 0) setback[(c.kA, c.armA)] = a * f;
            if (c.armB >= 0) setback[(c.kB, c.armB)] = b * f;
        }

        // ---- the streets: one continuous strip per chain (mitred at its bends), trimmed to the junctions, with what lines
        // a street of its kind: kerbs and raised paver footpaths on a main street, a flush paver strip along a colony
        // street, a murrum (red gravel) shoulder along a lane; a dashed centre line on a main street
        var mouthEdge = new Dictionary<((int, int), int), (Vector2 l, Vector2 r)>();
        int mouths = 0, drawn = 0, turningHeads = 0, edgeTracks = 0;
        var poles = new Mesh4(2);         // 0 concrete poles and cross-arms, 1 wires
        int poleCount = 0;
        var poleFeet = new List<Vector3>();
        var poleRuns = new List<List<(Vector3 g0, Vector3 top, Vector3 across, Quaternion rot, Vector2 foot)>>();
        avenueTrees.Clear();
        var avenueCand = new List<Vector2>();
        void WireQuad(Vector3 a0, Vector3 b0, Vector3 c0, Vector3 d0)
        {
            poles.Quad(1, a0, b0, c0, d0, Vector2.zero, Vector2.one);
            poles.Quad(1, b0, a0, d0, c0, Vector2.zero, Vector2.one);
        }
        var bulbBeds = new List<(Vector2 c, float r)>();
        float drawnM = 0f;
        void FlatStrip(int sub, Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1, float lift, float uvScale)
        {
            Up(sub, V(a0, lift), V(a1, lift), V(b1, lift), uvScale); Up(sub, V(a0, lift), V(b1, lift), V(b0, lift), uvScale);
        }
        foreach (var c in chains)
        {
            float from = c.armA >= 0 ? setback[(c.kA, c.armA)] : 0f, to = c.L - (c.armB >= 0 ? setback[(c.kB, c.armB)] : 0f);
            if (to - from < 0.3f) continue;
            var Q = new List<Vector2>(); var Wq = new List<float>(); var Aq = new List<float>(); var Kq = new List<int>(); var Cq = new List<bool>();
            for (int i = 0; i < c.P.Count - 1; i++)
            {
                float c0 = c.cum[i], c1 = c.cum[i + 1];
                if (c1 <= from || c0 >= to || c1 - c0 < 1e-4f) continue;
                float a0 = Mathf.Max(from, c0), a1 = Mathf.Min(to, c1);
                float t0 = (a0 - c0) / (c1 - c0), t1 = (a1 - c0) / (c1 - c0);
                if (Q.Count == 0) { Q.Add(Vector2.Lerp(c.P[i], c.P[i + 1], t0)); Wq.Add(Mathf.Lerp(c.W[i], c.W[i + 1], t0)); Aq.Add(a0); }
                if (a1 - Aq[Aq.Count - 1] < 0.05f && Q.Count > 1) { Q[Q.Count - 1] = Vector2.Lerp(c.P[i], c.P[i + 1], t1); Aq[Aq.Count - 1] = a1; continue; }
                Q.Add(Vector2.Lerp(c.P[i], c.P[i + 1], t1)); Wq.Add(Mathf.Lerp(c.W[i], c.W[i + 1], t1)); Aq.Add(a1);
                Kq.Add(c.kind[i]); Cq.Add(c.cc[i]);
            }
            int nq = Q.Count; if (nq < 2) continue;
            var N = new Vector2[nq]; var M = new float[nq];
            for (int i = 0; i < nq; i++)
            {
                Vector2 tIn = i > 0 ? Q[i] - Q[i - 1] : Vector2.zero, tOut = i < nq - 1 ? Q[i + 1] - Q[i] : Vector2.zero;
                tIn = tIn.sqrMagnitude > 1e-8f ? tIn.normalized : Vector2.zero; tOut = tOut.sqrMagnitude > 1e-8f ? tOut.normalized : Vector2.zero;
                var t = tIn + tOut;
                if (t.sqrMagnitude < 1e-6f) t = tOut.sqrMagnitude > 0f ? tOut : tIn.sqrMagnitude > 0f ? tIn : Vector2.right;
                t.Normalize();
                N[i] = new Vector2(-t.y, t.x);
                var refT = tOut.sqrMagnitude > 0f ? tOut : tIn;
                M[i] = 1f / Mathf.Max(0.55f, Vector2.Dot(N[i], new Vector2(-refT.y, refT.x)));     // mitre, at most 1.8x
            }
            Vector2 Lp(int i, float extra) => Q[i] + N[i] * (Wq[i] + extra) * M[i];
            Vector2 Rp(int i, float extra) => Q[i] - N[i] * (Wq[i] + extra) * M[i];
            bool mouthA = c.mouthA && c.armA < 0, mouthB = c.mouthB && c.armB < 0;
            for (int i = 0; i < nq - 1; i++)
            {
                int kind = Kq[i]; int surf = Cq[i] ? 1 : 0;
                mb.Quad(surf, V(Rp(i, 0f), 0.05f), V(Lp(i, 0f), 0.05f), V(Lp(i + 1, 0f), 0.05f), V(Rp(i + 1, 0f), 0.05f),
                        new Vector2(0f, Aq[i] / 7f), new Vector2(1f, Aq[i + 1] / 7f));
                // the verge stops where a mouth on our road flares out
                float flare = kind == 2 ? 5f : 3.5f;
                bool verge = !(mouthA && Aq[i] < from + flare) && !(mouthB && Aq[i + 1] > to - flare);
                if (verge)
                {
                    float vw = Verge(kind);
                    if (kind == 2)
                        foreach (bool left in new[] { true, false })
                        {
                            var e0 = left ? Lp(i, 0f) : Rp(i, 0f); var e1 = left ? Lp(i + 1, 0f) : Rp(i + 1, 0f);
                            var f0 = left ? Lp(i, vw) : Rp(i, vw); var f1 = left ? Lp(i + 1, vw) : Rp(i + 1, vw);
                            FlatStrip(2, e0, e1, f0, f1, 0.2f, 0.5f);
                            Both(3, V(e0, 0.04f), V(e1, 0.04f), V(e1, 0.2f), V(e0, 0.2f));
                            Both(3, V(f0, -0.35f), V(f1, -0.35f), V(f1, 0.2f), V(f0, 0.2f));          // the footpath's back edge
                        }
                    else
                        foreach (bool left in new[] { true, false })
                        {
                            var e0 = left ? Lp(i, 0f) : Rp(i, 0f); var e1 = left ? Lp(i + 1, 0f) : Rp(i + 1, 0f);
                            var f0 = left ? Lp(i, vw) : Rp(i, vw); var f1 = left ? Lp(i + 1, vw) : Rp(i + 1, vw);
                            FlatStrip(kind == 1 ? 2 : 5, e0, e1, f0, f1, 0.046f, kind == 1 ? 0.5f : 1f / 3f);
                            Both(kind == 1 ? 3 : 5, V(f0, -0.3f), V(f1, -0.3f), V(f1, 0.046f), V(f0, 0.046f));     // its edge into the ground
                        }
                }
                // the dashed centre line, 3 m of paint every 6 m
                if (kind == 2)
                    for (float m = Mathf.Ceil(Aq[i] / 6f) * 6f; m < Aq[i + 1]; m += 6f)
                    {
                        float span = Aq[i + 1] - Aq[i];
                        var cp0 = Vector2.Lerp(Q[i], Q[i + 1], (m - Aq[i]) / span);
                        var cp1 = Vector2.Lerp(Q[i], Q[i + 1], (Mathf.Min(Aq[i + 1], m + 3f) - Aq[i]) / span);
                        var dd = cp1 - cp0; if (dd.sqrMagnitude < 1e-4f) continue;
                        var rr = new Vector2(dd.y, -dd.x).normalized;
                        mb.Quad(4, V(cp0 + rr * 0.06f, 0.065f), V(cp0 - rr * 0.06f, 0.065f), V(cp1 - rr * 0.06f, 0.065f), V(cp1 + rr * 0.06f, 0.065f), Vector2.zero, Vector2.one);
                    }
            }
            drawn++; drawnM += to - from;
            // electricity poles along a colony or main street, one side, every ~32 m at the wall line (off the carriageway
            // and its verge), three wires sagging between them, as every street in the town has
            if (Kq[0] >= 1 && to - from > 20f)
            {
                float side = (drawn & 1) == 0 ? 1f : -1f;
                var cand = new List<(Vector3 g0, Vector3 top, Vector3 across, Quaternion rot, Vector2 foot)>();
                for (float pd = 8f; pd < (to - from) - 4f; pd += 32f)
                {
                    float at = from + pd;
                    int ii = 0; while (ii < nq - 2 && Aq[ii + 1] < at) ii++;
                    float tp = Mathf.InverseLerp(Aq[ii], Aq[ii + 1], at);
                    var qp = Vector2.Lerp(Q[ii], Q[ii + 1], tp); var nrm = Vector2.Lerp(N[ii], N[ii + 1], tp).normalized;
                    float off = Mathf.Lerp(Wq[ii], Wq[ii + 1], tp) + Verge(Kq[ii]) + 0.35f;
                    var foot = qp + nrm * side * off;
                    var pdir = (Q[ii + 1] - Q[ii]).normalized;
                    var g0 = V(foot, 0f);
                    cand.Add((g0, g0 + Vector3.up * 7.6f, new Vector3(nrm.x, 0f, nrm.y), Quaternion.LookRotation(new Vector3(pdir.x, 0f, pdir.y)), foot));
                }
                poleRuns.Add(cand);
            }
            if (Kq[0] == 2 && to - from > 24f)
                foreach (float side in new[] { -1f, 1f })
                    for (float pd = side > 0f ? 6f : 14f; pd < (to - from) - 6f; pd += 16f)
                    {
                        float at = from + pd;
                        int ii = 0; while (ii < nq - 2 && Aq[ii + 1] < at) ii++;
                        float tp = Mathf.InverseLerp(Aq[ii], Aq[ii + 1], at);
                        var qp = Vector2.Lerp(Q[ii], Q[ii + 1], tp); var nrm = Vector2.Lerp(N[ii], N[ii + 1], tp).normalized;
                        avenueCand.Add(qp + nrm * side * (Mathf.Lerp(Wq[ii], Wq[ii + 1], tp) + Verge(2) + 0.9f));
                    }
            // the ends at junctions: kept, so the junction surface is made from exactly these edges
            if (c.armA >= 0) mouthEdge[(c.kA, c.armA)] = (Lp(0, 0f), Rp(0, 0f));
            if (c.armB >= 0) mouthEdge[(c.kB, c.armB)] = (Rp(nq - 1, 0f), Lp(nq - 1, 0f));
            // the mouths on our road: rounded flares, a stop line, a zebra on main streets
            foreach (bool atA in new[] { true, false })
            {
                if (atA ? !mouthA : !mouthB) continue;
                var e = atA ? Q[0] : Q[nq - 1];
                var inner = atA ? Q[1] : Q[nq - 2];
                float w = atA ? Wq[0] : Wq[nq - 1];
                int kind = atA ? Kq[0] : Kq[nq - 2];
                bool main = kind == 2;
                int surf = (atA ? Cq[0] : Cq[nq - 2]) ? 1 : 0;
                float flare = main ? 5f : 3.5f;
                var dIn = (e - inner).normalized;                    // towards the road
                var nl = new Vector2(-dIn.y, dIn.x);
                var tr = RoadDir(e);
                foreach (float sg in new[] { -1f, 1f })
                {
                    var edge0 = e + nl * sg * w;
                    float den = Vector2.Dot(dIn, new Vector2(-tr.y, tr.x));
                    var cc0 = Mathf.Abs(den) > 0.2f ? edge0 + dIn * (Vector2.Dot(e - edge0, new Vector2(-tr.y, tr.x)) / den) : edge0;
                    var away = tr * Mathf.Sign(Vector2.Dot(tr, nl * sg)); if (away.sqrMagnitude < 0.5f) away = nl * sg;
                    var pA = cc0 - dIn * flare; var pB = cc0 + away * flare;
                    var prevP = pA;
                    for (int q = 1; q <= 6; q++)
                    {
                        float tt = q / 6f;
                        var pq = (1 - tt) * (1 - tt) * pA + 2 * (1 - tt) * tt * cc0 + tt * tt * pB;
                        Up(surf, V(cc0, 0.05f), V(prevP, 0.05f), V(pq, 0.05f));
                        prevP = pq;
                    }
                }
                var sl = e - dIn * 3f;
                Up(4, V(sl - nl * (w - 0.2f), 0.07f), V(sl + nl * (w - 0.2f), 0.07f), V(sl + nl * (w - 0.2f) - dIn * 0.4f, 0.07f), 1f);
                Up(4, V(sl - nl * (w - 0.2f), 0.07f), V(sl + nl * (w - 0.2f) - dIn * 0.4f, 0.07f), V(sl - nl * (w - 0.2f) - dIn * 0.4f, 0.07f), 1f);
                if (main && ZebraFree(e - dIn * 5.6f, w))
                    for (float x = -w + 0.5f; x <= w - 0.5f; x += 1.0f)
                    {
                        var z0 = e - dIn * 4.2f + nl * x; var z1 = e - dIn * 7.0f + nl * x;
                        Up(4, V(z0 - nl * 0.25f, 0.07f), V(z0 + nl * 0.25f, 0.07f), V(z1 + nl * 0.25f, 0.07f), 1f);
                        Up(4, V(z0 - nl * 0.25f, 0.07f), V(z1 + nl * 0.25f, 0.07f), V(z1 - nl * 0.25f, 0.07f), 1f);
                    }
                TownBuilder.AddMouth(V(e, 0f));
                mouths++;
            }
            // the dead ends: a rounded turning head (with its verge) where a street stops in the town; where it was cut at
            // the town's edge it carries on as a murrum track fading out into the fields (no slab of road ending in sand)
            foreach (bool atA in new[] { true, false })
            {
                bool dead = atA ? c.armA < 0 && !c.mouthA : c.armB < 0 && !c.mouthB;
                var key = atA ? c.kA : c.kB;
                if (!dead || (ends.TryGetValue(key, out var el) && el.Count > 1)) continue;
                var E = atA ? Q[0] : Q[nq - 1];
                var tOut = (atA ? Q[0] - Q[1] : Q[nq - 1] - Q[nq - 2]).normalized;
                var nn = new Vector2(-tOut.y, tOut.x);
                float w = atA ? Wq[0] : Wq[nq - 1];
                int kind = atA ? Kq[0] : Kq[nq - 2];
                int surf = (atA ? Cq[0] : Cq[nq - 2]) ? 1 : 0;
                if (AtTownEdge(E))
                {
                    FlatStrip(5, E + nn * w, E - nn * w, E + tOut * 14f + nn * (w * 0.55f), E + tOut * 14f - nn * (w * 0.55f), 0.045f, 1f / 3f);
                    bulbBeds.Add((E + tOut * 7f, w + 7.5f));
                    edgeTracks++;
                    continue;
                }
                float R = w + 1.2f; var C = E + tOut * (R * 0.55f);
                var arc = new List<Vector2>();
                for (int q = 0; q <= 12; q++) { float ph = Mathf.Lerp(-105f, 105f, q / 12f) * Mathf.Deg2Rad; arc.Add(C + (tOut * Mathf.Cos(ph) + nn * Mathf.Sin(ph)) * R); }
                var bulb = new List<Vector2> { E - nn * w }; bulb.AddRange(arc); bulb.Add(E + nn * w);
                if (Area(bulb) < 0f) bulb.Reverse();
                var bt = Triangulate(bulb);
                if (bt.Count == (bulb.Count - 2) * 3) for (int t = 0; t < bt.Count; t += 3) Up(surf, V(bulb[bt[t]], 0.052f), V(bulb[bt[t + 1]], 0.052f), V(bulb[bt[t + 2]], 0.052f));
                else for (int q = 0; q < bulb.Count; q++) Up(surf, V(C, 0.052f), V(bulb[q], 0.052f), V(bulb[(q + 1) % bulb.Count], 0.052f));
                float vw = Verge(kind); int vs = kind == 0 ? 5 : 2; float vl = kind == 2 ? 0.2f : 0.046f;
                for (int q = 0; q < arc.Count - 1; q++)
                {
                    var p0 = arc[q]; var p1 = arc[q + 1];
                    FlatStrip(vs, p0, p1, p0 + (p0 - C).normalized * vw, p1 + (p1 - C).normalized * vw, vl, vs == 2 ? 0.5f : 1f / 3f);
                    Both(vs == 5 ? 5 : 3, V(p0 + (p0 - C).normalized * vw, -0.32f), V(p1 + (p1 - C).normalized * vw, -0.32f), V(p1 + (p1 - C).normalized * vw, vl), V(p0 + (p0 - C).normalized * vw, vl));
                    if (kind == 2) Both(3, V(p0, 0.04f), V(p1, 0.04f), V(p1, 0.2f), V(p0, 0.2f));
                }
                bulbBeds.Add((C, R + Verge(kind) + 0.5f));
                turningHeads++;
            }
        }

        // ---- the junction surfaces: the streets' own end edges joined by rounded corners, cut into triangles (a fan from
        // the middle had folded over itself where the arms were uneven), the verges wrapped round the corners, zebra
        // crossings across the main arms
        int junctions = 0, fanned = 0;
        foreach (var kv in arms)
        {
            var list = kv.Value; int n = list.Count; if (n < 3) continue;
            var node = nodePos[kv.Key];
            var Lm = new Vector2[n]; var Rm = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float sbi = setback[(kv.Key, i)];
                Vector2 di = list[i].d, ni = new Vector2(-di.y, di.x);
                if (mouthEdge.TryGetValue((kv.Key, i), out var me)) { Lm[i] = me.l; Rm[i] = me.r; }
                else { Lm[i] = node + ni * list[i].w + di * sbi; Rm[i] = node - ni * list[i].w + di * sbi; }
            }
            var poly = new List<Vector2>(); var curves = new List<List<Vector2>>();
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var ct = corner[(kv.Key, i)];
                Vector2 di = list[i].d, ni = new Vector2(-di.y, di.x);
                bool chamfer = ct.straight || ct.ti > setback[(kv.Key, i)] - 0.2f || ct.uj > setback[(kv.Key, j)] - 0.2f;
                var ctrl = chamfer ? (Lm[i] + Rm[j]) * 0.5f : node + ni * list[i].w + di * ct.ti;
                var curve = new List<Vector2>();
                int steps = chamfer ? 1 : 6;                          // a straight edge: its two ends only
                for (int q = 0; q <= steps; q++) { float tt = q / (float)steps; curve.Add((1 - tt) * (1 - tt) * Lm[i] + 2 * (1 - tt) * tt * ctrl + tt * tt * Rm[j]); }
                curves.Add(curve);
                poly.Add(Rm[i]);
                for (int q = 0; q < steps; q++) poly.Add(curve[q]);
            }
            // repeated and in-line points out (ear clipping cannot cut at a point lying on a straight edge)
            for (int pass = 0; pass < 2; pass++)
                for (int i = poly.Count - 1; i >= 0 && poly.Count > 3; i--)
                {
                    var pa = poly[(i + poly.Count - 1) % poly.Count]; var pb = poly[i]; var pc2 = poly[(i + 1) % poly.Count];
                    float cr = (pb.x - pa.x) * (pc2.y - pb.y) - (pb.y - pa.y) * (pc2.x - pb.x);
                    if ((pb - pa).sqrMagnitude < 0.0025f || Mathf.Abs(cr) < 0.002f) poly.RemoveAt(i);
                }
            if (Area(poly) < 0f) poly.Reverse();
            int widest = 0; for (int i = 1; i < n; i++) if (list[i].w > list[widest].w) widest = i;
            int surf = list[widest].cc ? 1 : 0;
            var tris = poly.Count >= 3 ? Triangulate(poly) : new List<int>();
            if (tris.Count == (poly.Count - 2) * 3)
                for (int t = 0; t < tris.Count; t += 3) Up(surf, V(poly[tris[t]], 0.052f), V(poly[tris[t + 1]], 0.052f), V(poly[tris[t + 2]], 0.052f));
            else
            {
                fanned++;
                var cn = V(node, 0.052f);
                for (int i = 0; i < poly.Count; i++)
                {
                    var pa = poly[i]; var pb = poly[(i + 1) % poly.Count];
                    if ((pa.x - node.x) * (pb.y - node.y) - (pa.y - node.y) * (pb.x - node.x) <= 0f) continue;      // folded back: left out
                    Up(surf, cn, V(pa, 0.052f), V(pb, 0.052f));
                }
            }
            // the verges round the corners: a raised footpath with its kerb where a main street turns, a flush strip else
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                bool raised = list[i].kind == 2 || list[j].kind == 2;
                float v0 = raised ? 1.8f : Verge(list[i].kind), v1 = raised ? 1.8f : Verge(list[j].kind);
                int sub = raised || Mathf.Max(list[i].kind, list[j].kind) == 1 ? 2 : 5;
                float lift = raised ? 0.2f : 0.046f;
                var curve = curves[i];
                Vector2 Out(int qi)
                {
                    var tq = curve[Mathf.Min(qi + 1, curve.Count - 1)] - curve[Mathf.Max(qi - 1, 0)];
                    var nq2 = new Vector2(tq.y, -tq.x).normalized;
                    if (Vector2.Dot(nq2, curve[qi] - node) < 0f) nq2 = -nq2;
                    return nq2;
                }
                for (int q = 0; q < curve.Count - 1; q++)
                {
                    float vw0 = Mathf.Lerp(v0, v1, q / (curve.Count - 1f)), vw1 = Mathf.Lerp(v0, v1, (q + 1f) / (curve.Count - 1f));
                    var p0 = curve[q]; var p1 = curve[q + 1];
                    FlatStrip(sub, p0, p1, p0 + Out(q) * vw0, p1 + Out(q + 1) * vw1, lift, sub == 2 ? 0.5f : 1f / 3f);
                    if (raised) Both(3, V(p0, 0.04f), V(p1, 0.04f), V(p1, 0.2f), V(p0, 0.2f));
                    Both(sub == 5 ? 5 : 3, V(p0 + Out(q) * vw0, -0.32f), V(p1 + Out(q + 1) * vw1, -0.32f), V(p1 + Out(q + 1) * vw1, lift), V(p0 + Out(q) * vw0, lift));
                }
            }
            // zebra crossings across the main arms, just outside the junction
            for (int i = 0; i < n; i++)
            {
                if (list[i].kind != 2) continue;
                var mid = (Lm[i] + Rm[i]) * 0.5f; var di = list[i].d; var ni = new Vector2(-di.y, di.x);
                float half = (Lm[i] - Rm[i]).magnitude * 0.5f;
                // not on or beside our road (its own crossings mark the square there), nor over another crossing
                if (EdgeGap(mid + di * 2f) < 2.5f || !ZebraFree(mid + di * 2f, half)) continue;
                for (float x = -half + 0.5f; x <= half - 0.5f; x += 1.0f)
                {
                    var c0 = mid + di * 0.6f + ni * x; var c1 = mid + di * 3.4f + ni * x;
                    Up(4, V(c0 - ni * 0.25f, 0.07f), V(c0 + ni * 0.25f, 0.07f), V(c1 + ni * 0.25f, 0.07f), 1f);
                    Up(4, V(c0 - ni * 0.25f, 0.07f), V(c1 + ni * 0.25f, 0.07f), V(c1 - ni * 0.25f, 0.07f), 1f);
                }
            }
            junctions++;
        }
        Debug.Log($"City {cityId} streets drawn: {drawn} continuous strips ({drawnM / 1000f:0.0} km) from {segs.Count} segments, {junctions} junctions ({fanned} by fan), {mouths} mouths on our road, {turningHeads} turning heads, {edgeTracks} tracks out of town, {spurs} short spurs left out");

        // ---- the drivable network (StreetNet): the same segments, as nodes and edges, for the navigator and the city's
        // own traffic; and the streets kept free of trees (the trees had grown in the middle of the city's streets)
        {
            var nodeOf = new Dictionary<(int, int), int>();
            var nodes = new List<Vector3>(); var nodeS = new List<float>();
            var eA = new List<int>(); var eB = new List<int>(); var eStart = new List<int>(); var eCount = new List<int>();
            var npts = new List<Vector3>(); var eKind = new List<byte>(); var eHalf = new List<float>(); var eLen = new List<float>(); var eName = new List<string>();
            var clears = new List<ClearRect>(); var beds = new List<ClearRect>();
            int Node(Vector2 p, bool mouth)
            {
                var k = Key(p);
                if (!nodeOf.TryGetValue(k, out int id)) { id = nodes.Count; nodeOf[k] = id; nodes.Add(V(p, 0.05f)); nodeS.Add(-1f); }
                if (mouth && road.ProjectNear(new Vector3(p.x, 0f, p.y), 40f, out float ms, out _)) nodeS[id] = Mathf.Clamp(ms, 0f, road.Length);
                return id;
            }
            foreach (var sg in segs)
            {
                int a = Node(sg.pts[0], sg.roadA), b = Node(sg.pts[sg.pts.Count - 1], sg.roadB);
                if (a != b)
                {
                    eA.Add(a); eB.Add(b); eStart.Add(npts.Count); eKind.Add((byte)sg.kind); eHalf.Add(sg.w); eName.Add(sg.name);
                    foreach (var q in sg.pts) npts.Add(V(q, 0.05f));
                    eCount.Add(sg.pts.Count); eLen.Add(sg.len);
                }
                // no trees on the carriageway, the verges, or a metre and a half beyond them (along the line simplified to
                // within half a metre, so a few long strips stand for the many short steps of a curve)
                float clearHalf = sg.w + Verge(sg.kind) + 2f;
                var simple = Simplify(sg.pts, 0.5f);
                for (int i = 1; i < simple.Count; i++)
                {
                    var p0 = simple[i - 1]; var p1 = simple[i];
                    float seg = Vector2.Distance(p0, p1); if (seg < 0.2f) continue;
                    var d = (p1 - p0) / seg;
                    float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                    clears.Add(new ClearRect { origin = new Vector3(p0.x, 0f, p0.y), yaw = yaw, rect = new Rect(-clearHalf, -clearHalf, 2f * clearHalf, seg + 2f * clearHalf) });
                    float bedHalf = sg.w + Verge(sg.kind) + 0.4f;
                    beds.Add(new ClearRect { origin = new Vector3(p0.x, 0f, p0.y), yaw = yaw, rect = new Rect(-bedHalf, -bedHalf, 2f * bedHalf, seg + 2f * bedHalf) });
                }
            }
            foreach (var (bc, br) in bulbBeds) beds.Add(new ClearRect { origin = new Vector3(bc.x, 0f, bc.y), yaw = 0f, rect = new Rect(-br, -br, 2f * br, 2f * br) });
            RoadBuilder.AddClears(clears);
            RoadBuilder.AddBeds(beds);
            var netGo = new GameObject("StreetNet");
            netGo.transform.SetParent(root, false);
            var sn = netGo.AddComponent<StreetNet>();
            builtNet = sn;
            sn.cityId = cityId;
            sn.nodes = nodes.ToArray(); sn.nodeRoadS = nodeS.ToArray();
            sn.edgeA = eA.ToArray(); sn.edgeB = eB.ToArray(); sn.edgeStart = eStart.ToArray(); sn.edgeCount = eCount.ToArray();
            sn.pts = npts.ToArray(); sn.edgeKind = eKind.ToArray(); sn.edgeHalf = eHalf.ToArray(); sn.edgeLen = eLen.ToArray(); sn.edgeName = eName.ToArray();
            int mouthNodes = 0; foreach (float ms in nodeS) if (ms >= 0f) mouthNodes++;
            float total = 0f; foreach (float l in eLen) total += l;
            Debug.Log($"City {cityId} street network: {nodes.Count} nodes, {eA.Count} edges, {total / 1000f:0.0} km, {mouthNodes} joins with our road, {clears.Count} tree-free strips");
        }
        Debug.Log($"City {cityId} streets: {pieces.Count} pieces, {junctions} junctions, {mouths} mouths on our road");
        if (mb.v.Count == 0) return;
        var asphalt = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/{S.id}_Road_Asphalt.mat");
        var concrete = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/{S.id}_Road_Concrete.mat") ?? asphalt;
        var pavers = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Footpath_Pavers.mat") ?? concrete;
        var kerb = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Kerb.mat") ?? concrete;
        var marking = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Marking.mat") ?? concrete;
        var murrum = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Murrum.mat") ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Shoulder.mat") ?? concrete;
        foreach (var at in avenueCand)
        {
            if (avenueTrees.Count >= 420) break;
            if ((builtNet != null && builtNet.OnStreet(new Vector3(at.x, 0f, at.y), 1.2f)) || EdgeGap(at) < 3f) continue;
            bool inside = false;
            foreach (var b in city.buildings) if (b.poly.Count >= 3 && (b.poly[0] - at).sqrMagnitude < 3600f && Inside(b.poly, at)) { inside = true; break; }
            if (!inside) avenueTrees.Add(at);
        }
        foreach (var cand in poleRuns)
        {
            Vector3? prevTop = null; Vector3 prevAcross = Vector3.zero;
            foreach (var (g0, top, across, prot, foot) in cand)
            {
                // not on any street's carriageway (a cross street at a corner) nor on our road
                if ((builtNet != null && builtNet.OnStreet(g0, 0.4f)) || EdgeGap(foot) < 1.5f) { prevTop = null; continue; }
                poles.Box(0, g0 + Vector3.up * 4.25f, prot, new Vector3(0.22f, 8.5f, 0.22f), Vector2.zero, new Vector2(1f, 4f));
                poles.Box(0, top, prot * Quaternion.Euler(0f, 90f, 0f), new Vector3(0.1f, 0.1f, 1.4f), Vector2.zero, Vector2.one);
                poleFeet.Add(g0); poleCount++;
                if (prevTop.HasValue && (prevTop.Value - top).magnitude < 40f)
                    foreach (float wo in new[] { -0.6f, 0f, 0.6f })
                    {
                        var wa0 = prevTop.Value + prevAcross * wo + Vector3.up * (wo == 0f ? 0.25f : 0.05f);
                        var wb0 = top + across * wo + Vector3.up * (wo == 0f ? 0.25f : 0.05f);
                        var prevW = wa0;
                        for (int sgm = 1; sgm <= 4; sgm++)
                        {
                            float u = sgm / 4f;
                            var pw = Vector3.Lerp(wa0, wb0, u) - Vector3.up * (0.45f * 4f * u * (1f - u));        // the sag
                            WireQuad(prevW - Vector3.up * 0.012f, pw - Vector3.up * 0.012f, pw + Vector3.up * 0.012f, prevW + Vector3.up * 0.012f);
                            prevW = pw;
                        }
                    }
                prevTop = top; prevAcross = across;
            }
        }
        if (poles.v.Count > 0)
        {
            var poleMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Pole.mat") ?? concrete;
            var wireMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Wire.mat") ?? poleMat;
            PutTiled(root, "StreetPoles", $"{S.id}_{cityId}_StreetPoles", poles, new[] { poleMat, wireMat }, ShadowCastingMode.On);   // in 250 m tiles
            var cgo = new GameObject("StreetPoleColliders");
            cgo.transform.SetParent(root, false);
            foreach (var f in poleFeet) { var bc = cgo.AddComponent<BoxCollider>(); bc.center = f + Vector3.up * 4.25f; bc.size = new Vector3(0.24f, 8.5f, 0.24f); }
            Debug.Log($"City {cityId}: {poleCount} electricity poles with their wires along the streets");
        }
        // nothing of the streets on our road's carriageway: a junction's fan or a mouth's corner reaching across it (dark
        // wedges of street over the road at Baidyanath Square) is left out; the 0.4 m a mouth runs on to the edge stays
        int offRoad = mb.DropWhere(c => road.ProjectNear(c, 40f, out float ps, out float pl) && ps >= 0f && ps <= road.Length
                                        && Mathf.Abs(pl) < road.HalfWidthAt(ps) - 0.6f);
        Debug.Log($"City {cityId}: {offRoad} street triangles taken off our carriageway, {zebraC.Count} zebra crossings");
        {
            // the steep street surfaces (bitumen and concrete): a triangle tilted more than 1 in 8, grouped by 40 m cells
            var worst = new Dictionary<(int, int), (float slope, Vector3 at)>();
            int steep = 0;
            for (int sub = 0; sub < 2; sub++)
                for (int i = 0; i + 2 < mb.t[sub].Count; i += 3)
                {
                    Vector3 a = mb.v[mb.t[sub][i]], b = mb.v[mb.t[sub][i + 1]], c = mb.v[mb.t[sub][i + 2]];
                    var nrm = Vector3.Cross(b - a, c - a);
                    if (nrm.sqrMagnitude < 1e-6f) continue;
                    nrm.Normalize();
                    float slope = Mathf.Sqrt(Mathf.Max(0f, 1f - nrm.y * nrm.y)) / Mathf.Max(0.05f, Mathf.Abs(nrm.y));
                    if (slope < 0.125f) continue;
                    steep++;
                    var ctr = (a + b + c) / 3f;
                    var key = (Mathf.FloorToInt(ctr.x / 40f), Mathf.FloorToInt(ctr.z / 40f));
                    if (!worst.TryGetValue(key, out var w0) || w0.slope < slope) worst[key] = (slope, ctr);
                }
            var top = new List<(float slope, Vector3 at)>(worst.Values);
            top.Sort((x, y) => y.slope.CompareTo(x.slope));
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < Mathf.Min(10, top.Count); k++)
            {
                road.ProjectNear(top[k].at, 400f, out float ts, out float tl);
                sb.Append($" [{top[k].slope * 100f:0}% at s={ts:0} lat={tl:0} ({top[k].at.x:0},{top[k].at.z:0})]");
            }
            Debug.Log($"STREETGRADE {cityId}: {steep} street triangles steeper than 1 in 8, in {worst.Count} places; worst:{sb}");
        }
        // in 250 m tiles (the whole city's streets, 272k triangles, had been drawn whole by every camera)
        PutTiled(root, "Streets", $"{S.id}_{cityId}_Streets", mb, new[] { asphalt, concrete, pavers, kerb, marking, murrum }, ShadowCastingMode.Off);
    }

    // ------------------------------------------------------------------ buildings

    static float Area(List<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.x * r.y - r.x * q.y; }
        return a * 0.5f;
    }

    static bool Inside(List<Vector2> poly, Vector2 pt)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].y > pt.y) != (poly[j].y > pt.y) && pt.x < (poly[j].x - poly[i].x) * (pt.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
        return c;
    }

    /// <summary>Ear clipping for a simple counter-clockwise polygon; returns index triples.</summary>
    static List<int> Triangulate(List<Vector2> p)
    {
        var idx = new List<int>(); for (int i = 0; i < p.Count; i++) idx.Add(i);
        var tris = new List<int>();
        int guard = 0;
        while (idx.Count > 3 && guard++ < 5000)
        {
            bool cut = false;
            for (int k = 0; k < idx.Count; k++)
            {
                int i0 = idx[(k + idx.Count - 1) % idx.Count], i1 = idx[k], i2 = idx[(k + 1) % idx.Count];
                var a = p[i0]; var b = p[i1]; var c = p[i2];
                if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 0f) continue;      // reflex
                bool any = false;
                foreach (int j in idx)
                {
                    if (j == i0 || j == i1 || j == i2) continue;
                    if (PointInTri(p[j], a, b, c)) { any = true; break; }
                }
                if (any) continue;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                idx.RemoveAt(k); cut = true; break;
            }
            if (!cut) break;
        }
        if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
        return tris;
    }

    static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static int Buildings(Transform root, string cityId, RealPlan.City city, float yFlat, float s0, float s1, System.Func<Vector3, Vector3, bool> free, List<Rect> treeClear)
    {
        // named places: signboards on the building they are in (or the nearest within 15 m)
        var signs = new Dictionary<int, (int cell, string type, string religion)>();
        // the buildings in chunks of 200 m (each its own meshes: only what is in view is drawn)
        var chunks = new Dictionary<(int, int), (Mesh4 mb, Mesh4[] plain)>();
        Mesh4 mb = null; Mesh4[] plain = null;          // the chunk of the building being made: 0 atlas facades, 1 roofs, 2 signs
        var kept = new List<RealPlan.Building>();
        int onStreets = 0;
        foreach (var b in city.buildings)
        {
            var poly = new List<Vector2>(b.poly);
            if (poly.Count > 3 && (poly[0] - poly[poly.Count - 1]).sqrMagnitude < 0.01f) poly.RemoveAt(poly.Count - 1);
            if (poly.Count < 3) continue;
            float area = Area(poly);
            if (area < 0f) { poly.Reverse(); area = -area; }
            if (area < 18f || area > 25000f) continue;
            var c = Vector2.zero; foreach (var q in poly) c += q; c /= poly.Count;
            if (!NearOurRoad(c, s0, s1, out _, out _)) continue;
            bool clear = true;
            foreach (var q in poly)
            {
                road.Project(new Vector3(q.x, 0f, q.y), out float qs, out float ql);
                if (Mathf.Abs(ql) < road.HalfWidthAt(qs) + 2.6f && qs > -5f && qs < road.Length + 5f) { clear = false; break; }   // keeps the footpath free
            }
            if (!clear || !free(new Vector3(c.x, yFlat, c.y), Vector3.zero)) continue;
            // not in the river valley under our bridge (the game's river is wider and straighter than the real one)
            if (InRiver(poly)) continue;
            // never across a street (a mapped building drawn over a lane, a filled lot that reached into one)
            if (OverStreet(poly)) { onStreets++; continue; }
            b.poly = poly;
            kept.Add(b);
            TownBuilder.ClaimPoly(poly);
        }
        for (int pi = 0; pi < city.places.Count && pi < 48; pi++)
        {
            var pl = city.places[pi];
            int best = -1; float bd = 15f;
            for (int i = 0; i < kept.Count; i++)
            {
                if (Inside(kept[i].poly, pl.xy)) { best = i; break; }
                foreach (var q in kept[i].poly) { float d = Vector2.Distance(q, pl.xy); if (d < bd) { bd = d; best = i; } }
            }
            if (best >= 0 && !signs.ContainsKey(best)) signs[best] = (pi, pl.type, pl.religion);
        }

        int constructionLeft = 2;
        kitFromMap = 0;
        for (int bi = 0; bi < kept.Count; bi++)
        {
            var b = kept[bi];
            var poly = b.poly;
            float area = Area(poly);
            var c = Vector2.zero; foreach (var q in poly) c += q; c /= poly.Count;
            road.ProjectNear(new Vector3(c.x, 0f, c.y), Corridor + 60f, out float cs, out float clat);
            float toRoad = Mathf.Abs(clat) - road.HalfWidthAt(Mathf.Clamp(cs, 0f, road.Length));
            // the side it faces: its own street (the one the plot was laid along, else the nearest street or our road)
            var faceDir = b.front != Vector2.zero ? b.front.normalized : FaceTowards(c, out _);
            var ck = ChunkOf(chunks, c);
            mb = ck.mb; plain = ck.plain;
            int levels = b.levels > 0 ? b.levels
                : b.kind == "house" || b.kind == "hut" || b.kind == "shed" || b.kind == "garage" ? 1
                : b.kind == "apartments" ? 4 + rnd.Next(4)
                : area > 600f ? 2 + rnd.Next(3) : toRoad < 40f ? 1 + rnd.Next(3) : 1 + rnd.Next(2);
            float G = 3.6f, F = 3.0f, top = G + (levels - 1) * F;
            float y = float.MaxValue;
            foreach (var q in poly) y = Mathf.Min(y, Ground(q));
            y -= 0.05f;
            // the walls' style by the building (Art/Town/wall_tile_0..7): towers in glass, cladding and office fins, the
            // blocks of flats with balconies and windows, houses in plaster, brick and grilled windows
            bool commercial = b.zone != null ? b.zone == "commercial"
                : b.kind == "retail" || b.kind == "commercial" || b.kind == "shop" || b.kind == "office" || (toRoad < 45f && b.kind != "house" && b.kind != "apartments" && b.kind != "residential");
            int[] styles = commercial ? (levels >= 4 ? new[] { 3, 1, 4, 7 } : new[] { 1, 4, 5, 7, 0 })
                         : levels >= 4 ? new[] { 2, 0, 6, 7 } : new[] { 0, 6, 5, 2 };
            int wallStyle = styles[rnd.Next(styles.Length)], facade = rnd.Next(16);
            bool hasSign = signs.TryGetValue(bi, out var sign);
            bool special = hasSign && sign.type == "place_of_worship";

            // a real footprint near our road that one of the downloaded buildings fits (its photographed facade instead of
            // the drawn one), turned so its front faces our road
            if (!special && kitFromMap < MaxKitFromMap && toRoad < 90f && KitForFootprint(poly, levels, toRoad))
            {
                kitFromMap++;
                AddClear(treeClear, poly);
                continue;
            }
            // construction site instead of a finished building: near the road, medium size
            if (!special && constructionLeft > 0 && toRoad < 70f && toRoad > 10f && area > 150f && area < 900f && rnd.NextDouble() < 0.08
                && Construction(root, poly, Mathf.Max(levels, 3), constructionLeft == 2))
            {
                constructionLeft--;
                AddClear(treeClear, poly);
                continue;
            }

            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var e = poly[(i + 1) % poly.Count];
                float len = Vector2.Distance(a, e); if (len < 0.3f) continue;
                // counter-clockwise footprint: the outside is to the right of a -> e
                var mid = (a + e) * 0.5f;
                var outward = new Vector2(e.y - a.y, a.x - e.x).normalized;
                bool front = Vector2.Dot(outward, faceDir) > 0.6f;
                Vector3 A(float h) => new Vector3(a.x, y + h, a.y);
                Vector3 E(float h) => new Vector3(e.x, y + h, e.y);
                if (front)
                {
                    // detailed facade: one atlas cell per bay and floor, shops on the ground floor
                    int bays = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
                    for (int k = 0; k < bays; k++)
                    {
                        var p0 = Vector2.Lerp(a, e, k / (float)bays); var p1 = Vector2.Lerp(a, e, (k + 1f) / bays);
                        Vector3 P0(float h) => new Vector3(p0.x, y + h, p0.y);
                        Vector3 P1(float h) => new Vector3(p1.x, y + h, p1.y);
                        // the ground floor: shops in the market zone, a house's door and window elsewhere
                        var g = special ? Cell(0, 7) : commercial ? Cell(rnd.Next(16) % 8, 2 + rnd.Next(2)) : Cell(rnd.Next(8), 6);
                        // counter-clockwise footprint: seen from outside, a -> e runs left to right (e is bottom-right)
                        mb.Quad(0, P1(0f), P0(0f), P0(G), P1(G), g.min, g.max);
                        for (int f = 1; f < levels; f++)
                        {
                            var fc = Cell(facade % 8, facade / 8);
                            mb.Quad(0, P1(G + (f - 1) * F), P0(G + (f - 1) * F), P0(G + f * F), P1(G + f * F), fc.min, fc.max);
                        }
                    }
                    if (hasSign && signMat != null && sign.cell >= 0)
                    {
                        // the real name of the shop / place on a board over the ground floor
                        var o = new Vector3(outward.x, 0f, outward.y) * 0.08f;
                        float bw = Mathf.Min(len - 0.4f, 6f);
                        var m0 = Vector2.Lerp(a, e, 0.5f - bw / len * 0.5f); var m1 = Vector2.Lerp(a, e, 0.5f + bw / len * 0.5f);
                        int col = sign.cell % 4, row = sign.cell / 4;
                        var uv0 = new Vector2(col / 4f, 1f - (row + 1) / 12f); var uv1 = new Vector2((col + 1) / 4f, 1f - row / 12f);
                        mb.Quad(2, new Vector3(m1.x, y + G - 0.15f, m1.y) + o, new Vector3(m0.x, y + G - 0.15f, m0.y) + o,
                                   new Vector3(m0.x, y + G + 0.95f, m0.y) + o, new Vector3(m1.x, y + G + 0.95f, m1.y) + o, uv0, uv1);
                        sign.cell = -1;
                    }
                }
                else
                {
                    plain[wallStyle].Quad(0, E(0f), A(0f), A(top), E(top), new Vector2(0f, 0f), new Vector2(len / 4f, top / 3f));
                }
                plain[wallStyle].Quad(0, E(-2.5f), A(-2.5f), A(0f), E(0f), Vector2.zero, new Vector2(len / 4f, 0.18f));    // plinth (the slab band)
                plain[wallStyle].Quad(0, E(top), A(top), A(top + 0.6f), E(top + 0.6f), Vector2.zero, new Vector2(len / 4f, 0.2f));   // parapet
            }
            foreach (var tri in Chunks(Triangulate(poly), 3))
                mb.Tri(1, new Vector3(poly[tri[0]].x, y + top + 0.02f, poly[tri[0]].y), new Vector3(poly[tri[2]].x, y + top + 0.02f, poly[tri[2]].y),
                          new Vector3(poly[tri[1]].x, y + top + 0.02f, poly[tri[1]].y), 0.25f);
            if (special) Spire(mb, c, y + top, sign.religion, Mathf.Sqrt(area) * 0.35f);
            else if (levels >= 2 && rnd.NextDouble() < 0.45)
            {
                var tank = new Vector3(c.x, y + top + 0.6f, c.y);
                mb.Box(1, tank + Vector3.up * 0.6f, Quaternion.identity, new Vector3(1.2f, 1.2f, 1.2f), Vector2.zero, new Vector2(0.3f, 0.3f));   // water tank
            }
            AddClear(treeClear, poly);
        }

        var holder = new GameObject("BuildingChunks").transform;
        holder.SetParent(root, false);
        foreach (var kv in chunks)
        {
            string tag = $"{kv.Key.Item1}_{kv.Key.Item2}";
            var chunk = new GameObject("Chunk_" + tag).transform; chunk.SetParent(holder, false);
            var rs = new List<Renderer>();
            if (kv.Value.mb.v.Count > 0)
            {
                var go = new GameObject("Buildings");
                go.transform.SetParent(chunk, false);
                var mesh = kv.Value.mb.Save($"{S.id}_{cityId}_Buildings_{tag}");
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r0 = go.AddComponent<MeshRenderer>(); r0.sharedMaterials = new[] { atlas, roof, signMat != null ? signMat : atlas }; rs.Add(r0);
                var facadeCollider = new GameObject("FacadeCollider"); facadeCollider.transform.SetParent(chunk, false);
                facadeCollider.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            for (int k = 0; k < kv.Value.plain.Length; k++)
            {
                if (kv.Value.plain[k].v.Count == 0) continue;
                var w = new GameObject("Walls" + k);
                w.transform.SetParent(chunk, false);
                var wm = kv.Value.plain[k].Save($"{S.id}_{cityId}_Walls{k}_{tag}");
                w.AddComponent<MeshFilter>().sharedMesh = wm;
                var r1 = w.AddComponent<MeshRenderer>(); r1.sharedMaterial = walls[k]; rs.Add(r1);
                w.AddComponent<MeshCollider>().sharedMesh = wm;                         // the bus cannot drive through houses
            }
            // far chunks are not drawn at all (a 200 m chunk under 3 % of the screen's height: about 3 km off)
            if (rs.Count > 0) { var lg = chunk.gameObject.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(0.03f, rs.ToArray()) }); lg.RecalculateBounds(); }
        }
        Debug.Log($"City {cityId}: buildings in {chunks.Count} chunks");
        Debug.Log($"City {cityId}: {onStreets} footprints left out (they stood on a street)");
        return kept.Count;
    }

    static IEnumerable<int[]> Chunks(List<int> l, int n) { for (int i = 0; i + n <= l.Count; i += n) yield return new[] { l[i], l[i + 1], l[i + 2] }; }

    static void AddClear(List<Rect> clear, List<Vector2> poly)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var q in poly) { x0 = Mathf.Min(x0, q.x); y0 = Mathf.Min(y0, q.y); x1 = Mathf.Max(x1, q.x); y1 = Mathf.Max(y1, q.y); }
        clear.Add(Rect.MinMaxRect(x0 - 2f, y0 - 2f, x1 + 2f, y1 + 2f));
    }

    /// <summary>The top of a place of worship: a shikhara (temple), a dome with minarets (mosque), a stupa (Buddhist).</summary>
    static void Spire(Mesh4 mb, Vector2 c, float baseY, string religion, float size)
    {
        size = Mathf.Clamp(size, 2.5f, 8f);
        var centre = new Vector3(c.x, baseY, c.y);
        var saffron = Cell(0, 7);
        if (religion == "muslim")
        {
            for (int k = 0; k < 6; k++) mb.Box(0, centre + Vector3.up * (size * 0.3f + k * size * 0.12f), Quaternion.Euler(0f, k * 15f, 0f), new Vector3(size * (1f - k * 0.14f), size * 0.12f, size * (1f - k * 0.14f)), Cell(4, 4).min, Cell(4, 4).max);
            foreach (var o in new[] { new Vector3(1, 0, 1), new Vector3(-1, 0, -1) })
                mb.Box(0, centre + o * size * 0.55f + Vector3.up * size, Quaternion.identity, new Vector3(0.5f, size * 2f, 0.5f), Cell(4, 4).min, Cell(4, 4).max);
        }
        else if (religion == "buddhist")
        {
            for (int k = 0; k < 7; k++) mb.Box(0, centre + Vector3.up * (k * size * 0.11f), Quaternion.Euler(0f, k * 12f, 0f), new Vector3(size * (1.2f - k * 0.15f), size * 0.11f, size * (1.2f - k * 0.15f)), Cell(4, 4).min, Cell(4, 4).max);
        }
        else
        {
            for (int k = 0; k < 8; k++) mb.Box(0, centre + Vector3.up * (k * size * 0.22f), Quaternion.Euler(0f, 45f * (k % 2), 0f), new Vector3(size * (1f - k * 0.11f), size * 0.22f, size * (1f - k * 0.11f)), saffron.min, saffron.max);
        }
    }

    // ------------------------------------------------------------------ construction

    /// <summary>Metres beyond our road's paved edge (negative on it).</summary>
    static float RoadGap(Vector2 p)
    {
        if (!road.ProjectNear(new Vector3(p.x, 0f, p.y), 200f, out float ps, out float pl)) return 1e6f;
        return Mathf.Abs(pl) - road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length));
    }

    /// <summary>Off every street's carriageway and verge and 1.5 m clear of our road.</summary>
    static bool OffTheRoads(Vector2 p)
    {
        if (RoadGap(p) < 1.5f) return false;
        return builtNet == null || !builtNet.Nearest(new Vector3(p.x, 0f, p.y), 30f, out int e, out _, out float across, out _) || across > builtNet.edgeHalf[e] + Verge(builtNet.edgeKind[e]) + 0.4f;
    }

    /// <summary>
    /// A building going up on its footprint: the concrete frame and slabs, bamboo scaffolding and green net on its two long
    /// faces, a blue tin barricade round it, the board, and (withCrane) a tower crane behind it with its jib over the site.
    /// All of it in the building's own frame (along its longest side) and on the real ground. The barricade keeps off every
    /// street and our road (drawn closer in where needed); a footprint too close for that is not made a site (false); the
    /// crane stands on the side away from the nearest road with its jib pointing away from it, or there is none. (Laid out on
    /// a world-aligned box round a turned building, with the crane always east of it and its jib west, the barricade, the
    /// scaffolding and the crane had stood out on the street and the road.)
    /// </summary>
    static bool Construction(Transform root, List<Vector2> poly, int floors, bool withCrane)
    {
        // the building's frame: its longest side
        Vector2 ax = Vector2.right; float longest = 0f;
        for (int i = 0; i < poly.Count; i++) { var d = poly[(i + 1) % poly.Count] - poly[i]; if (d.sqrMagnitude > longest) { longest = d.sqrMagnitude; ax = d.normalized; } }
        var ay = new Vector2(-ax.y, ax.x);
        float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
        var c0 = poly[0];
        foreach (var q in poly) { float u = Vector2.Dot(q - c0, ax), v = Vector2.Dot(q - c0, ay); u0 = Mathf.Min(u0, u); u1 = Mathf.Max(u1, u); v0 = Mathf.Min(v0, v); v1 = Mathf.Max(v1, v); }
        var c = c0 + ax * ((u0 + u1) * 0.5f) + ay * ((v0 + v1) * 0.5f);
        float hu = (u1 - u0) * 0.5f, hv = (v1 - v0) * 0.5f;
        Vector2 At(float u, float v) => c + ax * u + ay * v;
        bool RectClear(float mu, float mv)
        {
            for (int i = -2; i <= 2; i++)
                foreach (float sv in new[] { -1f, 1f })
                    if (!OffTheRoads(At(i * mu * 0.5f, sv * mv)) || !OffTheRoads(At(sv * mu, i * mv * 0.5f))) return false;
            return true;
        }
        // the barricade 1.6 m out, drawn in to 0.4 m where a street or the road is near; none at all: no site here
        float margin = 1.6f;
        while (margin >= 0.4f && !RectClear(hu + margin, hv + margin)) margin -= 0.4f;
        if (margin < 0.4f) return false;
        float gy = Ground(c);
        var rot = Quaternion.LookRotation(new Vector3(ax.x, 0f, ax.y));          // local z along the building's long side
        Vector3 P(float u, float v, float h) { var q = At(u, v); return new Vector3(q.x, gy + h, q.y); }

        var site = new GameObject("ConstructionSite").transform;
        site.SetParent(root, false);
        var frame = new Mesh4(1); var sc = new Mesh4(1); var nt = new Mesh4(1);
        const float F = 3.1f;
        int built = floors - 1;
        for (float u = -hu + 0.3f; u <= hu; u += 4f)
            for (float v = -hv + 0.3f; v <= hv; v += 4f)
                frame.Box(0, P(u, v, floors * F * 0.5f), rot, new Vector3(0.35f, floors * F, 0.35f), Vector2.zero, Vector2.one);       // columns
        for (int f = 1; f <= built; f++)
            frame.Box(0, P(0f, 0f, f * F), rot, new Vector3(hv * 2f, 0.2f, hu * 2f), Vector2.zero, Vector2.one);                         // slabs
        // bamboo scaffolding and the green safety net on the two long faces, within the barricade
        float so = Mathf.Min(0.8f, margin - 0.2f);
        foreach (float sv in new[] { -1f, 1f })
        {
            for (float u = -hu - so; u <= hu + so; u += 1.6f)
                sc.Box(0, P(u, sv * (hv + so), floors * F * 0.5f), rot, new Vector3(0.08f, floors * F, 0.08f), Vector2.zero, Vector2.one);
            for (int f = 1; f <= floors; f++)
                sc.Box(0, P(0f, sv * (hv + so), f * F - 0.2f), rot, new Vector3(0.07f, 0.07f, hu * 2f + so * 2f), Vector2.zero, Vector2.one);
            Vector3 a0 = P(-hu - so, sv * (hv + so + 0.1f), F), a1 = P(hu + so, sv * (hv + so + 0.1f), F);
            Vector3 b0 = P(-hu - so, sv * (hv + so + 0.1f), floors * F), b1 = P(hu + so, sv * (hv + so + 0.1f), floors * F);
            nt.Quad(0, a1, a0, b0, b1, Vector2.zero, Vector2.one); nt.Quad(0, a0, a1, b1, b0, Vector2.zero, Vector2.one);
        }
        // the blue tin barricade round the site, and the board on the side nearest a road
        var bar = new Mesh4(1);
        float bu = hu + margin, bv = hv + margin;
        foreach (float sv in new[] { -1f, 1f })
        {
            bar.Box(0, P(0f, sv * bv, 1f), rot, new Vector3(0.05f, 2f, bu * 2f), Vector2.zero, Vector2.one);
            bar.Box(0, P(sv * bu, 0f, 1f), rot, new Vector3(bv * 2f, 2f, 0.05f), Vector2.zero, Vector2.one);
        }
        Put(site, "Frame", frame, concrete, true);
        Put(site, "Scaffolding", sc, bamboo, false);
        Put(site, "SafetyNet", nt, net, false);
        Put(site, "Barricade", bar, tin, true);
        // which way the nearest road is (across the building's frame): the board faces it, the crane stands away from it
        float towardRoad = RoadGap(At(0f, bv + 3f)) < RoadGap(At(0f, -bv - 3f)) ? 1f : -1f;
        if (builtNet != null && builtNet.Nearest(new Vector3(c.x, 0f, c.y), 80f, out _, out _, out _, out var on))
            towardRoad = Vector2.Dot(new Vector2(on.x - c.x, on.z - c.y), ay) >= 0f ? 1f : -1f;
        var board = new GameObject("Board").transform; board.SetParent(site, false);
        board.SetPositionAndRotation(P(0f, towardRoad * (bv + 0.06f), 1.3f), Quaternion.LookRotation(new Vector3(-ay.x, 0f, -ay.y) * towardRoad));
        TownBuilder.Board(board, Vector3.zero, "work_construction", 2.6f, 1.4f, true);
        if (withCrane)
        {
            // behind the building, the jib reaching back over the site (never out over a road)
            float H = floors * F + 12f, back = -towardRoad;
            var foot = At(0f, back * (hv + margin + 2.5f));
            var tip = foot - ay * back * 23f;                                     // the jib reaches 22 m: all of it checked
            bool ok = OffTheRoads(foot) && OffTheRoads(At(0f, back * (hv + margin + 4.5f)));
            for (float t = 0f; t <= 1f && ok; t += 0.1f) ok = OffTheRoads(Vector2.Lerp(foot, tip, t));
            if (ok)
            {
                var cr = new Mesh4(1);
                var fp = new Vector3(foot.x, Ground(foot), foot.y);
                var jibDir = new Vector3(tip.x - foot.x, 0f, tip.y - foot.y).normalized;
                var jrot = Quaternion.LookRotation(jibDir);
                cr.Box(0, fp + Vector3.up * H * 0.5f, jrot, new Vector3(1.4f, H, 1.4f), Vector2.zero, Vector2.one);                         // tower
                cr.Box(0, fp + Vector3.up * H + jibDir * 9f, jrot, new Vector3(1.1f, 1.1f, 26f), Vector2.zero, Vector2.one);              // jib
                cr.Box(0, fp + Vector3.up * (H - 0.3f) - jibDir * 7f, jrot, new Vector3(2f, 1.6f, 3f), Vector2.zero, Vector2.one);        // counterweight
                cr.Box(0, fp + Vector3.up * (H + 2.5f), jrot, new Vector3(0.5f, 5f, 0.5f), Vector2.zero, Vector2.one);                    // mast top
                Put(site, "Crane", cr, crane, true);
            }
        }
        return true;
    }

    /// <summary>The pier numbers (PierNumbers) in one mesh: no shadow, no collider.</summary>
    static void PutNumbers(Transform parent, string name, Mesh4 m)
    {
        var mat = RoadBuilder.Streamer != null ? RoadBuilder.Streamer.assets.pierNumbers : null;
        if (m.v.Count == 0 || mat == null) return;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = m.Save($"{S.id}_{parent.parent.name}_{name}_{parent.GetSiblingIndex()}");
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>
    /// A city-wide mesh in tiles of `cell` metres, each its own object named as the whole was, under a parent of that name,
    /// so a camera draws only the tiles in its view and reach (a mesh for the whole city had been drawn whole by every
    /// camera that saw a corner of it). Each tile's mesh is saved as assetName_x_z. Returns the parent.
    /// </summary>
    static Transform PutTiled(Transform parent, string name, string assetName, Mesh4 m, Material[] mats, ShadowCastingMode shadows, float cell = 250f)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(parent, false);
        var tiles = new Dictionary<(int, int), (Mesh4 mesh, Dictionary<int, int> map)>();
        for (int sub = 0; sub < m.t.Length; sub++)
            for (int i = 0; i + 2 < m.t[sub].Count; i += 3)
            {
                int a = m.t[sub][i], b = m.t[sub][i + 1], c = m.t[sub][i + 2];
                var ctr = (m.v[a] + m.v[b] + m.v[c]) / 3f;
                var key = (Mathf.FloorToInt(ctr.x / cell), Mathf.FloorToInt(ctr.z / cell));
                if (!tiles.TryGetValue(key, out var e)) { e = (new Mesh4(m.t.Length), new Dictionary<int, int>()); tiles[key] = e; }
                for (int k = 0; k < 3; k++)
                {
                    int vi = k == 0 ? a : k == 1 ? b : c;
                    if (!e.map.TryGetValue(vi, out int ni)) { ni = e.mesh.v.Count; e.mesh.v.Add(m.v[vi]); e.mesh.uv.Add(vi < m.uv.Count ? m.uv[vi] : Vector2.zero); e.map[vi] = ni; }
                    e.mesh.t[sub].Add(ni);
                }
            }
        foreach (var kv in tiles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder, false);
            go.AddComponent<MeshFilter>().sharedMesh = kv.Value.mesh.Save($"{assetName}_{kv.Key.Item1}_{kv.Key.Item2}");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows;
        }
        return holder;
    }

    static void Put(Transform parent, string name, Mesh4 m, Material mat, bool collider)
    {
        if (m.v.Count == 0) return;
        // a big city-wide mesh (a viaduct, the flyovers) in 250 m tiles, so the phone's cameras draw only what they see
        int tris = 0;
        foreach (var tl in m.t) tris += tl.Count / 3;
        if (tris > 20000)
        {
            var holder = PutTiled(parent, name, $"{S.id}_{parent.parent.name}_{name}_{parent.GetSiblingIndex()}", m, new[] { mat }, ShadowCastingMode.On);
            if (collider) foreach (var tmf in holder.GetComponentsInChildren<MeshFilter>()) tmf.gameObject.AddComponent<MeshCollider>().sharedMesh = tmf.sharedMesh;
            return;
        }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mesh = m.Save($"{S.id}_{parent.parent.name}_{name}_{parent.GetSiblingIndex()}");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    /// <summary>Road works on the footpath beside the bus's road: cones, barricades, a sand heap and a board.</summary>
    static void RoadWorks(Transform root, bool start, float y, float s0, float s1)
    {
        float s = Mathf.Lerp(s0, s1, start ? 0.55f : 0.45f);
        var work = new GameObject("RoadWorks").transform;
        work.SetParent(root, false);
        var m = new Mesh4(1); var sand = new Mesh4(1);
        for (int k = 0; k < 9; k++)
        {
            road.PoseAt(s + k * 2.5f, road.HalfWidthAt(s) + 0.4f, out var p, out var r);
            p.y = Ground(new Vector2(p.x, p.z));
            m.Box(0, p + Vector3.up * 0.35f, r, new Vector3(0.35f, 0.7f, 0.35f), Vector2.zero, Vector2.one);
        }
        road.PoseAt(s + 10f, road.HalfWidthAt(s) + 3.5f, out var sp, out var sr);
        sand.Box(0, sp + Vector3.up * 0.4f, sr * Quaternion.Euler(0f, 20f, 0f), new Vector3(3f, 0.8f, 2.2f), Vector2.zero, Vector2.one);
        Put(work, "Cones", m, cone, false);
        Put(work, "Sand", sand, bamboo, false);
        road.PoseAt(s - 6f, road.HalfWidthAt(s) + 1.6f, out var bp, out var br);
        var board = new GameObject("Board").transform; board.SetParent(work, false);
        board.SetPositionAndRotation(bp + Vector3.up * 1.4f, br);
        TownBuilder.Board(board, Vector3.zero, "work_road", 1.8f, 1.0f, true);
    }

    /// <summary>Nagpur Metro (Orange line along Wardha Road): piers beside the road and the viaduct above, the last spans still being built.</summary>
    static void Metro(Transform root, float y)
    {
        var m = new Mesh4(1); var sc = new Mesh4(1);
        float s0 = 120f, s1 = S.cityStart - 60f;
        int n = 0;
        Vector3 prevTop = Vector3.zero; bool has = false;
        for (float s = s0; s < s1; s += 30f, n++)
        {
            float lat = -(road.HalfWidthAt(s) + 6.5f);
            road.PoseAt(s, lat, out var p, out var r);
            p.y = y;
            m.Box(0, p + Vector3.up * 5f, r, new Vector3(1.8f, 10f, 1.8f), Vector2.zero, Vector2.one);                   // pier
            m.Box(0, p + Vector3.up * 10.4f, r, new Vector3(4.2f, 0.9f, 2.2f), Vector2.zero, Vector2.one);               // pier cap
            var top = p + Vector3.up * 11.6f;
            bool unfinished = s > s1 - 100f;
            if (has && !unfinished)
            {
                var mid = (prevTop + top) * 0.5f; var dir = top - prevTop;
                m.Box(0, mid, Quaternion.LookRotation(dir), new Vector3(5.5f, 1.8f, dir.magnitude), Vector2.zero, Vector2.one);   // box girder
            }
            else if (has)
            {
                for (float k = 0f; k < 1f; k += 0.2f)                                                                         // falsework
                    sc.Box(0, Vector3.Lerp(prevTop, top, k) - Vector3.up * 5.8f, r, new Vector3(0.1f, 11.6f, 0.1f), Vector2.zero, Vector2.one);
            }
            prevTop = top; has = true;
        }
        Put(root, "Metro", m, concrete, true);
        Put(root, "MetroFalsework", sc, bamboo, false);
    }

    // ------------------------------------------------------------------ real metro, flyovers, chowks, landmarks

    /// <summary>
    /// Where a viaduct's or a flyover's column stands, given its spot p and the deck's direction: there, unless that is on
    /// a town street's carriageway (the satnav sends the bus down those streets; 105 columns had stood in them in Nagpur).
    /// Then as the real metro builds it:
    ///   - the deck running along a wide street: the column in the street's middle on a kerbed island (traffic passes on
    ///     both sides),
    ///   - along a narrow street: a C-column at the street's edge on the deck's side, its short arm out under the deck,
    ///   - the deck crossing the street: the column moved along the deck to the street's far edge (the deck spans the
    ///     street; no portal frames - in a row along a street they had made a cage of beams over the road).
    /// Nothing is left on a street; with no place found the deck spans on to the next column.
    /// </summary>
    static List<Vector3> PierFeet(Vector3 p, float gy, float armY, Mesh4 mk, ref int moved, Vector3 deckDir)
    {
        var feet = new List<Vector3> { p };
        if (builtNet == null || !builtNet.Nearest(new Vector3(p.x, 0f, p.z), 25f, out int se, out float sAlong, out float sAcross, out _)
            || Mathf.Abs(sAcross) >= builtNet.edgeHalf[se] + 0.9f) return feet;
        builtNet.PoseOn(se, sAlong, out var sp, out var sdir);
        sdir.y = 0f; sdir.Normalize(); deckDir.y = 0f;
        if (deckDir.sqrMagnitude < 1e-4f) deckDir = sdir; else deckDir.Normalize();
        var nrm = new Vector3(sdir.z, 0f, -sdir.x);
        float half = builtNet.edgeHalf[se];
        moved++;
        feet.Clear();
        if (Mathf.Abs(Vector3.Dot(sdir, deckDir)) > 0.8f)
        {
            if (half >= 5.5f)
            {
                var c = new Vector3(sp.x, gy, sp.z);
                mk.Box(0, c + Vector3.up * 0.12f, Quaternion.LookRotation(sdir), new Vector3(1.9f, 0.25f, 5.0f), Vector2.zero, Vector2.one);   // the island
                feet.Add(c);
                if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(p.x, p.z)) > 0.5f)
                {
                    var a = c + Vector3.up * armY; var b = new Vector3(p.x, gy + armY, p.z);
                    mk.Box(0, (a + b) * 0.5f, Quaternion.LookRotation((b - a).normalized), new Vector3(1.3f, 1.2f, (b - a).magnitude + 1.2f), Vector2.zero, Vector2.one);
                }
                return feet;
            }
            float side = Vector3.Dot(p - sp, nrm) >= 0f ? 1f : -1f;
            var f = new Vector3(sp.x, gy, sp.z) + nrm * side * (half + 1.3f);
            if (builtNet.OnStreet(new Vector3(f.x, 0f, f.z), 0.6f)) return feet;
            feet.Add(f);
            var a2 = f + Vector3.up * armY; var b2 = new Vector3(p.x, gy + armY, p.z);
            mk.Box(0, (a2 + b2) * 0.5f, Quaternion.LookRotation((b2 - a2).normalized), new Vector3(1.3f, 1.2f, (b2 - a2).magnitude + 1.2f), Vector2.zero, Vector2.one);
            return feet;
        }
        // the deck crosses the street: along the deck to the nearer point off the carriageway
        for (float t = 1f; t <= 18f; t += 1f)
            foreach (float dirSign in new[] { 1f, -1f })
            {
                var q = p + deckDir * dirSign * t;
                if (!builtNet.OnStreet(new Vector3(q.x, 0f, q.z), 1.0f)) { feet.Add(new Vector3(q.x, gy, q.z)); return feet; }
            }
        return feet;
    }

    /// <summary>Lateral position for a pier near our road: in the median if the road is divided there, otherwise null (span over).</summary>
    static Vector3? PierSpot(Vector3 p)
    {
        road.Project(p, out float s, out float lat);
        if (s < -5f || s > road.Length + 5f) return p;
        float half = road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length));
        if (Mathf.Abs(lat) > half + 1.2f) return p;
        float med = road.MedianAt(Mathf.Clamp(s, 0f, road.Length)) * 0.5f;
        if (med < 0.5f) return null;
        road.PoseAt(s, 0f, out var c, out _);
        return new Vector3(c.x, p.y, c.z);
    }

    /// <summary>
    /// An elevated line (metro viaduct, flyover) that runs along our road - roughly parallel, within the road's width plus
    /// `reach` - is put where such a viaduct really stands: over the median of a divided road (the piers in the median, like
    /// Nagpur's Wardha Road double-decker), beside the carriageway of an undivided one (the piers off the road). The map's
    /// line is a few metres off the game's road (smoothed), and the piers - moved into the median - had stood apart from a
    /// deck left hanging over the lanes. The shift is eased in and out over `ease` points at the ends of each stretch.
    /// </summary>
    static List<Vector2> SnapAlongRoad(List<Vector2> dense, float reach, int ease, out bool[] snapped)
    {
        int n = dense.Count;
        snapped = new bool[n];
        var outp = new List<Vector2>(dense);
        if (n < 2) return outp;
        var ss = new float[n]; var lats = new float[n];
        for (int i = 0; i < n; i++)
        {
            var dir = (dense[Mathf.Min(i + 1, n - 1)] - dense[Mathf.Max(i - 1, 0)]);
            if (dir.sqrMagnitude < 1e-4f) continue;
            dir.Normalize();
            if (!road.ProjectNear(new Vector3(dense[i].x, 0f, dense[i].y), 60f, out float ps, out float pl)) continue;
            if (ps < 0f || ps > road.Length) continue;
            float half = road.HalfWidthAt(ps);
            if (Mathf.Abs(pl) > half + reach) continue;
            road.PoseAt(ps, 0f, out _, out var rr);
            var f = rr * Vector3.forward;
            if (Mathf.Abs(Vector2.Dot(dir, new Vector2(f.x, f.z).normalized)) < 0.85f) continue;
            snapped[i] = true; ss[i] = ps; lats[i] = pl;
        }
        var target = new Vector2[n]; var w = new float[n];
        for (int i = 0; i < n; i++) target[i] = dense[i];
        for (int i = 0; i < n;)
        {
            if (!snapped[i]) { i++; continue; }
            int j = i; float sum = 0f;
            while (j < n && snapped[j]) { sum += lats[j]; j++; }
            float side = sum >= 0f ? 1f : -1f;
            var tl = new float[j - i];
            for (int k = i; k < j; k++)
            {
                float half = road.HalfWidthAt(ss[k]);
                tl[k - i] = road.MedianAt(ss[k]) >= 1f ? 0f : side * (half + 3.2f);
            }
            for (int k = i; k < j; k++)
            {
                float acc = 0f; int cnt = 0;
                for (int q = Mathf.Max(i, k - 2); q <= Mathf.Min(j - 1, k + 2); q++) { acc += tl[q - i]; cnt++; }
                road.PoseAt(ss[k], acc / cnt, out var tp, out _);
                target[k] = new Vector2(tp.x, tp.z);
                w[k] = 1f;
            }
            i = j;
        }
        for (int i = 0; i < n; i++)
        {
            float best = w[i];
            if (best < 1f)
                for (int q = Mathf.Max(0, i - ease); q <= Mathf.Min(n - 1, i + ease); q++)
                    if (w[q] >= 1f) best = Mathf.Max(best, 1f - Mathf.Abs(q - i) / (float)(ease + 1));
            if (best <= 0f) continue;
            // a point beside a snapped stretch eases towards where its snapped neighbour went
            Vector2 tgt = target[i];
            if (w[i] < 1f)
            {
                int nb = -1; int bd = int.MaxValue;
                for (int q = Mathf.Max(0, i - ease); q <= Mathf.Min(n - 1, i + ease); q++) if (w[q] >= 1f && Mathf.Abs(q - i) < bd) { bd = Mathf.Abs(q - i); nb = q; }
                if (nb >= 0) tgt = dense[i] + (target[nb] - dense[nb]);
            }
            outp[i] = Vector2.Lerp(dense[i], tgt, Mathf.SmoothStep(0f, 1f, best));
        }
        return outp;
    }

    /// <summary>The real metro viaducts (OpenStreetMap), piers every ~28 m (in the median over our road), the elevated stations with their names.</summary>
    static bool RealMetro(Transform root, RealPlan.City city, float s0, float s1)
    {
        var lines = city.metro.FindAll(l => l.elevated && l.line.Count > 1);
        if (lines.Count == 0) return false;
        var m = new Mesh4(1);
        var rails = new Mesh4(1);
        var stationBodies = new Mesh4(1);
        var stationGlass = new Mesh4(1);
        var stationRoof = new Mesh4(1);
        var nums = new Mesh4(1);                // the piers' numbers
        // (Mesh4.Quad takes its corners as bottom-right, bottom-left, top-left, top-right: the plates had faced into the column)
        PierNumbers.QuadFn numQ = (qa, qb, qc, qd, u0, u1) => nums.Quad(0, qb, qa, qd, qc, u0, u1);
        int piers = 0, movedPiers = 0;
        // the track over the deck, stretch by stretch (where the viaduct runs beside our road), for the trains (MetroTrains)
        var trackPts = new List<Vector3>(); var trackStarts = new List<int>();
        var cur = new List<Vector3>();
        var denseLines = new List<List<Vector2>>();
        void Flush() { if (cur.Count > 3) { trackStarts.Add(trackPts.Count); trackPts.AddRange(cur); } cur = new List<Vector3>(); }
        // the viaducts built so far, as points every 2 m in 8 m cells; ViaductNear: within 6 m of one
        var viaductCells = new Dictionary<(int, int), List<Vector2>>();
        var newSegs = new List<(Vector2 a, Vector2 b)>();
        void MarkViaduct(Vector2 a, Vector2 b)
        {
            int nn = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 2f));
            for (int k = 0; k <= nn; k++)
            {
                var pt = Vector2.Lerp(a, b, k / (float)nn);
                var key = (Mathf.FloorToInt(pt.x / 8f), Mathf.FloorToInt(pt.y / 8f));
                if (!viaductCells.TryGetValue(key, out var cl)) viaductCells[key] = cl = new List<Vector2>();
                cl.Add(pt);
            }
        }
        bool ViaductNear(Vector2 p)
        {
            int cx = Mathf.FloorToInt(p.x / 8f), cz = Mathf.FloorToInt(p.y / 8f);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                    if (viaductCells.TryGetValue((x, z), out var cl))
                        foreach (var v in cl) if ((v - p).sqrMagnitude < 36f) return true;
            return false;
        }
        foreach (var l in lines)
        {
            Flush();
            var dense = new List<Vector2>();
            for (int i = 1; i < l.line.Count; i++)
            {
                float seg = Vector2.Distance(l.line[i - 1], l.line[i]);
                int parts = Mathf.Max(1, Mathf.CeilToInt(seg / 28f));
                for (int k = 0; k < parts; k++) dense.Add(Vector2.Lerp(l.line[i - 1], l.line[i], k / (float)parts));
            }
            dense.Add(l.line[l.line.Count - 1]);
            dense = SnapAlongRoad(dense, 12f, 2, out _);
            denseLines.Add(dense);
            // one viaduct carries both tracks: where OpenStreetMap's other track runs along a viaduct already built it is not
            // built again (two decks and two rows of columns had stood in one place); where it parts from it, it starts from
            // the last shared point, without a column there
            var covered = new bool[dense.Count];
            for (int i = 0; i < dense.Count; i++) covered[i] = ViaductNear(dense[i]);
            // the deck's level: 11.6 m over the higher of the ground and our road's surface (it had sunk to 3 m over the
            // road's edge in the Pohara nala's valley, lower than a bus), a valley narrower than ~340 m crossed level
            var groundY = new float[dense.Count]; var deckBase = new float[dense.Count];
            for (int i = 0; i < dense.Count; i++)
            {
                groundY[i] = Ground(dense[i]);
                deckBase[i] = groundY[i];
                if (road.ProjectNear(new Vector3(dense[i].x, 0f, dense[i].y), 30f, out float rs, out float rl) && rs >= 0f && rs <= road.Length)
                {
                    float rh = road.HalfWidthAt(rs);
                    road.PoseAt(rs, Mathf.Clamp(rl, -rh, rh), out var rp, out _);
                    deckBase[i] = Mathf.Max(deckBase[i], rp.y);
                }
            }
            {
                var filled = new float[dense.Count];
                for (int i = 0; i < dense.Count; i++)
                {
                    float lmax = deckBase[i], rmax = deckBase[i];
                    for (int k = Mathf.Max(0, i - 6); k < i; k++) lmax = Mathf.Max(lmax, deckBase[k]);
                    for (int k = i + 1; k <= Mathf.Min(dense.Count - 1, i + 6); k++) rmax = Mathf.Max(rmax, deckBase[k]);
                    filled[i] = Mathf.Max(deckBase[i], Mathf.Min(lmax, rmax));
                }
                deckBase = filled;
            }
            Vector3 prevTop = Vector3.zero; bool has = false;
            for (int di = 0; di < dense.Count; di++)
            {
                var q = dense[di];
                bool keepPt = !covered[di] || (di > 0 && !covered[di - 1]) || (di + 1 < dense.Count && !covered[di + 1]);
                if (!keepPt) { has = false; Flush(); continue; }
                if (!NearOurRoad(q, s0, s1, out _, out _)) { has = false; Flush(); continue; }
                // a viaduct is not built over a roundabout or within 60 m of it (it had ended in mid-air over the island)
                if (RoadBuilder.Streamer != null && road.ProjectNear(new Vector3(q.x, 0f, q.y), 120f, out float mqs, out _)
                    && RoadBuilder.Streamer.spec.RoundaboutAt(mqs, 60f) >= 0) { has = false; Flush(); continue; }
                float gy = groundY[di], by = deckBase[di];         // the ground under it, and the level the deck is built from
                var top = new Vector3(q.x, by + 11.6f, q.y);
                cur.Add(top + Vector3.up * 0.9f);
                if (has)
                {
                    var mid = (prevTop + top) * 0.5f; var dir = top - prevTop;
                    if (dir.sqrMagnitude > 1f)
                    {
                        var rot = Quaternion.LookRotation(dir); float len = dir.magnitude + 0.4f;
                        m.Box(0, mid, rot, new Vector3(5.2f, 1.8f, len), Vector2.zero, Vector2.one);                         // box girder
                        // parapets along both edges, and the two tracks (four rails) on the deck
                        foreach (float x in new[] { -2.45f, 2.45f }) m.Box(0, mid + rot * new Vector3(x, 1.45f, 0f), rot, new Vector3(0.3f, 1.1f, len), Vector2.zero, Vector2.one);
                        foreach (float tx in new[] { -1.45f, 1.45f })
                        {
                            rails.Box(0, mid + rot * new Vector3(tx, 0.97f, 0f), rot, new Vector3(2.4f, 0.14f, len), Vector2.zero, Vector2.one);   // plinth
                            foreach (float rx in new[] { -0.72f, 0.72f }) rails.Box(0, mid + rot * new Vector3(tx + rx, 1.12f, 0f), rot, new Vector3(0.08f, 0.16f, len), Vector2.zero, Vector2.one);
                        }
                    }
                }
                var spot = covered[di] ? (Vector3?)null : PierSpot(new Vector3(q.x, gy, q.y));
                if (spot.HasValue)
                {
                    var p = spot.Value;
                    var dirH = has ? (top - prevTop) : Vector3.forward; dirH.y = 0f;
                    var rot = Quaternion.LookRotation(dirH.sqrMagnitude > 0.01f ? dirH : Vector3.forward);
                    m.Box(0, new Vector3(p.x, by + 10.4f, p.z), rot, new Vector3(4.6f, 0.9f, 2.2f), Vector2.zero, Vector2.one);   // the cap under the deck
                    // where the viaduct flies over a town street, its column must not stand on the carriageway (105 had, in
                    // Nagpur, in the middle of the streets the satnav sends the bus down): on a narrow street it stands at the
                    // street's edge with a cantilever arm out to the cap (a C pier), on a wide one a portal frame straddles
                    // the carriageway, as the real metro builds them over junctions and narrow roads
                    var feet = PierFeet(p, gy, by - gy + 9.9f, m, ref movedPiers, dirH);
                    float colH = by + 10f - gy;                     // the column from the ground up to the cap
                    string mcode = feet.Count > 0 ? "M-" + PierTable.Next("M") : null;
                    foreach (var f in feet)
                    {
                        m.Box(0, new Vector3(f.x, gy + 0.5f * colH, f.z), rot, new Vector3(1.2f, colH, 1.6f), Vector2.zero, Vector2.one);
                        var col = new GameObject("MetroPier"); col.transform.SetParent(root, false);
                        col.transform.SetPositionAndRotation(new Vector3(f.x, gy + 0.5f * colH, f.z), rot);
                        col.AddComponent<BoxCollider>().size = new Vector3(1.3f, colH, 1.7f);
                        PierNumbers.OnBox(numQ, mcode, new Vector3(f.x, gy, f.z), rot, 1.2f, 1.6f, gy + PierNumbers.Height);   // on all four faces
                    }
                    if (mcode != null) PierTable.Add(mcode, "metro pier", new Vector3(feet[0].x, gy, feet[0].z));
                    piers++;
                }
                if (has) newSegs.Add((new Vector2(prevTop.x, prevTop.z), q));
                prevTop = top; has = true;
            }
            // this line's viaduct counts as built for the lines after it (not for itself: its own points were tested above)
            foreach (var (sa, sb) in newSegs) MarkViaduct(sa, sb);
            newSegs.Clear();
        }
        // stations: an elevated box with a curved roof over the line, stairs down at both ends, the name board
        var boardMat = RoadBuilder.Streamer != null ? RoadBuilder.Streamer.assets.boards : null;
        var placedStations = new List<Vector3>();
        foreach (var st in city.stations)
        {
            if (!NearOurRoad(st.xy, s0, s1, out _, out _)) continue;
            Vector2 best = st.xy, dir = Vector2.right; float bd = 120f;
            foreach (var dl in denseLines)
                for (int i = 1; i < dl.Count; i++)
                {
                    var a = dl[i - 1]; var b = dl[i];
                    var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(st.xy - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                    var c = a + ab * t; float d = Vector2.Distance(c, st.xy);
                    if (d < bd) { bd = d; best = c; dir = ab.normalized; }
                }
            if (bd >= 120f) continue;
            float gy = Ground(best);
            var rot = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
            var c3 = new Vector3(best.x, gy, best.y);
            placedStations.Add(c3 + Vector3.up * 12.5f);
            // an elevated station as Maha Metro builds them over Nagpur's roads (it had been one closed box round the tracks,
            // the trains vanishing into it): two side platforms at the trains' floor either side of the open tracks, glass
            // screens along their outer edges, a long curved white roof on columns over the platform level, the concourse a
            // storey under it with 6 m clear over the road, and stairs down to the footpaths at both ends beyond the
            // carriageway, joined to the concourse by short covered walkways
            {
                float rail = 11.6f + 0.9f;                                          // over the ground, the deck's rail level
                var right3 = rot * Vector3.right; var fwd3 = rot * Vector3.forward;
                Vector3 SP(float x, float y, float z) => c3 + right3 * x + fwd3 * z + Vector3.up * y;
                const float half = 36f;
                float roadHalf = road.ProjectNear(c3, 40f, out float stS, out _) ? road.HalfWidthAt(Mathf.Clamp(stS, 0f, road.Length)) : 0f;
                float stairX = Mathf.Max(10.5f, roadHalf + 2.6f);
                foreach (float sd in new[] { -1f, 1f })
                {
                    stationBodies.Box(0, SP(sd * 5.0f, rail + 0.95f, 0f), rot, new Vector3(4.0f, 0.3f, half * 2f), Vector2.zero, Vector2.one);       // platform, 1.1 m over the rails
                    stationBodies.Box(0, SP(sd * 5.0f, rail + 0.4f, 0f), rot, new Vector3(3.6f, 0.8f, half * 2f), Vector2.zero, Vector2.one);        // its beam
                    stationGlass.Box(0, SP(sd * 7.05f, rail + 2.35f, 0f), rot, new Vector3(0.08f, 2.5f, half * 2f - 2f), Vector2.zero, Vector2.one); // glass screen
                    for (float z = -half + 3f; z <= half - 3f; z += 9f)
                        stationBodies.Box(0, SP(sd * 7.3f, rail + 4.2f, z), rot, new Vector3(0.35f, 6.2f, 0.35f), Vector2.zero, Vector2.one);           // roof columns
                    foreach (float ez in new[] { -1f, 1f })
                    {
                        // the walkway from the concourse out over the road's edge, and the stair down along the footpath
                        var w0 = SP(sd * 9.2f, 6.2f, ez * (half * 0.8f - 2f)); var w1 = SP(sd * stairX, 6.2f, ez * (half * 0.8f - 2f));
                        stationBodies.Box(0, (w0 + w1) * 0.5f, rot, new Vector3(Mathf.Max(0.5f, stairX - 9.2f + 1f), 0.3f, 3.0f), Vector2.zero, Vector2.one);
                        stationGlass.Box(0, (w0 + w1) * 0.5f + Vector3.up * 1.3f, rot, new Vector3(Mathf.Max(0.5f, stairX - 9.2f + 1f), 2.3f, 3.1f), Vector2.zero, Vector2.one);
                        var top = SP(sd * stairX, 6.2f, ez * (half * 0.8f - 2f)); var foot = SP(sd * stairX, 0.15f, ez * (half * 0.8f + 10f));
                        var run = foot - top;
                        var srot = Quaternion.LookRotation(run.normalized, Vector3.up);
                        stationBodies.Box(0, (top + foot) * 0.5f, srot, new Vector3(2.8f, 0.35f, run.magnitude + 0.6f), Vector2.zero, Vector2.one);     // the flight
                        stationGlass.Box(0, (top + foot) * 0.5f + Vector3.up * 1.4f, srot, new Vector3(3.0f, 0.1f, run.magnitude), Vector2.zero, Vector2.one);  // its canopy
                    }
                }
                // the concourse under the platforms: floor 6 m over the road, glazed walls, its roof under the viaduct's girder
                stationBodies.Box(0, SP(0f, 6.0f, 0f), rot, new Vector3(18.4f, 0.4f, half * 1.6f), Vector2.zero, Vector2.one);
                stationGlass.Box(0, SP(0f, 7.7f, 0f), rot, new Vector3(18f, 3.0f, half * 1.6f - 0.4f), Vector2.zero, Vector2.one);
                stationBodies.Box(0, SP(0f, 9.35f, 0f), rot, new Vector3(18.8f, 0.35f, half * 1.6f + 0.4f), Vector2.zero, Vector2.one);
                // the curved roof over the platform level: a shallow barrel 22 m across, its ridge 8 m over the platforms
                const int arcN = 12;
                for (int k = 0; k < arcN; k++)
                {
                    float a0 = Mathf.Lerp(-1f, 1f, k / (float)arcN), a1 = Mathf.Lerp(-1f, 1f, (k + 1) / (float)arcN);
                    float x0 = a0 * 11f, x1 = a1 * 11f, y0 = rail + 7.4f + 1.8f * (1f - a0 * a0), y1 = rail + 7.4f + 1.8f * (1f - a1 * a1);
                    stationRoof.Quad(0, SP(x0, y0, -half - 2f), SP(x1, y1, -half - 2f), SP(x1, y1, half + 2f), SP(x0, y0, half + 2f), Vector2.zero, Vector2.one);
                    stationRoof.Quad(0, SP(x1, y1 - 0.12f, -half - 2f), SP(x0, y0 - 0.12f, -half - 2f), SP(x0, y0 - 0.12f, half + 2f), SP(x1, y1 - 0.12f, half + 2f), Vector2.zero, Vector2.one);
                }
            }
            if (boardMat != null)
            {
                int cell = RoadBuilder.BoardCell("m:" + st.name);
                if (cell >= 0)
                {
                    var uv = RoadBuilder.BoardUv(cell);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var face = new Mesh4(1);
                        var o = c3 + rot * new Vector3(side * 11.05f, 18.5f, 0f);
                        var r = rot * Vector3.forward * 6f; var u = Vector3.up * 1.3f;
                        if (side > 0) face.Quad(0, o + r - u, o - r - u, o - r + u, o + r + u, new Vector2(uv.x, uv.y), new Vector2(uv.z, uv.w));
                        else face.Quad(0, o - r - u, o + r - u, o + r + u, o - r + u, new Vector2(uv.x, uv.y), new Vector2(uv.z, uv.w));
                        Put(root, "StationName_" + st.name.Replace(" ", "") + (side > 0 ? "R" : "L"), face, boardMat, false);
                    }
                }
            }
        }
        Flush();
        var stationPts = new List<Vector3>();
        stationPts.AddRange(placedStations);         // where the stations were built (over the line as it now runs)
        if (trackStarts.Count > 0)
        {
            var trains = new GameObject("MetroTrains").AddComponent<MetroTrains>();
            trains.transform.SetParent(root, false);
            trains.points = trackPts.ToArray(); trains.starts = trackStarts.ToArray(); trains.stations = stationPts.ToArray();
            trains.body = Day1Setup.Mat("Metro_TrainBody", new Color(0.94f, 0.94f, 0.95f), 0.6f, 0.1f);
            trains.stripe = Day1Setup.Mat("Metro_TrainStripe", new Color(0.95f, 0.45f, 0.08f), 0.5f);
            trains.glass = Day1Setup.Mat("Metro_TrainGlass", new Color(0.08f, 0.12f, 0.16f), 0.9f, 0.2f);
            trains.glass.EnableKeyword("_EMISSION"); trains.glass.SetColor("_EmissionColor", Color.black);
            trains.dark = Day1Setup.Mat("Metro_TrainBogie", new Color(0.18f, 0.18f, 0.2f), 0.3f, 0.5f);
            Debug.Log($"Metro: {trackStarts.Count} track stretches ({trackPts.Count} points) with trains, {stationPts.Count} stations");
        }
        Put(root, "MetroViaduct", m, concrete, true);
        Put(root, "MetroTrack", rails, Day1Setup.Mat("Metro_Rail", new Color(0.32f, 0.31f, 0.30f), 0.55f, 0.6f), false);
        Put(root, "MetroStations", stationBodies, Day1Setup.Mat("Metro_Station", new Color(0.84f, 0.84f, 0.86f), 0.4f, 0.2f), true);
        Put(root, "MetroStationGlass", stationGlass, Day1Setup.Mat("Metro_StationGlass", new Color(0.30f, 0.45f, 0.52f), 0.92f, 0.3f), false);
        Put(root, "MetroStationRoof", stationRoof, Day1Setup.Mat("Metro_StationRoof", new Color(0.95f, 0.95f, 0.93f), 0.35f, 0f), false);
        PutNumbers(root, "MetroPierNumbers", nums);
        Debug.Log($"Metro: {lines.Count} viaduct lines, {piers} piers ({movedPiers} off the town streets' carriageways), {city.stations.Count} stations");
        return true;
    }

    /// <summary>
    /// Real flyovers (elevated roads that are not ours). OpenStreetMap maps a flyover as several bridge pieces (split at
    /// piers, junctions and name changes) and its approach ramps as ordinary road ways: the pieces are joined end to end
    /// into whole flyovers (built one at a time, a piece left floating with open ends or a dip to the ground between two
    /// pieces looked like a big gap where they met), each whole flyover then comes down at both ends along the road that
    /// continues from it (its real approach), on a ramp between solid retaining walls, to meet the street at grade. An end
    /// that meets another flyover (a branching loop) stays up. Short bridge pieces with nothing to join (a culvert or a
    /// nala bridge mapped as a bridge) are at grade: the street is drawn there already. Piers in the median where a flyover
    /// crosses our road.
    /// </summary>
    static void Flyovers(Transform root, RealPlan.City city, float s0, float s1)
    {
        var deck = new Mesh4(1);
        var flyNums = new Mesh4(1);             // the piers' numbers
        PierNumbers.QuadFn flyQ = (qa, qb, qc, qd, u0, u1) => flyNums.Quad(0, qb, qa, qd, qc, u0, u1);   // (Mesh4's corner order)
        int n = 0, movedFly = 0;
        var pieces = FlyoverPieces(city);           // our own road on a bridge is built by the road itself
        var chains = ChainLines(pieces, 4f);
        // a flyover running along our road goes over its median (SnapAlongRoad); the two carriageways of one flyover,
        // mapped as two ways side by side, would then lie on top of each other: the second is dropped and the first
        // built wide enough for both
        var prepared = new List<(List<Vector2> line0, int layer, List<Vector2> line, bool[] snapped, bool skip, float w)>();
        foreach (var (line0, layer) in chains)
        {
            if (PolyLength(line0) < 45f) continue;
            if (!NearOurRoad(line0[line0.Count / 2], s0, s1, out _, out _)) continue;
            var dl = new List<Vector2> { line0[0] };
            for (int i = 1; i < line0.Count; i++)
            {
                float seg = Vector2.Distance(line0[i - 1], line0[i]);
                int parts = Mathf.Max(1, Mathf.CeilToInt(seg / 8f));
                for (int k = 1; k <= parts; k++) dl.Add(Vector2.Lerp(line0[i - 1], line0[i], k / (float)parts));
            }
            var snappedLine = SnapAlongRoad(dl, 16f, 6, out var sn);
            prepared.Add((line0, layer, snappedLine, sn, false, 4.8f));
        }
        for (int i = 0; i < prepared.Count; i++)
            for (int j = 0; j < i; j++)
            {
                if (prepared[j].skip || prepared[j].layer != prepared[i].layer) continue;
                int on = 0, cnt = 0;
                for (int k = 0; k < prepared[i].line.Count; k++)
                {
                    if (!prepared[i].snapped[k]) continue;
                    cnt++;
                    var q = prepared[i].line[k]; float best = float.MaxValue;
                    var lj = prepared[j].line;
                    for (int m2 = 1; m2 < lj.Count; m2++) best = Mathf.Min(best, DistToSeg(q, lj[m2 - 1], lj[m2]));
                    if (best < 6f) on++;
                }
                if (cnt > 4 && on > cnt * 0.6f)
                {
                    var pi = prepared[i]; pi.skip = true; prepared[i] = pi;
                    var pj = prepared[j]; pj.w = 6.6f; prepared[j] = pj;
                    break;
                }
            }
        var falsework = new Mesh4(1);
        foreach (var pr in prepared)
        {
            if (pr.skip || AtGradeFlyover(pr.line0)) continue;          // carried at grade (AtGradeBridges)
            var line0 = pr.line0; var line = pr.line; int layer = pr.layer;
            float total = PolyLength(line);
            float height = 6.8f * layer, w = pr.w;
            float rampLen = Mathf.Clamp(height / 0.055f, 100f, 170f);
            // each end: up at a junction with another flyover, else down along the road that continues from it
            bool upA = TouchesOther(line0[0], line0, chains), upB = TouchesOther(line0[line0.Count - 1], line0, chains);
            var head = upA ? new List<Vector2>() : FollowStreet(city.streets, line0[0], line0[0] - line0[1], rampLen);
            var tail = upB ? new List<Vector2>() : FollowStreet(city.streets, line0[line0.Count - 1], line0[line0.Count - 1] - line0[line0.Count - 2], rampLen);
            // a ramp that would come down on to our road itself (a flyover over our road, its approach our road's mapped
            // copy) is not built: its retaining walls had stood across the lanes (a wall in front of the bus at Rahate
            // Square). That end of the flyover stays up, finished with a crash barrier and its last span on falsework,
            // as Indian flyovers under construction stand.
            bool openA = !upA && head.Count > 1 && AlongOurRoad(head), openB = !upB && tail.Count > 1 && AlongOurRoad(tail);
            if (openA) head = new List<Vector2>();
            if (openB) tail = new List<Vector2>();
            // a ramp never comes down on our road: the approach street is followed only to the edge of our carriageway;
            // an end that could then only come down on our road stays up, as an end on our road's own copy does
            if (!upA && !openA) { head = CutAtOurRoad(head); if (PolyLength(head) < 40f && !WithinClear(line, true, Mathf.Min(rampLen, total * 0.35f))) { openA = true; head = new List<Vector2>(); } }
            if (!upB && !openB) { tail = CutAtOurRoad(tail); if (PolyLength(tail) < 40f && !WithinClear(line, false, Mathf.Min(rampLen, total * 0.35f))) { openB = true; tail = new List<Vector2>(); } }
            // a ramp that leaves along a street starts from the line's own end, not from where the line was moved to
            if (head.Count > 0 && pr.snapped[0]) for (int k = 0; k < Mathf.Min(8, line.Count); k++) line[k] = Vector2.Lerp(line0Dense(pr, k), line[k], k / 8f);
            if (tail.Count > 0 && pr.snapped[line.Count - 1]) for (int k = 0; k < Mathf.Min(8, line.Count); k++) { int q = line.Count - 1 - k; line[q] = Vector2.Lerp(line0Dense(pr, q), line[q], k / 8f); }
            if (head.Count > 0) head[0] = line[0];
            if (tail.Count > 0) tail[0] = line[line.Count - 1];
            var path = new List<Vector2>();
            for (int i = head.Count - 1; i >= 0; i--) path.Add(head[i]);
            path.AddRange(line);
            path.AddRange(tail);
            float lenA = PolyLength(head), lenB = PolyLength(tail), L = PolyLength(path);
            // no approach road found: the ramp comes down within the bridge piece itself (as before), never floating
            float rampA = upA || openA ? 0f : lenA >= 40f ? lenA : Mathf.Min(rampLen, total * 0.35f);
            float rampB = upB || openB ? 0f : lenB >= 40f ? lenB : Mathf.Min(rampLen, total * 0.35f);
            foreach (bool atA in new[] { true, false })
            {
                if (atA ? !openA : !openB) continue;
                var e = atA ? path[0] : path[path.Count - 1];
                var inner = atA ? path[Mathf.Min(3, path.Count - 1)] : path[Mathf.Max(0, path.Count - 4)];
                var d2 = (e - inner).normalized; var d3 = new Vector3(d2.x, 0f, d2.y);
                float gy = Ground(e);
                var top = new Vector3(e.x, gy + 0.08f + height, e.y);
                deck.Box(0, top + Vector3.up * 0.55f - d3 * 0.4f, Quaternion.LookRotation(d3), new Vector3(w * 2f, 1.1f, 0.6f), Vector2.zero, Vector2.one);   // end barrier
                // falsework under the last span, only where it stands clear of the lanes (the median, or off the road)
                for (float back = 2f; back < 24f; back += 4f)
                    foreach (float x in new[] { -w + 0.6f, 0f, w - 0.6f })
                    {
                        var fp = top - d3 * back + Vector3.Cross(Vector3.up, d3) * x;
                        var spot = PierSpot(new Vector3(fp.x, gy, fp.z));
                        if (!spot.HasValue || (new Vector2(spot.Value.x, spot.Value.z) - new Vector2(fp.x, fp.z)).sqrMagnitude > 0.25f) continue;
                        falsework.Box(0, new Vector3(fp.x, gy + (height - 1.2f) * 0.5f, fp.z), Quaternion.identity, new Vector3(0.1f, height - 1.2f, 0.1f), Vector2.zero, Vector2.one);
                    }
            }
            float run = 0f;
            Vector3 prev = Vector3.zero; float prevG = 0f, prevF = 0f; bool has = false;
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1]; var b = path[i];
                float seg = Vector2.Distance(a, b);
                if (seg < 0.05f) continue;
                int parts = Mathf.Max(1, Mathf.CeilToInt(seg / 8f));
                for (int k = 0; k <= parts; k++)
                {
                    if (k == 0 && has) continue;
                    var q = Vector2.Lerp(a, b, k / (float)parts);
                    float along = run + seg * k / parts;
                    float fa = rampA > 0f ? Mathf.Clamp01(along / rampA) : 1f, fb = rampB > 0f ? Mathf.Clamp01((L - along) / rampB) : 1f;
                    float f = Mathf.SmoothStep(0f, 1f, Mathf.Min(fa, fb));
                    float gy = Ground(q);
                    var p = new Vector3(q.x, gy + 0.08f + height * f, q.y);
                    if (has)
                    {
                        var d = p - prev; var side = Vector3.Cross(Vector3.up, d).normalized * w;
                        deck.Quad(0, prev + side, prev - side, p - side, p + side, Vector2.zero, new Vector2(1f, d.magnitude / 8f));          // top
                        bool raised = prevF > 0.97f && f > 0.97f;
                        // on the deck: a 1.2 m slab with crash barriers; on the ramps: retaining walls down to the ground
                        float pb = raised ? -1.2f : prevG - 0.3f - prev.y, qb = raised ? -1.2f : gy - 0.3f - p.y;
                        if (raised)
                            deck.Quad(0, prev - side - Vector3.up * 1.2f, prev + side - Vector3.up * 1.2f, p + side - Vector3.up * 1.2f, p - side - Vector3.up * 1.2f, Vector2.zero, Vector2.one);  // underside
                        foreach (float sg in new[] { -1f, 1f })
                        {
                            var o = side * sg;
                            deck.Quad(0, prev + o + Vector3.up * pb, p + o + Vector3.up * qb, p + o + Vector3.up * 0.9f, prev + o + Vector3.up * 0.9f, Vector2.zero, Vector2.one);
                            deck.Quad(0, p + o + Vector3.up * qb, prev + o + Vector3.up * pb, prev + o + Vector3.up * 0.9f, p + o + Vector3.up * 0.9f, Vector2.zero, Vector2.one);
                        }
                        if (raised && Mathf.Repeat(along, 30f) < 8f)
                        {
                            var spot = PierSpot(new Vector3(p.x, gy, p.z));
                            if (spot.HasValue)
                            {
                                float h = p.y - 1.2f - gy;
                                var ffeet = PierFeet(spot.Value, gy, h - 0.6f, deck, ref movedFly, d);
                                string fcode = ffeet.Count > 0 ? "F-" + PierTable.Next("F") : null;
                                foreach (var sp in ffeet)
                                {
                                    deck.Box(0, new Vector3(sp.x, gy + h * 0.5f, sp.z), Quaternion.LookRotation(d), new Vector3(2.2f, h, 1.4f), Vector2.zero, Vector2.one);
                                    var col = new GameObject("FlyoverPier"); col.transform.SetParent(root, false);
                                    col.transform.SetPositionAndRotation(new Vector3(sp.x, gy + h * 0.5f, sp.z), Quaternion.LookRotation(d));
                                    col.AddComponent<BoxCollider>().size = new Vector3(2.3f, h, 1.5f);
                                    PierNumbers.OnBox(flyQ, fcode, new Vector3(sp.x, gy, sp.z), Quaternion.LookRotation(d), 2.2f, 1.4f, gy + Mathf.Min(PierNumbers.Height, h * 0.5f));
                                }
                                if (fcode != null) PierTable.Add(fcode, "city flyover pier", new Vector3(ffeet[0].x, gy, ffeet[0].z));
                            }
                        }
                    }
                    prev = p; prevG = gy; prevF = f; has = true;
                }
                run += seg;
            }
            n++;
        }
        Put(root, "Flyovers", deck, concrete, true);
        PutNumbers(root, "FlyoverPierNumbers", flyNums);
        Put(root, "FlyoverFalsework", falsework, bamboo, false);
        if (n > 0) Debug.Log($"Flyovers: {n} (from {pieces.Count} bridge pieces), {movedFly} piers off the town streets' carriageways");
    }

    /// <summary>The bridge pieces that make the city's flyovers: our own road on a bridge (built by the road itself) left out.</summary>
    static List<(List<Vector2> line, int layer)> FlyoverPieces(RealPlan.City city)
    {
        var pieces = new List<(List<Vector2> line, int layer)>();
        foreach (var f in city.flyovers)
        {
            if (f.line.Count < 2) continue;
            int onOurs = 0;
            foreach (var q in f.line) { if (!road.ProjectNear(new Vector3(q.x, 0f, q.y), 60f, out float qs, out float ql)) continue; if (Mathf.Abs(ql) < road.HalfWidthAt(Mathf.Clamp(qs, 0f, road.Length)) + 3f) onOurs++; }
            if (onOurs > f.line.Count / 2) continue;
            pieces.Add((new List<Vector2>(f.line), Mathf.Max(1, f.layer)));
        }
        return pieces;
    }

    /// <summary>On our road's carriageway, or within `pad` metres of its edge.</summary>
    static bool OnOurLanes(Vector2 q, float pad) => road.ProjectNear(new Vector3(q.x, 0f, q.y), 60f, out float qs, out float ql)
        && qs >= -5f && qs <= road.Length + 5f && Mathf.Abs(ql) < road.HalfWidthAt(Mathf.Clamp(qs, 0f, road.Length)) + pad;

    /// <summary>Most of a line along our road (a flyover's approach that is our road's own mapped copy).</summary>
    static bool AlongOurRoad(List<Vector2> pts)
    {
        int on = 0;
        foreach (var q in pts)
            if (road.ProjectNear(new Vector3(q.x, 0f, q.y), 40f, out float qs, out float ql) && Mathf.Abs(ql) < road.HalfWidthAt(Mathf.Clamp(qs, 0f, road.Length)) + 5f) on++;
        return pts.Count > 0 && on > pts.Count / 2;
    }

    /// <summary>A flyover's approach street up to our road: its points before the first one on our carriageway (or within
    /// 3 m of it). A ramp comes down only on that part, never on our road.</summary>
    static List<Vector2> CutAtOurRoad(List<Vector2> approach)
    {
        for (int i = 0; i < approach.Count; i++)
            if (OnOurLanes(approach[i], 3f)) return i >= 2 ? approach.GetRange(0, i) : new List<Vector2>();
        return approach;
    }

    /// <summary>Whether the first `within` metres of a flyover's line from one end (its ramp, when it comes down within
    /// the bridge itself) stay clear of our carriageway.</summary>
    static bool WithinClear(List<Vector2> line, bool atA, float within)
    {
        float run = 0f;
        for (int k = 0; k < line.Count && run <= within; k++)
        {
            int i = atA ? k : line.Count - 1 - k;
            if (OnOurLanes(line[i], 3f)) return false;
            if (k > 0) run += Vector2.Distance(line[i], line[atA ? i - 1 : i + 1]);
        }
        return true;
    }

    const float MinRamp = 50f;          // the shortest ramp a flyover end may come down on (6.8 m in 50 m, about 1 in 7)
    static readonly List<Vector2> atGradeFly = new List<Vector2>();     // first points of the flyovers carried at grade
    static bool AtGradeFlyover(List<Vector2> line0) { foreach (var q in atGradeFly) if ((q - line0[0]).sqrMagnitude < 1f) return true; return false; }

    /// <summary>
    /// Whether a city flyover (a chain of bridge pieces) can come down at its ends clear of our road. An end that meets
    /// another flyover stays up; one whose approach is our road's own copy stays up (finished with a barrier); any other
    /// end needs a ramp of at least MinRamp along its approach street before that street reaches our carriageway, or
    /// within the bridge itself clear of it. One that cannot (the short Ajni railway over-bridge, whose approach runs on
    /// to Wardha Road: its ramp had come down across the lanes, a wall where the satnav said keep right) is carried at
    /// grade, like a culvert.
    /// </summary>
    static bool RampsFit(RealPlan.City city, List<Vector2> line0, int layer, List<(List<Vector2> line, int layer)> chains)
    {
        float height = 6.8f * layer, rampLen = Mathf.Clamp(height / 0.055f, 100f, 170f);
        // the line as Flyovers builds it: every 8 m, moved over our road's median where it runs along it
        var dl = new List<Vector2> { line0[0] };
        for (int i = 1; i < line0.Count; i++)
        {
            float seg = Vector2.Distance(line0[i - 1], line0[i]);
            int parts = Mathf.Max(1, Mathf.CeilToInt(seg / 8f));
            for (int k = 1; k <= parts; k++) dl.Add(Vector2.Lerp(line0[i - 1], line0[i], k / (float)parts));
        }
        var line = SnapAlongRoad(dl, 16f, 6, out _);
        float total = PolyLength(line);
        foreach (bool atA in new[] { true, false })
        {
            var end = atA ? line0[0] : line0[line0.Count - 1];
            var dir = atA ? line0[0] - line0[1] : line0[line0.Count - 1] - line0[line0.Count - 2];
            if (TouchesOther(end, line0, chains)) continue;
            var app = FollowStreet(city.streets, end, dir, rampLen);
            if (app.Count > 1 && AlongOurRoad(app)) continue;
            if (PolyLength(CutAtOurRoad(app)) >= MinRamp) continue;
            float within = Mathf.Min(rampLen, total * 0.35f);
            if (within < MinRamp || !WithinClear(line, atA, within)) return false;
        }
        return true;
    }

    /// <summary>The class of the street a line joins at either end (so it is drawn the same width).</summary>
    static string JoinedType(RealPlan.City city, List<Vector2> line)
    {
        foreach (var st in city.streets)
            if (st.line.Count > 1 && (Vector2.Distance(st.line[0], line[0]) < 5f || Vector2.Distance(st.line[st.line.Count - 1], line[0]) < 5f ||
                                      Vector2.Distance(st.line[0], line[line.Count - 1]) < 5f || Vector2.Distance(st.line[st.line.Count - 1], line[line.Count - 1]) < 5f))
                return st.type;
        return "residential";
    }

    /// <summary>
    /// Bridge pieces too short to be a flyover once joined (a culvert or a nala bridge that OpenStreetMap maps as a
    /// bridge) carry the street at grade: they are added to the streets, which had a hole where they crossed the drain.
    /// So does a whole flyover whose ends cannot come down clear of our road (RampsFit).
    /// </summary>
    static void AtGradeBridges(RealPlan.City city, float s0, float s1)
    {
        var pieces = new List<(List<Vector2> line, int layer)>();
        foreach (var f in city.flyovers) if (f.line.Count > 1) pieces.Add((new List<Vector2>(f.line), Mathf.Max(1, f.layer)));
        int added = 0;
        foreach (var (line, _) in ChainLines(pieces, 4f))
        {
            if (PolyLength(line) >= 45f) continue;
            // the class of the street it joins (so it is drawn the same width)
            city.streets.Add(new RealPlan.Street { line = line, type = JoinedType(city, line), name = "" });
            added++;
        }
        if (added > 0) Debug.Log($"City streets: {added} short bridges carried at grade");
        // whole flyovers whose ends cannot come down clear of our road are carried at grade as well (and not built up)
        atGradeFly.Clear();
        var fchains = ChainLines(FlyoverPieces(city), 4f);
        foreach (var (line, layer) in fchains)
        {
            if (PolyLength(line) < 45f || !NearOurRoad(line[line.Count / 2], s0, s1, out _, out _)) continue;
            if (RampsFit(city, line, layer, fchains)) continue;
            city.streets.Add(new RealPlan.Street { line = new List<Vector2>(line), type = JoinedType(city, line), name = "" });
            atGradeFly.Add(line[0]);
            var mid = line[line.Count / 2];
            road.ProjectNear(new Vector3(mid.x, 0f, mid.y), 3000f, out float fs, out float fl);
            Debug.Log($"FLYRAMP: a flyover of {PolyLength(line):0} m at s={fs:0} (lat {fl:0}) carried at grade: its ramps would have come down on our road");
        }
    }

    /// <summary>Any corner (or the middle) of a footprint in the river valley the terrain cuts under our bridges.</summary>
    internal static bool InRiver(List<Vector2> poly)
    {
        var f = RoadBuilder.Streamer != null ? RoadBuilder.Streamer.Field : null;
        if (f == null || f.RiverCount == 0) return false;
        var c = Vector2.zero;
        foreach (var q in poly) { if (f.RiverMask(q.x, q.y) > 0.02f) return true; c += q; }
        c /= poly.Count;
        return f.RiverMask(c.x, c.y) > 0.02f;
    }

    static float PolyLength(List<Vector2> l) { float t = 0f; for (int i = 1; i < l.Count; i++) t += Vector2.Distance(l[i - 1], l[i]); return t; }

    /// <summary>Joins line pieces whose ends meet (within tol, either way round, same layer) into whole lines.</summary>
    static List<(List<Vector2> line, int layer)> ChainLines(List<(List<Vector2> line, int layer)> pieces, float tol)
    {
        var left = new List<(List<Vector2> line, int layer)>(pieces);
        var outList = new List<(List<Vector2>, int)>();
        while (left.Count > 0)
        {
            var cur = new List<Vector2>(left[0].line); int layer = left[0].layer;
            left.RemoveAt(0);
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int k = 0; k < left.Count; k++)
                {
                    var o = left[k];
                    if (o.layer != layer) continue;
                    var ol = o.line;
                    // only straight-on continuations (a branching ramp stays its own flyover)
                    if (Vector2.Distance(cur[cur.Count - 1], ol[0]) < tol && Ahead(cur[cur.Count - 2], cur[cur.Count - 1], ol[1])) { for (int j = 1; j < ol.Count; j++) cur.Add(ol[j]); }
                    else if (Vector2.Distance(cur[cur.Count - 1], ol[ol.Count - 1]) < tol && Ahead(cur[cur.Count - 2], cur[cur.Count - 1], ol[ol.Count - 2])) { for (int j = ol.Count - 2; j >= 0; j--) cur.Add(ol[j]); }
                    else if (Vector2.Distance(cur[0], ol[ol.Count - 1]) < tol && Ahead(cur[1], cur[0], ol[ol.Count - 2])) { var t = new List<Vector2>(ol); t.RemoveAt(t.Count - 1); t.AddRange(cur); cur = t; }
                    else if (Vector2.Distance(cur[0], ol[0]) < tol && Ahead(cur[1], cur[0], ol[1])) { var t = new List<Vector2>(ol); t.Reverse(); t.RemoveAt(t.Count - 1); t.AddRange(cur); cur = t; }
                    else continue;
                    left.RemoveAt(k); grew = true; break;
                }
            }
            outList.Add((cur, layer));
        }
        return outList;
    }

    /// <summary>c goes on roughly straight from a -> b (within about 50 degrees).</summary>
    /// <summary>The flyover's densified map line before SnapAlongRoad moved it (the snapped copy keeps the same indices).</summary>
    static Vector2 line0Dense((List<Vector2> line0, int layer, List<Vector2> line, bool[] snapped, bool skip, float w) pr, int k)
    {
        // rebuilt the same way as the snapped line was densified (8 m)
        var dl = new List<Vector2> { pr.line0[0] };
        for (int i = 1; i < pr.line0.Count; i++)
        {
            float seg = Vector2.Distance(pr.line0[i - 1], pr.line0[i]);
            int parts = Mathf.Max(1, Mathf.CeilToInt(seg / 8f));
            for (int q = 1; q <= parts; q++) dl.Add(Vector2.Lerp(pr.line0[i - 1], pr.line0[i], q / (float)parts));
        }
        return dl[Mathf.Clamp(k, 0, dl.Count - 1)];
    }

    static bool Ahead(Vector2 a, Vector2 b, Vector2 c)
    {
        var u = b - a; var v = c - b;
        if (u.sqrMagnitude < 1e-4f || v.sqrMagnitude < 1e-4f) return true;
        return Vector2.Dot(u.normalized, v.normalized) > 0.64f;
    }

    /// <summary>An end of a flyover that meets another flyover's line (a loop or a branch joining it up in the air).</summary>
    static bool TouchesOther(Vector2 end, List<Vector2> self, List<(List<Vector2> line, int layer)> all)
    {
        foreach (var (l, _) in all)
        {
            if (ReferenceEquals(l, self) || PolyLength(l) < 45f) continue;
            for (int i = 1; i < l.Count; i++) if (DistToSeg(end, l[i - 1], l[i]) < 6f) return true;
        }
        return false;
    }

    static float DistToSeg(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a; float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    /// <summary>
    /// The road that carries on from a flyover's end (its approach in OpenStreetMap), followed for up to len metres: the
    /// points from the end outwards (without the end itself). Picks the street that starts or ends at that point and heads
    /// on in the same direction; carries on into the next street when one runs out. Empty when there is none.
    /// </summary>
    static List<Vector2> FollowStreet(List<RealPlan.Street> streets, Vector2 from, Vector2 dir, float len)
    {
        var outPts = new List<Vector2>();
        var at = from; var d = dir.normalized; float got = 0f;
        var used = new HashSet<RealPlan.Street>();
        for (int hop = 0; hop < 4 && got < len; hop++)
        {
            RealPlan.Street best = null; bool rev = false; float bestDot = 0.55f;
            foreach (var st in streets)
            {
                if (st.line.Count < 2 || used.Contains(st)) continue;
                var l = st.line;
                if (Vector2.Distance(l[0], at) < 5f) { float dd = Vector2.Dot((l[1] - l[0]).normalized, d); if (dd > bestDot) { bestDot = dd; best = st; rev = false; } }
                if (Vector2.Distance(l[l.Count - 1], at) < 5f) { float dd = Vector2.Dot((l[l.Count - 2] - l[l.Count - 1]).normalized, d); if (dd > bestDot) { bestDot = dd; best = st; rev = true; } }
            }
            if (best == null) break;
            used.Add(best);
            var pts = new List<Vector2>(best.line); if (rev) pts.Reverse();
            for (int i = 1; i < pts.Count && got < len; i++)
            {
                float seg = Vector2.Distance(pts[i - 1], pts[i]);
                if (got + seg > len) { outPts.Add(Vector2.Lerp(pts[i - 1], pts[i], (len - got) / seg)); got = len; break; }
                outPts.Add(pts[i]); got += seg;
            }
            at = outPts.Count > 0 ? outPts[outPts.Count - 1] : at;
            if (outPts.Count >= 2) d = (outPts[outPts.Count - 1] - outPts[outPts.Count - 2]).normalized;
        }
        return outPts;
    }

    /// <summary>
    /// The town divider's openings where the streets really meet our road (the network's mouths on it, as drawn): where
    /// streets come in from both sides (a crossing) or a main street joins (a T), the divider stops for the junction, the
    /// opening as wide as the street plus its corners. The openings planned before the streets were known (at the named
    /// chowks' map points, a few dozen metres off the real crossing, and one every 350 m) are dropped where a junction is
    /// near, so no divider runs across a junction and none stops where no street is; a U-turn opening is kept where no
    /// junction is within 120 m.
    /// </summary>
    static void JunctionGaps(string cityId, float s0, float s1)
    {
        var ws = RoadBuilder.Streamer;
        if (ws == null || ws.spec == null || builtNet == null || builtNet.nodes.Length == 0) return;
        var spec = ws.spec;
        var mouths = new List<(float s, int side, int kind, float half)>();
        for (int i = 0; i < builtNet.nodes.Length; i++)
        {
            float rs = builtNet.nodeRoadS[i];
            if (rs < s0 - 10f || rs > s1 + 10f || rs < 0f) continue;
            int kind = 0; float half = 3f;
            for (int e = 0; e < builtNet.EdgeCount; e++)
                if (builtNet.edgeA[e] == i || builtNet.edgeB[e] == i) { kind = Mathf.Max(kind, builtNet.edgeKind[e]); half = Mathf.Max(half, builtNet.edgeHalf[e]); }
            road.Project(builtNet.nodes[i], out _, out float lat);
            mouths.Add((rs, lat < 0f ? -1 : 1, kind, half));
        }
        var junctions = new List<MedianGap>();
        foreach (var m in mouths)
        {
            bool crossing = mouths.Exists(o => o.side != m.side && Mathf.Abs(o.s - m.s) < 16f && o.kind >= 1);
            if (!(crossing && m.kind >= 1) && m.kind < 2) continue;
            float cs = m.s;
            var other = mouths.Find(o => o.side != m.side && Mathf.Abs(o.s - m.s) < 16f);
            if (crossing) cs = (m.s + other.s) * 0.5f;
            float half = Mathf.Max(9f, m.half + 6f);
            if (spec.BridgeAt(cs, 10f) != null || junctions.Exists(j => Mathf.Abs(j.s - cs) < j.half + half * 0.5f)) continue;
            if (ws.road.MedianAt(Mathf.Clamp(cs, 0f, ws.road.Length)) < 0.7f) continue;          // no divider here
            junctions.Add(new MedianGap { s = cs, half = half });
        }
        if (junctions.Count == 0) return;
        var kept = new List<MedianGap>();
        int dropped = 0;
        foreach (var g in spec.gaps)
        {
            bool inTown = g.s >= s0 - 10f && g.s <= s1 + 10f;
            if (inTown && junctions.Exists(j => Mathf.Abs(j.s - g.s) < 120f)) { dropped++; continue; }
            kept.Add(g);
        }
        kept.AddRange(junctions);
        kept.Sort((a, b) => a.s.CompareTo(b.s));
        spec.gaps = kept.ToArray();
        Debug.Log($"City {cityId}: divider openings at {junctions.Count} real junctions on our road ({dropped} planned openings near them dropped)");
    }

    /// <summary>
    /// The facades as real walls (they had been flat paint): the atlas's normal map (window openings set back, frames,
    /// grills and signboards standing out, tools/weather_atlas.py) and a CC0 plaster grain over every wall (Poly Haven
    /// white_plaster_rough_02 as a x2 detail map, about 2.5 m a repeat).
    /// </summary>
    /// <summary>A wall picture's windows light up at night (Art/Town/wall_tile_k_emit.png; DayNight turns it up after dusk).</summary>
    internal static void NightWindows(Material m, int k)
    {
        if (m == null) return;
        // the wall picture as a 2 x 2 block with its own night picture (tools/night_windows.py: each of the four lit apart,
        // so floors and bays differ), tiled at 0.5 so a wall shows the same picture as before by day
        var day2 = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Town/wall_tile_{k}_2x2.png");
        var emit2 = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Town/wall_tile_{k}_2x2_emit.png");
        var emit = day2 != null && emit2 != null ? emit2 : AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Town/wall_tile_{k}_emit.png");
        if (emit == null) return;
        if (day2 != null && emit2 != null)
        {
            m.SetTexture("_BaseMap", day2); m.mainTexture = day2;
            m.SetTextureScale("_BaseMap", new Vector2(0.5f, 0.5f));
        }
        m.SetTexture("_EmissionMap", emit);
        m.EnableKeyword("_EMISSION");
        // a trace above black: URP's material validation turns emission off on a black emission colour (DayNight sets
        // the real colour at night on its copies)
        m.SetColor("_EmissionColor", new Color(0.005f, 0.005f, 0.005f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
    }

    internal static void FacadeMaps(Material m)
    {
        if (m == null) return;
        Texture2D Tex(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            if (!normal && ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; ti.sRGBTexture = false; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        var nrm = Tex(Art + "/Town/town_atlas_nrm.png", true);
        if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 0.9f); m.EnableKeyword("_NORMALMAP"); }
        var det = Tex("Assets/_Game/Textures/PolyHaven/plaster_detail_x2.png", false);
        var detN = Tex("Assets/_Game/Textures/PolyHaven/white_plaster_rough_02_nor_gl_1k.jpg", true);
        if (det != null)
        {
            m.SetTexture("_DetailAlbedoMap", det); m.SetTextureScale("_DetailAlbedoMap", new Vector2(48f, 48f));
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            if (detN != null) { m.SetTexture("_DetailNormalMap", detN); m.SetFloat("_DetailNormalMapScale", 0.7f); }
            m.EnableKeyword("_DETAIL_MULX2");
        }
        EditorUtility.SetDirty(m);
    }

    static Material signalBody, signalRed, signalAmber, signalGreen;

    /// <summary>The real chowks (squares) on our road: their name boards, and traffic signals where the map has them.</summary>
    static void Chowks(Transform root, RealPlan.City city, float s0, float s1)
    {
        signalBody = Day1Setup.Mat("Signal_Body", new Color(0.08f, 0.08f, 0.09f), 0.4f);
        signalRed = Day1Setup.Mat("Signal_Red", new Color(0.9f, 0.1f, 0.05f), 0.5f);
        signalAmber = Day1Setup.Mat("Signal_Amber", new Color(1f, 0.65f, 0.05f), 0.5f);
        signalGreen = Day1Setup.Mat("Signal_Green", new Color(0.1f, 0.9f, 0.3f), 0.5f);
        foreach (var m in new[] { signalRed, signalAmber, signalGreen }) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(m); }
        var boardMat = RoadBuilder.Streamer != null ? RoadBuilder.Streamer.assets.boards : null;
        var post = Day1Setup.Mat("Town_Post", new Color(0.45f, 0.46f, 0.48f), 0.4f, 0.5f);
        int made = 0;
        foreach (var ch in city.chowks)
        {
            if (!road.ProjectNear(new Vector3(ch.xy.x, 0f, ch.xy.y), Corridor + 40f, out float cs, out float cl)) continue;
            if (cs < s0 - 20f || cs > s1 + 20f || Mathf.Abs(cl) > 45f) continue;
            float half = road.HalfWidthAt(Mathf.Clamp(cs, 0f, road.Length));
            // the name board on a pole at the left corner, facing the traffic
            int cell = RoadBuilder.BoardCell("c:" + ch.name);
            road.PoseAt(Mathf.Clamp(cs - 22f, 0f, road.Length), -(half + 1.6f), out var bp, out var br);
            bp.y = Ground(new Vector2(bp.x, bp.z));
            var b = new GameObject("Chowk_" + ch.name).transform;
            b.SetParent(root, false);
            b.SetPositionAndRotation(bp, br);
            Day1Setup.Part(PrimitiveType.Cylinder, "Pole", b, new Vector3(0f, 2.1f, 0f), new Vector3(0.12f, 2.1f, 0.12f), post);
            if (boardMat != null && cell >= 0)
            {
                var uv = RoadBuilder.BoardUv(cell);
                var face = new Mesh4(1);
                Vector3 o = new Vector3(0f, 4.6f, -0.08f), r = new Vector3(1.6f, 0f, 0f), u = new Vector3(0f, 0.7f, 0f);
                face.Quad(0, o + r - u, o - r - u, o - r + u, o + r + u, new Vector2(uv.x, uv.y), new Vector2(uv.z, uv.w));
                var go = new GameObject("Face"); go.transform.SetParent(b, false);
                go.AddComponent<MeshFilter>().sharedMesh = face.Save($"{S.id}_{root.name}_Chowk_{made}");
                go.AddComponent<MeshRenderer>().sharedMaterial = boardMat;
            }
            else
            {
                Day1Setup.Part(PrimitiveType.Cube, "Board", b, new Vector3(0f, 4.6f, 0f), new Vector3(3.2f, 1.2f, 0.06f), Day1Setup.Mat("Sign_Blue", new Color(0.05f, 0.22f, 0.55f), 0.3f));
                RoadBuilder.MakeText(b, ch.name.ToUpperInvariant(), 0.28f, Color.white, new Vector3(0f, 4.6f, -0.05f)).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            // signals: where the map has a signal within 50 m, or at every named square
            bool signals = ch.name.ToLowerInvariant().Contains("square") || city.signals.Exists(q => Vector2.Distance(q, ch.xy) < 50f);
            if (signals)
                foreach (var (ds, side) in new[] { (-14f, -1f), (14f, 1f) })
                {
                    float ss = Mathf.Clamp(cs + ds, 0f, road.Length);
                    road.PoseAt(ss, side * (road.HalfWidthAt(ss) + 0.8f), out var sp, out var sr);
                    sp.y = Ground(new Vector2(sp.x, sp.z));
                    Signal(root, sp, side < 0 ? sr : sr * Quaternion.Euler(0f, 180f, 0f), road.HalfWidthAt(ss));
                }
            made++;
        }
        if (made > 0) Debug.Log($"Chowks on the road: {made}");
        ChowkSquares(root, city, s0, s1);
    }

    /// <summary>
    /// The squares themselves: on our road, zebra crossings across both arms of the chowk and a statue on a stone plinth at
    /// a corner (off the carriageway, as the town's leaders stand at its squares); off our road, a roundabout gets its
    /// raised island - a kerb, a lawn and the statue or a memorial column in the middle - sized to the space the streets
    /// round it leave.
    /// </summary>
    static void ChowkSquares(Transform root, RealPlan.City city, float s0, float s1)
    {
        var paint = new Mesh4(1);
        var stone = Day1Setup.Mat("Chowk_Stone", new Color(0.62f, 0.6f, 0.56f), 0.2f);
        var bronze = Day1Setup.Mat("Chowk_Bronze", new Color(0.36f, 0.27f, 0.16f), 0.55f, 0.6f);
        var grass = Day1Setup.Mat("Chowk_Lawn", new Color(0.26f, 0.5f, 0.2f), 0.05f);
        var kerbM = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Kerb.mat") ?? stone;
        var marking = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Marking.mat");
        void Statue(Transform parent, Vector3 foot, Quaternion rot, bool column)
        {
            var t = new GameObject(column ? "Memorial" : "Statue").transform; t.SetParent(parent, false); t.SetPositionAndRotation(foot, rot);
            Day1Setup.Part(PrimitiveType.Cube, "Plinth", t, new Vector3(0f, 0.6f, 0f), new Vector3(2.6f, 1.2f, 2.6f), stone);
            Day1Setup.Part(PrimitiveType.Cube, "Pedestal", t, new Vector3(0f, 1.9f, 0f), new Vector3(1.3f, 1.4f, 1.3f), stone);
            if (column)
            {
                Day1Setup.Part(PrimitiveType.Cylinder, "Column", t, new Vector3(0f, 5.1f, 0f), new Vector3(0.7f, 2.5f, 0.7f), stone);
                Day1Setup.Part(PrimitiveType.Sphere, "Top", t, new Vector3(0f, 7.85f, 0f), new Vector3(0.9f, 0.9f, 0.9f), bronze);
                return;
            }
            // a standing figure in bronze: legs, coat, shoulders, head, an arm raised
            Day1Setup.Part(PrimitiveType.Cube, "Legs", t, new Vector3(0f, 3.15f, 0f), new Vector3(0.5f, 1.1f, 0.32f), bronze);
            Day1Setup.Part(PrimitiveType.Cylinder, "Coat", t, new Vector3(0f, 4.1f, 0f), new Vector3(0.62f, 0.55f, 0.42f), bronze);
            Day1Setup.Part(PrimitiveType.Cube, "Shoulders", t, new Vector3(0f, 4.65f, 0f), new Vector3(0.8f, 0.2f, 0.36f), bronze);
            Day1Setup.Part(PrimitiveType.Sphere, "Head", t, new Vector3(0f, 5.0f, 0f), new Vector3(0.36f, 0.42f, 0.38f), bronze);
            var arm = Day1Setup.Part(PrimitiveType.Cube, "Arm", t, new Vector3(0.42f, 4.95f, 0.12f), new Vector3(0.14f, 0.75f, 0.14f), bronze);
            arm.transform.localRotation = Quaternion.Euler(-35f, 0f, -20f);
        }
        int squares = 0, islands = 0;
        foreach (var ch in city.chowks)
        {
            if (!road.ProjectNear(new Vector3(ch.xy.x, 0f, ch.xy.y), Corridor + 40f, out float cs, out float cl)) continue;
            if (cs < s0 - 20f || cs > s1 + 20f) continue;
            if (Mathf.Abs(cl) <= 45f)
            {
                // zebra crossings across our road on both arms of the square
                foreach (float ds in new[] { -11f, 11f })
                {
                    float zs = Mathf.Clamp(cs + ds, 1f, road.Length - 1f), half = road.HalfWidthAt(zs);
                    for (float x = -half + 0.6f; x <= half - 0.6f; x += 1.0f)
                    {
                        road.PoseAt(zs - 1.5f, x - 0.25f, out var a, out _); road.PoseAt(zs - 1.5f, x + 0.25f, out var b, out _);
                        road.PoseAt(zs + 1.5f, x + 0.25f, out var c, out _); road.PoseAt(zs + 1.5f, x - 0.25f, out var d, out _);
                        var up = Vector3.up * 0.035f;
                        paint.Quad(0, b + up, a + up, d + up, c + up, Vector2.zero, Vector2.one);
                    }
                }
                // the statue at the near left corner, clear of the carriageway and its footpath
                float ss = Mathf.Clamp(cs - 17f, 0f, road.Length);
                road.PoseAt(ss, -(road.HalfWidthAt(ss) + 5.5f), out var sp, out var sr);
                sp.y = Ground(new Vector2(sp.x, sp.z));
                Statue(root, sp, sr * Quaternion.Euler(0f, 90f, 0f), false);
                squares++;
            }
            else if (ch.roundabout && Mathf.Abs(cl) < Corridor)
            {
                // the island: as big as the streets round it allow
                float near = float.MaxValue;
                foreach (var st in city.streets)
                    for (int i = 1; i < st.line.Count; i++)
                        near = Mathf.Min(near, DistToSeg(ch.xy, st.line[i - 1], st.line[i]) - StreetWidth(st.type) * 0.5f);
                float rad = Mathf.Clamp(near - 1f, 0f, 12f);
                if (rad < 3f) continue;
                float gy = Ground(ch.xy);
                var isle = new GameObject("Roundabout_" + ch.name).transform; isle.SetParent(root, false);
                isle.position = new Vector3(ch.xy.x, gy, ch.xy.y);
                Day1Setup.Part(PrimitiveType.Cylinder, "Kerb", isle, new Vector3(0f, 0.12f, 0f), new Vector3(rad * 2f, 0.12f, rad * 2f), kerbM);
                Day1Setup.Part(PrimitiveType.Cylinder, "Lawn", isle, new Vector3(0f, 0.15f, 0f), new Vector3(rad * 2f - 0.6f, 0.12f, rad * 2f - 0.6f), grass);
                Statue(isle, isle.position + Vector3.up * 0.25f, Quaternion.identity, ch.name.Length % 3 == 0);
                islands++;
            }
        }
        if (paint.v.Count > 0 && marking != null)
        {
            var go = new GameObject("ChowkCrossings"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = paint.Save($"{S.id}_{root.name}_ChowkCrossings");
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = marking; r.shadowCastingMode = ShadowCastingMode.Off;
        }
        if (squares + islands > 0) Debug.Log($"Chowk squares: {squares} on the road, {islands} roundabout islands");
    }

    /// <summary>A cantilever traffic signal: pole, arm over the road, red / amber / green lamps facing the traffic (lit by TrafficSignal).</summary>
    static void Signal(Transform root, Vector3 foot, Quaternion rot, float roadHalf)
    {
        var t = new GameObject("TrafficSignal").transform;
        t.SetParent(root, false);
        t.SetPositionAndRotation(foot, rot);
        Day1Setup.Part(PrimitiveType.Cylinder, "Pole", t, new Vector3(0f, 2.9f, 0f), new Vector3(0.18f, 2.9f, 0.18f), signalBody);
        Day1Setup.Part(PrimitiveType.Cube, "Arm", t, new Vector3(roadHalf * 0.45f, 5.6f, 0f), new Vector3(roadHalf * 0.9f, 0.14f, 0.14f), signalBody);
        var lamps = new List<Renderer>();
        foreach (var (x, y0) in new[] { (0f, 2.6f), (roadHalf * 0.8f, 5.0f) })
        {
            Day1Setup.Part(PrimitiveType.Cube, "Head", t, new Vector3(x, y0, 0f), new Vector3(0.36f, 1.05f, 0.3f), signalBody);
            var mats = new[] { signalRed, signalAmber, signalGreen };
            for (int k = 0; k < 3; k++)
                lamps.Add(Day1Setup.Part(PrimitiveType.Sphere, "Lamp" + k, t, new Vector3(x, y0 + 0.33f - k * 0.33f, -0.16f), new Vector3(0.22f, 0.22f, 0.06f), mats[k]).GetComponent<Renderer>());
        }
        var col = t.gameObject.AddComponent<CapsuleCollider>(); col.radius = 0.2f; col.height = 6f; col.center = new Vector3(0f, 3f, 0f);
        var sig = t.gameObject.AddComponent<TrafficSignal>();
        sig.lamps = lamps.ToArray();
    }

    /// <summary>Real landmarks from the map: the Zero Mile stone (Nagpur), a fort on its hill, stadiums, statues and memorials.</summary>
    static void Landmarks(Transform root, RealPlan.City city, float s0, float s1, System.Func<Vector3, Vector3, bool> free, List<Rect> treeClear)
    {
        var stone = Day1Setup.Mat("Landmark_Sandstone", new Color(0.78f, 0.62f, 0.44f), 0.15f);
        var fortStone = Day1Setup.Mat("Landmark_FortStone", new Color(0.55f, 0.50f, 0.44f), 0.1f);
        var white = Day1Setup.Mat("Landmark_White", new Color(0.92f, 0.91f, 0.88f), 0.2f);
        var done = new HashSet<string>();
        foreach (var pl in city.places)
        {
            string low = pl.name.ToLowerInvariant();
            if (done.Contains(low) || !NearOurRoad(pl.xy, s0, s1, out float lat, out float ps)) continue;
            float half = road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length));
            if (Mathf.Abs(lat) < half + 6f) continue;
            var c = new Vector3(pl.xy.x, Ground(pl.xy), pl.xy.y);
            var m = new Mesh4(1);
            bool made = false;
            if (low.Contains("zero mile"))
            {
                // the Zero Mile stone: a sandstone pillar on a stepped base, four horse figures and a small pavilion
                for (int k = 0; k < 3; k++) m.Box(0, c + Vector3.up * (0.25f + k * 0.5f), Quaternion.identity, new Vector3(7f - k * 1.6f, 0.5f, 7f - k * 1.6f), Vector2.zero, Vector2.one);
                m.Box(0, c + Vector3.up * 3.6f, Quaternion.identity, new Vector3(0.9f, 4.4f, 0.9f), Vector2.zero, Vector2.one);
                m.Box(0, c + Vector3.up * 6.0f, Quaternion.identity, new Vector3(1.3f, 0.4f, 1.3f), Vector2.zero, Vector2.one);
                foreach (var d in new[] { new Vector3(2.4f, 0, 2.4f), new Vector3(-2.4f, 0, 2.4f), new Vector3(2.4f, 0, -2.4f), new Vector3(-2.4f, 0, -2.4f) })
                {
                    var hp = c + d + Vector3.up * 1.5f;
                    m.Box(0, hp + Vector3.up * 0.7f, Quaternion.LookRotation(-d), new Vector3(0.5f, 0.7f, 1.5f), Vector2.zero, Vector2.one);
                    m.Box(0, hp + Vector3.up * 1.3f + (-d.normalized) * 0.7f, Quaternion.LookRotation(-d), new Vector3(0.3f, 0.8f, 0.4f), Vector2.zero, Vector2.one);
                    foreach (var leg in new[] { new Vector3(0.15f, 0, 0.5f), new Vector3(-0.15f, 0, 0.5f), new Vector3(0.15f, 0, -0.5f), new Vector3(-0.15f, 0, -0.5f) })
                        m.Box(0, hp + Quaternion.LookRotation(-d) * leg + Vector3.up * 0.15f, Quaternion.identity, new Vector3(0.12f, 0.7f, 0.12f), Vector2.zero, Vector2.one);
                }
                Put(root, "ZeroMile", m, stone, true); made = true;
            }
            else if (pl.type == "castle" || pl.type == "fort" || low.Contains(" fort"))
            {
                // a fort on its hill: the ground is raised by the world streamer, stone walls with round bastions on top, a flag
                float hill = 12f;
                var frame = new GameObject("FortFrame").transform; frame.position = c;
                RoadBuilder.AddFlat(frame, new Rect(-32f, -32f, 64f, 64f), c.y + hill, 0f, 45f);
                Object.DestroyImmediate(frame.gameObject);
                var top = c + Vector3.up * hill;
                foreach (var (o, rot) in new[] { (new Vector3(0, 0, 28), 0f), (new Vector3(0, 0, -28), 0f), (new Vector3(28, 0, 0), 90f), (new Vector3(-28, 0, 0), 90f) })
                    m.Box(0, top + o + Vector3.up * 3f, Quaternion.Euler(0f, rot, 0f), new Vector3(56f, 6f, 2.2f), Vector2.zero, Vector2.one);
                foreach (var o in new[] { new Vector3(28, 0, 28), new Vector3(-28, 0, 28), new Vector3(28, 0, -28), new Vector3(-28, 0, -28) })
                    for (int k = 0; k < 6; k++) m.Box(0, top + o + Vector3.up * (1f + k * 1.2f), Quaternion.Euler(0f, k * 15f, 0f), new Vector3(7f, 1.2f, 7f), Vector2.zero, Vector2.one);
                m.Box(0, top + new Vector3(0f, 8f, 0f), Quaternion.identity, new Vector3(0.15f, 16f, 0.15f), Vector2.zero, Vector2.one);
                Put(root, "Fort_" + pl.name.Replace(" ", ""), m, fortStone, true);
                treeClear.Add(new Rect(c.x - 32f, c.z - 32f, 64f, 64f));
                made = true;
            }
            else if (pl.type == "stadium")
            {
                // tiered stands around an oval and four floodlight towers
                for (int k = 0; k < 28; k++)
                {
                    float a = k / 28f * Mathf.PI * 2f;
                    var p = c + new Vector3(Mathf.Cos(a) * 70f, 0f, Mathf.Sin(a) * 55f);
                    var rot = Quaternion.LookRotation(c - p);
                    for (int t = 0; t < 4; t++) m.Box(0, p + rot * new Vector3(0f, 1.5f + t * 2.2f, -t * 2.6f), rot, new Vector3(16.5f, 3f, 3f), Vector2.zero, Vector2.one);
                }
                foreach (var o in new[] { new Vector3(62, 0, 48), new Vector3(-62, 0, 48), new Vector3(62, 0, -48), new Vector3(-62, 0, -48) })
                {
                    m.Box(0, c + o + Vector3.up * 17f, Quaternion.identity, new Vector3(1.2f, 34f, 1.2f), Vector2.zero, Vector2.one);
                    m.Box(0, c + o + Vector3.up * 34.5f, Quaternion.LookRotation(-o), new Vector3(5f, 3f, 0.6f), Vector2.zero, Vector2.one);
                }
                Put(root, "Stadium_" + pl.name.Replace(" ", ""), m, white, true);
                treeClear.Add(new Rect(c.x - 80f, c.z - 65f, 160f, 130f));
                made = true;
            }
            else if (pl.type == "monument" || pl.type == "memorial" || pl.type == "attraction" || low.Contains("statue"))
            {
                if (!free(c, Vector3.zero)) continue;
                for (int k = 0; k < 3; k++) m.Box(0, c + Vector3.up * (0.2f + k * 0.4f), Quaternion.identity, new Vector3(4f - k, 0.4f, 4f - k), Vector2.zero, Vector2.one);
                m.Box(0, c + Vector3.up * 2.6f, Quaternion.identity, new Vector3(0.8f, 2.8f, 0.8f), Vector2.zero, Vector2.one);
                m.Box(0, c + Vector3.up * 4.6f, Quaternion.identity, new Vector3(0.5f, 1.2f, 0.5f), Vector2.zero, Vector2.one);
                Put(root, "Monument_" + done.Count, m, stone, true);
                made = true;
            }
            if (made) done.Add(low);
        }
        if (done.Count > 0) Debug.Log("Landmarks: " + string.Join(", ", done));
    }
}
