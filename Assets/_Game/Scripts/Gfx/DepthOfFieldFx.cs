using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Depth of field: the far land goes a little soft behind the bus, as through a camera's lens. While driving only what lies
/// beyond the road the driver has to read (some 120 m on) blurs, and lightly; with the bus standing the lens opens and the
/// background softens more. The bus, the cab and the traffic near by are always sharp. Settings > EFFECTS > Depth of field;
/// by itself only on Ultra. (URP's own would blur the dashboard and the near road too, or needs its focus set by hand.)
/// </summary>
[DefaultExecutionOrder(610)]
public class DepthOfFieldFx : MonoBehaviour
{
    static readonly int Lens = Shader.PropertyToID("_Lens"), Tex = Shader.PropertyToID("_LensTex"), Soft = Shader.PropertyToID("_LensSoft"), Texel = Shader.PropertyToID("_LensTexel");

    GfxDirector director;
    Material mat;
    LensPass pass;
    bool draw;
    float open;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        mat = Gfx.Material("DepthOfField");
        if (mat == null || !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Render)) { enabled = false; return; }
        pass = new LensPass(mat);
    }

    void OnEnable() { RenderPipelineManager.beginCameraRendering += Queue; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Queue; }

    void Queue(ScriptableRenderContext ctx, Camera cam)
    {
        if (!draw || pass == null || cam != director.Eye) return;
        var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer != null) renderer.EnqueuePass(pass);
    }

    void LateUpdate()
    {
        draw = GameSettings.Level(GameSettings.Effect.DepthOfField) > 0 && director.Eye != null;
        if (!draw) return;
        float kmh = director.Bus != null ? director.Bus.SpeedKmh : 0f;
        open = Gfx.Ease(open, 1f - Gfx.Smooth(1f, 12f, kmh), 1.5f);
        mat.SetVector(Lens, new Vector4(Mathf.Lerp(120f, 38f, open), Mathf.Lerp(480f, 190f, open), Mathf.Lerp(0.0042f, 0.0075f, open), director.Eye.aspect));
    }

    class LensPass : ScriptableRenderPass
    {
        readonly Material mat;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        class Data { public Material mat; public MaterialPropertyBlock block; public TextureHandle source, soft; public int pass; public Vector4 texel; }

        public LensPass(Material m)
        {
            mat = m;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing - 1;    // before the motion blur
            ConfigureInput(ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer || !res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;
            var source = res.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "ST lens"; desc.clearBuffer = false; desc.msaaSamples = MSAASamples.None; desc.bindTextureMS = false;
            var target = graph.CreateTexture(desc);
            var screen = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            int w = Mathf.Max(8, screen.width / 2), h = Mathf.Max(8, screen.height / 2);
            var small = new TextureDesc(w, h) { format = GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "ST lens, small" };
            var half = graph.CreateTexture(small);
            small.name = "ST lens, soft";
            var soft = graph.CreateTexture(small);
            var texel = new Vector4(1f / screen.width, 1f / screen.height, 0f, 0f);
            Add(graph, res, "Lens: half size", source, TextureHandle.nullHandle, half, 0, texel);
            Add(graph, res, "Lens: blur", half, TextureHandle.nullHandle, soft, 1, texel);
            Add(graph, res, "Lens: together", source, soft, target, 2, texel);
            res.cameraColor = target;
        }

        void Add(RenderGraph graph, UniversalResourceData res, string name, TextureHandle from, TextureHandle soft, TextureHandle to, int pass, Vector4 texel)
        {
            using (var builder = graph.AddRasterRenderPass<Data>(name, out var data))
            {
                data.mat = mat; data.block = block; data.source = from; data.soft = soft; data.pass = pass; data.texel = texel;
                builder.UseTexture(from);
                if (soft.IsValid()) builder.UseTexture(soft);
                builder.UseTexture(res.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(to, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                {
                    d.block.Clear();
                    d.block.SetTexture(Tex, d.source);
                    if (d.soft.IsValid()) d.block.SetTexture(Soft, d.soft);
                    d.block.SetVector(Texel, d.texel);
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.mat, d.pass, MeshTopology.Triangles, 3, 1, d.block);
                });
            }
        }
    }
}
