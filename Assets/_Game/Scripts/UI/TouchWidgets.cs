using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>A button that reports press and release (multi-touch safe: every finger is its own pointer).</summary>
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public bool Held { get; private set; }
    public Action onDown, onUp;
    [Tooltip("Pedals keep working when the thumb slides a little off them")]
    public bool releaseOnExit = true;

    public void OnPointerDown(PointerEventData e) { Held = true; onDown?.Invoke(); }
    public void OnPointerUp(PointerEventData e) { Release(); }
    public void OnPointerExit(PointerEventData e) { if (releaseOnExit) Release(); }

    void Release()
    {
        if (!Held) return;
        Held = false;
        onUp?.Invoke();
    }

    void OnDisable() { Held = false; }
}

/// <summary>Draggable steering wheel. Turn it with a finger; it springs back to centre on release.</summary>
public class SteeringWheelUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public float maxAngle = 270f;        // degrees of wheel rotation for full lock
    public float returnSpeed = 450f;     // degrees per second back to centre

    public float Value { get; private set; } // -1 left .. +1 right
    public bool Held => held;

    RectTransform rt;
    float angle;     // + = counter-clockwise (UI convention)
    float lastPointer;
    bool held;
    int pointer = -1;

    void Awake() { rt = (RectTransform)transform; }

    float PointerAngle(PointerEventData e)
    {
        Vector2 centre = RectTransformUtility.WorldToScreenPoint(null, rt.position);
        Vector2 d = e.position - centre;
        return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
    }

    public void OnPointerDown(PointerEventData e) { held = true; pointer = e.pointerId; lastPointer = PointerAngle(e); }

    public void OnDrag(PointerEventData e)
    {
        if (e.pointerId != pointer) return;
        float a = PointerAngle(e);
        angle = Mathf.Clamp(angle + Mathf.DeltaAngle(lastPointer, a), -maxAngle, maxAngle);
        lastPointer = a;
    }

    public void OnPointerUp(PointerEventData e) { if (e.pointerId == pointer) { held = false; pointer = -1; } }
    void OnDisable() { held = false; pointer = -1; }

    void Update()
    {
        if (!held) angle = Mathf.MoveTowards(angle, 0f, returnSpeed * Time.deltaTime);
        rt.localEulerAngles = new Vector3(0f, 0f, angle);
        Value = Mathf.Clamp(-angle / maxAngle, -1f, 1f);
    }
}

/// <summary>
/// An analog pedal: how hard it is pressed follows where the thumb is on it (near the top = light, towards the bottom =
/// hard), and sliding the thumb changes it, like rolling a foot on a real pedal. Multi-touch safe.
/// </summary>
public class PedalControl : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public float Value { get; private set; }
    public bool Held => pointer >= 0;
    [Tooltip("Pressure when touched at the very top of the pedal")] public float minPress = 0.3f;
    [Tooltip("The pedal pushed down (tilted away, in shadow): faded in with the pressure")] public UnityEngine.UI.Image downImage;
    RectTransform rt;
    int pointer = -1;
    float target;

    UnityEngine.UI.Image self;
    void Awake() { rt = (RectTransform)transform; self = GetComponent<UnityEngine.UI.Image>(); }

    float FromPointer(PointerEventData e)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local);
        float t = Mathf.InverseLerp(rt.rect.yMax, rt.rect.yMin, local.y);        // 0 at the top, 1 at the bottom
        return Mathf.Lerp(minPress, 1f, Mathf.Clamp01(t * 1.15f));
    }

    public void OnPointerDown(PointerEventData e) { pointer = e.pointerId; target = FromPointer(e); }
    public void OnDrag(PointerEventData e) { if (e.pointerId == pointer) target = FromPointer(e); }
    public void OnPointerUp(PointerEventData e) { if (e.pointerId == pointer) { pointer = -1; target = 0f; } }
    void OnDisable() { pointer = -1; target = 0f; Value = 0f; }

    void Update()
    {
        // a foot needs a moment to press down, and lifts quicker
        Value = Mathf.MoveTowards(Value, target, (target > Value ? 3.5f : 6f) * Time.deltaTime);
        float press = Value;
        // the pressed pose fades in over the resting one (the pad tilts away); a slight give as well
        if (downImage != null)
        {
            downImage.color = new Color(1f, 1f, 1f, press);
            if (self != null) self.color = new Color(1f, 1f, 1f, 1f - press);    // still takes the touch when see-through
        }
        rt.localScale = new Vector3(1f - 0.015f * press, 1f - 0.03f * press, 1f);
    }
}

/// <summary>
/// The gear lever: a knob dragged through a gate. Manual: R 1 3 5 across the top, 2 4 6 below, neutral in the middle
/// channel. Automatic: P R N D in a line. Letting go in a slot selects that gear; a tap on a slot moves the lever there;
/// a gear the bus refuses (too fast, or reverse while rolling) springs the knob back.
/// The slot positions are fractions of the gate (the art in tools/make_icons.py is drawn to the same numbers), so the
/// gate can be any size.
/// </summary>
public class GearKnobUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public BusController bus;
    public RectTransform knob;
    public bool Held { get; private set; }
    RectTransform rt;
    Vector2 pos;                      // knob position in gate units: manual x 0..3 (columns), y -1..1; auto y 0..3 (P R N D)
    bool builtManual;
    static readonly int[,] ManualGate = { { -1, 99 }, { 1, 2 }, { 3, 4 }, { 5, 6 } };   // per column: top, bottom (99 none)
    static readonly char[] Lever = { 'P', 'R', 'N', 'D' };
    public const float ColInset = 0.15f;      // manual: the first and last columns from the sides
    public const float RowInset = 0.29f;      // manual: the top and bottom rows from the edges (neutral across the middle)
    public const float AutoInset = 0.15f;     // automatic: P at the top, D at the bottom
    public const float KnobSize = 0.27f;      // the knob's diameter
    bool dragged;

    void Awake() { rt = (RectTransform)transform; }

    /// <summary>Where a slot is, as a fraction of the gate (0,0 bottom left): manual column 0..3 and row -1, 0, 1;
    /// automatic lever 0..3 (P R N D).</summary>
    public static Vector2 SlotFraction(bool manual, float col, float row)
    {
        if (manual) return new Vector2(Mathf.Lerp(ColInset, 1f - ColInset, col / 3f), Mathf.Lerp(RowInset, 1f - RowInset, (row + 1f) * 0.5f));
        return new Vector2(0.5f, Mathf.Lerp(1f - AutoInset, AutoInset, row / 3f));
    }

    Vector2 ToGate(PointerEventData e)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var l);
        var r = rt.rect;
        float u = (l.x - r.xMin) / r.width, v = (l.y - r.yMin) / r.height;
        if (bus != null && bus.Manual) return new Vector2(Mathf.InverseLerp(ColInset, 1f - ColInset, u) * 3f, Mathf.InverseLerp(RowInset, 1f - RowInset, v) * 2f - 1f);
        return new Vector2(0f, (1f - Mathf.InverseLerp(AutoInset, 1f - AutoInset, v)) * 3f);
    }

    Vector2 ToLocal(Vector2 g)
    {
        var r = rt.rect;
        bool manual = bus != null && bus.Manual;
        var f = SlotFraction(manual, g.x, g.y);
        return new Vector2(r.xMin + f.x * r.width, r.yMin + f.y * r.height);
    }

    /// <summary>Keeps the knob inside the gate: along the neutral channel, or up / down a column.</summary>
    Vector2 Constrain(Vector2 g)
    {
        if (bus == null || !bus.Manual) return new Vector2(0f, Mathf.Clamp(g.y, 0f, 3f));
        g.x = Mathf.Clamp(g.x, 0f, 3f); g.y = Mathf.Clamp(g.y, -1f, 1f);
        if (Mathf.Abs(pos.y) > 0.12f) { g.x = Mathf.Round(pos.x); }                       // in a column: no sideways
        else if (Mathf.Abs(g.y) > 0.12f) { g.x = Mathf.Round(g.x); }                       // leaving the channel into a column
        if (Mathf.RoundToInt(g.x) == 0 && g.y < 0f) g.y = Mathf.Max(g.y, -0.1f);             // no slot under reverse
        return g;
    }

    public void OnPointerDown(PointerEventData e) { Held = true; dragged = false; }
    public void OnDrag(PointerEventData e) { dragged = true; pos = Constrain(ToGate(e)); }

    public void OnPointerUp(PointerEventData e)
    {
        Held = false;
        if (bus == null) return;
        if (!dragged) pos = Snap(ToGate(e));                    // a tap on a slot: the lever goes straight there
        if (bus.Manual)
        {
            int col = Mathf.RoundToInt(pos.x);
            int g = Mathf.Abs(pos.y) < 0.55f ? 0 : ManualGate[col, pos.y > 0f ? 0 : 1];
            if (g == 99) g = 0;
            bus.SelectGear(g);
        }
        else bus.SelectLever(Lever[Mathf.Clamp(Mathf.RoundToInt(pos.y), 0, 3)]);
        pos = Home();
    }

    /// <summary>The slot nearest a tap.</summary>
    Vector2 Snap(Vector2 g)
    {
        if (!bus.Manual) return new Vector2(0f, Mathf.Clamp(Mathf.Round(g.y), 0f, 3f));
        int col = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, 3);
        float row = g.y > 0.5f ? 1f : g.y < -0.5f && col > 0 ? -1f : 0f;
        return new Vector2(col, row);
    }

    Vector2 Home()
    {
        if (bus == null) return Vector2.zero;
        if (!bus.Manual) return new Vector2(0f, System.Array.IndexOf(Lever, bus.AutoLever));
        int gear = bus.Gear;
        if (gear == 0) return new Vector2(Mathf.Clamp(Mathf.Round(pos.x), 0f, 3f), 0f);
        for (int c = 0; c < 4; c++) { if (ManualGate[c, 0] == gear) return new Vector2(c, 1f); if (ManualGate[c, 1] == gear) return new Vector2(c, -1f); }
        return Vector2.zero;
    }

    void Update()
    {
        if (bus == null || knob == null) return;
        if (builtManual != bus.Manual) { builtManual = bus.Manual; pos = Home(); }
        if (!Held) pos = Vector2.Lerp(pos, Home(), 1f - Mathf.Exp(-14f * Time.deltaTime));
        knob.anchoredPosition = ToLocal(pos);
        float kd = KnobSize * rt.rect.width;
        if (Mathf.Abs(knob.sizeDelta.x - kd) > 0.5f) knob.sizeDelta = new Vector2(kd, kd);
    }
}

/// <summary>The spring-brake (parking) lever: pull it down to apply, push it up to release; a tap flips it.</summary>
public class HandbrakeLeverUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public BusInput input;
    public RectTransform handle;
    RectTransform rt;
    float startY, value;
    bool moved;

    void Awake() { rt = (RectTransform)transform; }

    public void OnPointerDown(PointerEventData e) { startY = e.position.y; moved = false; }
    public void OnDrag(PointerEventData e)
    {
        float d = (e.position.y - startY) / Mathf.Max(1f, rt.rect.height * 0.6f);
        if (Mathf.Abs(d) > 0.15f) moved = true;
        if (input != null && moved) input.touchHandbrake = d < 0f;
    }
    public void OnPointerUp(PointerEventData e) { if (!moved && input != null) input.touchHandbrake = !input.touchHandbrake; }

    void Update()
    {
        if (input == null || handle == null) return;
        value = Mathf.MoveTowards(value, input.touchHandbrake ? 1f : 0f, 6f * Time.deltaTime);
        var r = rt.rect;
        handle.anchoredPosition = new Vector2(0f, Mathf.Lerp(r.yMax - 40f, r.yMin + 40f, value));
    }
}
