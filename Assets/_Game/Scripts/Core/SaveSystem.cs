using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class RouteBest
{
    public string routeId;
    public int score;
    public int stars;
}

/// <summary>One bus in your fleet: how worn it is and what the workshop has fitted.</summary>
[Serializable]
public class BusState
{
    public string id;
    public float condition = 100f;          // 100 = like new; below 50 the engine loses power; below 15 it cannot run a trip
    public int engine, brakes, tyres, comfort;   // workshop upgrade levels, 0..BusCatalog.MaxUpgrade
    public float km;                        // real kilometres driven in service

    public int Level(UpgradeKind k) => k == UpgradeKind.Engine ? engine : k == UpgradeKind.Brakes ? brakes : k == UpgradeKind.Tyres ? tyres : comfort;
    public void SetLevel(UpgradeKind k, int v)
    {
        if (k == UpgradeKind.Engine) engine = v; else if (k == UpgradeKind.Brakes) brakes = v; else if (k == UpgradeKind.Tyres) tyres = v; else comfort = v;
    }
}

[Serializable]
public class SaveData
{
    public int version = 3;
    public int money = BusCatalog.StartingMoney;   // rupees in the wallet (buses, repairs, upgrades)
    public int bestScore;                   // best score on any route
    public int trips;
    public int totalPassengers;
    public int totalEarned;                 // all ticket money ever taken
    public string lastBus = "lalpari";
    public string lastRoute = "nagpur_wardha";
    public int lastService;
    public int lastTime;
    public int lastWeather;
    public List<string> unlocked = new List<string> { "lalpari" };
    public List<RouteBest> bests = new List<RouteBest>();
    public List<BusState> fleet = new List<BusState>();
    // the depot (version 4): crews, extra buses, the timetable and the report book
    public List<StaffMember> staff = new List<StaffMember>();
    public List<string> extraBuses = new List<string>();
    public List<FleetTrip> schedule = new List<FleetTrip>();
    public List<FleetReport> reports = new List<FleetReport>();
    public List<StaffMember> candidates = new List<StaffMember>();
    public string candidatesDay = "";
    public int depotEarned;
    // story mode: chapters finished (the next one is open)
    public int storyDone;
    public int lastMode;
}

/// <summary>Progress, saved as JSON text in PlayerPrefs.</summary>
public static class SaveSystem
{
    public const string Key = "stbus_save_v1";
    static SaveData data;

    public static SaveData Data
    {
        get { if (data == null) Load(); return data; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { data = null; }

    public static void Load()
    {
        data = null;
        try
        {
            if (PlayerPrefs.HasKey(Key)) data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(Key));
        }
        catch (Exception e) { Debug.LogWarning("Save file unreadable, starting fresh: " + e.Message); }
        if (data == null) data = new SaveData();
        if (data.unlocked == null) data.unlocked = new List<string>();
        if (data.bests == null) data.bests = new List<RouteBest>();
        if (data.fleet == null) data.fleet = new List<BusState>();
        Depot(data);
        if (!data.unlocked.Contains("lalpari")) data.unlocked.Add("lalpari");
        data.money = Math.Max(0, data.money);
        bool grant = data.version < 3;
        data.version = 4;                    // older saves load fine: the new fields (bests, fleet, depot) start empty
        if (grant) { data.money += BusCatalog.StartingMoney; Save(); }     // one-time grant when the workshop arrived
    }

    public static RouteBest BestFor(string routeId)
    {
        foreach (var b in Data.bests) if (b.routeId == routeId) return b;
        return null;
    }

    /// <summary>Store the result of a finished trip. Returns true if it is a new best on that route.</summary>
    public static bool RecordTrip(string routeId, int score, int stars, int walletGain, int ticketMoney, int passengers)
    {
        var d = Data;
        d.money = Math.Max(0, d.money + walletGain);
        d.totalEarned += ticketMoney;
        d.totalPassengers += passengers;
        d.trips++;
        if (score > d.bestScore) d.bestScore = score;
        var best = BestFor(routeId);
        bool isBest = best == null || score > best.score;
        if (best == null) { best = new RouteBest { routeId = routeId }; d.bests.Add(best); }
        if (isBest) { best.score = score; best.stars = stars; }
        Save();
        return isBest;
    }

    public static void Save()
    {
        string json = JsonUtility.ToJson(Data);
        PlayerPrefs.SetString(Key, json);
        PlayerPrefs.Save();
        CloudSave.Push(json);                   // Google Play copy, if signed in
    }

    /// <summary>Takes over a whole save (from Google Play) and stores it on the phone.</summary>
    public static void Replace(SaveData d)
    {
        if (d == null) return;
        data = d;
        if (data.unlocked == null) data.unlocked = new List<string> { "lalpari" };
        if (data.bests == null) data.bests = new List<RouteBest>();
        if (data.fleet == null) data.fleet = new List<BusState>();
        Depot(data);
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    static void Depot(SaveData d)
    {
        if (d.staff == null) d.staff = new List<StaffMember>();
        if (d.extraBuses == null) d.extraBuses = new List<string>();
        if (d.schedule == null) d.schedule = new List<FleetTrip>();
        if (d.reports == null) d.reports = new List<FleetReport>();
        if (d.candidates == null) d.candidates = new List<StaffMember>();
        if (d.candidatesDay == null) d.candidatesDay = "";
    }

    public static bool IsUnlocked(string busId) => Data.unlocked.Contains(busId);

    // ------------------------------------------------------------------ fleet: condition, repairs, upgrades

    public static BusState StateOf(string busId)
    {
        foreach (var b in Data.fleet) if (b.id == busId) return b;
        var s = new BusState { id = busId };
        Data.fleet.Add(s);
        return s;
    }

    public static int RepairCost(BusOption bus)
    {
        var s = StateOf(bus.id);
        return Mathf.CeilToInt(Mathf.Max(0f, 100f - s.condition) * BusCatalog.RepairPerPercent(bus) / 10f) * 10;
    }

    /// <summary>Repairs as much as the wallet allows (all of it if you can afford it). Returns the money spent.</summary>
    public static int Repair(BusOption bus)
    {
        var s = StateOf(bus.id);
        int full = RepairCost(bus);
        if (full <= 0 || Data.money <= 0) return 0;
        int spend = Math.Min(full, Data.money);
        s.condition = spend >= full ? 100f : Mathf.Min(100f, s.condition + spend / BusCatalog.RepairPerPercent(bus));
        Data.money -= spend;
        Save();
        return spend;
    }

    public static bool TryUpgrade(BusOption bus, UpgradeKind kind)
    {
        var s = StateOf(bus.id);
        int lvl = s.Level(kind);
        if (lvl >= BusCatalog.MaxUpgrade) return false;
        int cost = BusCatalog.UpgradeCost(bus, kind, lvl + 1);
        if (Data.money < cost) return false;
        Data.money -= cost;
        s.SetLevel(kind, lvl + 1);
        Save();
        return true;
    }

    /// <summary>After a trip (or when leaving one): the bus's new condition and the distance driven.</summary>
    public static void RecordWear(string busId, float condition, float km)
    {
        var s = StateOf(busId);
        s.condition = Mathf.Clamp(condition, 0f, 100f);
        s.km += Mathf.Max(0f, km);
        Save();
    }

    /// <summary>Spend money to unlock a bus. Returns false if it costs more than you have.</summary>
    public static bool TryUnlock(BusOption bus)
    {
        if (IsUnlocked(bus.id)) return true;
        if (Data.money < bus.price) return false;
        Data.money -= bus.price;
        Data.unlocked.Add(bus.id);
        Save();
        return true;
    }

    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(Key);
        data = null;
    }
}
