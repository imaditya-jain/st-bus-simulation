using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Day 5 menus:
///   7. Build Day 5 (announcements, sounds, day/night)  - adds the systems to the Day 4 scene
///   Export Recording Script                              - rewrites docs/RECORDING_SCRIPT.md from AnnouncementLines
/// </summary>
public static class Day5Setup
{
    const string Day4Scene = "Assets/_Game/Scenes/Day4_Passengers.unity";
    const string Day5Scene = "Assets/_Game/Scenes/Day5_Night.unity";

    [MenuItem("ST Bus Sim/7. Build Day 5 (announcements, sounds, day-night)")]
    static void Build()
    {
        if (!File.Exists(Day4Scene)) { Debug.LogError("Build Day 4 first (menu 6)."); return; }
        var scene = EditorSceneManager.OpenScene(Day4Scene, OpenSceneMode.Single);

        if (!AddSystems()) return;

        EditorSceneManager.SaveScene(scene, Day5Scene);
        Day1Setup.AddSceneToBuild(Day5Scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Day 5 ready: " + Day5Scene + ". Starts 17:30. Press Play: announcement at Nagpur, dusk at 18:30. 'TIME +1 h' button or N skips an hour; L toggles headlights.");
    }

    /// <summary>Day/night, headlights, village lamps, sounds and announcements on the open scene.</summary>
    internal static bool AddSystems()
    {
        var bus = GameObject.Find("Bus_Lalpari_Placeholder");
        if (bus == null) { Debug.LogError("Bus not found in the Day 4 scene."); return false; }

        // Time: start in the evening so dusk falls during the first drive (18:30 = night)
        var clock = Object.FindAnyObjectByType<GameClock>();
        if (clock == null) clock = new GameObject("GameClock").AddComponent<GameClock>();
        clock.startHour = 17.5f;

        // Day / night
        if (Object.FindAnyObjectByType<DayNight>() == null)
            new GameObject("DayNight").AddComponent<DayNight>();

        // Headlights: two spot lights + the glowing lamp meshes
        var lights = bus.GetComponent<BusLights>();
        if (lights == null) lights = bus.AddComponent<BusLights>();
        var spots = new System.Collections.Generic.List<Light>();
        foreach (float x in new[] { -0.85f, 0.85f })
        {
            var go = new GameObject(x < 0 ? "Headlight_L" : "Headlight_R");
            go.transform.SetParent(bus.transform, false);
            go.transform.localPosition = new Vector3(x, 1.05f, 5.4f);
            go.transform.localRotation = Quaternion.Euler(4f, x < 0 ? -2f : 2f, 0f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = 60f;
            l.spotAngle = 70f;
            l.innerSpotAngle = 30f;
            l.intensity = 12f;
            l.color = new Color(1f, 0.95f, 0.8f);
            l.shadows = LightShadows.None;
            l.enabled = false;
            spots.Add(l);
        }
        lights.headlights = spots.ToArray();
        lights.headlightMeshes = bus.GetComponentsInChildren<Renderer>().Where(r => r.name == "Headlight").ToArray();

        // Street lamps around the village stop (the stands already have lamps)
        foreach (var village in Object.FindObjectsByType<BusStop>().Where(z => z.villageStop))
            AddVillageLamps(village.transform);

        // Sounds: BusAudio finds doors, indicators and the trip itself; make sure it is on the bus
        if (bus.GetComponent<BusAudio>() == null)
        {
            var a = bus.AddComponent<BusAudio>();
            a.bus = bus.GetComponent<BusController>();
            a.input = bus.GetComponent<BusInput>();
        }

        // Announcements
        if (Object.FindAnyObjectByType<AnnouncementPlayer>() == null)
            new GameObject("Announcements").AddComponent<AnnouncementPlayer>();
        if (Object.FindAnyObjectByType<AnnouncementDirector>() == null)
            new GameObject("AnnouncementDirector").AddComponent<AnnouncementDirector>();

        Directory.CreateDirectory("Assets/_Game/Resources/Announcements");
        ExportScript();
        return true;
    }

    static void AddVillageLamps(Transform zone)
    {
        var mat = Day1Setup.Mat("StreetLamp", new Color(1f, 0.92f, 0.65f), 0.3f);
        var pole = Day1Setup.Mat("StreetLamp_Pole", new Color(0.25f, 0.25f, 0.27f), 0.3f, 0.4f);
        var holder = new GameObject("VillageLamps").transform;
        foreach (float dz in new[] { -30f, -15f, 0f, 15f, 30f })
        {
            // opposite side of the road from the pull-out: zone local x = -7.2 -> lamp at +6.2 (13.4 m to the right)
            var basePos = zone.position + zone.forward * dz + zone.right * 13.4f - Vector3.up * 1.5f;
            var p = Day1Setup.Part(PrimitiveType.Cylinder, "LampPole", holder, basePos + Vector3.up * 3.5f, new Vector3(0.16f, 3.5f, 0.16f), pole);
            p.transform.SetParent(holder, true);
            var head = Day1Setup.Part(PrimitiveType.Cube, "LampHead", holder, basePos + Vector3.up * 7.05f - zone.right * 0.5f, new Vector3(0.9f, 0.15f, 0.4f), mat);
            head.transform.rotation = zone.rotation;
        }
    }

    [MenuItem("ST Bus Sim/Export Recording Script")]
    static void ExportScript()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Recording script (Marathi announcements)").AppendLine();
        sb.AppendLine("Record each line on your phone in a quiet room, one file per line, speak clearly at an even pace. Export as WAV (or OGG/MP3), name it exactly the **file name** below and drop it in `Assets/_Game/Resources/Announcements/`.");
        sb.AppendLine("The Marathi is a draft written by Claude: have a native speaker check the wording first. `next_village` / `arrive_village` should be re-recorded with the real village name once we have it.").AppendLine();
        sb.AppendLine("| File name | Marathi (say this) | English (shown as subtitle) |").AppendLine("| --- | --- | --- |");
        foreach (var l in AnnouncementLines.All) sb.AppendLine($"| `{l.key}.wav` | {l.marathi} | {l.english} |");
        sb.AppendLine().AppendLine("Tips: leave about 0.3 s of silence at the start and end; keep the same distance from the microphone for every line; the game plays a short chime before each batch of lines.");
        Directory.CreateDirectory("docs");
        File.WriteAllText("docs/RECORDING_SCRIPT.md", sb.ToString(), new UTF8Encoding(false));
        Debug.Log("Wrote docs/RECORDING_SCRIPT.md");
    }
}
