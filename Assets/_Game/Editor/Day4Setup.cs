using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Day 4 menus:
///   6.  Build Day 4 (passengers + tickets)   - adds the passenger systems to the Day 3 scene
///   6b. Prepare Mixamo Passengers            - turns downloaded Mixamo FBX files into passenger prefabs
///   Test Fares                               - checks the fare formula against the plan's numbers
/// </summary>
public static class Day4Setup
{
    const string Day3Scene = "Assets/_Game/Scenes/Day3_Stands.unity";
    const string Day4Scene = "Assets/_Game/Scenes/Day4_Passengers.unity";

    const string CharDir = "Assets/_Game/Models/Passengers/Characters";
    const string AnimDir = "Assets/_Game/Models/Passengers/Animations";
    const string ControllerPath = "Assets/_Game/Prefabs/Passengers/Passenger.controller";
    const string PrefabDir = "Assets/_Game/Resources/Passengers";

    [MenuItem("ST Bus Sim/6. Build Day 4 (passengers + tickets)")]
    static void Build()
    {
        if (!File.Exists(Day3Scene)) { Debug.LogError("Build Day 3 first (menu 5)."); return; }
        var scene = EditorSceneManager.OpenScene(Day3Scene, OpenSceneMode.Single);

        if (!AddSystems()) return;

        EditorSceneManager.SaveScene(scene, Day4Scene);
        Day1Setup.AddSceneToBuild(Day4Scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Day 4 ready: " + Day4Scene + ". Open the door (F) in Nagpur bay 2 to let people board. Then drive to Wardha.");
    }

    /// <summary>Seats, game clock, passenger factory and trip manager on the open scene (needs the stands built).</summary>
    internal static bool AddSystems()
    {
        var bus = GameObject.Find("Bus_Lalpari_Placeholder");
        var stops = Object.FindObjectsByType<BusStop>();
        if (bus == null || stops.Length == 0) { Debug.LogError("Day 3 scene is missing the bus or stop zones. Run menu 5 again."); return false; }
        if (stops.Any(s => s.waitPoints == null || s.waitPoints.Length == 0))
        {
            Debug.LogError("Stops have no wait points. Run menu 5 again (it was updated for Day 4), then menu 6.");
            return false;
        }

        // Seats and door points on the bus
        var seats = bus.GetComponent<BusSeats>();
        if (seats == null) seats = bus.AddComponent<BusSeats>();
        seats.capacity = 44;

        // Systems
        var clock = new GameObject("GameClock").AddComponent<GameClock>();
        clock.startHour = 7.5f;

        var factoryGo = new GameObject("PassengerFactory");
        var factory = factoryGo.AddComponent<PassengerFactory>();
        factory.placeholderMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Stand_White.mat");

        var tripGo = new GameObject("TripManager");
        var trip = tripGo.AddComponent<TripManager>();
        trip.bus = bus.GetComponent<BusController>();
        trip.doors = bus.GetComponent<BusDoors>();
        trip.seats = seats;
        trip.road = Object.FindAnyObjectByType<RoadPath>();
        trip.factory = factory;
        trip.serviceId = "ordinary";

        var hud = Object.FindAnyObjectByType<StopHud>();
        if (hud != null) hud.trip = trip;
        return true;
    }

    // ------------------------------------------------------------------ fares

    [MenuItem("ST Bus Sim/Test Fares")]
    static void TestFares()
    {
        FareTable.Load();
        var checks = new (string service, float km, int expected)[]
        {
            ("ordinary", 78f, 148),      // plan: Nagpur -> Wardha, 13 stages
            ("shivshahi", 78f, 185),
            ("shivneri", 78f, 276),
            ("ordinary", 6f, 11),        // 1 stage = 11.40 -> 11
            ("ordinary", 6.1f, 23),      // 2 stages = 22.80 -> 23
            ("ordinary", 0.5f, 11),      // at least 1 stage
        };
        bool ok = true;
        foreach (var c in checks)
        {
            int got = FareTable.Adult(c.service, c.km);
            bool pass = got == c.expected;
            ok &= pass;
            Debug.Log($"{(pass ? "PASS" : "FAIL")}: {c.service} {c.km} km = {FareTable.Stages(c.km)} stages, fare ₹{got} (expected ₹{c.expected}); child ₹{FareTable.Child(c.service, c.km)}");
        }
        Debug.Log(ok ? "All fare checks passed." : "Some fare checks FAILED. Look at fares.json.");
    }

    // ------------------------------------------------------------------ Mixamo

    [MenuItem("ST Bus Sim/6b. Prepare Mixamo Passengers")]
    static void PrepareMixamo()
    {
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));

        var charFiles = Directory.Exists(CharDir) ? Directory.GetFiles(CharDir, "*.fbx") : new string[0];
        var animFiles = Directory.Exists(AnimDir) ? Directory.GetFiles(AnimDir, "*.fbx") : new string[0];
        if (charFiles.Length == 0 || animFiles.Length == 0)
        {
            Debug.LogError($"Put Mixamo characters in {CharDir} and animations (idle, walk, climb, sit) in {AnimDir}, then run this again.");
            return;
        }

        // 1. Characters: humanoid rigs with their own avatar
        Avatar sourceAvatar = null;
        foreach (var f in charFiles)
        {
            var path = f.Replace('\\', '/');
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.SaveAndReimport();
            if (sourceAvatar == null)
                sourceAvatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
        }

        // 2. Animations: humanoid, share the first character's avatar, loop idle/walk/sit, name clip after the file
        AnimationClip idle = null, walk = null, climb = null, sit = null;
        foreach (var f in animFiles)
        {
            var path = f.Replace('\\', '/');
            string key = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool loop = key.Contains("idle") || key.Contains("walk") || key.Contains("sit");
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            imp.sourceAvatar = sourceAvatar;
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips) { c.loopTime = loop; c.name = Path.GetFileNameWithoutExtension(path); }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();

            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) continue;
            if (key.Contains("idle") && !key.Contains("sit") && idle == null) idle = clip;
            else if (key.Contains("walk") && walk == null) walk = clip;
            else if ((key.Contains("climb") || key.Contains("stair")) && climb == null) climb = clip;
            else if (key.Contains("sit") && sit == null) sit = clip;
        }
        if (idle == null || walk == null)
        {
            Debug.LogError("Need animation files whose names contain 'idle' and 'walk' (and ideally 'climb' and 'sit').");
            return;
        }
        if (climb == null) { climb = walk; Debug.LogWarning("No climb animation found, using walk."); }
        if (sit == null) { sit = idle; Debug.LogWarning("No sit animation found, using idle."); }

        // 3. One shared Animator Controller: Idle <-> Walk (Speed), Climb (bool), Sit (bool)
        AssetDatabase.DeleteAsset(ControllerPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Climb", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Sit", AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;
        var sIdle = sm.AddState("Idle"); sIdle.motion = idle;
        var sWalk = sm.AddState("Walk"); sWalk.motion = walk;
        var sClimb = sm.AddState("Climb"); sClimb.motion = climb;
        var sSit = sm.AddState("Sit"); sSit.motion = sit;
        sm.defaultState = sIdle;

        void T(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, float th, string param)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false; t.duration = 0.15f;
            if (mode == AnimatorConditionMode.If || mode == AnimatorConditionMode.IfNot) t.AddCondition(mode, 0f, param);
            else t.AddCondition(mode, th, param);
        }
        T(sIdle, sWalk, AnimatorConditionMode.Greater, 0.1f, "Speed");
        T(sWalk, sIdle, AnimatorConditionMode.Less, 0.1f, "Speed");
        foreach (var s in new[] { sIdle, sWalk })
        {
            T(s, sClimb, AnimatorConditionMode.If, 0f, "Climb");
            T(s, sSit, AnimatorConditionMode.If, 0f, "Sit");
        }
        T(sClimb, sIdle, AnimatorConditionMode.IfNot, 0f, "Climb");
        T(sSit, sIdle, AnimatorConditionMode.IfNot, 0f, "Sit");

        // 4. One prefab per character in Resources/Passengers (the factory picks randomly)
        foreach (var old in Directory.GetFiles(PrefabDir, "*.prefab")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
        int made = 0;
        foreach (var f in charFiles)
        {
            var path = f.Replace('\\', '/');
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            var animator = inst.GetComponent<Animator>();
            if (animator == null) animator = inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = ctrl;
            animator.applyRootMotion = false;
            inst.AddComponent<PassengerAgent>();
            PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/Passenger_{Path.GetFileNameWithoutExtension(path)}.prefab");
            Object.DestroyImmediate(inst);
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"{made} passenger prefabs ready in {PrefabDir}. Rebuild menu 6 or just press Play in the Day 4 scene.");
    }
}
