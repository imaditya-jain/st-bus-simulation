using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Waypoint traffic on the highway: cars, trucks, autos, bikes and tractors in both directions (India: keep left).
/// On four- and six-lane roads trucks and slow vehicles keep to the outer lane, faster cars use the lanes next to
/// the median and change lanes to overtake; expressways have no two-wheelers, autos or tractors.
/// A fixed pool is reused, never destroyed. Vehicles keep a safe gap to the one in front and to the player's bus,
/// leave gaps wide enough to overtake, honk when stuck, and thin out at night with more trucks.
/// The player's bus is an obstacle in whichever lane it overlaps, so oncoming traffic brakes if you overtake.
/// </summary>
public class TrafficManager : MonoBehaviour
{
    public BusController bus;
    public RoadPath road;
    WorldStreamer ws;                 // the route's spec: roundabouts
    public TrafficFactory factory;

    [Header("Density")]
    public int maxActiveDay = 22;               // plan: 15-25 near the bus
    public int maxActiveNight = 8;
    public float minSpawnGap = 45f;             // metres between vehicles in one lane, plus 0-45 random, so there are overtaking gaps
    public float aheadRange = 520f;
    public float behindRange = 260f;

    [Header("Lanes")]
    public float laneOffset = 1.75f;            // centre of each 3.5 m lane

    public static int Crashes { get; private set; }
    public static event Action<TrafficVehicle> Crashed;
    public int ActiveCount => active.Count;

    public static void ReportCrash(TrafficVehicle v, BusController b)
    {
        Crashes++;
        Crashed?.Invoke(v);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Crashes = 0; Crashed = null; lastHonk = -10f;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => { Crashes = 0; };   // crashes are counted per trip
    }

    static readonly string[] Names = { "car", "truck", "auto", "bike", "tractor", "bus" };
    static readonly int[] PoolSize = { 17, 9, 8, 10, 3, 6 };    // (cars, autos and bikes also serve the city streets: StreetTraffic)
    static readonly float[] DayMix = { 0.35f, 0.14f, 0.14f, 0.21f, 0.07f, 0.09f };
    static readonly float[] NightMix = { 0.24f, 0.48f, 0.03f, 0.11f, 0f, 0.14f };   // the night coaches and sleepers

    readonly List<TrafficVehicle> pool = new List<TrafficVehicle>();
    readonly List<TrafficVehicle> active = new List<TrafficVehicle>();
    /// <summary>The vehicles on the road now (missions and rules read them).</summary>
    public IReadOnlyList<TrafficVehicle> Active => active;
    readonly List<TrafficVehicle> toRetire = new List<TrafficVehicle>();
    float busS, busLat, busAlong;
    float tick;
    bool wasNight;
    static float lastHonk = -10f;
    const float BusHalfLength = 5.25f, BusHalfWidth = 1.25f;
    const float StandGap = 55f;          // metres at each end of the road (the stand approach) kept free of traffic

    // ------------------------------------------------------------------ setup

    void Start()
    {
        if (bus == null) bus = FindAnyObjectByType<BusController>();
        if (road == null) road = FindAnyObjectByType<RoadPath>();
        if (factory == null) factory = FindAnyObjectByType<TrafficFactory>();
        if (road == null || bus == null || factory == null) { Debug.LogError("TrafficManager needs a bus, a RoadPath and a TrafficFactory."); enabled = false; return; }
        var worldStreamer = FindAnyObjectByType<WorldStreamer>();
        ws = worldStreamer;
        expressway = worldStreamer != null && worldStreamer.spec != null && worldStreamer.spec.expressway;

        float level = GameSettings.TrafficMultiplier;                       // Settings > Traffic
        maxActiveDay = Mathf.RoundToInt(maxActiveDay * GameSettings.TrafficScale * level);
        maxActiveNight = Mathf.RoundToInt(maxActiveNight * GameSettings.TrafficScale * level);
        if (level > 0f) { maxActiveDay = Mathf.Max(4, maxActiveDay); maxActiveNight = Mathf.Max(3, maxActiveNight); }
        factory.Init();
        for (int t = 0; t < Names.Length; t++)
            for (int i = 0; i < PoolSize[t]; i++)
            {
                var v = factory.Create(Names[t]);
                v.transform.SetParent(transform, false);
                v.gameObject.SetActive(false);
                pool.Add(v);
            }

        wasNight = NightNow();
        factory.SetNight(wasNight);
        street = FindAnyObjectByType<StreetTraffic>();
        UpdateBus();
        int target = TargetCount();
        for (int i = 0; i < target * 3 && active.Count < target; i++) TrySpawn(true);
    }

    static bool NightNow()
    {
        return DayNight.SunElevation < -4f;       // fewer cars and more trucks once it is properly dark
    }

    // AdaptiveQuality may thin the traffic when the CPU is short (GameSettings.TrafficLoad)
    int TargetCount()
    {
        int n = NightNow() ? maxActiveNight : maxActiveDay;
        return n <= 0 || GameSettings.TrafficLoad >= 0.99f ? n : Mathf.Max(3, Mathf.RoundToInt(n * GameSettings.TrafficLoad));
    }

    // ------------------------------------------------------------------ per-frame logic

    void UpdateBus()
    {
        road.Project(bus.transform.position, out busS, out busLat);
        road.PoseAt(busS, 0f, out _, out var rot);
        busAlong = Vector3.Dot(bus.GetComponent<Rigidbody>().linearVelocity, rot * Vector3.forward);
    }

    AudioListener listener;

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (street == null) street = StreetTraffic.Instance;
        UpdateBus();
        toRetire.Clear();
        if (listener == null || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
        Vector3 ear = listener != null ? listener.transform.position : bus.transform.position;

        foreach (var v in active)
        {
            // Nearest thing ahead in this vehicle's lane
            bool has = false;
            float gap = float.MaxValue, leaderSpeed = 0f;
            int dir = v.Dir;

            if (Mathf.Abs(busLat - v.lateral) < BusHalfWidth + v.halfWidth + 0.2f && (busS - v.s) * dir > 0f)
            {
                gap = Mathf.Abs(busS - v.s) - v.halfLength - BusHalfLength;
                leaderSpeed = busAlong * dir;
                has = true;
            }
            foreach (var w in active)
            {
                // in its way: in the same lane, or (where the road narrows and two lanes become one, or a lane change is
                // half done) overlapping it sideways - by lane number alone two vehicles had driven through each other
                if (w == v || w.dir != v.dir || (w.s - v.s) * dir <= 0f) continue;
                if (!SharesLane(v, w) && Mathf.Abs(w.lateral - v.lateral) > v.halfWidth + w.halfWidth + 0.3f) continue;
                float g = Mathf.Abs(w.s - v.s) - v.halfLength - w.halfLength;
                if (g < gap) { gap = g; leaderSpeed = w.speed; has = true; }
            }

            // red (and amber, if there is room to stop) at a signal ahead: the stop line is an obstacle
            foreach (var sig in TrafficSignal.All)
            {
                if (!sig.Resolve(road) || sig.Dir != dir) continue;
                float toLine = (sig.S - v.s) * dir - v.halfLength - 1f;
                if (toLine < -1f || toLine > 60f) continue;
                int st = sig.State;
                if (st == 0 || (st == 1 && toLine > 12f)) { if (toLine < gap) { gap = Mathf.Max(0f, toLine); leaderSpeed = 0f; has = true; } }
            }

            // a police nakabandi: everyone crawls through, about one in three is pulled up at the line for a check
            foreach (var cp in PoliceCheckpoint.All)
            {
                float toLine = (cp.S - v.s) * dir - v.halfLength - 1f;
                if (toLine < -15f || toLine > 90f) continue;
                v.slowCap = Mathf.Min(v.slowCap, PoliceCheckpoint.SlowSpeed(toLine));
                if (v.checkedAt != cp.Id && cp.Picks(v) && toLine > -1f && toLine < 60f && toLine < gap)
                {
                    gap = Mathf.Max(0f, toLine); leaderSpeed = 0f; has = true;
                    if (toLine < 1.2f && v.speed < 0.6f)
                    {
                        v.checkedAt = cp.Id; v.hold = UnityEngine.Random.Range(5f, 9f);       // papers checked, then on its way
                        cp.Checking(true);
                    }
                }
            }

            // the traffic police at a junction: now and then a two-wheeler or an auto at the kerb is waved down for its papers
            if (v.laneIndex == 0 && (v.typeName == "bike" || v.typeName == "auto"))
                foreach (var po in JunctionPolice.PullOvers)
                {
                    if (po.dir != dir || v.checkedAt == po.id || !po.Picks(v)) continue;
                    float toLine = (po.s - v.s) * dir - v.halfLength;
                    if (toLine < -1f || toLine > 50f) continue;
                    if (toLine < gap) { gap = Mathf.Max(0f, toLine); leaderSpeed = 0f; has = true; }
                    if (toLine < 1.2f && v.speed < 0.6f)
                    {
                        float hold = UnityEngine.Random.Range(15f, 25f);
                        v.checkedAt = po.id; v.hold = hold; po.Checking(hold);
                    }
                }

            // a roundabout: round the island at about 27 km/h
            if (ws != null && ws.spec != null) v.slowCap = Mathf.Min(v.slowCap, ws.spec.RoundaboutSlow(v.s, dir));

            // a toll plaza: slow down for the booms, the lane's boom lifts as the vehicle comes up to it
            foreach (var tp in TollPlaza.All)
            {
                float toLine = (tp.S - v.s) * dir - v.halfLength;
                if (toLine < -20f || toLine > 130f) continue;
                v.slowCap = Mathf.Min(v.slowCap, TollPlaza.SlowSpeed(toLine));
                if (toLine < 14f) tp.Lift(v.lateral, dir);
            }

            float target = v.cruise * WeatherSystem.TrafficSpeedFactor;
            bool queued = v.slowCap < float.MaxValue || v.hold > 0f;            // a checkpoint or toll queue: patience, no horn
            if (v.slowCap < target) target = v.slowCap;
            v.slowCap = float.MaxValue;
            float safe = (5f + v.speed * 1.0f + Mathf.Max(0f, -leaderSpeed) * 1.5f) * (1f + 0.4f * WeatherSystem.Intensity);   // longer gaps on a wet road   // closing on us (bus overtaking) needs more room
            if (has)
            {
                float lv = Mathf.Max(0f, leaderSpeed);
                if (gap < safe * 2.5f) target = Mathf.Min(target, Mathf.Max(0f, lv + (gap - safe) * 0.6f));
                if (gap < 2.5f) target = 0f;
            }
            if (v.hold > 0f) { v.hold -= dt; target = 0f; }

            float maxBrake = (has && gap < safe * 0.6f) ? 20f : 7f;
            v.speed = v.speed + Mathf.Clamp(target - v.speed, -maxBrake * dt, 2.2f * dt);
            v.speed = Mathf.Max(0f, v.speed);

            // stuck behind something slow for a while -> will honk
            if (!queued && has && v.speed < v.cruise * 0.6f && gap < safe * 1.6f) v.blocked += dt;
            else v.blocked = Mathf.Max(0f, v.blocked - dt);

            float sBefore = v.s;
            v.s += v.speed * dt * dir;
            if (v.s < StandGap || v.s > road.Length - StandGap) { toRetire.Add(v); continue; }      // traffic never drives into the bus stands
            // a left turn off the road into a city street (StreetTraffic takes it over there)
            if (street != null && v.laneIndex == 0 && v.laneBlend >= 1f && v.hold <= 0f && street.TurnOff(v, sBefore, v.s)) { handedOver.Add(v); continue; }
            if (v.laneBlend < 1f) v.laneBlend = Mathf.Min(1f, v.laneBlend + dt / 2.8f);
            v.lateral = Lateral(v);
            Place(v);
            if (v.engine != null) v.UpdateEngine(dt, (v.transform.position - ear).sqrMagnitude < (v.sound.range + 5f) * (v.sound.range + 5f));
        }
        foreach (var v in toRetire) Retire(v);
        foreach (var v in handedOver) active.Remove(v);
        handedOver.Clear();
        LaneChanges(dt);
    }

    // ------------------------------------------------------------------ the city streets (StreetTraffic)

    StreetTraffic street;
    readonly List<TrafficVehicle> handedOver = new List<TrafficVehicle>();

    /// <summary>A vehicle from the pool for the streets (new colours and people), or null if none is free.</summary>
    public TrafficVehicle Borrow(string type)
    {
        var v = FirstInactive(type);
        if (v == null) return null;
        factory.Randomise(v);
        v.hold = 0f; v.blocked = 0f; v.checkedAt = 0; v.slowCap = float.MaxValue;
        v.gameObject.SetActive(true);
        return v;
    }

    /// <summary>A street vehicle that has gone out of range: back to the pool.</summary>
    public void GiveBack(TrafficVehicle v) { if (v != null) { active.Remove(v); v.gameObject.SetActive(false); } }

    /// <summary>Back to the pool: every road vehicle whose body comes within `halfWidth` either side of a pose, from `behind`
    /// metres behind it to `ahead` metres in front, on the same level (not on a flyover above or a road below). The tow
    /// van clears the place where it sets the bus down, while the screen is black. Returns how many went.</summary>
    public int ClearAround(Vector3 pos, Quaternion rot, float halfWidth, float behind, float ahead)
    {
        var right = rot * Vector3.right; var fwd = rot * Vector3.forward;
        int n = 0;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var v = active[i];
            var d = (v.rb != null ? v.rb.position : v.transform.position) - pos;
            float x = Mathf.Abs(Vector3.Dot(d, right)), z = Vector3.Dot(d, fwd);
            if (x < halfWidth + v.halfWidth && z > -behind - v.halfLength && z < ahead + v.halfLength && Mathf.Abs(d.y) < 6f)
            {
                Retire(v); n++;
            }
        }
        return n;
    }

    /// <summary>No vehicle in the left lane of this direction from `behind` metres behind s to `ahead` metres past it
    /// (nor the player's bus there): a street vehicle may turn out on to the road.</summary>
    public bool LaneFree(float s, int dir, float behind, float ahead)
    {
        float lat0 = road.LaneLateral(s, dir, 0);
        foreach (var w in active)
        {
            if (w.dir != dir || Mathf.Abs(w.lateral - lat0) > road.laneWidth * 0.8f) continue;
            float rel = (w.s - s) * dir;
            if (rel > -behind && rel < ahead) return false;
        }
        float relBus = (busS - s) * dir;
        if (Mathf.Abs(busLat - lat0) < road.laneWidth && relBus > -behind && relBus < ahead) return false;
        return true;
    }

    /// <summary>A street vehicle that has turned out on to the road: from now on it is road traffic.</summary>
    public bool Adopt(TrafficVehicle v, float s, int dir, float speed)
    {
        if (s < StandGap || s > road.Length - StandGap) return false;
        v.dir = dir; v.laneIndex = 0; v.fromLane = 0; v.laneBlend = 1f; v.lane = LaneId(dir, 0);
        v.jitter = UnityEngine.Random.Range(-1f, 1f) * factory.LateralJitter(v.typeName);
        v.s = s; v.lateral = road.LaneLateral(s, dir, 0) + v.jitter;
        var t = factory.types[v.typeName];
        v.cruiseKmh = UnityEngine.Random.Range(t.minKmh, t.maxKmh) * road.trafficSpeedScale; v.cruise = v.cruiseKmh / 3.6f;
        v.speed = speed; v.hold = 0f; v.blocked = 0f; v.laneTimer = UnityEngine.Random.Range(2f, 4f);
        if (!active.Contains(v)) active.Add(v);
        return true;
    }

    static int LaneId(int dir, int k) => (dir > 0 ? 0 : 100) + k;

    /// <summary>Two vehicles in the same direction get in each other's way if their lanes (or lane changes) overlap.</summary>
    static bool SharesLane(TrafficVehicle a, TrafficVehicle b)
    {
        if (a.laneIndex == b.laneIndex) return true;
        if (a.laneBlend < 1f && a.fromLane == b.laneIndex) return true;
        if (b.laneBlend < 1f && b.fromLane == a.laneIndex) return true;
        return false;
    }

    float Lateral(TrafficVehicle v)
    {
        float to = road.LaneLateral(v.s, v.dir, v.laneIndex);
        if (v.laneBlend >= 1f) return to + v.jitter;
        float from = road.LaneLateral(v.s, v.dir, v.fromLane);
        return Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, v.laneBlend)) + v.jitter;
    }

    bool LaneClear(TrafficVehicle v, int k, float behind, float ahead)
    {
        if (k < 0 || k >= road.lanesPerDir) return false;
        if (road.TaperAt(v.s) < 0.99f) return false;                       // no lane changes where the road narrows
        foreach (var w in active)
        {
            if (w == v || w.dir != v.dir) continue;
            if (w.laneIndex != k && !(w.laneBlend < 1f && w.fromLane == k)) continue;
            float rel = (w.s - v.s) * v.dir;
            if (rel > -behind && rel < ahead) return false;
        }
        // the player's bus counts as a vehicle in whichever lane it is in
        float busLane = Mathf.Abs(busLat - road.LaneLateral(v.s, v.dir, k));
        float relBus = (busS - v.s) * v.dir;
        if (busLane < road.laneWidth * 0.75f && relBus > -behind && relBus < ahead) return false;
        return true;
    }

    /// <summary>Overtake a slow leader using the next lane towards the median, and move back left when it is clear.</summary>
    void LaneChanges(float dt)
    {
        if (road.lanesPerDir < 2) return;
        foreach (var v in active)
        {
            if (v.laneBlend < 1f) continue;
            v.laneTimer -= dt;
            if (v.laneTimer > 0f) continue;
            v.laneTimer = UnityEngine.Random.Range(1.5f, 3.5f);
            bool slowType = v.typeName == "truck" || v.typeName == "tractor" || v.typeName == "bus";
            if (v.blocked > 1.2f && v.laneIndex + 1 < road.lanesPerDir && (!slowType || UnityEngine.Random.value < 0.35f)
                && LaneClear(v, v.laneIndex + 1, 18f, 45f))
                StartLaneChange(v, v.laneIndex + 1);
            else if (v.laneIndex > 0 && v.blocked <= 0.1f && (slowType || UnityEngine.Random.value < 0.4f) && LaneClear(v, v.laneIndex - 1, 25f, 70f))
                StartLaneChange(v, v.laneIndex - 1);       // keep left after overtaking
        }
    }

    void StartLaneChange(TrafficVehicle v, int k)
    {
        v.fromLane = v.laneIndex;
        v.laneIndex = k;
        v.lane = LaneId(v.dir, k);
        v.laneBlend = 0f;
        v.blocked = 0f;
    }

    void Place(TrafficVehicle v)
    {
        road.PoseAt(v.s, v.lateral, out var p, out var r);
        if (v.dir < 0) r *= Quaternion.Euler(0f, 180f, 0f);
        p.y += 0.03f;
        v.rb.MovePosition(p);
        v.rb.MoveRotation(r);
    }

    void Update()
    {
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.4f;

        bool night = NightNow();
        if (night != wasNight) { wasNight = night; factory.SetNight(night); }

        // Retire vehicles that are far out of view
        foreach (var v in active)
        {
            float rel = v.s - busS;
            if (rel > aheadRange + 40f || rel < -behindRange - 40f) toRetire.Add(v);
        }
        foreach (var v in toRetire) Retire(v);
        toRetire.Clear();

        int target = TargetCount();
        if (active.Count > target)
        {
            // too many (day turned to night): drop the one furthest from the bus, if it is out of sight
            TrafficVehicle far = null; float best = 150f;
            foreach (var v in active) { float d = Mathf.Abs(v.s - busS); if (d > best) { best = d; far = v; } }
            if (far != null) Retire(far);
        }
        for (int i = 0; i < 2 && active.Count < target; i++) TrySpawn(false);

        Honking();
    }

    // ------------------------------------------------------------------ spawning

    bool Allowed(int t) => !(road.expressway && (Names[t] == "auto" || Names[t] == "bike" || Names[t] == "tractor"));

    TrafficVehicle PickInactive()
    {
        var mix = NightNow() ? NightMix : DayMix;
        float total = 0f;
        for (int t = 0; t < Names.Length; t++) if (Allowed(t) && HasInactive(Names[t])) total += mix[t];
        if (total <= 0f) return null;
        float r = UnityEngine.Random.value * total;
        for (int t = 0; t < Names.Length; t++)
        {
            if (!Allowed(t) || !HasInactive(Names[t])) continue;
            r -= mix[t];
            if (r <= 0f) return FirstInactive(Names[t]);
        }
        return null;
    }

    bool HasInactive(string type) => FirstInactive(type) != null;

    TrafficVehicle FirstInactive(string type)
    {
        foreach (var v in pool) if (!v.Active && v.typeName == type) return v;
        return null;
    }

    bool TrySpawn(bool initial)
    {
        var v = PickInactive();
        if (v == null) return false;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            int dir = UnityEngine.Random.value < 0.5f ? 1 : -1;
            int k = PickLane(v.typeName);
            float s;
            if (dir > 0 && (initial || UnityEngine.Random.value < 0.25f)) s = busS - UnityEngine.Random.Range(60f, behindRange - 20f);
            else s = busS + (initial ? UnityEngine.Random.Range(80f, aheadRange) : UnityEngine.Random.Range(300f, aheadRange));
            if (s < StandGap + 15f || s > road.Length - StandGap - 15f) continue;
            if (road.TaperAt(s) < 0.99f) k = 0;

            float gapNeeded = minSpawnGap + UnityEngine.Random.Range(0f, 45f);
            int id = LaneId(dir, k);
            bool ok = true;
            float jitter = UnityEngine.Random.Range(-1f, 1f) * factory.LateralJitter(v.typeName);
            float lat = road.LaneLateral(s, dir, k) + jitter;
            // never on top of another vehicle: the same lane id, or overlapping it where lanes merge (two lane numbers on
            // one lane where the road narrows), in either direction
            foreach (var w in active)
            {
                if (w.lane == id && Mathf.Abs(w.s - s) < gapNeeded) { ok = false; break; }
                if (Mathf.Abs(w.s - s) < w.halfLength + v.halfLength + (w.dir == dir ? gapNeeded * 0.5f : 6f)
                    && Mathf.Abs(w.lateral - lat) < w.halfWidth + v.halfWidth + 0.6f) { ok = false; break; }
            }
            if (!ok) continue;
            if (Mathf.Abs(busLat - lat) < 3.5f && Mathf.Abs(busS - s) < 60f) continue;

            factory.Randomise(v);
            float laneSpeed = 1f + 0.08f * k;                                  // faster lanes are faster
            v.cruise *= road.trafficSpeedScale * laneSpeed; v.cruiseKmh *= road.trafficSpeedScale * laneSpeed;
            if (expressway && road.lanesPerDir >= 3)
            {
                // under the lane's limit (most drivers a little below it)
                float cap = LaneLimitKmh(k, road.lanesPerDir) - UnityEngine.Random.Range(2f, 14f);
                if (v.cruiseKmh > cap) { v.cruise *= cap / v.cruiseKmh; v.cruiseKmh = cap; }
            }
            v.dir = dir; v.laneIndex = k; v.fromLane = k; v.laneBlend = 1f; v.lane = id;
            v.s = s; v.jitter = jitter; v.lateral = lat; v.laneTimer = UnityEngine.Random.Range(1f, 3f);
            v.speed = v.cruise; v.hold = 0f; v.blocked = 0f; v.hornCooldown = UnityEngine.Random.Range(2f, 8f);
            v.checkedAt = 0; v.slowCap = float.MaxValue;
            v.gameObject.SetActive(true);
            road.PoseAt(v.s, v.lateral, out var p, out var r);
            if (dir < 0) r *= Quaternion.Euler(0f, 180f, 0f);
            p.y += 0.03f;
            v.transform.SetPositionAndRotation(p, r);
            v.rb.position = p; v.rb.rotation = r;
            active.Add(v);
            return true;
        }
        return false;
    }

    /// <summary>Trucks, tractors, autos and bikes keep to the outer lane; cars spread over all lanes.</summary>
    bool expressway;

    /// <summary>The expressway's lane-wise limits (TrafficRules): 80 in the left lane, 100 in the middle, 120 by the median.</summary>
    static float LaneLimitKmh(int k, int n) => k >= n - 1 ? 120f : k >= 1 ? 100f : 80f;

    int PickLane(string type)
    {
        int n = road.lanesPerDir;
        if (n <= 1) return 0;
        if (expressway && n >= 3)
        {
            // lane discipline as the gantries say: lorries and tractors keep left, buses the middle lane, cars the middle
            // and the fast lane
            if (type == "truck" || type == "tractor") return 0;
            if (type == "bus") return UnityEngine.Random.value < 0.75f ? 1 : 0;
            if (type == "car") return UnityEngine.Random.value < 0.6f ? n - 1 : 1;
            return 0;
        }
        if (type == "truck" || type == "bus") return UnityEngine.Random.value < 0.8f ? 0 : 1;
        if (type != "car") return 0;
        return UnityEngine.Random.Range(0, n);
    }

    void Retire(TrafficVehicle v)
    {
        active.Remove(v);
        v.gameObject.SetActive(false);   // back to the pool
    }

    // ------------------------------------------------------------------ horns

    /// <summary>
    /// Horns only when they mean something: a vehicle held up behind something slow (usually your bus standing in its lane)
    /// for a good while. No random toots at oncoming traffic, never more than one horn every few seconds on the whole road.
    /// </summary>
    void Honking()
    {
        foreach (var v in active)
        {
            if (v.hornCooldown > 0f || v.blocked < 9f) continue;
            if (UnityEngine.Random.value < 0.15f) Honk(v);
            else v.hornCooldown = UnityEngine.Random.Range(6f, 12f);      // patient this time
        }
    }

    void Honk(TrafficVehicle v)
    {
        if (Time.time - lastHonk < 6f) return;         // never a wall of horns
        lastHonk = Time.time;
        v.hornCooldown = UnityEngine.Random.Range(25f, 45f);
        v.blocked = 0f;
        string clip = v.hornKind == 0 ? "horn_car" : v.hornKind == 1 ? "horn_truck" : "horn_auto";
        v.horn.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
        v.horn.PlayOneShot(SoundBank.Get(clip), 0.45f);
    }
}
