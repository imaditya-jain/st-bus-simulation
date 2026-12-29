using UnityEngine;

/// <summary>
/// All bus sounds. The engine is a modern Mercedes-Benz six-cylinder diesel (BS6 / Euro VI class), from real recordings
/// of a Mercedes-Benz Citaro G (tools/make_sounds.py): four loops - idle, two cruise speeds and pulling hard - listed with
/// their own engine speed in Resources/Audio/engine_bank.json. They are cross-faded by engine speed with equal-power curves
/// and each is played at (engine rpm / its own rpm), so the firing frequency is right at every speed; the game's
/// 650-2600 rpm is mapped onto the recorded engine's own range (idle to about 1800 rpm). Throttle (load) lifts the level and
/// opens the tone; off throttle the engine drops back to its quieter overrun. Where the listener is sets the mix: in the cab
/// of a front-engine bus the engine is right beside the driver, in a rear-engine coach it is far behind (darker, quieter);
/// outside it is the other way round. Also: the starter when the trip begins, turbo whistle under boost, body rattle with
/// speed and over bumps (strongest in the ordinary Lalpari), tyre roar, air brakes (the hiss on braking, the "pssht" at a
/// stop, the air dryer purging), the spring brake, reversing alarm, door, indicator relay, horn, conductor's bell, stand
/// ambience and wind. The electric Shivai whines instead. Every clip comes from SoundBank (real recordings in
/// Resources/Audio, generated stand-ins only where none exists).
/// </summary>
public class BusAudio : MonoBehaviour
{
    public BusController bus;
    public BusInput input;
    public BusDoors doors;
    public BusIndicators indicators;
    public TripManager trip;

    [Header("Optional overrides (otherwise SoundBank)")]
    public AudioClip engineClip;
    public AudioClip hornClip;

    [Tooltip("1 = open windows, lower = quieter cabin (AC coaches). Set from the chosen bus.")]
    public float cabinNoise = 1f;

    /// <summary>The recorded engine's speed for the game's redline: keeps every loop within a natural pitch range.</summary>
    const float RecordedTopRpm = 1800f;

    struct Layer { public AudioSource src; public float rpm; }
    Layer[] layers = new Layer[0];
    float recordedIdle = 552f;

    AudioSource engine, horn, wind, stand, oneShot, starter;
    AudioSource turbo, whine, reverseBeep, tyres, rattle;
    AudioLowPassFilter engineTone;
    CameraRig rig;
    Rigidbody body;
    bool rearEngine, electric;
    float busPitch = 1f, rattleAmount = 1f, turboAmount = 0.08f;
    float boost, brakeHeld, airUsed, purgeTimer = 60f, releaseCooldown;
    float startFade, hornFade, bump, lastVy;
    bool lastHandbrake, hornHeld;
    int lastGear = 1;
    bool lastDoorOpen, bellOnClose;
    BusStop[] standStops;
    float standTimer, standVolume;

    void Start()
    {
        if (bus == null) bus = GetComponent<BusController>();
        if (input == null) input = GetComponent<BusInput>();
        if (doors == null) doors = GetComponent<BusDoors>();
        if (indicators == null) indicators = GetComponent<BusIndicators>();
        if (trip == null) trip = FindAnyObjectByType<TripManager>();
        body = GetComponent<Rigidbody>();
        rig = FindAnyObjectByType<CameraRig>();

        string id = SessionConfig.BusId ?? "lalpari";
        electric = id == "shivai";
        Character(id);

        // the engine: rpm layers on their own object, behind a low-pass that follows load and where the listener is
        var eng = new GameObject("EngineSound");
        eng.transform.SetParent(transform, false);
        if (engineClip != null) { engine = Loop(engineClip, 0.3f, eng); engine.Play(); }
        else if (!electric)
        {
            var bank = EngineBank.Load();
            recordedIdle = bank.idleRpm;
            layers = new Layer[bank.layers.Length];
            for (int k = 0; k < layers.Length; k++)
            {
                layers[k] = new Layer { src = Loop(SoundBank.Get(bank.layers[k].clip), 0f, eng), rpm = bank.layers[k].rpm };
                layers[k].src.priority = 16;
                // start each loop at a different place, so the layers never line up the same way twice
                if (layers[k].src.clip != null) layers[k].src.timeSamples = Random.Range(0, layers[k].src.clip.samples);
                layers[k].src.Play();
            }
            turbo = Loop(SoundBank.Get("turbo_loop"), 0f, eng); turbo.Play();
        }
        if (electric) { whine = Loop(SoundBank.Get("ev_whine_loop"), 0f, eng); whine.Play(); }
        // an audio filter can only be added next to an AudioSource: after the engine sources
        engineTone = eng.AddComponent<AudioLowPassFilter>();
        if (engineTone != null) engineTone.cutoffFrequency = 2500f;

        reverseBeep = Loop(SoundBank.Get("reverse_beep"), 0.35f);
        tyres = Loop(SoundBank.Get("tyre_loop"), 0f); tyres.Play();
        rattle = Loop(SoundBank.Get("cabin_rattle"), 0f); rattle.Play();
        horn = Loop(hornClip != null ? hornClip : SoundBank.Get("horn_loop"), 0.6f);
        wind = Loop(SoundBank.Get("wind_loop"), 0f); wind.Play();
        stand = Loop(SoundBank.Get("ambience_stand"), 0f); stand.Play();
        oneShot = gameObject.AddComponent<AudioSource>();
        oneShot.spatialBlend = 0f; oneShot.playOnAwake = false; oneShot.priority = 32;
        starter = gameObject.AddComponent<AudioSource>();
        starter.spatialBlend = 0f; starter.playOnAwake = false; starter.priority = 16;

        // the trip begins with the engine being started: the starter, the engine catching, then the idle
        if (!electric && layers.Length > 0)
        {
            starter.PlayOneShot(SoundBank.Get("eng_merc_start"), 0.85f);
            startFade = -1.9f;                                   // the loops come in as the recorded start settles
        }
        else startFade = 1f;

        var all = FindObjectsByType<BusStop>();
        var list = new System.Collections.Generic.List<BusStop>();
        foreach (var s in all) if (!s.villageStop) list.Add(s);
        standStops = list.ToArray();

        if (indicators != null) indicators.BlinkChanged += OnBlink;
        if (trip != null) trip.StopFinished += OnStopFinished;
    }

    /// <summary>Per bus: where the engine is, a slight difference in pitch (bigger engines a little lower), how much the body rattles, how much turbo.</summary>
    void Character(string id)
    {
        switch (id)
        {
            case "hirkani": rearEngine = false; busPitch = 1.02f; rattleAmount = 0.65f; turboAmount = 0.07f; break;
            case "shivshahi": rearEngine = true; busPitch = 0.98f; rattleAmount = 0.35f; turboAmount = 0.09f; break;
            case "shayanyaan": rearEngine = true; busPitch = 0.95f; rattleAmount = 0.3f; turboAmount = 0.1f; break;
            case "shivneri": case "volvo": rearEngine = true; busPitch = 0.93f; rattleAmount = 0.18f; turboAmount = 0.12f; break;
            case "shivai": rearEngine = true; busPitch = 1f; rattleAmount = 0.3f; turboAmount = 0f; break;
            default: rearEngine = false; busPitch = 1f; rattleAmount = 1f; turboAmount = 0.06f; break;     // Lalpari
        }
    }

    void OnDestroy()
    {
        if (indicators != null) indicators.BlinkChanged -= OnBlink;
        if (trip != null) trip.StopFinished -= OnStopFinished;
    }

    AudioSource Loop(AudioClip clip, float volume, GameObject on = null)
    {
        var s = (on != null ? on : gameObject).AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.spatialBlend = 0f; s.volume = volume; s.playOnAwake = false;
        return s;
    }

    void OnBlink(bool on) { oneShot.PlayOneShot(SoundBank.Get(on ? "tick" : "tock"), 0.55f); }
    void OnStopFinished() { bellOnClose = true; }

    /// <summary>True when the camera is inside the bus (the driver's seat, a passenger seat).</summary>
    bool Inside => rig != null && rig.Interior;

    void Update()
    {
        if (bus == null) return;

        Engine();
        AirSystem();
        Body();

        // Horn (held): the blast loops while held; a very short ramp in and a short fade out, so it never clicks
        bool h = input != null && input.Horn;
        if (h && !hornHeld && !horn.isPlaying) { horn.volume = 0f; horn.Play(); }
        hornHeld = h;
        hornFade = Mathf.MoveTowards(hornFade, h ? 1f : 0f, Time.deltaTime / (h ? 0.012f : 0.07f));
        horn.volume = 0.65f * hornFade;
        if (!h && hornFade <= 0f && horn.isPlaying) horn.Stop();

        // Gear changes: a manual box clunks, the automatic only nudges
        if (bus.Gear != lastGear)
        {
            oneShot.PlayOneShot(SoundBank.Get("gear_thunk"), bus.Manual ? 0.55f : 0.18f);
            lastGear = bus.Gear;
        }

        // Door sounds, and the conductor's bell once the door shuts after a stop
        if (doors != null && doors.IsOpen != lastDoorOpen)
        {
            lastDoorOpen = doors.IsOpen;
            oneShot.PlayOneShot(SoundBank.Get(lastDoorOpen ? "door_open" : "door_close"), 0.75f);
            if (!lastDoorOpen && bellOnClose)
            {
                bellOnClose = false;
                StartCoroutine(RingBell());
            }
        }

        // Wind grows with speed
        wind.volume = Mathf.Lerp(wind.volume, 0.10f * cabinNoise * Mathf.Clamp01((bus.SpeedKmh - 30f) / 70f), 3f * Time.deltaTime);

        // Crowd ambience near a big stand (checked 4 times a second)
        standTimer -= Time.deltaTime;
        if (standTimer <= 0f)
        {
            standTimer = 0.25f;
            float best = float.MaxValue;
            foreach (var s in standStops) best = Mathf.Min(best, Vector3.Distance(transform.position, s.transform.position));
            standVolume = 0.18f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 90f, best)));
        }
        stand.volume = Mathf.Lerp(stand.volume, standVolume * Mathf.Lerp(1f, cabinNoise, 0.7f), 3f * Time.deltaTime);
    }

    /// <summary>The game's engine speed in the recorded engine's terms (idle to idle, redline to RecordedTopRpm).</summary>
    float RecordedRpm(float gameRpm)
    {
        float u = (gameRpm - BusController.IdleRpm) / (BusController.RedlineRpm - BusController.IdleRpm);
        return recordedIdle + Mathf.Max(-0.2f, u) * (RecordedTopRpm - recordedIdle);
    }

    void Engine()
    {
        float dt = Time.deltaTime;
        float throttle = input != null ? Mathf.Clamp01(input.Throttle) : 0f;
        bool inside = Inside;
        float load = Mathf.Clamp01(throttle * (bus.Gear != 0 ? 1f : 0.45f));
        float r = RecordedRpm(Mathf.Max(bus.Rpm, 450f));
        float rpm01 = Mathf.Clamp01((r - recordedIdle) / (RecordedTopRpm - recordedIdle));

        // where the listener is: close to the engine or far from it, and through how much of the body
        bool near = inside != rearEngine;                    // in the cab of a front-engine bus, or outside behind a rear-engine one
        float place = near ? 1f : inside ? 0.55f : 0.8f;
        float cabin = inside ? Mathf.Lerp(1f, cabinNoise, 0.6f) : 1f;
        float openTone = Mathf.Clamp01(load * 0.65f + rpm01 * 0.35f);
        float cutoff = near ? Mathf.Lerp(2600f, 11000f, openTone) : inside ? Mathf.Lerp(700f, 2000f, openTone) : Mathf.Lerp(1600f, 6500f, openTone);
        if (inside) cutoff *= Mathf.Lerp(0.6f, 1f, cabinNoise);
        if (engineTone != null) engineTone.cutoffFrequency = Mathf.Lerp(engineTone.cutoffFrequency, cutoff, 5f * dt);

        // the starter: loops fade in under the end of the recorded start
        startFade = Mathf.MoveTowards(startFade, 1f, dt / 0.9f);
        float started = Mathf.Clamp01(startFade);

        if (engine != null)
        {
            engine.pitch = Mathf.Lerp(engine.pitch, 0.95f + rpm01 * 0.9f, 6f * dt);
            engine.volume = (0.32f + 0.25f * throttle) * cabin * place;
        }
        if (layers.Length > 0)
        {
            // louder with speed and load; on the overrun (in gear, off throttle, above idle) quieter and smoother
            float overrun = bus.Gear != 0 && throttle < 0.05f ? Mathf.Clamp01((r - recordedIdle * 1.3f) / 400f) : 0f;
            float level = Mathf.Lerp(0.42f, 0.8f, rpm01) * Mathf.Lerp(0.82f, 1.15f, load) * Mathf.Lerp(1f, 0.7f, overrun);
            level *= cabin * place * started;
            for (int k = 0; k < layers.Length; k++)
            {
                float w;
                if (layers.Length == 1) w = 1f;
                else if (k == 0) w = r <= layers[0].rpm ? 1f : Mathf.Cos(Mathf.Clamp01((r - layers[0].rpm) / (layers[1].rpm - layers[0].rpm)) * Mathf.PI * 0.5f);
                else if (k == layers.Length - 1) w = r >= layers[k].rpm ? 1f : Mathf.Sin(Mathf.Clamp01((r - layers[k - 1].rpm) / (layers[k].rpm - layers[k - 1].rpm)) * Mathf.PI * 0.5f);
                else if (r < layers[k].rpm) w = Mathf.Sin(Mathf.Clamp01((r - layers[k - 1].rpm) / (layers[k].rpm - layers[k - 1].rpm)) * Mathf.PI * 0.5f);
                else w = Mathf.Cos(Mathf.Clamp01((r - layers[k].rpm) / (layers[k + 1].rpm - layers[k].rpm)) * Mathf.PI * 0.5f);
                var src = layers[k].src;
                src.pitch = Mathf.Clamp(r / layers[k].rpm, 0.55f, 1.8f) * busPitch;
                src.volume = Mathf.Lerp(src.volume, w * level, 12f * dt);
            }
            // turbo: spools up with load at speed, a little more on the big coaches
            float want = load * Mathf.InverseLerp(900f, 1500f, r);
            boost = Mathf.MoveTowards(boost, want, (want > boost ? 0.8f : 1.6f) * dt);
            turbo.pitch = 0.6f + boost * 0.85f;
            turbo.volume = boost * turboAmount * cabin * (near ? 1f : 0.7f) * started;
        }
        if (whine != null)
        {
            float v = Mathf.Abs(bus.SpeedKmh);
            whine.pitch = 0.35f + v / 80f * 1.4f;
            whine.volume = (0.04f + 0.18f * throttle) * Mathf.Clamp01(v / 6f) * cabin + 0.02f;
        }
        // tyres on the road: the roar of a coach on the highway, louder and brighter with speed
        float sp = Mathf.Abs(bus.SpeedKmh);
        tyres.volume = Mathf.Lerp(tyres.volume, Mathf.Clamp01(sp / 75f) * (inside ? 0.16f * Mathf.Lerp(0.7f, 1f, cabinNoise) : 0.22f), 3f * dt);
        tyres.pitch = 0.85f + Mathf.Clamp01(sp / 90f) * 0.3f;
        // reversing alarm
        bool rev = bus.Reverse;
        if (rev && !reverseBeep.isPlaying) reverseBeep.Play(); else if (!rev && reverseBeep.isPlaying) reverseBeep.Stop();
    }

    /// <summary>The body: rattles with speed (windows, panels, seats) and kicks up on every bump.</summary>
    void Body()
    {
        float dt = Mathf.Max(1e-4f, Time.deltaTime);
        if (body != null)
        {
            float vy = body.linearVelocity.y;
            float jolt = Mathf.Abs(vy - lastVy) / dt;              // vertical acceleration, m/s2
            lastVy = vy;
            if (jolt > 4f) bump = Mathf.Max(bump, Mathf.Clamp01((jolt - 4f) / 14f));
        }
        bump = Mathf.MoveTowards(bump, 0f, dt * 1.8f);
        float sp = Mathf.Abs(bus.SpeedKmh);
        float want = rattleAmount * (Mathf.Clamp01(sp / 55f) * 0.16f + bump * 0.35f) * (Inside ? 1f : 0.35f);
        rattle.volume = Mathf.Lerp(rattle.volume, want, 8f * dt);
        rattle.pitch = 0.92f + Mathf.Clamp01(sp / 80f) * 0.16f;
    }

    /// <summary>The air brakes and the compressor: hiss on applying, "pssht" when released at a stop, the dryer purge.</summary>
    void AirSystem()
    {
        float dt = Time.deltaTime;
        float brake = input != null ? input.Brake : 0f;
        float cabin = Inside ? Mathf.Lerp(1f, cabinNoise, 0.5f) : 1f;
        releaseCooldown -= dt;
        // the hiss only when the brakes really bite (a firm press while moving), not at every touch of the pedal
        if (brake > 0.45f && brakeHeld <= 0f && bus.SpeedKmh > 8f) { oneShot.PlayOneShot(SoundBank.Get("air_apply"), (0.12f + 0.18f * brake) * cabin); airUsed += 1f; }
        if (brake > 0.2f) brakeHeld += dt;
        else
        {
            if (brakeHeld > 0.5f && bus.SpeedKmh < 12f && releaseCooldown <= 0f)
            {
                oneShot.PlayOneShot(SoundBank.Get("air_release"), 0.6f * cabin);   // the classic bus-stop "pssht"
                releaseCooldown = 2f; airUsed += 2f;
            }
            brakeHeld = 0f;
        }
        // (the dryer's purge, now and then while standing, was taken out: heard without any braking it was needless)
        bool hb = bus.HandbrakeOn;
        if (hb != lastHandbrake)
        {
            if (Time.timeSinceLevelLoad > 1.5f) oneShot.PlayOneShot(SoundBank.Get(hb ? "spring_on" : "spring_off"), 0.5f * cabin);   // not for the parked start
            lastHandbrake = hb;
        }
    }

    System.Collections.IEnumerator RingBell()
    {
        yield return new WaitForSeconds(0.4f);
        oneShot.PlayOneShot(SoundBank.Get("bell"), 0.8f);
    }
}

/// <summary>
/// The engine loops and the engine speed each was recorded at (Resources/Audio/engine_bank.json, written by
/// tools/make_sounds.py). Without the file, the generated stand-in layers are used.
/// </summary>
public static class EngineBank
{
    [System.Serializable] public class Entry { public string clip; public float rpm; }
    [System.Serializable] public class Bank { public string engine; public float idle_rpm; public Entry[] layers; }

    public struct Info { public float idleRpm; public Entry[] layers; }

    public static Info Load()
    {
        var txt = Resources.Load<TextAsset>("Audio/engine_bank");
        if (txt != null)
        {
            var b = JsonUtility.FromJson<Bank>(txt.text);
            if (b != null && b.layers != null && b.layers.Length > 0) return new Info { idleRpm = b.idle_rpm, layers = b.layers };
        }
        var L = SoundBank.LayerRpm;
        return new Info
        {
            idleRpm = L[0],
            layers = new[] { new Entry { clip = "engine_front_idle", rpm = L[0] }, new Entry { clip = "engine_front_mid", rpm = L[1] }, new Entry { clip = "engine_front_high", rpm = L[2] } },
        };
    }
}
