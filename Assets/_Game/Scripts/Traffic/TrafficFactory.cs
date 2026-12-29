using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the traffic vehicles. For each type it first looks for a real model in Resources/Traffic/&lt;type&gt;
/// (car, truck, auto, bike, tractor; pivot at the ground in the middle, nose along +z, 1 unit = 1 m);
/// otherwise it builds a simple low-poly stand-in. Stand-ins use one mesh per type and a few shared
/// materials, so 20+ vehicles stay cheap on a phone. Every vehicle has its people (Occupants: the driver or rider,
/// passengers, a pillion; a new random set each time it comes back on the road), see-through tinted glass where it has
/// windows, and its own engine sound (a real recording of that kind of vehicle, 3D, pitched by its speed).
/// </summary>
public class TrafficFactory : MonoBehaviour
{
    public Material baseMaterial;       // any lit material; copies are tinted

    public class TypeInfo
    {
        public string name;
        public int hornKind;
        public float minKmh, maxKmh;
        public float lateralJitter;
        public Mesh[] meshes;                              // shaped models (VehicleKit), one picked per vehicle
        public Material[] variants;                        // one material per colour variant (palette texture)
        public GameObject prefab;                          // optional real model (Resources/Traffic/<type>)
        public GameObject[] models = new GameObject[0];    // imported models (Resources/Traffic/<type>/*), mixed with the built-in ones
        public float modelShare;                           // share of this type's vehicles that use an imported model
        public EngineSound engine;
    }

    /// <summary>A type's engine: the recording, how far it carries, its level and its pitch from standing to its top speed.</summary>
    public struct EngineSound { public string clip; public float range, volume, pitchLow, pitchHigh, topKmh; }

    public readonly Dictionary<string, TypeInfo> types = new Dictionary<string, TypeInfo>();
    readonly List<Material> allVariants = new List<Material>();
    Texture2D emissionMap;
    Material glass;
    bool initialised;
    static AnimationCurve rolloff;

    static Color C(float r, float g, float b) => new Color(r, g, b);

    /// <summary>The shared tinted glass (Resources/Materials/VehicleGlass: a transparent URP material that ships with the game).</summary>
    static readonly Dictionary<Material, Material> solid = new Dictionary<Material, Material>();

    /// <summary>
    /// An imported model made whole: every body material drawn on both sides (copies, shared by all vehicles of the kind -
    /// single-sided panels, a cargo box's back, a coach's rear, wheel discs, had vanished when seen from behind: "hollow"),
    /// the glass darker and less see-through (the models have no interiors to show through it).
    /// </summary>
    public static void Solidify(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || m.name.StartsWith("Lamp_") || m.name.StartsWith("Passenger")) continue;
                if (!solid.TryGetValue(m, out var fixedMat))
                {
                    fixedMat = new Material(m) { name = m.name + "_solid" };
                    string n = m.name.ToLowerInvariant();
                    bool glass = n.Contains("glass") || n.Contains("window") || n.Contains("windshield") || n.Contains("windscreen") || n.Contains("glas")
                                 || m.renderQueue >= 2900 || (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f);
                    if (glass)
                    {
                        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.black;
                        fixedMat.SetColor("_BaseColor", new Color(Mathf.Min(c.r, 0.16f), Mathf.Min(c.g, 0.19f), Mathf.Min(c.b, 0.22f), Mathf.Max(c.a, 0.82f)));
                        if (fixedMat.HasProperty("_Smoothness")) fixedMat.SetFloat("_Smoothness", 0.92f);
                    }
                    if (fixedMat.HasProperty("_Cull")) fixedMat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
                    fixedMat.doubleSidedGI = true;
                    solid[m] = fixedMat;
                }
                mats[i] = fixedMat; changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    public static Material Glass()
    {
        var g = Resources.Load<Material>("Materials/VehicleGlass");
        return g;
    }

    /// <summary>Loudness over distance (0 = at the source, 1 = maxDistance): about 1/distance, then silent at the far end so dozens of far vehicles never add up.</summary>
    public static AnimationCurve Rolloff()
    {
        if (rolloff != null) return rolloff;
        rolloff = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.06f, 1f), new Keyframe(0.12f, 0.5f), new Keyframe(0.25f, 0.24f),
                                     new Keyframe(0.45f, 0.11f), new Keyframe(0.7f, 0.04f), new Keyframe(1f, 0f));
        for (int i = 0; i < rolloff.length; i++) rolloff.SmoothTangents(i, 0f);
        return rolloff;
    }

    public void Init()
    {
        if (initialised) return;
        initialised = true;
        emissionMap = VehicleKit.EmissionPalette();
        glass = Glass();
        // colours seen on Maharashtra roads: white, silver, grey, red, blue, black, beige cars; orange, blue, green, red trucks
        Define("car", 0, 55, 85, 0.25f, new[] { VehicleKit.Car(0), VehicleKit.Car(1), VehicleKit.Car(2) },
               new[] { C(0.93f, 0.93f, 0.92f), C(0.70f, 0.71f, 0.73f), C(0.35f, 0.36f, 0.38f), C(0.62f, 0.08f, 0.07f), C(0.12f, 0.22f, 0.48f), C(0.06f, 0.06f, 0.07f), C(0.80f, 0.74f, 0.62f), C(0.93f, 0.93f, 0.92f) },
               new[] { C(0.15f, 0.15f, 0.16f) }, new[] { C(0.4f, 0.3f, 0.2f) });
        Define("truck", 1, 38, 58, 0.15f, new[] { VehicleKit.Truck(false), VehicleKit.Truck(true) },
               new[] { C(0.92f, 0.45f, 0.08f), C(0.14f, 0.32f, 0.62f), C(0.12f, 0.48f, 0.24f), C(0.72f, 0.10f, 0.08f), C(0.95f, 0.78f, 0.12f) },
               new[] { C(0.18f, 0.45f, 0.75f), C(0.85f, 0.12f, 0.10f), C(0.95f, 0.70f, 0.10f), C(0.20f, 0.55f, 0.25f) },
               new[] { C(0.62f, 0.42f, 0.22f), C(0.85f, 0.55f, 0.15f), C(0.25f, 0.45f, 0.70f), C(0.72f, 0.25f, 0.12f) });
        Define("auto", 2, 30, 42, 0.35f, new[] { VehicleKit.Auto() },
               new[] { C(0.95f, 0.78f, 0.10f), C(0.15f, 0.50f, 0.25f), C(0.10f, 0.10f, 0.10f) },
               new[] { C(0.06f, 0.06f, 0.06f), C(0.95f, 0.78f, 0.1f) }, new[] { C(0.2f, 0.2f, 0.2f) });
        Define("bike", 2, 40, 58, 0.45f, new[] { VehicleKit.Bike() },
               new[] { C(0.08f, 0.08f, 0.09f), C(0.70f, 0.12f, 0.10f), C(0.15f, 0.25f, 0.55f), C(0.65f, 0.67f, 0.70f) },
               new[] { C(0.80f, 0.80f, 0.78f), C(0.20f, 0.30f, 0.60f), C(0.75f, 0.30f, 0.20f), C(0.25f, 0.55f, 0.30f), C(0.85f, 0.75f, 0.30f) }, new[] { C(0.2f, 0.2f, 0.2f) });
        Define("tractor", 1, 15, 24, 0.2f, new[] { VehicleKit.Tractor() },
               new[] { C(0.75f, 0.12f, 0.08f), C(0.20f, 0.45f, 0.75f), C(0.92f, 0.45f, 0.08f) },
               new[] { C(0.15f, 0.30f, 0.60f), C(0.15f, 0.50f, 0.25f), C(0.55f, 0.40f, 0.25f) },
               new[] { C(0.40f, 0.62f, 0.22f), C(0.92f, 0.90f, 0.85f), C(0.70f, 0.60f, 0.35f) });            // cane, cotton, fodder
        // buses: the ordinary bus, the AC coach (Shivneri / Shivshahi / private Volvo-style) and the AC sleeper
        Define("bus", 1, 50, 75, 0.15f, new[] { VehicleKit.Bus(), VehicleKit.Coach(), VehicleKit.Sleeper() },
               new[] { C(0.72f, 0.10f, 0.08f), C(0.93f, 0.94f, 0.95f), C(0.16f, 0.33f, 0.66f), C(0.95f, 0.65f, 0.10f), C(0.88f, 0.89f, 0.92f), C(0.45f, 0.08f, 0.32f) },
               new[] { C(0.95f, 0.75f, 0.10f), C(0.15f, 0.30f, 0.62f), C(0.92f, 0.92f, 0.92f), C(0.85f, 0.15f, 0.10f), C(0.55f, 0.6f, 0.68f), C(0.95f, 0.72f, 0.2f) }, new[] { C(0.3f, 0.3f, 0.3f) });
        // engines: real recordings (tools/make_sounds.py), heard from the roadside
        types["car"].engine = new EngineSound { clip = "traffic_car", range = 45f, volume = 0.2f, pitchLow = 0.85f, pitchHigh = 1.55f, topKmh = 90f };
        types["truck"].engine = new EngineSound { clip = "traffic_truck", range = 75f, volume = 0.34f, pitchLow = 0.8f, pitchHigh = 1.3f, topKmh = 60f };
        types["auto"].engine = new EngineSound { clip = "traffic_auto", range = 50f, volume = 0.28f, pitchLow = 0.9f, pitchHigh = 1.45f, topKmh = 45f };
        types["bike"].engine = new EngineSound { clip = "traffic_bike", range = 50f, volume = 0.22f, pitchLow = 1.0f, pitchHigh = 1.9f, topKmh = 60f };
        types["tractor"].engine = new EngineSound { clip = "traffic_tractor", range = 60f, volume = 0.32f, pitchLow = 0.85f, pitchHigh = 1.15f, topKmh = 25f };
        types["bus"].engine = new EngineSound { clip = "traffic_bus", range = 75f, volume = 0.34f, pitchLow = 0.8f, pitchHigh = 1.35f, topKmh = 75f };
    }

    // ------------------------------------------------------------------ night lamps

    public void SetNight(bool night)
    {
        foreach (var m in allVariants) m.SetColor("_EmissionColor", night ? Color.white * 2f : Color.black);
        VehicleLamps.SetNight(night);              // every vehicle's head, tail and brake lamps and its beam on the road
    }

    // ------------------------------------------------------------------ creation

    public TrafficVehicle Create(string typeName)
    {
        var t = types[typeName];
        GameObject go;
        float halfLen, halfWid;
        string seats;
        var model = t.prefab != null ? t.prefab
                  : t.models.Length > 0 && UnityEngine.Random.value < t.modelShare ? t.models[UnityEngine.Random.Range(0, t.models.Length)] : null;
        if (model != null)
        {
            go = Instantiate(model);
            Solidify(go);                                        // no see-through panels, darker glass
            seats = model.name;                                  // imported model: its own seat layout (Occupants)
            var b = BoundsOf(go);
            halfLen = b.extents.z; halfWid = b.extents.x;
            var col = go.GetComponentInChildren<Collider>();
            if (col == null)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(b.center);
                box.size = b.size;
            }
        }
        else
        {
            var mesh = t.meshes[UnityEngine.Random.Range(0, t.meshes.Length)];
            seats = mesh.name;
            go = new GameObject();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = Materials(mesh, t.variants[UnityEngine.Random.Range(0, t.variants.Length)]);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;
            halfLen = mesh.bounds.extents.z; halfWid = mesh.bounds.extents.x;
        }
        go.name = "Traffic_" + typeName;

        var v = go.GetComponent<TrafficVehicle>();
        if (v == null) v = go.AddComponent<TrafficVehicle>();
        v.typeName = typeName;
        v.halfLength = halfLen;
        v.halfWidth = halfWid;
        v.hornKind = t.hornKind;
        v.seed = UnityEngine.Random.Range(0, int.MaxValue);
        v.seats = seats;
        v.people = Occupants.Fill(go, seats, baseMaterial);
        // far traffic is not drawn: the vehicle, its occupants and lamps culled under 0.4 % of the screen's height (a car
        // at ~180 m, a bus at ~380 m with Medium's LOD bias): an imported model is ~23 000 triangles
        if (go.GetComponent<LODGroup>() == null)
        {
            var lg = go.AddComponent<LODGroup>();
            // (renderers already in a LOD group of their own - the people inside - are left to it: one renderer in two
            // groups had logged a warning at every spawn)
            var own = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var g = r.GetComponentInParent<LODGroup>();
                if (g == null || g == lg) own.Add(r);
            }
            lg.SetLODs(new[] { new LOD(0.004f, own.ToArray()) });
            lg.fadeMode = LODFadeMode.CrossFade; lg.animateCrossFading = true;      // fades out of sight, no pop
            lg.RecalculateBounds();
        }

        // its lamps (after the LOD group: a far vehicle's lamps stay lit at night when its body is culled)
        VehicleLamps.Add(go, typeName);

        v.horn = go.AddComponent<AudioSource>();
        v.horn.spatialBlend = 1f;
        v.horn.rolloffMode = AudioRolloffMode.Custom;                     // the same falloff as the engines, silent at 110 m
        v.horn.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff());
        v.horn.maxDistance = 110f;
        v.horn.priority = 160;
        v.horn.playOnAwake = false;

        // its engine, heard from the roadside: 3D, a gentle Doppler as it passes, quieter than the player's own bus
        var e = t.engine;
        if (!string.IsNullOrEmpty(e.clip))
        {
            v.engine = go.AddComponent<AudioSource>();
            v.engine.clip = SoundBank.Get(e.clip);
            v.engine.loop = true; v.engine.playOnAwake = false;
            v.engine.spatialBlend = 1f; v.engine.dopplerLevel = 0.6f; v.engine.spread = 30f;
            v.engine.rolloffMode = AudioRolloffMode.Custom;
            v.engine.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff());
            v.engine.maxDistance = e.range;
            v.engine.priority = 170;
            v.engine.volume = 0f;
            v.sound = e;
        }
        return v;
    }

    /// <summary>The body material, plus the shared see-through glass when the mesh has a glass submesh.</summary>
    Material[] Materials(Mesh mesh, Material body) => VehicleKit.HasGlass(mesh) && glass != null ? new[] { body, glass } : new[] { body };

    public void Randomise(TrafficVehicle v)
    {
        var t = types[v.typeName];
        v.cruiseKmh = UnityEngine.Random.Range(t.minKmh, t.maxKmh);
        v.cruise = v.cruiseKmh / 3.6f;
        var mr = v.GetComponent<MeshRenderer>();
        if (mr != null && t.prefab == null)
        {
            var mf = v.GetComponent<MeshFilter>();
            // another shape of the same type (hatchback, sedan, SUV; open or covered truck)
            if (mf != null && t.meshes.Length > 1)
            {
                var mesh = t.meshes[UnityEngine.Random.Range(0, t.meshes.Length)];
                mf.sharedMesh = mesh;
                var box = v.GetComponent<BoxCollider>();
                if (box != null) { box.center = mesh.bounds.center; box.size = mesh.bounds.size; }
                v.halfLength = mesh.bounds.extents.z; v.halfWidth = mesh.bounds.extents.x;
                v.seats = mesh.name;
            }
            mr.sharedMaterials = Materials(mf != null ? mf.sharedMesh : null, t.variants[UnityEngine.Random.Range(0, t.variants.Length)]);
        }
        // new people every time it comes back on the road
        v.people = Occupants.Fill(v.gameObject, v.seats, baseMaterial);
        // the lamps placed for its (perhaps new) shape
        var lamps = v.GetComponent<VehicleLamps>();
        if (lamps != null) lamps.Refit();
    }

    public float LateralJitter(string typeName) => types[typeName].lateralJitter;

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, new Vector3(1.8f, 1.5f, 4f));
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // ------------------------------------------------------------------ materials

    Material Mk(Color c, float smooth)
    {
        var m = baseMaterial != null ? new Material(baseMaterial) : new Material(Gfx.LitShader);
        SetBase(m, c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        return Gfx.Made(m, "paint", 1f, 1f, 0.5f);
    }

    /// <summary>An 8x1 texture, one flat colour per cell, no blending between cells.</summary>
    static Texture2D MakePalette(Color[] cells)
    {
        var tex = new Texture2D(ProcMesh.PaletteCells, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int i = 0; i < ProcMesh.PaletteCells; i++) tex.SetPixel(i, 0, i < cells.Length ? cells[i] : Color.black);
        tex.Apply(false, true);
        return tex;
    }

    static void SetBase(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    static Color[] Colors(params float[] rgb)
    {
        var list = new List<Color>();
        for (int i = 0; i + 2 < rgb.Length; i += 3) list.Add(new Color(rgb[i], rgb[i + 1], rgb[i + 2]));
        return list.ToArray();
    }

    static Color[] Accent(params float[] rgb) => Colors(rgb);

    void Define(string name, int horn, float minKmh, float maxKmh, float jitter, Mesh[] meshes, Color[] bodies, Color[] accents, Color[] cargos)
    {
        var info = new TypeInfo { name = name, hornKind = horn, minKmh = minKmh, maxKmh = maxKmh, lateralJitter = jitter, meshes = meshes };
        info.prefab = Resources.Load<GameObject>("Traffic/" + name);
        info.models = Resources.LoadAll<GameObject>("Traffic/" + name);
        info.modelShare = info.models.Length == 0 ? 0f : name == "auto" ? 0.7f : name == "bus" ? 0.6f : name == "truck" ? 0.5f : 0.3f;
        var variants = new List<Material>();
        for (int i = 0; i < bodies.Length; i++)
        {
            var palette = VehicleKit.Palette(bodies[i], accents[i % accents.Length], cargos[i % cargos.Length]);
            var m = Mk(Color.white, name == "car" ? 0.62f : 0.4f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", name == "car" ? 0.35f : 0.1f);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", palette);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", palette);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", emissionMap);
            m.SetColor("_EmissionColor", Color.black);
            m.enableInstancing = true;
            variants.Add(m);
            allVariants.Add(m);
        }
        info.variants = variants.ToArray();
        types[name] = info;
    }

    /// <summary>A parked copy of a type (dhabas, the tow service), without traffic behaviour (and nobody in it: TowService seats its crew).</summary>
    public static GameObject Model(string kind, Color body, Color accent, Color cargo)
    {
        Mesh mesh = kind == "tow" ? VehicleKit.TowTruck() : kind == "truck" ? VehicleKit.Truck(UnityEngine.Random.value < 0.5f) : kind == "bus" ? VehicleKit.Bus()
                  : kind == "suv" ? VehicleKit.Car(2) : VehicleKit.Car(UnityEngine.Random.Range(0, 3));
        var go = new GameObject("Vehicle_" + kind);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var m = new Material(Gfx.LitShader);
        m.SetTexture("_BaseMap", VehicleKit.Palette(body, accent, cargo));
        m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", VehicleKit.EmissionPalette()); m.SetColor("_EmissionColor", Color.black);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
        Gfx.Made(m, "paint", 1f, 1f, 0.5f);
        var g = Glass();
        mr.sharedMaterials = VehicleKit.HasGlass(mesh) && g != null ? new[] { m, g } : new[] { m };
        var box = go.AddComponent<BoxCollider>(); box.center = mesh.bounds.center; box.size = mesh.bounds.size;
        return go;
    }

}
