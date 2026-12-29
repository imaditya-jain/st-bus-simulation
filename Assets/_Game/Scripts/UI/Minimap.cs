using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The navigation panel at the top right, like the truck sims' MAP / INFO box:
///   MAP    a clean heading-up GPS map around the bus (vector, crisp at any zoom): the road as a pale ribbon, the way ahead
///          in saffron, the part already driven dimmed, stop pins (the next one large), the stands as squares, the bus arrow
///          in the middle, north marked, the city's real street network in grey under the route (MapStreets); tap the map
///          to zoom out and back; the expand button opens it big at the top of the screen (the driving controls stay clear)
///          and the same button puts it back
///   INFO   passengers, tickets, diesel, the bus's condition, missions, fines
///   below  the next stop, the distance to it, the clock
/// </summary>
public class Minimap : MonoBehaviour
{
    const float W = 460f, H = 330f, Head = 46f, Foot = 58f;
    /// <summary>The compact map is round (as the open-world driving games show it), under the satnav strip.</summary>
    const float Round = 196f;
    /// <summary>The compact map's whole space: the round map, the next stop under it (no panel behind).</summary>
    const float CW = 250f, CH = Round + 14f + 52f;
    Image frameImg; RectTransform expandRt;
    static readonly Color Panel = new Color(0.03f, 0.04f, 0.07f, 0.62f), Saffron = new Color(1f, 0.6f, 0.12f, 1f);
    static readonly Color Land = new Color(0.17f, 0.205f, 0.175f, 1f);
    Image bodyImg, ring;

    BusController bus; RoadPath road; TripManager trip; StopHud hud;
    GpsMapGraphic map; RectTransform body, info, north;
    Text tabMap, tabInfo, money, nextName, nextDist, clock, infoText;
    Image tabMapBg, tabInfoBg;
    bool showInfo, zoomedOut, expanded;
    int bigZoom = 1;
    RectTransform frameRt; Text expandIcon; Canvas mapCanvas;
    Vector3 lastPos; float lastHeading, lastScale, redraw;
    static readonly float[] BigRadius = { 350f, 900f, 2500f };
    const float BigW = 1180f, BigH = 650f;
    float timer;
    // satnav (Navigator): the next turn across the top of the map, the route chip at the bottom, the arrival time
    Navigator nav; RectTransform turnStrip; Text turnGlyph, turnDist, turnText; Image routeChip; Text routeChipText;
    readonly List<(string id, float s, Vector3 pos, bool village, int order, Image pin)> stops = new List<(string, float, Vector3, bool, int, Image)>();
    readonly List<(Vector3 pos, Image back)> amenities = new List<(Vector3, Image)>();       // pumps, hotels and dhabas

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        trip = FindAnyObjectByType<TripManager>();
        if (bus == null || road == null || road.points == null || road.points.Length < 2) { enabled = false; return; }
        var canvas = UiKit.NewCanvas("MapCanvas", 4, transform);
        mapCanvas = canvas.GetComponent<Canvas>();
        var frame = UiKit.Img(canvas, "MapPanel", UiKit.Rounded, Panel, new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(W, H));
        frame.rectTransform.pivot = new Vector2(1f, 1f);
        frame.raycastTarget = false;
        frameRt = frame.rectTransform;
        frameImg = frame;

        // header: MAP | INFO tabs and the wallet
        tabMapBg = Tab(frame.transform, "MAP", 0f, out tabMap, () => { showInfo = false; Paint(); });
        tabInfoBg = Tab(frame.transform, "INFO", 112f, out tabInfo, () => { showInfo = true; Paint(); });
        // expand / minimise the map
        var ex = UiKit.Img(frame.transform, "Expand", UiKit.Rounded, new Color(1f, 1f, 1f, 0.08f), new Vector2(0f, 1f), new Vector2(234f, -6f), new Vector2(48f, 36f));
        ex.rectTransform.pivot = new Vector2(0f, 1f);
        expandRt = ex.rectTransform;
        expandIcon = UiKit.Icon(ex.transform, Ic.Expand, 26, Color.white);
        ex.gameObject.AddComponent<Button>().onClick.AddListener(() => SetExpanded(!expanded));
        money = UiKit.Label(frame.transform, "", 26, TextAnchor.MiddleRight, new Color(1f, 0.78f, 0.2f), -1f, true);
        var mrt = money.rectTransform; mrt.anchorMin = new Vector2(0.5f, 1f); mrt.anchorMax = new Vector2(1f, 1f); mrt.pivot = new Vector2(1f, 1f);
        mrt.anchoredPosition = new Vector2(-14f, -6f); mrt.sizeDelta = new Vector2(0f, 36f);

        // body: the map (masked) or the info sheet
        body = new GameObject("MapBody", typeof(RectTransform), typeof(Image), typeof(Mask)).GetComponent<RectTransform>();
        body.SetParent(frame.transform, false);
        body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one; body.offsetMin = new Vector2(8f, Foot); body.offsetMax = new Vector2(-8f, -Head);
        bodyImg = body.GetComponent<Image>(); bodyImg.sprite = UiKit.Rounded; bodyImg.type = Image.Type.Sliced; bodyImg.color = Land;
        ring = UiKit.Img(frame.transform, "MapRing", UiKit.Ring, new Color(1f, 1f, 1f, 0.55f), new Vector2(0.5f, 0f), new Vector2(0f, 52f - 4f), new Vector2(Round + 8f, Round + 8f));
        ring.rectTransform.pivot = new Vector2(0.5f, 0f); ring.raycastTarget = false;
        body.GetComponent<Mask>().showMaskGraphic = true;
        body.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (expanded) bigZoom = (bigZoom + 1) % BigRadius.Length; else zoomedOut = !zoomedOut; redraw = 0f; lastScale = -1f; });
        map = new GameObject("Map", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<GpsMapGraphic>();
        map.transform.SetParent(body, false);
        map.rectTransform.anchorMin = map.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); map.rectTransform.sizeDelta = new Vector2(W, H);
        map.raycastTarget = false;
        map.road = road;
        nav = Navigator.Instance != null ? Navigator.Instance : FindAnyObjectByType<Navigator>();
        map.nav = nav;
        var seen = new HashSet<string>();
        foreach (var z in FindObjectsByType<BusStop>())
        {
            if (!seen.Add(z.stopId)) continue;
            road.Project(z.transform.position, out float zs, out _);
            var pin = UiKit.Img(body, "Pin_" + z.stopId, z.villageStop ? UiKit.Circle : UiKit.Rounded, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
            pin.rectTransform.pivot = new Vector2(0.5f, 0.5f); pin.raycastTarget = false;
            stops.Add((z.stopId, zs, z.transform.position, z.villageStop, z.order, pin));
        }
        // the pumps (fuel) and the places to eat and rest (hotels, dhabas) beside the road
        var ws = FindAnyObjectByType<WorldStreamer>();
        if (ws != null && ws.spec != null)
        {
            void Amenity(float s, int side, string glyph, Color c)
            {
                road.PoseAt(Mathf.Clamp(s, 0f, road.Length), side * (road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 14f), out var p, out _);
                var back = UiKit.Img(body, "Amenity", UiKit.Circle, c, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f));
                back.rectTransform.pivot = new Vector2(0.5f, 0.5f); back.raycastTarget = false;
                var icon = UiKit.Icon(back.transform, glyph, 16, Color.white);
                UiKit.Place(icon.rectTransform, 0f, 0f, 1f, 1f);
                amenities.Add((p, back));
            }
            if (ws.spec.roadside != null)
                foreach (var site in ws.spec.roadside)
                    if (site.kind == 0) Amenity(site.s, site.side, "\ue546", new Color(0.1f, 0.55f, 0.3f));
                    else if (site.kind == 1) Amenity(site.s, site.side, "\ue56c", new Color(0.75f, 0.35f, 0.1f));
                    else if (site.kind == 3) Amenity(site.s, site.side, "\ue53a", new Color(0.12f, 0.45f, 0.85f));    // a hotel halt
            if (ws.spec.dhabas != null) foreach (var d in ws.spec.dhabas) Amenity(d, -1, "\ue56c", new Color(0.75f, 0.35f, 0.1f));
        }
        // the next turn: a strip across the top of the map (glyph, distance, what to do)
        var strip = UiKit.Img(frame.transform, "TurnStrip", UiKit.Rounded, new Color(0.02f, 0.03f, 0.05f, 0.9f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(W - 28f, 44f));
        strip.rectTransform.pivot = new Vector2(0.5f, 1f); strip.raycastTarget = false;
        turnStrip = strip.rectTransform;
        turnStrip.anchorMin = new Vector2(0f, 1f); turnStrip.anchorMax = new Vector2(1f, 1f); turnStrip.offsetMin = new Vector2(12f, -Head - 48f); turnStrip.offsetMax = new Vector2(-12f, -Head - 4f);
        turnGlyph = UiKit.Icon(turnStrip, Navigator.GStraight, 32, Saffron); UiKit.Place(turnGlyph.rectTransform, 0f, 0f, 0.12f, 1f);
        turnDist = UiKit.Label(turnStrip, "", 24, TextAnchor.MiddleLeft, Saffron, -1f, true); UiKit.Place(turnDist.rectTransform, 0.12f, 0f, 0.33f, 1f);
        turnText = UiKit.Label(turnStrip, "", 19, TextAnchor.MiddleLeft, Color.white, -1f, true); UiKit.Place(turnText.rectTransform, 0.33f, 0f, 0.98f, 1f);
        turnText.horizontalOverflow = HorizontalWrapMode.Wrap; turnText.resizeTextForBestFit = true; turnText.resizeTextMinSize = 13; turnText.resizeTextMaxSize = 19;
        turnStrip.gameObject.SetActive(false);
        // the route chip: other ways to the stop (tap for the next)
        routeChip = UiKit.Img(frame.transform, "RouteChip", UiKit.Rounded, new Color(0.13f, 0.45f, 0.85f, 0.95f), new Vector2(0f, 0f), new Vector2(12f, Foot + 4f), new Vector2(196f, 34f));
        routeChip.rectTransform.pivot = new Vector2(0f, 0f);
        routeChipText = UiKit.Label(routeChip.transform, "", 18, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(routeChipText);
        routeChip.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (nav != null) { nav.CycleRoute(); redraw = 0f; lastScale = -1f; } });
        routeChip.gameObject.SetActive(false);
        if (nav != null) nav.Rerouted += msg => { if (hud == null) hud = FindAnyObjectByType<StopHud>(); if (hud != null) hud.Toast(msg, Navigator.GMerge, UiKit.Selected); redraw = 0f; lastScale = -1f; };
        north = UiKit.Label(body, "N", 22, TextAnchor.MiddleCenter, Color.white, -1f, true).rectTransform;
        north.anchorMin = north.anchorMax = new Vector2(0.5f, 0.5f); north.sizeDelta = new Vector2(30f, 30f);
        info = new GameObject("Info", typeof(RectTransform)).GetComponent<RectTransform>();
        info.SetParent(frame.transform, false);
        info.anchorMin = Vector2.zero; info.anchorMax = Vector2.one; info.offsetMin = new Vector2(20f, Foot); info.offsetMax = new Vector2(-16f, -Head - 6f);
        infoText = UiKit.Label(info, "", 24, TextAnchor.UpperLeft, Color.white); UiKit.Fit(infoText);
        infoText.lineSpacing = 1.15f;

        // footer: the next stop, the distance, the clock
        nextName = UiKit.Label(frame.transform, "", 26, TextAnchor.MiddleLeft, Color.white, -1f, true);
        Place(nextName.rectTransform, 16f, 6f, 0.62f);
        nextDist = UiKit.Label(frame.transform, "", 28, TextAnchor.MiddleRight, Saffron, -1f, true);
        Place(nextDist.rectTransform, 0f, 6f, 0.97f, 0.6f);
        clock = UiKit.Label(frame.transform, "", 20, TextAnchor.MiddleRight, UiKit.Muted);
        Place(clock.rectTransform, 0f, 30f, 0.97f, 0.6f);
        Shape(); Paint();
    }

    static void Place(RectTransform rt, float left, float bottom, float xMax, float xMin = 0f)
    {
        rt.anchorMin = new Vector2(xMin, 0f); rt.anchorMax = new Vector2(xMax, 0f); rt.pivot = new Vector2(0f, 0f);
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(0f, bottom + 26f);
    }

    Image Tab(Transform parent, string label, float x, out Text text, UnityEngine.Events.UnityAction onClick)
    {
        var bg = UiKit.Img(parent, "Tab_" + label, UiKit.Rounded, new Color(1f, 1f, 1f, 0.08f), new Vector2(0f, 1f), new Vector2(10f + x, -6f), new Vector2(104f, 36f));
        bg.rectTransform.pivot = new Vector2(0f, 1f);
        text = UiKit.Label(bg.transform, label, 22, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(text);
        bg.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
        return bg;
    }

    /// <summary>The map big at the top centre of the screen (the pedals, the wheel and the dashboard stay clear) or back
    /// in its corner.</summary>
    void SetExpanded(bool on)
    {
        expanded = on;
        if (on) { showInfo = false; Paint(); }
        frameRt.anchorMin = frameRt.anchorMax = on ? new Vector2(0.5f, 1f) : new Vector2(1f, 1f);
        frameRt.pivot = on ? new Vector2(0.5f, 1f) : new Vector2(1f, 1f);
        frameRt.anchoredPosition = on ? new Vector2(0f, -20f) : new Vector2(-24f, -20f);
        frameRt.sizeDelta = on ? new Vector2(BigW, BigH) : new Vector2(CW, CH);
        map.rectTransform.sizeDelta = frameRt.sizeDelta;
        expandIcon.text = on ? Ic.Collapse : Ic.Expand;
        // open, the map lies over the rest of the HUD (no button drawn across it); back in its corner, under it as before
        if (mapCanvas != null) mapCanvas.sortingOrder = on ? 40 : 4;
        Shape();
        redraw = 0f; lastScale = -1f;
    }

    /// <summary>Compact: a round map in the middle of the panel under the satnav strip, a light ring round it. Open: the
    /// big rounded rectangle.</summary>
    void Shape()
    {
        if (!expanded) showInfo = false;                     // the info sheet is in the open map
        frameRt.sizeDelta = expanded ? new Vector2(BigW, BigH) : new Vector2(CW, CH);
        frameImg.color = expanded ? Panel : Color.clear;
        tabMapBg.gameObject.SetActive(expanded); tabInfoBg.gameObject.SetActive(expanded);
        clock.gameObject.SetActive(expanded);
        if (expanded)
        {
            body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one; body.pivot = new Vector2(0.5f, 0.5f);
            body.offsetMin = new Vector2(8f, Foot); body.offsetMax = new Vector2(-8f, -Head);
            bodyImg.sprite = UiKit.Rounded; bodyImg.type = Image.Type.Sliced;
            expandRt.anchorMin = expandRt.anchorMax = new Vector2(0f, 1f); expandRt.pivot = new Vector2(0f, 1f); expandRt.anchoredPosition = new Vector2(234f, -6f);
            var m = money.rectTransform; m.anchorMin = new Vector2(0.5f, 1f); m.anchorMax = new Vector2(1f, 1f); m.pivot = new Vector2(1f, 1f);
            m.anchoredPosition = new Vector2(-14f, -6f); m.sizeDelta = new Vector2(0f, 36f); money.alignment = TextAnchor.MiddleRight; money.fontSize = 26;
            turnStrip.offsetMin = new Vector2(12f, -Head - 48f); turnStrip.offsetMax = new Vector2(-12f, -Head - 4f);
            nextName.fontSize = 26; nextDist.fontSize = 28;
        }
        else
        {
            // compact: the round map and nothing round it but the next stop under it, the wallet and the open button on
            // its rim, the next turn as a pill over its top
            body.anchorMin = body.anchorMax = new Vector2(0.5f, 0f); body.pivot = new Vector2(0.5f, 0f);
            body.anchoredPosition = new Vector2(0f, 52f); body.sizeDelta = new Vector2(Round, Round);
            bodyImg.sprite = UiKit.Circle; bodyImg.type = Image.Type.Simple;
            expandRt.anchorMin = expandRt.anchorMax = new Vector2(1f, 1f); expandRt.pivot = new Vector2(1f, 1f); expandRt.anchoredPosition = new Vector2(-2f, -2f);
            var m = money.rectTransform; m.anchorMin = new Vector2(0f, 1f); m.anchorMax = new Vector2(0.7f, 1f); m.pivot = new Vector2(0f, 1f);
            m.anchoredPosition = new Vector2(2f, -2f); m.sizeDelta = new Vector2(0f, 30f); money.alignment = TextAnchor.MiddleLeft; money.fontSize = 22;
            turnStrip.offsetMin = new Vector2(0f, -40f); turnStrip.offsetMax = new Vector2(0f, 0f);
            nextName.fontSize = 21; nextDist.fontSize = 23;
        }
        if (ring != null) ring.gameObject.SetActive(!expanded && !showInfo);
    }

    void Paint()
    {
        tabMapBg.color = !showInfo ? Saffron : new Color(1f, 1f, 1f, 0.08f);
        tabInfoBg.color = showInfo ? Saffron : new Color(1f, 1f, 1f, 0.08f);
        tabMap.color = !showInfo ? UiKit.Dark : Color.white; tabInfo.color = showInfo ? UiKit.Dark : Color.white;
        body.gameObject.SetActive(!showInfo); info.gameObject.SetActive(showInfo);
        if (ring != null) ring.gameObject.SetActive(!expanded && !showInfo);
    }

    void Update()
    {
        var pos = bus.transform.position;
        road.Project(pos, out float s, out _);
        float heading = bus.transform.eulerAngles.y;
        float bodyH = expanded ? BigH - Head - Foot : Round, bodyW = expanded ? BigW - 16f : Round;
        float radius = expanded ? BigRadius[bigZoom] : zoomedOut ? 1500f : 350f;
        float scale = bodyH * 0.5f / radius;
        // redraw at most ~15 times a second, and only when the bus has moved, turned or the zoom changed (the street network
        // makes the map a bigger mesh than the road alone)
        redraw -= Time.unscaledDeltaTime;
        var shownRoute = nav != null ? nav.Shown : null;
        bool changed = (pos - lastPos).sqrMagnitude > 0.25f || Mathf.Abs(Mathf.DeltaAngle(heading, lastHeading)) > 0.6f || scale != lastScale || shownRoute != map.drawnRoute;
        if (redraw <= 0f && changed)
        {
            map.centre = pos; map.heading = heading; map.scale = scale; map.busS = s;
            map.halfView = new Vector2(bodyW * 0.5f, bodyH * 0.5f);
            map.SetVerticesDirty();
            lastPos = pos; lastHeading = heading; lastScale = scale; redraw = 0.066f;
        }
        pos = map.centre; heading = map.heading; scale = map.scale;      // the pins match the map as drawn

        // pins and north
        int next = int.MaxValue; string nextId = null; float nextS = 0f;
        foreach (var st in stops) if (st.order > 0 && !BusStop.IsServed(st.id) && st.order < next) { next = st.order; nextId = st.id; nextS = st.s; }
        var rot = Quaternion.Euler(0f, 0f, heading);
        foreach (var st in stops)
        {
            var d = new Vector2(st.pos.x - pos.x, st.pos.z - pos.z) * scale;
            var p = (Vector2)(rot * new Vector3(d.x, d.y, 0f));
            bool isNext = st.id == nextId, served = BusStop.IsServed(st.id);
            st.pin.rectTransform.anchoredPosition = p;
            st.pin.rectTransform.sizeDelta = isNext ? new Vector2(26f, 26f) : st.village ? new Vector2(14f, 14f) : new Vector2(20f, 20f);
            st.pin.color = isNext ? Saffron : served ? new Color(0.35f, 0.85f, 0.5f) : Color.white;
        }
        north.anchoredPosition = (Vector2)(rot * new Vector3(0f, 1f, 0f)) * (bodyH * 0.5f - (expanded ? 18f : 14f));
        // the next turn and the routes on offer
        if (nav != null && !showInfo)
        {
            bool turn = nav.ManeuverIn >= 0f && (nav.ManeuverIn < 2500f || !nav.OnOurRoad);
            bool streets = nav.Shown != null && (nav.Shown.viaStreets || !nav.OnOurRoad);
            turnStrip.gameObject.SetActive(turn || streets);
            if (turn || streets)
            {
                turnGlyph.text = nav.ManeuverGlyph;
                turnDist.text = nav.ManeuverIn >= 0f ? Navigator.Km(nav.ManeuverIn) : "";
                turnText.text = nav.ManeuverText;
            }
            routeChip.gameObject.SetActive(nav.Alternatives.Count > 0);
            if (nav.Alternatives.Count > 0 && nav.Best != null)
            {
                int n = nav.Alternatives.Count + 1;
                float extra = nav.Shown != null ? (nav.Shown.seconds - nav.Best.seconds) / 60f : 0f;
                routeChipText.text = nav.Selected == 0 ? $"ROUTE 1/{n}  ·  FASTEST" : $"ROUTE {nav.Selected + 1}/{n}  ·  +{Mathf.Max(1, Mathf.RoundToInt(extra))} MIN";
            }
        }
        foreach (var (apos, back) in amenities)
        {
            var d = new Vector2(apos.x - pos.x, apos.z - pos.z) * scale;
            back.rectTransform.anchoredPosition = (Vector2)(rot * new Vector3(d.x, d.y, 0f));
        }

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = 0.25f;
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        money.text = "₹ " + SaveSystem.Data.money.ToString("N0");
        string name = "";
        foreach (var z in FindObjectsByType<BusStop>()) if (z.stopId == nextId) { name = z.displayName; break; }
        nextName.text = string.IsNullOrEmpty(name) ? "Trip complete" : name;
        float km = Mathf.Max(0f, nextS - s) / 1000f;
        // along the way the satnav has worked out (through the streets if the bus has left the road), else along the road
        if (nav != null && nav.Shown != null && nav.TargetId == nextId) km = nav.Shown.metres / 1000f;
        nextDist.text = string.IsNullOrEmpty(name) ? "" : km < 1f ? $"{km * 1000f:0} m" : $"{km:0.0} km";
        var gc = GameClock.Instance;
        string eta = nav != null && nav.TargetId == nextId ? nav.Eta() : "";
        clock.text = eta.Length > 0 ? "ETA " + eta : gc != null ? $"{(int)gc.Hour % 24:00}:{(int)(gc.MinutesOfDay % 60f):00}" : "";
        if (showInfo)
            infoText.text =
                $"Passengers   {(trip != null ? trip.OnBoard : 0)} / {(trip != null ? trip.Capacity : 0)}\n" +
                $"Tickets        ₹ {(trip != null ? trip.Earnings : 0):N0}\n" +
                $"Diesel          {FuelSystem.Fraction * 100f:0} %\n" +
                $"Bus              {bus.condition:0} %\n" +
                $"Missions      ₹ {TripMissions.Points:N0} earned, {TripMissions.Done} done\n" +
                $"Fines            ₹ {TrafficRules.Fines:N0}";
    }
}

/// <summary>The vector map: the road around the bus drawn as a ribbon (behind dimmed, ahead in saffron), the bus arrow.</summary>
public class GpsMapGraphic : MaskableGraphic
{
    public RoadPath road;
    public Navigator nav;
    public Navigator.Route drawnRoute;
    public Vector3 centre;
    public float heading, scale = 0.3f, busS;
    public Vector2 halfView = new Vector2(222f, 113f);       // half the visible map, pixels (what to draw)
    static readonly Color32 Ribbon = new Color32(226, 222, 208, 255), Ahead = new Color32(255, 196, 64, 255), Behind = new Color32(128, 126, 112, 255), Arrow = new Color32(255, 255, 255, 255);
    static readonly Color32 StreetMain = new Color32(192, 186, 168, 255), StreetLocal = new Color32(142, 140, 126, 255), StreetLane = new Color32(108, 110, 98, 255);
    static readonly Color32 AltRoute = new Color32(90, 150, 230, 255);

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (road == null || road.points == null || road.points.Length < 2) return;
        var rot = Quaternion.Euler(0f, 0f, heading);
        float radius = 260f / Mathf.Max(scale, 1e-4f);
        int ic = road.IndexAt(Mathf.Clamp(busS, 0f, road.Length));
        int span = Mathf.CeilToInt(radius * 1.6f);
        int a = Mathf.Max(0, ic - span), b = Mathf.Min(road.points.Length - 1, ic + span);
        int stride = Mathf.Max(1, Mathf.RoundToInt(2f / Mathf.Max(scale, 0.01f)));
        Vector2 P(Vector3 w) { var d = new Vector2(w.x - centre.x, w.z - centre.z) * scale; return rot * new Vector3(d.x, d.y, 0f); }
        void Seg(Vector2 p, Vector2 q, float width, Color32 c)
        {
            var dir = q - p; if (dir.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-dir.y, dir.x).normalized * width * 0.5f;
            int i0 = vh.currentVertCount;
            vh.AddVert(p - n, c, Vector2.zero); vh.AddVert(p + n, c, Vector2.zero); vh.AddVert(q + n, c, Vector2.zero); vh.AddVert(q - n, c, Vector2.zero);
            vh.AddTriangle(i0, i0 + 1, i0 + 2); vh.AddTriangle(i0, i0 + 2, i0 + 3);
        }
        // the city's streets in view (main roads wider and lighter), under the route
        float reach = halfView.magnitude / Mathf.Max(scale, 1e-4f) + 30f;
        float px = centre.x, pz = centre.z;
        foreach (var net in MapStreets.All)
            for (int st = 0; st < net.Count; st++)
            {
                var bx = net.boxes[st];
                if (bx.z < px - reach || bx.x > px + reach || bx.w < pz - reach || bx.y > pz + reach) continue;
                byte kind = net.kinds[st];
                if (kind == 0 && scale < 0.12f) continue;                   // the lanes only when zoomed in
                float w = kind == 2 ? 6.5f : kind == 1 ? 4f : 2.6f;
                var c = kind == 2 ? StreetMain : kind == 1 ? StreetLocal : StreetLane;
                int e = net.End(st);
                for (int i = net.starts[st] + 1; i < e; i++)
                {
                    var wa = net.points[i - 1]; var wb = net.points[i];
                    Seg(P(new Vector3(wa.x, 0f, wa.y)), P(new Vector3(wb.x, 0f, wb.y)), w, c);
                }
            }
        // road ribbon, then the route on top: behind the bus dim, ahead saffron - or, where the satnav has a way of its own
        // (the bus off the road, or a quicker way through the streets), that way in saffron and the alternatives in blue
        for (int i = a + stride; i <= b; i += stride) Seg(P(road.points[i - stride]), P(road.points[i]), 13f, Ribbon);
        var shown = nav != null ? nav.Shown : null;
        drawnRoute = shown;
        bool own = shown != null && (shown.viaStreets || !nav.OnOurRoad);
        for (int i = a + stride; i <= b; i += stride) Seg(P(road.points[i - stride]), P(road.points[i]), 6f, i <= ic || own ? Behind : Ahead);
        void Line(List<Vector3> pts, float width, Color32 c)
        {
            float r2 = reach * reach;
            for (int i = 1; i < pts.Count; i++)
            {
                var wa = pts[i - 1]; var wb = pts[i];
                float dx = wa.x - px, dz = wa.z - pz;
                if (dx * dx + dz * dz > r2 * 1.5f) continue;
                Seg(P(wa), P(wb), width, c);
            }
        }
        if (nav != null && shown != null)
        {
            foreach (var alt in nav.Alternatives) if (alt != shown) Line(alt.pts, 5f, AltRoute);
            if (nav.Best != shown && nav.Best != null) Line(nav.Best.pts, 5f, AltRoute);
            if (own) Line(shown.pts, 7f, Ahead);
        }
        // the bus arrow (always pointing up: the map turns with the bus)
        int k = vh.currentVertCount;
        vh.AddVert(new Vector2(0f, 16f), Arrow, Vector2.zero); vh.AddVert(new Vector2(11f, -12f), Arrow, Vector2.zero);
        vh.AddVert(new Vector2(0f, -5f), Arrow, Vector2.zero); vh.AddVert(new Vector2(-11f, -12f), Arrow, Vector2.zero);
        vh.AddTriangle(k, k + 1, k + 2); vh.AddTriangle(k, k + 2, k + 3);
    }
}
