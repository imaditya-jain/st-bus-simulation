using System;
using UnityEngine;

/// <summary>
/// Driving cameras, picked from the camera menu (or cycled with V):
///   Chase      behind and above, follows smoothly with a little look-ahead
///   Near       lower and closer behind, more sense of speed
///   Driver     the driver's seat (right-hand drive): high eye, low dashboard, the road wide open in front.
///              The head leans a little with braking and cornering
///   Bumper     low on the front bumper
///   Passenger  in the aisle among the seated passengers, looking forward
///   Door       outside the front-left door looking back along the bus: for stopping at a bay
///   Reverse    on the roof at the back, looking down behind the bus: for reversing into a bay
///   Top        high above, rotates with the bus: for parking
///   TV         roadside cameras that the bus drives past, zooming to keep it framed
/// Dragging an empty part of the screen looks around; the view returns by itself after a moment.
/// The chase cameras are pulled in if a hill or a building is between them and the bus.
/// </summary>
public class CameraRig : MonoBehaviour
{
    public enum Mode { Chase, Near, Driver, Bumper, Passenger, Door, Reverse, Top, Tv }
    public const int ModeCount = 9;

    public BusInput input;
    public Transform target;
    public Transform cockpitAnchor;           // kept for old scenes; the positions below are used
    public Transform sideAnchor;
    public Camera cam;
    public float chasePitch = 13f;
    /// <summary>The driver figure, hidden while you look through his eyes.</summary>
    [System.NonSerialized] public GameObject driverModel;

    // eye positions in the bus's local space (+z forward, +x right; the driver sits on the right)
    static readonly Vector3 DriverEye = new Vector3(0.55f, 2.40f, 4.08f);
    /// <summary>The driver's eye for the body the bus wears (BusSkin: a coach's own driver's seat), or null for the box bus's.</summary>
    public static Vector3? EyeOverride;
    /// <summary>The driver's eyes in the bus's frame (the body's own seat, else the box bus's).</summary>
    public static Vector3 DriverEyeLocal => EyeOverride ?? DriverEye;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetEye() { EyeOverride = null; }
    static readonly Vector3 BumperEye = new Vector3(0f, 1.25f, 5.65f);
    static readonly Vector3 PassengerEye = new Vector3(0.18f, 2.42f, -3.9f);
    static readonly Vector3 DoorEye = new Vector3(-1.62f, 2.3f, 4.75f);
    static readonly Vector3 ReverseEye = new Vector3(0f, 3.4f, -5.5f);

    public Mode Current { get; private set; } = Mode.Chase;
    /// <summary>Set by the HUD while a finger turns the steering wheel: no looking around then.</summary>
    [System.NonSerialized] public bool SuppressLook;
    public event Action<Mode> ModeChanged;

    float yaw, yawVel, lookYaw, lookPitch, lastLook = -10f;
    Quaternion mountedRot; bool hasMounted;
    Vector3 smoothPos, lastVel, lean;
    bool hasPos;
    Rigidbody body;
    RoadPath road;
    Vector3 tvPos;
    float tvS;
    int tvSide = 1;
    bool tvPlaced;

    public static string Name(Mode m)
    {
        switch (m)
        {
            case Mode.Chase: return "CHASE CAMERA";
            case Mode.Near: return "CLOSE CAMERA";
            case Mode.Driver: return "DRIVER VIEW";
            case Mode.Bumper: return "BUMPER CAMERA";
            case Mode.Passenger: return "PASSENGER VIEW";
            case Mode.Door: return "DOOR VIEW";
            case Mode.Reverse: return "REVERSE CAMERA";
            case Mode.Top: return "TOP VIEW";
            default: return "TV CAMERA";
        }
    }

    public static string ShortName(Mode m)
    {
        switch (m)
        {
            case Mode.Chase: return "CHASE";
            case Mode.Near: return "CLOSE";
            case Mode.Driver: return "DRIVER";
            case Mode.Bumper: return "BUMPER";
            case Mode.Passenger: return "CABIN";
            case Mode.Door: return "DOOR";
            case Mode.Reverse: return "REVERSE";
            case Mode.Top: return "TOP";
            default: return "TV";
        }
    }

    public static string IconFor(Mode m)
    {
        switch (m)
        {
            case Mode.Chase: return Ic.Movie;
            case Mode.Near: return Ic.Video;
            case Mode.Driver: return Ic.Eye;
            case Mode.Bumper: return Ic.Car;
            case Mode.Passenger: return Ic.Seat;
            case Mode.Door: return Ic.Door;
            case Mode.Reverse: return Ic.Swap;
            case Mode.Top: return Ic.Rotate;
            default: return Ic.Tv;
        }
    }

    void Awake()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (target != null) { yaw = target.eulerAngles.y; body = target.GetComponent<Rigidbody>(); }
        road = FindAnyObjectByType<RoadPath>();
        int saved = PlayerPrefs.GetInt("cam_mode", 0);
        if (saved >= 0 && saved < ModeCount) Current = (Mode)saved;
    }

    void OnEnable() { if (input != null) input.CameraCycled += Cycle; }
    void OnDisable() { if (input != null) input.CameraCycled -= Cycle; }

    public void Cycle() => SetMode((Mode)(((int)Current + 1) % ModeCount));

    public void SetMode(Mode m)
    {
        Current = m;
        lookYaw = lookPitch = 0f;
        hasPos = false; hasMounted = false;
        tvPlaced = false;
        PlayerPrefs.SetInt("cam_mode", (int)m);
        ModeChanged?.Invoke(Current);
    }

    public bool Interior => Current == Mode.Driver || Current == Mode.Passenger;
    static float Fx => GameSettings.FovExtra;

    /// <summary>Called by the HUD while a finger drags across an empty part of the screen (pixels).</summary>
    public void AddLook(Vector2 delta)
    {
        if (Current == Mode.Tv || SuppressLook || !GameSettings.LookAround) return;
        if (delta.sqrMagnitude < 4f) return;                   // ignore tiny finger movements
        lookYaw += delta.x * 0.18f;
        lookPitch = Mathf.Clamp(lookPitch - delta.y * 0.12f, -25f, 35f);
        float limit = Current == Mode.Driver ? 120f : Current == Mode.Passenger ? 160f : Current == Mode.Bumper ? 90f : Current == Mode.Reverse ? 60f : 999f;
        lookYaw = limit < 999f ? Mathf.Clamp(lookYaw, -limit, limit) : Mathf.Repeat(lookYaw + 180f, 360f) - 180f;
        lastLook = Time.unscaledTime;
    }

    void LateUpdate()
    {
        if (target == null) return;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        // the view drifts back to straight ahead 1.5 s after the finger lifts
        if (Time.unscaledTime - lastLook > 1.5f)
        {
            lookYaw = Mathf.MoveTowardsAngle(lookYaw, 0f, 90f * dt);
            lookPitch = Mathf.MoveTowards(lookPitch, 0f, 40f * dt);
        }
        // the chase camera follows where the bus is going (its velocity) more than where its nose points, critically damped,
        // so quick steering corrections do not swing the view
        float heading = target.eulerAngles.y;
        if (body != null)
        {
            var v = body.linearVelocity; v.y = 0f;
            if (v.magnitude > 2f && Vector3.Dot(v, target.forward) > 0f)
                heading = Mathf.LerpAngle(heading, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, Mathf.InverseLerp(2f, 8f, v.magnitude) * 0.6f);
        }
        yaw = Mathf.SmoothDampAngle(yaw, heading, ref yawVel, 0.32f, 400f, dt);
        UpdateLean(dt);
        // the near plane as far out as each view allows (it had been 5-10 cm: with a 1.5 km far plane the depth buffer ran out
        // of precision and the road markings and the vehicles' panels flickered in the distance); the cab's nearest
        // things (the wheel, the hands) are 45 cm from the eyes
        cam.nearClipPlane = Interior ? 0.15f : 0.3f;
        if (cullVersion != GameSettings.Version) { cullVersion = GameSettings.Version; FarCulling(); }
        if (driverModel != null && driverModel.activeSelf == (Current == Mode.Driver)) driverModel.SetActive(Current != Mode.Driver);

        switch (Current)
        {
            // Settings > View width adds to every view's field of view (wide by default, like the big truck and bus sims)
            case Mode.Chase: Follow(14.5f, 5.4f, chasePitch, 60f + Fx, dt); break;
            case Mode.Near: Follow(9f, 3.2f, 8f, 64f + Fx, dt); break;
            // the driver's seat: wide (68 degrees tall, about 115 across on a 19.5:9 phone), a little back from the glass so
            // the pillars, the side windows and the roof edge frame the road as they do from a real driver's seat
            // with the cab drawn (Cockpit) the view tips down a little more, so the top of the wheel, the hands and the
            // instruments sit along the bottom of the picture as from a real driver's seat
            case Mode.Driver: Mounted((EyeOverride ?? DriverEye) + lean, Cockpit.Available ? 9f : 5.5f, 0f, (Cockpit.Available ? 64f : 68f) + Fx, 1f); break;
            case Mode.Bumper: Mounted(BumperEye, 1.5f, 0f, 62f + Fx, 1f); break;
            case Mode.Passenger: Mounted(PassengerEye + lean * 0.6f, 9f, 0f, 64f + Fx, 1f); break;
            case Mode.Door: Mounted(DoorEye, 8f, 172f, 58f + Fx, 0.5f); break;
            case Mode.Reverse: Mounted(ReverseEye, 30f, 180f, 72f + Fx * 0.5f, 0.6f); break;
            case Mode.Top:
                cam.fieldOfView = 50f;
                var topRot = Quaternion.Euler(72f + lookPitch * 0.3f, yaw + lookYaw, 0f);
                transform.SetPositionAndRotation(target.position + topRot * new Vector3(0f, 0f, -26f), topRot);
                break;
            case Mode.Tv: TvCamera(dt); break;
        }
    }

    /// <summary>A camera fixed to the bus at a local position, with a pitch and yaw, and finger look-around.</summary>
    void Mounted(Vector3 local, float pitch, float yawOffset, float fov, float lookScale)
    {
        cam.fieldOfView = fov;
        // a seated driver keeps the head level: the horizon never tilts with the body's roll (a tilted view on a phone looks
        // like the camera has slipped), half the pitch on hills reaches the eyes, and the suspension's jiggle is filtered out
        var up = Vector3.up;
        var steady = Quaternion.LookRotation(Vector3.Slerp(new Vector3(target.forward.x, 0f, target.forward.z).normalized, target.forward, 0.5f), up);
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        mountedRot = hasMounted ? Quaternion.Slerp(mountedRot, steady, 1f - Mathf.Exp(-18f * dt)) : steady;
        hasMounted = true;
        var rot = mountedRot * Quaternion.Euler(pitch + lookPitch * lookScale, yawOffset + lookYaw * lookScale, 0f);
        transform.SetPositionAndRotation(target.TransformPoint(local), rot);
    }

    /// <summary>The driver's head moves a few centimetres with braking, accelerating and cornering.</summary>
    int cullVersion = -1;

    /// <summary>A 7 km far plane for the hills on the horizon (FarTerrain's layer); everything else is drawn to
    /// GameSettings.ViewDistance (1.1 km on Medium, shorter when AdaptiveQuality finds the CPU short; it had been 2.4 km),
    /// copied again whenever the settings change.</summary>
    void FarCulling()
    {
        cam.farClipPlane = 7000f;
        var d = new float[32];
        float view = GameSettings.ViewDistance;
        for (int i = 0; i < 32; i++) d[i] = view;
        d[FarTerrain.Layer] = 0f;                       // 0: the camera's own far plane
        cam.layerCullDistances = d;
    }

    void UpdateLean(float dt)
    {
        if (body == null) return;
        var v = body.linearVelocity;
        var a = (v - lastVel) / dt;
        lastVel = v;
        float side = Vector3.Dot(a, target.right), fwd = Vector3.Dot(a, target.forward);
        var wanted = new Vector3(Mathf.Clamp(-side * 0.005f, -0.04f, 0.04f), 0f, Mathf.Clamp(-fwd * 0.005f, -0.05f, 0.05f));
        lean = Vector3.Lerp(lean, wanted, 1f - Mathf.Exp(-4f * dt));
    }

    void Follow(float distance, float height, float pitch, float fov, float dt)
    {
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 4f * dt);
        var rot = Quaternion.Euler(pitch + lookPitch, yaw + lookYaw, 0f);
        var focus = target.position + Vector3.up * 1.6f + target.forward * 2f;           // a little look-ahead
        var wanted = focus + rot * new Vector3(0f, 0f, -distance) + Vector3.up * (height - 1.6f);

        // keep the camera on our side of hills and stand roofs
        var from = target.position + Vector3.up * 3.6f;
        var dir = wanted - from;
        if (Physics.SphereCast(from, 0.3f, dir.normalized, out var hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore)
            && hit.rigidbody == null)
            wanted = hit.point + hit.normal * 0.4f;

        smoothPos = hasPos ? Vector3.Lerp(smoothPos, wanted, 1f - Mathf.Exp(-10f * dt)) : wanted;
        hasPos = true;
        transform.position = smoothPos;
        transform.rotation = Quaternion.LookRotation(focus - smoothPos, Vector3.up);
    }

    /// <summary>Roadside cameras ahead of the bus; a new one is set up once the bus has gone past.</summary>
    void TvCamera(float dt)
    {
        if (road == null || road.Length <= 0f) { Follow(18f, 7f, 16f, 50f, dt); return; }
        road.Project(target.position, out float s, out _);
        int dir = Vector3.Dot(target.forward, road.DirectionAt(Mathf.Clamp(s, 0f, road.Length))) >= 0f ? 1 : -1;
        if (!tvPlaced || (tvS - s) * dir < -30f || Mathf.Abs(tvS - s) > 190f)
        {
            tvS = Mathf.Clamp(s + dir * UnityEngine.Random.Range(70f, 120f), 2f, road.Length - 2f);
            tvSide = -tvSide;
            float lateral = tvSide * (road.HalfWidthAt(tvS) + UnityEngine.Random.Range(4f, 9f));
            road.PoseAt(tvS, lateral, out var p, out _);
            if (Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 140f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null)
                p.y = hit.point.y;
            tvPos = p + Vector3.up * UnityEngine.Random.Range(1.3f, 4.5f);
            tvPlaced = true;
        }
        var look = target.position + Vector3.up * 1.7f;
        float dist = Vector3.Distance(tvPos, look);
        transform.SetPositionAndRotation(tvPos, Quaternion.LookRotation(look - tvPos, Vector3.up));
        cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(10f / Mathf.Max(dist, 1f)) * Mathf.Rad2Deg, 9f, 62f);   // zoom keeps the bus framed
    }
}
