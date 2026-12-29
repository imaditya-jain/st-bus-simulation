using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Each city's famous monuments at their real places (OpenStreetMap coordinates), so a trip feels like it starts and ends in
/// that city: Deekshabhoomi, the Zero Mile pillar and the Junction station in Nagpur, the Vishwa Shanti Stupa in Wardha,
/// Ambadevi in Amravati, the Guru Mandir in Karanja (Lad), Sarasbaug Ganpati
/// and Shaniwar Wada in Pune, Bibi Ka Maqbara in Chhatrapati Sambhajinagar.
/// Built from turned shapes (domes, stupas, minarets, shikharas: Lathe) and a few blocks, in white plaster, marble,
/// sandstone and dark stone, with gold kalash and saffron flags; one LOD group each (seen from far, culled when tiny).
/// Called by CityBuilder for the start and the end city of a route.
/// </summary>
public static class Monuments
{
    public class Def { public string town, kind, name; public double lat, lon; public float yaw, scale = 1f; }

    // kind: stupa (big hollow dome, Deekshabhoomi), peace_stupa (white dome, gold spire), temple, maqbara, pillar, fort,
    // station. Coordinates from OpenStreetMap (tools: the monuments lookup), yaw: which way the front faces.
    public static readonly Def[] All =
    {
        new Def { town = "NAGPUR", kind = "stupa", name = "Deekshabhoomi", lat = 21.1282013, lon = 79.0669300 },
        new Def { town = "NAGPUR", kind = "pillar", name = "Zero Mile Stone", lat = 21.1466946, lon = 79.0806347 },
        new Def { town = "NAGPUR", kind = "station", name = "Nagpur Junction", lat = 21.1523049, lon = 79.0883992 },
        new Def { town = "WARDHA", kind = "peace_stupa", name = "Vishwa Shanti Stupa", lat = 20.7482571, lon = 78.6181000 },
        new Def { town = "AMRAVATI", kind = "temple", name = "Ambadevi Temple", lat = 20.9273190, lon = 77.7477264 },
        new Def { town = "KARANJA", kind = "temple", name = "Shri Guru Mandir", lat = 20.4791557, lon = 77.4948840 },
        new Def { town = "PUNE", kind = "temple", name = "Sarasbaug Ganpati", lat = 18.5004949, lon = 73.8529037, scale = 0.8f },
        new Def { town = "PUNE", kind = "fort", name = "Shaniwar Wada", lat = 18.5193826, lon = 73.8553566 },
        new Def { town = "SAMBHAJINAGAR", kind = "maqbara", name = "Bibi Ka Maqbara", lat = 19.9014476, lon = 75.3202331 },
        // on west along the Samruddhi (OpenStreetMap / Nominatim positions)
        new Def { town = "SHIRDI", kind = "samadhi", name = "Shri Saibaba Samadhi Mandir", lat = 19.7664987, lon = 74.4765602 },
        new Def { town = "IGATPURI", kind = "pagoda", name = "Dhamma Giri Pagoda", lat = 19.7024547, lon = 73.5539629 },
        new Def { town = "THANE", kind = "fort", name = "Thane Fort", lat = 19.2000176, lon = 72.9831612, scale = 0.8f },
        new Def { town = "THANE", kind = "engine", name = "First Train Memorial", lat = 19.1862723, lon = 72.9744906 },
        // (Akola's Raj Rajeshwar and Washim's Balaji temples are not in OpenStreetMap: left out rather than guessed)
    };

    const float Reach = 2600f;            // built when this close to the route's city part (big ones are seen from far)

    static Material white, marble, sandstone, stone, gold, saffron, dark, lawn;

    static void Materials()
    {
        white = Day1Setup.Mat("Monument_White", new Color(0.95f, 0.94f, 0.9f), 0.25f);
        marble = Day1Setup.Mat("Monument_Marble", new Color(0.97f, 0.96f, 0.93f), 0.55f);
        sandstone = Day1Setup.Mat("Monument_Sandstone", new Color(0.82f, 0.6f, 0.42f), 0.15f);
        stone = Day1Setup.Mat("Monument_Stone", new Color(0.46f, 0.42f, 0.37f), 0.1f);
        gold = Day1Setup.Mat("Monument_Gold", new Color(0.95f, 0.74f, 0.25f), 0.75f, 0.8f);
        saffron = Day1Setup.Mat("Monument_Saffron", new Color(1f, 0.5f, 0.08f), 0.2f);
        dark = Day1Setup.Mat("Monument_Dark", new Color(0.1f, 0.09f, 0.09f), 0.1f);
        lawn = Day1Setup.Mat("Monument_Lawn", new Color(0.25f, 0.48f, 0.18f), 0.05f);
    }

    /// <summary>The monuments of one town near the route; ground(x, z) gives the land's height.</summary>
    public static int Build(Transform root, RealPlan plan, bool endCity, string town, RoadPath road, System.Func<Vector2, float> ground)
    {
        if (plan == null || (plan.originLat == 0.0 && plan.originLon == 0.0)) return 0;
        Materials();
        int n = 0;
        foreach (var d in All)
        {
            if (d.town != town) continue;
            var xy = plan.ToGame(d.lat, d.lon, endCity);
            road.Project(new Vector3(xy.x, 0f, xy.y), out float s, out float lat);
            if (Mathf.Abs(lat) > Reach) { Debug.Log($"Monument {d.name}: {Mathf.Abs(lat):0} m from the road, too far to see"); continue; }
            if (Mathf.Abs(lat) < road.HalfWidthAt(s) + 25f) { Debug.Log($"Monument {d.name}: on our road's line, left out"); continue; }
            var go = new GameObject("Monument_" + d.name.Replace(' ', '_'));
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(new Vector3(xy.x, ground(xy) - 0.3f, xy.y), Quaternion.Euler(0f, d.yaw + FaceRoad(road, xy, s), 0f));
            go.transform.localScale = Vector3.one * d.scale;
            var k = new Kit(8);       // 0 white, 1 marble, 2 sandstone, 3 stone, 4 gold, 5 saffron, 6 dark, 7 lawn
            switch (d.kind)
            {
                case "stupa": Stupa(k); break;
                case "peace_stupa": PeaceStupa(k); break;
                case "temple": Temple(k); break;
                case "maqbara": Maqbara(k); break;
                case "pillar": Pillar(k); break;
                case "fort": Fort(k); break;
                case "station": Station(k); break;
                case "samadhi": Samadhi(k); break;
                case "pagoda": Pagoda(k); break;
                case "engine": Engine(k); break;
            }
            var mesh = k.Save("Monument_" + town + "_" + d.name.Replace(' ', '_'));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { white, marble, sandstone, stone, gold, saffron, dark, lawn };
            var lg = go.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(0.006f, new Renderer[] { mr }) });
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            Debug.Log($"Monument {d.name} ({d.kind}) at {Mathf.Abs(lat):0} m from the road, {mesh.triangles.Length / 3} triangles");
            n++;
        }
        return n;
    }

    /// <summary>The yaw that turns a monument's front towards our road (it faces the traffic).</summary>
    static float FaceRoad(RoadPath road, Vector2 xy, float s)
    {
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), 0f, out var p, out _);
        var d = new Vector2(p.x - xy.x, p.z - xy.y);
        return d.sqrMagnitude < 1f ? 0f : Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
    }

    // ------------------------------------------------------------------ the designs (metres, front towards +z)

    /// <summary>Deekshabhoomi: a great hollow stupa on a drum with arched openings, four sandstone gateways.</summary>
    static void Stupa(Kit k)
    {
        k.Lathe(2, new[] { (0f, 0f), (34f, 0f), (34f, 1.2f), (31f, 1.2f), (31f, 2.2f), (0f, 2.2f) }, 48);          // terraces
        k.Lathe(0, new[] { (27f, 2.2f), (27f, 9f), (27.8f, 9.4f), (27.8f, 10.2f), (0f, 10.2f) }, 48);              // drum
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.PI * 2f / 24f;
            k.Box(6, new Vector3(Mathf.Sin(a) * 27.05f, 5.6f, Mathf.Cos(a) * 27.05f), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), new Vector3(2.4f, 5.2f, 0.2f));   // arched openings
        }
        var dome = new List<(float, float)>();
        for (int i = 0; i <= 16; i++) { float t = i / 16f * Mathf.PI * 0.5f; dome.Add((26f * Mathf.Cos(t), 10.2f + 24f * Mathf.Sin(t))); }
        k.Lathe(0, dome.ToArray(), 48);
        k.Lathe(0, new[] { (2.4f, 34f), (2.4f, 35.5f), (3.2f, 36f), (0f, 36f) }, 16);
        k.Lathe(4, new[] { (1.2f, 36f), (0.9f, 38.5f), (0.1f, 41f), (0f, 41f) }, 12);
        foreach (int q in new[] { 0, 1, 2, 3 }) Torana(k, Quaternion.Euler(0f, q * 90f, 0f), 42f);
    }

    /// <summary>A Sanchi-style gateway: two pillars, three curved cross-beams, at distance r on its axis.</summary>
    static void Torana(Kit k, Quaternion rot, float r)
    {
        foreach (float x in new[] { -3.2f, 3.2f }) k.Box(2, rot * new Vector3(x, 4.2f, r), rot, new Vector3(0.9f, 8.4f, 0.9f));
        for (int i = 0; i < 3; i++) k.Box(2, rot * new Vector3(0f, 8.4f + i * 1.3f, r), rot, new Vector3(9.6f - i * 0.4f, 0.55f, 0.7f));
    }

    /// <summary>Vishwa Shanti Stupa (Wardha): a white dome on a terrace, a gold Buddha in a niche, a gold spire of discs.</summary>
    static void PeaceStupa(Kit k)
    {
        k.Lathe(0, new[] { (0f, 0f), (18f, 0f), (18f, 2.5f), (15f, 2.5f), (15f, 4f), (0f, 4f) }, 40);
        var dome = new List<(float, float)>();
        for (int i = 0; i <= 14; i++) { float t = i / 14f * Mathf.PI * 0.5f; dome.Add((12f * Mathf.Cos(t), 4f + 11f * Mathf.Sin(t))); }
        k.Lathe(0, dome.ToArray(), 40);
        k.Box(0, new Vector3(0f, 16.2f, 0f), Quaternion.identity, new Vector3(3.6f, 2.2f, 3.6f));                       // harmika
        for (int i = 0; i < 7; i++) k.Lathe(4, new[] { (1.6f - i * 0.18f, 17.3f + i * 0.9f), (1.6f - i * 0.18f, 17.6f + i * 0.9f), (0f, 17.6f + i * 0.9f) }, 16);
        k.Lathe(4, new[] { (0.25f, 23.6f), (0.05f, 25.5f), (0f, 25.5f) }, 8);
        k.Box(6, new Vector3(0f, 8f, 11.3f), Quaternion.identity, new Vector3(4.2f, 5.6f, 0.8f));                     // the niche
        k.Box(4, new Vector3(0f, 7.6f, 11.5f), Quaternion.identity, new Vector3(2.4f, 3.8f, 0.8f));                   // the gold Buddha
    }

    /// <summary>A Nagara temple: plinth and steps, a pillared mandapa with a stepped roof, the sanctum under a curved
    /// shikhara with its ribbed amalaka, a gold kalash and a saffron flag.</summary>
    static void Temple(Kit k)
    {
        k.Box(2, new Vector3(0f, 0.7f, -2f), Quaternion.identity, new Vector3(22f, 1.4f, 30f));                         // plinth
        for (int i = 0; i < 4; i++) k.Box(2, new Vector3(0f, 0.18f + i * 0.35f, 13.4f + 0.7f - i * 0.7f + 0.7f), Quaternion.identity, new Vector3(8f, 0.35f, 0.7f));   // steps
        // the mandapa: pillars and a stepped (pyramidal) roof
        for (int ix = -2; ix <= 2; ix++)
            foreach (float z in new[] { 1f, 11f })
                k.Box(0, new Vector3(ix * 2.6f, 4f, z), Quaternion.identity, new Vector3(0.7f, 5.2f, 0.7f));
        k.Box(0, new Vector3(0f, 6.9f, 6f), Quaternion.identity, new Vector3(13.6f, 0.8f, 11.4f));
        for (int i = 0; i < 4; i++) k.Box(0, new Vector3(0f, 7.7f + i * 0.9f, 6f), Quaternion.identity, new Vector3(12f - i * 2.8f, 0.9f, 10f - i * 2.3f));
        k.Lathe(4, new[] { (0.45f, 11.3f), (0.6f, 11.9f), (0.25f, 12.6f), (0.05f, 13.1f), (0f, 13.1f) }, 10);
        // the sanctum and its shikhara (an octagonal turned tower curving in)
        k.Box(0, new Vector3(0f, 4.1f, -8f), Quaternion.identity, new Vector3(9f, 5.4f, 9f));
        var tower = new List<(float, float)>();
        for (int i = 0; i <= 12; i++) { float t = i / 12f; tower.Add((5.6f * (1f - 0.75f * t * t), 6.8f + t * 13f)); }
        tower.Add((0f, 19.8f));
        k.Lathe(0, tower.ToArray(), 8, 22.5f, new Vector3(0f, 0f, -8f));
        k.Lathe(0, new[] { (2.1f, 19.6f), (2.1f, 20.1f), (1.2f, 20.5f), (0f, 20.5f) }, 24, 0f, new Vector3(0f, 0f, -8f));     // amalaka
        k.Lathe(4, new[] { (0.7f, 20.5f), (0.9f, 21.2f), (0.35f, 22f), (0.1f, 22.6f), (0f, 22.6f) }, 12, 0f, new Vector3(0f, 0f, -8f));   // kalash
        k.Box(3, new Vector3(0f, 24.2f, -8f), Quaternion.identity, new Vector3(0.08f, 3.2f, 0.08f));                  // flag pole
        k.Tri(5, new Vector3(0f, 25.7f, -8f), new Vector3(0f, 24.4f, -8f), new Vector3(1.8f, 25.05f, -8f));          // saffron flag
    }

    /// <summary>
    /// Shri Saibaba Samadhi Mandir, Shirdi: the long two-storey stone hall over the samadhi on a raised plinth, rows of
    /// arched openings, a pillared verandah at the front, the gold-covered dome on its drum over the centre with the kalash,
    /// saffron flags at the corners; the walled courtyard where the darshan queue waits.
    /// </summary>
    static void Samadhi(Kit k)
    {
        k.Box(3, new Vector3(0f, 0.6f, 4f), Quaternion.identity, new Vector3(46f, 1.2f, 40f));                          // courtyard paving
        foreach (float x in new[] { -23f, 23f }) k.Box(0, new Vector3(x, 1.9f, 4f), Quaternion.identity, new Vector3(0.6f, 2.6f, 40f));   // courtyard walls
        k.Box(0, new Vector3(0f, 1.9f, -16f), Quaternion.identity, new Vector3(46f, 2.6f, 0.6f));
        k.Box(1, new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(32f, 1.0f, 22f));                          // the hall's plinth
        for (int i = 0; i < 3; i++) k.Box(1, new Vector3(0f, 1.25f + i * 0.33f - 0.5f, 11.6f + 1.5f - i * 0.5f), Quaternion.identity, new Vector3(10f, 0.33f, 0.5f));   // steps up
        k.Box(1, new Vector3(0f, 6.6f, -1f), Quaternion.identity, new Vector3(30f, 9f, 18f));                           // the two-storey hall
        k.Box(1, new Vector3(0f, 11.3f, -1f), Quaternion.identity, new Vector3(30.6f, 0.5f, 18.6f));                    // cornice
        // arched openings on the front and sides, two storeys
        foreach (float y in new[] { 4.4f, 8.6f })
        {
            for (int i = -5; i <= 5; i++) k.Box(6, new Vector3(i * 2.6f, y, 8.02f), Quaternion.identity, new Vector3(1.3f, 2.6f, 0.06f));
            foreach (float sx in new[] { -15.02f, 15.02f })
                for (int i = -3; i <= 3; i++) k.Box(6, new Vector3(sx, y, -1f + i * 2.4f), Quaternion.identity, new Vector3(0.06f, 2.6f, 1.2f));
        }
        // the verandah: pillars and its flat roof
        for (int i = -4; i <= 4; i++) k.Box(0, new Vector3(i * 3.2f, 4.3f, 10.6f), Quaternion.identity, new Vector3(0.6f, 4.4f, 0.6f));
        k.Box(0, new Vector3(0f, 6.8f, 9.6f), Quaternion.identity, new Vector3(27f, 0.6f, 3.4f));
        // the gold dome over the centre: drum, the ribbed onion, the kalash
        k.Lathe(1, new[] { (4.6f, 11.5f), (4.6f, 13.6f), (0f, 13.6f) }, 24, 0f, new Vector3(0f, 0f, -1f));
        var dome = new List<(float, float)> { (4.6f, 13.6f) };
        for (int i = 1; i <= 14; i++) { float t = i / 14f; float r = 4.6f * (1f + 0.18f * Mathf.Sin(t * Mathf.PI * 0.9f)) * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)); dome.Add((Mathf.Max(0.25f, r), 13.6f + t * 6.2f)); }
        dome.Add((0f, 19.9f));
        k.Lathe(4, dome.ToArray(), 24, 0f, new Vector3(0f, 0f, -1f));
        k.Lathe(4, new[] { (0.6f, 19.8f), (0.85f, 20.6f), (0.35f, 21.4f), (0.1f, 22.2f), (0f, 22.2f) }, 12, 0f, new Vector3(0f, 0f, -1f));
        // small gold domes at the four corners of the roof, saffron flags beside them
        foreach (float x in new[] { -13.5f, 13.5f })
            foreach (float z in new[] { -8.5f, 6.5f })
            {
                k.Lathe(4, new[] { (1.1f, 11.55f), (1.25f, 12.3f), (0.7f, 13.0f), (0.1f, 13.5f), (0f, 13.5f) }, 12, 0f, new Vector3(x, 0f, z));
                k.Box(3, new Vector3(x + 1.6f, 13.2f, z), Quaternion.identity, new Vector3(0.07f, 3.2f, 0.07f));
                k.Tri(5, new Vector3(x + 1.6f, 14.8f, z), new Vector3(x + 1.6f, 13.7f, z), new Vector3(x + 3.0f, 14.25f, z));
            }
    }

    /// <summary>The golden Burmese-style pagoda of the Vipassana academy at Igatpuri: white terraces, the gilded bell with its
    /// rings and the spire with the umbrella (hti) on top.</summary>
    static void Pagoda(Kit k)
    {
        k.Box(7, new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(60f, 0.1f, 60f));                          // lawn
        for (int i = 0; i < 3; i++) k.Lathe(0, new[] { (16f - i * 3.2f, i * 1.6f), (16f - i * 3.2f, i * 1.6f + 1.6f), (0f, i * 1.6f + 1.6f) }, 8, 22.5f);   // terraces
        var bell = new List<(float, float)> { (8.8f, 4.8f) };
        for (int i = 1; i <= 14; i++) { float t = i / 14f; bell.Add((Mathf.Lerp(8.8f, 1.2f, Mathf.Pow(t, 0.75f)), 4.8f + t * 15f)); }
        k.Lathe(4, bell.ToArray(), 24);
        for (int i = 0; i < 5; i++) k.Lathe(4, new[] { (1.6f - i * 0.18f, 19.8f + i * 0.9f), (1.8f - i * 0.18f, 20.2f + i * 0.9f), (1.3f - i * 0.18f, 20.7f + i * 0.9f), (0f, 20.7f + i * 0.9f) }, 16);   // rings
        k.Lathe(4, new[] { (0.9f, 24.3f), (0.3f, 28f), (0f, 29.5f) }, 12);                                              // spire
        k.Lathe(4, new[] { (1.0f, 26.2f), (1.0f, 26.5f), (0f, 26.9f) }, 16);                                            // the hti
    }

    /// <summary>The memorial to India's first passenger train (Bori Bunder - Thane, 1853) near Thane station: a black
    /// steam engine with its red buffer beam and brass dome, on a short length of track on a plinth.</summary>
    static void Engine(Kit k)
    {
        k.Box(3, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(4.6f, 0.8f, 12f));                          // plinth
        foreach (float x in new[] { -0.84f, 0.84f }) k.Box(6, new Vector3(x, 0.86f, 0f), Quaternion.identity, new Vector3(0.08f, 0.12f, 11f));   // rails
        k.Box(6, new Vector3(0f, 1.5f, 0f), Quaternion.identity, new Vector3(2.0f, 0.5f, 8f));                          // frame
        var q = Quaternion.Euler(90f, 0f, 0f);
        // boiler (a cylinder along the engine), smokebox, chimney, steam dome, cab, wheels
        k.Lathe(6, new[] { (0.85f, -2.6f), (0.85f, 2.4f), (0f, 2.4f) }, 16, 0f, Vector3.zero, q, new Vector3(0f, 2.55f, 0.4f));
        k.Lathe(6, new[] { (0.9f, 2.4f), (0.9f, 3.3f), (0f, 3.3f) }, 16, 0f, Vector3.zero, q, new Vector3(0f, 2.55f, 0.4f));
        k.Lathe(6, new[] { (0.28f, 3.3f), (0.36f, 4.5f), (0.45f, 4.8f), (0f, 4.8f) }, 12, 0f, new Vector3(0f, 0f, 3.1f));
        k.Lathe(4, new[] { (0.38f, 3.3f), (0.4f, 3.7f), (0.25f, 4.0f), (0f, 4.05f) }, 12, 0f, new Vector3(0f, 0f, 0.6f));
        k.Box(6, new Vector3(0f, 2.9f, -3.1f), Quaternion.identity, new Vector3(2.2f, 2.4f, 1.8f));
        k.Box(6, new Vector3(0f, 4.2f, -3.1f), Quaternion.identity, new Vector3(2.5f, 0.12f, 2.2f));
        k.Box(5, new Vector3(0f, 1.6f, 4.2f), Quaternion.identity, new Vector3(2.4f, 0.4f, 0.15f));                     // red buffer beam
        foreach (float x in new[] { -0.95f, 0.95f })
            foreach (float z in new[] { 2.2f, 0.2f, -1.8f })
                k.Lathe(6, new[] { (0.72f, -0.06f), (0.72f, 0.06f), (0f, 0.06f) }, 16, 0f, Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(x, 1.62f, z));
    }

    /// <summary>Bibi Ka Maqbara: the plinth, the chamfered mausoleum with arched recesses, the onion dome on its drum, four
    /// chhatris, four minarets with balconies; a lawn and the water channel in front.</summary>
    static void Maqbara(Kit k)
    {
        k.Box(7, new Vector3(0f, 0.05f, 55f), Quaternion.identity, new Vector3(70f, 0.1f, 60f));                         // garden
        k.Box(3, new Vector3(0f, 0.12f, 55f), Quaternion.identity, new Vector3(3f, 0.1f, 60f));                          // water channel
        k.Box(1, new Vector3(0f, 3f, 0f), Quaternion.identity, new Vector3(62f, 6f, 62f));                              // plinth
        k.Lathe(1, new[] { (17f, 6f), (17f, 24f), (0f, 24f) }, 8, 22.5f, Vector3.zero);                                  // the chamfered (octagonal) mausoleum
        for (int i = 0; i < 8; i++)
        {
            float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            k.Box(6, dir * 15.75f + Vector3.up * 13.5f, Quaternion.LookRotation(dir), new Vector3(7f, 11f, 0.3f));         // arched recesses
        }
        k.Lathe(1, new[] { (8f, 24f), (8f, 29f), (0f, 29f) }, 32);                                                     // drum
        var bulb = new List<(float, float)> { (8f, 29f) };
        for (int i = 1; i <= 16; i++)
        {
            float t = i / 16f;
            float r = 8f + 3.2f * Mathf.Sin(t * Mathf.PI * 0.85f) * (1f - t) * 2.2f - 8f * t * t;
            bulb.Add((Mathf.Max(0.15f, r), 29f + t * 18f));
        }
        bulb.Add((0f, 47f));
        k.Lathe(1, bulb.ToArray(), 32);
        k.Lathe(4, new[] { (0.35f, 47f), (0.6f, 48f), (0.2f, 49f), (0.05f, 51f), (0f, 51f) }, 10);
        foreach (var c in new[] { new Vector3(-12f, 24f, -12f), new Vector3(12f, 24f, -12f), new Vector3(-12f, 24f, 12f), new Vector3(12f, 24f, 12f) })
            Chhatri(k, c);
        foreach (var m in new[] { new Vector3(-28f, 6f, -28f), new Vector3(28f, 6f, -28f), new Vector3(-28f, 6f, 28f), new Vector3(28f, 6f, 28f) })
            Minaret(k, m);
    }

    static void Chhatri(Kit k, Vector3 at)
    {
        for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4f; k.Box(1, at + new Vector3(Mathf.Sin(a) * 2.2f, 2f, Mathf.Cos(a) * 2.2f), Quaternion.identity, new Vector3(0.35f, 4f, 0.35f)); }
        k.Lathe(1, new[] { (2.8f, at.y + 4f), (2.8f, at.y + 4.4f), (0f, at.y + 4.4f) }, 16, 0f, new Vector3(at.x, 0f, at.z));
        var dome = new List<(float, float)>();
        for (int i = 0; i <= 8; i++) { float t = i / 8f * Mathf.PI * 0.5f; dome.Add((2.4f * Mathf.Cos(t), at.y + 4.4f + 2.6f * Mathf.Sin(t))); }
        k.Lathe(1, dome.ToArray(), 16, 0f, new Vector3(at.x, 0f, at.z));
    }

    static void Minaret(Kit k, Vector3 foot)
    {
        var o = new Vector3(foot.x, 0f, foot.z);
        float y = foot.y;
        k.Lathe(1, new[] { (2.3f, y), (1.7f, y + 34f), (0f, y + 34f) }, 16, 0f, o);
        foreach (float h in new[] { 11f, 22f, 33f })
            k.Lathe(1, new[] { (2.7f, y + h), (2.7f, y + h + 0.6f), (1.6f, y + h + 0.6f) }, 16, 0f, o);
        Chhatri(k, new Vector3(foot.x, y + 34f, foot.z));
    }

    /// <summary>The Zero Mile Stone: the sandstone pillar on its plinth, a capital and a finial.</summary>
    static void Pillar(Kit k)
    {
        k.Box(2, new Vector3(0f, 0.75f, 0f), Quaternion.identity, new Vector3(7f, 1.5f, 7f));
        k.Box(2, new Vector3(0f, 2f, 0f), Quaternion.identity, new Vector3(4.5f, 1f, 4.5f));
        k.Lathe(2, new[] { (1.2f, 2.5f), (1.0f, 3f), (0.85f, 8f), (1.25f, 8.6f), (1.25f, 9.1f), (0f, 9.1f) }, 8, 22.5f, Vector3.zero);
        k.Lathe(2, new[] { (0.9f, 9.1f), (0.6f, 10f), (0.15f, 10.8f), (0f, 10.8f) }, 8);
    }

    /// <summary>Shaniwar Wada: the fortified wall with round crenellated bastions and the great gate.</summary>
    static void Fort(Kit k)
    {
        k.Box(3, new Vector3(0f, 6f, 0f), Quaternion.identity, new Vector3(110f, 12f, 4f));
        for (float x = -54f; x <= 54f; x += 2.4f) k.Box(3, new Vector3(x, 12.6f, -1.6f), Quaternion.identity, new Vector3(1.2f, 1.2f, 0.8f));      // crenels
        foreach (float x in new[] { -55f, -22f, 22f, 55f, -7f, 7f })
        {
            float r = Mathf.Abs(x) == 7f ? 5.5f : 6.5f;
            k.Lathe(3, new[] { (r, 0f), (r * 0.92f, 15f), (r * 0.96f, 15.6f), (0f, 15.6f) }, 20, 0f, new Vector3(x, 0f, -1f));
        }
        k.Box(6, new Vector3(0f, 6f, -2.1f), Quaternion.identity, new Vector3(6.4f, 12f, 0.3f));                       // the gate
        k.Box(2, new Vector3(0f, 13.2f, -2.2f), Quaternion.identity, new Vector3(9f, 2.4f, 0.6f));
    }

    /// <summary>Nagpur Junction: the long two-storey station front with arched windows and a domed clock tower.</summary>
    static void Station(Kit k)
    {
        k.Box(2, new Vector3(0f, 6f, 0f), Quaternion.identity, new Vector3(120f, 12f, 18f));
        for (float x = -56f; x <= 56f; x += 4f)
            foreach (float y in new[] { 3.2f, 8.6f })
                k.Box(6, new Vector3(x, y, -9.05f), Quaternion.identity, new Vector3(2.2f, 3.4f, 0.2f));
        k.Box(0, new Vector3(0f, 12.6f, 0f), Quaternion.identity, new Vector3(122f, 1.2f, 19f));
        k.Box(2, new Vector3(0f, 18f, -2f), Quaternion.identity, new Vector3(14f, 14f, 14f));
        k.Lathe(0, new[] { (6f, 25f), (6f, 27f), (0f, 27f) }, 24, 0f, new Vector3(0f, 0f, -2f));
        var dome = new List<(float, float)>();
        for (int i = 0; i <= 10; i++) { float t = i / 10f * Mathf.PI * 0.5f; dome.Add((5.5f * Mathf.Cos(t), 27f + 6.5f * Mathf.Sin(t))); }
        k.Lathe(0, dome.ToArray(), 24, 0f, new Vector3(0f, 0f, -2f));
        k.Lathe(0, new[] { (2.4f, 19f), (2.4f, 19.2f), (0f, 19.2f) }, 24, 0f, new Vector3(0f, 19f - 19f, -9.15f));
        k.Box(0, new Vector3(0f, 19f, -9.1f), Quaternion.identity, new Vector3(4.6f, 4.6f, 0.2f));                    // the clock face
        foreach (float x in new[] { -40f, 40f }) k.Box(2, new Vector3(x, 15f, -1f), Quaternion.identity, new Vector3(9f, 6f, 9f));
    }

    // ------------------------------------------------------------------ a small mesh kit (turned shapes, boxes, triangles)

    class Kit
    {
        readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector3> n = new List<Vector3>();
        readonly List<int>[] t;
        public Kit(int subs) { t = new List<int>[subs]; for (int i = 0; i < subs; i++) t[i] = new List<int>(); }

        /// <summary>A surface of revolution: profile (radius, height) from the outside in, turned about the vertical axis
        /// through `at` with `sides` facets (startDeg turns the facets).</summary>
        /// <summary>A turned shape laid over: built about its own y axis, then rotated and moved (a boiler lying along an
        /// engine, a wheel standing on edge).</summary>
        public void Lathe(int sub, (float r, float y)[] profile, int sides, float startDeg, Vector3 at, Quaternion rot, Vector3 pos)
        {
            for (int p = 0; p < profile.Length - 1; p++)
            {
                var (r0, y0) = profile[p]; var (r1, y1) = profile[p + 1];
                for (int i = 0; i < sides; i++)
                {
                    float a0 = (startDeg + i * 360f / sides) * Mathf.Deg2Rad, a1 = (startDeg + (i + 1) * 360f / sides) * Mathf.Deg2Rad;
                    Vector3 d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)), d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                    Vector3 A = at + d0 * r0 + Vector3.up * y0, B = at + d1 * r0 + Vector3.up * y0, C = at + d1 * r1 + Vector3.up * y1, D = at + d0 * r1 + Vector3.up * y1;
                    var mid = (d0 + d1).normalized;
                    Vector3 faceN;
                    if (Mathf.Abs(y1 - y0) < 1e-3f) faceN = r1 < r0 ? Vector3.up : Vector3.down;
                    else { var pn = new Vector2(y1 - y0, -(r1 - r0)).normalized; faceN = (mid * pn.x + Vector3.up * pn.y).normalized; }
                    Quad(sub, pos + rot * A, pos + rot * B, pos + rot * C, pos + rot * D, rot * faceN);
                }
            }
        }

        public void Lathe(int sub, (float r, float y)[] profile, int sides, float startDeg = 0f, Vector3 at = default)
        {
            for (int p = 0; p < profile.Length - 1; p++)
            {
                var (r0, y0) = profile[p]; var (r1, y1) = profile[p + 1];
                for (int i = 0; i < sides; i++)
                {
                    float a0 = (startDeg + i * 360f / sides) * Mathf.Deg2Rad, a1 = (startDeg + (i + 1) * 360f / sides) * Mathf.Deg2Rad;
                    Vector3 d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)), d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                    Vector3 A = at + d0 * r0 + Vector3.up * y0, B = at + d1 * r0 + Vector3.up * y0, C = at + d1 * r1 + Vector3.up * y1, D = at + d0 * r1 + Vector3.up * y1;
                    var mid = (d0 + d1).normalized;
                    // the outward normal from the profile's slope: a flat ring faces up when the profile steps inwards
                    // (a top) and down when it steps outwards (an underside); a wall or a dome leans out along (dy, -dr)
                    Vector3 faceN;
                    if (Mathf.Abs(y1 - y0) < 1e-3f) faceN = r1 < r0 ? Vector3.up : Vector3.down;
                    else { var pn = new Vector2(y1 - y0, -(r1 - r0)).normalized; faceN = (mid * pn.x + Vector3.up * pn.y).normalized; }
                    Quad(sub, A, B, C, D, faceN);
                }
            }
        }

        public void Box(int sub, Vector3 c, Quaternion r, Vector3 size)
        {
            var h = size * 0.5f;
            Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(sub, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), r * Vector3.forward);
            Quad(sub, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), r * Vector3.back);
            Quad(sub, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), r * Vector3.right);
            Quad(sub, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), r * Vector3.left);
            Quad(sub, P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), r * Vector3.up);
            // the underside of a part held up off the ground (a cornice, a gate's lintel, an arch): seen from below it had
            // been missing
            if ((c + r * new Vector3(0f, -h.y, 0f)).y > 0.25f) Quad(sub, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), r * Vector3.down);
        }

        public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn);
            t[sub].AddRange(new[] { i, i + 1, i + 2 });
            i = v.Count;
            v.Add(a); v.Add(c); v.Add(b); n.Add(-nn); n.Add(-nn); n.Add(-nn);        // both faces (a flag)
            t[sub].AddRange(new[] { i, i + 1, i + 2 });
        }

        /// <summary>A quad a b c d facing `face` (the winding is set so the front is on that side).</summary>
        void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 face)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int q = 0; q < 4; q++) n.Add(face);
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), face) < 0f;
            if (!flip) t[sub].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            else t[sub].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        public Mesh Save(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n);
            m.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) m.SetTriangles(t[i], i);
            m.RecalculateBounds();
            Directory.CreateDirectory("Assets/_Game/Models/Monuments");
            string path = $"Assets/_Game/Models/Monuments/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
