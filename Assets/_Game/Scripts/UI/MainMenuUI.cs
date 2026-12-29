using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Main menu over a 3D scene of the chosen bus (laid out like the big mobile sims: the bus in the middle, one dominant
/// play button, everything else one tap away and never truncated).
///   Title   logo and "TAP TO START" (once per launch)
///   Hub     top bar: the way you play, wallet, trips, settings, credits
///           left:  your bus (picture, name, service), and under it the dock: GARAGE, DRIVERS (hire crews: straight to
///                  the depot's staff), DEPOT (fleet, timetable, reports), MAP
///           right: the trip's conditions: time of day (incl. LIVE = your phone's clock) and weather, as icon tiles
///           bottom: the routes as a slider of cards (the next ones peek in at the edge; arrows and swipe; it snaps to a
///                  card), long journeys and, in story mode, the chapters
///           bottom right: one big START TRIP button
///   Garage  see GarageUI
/// </summary>
public class MainMenuUI : MonoBehaviour
{
    static bool titleSeen;

    RectTransform canvas, titleLayer, hubLayer, modeLayer, leftPanel, rightPanel, topBar, playArea, dock, carousel;
    SnapCarousel snap;
    UiKit.Btn modeButton;
    MenuBackdrop backdrop;
    Dictionary<string, RenderTexture> pictures = new Dictionary<string, RenderTexture>();

    Text walletText, tripsText, busName, busStyle, bestText, messageText;
    RawImage busPicture;
    UiKit.Btn playButton, serviceButton;
    readonly List<UiKit.Btn> routeCards = new List<UiKit.Btn>();
    readonly List<(Journey j, UiKit.Btn card)> journeyCards = new List<(Journey, UiKit.Btn)>();
    readonly List<UiKit.Btn> timeChips = new List<UiKit.Btn>();
    readonly List<UiKit.Btn> weatherChips = new List<UiKit.Btn>();
    readonly List<UiKit.Btn> chapterCards = new List<UiKit.Btn>();
    RectTransform routeList, chapterList;
    ScrollRect routeScroll;
    Text routeHeader;
    string dutyBus, dutyRoute;                         // your own bus and route, kept while a story chapter is chosen
    GameObject overlay;
    GarageUI garage;
    float messageTime;

    void Start()
    {
        GameSettings.EnsureLoaded();
        GameSettings.Apply();
        SaveSystem.Load();
        Time.timeScale = 1f;
        AudioListener.pause = false;
        UiKit.EnsureEventSystem();
        backdrop = FindAnyObjectByType<MenuBackdrop>();

        var d = SaveSystem.Data;
        var last = BusCatalog.Get(d.lastBus);
        SessionConfig.BusId = SaveSystem.IsUnlocked(last.id) ? last.id : "lalpari";
        var lastRoute = BusCatalog.GetRoute(d.lastRoute);
        SessionConfig.RouteId = lastRoute.available ? lastRoute.id : "nagpur_wardha";
        SessionConfig.ServiceIndex = d.lastService;
        // the phone's own clock unless the player picks a time (every save starts on LIVE once with this version)
        SessionConfig.TimeOfDay = PlayerPrefs.GetInt("time_live_v1", 0) == 1 ? Mathf.Clamp(d.lastTime, 0, SessionConfig.TimeNames.Length - 1) : SessionConfig.Live;
        PlayerPrefs.SetInt("time_live_v1", 1);
        SessionConfig.Weather = Mathf.Clamp(d.lastWeather, 0, SessionConfig.WeatherNames.Length - 1);
        dutyBus = SessionConfig.BusId; dutyRoute = SessionConfig.RouteId;
        SessionConfig.Mode = (SessionConfig.PlayMode)Mathf.Clamp(d.lastMode, 0, 2);
        if (SessionConfig.Mode == SessionConfig.PlayMode.Story) Story.Prepare(Mathf.Min(Story.Done, Story.Chapters.Length - 1));

        if (backdrop != null) pictures = backdrop.RenderPictures(BusCatalog.Get(SessionConfig.BusId), Destination());

        canvas = UiKit.NewCanvas("MenuCanvas", 0, transform);
        BuildTitle();
        BuildHub();
        BuildModes();
        Refresh();
        if (titleSeen) ShowHub(false); else ShowTitle();
        FleetSystem.Notice += CrewNotice;
        FleetSystem.Tick();
    }

    void CrewNotice(string msg) { if (messageText != null) Message(msg); Refresh(); }

    void OnDestroy()
    {
        FleetSystem.Notice -= CrewNotice;
        foreach (var rt in pictures.Values) if (rt != null) rt.Release();
    }

    static string Destination()
    {
        var parts = BusCatalog.GetRoute(SessionConfig.RouteId).name.Split('→');
        return parts.Length > 1 ? parts[1].Split('(')[0].Trim() : "";
    }

    // ================================================================== title

    void BuildTitle()
    {
        titleLayer = UiKit.Area(canvas, "Title", 0, 0, 1, 1);
        // the entrance, cinematic (user: "catchy modern like GTA 6"): the world at golden hour shot after shot, the sunset
        // grade and letterbox bars, the logo big in the middle, one pulsing line to start; a tap anywhere goes on
        if (!MenuStyle.Slideshow(titleLayer, 0)) Backdrop(titleLayer, true);
        TitleVideo.Show(titleLayer, canvas);                  // the world moving: the recorded clip over the slideshow
        titleSound = new GameObject("TitleSound").AddComponent<TitleSound>();
        titleSound.transform.SetParent(transform, false);
        MenuStyle.Grade(titleLayer, 0.6f, true);
        MenuStyle.Logo(titleLayer, new Vector2(0.5f, 0.6f), 1100f);
        var line = UiKit.Label(titleLayer, "S T A T E   T R A N S P O R T   ·   M A H A R A S H T R A", 26, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.92f), -1f, true);
        UiKit.Place(line.rectTransform, 0.1f, 0.395f, 0.9f, 0.445f);
        var bus = BusCatalog.Get(SessionConfig.BusId);
        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        var now = UiKit.Label(titleLayer, ((bus != null ? bus.name : "Lalpari") + "   ·   " + (route != null ? route.name : "Maharashtra")).ToUpperInvariant(),
            22, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.82f), -1f, true);
        UiKit.Place(now.rectTransform, 0.4f, 0.875f, 0.965f, 0.925f);
        // TAP TO START in a thin glowing pill
        var pill = UiKit.Img(titleLayer, "StartPill", UiKit.Rounded, new Color(1f, 1f, 1f, 0.07f), new Vector2(0.5f, 0.17f), Vector2.zero, new Vector2(440f, 74f));
        pill.rectTransform.pivot = new Vector2(0.5f, 0.5f); pill.raycastTarget = false;
        var rim = pill.gameObject.AddComponent<Outline>(); rim.effectColor = new Color(1f, 0.66f, 0.28f, 0.85f); rim.effectDistance = new Vector2(1.5f, -1.5f);
        var tap = UiKit.Label(pill.transform, "TAP TO START", 32, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(tap.rectTransform, 0f, 0f, 1f, 1f);
        tap.gameObject.AddComponent<Pulse>();
        var by2 = UiKit.Label(titleLayer, BusCatalog.DeveloperCredit, 18, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.6f), -1f, true);
        UiKit.Place(by2.rectTransform, 0.5f, 0.006f, 0.97f, 0.046f);
        var ver = UiKit.Label(titleLayer, "v" + Application.version, 18, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.45f), -1f, true);
        UiKit.Place(ver.rectTransform, 0.03f, 0.006f, 0.3f, 0.046f);
        // the whole screen starts (over everything, clear)
        var catcher = UiKit.Fill(titleLayer, new Color(0f, 0f, 0f, 0f), "TapCatcher");
        catcher.gameObject.AddComponent<Tap>().onTap = TitleTapped;
    }

    TitleSound titleSound;

    /// <summary>The start: the engine fires; straight to the hub once a way to play has been chosen (the modes screen only
    /// the first time - it stays one tap away on the hub's mode pill).</summary>
    void TitleTapped()
    {
        if (titleSound != null) titleSound.Go();
        if (PlayerPrefs.GetInt("mode_chosen", 0) == 1) ShowHub(true); else ShowModes();
    }

    void ShowTitle()
    {
        titleLayer.gameObject.SetActive(true);
        hubLayer.gameObject.SetActive(false);
        StartCoroutine(UiKit.Fade(UiKit.Group(titleLayer.gameObject), 0f, 1f, 0.5f));
    }

    void ShowHub(bool animate)
    {
        titleSeen = true;
        titleLayer.gameObject.SetActive(false);
        modeLayer.gameObject.SetActive(false);
        hubLayer.gameObject.SetActive(true);
        Refresh();
        if (!animate) return;
        StartCoroutine(UiKit.SlideIn(topBar, new Vector2(0f, 80f), 0.4f));
        StartCoroutine(UiKit.SlideIn(leftPanel, new Vector2(0f, -80f), 0.45f, 0.05f));
        StartCoroutine(UiKit.SlideIn(rightPanel, new Vector2(0f, 60f), 0.45f, 0.1f));
        StartCoroutine(UiKit.SlideIn(playArea, new Vector2(0f, -80f), 0.45f, 0.15f));
        StartCoroutine(UiKit.SlideIn(dock, new Vector2(-120f, 0f), 0.45f, 0.12f));
        StartCoroutine(UiKit.SlideIn(carousel, new Vector2(0f, -80f), 0.45f, 0.18f));
    }

    // ================================================================== hub

    void BuildHub()
    {
        hubLayer = UiKit.Area(canvas, "Hub", 0, 0, 1, 1);

        // over the same world as the title (a second picture of it), dimmed a little under the glass panels
        var hubArt = UiKit.KeyArt(hubLayer, 1);
        if (hubArt == null) Backdrop(hubLayer, false);
        TitleVideo.Show(hubLayer, canvas, 0.9f);              // the same moving world as the title, under the glass panels
        if (hubArt != null || TitleVideo.Available) UiKit.Fill(hubLayer, new Color(0.01f, 0.01f, 0.03f, 0.22f), "HubDim").raycastTarget = false;
        MenuStyle.Grade(hubLayer, 0.42f, false);              // the entrance's sunset grade: the routes read over it

        // ---- top bar
        topBar = UiKit.Area(hubLayer, "TopBar", 0f, 0.88f, 1f, 1f);
        var logoSprite = UiKit.ThemeSprite("logo");
        if (logoSprite != null)
        {
            var logo = UiKit.Img(topBar, "Logo", logoSprite, Color.white, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(340f, 81f));
            logo.rectTransform.pivot = new Vector2(0f, 0.5f); logo.raycastTarget = false;
        }
        else
        {
            var logo = UiKit.Label(topBar, "ST BUS SIM", 60, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
            UiKit.Place(logo.rectTransform, 0.03f, 0f, 0.4f, 1f);
        }
        // the way you are playing, always in sight, and the way to change it
        modeButton = UiKit.MakeButton(topBar, "", 26, UiKit.Selected, ShowModes, -1f, -1f, Ic.Swap);
        var mb = (RectTransform)modeButton.button.transform;
        mb.anchorMin = mb.anchorMax = mb.pivot = new Vector2(0f, 0.5f);
        mb.anchoredPosition = new Vector2(420f, 0f); mb.sizeDelta = new Vector2(470f, 74f);
        UiKit.SunsetFill(modeButton.image);
        if (modeButton.text != null) modeButton.text.color = Color.white;
        if (modeButton.icon != null) modeButton.icon.color = Color.white;
        walletText = Chip(topBar, Ic.Rupee, new Vector2(-560f, -66f), 250f);
        tripsText = Chip(topBar, Ic.Flag, new Vector2(-300f, -66f), 200f);
        UiKit.RoundIcon(topBar, "Settings", Ic.Settings, new Vector2(1f, 1f), new Vector2(-150f, -26f), 84f,
            () => { overlay = SettingsPanel.Show(canvas, () => { SaveSystem.Load(); Refresh(); }, true); }, UiKit.Panel);
        UiKit.RoundIcon(topBar, "Credits", Ic.Info, new Vector2(1f, 1f), new Vector2(-48f, -26f), 84f, ShowCredits, UiKit.Panel);

        // ---- left: a slim icon rail (what you do besides driving, one tap each)
        dock = UiKit.VBox(hubLayer, "Rail", 14f, 0f, TextAnchor.MiddleCenter);
        dock.anchorMin = dock.anchorMax = dock.pivot = new Vector2(0f, 0.5f);
        dock.anchoredPosition = new Vector2(40f, 10f); dock.sizeDelta = new Vector2(128f, 4f * 118f + 3f * 14f);
        Tile(dock, Ic.Garage, "GARAGE", OpenGarage, 128f, 118f, true);
        var hire = Tile(dock, Ic.PersonAdd, "DRIVERS", () => OpenDepot(1), 128f, 118f);
        Badge(hire.button.transform, "HIRE");
        Tile(dock, Ic.Groups, "DEPOT", () => OpenDepot(0), 128f, 118f);
        Tile(dock, Ic.Place, "MAP", OpenMap, 128f, 118f);

        // ---- your bus: a compact card over START TRIP (the picture in the middle is the hero)
        leftPanel = UiKit.Box(hubLayer, "BusPanel", new Vector2(1f, 0f), new Vector2(-56f, 36f + 210f + 14f), new Vector2(560f, 158f));
        var lp = leftPanel.gameObject.AddComponent<Image>(); UiKit.Glass(lp, 0.55f);
        UiKit.Shadow(leftPanel);
        var frame = UiKit.Area(leftPanel, "PictureFrame", 0f, 0f, 0f, 1f);
        frame.offsetMin = new Vector2(12f, 12f); frame.offsetMax = new Vector2(12f + 206f, -12f);
        var fimg = frame.gameObject.AddComponent<Image>(); fimg.sprite = UiKit.Rounded; fimg.type = Image.Type.Sliced; fimg.color = new Color(1f, 1f, 1f, 0.06f);
        frame.gameObject.AddComponent<Mask>();
        busPicture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        busPicture.transform.SetParent(frame, false);
        UiKit.Place(busPicture.rectTransform, 0, 0, 1, 1);
        busPicture.raycastTarget = false;
        busName = UiKit.Label(leftPanel, "", 40, TextAnchor.MiddleLeft, Color.white, -1f, true);
        var bn = busName.rectTransform; bn.anchorMin = new Vector2(0f, 0.6f); bn.anchorMax = new Vector2(1f, 1f); bn.offsetMin = new Vector2(236f, 0f); bn.offsetMax = new Vector2(-16f, -6f);
        busName.resizeTextForBestFit = true; busName.resizeTextMaxSize = 40; busName.resizeTextMinSize = 24;
        busStyle = UiKit.Label(leftPanel, "", 20, TextAnchor.MiddleLeft, UiKit.Muted, -1f);
        var bs = busStyle.rectTransform; bs.anchorMin = new Vector2(0f, 0.37f); bs.anchorMax = new Vector2(1f, 0.6f); bs.offsetMin = new Vector2(236f, 0f); bs.offsetMax = new Vector2(-16f, 0f);
        busStyle.resizeTextForBestFit = true; busStyle.resizeTextMaxSize = 20; busStyle.resizeTextMinSize = 14;
        serviceButton = UiKit.MakeButton(leftPanel, "", 20, UiKit.Button, CycleService, -1f, -1f, Ic.Route);
        var sbt = (RectTransform)serviceButton.button.transform;
        sbt.anchorMin = new Vector2(0f, 0f); sbt.anchorMax = new Vector2(1f, 0.36f); sbt.offsetMin = new Vector2(236f, 12f); sbt.offsetMax = new Vector2(-16f, 0f);
        if (serviceButton.text != null) { serviceButton.text.resizeTextForBestFit = true; serviceButton.text.resizeTextMaxSize = 20; serviceButton.text.resizeTextMinSize = 14; }

        // ---- the trip's conditions: one glass strip of chips under the top bar (time of day | weather)
        rightPanel = UiKit.Box(hubLayer, "TripPanel", new Vector2(1f, 1f), new Vector2(-56f, -132f), new Vector2(8f * 92f + 8f * 8f + 3f + 28f, 112f));
        var rp = rightPanel.gameObject.AddComponent<Image>(); UiKit.Glass(rp, 0.5f);
        UiKit.Shadow(rightPanel);
        var strip = UiKit.HBox(rightPanel, "Chips", 8f, 92f, TextAnchor.MiddleCenter);
        UiKit.Place(strip, 0, 0, 1, 1);
        string[] timeIcons = { Ic.Sun, Ic.Sun, Ic.Twilight, Ic.Night, Ic.Clock };
        for (int i = 0; i < SessionConfig.TimeNames.Length; i++)
        {
            int k = i;
            bool live = i == SessionConfig.Live;
            timeChips.Add(Tile(strip, timeIcons[Mathf.Min(i, timeIcons.Length - 1)], live ? "LIVE" : SessionConfig.TimeNames[i].Split(' ')[1],
                () => { if (StoryLocked()) return; SessionConfig.TimeOfDay = k; Refresh(); }, 92f, 92f));
        }
        var divider = UiKit.Img(strip, "Divider", UiKit.Rounded, new Color(1f, 1f, 1f, 0.25f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 60f));
        divider.raycastTarget = false;
        UiKit.Size(divider.transform, 3f, 60f);
        string[] weatherIcons = { Ic.Sun, Ic.Rain, Ic.Storm };
        string[] weatherLabels = { "CLEAR", "RAIN", "STORM" };
        for (int i = 0; i < 3; i++) { int k = i; weatherChips.Add(Tile(strip, weatherIcons[i], weatherLabels[i], () => { if (StoryLocked()) return; SessionConfig.Weather = k; Refresh(); }, 92f, 92f)); }

        // ---- bottom: the routes as a slider of cards between the dock and the play button
        carousel = UiKit.Area(hubLayer, "Routes", 0f, 0f, 1f, 0f);
        carousel.anchorMin = new Vector2(0f, 0f); carousel.anchorMax = new Vector2(1f, 0f); carousel.pivot = new Vector2(0.5f, 0f);
        carousel.offsetMin = new Vector2(40f + 128f + 36f, 30f); carousel.offsetMax = new Vector2(-(56f + 560f + 36f), 30f + 300f);
        routeHeader = UiKit.Label(carousel, "ROUTES", 24, TextAnchor.MiddleLeft, UiKit.Muted, -1f, true);
        var hrt = routeHeader.rectTransform; hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(0.6f, 1f); hrt.pivot = new Vector2(0f, 1f);
        hrt.anchoredPosition = new Vector2(64f, 0f); hrt.sizeDelta = new Vector2(0f, 34f);
        var routeView = UiKit.Area(carousel, "RouteScroll", 0, 0, 1, 1);
        routeView.offsetMin = new Vector2(58f, 0f); routeView.offsetMax = new Vector2(-58f, -40f);
        routeView.gameObject.AddComponent<RectMask2D>();
        var viewHit = routeView.gameObject.AddComponent<Image>(); viewHit.color = new Color(0f, 0f, 0f, 0f);      // drag anywhere on the strip
        routeScroll = routeView.gameObject.AddComponent<ScrollRect>();
        routeList = UiKit.HBox(routeView, "Cards", 18f, -1f, TextAnchor.MiddleLeft);
        routeList.anchorMin = new Vector2(0f, 0f); routeList.anchorMax = new Vector2(0f, 1f); routeList.pivot = new Vector2(0f, 0.5f);
        routeList.offsetMin = routeList.offsetMax = Vector2.zero;
        routeList.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        routeScroll.content = routeList; routeScroll.horizontal = true; routeScroll.vertical = false;
        routeScroll.movementType = ScrollRect.MovementType.Elastic; routeScroll.scrollSensitivity = 40f; routeScroll.decelerationRate = 0.08f;
        foreach (var route in BusCatalog.Routes) if (route.available) routeCards.Add(RouteCard(routeList, route));
        // long journeys over the connected network (Nagpur → Amravati → Karanja (Lad) ...)
        foreach (var j in Journey.All()) journeyCards.Add((j, JourneyCard(routeList, j)));
        // story mode: the chapters instead of the routes (each opens when the one before is won)
        chapterList = UiKit.HBox(routeView, "Chapters", 18f, -1f, TextAnchor.MiddleLeft);
        chapterList.anchorMin = new Vector2(0f, 0f); chapterList.anchorMax = new Vector2(0f, 1f); chapterList.pivot = new Vector2(0f, 0.5f);
        chapterList.offsetMin = chapterList.offsetMax = Vector2.zero;
        chapterList.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        for (int i = 0; i < Story.Chapters.Length; i++) chapterCards.Add(ChapterCard(chapterList, i));
        snap = routeView.gameObject.AddComponent<SnapCarousel>();
        snap.scroll = routeScroll;
        // the arrows at both ends
        foreach (int dir in new[] { -1, 1 })
        {
            var arrow = UiKit.RoundIcon(carousel, dir < 0 ? "Prev" : "Next", dir < 0 ? Ic.Left : Ic.Right, new Vector2(dir < 0 ? 0f : 1f, 0.42f),
                new Vector2(dir < 0 ? 26f : -26f, 0f), 64f, () => snap.Step(dir), UiKit.Panel);
            arrow.image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        }

        // ---- play: one big gradient button at the bottom right, the best score over it
        playArea = UiKit.Box(hubLayer, "PlayArea", new Vector2(1f, 0f), new Vector2(-56f, 36f), new Vector2(560f, 210f));
        bestText = UiKit.Label(playArea, "", 22, TextAnchor.MiddleRight, UiKit.Muted);
        bestText.resizeTextForBestFit = true; bestText.resizeTextMaxSize = 22; bestText.resizeTextMinSize = 15;
        UiKit.Place(bestText.rectTransform, 0f, 0.8f, 1f, 1f);
        playButton = UiKit.MakeButton(playArea, "START TRIP", 56, UiKit.Selected, StartTrip, -1f, -1f, Ic.Play);
        UiKit.Place((RectTransform)playButton.button.transform, 0f, 0f, 1f, 0.76f);
        UiKit.Shadow((RectTransform)playButton.button.transform, 30f, 0.55f);
        UiKit.SunsetFill(playButton.image);
        if (playButton.text != null) playButton.text.color = Color.white;
        if (playButton.icon != null) playButton.icon.color = Color.white;

        messageText = UiKit.Label(hubLayer, "", 30, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(messageText.rectTransform, 0.1f, 0.74f, 0.5f, 0.8f);         // in the open, left of the conditions strip
    }

    /// <summary>A tile: an icon over one short word (the dock, the time and weather choices). Paints like a button.</summary>
    UiKit.Btn Tile(Transform parent, string glyph, string label, UnityEngine.Events.UnityAction onClick, float w, float h, bool accent = false)
    {
        var btn = UiKit.MakeButton(parent, "", 22, accent ? UiKit.Selected : UiKit.Button, onClick, w, h);
        var rt = btn.button.transform;
        if (btn.text != null) Destroy(btn.text.gameObject);
        btn.icon = UiKit.Icon(rt, glyph, h > 120f ? 54 : 40, Color.white);
        UiKit.Place(btn.icon.rectTransform, 0f, 0.36f, 1f, 0.96f);
        btn.text = UiKit.Label(rt, label, h > 120f ? 24 : 21, TextAnchor.MiddleCenter, Color.white, -1f, true);
        btn.text.resizeTextForBestFit = true; btn.text.resizeTextMaxSize = h > 120f ? 24 : 21; btn.text.resizeTextMinSize = 14;
        UiKit.Place(btn.text.rectTransform, 0.04f, 0.04f, 0.96f, 0.36f);
        btn.Paint(accent ? UiKit.Selected : UiKit.Button);
        return btn;
    }

    /// <summary>A small saffron badge on a tile's corner (DRIVERS: HIRE).</summary>
    static void Badge(Transform tile, string word)
    {
        var b = UiKit.Img(tile, "Badge", UiKit.Rounded, new Color(0.95f, 0.36f, 0.12f), new Vector2(1f, 1f), new Vector2(8f, 10f), new Vector2(72f, 30f));
        b.rectTransform.pivot = new Vector2(1f, 1f); b.raycastTarget = false;
        var t = UiKit.Label(b.transform, word, 18, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, 0f, 0f, 1f, 1f);
        b.gameObject.AddComponent<Pulse>();
    }

    Text Chip(Transform parent, string glyph, Vector2 pos, float width)
    {
        var chip = UiKit.Img(parent, "Chip", UiKit.Rounded, UiKit.Panel, new Vector2(1f, 1f), pos, new Vector2(width, 76f));
        chip.rectTransform.pivot = new Vector2(1f, 0.5f);
        var icon = UiKit.Icon(chip.transform, glyph, 36, UiKit.Selected);
        UiKit.Place(icon.rectTransform, 0.04f, 0f, 0.30f, 1f);
        var t = UiKit.Label(chip.transform, "", 36, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, 0.30f, 0f, 0.96f, 1f);
        return t;
    }

    const float CardW = 360f, CardH = 238f;

    /// <summary>The road's kind as a coloured chip on a card.</summary>
    static void RoadChip(Transform card, string word, Color c)
    {
        var chip = UiKit.Img(card, "Road", UiKit.Rounded, c, new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(150f, 32f));
        chip.rectTransform.pivot = new Vector2(0f, 1f); chip.raycastTarget = false;
        var t = UiKit.Label(chip.transform, word, 18, TextAnchor.MiddleCenter, Color.white, -1f, true);
        t.resizeTextForBestFit = true; t.resizeTextMaxSize = 18; t.resizeTextMinSize = 11;
        UiKit.Place(t.rectTransform, 0.04f, 0f, 0.96f, 1f);
    }

    static (string word, Color colour) RoadKind(RouteInfo r)
    {
        string n = (r.name + " " + r.road + " " + r.info).ToLowerInvariant();
        if (n.Contains("samruddhi")) return ("SAMRUDDHI", new Color(0.13f, 0.45f, 0.85f));
        if (n.Contains("ghat")) return ("GHAT ROAD", new Color(0.45f, 0.33f, 0.18f));
        if (n.Contains("nh ") || n.Contains("national") || n.Contains("4-lane")) return ("NATIONAL HWY", new Color(0.1f, 0.5f, 0.3f));
        return ("STATE ROAD", new Color(0.42f, 0.42f, 0.46f));
    }

    UiKit.Btn JourneyCard(Transform parent, Journey j)
    {
        var card = UiKit.MakeButton(parent, "", 30, UiKit.Button, () =>
        {
            if (!j.Unlocked) { Message($"{j.name}: every leg must be open first"); return; }
            SessionConfig.JourneyLegs = j.legs; SessionConfig.JourneyLeg = 0; SessionConfig.RouteId = j.legs[0]; Refresh();
        }, CardW, CardH);
        var rt = card.button.transform;
        RoadChip(rt, "LONG JOURNEY", new Color(0.6f, 0.2f, 0.55f));
        var a = UiKit.Label(rt, j.name.ToUpperInvariant(), 30, TextAnchor.UpperLeft, Color.white, -1f, true);
        a.resizeTextForBestFit = true; a.resizeTextMaxSize = 30; a.resizeTextMinSize = 18;
        UiKit.Place(a.rectTransform, 0.05f, 0.30f, 0.95f, 0.76f);
        var info = UiKit.Label(rt, $"{j.km:0} km  •  {j.info}", 20, TextAnchor.MiddleLeft, UiKit.Muted);
        info.resizeTextForBestFit = true; info.resizeTextMaxSize = 20; info.resizeTextMinSize = 13;
        UiKit.Place(info.rectTransform, 0.05f, 0.05f, 0.95f, 0.26f);
        return card;
    }

    UiKit.Btn RouteCard(Transform parent, RouteInfo r)
    {
        var card = UiKit.MakeButton(parent, "", 30, UiKit.Button, () =>
        {
            if (!r.Unlocked) { Message($"{r.name} opens after {r.unlockTrips} finished trips (you have {SaveSystem.Data.trips})"); return; }
            SessionConfig.RouteId = r.id; SessionConfig.JourneyLegs = null; dutyRoute = r.id; Refresh();
        }, CardW, CardH);
        var rt = card.button.transform;
        var (word, colour) = RoadKind(r);
        RoadChip(rt, word, colour);
        var parts = r.name.Split('→');
        string from = parts[0].Trim(), to = parts.Length > 1 ? parts[1].Replace("(Samruddhi)", "").Trim() : "";
        // from on one line, "→ to" on the next: long names fit instead of being cut
        var a = UiKit.Label(rt, from.ToUpperInvariant(), 34, TextAnchor.MiddleLeft, Color.white, -1f, true);
        a.resizeTextForBestFit = true; a.resizeTextMaxSize = 34; a.resizeTextMinSize = 20;
        UiKit.Place(a.rectTransform, 0.05f, 0.52f, 0.95f, 0.76f);
        var arrow = UiKit.Icon(rt, Ic.ArrowRight, 30, UiKit.Selected);
        UiKit.Place(arrow.rectTransform, 0.04f, 0.29f, 0.14f, 0.52f);
        var b = UiKit.Label(rt, to.ToUpperInvariant(), 34, TextAnchor.MiddleLeft, Color.white, -1f, true);
        b.resizeTextForBestFit = true; b.resizeTextMaxSize = 34; b.resizeTextMinSize = 20;
        UiKit.Place(b.rectTransform, 0.15f, 0.29f, 0.95f, 0.52f);
        // the drive's own distance and time (the speedometer's km), not the real road's 82 km and 2 h 10 m journey
        var info = UiKit.Label(rt, r.Unlocked ? r.DriveText : $"LOCKED  •  opens after {r.unlockTrips} trips", 20, TextAnchor.MiddleLeft, r.Unlocked ? UiKit.Muted : new Color(1f, 0.6f, 0.4f));
        info.resizeTextForBestFit = true; info.resizeTextMaxSize = 20; info.resizeTextMinSize = 13;
        UiKit.Place(info.rectTransform, 0.05f, 0.05f, 0.95f, 0.26f);
        if (!r.Unlocked)
        {
            var lockIcon = UiKit.Icon(rt, Ic.Lock, 34, new Color(1f, 1f, 1f, 0.6f));
            UiKit.Place(lockIcon.rectTransform, 0.78f, 0.78f, 0.97f, 0.98f);
        }
        return card;
    }

    // ================================================================== state

    void Refresh()
    {
        var d = SaveSystem.Data;
        walletText.text = d.money.ToString("N0");
        tripsText.text = d.trips + (d.trips == 1 ? " trip" : " trips");

        var bus = BusCatalog.Get(SessionConfig.BusId);
        busName.text = bus.name.ToUpperInvariant();
        var state = SaveSystem.StateOf(bus.id);
        busStyle.text = $"{bus.style}  •  {bus.seats} seats  •  condition {state.condition:0}%";
        busPicture.texture = pictures.TryGetValue(bus.id, out var pic) ? pic : null;
        busPicture.color = busPicture.texture != null ? Color.white : new Color(1f, 1f, 1f, 0f);
        SessionConfig.ServiceIndex = Mathf.Clamp(SessionConfig.ServiceIndex, 0, bus.services.Length - 1);
        serviceButton.text.text = "SERVICE: " + bus.services[SessionConfig.ServiceIndex].ToUpperInvariant() + (bus.services.Length > 1 ? "  ·  CHANGE" : "");

        var shown = System.Array.FindAll(BusCatalog.Routes, x => x.available);
        for (int i = 0; i < shown.Length && i < routeCards.Count; i++)
        {
            var r = shown[i];
            bool sel = r.id == SessionConfig.RouteId && SessionConfig.JourneyLegs == null;
            routeCards[i].Paint(sel ? new Color(1f, 0.72f, 0.05f, 0.28f) : r.Unlocked ? UiKit.Button : new Color(1f, 1f, 1f, 0.04f));
            var outline = routeCards[i].button.GetComponent<Outline>();
            if (outline == null) outline = routeCards[i].button.gameObject.AddComponent<Outline>();
            outline.effectColor = UiKit.Selected; outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = sel;
        }
        foreach (var (j, card) in journeyCards)
        {
            bool sel = SessionConfig.JourneyLegs != null && string.Join("+", SessionConfig.JourneyLegs) == string.Join("+", j.legs);
            card.Paint(sel ? new Color(1f, 0.72f, 0.05f, 0.28f) : j.Unlocked ? UiKit.Button : new Color(1f, 1f, 1f, 0.04f));
            var outline = card.button.GetComponent<Outline>();
            if (outline == null) outline = card.button.gameObject.AddComponent<Outline>();
            outline.effectColor = UiKit.Selected; outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = sel;
        }
        for (int i = 0; i < timeChips.Count; i++) timeChips[i].Paint(i == SessionConfig.TimeOfDay ? UiKit.Selected : UiKit.Button);
        for (int i = 0; i < weatherChips.Count; i++) weatherChips[i].Paint(i == SessionConfig.Weather ? UiKit.Selected : UiKit.Button);

        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        var best = SaveSystem.BestFor(route.id);
        bestText.text = best != null ? $"BEST ON THIS ROUTE  {best.score:N0}  ({best.stars}/3 STARS)" : "NO TRIPS ON THIS ROUTE YET";
        // the mode: chips, which list shows, the words on the play button
        var mode = SessionConfig.Mode;
        if (modeButton != null && modeButton.text != null)
            modeButton.text.text = (mode == SessionConfig.PlayMode.Story ? "STORY MODE" : mode == SessionConfig.PlayMode.FreeDrive ? "FREE DRIVE" : "CAREER: MSRTC DRIVER") + "   ·   CHANGE";
        bool storyOn = mode == SessionConfig.PlayMode.Story;
        routeList.gameObject.SetActive(!storyOn); chapterList.gameObject.SetActive(storyOn);
        routeScroll.content = storyOn ? chapterList : routeList;
        routeHeader.text = storyOn ? "STORY  -  LALPARI" : "ROUTE";
        for (int i = 0; i < chapterCards.Count; i++)
        {
            bool open = i <= Story.Done, sel = storyOn && i == SessionConfig.Chapter;
            chapterCards[i].Paint(sel ? new Color(1f, 0.72f, 0.05f, 0.28f) : open ? UiKit.Button : new Color(1f, 1f, 1f, 0.04f));
            var outline = chapterCards[i].button.GetComponent<Outline>();
            if (outline == null) outline = chapterCards[i].button.gameObject.AddComponent<Outline>();
            outline.effectColor = UiKit.Selected; outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = sel;
        }
        string playWords = mode == SessionConfig.PlayMode.FreeDrive ? "START FREE DRIVE" : storyOn ? "PLAY CHAPTER" : "START TRIP";
        if (playButton.text != null) playButton.text.text = playWords;
        if (mode == SessionConfig.PlayMode.FreeDrive) bestText.text = "FREE DRIVE  •  NO TIMETABLE, NO DUTY, NO SCORE";
        else if (storyOn && Story.Get(SessionConfig.Chapter) != null) bestText.text = Story.Get(SessionConfig.Chapter).tagline.ToUpperInvariant();
        if (backdrop != null) backdrop.Show(bus, Destination());
        // the chosen card in view in the slider
        if (snap != null)
        {
            UiKit.Btn chosen = null;
            if (storyOn) { if (SessionConfig.Chapter >= 0 && SessionConfig.Chapter < chapterCards.Count) chosen = chapterCards[SessionConfig.Chapter]; }
            else
            {
                for (int i = 0; i < shown.Length && i < routeCards.Count; i++) if (shown[i].id == SessionConfig.RouteId && SessionConfig.JourneyLegs == null) chosen = routeCards[i];
                foreach (var (j, card) in journeyCards) if (SessionConfig.JourneyLegs != null && string.Join("+", SessionConfig.JourneyLegs) == string.Join("+", j.legs)) chosen = card;
            }
            if (chosen != null) snap.Focus((RectTransform)chosen.button.transform);
        }
    }

    void Message(string text) { messageText.text = text; messageTime = 3.5f; }

    void Update()
    {
        if (messageTime > 0f) { messageTime -= Time.deltaTime; if (messageTime <= 0f) messageText.text = ""; }
        if (BackPressed())
        {
            if (overlay != null) { Destroy(overlay); overlay = null; }
            else if (garage != null) garage.Close();
            else if (hubLayer.gameObject.activeSelf) ShowTitle();
            else Quit();
        }
    }

    static bool BackPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Escape);       // also Android's back button
#else
        return false;
#endif
    }

    void OpenGarage()
    {
        hubLayer.gameObject.SetActive(false);
        garage = GarageUI.Open(canvas, backdrop, pictures);
        garage.onChanged = Refresh;
        garage.onClose = () => { garage = null; hubLayer.gameObject.SetActive(true); Refresh(); };
    }

    /// <summary>The depot: hire crews, buy more buses, plan the trips they run.</summary>
    void OpenDepot() => OpenDepot(0);

    /// <summary>The depot on a tab: 0 the fleet, 1 the staff (hire drivers and conductors).</summary>
    void OpenDepot(int tab)
    {
        if (overlay != null) return;
        hubLayer.gameObject.SetActive(false);
        var depot = DepotUI.Open(canvas, tab);
        overlay = depot.gameObject;
        depot.onClose = () => { overlay = null; hubLayer.gameObject.SetActive(true); Refresh(); };
    }

    /// <summary>The Maharashtra route map: pick a route on the map.</summary>
    void OpenMap()
    {
        if (overlay != null) return;
        var map = RouteMapUI.Open(canvas);
        overlay = map.gameObject;
        map.onChanged = Refresh;
        map.onClose = () => { overlay = null; Refresh(); };
    }

    void CycleService()
    {
        var bus = BusCatalog.Get(SessionConfig.BusId);
        if (bus.services.Length < 2) return;
        SessionConfig.ServiceIndex = (SessionConfig.ServiceIndex + 1) % bus.services.Length;
        Refresh();
    }

    void StartTrip()
    {
        if (SessionConfig.Mode == SessionConfig.PlayMode.Story) { ShowChapter(SessionConfig.Chapter); return; }
        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        if (!route.Unlocked) { Message($"{route.name} opens after {route.unlockTrips} finished trips"); return; }
        if (string.IsNullOrEmpty(route.scene) || !Application.CanStreamedLevelBeLoaded(route.scene))
        {
            Message($"The {route.name} scene is not built yet (Unity menu: ST Bus Sim > 14).");
            return;
        }
        var d = SaveSystem.Data;
        var away = FleetSystem.TripOfBus(SessionConfig.BusId);
        if (away != null) { Message($"This bus is on the road with a crew ({FleetSystem.Status(away).ToLowerInvariant()}). Pick another bus or wait."); return; }
        var st = SaveSystem.StateOf(SessionConfig.BusId);
        if (st.condition < BusCatalog.MinConditionToDrive)
        {
            Message($"Your bus is in bad shape ({st.condition:0}%). Repair it in the garage workshop.");
            OpenGarage();
            return;
        }
        d.lastBus = SessionConfig.BusId;
        d.lastRoute = SessionConfig.RouteId;
        d.lastService = SessionConfig.ServiceIndex;
        d.lastTime = SessionConfig.TimeOfDay;
        d.lastWeather = SessionConfig.Weather;
        d.lastMode = (int)SessionConfig.Mode;
        SaveSystem.Save();
        SceneLoader.Load(route.scene);
    }

    // ================================================================== the way to play (after the title, and from CHANGE)

    void BuildModes()
    {
        modeLayer = UiKit.Area(canvas, "Modes", 0, 0, 1, 1);
        if (!MenuStyle.Slideshow(modeLayer, 3)) Backdrop(modeLayer, false);
        TitleVideo.Show(modeLayer, canvas, 0.85f);
        UiKit.Fill(modeLayer, new Color(0.01f, 0.01f, 0.03f, 0.42f), "Scrim").raycastTarget = false;
        MenuStyle.Grade(modeLayer, 0.45f, false);
        var head = UiKit.Label(modeLayer, "CHOOSE YOUR ROAD", 78, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(head.rectTransform, 0.05f, 0.85f, 0.95f, 0.965f);
        var headSub = UiKit.Label(modeLayer, "C A R E E R   ·   S T O R Y   ·   F R E E   D R I V E", 20, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(headSub.rectTransform, 0.05f, 0.805f, 0.95f, 0.85f);
        ModeCard(0, Ic.Bus, "CAREER", "MSRTC DRIVER", "Run the timetable. Earn your pay. Build your depot.", "YOUR DUTY", SessionConfig.PlayMode.Duty);
        ModeCard(1, Ic.Flag, "STORY", "LALPARI", "Sameer Jadhav's first year at Ganeshpeth depot.",
            $"CHAPTER {Mathf.Min(Story.Done + 1, Story.Chapters.Length)} OF {Story.Chapters.Length}", SessionConfig.PlayMode.Story);
        ModeCard(2, Ic.Route, "FREE DRIVE", "JUST THE ROAD", "Any route. Any bus. No clock, no score.", "NO RULES", SessionConfig.PlayMode.FreeDrive);
        modeLayer.gameObject.SetActive(false);
    }

    /// <summary>A tall poster card: its own shot under a dark fade, a sunset tag, the mode big, one line, PLAY.</summary>
    void ModeCard(int i, string icon, string title, string sub, string line, string tag, SessionConfig.PlayMode mode)
    {
        float x0 = 0.05f + i * 0.31f;
        var card = UiKit.RoundedPanel(modeLayer, Color.white, "Mode_" + title, x0, 0.09f, x0 + 0.28f, 0.78f);
        card.gameObject.AddComponent<Mask>().showMaskGraphic = true;            // the picture clipped to the rounded card
        card.gameObject.AddComponent<Tap>().onTap = () => { SetMode(mode); ShowHub(true); };
        MenuStyle.Art(card.transform, 1 + i * 2, "Picture");
        var fade = UiKit.ThemeSprite("fade_bottom");
        var shade = UiKit.Area(card.transform, "Shade", 0f, 0f, 1f, 0.72f).gameObject.AddComponent<Image>();
        shade.raycastTarget = false;
        if (fade != null) { shade.sprite = fade; shade.color = new Color(0.03f, 0.01f, 0.05f, 0.95f); } else shade.color = new Color(0f, 0f, 0f, 0.55f);
        var edge = card.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(1f, 1f, 1f, 0.18f); edge.effectDistance = new Vector2(1.5f, -1.5f);
        // the tag top left, the icon top right
        var tagBg = UiKit.Img(card.transform, "Tag", UiKit.Rounded, Color.white, new Vector2(0f, 1f), new Vector2(22f, -22f), new Vector2(tag.Length * 13f + 48f, 42f));
        tagBg.raycastTarget = false;
        UiKit.SunsetFill(tagBg);
        var tagText = UiKit.Label(tagBg.transform, tag, 20, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(tagText.rectTransform, 0f, 0f, 1f, 1f);
        var ic = UiKit.Icon(card.transform, icon, 54, Color.white);
        var icr = ic.rectTransform; icr.anchorMin = icr.anchorMax = icr.pivot = new Vector2(1f, 1f);
        icr.anchoredPosition = new Vector2(-22f, -16f); icr.sizeDelta = new Vector2(70f, 70f);
        // the words over the dark foot of the picture
        var t = UiKit.Label(card.transform, title, 66, TextAnchor.LowerLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, 0.07f, 0.27f, 0.95f, 0.43f);
        var st = UiKit.Label(card.transform, sub, 26, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(st.rectTransform, 0.07f, 0.205f, 0.95f, 0.27f);
        var body = UiKit.Label(card.transform, line, 24, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.88f));
        body.resizeTextForBestFit = true; body.resizeTextMaxSize = 24; body.resizeTextMinSize = 16;
        UiKit.Place(body.rectTransform, 0.07f, 0.12f, 0.93f, 0.2f);
        var play = UiKit.MakeButton(card.transform, "PLAY", 30, UiKit.Selected, () => { SetMode(mode); ShowHub(true); }, -1f, -1f, Ic.Play);
        UiKit.Place((RectTransform)play.button.transform, 0.07f, 0.03f, 0.93f, 0.105f);
        UiKit.SunsetFill(play.image);
        if (play.text != null) play.text.color = Color.white;
        if (play.icon != null) play.icon.color = Color.white;
    }

    void ShowModes()
    {
        titleSeen = true;
        titleLayer.gameObject.SetActive(false);
        hubLayer.gameObject.SetActive(false);
        modeLayer.gameObject.SetActive(true);
        StartCoroutine(UiKit.Fade(UiKit.Group(modeLayer.gameObject), 0f, 1f, 0.35f));
    }

    // ================================================================== modes and the story

    bool StoryLocked()
    {
        if (SessionConfig.Mode != SessionConfig.PlayMode.Story) return false;
        Message("The chapter sets the time of day and the weather");
        return true;
    }

    void SetMode(SessionConfig.PlayMode m)
    {
        PlayerPrefs.SetInt("mode_chosen", 1);                // the title then goes straight to the hub
        var was = SessionConfig.Mode;
        if (was == m) { Refresh(); return; }
        if (was == SessionConfig.PlayMode.Story) { SessionConfig.BusId = dutyBus; SessionConfig.RouteId = dutyRoute; SessionConfig.Chapter = -1; }
        else { dutyBus = SessionConfig.BusId; dutyRoute = SessionConfig.RouteId; }
        SessionConfig.Mode = m;
        if (m == SessionConfig.PlayMode.Story) Story.Prepare(Mathf.Min(Story.Done, Story.Chapters.Length - 1));
        SaveSystem.Data.lastMode = (int)m;
        SaveSystem.Save();
        Message(m == SessionConfig.PlayMode.FreeDrive ? "Free drive: drive any route your way - no timetable, no duty, no score"
              : m == SessionConfig.PlayMode.Story ? "Story: Sameer Jadhav's first year at Ganeshpeth depot" : "Duty: the timetable, the passengers, the pay");
        Refresh();
    }

    UiKit.Btn ChapterCard(Transform parent, int i)
    {
        var c = Story.Chapters[i];
        var card = UiKit.MakeButton(parent, "", 30, UiKit.Button, () =>
        {
            if (i > Story.Done) { Message("Win the chapter before it to open this one"); return; }
            Story.Prepare(i); Refresh();
        }, CardW, CardH);
        var rt = card.button.transform;
        RoadChip(rt, $"CHAPTER {i + 1}", new Color(0.85f, 0.3f, 0.2f));
        var a = UiKit.Label(rt, c.title, 30, TextAnchor.UpperLeft, Color.white, -1f, true);
        a.resizeTextForBestFit = true; a.resizeTextMaxSize = 30; a.resizeTextMinSize = 18;
        UiKit.Place(a.rectTransform, 0.05f, 0.40f, 0.95f, 0.76f);
        var info = UiKit.Label(rt, (i < Story.Done ? "WON  •  " : i == Story.Done ? "" : "LOCKED  •  ") + c.tagline, 20, TextAnchor.UpperLeft, UiKit.Muted);
        info.resizeTextForBestFit = true; info.resizeTextMaxSize = 20; info.resizeTextMinSize = 13;
        UiKit.Place(info.rectTransform, 0.05f, 0.05f, 0.95f, 0.38f);
        return card;
    }

    /// <summary>The chapter card: who says what before you set off, then BEGIN.</summary>
    void ShowChapter(int i)
    {
        var c = Story.Get(i);
        if (c == null) return;
        var route = BusCatalog.GetRoute(c.route);
        if (string.IsNullOrEmpty(route.scene) || !Application.CanStreamedLevelBeLoaded(route.scene)) { Message($"The {route.name} scene is not built yet."); return; }
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.8f), "ChapterOverlay");
        overlay = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.2f, 0.1f, 0.8f, 0.9f);
        UiKit.Paithani(panel.transform, 0.05f, 1f, 0.95f, 1f, 14f).rectTransform.anchoredPosition = new Vector2(0f, -8f);
        var col = UiKit.VBox(panel.transform, "Col", 12f, 34f);
        var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        UiKit.Label(col, c.title, 56, TextAnchor.MiddleCenter, UiKit.Selected, 74f);
        UiKit.Label(col, $"{c.tagline}  •  {BusCatalog.Get(c.bus).name}  •  {route.name}  •  {SessionConfig.TimeNames[c.time]}  •  {SessionConfig.WeatherNames[c.weather]}", 24, TextAnchor.MiddleCenter, UiKit.Muted, 40f);
        foreach (var line in c.intro)
        {
            var who = UiKit.Label(col, line.who, 22, TextAnchor.MiddleLeft, UiKit.Selected, 30f, true);
            var t = UiKit.Label(col, "\"" + line.text + "\"", 28, TextAnchor.MiddleLeft, Color.white, 74f);
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = 28; t.resizeTextMinSize = 16;
        }
        var goals = new List<string>();
        if (c.needOnTime) goals.Add("on time"); if (c.needNoCrash) goals.Add("no crash"); if (c.needNoFine) goals.Add("no fine");
        foreach (var m in c.missions) goals.Add(m.Trim().ToLowerInvariant() == "on time to" ? "on time to the stand" : m.Trim().ToLowerInvariant());
        UiKit.Label(col, "TO WIN:  " + string.Join("  •  ", goals) + $"     REWARD ₹{c.reward:N0}", 24, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.55f), 40f);
        var row = UiKit.HBox(col, "Buttons", 16f, 96f);
        UiKit.MakeButton(row, "BEGIN CHAPTER", 38, UiKit.Selected, () =>
        {
            Story.Prepare(i);
            SaveSystem.Data.lastMode = (int)SessionConfig.PlayMode.Story;
            SaveSystem.Save();
            SceneLoader.Load(route.scene);
        }, -1f, -1f, Ic.Play);
        UiKit.MakeButton(row, "BACK", 38, UiKit.Button, () => { Destroy(overlay); overlay = null; }, -1f, -1f, Ic.Close);
    }

    void ShowCredits()
    {
        if (overlay != null) return;
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.75f), "CreditsOverlay");
        overlay = root.gameObject;
        var panel = UiKit.RoundedPanel(root.transform, UiKit.Panel, "Panel", 0.16f, 0.08f, 0.84f, 0.92f);
        var col = UiKit.VBox(panel.transform, "Col", 12f, 36f, TextAnchor.UpperCenter);
        UiKit.Place(col, 0, 0, 1, 1);
        UiKit.Label(col, "CREDITS", 56, TextAnchor.MiddleCenter, Color.white, 80f, true);
        UiKit.Label(col, BusCatalog.DeveloperCredit, 34, TextAnchor.MiddleCenter, UiKit.Selected, 48f, true);
        if (!string.IsNullOrEmpty(BusCatalog.DeveloperLinkedIn))
            UiKit.MakeButton(col, "LINKEDIN", 30, new Color(0.04f, 0.4f, 0.76f), () => Application.OpenURL(BusCatalog.DeveloperLinkedIn), -1f, 64f, Ic.Info);
        var view = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        view.transform.SetParent(col, false);
        UiKit.Size(view.transform, -1f, 540f);
        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        content.transform.SetParent(view.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(0.5f, 1f);
        crt.offsetMin = crt.offsetMax = Vector2.zero;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var asset = Resources.Load<TextAsset>("credits");
        UiKit.Label(content.transform, asset != null ? asset.text : "No credits file found.", 28, TextAnchor.UpperLeft, UiKit.Text);
        var scroll = view.GetComponent<ScrollRect>();
        scroll.content = crt; scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;
        UiKit.MakeButton(col, "CLOSE", 36, UiKit.Selected, () => { Destroy(overlay); overlay = null; }, -1f, 84f, Ic.Close);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>The cinematic layer under a menu: dark fades for legible text over the 3D scene and slowly turning rangoli
    /// in the corners (a Maharashtrian touch on the 2027 look).</summary>
    void Backdrop(RectTransform layer, bool title)
    {
        var bottom = UiKit.ThemeSprite("fade_bottom");
        if (bottom != null)
        {
            var f = UiKit.Area(layer, "FadeBottom", 0f, 0f, 1f, title ? 0.5f : 0.35f).gameObject.AddComponent<Image>();
            f.sprite = bottom; f.raycastTarget = false;                     // clear at the top, dark at the bottom
        }
        var left = UiKit.ThemeSprite("fade_left");
        if (left != null && !title)
        {
            var f = UiKit.Area(layer, "FadeLeft", 0f, 0f, 0.42f, 1f).gameObject.AddComponent<Image>();
            f.sprite = left; f.raycastTarget = false;
        }
        var rangoli = UiKit.ThemeSprite("rangoli");
        if (rangoli == null) return;
        foreach (var (anchor, pos, size, alpha, speed) in new[] { (new Vector2(0f, 1f), new Vector2(-60f, 60f), 460f, title ? 0.2f : 0.1f, 3f), (new Vector2(1f, 0f), new Vector2(90f, -90f), 600f, title ? 0.16f : 0.08f, -2f) })
        {
            var r = UiKit.Img(layer, "Rangoli", rangoli, new Color(1f, 1f, 1f, alpha), anchor, pos, new Vector2(size, size));
            r.rectTransform.pivot = new Vector2(0.5f, 0.5f); r.raycastTarget = false;
            r.gameObject.AddComponent<Spin>().speed = speed;
            r.transform.SetSiblingIndex(1);
        }
    }

    class Spin : MonoBehaviour
    {
        public float speed = 3f;
        void Update() => transform.Rotate(0f, 0f, speed * Time.unscaledDeltaTime);
    }

    /// <summary>The logo breathes a little (scale 1 - 1.015).</summary>
    class Breathe : MonoBehaviour
    {
        void Update() => transform.localScale = Vector3.one * (1f + 0.0075f * (1f + Mathf.Sin(Time.unscaledTime * 1.3f)));
    }

    class Tap : MonoBehaviour, IPointerClickHandler
    {
        public System.Action onTap;
        public void OnPointerClick(PointerEventData e) { onTap?.Invoke(); }
    }

    class Pulse : MonoBehaviour
    {
        Text text;
        void Awake() { text = GetComponent<Text>(); }
        void Update() { if (text != null) { var c = text.color; c.a = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f)); text.color = c; } }
    }
}

/// <summary>
/// A horizontal slider of cards that settles on a card: after a swipe it glides so the nearest card sits at the left
/// edge (the next one peeks in at the right, so there is clearly more), the arrows step one card, Focus() brings a card
/// into view (the chosen route).
/// </summary>
public class SnapCarousel : MonoBehaviour, IBeginDragHandler, IEndDragHandler
{
    public ScrollRect scroll;
    bool dragging; float target = -1f;

    public void OnBeginDrag(PointerEventData e) { dragging = true; target = -1f; }
    public void OnEndDrag(PointerEventData e) { dragging = false; target = Nearest(); }

    RectTransform Content => scroll != null ? scroll.content : null;
    float Range => Content == null ? 0f : Mathf.Max(0f, Content.rect.width - ((RectTransform)scroll.transform).rect.width);

    /// <summary>The content's x offsets that put each card at the left edge.</summary>
    System.Collections.Generic.List<float> Stops()
    {
        var list = new System.Collections.Generic.List<float>();
        if (Content == null) return list;
        foreach (RectTransform c in Content) if (c.gameObject.activeSelf) list.Add(Mathf.Clamp(c.anchoredPosition.x - c.rect.width * c.pivot.x, 0f, Range));
        list.Add(Range);
        return list;
    }

    float Current => Range <= 0f ? 0f : scroll.horizontalNormalizedPosition * Range;

    float Nearest()
    {
        float best = 0f, bd = float.MaxValue, x = Current;
        foreach (var s in Stops()) { float d = Mathf.Abs(s - x); if (d < bd) { bd = d; best = s; } }
        return best;
    }

    public void Step(int dir)
    {
        var stops = Stops(); float x = Current;
        float pick = dir > 0 ? Range : 0f;
        if (dir > 0) { foreach (var s in stops) if (s > x + 2f) { pick = s; break; } }
        else for (int i = stops.Count - 1; i >= 0; i--) if (stops[i] < x - 2f) { pick = stops[i]; break; }
        target = pick;
    }

    RectTransform pending;

    /// <summary>The chosen card in the middle of the slider (as far as the ends allow). Laid out first: the slider may
    /// have just been built or shown, so this waits a frame for the layout before it moves.</summary>
    public void Focus(RectTransform card) { pending = card; }

    void ApplyFocus(RectTransform card, bool jump)
    {
        Canvas.ForceUpdateCanvases();
        if (card == null || Content == null || Range <= 0f) return;
        float left = card.anchoredPosition.x - card.rect.width * card.pivot.x;
        float view = ((RectTransform)scroll.transform).rect.width;
        float x = Mathf.Clamp(left - (view - card.rect.width) * 0.5f, 0f, Range);
        if (jump) { scroll.velocity = Vector2.zero; scroll.horizontalNormalizedPosition = x / Range; target = -1f; }
        else target = x;
    }

    bool shownOnce;
    void OnEnable() { shownOnce = false; }

    void LateUpdate()
    {
        if (pending != null && Content != null && Content.rect.width > 1f)
        {
            ApplyFocus(pending, !shownOnce);           // the first time the slider shows: straight there
            shownOnce = true; pending = null;
        }
        if (dragging || target < 0f || scroll == null || Range <= 0f) return;
        if (!dragging && scroll.velocity.sqrMagnitude > 400f * 400f) return;        // let a fast fling slow first
        scroll.velocity = Vector2.zero;
        float x = Mathf.Lerp(Current, target, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
        if (Mathf.Abs(x - target) < 0.5f) { x = target; target = -1f; }
        scroll.horizontalNormalizedPosition = x / Range;
    }
}
