using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menu 16: checks the buses, services, fares and saving without playing: which stops each bus serves on each route,
/// what it charges, and that unlocks, money and best scores survive save and load (including an old version 1 save).
/// Your own save is backed up first and put back afterwards.
/// </summary>
public static class BusChecks
{
    class StopRow { public string id; public bool village; public float km; }

    /// <summary>A renderer's mesh bounds in the bus's own frame (its world bounds are axis-aligned in the world).</summary>
    static Bounds InBus(Transform bus, Renderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        var lb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(r.transform.InverseTransformPoint(r.bounds.center), Vector3.zero);
        var b = new Bounds(bus.InverseTransformPoint(r.transform.TransformPoint(lb.center)), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            b.Encapsulate(bus.InverseTransformPoint(r.transform.TransformPoint(c)));
        }
        return b;
    }

    [MenuItem("ST Bus Sim/16. Check buses, fares and saves")]
    internal static void Run()
    {
        FareTable.Load();
        var sb = new StringBuilder("BUS, FARE AND SAVE CHECK\n");
        int failures = 0;
        void Pass(string m) => sb.AppendLine("  PASS  " + m);
        void Fail(string m) { sb.AppendLine("  FAIL  " + m); failures++; }
        void Check(bool ok, string m) { if (ok) Pass(m); else Fail(m); }

        // 1. every route x bus x service
        sb.AppendLine("\nSERVICES AND FARES (full route, adult)");
        foreach (var route in RouteSpecs.All)
        {
            var stops = new System.Collections.Generic.List<StopRow> { new StopRow { id = route.from.stopId, km = 0f } };
            stops.AddRange(route.villages.OrderBy(v => v.z).Select(v => new StopRow { id = v.id, village = true, km = v.z / route.MetresPerKm }));
            stops.Add(new StopRow { id = route.to.stopId, km = route.realKm });
            sb.AppendLine($"\n{route.fromCity} to {route.toCity}, {route.realKm:0} km");
            foreach (var bus in BusCatalog.Buses)
                foreach (var service in bus.services)
                {
                    var served = stops.Where(s => BusCatalog.Serves(service, s.village)).ToList();
                    int fare = FareTable.Adult(bus.fareId, route.realKm);
                    sb.AppendLine($"        {bus.name,-10} {service,-9} {bus.seats,2} seats  fare ₹{fare,4} (child ₹{FareTable.Child(bus.fareId, route.realKm)})  " +
                                  $"schedule {BusCatalog.ScheduledMinutes(service, route.realKm):0} min  stops: {string.Join(" > ", served.Select(s => s.id))}");
                    Check(served.First().id == route.from.stopId && served.Last().id == route.to.stopId, $"{bus.name} {service} on {route.id} starts and ends at the stands");
                    if (service != BusCatalog.Ordinary) Check(served.All(s => !s.village), $"{bus.name} {service} on {route.id} skips every village stop");
                    else Check(served.Count == stops.Count, $"{bus.name} {service} on {route.id} serves every stop");
                }
        }

        // 2. the plan's worked examples
        sb.AppendLine("\nFARE EXAMPLES FROM THE PLAN (Nagpur - Wardha, 78 km = 13 stages)");
        Check(FareTable.Adult("ordinary", 78f) == 148, "Lalpari 148");
        Check(FareTable.Adult("shivshahi", 78f) == 185, "Shivshahi 185");
        Check(FareTable.Adult("shivneri", 78f) == 276, "Shivneri 276");
        Check(FareTable.Adult("ordinary", 155f) == 296, "Lalpari Nagpur - Amravati 155 km = 26 stages = 296");
        Check(FareTable.Stages(125f) == 21 && FareTable.Adult("shivshahi", 125f) == 298, "Shivshahi Wardha - Amravati 125 km = 21 stages = 298");

        // 3. each bus has a fare entry and sensible numbers
        sb.AppendLine("\nCATALOG");
        foreach (var bus in BusCatalog.Buses)
        {
            Check(FareTable.Service(bus.fareId).id == bus.fareId, $"{bus.name}: fare id '{bus.fareId}' exists in fares.json");
            Check(bus.seats > 0 && bus.speedScale > 0.5f && bus.speedScale < 1.5f && bus.torqueScale > 0.5f && bus.torqueScale < 1.5f && bus.services.Length > 0, $"{bus.name}: seats, speed, torque and services are sensible");
        }
        Check(BusCatalog.Buses.Select(b => b.price).SequenceEqual(BusCatalog.Buses.Select(b => b.price).OrderBy(x => x)), "unlock prices rise down the list");
        Check(BusCatalog.Buses[0].price == 0, "Lalpari is free");

        // 4. save and load (own save backed up)
        sb.AppendLine("\nSAVE AND LOAD");
        bool had = PlayerPrefs.HasKey(SaveSystem.Key);
        string backup = had ? PlayerPrefs.GetString(SaveSystem.Key) : null;
        try
        {
            SaveSystem.ResetAll(); SaveSystem.Load();
            var shivshahi = BusCatalog.Get("shivshahi");
            var shivneri = BusCatalog.Get("shivneri");
            SaveSystem.Data.money = 5000;
            Check(!SaveSystem.IsUnlocked("shivshahi"), "Shivshahi starts locked");
            Check(SaveSystem.TryUnlock(shivshahi) && SaveSystem.Data.money == 500, "unlock Shivshahi for 4,500 leaves 500");
            Check(!SaveSystem.TryUnlock(shivneri) && !SaveSystem.IsUnlocked("shivneri") && SaveSystem.Data.money == 500, "Shivneri cannot be bought with 500");
            bool b1 = SaveSystem.RecordTrip("nagpur_wardha", 800, 2, 1200, 600, 14);
            Check(b1 && SaveSystem.Data.money == 1700 && SaveSystem.Data.trips == 1, "first trip recorded: new best, wallet 1,700");
            bool b2 = SaveSystem.RecordTrip("nagpur_wardha", 500, 1, 300, 300, 8);
            Check(!b2 && SaveSystem.BestFor("nagpur_wardha").score == 800, "a worse trip keeps the best score");
            bool b3 = SaveSystem.RecordTrip("nagpur_amravati", 300, 1, 100, 200, 5);
            Check(b3 && SaveSystem.Data.bests.Count == 2, "each route keeps its own best");
            Check(SaveSystem.RecordTrip("nagpur_wardha", 100, 1, -5000, 0, 0) == false && SaveSystem.Data.money == 0, "wallet never goes below zero");
            SaveSystem.Data.lastBus = "shivshahi"; SaveSystem.Data.lastService = 0; SaveSystem.Save();
            SaveSystem.Load();                                    // read it back from storage
            Check(SaveSystem.IsUnlocked("shivshahi") && SaveSystem.Data.lastBus == "shivshahi" && SaveSystem.Data.bests.Count == 2 && SaveSystem.Data.totalPassengers == 27,
                  "after save and load: unlock, last bus, both bests and totals are back");

            PlayerPrefs.SetString(SaveSystem.Key, "{\"money\":123,\"bestScore\":50,\"trips\":2,\"lastBus\":\"lalpari\",\"unlocked\":[\"lalpari\",\"hirkani\"]}");
            SaveSystem.Load();
            Check(SaveSystem.Data.money == 123 && SaveSystem.IsUnlocked("hirkani") && SaveSystem.Data.bests != null, "an old version 1 save still loads");

            PlayerPrefs.SetString(SaveSystem.Key, "this is not json");
            SaveSystem.Load();
            Check(SaveSystem.Data != null && SaveSystem.Data.money == BusCatalog.StartingMoney && SaveSystem.IsUnlocked("lalpari"), "a damaged save falls back to a fresh start (with the starting money)");
        }
        finally
        {
            if (had) PlayerPrefs.SetString(SaveSystem.Key, backup); else PlayerPrefs.DeleteKey(SaveSystem.Key);
            PlayerPrefs.Save();
            SaveSystem.Load();
        }

        // 5. the downloaded bodies on your own bus, fitted as a trip fits them (before the bus's first frame), then each
        // drawn wheel put where the physics puts it: every tyre inside the body's outline (they had stood a track width out
        // on the phone, while pictures taken after the bus had settled looked right)
        sb.AppendLine("\nBUS BODIES AND THEIR WHEELS");
        string scenePath = $"Assets/_Game/Scenes/{RouteSpecs.All[0].sceneName}.unity";
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
        var bc = Object.FindAnyObjectByType<BusController>();
        if (bc == null) Fail("no bus in " + scenePath);
        else
            foreach (var opt in BusCatalog.Buses)
            {
                if (BusSkin.BodyFor(opt.id) == null) continue;
                BusSkin.Apply(bc.transform, opt);
                foreach (var wc in bc.GetComponentsInChildren<WheelCollider>(true))
                {
                    var vis = bc.transform.Find("Wheel_" + wc.name.Substring(3));
                    if (vis != null) vis.SetPositionAndRotation(wc.transform.position - wc.transform.up * (wc.suspensionDistance * 0.5f), wc.transform.rotation);
                }
                var paint = bc.transform.Find("Skin/Body/Paint")?.GetComponent<Renderer>();
                if (paint == null) { Fail($"{opt.name}: its body has no Paint part"); continue; }
                var pb = InBus(bc.transform, paint);
                foreach (var (physName, corner) in new[] { ("Wheel_FL", "Wheel_FL"), ("Wheel_FR", "Wheel_FR"), ("Wheel_RL_out", "Wheel_RL"), ("Wheel_RR_out", "Wheel_RR") })
                {
                    var w = bc.transform.Find(physName)?.Find(corner);
                    var r = w != null ? w.GetComponentInChildren<Renderer>() : null;
                    if (r == null) { Fail($"{opt.name}: no {corner} on the body"); continue; }
                    var wb = InBus(bc.transform, r);
                    bool inside = wb.max.x <= pb.max.x + 0.03f && wb.min.x >= pb.min.x - 0.03f && wb.center.z < pb.max.z - 0.3f && wb.center.z > pb.min.z + 0.3f;
                    Check(inside, $"{opt.name}: {corner} inside the body (tyre x {wb.min.x:0.00}..{wb.max.x:0.00}, axle z {wb.center.z:0.00}; body x {pb.min.x:0.00}..{pb.max.x:0.00}, z {pb.min.z:0.00}..{pb.max.z:0.00})");
                }
            }

        sb.AppendLine(failures == 0 ? "\nALL CHECKS PASSED" : $"\n{failures} CHECK(S) FAILED");
        if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
    }
}
