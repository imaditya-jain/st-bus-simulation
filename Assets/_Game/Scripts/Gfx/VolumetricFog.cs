using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Light in the air:
///   Volumetric fog  mist lying over the fields on a cool morning, thicker by water and in the rain; the sun's rays through
///                   trees and between buildings; the headlamps' beam and a glow round the street lamps at night.
///   Scattering      the haze over the far land is bright and warm towards the sun and bluish away from it (Ultra, or
///                   "Fog and sun rays" switched on there).
/// Hidden/STBus/VolumetricFog works it out in a small picture (a quarter of the screen's width and height, half on Ultra)
/// and lays it over the drawn world. On a clear midday nothing of it would show and the light version does not run at all.
/// </summary>
[DefaultExecutionOrder(500)]            // after the camera and the lamps have moved
public class VolumetricFog : MonoBehaviour
{
    static readonly int Shape = Shader.PropertyToID("_FogShape"), Clumps = Shader.PropertyToID("_FogNoise"), SunLight = Shader.PropertyToID("_FogSun"), SkyLight = Shader.PropertyToID("_FogSky"),
                        BeamPos = Shader.PropertyToID("_BeamPos"), BeamDir = Shader.PropertyToID("_BeamDir"), BeamColour = Shader.PropertyToID("_BeamColour"),
                        LampColour = Shader.PropertyToID("_LampColour"), LampPos = Shader.PropertyToID("_LampPos"), Seed = Shader.PropertyToID("_FogSeed"),
                        AirSun = Shader.PropertyToID("_AirSun"), AirAway = Shader.PropertyToID("_AirAway"),
                        Tex = Shader.PropertyToID("_FogTex"), Texel = Shader.PropertyToID("_FogTexel");

    /// <summary>How thick the mist is now (0 clear): the air's insects and dust keep away from a thick one.</summary>
    public static float Density { get; private set; }

    const int Lamps = 12;
    readonly Vector4[] lamps = new Vector4[Lamps];
    GfxDirector director;
    Material mat;
    MistPass pass;
    BusLights headlamps;
    bool draw;
    float density, height;
    Vector2 drift;
    float season;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        mat = Gfx.Material("Mist");
        if (mat == null || !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Render)) { enabled = false; return; }
        pass = new MistPass(mat);
        if (director.Bus != null) headlamps = director.Bus.GetComponent<BusLights>();
        // Vidarbha's cool months have mist on most mornings, the monsoon some, the hot weather hardly any
        int m = DateTime.Now.Month;
        season = m == 12 || m <= 1 ? 1f : m == 11 || m == 2 ? 0.8f : m >= 7 && m <= 10 ? 0.55f : 0.3f;
        height = director.Eye != null ? director.Eye.transform.position.y - 3f : 0f;
    }

    void OnEnable() { RenderPipelineManager.beginCameraRendering += Queue; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Queue; Density = 0f; }

    void Queue(ScriptableRenderContext ctx, Camera cam)
    {
        if (!draw || pass == null || cam != director.Eye) return;
        var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer != null) renderer.EnqueuePass(pass);
    }

    void LateUpdate()
    {
        int level = GameSettings.Level(GameSettings.Effect.Fog);
        draw = false;
        if (level == 0 || director.Eye == null) { Density = 0f; return; }

        float hour = GameClock.CurrentHour, el = DayNight.SunElevation, rain = WeatherSystem.Intensity, shade = DayNight.Shade;
        bool city = director.World != null && director.World.spec != null && director.World.spec.InCity(director.S);
        // mist: a cool night's end, lifting as the sun warms the land; near a river it lies longer; rain fills the air
        float morning = Mathf.Exp(-Sq((hour - 6.6f) / 1.25f)) * season * (city ? 0.55f : 1f);
        float water = PlanarReflection.NearWater * Mathf.Clamp01(1f - el / 40f);
        float golden = Mathf.Exp(-Sq((el - 5f) / 8f)), night = 1f - Gfx.Smooth(-8f, 2f, el);
        float want = 0.0009f + 0.0016f * golden + 0.0010f * night + 0.0080f * morning + 0.0030f * water * (0.3f + morning) + 0.0042f * rain;
        want = Mathf.Lerp(want, 0.0022f, shade);                            // a bore's air: exhaust haze in the lamps
        density = Gfx.Ease(density, want, 4f);
        Density = density;
        // the light version stays away while there is next to nothing to see (a clear day with the sun up)
        if (level == 1 && density < 0.0014f) return;
        draw = true;

        float ground = director.Bus != null ? director.Bus.transform.position.y : director.Eye.transform.position.y - 3f;
        height = Gfx.Ease(height, ground, 3f);
        drift += new Vector2(0.86f, 0.51f) * ((0.6f + 3f * rain) * Time.deltaTime * 0.011f);
        float reach = level == 2 ? 130f : 75f;
        mat.SetVector(Shape, new Vector4(density, Mathf.Lerp(1f / 30f, 1f / 6f, Mathf.Clamp01(morning * 1.4f)), height, reach));
        mat.SetVector(Clumps, new Vector4(Mathf.Lerp(0.25f, 0.7f, morning), 0.011f, drift.x, drift.y));

        var sun = RenderSettings.sun;
        var beam = sun != null && sun.isActiveAndEnabled ? Bright(sun.color, sun.intensity) * (0.42f * (1f - 0.8f * rain) * (1f - shade)) : Color.black;
        mat.SetVector(SunLight, new Vector4(beam.r, beam.g, beam.b, 0.72f));
        var air = Shown(RenderSettings.fogColor) * Mathf.Lerp(0.85f, 0.35f, shade);
        mat.SetVector(SkyLight, new Vector4(air.r, air.g, air.b, level == 2 ? 16f : 8f));
        mat.SetFloat(Seed, Time.frameCount % 32);

        // the headlamps' beam: soft, and only as strong as there is something in the air to light
        Vector3 at = default, dir = default; float cone = 40f, far = 60f;
        bool on = headlamps != null && headlamps.Beam(out at, out dir, out cone, out far);
        mat.SetVector(BeamPos, new Vector4(at.x, at.y, at.z, on ? 1f / (far * 0.75f) : 0f));
        mat.SetVector(BeamDir, new Vector4(dir.x, dir.y, dir.z, Mathf.Cos(cone * 0.5f * Mathf.Deg2Rad)));
        mat.SetVector(BeamColour, new Vector4(3.2f, 3.0f, 2.6f, Mathf.Cos(cone * 0.22f * Mathf.Deg2Rad)));

        // and a glow round the street lamps nearest the eye
        int n = 0;
        if (DayNight.LampsOn) n = StreetLightPool.Near(lamps, 70f, 115f);
        float glow = Mathf.Clamp(density * 34f, 0.03f, 0.16f);
        mat.SetVectorArray(LampPos, lamps);
        mat.SetVector(LampColour, new Vector4(glow, glow * 0.8f, glow * 0.52f, n));

        // the far haze: how the sky is coloured on the sun's side and on the other, as thick as the scene's own fog
        float share = level == 2 ? 0.55f * Gfx.Smooth(-4f, 4f, el) * (1f - 0.7f * rain) * (1f - shade) : 0f;
        var sky = RenderSettings.skybox;
        Color toward = air, away = air;
        if (sky != null && sky.HasProperty("_HorizonSun"))
        {
            toward = Shown(sky.GetColor("_HorizonSun")) * 1.08f;
            away = Shown(Color.Lerp(sky.GetColor("_Horizon"), sky.GetColor("_Zenith"), 0.22f));
        }
        mat.SetVector(AirSun, new Vector4(toward.r, toward.g, toward.b, share));
        mat.SetVector(AirAway, new Vector4(away.r, away.g, away.b, RenderSettings.fogDensity));

        pass.divide = level == 2 ? 2 : 4;
        pass.edges = level == 2;
    }

    static float Sq(float x) => x * x;
    /// <summary>A colour as the shaders of this project's colour space take it.</summary>
    static Color Shown(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
    static Color Bright(Color c, float strength) => Shown(c) * strength;

    // ------------------------------------------------------------------ the drawing

    class MistPass : ScriptableRenderPass
    {
        public int divide = 4;
        public bool edges;
        readonly Material mat;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        class Data { public Material mat; public MaterialPropertyBlock block; public TextureHandle source; public Vector4 texel; public int pass; }

        public MistPass(Material m)
        {
            mat = m;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;      // glass, rain and lamps' glows come after it
            ConfigureInput(ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (!res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;
            var screen = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            int w = Mathf.Max(8, screen.width / divide), h = Mathf.Max(8, screen.height / divide);
            var texel = new Vector4(1f / w, 1f / h, w, h);
            var desc = new TextureDesc(w, h) { format = GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "ST mist" };
            var rough = graph.CreateTexture(desc);
            desc.name = "ST mist, softened";
            var soft = graph.CreateTexture(desc);
            CoreUtils.SetKeyword(mat, "_EDGES", edges);
            Add(graph, res, "Mist: light in the air", TextureHandle.nullHandle, rough, 0, texel, AccessFlags.WriteAll);
            Add(graph, res, "Mist: soften", rough, soft, 1, texel, AccessFlags.WriteAll);
            Add(graph, res, "Mist: over the picture", soft, res.activeColorTexture, 2, texel, AccessFlags.ReadWrite);
        }

        void Add(RenderGraph graph, UniversalResourceData res, string name, TextureHandle from, TextureHandle to, int pass, Vector4 texel, AccessFlags access)
        {
            using (var builder = graph.AddRasterRenderPass<Data>(name, out var data))
            {
                data.mat = mat; data.block = block; data.source = from; data.texel = texel; data.pass = pass;
                if (from.IsValid()) builder.UseTexture(from);
                builder.UseTexture(res.cameraDepthTexture);
                if (pass == 0 && res.mainShadowsTexture.IsValid()) builder.UseTexture(res.mainShadowsTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(to, 0, access);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                {
                    d.block.Clear();
                    if (d.source.IsValid()) d.block.SetTexture(Tex, d.source);
                    d.block.SetVector(Texel, d.texel);
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.mat, d.pass, MeshTopology.Triangles, 3, 1, d.block);
                });
            }
        }
    }
}
