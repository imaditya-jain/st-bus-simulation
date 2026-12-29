using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The picture's colours by the hour and the weather, on top of the look the scene builders saved (LookDev.PostProfile): cool
/// blue shadows and warm lamplight at night, amber light against teal shadows when the sun is low, a neutral day (no added
/// saturation: it had made the land look like a toy's), a flat, cold, washed-out light in the rain; and more glow round the
/// lamps the darker it is. It also gives back the split toning and the shadows' and highlights' tints that LookDev sets and
/// the saved profile had lost.
/// Works on this scene's own copy of the profile (PostFxQuality); the player's choice is Settings > EFFECTS.
/// </summary>
[DefaultExecutionOrder(210)]
public class ColorGrade : MonoBehaviour
{
    /// <summary>One moment's look. The toning colours are neutral at a half grey.</summary>
    struct Look
    {
        public float exposure, contrast, saturation, warm, tint, glow, spread, threshold, vignette, balance;
        public Color shadows, highlights;

        public static Look Mix(in Look a, in Look b, float t) => new Look
        {
            exposure = Mathf.Lerp(a.exposure, b.exposure, t), contrast = Mathf.Lerp(a.contrast, b.contrast, t), saturation = Mathf.Lerp(a.saturation, b.saturation, t),
            warm = Mathf.Lerp(a.warm, b.warm, t), tint = Mathf.Lerp(a.tint, b.tint, t), glow = Mathf.Lerp(a.glow, b.glow, t), spread = Mathf.Lerp(a.spread, b.spread, t),
            threshold = Mathf.Lerp(a.threshold, b.threshold, t), vignette = Mathf.Lerp(a.vignette, b.vignette, t), balance = Mathf.Lerp(a.balance, b.balance, t),
            shadows = Color.Lerp(a.shadows, b.shadows, t), highlights = Color.Lerp(a.highlights, b.highlights, t),
        };
    }

    static Color C(float r, float g, float b) => new Color(r, g, b);

    // by the sun's height, as DayNight's own colours: night, blue hour, sunrise and sunset, golden hour, day.
    // exposure, contrast, saturation, warmth and tint are added to the saved profile's; glow multiplies its bloom
    static readonly float[] Keys = { -12f, -5f, 1f, 9f, 24f };
    static readonly Look[] Hours =
    {
        new Look { exposure = 0.06f, contrast = 2f, saturation = -5f, warm = -9f, tint = 0f, glow = 1.45f, spread = 0.70f, threshold = 0.95f, vignette = 0.05f, balance = -8f, shadows = C(0.41f, 0.47f, 0.60f), highlights = C(0.60f, 0.53f, 0.43f) },
        new Look { exposure = 0.45f, contrast = 0f, saturation = -10f, warm = -6f, tint = -4f, glow = 1.4f, spread = 0.70f, threshold = 0.95f, vignette = 0.03f, balance = 0f, shadows = C(0.45f, 0.49f, 0.56f), highlights = C(0.58f, 0.52f, 0.46f) },
        new Look { exposure = 0.02f, contrast = 2f, saturation = 5f, warm = 9f, tint = 2f, glow = 1.35f, spread = 0.70f, threshold = 1.0f, vignette = 0.02f, balance = -6f, shadows = C(0.40f, 0.47f, 0.57f), highlights = C(0.66f, 0.53f, 0.38f) },
        new Look { exposure = 0f, contrast = 2f, saturation = 3f, warm = 6f, tint = 0f, glow = 1.15f, spread = 0.66f, threshold = 1.05f, vignette = 0f, balance = -10f, shadows = C(0.42f, 0.48f, 0.55f), highlights = C(0.62f, 0.53f, 0.42f) },
        new Look { exposure = 0f, contrast = 0f, saturation = 0f, warm = 0f, tint = 0f, glow = 1f, spread = 0.62f, threshold = 1.05f, vignette = 0f, balance = -12f, shadows = C(0.46f, 0.49f, 0.53f), highlights = C(0.54f, 0.51f, 0.47f) },
    };
    // full rain by day, and at night (the lamps' colours stay)
    static readonly Look RainDay = new Look { exposure = -0.04f, contrast = -6f, saturation = -16f, warm = -13f, tint = -2f, glow = 1.2f, spread = 0.72f, threshold = 1.0f, vignette = 0.05f, balance = 5f, shadows = C(0.44f, 0.49f, 0.56f), highlights = C(0.48f, 0.51f, 0.53f) };
    static readonly Look RainNight = new Look { exposure = 0.05f, contrast = 0f, saturation = -8f, warm = -10f, tint = 0f, glow = 1.7f, spread = 0.75f, threshold = 0.92f, vignette = 0.06f, balance = 0f, shadows = C(0.41f, 0.47f, 0.60f), highlights = C(0.58f, 0.53f, 0.45f) };
    // a tunnel's sodium lamps
    static readonly Look Bore = new Look { exposure = 0.05f, contrast = 0f, saturation = -4f, warm = 10f, tint = -2f, glow = 1.4f, spread = 0.68f, threshold = 0.95f, vignette = 0.04f, balance = 0f, shadows = C(0.46f, 0.48f, 0.50f), highlights = C(0.58f, 0.52f, 0.42f) };

    PostFxQuality post;
    ColorAdjustments adjust; WhiteBalance white; SplitToning split; ShadowsMidtonesHighlights bands; Vignette vignette; Bloom bloom; FilmGrain grain;
    float exposure0, contrast0, saturation0, warm0, tint0, glow0, vignette0;
    float timer;
    int version = -1;

    void Start()
    {
        post = FindAnyObjectByType<PostFxQuality>();
        var volume = post != null ? post.GetComponent<Volume>() : null;
        var profile = volume != null ? volume.profile : null;                // this scene's own copy
        if (profile == null) { enabled = false; return; }
        T Part<T>() where T : VolumeComponent => profile.TryGet<T>(out var part) ? part : profile.Add<T>(false);
        adjust = Part<ColorAdjustments>(); white = Part<WhiteBalance>(); split = Part<SplitToning>(); bands = Part<ShadowsMidtonesHighlights>();
        vignette = Part<Vignette>(); bloom = Part<Bloom>(); grain = Part<FilmGrain>();
        exposure0 = adjust.postExposure.value; contrast0 = adjust.contrast.value; saturation0 = adjust.saturation.value;
        warm0 = white.temperature.value; tint0 = white.tint.value; glow0 = bloom.intensity.value; vignette0 = vignette.intensity.value;
        // LookDev's, at half strength: the look was judged without them
        bands.shadows.Override(new Vector4(0.985f, 1f, 1.02f, -0.02f));
        bands.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
        bands.highlights.Override(new Vector4(1.015f, 1.005f, 0.985f, 0.01f));
        grain.type.Override(FilmGrainLookup.Thin1); grain.response.Override(0.85f); grain.intensity.Override(0f);
        Apply();
    }

    void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f && version == GameSettings.Version) return;
        timer = 0.1f; version = GameSettings.Version;
        Apply();
    }

    void Apply()
    {
        float el = DayNight.SunElevation, rain = Gfx.Smooth(0.05f, 0.9f, WeatherSystem.Intensity), shade = DayNight.Shade;
        if (RenderSettings.sun != null && FindDay() == null) el = Mathf.Asin(Mathf.Clamp(-RenderSettings.sun.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;    // the menu
        int k = 0;
        while (k < Keys.Length - 2 && el > Keys[k + 1]) k++;
        var look = Look.Mix(Hours[k], Hours[k + 1], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Keys[k], Keys[k + 1], el)));
        if (rain > 0f) look = Look.Mix(look, Look.Mix(RainNight, RainDay, Gfx.Smooth(-6f, 6f, el)), rain * 0.9f);
        if (shade > 0f) look = Look.Mix(look, Bore, shade);

        // the eye (and any camera) opens up as the light goes: the golden hour glows, it is not a dark afternoon
        float open = QualitySettings.activeColorSpace != ColorSpace.Linear ? 0f
                   : Mathf.Lerp(Mathf.Lerp(0.9f, 0.95f, Gfx.Smooth(-12f, -1f, el)), 0.3f, Gfx.Smooth(7f, 28f, el)) + 0.25f * rain * Gfx.Smooth(0f, 12f, el)
                   + 0.12f * Gfx.Golden * (1f - rain);
        adjust.postExposure.Override(exposure0 + look.exposure + open * (1f - shade));
        adjust.contrast.Override(contrast0 + look.contrast);
        adjust.saturation.Override(saturation0 + look.saturation);
        white.temperature.Override(warm0 + look.warm);
        white.tint.Override(tint0 + look.tint);
        split.shadows.Override(look.shadows);
        split.highlights.Override(look.highlights);
        split.balance.Override(look.balance);
        vignette.intensity.Override(vignette0 + look.vignette);
        bloom.intensity.Override(glow0 * look.glow);
        bloom.scatter.Override(look.spread);
        bloom.threshold.Override(look.threshold);
        // a little grain in the dark, as any camera has (Ultra's grading)
        grain.intensity.Override(GameSettings.Level(GameSettings.Effect.Grading) == 2 ? 0.16f * (1f - Gfx.Smooth(-8f, 4f, el)) : 0f);
    }

    DayNight day; bool looked;
    DayNight FindDay() { if (!looked) { looked = true; day = FindAnyObjectByType<DayNight>(); } return day; }
}
