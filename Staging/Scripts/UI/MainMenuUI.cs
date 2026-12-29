using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Main menu over a 3D scene of the chosen bus.
///   Title   logo and "TAP TO START" (once per launch)
///   Hub     top bar: wallet, trips, settings, credits
///           left:  your bus (picture, name, service) and OPEN GARAGE
///           right: route cards, time of day (incl. LIVE = your phone's clock) and weather
///           bottom right: one big START TRIP button
///   Garage  see GarageUI
/// </summary>
public class MainMenuUI : MonoBehaviour
{
    static bool titleSeen;

    RectTransform canvas, titleLayer, hubLayer, leftPanel, rightPanel, topBar, playArea;
    MenuBackdrop backdrop;
    Dictionary<string, RenderTexture> pictures = new Dictionary<string, RenderTexture>();

    Text walletText, tripsText, busName, busStyle, bestText, messageText;
    RawImage busPicture;
    UiKit.Btn playButton, serviceButton;
    readonly List<UiKit.Btn> routeCards = new List<UiKit.Btn>();
    readonly List<UiKit.Btn> timeChips = new List<UiKit.Btn>();
    readonly List<UiKit.Btn> weatherChips = new List<UiKit.Btn>();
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
        SessionConfig.TimeOfDay = Mathf.Clamp(d.lastTime, 0, SessionConfig.TimeNames.Length - 1);
        SessionConfig.Weather = Mathf.Clamp(d.lastWeather, 0, SessionConfig.WeatherNames.Length - 1);

        if (backdrop != null) pictures = backdrop.RenderPictures(BusCatalog.Get(SessionConfig.BusId), Destination());

        canvas = UiKit.NewCanvas("MenuCanvas", 0, transform);
        BuildTitle();
        BuildHub();
        Refresh();
        if (titleSeen) ShowHub(false); else ShowTitle();
    }

    void OnDestroy()
    {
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
        var catcher = UiKit.Fill(titleLayer, new Color(0f, 0f, 0f, 0.25f), "TapCatcher");
        catcher.gameObject.AddComponent<Tap>().onTap = () => ShowHub(true);
        var logo = UiKit.Label(titleLayer, "ST BUS SIM", 160, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(logo.rectTransform, 0f, 0.64f, 1f, 0.86f);
        var stripe = UiKit.Area(titleLayer, "Stripe", 0.33f, 0.625f, 0.67f, 0.632f).gameObject.AddComponent<Image>();
        stripe.color = UiKit.Selected; stripe.raycastTarget = false;
        var tag = UiKit.Label(titleLayer, "S T A T E   T R A N S P O R T   S I M U L A T O R", 28, TextAnchor.MiddleCenter, UiKit.Selected);
        UiKit.Place(tag.rectTransform, 0f, 0.55f, 1f, 0.61f);
        var tap = UiKit.Label(titleLayer, "TAP TO START", 44, TextAnchor.MiddleCenter, Color.white, -1f, true);
        UiKit.Place(tap.rectTransform, 0f, 0.10f, 1f, 0.18f);
        tap.gameObject.AddComponent<Pulse>();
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
        hubLayer.gameObject.SetActive(true);
        if (!animate) return;
        StartCoroutine(UiKit.SlideIn(topBar, new Vector2(0f, 80f), 0.4f));
        StartCoroutine(UiKit.SlideIn(leftPanel, new Vector2(-120f, 0f), 0.45f, 0.05f));
        StartCoroutine(UiKit.SlideIn(rightPanel, new Vector2(120f, 0f), 0.45f, 0.1f));
        StartCoroutine(UiKit.SlideIn(playArea, new Vector2(0f, -80f), 0.45f, 0.15f));
    }

    // ================================================================== hub

    void BuildHub()
    {
        hubLayer = UiKit.Area(canvas, "Hub", 0, 0, 1, 1);

        // ---- top bar
        topBar = UiKit.Area(hubLayer, "TopBar", 0f, 0.88f, 1f, 1f);
        var logo = UiKit.Label(topBar, "ST BUS SIM", 60, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(logo.rectTransform, 0.03f, 0f, 0.4f, 1f);
        walletText = Chip(topBar, Ic.Rupee, new Vector2(-560f, -66f), 250f);
        tripsText = Chip(topBar, Ic.Flag, new Vector2(-300f, -66f), 200f);
        UiKit.RoundIcon(topBar, "Settings", Ic.Settings, new Vector2(1f, 1f), new Vector2(-150f, -26f), 84f,
            () => { overlay = SettingsPanel.Show(canvas, () => { SaveSystem.Load(); Refresh(); }, true); }, UiKit.Panel);
        UiKit.RoundIcon(topBar, "Credits", Ic.Info, new Vector2(1f, 1f), new Vector2(-48f, -26f), 84f, ShowCredits, UiKit.Panel);

        // ---- left: your bus
        leftPanel = UiKit.Box(hubLayer, "BusPanel", new Vector2(0f, 0.5f), new Vector2(56f, 10f), new Vector2(560f, 660f));
        var lp = leftPanel.gameObject.AddComponent<Image>(); lp.sprite = UiKit.Rounded; lp.type = Image.Type.Sliced; lp.color = UiKit.Panel;
        UiKit.Shadow(leftPanel);
        var col = UiKit.VBox(leftPanel, "Col", 10f, 30f, TextAnchor.UpperLeft);
        UiKit.Place(col, 0, 0, 1, 1);
        UiKit.Label(col, "YOUR BUS", 26, TextAnchor.MiddleLeft, UiKit.Muted, 32f, true);
        var frame = UiKit.Area(col, "PictureFrame", 0, 0, 1, 1);
        UiKit.Size(frame, -1f, 280f);
        var fimg = frame.gameObject.AddComponent<Image>(); fimg.sprite = UiKit.Rounded; fimg.type = Image.Type.Sliced; fimg.color = new Color(1f, 1f, 1f, 0.06f);
        frame.gameObject.AddComponent<Mask>();
        busPicture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        busPicture.transform.SetParent(frame, false);
        UiKit.Place(busPicture.rectTransform, 0, 0, 1, 1);
        busPicture.raycastTarget = false;
        busName = UiKit.Label(col, "", 64, TextAnchor.MiddleLeft, Color.white, 70f, true);
        busStyle = UiKit.Label(col, "", 28, TextAnchor.MiddleLeft, UiKit.Muted, 34f);
        serviceButton = UiKit.MakeButton(col, "", 26, UiKit.Button, CycleService, -1f, 60f, Ic.Route);
        UiKit.MakeButton(col, "OPEN GARAGE", 32, UiKit.Selected, OpenGarage, -1f, 76f, Ic.Bus);

        // ---- right: route, time, weather
        rightPanel = UiKit.Box(hubLayer, "TripPanel", new Vector2(1f, 0.5f), new Vector2(-56f, 60f), new Vector2(620f, 720f));
        var rp = rightPanel.gameObject.AddComponent<Image>(); rp.sprite = UiKit.Rounded; rp.type = Image.Type.Sliced; rp.color = UiKit.Panel;
        UiKit.Shadow(rightPanel);
        var rc = UiKit.VBox(rightPanel, "Col", 12f, 30f, TextAnchor.UpperLeft);
        UiKit.Place(rc, 0, 0, 1, 1);
        UiKit.Label(rc, "ROUTE", 26, TextAnchor.MiddleLeft, UiKit.Muted, 30f, true);
        foreach (var route in BusCatalog.Routes) routeCards.Add(RouteCard(rc, route));
        UiKit.Label(rc, "TIME OF DAY", 26, TextAnchor.MiddleLeft, UiKit.Muted, 34f, true);
        var timeRow = UiKit.HBox(rc, "Time", 6f, 70f);
        for (int i = 0; i < SessionConfig.TimeNames.Length; i++)
        {
            int k = i;
            bool live = i == SessionConfig.Live;
            timeChips.Add(UiKit.MakeButton(timeRow, live ? "LIVE" : SessionConfig.TimeNames[i].Split(' ')[1], 26, UiKit.Button,
                () => { SessionConfig.TimeOfDay = k; Refresh(); }, -1f, -1f, live ? Ic.Clock : null));
        }
        UiKit.Label(rc, "WEATHER", 26, TextAnchor.MiddleLeft, UiKit.Muted, 34f, true);
        var weatherRow = UiKit.HBox(rc, "Weather", 8f, 70f);
        string[] weatherIcons = { Ic.Sun, Ic.Rain, Ic.Storm };
        string[] weatherLabels = { "Clear", "Rain", "Storm" };
        for (int i = 0; i < 3; i++) { int k = i; weatherChips.Add(UiKit.MakeButton(weatherRow, weatherLabels[i], 26, UiKit.Button, () => { SessionConfig.Weather = k; Refresh(); }, -1f, -1f, weatherIcons[i])); }

        // ---- play
        playArea = UiKit.Box(hubLayer, "PlayArea", new Vector2(1f, 0f), new Vector2(-56f, 36f), new Vector2(620f, 170f));
        bestText = UiKit.Label(playArea, "", 28, TextAnchor.MiddleRight, UiKit.Muted);
        UiKit.Place(bestText.rectTransform, 0f, 0.80f, 1f, 1.05f);
        playButton = UiKit.MakeButton(playArea, "START TRIP", 52, UiKit.Selected, StartTrip, -1f, -1f, Ic.Play);
        UiKit.Place((RectTransform)playButton.button.transform, 0f, 0f, 1f, 0.76f);
        UiKit.Shadow((RectTransform)playButton.button.transform, 28f, 0.5f);

        messageText = UiKit.Label(hubLayer, "", 32, TextAnchor.MiddleCenter, UiKit.Selected, -1f, true);
        UiKit.Place(messageText.rectTransform, 0.3f, 0.04f, 0.65f, 0.12f);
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

    UiKit.Btn RouteCard(Transform parent, RouteInfo r)
    {
        var card = UiKit.MakeButton(parent, "", 30, UiKit.Button, () => { if (r.available) { SessionConfig.RouteId = r.id; Refresh(); } else Message("This route is coming in a later update"); }, -1f, 92f);
        var rt = card.button.transform;
        var parts = r.name.Split('→');
        string from = parts[0].Trim(), to = parts.Length > 1 ? parts[1].Trim() : "";
        var a = UiKit.Label(rt, from.ToUpperInvariant(), 32, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(a.rectTransform, 0.05f, 0.42f, 0.40f, 0.98f);
        var arrow = UiKit.Icon(rt, Ic.ArrowRight, 30, UiKit.Selected);
        UiKit.Place(arrow.rectTransform, 0.36f, 0.42f, 0.46f, 0.98f);
        var b = UiKit.Label(rt, to.ToUpperInvariant(), 32, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(b.rectTransform, 0.46f, 0.42f, 0.98f, 0.98f);
        var info = UiKit.Label(rt, r.available ? $"{r.km:0} km  •  {r.info}" : "Coming later", 24, TextAnchor.MiddleLeft, UiKit.Muted);
        UiKit.Place(info.rectTransform, 0.05f, 0.04f, 0.98f, 0.46f);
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
        busStyle.text = $"{bus.style}  •  {bus.seats} seats  •  {105f * bus.speedScale:0} km/h";
        busPicture.texture = pictures.TryGetValue(bus.id, out var pic) ? pic : null;
        busPicture.color = busPicture.texture != null ? Color.white : new Color(1f, 1f, 1f, 0f);
        SessionConfig.ServiceIndex = Mathf.Clamp(SessionConfig.ServiceIndex, 0, bus.services.Length - 1);
        serviceButton.text.text = "SERVICE: " + bus.services[SessionConfig.ServiceIndex].ToUpperInvariant() + (bus.services.Length > 1 ? "  (TAP TO CHANGE)" : "");

        for (int i = 0; i < BusCatalog.Routes.Length; i++)
        {
            var r = BusCatalog.Routes[i];
            bool sel = r.id == SessionConfig.RouteId;
            routeCards[i].Paint(sel ? new Color(1f, 0.72f, 0.05f, 0.28f) : r.available ? UiKit.Button : new Color(1f, 1f, 1f, 0.04f));
            var outline = routeCards[i].button.GetComponent<Outline>();
            if (outline == null) outline = routeCards[i].button.gameObject.AddComponent<Outline>();
            outline.effectColor = UiKit.Selected; outline.effectDistance = new Vector2(3f, -3f);
            outline.enabled = sel;
        }
        for (int i = 0; i < timeChips.Count; i++) timeChips[i].Paint(i == SessionConfig.TimeOfDay ? UiKit.Selected : UiKit.Button);
        for (int i = 0; i < weatherChips.Count; i++) weatherChips[i].Paint(i == SessionConfig.Weather ? UiKit.Selected : UiKit.Button);

        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        var best = SaveSystem.BestFor(route.id);
        bestText.text = best != null ? $"BEST ON THIS ROUTE  {best.score:N0}  ({best.stars}/3 STARS)" : "NO TRIPS ON THIS ROUTE YET";
        if (backdrop != null) backdrop.Show(bus, Destination());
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

    void CycleService()
    {
        var bus = BusCatalog.Get(SessionConfig.BusId);
        if (bus.services.Length < 2) return;
        SessionConfig.ServiceIndex = (SessionConfig.ServiceIndex + 1) % bus.services.Length;
        Refresh();
    }

    void StartTrip()
    {
        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        if (string.IsNullOrEmpty(route.scene) || !Application.CanStreamedLevelBeLoaded(route.scene))
        {
            Message($"The {route.name} scene is not built yet (Unity menu: ST Bus Sim > 14).");
            return;
        }
        var d = SaveSystem.Data;
        d.lastBus = SessionConfig.BusId;
        d.lastRoute = SessionConfig.RouteId;
        d.lastService = SessionConfig.ServiceIndex;
        d.lastTime = SessionConfig.TimeOfDay;
        d.lastWeather = SessionConfig.Weather;
        SaveSystem.Save();
        SceneLoader.Load(route.scene);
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
        var view = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        view.transform.SetParent(col, false);
        UiKit.Size(view.transform, -1f, 640f);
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
