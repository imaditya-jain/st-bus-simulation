using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The bus's lamps, lit like the real thing and readable on a phone's screen:
///   headlights  one beam from the middle of the front (the two lamps' beams overlap anyway; one light leaves a per-
///               object light free for the street lamps): a soft spread aimed 4.5 degrees down, a little to the kerb side
///               (left-hand traffic), fading gently above and below - no hard cut-off line, so nothing upright ahead gets
///               a bright horizontal stripe, only a gradient brighter towards its foot. It lights the road itself from
///               ~5 to ~20 m (its markings and texture showing); a soft pool laid on the ground ahead (a ground-hugging
///               additive mesh, brightest 8-22 m, widening over the verges) carries the light on to ~55 m. (A real lamp
///               lights the road at a grazing angle: a beam strong enough to light the far road had burnt everything
///               upright a few metres ahead white - user, 2026-12-18: "headlight too bright to view ahead", then "not
///               natural ... bright beam horizontal not covering view properly".) High beam reaches about 140 m.
///   parked      standing with the spring brake on or the doors open (boarding), the automatic lamps drop to parking lamps (the beam and
///               the pool off, the lamp lenses still lit), as a driver does at a stand's platform; the beam comes back
///               as the brake is released. L or the HEAD button overrides until the automatic state next changes.
///   tail lamps  glow at night; brake lamps when the brakes or the spring brake are on; white reversing lamps in reverse.
/// The headlights come on by themselves at dusk and in heavy rain.
/// </summary>
public class BusLights : MonoBehaviour
{
    public Light[] headlights;                 // the two lamp spots made by the scene builder (kept off: the beam is made here)
    public Renderer[] headlightMeshes;
    public Renderer[] tailMeshes;              // found by name (TailLight) if empty
    public Color glow = new Color(1f, 0.95f, 0.75f) * 2.2f;

    // the beam and the road pool (constants: a scene had saved earlier public fields on the component, overriding them)
    const float BeamDipped = 650f, BeamDippedRange = 60f, BeamDippedAngle = 80f;
    const float BeamHigh = 2200f, BeamHighRange = 140f, BeamHighAngle = 56f;
    const float DippedPool = 0.13f, HighPool = 0.15f;       // added brightness of the lit road where the pool is brightest
    const float PoolNear = 3f, DippedFar = 55f, HighFar = 100f;
    static Texture2D dippedCookie, highCookie, poolTex;
    static Material poolMat;

    bool? overrideOn;          // the driver's choice (L / HEAD), until the automatic state next changes
    bool lastAuto;
    bool? on;                  // beam on
    bool? lensesLit;
    bool high;
    Light beam;
    Light[] reverse = new Light[0];
    Material[] meshMats;
    Material[] tailMats;
    BusController bus;
    BusInput input;
    BusDoors doors;
    int lastTailState = -1, lastLensState = -1;

    // the road pool: a grid laid on the ground ahead of the bus, NX across by NZ along
    const int NX = 7, NZ = 12;
    int poolFrame;
    GameObject poolGo;
    Mesh poolMesh;
    readonly Vector3[] poolV = new Vector3[NX * NZ];
    readonly float[] lastY = new float[NX * NZ];
    readonly RaycastHit[] rayHits = new RaycastHit[8];
    float front = 5.4f, lampY = 1.05f;

    /// <summary>Headlights on whatever the hour (in a tunnel: TunnelLight).</summary>
    public static bool ForceOn;

    /// <summary>The beam is on (dipped or high).</summary>
    public bool On => on == true;
    public bool HighBeam => high && On;
    /// <summary>Where the beam comes from and which way it shines (a little down), its cone's angle and its reach, for the
    /// light it throws into mist and rain (VolumetricFog). False while the beam is off.</summary>
    public bool Beam(out Vector3 at, out Vector3 dir, out float cone, out float reach)
    {
        at = default; dir = default; cone = 0f; reach = 0f;
        if (beam == null || !On) return false;
        var t = beam.transform;
        at = t.position; dir = (Quaternion.AngleAxis(high ? 1.5f : 4.5f, t.right) * t.forward).normalized; cone = beam.spotAngle * 0.8f; reach = beam.range;
        return true;
    }
    /// <summary>Night lamps lit (beam or parking lamps).</summary>
    public bool LampsLit => lensesLit == true;

    void Awake()
    {
        bus = GetComponent<BusController>();
        input = GetComponent<BusInput>();
        doors = GetComponent<BusDoors>();
    }

    void OnEnable() { if (input != null) input.HighBeamPressed += ToggleHigh; }
    void OnDisable() { if (input != null) input.HighBeamPressed -= ToggleHigh; if (poolGo != null) poolGo.SetActive(false); }
    void OnDestroy() { if (poolGo != null) Destroy(poolGo); if (poolMesh != null) Destroy(poolMesh); }

    void Start()
    {
        var list = new List<Material>();
        if (headlightMeshes != null)
            foreach (var r in headlightMeshes) { if (r == null) continue; var m = r.material; m.EnableKeyword("_EMISSION"); list.Add(m); }
        meshMats = list.ToArray();
        if (tailMeshes == null || tailMeshes.Length == 0)
        {
            var tl = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r.name == "TailLight") tl.Add(r);
            tailMeshes = tl.ToArray();
        }
        var tm = new List<Material>();
        foreach (var r in tailMeshes) { if (r == null) continue; var m = r.material; m.EnableKeyword("_EMISSION"); tm.Add(m); }
        tailMats = tm.ToArray();

        // the beam: from the middle of the front at the lamps' height (the builder's lamp spots say where they are)
        float y = 1.05f, z = 5.4f;
        foreach (var h in headlights)
        {
            if (h == null) continue;
            h.intensity = 0f; h.enabled = false;
            y = h.transform.localPosition.y; z = Mathf.Max(z, h.transform.localPosition.z);
        }
        lampY = y; front = z;
        var go = new GameObject("Headbeam");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, y, z);
        go.transform.localRotation = Quaternion.identity;        // axis level: the cookie aims the light
        beam = go.AddComponent<Light>();
        beam.type = LightType.Spot; beam.color = new Color(1f, 0.96f, 0.86f); beam.shadows = LightShadows.None;
        beam.renderMode = LightRenderMode.ForcePixel;
        beam.enabled = false;

        // reversing lamps
        var rev = new List<Light>();
        foreach (float x in new[] { -0.9f, 0.9f })
        {
            var rg = new GameObject("ReverseLamp");
            rg.transform.SetParent(transform, false);
            rg.transform.localPosition = new Vector3(x, 1.0f, -5.4f);
            rg.transform.localRotation = Quaternion.Euler(18f, 180f, 0f);
            var l = rg.AddComponent<Light>();
            l.type = LightType.Spot; l.color = Color.white; l.spotAngle = 100f; l.range = 22f; l.intensity = 90f; l.shadows = LightShadows.None;
            l.enabled = false;
            rev.Add(l);
        }
        reverse = rev.ToArray();
        MakePool();
        ApplyBeam();
        if (transform.Find("Skin") != null) RefreshLamps();      // dressed in a downloaded body before this started
    }

    /// <summary>
    /// The lamps again after the bus's body changed (BusSkin): the tail lamps are the visible renderers named TailLight (a
    /// downloaded body's own red lenses, or the box bus's), the head lamps the visible Headlight renderers or the body's
    /// own front lamps (named Lamps) - so the lamps the player sees are the ones that light up.
    /// </summary>
    public void RefreshLamps()
    {
        var tl = new List<Material>(); var hl = new List<Material>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.name == "TailLight") { var m = r.material; m.EnableKeyword("_EMISSION"); tl.Add(m); }
            else if (r.name == "Headlight" || (r.name == "Lamps" && r.transform.parent != null && r.transform.parent.name == "Body")) { var m = r.material; m.EnableKeyword("_EMISSION"); hl.Add(m); }
        }
        tailMats = tl.ToArray();
        if (hl.Count > 0) meshMats = hl.ToArray();
        // the coach's longer body: the beam and the pool start at its own front
        var box = GetComponent<BoxCollider>();
        if (box != null && beam != null)
        {
            front = Mathf.Max(5f, box.center.z + box.size.z * 0.5f);
            beam.transform.localPosition = new Vector3(0f, lampY, front);
        }
        lastTailState = -1; lastLensState = -1; on = null; lensesLit = null;
    }

    /// <summary>Flip the headlights from what they are now (HUD button or L key), until the automatic state next changes.</summary>
    public void Toggle() => overrideOn = !On;
    public void ToggleHigh() { high = !high; ApplyBeam(); }

    void ApplyBeam()
    {
        if (beam == null) return;
        beam.intensity = (high ? BeamHigh : BeamDipped) * Gfx.Lamp * (Gfx.Lamp > 1f ? 1.6f : 1f);
        beam.range = high ? BeamHighRange : BeamDippedRange;
        beam.spotAngle = high ? BeamHighAngle : BeamDippedAngle;
        beam.innerSpotAngle = beam.spotAngle - 10f;
        beam.cookie = Cookie(high);
    }

    /// <summary>The bus standing with its spring brake on, or with its doors open (boarding at a stand's platform or a stop).</summary>
    bool Parked => bus != null && bus.SpeedKmh < 1.5f && (bus.Handbrake01 > 0.5f || (doors != null && doors.IsOpen));

    void Update()
    {
        if (TogglePressed()) Toggle();
        bool dark = DayNight.IsNight || WeatherSystem.Intensity > 0.6f || ForceOn;
        bool auto = dark && (!Parked || ForceOn);
        if (auto != lastAuto) { lastAuto = auto; overrideOn = null; }     // the driver's choice holds until the automatic state changes
        bool want = overrideOn ?? auto;
        if (on != want)
        {
            on = want;
            if (beam != null) beam.enabled = want;
            if (poolGo != null) poolGo.SetActive(want);
        }
        bool lenses = want || dark;                                         // parking lamps: the lenses stay lit
        int lensState = want ? 2 : lenses ? 1 : 0;
        if (lensState != lastLensState)
        {
            lastLensState = lensState;
            lensesLit = lenses;
            foreach (var m in meshMats) m.SetColor("_EmissionColor", lensState == 2 ? glow : lensState == 1 ? glow * 0.35f : Color.black);
        }
        // tail, brake and reversing lamps
        bool braking = bus != null && (bus.BrakePressure > 0.08f || bus.Handbrake01 > 0.5f);
        bool rev = bus != null && bus.Reverse;
        int state = (braking ? 1 : 0) | (lenses ? 2 : 0) | (rev ? 4 : 0);
        if (state != lastTailState)
        {
            lastTailState = state;
            var c = braking ? new Color(1f, 0.05f, 0.02f) * 3.2f : lenses ? new Color(0.9f, 0.04f, 0.02f) * 1.1f : Color.black;
            foreach (var m in tailMats) m.SetColor("_EmissionColor", c);
            foreach (var l in reverse) if (l != null) l.enabled = rev;
        }
    }

    void LateUpdate()
    {
        if (on == true && poolGo != null) LayPool();
    }

    // ------------------------------------------------------------------ the road pool

    void MakePool()
    {
        if (poolMat == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return;
            poolTex = PoolTexture(64, 128);
            poolMat = new Material(sh) { name = "Headbeam_Pool" };
            poolMat.SetTexture("_BaseMap", poolTex);
            poolMat.SetColor("_BaseColor", Color.white);
            poolMat.SetFloat("_Surface", 1f); poolMat.SetFloat("_Blend", 2f);
            poolMat.SetFloat("_SrcBlend", (float)BlendMode.One); poolMat.SetFloat("_DstBlend", (float)BlendMode.One);
            poolMat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); poolMat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            poolMat.SetFloat("_ZWrite", 0f); poolMat.SetFloat("_Cull", (float)CullMode.Back);
            poolMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            poolMat.SetOverrideTag("RenderType", "Transparent");
            poolMat.renderQueue = (int)RenderQueue.Transparent - 10;        // under the lamps' glows and the glass
        }
        poolGo = new GameObject("Headbeam_Pool");                            // world space, not under the bus (no parent moves)
        poolMesh = new Mesh { name = "Headbeam_Pool" };
        poolMesh.MarkDynamic();
        var uv = new Vector2[NX * NZ];
        var tri = new List<int>();
        for (int j = 0; j < NZ; j++)
            for (int i = 0; i < NX; i++)
            {
                uv[j * NX + i] = new Vector2(i / (NX - 1f), j / (NZ - 1f));
                if (i < NX - 1 && j < NZ - 1)
                {
                    int a = j * NX + i, b = a + 1, c = a + NX, d = c + 1;
                    tri.Add(a); tri.Add(c); tri.Add(b); tri.Add(b); tri.Add(c); tri.Add(d);
                }
            }
        for (int k = 0; k < poolV.Length; k++) { poolV[k] = transform.position; lastY[k] = float.NaN; }
        poolMesh.vertices = poolV;
        poolMesh.uv = uv;
        poolMesh.SetTriangles(tri, 0);
        poolGo.AddComponent<MeshFilter>().sharedMesh = poolMesh;
        var mr = poolGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = poolMat;
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        poolGo.SetActive(false);
    }

    /// <summary>The pool's grid laid on whatever is under it (road, street, verge), the bus's own body and vehicles left
    /// out; dipped from 3 m to 55 m ahead and widening over the verges, high beam out to 100 m. The ground under a third
    /// of the rows is looked for each frame (the rest keep their last height: the ground under a row hardly changes in
    /// two frames), so the pool costs ~28 short rays a frame.</summary>
    void LayPool()
    {
        var t = transform;
        float far = high ? HighFar : DippedFar;
        float k = (high ? HighPool : DippedPool) * Gfx.Lamp;         // (a display value: Unity turns it into light)
        var up = Vector3.up;
        int phase = poolFrame++ % 3;
        for (int j = 0; j < NZ; j++)
        {
            float f = j / (NZ - 1f);
            float along = Mathf.Lerp(PoolNear, far, f * f * 0.55f + f * 0.45f);   // closer rows near the bus
            // a real beam's spread: ~4.5 m wide at the bumper, the full road and its verges at 20 m, ~25 m wide at 55 m
            float half = high ? Mathf.Min(1.9f + 0.17f * along, 12f) : Mathf.Min(2.2f + 0.3f * along, 13f);
            for (int i = 0; i < NX; i++)
            {
                float across = Mathf.Lerp(-half, half, i / (NX - 1f)) - 0.5f * f;   // a little to the kerb side, as the beam
                var p = t.TransformPoint(new Vector3(across, 0f, front + along));
                int idx = j * NX + i;
                float y = lastY[idx];
                if (j % 3 == phase || float.IsNaN(y))
                {
                    y = Ground(p + up * 4f, 9f, p.y, out bool hit);
                    if (!hit) y = float.IsNaN(lastY[idx]) ? t.position.y - 0.5f : lastY[idx];
                    lastY[idx] = y;
                }
                poolV[idx] = new Vector3(p.x, y + 0.05f, p.z);
            }
        }
        poolMesh.vertices = poolV;
        poolMesh.RecalculateBounds();
        var c = new Color(1f, 0.95f, 0.82f) * k;
        if (poolMat.GetColor("_BaseColor") != c) poolMat.SetColor("_BaseColor", c);
    }

    /// <summary>The height of the ground under a point: of everything under it that is not this bus or a vehicle, the
    /// surface nearest the bus's own ground level there (not a gantry overhead, nor the ground under a flyover).</summary>
    float Ground(Vector3 from, float depth, float expect, out bool hit)
    {
        int n = Physics.RaycastNonAlloc(from, Vector3.down, rayHits, depth, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NaN, bestD = float.MaxValue; hit = false;
        for (int i = 0; i < n; i++)
        {
            var h = rayHits[i];
            if (h.rigidbody != null || h.transform.IsChildOf(transform)) continue;      // the bus, traffic, the tow van
            float d = Mathf.Abs(h.point.y - expect);
            if (d < bestD) { bestD = d; best = h.point.y; hit = true; }
        }
        return best;
    }

    /// <summary>The pool's pattern (v along the grid's rows: 0 the bumper, ~0.19 at 8 m, ~0.5 at 22 m, 1 at the far end):
    /// rising from the bumper to full by ~8 m, full to ~22 m, then fading smoothly to nothing; across, full over the middle
    /// half and soft to the sides, a little brighter on the kerb (left) side. Additive (colour = brightness).</summary>
    static Texture2D PoolTexture(int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "HeadbeamPool" };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h;
                float side = 1f - Mathf.SmoothStep(0.45f, 1f, Mathf.Abs(u));
                float rise = Mathf.SmoothStep(0f, 1f, v / 0.19f);
                float fade = v < 0.5f ? 1f : Mathf.Pow(1f - (v - 0.5f) / 0.5f, 1.6f);
                float b = side * rise * fade * (1f - 0.12f * u);
                byte c = (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f);
                px[y * w + x] = new Color32(c, c, c, 255);
            }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }

    // ------------------------------------------------------------------ the beam's pattern

    /// <summary>
    /// The beam pattern across the spot's cone (u left-right, v down-up; the axis is level), as a real headlamp's: dipped
    /// - brightest 1.5 degrees down and 2 degrees to the kerb (left), a third as bright at the horizon, falling as
    /// (t0 / t)^2 below its brightest (the near road is the pool's), a sharp cut-off above the horizon with a 15-degree
    /// kick-up on the left; high - brightest at the horizon, fading over 3 degrees above it and narrower.
    /// </summary>
    static Texture2D Cookie(bool high)
    {
        if (high && highCookie != null) return highCookie;
        if (!high && dippedCookie != null) return dippedCookie;
        const int N = 128;
        float half = Mathf.Tan((high ? BeamHighAngle : BeamDippedAngle) * 0.5f * Mathf.Deg2Rad);
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = high ? "HighBeamCookie" : "DippedCookie" };
        // vertically: brightest `aim` degrees below the axis, fading over sUp degrees above that and sDown below (degrees)
        float aim = high ? 1f : 4.5f, sUp = high ? 1.6f : 2f, sDown = high ? 3.5f : 4.5f;
        // across: a wide plateau, a little to the kerb (left) on dipped
        float xHot = high ? 0f : -Mathf.Tan(2f * Mathf.Deg2Rad), sx = high ? 0.2f : 0.42f;
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;          // -1..1 across the cone
                float tx = u * half, ty = v * half;                                         // tangents of the ray
                float down = -Mathf.Atan(ty) * Mathf.Rad2Deg;                               // degrees below the axis
                float dv = (down - aim) / (down < aim ? sUp : sDown);
                float b = Mathf.Exp(-0.5f * dv * dv);
                b *= 0.25f + 0.75f * Mathf.Exp(-((tx - xHot) * (tx - xHot)) / (2f * sx * sx));
                float r = Mathf.Sqrt(u * u + v * v);
                b *= 1f - Mathf.SmoothStep(0.72f, 1f, r);                                   // soft edge of the cone
                byte c = (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f);
                px[y * N + x] = new Color32(c, c, c, c);
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        if (high) highCookie = tex; else dippedCookie = tex;
        return tex;
    }

    static bool TogglePressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.L);
#elif ENABLE_INPUT_SYSTEM
        return UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.lKey.wasPressedThisFrame;
#else
        return false;
#endif
    }
}
