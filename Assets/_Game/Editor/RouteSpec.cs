using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>A stop on the road: id (used in code), display name, and where it is (metres along the game road).</summary>
public class VillageSpec
{
    public string id, name;
    public float z;
    public int population = 2;
}

/// <summary>One bus stand at either end of a route.</summary>
public class StandInfo
{
    public string stopId, display, title;      // title = the name board, e.g. "WARDHA BUS STAND"
    public string[] destinations;              // one per bay, shown on the platform boards
    public int population;                     // city size weight for waiting passengers
    public int theme;                          // 0 cream and red, 1 yellow and green, 2 grey and blue: so the stands are told apart
}

/// <summary>
/// Everything the one-click builders need to know about a route. Real routes come from tools/fetch_real.py:
/// the road follows the real driving route (highway part shortened, the cities at full size with their real
/// OpenStreetMap streets and buildings), the stops are the real towns on the way. See docs/ADD_CITY.md.
/// </summary>
public class RouteSpec
{
    public string id, sceneName, roadName;
    public string fromCity, toCity;
    public string kind = "state";        // state, rural, nh4, expressway, ghat
    public float realKm;                 // real road distance
    public float gameLength;             // metres of game road
    public float shoulder = 1.5f;        // shoulder each side, metres (highways wider)
    public float trafficSpeedScale = 1f; // 1 = state road, >1 faster traffic on a national highway
    public int terrainSeed;              // different hills per route

    // old sine road (used only when there is no plan and no waypoints)
    public float[] xAmp = new float[0], xPeriod = new float[0];
    public float baseY = 12f;
    public float[] yAmp = { 3f, 1.6f }, yPeriod = { 360f, 140f };

    public float bridgeCentre = -1f;     // metres along the road of a river crossing, -1 none, -2 = find a straight stretch
    public float[] speedBreakers = new float[0];   // metres along the road (rumble strips on divided highways)
    public VillageSpec[] villages = new VillageSpec[0];
    public StandInfo from, to;

    // ---- road layout (see RoadBuilder) ----
    public Vector3[] waypoints = new Vector3[0];
    public int lanesPerDir = 1;          // 1 two-lane road, 2 four-lane highway, 3 six-lane expressway
    public float laneWidth = 3.5f;       // a narrow district road has 2.9 m lanes
    public float median;                 // metres between the carriageways
    public int medianType;               // 0 none, 1 raised kerb with bushes, 2 crash barriers
    public bool edgeBarriers;            // W-beam guard rail along both edges
    public bool concrete;                // cement-concrete pavement (Samruddhi)
    public bool expressway;              // no two-wheelers, autos or tractors
    public float taper = 160f;           // metres over which a wide road narrows to the two-lane town road
    public float taperStart = 20f;       // distance from each end where it starts widening (the city edge on real routes)
    public int dhabas = 3;               // roadside eateries and tea stalls
    public bool potholes;                // patched, broken asphalt (district and state roads)
    public float ghatClimb;              // metres the road climbs over its ghat (negative: goes down)
    public bool metro;                   // Nagpur Metro viaduct along the first city street

    // filled from the real plan
    public RealPlan plan;
    public float cityStart = -1f, cityEnd = -1f, ghatFrom = -1f;

    public float RoadX(float z) { float v = 0f; for (int i = 0; i < xAmp.Length; i++) v += xAmp[i] * Mathf.Sin(z / xPeriod[i]); return v; }

    /// <summary>1 on the open road, 0 inside the cities (flat ground), smooth in between.</summary>
    public float CityFactor(float s)
    {
        if (cityStart < 0f) return 1f;
        return Mathf.Min(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cityStart, cityStart + 250f, s)),
                         Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cityEnd, cityEnd - 250f, s)));
    }
    public bool InCity(float s) => cityStart >= 0f && (s < cityStart || s > cityEnd);

    /// <summary>Height of the road at distance s: gentle hills on the open road, flat cities, the climb of a ghat.</summary>
    public float RoadY(float s)
    {
        float hills = 0f;
        for (int i = 0; i < yAmp.Length; i++) hills += yAmp[i] * Mathf.Sin(s / yPeriod[i]);
        float y = baseY + hills * CityFactor(s);
        if (ghatFrom >= 0f)
        {
            float end = cityEnd > 0f ? cityEnd : gameLength;
            y += ghatClimb * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ghatFrom, end, s));
        }
        return y;
    }
    public float MetresPerKm => gameLength / realKm;

    /// <summary>Reads tools/data/real/plan_&lt;id&gt;.json if it exists: the road, its length, the real stops and the city zones.</summary>
    public bool LoadPlan()
    {
        plan = RealPlan.Load(id);
        if (plan == null) return false;
        realKm = plan.realKm;
        gameLength = plan.length;
        cityStart = plan.cityStart;
        cityEnd = plan.cityEnd;
        ghatFrom = plan.ghatFrom;
        if (ghatClimb < 0f) baseY = 14f - ghatClimb;            // room to go down
        var vs = new List<VillageSpec>();
        foreach (var (sid, s, km) in plan.stops.OrderBy(x => x.s))
        {
            if (s < cityStart + 150f || s > cityEnd - 150f) continue;              // too close to a city
            if (vs.Count > 0 && s - vs[vs.Count - 1].z < 220f) continue;          // too close to the last stop
            if (ghatFrom >= 0f && s > ghatFrom - 60f) continue;                    // no pull-outs on the ghat
            vs.Add(new VillageSpec { id = sid, name = RouteSpecs.Name(sid), z = s, population = sid == "BUTIBORI" || sid == "PARATWADA" || sid == "LONAVALA" ? 3 : 2 });
        }
        villages = vs.ToArray();
        var breakers = new List<float>();
        foreach (var v in villages) { breakers.Add(v.z - 70f); breakers.Add(v.z + 60f); }
        speedBreakers = breakers.ToArray();
        if (lanesPerDir > 1 || median > 0f) { taperStart = Mathf.Min(cityStart, gameLength - cityEnd) - 30f; taper = 150f; }
        if (bridgeCentre == -1f) bridgeCentre = -2f;                              // find a straight stretch for the river
        return true;
    }
}

public static class RouteSpecs
{
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "KARANJA_GHADGE", "Karanja (Ghadge)" }, { "KARANJA", "Karanja (Lad)" }, { "TALEGAON", "Talegaon" }, { "DHAMANGAON", "Dhamangaon" },
        { "TALEGAON_DABHADE", "Talegaon Dabhade" }, { "SELOO", "Seloo" }, { "PUNE", "Pune (Swargate)" },
        { "SAMBHAJINAGAR", "Chh. Sambhajinagar" },
    };

    public static string Name(string id)
    {
        if (Names.TryGetValue(id, out var n)) return n;
        return char.ToUpperInvariant(id[0]) + id.Substring(1).ToLowerInvariant();
    }

    // Stands are shared, so a city looks the same on every route that visits it. Destinations = one per bay.
    static StandInfo Stand(string id, string display, string title, int pop, int theme, params string[] dest) =>
        new StandInfo { stopId = id, display = display, title = title, population = pop, theme = theme, destinations = dest };

    static readonly StandInfo Nagpur = Stand("NAGPUR", "Nagpur (Ganeshpeth)", "GANESHPETH BUS STAND  NAGPUR", 10, 0,
        "WARDHA", "AMRAVATI", "HINGANGHAT", "CHANDRAPUR", "BHANDARA", "YAVATMAL", "AKOLA", "PUNE");
    static readonly StandInfo Wardha = Stand("WARDHA", "Wardha Bus Stand", "WARDHA BUS STAND", 5, 2,
        "NAGPUR", "AMRAVATI", "HINGANGHAT", "YAVATMAL", "ARVI", "PULGAON");
    static readonly StandInfo Amravati = Stand("AMRAVATI", "Amravati Bus Stand", "AMRAVATI BUS STAND", 7, 1,
        "NAGPUR", "WARDHA", "AKOLA", "CHIKHALDARA", "PARATWADA", "YAVATMAL", "WASHIM", "KARANJA");
    static readonly StandInfo Hinganghat = Stand("HINGANGHAT", "Hinganghat Bus Stand", "HINGANGHAT BUS STAND", 4, 2,
        "NAGPUR", "WARDHA", "CHANDRAPUR", "YAVATMAL");
    static readonly StandInfo Akola = Stand("AKOLA", "Akola Bus Stand", "AKOLA BUS STAND", 6, 0,
        "AMRAVATI", "WASHIM", "NAGPUR", "PUNE", "BULDHANA", "MURTIZAPUR");
    static readonly StandInfo Washim = Stand("WASHIM", "Washim Bus Stand", "WASHIM BUS STAND", 4, 1,
        "AKOLA", "KARANJA", "RISOD", "MANGRULPIR", "MALEGAON", "PUNE");
    static readonly StandInfo Karanja = Stand("KARANJA", "Karanja (Lad) Bus Stand", "KARANJA LAD BUS STAND", 3, 2,
        "WASHIM", "MANORA", "AMRAVATI", "AKOLA", "MANGRULPIR");
    static readonly StandInfo Risod = Stand("RISOD", "Risod Bus Stand", "RISOD BUS STAND", 2, 0, "WASHIM", "MALEGAON", "AKOLA");
    static readonly StandInfo Manora = Stand("MANORA", "Manora Bus Stand", "MANORA BUS STAND", 2, 1, "KARANJA", "WASHIM", "MANGRULPIR");
    static readonly StandInfo Chikhaldara = Stand("CHIKHALDARA", "Chikhaldara Bus Stand", "CHIKHALDARA BUS STAND", 2, 1, "AMRAVATI", "PARATWADA");
    static readonly StandInfo Pune = Stand("PUNE", "Pune (Swargate)", "SWARGATE BUS STAND  PUNE", 10, 0,
        "KHOPOLI", "LONAVALA", "MUMBAI", "SATARA", "NASHIK", "KOLHAPUR", "NAGPUR", "AKOLA");
    static readonly StandInfo Khopoli = Stand("KHOPOLI", "Khopoli Bus Stand", "KHOPOLI BUS STAND", 3, 2, "PUNE", "LONAVALA", "MUMBAI");
    // Marathwada, on the Samruddhi Mahamarg
    static readonly StandInfo Jalna = Stand("JALNA", "Jalna Bus Stand", "JALNA BUS STAND", 5, 1,
        "SAMBHAJINAGAR", "KARANJA", "BULDHANA", "PUNE", "NAGPUR", "AKOLA");
    static readonly StandInfo Sambhajinagar = Stand("SAMBHAJINAGAR", "Chh. Sambhajinagar (CBS)", "CENTRAL BUS STAND  CHH. SAMBHAJINAGAR", 9, 0,
        "JALNA", "PUNE", "NASHIK", "SHIRDI", "MUMBAI", "NAGPUR", "JALGAON", "AKOLA");
    // on west along the Samruddhi: Shirdi, Igatpuri at the top of the Kasara ghat, Thane
    static readonly StandInfo Shirdi = Stand("SHIRDI", "Shirdi Bus Stand", "SHIRDI BUS STAND", 6, 0,
        "SAMBHAJINAGAR", "NASHIK", "PUNE", "MUMBAI", "AHMEDNAGAR", "KOPARGAON");
    static readonly StandInfo Igatpuri = Stand("IGATPURI", "Igatpuri Bus Stand", "IGATPURI BUS STAND", 3, 1,
        "NASHIK", "THANE", "KASARA", "MUMBAI", "SHIRDI");
    static readonly StandInfo Thane = Stand("THANE", "Thane (Khopat) Bus Stand", "KHOPAT BUS STAND  THANE", 9, 0,
        "NASHIK", "PUNE", "SHIRDI", "BHIWANDI", "KALYAN", "MURBAD", "IGATPURI", "SAMBHAJINAGAR");

    static RouteSpec State(string id, string scene, string from, string to, StandInfo a, StandInfo b, int seed, string road = "State road") => new RouteSpec
    {
        id = id, sceneName = scene, roadName = road, kind = "state", fromCity = from, toCity = to, from = a, to = b,
        shoulder = 1.5f, trafficSpeedScale = 1f, terrainSeed = seed, potholes = true,
    };

    static RouteSpec Rural(string id, string scene, string from, string to, StandInfo a, StandInfo b, int seed) => new RouteSpec
    {
        id = id, sceneName = scene, roadName = "District road", kind = "rural", fromCity = from, toCity = to, from = a, to = b,
        laneWidth = 2.9f, shoulder = 1.0f, trafficSpeedScale = 0.85f, terrainSeed = seed, potholes = true, dhabas = 2,
    };

    static RouteSpec Nh(string id, string scene, string from, string to, StandInfo a, StandInfo b, int seed, string road) => new RouteSpec
    {
        id = id, sceneName = scene, roadName = road, kind = "nh4", fromCity = from, toCity = to, from = a, to = b,
        shoulder = 2.5f, trafficSpeedScale = 1.25f, terrainSeed = seed, lanesPerDir = 2, laneWidth = 3.5f, median = 2.5f, medianType = 1, dhabas = 4,
    };

    public static readonly RouteSpec NagpurWardha = Metro(State("nagpur_wardha", "World_Vidarbha", "Nagpur", "Wardha", Nagpur, Wardha, 0));

    public static readonly RouteSpec NagpurWardhaSamruddhi = Metro(new RouteSpec
    {
        id = "nagpur_wardha_samruddhi", sceneName = "World_Samruddhi", roadName = "Samruddhi Mahamarg", kind = "expressway",
        fromCity = "Nagpur", toCity = "Wardha", from = Nagpur, to = Wardha,
        shoulder = 3f, trafficSpeedScale = 1.55f, terrainSeed = 113,
        lanesPerDir = 3, laneWidth = 3.75f, median = 6f, medianType = 2, edgeBarriers = true, concrete = true, expressway = true, dhabas = 0,
    });

    // the Samruddhi Mahamarg on west from Wardha to the Karanja (Lad) interchange (the same expressway, its own toll
    // plazas and cloverleaf interchanges at both ends, the real streets of Wardha and Karanja at the ends)
    public static readonly RouteSpec WardhaKaranjaSamruddhi = new RouteSpec
    {
        id = "wardha_karanja_samruddhi", sceneName = "World_SamruddhiWardhaKaranja", roadName = "Samruddhi Mahamarg", kind = "expressway",
        fromCity = "Wardha", toCity = "Karanja", from = Wardha, to = Karanja,
        shoulder = 3f, trafficSpeedScale = 1.55f, terrainSeed = 131,
        lanesPerDir = 3, laneWidth = 3.75f, median = 6f, medianType = 2, edgeBarriers = true, concrete = true, expressway = true, dhabas = 0,
    };

    // on west into Marathwada: Karanja (Lad) past the Malegaon and Mehkar interchanges to Jalna, then to Chhatrapati Sambhajinagar
    public static readonly RouteSpec KaranjaJalnaSamruddhi = new RouteSpec
    {
        id = "karanja_jalna_samruddhi", sceneName = "World_SamruddhiKaranjaJalna", roadName = "Samruddhi Mahamarg", kind = "expressway",
        fromCity = "Karanja", toCity = "Jalna", from = Karanja, to = Jalna,
        shoulder = 3f, trafficSpeedScale = 1.55f, terrainSeed = 137,
        lanesPerDir = 3, laneWidth = 3.75f, median = 6f, medianType = 2, edgeBarriers = true, concrete = true, expressway = true, dhabas = 0,
    };
    public static readonly RouteSpec JalnaSambhajinagarSamruddhi = new RouteSpec
    {
        id = "jalna_sambhajinagar_samruddhi", sceneName = "World_SamruddhiJalnaSambhajinagar", roadName = "Samruddhi Mahamarg", kind = "expressway",
        fromCity = "Jalna", toCity = "Sambhajinagar", from = Jalna, to = Sambhajinagar,
        shoulder = 3f, trafficSpeedScale = 1.55f, terrainSeed = 139,
        lanesPerDir = 3, laneWidth = 3.75f, median = 6f, medianType = 2, edgeBarriers = true, concrete = true, expressway = true, dhabas = 0,
    };

    // the last stretches west: past the Shirdi interchange, down to Igatpuri, and through the Kasara ghat tunnels to Thane
    public static readonly RouteSpec SambhajinagarShirdiSamruddhi = Samruddhi("sambhajinagar_shirdi_samruddhi", "World_SamruddhiSambhajinagarShirdi", "Sambhajinagar", "Shirdi", Sambhajinagar, Shirdi, 149);
    public static readonly RouteSpec ShirdiIgatpuriSamruddhi = Samruddhi("shirdi_igatpuri_samruddhi", "World_SamruddhiShirdiIgatpuri", "Shirdi", "Igatpuri", Shirdi, Igatpuri, 151);
    public static readonly RouteSpec IgatpuriThaneSamruddhi = Samruddhi("igatpuri_thane_samruddhi", "World_SamruddhiIgatpuriThane", "Igatpuri", "Thane", Igatpuri, Thane, 157);

    static RouteSpec Samruddhi(string id, string scene, string from, string to, StandInfo a, StandInfo b, int seed) => new RouteSpec
    {
        id = id, sceneName = scene, roadName = "Samruddhi Mahamarg", kind = "expressway", fromCity = from, toCity = to, from = a, to = b,
        shoulder = 3f, trafficSpeedScale = 1.55f, terrainSeed = seed,
        lanesPerDir = 3, laneWidth = 3.75f, median = 6f, medianType = 2, edgeBarriers = true, concrete = true, expressway = true, dhabas = 0,
    };

    public static readonly RouteSpec NagpurAmravati = Nh("nagpur_amravati", "World_NagpurAmravati", "Nagpur", "Amravati", Nagpur, Amravati, 37, "NH 53 (old NH 6)");
    public static readonly RouteSpec WardhaAmravati = State("wardha_amravati", "World_WardhaAmravati", "Wardha", "Amravati", Wardha, Amravati, 71);
    public static readonly RouteSpec NagpurHinganghat = Metro(Nh("nagpur_hinganghat", "World_NagpurHinganghat", "Nagpur", "Hinganghat", Nagpur, Hinganghat, 91, "NH 44 (old NH 7)"));
    public static readonly RouteSpec AmravatiAkola = Nh("amravati_akola", "World_AmravatiAkola", "Amravati", "Akola", Amravati, Akola, 53, "NH 53 (old NH 6)");
    public static readonly RouteSpec AmravatiKaranja = State("amravati_karanja", "World_AmravatiKaranja", "Amravati", "Karanja", Amravati, Karanja, 67, "State road via Badnera");
    public static readonly RouteSpec AkolaWashim = State("akola_washim", "World_AkolaWashim", "Akola", "Washim", Akola, Washim, 61, "NH 161");
    public static readonly RouteSpec KaranjaWashim = State("karanja_washim", "World_KaranjaWashim", "Karanja", "Washim", Karanja, Washim, 83);
    public static readonly RouteSpec WashimRisod = Rural("washim_risod", "World_WashimRisod", "Washim", "Risod", Washim, Risod, 97);
    public static readonly RouteSpec KaranjaManora = Rural("karanja_manora", "World_KaranjaManora", "Karanja", "Manora", Karanja, Manora, 101);

    public static readonly RouteSpec AmravatiChikhaldara = new RouteSpec
    {
        id = "amravati_chikhaldara", sceneName = "World_Melghat", roadName = "Melghat ghat road", kind = "ghat",
        fromCity = "Amravati", toCity = "Chikhaldara", from = Amravati, to = Chikhaldara,
        shoulder = 1.0f, trafficSpeedScale = 0.9f, terrainSeed = 131, potholes = true, ghatClimb = 140f, dhabas = 2,
    };

    public static readonly RouteSpec PuneKhopoli = new RouteSpec
    {
        id = "pune_khopoli", sceneName = "World_PuneKhandala", roadName = "Old Mumbai-Pune highway (Khandala ghat)", kind = "ghat",
        fromCity = "Pune", toCity = "Khopoli", from = Pune, to = Khopoli,
        shoulder = 1.5f, trafficSpeedScale = 1.0f, terrainSeed = 151, ghatClimb = -150f, dhabas = 3,
    };

    static RouteSpec Metro(RouteSpec s) { s.metro = true; return s; }

    public static readonly RouteSpec[] All =
    {
        NagpurWardha, NagpurAmravati, WardhaAmravati, NagpurWardhaSamruddhi, NagpurHinganghat, AmravatiAkola,
        AmravatiKaranja, AkolaWashim, KaranjaWashim, WashimRisod, KaranjaManora, AmravatiChikhaldara, PuneKhopoli, WardhaKaranjaSamruddhi,
        KaranjaJalnaSamruddhi, JalnaSambhajinagarSamruddhi, SambhajinagarShirdiSamruddhi, ShirdiIgatpuriSamruddhi, IgatpuriThaneSamruddhi,
    };
    public static RouteSpec ById(string id) => All.First(r => r.id == id);
}
