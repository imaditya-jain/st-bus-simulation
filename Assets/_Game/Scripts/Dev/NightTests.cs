using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Play-mode checks run by PlayShots (editor only, nothing in a normal trip):
///   NIGHTCHECK=1 (with NIGHT=1)  what every night light is doing at a few places on the route - the street lamps' real
///                                lights and their pools on the road, the lamp heads, lit windows, the traffic's lamps, the
///                                bus's headlights - logged as NIGHTCHECK lines, with pictures (night_nc_*).
///   TOWTEST=1                    the tow van against the cases that had left the bus on another vehicle: the bus dropped
///                                on a stopped car, the van called twice in a row with a car where it sets the bus down,
///                                and a solid obstacle in the outer lane; TOWTEST PASS/FAIL lines, pictures tow_*.
/// </summary>
public static class NightTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    static T Get<T>(object o, string name)
    {
        if (o == null) return default;
        var f = o.GetType().GetField(name, Any);
        return f != null ? (T)f.GetValue(o) : default;
    }

    static T GetStatic<T>(System.Type t, string name)
    {
        var f = t.GetField(name, Any);
        return f != null ? (T)f.GetValue(null) : default;
    }

    // ------------------------------------------------------------------ night

    public static void LogNight(string at, BusController bus)
    {
        var clock = GameClock.Instance;
        string hhmm = clock != null ? $"{(int)(clock.MinutesOfDay / 60f):00}:{(int)(clock.MinutesOfDay % 60f):00}" : "?";
        var dn = Object.FindAnyObjectByType<DayNight>();
        var lampMats = Get<Material[]>(dn, "lampMats");
        var townMats = Get<Material[]>(dn, "townMats");
        var wallMats = Get<Material[]>(dn, "wallMats");
        string wall = "none";
        if (wallMats != null && wallMats.Length > 0 && wallMats[0] != null)
        {
            var w = wallMats[0];
            wall = $"{w.name} kw {w.IsKeywordEnabled("_EMISSION")} map {(w.HasProperty("_EmissionMap") && w.GetTexture("_EmissionMap") != null)} col {w.GetColor("_EmissionColor")}";
        }
        Debug.Log($"NIGHTCHECK {at}: {hhmm} IsNight {DayNight.IsNight} LampsOn {DayNight.LampsOn} WindowGlow {DayNight.WindowGlow:F2}; " +
                  $"lamp mats {lampMats?.Length ?? -1}, town facades {townMats?.Length ?? -1}, city walls {wallMats?.Length ?? -1} ({wall}); " +
                  $"per-object lights {QualitySettings.pixelLightCount} / URP max {MaxAdditional()}");

        var nw = Object.FindAnyObjectByType<NightWindows>();
        Debug.Log($"NIGHTCHECK {at}: night windows: {(nw != null ? nw.Buildings : -1)} downloaded buildings, {(nw != null ? nw.PaneSets : -1)} pane sets");
        var sl = Object.FindAnyObjectByType<StreetLightPool>();
        if (sl == null) Debug.Log($"NIGHTCHECK {at}: no StreetLightPool");
        else
        {
            var sceneHeads = Get<List<Vector3>>(sl, "sceneHeads");
            var cands = Get<List<(Vector3 head, Vector3 ground)>>(sl, "candidates");
            var lights = Get<Light[]>(sl, "lights");
            var poolGo = Get<GameObject>(sl, "poolGo");
            var poolMesh = Get<Mesh>(sl, "poolMesh");
            var poolMat = Get<Material>(sl, "poolMat");
            int lit = 0; if (lights != null) foreach (var l in lights) if (l != null && l.enabled) lit++;
            string near = "";
            if (cands != null) for (int i = 0; i < Mathf.Min(3, cands.Count); i++)
                near += $" [{Vector3.Distance(cands[i].head, bus.transform.position):F0} m, head {cands[i].head.y - cands[i].ground.y:F1} m up]";
            Debug.Log($"NIGHTCHECK {at}: street lamps: scene heads {sceneHeads?.Count ?? -1}, streamed sets {LampHeads.Live.Count}, " +
                      $"within 160 m {cands?.Count ?? -1}, real lights on {lit}, pools {(poolGo != null && poolGo.activeInHierarchy ? "on" : "OFF")} " +
                      $"verts {(poolMesh != null ? poolMesh.vertexCount : -1)} mat {(poolMat != null ? poolMat.shader.name : "NONE")};{near}");
        }

        var all = GetStatic<List<VehicleLamps>>(typeof(VehicleLamps), "all");
        int vl = 0, tailsOn = 0, near60 = 0;
        if (all != null)
            foreach (var l in all)
            {
                if (l == null || !l.gameObject.activeInHierarchy) continue;
                vl++;
                var tails = Get<List<Renderer>>(l, "tails");
                bool on = false; if (tails != null) foreach (var r in tails) if (r != null && r.enabled) on = true;
                if (on) tailsOn++;
                if (Vector3.Distance(l.transform.position, bus.transform.position) < 60f) near60++;
            }
        var tm = Object.FindAnyObjectByType<TrafficManager>();
        int withLamps = 0, active = 0;
        if (tm != null) foreach (var v in tm.Active) { active++; if (v.GetComponent<VehicleLamps>() != null) withLamps++; }
        Debug.Log($"NIGHTCHECK {at}: traffic {active} on the road ({withLamps} with lamps), lamp sets live {vl}, tails lit {tailsOn}, " +
                  $"within 60 m {near60}, VehicleLamps.Night {VehicleLamps.Night}");

        var bl = bus.GetComponent<BusLights>();
        if (bl != null)
        {
            var bm = Get<Light>(bl, "beam");
            var pool = Get<GameObject>(bl, "poolGo");
            string beams = bm != null ? $" {bm.name} {(bm.enabled ? "on" : "off")} {bm.intensity:F0}/{bm.range:F0}m, road pool {(pool != null && pool.activeInHierarchy ? "on" : "off")}, lenses {bl.LampsLit}" : " no beam";
            Debug.Log($"NIGHTCHECK {at}: bus lights On {bl.On} High {bl.HighBeam}:{beams}");
        }
    }

    static int MaxAdditional()
    {
        var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        return urp != null ? urp.maxAdditionalLightsCount : -1;
    }

    // ------------------------------------------------------------------ the street walkers

    /// <summary>At noon: the city, a village the road runs through, beside a village across the fields, the open highway;
    /// then 22:00 in the city (people gone home, those in sight leaving once out of it). WALKCHECK lines.</summary>
    public static IEnumerator WalkCheck(BusController bus, RoadPath road, System.Func<string, IEnumerator> snap)
    {
        var rb = bus.GetComponent<Rigidbody>();
        var ws = Object.FindAnyObjectByType<WorldStreamer>();
        var sw = Object.FindAnyObjectByType<StreetWalkers>();
        var gc = GameClock.Instance;
        if (sw == null || ws == null || ws.spec == null || gc == null) { Debug.Log("WALKCHECK FAIL: no walkers, spec or clock"); yield break; }
        void At(int minutes) { gc.Skip((minutes - gc.MinutesOfDay + 1440f) % 1440f); }
        float near = -1f, across = -1f;
        foreach (var v in ws.spec.villages)
        {
            if (v == null || ws.spec.InCity(v.s)) continue;
            if (near < 0f && v.off < 75f) near = v.s;
            if (across < 0f && v.off > 100f) across = v.s;
        }
        var spots = new List<(float s, string name, bool expect)> { (1200f, "city", true), (road.Length * 0.4f, "highway", false) };
        if (near >= 0f) spots.Add((near, "village_roadside", true));
        if (across >= 0f) spots.Add((across, "village_across_fields", false));
        At(12 * 60);
        foreach (var (s, name, expect) in spots)
        {
            Put(bus, rb, road, s, road.LaneLateral(s, 1, 0), 1, 0.6f);
            for (float t = 0f; t < 4f; t += Time.deltaTime) { rb.linearVelocity = Vector3.zero; yield return null; }
            bool ok = expect ? sw.Count > 0 : sw.Count == 0;
            Debug.Log($"WALKCHECK {(ok ? "PASS" : "FAIL")} noon {name} (s={s:0}, expressway {ws.spec.expressway}): {sw.Count} walking, {sw.Wanted} wanted, expected {(expect ? "people" : "nobody")}");
            yield return snap("walk_" + name);
        }
        Put(bus, rb, road, 1200f, road.LaneLateral(1200f, 1, 0), 1, 0.6f);
        for (float t = 0f; t < 4f; t += Time.deltaTime) { rb.linearVelocity = Vector3.zero; yield return null; }
        int day = sw.Count;
        At(22 * 60);
        for (float t = 0f; t < 6f; t += Time.deltaTime) { rb.linearVelocity = Vector3.zero; yield return null; }
        Debug.Log($"WALKCHECK {(sw.Wanted == 0 ? "PASS" : "FAIL")} 22:00 city: {sw.Wanted} wanted, {sw.Count} still walking (from {day} at noon; those in sight leave once out of it)");
        yield return snap("walk_city_night");
        At(7 * 60 + 30);
        for (float t = 0f; t < 6f; t += Time.deltaTime) { rb.linearVelocity = Vector3.zero; yield return null; }
        Debug.Log($"WALKCHECK {(sw.Wanted > 0 ? "PASS" : "FAIL")} 07:30 city: {sw.Wanted} wanted, {sw.Count} walking");
        yield return snap("walk_city_morning");
    }

    // ------------------------------------------------------------------ the bus's headlights

    /// <summary>The beam where it had blinded the player: people at the stand a few metres in front (lamps on), and a car
    /// stopped 7 m and 20 m ahead on the highway and in the city (pictures night_hl_*).</summary>
    public static IEnumerator Headlights(BusController bus, RoadPath road, System.Func<string, IEnumerator> snap)
    {
        var rb = bus.GetComponent<Rigidbody>();
        var tm = Object.FindAnyObjectByType<TrafficManager>();
        BusLights.ForceOn = true;
        for (int k = 0; k < 20; k++) yield return null;
        LogNight("stand lamps forced on", bus);
        yield return snap("hl_stand_on");
        BusLights.ForceOn = false;
        foreach (var (s, where) in new[] { (road.Length * 0.4f, "highway"), (1200f, "city") })
            foreach (float gap in new[] { 7f, 20f })
            {
                Put(bus, rb, road, s, road.LaneLateral(s, 1, 0), 1, 0.6f);
                TrafficVehicle car = null;
                for (float t = 0f; t < 5f; t += Time.deltaTime)
                {
                    rb.linearVelocity = Vector3.zero;
                    if (car == null && t > 1f && tm != null) car = Hold(tm, road, s + 5.4f + gap + 2.2f, 1, 0);
                    yield return null;
                }
                yield return snap($"hl_{where}_car{gap:0}");
                if (car != null) car.hold = 0f;
            }
    }

    // ------------------------------------------------------------------ the tow van

    static int passes, fails;

    public static IEnumerator TowTest(BusController bus, RoadPath road, System.Func<string, IEnumerator> snap)
    {
        passes = 0; fails = 0;
        var tow = Object.FindAnyObjectByType<TowService>();
        var tm = Object.FindAnyObjectByType<TrafficManager>();
        var rb = bus.GetComponent<Rigidbody>();
        if (tow == null || tm == null) { Debug.Log($"TOWTEST FAIL: no {(tow == null ? "TowService" : "TrafficManager")}"); yield break; }
        float s = road.Length * 0.3f;

        // the bus on the road there first, so traffic comes round it
        Put(bus, rb, road, s, road.LaneLateral(s, 1, 0), 1, 0.6f);
        for (float t = 0f; t < 6f; t += Time.deltaTime) yield return null;
        int dir = tow.TowardsDestination(s);

        // 1: a car stopped in the outer lane, the bus dropped on its roof; one call
        var car = Hold(tm, road, s, dir, 0);
        if (car == null) { Debug.Log("TOWTEST FAIL: no traffic vehicle to use"); yield break; }
        for (int k = 0; k < 5; k++) yield return new WaitForFixedUpdate();
        Put(bus, rb, road, s, road.LaneLateral(s, dir, 0), dir, 2.6f);
        for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
        Debug.Log($"TOWTEST round 1 setup: bus on a {car.typeName}: on a vehicle {tow.OnVehicleNow}, bus {bus.transform.position.y - car.transform.position.y:F2} m above it");
        yield return snap("tow_1_before");
        yield return Call(tow, bus, road, "round 1 (bus on a stopped car)");
        yield return snap("tow_1_after");

        // 2: straight away again, a car held exactly where the van will set the bus down
        road.Project(bus.transform.position, out float s2, out _);
        var car2 = Hold(tm, road, s2, dir, 0);
        for (int k = 0; k < 5; k++) yield return new WaitForFixedUpdate();
        Debug.Log($"TOWTEST round 2 setup: a {(car2 != null ? car2.typeName : "none")} held at the bus's spot");
        yield return Call(tow, bus, road, "round 2 (called again, a car on the spot)");
        yield return snap("tow_2_after");

        // 3: a solid block (a broken-down lorry's load) in the outer lane, the bus on its side off the road
        road.Project(bus.transform.position, out float s3, out _);
        s3 += dir * 60f;
        road.PoseAt(s3, road.LaneLateral(s3, dir, 0), out var bp, out var br);
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = "TowTestBlock";
        block.transform.SetPositionAndRotation(bp + Vector3.up * 1.5f, br);
        block.transform.localScale = new Vector3(3f, 3f, 16f);
        Physics.SyncTransforms();
        road.PoseAt(s3, road.LaneLateral(s3, dir, 0) + (dir > 0 ? -1f : 1f) * 14f, out var off, out var orot);
        rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
        var tipped = orot * Quaternion.Euler(0f, 0f, 80f);
        rb.position = off + Vector3.up * 2f; rb.rotation = tipped; bus.transform.SetPositionAndRotation(off + Vector3.up * 2f, tipped);
        for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
        Debug.Log($"TOWTEST round 3 setup: bus tipped {Vector3.Dot(bus.transform.up, Vector3.up):F2} off the road, needed {tow.Needed}");
        yield return Call(tow, bus, road, "round 3 (outer lane blocked, bus on its side)", block.GetComponent<Collider>());
        yield return snap("tow_3_after");
        Object.Destroy(block);
        Debug.Log($"TOWTEST done: {passes} passed, {fails} failed");
    }

    static void Put(BusController bus, Rigidbody rb, RoadPath road, float s, float lat, int dir, float up)
    {
        road.PoseAt(s, lat, out var p, out var r);
        if (dir < 0) r *= Quaternion.Euler(0f, 180f, 0f);
        rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
        rb.position = p + Vector3.up * up; rb.rotation = r;
        bus.transform.SetPositionAndRotation(p + Vector3.up * up, r);
    }

    /// <summary>A road vehicle held still in lane k of direction dir at s (the nearest one taken from the traffic).</summary>
    static TrafficVehicle Hold(TrafficManager tm, RoadPath road, float s, int dir, int k)
    {
        TrafficVehicle pick = null;
        foreach (var v in tm.Active) if (v != null && v.typeName != "bike" && (pick == null || Mathf.Abs(v.s - s) < Mathf.Abs(pick.s - s))) pick = v;
        if (pick == null) return null;
        pick.dir = dir; pick.laneIndex = k; pick.fromLane = k; pick.laneBlend = 1f; pick.lane = (dir > 0 ? 0 : 100) + k;
        pick.s = s; pick.jitter = 0f; pick.lateral = road.LaneLateral(s, dir, k);
        pick.speed = 0f; pick.hold = 1000f;
        road.PoseAt(s, pick.lateral, out var p, out var r);
        if (dir < 0) r *= Quaternion.Euler(0f, 180f, 0f);
        pick.transform.SetPositionAndRotation(p + Vector3.up * 0.03f, r);
        pick.rb.position = p + Vector3.up * 0.03f; pick.rb.rotation = r;
        return pick;
    }

    static IEnumerator Call(TowService tow, BusController bus, RoadPath road, string what, Collider block = null)
    {
        int crashes = TrafficManager.Crashes;
        tow.CallNow();
        float t = 0f;
        while (!tow.Busy && t < 1f) { t += Time.deltaTime; yield return null; }
        while (tow.Busy && t < 40f) { t += Time.deltaTime; yield return null; }
        for (float w = 0f; w < 2f; w += Time.deltaTime) yield return null;          // settled on its wheels
        var rb = bus.GetComponent<Rigidbody>();
        var box = bus.GetComponent<BoxCollider>();
        Physics.SyncTransforms();
        var hits = Physics.OverlapBox(bus.transform.TransformPoint(box.center), box.size * 0.5f, bus.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        string inside = "";
        foreach (var h in hits)
        {
            if (h.transform.IsChildOf(bus.transform)) continue;
            if (h.GetComponentInParent<TrafficVehicle>() != null || h == block) inside += " " + h.name;
        }
        road.Project(bus.transform.position, out float s, out float lat);
        bool onRoad = Mathf.Abs(lat) < road.HalfWidthAt(s);
        bool upright = Vector3.Dot(bus.transform.up, Vector3.up) > 0.95f;
        bool ok = !tow.Busy && !rb.isKinematic && upright && onRoad && inside == "" && !tow.OnVehicleNow && TrafficManager.Crashes == crashes;
        if (ok) passes++; else fails++;
        Debug.Log($"TOWTEST {(ok ? "PASS" : "FAIL")} {what}: busy {tow.Busy}, kinematic {rb.isKinematic}, upright {upright}, " +
                  $"on the road {onRoad} (lat {lat:F1}), inside{(inside == "" ? " nothing" : inside)}, on a vehicle {tow.OnVehicleNow}, " +
                  $"crashes +{TrafficManager.Crashes - crashes}, took {t:F1} s");
    }
}
