using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Buses coming and going at a city bus stand, the way MSRTC depots work: a bus drives in through the gate (keeping left),
/// crosses the yard to the front of its own bay, pulls in nose-first to the platform and stands there; later it reverses
/// out (tail swinging into the yard, reversing alarm), drives forward out of the gate and away along the road, and some
/// minutes later another service comes back to the same bay. Only buses use the stand: ordinary traffic never comes this
/// far (TrafficManager), and these buses never take your bay. They wait whenever your bus is in their way.
/// Set up by StandBuilder with the bays given to the moving buses; runs only while your bus is within 700 m.
/// </summary>
public class StandTraffic : MonoBehaviour
{
    public Transform[] buses;          // the moving buses (built in their bays)
    public float[] bayX;               // each bus's bay, local x
    public int dir = 1;                // -1: the stand lies before the road start, +1: beyond the road end
    public float platformEdge = 57f, gateZ = 4f, halfWidth = 38f;

    enum State { Parked, Leaving, Away, Arriving }
    class Bus
    {
        public Transform t; public float bayX; public State state; public float timer;
        public List<(Vector3 p, Quaternion r, bool rev)> path = new List<(Vector3, Quaternion, bool)>();
        public float along, speed; public AudioSource engine, drive, beep;
    }

    /// <summary>A 3D engine loop for a stand bus (the same Mercedes recordings as your own bus, heard from outside).</summary>
    static AudioSource EngineSource(GameObject on, string clip, float volume)
    {
        var s = on.AddComponent<AudioSource>();
        s.clip = SoundBank.Get(clip); s.loop = true; s.spatialBlend = 1f; s.volume = volume; s.playOnAwake = false;
        s.rolloffMode = AudioRolloffMode.Custom; s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, TrafficFactory.Rolloff());
        s.maxDistance = 80f; s.dopplerLevel = 0.4f; s.priority = 150;
        if (s.clip != null) s.timeSamples = Random.Range(0, s.clip.samples);
        return s;
    }

    readonly List<Bus> list = new List<Bus>();
    RoadPath road;
    Transform player;
    float sleepCheck;
    bool awake = true;

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        var bc = FindAnyObjectByType<BusController>();
        player = bc != null ? bc.transform : null;
        if (road == null || buses == null) { enabled = false; return; }
        for (int k = 0; k < buses.Length; k++)
        {
            if (buses[k] == null) continue;
            var b = new Bus { t = buses[k], bayX = bayX[k], state = State.Parked, timer = Random.Range(25f, 140f) + k * 50f };
            var rb = b.t.GetComponent<Rigidbody>();
            if (rb == null) rb = b.t.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            b.engine = EngineSource(b.t.gameObject, "eng_merc_idle", 0.3f);
            b.drive = EngineSource(b.t.gameObject, "eng_merc_low", 0f);
            b.beep = b.t.gameObject.AddComponent<AudioSource>();
            b.beep.clip = SoundBank.Get("reverse_beep"); b.beep.loop = true; b.beep.spatialBlend = 1f; b.beep.minDistance = 4f; b.beep.maxDistance = 45f;
            b.beep.rolloffMode = AudioRolloffMode.Linear; b.beep.volume = 0.5f;
            list.Add(b);
        }
    }

    Vector3 L(float x, float z) => transform.TransformPoint(new Vector3(x, 0f, dir * z));

    /// <summary>A road point u metres out from the stand, in the lane of traffic going towards (+1) or away from (-1) the stand.</summary>
    Vector3 RoadPoint(float u, bool towardsStand)
    {
        float s = dir < 0 ? u : road.Length - u;
        int travel = dir < 0 ? (towardsStand ? -1 : 1) : (towardsStand ? 1 : -1);
        road.PoseAt(s, road.LaneLateral(s, travel, 0), out var p, out _);
        return p;
    }

    void BuildPath(Bus b, bool leaving)
    {
        b.path.Clear();
        float x = b.bayX, pe = platformEdge;
        float sigma = Mathf.Abs(x) < 0.5f ? 1f : Mathf.Sign(x);
        float swing = Mathf.Clamp(halfWidth - 4f - Mathf.Abs(x), 6f, 15f);
        float enterX = -dir * 2.6f, exitX = dir * 2.6f;         // keep left through the gate
        if (leaving)
        {
            // reverse out: straight back, the tail swinging out into the yard
            Append(b, new[] { L(x, pe - 5.6f), L(x, pe - 13f), L(x + sigma * swing * 0.45f, pe - 20f), L(x + sigma * swing, pe - 23f) }, true);
            // forward: across the yard, out of the gate, away along the road
            var fwd = new List<Vector3> { L(x + sigma * swing, pe - 23f), L(x + sigma * (swing - 8f), pe - 25f), L(exitX * 2f, 22f), L(exitX, gateZ + 2f), L(exitX, gateZ - 6f) };
            for (float u = 14f; u <= 380f; u += 18f) fwd.Add(RoadPoint(u, false));
            Append(b, fwd.ToArray(), false);
        }
        else
        {
            var pts = new List<Vector3>();
            for (float u = 380f; u >= 14f; u -= 18f) pts.Add(RoadPoint(u, true));
            pts.Add(L(enterX, gateZ - 6f)); pts.Add(L(enterX, gateZ + 3f)); pts.Add(L(enterX * 2f + x * 0.3f, 22f));
            pts.Add(L(x, pe - 26f)); pts.Add(L(x, pe - 16f)); pts.Add(L(x, pe - 5.6f));
            Append(b, pts.ToArray(), false);
        }
        b.along = 0f;
    }

    /// <summary>Samples a Catmull-Rom curve through the points every 0.5 m; the bus faces along it (backwards when reversing).</summary>
    static void Append(Bus b, Vector3[] cps, bool reverse)
    {
        var dense = new List<Vector3>();
        for (int k = 0; k < cps.Length - 1; k++)
        {
            Vector3 p0 = cps[Mathf.Max(0, k - 1)], p1 = cps[k], p2 = cps[k + 1], p3 = cps[Mathf.Min(cps.Length - 1, k + 2)];
            int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.5f));
            for (int j = 0; j < steps; j++)
            {
                float t = j / (float)steps, t2 = t * t, t3 = t2 * t;
                dense.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        dense.Add(cps[cps.Length - 1]);
        for (int i = 0; i < dense.Count; i++)
        {
            var d = dense[Mathf.Min(dense.Count - 1, i + 1)] - dense[Mathf.Max(0, i - 1)]; d.y = 0f;
            if (d.sqrMagnitude < 1e-6f) d = b.path.Count > 0 ? b.path[b.path.Count - 1].r * Vector3.forward * (reverse ? -1f : 1f) : Vector3.forward;
            var rot = Quaternion.LookRotation(reverse ? -d : d, Vector3.up);
            b.path.Add((dense[i], rot, reverse));
        }
    }

    void Update()
    {
        if (player != null)
        {
            sleepCheck -= Time.deltaTime;
            if (sleepCheck <= 0f)
            {
                sleepCheck = 1f;
                awake = Vector3.Distance(player.position, transform.position) < 700f;
                foreach (var b in list)
                {
                    if (b.engine.enabled == awake && (!awake || b.engine.isPlaying)) continue;
                    b.engine.enabled = awake; b.drive.enabled = awake; b.beep.enabled = awake;
                    if (awake) { b.engine.Play(); b.drive.Play(); }
                }
            }
            if (!awake) return;                                   // far from this stand: everything waits
        }
        float dt = Time.deltaTime;
        foreach (var b in list)
        {
            switch (b.state)
            {
                case State.Parked:
                    b.engine.pitch = 1f; b.engine.volume = 0.3f; b.drive.volume = 0f;
                    b.timer -= dt;
                    if (b.timer <= 0f && PathClear(b, true)) { BuildPath(b, true); b.state = State.Leaving; b.speed = 0f; }
                    break;
                case State.Away:
                    b.timer -= dt;
                    if (b.timer <= 0f) { BuildPath(b, false); b.state = State.Arriving; b.speed = 6f; SetVisible(b, true); }
                    break;
                default:
                    Drive(b, dt);
                    break;
            }
            bool reversing = b.state == State.Leaving && b.path.Count > 0 && b.path[Mathf.Clamp((int)(b.along / 0.5f), 0, b.path.Count - 1)].rev;
            if (reversing && b.speed > 0.05f) { if (!b.beep.isPlaying) b.beep.Play(); } else if (b.beep.isPlaying) b.beep.Stop();
        }
    }

    void Drive(Bus b, float dt)
    {
        int i = Mathf.Clamp((int)(b.along / 0.5f), 0, b.path.Count - 1);
        var cur = b.path[i];
        bool onRoad = Vector3.Distance(cur.p, transform.position) > 70f;
        float target = cur.rev ? 1.6f : onRoad ? 10f : 4f;
        // slow for the bends, stop at the change from reversing to forward, stop if your bus is in the way
        int look = Mathf.Min(b.path.Count - 1, i + 24);
        float turn = Quaternion.Angle(cur.r, b.path[look].r);
        target = Mathf.Min(target, Mathf.Lerp(target, 2.5f, Mathf.InverseLerp(15f, 70f, turn)));
        if (b.path[look].rev != cur.rev || look == b.path.Count - 1 && b.state == State.Arriving) target = Mathf.Min(target, 0.4f + (look - i) * 0.25f);
        if (!PathClear(b, false)) target = 0f;
        b.speed = Mathf.MoveTowards(b.speed, target, (target < b.speed ? 3.5f : 1.2f) * dt);
        b.along += b.speed * dt;
        int j = Mathf.Clamp((int)(b.along / 0.5f), 0, b.path.Count - 1);
        float f = Mathf.Clamp01(b.along / 0.5f - j);
        var a0 = b.path[j]; var a1 = b.path[Mathf.Min(b.path.Count - 1, j + 1)];
        b.t.SetPositionAndRotation(Vector3.Lerp(a0.p, a1.p, f), Quaternion.Slerp(a0.r, a1.r, f));
        // idle while creeping, the cruise loop (pitched with speed) once it gets going
        float go = Mathf.Clamp01((b.speed - 0.6f) / 3f);
        b.engine.pitch = 1f + b.speed * 0.03f; b.engine.volume = 0.3f * (1f - go);
        b.drive.pitch = 0.78f + b.speed * 0.045f; b.drive.volume = 0.34f * go;
        if (j >= b.path.Count - 1)
        {
            if (b.state == State.Leaving) { b.state = State.Away; b.timer = Random.Range(70f, 160f); SetVisible(b, false); }
            else
            {
                b.state = State.Parked; b.timer = Random.Range(90f, 220f);
                b.engine.PlayOneShot(SoundBank.Get("air_release"), 0.45f);      // parked: the brakes let out with a hiss
            }
        }
    }

    /// <summary>False while your bus stands within a few metres of where this bus is about to go.</summary>
    bool PathClear(Bus b, bool atStart)
    {
        if (player == null) return true;
        int i = Mathf.Clamp((int)(b.along / 0.5f), 0, Mathf.Max(0, b.path.Count - 1));
        if (atStart) return Vector3.Distance(player.position, b.t.position) > 16f || Vector3.Dot(player.position - b.t.position, b.t.forward) > 0f;
        for (int k = i + 4; k < Mathf.Min(b.path.Count, i + 36); k += 4)
            if ((b.path[k].p - player.position).sqrMagnitude < 6.5f * 6.5f) return false;
        return true;
    }

    static void SetVisible(Bus b, bool on)
    {
        foreach (var r in b.t.GetComponentsInChildren<Renderer>()) r.enabled = on;
        foreach (var c in b.t.GetComponentsInChildren<Collider>()) c.enabled = on;
        b.engine.mute = !on; b.drive.mute = !on;
    }
}
