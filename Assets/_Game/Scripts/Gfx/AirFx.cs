using System;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Life in the air: insects round the street lamps and in the headlamps' beam (a cloud of them in the monsoon), dust that
/// glints against a low sun, leaves drifting down where trees stand over the road, smoke from the dhabas' tandoors and, at
/// dawn and dusk, from the villages' cooking fires. Placed by hand each frame into three small particle systems.
/// </summary>
[DefaultExecutionOrder(535)]
public class AirFx : MonoBehaviour
{
    GfxDirector director;
    BusLights headlamps;
    ParticleSystem motes, leaves, smoke;
    readonly Vector4[] lamps = new Vector4[4];
    readonly float[] lampOwed = new float[4], fireOwed = new float[4];
    readonly Vector3[] fires = new Vector3[4];
    int fireCount;
    float beamOwed, dustOwed, leafOwed, look, insects, shedding;
    Vector3 eyeWas;

    void Start()
    {
        director = GetComponent<GfxDirector>();
        if (director.Bus != null) headlamps = director.Bus.GetComponent<BusLights>();
        var mote = Gfx.Material("Mote"); var leaf = Gfx.Material("Leaves"); var puff = Gfx.Material("Smoke");
        if (mote != null)
        {
            motes = Gfx.Particles(transform, "Motes", mote, 320, 1f, 0f, 0f, false);
            var n = motes.noise; n.enabled = true; n.strength = 0.9f; n.frequency = 0.7f; n.scrollSpeed = 0.6f; n.quality = ParticleSystemNoiseQuality.Low;
        }
        if (leaf != null)
        {
            leaves = Gfx.Particles(transform, "FallingLeaves", leaf, 48, 1f);
            var n = leaves.noise; n.enabled = true; n.strength = 0.55f; n.frequency = 0.35f; n.scrollSpeed = 0.3f; n.quality = ParticleSystemNoiseQuality.Low;
            var f = leaves.colorOverLifetime; f.enabled = false;
            var r = leaves.rotationOverLifetime; r.enabled = true; r.separateAxes = true; r.x = 1.4f; r.y = 0.7f; r.z = 1.1f;
            var pr = leaves.GetComponent<ParticleSystemRenderer>(); pr.alignment = ParticleSystemRenderSpace.World; pr.maxParticleSize = 0.03f;      // one blown past the lens stays small
            var m = leaves.main; m.startRotation3D = true;
        }
        if (puff != null) smoke = Gfx.Particles(transform, "ChimneySmoke", puff, 170, 0.16f, -0.012f, 0.25f);
        int month = DateTime.Now.Month;
        insects = month >= 6 && month <= 10 ? 2.2f : month == 12 || month == 1 ? 0.6f : 1f;        // the rains bring them out
        shedding = month >= 11 || month <= 4 ? 1.6f : 0.6f;                                         // teak and the dry forest drop their leaves in winter
        if (director.Eye != null) eyeWas = director.Eye.transform.position;
    }

    void Update()
    {
        int level = GameSettings.Level(GameSettings.Effect.Particles);
        if (level == 0 || !director.Ready || director.Eye == null || Time.deltaTime <= 0f) return;
        var eye = director.Eye.transform;
        float speed = (eye.position - eyeWas).magnitude / Time.deltaTime;
        eyeWas = eye.position;
        if (speed > 120f) return;                                           // the camera was moved
        float much = level > 1 ? 1.7f : 1f, dry = 1f - Mathf.Clamp01(WeatherSystem.Intensity * 3f);
        if (motes != null && dry > 0.05f)
        {
            if (DayNight.LampsOn) Insects(much * dry * insects);
            else if (speed < 7f) Dust(eye, much * dry);
        }
        if (leaves != null && DayNight.Shade < 0.3f) Falling(eye, much);
        if (smoke != null) Fires(eye.position, much);
    }

    static ParticleSystem.EmitParams Bit(Vector3 at, Vector3 v, float size, float life, Color c) => new ParticleSystem.EmitParams { position = at, velocity = v, startSize = size, startLifetime = life, startColor = c };

    void Insects(float much)
    {
        int n = StreetLightPool.Near(lamps, 12f, 42f);
        for (int k = 0; k < n; k++)
            for (int i = Gfx.Due(ref lampOwed[k], 9f * much * lamps[k].w); i > 0; i--)
                motes.Emit(Bit((Vector3)lamps[k] + Vector3.down * 0.25f + Random.insideUnitSphere * 0.75f, Random.insideUnitSphere * 0.9f, Random.Range(0.022f, 0.045f), Random.Range(0.9f, 2.2f), new Color(1f, 0.90f, 0.68f, 0.75f)), 1);
        if (headlamps == null || director.World.spec.InCity(director.S) || !headlamps.Beam(out var at, out var dir, out _, out _)) return;
        float speed = director.Bus.SpeedKmh / 3.6f;
        for (int i = Gfx.Due(ref beamOwed, (7f + speed * 0.8f) * much); i > 0; i--)
        {
            float r = Random.Range(4f, 15f + speed);
            motes.Emit(Bit(at + dir * r + Random.insideUnitSphere * (r * 0.24f) + Vector3.up * (r * 0.09f), Random.insideUnitSphere * 0.7f, Random.Range(0.018f, 0.036f), Random.Range(0.5f, 1.3f), new Color(1f, 0.97f, 0.88f, 0.55f)), 1);
        }
    }

    void Dust(Transform eye, float much)
    {
        // seen only with a low sun in front, the light coming through it
        float el = DayNight.SunElevation, low = Mathf.InverseLerp(0.5f, 4f, el) * Mathf.InverseLerp(30f, 14f, el);
        var sun = RenderSettings.sun;
        if (low <= 0f || sun == null) return;
        float into = Mathf.Clamp01(Vector3.Dot(eye.forward, -sun.transform.forward) * 1.4f - 0.1f);
        for (int i = Gfx.Due(ref dustOwed, 15f * much * low * into); i > 0; i--)
        {
            float r = Random.Range(1.6f, 8f);
            var p = eye.position + eye.forward * r + eye.right * (Random.Range(-0.6f, 0.6f) * r) + eye.up * (Random.Range(-0.35f, 0.35f) * r);
            motes.Emit(Bit(p, Gfx.WindNow * 0.25f + Random.insideUnitSphere * 0.08f, 0.0022f * r + Random.Range(0.004f, 0.009f), Random.Range(2.5f, 5f), new Color(1f, 0.84f, 0.58f, 0.20f + 0.25f * into)), 1);
        }
    }

    void Falling(Transform eye, float much)
    {
        var spec = director.World.spec; float s = director.S;
        if (spec.InCity(s)) return;
        int l = spec.Zone(s, -1), r = spec.Zone(s, 1);
        float trees = l == 2 || r == 2 ? 1f : l == 3 || r == 3 ? 0.35f : 0f;
        if (trees <= 0f) return;
        var f = eye.forward; f.y = 0f; f.Normalize();
        for (int i = Gfx.Due(ref leafOwed, 1.5f * much * trees * shedding); i > 0; i--)
        {
            var p = eye.position + f * Random.Range(11f, 34f) + Vector3.Cross(Vector3.up, f) * Random.Range(-12f, 12f) + Vector3.up * Random.Range(1.5f, 6f);
            var e = Bit(p, Vector3.down * Random.Range(0.6f, 1.2f) + Gfx.WindNow * 0.7f, Random.Range(0.07f, 0.14f), Random.Range(5f, 8f), Color.white * Random.Range(0.75f, 1f));
            e.startColor = new Color32(235, 235, 235, 255); e.rotation3D = new Vector3(Random.value, Random.value, Random.value) * 360f;
            leaves.Emit(e, 1);
        }
    }

    // ------------------------------------------------------------------ dhabas and villages

    void Fires(Vector3 eye, float much)
    {
        look -= Time.deltaTime;
        if (look <= 0f) { look = 2f; Find(eye); }
        for (int k = 0; k < fireCount; k++)
            for (int i = Gfx.Due(ref fireOwed[k], 3.4f * much); i > 0; i--)
                smoke.Emit(Bit(fires[k] + Random.insideUnitSphere * 0.12f, Gfx.WindNow * Random.Range(0.35f, 0.6f) + new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(0.8f, 1.3f), Random.Range(-0.12f, 0.12f)),
                               Random.Range(2.6f, 4.2f), Random.Range(5f, 8.5f), new Color(0.72f, 0.74f, 0.80f, 0.17f)), 1);
    }

    void Find(Vector3 eye)
    {
        fireCount = 0;
        if (WeatherSystem.Intensity > 0.6f) return;
        var ws = director.World; var g = ws.Geo; var spec = ws.spec;
        foreach (float s in spec.dhabas)
        {
            if (fireCount >= 2 || Mathf.Abs(s - director.S) > 240f) continue;
            // the back corner of the kitchen (CorridorBuilder.Dhabas puts the hut 9 m off the paving)
            int i = g.Index(s);
            var p = g.Pt(i, -g.outer[i] - 9f, 0f);
            p.y = ws.Field.Height(p.x, p.z, i, g.outer[i] + 9f, -g.outer[i] - 9f);
            fires[fireCount++] = p + g.Rot(i) * new Vector3(-4.3f, 3.5f, -3.2f);
        }
        float hour = GameClock.CurrentHour;
        if (!(hour > 5.5f && hour < 8.5f || hour > 17.5f && hour < 20.5f)) return;
        foreach (var v in spec.villages)
        {
            if (fireCount >= fires.Length || Mathf.Abs(v.s - director.S) > 320f) continue;
            var c = VillageBuilder.Centre(ws, v, out _);
            for (int k = 0; k < 2 && fireCount < fires.Length; k++)
            {
                float a = TerrainField.Hash(v.s, k * 3.1f) * 6.283f, d = 6f + 14f * TerrainField.Hash(v.s * 1.7f, k + 0.5f);
                var p = c + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                ws.Field.Refine(p.x, p.z, g.Index(v.s), out int i, out float dist, out float lat);
                p.y = ws.Field.Height(p.x, p.z, i, dist, lat) + 3.4f;
                fires[fireCount++] = p;
            }
        }
    }
}
