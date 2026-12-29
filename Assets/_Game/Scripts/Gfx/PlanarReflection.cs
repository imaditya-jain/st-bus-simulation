using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Planar reflections: what stands on a wet road, or on a river's banks, is drawn a second time by a camera as far below
/// the surface as the player's is above it, looking up; the road (STBus/Surface) and the water (STBus/Water) show that
/// picture, each spot of them where the mirrored view passes through it. Lamps, vehicles, buildings and bridges are really
/// there in the mirror, whether or not they are on the screen.
/// Only while there is something to mirror (rain on the road, a river near and in view); small, without shadows, trees'
/// crowns only from the sky's own picture (HdriLighting), redrawn every second frame (Ultra: every frame).
/// </summary>
[DefaultExecutionOrder(550)]            // after the camera has moved
public class PlanarReflection : MonoBehaviour
{
    /// <summary>1 at a river's bridge .. 0 at 300 m from any (mist lies there longer).</summary>
    public static float NearWater { get; private set; }

    /// <summary>One mirror: its camera, its picture and the names the shaders know them by.</summary>
    class Mirror
    {
        public string name;
        public int tex, vp, plane, data;
        public Camera cam;
        public RenderTexture rt;
        public bool drawn;                  // its picture has been drawn since it was last switched on
        public float strength;
    }

    readonly Mirror road = new Mirror { name = "RoadMirror", tex = Shader.PropertyToID("_STReflectTex"), vp = Shader.PropertyToID("_STReflectVP"), plane = Shader.PropertyToID("_STReflectPlane"), data = Shader.PropertyToID("_STReflect") };
    readonly Mirror water = new Mirror { name = "WaterMirror", tex = Shader.PropertyToID("_STWaterTex"), vp = Shader.PropertyToID("_STWaterVP"), plane = Shader.PropertyToID("_STWaterPlane"), data = Shader.PropertyToID("_STWaterReflect") };

    GfxDirector director;
    readonly Plane[] frustum = new Plane[6];
    Vector3 roadAt, roadUp = Vector3.up;
    bool roadKnown;
    int turn, builtLevel;
    float look;
    BridgeSpec river; float riverY;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) { enabled = false; return; }
        Off(road); Off(water);
    }

    void OnEnable() { RenderPipelineManager.endCameraRendering += Blur; }

    void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= Blur;
        foreach (var m in new[] { road, water })
        {
            Off(m);
            if (m.rt != null) { m.rt.Release(); Destroy(m.rt); m.rt = null; }
            if (m.cam != null) { Destroy(m.cam.gameObject); m.cam = null; }
        }
        NearWater = 0f;
    }

    static void Off(Mirror m)
    {
        m.drawn = false; m.strength = 0f;
        if (m.cam != null) m.cam.enabled = false;
        Shader.SetGlobalVector(m.data, Vector4.zero);
        Shader.SetGlobalTexture(m.tex, Texture2D.blackTexture);
    }

    void LateUpdate()
    {
        var eye = director.Eye;
        int level = GameSettings.Level(GameSettings.Effect.Reflections);
        look -= Time.deltaTime;
        if (look <= 0f) { look = 0.5f; FindRiver(eye); }
        if (level == 0 || eye == null) { if (road.strength > 0f || road.drawn) Off(road); if (water.strength > 0f || water.drawn) Off(water); return; }
        if (level != builtLevel) { builtLevel = level; Resize(road, level); Resize(water, level); }

        float wet = Gfx.Smooth(0.05f, 0.5f, WetWorld.Wet) * (1f - DayNight.Shade);
        bool wantRoad = wet > 0.01f && RoadPlane(eye.transform), wantWater = river != null && RiverInView(eye);
        if (!wantRoad && road.drawn) Off(road);
        if (!wantWater && water.drawn) Off(water);
        if (!wantRoad && !wantWater) return;

        // one mirror a frame at most: turn about when both are wanted, every second frame on High
        turn++;
        bool roadNow = wantRoad && (level == 2 ? !wantWater || turn % 2 == 0 : turn % (wantWater ? 4 : 2) == 0) || wantRoad && !road.drawn;
        bool waterNow = wantWater && !roadNow && (level == 2 ? !wantRoad || turn % 2 == 1 : turn % (wantRoad ? 4 : 2) == (wantRoad ? 2 : 1)) || wantWater && !roadNow && !water.drawn;
        if (road.cam != null) road.cam.enabled = roadNow;
        if (water.cam != null) water.cam.enabled = waterNow;
        if (roadNow) Aim(road, eye, roadAt, roadUp, 0.10f, 190f, level);
        if (waterNow) Aim(water, eye, new Vector3(eye.transform.position.x, riverY, eye.transform.position.z), Vector3.up, 0.02f, 420f, level);
        if (wantRoad && road.drawn)
        {
            road.strength = wet;
            Shader.SetGlobalVector(road.data, new Vector4(wet, 1f / 1.6f, 4.5f, 1f / road.rt.height));
        }
        if (wantWater && water.drawn)
        {
            water.strength = 1f;
            Shader.SetGlobalVector(water.data, new Vector4(1f, 1f / 1.2f, 4f, 1f / water.rt.height));
        }
    }

    // ------------------------------------------------------------------ the surfaces

    /// <summary>The plane of the ground in front of the eye: the route's road where the view is on it, else the ground the
    /// bus's wheels stand on (a stand, a side street).</summary>
    bool RoadPlane(Transform eye)
    {
        Vector3 at, up;
        var g = director.World != null ? director.World.Geo : null;
        if (g != null && Mathf.Abs(director.Lateral) < g.outer[g.Index(director.S)] + 5f)
        {
            int i = g.Index(director.S);
            float way = Vector3.Dot(eye.forward, g.Tangent(i)) >= 0f ? 1f : -1f;
            int a = g.Index(Mathf.Clamp(director.S + way * 3f, 0f, g.Length)), b = g.Index(Mathf.Clamp(director.S + way * 34f, 0f, g.Length));
            Vector3 pa = g.pts[a], pb = g.pts[b];
            var along = pb - pa;
            if (along.sqrMagnitude < 1f) along = g.Tangent(i);
            var across = g.right[a] + Vector3.up * g.bank[a];
            up = Vector3.Cross(along, across).normalized;
            if (up.y < 0f) up = -up;
            at = (pa + pb) * 0.5f;
        }
        else if (director.Bus != null)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var w in director.Bus.wheels) if (w.collider != null && w.collider.GetGroundHit(out var hit)) { sum += hit.point; n++; }
            if (n == 0) return false;
            at = sum / n; up = Vector3.up;
        }
        else return false;
        // follow it gently: a mirror that jumps is seen, one a few centimetres late is not
        float d = Vector3.Dot(at - roadAt, up);
        if (!roadKnown || Mathf.Abs(d) > 1.2f) { roadUp = up; roadAt = at; roadKnown = true; }
        else
        {
            float k = 1f - Mathf.Exp(-Time.deltaTime * 6f);
            roadUp = Vector3.Slerp(roadUp, up, k).normalized;
            // the old plane's height under the new point, eased towards the point's own
            float old = roadAt.y - (roadUp.x * (at.x - roadAt.x) + roadUp.z * (at.z - roadAt.z)) / Mathf.Max(0.5f, roadUp.y);
            roadAt = new Vector3(at.x, Mathf.Lerp(old, at.y, k), at.z);
        }
        return Vector3.Dot(eye.position - roadAt, roadUp) > 0.35f;
    }

    /// <summary>The nearest river, canal or stream with water in it, within 350 m along the road.</summary>
    void FindRiver(Camera eye)
    {
        river = null; NearWater = 0f;
        if (!director.Ready || eye == null || director.World.spec.bridges == null) return;
        float best = 350f; int k = 0;
        foreach (var b in director.World.spec.bridges)
        {
            if (!b.Water) continue;
            int index = k++;
            if (b.kind == "nala" && b.s1 - b.s0 <= 25f) continue;             // a dry stream
            float d = Mathf.Max(0f, Mathf.Abs(director.S - b.Centre) - (b.s1 - b.s0) * 0.5f);
            if (d >= best || index >= director.World.Field.RiverCount) continue;
            best = d; river = b; riverY = director.World.Field.RiverWaterY(index);
        }
        if (river != null) NearWater = 1f - Gfx.Smooth(40f, 300f, best);
    }

    bool RiverInView(Camera eye)
    {
        if (eye.transform.position.y < riverY + 0.4f || !director.Ready) return false;
        var g = director.World.Geo; int i = g.Index(river.Centre);
        GeometryUtility.CalculateFrustumPlanes(eye, frustum);
        // the water runs across the road: two boxes, one each side of the bridge, and one under it
        float half = Mathf.Max(8f, (river.s1 - river.s0) * 0.5f) + 6f;
        for (int side = -1; side <= 1; side++)
        {
            var c = g.pts[i] + g.right[i] * (side * 90f); c.y = riverY;
            if (GeometryUtility.TestPlanesAABB(frustum, new Bounds(c, new Vector3(110f + half, 0.6f, 110f + half)))) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the mirrored camera

    void Resize(Mirror m, int level)
    {
        if (m.rt != null) { m.rt.Release(); Destroy(m.rt); m.rt = null; m.drawn = false; }
        if (m.cam != null) m.cam.targetTexture = null;
    }

    void Build(Mirror m, Camera eye, int level)
    {
        if (m.rt == null)
        {
            int h = level == 2 ? 432 : 288, w = Mathf.Clamp(Mathf.RoundToInt(h * eye.aspect / 8f) * 8, 256, 1024);
            m.rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = m.name, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            m.rt.Create();
        }
        if (m.cam == null)
        {
            var go = new GameObject(m.name);
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.cameraType = CameraType.Reflection;               // drawn straight into its picture: no render scale, no second copy
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0f, 0f, 0f, 0f);    // nothing there: the sky's own reflection shows
            c.allowHDR = true; c.allowMSAA = false; c.useOcclusionCulling = false;
            c.depth = -20;                                      // before the player's view
            var data = c.GetUniversalAdditionalCameraData();
            data.renderShadows = false; data.renderPostProcessing = false; data.requiresDepthTexture = false; data.requiresColorTexture = false;
            c.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
            BusMirrors.MakeLite(c);                             // no terrain trees or grass, coarser models
            m.cam = c;
        }
        m.cam.targetTexture = m.rt;
    }

    void Aim(Mirror m, Camera eye, Vector3 at, Vector3 up, float above, float far, int level)
    {
        Build(m, eye, level);
        var c = m.cam; var t = eye.transform;
        float h = Vector3.Dot(t.position - at, up);
        c.transform.SetPositionAndRotation(t.position - up * (2f * h), Quaternion.LookRotation(Vector3.Reflect(t.forward, up), Vector3.Reflect(t.up, up)));
        c.cullingMask = eye.cullingMask;
        c.ResetProjectionMatrix(); c.ResetCullingMatrix(); c.ResetWorldToCameraMatrix();
        c.nearClipPlane = 0.3f; c.farClipPlane = far;
        c.fieldOfView = Mathf.Min(110f, eye.fieldOfView * 1.08f);              // a little wider: the water's ripples look past the edges
        c.aspect = eye.aspect;
        // cull by the ordinary view, then let the near plane be the surface itself: nothing under the road is in its mirror
        c.cullingMatrix = c.projectionMatrix * c.worldToCameraMatrix;
        var view = c.worldToCameraMatrix;
        Vector3 p = view.MultiplyPoint(at + up * above), n = view.MultiplyVector(up).normalized;
        c.projectionMatrix = c.CalculateObliqueMatrix(new Vector4(n.x, n.y, n.z, -Vector3.Dot(p, n)));
        c.enabled = true;
        m.drawn = true;

        var toPicture = Matrix4x4.TRS(new Vector3(0.5f, 0.5f, 0f), Quaternion.identity, new Vector3(0.5f, 0.5f, 1f));
        Shader.SetGlobalMatrix(m.vp, toPicture * c.projectionMatrix * view);
        Shader.SetGlobalVector(m.plane, new Vector4(up.x, up.y, up.z, -Vector3.Dot(up, at)));
        Shader.SetGlobalTexture(m.tex, m.rt);
    }

    /// <summary>The picture's blurred levels, for rough water and damp road: right after it is drawn.</summary>
    void Blur(ScriptableRenderContext ctx, Camera c)
    {
        if (c == null || c != road.cam && c != water.cam || c.targetTexture == null) return;
        var cmd = CommandBufferPool.Get("Mirror: blurred levels");
        cmd.GenerateMips(c.targetTexture);
        ctx.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }
}
