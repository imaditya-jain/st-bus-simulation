using System;
using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Keyboard (editor/PC) + touch UI inputs merged into one set of values for the bus.</summary>
public class BusInput : MonoBehaviour
{
    // Written by the touch UI (BusUI).
    [HideInInspector] public float touchSteer, touchThrottle, touchBrake;
    [HideInInspector] public bool touchHandbrake, touchHorn;

    float keySteer, keyThrottle, keyBrake;
    bool keyHandbrake, keyHorn;

    public float Steer { get; private set; }      // -1 left .. +1 right
    public float Throttle { get; private set; }   // 0..1
    public float Brake { get; private set; }      // 0..1
    public bool Handbrake => !AutoPilot && (touchHandbrake || keyHandbrake);

    /// <summary>PhoneDrive (the phone's drive test): while on, steering and pedals come from here, the spring brake is off.</summary>
    public static bool AutoPilot;
    public static float AutoSteer, AutoThrottle, AutoBrake;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAutoPilot() { AutoPilot = false; AutoSteer = AutoThrottle = AutoBrake = 0f; }
    // a new bus (a new trip) always starts in the player's hands, and leaving a trip hands them back: the switch is static and
    // had outlived a drive test cut short, so the next trip's bus drove itself and ignored the wheel and the pedals
    void Awake() => ResetAutoPilot();
    void OnDestroy() => ResetAutoPilot();
    public bool Horn => touchHorn || keyHorn;

    public event Action DoorToggled, CameraCycled, LeftPressed, RightPressed, HazardPressed, ReverseToggled, ShiftUpPressed, ShiftDownPressed;
    public event Action WipersPressed, HighBeamPressed, TowPressed;

    public void PressDoor() => DoorToggled?.Invoke();
    public void PressCamera() => CameraCycled?.Invoke();
    public void PressLeft() => LeftPressed?.Invoke();
    public void PressRight() => RightPressed?.Invoke();
    public void PressHazard() => HazardPressed?.Invoke();
    public void PressReverse() => ReverseToggled?.Invoke();
    public void PressShiftUp() => ShiftUpPressed?.Invoke();
    public void PressShiftDown() => ShiftDownPressed?.Invoke();
    public void PressWipers() => WipersPressed?.Invoke();
    public void PressHighBeam() => HighBeamPressed?.Invoke();
    public void PressTow() => TowPressed?.Invoke();

    void Update()
    {
        float dt = Time.deltaTime;
        // keys are on/off: ramp them like a foot and hands would (steering 1.6 s lock to lock, pedals pressed progressively)
        float steerTarget = Axis(KeyCode.D, KeyCode.RightArrow, KeyCode.A, KeyCode.LeftArrow);
        keySteer = Mathf.MoveTowards(keySteer, steerTarget, (steerTarget == 0f ? 2.5f : 1.25f) * dt);
        bool gas = Held(KeyCode.W) || Held(KeyCode.UpArrow), brk = Held(KeyCode.S) || Held(KeyCode.DownArrow);
        keyThrottle = Mathf.MoveTowards(keyThrottle, gas ? 1f : 0f, (gas ? 1.6f : 4f) * dt);
        keyBrake = Mathf.MoveTowards(keyBrake, brk ? 1f : 0f, (brk ? 0.9f : 4f) * dt);
        keyHandbrake = Held(KeyCode.Space);
        keyHorn = Held(KeyCode.H);

        if (Pressed(KeyCode.F)) PressDoor();
        if (Pressed(KeyCode.V)) PressCamera();
        if (Pressed(KeyCode.Q)) PressLeft();
        if (Pressed(KeyCode.E)) PressRight();
        if (Pressed(KeyCode.X)) PressHazard();
        if (Pressed(KeyCode.R)) PressReverse();
        if (Pressed(KeyCode.C) || Pressed(KeyCode.LeftShift)) PressShiftUp();         // manual gearbox
        if (Pressed(KeyCode.Z) || Pressed(KeyCode.LeftControl)) PressShiftDown();
        if (Pressed(KeyCode.U)) PressWipers();
        if (Pressed(KeyCode.K)) PressHighBeam();
        if (Pressed(KeyCode.T)) PressTow();

        Steer = Mathf.Abs(touchSteer) > 0.01f ? touchSteer : keySteer;
        Throttle = Mathf.Max(touchThrottle, keyThrottle);
        Brake = Mathf.Max(touchBrake, keyBrake);
        // the driver takes over the moment they touch the wheel, a pedal or a key (as a car's lane assist hands back)
        if (AutoPilot && (Mathf.Abs(Steer) > 0.05f || Throttle > 0.05f || Brake > 0.05f || touchHandbrake || keyHandbrake)) ResetAutoPilot();
        if (AutoPilot) { Steer = AutoSteer; Throttle = AutoThrottle; Brake = AutoBrake; }
    }

    static float Axis(KeyCode pos1, KeyCode pos2, KeyCode neg1, KeyCode neg2)
    {
        float v = 0f;
        if (Held(pos1) || Held(pos2)) v += 1f;
        if (Held(neg1) || Held(neg2)) v -= 1f;
        return v;
    }

#if ENABLE_LEGACY_INPUT_MANAGER
    static bool Held(KeyCode k) => Input.GetKey(k);
    static bool Pressed(KeyCode k) => Input.GetKeyDown(k);
#elif ENABLE_INPUT_SYSTEM
    static bool TryKey(KeyCode k, out UnityEngine.InputSystem.Controls.KeyControl c)
    {
        c = null;
        var kb = Keyboard.current;
        if (kb == null || !Enum.TryParse(k.ToString(), out Key key)) return false;
        c = kb[key];
        return true;
    }
    static bool Held(KeyCode k) => TryKey(k, out var c) && c.isPressed;
    static bool Pressed(KeyCode k) => TryKey(k, out var c) && c.wasPressedThisFrame;
#else
    static bool Held(KeyCode k) => false;
    static bool Pressed(KeyCode k) => false;
#endif
}
