using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A police nakabandi (checkpoint) on the road, the way Maharashtra Police run them: striped barricades and cones narrowing
/// the way, a white police SUV with its red-blue light bar flashing (a constable at the wheel), a POLICE CHECK POST board,
/// and constables in khaki with peaked caps - one in the road who raises his palm to stop the vehicles and waves them on,
/// one checking papers. AI traffic slows to a crawl through it and every third vehicle or so is pulled up for a check, so
/// queues form (TrafficManager); your bus must stop beside the constable for the document check, then he waves you on;
/// driving through costs a fine. The props exist only while your bus is near.
/// PoliceCheckpoint.PlanTrip places one or two on every ordinary route; the "POLICE NAKABANDI" duty mission adds one.
/// </summary>
public class PoliceCheckpoint : MonoBehaviour
{
    public static readonly List<PoliceCheckpoint> All = new List<PoliceCheckpoint>();
    /// <summary>Raised when your bus has been checked and waved on.</summary>
    public static event Action<PoliceCheckpoint> Cleared;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Cleared = null; nextId = 1; }

    /// <summary>The stop line, metres along the road (traffic in both directions is checked).</summary>
    public float S { get; private set; }
    public int Id { get; private set; }
    public bool PlayerCleared => state == Stage.Cleared;

    const float CheckSeconds = 4f, SlowZone = 70f;
    static int nextId = 1;
    enum Stage { Ahead, Warned, Checking, Cleared, Missed }
    Stage state;
    float checkT, flash, waveT;
    RoadPath road; WorldStreamer ws; BusController bus; StopHud hud;
    GameObject props;
    HumanAnimator stopper, checker;
    Renderer red, blue;
    Material redOn, redOff, blueOn, blueOff;

    /// <summary>A checkpoint with its stop line at s (metres along the road).</summary>
    public static PoliceCheckpoint Create(float s)
    {
        var go = new GameObject("PoliceCheckpoint_" + nextId);
        var cp = go.AddComponent<PoliceCheckpoint>();
        cp.S = s; cp.Id = nextId++;
        return cp;
    }

    /// <summary>
    /// One checkpoint on every ordinary route of 15 km or more, two on the long ones: at a believable place (between 15 and
    /// 85 % of the way, well away from the stops, bridges and flyovers, lay-bys and signals). None on the expressway main line.
    /// </summary>
    public static void PlanTrip(RoadPath road, WorldStreamer ws, int seed)
    {
        if (road == null || road.expressway || road.Length < 15000f) return;
        var avoid = new List<(float a, float b)>();
        foreach (var z in FindObjectsByType<BusStop>()) { road.Project(z.transform.position, out float zs, out _); avoid.Add((zs - 350f, zs + 350f)); }
        if (ws != null && ws.spec != null)
        {
            foreach (var br in ws.spec.bridges) avoid.Add((br.s0 - 150f, br.s1 + 150f));
            foreach (var lb in ws.spec.laybys) avoid.Add((lb.s - 200f, lb.s + 200f));
            foreach (var t in ws.spec.tunnels) avoid.Add((t.s0 - 300f, t.s1 + 300f));
        }
        foreach (var sig in TrafficSignal.All) if (sig.Resolve(road)) avoid.Add((sig.S - 200f, sig.S + 200f));
        foreach (var cp in All) avoid.Add((cp.S - 3000f, cp.S + 3000f));
        var r = new System.Random(seed);
        int want = road.Length > 50000f ? 2 : 1;
        for (int n = 0, tries = 0; n < want && tries < 60; tries++)
        {
            float s = road.Length * (0.15f + 0.7f * (float)r.NextDouble());
            bool ok = true;
            foreach (var (a, b) in avoid) if (s > a && s < b) { ok = false; break; }
            if (!ok) continue;
            Create(s);
            avoid.Add((s - 6000f, s + 6000f));
            n++;
        }
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        bus = FindAnyObjectByType<BusController>();
        hud = FindAnyObjectByType<StopHud>();
        if (road == null || bus == null) enabled = false;
    }

    /// <summary>Whether this AI vehicle is pulled up for a check (about one in three, always the same ones).</summary>
    public bool Picks(TrafficVehicle v) => ((v.seed & 0x7fffffff) + Id * 7) % 3 == 0;

    /// <summary>Speed cap (m/s) for traffic this far before the stop line (negative: past it).</summary>
    public static float SlowSpeed(float toLine) => toLine < SlowZone && toLine > -12f ? Mathf.Lerp(3.5f, 9f, Mathf.Clamp01(toLine / SlowZone)) : float.MaxValue;

    void Update()
    {
        road.Project(bus.transform.position, out float bs, out float blat);
        float d = S - bs;                                   // > 0: the line is still ahead of the bus (along +s)
        bool near = Mathf.Abs(d) < 750f;
        if (near && props == null) Build();
        else if (!near && props != null) { Destroy(props); props = null; }
        if (props == null) return;

        // the light bar: red and blue in turn, four times a second
        flash += Time.deltaTime;
        bool phase = Mathf.Repeat(flash * 4f, 2f) < 1f;
        if (red != null) red.sharedMaterial = phase ? redOn : redOff;
        if (blue != null) blue.sharedMaterial = phase ? blueOff : blueOn;

        // your bus (it can meet the checkpoint from either end of the road)
        int dir = Vector3.Dot(bus.transform.forward, road.DirectionAt(Mathf.Clamp(bs, 0f, road.Length))) >= 0f ? 1 : -1;
        float ahead = d * dir;                              // metres to the line in the bus's own direction
        float kmh = bus.SpeedKmh;
        switch (state)
        {
            case Stage.Ahead:
                if (ahead < 260f && ahead > 0f)
                {
                    state = Stage.Warned;
                    if (hud != null) hud.Toast("POLICE NAKABANDI AHEAD - STOP AT THE CONSTABLE", Ic.Warning, UiKit.Selected);
                }
                break;
            case Stage.Warned:
                if (stopper != null) stopper.gesture = 1;
                if (Mathf.Abs(ahead) < 14f && kmh < 2.5f)
                {
                    state = Stage.Checking; checkT = 0f;
                    if (hud != null) hud.Toast("DOCUMENT CHECK...", Ic.Info, UiKit.Selected);
                }
                else if (ahead < -16f && kmh > 10f)
                {
                    state = Stage.Missed;
                    TrafficRules.Penalty("POLICE CHECKPOINT JUMPED", 1000);
                    if (stopper != null) { stopper.gesture = 1; waveT = 3f; }
                }
                break;
            case Stage.Checking:
                if (checker != null) checker.gesture = 3;
                if (stopper != null) stopper.gesture = 1;
                checkT += Time.deltaTime;
                if (kmh > 4f && checkT < CheckSeconds)
                {
                    state = Stage.Missed;                    // drove off in the middle of the check
                    TrafficRules.Penalty("LEFT THE POLICE CHECK", 1000);
                }
                else if (checkT >= CheckSeconds)
                {
                    state = Stage.Cleared;
                    if (hud != null) hud.Toast("PAPERS IN ORDER - DRIVE ON", Ic.Check, UiKit.Go);
                    if (stopper != null) { stopper.gesture = 2; waveT = 6f; }
                    if (checker != null) checker.gesture = 0;
                    Cleared?.Invoke(this);
                }
                break;
        }
        if (waveT > 0f) { waveT -= Time.deltaTime; if (waveT <= 0f && stopper != null) stopper.gesture = state == Stage.Missed ? 0 : 1; }
    }

    /// <summary>A traffic vehicle pulled up at the line: the constable checks it (called by TrafficManager).</summary>
    public void Checking(bool on)
    {
        if (checker != null && state != Stage.Checking) checker.gesture = on ? 3 : 0;
    }

    // ------------------------------------------------------------------ the props

    void Build()
    {
        props = new GameObject("Nakabandi");
        props.transform.SetParent(transform, false);
        var pf = FindAnyObjectByType<PassengerFactory>();
        var tmpl = pf != null ? pf.placeholderMaterial : null;
        float half = road.HalfWidthAt(S);
        var a = ws != null ? ws.assets : null;

        // barricades just off both edges of the road (every lane stays open: nothing to drive round), cones down the middle
        foreach (int side in new[] { -1, 1 })
        {
            foreach (float ds in new[] { -38f, -22f, 14f })
                Barricade(S + ds * side, side * -(half + 1.4f), 0f, a);
            for (float ds = -45f; ds <= 30f; ds += 7.5f) Cone(S + ds * side, side * 0.05f * Mathf.Sign(ds + 0.01f), a);
        }
        // the police SUV off the road on our left, light bar flashing, a constable at the wheel
        road.PoseAt(S + 16f, -(half + 1.6f), out var jp, out var jr);
        var jeep = TrafficFactory.Model("suv", new Color(0.95f, 0.95f, 0.93f), new Color(0.1f, 0.2f, 0.6f), new Color(0.3f, 0.3f, 0.3f));
        jeep.name = "PoliceSUV";
        jeep.transform.SetParent(props.transform, true);
        jeep.transform.SetPositionAndRotation(jp, jr);
        Occupants.Fill(jeep, "Car_SUV", tmpl, 0);
        MakeLightBar(jeep.transform);
        foreach (float sx in new[] { -1f, 1f })
        {
            var t = CorridorBuilder.Text(jeep.transform, "POLICE", 0.32f, new Color(0.1f, 0.2f, 0.65f), Vector3.zero);
            t.transform.localPosition = new Vector3(sx * 0.93f, 0.85f, -0.3f);
            t.transform.localRotation = Quaternion.Euler(0f, sx > 0f ? -90f : 90f, 0f);
        }
        // the board
        road.PoseAt(S - 70f, -(half + 1.8f), out var bp, out var br);
        var board = new GameObject("CheckPostBoard").transform;
        board.SetParent(props.transform, true);
        board.SetPositionAndRotation(bp, br * Quaternion.Euler(0f, 180f, 0f));
        Part(board, new Vector3(-1.2f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 0.12f), a?.post);
        Part(board, new Vector3(1.2f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 0.12f), a?.post);
        Part(board, new Vector3(0f, 2.6f, 0f), new Vector3(3.0f, 1.3f, 0.06f), a?.signBlue);
        var txt = CorridorBuilder.Text(board, "POLICE CHECK POST\nNAKABANDI - STOP", 0.36f, Color.white, Vector3.zero);
        txt.transform.localPosition = new Vector3(0f, 2.6f, -0.04f);

        // the constables: one in the road at the line (stop / wave on), one with the papers, one by the SUV
        stopper = Constable(tmpl, S + 1.5f, -(half + 0.7f), 180f);      // off the road edge: signalling, never in a lane
        checker = Constable(tmpl, S + 4f, -(half + 0.4f), 120f);
        Constable(tmpl, S + 19f, -(half + 0.2f), 200f);
        Constable(tmpl, S - 1.5f, half + 0.7f, 0f);                      // and one for the other side of the road
        stopper.gesture = 1;
    }

    HumanAnimator Constable(Material tmpl, float s, float lat, float yaw)
    {
        var h = HumanBuilder.Create(HumanBuilder.Kind.Police, tmpl);
        h.name = "Constable";
        h.transform.SetParent(props.transform, true);
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), lat, out var p, out var r);
        h.transform.SetPositionAndRotation(p, r * Quaternion.Euler(0f, yaw, 0f));
        var anim = h.GetComponent<HumanAnimator>();
        h.AddComponent<CrewPose>();
        return anim;
    }

    void Barricade(float s, float lat, float yaw, WorldAssets a)
    {
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), lat, out var p, out var r);
        var t = new GameObject("Barricade").transform;
        t.SetParent(props.transform, true);
        t.SetPositionAndRotation(p, r * Quaternion.Euler(0f, 90f + yaw, 0f));         // board along the road
        var board = Part(t, new Vector3(0f, 0.85f, 0f), new Vector3(2.4f, 0.5f, 0.06f), a?.barricade);

        foreach (float x in new[] { -1.0f, 1.0f })
        {
            Part(t, new Vector3(x, 0.45f, 0.12f), new Vector3(0.06f, 0.95f, 0.06f), a?.steel).transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            Part(t, new Vector3(x, 0.45f, -0.12f), new Vector3(0.06f, 0.95f, 0.06f), a?.steel).transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
        }
    }

    void Cone(float s, float lat, WorldAssets a)
    {
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), lat, out var p, out var r);
        var mk = new MeshKit(1);
        mk.m = Matrix4x4.TRS(p, r, Vector3.one);
        mk.Tube(0, new Vector3(0f, 0.02f, 0f), new Vector3(0f, 0.7f, 0f), 0.16f, 0.03f, 10);
        mk.Box(0, new Vector3(0f, 0.015f, 0f), Quaternion.identity, new Vector3(0.38f, 0.03f, 0.38f));
        mk.Emit(props.transform, "Cone", new[] { a != null && a.cone != null ? a.cone : Mat(new Color(0.95f, 0.4f, 0.05f), false) }, false, false);
    }

    GameObject Part(Transform parent, Vector3 local, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = local; g.transform.localScale = size;
        var mr = g.GetComponent<Renderer>();
        if (m != null) mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g;
    }

    void MakeLightBar(Transform jeep)
    {
        redOn = Mat(new Color(1f, 0.08f, 0.05f), true); redOff = Mat(new Color(0.35f, 0.04f, 0.03f), false);
        blueOn = Mat(new Color(0.1f, 0.3f, 1f), true); blueOff = Mat(new Color(0.03f, 0.08f, 0.3f), false);
        var roof = VehicleKit.CarSeats(2).y + 1.15f;
        Part(jeep, new Vector3(0f, roof - 0.04f, 0.15f), new Vector3(1.1f, 0.05f, 0.22f), null).GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.1f, 0.1f, 0.1f), false);
        red = Part(jeep, new Vector3(-0.3f, roof + 0.04f, 0.15f), new Vector3(0.5f, 0.12f, 0.18f), redOn).GetComponent<Renderer>();
        blue = Part(jeep, new Vector3(0.3f, roof + 0.04f, 0.15f), new Vector3(0.5f, 0.12f, 0.18f), blueOff).GetComponent<Renderer>();
    }

    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    static Material Mat(Color c, bool glow)
    {
        string key = ColorUtility.ToHtmlStringRGB(c) + glow;
        if (mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        if (glow) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 3f); }
        mats[key] = m;
        return m;
    }
}
