"""Applies the garage / camera / minimap / live-time changes to Assets. Run from the project root after a build finishes."""
import shutil, os

def edit(p, a, b):
    s = open(p, encoding='utf-8').read()
    assert a in s, (p, a[:80])
    open(p, 'w', encoding='utf-8').write(s.replace(a, b, 1))

S = 'Assets/_Game/Scripts/'

# --- staged files
for rel in ['Bus/CameraRig.cs', 'UI/Minimap.cs', 'UI/MenuBackdrop.cs', 'UI/GarageUI.cs', 'UI/MainMenuUI.cs']:
    shutil.copyfile('Staging/Scripts/' + rel, S + rel)

# --- live time option
edit(S + 'Core/BusCatalog.cs', '''    public static readonly float[] StartHours = { 7.5f, 14f, 17.5f, 21f };
    public static readonly string[] TimeNames = { "Morning 07:30", "Afternoon 14:00", "Evening 17:30", "Night 21:00" };

    public static float StartHour => StartHours[Mathf.Clamp(TimeOfDay, 0, StartHours.Length - 1)];''',
'''    public const int Live = 4;              // TimeOfDay = Live: the game clock follows the phone's own clock
    public static readonly float[] StartHours = { 7.5f, 14f, 17.5f, 21f };
    public static readonly string[] TimeNames = { "Morning 07:30", "Afternoon 14:00", "Evening 17:30", "Night 21:00", "Live clock" };
    public static bool IsLive => TimeOfDay == Live;

    public static float StartHour
    {
        get
        {
            if (IsLive) { var n = System.DateTime.Now; return n.Hour + n.Minute / 60f + n.Second / 3600f; }
            return StartHours[Mathf.Clamp(TimeOfDay, 0, StartHours.Length - 1)];
        }
    }''')

edit(S + 'Core/GameClock.cs', '    public bool paused;', '''    public bool paused;
    [Tooltip("Follow the phone's real clock (day and night match the real world)")]
    public bool realTime;''')
edit(S + 'Core/GameClock.cs', '''    /// <summary>Jump forward (developer control for testing night driving).</summary>
    public void Skip(float minutes)
    {''', '''    /// <summary>"9:45 PM" style, for the HUD.</summary>
    public string TimeString12
    {
        get
        {
            int m = Mathf.FloorToInt(MinutesOfDay), h = m / 60, h12 = h % 12 == 0 ? 12 : h % 12;
            return $"{h12}:{m % 60:00} {(h < 12 ? "AM" : "PM")}";
        }
    }

    /// <summary>Jump forward (developer control for testing night driving). Not in live mode.</summary>
    public void Skip(float minutes)
    {
        if (realTime) return;''')
edit(S + 'Core/GameClock.cs', '''        if (paused) return;
        int prev = Mathf.FloorToInt(MinutesOfDay);
        MinutesOfDay += gameMinutesPerRealSecond * Time.deltaTime;''', '''        if (paused) return;
        int prev = Mathf.FloorToInt(MinutesOfDay);
        if (realTime)
        {
            var n = System.DateTime.Now;
            float now = n.Hour * 60f + n.Minute + n.Second / 60f;
            if (now < MinutesOfDay - 720f) Day++;
            MinutesOfDay = now;
        }
        else MinutesOfDay += gameMinutesPerRealSecond * Time.deltaTime;''')

# --- trip timing independent of the clock speed (1 real second = 1 timetable minute, as before)
G = S + 'Core/GameSession.cs'
edit(G, '        if (clock != null) clock.startHour = SessionConfig.StartHour;',
     '        if (clock != null) { clock.startHour = SessionConfig.StartHour; clock.realTime = SessionConfig.IsLive; }')
edit(G, '                startMinutes = clock != null ? clock.TotalMinutes : 0f;', '                startMinutes = Time.time;            // timetable minutes: 1 real second = 1 minute, also in live-clock mode')
edit(G, '        r.elapsed = (clock != null ? clock.TotalMinutes : 0f) - startMinutes;', '        r.elapsed = Time.time - startMinutes;')
edit(G, '        BuildPauseButton();', '        BuildPauseButton();\n        if (FindAnyObjectByType<Minimap>() == null) gameObject.AddComponent<Minimap>();')
T = S + 'Trips/TripManager.cs'
edit(T, '        float dwellStart = GameClock.Instance != null ? GameClock.Instance.TotalMinutes : 0f;', '        float dwellStart = Time.time;')
edit(T, '        if (GameClock.Instance != null) DwellMinutes += GameClock.Instance.TotalMinutes - dwellStart;', '        DwellMinutes += Time.time - dwellStart;')

# --- HUD: 12-hour clock with sun/moon, camera-mode toast
H = S + 'Stops/StopHud.cs'
edit(H, '    Text nextName, nextDist, paxText, moneyText, clockText;', '    Text nextName, nextDist, paxText, moneyText, clockText, clockIcon;\n    CameraRig rig;')
edit(H, '''        paxText = Stat(card.transform, Ic.People, 0.03f);
        moneyText = Stat(card.transform, Ic.Rupee, 0.36f);
        clockText = Stat(card.transform, Ic.Clock, 0.68f);''', '''        paxText = Stat(card.transform, Ic.People, 0.03f, out _);
        moneyText = Stat(card.transform, Ic.Rupee, 0.30f, out _);
        clockText = Stat(card.transform, Ic.Sun, 0.58f, out clockIcon);
        rig = FindAnyObjectByType<CameraRig>();
        if (rig != null) rig.ModeChanged += OnCamera;''')
edit(H, '''    Text Stat(Transform card, string glyph, float x)
    {
        var icon = UiKit.Icon(card, glyph, 28, UiKit.Muted);
        UiKit.Place(icon.rectTransform, x, 0.04f, x + 0.07f, 0.32f);
        var t = UiKit.Label(card, "", 28, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, x + 0.075f, 0.04f, x + 0.33f, 0.32f);
        return t;
    }''', '''    Text Stat(Transform card, string glyph, float x, out Text icon)
    {
        icon = UiKit.Icon(card, glyph, 28, UiKit.Muted);
        UiKit.Place(icon.rectTransform, x, 0.04f, x + 0.07f, 0.32f);
        var t = UiKit.Label(card, "", 28, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(t.rectTransform, x + 0.075f, 0.04f, x + 0.40f, 0.32f);
        return t;
    }

    void OnCamera(CameraRig.Mode m) => Toast(CameraRig.Name(m), Ic.Camera, Color.white);''')
edit(H, '    void OnDestroy() { BusStop.Served -= OnServed; TrafficManager.Crashed -= OnCrash; }',
     '    void OnDestroy() { BusStop.Served -= OnServed; TrafficManager.Crashed -= OnCrash; if (rig != null) rig.ModeChanged -= OnCamera; }')
edit(H, '        if (GameClock.Instance != null) Set(clockText, GameClock.Instance.TimeString);', '''        if (GameClock.Instance != null)
        {
            Set(clockText, GameClock.Instance.TimeString12 + (GameClock.Instance.realTime ? "  LIVE" : ""));
            Set(clockIcon, DayNight.IsNight ? Ic.Night : Ic.Sun);
        }''')

# --- drag on the empty screen to look around
edit(S + 'UI/BusUI.cs', '''        canvas = UiKit.NewCanvas("TouchUI", 0, transform);
''', '''        canvas = UiKit.NewCanvas("TouchUI", 0, transform);

        // drag anywhere that is not a control to look around (first child = behind every control)
        var look = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0f), "LookArea");
        look.gameObject.AddComponent<GarageUI.DragArea>().onDrag = d => { if (cameraRig != null) cameraRig.AddLook(d); };
''')
print('patch applied')
