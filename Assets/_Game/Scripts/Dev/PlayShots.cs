using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Development check pictures from Play mode (the real lighting, streaming, HUD-less camera), started by the editor's
/// PlayShotsRunner (ROUTE, NIGHT=1): the bus is put at the stand, on the open road, approaching each stop's lay-by and in the
/// end town, the streamed world is given time to build, and the driver's and chase views are saved to Logs/shots/play_*.
/// </summary>
public class PlayShots : MonoBehaviour
{
    public string prefix = "play";
    BusController bus;

    IEnumerator Start()
    {
        Directory.CreateDirectory("Logs/shots");
        AudioListener.volume = 0f;                    // silent: these runs are pictures and logs (the laptop had played them)
        bus = FindAnyObjectByType<BusController>();
        var road = FindAnyObjectByType<RoadPath>();
        var rig = FindAnyObjectByType<CameraRig>();
        var ws = FindAnyObjectByType<WorldStreamer>();
        if (prefix.StartsWith("night") && GameClock.Instance != null)                 // Play mode's domain reload forgets the menu's choice
            GameClock.Instance.Skip(Mathf.Repeat(21f * 60f - GameClock.Instance.MinutesOfDay, 1440f));
        // BUS=shivshahi: Play mode's domain reload forgets the runner's choice of bus, so dress the bus here as the trip does
        string busId = System.Environment.GetEnvironmentVariable("BUS");
        if (!string.IsNullOrEmpty(busId) && bus != null && BusCatalog.Get(busId) != null) BusSkin.Apply(bus.transform, BusCatalog.Get(busId));
        yield return new WaitForSeconds(8f);
        // BUSLOOK=lalpari,shivshahi: each bus dressed in turn on the open road, settled on its suspension, photographed from
        // both sides, the front and rear three-quarters and close to a front wheel (wheels in their arches, mirrors on
        // their arms, nothing floating); then quit
        string look = System.Environment.GetEnvironmentVariable("BUSLOOK");
        if (!string.IsNullOrEmpty(look) && bus != null && road != null)
        {
            float ls = road.Length * 0.3f;
            foreach (var id in look.Split(','))
            {
                var opt = BusCatalog.Get(id.Trim());
                if (opt == null) continue;
                BusSkin.Apply(bus.transform, opt);
                road.PoseAt(ls, road.LaneLateral(ls, 1, 0), out var lp, out var lr);
                var rb = bus.GetComponent<Rigidbody>();
                rb.position = lp + Vector3.up * 0.4f; rb.rotation = lr; bus.transform.SetPositionAndRotation(lp + Vector3.up * 0.4f, lr);
                float t = 0f;
                while (t < 5f) { t += Time.deltaTime; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; yield return null; }
                var c = bus.transform.position + Vector3.up * 1.6f;
                var f = bus.transform.forward; var r = bus.transform.right;
                var views = new (string n, Vector3 eye, Vector3 target)[]
                {
                    ("left", c - r * 12f + Vector3.up * 0.4f, c), ("right", c + r * 12f + Vector3.up * 0.4f, c),
                    ("front34", c + f * 11f - r * 7f + Vector3.up * 1.2f, c + f * 2f), ("rear34", c - f * 12f + r * 6f + Vector3.up * 2.2f, c - f * 2f),
                    ("wheel", bus.transform.position + f * 3.3f - r * 4.2f + Vector3.up * 1.1f, bus.transform.position + f * 3.3f - r * 1.1f + Vector3.up * 0.6f),
                    ("mirror", bus.transform.position + f * 7.5f - r * 3.5f + Vector3.up * 2.6f, bus.transform.position + f * 5.4f - r * 1.2f + Vector3.up * 2.3f),
                    ("rear", bus.transform.position - f * 15f + Vector3.up * 1.8f, bus.transform.position - f * 5f + Vector3.up * 1.4f),
                    ("rearwheel", bus.transform.position - f * 4.5f + r * 4.6f + Vector3.up * 1.0f, bus.transform.position - f * 4.2f + r * 1.2f + Vector3.up * 0.7f),
                };
                // and from straight above (the body's outline and where the four wheels sit under it), and all the way round
                // at every 45 degrees (the proportions from each side)
                var shotList = new System.Collections.Generic.List<(string n, Vector3 eye, Quaternion rot)>();
                foreach (var (n, eye, target) in views) shotList.Add((n, eye, Quaternion.LookRotation(target - eye)));
                var bp = bus.transform.position;
                shotList.Add(("top", bp + Vector3.up * 26f, Quaternion.LookRotation(Vector3.down, f)));
                for (int a = 0; a < 360; a += 45)
                {
                    var dirA = Quaternion.AngleAxis(a, Vector3.up) * f;
                    var eyeA = bp + dirA * 14f + Vector3.up * 3.2f;
                    shotList.Add(($"ring{a:000}", eyeA, Quaternion.LookRotation(bp + Vector3.up * 1.5f - eyeA)));
                }
                if (rig != null) rig.enabled = false;
                var cam = Camera.main;
                foreach (var (n, eye, rotShot) in shotList)
                {
                    cam.transform.SetPositionAndRotation(eye, rotShot);
                    for (int k = 0; k < 4; k++) yield return null;
                    var rt = new RenderTexture(1280, 720, 24);
                    cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes($"Logs/shots/buslook_{opt.id}_{n}.png", tex.EncodeToPNG());
                    Destroy(tex); rt.Release();
                }
                if (rig != null) rig.enabled = true;
            }
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // NAVTEST=1: the bus put down on city streets off the route (the satnav's new way logged, the map opened big), then
        // quit. HALT=1: passengers seated, the bus parked in a hotel halt's bay, the door opened, the whole halt run through
        if (System.Environment.GetEnvironmentVariable("NAVTEST") == "1") { yield return NavTest(rig); Debug.Log("PLAYSHOTS: done"); UnityEditorBridge.Quit?.Invoke(); yield break; }
        if (System.Environment.GetEnvironmentVariable("HALT") == "1") { yield return HaltTest(rig); Debug.Log("PLAYSHOTS: done"); UnityEditorBridge.Quit?.Invoke(); yield break; }
        // TOWTEST=1: the tow van's cases (NightTests); NIGHTCHECK=1 (with NIGHT=1): every night light logged and photographed
        // at the stand, in the city, on the highway and in the far town; HEADLIGHTS=1 adds the bus's beam pictures
        bool towTest = System.Environment.GetEnvironmentVariable("TOWTEST") == "1";
        bool nightCheck = System.Environment.GetEnvironmentVariable("NIGHTCHECK") == "1";
        bool walkCheck = System.Environment.GetEnvironmentVariable("WALKCHECK") == "1";
        if (towTest || nightCheck || walkCheck)
        {
            if (nightCheck) { NightTests.LogNight("stand", bus); yield return Snap(rig, "nc_stand"); }
            if (nightCheck && System.Environment.GetEnvironmentVariable("HEADLIGHTS") == "1") yield return NightTests.Headlights(bus, road, n => Snap(rig, n));
            if (towTest) yield return NightTests.TowTest(bus, road, n => Snap(rig, n));
            if (walkCheck) yield return NightTests.WalkCheck(bus, road, n => Snap(rig, n));
            if (nightCheck)
            {
                var rbN = bus.GetComponent<Rigidbody>();
                foreach (var (sN, nN) in new[] { (350f, "city1"), (1200f, "city2"), (2300f, "city3"), (road.Length * 0.4f, "highway"), (road.Length - 450f, "town") })
                {
                    road.PoseAt(sN, road.LaneLateral(sN, 1, 0), out var pN, out var rN);
                    rbN.linearVelocity = Vector3.zero; rbN.angularVelocity = Vector3.zero;
                    rbN.position = pN + Vector3.up * 0.6f; rbN.rotation = rN; bus.transform.SetPositionAndRotation(pN + Vector3.up * 0.6f, rN);
                    for (float tN = 0f; tN < 9f; tN += Time.deltaTime) { rbN.linearVelocity = Vector3.zero; yield return null; }
                    NightTests.LogNight(nN, bus);
                    yield return Snap(rig, "nc_" + nN);
                }
            }
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        yield return Snap(rig, "stand");
        // MAPBIG=1: the GPS map opened big (the city's streets, the route marked), then back to its corner
        if (System.Environment.GetEnvironmentVariable("MAPBIG") == "1")
        {
            var mm = FindAnyObjectByType<Minimap>();
            if (mm != null)
            {
                mm.SendMessage("SetExpanded", true);
                for (int k = 0; k < 20; k++) yield return null;
                yield return Snap(rig, "mapbig");
                mm.SendMessage("SetExpanded", false);
            }
        }
        var duty = FindAnyObjectByType<TripMissions>();
        if (duty != null) duty.SendMessage("CloseBoard", SendMessageOptions.DontRequireReceiver);       // the bus is teleported, never "drives off"
        // every control reachable, visible and apart from the others (16:9 and 19.5:9), in the chase view and in the driver's
        // view (where the mirror insets show)
        // (with the depot radio's offer card showing, as it does on the road)
        if (duty != null) duty.PreviewOffer(true);
        yield return null;
        HudLayoutCheck.Run("chase view");
        if (rig != null) { rig.SetMode(CameraRig.Mode.Driver); for (int k = 0; k < 30; k++) yield return null; HudLayoutCheck.Run("driver view"); }
        if (duty != null) duty.PreviewOffer(false);
        var spots = new System.Collections.Generic.List<(float s, string name)> { (road.Length * 0.25f, "highway"), (road.Length - 450f, "town") };
        if (ws != null) for (int k = 0; k < ws.spec.laybys.Length; k++) spots.Add((ws.spec.laybys[k].s - 70f, "layby" + k));
        if (ws != null) { int n = 0; foreach (var b in ws.spec.bridges) if ((b.Over || b.Mid) && n++ < 2) spots.Add((b.s0 - WorldSpec.OverRamp * 0.5f, "flyover" + n)); }
        // AT=9500,7850: only these places (metres along the road), for a quick look at one stretch; NOVEH=1 skips the vehicles
        string at = System.Environment.GetEnvironmentVariable("AT");
        if (!string.IsNullOrEmpty(at))
        {
            spots.Clear();
            foreach (var part in at.Split(','))
                if (float.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sAt)) spots.Add((sAt, "at" + Mathf.RoundToInt(sAt)));
        }
        if (System.Environment.GetEnvironmentVariable("PERFCUT") == "1")
        {
            yield return PerfCut(rig, road);
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // STREAMTEST=1: 4 km of open road at 30 m/s as a 60 fps phone sees it, the streamer on a phone's slice
        if (System.Environment.GetEnvironmentVariable("STREAMTEST") == "1" && ws != null)
        {
            float scale = 2.5f;
            float.TryParse(System.Environment.GetEnvironmentVariable("STREAMSCALE") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out scale);
            if (scale <= 0f) scale = 2.5f;
            WorldStreamer.EditorPhone = scale;
            var srb = bus.GetComponent<Rigidbody>();
            float s0 = Mathf.Max(1500f, road.Length * 0.3f), s1 = Mathf.Min(road.Length - 300f, s0 + 4000f);
            void Put(float sAt)
            {
                road.PoseAt(sAt, road.LaneLateral(sAt, 1, 0), out var sp, out var sr);
                srb.position = sp + Vector3.up * 0.6f; srb.rotation = sr; srb.angularVelocity = Vector3.zero;
                srb.linearVelocity = sr * Vector3.forward * 30f;          // the streamer looks ahead by the speed
                bus.transform.SetPositionAndRotation(sp + Vector3.up * 0.6f, sr);
            }
            if (rig != null) rig.SetMode(CameraRig.Mode.Driver);
            for (int k = 0; k < 600; k++) { Put(s0); yield return null; }        // the land round the start of the run built
            WorldStreamer.TotalWorstMs = 0; WorldStreamer.TotalHitches = 0;
            int frames = 0, noChunk = 0, noTile = 0;
            for (float sNow = s0; sNow < s1; sNow += 0.5f)
            {
                Put(sNow);
                yield return null;
                frames++;
                if (!ws.ChunkBuilt(Mathf.Min(road.Length - 1f, sNow + 150f))) noChunk++;
                road.PoseAt(Mathf.Min(road.Length - 1f, sNow + 120f), 0f, out var ahead, out _);
                if (!ws.TileBuilt(ahead)) noTile++;
                if (frames % 1000 == 0) Debug.Log($"STREAMTEST at {sNow:0}: {frames} frames, chunk 150 m ahead missing {noChunk}, tile 120 m ahead missing {noTile}, worst step {WorldStreamer.TotalWorstMs:0.0} ms, {WorldStreamer.TotalHitches} over 8 ms");
            }
            Debug.Log($"STREAMTEST done {s0:0}-{s1:0} m x{scale}: {frames} frames, chunk 150 m ahead missing {noChunk}, tile 120 m ahead missing {noTile}, worst step {WorldStreamer.TotalWorstMs:0.0} ms (phone), {WorldStreamer.TotalHitches} steps over 8 ms");
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // PERF=1: the cost of a frame at the town and on the open road, both views (PERF lines)
        if (System.Environment.GetEnvironmentVariable("PERF") == "1")
        {
            var recs = new (string n, Unity.Profiling.ProfilerRecorder r)[]
            {
                ("draws", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count")),
                ("batches", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count")),
                ("setpass", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count")),
                ("tris", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count")),
                ("shadowcasters", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Shadow Casters Count")),
                ("mainms", Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread", 15)),
            };
            var where = new System.Collections.Generic.List<(float s, string n)> { (Mathf.Min(900f, road.Length * 0.05f), "town"), (road.Length * 0.4f, "open"), (road.Length * 0.7f, "open2") };
            foreach (var (ps, pn) in where)
            {
                road.PoseAt(ps, road.LaneLateral(ps, 1, 0), out var pp, out var pr);
                var prb = bus.GetComponent<Rigidbody>();
                prb.linearVelocity = Vector3.zero; prb.position = pp + Vector3.up * 0.6f; prb.rotation = pr;
                bus.transform.SetPositionAndRotation(pp + Vector3.up * 0.6f, pr);
                float pt = 0f; while (pt < 8f) { pt += Time.deltaTime; prb.linearVelocity = Vector3.zero; yield return null; }
                foreach (var mode in new[] { CameraRig.Mode.Driver, CameraRig.Mode.Chase })
                {
                    if (rig != null) rig.SetMode(mode);
                    for (int k = 0; k < 30; k++) yield return null;
                    var sum = new double[recs.Length];
                    for (int f = 0; f < 60; f++) { yield return null; for (int k = 0; k < recs.Length; k++) sum[k] += recs[k].r.LastValue; }
                    var line = $"PERF {SessionConfig.RouteId} {pn} {mode}:";
                    for (int k = 0; k < recs.Length; k++) line += $" {recs[k].n} {(recs[k].n == "mainms" ? sum[k] / 60.0 / 1e6 : sum[k] / 60.0):0.0}";
                    Debug.Log(line);
                }
            }
            foreach (var (n2, r2) in recs) r2.Dispose();
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // TRAILER=1: the title screen's moving background, from the game's own world: four shots, the bus driving itself
        // (golden hour under the Nagpur metro, a tracking shot on the open road, a crane shot into the low sun, the town
        // after dark with every lamp lit), 30 frames a second of game time, written to Logs/title.webm
        if (System.Environment.GetEnvironmentVariable("TRAILER") == "1")
        {
            yield return Trailer(rig, road, ws);
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // DAYNIGHT=1: one place (DNAT=s, default a town street) from 17:15 to 19:45 every 15 minutes, driver and chase views:
        // the transition of the sky, the sun's shadows, the lamps, the windows and the traffic's head and tail lamps
        if (System.Environment.GetEnvironmentVariable("DAYNIGHT") == "1")
        {
            float dnS = float.TryParse(System.Environment.GetEnvironmentVariable("DNAT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float dv) ? dv : Mathf.Min(2125f, road.Length * 0.1f);
            road.PoseAt(dnS, road.LaneLateral(dnS, 1, 0), out var dp, out var dr);
            var drb = bus.GetComponent<Rigidbody>();
            drb.linearVelocity = Vector3.zero; drb.position = dp + Vector3.up * 0.6f; drb.rotation = dr;
            bus.transform.SetPositionAndRotation(dp + Vector3.up * 0.6f, dr);
            float dt0 = 0f; while (dt0 < 10f) { dt0 += Time.deltaTime; drb.linearVelocity = Vector3.zero; yield return null; }
            var gc = GameClock.Instance;
            // DNTIMES=05:15,06:00,...: these times instead (the morning: lamps off, walkers back)
            var times = new System.Collections.Generic.List<int>();
            string dnt = System.Environment.GetEnvironmentVariable("DNTIMES");
            if (!string.IsNullOrEmpty(dnt))
                foreach (var part in dnt.Split(','))
                {
                    var hm = part.Trim().Split(':');
                    if (hm.Length == 2 && int.TryParse(hm[0], out int hh) && int.TryParse(hm[1], out int mm)) times.Add(hh * 60 + mm);
                }
            if (times.Count == 0) for (int m0 = 17 * 60 + 15; m0 <= 19 * 60 + 45; m0 += 15) times.Add(m0);
            var walkersDn = FindAnyObjectByType<StreetWalkers>();
            var cityLampsDn = FindAnyObjectByType<CityStreetLights>();
            foreach (int m in times)
            {
                if (gc != null) { float skip = (m - gc.MinutesOfDay + 1440f) % 1440f; gc.Skip(skip); }
                for (int k = 0; k < 100; k++) { drb.linearVelocity = Vector3.zero; yield return null; }  // DayNight every 0.1 s, the walkers every 0.5 s
                yield return Snap(rig, $"dn{m / 60:00}{m % 60:00}");       // (Snap takes the driver's and the chase view)
                Debug.Log($"DAYNIGHT {m / 60:00}:{m % 60:00} sun {DayNight.SunElevation:0.0} deg, night {DayNight.IsNight}, lamps {DayNight.LampsOn}, " +
                          $"city lamps {(cityLampsDn != null && cityLampsDn.Lit)}, windows {DayNight.WindowGlow:0.00}, traffic lamps {VehicleLamps.Night}, " +
                          $"walkers {(walkersDn != null ? walkersDn.Count : -1)}/{(walkersDn != null ? walkersDn.Wanted : -1)}");
            }
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // UNDER=1: from the bus, looking up at what spans the road (the metro's deck, the flyovers) at UNDERAT=s,s,... - the
        // deck had been drawn without an underside and was invisible from below, "nothing on the pillars"
        if (System.Environment.GetEnvironmentVariable("UNDER") == "1")
        {
            var list = new System.Collections.Generic.List<float>();
            foreach (var part in (System.Environment.GetEnvironmentVariable("UNDERAT") ?? "1599,1643,2125,3420").Split(','))
                if (float.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float us)) list.Add(us);
            foreach (var cv in FindObjectsByType<Canvas>()) cv.gameObject.SetActive(false);
            foreach (float us in list)
            {
                if (us < 20f || us > road.Length - 20f) continue;
                road.PoseAt(us, road.LaneLateral(us, 1, 0), out var up0, out var ur);
                var urb = bus.GetComponent<Rigidbody>();
                urb.linearVelocity = Vector3.zero; urb.position = up0 + Vector3.up * 0.6f; urb.rotation = ur;
                bus.transform.SetPositionAndRotation(up0 + Vector3.up * 0.6f, ur);
                float ut = 0f; while (ut < 6f) { ut += Time.deltaTime; urb.linearVelocity = Vector3.zero; yield return null; }
                if (rig != null) rig.enabled = false;
                var cam = Camera.main;
                // the bus itself out of the picture (the eye is where its driver sits)
                var hiddenBus = new System.Collections.Generic.List<Renderer>();
                foreach (var br in bus.GetComponentsInChildren<Renderer>()) if (br.enabled) { br.enabled = false; hiddenBus.Add(br); }
                foreach (var (pitch, side, tag) in new[] { (-32f, 0f, "up"), (-14f, 0f, "ahead"), (-30f, 90f, "side") })
                {
                    var eye = bus.transform.TransformPoint(new Vector3(0f, 2.3f, 2.0f));
                    cam.transform.SetPositionAndRotation(eye, bus.transform.rotation * Quaternion.Euler(pitch, side, 0f));
                    cam.fieldOfView = 70f;
                    for (int k = 0; k < 6; k++) yield return null;
                    var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 2 };
                    cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes($"Logs/shots/under_{SessionConfig.RouteId}_{Mathf.RoundToInt(us)}_{tag}.png", tex.EncodeToPNG());
                    Destroy(tex); rt.Release();
                }
                foreach (var br in hiddenBus) if (br != null) br.enabled = true;
                if (rig != null) rig.enabled = true;
            }
            Debug.Log("UNDER: done");
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();
            yield break;
        }
        // KEYART=1: the key art (the game's own world at golden hour, the HUD off): the bus three-quarter front, low, a long
        // lens, at the scenic places of the route - its roundabouts, the expressway's gate, the open highway, the town
        if (System.Environment.GetEnvironmentVariable("KEYART") == "1")
        {
            var places = new System.Collections.Generic.List<float> { road.Length * 0.3f, road.Length * 0.55f };
            if (ws != null && ws.spec.roundabouts != null) foreach (var rbk in ws.spec.roundabouts) places.Add(rbk.x - WorldSpec.RoundHalf(rbk.y) - 25f);
            foreach (var tp in TollPlaza.All) places.Add(tp.S - 70f);
            if (ws != null && ws.spec.cityStart > 0f) places.Add(ws.spec.cityStart - 600f);
            foreach (var cv in FindObjectsByType<Canvas>()) cv.gameObject.SetActive(false);
            int n = 0;
            foreach (float kat in places)
            {
                if (kat < 60f || kat > road.Length - 60f) continue;
                road.PoseAt(kat, road.LaneLateral(kat, 1, 0), out var kp, out var kr);
                var krb = bus.GetComponent<Rigidbody>();
                krb.linearVelocity = Vector3.zero; krb.angularVelocity = Vector3.zero;
                krb.position = kp + Vector3.up * 0.6f; krb.rotation = kr;
                bus.transform.SetPositionAndRotation(kp + Vector3.up * 0.6f, kr);
                float kt = 0f;
                while (kt < 8f) { kt += Time.deltaTime; krb.linearVelocity = Vector3.zero; yield return null; }
                if (rig != null) rig.enabled = false;
                var cam = Camera.main;
                // on the carriageway ahead of the bus (no barrier in front): a low three-quarter hero shot and a higher one
                foreach (var (sideX, ahead, h, fov, tag) in new[] { (-0.9f, 16f, 1.35f, 34f, "a"), (3.0f, 24f, 2.8f, 30f, "b") })
                {
                    var front = bus.transform.TransformPoint(new Vector3(0f, 1.7f, 2.5f));
                    var eye = bus.transform.TransformPoint(new Vector3(sideX, h, 4.5f + ahead));
                    // something at the lens or between it and the bus: up and further ahead, else this view is left out
                    if (!KeyArtClear(eye, front)) eye = bus.transform.TransformPoint(new Vector3(sideX * 0.5f, h + 2.5f, 4.5f + ahead + 8f));
                    if (!KeyArtClear(eye, front)) { Debug.Log($"KEYART: {n}{tag} blocked, left out"); continue; }
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(front - eye));
                    cam.fieldOfView = fov;
                    for (int k = 0; k < 20; k++) yield return null;
                    foreach (var (w, hgt, suffix) in new[] { (2340, 1080, ""), (1200, 630, "_poster") })
                    {
                        var rt = new RenderTexture(w, hgt, 24) { antiAliasing = 4 };
                        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                        RenderTexture.active = rt;
                        var tex = new Texture2D(w, hgt, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, w, hgt), 0, 0); tex.Apply(); RenderTexture.active = null;
                        File.WriteAllBytes($"Logs/shots/keyart_{SessionConfig.RouteId}_{n}{tag}{suffix}.png", tex.EncodeToPNG());
                        Destroy(tex); rt.Release();
                    }
                }
                if (rig != null) rig.enabled = true;
                n++;
            }
            Debug.Log($"KEYART: {n} places");
            Debug.Log("PLAYSHOTS: done");
            UnityEditorBridge.Quit?.Invoke();   // (the key art had stayed in play mode until the chain's timeout)
            yield break;
        }
        // IX=1: the Samruddhi interchanges and toll plazas: the driver's view on the approach and pictures from above
        bool ix = System.Environment.GetEnvironmentVariable("IX") == "1";
        if (ix)
        {
            spots.Clear();
            foreach (var tp in TollPlaza.All) { Debug.Log($"IXSHOT toll {(tp.Entry ? "entry" : "exit")} at s={tp.S:F0}"); spots.Add((tp.S - 150f, "toll" + Mathf.RoundToInt(tp.S))); }
            if (ws != null && ws.spec.roundabouts != null)
                foreach (var rb in ws.spec.roundabouts) { Debug.Log($"IXSHOT roundabout at s={rb.x:F0}"); spots.Add((rb.x - WorldSpec.RoundHalf(rb.y) - 60f, "rb" + Mathf.RoundToInt(rb.x))); spots.Add((rb.x - 6f, "rbin" + Mathf.RoundToInt(rb.x))); }
        }
        bool vehiclesToo = System.Environment.GetEnvironmentVariable("NOVEH") != "1" && !ix;
        foreach (var (s, name) in spots)
        {
            // LANE=k: the lane to stand in (0 the kerb side, the highest the median side); default the kerb side
            int laneK = int.TryParse(System.Environment.GetEnvironmentVariable("LANE"), out int lk) ? lk : 0;
            road.PoseAt(s, road.LaneLateral(s, 1, laneK), out var p, out var r);
            var rb = bus.GetComponent<Rigidbody>();
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.position = p + Vector3.up * 0.6f; rb.rotation = r;
            bus.transform.SetPositionAndRotation(p + Vector3.up * 0.6f, r);
            float t = 0f;
            while (t < 9f) { t += Time.deltaTime; rb.linearVelocity = Vector3.zero; yield return null; }
            yield return Snap(rig, name);
            if (!string.IsNullOrEmpty(at)) yield return Aerial(rig, p, r, name);
            if (!string.IsNullOrEmpty(at) && System.Environment.GetEnvironmentVariable("TOP") == "1")
            {
                road.PoseAt(Mathf.Min(road.Length, s + 50f), 0f, out var tc, out var tr);
                yield return Overhead(rig, tc, tr, 140f, name + "_top");
            }
            if (ix)
            {
                float back = name.StartsWith("rbin") ? 6f : name.StartsWith("rb") ? 0f : 150f;
                if (name.StartsWith("rb") && !name.StartsWith("rbin") && ws != null) foreach (var rbt in ws.spec.roundabouts) if (name == "rb" + Mathf.RoundToInt(rbt.x)) back = WorldSpec.RoundHalf(rbt.y) + 60f;
                road.PoseAt(Mathf.Min(road.Length, s + back), 0f, out var c, out var cr);
                yield return Overhead(rig, c, cr, 420f, name + "_top");
                yield return Overhead(rig, c + cr * new Vector3(0f, 0f, -40f), cr, 160f, name + "_low");
            }
        }
        // every traffic vehicle on the road with its people (Occupants), photographed from the roadside in the game's own
        // light: the imported models, then the built-in shapes (car, truck, auto, bike, tractor, bus)
        var vehicles = new System.Collections.Generic.List<(string name, System.Func<GameObject> make)>();
        if (vehiclesToo) foreach (var m in Resources.LoadAll<GameObject>("Traffic"))
        {
            var mm = m;
            vehicles.Add((m.name, () => { var g = Instantiate(mm); TrafficFactory.Solidify(g); Occupants.Fill(g, mm.name, null, 0); return g; }));
        }
        var factory = FindAnyObjectByType<TrafficFactory>();
        if (factory != null && vehiclesToo)
        {
            factory.Init();
            foreach (var (type, mesh) in new[] { ("car", 0), ("car", 2), ("truck", 0), ("auto", 0), ("bike", 0), ("bike", 1), ("tractor", 0), ("bus", 0) })
            {
                var info = factory.types[type];
                var kitMesh = info.meshes[Mathf.Min(mesh, info.meshes.Length - 1)];
                int pick = mesh;
                vehicles.Add(($"kit_{kitMesh.name}_{pick}", () =>
                {
                    var g = new GameObject(kitMesh.name);
                    g.AddComponent<MeshFilter>().sharedMesh = kitMesh;
                    var glass = TrafficFactory.Glass();
                    g.AddComponent<MeshRenderer>().sharedMaterials = VehicleKit.HasGlass(kitMesh) && glass != null ? new[] { info.variants[0], glass } : new[] { info.variants[0] };
                    Occupants.Fill(g, kitMesh.name, factory.baseMaterial, pick);
                    return g;
                }));
            }
        }
        float ms = road.Length * 0.25f + 40f;
        foreach (var (vname, make) in vehicles)
        {
            road.PoseAt(ms, road.LaneLateral(ms, 1, 0), out var vp, out var vr);
            var inst = make();
            inst.transform.SetPositionAndRotation(vp, vr);
            float len = 4f;
            foreach (var rr in inst.GetComponentsInChildren<Renderer>()) len = Mathf.Max(len, rr.bounds.size.z, rr.bounds.size.x);
            float side = Mathf.Clamp(len * 0.85f, 4.5f, 10f);
            road.PoseAt(ms - len * 0.25f, road.LaneLateral(ms, 1, 0) - side, out var cp, out _);
            var cam = Camera.main;
            if (rig != null) rig.enabled = false;
            var eye = cp + Vector3.up * 1.9f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(vp + Vector3.up * 1.1f - eye));
            for (int k = 0; k < 30; k++) yield return null;
            var rt = new RenderTexture(960, 540, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Logs/shots/{prefix}_vehicle_{vname}.png", tex.EncodeToPNG());
            // and from behind, a little to the side and above (the tail lamps, the back panel, the number plate)
            var back = vp - (vr * Vector3.forward) * (len * 0.75f + 4.5f) - (vr * Vector3.right) * 2.2f + Vector3.up * 2.1f;
            cam.transform.SetPositionAndRotation(back, Quaternion.LookRotation(vp + Vector3.up * 1.0f - back));
            for (int k = 0; k < 4; k++) yield return null;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Logs/shots/{prefix}_vehicle_{vname}_rear.png", tex.EncodeToPNG());
            // and from the front, a little to the side, at a driver's height (as oncoming traffic is seen)
            var front = vp + (vr * Vector3.forward) * (len * 0.75f + 5f) - (vr * Vector3.right) * 2.6f + Vector3.up * 2.0f;
            cam.transform.SetPositionAndRotation(front, Quaternion.LookRotation(vp + Vector3.up * 1.1f - front));
            for (int k = 0; k < 4; k++) yield return null;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Logs/shots/{prefix}_vehicle_{vname}_front.png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(inst);
            if (rig != null) rig.enabled = true;
            ms += 30f;
        }
        Debug.Log("PLAYSHOTS: done");
        UnityEditorBridge.Quit?.Invoke();
    }

    void Put(Vector3 p, Quaternion r)
    {
        var rb = bus.GetComponent<Rigidbody>();
        rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
        rb.position = p + Vector3.up * 0.6f; rb.rotation = r;
        bus.transform.SetPositionAndRotation(p + Vector3.up * 0.6f, r);
    }

    IEnumerator Pin(float seconds)
    {
        var rb = bus.GetComponent<Rigidbody>();
        bool was = rb.isKinematic; rb.isKinematic = true;
        yield return new WaitForSeconds(seconds);
        rb.isKinematic = was;
    }

    IEnumerator Hold(float seconds)
    {
        var rb = bus.GetComponent<Rigidbody>();
        float t = 0f;
        while (t < seconds) { t += Time.deltaTime; rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f); rb.angularVelocity = Vector3.zero; yield return null; }
    }

    IEnumerator NavTest(CameraRig rig)
    {
        var road = FindAnyObjectByType<RoadPath>();
        var nav = Navigator.Instance;
        var mm = FindAnyObjectByType<Minimap>();
        Debug.Log($"NAVTEST: {StreetNet.All.Count} street networks");
        int shot = 0;
        foreach (var n in StreetNet.All)
        {
            int done = 0;
            for (int e = 0; e < n.EdgeCount && done < 2; e += 7)
            {
                if (n.edgeLen[e] < 30f || n.edgeKind[e] == 0) continue;
                n.PoseOn(e, n.edgeLen[e] * 0.5f, out var p, out var d);
                if (!road.ProjectNear(p, 400f, out float ps, out float pl)) continue;
                float gap = Mathf.Abs(pl) - road.HalfWidthAt(Mathf.Clamp(ps, 0f, road.Length));
                if (gap < 70f || gap > 220f) continue;
                var left = -Vector3.Cross(Vector3.up, d);
                Put(p + left * 1.6f, Quaternion.LookRotation(d));
                yield return Pin(6f);
                yield return Hold(3f);
                var b = nav != null ? nav.Best : null;
                Debug.Log($"NAVTEST {n.cityId}: on '{n.edgeName[e]}' {gap:0} m off the road; on any road {nav?.OnAnyRoad}, on ours {nav?.OnOurRoad}; "
                          + (b != null ? $"route {Navigator.Km(b.metres)}, {b.seconds / 60f:0.0} min, via streets {b.viaStreets} ({b.via}), {nav.Alternatives.Count} alternatives; next: {(nav.ManeuverIn >= 0f ? Navigator.Km(nav.ManeuverIn) : "-")} {nav.ManeuverText}; ETA {nav.Eta()} to {nav.TargetName}" : "NO ROUTE")
                          + $"; street traffic {(StreetTraffic.Instance != null ? StreetTraffic.Instance.Count : -1)}");
                if (mm != null) { mm.SendMessage("SetExpanded", true); for (int k = 0; k < 10; k++) yield return null; }
                yield return Snap(rig, $"nav{shot}");
                if (mm != null) mm.SendMessage("SetExpanded", false);
                yield return Aerial(rig, bus.transform.position, bus.transform.rotation, $"nav{shot}");
                shot++; done++;
            }
        }
        // back on our road facing the wrong way: the way round
        road.PoseAt(road.Length * 0.4f, road.LaneLateral(road.Length * 0.4f, 1, 0), out var rp, out var rr);
        Put(rp, rr * Quaternion.Euler(0f, 180f, 0f));
        yield return Hold(5f);
        if (nav != null) Debug.Log($"NAVTEST reversed on the road: route {(nav.Best != null ? Navigator.Km(nav.Best.metres) : "none")}; next: {nav.ManeuverText}");
    }

    IEnumerator HaltTest(CameraRig rig)
    {
        var road = FindAnyObjectByType<RoadPath>();
        var ws = FindAnyObjectByType<WorldStreamer>();
        var trip = FindAnyObjectByType<TripManager>();
        RoadsideSite site = null;
        if (ws != null && ws.spec.roadside != null) foreach (var st in ws.spec.roadside) if (st.kind == 3) { site = st; break; }
        if (site == null) { Debug.Log("HALTTEST: no hotel halt on this route"); yield break; }
        float s = site.s, e = road.HalfWidthAt(s) + 0.2f;
        road.PoseAt(s, site.side * (e + (RoadsideBuilder.HaltBayIn + RoadsideBuilder.HaltBayOut) * 0.5f), out var p, out var r);
        Put(p, r);
        yield return Pin(8f);                                     // the halt's chunk streams in round the bus
        yield return Hold(3f);
        if (trip != null) trip.DevSeat(16);
        yield return Hold(3f);
        Debug.Log($"HALTTEST: at {s:0} m, {(trip != null ? trip.OnBoard : 0)} on board");
        yield return Snap(rig, "halt_arrive");
        yield return Aerial(rig, p, r, "halt");
        var doors = bus.GetComponent<BusDoors>();
        if (doors != null && !doors.IsOpen) doors.Toggle();
        yield return Hold(12f);
        yield return Snap(rig, "halt_out");
        var halt = FindAnyObjectByType<HotelHalt>();
        if (halt != null) halt.SendMessage("DriverMeal");
        float t = 0f;
        while (t < 150f && !HaltLogged) { t += 1f; yield return Hold(1f); if (t == 20f) yield return Snap(rig, "halt_back"); }
        yield return Snap(rig, "halt_done");
        Debug.Log($"HALTTEST: finished after {t:0} s, complete {HaltLogged}, {(trip != null ? trip.OnBoard : 0)} on board");
    }

    static bool HaltLogged;
    void OnEnable() { Application.logMessageReceived += OnLog; }
    void OnDisable() { Application.logMessageReceived -= OnLog; }
    static void OnLog(string msg, string st, LogType type) { if (msg.StartsWith("HOTELHALT: complete")) HaltLogged = true; }

    /// <summary>A view from the side and above (60 m off, 22 m up) of the stretch around p: bridges, ramps, the median.</summary>
    IEnumerator Aerial(CameraRig rig, Vector3 p, Quaternion r, string name)
    {
        var cam = Camera.main;
        if (rig != null) rig.enabled = false;
        var eye = p + r * new Vector3(-60f, 22f, -25f);
        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(p + r * new Vector3(0f, 0f, 30f) - eye));
        for (int k = 0; k < 30; k++) yield return null;
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes($"Logs/shots/{prefix}_{name}_aerial.png", tex.EncodeToPNG());
        Destroy(tex); rt.Release();
        if (rig != null) rig.enabled = true;
    }

    /// <summary>A picture from straight above p (heading up the picture), from the given height.</summary>
    IEnumerator Overhead(CameraRig rig, Vector3 p, Quaternion r, float height, string name)
    {
        var cam = Camera.main;
        if (rig != null) rig.enabled = false;
        float far = cam.farClipPlane; cam.farClipPlane = Mathf.Max(far, height + 200f);
        var flat = Quaternion.Euler(0f, r.eulerAngles.y, 0f);
        cam.transform.SetPositionAndRotation(p + Vector3.up * height, flat * Quaternion.Euler(90f, 0f, 0f));
        float fov = cam.fieldOfView; cam.fieldOfView = 60f;
        for (int k = 0; k < 30; k++) yield return null;
        var rt = new RenderTexture(1280, 1280, 24);
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 1280, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 1280), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes($"Logs/shots/{prefix}_{name}.png", tex.EncodeToPNG());
        Destroy(tex); rt.Release();
        cam.fieldOfView = fov; cam.farClipPlane = far;
        if (rig != null) rig.enabled = true;
    }

    /// <summary>
    /// PERFCUT=1: at the town and on the open road, in the driver's view, each kind of thing switched off in turn and the
    /// triangles, set-pass calls and shadow casters it took (PERFCUT lines): the mirrors, the sun's shadows, the terrain's
    /// trees, the terrain itself, the far hills, and the 14 heaviest kinds of mesh by name within 1.2 km of the bus.
    /// </summary>
    IEnumerator PerfCut(CameraRig rig, RoadPath road)
    {
        var recT = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
        var recS = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
        var recC = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Shadow Casters Count");
        var m = new float[3];
        IEnumerator Measure()
        {
            for (int k = 0; k < 8; k++) yield return null;
            double t = 0, sp = 0, c = 0;
            for (int f = 0; f < 12; f++) { yield return null; t += recT.LastValue; sp += recS.LastValue; c += recC.LastValue; }
            m[0] = (float)(t / 12); m[1] = (float)(sp / 12); m[2] = (float)(c / 12);
        }
        var where = new System.Collections.Generic.List<(float s, string n)> { (Mathf.Min(900f, road.Length * 0.05f), "town"), (road.Length * 0.4f, "open") };
        foreach (var (ps, pn) in where)
        {
            road.PoseAt(ps, road.LaneLateral(ps, 1, 0), out var pp, out var pr);
            var prb = bus.GetComponent<Rigidbody>();
            prb.linearVelocity = Vector3.zero; prb.position = pp + Vector3.up * 0.6f; prb.rotation = pr;
            bus.transform.SetPositionAndRotation(pp + Vector3.up * 0.6f, pr);
            float pt = 0f; while (pt < 8f) { pt += Time.deltaTime; prb.linearVelocity = Vector3.zero; yield return null; }
            if (rig != null) rig.SetMode(CameraRig.Mode.Driver);
            // the player's camera into a texture while measuring: in a windowless editor only cameras with a texture are
            // drawn (the first PERFCUT had measured the mirrors alone)
            var mainCam = Camera.main;
            var mainRt = new RenderTexture(1600, 740, 24);
            if (mainCam != null) mainCam.targetTexture = mainRt;
            for (int k = 0; k < 30; k++) yield return null;
            yield return Measure();
            float bt = m[0], bs = m[1], bc = m[2];
            Debug.Log($"PERFCUT {pn} everything: tris {bt:0} setpass {bs:0} casters {bc:0}");
            var cats = new System.Collections.Generic.List<(string name, System.Action off, System.Action on)>();
            bool mir = GameSettings.Mirrors;
            cats.Add(("mirrors", () => GameSettings.Mirrors = false, () => GameSettings.Mirrors = mir));
            Light sun = null; foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.shadows != LightShadows.None) sun = l;
            var sunShadows = sun != null ? sun.shadows : LightShadows.None;
            if (sun != null) cats.Add(("sun shadows", () => sun.shadows = LightShadows.None, () => sun.shadows = sunShadows));
            cats.Add(("terrain trees+grass", () => { foreach (var t in Terrain.activeTerrains) t.drawTreesAndFoliage = false; }, () => { foreach (var t in Terrain.activeTerrains) t.drawTreesAndFoliage = true; }));
            cats.Add(("terrain surface", () => { foreach (var t in Terrain.activeTerrains) t.drawHeightmap = false; }, () => { foreach (var t in Terrain.activeTerrains) t.drawHeightmap = true; }));
            // the heaviest kinds of mesh by name within 1.2 km (not the player's bus), by their meshes' triangles
            var byName = new System.Collections.Generic.Dictionary<string, (long tris, System.Collections.Generic.List<Renderer> rs)>();
            var busRoot = bus.transform;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(busRoot)) continue;
                if ((r.bounds.center - pp).sqrMagnitude > 1200f * 1200f) continue;
                Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null;
                if (mesh == null) continue;
                long tri = 0; for (int sm = 0; sm < mesh.subMeshCount; sm++) tri += (long)mesh.GetIndexCount(sm) / 3;
                string key = r.gameObject.layer == FarTerrain.Layer ? "far hills" : r.name;
                if (!byName.TryGetValue(key, out var e)) e = (0, new System.Collections.Generic.List<Renderer>());
                e.rs.Add(r); byName[key] = (e.tris + tri, e.rs);
            }
            var top = new System.Collections.Generic.List<(string, long, System.Collections.Generic.List<Renderer>)>();
            foreach (var kv in byName) top.Add((kv.Key, kv.Value.tris, kv.Value.rs));
            top.Sort((x, y) => y.Item2.CompareTo(x.Item2));
            for (int k = 0; k < Mathf.Min(14, top.Count); k++)
            {
                var (nm, tris, rs) = top[k];
                cats.Add(($"'{nm}' x{rs.Count} ({tris / 1000}k mesh tris)", () => { foreach (var r in rs) if (r != null) r.enabled = false; }, () => { foreach (var r in rs) if (r != null) r.enabled = true; }));
            }
            var bus2 = new System.Collections.Generic.List<Renderer>(busRoot.GetComponentsInChildren<Renderer>());
            var bus2Was = new System.Collections.Generic.List<bool>();
            foreach (var r in bus2) bus2Was.Add(r.enabled);
            cats.Add(($"the player's bus and cab x{bus2.Count}", () => { foreach (var r in bus2) r.enabled = false; }, () => { for (int i = 0; i < bus2.Count; i++) if (bus2[i] != null) bus2[i].enabled = bus2Was[i]; }));
            foreach (var (name, off, on) in cats)
            {
                off();
                yield return Measure();
                on();
                Debug.Log($"PERFCUT {pn} {name}: tris -{bt - m[0]:0} setpass -{bs - m[1]:0} casters -{bc - m[2]:0}");
            }
            yield return Measure();
            Debug.Log($"PERFCUT {pn} everything again: tris {m[0]:0} setpass {m[1]:0} casters {m[2]:0}");
            if (mainCam != null) mainCam.targetTexture = null;
            mainRt.Release();
        }
        recT.Dispose(); recS.Dispose(); recC.Dispose();
    }

    // ------------------------------------------------------------------ the title video

    IEnumerator Trailer(CameraRig rig, RoadPath road, WorldStreamer ws)
    {
        const int W = 1536, H = 720, Fps = 30;
        string path = Path.GetFullPath("Logs/title.webm");
        if (File.Exists(path)) File.Delete(path);
        if (UnityEditorBridge.BeginVideo == null || !UnityEditorBridge.BeginVideo(path, W, H, Fps)) { Debug.Log("TRAILER: no encoder"); yield break; }
        foreach (var cv in FindObjectsByType<Canvas>()) cv.gameObject.SetActive(false);
        if (rig != null) rig.enabled = false;
        // the look at its best for the recording (Ultra's distances, the full resolution), put back after
        float lodWas = QualitySettings.lodBias;
        QualitySettings.lodBias = 1.3f;
        foreach (var t in Terrain.activeTerrains) { t.heightmapPixelError = 6f; t.treeDistance = 300f; t.detailObjectDistance = 130f; t.detailObjectDensity = 1f; t.treeMaximumFullLODCount = 200; }
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        float scaleWas = rp != null ? rp.renderScale : 1f;
        if (rp != null) rp.renderScale = 1f;
        var cam = Camera.main;
        float fovWas = cam.fieldOfView;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        var frame = new Texture2D(W, H, TextureFormat.RGBA32, false);
        var brb = bus.GetComponent<Rigidbody>();
        int total = 0;
        // (s along the road, km/h, minutes of the day, camera kind, frames)
        float town = Mathf.Min(1450f, road.Length * 0.07f);
        var shots = new (float s, float kmh, int minute, int kind, int frames)[]
        {
            (town, 32f, 16 * 60 + 55, 0, 170),                       // under the metro, the bus coming at a low camera (sun ~7 deg)
            (road.Length * 0.42f, 62f, 17 * 60 + 8, 1, 170),           // alongside at wheel height, trees rushing past (~4 deg)
            (road.Length * 0.55f, 62f, 17 * 60 + 22, 2, 170),          // a crane shot behind it, into the setting sun (~2 deg)
            (road.Length - 1100f, 30f, 19 * 60 + 10, 3, 190),          // the town after dark: lamps, windows, traffic lights
        };
        for (int si = 0; si < shots.Length; si++)
        {
            var (s0, kmh, minute, kind, frames) = shots[si];
            Time.captureFramerate = 0;
            var gc = GameClock.Instance;
            if (gc != null) gc.Skip((minute - gc.MinutesOfDay + 1440f) % 1440f);
            road.PoseAt(s0, road.LaneLateral(s0, 1, 0), out var p0, out var r0);
            brb.isKinematic = true;
            bus.transform.SetPositionAndRotation(p0 + Vector3.up * 0.6f, r0);
            brb.position = p0 + Vector3.up * 0.6f; brb.rotation = r0;
            float wait = 0f; while (wait < 9f) { wait += Time.unscaledDeltaTime; yield return null; }    // the land streams in
            brb.isKinematic = false;
            brb.linearVelocity = bus.transform.forward * kmh / 3.6f;
            bus.SelectLever('D');
            BusInput.AutoPilot = true;
            Time.captureFramerate = Fps;
            Vector3 camPos = Vector3.zero; bool first = true;
            for (int f = 0; f < frames; f++)
            {
                // drive: keep the lane (pure pursuit), hold the speed
                road.Project(bus.transform.position, out float sb, out _);
                float look = 12f + bus.SpeedKmh / 3.6f * 0.9f;
                road.PoseAt(sb + look, road.LaneLateral(sb + look, 1, 0), out var target, out _);
                var local = bus.transform.InverseTransformPoint(target);
                float curv = 2f * local.x / Mathf.Max(1f, local.sqrMagnitude);
                float maxA = Mathf.Lerp(bus.maxSteerLow, bus.maxSteerHigh, Mathf.Clamp01(bus.SpeedKmh / bus.steerHighSpeedKmh));
                BusInput.AutoSteer = Mathf.Clamp(Mathf.Atan(curv * 6.3f) * Mathf.Rad2Deg / Mathf.Max(1f, maxA), -1f, 1f);
                BusInput.AutoThrottle = bus.SpeedKmh < kmh - 3f ? 0.7f : 0.12f;
                BusInput.AutoBrake = bus.SpeedKmh > kmh + 6f ? 0.25f : 0f;
                // the camera
                float u = f / (float)(frames - 1);
                var bt = bus.transform;
                Vector3 want, aim; float fov;
                switch (kind)
                {
                    case 0:   // low, ahead and a little to the right of the lane, the bus closing in
                        want = bt.TransformPoint(new Vector3(-2.2f, 1.0f, Mathf.Lerp(26f, 11f, u)));
                        aim = bt.TransformPoint(new Vector3(0f, 2.1f, 3f)); fov = 38f; break;
                    case 1:   // alongside, at wheel height, a little ahead of the middle
                        want = bt.TransformPoint(new Vector3(8.5f, 1.6f, Mathf.Lerp(7f, 2.5f, u)));      // (wider: the whole bus)
                        aim = bt.TransformPoint(new Vector3(0f, 1.6f, Mathf.Lerp(1.5f, -1f, u))); fov = 50f; break;
                    case 2:   // behind and above, rising: the bus heading into the sunset
                        want = bt.TransformPoint(new Vector3(-3f, Mathf.Lerp(9f, 15f, u), -Mathf.Lerp(18f, 26f, u)));
                        aim = bt.TransformPoint(new Vector3(0f, 0f, 35f)); fov = 46f; break;
                    default:  // night: a low front three-quarter, the headlights towards the lens
                        want = bt.TransformPoint(new Vector3(-3.4f, 1.3f, Mathf.Lerp(20f, 10f, u)));
                        aim = bt.TransformPoint(new Vector3(0.4f, 1.9f, 2f)); fov = 40f; break;
                }
                camPos = first ? want : Vector3.Lerp(camPos, want, 0.25f);
                first = false;
                cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(aim - camPos));
                cam.fieldOfView = fov;
                yield return null;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                RenderTexture.active = rt;
                frame.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = null;
                // a dip to black at the start and the end, so the loop's seam is a fade, not a jump
                int edge = Mathf.Min(f, frames - 1 - f);
                bool fadeIn = si == 0 && f < 15, fadeOut = si == shots.Length - 1 && frames - 1 - f < 15;
                if (fadeIn || fadeOut)
                {
                    float k = (fadeIn ? f : frames - 1 - f) / 15f;
                    var px = frame.GetPixels32();
                    for (int i = 0; i < px.Length; i++) { var c = px[i]; px[i] = new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255); }
                    frame.SetPixels32(px);
                }
                frame.Apply(false);
                UnityEditorBridge.AddFrame?.Invoke(frame);
                // a still of each shot for review (the clip itself cannot be looked at here)
                if (f == frames / 2) File.WriteAllBytes($"Logs/shots/trailer_{si}.png", frame.EncodeToPNG());
                total++;
            }
            BusInput.AutoPilot = false;
            Debug.Log($"TRAILER: shot {si} ({kind}) at s={s0:0}, {frames} frames, sun {DayNight.SunElevation:0.0} deg");
        }
        Time.captureFramerate = 0;
        UnityEditorBridge.EndVideo?.Invoke();
        if (rp != null) rp.renderScale = scaleWas;
        QualitySettings.lodBias = lodWas;
        cam.fieldOfView = fovWas;
        rt.Release(); Destroy(frame);
        Debug.Log($"TRAILER: {total} frames, {(File.Exists(path) ? new FileInfo(path).Length / 1024 : -1)} KB -> {path}");
    }

    IEnumerator Snap(CameraRig rig, string name)
    {
        foreach (var mode in new[] { CameraRig.Mode.Driver, CameraRig.Mode.Chase })
        {
            if (rig != null) rig.SetMode(mode);
            for (int k = 0; k < 40; k++) yield return null;     // (no WaitForEndOfFrame: it never comes in a windowless editor)
            var cam = Camera.main;
            // draw the HUD into the picture too: overlay canvases render through the camera for this frame
            var moved = new System.Collections.Generic.List<Canvas>();
            foreach (var cv in FindObjectsByType<Canvas>())
                if (cv.isRootCanvas && cv.renderMode == RenderMode.ScreenSpaceOverlay) { cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = cam; cv.planeDistance = 0.5f; moved.Add(cv); }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1280, 720, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes($"Logs/shots/{prefix}_{name}_{(mode == CameraRig.Mode.Driver ? "driver" : "chase")}.png", tex.EncodeToPNG());
            Destroy(tex); rt.Release();
            foreach (var cv in moved) { cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.worldCamera = null; }
        }
    }

    /// <summary>A key-art camera at `eye` looking at `target` sees it: nothing within 1.5 m of the lens, nothing (but the
    /// bus) on the line to it, and no wall filling a side of the frame (rays across the view, 7 m).</summary>
    bool KeyArtClear(Vector3 eye, Vector3 target)
    {
        if (Physics.CheckSphere(eye, 1.5f, ~0, QueryTriggerInteraction.Ignore)) return false;
        var to = target - eye;
        foreach (var hit in Physics.RaycastAll(eye, to.normalized, to.magnitude - 1f, ~0, QueryTriggerInteraction.Ignore))
            if (bus == null || !hit.transform.IsChildOf(bus.transform)) return false;
        var rot = Quaternion.LookRotation(to);
        int near = 0;
        foreach (float yaw in new[] { -24f, -12f, 12f, 24f })
            foreach (float pitch in new[] { -6f, 6f })
                if (Physics.Raycast(eye, rot * Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward, out var h, 7f, ~0, QueryTriggerInteraction.Ignore)
                    && (bus == null || !h.transform.IsChildOf(bus.transform))) near++;
        return near <= 1;
    }
}
