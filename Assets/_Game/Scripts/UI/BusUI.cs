using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The driving HUD, laid out for two thumbs (keep driving controls at the screen edges, big targets, a clear centre), and
/// drawn like a real bus's switchgear (art from tools/make_dash.py and tools/make_icons.py):
///   bottom left   steering: a leather wheel, arrow buttons or tilt (Settings > Steering); the indicators above it
///   bottom right  rubber-and-steel pedals: the tall accelerator, the wide brake; the horn, the spring-brake lever and the
///                 gearbox (a leather boot with the knob in an H-gate, or P R N D) above them (placed by DashControls)
///   bottom centre the instrument cluster: chrome-bezel speedometer and tachometer, the fuel and air-pressure gauges, the
///                 multi-information display with the tell-tale lamps, and the rocker switches (headlights, high beam,
///                 hazard, wipers) on the console between the dials
///   top           mirrors in the driver's view, the camera menu (pause is added by GameSession)
/// Works with the mouse in the editor and multi-touch on a phone.
/// </summary>
public class BusUI : MonoBehaviour
{
    public BusController bus;
    public BusInput input;
    public BusIndicators indicators;
    public BusDoors doors;
    public CameraRig cameraRig;

    RectTransform canvas, steerRoot;
    SteeringWheelUI wheel;
    PedalControl accel, brake;
    HoldButton steerLeft, steerRight;
    Image accelImg, brakeImg;
    UiKit.Btn leftBtn, rightBtn, hazardBtn, lightsBtn, doorBtn, camBtn, wiperBtn, highBtn;
    RectTransform needle, tachNeedle, fuelNeedle, airNeedle, cameraMenu;
    Image knobImg;
    Text speedText, gearText, wiperText, midInfo, midClock, midStatus, limitText;
    Image limitRing; int lastLimit = -1;
    Graphic lampLeft, lampRight, lampLights, lampHigh, lampPark, absLamp, engineLamp;
    readonly System.Collections.Generic.Dictionary<Image, Image> rockerWindow = new System.Collections.Generic.Dictionary<Image, Image>();
    float airBar = 8.2f, lastBrakeP, lastHand;
    GameObject[] cabHides;
    bool lowAirWarned;
    bool compressor;
    int lastMinute = -1;
    static readonly Color Lcd = new Color(1f, 0.74f, 0.32f, 1f), Green = new Color(0.3f, 0.92f, 0.42f, 1f), Blue = new Color(0.35f, 0.62f, 1f, 1f);
    GearKnobUI knobUI;
    HandbrakeLeverUI lever;
    Image leverHandle;
    RawImage mirrorL, mirrorR;
    BusMirrors mirrors;
    BusWipers wipers;
    readonly System.Collections.Generic.List<(UiKit.Btn btn, CameraRig.Mode mode)> camChips = new System.Collections.Generic.List<(UiKit.Btn, CameraRig.Mode)>();
    float cameraMenuTimer;
    StopHud hud;
    Image gateImg;
    Image knobGlow; Text neutralLabel;
    static readonly Color LabelIdle = new Color(0.92f, 0.92f, 0.92f, 1f), LabelDim = new Color(0.65f, 0.65f, 0.68f, 1f), ReverseIdle = new Color(1f, 0.45f, 0.38f, 1f);
    readonly System.Collections.Generic.List<(Text t, int gear)> manualLabels = new System.Collections.Generic.List<(Text, int)>();
    readonly System.Collections.Generic.List<(Text t, int lever)> autoLabels = new System.Collections.Generic.List<(Text, int)>();
    int gateMode = -1;
    BusLights lights;
    int builtSteering = -1;
    float tiltNeutral, arrowSteer, tiltSteer;
    ScreenOrientation tiltOrientation;
    bool tiltCalibrated;
    int lastSpeed = -1, lastGear = -99;

    void Start()
    {
        if (lights == null && bus != null) lights = bus.GetComponent<BusLights>();
        GameSettings.EnsureLoaded();
        UiKit.EnsureEventSystem();
        Build();
    }

    void Build()
    {
        canvas = UiKit.NewCanvas("TouchUI", 0, transform);

        // drag anywhere that is not a control to look around (first child = behind every control)
        var look = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0f), "LookArea");
        look.gameObject.AddComponent<GarageUI.DragArea>().onDrag = d => { if (cameraRig != null) cameraRig.AddLook(d); };

        // ---- pedals (bottom right): analog, the thumb's place on the pedal sets the pressure. Real pedals: black ribbed
        //      rubber in a steel frame, the accelerator tall and narrow at the edge, the brake wide beside it
        accelImg = UiKit.Img(canvas, "Accelerator", UiKit.DashSprite("pedal_gas"), Color.white, new Vector2(1f, 0f), new Vector2(-150f, 230f), new Vector2(150f, 300f));
        accelImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        accel = accelImg.gameObject.AddComponent<PedalControl>(); accel.minPress = 0.35f;
        accel.downImage = PressedPose(accelImg, "pedal_gas_down");
        brakeImg = UiKit.Img(canvas, "Brake", UiKit.DashSprite("pedal_brake"), Color.white, new Vector2(1f, 0f), new Vector2(-345f, 175f), new Vector2(200f, 190f));
        brakeImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        brake = brakeImg.gameObject.AddComponent<PedalControl>(); brake.minPress = 0.25f;
        brake.downImage = PressedPose(brakeImg, "pedal_brake_down");

        // The canvas is always 1080 units tall (it matches the screen height), 2340 wide on a 19.5:9 phone, 1920 on 16:9.
        // ---- horn and door: metal push buttons (DashControls places them)
        var horn = UiKit.RoundIcon(canvas, "Horn", Ic.Horn, new Vector2(1f, 0f), new Vector2(-520f, 560f), 110f);
        Metal(horn);
        var hornHold = horn.image.gameObject.AddComponent<HoldButton>();
        hornHold.onDown = () => { input.touchHorn = true; Paint(horn, true); };
        hornHold.onUp = () => { input.touchHorn = false; Paint(horn, false); };
        doorBtn = UiKit.RoundIcon(canvas, "Door", Ic.Door, new Vector2(1f, 0f), new Vector2(-345f, 360f), 100f, input.PressDoor);
        Metal(doorBtn);

        // ---- gearbox and spring-brake lever, half-way up on the right
        BuildLever();
        BuildGearKnob();

        // ---- the instrument cluster and the switch console (bottom centre); indicators above the steering wheel
        BuildCluster();
        leftBtn = UiKit.RoundIcon(canvas, "IndLeft", Ic.ArrowLeft, new Vector2(0f, 0f), new Vector2(95f, 545f), 100f, input.PressLeft);
        rightBtn = UiKit.RoundIcon(canvas, "IndRight", Ic.ArrowRight, new Vector2(0f, 0f), new Vector2(445f, 545f), 100f, input.PressRight);
        Metal(leftBtn); Metal(rightBtn);
        camBtn = UiKit.RoundIcon(canvas, "Camera", Ic.Camera, new Vector2(1f, 1f), new Vector2(-180f, -60f), 92f, ToggleCameraMenu);
        foreach (var b in new[] { leftBtn, rightBtn, camBtn, doorBtn, horn })
            b.image.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        // the symbols printed on real dashboards (ISO 2575 style), not generic app glyphs
        UiKit.UseIcon(leftBtn, "indicator_left"); UiKit.UseIcon(rightBtn, "indicator_right");
        UiKit.UseIcon(horn, "horn", 0.56f); UiKit.UseIcon(doorBtn, "door", 0.56f);

        // ---- mirror insets, shown in the driver's view (the glass itself is outside the side windows)
        mirrors = bus.GetComponent<BusMirrors>();
        wipers = bus.GetComponent<BusWipers>();
        // top centre, either side of the middle, where the driver's view shows sky: clear of the trip card, the stop panel
        // and the minimap (the mirrors flip the picture left-right, as a real mirror does)
        mirrorL = MirrorInset("MirrorL", new Vector2(0.5f, 1f), new Vector2(-300f, -105f));
        mirrorR = MirrorInset("MirrorR", new Vector2(0.5f, 1f), new Vector2(300f, -105f));

        BuildCameraMenu();
        // the truck-sim layout: places the pieces on the right and at the top, adds the speed limiter
        var dc = gameObject.AddComponent<DashControls>(); dc.canvas = canvas; dc.bus = bus;
        hud = FindAnyObjectByType<StopHud>();
        bus.Notice += OnNotice;
    }

    void OnDestroy() { if (bus != null) bus.Notice -= OnNotice; }

    void OnNotice(string msg)
    {
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        if (hud != null) hud.Toast(msg, Ic.Warning, UiKit.Selected);
    }

    // ------------------------------------------------------------------ gear knob, spring-brake lever, mirrors

    void BuildGearKnob()
    {
        // a real gearbox: leather boot, chrome rim, machined slots (tools/make_icons.py). Drag the knob through the gate or
        // tap a slot; the gear letters are lamps, the selected one lit
        var gate = UiKit.Img(canvas, "GearGate", UiKit.IconSprite("gear_gate_manual"), Color.white, new Vector2(1f, 0f), new Vector2(-175f, 585f), new Vector2(220f, 220f));
        gate.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        gateImg = gate;
        string[] top = { "R", "1", "3", "5" }, bottom = { "", "2", "4", "6" };
        for (int k = 0; k < 4; k++)
        {
            float fx = GearKnobUI.SlotFraction(true, k, 0f).x;
            manualLabels.Add((GateLabel(gate.transform, top[k], new Vector2(fx, 0.895f), 28), k == 0 ? -1 : 2 * k - 1));
            if (bottom[k] != "") manualLabels.Add((GateLabel(gate.transform, bottom[k], new Vector2(fx, 0.105f), 28), 2 * k));
            autoLabels.Add((GateLabel(gate.transform, "PRND"[k].ToString(), new Vector2(0.8f, GearKnobUI.SlotFraction(false, 0f, k).y), 30), k));
        }
        neutralLabel = GateLabel(gate.transform, "N", new Vector2(GearKnobUI.SlotFraction(true, 0f, 0f).x, 0.38f), 20);
        knobUI = gate.gameObject.AddComponent<GearKnobUI>();
        knobUI.bus = bus;
        // a soft glow under the knob: amber = change up, red = the engine is labouring (manual)
        knobGlow = UiKit.Img(gate.transform, "KnobGlow", UiKit.Soft, Color.clear, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100f, 100f));
        knobGlow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        knobGlow.raycastTarget = false;
        knobImg = UiKit.Img(gate.transform, "Knob", UiKit.IconSprite("gear_knob"), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 60f));
        knobImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        knobImg.raycastTarget = false;
        knobUI.knob = knobImg.rectTransform;
    }

    Text GateLabel(Transform parent, string text, Vector2 frac, int size)
    {
        var t = UiKit.Label(parent, text, size, TextAnchor.MiddleCenter, LabelIdle, -1f, true);
        var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = frac; rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(44f, 34f); rt.anchoredPosition = Vector2.zero;
        t.raycastTarget = false;
        return t;
    }

    void BuildLever()
    {
        // the spring-brake valve: a red T-handle in a slotted plate (RUN at the top, PARK at the bottom); pull it down to park
        var slot = UiKit.Img(canvas, "Handbrake", UiKit.DashSprite("lever_plate"), Color.white, new Vector2(1f, 0f), new Vector2(-340f, 575f), new Vector2(84f, 200f));
        slot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        lever = slot.gameObject.AddComponent<HandbrakeLeverUI>();
        lever.input = input;
        leverHandle = UiKit.Img(slot.transform, "Handle", UiKit.DashSprite("lever_knob"), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(76f, 62f));
        leverHandle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        leverHandle.raycastTarget = false;
        lever.handle = leverHandle.rectTransform;
        var cap = UiKit.Label(slot.transform, "SPRING\nBRAKE", 16, TextAnchor.UpperCenter, UiKit.Muted, -1f, true);
        cap.raycastTarget = false;
        UiKit.Fit(cap, 0f, -46f);
    }

    RawImage MirrorInset(string name, Vector2 anchor, Vector2 pos)
    {
        var frame = UiKit.Img(canvas, name, UiKit.Rounded, new Color(0.05f, 0.05f, 0.06f, 0.95f), anchor, pos, new Vector2(240f, 140f));
        frame.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        frame.raycastTarget = false;
        var raw = new GameObject("View", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        raw.transform.SetParent(frame.transform, false);
        UiKit.Place(raw.rectTransform, 0.04f, 0.06f, 0.96f, 0.94f);
        raw.raycastTarget = false;
        raw.uvRect = new Rect(1f, 0.22f, -1f, 0.56f);               // mirrored, the middle band of the tall mirror picture
        frame.gameObject.SetActive(false);
        return raw;
    }

    void RefreshMirrors()
    {
        bool show = cameraRig != null && cameraRig.Current == CameraRig.Mode.Driver && mirrors != null && mirrors.Active;
        if (mirrorL.transform.parent.gameObject.activeSelf != show) { mirrorL.transform.parent.gameObject.SetActive(show); mirrorR.transform.parent.gameObject.SetActive(show); }
        if (!show) return;
        mirrorL.texture = mirrors.Left; mirrorR.texture = mirrors.Right;
        // the insets sit either side of the middle, but never over the trip card (left, up to 680 units from the edge) nor
        // the door and tow buttons (right, from 700 units in): on a 16:9 screen they close up towards the middle
        float half = canvas.rect.width * 0.5f;
        float left = Mathf.Max(-300f, -half + 680f + 14f + 120f), right = Mathf.Min(300f, half - 700f - 14f - 120f);
        if (right - left < 254f) { float mid = (left + right) * 0.5f; left = mid - 127f; right = mid + 127f; }
        ((RectTransform)mirrorL.transform.parent).anchoredPosition = new Vector2(left, -105f);
        ((RectTransform)mirrorR.transform.parent).anchoredPosition = new Vector2(right, -105f);
    }

    // ------------------------------------------------------------------ camera menu

    void BuildCameraMenu()
    {
        const int cols = 3;
        const float w = 150f, h = 104f, gap = 10f;
        int rows = Mathf.CeilToInt(CameraRig.ModeCount / (float)cols);
        var size = new Vector2(cols * w + (cols + 1) * gap, rows * h + (rows + 1) * gap);
        var panel = UiKit.Img(canvas, "CameraMenu", UiKit.Rounded, new Color(0.03f, 0.04f, 0.06f, 0.88f), new Vector2(1f, 1f), new Vector2(-24f, -116f), size);
        cameraMenu = panel.rectTransform;
        for (int i = 0; i < CameraRig.ModeCount; i++)
        {
            var mode = (CameraRig.Mode)i;
            int r = i / cols, c = i % cols;
            var chip = UiKit.MakeButton(cameraMenu, "", 22, UiKit.Button, () => { if (cameraRig != null) cameraRig.SetMode(mode); CloseCameraMenu(); });
            var rt = (RectTransform)chip.button.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(gap + c * (w + gap), -gap - r * (h + gap));
            chip.icon = UiKit.Icon(chip.button.transform, CameraRig.IconFor(mode), 42);
            UiKit.Place(chip.icon.rectTransform, 0f, 0.36f, 1f, 0.96f);
            chip.text.text = CameraRig.ShortName(mode);
            UiKit.Place(chip.text.rectTransform, 0.04f, 0.04f, 0.96f, 0.38f);
            camChips.Add((chip, mode));
        }
        // its own sorting layer above the trip card, the duty / story cards and the toasts, so nothing covers the choices
        var sub = cameraMenu.gameObject.AddComponent<Canvas>();
        sub.overrideSorting = true; sub.sortingOrder = 18;
        cameraMenu.gameObject.AddComponent<GraphicRaycaster>();
        cameraMenu.gameObject.SetActive(false);
    }

    void ToggleCameraMenu()
    {
        if (cameraMenu.gameObject.activeSelf) { CloseCameraMenu(); return; }
        cameraMenu.gameObject.SetActive(true);
        var sub = cameraMenu.GetComponent<Canvas>();
        if (sub != null) { sub.overrideSorting = true; sub.sortingOrder = 18; }
        cameraMenuTimer = 6f;
        foreach (var (btn, mode) in camChips) btn.Paint(cameraRig != null && cameraRig.Current == mode ? UiKit.Selected : UiKit.Button);
        StartCoroutine(UiKit.SlideIn(cameraMenu, new Vector2(0f, 30f), 0.2f));
    }

    void CloseCameraMenu() { if (cameraMenu != null) cameraMenu.gameObject.SetActive(false); }

    // ------------------------------------------------------------------ steering (rebuilt if the setting changes)

    void BuildSteering()
    {
        if (steerRoot != null) Destroy(steerRoot.gameObject);
        builtSteering = GameSettings.Steering;
        steerRoot = UiKit.Area(canvas, "Steering", 0f, 0f, 0f, 0f);
        wheel = null; steerLeft = steerRight = null;

        if (builtSteering == 0)
        {
            // a leather wheel with three spokes and a horn pad; its shadow stays put while the wheel turns
            // (460 px: a little bigger than the first 420, easier to grip; its top stays under the indicator buttons)
            var shadow = UiKit.Img(steerRoot, "WheelShadow", UiKit.DashSprite("steering_shadow"), Color.white, new Vector2(0f, 0f), new Vector2(282f, 256f), new Vector2(460f, 460f));
            shadow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            shadow.raycastTarget = false;
            var img = UiKit.Img(steerRoot, "SteeringWheel", UiKit.DashSprite("steering_wheel"), Color.white, new Vector2(0f, 0f), new Vector2(282f, 256f), new Vector2(460f, 460f));
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            wheel = img.gameObject.AddComponent<SteeringWheelUI>();
        }
        else if (builtSteering == 1)
        {
            steerLeft = ArrowPad(Ic.Left, new Vector2(150f, 175f));
            steerRight = ArrowPad(Ic.Right, new Vector2(370f, 175f));
        }
        else
        {
            var hint = UiKit.Img(steerRoot, "TiltHint", UiKit.Rounded, UiKit.HudGlass, new Vector2(0f, 0f), new Vector2(40f, 60f), new Vector2(360f, 110f));
            hint.rectTransform.pivot = new Vector2(0f, 0f);
            var icon = UiKit.Icon(hint.transform, Ic.Tilt, 52); UiKit.Place(icon.rectTransform, 0.02f, 0f, 0.25f, 1f);
            var t = UiKit.Label(hint.transform, "TILT TO STEER\nTAP TO CENTRE", 26, TextAnchor.MiddleLeft, Color.white, -1f, true);
            UiKit.Place(t.rectTransform, 0.27f, 0f, 1f, 1f);
            var b = hint.gameObject.AddComponent<Button>(); b.onClick.AddListener(CalibrateTilt);
            CalibrateTilt();
        }
    }

    HoldButton ArrowPad(string glyph, Vector2 pos)
    {
        var img = UiKit.Img(steerRoot, "Arrow", UiKit.Rounded, new Color(1f, 1f, 1f, 0.14f), new Vector2(0f, 0f), pos, new Vector2(190f, 190f));
        img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        UiKit.Fit(UiKit.Icon(img.transform, glyph, 110));
        var h = img.gameObject.AddComponent<HoldButton>(); h.releaseOnExit = false;
        return h;
    }

    // ------------------------------------------------------------------ tilt steering
    //
    // Held in landscape, the phone is turned like a steering wheel: about the axis through the screen. The angle of gravity
    // in the screen's plane (accelerometer x, y) measures that turn; it grows as the phone turns clockwise (steer right)
    // whether the readings come in the device's own axes or the screen's, and in either landscape. Reading only the x
    // component (as before) measured the wrong axis in landscape: x carries almost all of gravity there, so the bus barely
    // steered and pitching the phone forward steered it instead.
    //   neutral    taken at the start, on a tap of the hint, and again when the screen flips to the other landscape
    //   response   2.5 degree dead zone, full lock at 32 degrees, a gentle curve near the centre, smoothed (~70 ms)
    //   flat       a phone lying (nearly) flat has no usable angle: the steering holds and eases back to centre

    const float TiltDead = 2.5f, TiltFull = 32f;

    static bool TiltAngle(out float degrees)
    {
        degrees = 0f;
#if ENABLE_LEGACY_INPUT_MANAGER
        var a = Input.acceleration;
        if (a.x * a.x + a.y * a.y < 0.09f) return false;          // flat on a table: no angle in the screen's plane
        degrees = Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg;
        return true;
#else
        return false;
#endif
    }

    void CalibrateTilt()
    {
        tiltOrientation = Screen.orientation;
        tiltCalibrated = TiltAngle(out tiltNeutral);
        tiltSteer = 0f;
    }

    float TiltSteer(float dt)
    {
        if (Screen.orientation != tiltOrientation || !tiltCalibrated) CalibrateTilt();
        float target = 0f;
        if (tiltCalibrated && TiltAngle(out float now))
        {
            float d = Mathf.DeltaAngle(tiltNeutral, now);
            float mag = Mathf.Clamp01((Mathf.Abs(d) - TiltDead) / (TiltFull - TiltDead));
            target = Mathf.Sign(d) * (0.35f * mag + 0.65f * mag * mag);  // fine control near the centre, full lock at 32 deg
        }
        tiltSteer = Mathf.Lerp(tiltSteer, target, 1f - Mathf.Exp(-dt / 0.07f));
        return Mathf.Clamp(tiltSteer, -1f, 1f);
    }

    // ------------------------------------------------------------------ the instrument cluster

    void BuildCluster()
    {
        var bottom = new Vector2(0.5f, 0f);
        // the console between the dials: textured plastic holding the small gauges, the display and the switches
        var plate = UiKit.Img(canvas, "Console", UiKit.DashSprite("console"), Color.white, bottom, Vector2.zero, new Vector2(380f, 312f));
        plate.rectTransform.pivot = new Vector2(0.5f, 0f);
        plate.raycastTarget = false;

        // speedometer (left) and tachometer (right): chrome bezels, white ticks on black, orange needles
        var speedo = Dial("Speedometer", "gauge_speed", new Vector2(-322f, 8f), 270f, out needle);
        speedText = WindowText(speedo.transform, "0");
        var tacho = Dial("Tachometer", "gauge_rpm", new Vector2(322f, 8f), 270f, out tachNeedle);
        gearText = WindowText(tacho.transform, "D1");
        // fuel and air pressure
        var fuelDial = Dial("FuelGauge", "gauge_fuel", new Vector2(-72f, 208f), 100f, out fuelNeedle, true);
        var airDial = Dial("AirGauge", "gauge_air", new Vector2(72f, 208f), 100f, out airNeedle, true);
        // in the driver's view the cab's own instruments (Cockpit) show these: the flat dials and their console step aside
        cabHides = new[] { plate.gameObject, speedo.gameObject, tacho.gameObject, fuelDial.gameObject, airDial.gameObject };

        // the multi-information display: tell-tale lamps across the top, bus condition and the clock, a status line
        var lcd = UiKit.Img(canvas, "Display", UiKit.DashSprite("lcd"), Color.white, bottom, new Vector2(0f, 104f), new Vector2(300f, 100f));
        lcd.rectTransform.pivot = new Vector2(0.5f, 0f);
        lcd.raycastTarget = false;
        var lt = lcd.transform;
        lampLeft = PictureLamp(lt, "indicator_left", -112f, Green);
        lampLights = PictureLamp(lt, "lowbeam", -74f, Green);
        lampHigh = PictureLamp(lt, "highbeam", -37f, Blue);
        lampPark = PictureLamp(lt, "parkbrake", 0f, UiKit.Red);
        absLamp = TextLamp(lt, "ABS", 37f, new Color(1f, 0.65f, 0.1f));
        engineLamp = GlyphLamp(lt, Ic.Wrench, 74f, new Color(1f, 0.65f, 0.1f));
        lampRight = PictureLamp(lt, "indicator_right", 112f, Green);
        // the speed limit where the bus is (TrafficRules: by road, and by lane on the expressway), as the cluster's
        // traffic-sign roundel at the left of the display
        limitRing = UiKit.Img(lt, "LimitSign", UiKit.Circle, new Color(0.82f, 0.08f, 0.09f), new Vector2(0.5f, 0.5f), new Vector2(-121f, -4f), new Vector2(42f, 42f));
        limitRing.raycastTarget = false;
        var limitFace = UiKit.Img(limitRing.transform, "Face", UiKit.Circle, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(32f, 32f));
        limitFace.raycastTarget = false;
        limitText = UiKit.Label(limitFace.transform, "80", 17, TextAnchor.MiddleCenter, new Color(0.05f, 0.05f, 0.05f), -1f, true);
        limitText.rectTransform.anchorMin = Vector2.zero; limitText.rectTransform.anchorMax = Vector2.one; limitText.rectTransform.sizeDelta = Vector2.zero;
        limitText.raycastTarget = false;
        midInfo = LcdText(lt, "BUS 100%", 22, TextAnchor.MiddleLeft, new Vector2(-34f, -2f), new Vector2(116f, 30f));
        midClock = LcdText(lt, "07:30", 24, TextAnchor.MiddleRight, new Vector2(80f, -2f), new Vector2(110f, 30f));
        midStatus = LcdText(lt, "", 17, TextAnchor.MiddleCenter, new Vector2(0f, -30f), new Vector2(260f, 22f));

        // rocker switches: headlights, high beam, hazard, wipers, each with a lamp in its window and a name under it
        lightsBtn = RockerSwitch("Lights", "lowbeam", "HEAD", -105f, () => { if (lights != null) lights.Toggle(); });
        highBtn = RockerSwitch("HighBeam", "highbeam", "HIGH", -35f, input.PressHighBeam);
        hazardBtn = RockerSwitch("Hazard", "hazard", "HAZARD", 35f, input.PressHazard);
        wiperBtn = RockerSwitch("Wipers", "wiper", "WIPER", 105f, input.PressWipers);
        wiperText = wiperBtn.image.transform.Find("Name").GetComponent<Text>();
    }

    /// <summary>The pedal's pushed-down picture over it, invisible until pressed (PedalControl fades it in).</summary>
    static Image PressedPose(Image pedal, string sprite)
    {
        var down = UiKit.Img(pedal.transform, "Pressed", UiKit.DashSprite(sprite), new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, pedal.rectTransform.sizeDelta);
        down.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        down.raycastTarget = false;
        return down;
    }

    Image Dial(string name, string face, Vector2 pos, float size, out RectTransform needleRt, bool small = false)
    {
        var dial = UiKit.Img(canvas, name, UiKit.DashSprite(face), Color.white, new Vector2(0.5f, 0f), pos, new Vector2(size, size));
        dial.rectTransform.pivot = new Vector2(0.5f, 0f);
        dial.raycastTarget = false;
        // the needle's picture: tip at the top, pivot on its tail (tools/make_dash.py: 420 + 90 px, 190 + 50 px)
        var n = UiKit.Img(dial.transform, "Needle", UiKit.DashSprite(small ? "needle_small" : "needle"), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero,
            small ? new Vector2(11f, 0.42f * size) : new Vector2(16f, 0.472f * size));
        needleRt = n.rectTransform; needleRt.pivot = new Vector2(0.5f, small ? 50f / 240f : 90f / 510f);
        n.raycastTarget = false;
        var cap = UiKit.Img(dial.transform, "Cap", UiKit.DashSprite("gauge_cap"), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (small ? 16f : 36f));
        cap.rectTransform.pivot = new Vector2(0.5f, 0.5f); cap.raycastTarget = false;
        if (!small)
        {
            var glass = UiKit.Img(dial.transform, "Glass", UiKit.DashSprite("gauge_glass"), Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size);
            glass.rectTransform.pivot = new Vector2(0.5f, 0.5f); glass.raycastTarget = false;
        }
        return dial;
    }

    /// <summary>The digits in the small display window at the bottom of a big dial.</summary>
    static Text WindowText(Transform dial, string text)
    {
        var t = UiKit.Label(dial, text, 26, TextAnchor.MiddleCenter, Lcd, -1f, true);
        var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(62f, 30f); rt.anchoredPosition = new Vector2(0f, -62f);
        t.raycastTarget = false;
        return t;
    }

    static Text LcdText(Transform lcd, string text, int size, TextAnchor align, Vector2 pos, Vector2 box)
    {
        var t = UiKit.Label(lcd, text, size, align, Lcd, -1f, true);
        var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = box; rt.anchoredPosition = pos;
        t.raycastTarget = false;
        return t;
    }

    static Graphic PictureLamp(Transform lcd, string icon, float x, Color c)
    {
        var img = UiKit.Img(lcd, "Lamp_" + icon, UiKit.IconSprite(icon), c, new Vector2(0.5f, 0.5f), new Vector2(x, 29f), new Vector2(24f, 24f));
        img.rectTransform.pivot = new Vector2(0.5f, 0.5f); img.preserveAspect = true; img.raycastTarget = false;
        return img;
    }

    static Graphic TextLamp(Transform lcd, string text, float x, Color c)
    {
        var t = LcdText(lcd, text, 17, TextAnchor.MiddleCenter, new Vector2(x, 29f), new Vector2(36f, 22f));
        t.color = c;
        return t;
    }

    static Graphic GlyphLamp(Transform lcd, string glyph, float x, Color c)
    {
        var t = UiKit.Icon(lcd, glyph, 22, c);
        var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(26f, 26f); rt.anchoredPosition = new Vector2(x, 29f);
        t.raycastTarget = false;
        return t;
    }

    static void SetLamp(Graphic lamp, bool lit)
    {
        var c = lamp.color; c.a = lit ? 1f : 0.13f; lamp.color = c;
    }

    // ------------------------------------------------------------------ switchgear

    /// <summary>A rocker switch on the console: the ISO symbol on the paddle, a lamp in its window, the name under it.</summary>
    UiKit.Btn RockerSwitch(string name, string icon, string label, float x, UnityEngine.Events.UnityAction onClick)
    {
        var b = UiKit.RoundIcon(canvas, name, Ic.Lights, new Vector2(0.5f, 0f), new Vector2(x, 20f), 58f, onClick);
        b.image.sprite = UiKit.DashSprite("rocker_off"); b.image.type = Image.Type.Simple; b.image.color = Color.white;
        var rt = b.image.rectTransform; rt.pivot = new Vector2(0.5f, 0f); rt.sizeDelta = new Vector2(58f, 80f);
        var icon2 = UiKit.UseIcon(b, icon, 0.52f);
        if (icon2 != null) icon2.rectTransform.anchoredPosition = new Vector2(0f, -4f);
        var win = UiKit.Img(b.image.transform, "Window", UiKit.Rounded, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -13f), new Vector2(22f, 5f));
        win.rectTransform.pivot = new Vector2(0.5f, 0.5f); win.raycastTarget = false;
        rockerWindow[b.image] = win;
        var t = UiKit.Label(b.image.transform, label, 14, TextAnchor.MiddleCenter, UiKit.Muted, -1f, true);
        t.name = "Name"; t.raycastTarget = false;
        var trt = t.rectTransform; trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0f); trt.pivot = new Vector2(0.5f, 0.5f);
        trt.sizeDelta = new Vector2(70f, 16f); trt.anchoredPosition = new Vector2(0f, -9f);
        return b;
    }

    /// <summary>A metal push button: chrome ring and a black cap; when on, an amber ring lights up.</summary>
    static void Metal(UiKit.Btn b)
    {
        b.image.sprite = UiKit.DashSprite("button"); b.image.type = Image.Type.Simple; b.image.color = Color.white;
        b.normal = Color.white;
    }

    /// <summary>Shows a switch or button on or off: rockers tilt and light their window, push buttons light their ring.</summary>
    void Paint(UiKit.Btn b, bool active, Color? lit = null)
    {
        var c = lit ?? UiKit.Selected;
        if (rockerWindow.TryGetValue(b.image, out var win))
        {
            b.image.sprite = UiKit.DashSprite(active ? "rocker_on" : "rocker_off");
            win.color = active ? c : new Color(0f, 0f, 0f, 0f);
        }
        else b.image.sprite = UiKit.DashSprite(active ? "button_lit" : "button");
        b.image.color = Color.white;
        b.icon.color = active ? c : Color.white;
    }

    // ------------------------------------------------------------------ per frame

    void Update()
    {
        if (canvas == null || bus == null) return;
        if (builtSteering != GameSettings.Steering) BuildSteering();

        // steering
        float steer = 0f;
        if (wheel != null) steer = wheel.Value;
        else if (steerLeft != null)
        {
            float target = (steerRight.Held ? 1f : 0f) - (steerLeft.Held ? 1f : 0f);
            arrowSteer = Mathf.MoveTowards(arrowSteer, target, (target == 0f ? 4f : 2.2f) * Time.deltaTime);
            steer = arrowSteer;
        }
        else
        {
            steer = TiltSteer(Time.deltaTime);
        }
        input.touchSteer = steer;
        input.touchThrottle = accel.Value;
        input.touchBrake = brake.Value;
        if (cameraRig != null) cameraRig.SuppressLook = (wheel != null && wheel.Held) || (knobUI != null && knobUI.Held);

        // the cab drawn in the driver's view: its own dials instead of the flat ones, the touch wheel see-through over it
        if (cabHides != null && cabHides[0].activeSelf == Cockpit.Showing)
        {
            foreach (var g in cabHides) if (g != null) g.SetActive(!Cockpit.Showing);
            if (wheel != null)
                foreach (var img in wheel.transform.parent.GetComponentsInChildren<Image>(true))
                    if (img.name == "SteeringWheel" || img.name == "WheelShadow") img.color = new Color(1f, 1f, 1f, Cockpit.Showing ? 0.14f : 1f);
        }

        // the dials
        float kmh = bus.SpeedKmh;
        needle.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(120f, -120f, Mathf.Clamp01(kmh / 120f)));
        tachNeedle.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(120f, -120f, Mathf.Clamp01(bus.Rpm / 3000f)));
        fuelNeedle.localEulerAngles = new Vector3(0f, 0f, 50f - 100f * Mathf.Clamp01(FuelSystem.Fraction));
        // the air tank: the bus's own (BusController.AirBar), low air warned
        airBar = bus.AirBar;
        airNeedle.localEulerAngles = new Vector3(0f, 0f, 50f - 100f * Mathf.Clamp01(airBar / 10f));
        if (bus.LowAir && !lowAirWarned && hud != null) { hud.Toast("LOW AIR PRESSURE - EASE OFF THE BRAKES", Ic.Warning, UiKit.Selected); lowAirWarned = true; }
        if (!bus.LowAir) lowAirWarned = false;
        int speed = Mathf.RoundToInt(kmh);
        if (speed != lastSpeed) { speedText.text = speed.ToString(); lastSpeed = speed; }
        int gear = bus.Gear * 10 + bus.AutoLever;
        if (gear != lastGear)
        {
            gearText.text = bus.GearLabel;
            gearText.color = bus.Reverse ? UiKit.Red : bus.Neutral ? Color.white : Lcd;
            lastGear = gear;
        }
        // the display: bus condition, the clock, warnings
        midInfo.text = $"BUS {bus.condition:0}%";
        if (TrafficRules.Limit != lastLimit) { lastLimit = TrafficRules.Limit; limitText.text = lastLimit.ToString(); limitText.fontSize = lastLimit >= 100 ? 14 : 17; }
        limitRing.color = TrafficRules.OverLimit && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.4f ? new Color(1f, 0.55f, 0.1f) : new Color(0.82f, 0.08f, 0.09f);
        int minute = GameClock.Instance != null ? Mathf.FloorToInt(GameClock.Instance.MinutesOfDay) : 0;
        if (minute != lastMinute) { lastMinute = minute; midClock.text = $"{minute / 60 % 24:00}:{minute % 60:00}"; }
        midStatus.text = FuelSystem.Fraction < 0.12f ? "LOW DIESEL - REFUEL" : airBar < 5.5f ? "LOW AIR PRESSURE" : SpeedLimiter.On ? $"LIMITER {SpeedLimiter.Kmh} km/h" : "";
        midStatus.color = FuelSystem.Fraction < 0.12f || airBar < 5.5f ? UiKit.Red : Lcd;
        RefreshMirrors();
        if (wipers != null) wiperText.text = BusWipers.Label(wipers.Current);
        int mode = bus.Manual ? 1 : 0;
        if (mode != gateMode)
        {
            gateMode = mode;
            gateImg.sprite = UiKit.IconSprite(bus.Manual ? "gear_gate_manual" : "gear_gate_auto");
            foreach (var (t, _) in manualLabels) t.gameObject.SetActive(bus.Manual);
            foreach (var (t, _) in autoLabels) t.gameObject.SetActive(!bus.Manual);
            neutralLabel.gameObject.SetActive(bus.Manual);
        }
        // the selected gear's letter is lit (reverse in red)
        if (bus.Manual)
        {
            int sel = bus.Gear;
            foreach (var (t, g) in manualLabels) t.color = g == sel ? (g < 0 ? UiKit.Red : UiKit.Selected) : g < 0 ? ReverseIdle : LabelIdle;
            neutralLabel.color = sel == 0 ? UiKit.Selected : LabelDim;
        }
        else
        {
            int sel = "PRND".IndexOf(bus.AutoLever);
            foreach (var (t, k) in autoLabels) t.color = k == sel ? (k == 1 ? UiKit.Red : UiKit.Selected) : LabelIdle;
        }

        // the manual shift hints
        if (bus.Manual)
        {
            // the knob tells a manual driver when to change: amber pulse = change up, red = change down (labouring)
            bool pulse = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            knobGlow.color = bus.ShiftUpHint && pulse ? UiKit.Selected : bus.Lugging && pulse && input.Throttle > 0.3f ? UiKit.Red : Color.clear;
        }
        else knobGlow.color = Color.clear;
        knobGlow.rectTransform.anchoredPosition = knobImg.rectTransform.anchoredPosition;
        knobGlow.rectTransform.sizeDelta = knobImg.rectTransform.sizeDelta * 1.8f;
        SetLamp(absLamp, bus.AbsActive);
        SetLamp(lampPark, bus.Handbrake01 > 0.3f);
        SetLamp(lampHigh, lights != null && lights.HighBeam);
        Paint(highBtn, lights != null && lights.HighBeam, Blue);
        Paint(wiperBtn, wipers != null && wipers.Current != BusWipers.Mode.Off);

        // camera menu closes by itself
        if (cameraMenu.gameObject.activeSelf && (cameraMenuTimer -= Time.deltaTime) <= 0f) CloseCameraMenu();

        // worn engine: the service lamp (amber, red and flashing when badly damaged)
        bool worn = bus.condition < 50f;
        engineLamp.color = bus.condition < 25f ? UiKit.Red : new Color(1f, 0.65f, 0.1f);
        SetLamp(engineLamp, worn && (bus.condition >= 25f || Mathf.Repeat(Time.time * 2f, 1f) < 0.5f));

        // lamps and button states
        var st = indicators != null ? indicators.Current : BusIndicators.State.Off;
        bool blink = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;
        SetLamp(lampLeft, blink && (st == BusIndicators.State.Left || st == BusIndicators.State.Hazard));
        SetLamp(lampRight, blink && (st == BusIndicators.State.Right || st == BusIndicators.State.Hazard));
        bool lightsOn = lights != null && lights.On;
        SetLamp(lampLights, lightsOn);
        Paint(leftBtn, st == BusIndicators.State.Left, Green);
        Paint(rightBtn, st == BusIndicators.State.Right, Green);
        Paint(hazardBtn, st == BusIndicators.State.Hazard && blink, UiKit.Red);
        Paint(lightsBtn, lightsOn, Green);

        // at a stop with the door shut: the door button pulses until you open it
        bool doorOpen = doors != null && doors.IsOpen;
        var stop = BusStop.Occupied;
        bool prompt = !doorOpen && stop != null && !BusStop.IsServed(stop.stopId) && kmh < 2f;
        if (prompt)
        {
            Paint(doorBtn, Mathf.Repeat(Time.time * 2f, 1f) < 0.5f);
            doorBtn.image.rectTransform.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(Time.time * 12f));
        }
        else
        {
            Paint(doorBtn, doorOpen);
            doorBtn.image.rectTransform.localScale = Vector3.one;
        }
    }
}
