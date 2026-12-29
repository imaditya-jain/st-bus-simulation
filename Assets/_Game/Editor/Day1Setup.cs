using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Menu: ST Bus Sim > ... Builds the Day 1 test scene (flat road + placeholder bus with all systems).
/// When the real Lalpari model is ready, swap the visuals (see docs/DAY1.md); scripts stay the same.
/// </summary>
public static class Day1Setup
{
    const string ScenePath = "Assets/_Game/Scenes/Day1_TestRoad.unity";
    const string MatDir = "Assets/_Game/Materials";
    const string TexDir = "Assets/_Game/Textures";

    [MenuItem("ST Bus Sim/1. Install URP (once)")]
    static void InstallUrp()
    {
        Client.Add("com.unity.render-pipelines.universal");
        Debug.Log("Installing URP. When it finishes, use ST Bus Sim > 2. Build Day 1 Test Scene.");
    }

    [MenuItem("ST Bus Sim/2. Build Day 1 Test Scene")]
    static void BuildScene()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(TexDir);
        Directory.CreateDirectory("Assets/_Game/Scenes");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        CreateLighting();
        BuildRoad();
        CreatePlayer(new Vector3(0f, 0.6f, 0f), Quaternion.identity);


        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuild(ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("Day 1 test scene ready: " + ScenePath + ". Press Play (WASD, Space = handbrake, R = reverse, V = camera).");
    }


    /// <summary>Sun + procedural sky. Shared with the Day 2 road builder.</summary>
    internal static void CreateLighting()
    {
        Directory.CreateDirectory(MatDir);
        var sun = new GameObject("Sun");
        var light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        // the STBus/Sky dome (DayNight drives its colours, sun, moon, stars and clouds); the built-in one if it is missing
        var skyShader = Shader.Find("STBus/Sky");
        Material sky;
        if (skyShader != null)
        {
            sky = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Sky_ST.mat");
            if (sky == null) { sky = new Material(skyShader); AssetDatabase.CreateAsset(sky, MatDir + "/Sky_ST.mat"); }
            sky.SetTexture("_CloudTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Sky/clouds.png"));
            EditorUtility.SetDirty(sky);
        }
        else
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, AssetDatabase.GenerateUniqueAssetPath(MatDir + "/Sky.mat"));
        }
        RenderSettings.skybox = sky;
        RenderSettings.sun = light;
    }

    /// <summary>Bus + camera rig + touch HUD at a pose. Shared with the Day 2 road builder.</summary>
    internal static GameObject CreatePlayer(Vector3 position, Quaternion rotation)
    {
        var bus = BuildPlaceholderBus(out var cockpit, out var side);
        bus.transform.SetPositionAndRotation(position, rotation);

        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 1500f;
        var rig = camGo.AddComponent<CameraRig>();
        rig.cam = cam;
        rig.target = bus.transform;
        rig.cockpitAnchor = cockpit;
        rig.sideAnchor = side;
        rig.input = bus.GetComponent<BusInput>();

        var ui = new GameObject("BusUI").AddComponent<BusUI>();
        ui.bus = bus.GetComponent<BusController>();
        ui.input = bus.GetComponent<BusInput>();
        ui.indicators = bus.GetComponent<BusIndicators>();
        ui.doors = bus.GetComponent<BusDoors>();
        ui.cameraRig = rig;
        return bus;
    }

    [MenuItem("ST Bus Sim/3. Android Build Settings")]
    internal static void AndroidSettings()
    {
        var cfg = ReleaseConfig.Load();
        PlayerSettings.productName = cfg.productName;
        PlayerSettings.companyName = cfg.companyName;
        PlayerSettings.bundleVersion = cfg.versionName;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, cfg.applicationId);
        PlayerSettings.Android.resizeableActivity = false;      // full-screen landscape (the foldable support crashed on first launch)
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;   // newest SDK installed; Google Play requires a recent target
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        // the phone's frame budget: skinned meshes (passengers, the driver's arms) deformed on the GPU in batches, not on
        // the CPU every frame; frame timing stats for AdaptiveQuality and the perf overlay (CPU and GPU times)
        PlayerSettings.meshDeformation = MeshDeformation.GPUBatched;
        // the route scenes' mesh colliders (city streets, buildings, walls) cooked at build time: cooked on the phone while
        // the scene loaded, they had made loading a route take minutes
        PlayerSettings.bakeCollisionMeshes = true;
        PlayerSettings.enableFrameTimingStats = true;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        Debug.Log($"Android settings applied: {cfg.applicationId}, version {cfg.versionName}, IL2CPP, ARM64, API 26+, landscape.");
    }

    internal static void AddSceneToBuild(string path)
    {
        var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (list.Exists(s => s.path == path)) return;
        list.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ---------------- materials ----------------

    /// <summary>Turns a URP Lit material see-through (alpha blended, no depth write).</summary>
    internal static Material MakeTransparent(Material m, float alpha)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
        c.a = alpha;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Many boxes as ONE mesh and one renderer (cheap to draw), saved as an asset.</summary>
    internal static GameObject Combined(Transform parent, string name, Material mat, System.Collections.Generic.List<(Vector3 pos, Vector3 size)> boxes)
    {
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var combine = new CombineInstance[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
            combine[i] = new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(boxes[i].pos, Quaternion.identity, boxes[i].size) };
        var mesh = new Mesh { name = name };
        mesh.CombineMeshes(combine, true, true);
        Directory.CreateDirectory("Assets/_Game/Models/Bus");
        AssetDatabase.CreateAsset(mesh, $"Assets/_Game/Models/Bus/{name}.asset");
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// <summary>Roof with rounded long edges (like a real bus body) and closed ends, as one mesh.</summary>
    internal static GameObject RoundedRoof(Transform parent, Material mat)
    {
        const float halfW = 1.25f, y0 = 2.775f, y1 = 3.12f, r = 0.28f, zf = 5.25f, zb = -5.25f;
        var prof = new System.Collections.Generic.List<Vector2> { new Vector2(-halfW, y0) };
        for (int k = 0; k <= 6; k++) { float a = Mathf.PI - k / 6f * Mathf.PI * 0.5f; prof.Add(new Vector2(-halfW + r + Mathf.Cos(a) * r, y1 - r + Mathf.Sin(a) * r)); }
        for (int k = 0; k <= 6; k++) { float a = Mathf.PI * 0.5f - k / 6f * Mathf.PI * 0.5f; prof.Add(new Vector2(halfW - r + Mathf.Cos(a) * r, y1 - r + Mathf.Sin(a) * r)); }
        prof.Add(new Vector2(halfW, y0));
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        for (int k = 0; k < prof.Count - 1; k++)
        {
            int s0 = v.Count;
            v.Add(new Vector3(prof[k].x, prof[k].y, zb)); v.Add(new Vector3(prof[k + 1].x, prof[k + 1].y, zb));
            v.Add(new Vector3(prof[k + 1].x, prof[k + 1].y, zf)); v.Add(new Vector3(prof[k].x, prof[k].y, zf));
            t.AddRange(new[] { s0, s0 + 2, s0 + 1, s0, s0 + 3, s0 + 2 });
        }
        foreach (float z in new[] { zf, zb })                                   // end caps
        {
            int c = v.Count;
            v.Add(new Vector3(0f, y0, z));
            foreach (var p2 in prof) v.Add(new Vector3(p2.x, p2.y, z));
            for (int k = 0; k < prof.Count - 1; k++)
                if (z > 0f) t.AddRange(new[] { c, c + 2 + k, c + 1 + k }); else t.AddRange(new[] { c, c + 1 + k, c + 2 + k });
        }
        var mesh = new Mesh { name = "BusRoof" };
        mesh.SetVertices(v); mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        Directory.CreateDirectory("Assets/_Game/Models/Bus");
        AssetDatabase.CreateAsset(mesh, "Assets/_Game/Models/Bus/BusRoof.asset");
        var go = new GameObject("Roof");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// <summary>A bus steering wheel (ring, three spokes, hub) as one mesh, tilted back towards the driver.</summary>
    internal static GameObject SteeringWheel(Transform parent, Material mat, Vector3 centre, float radius, float tilt)
    {
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var parts = new System.Collections.Generic.List<CombineInstance>();
        var frame = Matrix4x4.TRS(centre, Quaternion.Euler(tilt, 0f, 0f), Vector3.one);
        const int segments = 22;
        float seg = 2f * Mathf.PI * radius / segments * 1.08f;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * 360f;
            var rot = Quaternion.Euler(0f, a, 0f);
            parts.Add(new CombineInstance { mesh = cube, transform = frame * Matrix4x4.TRS(rot * new Vector3(0f, 0f, radius), rot, new Vector3(seg, 0.038f, 0.038f)) });
        }
        foreach (float a in new[] { 90f, 270f, 180f })
        {
            var rot = Quaternion.Euler(0f, a, 0f);
            parts.Add(new CombineInstance { mesh = cube, transform = frame * Matrix4x4.TRS(rot * new Vector3(0f, 0f, radius * 0.5f), rot, new Vector3(0.05f, 0.025f, radius)) });
        }
        parts.Add(new CombineInstance { mesh = cube, transform = frame * Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.11f, 0.05f, 0.11f)) });
        var mesh = new Mesh { name = "CockpitWheel" };
        mesh.CombineMeshes(parts.ToArray(), true, true);
        Directory.CreateDirectory("Assets/_Game/Models/Bus");
        AssetDatabase.CreateAsset(mesh, "Assets/_Game/Models/Bus/CockpitWheel.asset");
        var go = new GameObject("CockpitWheel");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    internal static Shader LitShader()
    {
        var s = Shader.Find("Universal Render Pipeline/Lit");
        return s != null ? s : Shader.Find("Standard");
    }

    // Materials made in this editor session, by name. Re-creating an asset at the same path destroys the old one and
    // leaves every object already using it in the open scene with a missing (pink) material, so a name is made once
    // per session and then shared (for example the street lamps of several villages, or the pads of several stops).
    static readonly System.Collections.Generic.Dictionary<string, Material> madeThisSession = new System.Collections.Generic.Dictionary<string, Material>();

    internal static Material Mat(string name, Color color, float smoothness = 0.3f, float metallic = 0f, Texture tex = null, Vector2? tiling = null)
    {
        if (madeThisSession.TryGetValue(name, out var made) && made != null) return made;
        var m = new Material(LitShader()) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            var t = tiling ?? Vector2.one;
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", t);
            if (m.HasProperty("_MainTex")) m.SetTextureScale("_MainTex", t);
        }
        AssetDatabase.CreateAsset(m, $"{MatDir}/{name}.mat");
        madeThisSession[name] = m;
        return m;
    }

    internal static Texture2D MakeTexture(string file, int w, int h, System.Func<int, int, Color> px)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var c = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) c[y * w + x] = px(x, y);
        tex.SetPixels(c);
        tex.Apply();
        string path = $"{TexDir}/{file}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.anisoLevel = 8;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------------- road ----------------

    static void BuildRoad()
    {
        const float roadWidth = 12f, length = 3000f;

        // Placeholder asphalt: 12 m x 12 m tile, edge lines + dashed centre line + noise.
        var road = MakeTexture("road_placeholder", 256, 256, (x, y) =>
        {
            float u = x / 255f, v = y / 255f;
            float n = Mathf.PerlinNoise(x * 0.35f, y * 0.35f) * 0.06f;
            var c = new Color(0.16f + n, 0.16f + n, 0.17f + n);
            if (u < 0.04f || u > 0.96f) c = new Color(0.9f, 0.9f, 0.9f);                 // edge lines
            if (Mathf.Abs(u - 0.5f) < 0.012f && v < 0.35f) c = new Color(0.95f, 0.8f, 0.1f); // yellow dashes
            return c;
        });
        var grass = MakeTexture("ground_placeholder", 64, 64, (x, y) =>
        {
            float n = Mathf.PerlinNoise(x * 0.2f, y * 0.2f);
            return new Color(0.28f + n * 0.1f, 0.40f + n * 0.12f, 0.18f);
        });

        var groundMat = Mat("Ground", Color.white, 0.05f, 0f, grass, new Vector2(400f, 800f));
        var roadMat = Mat("Road", Color.white, 0.15f, 0f, road, new Vector2(1f, length / 12f));

        var ground = new GameObject("Ground");
        var gc = ground.AddComponent<BoxCollider>();
        gc.size = new Vector3(4000f, 1f, 4000f);
        gc.center = new Vector3(0f, -0.5f, 1400f);
        var gv = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(gv.GetComponent<Collider>());
        gv.name = "GroundVisual";
        gv.transform.SetParent(ground.transform, false);
        gv.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        gv.transform.localScale = new Vector3(4000f, 4000f, 1f);
        gv.transform.localPosition = new Vector3(0f, -0.02f, 1400f);
        gv.GetComponent<Renderer>().sharedMaterial = groundMat;

        var rv = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(rv.GetComponent<Collider>());
        rv.name = "Road";
        rv.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        rv.transform.localScale = new Vector3(roadWidth, length, 1f);
        rv.transform.position = new Vector3(0f, 0.01f, length * 0.5f - 200f);
        rv.GetComponent<Renderer>().sharedMaterial = roadMat;
    }

    // ---------------- placeholder bus ----------------

    internal static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool keepCollider = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    internal static GameObject BuildPlaceholderBus(out Transform cockpit, out Transform side)
    {
        var red = Mat("Bus_Red", new Color(0.70f, 0.10f, 0.08f), 0.72f, 0.15f);       // glossy paint
        var yellow = Mat("Bus_Yellow", new Color(0.95f, 0.75f, 0.1f), 0.4f);
        var glass = MakeTransparent(Mat("Bus_Glass", new Color(0.10f, 0.15f, 0.19f), 0.95f, 0.1f), 0.55f);
        var screenGlass = MakeTransparent(Mat("Bus_Windscreen", new Color(0.55f, 0.65f, 0.72f), 0.95f, 0.1f), 0.16f);
        var trim = Mat("Bus_Trim", new Color(0.07f, 0.07f, 0.08f), 0.35f, 0.2f);
        var seatMat = Mat("Bus_Seat", new Color(0.16f, 0.24f, 0.42f), 0.2f);
        var tail = Mat("Bus_Tail", new Color(0.60f, 0.04f, 0.03f), 0.6f);
        var led = Mat("Bus_LED", new Color(0.03f, 0.03f, 0.03f), 0.4f);
        var plate = Mat("Bus_Plate", new Color(0.92f, 0.92f, 0.90f), 0.3f);
        var acGrey = Mat("Bus_AC", new Color(0.80f, 0.82f, 0.84f), 0.5f, 0.3f);
        var cabin = Mat("Bus_Cabin", new Color(0.62f, 0.62f, 0.60f), 0.2f);
        var tyre = Mat("Bus_Tyre", new Color(0.05f, 0.05f, 0.05f), 0.1f);
        var lampOff = Mat("Bus_Indicator", new Color(0.25f, 0.12f, 0f), 0.3f);
        var white = Mat("Bus_Headlight", new Color(1f, 1f, 0.85f), 0.6f);
        var rim = Mat("Bus_Rim", new Color(0.62f, 0.63f, 0.66f), 0.6f, 0.8f);

        var root = new GameObject("Bus_Lalpari_Placeholder");
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 9000f;

        // Body (collider on the root so wheels and body share one rigidbody)
        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(2.5f, 2.5f, 10.5f);
        col.center = new Vector3(0f, 1.9f, 0f);

        var body = new GameObject("Body").transform;
        body.SetParent(root.transform, false);
        // Hollow body: thin red shell (one mesh), so the cabin, the seats and the seated passengers are real and show
        // through the windows. Floor at 1.0 m, window line at 1.85 m, roof inside at 2.77 m; door opening front-left.
        var shell = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(1.235f, 1.275f, 0f), new Vector3(0.03f, 1.15f, 10.5f)),          // right side below the windows
            (new Vector3(-1.235f, 1.275f, -1.025f), new Vector3(0.03f, 1.15f, 8.45f)),     // left side behind the door
            (new Vector3(-1.235f, 1.275f, 4.825f), new Vector3(0.03f, 1.15f, 0.85f)),      // left side in front of the door
            (new Vector3(0f, 1.275f, -5.235f), new Vector3(2.5f, 1.15f, 0.03f)),           // back
            (new Vector3(0f, 1.16f, 5.235f), new Vector3(2.5f, 0.92f, 0.03f)),             // front below the windscreen
            (new Vector3(0f, 2.31f, -5.235f), new Vector3(2.5f, 0.92f, 0.03f)),            // back above the window line (rear window is the glass box)
        };
        Combined(body, "BodyShell", red, shell);
        Part(PrimitiveType.Cube, "Skirt", body, new Vector3(0f, 0.78f, 0f), new Vector3(2.52f, 0.16f, 10.52f), trim);
        var stripe = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(1.255f, 1.2f, 0f), new Vector3(0.02f, 0.22f, 10.52f)),
            (new Vector3(-1.255f, 1.2f, -1.025f), new Vector3(0.02f, 0.22f, 8.47f)),
            (new Vector3(-1.255f, 1.2f, 4.835f), new Vector3(0.02f, 0.22f, 0.87f)),
            (new Vector3(0f, 1.2f, 5.255f), new Vector3(2.52f, 0.22f, 0.02f)),
            (new Vector3(0f, 1.2f, -5.255f), new Vector3(2.52f, 0.22f, 0.02f)),
        };
        Combined(body, "Stripe", yellow, stripe);
        Part(PrimitiveType.Cube, "Windows", body, new Vector3(0f, 2.3f, -0.2f), new Vector3(2.52f, 0.9f, 9.6f), glass);
        var cabGlass = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(1.262f, 2.3f, 4.925f), new Vector3(0.02f, 0.9f, 0.65f)),          // driver's side window
            (new Vector3(-1.262f, 2.3f, 4.925f), new Vector3(0.02f, 0.9f, 0.65f)),
        };
        Combined(body, "CabGlass", glass, cabGlass);
        RoundedRoof(body, red);
        Part(PrimitiveType.Cube, "Windscreen", body, new Vector3(0f, 2.16f, 5.27f), new Vector3(2.36f, 1.12f, 0.04f), screenGlass);

        // window pillars and the front corner (A) pillars (one mesh)
        var pillars = new System.Collections.Generic.List<(Vector3, Vector3)>();
        for (float z = -4.6f; z <= 4.1f; z += 1.15f)
            foreach (float x in new[] { -1.262f, 1.262f }) pillars.Add((new Vector3(x, 2.3f, z), new Vector3(0.03f, 0.92f, 0.12f)));
        foreach (float x in new[] { -1.262f, 1.262f })
        {
            pillars.Add((new Vector3(x, 2.3f, 4.6f), new Vector3(0.04f, 0.92f, 0.08f)));
            pillars.Add((new Vector3(x * 0.97f, 2.18f, 5.21f), new Vector3(0.09f, 1.16f, 0.09f)));
        }
        Combined(body, "WindowPillars", trim, pillars);

        // cabin: floor, inner wall lining, luggage racks (one mesh, cabin colour)
        var cabinParts = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(0f, 0.97f, 0f), new Vector3(2.44f, 0.06f, 10.44f)),               // floor
            (new Vector3(1.214f, 1.425f, 0f), new Vector3(0.012f, 0.85f, 10.4f)),          // lining right
            (new Vector3(-1.214f, 1.425f, -1.025f), new Vector3(0.012f, 0.85f, 8.4f)),     // lining left
            (new Vector3(-1.214f, 1.425f, 4.825f), new Vector3(0.012f, 0.85f, 0.8f)),
            (new Vector3(0f, 1.425f, -5.214f), new Vector3(2.4f, 0.85f, 0.012f)),          // lining back
            (new Vector3(1.02f, 2.62f, -1.0f), new Vector3(0.38f, 0.035f, 7.6f)),          // luggage racks
            (new Vector3(-1.02f, 2.62f, -1.0f), new Vector3(0.38f, 0.035f, 7.6f)),
            (new Vector3(0f, 1.55f, 3.55f), new Vector3(1.2f, 1.1f, 0.04f)),               // partition behind the driver (right half)
        };
        cabinParts[cabinParts.Count - 1] = (new Vector3(0.62f, 1.55f, 3.55f), new Vector3(1.15f, 1.1f, 0.04f));
        Combined(body, "Cabin", cabin, cabinParts);

        // 2+2 seats: back rests and cushions, matching BusSeats (first row z 2.7, 0.72 m pitch)
        var seats = new System.Collections.Generic.List<(Vector3, Vector3)>();
        for (int r = 0; r < 11; r++)
            foreach (float x in new[] { -0.95f, -0.5f, 0.5f, 0.95f })
            {
                float z = 2.7f - r * 0.72f;
                seats.Add((new Vector3(x, 1.78f, z - 0.27f), new Vector3(0.42f, 0.64f, 0.07f)));   // back rest
                seats.Add((new Vector3(x, 1.46f, z - 0.05f), new Vector3(0.42f, 0.09f, 0.42f)));   // cushion
            }
        Combined(body, "SeatBacks", seatMat, seats);

        // details: split windscreen, wipers, grille, sliding-window rails and sills, mud flaps, rear ladder
        var details = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(0f, 2.16f, 5.285f), new Vector3(0.07f, 1.12f, 0.03f)),          // centre pillar of the windscreen
            (new Vector3(0f, 1.47f, 5.255f), new Vector3(1.9f, 0.26f, 0.03f)),           // grille
            (new Vector3(0f, 1.62f, 5.258f), new Vector3(2.44f, 0.05f, 0.03f)),          // windscreen bottom seal
        };
        foreach (float sgn in new[] { -1f, 1f })
        {
            details.Add((new Vector3(sgn * 1.268f, 2.33f, -0.2f), new Vector3(0.02f, 0.035f, 9.6f)));   // sliding-window rail
            details.Add((new Vector3(sgn * 1.268f, 1.87f, -0.2f), new Vector3(0.03f, 0.05f, 9.6f)));    // sill
            details.Add((new Vector3(sgn * 1.1f, 0.55f, -3.62f), new Vector3(0.32f, 0.42f, 0.02f)));    // mud flaps
            details.Add((new Vector3(sgn * 1.0f, 0.55f, 2.68f), new Vector3(0.32f, 0.4f, 0.02f)));
        }
        foreach (float x in new[] { 0.62f, 0.98f }) details.Add((new Vector3(x, 1.95f, -5.30f), new Vector3(0.04f, 2.0f, 0.04f)));   // ladder rails
        for (float y = 1.1f; y < 2.95f; y += 0.3f) details.Add((new Vector3(0.8f, y, -5.30f), new Vector3(0.36f, 0.03f, 0.03f)));  // rungs
        details.Add((new Vector3(0f, 2.31f, -5.27f), new Vector3(1.9f, 0.8f, 0.02f)));                                         // rear window frame
        Combined(body, "Details", trim, details);
        var rearGlass = new System.Collections.Generic.List<(Vector3, Vector3)> { (new Vector3(0f, 2.31f, -5.29f), new Vector3(1.7f, 0.65f, 0.02f)) };
        Combined(body, "RearWindow", glass, rearGlass);

        // roof luggage carrier (ordinary buses; GameSession shows it for Lalpari and Hirkani)
        var carrier = new System.Collections.Generic.List<(Vector3, Vector3)>();
        foreach (float sgn in new[] { -1f, 1f }) carrier.Add((new Vector3(sgn * 1.05f, 3.33f, -1.6f), new Vector3(0.04f, 0.04f, 5.6f)));
        foreach (float z in new[] { -4.4f, 1.2f }) carrier.Add((new Vector3(0f, 3.33f, z), new Vector3(2.1f, 0.04f, 0.04f)));
        for (float z = -4.2f; z < 1.2f; z += 0.9f) foreach (float sgn in new[] { -1f, 1f }) carrier.Add((new Vector3(sgn * 1.05f, 3.23f, z), new Vector3(0.04f, 0.2f, 0.04f)));
        Combined(root.transform, "RoofCarrier", trim, carrier);

        // tube lights along the ceiling (glow at night: DayNight switches the Bus_CabinLight material)
        var cabinLight = Mat("Bus_CabinLight", new Color(0.95f, 0.97f, 1f), 0.4f);
        cabinLight.EnableKeyword("_EMISSION"); cabinLight.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(cabinLight);
        var tubes = new System.Collections.Generic.List<(Vector3, Vector3)>();
        for (float z = -4.2f; z < 3.0f; z += 1.8f) foreach (float x in new[] { -0.55f, 0.55f }) tubes.Add((new Vector3(x, 2.74f, z), new Vector3(0.06f, 0.035f, 1.1f)));
        Combined(body, "CabinLights", cabinLight, tubes);

        // front: destination board above the windscreen, bumpers, number plate, headlights, mirrors
        Part(PrimitiveType.Cube, "DestBoard", body, new Vector3(0f, 2.93f, 5.27f), new Vector3(1.9f, 0.26f, 0.06f), led);
        var dest = RoadBuilder.MakeText(body, "WARDHA", 0.17f, new Color(1f, 0.55f, 0.05f), new Vector3(0f, 2.93f, 5.305f));
        dest.name = "DestText";
        dest.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);          // readable from in front of the bus
        // Marathi LED destination (texture chosen at run time by DestBoard.Apply)
        var ledMat = Mat("Bus_DestLED", Color.white, 0.6f, 0f, AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Resources/DestBoards/WARDHA.png"));
        ledMat.EnableKeyword("_EMISSION");
        ledMat.SetTexture("_EmissionMap", ledMat.GetTexture("_BaseMap"));
        ledMat.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.6f) * 1.3f);
        EditorUtility.SetDirty(ledMat);
        var ledQuad = Part(PrimitiveType.Quad, "DestQuad", body, new Vector3(0f, 2.93f, 5.302f), new Vector3(1.8f, 0.24f, 1f), ledMat);
        ledQuad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);       // quads face -z: turn to face forward
        dest.GetComponent<MeshRenderer>().enabled = false;
        Part(PrimitiveType.Cube, "BumperFront", body, new Vector3(0f, 0.72f, 5.33f), new Vector3(2.54f, 0.32f, 0.18f), trim);
        Part(PrimitiveType.Cube, "BumperRear", body, new Vector3(0f, 0.72f, -5.33f), new Vector3(2.54f, 0.32f, 0.18f), trim);
        Part(PrimitiveType.Cube, "NumberPlate", body, new Vector3(0f, 0.72f, 5.43f), new Vector3(0.62f, 0.16f, 0.02f), plate);
        var num = RoadBuilder.MakeText(body, "MH 31 ST 7788", 0.075f, Color.black, new Vector3(0f, 0.72f, 5.445f));
        num.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (float x in new[] { -0.85f, 0.85f })
            Part(PrimitiveType.Sphere, "Headlight", body, new Vector3(x, 1.0f, 5.27f), new Vector3(0.28f, 0.28f, 0.1f), white);
        foreach (float x in new[] { -1.0f, 1.0f })
            Part(PrimitiveType.Cube, "TailLight", body, new Vector3(x, 1.05f, -5.27f), new Vector3(0.3f, 0.25f, 0.06f), tail);
        // outside rear-view mirrors: a bent arm from the front corner, a tall housing, the glass facing back (BusMirrors shows the view)
        var mirrorGlass = new Renderer[2];
        var mirrorMat = Mat("Bus_MirrorGlass", new Color(0.55f, 0.6f, 0.65f), 0.9f, 0.4f);
        foreach (float sgn in new[] { -1f, 1f })
        {
            Part(PrimitiveType.Cube, "MirrorArm", body, new Vector3(sgn * 1.47f, 2.86f, 5.12f), new Vector3(0.48f, 0.05f, 0.05f), trim);
            Part(PrimitiveType.Cube, "MirrorArmDrop", body, new Vector3(sgn * 1.70f, 2.74f, 5.12f), new Vector3(0.05f, 0.26f, 0.05f), trim);
            Part(PrimitiveType.Cube, "MirrorArmLow", body, new Vector3(sgn * 1.47f, 1.98f, 5.12f), new Vector3(0.48f, 0.04f, 0.04f), trim);
            Part(PrimitiveType.Cube, "MirrorHousing", body, new Vector3(sgn * 1.72f, 2.33f, 5.13f), new Vector3(0.09f, 0.66f, 0.30f), trim).transform.localRotation = Quaternion.Euler(0f, sgn * 12f, 0f);
            var glassQ = Part(PrimitiveType.Quad, sgn < 0 ? "MirrorGlass_L" : "MirrorGlass_R", body, new Vector3(sgn * 1.72f, 2.33f, 4.975f), new Vector3(0.26f, 0.6f, 1f), mirrorMat);
            glassQ.transform.localRotation = Quaternion.Euler(0f, sgn * 12f, 0f);
            mirrorGlass[sgn < 0 ? 0 : 1] = glassQ.GetComponent<Renderer>();
            foreach (float z in new[] { 3.3f, -3.0f })
                Part(PrimitiveType.Cube, "WheelArch", body, new Vector3(sgn * 1.264f, 1.05f, z), new Vector3(0.03f, 0.42f, 1.3f), trim);
        }
        // wiper arms parked along the bottom of the split windscreen; BusWipers swings them
        var wiperPivots = new Transform[2];
        int wpi = 0;
        foreach (float px in new[] { -0.62f, 0.52f })
        {
            var pivot = new GameObject("WiperPivot").transform;
            pivot.SetParent(body, false);
            pivot.localPosition = new Vector3(px, 1.68f, 5.31f);
            Part(PrimitiveType.Cube, "WiperArm", pivot, new Vector3(0.45f, 0f, 0f), new Vector3(0.9f, 0.025f, 0.02f), trim);
            Part(PrimitiveType.Cube, "WiperBlade", pivot, new Vector3(0.55f, 0f, 0.012f), new Vector3(0.95f, 0.035f, 0.02f), trim);
            wiperPivots[wpi++] = pivot;
        }
        // rain drops on the inside face of the windscreen (a texture BusWipers draws and clears)
        var clearTex = MakeTexture("clear_4x4", 4, 4, (x, y) => new Color(1f, 1f, 1f, 0f));
        var rainMat = MakeTransparent(Mat("Bus_RainOnGlass", Color.white, 0.95f, 0f, clearTex), 1f);
        var rainGlass = Part(PrimitiveType.Quad, "RainOnGlass", body, new Vector3(0f, 2.16f, 5.245f), new Vector3(2.3f, 1.1f, 1f), rainMat);
        rainGlass.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var ac = Part(PrimitiveType.Cube, "AcUnit", root.transform, new Vector3(0f, 3.27f, 0.6f), new Vector3(1.7f, 0.3f, 2.8f), acGrey);
        ac.SetActive(false);                                                   // GameSession turns it on for AC buses

        // cockpit, kept low so the driver sees the road: dashboard top at 1.79 m, eye at 2.40 m
        var dash = new System.Collections.Generic.List<(Vector3, Vector3)>
        {
            (new Vector3(0f, 1.70f, 4.98f), new Vector3(2.3f, 0.18f, 0.5f)),               // dashboard
            (new Vector3(0.55f, 1.84f, 4.84f), new Vector3(0.6f, 0.1f, 0.2f)),             // instrument hood
            (new Vector3(0.55f, 1.62f, 4.55f), new Vector3(0.36f, 0.5f, 0.3f)),            // steering column housing
            (new Vector3(0.05f, 1.35f, 4.35f), new Vector3(0.22f, 0.7f, 0.5f)),            // engine cover / gear console beside the driver
        };
        Combined(body, "Dashboard", trim, dash);
        SteeringWheel(body, trim, new Vector3(0.55f, 1.97f, 4.62f), 0.24f, -35f);

        // Instruments glow faintly (seen in the driver view at night)
        Part(PrimitiveType.Cube, "Gauges", body, new Vector3(0.55f, 1.80f, 4.735f), new Vector3(0.5f, 0.12f, 0.01f), led);

        // Indicator lamps (front and rear corners)
        var leftLamps = new System.Collections.Generic.List<Renderer>();
        var rightLamps = new System.Collections.Generic.List<Renderer>();
        foreach (float z in new[] { 5.27f, -5.27f })
        {
            leftLamps.Add(Part(PrimitiveType.Cube, "Ind_L", body, new Vector3(-1.1f, 1.0f, z), new Vector3(0.25f, 0.15f, 0.06f), lampOff).GetComponent<Renderer>());
            rightLamps.Add(Part(PrimitiveType.Cube, "Ind_R", body, new Vector3(1.1f, 1.0f, z), new Vector3(0.25f, 0.15f, 0.06f), lampOff).GetComponent<Renderer>());
        }

        // Entry door: front-left (India drives on the left; hinge at the front edge)
        var doorPivot = new GameObject("Door_Front").transform;
        doorPivot.SetParent(root.transform, false);
        doorPivot.localPosition = new Vector3(-1.27f, 0f, 4.4f);
        Part(PrimitiveType.Cube, "DoorPanel", doorPivot, new Vector3(0f, 1.6f, -0.6f), new Vector3(0.06f, 2.0f, 1.2f), yellow);

        // Wheels: 2 front steering, 4 rear driven (dual tyres)
        var colliders = new GameObject("WheelColliders").transform;
        colliders.SetParent(root.transform, false);
        var wheels = new System.Collections.Generic.List<BusController.BusWheel>();
        void AddWheel(string n, float x, float z, bool steer, bool drive)
        {
            var wc = new GameObject("WC_" + n).AddComponent<WheelCollider>();
            wc.transform.SetParent(colliders, false);
            wc.transform.localPosition = new Vector3(x, 0.62f, z);
            wc.radius = 0.5f;

            var vis = new GameObject("Wheel_" + n).transform; // pivot follows the collider pose
            vis.SetParent(root.transform, false);
            var tyreMesh = Part(PrimitiveType.Cylinder, "Tyre", vis, Vector3.zero, new Vector3(1.0f, 0.15f, 1.0f), tyre);
            tyreMesh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Part(PrimitiveType.Cylinder, "Rim", vis, Vector3.zero, new Vector3(0.72f, 0.155f, 0.72f), rim).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Part(PrimitiveType.Cylinder, "Hub", vis, Vector3.zero, new Vector3(0.32f, 0.17f, 0.32f), yellow).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            wheels.Add(new BusController.BusWheel
            {
                collider = wc, visual = vis, steer = steer, drive = drive,
                handbrake = !steer
            });
        }
        AddWheel("FL", -1.05f, 3.3f, true, false);
        AddWheel("FR", 1.05f, 3.3f, true, false);
        AddWheel("RL_out", -1.1f, -3.0f, false, true);
        AddWheel("RL_in", -0.78f, -3.0f, false, true);
        AddWheel("RR_in", 0.78f, -3.0f, false, true);
        AddWheel("RR_out", 1.1f, -3.0f, false, true);

        // Camera anchors: driver seat (right side) and left-side mirror view
        var cp = new GameObject("CockpitAnchor").transform;
        cp.SetParent(root.transform, false);
        cp.localPosition = new Vector3(0.55f, 2.40f, 4.22f);
        cp.localRotation = Quaternion.Euler(5f, 0f, 0f);
        var sd = new GameObject("SideAnchor").transform;
        sd.SetParent(root.transform, false);
        sd.localPosition = new Vector3(-1.62f, 2.3f, 4.75f);
        sd.localRotation = Quaternion.Euler(8f, 180f - 8f, 0f); // looking back along the left side

        // Systems
        var input = root.AddComponent<BusInput>();
        var ctrl = root.AddComponent<BusController>();
        ctrl.wheels = wheels.ToArray();
        var doors = root.AddComponent<BusDoors>();
        doors.input = input;
        doors.doors = new[] { doorPivot };
        var ind = root.AddComponent<BusIndicators>();
        ind.input = input;
        ind.leftLamps = leftLamps.ToArray();
        ind.rightLamps = rightLamps.ToArray();
        var audio = root.AddComponent<BusAudio>();
        audio.bus = ctrl;
        audio.input = input;
        var mirrors = root.AddComponent<BusMirrors>();
        mirrors.leftGlass = mirrorGlass[0]; mirrors.rightGlass = mirrorGlass[1];
        var wipers = root.AddComponent<BusWipers>();
        wipers.pivots = wiperPivots;
        wipers.glass = rainGlass.GetComponent<Renderer>();

        cockpit = cp;
        side = sd;
        return root;
    }
}
