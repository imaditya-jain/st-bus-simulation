using System.Collections;
using UnityEngine;

/// <summary>
/// Automated test drive (used by the editor's PlayTest, never in a normal game): puts the bus on the open road, follows the
/// lane with a pure-pursuit steering controller, and measures acceleration, service braking (gentle and full), the spring
/// brake, the streaming of terrain and road (tiles / chunks loaded, worst frame), then writes "PLAYTEST:" lines to the log.
/// </summary>
public class AutoDriver : MonoBehaviour
{
#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if (System.Environment.GetEnvironmentVariable("STBUS_PLAYTEST") != "1" || FindAnyObjectByType<BusController>() == null) return;
        Debug.Log("PLAYTEST: begin");
        // measure the bus alone: no AI traffic in the way
        var tm = FindAnyObjectByType<TrafficManager>(); if (tm != null) tm.gameObject.SetActive(false);
        UnityEditorBridge.Quit = () => UnityEditor.EditorApplication.Exit(0);
        new GameObject("AutoDriver").AddComponent<AutoDriver>();
    }
#endif

    public float startS = 600f;
    BusController bus; BusInput input; RoadPath road; Rigidbody rb;
    float throttle, brake, worstFrame, frames, frameSum;
    bool handbrake, steerOn = true;

    IEnumerator Start()
    {
        bus = FindAnyObjectByType<BusController>(); road = FindAnyObjectByType<RoadPath>();
        input = bus.GetComponent<BusInput>(); rb = bus.GetComponent<Rigidbody>();
        var ui = FindAnyObjectByType<BusUI>(); if (ui != null) ui.enabled = false;
        road.PoseAt(startS, road.LaneLateral(startS, 1, 0), out var p, out var r);
        rb.isKinematic = true;
        bus.transform.SetPositionAndRotation(p + Vector3.up * 0.8f, r);
        yield return new WaitForSeconds(0.5f);
        rb.isKinematic = false;
        yield return new WaitForSeconds(2f);
        Log($"start s={startS:0} tiles={WorldStreamer.Instance?.LoadedTiles} chunks={WorldStreamer.Instance?.LoadedChunks}");

        // acceleration: 0 to 60 km/h (a trace every 2 s)
        float t0 = Time.time; throttle = 1f; float next = 0f;
        while (bus.SpeedKmh < 60f && Time.time - t0 < 33f)
        {
            if (Time.time - t0 >= next) { next += 8f; Trace(); }
            yield return null;
        }
        Log($"0-60 km/h in {Time.time - t0:0.0} s (gear {bus.GearLabel})");
        throttle = 0.6f; yield return new WaitForSeconds(6f);
        // coasting: how fast does it slow down by itself?
        throttle = 0f; float v0 = bus.SpeedKmh; yield return new WaitForSeconds(1f); Trace(); yield return new WaitForSeconds(2f); Trace(); yield return new WaitForSeconds(2f);
        Log($"coasting 5 s: {v0:0} -> {bus.SpeedKmh:0} km/h ({(v0 - bus.SpeedKmh) / 3.6f / 5f:0.00} m/s2)");
        // gentle braking (30 % pedal)
        throttle = 1f; while (bus.SpeedKmh < 55f) yield return null; throttle = 0f;
        v0 = bus.SpeedKmh; brake = 0.3f; t0 = Time.time; float s0 = Dist();
        while (bus.SpeedKmh > 2f && Time.time - t0 < 40f) yield return null;
        Log($"30% brake from {v0:0} km/h: stopped in {Time.time - t0:0.0} s, {Dist() - s0:0} m (mean {v0 / 3.6f / (Time.time - t0):0.00} m/s2)");
        brake = 0f;
        // full braking
        throttle = 1f; t0 = Time.time; while (bus.SpeedKmh < 55f && Time.time - t0 < 60f) yield return null; throttle = 0f;
        v0 = bus.SpeedKmh; brake = 1f; t0 = Time.time; s0 = Dist();
        while (bus.SpeedKmh > 2f && Time.time - t0 < 30f) yield return null;
        Log($"full brake from {v0:0} km/h: stopped in {Time.time - t0:0.0} s, {Dist() - s0:0} m (mean {v0 / 3.6f / Mathf.Max(0.1f, Time.time - t0):0.00} m/s2), ABS seen {absSeen}");
        brake = 0f;
        // spring brake (handbrake) at speed
        throttle = 1f; t0 = Time.time; while (bus.SpeedKmh < 50f && Time.time - t0 < 60f) yield return null; throttle = 0f;
        v0 = bus.SpeedKmh; handbrake = true; t0 = Time.time; s0 = Dist();
        while (bus.SpeedKmh > 2f && Time.time - t0 < 30f) yield return null;
        Log($"handbrake from {v0:0} km/h: stopped in {Time.time - t0:0.0} s, {Dist() - s0:0} m, skid {skidSeen}, heading error {HeadingError():0.0} deg");
        handbrake = false; yield return new WaitForSeconds(1f);
        // a long drive at a steady speed, following the road: streaming and lane keeping
        float sStart = Dist(); t0 = Time.time; float maxLat = 0f; worstFrame = 0f; frames = 0; frameSum = 0f;
        while (Time.time - t0 < 60f && Dist() < road.Length - 900f)
        {
            throttle = bus.SpeedKmh < 62f ? 0.7f : 0f;
            road.Project(bus.transform.position, out float s, out float lat);
            maxLat = Mathf.Max(maxLat, Mathf.Abs(lat - road.LaneLateral(s, 1, 0)));
            yield return null;
        }
        Log($"drove {Dist() - sStart:0} m in {Time.time - t0:0} s, worst lane error {maxLat:0.0} m, tiles={WorldStreamer.Instance?.LoadedTiles} chunks={WorldStreamer.Instance?.LoadedChunks}, " +
            $"frame avg {frameSum / Mathf.Max(1f, frames) * 1000f:0.0} ms worst {worstFrame * 1000f:0} ms, condition {bus.condition:0}");
        Log("done");
        UnityEditorBridge.Quit?.Invoke();
    }

    bool absSeen, skidSeen;

    void Trace()
    {
        road.Project(bus.transform.position, out float s, out float lat);
        int grounded = 0; float slip = 0f, brakeT = 0f;
        foreach (var w in bus.wheels) { if (w.collider.GetGroundHit(out var h)) { grounded++; slip = Mathf.Max(slip, Mathf.Abs(h.forwardSlip)); } brakeT = Mathf.Max(brakeT, w.collider.brakeTorque); }
        var box = bus.GetComponent<BoxCollider>();
        var hits = Physics.OverlapBox(bus.transform.TransformPoint(box.center), box.size * 0.5f + Vector3.one * 0.05f, bus.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        string touching = "";
        foreach (var hcol in hits) if (!hcol.transform.IsChildOf(bus.transform)) touching += hcol.name + "(" + hcol.GetType().Name + ") ";
        Log($"  touching: {touching}");
        foreach (var w in bus.wheels)
            if (w.collider.GetGroundHit(out var gh))
                Log($"    {w.collider.name} on {gh.collider.name} load {gh.force:0} fwdSlip {gh.forwardSlip:0.00} sideSlip {gh.sidewaysSlip:0.00} rpm {w.collider.rpm:0} motor {w.collider.motorTorque:0} brake {w.collider.brakeTorque:0} stiff {w.collider.forwardFriction.stiffness:0.00}");
        Log($"    velocity {rb.linearVelocity.magnitude * 3.6f:0.0} km/h mass {rb.mass:0} drag {rb.linearDamping} com {rb.centerOfMass}");
        Log($"  forces: drag {bus.DebugDrag:0} N, drive {bus.DebugDrive:0} Nm/wheel, brake {bus.DebugBrake:0} Nm, pitch {Mathf.DeltaAngle(0f, bus.transform.eulerAngles.x):0.00} deg, height {bus.transform.position.y:0.0}");
        Log($"  t s={s:0} lat={lat:0.0} (lane {road.LaneLateral(s, 1, 0):0.0}) v={bus.SpeedKmh:0} {bus.GearLabel} rpm={bus.Rpm:0} wheels={grounded}/6 slip={slip:0.00} brakeTq={brakeT:0} up={Vector3.Dot(bus.transform.up, Vector3.up):0.00} pitch={bus.transform.eulerAngles.x:0}");
    }
    float Dist() { road.Project(bus.transform.position, out float s, out _); return s; }
    float HeadingError() { road.Project(bus.transform.position, out float s, out _); return Vector3.Angle(bus.transform.forward, road.DirectionAt(s)); }
    static void Log(string m) => Debug.Log("PLAYTEST: " + m);

    void Update()
    {
        if (Time.frameCount > 20) { worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime); frameSum += Time.unscaledDeltaTime; frames++; }
        absSeen |= bus.AbsActive; skidSeen |= bus.Skidding;
        input.touchThrottle = throttle; input.touchBrake = brake; input.touchHandbrake = handbrake;
        if (!steerOn) return;
        // pure pursuit: aim at a point in our lane 12 m + 0.9 s ahead
        road.Project(bus.transform.position, out float s, out _);
        float look = 12f + bus.SpeedKmh / 3.6f * 0.9f;
        road.PoseAt(s + look, road.LaneLateral(s + look, 1, 0), out var target, out _);
        var local = bus.transform.InverseTransformPoint(target);
        float curvature = 2f * local.x / Mathf.Max(1f, local.sqrMagnitude);
        float angle = Mathf.Atan(curvature * 6.3f) * Mathf.Rad2Deg;
        float maxAngle = Mathf.Lerp(bus.maxSteerLow, bus.maxSteerHigh, Mathf.Clamp01(bus.SpeedKmh / bus.steerHighSpeedKmh));
        input.touchSteer = Mathf.Clamp(angle / Mathf.Max(1f, maxAngle), -1f, 1f);
    }
}

/// <summary>Lets the editor's play test ask to stop (runtime code cannot reference the editor).</summary>
public static class UnityEditorBridge
{
    public static System.Action Quit;
    /// <summary>Video recording (the title screen's background; the editor's MediaEncoder): path, width, height, fps.</summary>
    public static System.Func<string, int, int, int, bool> BeginVideo;
    public static System.Action<Texture2D> AddFrame;
    public static System.Action EndVideo;
}
