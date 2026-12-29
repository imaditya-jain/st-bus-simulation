using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Places the touch controls the way the Indian truck sims do (reference screenshots), so that none overlaps another:
///   top left       pause, camera (the pause button is GameSession's), the duty button (TripMissions)
///   top right      the MAP / INFO panel (Minimap), the door button to its left
///   right          the gearbox (leather boot, knob in the gate), the spring-brake lever beside it, the horn and the speed
///                  limiter ( - 60 km/h + ) below them, the pedals at the bottom (BusUI)
///   bottom centre  the instrument cluster and switch console (BusUI)
///   left           the steering wheel with the indicators above it (BusUI)
/// The canvas is 1080 units tall and 1920 (16:9) to 2340 (19.5:9) wide; the layout is checked for overlaps and blocked
/// touches by HudLayoutCheck (PlayShots).
/// </summary>
public class DashControls : MonoBehaviour
{
    public RectTransform canvas;
    public BusController bus;

    Image limiterBg; Text limiterText;

    void Start()
    {
        if (canvas == null || bus == null) { enabled = false; return; }
        Move("Camera", new Vector2(0f, 1f), new Vector2(70f, -176f), 92f);
        Move("CameraMenu", new Vector2(0f, 1f), new Vector2(140f, -130f), -1f, new Vector2(0f, 1f));
        Move("Door", new Vector2(1f, 1f), new Vector2(-650f, -66f), 92f);
        Move("Horn", new Vector2(1f, 0f), new Vector2(-470f, 430f), 104f);
        Move("Handbrake", new Vector2(1f, 0f), new Vector2(-340f, 575f), -1f);
        Move("GearGate", new Vector2(1f, 0f), new Vector2(-175f, 585f), 220f);
        BuildLimiter();
    }

    void Move(string name, Vector2 anchor, Vector2 pos, float size, Vector2? pivot = null)
    {
        var t = canvas.Find(name) as RectTransform;
        if (t == null) return;
        t.anchorMin = t.anchorMax = anchor;
        if (pivot.HasValue) t.pivot = pivot.Value;
        t.anchoredPosition = pos;
        if (size > 0f) t.sizeDelta = new Vector2(size, size);
    }

    /// <summary>The speed limiter, like a cruise-control pad: metal - and + buttons either side of a small display that
    /// toggles it.</summary>
    void BuildLimiter()
    {
        var root = UiKit.Img(canvas, "Limiter", UiKit.DashSprite("lcd"), Color.white, new Vector2(1f, 0f), new Vector2(-200f, 430f), new Vector2(240f, 70f));
        root.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        root.raycastTarget = false;
        MetalButton(root.transform, "Minus", "−", new Vector2(0f, 0.5f), new Vector2(34f, 0f), () => SpeedLimiter.Step(-5));
        MetalButton(root.transform, "Plus", "+", new Vector2(1f, 0.5f), new Vector2(-34f, 0f), () => SpeedLimiter.Step(5));
        limiterBg = UiKit.Img(root.transform, "Toggle", UiKit.Rounded, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100f, 54f));
        limiterBg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var b = limiterBg.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(SpeedLimiter.Toggle);
        limiterBg.gameObject.AddComponent<ButtonFeel>();
        limiterText = UiKit.Label(limiterBg.transform, "LIMIT", 26, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(limiterText);
        limiterText.raycastTarget = false;
    }

    static void MetalButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        var img = UiKit.Img(parent, name, UiKit.DashSprite("button"), Color.white, anchor, pos, new Vector2(60f, 60f));
        img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var t = UiKit.Label(img.transform, label, 36, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(t);
        t.raycastTarget = false;
        var b = img.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(onClick);
        img.gameObject.AddComponent<ButtonFeel>();
    }

    void Update()
    {
        limiterText.text = SpeedLimiter.On ? $"{SpeedLimiter.Kmh}" : "LIMIT";
        limiterText.color = SpeedLimiter.On ? new Color(1f, 0.74f, 0.32f, 1f) : new Color(1f, 1f, 1f, 0.7f);
        limiterBg.color = SpeedLimiter.On ? new Color(1f, 0.6f, 0.12f, 0.18f) : new Color(0f, 0f, 0f, 0f);
    }
}
