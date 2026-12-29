using UnityEngine;

/// <summary>
/// One AI vehicle. It is kinematic (moved by the TrafficManager along a lane of the road) with a solid collider,
/// so the player's bus cannot drive through it. All thinking happens in TrafficManager.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class TrafficVehicle : MonoBehaviour
{
    public string typeName;
    public float halfLength = 2f;
    public float halfWidth = 0.9f;
    public float cruiseKmh = 60f;
    public int hornKind;                  // 0 car, 1 truck, 2 auto/bike

    [HideInInspector] public int lane;            // lane id (direction and lane number): equal id = same lane
    [HideInInspector] public int dir = 1;         // +1 = with the road (our way), -1 = oncoming
    [HideInInspector] public int laneIndex;       // 0 = outer (slow) lane .. next to the median (overtaking)
    [HideInInspector] public int fromLane;        // lane being left during a lane change
    [HideInInspector] public float laneBlend = 1f;// 0..1 progress of a lane change
    [HideInInspector] public float jitter;        // small sideways offset inside the lane (bikes, autos wander)
    [HideInInspector] public float laneTimer;     // seconds until the next lane-change decision
    [HideInInspector] public float s;             // metres along the road
    [HideInInspector] public float lateral;       // metres right of the centre line
    [HideInInspector] public float cruise;        // m/s, this vehicle's own preferred speed
    [HideInInspector] public float speed;         // m/s, along its lane direction
    [HideInInspector] public float hold;          // seconds to stand still (after a collision)
    [HideInInspector] public float blocked;       // seconds stuck behind something slow
    [HideInInspector] public float hornCooldown;
    [HideInInspector] public Rigidbody rb;
    [HideInInspector] public AudioSource horn;
    [HideInInspector] public AudioSource engine;               // its own engine (TrafficFactory), played only near the listener
    [HideInInspector] public TrafficFactory.EngineSound sound;
    [HideInInspector] public string seats;                     // the seat layout of its shape (Occupants)
    [HideInInspector] public OccupantSet people;
    [HideInInspector] public int seed;                         // its own random number (who a police checkpoint picks)
    [HideInInspector] public int checkedAt;                    // the police checkpoint it has already been checked at (Id), 0 none
    [HideInInspector] public float slowCap = float.MaxValue;   // a speed cap for this step (m/s): crawling through a checkpoint

    public int Dir => dir;
    public bool Active => gameObject.activeSelf;

    float crashCooldown, lastSpeed, load;

    /// <summary>
    /// Engine sound from the vehicle's own speed: pitch from idle to its top speed, a little higher and louder while it
    /// gathers speed (load), quieter when braking. near: within earshot of the listener (otherwise the voice is freed).
    /// </summary>
    public void UpdateEngine(float dt, bool near)
    {
        if (engine == null || engine.clip == null) return;
        if (!near) { if (engine.isPlaying) engine.Stop(); return; }
        if (!engine.isPlaying)
        {
            engine.timeSamples = Random.Range(0, engine.clip.samples);     // never two vehicles in step
            engine.Play();
        }
        float accel = dt > 0f ? (speed - lastSpeed) / dt : 0f;
        lastSpeed = speed;
        load = Mathf.MoveTowards(load, Mathf.Clamp(accel * 0.6f, -0.6f, 1f), dt * 2.5f);
        float kmh = speed * 3.6f;
        float u = Mathf.Clamp01(kmh / Mathf.Max(1f, sound.topKmh));
        // a few gears: the pitch climbs, drops a little at each change, climbs again
        float gears = u * 3f, inGear = gears - Mathf.Floor(gears);
        float p = Mathf.Lerp(sound.pitchLow, sound.pitchHigh, u * 0.55f + inGear * 0.45f * Mathf.Clamp01(kmh / 8f));
        engine.pitch = Mathf.Lerp(engine.pitch, p * (1f + 0.06f * load), 6f * dt);
        engine.volume = sound.volume * Mathf.Clamp(0.75f + 0.25f * u + 0.3f * load, 0.45f, 1.2f);
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.mass = 1500f;
    }

    void Update()
    {
        if (hornCooldown > 0f) hornCooldown -= Time.deltaTime;
        if (crashCooldown > 0f) crashCooldown -= Time.deltaTime;
    }

    void OnCollisionEnter(Collision c)
    {
        var body = c.rigidbody;
        var bus = body != null ? body.GetComponent<BusController>() : null;
        if (bus == null || crashCooldown > 0f) return;
        crashCooldown = 3f;
        hold = 4f;
        speed = 0f;
        if (Time.time < TowService.GraceUntil) return;      // the tow van setting the bus down is not the driver's crash
        TrafficManager.ReportCrash(this, bus);
    }
}
