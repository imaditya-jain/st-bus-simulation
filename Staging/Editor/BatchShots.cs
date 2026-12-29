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
        foreach (var spec in RouteSpecs.All)
        {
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
            Shot(cam, bt.TransformPoint(new Vector3(0.55f, 2.40f, 4.22f)), bt.rotation * Quaternion.Euler(5f, 0f, 0f), 62f, spec.id + "_1_driver");
            Shot(cam, bt.TransformPoint(new Vector3(0.18f, 2.42f, -3.9f)), bt.rotation * Quaternion.Euler(9f, 0f, 0f), 64f, spec.id + "_2_cabin");
            var outside = bt.TransformPoint(new Vector3(-7f, 3.2f, 9f));
            Shot(cam, outside, Quaternion.LookRotation(bt.position + Vector3.up * 1.6f - outside), 50f, spec.id + "_3_bus");
            View(cam, road, 120f, 0f, 3.0f, spec.id + "_4_town");
            if (spec.villages.Length > 0) View(cam, road, spec.villages[0].z - 55f, -1.75f, 2.6f, spec.id + "_5_village");
            View(cam, road, road.Length * 0.4f, -road.LaneLateral(road.Length * 0.4f, 1, 0) * -1f, 2.6f, spec.id + "_6_highway");
            View(cam, road, road.Length - 300f, -1.75f, 2.6f, spec.id + "_7_arrival");
            Object.DestroyImmediate(cam.gameObject);
        }
        Debug.Log("BATCH: shots done");
    }

    /// <summary>Looking along the road from distance s, lateral offset, eye height.</summary>
    static void View(Camera cam, RoadPath road, float s, float lateral, float height, string name)
    {
        road.PoseAt(s, lateral, out var p, out var r);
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
