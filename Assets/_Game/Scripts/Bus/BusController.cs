using System;
using UnityEngine;

/// <summary>
/// 6-wheel bus: 2 steering front wheels, 4 driven rear (dual) wheels, service brake, handbrake.
/// Gearbox like a BS-VI diesel bus: 6 forward gears, neutral and reverse, used two ways (Settings > Gearbox):
///   Automatic  shifts by itself (with kick-down); the R button selects reverse when stopped
///   Manual     you shift with the up / down buttons (or C / Z, Left Shift / Left Ctrl). Auto clutch, so no stalling,
///              but a high gear at low speed lugs the engine (very little pull), the rev limiter cuts in at the top of
///              each gear, and a down-shift that would over-rev the engine is refused.
/// The workshop upgrades (engine, brakes, tyres) and the bus's condition change the numbers.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class BusController : MonoBehaviour
{
    [Serializable]
    public class BusWheel
    {
        public WheelCollider collider;
        public Transform visual;       // follows the collider pose (optional)
        public bool steer;
        public bool drive;
        public bool handbrake;
    }

    [Header("Wheels")]
    public BusWheel[] wheels;

    [Header("Body")]
    public Vector3 centerOfMass = new Vector3(0f, 0.9f, 0f);

    // Gearbox (torque per driven wheel at the wheel, top speed of each gear at the governed engine speed)
    public static readonly float[] GearTorque = { 3100f, 2200f, 1600f, 1180f, 880f, 700f };
    public static readonly float[] GearTopKmh = { 15f, 27f, 42f, 60f, 82f, 105f };
    public const int TopGear = 6;
    public const float IdleRpm = 650f, RedlineRpm = 2600f;

    [Header("Gearbox")]
    public float reverseTorque = 1900f;
    public float reverseTopKmh = 14f;
    [Tooltip("Bus type tuning: 1 = base bus (set from the menu choice and the engine upgrade)")]
    public float speedScale = 1f;
    public float torqueScale = 1f;
    [Tooltip("Tyre grip: 1 dry road, lower in rain (set by WeatherSystem)")]
    public float gripScale = 1f;
    [Tooltip("Workshop upgrades")]
    public float brakeScale = 1f, upgradeGrip = 1f;
    [Tooltip("0..100: below 50 the engine loses power, below 25 it misfires")]
    [Range(0f, 100f)] public float condition = 100f;

    [Header("Brakes (per wheel, Nm)")]
    public float serviceBrake = 6000f;      // full pedal: about 0.65 g on dry asphalt (ABS keeps the wheels turning)
    public float handbrakeTorque = 26000f;  // spring brake on the rear axle: locks the rear wheels
    public float engineBrake = 220f;      // through the driven wheels only
    public float idleHold = 900f;
    [Tooltip("Air brakes: how fast the pressure builds (per second) and is released")]
    public float brakeApplyRate = 3.2f, brakeReleaseRate = 5f;
    [Tooltip("Rolling resistance coefficient and drag area (Cd x A) of a bus")]
    public float rollingResistance = 0.009f, dragArea = 5.2f;

    [Header("Steering")]
    public float maxSteerLow = 34f;
    public float maxSteerHigh = 7f;
    public float steerHighSpeedKmh = 80f;
    public float steerRate = 110f; // degrees per second

    public float SpeedKmh { get; private set; }
    /// <summary>The front wheels' steering angle (degrees, + right); the cab's steering wheel turns with it (Cockpit).</summary>
    public float SteerAngle => steerAngle;
    public float MaxSteerAngle => maxSteerLow;
    [System.NonSerialized] public float DebugDrag, DebugDrive, DebugBrake;
    /// <summary>-1 reverse, 0 neutral, 1..6 forward.</summary>
    public int Gear { get; private set; } = 1;
    public bool Reverse => Gear < 0;
    public bool Neutral => Gear == 0;
    public bool Manual { get; private set; }
    public float Rpm { get; private set; } = IdleRpm;
    public bool HandbrakeOn { get; private set; }
    /// <summary>0..1 air pressure in the brake chambers (follows the pedal with a short delay).</summary>
    public float BrakePressure { get; private set; }
    /// <summary>0..1 how far the spring brake is applied.</summary>
    public float Handbrake01 { get; private set; }
    /// <summary>
    /// The air tanks (bar), as on an MSRTC bus: the engine's compressor charges them (faster with revs) and cuts out at
    /// 8.6 bar, back in under 7.2; every brake application and every release of the spring brake uses air. Below 5.5 bar
    /// the spring brake will not release (the low-air buzzer sounds and the bus waits for pressure, as at a cold start),
    /// below 4.5 the service brakes weaken, below 3 the spring brake comes on by itself. A trip starts with full tanks
    /// (no waiting: the user found the cold-start wait needless).
    /// </summary>
    public float AirBar { get; private set; } = 8.2f;
    public bool LowAir => AirBar < 4.0f;
    public bool Compressing { get; private set; } = true;
    float applyLag, lastPedalAir, lastHandAir;
    /// <summary>True while ABS is releasing a wheel (shown on the dashboard).</summary>
    public bool AbsActive { get; private set; }
    /// <summary>A rear wheel is locked and sliding (tyre screech).</summary>
    public bool Skidding { get; private set; }
    /// <summary>Automatic gearbox lever: P (park), R, N, D.</summary>
    public char AutoLever { get; private set; } = 'D';
    public bool Shifting => shiftTimer > 0f;
    /// <summary>"D3" in automatic, "3" in manual, "N", "R".</summary>
    public string GearLabel => !Manual && AutoLever == 'P' ? "P" : Gear < 0 ? "R" : Gear == 0 ? "N" : Manual ? Gear.ToString() : "D" + Gear;
    /// <summary>True when a manual driver should change up (engine near the limiter).</summary>
    public bool ShiftUpHint => Manual && Gear >= 1 && Gear < TopGear && Rpm > RedlineRpm * 0.9f;
    public bool Lugging { get; private set; }

    /// <summary>Short messages for the HUD, e.g. "Stop the bus to select reverse".</summary>
    public event Action<string> Notice;

    Rigidbody rb;
    BusInput input;
    float steerAngle;
    float appliedGrip = -1f;
    float shiftTimer, rpmShown = IdleRpm;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        input = GetComponent<BusInput>();
        rb.mass = 9000f;
        rb.centerOfMass = centerOfMass;
        rb.linearDamping = 0f;                 // air drag and rolling resistance are applied explicitly (FixedUpdate)
        rb.angularDamping = 0.6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        foreach (var w in wheels) ConfigureWheel(w.collider);
        // a heavy vehicle on wheel colliders needs sub-steps, or the wheel speeds oscillate and eat the drive (and feel like
        // the brakes are always on): 12 sub-steps at low speed, 16 above 5 m/s
        if (wheels.Length > 0) wheels[0].collider.ConfigureVehicleSubsteps(5f, 12, 16);
        GameSettings.EnsureLoaded();
        SetManual(GameSettings.Manual);
    }

    void OnEnable()
    {
        if (input == null) input = GetComponent<BusInput>();
        if (input == null) return;
        input.ReverseToggled += OnReverseToggled;
        input.ShiftUpPressed += ShiftUp;
        input.ShiftDownPressed += ShiftDown;
    }

    void OnDisable()
    {
        if (input == null) return;
        input.ReverseToggled -= OnReverseToggled;
        input.ShiftUpPressed -= ShiftUp;
        input.ShiftDownPressed -= ShiftDown;
    }

    // ------------------------------------------------------------------ gear selection

    public void SetManual(bool manual)
    {
        Manual = manual;
        if (!manual) { AutoLever = Gear < 0 ? 'R' : 'D'; if (Gear == 0) Gear = 1; }
    }

    /// <summary>The R button: reverse only when (almost) stopped, like a real gear lever; pressed again goes back to first.</summary>
    void OnReverseToggled()
    {
        if (!Manual) { SelectLever(AutoLever == 'R' ? 'D' : 'R'); return; }
        if (Gear < 0) { Select(0); return; }
        if (SpeedKmh < 3f) Select(-1);
        else Notice?.Invoke("STOP THE BUS TO SELECT REVERSE");
    }

    public void ShiftUp()
    {
        if (!Manual) return;
        if (Gear < 0) { Select(0); return; }
        if (Gear < TopGear) Select(Gear + 1);
    }

    public void ShiftDown()
    {
        if (!Manual) return;
        if (Gear > 1)
        {
            // synchromesh protection: refuse a gear that would over-rev the engine
            if (SpeedKmh > Top(Gear - 1) * 1.04f) { Notice?.Invoke($"TOO FAST FOR GEAR {Gear - 1}"); return; }
            Select(Gear - 1);
        }
        else if (Gear == 1) Select(0);
        else if (Gear == 0)
        {
            if (SpeedKmh < 3f) Select(-1);
            else Notice?.Invoke("STOP THE BUS TO SELECT REVERSE");
        }
    }

    /// <summary>The gear knob in manual: go straight to a gear, with the same protections as the shift buttons.</summary>
    public bool SelectGear(int gear)
    {
        if (!Manual) return false;
        gear = Mathf.Clamp(gear, -1, TopGear);
        if (gear == Gear) return true;
        if (gear < 0 && SpeedKmh > 3f) { Notice?.Invoke("STOP THE BUS TO SELECT REVERSE"); return false; }
        if (gear > 0 && Gear >= 0 && SpeedKmh > Top(gear) * 1.04f) { Notice?.Invoke($"TOO FAST FOR GEAR {gear}"); return false; }
        if (gear > 0 && Reverse && SpeedKmh > 3f) { Notice?.Invoke("STOP THE BUS FIRST"); return false; }
        Select(gear);
        return true;
    }

    /// <summary>The automatic lever: P parks (neutral and the spring brake), R only when stopped, N, D.</summary>
    public bool SelectLever(char lever)
    {
        if (Manual) return false;
        if ((lever == 'R' || lever == 'P') && SpeedKmh > 3f) { Notice?.Invoke(lever == 'R' ? "STOP THE BUS TO SELECT REVERSE" : "STOP THE BUS TO PARK"); return false; }
        AutoLever = lever;
        Select(lever == 'R' ? -1 : lever == 'D' ? Mathf.Max(1, Gear) : 0);
        return true;
    }

    void Select(int gear)
    {
        if (gear == Gear) return;
        Gear = gear;
        shiftTimer = Manual ? 0.32f : 0.25f;      // the clutch is out for a moment: no drive while shifting
    }

    float Top(int gear) => GearTopKmh[Mathf.Clamp(gear, 1, TopGear) - 1] * speedScale;

    static void ConfigureWheel(WheelCollider c)
    {
        c.mass = 110f;                    // a bus wheel with its tyre, rim and drum (inertia that keeps the solver stable)
        c.wheelDampingRate = 0.5f;
        c.suspensionDistance = 0.3f;
        c.forceAppPointDistance = 0f;
        c.suspensionSpring = new JointSpring { spring = 120000f, damper = 9000f, targetPosition = 0.5f };
        var f = c.forwardFriction; f.stiffness = 1.6f; c.forwardFriction = f;
        var s = c.sidewaysFriction; s.stiffness = 1.8f; c.sidewaysFriction = s;
    }

    // ------------------------------------------------------------------ physics

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        float fwdSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        SpeedKmh = Mathf.Abs(fwdSpeed) * 3.6f;

        float throttle = input != null ? input.Throttle : 0f;
        if (FuelSystem.Empty) throttle = 0f;                                   // out of diesel: the engine has nothing to burn
        if (SpeedLimiter.On && SpeedKmh > SpeedLimiter.Kmh) throttle = Mathf.Min(throttle, Mathf.Clamp01((SpeedLimiter.Kmh + 2f - SpeedKmh) * 0.25f));   // speed limiter
        float pedal = input != null ? input.Brake : 0f;
        float steer = input != null ? input.Steer : 0f;
        bool parked = !Manual && AutoLever == 'P';
        // the air system: the compressor runs off the engine; low air holds the spring brake on
        if (AirBar < 7.2f) Compressing = true; else if (AirBar > 8.6f) Compressing = false;
        if (Compressing) AirBar += (0.22f + 0.5f * Mathf.Clamp01(Rpm / RedlineRpm)) * dt;
        HandbrakeOn = (input != null && input.Handbrake) || parked || AirBar < 3f;
        // air brakes: the air reaches the chambers a quarter of a second after the pedal moves (the lag every bus
        // driver allows for), then the pressure follows the pedal; a progressive pedal for fine control near a stop
        float wanted = Mathf.Pow(Mathf.Clamp01(pedal), 1.5f);
        if (wanted > BrakePressure + 0.02f) applyLag += dt; else applyLag = 0f;
        if (applyLag < 0.25f && wanted > BrakePressure) wanted = BrakePressure;
        BrakePressure = Mathf.MoveTowards(BrakePressure, wanted, (wanted > BrakePressure ? brakeApplyRate : brakeReleaseRate) * dt);
        AirBar -= Mathf.Max(0f, BrakePressure - lastPedalAir) * 0.55f; lastPedalAir = BrakePressure;
        AirBar = Mathf.Clamp(AirBar, 0f, 9f);
        float brake = BrakePressure * Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(3f, 4.5f, AirBar));
        Handbrake01 = Mathf.MoveTowards(Handbrake01, HandbrakeOn ? 1f : 0f, (HandbrakeOn ? 3.5f : 2.5f) * dt);
        AirBar -= Mathf.Max(0f, lastHandAir - Handbrake01) * 0.45f; lastHandAir = Handbrake01;     // releasing the spring brake takes air
        if (parked) throttle = Mathf.Min(throttle, 0f);
        if (!Manual && AutoLever == 'N') throttle = 0f;

        ApplyGrip();
        if (shiftTimer > 0f) shiftTimer -= dt;
        if (!Manual && AutoLever == 'D') AutoShift(throttle);
        if (!Manual && (AutoLever == 'N' || AutoLever == 'P') && Gear != 0) Gear = 0;

        // ---- engine speed from the road speed in this gear
        float gearRpm;
        if (Gear > 0) gearRpm = SpeedKmh / Top(Gear) * RedlineRpm;
        else if (Gear < 0) gearRpm = SpeedKmh / reverseTopKmh * RedlineRpm;
        else gearRpm = IdleRpm;

        // ---- drive torque
        float driveTorque = 0f;
        Lugging = false;
        if (throttle > 0.01f && Gear != 0 && shiftTimer <= 0f)
        {
            float top = Gear < 0 ? reverseTopKmh : Top(Gear);
            float limiter = Mathf.Clamp01((1f - SpeedKmh / top) / 0.06f);                 // rev limiter at the top of the gear
            float baseTorque = Gear < 0 ? reverseTorque : GearTorque[Gear - 1];
            float engineRpm = Mathf.Max(gearRpm, 1100f + 300f * throttle);                  // the clutch slips while pulling away
            float curve = TorqueCurve(engineRpm);
            if (Gear >= 3)
            {
                // too high a gear for the speed: the engine labours (this is what makes you change down)
                float lug = Mathf.Clamp01((gearRpm - 450f) / 650f);
                curve *= Mathf.Lerp(0.16f, 1f, lug);
                Lugging = lug < 0.6f;
            }
            driveTorque = baseTorque * torqueScale * curve * throttle * limiter * ConditionFactor() * (Gear < 0 ? -1f : 1f);
        }

        // ---- brakes: service pedal, engine brake when coasting in gear (stronger in low gears), hold when stopped
        float brakeTorque = brake * serviceBrake * brakeScale * Mathf.Lerp(0.8f, 1f, gripScale);
        if (throttle < 0.01f && brake < 0.01f)
        {
            if (SpeedKmh < 1f) brakeTorque = idleHold;
            else if (Gear != 0 && shiftTimer <= 0f) brakeTorque = engineBrake * (Gear > 0 ? 1f + (TopGear - Gear) * 0.3f : 1.5f);
            else brakeTorque = 60f;                                                          // rolling in neutral
        }

        // ---- steering angle shrinks with speed
        float maxAngle = Mathf.Lerp(maxSteerLow, maxSteerHigh, Mathf.Clamp01(SpeedKmh / steerHighSpeedKmh));
        steerAngle = Mathf.MoveTowards(steerAngle, steer * maxAngle, steerRate * dt);

        bool abs = false, skid = false;
        foreach (var w in wheels)
        {
            var c = w.collider;
            c.motorTorque = w.drive && Handbrake01 < 0.5f ? driveTorque : 0f;
            // service brake on every wheel (front-biased); the engine brake and the hold only through the driven wheels
            bool engineOnly = brake <= 0.01f && throttle < 0.01f && SpeedKmh >= 1f;
            float bt = engineOnly ? (w.drive ? brakeTorque : 0f) : brakeTorque * (brake > 0.01f ? (w.steer ? 1.15f : 0.95f) : 1f);
            // ABS: a wheel slipping more than 18 % under braking gets its pressure dumped for a moment
            if (brake > 0.05f && SpeedKmh > 8f && c.GetGroundHit(out var hit) && hit.forwardSlip < -0.18f * Mathf.Max(0.6f, gripScale)) { bt *= 0.35f; abs = true; }
            if (w.handbrake && Handbrake01 > 0.01f)
            {
                bt = Mathf.Max(bt, handbrakeTorque * Handbrake01);
                if (SpeedKmh > 4f && Handbrake01 > 0.6f) skid = true;
            }
            c.brakeTorque = bt;
            if (w.steer) c.steerAngle = steerAngle;
        }
        AbsActive = abs;
        Skidding = skid;

        // rolling resistance and air drag: a bus coasting slows down by itself, faster at speed
        float v = fwdSpeed;
        if (Mathf.Abs(v) > 0.3f)
        {
            float drag = 0.5f * 1.2f * dragArea * v * v + rollingResistance * rb.mass * 9.81f;
            rb.AddForce(-transform.forward * Mathf.Sign(v) * drag, ForceMode.Force);
            DebugDrag = drag;
        }
        DebugDrive = driveTorque; DebugBrake = brakeTorque;

        // ---- rpm for the gauge and the engine sound
        float target;
        if (Gear == 0) target = IdleRpm + throttle * (RedlineRpm - IdleRpm) * 0.92f;        // free revving in neutral
        else
        {
            target = Mathf.Max(IdleRpm, gearRpm);
            if (throttle > 0.01f && gearRpm < 1100f) target = Mathf.Max(target, Mathf.Lerp(IdleRpm, 1300f, throttle));   // clutch slipping
            if (shiftTimer > 0f) target = Mathf.Lerp(target, IdleRpm + 300f, 0.5f);
        }
        if (target > RedlineRpm * 0.98f && throttle > 0.5f) target = RedlineRpm - Mathf.PingPong(Time.time * 900f, 120f);   // bouncing off the limiter
        rpmShown = Mathf.MoveTowards(rpmShown, target, 5000f * dt);
        Rpm = rpmShown;
    }

    /// <summary>Diesel torque: weak below 900 rpm, flat 1100-1800, falling towards the governor.</summary>
    static float TorqueCurve(float rpm)
    {
        if (rpm < 1100f) return Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(600f, 1100f, rpm));
        if (rpm < 1800f) return 1f;
        return Mathf.Lerp(1f, 0.78f, Mathf.InverseLerp(1800f, RedlineRpm, rpm));
    }

    /// <summary>A worn-out bus is down on power and misfires.</summary>
    float ConditionFactor()
    {
        float f = condition >= 50f ? 1f : Mathf.Lerp(0.55f, 1f, condition / 50f);
        if (condition < 25f && Mathf.PerlinNoise(Time.time * 2.3f, 0.7f) < 0.28f) f *= 0.35f;
        return f;
    }

    void AutoShift(float throttle)
    {
        if (Gear < 1) { if (Gear == 0) Gear = 1; return; }
        if (shiftTimer > 0f) return;
        if (Gear < TopGear && SpeedKmh > Top(Gear) * 0.9f) Select(Gear + 1);
        else if (Gear > 1 && SpeedKmh < Top(Gear - 1) * (throttle > 0.95f ? 0.78f : 0.6f)) Select(Gear - 1);   // kick-down at full throttle
    }

    void ApplyGrip()
    {
        float g = gripScale * upgradeGrip;
        if (Mathf.Approximately(appliedGrip, g)) return;
        appliedGrip = g;
        foreach (var w in wheels)
        {
            var f = w.collider.forwardFriction; f.stiffness = 1.6f * g; w.collider.forwardFriction = f;
            var s = w.collider.sidewaysFriction; s.stiffness = 1.8f * g; w.collider.sidewaysFriction = s;
        }
    }

    void Update()
    {
        foreach (var w in wheels)
        {
            if (w.visual == null) continue;
            w.collider.GetWorldPose(out var pos, out var rot);
            w.visual.SetPositionAndRotation(pos, rot);
        }
    }
}
