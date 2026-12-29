using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Play-mode checks:  ROUTE=nagpur_amravati [NIGHT=1] [PROBE=1] [MENU=1] Unity -batchmode -projectPath . -executeMethod PlayShotsRunner.Run
/// (no -nographics, no -quit). Pictures in Logs/shots/play_* (night_* with NIGHT=1); PROBE=1 runs the off-road ground check;
/// MENU=1 photographs the title, hub and settings screens instead (menu_*); GFX=all the graphics effects (GfxShots, gfx_*).
/// Entering Play mode reloads the script domain, which drops ordinary event hooks, so the request is kept in SessionState
/// and picked up again by the [InitializeOnLoad] constructor after the reload.
/// </summary>
[InitializeOnLoad]
public static class PlayShotsRunner
{
    const string Key = "STBus_PlayShots";

    static PlayShotsRunner()
    {
        EditorApplication.playModeStateChanged += OnState;
    }

    public static void Run()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_amravati";
        if (System.Environment.GetEnvironmentVariable("MENU") == "1")
        {
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/MainMenu.unity");
            SessionState.SetString(Key, "menu");
            EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
            return;
        }
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity");
        SessionState.SetString(Key, id);
        EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
    }

    static void OnState(PlayModeStateChange s)
    {
        string id = SessionState.GetString(Key, "");
        if (s != PlayModeStateChange.EnteredPlayMode || id == "") return;
        SessionState.EraseString(Key);
        UnityEditorBridge.Quit = () => EditorApplication.Exit(0);
        if (id == "menu") { new GameObject("MenuShots").AddComponent<MenuShots>(); return; }
        bool night = System.Environment.GetEnvironmentVariable("NIGHT") == "1";
        SessionConfig.RouteId = id; SessionConfig.BusId = System.Environment.GetEnvironmentVariable("BUS") ?? "lalpari"; SessionConfig.TimeOfDay = night ? 3 : System.Environment.GetEnvironmentVariable("KEYART") == "1" || System.Environment.GetEnvironmentVariable("TRAILER") == "1" ? 2 : 0; SessionConfig.Weather = 0;
        UnityEditorBridge.Quit = () => EditorApplication.Exit(0);
        // the title video (TRAILER=1): VP8 WebM, written frame by frame
        UnityEditor.Media.MediaEncoder enc = null;
        UnityEditorBridge.BeginVideo = (path, w, h, fps) =>
        {
            try
            {
                var va = new UnityEditor.Media.VideoTrackAttributes { frameRate = new UnityEditor.Media.MediaRational(fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = VideoBitrateMode.Medium };
                enc = new UnityEditor.Media.MediaEncoder(path, va);
                return true;
            }
            catch (System.Exception e) { Debug.Log("TRAILER: no video encoder: " + e.Message); return false; }
        };
        UnityEditorBridge.AddFrame = tex => enc?.AddFrame(tex);
        UnityEditorBridge.EndVideo = () => { enc?.Dispose(); enc = null; };
        if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GFX"))) { new GameObject("GfxShots").AddComponent<GfxShots>(); return; }
        if (System.Environment.GetEnvironmentVariable("PROBE") == "1") new GameObject("GroundProbe").AddComponent<GroundProbe>();
        else new GameObject("PlayShots").AddComponent<PlayShots>().prefix = (night ? "night_" : "play_") + id;
    }
}
