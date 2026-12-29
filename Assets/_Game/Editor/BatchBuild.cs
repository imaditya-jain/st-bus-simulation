using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Runs the whole setup without a window, for a fresh machine or a check:
///   Unity -batchmode -nographics -quit -projectPath . -executeMethod BatchBuild.RunAll -logFile build.log
/// URP asset, all routes, Boot and MainMenu scenes, then the route, bus and scene checks. Look for "BATCH" lines in the log.
/// </summary>
public static class BatchBuild
{
    public static void RunAll()
    {
        try
        {
            Step("URP asset", Day7Setup.ProjectSetup);
            Step("all routes", RouteBuilder.BuildAll);
            Step("Boot and MainMenu scenes", Day7Setup.BuildScenes);
            Step("route check", RouteBuilder.CheckRoutes);
            Step("bus, fare and save check", BusChecks.Run);
            Step("scene statistics", SceneStats.Run);
            Debug.Log("BATCH: finished");
        }
        catch (Exception e)
        {
            Debug.LogError("BATCH: failed: " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>
    /// Development APK for testing on a phone (debug-signed, FPS log on). Run with -buildTarget Android:
    ///   Unity -batchmode -nographics -quit -projectPath . -buildTarget Android -executeMethod BatchBuild.DevApk -logFile apk.log
    /// </summary>
    /// <summary>The release APK for the phone (no development build: no profiler or debug code in the frame):
    ///   Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod BatchBuild.ReleaseApk  -> Builds/STBusSim.apk</summary>
    public static void ReleaseApk() => Apk(false);

    public static void DevApk() => Apk(true);

    /// <summary>A shader the game makes materials with at run time (Shader.Find), so the build keeps it.</summary>
    static void AlwaysInclude(string shaderName)
    {
        var sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogWarning("BATCH: no shader " + shaderName); return; }
        var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) return;
        list.InsertArrayElementAtIndex(list.arraySize);
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        Debug.Log("BATCH: always included " + shaderName);
    }

    static void Apk(bool development)
    {
        try
        {
            Day7Setup.WriteCredits();                       // the in-game credits screen reads CREDITS.md as it is now
            AssetDatabase.Refresh();
            Day1Setup.AndroidSettings();
            AlwaysInclude("Universal Render Pipeline/Unlit");     // made at run time (the cockpit's mirror glass), no material uses it
            // straight into the game's own title (the Strada-style key art screen), no engine splash first
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            EditorUserBuildSettings.buildAppBundle = false;
            System.IO.Directory.CreateDirectory("Builds");
            var scenes = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(
                System.Linq.Enumerable.Where(EditorBuildSettings.scenes, sc => sc.enabled), sc => sc.path));
            Debug.Log("BATCH: building " + (development ? "a development" : "a release") + " APK with " + scenes.Length + " scenes");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                target = BuildTarget.Android,
                locationPathName = development ? "Builds/STBusSim_dev.apk" : "Builds/STBusSim.apk",
                options = development ? BuildOptions.Development : BuildOptions.None,
            });
            Debug.Log("BATCH: APK result " + report.summary.result + ", " + report.summary.totalErrors + " error(s), " + (report.summary.totalSize / 1048576f).ToString("0.0") + " MB");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }
        catch (Exception e)
        {
            Debug.LogError("BATCH: APK failed: " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>One route (environment variable ROUTE = route id), for testing: URP asset, the route, the menu scenes.</summary>
    public static void RunOne()
    {
        try
        {
            string id = Environment.GetEnvironmentVariable("ROUTE") ?? "nagpur_amravati";
            Step("URP asset", Day7Setup.ProjectSetup);
            Step("route " + id, () => RouteBuilder.Build(RouteSpecs.ById(id)));
            Debug.Log("BATCH: finished");
        }
        catch (Exception e)
        {
            Debug.LogError("BATCH: failed: " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>Only the URP pipeline asset (menu 9).</summary>
    public static void Urp() => Step("URP asset", Day7Setup.ProjectSetup);

    /// <summary>The shared green terrain layer pointed at its texture (no rebuild):  -executeMethod BatchBuild.GreenLayer</summary>
    public static void GreenLayer() => Step("green layer", RoadBuilder.RefreshGreenLayer);

    /// <summary>Only the route check (no rebuild):  Unity -batchmode -quit -projectPath . -executeMethod BatchBuild.CheckOnly</summary>
    public static void CheckOnly() => Step("route check", RouteBuilder.CheckRoutes);

    /// <summary>Only the bus, fare and save check (with the bodies' wheels):  -executeMethod BatchBuild.BusCheckOnly</summary>
    public static void BusCheckOnly() => Step("bus, fare and save check", BusChecks.Run);

    static void Step(string name, Action action)
    {
        Debug.Log("BATCH: start " + name);
        action();
        Debug.Log("BATCH: done " + name);
    }
}
