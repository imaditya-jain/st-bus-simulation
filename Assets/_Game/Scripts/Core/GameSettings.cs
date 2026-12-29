using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Player settings: graphics preset (Low / Medium / High / Ultra), frame rate (30 / 60 / 90 / 120, as the screen allows),
/// render resolution, automatic resolution, volume, subtitles, FPS overlay. Saved in PlayerPrefs.
/// The player's choices are THE settings (user, 2026-12-17: "graphics and fps are user controlled why you controlled
/// this"): nothing changes them behind the player's back. With "Auto resolution" switched on (it is off unless the player
/// turns it on) AdaptiveQuality may lower only the render resolution, never the preset, shadows, trees or traffic.
/// First launch: the preset this phone class runs at 60 fps (DeviceTier), 60 fps.
/// The render settings live in the URP asset; they are changed through reflection, only on a device (the asset in the
/// Editor is left alone).
/// </summary>
public static class GameSettings
{
    public enum Preset { Low = 0, Medium = 1, High = 2, Ultra = 3 }
    public static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra" };

    /// <summary>The frame rates offered; Settings shows those the screen can show (DisplayRate).</summary>
    public static readonly int[] FpsOptions = { 30, 60, 90, 120 };
    /// <summary>Settings > Resolution: 0 = the preset's own, else the render scale in percent.</summary>
    public static readonly int[] ResolutionOptions = { 0, 60, 70, 80, 90, 100 };

    public static Preset Graphics = Preset.Medium;
    public static int TargetFps = 60;
    public static int Resolution;                   // 0 = the preset's own render scale
    public static float MasterVolume = 1f;
    public static bool Subtitles = true;
    public static bool ShowFps;
    /// <summary>Auto resolution: off unless the player switches it on; it only ever lowers the render resolution.</summary>
    public static bool AutoQuality;
    public static int Steering;                     // 0 wheel, 1 arrow buttons, 2 tilt the phone
    public static int Transmission;                 // 0 automatic, 1 manual (6 forward gears, neutral, reverse)
    public static int DaySpeed = 1;                 // 0 auto (the clock runs so a trip lasts as long as the real journey), 1 real time (default), 2 x10, 3 x60
    public static int TrafficLevel = 2;             // 0 none, 1 light, 2 normal, 3 heavy
    public static bool MarathiVoice = true;         // speak announcements with the phone's Marathi voice
    public static bool Mirrors = true;              // live rear-view mirrors (off on Low graphics)
    public static bool LookAround = true;           // drag an empty part of the screen to look around
    public static int ViewWidth = 1;                // field of view: 0 normal, 1 wide (default), 2 extra wide
    public static readonly string[] ViewWidthNames = { "Normal", "Wide", "Extra wide" };
    /// <summary>Degrees added to every camera's vertical field of view (Settings > View width).</summary>
    public static float FovExtra => ViewWidth == 0 ? 0f : ViewWidth == 1 ? 6f : 12f;

    public static readonly string[] DaySpeedNames = { "Auto", "Real", "x10", "x60" };
    public static readonly string[] TrafficNames = { "None", "Light", "Normal", "Heavy" };
    public static float TrafficMultiplier => TrafficLevel == 0 ? 0f : TrafficLevel == 1 ? 0.5f : TrafficLevel == 2 ? 1f : 1.7f;
    /// <summary>Game minutes per real second for the fixed speeds; Auto is worked out per route by GameSession.</summary>
    public static float GameMinutesPerRealSecond => DaySpeed == 1 ? 1f / 60f : DaySpeed == 2 ? 10f / 60f : 1f;
    public static bool Manual => Transmission == 1;

    // ---- the graphics effects, one by one (Settings > EFFECTS) -----------------------------
    /// <summary>Reflections: wet roads and rivers mirror what stands on them. Fog: light in the air (mist, sun rays, haze that
    /// glows towards the sun). Glow: bloom. Shadows: soft edges. Grading: the picture's colours by hour and weather.
    /// Particles: dust, spray, smoke, sparks. Detail: raised ground, stones, road studs, parts on the bus,
    /// no two plants alike. MotionBlur. Wind: trees, crops and grass move in it. DepthOfField: the far land goes soft.</summary>
    public enum Effect { Reflections, Fog, Glow, Shadows, Grading, Particles, Detail, MotionBlur, Wind, DepthOfField }
    /// <summary>The player's choice for each effect: 0 Auto (as the graphics preset has it), 1 Off, 2 On.</summary>
    public static readonly int[] Effects = new int[10];
    public static readonly string[] EffectChoices = { "Auto", "Off", "On" };
    // what Auto means on each preset: 0 none, 1 light, 2 full. High keeps to what a Galaxy A35 class phone can carry
    static readonly int[,] EffectByPreset =
    {
        //          Low  Medium  High  Ultra
        /* Reflections */ { 0, 0, 1, 2 },
        /* Fog         */ { 0, 0, 1, 2 },
        /* Glow        */ { 0, 0, 1, 2 },
        /* Shadows     */ { 0, 0, 1, 2 },
        /* Grading     */ { 0, 1, 1, 2 },
        /* Particles   */ { 0, 1, 2, 2 },
        /* Detail      */ { 0, 1, 1, 2 },
        /* MotionBlur  */ { 0, 0, 0, 1 },
        /* Wind        */ { 0, 1, 1, 1 },
        /* DepthOfField*/ { 0, 0, 0, 1 },
    };

    /// <summary>How much of an effect is drawn: 0 none, 1 light, 2 full. "On" gives at least the light version on any preset.</summary>
    public static int Level(Effect e)
    {
        int auto = EffectByPreset[(int)e, P], pick = Effects[(int)e];
        return pick == 1 ? 0 : pick == 2 ? Mathf.Max(1, auto) : auto;
    }

    public static void SetEffect(Effect e, int choice) { Effects[(int)e] = Mathf.Clamp(choice, 0, 2); Apply(); }

    static bool loaded;
    static float renderScaleOverride = -1f;
    static bool shadowsOff;
    static bool softOff;
    static bool msaaOff;

    static int P => Mathf.Clamp((int)Graphics, 0, 3);
    static float By(float low, float medium, float high, float ultra) => P == 0 ? low : P == 1 ? medium : P == 2 ? high : ultra;
    static int By(int low, int medium, int high, int ultra) => P == 0 ? low : P == 1 ? medium : P == 2 ? high : ultra;
    public static bool AtLeastHigh => Graphics >= Preset.High;

    // ---- values that depend on the preset -------------------------------------------------
    // Low: the battery saver; Medium: a mid-range phone at 60; High: a mobile "high" - soft shadows, glow, more trees -
    // balanced so a Galaxy A35 class phone holds 60; Ultra: everything at full (the old High: a flagship's setting)

    /// <summary>The preset's render scale, or the player's own (Settings > Resolution).</summary>
    // (drawn smaller and brought up to the screen by FSR 1.0 on Medium and up: Ultra at full size had needed 35-62 ms of
    // the A35's GPU a frame, 17-28 fps)
    public static float BaseRenderScale => Resolution > 0 ? Mathf.Clamp(Resolution / 100f, 0.5f, 1f) : By(0.55f, 0.65f, 0.75f, 0.9f);
    public static float RenderScale => renderScaleOverride > 0f ? renderScaleOverride : BaseRenderScale;
    // (Low draws no shadows; a player who switches soft shadows on there gets short ones)
    public static float ShadowDistance => (P == 0 && Effects[(int)Effect.Shadows] == 2 ? 30f : By(0f, 35f, 45f, 80f)) * ShadowScale;
    /// <summary>Kept for the bench tools; always 1 in play (nothing shortens the player's shadows).</summary>
    public static float ShadowScale = 1f;
    public static float TrafficScale => By(0.55f, 1f, 1.1f, 1.2f);
    public static float RainScale => By(0.25f, 0.6f, 0.85f, 1f);   // rain streak count
    public static float PassengerScale => P == 0 ? 0.6f : 1f;
    public static float TreeDistance => By(90f, 130f, 170f, 230f);
    public static float TerrainPixelError => By(40f, 24f, 16f, 10f);
    /// <summary>Crops and grass on the terrain: how far (m) and how dense, and how many trees a tile draws as full meshes.</summary>
    public static float DetailDistance => By(30f, 60f, 80f, 100f);
    public static float DetailDensity => By(0.3f, 0.5f, 0.7f, 0.85f);
    public static int FullTrees => By(20, 40, 60, 90);
    /// <summary>How soon meshes drop to their plainer LOD (QualitySettings.lodBias, lower is sooner).</summary>
    public static float LodBias => By(0.45f, 0.65f, 0.8f, 1.0f);
    /// <summary>How far the player's camera draws the land's things, m (the far hills have their own, longer reach).</summary>
    public static float ViewDistance => By(750f, 1100f, 1400f, 1800f);
    /// <summary>The live mirrors are redrawn every this many frames, each in turn.</summary>
    public static int MirrorInterval => By(4, 4, 4, 3) + MirrorSlowdown;
    /// <summary>Kept for the bench tools and older callers; 1 / 0 in play (no hidden detail cuts).</summary>
    public static float DetailScale = 1f;
    public static int MirrorSlowdown;
    public static float TrafficLoad = 1f;
    /// <summary>Counts every Apply: what copies a setting (the camera's cull distances) copies it again when it changes.</summary>
    public static int Version { get; private set; }

    public static LightShadows SunShadows =>
        shadowsOff || ShadowDistance <= 0f ? LightShadows.None : softOff || Level(Effect.Shadows) == 0 ? LightShadows.Hard : LightShadows.Soft;
    /// <summary>The picture is drawn in high dynamic range: the glow of lamps, the mist's light and the mirrors on a wet road need it.</summary>
    public static bool Hdr => AtLeastHigh || Level(Effect.Glow) > 0 || Level(Effect.Fog) > 0;

    // ---- load / save / apply ---------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { loaded = false; renderScaleOverride = -1f; shadowsOff = false; softOff = false; msaaOff = false; DetailScale = 1f; MirrorSlowdown = 0; TrafficLoad = 1f; ShadowScale = 1f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ApplyAtStart() { EnsureLoaded(); Apply(); }

    public static void EnsureLoaded() { if (!loaded) Load(); }

    public static void Load()
    {
        loaded = true;
        // until the player picks a preset, the one this phone class runs at 60 fps (DeviceTier)
        Graphics = PlayerPrefs.HasKey("set_gfx") ? (Preset)Mathf.Clamp(PlayerPrefs.GetInt("set_gfx", (int)Preset.Medium), 0, 3) : DeviceTier();
        TargetFps = PlayerPrefs.GetInt("set_fps2", 60);
        if (Array.IndexOf(FpsOptions, TargetFps) < 0) TargetFps = 60;
        Resolution = PlayerPrefs.GetInt("set_res", 0);
        if (Array.IndexOf(ResolutionOptions, Resolution) < 0) Resolution = 0;
        MasterVolume = PlayerPrefs.GetFloat("set_vol", 1f);
        Subtitles = PlayerPrefs.GetInt("set_sub", 1) == 1;
        ShowFps = PlayerPrefs.GetInt("set_fpsview", 0) == 1;
        // a new key: the old "auto quality" had been on for everyone and changed the player's graphics; it starts off
        AutoQuality = PlayerPrefs.GetInt("set_autores", 0) == 1;
        Steering = Mathf.Clamp(PlayerPrefs.GetInt("set_steer", 0), 0, 2);
        Transmission = Mathf.Clamp(PlayerPrefs.GetInt("set_gearbox", 0), 0, 1);
        DaySpeed = Mathf.Clamp(PlayerPrefs.GetInt("set_dayspeed3", 1), 0, 3);     // Real by default: the game's day is the real day
        TrafficLevel = Mathf.Clamp(PlayerPrefs.GetInt("set_traffic", 2), 0, 3);
        MarathiVoice = PlayerPrefs.GetInt("set_voice", 1) == 1;
        Mirrors = PlayerPrefs.GetInt("set_mirrors", 1) == 1;
        LookAround = PlayerPrefs.GetInt("set_look", 1) == 1;
        ViewWidth = Mathf.Clamp(PlayerPrefs.GetInt("set_fov", 1), 0, 2);
        for (int i = 0; i < Effects.Length; i++) Effects[i] = Mathf.Clamp(PlayerPrefs.GetInt("set_fx_" + (Effect)i, 0), 0, 2);
    }

    public static void Save()
    {
        PlayerPrefs.SetInt("set_gfx", (int)Graphics);
        PlayerPrefs.SetInt("set_fps2", TargetFps);
        PlayerPrefs.SetInt("set_res", Resolution);
        PlayerPrefs.SetFloat("set_vol", MasterVolume);
        PlayerPrefs.SetInt("set_sub", Subtitles ? 1 : 0);
        PlayerPrefs.SetInt("set_fpsview", ShowFps ? 1 : 0);
        PlayerPrefs.SetInt("set_autores", AutoQuality ? 1 : 0);
        PlayerPrefs.SetInt("set_steer", Steering);
        PlayerPrefs.SetInt("set_gearbox", Transmission);
        PlayerPrefs.SetInt("set_dayspeed3", DaySpeed);
        PlayerPrefs.SetInt("set_traffic", TrafficLevel);
        PlayerPrefs.SetInt("set_voice", MarathiVoice ? 1 : 0);
        PlayerPrefs.SetInt("set_mirrors", Mirrors ? 1 : 0);
        PlayerPrefs.SetInt("set_look", LookAround ? 1 : 0);
        PlayerPrefs.SetInt("set_fov", ViewWidth);
        for (int i = 0; i < Effects.Length; i++) PlayerPrefs.SetInt("set_fx_" + (Effect)i, Effects[i]);
        PlayerPrefs.Save();
    }

    /// <summary>The player picks a preset: its own settings, nothing left over from before.</summary>
    public static void SetGraphics(Preset p)
    {
        Graphics = p;
        renderScaleOverride = -1f;
        shadowsOff = false; softOff = false; msaaOff = false; DetailScale = 1f; MirrorSlowdown = 0; TrafficLoad = 1f; ShadowScale = 1f;
        Apply();
    }

    public static void SetFps(int fps)
    {
        TargetFps = Array.IndexOf(FpsOptions, fps) >= 0 ? fps : 60;
        Apply();
    }

    public static void SetResolution(int percent)
    {
        Resolution = Array.IndexOf(ResolutionOptions, percent) >= 0 ? percent : 0;
        renderScaleOverride = -1f;
        Apply();
    }

    /// <summary>
    /// The preset a phone starts on until the player picks one: Low on a phone with under 4.5 GB of memory, fewer than 8
    /// cores or an older GPU family (Mali-G5x / T-series / G31 / G71 / G72, Adreno 3xx-5xx and 605-613, PowerVR); Medium on
    /// the rest (the Galaxy A35's class). High and Ultra are the player's choice.
    /// </summary>
    public static Preset DeviceTier()
    {
        if (Application.isEditor) return Preset.Medium;
        int ram = SystemInfo.systemMemorySize, cores = SystemInfo.processorCount;
        string gpu = (SystemInfo.graphicsDeviceName ?? "").ToLowerInvariant();
        string[] older = { "mali-g5", "mali-t", "mali-g31", "mali-g71", "mali-g72", "mali-4", "powervr", "adreno (tm) 3", "adreno (tm) 4",
                           "adreno (tm) 5", "adreno (tm) 605", "adreno (tm) 608", "adreno (tm) 610", "adreno (tm) 612", "adreno (tm) 613" };
        bool oldGpu = false;
        foreach (var o in older) if (gpu.Contains(o)) { oldGpu = true; break; }
        var tier = ram < 4500 || cores < 8 || oldGpu ? Preset.Low : Preset.Medium;
        Debug.Log($"DeviceTier: {SystemInfo.deviceModel}, {ram} MB, {cores} cores, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) -> {tier}");
        return tier;
    }

    /// <summary>Auto resolution (only when the player switched it on) and the bench tools.</summary>
    public static void SetRenderScaleOverride(float scale) { renderScaleOverride = Mathf.Clamp(scale, 0.5f, 1f); Apply(); }
    public static void DisableShadows() { shadowsOff = true; Apply(); }
    public static void EnableShadows() { shadowsOff = false; Apply(); }
    public static void SetSoftShadowsOff(bool off) { softOff = off; Apply(); }
    public static void ClearRenderScaleOverride() { renderScaleOverride = -1f; Apply(); }
    public static void SetMsaaOff(bool off) { msaaOff = off; Apply(); }

    public static void Apply()
    {
        EnsureLoaded();
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFps;
        // after a slow frame Unity catches the physics up: at most 0.1 s of it (5 steps), not 0.33 s (16 steps), which had
        // made the next frame slow as well
        Time.maximumDeltaTime = 0.1f;
        AudioListener.volume = MasterVolume;

        Version++;
        QualitySettings.lodBias = LodBias;
        if (!Application.isEditor)
        {
            SetPipeline("renderScale", RenderScale);
            SetPipeline("shadowDistance", shadowsOff ? 0f : ShadowDistance);
            // one cascade, Ultra two (each cascade draws the shadow casters again), three with its full soft shadows: the
            // nearest one covers a few metres, so an edge by the bus is fine-grained and one far off is broad
            SetPipeline("shadowCascadeCount", Graphics == Preset.Ultra ? (Level(Effect.Shadows) == 2 ? 3 : 2) : 1);
            SetPipeline("mainLightShadowmapResolution", Graphics >= Preset.High ? 2048 : 1024);
            SetPipeline("supportsSoftShadows", Level(Effect.Shadows) > 0 && !softOff);
            // smooth edges by FXAA on the camera (PostFxQuality), not MSAA: on a tile GPU the multisampled picture's
            // resolve at full size had been the costliest pass
            SetPipeline("msaaSampleCount", 1);
            SetPipeline("supportsHDR", Hdr);                                  // the glow (bloom) of lamps and the low sun, the mist
            SetPipeline("maxAdditionalLightsCount", By(0, 1, 2, 4));
            if (GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset urp)
            {
                // the smaller picture brought up to the screen by AMD FSR 1.0 (edge-aware, sharpened): Medium and up
                urp.upscalingFilter = RenderScale < 0.99f && Graphics != Preset.Low ? UnityEngine.Rendering.Universal.UpscalingFilterSelection.FSR
                                                                                     : UnityEngine.Rendering.Universal.UpscalingFilterSelection.Auto;
                urp.fsrOverrideSharpness = true;
                urp.fsrSharpness = 0.85f;
            }
            DisplayRate.Request(TargetFps);
        }

        foreach (var t in Terrain.activeTerrains)
        {
            t.heightmapPixelError = TerrainPixelError;
            t.treeDistance = TreeDistance;
            t.treeBillboardDistance = TreeDistance * 0.5f;
            t.detailObjectDistance = DetailDistance;
            t.detailObjectDensity = DetailDensity;
            t.treeMaximumFullLODCount = FullTrees;
        }
        foreach (var l in UnityEngine.Object.FindObjectsByType<Light>())
            if (l.type == LightType.Directional && l.name == "Sun") l.shadows = SunShadows;
    }

    /// <summary>A URP asset property by name (the presets; DeviceBench switches single features off).</summary>
    public static void SetPipeline(string property, object value)
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        if (rp == null) return;
        var prop = rp.GetType().GetProperty(property);
        if (prop == null || !prop.CanWrite) return;
        try { prop.SetValue(rp, Convert.ChangeType(value, prop.PropertyType)); }
        catch (Exception e) { Debug.LogWarning($"Could not set {property}: {e.Message}"); }
    }
}
