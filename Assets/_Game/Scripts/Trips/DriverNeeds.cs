using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What a long trip does to the people in the bus, on the game clock (the trip runs as long as the real bus journey):
///   driver's sleep      0 rested .. 1 exhausted: +1 in 7 hours at the wheel, faster at night (22:00 - 05:00)
///   driver's hunger     0 fed .. 1 starving: +1 in 5 hours
///   passengers' hunger  0 .. 1: +1 in 4 hours while they are on board
/// Three small rings in the HUD's left column show them (green, amber, red); a tap shows the details and how far the next
/// rest stop is. Tired, the driver's eyes close for a moment now and then (the screen goes dark); hungry passengers ask
/// for a tea break.
/// Rest stops: stop beside a dhaba or a hotel (roadside sites) and the break card offers a tea break (10 min), a meal
/// (25 min, ₹ for the driver's thali; the passengers buy their own) or a nap (40 min); the clock moves on by that much.
/// Added by GameSession.
/// </summary>
public class DriverNeeds : MonoBehaviour
{
    public static float Sleep { get; private set; }
    public static float Hunger { get; private set; }
    public static float PassengerHunger { get; private set; }
    public static int FoodCost { get; private set; }               // the driver's meals on this trip (from the pay, like the diesel)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { Sleep = Hunger = PassengerHunger = 0f; FoodCost = 0; }

    const string SleepGlyph = "", FoodGlyph = "", PeopleGlyph = "", CafeGlyph = "";
    BusController bus; RoadPath road; WorldStreamer ws; StopHud hud; TripManager trip;
    RectTransform canvas, card, breakCard;
    Image[] rings = new Image[3];
    Image blink; Text cardText;
    float lastClock = -1f, blinkT, nextBlink = 40f, toastT, stopT;
    bool breakOffered;

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        trip = FindAnyObjectByType<TripManager>();
        if (bus == null || road == null) { enabled = false; return; }
        // how the day has gone before the trip: a morning start is fresh, a night start has a day behind it
        float hour = GameClock.Instance != null ? GameClock.Instance.MinutesOfDay / 60f : 8f;
        Sleep = Mathf.Clamp01(hour < 6f ? 0.55f : (hour - 6f) / 16f * 0.55f) + Random.Range(0f, 0.08f);
        // meals at 07:00 (tea and breakfast before the duty), 13:00 and 20:00; a driver comes on duty fed, whatever the hour
        // (a 07:49 start had counted the hours since the last night's dinner and opened the trip with "YOU ARE HUNGRY")
        float lastMeal = hour >= 20f ? 20f : hour >= 13f ? 13f : hour >= 7f ? 7f : -4f;
        float sinceMeal = Mathf.Repeat(hour - lastMeal, 12f);
        Hunger = Mathf.Clamp(0.08f + sinceMeal / 5f * 0.6f, 0f, 0.45f);
        PassengerHunger = 0.1f;
        FoodCost = 0;
        Build();
    }

    // ------------------------------------------------------------------ the HUD

    void Build()
    {
        canvas = UiKit.NewCanvas("NeedsCanvas", 5, transform);
        string[] glyphs = { SleepGlyph, FoodGlyph, PeopleGlyph };
        // three small rings in the left column, between the duty button and the left indicator
        for (int i = 0; i < 3; i++)
        {
            float y = 671f + (1 - i) * 50f;
            var back = UiKit.Img(canvas, "Need" + i, UiKit.Circle, new Color(0.03f, 0.04f, 0.06f, 0.78f), new Vector2(0f, 0f), new Vector2(70f, y), new Vector2(46f, 46f));
            back.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var ring = UiKit.Img(back.transform, "Ring", UiKit.Ring, Color.green, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            ring.rectTransform.pivot = new Vector2(0.5f, 0.5f); ring.raycastTarget = false;
            ring.type = Image.Type.Filled; ring.fillMethod = Image.FillMethod.Radial360; ring.fillOrigin = (int)Image.Origin360.Top; ring.fillClockwise = true;
            rings[i] = ring;
            var icon = UiKit.Icon(back.transform, glyphs[i], 22, Color.white);
            UiKit.Place(icon.rectTransform, 0f, 0f, 1f, 1f);
            back.gameObject.AddComponent<Button>().onClick.AddListener(ToggleCard);
        }
        // the details card (tap a ring)
        var c = UiKit.Img(canvas, "NeedsCard", UiKit.Rounded, new Color(0.03f, 0.04f, 0.07f, 0.92f), new Vector2(0f, 0f), new Vector2(110f, 600f), new Vector2(430f, 150f));
        c.type = Image.Type.Sliced; c.rectTransform.pivot = new Vector2(0f, 0f);
        card = c.rectTransform;
        cardText = UiKit.Label(card, "", 22, TextAnchor.MiddleLeft, Color.white);
        UiKit.Place(cardText.rectTransform, 0.05f, 0.05f, 0.97f, 0.95f);
        card.gameObject.AddComponent<Button>().onClick.AddListener(ToggleCard);
        card.gameObject.SetActive(false);
        // the eyes closing for a moment (tired)
        blink = UiKit.Img(canvas, "Blink", null, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000f, 3000f));
        blink.raycastTarget = false;
    }

    void ToggleCard() { card.gameObject.SetActive(!card.gameObject.activeSelf); if (card.gameObject.activeSelf) PaintCard(); }

    static Color Level(float v) => v < 0.5f ? Color.Lerp(new Color(0.3f, 0.85f, 0.4f), new Color(1f, 0.75f, 0.15f), v * 2f) : Color.Lerp(new Color(1f, 0.75f, 0.15f), new Color(0.95f, 0.22f, 0.15f), (v - 0.5f) * 2f);

    void PaintCard()
    {
        string next = NextRest(out float km);
        cardText.text = $"Sleep  {Sleep * 100f:0}%     Hunger  {Hunger * 100f:0}%\nPassengers hungry  {PassengerHunger * 100f:0}%\n" +
                        (next != null ? $"Next {next}: {km:0.0} km" : "No rest stop ahead on this road");
    }

    // ------------------------------------------------------------------ the clock and the effects

    void Update()
    {
        if (Time.timeScale == 0f) return;
        var gc = GameClock.Instance;
        if (gc != null)
        {
            float now = gc.MinutesOfDay;
            if (lastClock >= 0f)
            {
                float minutes = Mathf.Repeat(now - lastClock, 1440f);
                if (minutes > 120f) minutes = 0f;                         // a skip (a break) is handled by Rest()
                float h = minutes / 60f, hour = now / 60f;
                bool night = hour >= 22f || hour < 5f;
                bool moving = bus.SpeedKmh > 3f;
                Sleep = Mathf.Clamp01(Sleep + h / 7f * (night ? 1.7f : 1f) * (moving ? 1f : 0.5f));
                Hunger = Mathf.Clamp01(Hunger + h / 5f);
                bool aboard = trip == null || trip.OnBoard > 0;
                if (aboard) PassengerHunger = Mathf.Clamp01(PassengerHunger + h / 4f);
            }
            lastClock = now;
        }
        float[] v = { Sleep, Hunger, PassengerHunger };
        for (int i = 0; i < 3; i++) { rings[i].fillAmount = Mathf.Max(0.04f, v[i]); rings[i].color = Level(v[i]); }
        if (card.gameObject.activeSelf && Time.frameCount % 30 == 0) PaintCard();
        if (hud == null) hud = FindAnyObjectByType<StopHud>();

        // tired: the eyes close for a moment now and then (more often as it gets worse)
        float dt = Time.deltaTime;
        if (Sleep > 0.72f && bus.SpeedKmh > 20f)
        {
            nextBlink -= dt;
            if (nextBlink <= 0f) { blinkT = 0.55f + (Sleep - 0.72f) * 1.2f; nextBlink = Mathf.Lerp(60f, 18f, (Sleep - 0.72f) / 0.28f) + Random.Range(0f, 10f); }
        }
        if (blinkT > 0f) blinkT -= dt;
        blink.color = new Color(0f, 0f, 0f, blinkT > 0f ? Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01(blinkT / 0.6f) * Mathf.PI) * 0.92f) : 0f);

        toastT -= dt;
        if (toastT <= 0f && hud != null)
        {
            if (Sleep > 0.75f) { hud.Toast("YOU ARE TIRED: TAKE A BREAK AT A DHABA OR HOTEL", Ic.Warning, UiKit.Red); toastT = 90f; }
            else if (PassengerHunger > 0.65f) { hud.Toast("PASSENGERS ASK FOR A TEA BREAK", CafeGlyph, UiKit.Selected); toastT = 120f; }
            else if (Hunger > 0.75f) { hud.Toast("YOU ARE HUNGRY: STOP FOR A MEAL", FoodGlyph, UiKit.Selected); toastT = 120f; }
            else toastT = 15f;
        }

        // a rest stop: stopped beside a dhaba or a hotel
        bool atRest = bus.SpeedKmh < 1f && AtRestStop();
        stopT = atRest ? stopT + dt : 0f;
        if (stopT > 1.5f && !breakOffered) { breakOffered = true; ShowBreakCard(); }
        if (!atRest && breakOffered && bus.SpeedKmh > 8f) { breakOffered = false; if (breakCard != null) Destroy(breakCard.gameObject); }
    }

    // ------------------------------------------------------------------ rest stops

    bool AtRestStop()
    {
        if (ws == null || ws.spec == null) return false;
        road.Project(bus.transform.position, out float s, out float lat);
        float edge = road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length));
        if (ws.spec.roadside != null)
            foreach (var site in ws.spec.roadside)
                if (site.kind == 1 && Mathf.Abs(site.s - s) < 26f && lat * site.side > edge - 1.5f && lat * site.side < edge + 34f) return true;
        // (a hotel halt has its own card: HotelHalt)
        if (ws.spec.dhabas != null)
            foreach (var d in ws.spec.dhabas)
                if (Mathf.Abs(d - s) < 26f && Mathf.Abs(lat) > edge - 1.5f && Mathf.Abs(lat) < edge + 30f) return true;
        return false;
    }

    /// <summary>The nearest dhaba or hotel ahead: its kind and how far (km).</summary>
    string NextRest(out float km)
    {
        km = 0f;
        if (ws == null || ws.spec == null) return null;
        road.Project(bus.transform.position, out float s, out _);
        float best = float.MaxValue; string what = null;
        if (ws.spec.roadside != null) foreach (var site in ws.spec.roadside) if ((site.kind == 1 || site.kind == 3) && site.s > s + 10f && site.s - s < best) { best = site.s - s; what = site.kind == 3 ? "hotel halt" : "hotel"; }
        if (ws.spec.dhabas != null) foreach (var d in ws.spec.dhabas) if (d > s + 10f && d - s < best) { best = d - s; what = "dhaba"; }
        // in the kilometres the bus drives (the speedometer's and the round map's), not the real road's: the card and the map
        // must agree
        km = best / 1000f;
        return what;
    }

    void ShowBreakCard()
    {
        if (breakCard != null) Destroy(breakCard.gameObject);
        var c = UiKit.Img(canvas, "BreakCard", UiKit.Rounded, new Color(0.03f, 0.04f, 0.07f, 0.95f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(980f, 330f));
        c.type = Image.Type.Sliced; c.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        breakCard = c.rectTransform;
        var title = UiKit.Label(breakCard, "REST STOP  ·  TAKE A BREAK?", 34, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(title.rectTransform, 0.04f, 0.78f, 0.96f, 0.95f);
        var sub = UiKit.Label(breakCard, $"Sleep {Sleep * 100f:0}%   ·   Hunger {Hunger * 100f:0}%   ·   Passengers hungry {PassengerHunger * 100f:0}%   ·   the clock moves on while you rest", 22, TextAnchor.MiddleLeft, UiKit.Muted);
        sub.resizeTextForBestFit = true; sub.resizeTextMaxSize = 22; sub.resizeTextMinSize = 14;
        UiKit.Place(sub.rectTransform, 0.04f, 0.62f, 0.96f, 0.78f);
        var row = UiKit.HBox(breakCard, "Choices", 16f);
        UiKit.Place(row, 0.04f, 0.08f, 0.96f, 0.56f);
        Choice(row, CafeGlyph, "TEA BREAK", "10 min", () => Rest(10f, 0.15f, 0.35f, 0.6f, 20));
        Choice(row, FoodGlyph, "MEAL", "25 min · ₹120", () => Rest(25f, 0.25f, 1f, 1f, 120));
        Choice(row, SleepGlyph, "NAP", "40 min", () => Rest(40f, 1f, 0.1f, 0.2f, 0));
        Choice(row, Ic.Play, "DRIVE ON", "", () => { if (breakCard != null) Destroy(breakCard.gameObject); });
    }

    void Choice(Transform row, string glyph, string label, string note, UnityEngine.Events.UnityAction act)
    {
        var b = UiKit.MakeButton(row, "", 22, UiKit.Button, act, -1f, -1f);
        if (b.text != null) Destroy(b.text.gameObject);
        var icon = UiKit.Icon(b.button.transform, glyph, 40, UiKit.Selected);
        UiKit.Place(icon.rectTransform, 0f, 0.5f, 1f, 0.95f);
        var t = UiKit.Label(b.button.transform, label, 24, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, 0f, 0.24f, 1f, 0.5f);
        var n = UiKit.Label(b.button.transform, note, 18, TextAnchor.MiddleCenter, UiKit.Muted);
        UiKit.Place(n.rectTransform, 0f, 0.04f, 1f, 0.26f);
    }

    /// <summary>A hotel halt's meal, nap or the passengers' meal (HotelHalt): the needs go down by these shares, the driver's
    /// food is paid from the trip. The clock is moved on by the halt itself.</summary>
    public static void Refresh(float sleepCut, float hungerCut, float passengerCut, int rupees)
    {
        Sleep = Mathf.Clamp01(Sleep * (1f - sleepCut));
        Hunger = Mathf.Clamp01(Hunger * (1f - hungerCut));
        PassengerHunger = Mathf.Clamp01(PassengerHunger * (1f - passengerCut));
        FoodCost += rupees;
        var dn = FindAnyObjectByType<DriverNeeds>();
        if (dn != null && GameClock.Instance != null) dn.lastClock = GameClock.Instance.MinutesOfDay;
    }

    /// <summary>A break: the clock moves on, the needs go down by these shares; the driver's food is paid from the trip.</summary>
    void Rest(float minutes, float sleepCut, float hungerCut, float passengerCut, int rupees)
    {
        if (breakCard != null) Destroy(breakCard.gameObject);
        if (GameClock.Instance != null) GameClock.Instance.Skip(minutes);
        lastClock = GameClock.Instance != null ? GameClock.Instance.MinutesOfDay : -1f;
        Sleep = Mathf.Clamp01(Sleep * (1f - sleepCut));
        Hunger = Mathf.Clamp01(Hunger * (1f - hungerCut));
        PassengerHunger = Mathf.Clamp01(PassengerHunger * (1f - passengerCut));
        FoodCost += rupees;
        if (hud != null) hud.Toast($"BREAK: {minutes:0} MIN" + (rupees > 0 ? $"  -₹{rupees}" : ""), Ic.Clock, UiKit.Go);
    }
}
