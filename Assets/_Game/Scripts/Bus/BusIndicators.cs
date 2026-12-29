using UnityEngine;

/// <summary>Left / right / hazard indicators that blink orange lamps.</summary>
public class BusIndicators : MonoBehaviour
{
    public enum State { Off, Left, Right, Hazard }

    public BusInput input;
    public Renderer[] leftLamps;
    public Renderer[] rightLamps;
    public float blinkHz = 1.5f;

    public State Current { get; private set; }
    public event System.Action<bool> BlinkChanged;   // lamp on/off, for the tick-tock sound
    bool lastLampOn;
    bool lastLeft = true, lastRight = true;   // start "wrong" so the first frame paints the lamps off

    static readonly Color Off = new Color(0.25f, 0.12f, 0f);
    static readonly Color On = new Color(1f, 0.6f, 0f);

    void OnEnable()
    {
        if (input == null) return;
        input.LeftPressed += OnLeft;
        input.RightPressed += OnRight;
        input.HazardPressed += OnHazard;
    }

    void OnDisable()
    {
        if (input == null) return;
        input.LeftPressed -= OnLeft;
        input.RightPressed -= OnRight;
        input.HazardPressed -= OnHazard;
    }

    void OnLeft() => Set(State.Left);
    void OnRight() => Set(State.Right);
    void OnHazard() => Set(State.Hazard);
    void Set(State s) => Current = Current == s ? State.Off : s;

    void Update()
    {
        bool blink = Mathf.Repeat(Time.time * blinkHz, 1f) < 0.5f;
        bool left = blink && (Current == State.Left || Current == State.Hazard);
        bool right = blink && (Current == State.Right || Current == State.Hazard);
        bool active = Current != State.Off;
        if (active && blink != lastLampOn) BlinkChanged?.Invoke(blink);
        lastLampOn = blink;
        if (left != lastLeft) { Paint(leftLamps, left); lastLeft = left; }       // only when the lamp actually changes
        if (right != lastRight) { Paint(rightLamps, right); lastRight = right; }
    }

    static void Paint(Renderer[] lamps, bool on)
    {
        if (lamps == null) return;
        var c = on ? On : Off;
        foreach (var r in lamps)
        {
            if (r == null) continue;
            var m = r.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", on ? On * 2f : Color.black);
        }
    }
}
