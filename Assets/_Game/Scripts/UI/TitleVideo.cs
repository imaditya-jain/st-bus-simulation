using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// The entrance's moving background (user, 2026-12-17: "game entry still looks boring ... make it exciting"): a loop recorded
/// from the game's own world (PlayShots TRAILER=1 -> StreamingAssets/title.webm: the bus under the Nagpur metro at golden
/// hour, a tracking shot on the open road, a crane shot into the low sun, the town after dark with every lamp lit), played
/// full-bleed behind the title, the modes and the hub, as the big games' living menus do. One player and one texture,
/// shown by each layer over its key-art slideshow; the picture fades in once frames come, so a clip that is missing or
/// cannot play leaves the slideshow showing. The clip has no sound track (the title plays the bus's own sounds).
/// </summary>
public class TitleVideo : MonoBehaviour
{
    public const string FileName = "title.webm";
    const int W = 1536, H = 720;
    static TitleVideo instance;
    VideoPlayer player;
    RenderTexture rt;

    /// <summary>The build carries the clip (the chain writes Resources/UI/title_video.txt beside it).</summary>
    public static bool Available => Resources.Load<TextAsset>("UI/title_video") != null;
    public static bool Playing => instance != null && instance.player != null && instance.player.isPlaying && instance.player.frame > 0;

    static TitleVideo Ensure(Transform host)
    {
        if (instance != null) return instance;
        if (!Available) return null;
        var go = new GameObject("TitleVideo");
        go.transform.SetParent(host, false);
        instance = go.AddComponent<TitleVideo>();
        return instance;
    }

    void Awake()
    {
        rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32) { name = "TitleVideo" };
        player = gameObject.AddComponent<VideoPlayer>();
        player.source = VideoSource.Url;
        player.url = System.IO.Path.Combine(Application.streamingAssetsPath, FileName);
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = rt;
        player.isLooping = true;
        player.playOnAwake = false;
        player.waitForFirstFrame = true;
        player.skipOnDrop = true;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.errorReceived += (p, msg) => Debug.LogWarning("TitleVideo: " + msg);
        player.prepareCompleted += p => p.Play();
        player.Prepare();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (rt != null) rt.Release();
    }

    /// <summary>The clip full-bleed in a layer (cropped to cover it, never stretched), over what the layer has so far.</summary>
    public static RawImage Show(Transform layer, Transform host, float brightness = 1f)
    {
        var v = Ensure(host);
        if (v == null) return null;
        var go = new GameObject("Video", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(layer, false);
        var r = (RectTransform)go.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        var img = go.GetComponent<RawImage>(); img.texture = v.rt; img.raycastTarget = false;
        img.color = new Color(brightness, brightness, brightness, 0f);
        var fit = go.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = W / (float)H;
        go.AddComponent<Reveal>().brightness = brightness;
        return img;
    }

    /// <summary>Fades the clip in once its frames come (the slideshow under it shows until then, or for good).</summary>
    class Reveal : MonoBehaviour
    {
        public float brightness = 1f;
        RawImage img;
        float a;
        void Awake() { img = GetComponent<RawImage>(); }
        void Update()
        {
            a = Mathf.MoveTowards(a, Playing ? 1f : 0f, Time.unscaledDeltaTime * 1.5f);
            img.color = new Color(brightness, brightness, brightness, a);
        }
    }
}

/// <summary>
/// The logo's entrance: it lands (from 1.3x, with a little overshoot) and fades in, then breathes; a band of light sweeps
/// across its letters every few seconds (masked to the logo's own shape).
/// </summary>
public class LogoIntro : MonoBehaviour
{
    RectTransform shine;
    float t, sweep = -1.2f, width;
    CanvasGroup group;

    void Awake()
    {
        group = gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; group.blocksRaycasts = false;
        var img = GetComponent<Image>();
        if (img == null) return;
        var mask = gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
        var go = new GameObject("Shine", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(transform, false);
        shine = (RectTransform)go.transform;
        width = ((RectTransform)transform).rect.width;
        shine.anchorMin = new Vector2(0f, -0.3f); shine.anchorMax = new Vector2(0f, 1.3f);
        shine.sizeDelta = new Vector2(width * 0.16f, 0f);
        shine.localRotation = Quaternion.Euler(0f, 0f, -18f);
        var s = go.GetComponent<Image>(); s.raycastTarget = false; s.sprite = Band(); s.color = new Color(1f, 0.96f, 0.85f, 0.75f);
    }

    void Update()
    {
        t += Time.unscaledDeltaTime;
        float u = Mathf.Clamp01(t / 0.9f);
        // ease out with a slight overshoot, then a slow breath
        float land = 1f + 0.3f * Mathf.Pow(1f - u, 3f) - 0.04f * Mathf.Sin(u * Mathf.PI) * (1f - u);
        float breath = u >= 1f ? 0.01f * (1f + Mathf.Sin((t - 0.9f) * 1.1f)) : 0f;
        transform.localScale = Vector3.one * (land + breath);
        if (group != null) group.alpha = Mathf.Clamp01(t / 0.5f);
        if (shine == null) return;
        sweep += Time.unscaledDeltaTime / 1.1f;
        if (sweep > 3.2f) sweep = -0.4f;                            // a pass, then a pause, then again
        shine.anchoredPosition = new Vector2(Mathf.Lerp(-0.2f, 1.2f, Mathf.Clamp01(sweep)) * width, 0f);
    }

    static Sprite band;
    static Sprite Band()
    {
        if (band != null) return band;
        var tex = new Texture2D(64, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[64 * 4];
        for (int x = 0; x < 64; x++) { float d = Mathf.Abs(x - 31.5f) / 31.5f; byte a = (byte)(255f * Mathf.Pow(1f - d, 2.2f)); for (int y = 0; y < 4; y++) px[y * 64 + x] = new Color32(255, 255, 255, a); }
        tex.SetPixels32(px); tex.Apply();
        band = Sprite.Create(tex, new Rect(0, 0, 64, 4), new Vector2(0.5f, 0.5f));
        return band;
    }
}

/// <summary>The title's sound: the bus idling under the logo; on the tap that starts, the engine fires and the air brakes
/// let go, and the idle fades out as the menu comes in.</summary>
public class TitleSound : MonoBehaviour
{
    AudioSource idle, oneShot;
    float fade = -1f;

    void Start()
    {
        idle = gameObject.AddComponent<AudioSource>(); idle.loop = true; idle.spatialBlend = 0f; idle.volume = 0f;
        idle.clip = SoundBank.Get("eng_merc_idle");
        if (idle.clip != null) idle.Play();
        oneShot = gameObject.AddComponent<AudioSource>(); oneShot.spatialBlend = 0f;
    }

    void Update()
    {
        if (idle == null) return;
        if (fade < 0f) idle.volume = Mathf.MoveTowards(idle.volume, 0.28f, Time.unscaledDeltaTime * 0.2f);
        else { fade += Time.unscaledDeltaTime; idle.volume = Mathf.Lerp(0.5f, 0f, fade / 2.5f); if (fade > 2.5f) { idle.Stop(); enabled = false; } }
    }

    /// <summary>The start: engine, air brakes; the idle swells with the engine and then fades away.</summary>
    public void Go()
    {
        var start = SoundBank.Get("eng_merc_start");
        if (start != null) oneShot.PlayOneShot(start, 0.85f);
        var air = SoundBank.Get("air_release");
        if (air != null) StartCoroutine(Later(air, 0.9f));
        fade = 0f;
    }

    System.Collections.IEnumerator Later(AudioClip c, float wait)
    {
        yield return new WaitForSecondsRealtime(wait);
        if (oneShot != null) oneShot.PlayOneShot(c, 0.7f);
    }
}
