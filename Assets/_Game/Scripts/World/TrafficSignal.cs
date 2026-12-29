using UnityEngine;

/// <summary>
/// A traffic signal at a city chowk: red, amber and green lamps light in turn (green 25 s, amber 4 s, red 30 s),
/// each signal offset so neighbouring junctions are not in step. The lamps glow brighter at night.
/// </summary>
public class TrafficSignal : MonoBehaviour
{
    public Renderer[] lamps;           // groups of three: red, amber, green
    public float green = 25f, amber = 4f, red = 30f;

    /// <summary>Every signal in the scene (traffic rules and the AI traffic read them).</summary>
    public static readonly System.Collections.Generic.List<TrafficSignal> All = new System.Collections.Generic.List<TrafficSignal>();
    /// <summary>Where along our road its stop line is (metres), and the direction of the traffic it stops (+1 / -1).</summary>
    public float S { get; private set; }
    public int Dir { get; private set; }
    bool resolved, onOurRoad;

    /// <summary>Works out the stop line and direction once; false for a signal on a side street (not on our road).</summary>
    public bool Resolve(RoadPath road)
    {
        if (!resolved && road != null)
        {
            resolved = true;
            road.Project(transform.position, out float s, out float lat);
            S = s;
            Dir = Vector3.Dot(transform.forward, road.DirectionAt(Mathf.Clamp(s, 0f, road.Length))) >= 0f ? 1 : -1;
            onOurRoad = Mathf.Abs(lat) < road.HalfWidthAt(Mathf.Clamp(s, 0f, road.Length)) + 6f;
        }
        return onOurRoad;
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    MaterialPropertyBlock block;
    float offset;
    int lastState = -1;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    static readonly Color[] Lit = { new Color(1f, 0.08f, 0.04f) * 3f, new Color(1f, 0.55f, 0.05f) * 3f, new Color(0.1f, 1f, 0.35f) * 3f };

    void Start()
    {
        block = new MaterialPropertyBlock();
        offset = Mathf.Abs(transform.position.x * 0.37f + transform.position.z * 0.11f) % (green + amber + red);
    }

    /// <summary>0 red, 1 amber, 2 green.</summary>
    public int State
    {
        get
        {
            float t = (Time.time + offset) % (green + amber + red);
            return t < green ? 2 : t < green + amber ? 1 : 0;
        }
    }

    void Update()
    {
        int st = State;
        if (st == lastState || lamps == null) return;
        lastState = st;
        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i] == null) continue;
            int kind = i % 3;
            lamps[i].GetPropertyBlock(block);
            block.SetColor(Emission, kind == st ? Lit[kind] : Color.black);
            lamps[i].SetPropertyBlock(block);
        }
    }
}
