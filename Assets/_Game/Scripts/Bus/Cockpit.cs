using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// The driver's cab seen from the driver's seat (CameraRig's driver view), as the big driving games show it: a sculpted
/// dashboard across the front, the instrument binnacle in front of the driver with a live speedometer, tachometer, fuel
/// and air gauges, a big two-spoke bus steering wheel that turns with the front wheels, the driver's own arms with the
/// hands closed round the rim at ten to two (two-bone IK; the fists follow the rim as it turns), the A-pillars, the
/// windscreen header with a sun visor, and an interior mirror showing the saloon behind, live.
/// Built at run time round the eyes of whichever body the bus wears (CameraRig.DriverEyeLocal) and the body's front and
/// width (its BoxCollider), and drawn only in the driver's view, so the other views cost nothing. The arms are "Game Ready
/// FPS Arms" (CGTrader, Royalty Free; CockpitImport makes Resources/Cockpit/DriverArms).
/// </summary>
[DefaultExecutionOrder(500)]
public class Cockpit : MonoBehaviour
{
    /// <summary>The cab is drawn (driver's view, cab built).</summary>
    public static bool Showing { get; private set; }
    /// <summary>A cab exists for this bus (CameraRig frames the driver's view for it).</summary>
    public static bool Available { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { Showing = false; Available = false; }

    const float WheelR = 0.25f, RimTube = 0.019f, Tilt = 40f;    // a bus wheel: 50 cm across, 40 degrees from level
    const float SteerRatio = 6f;                                  // wheel degrees per degree of the front wheels (as drawn)

    CameraRig rig; BusController bus;
    Transform root, wheel;
    Vector3 eye, W, axisN, axisUp;                                // in the bus's frame: the eye, the wheel's centre, its axis and 12 o'clock
    Vector3 builtFor = new Vector3(999f, 0f, 0f);
    float wheelDeg;
    Camera mirrorCam; RenderTexture mirrorRt;
    GameObject[] oldCab;
    bool[] oldCabWas;
    int frame;

    class Arm
    {
        public float side;                                        // -1 left, +1 right
        public Transform upper, fore, hand;
        public Quaternion upperBind, foreBind, handBind;          // local rotations of the bind pose (reset every frame)
        public Vector3 gripAxis, back, wristToGrip;               // in the arms' own frame, bind pose
        public Quaternion handInRoot;
    }
    Transform arms; Arm armL, armR;

    static Material dashMat, trimMat, rubberMat, chromeMat, needleMat, plateMat, visorMat;

    void Start()
    {
        rig = FindAnyObjectByType<CameraRig>();
        bus = GetComponent<BusController>();
        // the box bus's simple cab (Day1Setup): hidden while this one is shown, put back as it was afterwards (a coach body
        // keeps it hidden, BusSkin)
        var names = new[] { "Dashboard", "Gauges", "CockpitWheel" };
        var list = new System.Collections.Generic.List<GameObject>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (System.Array.IndexOf(names, t.name) >= 0) list.Add(t.gameObject);
        oldCab = list.ToArray();
        oldCabWas = new bool[oldCab.Length];
    }

    void OnDisable() { Showing = false; }
    void OnDestroy() { if (mirrorRt != null) mirrorRt.Release(); Showing = false; Available = false; }

    void LateUpdate()
    {
        if (rig == null) { rig = FindAnyObjectByType<CameraRig>(); if (rig == null) return; }
        var e = CameraRig.DriverEyeLocal;
        if ((e - builtFor).sqrMagnitude > 1e-6f) Build(e);
        bool show = rig.Current == CameraRig.Mode.Driver && root != null;
        if (root.gameObject.activeSelf != show)
        {
            root.gameObject.SetActive(show);
            for (int i = 0; i < oldCab.Length; i++)
            {
                if (oldCab[i] == null) continue;
                if (show) { oldCabWas[i] = oldCab[i].activeSelf; oldCab[i].SetActive(false); }
                else oldCab[i].SetActive(oldCabWas[i]);
            }
        }
        Showing = show;
        if (!show) { if (mirrorCam != null) mirrorCam.enabled = false; return; }

        // the wheel turns with the front wheels
        float target = bus != null ? bus.SteerAngle * SteerRatio : 0f;
        wheelDeg = Mathf.Lerp(wheelDeg, target, 1f - Mathf.Exp(-20f * Time.deltaTime));
        wheel.localRotation = Quaternion.LookRotation(axisUp, axisN) * Quaternion.AngleAxis(wheelDeg, Vector3.up);

        // the instruments (text only rewritten when its value changes)
        if (bus != null && speedText != null)
        {
            int kmh = Mathf.RoundToInt(bus.SpeedKmh);
            if (kmh != shownKmh) { shownKmh = kmh; speedText.text = kmh.ToString(); }
            speedArc.fillAmount = 0.75f * Mathf.Clamp01(bus.SpeedKmh / 120f);
            revArc.fillAmount = 0.75f * Mathf.Clamp01(bus.Rpm / 3000f);
            if (bus.GearLabel != shownGear) { shownGear = bus.GearLabel; gearText.text = shownGear; }
            fuelBar.fillAmount = Mathf.Clamp01(FuelSystem.Fraction);
            fuelBar.color = FuelSystem.Fraction < 0.15f ? new Color(1f, 0.35f, 0.2f) : new Color(0.45f, 0.9f, 0.6f);
            float air = bus.AirBar;
            airBarImg.fillAmount = Mathf.Clamp01(air / 10f);
            airBarImg.color = bus.LowAir ? new Color(1f, 0.35f, 0.2f) : new Color(0.45f, 0.8f, 1f);
            warnText.text = bus.LowAir ? "LOW AIR" : bus.HandbrakeOn ? "PARKING BRAKE" : "";
            float hr = GameClock.CurrentHour; int mins = Mathf.FloorToInt(hr * 60f) % 1440;
            if (mins != shownMin) { shownMin = mins; clockText.text = $"{mins / 60:00}:{mins % 60:00}"; infoText.text = bus.SpeedKmh > 2f ? "ON ROUTE" : "STOPPED"; }
        }

        // the interior mirror: half as often as the outside ones, on a frame of its own (High every 4th, Medium every 6th),
        // off on Low
        if (mirrorCam != null)
        {
            bool on = GameSettings.Mirrors && GameSettings.Graphics != GameSettings.Preset.Low;
            frame++;
            int every = 2 * Mathf.Max(2, GameSettings.MirrorInterval);
            mirrorCam.enabled = on && frame % every == every - 1;
        }

        PoseArms();
    }

    // ------------------------------------------------------------------ the cab

    static Material Lit(string name, Color c, float smooth, float metal = 0f)
    {
        var m = new Material(Gfx.LitShader) { name = name };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return Gfx.Made(m, metal > 0.5f ? "metal" : "rubber", 0.35f);
    }

    /// <summary>A fine moulded-plastic grain as a normal map (the dashboard's texture under the light).</summary>
    static Texture2D Grain()
    {
        const int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "Cockpit_Grain", wrapMode = TextureWrapMode.Repeat };
        var h = new float[n * n];
        var rnd = new System.Random(7);
        for (int i = 0; i < h.Length; i++) h[i] = (float)rnd.NextDouble();
        for (int pass = 0; pass < 2; pass++)
        {
            var o = new float[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                o[y * n + x] = (h[y * n + x] * 4f + h[y * n + (x + 1) % n] + h[y * n + (x + n - 1) % n] + h[((y + 1) % n) * n + x] + h[((y + n - 1) % n) * n + x]) / 8f;
            h = o;
        }
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n]) * 3f, dy = (h[((y + 1) % n) * n + x] - h[((y + n - 1) % n) * n + x]) * 3f;
            var v = new Vector3(-dx, -dy, 1f).normalized;
            px[y * n + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
        }
        t.SetPixels(px); t.Apply(true, true);
        return t;
    }

    void Materials()
    {
        if (dashMat != null) return;
        var grain = Grain();
        dashMat = Lit("Cockpit_Dash", new Color(0.075f, 0.078f, 0.085f), 0.22f);
        dashMat.SetTexture("_BumpMap", grain); dashMat.EnableKeyword("_NORMALMAP"); dashMat.SetTextureScale("_BaseMap", Vector2.one * 6f);
        trimMat = Lit("Cockpit_Trim", new Color(0.2f, 0.2f, 0.21f), 0.32f);
        trimMat.SetTexture("_BumpMap", grain); trimMat.EnableKeyword("_NORMALMAP");
        rubberMat = Lit("Cockpit_Rim", new Color(0.04f, 0.04f, 0.045f), 0.52f);
        rubberMat.SetTexture("_BumpMap", grain); rubberMat.EnableKeyword("_NORMALMAP");
        chromeMat = Lit("Cockpit_Chrome", new Color(0.78f, 0.78f, 0.8f), 0.86f, 1f);
        plateMat = Lit("Cockpit_Plate", new Color(0.03f, 0.03f, 0.035f), 0.4f);
        visorMat = Lit("Cockpit_Visor", new Color(0.30f, 0.29f, 0.27f), 0.15f);
        needleMat = Lit("Cockpit_Needle", new Color(1f, 0.42f, 0.08f), 0.5f);
        needleMat.EnableKeyword("_EMISSION"); needleMat.SetColor("_EmissionColor", new Color(1f, 0.35f, 0.05f) * 0.8f);
    }

    Material GaugeMat(string tex)
    {
        var m = Lit("Cockpit_" + tex, Color.white, 0.55f);
        var t = Resources.Load<Texture2D>("Dash/" + tex);
        if (t != null) { m.SetTexture("_BaseMap", t); m.SetTexture("_EmissionMap", t); }
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
        // the dial pictures have transparent corners
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.4f); m.EnableKeyword("_ALPHATEST_ON");
        return m;
    }

    void Build(Vector3 e)
    {
        Materials();
        if (root != null) Destroy(root.gameObject);
        builtFor = e; eye = e;
        float front = e.z + 1.25f, halfW = 1.25f;
        var box = GetComponent<BoxCollider>();
        if (box != null) { front = box.center.z + box.size.z * 0.5f; halfW = box.size.x * 0.5f; }
        float glassZ = Mathf.Max(e.z + 0.95f, front - 0.12f);
        bool split = transform.Find("Skin") == null;                   // the box bus has a split windscreen with a centre post

        root = new GameObject("Cockpit").transform;
        root.SetParent(transform, false);

        // the dashboard: a low, sleek moulding right across the cab (its top 0.52 m under the eyes, 27 degrees down at the
        // glass, so the road shows over it), a soft-touch upper skin darker than the lower, a rounded lip towards the driver
        var dash = new MeshKit(1); var upper = new MeshKit(1); var line = new MeshKit(1);
        var lower = new[]
        {
            new Vector2(e.z + 0.64f, e.y - 1.00f), new Vector2(e.z + 0.60f, e.y - 0.66f), new Vector2(e.z + 0.62f, e.y - 0.585f),
        };
        var top = new[]
        {
            new Vector2(e.z + 0.62f, e.y - 0.585f), new Vector2(e.z + 0.66f, e.y - 0.545f), new Vector2(e.z + 0.74f, e.y - 0.525f),
            new Vector2(glassZ - 0.14f, e.y - 0.545f), new Vector2(glassZ, e.y - 0.60f), new Vector2(glassZ, e.y - 1.00f),
        };
        Extrude(dash, lower, -halfW + 0.06f, halfW - 0.06f);
        Extrude(upper, top, -halfW + 0.06f, halfW - 0.06f);
        // a thin chrome line along the lip, right across
        Extrude(line, new[] { new Vector2(e.z + 0.615f, e.y - 0.592f), new Vector2(e.z + 0.622f, e.y - 0.578f) }, -halfW + 0.07f, halfW - 0.07f);
        // the instrument screen's slim hood in front of the driver: a shallow curved shell over the screen
        float bx = e.x;
        const int hoodN = 10;
        for (int k = 0; k < 0 * hoodN; k++)            // (no hood: from the driver's high eye it covered the screen)
        {
            float a0 = Mathf.Lerp(-1f, 1f, k / (float)hoodN), a1 = Mathf.Lerp(-1f, 1f, (k + 1) / (float)hoodN);
            float x0 = bx + a0 * 0.22f, x1 = bx + a1 * 0.22f;
            float y0 = e.y - 0.355f - 0.03f * a0 * a0, y1 = e.y - 0.355f - 0.03f * a1 * a1;
            upper.Quad(0, new Vector3(x0, y0, e.z + 0.76f), new Vector3(x1, y1, e.z + 0.76f), new Vector3(x1, y1 - 0.015f, e.z + 0.92f), new Vector3(x0, y0 - 0.015f, e.z + 0.92f), Vector2.zero, Vector2.one);
            upper.Quad(0, new Vector3(x1, y1 - 0.012f, e.z + 0.76f), new Vector3(x0, y0 - 0.012f, e.z + 0.76f), new Vector3(x0, y0 - 0.027f, e.z + 0.92f), new Vector3(x1, y1 - 0.027f, e.z + 0.92f), Vector2.zero, Vector2.one);
        }
        // the screen's housing: behind the screen, in its plane (it had stood 2 cm in front of it and hidden it)
        var scr = ClusterAt(bx, e); var scrRot = Quaternion.LookRotation(scr - e, Vector3.up);
        upper.Box(0, scr + scrRot * new Vector3(0f, 0f, 0.055f), scrRot, new Vector3(0.38f, 0.125f, 0.10f));
        Emit(dash, "DashLower", trimMat);
        Emit(upper, "DashUpper", dashMat);
        Emit(line, "DashChrome", chromeMat);

        // thin A-pillars, a slim windscreen header, the centre post of a split windscreen, the door's panel and sill
        var trim = new MeshKit(1);
        foreach (float sx in new[] { -1f, 1f })
            trim.Beam(0, new Vector3(sx * (halfW - 0.05f), e.y - 0.58f, glassZ + 0.02f), new Vector3(sx * (halfW - 0.08f), e.y + 0.44f, glassZ - 0.14f), 0.055f);
        trim.Box(0, new Vector3(0f, e.y + 0.52f, glassZ - 0.13f), Quaternion.identity, new Vector3(halfW * 2f - 0.1f, 0.09f, 0.22f));
        if (split) trim.Beam(0, new Vector3(0f, e.y - 0.58f, glassZ + 0.01f), new Vector3(0f, e.y + 0.46f, glassZ - 0.08f), 0.05f);
        float doorLen = glassZ - (e.z - 0.55f);
        trim.Box(0, new Vector3(halfW - 0.03f, e.y - 0.95f, e.z - 0.55f + doorLen * 0.5f), Quaternion.identity, new Vector3(0.05f, 0.72f, doorLen));
        trim.Box(0, new Vector3(halfW - 0.07f, e.y - 0.585f, e.z - 0.55f + doorLen * 0.5f), Quaternion.identity, new Vector3(0.12f, 0.035f, doorLen));
        // the wheel's centre, axis and 12 o'clock; its column shroud down into the dash
        W = new Vector3(e.x, e.y - 0.47f, e.z + 0.43f);
        axisN = new Vector3(0f, Mathf.Cos(Tilt * Mathf.Deg2Rad), -Mathf.Sin(Tilt * Mathf.Deg2Rad));
        axisUp = new Vector3(0f, Mathf.Sin(Tilt * Mathf.Deg2Rad), Mathf.Cos(Tilt * Mathf.Deg2Rad));   // 12 o'clock
        trim.Tube(0, W - axisN * 0.07f, W - axisN * 0.50f, 0.048f, 0.065f, 14, 1f, false);
        Emit(trim, "CabTrim", trimMat);

        // the steering wheel
        wheel = new GameObject("SteeringWheel3D").transform;
        wheel.SetParent(root, false);
        wheel.localPosition = W;
        wheel.localRotation = Quaternion.LookRotation(axisUp, axisN);
        var wmf = wheel.gameObject.AddComponent<MeshFilter>();
        wmf.sharedMesh = WheelMesh();
        var wmr = wheel.gameObject.AddComponent<MeshRenderer>();
        wmr.sharedMaterials = new[] { rubberMat, trimMat, chromeMat };

        Screens(bx, e, glassZ);
        Mirror(e, glassZ);
        Arms(e);
        Available = true;
        root.gameObject.SetActive(false);
    }

    void Emit(MeshKit mk, string name, Material m)
    {
        var go = mk.Emit(root, name, new[] { m }, false, true);
        if (go != null) go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
    }

    /// <summary>A profile (z, y points, listed from the bottom of the driver's side up and over to the glass) swept across x,
    /// with shared vertices along the profile so the lip and the top shade smoothly.</summary>
    static void Extrude(MeshKit mk, Vector2[] prof, float x0, float x1)
    {
        for (int k = 0; k < prof.Length - 1; k++)
        {
            Vector2 p = prof[k], q = prof[k + 1];
            // seen from the driver (behind and above), so listed counter-clockwise from that side
            mk.Quad(0, new Vector3(x0, p.y, p.x), new Vector3(x1, p.y, p.x), new Vector3(x1, q.y, q.x), new Vector3(x0, q.y, q.x),
                Vector2.zero, new Vector2((x1 - x0) * 2f, Vector2.Distance(p, q) * 2f));
        }
        // end caps
        foreach (float x in new[] { x0, x1 })
            for (int k = 1; k < prof.Length - 1; k++)
            {
                var a = new Vector3(x, prof[0].y, prof[0].x); var b = new Vector3(x, prof[k].y, prof[k].x); var c = new Vector3(x, prof[k + 1].y, prof[k + 1].x);
                mk.Tri(0, a, b, c); mk.Tri(0, a, c, b);              // both faces (seen past either pillar)
            }
    }

    /// <summary>The wheel in its own frame (y its axis towards the driver, z 12 o'clock): a rim (torus) with a grip
    /// thickening, two spokes dropping a little from 3 and 9 o'clock to a dished hub, the hub's chrome ring and horn pad.</summary>
    static Mesh WheelMesh()
    {
        var v = new System.Collections.Generic.List<Vector3>(); var nrm = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var rim = new System.Collections.Generic.List<int>(); var spokes = new System.Collections.Generic.List<int>(); var chrome = new System.Collections.Generic.List<int>();
        const int SU = 56, SV = 12;
        for (int i = 0; i <= SU; i++)
        {
            float u = i * Mathf.PI * 2f / SU;
            var rad = new Vector3(Mathf.Sin(u), 0f, Mathf.Cos(u));
            var c = rad * WheelR;
            for (int j = 0; j <= SV; j++)
            {
                float a = j * Mathf.PI * 2f / SV;
                // the rim's section is a little oval, deeper towards the driver (a moulded grip)
                var d = rad * Mathf.Cos(a) * RimTube + Vector3.up * Mathf.Sin(a) * RimTube * 1.25f;
                v.Add(c + d); nrm.Add((rad * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a) * 0.8f).normalized); uv.Add(new Vector2(i * 8f / SU, j / (float)SV));
            }
        }
        for (int i = 0; i < SU; i++)
            for (int j = 0; j < SV; j++)
            {
                int a = i * (SV + 1) + j, b = a + SV + 1;
                rim.Add(a); rim.Add(b); rim.Add(a + 1); rim.Add(b); rim.Add(b + 1); rim.Add(a + 1);
            }
        void Box(System.Collections.Generic.List<int> tris, Vector3 centre, Quaternion rot, Vector3 size)
        {
            var h = size * 0.5f;
            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var f in faces)
            {
                var t1 = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.up; var t2 = Vector3.Cross(f, t1);
                int s = v.Count;
                foreach (var (p, q) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    var local = Vector3.Scale(f + t1 * p + t2 * q, h);
                    v.Add(centre + rot * local); nrm.Add(rot * f); uv.Add(new Vector2(p * 0.5f + 0.5f, q * 0.5f + 0.5f));
                }
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2); tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }
        }
        // two spokes from the hub to 3 and 9 o'clock, dropping 12 degrees towards 6 o'clock, the hub set back (dished)
        foreach (float sx in new[] { -1f, 1f })
        {
            float ang = (90f + 12f) * sx;
            var dir = Quaternion.AngleAxis(ang, Vector3.up) * Vector3.forward;
            var from = dir * 0.07f + Vector3.down * 0.035f; var to = dir * (WheelR - 0.01f);
            var mid = (from + to) * 0.5f;
            Box(spokes, mid, Quaternion.LookRotation((to - from).normalized, Vector3.up), new Vector3(0.055f, 0.016f, (to - from).magnitude));
        }
        Box(spokes, Vector3.down * 0.045f + Vector3.back * 0.02f, Quaternion.identity, new Vector3(0.05f, 0.012f, 0.16f));   // the lower stem
        // the hub: an eight-sided pad with a chrome ring
        const int HS = 16;
        int c0 = v.Count;
        v.Add(Vector3.down * 0.02f); nrm.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.5f));
        for (int k = 0; k <= HS; k++)
        {
            float a = k * Mathf.PI * 2f / HS;
            v.Add(new Vector3(Mathf.Sin(a) * 0.075f, -0.025f, Mathf.Cos(a) * 0.075f)); nrm.Add((Vector3.up * 3f + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a))).normalized); uv.Add(Vector2.zero);
        }
        for (int k = 0; k < HS; k++) { spokes.Add(c0); spokes.Add(c0 + 1 + k); spokes.Add(c0 + 1 + k + 1); }
        int r0 = v.Count;
        for (int k = 0; k <= HS; k++)
        {
            float a = k * Mathf.PI * 2f / HS;
            var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            v.Add(d * 0.075f + Vector3.down * 0.025f); nrm.Add(d); uv.Add(Vector2.zero);
            v.Add(d * 0.082f + Vector3.down * 0.06f); nrm.Add(d); uv.Add(Vector2.zero);
        }
        for (int k = 0; k < HS; k++)
        {
            int a = r0 + 2 * k;
            chrome.Add(a); chrome.Add(a + 1); chrome.Add(a + 2); chrome.Add(a + 1); chrome.Add(a + 3); chrome.Add(a + 2);
        }
        var mesh = new Mesh { name = "SteeringWheel3D" };
        mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 3;
        mesh.SetTriangles(rim, 0); mesh.SetTriangles(spokes, 1); mesh.SetTriangles(chrome, 2);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// The instruments as a modern bus shows them: a digital screen in the slim hood in front of the driver (the speed in
    /// big figures between a glowing speed arc and a rev arc, the gear, fuel and air bars, a low-air warning), and a
    /// centre screen on the dash towards the door (the clock, the route, the next stop), both world-space screens lit
    /// from within.
    /// </summary>
    void Screens(float bx, Vector3 e, float glassZ)
    {
        var centre = ClusterAt(bx, e);
        var rot = Quaternion.LookRotation(centre - e, Vector3.up);       // +z away from the eyes: the screen faces them
        var cv = WorldScreen("Cluster", centre, rot, new Vector2(680f, 200f), 0.34f / 680f);
        var bg = UiKit.Img(cv, "Glass", UiKit.Rounded, new Color(0.02f, 0.035f, 0.05f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 200f));
        bg.rectTransform.pivot = new Vector2(0.5f, 0.5f); bg.type = Image.Type.Sliced;
        Image Arc(string n, float x, Color c, float alpha)
        {
            var img = UiKit.Img(cv, n, UiKit.Ring, new Color(c.r, c.g, c.b, alpha), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(176f, 176f));
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.type = Image.Type.Filled; img.fillMethod = Image.FillMethod.Radial360; img.fillOrigin = (int)Image.Origin360.Bottom; img.fillClockwise = true;
            img.fillAmount = 0.75f; img.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
            return img;
        }
        var cyan = new Color(0.32f, 0.86f, 1f); var amber = new Color(1f, 0.66f, 0.16f);
        Arc("SpeedTrack", -225f, cyan, 0.16f); speedArc = Arc("SpeedArc", -225f, cyan, 1f);
        Arc("RevTrack", 225f, amber, 0.16f); revArc = Arc("RevArc", 225f, amber, 1f);
        speedText = UiKit.Label(cv, "0", 96, TextAnchor.MiddleCenter, Color.white, -1f, true);
        Place(speedText.rectTransform, 0f, 18f, 260f, 110f);
        var unit = UiKit.Label(cv, "km/h", 26, TextAnchor.MiddleCenter, new Color(0.6f, 0.75f, 0.85f));
        Place(unit.rectTransform, 0f, -50f, 200f, 30f);
        gearText = UiKit.Label(cv, "D1", 40, TextAnchor.MiddleCenter, amber, -1f, true);
        Place(gearText.rectTransform, 225f, 0f, 120f, 60f);
        var rpmUnit = UiKit.Label(cv, "x1000 rpm", 18, TextAnchor.MiddleCenter, new Color(0.75f, 0.62f, 0.45f));
        Place(rpmUnit.rectTransform, 225f, -42f, 140f, 24f);
        speedUnitBig = UiKit.Label(cv, "", 22, TextAnchor.MiddleCenter, cyan);
        Place(speedUnitBig.rectTransform, -225f, -42f, 140f, 24f);
        Bar(cv, "Fuel", -95f, -80f, out fuelBar); Bar(cv, "Air", 95f, -80f, out airBarImg);
        var fl = UiKit.Label(cv, "FUEL", 16, TextAnchor.MiddleRight, new Color(0.6f, 0.65f, 0.7f)); Place(fl.rectTransform, -190f, -80f, 60f, 20f);
        var al = UiKit.Label(cv, "AIR", 16, TextAnchor.MiddleLeft, new Color(0.6f, 0.65f, 0.7f)); Place(al.rectTransform, 190f, -80f, 60f, 20f);
        warnText = UiKit.Label(cv, "", 22, TextAnchor.MiddleCenter, new Color(1f, 0.3f, 0.2f), -1f, true);
        Place(warnText.rectTransform, 0f, 80f, 400f, 30f);

        // the centre screen, on the dash towards the door, turned to the driver
        var c2 = new Vector3(bx - 0.62f, e.y - 0.46f, e.z + 0.92f);
        var rot2 = Quaternion.LookRotation(c2 - e, Vector3.up);
        var housing = new MeshKit(1);
        housing.Box(0, c2 + rot2 * new Vector3(0f, 0f, 0.025f), rot2, new Vector3(0.25f, 0.15f, 0.04f));
        Emit(housing, "CentreScreenBody", trimMat);
        var cv2 = WorldScreen("CentreScreen", c2 + rot2 * new Vector3(0f, 0f, 0.003f), rot2, new Vector2(460f, 270f), 0.23f / 460f);
        var bg2 = UiKit.Img(cv2, "Glass", UiKit.Rounded, new Color(0.03f, 0.045f, 0.06f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 270f));
        bg2.rectTransform.pivot = new Vector2(0.5f, 0.5f); bg2.type = Image.Type.Sliced;
        var brand = UiKit.Label(cv2, "MSRTC  ·  ST", 22, TextAnchor.MiddleLeft, new Color(1f, 0.6f, 0.12f), -1f, true); Place(brand.rectTransform, -60f, 105f, 320f, 30f);
        clockText = UiKit.Label(cv2, "", 64, TextAnchor.MiddleLeft, Color.white, -1f, true); Place(clockText.rectTransform, -50f, 40f, 340f, 80f);
        var road = FindAnyObjectByType<RoadPath>();
        var routeT = UiKit.Label(cv2, road != null ? $"{road.fromCity}  →  {road.toCity}".ToUpperInvariant() : "", 26, TextAnchor.MiddleLeft, new Color(0.75f, 0.85f, 0.95f), -1f, true);
        Place(routeT.rectTransform, -10f, -30f, 420f, 34f);
        infoText = UiKit.Label(cv2, "", 22, TextAnchor.MiddleLeft, new Color(0.6f, 0.7f, 0.8f)); Place(infoText.rectTransform, -10f, -80f, 420f, 30f);
    }

    /// <summary>Where the instrument screen sits: seen through the upper half of the wheel (between the rim's top, ~25 deg
    /// below the eye, and the hub, ~47 deg), on the dash top - as a bus driver reads it.</summary>
    static Vector3 ClusterAt(float bx, Vector3 e) => new Vector3(bx, e.y - 0.474f, e.z + 0.80f);

    Image speedArc, revArc, fuelBar, airBarImg;
    Text speedText, gearText, speedUnitBig, warnText, clockText, infoText;
    int shownKmh = -1, shownMin = -1; string shownGear = "";

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h);
    }

    static void Bar(Transform parent, string n, float x, float y, out Image fill)
    {
        var bg = UiKit.Img(parent, n + "Bg", UiKit.Rounded, new Color(1f, 1f, 1f, 0.12f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(120f, 10f));
        bg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        fill = UiKit.Img(bg.transform, n, UiKit.Rounded, new Color(0.45f, 0.9f, 0.6f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(120f, 10f));
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 1f;
    }

    Transform WorldScreen(string name, Vector3 localPos, Quaternion localRot, Vector2 sizePx, float metresPerPx)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(root, false);
        var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = sizePx; rt.localPosition = localPos; rt.localRotation = localRot; rt.localScale = Vector3.one * metresPerPx;
        return go.transform;
    }

    /// <summary>The interior mirror at the top of the windscreen: a small camera looks back down the saloon and its picture,
    /// flipped as a mirror flips it, is shown on the glass.</summary>
    void Mirror(Vector3 e, float glassZ)
    {
        var pos = new Vector3(e.x - 0.78f, e.y + 0.36f, glassZ - 0.26f);
        var holder = new GameObject("InteriorMirror").transform;
        holder.SetParent(root, false);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.LookRotation(pos - e, Vector3.up);
        var frameK = new MeshKit(1);
        frameK.Box(0, new Vector3(0f, 0f, 0.012f), Quaternion.identity, new Vector3(0.32f, 0.095f, 0.022f));
        frameK.Beam(0, new Vector3(0f, 0.06f, 0.02f), holder.InverseTransformPoint(transform.TransformPoint(new Vector3(pos.x, e.y + 0.40f, glassZ - 0.25f))), 0.018f);
        frameK.Emit(holder, "MirrorFrame", new[] { trimMat }, false, false);
        if (mirrorRt == null) mirrorRt = new RenderTexture(320, 96, 16, RenderTextureFormat.ARGB32) { name = "InteriorMirror" };
        var glass = new MeshKit(1);
        glass.Quad(0, new Vector3(-0.148f, -0.038f, 0f), new Vector3(0.148f, -0.038f, 0f), new Vector3(0.148f, 0.038f, 0f), new Vector3(-0.148f, 0.038f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f));
        // URP Unlit is always included in the build (BatchBuild); Lit if it ever is not (it was missing: the cockpit stopped here)
        var glassShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (glassShader == null) glassShader = Shader.Find("Universal Render Pipeline/Lit");
        var gm = new Material(glassShader) { name = "Cockpit_MirrorGlass" };
        gm.SetTexture("_BaseMap", mirrorRt);
        gm.SetColor("_BaseColor", new Color(0.86f, 0.88f, 0.9f));
        glass.Emit(holder, "MirrorGlass", new[] { gm }, false, false);
        var camGo = new GameObject("InteriorMirrorCam");
        camGo.transform.SetParent(holder, false);
        camGo.transform.localPosition = new Vector3(0f, 0f, 0.05f);
        camGo.transform.rotation = transform.rotation * Quaternion.Euler(6f, 180f, 0f);
        mirrorCam = camGo.AddComponent<Camera>();
        mirrorCam.targetTexture = mirrorRt;
        // the cab and the road behind through the rear window: a 90 m reach, no shadow map, no post pass, no copies
        mirrorCam.fieldOfView = 34f; mirrorCam.nearClipPlane = 0.15f; mirrorCam.farClipPlane = 90f;
        var reach = new float[32];
        for (int i = 0; i < 32; i++) reach[i] = 80f;
        mirrorCam.layerCullDistances = reach;
        mirrorCam.allowHDR = false; mirrorCam.allowMSAA = false; mirrorCam.depth = -6;
        var md = mirrorCam.GetUniversalAdditionalCameraData();
        md.renderShadows = false; md.renderPostProcessing = false; md.requiresDepthTexture = false; md.requiresColorTexture = false;
        mirrorCam.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
        BusMirrors.MakeLite(mirrorCam);                                  // no terrain trees or grass, coarse LODs
        mirrorCam.enabled = false;
    }

    // ------------------------------------------------------------------ the driver's arms

    void Arms(Vector3 e)
    {
        var prefab = Resources.Load<GameObject>("Cockpit/DriverArms");
        if (prefab == null) { Debug.LogWarning("Cockpit: no Resources/Cockpit/DriverArms (run CockpitImport)"); return; }
        arms = Instantiate(prefab, root, false).transform;
        arms.name = "DriverArms";
        // the pack also holds the 2.9-million-triangle sculpt its normal map was baked from: it had been drawn with the
        // 11 500-triangle arms, and again for its shadow (6 million triangles a frame, nearly the whole frame on a phone)
        foreach (var r in arms.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : null;
            if (mesh == null) { var mf = r.GetComponent<MeshFilter>(); if (mf != null) mesh = mf.sharedMesh; }
            if (mesh == null) continue;
            long tri = 0;
            for (int sm = 0; sm < mesh.subMeshCount; sm++) tri += (long)mesh.GetIndexCount(sm) / 3;
            if (tri > 100000) { r.enabled = false; Destroy(r); }       // gone, so nothing can switch it back on
        }
        // the rig's own eye (its "Camera" point, 0.43 m up, 7 cm back) on the driver's eyes, then the shoulders dropped to
        // a seated driver's (27 cm under the eyes) so the hands reach the rim with the elbows bent
        arms.localPosition = e - new Vector3(0f, 0.429f, -0.066f) + new Vector3(0f, -0.27f, 0.03f);
        arms.localRotation = Quaternion.identity;
        armL = MakeArm(-1f, "L"); armR = MakeArm(1f, "R");
        foreach (var r in arms.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.On;
    }

    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { var f = Find(c, name); if (f != null) return f; }
        return null;
    }

    Arm MakeArm(float side, string s)
    {
        var a = new Arm { side = side, upper = Find(arms, "arm_" + s), fore = Find(arms, "forearm_" + s), hand = Find(arms, "hand_" + s) };
        if (a.upper == null || a.fore == null || a.hand == null) { Debug.LogWarning("Cockpit: arm bones not found (" + s + ")"); return null; }
        a.upperBind = a.upper.localRotation; a.foreBind = a.fore.localRotation; a.handBind = a.hand.localRotation;
        // the fist's grip in the bind pose: its centre among the curled fingers, the knuckle line (little finger to index)
        // and the back of the hand, all in the arms' own frame
        Vector3 P(string n) { var t = Find(a.hand, n + "_" + s); return t != null ? arms.InverseTransformPoint(t.position) : arms.InverseTransformPoint(a.hand.position); }
        var k1 = new[] { P("index1"), P("middle1"), P("ring1"), P("pinky1") };
        var k2 = new[] { P("index2"), P("middle2"), P("ring2"), P("pinky2") };
        Vector3 knuckles = Vector3.zero, grip = Vector3.zero;
        foreach (var p in k1) { knuckles += p * 0.25f; grip += p; }
        foreach (var p in k2) grip += p;
        grip += P("thumb2") + P("thumb3");
        grip /= 10f;
        a.gripAxis = (k1[0] - k1[3]).normalized;
        a.back = Vector3.ProjectOnPlane(knuckles - grip, a.gripAxis).normalized;
        var handPos = arms.InverseTransformPoint(a.hand.position);
        a.wristToGrip = grip - handPos;
        a.handInRoot = Quaternion.Inverse(arms.rotation) * a.hand.rotation;
        return a;
    }

    void PoseArms()
    {
        if (arms == null) return;
        foreach (var a in new[] { armL, armR })
        {
            if (a == null) continue;
            a.upper.localRotation = a.upperBind; a.fore.localRotation = a.foreBind; a.hand.localRotation = a.handBind;
            // the grip on the rim, ten to two, carried round with the wheel up to 70 degrees (then the wheel slides through)
            float phi = (a.side < 0f ? -60f : 60f) + Mathf.Clamp(wheelDeg, -70f, 70f);
            float r = phi * Mathf.Deg2Rad;
            var right = Vector3.right;
            var radial = right * Mathf.Sin(r) + axisUp * Mathf.Cos(r);
            var tangent = (right * Mathf.Cos(r) - axisUp * Mathf.Sin(r)) * (a.side < 0f ? 1f : -1f);   // towards 12 o'clock
            var pLocal = W + radial * WheelR;
            var backLocal = Vector3.ProjectOnPlane(axisN * 0.75f + radial * 0.55f, tangent).normalized;
            var P = transform.TransformPoint(pLocal);
            var T = transform.TransformDirection(tangent); var B = transform.TransformDirection(backLocal);
            var aw = arms.rotation * a.gripAxis; var bw = arms.rotation * a.back;
            var map = Quaternion.LookRotation(T, B) * Quaternion.Inverse(Quaternion.LookRotation(aw, bw));
            var handRot = map * (arms.rotation * a.handInRoot);
            var wrist = P - map * (arms.rotation * a.wristToGrip);
            var pole = a.upper.position + transform.TransformDirection(new Vector3(a.side * 0.45f, -0.55f, -0.1f));
            TwoBone(a.upper, a.fore, a.hand, wrist, pole);
            a.hand.rotation = handRot;
        }
    }

    /// <summary>Two-bone IK: the upper bone turned so the elbow lands where the triangle of the two bone lengths and the
    /// distance to the target puts it (bent towards the pole), then the lower bone turned onto the target.</summary>
    static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
    {
        Vector3 pa = upper.position, pb = lower.position, pc = end.position;
        float lab = (pb - pa).magnitude, lbc = (pc - pb).magnitude;
        var toT = target - pa;
        float lat = Mathf.Clamp(toT.magnitude, Mathf.Abs(lab - lbc) + 1e-3f, lab + lbc - 1e-3f);
        var dir = toT.normalized;
        var poleDir = Vector3.ProjectOnPlane(pole - pa, dir);
        if (poleDir.sqrMagnitude < 1e-6f) poleDir = Vector3.ProjectOnPlane(Vector3.down, dir);
        poleDir.Normalize();
        float cosA = Mathf.Clamp((lab * lab + lat * lat - lbc * lbc) / (2f * lab * lat), -1f, 1f);
        float angA = Mathf.Acos(cosA);
        var elbow = pa + (dir * Mathf.Cos(angA) + poleDir * Mathf.Sin(angA)) * lab;
        upper.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * upper.rotation;
        pb = lower.position; pc = end.position;
        lower.rotation = Quaternion.FromToRotation(pc - pb, target - pb) * lower.rotation;
    }
}
