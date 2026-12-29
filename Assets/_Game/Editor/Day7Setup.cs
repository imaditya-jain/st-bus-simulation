using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Day 7 menus:
///   9.  Project setup (URP asset, mobile)     - creates and assigns a mobile URP pipeline asset (needed for every scene)
///   10. Build Day 7 scenes                    - Boot, MainMenu and World_Vidarbha, build list, credits screen text
///   11. Build Android APK / 11b development build with profiler
/// </summary>
public static class Day7Setup
{
    const string SceneDir = "Assets/_Game/Scenes/";
    const string Boot = SceneDir + "Boot.unity";
    const string Menu = SceneDir + "MainMenu.unity";
    const string World = SceneDir + "World_Vidarbha.unity";
    const string Day6Scene = SceneDir + "Day6_Traffic.unity";
    const string SettingsDir = "Assets/_Game/Settings";

    // ------------------------------------------------------------------ 9. URP asset

    [MenuItem("ST Bus Sim/9. Project setup (URP asset, mobile)")]
    internal static void ProjectSetup()
    {
        Directory.CreateDirectory(SettingsDir);
        var existing = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(SettingsDir + "/ST_URP.asset");
        RenderPipelineAsset asset = existing;

        if (asset == null)
        {
            var type = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
            if (type == null) { Debug.LogError("URP is not installed. Run menu 1 first and wait for it to finish."); return; }
            try
            {
                // RendererType is a top-level enum and CreateRendererAsset is internal in URP 17.x
                var rendererTypeEnum = Type.GetType("UnityEngine.Rendering.Universal.RendererType, Unity.RenderPipelines.Universal.Runtime")
                                       ?? type.GetNestedType("RendererType", BindingFlags.Public | BindingFlags.NonPublic);
                var createRenderer = type.GetMethod("CreateRendererAsset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, new[] { typeof(string), rendererTypeEnum, typeof(bool), typeof(string) }, null);
                var rendererData = createRenderer.Invoke(null, new object[]
                    { SettingsDir + "/ST_URP.asset", Enum.ToObject(rendererTypeEnum, 1), true, "Renderer" });
                var create = type.GetMethod("Create", BindingFlags.Public | BindingFlags.Static);
                asset = (RenderPipelineAsset)create.Invoke(null, new[] { rendererData });
                AssetDatabase.CreateAsset(asset, SettingsDir + "/ST_URP.asset");
            }
            catch (Exception e)
            {
                Debug.LogError("Could not create the URP asset automatically (" + e.Message + ").\n" +
                               "Do it by hand: Project window > right-click > Create > Rendering > URP Asset (with Universal Renderer), " +
                               "then Edit > Project Settings > Graphics > Default Render Pipeline = that asset, and set the same in Quality.");
                return;
            }
        }

        // Mobile-friendly settings (property names are URP's serialized fields; missing ones are skipped)
        var so = new SerializedObject(asset);
        SetBool(so, "m_SupportsHDR", true);                          // tone-mapped HDR: bright lamps and sky keep their detail
        SetInt(so, "m_MSAA", 2);
        SetFloat(so, "m_RenderScale", 0.8f);
        SetFloat(so, "m_ShadowDistance", 40f);
        SetInt(so, "m_ShadowCascadeCount", 1);
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetBool(so, "m_SoftShadowsSupported", false);
        SetInt(so, "m_AdditionalLightsRenderingMode", 1);
        SetInt(so, "m_AdditionalLightsPerObjectLimit", 6);
        SetBool(so, "m_SupportsTerrainHoles", true);           // the tunnel portals open the hillside (TileBuilder's terrain holes)
        SetBool(so, "m_SupportsLightCookies", true);                 // shaped headlight beams (cut-off, no burnt near road)
        SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);           // two headlights, reversing lamps, the nearest street lights
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(asset);

        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;
        AssetDatabase.SaveAssets();
        Debug.Log("URP asset ready and assigned: " + SettingsDir + "/ST_URP.asset (mobile settings: no HDR, no MSAA, 1 shadow cascade, 40 m shadows). " +
                  "Re-run menus 2, 4, 5, 6, 7, 8 if your scenes were built before this and look pink.");
    }

    static void SetBool(SerializedObject so, string name, bool v) { var p = so.FindProperty(name); if (p != null) p.boolValue = v; }
    static void SetInt(SerializedObject so, string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
    static void SetFloat(SerializedObject so, string name, float v) { var p = so.FindProperty(name); if (p != null) p.floatValue = v; }

    // ------------------------------------------------------------------ 10. scenes

    [MenuItem("ST Bus Sim/10. Build Day 7 scenes (Boot, MainMenu, World)")]
    internal static void BuildScenes()
    {
        Directory.CreateDirectory(SceneDir);
        WriteCredits();

        // Boot
        var boot = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MakeCamera();
        new GameObject("BootLoader").AddComponent<BootLoader>();
        EditorSceneManager.SaveScene(boot, Boot);

        // Main menu
        var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildMenuBackdrop();
        new GameObject("MainMenu").AddComponent<MainMenuUI>();
        AddPostFx();
        EditorSceneManager.SaveScene(menu, Menu);

        // Game world = the Day 6 scene plus the session, FPS tools and static batching
        if (File.Exists(Day6Scene))
        {
            var world = EditorSceneManager.OpenScene(Day6Scene, OpenSceneMode.Single);
            AddSession();
            EditorSceneManager.SaveScene(world, World);
        }
        else if (!File.Exists(World))
            Debug.Log("No Day 6 scene: the game scenes come from menus 12b / 12 / 13 / 14 (World_Vidarbha is built by 12b or 14).");

        UpdateBuildList();
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(Boot);
        Debug.Log("Day 7 scenes ready (Boot, MainMenu, World_Vidarbha); stands and signs marked for static batching. Build list updated. Open Boot and press Play.");
    }

    /// <summary>GameSession, FPS tools and static batching on the open scene.</summary>
    internal static void AddSession()
    {
        AddPostFx();
        if (UnityEngine.Object.FindAnyObjectByType<GameSession>() == null)
            new GameObject("GameSession").AddComponent<GameSession>();
        if (UnityEngine.Object.FindAnyObjectByType<PerfOverlay>() == null)
            new GameObject("PerfOverlay").AddComponent<PerfOverlay>();
        if (UnityEngine.Object.FindAnyObjectByType<AdaptiveQuality>() == null)
            new GameObject("AdaptiveQuality").AddComponent<AdaptiveQuality>();

        int batched = 0;
        foreach (var name in new[] { "Stands", "Milestones", "VillageLamps" })
        {
            var go = GameObject.Find(name);
            if (go == null) continue;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponent<TextMesh>() != null) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                batched++;
            }
        }
    }

    /// <summary>Boot, MainMenu and every World scene that exists, in that order.</summary>
    internal static void UpdateBuildList()
    {
        var list = new System.Collections.Generic.List<string>();
        foreach (var p in new[] { Boot, Menu }) if (File.Exists(p)) list.Add(p);
        foreach (var r in BusCatalog.Routes)
        {
            string path = SceneDir + r.scene + ".unity";
            if (r.scene.Length > 0 && File.Exists(path)) list.Add(path);
        }
        EditorBuildSettings.scenes = list.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
    }

    /// <summary>
    /// The 3D scene behind the main menu: golden-hour light, a field and a road, a few trees, the bus parked on the
    /// road (driving parts removed: it only has to look good), and a camera that MenuBackdrop circles around it.
    /// </summary>
    static void BuildMenuBackdrop()
    {
        Day1Setup.CreateLighting();
        var sun = GameObject.Find("Sun");
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(22f, -35f, 0f);
            var l = sun.GetComponent<Light>(); l.intensity = 1.15f; l.color = new Color(1f, 0.86f, 0.68f);
        }
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.80f, 0.78f, 0.74f); RenderSettings.fogStartDistance = 60f; RenderSettings.fogEndDistance = 380f;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

        var grassTex = RoadBuilder.FindPolyHaven("grass");
        var asphaltTex = RoadBuilder.FindPolyHaven("asphalt");
        var grass = RoadBuilder.WithNormal(Day1Setup.Mat("Menu_Grass", grassTex != null ? Color.white : new Color(0.35f, 0.48f, 0.2f), 0.05f, 0f, grassTex, new Vector2(60f, 60f)), grassTex);
        var asphalt = RoadBuilder.WithNormal(Day1Setup.Mat("Menu_Asphalt", asphaltTex != null ? Color.white : new Color(0.25f, 0.25f, 0.26f), 0.2f, 0f, asphaltTex, new Vector2(1.5f, 60f)), asphaltTex);
        var paint = Day1Setup.Mat("Menu_RoadPaint", new Color(0.93f, 0.93f, 0.88f), 0.3f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ground.name = "Ground"; UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
        ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f); ground.transform.localScale = new Vector3(600f, 600f, 1f);
        ground.transform.position = new Vector3(0f, -0.02f, 0f);
        ground.GetComponent<Renderer>().sharedMaterial = grass;
        var road = GameObject.CreatePrimitive(PrimitiveType.Quad);
        road.name = "Road"; UnityEngine.Object.DestroyImmediate(road.GetComponent<Collider>());
        road.transform.rotation = Quaternion.Euler(90f, 0f, 0f); road.transform.localScale = new Vector3(10f, 600f, 1f);
        road.transform.position = new Vector3(-1.75f, 0.0f, 0f);
        road.GetComponent<Renderer>().sharedMaterial = asphalt;
        foreach (float x in new[] { -6.5f, 3.0f })
        {
            var line = GameObject.CreatePrimitive(PrimitiveType.Quad);
            line.name = "EdgeLine"; UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
            line.transform.rotation = Quaternion.Euler(90f, 0f, 0f); line.transform.localScale = new Vector3(0.15f, 600f, 1f);
            line.transform.position = new Vector3(x, 0.01f, 0f);
            line.GetComponent<Renderer>().sharedMaterial = paint;
        }
        for (float z = -300f; z < 300f; z += 9f)
        {
            var dash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dash.name = "Dash"; UnityEngine.Object.DestroyImmediate(dash.GetComponent<Collider>());
            dash.transform.rotation = Quaternion.Euler(90f, 0f, 0f); dash.transform.localScale = new Vector3(0.15f, 4f, 1f);
            dash.transform.position = new Vector3(-1.75f, 0.01f, z);
            dash.GetComponent<Renderer>().sharedMaterial = paint;
            GameObjectUtility.SetStaticEditorFlags(dash, StaticEditorFlags.BatchingStatic);
        }

        // the drive's own trees (VegetationFactory's), the species in turn; MenuGround sets them on the land
        var species = new System.Collections.Generic.List<GameObject>();
        foreach (string n in new[] { "Neem", "Mango", "Eucalyptus", "Tamarind", "Gulmohar", "Palm", "Babool", "Peepal", "Teak", "Amaltas", "Banyan", "Ashoka" })
        {
            var one = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Prefabs/Vegetation/Tree_{n}.prefab");
            if (one != null) species.Add(one);
        }
        var rnd = new System.Random(3);
        for (int i = 0; i < 40 && species.Count > 0; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float x = side * (12f + (float)rnd.NextDouble() * 60f) - 1.75f;
            float z = -120f + (float)rnd.NextDouble() * 240f;
            var t = (GameObject)PrefabUtility.InstantiatePrefab(species[(i * 7 + i / 5) % species.Count]);
            t.transform.position = new Vector3(x, 0f, z);
            t.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            float sc = 0.8f + (float)rnd.NextDouble() * 0.6f;
            t.transform.localScale = new Vector3(sc, sc, sc);
        }

        // the bus, without its driving parts; wheels put where the suspension would hold them
        var bus = Day1Setup.BuildPlaceholderBus(out _, out _);
        foreach (Transform child in bus.transform)
        {
            if (!child.name.StartsWith("Wheel_")) continue;
            var wc = bus.transform.Find("WheelColliders/WC_" + child.name.Substring(6));
            if (wc != null) child.localPosition = wc.localPosition + Vector3.down * 0.12f;
        }
        foreach (var c in bus.GetComponents<MonoBehaviour>()) if (!(c is BusController)) UnityEngine.Object.DestroyImmediate(c);
        UnityEngine.Object.DestroyImmediate(bus.GetComponent<BusController>());
        UnityEngine.Object.DestroyImmediate(bus.GetComponent<Rigidbody>());
        UnityEngine.Object.DestroyImmediate(bus.transform.Find("WheelColliders").gameObject);
        bus.transform.SetPositionAndRotation(new Vector3(-1.75f, 0f, 0f), Quaternion.Euler(0f, 0f, 0f));

        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cam.tag = "MainCamera";
        var c2 = cam.GetComponent<Camera>(); c2.nearClipPlane = 0.2f; c2.farClipPlane = 600f; c2.fieldOfView = 42f;
        var backdrop = cam.AddComponent<MenuBackdrop>();
        backdrop.bus = bus.transform; backdrop.cam = c2;
    }

    /// <summary>Global post-processing (colour grading, warmth, vignette, bloom on High) for the open scene.</summary>
    internal static void AddPostFx()
    {
        const string path = "Assets/_Game/Settings/ST_PostFX.asset";
        Directory.CreateDirectory("Assets/_Game/Settings");
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var ca = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
            ca.postExposure.Override(0.12f); ca.contrast.Override(14f); ca.saturation.Override(12f);
            var wb = profile.Add<UnityEngine.Rendering.Universal.WhiteBalance>(true);
            wb.temperature.Override(7f);
            var vg = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vg.intensity.Override(0.22f); vg.smoothness.Override(0.45f);
            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            bloom.intensity.Override(0.35f); bloom.threshold.Override(0.95f);
            foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
        UpgradePostFx(profile);
        if (UnityEngine.Object.FindAnyObjectByType<Volume>() == null)
        {
            var go = new GameObject("PostFX");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true; v.sharedProfile = profile;
            go.AddComponent<PostFxQuality>();
        }
        foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>())
            UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
    }

    /// <summary>
    /// The 2027 look: HDR with neutral tone mapping (no clipped skies or lamps), bloom only on bright things (lamps, headlights,
    /// the sun on chrome), richer colour, a light vignette. Applied to the existing profile as well as a new one.
    /// </summary>
    static void UpgradePostFx(VolumeProfile profile)
    {
        T Get<T>() where T : VolumeComponent
        {
            if (!profile.TryGet<T>(out var c)) { c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); }
            c.active = true;
            return c;
        }
        var tm = Get<UnityEngine.Rendering.Universal.Tonemapping>();
        tm.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.Neutral);
        var ca = Get<UnityEngine.Rendering.Universal.ColorAdjustments>();
        ca.postExposure.Override(0.35f); ca.contrast.Override(16f); ca.saturation.Override(18f);
        var bloom = Get<UnityEngine.Rendering.Universal.Bloom>();
        bloom.threshold.Override(1.05f); bloom.intensity.Override(0.6f); bloom.scatter.Override(0.68f);
        var vg = Get<UnityEngine.Rendering.Universal.Vignette>();
        vg.intensity.Override(0.18f); vg.smoothness.Override(0.5f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
    }

    static void MakeCamera()
    {
        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cam.tag = "MainCamera";
        var c = cam.GetComponent<Camera>();
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = new Color(0.07f, 0.09f, 0.13f);
    }

    internal static void WriteCredits()
    {
        var sb = new StringBuilder();
        sb.AppendLine("ST BUS SIM");
        sb.AppendLine(BusCatalog.DeveloperCredit);
        if (!string.IsNullOrEmpty(BusCatalog.DeveloperLinkedIn)) sb.AppendLine(BusCatalog.DeveloperLinkedIn);
        sb.AppendLine();
        sb.AppendLine("A fan-made driving game. Not affiliated with or endorsed by MSRTC; no official logos or livery are used.");
        sb.AppendLine();
        sb.AppendLine("Made with Unity (Universal Render Pipeline, uGUI).");
        sb.AppendLine("Game code, road and stand builders, sounds and placeholder models: generated for this project.");

        // Only credit what is really in the project
        bool Has(string folder) => Directory.Exists(folder) && Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Any(f => !f.EndsWith(".meta"));
        if (Has("Assets/_Game/Textures/PolyHaven")) sb.AppendLine("Textures: Poly Haven and ambientCG (CC0).");
        if (Has("Assets/_Game/Resources/Passengers") || Has("Assets/_Game/Models/Passengers/Characters")) sb.AppendLine("Characters and animations: Mixamo (Adobe).");
        if (Has("Assets/_Game/Resources/Announcements")) sb.AppendLine("Announcements: recorded for this game.");
        if (Has("Assets/_Game/Resources/Audio")) sb.AppendLine("Sounds: see the list below.");
        if (Has("Assets/_Game/Resources/Traffic")) sb.AppendLine("Vehicle models: see the list below.");
        if (Directory.Exists("tools/data/real")) sb.AppendLine("Map data \u00A9 OpenStreetMap contributors (ODbL): roads, streets, buildings, shop and place names. Routing: OSRM.");
        sb.AppendLine("State outline and rivers: Natural Earth (public domain).");
        sb.AppendLine("Fonts: Rajdhani and Noto Sans Devanagari (SIL Open Font License), Material Icons (Apache 2.0).");
        sb.AppendLine();
        sb.AppendLine("Third-party assets:");
        int rows = 0;
        if (File.Exists("CREDITS.md"))
            foreach (var line in File.ReadAllLines("CREDITS.md"))
            {
                if (!line.TrimStart().StartsWith("|") || line.Contains("---") || line.Contains("| Asset |")) continue;
                var cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (cells.Length >= 4 && cells[0].Length > 0) { sb.AppendLine($"- {cells[0]}  by {cells[1]}  ({cells[3]})  {cells[2]}"); rows++; }
            }
        if (rows == 0) sb.AppendLine("- none yet");
        Directory.CreateDirectory("Assets/_Game/Resources");
        File.WriteAllText("Assets/_Game/Resources/credits.txt", sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset("Assets/_Game/Resources/credits.txt");
    }

    // ------------------------------------------------------------------ 11. APK

    [MenuItem("ST Bus Sim/11. Build Android APK")]
    static void BuildApk() => BuildAndroid(false);

    [MenuItem("ST Bus Sim/11b. Build Development APK (profiler) and Run on phone")]
    static void BuildDevApk() => BuildAndroid(true);

    static void BuildAndroid(bool development)
    {
        var scenes = EditorBuildSettings.scenes.Where(sc => sc.enabled).Select(sc => sc.path).ToArray();
        if (scenes.Length < 3 || !File.Exists(Boot)) { Debug.LogError("Run menu 10 first (Boot, MainMenu and a World scene)."); return; }

        Day1Setup.AndroidSettings();                      // IL2CPP, ARM64, API 26+, landscape
        EditorUserBuildSettings.buildAppBundle = false;   // APK for sideloading
        Directory.CreateDirectory("Builds");

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            target = BuildTarget.Android,
            locationPathName = development ? "Builds/STBusSim_dev.apk" : "Builds/STBusSim.apk",
            options = development
                ? BuildOptions.Development | BuildOptions.AllowDebugging | BuildOptions.ConnectWithProfiler | BuildOptions.AutoRunPlayer
                : BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            Debug.Log($"APK built: {summary.outputPath}  ({summary.totalSize / 1048576f:0.0} MB, {summary.totalTime.TotalSeconds:0} s). Install: adb install -r \"{summary.outputPath}\"");
        else
            Debug.LogError($"Android build {summary.result}: {summary.totalErrors} error(s). See the Console above for the first error.");
    }
}
