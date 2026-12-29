using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The meal halt at a highway food plaza (WorldSpec.roadside kind 3, built by RoadsideBuilder.HotelHalt), as MSRTC buses
/// make one on a long trip:
///   1.2 km before      a notice: the halt ahead, what it offers
///   in a bay           pull into one of the three bus bays and stop: the halt card shows what to do and what is done
///   door open          the passengers get down and walk along the covered walkway into the food plaza (their seats
///                      stay theirs); once all are in, they have their meal (the clock moves on 15 minutes)
///   back on board      they come out and walk back to their own seats (the door must be open for them)
///   complete           a notice when every required step is done: off, meal, all back on board - close the door and go
///   the driver         may eat at the plaza (₹120, 20 min) and/or sleep in the drivers' rest rooms (40 min), from the card
///   leaving early      drive off with people still inside and they come running: they are back at once, with a warning
/// Hunger and sleep go into DriverNeeds. Added by GameSession.
/// </summary>
public class HotelHalt : MonoBehaviour
{
    enum Stage { Idle, Parked, Out, Meal, Back, Done }

    BusController bus; RoadPath road; WorldStreamer ws; TripManager trip; BusDoors doors; StopHud hud;
    readonly List<RoadsideSite> sites = new List<RoadsideSite>();
    readonly HashSet<RoadsideSite> noticed = new HashSet<RoadsideSite>(), finished = new HashSet<RoadsideSite>();
    readonly List<PassengerAgent> away = new List<PassengerAgent>();
    RoadsideSite site;
    Stage stage;
    int arrived, returned;
    float stageT;
    bool driverAte, driverSlept;

    RectTransform canvas, panel; Text title, status; Button mealBtn, napBtn;
    readonly Text[] rowIcon = new Text[5], rowText = new Text[5];

    static readonly string[] Names = { "SAHYADRI FOOD PLAZA", "RAJGAD HIGHWAY RETREAT", "VARAD FOOD COURT", "SANTRA HIGHWAY INN" };
    const string Hotel = "", Dining = "", Bed = "", Done = "", Pending = "";
    const int MealMinutes = 15, DriverMealMinutes = 20, NapMinutes = 40, DriverMealRupees = 120;

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        trip = FindAnyObjectByType<TripManager>();
        if (bus == null || road == null || ws == null || ws.spec == null || ws.spec.roadside == null) { enabled = false; return; }
        doors = bus.GetComponent<BusDoors>();
        foreach (var s in ws.spec.roadside) if (s.kind == 3) sites.Add(s);
        if (sites.Count == 0) { enabled = false; return; }
        BuildPanel();
    }

    public static string NameOf(RoadsideSite s) => Names[Mathf.Abs(s.variant) % Names.Length];

    // ------------------------------------------------------------------ where things are

    float Edge(float s) => road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 0.2f;

    /// <summary>A point of the halt: d metres from the paved edge, z along the road from the site's centre.</summary>
    Vector3 At(RoadsideSite st, float d, float z)
    {
        float s = Mathf.Clamp(st.s + z, 0f, road.Length);
        road.PoseAt(s, st.side * (Edge(st.s) + d), out var p, out _);
        return p;
    }

    bool InBay(RoadsideSite st)
    {
        road.Project(bus.transform.position, out float s, out float lat);
        float d = lat * st.side - Edge(st.s);
        if (d < RoadsideBuilder.HaltBayIn - 2.2f || d > RoadsideBuilder.HaltBayOut + 2.2f) return false;
        bool inBay = false;
        foreach (float bz in RoadsideBuilder.HaltBays) if (Mathf.Abs(s - (st.s + bz)) < 9.5f) inBay = true;
        if (!inBay) return false;
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), 0f, out _, out var rr);
        return Mathf.Abs(Vector3.Dot(bus.transform.forward, rr * Vector3.forward)) > 0.85f;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        road.Project(bus.transform.position, out float busS, out _);
        // the notice ahead
        foreach (var st in sites)
        {
            float ahead = st.s - busS;
            if (ahead > 0f && ahead < 1200f && !noticed.Contains(st) && !finished.Contains(st))
            {
                noticed.Add(st);
                if (hud != null) hud.Toast($"HOTEL HALT IN {Mathf.CeilToInt(ahead / 100f) / 10f:0.0} KM  ·  {NameOf(st)}  ·  MEALS · REST ROOMS", Hotel, UiKit.Selected);
            }
        }
        if (stage == Stage.Idle)
        {
            foreach (var st in sites)
                if (!finished.Contains(st) && Mathf.Abs(st.s - busS) < 60f && bus.SpeedKmh < 1.2f && InBay(st)) { Begin(st); break; }
            return;
        }
        stageT += Time.deltaTime;
        bool inBay = InBay(site);
        // drove off before the halt was over: whoever is still off comes running
        if (!inBay && bus.SpeedKmh > 3f)
        {
            if (stage == Stage.Out || stage == Stage.Meal || stage == Stage.Back)
            {
                int left = 0;
                foreach (var p in away) if (p != null && p.OnBreak) { p.RecallFromBreak(); left++; }
                if (hud != null && left > 0) hud.Toast($"{left} PASSENGERS RAN BACK TO THE BUS  ·  WAIT FOR EVERYONE AT A HALT", Ic.Warning, UiKit.Red);
                finished.Add(site);
            }
            else if (stage == Stage.Parked) { /* drove on without stopping for the meal */ }
            else finished.Add(site);
            End();
            return;
        }
        switch (stage)
        {
            case Stage.Parked:
                if (doors != null && doors.IsOpen) SendOff();
                break;
            case Stage.Out:
                if (arrived >= away.Count || stageT > 75f)
                {
                    // everyone in (or the stragglers hurried along): the meal
                    foreach (var p in away) if (p != null && p.OnBreak && p.gameObject.activeSelf) p.gameObject.SetActive(false);
                    if (GameClock.Instance != null) GameClock.Instance.Skip(MealMinutes);
                    DriverNeeds.Refresh(0f, 0f, 1f, 0);
                    if (hud != null) hud.Toast($"PASSENGERS AT THEIR MEAL  ·  {MealMinutes} MIN", Dining, UiKit.Selected);
                    stage = Stage.Meal; stageT = 0f;
                }
                break;
            case Stage.Meal:
                if (stageT > 5f) CallBack();
                break;
            case Stage.Back:
                if (returned >= away.Count) Complete();
                else if (stageT > 90f)
                {
                    foreach (var p in away) if (p != null && p.OnBreak) p.RecallFromBreak();
                    Complete();
                }
                break;
        }
        Paint();
    }

    void Begin(RoadsideSite st)
    {
        site = st; stage = Stage.Parked; stageT = 0f;
        Debug.Log($"HOTELHALT: parked in a bay at {NameOf(st)} ({st.s:0} m), {(trip != null ? trip.OnBoard : 0)} on board");
        arrived = returned = 0; away.Clear(); driverAte = driverSlept = false;
        panel.gameObject.SetActive(true);
        Paint();
    }

    void SendOff()
    {
        away.Clear(); arrived = 0; returned = 0;
        if (trip != null)
            foreach (var p in new List<PassengerAgent>(trip.Passengers))
            {
                if (p == null || p.OnBreak) continue;
                var door = At(site, RoadsideBuilder.HaltWalk + 0.6f, Random.Range(-1.3f, 1.3f));
                if (p.GoForBreak(() => door, () => doors == null || doors.IsOpen, () => arrived++)) away.Add(p);
            }
        stage = away.Count > 0 ? Stage.Out : Stage.Done; stageT = 0f;
        Debug.Log($"HOTELHALT: door open, {away.Count} passengers going in");
        if (away.Count == 0) Complete();
    }

    void CallBack()
    {
        returned = 0;
        int k = 0;
        foreach (var p in away)
        {
            if (p == null) { returned++; continue; }
            var door = At(site, RoadsideBuilder.HaltWalk + 0.6f, Random.Range(-1.3f, 1.3f));
            // out in twos and threes, not all at once through one door
            var pp = p;
            StartCoroutine(Later(0.5f * k++, () => { if (pp != null && pp.OnBreak) pp.BackFromBreak(door, () => doors == null || doors.IsOpen, () => returned++); else returned++; }));
        }
        stage = Stage.Back; stageT = 0f;
        if (hud != null) hud.Toast("MEAL OVER  ·  PASSENGERS COMING BACK  ·  KEEP THE DOOR OPEN", Ic.Door, UiKit.Selected);
    }

    System.Collections.IEnumerator Later(float t, System.Action a) { yield return new WaitForSeconds(t); a(); }

    void Complete()
    {
        stage = Stage.Done; stageT = 0f;
        finished.Add(site);
        Debug.Log($"HOTELHALT: complete - {returned} / {away.Count} back on board, driver ate {driverAte}, rested {driverSlept}, passengers' hunger {DriverNeeds.PassengerHunger:0.00}");
        int n = away.Count;
        if (hud != null) hud.Toast(n > 0 ? $"HALT COMPLETE  ·  ALL {n} PASSENGERS BACK ON BOARD  ·  CLOSE THE DOOR AND DRIVE ON" : "HALT COMPLETE  ·  DRIVE ON WHEN READY", Done, UiKit.Go);
        Paint();
    }

    void End()
    {
        stage = Stage.Idle; site = null; away.Clear();
        panel.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ the driver's own break

    void DriverMeal()
    {
        if (driverAte || stage == Stage.Idle) return;
        driverAte = true;
        // eaten with the passengers' meal if that is on now; otherwise the clock moves on for it
        if (stage != Stage.Out && stage != Stage.Meal && GameClock.Instance != null) GameClock.Instance.Skip(DriverMealMinutes);
        DriverNeeds.Refresh(0.2f, 1f, 0f, DriverMealRupees);
        if (hud != null) hud.Toast($"DRIVER'S MEAL DONE  ·  HUNGER RESTORED  ·  {DriverMealMinutes} MIN  ·  -₹{DriverMealRupees}", Dining, UiKit.Go);
        Paint();
    }

    void DriverNap()
    {
        if (driverSlept || stage == Stage.Idle) return;
        driverSlept = true;
        if (GameClock.Instance != null) GameClock.Instance.Skip(NapMinutes);
        DriverNeeds.Refresh(1f, 0f, 0f, 0);
        if (hud != null) hud.Toast($"DRIVER'S REST DONE  ·  FATIGUE RESTORED  ·  SLEPT {NapMinutes} MIN IN THE DRIVERS' ROOM", Bed, UiKit.Go);
        Paint();
    }

    // ------------------------------------------------------------------ the card

    void BuildPanel()
    {
        canvas = UiKit.NewCanvas("HaltCanvas", 6, transform);
        var img = UiKit.Img(canvas, "HaltPanel", UiKit.Rounded, new Color(0.03f, 0.04f, 0.06f, 0.86f), new Vector2(0f, 1f), new Vector2(140f, -24f), new Vector2(540f, 300f));
        img.rectTransform.pivot = new Vector2(0f, 1f);
        panel = img.rectTransform;
        var accent = UiKit.Area(panel, "Accent", 0f, 0.06f, 0.01f, 0.94f).gameObject.AddComponent<Image>();
        accent.color = UiKit.Go; accent.raycastTarget = false;
        title = UiKit.Label(panel, "", 30, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(title.rectTransform, 0.04f, 0.84f, 0.97f, 0.98f);
        status = UiKit.Label(panel, "", 22, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(status.rectTransform, 0.04f, 0.72f, 0.97f, 0.85f);
        status.resizeTextForBestFit = true; status.resizeTextMinSize = 14; status.resizeTextMaxSize = 22;
        // the steps: the three the halt needs on the left, the driver's own two (optional) on the right
        for (int i = 0; i < 5; i++)
        {
            bool right = i >= 3;
            float x0 = right ? 0.56f : 0.04f, y1 = 0.70f - (right ? i - 3 : i) * 0.14f, y0 = y1 - 0.13f;
            rowIcon[i] = UiKit.Icon(panel, Pending, 24, UiKit.Muted);
            UiKit.Place(rowIcon[i].rectTransform, x0, y0, x0 + 0.05f, y1);
            rowText[i] = UiKit.Label(panel, "", 20, TextAnchor.MiddleLeft, Color.white, -1f, true);
            UiKit.Place(rowText[i].rectTransform, x0 + 0.055f, y0, right ? 0.98f : 0.55f, y1);
            rowText[i].resizeTextForBestFit = true; rowText[i].resizeTextMinSize = 12; rowText[i].resizeTextMaxSize = 20;
        }
        var row = UiKit.HBox(panel, "DriverChoices", 12f);
        UiKit.Place(row, 0.04f, 0.04f, 0.96f, 0.25f);
        mealBtn = UiKit.MakeButton(row, $"DRIVER'S MEAL  ₹{DriverMealRupees}", 20, UiKit.Button, DriverMeal, -1f, -1f, Dining).button;
        napBtn = UiKit.MakeButton(row, $"REST ROOM  {NapMinutes} MIN", 20, UiKit.Button, DriverNap, -1f, -1f, Bed).button;
        panel.gameObject.SetActive(false);
    }

    void Row(int i, bool done, string text)
    {
        rowIcon[i].text = done ? Done : Pending;
        rowIcon[i].color = done ? UiKit.Go : UiKit.Muted;
        rowText[i].text = text;
        rowText[i].color = done ? Color.white : new Color(1f, 1f, 1f, 0.8f);
    }

    void Paint()
    {
        if (panel == null || site == null) return;
        int n = away.Count, total = trip != null ? trip.OnBoard : 0;
        title.text = "HOTEL HALT  ·  " + NameOf(site);
        bool none = stage == Stage.Done && n == 0;
        bool off = none || stage >= Stage.Meal || (stage == Stage.Out && arrived >= n), meal = none || stage >= Stage.Back, back = stage == Stage.Done;
        status.text = stage switch
        {
            Stage.Parked => total > 0 ? "OPEN THE DOOR: THE PASSENGERS GET DOWN FOR THEIR MEAL" : "NO PASSENGERS ON BOARD  ·  TAKE YOUR OWN BREAK",
            Stage.Out => $"PASSENGERS WALKING TO THE PLAZA  {arrived} / {n}",
            Stage.Meal => $"MEAL BREAK  ·  {MealMinutes} MIN",
            Stage.Back => $"COMING BACK  ·  KEEP THE DOOR OPEN  {returned} / {n}",
            Stage.Done => "HALT COMPLETE  ·  CLOSE THE DOOR AND DRIVE ON",
            _ => ""
        };
        status.color = stage == Stage.Done ? UiKit.Go : UiKit.Selected;
        Row(0, off, n > 0 ? $"PASSENGERS OFF  {Mathf.Min(arrived, n)} / {n}" : "PASSENGERS OFF");
        Row(1, meal, $"PASSENGERS' MEAL  {MealMinutes} MIN");
        Row(2, back, n > 0 ? $"BACK ON BOARD  {Mathf.Min(returned, n)} / {n}" : "BACK ON BOARD");
        Row(3, driverAte, "DRIVER'S MEAL (OPTIONAL)");
        Row(4, driverSlept, "DRIVER'S REST (OPTIONAL)");
        mealBtn.interactable = !driverAte; napBtn.interactable = !driverSlept;
    }
}
