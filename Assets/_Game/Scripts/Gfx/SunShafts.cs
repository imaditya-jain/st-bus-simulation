using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// God rays: driving towards a low sun, its light streams past trees, poles and houses in rays that fan out from it. They
/// are strongest in the golden hour, faint with the sun high, and gone in the rain, in a tunnel and when the sun is behind
/// the camera (nothing is drawn then). Part of Settings > EFFECTS > "Fog and sun rays"; VolumetricFog adds the near ones
/// that stand in the mist between shadows.
/// </summary>
[DefaultExecutionOrder(505)]
public class SunShafts : MonoBehaviour
{
    static readonly int Sun = Shader.PropertyToID("_ShaftSun"), Colour = Shader.PropertyToID("_ShaftColour"), Step = Shader.PropertyToID("_ShaftStep"), Tex = Shader.PropertyToID("_ShaftTex");

    /// <summary>How strong the rays are in the picture now (0 none).</summary>
    public static float Strength { get; private set; }

    GfxDirector director;
    Material mat;
    ShaftPass pass;
    bool draw;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        mat = Gfx.Material("SunShafts");
        if (mat == null) { enabled = false; return; }
        pass = new ShaftPass(mat);
    }

    void OnEnable() { RenderPipelineManager.beginCameraRendering += Queue; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Queue; Strength = 0f; }

    void Queue(ScriptableRenderContext ctx, Camera cam)
    {
        if (!draw || pass == null || cam != director.Eye) return;
        var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer != null) renderer.EnqueuePass(pass);
    }

    void LateUpdate()
    {
        draw = false; Strength = 0f;
        int level = GameSettings.Level(GameSettings.Effect.Fog);
        var cam = director.Eye; var sun = RenderSettings.sun;
        if (level == 0 || cam == null || sun == null || !sun.isActiveAndEnabled) return;
        var to = -sun.transform.forward;
        float facing = Vector3.Dot(cam.transform.forward, to);
        float el = DayNight.SunElevation;
        float air = Mathf.Lerp(0.10f, 0.62f, Gfx.Golden) * Gfx.Smooth(-1.5f, 1.5f, el) * (1f - Gfx.Smooth(0.1f, 0.6f, WeatherSystem.Intensity)) * (1f - DayNight.Shade)
                  * (1f + 0.6f * Mathf.Clamp01(VolumetricFog.Density / 0.006f));
        float strength = air * Gfx.Smooth(0.35f, 0.85f, facing);
        if (strength < 0.02f) return;
        var at = cam.WorldToViewportPoint(cam.transform.position + to * 1000f);
        if (at.z <= 0f) return;
        Strength = strength; draw = true;
        var c = Color.Lerp(sun.color, new Color(1f, 0.72f, 0.42f), Gfx.Golden * 0.5f);
        c = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        mat.SetVector(Sun, new Vector4(at.x, at.y, cam.aspect, 1f / 0.75f));
        mat.SetVector(Colour, new Vector4(c.r * strength, c.g * strength, c.b * strength, 60f));
        pass.divide = level == 2 ? 3 : 4;
    }

    class ShaftPass : ScriptableRenderPass
    {
        public int divide = 4;
        readonly Material mat;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        class Data { public Material mat; public MaterialPropertyBlock block; public TextureHandle source; public int pass; public float step; }

        public ShaftPass(Material m)
        {
            mat = m;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents + 1;      // over the mist; glass and lamps' glows after it
            ConfigureInput(ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (!res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;
            var screen = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            var desc = new TextureDesc(Mathf.Max(8, screen.width / divide), Mathf.Max(8, screen.height / divide))
            { format = GraphicsFormat.R8G8B8A8_UNorm, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "ST sky" };
            var sky = graph.CreateTexture(desc);
            desc.name = "ST rays 1"; var one = graph.CreateTexture(desc);
            desc.name = "ST rays 2"; var two = graph.CreateTexture(desc);
            Add(graph, res, "God rays: open sky", TextureHandle.nullHandle, sky, 0, 0f, AccessFlags.WriteAll);
            Add(graph, res, "God rays: long", sky, one, 1, 0.75f, AccessFlags.WriteAll);
            Add(graph, res, "God rays: short", one, two, 1, 0.14f, AccessFlags.WriteAll);
            Add(graph, res, "God rays: over the picture", two, res.activeColorTexture, 2, 0f, AccessFlags.ReadWrite);
        }

        void Add(RenderGraph graph, UniversalResourceData res, string name, TextureHandle from, TextureHandle to, int pass, float step, AccessFlags access)
        {
            using (var builder = graph.AddRasterRenderPass<Data>(name, out var data))
            {
                data.mat = mat; data.block = block; data.source = from; data.pass = pass; data.step = step;
                if (from.IsValid()) builder.UseTexture(from);
                builder.UseTexture(res.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(to, 0, access);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                {
                    d.block.Clear();
                    if (d.source.IsValid()) d.block.SetTexture(Tex, d.source);
                    d.block.SetFloat(Step, d.step);
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.mat, d.pass, MeshTopology.Triangles, 3, 1, d.block);
                });
            }
        }
    }
}
