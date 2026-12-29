using UnityEngine;

/// <summary>
/// Diesel: a 200 litre tank that drains with distance and throttle (about 37 litres for a 150 km run, the road being
/// shortened), a little at idle. Stopping in the forecourt of a Sahyadri Fuels pump fills it up, paid from the trip
/// (Refuelled, Cost). Empty, the engine has nothing to burn (BusController) until the tow van brings diesel.
/// Also the speed limiter of the dashboard (SpeedLimiter).
/// </summary>
public class FuelSystem : MonoBehaviour
{
    public const float Capacity = 200f, PricePerLitre = 93f;
    public static float Litres { get; private set; } = 140f;
    public static bool Empty => Litres <= 0.01f;
    public static float Fraction => Litres / Capacity;
    public static int Cost { get; private set; }
    public static float Used { get; private set; }
    public static event System.Action<float> Refuelled;               // litres

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Litres = 140f; Cost = 0; Used = 0f; Refuelled = null; }

    BusController bus; BusInput input; WorldStreamer ws; RoadPath road; StopHud hud;
    Vector3 last; float atPump, warnT; bool filling, warned;
    int promptedSite = -1;
    RectTransform meter, meterCanvas; UnityEngine.UI.Text meterLitres, meterRupees; float meterStart; int costStart;

    void Start()
    {
        bus = GetComponent<BusController>(); input = GetComponent<BusInput>();
        ws = FindAnyObjectByType<WorldStreamer>(); road = FindAnyObjectByType<RoadPath>();
        Litres = Capacity * Random.Range(0.55f, 0.8f);
        Cost = 0; Used = 0f;
        last = transform.position;
    }

    /// <summary>The tow van brings 40 litres (TowService).</summary>
    public static void Deliver(float litres) { Litres = Mathf.Min(Capacity, Litres + litres); }

    void Update()
    {
        if (bus == null) return;
        float dt = Time.deltaTime;
        float dist = Vector3.Distance(transform.position, last);
        last = transform.position;
        if (dist > 20f) dist = 0f;                                             // a tow or a teleport
        float throttle = input != null ? input.Throttle : 0f;
        float burn = dist * 0.00125f * (0.7f + 0.6f * throttle) + dt * 0.4f / 3600f;
        if (!Empty) { Litres = Mathf.Max(0f, Litres - burn); Used += burn; }
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        if (Fraction < 0.12f && !warned && hud != null) { warned = true; hud.Toast("LOW FUEL: STOP AT A SAHYADRI FUELS PUMP", Ic.Warning, UiKit.Selected); }
        if (Fraction > 0.2f) warned = false;
        if (Empty && (warnT -= dt) <= 0f && hud != null) { warnT = 12f; hud.Toast("OUT OF DIESEL: CALL THE TOW VAN", Ic.Warning, UiKit.Red); }

        // a pump ahead and the tank not full: say so in time to pull in
        PromptAhead();

        // refuel: stopped in a pump's forecourt; the dispenser's display counts the litres and the rupees
        bool there = bus.SpeedKmh < 1f && AtPump();
        atPump = there ? atPump + dt : 0f;
        if (atPump > 2f && Litres < Capacity - 0.5f)
        {
            if (!filling)
            {
                if (hud != null) hud.Toast("REFUELLING AT SAHYADRI FUELS", Ic.Check, UiKit.Go);
                ShowMeter();
            }
            filling = true;
            float add = Mathf.Min(Capacity - Litres, 12f * dt);
            Litres += add;
            Cost += Mathf.RoundToInt(add * PricePerLitre);
            if (meter != null) { meterLitres.text = $"{Litres - meterStart:0.0} L"; meterRupees.text = $"₹ {Cost - costStart:N0}"; }
            if (Litres >= Capacity - 0.5f) { Refuelled?.Invoke(Capacity); if (hud != null) hud.Toast($"TANK FULL  -₹{Cost:N0} DIESEL", Ic.Check, UiKit.Go); }
        }
        else if (!there) { filling = false; if (meterCanvas != null) { Destroy(meterCanvas.gameObject); meterCanvas = null; meter = null; } }
    }

    /// <summary>The nearest pump within 700 m ahead, once each, when the tank is under three quarters.</summary>
    void PromptAhead()
    {
        if (ws == null || ws.spec == null || ws.spec.roadside == null || road == null || hud == null || Fraction > 0.75f) return;
        road.Project(transform.position, out float s, out _);
        for (int k = 0; k < ws.spec.roadside.Length; k++)
        {
            var site = ws.spec.roadside[k];
            if (site.kind != 0 || site.s < s || site.s - s > 700f || k == promptedSite) continue;
            promptedSite = k;
            hud.Toast($"SAHYADRI FUELS AHEAD ON THE {(site.side < 0 ? "LEFT" : "RIGHT")}: PULL IN AND STOP TO REFUEL  (₹{PricePerLitre}/L)", "\ue546", UiKit.Selected);
            return;
        }
    }

    /// <summary>The dispenser's display: litres and rupees going up while the tank fills.</summary>
    void ShowMeter()
    {
        var c = UiKit.NewCanvas("FuelMeter", 6, transform);
        meterCanvas = c;
        var panel = UiKit.Img(c, "Dispenser", UiKit.Rounded, new Color(0.02f, 0.03f, 0.05f, 0.92f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(520f, 150f));
        panel.type = UnityEngine.UI.Image.Type.Sliced; panel.rectTransform.pivot = new Vector2(0.5f, 1f);
        meter = panel.rectTransform;
        var title = UiKit.Label(meter, "SAHYADRI FUELS  ·  HIGH SPEED DIESEL", 22, TextAnchor.MiddleCenter, UiKit.Selected, -1f, true);
        UiKit.Place(title.rectTransform, 0.04f, 0.68f, 0.96f, 0.95f);
        meterLitres = UiKit.Label(meter, "0.0 L", 46, TextAnchor.MiddleLeft, new Color(1f, 0.55f, 0.15f), -1f, true);
        UiKit.Place(meterLitres.rectTransform, 0.06f, 0.08f, 0.5f, 0.66f);
        meterRupees = UiKit.Label(meter, "₹ 0", 46, TextAnchor.MiddleRight, new Color(1f, 0.55f, 0.15f), -1f, true);
        UiKit.Place(meterRupees.rectTransform, 0.5f, 0.08f, 0.94f, 0.66f);
        meterStart = Litres; costStart = Cost;
    }

    bool AtPump()
    {
        if (ws == null || ws.spec == null || ws.spec.roadside == null || road == null) return false;
        road.Project(transform.position, out float s, out float lat);
        foreach (var site in ws.spec.roadside)
        {
            if (site.kind != 0 || Mathf.Abs(site.s - s) > 22f) continue;
            float edge = road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length));
            if (lat * site.side > edge - 0.5f && lat * site.side < edge + 34f) return true;
        }
        return false;
    }
}

/// <summary>The dashboard speed limiter (like the truck sims): when on, the throttle eases off above the set speed.</summary>
public static class SpeedLimiter
{
    public static bool On;
    public static int Kmh = 60;
    public static void Step(int delta) { Kmh = Mathf.Clamp(Kmh + delta, 20, 100); On = true; }
    public static void Toggle() { On = !On; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { On = false; Kmh = 60; }
}
