using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The everyday crowd of a city bus stand (people who are not taking your bus): walking along the platforms, waiting
/// in small groups, chatting. Spawned only while your bus is near the stand, so it costs nothing on the open road.
/// Village stops get none (their own passengers are enough). Count follows the graphics preset.
/// </summary>
public class StandCrowd : MonoBehaviour
{
    public float activeRange = 260f;

    class Stand
    {
        public string id;
        public Vector3 centre;
        public readonly List<(Vector3 p, Vector3 along)> spots = new List<(Vector3, Vector3)>();
        public readonly List<GameObject> people = new List<GameObject>();
    }

    readonly List<Stand> stands = new List<Stand>();
    Transform bus;
    Material template;
    float timer;

    void Start()
    {
        var b = FindAnyObjectByType<BusController>();
        bus = b != null ? b.transform : null;
        var factory = FindAnyObjectByType<PassengerFactory>();
        template = factory != null ? factory.placeholderMaterial : null;
        foreach (var g in FindObjectsByType<BusStop>().Where(z => !z.villageStop).GroupBy(z => z.stopId))
        {
            var s = new Stand { id = g.Key };
            int n = 0;
            foreach (var zone in g)
            {
                if (zone.waitPoints == null) continue;
                var along = zone.transform.right; along.y = 0f; along.Normalize();      // the platform runs across the nose-in bays
                foreach (var w in zone.waitPoints)
                {
                    if (w == null) continue;
                    s.spots.Add((w.position, along));
                    s.centre += w.position; n++;
                }
            }
            if (n == 0) continue;
            s.centre /= n;
            stands.Add(s);
        }
    }

    int Count => GameSettings.Graphics == GameSettings.Preset.Low ? 8 : GameSettings.Graphics == GameSettings.Preset.Medium ? 16 : 24;   // High and Ultra 24

    void Update()
    {
        if (bus == null) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = 1f;
        foreach (var s in stands)
        {
            bool near = Vector3.Distance(bus.position, s.centre) < activeRange;
            if (near && s.people.Count == 0) Spawn(s);
            else if (!near && s.people.Count > 0) { foreach (var p in s.people) if (p != null) Destroy(p); s.people.Clear(); }
        }
    }

    void Spawn(Stand s)
    {
        for (int i = 0; i < Count; i++)
        {
            var spot = s.spots[Random.Range(0, s.spots.Count)];
            var kind = HumanBuilder.RandomKind(Random.value < 0.1f);
            var go = HumanBuilder.Create(kind, template);
            go.name = "Crowd_" + kind;
            go.transform.SetParent(transform, true);
            var w = go.AddComponent<CrowdWalker>();
            w.Init(s.spots, Random.value < 0.45f);
            s.people.Add(go);
        }
    }
}

/// <summary>One person of the stand crowd: strolls between spots along the platforms, or stands chatting.</summary>
public class CrowdWalker : MonoBehaviour
{
    List<(Vector3 p, Vector3 along)> spots;
    Vector3 target;
    float wait, speed, groundTimer;
    bool stayPut;
    HumanAnimator anim;

    public void Init(List<(Vector3 p, Vector3 along)> s, bool stays)
    {
        spots = s;
        stayPut = stays;
        anim = GetComponent<HumanAnimator>();
        speed = Random.Range(0.9f, 1.4f);
        transform.position = Pick();
        transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        target = transform.position;
        wait = Random.Range(0f, 6f);
        Ground();
    }

    Vector3 Pick()
    {
        var (p, along) = spots[Random.Range(0, spots.Count)];
        var back = Vector3.Cross(along, Vector3.up);       // away from the bays, deeper onto the platform
        return p + along * Random.Range(-2.6f, 2.6f) + back * Random.Range(-0.2f, 2.4f);
    }

    void Ground()
    {
        var p = transform.position;
        if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            transform.position = new Vector3(p.x, hit.point.y, p.z);
    }

    void Update()
    {
        float moving = 0f;
        if (wait > 0f) wait -= Time.deltaTime;
        else if (!stayPut)
        {
            var d = target - transform.position; d.y = 0f;
            if (d.magnitude < 0.2f) { target = Pick(); wait = Random.Range(2f, 9f); }
            else
            {
                float step = speed * Time.deltaTime;
                transform.position += d.normalized * Mathf.Min(step, d.magnitude);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 6f * Time.deltaTime);
                moving = speed;
                groundTimer -= Time.deltaTime;
                if (groundTimer <= 0f) { groundTimer = 0.25f; Ground(); }
            }
        }
        if (anim != null) anim.Set(moving, false, false);
    }
}
