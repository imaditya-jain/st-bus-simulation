using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Check pictures of the graphics effects, started by the editor's PlayShotsRunner:
///   GFX=all | GFX=day,night,rain...   which pictures (the names in Plan below)
///   PRESET=Ultra | High | Medium | Low   the graphics preset (High when not given)
///   OFF=Fog,Shadows...   effects switched off, to see a picture with and without one
///   TAG=x   put in the file names
/// The bus is put on the road at each place, the hour and the weather are set, the streamed world is given time to build,
/// and the picture is saved to Logs/shots/gfx_*; what the lighting and the effects were doing is logged beside it.
/// </summary>
public class GfxShots : MonoBehaviour
{
    struct Shot { public string name, view; public float s, hour, kmh; public WeatherKind sky; }

    BusController bus;
    Rigidbody body;
    RoadPath road;
    CameraRig rig;
    WorldStreamer ws;

    static string Env(string n) => System.Environment.GetEnvironmentVariable(n) ?? "";

    IEnumerator Start()
    {
        Directory.CreateDirectory("Logs/shots");
        AudioListener.volume = 0f;
        QualitySettings.vSyncCount = 0;
        bus = FindAnyObjectByType<BusController>(); road = FindAnyObjectByType<RoadPath>(); rig = FindAnyObjectByType<CameraRig>(); ws = FindAnyObjectByType<WorldStreamer>();
        body = bus.GetComponent<Rigidbody>();
        GameSettings.EnsureLoaded();
        var preset = System.Enum.TryParse(Env("PRESET"), true, out GameSettings.Preset p) ? p : GameSettings.Preset.High;
        GameSettings.SetGraphics(preset);
        for (int e = 0; e < GameSettings.Effects.Length; e++) GameSettings.SetEffect((GameSettings.Effect)e, 0);
        foreach (var off in Env("OFF").Split(',')) if (System.Enum.TryParse(off.Trim(), true, out GameSettings.Effect fx)) GameSettings.SetEffect(fx, 1);
        yield return new WaitForSeconds(4f);
        var duty = FindAnyObjectByType<TripMissions>();
        if (duty != null) duty.SendMessage("CloseBoard", SendMessageOptions.DontRequireReceiver);

        var wanted = new HashSet<string>(Env("GFX").ToLowerInvariant().Split(','));
        foreach (var shot in Plan())
        {
            if (!wanted.Contains("all") && !wanted.Contains(shot.name)) continue;
            yield return Take(shot, preset);
        }
        Debug.Log("GFXSHOTS: done");
        UnityEditorBridge.Quit?.Invoke();
    }

    List<Shot> Plan()
    {
        var spec = ws.spec; float L = road.Length;
        float open = spec.cityStart > 0f ? Mathf.Lerp(spec.cityStart, spec.cityEnd, 0.42f) : L * 0.4f, town = Mathf.Min(600f, L * 0.1f);
        float river = -1f, trees = open, dhaba = open, bend = open;
        foreach (var b in spec.bridges) if (b.Water && (river < 0f || b.kind == "river" && b.s1 - b.s0 > 60f)) { river = b.s0; if (b.s1 - b.s0 > 60f) break; }
        for (float s = spec.cityStart + 100f; s < spec.cityEnd - 100f; s += 25f) if (spec.Zone(s, 1) == 2 && spec.Zone(s + 50f, -1) == 2) { trees = s; break; }
        foreach (float d in spec.dhabas) if (d > spec.cityStart) { dhaba = d - 45f; break; }
        float most = 0f;
        for (float s = spec.cityStart + 150f; s < spec.cityEnd - 150f; s += 10f)
        {
            if (spec.BridgeAt(s, 60f) != null) continue;
            float a = Vector3.Angle(ws.Geo.Tangent(ws.Geo.Index(s)), ws.Geo.Tangent(ws.Geo.Index(s + 40f)));
            if (a > most) { most = a; bend = s - 15f; }
        }
        Debug.Log($"GFXSHOTS: effects running: {GfxDirector.Instance != null}; {spec.routeId} length {L:0}, open {open:0}, town {town:0}, river {river:0}, trees {trees:0}, dhaba {dhaba:0}, bend {bend:0}");
        var list = new List<Shot>
        {
            new Shot { name = "day", s = open, hour = 12.5f, view = "chase" },
            new Shot { name = "morning", s = trees, hour = 7.3f, view = "chase" },
            new Shot { name = "golden", s = open + 60f, hour = 17.15f, view = "chase" },
            new Shot { name = "town", s = town, hour = 10.5f, view = "chase" },
            new Shot { name = "townnight", s = town, hour = 20.5f, view = "chase" },
            new Shot { name = "night", s = open, hour = 21f, view = "chase" },
            new Shot { name = "driver", s = open, hour = 9.5f, view = "driver" },
            new Shot { name = "drivernight", s = bend, hour = 21f, view = "driver" },
            new Shot { name = "ground", s = open + 20f, hour = 9f, view = "verge" },
            new Shot { name = "groundlow", s = open + 20f, hour = 16.5f, view = "soil" },
            new Shot { name = "roadside", s = bend, hour = 15.5f, view = "edge" },
            new Shot { name = "dhaba", s = dhaba, hour = 18.1f, view = "chase" },
            new Shot { name = "rain", s = open, hour = 14f, view = "chase", sky = WeatherKind.HeavyRain, kmh = 45f },
            new Shot { name = "raintown", s = town, hour = 19.7f, view = "chase", sky = WeatherKind.Rain },
            new Shot { name = "rainground", s = open + 20f, hour = 11f, view = "verge", sky = WeatherKind.Rain },
            new Shot { name = "fast", s = open - 60f, hour = 11f, view = "chase", kmh = 78f },
            new Shot { name = "rays", s = trees, hour = 17.1f, view = "sun" },
            new Shot { name = "rays2", s = trees, hour = 17.1f, view = "sun" },          // a second later: what moved is the wind
            new Shot { name = "raystown", s = town, hour = 7.4f, view = "sun" },
            // close to the road behind the bus, where a wet road mirrors and dust hangs
            new Shot { name = "mirror", s = town, hour = 19.7f, view = "low", sky = WeatherKind.HeavyRain },
            new Shot { name = "mirrorday", s = town, hour = 16.5f, view = "low", sky = WeatherKind.HeavyRain },
            new Shot { name = "dustlow", s = open - 20f, hour = 16f, view = "dustlow", kmh = 45f },
            new Shot { name = "dust", s = open - 20f, hour = 16f, view = "dust", kmh = 30f },
        };
        // the menu's key art (Resources/UI/KeyArt): the bus three-quarter front, low, a long lens; morning and evening of each
        // place, the better lit one is kept
        foreach (var (tag, at) in new[] { ("open", open), ("trees", trees), ("town", town), ("bend", bend), ("river", river > 0f ? river - 10f : -1f) })
        {
            if (at < 60f) continue;
            list.Add(new Shot { name = "art_" + tag + "_am", s = at, hour = 7.6f, view = "hero" });
            list.Add(new Shot { name = "art_" + tag + "_pm", s = at, hour = 16.95f, view = "hero" });
        }
        if (river > 0f)
        {
            list.Add(new Shot { name = "river", s = river, hour = 9.5f, view = "bank" });
            list.Add(new Shot { name = "riverdusk", s = river, hour = 17.45f, view = "bank" });
        }
        return list;
    }

    IEnumerator Take(Shot shot, GameSettings.Preset preset)
    {
        var clock = GameClock.Instance;
        if (clock != null) clock.Skip(Mathf.Repeat(shot.hour * 60f - clock.MinutesOfDay, 1440f));
        if (WeatherSystem.Instance != null) WeatherSystem.Instance.Change(shot.sky, true);
        var wet = FindAnyObjectByType<WetWorld>(); if (wet != null) wet.Settle();
        if (rig != null) { rig.enabled = true; rig.SetMode(shot.view == "driver" ? CameraRig.Mode.Driver : CameraRig.Mode.Chase); }
        bool off = shot.view == "dust" || shot.view == "dustlow";                                       // two wheels on the earth
        float lateral = road.LaneLateral(shot.s, 1, 0) - (off ? 3.4f : 0f);
        Put(shot.s, lateral);
        // the streamed world and the eased light catch up
        for (float t = 0f; t < 7f; t += Time.deltaTime) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; if (clock != null) clock.Skip(Mathf.Repeat(shot.hour * 60f - clock.MinutesOfDay + 720f, 1440f) - 720f); yield return null; }
        if (shot.kmh > 0f)
        {
            Put(shot.s, lateral);
            float v = shot.kmh / 3.6f;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime) { road.PoseAt(shot.s + v * t, lateral, out _, out var way); body.linearVelocity = way * Vector3.forward * v + Vector3.up * body.linearVelocity.y; yield return null; }
        }
        // the headlights as a driver has them (a bus standing still keeps them off by itself)
        var lamps = bus.GetComponentInChildren<BusLights>(); bool wanted = shot.hour > 18.2f || shot.hour < 6.4f || shot.sky != WeatherKind.Clear;
        if (lamps != null && lamps.On != wanted) { lamps.Toggle(); for (int k = 0; k < 8; k++) yield return null; }
        var cam = Camera.main;
        if (shot.view == "bank" || shot.view == "verge" || shot.view == "soil" || shot.view == "edge" || shot.view == "sun" || shot.view == "low" || shot.view == "dustlow" || shot.view == "hero")
        {
            if (rig != null) rig.enabled = false;
            road.PoseAt(shot.s, 0f, out var at, out var way);
            var g = ws.Geo; int i = g.Index(shot.s); Vector3 eye, look;
            if (shot.view == "bank")
            {
                // beside the bridge, low over the water, looking along the river's far bank and the bridge
                float side = ws.Field.PavedHalf(i, 1f) + 14f;
                eye = at + way * new Vector3(side, 0f, 6f); look = at + way * new Vector3(side * 0.25f, -3.5f, 45f);
                eye.y = Mathf.Max(eye.y - 2.2f, Ground(eye) + 1.7f);
            }
            else if (shot.view == "sun")
            {
                var to = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : way * Vector3.forward;
                eye = at + Vector3.up * 2.2f; look = eye + new Vector3(to.x, to.y * 0.6f, to.z) * 50f;
            }
            else if (shot.view == "hero")
            {
                var b = bus.transform;
                eye = b.TransformPoint(new Vector3(2.6f, 0f, 19f)); eye.y = b.position.y + 1.5f;
                look = b.TransformPoint(new Vector3(0.9f, 2.1f, 0f));
                cam.fieldOfView = 34f;
            }
            else if (shot.view == "low" || shot.view == "dustlow")
            {
                var b = bus.transform; bool wetRoad = shot.view == "low";
                eye = b.position + b.rotation * new Vector3(wetRoad ? 3.2f : 5f, 0f, wetRoad ? -19f : -17f); eye.y = b.position.y + (wetRoad ? 1.0f : 1.6f);
                look = b.position + b.rotation * new Vector3(0.8f, wetRoad ? 1.1f : 1.4f, 6f);
            }
            else if (shot.view == "edge") { eye = at + way * new Vector3(-g.outer[i] + 0.7f, 0.75f, 2f); look = at + way * new Vector3(-g.outer[i] - 0.6f, 0.1f, 9f); }
            else
            {
                float x = ws.Field.PavedHalf(i, 1f) + 4.5f;
                eye = at + way * new Vector3(x, 0f, 0f); eye.y = Ground(eye) + (shot.view == "soil" ? 0.8f : 1.5f);
                look = at + way * new Vector3(x + 4f, 0f, 14f); look.y = Ground(look);
            }
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            for (float t = 0f; t < (shot.kmh > 0f ? 0.2f : 2.5f); t += Time.deltaTime) { if (shot.kmh <= 0f) body.linearVelocity = Vector3.zero; yield return null; }
        }
        // nothing draws by itself in a windowless editor: every camera is drawn by hand, mirrors before the player's view
        bool art = shot.view == "hero";
        var rt = new RenderTexture(art ? 1920 : 1600, art ? 886 : 740, 24, RenderTextureFormat.ARGB32) { antiAliasing = art ? 4 : 1 };
        // drawn at the very end of LateUpdate: grass, raised ground, stones, leaves and the verge's plants hand themselves in
        // during LateUpdate, for that frame only (drawn any earlier, the picture had none of them)
        var late = gameObject.GetComponent<LateShot>(); if (late == null) late = gameObject.AddComponent<LateShot>();
        for (int k = 0; k < 3; k++)
        {
            bool taken = false;
            late.Now = () =>
            {
                var cams = new List<Camera>(Camera.allCameras);
                cams.Sort((a, b) => a.depth.CompareTo(b.depth));
                foreach (var c in cams) if (c != cam && c.targetTexture != null && c.isActiveAndEnabled) c.Render();
                var was = cam.targetTexture;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = was;
                taken = true;
            };
            while (!taken) yield return null;
        }
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = null;
        string file = $"Logs/shots/gfx_{shot.name}_{preset}{(Env("TAG").Length > 0 ? "_" + Env("TAG") : "")}.png";
        File.WriteAllBytes(file, tex.EncodeToPNG());
        var up = new Color[1]; RenderSettings.ambientProbe.Evaluate(new[] { Vector3.up }, up);
        var px = tex.GetPixels32(); double sum = 0; int white = 0, black = 0;
        for (int k = 0; k < px.Length; k += 7) { float y = px[k].r * 0.2126f + px[k].g * 0.7152f + px[k].b * 0.0722f; sum += y; if (y > 250f) white++; if (y < 4f) black++; }
        int n = (px.Length + 6) / 7;
        Debug.Log($"GFXSHOTS: {file}  mean {sum / n:0} white {100f * white / n:0.0}% black {100f * black / n:0.0}%  sun {DayNight.SunElevation:0.0}  sky light up {up[0]}  ambient {RenderSettings.ambientMode} x{RenderSettings.ambientIntensity:0.00} " +
                  $"reflection {(RenderSettings.customReflectionTexture != null ? RenderSettings.customReflectionTexture.name : "-")} x{RenderSettings.reflectionIntensity:0.00}  mist {VolumetricFog.Density:0.0000}  wet {WetWorld.Wet:0.00}/{WetWorld.Puddles:0.00}  golden {Gfx.Golden:0.00} rays {SunShafts.Strength:0.00}  near water {PlanarReflection.NearWater:0.00}  {QualitySettings.activeColorSpace}");
        Destroy(tex); rt.Release(); Destroy(rt);
        if (rig != null) rig.enabled = true;
    }

    void Put(float s, float lateral)
    {
        road.PoseAt(s, lateral, out var p, out var r);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = p + Vector3.up * 0.5f; body.rotation = r; bus.transform.SetPositionAndRotation(p + Vector3.up * 0.5f, r);
    }

    static float Ground(Vector3 at)
    {
        foreach (var t in Terrain.activeTerrains)
        {
            var o = t.transform.position; var size = t.terrainData.size;
            if (at.x >= o.x && at.x < o.x + size.x && at.z >= o.z && at.z < o.z + size.z) return o.y + t.SampleHeight(at);
        }
        return at.y;
    }
}

/// <summary>Runs one job after everything else in LateUpdate (for GfxShots' pictures).</summary>
[DefaultExecutionOrder(32000)]
public class LateShot : MonoBehaviour
{
    public System.Action Now;
    void LateUpdate() { var job = Now; Now = null; job?.Invoke(); }
}
