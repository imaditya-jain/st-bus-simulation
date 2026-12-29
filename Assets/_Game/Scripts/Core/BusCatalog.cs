using System.Collections.Generic;
using UnityEngine;

public enum UpgradeKind { Engine, Brakes, Tyres, Comfort }

public class BusOption
{
    public string id, name, style, fareId;
    public int seats;
    public int price;                 // rupees to unlock (0 = free)
    public Color body, accent;        // placeholder paint until the real models are in
    public string[] services;         // services this bus can run; the first is the default
    public float speedScale = 1f;     // top speed vs the base bus
    public float torqueScale = 1f;    // pull away vs the base bus
    public float cabinNoise = 1f;     // 1 = open windows; AC coaches are quieter inside
}

public class RouteInfo
{
    public string id, name;
    public float km;
    public string finalStopId;        // stop that ends the trip
    public string fromId;             // stand the trip starts from
    public string scene;              // game scene built for this route
    public string info;               // road type and the stops on the way, shown in the menu
    public string road;               // real road name (NH 53, Samruddhi Mahamarg, ...)
    public bool available;
    public float busMinutes;          // how long the real bus journey takes (sets the clock speed in Auto)
    public int unlockTrips;           // trips you must have finished before this route opens
    public string region;             // Nagpur, Wardha, Amravati, Washim, Melghat, Pune
    public float driveKm;             // the game road's own length (the real road shortened): what the bus is really driven
    public bool Unlocked => unlockTrips <= SaveSystem.Data.trips;
    /// <summary>The kilometres the player drives (the speedometer's), or the real road's when a route has no plan length.</summary>
    public float DriveKm => driveKm > 0.1f ? driveKm : km / 4f;
    /// <summary>About how long the drive takes in the game: the road at a bus's typical 42 km/h, plus the stand and the stops.</summary>
    public float DriveMinutes => DriveKm / 42f * 60f + 4f;
    /// <summary>"20 km · about 33 min" for the route cards: the distance and time of the drive itself (the card had shown
    /// the real road's 82 km and its 2 h 10 m bus journey, four times what the player drives).</summary>
    public string DriveText => $"{DriveKm:0} km  •  about {Mathf.RoundToInt(DriveMinutes)} min";
}

/// <summary>The buses, services and routes the menu offers. Seat counts are placeholders to tune.</summary>
public static class BusCatalog
{
    public const string Ordinary = "Ordinary", SemiFast = "Semi-fast", NonStop = "Non-stop";

    public static readonly BusOption[] Buses =
    {
        new BusOption { id = "lalpari",   name = "Lalpari",    style = "Red/yellow ordinary", fareId = "ordinary",   seats = 44, price = 0, speedScale = 0.90f, torqueScale = 0.95f, cabinNoise = 1.0f,
                        body = new Color(0.86f, 0.19f, 0.09f), accent = new Color(0.97f, 0.76f, 0.10f), services = new[] { Ordinary } },   // MSRTC vermilion, yellow
        new BusOption { id = "hirkani",   name = "Hirkani",    style = "Semi-luxury",         fareId = "hirkani",    seats = 40, price = 2000, speedScale = 1.00f, torqueScale = 1.00f, cabinNoise = 0.85f,
                        body = new Color(0.96f, 0.96f, 0.97f), accent = new Color(0.78f, 0.3f, 0.72f), services = new[] { SemiFast } },       // white, magenta
        new BusOption { id = "shivshahi", name = "Shivshahi",  style = "AC seater",           fareId = "shivshahi",  seats = 40, price = 4500, speedScale = 1.05f, torqueScale = 1.05f, cabinNoise = 0.60f,
                        body = new Color(0.95f, 0.95f, 0.94f), accent = new Color(0.86f, 0.24f, 0.1f), services = new[] { SemiFast } },     // white, the orange-red swoosh
        new BusOption { id = "shivai",    name = "Shivai",     style = "Electric AC",         fareId = "shivai",     seats = 40, price = 6500, speedScale = 1.00f, torqueScale = 1.20f, cabinNoise = 0.45f,
                        body = new Color(0.95f, 0.95f, 0.95f), accent = new Color(0.36f, 0.86f, 0.28f), services = new[] { NonStop, SemiFast } },   // white, bright green
        new BusOption { id = "shayanyaan", name = "Shayanyaan", style = "Sleeper",            fareId = "shayanyaan", seats = 30, price = 8000, speedScale = 1.00f, torqueScale = 1.00f, cabinNoise = 0.70f,
                        body = new Color(0.8f, 0.92f, 0.95f), accent = new Color(0.78f, 0.3f, 0.72f), services = new[] { NonStop } },      // pale sky blue, magenta
        new BusOption { id = "shivneri",  name = "Shivneri",   style = "AC premium",          fareId = "shivneri",   seats = 43, price = 10000, speedScale = 1.10f, torqueScale = 1.10f, cabinNoise = 0.55f,
                        body = new Color(0.58f, 0.84f, 0.93f), accent = new Color(0.96f, 0.97f, 0.98f), services = new[] { NonStop } },      // sky blue, white
    };

    /// <summary>The routes, made from real map data by tools/fetch_real.py and tools/gen_routes.py (RouteData.cs).</summary>
    public static RouteInfo[] Routes => RouteData.Routes;

    public static BusOption Get(string id)
    {
        if (id != null && id.Contains("#")) id = id.Substring(0, id.IndexOf('#'));      // an extra bus of the depot ("lalpari#2")
        foreach (var b in Buses) if (b.id == id) return b;
        return Buses[0];
    }

    public static RouteInfo GetRoute(string id)
    {
        foreach (var r in Routes) if (r.id == id) return r;
        return Routes[0];
    }

    /// <summary>Ordinary stops everywhere; semi-fast and non-stop serve only the city stands, not village stops.</summary>
    public static bool Serves(string service, BusStop stop) => Serves(service, stop.villageStop);
    public static bool Serves(string service, bool villageStop) => service == Ordinary || !villageStop;

    // ---- workshop -------------------------------------------------------------------------

    public const string DeveloperCredit = "Developed by Aditya Nitin Burse (Jain)";
    /// <summary>The developer's LinkedIn profile, opened from the credits (empty = no button).</summary>
    public const string DeveloperLinkedIn = "";

    public const int MaxUpgrade = 3;
    /// <summary>Driver's pay per real km of a completed trip (x1.25 when on time), on top of tickets and the score bonus.</summary>
    public const float AllowancePerKm = 9f;
    /// <summary>Money every new player (and every older save, once) starts with, enough for a first repair or upgrade.</summary>
    public const int StartingMoney = 2500;
    /// <summary>A bus below this condition must be repaired before it can run a trip.</summary>
    public const float MinConditionToDrive = 15f;
    public static readonly string[] UpgradeNames = { "ENGINE", "BRAKES", "TYRES", "COMFORT" };
    public static readonly string[] UpgradeInfo =
    {
        "+6% pull and +3% top speed per level",
        "+12% braking per level",
        "+6% grip per level (rain too)",
        "+10% passengers per level, quieter cabin",
    };

    /// <summary>Rupees to repair one percent of condition: bigger, dearer buses cost more to fix.</summary>
    public static float RepairPerPercent(BusOption b) => 12f + b.price / 500f;

    public static int UpgradeCost(BusOption b, UpgradeKind k, int toLevel)
    {
        float baseCost = 700f + b.price * 0.12f;
        float kind = k == UpgradeKind.Engine ? 1.3f : k == UpgradeKind.Comfort ? 1.1f : 1f;
        return Mathf.RoundToInt(baseCost * kind * toLevel / 50f) * 50;
    }

    public static float TorqueBoost(int level) => 1f + 0.06f * level;
    public static float SpeedBoost(int level) => 1f + 0.03f * level;
    public static float BrakeBoost(int level) => 1f + 0.12f * level;
    public static float GripBoost(int level) => 1f + 0.06f * level;
    public static float DemandBoost(int level) => 1f + 0.10f * level;

    /// <summary>Condition lost per real kilometre (tyres, brakes, engine wear) and per crash.</summary>
    public const float WearPerKm = 0.06f;
    public static float CrashDamage(float impactKmh) => Mathf.Clamp(3f + (impactKmh - 6f) * 0.4f, 3f, 35f);

    /// <summary>Driving time allowed (game minutes, not counting time at stops): 110 / 95 / 85 min for 78 km, scaled by distance.</summary>
    public static float ScheduledMinutes(string service, float km)
    {
        float per78 = service == Ordinary ? 110f : service == SemiFast ? 95f : 85f;
        return per78 * km / 78f;
    }
}

/// <summary>What the main menu chose, read by the game scene.</summary>
/// <summary>
/// A long journey over the connected network: routes driven one after another, each ending at the stand the next one
/// starts from (Nagpur → Amravati → Karanja (Lad)). The result screen of each leg offers "Continue to ...".
/// </summary>
public class Journey
{
    public string[] legs;
    public string name, info;
    public float km;

    /// <summary>Every two- and three-leg chain of the available routes (each leg starting where the last one ended).</summary>
    public static List<Journey> All()
    {
        var list = new List<Journey>();
        var routes = System.Array.FindAll(BusCatalog.Routes, r => r.available);
        foreach (var a in routes)
            foreach (var b in routes)
            {
                if (b.fromId != a.finalStopId || b.finalStopId == a.fromId || b.id == a.id) continue;
                list.Add(Make(a, b));
                foreach (var c in routes)
                    if (c.fromId == b.finalStopId && c.finalStopId != a.fromId && c.finalStopId != b.fromId && c.id != a.id && c.id != b.id) list.Add(Make(a, b, c));
            }
        list.Sort((x, y) => x.km.CompareTo(y.km));
        return list;
    }

    static Journey Make(params RouteInfo[] legs)
    {
        string Name(RouteInfo r, int part) { var p = r.name.Split('→'); return p.Length > part ? p[part].Trim() : r.name; }
        var via = new List<string>();
        for (int i = 0; i < legs.Length - 1; i++) via.Add(Name(legs[i], 1));
        float km = 0f; foreach (var r in legs) km += r.km;
        return new Journey
        {
            legs = System.Array.ConvertAll(legs, r => r.id), km = km,
            name = $"{Name(legs[0], 0)} → {Name(legs[legs.Length - 1], 1)}",
            info = $"{legs.Length} legs via {string.Join(", ", via)}",
        };
    }

    public bool Unlocked { get { foreach (var id in legs) if (!BusCatalog.GetRoute(id).Unlocked) return false; return true; } }
}

public static class SessionConfig
{
    /// <summary>Duty: the career (timetable, passengers, duty missions, pay and score). FreeDrive: just drive - no timetable,
    /// no duty, no score; only the ticket money minus diesel and fines is kept. Story: a chapter of the story (Story).</summary>
    public enum PlayMode { Duty, FreeDrive, Story }
    public static PlayMode Mode = PlayMode.Duty;
    /// <summary>The story chapter being played (Story mode), -1 none.</summary>
    public static int Chapter = -1;
    public static string BusId = "lalpari";
    public static string RouteId = "nagpur_wardha";
    /// <summary>The journey being driven (null for a single route) and which leg of it this trip is.</summary>
    public static string[] JourneyLegs;
    public static int JourneyLeg;
    public static bool HasNextLeg => JourneyLegs != null && JourneyLeg < JourneyLegs.Length - 1;
    public static int ServiceIndex;
    /// <summary>A hired conductor riding with you (FleetSystem staff id), or null.</summary>
    public static string ConductorId;
    /// <summary>True while a trip scene is being played (the depot will not send that bus out).</summary>
    public static bool InTrip;
    public static int TimeOfDay;           // index into StartHours
    public static int Weather;             // WeatherKind: 0 clear, 1 rain, 2 heavy rain
    public static readonly string[] WeatherNames = { "Clear", "Rain", "Heavy rain" };

    public const int Live = 4;              // TimeOfDay = Live: the game clock follows the phone's own clock
    public static readonly float[] StartHours = { 7.5f, 14f, 17.5f, 21f };
    public static readonly string[] TimeNames = { "Morning 07:30", "Afternoon 14:00", "Evening 17:30", "Night 21:00", "Live clock" };
    public static bool IsLive => TimeOfDay == Live;

    public static float StartHour
    {
        get
        {
            if (IsLive) { var n = System.DateTime.Now; return n.Hour + n.Minute / 60f + n.Second / 3600f; }
            return StartHours[Mathf.Clamp(TimeOfDay, 0, StartHours.Length - 1)];
        }
    }
}
