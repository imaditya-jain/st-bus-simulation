using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Duty missions: the trip is more than passengers on and off.
///   the duty board   at the stand, before you set off, "TODAY'S DUTY" offers several missions; accept the ones you want
///                    (the board never pauses the game and closes by itself once the bus is moving)
///   depot radio      along the road the depot offers more (ACCEPT / DECLINE, 15 s to decide)
///   active list      what you have taken on, with live progress
/// A mission pays its reward only when it is completed; a failed one pays nothing. Twenty kinds, Indian and MSRTC flavoured:
/// on time to the stand, next stop by a time, school children, a varat (wedding party), an ST parcel, milk cans for the dairy,
/// a dindi (pilgrims), a medical emergency, diesel saver, clean record (no fines), night driving (dip for oncoming traffic),
/// rain (under 50), chai break at a dhaba, police nakabandi, school zone, refuel, a broken-down bus to rescue, silent hospital
/// zone, festival crowd, flying-squad ticket check.
/// </summary>
public class TripMissions : MonoBehaviour
{
    public static int Points { get; private set; }               // money earned from completed missions
    public static int Done { get; private set; }
    public static int Failed { get; private set; }
    public static readonly List<(string title, bool ok, int pay)> Results = new List<(string, bool, int)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Points = 0; Done = 0; Failed = 0; Results.Clear(); }

    enum State { Offered, Accepted, Declined, Done, Failed }

    class Mission
    {
        public string title, detail, icon; public int reward;
        public float offerS = -1f;                   // en-route offer at this road position (-1: on the duty board)
        public Action begin;                         // when accepted
        public Func<int> update;                     // 1 done, -1 failed, 0 running
        public Action cleanup;
        public Func<string> progress;                // live status for the active list
        public State state = State.Offered;
    }

    readonly List<Mission> all = new List<Mission>();
    BusController bus; BusDoors doors; BusIndicators ind; BusInput input; BusLights lights; RoadPath road; WorldStreamer ws;
    DrivingStats stats; TripManager trip; StopHud hud; TrafficManager traffic;
    readonly System.Random rnd = new System.Random();
    float busS, busLat;

    class StopInfo { public string id, name; public float s; public bool village; public int order; }
    readonly List<StopInfo> stops = new List<StopInfo>();
    StopInfo finalStop;

    // UI
    RectTransform canvas, board, offerCard, activeList;
    Text dutyBadge; Image dutyButton; bool boardLocked, boardSeen;
    Mission offering; float offerTimer;
    Image offerBar;
    readonly List<(Mission m, Image bg, Text state)> boardRows = new List<(Mission, Image, Text)>();

    /// <summary>Story mode: the chapter's missions (accepted for you; the ones along the road when you reach them).</summary>
    readonly HashSet<Mission> storyWanted = new HashSet<Mission>();
    bool StoryMode => SessionConfig.Mode == SessionConfig.PlayMode.Story;

    void Start()
    {
        Points = 0; Done = 0; Failed = 0; Results.Clear();
        if (SessionConfig.Mode == SessionConfig.PlayMode.FreeDrive) { enabled = false; return; }    // free drive: no duty
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        if (bus == null || road == null) { enabled = false; return; }
        doors = bus.GetComponent<BusDoors>(); ind = bus.GetComponent<BusIndicators>(); input = bus.GetComponent<BusInput>(); lights = bus.GetComponent<BusLights>();
        stats = bus.GetComponent<DrivingStats>(); trip = FindAnyObjectByType<TripManager>(); hud = FindAnyObjectByType<StopHud>(); traffic = FindAnyObjectByType<TrafficManager>();
        var seen = new HashSet<string>();
        foreach (var z in FindObjectsByType<BusStop>())
        {
            if (!seen.Add(z.stopId)) continue;
            road.Project(z.transform.position, out float zs, out _);
            stops.Add(new StopInfo { id = z.stopId, name = z.displayName, s = zs, village = z.villageStop, order = z.order });
        }
        stops.Sort((a, b) => a.s.CompareTo(b.s));
        finalStop = stops.Count > 0 ? stops[stops.Count - 1] : null;
        Plan();
        BuildUi();                            // nothing pops up: the board opens only from the DUTY button (it pulses until used)
        if (StoryMode) ForceStory();
    }

    /// <summary>Story mode: no duty board and no radio offers; the chapter's missions are on (StoryDirector tells the rest).</summary>
    void ForceStory()
    {
        var c = Story.Get(SessionConfig.Chapter);
        boardLocked = true; boardSeen = true;
        foreach (var m in all)
        {
            bool wanted = false;
            if (c != null) foreach (var p in c.missions) if (m.title.StartsWith(p)) wanted = true;
            if (!wanted) { m.state = State.Declined; continue; }
            storyWanted.Add(m);
            if (m.offerS <= 0f) Accept(m);
        }
        if (dutyButton != null) dutyButton.gameObject.SetActive(false);
    }

    /// <summary>Hides the active missions list while something else uses its place (the story's dialogue card).</summary>
    public void ShowActiveList(bool on)
    {
        if (activeList != null && offering == null) activeList.gameObject.SetActive(on);
    }

    // ------------------------------------------------------------------ helpers

    float Clock => GameClock.Instance != null ? GameClock.Instance.TotalMinutes : Time.time / 60f;
    static string Hhmm(float minutes) { int m = Mathf.FloorToInt(minutes) % 1440; return $"{m / 60:00}:{m % 60:00}"; }
    float ClockRate() { var gs = FindAnyObjectByType<GameSession>(); return gs != null ? Mathf.Max(0.05f, gs.ClockRate() * 60f) : 1f; }
    /// <summary>Game minutes a good driver needs from here to road position s (about 45 km/h, a minute and a half per stop).</summary>
    float MinutesTo(float s)
    {
        int between = 0; foreach (var st in stops) if (st.s > busS + 50f && st.s < s - 50f) between++;
        float realMin = Mathf.Max(0f, s - busS) / 1000f / 45f * 60f + between * 1.5f;
        return realMin * ClockRate() + 3f;
    }
    StopInfo NextStopAfter(float s) { foreach (var st in stops) if (st.s > s + 60f) return st; return finalStop; }
    StopInfo RandomVillageStop() { var v = stops.FindAll(x => x.village); return v.Count > 0 ? v[rnd.Next(v.Count)] : null; }
    bool Served(StopInfo st) => st != null && BusStop.IsServed(st.id);
    int HarshNow => stats != null ? stats.HarshBrakes : 0;
    bool HighBeamAtOncoming()
    {
        if (lights == null || !lights.HighBeam || traffic == null) return false;
        int dir = Vector3.Dot(bus.transform.forward, road.DirectionAt(Mathf.Clamp(busS, 0f, road.Length))) >= 0f ? 1 : -1;
        foreach (var v in traffic.Active) if (v.Dir != dir && (v.s - busS) * dir > 0f && Mathf.Abs(v.s - busS) < 150f) return true;
        return false;
    }

    // ------------------------------------------------------------------ the missions on offer

    void Plan()
    {
        float routeEnd = finalStop != null ? finalStop.s : road.Length;
        bool morning = GameClock.Instance != null && GameClock.Instance.Hour < 10.5f;
        var first = stops.Count > 1 ? stops[1] : finalStop;
        var village = RandomVillageStop();

        // ---- the duty board at the stand
        {
            float deadline = Clock + MinutesTo(routeEnd);
            all.Add(new Mission { title = "ON TIME TO " + Short(finalStop), icon = Ic.Timer, reward = 300,
                detail = $"Reach {Name(finalStop)} by {Hhmm(deadline)}",
                update = () => Served(finalStop) ? 1 : Clock > deadline ? -1 : 0,
                progress = () => $"{Mathf.Max(0f, deadline - Clock):0} min left" });
        }
        {
            var a = village ?? stops[0]; var b = NextStopAfter(a.s);
            int h0 = 0; bool aboard = a == stops[0]; float over = 0f;
            all.Add(new Mission { title = "SCHOOL CHILDREN", icon = Ic.People, reward = 250,
                detail = $"Children board at {Name(a)} for {Name(b)}: gentle braking, under 50 km/h",
                begin = () => { h0 = HarshNow; },
                update = () =>
                {
                    if (!aboard && Served(a)) { aboard = true; h0 = HarshNow; Toast("SCHOOL CHILDREN ABOARD", Ic.People); }
                    if (!aboard) return busS > a.s + 120f ? -1 : 0;
                    over = bus.SpeedKmh > 52f ? over + Time.deltaTime : 0f;
                    if (HarshNow > h0 || over > 3f) return -1;
                    return Served(b) ? 1 : busS > b.s + 150f ? -1 : 0;
                },
                progress = () => aboard ? $"aboard · {bus.SpeedKmh:0}/50 km/h" : $"pick up at {Name(a)}" });
        }
        if (village != null)
        {
            var a = village; float deadline = Clock + MinutesTo(routeEnd) - 2f; int c0 = TrafficManager.Crashes; bool aboard = false;
            all.Add(new Mission { title = "VARAT (WEDDING PARTY)", icon = Ic.Groups, reward = 400,
                detail = $"14 guests board at {Name(a)} for {Name(finalStop)}, the muhurat is at {Hhmm(deadline)}: no crashes",
                begin = () => { c0 = TrafficManager.Crashes; },
                update = () =>
                {
                    if (!aboard && Served(a)) { aboard = true; Toast("THE VARAT IS ABOARD: DHOL AND ALL", Ic.Groups); }
                    if (!aboard) return busS > a.s + 120f ? -1 : 0;
                    if (TrafficManager.Crashes > c0) return -1;
                    return Served(finalStop) ? (Clock <= deadline ? 1 : -1) : Clock > deadline ? -1 : 0;
                },
                progress = () => aboard ? $"muhurat {Hhmm(deadline)}" : $"pick up at {Name(a)}" });
        }
        {
            var b = village ?? finalStop;
            all.Add(new Mission { title = "ST PARCEL", icon = Ic.Bus, reward = 150,
                detail = $"Deliver a parcel box to {Name(b)} (stop there and open the door)",
                update = () => Served(b) ? 1 : busS > b.s + 150f ? -1 : 0,
                progress = () => $"to {Name(b)} · {Mathf.Max(0f, b.s - busS) / 1000f:0.0} km" });
        }
        if (morning && village != null)
        {
            var a = village; float deadline = Mathf.Floor(Clock / 1440f) * 1440f + 11f * 60f; bool aboard = false;
            all.Add(new Mission { title = "MILK CANS FOR THE DAIRY", icon = Ic.Timer, reward = 200,
                detail = $"Load milk cans at {Name(a)}, reach {Name(finalStop)} before 11:00",
                update = () =>
                {
                    if (!aboard && Served(a)) { aboard = true; Toast("MILK CANS LOADED", Ic.Check); }
                    if (Clock > deadline) return -1;
                    return aboard && Served(finalStop) ? 1 : (!aboard && busS > a.s + 120f) ? -1 : 0;
                },
                progress = () => $"before 11:00 · now {Hhmm(Clock)}" });
        }
        {
            int h0 = 0;
            all.Add(new Mission { title = "DINDI (PILGRIMS)", icon = Ic.Groups, reward = 220,
                detail = $"Warkari pilgrims to {Name(finalStop)}: a smooth ride, at most 2 harsh brakings",
                begin = () => { h0 = HarshNow; },
                update = () => HarshNow - h0 > 2 ? -1 : Served(finalStop) ? 1 : 0,
                progress = () => $"harsh braking {HarshNow - h0}/2" });
        }
        {
            float used0 = 0f, s0 = 0f;
            all.Add(new Mission { title = "DIESEL SAVER", icon = Ic.Gauge, reward = 180,
                detail = "Drive economically: average under 1.2 litres per km (gentle throttle, no racing)",
                begin = () => { used0 = FuelSystem.Used; s0 = busS; },
                update = () =>
                {
                    float km = Mathf.Max(0.5f, (busS - s0) / 1000f);
                    if (!Served(finalStop)) return 0;
                    return (FuelSystem.Used - used0) / km <= 1.2f ? 1 : -1;
                },
                progress = () => $"{(FuelSystem.Used - used0) / Mathf.Max(0.5f, (busS - s0) / 1000f):0.00} L/km" });
        }
        all.Add(new Mission { title = "CLEAN RECORD", icon = Ic.Check, reward = 250,
            detail = "No traffic fines this trip: signals, speed limits, your side of the road, indicators",
            update = () => TrafficRules.Count > 0 ? -1 : Served(finalStop) ? 1 : 0,
            progress = () => "no fines so far" });
        if (DayNight.IsNight)
            all.Add(new Mission { title = "NIGHT DUTY", icon = Ic.Night, reward = 150,
                detail = "Dip your headlights for oncoming traffic (no high beam into their eyes)",
                update = () => HighBeamAtOncoming() ? -1 : Served(finalStop) ? 1 : 0,
                progress = () => lights != null && lights.HighBeam ? "high beam ON" : "dipped" });
        if (WeatherSystem.Intensity > 0.3f)
        {
            var b = NextStopAfter(0f); float over = 0f;
            all.Add(new Mission { title = "MONSOON CARE", icon = Ic.Rain, reward = 150,
                detail = $"Wet road: stay under 50 km/h until {Name(b)}",
                update = () => { over = bus.SpeedKmh > 52f ? over + Time.deltaTime : 0f; return over > 2f ? -1 : Served(b) ? 1 : 0; },
                progress = () => $"{bus.SpeedKmh:0}/50 km/h" });
        }

        // ---- the depot radio along the road
        float len = routeEnd;
        void At(float frac, Mission m) { m.offerS = Mathf.Lerp(600f, len - 900f, frac); if (m.offerS > 400f) all.Add(m); }
        if (ws != null && ws.spec.dhabas.Length > 0)
        {
            float dh = -1f; foreach (var d in ws.spec.dhabas) if (d > 1500f && d < len - 800f) { dh = d; break; }
            if (dh > 0f)
            {
                float open = 0f;
                all.Add(new Mission { offerS = dh - 1100f, title = "CHAI BREAK", icon = Ic.People, reward = 100,
                    detail = "Passengers want chai: stop at the dhaba ahead, door open for 20 s",
                    update = () =>
                    {
                        if (Mathf.Abs(busS - dh) < 45f && bus.SpeedKmh < 2f && doors != null && doors.IsOpen) { open += Time.deltaTime; if (open > 20f) return 1; }
                        return busS > dh + 70f ? -1 : 0;
                    },
                    progress = () => open > 0f ? $"{20f - open:0} s" : $"dhaba in {Mathf.Max(0f, dh - busS):0} m" });
            }
        }
        {
            float ps = PickFree(0.3f); PoliceCheckpoint post = null;
            if (ps > 0f)
                all.Add(new Mission { offerS = ps - 700f, title = "POLICE NAKABANDI", icon = Ic.Warning, reward = 80,
                    detail = "Checkpoint ahead: stop beside the constable for the document check",
                    begin = () =>
                    {
                        // the nakabandi already on the road there, or a new one (PoliceCheckpoint: props, constables, traffic)
                        foreach (var cp in PoliceCheckpoint.All) if (Mathf.Abs(cp.S - ps) < 1500f) post = cp;
                        if (post == null) post = PoliceCheckpoint.Create(ps);
                        ps = post.S;
                    },
                    update = () => post != null && post.PlayerCleared ? 1 : busS > ps + 30f ? -1 : 0,
                    progress = () => $"in {Mathf.Max(0f, ps - busS):0} m" });
        }
        {
            float zs = PickFree(0.45f); float worst = 0f;
            if (zs > 0f)
                all.Add(new Mission { offerS = zs - 500f, title = "SCHOOL ZONE", icon = Ic.Speed, reward = 120,
                    detail = $"School at {PlaceNear(zs)}: under 40 km/h for 600 m",
                    update = () => { if (busS < zs) return 0; worst = Mathf.Max(worst, bus.SpeedKmh); return worst > 44f ? -1 : busS > zs + 600f ? 1 : 0; },
                    progress = () => busS < zs ? $"zone in {zs - busS:0} m" : $"{bus.SpeedKmh:0}/40 km/h" });
        }
        {
            var target = NextStopAfter(len * 0.5f); float deadline = 0f; float hazardT = 0f, total = 0f;
            At(0.55f, new Mission { title = "MEDICAL EMERGENCY", icon = Ic.Health, reward = 600,
                detail = $"A passenger is unwell: hazard lights on, reach {Name(target)} quickly",
                begin = () => { deadline = Clock + MinutesTo(target.s) * 0.9f; },
                update = () =>
                {
                    total += Time.deltaTime; if (ind != null && ind.Current == BusIndicators.State.Hazard) hazardT += Time.deltaTime;
                    if (Clock > deadline) return -1;
                    return Served(target) ? (hazardT > total * 0.7f ? 1 : -1) : 0;
                },
                progress = () => $"{Mathf.Max(0f, deadline - Clock):0} min · hazards {(ind != null && ind.Current == BusIndicators.State.Hazard ? "ON" : "off")}" });
        }
        if (ws != null && ws.spec.roadside != null)
        {
            float pump = -1f; foreach (var site in ws.spec.roadside) if (site.kind == 0 && site.side < 0 && site.s > 1200f && site.s < len - 600f) { pump = site.s; break; }
            if (pump > 0f)
            {
                bool done = false; Action<float> onFill = _ => done = true;
                all.Add(new Mission { offerS = pump - 1200f, title = "REFUEL", icon = Ic.Gauge, reward = 100,
                    detail = "Depot: fill the tank at the Sahyadri Fuels pump ahead (left side)",
                    begin = () => { FuelSystem.Refuelled += onFill; },
                    update = () => done ? 1 : busS > pump + 80f ? -1 : 0,
                    cleanup = () => { FuelSystem.Refuelled -= onFill; },
                    progress = () => $"pump in {Mathf.Max(0f, pump - busS):0} m · tank {FuelSystem.Fraction * 100f:0}%" });
            }
        }
        {
            float bs = PickFree(0.7f); GameObject broken = null; float held = 0f;
            if (bs > 0f)
                all.Add(new Mission { offerS = bs - 900f, title = "BREAKDOWN RESCUE", icon = Ic.Bus, reward = 350,
                    detail = "An MSRTC bus has broken down ahead: stop behind it, hazard lights on, door open for its passengers",
                    begin = () => { broken = BrokenBus(bs); },
                    update = () =>
                    {
                        bool behind = busS > bs - 45f && busS < bs - 6f && bus.SpeedKmh < 2f;
                        bool hz = ind != null && ind.Current == BusIndicators.State.Hazard;
                        if (behind && hz && doors != null && doors.IsOpen) { held += Time.deltaTime; if (held > 8f) { Toast("PASSENGERS TRANSFERRED", Ic.PersonAdd); return 1; } }
                        return busS > bs + 30f ? -1 : 0;
                    },
                    cleanup = () => { if (broken != null) Destroy(broken, 30f); },
                    progress = () => busS < bs - 45f ? $"in {bs - 45f - busS:0} m" : $"hazards + door: {held:0}/8 s" });
        }
        {
            var b = NextStopAfter(len * 0.25f); float deadline = 0f;
            At(0.2f, new Mission { title = "ON TIME TO " + Short(b), icon = Ic.Timer, reward = 120,
                detail = $"The depot needs you at {Name(b)} on time",
                begin = () => { deadline = Clock + MinutesTo(b.s); },
                update = () => Clock > deadline ? -1 : Served(b) ? 1 : 0,
                progress = () => $"by {Hhmm(deadline)} · {Mathf.Max(0f, deadline - Clock):0} min" });
        }
        {
            float hs = PickFree(0.85f); bool honked = false;
            if (hs > 0f)
                all.Add(new Mission { offerS = hs - 400f, title = "SILENT ZONE", icon = Ic.Horn, reward = 100,
                    detail = "Hospital ahead: no horn for 600 m",
                    update = () => { if (busS > hs && busS < hs + 600f && input != null && input.Horn) honked = true; return honked ? -1 : busS > hs + 600f ? 1 : 0; },
                    progress = () => busS < hs ? $"zone in {hs - busS:0} m" : "quiet please" });
        }
        {
            var b = NextStopAfter(len * 0.4f);
            At(0.35f, new Mission { title = "FESTIVAL CROWD", icon = Ic.Groups, reward = 200,
                detail = $"Ganpati festival crowd at {Name(b)}: leave it with 30 or more people aboard",
                update = () => Served(b) && bus.SpeedKmh > 10f ? (trip != null && trip.OnBoard >= 30 ? 1 : -1) : busS > b.s + 200f ? -1 : 0,
                progress = () => $"aboard {(trip != null ? trip.OnBoard : 0)}/30" });
        }
        {
            var a = NextStopAfter(len * 0.3f); var b = a != null ? NextStopAfter(a.s) : null; int h0 = 0; bool aboard = false;
            if (a != null && b != null && b != a)
                At(0.25f, new Mission { title = "FLYING SQUAD", icon = Ic.Check, reward = 200,
                    detail = $"Ticket checkers board at {Name(a)}: smooth and legal driving to {Name(b)}",
                    update = () =>
                    {
                        if (!aboard && Served(a)) { aboard = true; h0 = HarshNow; Toast("FLYING SQUAD ABOARD", Ic.Check); }
                        if (!aboard) return busS > a.s + 120f ? -1 : 0;
                        if (HarshNow > h0 || TrafficRules.OverLimit && bus.SpeedKmh > TrafficRules.Limit + 8f) return -1;
                        return Served(b) ? 1 : 0;
                    },
                    progress = () => aboard ? "inspectors aboard" : $"at {Name(a)}" });
        }
        // the board offers its own missions; the radio ones come along the road
        all.Sort((a, b) => a.offerS.CompareTo(b.offerS));
    }

    string Name(StopInfo st) => st != null ? st.name : "the stand";
    string Short(StopInfo st) => st != null ? st.name.Split('(')[0].Trim().ToUpperInvariant() : "STAND";

    /// <summary>A free stretch of open road around fraction f of the route (clear of stops, bridges and towns), or -1.</summary>
    float PickFree(float f)
    {
        for (int k = 0; k < 40; k++)
        {
            float s = Mathf.Lerp(900f, road.Length - 900f, Mathf.Repeat(f + k * 0.037f, 1f));
            bool ok = true;
            foreach (var st in stops) if (Mathf.Abs(st.s - s) < 300f) ok = false;
            if (ws != null && ws.spec != null && (ws.spec.InCity(s - 200f) || ws.spec.InCity(s + 200f) || ws.spec.BridgeAt(s, 80f) != null || ws.spec.OverRampAt(s, 100f) != null || ws.spec.InTunnel(s, 300f))) ok = false;
            foreach (var m in all) if (m.offerS > 0f && Mathf.Abs(m.offerS - s) < 500f) ok = false;
            if (ok) return s;
        }
        return -1f;
    }

    string PlaceNear(float s)
    {
        if (ws != null && ws.spec.villages.Length > 0)
        {
            VillageSite best = null; float bd = float.MaxValue;
            foreach (var v in ws.spec.villages) if (Mathf.Abs(v.s - s) < bd) { bd = Mathf.Abs(v.s - s); best = v; }
            if (best != null && bd < 2000f) return best.name;
        }
        return "the village";
    }

    void Toast(string text, string icon) { if (hud == null) hud = FindAnyObjectByType<StopHud>(); if (hud != null) hud.Toast(text, icon, UiKit.Selected); }

    // ------------------------------------------------------------------ props: a broken-down bus (the police checkpoint is PoliceCheckpoint)

    GameObject BrokenBus(float s)
    {
        var prefab = Resources.Load<GameObject>("Traffic/bus/leyland1");
        float lat = -(road.HalfWidthAt(s) - 1.4f);
        road.PoseAt(s, lat, out var p, out var r);
        GameObject go;
        if (prefab != null) go = Instantiate(prefab, p, r);
        else { go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.transform.SetPositionAndRotation(p + Vector3.up * 1.6f, r); go.transform.localScale = new Vector3(2.5f, 3.2f, 11f); }
        go.name = "BrokenDownBus";
        // its passengers still on board, the driver and the conductor standing by the door waiting for help
        var pf = FindAnyObjectByType<PassengerFactory>();
        var tmpl = pf != null ? pf.placeholderMaterial : null;
        if (prefab != null) Occupants.Fill(go, "leyland1_bay", tmpl);
        for (int c = 0; c < 2; c++)
        {
            var crew = HumanBuilder.Create(HumanBuilder.Kind.Staff, tmpl, c == 0 ? 3 : 11);
            crew.name = c == 0 ? "StrandedDriver" : "StrandedConductor";
            crew.transform.SetParent(go.transform, false);
            crew.transform.localPosition = new Vector3(-1.9f - 0.4f * c, 0f, 3.6f - 1.1f * c);
            crew.transform.localRotation = Quaternion.Euler(0f, c == 0 ? -100f : 120f, 0f);
            crew.AddComponent<CrewPose>();
        }
        // hazard lamps at the four corners, blinking
        var blink = go.AddComponent<HazardBlink>();
        foreach (float x in new[] { -1.2f, 1.2f })
            foreach (float z in new[] { -5.4f, 5.4f })
            {
                var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(lamp.GetComponent<Collider>());
                lamp.transform.SetParent(go.transform, false);
                lamp.transform.localPosition = new Vector3(x, 1.1f, z); lamp.transform.localScale = new Vector3(0.25f, 0.18f, 0.06f);
                blink.lamps.Add(lamp.GetComponent<Renderer>());
            }
        // a warning triangle behind it
        road.PoseAt(s - 22f, lat, out var tp, out var tr);
        var tri = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tri.transform.SetParent(go.transform, true);
        tri.transform.SetPositionAndRotation(tp + Vector3.up * 0.35f, tr); tri.transform.localScale = new Vector3(0.6f, 0.5f, 0.05f);
        if (ws != null && ws.assets.signRed != null) tri.GetComponent<Renderer>().sharedMaterial = ws.assets.signRed;
        return go;
    }

    // ------------------------------------------------------------------ running

    void Update()
    {
        road.Project(bus.transform.position, out busS, out busLat);

        // the duty board closes once the bus is on its way (whatever was not accepted is declined)
        if (board != null && board.gameObject.activeSelf && bus.SpeedKmh > 8f) CloseBoard();
        // until the board has been looked at, the DUTY button glows (missions on offer at the stand)
        if (dutyButton != null)
        {
            bool call = !boardSeen && !boardLocked && boardRows.Count > 0;
            float p = call ? 0.5f + 0.5f * Mathf.Sin(Time.time * 4f) : 0f;
            dutyButton.color = Color.Lerp(UiKit.HudGlass, Saffron, p * 0.85f);
        }
        // leaving the stand: board missions not taken lapse (the depot radio takes over)
        if (!boardLocked && busS > 300f && busS < road.Length - 300f)
        {
            boardLocked = true;
            foreach (var m in all) if (m.offerS <= 0f && m.state == State.Offered) m.state = State.Declined;
        }
        if (dutyBadge != null)
        {
            int acc = 0, offer = 0;
            foreach (var m in all) { if (m.state == State.Accepted) acc++; else if (m.state == State.Offered && m.offerS <= 0f && !boardLocked) offer++; }
            dutyBadge.text = acc > 0 ? acc.ToString() : offer > 0 ? offer.ToString() : "";
        }

        // the depot radio: the next offer along the road
        if (offering == null)
            foreach (var m in all)
                if (m.state == State.Offered && m.offerS > 0f && busS >= m.offerS && busS < m.offerS + 400f)
                {
                    if (storyWanted.Contains(m)) { Accept(m); Toast("STORY: " + m.title, Ic.Flag); continue; }
                    Offer(m); break;
                }
        if (offering != null)
        {
            offerTimer -= Time.deltaTime;
            if (offerBar != null) offerBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(offerTimer / 15f), 1f);
            if (offerTimer <= 0f) Decide(offering, false);
        }

        foreach (var m in all)
        {
            if (m.state != State.Accepted) continue;
            int r = m.update();
            if (r == 0) continue;
            m.state = r > 0 ? State.Done : State.Failed;
            if (r > 0) { Points += m.reward; Done++; } else Failed++;
            Results.Add((m.title, r > 0, r > 0 ? m.reward : 0));
            if (hud == null) hud = FindAnyObjectByType<StopHud>();
            if (hud != null) hud.Toast(r > 0 ? $"{m.title} DONE  +₹{m.reward}" : $"{m.title} FAILED  (no pay)", r > 0 ? Ic.Check : Ic.Warning, r > 0 ? UiKit.Go : UiKit.Red);
            m.cleanup?.Invoke();
        }
        RefreshActive();
    }

    void Accept(Mission m)
    {
        if (m.state != State.Offered) return;
        m.state = State.Accepted;
        m.begin?.Invoke();
    }

    void Decide(Mission m, bool yes)
    {
        if (yes) { Accept(m); Toast("ACCEPTED: " + m.title, Ic.Check); }
        else if (m.state == State.Offered) m.state = State.Declined;
        if (offering == m) { offering = null; offerCard.gameObject.SetActive(false); if (activeList != null) activeList.gameObject.SetActive(true); }
    }

    // ------------------------------------------------------------------ UI

    static readonly Color Glass = new Color(0.04f, 0.05f, 0.08f, 0.9f), Card = new Color(1f, 1f, 1f, 0.06f), Saffron = new Color(1f, 0.6f, 0.12f, 1f);

    void BuildUi()
    {
        canvas = UiKit.NewCanvas("Missions", 8, transform);
        // the duty board (centre)
        board = UiKit.Img(canvas, "DutyBoard", UiKit.Rounded, Glass, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1100f, 760f)).rectTransform;
        board.pivot = new Vector2(0.5f, 0.5f);
        var head = UiKit.Img(board, "Head", UiKit.Rounded, new Color(Saffron.r, Saffron.g, Saffron.b, 0.95f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(1076f, 92f));
        head.rectTransform.pivot = new Vector2(0.5f, 1f);
        var ht = UiKit.Label(head.transform, "TODAY'S DUTY", 40, TextAnchor.MiddleLeft, new Color(0.08f, 0.05f, 0.02f), -1f, true);
        UiKit.Place(ht.rectTransform, 0.03f, 0f, 0.75f, 1f);
        var sub = UiKit.Label(head.transform, "Accept the missions you want. Pay only on completion.", 22, TextAnchor.MiddleRight, new Color(0.1f, 0.06f, 0.02f));
        UiKit.Place(sub.rectTransform, 0.45f, 0f, 0.97f, 1f);
        var list = new GameObject("Rows", typeof(RectTransform)).GetComponent<RectTransform>();
        list.SetParent(board, false);
        UiKit.Place(list, 0.02f, 0.13f, 0.98f, 0.86f);
        int row = 0;
        foreach (var m in all)
        {
            if (m.offerS > 0f) continue;
            if (row >= 8) break;
            var r = UiKit.Img(list, "Row", UiKit.Rounded, Card, new Vector2(0f, 1f), new Vector2(0f, -row * 66f), new Vector2(1056f, 60f));
            r.rectTransform.pivot = new Vector2(0f, 1f);
            var ic = UiKit.Icon(r.transform, m.icon, 32, Saffron); UiKit.Place(ic.rectTransform, 0.005f, 0f, 0.06f, 1f);
            var t1 = UiKit.Label(r.transform, m.title, 24, TextAnchor.UpperLeft, Color.white, -1f, true); UiKit.Place(t1.rectTransform, 0.065f, 0.45f, 0.72f, 0.96f);
            var t2 = UiKit.Label(r.transform, m.detail, 19, TextAnchor.LowerLeft, UiKit.Muted); UiKit.Place(t2.rectTransform, 0.065f, 0.04f, 0.72f, 0.55f);
            t2.resizeTextForBestFit = true; t2.resizeTextMinSize = 12; t2.resizeTextMaxSize = 19;
            var pay = UiKit.Label(r.transform, $"₹{m.reward}", 30, TextAnchor.MiddleRight, UiKit.Go, -1f, true); UiKit.Place(pay.rectTransform, 0.72f, 0f, 0.82f, 1f);
            var mm = m;
            var btnImg = UiKit.Img(r.transform, "Accept", UiKit.Rounded, new Color(1f, 1f, 1f, 0.12f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(160f, 46f));
            btnImg.rectTransform.pivot = new Vector2(1f, 0.5f);
            var state = UiKit.Label(btnImg.transform, "ACCEPT", 22, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(state);
            var b = btnImg.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() =>
            {
                if (mm.state == State.Offered) Accept(mm);
                else if (mm.state == State.Accepted && !boardLocked) { mm.state = State.Offered; mm.cleanup?.Invoke(); }
                PaintRows();
            });
            boardRows.Add((mm, btnImg, state));
            row++;
        }
        var go = UiKit.Img(board, "Start", UiKit.Rounded, UiKit.Go, new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(420f, 74f));
        go.rectTransform.pivot = new Vector2(0.5f, 0f);
        var gl = UiKit.Label(go.transform, "START DUTY", 32, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(gl);
        go.gameObject.AddComponent<Button>().onClick.AddListener(CloseBoard);
        board.gameObject.SetActive(false);

        // the depot radio offer (top centre)
        // the depot radio's offers: in the left column (beside the side window), never over the road ahead
        // (under the trip card and in place of the active-missions list while it shows: clear of the indicator buttons)
        offerCard = UiKit.Img(canvas, "RadioOffer", UiKit.Rounded, Glass, new Vector2(0f, 1f), new Vector2(140f, -210f), new Vector2(540f, 170f)).rectTransform;
        offerCard.pivot = new Vector2(0f, 1f);
        offerCard.gameObject.SetActive(false);

        // the DUTY button (top-left column, under the camera): opens the board while the bus is stopped
        var duty = UiKit.RoundIcon(canvas, "Duty", Ic.Flag, new Vector2(0f, 1f), new Vector2(70f, -286f), 92f, OpenBoard);
        duty.image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        dutyButton = duty.image;
        var dl = UiKit.Label(duty.image.transform, "DUTY", 15, TextAnchor.LowerCenter, Color.white, -1f, true); UiKit.Fit(dl, 0f, -20f);
        dutyBadge = UiKit.Label(duty.image.transform, "", 20, TextAnchor.UpperRight, Saffron, -1f, true); UiKit.Fit(dutyBadge, -2f, -4f);

        // active missions (left, under the stop panel)
        activeList = new GameObject("Active", typeof(RectTransform)).GetComponent<RectTransform>();
        activeList.SetParent(canvas, false);
        activeList.anchorMin = activeList.anchorMax = activeList.pivot = new Vector2(0f, 1f);
        activeList.anchoredPosition = new Vector2(140f, -210f); activeList.sizeDelta = new Vector2(520f, 200f);
    }

    void PaintRows()
    {
        foreach (var (m, bg, st) in boardRows)
        {
            bool on = m.state == State.Accepted || m.state == State.Done;
            bg.color = m.state == State.Failed ? UiKit.Red : on ? UiKit.Go : m.state == State.Declined ? new Color(1f, 1f, 1f, 0.05f) : new Color(1f, 1f, 1f, 0.12f);
            st.text = m.state switch { State.Accepted => "ACCEPTED", State.Done => "DONE", State.Failed => "FAILED", State.Declined => "LAPSED", _ => "ACCEPT" };
        }
    }

    /// <summary>The duty board, on request, only while the bus is stopped (it would cover the road while driving).</summary>
    void OpenBoard()
    {
        if (board == null || boardRows.Count == 0) return;
        if (bus.SpeedKmh > 3f) { Toast("STOP THE BUS TO CHANGE DUTY MISSIONS", Ic.Warning); return; }
        boardSeen = true;
        board.gameObject.SetActive(true);
        PaintRows();
    }

    void CloseBoard()
    {
        if (board == null || !board.gameObject.activeSelf) return;
        int n = 0;
        foreach (var m in all) if (m.offerS <= 0f && m.state == State.Accepted) n++;
        board.gameObject.SetActive(false);
        Toast(n > 0 ? $"{n} DUTY MISSION{(n > 1 ? "S" : "")} ACCEPTED" : "NO DUTY MISSIONS TAKEN (DUTY BUTTON TO CHANGE)", Ic.Check);
    }

    void Offer(Mission m)
    {
        offering = m; offerTimer = 15f;
        foreach (Transform c in offerCard) Destroy(c.gameObject);
        offerCard.gameObject.SetActive(true);
        if (activeList != null) activeList.gameObject.SetActive(false);
        var t0 = UiKit.Label(offerCard, "DEPOT RADIO", 20, TextAnchor.UpperLeft, Saffron, -1f, true); UiKit.Place(t0.rectTransform, 0.03f, 0.74f, 0.6f, 0.95f);
        var t1 = UiKit.Label(offerCard, $"{m.title}   ₹{m.reward}", 24, TextAnchor.UpperLeft, Color.white, -1f, true); UiKit.Place(t1.rectTransform, 0.03f, 0.5f, 0.66f, 0.76f);
        t1.resizeTextForBestFit = true; t1.resizeTextMinSize = 14; t1.resizeTextMaxSize = 24;
        var t2 = UiKit.Label(offerCard, m.detail, 18, TextAnchor.UpperLeft, UiKit.Muted); UiKit.Place(t2.rectTransform, 0.03f, 0.1f, 0.66f, 0.5f);
        t2.resizeTextForBestFit = true; t2.resizeTextMinSize = 12; t2.resizeTextMaxSize = 19;
        var yes = UiKit.Img(offerCard, "Yes", UiKit.Rounded, UiKit.Go, new Vector2(1f, 0.5f), new Vector2(-14f, 30f), new Vector2(160f, 56f)); yes.rectTransform.pivot = new Vector2(1f, 0.5f);
        UiKit.Fit(UiKit.Label(yes.transform, "ACCEPT", 24, TextAnchor.MiddleCenter, Color.white, -1f, true));
        yes.gameObject.AddComponent<Button>().onClick.AddListener(() => Decide(m, true));
        var no = UiKit.Img(offerCard, "No", UiKit.Rounded, new Color(1f, 1f, 1f, 0.12f), new Vector2(1f, 0.5f), new Vector2(-14f, -34f), new Vector2(160f, 50f)); no.rectTransform.pivot = new Vector2(1f, 0.5f);
        UiKit.Fit(UiKit.Label(no.transform, "DECLINE", 22, TextAnchor.MiddleCenter, Color.white, -1f, true));
        no.gameObject.AddComponent<Button>().onClick.AddListener(() => Decide(m, false));
        var track = UiKit.Img(offerCard, "Timer", UiKit.Rounded, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(510f, 6f)); track.rectTransform.pivot = new Vector2(0.5f, 0f);
        offerBar = UiKit.Img(track.transform, "Left", UiKit.Rounded, Saffron, new Vector2(0f, 0f), Vector2.zero, Vector2.zero);
        UiKit.Place(offerBar.rectTransform, 0f, 0f, 1f, 1f);
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
    }

    /// <summary>Development check: shows the first depot-radio offer (so the HUD layout check sees the card), or hides it.</summary>
    public void PreviewOffer(bool show)
    {
        if (show) { foreach (var m in all) if (m.offerS > 0f && m.state == State.Offered) { Offer(m); return; } }
        else if (offering != null) { offering = null; offerCard.gameObject.SetActive(false); if (activeList != null) activeList.gameObject.SetActive(true); }
    }

    float refreshT;
    void RefreshActive()
    {
        refreshT -= Time.deltaTime;
        if (refreshT > 0f) return;
        refreshT = 0.5f;
        foreach (Transform c in activeList) Destroy(c.gameObject);
        int k = 0;
        foreach (var m in all)
        {
            if (m.state != State.Accepted || k >= 2) continue;
            var card = UiKit.Img(activeList, "Mission", UiKit.Rounded, new Color(0.04f, 0.05f, 0.08f, 0.72f), new Vector2(0f, 1f), new Vector2(0f, -k * 62f), new Vector2(520f, 56f));
            card.rectTransform.pivot = new Vector2(0f, 1f);
            var bar = UiKit.Img(card.transform, "Bar", UiKit.Rounded, Saffron, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(6f, 56f)); bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            var t1 = UiKit.Label(card.transform, $"{m.title}  ₹{m.reward}", 20, TextAnchor.UpperLeft, Color.white, -1f, true); UiKit.Place(t1.rectTransform, 0.04f, 0.45f, 0.98f, 0.96f);
            var t2 = UiKit.Label(card.transform, m.progress != null ? m.progress() : "", 18, TextAnchor.LowerLeft, Saffron); UiKit.Place(t2.rectTransform, 0.04f, 0.04f, 0.98f, 0.5f);
            k++;
        }
    }
}

/// <summary>Blinks a set of amber lamps (a broken-down vehicle's hazard lights).</summary>
public class HazardBlink : MonoBehaviour
{
    public readonly List<Renderer> lamps = new List<Renderer>();
    MaterialPropertyBlock block;
    static readonly int Base = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
    void Update()
    {
        if (block == null) block = new MaterialPropertyBlock();
        bool on = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;
        foreach (var r in lamps)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetColor(Base, on ? new Color(1f, 0.6f, 0.05f) : new Color(0.3f, 0.2f, 0.05f));
            block.SetColor(Emission, on ? new Color(1f, 0.55f, 0.05f) * 3f : Color.black);
            r.SetPropertyBlock(block);
        }
    }
}
