using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click road for any RouteSpec. Works out, from the real plan (tools/fetch_real.py), everything about the road and what
/// lies beside it, and saves it in the scene for the WorldStreamer, which builds the terrain and the road around the bus
/// while driving (so a route can be tens of kilometres long on a phone):
///   centre line   the real alignment (curves rounded to the ruling radius of the road class), the real SRTM height profile
///   cross-section two-lane / four-lane divided / six-lane expressway on the highway, four-lane streets with a kerb divider in
///                 the cities, two lanes into the stands, extra width on sharp curves (IRC), superelevation on curves
///   along it      the real bridges (river, canal, nala, railway and road over-bridges, level crossings), median gaps for
///                 crossings and U-turns (with paved widening), bus lay-bys at the stops, real villages beside the road,
///                 rumble strips or speed breakers, dhabas, road works on a gravel stretch, signs, milestones and gantries
///   beside it     land use per side (farms, forest, orchards, settlements) and on ghats the real hillside and valley
/// Materials, terrain layers, trees and crops are made here too. Poly Haven textures are used when present.
/// </summary>
public static class RoadBuilder
{
    const string PolyHaven = "Assets/_Game/Textures/PolyHaven";
    const float HalfRoad = 3.5f;

    static RouteSpec S;
    static string P => S.id + "_";
    static Vector3[] pts;
    static float[] cum;
    /// <summary>Town flyovers with a bus stop under them: our road stays at grade (s0, s1 of the flyover deck).</summary>
    static readonly List<Vector2> midFly = new List<Vector2>();
    static bool InMidFly(float s, float pad) { foreach (var m in midFly) if (s >= m.x - pad && s <= m.y + pad) return true; return false; }
    static float Len => cum[cum.Length - 1];
    /// <summary>The streamer of the scene being built (stands, towns and cities add their flattened pads and clear areas to it).</summary>
    internal static WorldStreamer Streamer;

    // ------------------------------------------------------------------ menus

    [MenuItem("ST Bus Sim/4. Build Day 2 Road (Nagpur-Wardha)")]
    static void BuildWardhaMenu()
    {
        var scene = BuildScene(RouteSpecs.NagpurWardha);
        EditorSceneManager.SaveScene(scene, "Assets/_Game/Scenes/Day2_NagpurWardha.unity");
        Day1Setup.AddSceneToBuild("Assets/_Game/Scenes/Day2_NagpurWardha.unity");
        AssetDatabase.SaveAssets();
        Debug.Log($"Day 2 road ready: Day2_NagpurWardha. Length {Len:0} m = {S.realKm} km real. Press Play.");
    }

    [MenuItem("ST Bus Sim/22. Preview the streamed world around the bus (edit mode)")]
    static void Preview()
    {
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        var bus = GameObject.Find("Bus_Lalpari_Placeholder");
        if (ws == null) { Debug.LogError("No WorldStreamer in the open scene."); return; }
        ws.ClearAll();
        if (!ws.Init()) return;
        ws.BuildNow(bus != null ? bus.transform.position : ws.road.points[0], 1100f, 900f);
        Debug.Log("Preview built (not saved with the scene). Run the menu again after moving the bus, or play.");
    }

    /// <summary>New scene with lighting, the road and its world data, and the bus. The caller saves it.</summary>
    internal static UnityEngine.SceneManagement.Scene BuildScene(RouteSpec spec)
    {
        S = spec;
        Directory.CreateDirectory("Assets/_Game/Models/Road");
        Directory.CreateDirectory("Assets/_Game/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Day1Setup.CreateLighting();
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.78f, 0.84f, 0.90f);
        RenderSettings.fogStartDistance = 300f;
        RenderSettings.fogEndDistance = 1300f;

        spec.LoadPlan();
        BuildCentreLine();
        AtGradeUnderTownFlyovers();
        spec.gameLength = Len;
        if (S.cityStart >= 0f) S.cityEnd = Mathf.Min(S.cityEnd, Len - 50f);

        var root = new GameObject("Road_" + spec.fromCity + "_" + spec.toCity);
        var path = root.AddComponent<RoadPath>();
        path.fromCity = spec.fromCity; path.toCity = spec.toCity; path.realKm = spec.realKm;
        path.trafficSpeedScale = spec.trafficSpeedScale; path.roadName = spec.roadName;
        path.lanesPerDir = spec.lanesPerDir; path.laneWidth = spec.laneWidth; path.median = spec.median; path.shoulder = spec.shoulder;
        path.taper = spec.taper; path.taperStart = spec.taperStart; path.expressway = spec.expressway;
        path.points = pts; path.cumulative = cum;
        CrossSection(path);

        var ws = root.AddComponent<WorldStreamer>();
        ws.road = path;
        ws.spec = MakeSpec(path);
        Roundabouts(path, ws.spec);
        FarLand(ws.spec);
        TownWater(ws.spec);
        ws.assets = MakeAssets(ws.spec);
        ws.terrainMaterial = TerrainMaterial(ws.assets);
        Streamer = ws;
        ws.Init();

        // rain: soft streak and splash particle materials (URP particles, alpha blended)
        var weather = new GameObject("Weather").AddComponent<WeatherSystem>();
        weather.streakMaterial = ParticleMat("Rain_Streak", 8, 64, (x, y) => { float u = Mathf.Abs(x - 3.5f) / 4f; float v = y / 63f; return new Color(1f, 1f, 1f, Mathf.Clamp01(1f - u * u) * Mathf.Sin(v * Mathf.PI)); });
        weather.splashMaterial = ParticleMat("Rain_Splash", 32, 32, (x, y) => { float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 16f; return new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(d * 2.2f)); });

        var t0 = (pts[3] - pts[0]).normalized;
        Day1Setup.CreatePlayer(pts[6] + Vector3.up * 0.9f, Quaternion.LookRotation(new Vector3(t0.x, 0f, t0.z)));
        Debug.Log($"Road {spec.id}: {Len / 1000f:0.0} km of game road for {spec.realKm:0} km ({Len / spec.realKm:0} m per km), " +
                  $"{ws.spec.bridges.Length} bridges, {ws.spec.gaps.Length} median gaps, {ws.spec.villages.Length} villages, {ws.spec.signs.Length} signs");
        return scene;
    }

    // ------------------------------------------------------------------ centre line

    static void BuildCentreLine()
    {
        var plan = new List<Vector2>();
        var elev = new List<float>();
        if (S.plan != null && S.plan.points.Count > 2)
        {
            plan = new List<Vector2>(S.plan.points);
            if (S.plan.elevation.Count == plan.Count) elev = new List<float>(S.plan.elevation);
        }
        else if (S.waypoints != null && S.waypoints.Length >= 2) plan = FilletPath(S.waypoints);
        else for (int z = 0; z <= (int)S.gameLength; z++) plan.Add(new Vector2(S.RoadX(z), z));

        // resample at 1 m; height from the real profile (or the old hills for hand-made roads)
        var flat = new List<Vector2> { plan[0] };
        var hs = new List<float> { elev.Count > 0 ? elev[0] : 0f };
        float carry = 0f;
        for (int k = 1; k < plan.Count; k++)
        {
            var a = plan[k - 1]; var b = plan[k];
            float seg = Vector2.Distance(a, b);
            float t = 1f - carry;
            while (t <= seg)
            {
                flat.Add(Vector2.Lerp(a, b, t / seg));
                hs.Add(elev.Count > 0 ? Mathf.Lerp(elev[k - 1], elev[k], t / seg) : 0f);
                t += 1f;
            }
            carry = seg - (t - 1f);
        }
        int n = flat.Count;
        pts = new Vector3[n]; cum = new float[n];
        for (int i = 0; i < n; i++) pts[i] = new Vector3(flat[i].x, elev.Count > 0 ? hs[i] : S.RoadY(i), flat[i].y);
        for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Vector3.Distance(pts[i], pts[i - 1]);
    }

    /// <summary>
    /// A town flyover (a highway viaduct over a town) with one of our stops under it: the bus serves the town on the road at
    /// grade, like a real MSRTC bus, while the flyover rises out of the median for through traffic. The real profile from the
    /// plan carries the flyover's rise, so the road there is brought back down to the ground line between the ramp toes.
    /// </summary>
    static void AtGradeUnderTownFlyovers()
    {
        midFly.Clear();
        if (S.plan == null) return;
        foreach (var b in S.plan.bridges)
        {
            if (b.kind != "road") continue;
            if (S.InCity(b.s0) || S.InCity(b.s1)) continue;
            bool stopUnder = S.villages.Any(v => v.z > b.s0 - WorldSpec.OverRamp - 60f && v.z < b.s1 + WorldSpec.OverRamp + 60f);
            if (!stopUnder) continue;
            midFly.Add(new Vector2(b.s0, b.s1));
            int a = Index(b.s0 - WorldSpec.OverRamp - 10f), c = Index(b.s1 + WorldSpec.OverRamp + 10f);
            for (int i = a; i <= c; i++)
                pts[i].y = Mathf.Min(pts[i].y, Mathf.Lerp(pts[a].y, pts[c].y, (cum[i] - cum[a]) / Mathf.Max(1f, cum[c] - cum[a])));
            Debug.Log($"Road {S.id}: town flyover {b.s0:0}-{b.s1:0} m has a stop under it; the bus road stays at grade, the flyover rises from the median");
        }
    }

    /// <summary>
    /// The terrain material, saved as an asset and referenced from the scene: the terrain tiles are made at run time, so
    /// without this reference a phone build leaves the URP terrain shader out and the ground is not drawn at all.
    /// </summary>
    internal static Material TerrainMaterial(WorldAssets a)
    {
        const string path = "Assets/_Game/Materials/Terrain_Lit.mat";
        var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (shader == null) { Debug.LogError("URP Terrain/Lit shader not found"); return null; }
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.enableInstancing = true;                                           // the tiles are drawn instanced
        bool normals = a.layers != null && a.layers.Any(l => l != null && l.normalMapTexture != null);
        if (normals) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
        if (m.HasProperty("_EnableInstancedPerPixelNormal")) m.SetFloat("_EnableInstancedPerPixelNormal", 1f);
        m.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    /// <summary>Straight lines between waypoints (x, z), each corner rounded to its radius (waypoint.z).</summary>
    static List<Vector2> FilletPath(Vector3[] w)
    {
        var outp = new List<Vector2> { new Vector2(w[0].x, w[0].y) };
        for (int i = 1; i < w.Length - 1; i++)
        {
            var p = new Vector2(w[i].x, w[i].y);
            var prev = new Vector2(w[i - 1].x, w[i - 1].y);
            var next = new Vector2(w[i + 1].x, w[i + 1].y);
            var a = (p - prev).normalized; var b = (next - p).normalized;
            float th = Mathf.Acos(Mathf.Clamp(Vector2.Dot(a, b), -1f, 1f));
            float R = Mathf.Max(5f, w[i].z);
            if (th < 0.001f) { outp.Add(p); continue; }
            float T = Mathf.Min(R * Mathf.Tan(th * 0.5f), Vector2.Distance(p, prev) * 0.5f, Vector2.Distance(next, p) * 0.5f);
            float r = T / Mathf.Tan(th * 0.5f);
            var p1 = p - a * T; var p2 = p + b * T;
            var nrm = (b - Vector2.Dot(b, a) * a).normalized;
            var c = p1 + nrm * r;
            var u1 = (p1 - c).normalized; var u2 = (p2 - c).normalized;
            float ang = Mathf.Atan2(u1.x * u2.y - u1.y * u2.x, Vector2.Dot(u1, u2));
            float a0 = Mathf.Atan2(u1.y, u1.x);
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(ang) * r / 0.5f));
            outp.Add(p1);
            for (int k = 1; k < steps; k++) { float t = a0 + ang * k / steps; outp.Add(c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r); }
            outp.Add(p2);
        }
        outp.Add(new Vector2(w[w.Length - 1].x, w[w.Length - 1].y));
        return outp;
    }

    // ------------------------------------------------------------------ cross-section

    /// <summary>Signed curvature (1/m, + = turning left) from the heading change over +-15 m.</summary>
    static float Curvature(int i)
    {
        int a = Mathf.Max(0, i - 15), b = Mathf.Min(pts.Length - 1, i + 15);
        int a2 = Mathf.Min(a + 2, pts.Length - 1), b2 = Mathf.Max(b - 2, 0);
        var t1 = pts[a2] - pts[a]; var t2 = pts[b] - pts[b2];
        float h1 = Mathf.Atan2(t1.z, t1.x), h2 = Mathf.Atan2(t2.z, t2.x);
        float d = Mathf.DeltaAngle(h1 * Mathf.Rad2Deg, h2 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        return d / Mathf.Max(1f, cum[b] - cum[a]);
    }

    static float DesignKmh => S.expressway ? 100f : S.kind == "nh4" ? 80f : S.kind == "state" ? 65f : S.kind == "rural" ? 50f : 55f;

    static void CrossSection(RoadPath path)
    {
        int n = pts.Length;
        var lanes = new byte[n]; var med = new float[n]; var carr = new float[n]; var shoulder = new float[n];
        var bank = new float[n];
        // lanes 3.75 m on highways and state roads (two 2.6 m buses pass with room to spare), 3.5 m on district roads
        float lane = Mathf.Max(S.kind == "rural" || S.kind == "ghat" ? 3.5f : 3.75f, S.laneWidth);
        for (int i = 0; i < n; i++)
        {
            float s = cum[i], d = Mathf.Min(s, Len - s);
            bool city = S.InCity(s);
            bool stand = d < 140f;
            int L; float m, sh;
            if (stand) { L = 1; m = 0f; sh = 1.5f; }
            else if (city) { L = 2; m = 1.2f; sh = 1.25f; }                        // city streets: four lanes with a kerb divider
            else if (S.ghatFrom >= 0f && s > S.ghatFrom) { L = 1; m = 0f; sh = 1.0f; }
            else { L = S.lanesPerDir; m = S.median; sh = Mathf.Max(S.shoulder, S.kind == "rural" ? 1.5f : S.lanesPerDir > 1 ? 2.5f : 2.0f); }   // paved shoulders
            // a town flyover rises out of the median: the carriageways at grade split apart around its ramps and piers
            if (!stand && !city && InMidFly(s, WorldSpec.OverRamp + 90f)) m = Mathf.Max(m, 2f * WorldSpec.MidFlyGap);
            lanes[i] = (byte)L; med[i] = m * 0.5f; carr[i] = m * 0.5f + L * lane; shoulder[i] = sh;
        }
        // smooth the changes of width over about 150 m (tapers)
        med = Smooth(med, 75); carr = Smooth(carr, 75); shoulder = Smooth(shoulder, 40);
        var outer = new float[n];
        float V = DesignKmh;
        for (int i = 0; i < n; i++)
        {
            float k = Curvature(i);
            float R = 1f / Mathf.Max(Mathf.Abs(k), 1e-5f);
            float s = cum[i];
            bool city = S.InCity(s);
            // IRC 73 extra widening on curves: mechanical n l^2 / 2R plus psychological V / (9.5 sqrt R), per carriageway
            float widen = 0f;
            if (R < 400f)
            {
                float v = city ? 30f : S.ghatFrom >= 0f && s > S.ghatFrom ? 30f : V;
                // a 12 m bus (6.3 m wheelbase) off-tracks n l^2 / 2R; up to 3 m extra on the tightest town corners
                widen = Mathf.Min(3.0f, 2f * 6.3f * 6.3f / (2f * R) + v / (9.5f * Mathf.Sqrt(R)));
            }
            carr[i] += widen * 0.5f;
            outer[i] = carr[i] + shoulder[i];
            // superelevation e = V^2 / (225 R), at most 7 % (4 % in towns); the outside of the curve is higher
            float vd = city ? 35f : S.ghatFrom >= 0f && s > S.ghatFrom ? 30f : V;
            float e = Mathf.Min(city ? 0.04f : 0.07f, vd * vd / (225f * R));
            bank[i] = Mathf.Sign(k) * e;
        }
        bank = Smooth(bank, 30);
        for (int i = 0; i < n; i++) if (Mathf.Abs(bank[i]) < 0.004f) bank[i] = 0f;
        path.lanes = lanes; path.medianHalf = med; path.carriage = carr; path.outer = outer; path.bank = bank;
        outerArr = outer;
    }

    static float[] Smooth(float[] v, int half)
    {
        int n = v.Length;
        var pre = new double[n + 1];
        for (int i = 0; i < n; i++) pre[i + 1] = pre[i] + v[i];
        var o = new float[n];
        for (int i = 0; i < n; i++) { int a = Mathf.Max(0, i - half), b = Mathf.Min(n - 1, i + half); o[i] = (float)((pre[b + 1] - pre[a]) / (b - a + 1)); }
        return o;
    }

    static int Index(float s)
    {
        int lo = 0, hi = cum.Length - 1;
        while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < s) lo = mid + 1; else hi = mid; }
        return Mathf.Clamp(lo, 0, pts.Length - 1);
    }

    // ------------------------------------------------------------------ world spec

    static Dictionary<string, int> boardCells = new Dictionary<string, int>();
    static List<Vector4> boardUv = new List<Vector4>();

    const float MergeBridgeGap = 150f;
    static int WaterRank(string kind) => kind == "river" ? 3 : kind == "canal" ? 2 : kind == "nala" ? 1 : 0;

    internal static int BoardCell(string key) => boardCells.TryGetValue(key, out int c) ? c : -1;
    internal static Vector4 BoardUv(int cell) => cell >= 0 && cell < boardUv.Count ? boardUv[cell] : Vector4.zero;

    static void LoadBoards()
    {
        boardCells.Clear(); boardUv.Clear();
        string json = $"Assets/_Game/Art/Boards/boards_{S.id}.json";
        if (!File.Exists(json)) { Debug.LogWarning("No name boards for " + S.id + " (run tools/make_boards.py)"); return; }
        var root = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(json));
        foreach (Dictionary<string, object> c in (List<object>)root["cells"])
        {
            var uv = (List<object>)c["uv"];
            boardCells[(string)c["key"]] = boardUv.Count;
            boardUv.Add(new Vector4((float)(double)uv[0], (float)(double)uv[1], (float)(double)uv[2], (float)(double)uv[3]));
        }
    }

    // ------------------------------------------------------------------ the far land

    /// <summary>The real land 1.5-10 km either side (tools/fetch_far_terrain.py), for the hills on the horizon (FarTerrain).
    /// Without the file the spec stays empty and nothing is drawn.</summary>
    /// <summary>The towns' real rivers and canals into the spec (the channel and the water follow them in town).</summary>
    static void TownWater(WorldSpec w)
    {
        var pts = new List<Vector2>(); var runs = new List<int>();
        if (S.plan != null)
            foreach (var c in new[] { S.plan.start, S.plan.end })
                if (c != null)
                    foreach (var l in c.water)
                        if (l.line.Count > 1 && (l.kind == "river" || l.kind == "canal" || l.kind == "stream" || l.kind == "drain"))
                        { runs.Add(pts.Count); pts.AddRange(l.line); }
        w.waterLine = pts.ToArray(); w.waterRuns = runs.ToArray();
        Debug.Log($"Road {S.id}: {runs.Count} town waterways ({pts.Count} points)");
    }

    static void FarLand(WorldSpec w)
    {
        // its material as an asset in Resources, so the shader is in the build (looked up by name alone it would be stripped)
        const string matPath = "Assets/_Game/Resources/Materials/FarLand.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(matPath) == null && Shader.Find("STBus/FarLand") != null)
            AssetDatabase.CreateAsset(new Material(Shader.Find("STBus/FarLand")) { name = "FarLand" }, matPath);
        string file = $"tools/data/real/far_{S.id}.json";
        if (!System.IO.File.Exists(file)) { Debug.Log($"Road {S.id}: no far land ({file})"); return; }
        var d = (Dictionary<string, object>)MiniJson.Parse(System.IO.File.ReadAllText(file));
        var ss = (List<object>)d["s"]; var lat = (List<object>)d["lat"]; var left = (List<object>)d["left"]; var right = (List<object>)d["right"];
        int n = ss.Count, m = lat.Count;
        float scale = Len / Mathf.Max(1f, S.plan != null && S.plan.length > 0f ? S.plan.length : Len);
        w.farS = new float[n]; w.farLat = new float[m]; w.farL = new float[n * m]; w.farR = new float[n * m];
        for (int j = 0; j < m; j++) w.farLat[j] = System.Convert.ToSingle(lat[j]);
        for (int i = 0; i < n; i++)
        {
            w.farS[i] = System.Convert.ToSingle(ss[i]) * scale;
            var l = (List<object>)left[i]; var r = (List<object>)right[i];
            for (int j = 0; j < m; j++) { w.farL[i * m + j] = System.Convert.ToSingle(l[j]); w.farR[i * m + j] = System.Convert.ToSingle(r[j]); }
        }
        Debug.Log($"Road {S.id}: far land at {n} places, {m} offsets a side");
    }

    // ------------------------------------------------------------------ roundabouts

    const float IslandR = 24f;

    /// <summary>
    /// The roundabouts on the town side of each Samruddhi toll plaza, where the expressway's connector meets the town's
    /// road (as at the real interchanges), which every vehicle drives round instead of running straight onto the
    /// expressway: the median opens into a round central island (WorldSpec.Bulge) with tapered splitter islands either
    /// side, and each carriageway sweeps round its own side of the island. LaneLateral works from the median and the
    /// carriageway's edge, so the traffic, the bus's guidance, the terrain (flattened to the road's edge) and the trees
    /// (kept off the paving) all follow the ring. On a straight stretch (under 10 degrees of turn across it), clear of
    /// bridges and tunnels; the median gaps, lay-bys, signs and roadside sites that fell inside it are dropped, and rumble
    /// strips warn of it 70 m before each taper.
    /// </summary>
    static void Roundabouts(RoadPath path, WorldSpec w)
    {
        w.roundabouts = new Vector2[0];
        if (!S.expressway || path.medianHalf == null) return;
        if (!TollPlaza.Sites(w, Len, out float a, out float b, out bool hasA, out bool hasB)) return;
        float half = WorldSpec.RoundHalf(IslandR);
        bool Fits(float c)
        {
            if (c - half < 200f || c + half > Len - 200f) return false;
            if (w.cityStart >= 0f && (c - half < w.cityStart + 40f || c + half > w.cityEnd - 40f)) return false;
            if (w.BridgeAt(c, half + 40f) != null || w.InTunnel(c, half + 40f)) return false;
            int i0 = Index(c - half), i1 = Index(c + half);
            var t0 = pts[Mathf.Min(i0 + 3, pts.Length - 1)] - pts[i0]; var t1 = pts[i1] - pts[Mathf.Max(i1 - 3, 0)];
            float turn = Vector2.Angle(new Vector2(t0.x, t0.z), new Vector2(t1.x, t1.z));
            for (int i = i0; i <= i1; i += 5) if (path.medianHalf[i] < 0.35f) return false;     // divided all through
            return turn < 10f;
        }
        var list = new List<Vector2>();
        void Place(float want, float toll, int away)
        {
            // from 300 m on the town side of the plaza, further towards the town until it fits (never into the plaza)
            for (float d = 0f; d <= 600f; d += 10f)
            {
                float c = want + away * d;
                if (Mathf.Abs(c - toll) < half + 160f) continue;
                if (Fits(c)) { list.Add(new Vector2(c, IslandR)); return; }
            }
            Debug.LogWarning($"Road {S.id}: no straight, bridge-free place for the roundabout near the toll at {toll:0} m");
        }
        if (hasA) Place(a - 300f, a, -1);
        if (hasB) Place(b + 300f, b, 1);
        if (list.Count == 0) return;
        w.roundabouts = list.ToArray();

        // the carriageways sweep round the island: the median, the carriageway's edge and the shoulder all move out by
        // the island's bulge; level (no superelevation) on the ring
        var med = path.medianHalf; var carr = path.carriage; var outer = path.outer; var bank = path.bank;
        foreach (var r in list)
            for (int i = Index(r.x - half); i <= Index(r.x + half); i++)
            {
                float m0 = med[i];
                float d = WorldSpec.Bulge(cum[i] - r.x, r.y, m0) - m0;
                med[i] += d; carr[i] += d; outer[i] += d;
                if (bank != null && i < bank.Length) bank[i] = 0f;
            }
        bool Inside(float s, float pad) => w.RoundaboutAt(s, pad) >= 0;
        w.gaps = System.Array.FindAll(w.gaps, gp => !Inside(gp.s, gp.half + 30f));
        w.laybys = System.Array.FindAll(w.laybys, l => !Inside(l.s, l.bay * 0.5f + 60f));
        w.roadside = System.Array.FindAll(w.roadside, rs => !Inside(rs.s, 80f));
        w.signs = System.Array.FindAll(w.signs, sg => !Inside(sg.s, 15f));
        var breakers = new List<float>(w.speedBreakers);
        breakers.RemoveAll(x => Inside(x, 20f));
        foreach (var r in list) { breakers.Add(r.x - half - 70f); breakers.Add(r.x + half + 70f); }
        breakers.Sort();
        w.speedBreakers = breakers.ToArray();
        foreach (var r in list) Debug.Log($"Road {S.id}: roundabout at {r.x:0} m (island {r.y:0} m, {2f * half:0} m of road)");
    }

    static WorldSpec MakeSpec(RoadPath path)
    {
        LoadBoards();
        var w = new WorldSpec
        {
            routeId = S.id, kind = S.kind, seed = S.terrainSeed, lanesPerDir = S.lanesPerDir, medianType = S.medianType,
            laneWidth = Mathf.Max(3.5f, S.laneWidth), median = S.median, shoulder = S.shoulder, edgeBarriers = S.edgeBarriers, concrete = S.concrete,
            expressway = S.expressway, potholes = S.potholes, poles = !S.expressway, cityStart = S.cityStart, cityEnd = S.cityEnd, ghatFrom = S.ghatFrom,
            designKmh = DesignKmh, metroStart = S.metro,
        };
        int n = pts.Length;

        // ---- bridges (from the plan; metro lines crossing city streets are drawn by the city itself)
        var bridges = new List<BridgeSpec>();
        if (S.plan != null)
            foreach (var b in S.plan.bridges)
            {
                if (b.s1 < 30f || b.s0 > Len - 30f) continue;
                if (b.kind == "rail_over" && S.InCity(b.s0)) continue;
                if (bridges.Count > 0 && b.kind == "rail_over" && bridges[bridges.Count - 1].kind == "rail_over" && b.s0 - bridges[bridges.Count - 1].s1 < 40f) continue;
                var bs = new BridgeSpec { s0 = Mathf.Max(5f, b.s0), s1 = Mathf.Min(Len - 5f, b.s1), kind = b.kind, name = b.name, mr = b.mr };
                if (b.kind == "road" && midFly.Any(m => Mathf.Abs(m.x - b.s0) < 1f)) bs.kind = "flyover";
                if (bs.Water && bs.s1 - bs.s0 < 10f) { float c = (bs.s0 + bs.s1) * 0.5f; bs.s0 = c - 6f; bs.s1 = c + 6f; }
                bs.board = BoardCell("b:" + b.name);
                // water bridges less than 150 m apart are one long bridge (as the expressway's viaducts are built), not two
                // decks with abutments and a short dip of embankment between them
                var last = bridges.Count > 0 ? bridges[bridges.Count - 1] : null;
                if (last != null && last.Water && bs.Water && bs.s0 - last.s1 < MergeBridgeGap)
                {
                    Debug.Log($"Road {S.id}: bridges {last.s0:0}-{last.s1:0} and {bs.s0:0}-{bs.s1:0} joined ({bs.s0 - last.s1:0} m apart)");
                    last.s1 = Mathf.Max(last.s1, bs.s1);
                    if (WaterRank(bs.kind) > WaterRank(last.kind)) last.kind = bs.kind;
                    if (last.board < 0 && bs.board >= 0) { last.board = bs.board; last.name = bs.name; last.mr = bs.mr; }
                    continue;
                }
                bridges.Add(bs);
            }
        w.bridges = bridges.ToArray();
        // ---- tunnels (the plan's tunnel=yes stretches; the road runs through them on a straight grade)
        var tunnels = new List<TunnelSpec>();
        if (S.plan != null)
            foreach (var t in S.plan.tunnels)
            {
                if (t.s1 < 60f || t.s0 > Len - 60f) continue;
                tunnels.Add(new TunnelSpec { s0 = Mathf.Max(30f, t.s0), s1 = Mathf.Min(Len - 30f, t.s1), name = t.name, mr = t.mr, realM = t.realM, board = BoardCell("t:" + t.name) });
                Debug.Log($"Road {S.id}: tunnel {t.s0:0}-{t.s1:0} ({t.s1 - t.s0:0} m) {t.name}");
            }
        w.tunnels = tunnels.ToArray();

        // ---- ground under the road (an over-bridge's ramps raise the road above the land) and the surface
        var ground = new float[n];
        for (int i = 0; i < n; i++) ground[i] = pts[i].y;
        foreach (var b in w.bridges)
        {
            if (!b.Over) continue;
            const float ramp = 220f;
            int a = Index(b.s0 - ramp - 10f), c = Index(b.s1 + ramp + 10f);
            for (int i = a; i <= c; i++) ground[i] = Mathf.Min(pts[i].y, Mathf.Lerp(pts[a].y, pts[c].y, (cum[i] - cum[a]) / Mathf.Max(1f, cum[c] - cum[a])));
        }
        w.groundY = ground;
        var unpaved = new List<Vector2>();
        if (S.plan != null) foreach (var u in S.plan.unpaved) unpaved.Add(u);
        w.unpaved = unpaved.ToArray();
        var surface = new byte[n];
        for (int i = 0; i < n; i++)
        {
            float s = cum[i];
            var br = w.BridgeAt(s);
            surface[i] = br != null && (br.Water || br.Over) ? (byte)3 : w.IsUnpaved(s) ? (byte)2 : (S.concrete && !S.InCity(s)) || w.InTunnel(s, 30f) ? (byte)1 : (byte)0;
        }
        w.surface = surface;

        // ---- stops: lay-bys, speed breakers before and after
        var laybys = new List<Layby>();
        foreach (var v in S.villages) laybys.Add(new Layby { s = v.z, side = -1, bay = 32f, taperIn = 30f, taperOut = 26f, width = 4.4f });
        w.laybys = laybys.ToArray();

        // ---- villages beside the road (OpenStreetMap places), not near the stops, bridges or in the towns
        var vil = new List<VillageSite>();
        if (S.plan != null)
            foreach (var v in S.plan.villages)
            {
                if (S.InCity(v.s - 150f) || S.InCity(v.s + 150f) || v.s < 300f || v.s > Len - 300f) continue;
                if (S.villages.Any(x => Mathf.Abs(x.z - v.s) < 320f)) continue;
                if (w.bridges.Any(b => v.s > b.s0 - 90f - (b.Over || b.Mid ? WorldSpec.OverRamp : 0f) && v.s < b.s1 + 90f + (b.Over || b.Mid ? WorldSpec.OverRamp : 0f))) continue;
                if (w.unpaved.Any(u => v.s > u.x - 80f && v.s < u.y + 80f)) continue;
                if (w.InTunnel(v.s, 400f)) continue;
                if (S.ghatFrom >= 0f && v.s > S.ghatFrom - 100f) continue;
                if (vil.Count > 0 && v.s - vil[vil.Count - 1].s < 350f) continue;
                vil.Add(new VillageSite { s = v.s, side = v.side, off = v.off, name = v.name, mr = v.mr, kind = v.kind, board = BoardCell("v:" + v.name) });
            }
        w.villages = vil.ToArray();

        // ---- median gaps: at village turnings and stops, and about every 1.2 km on straight stretches (not on bridges)
        var gaps = new List<MedianGap>();
        bool divided(float s) => path.medianHalf[Index(s)] > 0.35f;
        // an expressway (Samruddhi) is access-controlled: no openings in its median outside the cities
        bool okGap(float s) => divided(s) && (!S.expressway || S.InCity(s)) && w.BridgeAt(s, 60f) == null && !w.InTunnel(s, 150f) && !w.IsUnpaved(s) && Mathf.Abs(Curvature(Index(s))) < 1f / 500f && s > 200f && s < Len - 200f
                               && !gaps.Any(g => Mathf.Abs(g.s - s) < 150f) && !w.laybys.Any(l => Mathf.Abs(l.s - s) < 70f);
        foreach (var v in w.villages) if (okGap(v.s)) gaps.Add(new MedianGap { s = v.s, half = 12f });
        foreach (var b in w.bridges) if (b.Mid) gaps.Add(new MedianGap { s = b.Centre, half = 12f });
        foreach (var l in w.laybys) { float s = l.s + l.bay * 0.5f + l.taperOut + 40f; if (okGap(s)) gaps.Add(new MedianGap { s = s, half = 12f }); }
        // city: at the real chowks next to our road, and every 350 m
        if (S.plan != null)
            foreach (var city in new[] { S.plan.start, S.plan.end })
                foreach (var ch in city.chowks)
                {
                    path.Project(new Vector3(ch.xy.x, 0f, ch.xy.y), out float cs, out float cl);
                    if (Mathf.Abs(cl) < 35f && S.InCity(cs) && divided(cs) && !gaps.Any(g => Mathf.Abs(g.s - cs) < 60f)) gaps.Add(new MedianGap { s = cs, half = 10f });
                }
        for (float s = 300f; s < Len - 300f; s += 25f)
        {
            float spacing = S.InCity(s) ? 350f : 1200f;
            if (gaps.Any(g => Mathf.Abs(g.s - s) < spacing)) continue;
            if (okGap(s)) gaps.Add(new MedianGap { s = s, half = S.InCity(s) ? 9f : 12f });
        }
        w.gaps = gaps.OrderBy(g => g.s).ToArray();

        // ---- speed breakers (two-lane roads) / rumble strips (divided): before and after stops and big villages
        var breakers = new List<float>(S.speedBreakers);
        foreach (var v in w.villages) if (v.kind == "town" || v.kind == "village") { breakers.Add(v.s - 90f); if (!divided(v.s)) breakers.Add(v.s + 70f); }
        // speed humps (IRC 99) on every road: before each stop's lay-by and after it, and where the town streets begin
        var humps = new List<float>();
        foreach (var v in S.villages) { humps.Add(v.z - 140f); humps.Add(v.z + 110f); }
        if (S.cityStart > 0f) humps.Add(S.cityStart - 60f);
        if (S.cityEnd > 0f && S.cityEnd < Len) humps.Add(S.cityEnd + 60f);
        bool humpOk(float z) => z > 200f && z < Len - 200f && !w.bridges.Any(b => (b.Water || b.Over) && z > b.s0 - 15f - (b.Over ? WorldSpec.OverRamp : 0f) && z < b.s1 + 15f + (b.Over ? WorldSpec.OverRamp : 0f))
                                && !w.IsUnpaved(z) && !w.InTunnel(z, 120f) && Mathf.Abs(Curvature(Index(z))) < 1f / 250f;
        w.humps = humps.Where(humpOk).OrderBy(z => z).ToArray();
        w.speedBreakers = breakers.Where(z => z > 60f && z < Len - 60f && !w.InTunnel(z, 120f) && !w.bridges.Any(b => (b.Water || b.Over) && z > b.s0 - 15f - (b.Over ? WorldSpec.OverRamp : 0f) && z < b.s1 + 15f + (b.Over ? WorldSpec.OverRamp : 0f)))
                                  .OrderBy(z => z).ToArray();

        // ---- dhabas: a few along every stretch of open road, on the left, clear of everything else
        var dh = new List<float>();
        int wantDh = S.dhabas <= 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(S.dhabas * Len / 5000f), S.dhabas, 14);
        for (int k = 0; k < wantDh * 4 && dh.Count < wantDh; k++)
        {
            float s = Len * (0.08f + 0.84f * ((k * 0.381966f + 0.13f) % 1f));
            bool bad = S.InCity(s - 120f) || S.InCity(s + 120f) || w.BridgeAt(s, 100f) != null || w.InTunnel(s, 300f) || w.OverRampAt(s, 100f) != null || w.MidFlyoverAt(s, 200f) != null || w.IsUnpaved(s) || (S.ghatFrom >= 0f && s > S.ghatFrom - 80f)
                       || S.villages.Any(v => Mathf.Abs(s - v.z) < 140f) || w.villages.Any(v => Mathf.Abs(s - v.s) < 80f) || dh.Any(d => Mathf.Abs(s - d) < 400f)
                       || w.gaps.Any(g => Mathf.Abs(g.s - s) < 50f);
            if (!bad) dh.Add(s);
        }
        w.dhabas = dh.OrderBy(x => x).ToArray();
        w.roadside = RoadsideSites(w).ToArray();

        // ---- land use and the ghat valley
        if (S.plan != null && S.plan.zones.Count > 0)
        {
            w.zoneStep = S.plan.zoneStep;
            w.zoneL = S.plan.zones.Select(z => (sbyte)z.left).ToArray();
            w.zoneR = S.plan.zones.Select(z => (sbyte)z.right).ToArray();
        }
        if (S.plan != null && S.plan.ghatSides.Count > 1)
        {
            w.ghatS = S.plan.ghatSides.Select(r => r[0]).ToArray();
            w.ghatRel = S.plan.ghatSides.SelectMany(r => r.Skip(1).Take(6)).ToArray();
        }

        w.signs = MakeSigns(w, path).ToArray();
        return w;
    }

    // ------------------------------------------------------------------ petrol pumps, hotels, hoardings

    /// <summary>
    /// Places beside the open road, clear of everything else: a petrol pump about every 7 km, a highway hotel every 6 km,
    /// hoardings every 900 m or so. Pumps and hotels get flat, tree-free ground (the streamer builds them).
    /// </summary>
    static List<RoadsideSite> RoadsideSites(WorldSpec w)
    {
        var list = new List<RoadsideSite>();
        var flats = new List<FlattenStamp>(w.flats); var clears = new List<ClearRect>(w.clears);
        bool Busy(float s, float pad, float own) =>
            s < 300f || s > Len - 300f || S.InCity(s - pad) || S.InCity(s + pad) || w.BridgeAt(s, 80f) != null || w.InTunnel(s, 250f + pad) || w.OverRampAt(s, 100f) != null
            || w.MidFlyoverAt(s, 220f) != null || w.IsUnpaved(s) || (S.ghatFrom >= 0f && s > S.ghatFrom - 80f)
            || S.villages.Any(v => Mathf.Abs(s - v.z) < 160f + pad) || w.villages.Any(v => Mathf.Abs(s - v.s) < 90f + pad)
            || w.dhabas.Any(d => Mathf.Abs(d - s) < 60f + pad) || w.gaps.Any(gp => Mathf.Abs(gp.s - s) < gp.half + 25f + pad)
            || w.humps.Any(z => Mathf.Abs(z - s) < 30f) || list.Any(x => Mathf.Abs(x.s - s) < own + pad)
            || Mathf.Abs(Curvature(Index(s))) > 1f / 700f;
        void Place(float start, float every, int kind, float pad, float own)
        {
            int k = 0;
            for (float s0 = start; s0 < Len - 300f; s0 += every)
                for (int tries = 0; tries < 12; tries++)
                {
                    float s = s0 + tries * 37f;
                    if (Busy(s, pad, own)) continue;
                    // an expressway's pumps and hotels on our side (its median is closed: the far side cannot be reached)
                    int side = kind == 2 ? (k % 3 == 2 ? 1 : -1) : S.expressway ? -1 : (k % 4 == 3 ? 1 : -1);
                    list.Add(new RoadsideSite { s = s, side = side, kind = kind, variant = k });
                    if (kind < 2)
                    {
                        int i = Index(s);
                        var t = pts[Mathf.Min(pts.Length - 1, i + 10)] - pts[Mathf.Max(0, i - 10)];
                        float yaw = Mathf.Atan2(t.x, t.z) * Mathf.Rad2Deg;
                        float slope = t.y / Mathf.Max(1f, new Vector2(t.x, t.z).magnitude);
                        float e = path_outer(i) + 0.2f, depth = kind == 0 ? 44f : 42f, half = kind == 0 ? 26f : 24f;
                        var rect = side < 0 ? new Rect(-e - depth, -half, depth, 2f * half) : new Rect(e, -half, depth, 2f * half);
                        flats.Add(new FlattenStamp { origin = pts[i], yaw = yaw, rect = rect, baseY = pts[i].y - 0.06f, slope = slope, blend = 16f });
                        clears.Add(new ClearRect { origin = pts[i], yaw = yaw, rect = new Rect(rect.x - 4f, rect.y - 4f, rect.width + 8f, rect.height + 8f) });
                    }
                    k++;
                    break;
                }
        }
        Place(2600f, 7200f, 0, 60f, 0f);       // petrol pumps
        Place(5200f, 6100f, 1, 60f, 0f);       // hotels and lodges
        // the hotel halts (HotelHalt): the authorised meal stop near the middle of the trip, on our side of the road (the
        // bus pulls in without crossing); on a long route one about every 45 km
        int halts = Mathf.Max(1, Mathf.RoundToInt(Len / 45000f));
        for (int h = 0; h < halts; h++)
        {
            float target = Len * (h + 1f) / (halts + 1f);
            for (int tries = 0; tries < 80; tries++)
            {
                float s = target + (tries % 2 == 0 ? 1f : -1f) * (tries / 2) * 70f;
                if (s < 1500f || s > Len - 1500f || Busy(s, 60f, 200f)) continue;
                list.Add(new RoadsideSite { s = s, side = -1, kind = 3, variant = h + (S.id.GetHashCode() & 3) });
                int i = Index(s);
                var t = pts[Mathf.Min(pts.Length - 1, i + 10)] - pts[Mathf.Max(0, i - 10)];
                float yaw = Mathf.Atan2(t.x, t.z) * Mathf.Rad2Deg;
                float slope = t.y / Mathf.Max(1f, new Vector2(t.x, t.z).magnitude);
                float e = path_outer(i) + 0.2f, depth = RoadsideBuilder.HaltDepth + 6f, half = RoadsideBuilder.HaltHalf + 4f;
                var rect = new Rect(-e - depth, -half, depth, 2f * half);
                flats.Add(new FlattenStamp { origin = pts[i], yaw = yaw, rect = rect, baseY = pts[i].y - 0.06f, slope = slope, blend = 18f });
                clears.Add(new ClearRect { origin = pts[i], yaw = yaw, rect = new Rect(rect.x - 4f, rect.y - 4f, rect.width + 8f, rect.height + 8f) });
                Debug.Log($"Hotel halt at {s:0} m (of {Len:0})");
                break;
            }
        }
        Place(500f, 900f, 2, 0f, 70f);         // hoardings
        w.flats = flats.ToArray(); w.clears = clears.ToArray();
        return list.OrderBy(x => x.s).ToList();
    }

    static float path_outer(int i) => outerArr != null && i < outerArr.Length ? outerArr[i] : 10f;
    static float[] outerArr;

    // ------------------------------------------------------------------ signs

    static float KmAt(float s)
    {
        // real kilometres from the start: piecewise linear through the stops (the road is shortened unevenly)
        var anchors = new List<(float s, float km)> { (0f, 0f) };
        if (S.plan != null) foreach (var st in S.plan.stops.OrderBy(x => x.s)) anchors.Add((st.s, st.km));
        anchors.Add((Len, S.realKm));
        for (int i = 1; i < anchors.Count; i++)
            if (s <= anchors[i].s) return Mathf.Lerp(anchors[i - 1].km, anchors[i].km, Mathf.InverseLerp(anchors[i - 1].s, anchors[i].s, s));
        return S.realKm;
    }

    static List<SignSpec> MakeSigns(WorldSpec w, RoadPath path)
    {
        var list = new List<SignSpec>();
        string to = S.toCity.ToUpperInvariant(), from = S.fromCity.ToUpperInvariant();
        float Left(float s) => -(path.outer[Index(s)] + 2.0f);
        bool Clear(float s) => w.BridgeAt(s, 25f) == null && w.OverRampAt(s, 85f) == null && !w.InTunnel(s, 40f) && !w.laybys.Any(l => Mathf.Abs(l.s - s) < 60f) && !w.dhabas.Any(d => Mathf.Abs(d - s) < 20f)
                               && !w.villages.Any(v => v.side < 0 && Mathf.Abs(v.s - s) < 30f) && !w.gaps.Any(g => Mathf.Abs(g.s - s) < g.half + 5f);
        float Free(float s) { for (int k = 0; k < 20 && !Clear(s); k++) s += 12f; return s; }
        void Add(SignSpec.Kind kind, float s, string tex, string text = null, float lateral = float.NaN)
        {
            if (s < 40f || s > Len - 40f) return;
            s = Free(s);
            if (w.InTunnel(s, 40f)) return;
            list.Add(new SignSpec { kind = kind, s = s, lateral = float.IsNaN(lateral) ? Left(s) : lateral, texture = tex, text = text });
        }

        // milestones every 5 real km outside the towns
        float lastKm = -1f;
        for (float s = 50f; s < Len - 50f; s += 10f)
        {
            if (S.InCity(s)) continue;
            float km = KmAt(s);
            int mark = Mathf.FloorToInt(km / 5f) * 5;
            if (mark <= lastKm || km - mark > 0.5f) continue;
            lastKm = mark;
            Add(SignSpec.Kind.Milestone, s, null, $"{to} {Mathf.RoundToInt(S.realKm - km)}\n{from} {Mathf.RoundToInt(km)}", -(path.outer[Index(s)] + 1.4f));
        }
        // green distance boards leaving the town, then about every 25 real km, and before every stop
        float first = S.cityStart >= 0f ? S.cityStart + 80f : 300f;
        Add(SignSpec.Kind.Plate, first, "plate_" + to, $"{Mathf.RoundToInt(S.realKm - KmAt(first))} km");
        for (float km = 25f; km < S.realKm - 15f; km += 25f)
        {
            float s = 0f; while (s < Len && KmAt(s) < km) s += 20f;
            if (!S.InCity(s)) Add(SignSpec.Kind.Plate, s, "plate_" + to, $"{Mathf.RoundToInt(S.realKm - km)} km");
        }
        if (S.roadName.StartsWith("NH 53")) Add(SignSpec.Kind.Wide, first + 70f, "nh53");
        if (S.roadName.StartsWith("NH 44")) Add(SignSpec.Kind.Wide, first + 70f, "nh44");
        foreach (var v in S.villages)
        {
            Add(SignSpec.Kind.Plate, Mathf.Max(60f, v.z - 260f), "plate_" + v.id, $"{Mathf.Max(1, Mathf.RoundToInt(KmAt(v.z) - KmAt(v.z - 260f)))} km");
            Add(SignSpec.Kind.Warning, v.z - 180f, "warn_village");
            Add(SignSpec.Kind.Warning, v.z - 95f, "warn_busstop");
        }
        // warnings: speed breakers, bridges, sharp curves, the ghat, level crossings, road works
        bool divided(float s) => path.medianHalf[Index(s)] > 0.35f;
        foreach (float z in w.speedBreakers) if (!divided(z)) Add(SignSpec.Kind.Warning, z - 50f, "warn_breaker");
        foreach (float z in w.humps) Add(SignSpec.Kind.Warning, z - 60f, "warn_breaker");
        // the choice before a flyover: up the flyover or the service road under it / the town road with the bus stop
        foreach (var b in w.bridges)
        {
            if (b.kind == "road") Add(SignSpec.Kind.Wide, b.s0 - WorldSpec.OverRamp - 160f, "dir_flyover_service");
            else if (b.Mid) Add(SignSpec.Kind.Wide, b.s0 - WorldSpec.OverRamp - 260f, "dir_flyover_town");
        }
        foreach (var b in w.bridges)
        {
            if (b.kind == "river" || b.kind == "canal" || (b.kind == "nala" && b.s1 - b.s0 > 30f)) Add(SignSpec.Kind.Warning, b.s0 - 90f, "warn_bridge");
            if (b.kind == "level_crossing") Add(SignSpec.Kind.Warning, b.s0 - 150f, "warn_rail", "LEVEL CROSSING");
        }
        float lastCurve = -1000f;
        for (int i = 0; i < pts.Length; i += 10)
        {
            float k = Mathf.Abs(Curvature(i));
            if (k < 1f / 260f || S.InCity(cum[i]) || cum[i] - lastCurve < 300f) continue;
            lastCurve = cum[i];
            Add(SignSpec.Kind.Warning, cum[i] - 110f, "warn_curve");
        }
        if (S.ghatFrom >= 0f)
        {
            Add(SignSpec.Kind.Warning, S.ghatFrom - 80f, "warn_ghat");
            Add(SignSpec.Kind.Warning, S.ghatFrom - 40f, null, "GHAT SECTION\nUSE LOW GEAR");
        }
        foreach (var u in w.unpaved)
        {
            Add(SignSpec.Kind.RoadWorks, u.x - 160f, "work_road", "ROAD WORK\nAHEAD");
            Add(SignSpec.Kind.RoadWorks, u.x - 60f, null, "DIVERSION\nGO SLOW");
        }
        foreach (var g in w.gaps) if (!S.InCity(g.s)) Add(SignSpec.Kind.Warning, g.s - 140f, null, "U-TURN\n150 m");
        // tunnels: warnings before the portal (headlights on, no overtaking: the tunnel rules on the Samruddhi)
        foreach (var t in w.tunnels)
        {
            Add(SignSpec.Kind.Warning, t.s0 - 420f, null, "TUNNEL AHEAD\nHEADLIGHTS ON");
            Add(SignSpec.Kind.Warning, t.s0 - 230f, null, "IN TUNNEL\nNO OVERTAKING\nNO STOPPING");
        }
        // expressway: blue gantries about every 2 km
        if (S.expressway)
            for (float s = 600f; s < Len - 500f; s += 2000f)
                if (w.BridgeAt(s, 50f) == null && !w.InTunnel(s, 120f)) list.Add(new SignSpec { kind = SignSpec.Kind.Gantry, s = s, texture = "plate_" + to, text = $"{Mathf.RoundToInt(S.realKm - KmAt(s))} km" });
        // expressway: the lane-wise speed limit gantry (80 left lane, 100 middle, 120 by the median) soon after the entry and
        // then between the distance gantries
        if (S.expressway)
            for (float s = (S.cityStart > 0f ? S.cityStart : 0f) + 900f; s < Len - 700f; s += 2000f)
            {
                float at = s;
                while ((w.BridgeAt(at, 60f) != null || w.InTunnel(at, 150f)) && at < s + 400f) at += 40f;
                if (w.BridgeAt(at, 60f) == null && !w.InTunnel(at, 150f)) list.Add(new SignSpec { kind = SignSpec.Kind.LaneLimits, s = at, texture = "gantry_lanes" });
            }
        return list;
    }

    // ------------------------------------------------------------------ materials and models

    static WorldAssets MakeAssets(WorldSpec spec)
    {
        var a = new WorldAssets();
        var asphaltTex = PH("asphalt_02") ?? Day1Setup.MakeTexture("asphalt_placeholder", 256, 256, (x, y) => { float g = 0.30f + Mathf.PerlinNoise(x * 0.5f, y * 0.5f) * 0.05f; return new Color(g, g, g * 1.03f); });
        a.asphalt = WithNormal(Day1Setup.Mat(P + "Road_Asphalt", Color.white, 0.07f, 0f, asphaltTex), asphaltTex);   // dry asphalt: little shine (no glare streaks at night)
        var slab = Day1Setup.MakeTexture("concrete_pavement", 256, 256, (x, y) =>
        {
            float n = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.05f + Random.value * 0.025f;
            float g = 0.43f + n;
            if (y < 3 || x < 2) g = 0.27f;
            return new Color(g * 1.02f, g, g * 0.95f);
        });
        // Samruddhi's cement-concrete lanes: the photographed tined concrete with slab joints (tools/make_road_textures.py)
        // when it is there, the drawn slab otherwise
        var slabPhoto = PH("samruddhi_concrete");
        a.concrete = slabPhoto != null ? WithNormal(Day1Setup.Mat(P + "Road_Concrete", Color.white, 0.1f, 0f, slabPhoto), slabPhoto, 0.7f)
                                       : Day1Setup.Mat(P + "Road_Concrete", Color.white, 0.07f, 0f, slab);
        var murrum = PH("red_laterite_soil_stones") ?? PH("gravel_road");
        a.gravel = WithNormal(Day1Setup.Mat("Road_Murrum", Color.white, 0.05f, 0f, murrum), murrum);
        var gravel = PH("gravel_road");
        a.shoulder = WithNormal(Day1Setup.Mat("Road_Shoulder", Color.white, 0.05f, 0f, gravel), gravel);
        a.marking = Day1Setup.Mat("Road_Marking", new Color(0.92f, 0.92f, 0.88f), 0.25f);
        a.markingYellow = Day1Setup.Mat("Road_MarkingYellow", new Color(0.95f, 0.75f, 0.10f), 0.25f);
        var kerbTex = Day1Setup.MakeTexture("kerb_black_yellow", 4, 32, (x, y) => y < 16 ? new Color(0.95f, 0.78f, 0.1f) : new Color(0.08f, 0.08f, 0.08f));
        a.kerb = Day1Setup.Mat("Road_Kerb", Color.white, 0.2f, 0f, kerbTex);
        var medTex = PH("farm_soil");
        a.medianGround = WithNormal(Day1Setup.Mat("Road_Median", new Color(0.8f, 0.8f, 0.75f), 0.05f, 0f, medTex), medTex);
        a.bush = Day1Setup.Mat("Median_Shrub", new Color(0.16f, 0.36f, 0.14f), 0.15f);
        a.steel = Day1Setup.Mat("Road_Barrier", new Color(0.74f, 0.76f, 0.78f), 0.55f, 0.7f);
        a.poleConcrete = Day1Setup.Mat("Road_Pole", new Color(0.66f, 0.65f, 0.62f), 0.1f);
        a.wire = Day1Setup.Mat("Road_Wire", new Color(0.06f, 0.06f, 0.06f), 0.2f);
        var conc = PH("brushed_concrete");
        a.bridgeConcrete = WithNormal(Day1Setup.Mat("Bridge_Concrete", new Color(0.86f, 0.85f, 0.82f), 0.08f, 0f, conc, new Vector2(0.25f, 0.25f)), conc, 0.6f);
        a.railing = Day1Setup.Mat("Bridge_Railing", new Color(0.62f, 0.64f, 0.66f), 0.5f, 0.6f);
        a.water = Day1Setup.Mat("River_Water", new Color(0.20f, 0.32f, 0.30f), 0.92f);
        var stripe = Day1Setup.MakeTexture("breaker_stripes", 64, 4, (x, y) => (x / 8) % 2 == 0 ? new Color(0.95f, 0.8f, 0.1f) : new Color(0.08f, 0.08f, 0.08f));
        a.breaker = Day1Setup.Mat("SpeedBreaker", Color.white, 0.2f, 0f, stripe);
        a.stone = Day1Setup.Mat("Milestone_Body", new Color(0.88f, 0.88f, 0.84f), 0.15f);
        a.stoneTop = Day1Setup.Mat("Milestone_Top", new Color(0.95f, 0.75f, 0.1f), 0.2f);
        a.signGreen = Day1Setup.Mat("Sign_Green", new Color(0.02f, 0.38f, 0.18f), 0.3f);
        a.signYellow = Day1Setup.Mat("Sign_Yellow", new Color(0.95f, 0.78f, 0.1f), 0.3f);
        a.signBlue = Day1Setup.Mat("Sign_Blue", new Color(0.05f, 0.22f, 0.55f), 0.3f);
        a.signRed = Day1Setup.Mat("Sign_Red", new Color(0.78f, 0.10f, 0.08f), 0.3f);
        a.post = Day1Setup.Mat("Sign_Post", new Color(0.35f, 0.35f, 0.37f), 0.3f, 0.5f);
        a.wallBlue = Day1Setup.Mat("Dhaba_WallBlue", new Color(0.30f, 0.55f, 0.78f), 0.05f);
        a.wallOchre = Day1Setup.Mat("Dhaba_WallOchre", new Color(0.86f, 0.62f, 0.30f), 0.05f);
        a.wallCream = Day1Setup.Mat("Dhaba_WallCream", new Color(0.90f, 0.86f, 0.74f), 0.05f);
        var iron = PH("corrugated_iron_02");
        a.tin = WithNormal(Day1Setup.Mat("Dhaba_Tin", new Color(0.75f, 0.76f, 0.78f), 0.35f, 0.4f, iron), iron);
        a.wood = Day1Setup.Mat("Wood_Plain", new Color(0.36f, 0.24f, 0.14f), 0.1f);
        var parapet = Day1Setup.MakeTexture("parapet_white_red", 8, 32, (x, y) => y < 16 ? new Color(0.93f, 0.92f, 0.88f) : new Color(0.75f, 0.12f, 0.10f));
        a.parapet = Day1Setup.Mat("Ghat_Parapet", Color.white, 0.15f, 0f, parapet);
        a.patch = Day1Setup.Mat("Road_Patch", new Color(0.55f, 0.55f, 0.56f), 0.1f, 0f, asphaltTex, new Vector2(0.5f, 0.5f));
        a.hole = Day1Setup.Mat("Road_Pothole", new Color(0.22f, 0.18f, 0.14f), 0.55f);
        a.rail = Day1Setup.Mat("Rail_Steel", new Color(0.42f, 0.40f, 0.38f), 0.6f, 0.8f);
        a.sleeper = Day1Setup.Mat("Rail_Sleeper", new Color(0.55f, 0.53f, 0.50f), 0.05f);
        a.cone = Day1Setup.Mat("Road_Cone", new Color(1f, 0.42f, 0.05f), 0.3f);
        var barricade = Day1Setup.MakeTexture("barricade_stripes", 64, 8, (x, y) => ((x + y) / 8) % 2 == 0 ? new Color(0.85f, 0.1f, 0.1f) : new Color(0.95f, 0.95f, 0.95f));
        a.barricade = Day1Setup.Mat("Road_Barricade", Color.white, 0.3f, 0f, barricade);
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Town/town_atlas.png");
        a.facades = Day1Setup.Mat("Town_Facades", Color.white, 0.12f, 0f, atlas);
        var emit = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Town/town_atlas_emit.png");
        if (emit != null) { a.facades.SetTexture("_EmissionMap", emit); a.facades.EnableKeyword("_EMISSION"); a.facades.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(a.facades); }
        a.lamp = Day1Setup.Mat("StreetLamp", new Color(1f, 0.92f, 0.7f), 0.3f);
        a.lamp.EnableKeyword("_EMISSION"); a.lamp.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(a.lamp);
        Day1Setup.MakeTexture("trunk_painted", 8, 64, (x, y) =>
            y < 17 ? new Color(0.93f, 0.92f, 0.88f) : y < 21 ? new Color(0.75f, 0.12f, 0.10f) : new Color(0.30f, 0.21f, 0.13f) * (0.9f + 0.2f * Mathf.PerlinNoise(x, y * 0.3f)));

        // terrain layers: dry grass and stubble, green crops and grass, black cotton soil, forest floor (rock on the ghats)
        a.layers = new[]
        {
            Layer("Layer_DryGround", PH("dry_ground_01") ?? PH("dry_mud_field_001"), 9f),
            Layer("Layer_Green", GreenFields(), 7f),         // green fields and grass (CC0 ambientCG Grass004)
            Layer("Layer_BlackSoil", PH("farm_soil"), 8f),
            spec.ghatFrom >= 0f ? Layer("Layer_Rock", PH("rock_face_03"), 10f) : Layer("Layer_ForestFloor", PH("forest_leaves_02"), 7f),
        };

        var (trees, roles) = VegetationFactory.Trees();
        a.trees = trees; a.treeRole = roles;
        // the median: oleander (pink, white) and bougainvillea shrubs of leaf-cluster cards; Ashoka trees, palms in towns
        a.shrubs = new[] { VegetationFactory.LeafMat("leaves_oleander_pink"), VegetationFactory.LeafMat("leaves_oleander_white"), VegetationFactory.LeafMat("leaves_bougainvillea") };
        a.medianTree = System.Array.Find(trees, t => t != null && t.name == "Tree_Ashoka");
        a.medianPalm = System.Array.Find(trees, t => t != null && t.name == "Tree_Palm");
        a.details = VegetationFactory.Details();

        // every sign picture (Art/Signs) as a material, by name
        var keys = new List<string>(); var mats = new List<Material>();
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Game/Art/Signs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string key = Path.GetFileNameWithoutExtension(path);
            keys.Add(key); mats.Add(TownBuilder.SignMaterial(key, AssetDatabase.LoadAssetAtPath<Texture2D>(path)));
        }
        a.signKeys = keys.ToArray(); a.signMats = mats.ToArray();

        // the route's name boards (villages, rivers, chowks, metro stations)
        var boards = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Art/Boards/boards_{S.id}.png");
        if (boards != null) a.boards = Day1Setup.Mat("Boards_" + S.id, Color.white, 0.25f, 0f, boards);
        // the numbers painted on the bridges' columns (PierNumbers; tools/make_pier_glyphs.py): clamped, sharp at an angle
        const string glyphPath = "Assets/_Game/Art/Piers/pier_glyphs.png";
        if (AssetImporter.GetAtPath(glyphPath) is TextureImporter gimp && (gimp.wrapMode != TextureWrapMode.Clamp || gimp.anisoLevel != 4))
        {
            gimp.wrapMode = TextureWrapMode.Clamp; gimp.anisoLevel = 4; gimp.SaveAndReimport();
        }
        var pierGlyphs = AssetDatabase.LoadAssetAtPath<Texture2D>(glyphPath);
        if (pierGlyphs != null) a.pierNumbers = Day1Setup.Mat("PierNumbers", Color.white, 0.15f, 0f, pierGlyphs);
        // farms
        a.hay = Day1Setup.Mat("Farm_Hay", new Color(0.86f, 0.70f, 0.36f), 0.05f);
        var thatchTex = PH("dry_ground_01");
        a.thatch = Day1Setup.Mat("Farm_Thatch", new Color(0.72f, 0.58f, 0.34f), 0.04f, 0f, thatchTex, new Vector2(0.6f, 0.6f));
        a.cowWhite = Day1Setup.Mat("Farm_CowWhite", new Color(0.88f, 0.86f, 0.82f), 0.2f);
        a.cowBrown = Day1Setup.Mat("Farm_CowBrown", new Color(0.45f, 0.30f, 0.20f), 0.2f);
        var mudTex = PH("dry_mud_field_001");
        a.mud = Day1Setup.Mat("Farm_MudWall", new Color(0.80f, 0.66f, 0.50f), 0.03f, 0f, mudTex, new Vector2(0.5f, 0.5f));
        // street light pools on the road at night: additive, warm, soft edge
        a.lampPool = ParticleMat("Lamp_Pool", 64, 64, (x, y) =>
        {
            float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f;
            float k = Mathf.Clamp01(1f - d); k = k * k * (3f - 2f * k);
            return new Color(1f, 0.82f, 0.55f, k * 0.55f);
        });
        a.lampPool.SetFloat("_Blend", 2f);
        a.lampPool.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        a.lampPool.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        EditorUtility.SetDirty(a.lampPool);
        // flyovers: precast RE wall panels, smooth cast concrete barriers, paver footpaths (Poly Haven CC0 when present)
        var panels = PH("concrete_panels") ?? PH("concrete_wall_006") ?? conc;
        a.reWall = WithNormal(Day1Setup.Mat("Flyover_REWall", new Color(0.88f, 0.87f, 0.84f), 0.08f, 0f, panels, new Vector2(1f, 1f)), panels, 0.8f);
        var smooth = PH("brushed_concrete_2") ?? conc;
        a.jersey = WithNormal(Day1Setup.Mat("Flyover_Jersey", new Color(0.92f, 0.91f, 0.88f), 0.1f, 0f, smooth, new Vector2(0.5f, 1f)), smooth, 0.5f);
        var pavers = PH("concrete_pavers") ?? PH("brick_pavement_02");
        a.footpath = pavers != null ? WithNormal(Day1Setup.Mat("Footpath_Pavers", Color.white, 0.08f, 0f, pavers), pavers, 0.7f) : a.bridgeConcrete;
        a.boardCells = boardUv.ToArray();
        GfxSetup.Apply();                                           // masks, wet roads and river water on the materials written above
        return a;
    }

    static Material ParticleMat(string name, int w, int h, System.Func<int, int, Color> px)
    {
        var tex = Day1Setup.MakeTexture(name.ToLowerInvariant(), w, h, px);
        var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
        imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        string path = $"Assets/_Game/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static TerrainLayer Layer(string name, Texture2D tex, float tile)
    {
        string path = $"Assets/_Game/Materials/{name}.terrainlayer";
        var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, path); }
        l.diffuseTexture = tex; l.normalMapTexture = NormalFor(tex); l.tileSize = new Vector2(tile, tile); l.smoothness = 0f; l.metallic = 0f;
        // dry_ground_01's normal map was made the other way up (its cracks stood out like ribs): turned over
        l.normalScale = tex != null && tex.name.StartsWith("dry_ground_01") ? -0.8f : 0.8f;
        EditorUtility.SetDirty(l);
        return l;
    }

    // ------------------------------------------------------------------ builder edits (stands, stops, towns)

    internal static void AddFlat(Transform frame, Rect rect, float baseY, float slope, float blend)
    {
        if (Streamer == null) return;
        var list = new List<FlattenStamp>(Streamer.spec.flats)
        { new FlattenStamp { origin = frame.position, yaw = frame.eulerAngles.y, rect = rect, baseY = baseY, slope = slope, blend = blend } };
        Streamer.spec.flats = list.ToArray();
        Streamer.Init();
    }

    internal static void AddBeds(List<ClearRect> more)
    {
        if (Streamer == null || more == null || more.Count == 0) return;
        var list = new List<ClearRect>(Streamer.spec.beds ?? new ClearRect[0]); list.AddRange(more);
        Streamer.spec.beds = list.ToArray();
    }

    internal static void AddClears(List<ClearRect> more)
    {
        if (Streamer == null || more == null || more.Count == 0) return;
        var list = new List<ClearRect>(Streamer.spec.clears); list.AddRange(more);
        Streamer.spec.clears = list.ToArray();
    }

    internal static void AddClear(Vector3 origin, float yaw, Rect rect)
    {
        if (Streamer == null) return;
        var list = new List<ClearRect>(Streamer.spec.clears) { new ClearRect { origin = origin, yaw = yaw, rect = rect } };
        Streamer.spec.clears = list.ToArray();
    }

    /// <summary>The ground height (as the game will build it) at a world position.</summary>
    /// <summary>
    /// The ground at a point exactly as the terrain is built there: the tile's own 4 m height samples (each found from the
    /// tile's 32 m grid of nearest-road guesses, as TileBuilder finds them) interpolated between. Everything the editor puts
    /// on the ground stands on this. (It had asked the height function from the globally nearest road point instead: where
    /// the route curves back, a point 200-350 m off could take its height from another stretch of road than the terrain
    /// tile did, and the streets there lay up to 6 m under the built terrain.) The street beds are not in it.
    /// </summary>
    static bool groundRivers;
    internal static float GroundAt(Vector3 world)
    {
        if (Streamer == null || Streamer.Field == null) return world.y;
        if (groundOwner != Streamer || groundRivers != TerrainField.IgnoreRivers) { groundOwner = Streamer; groundRivers = TerrainField.IgnoreRivers; sampleCache.Clear(); coarseCache.Clear(); }
        const float size = TileBuilder.Size; const int hres = TileBuilder.HRes, coarseN = TileBuilder.Coarse;
        float cell = size / (hres - 1);
        int tx = Mathf.FloorToInt(world.x / size), tz = Mathf.FloorToInt(world.z / size);
        float lx = (world.x - tx * size) / cell, lz = (world.z - tz * size) / cell;
        int sx = Mathf.Clamp(Mathf.FloorToInt(lx), 0, hres - 2), sz = Mathf.Clamp(Mathf.FloorToInt(lz), 0, hres - 2);
        float fx = lx - sx, fz = lz - sz;
        float Sample(int x, int z)
        {
            var key = (tx, tz, x, z);
            if (sampleCache.TryGetValue(key, out float h)) return h;
            float cc = size / (coarseN - 1);
            int cx = Mathf.Clamp(Mathf.RoundToInt(x * cell / cc), 0, coarseN - 1), cz = Mathf.Clamp(Mathf.RoundToInt(z * cell / cc), 0, coarseN - 1);
            var ck = (tx, tz, cx, cz);
            if (!coarseCache.TryGetValue(ck, out int guess))
            {
                int gi = Streamer.road.NearestIndex(new Vector3(tx * size + cx * cc, 0f, tz * size + cz * cc), 4000f);
                coarseCache[ck] = guess = gi < 0 ? 0 : gi;
            }
            float wx = tx * size + x * cell, wz = tz * size + z * cell;
            Streamer.Field.Refine(wx, wz, guess, out int id, out float d, out float l);
            h = Streamer.Field.Height(wx, wz, id, d, l);
            sampleCache[key] = h;
            return h;
        }
        float h00 = Sample(sx, sz), h10 = Sample(sx + 1, sz), h01 = Sample(sx, sz + 1), h11 = Sample(sx + 1, sz + 1);
        return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fz);
    }
    static WorldStreamer groundOwner;
    static readonly Dictionary<(int, int, int, int), float> sampleCache = new Dictionary<(int, int, int, int), float>();
    static readonly Dictionary<(int, int, int, int), int> coarseCache = new Dictionary<(int, int, int, int), int>();

    // ------------------------------------------------------------------ texture helpers (shared)

    /// <summary>A Poly Haven colour map by asset id, the 2k version when tools/fetch_polyhaven.py has fetched it.</summary>
    const string AmbientCG = "Assets/_Game/Textures/AmbientCG";

    /// <summary>An ambientCG colour map by id (tools/fetch_ambientcg.py), or null.</summary>
    internal static Texture2D ACG(string id) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{AmbientCG}/{id}_diff_2k.jpg");

    /// <summary>The green terrain layer's colour map: ambientCG Grass004 (green grass with dry blades: the rabi fields and the
    /// winter grass), else Poly Haven leafy_grass (mostly brown leaf litter: with it the land had read brown).</summary>
    static Texture2D GreenFields() => ACG("Grass004") ?? PH("leafy_grass") ?? PH("aerial_grass_rock");

    /// <summary>Points the shared green terrain layer (Materials/Layer_Green.terrainlayer, used by every route's terrain) at
    /// its texture without rebuilding a route; the maps are re-imported first (the normal map as a normal map).</summary>
    internal static void RefreshGreenLayer()
    {
        foreach (var f in new[] { $"{AmbientCG}/Grass004_diff_2k.jpg", $"{AmbientCG}/Grass004_nor_gl_2k.jpg" })
            if (File.Exists(f)) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate);
        var tex = GreenFields();
        Layer("Layer_Green", tex, 7f);
        AssetDatabase.SaveAssets();
        var nrm = NormalFor(tex);
        var imp = nrm != null ? AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(nrm)) as TextureImporter : null;
        Debug.Log($"LAYERS: Layer_Green -> {AssetDatabase.GetAssetPath(tex)}, normal {AssetDatabase.GetAssetPath(nrm)} ({(imp != null ? imp.textureType.ToString() : "none")})");
    }

    internal static Texture2D PH(string id)
    {
        foreach (var res in new[] { "2k", "1k" })
            foreach (var ext in new[] { ".jpg", ".png" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PolyHaven}/{id}_diff_{res}{ext}");
                if (t != null) return t;
            }
        return null;
    }

    internal static Texture2D FindPolyHaven(string keyword)
    {
        if (!AssetDatabase.IsValidFolder(PolyHaven)) return null;
        var exact = PH(keyword);
        if (exact != null) return exact;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PolyHaven }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
            if (!n.Contains(keyword)) continue;
            if (!(n.Contains("_diff") || n.Contains("_col") || n.Contains("albedo"))) continue;
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        return null;
    }

    /// <summary>The matching normal map of a Poly Haven colour map (name_diff_1k -> name_nor_gl_1k), or null.</summary>
    internal static Texture2D NormalFor(Texture2D diffuse)
    {
        if (diffuse == null) return null;
        string p = AssetDatabase.GetAssetPath(diffuse);
        if (!p.Contains("_diff")) return null;
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p.Replace("_diff", "_nor_gl"));
    }

    /// <summary>Adds the normal map (surface detail) to a material made from a Poly Haven colour map.</summary>
    internal static Material WithNormal(Material m, Texture2D diffuse, float strength = 1f)
    {
        var n = NormalFor(diffuse);
        if (n == null || !m.HasProperty("_BumpMap")) return m;
        m.SetTexture("_BumpMap", n);
        if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", strength);
        m.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Font font;

    internal static TextMesh MakeText(Transform parent, string text, float letterHeight, Color color, Vector3 localPos)
    {
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font;
        tm.text = text;
        tm.fontSize = 120;
        tm.characterSize = letterHeight * 10f / 120f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        return tm;
    }
}
