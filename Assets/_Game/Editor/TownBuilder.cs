using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Towns along a route, so a trip goes from city to city instead of between two bus stands in empty fields:
///   the first and last ~220 m of every road are the town: two- to five-storey buildings with shops on the ground floor
///   (Marathi and English signboards from the town atlas), a second row of taller blocks behind, footpaths with
///   black-and-yellow kerbs, street lights, side streets at the junction turns, a temple, a school, a petrol pump,
///   and an arch at the city limit ("स्वागत" coming in, "धन्यवाद" going out);
///   every village stop gets a cluster of houses with tiled or tin roofs, a few shops, a temple and the gram panchayat.
/// Everything of one town is a single mesh with one material (cheap to draw); windows and shop signs light up at night
/// (DayNight switches the material named Town_Facades). Box colliders keep the bus out of the buildings.
/// Art comes from tools/make_art.py (Assets/_Game/Art/Town).
/// </summary>
public static class TownBuilder
{
    const string Art = "Assets/_Game/Art";
    const int CellPx = 256, AtlasPx = 2048, PadPx = 6;

    static RoadPath road;
    static readonly List<Vector3> junctionPoints = new List<Vector3>();

    /// <summary>A city street's mouth on our road (CityBuilder): the footpath and kerb along the road stay open there.</summary>
    internal static void AddMouth(Vector3 p) => junctionPoints.Add(p);
    static RouteSpec S;
    static Material facades, lamp, post, footpath, kerb, asphalt, marking;
    static readonly List<(Vector2 c, Vector2 ax, Vector2 ay, Vector2 half)> occupied = new List<(Vector2, Vector2, Vector2, Vector2)>();
    static readonly List<Rect> treeClear = new List<Rect>();
    static readonly List<(Vector3 p, Quaternion r, Vector3 size)> colliders = new List<(Vector3, Quaternion, Vector3)>();
    static System.Random rnd;

    // ------------------------------------------------------------------ mesh helper

    class TM
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();
        public Matrix4x4 m = Matrix4x4.identity;

        /// <summary>
        /// Quad listed as seen from the side that should be visible: a bottom-RIGHT, b bottom-left, c top-left, d top-right
        /// (clockwise). The texture is laid on unmirrored (b gets the cell's bottom-left corner).
        /// </summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect r)
        {
            int s = v.Count;
            v.Add(m.MultiplyPoint3x4(b)); v.Add(m.MultiplyPoint3x4(a)); v.Add(m.MultiplyPoint3x4(d)); v.Add(m.MultiplyPoint3x4(c));   // BL BR TR TL
            uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMin, r.yMax));
            t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
        }

        /// <summary>Triangle listed clockwise as seen from the visible side.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Rect r)
        {
            int s = v.Count;
            v.Add(m.MultiplyPoint3x4(a)); v.Add(m.MultiplyPoint3x4(b)); v.Add(m.MultiplyPoint3x4(c));
            uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMax, r.yMin)); uv.Add(new Vector2(r.center.x, r.yMax));
            t.AddRange(new[] { s, s + 1, s + 2 });
        }

        /// <summary>A box in local space (x across, y up, z towards the front); all faces use one cell.</summary>
        public void Box(Vector3 min, Vector3 max, Rect r)
        {
            Vector3 a = new Vector3(min.x, min.y, max.z), b = new Vector3(max.x, min.y, max.z), c = new Vector3(max.x, max.y, max.z), d = new Vector3(min.x, max.y, max.z);
            Vector3 e = new Vector3(max.x, min.y, min.z), f = new Vector3(min.x, min.y, min.z), g = new Vector3(min.x, max.y, min.z), h = new Vector3(max.x, max.y, min.z);
            Quad(a, b, c, d, r); Quad(e, f, g, h, r); Quad(f, a, d, g, r); Quad(b, e, h, c, r); Quad(d, c, h, g, r);
            // the underside of anything held up off the ground (a canopy, a balcony, a sign board, a cornice): seen from the
            // street below it had been missing, the part see-through from under it
            if (min.y > 0.25f) Quad(f, e, b, a, r);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Directory.CreateDirectory("Assets/_Game/Models/Town");
            AssetDatabase.CreateAsset(mesh, $"Assets/_Game/Models/Town/{name}.asset");
            return mesh;
        }
    }

    /// <summary>UV rectangle of an atlas cell (column, row from the top), inside its padding.</summary>
    static Rect Cell(int col, int row)
    {
        float u0 = (col * CellPx + PadPx) / (float)AtlasPx, u1 = ((col + 1) * CellPx - PadPx) / (float)AtlasPx;
        float v1 = 1f - (row * CellPx + PadPx) / (float)AtlasPx, v0 = 1f - ((row + 1) * CellPx - PadPx) / (float)AtlasPx;
        return Rect.MinMaxRect(u0, v0, u1, v1);
    }
    static Rect Facade(int k) => Cell(k % 8, k / 8);              // 16 upper-floor bays
    static Rect Shop(int k) => Cell(k % 8, 2 + k / 8);            // 16 shop fronts
    static Rect Wall(int k) => Cell(k % 8, 4);
    static Rect Roof(int k) => Cell(k % 8, 5);
    static Rect House(int k) => Cell(k % 8, 6);
    static Rect Special(int k) => Cell(k, 7);                     // 0 temple 1 petrol pump 2 bank 3 school 4 hospital 5 gram panchayat 6 police 7 cinema

    // ------------------------------------------------------------------ entry

    internal static void AddTowns(RouteSpec spec)
    {
        S = spec;
        road = Object.FindAnyObjectByType<RoadPath>();
        if (road == null) { Debug.LogError("TownBuilder: no road"); return; }
        rnd = new System.Random(spec.terrainSeed * 31 + 5);
        occupied.Clear(); treeClear.Clear(); colliders.Clear(); junctionPoints.Clear();
        MakeMaterials();

        var holder = new GameObject("Towns").transform;
        float L = road.Length;
        BlockStopsAndStands();
        var junctions = JunctionStubs(holder);

        if (spec.plan != null && spec.cityStart > 0f)
        {
            // real cities from OpenStreetMap, plus footpaths and street lights along the bus's road through them
            int a = CityBuilder.Build(holder, spec, spec.plan.start, true, (pos, size) => Free(Rect2(pos, Quaternion.identity, 3f, 3f)), treeClear);
            int b = CityBuilder.Build(holder, spec, spec.plan.end, false, (pos, size) => Free(Rect2(pos, Quaternion.identity, 3f, 3f)), treeClear);
            Debug.Log($"Real cities for {spec.id}: {a} + {b} buildings from OpenStreetMap");
            // where the map has few buildings (small towns), generated shops and houses fill the gaps around the real ones
            BuildTown(holder, "Town_" + spec.fromCity, 25f, spec.cityStart, true, spec.from.stopId, a < 80);
            BuildTown(holder, "Town_" + spec.toCity, spec.cityEnd, L - 25f, false, spec.to.stopId, b < 80);
            foreach (var v in spec.villages) BuildVillage(holder, v);
            Arch(holder, spec.cityStart + 25f, false, spec.fromCity);
            Arch(holder, spec.cityEnd - 25f, true, spec.toCity);
        }
        else
        {
            BuildTown(holder, "Town_" + spec.fromCity, 40f, 225f, true, spec.from.stopId);
            BuildTown(holder, "Town_" + spec.toCity, L - 225f, L - 40f, false, spec.to.stopId);
            foreach (var v in spec.villages) BuildVillage(holder, v);
            Arch(holder, 238f, false, spec.fromCity);
            Arch(holder, L - 238f, true, spec.toCity);
        }

        // colliders
        var col = new GameObject("TownColliders").transform;
        col.SetParent(holder, false);
        foreach (var (p, r, size) in colliders)
        {
            var go = new GameObject("Block");
            go.transform.SetParent(col, false);
            go.transform.SetPositionAndRotation(p, r);
            go.AddComponent<BoxCollider>().size = size;
        }
        foreach (var r in treeClear) RoadBuilder.AddClear(Vector3.zero, 0f, r);         // no trees inside the buildings
        foreach (var r in holder.GetComponentsInChildren<MeshRenderer>())
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        Debug.Log($"Towns for {spec.id}: {colliders.Count} buildings, {junctions} side streets");
    }

    static void MakeMaterials()
    {
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Town/town_atlas.png");
        var emit = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Town/town_atlas_emit.png");
        facades = Day1Setup.Mat("Town_Facades", Color.white, 0.12f, 0f, atlas);
        CityBuilder.FacadeMaps(facades);
        if (emit != null)
        {
            facades.SetTexture("_EmissionMap", emit);
            facades.EnableKeyword("_EMISSION");
            facades.SetColor("_EmissionColor", Color.black);          // DayNight lights the windows at night
            facades.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(facades);
        }
        lamp = Day1Setup.Mat("StreetLamp", new Color(1f, 0.92f, 0.7f), 0.3f);
        lamp.EnableKeyword("_EMISSION"); lamp.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(lamp);
        post = Day1Setup.Mat("Town_Post", new Color(0.45f, 0.46f, 0.48f), 0.4f, 0.5f);
        var tiles = Day1Setup.MakeTexture("footpath_tiles", 64, 64, (x, y) =>
        {
            bool joint = x % 32 < 2 || y % 32 < 2;
            float n = Mathf.PerlinNoise(x * 0.2f, y * 0.2f) * 0.06f;
            float g = (joint ? 0.42f : 0.62f) + n;
            return new Color(g, g * 0.97f, g * 0.93f);
        });
        footpath = Day1Setup.Mat("Town_Footpath", Color.white, 0.1f, 0f, tiles);
        kerb = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Kerb.mat");
        if (kerb == null) kerb = post;
        asphalt = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/{S.id}_Road_Asphalt.mat");
        marking = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Road_Marking.mat");
    }

    // ------------------------------------------------------------------ space bookkeeping (2D oriented rectangles)

    static Vector2 XZ(Vector3 p) => new Vector2(p.x, p.z);

    static bool Overlaps((Vector2 c, Vector2 ax, Vector2 ay, Vector2 half) a, (Vector2 c, Vector2 ax, Vector2 ay, Vector2 half) b)
    {
        foreach (var axis in new[] { a.ax, a.ay, b.ax, b.ay })
        {
            float ra = a.half.x * Mathf.Abs(Vector2.Dot(a.ax, axis)) + a.half.y * Mathf.Abs(Vector2.Dot(a.ay, axis));
            float rb = b.half.x * Mathf.Abs(Vector2.Dot(b.ax, axis)) + b.half.y * Mathf.Abs(Vector2.Dot(b.ay, axis));
            if (Mathf.Abs(Vector2.Dot(b.c - a.c, axis)) > ra + rb) return false;
        }
        return true;
    }

    static (Vector2, Vector2, Vector2, Vector2) Rect2(Vector3 centre, Quaternion rot, float width, float depth)
    {
        var ax = XZ(rot * Vector3.right).normalized; var ay = XZ(rot * Vector3.forward).normalized;
        return (XZ(centre), ax, ay, new Vector2(width * 0.5f, depth * 0.5f));
    }

    static bool Free((Vector2, Vector2, Vector2, Vector2) r)
    {
        foreach (var o in occupied) if (Overlaps(r, o)) return false;
        return true;
    }

    /// <summary>Every corner of the footprint must be clear of the road (and its shoulder plus a margin).</summary>
    static bool ClearOfRoad(Vector3 centre, Quaternion rot, float width, float depth, float margin)
    {
        for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
            {
                var corner = centre + rot * new Vector3(i * width * 0.5f, 0f, j * depth * 0.5f);
                road.Project(corner, out float s, out float lat);
                if (s < 3f || s > road.Length - 3f) return false;            // too close to a stand
                if (Mathf.Abs(lat) < road.HalfWidthAt(s) + margin) return false;
            }
        return true;
    }

    static void Claim(Vector3 centre, Quaternion rot, float width, float depth, float height)
    {
        occupied.Add(Rect2(centre, rot, width, depth));
        colliders.Add((centre + Vector3.up * height * 0.5f, rot, new Vector3(width, height + 3f, depth)));
        var c = XZ(centre); float r = Mathf.Max(width, depth) * 0.6f + 1.5f;
        treeClear.Add(new Rect(c.x - r, c.y - r, 2f * r, 2f * r));
    }

    static void BlockStopsAndStands()
    {
        foreach (var z in Object.FindObjectsByType<BusStop>())
        {
            var p = z.transform.position;
            occupied.Add((XZ(p), Vector2.right, Vector2.up, new Vector2(z.villageStop ? 26f : 24f, z.villageStop ? 26f : 24f)));
        }
        var stands = GameObject.Find("Stands");
        if (stands != null)
            foreach (Transform t in stands.transform)
                if (t.name.StartsWith("Stand_"))
                {
                    // its own footprint (the yard, the platforms, the buildings: every mesh, in the stand's frame) and 5 m
                    // round it; a 130 m square had kept the blocks round both stands bare
                    Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
                    foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                    {
                        if (mf.sharedMesh == null) continue;
                        var b = mf.sharedMesh.bounds;
                        for (int c = 0; c < 8; c++)
                        {
                            var corner = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                            var lp = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                            mn = Vector3.Min(mn, lp); mx = Vector3.Max(mx, lp);
                        }
                    }
                    if (mx.x > mn.x && mx.x - mn.x < 300f && mx.z - mn.z < 300f)
                        occupied.Add(Rect2(t.TransformPoint((mn + mx) * 0.5f), t.rotation, mx.x - mn.x + 10f, mx.z - mn.z + 10f));
                    else occupied.Add((XZ(t.position), Vector2.right, Vector2.up, new Vector2(65f, 65f)));
                    Debug.Log($"TOWN: {t.name} keeps {mx.x - mn.x + 10f:0} x {mx.z - mn.z + 10f:0} m free of buildings");
                }
        foreach (var r in Object.FindObjectsByType<Transform>())
            if (r.name.StartsWith("Dhaba_")) occupied.Add((XZ(r.position), Vector2.right, Vector2.up, new Vector2(14f, 14f)));
    }

    // ------------------------------------------------------------------ side streets at the town junctions

    static int JunctionStubs(Transform holder)
    {
        if (S.waypoints == null || S.waypoints.Length < 3) return 0;
        var tm = new TM();
        var mk = new TM();
        int count = 0;
        for (int i = 1; i < S.waypoints.Length - 1; i++)
        {
            var w = S.waypoints[i];
            if (w.z > 32f) continue;                                         // only the tight town corners
            var p = new Vector3(w.x, 0f, w.y);
            road.Project(p, out float s, out _);
            road.PoseAt(s, 0f, out var onRoad, out _);
            p.y = onRoad.y;
            var a = new Vector3(w.x - S.waypoints[i - 1].x, 0f, w.y - S.waypoints[i - 1].y).normalized;
            var b = new Vector3(S.waypoints[i + 1].x - w.x, 0f, S.waypoints[i + 1].y - w.y).normalized;
            foreach (var dir in new[] { a, -b })
            {
                // the side street starts at the far edge of the corner and runs 60 m into the town
                var rot = Quaternion.LookRotation(dir);
                var start = p + dir * 6f;
                junctionPoints.Add(start);
                tm.m = Matrix4x4.TRS(start, rot, Vector3.one);
                tm.Quad(new Vector3(3.5f, 0.0f, -2f), new Vector3(-3.5f, 0.0f, -2f), new Vector3(-3.5f, 0.0f, 60f), new Vector3(3.5f, 0.0f, 60f), new Rect(0f, 0f, 1f, 62f / 7f));
                mk.m = tm.m;
                for (float z = 4f; z < 58f; z += 9f) mk.Quad(new Vector3(0.08f, 0.03f, z), new Vector3(-0.08f, 0.03f, z), new Vector3(-0.08f, 0.03f, z + 4f), new Vector3(0.08f, 0.03f, z + 4f), new Rect(0f, 0f, 1f, 1f));
                mk.Quad(new Vector3(3.4f, 0.03f, 2.5f), new Vector3(-3.4f, 0.03f, 2.5f), new Vector3(-3.4f, 0.03f, 2.9f), new Vector3(3.4f, 0.03f, 2.9f), new Rect(0f, 0f, 1f, 1f));   // stop line
                occupied.Add(Rect2(start + dir * 30f, rot, 12f, 66f));
                var frame = new GameObject("Frame").transform;
                frame.SetPositionAndRotation(start, rot);
                RoadBuilder.AddFlat(frame, new Rect(-6f, -2f, 12f, 64f), p.y - 0.31f, 0f, 8f);
                Object.DestroyImmediate(frame.gameObject);
                count++;
            }
        }
        if (tm.v.Count > 0 && asphalt != null)
        {
            var go = new GameObject("SideStreets");
            go.transform.SetParent(holder, false);
            var mesh = tm.ToMesh(S.id + "_SideStreets");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = asphalt;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            var mgo = new GameObject("SideStreetMarkings");
            mgo.transform.SetParent(holder, false);
            mgo.AddComponent<MeshFilter>().sharedMesh = mk.ToMesh(S.id + "_SideStreetMarkings");
            mgo.AddComponent<MeshRenderer>().sharedMaterial = marking != null ? marking : post;
        }
        return count;
    }

    // ------------------------------------------------------------------ towns

    /// <summary>Marks a real (OpenStreetMap) building's footprint as taken.</summary>
    internal static void ClaimPoly(List<Vector2> poly)
    {
        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
        foreach (var q in poly) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
        occupied.Add((new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f), Vector2.right, Vector2.up, new Vector2((x1 - x0) * 0.5f + 1f, (z1 - z0) * 0.5f + 1f)));
    }

    static void BuildTown(Transform holder, string name, float s0, float s1, bool start, string standId, bool buildings = true)
    {
        if (buildings && s1 - s0 > 500f)
        {
            // a long real city part: generated buildings only near the stand end, plus the footpaths and lights everywhere
            if (start) { BuildTown(holder, name, s0, s0 + 450f, true, standId, true); BuildTown(holder, name + "_Out", s0 + 450f, s1, true, standId, false); }
            else { BuildTown(holder, name + "_In", s0, s1 - 450f, false, standId, false); BuildTown(holder, name, s1 - 450f, s1, false, standId, true); }
            return;
        }
        if (!buildings)
        {
            var lampSpots = new List<Vector3>();
            foreach (int side in new[] { -1, 1 })
                for (float ls = s0; ls < s1; ls += 28f)
                {
                    road.PoseAt(ls, side * (road.HalfWidthAt(ls) + 0.7f), out var lp, out _);
                    lampSpots.Add(lp);
                }
            Footpaths(holder, name, s0, s1);
            StreetLights(holder, name, lampSpots);
            return;
        }
        var tm = new TM();
        var lamps = new List<Vector3>();
        int temple = rnd.Next(2), specialsLeft = 3;
        foreach (int side in new[] { -1, 1 })
        {
            float s = s0;
            while (s < s1)
            {
                int bays = 2 + rnd.Next(3);
                float width = bays * 4f, depth = 9f + (float)rnd.NextDouble() * 5f;
                float sc = s + width * 0.5f;
                float setback = road.HalfWidthAt(sc) + 2.6f;
                road.PoseAt(sc, side * (setback + depth * 0.5f), out var c, out var rr);
                var rot = Quaternion.LookRotation(rr * Vector3.right * -side, Vector3.up);   // front faces the road
                bool placed = false;
                if (ClearOfRoad(c, rot, width, depth, 2.2f) && Free(Rect2(c, rot, width, depth)))
                {
                    int floors = 1 + rnd.Next(4);
                    if (specialsLeft > 0 && rnd.NextDouble() < 0.12)
                    {
                        int kind = new[] { 3, 2, 4, 6, 7 }[rnd.Next(5)];
                        Special(tm, c, rot, width, depth, kind);
                        specialsLeft--;
                    }
                    else Building(tm, c, rot, bays, depth, floors, true);
                    Claim(c, rot, width, depth, 3.6f + floors * 3f);
                    placed = true;
                }
                // a second, taller row behind
                road.PoseAt(sc, side * (setback + depth + 5f + 7f), out var c2, out _);
                if (rnd.NextDouble() < 0.7 && ClearOfRoad(c2, rot, width, 14f, 8f) && Free(Rect2(c2, rot, width, 14f)))
                {
                    int floors2 = 3 + rnd.Next(4);
                    Building(tm, c2, rot, bays, 14f, floors2, false);
                    Claim(c2, rot, width, 14f, 3.6f + floors2 * 3f);
                }
                s += placed ? width + (float)rnd.NextDouble() * 1.5f : 3f;
            }
            // street lights and footpath on this side
            for (float ls = s0; ls < s1; ls += 28f)
            {
                road.PoseAt(ls, side * (road.HalfWidthAt(ls) + 0.7f), out var lp, out _);
                lamps.Add(lp);
            }
        }

        // a temple and a petrol pump just outside the built-up part
        TryPlace(tm, start ? s1 + 25f : s0 - 25f, -1, 12f, 12f, (m, cc, rr) => Temple(m, cc, rr));
        TryPlace(tm, start ? s1 + 50f : s0 - 50f, 1, 16f, 14f, (m, cc, rr) => PetrolPump(m, cc, rr));

        var go = new GameObject(name);
        go.transform.SetParent(holder, false);
        go.AddComponent<MeshFilter>().sharedMesh = tm.ToMesh(S.id + "_" + name);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = facades;
        mr.shadowCastingMode = ShadowCastingMode.On;
        FlushDecor(holder, name);
        Footpaths(holder, name, s0, s1);
        StreetLights(holder, name, lamps);
    }

    static void TryPlace(TM tm, float s, int side, float width, float depth, System.Action<TM, Vector3, Quaternion> build)
    {
        if (s < 30f || s > road.Length - 30f) return;
        float setback = road.HalfWidthAt(s) + 4f;
        road.PoseAt(s, side * (setback + depth * 0.5f), out var c, out var rr);
        var rot = Quaternion.LookRotation(rr * Vector3.right * -side, Vector3.up);
        if (!ClearOfRoad(c, rot, width, depth, 2.5f) || !Free(Rect2(c, rot, width, depth))) return;
        build(tm, c, rot);
        Claim(c, rot, width, depth, 6f);
    }

    /// <summary>A town building: shops (or a plain ground floor) and upper floors of one facade style, flat roof, water tank.</summary>
    /// <summary>Real 3D props for the buildings just made (Poly Haven, CC0): placed when the town's mesh is done (FlushDecor).</summary>
    static readonly List<(string id, Matrix4x4 at, float w, float h)> decor = new List<(string, Matrix4x4, float, float)>();

    /// <summary>
    /// Rolling shutters pulled down over about one shop front in seven (shops closed for the day, or gone for lunch), as on
    /// every Indian street. Its own random numbers (from the building's place), so the town's layout itself does not change.
    /// </summary>
    static void Decorate(Vector3 centre, Quaternion rot, int bays, float hd, int floors, bool shops)
    {
        var dr = new System.Random(Mathf.RoundToInt(centre.x * 13.1f + centre.z * 7.3f));
        float hw = bays * 2f;
        for (int j = 0; j < bays; j++)
        {
            float x0 = -hw + j * 4f;
            if (shops && dr.NextDouble() < 0.15)
                decor.Add(("rollershutter_door", Matrix4x4.TRS(centre + rot * new Vector3(x0 + 2f, 0.02f, hd), rot, Vector3.one), 3.4f, 3.1f));
            // (Poly Haven's AC unit is a film-quality model, about 20 k triangles a copy: far too heavy for a phone at 60 fps,
            // so the walls keep the atlas's painted AC units; only light models are placed here)
        }
    }

    /// <summary>Puts the collected props under the town (static, batched with it; nothing if the models were not downloaded).</summary>
    static void FlushDecor(Transform holder, string name)
    {
        if (decor.Count == 0) return;
        var dh = new GameObject(name + "_Props").transform;
        dh.SetParent(holder, false);
        int n = 0;
        foreach (var d in decor) if (PolyHavenModels.Place(d.id, dh, d.at, d.w, d.h) != null) n++;
        decor.Clear();
        if (n == 0) Object.DestroyImmediate(dh.gameObject);
    }

    static void Building(TM tm, Vector3 centre, Quaternion rot, int bays, float depth, int floors, bool shops)
    {
        float W = bays * 4f, hw = W * 0.5f, hd = depth * 0.5f;
        const float G = 3.6f, F = 3.0f;
        Decorate(centre, rot, bays, hd, floors, shops);
        float top = G + (floors - 1) * F;
        tm.m = Matrix4x4.TRS(centre, rot, Vector3.one);
        int style = rnd.Next(16), wall = rnd.Next(8), roof = new[] { 0, 2, 4, 6 }[rnd.Next(4)];
        for (int j = 0; j < bays; j++)
        {
            float x0 = -hw + j * 4f, x1 = x0 + 4f;
            var ground = shops ? Shop(rnd.Next(16)) : Facade(style);
            tm.Quad(new Vector3(x0, 0f, hd), new Vector3(x1, 0f, hd), new Vector3(x1, G, hd), new Vector3(x0, G, hd), ground);
            for (int k = 1; k < floors; k++)
            {
                float y0 = G + (k - 1) * F;
                tm.Quad(new Vector3(x0, y0, hd), new Vector3(x1, y0, hd), new Vector3(x1, y0 + F, hd), new Vector3(x0, y0 + F, hd), Facade(style));
            }
            if (shops)   // tin awning over the shop
                    tm.Quad(new Vector3(x0, G - 0.1f, hd + 1.4f), new Vector3(x1, G - 0.1f, hd + 1.4f), new Vector3(x1, G + 0.3f, hd), new Vector3(x0, G + 0.3f, hd), Roof(1));
        }
        // sides and back, one quad per floor so the wall texture is not stretched too far
        for (int k = 0; k < floors; k++)
        {
            float y0 = k == 0 ? 0f : G + (k - 1) * F, y1 = k == 0 ? G : y0 + F;
            tm.Quad(new Vector3(hw, y0, hd), new Vector3(hw, y0, -hd), new Vector3(hw, y1, -hd), new Vector3(hw, y1, hd), Wall(wall));
            tm.Quad(new Vector3(-hw, y0, -hd), new Vector3(-hw, y0, hd), new Vector3(-hw, y1, hd), new Vector3(-hw, y1, -hd), Wall(wall));
            tm.Quad(new Vector3(hw, y0, -hd), new Vector3(-hw, y0, -hd), new Vector3(-hw, y1, -hd), new Vector3(hw, y1, -hd), k == 0 ? Wall(wall) : Facade(style));
        }
        // parapet, roof, plinth
        tm.Box(new Vector3(-hw, top, -hd), new Vector3(hw, top + 0.6f, hd), Wall(wall));
        tm.Quad(new Vector3(-hw, top + 0.02f, hd), new Vector3(hw, top + 0.02f, hd), new Vector3(hw, top + 0.02f, -hd), new Vector3(-hw, top + 0.02f, -hd), Roof(roof));
        tm.Box(new Vector3(-hw, -2.5f, -hd), new Vector3(hw, 0f, hd), Wall(3));
        if (rnd.NextDouble() < 0.5)                                     // black plastic water tank on the roof
            tm.Box(new Vector3(hw - 2.2f, top + 0.6f, -hd + 1f), new Vector3(hw - 1f, top + 1.9f, -hd + 2.2f), Roof(5));
    }

    static void Special(TM tm, Vector3 centre, Quaternion rot, float width, float depth, int kind)
    {
        float hw = width * 0.5f, hd = depth * 0.5f, H = 5f;
        tm.m = Matrix4x4.TRS(centre, rot, Vector3.one);
        for (float x0 = -hw; x0 < hw - 0.1f; x0 += 4f)
            tm.Quad(new Vector3(x0, 0f, hd), new Vector3(x0 + 4f, 0f, hd), new Vector3(x0 + 4f, H, hd), new Vector3(x0, H, hd), Special(kind));
        tm.Quad(new Vector3(hw, 0f, hd), new Vector3(hw, 0f, -hd), new Vector3(hw, H, -hd), new Vector3(hw, H, hd), Wall(4));
        tm.Quad(new Vector3(-hw, 0f, -hd), new Vector3(-hw, 0f, hd), new Vector3(-hw, H, hd), new Vector3(-hw, H, -hd), Wall(4));
        tm.Quad(new Vector3(hw, 0f, -hd), new Vector3(-hw, 0f, -hd), new Vector3(-hw, H, -hd), new Vector3(hw, H, -hd), Wall(4));
        tm.Box(new Vector3(-hw, H, -hd), new Vector3(hw, H + 0.5f, hd), Wall(4));
        tm.Quad(new Vector3(-hw, H + 0.02f, hd), new Vector3(hw, H + 0.02f, hd), new Vector3(hw, H + 0.02f, -hd), new Vector3(-hw, H + 0.02f, -hd), Roof(0));
        tm.Box(new Vector3(-hw, -2.5f, -hd), new Vector3(hw, 0f, hd), Wall(3));
    }

    static void Temple(TM tm, Vector3 centre, Quaternion rot)
    {
        tm.m = Matrix4x4.TRS(centre, rot, Vector3.one);
        const float hw = 3.5f, H = 4.5f;
        tm.Box(new Vector3(-4.5f, -2.5f, -4.5f), new Vector3(4.5f, 0.6f, 4.5f), Wall(6));                        // platform
        tm.Quad(new Vector3(-hw, 0.6f, hw), new Vector3(hw, 0.6f, hw), new Vector3(hw, H, hw), new Vector3(-hw, H, hw), Special(0));
        tm.Quad(new Vector3(hw, 0.6f, hw), new Vector3(hw, 0.6f, -hw), new Vector3(hw, H, -hw), new Vector3(hw, H, hw), Wall(5));
        tm.Quad(new Vector3(-hw, 0.6f, -hw), new Vector3(-hw, 0.6f, hw), new Vector3(-hw, H, hw), new Vector3(-hw, H, -hw), Wall(5));
        tm.Quad(new Vector3(hw, 0.6f, -hw), new Vector3(-hw, 0.6f, -hw), new Vector3(-hw, H, -hw), new Vector3(hw, H, -hw), Wall(5));
        var apex = new Vector3(0f, H + 6f, 0f);                                                                     // shikhara
        tm.Tri(new Vector3(-hw, H, hw), new Vector3(hw, H, hw), apex, Wall(5));
        tm.Tri(new Vector3(hw, H, hw), new Vector3(hw, H, -hw), apex, Wall(5));
        tm.Tri(new Vector3(hw, H, -hw), new Vector3(-hw, H, -hw), apex, Wall(5));
        tm.Tri(new Vector3(-hw, H, -hw), new Vector3(-hw, H, hw), apex, Wall(5));
        tm.Box(new Vector3(-0.05f, H + 6f, -0.05f), new Vector3(0.05f, H + 7.5f, 0.05f), Wall(3));                  // flag pole
        tm.Quad(new Vector3(0.05f, H + 6.7f, 0f), new Vector3(1.1f, H + 7.0f, 0f), new Vector3(1.1f, H + 7.0f, 0f), new Vector3(0.05f, H + 7.5f, 0f), Shop(3));   // saffron flag
    }

    static void PetrolPump(TM tm, Vector3 centre, Quaternion rot)
    {
        tm.m = Matrix4x4.TRS(centre, rot, Vector3.one);
        tm.Box(new Vector3(-7f, 5.2f, -5f), new Vector3(7f, 6.2f, 5f), Special(1));                                // canopy with the sign
        foreach (var x in new[] { -5f, 5f }) foreach (var z in new[] { -3f, 3f })
                tm.Box(new Vector3(x - 0.25f, 0f, z - 0.25f), new Vector3(x + 0.25f, 5.2f, z + 0.25f), Wall(4));
        foreach (var x in new[] { -2.5f, 2.5f }) tm.Box(new Vector3(x - 0.4f, 0f, -0.3f), new Vector3(x + 0.4f, 1.8f, 0.3f), Special(1));
        tm.Box(new Vector3(-7f, -2.5f, -5f), new Vector3(7f, 0.05f, 5f), Roof(0));
    }

    /// <summary>Paved footpaths with painted kerbs along both sides of the town road.</summary>
    static void Footpaths(Transform holder, string name, float s0, float s1)
    {
        var walk = new TM(); var edge = new TM();
        foreach (int side in new[] { -1, 1 })
            for (float s = s0; s < s1; s += 2f)
            {
                road.PoseAt(s, side * road.HalfWidthAt(s), out var a0, out _);
                road.PoseAt(s, side * (road.HalfWidthAt(s) + 2.4f), out var a1, out _);
                road.PoseAt(s + 2f, side * road.HalfWidthAt(s + 2f), out var b0, out _);
                road.PoseAt(s + 2f, side * (road.HalfWidthAt(s + 2f) + 2.4f), out var b1, out _);
                var up = Vector3.up * 0.18f;
                bool nearJunction = false;
                foreach (var j in junctionPoints) if (Vector3.Distance(a0, j) < 13f) nearJunction = true;
                if (nearJunction) continue;                                    // leave the mouth of a side street open
                if (side > 0) walk.Quad(a1 + up, a0 + up, b0 + up, b1 + up, new Rect(0f, 0f, 2.4f, 2f));
                else walk.Quad(a0 + up, a1 + up, b1 + up, b0 + up, new Rect(0f, 0f, 2.4f, 2f));
                // kerb face towards the road (painted black and yellow: the texture repeats every metre)
                if (side > 0) edge.Quad(a0, b0, b0 + up, a0 + up, new Rect(0f, s, 1f, 2f));
                else edge.Quad(b0, a0, a0 + up, b0 + up, new Rect(0f, s, 1f, 2f));
            }
        var go = new GameObject(name + "_Footpath");
        go.transform.SetParent(holder, false);
        go.AddComponent<MeshFilter>().sharedMesh = walk.ToMesh(S.id + "_" + name + "_Footpath");
        go.AddComponent<MeshRenderer>().sharedMaterial = footpath;
        var k = new GameObject(name + "_Kerb");
        k.transform.SetParent(holder, false);
        k.AddComponent<MeshFilter>().sharedMesh = edge.ToMesh(S.id + "_" + name + "_Kerb");
        k.AddComponent<MeshRenderer>().sharedMaterial = kerb;
    }

    static void StreetLights(Transform holder, string name, List<Vector3> spots)
    {
        var poles = new TM();
        var heads = new List<TM>();
        // never in a street's mouth (the city's streets join our road there: a pole had stood in the turning), and solid
        spots = spots.FindAll(sp => { foreach (var j in junctionPoints) if (Vector3.Distance(sp, j) < 13f) return false; return true; });
        var cols = new GameObject(name + "_LightPoleColliders").transform;
        cols.SetParent(holder, false);
        for (int i = 0; i < spots.Count; i++)
        {
            var p = spots[i];
            var pc = new GameObject("Pole"); pc.transform.SetParent(cols, false); pc.transform.position = p + Vector3.up * 3.5f;
            pc.AddComponent<BoxCollider>().size = new Vector3(0.22f, 7f, 0.22f);
            road.Project(p, out float s, out float lat);
            road.PoseAt(s, 0f, out var centre, out _);
            var toRoad = (centre - p); toRoad.y = 0f; toRoad.Normalize();
            var rot = Quaternion.LookRotation(toRoad);
            poles.m = Matrix4x4.TRS(p, rot, Vector3.one);
            poles.Box(new Vector3(-0.08f, -0.5f, -0.08f), new Vector3(0.08f, 7.5f, 0.08f), new Rect(0f, 0f, 1f, 1f));
            poles.Box(new Vector3(-0.05f, 7.3f, 0f), new Vector3(0.05f, 7.42f, 1.8f), new Rect(0f, 0f, 1f, 1f));
            if (i % 4 == 0) heads.Add(new TM());
            var h = heads[heads.Count - 1];
            h.m = poles.m;
            h.Box(new Vector3(-0.22f, 7.12f, 1.4f), new Vector3(0.22f, 7.3f, 2.1f), new Rect(0f, 0f, 1f, 1f));
        }
        var go = new GameObject(name + "_LightPoles");
        go.transform.SetParent(holder, false);
        go.AddComponent<MeshFilter>().sharedMesh = poles.ToMesh(S.id + "_" + name + "_LightPoles");
        go.AddComponent<MeshRenderer>().sharedMaterial = post;
        for (int i = 0; i < heads.Count; i++)
        {
            var hg = new GameObject(name + "_Lamps" + i);
            hg.transform.SetParent(holder, false);
            hg.AddComponent<MeshFilter>().sharedMesh = heads[i].ToMesh(S.id + "_" + name + "_Lamps" + i);
            var r = hg.AddComponent<MeshRenderer>();
            r.sharedMaterial = lamp;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    // ------------------------------------------------------------------ villages

    static void BuildVillage(Transform holder, VillageSpec v)
    {
        var tm = new TM();
        int shops = 2;
        bool templeDone = false, panchayat = false;
        foreach (int side in new[] { 1, -1 })
        {
            float s = v.z - 75f;
            while (s < v.z + 75f)
            {
                float width = 6f + rnd.Next(3) * 1.5f, depth = 7f + (float)rnd.NextDouble() * 2f;
                float sc = s + width * 0.5f;
                float extra = side < 0 ? 14f : 0f;                                   // the pull-out and shelter are on the left
                float setback = road.HalfWidthAt(sc) + 4f + extra + (float)rnd.NextDouble() * 3f;
                road.PoseAt(sc, side * (setback + depth * 0.5f), out var c, out var rr);
                var rot = Quaternion.LookRotation(rr * Vector3.right * -side, Vector3.up);
                if (rnd.NextDouble() < 0.82 && ClearOfRoad(c, rot, width, depth, 3f) && Free(Rect2(c, rot, width, depth)))
                {
                    if (!templeDone && side > 0 && Mathf.Abs(sc - v.z) < 40f) { Temple(tm, c, rot); templeDone = true; Claim(c, rot, 9f, 9f, 10f); }
                    else if (!panchayat && Mathf.Abs(sc - v.z) < 60f && rnd.NextDouble() < 0.3) { Special(tm, c, rot, 8f, depth, 5); panchayat = true; Claim(c, rot, 8f, depth, 5f); }
                    else if (shops > 0 && Mathf.Abs(sc - v.z) < 30f) { Building(tm, c, rot, 2, depth, 1 + rnd.Next(2), true); shops--; Claim(c, rot, 8f, depth, 6f); }
                    else { VillageHouse(tm, c, rot, width, depth); Claim(c, rot, width, depth, 4.6f); }
                    s += width + 2f + (float)rnd.NextDouble() * 6f;
                }
                else s += 4f;
            }
        }
        var go = new GameObject("Village_" + v.name);
        go.transform.SetParent(holder, false);
        FlushDecor(holder, "Village_" + v.name);
        go.AddComponent<MeshFilter>().sharedMesh = tm.ToMesh(S.id + "_Village_" + v.id);
        go.AddComponent<MeshRenderer>().sharedMaterial = facades;
    }

    /// <summary>A one-storey house with a sloping roof of clay tiles or corrugated tin.</summary>
    static void VillageHouse(TM tm, Vector3 centre, Quaternion rot, float width, float depth)
    {
        tm.m = Matrix4x4.TRS(centre, rot, Vector3.one);
        float hw = width * 0.5f, hd = depth * 0.5f, H = 3.1f, ridge = 4.5f;
        int front = rnd.Next(8), wall = rnd.Next(8);
        var roof = rnd.NextDouble() < 0.5 ? Roof(3) : Roof(1);
        tm.Quad(new Vector3(-hw, 0f, hd), new Vector3(hw, 0f, hd), new Vector3(hw, H, hd), new Vector3(-hw, H, hd), House(front));
        tm.Quad(new Vector3(hw, 0f, -hd), new Vector3(-hw, 0f, -hd), new Vector3(-hw, H, -hd), new Vector3(hw, H, -hd), Wall(wall));
        tm.Quad(new Vector3(hw, 0f, hd), new Vector3(hw, 0f, -hd), new Vector3(hw, H, -hd), new Vector3(hw, H, hd), Wall(wall));
        tm.Quad(new Vector3(-hw, 0f, -hd), new Vector3(-hw, 0f, hd), new Vector3(-hw, H, hd), new Vector3(-hw, H, -hd), Wall(wall));
        // roof with eaves, ridge along the front
        float e = 0.5f;
        tm.Quad(new Vector3(-hw - e, H - 0.2f, hd + e), new Vector3(hw + e, H - 0.2f, hd + e), new Vector3(hw + e, ridge, 0f), new Vector3(-hw - e, ridge, 0f), roof);
        tm.Quad(new Vector3(hw + e, H - 0.2f, -hd - e), new Vector3(-hw - e, H - 0.2f, -hd - e), new Vector3(-hw - e, ridge, 0f), new Vector3(hw + e, ridge, 0f), roof);
        tm.Tri(new Vector3(hw, H, hd), new Vector3(hw, H, -hd), new Vector3(hw, ridge, 0f), Wall(wall));
        tm.Tri(new Vector3(-hw, H, -hd), new Vector3(-hw, H, hd), new Vector3(-hw, ridge, 0f), Wall(wall));
        tm.Box(new Vector3(-hw, -2.5f, -hd), new Vector3(hw, 0.05f, hd), Wall(3));
    }

    // ------------------------------------------------------------------ city-limit arch

    static void Arch(Transform holder, float s, bool welcome, string city)
    {
        if (s < 40f || s > road.Length - 40f) return;
        float half = road.HalfWidthAt(s) + 1.2f;
        road.PoseAt(s, 0f, out var p, out var r);
        var root = new GameObject("CityArch_" + city).transform;
        root.SetParent(holder, false);
        root.SetPositionAndRotation(p, r);
        var cream = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Stand_Cream.mat") ?? post;
        foreach (float x in new[] { -half, half })
            Day1Setup.Part(PrimitiveType.Cube, "Pillar", root, new Vector3(x, 3.2f, 0f), new Vector3(1.0f, 7.4f, 1.0f), cream, true);
        Day1Setup.Part(PrimitiveType.Cube, "Beam", root, new Vector3(0f, 7.4f, 0f), new Vector3(half * 2f + 1.6f, 1.8f, 0.9f), cream);
        // drivers going along the road (+s) see the -z side: "welcome" at the destination, "thank you" leaving the start city;
        // the other side says the opposite, with the city's name on both
        string id = city.ToUpperInvariant();
        Board(root, new Vector3(-1.7f, 7.4f, -0.47f), welcome ? "welcome" : "thank_you", 3.2f, 1.3f, true);
        Board(root, new Vector3(1.7f, 7.4f, -0.47f), "plate_" + id, 3.0f, 1.2f, true);
        Board(root, new Vector3(1.7f, 7.4f, 0.47f), welcome ? "thank_you" : "welcome", 3.2f, 1.3f, false);
        Board(root, new Vector3(-1.7f, 7.4f, 0.47f), "plate_" + id, 3.0f, 1.2f, false);
    }

    /// <summary>A textured board (quad) facing drivers coming along +s (front = true) or along -s.</summary>
    internal static void Board(Transform parent, Vector3 local, string texture, float w, float h, bool facesIncoming)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Signs/{texture}.png");
        if (tex == null) return;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.name = "Board_" + texture;
        q.transform.SetParent(parent, false);
        q.transform.localPosition = local;
        q.transform.localScale = new Vector3(w, h, 1f);
        q.transform.localRotation = facesIncoming ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        q.GetComponent<Renderer>().sharedMaterial = SignMaterial(texture, tex);
    }

    static readonly Dictionary<string, Material> signMats = new Dictionary<string, Material>();
    internal static Material SignMaterial(string key, Texture2D tex)
    {
        if (signMats.TryGetValue(key, out var m) && m != null) return m;
        m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/Sign_{key}.mat");
        if (m == null) m = Day1Setup.Mat("Sign_" + key, Color.white, 0.25f, 0f, tex);
        signMats[key] = m;
        return m;
    }
}
