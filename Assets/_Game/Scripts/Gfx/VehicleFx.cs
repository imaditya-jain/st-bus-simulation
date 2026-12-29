using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What vehicles throw up and leave behind: diesel smoke when the bus pulls (more from a worn engine, white vapour on a cold
/// morning), dust when its wheels run off the paving, spray and mist from the tyres on a wet road (the bus and the four
/// vehicles nearest the camera), smoke and black marks from tyres that skid, sparks where steel scrapes concrete or
/// another vehicle. Lit by the sky and the sun (STBus/Particle), so none of it glows at night.
/// </summary>
[DefaultExecutionOrder(530)]
public class VehicleFx : MonoBehaviour
{
    const int Others = 4;

    GfxDirector director;
    BusController bus;
    BusInput input;
    Rigidbody body;
    ParticleSystem smoke, spray, sparks;
    float exhaustOwed, tail = -5.4f;
    readonly float[] dustOwed = new float[8], sprayOwed = new float[8], skidOwed = new float[8], theirSpray = new float[Others], theirSmoke = new float[Others];
    readonly TrafficVehicle[] near = new TrafficVehicle[Others];
    TrafficManager traffic;
    float look;
    SkidMarks marks;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        bus = director.Bus;
        var puff = Gfx.Material("Smoke"); var drops = Gfx.Material("Spray"); var spark = Gfx.Material("Spark");
        if (bus == null || puff == null) { enabled = false; return; }
        input = bus.GetComponent<BusInput>(); body = bus.GetComponent<Rigidbody>();
        smoke = Gfx.Particles(transform, "Smoke", puff, 420, 0.28f, -0.01f, 1.1f);
        if (drops != null) spray = Gfx.Particles(transform, "Spray", drops, 360, 0.45f, 0.55f, 0.9f);
        if (spark != null)
        {
            sparks = Gfx.Particles(transform, "Sparks", spark, 160, 1f, 1f, 0.4f, false);
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.035f; r.lengthScale = 1.2f;
            bus.gameObject.AddComponent<Scrape>().To = this;
        }
        var skid = Gfx.Material("SkidMark");
        if (skid != null) marks = new SkidMarks(skid, bus.wheels != null ? bus.wheels.Length : 4);
        var box = bus.GetComponent<BoxCollider>();
        if (box != null) tail = box.center.z - box.size.z * 0.5f;
    }

    void OnDestroy() { if (marks != null) marks.Destroy(); }

    void Update()
    {
        int level = GameSettings.Level(GameSettings.Effect.Particles);
        if (marks != null) marks.Draw(director.Eye);
        if (level == 0 || director.Eye == null || Time.deltaTime <= 0f) return;
        Exhaust(level);
        Wheels(level);
        if (level > 1 || WetWorld.Wet > 0.25f) Traffic(level);
    }

    static ParticleSystem.EmitParams Puff(Vector3 at, Vector3 velocity, float size, float life, Color colour) => new ParticleSystem.EmitParams
    {
        position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = colour,
        rotation = Random.Range(0f, 360f), angularVelocity = Random.Range(-25f, 25f),
    };

    // ------------------------------------------------------------------ the engine

    void Exhaust(int level)
    {
        if (DayNight.Shade > 0.9f && level < 2) return;
        float pull = input != null ? Mathf.Clamp01(input.Throttle) : 0f, speed = bus.SpeedKmh;
        // black smoke comes with the pedal down and the engine still slow: pulling away, changing up on a climb
        float labour = pull * Mathf.Clamp01(1.25f - (bus.Rpm - 900f) / 1300f), worn = 1f + (100f - bus.condition) * 0.018f;
        float hour = GameClock.CurrentHour; int month = System.DateTime.Now.Month;
        bool cold = (month >= 11 || month <= 2) && (hour < 8.5f || hour > 22f);
        int n = Gfx.Due(ref exhaustOwed, (3.5f + 13f * labour * worn) * (level > 1 ? 1.4f : 1f));
        if (n == 0) return;
        var t = bus.transform;
        var at = t.TransformPoint(new Vector3(0.78f, 0.42f, tail - 0.05f));
        var v = body.linearVelocity * 0.25f + Gfx.WindNow * 0.5f;
        for (int k = 0; k < n; k++)
        {
            float dark = Mathf.Lerp(cold ? 0.85f : 0.42f, 0.13f, labour), thick = Mathf.Lerp(cold ? 0.12f : 0.05f, 0.30f, labour) * Mathf.Min(1.6f, worn);
            smoke.Emit(Puff(at + Random.insideUnitSphere * 0.05f, v - t.forward * (0.9f + pull * 1.5f) + Vector3.up * (0.25f + 0.35f * labour) + Random.insideUnitSphere * 0.25f,
                            Random.Range(0.7f, 1.1f) + labour * 0.9f, Random.Range(0.8f, 1.5f), new Color(dark, dark, dark * 1.02f, Mathf.Clamp01(thick))), 1);
        }
    }

    // ------------------------------------------------------------------ the wheels

    void Wheels(int level)
    {
        if (bus.wheels == null) return;
        float speed = body.linearVelocity.magnitude;
        var road = body.linearVelocity;
        bool unpaved = director.World != null && director.World.spec != null && director.World.spec.IsUnpaved(director.S);
        for (int i = 0; i < bus.wheels.Length && i < dustOwed.Length; i++)
        {
            var w = bus.wheels[i];
            WheelHit hit = default;
            if (w.collider == null || !w.collider.GetGroundHit(out hit)) { if (marks != null) marks.Lift(i); continue; }
            bool earth = unpaved || hit.collider is TerrainCollider;
            bool rear = !w.steer;
            var behind = hit.point - bus.transform.forward * 0.35f + Vector3.up * 0.12f;

            if (earth && speed > 1.5f)
            {
                // soil: dust when dry, clods and muddy water when wet
                if (WetWorld.Wet < 0.35f)
                {
                    int n = Gfx.Due(ref dustOwed[i], Mathf.Min(speed * 1.5f, 20f) * (rear ? 1f : 0.45f) * (level > 1 ? 1.5f : 1f));
                    for (int k = 0; k < n; k++)
                        smoke.Emit(Puff(behind + Random.insideUnitSphere * 0.15f, road * 0.18f + Gfx.WindNow + new Vector3(Random.Range(-0.7f, 0.7f), Random.Range(0.5f, 1.5f), Random.Range(-0.7f, 0.7f)),
                                        Random.Range(1.4f, 2.8f), Random.Range(1.3f, 2.6f), new Color(0.66f, 0.54f, 0.40f, Mathf.Clamp01(0.10f + speed * 0.022f))), 1);
                }
                else if (spray != null)
                    for (int k = Gfx.Due(ref dustOwed[i], Mathf.Min(speed * 1.4f, 16f)); k > 0; k--)
                        spray.Emit(Puff(behind, road * 0.35f + new Vector3(Random.Range(-1f, 1f), Random.Range(1f, 2.4f), Random.Range(-1f, 1f)), Random.Range(0.35f, 0.7f), Random.Range(0.4f, 0.7f), new Color(0.42f, 0.33f, 0.24f, 0.6f)), 1);
            }
            else if (WetWorld.Wet > 0.2f && speed > 4f) Splash(ref sprayOwed[i], behind, road, speed, rear ? 1f : 0.5f, level);

            // a locked or sliding tyre
            float slide = Mathf.Max(Mathf.Abs(hit.sidewaysSlip) * 1.6f, Mathf.Abs(hit.forwardSlip));
            bool skids = bus.Skidding && slide > 0.32f && speed > 2.5f && !earth;
            if (skids && WetWorld.Wet < 0.4f)
                for (int k = Gfx.Due(ref skidOwed[i], 16f * (level > 1 ? 1.5f : 1f)); k > 0; k--)
                    smoke.Emit(Puff(hit.point + Vector3.up * 0.1f, road * 0.12f + Gfx.WindNow * 0.6f + Vector3.up * Random.Range(0.3f, 0.9f) + Random.insideUnitSphere * 0.4f,
                                    Random.Range(1.0f, 2.0f), Random.Range(0.9f, 1.7f), new Color(0.82f, 0.82f, 0.84f, 0.30f)), 1);
            if (marks != null) { if (skids) marks.Add(i, hit.point, hit.normal, road, 0.24f, Mathf.Clamp01(slide) * (1f - 0.7f * WetWorld.Wet)); else marks.Lift(i); }
        }
    }

    /// <summary>Water off a tyre: drops thrown up and back, and at speed a mist that hangs behind the vehicle.</summary>
    void Splash(ref float owed, Vector3 at, Vector3 velocity, float speed, float much, int level)
    {
        float wet = WetWorld.Wet * (0.55f + 0.45f * WetWorld.Puddles), fast = Mathf.InverseLerp(4f, 22f, speed);
        int n = Gfx.Due(ref owed, (5f + 17f * fast) * wet * much * (level > 1 ? 1.5f : 1f));
        for (int k = 0; k < n; k++)
        {
            var side = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
            if (spray != null && (k & 1) == 0)
                spray.Emit(Puff(at + side * 0.1f, velocity * 0.45f + side * 0.8f + Vector3.up * Random.Range(0.8f, 1.6f + 1.6f * fast), Random.Range(0.45f, 0.9f), Random.Range(0.3f, 0.6f), new Color(0.85f, 0.88f, 0.92f, 0.45f * wet)), 1);
            else
                smoke.Emit(Puff(at + side * 0.15f + Vector3.up * 0.15f, velocity * 0.32f + Gfx.WindNow * 0.5f + side * 0.5f + Vector3.up * Random.Range(0.4f, 1.1f), 1.0f + 1.7f * fast, Random.Range(0.5f, 1.1f), new Color(0.86f, 0.89f, 0.93f, (0.06f + 0.10f * fast) * wet)), 1);
        }
    }

    // ------------------------------------------------------------------ the others on the road

    void Traffic(int level)
    {
        var eye = director.Eye.transform.position;
        look -= Time.deltaTime;
        if (look <= 0f)
        {
            look = 0.5f;
            for (int k = 0; k < Others; k++) near[k] = null;
            if (traffic == null) traffic = FindAnyObjectByType<TrafficManager>();
            if (traffic == null) { look = 3f; return; }
            var all = traffic.Active;
            for (int i = 0; i < all.Count; i++)
            {
                var v = all[i];
                if (v == null || !v.Active || v.speed < 4f) continue;
                float d = (v.transform.position - eye).sqrMagnitude;
                if (d > 60f * 60f) continue;
                for (int k = 0; k < Others; k++)                             // the nearest four, nearest first
                {
                    if (near[k] != null && (near[k].transform.position - eye).sqrMagnitude <= d) continue;
                    for (int j = Others - 1; j > k; j--) near[j] = near[j - 1];
                    near[k] = v;
                    break;
                }
            }
        }
        for (int k = 0; k < Others; k++)
        {
            var v = near[k];
            if (v == null || !v.Active || v.speed < 3f) continue;
            var t = v.transform; var way = t.forward * v.speed;
            if (WetWorld.Wet > 0.2f)
            {
                float side = Random.value < 0.5f ? -1f : 1f;
                Splash(ref theirSpray[k], t.position + t.right * (side * v.halfWidth * 0.75f) - t.forward * (v.halfLength * 0.7f) + Vector3.up * 0.15f, way, v.speed, v.halfLength > 3f ? 1.1f : 0.6f, level);
            }
            else if (v.halfLength > 2.6f)                                    // lorries, buses and tractors smoke
                for (int n = Gfx.Due(ref theirSmoke[k], 3f); n > 0; n--)
                    smoke.Emit(Puff(t.position + t.right * (v.halfWidth * 0.7f) - t.forward * v.halfLength + Vector3.up * 0.5f, way * 0.2f + Gfx.WindNow * 0.5f + Vector3.up * 0.4f,
                                    Random.Range(0.8f, 1.5f), Random.Range(0.8f, 1.4f), new Color(0.22f, 0.22f, 0.23f, 0.13f)), 1);
        }
    }

    // ------------------------------------------------------------------ steel on concrete

    void Sparks(Vector3 at, Vector3 normal, Vector3 slide, int count)
    {
        if (sparks == null || GameSettings.Level(GameSettings.Effect.Particles) == 0) return;
        for (int k = 0; k < count; k++)
        {
            float hot = Random.value;
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = at + Random.insideUnitSphere * 0.08f, startSize = Random.Range(0.018f, 0.045f), startLifetime = Random.Range(0.25f, 0.8f),
                velocity = slide * Random.Range(0.25f, 0.7f) + normal * Random.Range(0.5f, 3f) + Random.insideUnitSphere * 2.2f + Vector3.up * Random.Range(0f, 2f),
                startColor = Color.Lerp(new Color(1f, 0.42f, 0.10f, 1f), new Color(1f, 0.86f, 0.52f, 1f), hot),
            }, 1);
        }
    }

    /// <summary>On the bus itself, for its collisions: where it touches, how fast it slides along.</summary>
    class Scrape : MonoBehaviour
    {
        public VehicleFx To;
        float next;

        void OnCollisionEnter(Collision c) => Touch(c, true);
        void OnCollisionStay(Collision c) => Touch(c, false);

        void Touch(Collision c, bool first)
        {
            if (To == null || c.contactCount == 0 || (!first && Time.time < next)) return;
            var hit = c.GetContact(0);
            if (hit.normal.y > 0.7f || c.collider is TerrainCollider) return;         // the ground
            var v = -c.relativeVelocity; var along = Vector3.ProjectOnPlane(v, hit.normal);
            float into = Mathf.Abs(Vector3.Dot(v, hit.normal)), slide = along.magnitude;
            if (first ? into < 2.5f && slide < 4f : slide < 4f) return;
            next = Time.time + 0.05f;
            To.Sparks(hit.point, hit.normal, along, first ? Mathf.Min(24, 5 + (int)(into * 2.5f)) : Mathf.Min(6, 1 + (int)(slide * 0.35f)));
        }
    }

    /// <summary>Black rubber left on the road by sliding tyres: one mesh, the oldest pieces used again.</summary>
    class SkidMarks
    {
        const int Pieces = 192;
        readonly Mesh mesh;
        readonly Material mat;
        readonly Vector3[] v = new Vector3[Pieces * 4];
        readonly Color32[] c = new Color32[Pieces * 4];
        readonly Vector3[] last, left, right;
        readonly bool[] on;
        int next;
        bool changed, any;
        Vector3 anchor;

        public SkidMarks(Material m, int wheels)
        {
            mat = m;
            last = new Vector3[wheels]; left = new Vector3[wheels]; right = new Vector3[wheels]; on = new bool[wheels];
            var uv = new Vector2[Pieces * 4]; var t = new int[Pieces * 6];
            for (int i = 0; i < Pieces; i++)
            {
                uv[i * 4] = new Vector2(0f, 0f); uv[i * 4 + 1] = new Vector2(1f, 0f); uv[i * 4 + 2] = new Vector2(1f, 1f); uv[i * 4 + 3] = new Vector2(0f, 1f);
                t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 2; t[i * 6 + 2] = i * 4 + 1; t[i * 6 + 3] = i * 4; t[i * 6 + 4] = i * 4 + 3; t[i * 6 + 5] = i * 4 + 2;
            }
            mesh = new Mesh { name = "SkidMarks" };
            mesh.MarkDynamic();
            mesh.vertices = v; mesh.colors32 = c; mesh.uv = uv; mesh.triangles = t;
        }

        public void Destroy() { if (mesh != null) Object.Destroy(mesh); }
        public void Lift(int wheel) { if (wheel < on.Length) on[wheel] = false; }

        public void Add(int wheel, Vector3 at, Vector3 normal, Vector3 velocity, float width, float dark)
        {
            if (wheel >= on.Length) return;
            if (!any) { anchor = at; any = true; }
            var side = Vector3.Cross(normal, velocity).normalized * (width * 0.5f);
            Vector3 p = at + normal * 0.012f - anchor, l = p - side, r = p + side;
            if (!on[wheel]) { on[wheel] = true; last[wheel] = p; left[wheel] = l; right[wheel] = r; return; }
            if ((p - last[wheel]).sqrMagnitude < 0.09f) return;               // a piece every 30 cm
            int k = next * 4; next = (next + 1) % Pieces;
            v[k] = left[wheel]; v[k + 1] = right[wheel]; v[k + 2] = r; v[k + 3] = l;
            var ink = new Color32(255, 255, 255, (byte)(150 * Mathf.Clamp01(0.35f + dark * 0.65f)));
            c[k] = c[k + 1] = c[k + 2] = c[k + 3] = ink;
            last[wheel] = p; left[wheel] = l; right[wheel] = r;
            changed = true;
        }

        public void Draw(Camera eye)
        {
            if (!any || eye == null) return;
            if (changed) { changed = false; mesh.vertices = v; mesh.colors32 = c; mesh.RecalculateBounds(); }
            Graphics.RenderMesh(new RenderParams(mat) { camera = eye, receiveShadows = false, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, worldBounds = new Bounds(anchor, Vector3.one * 2000f) }, mesh, 0, Matrix4x4.Translate(anchor));
        }
    }
}
