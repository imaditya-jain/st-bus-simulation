using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The screen's refresh rate for the frame rate the player picks (Settings > Frame rate). A 90 or 120 fps game needs the
/// panel in its 90 / 120 Hz mode, and Android gives a game that mode only when the game asks for it (Android's frame-rate
/// guide: Display.getSupportedModes, then WindowManager.LayoutParams.preferredDisplayModeId; Unity's Screen.resolutions had
/// listed only 60 Hz on the Galaxy A35, so 120 had never been asked for). Lists the panel's modes once (a DISPLAY log
/// line), and asks on the UI thread for the slowest mode at the panel's size that the chosen frame rate divides evenly
/// (60 fps -> 60 Hz, which also saves battery; 120 -> 120 Hz; 90 -> 90 Hz where the panel has it). Nothing in the Editor.
/// </summary>
public static class DisplayRate
{
    static float[] rates;
    static int asked = -1;

    /// <summary>The refresh rates the panel offers at its current size, slowest first (60 when unknown).</summary>
    public static float[] Rates { get { if (rates == null) Query(); return rates; } }
    public static float MaxHz => Rates[Rates.Length - 1];

    /// <summary>Can the screen show this frame rate evenly (a mode it divides)?</summary>
    public static bool Supports(int fps)
    {
        if (fps <= 60) return true;
        foreach (var hz in Rates) if (hz >= fps - 0.5f && Mathf.Abs(hz / fps - Mathf.Round(hz / fps)) < 0.03f) return true;
        return false;
    }

    static void Query()
    {
        rates = new[] { 60f };
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var wm = activity.Call<AndroidJavaObject>("getWindowManager"))
            using (var display = wm.Call<AndroidJavaObject>("getDefaultDisplay"))
            using (var cur = display.Call<AndroidJavaObject>("getMode"))
            {
                int w = cur.Call<int>("getPhysicalWidth"), h = cur.Call<int>("getPhysicalHeight");
                var list = new List<float>(); var desc = new List<string>();
                foreach (var m in display.Call<AndroidJavaObject[]>("getSupportedModes"))
                {
                    float hz = m.Call<float>("getRefreshRate");
                    int mw = m.Call<int>("getPhysicalWidth"), mh = m.Call<int>("getPhysicalHeight");
                    desc.Add($"{m.Call<int>("getModeId")}:{mw}x{mh}@{hz:0.#}");
                    if (mw == w && mh == h && !list.Exists(x => Mathf.Abs(x - hz) < 0.5f)) list.Add(hz);
                    m.Dispose();
                }
                list.Sort();
                if (list.Count > 0) rates = list.ToArray();
                Debug.Log($"DISPLAY: modes {string.Join(" ", desc)}; now {cur.Call<float>("getRefreshRate"):0.#} Hz at {w}x{h}");
            }
        }
        catch (Exception e) { Debug.LogWarning("DISPLAY: could not list the modes: " + e.Message); }
#endif
    }

    /// <summary>Asks the panel for the mode that shows `fps` best (see the class notes).</summary>
    public static void Request(int fps)
    {
        float want = 60f;
        foreach (var hz in Rates)
            if (hz >= Mathf.Max(60, fps) - 0.5f && Mathf.Abs(hz / fps - Mathf.Round(hz / fps)) < 0.03f) { want = hz; break; }
        if (fps > 60 && want <= 60.5f) want = MaxHz;               // no even mode: the fastest there is
        int key = Mathf.RoundToInt(want);
        if (key == asked) return;
        asked = key;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            float rate = want;
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
            {
                try
                {
                    using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                    using (var wm = activity.Call<AndroidJavaObject>("getWindowManager"))
                    using (var display = wm.Call<AndroidJavaObject>("getDefaultDisplay"))
                    using (var cur = display.Call<AndroidJavaObject>("getMode"))
                    using (var lp = window.Call<AndroidJavaObject>("getAttributes"))
                    {
                        int w = cur.Call<int>("getPhysicalWidth"), h = cur.Call<int>("getPhysicalHeight"), id = -1;
                        foreach (var m in display.Call<AndroidJavaObject[]>("getSupportedModes"))
                        {
                            if (m.Call<int>("getPhysicalWidth") == w && m.Call<int>("getPhysicalHeight") == h && Mathf.Abs(m.Call<float>("getRefreshRate") - rate) < 0.5f) id = m.Call<int>("getModeId");
                            m.Dispose();
                        }
                        if (id >= 0) lp.Set<int>("preferredDisplayModeId", id);
                        lp.Set<float>("preferredRefreshRate", rate);
                        window.Call("setAttributes", lp);
                        Debug.Log($"DISPLAY: asked for {rate:0.#} Hz (mode {id}) for {fps} fps");
                    }
                }
                catch (Exception e) { Debug.LogWarning("DISPLAY: could not set the mode: " + e.Message); }
            }));
        }
        catch (Exception e) { Debug.LogWarning("DISPLAY: " + e.Message); }
#endif
    }
}
