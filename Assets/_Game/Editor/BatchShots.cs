using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Renders check pictures of every built route (no Play mode needed), so the look can be reviewed without a phone:
///   driver view in the first stand, the town street, a village stop with people, the open highway, the city arch, the bus.
/// Run without -nographics:  Unity -batchmode -quit -projectPath . -executeMethod BatchShots.Capture -logFile shots.log
/// Pictures go to Logs/shots.
/// </summary>
public static class BatchShots
{
    const int W = 1280, H = 720;

    public static void Capture()
    {
        Directory.CreateDirectory("Logs/shots");
        string only = System.Environment.GetEnvironmentVariable("ROUTE");
        foreach (var spec in RouteSpecs.All)
        {
            if (!string.IsNullOrEmpty(only) && spec.id != only) continue;
            string path = $"Assets/_Game/Scenes/{spec.sceneName}.unity";
            if (!File.Exists(path)) continue;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var road = Object.FindAnyObjectByType<RoadPath>();
            var bus = GameObject.Find("Bus_Lalpari_Placeholder");
            if (road == null || bus == null) continue;
            var factory = Object.FindAnyObjectByType<PassengerFactory>();
            var template = factory != null ? factory.placeholderMaterial : null;

            // people: a few waiting at the first stand, a few seated in the bus
            var stops = Object.FindObjectsByType<BusStop>();
            int n = 0;
            foreach (var z in stops)
                if (z.waitPoints != null)
                    foreach (var w in z.waitPoints)
                    {
                        if (n++ > 14) break;
                        var h = HumanBuilder.Create(HumanBuilder.RandomKind(n % 7 == 0), template);
                        h.transform.SetPositionAndRotation(w.position + new Vector3(Random.Range(-0.8f, 0.8f), 0f, Random.Range(-1f, 1f)), Quaternion.Euler(0f, Random.Range(0, 360), 0f));
                        h.GetComponent<HumanAnimator>().PoseNow(Random.value < 0.4f ? 1f : 0f, false);
                    }
            var seats = bus.GetComponent<BusSeats>();
            if (seats != null) seats.SetCapacity(44);                      // Awake does not run in edit mode
            if (seats != null)
                for (int i = 0; i < 14; i += 1)
                {
                    var h = HumanBuilder.Create(HumanBuilder.RandomKind(false), template);
                    h.transform.SetParent(bus.transform, false);
                    h.transform.localPosition = seats.SeatLocal(i * 2 + (i % 2));
                    h.GetComponent<HumanAnimator>().PoseNow(0f, true);
                }

            var cam = new GameObject("ShotCam").AddComponent<Camera>();
            cam.farClipPlane = 1500f; cam.nearClipPlane = 0.05f;
            var bt = bus.transform;
            ws = Object.FindAnyObjectByType<WorldStreamer>();
            if (ws != null) { ws.ClearAll(); ws.Init(); ws.BuildNow(bt.position, 900f, 700f); }
            Shot(cam, bt.TransformPoint(new Vector3(0.55f, 2.40f, 4.22f)), bt.rotation * Quaternion.Euler(5f, 0f, 0f), 62f, spec.id + "_1_driver");
            Shot(cam, bt.TransformPoint(new Vector3(0.18f, 2.42f, -3.9f)), bt.rotation * Quaternion.Euler(9f, 0f, 0f), 64f, spec.id + "_2_cabin");
            var outside = bt.TransformPoint(new Vector3(-7f, 3.2f, 9f));
            Shot(cam, outside, Quaternion.LookRotation(bt.position + Vector3.up * 1.6f - outside), 50f, spec.id + "_3_bus");
            View(cam, road, 120f, 0f, 3.0f, spec.id + "_4_town");
            if (spec.villages.Length > 0) View(cam, road, spec.villages[0].z - 55f, -1.75f, 2.6f, spec.id + "_5_village");
            View(cam, road, road.Length * 0.4f, -road.LaneLateral(road.Length * 0.4f, 1, 0) * -1f, 2.6f, spec.id + "_6_highway");
            View(cam, road, road.Length - 300f, -1.75f, 2.6f, spec.id + "_7_arrival");
            if (ws != null)
            {
                var b = System.Array.Find(ws.spec.bridges, x => x.kind == "river") ?? System.Array.Find(ws.spec.bridges, x => x.Water || x.Over);
                if (b != null) View(cam, road, b.s0 - 70f, road.LaneLateral(b.s0, 1, 0), 2.6f, spec.id + "_8_bridge");
                if (b != null && b.Water)
                {
                    // the bridge from the river bank
                    road.PoseAt(b.Centre, road.HalfWidthAt(b.Centre) + 45f, out var bank, out var br);
                    road.PoseAt(b.Centre, 0f, out var mid, out _);
                    Build(bank);
                    var eye = bank + Vector3.up * 4f + (br * Vector3.forward) * 25f;
                    Shot(cam, eye, Quaternion.LookRotation(mid - eye), 60f, spec.id + "_8b_bridge_side");
                }
                if (ws.spec.villages.Length > 0) { var v = ws.spec.villages[ws.spec.villages.Length / 2]; View(cam, road, v.s - 70f, road.LaneLateral(v.s, 1, 0), 2.6f, spec.id + "_9_village_osm"); }
                // fields beside the open road, looking out of the left window
                float fs = road.Length * 0.55f;
                road.PoseAt(fs, road.LaneLateral(fs, 1, 0), out var fp, out var fr);
                Build(fp);
                Shot(cam, fp + Vector3.up * 2.6f, fr * Quaternion.Euler(6f, -60f, 0f), 62f, spec.id + "_10_fields");
                if (ws.spec.ghatFrom >= 0f) View(cam, road, ws.spec.ghatFrom + (road.Length - ws.spec.ghatFrom) * 0.4f, road.LaneLateral(ws.spec.ghatFrom, 1, 0), 2.6f, spec.id + "_11_ghat");
                if (ws.spec.unpaved.Length > 0) View(cam, road, ws.spec.unpaved[0].x - 40f, road.LaneLateral(ws.spec.unpaved[0].x, 1, 0), 2.6f, spec.id + "_12_roadworks");
                if (ws.spec.gaps.Length > 0) { var gp = ws.spec.gaps[ws.spec.gaps.Length / 2]; View(cam, road, gp.s - 60f, road.LaneLateral(gp.s, 1, 1), 2.6f, spec.id + "_13_median_gap"); }
                // every stop's lay-by from the driver's seat as the bus pulls in, and from the platform
                for (int k = 0; k < ws.spec.laybys.Length; k++)
                {
                    var l = ws.spec.laybys[k];
                    View(cam, road, l.s - 45f, road.LaneLateral(l.s - 45f, 1, 0), 2.4f, $"{spec.id}_14_layby{k}_approach");
                    road.PoseAt(l.s, -(road.HalfWidthAt(l.s) + 9f), out var lp, out var lr);
                    Build(lp);
                    Shot(cam, lp + Vector3.up * 1.7f, lr * Quaternion.Euler(8f, 60f, 0f), 62f, $"{spec.id}_14_layby{k}_platform");
                }
                // flyovers and over-bridges: the ramp up from the bottom, and from beside the ramp
                int nb = 0;
                foreach (var ob in ws.spec.bridges)
                {
                    if (!ob.Over || nb++ > 2) continue;
                    View(cam, road, ob.s0 - 260f, road.LaneLateral(ob.s0, 1, 0), 2.4f, $"{spec.id}_15_flyover{nb}_ramp");
                    road.PoseAt(ob.s0 - 90f, -(road.HalfWidthAt(ob.s0) + 40f), out var fp2, out var fr2);
                    Build(fp2);
                    road.PoseAt(ob.s0 - 20f, 0f, out var fm, out _);
                    var feye = fp2 + Vector3.up * 3f;
                    Shot(cam, feye, Quaternion.LookRotation(fm - feye), 62f, $"{spec.id}_15_flyover{nb}_side");
                }
                ws.ClearAll();
            }
            Object.DestroyImmediate(cam.gameObject);
        }
        Debug.Log("BATCH: shots done");
    }

    static WorldStreamer ws;

    /// <summary>Builds the streamed world (terrain, road, trees) around a point before a picture is taken there.</summary>
    static void Build(Vector3 p) { if (ws != null) ws.BuildNow(p, 900f, 700f); }

    /// <summary>Looking along the road from distance s, lateral offset, eye height.</summary>
    static void View(Camera cam, RoadPath road, float s, float lateral, float height, string name)
    {
        road.PoseAt(s, lateral, out var p, out var r);
        Build(p);
        road.PoseAt(s + 30f, lateral, out var ahead, out _);
        var eye = p + Vector3.up * height;
        Shot(cam, eye, Quaternion.LookRotation(ahead + Vector3.up * (height - 1.0f) - eye), 60f, name);
    }

    static void Shot(Camera cam, Vector3 pos, Quaternion rot, float fov, string name)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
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
