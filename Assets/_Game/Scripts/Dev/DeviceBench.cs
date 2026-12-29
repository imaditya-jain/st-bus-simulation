using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// The phone's own GPU / CPU breakdown of a frame (GPUCUT), for the frame-rate work. With a file named "perfcut" in the
/// game's files folder (adb push perfcut /sdcard/Android/data/com.stbussim.game/files/perfcut), 15 s into a trip each
/// kind of thing is switched off in turn and the GPU and CPU frame times (FrameTimingManager) are logged against the full
/// frame, each averaged over 90 frames after a 1.5 s settle:
///   GPUCUT base: gpu 25.0 ms, cpu 14.0 ms (High, scale 0.90, 2340x1080)
///   GPUCUT post-processing off: gpu 21.0 ms (-4.0), cpu 13.8 ms (-0.2)
/// Auto quality is paused and the preset's own settings are restored for the run; everything is put back after, and the
/// file is deleted, so it runs once per push. Costs nothing without the file.
/// </summary>
public class DeviceBench : MonoBehaviour
{
    static bool running;
    static string Flag => Path.Combine(Application.persistentDataPath, "perfcut");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => TryStart();
        TryStart();
    }

    static void TryStart()
    {
        try
        {
            if (running || !File.Exists(Flag) || FindAnyObjectByType<BusController>() == null) return;
        }
        catch (Exception) { return; }
        running = true;
        new GameObject("DeviceBench").AddComponent<DeviceBench>();
    }

    readonly FrameTiming[] ft = new FrameTiming[1];
    double gpu, cpu;

    IEnumerator Measure()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        double g = 0, c = 0; int n = 0;
        for (int f = 0; f < 90; f++)
        {
            yield return null;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) == 0) continue;
            var t = ft[0];
            double cc = Math.Max(t.cpuMainThreadFrameTime - t.cpuMainThreadPresentWaitTime, t.cpuRenderThreadFrameTime);
            if (cc <= 0) continue;
            g += t.gpuFrameTime; c += cc; n++;
        }
        gpu = n > 0 ? g / n : 0; cpu = n > 0 ? c / n : 0;
    }

    static List<(Renderer r, bool on)> Renderers(GameObject root)
    {
        var list = new List<(Renderer, bool)>();
        if (root == null) return list;
        foreach (var r in root.GetComponentsInChildren<Renderer>(false)) if (r != null) list.Add((r, r.enabled));
        return list;
    }

    IEnumerator Start()
    {
        Debug.Log("GPUCUT: starting in 15 s (drive or stand, the bench measures whatever is in view)");
        yield return new WaitForSecondsRealtime(15f);
        bool auto = GameSettings.AutoQuality;
        GameSettings.AutoQuality = false;
        GameSettings.SetGraphics(GameSettings.Graphics);              // the preset's own settings: auto quality's steps undone
        var cam = Camera.main;
        var camData = cam != null ? cam.GetUniversalAdditionalCameraData() : null;

        var cats = new List<(string name, Action off, Action on)>
        {
            ("render scale 0.50", () => GameSettings.SetRenderScaleOverride(0.5f), () => GameSettings.ClearRenderScaleOverride()),
            ("post-processing", () => { if (camData != null) camData.renderPostProcessing = false; }, () => { if (camData != null) camData.renderPostProcessing = true; }),
            ("HDR", () => GameSettings.SetPipeline("supportsHDR", false), () => GameSettings.Apply()),
            ("MSAA", () => GameSettings.SetMsaaOff(true), () => GameSettings.SetMsaaOff(false)),
            ("shadows", () => GameSettings.DisableShadows(), () => GameSettings.EnableShadows()),
            ("lamps per object", () => GameSettings.SetPipeline("maxAdditionalLightsCount", 0), () => GameSettings.Apply()),
            ("mirrors", () => GameSettings.Mirrors = false, () => GameSettings.Mirrors = true),
            ("fog", () => RenderSettings.fog = false, () => RenderSettings.fog = true),
            ("terrain surface", () => { foreach (var t in Terrain.activeTerrains) t.drawHeightmap = false; }, () => { foreach (var t in Terrain.activeTerrains) t.drawHeightmap = true; }),
            ("terrain trees+grass", () => { foreach (var t in Terrain.activeTerrains) t.drawTreesAndFoliage = false; }, () => { foreach (var t in Terrain.activeTerrains) t.drawTreesAndFoliage = true; }),
        };
        // every big group of the scene (its top-level objects, and the streamed tiles / chunks), most renderers first
        var groups = new List<(string name, GameObject go, int count)>();
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root == gameObject) continue;
            var parts = new List<GameObject> { root };
            if (root.GetComponent<WorldStreamer>() != null) { parts.Clear(); foreach (Transform ch in root.transform) parts.Add(ch.gameObject); }
            foreach (var go in parts)
            {
                int k = go.GetComponentsInChildren<Renderer>(false).Length;
                if (k > 0) groups.Add((go.name, go, k));
            }
        }
        groups.Sort((a, b) => b.count.CompareTo(a.count));
        for (int i = 0; i < Mathf.Min(14, groups.Count); i++)
        {
            var go = groups[i].go;
            List<(Renderer r, bool on)> saved = null;
            cats.Add(($"'{groups[i].name}' x{groups[i].count}",
                () => { saved = Renderers(go); foreach (var (r, _) in saved) if (r != null) r.enabled = false; },   // (gone: nothing)
                () => { if (saved != null) foreach (var (r, was) in saved) if (r != null) r.enabled = was; }));
        }

        yield return Measure();
        double g0 = gpu, c0 = cpu;
        Debug.Log($"GPUCUT base: gpu {g0:0.0} ms, cpu {c0:0.0} ms ({GameSettings.Graphics}, scale {GameSettings.RenderScale:0.00}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType})");
        foreach (var (name, off, on) in cats)
        {
            try { off(); } catch (Exception e) { Debug.Log($"GPUCUT {name}: {e.Message}"); continue; }
            yield return Measure();
            Debug.Log($"GPUCUT {name} off: gpu {gpu:0.0} ms ({gpu - g0:+0.0;-0.0}), cpu {cpu:0.0} ms ({cpu - c0:+0.0;-0.0})");
            try { on(); } catch (Exception) { }
        }
        yield return Measure();
        Debug.Log($"GPUCUT base again: gpu {gpu:0.0} ms, cpu {cpu:0.0} ms");
        GameSettings.AutoQuality = auto;
        try { File.Delete(Flag); } catch (Exception) { }
        Debug.Log("GPUCUT: done");
        running = false;
        Destroy(gameObject);
    }
}

/// <summary>
/// The phone's drive test (PHONEDRIVE): with a file named "autodrive" in the game's files folder, the trip's bus is put on
/// the road 250 m out and drives itself for 6 minutes - lane-keeping (pure pursuit, as the editor's AutoDriver), ~60 km/h,
/// braking for anything within 25 m ahead - while PERFLOG records the frame rate. The HUD keeps running (BusInput.AutoPilot
/// feeds the controls). The file is deleted once the drive is done.
/// </summary>
public class PhoneDrive : MonoBehaviour
{
    static bool running;
    static string Flag => Path.Combine(Application.persistentDataPath, "autodrive");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded += (s, m) => TryStart();
        TryStart();
    }

    static void TryStart()
    {
        try
        {
            if (running || !File.Exists(Flag) || FindAnyObjectByType<BusController>() == null) return;
            // one drive per push: the file goes at once (it had stayed on the phone after a drive cut short - the app
            // closed, the trip left - and every later trip drove itself, the player's wheel and pedals overruled)
            File.Delete(Flag);
        }
        catch (Exception) { return; }
        running = true;
        new GameObject("PhoneDrive").AddComponent<PhoneDrive>();
    }

    void OnDestroy()
    {
        // whatever ends the drive (done, the driver taking over, the trip left mid-drive), the controls are the player's again
        BusInput.AutoPilot = false; BusInput.AutoSteer = BusInput.AutoThrottle = BusInput.AutoBrake = 0f;
        running = false;
    }

    BusController bus; RoadPath road; Rigidbody rb;
    bool driving;

    IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(4f);
        bus = FindAnyObjectByType<BusController>(); road = FindAnyObjectByType<RoadPath>();
        if (bus == null || road == null) { running = false; Destroy(gameObject); yield break; }
        rb = bus.GetComponent<Rigidbody>();
        float s0 = Mathf.Clamp(250f, 50f, road.Length - 1500f);
        road.PoseAt(s0, road.LaneLateral(s0, 1, 0), out var p, out var r);
        rb.isKinematic = true;
        bus.transform.SetPositionAndRotation(p + Vector3.up * 0.8f, r);
        yield return new WaitForSecondsRealtime(0.5f);
        rb.isKinematic = false;
        bus.SelectLever('D');
        BusInput.AutoPilot = true; driving = true;
        Debug.Log($"PHONEDRIVE: driving from s={s0:0} for 6 minutes ({GameSettings.Graphics}, mirrors {GameSettings.Mirrors})");
        float t0 = Time.realtimeSinceStartup, nextLog = 30f;
        while (Time.realtimeSinceStartup - t0 < 360f && Along() < road.Length - 600f)
        {
            if (!BusInput.AutoPilot) { Debug.Log("PHONEDRIVE: the driver took over"); driving = false; Destroy(gameObject); yield break; }
            float t = Time.realtimeSinceStartup - t0;
            if (t >= nextLog) { nextLog += 30f; Debug.Log($"PHONEDRIVE: {t:0} s, s={Along():0} m, {bus.SpeedKmh:0} km/h, {AdaptiveQuality.SteadyFps:0} fps steady, cpu {AdaptiveQuality.CpuMs:0.0} gpu {AdaptiveQuality.GpuMs:0.0}, steps {AdaptiveQuality.Steps}"); }
            yield return null;
        }
        driving = false;
        BusInput.AutoThrottle = 0f; BusInput.AutoBrake = 1f;
        yield return new WaitForSecondsRealtime(4f);
        BusInput.AutoPilot = false; BusInput.AutoBrake = 0f;
        Debug.Log($"PHONEDRIVE: done at s={Along():0} m");
        Destroy(gameObject);
    }

    float Along() { road.Project(bus.transform.position, out float s, out _); return s; }

    void Update()
    {
        if (!driving || bus == null) return;
        road.Project(bus.transform.position, out float s, out _);
        float look = 12f + bus.SpeedKmh / 3.6f * 0.9f;
        road.PoseAt(s + look, road.LaneLateral(s + look, 1, 0), out var target, out _);
        var local = bus.transform.InverseTransformPoint(target);
        float curvature = 2f * local.x / Mathf.Max(1f, local.sqrMagnitude);
        float angle = Mathf.Atan(curvature * 6.3f) * Mathf.Rad2Deg;
        float maxAngle = Mathf.Lerp(bus.maxSteerLow, bus.maxSteerHigh, Mathf.Clamp01(bus.SpeedKmh / bus.steerHighSpeedKmh));
        BusInput.AutoSteer = Mathf.Clamp(angle / Mathf.Max(1f, maxAngle), -1f, 1f);
        // anything within 25 m ahead (a car, a barrier): brake; else hold ~60 km/h
        var front = bus.transform.TransformPoint(new Vector3(0f, 1.2f, 6.5f));
        bool blocked = false;
        foreach (var h in Physics.RaycastAll(front, bus.transform.forward, 25f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.transform.IsChildOf(bus.transform) && Vector3.Dot(h.normal, Vector3.up) < 0.7f) { blocked = true; break; }   // not the road rising ahead
        BusInput.AutoBrake = blocked ? 0.6f : bus.SpeedKmh > 68f ? 0.2f : 0f;
        BusInput.AutoThrottle = blocked ? 0f : bus.SpeedKmh < 58f ? 0.75f : 0.1f;
    }
}
