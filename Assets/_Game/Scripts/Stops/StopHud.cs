using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Trip information, kept compact so the road stays visible:
///   top-left card: next stop, distance, a route progress bar, passengers, ticket money and the clock;
///   stop panel (under the card) near a stop: what to do next (pull in, open the door, wait, go), how many get off,
///   how many are waiting, seats free, and the boarding progress;
///   toasts: short messages that slide in at the top centre and fade (stop served, collision, boarding results).
/// </summary>
public class StopHud : MonoBehaviour
{
    public BusController bus;
    public RoadPath road;
    public TripManager trip;

    RectTransform canvas, toastRoot;
    Text nextName, nextDist, paxText, moneyText, clockText, clockIcon;
    CameraRig rig;
    Image progress, stopPanel, stopBar;
    Text stopTitle, stopStatus, offText, waitText, seatText;
    RectTransform stopBarFill;
    BusStop[] stops;
    float timer;
    int logCount;
    readonly Queue<(string text, string icon, Color color)> toasts = new Queue<(string, string, Color)>();
    bool showing;

    void Start()
    {
        if (bus == null) bus = FindAnyObjectByType<BusController>();
        if (road == null) road = FindAnyObjectByType<RoadPath>();
        if (trip == null) trip = FindAnyObjectByType<TripManager>();
        stops = FindObjectsByType<BusStop>();
        BusStop.Served += OnServed;
        BusDamage.Damaged += OnDamage;

        canvas = UiKit.NewCanvas("TripHud", 5, transform);
        // ---- card
        var card = UiKit.Img(canvas, "TripCard", UiKit.Rounded, UiKit.HudGlass, new Vector2(0f, 1f), new Vector2(32f, -24f), new Vector2(560f, 168f));
        card.raycastTarget = false;
        card.gameObject.SetActive(false);        // the next stop, distance, passengers, money and clock are in the MAP / INFO panel now
        var pin = UiKit.Icon(card.transform, Ic.Place, 40, UiKit.Selected);
        UiKit.Place(pin.rectTransform, 0.02f, 0.52f, 0.12f, 0.96f);
        var label = UiKit.Label(card.transform, "NEXT STOP", 20, TextAnchor.UpperLeft, UiKit.Muted, -1f, true);
        UiKit.Place(label.rectTransform, 0.13f, 0.72f, 0.7f, 0.95f);
        nextName = UiKit.Label(card.transform, "", 40, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(nextName.rectTransform, 0.13f, 0.44f, 0.74f, 0.80f);
        nextDist = UiKit.Label(card.transform, "", 38, TextAnchor.MiddleRight, UiKit.Selected, -1f, true);
        UiKit.Place(nextDist.rectTransform, 0.70f, 0.48f, 0.96f, 0.92f);
        var track = UiKit.Area(card.transform, "Track", 0.04f, 0.36f, 0.96f, 0.40f).gameObject.AddComponent<Image>();
        track.color = new Color(1f, 1f, 1f, 0.15f); track.raycastTarget = false;
        progress = UiKit.Area(track.transform, "Progress", 0f, 0f, 0f, 1f).gameObject.AddComponent<Image>();
        progress.color = UiKit.Selected; progress.raycastTarget = false;
        paxText = Stat(card.transform, Ic.People, 0.03f, out _);
        moneyText = Stat(card.transform, Ic.Rupee, 0.30f, out _);
        clockText = Stat(card.transform, Ic.Sun, 0.58f, out clockIcon);
        rig = FindAnyObjectByType<CameraRig>();
        if (rig != null) rig.ModeChanged += OnCamera;

        BuildStopPanel();
        toastRoot = UiKit.Area(canvas, "Toasts", 0f, 0f, 1f, 1f);
        logCount = trip != null ? trip.LogVersion : 0;
    }

    Text Stat(Transform card, string glyph, float x, out Text icon)
    {
        icon = UiKit.Icon(card, glyph, 28, UiKit.Muted);
        UiKit.Place(icon.rectTransform, x, 0.04f, x + 0.07f, 0.32f);
        var t = UiKit.Label(card, "", 28, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, x + 0.075f, 0.04f, x + 0.40f, 0.32f);
        return t;
    }

    void BuildStopPanel()
    {
        stopPanel = UiKit.Img(canvas, "StopPanel", UiKit.Rounded, new Color(0.03f, 0.04f, 0.06f, 0.78f), new Vector2(0f, 1f), new Vector2(140f, -24f), new Vector2(540f, 176f));   // beside the pause / camera column
        stopPanel.raycastTarget = false;
        var accent = UiKit.Area(stopPanel.transform, "Accent", 0f, 0.08f, 0.012f, 0.92f).gameObject.AddComponent<Image>();
        accent.color = UiKit.Selected; accent.raycastTarget = false;
        stopTitle = UiKit.Label(stopPanel.transform, "", 34, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(stopTitle.rectTransform, 0.05f, 0.70f, 0.97f, 0.97f);
        stopStatus = UiKit.Label(stopPanel.transform, "", 26, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(stopStatus.rectTransform, 0.05f, 0.47f, 0.97f, 0.72f);
        offText = Chip(Ic.PersonOff, 0.04f);
        waitText = Chip(Ic.PersonAdd, 0.35f);
        seatText = Chip(Ic.Seat, 0.66f);
        stopBar = UiKit.Area(stopPanel.transform, "Bar", 0.05f, 0.06f, 0.95f, 0.10f).gameObject.AddComponent<Image>();
        stopBar.color = new Color(1f, 1f, 1f, 0.14f); stopBar.raycastTarget = false;
        var fill = UiKit.Area(stopBar.transform, "Fill", 0f, 0f, 0f, 1f).gameObject.AddComponent<Image>();
        fill.color = UiKit.Go; fill.raycastTarget = false;
        stopBarFill = fill.rectTransform;
        stopPanel.gameObject.SetActive(false);
    }

    Text Chip(string glyph, float x)
    {
        var icon = UiKit.Icon(stopPanel.transform, glyph, 30, UiKit.Muted);
        UiKit.Place(icon.rectTransform, x, 0.14f, x + 0.07f, 0.44f);
        var t = UiKit.Label(stopPanel.transform, "", 26, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, x + 0.075f, 0.14f, x + 0.31f, 0.44f);
        return t;
    }

    /// <summary>The stop panel: shown near the next stop, while standing in a bay, and while people get on and off.</summary>
    void UpdateStopPanel(BusStop next, float nextDist)
    {
        if (trip == null) { stopPanel.gameObject.SetActive(false); return; }
        var occupied = BusStop.Occupied;
        BusStop stop = null;
        if (trip.ServingId != null) stop = FindStop(trip.ServingId);
        else if (occupied != null) stop = occupied;
        else if (next != null && nextDist < 220f) stop = next;

        bool show = stop != null;
        if (stopPanel.gameObject.activeSelf != show) stopPanel.gameObject.SetActive(show);
        if (!show) return;

        bool doorOpen = bus.GetComponent<BusDoors>() is BusDoors d && d.IsOpen;
        bool served = BusStop.IsServed(stop.stopId);
        trip.CountsAt(stop.stopId, out int off, out int waiting);
        Set(stopTitle, stop.displayName.ToUpperInvariant() + (stop.villageStop ? "  •  ROADSIDE STOP" : "  •  " + stop.bayLabel.ToUpperInvariant()));

        string status; Color statusColor = UiKit.Selected;
        float barValue = 0f;
        if (trip.ServingId != null)
        {
            int total = Mathf.Max(1, trip.ServingOff + trip.ServingOn);
            barValue = (trip.ServingOffDone + trip.ServingOnDone) / (float)total;
            status = trip.ServingOffDone < trip.ServingOff ? $"PASSENGERS GETTING OFF  {trip.ServingOffDone}/{trip.ServingOff}"
                   : trip.ServingOn > 0 ? $"BOARDING  {trip.ServingOnDone}/{trip.ServingOn}  •  KEEP THE DOOR OPEN" : "NOBODY BOARDING HERE";
            statusColor = UiKit.Go;
            Set(offText, $"{trip.ServingOff} off");
        }
        else if (occupied == stop && !served)
        {
            if (bus.SpeedKmh > 1f) status = "STOP THE BUS IN THE BAY";
            else if (!doorOpen) status = "OPEN THE DOOR  (DOOR BUTTON / F)";
            else status = "HOLD ON…";
            Set(offText, $"{off} off");
        }
        else if (occupied == stop && served)
        {
            status = doorOpen ? "ALL ABOARD  •  CLOSE THE DOOR AND GO" : "READY TO GO";
            statusColor = UiKit.Go;
            barValue = 1f;
            Set(offText, $"{off} off");
        }
        else
        {
            status = served ? "SERVED" : $"SLOW DOWN  •  PULL INTO THE BAY  {Mathf.RoundToInt(nextDist)} m";
            Set(offText, $"{off} off");
        }
        Set(stopStatus, status);
        stopStatus.color = statusColor;
        Set(waitText, $"{waiting} waiting");
        int free = trip.SeatsFree;
        Set(seatText, free > 0 ? $"{free} free" : "FULL");
        seatText.color = free > 0 ? Color.white : UiKit.Red;
        stopBarFill.anchorMax = new Vector2(Mathf.Clamp01(barValue), 1f);
    }

    BusStop FindStop(string id)
    {
        BusStop best = null; float bestD = float.MaxValue;
        foreach (var s in stops)
        {
            if (s == null || s.stopId != id) continue;
            float d = Vector3.Distance(s.transform.position, bus.transform.position);
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    void OnCamera(CameraRig.Mode m) => Toast(CameraRig.Name(m), Ic.Camera, Color.white);

    void OnDestroy() { BusStop.Served -= OnServed; BusDamage.Damaged -= OnDamage; if (rig != null) rig.ModeChanged -= OnCamera; }

    void OnServed(BusStop s) => Toast("STOP SERVED  •  " + s.displayName, Ic.Check, UiKit.Go);
    void OnDamage(float amount) => Toast($"COLLISION  •  BUS DAMAGED  -{amount:0}%", Ic.Hazard, UiKit.Red);

    public void Toast(string text, string icon, Color color)
    {
        toasts.Enqueue((text, icon, color));
        if (!showing) StartCoroutine(ShowToasts());
    }

    IEnumerator ShowToasts()
    {
        showing = true;
        while (toasts.Count > 0)
        {
            var (text, icon, color) = toasts.Dequeue();
            var pill = UiKit.Img(toastRoot, "Toast", UiKit.Rounded, new Color(0.03f, 0.04f, 0.06f, 0.85f), new Vector2(0.5f, 1f), new Vector2(0f, -235f), new Vector2(760f, 72f));
            pill.rectTransform.pivot = new Vector2(0.5f, 1f);
            pill.raycastTarget = false;
            var bar = UiKit.Area(pill.transform, "Accent", 0f, 0f, 0.012f, 1f).gameObject.AddComponent<Image>(); bar.color = color;
            var ic = UiKit.Icon(pill.transform, icon, 34, color); UiKit.Place(ic.rectTransform, 0.02f, 0f, 0.09f, 1f);
            var t = UiKit.Label(pill.transform, text, 30, TextAnchor.MiddleLeft, Color.white, -1f, true);
            UiKit.Place(t.rectTransform, 0.10f, 0f, 0.98f, 1f);
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = 30; t.resizeTextMinSize = 18;
            yield return UiKit.SlideIn(pill.rectTransform, new Vector2(0f, 40f), 0.3f);
            yield return new WaitForSecondsRealtime(2.6f);
            yield return UiKit.Fade(UiKit.Group(pill.gameObject), 1f, 0f, 0.35f);
            Destroy(pill.gameObject);
        }
        showing = false;
    }

    void Update()
    {
        if (bus == null || nextName == null) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = 0.25f;                                  // 4 updates a second is plenty and makes no garbage every frame

        // next required stop: the lowest order not yet served, nearest bay of it
        BusStop best = null;
        int bestOrder = int.MaxValue;
        foreach (var s in stops)
            if (s != null && s.isActiveAndEnabled && s.required && !BusStop.IsServed(s.stopId) && s.order < bestOrder) bestOrder = s.order;
        float bestDist = float.MaxValue;
        foreach (var s in stops)
        {
            if (s == null || !s.isActiveAndEnabled || !s.required || BusStop.IsServed(s.stopId) || s.order != bestOrder) continue;
            float d = Vector3.Distance(bus.transform.position, s.transform.position);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        Set(nextName, best != null ? best.displayName : "Route complete");
        // the distance the bus still has to drive, in the speedometer's kilometres, as the round map gives it: the satnav's
        // way when it is guiding to this stop, else along the road (this panel had shown the real road's km - four times
        // the map's figure for the same stop - from the straight-line distance)
        float along = bestDist;
        if (best != null)
        {
            var nav = Navigator.Instance;
            if (nav != null && nav.Shown != null && nav.TargetId == best.stopId) along = nav.Shown.metres;
            else if (road != null && road.Length > 0f)
            {
                road.Project(bus.transform.position, out float sb, out _);
                road.Project(best.transform.position, out float ss, out _);
                along = Mathf.Max(bestDist, Mathf.Abs(ss - sb));
            }
        }
        Set(nextDist, best == null ? "" : Navigator.Km(along));

        UpdateStopPanel(best, bestDist);

        if (road != null && road.Length > 0f)
        {
            road.Project(bus.transform.position, out float s, out _);
            progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(s / road.Length), 1f);
        }
        if (trip != null)
        {
            Set(paxText, $"{trip.OnBoard}/{trip.Capacity}");
            Set(moneyText, trip.Earnings.ToString("N0"));
            // a new trip log line becomes a toast
            if (trip.LogVersion != logCount && trip.Log.Count > 0) { logCount = trip.LogVersion; Toast(trip.Log[trip.Log.Count - 1], Ic.People, UiKit.Selected); }
        }
        if (GameClock.Instance != null)
        {
            Set(clockText, GameClock.Instance.TimeString12 + (GameClock.Instance.realTime ? "  LIVE" : ""));
            Set(clockIcon, DayNight.SunElevation < -3f ? Ic.Night : DayNight.SunElevation < 8f ? Ic.Twilight : Ic.Sun);
        }
    }

    static void Set(Text t, string value) { if (t.text != value) t.text = value; }
}
