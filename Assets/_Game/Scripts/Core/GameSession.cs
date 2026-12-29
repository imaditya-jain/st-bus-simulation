using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One trip in the game scene. Applies what the main menu chose (bus look and seats, service, start time),
/// provides the pause menu, detects the end of the trip (the last stop served), works out the score,
/// saves progress and shows the result screen.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameSession : MonoBehaviour
{
    public BusController bus;
    public TripManager trip;
    public RoadPath road;

    BusOption option;
    RouteInfo route;
    string service;
    GameClock clock;
    DrivingStats stats;
    BusDamage damage;
    BusState state;
    bool wearSaved;

    bool departed, ended;
    float startMinutes;
    RectTransform canvas;
    GameObject pausePanel, resultPanel;

    // ------------------------------------------------------------------ setup (before any Start)

    void Awake()
    {
        GameSettings.EnsureLoaded();
        if (bus == null) bus = FindAnyObjectByType<BusController>();
        if (trip == null) trip = FindAnyObjectByType<TripManager>();
        if (road == null) road = FindAnyObjectByType<RoadPath>();
        clock = FindAnyObjectByType<GameClock>();

        option = BusCatalog.Get(SessionConfig.BusId);
        route = BusCatalog.GetRoute(SessionConfig.RouteId);
        service = option.services[Mathf.Clamp(SessionConfig.ServiceIndex, 0, option.services.Length - 1)];

        if (clock != null)
        {
            clock.startHour = SessionConfig.StartHour;
            clock.realTime = SessionConfig.IsLive;
            clock.gameMinutesPerRealSecond = ClockRate();
        }
        if (trip != null) trip.serviceId = option.fareId;
        var seats = bus.GetComponent<BusSeats>();
        if (seats != null) seats.SetCapacity(option.seats);

        // each bus type drives and sounds a little different; the workshop upgrades and the bus's condition on top
        state = SaveSystem.StateOf(option.id);
        bus.speedScale = option.speedScale * BusCatalog.SpeedBoost(state.engine);
        bus.torqueScale = option.torqueScale * BusCatalog.TorqueBoost(state.engine);
        bus.brakeScale = BusCatalog.BrakeBoost(state.brakes);
        bus.upgradeGrip = BusCatalog.GripBoost(state.tyres);
        bus.condition = state.condition;
        bus.SetManual(GameSettings.Manual);
        if (trip != null) trip.demandScale *= BusCatalog.DemandBoost(state.comfort);
        SessionConfig.InTrip = true;
        // a hired conductor riding along sells more tickets (and is paid from the trip)
        conductor = FleetSystem.Person(SessionConfig.ConductorId);
        if (conductor != null && FleetSystem.PersonBusy(conductor.id)) conductor = null;
        if (conductor != null && trip != null) trip.demandScale *= 1.05f + 0.025f * conductor.skill;
        var audio = bus.GetComponent<BusAudio>();
        if (audio != null) audio.cabinNoise = option.cabinNoise * (1f - 0.1f * state.comfort);
        damage = bus.GetComponent<BusDamage>();
        if (damage == null) damage = bus.gameObject.AddComponent<BusDamage>();
        Paint(option);
        Dress(option);

        // Semi-fast and non-stop do not serve the village stop: switch it off before the managers look for stops
        foreach (var z in FindObjectsByType<BusStop>())
            if (!BusCatalog.Serves(service, z)) z.gameObject.SetActive(false);

        // Weather chosen in the menu (older scenes have no WeatherSystem yet: add one)
        var weather = FindAnyObjectByType<WeatherSystem>();
        if (weather == null) weather = new GameObject("Weather").AddComponent<WeatherSystem>();
        weather.kind = (WeatherKind)Mathf.Clamp(SessionConfig.Weather, 0, 2);
        var factory = FindAnyObjectByType<PassengerFactory>();
        if (factory != null && weather.streakMaterial == null) weather.streakMaterial = factory.placeholderMaterial;

        stats = bus.GetComponent<DrivingStats>();
        if (stats == null) stats = bus.gameObject.AddComponent<DrivingStats>();
        if (bus.GetComponent<FuelSystem>() == null) bus.gameObject.AddComponent<FuelSystem>();

        // breakdown service, the mirrors and the wipers (older scenes may not have them)
        if (GetComponent<TowService>() == null) gameObject.AddComponent<TowService>();
        if (GetComponent<Vendors>() == null) gameObject.AddComponent<Vendors>();
        if (GetComponent<TripMissions>() == null) gameObject.AddComponent<TripMissions>();
        if (GetComponent<TrafficRules>() == null) gameObject.AddComponent<TrafficRules>();
        if (bus.GetComponent<BusWipers>() == null) bus.gameObject.AddComponent<BusWipers>();
        if (bus.GetComponent<Cockpit>() == null) bus.gameObject.AddComponent<Cockpit>();      // the driver's cab in the driver's view
        if (FindAnyObjectByType<VergePlants>() == null) new GameObject("VergePlants").AddComponent<VergePlants>();   // roadside ground cover
        if (FindAnyObjectByType<FarTerrain>() == null) new GameObject("FarTerrain").AddComponent<FarTerrain>();     // the hills on the horizon
    }

    /// <summary>Paint the placeholder bus in the chosen bus's colours (the real models will carry their own paint).</summary>
    StaffMember conductor;

    void Paint(BusOption o)
    {
        foreach (var r in bus.GetComponentsInChildren<Renderer>())
        {
            var shared = r.sharedMaterial;
            if (shared == null) continue;
            if (shared.name == "Bus_Red") Tint(r, o.body);
            else if (shared.name == "Bus_Yellow") Tint(r, o.accent);
        }
    }

    /// <summary>Destination board shows where this trip goes; AC buses get the roof AC unit.</summary>
    void Dress(BusOption o)
    {
        BusSkin.Apply(bus.transform, o);      // AC coach / sleeper looks, the roof AC unit, the roof carrier
        var parts = route.name.Split('\u2192');
        string to = parts.Length > 1 ? parts[1].Split('(')[0].Trim() : route.finalStopId;
        DestBoard.Apply(bus.transform, to);
    }

    static void Tint(Renderer r, Color c)
    {
        var m = r.material;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    /// <summary>
    /// Settings > Day speed. Auto: the clock runs so that the whole trip takes as long on the clock as the real bus journey
    /// (route.busMinutes, e.g. about 2 hours Nagpur - Wardha), from the road length and a typical driving speed plus the stops.
    /// </summary>
    public float ClockRate()
    {
        if (GameSettings.DaySpeed != 0 || route == null || road == null) return GameSettings.GameMinutesPerRealSecond;
        int stops = Mathf.Max(0, FindObjectsByType<BusStop>().Select(z => z.stopId).Distinct().Count() - 1);
        float seconds = road.Length / 9.5f + stops * 35f + 40f;                       // about 34 km/h average and the stops
        float realMinutes = route.busMinutes > 0f ? route.busMinutes : route.km / 38f * 60f;
        return Mathf.Clamp(realMinutes / seconds, 0.05f, 3f);
    }

    /// <summary>The crew: a driver at the wheel (hidden in the driver's own view) and a conductor by the door.</summary>
    void SpawnCrew()
    {
        var factory = FindAnyObjectByType<PassengerFactory>();
        var template = factory != null ? factory.placeholderMaterial : null;
        var driver = HumanBuilder.Create(HumanBuilder.Kind.Staff, template, 3);
        driver.name = "Driver";
        driver.transform.SetParent(bus.transform, false);
        driver.transform.localPosition = new Vector3(0.55f, 1.0f, 3.98f);
        var da = driver.GetComponent<HumanAnimator>(); da.driving = true; da.Set(0f, true, false);
        driver.AddComponent<CrewPose>().sitting = true;
        var conductor = HumanBuilder.Create(HumanBuilder.Kind.Staff, template, 11);
        conductor.name = "Conductor";
        conductor.transform.SetParent(bus.transform, false);
        conductor.transform.localPosition = new Vector3(-0.45f, 1.0f, 3.15f);
        conductor.transform.localRotation = Quaternion.Euler(0f, -60f, 0f);
        conductor.AddComponent<CrewPose>();
        var rig = FindAnyObjectByType<CameraRig>();
        if (rig != null) rig.driverModel = driver;
    }

    void Start()
    {
        UiKit.EnsureEventSystem();
        SpawnCrew();
        // the police are out on this road today: one or two nakabandi checkpoints (none on the expressway main line)
        if (road != null) PoliceCheckpoint.PlanTrip(road, FindAnyObjectByType<WorldStreamer>(), Random.Range(1, int.MaxValue));
        if (FindAnyObjectByType<JunctionPolice>() == null) new GameObject("JunctionPolice").AddComponent<JunctionPolice>();   // traffic police at the chowks
        if (GetComponent<DriverNeeds>() == null) gameObject.AddComponent<DriverNeeds>();      // sleep and hunger, rest stops
        if (GetComponent<HotelHalt>() == null) gameObject.AddComponent<HotelHalt>();          // the meal halt at a highway food plaza
        if (GetComponent<FlyingSquad>() == null) gameObject.AddComponent<FlyingSquad>();      // MSRTC ticket inspectors at a stop
        if (GetComponent<TunnelLight>() == null) gameObject.AddComponent<TunnelLight>();      // the light in the tunnel bores
        TollPlaza.PlanTrip(road, FindAnyObjectByType<WorldStreamer>(), route != null ? route.km : (road != null ? road.Length / 1000f : 0f));   // Samruddhi: entry and exit toll plazas
        if (GetComponent<RoundaboutNotice>() == null) gameObject.AddComponent<RoundaboutNotice>();   // the roundabouts on the town side of the plazas
        if (SessionConfig.Mode == SessionConfig.PlayMode.Story && Story.Get(SessionConfig.Chapter) != null) story = gameObject.AddComponent<StoryDirector>();
        StartCoroutine(ModeBanner());
        BuildPauseButton();
        if (FindAnyObjectByType<Navigator>() == null) gameObject.AddComponent<Navigator>();    // satnav: rerouting over the city streets
        if (FindAnyObjectByType<StreetTraffic>() == null) new GameObject("StreetTraffic").AddComponent<StreetTraffic>();   // the cities' own traffic
        if (FindAnyObjectByType<Minimap>() == null) gameObject.AddComponent<Minimap>();
        if (FindAnyObjectByType<StandCrowd>() == null) new GameObject("StandCrowd").AddComponent<StandCrowd>();
        if (trip != null) trip.StopFinished += OnStopFinished;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    void OnApplicationPause(bool paused) { if (paused && departed && !ended && bus != null && option != null) SaveSystem.RecordWear(option.id, bus.condition, 0f); }

    void OnDestroy()
    {
        SessionConfig.InTrip = false;
        if (trip != null) trip.StopFinished -= OnStopFinished;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    // ------------------------------------------------------------------ trip flow

    void Update()
    {
        if (ended || road == null) return;
        if (!departed)
        {
            road.Project(bus.transform.position, out float s, out _);
            if (s > 25f && bus.SpeedKmh > 5f)
            {
                departed = true;
                stats.Recording = true;
                startMinutes = Time.time;            // timetable minutes: 1 real second = 1 minute, also in live-clock mode
            }
        }
        if (EscapePressed()) TogglePause();
    }

    static bool EscapePressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);
#elif ENABLE_INPUT_SYSTEM
        return UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return false;
#endif
    }

    void OnStopFinished()
    {
        if (ended || !departed) return;
        if (trip.LastServedId == route.finalStopId) EndTrip();
    }

    class Result
    {
        public float elapsed, driving, scheduled;
        public bool onTime;
        public int requiredStops, servedStops, passengers, earnings, harsh, crashes;
        public int pStops, pMissed, pTime, pBraking, pCrash, pPax, pMissions, missionsDone, score, stars;
        public int bonus, allowance, walletGain, tow, fines, diesel, missionsFailed;
        public float conditionBefore, conditionAfter;
        public bool newBest;
        public int moneyAfter;
    }

    void EndTrip()
    {
        ended = true;
        stats.Recording = false;

        var r = new Result();
        r.elapsed = Time.time - startMinutes;
        r.driving = r.elapsed - trip.DwellMinutes;
        r.scheduled = BusCatalog.ScheduledMinutes(service, route.km);
        r.onTime = r.driving <= r.scheduled;

        var required = FindObjectsByType<BusStop>().Where(s => s.required && s.order > 0).Select(s => s.stopId).Distinct().ToList();
        r.requiredStops = required.Count;
        r.servedStops = required.Count(BusStop.IsServed);
        r.passengers = trip.TotalBoarded;
        r.earnings = trip.Earnings;
        r.harsh = stats.HarshBrakes;
        r.crashes = TrafficManager.Crashes;

        r.pStops = 200 * r.servedStops;
        r.pMissed = -300 * (r.requiredStops - r.servedStops);
        r.pTime = r.onTime ? 300 : -Mathf.Min(300, Mathf.RoundToInt(r.driving - r.scheduled));
        r.pBraking = Mathf.Max(0, 200 - 20 * r.harsh);
        r.pCrash = -250 * r.crashes;
        r.pPax = 2 * r.passengers;
        r.pMissions = TripMissions.Points; r.missionsDone = TripMissions.Done;
        r.score = Mathf.Max(0, r.pStops + r.pMissed + r.pTime + r.pBraking + r.pCrash + r.pPax + r.pMissions);
        r.stars = r.score >= 850 ? 3 : r.score >= 600 ? 2 : 1;

        r.bonus = r.score;                                                  // one rupee per score point
        r.allowance = Mathf.RoundToInt(route.km * BusCatalog.AllowancePerKm * (r.onTime ? 1.25f : 1f));   // driver's pay for the distance
        r.tow = TowService.Charges + (conductor != null ? conductor.wage : 0);
        if (conductor != null) { conductor.trips++; conductor.km += route.km; }
        r.fines = TrafficRules.Fines; r.diesel = FuelSystem.Cost + DriverNeeds.FoodCost; r.missionsFailed = TripMissions.Failed;   // diesel and the driver's meals
        r.walletGain = r.earnings + r.bonus + r.allowance - r.tow - r.fines - r.diesel;          // damage is paid for in the garage workshop; the tow van from the pay
        r.conditionBefore = damage != null ? damage.StartCondition : 100f;
        r.conditionAfter = bus.condition;
        SaveWear();
        if (SessionConfig.Mode == SessionConfig.PlayMode.FreeDrive)
        {
            // free drive: no score, no timetable, nothing towards unlocks; the ticket money is kept, diesel and fines paid
            r.walletGain = r.earnings - r.tow - r.fines - r.diesel;
            FleetSystem.ReportOwnTrip(route.name, r.passengers, 0, r.earnings, r.tow + r.fines + r.diesel, true);
            SaveSystem.Data.money += r.walletGain;
            SaveSystem.Save();
            r.moneyAfter = SaveSystem.Data.money;
            ShowFreeDriveResult(r);
            return;
        }
        if (story != null) storyOutcome = story.Judge(r.onTime, r.crashes, r.fines);
        FleetSystem.ReportOwnTrip(route.name, r.passengers, r.stars, r.earnings + r.bonus + r.allowance, r.tow + r.fines + r.diesel, false);
        r.newBest = SaveSystem.RecordTrip(route.id, r.score, r.stars, r.walletGain, r.earnings, r.passengers);
        r.moneyAfter = SaveSystem.Data.money;

        ShowResult(r);
    }

    // ------------------------------------------------------------------ UI

    void EnsureCanvas()
    {
        if (canvas == null) canvas = UiKit.NewCanvas("SessionCanvas", 20, transform);
    }

    void BuildPauseButton()
    {
        EnsureCanvas();
        var btn = UiKit.RoundIcon(canvas, "Pause", Ic.Pause, new Vector2(0f, 1f), new Vector2(70f, -66f), 96f, TogglePause);   // top left, as in the truck sims
        btn.image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
    }

    void TogglePause()
    {
        if (ended) return;
        if (pausePanel != null) { ClosePause(); return; }
        MarathiVoice.StopSpeaking();
        EnsureCanvas();
        Time.timeScale = 0f;
        AudioListener.pause = true;
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.7f), "PauseOverlay");
        pausePanel = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.34f, 0.10f, 0.66f, 0.90f);
        UiKit.Paithani(panel.transform, 0.05f, 1f, 0.95f, 1f, 14f).rectTransform.anchoredPosition = new Vector2(0f, -8f);
        var col = UiKit.VBox(panel.transform, "Col", 16f, 30f);
        var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        UiKit.Label(col, "PAUSED", 60, TextAnchor.MiddleCenter, null, 90f);
        UiKit.MakeButton(col, "RESUME", 44, UiKit.Selected, ClosePause, -1f, 100f, Ic.Play);
        UiKit.MakeButton(col, "SETTINGS", 40, UiKit.Button, () => SettingsPanel.Show(canvas, null), -1f, 90f, Ic.Settings);
        UiKit.MakeButton(col, "CALL TOW VAN", 40, UiKit.Button, () => { ClosePause(); var tow = GetComponent<TowService>(); if (tow != null) tow.Ask(); }, -1f, 90f, Ic.Build);
        UiKit.MakeButton(col, "RESTART TRIP", 40, UiKit.Button, () => { SaveWear(); SceneLoader.Load(SceneManager.GetActiveScene().name); }, -1f, 90f, Ic.Replay);
        UiKit.MakeButton(col, "QUIT TO MENU", 40, UiKit.Button, QuitToMenu, -1f, 90f, Ic.Home);
        if (Application.isEditor || Debug.isDebugBuild)       // test control only, not in release builds
            UiKit.MakeButton(col, "TEST: SKIP 1 HOUR", 30, new Color(1f, 1f, 1f, 0.05f), () => { if (GameClock.Instance != null) GameClock.Instance.Skip(60f); }, -1f, 70f, Ic.Timer);
    }

    void ClosePause()
    {
        if (pausePanel != null) Destroy(pausePanel);
        pausePanel = null;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    /// <summary>Leaving a trip early still pays the ticket money already collected.</summary>
    void PayCollected()
    {
        if (ended || !departed || trip == null || trip.Earnings <= 0) return;
        SaveSystem.Data.money += trip.Earnings;
        SaveSystem.Save();
        ended = true;
    }

    /// <summary>The bus keeps its wear and damage, also when a trip is left early.</summary>
    void SaveWear()
    {
        if (wearSaved || option == null || bus == null) return;
        wearSaved = true;
        SaveSystem.RecordWear(option.id, bus.condition, damage != null ? damage.KmDriven : 0f);
    }

    void QuitToMenu()
    {
        PayCollected();
        SaveWear();
        Time.timeScale = 1f;
        AudioListener.pause = false;
        SceneLoader.Load("MainMenu");
    }

    StoryDirector story;

    /// <summary>A moment after the start: which way you are playing (free drive, or the story chapter and its goal).</summary>
    System.Collections.IEnumerator ModeBanner()
    {
        yield return new WaitForSeconds(2.5f);
        var hud = FindAnyObjectByType<StopHud>();
        if (hud == null) yield break;
        if (SessionConfig.Mode == SessionConfig.PlayMode.FreeDrive)
            hud.Toast("FREE DRIVE  -  NO TIMETABLE, NO DUTY: DRIVE YOUR WAY", Ic.Route, UiKit.Selected);
        else if (SessionConfig.Mode == SessionConfig.PlayMode.Story && Story.Get(SessionConfig.Chapter) != null)
            hud.Toast("STORY  " + Story.Get(SessionConfig.Chapter).title + "  -  " + Story.Get(SessionConfig.Chapter).tagline.ToUpperInvariant(), Ic.Flag, UiKit.Selected);
    }
    (bool won, StoryChapter.Line[] lines, int reward)? storyOutcome;

    /// <summary>The end of a free drive: what was driven, no score.</summary>
    void ShowFreeDriveResult(Result r)
    {
        EnsureCanvas();
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.78f), "ResultOverlay");
        resultPanel = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.26f, 0.16f, 0.74f, 0.84f);
        UiKit.Paithani(panel.transform, 0.05f, 1f, 0.95f, 1f, 14f).rectTransform.anchoredPosition = new Vector2(0f, -8f);
        var col = UiKit.VBox(panel.transform, "Col", 10f, 30f);
        var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        UiKit.Label(col, "FREE DRIVE", 58, TextAnchor.MiddleCenter, UiKit.Selected, 80f);
        UiKit.Label(col, $"{option.name} · {route.name}", 30, TextAnchor.MiddleCenter, UiKit.Muted, 44f);
        Line(col, "Distance", $"{(damage != null ? damage.KmDriven : route.DriveKm):0.0} km", 0);   // driven km (the speedometer's)
        Line(col, "Time on the road", $"{r.elapsed:0} min", 0);
        Line(col, "Passengers", $"{r.passengers} carried", 0);
        Line(col, "Crashes", $"{r.crashes}", 0);
        if (r.fines > 0) Line(col, "Traffic fines", $"{TrafficRules.Count} fine(s): ₹{r.fines:N0}", 0);
        UiKit.Label(col, $"Tickets ₹{r.earnings:N0}" + (r.fines > 0 ? $"  −  fines ₹{r.fines:N0}" : "") + (r.diesel > 0 ? $"  −  diesel{(DriverNeeds.FoodCost > 0 ? " and meals" : "")} ₹{r.diesel:N0}" : "") + (r.tow > 0 ? $"  −  tow van ₹{r.tow:N0}" : "") + $"  =  ₹{r.walletGain:N0}", 32, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 50f);
        UiKit.Label(col, $"Wallet  ₹{r.moneyAfter:N0}", 42, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 58f);
        var row = UiKit.HBox(col, "Buttons", 16f, 96f);
        UiKit.MakeButton(row, "DRIVE AGAIN", 38, UiKit.Selected, () => SceneLoader.Load(SceneManager.GetActiveScene().name), -1f, -1f, Ic.Replay);
        UiKit.MakeButton(row, "MAIN MENU", 38, UiKit.Button, QuitToMenu, -1f, -1f, Ic.Home);
        Time.timeScale = 0f;
        AudioListener.pause = true;
    }

    void ShowResult(Result r)
    {
        EnsureCanvas();
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.78f), "ResultOverlay");
        resultPanel = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.22f, 0.06f, 0.78f, 0.94f);
        UiKit.Paithani(panel.transform, 0.05f, 1f, 0.95f, 1f, 14f).rectTransform.anchoredPosition = new Vector2(0f, -8f);
        var col = UiKit.VBox(panel.transform, "Col", 8f, 28f);
        var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;

        if (storyOutcome.HasValue && story != null)
        {
            // the story chapter's outcome first: won or not, the closing lines, the reward
            var o = storyOutcome.Value;
            UiKit.Label(col, (o.won ? "CHAPTER WON  -  " : "CHAPTER LOST  -  ") + story.Chapter.title, 44, TextAnchor.MiddleCenter, o.won ? UiKit.Selected : new Color(1f, 0.5f, 0.45f), 58f);
            foreach (var line in o.lines)
            {
                var t = UiKit.Label(col, $"{line.who}:  \"{line.text}\"", 24, TextAnchor.MiddleCenter, Color.white, 58f);
                t.resizeTextForBestFit = true; t.resizeTextMaxSize = 24; t.resizeTextMinSize = 14;
            }
            if (o.reward > 0) UiKit.Label(col, $"Story reward  +₹{o.reward:N0}" + (SaveSystem.Data.storyDone < Story.Chapters.Length ? "   •   the next chapter is open" : "   •   the story is complete"), 28, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 40f);
        }
        else UiKit.Label(col, "TRIP COMPLETE", 58, TextAnchor.MiddleCenter, null, 76f);
        UiKit.Label(col, $"{option.name} · {service} · {route.name}", 30, TextAnchor.MiddleCenter, UiKit.Muted, 40f);
        UiKit.Label(col, $"{r.stars} / 3 STARS", 64, TextAnchor.MiddleCenter, UiKit.Selected, 84f);
        UiKit.Label(col, $"SCORE  {r.score:N0}" + (r.newBest ? "   NEW BEST!" : ""), 52, TextAnchor.MiddleCenter, UiKit.Selected, 70f);

        Line(col, "Stops served", $"{r.servedStops}/{r.requiredStops}", r.pStops + r.pMissed);
        Line(col, "On time", $"{r.driving:0} of {r.scheduled:0} min driving", r.pTime);
        bool compact = storyOutcome.HasValue;                              // the story's lines take the room
        if (!compact) Line(col, "Smooth braking", $"{r.harsh} harsh stop(s)", r.pBraking);
        if (!compact || r.crashes > 0) Line(col, "Crashes", $"{r.crashes}", r.pCrash);
        Line(col, "Passengers", $"{r.passengers} carried", r.pPax);
        Line(col, "Duty missions", $"{r.missionsDone} done, {r.missionsFailed} failed (no pay)", r.pMissions);
        if (r.fines > 0) Line(col, "Traffic fines", $"{TrafficRules.Count} fine(s): ₹{r.fines:N0}", 0);
        UiKit.Label(col, $"Tickets ₹{r.earnings:N0}  +  driver pay ₹{r.allowance:N0}  +  bonus ₹{r.bonus:N0}" + (r.tow > 0 ? $"  −  tow van / conductor ₹{r.tow:N0}" : "") + (r.fines > 0 ? $"  −  fines ₹{r.fines:N0}" : "") + (r.diesel > 0 ? $"  −  diesel{(DriverNeeds.FoodCost > 0 ? " and meals" : "")} ₹{r.diesel:N0}" : "") + $"  =  ₹{r.walletGain:N0}", 32, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 46f);
        if (!compact)
            UiKit.Label(col, $"Bus condition {r.conditionBefore:0}% → {r.conditionAfter:0}%" + (r.conditionAfter < 60f ? "   •   repair it in the garage" : ""),
                28, TextAnchor.MiddleCenter, r.conditionAfter < 40f ? new Color(1f, 0.5f, 0.45f) : UiKit.Muted, 40f);
        UiKit.Label(col, $"Wallet  ₹{r.moneyAfter:N0}", 42, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 56f);

        var row = UiKit.HBox(col, "Buttons", 16f, 96f);
        if (storyOutcome.HasValue)
        {
            // the story: on to the next chapter after a win, the same chapter again after a loss
            int next = SessionConfig.Chapter + 1;
            if (storyOutcome.Value.won && Story.Get(next) != null)
                UiKit.MakeButton(row, "NEXT CHAPTER", 38, UiKit.Selected, () =>
                {
                    Story.Prepare(next);
                    var nr = BusCatalog.GetRoute(SessionConfig.RouteId);
                    SceneLoader.Load(nr.scene);
                }, -1f, -1f, Ic.Flag);
            else UiKit.MakeButton(row, storyOutcome.Value.won ? "PLAY AGAIN" : "TRY AGAIN", 38, UiKit.Selected, () => SceneLoader.Load(SceneManager.GetActiveScene().name), -1f, -1f, Ic.Replay);
        }
        else if (SessionConfig.HasNextLeg)
        {
            // a long journey: drive on from this stand to the next city
            var next = BusCatalog.GetRoute(SessionConfig.JourneyLegs[SessionConfig.JourneyLeg + 1]);
            var parts = next.name.Split('→');
            UiKit.MakeButton(row, "CONTINUE TO " + (parts.Length > 1 ? parts[1].Trim() : next.name).ToUpperInvariant(), 38, UiKit.Selected, () =>
            {
                SessionConfig.JourneyLeg++;
                SessionConfig.RouteId = next.id;
                SceneLoader.Load(next.scene);
            }, -1f, -1f, Ic.Route);
        }
        else UiKit.MakeButton(row, "DRIVE AGAIN", 38, UiKit.Selected, () => SceneLoader.Load(SceneManager.GetActiveScene().name), -1f, -1f, Ic.Replay);
        UiKit.MakeButton(row, "MAIN MENU", 38, UiKit.Button, QuitToMenu, -1f, -1f, Ic.Home);

        Time.timeScale = 0f;   // freeze the world behind the result
        AudioListener.pause = true;
    }

    static void Line(Transform parent, string label, string detail, int points)
    {
        var row = UiKit.HBox(parent, "Line", 10f, 52f);
        var a = UiKit.Label(row, label, 32, TextAnchor.MiddleLeft);
        UiKit.Size(a.transform, 330f, -1f, 0f);
        UiKit.Label(row, detail, 28, TextAnchor.MiddleLeft, UiKit.Muted);
        var p = UiKit.Label(row, (points >= 0 ? "+" : "") + points, 34, TextAnchor.MiddleRight, points >= 0 ? new Color(0.5f, 1f, 0.55f) : new Color(1f, 0.5f, 0.45f));
        UiKit.Size(p.transform, 120f, -1f, 0f);
    }
}
