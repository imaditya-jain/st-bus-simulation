using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Development check (run by PlayShots): every touch control on screen must be fully usable. No control may overlap
/// another, and a touch at the middle and near the corners of each control must land on that control, not on something
/// drawn over it. The overlay canvases are laid out at 16:9 (1920 x 1080 units, the narrowest phone shape supported) and
/// at 19.5:9 (2340 x 1080, e.g. the Galaxy A35) for the check, then put back.
/// Logs "HUDCHECK ..." lines: a summary per screen shape, and every OVERLAP and BLOCKED control.
/// </summary>
public static class HudLayoutCheck
{
    static string label = "";

    public static int Run(string what = "")
    {
        label = what;
        int problems = 0;
        foreach (float width in new[] { 1920f, 2340f }) problems += RunAt(width);
        return problems;
    }

    struct Saved { public Canvas c; public RenderMode mode; public Vector2 size; public Vector3 pos, scale; public Quaternion rot; public CanvasScaler scaler; }

    static int RunAt(float width)
    {
        // a root canvas in world space keeps the size it is given: lay every overlay canvas out at width x 1080
        var saved = new List<Saved>();
        foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!cv.isRootCanvas || !cv.isActiveAndEnabled || cv.renderMode == RenderMode.WorldSpace) continue;
            var rt = (RectTransform)cv.transform;
            var sc = cv.GetComponent<CanvasScaler>();
            saved.Add(new Saved { c = cv, mode = cv.renderMode, size = rt.sizeDelta, pos = rt.position, scale = rt.localScale, rot = rt.rotation, scaler = sc });
            if (sc != null) sc.enabled = false;
            cv.renderMode = RenderMode.WorldSpace;
            rt.position = Vector3.zero; rt.rotation = Quaternion.identity; rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(width, 1080f);
        }
        Canvas.ForceUpdateCanvases();

        float screenArea = width * 1080f;
        // the controls: anything that takes a tap or a drag, visible, not a full-screen catcher (the look-around area)
        var controls = new List<(RectTransform rt, Rect r, string name)>();
        foreach (var s in saved)
            foreach (var mb in s.c.GetComponentsInChildren<MonoBehaviour>(false))
            {
                if (!mb.isActiveAndEnabled) continue;
                if (!(mb is IPointerClickHandler || mb is IPointerDownHandler || mb is IDragHandler || mb is IBeginDragHandler)) continue;
                if (mb is ScrollRect) continue;
                var rt = mb.transform as RectTransform;
                if (rt == null || controls.Exists(c => c.rt == rt) || !Reachable(rt)) continue;
                var r = Clip(rt, WorldRect(rt));
                if (r.width * r.height > 0.4f * screenArea || r.width < 1f || r.height < 1f) continue;      // (or scrolled out of sight)
                controls.Add((rt, r, Path(rt)));
            }

        // everything that catches touches, in drawing order (the last one drawn at a point gets the touch)
        // (UI draws in hierarchy order: a parent before its children, earlier siblings first; canvases by sorting order)
        var catchers = new List<(Graphic g, int order)>();
        var clip = new Dictionary<Graphic, Rect>();
        foreach (var s in saved)
        {
            int k = 0;
            foreach (var g in s.c.GetComponentsInChildren<Graphic>(false))
            {
                k++;
                if (g.raycastTarget && g.isActiveAndEnabled && Reachable(g.rectTransform))
                    catchers.Add((g, s.c.sortingOrder * 100000 + k));
                clip[g] = Clip(g.transform, Rect.MinMaxRect(-1e6f, -1e6f, 1e6f, 1e6f));
            }
        }

        // everything drawn (touchable or not): a control must not be hidden under something drawn after it
        var drawn = new List<(Graphic g, int order)>();
        foreach (var s in saved)
        {
            int k = 0;
            foreach (var g in s.c.GetComponentsInChildren<Graphic>(false))
            {
                k++;
                if (g.isActiveAndEnabled && g.color.a > 0.05f && Visible(g) && WorldRect(g.rectTransform).width * WorldRect(g.rectTransform).height < 0.4f * screenArea)
                {
                    drawn.Add((g, s.c.sortingOrder * 100000 + k));
                    if (!clip.ContainsKey(g)) clip[g] = Clip(g.transform, Rect.MinMaxRect(-1e6f, -1e6f, 1e6f, 1e6f));
                }
            }
        }

        // a control behind a full-screen dialog (pause, settings, the duty board) is meant to be out of reach: leave it out
        var modals = new List<(Graphic g, int order)>();
        foreach (var (g, order) in catchers) { var mr = WorldRect(g.rectTransform); if (mr.width * mr.height > 0.4f * screenArea) modals.Add((g, order)); }
        int behindModal = controls.RemoveAll(c =>
        {
            int ownOrder = int.MinValue;
            foreach (var (g, order) in catchers) if (g.transform == c.rt) ownOrder = order;
            var centre = new Vector3(c.r.center.x, c.r.center.y, 0f);
            foreach (var (g, order) in modals)
                if (order > ownOrder && !c.rt.IsChildOf(g.transform) && g.rectTransform.rect.Contains(g.rectTransform.InverseTransformPoint(centre))) return true;
            return false;
        });

        var log = new StringBuilder();
        int overlaps = 0, blocked = 0, hidden = 0;
        for (int i = 0; i < controls.Count; i++)
            for (int j = i + 1; j < controls.Count; j++)
            {
                var a = controls[i]; var b = controls[j];
                if (a.rt.IsChildOf(b.rt) || b.rt.IsChildOf(a.rt)) continue;
                float ix = Mathf.Min(a.r.xMax, b.r.xMax) - Mathf.Max(a.r.xMin, b.r.xMin);
                float iy = Mathf.Min(a.r.yMax, b.r.yMax) - Mathf.Max(a.r.yMin, b.r.yMin);
                if (ix > 0.5f && iy > 0.5f) { overlaps++; log.AppendLine($"HUDCHECK {width:0} OVERLAP {a.name} / {b.name} ({ix:0}x{iy:0})"); }
            }
        foreach (var c in controls)
        {
            int own = int.MaxValue;
            foreach (var (g, order) in drawn) if (g.transform == c.rt) own = order;
            foreach (var f in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.25f, 0.25f), new Vector2(0.75f, 0.25f), new Vector2(0.25f, 0.75f), new Vector2(0.75f, 0.75f) })
            {
                var p = new Vector3(Mathf.Lerp(c.r.xMin, c.r.xMax, f.x), Mathf.Lerp(c.r.yMin, c.r.yMax, f.y), 0f);
                Graphic cover = null;
                foreach (var (g, order) in drawn)
                {
                    if (order <= own || g.transform == c.rt || g.transform.IsChildOf(c.rt) || c.rt.IsChildOf(g.transform)) continue;
                    if (!g.rectTransform.rect.Contains(g.rectTransform.InverseTransformPoint(p)) || !clip[g].Contains(p)) continue;
                    cover = g; break;
                }
                if (cover == null) continue;
                hidden++;
                log.AppendLine($"HUDCHECK {width:0} HIDDEN {c.name} at ({f.x:0.00},{f.y:0.00}) under {Path(cover.rectTransform)}");
                break;
            }
            foreach (var f in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.2f), new Vector2(0.2f, 0.8f), new Vector2(0.8f, 0.8f) })
            {
                var p = new Vector3(Mathf.Lerp(c.r.xMin, c.r.xMax, f.x), Mathf.Lerp(c.r.yMin, c.r.yMax, f.y), 0f);
                Graphic top = null; int best = int.MinValue;
                foreach (var (g, order) in catchers)
                {
                    if (order < best) continue;
                    var local = g.rectTransform.InverseTransformPoint(p);
                    if (!g.rectTransform.rect.Contains(local) || !clip[g].Contains(p)) continue;
                    top = g; best = order;
                }
                if (top != null && (top.transform == c.rt || top.transform.IsChildOf(c.rt))) continue;
                // a touch on a child control of this one is fine too (it handles it)
                blocked++;
                log.AppendLine($"HUDCHECK {width:0} BLOCKED {c.name} at ({f.x:0.0},{f.y:0.0}) by {(top != null ? Path(top.rectTransform) : "nothing")}");
                break;
            }
        }
        Debug.Log($"HUDCHECK {width:0}x1080 ({label}): {controls.Count} controls ({behindModal} behind a dialog), {overlaps} overlapping, {blocked} blocked, {hidden} hidden\n" + string.Join("\n", controls.ConvertAll(c => $"  {c.name} {c.r.xMin:0},{c.r.yMin:0} {c.r.width:0}x{c.r.height:0}")) + "\n" + log);

        foreach (var s in saved)
        {
            var rt = (RectTransform)s.c.transform;
            s.c.renderMode = s.mode;
            rt.position = s.pos; rt.rotation = s.rot; rt.localScale = s.scale; rt.sizeDelta = s.size;
            if (s.scaler != null) s.scaler.enabled = true;
        }
        Canvas.ForceUpdateCanvases();
        return overlaps + blocked + hidden;
    }

    /// <summary>Not faded out by a CanvasGroup.</summary>
    static bool Visible(Graphic g)
    {
        for (var p = g.transform; p != null; p = p.parent)
        {
            var cg = p.GetComponent<CanvasGroup>();
            if (cg != null && cg.alpha <= 0.05f) return false;
            if (cg != null && cg.ignoreParentGroups) break;
        }
        return true;
    }

    /// <summary>Not hidden behind a CanvasGroup that ignores touches.</summary>
    static bool Reachable(Transform t)
    {
        for (var p = t; p != null; p = p.parent)
        {
            var g = p.GetComponent<CanvasGroup>();
            if (g != null && (!g.blocksRaycasts || !g.interactable && g.alpha <= 0.01f)) return false;
            if (g != null && g.ignoreParentGroups) break;
        }
        return true;
    }

    /// <summary>The part of a rect its masks (RectMask2D, Mask: scroll views, the map window) leave visible and touchable.</summary>
    static Rect Clip(Transform t, Rect r)
    {
        for (var p = t.parent; p != null; p = p.parent)
        {
            if (p.GetComponent<RectMask2D>() == null && p.GetComponent<Mask>() == null) continue;
            var m = WorldRect((RectTransform)p);
            float x0 = Mathf.Max(r.xMin, m.xMin), x1 = Mathf.Min(r.xMax, m.xMax), y0 = Mathf.Max(r.yMin, m.yMin), y1 = Mathf.Min(r.yMax, m.yMax);
            if (x1 <= x0 || y1 <= y0) return Rect.zero;
            r = Rect.MinMaxRect(x0, y0, x1, y1);
        }
        return r;
    }

    static Rect WorldRect(RectTransform rt)
    {
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        float x0 = Mathf.Min(c[0].x, c[2].x), x1 = Mathf.Max(c[0].x, c[2].x), y0 = Mathf.Min(c[0].y, c[2].y), y1 = Mathf.Max(c[0].y, c[2].y);
        return Rect.MinMaxRect(x0, y0, x1, y1);
    }

    static string Path(Transform t)
    {
        var parts = new List<string>();
        for (var p = t; p != null && p.parent != null; p = p.parent) parts.Insert(0, p.name);
        return string.Join("/", parts);
    }
}
