using System;
using UnityEngine;

/// <summary>
/// Speaks announcement text with the phone's own text-to-speech (Android TextToSpeech): the Google engine's Marathi
/// voice (mr-IN) if the phone has it, else Hindi (hi-IN, which reads Devanagari well), else Indian English.
/// Lives for the whole session (created at start-up, survives scene loads). Does nothing in the Editor / on PC,
/// where announcements fall back to subtitles.
/// </summary>
public class MarathiVoice : MonoBehaviour
{
    public static MarathiVoice Instance { get; private set; }
    /// <summary>"mr", "hi" or "en" once ready; null while starting or if there is no speech engine.</summary>
    public static string Language { get; private set; }
    public static bool Ready => Instance != null && Instance.ready;
    public static bool SpeaksDevanagari => Language == "mr" || Language == "hi";

#if UNITY_ANDROID && !UNITY_EDITOR
    AndroidJavaObject tts;
#endif
    volatile int initStatus = int.MinValue;
    bool ready, configured;
    int utterance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance != null || Application.platform != RuntimePlatform.Android) return;
        var go = new GameObject("MarathiVoice");
        DontDestroyOnLoad(go);
        go.AddComponent<MarathiVoice>();
    }

    void Awake()
    {
        Instance = this;
        Init("com.google.android.tts");
    }

    void Init(string engine)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                var listener = new InitListener(this);
                tts = engine != null
                    ? new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, listener, engine)
                    : new AndroidJavaObject("android.speech.tts.TextToSpeech", activity, listener);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[MarathiVoice] text-to-speech not available: " + e.Message);
            if (engine != null) Init(null);          // try the phone's default engine
        }
#endif
    }

    class InitListener : AndroidJavaProxy
    {
        readonly MarathiVoice owner;
        public InitListener(MarathiVoice o) : base("android.speech.tts.TextToSpeech$OnInitListener") { owner = o; }
        public void onInit(int status) { owner.initStatus = status; }     // called on an Android thread: only store it
    }

    void Update()
    {
        if (configured || initStatus == int.MinValue) return;
        configured = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (initStatus != 0) { Debug.LogWarning("[MarathiVoice] engine failed to start, status " + initStatus); return; }
        try
        {
            if (TrySetLanguage("mr", "IN")) Language = "mr";
            else if (TrySetLanguage("hi", "IN")) Language = "hi";
            else if (TrySetLanguage("en", "IN")) Language = "en";
            if (Language == null) { Debug.LogWarning("[MarathiVoice] no usable voice"); return; }
            tts.Call<int>("setSpeechRate", 0.9f);
            tts.Call<int>("setPitch", 1.0f);
            ready = true;
            Debug.Log("[MarathiVoice] ready, voice language " + Language);
        }
        catch (Exception e) { Debug.LogWarning("[MarathiVoice] setup failed: " + e.Message); }
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    bool TrySetLanguage(string lang, string country)
    {
        using (var locale = new AndroidJavaObject("java.util.Locale", lang, country))
        {
            int r = tts.Call<int>("setLanguage", locale);
            Debug.Log($"[MarathiVoice] setLanguage {lang}-{country} = {r}");
            return r >= 0;                                     // LANG_AVAILABLE / COUNTRY_AVAILABLE / COUNTRY_VAR_AVAILABLE
        }
    }
#endif

    /// <summary>Speak now (replacing anything being said). Returns false if there is no voice.</summary>
    public static bool Speak(string text) => Speak(text, 1.0f, 0.9f);

    /// <summary>Speak with a pitch and rate (vendors calling out sound different from the stand announcer).</summary>
    public static bool Speak(string text, float pitch, float rate)
    {
        if (!Ready || string.IsNullOrEmpty(text)) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            Instance.tts.Call<int>("setPitch", pitch);
            Instance.tts.Call<int>("setSpeechRate", rate);
            using (var bundle = new AndroidJavaObject("android.os.Bundle"))
            {
                bundle.Call("putFloat", "volume", Mathf.Clamp01(GameSettings.MasterVolume));
                Instance.utterance++;
                int r = Instance.tts.Call<int>("speak", text, 0, bundle, "stbus" + Instance.utterance);   // 0 = QUEUE_FLUSH
                return r == 0;
            }
        }
        catch (Exception e) { Debug.LogWarning("[MarathiVoice] speak failed: " + e.Message); return false; }
#else
        return false;
#endif
    }

    public static bool IsSpeaking
    {
        get
        {
            if (!Ready) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try { return Instance.tts.Call<bool>("isSpeaking"); } catch { return false; }
#else
            return false;
#endif
        }
    }

    public static void StopSpeaking()
    {
        if (!Ready) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        try { Instance.tts.Call<int>("stop"); } catch { }
#endif
    }

    void OnApplicationPause(bool paused) { if (paused) StopSpeaking(); }

    void OnDestroy()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try { if (tts != null) { tts.Call("shutdown"); tts.Dispose(); } } catch { }
#endif
        if (Instance == this) { Instance = null; Language = null; }
    }
}
