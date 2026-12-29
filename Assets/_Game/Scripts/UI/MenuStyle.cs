using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The entrance's cinematic look (user, 2026-12-17: "game entrance catchy modern like GTA 6"), made of the game's own
/// world: the key art (golden-hour shots, Resources/UI/KeyArt) full-bleed, one after another, cross-fading while each
/// drifts closer; a sunset grade - a warm kumkum-violet haze rising from below, the sky darker above - and thin
/// letterbox bars; the logo big with a warm glow, breathing.
/// </summary>
public static class MenuStyle
{
    static Texture2D[] shots;
    public static Texture2D[] Shots => shots != null && shots.Length > 0 ? shots : (shots = Resources.LoadAll<Texture2D>("UI/KeyArt"));

    /// <summary>One shot full-bleed in the parent (cropped to cover it, never stretched), slowly drifting closer.</summary>
    public static RawImage Art(Transform parent, int pick, string name = "Shot")
    {
        var all = Shots;
        if (all == null || all.Length == 0) return null;
        var tex = all[((pick % all.Length) + all.Length) % all.Length];
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<RawImage>(); img.texture = tex; img.raycastTarget = false;
        var fit = go.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = tex.width / (float)tex.height;
        go.AddComponent<KenBurns>();
        return img;
    }

    /// <summary>The shots one after another, a cross-fade every few seconds; false when there is no key art.</summary>
    public static bool Slideshow(Transform parent, int first, float seconds = 6.5f)
    {
        var bottom = Art(parent, first + 1, "ShotNext");
        if (bottom == null) return false;
        var top = Art(parent, first, "ShotNow");
        var show = parent.gameObject.AddComponent<KeyArtShow>();
        show.top = top; show.bottom = bottom; show.next = first + 2; show.seconds = seconds;
        return true;
    }

    /// <summary>The cinematic grade over a picture: the sunset haze from below, a darker sky, letterbox bars if asked.</summary>
    public static void Grade(Transform parent, float haze = 0.55f, bool letterbox = true)
    {
        var fade = UiKit.ThemeSprite("fade_bottom");
        Layer(parent, "Haze", 0f, 0f, 1f, 0.6f, fade, new Color(0.45f, 0.06f, 0.30f, haze), false);
        Layer(parent, "Deep", 0f, 0f, 1f, 0.35f, fade, new Color(0.02f, 0.01f, 0.04f, 0.55f), false);
        Layer(parent, "Dusk", 0f, 0.62f, 1f, 1f, fade, new Color(0.02f, 0.01f, 0.05f, 0.6f), true);
        if (!letterbox) return;
        foreach (bool top in new[] { true, false })
        {
            var bar = UiKit.Area(parent, top ? "BarTop" : "BarBottom", 0f, top ? 0.948f : 0f, 1f, top ? 1f : 0.052f).gameObject.AddComponent<Image>();
            bar.color = Color.black; bar.raycastTarget = false;
        }
    }

    static void Layer(Transform parent, string name, float x0, float y0, float x1, float y1, Sprite sp, Color c, bool flip)
    {
        var img = UiKit.Area(parent, name, x0, y0, x1, y1).gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        if (sp == null) { c.a *= 0.4f; img.color = c; return; }
        img.sprite = sp; img.color = c;
        if (flip) img.rectTransform.localScale = new Vector3(1f, -1f, 1f);
    }

    /// <summary>The logo big at a point of the parent, `width` units wide, with a warm glow; it breathes a little.</summary>
    public static void Logo(Transform parent, Vector2 centre, float width)
    {
        var sp = UiKit.ThemeSprite("logo");
        if (sp == null)
        {
            var t = UiKit.Label(parent, "ST BUS SIM", 150, TextAnchor.MiddleCenter, Color.white, -1f, true);
            var r = t.rectTransform; r.anchorMin = r.anchorMax = r.pivot = centre; r.sizeDelta = new Vector2(width, 220f);
            t.gameObject.AddComponent<Breath>();
            return;
        }
        float h = width * sp.rect.height / sp.rect.width;
        var img = UiKit.Img(parent, "Logo", sp, Color.white, centre, Vector2.zero, new Vector2(width, h));
        img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        img.preserveAspect = true; img.raycastTarget = false;
        var glow = img.gameObject.AddComponent<Shadow>(); glow.effectColor = new Color(1f, 0.42f, 0.18f, 0.55f); glow.effectDistance = new Vector2(0f, -7f);
        var rim = img.gameObject.AddComponent<Outline>(); rim.effectColor = new Color(0.85f, 0.18f, 0.5f, 0.3f); rim.effectDistance = new Vector2(3f, -3f);
        // the logo lands with a little overshoot, then breathes; a band of light sweeps across its letters now and then
        img.gameObject.AddComponent<LogoIntro>();
    }

    /// <summary>A slow breath (scale 1 - 1.02), the logo's.</summary>
    public class Breath : MonoBehaviour
    {
        void Update() => transform.localScale = Vector3.one * (1f + 0.01f * (1f + Mathf.Sin(Time.unscaledTime * 1.1f)));
    }
}

/// <summary>Cross-fades the key art: the top picture fades out to show the one below, then the hidden one takes the next
/// shot, and the top fades back in with it - every few seconds, round all the shots.</summary>
public class KeyArtShow : MonoBehaviour
{
    public RawImage top, bottom;
    public float seconds = 6.5f;
    public int next;
    float wait, fade;
    bool fading, topShown = true;

    void Update()
    {
        var all = MenuStyle.Shots;
        if (top == null || bottom == null || all == null || all.Length < 2) return;
        if (!fading) { wait += Time.unscaledDeltaTime; if (wait >= seconds) { wait = 0f; fade = 0f; fading = true; } return; }
        fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / 1.4f);
        var c = top.color; c.a = topShown ? 1f - fade : fade; top.color = c;
        if (fade < 1f) return;
        fading = false; topShown = !topShown;
        var hidden = topShown ? bottom : top;                   // the picture nobody sees now takes the next shot
        hidden.texture = all[((next % all.Length) + all.Length) % all.Length];
        next++;
    }
}
