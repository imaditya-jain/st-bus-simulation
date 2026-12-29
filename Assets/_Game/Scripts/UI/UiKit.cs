using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Material Icons code points used in the game (font: Resources/Fonts/MaterialIcons-Regular, Apache 2.0).</summary>
public static class Ic
{
    public const string Pause = "", Play = "", Settings = "", Camera = "", Left = "", Right = "",
        Info = "", Bus = "", Place = "", Clock = "", People = "", Lock = "", Rupee = "",
        Sun = "", Night = "", Twilight = "", Rain = "", Storm = "", Cloud = "", Hazard = "",
        Door = "", Horn = "", Parking = "", Lights = "", ArrowLeft = "", ArrowRight = "",
        Close = "", Replay = "", Home = "", Trophy = "", Route = "", Star = "", StarEmpty = "",
        Check = "", Speed = "", Ac = "", Swap = "", Seat = "", Tap = "", Tilt = "",
        Gamepad = "", Flag = "", Timer = "";

    // added for the gearbox, cameras, workshop and boarding panel
    public const string Up = "\ue316", Down = "\ue313", Build = "\ue869", Upgrade = "\uf0fb", Engine = "\uea0b",
        Brakes = "\ue019", Tyre = "\uebc8", Comfort = "\ue903", Video = "\ue04b", Eye = "\ue8f4", Movie = "\ue02c",
        Tv = "\ue639", Rotate = "\ue84d", Walk = "\ue536", PersonAdd = "\ue7fe", PersonOff = "\uef66", Groups = "\uf233",
        Voice = "\ue91f", Wallet = "\ue850", Garage = "\uf011", Road = "\uef3b", Auto = "\uec20", Warning = "\ue002",
        Health = "\ue1d5", Repair = "\uea56", Car = "\ue531", Wrench = "\uf10b", Gauge = "\ue9e4",
        Expand = "\uf1ce", Collapse = "\uf1cf";
}

/// <summary>
/// Builds the game's menus and HUD from code with one consistent look: dark glass panels, rounded corners,
/// ST yellow accent, Rajdhani font, Material Icons. Reference size 1920 x 1080. English text only.
/// </summary>
public static class UiKit
{
    // ---- design tokens ------------------------------------------------------------------
    public static readonly Color Bg = new Color(0.04f, 0.05f, 0.07f, 1f);
    public static readonly Color Panel = new Color(0.06f, 0.07f, 0.10f, 0.86f);
    public static readonly Color PanelLight = new Color(1f, 1f, 1f, 0.07f);
    public static readonly Color Button = new Color(1f, 1f, 1f, 0.10f);
    public static readonly Color Selected = new Color(1.00f, 0.62f, 0.10f, 1f);      // saffron (the 2027 look's accent)
    public static readonly Color Red = new Color(0.82f, 0.13f, 0.11f, 1f);           // ST red
    public static readonly Color Go = new Color(0.15f, 0.70f, 0.38f, 1f);
    public static readonly Color Muted = new Color(1f, 1f, 1f, 0.55f);
    public static readonly Color Text = new Color(1f, 1f, 1f, 0.95f);
    public static readonly Color Dark = new Color(0.06f, 0.06f, 0.08f, 1f);
    public static readonly Color HudGlass = new Color(0.03f, 0.04f, 0.06f, 0.55f);

    static Font font, bold, icons;
    static Sprite rounded, circle, ring, soft;

    public static Font Font => font != null ? font : (font = Load("Fonts/Rajdhani-SemiBold"));
    public static Font Bold => bold != null ? bold : (bold = Load("Fonts/Rajdhani-Bold"));
    public static Font Icons => icons != null ? icons : (icons = Resources.Load<Font>("Fonts/MaterialIcons-Regular"));

    static Font Load(string path)
    {
        var f = Resources.Load<Font>(path);
        return f != null ? f : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    public static Sprite Rounded => rounded != null ? rounded : (rounded = MakeRounded(96, 28f));
    public static Sprite Circle => circle != null ? circle : (circle = MakeCircle(128, 0f));
    public static Sprite Ring => ring != null ? ring : (ring = MakeCircle(128, 0.86f));
    public static Sprite Soft => soft != null ? soft : (soft = MakeSoft(64));

    // ---- basics ----------------------------------------------------------------------------

    public static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
    }

    public static RectTransform NewCanvas(string name, int order, Transform parent = null)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        if (parent != null) go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;           // phones are wide: match height so sizes stay the same on 19.5:9 screens
        return (RectTransform)go.transform;
    }

    /// <summary>A rectangle anchored by normalised corners (0..1) with optional pixel margins.</summary>
    public static RectTransform Area(Transform parent, string name, float xMin, float yMin, float xMax, float yMax, float margin = 0f)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(xMin, yMin);
        rt.anchorMax = new Vector2(xMax, yMax);
        rt.offsetMin = new Vector2(margin, margin);
        rt.offsetMax = new Vector2(-margin, -margin);
        return rt;
    }

    /// <summary>A fixed-size rectangle; anchor and pivot at the same corner/edge, position from there.</summary>
    public static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static void Place(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
    {
        rt.anchorMin = new Vector2(xMin, yMin); rt.anchorMax = new Vector2(xMax, yMax);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    public static Image Fill(Transform parent, Color c, string name = "Fill")
    {
        var rt = Area(parent, name, 0, 0, 1, 1);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        return img;
    }

    public static Image Img(Transform parent, string name, Sprite sprite, Color c, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Box(parent, name, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = c;
        if (sprite == Rounded) img.type = Image.Type.Sliced;
        return img;
    }

    public static Image RoundedPanel(Transform parent, Color c, string name, float xMin, float yMin, float xMax, float yMax)
    {
        var rt = Area(parent, name, xMin, yMin, xMax, yMax);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Rounded; img.type = Image.Type.Sliced; img.color = c;
        return img;
    }

    public static RectTransform VBox(Transform parent, string name, float spacing = 12f, float padding = 0f, TextAnchor align = TextAnchor.UpperCenter)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
        go.transform.SetParent(parent, false);
        var v = go.GetComponent<VerticalLayoutGroup>();
        v.spacing = spacing; v.padding = new RectOffset((int)padding, (int)padding, (int)padding, (int)padding);
        v.childAlignment = align;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        return (RectTransform)go.transform;
    }

    public static RectTransform HBox(Transform parent, string name, float spacing = 12f, float height = -1f, TextAnchor align = TextAnchor.MiddleCenter)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
        go.transform.SetParent(parent, false);
        var h = go.GetComponent<HorizontalLayoutGroup>();
        h.spacing = spacing; h.childAlignment = align;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = true; h.childForceExpandHeight = true;
        if (height > 0f) Size(go.transform, -1f, height);
        return (RectTransform)go.transform;
    }

    public static void Size(Transform t, float prefW, float prefH, float flexW = -1f)
    {
        var le = t.GetComponent<LayoutElement>();
        if (le == null) le = t.gameObject.AddComponent<LayoutElement>();
        if (prefW >= 0f) le.preferredWidth = prefW;
        if (prefH >= 0f) le.preferredHeight = prefH;
        if (flexW >= 0f) le.flexibleWidth = flexW;
    }

    public static Text Label(Transform parent, string text, int size, TextAnchor align = TextAnchor.MiddleLeft, Color? color = null, float prefH = -1f, bool isBold = false)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = isBold ? Bold : Font; t.text = text; t.fontSize = size; t.alignment = align;
        t.color = color ?? Text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 0.9f;
        if (prefH >= 0f) Size(go.transform, -1f, prefH);
        return t;
    }

    /// <summary>A label stretched over its parent with padding.</summary>
    public static Text Fit(Text t, float padX = 0f, float padY = 0f)
    {
        var rt = t.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY); rt.offsetMax = new Vector2(-padX, -padY);
        return t;
    }

    static readonly System.Collections.Generic.Dictionary<string, Sprite> artSprites = new System.Collections.Generic.Dictionary<string, Sprite>();

    /// <summary>A sprite from a picture in Resources/&lt;folder&gt; (cached), or null.</summary>
    static Sprite ArtSprite(string folder, string name)
    {
        string key = folder + "/" + name;
        if (artSprites.TryGetValue(key, out var sp) && sp != null) return sp;
        var tex = Resources.Load<Texture2D>(key);
        if (tex == null) return null;
        sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        artSprites[key] = sp;
        return sp;
    }

    /// <summary>A dashboard-style picture icon from Resources/Icons (made by tools/make_icons.py), or null.</summary>
    public static Sprite IconSprite(string name) => ArtSprite("Icons", name);

    /// <summary>Dashboard hardware from Resources/Dash (made by tools/make_dash.py): gauges, needles, the display, rocker
    /// switches, metal buttons, the steering wheel, pedals, the spring-brake lever. Falls back to a plain shape.</summary>
    public static Sprite DashSprite(string name)
    {
        var sp = ArtSprite("Dash", name);
        if (sp == null) { Debug.LogWarning("Dash art missing: " + name + " (run tools/make_dash.py)"); return Rounded; }
        return sp;
    }

    /// <summary>Menu and HUD theme art from Resources/UI (made by tools/make_theme.py), or null.</summary>
    public static Sprite ThemeSprite(string name) => ArtSprite("UI", name);

    /// <summary>
    /// Key art: the game's own world photographed at golden hour (PlayShots KEYART=1, copied to Resources/UI/keyart_N),
    /// full-bleed behind the title and the loading screen as modern games show theirs, slowly drifting closer (a Ken
    /// Burns move) with a dark fade on the left for the logo and the words. Null when there is none (the old look stays).
    /// </summary>
    /// <summary>
    /// The frame round the key art, as open-world games lay out their title (Strada, Forza): the title top left with a
    /// spaced line under it, the bus and the route top right, the touch controls bottom left as key-caps. Soft fades at
    /// the top and the bottom keep the words readable over the picture.
    /// </summary>
    public static void StradaFrame(Transform parent, string rightBig, string rightSmall)
    {
        var fade = ThemeSprite("fade_bottom");
        foreach (bool top in new[] { true, false })
        {
            var g = new GameObject(top ? "FadeTop" : "FadeBottom", typeof(RectTransform), typeof(Image));
            g.transform.SetParent(parent, false);
            var rt = (RectTransform)g.transform;
            rt.anchorMin = new Vector2(0f, top ? 0.72f : 0f); rt.anchorMax = new Vector2(1f, top ? 1f : 0.3f); rt.offsetMin = rt.offsetMax = Vector2.zero;
            var im = g.GetComponent<Image>(); im.raycastTarget = false;
            if (fade != null) { im.sprite = fade; im.color = new Color(0.02f, 0.01f, 0.03f, 0.7f); if (top) rt.localScale = new Vector3(1f, -1f, 1f); }
            else im.color = new Color(0f, 0f, 0f, 0.25f);
        }
        var logo = ThemeSprite("logo");
        if (logo != null)
        {
            var l = Img(parent, "Logo", logo, Color.white, new Vector2(0f, 1f), new Vector2(76f, -46f), new Vector2(560f, 134f));
            l.rectTransform.pivot = new Vector2(0f, 1f); l.raycastTarget = false; l.preserveAspect = true;
        }
        else
        {
            var t = Label(parent, "ST BUS", 96, TextAnchor.UpperLeft, Color.white, -1f, true); Place(t.rectTransform, 0.04f, 0.8f, 0.5f, 0.96f);
        }
        var sub = Label(parent, "S T A T E   T R A N S P O R T   ·   M A H A R A S H T R A", 20, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.86f));
        Place(sub.rectTransform, 0.04f, 0.72f, 0.6f, 0.77f);
        var rb = Label(parent, rightBig, 40, TextAnchor.UpperRight, Color.white, -1f, true); Place(rb.rectTransform, 0.5f, 0.86f, 0.96f, 0.95f);
        var rs = Label(parent, rightSmall, 26, TextAnchor.UpperRight, new Color(1f, 1f, 1f, 0.85f)); Place(rs.rectTransform, 0.4f, 0.8f, 0.96f, 0.86f);
        // the controls as key-caps, bottom left
        var keys = new[] { (Ic.Left, "Steer"), (Ic.Speed, "Drive"), (Ic.Brakes, "Brake"), (Ic.Camera, "Camera"), (Ic.Route, "Map") };
        float x = 76f;
        foreach (var (glyph, word) in keys)
        {
            var cap = Img(parent, "Key_" + word, Rounded, new Color(1f, 1f, 1f, 0.0f), new Vector2(0f, 0f), new Vector2(x, 70f), new Vector2(46f, 42f));
            cap.rectTransform.pivot = new Vector2(0f, 0.5f); cap.raycastTarget = false;
            var outline = cap.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(1f, 1f, 1f, 0.8f); outline.effectDistance = new Vector2(1.2f, -1.2f);
            var ic = Icon(cap.transform, glyph, 26, Color.white); Place(ic.rectTransform, 0f, 0f, 1f, 1f);
            var w = Label(parent, word, 26, TextAnchor.MiddleLeft, Color.white);
            var wr = w.rectTransform; wr.anchorMin = wr.anchorMax = new Vector2(0f, 0f); wr.pivot = new Vector2(0f, 0.5f);
            wr.anchoredPosition = new Vector2(x + 56f, 70f); wr.sizeDelta = new Vector2(120f, 40f);
            x += 56f + word.Length * 14f + 40f;
        }
    }

    /// <summary>The status bottom right as Strada shows it: words and a percentage over a thin amber bar; returns the bar's
    /// fill and the percentage text to update.</summary>
    public static (Image fill, Text pct) StradaStatus(Transform parent, string words, float width = 420f)
    {
        var t = Label(parent, words, 28, TextAnchor.MiddleLeft, Color.white);
        var tr = t.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(1f, 0f); tr.pivot = new Vector2(1f, 0.5f);
        tr.anchoredPosition = new Vector2(-76f - 90f, 86f); tr.sizeDelta = new Vector2(width - 90f, 40f);
        var p = Label(parent, "0%", 28, TextAnchor.MiddleRight, Color.white);
        var pr = p.rectTransform; pr.anchorMin = pr.anchorMax = new Vector2(1f, 0f); pr.pivot = new Vector2(1f, 0.5f);
        pr.anchoredPosition = new Vector2(-76f, 86f); pr.sizeDelta = new Vector2(90f, 40f);
        var bg = Img(parent, "StatusTrack", Rounded, new Color(1f, 1f, 1f, 0.25f), new Vector2(1f, 0f), new Vector2(-76f, 60f), new Vector2(width, 3f));
        bg.rectTransform.pivot = new Vector2(1f, 0.5f); bg.raycastTarget = false;
        var f = Img(bg.transform, "StatusFill", Rounded, new Color(1f, 0.72f, 0.2f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(width, 3f));
        f.rectTransform.pivot = new Vector2(0f, 0.5f); f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal; f.fillAmount = 0f;
        var glow = f.gameObject.AddComponent<Shadow>(); glow.effectColor = new Color(1f, 0.72f, 0.2f, 0.7f); glow.effectDistance = new Vector2(0f, -2f);
        return (f, p);
    }

    public static RawImage KeyArt(Transform parent, int pick = -1)
    {
        var all = Resources.LoadAll<Texture2D>("UI/KeyArt");
        if (all == null || all.Length == 0) return null;
        var tex = all[pick >= 0 ? pick % all.Length : Random.Range(0, all.Length)];
        var go = new GameObject("KeyArt", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<RawImage>(); img.texture = tex; img.raycastTarget = false;
        // cover the screen whatever its shape (crop, never stretch)
        var fitter = go.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fitter.aspectRatio = tex.width / (float)tex.height;
        go.AddComponent<KenBurns>();
        var fade = ThemeSprite("fade_left");
        var shade = new GameObject("KeyArtShade", typeof(RectTransform), typeof(Image));
        shade.transform.SetParent(parent, false);
        var srt = (RectTransform)shade.transform; srt.anchorMin = Vector2.zero; srt.anchorMax = new Vector2(0.62f, 1f); srt.offsetMin = srt.offsetMax = Vector2.zero;
        var si = shade.GetComponent<Image>(); si.raycastTarget = false;
        if (fade != null) { si.sprite = fade; si.color = new Color(0.02f, 0.01f, 0.04f, 0.35f); } else si.color = new Color(0f, 0f, 0f, 0.2f);
        return img;
    }

    /// <summary>
    /// Marathi text as a picture. Unity's built-in text cannot shape Devanagari (conjuncts, the i-matra written before its
    /// consonant), so tools/make_theme.py draws every Marathi string the UI uses with HarfBuzz into Resources/Marathi, named
    /// by the FNV-1a hash of the string. The picture is white (tinted by `color`), `height` units tall, its width from the
    /// lettering; anchored at its left middle. Returns null (and shows nothing) for a string that was not drawn.
    /// </summary>
    public static Image Devanagari(Transform parent, string text, float height, Color color)
    {
        var sp = ArtSprite("Marathi", "mr_" + Fnv1a(text).ToString("x8"));
        if (sp == null) { Debug.LogWarning("Marathi lettering not drawn (run tools/make_theme.py): " + text); return null; }
        var img = new GameObject("Marathi", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.transform.SetParent(parent, false);
        img.sprite = sp; img.color = color; img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(height * sp.rect.width / sp.rect.height, height);
        return img;
    }

    static uint Fnv1a(string s)
    {
        uint h = 0x811C9DC5;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(s)) { h ^= b; h *= 0x01000193; }
        return h;
    }

    /// <summary>A Paithani border (gold zari triangles on maroon silk) along a strip of the parent, `height` units tall.</summary>
    /// <summary>A panel as frosted glass over the picture behind it: translucent dark, a hairline light edge.</summary>
    public static void Glass(Image panel, float alpha = 0.58f)
    {
        if (panel == null) return;
        panel.sprite = Rounded; panel.type = Image.Type.Sliced;
        panel.color = new Color(0.05f, 0.06f, 0.09f, alpha);
        var edge = panel.gameObject.GetComponent<Outline>() ?? panel.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(1f, 1f, 1f, 0.12f); edge.effectDistance = new Vector2(1f, -1f); edge.useGraphicAlpha = false;
    }

    public static Image Paithani(Transform parent, float xMin, float yMin, float xMax, float yMax, float height)
    {
        var sp = ThemeSprite("tile_paithani");
        var img = Area(parent, "Paithani", xMin, yMin, xMax, yMax).gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        if (sp == null) { img.color = Selected; return img; }
        img.sprite = sp; img.type = Image.Type.Tiled;
        img.pixelsPerUnitMultiplier = sp.rect.height / Mathf.Max(1f, height);
        var rt = img.rectTransform;
        rt.pivot = new Vector2(0.5f, yMin >= 0.5f ? 1f : 0f);          // near the top it hangs down, near the bottom it stands up
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        return img;
    }

    /// <summary>The 2027 accent: a saffron - kumkum - violet sunset gradient filling a button (clipped to its rounded shape).</summary>
    public static void SunsetFill(Image button)
    {
        var sp = ThemeSprite("grad_sunset");
        if (sp == null || button == null) return;
        if (button.GetComponent<Mask>() == null) button.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        var g = new GameObject("Sunset", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        g.transform.SetParent(button.transform, false);
        g.transform.SetAsFirstSibling();
        Place(g.rectTransform, 0f, 0f, 1f, 1f);
        g.sprite = sp; g.raycastTarget = false;
    }

    /// <summary>Shows a picture icon on a round button instead of its font glyph; the picture follows the glyph's tint.</summary>
    public static Image UseIcon(Btn b, string name, float scale = 0.62f)
    {
        var sp = IconSprite(name);
        if (sp == null || b == null) return null;
        var img = new GameObject("Icon_" + name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.transform.SetParent(b.image.transform, false);
        float m = (1f - scale) * 0.5f;
        Place(img.rectTransform, m, m, 1f - m, 1f - m);
        img.sprite = sp; img.preserveAspect = true; img.raycastTarget = false;
        if (b.icon != null) { b.icon.text = ""; img.gameObject.AddComponent<TintFromText>().source = b.icon; }
        return img;
    }

    /// <summary>Keeps a picture icon the colour its button gives the (now empty) glyph.</summary>
    public class TintFromText : MonoBehaviour
    {
        public Text source;
        Image img;
        void Awake() { img = GetComponent<Image>(); }
        void LateUpdate() { if (source != null && img.color != source.color) img.color = source.color; }
    }

    public static Text Icon(Transform parent, string glyph, int size, Color? color = null)
    {
        var t = Label(parent, glyph, size, TextAnchor.MiddleCenter, color);
        t.font = Icons != null ? Icons : Font;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    /// <summary>A soft shadow under a panel (drawn as a blurred rounded rect behind it).</summary>
    public static void Shadow(RectTransform target, float spread = 24f, float alpha = 0.45f)
    {
        var sh = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
        sh.transform.SetParent(target.parent, false);
        sh.transform.SetSiblingIndex(target.GetSiblingIndex());
        var rt = (RectTransform)sh.transform;
        rt.anchorMin = target.anchorMin; rt.anchorMax = target.anchorMax; rt.pivot = target.pivot;
        rt.anchoredPosition = target.anchoredPosition + new Vector2(0f, -8f);
        rt.sizeDelta = target.sizeDelta + new Vector2(spread * 2f, spread * 2f);
        rt.offsetMin = target.offsetMin - new Vector2(spread, spread + 8f);
        rt.offsetMax = target.offsetMax + new Vector2(spread, spread - 8f);
        var img = sh.GetComponent<Image>();
        img.sprite = Soft; img.type = Image.Type.Sliced; img.color = new Color(0f, 0f, 0f, alpha); img.raycastTarget = false;
    }

    // ---- buttons -----------------------------------------------------------------------------

    public class Btn
    {
        public Button button;
        public Image image;
        public Text text;
        public Text icon;
        public Color normal;
        public void Paint(Color c)
        {
            image.color = c;
            // dark text on the yellow accent, light text elsewhere
            bool light = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f > 0.6f && c.a > 0.5f;
            var tc = light ? Dark : Text;
            if (text != null) text.color = tc;
            if (icon != null) icon.color = tc;
        }
    }

    /// <summary>A rounded button with an optional icon on the left of the label. Laid out by its parent if it has a layout group.</summary>
    public static Btn MakeButton(Transform parent, string label, int fontSize, Color bg, UnityAction onClick, float prefW = -1f, float prefH = -1f, string iconGlyph = null)
    {
        var go = new GameObject("Button_" + label.Replace("\n", " "), typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = Rounded; img.type = Image.Type.Sliced; img.color = bg;
        var b = go.GetComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.None;
        if (onClick != null) b.onClick.AddListener(onClick);
        go.AddComponent<ButtonFeel>();
        Size(go.transform, prefW, prefH);

        var btn = new Btn { button = b, image = img, normal = bg };
        float left = 14f;
        if (!string.IsNullOrEmpty(iconGlyph))
        {
            btn.icon = Icon(go.transform, iconGlyph, Mathf.RoundToInt(fontSize * 1.15f));
            var irt = btn.icon.rectTransform;
            irt.anchorMin = new Vector2(0f, 0f); irt.anchorMax = new Vector2(0f, 1f); irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(22f, 0f); irt.sizeDelta = new Vector2(fontSize * 1.3f, 0f);
            left = 22f + fontSize * 1.4f;
        }
        bool iconOnly = string.IsNullOrEmpty(label) && btn.icon != null && fontSize < 0;
        if (!iconOnly)                                     // always a text component, even if the label starts empty
        {
            var text = Label(go.transform, label ?? "", fontSize, TextAnchor.MiddleCenter, null, -1f, true);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, 4f); rt.offsetMax = new Vector2(-14f, -4f);
            text.resizeTextForBestFit = true;
            text.resizeTextMaxSize = fontSize;
            text.resizeTextMinSize = Mathf.Max(14, fontSize / 2);
            btn.text = text;
        }
        else
        {
            Fit(btn.icon);                       // icon-only button: centred icon
            btn.icon.rectTransform.anchoredPosition = Vector2.zero;
        }
        btn.Paint(bg);
        return btn;
    }

    /// <summary>A round icon button at a fixed position (HUD style).</summary>
    public static Btn RoundIcon(Transform parent, string name, string glyph, Vector2 anchor, Vector2 pos, float size, UnityAction onClick = null, Color? bg = null)
    {
        var img = Img(parent, name, Circle, bg ?? HudGlass, anchor, pos, new Vector2(size, size));
        var b = img.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.None;
        if (onClick != null) b.onClick.AddListener(onClick);
        img.gameObject.AddComponent<ButtonFeel>();
        var icon = Fit(Icon(img.transform, glyph, Mathf.RoundToInt(size * 0.46f)));
        return new Btn { button = b, image = img, icon = icon, normal = img.color };
    }

    // ---- animation helpers -------------------------------------------------------------------

    public static CanvasGroup Group(GameObject go)
    {
        var g = go.GetComponent<CanvasGroup>();
        return g != null ? g : go.AddComponent<CanvasGroup>();
    }

    /// <summary>Fades a CanvasGroup (unscaled time, so it also works while the game is paused).</summary>
    public static IEnumerator Fade(CanvasGroup g, float from, float to, float seconds, float delay = 0f)
    {
        g.alpha = from;
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        g.alpha = to;
    }

    /// <summary>Slides a rect from an offset to where it is now, while fading in.</summary>
    public static IEnumerator SlideIn(RectTransform rt, Vector2 offset, float seconds, float delay = 0f)
    {
        var g = Group(rt.gameObject);
        var end = rt.anchoredPosition;
        g.alpha = 0f; rt.anchoredPosition = end + offset;
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / seconds), 3f);     // ease-out cubic
            rt.anchoredPosition = Vector2.LerpUnclamped(end + offset, end, k);
            g.alpha = k;
            yield return null;
        }
        rt.anchoredPosition = end; g.alpha = 1f;
    }

    // ---- generated sprites ------------------------------------------------------------------

    static Sprite MakeRounded(int n, float rad)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(rad - x, 0f, x - (n - 1 - rad));
                float dy = Mathf.Max(rad - y, 0f, y - (n - 1 - rad));
                px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(rad - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f));
            }
        tex.SetPixels(px); tex.Apply();
        float b = rad + 2f;
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    /// <summary>Filled circle (inner = 0) or a ring (inner = fraction of the radius left empty).</summary>
    static Sprite MakeCircle(int n, float inner)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        float c = (n - 1) * 0.5f, r = n * 0.5f - 1f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp01(r - d + 0.5f);
                if (inner > 0f) a *= Mathf.Clamp01(d - r * inner + 0.5f);
                px[y * n + x] = new Color(1, 1, 1, a);
            }
        tex.SetPixels(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>A soft-edged blob for shadows and glows (9-sliced).</summary>
    static Sprite MakeSoft(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        float h = n * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x - h + 0.5f) - 2f) / (h - 2f);
                float dy = Mathf.Max(0f, Mathf.Abs(y - h + 0.5f) - 2f) / (h - 2f);
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                px[y * n + x] = new Color(0, 0, 0, Mathf.SmoothStep(1f, 0f, d));
            }
        tex.SetPixels(px); tex.Apply();
        float b = n * 0.5f - 1f;
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }
}

/// <summary>Small press feedback for every button: shrinks a little while held.</summary>
public class ButtonFeel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    float target = 1f, scale = 1f;
    public void OnPointerDown(PointerEventData e) { target = 0.94f; }
    public void OnPointerUp(PointerEventData e) { target = 1f; }
    public void OnPointerExit(PointerEventData e) { target = 1f; }
    void Update()
    {
        if (Mathf.Approximately(scale, target)) return;
        scale = Mathf.MoveTowards(scale, target, Time.unscaledDeltaTime * 2.5f);
        transform.localScale = new Vector3(scale, scale, 1f);
    }
}


/// <summary>A key art's slow drift: 6 % closer over 24 s, there and back.</summary>
public class KenBurns : MonoBehaviour
{
    float t;
    void Update()
    {
        t += Time.unscaledDeltaTime;
        float k = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI / 24f);
        transform.localScale = Vector3.one * (1f + 0.06f * k);
    }
}
