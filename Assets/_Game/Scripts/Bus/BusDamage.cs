using System;
using UnityEngine;

/// <summary>
/// Wear and damage during a trip: the bus loses a little condition every kilometre and a lot in a crash
/// (more the harder the hit). Condition is the bus's own (saved per bus); fix it in the garage workshop.
/// </summary>
[RequireComponent(typeof(BusController))]
public class BusDamage : MonoBehaviour
{
    /// <summary>Condition lost in one hit (percentage points).</summary>
    public static event Action<float> Damaged;

    public float StartCondition { get; private set; }
    public float KmDriven { get; private set; }
    public float Condition => bus != null ? bus.condition : 100f;

    BusController bus;
    RoadPath road;
    Vector3 lastPos;
    float cooldown;
    bool warned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Damaged = null; }

    void Start()
    {
        bus = GetComponent<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        StartCondition = bus.condition;
        lastPos = transform.position;
    }

    void OnDestroy() { Damaged = null; }

    void FixedUpdate()
    {
        if (cooldown > 0f) cooldown -= Time.fixedDeltaTime;
        var p = transform.position;
        float metres = Vector3.Distance(p, lastPos);
        lastPos = p;
        if (metres > 20f) return;                                   // teleported (restart), not driven
        // the report shows the kilometres actually driven (the speedometer's); the wear goes by the real road's kilometres
        // they stand for, as the fleet's service record does
        KmDriven += metres / 1000f;
        float km = road != null && road.Length > 0f ? road.MetresToKm(metres) : metres / 1000f;
        bus.condition = Mathf.Max(0f, bus.condition - km * BusCatalog.WearPerKm);
    }

    void OnCollisionEnter(Collision c)
    {
        if (cooldown > 0f || c.contactCount == 0) return;
        var n = c.GetContact(0).normal;
        if (n.y > 0.7f) return;                                     // landing on the road, not a hit
        float impactKmh = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n)) * 3.6f;
        if (impactKmh < 6f) return;                                 // a nudge
        cooldown = 1f;
        float dmg = BusCatalog.CrashDamage(impactKmh);
        bus.condition = Mathf.Max(0f, bus.condition - dmg);
        Damaged?.Invoke(dmg);
    }

    void Update()
    {
        if (!warned && bus != null && bus.condition < 30f)
        {
            warned = true;
            var hud = FindAnyObjectByType<StopHud>();
            if (hud != null) hud.Toast("ENGINE TROUBLE  •  REPAIR THE BUS IN THE GARAGE", Ic.Warning, UiKit.Red);
        }
    }
}
