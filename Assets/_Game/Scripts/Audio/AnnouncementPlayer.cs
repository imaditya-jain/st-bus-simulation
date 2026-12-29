using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Plays announcement lines one after another: a chime, then each line. A line is, in order of preference:
///   1. the recording in Resources/Announcements/&lt;key&gt; (Marathi, recorded by a person),
///   2. the Marathi text spoken by the phone's text-to-speech voice (MarathiVoice; Settings > Marathi voice),
///   3. only the English subtitle for a few seconds (Editor, or a phone without a voice).
/// Subtitles are English only: Unity's built-in text cannot shape Devanagari conjuncts correctly.
/// </summary>
public class AnnouncementPlayer : MonoBehaviour
{
    public static AnnouncementPlayer Instance { get; private set; }

    public bool showSubtitles = true;
    public float volume = 1f;
    public float missingClipSeconds = 3f;

    struct Item { public string key, marathi, english; public AudioClip clip; }
    readonly Queue<Item> queue = new Queue<Item>();
    readonly HashSet<string> warned = new HashSet<string>();
    AudioSource source, pa;
    Text subtitle;
    Image subtitleBg;
    bool running;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        showSubtitles = GameSettings.Subtitles;
        source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 0f;
        source.playOnAwake = false;
        // the stand's loudspeakers (adverts): band-limited like a horn speaker, with the hall's echo
        var paGo = new GameObject("StandLoudspeaker");
        paGo.transform.SetParent(transform, false);
        pa = paGo.AddComponent<AudioSource>();
        pa.spatialBlend = 0f; pa.playOnAwake = false;
        paGo.AddComponent<AudioHighPassFilter>().cutoffFrequency = 280f;
        paGo.AddComponent<AudioLowPassFilter>().cutoffFrequency = 6500f;
        var echo = paGo.AddComponent<AudioEchoFilter>(); echo.delay = 140f; echo.decayRatio = 0.25f; echo.wetMix = 0.35f; echo.dryMix = 1f;
        BuildSubtitleUi();
    }

    public bool Busy => running;

    /// <summary>Lines from AnnouncementLines by key.</summary>
    public void Say(params string[] keys)
    {
        foreach (var k in keys)
        {
            AnnouncementLines.TryGet(k, out var line);
            queue.Enqueue(new Item { key = k, marathi = line.marathi, english = line.english ?? k });
        }
        if (!running && source != null) StartCoroutine(Run());
    }

    /// <summary>A line made up on the spot (bus numbers, platforms). key = optional recording name.</summary>
    public void SayText(string marathi, string english, string key = null)
    {
        queue.Enqueue(new Item { key = key, marathi = marathi, english = english });
        if (!running && source != null) StartCoroutine(Run());
    }

    /// <summary>An advert (or any recording) over the stand loudspeakers, between the announcements. `level` 0..1 (distance).</summary>
    public void PlayAdvert(AudioClip clip, string caption, float level)
    {
        if (clip == null) return;
        paLevel = Mathf.Clamp01(level);
        queue.Enqueue(new Item { clip = clip, english = caption });
        if (!running && source != null) StartCoroutine(Run());
    }
    float paLevel = 1f;

    IEnumerator Run()
    {
        running = true;
        if (queue.Count > 0 && queue.Peek().clip == null)          // adverts start without the chime
        {
            var chime = SoundBank.Get("announce_chime");
            source.PlayOneShot(chime, 0.6f * volume);
            yield return new WaitForSeconds(chime.length * 0.9f);
        }

        while (queue.Count > 0)
        {
            var item = queue.Dequeue();
            if (item.clip != null)
            {
                if (item.clip.loadState != AudioDataLoadState.Loaded) item.clip.LoadAudioData();
                float wait = 0f;
                while (item.clip.loadState == AudioDataLoadState.Loading && wait < 5f) { wait += Time.unscaledDeltaTime; yield return null; }
                if (item.clip.loadState != AudioDataLoadState.Loaded) { Debug.LogWarning("[Announcements] advert did not load: " + item.clip.name); continue; }
                ShowSubtitle(item.english);
                pa.volume = 0.75f * volume * paLevel * GameSettings.MasterVolume;
                pa.clip = item.clip; pa.Play();
                yield return new WaitForSeconds(item.clip.length + 0.6f);
                continue;
            }
            ShowSubtitle(item.english);

            var clip = string.IsNullOrEmpty(item.key) ? null : Resources.Load<AudioClip>("Announcements/" + item.key);
            if (clip != null)
            {
                source.PlayOneShot(clip, volume);
                yield return new WaitForSeconds(clip.length + 0.35f);
            }
            else if (GameSettings.MarathiVoice && MarathiVoice.Ready
                     && MarathiVoice.Speak(MarathiVoice.SpeaksDevanagari ? item.marathi : item.english))
            {
                // wait for the voice to start, then until it has finished (with a safety limit)
                float t = 0f;
                while (t < 1.5f && !MarathiVoice.IsSpeaking) { t += Time.unscaledDeltaTime; yield return null; }
                t = 0f;
                while (t < 25f && MarathiVoice.IsSpeaking) { t += Time.unscaledDeltaTime; yield return null; }
                yield return new WaitForSecondsRealtime(0.4f);
            }
            else
            {
                if (!string.IsNullOrEmpty(item.key) && warned.Add(item.key)) Debug.Log($"[Announcements] no recording or voice for '{item.key}'. Showing subtitle only.");
                yield return new WaitForSeconds(Mathf.Max(missingClipSeconds, (item.english ?? "").Length * 0.06f));
            }
        }
        ShowSubtitle("");
        running = false;
    }

    void ShowSubtitle(string text)
    {
        if (subtitle == null) return;
        bool show = showSubtitles && !string.IsNullOrEmpty(text);
        subtitle.text = show ? text : "";
        subtitleBg.enabled = show;
    }

    void BuildSubtitleUi()
    {
        var canvasGo = new GameObject("SubtitleCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 6;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;                     // as the HUD: 1080 units tall on every phone

        var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGo.transform, false);
        var brt = (RectTransform)bg.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0f);
        brt.anchoredPosition = new Vector2(0f, 330f);       // above the instrument cluster, clear of the wheel and the horn
        brt.sizeDelta = new Vector2(840f, 96f);
        subtitleBg = bg.GetComponent<Image>();
        subtitleBg.color = new Color(0.03f, 0.04f, 0.06f, 0.8f);
        subtitleBg.sprite = UiKit.Rounded; subtitleBg.type = Image.Type.Sliced;
        subtitleBg.raycastTarget = false;
        subtitleBg.enabled = false;

        var tg = new GameObject("Text", typeof(RectTransform), typeof(Text));
        tg.transform.SetParent(bg.transform, false);
        var trt = (RectTransform)tg.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(20f, 5f); trt.offsetMax = new Vector2(-20f, -5f);
        subtitle = tg.GetComponent<Text>();
        subtitle.font = UiKit.Font;
        subtitle.fontSize = 30;
        subtitle.alignment = TextAnchor.MiddleCenter;
        subtitle.color = Color.white;
        subtitle.raycastTarget = false;
        subtitle.horizontalOverflow = HorizontalWrapMode.Wrap;
        subtitle.resizeTextForBestFit = true;
        subtitle.resizeTextMinSize = 18;
        subtitle.resizeTextMaxSize = 30;
    }
}
