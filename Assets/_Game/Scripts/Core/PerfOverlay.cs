using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

/// <summary>
/// Frame-rate tools for the phone test:
///  - on-screen FPS, frame time, 1% low, memory, traffic count and render scale (Settings > Show FPS, or F3);
///  - a CSV log, one line per second, in Application.persistentDataPath/perf_log.csv (development builds and when Show FPS is on).
///    Pull it with:  adb pull /sdcard/Android/data/<package>/files/perf_log.csv
/// </summary>
public class PerfOverlay : MonoBehaviour
{
    const int Window = 300;
    readonly float[] frames = new float[Window];
    readonly float[] scratch = new float[Window];
    int count, head;

    Text text;
    GameObject panel;
    float uiTimer, logTimer;
    StreamWriter log;
    BusController bus;
    TrafficManager traffic;
    RoadPath road;
    float lastAvgFps, lastLow1;
    int logLines;
    double streamWorst10; int hitches10;

    public float AverageFps => lastAvgFps;
    public float Low1Fps => lastLow1;

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        traffic = FindAnyObjectByType<TrafficManager>();
        road = FindAnyObjectByType<RoadPath>();

        var canvas = UiKit.NewCanvas("PerfCanvas", 30, transform);
        // top centre, in the gap between the two mirror insets: clear of every control, and it never takes a touch
        var bg = UiKit.Img(canvas, "Panel", UiKit.Rounded, new Color(0f, 0f, 0f, 0.55f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(440f, 134f));
        bg.rectTransform.pivot = new Vector2(0.5f, 1f);
        bg.raycastTarget = false;
        panel = bg.gameObject;
        text = UiKit.Label(bg.transform, "", 22, TextAnchor.UpperLeft, new Color(0.7f, 1f, 0.7f));
        text.raycastTarget = false;
        var rt = text.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = new Vector2(12f, 6f); rt.offsetMax = new Vector2(-12f, -6f);
        panel.SetActive(GameSettings.ShowFps);

        if (!Application.isEditor || Debug.isDebugBuild || GameSettings.ShowFps) OpenLog();     // every phone build: a line a second
    }

    void OpenLog()
    {
        try
        {
            string path = Path.Combine(Application.persistentDataPath, "perf_log.csv");
            log = new StreamWriter(path, false, new UTF8Encoding(false));
            log.WriteLine("real_s,game_clock,fps,low1_fps,frame_ms,speed_kmh,road_m,traffic,render_scale,mem_mb,cpu_ms,gpu_ms,bound,detail,steps,steady_fps,stream_worst_ms,stream_hitches");
            Debug.Log("Perf log: " + path);
        }
        catch (Exception e) { Debug.LogWarning("Perf log unavailable: " + e.Message); }
    }

    void OnDestroy() { if (log != null) { log.Flush(); log.Dispose(); } }
    void OnApplicationPause(bool paused) { if (paused && log != null) log.Flush(); }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        frames[head] = dt;
        head = (head + 1) % Window;
        count = Mathf.Min(count + 1, Window);

        if (F3Pressed()) { GameSettings.ShowFps = !GameSettings.ShowFps; panel.SetActive(GameSettings.ShowFps); }

        uiTimer -= dt;
        logTimer -= dt;
        if (uiTimer <= 0f)
        {
            uiTimer = 0.5f;
            Compute();
            if (panel.activeSelf)
            {
                text.text = $"{lastAvgFps:0} fps   (1% low {lastLow1:0})   {1000f / Mathf.Max(1f, lastAvgFps):0.0} ms\n" +
                            $"target {GameSettings.TargetFps}   scale {GameSettings.RenderScale:0.00}   {GameSettings.Graphics}\n" +
                            $"mem {Profiler.GetTotalAllocatedMemoryLong() / 1048576f:0} MB   traffic {(traffic != null ? traffic.ActiveCount : 0)}\n" +
                            $"cpu {AdaptiveQuality.CpuMs:0.0} ms   gpu {AdaptiveQuality.GpuMs:0.0} ms   {AdaptiveQuality.Bound}   {AdaptiveQuality.Steps}";
            }
        }
        if (log != null && logTimer <= 0f)
        {
            logTimer = 1f;
            string clock = GameClock.Instance != null ? GameClock.Instance.TimeString : "";
            float speed = bus != null ? bus.SpeedKmh : 0f;
            float s = 0f;
            if (road != null && bus != null) road.Project(bus.transform.position, out s, out _);
            log.WriteLine($"{Time.realtimeSinceStartup:0.0},{clock},{lastAvgFps:0.0},{lastLow1:0.0},{1000f / Mathf.Max(1f, lastAvgFps):0.0},{speed:0},{s:0}," +
                          $"{(traffic != null ? traffic.ActiveCount : 0)},{GameSettings.RenderScale:0.00},{Profiler.GetTotalAllocatedMemoryLong() / 1048576f:0}," +
                          $"{AdaptiveQuality.CpuMs:0.0},{AdaptiveQuality.GpuMs:0.0},{AdaptiveQuality.Bound},{GameSettings.DetailScale:0.00},{AdaptiveQuality.Steps.Replace(',', '+')}," +
                          $"{AdaptiveQuality.SteadyFps:0.0},{WorldStreamer.WorstStepMs:0.0},{WorldStreamer.Hitches}");
            streamWorst10 = System.Math.Max(streamWorst10, WorldStreamer.WorstStepMs); hitches10 += WorldStreamer.Hitches;
            WorldStreamer.WorstStepMs = 0; WorldStreamer.Hitches = 0;
            // every 10 s a line in the phone's log (adb logcat -s Unity), for the frame-rate work
            if (++logLines % 10 == 0)
                Debug.Log($"PERFLOG fps {lastAvgFps:0.0} low1 {lastLow1:0.0} cpu {AdaptiveQuality.CpuMs:0.0} gpu {AdaptiveQuality.GpuMs:0.0} {AdaptiveQuality.Bound} " +
                          $"scale {GameSettings.RenderScale:0.00} detail {GameSettings.DetailScale:0.00} steps {AdaptiveQuality.Steps} s {s:0} kmh {speed:0} " +
                          $"traffic {(traffic != null ? traffic.ActiveCount : 0)} {GameSettings.Graphics} target {GameSettings.TargetFps} view {Camera.main?.name} " +
                          $"steady {AdaptiveQuality.SteadyFps:0.0} stream {streamWorst10:0.0}ms hitches {hitches10}");
            if (logLines % 10 == 0) { streamWorst10 = 0; hitches10 = 0; }
        }
    }

    void Compute()
    {
        if (count == 0) return;
        float sum = 0f;
        for (int i = 0; i < count; i++) { scratch[i] = frames[i]; sum += frames[i]; }
        lastAvgFps = count / sum;
        Array.Sort(scratch, 0, count);                       // ascending frame times; the slowest 1% are at the end
        int n = Mathf.Max(1, count / 100);
        float worst = 0f;
        for (int i = 0; i < n; i++) worst += scratch[count - 1 - i];
        lastLow1 = n / worst;
    }

    static bool F3Pressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.F3);
#elif ENABLE_INPUT_SYSTEM
        return UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f3Key.wasPressedThisFrame;
#else
        return false;
#endif
    }
}
