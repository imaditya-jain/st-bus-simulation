using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Traffic police at the town junctions: at about half of the signalled chowks on your road a constable in khaki and a
/// peaked cap stands on a striped pedestal under the red-and-white traffic umbrella, and directs the traffic in step with
/// the lights - his palm raised to your side of the road on red, waving it on with a sweep of the arm on green. Each one is
/// put up only while your bus is within a few hundred metres (cheap on a phone). Added by GameSession.
/// </summary>
public class JunctionPolice : MonoBehaviour
{
    class Post { public TrafficSignal sig; public GameObject go; public HumanAnimator cop; public PullOver pull; }

    /// <summary>
    /// A post's pull-over point just past the stop line: about one in five two-wheelers and autos in the kerb lane is
    /// waved to a stop there and its papers checked (15-25 s, TrafficManager), the constable with the papers in his hand.
    /// </summary>
    public class PullOver
    {
        public float s; public int dir, id; public float checkUntil;
        public bool Picks(TrafficVehicle v) => ((v.seed & 0x7fffffff) + id * 13) % 5 == 0;
        public void Checking(float seconds) { checkUntil = Time.time + seconds; }
    }
    public static readonly List<PullOver> PullOvers = new List<PullOver>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { PullOvers.Clear(); }
    static int nextId = 5000;

    readonly List<Post> posts = new List<Post>();
    RoadPath road; BusController bus;
    Material pedestal, umbrellaRed, umbrellaWhite, pole;
    float tick;

    void Start()
    {
        road = FindAnyObjectByType<RoadPath>();
        bus = FindAnyObjectByType<BusController>();
        if (road == null || bus == null) { enabled = false; return; }
        foreach (var sig in TrafficSignal.All)
            if (sig.Resolve(road) && Mathf.Abs(Mathf.RoundToInt(sig.transform.position.x * 3.7f + sig.transform.position.z * 5.3f)) % 2 == 0) posts.Add(new Post { sig = sig });   // about half, always the same ones
        pedestal = Mat(new Color(0.92f, 0.92f, 0.9f)); pole = Mat(new Color(0.15f, 0.15f, 0.16f));
        umbrellaRed = Mat(new Color(0.8f, 0.1f, 0.08f)); umbrellaWhite = Mat(new Color(0.95f, 0.95f, 0.93f));
    }

    void OnDisable() { foreach (var p in posts) if (p.pull != null) PullOvers.Remove(p.pull); }

    void Update()
    {
        tick -= Time.deltaTime;
        if (tick <= 0f)
        {
            tick = 0.5f;
            road.Project(bus.transform.position, out float bs, out _);
            foreach (var p in posts)
            {
                bool near = Mathf.Abs(p.sig.S - bs) < 450f;
                if (near && p.go == null)
                {
                    Raise(p);
                    p.pull = new PullOver { s = p.sig.S + p.sig.Dir * 10f, dir = p.sig.Dir, id = nextId++ };
                    PullOvers.Add(p.pull);
                }
                else if (!near && p.go != null) { Destroy(p.go); p.go = null; p.cop = null; PullOvers.Remove(p.pull); p.pull = null; }
            }
        }
        // the hand signals follow the light of our side of the road
        foreach (var p in posts)
            if (p.cop != null) p.cop.gesture = p.pull != null && Time.time < p.pull.checkUntil ? 3 : p.sig.State == 2 ? 2 : 1;
    }

    void Raise(Post p)
    {
        float s = p.sig.S + p.sig.Dir * 6f;                          // just past the stop line, in the junction
        float half = road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length));
        float lat = -(half + 0.9f) * p.sig.Dir;                       // on the kerb at the corner of our side: never in the junction
        road.PoseAt(Mathf.Clamp(s, 0f, road.Length), lat, out var pos, out var rot);
        var root = new GameObject("TrafficPolicePost").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(pos, rot);
        // the pedestal (striped), the umbrella on its pole
        var mk = new MeshKit(2);
        mk.Tube(0, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.3f, 0f), 0.42f, 0.42f, 16);
        mk.Tube(1, new Vector3(0f, 0.1f, 0f), new Vector3(0f, 0.2f, 0f), 0.425f, 0.425f, 16, 1f, false);
        mk.Emit(root, "Pedestal", new[] { pedestal, pole }, false, false);
        var um = new MeshKit(3);
        um.Tube(0, new Vector3(0.3f, 0.3f, -0.25f), new Vector3(0.3f, 2.55f, -0.25f), 0.025f, 0.025f, 6);
        for (int k = 0; k < 8; k++)
        {
            float a0 = k / 8f * Mathf.PI * 2f, a1 = (k + 1) / 8f * Mathf.PI * 2f;
            var c = new Vector3(0.3f, 2.75f, -0.25f);
            var e0 = c + new Vector3(Mathf.Cos(a0) * 0.95f, -0.38f, Mathf.Sin(a0) * 0.95f);
            var e1 = c + new Vector3(Mathf.Cos(a1) * 0.95f, -0.38f, Mathf.Sin(a1) * 0.95f);
            um.Tri(1 + (k & 1), c, e1, e0);
            um.Tri(1 + (k & 1), c, e0, e1);
        }
        um.Emit(root, "Umbrella", new[] { pole, umbrellaRed, umbrellaWhite }, false, true);
        var pf = FindAnyObjectByType<PassengerFactory>();
        var cop = HumanBuilder.Create(HumanBuilder.Kind.Police, pf != null ? pf.placeholderMaterial : null);
        cop.name = "TrafficConstable";
        cop.transform.SetParent(root, false);
        cop.transform.localPosition = new Vector3(0f, 0.3f, 0f);
        cop.transform.localRotation = Quaternion.Euler(0f, p.sig.Dir > 0 ? 180f : 0f, 0f);     // facing the traffic he holds
        cop.AddComponent<CrewPose>();
        p.go = root.gameObject;
        p.cop = cop.GetComponent<HumanAnimator>();
    }

    static Material Mat(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.3f);
        return m;
    }
}
