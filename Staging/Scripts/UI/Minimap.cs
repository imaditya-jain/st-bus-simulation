using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Route map (top right, under the camera and pause buttons): the whole road as a line, the part already driven
/// in yellow, a dot for every stop (the next one larger and yellow), and the bus as an arrow pointing where it drives.
/// North is up. The map is drawn once into a texture; only the bus arrow and the driven line move.
/// </summary>
public class Minimap : MonoBehaviour
{
    const int Tex = 384;
    const float Size = 300f;

    BusController bus;
    RoadPath road;
    BusStop[] stops;
    RectTransform marker;
    RawImage drivenImage;
    Texture2D driven;
    Vector2 min, max;
    float scale;
    int drivenUpTo = -1;
    float timer;
    readonly List<(BusStop stop, Image dot)> dots = new List<(BusStop, Image)>();

    void Start()
    {
        bus = FindAnyObjectByType<BusController>();
        road = FindAnyObjectByType<RoadPath>();
        stops = FindObjectsByType<BusStop>();
        if (bus == null || road == null || road.points == null || road.points.Length < 2) { enabled = false; return; }

        // fit the road (plus the stands at both ends) into the square with a margin
        min = new Vector2(float.MaxValue, float.MaxValue); max = new Vector2(float.MinValue, float.MinValue);
        foreach (var p in road.points) Grow(p);
        foreach (var s in stops) Grow(s.transform.position);
        var span = max - min;
        float side = Mathf.Max(span.x, span.y) * 1.12f;
        var centre = (min + max) * 0.5f;
        min = centre - Vector2.one * side * 0.5f; max = centre + Vector2.one * side * 0.5f;
        scale = Tex / side;

        var canvas = UiKit.NewCanvas("MinimapCanvas", 4, transform);
        var frame = UiKit.Img(canvas, "Minimap", UiKit.Rounded, UiKit.HudGlass, new Vector2(1f, 1f), new Vector2(-32f, -120f), new Vector2(Size, Size));
        frame.raycastTarget = false;
        var mask = frame.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;

        var routeImg = new GameObject("Route", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        routeImg.transform.SetParent(frame.transform, false);
        UiKit.Place(routeImg.rectTransform, 0, 0, 1, 1);
        routeImg.texture = DrawRoute(new Color(1f, 1f, 1f, 0.55f), 5);
        routeImg.raycastTarget = false;

        driven = new Texture2D(Tex, Tex, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        driven.SetPixels32(new Color32[Tex * Tex]);
        driven.Apply();
        drivenImage = new GameObject("Driven", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        drivenImage.transform.SetParent(frame.transform, false);
        UiKit.Place(drivenImage.rectTransform, 0, 0, 1, 1);
        drivenImage.texture = driven; drivenImage.raycastTarget = false;

        // one dot per stop (bays of the same stand share a dot)
        var seen = new HashSet<string>();
        foreach (var s in stops)
        {
            if (!seen.Add(s.stopId)) continue;
            var dot = UiKit.Img(frame.transform, "Stop_" + s.stopId, UiKit.Circle, Color.white, new Vector2(0f, 0f), ToMap(s.transform.position), new Vector2(14f, 14f));
            dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dot.raycastTarget = false;
            dots.Add((s, dot));
        }

        var arrow = UiKit.Icon(frame.transform, "", 40, UiKit.Selected);     // Material "navigation" arrow
        marker = arrow.rectTransform;
        marker.anchorMin = marker.anchorMax = Vector2.zero; marker.pivot = new Vector2(0.5f, 0.5f);
        marker.sizeDelta = new Vector2(44f, 44f);
        var ring = UiKit.Img(marker, "Halo", UiKit.Circle, new Color(1f, 0.72f, 0.05f, 0.25f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56f, 56f));
        ring.rectTransform.pivot = new Vector2(0.5f, 0.5f); ring.transform.SetAsFirstSibling(); ring.raycastTarget = false;

        var north = UiKit.Label(frame.transform, "N", 22, TextAnchor.UpperCenter, UiKit.Muted, -1f, true);
        UiKit.Place(north.rectTransform, 0.42f, 0.88f, 0.58f, 0.99f);
    }

    void Grow(Vector3 p)
    {
        min = Vector2.Min(min, new Vector2(p.x, p.z));
        max = Vector2.Max(max, new Vector2(p.x, p.z));
    }

    Vector2 ToTex(Vector3 world) => new Vector2((world.x - min.x) * scale, (world.z - min.y) * scale);
    Vector2 ToMap(Vector3 world) => ToTex(world) * (Size / Tex);

    Texture2D DrawRoute(Color c, int width)
    {
        var tex = new Texture2D(Tex, Tex, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(new Color32[Tex * Tex]);
        for (int i = 1; i < road.points.Length; i += 2) Line(tex, ToTex(road.points[i - 1]), ToTex(road.points[i]), c, width);
        tex.Apply();
        return tex;
    }

    static void Line(Texture2D tex, Vector2 a, Vector2 b, Color c, int width)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b)));
        for (int s = 0; s <= steps; s++)
        {
            var p = Vector2.Lerp(a, b, s / (float)steps);
            for (int dy = -width / 2; dy <= width / 2; dy++)
                for (int dx = -width / 2; dx <= width / 2; dx++)
                {
                    int x = Mathf.RoundToInt(p.x) + dx, y = Mathf.RoundToInt(p.y) + dy;
                    if (x >= 0 && y >= 0 && x < Tex && y < Tex) tex.SetPixel(x, y, c);
                }
        }
    }

    void Update()
    {
        if (marker == null) return;
        var pos = bus.transform.position;
        marker.anchoredPosition = ToMap(pos);
        marker.localEulerAngles = new Vector3(0f, 0f, -bus.transform.eulerAngles.y);

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = 0.5f;

        // paint the driven part of the route in yellow (only the new bit)
        road.Project(pos, out float s, out _);
        int upTo = Mathf.Clamp(road.IndexAt(s), 0, road.points.Length - 1);
        if (upTo > drivenUpTo + 1)
        {
            for (int i = Mathf.Max(1, drivenUpTo); i <= upTo; i++) Line(driven, ToTex(road.points[i - 1]), ToTex(road.points[i]), UiKit.Selected, 5);
            driven.Apply();
            drivenUpTo = upTo;
        }

        // the next stop is big and yellow, served stops fade
        int nextOrder = int.MaxValue;
        foreach (var (stop, _) in dots) if (stop != null && stop.isActiveAndEnabled && stop.required && !BusStop.IsServed(stop.stopId)) nextOrder = Mathf.Min(nextOrder, stop.order);
        foreach (var (stop, dot) in dots)
        {
            bool served = stop != null && BusStop.IsServed(stop.stopId);
            bool next = stop != null && stop.order == nextOrder;
            bool off = stop == null || !stop.isActiveAndEnabled;
            dot.color = off ? new Color(1f, 1f, 1f, 0.15f) : next ? UiKit.Selected : served ? new Color(0.3f, 0.85f, 0.5f) : Color.white;
            dot.rectTransform.sizeDelta = next ? new Vector2(22f, 22f) : new Vector2(14f, 14f);
        }
    }
}
