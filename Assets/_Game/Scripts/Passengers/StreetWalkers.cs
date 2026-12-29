using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// People on the footpaths (user, 2026-12-17: "in city people are walking street and all, I want real Indian feel"): while
/// the bus is in a town, or passing through a village, men, women and children walk along both sides of the road in both
/// directions at their own pace, and some stand in twos and threes at the shop fronts and gates. They are kept within
/// ~170 m of the bus along the road (one left behind is put back ahead), and their number follows the graphics preset
/// (Low 12, Medium 24, High 36, Ultra 48) and the hour (user, 2026-12-18: "no street walkers at night but as from morning
/// street walker will be there, walker is only in city and in village not at highways and expressway"):
///   where   a city, or a village the road runs through (within 75 m of the road, along its own 240 m) - never the open
///           highway between them (a village across the fields, 100-260 m off, had put people on the highway's shoulder),
///           and never an expressway (access-controlled: nobody walks along it)
///   when    by day; they thin out through dusk as people go home and are gone after dark, and come back with the
///           morning light (DayNight.WindowGlow: 0 by day, 1 from 6 degrees below the horizon). One going home leaves
///           out of sight - no one vanishes in front of the bus - and the morning's first ones appear out of sight too.
/// HumanBuilder people with the HumanAnimator walk; the ground is found by a short ray twice a second.
/// </summary>
public class StreetWalkers : MonoBehaviour
{
    class Walker
    {
        public GameObject go;
        public HumanAnimator anim;
        public Renderer rend;
        public float s, lat, dir, speed, ground, groundTimer;
        public bool stands;
    }

    readonly List<Walker> walkers = new List<Walker>();
    RoadPath road;
    WorldStreamer ws;
    Transform bus;
    Material template;
    float manageTimer;

    /// <summary>People walking now (the play-mode checks).</summary>
    public int Count => walkers.Count;
    /// <summary>How many there should be here now (the play-mode checks).</summary>
    public int Wanted => lastWant;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => Attach();
        Attach();
    }

    static void Attach()
    {
        // a world scene (its road and the trip's bus are set up a moment after the scene loads: both are found later, in
        // Update - at load neither existed yet and no walker ever came)
        if (FindAnyObjectByType<StreetWalkers>() != null || !SceneManager.GetActiveScene().name.StartsWith("World_")) return;
        new GameObject("StreetWalkers").AddComponent<StreetWalkers>();
        Debug.Log("StreetWalkers: on in " + SceneManager.GetActiveScene().name);
    }

    float busSearch;
    int lastWant = -1;

    static int Budget => GameSettings.Graphics == GameSettings.Preset.Low ? 12 : GameSettings.Graphics == GameSettings.Preset.Medium ? 24
                       : GameSettings.Graphics == GameSettings.Preset.High ? 36 : 48;

    /// <summary>1 by day, thinning through dusk, 0 after dark; back with the morning light.</summary>
    static float Daylight => 1f - Mathf.Clamp01(DayNight.WindowGlow);

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        var b = FindAnyObjectByType<BusController>();
        bus = b != null ? b.transform : null;
        var pf = FindAnyObjectByType<PassengerFactory>();
        template = pf != null ? pf.placeholderMaterial : null;
    }

    /// <summary>Where people walk: a city, or a village the road runs through - not the open highway, not an expressway.</summary>
    bool Lively(float s)
    {
        if (road == null || s < 5f || s > road.Length - 5f) return false;
        var spec = ws != null ? ws.spec : null;
        if (spec == null || spec.expressway) return false;
        if (spec.InCity(s)) return true;
        if (spec.villages != null) foreach (var v in spec.villages) if (v != null && Mathf.Abs(v.s - s) < 120f && v.off < 75f) return true;
        return false;
    }

    void Update()
    {
        if (bus == null || road == null)
        {
            busSearch -= Time.deltaTime;
            if (busSearch > 0f) return;
            busSearch = 1f;
            if (road == null) road = FindAnyObjectByType<RoadPath>();
            if (ws == null) ws = FindAnyObjectByType<WorldStreamer>();
            var b = FindAnyObjectByType<BusController>();
            if (b == null || road == null) return;
            bus = b.transform;
            if (template == null) { var pf = FindAnyObjectByType<PassengerFactory>(); template = pf != null ? pf.placeholderMaterial : null; }
            Debug.Log($"StreetWalkers: following the bus ({Budget} people in towns and villages by day)");
        }
        if (road == null) return;
        road.Project(bus.position, out float sb, out _);
        manageTimer -= Time.deltaTime;
        if (manageTimer <= 0f) { manageTimer = 0.5f; Manage(sb); }
        float dt = Time.deltaTime;
        for (int i = 0; i < walkers.Count; i++) Step(walkers[i], dt);
    }

    void Manage(float sb)
    {
        bool lively = Lively(sb) || Lively(sb + 110f) || Lively(sb - 60f);
        int want = lively ? Mathf.RoundToInt(Budget * Daylight) : 0;
        if (want != lastWant)
        {
            if (lastWant < 0 || want == 0 || want == Budget || Mathf.Abs(want - lastWant) >= 6)
                Debug.Log($"StreetWalkers: {want} people at s={sb:0} (daylight {Daylight:0.00}, spec {(ws != null && ws.spec != null)}, template {(template != null)})");
            lastWant = want;
        }
        for (int i = walkers.Count - 1; i >= 0; i--)
        {
            var w = walkers[i];
            bool far = Mathf.Abs(w.s - sb) > 170f || !Lively(w.s);
            if (!far && i < want) continue;
            if (i < want && Place(w, sb, true, true)) continue;      // left behind: put back ahead, out of sight
            if (!far && Seen(w)) continue;                           // more than wanted (dusk): goes once out of sight
            if (w.go != null) Destroy(w.go);
            walkers.RemoveAt(i);
        }
        // the trip's first people may stand anywhere; later ones (morning, a town reached) come in out of sight
        bool anywhere = Time.timeSinceLevelLoad < 8f;
        int tries = 0;
        while (walkers.Count < want && tries++ < want * 2)
        {
            var w = new Walker();
            if (!Place(w, sb, false, !anywhere)) continue;
            var kind = HumanBuilder.RandomKind(Random.value < 0.12f);
            w.go = HumanBuilder.Create(kind, template);
            w.go.name = "Walker_" + kind;
            w.go.transform.SetParent(transform, true);
            w.anim = w.go.GetComponent<HumanAnimator>();
            w.rend = w.go.GetComponentInChildren<Renderer>();
            foreach (var c in w.go.GetComponentsInChildren<Collider>()) c.enabled = false;
            w.groundTimer = 0f;
            Step(w, 0f);
            walkers.Add(w);
        }
    }

    static bool Seen(Walker w) => w.rend != null && w.rend.isVisible;

    /// <summary>A footpath point within 120 m that the camera sees (a person must not pop in there).</summary>
    bool InView(Vector3 p)
    {
        var cam = Camera.main;
        if (cam == null || (p - cam.transform.position).sqrMagnitude > 120f * 120f) return false;
        var vp = cam.WorldToViewportPoint(p + Vector3.up);
        return vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.2f && vp.y < 1.2f;
    }

    /// <summary>A place on a footpath near the bus (ahead when recycling): the side, how far out, the way and pace.</summary>
    bool Place(Walker w, float sb, bool ahead, bool unseen)
    {
        for (int k = 0; k < 8; k++)
        {
            float s = ahead ? sb + Random.Range(60f, 165f) : sb + Random.Range(-60f, 165f);
            if (!Lively(s)) continue;
            float side = Random.value < 0.5f ? -1f : 1f;
            float half = road.HalfWidthAt(s);
            bool stands = Random.value < 0.3f;
            float lat = side * (half + (stands ? Random.Range(2.4f, 3.6f) : Random.Range(0.9f, 2.4f)));
            if (unseen)
            {
                road.PoseAt(s, lat, out var p, out _);
                if (InView(p)) continue;
            }
            w.stands = stands;
            w.s = s;
            w.lat = lat;
            w.dir = Random.value < 0.5f ? -1f : 1f;
            w.speed = w.stands ? 0f : Random.Range(0.95f, 1.45f);
            w.groundTimer = 0f;
            return true;
        }
        return false;
    }

    void Step(Walker w, float dt)
    {
        if (w.go == null) return;
        if (!w.stands) w.s += w.dir * w.speed * dt;
        road.PoseAt(w.s, w.lat, out var p, out var r);
        w.groundTimer -= dt;
        if (w.groundTimer <= 0f)
        {
            w.groundTimer = 0.5f + Random.value * 0.2f;
            w.ground = p.y;
            // the footpath's own level (a kerb, pavers), never the top of a wall or a parked car beside it
            if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > p.y - 1.5f && hit.point.y < p.y + 0.6f)
                w.ground = hit.point.y;
        }
        w.go.transform.SetPositionAndRotation(new Vector3(p.x, w.ground, p.z), w.stands ? w.go.transform.rotation : r * Quaternion.Euler(0f, w.dir > 0f ? 0f : 180f, 0f));
        if (w.stands && dt == 0f) w.go.transform.rotation = r * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        if (w.anim != null) w.anim.Set(w.speed, false, false);
    }

    void OnDestroy() { foreach (var w in walkers) if (w.go != null) Destroy(w.go); walkers.Clear(); }
}
