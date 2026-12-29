using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The settings screen, 2027 style: a tab rail on the left (Display, Effects, Driving, Sound, Account) and, for the chosen tab,
/// one card per setting with a short explanation, a toggle switch for on / off settings and a segmented pill for choices.
/// Used by the main menu and the pause menu: Show(parent, onClose, allowReset).
/// </summary>
public static class SettingsPanel
{
    static readonly Color Back = new Color(0.02f, 0.03f, 0.05f, 0.94f), Rail = new Color(1f, 1f, 1f, 0.04f), CardBg = new Color(1f, 1f, 1f, 0.05f),
        Saffron = new Color(1f, 0.6f, 0.12f, 1f), Idle = new Color(1f, 1f, 1f, 0.09f);

    public static GameObject Show(Transform canvas, Action onClose, bool allowReset = false)
    {
        var root = UiKit.Fill(canvas, new Color(0f, 0f, 0f, 0.72f), "SettingsOverlay");
        var panel = UiKit.RoundedPanel(root.transform, Back, "Panel", 0.07f, 0.06f, 0.93f, 0.94f);
        // a saffron line along the top, the title, the close button
        UiKit.Paithani(panel.transform, 0.02f, 1f, 0.98f, 1f, 16f).rectTransform.anchoredPosition = new Vector2(0f, -6f);
        var title = UiKit.Label(panel.transform, "SETTINGS", 46, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(title.rectTransform, 0.03f, 0.88f, 0.7f, 0.98f);
        var close = UiKit.Img(panel.transform, "Close", UiKit.Circle, Idle, new Vector2(1f, 1f), new Vector2(-30f, -24f), new Vector2(72f, 72f));
        close.rectTransform.pivot = new Vector2(1f, 1f);
        UiKit.Fit(UiKit.Icon(close.transform, Ic.Close, 36, Color.white));
        close.gameObject.AddComponent<Button>().onClick.AddListener(() => { UnityEngine.Object.Destroy(root.gameObject); onClose?.Invoke(); });

        // the tab rail and the content area
        var rail = UiKit.Area(panel.transform, "Rail", 0.02f, 0.04f, 0.21f, 0.86f);
        rail.gameObject.AddComponent<Image>().color = Rail;
        var content = UiKit.Area(panel.transform, "Content", 0.23f, 0.04f, 0.98f, 0.86f);
        var tabs = new List<(string name, string icon, Action<Transform> build)>
        {
            ("DISPLAY", Ic.Eye, Display),
            ("EFFECTS", Ic.Lights, Effects),
            ("DRIVING", Ic.Bus, Driving),
            ("SOUND", Ic.Voice, Sound),
            ("ACCOUNT", Ic.Wallet, t => Account(t, allowReset)),
        };
        var tabImgs = new List<(Image bg, Text t, Text icon)>();
        Action<int> open = null;
        open = k =>
        {
            foreach (Transform c in content) UnityEngine.Object.Destroy(c.gameObject);
            var col = UiKit.VBox(content, "Cards", 12f, 6f, TextAnchor.UpperCenter);
            var rt = (RectTransform)col; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            tabs[k].build(col);
            for (int i = 0; i < tabImgs.Count; i++)
            {
                bool on = i == k;
                tabImgs[i].bg.color = on ? Saffron : new Color(0f, 0f, 0f, 0f);
                tabImgs[i].t.color = on ? UiKit.Dark : Color.white;
                tabImgs[i].icon.color = on ? UiKit.Dark : Saffron;
            }
        };
        for (int i = 0; i < tabs.Count; i++)
        {
            int k = i;
            var bg = UiKit.Img(rail, "Tab_" + tabs[i].name, UiKit.Rounded, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -20f - i * 96f), new Vector2(330f, 82f));
            bg.rectTransform.pivot = new Vector2(0.5f, 1f);
            var ic = UiKit.Icon(bg.transform, tabs[i].icon, 36, Saffron); UiKit.Place(ic.rectTransform, 0.04f, 0f, 0.26f, 1f);
            var t = UiKit.Label(bg.transform, tabs[i].name, 30, TextAnchor.MiddleLeft, Color.white, -1f, true); UiKit.Place(t.rectTransform, 0.3f, 0f, 1f, 1f);
            bg.gameObject.AddComponent<Button>().onClick.AddListener(() => open(k));
            tabImgs.Add((bg, t, ic));
        }
        open(0);
        return root.gameObject;
    }

    // ------------------------------------------------------------------ tabs

    static void Display(Transform c)
    {
        // the player's own settings, kept exactly as chosen (nothing lowers them behind the player's back)
        string last = PlayerPrefs.GetString("perf_last", "");
        Choice(c, "Graphics", last.Length > 0 ? $"Your last drive: {last}. Lower runs faster" : "High: soft shadows, glow, reflections, sun rays. Ultra: everything at full, for the fastest phones", GameSettings.PresetNames,
            () => (int)GameSettings.Graphics, i => { GameSettings.SetGraphics((GameSettings.Preset)i); GameSettings.Save(); });
        var fps = new List<int>();
        foreach (var f in GameSettings.FpsOptions) if (DisplayRate.Supports(f)) fps.Add(f);
        if (!fps.Contains(GameSettings.TargetFps)) fps.Add(GameSettings.TargetFps);
        fps.Sort();
        Choice(c, "Frame rate", $"Frames a second. This screen shows up to {DisplayRate.MaxHz:0}; higher uses more battery", fps.ConvertAll(f => f.ToString()).ToArray(),
            () => fps.IndexOf(GameSettings.TargetFps), i => { GameSettings.SetFps(fps[i]); GameSettings.Save(); });
        var res = GameSettings.ResolutionOptions;
        Choice(c, "Resolution", "How sharp the picture is drawn. Auto: the graphics setting's own", Array.ConvertAll(res, r => r == 0 ? "Auto" : r + "%"),
            () => Mathf.Max(0, Array.IndexOf(res, GameSettings.Resolution)), i => { GameSettings.SetResolution(res[i]); GameSettings.Save(); });
        Toggle(c, "Auto resolution", "Off: your settings stay exactly as set. On: only the resolution drops a little when the phone falls behind", () => GameSettings.AutoQuality,
            v => { GameSettings.AutoQuality = v; GameSettings.Save(); });
        Choice(c, "View width", "How much of the road the camera shows", GameSettings.ViewWidthNames, () => GameSettings.ViewWidth,
            i => { GameSettings.ViewWidth = i; GameSettings.Save(); });
        Toggle(c, "Live mirrors", "Real rear-view mirrors in the driver's view", () => GameSettings.Mirrors, v => { GameSettings.Mirrors = v; GameSettings.Save(); });
        Toggle(c, "Show FPS", "A small frame-rate readout at the top", () => GameSettings.ShowFps, v => { GameSettings.ShowFps = v; GameSettings.Save(); });
    }

    /// <summary>Every graphics effect on its own: Auto follows the Graphics choice on DISPLAY, Off and On are the player's.</summary>
    static void Effects(Transform c)
    {
        cardHeight = 68f;                                   // ten cards on the page
        c.GetComponent<VerticalLayoutGroup>().spacing = 8f;
        void Fx(GameSettings.Effect e, string title, string help) =>
            Choice(c, title, help, GameSettings.EffectChoices, () => GameSettings.Effects[(int)e], i => { GameSettings.SetEffect(e, i); GameSettings.Save(); });
        Fx(GameSettings.Effect.Reflections, "Reflections", "Wet roads and rivers mirror the lamps, vehicles and buildings");
        Fx(GameSettings.Effect.Fog, "Fog and sun rays", "Morning mist, god rays from a low sun, haze that glows towards it");
        Fx(GameSettings.Effect.Glow, "Glow", "Lamps, signs and the low sun glow");
        Fx(GameSettings.Effect.Shadows, "Soft shadows", "Off: shadows with hard edges, which run faster");
        Fx(GameSettings.Effect.Grading, "Colour grading", "The picture's colours follow the hour and the weather");
        Fx(GameSettings.Effect.Particles, "Particles", "Dust, tyre spray, exhaust smoke, sparks, leaves");
        Fx(GameSettings.Effect.Detail, "Ground and road detail", "Raised soil, stones, road studs, no two trees the same green");
        Fx(GameSettings.Effect.MotionBlur, "Motion blur", "The road rushes past in a blur at speed. Your bus stays sharp");
        Fx(GameSettings.Effect.Wind, "Wind", "Trees, crops and grass move in the wind, harder in a storm");
        Fx(GameSettings.Effect.DepthOfField, "Depth of field", "The far land goes soft, as in a film. The bus and the road stay sharp");
        cardHeight = 96f;
    }

    static float cardHeight = 96f;

    static void Driving(Transform c)
    {
        Choice(c, "Steering", "On-screen wheel, left / right arrows, or tilt the phone", new[] { "Wheel", "Arrows", "Tilt" },
            () => GameSettings.Steering, i => { GameSettings.Steering = i; GameSettings.Save(); });
        Choice(c, "Gearbox", "Automatic P R N D, or manual with + / - (six gears)", new[] { "Automatic", "Manual" },
            () => GameSettings.Transmission, i =>
            {
                GameSettings.Transmission = i; GameSettings.Save();
                var bus = UnityEngine.Object.FindAnyObjectByType<BusController>();
                if (bus != null) bus.SetManual(i == 1);
            });
        Choice(c, "Traffic", "How busy the roads are", GameSettings.TrafficNames, () => GameSettings.TrafficLevel,
            i => { GameSettings.TrafficLevel = i; GameSettings.Save(); });
        Choice(c, "Day speed", "Auto: a trip lasts as long as the real bus journey", GameSettings.DaySpeedNames,
            () => GameSettings.DaySpeed, i =>
            {
                GameSettings.DaySpeed = i; GameSettings.Save();
                var session = UnityEngine.Object.FindAnyObjectByType<GameSession>();
                if (GameClock.Instance != null) GameClock.Instance.gameMinutesPerRealSecond = session != null ? session.ClockRate() : GameSettings.GameMinutesPerRealSecond;
            });
        Toggle(c, "Drag to look", "Drag an empty part of the screen to look around", () => GameSettings.LookAround,
            v => { GameSettings.LookAround = v; GameSettings.Save(); });
    }

    static void Sound(Transform c)
    {
        Choice(c, "Volume", "Everything: engine, horn, announcements", new[] { "0", "25", "50", "75", "100" },
            () => Mathf.RoundToInt(GameSettings.MasterVolume * 4f), i => { GameSettings.MasterVolume = i / 4f; GameSettings.Apply(); GameSettings.Save(); });
        Toggle(c, "Marathi voice", "Stand announcements and vendors in your phone's Marathi voice", () => GameSettings.MarathiVoice,
            v => { GameSettings.MarathiVoice = v; GameSettings.Save(); });
        Toggle(c, "Subtitles", "English text of the announcements", () => GameSettings.Subtitles, v => { GameSettings.Subtitles = v; GameSettings.Save(); });
    }

    static void Account(Transform c, bool allowReset)
    {
        UiKit.Btn play = null;
        play = UiKit.MakeButton(c, CloudSave.SignedIn ? CloudSave.Status : CloudSave.Available ? "SIGN IN WITH GOOGLE PLAY (SAVE PROGRESS)" : CloudSave.Status,
            26, CloudSave.Available ? new Color(0.1f, 0.5f, 0.3f) : Idle, () =>
            {
                if (!CloudSave.Available) return;
                CloudSave.Changed += () => { if (play != null && play.text != null) play.text.text = CloudSave.Status; };
                CloudSave.SignIn();
            }, -1f, 70f, Ic.Wallet);
        if (allowReset)
        {
            bool armed = false;
            UiKit.Btn reset = null;
            reset = UiKit.MakeButton(c, "RESET ALL PROGRESS (money, buses, upgrades, best scores)", 26, new Color(0.45f, 0.18f, 0.16f), () =>
            {
                if (!armed) { armed = true; reset.text.text = "TAP AGAIN TO ERASE EVERYTHING"; reset.Paint(new Color(0.8f, 0.2f, 0.15f)); return; }
                SaveSystem.ResetAll(); SaveSystem.Load();
                armed = false; reset.text.text = "PROGRESS ERASED"; reset.Paint(UiKit.Muted);
            }, -1f, 70f);
        }
        UiKit.Label(c, "Fan-made game; not affiliated with MSRTC. Map data © OpenStreetMap contributors.", 22, TextAnchor.MiddleLeft, UiKit.Muted, 40f);
    }

    // ------------------------------------------------------------------ cards

    static Transform Card(Transform parent, string title, string help)
    {
        var card = UiKit.Img(parent, "Card_" + title, UiKit.Rounded, CardBg, Vector2.zero, Vector2.zero, Vector2.zero);
        var le = card.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = cardHeight; le.flexibleWidth = 1f;
        var t = UiKit.Label(card.transform, title, 30, TextAnchor.LowerLeft, Color.white, -1f, true); UiKit.Place(t.rectTransform, 0.03f, 0.5f, 0.5f, 0.94f);
        var h = UiKit.Label(card.transform, help, 20, TextAnchor.UpperLeft, UiKit.Muted); UiKit.Place(h.rectTransform, 0.03f, 0.06f, 0.5f, 0.5f);
        h.resizeTextForBestFit = true; h.resizeTextMinSize = 14; h.resizeTextMaxSize = 20;
        return card.transform;
    }

    /// <summary>A segmented pill: one option is lit.</summary>
    static void Choice(Transform parent, string title, string help, string[] options, Func<int> get, Action<int> set)
    {
        var card = Card(parent, title, help);
        var group = UiKit.Area(card, "Pill", 0.52f, 0.18f, 0.98f, 0.82f);
        group.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.3f);
        var parts = new List<(Image bg, Text t)>();
        Action refresh = () => { int sel = get(); for (int i = 0; i < parts.Count; i++) { parts[i].bg.color = i == sel ? Saffron : new Color(0f, 0f, 0f, 0f); parts[i].t.color = i == sel ? UiKit.Dark : Color.white; } };
        for (int i = 0; i < options.Length; i++)
        {
            int k = i;
            var area = UiKit.Area(group, "Opt_" + options[i], i / (float)options.Length, 0f, (i + 1) / (float)options.Length, 1f, 3f);
            var bg = area.gameObject.AddComponent<Image>(); bg.sprite = UiKit.Rounded; bg.type = Image.Type.Sliced;
            var t = UiKit.Label(area, options[i], 24, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(t);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 14; t.resizeTextMaxSize = 24;
            area.gameObject.AddComponent<Button>().onClick.AddListener(() => { set(k); refresh(); });
            parts.Add((bg, t));
        }
        refresh();
    }

    /// <summary>An on / off switch.</summary>
    static void Toggle(Transform parent, string title, string help, Func<bool> get, Action<bool> set)
    {
        var card = Card(parent, title, help);
        var track = UiKit.Img(card, "Switch", UiKit.Rounded, Idle, new Vector2(1f, 0.5f), new Vector2(-30f, 0f), new Vector2(110f, 52f));
        track.rectTransform.pivot = new Vector2(1f, 0.5f);
        var knob = UiKit.Img(track.transform, "Knob", UiKit.Circle, Color.white, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
        knob.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var state = UiKit.Label(card, "", 22, TextAnchor.MiddleRight, UiKit.Muted, -1f, true);
        var srt = state.rectTransform; srt.anchorMin = srt.anchorMax = new Vector2(1f, 0.5f); srt.pivot = new Vector2(1f, 0.5f); srt.sizeDelta = new Vector2(80f, 40f); srt.anchoredPosition = new Vector2(-150f, 0f);
        Action refresh = () =>
        {
            bool on = get();
            track.color = on ? Saffron : Idle;
            knob.rectTransform.anchoredPosition = new Vector2(on ? 82f : 28f, 0f);
            state.text = on ? "ON" : "OFF";
        };
        track.gameObject.AddComponent<Button>().onClick.AddListener(() => { set(!get()); refresh(); });
        refresh();
    }
}
