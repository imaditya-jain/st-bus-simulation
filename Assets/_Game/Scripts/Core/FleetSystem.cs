using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A hired driver or conductor.</summary>
[Serializable]
public class StaffMember
{
    public string id, name;
    public int role;                 // 0 driver, 1 conductor
    public int skill = 2;            // 1..5 stars: drivers are safer and quicker, conductors sell more tickets
    public int wage;                 // rupees per trip
    public int trips;
    public float km;
    public bool RoleDriver => role == 0;
}

/// <summary>A trip the depot runs with a hired crew.</summary>
[Serializable]
public class FleetTrip
{
    public string id, routeId, busId, driverId, conductorId;
    public int departHour = 8;       // the hour (game clock of the depot, IST) the bus leaves
    public bool daily = true;
    public int status;               // 0 waiting to leave, 1 on the road, 2 finished (one-off)
    public long startedUtc;          // DateTime ticks when it left
    public long nextUtc;             // DateTime ticks of the next departure
    public float realMinutes;        // how long it takes (real time)
}

/// <summary>One line of the depot's report book.</summary>
[Serializable]
public class FleetReport
{
    public long whenUtc;
    public string text;
    public int revenue, costs, profit;
}

/// <summary>
/// The depot: your buses run trips with hired crews while you play (and while the game is closed). A crew trip takes a
/// tenth of the real journey time (Nagpur - Amravati about 25 minutes); it earns the real fares for the passengers it
/// carries (how full depends on the conductor, the bus's comfort and condition and the hour), pays diesel, tolls and the
/// crew's wages, wears the bus by the kilometre, and now and then (more with a new driver) has a scrape that costs a repair.
/// Everything is saved with the rest of the progress.
/// </summary>
public static class FleetSystem
{
    public const float TimeScale = 10f;                     // a crew trip takes realMinutes = journey / TimeScale
    public const float DieselPerKm = 24f;                   // about 4 km per litre at ₹95 a litre
    public const int MaxStaff = 24;

    static readonly string[] First = { "Sunil", "Ganesh", "Prakash", "Rajesh", "Santosh", "Vijay", "Anil", "Ramesh", "Sachin", "Mahesh", "Dnyaneshwar",
                                       "Vitthal", "Sanjay", "Ashok", "Nitin", "Pandurang", "Dattatray", "Mangesh", "Kailas", "Sharad", "Sunita", "Manisha", "Kavita", "Vaishali" };
    static readonly string[] Last = { "Patil", "Deshmukh", "Jadhav", "Pawar", "Shinde", "Kale", "Wankhede", "Thakre", "Ingle", "Gawande", "Raut", "Bhoyar",
                                      "Wagh", "Chavan", "More", "Kadam", "Bodkhe", "Meshram", "Kulkarni", "Dhole" };

    public static event Action<string> Notice;

    // ------------------------------------------------------------------ data

    public static List<StaffMember> Staff => SaveSystem.Data.staff;
    public static List<FleetTrip> Schedule => SaveSystem.Data.schedule;
    public static List<FleetReport> Reports => SaveSystem.Data.reports;

    public static StaffMember Person(string id) => string.IsNullOrEmpty(id) ? null : Staff.Find(s => s.id == id);

    /// <summary>Every bus you own: one of each unlocked type plus the extra ones bought for the depot ("type#n").</summary>
    public static List<string> OwnedBuses()
    {
        var list = new List<string>(SaveSystem.Data.unlocked);
        foreach (var b in SaveSystem.Data.extraBuses) list.Add(b);
        return list;
    }

    public static string BusLabel(string busId)
    {
        var o = BusCatalog.Get(busId);
        int hash = busId.IndexOf('#');
        return hash < 0 ? o.name : $"{o.name} {busId.Substring(hash + 1)}";
    }

    public static FleetTrip TripOfBus(string busId) => Schedule.Find(t => t.busId == busId && t.status == 1);
    public static FleetTrip TripOfPerson(string id) => Schedule.Find(t => t.status == 1 && (t.driverId == id || t.conductorId == id));
    public static bool BusBusy(string busId) => TripOfBus(busId) != null;
    public static bool PersonBusy(string id) => TripOfPerson(id) != null;

    // ------------------------------------------------------------------ hiring

    /// <summary>Today's job seekers (three drivers, three conductors), new each real day.</summary>
    public static List<StaffMember> Candidates()
    {
        var d = SaveSystem.Data;
        string today = DateTime.Now.ToString("yyyyMMdd");
        if (d.candidatesDay != today || d.candidates == null || d.candidates.Count == 0)
        {
            d.candidatesDay = today;
            d.candidates = new List<StaffMember>();
            var rnd = new System.Random(today.GetHashCode());
            for (int k = 0; k < 6; k++)
            {
                int role = k < 3 ? 0 : 1;
                int skill = 1 + rnd.Next(5);
                d.candidates.Add(new StaffMember
                {
                    id = "s" + today + k, role = role, skill = skill,
                    name = First[rnd.Next(First.Length)] + " " + Last[rnd.Next(Last.Length)],
                    wage = (role == 0 ? 260 : 170) + skill * (role == 0 ? 90 : 55),
                });
            }
            SaveSystem.Save();
        }
        return d.candidates;
    }

    public static int HireFee(StaffMember s) => s.wage * 3;

    public static bool Hire(StaffMember s)
    {
        if (Staff.Count >= MaxStaff || Person(s.id) != null) return false;
        int fee = HireFee(s);
        if (SaveSystem.Data.money < fee) return false;
        SaveSystem.Data.money -= fee;
        Staff.Add(s);
        SaveSystem.Data.candidates.Remove(s);
        SaveSystem.Save();
        return true;
    }

    public static bool Fire(StaffMember s)
    {
        if (PersonBusy(s.id)) return false;
        Staff.Remove(s);
        foreach (var t in Schedule) { if (t.driverId == s.id) t.driverId = null; if (t.conductorId == s.id) t.conductorId = null; }
        if (SessionConfig.ConductorId == s.id) SessionConfig.ConductorId = null;
        SaveSystem.Save();
        return true;
    }

    // ------------------------------------------------------------------ buses

    public static int ExtraBusPrice(BusOption o) => Mathf.Max(3000, o.price);

    public static bool BuyBus(BusOption o)
    {
        int price = ExtraBusPrice(o);
        if (SaveSystem.Data.money < price) return false;
        SaveSystem.Data.money -= price;
        int n = 2;
        foreach (var b in SaveSystem.Data.extraBuses) if (b.StartsWith(o.id + "#")) n++;
        SaveSystem.Data.extraBuses.Add(o.id + "#" + n);
        if (!SaveSystem.Data.unlocked.Contains(o.id)) SaveSystem.Data.unlocked.Add(o.id);
        SaveSystem.Save();
        return true;
    }

    // ------------------------------------------------------------------ scheduling

    /// <summary>The next time (UTC) the depot clock shows `hour`: the depot runs on Indian time.</summary>
    static DateTime NextDeparture(int hour, DateTime nowUtc)
    {
        var ist = nowUtc.AddHours(5.5);
        var dep = new DateTime(ist.Year, ist.Month, ist.Day, Mathf.Clamp(hour, 0, 23), 0, 0);
        if (dep <= ist) dep = dep.AddDays(1);
        return dep.AddHours(-5.5);
    }

    public static string Add(string routeId, string busId, string driverId, string conductorId, int hour, bool daily, bool leaveNow)
    {
        var route = BusCatalog.GetRoute(routeId);
        if (route == null || !route.Unlocked) return "That route is not open yet.";
        if (string.IsNullOrEmpty(busId)) return "Choose a bus.";
        if (Person(driverId) == null) return "Choose a driver (hire one in STAFF).";
        if (SaveSystem.StateOf(busId).condition < BusCatalog.MinConditionToDrive) return "That bus needs repairs in the garage first.";
        var t = new FleetTrip
        {
            id = "t" + DateTime.UtcNow.Ticks, routeId = routeId, busId = busId, driverId = driverId, conductorId = conductorId,
            departHour = hour, daily = daily, realMinutes = Mathf.Max(3f, route.busMinutes / TimeScale),
            nextUtc = (leaveNow ? DateTime.UtcNow : NextDeparture(hour, DateTime.UtcNow)).Ticks,
        };
        Schedule.Add(t);
        SaveSystem.Save();
        Tick();
        return null;
    }

    public static void Cancel(FleetTrip t)
    {
        if (t.status == 1) { t.daily = false; return; }        // a bus on the road finishes its trip first
        Schedule.Remove(t);
        SaveSystem.Save();
    }

    // ------------------------------------------------------------------ simulation

    /// <summary>Starts the trips that are due and finishes the ones that have arrived. Safe to call often.</summary>
    public static void Tick()
    {
        var d = SaveSystem.Data;
        if (d.schedule == null) return;
        var now = DateTime.UtcNow;
        bool changed = false;
        foreach (var t in d.schedule.ToArray())
        {
            if (t.status == 1 && now.Ticks >= t.startedUtc + TimeSpan.FromMinutes(t.realMinutes).Ticks) { Finish(t); changed = true; }
            if (t.status == 0 && now.Ticks >= t.nextUtc)
            {
                // the bus and the crew must be free (and the bus roadworthy); otherwise it waits for them
                bool playerHasBus = SessionConfig.InTrip && SessionConfig.BusId == t.busId;
                if (BusBusy(t.busId) || playerHasBus || PersonBusy(t.driverId) || (!string.IsNullOrEmpty(t.conductorId) && PersonBusy(t.conductorId))) continue;
                if (Person(t.driverId) == null) continue;
                if (SaveSystem.StateOf(t.busId).condition < BusCatalog.MinConditionToDrive)
                {
                    if (!t.daily) { t.status = 2; Report($"{BusLabel(t.busId)} could not leave: needs repairs", 0, 0); }
                    else t.nextUtc = NextDeparture(t.departHour, now).Ticks;
                    changed = true; continue;
                }
                t.status = 1; t.startedUtc = now.Ticks; changed = true;
                Notice?.Invoke($"{BusLabel(t.busId)} left for {BusCatalog.GetRoute(t.routeId)?.name}");
            }
        }
        if (changed) SaveSystem.Save();
    }

    static void Finish(FleetTrip t)
    {
        var route = BusCatalog.GetRoute(t.routeId);
        var bus = BusCatalog.Get(t.busId);
        var state = SaveSystem.StateOf(t.busId);
        var driver = Person(t.driverId);
        var conductor = Person(t.conductorId);
        var rnd = new System.Random((int)(t.startedUtc & 0x7fffffff));
        float km = route != null ? route.km : 100f;

        // passengers: how full the bus runs
        float load = 0.48f + (conductor != null ? 0.05f * conductor.skill : 0f) + 0.04f * state.comfort
                     - (state.condition < 50f ? 0.12f : 0f) + (float)rnd.NextDouble() * 0.15f;
        load = Mathf.Clamp(load, 0.25f, 0.98f);
        int seats = bus.seats;
        int pax = Mathf.RoundToInt(seats * load * 1.35f);         // people get on and off on the way: more journeys than seats
        int fare = FareTable.Adult(bus.fareId, km * 0.55f);        // the average passenger rides about half the route
        int revenue = pax * fare;
        if (conductor == null) revenue = Mathf.RoundToInt(revenue * 0.82f);     // the driver collects fares: slower, some slip away
        int diesel = Mathf.RoundToInt(km * DieselPerKm * (bus.id == "shivai" ? 0.45f : 1f));   // the electric Shivai charges instead
        int toll = route != null && (route.road.StartsWith("NH") || route.road.Contains("Samruddhi")) ? Mathf.RoundToInt(km * 2.6f) : 0;
        int wages = (driver != null ? driver.wage : 0) + (conductor != null ? conductor.wage : 0);
        int costs = diesel + toll + wages;
        string extra = "";
        // wear, and a scrape now and then (less with a skilled driver)
        float wear = km * BusCatalog.WearPerKm * (1.25f - 0.08f * (driver != null ? driver.skill : 1));
        state.condition = Mathf.Max(0f, state.condition - wear);
        if (rnd.NextDouble() < 0.14 - 0.025 * (driver != null ? driver.skill : 1))
        {
            float dmg = 6f + (float)rnd.NextDouble() * 10f;
            state.condition = Mathf.Max(0f, state.condition - dmg);
            extra = " · minor accident, bus damaged";
        }
        state.km += km;
        if (driver != null) { driver.trips++; driver.km += km; if (driver.trips % 15 == 0 && driver.skill < 5) { driver.skill++; driver.wage += 60; extra += $" · {driver.name} is now {driver.skill}-star"; } }
        if (conductor != null) { conductor.trips++; conductor.km += km; if (conductor.trips % 15 == 0 && conductor.skill < 5) { conductor.skill++; conductor.wage += 35; } }
        int profit = revenue - costs;
        SaveSystem.Data.money = Math.Max(0, SaveSystem.Data.money + profit);
        SaveSystem.Data.depotEarned += profit;
        Report($"{BusLabel(t.busId)} · {route?.name} · {pax} passengers · driver {driver?.name ?? "-"}{(conductor != null ? ", conductor " + conductor.name : "")}{extra}", revenue, costs);
        Notice?.Invoke($"{BusLabel(t.busId)} arrived: {(profit >= 0 ? "+" : "−")}₹{Mathf.Abs(profit):N0}");
        if (t.daily) { t.status = 0; t.nextUtc = NextDeparture(t.departHour, DateTime.UtcNow).Ticks; }
        else t.status = 2;
    }

    /// <summary>The player's own trip goes into the same report book as the crews' (it had listed only hired crews' trips,
    /// so the book stayed empty after the player's own runs).</summary>
    public static void ReportOwnTrip(string routeName, int passengers, int stars, int revenue, int costs, bool freeDrive)
    {
        Report($"Your trip · {routeName} · {passengers} passengers · {(freeDrive ? "free drive" : stars + "/3 stars")}", revenue, Math.Max(0, costs));
    }

    static void Report(string text, int revenue, int costs)
    {
        var r = SaveSystem.Data.reports;
        r.Insert(0, new FleetReport { whenUtc = DateTime.UtcNow.Ticks, text = text, revenue = revenue, costs = costs, profit = revenue - costs });
        if (r.Count > 40) r.RemoveRange(40, r.Count - 40);
    }

    /// <summary>"in 12 min", "on the road, 8 min left".</summary>
    public static string Status(FleetTrip t)
    {
        var now = DateTime.UtcNow.Ticks;
        if (t.status == 1)
        {
            float left = Mathf.Max(0f, t.realMinutes - (float)TimeSpan.FromTicks(now - t.startedUtc).TotalMinutes);
            return $"ON THE ROAD · arrives in {Mathf.CeilToInt(left)} min";
        }
        if (t.status == 2) return "FINISHED";
        float wait = (float)TimeSpan.FromTicks(t.nextUtc - now).TotalMinutes;
        return wait <= 0f ? "WAITING FOR THE BUS / CREW" : wait < 120f ? $"LEAVES IN {Mathf.CeilToInt(wait)} min" : $"LEAVES AT {t.departHour:00}:00";
    }
}

/// <summary>Keeps the depot running in every scene (ticks every few seconds), and catches up after the game was closed.</summary>
public class FleetTicker : MonoBehaviour
{
    float timer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<FleetTicker>() != null) return;
        var go = new GameObject("FleetTicker");
        DontDestroyOnLoad(go);
        go.AddComponent<FleetTicker>();
    }

    void Start() { FleetSystem.Tick(); }

    void Update()
    {
        timer -= Time.unscaledDeltaTime;
        if (timer > 0f) return;
        timer = 5f;
        FleetSystem.Tick();
    }

    void OnApplicationPause(bool paused) { if (!paused) FleetSystem.Tick(); }
}
