using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pictures of every vehicle with its people in (Occupants), to check that drivers sit at their wheels, riders on their
/// bikes and passengers on their seats: Logs/previews/occ_&lt;vehicle&gt;.png, four views side by side (left side, right
/// side, three-quarter front, from above). Built-in VehicleKit shapes, the imported traffic models and the stand buses.
/// Also logs the dark parts of the imported bus (to tell its window glass from its tyres).
/// Run (needs graphics, no -nographics): Unity -batchmode -quit -projectPath . -executeMethod OccupantPreview.Run -logFile Logs/occ.log
/// </summary>
public static class OccupantPreview
{
    const int Layer = 31, W = 480, H = 360;

    /// <summary>Decodes any new recordings (SoundDecode), then the pictures: one editor start for both.</summary>
    public static void DecodeAndRun()
    {
        SoundDecode.Run();
        Run();
    }

    public static void Run()
    {
        Directory.CreateDirectory("Logs/previews");
        var palette = VehicleKit.Palette(new Color(0.75f, 0.1f, 0.08f), new Color(0.95f, 0.75f, 0.1f), new Color(0.55f, 0.42f, 0.25f));
        var body = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        body.SetTexture("_BaseMap", palette);
        var glass = TrafficFactory.Glass();
        if (glass == null) Debug.LogWarning("OCC: no Resources/Materials/VehicleGlass");
        var kit = new List<(string, Mesh)>
        {
            ("hatch", VehicleKit.Car(0)), ("sedan", VehicleKit.Car(1)), ("suv", VehicleKit.Car(2)), ("truck", VehicleKit.Truck(false)),
            ("auto", VehicleKit.Auto()), ("bike", VehicleKit.Bike()), ("tractor", VehicleKit.Tractor()), ("bus", VehicleKit.Bus()), ("coach", VehicleKit.Coach()), ("sleeper", VehicleKit.Sleeper()), ("tow", VehicleKit.TowTruck()),
        };
        foreach (var (name, mesh) in kit)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = VehicleKit.HasGlass(mesh) && glass != null ? new[] { body, glass } : new[] { body };
            Occupants.Fill(go, mesh.name, null, 0);
            Shoot(go, "occ_" + name);
            Object.DestroyImmediate(go);
        }
        foreach (var prefab in Resources.LoadAll<GameObject>("Traffic"))
        {
            var go = Object.Instantiate(prefab);
            go.name = prefab.name;
            if (Occupants.Fill(go, prefab.name, null, 0) == null) Debug.LogWarning("OCC: no seat layout for " + prefab.name);
            Shoot(go, "occ_" + prefab.name);
            if (prefab.name == "leyland1") DumpDark(go);
            Object.DestroyImmediate(go);
        }
        Debug.Log("OCC: done");
    }

    /// <summary>Glass candidates of every imported model: thin parts in the upper half, with their materials and colours.</summary>
    public static void Inspect()
    {
        Directory.CreateDirectory("Logs/previews");
        foreach (var prefab in Resources.LoadAll<GameObject>("Traffic"))
        {
            var go = Object.Instantiate(prefab);
            var all = Bounds(go);
            Debug.Log($"INSPECT {prefab.name} bounds min {all.min} max {all.max}");
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var b = r.bounds;
                float thin = Mathf.Min(b.size.x, b.size.z);
                if (b.center.y < all.min.y + all.size.y * 0.42f || thin > 0.25f) continue;
                var mats = new List<string>();
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) { mats.Add("-"); continue; }
                    var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                    mats.Add($"{m.name}({c.r:0.00},{c.g:0.00},{c.b:0.00},{c.a:0.00})");
                }
                Debug.Log($"INSPECT {prefab.name} {r.name} [{string.Join(" ", mats)}] min ({b.min.x:0.00},{b.min.y:0.00},{b.min.z:0.00}) max ({b.max.x:0.00},{b.max.y:0.00},{b.max.z:0.00})");
            }
            Object.DestroyImmediate(go);
        }
        Debug.Log("INSPECT: done");
    }

    /// <summary>New recordings decoded, the traffic models made again (glass, the bus's saloon), then the pictures.</summary>
    public static void RebuildAndRun()
    {
        SoundDecode.Run();
        IncomingModels.MakeTraffic();
        Run();
    }

    /// <summary>The traffic models made again, then close-ups of one model's front (env CLOSE=slug): to look at a cab.</summary>
    public static void CloseUp()
    {
        IncomingModels.MakeTraffic();
        string slug = System.Environment.GetEnvironmentVariable("CLOSE") ?? "construction5";
        var prefab = Resources.Load<GameObject>("Traffic/truck/" + slug) ?? Resources.Load<GameObject>("Traffic/bus/" + slug);
        if (prefab == null) { Debug.LogError("OCC: no " + slug); return; }
        var go = Object.Instantiate(prefab);
        Occupants.Fill(go, slug, null, 0);
        var b = Bounds(go);
        // only the front third (the cab): a smaller box to frame
        var cab = new Bounds(new Vector3(b.center.x, b.min.y + b.size.y * 0.6f, b.max.z - b.size.z * 0.18f), new Vector3(b.size.x, b.size.y * 0.6f, b.size.z * 0.36f));
        ShootBox(go, "occ_close_" + slug, cab);
        Object.DestroyImmediate(go);
        Debug.Log("OCC: close-up done");
    }

    /// <summary>Inspect() then the pictures, in one editor start.</summary>
    public static void InspectAndRun()
    {
        Inspect();
        Run();
    }

    static void DumpDark(GameObject go)
    {
        var all = Bounds(go);
        Debug.Log($"OCC leyland1 bounds min {all.min} max {all.max}");
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            var m = r.sharedMaterial;
            string mn = m != null ? m.name : "-";
            var c = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            if (c.r + c.g + c.b > 0.3f) continue;
            var b = r.bounds;
            Debug.Log($"OCC dark {r.name} [{mn}] min ({b.min.x:0.00},{b.min.y:0.00},{b.min.z:0.00}) max ({b.max.x:0.00},{b.max.y:0.00},{b.max.z:0.00})");
        }
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Shoot(GameObject go, string file) => ShootBox(go, file, Bounds(go));

    static void ShootBox(GameObject go, string file, Bounds b)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.enabled = false;      // never cull the people in a picture
        var views = new[] { new Vector3(-1f, 0.18f, 0.05f), new Vector3(1f, 0.18f, 0.05f), new Vector3(-0.75f, 0.35f, 1f), new Vector3(-0.05f, 1f, -0.25f) };
        var sheet = new Texture2D(W * views.Length, H, TextureFormat.RGB24, false);
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        var cam = new GameObject("PreviewCam").AddComponent<Camera>();
        cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.67f, 0.72f);
        cam.fieldOfView = 30f; cam.targetTexture = rt;
        var sun = new GameObject("PreviewSun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.cullingMask = 1 << Layer; sun.intensity = 1.25f;
        sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
        float r = b.extents.magnitude;
        for (int i = 0; i < views.Length; i++)
        {
            var dir = views[i].normalized;
            cam.transform.position = b.center + dir * r * 3.6f;
            cam.transform.LookAt(b.center);
            cam.nearClipPlane = r * 0.05f; cam.farClipPlane = r * 12f;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            sheet.SetPixels(i * W, 0, W, H, tex.GetPixels());
            Object.DestroyImmediate(tex);
        }
        RenderTexture.active = null; cam.targetTexture = null;
        sheet.Apply();
        File.WriteAllBytes($"Logs/previews/{file}.png", sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet); rt.Release();
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(sun.gameObject);
    }
}
