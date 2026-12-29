using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Day 3: modular bus stand kit + one-click builders.
/// Opens the Day 2 road scene and adds: Nagpur (Ganeshpeth) stand behind the road start, Wardha stand
/// beyond the road end, a roadside village stop halfway, and stop zones at every bay.
/// Saves as Day3_Stands.unity. Names, titles and destinations are plain strings near the top: change and rebuild.
/// </summary>
public static class StandBuilder
{
    const string Day2Scene = "Assets/_Game/Scenes/Day2_NagpurWardha.unity";
    const string Day3Scene = "Assets/_Game/Scenes/Day3_Stands.unity";

    // ---- kit dimensions (stand-local: +z = driving direction, left of the bus = -x) ----
    const float BayX = -4.8f, BayW = 3.6f, BayL = 14f, BayStep = 15f;
    const float PadLeft = -28f, PadRight = 18f;

    class Spec
    {
        public string name, title, stopId, display;
        public int dir;                 // -1: stand lies behind the road start, +1: beyond the road end
        public string[] destinations;
        public bool required;
        public int order;
        public int population;          // city size weight for waiting passengers
        public int theme;               // colour scheme of the waiting hall
    }

    [MenuItem("ST Bus Sim/5. Build Day 3 Stands (Nagpur, Wardha, village stop)")]
    static void Build()
    {
        if (!File.Exists(Day2Scene)) { Debug.LogError("Build the Day 2 road first (menu 4)."); return; }
        var scene = EditorSceneManager.OpenScene(Day2Scene, OpenSceneMode.Single);
        if (!AddStands(RouteSpecs.NagpurWardha)) return;
        EditorSceneManager.SaveScene(scene, Day3Scene);
        Day1Setup.AddSceneToBuild(Day3Scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Day 3 ready: " + Day3Scene + ". Drive out of Nagpur, stop at the village if you like, park in a Wardha bay with the door open (F).");
    }

    /// <summary>Adds both stands, the village stops and all stop zones to the open scene, and puts the bus in the first stand.</summary>
    internal static bool AddStands(RouteSpec spec)
    {
        var road = Object.FindAnyObjectByType<RoadPath>();
        if (road == null || RoadBuilder.Streamer == null) { Debug.LogError("The scene has no road. Build the road first."); return false; }
        var m = new SMats();
        ParkFor = spec.toCity.ToUpperInvariant();
        ArriveFrom = spec.fromCity.ToUpperInvariant();
        parkedBody = null;
        var holder = new GameObject("Stands").transform;
        int lastOrder = spec.villages.Length + 1;

        var first = BuildStand(holder, road, m, new Spec
        {
            name = "Stand_" + spec.fromCity, title = spec.from.title, stopId = spec.from.stopId,
            display = spec.from.display, dir = -1, required = false, order = 0, population = spec.from.population, theme = spec.from.theme,
            destinations = spec.from.destinations,
        }, out var firstBays, out var firstRect);
        var last = BuildStand(holder, road, m, new Spec
        {
            name = "Stand_" + spec.toCity, title = spec.to.title, stopId = spec.to.stopId,
            display = spec.to.display, dir = +1, required = true, order = lastOrder, population = spec.to.population, theme = spec.to.theme,
            destinations = spec.to.destinations,
        }, out _, out var lastRect);

        // the ground under the stands and stops is made flat by the world streamer (and kept free of trees)
        RoadBuilder.AddFlat(first, firstRect, first.position.y - 0.3f, 0f, 25f);
        RoadBuilder.AddFlat(last, lastRect, last.position.y - 0.3f, 0f, 25f);
        RoadBuilder.AddClear(first.position, first.eulerAngles.y, Grow(firstRect, 4f));
        RoadBuilder.AddClear(last.position, last.eulerAngles.y, Grow(lastRect, 4f));

        var villagesSorted = spec.villages.OrderBy(v => v.z).ToArray();
        for (int i = 0; i < villagesSorted.Length; i++)
        {
            var village = BuildVillageStop(holder, road, m, villagesSorted[i], i + 1, out var villageRect, out float slope);
            RoadBuilder.AddFlat(village, villageRect, village.position.y - 0.3f, slope, 14f);
            RoadBuilder.AddClear(village.position, village.eulerAngles.y, Grow(villageRect, 3f));
        }

        // Put the bus in the first stand's bay 2, facing the exit
        var bus = GameObject.Find("Bus_Lalpari_Placeholder");
        if (bus != null)
        {
            // park in the bay whose board says where this route goes
            int bayIdx = System.Array.IndexOf(spec.from.destinations, spec.toCity.ToUpperInvariant());
            if (bayIdx < 0) bayIdx = Mathf.Min(1, firstBays.Length - 1);
            var bay = firstBays[bayIdx];
            bus.transform.SetPositionAndRotation(bay.position + Vector3.down * 0.9f, bay.rotation);   // nose-in at the platform: reverse out to leave
            var rb = bus.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (Object.FindAnyObjectByType<StopHud>() == null) new GameObject("StopHud").AddComponent<StopHud>();
        return true;
    }

    // ------------------------------------------------------------------ materials

    class SMats
    {
        public Material red, yellow, cream, grey, dark, glass, white, green, wood, lamp, wall, hallB, hallC, roofGreen, roofBlue;

        public Material shedRoof;
        public Material Hall(int theme) => theme == 1 ? hallB : theme == 2 ? hallC : cream;
        public Material Roof(int theme) => theme == 1 ? roofGreen : theme == 2 ? roofBlue : red;

        public SMats()
        {
            red = Day1Setup.Mat("Stand_Red", new Color(0.70f, 0.10f, 0.08f), 0.3f);
            yellow = Day1Setup.Mat("Stand_Yellow", new Color(0.95f, 0.75f, 0.1f), 0.3f);
            cream = Day1Setup.Mat("Stand_Cream", new Color(0.86f, 0.82f, 0.70f), 0.1f);
            wall = Day1Setup.Mat("Stand_Wall", new Color(0.80f, 0.76f, 0.64f), 0.05f);
            grey = Day1Setup.Mat("Stand_Grey", new Color(0.55f, 0.55f, 0.55f), 0.1f);
            dark = Day1Setup.Mat("Stand_Dark", new Color(0.22f, 0.22f, 0.24f), 0.2f, 0.3f);
            glass = Day1Setup.Mat("Stand_Glass", new Color(0.10f, 0.20f, 0.26f), 0.9f, 0.2f);
            white = Day1Setup.Mat("Stand_White", new Color(0.93f, 0.93f, 0.90f), 0.2f);
            green = Day1Setup.Mat("Stand_Green", new Color(0.02f, 0.38f, 0.18f), 0.3f);
            wood = Day1Setup.Mat("Stand_Wood", new Color(0.40f, 0.26f, 0.14f), 0.2f);
            hallB = Day1Setup.Mat("Stand_HallYellow", new Color(0.93f, 0.86f, 0.55f), 0.1f);
            hallC = Day1Setup.Mat("Stand_HallGrey", new Color(0.72f, 0.76f, 0.80f), 0.1f);
            roofGreen = Day1Setup.Mat("Stand_RoofGreen", new Color(0.08f, 0.40f, 0.20f), 0.3f);
            roofBlue = Day1Setup.Mat("Stand_RoofBlue", new Color(0.12f, 0.27f, 0.55f), 0.3f);
            var iron = RoadBuilder.FindPolyHaven("corrugated");
            shedRoof = iron != null ? RoadBuilder.WithNormal(Day1Setup.Mat("Stand_ShedRoof", new Color(0.75f, 0.75f, 0.78f), 0.3f, 0.4f, iron, new Vector2(4f, 12f)), iron) : dark;
            lamp = Day1Setup.Mat("Stand_Lamp", new Color(1f, 0.92f, 0.65f), 0.3f);
            lamp.EnableKeyword("_EMISSION");
            lamp.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.5f) * 1.6f);
            EditorUtility.SetDirty(lamp);
        }

        public Material Pad(string name, float lenZ)
        {
            var real = RoadBuilder.PH("brushed_concrete") ?? RoadBuilder.FindPolyHaven("concrete");
            if (real != null) return RoadBuilder.WithNormal(Day1Setup.Mat(name, Color.white, 0.1f, 0f, real, new Vector2((PadRight - PadLeft) / 5f, lenZ / 5f)), real, 0.6f);
            var tex = Day1Setup.MakeTexture("stand_concrete", 128, 128, (x, y) =>
            {
                float n = Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.08f + Random.value * 0.02f;
                bool joint = x % 64 < 1 || y % 64 < 1;
                float g = (joint ? 0.40f : 0.58f) + n;
                return new Color(g, g, g * 0.97f);
            });
            return Day1Setup.Mat(name, Color.white, 0.05f, 0f, tex, new Vector2((PadRight - PadLeft) / 6f, lenZ / 6f));
        }
    }

    // ------------------------------------------------------------------ kit helpers

    static GameObject Box(Transform p, string n, Vector3 centre, Vector3 size, Material mat, bool collider = true)
        => Day1Setup.Part(PrimitiveType.Cube, n, p, centre, size, mat, collider);

    /// <summary>Text readable by someone looking along `viewDir` (the way the viewer faces).</summary>
    static void Label(Transform p, string text, float letterHeight, Color colour, Vector3 localPos, float yaw, float pitch = 0f)
    {
        var tm = RoadBuilder.MakeText(p, text, letterHeight, colour, localPos);
        tm.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    /// <summary>A board with a texture from Assets/_Game/Art/Signs (Marathi and English), readable from local -z after the yaw.</summary>
    static bool TexturedBoard(Transform p, string texture, Vector3 localPos, float w, float h, float yaw)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Signs/" + texture + ".png");
        if (tex == null) return false;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.name = "Board_" + texture;
        q.transform.SetParent(p, false);
        q.transform.localPosition = localPos;
        q.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        q.transform.localScale = new Vector3(w, h, 1f);
        q.GetComponent<Renderer>().sharedMaterial = TownBuilder.SignMaterial(texture, tex);
        return true;
    }

    // ------------------------------------------------------------------ stands

    /// <summary>
    /// A bus stand like the MSRTC ones: a long platform with a shed and the waiting hall behind it, and nose-in bays
    /// side by side along the platform. Buses drive in, park facing the platform and reverse out to leave. The bays
    /// that are not yours hold parked buses of every type with their Marathi destination boards.
    /// d = -1: the stand lies behind the road start (you leave from it); +1: beyond the road end (you arrive).
    /// </summary>
    static Transform BuildStand(Transform parent, RoadPath road, SMats m, Spec s, out Transform[] bayZones, out Rect rect)
    {
        int last = road.points.Length - 1;
        Vector3 origin = s.dir < 0 ? road.points[0] : road.points[last];
        Vector3 t = s.dir < 0 ? road.points[3] - road.points[0] : road.points[last] - road.points[last - 3];
        t.y = 0f;
        var root = new GameObject(s.name).transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(origin, Quaternion.LookRotation(t));

        int d = s.dir;
        int n = Mathf.Max(s.destinations.Length, 8);
        const float BayWidth = 5.4f, PlatformEdge = 57f, Depth = 76f;
        float halfW = Mathf.Max(38f, n * BayWidth * 0.5f + 6f);
        rect = new Rect(-halfW, d < 0 ? -Depth : 0f, halfW * 2f, Depth);
        float faceYaw = d < 0 ? 180f : 0f;                       // boards on the platform face the pad (the gate side)
        Vector3 Z(float x, float y, float z) => new Vector3(x, y, d * z);

        Box(root, "Pad", Z(0f, -0.15f, Depth * 0.5f), new Vector3(halfW * 2f, 0.3f, Depth), m.Pad("Stand_Pad_" + s.stopId, Depth));

        // platform, shed, waiting hall
        Box(root, "Platform", Z(0f, 0.15f, PlatformEdge + 3f), new Vector3(n * BayWidth + 6f, 0.3f, 6f), m.grey);
        Box(root, "PlatformEdge", Z(0f, 0.16f, PlatformEdge + 0.1f), new Vector3(n * BayWidth + 6f, 0.32f, 0.2f), m.yellow, false);
        Box(root, "ShedRoof", Z(0f, 4.2f, PlatformEdge + 3f), new Vector3(n * BayWidth + 8f, 0.2f, 9f), m.shedRoof, false);
        Box(root, "ShedFascia", Z(0f, 4.05f, PlatformEdge - 1.45f), new Vector3(n * BayWidth + 8f, 0.45f, 0.08f), m.yellow, false);
        for (float x = -n * BayWidth * 0.5f; x <= n * BayWidth * 0.5f + 0.1f; x += BayWidth * 2f)
            Day1Setup.Part(PrimitiveType.Cylinder, "ShedPost", root, Z(x, 2.15f, PlatformEdge + 5.4f), new Vector3(0.25f, 2.0f, 0.25f), m.dark);
        for (float x = -n * BayWidth * 0.5f + 3f; x < n * BayWidth * 0.5f; x += 8f)
            Box(root, "Bench", Z(x, 0.55f, PlatformEdge + 5f), new Vector3(2.2f, 0.5f, 0.6f), m.wood);
        float hallW = n * BayWidth + 6f;
        Box(root, "WaitingHall", Z(0f, 2.6f, PlatformEdge + 11.5f), new Vector3(hallW, 5.2f, 9f), m.Hall(s.theme));
        Box(root, "HallRoof", Z(0f, 5.35f, PlatformEdge + 11.5f), new Vector3(hallW + 1f, 0.3f, 9.8f), m.Roof(s.theme), false);
        for (float x = -hallW * 0.5f + 3f; x < hallW * 0.5f - 2f; x += 4.5f)
            Box(root, "HallWindow", Z(x, 2.1f, PlatformEdge + 6.97f), new Vector3(2.2f, 1.3f, 0.08f), m.glass, false);
        Box(root, "HallDoor", Z(0f, 1.3f, PlatformEdge + 6.97f), new Vector3(2.4f, 2.6f, 0.1f), m.dark, false);
        if (!TexturedBoard(root, "stand_" + s.stopId, Z(0f, 4.35f, PlatformEdge + 6.9f), 11f, 1.6f, faceYaw))
            Label(root, s.title, 0.8f, Color.white, Z(0f, 4.35f, PlatformEdge + 6.9f), faceYaw);

        // bays: lines, number, the destination board on the shed, the stop zone and where people wait
        bayZones = new Transform[s.destinations.Length];
        var stops = new List<BusStop>();
        // which bays already have a bus parked in them (never yours; at the arrival stand a few stay free for you)
        string mine = s.dir < 0 ? ParkFor : ArriveFrom;
        var parked = new bool[n];
        for (int i = 0; i < n; i++)
        {
            string dd = i < s.destinations.Length ? s.destinations[i] : null;
            parked[i] = !(dd != null && dd == mine) && Random.value < (s.dir < 0 ? 0.8f : 0.6f);
        }
        // two of the parked buses come and go (StandTraffic): their bays are never offered to you
        var moving = new List<int>();
        for (int i = n - 1; i >= 0 && moving.Count < 2; i -= 2) if (parked[i]) moving.Add(i);
        var exitPoint = new GameObject("ExitPoint").transform;
        exitPoint.SetParent(root, false);
        exitPoint.localPosition = Z(0f, 0f, PlatformEdge + 7.5f);
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) * 0.5f) * BayWidth;
            foreach (float sx in new[] { x - BayWidth * 0.5f, x + BayWidth * 0.5f })
                Box(root, "BayLine", Z(sx, 0.015f, PlatformEdge - 7f), new Vector3(0.12f, 0.03f, 13f), m.white, false);
            Label(root, (i + 1).ToString(), 1.1f, Color.white, Z(x, 0.05f, PlatformEdge - 12.5f), faceYaw, 90f);
            string dest = i < s.destinations.Length ? s.destinations[i] : null;
            Box(root, "DestBoard", Z(x, 3.35f, PlatformEdge - 1.3f), new Vector3(3.6f, 0.95f, 0.08f), m.green, false);
            Label(root, (i + 1).ToString(), 0.6f, Color.white, Z(x - 1.35f, 3.35f, PlatformEdge - 1.36f), faceYaw);
            if (dest != null) TexturedBoard(root, "plate_" + dest, Z(x + 0.3f, 3.35f, PlatformEdge - 1.36f), 2.4f, 0.92f, faceYaw);
            if (dest == null || (parked[i] && s.dir > 0) || moving.Contains(i)) continue;   // you can only park in a free bay

            var zone = new GameObject($"StopZone_Bay{i + 1}");
            zone.transform.SetParent(root, false);
            zone.transform.localPosition = Z(x, 1.5f, PlatformEdge - 5.6f);
            zone.transform.localRotation = Quaternion.Euler(0f, d < 0 ? 180f : 0f, 0f);       // the bus faces the platform
            var box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(3.4f, 3f, 12.5f);
            var stop = zone.AddComponent<BusStop>();
            stop.stopId = s.stopId; stop.displayName = s.display; stop.bayLabel = "Bay " + (i + 1);
            stop.required = s.required; stop.order = s.order; stop.population = s.population;
            stop.maxAngle = 30f;
            var waits = new List<Transform>();
            foreach (float dx in new[] { -1.4f, 0f, 1.4f })
            {
                var w = new GameObject("WaitPoint").transform;
                w.SetParent(root, false);
                w.localPosition = Z(x + dx, 0.3f, PlatformEdge + 2.2f);
                waits.Add(w);
            }
            stop.waitPoints = waits.ToArray();
            stop.exitPoint = exitPoint;
            stops.Add(stop);
            bayZones[i] = zone.transform;
        }

        // other buses parked in the bays (not the one you leave from or the one you should arrive at)
        var movers = new List<Transform>(); var moverX = new List<float>();
        for (int i = 0; i < n; i++)
        {
            string dest = i < s.destinations.Length ? s.destinations[i] : null;
            if (!parked[i]) continue;
            float x = (i - (n - 1) * 0.5f) * BayWidth;
            var pb = ParkedBus(root, Z(x, 0f, PlatformEdge - 5.6f), Quaternion.Euler(0f, d < 0 ? 180f : 0f, 0f), dest ?? s.destinations[Random.Range(0, s.destinations.Length)], m);
            if (moving.Contains(i) && pb != null)
            {
                foreach (var ct in pb.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(ct.gameObject, 0);
                pb.name = "StandBus_Bay" + (i + 1);
                var sp = pb.GetComponent<SeatedPeople>();
                if (sp != null) sp.layout = sp.layout.StartsWith("leyland1") ? "leyland1_moving" : sp.layout == "Coach_bay" ? "Coach" : sp.layout == "Sleeper" ? "Sleeper" : "parked_moving";   // these come and go: always a driver
                movers.Add(pb.transform); moverX.Add(x);
            }
        }
        if (movers.Count > 0)
        {
            var st = root.gameObject.AddComponent<StandTraffic>();
            st.buses = movers.ToArray(); st.bayX = moverX.ToArray(); st.dir = d; st.platformEdge = PlatformEdge; st.gateZ = 4f; st.halfWidth = halfW;
        }

        // enquiry and canteen at the sides, entrance gate with the stand name, compound wall, lamps
        Box(root, "Enquiry", Z(-halfW + 4f, 1.6f, 14f), new Vector3(5f, 3.2f, 6f), m.yellow);
        Label(root, "ENQUIRY", 0.45f, Color.black, Z(-halfW + 6.55f, 2.7f, 14f), -90f);
        Box(root, "Canteen", Z(halfW - 5f, 1.6f, 24f), new Vector3(7f, 3.2f, 12f), m.cream);
        Box(root, "CanteenAwning", Z(halfW - 9.1f, 3.3f, 24f), new Vector3(2.4f, 0.12f, 12f), m.red, false);
        Label(root, "CANTEEN", 0.5f, Color.black, Z(halfW - 8.56f, 2.5f, 24f), 90f);
        float gz = 4f;
        foreach (float gx in new[] { -10.5f, 9.5f })
        {
            Box(root, "GatePillar", Z(gx, 2.75f, gz), new Vector3(1.2f, 5.5f, 1.2f), m.cream);
            Box(root, "GateCap", Z(gx, 5.6f, gz), new Vector3(1.5f, 0.3f, 1.5f), m.red, false);
        }
        Box(root, "GateBeam", Z(-0.5f, 5.0f, gz), new Vector3(21f, 1.4f, 0.7f), m.red, false);
        TexturedBoard(root, "stand_" + s.stopId, Z(-0.5f, 5.0f, gz - 0.37f), 9.4f, 1.37f, d < 0 ? 180f : 0f);
        TexturedBoard(root, "stand_" + s.stopId, Z(-0.5f, 5.0f, gz + 0.37f), 9.4f, 1.37f, d < 0 ? 0f : 180f);
        Box(root, "WallLeft", Z(-halfW, 1.1f, Depth * 0.5f), new Vector3(0.4f, 2.2f, Depth), m.wall);
        Box(root, "WallRight", Z(halfW, 1.1f, Depth * 0.5f), new Vector3(0.4f, 2.2f, Depth), m.wall);
        Box(root, "WallFar", Z(0f, 1.1f, Depth), new Vector3(halfW * 2f, 2.2f, 0.4f), m.wall);
        Box(root, "WallNearLeft", Z((-halfW - 10.5f) * 0.5f, 1.1f, 0.4f), new Vector3(halfW - 10.5f, 2.2f, 0.4f), m.wall);
        Box(root, "WallNearRight", Z((9.5f + halfW) * 0.5f, 1.1f, 0.4f), new Vector3(halfW - 9.5f, 2.2f, 0.4f), m.wall);
        for (float z = 10f; z < PlatformEdge - 10f; z += 14f)
            foreach (float lx in new[] { -halfW + 1.5f, halfW - 1.5f })
            {
                Day1Setup.Part(PrimitiveType.Cylinder, "LampPole", root, Z(lx, 3f, z), new Vector3(0.16f, 3f, 0.16f), m.dark);
                Box(root, "LampHead", Z(lx - Mathf.Sign(lx) * 0.5f, 6.05f, z), new Vector3(0.9f, 0.15f, 0.4f), m.lamp, false);
            }
        return root;
    }

    /// <summary>The destination of the bus you drive from / to this stand (set by AddStands).</summary>
    static string ParkFor, ArriveFrom;

    static readonly (string id, Color body, Color accent)[] Liveries =
    {
        ("lalpari", new Color(0.86f, 0.19f, 0.09f), new Color(0.97f, 0.76f, 0.10f)),
        ("hirkani", new Color(0.96f, 0.96f, 0.97f), new Color(0.78f, 0.3f, 0.72f)),
        ("shivshahi", new Color(0.95f, 0.95f, 0.94f), new Color(0.86f, 0.24f, 0.1f)),
        ("shivneri", new Color(0.58f, 0.84f, 0.93f), new Color(0.96f, 0.97f, 0.98f)),
        ("shivai", new Color(0.95f, 0.95f, 0.95f), new Color(0.36f, 0.86f, 0.28f)),
        ("lalpari2", new Color(0.62f, 0.08f, 0.07f), new Color(0.95f, 0.75f, 0.10f)),
        ("shayanyaan", new Color(0.8f, 0.92f, 0.95f), new Color(0.78f, 0.3f, 0.72f)),
    };
    static Mesh coachMesh, sleeperMesh;

    /// <summary>
    /// The AC services in the bays as what they are: Shivneri, Shivshahi and Shivai as AC coaches, Shayanyaan as a sleeper
    /// (VehicleKit shapes saved as assets, the livery in a palette texture, see-through glass, people seated: SeatedPeople).
    /// 12 m long, so they stand 0.85 m further back than the old 10.5 m body to keep their noses off the platform.
    /// </summary>
    static GameObject PremiumParked(Transform parent, Vector3 local, Quaternion rot, string dest, (string id, Color body, Color accent) lv, bool sleeper)
    {
        Directory.CreateDirectory("Assets/_Game/Models/Bus");
        // the AC seaters: the downloaded coach (Resources/Traffic/bus/ecoline, IncomingModels) with its white body in the
        // service's colour; the sleeper keeps its own shape (no sleeper model)
        var coach = sleeper ? null : AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Resources/Traffic/bus/ecoline.prefab");
        if (coach != null)
        {
            var cgo = (GameObject)PrefabUtility.InstantiatePrefab(coach, parent);
            cgo.name = "ParkedBus_coach_" + lv.id;
            cgo.transform.localPosition = local - rot * new Vector3(0f, 0f, 0.85f); cgo.transform.localRotation = rot;
            foreach (var r in cgo.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int k = 0; k < mats.Length; k++)
                {
                    var src = mats[k];
                    if (src == null || !src.HasProperty("_BaseColor")) continue;
                    var c = src.GetColor("_BaseColor");
                    if (c.r < 0.9f || c.g < 0.9f || c.b < 0.9f) continue;          // only the white body panels
                    string tkey = "eco_" + lv.id + "_" + src.name;
                    if (!parkedMats.TryGetValue(tkey, out var tinted) || tinted == null)
                    {
                        tinted = new Material(src) { name = "Parked_" + tkey };
                        tinted.SetColor("_BaseColor", lv.body);
                        AssetDatabase.CreateAsset(tinted, $"Assets/_Game/Models/Bus/Parked_{tkey}.mat");
                        parkedMats[tkey] = tinted;
                    }
                    mats[k] = tinted; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            cgo.AddComponent<SeatedPeople>().layout = "Coach_bay";
            var dtex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Resources/DestBoards/{dest}.png");
            var bc = cgo.GetComponent<BoxCollider>();
            if (dtex != null && bc != null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "Dest"; q.transform.SetParent(cgo.transform, false);
                q.transform.localPosition = new Vector3(0f, bc.center.y + bc.size.y * 0.5f - 0.38f, bc.center.z + bc.size.z * 0.5f - 0.32f);
                q.transform.localRotation = Quaternion.Euler(-8f, 180f, 0f);
                q.transform.localScale = new Vector3(1.7f, 0.22f, 1f);
                if (!parkedMats.TryGetValue("dest_" + dest, out var dm3) || dm3 == null)
                {
                    dm3 = Day1Setup.Mat("Parked_Dest_" + dest, Color.white, 0.5f, 0f, dtex);
                    dm3.EnableKeyword("_EMISSION"); dm3.SetTexture("_EmissionMap", dtex); dm3.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.6f)); EditorUtility.SetDirty(dm3);
                    parkedMats["dest_" + dest] = dm3;
                }
                q.GetComponent<Renderer>().sharedMaterial = dm3;
            }
            GameObjectUtility.SetStaticEditorFlags(cgo, StaticEditorFlags.BatchingStatic);
            return cgo;
        }
        if (coachMesh == null || !AssetDatabase.Contains(coachMesh))
        {
            coachMesh = VehicleKit.Coach(); AssetDatabase.CreateAsset(coachMesh, "Assets/_Game/Models/Bus/Parked_Coach.asset");
            sleeperMesh = VehicleKit.Sleeper(); AssetDatabase.CreateAsset(sleeperMesh, "Assets/_Game/Models/Bus/Parked_Sleeper.asset");
        }
        var mesh = sleeper ? sleeperMesh : coachMesh;
        string key = "premium_" + lv.id;
        if (!parkedMats.TryGetValue(key, out var mat) || mat == null)
        {
            var pal = VehicleKit.Palette(lv.body, lv.accent, new Color(0.3f, 0.3f, 0.3f));
            pal.name = "Palette_" + lv.id;
            AssetDatabase.CreateAsset(pal, $"Assets/_Game/Models/Bus/Palette_{lv.id}.asset");
            mat = Day1Setup.Mat("Parked_Premium_" + lv.id, Color.white, 0.6f, 0.15f, pal);
            parkedMats[key] = mat;
        }
        var go = new GameObject(sleeper ? "ParkedBus_sleeper_" + lv.id : "ParkedBus_coach_" + lv.id);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local - rot * new Vector3(0f, 0f, 0.85f);
        go.transform.localRotation = rot;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = VehicleKit.HasGlass(mesh) ? new[] { mat, ClearGlass() } : new[] { mat };
        var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 1.9f, 0f); col.size = new Vector3(2.55f, 3.5f, 12f);
        go.AddComponent<SeatedPeople>().layout = sleeper ? "Sleeper" : "Coach_bay";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Resources/DestBoards/{dest}.png");
        if (tex != null)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = "Dest"; q.transform.SetParent(go.transform, false);
            q.transform.localPosition = sleeper ? new Vector3(0f, 3.3f, 5.7f) : new Vector3(0f, 3.12f, 5.55f);
            q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            q.transform.localScale = new Vector3(1.8f, 0.2f, 1f);
            if (!parkedMats.TryGetValue("dest_" + dest, out var dm) || dm == null)
            {
                dm = Day1Setup.Mat("Parked_Dest_" + dest, Color.white, 0.5f, 0f, tex);
                dm.EnableKeyword("_EMISSION"); dm.SetTexture("_EmissionMap", tex); dm.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.6f)); EditorUtility.SetDirty(dm);
                parkedMats["dest_" + dest] = dm;
            }
            q.GetComponent<Renderer>().sharedMaterial = dm;
        }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        foreach (Transform c in go.transform) GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.BatchingStatic);
        return go;
    }
    static Mesh parkedBody, parkedAccent, parkedGlass, parkedDark, parkedCabin;
    static readonly Dictionary<string, Material> parkedMats = new Dictionary<string, Material>();

    /// <summary>A parked bus for the bays: four shared meshes (body, stripe, glass, tyres and trim) and a Marathi destination board.</summary>
    static GameObject ParkedBus(Transform parent, Vector3 local, Quaternion rot, string dest, SMats m)
    {
        if (parkedBody == null || !AssetDatabase.Contains(parkedBody))
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Mesh Make(string name, params (Vector3 p, Vector3 s)[] boxes)
            {
                var ci = new CombineInstance[boxes.Length];
                for (int k = 0; k < boxes.Length; k++) ci[k] = new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(boxes[k].p, Quaternion.identity, boxes[k].s) };
                var mesh = new Mesh { name = name };
                mesh.CombineMeshes(ci, true, true);
                Directory.CreateDirectory("Assets/_Game/Models/Bus");
                AssetDatabase.CreateAsset(mesh, $"Assets/_Game/Models/Bus/{name}.asset");
                return mesh;
            }
            parkedBody = Make("Parked_Body", (new Vector3(0f, 1.275f, 0f), new Vector3(2.5f, 1.15f, 10.5f)), (new Vector3(0f, 2.95f, 0f), new Vector3(2.5f, 0.35f, 10.5f)));
            // the saloon seen through the glass: a dark floor at the window line and rows of 2 + 2 seat backs (Occupants "parked")
            var cabin = new List<(Vector3, Vector3)> { (new Vector3(0f, 1.86f, 0f), new Vector3(2.42f, 0.02f, 10.3f)), (new Vector3(0f, 2.76f, 0f), new Vector3(2.42f, 0.02f, 10.3f)) };
            for (float z = 3.4f; z >= -4.41f; z -= 0.78f)
                foreach (float sx in new[] { -0.695f, 0.695f }) cabin.Add((new Vector3(sx, 2.0f, z - 0.27f), new Vector3(0.88f, 0.34f, 0.1f)));
            cabin.Add((new Vector3(0.75f, 2.0f, 4.25f), new Vector3(0.5f, 0.34f, 0.1f)));                     // driver's seat back
            parkedCabin = Make("Parked_Cabin", cabin.ToArray());
            parkedAccent = Make("Parked_Accent", (new Vector3(0f, 1.2f, 0f), new Vector3(2.52f, 0.22f, 10.52f)), (new Vector3(0f, 1.72f, 0f), new Vector3(2.52f, 0.06f, 10.52f)));
            parkedGlass = Make("Parked_Glass", (new Vector3(0f, 2.3f, -0.2f), new Vector3(2.52f, 0.9f, 9.6f)), (new Vector3(0f, 2.16f, 5.26f), new Vector3(2.36f, 1.12f, 0.04f)));
            parkedDark = Make("Parked_Dark",
                (new Vector3(-1.05f, 0.5f, 3.3f), new Vector3(0.32f, 1.0f, 1.0f)), (new Vector3(1.05f, 0.5f, 3.3f), new Vector3(0.32f, 1.0f, 1.0f)),
                (new Vector3(-1.0f, 0.5f, -3.0f), new Vector3(0.5f, 1.0f, 1.0f)), (new Vector3(1.0f, 0.5f, -3.0f), new Vector3(0.5f, 1.0f, 1.0f)),
                (new Vector3(0f, 0.72f, 5.33f), new Vector3(2.54f, 0.32f, 0.18f)), (new Vector3(0f, 0.72f, -5.33f), new Vector3(2.54f, 0.32f, 0.18f)),
                (new Vector3(0f, 2.93f, 5.27f), new Vector3(1.9f, 0.26f, 0.06f)));
        }
        var lv = Liveries[Random.Range(0, Liveries.Length)];
        GameObject go;
        if (lv.id == "shivshahi" || lv.id == "shivneri" || lv.id == "shivai" || lv.id == "shayanyaan" || lv.id == "hirkani")
            return PremiumParked(parent, local, rot, dest, lv, lv.id == "shayanyaan");
        // ordinary Lalpari services: the detailed bus model in MSRTC livery (Resources/Traffic/bus/leyland1, IncomingModels)
        var msrtc = lv.id.StartsWith("lalpari") ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Resources/Traffic/bus/leyland1.prefab") : null;
        if (msrtc != null)
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(msrtc, parent);
            go.name = "ParkedBus_msrtc";
            go.transform.localPosition = local; go.transform.localRotation = rot;
            go.AddComponent<SeatedPeople>().layout = "leyland1_bay";
            var dtex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Resources/DestBoards/{dest}.png");
            if (dtex != null)
            {
                var b = go.GetComponent<BoxCollider>();
                float front = b != null ? b.center.z + b.size.z * 0.5f : 5.5f, top = b != null ? b.center.y + b.size.y * 0.5f : 3f;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "Dest"; q.transform.SetParent(go.transform, false);
                q.transform.localPosition = new Vector3(0f, top - 0.32f, front + 0.02f); q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                q.transform.localScale = new Vector3(1.8f, 0.24f, 1f);
                if (!parkedMats.TryGetValue("dest_" + dest, out var dm2) || dm2 == null)
                {
                    dm2 = Day1Setup.Mat("Parked_Dest_" + dest, Color.white, 0.5f, 0f, dtex);
                    dm2.EnableKeyword("_EMISSION"); dm2.SetTexture("_EmissionMap", dtex); dm2.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.6f)); EditorUtility.SetDirty(dm2);
                    parkedMats["dest_" + dest] = dm2;
                }
                q.GetComponent<Renderer>().sharedMaterial = dm2;
            }
            return go;
        }
        go = new GameObject("ParkedBus_" + lv.id);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localRotation = rot;
        void Part(string name, Mesh mesh, Material mat)
        {
            var p = new GameObject(name); p.transform.SetParent(go.transform, false);
            p.AddComponent<MeshFilter>().sharedMesh = mesh; p.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
        Part("Body", parkedBody, LiveryMat("Parked_" + lv.id + "_Body", lv.body, 0.6f));
        Part("Accent", parkedAccent, LiveryMat("Parked_" + lv.id + "_Accent", lv.accent, 0.4f));
        Part("Glass", parkedGlass, ClearGlass());
        Part("Dark", parkedDark, LiveryMat("Parked_Dark", new Color(0.05f, 0.05f, 0.06f), 0.2f));
        Part("Cabin", parkedCabin, LiveryMat("Parked_Cabin", new Color(0.13f, 0.17f, 0.3f), 0.2f));
        go.AddComponent<SeatedPeople>().layout = "parked";
        var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 1.8f, 0f); col.size = new Vector3(2.5f, 2.6f, 10.5f);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Resources/DestBoards/{dest}.png");
        if (tex != null)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = "Dest"; q.transform.SetParent(go.transform, false);
            q.transform.localPosition = new Vector3(0f, 2.93f, 5.305f); q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            q.transform.localScale = new Vector3(1.8f, 0.24f, 1f);
            if (!parkedMats.TryGetValue("dest_" + dest, out var dm) || dm == null)
            {
                dm = Day1Setup.Mat("Parked_Dest_" + dest, Color.white, 0.5f, 0f, tex);
                dm.EnableKeyword("_EMISSION"); dm.SetTexture("_EmissionMap", tex); dm.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.6f)); EditorUtility.SetDirty(dm);
                parkedMats["dest_" + dest] = dm;
            }
            q.GetComponent<Renderer>().sharedMaterial = dm;
        }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        foreach (Transform c in go.transform) GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.BatchingStatic);
        return go;
    }

    /// <summary>The stand buses' window glass: tinted and see-through, so the people inside show.</summary>
    static Material ClearGlass()
    {
        if (parkedMats.TryGetValue("glass_clear", out var g) && g != null) return g;
        g = Day1Setup.MakeTransparent(Day1Setup.Mat("Parked_GlassClear", new Color(0.08f, 0.11f, 0.14f), 0.92f, 0.1f), 0.5f);
        parkedMats["glass_clear"] = g;
        return g;
    }

    static Material LiveryMat(string name, Color c, float smooth)
    {
        if (parkedMats.TryGetValue(name, out var mat) && mat != null) return mat;
        mat = Day1Setup.Mat(name, c, smooth, 0.1f);
        parkedMats[name] = mat;
        return mat;
    }

    // ------------------------------------------------------------------ village stop

    static Transform BuildVillageStop(Transform parent, RoadPath road, SMats m, VillageSpec spec, int order, out Rect rect, out float slope)
    {
        int i = Mathf.Clamp(Mathf.RoundToInt(spec.z), 12, road.points.Length - 12);
        var a = road.points[i - 10]; var b = road.points[i + 10];
        var t = road.points[i + 2] - road.points[i - 2]; t.y = 0f;
        var h = b - a; float horiz = new Vector2(h.x, h.z).magnitude;
        slope = h.y / horiz;

        var root = new GameObject("Stop_" + spec.name.Replace(" ", "")).transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(road.points[i], Quaternion.LookRotation(t));
        // wide highways: the pull-out sits beyond their wider carriageway and shoulder
        float shift = Mathf.Max(0f, road.HalfWidthAt(road.cumulative[i]) - 5f);
        var tilt = new GameObject("Tilted").transform;      // follows the road's slope so the pad meets the shoulder
        tilt.SetParent(root, false);
        tilt.localPosition = new Vector3(-shift, 0f, 0f);
        tilt.localRotation = Quaternion.Euler(-Mathf.Atan(slope) * Mathf.Rad2Deg, 0f, 0f);

        const float cx = -7.2f;   // bus centre line in the pull-out (before the shift)
        rect = new Rect(-14f - shift, -18f, 11f, 36f);

        // the lay-by itself (taper in, bay, taper out) is part of the road surface built by the WorldStreamer
        Box(tilt, "WaitingPlatform", new Vector3(-11.0f, -0.05f, 0f), new Vector3(3.2f, 0.3f, 12f), m.Pad("Stand_Pad_Village", 12f));

        // Shelter behind the bus: roof, back wall, bench
        Box(tilt, "ShelterRoof", new Vector3(-10.95f, 2.9f, 0f), new Vector3(3.0f, 0.15f, 7.5f), m.dark, false);   // wholly over the platform
        foreach (float px in new[] { -12.0f, -10.0f })
            foreach (float pz in new[] { -3.4f, 3.4f })
                Day1Setup.Part(PrimitiveType.Cylinder, "ShelterPost", tilt, new Vector3(px, 1.45f, pz), new Vector3(0.14f, 1.45f, 0.14f), m.dark);
        Box(tilt, "ShelterBack", new Vector3(-11.9f, 1.5f, 0f), new Vector3(0.08f, 2.4f, 7f), m.glass, false);
        Box(tilt, "ShelterBench", new Vector3(-11.3f, 0.5f, 0f), new Vector3(0.6f, 0.45f, 4.5f), m.wood);

        // Stop sign before the pull-out: yellow board, readable from the road
        // the stop board stands beyond the lay-by (which is 4.4 m wide beyond the shoulder), at the platform's near end
        float sz = -11f, sx = -10.6f;
        Day1Setup.Part(PrimitiveType.Cylinder, "SignPole", tilt, new Vector3(sx, 1.4f, sz), new Vector3(0.1f, 1.4f, 0.1f), m.dark);
        Box(tilt, "SignBoard", new Vector3(sx, 2.9f, sz), new Vector3(1.5f, 1.0f, 0.06f), m.yellow, false);
        if (!TexturedBoard(tilt, "warn_busstop", new Vector3(sx, 3.0f, sz - 0.04f), 1.45f, 0.8f, 0f))
            Label(tilt, "BUS STOP\n" + spec.name.ToUpperInvariant(), 0.22f, Color.black, new Vector3(sx, 2.9f, sz - 0.05f), 0f);
        TexturedBoard(tilt, "plate_" + spec.id, new Vector3(-10.6f, 3.35f, 3.6f), 2.2f, 0.86f, 0f);         // village name on the shelter

        // stalls beside the platform: tea at the near end, fruit or vada pav at the far end (Vendors puts the sellers there)
        VendorCart(tilt, new Vector3(-12.4f, 0f, -8.6f), 0, spec.id, m);
        VendorCart(tilt, new Vector3(-12.4f, 0f, 8.8f), order % 2 == 0 ? 2 : 1, spec.id, m);

        var zone = new GameObject("StopZone_" + spec.name.Replace(" ", ""));
        zone.transform.SetParent(tilt, false);
        zone.transform.localPosition = new Vector3(cx, 1.5f, 0f);
        var box = zone.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(3.2f, 3f, 13f);
        var stop = zone.AddComponent<BusStop>();
        stop.stopId = spec.id; stop.displayName = spec.name; stop.bayLabel = "Roadside"; stop.villageStop = true;
        stop.required = true; stop.order = order; stop.population = spec.population;
        var vw = new List<Transform>();
        foreach (float dz in new[] { -1.8f, 0f, 1.8f })
        {
            var w = new GameObject("WaitPoint").transform;
            w.SetParent(tilt, false);
            w.localPosition = new Vector3(-10.6f, 0f, dz);
            vw.Add(w);
        }
        stop.waitPoints = vw.ToArray();
        var vexit = new GameObject("ExitPoint").transform;
        vexit.SetParent(root, false);
        vexit.localPosition = new Vector3(-16f - shift, 0f, -10f);
        stop.exitPoint = vexit;
        return root;
    }

    // ------------------------------------------------------------------ vendors

    static Material cartWood, cartCloth, goodsA, goodsB, steelPot;

    /// <summary>A handcart stall: wooden cart on bicycle wheels, a striped umbrella, the goods (kettle and glasses, a fryer, fruit, peanuts).</summary>
    static void VendorCart(Transform parent, Vector3 local, int kind, string stopId, SMats m)
    {
        cartWood = Day1Setup.Mat("Vendor_Wood", new Color(0.45f, 0.28f, 0.15f), 0.15f);
        cartCloth = Day1Setup.Mat("Vendor_Umbrella", new Color(0.85f, 0.15f, 0.12f), 0.1f);
        goodsA = Day1Setup.Mat("Vendor_Fruit", new Color(0.95f, 0.75f, 0.15f), 0.35f);
        goodsB = Day1Setup.Mat("Vendor_Green", new Color(0.35f, 0.6f, 0.2f), 0.35f);
        steelPot = Day1Setup.Mat("Vendor_Steel", new Color(0.75f, 0.76f, 0.78f), 0.7f, 0.8f);
        var root = new GameObject("VendorStall").transform;
        root.SetParent(parent, false);
        root.localPosition = local;
        root.localRotation = Quaternion.Euler(0f, 90f, 0f);                     // the counter faces the road
        Box(root, "Cart", new Vector3(0f, 0.85f, 0f), new Vector3(1.8f, 0.12f, 0.9f), cartWood);
        foreach (float x in new[] { -0.75f, 0.75f })
        {
            var w = Day1Setup.Part(PrimitiveType.Cylinder, "Wheel", root, new Vector3(x, 0.4f, 0.48f), new Vector3(0.8f, 0.03f, 0.8f), m.dark);
            w.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var w2 = Day1Setup.Part(PrimitiveType.Cylinder, "Wheel", root, new Vector3(x, 0.4f, -0.48f), new Vector3(0.8f, 0.03f, 0.8f), m.dark);
            w2.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }
        Day1Setup.Part(PrimitiveType.Cylinder, "UmbrellaPole", root, new Vector3(-0.7f, 1.6f, 0f), new Vector3(0.05f, 0.8f, 0.05f), m.dark);
        Day1Setup.Part(PrimitiveType.Cylinder, "Umbrella", root, new Vector3(-0.7f, 2.45f, 0f), new Vector3(2.2f, 0.06f, 2.2f), cartCloth);
        switch (kind)
        {
            case 0:   // tea: a big kettle on a stove and a tray of glasses
                Day1Setup.Part(PrimitiveType.Cylinder, "Stove", root, new Vector3(0.4f, 1.05f, 0f), new Vector3(0.35f, 0.12f, 0.35f), m.dark);
                Day1Setup.Part(PrimitiveType.Sphere, "Kettle", root, new Vector3(0.4f, 1.28f, 0f), new Vector3(0.32f, 0.28f, 0.32f), steelPot);
                for (int k = 0; k < 6; k++) Day1Setup.Part(PrimitiveType.Cylinder, "Glass", root, new Vector3(-0.3f + (k % 3) * 0.12f, 0.97f, -0.1f + (k / 3) * 0.14f), new Vector3(0.06f, 0.05f, 0.06f), m.glass);
                break;
            case 1:   // vada pav: a kadhai of oil on a stove, the vadas, a stack of pav
                Day1Setup.Part(PrimitiveType.Cylinder, "Stove", root, new Vector3(0.45f, 1.0f, 0f), new Vector3(0.45f, 0.1f, 0.45f), m.dark);
                Day1Setup.Part(PrimitiveType.Sphere, "Kadhai", root, new Vector3(0.45f, 1.12f, 0f), new Vector3(0.6f, 0.15f, 0.6f), m.dark);
                for (int k = 0; k < 8; k++) Day1Setup.Part(PrimitiveType.Sphere, "Vada", root, new Vector3(-0.4f + (k % 4) * 0.13f, 0.98f, -0.12f + (k / 4) * 0.16f), new Vector3(0.1f, 0.07f, 0.1f), goodsA);
                break;
            default:  // fruit / peanuts: heaps in baskets
                for (int k = 0; k < 3; k++)
                {
                    Day1Setup.Part(PrimitiveType.Cylinder, "Basket", root, new Vector3(-0.5f + k * 0.5f, 0.97f, 0f), new Vector3(0.45f, 0.05f, 0.45f), cartWood);
                    Day1Setup.Part(PrimitiveType.Sphere, "Heap", root, new Vector3(-0.5f + k * 0.5f, 1.08f, 0f), new Vector3(0.38f, 0.22f, 0.38f), k == 1 ? goodsB : goodsA);
                }
                break;
        }
        var stall = root.gameObject.AddComponent<VendorStall>();
        stall.kind = kind; stall.stopId = stopId;
        var col = root.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 0.9f, 0f); col.size = new Vector3(1.9f, 1.8f, 1.0f);
    }

    // ------------------------------------------------------------------ terrain edits

    static Rect Grow(Rect r, float by) => new Rect(r.xMin - by, r.yMin - by, r.width + 2 * by, r.height + 2 * by);
}
