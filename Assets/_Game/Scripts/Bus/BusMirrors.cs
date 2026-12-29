using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Outside rear-view mirrors that really show what is behind: a small camera at each mirror looks back along the side of
/// the bus (turned a little outwards, like a driver sets them) and renders into a texture shown on the mirror glass,
/// flipped left-right as a mirror is. Low resolution, a ~120 m reach, no shadows or post pass of their own keep them cheap;
/// each is redrawn every GameSettings.MirrorInterval frames in turn, on Low they are off (Settings > Mirrors). The HUD shows the same pictures as insets in the driver's view.
/// </summary>
public class BusMirrors : MonoBehaviour
{
    public Renderer leftGlass, rightGlass;
    public Vector3 leftPos = new Vector3(-1.72f, 2.35f, 5.05f), rightPos = new Vector3(1.72f, 2.35f, 5.05f);

    public RenderTexture Left { get; private set; }
    public RenderTexture Right { get; private set; }
    public bool Active => cams != null && cams[0] != null && cams[0].gameObject.activeSelf;

    Camera[] cams;
    CameraRig rig;
    int frame;
    Material leftMat, rightMat;

    void Start()
    {
        GameSettings.EnsureLoaded();
        Left = new RenderTexture(176, 288, 16, RenderTextureFormat.ARGB32) { name = "MirrorLeft" };
        Right = new RenderTexture(176, 288, 16, RenderTextureFormat.ARGB32) { name = "MirrorRight" };
        cams = new[] { MakeCam("MirrorCam_L", leftPos, 191f, Left), MakeCam("MirrorCam_R", rightPos, 169f, Right) };
        if (leftGlass != null) { leftMat = leftGlass.material; Show(leftMat, Left); }
        if (rightGlass != null) { rightMat = rightGlass.material; Show(rightMat, Right); }
        Apply();
    }

    static void Show(Material m, RenderTexture rt)
    {
        if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", rt); m.SetTextureScale("_BaseMap", new Vector2(-1f, 1f)); m.SetTextureOffset("_BaseMap", new Vector2(1f, 0f)); }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionMap")) { m.SetTexture("_EmissionMap", rt); m.SetTextureScale("_EmissionMap", new Vector2(-1f, 1f)); m.SetTextureOffset("_EmissionMap", new Vector2(1f, 0f)); }
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white * 0.85f);
    }

    Camera MakeCam(string name, Vector3 local, float yaw, RenderTexture rt)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = local;
        go.transform.localRotation = Quaternion.Euler(3f, yaw, 0f);
        var c = go.AddComponent<Camera>();
        c.targetTexture = rt;
        c.fieldOfView = 34f;
        c.nearClipPlane = 0.3f;
        // a mirror shows the road behind within ~120 m: a short reach, no shadow map of its own, no post pass, no depth or
        // colour copies (the mirrors had drawn 1.9-4 million triangles a frame, more than the driver's own view)
        c.farClipPlane = 90f;
        var reach = new float[32];
        for (int i = 0; i < 32; i++) reach[i] = 70f;
        c.layerCullDistances = reach;
        c.allowHDR = false; c.allowMSAA = false;
        c.depth = -5;
        var data = c.GetUniversalAdditionalCameraData();
        data.renderShadows = false; data.renderPostProcessing = false;
        data.requiresDepthTexture = false; data.requiresColorTexture = false;
        c.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);     // no post: no volume blend every frame
        MakeLite(c);
        return c;
    }

    // ---- a mirror draws a lighter scene: no terrain trees or grass, coarser LODs and terrain (GPUCUT on the A35: the
    //      mirrors were 7 ms of the CPU's frame, each mirror camera culling and drawing the whole terrain again)
    static readonly HashSet<Camera> lite = new HashSet<Camera>();
    static readonly List<(Terrain t, bool trees, float err)> savedTerrains = new List<(Terrain, bool, float)>();
    static bool hooked, liteNow;
    static float savedBias;

    /// <summary>Draws this (mirror) camera with no terrain trees or grass, half the LOD bias and a coarse terrain.</summary>
    public static void MakeLite(Camera c)
    {
        if (c == null) return;
        lite.Add(c);
        if (hooked) return;
        hooked = true;
        RenderPipelineManager.beginCameraRendering += LiteBegin;
        RenderPipelineManager.endCameraRendering += LiteEnd;
    }

    static void LiteBegin(ScriptableRenderContext ctx, Camera c)
    {
        if (liteNow || !lite.Contains(c)) return;
        liteNow = true;
        savedBias = QualitySettings.lodBias;
        QualitySettings.lodBias = savedBias * 0.5f;
        savedTerrains.Clear();
        foreach (var t in Terrain.activeTerrains)
        {
            savedTerrains.Add((t, t.drawTreesAndFoliage, t.heightmapPixelError));
            t.drawTreesAndFoliage = false;
            t.heightmapPixelError = Mathf.Max(t.heightmapPixelError, 50f);
        }
    }

    static void LiteEnd(ScriptableRenderContext ctx, Camera c)
    {
        if (!liteNow || !lite.Contains(c)) return;
        liteNow = false;
        QualitySettings.lodBias = savedBias;
        foreach (var (t, trees, err) in savedTerrains) if (t != null) { t.drawTreesAndFoliage = trees; t.heightmapPixelError = err; }
        savedTerrains.Clear();
    }

    /// <summary>Applies Settings > Mirrors and the graphics preset.</summary>
    public void Apply()
    {
        bool on = GameSettings.Mirrors && GameSettings.Graphics != GameSettings.Preset.Low;
        foreach (var c in cams) if (c != null) c.gameObject.SetActive(on);
    }

    void LateUpdate()
    {
        if (cams == null) return;
        bool on = GameSettings.Mirrors && GameSettings.Graphics != GameSettings.Preset.Low;
        if (cams[0].gameObject.activeSelf != on) Apply();
        if (!on) return;
        // each mirror every MirrorInterval frames, in turn (High 2, Medium 3, more when AdaptiveQuality finds the CPU short)
        frame++;
        int every = Mathf.Max(2, GameSettings.MirrorInterval);
        // from outside the bus the mirrors are small on the screen: half as often
        if (rig == null) rig = FindAnyObjectByType<CameraRig>();
        if (rig != null && rig.Current != CameraRig.Mode.Driver) every *= 2;
        cams[0].enabled = frame % every == 0;
        cams[1].enabled = frame % every == 1;
    }

    void OnDestroy()
    {
        if (Left != null) Left.Release();
        if (Right != null) Right.Release();
    }
}
