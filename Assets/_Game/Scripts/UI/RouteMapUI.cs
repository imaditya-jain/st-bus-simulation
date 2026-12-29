using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Map boxes of the map pictures made by tools/make_art.py (kept for other screens).</summary>
public static class MapData
{
    public struct Box { public float lon0, lon1, lat0, lat1; public string texture; }
    public static readonly Box Vidarbha = new Box { lon0 = 75.9f, lon1 = 80.9f, lat0 = 18.9f, lat1 = 21.9f, texture = "Map/map_vidarbha" };
    public static readonly Box Pune = new Box { lon0 = 73.2f, lon1 = 74.05f, lat0 = 18.42f, lat1 = 18.92f, texture = "Map/map_pune" };
    public static Vector2 On(Box b, Vector2 latLon) => new Vector2((latLon.y - b.lon0) / (b.lon1 - b.lon0), (latLon.x - b.lat0) / (b.lat1 - b.lat0));
}

/// <summary>
/// Vector map layers drawn as one UI mesh: the land of Maharashtra, its big rivers, the real roads (other roads thin,
/// the playable routes white, locked ones grey and dashed, the chosen one ST yellow over a dark casing). Lines keep their
/// width on screen at any zoom. Coordinates are map units: x = longitude x cos(20 deg), y = latitude.
/// </summary>
public class MapGraphic : MaskableGraphic
{
    public struct Line { public Vector2[] pts; public float width; public Color color; public bool dashed; }
    public readonly List<Line> lines = new List<Line>();
    public readonly List<(Vector2[] poly, List<int> tris, Color color)> fills = new List<(Vector2[], List<int>, Color)>();
    public Vector2 centre = new Vector2(77.5f * MapView.CosLat, 20.3f);
    public float pixelsPerUnit = 300f;

    public Vector2 ToLocal(Vector2 mapUnits) => (mapUnits - centre) * pixelsPerUnit;
    public Vector2 ToMap(Vector2 local) => local / pixelsPerUnit + centre;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var vert = UIVertex.simpleVert;
        var r = rectTransform.rect;
        foreach (var (poly, tris, color) in fills)
        {
            int start = vh.currentVertCount;
            vert.color = color;
            foreach (var p in poly) { vert.position = ToLocal(p); vh.AddVert(vert); }
            for (int i = 0; i + 2 < tris.Count; i += 3) vh.AddTriangle(start + tris[i], start + tris[i + 1], start + tris[i + 2]);
        }
        foreach (var l in lines)
        {
            float hw = l.width * 0.5f;
            float run = 0f;
            for (int i = 1; i < l.pts.Length; i++)
            {
                var a = ToLocal(l.pts[i - 1]); var b = ToLocal(l.pts[i]);
                var d = b - a; float len = d.magnitude;
                if (len < 0.01f) continue;
                // skip what is far outside the view
                if (Mathf.Max(a.x, b.x) < r.xMin - 50f || Mathf.Min(a.x, b.x) > r.xMax + 50f || Mathf.Max(a.y, b.y) < r.yMin - 50f || Mathf.Min(a.y, b.y) > r.yMax + 50f) { run += len; continue; }
                if (l.dashed)
                {
                    // 10 px dashes, 8 px gaps, continuing across the vertices
                    for (float t = 0f; t < len;)
                    {
                        float phase = (run + t) % 18f;
                        float seg = phase < 10f ? Mathf.Min(10f - phase, len - t) : Mathf.Min(18f - phase, len - t);
                        if (phase < 10f) Segment(vh, a + d * (t / len), a + d * ((t + seg) / len), hw, l.color);
                        t += Mathf.Max(seg, 0.5f);
                    }
                }
                else Segment(vh, a - d / len * hw * 0.6f, b + d / len * hw * 0.6f, hw, l.color);   // overlap at the joints
                run += len;
            }
        }
    }

    static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float hw, Color c)
    {
        var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * hw;
        int s = vh.currentVertCount;
        var v = UIVertex.simpleVert; v.color = c;
        v.position = a - n; vh.AddVert(v); v.position = a + n; vh.AddVert(v);
        v.position = b + n; vh.AddVert(v); v.position = b - n; vh.AddVert(v);
        vh.AddTriangle(s, s + 1, s + 2); vh.AddTriangle(s, s + 2, s + 3);
    }
}

/// <summary>The map's viewport: drag to pan, pinch or scroll to zoom (around the fingers / the pointer), tap a road to pick its route.</summary>
public class MapView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IScrollHandler, IPointerClickHandler
{
    public const float CosLat = 0.9397f;            // cos(20 deg): keeps the map's shape around Vidarbha right
    public MapGraphic graphic;
    public Action changed;
    public Action<Vector2> tapped;                   // map units
    public float minPpu = 70f, maxPpu = 9000f;
    readonly Dictionary<int, Vector2> pointers = new Dictionary<int, Vector2>();
    float pinchStart, ppuStart; Vector2 pinchMid;
    bool dragged;

    public static Vector2 Unit(Vector2 latLon) => new Vector2(latLon.y * CosLat, latLon.x);

    Vector2 Local(Vector2 screen, Camera cam)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(graphic.rectTransform, screen, cam, out var l);
        return l;
    }

    public void OnPointerDown(PointerEventData e)
    {
        pointers[e.pointerId] = e.position; dragged = false;
        if (pointers.Count == 2) { var p = new List<Vector2>(pointers.Values); pinchStart = Vector2.Distance(p[0], p[1]); ppuStart = graphic.pixelsPerUnit; pinchMid = (p[0] + p[1]) * 0.5f; }
    }

    public void OnPointerUp(PointerEventData e) { pointers.Remove(e.pointerId); }

    public void OnDrag(PointerEventData e)
    {
        dragged = true;
        pointers[e.pointerId] = e.position;
        if (pointers.Count >= 2)
        {
            var p = new List<Vector2>(pointers.Values);
            float dist = Vector2.Distance(p[0], p[1]);
            ZoomAt(Local(pinchMid, e.pressEventCamera), Mathf.Clamp(ppuStart * dist / Mathf.Max(1f, pinchStart), minPpu, maxPpu));
            return;
        }
        var scale = graphic.canvas != null ? graphic.canvas.scaleFactor : 1f;
        graphic.centre -= e.delta / scale / graphic.pixelsPerUnit;
        Clamp();
        changed?.Invoke();
    }

    public void OnScroll(PointerEventData e)
    {
        ZoomAt(Local(e.position, e.enterEventCamera), Mathf.Clamp(graphic.pixelsPerUnit * Mathf.Pow(1.2f, e.scrollDelta.y), minPpu, maxPpu));
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (dragged) return;
        tapped?.Invoke(graphic.ToMap(Local(e.position, e.pressEventCamera)));
    }

    /// <summary>Zoom keeping the map point under `local` where it is.</summary>
    public void ZoomAt(Vector2 local, float ppu)
    {
        var anchor = graphic.ToMap(local);
        graphic.pixelsPerUnit = ppu;
        graphic.centre = anchor - local / ppu;
        Clamp();
        changed?.Invoke();
    }

    public void Zoom(float factor) => ZoomAt(Vector2.zero, Mathf.Clamp(graphic.pixelsPerUnit * factor, minPpu, maxPpu));

    /// <summary>Frames a box of map units.</summary>
    public void Fit(Vector2 min, Vector2 max, float margin = 0.15f)
    {
        var size = graphic.rectTransform.rect.size;
        var span = max - min;
        float ppu = Mathf.Min(size.x / Mathf.Max(0.01f, span.x), size.y / Mathf.Max(0.01f, span.y)) * (1f - margin);
        graphic.pixelsPerUnit = Mathf.Clamp(ppu, minPpu, maxPpu);
        graphic.centre = (min + max) * 0.5f;
        changed?.Invoke();
    }

    void Clamp()
    {
        graphic.centre.x = Mathf.Clamp(graphic.centre.x, 72.5f * CosLat, 81f * CosLat);
        graphic.centre.y = Mathf.Clamp(graphic.centre.y, 15.5f, 22.2f);
    }
}

/// <summary>
/// Route map: Maharashtra with every town of the game connected by its real roads. Pinch, scroll or use the buttons to
/// zoom, drag to move, tap a road (or a route in the list) to choose it. The chosen route is ST yellow; open routes white;
/// locked routes grey and dashed (they open as you finish more trips); other real roads thin, with their NH / SH number.
/// </summary>
public class RouteMapUI : MonoBehaviour
{
    public Action onClose, onChanged;

    MapGraphic graphic;
    MapView view;
    RectTransform labelLayer;
    readonly List<(UiKit.Btn btn, RouteInfo route)> cards = new List<(UiKit.Btn, RouteInfo)>();
    readonly List<(RectTransform rt, Vector2 unit, int rank)> townLabels = new List<(RectTransform, Vector2, int)>();
    readonly List<(RectTransform rt, Vector2 unit)> roadLabels = new List<(RectTransform, Vector2)>();
    Text detail;

    static readonly Color Land = new Color(0.12f, 0.15f, 0.17f, 1f), Water = new Color(0.20f, 0.42f, 0.62f, 0.85f), OtherRoad = new Color(0.62f, 0.66f, 0.70f, 0.65f);

    public static RouteMapUI Open(Transform canvas)
    {
        var root = UiKit.Fill(canvas, new Color(0.03f, 0.04f, 0.06f, 0.98f), "RouteMap");
        var ui = root.gameObject.AddComponent<RouteMapUI>();
        ui.Build((RectTransform)root.transform);
        return ui;
    }

    void Build(RectTransform root)
    {
        var title = UiKit.Label(root, "ROUTE MAP", 48, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(title.rectTransform, 0.025f, 0.91f, 0.25f, 0.985f);
        var tabs = UiKit.HBox(root, "Regions", 10f);
        UiKit.Place(tabs, 0.22f, 0.915f, 0.66f, 0.98f);
        UiKit.MakeButton(tabs, "MAHARASHTRA", 26, UiKit.Button, () => FitAll(), -1f, -1f, Ic.Place);
        UiKit.MakeButton(tabs, "VIDARBHA", 26, UiKit.Button, () => view.Fit(MapView.Unit(new Vector2(19.8f, 76.6f)), MapView.Unit(new Vector2(21.6f, 79.4f)), 0.05f), -1f, -1f, Ic.Place);
        UiKit.MakeButton(tabs, "PUNE", 26, UiKit.Button, () => view.Fit(MapView.Unit(new Vector2(18.4f, 73.2f)), MapView.Unit(new Vector2(18.9f, 74.0f)), 0.05f), -1f, -1f, Ic.Place);
        UiKit.RoundIcon(root, "Close", Ic.Close, new Vector2(1f, 1f), new Vector2(-70f, -60f), 84f, Close, UiKit.Panel).image.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        // map viewport
        var frame = UiKit.Box(root, "MapFrame", new Vector2(0f, 0f), new Vector2(36f, 40f), new Vector2(1250f, 940f));
        var bg = frame.gameObject.AddComponent<Image>(); bg.sprite = UiKit.Rounded; bg.type = Image.Type.Sliced; bg.color = new Color(0.06f, 0.09f, 0.12f, 1f);
        frame.gameObject.AddComponent<RectMask2D>();
        graphic = new GameObject("Vector", typeof(RectTransform)).AddComponent<MapGraphic>();
        graphic.transform.SetParent(frame, false);
        UiKit.Place(graphic.rectTransform, 0f, 0f, 1f, 1f);
        graphic.raycastTarget = true;
        view = frame.gameObject.AddComponent<MapView>();
        view.graphic = graphic;
        view.changed = Redraw;
        view.tapped = Tapped;
        labelLayer = UiKit.Area(frame, "Labels", 0f, 0f, 1f, 1f);
        var zoom = UiKit.VBox(frame, "Zoom", 12f);
        zoom.anchorMin = zoom.anchorMax = new Vector2(1f, 1f); zoom.pivot = new Vector2(1f, 1f); zoom.anchoredPosition = new Vector2(-18f, -18f); zoom.sizeDelta = new Vector2(84f, 290f);
        UiKit.MakeButton(zoom, "+", 52, UiKit.Panel, () => view.Zoom(1.6f), 84f, 84f);
        UiKit.MakeButton(zoom, "−", 52, UiKit.Panel, () => view.Zoom(1f / 1.6f), 84f, 84f);
        UiKit.MakeButton(zoom, "", 30, UiKit.Panel, FitSelected, 84f, 84f, Ic.Route);
        var credit = UiKit.Label(frame, "Roads © OpenStreetMap contributors (OSRM)  ·  outline and rivers: Natural Earth", 18, TextAnchor.LowerRight, UiKit.Muted);
        UiKit.Place(credit.rectTransform, 0.3f, 0.005f, 0.99f, 0.045f);
        credit.raycastTarget = false;
        var hint = UiKit.Label(frame, "Drag to move · pinch or scroll to zoom · tap a road to choose it", 20, TextAnchor.LowerLeft, UiKit.Muted);
        UiKit.Place(hint.rectTransform, 0.015f, 0.005f, 0.6f, 0.045f);
        hint.raycastTarget = false;

        BuildLayers();
        BuildList(root);
        StartCoroutine(FirstFit());
        StartCoroutine(UiKit.SlideIn(frame, new Vector2(0f, -60f), 0.35f));
    }

    System.Collections.IEnumerator FirstFit()
    {
        yield return null;                      // the frame needs its laid-out size
        FitSelected();
    }

    // ------------------------------------------------------------------ layers

    void BuildLayers()
    {
        // land
        var outline = Array.ConvertAll(RouteData.Outline, MapView.Unit);
        graphic.fills.Add((outline, Triangulate(outline), Land));
        graphic.lines.Add(new MapGraphic.Line { pts = outline, width = 2.5f, color = new Color(0.95f, 0.72f, 0.2f, 0.55f) });
        foreach (var (name, line) in RouteData.Rivers)
            graphic.lines.Add(new MapGraphic.Line { pts = Array.ConvertAll(line, MapView.Unit), width = 2f, color = Water });
        Redraw();
    }

    void RebuildRoads()
    {
        // keep the land and rivers (first entries), redraw the roads in the right order (selected last = on top)
        int keep = 1 + RouteData.Rivers.Length;
        graphic.lines.RemoveRange(keep, graphic.lines.Count - keep);
        float z = Mathf.Clamp(graphic.pixelsPerUnit / 300f, 1f, 2.2f);
        foreach (var (from, to, road, line) in RouteData.Links)
            graphic.lines.Add(new MapGraphic.Line { pts = Array.ConvertAll(line, MapView.Unit), width = 2.5f * z, color = OtherRoad });
        RouteInfo sel = BusCatalog.GetRoute(SessionConfig.RouteId);
        foreach (var r in BusCatalog.Routes)
        {
            if (r == sel || !RouteData.Lines.TryGetValue(r.id, out var pts)) continue;
            var u = Array.ConvertAll(pts, MapView.Unit);
            if (r.Unlocked) graphic.lines.Add(new MapGraphic.Line { pts = u, width = 7f * z, color = new Color(0f, 0f, 0f, 0.5f) });
            graphic.lines.Add(new MapGraphic.Line { pts = u, width = 4.5f * z, color = !r.Unlocked ? new Color(0.6f, 0.62f, 0.66f, 0.8f) : r.id.Contains("samruddhi") ? new Color(0.4f, 0.7f, 1f, 1f) : new Color(1f, 1f, 1f, 0.92f), dashed = !r.Unlocked });
        }
        if (sel != null && RouteData.Lines.TryGetValue(sel.id, out var sp))
        {
            var u = Array.ConvertAll(sp, MapView.Unit);
            graphic.lines.Add(new MapGraphic.Line { pts = u, width = 13f * z, color = new Color(0f, 0f, 0f, 0.65f) });
            graphic.lines.Add(new MapGraphic.Line { pts = u, width = 8f * z, color = UiKit.Selected });
        }
    }

    void Redraw()
    {
        RebuildRoads();
        graphic.SetVerticesDirty();
        PlaceLabels();
    }

    // ------------------------------------------------------------------ labels

    static int Rank(string id) => id == "NAGPUR" || id == "PUNE" ? 0 : id == "AMRAVATI" || id == "AKOLA" || id == "WARDHA" ? 1 : RouteStand(id) ? 2 : 3;
    static bool RouteStand(string id) { foreach (var r in BusCatalog.Routes) if (r.fromId == id || r.finalStopId == id) return true; return false; }

    static string English(string id)
    {
        switch (id)
        {
            case "KARANJA": return "Karanja (Lad)";
            case "KARANJA_GHADGE": return "Karanja (Ghadge)";
            case "TALEGAON_DABHADE": return "Talegaon Dabhade";
            case "PUNE": return "Pune";
            default: return id.Substring(0, 1) + id.Substring(1).ToLowerInvariant();
        }
    }

    void PlaceLabels()
    {
        if (townLabels.Count == 0)
        {
            foreach (var kv in RouteData.Towns)
            {
                int rank = Rank(kv.Key);
                var dot = UiKit.Img(labelLayer, kv.Key, UiKit.Circle, rank <= 1 ? UiKit.Selected : rank == 2 ? Color.white : new Color(0.8f, 0.82f, 0.86f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (rank == 0 ? 22f : rank == 1 ? 17f : rank == 2 ? 13f : 9f));
                dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                dot.raycastTarget = false;
                var t = UiKit.Label(dot.transform, English(kv.Key), rank == 0 ? 30 : rank == 1 ? 26 : rank == 2 ? 22 : 19, TextAnchor.MiddleLeft, rank <= 1 ? Color.white : new Color(0.85f, 0.87f, 0.9f), -1f, rank <= 2);
                var tr = t.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(1f, 0.5f); tr.pivot = new Vector2(0f, 0.5f); tr.sizeDelta = new Vector2(320f, 40f); tr.anchoredPosition = new Vector2(8f, 0f);
                t.raycastTarget = false;
                var sh = t.gameObject.AddComponent<Outline>(); sh.effectColor = new Color(0f, 0f, 0f, 0.85f); sh.effectDistance = new Vector2(2f, -2f);
                townLabels.Add((dot.rectTransform, MapView.Unit(kv.Value.latLon), rank));
            }
            foreach (var (from, to, road, line) in RouteData.Links)
            {
                if (string.IsNullOrEmpty(road) || line.Length < 2) continue;
                var mid = line[line.Length / 2];
                var b = UiKit.Img(labelLayer, "Road_" + road, UiKit.Rounded, new Color(0.1f, 0.35f, 0.75f, 0.95f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(86f, 30f));
                b.rectTransform.pivot = new Vector2(0.5f, 0.5f); b.raycastTarget = false;
                var t = UiKit.Label(b.transform, road, 18, TextAnchor.MiddleCenter, Color.white, -1f, true); UiKit.Fit(t); t.raycastTarget = false;
                roadLabels.Add((b.rectTransform, MapView.Unit(mid)));
            }
        }
        float ppu = graphic.pixelsPerUnit;
        foreach (var (rt, unit, rank) in townLabels)
        {
            rt.anchoredPosition = graphic.ToLocal(unit);
            // small places only once zoomed in (declutter)
            rt.gameObject.SetActive(rank <= 1 || (rank == 2 && ppu > 220f) || ppu > 700f);
        }
        foreach (var (rt, unit) in roadLabels) { rt.anchoredPosition = graphic.ToLocal(unit); rt.gameObject.SetActive(ppu > 380f); }
    }

    // ------------------------------------------------------------------ picking

    void Tapped(Vector2 unit)
    {
        // the nearest playable road within 24 px of the tap
        RouteInfo best = null; float bd = 24f / graphic.pixelsPerUnit;
        foreach (var r in BusCatalog.Routes)
        {
            if (!RouteData.Lines.TryGetValue(r.id, out var pts)) continue;
            for (int i = 1; i < pts.Length; i++)
            {
                var a = MapView.Unit(pts[i - 1]); var b = MapView.Unit(pts[i]);
                var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(unit - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                float d = Vector2.Distance(unit, a + ab * t);
                if (d < bd) { bd = d; best = r; }
            }
        }
        if (best != null) Pick(best);
    }

    void BuildList(RectTransform root)
    {
        var panel = UiKit.Box(root, "Routes", new Vector2(1f, 0f), new Vector2(-36f, 40f), new Vector2(590f, 940f));
        var pimg = panel.gameObject.AddComponent<Image>(); pimg.sprite = UiKit.Rounded; pimg.type = Image.Type.Sliced; pimg.color = UiKit.Panel;
        var listArea = UiKit.Area(panel, "List", 0f, 0.27f, 1f, 1f, 16f);
        listArea.gameObject.AddComponent<RectMask2D>();
        var scroll = listArea.gameObject.AddComponent<ScrollRect>();
        var content = UiKit.VBox(listArea, "Cards", 10f, 6f, TextAnchor.UpperCenter);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;
        foreach (var r in BusCatalog.Routes)
        {
            var route = r;
            var b = UiKit.MakeButton(content, "", 26, UiKit.Button, () => Pick(route), -1f, 96f);
            var n = UiKit.Label(b.button.transform, r.name.ToUpperInvariant(), 26, TextAnchor.MiddleLeft, Color.white, -1f, true);
            UiKit.Place(n.rectTransform, 0.05f, 0.5f, 0.86f, 0.97f);
            var i = UiKit.Label(b.button.transform, r.Unlocked ? $"{r.DriveText}  •  {r.info}" : $"Opens after {r.unlockTrips} trips  •  {r.DriveKm:0} km", 20, TextAnchor.MiddleLeft, UiKit.Muted);
            UiKit.Place(i.rectTransform, 0.05f, 0.04f, 0.98f, 0.52f);
            i.resizeTextForBestFit = true; i.resizeTextMaxSize = 20; i.resizeTextMinSize = 14;
            if (!r.Unlocked) { var lk = UiKit.Icon(b.button.transform, Ic.Lock, 34, UiKit.Muted); UiKit.Place(lk.rectTransform, 0.86f, 0.4f, 0.98f, 1f); }
            cards.Add((b, r));
        }
        detail = UiKit.Label(panel, "", 22, TextAnchor.UpperLeft, UiKit.Text);
        UiKit.Place(detail.rectTransform, 0.05f, 0.12f, 0.95f, 0.26f);
        var done = UiKit.MakeButton(panel, "DONE", 34, UiKit.Selected, Close, -1f, -1f, Ic.Check);
        UiKit.Place((RectTransform)done.button.transform, 0.05f, 0.02f, 0.95f, 0.105f);
        StartCoroutine(UiKit.SlideIn(panel, new Vector2(80f, 0f), 0.35f, 0.05f));
        RefreshList();
    }

    void Pick(RouteInfo r)
    {
        if (!r.Unlocked) { detail.text = $"{r.name} opens after {r.unlockTrips} finished trips (you have {SaveSystem.Data.trips})."; return; }
        SessionConfig.RouteId = r.id;
        RefreshList();
        FitSelected();
        onChanged?.Invoke();
    }

    void FitSelected()
    {
        var sel = BusCatalog.GetRoute(SessionConfig.RouteId);
        if (sel == null || !RouteData.Lines.TryGetValue(sel.id, out var pts)) { FitAll(); return; }
        Vector2 min = Vector2.one * 1e9f, max = -Vector2.one * 1e9f;
        foreach (var p in pts) { var u = MapView.Unit(p); min = Vector2.Min(min, u); max = Vector2.Max(max, u); }
        var pad = (max - min) * 0.25f + Vector2.one * 0.05f;
        view.Fit(min - pad, max + pad, 0.05f);
    }

    void FitAll() => view.Fit(MapView.Unit(new Vector2(15.6f, 72.6f)), MapView.Unit(new Vector2(22.1f, 80.9f)), 0.04f);

    void RefreshList()
    {
        foreach (var (btn, r) in cards)
            btn.Paint(r.id == SessionConfig.RouteId ? new Color(1f, 0.72f, 0.05f, 0.3f) : r.Unlocked ? UiKit.Button : new Color(1f, 1f, 1f, 0.04f));
        var route = BusCatalog.GetRoute(SessionConfig.RouteId);
        if (route != null) detail.text = $"{route.name}  •  {route.road}\n{route.DriveText} drive  (the real road: {route.km:0} km, {(int)(route.busMinutes / 60)} h {(int)route.busMinutes % 60:00} m by bus)\n{route.info}";
        if (graphic != null) Redraw();
    }

    void Close()
    {
        onClose?.Invoke();
        Destroy(gameObject);
    }

    // ------------------------------------------------------------------ geometry

    /// <summary>Ear clipping for a simple polygon (either winding); returns index triples.</summary>
    static List<int> Triangulate(Vector2[] p)
    {
        var idx = new List<int>(); for (int i = 0; i < p.Length; i++) idx.Add(i);
        if (p.Length > 2 && (p[0] - p[p.Length - 1]).sqrMagnitude < 1e-10f) idx.RemoveAt(idx.Count - 1);
        float area = 0f; for (int i = 0; i < idx.Count; i++) { var a = p[idx[i]]; var b = p[idx[(i + 1) % idx.Count]]; area += a.x * b.y - b.x * a.y; }
        if (area < 0f) idx.Reverse();
        var tris = new List<int>();
        int guard = 0;
        while (idx.Count > 3 && guard++ < 20000)
        {
            bool cut = false;
            for (int k = 0; k < idx.Count; k++)
            {
                int i0 = idx[(k + idx.Count - 1) % idx.Count], i1 = idx[k], i2 = idx[(k + 1) % idx.Count];
                var a = p[i0]; var b = p[i1]; var c = p[i2];
                if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 0f) continue;
                bool inside = false;
                foreach (int j in idx)
                {
                    if (j == i0 || j == i1 || j == i2) continue;
                    if (InTri(p[j], a, b, c)) { inside = true; break; }
                }
                if (inside) continue;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                idx.RemoveAt(k); cut = true; break;
            }
            if (!cut) break;
        }
        if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
        return tris;
    }

    static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }
}
