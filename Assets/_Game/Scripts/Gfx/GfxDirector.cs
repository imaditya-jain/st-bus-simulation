using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts the graphics effects into every scene as it loads (the saved route scenes need no rebuilding): the sky's light and
/// reflections, the wet road, mirrors in water, mist and god rays, plants in the wind, the picture's colours, depth of field, motion blur, dust and spray, and
/// the small things on the road. Which of them run, and how richly, is the player's: Settings > EFFECTS and the preset.
/// </summary>
public class GfxDirector : MonoBehaviour
{
    public static GfxDirector Instance { get; private set; }

    public WorldStreamer World { get; private set; }
    public RoadPath Road { get; private set; }
    public BusController Bus { get; private set; }
    public CameraRig Rig { get; private set; }
    /// <summary>The camera the player looks through.</summary>
    public Camera Eye { get; private set; }
    /// <summary>Metres along the road and to its right, where the player's camera is; Here is the road's point there.</summary>
    /// <summary>The bus as an object: the one driven, or the one on show in the garage.</summary>
    public Transform BusBody { get; private set; }
    public float S { get; private set; }
    public float Lateral { get; private set; }

    float slow;
    static readonly int FineId = Shader.PropertyToID("_STFine");

    /// <summary>How far off (m) paint, plaster, metal still show their grain (STBus/Object): beyond, it is smaller than a pixel.</summary>
    static void Fine(bool menu)
    {
        var p = GameSettings.Graphics;
        float reach = menu ? 60f : p == GameSettings.Preset.Low ? 14f : p == GameSettings.Preset.Medium ? 26f : p == GameSettings.Preset.High ? 45f : 100f;
        Shader.SetGlobalVector(FineId, new Vector4(reach, 0f, 0f, 0f));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }

    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        // (pressing Play in the editor gives the open scene a mode that is neither Single nor Additive)
        if (mode == LoadSceneMode.Additive || Instance != null) return;
        if (Camera.main == null) return;                                    // the boot screen
        new GameObject("Graphics").AddComponent<GfxDirector>();
    }

    void Awake()
    {
        Instance = this;
        GameSettings.EnsureLoaded();
        Find();
        Fine(World == null);
        foreach (var text in FindObjectsByType<TextMesh>(FindObjectsInactive.Include))
            if (text.font != null && text.TryGetComponent<MeshRenderer>(out var letters) && letters.sharedMaterial == text.font.material) letters.sharedMaterial = Gfx.Lettering(text.font.material);
        gameObject.AddComponent<HdriLighting>();
        gameObject.AddComponent<WetWorld>();
        gameObject.AddComponent<ColorGrade>();
        if (World == null)
        {
            // the menu and the garage: no route, so its own land; and of the effects those that need no road
            var stage = FindAnyObjectByType<MenuBackdrop>();
            if (stage == null || stage.bus == null) return;
            BusBody = stage.bus;
            gameObject.AddComponent<MenuGround>();
            gameObject.AddComponent<VolumetricFog>();
            gameObject.AddComponent<SunShafts>();
            gameObject.AddComponent<DepthOfFieldFx>();
            gameObject.AddComponent<FoliageFx>();
            gameObject.AddComponent<BusDetail>();
            return;
        }
        gameObject.AddComponent<PlanarReflection>();
        gameObject.AddComponent<VolumetricFog>();
        gameObject.AddComponent<SunShafts>();
        gameObject.AddComponent<MotionBlurFx>();
        gameObject.AddComponent<DepthOfFieldFx>();
        gameObject.AddComponent<FoliageFx>();
        gameObject.AddComponent<RoadDetail>();
        gameObject.AddComponent<GroundPatch>();
        gameObject.AddComponent<GrassField>();
        gameObject.AddComponent<AirFx>();
        if (Bus != null)
        {
            gameObject.AddComponent<VehicleFx>();
            gameObject.AddComponent<BusDetail>();
        }
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Find()
    {
        if (World == null) World = FindAnyObjectByType<WorldStreamer>();
        if (Road == null) Road = World != null && World.road != null ? World.road : FindAnyObjectByType<RoadPath>();
        if (Bus == null) Bus = FindAnyObjectByType<BusController>();
        if (Bus != null) BusBody = Bus.transform;
        if (Rig == null) Rig = FindAnyObjectByType<CameraRig>();
        if (Eye == null) Eye = Camera.main;
    }

    void Update()
    {
        if (Eye == null || !Eye.isActiveAndEnabled) Eye = Camera.main;
        slow -= Time.unscaledDeltaTime;
        if (slow > 0f || Eye == null) return;
        slow = 0.2f;
        Find();
        Fine(World == null);
        Locate();
    }

    /// <summary>Where along the road the camera is, now (it is looked up five times a second; after a jump that is too late).</summary>
    public void Locate()
    {
        if (Eye == null || Road == null || Road.points == null || Road.points.Length < 2) return;
        Road.Project(Eye.transform.position, out float s, out float lat);
        S = s; Lateral = lat;
    }

    /// <summary>The road's geometry is ready (the streamer builds it at the start of a trip).</summary>
    public bool Ready => World != null && World.Geo != null && World.Field != null;
}
