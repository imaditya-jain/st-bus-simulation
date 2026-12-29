using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the graphics effects share: the names of the values they hand to the shaders, their pictures and materials
/// (Resources/Gfx, made by tools/make_gfx_textures.py), and the world they look at.
/// </summary>
public static class Gfx
{
    public static readonly int Noise = Shader.PropertyToID("_STNoise"), Ripple = Shader.PropertyToID("_STRipple"), Waves = Shader.PropertyToID("_STWaves");
    public static readonly int Wet = Shader.PropertyToID("_STWet"), Lane = Shader.PropertyToID("_STLane"), Wind = Shader.PropertyToID("_STWind");

    static readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>();
    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { pictures.Clear(); materials.Clear(); lit = null; }

    /// <summary>A picture from Resources/Gfx.</summary>
    public static Texture2D Picture(string name)
    {
        if (!pictures.TryGetValue(name, out var t) || t == null) pictures[name] = t = Resources.Load<Texture2D>("Gfx/" + name);
        return t;
    }

    /// <summary>
    /// An effect's material, from Resources/Gfx (being there keeps its shader in the build). Null when its shader does not
    /// work on this device or in this version of Unity: the effect then stays away, the game goes on without it.
    /// </summary>
    public static Material Material(string name)
    {
        if (materials.TryGetValue(name, out var m) && m != null) return m;
        var asset = Resources.Load<Material>("Gfx/" + name);
        if (asset == null || asset.shader == null || !asset.shader.isSupported || asset.shader.name.StartsWith("Hidden/InternalError"))
        {
            if (!materials.ContainsKey(name)) Debug.LogWarning($"GFX: no working material \"{name}\": that effect is left out");
            materials[name] = null;
            return null;
        }
        return materials[name] = new Material(asset) { name = name };      // a copy: values set in play never reach the asset
    }

    static readonly Dictionary<Texture, Material> lettering = new Dictionary<Texture, Material>();
    /// <summary>What a TextMesh is drawn with: the font's own material shows through walls, this one does not.</summary>
    public static Material Lettering(Material font)
    {
        if (font == null || font.mainTexture == null) return font;
        if (lettering.TryGetValue(font.mainTexture, out var m) && m != null) return m;
        var ours = Material("Text");
        if (ours == null) return font;
        return lettering[font.mainTexture] = new Material(ours) { name = "Text " + font.name, mainTexture = font.mainTexture };
    }

    static Shader lit;
    /// <summary>The shader of things made at run time: the game's own (STBus/Object), or URP's where that does not work.</summary>
    public static Shader LitShader
    {
        get
        {
            if (lit != null) return lit;
            var m = Resources.Load<Material>("Gfx/Object");
            return lit = m != null && m.shader != null && m.shader.isSupported && m.shader.name == "STBus/Object" ? m.shader : Shader.Find("Universal Render Pipeline/Lit");
        }
    }

    /// <summary>Gives a material made at run time the surface of what it is made of: paint, metal, rubber, plaster, wood, cloth.</summary>
    public static Material Made(Material m, string stuff, float much = 1f, float coat = 0f, float dust = 0f)
    {
        if (m == null || !m.HasProperty("_DetailMap")) return m;
        var picture = Picture("surface_" + stuff);
        if (picture == null) return m;
        (float size, float bump, float gloss, float shade) = stuff == "paint" ? (1.6f, 0.35f, 0.4f, 0.12f) : stuff == "metal" ? (1.5f, 0.6f, 0.5f, 0.3f) : stuff == "rubber" ? (6f, 0.8f, 0.3f, 0.3f)
            : stuff == "wood" ? (0.9f, 0.6f, 0.35f, 0.4f) : stuff == "cloth" ? (5f, 0.5f, 0.3f, 0.25f) : (0.4f, 0.6f, 0.3f, 0.3f);
        m.SetTexture("_DetailMap", picture);
        m.SetFloat("_DetailSize", size); m.SetFloat("_DetailBump", bump * much); m.SetFloat("_DetailGloss", gloss * much); m.SetFloat("_DetailShade", shade * much);
        if (coat > 0f) m.SetFloat("_Coat", coat);
        if (dust > 0f) m.SetFloat("_Dust", dust);
        return m;
    }

    /// <summary>A colour as the lighting adds it up (linear light), whatever colour space the project draws in.</summary>
    public static Color Light(Color display) => display.linear;

    /// <summary>Linear light as this project's shaders pass it about: linear, or display values in the Gamma colour space.</summary>
    /// <summary>Lamps were set for display values; as true light (Linear colour) the dark road takes in far more of it.</summary>
    public static float Lamp => QualitySettings.activeColorSpace == ColorSpace.Linear ? 2.4f : 1f;
    public static Color ToShader(Color linear) => QualitySettings.activeColorSpace == ColorSpace.Linear ? linear : linear.gamma;

    public static float Bright(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

    /// <summary>Moves a towards b, the same whatever the frame rate: most of the way in `seconds`.</summary>
    public static float Ease(float a, float b, float seconds) => Mathf.Lerp(a, b, 1f - Mathf.Exp(-Time.deltaTime * 3f / Mathf.Max(0.01f, seconds)));

    public static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    /// <summary>
    /// A particle system that makes only what it is told to (Emit), in the world's space. It starts at `grow` of its size
    /// and fades in and out; `drag` slows it in the air, `gravity` pulls it down. Its picture is a sheet of four.
    /// </summary>
    public static ParticleSystem Particles(Transform parent, string name, Material m, int max, float grow, float gravity = 0f, float drag = 0f, bool sheet = true)
    {
        var go = new GameObject(name) { layer = 1 };                        // TransparentFX
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max; main.gravityModifier = gravity; main.startSpeed = 0f;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        if (sheet)
        {
            var ts = ps.textureSheetAnimation;
            ts.enabled = true; ts.numTilesX = 2; ts.numTilesY = 2; ts.animation = ParticleSystemAnimationType.WholeSheet;
            ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f); ts.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        }
        if (grow < 0.999f)
        {
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, grow, 0f, 2.2f * (1f - grow)), new Keyframe(1f, 1f, 0.3f * (1f - grow), 0f)));
        }
        var fade = ps.colorOverLifetime; fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;
        if (drag > 0f)
        {
            var slow = ps.limitVelocityOverLifetime; slow.enabled = true;
            slow.limit = 1000f; slow.drag = drag; slow.multiplyDragByParticleSize = false; slow.multiplyDragByParticleVelocity = true;
        }
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m; r.renderMode = ParticleSystemRenderMode.Billboard; r.sortMode = ParticleSystemSortMode.None;
        r.maxParticleSize = 2f; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        ps.Play();
        return ps;
    }

    /// <summary>How many of something made at `rate` a second are due this frame (`owed` carries the rest over).</summary>
    public static int Due(ref float owed, float rate)
    {
        owed = Mathf.Min(owed + rate * Time.deltaTime, 12f);
        int n = (int)owed;
        owed -= n;
        return n;
    }

    /// <summary>The golden hour, 0..1: full with the sun 2 to 9 degrees up in a clear sky. Sun rays, leaves and haze follow it.</summary>
    public static float Golden
    {
        get
        {
            float el = DayNight.SunElevation;
            return Smooth(-2f, 2f, el) * (1f - Smooth(9f, 22f, el)) * (1f - Smooth(0.05f, 0.5f, WeatherSystem.Intensity)) * (1f - DayNight.Shade);
        }
    }

    /// <summary>The wind (m/s) smoke, dust and leaves drift with, the one WetWorld gives the shaders.</summary>
    public static Vector3 WindNow
    {
        get { var w = Shader.GetGlobalVector(Wind); return new Vector3(w.x, 0f, w.y) * (w.z * 2.4f); }
    }
}
