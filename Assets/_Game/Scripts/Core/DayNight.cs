using System;
using UnityEngine;

/// <summary>
/// Sun, moon, sky, fog and ambient light follow the GameClock like the real sky over Vidarbha:
/// the sun's position is worked out from the latitude and longitude of Nagpur, today's date and Indian Standard Time,
/// so sunrise and sunset come at the real times for the season (about 06:50 / 17:40 in December, 05:45 / 19:00 in June).
/// Colours go through night, blue hour, golden hour and day (warm low sun, long shadows, orange fog at sunset).
/// Street lamps (emissive heads named Stand_Lamp or StreetLamp) switch on one by one at dusk and fade off at dawn;
/// the bus headlights come on when the sun is about to set. N (keyboard) skips an hour for testing.
/// World axes: +z north, +x east.
/// </summary>
public class DayNight : MonoBehaviour
{
    public static bool IsNight { get; private set; }
    /// <summary>Sun elevation in degrees (negative below the horizon).</summary>
    public static float SunElevation { get; private set; } = 45f;
    public static event Action<bool> NightChanged;
    /// <summary>Street lamps on (dusk to dawn, and in a dark storm).</summary>
    public static bool LampsOn { get; private set; }
    /// <summary>0 day .. 1 night: how brightly windows and shop signs glow.</summary>
    public static float WindowGlow { get; private set; }

    public Light sun;
    [Header("Place (Nagpur)")]
    public float latitude = 21.15f;
    public float longitude = 79.09f;

    // colour keys by sun elevation: night, blue hour, sunrise/sunset, golden hour, day
    static readonly float[] Keys = { -14f, -6f, 0f, 8f, 25f };
    static readonly Color[] SkyAmbient = { C(0.060f, 0.075f, 0.125f), C(0.09f, 0.11f, 0.24f), C(0.30f, 0.30f, 0.45f), C(0.42f, 0.47f, 0.62f), C(0.52f, 0.62f, 0.82f) };
    static readonly Color[] HorizonAmbient = { C(0.048f, 0.055f, 0.085f), C(0.16f, 0.13f, 0.21f), C(0.62f, 0.38f, 0.26f), C(0.66f, 0.56f, 0.44f), C(0.60f, 0.62f, 0.62f) };
    static readonly Color[] GroundAmbient = { C(0.030f, 0.030f, 0.036f), C(0.05f, 0.045f, 0.06f), C(0.20f, 0.14f, 0.10f), C(0.28f, 0.24f, 0.18f), C(0.34f, 0.30f, 0.23f) };
    static readonly Color[] FogColour = { C(0.025f, 0.032f, 0.06f), C(0.16f, 0.17f, 0.30f), C(0.85f, 0.52f, 0.34f), C(0.84f, 0.74f, 0.62f), C(0.76f, 0.83f, 0.90f) };
    static readonly Color[] SunColour = { C(1f, 0.35f, 0.15f), C(1f, 0.38f, 0.16f), C(1f, 0.50f, 0.24f), C(1f, 0.73f, 0.46f), C(1f, 0.96f, 0.90f) };
    static readonly float[] SkyExposure = { 0.03f, 0.22f, 0.75f, 1.1f, 1.3f };
    // the sky dome (STBus/Sky): zenith, horizon away from the sun, horizon towards the sun, below the horizon, clouds
    static readonly Color[] Zenith = { C(0.006f, 0.010f, 0.030f), C(0.030f, 0.050f, 0.150f), C(0.11f, 0.19f, 0.40f), C(0.19f, 0.37f, 0.69f), C(0.16f, 0.39f, 0.82f) };
    static readonly Color[] HorizonAway = { C(0.018f, 0.025f, 0.055f), C(0.18f, 0.16f, 0.30f), C(0.40f, 0.34f, 0.50f), C(0.60f, 0.66f, 0.76f), C(0.62f, 0.76f, 0.92f) };
    static readonly Color[] HorizonSun = { C(0.025f, 0.03f, 0.065f), C(0.52f, 0.28f, 0.30f), C(1.0f, 0.47f, 0.20f), C(1.0f, 0.77f, 0.52f), C(0.74f, 0.83f, 0.94f) };
    static readonly Color[] SkyGround = { C(0.008f, 0.009f, 0.012f), C(0.05f, 0.05f, 0.07f), C(0.22f, 0.17f, 0.15f), C(0.34f, 0.30f, 0.26f), C(0.38f, 0.36f, 0.32f) };
    static readonly Color[] CloudLit = { C(0.07f, 0.08f, 0.11f), C(0.35f, 0.25f, 0.32f), C(1.0f, 0.62f, 0.42f), C(1.0f, 0.90f, 0.78f), C(1.0f, 1.0f, 1.0f) };
    static readonly Color[] CloudShadow = { C(0.025f, 0.03f, 0.045f), C(0.12f, 0.10f, 0.16f), C(0.42f, 0.32f, 0.40f), C(0.58f, 0.58f, 0.64f), C(0.64f, 0.69f, 0.76f) };
    static readonly float[] SunGlow = { 0f, 0.4f, 1.4f, 0.9f, 0.55f };

    /// <summary>Set by WeatherSystem for a moment when lightning strikes (0..1).</summary>
    public static float Flash;
    /// <summary>How deep under cover the camera is (0 open sky .. 1 well inside a tunnel bore; TunnelLight): the sun and the
    /// sky's light fade away, the bore's own lamps light it.</summary>
    public static float Shade;
    Vector4 cloudDrift;
    static Color C(float r, float g, float b) => new Color(r, g, b);

    Light moon;
    Material sky;
    Material[] lampMats;
    Material[] townMats;
    Material[] wallMats = new Material[0];
    float[] wallGlow = new float[0];
    // how brightly each city wall picture's windows glow, by how much of the picture is window (tools/make_wall_emit.py
    // wall_tile_K_emit.png lit share): the glass curtain wall (3) is almost all window and had glowed as a white block
    // (the 2 x 2 night pictures' windows are bright colours: these keep them warm rather than burnt white)
    static readonly float[] WallGlowByTile = { 1.3f, 1.0f, 1.1f, 0.7f, 1.0f, 1.3f, 1.3f, 1.3f };
    float townGlow = -1f;
    float[] lampThreshold;
    bool[] lampOn;
    static readonly Color LampOn = new Color(1f, 0.85f, 0.5f) * 1.6f;
    float applyTimer;
    float baseShadowStrength = -1f;

    void Start()
    {
        if (FindAnyObjectByType<StreetLightPool>() == null) new GameObject("StreetLights").AddComponent<StreetLightPool>();
        // the cities' electricity poles carry street lights (built from the poles at load: CityStreetLights)
        if (FindAnyObjectByType<CityStreetLights>() == null) new GameObject("CityStreetLights").AddComponent<CityStreetLights>();
        // the downloaded buildings' windows (NightWindows: their glass, lit facades and panes)
        if (FindAnyObjectByType<NightWindows>() == null) new GameObject("NightWindows").AddComponent<NightWindows>();
        if (sun == null) sun = RenderSettings.sun;
        if (sun == null)
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
        RenderSettings.sun = sun;

        if (RenderSettings.skybox != null)
        {
            sky = new Material(RenderSettings.skybox);   // an instance, so the asset is never changed
            RenderSettings.skybox = sky;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

        var moonGo = new GameObject("Moon");
        moonGo.transform.SetParent(transform, false);
        moon = moonGo.AddComponent<Light>();
        moon.type = LightType.Directional;
        // (in Linear colour the same tint is far stronger: a paler moon)
        moon.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? new Color(0.76f, 0.83f, 1f) : new Color(0.55f, 0.65f, 1f);
        moon.shadows = LightShadows.None;
        moon.intensity = 0f;

        var mats = new System.Collections.Generic.List<Material>();
        foreach (var r in FindObjectsByType<Renderer>())
        {
            var m = r.sharedMaterial;
            if (m == null || (m.name != "Stand_Lamp" && m.name != "StreetLamp" && m.name != "Bus_CabinLight")) continue;
            var inst = r.material;                       // per-renderer copy, asset untouched
            inst.EnableKeyword("_EMISSION");
            mats.Add(inst);
        }
        lampMats = mats.ToArray();
        var towns = new System.Collections.Generic.List<Material>();
        foreach (var r in FindObjectsByType<Renderer>())
            if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Town_Facades"))
                foreach (var m in r.materials) if (m.name.StartsWith("Town_Facades")) { m.EnableKeyword("_EMISSION"); towns.Add(m); }
        townMats = towns.ToArray();
        // three night pictures of the facade atlas (tools/night_windows.py), one for each part of a city by where it stands:
        // the same facade on two streets is not lit the same
        var facadeNights = new Texture[] { null, Resources.Load<Texture2D>("NightWindows/town_atlas_emit_v1"), Resources.Load<Texture2D>("NightWindows/town_atlas_emit_v2") };
        foreach (var r in FindObjectsByType<Renderer>())
        {
            if (r.sharedMaterial == null || !r.sharedMaterial.name.StartsWith("Town_Facades")) continue;
            int v = Variant(r.bounds.center, 3);
            if (v == 0 || facadeNights[v] == null) continue;
            foreach (var m in r.sharedMaterials)
                if (m != null && m.name.StartsWith("Town_Facades") && !m.name.Contains("Signs") && System.Array.IndexOf(townMats, m) >= 0) m.SetTexture("_EmissionMap", facadeNights[v]);
        }
        // the city's wall pictures (CityBuilder) light their windows too: one copy of each wall material, shared by all
        // its buildings (their batching kept, the asset untouched)
        // (four copies of each: the 2 x 2 wall picture shifted by a tile, invisible by day, so each part of a city has its own
        // windows lit)
        var wallCopies = new System.Collections.Generic.Dictionary<(Material, int), Material>();
        foreach (var r in FindObjectsByType<Renderer>())
        {
            var sm = r.sharedMaterials; bool changed = false;
            int v = Variant(r.bounds.center, 4);
            for (int i = 0; i < sm.Length; i++)
            {
                var m = sm[i];
                if (m == null || !m.name.StartsWith("City_Wall") || m.name.StartsWith("City_WallGrill") || !m.IsKeywordEnabled("_EMISSION")) continue;
                if (!wallCopies.TryGetValue((m, v), out var copy))
                {
                    copy = new Material(m) { name = m.name + "_night" + v };
                    var sc = copy.GetTextureScale("_BaseMap");
                    if (sc.x < 0.99f) copy.SetTextureOffset("_BaseMap", new Vector2((v & 1) * sc.x, (v >> 1) * sc.y));
                    wallCopies[(m, v)] = copy;
                }
                sm[i] = copy; changed = true;
            }
            if (changed) r.sharedMaterials = sm;
        }
        wallMats = new Material[wallCopies.Count];
        wallCopies.Values.CopyTo(wallMats, 0);
        wallGlow = new float[wallMats.Length];
        for (int i = 0; i < wallMats.Length; i++)
        {
            // City_WallK_night: K is the wall picture
            string nm = wallMats[i].name; int k = -1;
            if (nm.Length > 9 && char.IsDigit(nm[9])) k = nm[9] - '0';
            wallGlow[i] = k >= 0 && k < WallGlowByTile.Length ? WallGlowByTile[k] : 1.6f;
        }
        lampThreshold = new float[lampMats.Length];
        lampOn = new bool[lampMats.Length];
        var rnd = new System.Random(5);
        for (int i = 0; i < lampThreshold.Length; i++) { lampThreshold[i] = -1.5f + (float)rnd.NextDouble() * 6f; lampOn[i] = true; }

        Apply(true);
    }

    void Update()
    {
        if (SkipPressed() && GameClock.Instance != null) { GameClock.Instance.Skip(60f); applyTimer = 0f; }
        if (sky != null)
        {
            // clouds drift with the wind (faster ahead of a storm); lightning lights them up
            float wind = 0.0009f + 0.0025f * WeatherSystem.Intensity;
            cloudDrift += new Vector4(wind, wind * 0.35f, wind * 1.6f, wind * 0.9f) * Time.deltaTime;
            if (sky.HasProperty("_CloudOffset")) sky.SetVector("_CloudOffset", cloudDrift);
            if (sky.HasProperty("_Flash")) sky.SetFloat("_Flash", Flash);
            if (Flash > 0f)
            {
                if (Flash > 0.5f) applyTimer = 0f;                     // light the land with the flash right away
                Flash = Mathf.MoveTowards(Flash, 0f, Time.deltaTime * 4f);
            }
        }
        applyTimer -= Time.deltaTime;
        if (applyTimer > 0f) return;
        applyTimer = 0.1f;
        Apply(false);
    }

    static bool SkipPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.N);
#else
        return false;
#endif
    }

    /// <summary>Sun elevation and azimuth (degrees, azimuth clockwise from north) for a local clock time (IST) on a day of the year.</summary>
    public static void SunPosition(float hourIst, int dayOfYear, float lat, float lon, out float elevation, out float azimuth)
    {
        float decl = 23.44f * Mathf.Sin(Mathf.Deg2Rad * 360f / 365f * (284 + dayOfYear));
        float b = Mathf.Deg2Rad * 360f / 364f * (dayOfYear - 81);
        float eot = 9.87f * Mathf.Sin(2f * b) - 7.53f * Mathf.Cos(b) - 1.5f * Mathf.Sin(b);        // equation of time, minutes
        float solar = hourIst + (4f * (lon - 82.5f) + eot) / 60f;                                    // IST meridian 82.5 E
        float h = Mathf.Deg2Rad * 15f * (solar - 12f);
        float phi = Mathf.Deg2Rad * lat, d = Mathf.Deg2Rad * decl;
        float sinEl = Mathf.Sin(phi) * Mathf.Sin(d) + Mathf.Cos(phi) * Mathf.Cos(d) * Mathf.Cos(h);
        elevation = Mathf.Asin(Mathf.Clamp(sinEl, -1f, 1f)) * Mathf.Rad2Deg;
        azimuth = (Mathf.Atan2(Mathf.Sin(h), Mathf.Cos(h) * Mathf.Sin(phi) - Mathf.Tan(d) * Mathf.Cos(phi)) * Mathf.Rad2Deg + 180f) % 360f;
    }

    static Color Grade(Color[] keys, float el)
    {
        if (el <= Keys[0]) return keys[0];
        for (int i = 1; i < Keys.Length; i++)
            if (el <= Keys[i]) return Color.Lerp(keys[i - 1], keys[i], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Keys[i - 1], Keys[i], el)));
        return keys[keys.Length - 1];
    }

    static float Grade(float[] keys, float el)
    {
        if (el <= Keys[0]) return keys[0];
        for (int i = 1; i < Keys.Length; i++)
            if (el <= Keys[i]) return Mathf.Lerp(keys[i - 1], keys[i], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Keys[i - 1], Keys[i], el)));
        return keys[keys.Length - 1];
    }

    void Apply(bool first)
    {
        float hour = GameClock.CurrentHour;
        int day = DateTime.Now.DayOfYear;
        SunPosition(hour, day, latitude, longitude, out float el, out float az);
        SunElevation = el;
        float rain = WeatherSystem.Intensity;                // 0 dry .. 1 heavy rain
        float grey = rain * 0.8f;

        var toSun = Quaternion.Euler(-el, az, 0f) * Vector3.forward;        // unit vector towards the sun
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
            float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.5f, 16f, el));      // the golden hour's sun is low but strong
            // an HDR sun for the filmic (ACES) grade: strong direct light against a cooler sky fill gives the deep, soft
            // shadows of the open-world games instead of the flat, evenly lit look the old 1.25 had
            sun.intensity = 2.05f * up * (1f - 0.6f * rain) * (1f - 0.93f * Shade);
            sun.color = Color.Lerp(Grade(SunColour, el), Color.white, grey * 0.5f);
            // the shadows fade out as the sun goes down and as the rain thickens (they had switched off at once: a pop at
            // sunset and when a shower set in), and come back as gently
            if (baseShadowStrength < 0f) baseShadowStrength = Mathf.Max(0.5f, sun.shadowStrength);
            float shadowFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 4f, el)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.85f, rain)));
            sun.shadowStrength = baseShadowStrength * shadowFade;
            sun.shadows = shadowFade > 0.02f ? GameSettings.SunShadows : LightShadows.None;
            sun.enabled = up > 0.01f;
        }
        if (moon != null)
        {
            moon.transform.rotation = Quaternion.LookRotation(toSun + Vector3.down * 0.6f, Vector3.up);   // roughly opposite the sun
            moon.intensity = 0.38f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-12f, -2f, el)));   // moonlight: shapes visible beyond the headlights
        }

        var stormGrey = new Color(0.45f, 0.48f, 0.52f) * Mathf.Lerp(0.12f, 1f, Mathf.InverseLerp(-8f, 15f, el));
        RenderSettings.ambientSkyColor = Color.Lerp(Grade(SkyAmbient, el), stormGrey, grey * 0.6f);
        RenderSettings.ambientEquatorColor = Color.Lerp(Grade(HorizonAmbient, el), stormGrey, grey * 0.6f);
        RenderSettings.ambientGroundColor = Grade(GroundAmbient, el) * (1f - 0.3f * rain);
        if (Flash > 0f) RenderSettings.ambientSkyColor += new Color(0.55f, 0.6f, 0.75f) * Flash;      // lightning
        if (Shade > 0f)
        {
            // in a tunnel: the sky's light all but gone, a warm low light from the bore's lamps instead; the haze dark
            var bore = new Color(0.30f, 0.28f, 0.24f);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, bore, Shade);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, bore * 0.8f, Shade);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, bore * 0.5f, Shade);
        }
        RenderSettings.fogColor = Color.Lerp(Color.Lerp(Grade(FogColour, el), stormGrey, grey), new Color(0.1f, 0.1f, 0.09f), Shade * 0.85f);
        // a town at night is never black: the street lamps, shop fronts and windows light the street and the haze warmly
        // (Nagpur's streets had gone dark at 18:30 with the night sky's light alone)
        float darkness = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-10f, 2f, el));
        townLight = Mathf.MoveTowards(townLight, InTown() ? 1f : 0f, 0.05f);           // Apply runs 10 times a second: ~2 s
        if (darkness > 0f && townLight > 0f)
        {
            var spill = new Color(0.21f, 0.175f, 0.13f) * (darkness * townLight);
            RenderSettings.ambientSkyColor += spill * 0.55f;
            RenderSettings.ambientEquatorColor += spill;
            RenderSettings.ambientGroundColor += spill * 0.75f;
            RenderSettings.fogColor += new Color(0.10f, 0.075f, 0.05f) * (darkness * townLight);
        }
        float dayF = Mathf.InverseLerp(-8f, 12f, el);
        // aerial perspective: exponential-squared haze (clear near the bus, the far fields and towns fading into the sky's
        // colour), the visibility shorter at night and in rain (LookDev keeps this fog's shader variants in the build)
        float visibility = Mathf.Lerp(760f, 2200f, dayF) * (1f - 0.6f * rain);
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 1.52f / Mathf.Max(200f, visibility);
        RenderSettings.fogEndDistance = Mathf.Lerp(520f, 1100f, dayF) * (1f - 0.55f * rain);
        RenderSettings.fogStartDistance = Mathf.Lerp(250f, 60f, rain);
        if (sky != null && sky.HasProperty("_Zenith"))
        {
            var storm = new Color(0.42f, 0.45f, 0.50f) * Mathf.Lerp(0.08f, 0.9f, Mathf.InverseLerp(-8f, 15f, el));
            sky.SetColor("_Zenith", Color.Lerp(Grade(Zenith, el), storm * 0.8f, grey));
            sky.SetColor("_Horizon", Color.Lerp(Grade(HorizonAway, el), storm, grey));
            sky.SetColor("_HorizonSun", Color.Lerp(Grade(HorizonSun, el), storm * 1.05f, grey));
            sky.SetColor("_Ground", Grade(SkyGround, el) * (1f - 0.3f * rain));
            sky.SetVector("_SunDir", toSun);
            var toMoon = (Quaternion.Euler(0f, 200f, 0f) * -toSun + Vector3.up * 0.25f).normalized;
            sky.SetVector("_MoonDir", toMoon);
            sky.SetColor("_SunColor", Color.Lerp(Grade(SunColour, el), Color.white, 0.25f));
            sky.SetFloat("_Glow", Grade(SunGlow, el) * (1f - 0.8f * rain));
            sky.SetFloat("_Night", 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-11f, -3f, el)));
            sky.SetFloat("_StarSpin", hour / 24f * Mathf.PI * 2f);
            sky.SetFloat("_CloudCover", Mathf.Lerp(0.38f, 0.97f, rain));
            sky.SetFloat("_CloudDark", Mathf.Lerp(0.05f, 0.85f, rain));
            sky.SetColor("_CloudLight", Color.Lerp(Grade(CloudLit, el), storm, grey));
            sky.SetColor("_CloudShade", Color.Lerp(Grade(CloudShadow, el), storm * 0.6f, grey));
            sky.SetFloat("_Exposure", 1f);
            // the fog is the colour of the horizon (between the sun side and the far side)
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(Grade(HorizonAway, el), Grade(HorizonSun, el), 0.35f), storm, grey);
        }
        else if (sky != null)
        {
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Grade(SkyExposure, el) * (1f - 0.45f * rain));
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(1.45f, 1.0f, Mathf.InverseLerp(0f, 20f, el)) + rain * 0.6f);
            if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.55f, 0.55f, 0.55f), grey));
            if (sky.HasProperty("_SunSize")) sky.SetFloat("_SunSize", el < 8f ? 0.06f : 0.04f);
        }

        // street lamps come on one by one as it gets dark, and go off at dawn
        for (int i = 0; i < lampMats.Length; i++)
        {
            bool on = el < lampThreshold[i] || rain > 0.85f && el < 12f;
            if (on == lampOn[i] && !first) continue;
            lampOn[i] = on;
            lampMats[i].SetColor("_EmissionColor", on ? LampOn : Color.black);
        }

        LampsOn = el < 0.5f || rain > 0.85f && el < 12f;
        // windows and shop signs in the towns glow as it gets dark
        float glow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, 3f, el));
        WindowGlow = glow;
        if (Mathf.Abs(glow - townGlow) > 0.02f || first)
        {
            townGlow = glow;
            // lit windows, shop fronts and signs: a little brighter than before (the night town had looked unlit)
            // (2026-12-18, user: "no lights from buildings" - the lit windows had read as dim grey on the phone: brighter, so
            // they read as lamplight and catch the glow on High and Ultra)
            foreach (var m in townMats) m.SetColor("_EmissionColor", Color.white * (1.35f * glow));
            for (int i = 0; i < wallMats.Length; i++) if (wallMats[i] != null) wallMats[i].SetColor("_EmissionColor", Color.white * (wallGlow[i] * glow));
        }

        bool night = el < 2f || (rain > 0.85f && el < 10f);
        if (night != IsNight || first)
        {
            IsNight = night;
            NightChanged?.Invoke(night);
        }
    }

    /// <summary>A steady pick of one of n by where a thing stands (60 m cells).</summary>
    static int Variant(Vector3 p, int n)
    {
        uint h = (uint)(Mathf.FloorToInt(p.x / 60f) * 73856093) ^ (uint)(Mathf.FloorToInt(p.z / 60f) * 19349663);
        return (int)(h % (uint)n);
    }

    float townLight;
    WorldStreamer townStreamer;
    RoadPath townRoad;
    bool townLooked;

    /// <summary>Is the camera in a town (the route's start or end city)?</summary>
    bool InTown()
    {
        if (!townLooked) { townLooked = true; townStreamer = FindAnyObjectByType<WorldStreamer>(); townRoad = FindAnyObjectByType<RoadPath>(); }
        var cam = Camera.main;
        if (cam == null || townStreamer == null || townStreamer.spec == null || townRoad == null) return false;
        townRoad.Project(cam.transform.position, out float s, out _);
        return townStreamer.spec.InCity(s);
    }

    void OnDestroy() { IsNight = false; NightChanged = null; }
}
