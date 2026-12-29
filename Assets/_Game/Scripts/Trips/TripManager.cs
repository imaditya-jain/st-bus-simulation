using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Runs passengers and tickets for one trip. When a stop is served: people going here get off, then
/// waiting people get on, about one per second, only to stops this bus serves in its current direction,
/// limited by free seats. Each boarding passenger pays the real fare for the distance they ride.
/// </summary>
public class TripManager : MonoBehaviour
{
    public BusController bus;
    public BusDoors doors;
    public BusSeats seats;
    public RoadPath road;
    public PassengerFactory factory;
    public string serviceId = "ordinary";       // key in fares.json; Ordinary serves every stop
    public float secondsPerPassenger = 1f;
    [Range(0f, 1.5f)] public float demandScale = 1f;

    public int Earnings { get; private set; }
    public int TotalBoarded { get; private set; }
    public string LastServedId { get; private set; }
    public float DwellMinutes { get; private set; }     // game minutes spent serving stops (not counted against the timetable)
    public int OnBoard => onboard.Count;
    /// <summary>The passengers on board (a hotel halt sends them in for a meal and back).</summary>
    public IReadOnlyList<PassengerAgent> Passengers => onboard;
    public int Capacity => seats != null ? seats.capacity : 0;
    public int SeatsFree => seats != null ? seats.Free : 0;

    // the stop being served right now (for the boarding panel)
    public string ServingId { get; private set; }
    public int ServingOff { get; private set; }
    public int ServingOffDone { get; private set; }
    public int ServingOn { get; private set; }
    public int ServingOnDone { get; private set; }

    /// <summary>People on board who get off at this stop, and people waiting there for a stop this bus goes to.</summary>
    public void CountsAt(string stopId, out int gettingOff, out int waiting)
    {
        gettingOff = 0; waiting = 0;
        foreach (var p in onboard) if (p != null && p.destId == stopId) gettingOff++;
        var s = stops.FirstOrDefault(x => x.id == stopId);
        if (s == null) return;
        int dir = s.index == stops.Count - 1 ? -1 : s.index == 0 ? +1 : direction;
        foreach (var p in s.waiting)
            if (p != null && p.mode == PassengerAgent.Mode.Waiting && (dir > 0 ? p.destIndex > s.index : p.destIndex < s.index)) waiting++;
    }
    public IReadOnlyList<string> Log => log;
    public event Action Changed;
    public event Action StopFinished;       // a stop has been fully served (people off and on)

    class StopInfo
    {
        public string id, name;
        public int order, index, population;
        public float km;                                   // real km from the road start
        public List<BusStop> zones = new List<BusStop>();
        public List<Transform> wait = new List<Transform>();
        public Transform exit;
        public List<PassengerAgent> waiting = new List<PassengerAgent>();
    }

    readonly List<StopInfo> stops = new List<StopInfo>();
    readonly List<PassengerAgent> onboard = new List<PassengerAgent>();
    readonly List<string> log = new List<string>();
    int direction = +1;
    bool serving;

    // ------------------------------------------------------------------ setup

    void Start()
    {
        if (bus == null) bus = FindAnyObjectByType<BusController>();
        if (doors == null) doors = bus.GetComponent<BusDoors>();
        if (seats == null) seats = bus.GetComponent<BusSeats>();
        if (road == null) road = FindAnyObjectByType<RoadPath>();
        if (factory == null) factory = FindAnyObjectByType<PassengerFactory>();

        demandScale *= GameSettings.PassengerScale;
        BuildStops();
        foreach (var s in stops) SpawnWaiting(s);
        BusStop.Served += OnServed;
    }

    void OnDestroy() { BusStop.Served -= OnServed; }

    void BuildStops()
    {
        var map = new Dictionary<string, StopInfo>();
        foreach (var z in FindObjectsByType<BusStop>())
        {
            if (!map.TryGetValue(z.stopId, out var info))
            {
                info = new StopInfo { id = z.stopId, name = z.displayName, order = z.order, population = z.population };
                float metres = road != null ? road.DistanceAlong(z.transform.position) : 0f;
                info.km = road != null ? road.MetresToKm(metres) : 0f;
                map[z.stopId] = info;
            }
            info.zones.Add(z);
            if (z.waitPoints != null) info.wait.AddRange(z.waitPoints.Where(w => w != null));
            if (z.exitPoint != null) info.exit = z.exitPoint;
        }
        stops.AddRange(map.Values.OrderBy(s => s.order));
        for (int i = 0; i < stops.Count; i++) stops[i].index = i;
    }

    // ------------------------------------------------------------------ demand

    static float TimeFactor(float hour)
    {
        if (hour >= 6f && hour < 10f) return 1.0f;      // morning peak
        if (hour >= 10f && hour < 16f) return 0.7f;
        if (hour >= 16f && hour < 20f) return 1.0f;     // evening peak
        if (hour >= 20f && hour < 23f) return 0.4f;
        return 0.2f;
    }

    /// <summary>Stop indices a passenger waiting at `from` may want, given the bus is heading `dir`.</summary>
    List<StopInfo> Reachable(StopInfo from, int dir)
    {
        if (from.index == stops.Count - 1) dir = -1;     // end of the line: the next run goes back
        if (from.index == 0) dir = +1;
        return stops.Where(s => dir > 0 ? s.index > from.index : s.index < from.index).ToList();
    }

    void SpawnWaiting(StopInfo s)
    {
        if (s.wait.Count == 0 || factory == null) return;
        var targets = Reachable(s, direction);
        if (targets.Count == 0) return;

        float expected = s.population * 1.6f * TimeFactor(GameClock.CurrentHour) * demandScale;
        int count = Mathf.RoundToInt(expected * UnityEngine.Random.Range(0.7f, 1.1f));
        count = Mathf.Max(count, Mathf.Min(targets.Count, 4) + 1);      // somebody always waits, and every stop ahead gets someone
        for (int i = 0; i < count; i++)
        {
            var point = s.wait[UnityEngine.Random.Range(0, s.wait.Count)];
            var pos = point.position + new Vector3(UnityEngine.Random.Range(-0.7f, 0.7f), 0f, UnityEngine.Random.Range(-1.2f, 1.2f));
            var p = factory.Create(pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), UnityEngine.Random.value < 0.12f);

            // the first ones go to each stop ahead in turn, so people get off at every stop; the rest by town size
            var dest = i < targets.Count ? targets[i] : PickWeighted(targets);
            p.originId = s.id; p.originIndex = s.index;
            p.destId = dest.id; p.destIndex = dest.index;
            p.fare = FareTable.Fare(serviceId, Mathf.Abs(dest.km - s.km), p.child);
            p.waitPos = pos;
            p.onBoarded = OnPassengerBoarded;
            s.waiting.Add(p);
        }
    }

    static StopInfo PickWeighted(List<StopInfo> list)
    {
        float total = list.Sum(x => Mathf.Max(1, x.population) + 1.5f);
        float r = UnityEngine.Random.value * total;
        foreach (var x in list)
        {
            r -= Mathf.Max(1, x.population) + 1.5f;
            if (r <= 0f) return x;
        }
        return list[list.Count - 1];
    }

    // ------------------------------------------------------------------ serving a stop

    void OnServed(BusStop zone)
    {
        var info = stops.FirstOrDefault(s => s.id == zone.stopId);
        if (info == null || serving) return;
        StartCoroutine(Serve(info));
    }

    bool DoorReady() => bus.SpeedKmh < 2f && doors != null && doors.IsOpen;

    IEnumerator Serve(StopInfo s)
    {
        serving = true;
        float dwellStart = Time.time;
        int earnedBefore = Earnings;
        int off = 0, on = 0;
        var leaving = onboard.Where(x => x.destId == s.id).ToList();
        ServingId = s.id; ServingOff = leaving.Count; ServingOffDone = 0; ServingOn = 0; ServingOnDone = 0;

        // 1. People going here get off
        foreach (var p in leaving)
        {
            onboard.Remove(p);
            p.BeginAlighting(s.exit != null ? s.exit : s.zones[0].transform, DoorReady);
            off++;
            ServingOffDone = off;
            Changed?.Invoke();
            yield return new WaitForSeconds(secondsPerPassenger);
        }

        // 2. At the end of the line the bus turns round: next stops are the other way
        if (s.index == stops.Count - 1) direction = -1;
        else if (s.index == 0) direction = +1;

        // 3. Waiting people who want a stop we serve get on, while there are seats
        var boarding = s.waiting.Where(p => direction > 0 ? p.destIndex > s.index : p.destIndex < s.index).ToList();
        ServingOn = Mathf.Min(boarding.Count, seats.Free);
        foreach (var p in boarding)
        {
            if (!DoorReady()) { Add("Door closed or bus moving: boarding paused"); break; }
            if (!seats.TryReserve(out int seat)) { Add($"Bus full: {boarding.Count - on} left waiting at {s.name}"); break; }
            p.BeginBoarding(seats, seat, DoorReady);
            on++;
            ServingOnDone = on;
            yield return new WaitForSeconds(secondsPerPassenger);
        }

        // let the last people finish walking in (they are cancelled below if the bus leaves)
        float t = 0f;
        while (t < 10f && boarding.Any(p => p != null && p.mode == PassengerAgent.Mode.Boarding)) { t += Time.deltaTime; yield return null; }

        Add($"{s.name}: {off} off, {on} on, +₹{Earnings - earnedBefore}");
        serving = false;
        ServingId = null;
        LastServedId = s.id;
        DwellMinutes += Time.time - dwellStart;
        Changed?.Invoke();
        StopFinished?.Invoke();
    }

    /// <summary>Development checks only (PlayShots HALT=1): n passengers already in their seats, going to the last stop.</summary>
    public void DevSeat(int n)
    {
        if (factory == null || seats == null || stops.Count == 0) return;
        var last = stops[stops.Count - 1];
        for (int i = 0; i < n; i++)
        {
            if (!seats.TryReserve(out int seat)) break;
            var p = factory.Create(bus.transform.position, bus.transform.rotation, false);
            p.originId = stops[0].id; p.originIndex = 0; p.destId = last.id; p.destIndex = last.index;
            p.SeatNow(seats, seat);
            onboard.Add(p);
        }
        Changed?.Invoke();
    }

    void OnPassengerBoarded(PassengerAgent p)
    {
        var from = stops[p.originIndex];
        from.waiting.Remove(p);
        onboard.Add(p);
        Earnings += p.fare;
        TotalBoarded++;
        Changed?.Invoke();
    }

    void Update()
    {
        // The bus pulled away: people still walking to it go back and wait
        if (bus.SpeedKmh > 4f)
            foreach (var s in stops)
                foreach (var p in s.waiting)
                    if (p != null && p.CanAbort) p.ReturnToWait();
    }

    /// <summary>Goes up by one for every new log line (the list itself keeps only the last few).</summary>
    public int LogVersion { get; private set; }

    void Add(string line)
    {
        LogVersion++;
        log.Add(line);
        if (log.Count > 6) log.RemoveAt(0);
        Changed?.Invoke();
    }
}
