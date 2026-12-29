using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Where the places and roads are, for the route map (latitude, longitude). Maps made by tools/make_art.py from Natural Earth.</summary>
public static class MapData
{
    // the close-up map texture (Resources/Map/map_vidarbha) covers this box
    public const float Lon0 = 77.55f, Lon1 = 79.35f, Lat0 = 20.55f, Lat1 = 21.35f;
    // the state map (Resources/Map/map_maharashtra)
    public const float SLon0 = 72.2f, SLon1 = 81.2f, SLat0 = 15.4f, SLat1 = 22.4f;

    public static readonly Dictionary<string, Vector2> Places = new Dictionary<string, Vector2>   // (lat, lon)
    {
        { "NAGPUR", new Vector2(21.146f, 79.088f) }, { "WARDHA", new Vector2(20.745f, 78.602f) }, { "AMRAVATI", new Vector2(20.937f, 77.779f) },
        { "BUTIBORI", new Vector2(20.93f, 78.945f) }, { "SELOO", new Vector2(20.845f, 78.705f) }, { "KONDHALI", new Vector2(21.15f, 78.62f) },
        { "KARANJA", new Vector2(21.095f, 78.40f) }, { "TALEGAON", new Vector2(21.035f, 78.17f) }, { "PULGAON", new Vector2(20.725f, 78.32f) },
        { "DHAMANGAON", new Vector2(20.79f, 78.13f) },
    };

    /// <summary>The road of each route as a line of (lat, lon) points through its stops.</summary>
    public static readonly Dictionary<string, Vector2[]> Roads = new Dictionary<string, Vector2[]>
    {
        { "nagpur_wardha", new[] { P("NAGPUR"), new Vector2(21.06f, 79.04f), P("BUTIBORI"), new Vector2(20.885f, 78.83f), P("SELOO"), P("WARDHA") } },
        { "nagpur_amravati", new[] { P("NAGPUR"), new Vector2(21.165f, 78.95f), P("KONDHALI"), P("KARANJA"), P("TALEGAON"), new Vector2(20.98f, 77.95f), P("AMRAVATI") } },
        { "wardha_amravati", new[] { P("WARDHA"), P("PULGAON"), P("DHAMANGAON"), new Vector2(20.85f, 77.95f), P("AMRAVATI") } },
        { "nagpur_wardha_samruddhi", new[] { P("NAGPUR"), new Vector2(21.105f, 79.02f), new Vector2(21.035f, 78.88f), new Vector2(20.93f, 78.74f), new Vector2(20.82f, 78.64f), P("WARDHA") } },
    };

    static Vector2 P(string id) => Places[id];

    /// <summary>0..1 position on the close-up map (x right, y up).</summary>
    public static Vector2 OnZoom(Vector2 latLon) => new Vector2((latLon.y - Lon0) / (Lon1 - Lon0), (latLon.x - Lat0) / (Lat1 - Lat0));
    public static Vector2 OnState(Vector2 latLon) => new Vector2((latLon.y - SLon0) / (SLon1 - SLon0), (latLon.x - SLat0) / (SLat1 - SLat0));
}

/// <summary>
/// Route map (from the main menu): the Vidarbha close-up with every route drawn on it (the chosen one in ST yellow),
/// Maharashtra in the corner with the area marked, and the route list with distance, road type and stops.
/// </summary>
public class RouteMapUI : MonoBehaviour
{
    public Action onClose, onChanged;

    RawImage zoom;
    readonly Dictionary<string, List<Image>> lines = new Dictionary<string, List<Image>>();
    readonly List<(UiKit.Btn btn, RouteInfo route)> cards = new List<(UiKit.Btn, RouteInfo)>();
    Text detail;

    public static RouteMapUI Open(Transform canvas)
    {
        var root = UiKit.Fill(canvas, new Color(0.02f, 0.03f, 0.05f, 0.94f), "RouteMap");
        var ui = root.gameObject.AddComponent<RouteMapUI>();
        ui.Build((RectTransform)root.transform);
        return ui;
    }

    void Build(RectTransform root)
    {
        var title = UiKit.Label(root, "ROUTE MAP  •  MAHARASHTRA", 48, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(title.rectTransform, 0.03f, 0.9f, 0.7f, 0.98f);
        UiKit.RoundIcon(root, "Close", Ic.Close, new Vector2(1f, 1f), new Vector2(-70f, -60f), 84f, Close, UiKit.Panel).image.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        // close-up map (keeps its aspect: 1600 x 761)
        var frame = UiKit.Box(root, "MapFrame", new Vector2(0f, 0f), new Vector2(40f, 50f), new Vector2(1240f, 590f));
        var shadow = frame.gameObject.AddComponent<Image>(); shadow.sprite = UiKit.Rounded; shadow.type = Image.Type.Sliced; shadow.color = new Color(1f, 0.72f, 0.05f, 0.35f);
        zoom = new GameObject("Vidarbha", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        zoom.transform.SetParent(frame, false);
        UiKit.Place(zoom.rectTransform, 0f, 0f, 1f, 1f);
        zoom.rectTransform.offsetMin = new Vector2(4f, 4f); zoom.rectTransform.offsetMax = new Vector2(-4f, -4f);
        zoom.texture = Resources.Load<Texture2D>("Map/map_vidarbha");
        zoom.raycastTarget = false;
        var lineLayer = UiKit.Area(zoom.transform, "Roads", 0f, 0f, 1f, 1f);
        foreach (var kv in MapData.Roads)
        {
            var list = new List<Image>();
            for (int i = 1; i < kv.Value.Length; i++) list.Add(Segment(lineLayer, MapData.OnZoom(kv.Value[i - 1]), MapData.OnZoom(kv.Value[i])));
            lines[kv.Key] = list;
        }
        var label = UiKit.Label(frame, "VIDARBHA  •  YOUR ROUTES", 26, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(label.rectTransform, 0.02f, 0.9f, 0.6f, 0.99f);

        // the whole state, top right of the map, with the area marked
        var state = new GameObject("State", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        state.transform.SetParent(root, false);
        var srt = state.rectTransform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0f, 1f);
        srt.anchoredPosition = new Vector2(40f, -110f); srt.sizeDelta = new Vector2(400f, 329f);
        state.texture = Resources.Load<Texture2D>("Map/map_maharashtra");
        state.raycastTarget = false;

        // routes list
        var panel = UiKit.Box(root, "Routes", new Vector2(1f, 0f), new Vector2(-40f, 50f), new Vector2(560f, 880f));
        var pimg = panel.gameObject.AddComponent<Image>(); pimg.sprite = UiKit.Rounded; pimg.type = Image.Type.Sliced; pimg.color = UiKit.Panel;
        var col = UiKit.VBox(panel, "Col", 10f, 24f, TextAnchor.UpperLeft);
        UiKit.Place(col, 0, 0, 1, 1);
        UiKit.Label(col, "CHOOSE A ROUTE", 26, TextAnchor.MiddleLeft, UiKit.Muted, 34f, true);
        foreach (var r in BusCatalog.Routes)
        {
            if (!r.available) continue;
            var route = r;
            var b = UiKit.MakeButton(col, "", 28, UiKit.Button, () => { SessionConfig.RouteId = route.id; Refresh(); onChanged?.Invoke(); }, -1f, 96f);
            var n = UiKit.Label(b.button.transform, r.name.ToUpperInvariant(), 28, TextAnchor.MiddleLeft, Color.white, -1f, true);
            UiKit.Place(n.rectTransform, 0.05f, 0.45f, 0.98f, 0.98f);
            var i = UiKit.Label(b.button.transform, $"{r.km:0} km  •  {r.info}", 22, TextAnchor.MiddleLeft, UiKit.Muted);
            UiKit.Place(i.rectTransform, 0.05f, 0.04f, 0.98f, 0.5f);
            cards.Add((b, r));
        }
        detail = UiKit.Label(col, "", 24, TextAnchor.UpperLeft, UiKit.Text, 150f);
        UiKit.MakeButton(col, "DONE", 36, UiKit.Selected, Close, -1f, 84f, Ic.Check);
        Refresh();
        StartCoroutine(UiKit.SlideIn(frame, new Vector2(0f, -60f), 0.35f));
        StartCoroutine(UiKit.SlideIn(panel, new Vector2(80f, 0f), 0.35f, 0.05f));
    }

    Image Segment(Transform parent, Vector2 a, Vector2 b)
    {
        var img = new GameObject("Road", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.transform.SetParent(parent, false);
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = a;
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        StartCoroutine(Fit(rt, a, b));
        return img;
    }

    /// <summary>Lengths and angles need the laid-out size of the map, so they are set one frame later.</summary>
    System.Collections.IEnumerator Fit(RectTransform rt, Vector2 a, Vector2 b)
    {
        yield return null;
        var size = zoom.rectTransform.rect.size;
        var d = new Vector2((b.x - a.x) * size.x, (b.y - a.y) * size.y);
        rt.sizeDelta = new Vector2(d.magnitude + 4f, rt.sizeDelta.y > 0f ? rt.sizeDelta.y : 6f);
        rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
    }

    void Refresh()
    {
        foreach (var kv in lines)
        {
            bool sel = kv.Key == SessionConfig.RouteId;
            bool expressway = kv.Key.Contains("samruddhi");
            foreach (var img in kv.Value)
            {
                img.color = sel ? UiKit.Selected : expressway ? new Color(0.35f, 0.6f, 1f, 0.8f) : new Color(1f, 1f, 1f, 0.55f);
                var rt = img.rectTransform;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, sel ? 12f : 6f);
                if (sel) img.transform.SetAsLastSibling();
            }
        }
        foreach (var (btn, r) in cards) btn.Paint(r.id == SessionConfig.RouteId ? new Color(1f, 0.72f, 0.05f, 0.3f) : UiKit.Button);
        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        string road = route.id.Contains("samruddhi") ? "Six-lane concrete expressway, crash barriers, no stops on the way. Fast but long gaps."
            : route.id == "nagpur_amravati" ? "Four-lane NH 53 (old NH 6) with a median; rumble strips before the villages."
            : "Two-lane state road through villages: speed breakers, tractors and autos.";
        detail.text = $"{route.name}\n{route.km:0} km  •  stops: {route.info}\n{road}";
    }

    void Close()
    {
        onClose?.Invoke();
        Destroy(gameObject);
    }
}
