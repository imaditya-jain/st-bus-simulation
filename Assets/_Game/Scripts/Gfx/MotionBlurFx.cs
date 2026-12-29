using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Motion blur: at speed the road and the verges rush past in a blur, as on film. The player's own bus (and its cab, seen
/// from inside) stays sharp: it moves with the camera. Nothing at a walking pace, nothing when the view jumps to another
/// camera. Settings > EFFECTS > Motion blur; by itself only on Ultra.
/// (URP's own motion blur smears the bus's edges into the road, and needs every moving thing drawn once more.)
/// </summary>
[DefaultExecutionOrder(600)]            // after the camera has moved
public class MotionBlurFx : MonoBehaviour
{
    static readonly int Source = Shader.PropertyToID("_BlurSource"), Repro = Shader.PropertyToID("_BlurRepro"), BusBox = Shader.PropertyToID("_BlurBus"),
                        Amount = Shader.PropertyToID("_Blur"), Size = Shader.PropertyToID("_BlurSize");

    const float Shutter = 1f / 75f;     // how long the shutter stays open: the smear is as long at 30 fps as at 60

    GfxDirector director;
    Material mat;
    BlurPass pass;
    BoxCollider box;
    bool draw, had;
    Vector3 lastAt; Quaternion lastTurn; Matrix4x4 lastProjection;
    float fade;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        mat = Gfx.Material("MotionBlur");
        if (mat == null) { enabled = false; return; }
        pass = new BlurPass(mat);
        if (director.Bus != null) box = director.Bus.GetComponent<BoxCollider>();
    }

    void OnEnable() { RenderPipelineManager.beginCameraRendering += Queue; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Queue; had = false; }

    void Queue(ScriptableRenderContext ctx, Camera cam)
    {
        if (!draw || pass == null || cam != director.Eye) return;
        var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer != null) renderer.EnqueuePass(pass);
    }

    void LateUpdate()
    {
        draw = false;
        int level = GameSettings.Level(GameSettings.Effect.MotionBlur);
        var cam = director.Eye;
        if (level == 0 || cam == null || Time.deltaTime <= 0f) { had = false; return; }

        Vector3 at = cam.transform.position; Quaternion turn = cam.transform.rotation; var projection = cam.projectionMatrix;
        float kmh = director.Bus != null ? director.Bus.SpeedKmh : 0f;
        fade = Gfx.Ease(fade, Gfx.Smooth(18f, 50f, kmh), 0.6f);
        // a jump (another camera, a trip starting) is not a movement
        bool same = had && (at - lastAt).magnitude < 6f * Mathf.Max(1f, Time.deltaTime * 30f) && Quaternion.Angle(turn, lastTurn) < 25f;
        if (same && fade > 0.02f)
        {
            // measured from the camera, not from the world's middle: 30 km down the road a float has no millimetres left
            var now = projection * Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.Rotate(Quaternion.Inverse(turn));
            var before = lastProjection * Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.Rotate(Quaternion.Inverse(lastTurn)) * Matrix4x4.Translate(at - lastAt);
            var back = now.inverse;
            mat.SetMatrix(Repro, before * back);
            var inBox = Matrix4x4.Scale(Vector3.zero);
            if (box != null)
            {
                // the bus's box, a little larger: its mirrors, wheels and roof carrier
                var t = box.transform;
                var half = Vector3.Scale(box.size, t.lossyScale) * 0.5f + new Vector3(0.45f, 0.45f, 0.35f);
                inBox = Matrix4x4.Scale(new Vector3(1f / half.x, 1f / half.y, 1f / half.z)) * Matrix4x4.Rotate(Quaternion.Inverse(t.rotation))
                      * Matrix4x4.Translate(at - t.TransformPoint(box.center));
                mat.SetMatrix(BusBox, inBox * back);
            }
            else mat.SetMatrix(BusBox, Matrix4x4.Scale(new Vector3(1e6f, 1e6f, 1e6f)));
            mat.SetVector(Amount, new Vector4(Mathf.Min(1f, Shutter / Time.deltaTime) * fade, 0.035f, level == 2 ? 9f : 6f, cam.aspect));
            mat.SetVector(Size, new Vector4(cam.pixelWidth, cam.pixelHeight, Time.frameCount % 32, 0f));
            draw = true;
        }
        lastAt = at; lastTurn = turn; lastProjection = projection; had = true;
    }

    class BlurPass : ScriptableRenderPass
    {
        readonly Material mat;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        class Data { public Material mat; public MaterialPropertyBlock block; public TextureHandle source; }

        public BlurPass(Material m)
        {
            mat = m;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer || !res.activeColorTexture.IsValid() || !res.cameraDepthTexture.IsValid()) return;
            var source = res.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "ST motion blur"; desc.clearBuffer = false; desc.msaaSamples = MSAASamples.None; desc.bindTextureMS = false;
            var target = graph.CreateTexture(desc);
            using (var builder = graph.AddRasterRenderPass<Data>("Motion blur", out var data))
            {
                data.mat = mat; data.block = block; data.source = source;
                builder.UseTexture(source);
                builder.UseTexture(res.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(target, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                {
                    d.block.Clear();
                    d.block.SetTexture(Source, d.source);
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 0, MeshTopology.Triangles, 3, 1, d.block);
                });
            }
            res.cameraColor = target;                       // the passes after this one go on from the blurred picture
        }
    }
}
