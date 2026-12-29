using UnityEngine;

/// <summary>
/// Rain on the ground. The roads, footpaths, barriers and tin roofs (STBus/Surface) read these values: they darken and shine
/// as the rain sets in, puddles fill the low spots, rings run where drops fall, and it all dries slowly afterwards.
/// (WeatherSystem had looked for materials named Road_Asphalt in the scene when the trip started; the streamed road's are
/// named after their route and are built later, so no road had ever got wet.)
/// It also gives those shaders the noise they share and the width of a lane, for the tyres' tracks.
/// </summary>
public class WetWorld : MonoBehaviour
{
    /// <summary>0 dry .. 1 soaked.</summary>
    public static float Wet { get; private set; }
    /// <summary>0 none .. 1 the hollows are full.</summary>
    public static float Puddles { get; private set; }

    GfxDirector director;
    bool started, damp;

    void Awake() { director = GetComponent<GfxDirector>(); Clear(); }

    /// <summary>The road as wet as the weather makes it, at once (the weather was changed: check pictures).</summary>
    public void Settle() => started = false;

    void OnDestroy() => Clear();

    static void Clear()
    {
        Wet = Puddles = 0f;
        Shader.SetGlobalVector(Gfx.Wet, Vector4.zero);
        Shader.SetGlobalVector(Gfx.Lane, Vector4.zero);
    }

    void Start()
    {
        var noise = Gfx.Picture("noise"); var ripple = Gfx.Picture("ripple"); var waves = Gfx.Picture("water");
        Shader.SetGlobalTexture(Gfx.Noise, noise != null ? noise : Texture2D.grayTexture);
        Shader.SetGlobalTexture(Gfx.Ripple, ripple != null ? ripple : Texture2D.blackTexture);
        Shader.SetGlobalTexture(Gfx.Waves, waves != null ? waves : Texture2D.grayTexture);
    }

    void Update()
    {
        float rain = WeatherSystem.Intensity;
        // the road soaks in seconds and dries over minutes; the puddles take longer both ways
        float wet = Gfx.Smooth(0.02f, 0.45f, rain), full = Gfx.Smooth(0.15f, 1f, rain);
        if (!started)
        {
            started = WeatherSystem.Instance == null || Time.timeSinceLevelLoad > 0.1f;
            Wet = wet; Puddles = full;                                     // a trip starts in its weather, and on its road
        }
        else
        {
            Wet = Mathf.MoveTowards(Wet, wet, Time.deltaTime / (wet > Wet ? 12f : 150f));
            Puddles = Mathf.MoveTowards(Puddles, full, Time.deltaTime / (full > Puddles ? 40f : 220f));
        }
        if (!damp && Wet > 0.25f) DampLand();
        // under a roof (a tunnel's bore) no rain falls and the road is dry
        float open = 1f - DayNight.Shade;
        Shader.SetGlobalVector(Gfx.Wet, new Vector4(Wet * Mathf.Lerp(0.15f, 1f, open), Puddles * open, rain * open, Time.time % 3600f));

        // the wind over water, grass and mist: stronger ahead of a storm
        float gust = 0.5f + 0.5f * Mathf.PerlinNoise(Time.time * 0.13f, 3.7f), blow = Mathf.Lerp(0.35f, 1f, rain) * gust;
        Shader.SetGlobalVector(Gfx.Wind, new Vector4(0.86f, 0.51f, blow, Time.time % 3600f));

        var road = director.Road;
        if (road == null || road.points == null || road.points.Length < 2) return;
        int lanes = road.LanesAt(director.S);
        float median = road.MedianAt(director.S) * 0.5f, width = (road.CarriageHalfAt(director.S) - median) / Mathf.Max(1, lanes);
        Shader.SetGlobalVector(Gfx.Lane, new Vector4(median, Mathf.Clamp(width, 2.6f, 4.5f), lanes, 1f));
    }

    /// <summary>
    /// The land wet with the road: darker soil and grass with a dull shine. Done once in a rainy trip (the weather is chosen
    /// before it starts), on copies of the terrain's layers, for the tiles standing now and those still to be built.
    /// </summary>
    void DampLand()
    {
        var ws = director.World;
        if (ws == null || ws.assets == null || ws.assets.layers == null) return;
        damp = true;
        float much = Mathf.Lerp(0.6f, 1f, Puddles);
        // soaked soil sends back about half the light; in the Gamma colour space the pictures' values are display values
        float dark = Mathf.Lerp(1f, QualitySettings.activeColorSpace == ColorSpace.Linear ? 0.50f : 0.73f, much);
        var layers = new TerrainLayer[ws.assets.layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            var l = ws.assets.layers[i];
            if (l == null) continue;
            string name = l.name;
            layers[i] = l = Instantiate(l);
            l.name = name;
            bool green = name.Contains("Green") || name.Contains("Crop");
            var hi = l.diffuseRemapMax; float d = green ? Mathf.Lerp(dark, 1f, 0.35f) : dark;
            l.diffuseRemapMax = new Vector4(hi.x * d, hi.y * d, hi.z * d, hi.w);
            l.smoothness = (green ? 0.30f : 0.46f) * much;
            var low = l.maskMapRemapMin; low.w = l.smoothness; l.maskMapRemapMin = low;
        }
        ws.assets.layers = layers;
        foreach (var t in Terrain.activeTerrains) if (t.groupingID == 7 && t.terrainData != null) t.terrainData.terrainLayers = layers;
        var patch = GetComponent<GroundPatch>();
        if (patch != null) patch.Refresh();
    }
}
