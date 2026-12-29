using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click route: road and terrain, stands and village stops, passengers and fares, announcements, day and night,
/// sounds, traffic and the game session, saved as the route's World scene and added to the build list.
/// To add a route see docs/ADD_CITY.md.
/// </summary>
public static class RouteBuilder
{
    [MenuItem("ST Bus Sim/12. Build route: Nagpur - Amravati (NH 53, all steps)")]
    static void BuildAmravati() => Build(RouteSpecs.NagpurAmravati);

    [MenuItem("ST Bus Sim/12b. Rebuild route: Nagpur - Wardha (all steps)")]
    static void BuildWardha() => Build(RouteSpecs.NagpurWardha);

    [MenuItem("ST Bus Sim/13. Build route: Wardha - Amravati (all steps)")]
    static void BuildWardhaAmravati() => Build(RouteSpecs.WardhaAmravati);

    [MenuItem("ST Bus Sim/13b. Build route: Nagpur - Wardha (Samruddhi expressway)")]
    static void BuildSamruddhi() => Build(RouteSpecs.NagpurWardhaSamruddhi);

    [MenuItem("ST Bus Sim/13c. Build the new real routes (Hinganghat, Akola, Washim district, Melghat, Pune)")]
    static void BuildNew() { foreach (var s in RouteSpecs.All.Skip(4)) Build(s); }

    [MenuItem("ST Bus Sim/14. Build ALL routes (slow, a few minutes)")]
    internal static void BuildAll()
    {
        // ROUTES=a,b: only those (finishing a build that was stopped part way)
        string only = System.Environment.GetEnvironmentVariable("ROUTES");
        foreach (var spec in RouteSpecs.All)
            if (string.IsNullOrEmpty(only) || System.Array.IndexOf(only.Split(','), spec.id) >= 0) Build(spec);
        Debug.Log("All routes built. Run 15. Check routes to verify them.");
    }

    // ------------------------------------------------------------------ route check

    /// <summary>
    /// Opens each built route scene and checks it: the stops are the ones the route should have, in order, with wait points,
    /// the menu entry matches, all systems are present, announcement lines exist for every stop, and the full-route fare is shown.
    /// </summary>
    [MenuItem("ST Bus Sim/15. Check routes")]
    internal static void CheckRoutes()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var report = new StringBuilder("ROUTE CHECK\n");
        int failures = 0;
        void Pass(string m) => report.AppendLine("  PASS  " + m);
        void Fail(string m) { report.AppendLine("  FAIL  " + m); failures++; }

        foreach (var spec in RouteSpecs.All)
        {
            string path = $"Assets/_Game/Scenes/{spec.sceneName}.unity";
            report.AppendLine($"\n{spec.fromCity} to {spec.toCity} ({spec.id})");
            // The expected stops and distance come from the real plan; a route not rebuilt in this run has not loaded it yet.
            if (spec.plan == null) spec.LoadPlan();
            if (!File.Exists(path)) { Fail($"scene {spec.sceneName} not built yet (run its menu item)"); continue; }
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            var info = BusCatalog.Routes.FirstOrDefault(r => r.id == spec.id);
            if (info == null) Fail("no entry in BusCatalog.Routes");
            else
            {
                if (info.scene == spec.sceneName) Pass("menu entry loads " + info.scene); else Fail($"menu scene {info.scene} != {spec.sceneName}");
                if (info.finalStopId == spec.to.stopId) Pass("menu final stop " + info.finalStopId); else Fail($"menu final stop {info.finalStopId} != {spec.to.stopId}");
                if (Mathf.Abs(info.km - spec.realKm) < 0.5f) Pass($"menu distance {info.km:0} km"); else Fail($"menu km {info.km} != {spec.realKm}");
            }

            var road = Object.FindAnyObjectByType<RoadPath>();
            if (road == null) { Fail("no RoadPath"); continue; }
            Pass($"road {road.Length:0} m = {road.realKm:0} km ({road.MetresPerRealKm:0.0} m per km)");

            var zones = Object.FindObjectsByType<BusStop>();
            var groups = zones.GroupBy(z => z.stopId).OrderBy(g => g.First().order).ToList();
            var expected = new[] { spec.from.stopId }.Concat(spec.villages.OrderBy(v => v.z).Select(v => v.id)).Concat(new[] { spec.to.stopId }).ToList();
            var found = groups.Select(g => g.Key).ToList();
            if (found.SequenceEqual(expected)) Pass("stops in order: " + string.Join(" > ", found));
            else Fail($"stops {string.Join(" > ", found)} but expected {string.Join(" > ", expected)}");

            foreach (var g in groups)
            {
                var z = g.First();
                float km = road.MetresToKm(road.DistanceAlong(z.transform.position));
                bool wait = g.All(x => x.waitPoints != null && x.waitPoints.Length > 0 && x.exitPoint != null);
                if (!wait) Fail($"{g.Key}: missing wait or exit points");
                int fare = FareTable.Adult("ordinary", Mathf.Abs(km - road.MetresToKm(road.DistanceAlong(groups[0].First().transform.position))));
                report.AppendLine($"        {g.Key,-11} order {z.order}  {g.Count()} zone(s)  {km,6:0.0} km  village {z.villageStop}  fare from start Lalpari \u20B9{fare}");
            }
            if (groups.Count > 0 && groups.Last().Key == spec.to.stopId) Pass("route ends at " + spec.to.stopId);

            // systems
            foreach (var (name, present) in new (string, bool)[]
            {
                ("bus", GameObject.Find("Bus_Lalpari_Placeholder") != null),
                ("GameSession", Object.FindAnyObjectByType<GameSession>() != null),
                ("TripManager", Object.FindAnyObjectByType<TripManager>() != null),
                ("TrafficManager", Object.FindAnyObjectByType<TrafficManager>() != null),
                ("DayNight", Object.FindAnyObjectByType<DayNight>() != null),
                ("AnnouncementDirector", Object.FindAnyObjectByType<AnnouncementDirector>() != null),
                ("StopHud", Object.FindAnyObjectByType<StopHud>() != null),
            })
                if (!present) Fail("missing " + name);
            Pass("systems present (bus, session, trip, traffic, day/night, announcements, HUD)");

            // announcements are made up on the spot (MarathiText): every stop needs its Marathi name
            var missing = expected.Where(id => !MarathiText.Knows(id)).ToList();
            if (missing.Count == 0) Pass("every stop has a Marathi name for the announcements"); else Fail("no Marathi name for: " + string.Join(", ", missing));

            // the bus starts in the bay whose board names the destination
            var bus = GameObject.Find("Bus_Lalpari_Placeholder");
            var first = groups.Count > 0 ? groups[0].OrderBy(x => bus != null ? Vector3.Distance(x.transform.position, bus.transform.position) : 0f).First() : null;
            int bayWanted = System.Array.IndexOf(spec.from.destinations, spec.toCity.ToUpperInvariant()) + 1;
            if (first != null && bayWanted > 0)
            {
                if (first.bayLabel == "Bay " + bayWanted) Pass($"bus starts in {first.bayLabel}, the {spec.toCity} platform");
                else Fail($"bus starts in {first.bayLabel}, expected Bay {bayWanted}");
            }

            // build list
            if (EditorBuildSettings.scenes.Any(sc => sc.path == path && sc.enabled)) Pass("in the build list"); else Fail("not in the build list (run menu 10 / the route menu)");
        }

        report.AppendLine(failures == 0 ? "\nALL CHECKS PASSED" : $"\n{failures} CHECK(S) FAILED");
        if (failures == 0) Debug.Log(report.ToString()); else Debug.LogWarning(report.ToString());
    }

    internal static void Build(RouteSpec spec)
    {
        string path = $"Assets/_Game/Scenes/{spec.sceneName}.unity";
        EditorUtility.DisplayProgressBar("Building " + spec.id, "Road and terrain", 0.1f);
        try
        {
            PierTable.Begin();
            var scene = RoadBuilder.BuildScene(spec);

            EditorUtility.DisplayProgressBar("Building " + spec.id, "Stands and village stops", 0.4f);
            if (!StandBuilder.AddStands(spec)) return;
            EditorUtility.DisplayProgressBar("Building " + spec.id, "Towns and villages", 0.55f);
            TownBuilder.AddTowns(spec);
            PierTable.Write(spec);                 // the pier numbers and where they stand (Logs/piers_<route>.txt)

            EditorUtility.DisplayProgressBar("Building " + spec.id, "Passengers, announcements, day and night, traffic", 0.7f);
            if (!Day4Setup.AddSystems()) return;
            if (!Day5Setup.AddSystems()) return;
            if (!Day6Setup.AddSystems()) return;
            Day7Setup.AddSession();

            EditorSceneManager.SaveScene(scene, path);
            Day7Setup.UpdateBuildList();
            AssetDatabase.SaveAssets();
            Debug.Log($"Route ready: {path} ({spec.fromCity} to {spec.toCity}, {spec.realKm:0} km, {spec.gameLength:0} m). " +
                      "If Boot and MainMenu are missing from the build list, run menu 10 once. Open Boot, pick the route in the menu and play.");
        }
        finally { EditorUtility.ClearProgressBar(); }
    }
}
