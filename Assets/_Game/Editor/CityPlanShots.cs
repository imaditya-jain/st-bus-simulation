using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Pictures of a route's cities as built (edit mode, no Play mode): a plan straight down (900 m across: the streets, the
/// blocks, the plots along them) and two bird's-eye views into the blocks on either side of the road, at the start city's
/// centre and edge and at the end city. Logs/shots/plan_&lt;route&gt;_*.png.
/// ROUTE=nagpur_wardha Unity -batchmode -quit -projectPath . -executeMethod CityPlanShots.Run   (no -nographics)
/// </summary>
public static class CityPlanShots
{
    const int W = 1280, H = 720;

    public static void Run()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var road = Object.FindAnyObjectByType<RoadPath>();
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        if (ws != null) { ws.ClearAll(); ws.Init(); }           // the streamer needs its road field before it can build
        Directory.CreateDirectory("Logs/shots");
        var cam = new GameObject("PlanCam").AddComponent<Camera>();
        cam.farClipPlane = 4000f; cam.nearClipPlane = 0.3f;
        float L = road.Length;
        float cs = spec.cityStart > 0f ? spec.cityStart : 1500f, ce = spec.cityEnd > 0f ? spec.cityEnd : L - 1500f;
        foreach (var (name, s) in new[] { ("start", cs * 0.5f), ("startedge", cs * 0.85f), ("end", (ce + L) * 0.5f) })
        {
            road.PoseAt(s, 0f, out var p, out var r);
            if (ws != null) ws.BuildNow(p, 1300f, 1000f);
            cam.orthographic = true; cam.orthographicSize = 300f;
            Shot(cam, p + Vector3.up * 700f, Quaternion.LookRotation(Vector3.down, r * Vector3.forward), $"plan_{id}_{name}_top");
            cam.orthographic = false; cam.fieldOfView = 55f;
            foreach (float side in new[] { -1f, 1f })
            {
                var eye = p + r * new Vector3(side * 120f, 70f, -90f);
                var look = p + r * new Vector3(side * 150f, 0f, 90f);
                Shot(cam, eye, Quaternion.LookRotation(look - eye), $"plan_{id}_{name}_bird{(side < 0f ? "L" : "R")}");
            }
        }
        if (ws != null) ws.ClearAll();                          // nothing generated is left in the scene
        Debug.Log("CITYPLAN: done");
    }

    /// <summary>
    /// Close-ups of the city streets as a driver and a low drone see them: in each city, the busiest junctions (3+ ways),
    /// bends where two ways join end to end, mouths on our road and plain stretches, each from 28 m up looking down at 50
    /// degrees, the junctions and stretches also from a driver's eye 1.7 m up. Logs/shots/street_&lt;route&gt;_&lt;city&gt;_*.png.
    /// TAG=before|after picks the name prefix so a fix can be compared with what was there.
    /// </summary>
    public static void Streets()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        string tag = System.Environment.GetEnvironmentVariable("TAG") ?? "now";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        if (ws != null) { ws.ClearAll(); ws.Init(); }
        Directory.CreateDirectory("Logs/shots");
        var cam = new GameObject("StreetCam").AddComponent<Camera>();
        cam.farClipPlane = 2500f; cam.nearClipPlane = 0.1f; cam.fieldOfView = 60f;
        foreach (var net in Object.FindObjectsByType<StreetNet>())
        {
            int n = net.nodes.Length;
            if (n == 0) continue;
            var deg = new int[n];
            for (int e = 0; e < net.edgeA.Length; e++) { deg[net.edgeA[e]]++; deg[net.edgeB[e]]++; }
            var centre = Vector3.zero; foreach (var p in net.nodes) centre += p; centre /= n;
            // spread the picks: the junction nearest each of a few points around the centre
            var picks = new System.Collections.Generic.List<(string kind, int node)>();
            void PickNear(string kind, System.Func<int, bool> ok, int count)
            {
                var used = new System.Collections.Generic.List<Vector3>();
                for (int c = 0; c < count; c++)
                {
                    int best = -1; float bd = -1f;
                    for (int i = 0; i < n; i++)
                    {
                        if (!ok(i)) continue;
                        float near = (net.nodes[i] - centre).magnitude;
                        if (near > 380f) continue;
                        float apart = 1e6f; foreach (var u in used) apart = Mathf.Min(apart, (net.nodes[i] - u).magnitude);
                        float score = Mathf.Min(apart, 400f) - near * 0.15f;
                        if (best < 0 || score > bd) { bd = score; best = i; }
                    }
                    if (best < 0) break;
                    used.Add(net.nodes[best]); picks.Add((kind, best));
                }
            }
            PickNear("junction", i => deg[i] >= 3 && net.nodeRoadS[i] < 0f, 4);
            PickNear("bend", i => deg[i] == 2 && net.nodeRoadS[i] < 0f, 3);
            PickNear("mouth", i => net.nodeRoadS[i] >= 0f, 3);
            int k = 0;
            foreach (var (kind, node) in picks)
            {
                var p = net.nodes[node];
                // look along one of the node's edges
                Vector3 along = Vector3.forward;
                for (int e = 0; e < net.edgeA.Length; e++)
                {
                    if (net.edgeA[e] != node && net.edgeB[e] != node) continue;
                    int s0 = net.edgeStart[e], c = net.edgeCount[e];
                    var q = net.edgeA[e] == node ? net.pts[s0 + Mathf.Min(1, c - 1)] : net.pts[s0 + Mathf.Max(0, c - 2)];
                    along = q - p; along.y = 0f; if (along.sqrMagnitude > 0.01f) { along.Normalize(); break; }
                }
                if (ws != null) ws.BuildNow(p, 500f, 400f);
                var eye = p - along * 30f + Vector3.up * 28f;
                Shot(cam, eye, Quaternion.LookRotation(p - eye), $"street_{tag}_{net.cityId}_{k}_{kind}_drone");
                if (kind != "bend")
                {
                    var feet = p - along * 22f; feet.y = p.y + 1.7f;
                    Shot(cam, feet, Quaternion.LookRotation(along + Vector3.down * 0.06f), $"street_{tag}_{net.cityId}_{k}_{kind}_eye");
                }
                k++;
            }
            Debug.Log($"STREETSHOTS {net.cityId}: {k} places, {n} nodes");
            // measured: the terrain as built (its tiles, the street beds let down) against every point of every street
            if (ws != null)
            {
                Vector3 mn = net.pts[0], mx = net.pts[0];
                foreach (var q in net.pts) { mn = Vector3.Min(mn, q); mx = Vector3.Max(mx, q); }
                ws.BuildNow((mn + mx) * 0.5f, (mx - mn).magnitude * 0.5f + 600f, 0f);
                var terrains = Terrain.activeTerrains;
                int above = 0, checkedPts = 0; float worst = -9f; Vector3 worstAt = Vector3.zero;
                foreach (var q in net.pts)
                {
                    foreach (var t in terrains)
                    {
                        var tp = t.transform.position; var sz = t.terrainData.size;
                        if (q.x < tp.x || q.z < tp.z || q.x > tp.x + sz.x || q.z > tp.z + sz.z) continue;
                        float ty = t.SampleHeight(q) + tp.y, ex = ty - q.y;
                        checkedPts++;
                        if (ex > 0f) above++;
                        if (ex > worst) { worst = ex; worstAt = q; }
                        break;
                    }
                }
                Debug.Log($"STREETGROUND {net.cityId}: {checkedPts} street points checked, the land above the street at {above}, worst {worst:0.00} m at {worstAt}");
            }
        }
        if (ws != null) ws.ClearAll();
        Debug.Log("STREETSHOTS: done");
    }

    /// <summary>
    /// Our road through each city seen straight down, 90 m of it a picture (every 120 m), with the road's direction up:
    /// anything lying on the carriageway (a street's surface, ground showing through) shows at once.
    /// Logs/shots/road_&lt;tag&gt;_&lt;route&gt;_&lt;start|end&gt;_&lt;metres&gt;.png
    /// </summary>
    public static void RoadThrough()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        string tag = System.Environment.GetEnvironmentVariable("TAG") ?? "now";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var road = Object.FindAnyObjectByType<RoadPath>();
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        if (ws != null) { ws.ClearAll(); ws.Init(); }
        Directory.CreateDirectory("Logs/shots");
        var cam = new GameObject("RoadCam").AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 26f; cam.farClipPlane = 600f; cam.nearClipPlane = 0.3f;
        float L = road.Length;
        float cs = spec.cityStart > 0f ? spec.cityStart : 1500f, ce = spec.cityEnd > 0f ? spec.cityEnd : L - 1500f;
        int k = 0;
        foreach (var (name, a, b) in new[] { ("start", 60f, cs), ("end", ce, L - 60f) })
            for (float s = a; s < b; s += 120f)
            {
                road.PoseAt(s, 0f, out var p, out var r);
                if (ws != null && k % 4 == 0) ws.BuildNow(p, 500f, 400f);
                var fwd = r * Vector3.forward; fwd.y = 0f; fwd.Normalize();
                Shot(cam, p + Vector3.up * 200f, Quaternion.LookRotation(Vector3.down, fwd), $"road_{tag}_{id}_{name}_{s:0000}");
                k++;
            }
        if (ws != null) ws.ClearAll();
        Debug.Log($"ROADTHROUGH: {k} pictures");
    }

    /// <summary>
    /// Only the measurement, in detail: every street point against the terrain as built; the worst ten with how far they
    /// are from our road, the ground the street was laid on (TerrainField.Height) and the terrain mesh there, and how many
    /// lie within 20 m of our road. STREETGROUND lines.
    /// </summary>
    public static void StreetGround()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        var road = Object.FindAnyObjectByType<RoadPath>();
        ws.ClearAll(); ws.Init();
        foreach (var net in Object.FindObjectsByType<StreetNet>())
        {
            Vector3 mn = net.pts[0], mx = net.pts[0];
            foreach (var q in net.pts) { mn = Vector3.Min(mn, q); mx = Vector3.Max(mx, q); }
            ws.BuildNow((mn + mx) * 0.5f, (mx - mn).magnitude * 0.5f + 600f, 0f);
            var terrains = Terrain.activeTerrains;
            var bad = new System.Collections.Generic.List<(float ex, Vector3 p, float toRoad, float fieldH, float meshH)>();
            int checkedPts = 0, nearRoad = 0;
            foreach (var q in net.pts)
                foreach (var t in terrains)
                {
                    var tp = t.transform.position; var sz = t.terrainData.size;
                    if (q.x < tp.x || q.z < tp.z || q.x > tp.x + sz.x || q.z > tp.z + sz.z) continue;
                    float ty = t.SampleHeight(q) + tp.y, ex = ty - q.y;
                    checkedPts++;
                    if (ex > 0f)
                    {
                        road.ProjectNear(q, 400f, out float rs, out float rl);
                        float toRoad = Mathf.Abs(rl) - road.HalfWidthAt(Mathf.Clamp(rs, 0f, road.Length));
                        int i = road.NearestIndex(q, 5000f);
                        ws.Field.Refine(q.x, q.z, i, out int fid, out float fd, out float fl);
                        bad.Add((ex, q, toRoad, ws.Field.Height(q.x, q.z, fid, fd, fl), ty));
                        if (toRoad < 20f) nearRoad++;
                    }
                    break;
                }
            bad.Sort((a, b) => b.ex.CompareTo(a.ex));
            Debug.Log($"STREETGROUND {net.cityId}: {checkedPts} points, land above the street at {bad.Count} ({nearRoad} within 20 m of our road)");
            for (int k = 0; k < Mathf.Min(10, bad.Count); k++)
            {
                var b = bad[k];
                Debug.Log($"STREETGROUND {net.cityId} #{k}: {b.ex:0.00} m at {b.p}, {b.toRoad:0} m from our road's edge, street {b.p.y:0.00}, laid on {b.fieldH:0.00}, terrain mesh {b.meshH:0.00}");
            }
        }
        ws.ClearAll();
    }

    /// <summary>
    /// The road across every bridge's ends, measured: the corridor built round each end of each bridge (deck and approach),
    /// then a ray straight down every 0.5 m along each lane's middle from 30 m before the joint to 30 m after; a ray that
    /// does not land on the road's own surface (it falls through to the terrain, the river or nothing) is a hole. And a
    /// picture of each bridge's approach from the driver's seat. ROADJOIN lines, Logs/shots/bridge_&lt;route&gt;_&lt;n&gt;.png.
    /// </summary>
    public static void RoadJoins()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var road = Object.FindAnyObjectByType<RoadPath>();
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        ws.ClearAll(); ws.Init();
        Directory.CreateDirectory("Logs/shots");
        var cam = new GameObject("BridgeCam").AddComponent<Camera>();
        cam.farClipPlane = 1500f; cam.nearClipPlane = 0.1f; cam.fieldOfView = 60f;
        int bridges = 0, rays = 0, holes = 0, k = 0;
        var holeAt = new System.Collections.Generic.List<string>();
        foreach (var b in ws.spec.bridges)
        {
            if (!(b.Water || b.Over)) continue;
            bridges++;
            foreach (float js in new[] { b.s0, b.s1 })
            {
                road.PoseAt(Mathf.Clamp(js, 0f, road.Length), 0f, out var jp, out _);
                ws.BuildNow(jp, 300f, 200f);
                Physics.SyncTransforms();
                for (float s = js - 30f; s <= js + 30f; s += 0.5f)
                {
                    if (s < 0f || s > road.Length) continue;
                    foreach (int lane in new[] { -1, 1 })
                    {
                        float lat = road.LaneLateral(s, lane, 0);
                        road.PoseAt(s, lat, out var p, out _);
                        rays++;
                        bool onRoad = false;
                        foreach (var hit in Physics.RaycastAll(p + Vector3.up * 6f, Vector3.down, 12f))
                        {
                            if (hit.collider is TerrainCollider) continue;
                            if (Mathf.Abs(hit.point.y - p.y) < 0.35f) { onRoad = true; break; }
                        }
                        if (!onRoad) { holes++; if (holeAt.Count < 12) holeAt.Add($"{s:0.0} m lane {lane}"); }
                    }
                }
            }
            // the approach from the driver's seat
            road.PoseAt(Mathf.Max(0f, b.s0 - 35f), road.LaneLateral(Mathf.Max(0f, b.s0 - 35f), 1, 0), out var e, out var er);
            ws.BuildNow(e, 400f, 300f);
            if (k < 8) Shot(cam, e + Vector3.up * 2.4f, er * Quaternion.Euler(4f, 0f, 0f), $"bridge_{id}_{k}_{b.kind}");
            k++;
        }
        ws.ClearAll();
        Debug.Log($"ROADJOIN {id}: {bridges} bridges, {rays} rays along the lanes at their ends, holes at {holes}" + (holeAt.Count > 0 ? " (" + string.Join(", ", holeAt) + ")" : ""));
    }

    /// <summary>
    /// Pictures at given distances along our road (AT=1650,1800): from the driver's seat in the left lane, from a drone
    /// behind and above, and straight down. Logs/shots/at_&lt;route&gt;_&lt;metres&gt;_{eye,drone,top}.png
    /// </summary>
    public static void At()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_wardha";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity", OpenSceneMode.Single);
        var road = Object.FindAnyObjectByType<RoadPath>();
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        ws.ClearAll(); ws.Init();
        Directory.CreateDirectory("Logs/shots");
        var cam = new GameObject("AtCam").AddComponent<Camera>();
        cam.farClipPlane = 2000f; cam.nearClipPlane = 0.1f; cam.fieldOfView = 60f;
        foreach (var part in (System.Environment.GetEnvironmentVariable("AT") ?? "1650").Split(','))
        {
            if (!float.TryParse(part, out float s)) continue;
            road.PoseAt(s, road.LaneLateral(s, 1, 0), out var p, out var r);
            ws.BuildNow(p, 600f, 500f);
            Shot(cam, p + Vector3.up * 2.4f, r * Quaternion.Euler(4f, 0f, 0f), $"at_{id}_{s:0000}_eye");
            var fwd = r * Vector3.forward;
            Shot(cam, p - fwd * 45f + Vector3.up * 35f, Quaternion.LookRotation(p + fwd * 40f - (p - fwd * 45f + Vector3.up * 35f)), $"at_{id}_{s:0000}_drone");
            cam.orthographic = true; cam.orthographicSize = 60f;
            Shot(cam, p + fwd * 30f + Vector3.up * 300f, Quaternion.LookRotation(Vector3.down, fwd), $"at_{id}_{s:0000}_top");
            cam.orthographic = false;
        }
        ws.ClearAll();
        Debug.Log("ATSHOTS: done");
    }

    static void Shot(Camera cam, Vector3 pos, Quaternion rot, string name)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        File.WriteAllBytes($"Logs/shots/{name}.png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }
}
