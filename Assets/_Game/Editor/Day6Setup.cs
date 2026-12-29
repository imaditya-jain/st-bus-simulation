using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Day 6: adds highway traffic to the Day 5 scene and saves Day6_Traffic.unity.</summary>
public static class Day6Setup
{
    const string Day5Scene = "Assets/_Game/Scenes/Day5_Night.unity";
    const string Day6Scene = "Assets/_Game/Scenes/Day6_Traffic.unity";

    [MenuItem("ST Bus Sim/8. Build Day 6 (traffic)")]
    static void Build()
    {
        if (!File.Exists(Day5Scene)) { Debug.LogError("Build Day 5 first (menu 7)."); return; }
        var scene = EditorSceneManager.OpenScene(Day5Scene, OpenSceneMode.Single);

        if (!AddSystems()) return;

        EditorSceneManager.SaveScene(scene, Day6Scene);
        Day1Setup.AddSceneToBuild(Day6Scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Day 6 ready: " + Day6Scene + ". Drive the whole route in both daylight and night (TIME +1 h).");
    }

    /// <summary>Traffic pool and manager on the open scene.</summary>
    internal static bool AddSystems()
    {
        var bus = GameObject.Find("Bus_Lalpari_Placeholder");
        var road = Object.FindAnyObjectByType<RoadPath>();
        if (bus == null || road == null) { Debug.LogError("Day 5 scene is missing the bus or the road. Rebuild menus 4-7."); return false; }

        Directory.CreateDirectory("Assets/_Game/Resources/Traffic");

        var go = new GameObject("Traffic");               // must stay at the world origin
        var factory = go.AddComponent<TrafficFactory>();
        factory.baseMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Stand_White.mat");
        var manager = go.AddComponent<TrafficManager>();
        manager.bus = bus.GetComponent<BusController>();
        manager.road = road;
        manager.factory = factory;
        return true;
    }
}
