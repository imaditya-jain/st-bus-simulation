using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reads the frame times every frame (FrameTimingManager: the CPU's main and render threads, the GPU) for the FPS overlay and
/// the PERFLOG lines, and - ONLY when the player has switched on Settings > Auto resolution - holds their chosen frame rate
/// by the render resolution alone: when the steady frame rate (the slowest 5 % of frames left out, so a one-off hitch costs
/// nothing) falls under 93 % of the target and the GPU is the slow side, the render scale steps down 0.05 (at most 0.25
/// under the player's own, never under 0.5); after 12 s with room to spare it steps back up. The preset, shadows, trees,
/// detail and traffic are never touched (user, 2026-12-17: "graphics and fps are user controlled"). Off in the Editor.
/// </summary>
public class AdaptiveQuality : MonoBehaviour
{
    const float CheckSeconds = 3f, WarmUpSeconds = 6f, ComfortSeconds = 12f;
    public static float CpuMs { get; private set; }
    public static float GpuMs { get; private set; }
    public static float Fps { get; private set; }
    /// <summary>The frame rate without the slowest 5 % of frames (one-off hitches).</summary>
    public static float SteadyFps { get; private set; }
    public static string Bound { get; private set; } = "-";
    public static string Steps => steps == 0 ? "none" : $"res-{steps * 5}%";

    static int steps;
    readonly FrameTiming[] timings = new FrameTiming[1];
    readonly List<float> window = new List<float>(512);
    float timer, warm, comfortable;
    int timed;
    double sumDt, cpuSum, gpuSum;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSteps() { steps = 0; }

    void OnApplicationPause(bool paused) { if (paused) PlayerPrefs.Save(); }

    void Update()
    {
        if (Application.isEditor) return;
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
        {
            var ft = timings[0];
            double cpu = System.Math.Max(ft.cpuMainThreadFrameTime - ft.cpuMainThreadPresentWaitTime, ft.cpuRenderThreadFrameTime);
            if (cpu > 0) { cpuSum += cpu; gpuSum += ft.gpuFrameTime; timed++; }
        }
        float dt = Time.unscaledDeltaTime;
        warm += dt;
        if (warm < WarmUpSeconds || Time.timeScale == 0f) { window.Clear(); sumDt = 0; timer = 0f; cpuSum = gpuSum = 0; timed = 0; return; }
        if (dt > 0f && dt < 1f) { window.Add(dt); sumDt += dt; }
        timer += dt;
        if (timer < CheckSeconds || window.Count == 0) return;

        Fps = (float)(window.Count / sumDt);
        window.Sort();
        int keep = Mathf.Max(1, window.Count - window.Count / 20);
        double steadySum = 0;
        for (int i = 0; i < keep; i++) steadySum += window[i];
        SteadyFps = (float)(keep / steadySum);
        CpuMs = timed > 0 ? (float)(cpuSum / timed) : 0f;
        GpuMs = timed > 0 ? (float)(gpuSum / timed) : 0f;
        float checkedFor = timer;
        timer = 0f; sumDt = 0; window.Clear(); cpuSum = gpuSum = 0; timed = 0;

        float refresh = (float)Screen.currentResolution.refreshRateRatio.value;
        float target = Mathf.Min(GameSettings.TargetFps, refresh > 1f ? Mathf.Max(refresh, DisplayRate.MaxHz) : GameSettings.TargetFps);
        float budget = 1000f / target;
        bool gpuSide = GpuMs > 0f ? GpuMs >= CpuMs : CpuMs < budget * 0.85f;
        Bound = SteadyFps >= target * 0.95f ? (Fps >= target * 0.9f ? "ok" : "hitches") : gpuSide ? "GPU" : "CPU";
        // what this phone does with the player's settings, for Settings > Graphics ("last drive: 23 fps on Ultra")
        PlayerPrefs.SetString("perf_last", $"{SteadyFps:0} fps on {GameSettings.Graphics} at {GameSettings.RenderScale * 100f:0} %{(GpuMs > 0f ? $", GPU {GpuMs:0} ms" : "")}");

        if (!GameSettings.AutoQuality)
        {
            if (steps > 0) { steps = 0; GameSettings.ClearRenderScaleOverride(); }   // switched off: the player's resolution again
            return;
        }
        float floor = Mathf.Max(0.5f, GameSettings.BaseRenderScale - 0.25f);
        if (SteadyFps < target * 0.93f && gpuSide)
        {
            comfortable = 0f;
            float s = GameSettings.RenderScale - 0.05f;
            if (s >= floor - 0.001f)
            {
                steps++;
                GameSettings.SetRenderScaleOverride(s);
                Debug.Log($"AdaptiveQuality: {SteadyFps:0} fps steady (target {target:0}, gpu {GpuMs:0.0} ms) -> resolution {s:0.00}");
            }
        }
        else if (steps > 0 && SteadyFps >= target * 0.98f && (GpuMs <= 0f || GpuMs < budget * 0.75f))
        {
            comfortable += checkedFor;
            if (comfortable >= ComfortSeconds)
            {
                comfortable = 0f; steps--;
                if (steps == 0) GameSettings.ClearRenderScaleOverride();
                else GameSettings.SetRenderScaleOverride(GameSettings.BaseRenderScale - steps * 0.05f);
                Debug.Log($"AdaptiveQuality: room to spare -> resolution {GameSettings.RenderScale:0.00}");
            }
        }
        else comfortable = 0f;
    }
}
