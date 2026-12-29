using UnityEngine;

/// <summary>
/// Windscreen wipers and the rain on the glass:
///   modes      OFF, INT (one sweep every 4 s), SLOW, FAST, AUTO (speed follows the rain); U or the HUD button cycles them
///   blades     two arms pivoting at the bottom of the split windscreen sweep 0..95 degrees and back
///   rain       drops land on the glass (more in heavier rain and at speed), run down slowly, and are wiped away where the
///              blades pass; seen from the driver's seat as a texture on the inside of the windscreen
/// The motor sound is played by BusAudio when WiperMoving is true.
/// </summary>
public class BusWipers : MonoBehaviour
{
    public enum Mode { Off, Intermittent, Slow, Fast, Auto }
    public Transform[] pivots;           // local +y up the glass, rotate about local z
    public Renderer glass;               // quad on the inside of the windscreen showing the drops
    public float sweep = 95f;

    public Mode Current { get; private set; } = Mode.Auto;
    public bool WiperMoving { get; private set; }

    BusInput input;
    BusController bus;
    float phase, pause;
    float lastAngle;
    Texture2D tex;
    Color32[] px;
    float[] wet;
    const int W = 128, H = 64;
    float timer;
    System.Random rnd = new System.Random(7);

    void Awake() { input = GetComponent<BusInput>(); bus = GetComponent<BusController>(); }
    void OnEnable() { if (input != null) input.WipersPressed += Cycle; }
    void OnDisable() { if (input != null) input.WipersPressed -= Cycle; }

    public void Cycle() => Current = (Mode)(((int)Current + 1) % 5);
    public static string Label(Mode m) => m == Mode.Off ? "OFF" : m == Mode.Intermittent ? "INT" : m == Mode.Slow ? "LO" : m == Mode.Fast ? "HI" : "AUTO";

    void Start()
    {
        if (glass == null) return;
        tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        px = new Color32[W * H];
        wet = new float[W * H];
        tex.SetPixels32(px); tex.Apply();
        var m = glass.material;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
    }

    float Period()
    {
        switch (Current)
        {
            case Mode.Fast: return 0.9f;
            case Mode.Slow: return 1.6f;
            case Mode.Intermittent: return 1.6f;
            case Mode.Auto:
                float r = WeatherSystem.Intensity;
                return r < 0.05f ? 0f : r < 0.35f ? 1.6f : r < 0.7f ? 1.25f : 0.9f;
            default: return 0f;
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float period = Period();
        bool intermittent = Current == Mode.Intermittent || (Current == Mode.Auto && WeatherSystem.Intensity < 0.2f && period > 0f);
        if (pause > 0f) pause -= dt;
        else if (period > 0f || phase > 0f)
        {
            phase += dt / Mathf.Max(0.4f, period == 0f ? 1.2f : period);
            if (phase >= 1f)
            {
                phase = 0f;
                if (intermittent) pause = 3.5f;
            }
        }
        // a sweep goes up and back: 0 -> 1 -> 0 over one period, eased at the ends like a crank
        float t = phase < 0.5f ? phase * 2f : (1f - phase) * 2f;
        float angle = Mathf.SmoothStep(0f, 1f, t) * sweep;
        WiperMoving = phase > 0f;
        if (pivots != null)
            for (int i = 0; i < pivots.Length; i++)
                if (pivots[i] != null) pivots[i].localRotation = Quaternion.Euler(0f, 0f, angle);

        Rain(dt, lastAngle, angle);
        lastAngle = angle;
    }

    /// <summary>Drops arrive, slide a little, dry; the blades clear the wedge they swept since the last frame.</summary>
    void Rain(float dt, float a0, float a1)
    {
        if (tex == null) return;
        timer += dt;
        if (timer < 1f / 20f) return;
        float step = timer; timer = 0f;
        float rain = WeatherSystem.Intensity;
        float speed = bus != null ? bus.SpeedKmh : 0f;
        int drops = Mathf.RoundToInt(rain * (40f + speed * 0.8f) * step * 10f);
        for (int k = 0; k < drops; k++)
        {
            int cx = rnd.Next(W), cy = rnd.Next(H); int r = rnd.Next(0, 2);
            float a = 0.5f + (float)rnd.NextDouble() * 0.5f;
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    int ix = cx + x, iy = cy + y;
                    if (ix < 0 || iy < 0 || ix >= W || iy >= H) continue;
                    int i = iy * W + ix; wet[i] = Mathf.Max(wet[i], a);
                }
        }
        // evaporate (slowly in rain, quicker when dry); at speed, the airflow pushes drops up the glass
        float dry = rain > 0.05f ? 0.02f : 0.25f;
        for (int i = 0; i < wet.Length; i++) wet[i] = Mathf.Max(0f, wet[i] - dry * step);
        // wipe: two pivots at the bottom of the glass, blades as long as most of its height
        if (Mathf.Abs(a1 - a0) > 0.01f)
        {
            float lo = Mathf.Min(a0, a1), hi = Mathf.Max(a0, a1);
            foreach (float pu in new[] { 0.23f, 0.70f })
            {
                float pxp = pu * W, pyp = 0f, len = H * 0.86f;          // texture pixels are square on the glass (2.3 m x 1.1 m)
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float dx = x - pxp, dy = y - pyp;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d > len || d < 2f) continue;
                        float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;      // 0 = the blade at rest (pointing right), 90 = straight up
                        if (ang >= lo - 2f && ang <= hi + 2f) wet[y * W + x] = 0f;
                    }
            }
        }
        for (int i = 0; i < wet.Length; i++)
        {
            byte a = (byte)(Mathf.Clamp01(wet[i]) * 150f);
            px[i] = new Color32(210, 222, 235, a);
        }
        tex.SetPixels32(px);
        tex.Apply(false);
    }
}
