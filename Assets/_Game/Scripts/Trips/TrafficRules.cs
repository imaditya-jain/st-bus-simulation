using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The rules of the road for the player's bus, with fines taken from the trip's pay (shown as toasts and on the result):
///   red light      crossing a city signal's stop line on red (amber is allowed)                       ₹ 1,000
///   speed limit    town 40 km/h, near villages 50, then by road (district 50, state 65, NH 80, ghat 40), never
///                  above the 80 km/h MSRTC limit; on the expressway by lane (120 by the median, 100 middle,
///                  80 left lane); more than 8 km/h over for 3 s                                       ₹ 400
///   wrong side     on the other carriageway of a divided road for 2.5 s                                ₹ 500
///                  on the right half of a two-lane road for 12 s (overtaking is fine)                   ₹ 200
///   indicator      pulling into a stop without the left indicator in the last 20 s                     ₹ 100
/// The current limit is shown beside the speedometer (Limit, OverLimit).
/// </summary>
public class TrafficRules : MonoBehaviour
{
    public static int Fines { get; private set; }
    public static int Count { get; private set; }
    public static int Limit { get; private set; } = 80;
    public static bool OverLimit { get; private set; }
    public static event Action<string, int> Fined;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Fines = 0; Count = 0; Limit = 80; OverLimit = false; Fined = null; }

    BusController bus; BusIndicators ind; RoadPath road; WorldStreamer ws; StopHud hud;
    float lastS = float.NaN, overT, wrongT, rightT, lastLeftOn = -100f, speedCooldown, wrongCooldown;

    void Start()
    {
        Fines = 0; Count = 0;
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        hud = FindAnyObjectByType<StopHud>();
        if (bus == null || road == null) { enabled = false; return; }
        ind = bus.GetComponent<BusIndicators>();
        BusStop.Served += OnServed;
    }

    void OnDestroy() { BusStop.Served -= OnServed; }

    static TrafficRules instance;

    /// <summary>A fine raised by another system (a police checkpoint driven through...): shown and added like any other.</summary>
    public static void Penalty(string what, int rupees)
    {
        if (instance == null) instance = FindAnyObjectByType<TrafficRules>();
        if (instance != null) instance.Fine(what, rupees);
    }

    void Fine(string what, int rupees)
    {
        Fines += rupees; Count++;
        if (hud == null) hud = FindAnyObjectByType<StopHud>();
        if (hud != null) hud.Toast($"{what}  FINE ₹{rupees:N0}", Ic.Warning, UiKit.Red);
        Fined?.Invoke(what, rupees);
    }

    void OnServed(BusStop z)
    {
        if (!z.villageStop) return;                                 // the stands: the bus is already slow in the yard
        if (Time.time - lastLeftOn > 20f) Fine("NO INDICATOR AT THE STOP", 100);
    }

    /// <summary>The speed limit (km/h) where the bus is (lat: metres right of the centre line, dir: +1 along the road).</summary>
    int LimitAt(float s, float lat = 0f, int dir = 1)
    {
        if (ws == null || ws.spec == null) return 80;
        var spec = ws.spec;
        if (spec.InCity(s)) return 40;
        if (spec.ghatFrom >= 0f && s > spec.ghatFrom) return 40;
        foreach (var v in spec.villages) if (Mathf.Abs(v.s - s) < 250f) return 50;
        foreach (var l in spec.laybys) if (Mathf.Abs(l.s - s) < 200f) return 50;
        // the expressway's lane-wise limits (the LaneLimits gantries): 120 in the lane by the median, 100 in the middle lane,
        // 80 in the left lane and on the shoulder
        if (spec.expressway)
        {
            float fromMedian = -lat * dir - road.MedianAt(Mathf.Clamp(s, 0f, road.Length)) * 0.5f;
            int lane = Mathf.FloorToInt(Mathf.Max(0f, fromMedian) / Mathf.Max(3f, spec.laneWidth));
            return lane <= 0 ? 120 : lane == 1 && spec.lanesPerDir >= 3 ? 100 : 80;
        }
        int byRoad = spec.kind == "nh4" ? 80 : spec.kind == "state" ? 65 : 50;
        return Mathf.Min(80, byRoad);                                  // MSRTC buses are governed to 80 km/h
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;
        float dt = Time.deltaTime;
        if (ind != null && (ind.Current == BusIndicators.State.Left || ind.Current == BusIndicators.State.Hazard)) lastLeftOn = Time.time;
        road.Project(bus.transform.position, out float s, out float lat);
        int dir = Vector3.Dot(bus.transform.forward, road.DirectionAt(Mathf.Clamp(s, 0f, road.Length))) >= 0f ? 1 : -1;
        float kmh = bus.SpeedKmh;

        // red lights
        if (!float.IsNaN(lastS) && kmh > 4f)
            foreach (var sig in TrafficSignal.All)
            {
                if (!sig.Resolve(road) || sig.Dir != dir) continue;
                bool crossed = dir > 0 ? lastS < sig.S && s >= sig.S : lastS > sig.S && s <= sig.S;
                if (crossed && Mathf.Abs(lat) < road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 2f && sig.State == 0) Fine("RED LIGHT JUMPED", 1000);
            }
        lastS = s;

        // speed limit
        Limit = LimitAt(s, lat, dir);
        OverLimit = kmh > Limit + 3f;
        speedCooldown -= dt;
        overT = kmh > Limit + 8f ? overT + dt : 0f;
        if (overT > 3f && speedCooldown <= 0f) { Fine($"OVER-SPEEDING ({kmh:0} IN A {Limit} ZONE)", 400); speedCooldown = 45f; overT = 0f; }

        // wrong side
        wrongCooldown -= dt;
        float sc = Mathf.Clamp(s, 0f, road.Length);
        float med = road.MedianAt(sc) * 0.5f;
        bool divided = med > 0.35f;
        bool inGap = ws != null && ws.spec != null && ws.spec.InGap(s);
        // (only on our road itself: a bus that has taken a city street beside it is not on the road's wrong side - it had
        // been fined for leaving the suggested route)
        bool onRoad = s > -2f && s < road.Length + 2f && Mathf.Abs(lat) < road.HalfWidthAt(sc) + 1f;
        if (!onRoad) { wrongT = 0f; rightT = 0f; return; }
        if (divided && !inGap && kmh > 8f && lat * dir > med + 0.6f) wrongT += dt; else wrongT = 0f;
        if (wrongT > 2.5f && wrongCooldown <= 0f) { Fine("WRONG SIDE OF THE ROAD", 500); wrongCooldown = 30f; wrongT = 0f; }
        if (!divided && kmh > 15f && lat * dir > 1.2f) rightT += dt; else rightT = 0f;
        if (rightT > 12f && wrongCooldown <= 0f) { Fine("DRIVING ON THE RIGHT", 200); wrongCooldown = 30f; rightT = 0f; }
    }
}
