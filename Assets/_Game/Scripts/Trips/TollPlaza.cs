using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Samruddhi Mahamarg's toll plazas: the entry where the bus leaves Nagpur's streets for the expressway, and the exit
/// before Wardha. A canopy over both carriageways (steel columns, a deep fascia with the Samruddhi Mahamarg board and
/// TOLL PLAZA, lit underneath at night), a FASTag lane sign and a red-and-white boom barrier over every lane, the toll
/// booths off the road at both verges with their collectors. Nothing stands in a lane: the booms hinge at the carriageway's
/// edges and lift as the bus comes up to them (FASTag: the bus's toll is paid by MSRTC's tag, the beep and the amount shown).
/// AI traffic slows through the plaza (TrafficManager) and lifts its carriageway's booms.
/// Built only while the bus is near; set up by GameSession on expressway routes.
/// </summary>
public class TollPlaza : MonoBehaviour
{
    public static readonly List<TollPlaza> All = new List<TollPlaza>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { All.Clear(); }

    public float S { get; private set; }
    public bool Entry { get; private set; }
    public int TollRupees { get; private set; }

    class Boom { public Transform arm; public float lat; public int dir; public float lift, open; }
    readonly List<Boom> booms = new List<Boom>();
    RoadPath road; WorldStreamer ws; BusController bus; StopHud hud;
    GameObject props;
    bool paid, warned;
    Material steel, fascia, roofUnder, lamp, boomMat, boothMat, glassMat, roofTop, pylon;

    /// <summary>The plazas of an expressway route: at the end of the start city's streets and before the end city.</summary>
    public static void PlanTrip(RoadPath road, WorldStreamer ws, float realKm)
    {
        if (road == null || ws == null || ws.spec == null || !ws.spec.expressway) return;
        int toll = Mathf.RoundToInt(realKm * 5.85f / 5f) * 5;                // bus / truck rate, about ₹5.85 a km of the real road
        Sites(ws.spec, road.Length, out float a, out float b, out bool hasA, out bool hasB);
        if (hasA) Create(a, true, toll);
        if (hasB) Create(b, false, toll);
    }

    /// <summary>
    /// Where an expressway route's plazas stand (metres along the road): the entry 420 m past the start city's streets, the
    /// exit 420 m before the end city's, never on a bridge (the booths, islands and booms need the embankment). Shared
    /// with the road builder, which puts the roundabouts on the town side of them (RoadBuilder.Roundabouts).
    /// </summary>
    public static bool Sites(WorldSpec spec, float L, out float a, out float b, out bool hasA, out bool hasB)
    {
        a = spec.cityStart > 0f ? spec.cityStart + 420f : 900f;
        b = spec.cityEnd > 0f ? spec.cityEnd - 420f : L - 900f;
        float a2 = Interchange.ClearOfBridges(spec, a, 70f, 700f, 1), b2 = Interchange.ClearOfBridges(spec, b, 70f, 700f, -1);
        if (a2 > 0f) a = a2;
        if (b2 > 0f) b = b2;
        hasA = spec.expressway && a < L - 2000f;
        hasB = spec.expressway && b > a + 3000f;
        return hasA || hasB;
    }

    static void Create(float s, bool entry, int toll)
    {
        var go = new GameObject(entry ? "TollPlaza_Entry" : "TollPlaza_Exit");
        var t = go.AddComponent<TollPlaza>();
        t.S = s; t.Entry = entry; t.TollRupees = toll;
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        ws = FindAnyObjectByType<WorldStreamer>();
        bus = FindAnyObjectByType<BusController>();
        hud = FindAnyObjectByType<StopHud>();
        if (road == null || bus == null) { enabled = false; return; }
        steel = Mat(new Color(0.72f, 0.74f, 0.76f), 0.5f, 0.6f);
        fascia = Mat(new Color(0.08f, 0.22f, 0.55f), 0.4f, 0f);
        roofUnder = Mat(new Color(0.85f, 0.85f, 0.82f), 0.2f, 0f);
        lamp = Mat(new Color(1f, 0.97f, 0.88f), 0.2f, 0f, true);
        roofTop = Mat(new Color(0.72f, 0.1f, 0.09f), 0.45f, 0f);          // the membrane roofs' red upper face
        pylon = Mat(new Color(0.93f, 0.93f, 0.91f), 0.35f, 0.1f);
        boomMat = Mat(new Color(0.85f, 0.1f, 0.08f), 0.4f, 0f);
        boothMat = Mat(new Color(0.94f, 0.93f, 0.88f), 0.3f, 0f);
        glassMat = TrafficFactory.Glass();
    }

    /// <summary>Speed cap (m/s) for traffic this far before the booms (negative: past them).</summary>
    public static float SlowSpeed(float toLine) => toLine < 120f && toLine > -20f ? Mathf.Lerp(4.5f, 14f, Mathf.Clamp01(toLine / 120f)) : float.MaxValue;

    /// <summary>A traffic vehicle at its lane's boom: up it goes (TrafficManager).</summary>
    public void Lift(float lateral, int dir)
    {
        foreach (var b in booms) if (b.dir == dir && Mathf.Abs(b.lat - lateral) < 7.5f) b.open = 2.5f;     // both arms of its carriageway
    }

    void Update()
    {
        road.Project(bus.transform.position, out float bs, out float blat);
        float d = S - bs;
        bool near = Mathf.Abs(d) < 900f;
        if (near && props == null) Build();
        else if (!near && props != null) { Destroy(props); props = null; booms.Clear(); }
        if (props == null) return;

        int dir = Vector3.Dot(bus.transform.forward, road.DirectionAt(Mathf.Clamp(bs, 0f, road.Length))) >= 0f ? 1 : -1;
        float ahead = d * dir;
        if (!warned && ahead > 0f && ahead < 600f)
        {
            warned = true;
            if (hud != null) hud.Toast(Entry ? "SAMRUDDHI MAHAMARG TOLL PLAZA AHEAD - SLOW DOWN" : "TOLL PLAZA AHEAD - SLOW DOWN", Ic.Route, UiKit.Selected);
        }
        // your bus coming up to the booms: the FASTag is read and its carriageway's booms lift, at any speed (nothing at the
        // plaza stands in a lane or stops the bus; the toast still asks for a slow approach)
        if (ahead < 45f && ahead > -6f)
            foreach (var b in booms)
            {
                if (b.dir != dir) continue;
                b.open = 3f;
                if (!paid)
                {
                    paid = true;
                    if (hud != null) hud.Toast($"FASTAG  ₹{TollRupees:N0} TOLL PAID BY MSRTC", Ic.Check, UiKit.Go);
                }
            }
        foreach (var b in booms)
        {
            if (b.open > 0f) b.open -= Time.deltaTime;
            float want = b.open > 0f ? 1f : 0f;
            b.lift = Mathf.MoveTowards(b.lift, want, Time.deltaTime * (want > b.lift ? 1.6f : 0.9f));
            b.arm.localRotation = Quaternion.Euler(0f, 0f, 82f * b.lift);
        }
    }

    // ------------------------------------------------------------------ the plaza

    void Build()
    {
        props = new GameObject("Plaza");
        props.transform.SetParent(transform, false);
        float half = road.HalfWidthAt(S);
        road.PoseAt(S, 0f, out var c, out var rot);
        var root = props.transform;
        root.SetPositionAndRotation(c, rot);

        // the Samruddhi plaza canopy: a white pylon in the median with an emblem disc at the top, stay cables fanning down to
        // two curved roof wings (one over each carriageway) that sweep up towards the verges, red on top and white underneath,
        // on slim white columns along the booth islands; the blue fascia with the boards hangs under the leading edges
        float span = half + 1.2f, h = 6.4f, depth = 13f, mastTop = 25f;
        var mk = new MeshKit(6);      // 0 steel, 1 fascia, 2 roof underside, 3 lamps, 4 red roof top, 5 white pylon
        float RoofY(float x) { float t = Mathf.Clamp01(Mathf.Abs(x) / span); return h + 0.6f + 2.6f * t * t; }
        const int Seg = 14;
        foreach (int side in new[] { -1, 1 })
            for (int k = 0; k < Seg; k++)
            {
                float x0 = side * (1.2f + (span + 1f - 1.2f) * k / Seg), x1 = side * (1.2f + (span + 1f - 1.2f) * (k + 1) / Seg);
                var a = new Vector3(x0, RoofY(x0), 0f); var b = new Vector3(x1, RoofY(x1), 0f);
                var mid = (a + b) * 0.5f; var dir = b - a;
                var rotSeg = Quaternion.FromToRotation(Vector3.right, dir.normalized);
                var up = rotSeg * Vector3.up;
                float len = dir.magnitude + 0.04f;
                mk.Box(2, mid, rotSeg, new Vector3(len, 0.22f, depth));                                   // white underside
                mk.Box(4, mid + up * 0.16f, rotSeg, new Vector3(len, 0.12f, depth - 0.3f));             // red top
                if (k % 3 == 1)
                    foreach (float z in new[] { -3.2f, 0f, 3.2f })
                        mk.Box(3, mid - up * 0.13f + new Vector3(0f, 0f, z), rotSeg, new Vector3(1.4f, 0.05f, 0.45f));   // lamps
            }
        // the pylon: a tapering mast, the emblem disc (red ring, white face) near the top, a short spire
        mk.Tube(5, new Vector3(0f, 0f, 0f), new Vector3(0f, mastTop, 0f), 0.75f, 0.42f, 12);
        mk.Tube(5, new Vector3(0f, mastTop, 0f), new Vector3(0f, mastTop + 3f, 0f), 0.3f, 0.05f, 8);
        mk.Tube(4, new Vector3(0f, mastTop - 3.2f, -0.18f), new Vector3(0f, mastTop - 3.2f, 0.18f), 1.9f, 1.9f, 20);
        mk.Tube(5, new Vector3(0f, mastTop - 3.2f, -0.24f), new Vector3(0f, mastTop - 3.2f, 0.24f), 1.45f, 1.45f, 20);
        // stay cables from the mast head to the roof wings, on both faces
        foreach (int side in new[] { -1, 1 })
            foreach (float f in new[] { 0.3f, 0.55f, 0.8f, 1.0f })
                foreach (float z in new[] { -depth * 0.42f, depth * 0.42f })
                {
                    float x = side * span * f;
                    mk.Beam(0, new Vector3(0f, mastTop - 0.6f, 0f), new Vector3(x, RoofY(x) + 0.25f, z), 0.05f);
                }
        // slim white columns at the verges and in the median (never in a lane: the wings hang from the cables)
        foreach (float x in new[] { -span, -1.3f, 1.3f, span })
            foreach (float z in new[] { -depth * 0.3f, depth * 0.3f })
                mk.Tube(5, new Vector3(x, 0f, z), new Vector3(x, RoofY(x), z), 0.22f, 0.18f, 10);
        // the fascia under the leading edges (both faces) for the boards
        foreach (float z in new[] { -depth * 0.5f - 0.15f, depth * 0.5f + 0.15f })
            mk.Box(1, new Vector3(0f, h + 0.1f, z), Quaternion.identity, new Vector3(span * 2f + 1.4f, 1.6f, 0.3f));
        mk.Emit(root, "Canopy", new[] { steel, fascia, roofUnder, lamp, roofTop, pylon }, true, true);
        // the boards on the fascia: the Samruddhi Mahamarg board art and TOLL PLAZA, on both faces
        foreach (int face in new[] { -1, 1 })
        {
            if (ws != null)
            {
                var signMat = ws.assets.Sign("gantry_samruddhi");
                if (signMat != null)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Destroy(q.GetComponent<Collider>());
                    q.transform.SetParent(root, false);
                    q.transform.localPosition = new Vector3(-span * 0.45f, h + 0.1f, face * (depth * 0.5f + 0.32f));
                    q.transform.localRotation = Quaternion.Euler(0f, face < 0 ? 0f : 180f, 0f);
                    q.transform.localScale = new Vector3(5.2f, 1.47f, 1f);
                    q.GetComponent<Renderer>().sharedMaterial = signMat;
                }
            }
            var t = CorridorBuilder.Text(root, Entry ? "TOLL PLAZA  -  SAMRUDDHI MAHAMARG ENTRY" : "TOLL PLAZA  -  WARDHA EXIT", 0.62f, Color.white, Vector3.zero);
            t.transform.localPosition = new Vector3(span * 0.3f, h + 0.1f, face * (depth * 0.5f + 0.32f));
            t.transform.localRotation = Quaternion.Euler(0f, face < 0 ? 180f : 0f, 0f);
            var fast = CorridorBuilder.Text(root, "FASTag  ONLY", 0.4f, new Color(1f, 0.85f, 0.2f), Vector3.zero);
            fast.transform.localPosition = new Vector3(span * 0.3f, h - 0.4f, face * (depth * 0.5f + 0.32f));
            fast.transform.localRotation = Quaternion.Euler(0f, face < 0 ? 180f : 0f, 0f);
        }

        // booths off the road at both verges, a collector in each (nothing in the lanes: the road is not widened here);
        // the booms of each carriageway hinge at its edges (the verge and the median), each arm reaching half-way across
        var pf = FindAnyObjectByType<PassengerFactory>();
        var tmpl = pf != null ? pf.placeholderMaterial : null;
        foreach (float x in new[] { -half - 0.4f, half + 0.4f }) Booth(root, x, (int)Mathf.Sign(x), tmpl);
        foreach (int dir in new[] { 1, -1 })
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < road.lanesPerDir; k++) { float lat = road.LaneLateral(S, dir, k); lo = Mathf.Min(lo, lat); hi = Mathf.Max(hi, lat); }
            float lw = road.lanesPerDir > 1 ? (hi - lo) / (road.lanesPerDir - 1) : 3.5f;
            lo -= lw * 0.5f; hi += lw * 0.5f;
            float reach = (hi - lo) * 0.5f - 0.15f, mid = (lo + hi) * 0.5f;
            AddBoom(root, lo - 0.35f, +1, reach, dir, mid);
            AddBoom(root, hi + 0.35f, -1, reach, dir, mid);
        }
    }

    void Booth(Transform root, float x, int side, Material tmpl)
    {
        var t = new GameObject("TollBooth").transform;
        t.SetParent(root, false);
        t.localPosition = new Vector3(x + side * 0.6f, 0f, 0f);
        var mk = new MeshKit(1);
        mk.Box(0, new Vector3(0f, 0.15f, 0f), Quaternion.identity, new Vector3(1.6f, 0.3f, 4.5f));          // island kerb
        mk.Box(0, new Vector3(0f, 1.3f, 0f), Quaternion.identity, new Vector3(1.3f, 2.0f, 2.0f));           // cabin
        mk.Box(0, new Vector3(0f, 2.4f, 0f), Quaternion.identity, new Vector3(1.6f, 0.2f, 2.4f));           // its roof
        mk.Emit(t, "Booth", new[] { boothMat }, false, false);
        if (glassMat != null)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(w.GetComponent<Collider>());
            w.transform.SetParent(t, false);
            w.transform.localPosition = new Vector3(0f, 1.75f, 0f); w.transform.localScale = new Vector3(1.34f, 0.8f, 2.04f);
            w.GetComponent<Renderer>().sharedMaterial = glassMat;
        }
        var man = HumanBuilder.Create(HumanBuilder.Kind.Staff, tmpl);
        man.name = "TollCollector";
        man.transform.SetParent(t, false);
        man.transform.localPosition = new Vector3(0f, 0.3f, 0.3f);
        man.transform.localRotation = Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f);
        man.AddComponent<CrewPose>();
    }

    /// <summary>A boom hinged on a post at the carriageway's edge (post: lateral of the hinge; reachSign +1 reaches right,
    /// -1 left), its arm `reach` metres long; it belongs to the carriageway of direction dir, centred at mid.</summary>
    void AddBoom(Transform root, float post, int reachSign, float reach, int dir, float mid)
    {
        var pivot = new GameObject("BoomPivot").transform;
        pivot.SetParent(root, false);
        pivot.localPosition = new Vector3(post, 1.05f, dir * 1.2f);
        pivot.localRotation = Quaternion.Euler(0f, reachSign > 0 ? 0f : 180f, 0f);
        var housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(housing.GetComponent<Collider>());
        housing.transform.SetParent(root, false);
        housing.transform.localPosition = new Vector3(post, 0.55f, dir * 1.2f);
        housing.transform.localScale = new Vector3(0.35f, 1.1f, 0.35f);
        housing.GetComponent<Renderer>().sharedMaterial = boothMat;
        var arm = new GameObject("BoomArm").transform;
        arm.SetParent(pivot, false);
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.transform.SetParent(arm, false);
        bar.transform.localPosition = new Vector3(reach * 0.5f, 0f, 0f);
        bar.transform.localScale = new Vector3(reach, 0.09f, 0.09f);
        bar.GetComponent<Renderer>().sharedMaterial = boomMat;
        Destroy(bar.GetComponent<Collider>());
        booms.Add(new Boom { arm = arm, lat = mid, dir = dir });
    }

    static Material Mat(Color c, float smooth, float metal, bool glow = false)
    {
        var m = new Material(Gfx.LitShader);
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (glow) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 1.6f); }
        return Gfx.Made(m, metal > 0.4f ? "metal" : "paint");
    }
}
