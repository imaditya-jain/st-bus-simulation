using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Automated test drive in Play mode (ROUTE = route id):  Unity -batchmode -projectPath . -executeMethod PlayTest.Run -logFile play.log
/// Look for "PLAYTEST:" lines. Opens the route scene, enters Play mode, AutoDriver drives and measures, then the editor exits.
/// </summary>
public static class PlayTest
{
    public static void Run()
    {
        string id = System.Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_amravati";
        var spec = RouteSpecs.ById(id);
        EditorSceneManager.OpenScene($"Assets/_Game/Scenes/{spec.sceneName}.unity");
        SessionConfig.RouteId = id; SessionConfig.BusId = "lalpari"; SessionConfig.TimeOfDay = 0; SessionConfig.Weather = 0;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode)
            {
                UnityEditorBridge.Quit = () => EditorApplication.Exit(0);
                new GameObject("AutoDriver").AddComponent<AutoDriver>();
            }
        };
        EditorApplication.delayCall += () => EditorApplication.EnterPlaymode();
    }
}
