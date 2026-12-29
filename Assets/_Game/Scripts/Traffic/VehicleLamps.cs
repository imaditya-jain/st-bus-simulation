using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Night lamps on every traffic vehicle (user, 2026-12-17: "vehicle lights (front and tail light)"). The imported models
/// (trucks, buses, the Maruti, the autos) had none at all - only the game's own drawn cars lit their lamp paint - so at
/// night most traffic drove dark. Each vehicle gets:
///   head lamps   warm-white glows facing ahead (one on a bike or an auto)
///   tail lamps   red glows facing back, brighter while it slows or stands (brake lamps)
///   beam         a soft pool of headlight on the road ahead of it
/// from three shared additive materials (batched), placed from the vehicle's own bounds, on from dusk to dawn
/// (TrafficFactory.SetNight) and costing nothing by day. A far vehicle's lamps stay lit after its body is culled, as real
/// lamps are seen far beyond the car.
/// </summary>
public class VehicleLamps : MonoBehaviour
{
    static readonly List<VehicleLamps> all = new List<VehicleLamps>();
    static Material head, tail, brake, beam;
    static Mesh quad;
    public static bool Night { get; private set; }

    readonly List<Renderer> heads = new List<Renderer>(), tails = new List<Renderer>(), beams = new List<Renderer>();
    TrafficVehicle vehicle;
    string kind;
    float lastSpeed;
    bool braking, shown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all.Clear(); Night = false; }

    /// <summary>Lamps on (night) or off (day) on every vehicle.</summary>
    public static void SetNight(bool night)
    {
        Night = night;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (all[i] == null) { all.RemoveAt(i); continue; }
            all[i].Show(night);
        }
    }

    /// <summary>Puts the lamps on a traffic vehicle (once; Refit after its shape changes).</summary>
    public static VehicleLamps Add(GameObject go, string kind)
    {
        var l = go.GetComponent<VehicleLamps>();
        if (l == null) { l = go.AddComponent<VehicleLamps>(); l.kind = kind; l.vehicle = go.GetComponent<TrafficVehicle>(); all.Add(l); }
        l.Refit();
        return l;
    }

    void OnDestroy() { all.Remove(this); }

    /// <summary>Places (again) the lamps from the vehicle's present shape.</summary>
    public void Refit()
    {
        Materials();
        foreach (var r in heads) if (r != null) Destroy(r.gameObject);
        foreach (var r in tails) if (r != null) Destroy(r.gameObject);
        foreach (var r in beams) if (r != null) Destroy(r.gameObject);
        heads.Clear(); tails.Clear(); beams.Clear(); sizeK = 1f; sizeTimer = 0f;

        // the body's bounds in the vehicle's own space: its collider (sized to the body by TrafficFactory); failing that its
        // visible renderers. (All the children, hidden ones too, had been measured: a pooled vehicle's spare shapes and
        // people put a car's lamps a metre out beside it, floating in the air.)
        bool any = false; var b = new Bounds();
        var box = GetComponent<BoxCollider>();
        if (box != null && box.size.sqrMagnitude > 0.5f) { b = new Bounds(box.center, box.size); any = true; }
        if (!any) foreach (var r in GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r.GetComponentInParent<OccupantSet>() != null) continue;
            if (r.sharedMaterial == head || r.sharedMaterial == tail || r.sharedMaterial == brake || r.sharedMaterial == beam) continue;
            var wb = r.bounds;
            for (int k = 0; k < 8; k++)
            {
                var c = wb.center + Vector3.Scale(wb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                var lp = transform.InverseTransformPoint(c);
                if (!any) { b = new Bounds(lp, Vector3.zero); any = true; } else b.Encapsulate(lp);
            }
        }
        if (!any) b = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 1.5f, 4f));
        float hw = b.extents.x, h = b.size.y, ground = b.min.y;
        bool single = kind == "bike" || kind == "auto";
        bool big = kind == "truck" || kind == "bus";
        float headY = ground + Mathf.Clamp(h * (big ? 0.3f : 0.42f), 0.55f, 1.15f);
        float tailY = ground + Mathf.Clamp(h * (big ? 0.32f : 0.55f), 0.6f, 1.2f);
        // the glow quads are the lamp and its halo (the core is a third of the quad): big enough to read as a lamp at 100 m
        float headSize = big ? 1.25f : 1.0f, tailSize = big ? 0.95f : 0.8f;
        if (single || kind == "bike")
            heads.Add(Lamp("HeadGlow", new Vector3(0f, headY, b.max.z + 0.03f), Vector3.forward, headSize * 0.9f, headSize * 0.9f, head));
        else
            foreach (float sx in new[] { -1f, 1f })
                heads.Add(Lamp("HeadGlow", new Vector3(sx * hw * 0.72f, headY, b.max.z + 0.03f), Vector3.forward, headSize, headSize * 0.75f, head));
        if (kind == "bike")
            tails.Add(Lamp("TailGlow", new Vector3(0f, tailY, b.min.z - 0.03f), Vector3.back, tailSize, tailSize, tail));
        else
            foreach (float sx in new[] { -1f, 1f })
                tails.Add(Lamp("TailGlow", new Vector3(sx * hw * 0.8f, tailY, b.min.z - 0.03f), Vector3.back, tailSize, tailSize * 0.8f, tail));
        // the pool of light the head lamps throw on the road ahead
        float bw = single ? 2.2f : big ? 3.6f : 3.0f, bl = single ? 7f : big ? 12f : 10f;
        var pool = Lamp("Beam", new Vector3(0f, ground + 0.07f, b.max.z + 0.8f + bl * 0.5f), Vector3.down, bw, bl, beam);
        pool.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        beams.Add(pool);
        shown = !Night; Show(Night);
    }

    Renderer Lamp(string name, Vector3 pos, Vector3 facing, float w, float h, Material m)
    {
        var g = new GameObject(name);
        g.transform.SetParent(transform, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.LookRotation(-facing);    // the quad is seen from its -z side: towards `facing`
        g.transform.localScale = new Vector3(w, h, 1f);
        g.AddComponent<MeshFilter>().sharedMesh = quad;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.allowOcclusionWhenDynamic = false;
        return r;
    }

    void Show(bool on)
    {
        if (on == shown) return;
        shown = on;
        foreach (var r in heads) if (r != null) r.enabled = on;
        foreach (var r in tails) if (r != null) r.enabled = on;
        foreach (var r in beams) if (r != null) r.enabled = on;
    }

    float sizeTimer; float sizeK = 1f;

    void Update()
    {
        if (!Night || vehicle == null) return;
        // far lamps keep a readable size (a real lamp stays a bright point long after the car is a speck): the quads grow
        // with the distance from the camera beyond 40 m, up to three times
        sizeTimer -= Time.deltaTime;
        if (sizeTimer <= 0f)
        {
            sizeTimer = 0.25f;
            var cam = Camera.main;
            float k = cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, transform.position) / 40f, 1f, 3f) : 1f;
            if (Mathf.Abs(k - sizeK) > 0.08f)
            {
                float f = k / sizeK; sizeK = k;
                foreach (var r in heads) if (r != null) r.transform.localScale = Vector3.Scale(r.transform.localScale, new Vector3(f, f, 1f));
                foreach (var r in tails) if (r != null) r.transform.localScale = Vector3.Scale(r.transform.localScale, new Vector3(f, f, 1f));
            }
        }
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float decel = (lastSpeed - vehicle.speed) / dt;
        lastSpeed = vehicle.speed;
        bool now = decel > 1.0f || vehicle.speed < 0.6f;               // slowing hard, or standing (foot on the brake)
        if (now == braking) return;
        braking = now;
        foreach (var r in tails) if (r != null) r.sharedMaterial = now ? brake : tail;
    }

    // ------------------------------------------------------------------ shared materials

    static void Materials()
    {
        if (quad != null && head != null) return;
        quad = new Mesh { name = "LampQuad" };
        quad.SetVertices(new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) });
        quad.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
        quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
        quad.RecalculateNormals(); quad.RecalculateBounds();
        var glow = Glow(64);
        var pool = Pool(32, 128);
        head = Additive("Lamp_Head", glow, new Color(1f, 0.93f, 0.78f) * 2.8f);
        tail = Additive("Lamp_Tail", glow, new Color(1f, 0.10f, 0.05f) * 2.2f);
        brake = Additive("Lamp_Brake", glow, new Color(1f, 0.14f, 0.07f) * 4.2f);
        beam = Additive("Lamp_Beam", pool, new Color(1f, 0.9f, 0.72f) * 0.32f);
    }

    static Material Additive(string name, Texture2D tex, Color c)
    {
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(sh) { name = name };
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1f);                                    // transparent
        m.SetFloat("_Blend", 2f);                                      // additive
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Back);                    // a head lamp seen from the front only, a tail lamp from behind
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.enableInstancing = true;
        return m;
    }

    /// <summary>A round glow: a bright core and a soft halo (colour and alpha fall off together: pure additive).</summary>
    static Texture2D Glow(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "LampGlow" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float v = Mathf.Clamp01(Mathf.Exp(-r * r * 9f) * 1.0f + Mathf.Exp(-r * r * 2.2f) * 0.35f) * Mathf.Clamp01((1f - r) * 4f);
                byte b = (byte)(255f * v);
                px[y * n + x] = new Color32(b, b, b, b);
            }
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }

    /// <summary>The headlight pool: bright near the car, fading with distance, soft at the sides.</summary>
    static Texture2D Pool(int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "LampBeam" };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h;        // v 0 at the car .. 1 far
                float across = Mathf.Exp(-u * u * (3.5f - 2f * v));            // the beam spreads as it goes
                float along = Mathf.SmoothStep(0f, 1f, v * 6f) * Mathf.Pow(1f - v, 1.6f);
                byte b = (byte)(255f * Mathf.Clamp01(across * along * 1.3f));
                px[y * w + x] = new Color32(b, b, b, b);
            }
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }
}
