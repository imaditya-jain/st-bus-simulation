using System;
using UnityEngine;

/// <summary>
/// Driving cameras, cycled with the camera button (or V):
///   Chase    behind and above, follows the bus smoothly with a little look-ahead
///   Near     lower and closer behind, more sense of speed
///   Driver   the driver's seat (right-hand drive); drag to look around
///   Door     outside the front-left door looking back along the bus: for stopping at a bay
///   Top      high above, rotates with the bus: for parking and reversing
/// Dragging an empty part of the screen looks around in every mode; the view returns by itself after a moment.
/// The chase cameras are pulled in if a hill or a building is between them and the bus.
/// </summary>
public class CameraRig : MonoBehaviour
{
    public enum Mode { Chase, Near, Driver, Door, Top }

    public BusInput input;
    public Transform target;
    public Transform cockpitAnchor;
    public Transform sideAnchor;
    public Camera cam;
    public Vector3 chaseOffset = new Vector3(0f, 5f, -13f);
    public float chasePitch = 13f;

    public Mode Current { get; private set; } = Mode.Chase;
    public event Action<Mode> ModeChanged;

    float yaw, lookYaw, lookPitch, lastLook = -10f;
    Vector3 smoothPos;
    bool hasPos;

    public static string Name(Mode m) =>
        m == Mode.Chase ? "CHASE CAMERA" : m == Mode.Near ? "CLOSE CAMERA" : m == Mode.Driver ? "DRIVER VIEW"
        : m == Mode.Door ? "DOOR VIEW" : "TOP VIEW";

    void Awake()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (target != null) yaw = target.eulerAngles.y;
    }

    void OnEnable() { if (input != null) input.CameraCycled += Cycle; }
    void OnDisable() { if (input != null) input.CameraCycled -= Cycle; }

    public void Cycle()
    {
        Current = (Mode)(((int)Current + 1) % 5);
        lookYaw = lookPitch = 0f;
        hasPos = false;
        ModeChanged?.Invoke(Current);
    }

    /// <summary>Called by the HUD while a finger drags across an empty part of the screen (pixels).</summary>
    public void AddLook(Vector2 delta)
    {
        lookYaw += delta.x * 0.18f;
        lookPitch = Mathf.Clamp(lookPitch - delta.y * 0.12f, -25f, 35f);
        lookYaw = Current == Mode.Driver ? Mathf.Clamp(lookYaw, -110f, 110f) : Mathf.Repeat(lookYaw + 180f, 360f) - 180f;
        lastLook = Time.unscaledTime;
    }

    void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.deltaTime;

        // the view drifts back to straight ahead 1.5 s after the finger lifts
        if (Time.unscaledTime - lastLook > 1.5f)
        {
            lookYaw = Mathf.MoveTowardsAngle(lookYaw, 0f, 90f * dt);
            lookPitch = Mathf.MoveTowards(lookPitch, 0f, 40f * dt);
        }
        yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, 1f - Mathf.Exp(-3f * dt));

        switch (Current)
        {
            case Mode.Chase: Follow(13f, 5.0f, chasePitch, 60f, dt); break;
            case Mode.Near: Follow(8.5f, 3.0f, 8f, 64f, dt); break;
            case Mode.Driver:
                cam.fieldOfView = 68f;
                if (cockpitAnchor != null)
                    transform.SetPositionAndRotation(cockpitAnchor.position, cockpitAnchor.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f));
                break;
            case Mode.Door:
                cam.fieldOfView = 58f;
                if (sideAnchor != null)
                    transform.SetPositionAndRotation(sideAnchor.position, sideAnchor.rotation * Quaternion.Euler(lookPitch * 0.5f, lookYaw * 0.5f, 0f));
                break;
            case Mode.Top:
                cam.fieldOfView = 50f;
                var topRot = Quaternion.Euler(72f + lookPitch * 0.3f, yaw + lookYaw, 0f);
                transform.SetPositionAndRotation(target.position + topRot * new Vector3(0f, 0f, -26f), topRot);
                break;
        }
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
}
