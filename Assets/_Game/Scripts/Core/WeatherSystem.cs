using UnityEngine;

public enum WeatherKind { Clear = 0, Rain = 1, HeavyRain = 2 }

/// <summary>
/// Rain. The sky darkens (DayNight reads Intensity), fog closes in, the road turns wet and glossy, the bus has less grip,
/// traffic slows down, and there is the sound of rain and now and then thunder. Rain streaks follow the camera.
/// Chosen in the main menu; GameSession adds this component to the scene if it is not there yet.
/// </summary>
public class WeatherSystem : MonoBehaviour
{
    public static WeatherSystem Instance { get; private set; }
    /// <summary>0 = dry, 1 = heavy rain. Smoothly follows the chosen weather over about ten seconds.</summary>
    public static float Intensity => Instance != null ? Instance.intensity : 0f;

    public WeatherKind kind = WeatherKind.Clear;
    public Material streakMaterial;            // soft white streak (URP particles, unlit, additive / alpha)
    public Material splashMaterial;            // soft round splash

    public float gripAtFullRain = 0.78f;       // tyre grip factor in heavy rain
    public float speedAtFullRain = 0.82f;      // traffic speed factor in heavy rain

    float intensity, target;
    ParticleSystem rain, splash;
    ParticleSystem.EmissionModule emission, splashEmission;
    float thunderDelay = -1f;
    AudioSource rainAudio, thunderAudio;
    float thunderTimer;
    Transform cam;
    BusController bus;
    BusAudio busAudio;
    Material[] roadMats;
    Color[] roadBase;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        target = kind == WeatherKind.Clear ? 0f : kind == WeatherKind.Rain ? 0.55f : 1f;
        intensity = target;                    // the trip starts in its weather, no build-up
        cam = Camera.main != null ? Camera.main.transform : null;
        bus = FindAnyObjectByType<BusController>();
        if (bus != null) busAudio = bus.GetComponent<BusAudio>();

        // Road surfaces: private material copies, so the saved assets stay as they are
        var mats = new System.Collections.Generic.List<Material>();
        var bases = new System.Collections.Generic.List<Color>();
        foreach (var r in FindObjectsByType<MeshRenderer>())
        {
            var shared = r.sharedMaterials;
            for (int i = 0; i < shared.Length; i++)
                if (shared[i] != null && (shared[i].name == "Road_Asphalt" || shared[i].name == "Road_Shoulder"))
                {
                    var inst = r.materials[i];
                    mats.Add(inst);
                    bases.Add(inst.HasProperty("_BaseColor") ? inst.GetColor("_BaseColor") : Color.white);
                }
        }
        roadMats = mats.ToArray();
        roadBase = bases.ToArray();

        rainAudio = gameObject.AddComponent<AudioSource>();
        rainAudio.clip = SoundBank.Get("rain_loop"); rainAudio.loop = true; rainAudio.spatialBlend = 0f; rainAudio.volume = 0f;
        rainAudio.Play();
        thunderAudio = gameObject.AddComponent<AudioSource>();
        thunderAudio.spatialBlend = 0f;
        thunderTimer = Random.Range(25f, 60f);

        if (GameSettings.RainScale > 0f) BuildParticles();
    }

    void BuildParticles()
    {
        var go = new GameObject("RainStreaks");
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);        // a box emits along its forward axis: straight down
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop();
        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 0.7f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(24f, 30f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
        main.startColor = new Color(0.78f, 0.82f, 0.88f, 0.32f);
        main.maxParticles = Mathf.RoundToInt(3000f * GameSettings.RainScale);
        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(42f, 42f, 0.1f);
        emission = rain.emission;
        emission.rateOverTime = 0f;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 2.5f;
        renderer.velocityScale = 0.06f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (streakMaterial != null) renderer.sharedMaterial = streakMaterial;
        rain.Play();

        // splashes: little crowns of water jumping off the ground around the bus
        var sgo = new GameObject("RainSplashes");
        sgo.transform.SetParent(transform, false);
        sgo.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        splash = sgo.AddComponent<ParticleSystem>();
        splash.Stop();
        var sm = splash.main;
        sm.loop = true; sm.playOnAwake = false; sm.simulationSpace = ParticleSystemSimulationSpace.World;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
        sm.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        sm.startColor = new Color(0.85f, 0.88f, 0.92f, 0.45f);
        sm.gravityModifier = 1.2f;
        sm.maxParticles = Mathf.RoundToInt(1200f * GameSettings.RainScale);
        var ss = splash.shape;
        ss.shapeType = ParticleSystemShapeType.Box;
        ss.scale = new Vector3(30f, 30f, 0.01f);
        var sz = splash.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        var col = splash.colorOverLifetime; col.enabled = true;
        var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        splashEmission = splash.emission;
        splashEmission.rateOverTime = 0f;
        var sr = sgo.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Billboard;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sr.receiveShadows = false;
        if (splashMaterial != null) sr.sharedMaterial = splashMaterial; else if (streakMaterial != null) sr.sharedMaterial = streakMaterial;
        splash.Play();
    }

    void Update()
    {
        intensity = Mathf.MoveTowards(intensity, target, Time.deltaTime / 10f);
        if (cam == null && Camera.main != null) cam = Camera.main.transform;

        if (rain != null)
        {
            emission.rateOverTime = 3400f * GameSettings.RainScale * intensity * intensity;
            // the streaks fall around the camera, a little ahead in the direction it moves; wind leans them
            var vel = bus != null ? bus.GetComponent<Rigidbody>().linearVelocity : Vector3.zero;
            if (cam != null) rain.transform.position = cam.position + Vector3.up * 14f + cam.forward * 8f + vel * 0.35f;
            rain.transform.rotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 0f);
            var ground = bus != null ? bus.transform.position : (cam != null ? cam.position : Vector3.zero);
            if (splash != null)
            {
                splashEmission.rateOverTime = 1100f * GameSettings.RainScale * intensity;
                splash.transform.position = new Vector3(ground.x, ground.y + 0.05f, ground.z) + (cam != null ? new Vector3(cam.forward.x, 0f, cam.forward.z) * 10f : Vector3.zero);
            }
        }

        float cabin = busAudio != null ? Mathf.Lerp(1f, busAudio.cabinNoise, 0.7f) : 1f;
        rainAudio.volume = Mathf.Lerp(rainAudio.volume, 0.55f * intensity * cabin, 2f * Time.deltaTime);

        // Wet road: darker and glossier
        float wet = Mathf.SmoothStep(0f, 1f, intensity);
        for (int i = 0; i < roadMats.Length; i++)
        {
            var m = roadMats[i];
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Lerp(0.1f, 0.8f, wet));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.Lerp(roadBase[i], roadBase[i] * 0.6f, wet));
        }

        // Less grip for the bus
        if (bus != null) bus.gripScale = Mathf.Lerp(1f, gripAtFullRain, intensity);

        // Lightning now and then in heavy rain: the flash first, the thunder a few seconds later (as far as the storm is)
        if (intensity > 0.75f)
        {
            thunderTimer -= Time.deltaTime;
            if (thunderTimer <= 0f)
            {
                thunderTimer = Random.Range(20f, 60f);
                DayNight.Flash = Random.Range(0.6f, 1f);
                thunderDelay = Random.Range(0.8f, 4.5f);
            }
        }
        if (thunderDelay >= 0f && (thunderDelay -= Time.deltaTime) < 0f)
        {
            thunderAudio.pitch = Random.Range(0.85f, 1.1f);
            thunderAudio.PlayOneShot(SoundBank.Get("thunder"), 0.8f * cabin);
        }
    }

    /// <summary>Factor traffic applies to its cruising speed: 1 when dry.</summary>
    public static float TrafficSpeedFactor => Instance == null ? 1f : Mathf.Lerp(1f, Instance.speedAtFullRain, Instance.intensity);
}
