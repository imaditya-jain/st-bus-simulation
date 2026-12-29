using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The downloaded buildings' windows at night (user, 2026-12-18: "No light through building window so building feels
/// abandoned"). Each building gets one of four nights by where it stands - lit warm, lit cool (tube lights), a few lamps
/// on, brightly lit - so a street of the same model does not light up the same; their glass and lit facades glow from dusk
/// (DayNight.WindowGlow) and are dark by day, the window panes are drawn only at night. Copies of the materials are lit,
/// the assets never change. Made by DayNight.
/// </summary>
public class NightWindows : MonoBehaviour
{
    static readonly Color[] GlassNight =
    {
        new Color(1f, 0.78f, 0.5f) * 1.1f, new Color(0.82f, 0.9f, 1f) * 0.9f, new Color(1f, 0.75f, 0.45f) * 0.3f, new Color(1f, 0.82f, 0.58f) * 1.5f
    };
    static readonly float[] FacadeNight = { 1.2f, 1.0f, 0.45f, 1.5f };

    readonly List<(Material m, Color night)> mats = new List<(Material, Color)>();
    readonly List<Renderer> paneRenderers = new List<Renderer>();
    Material paneMat;
    float applied = -1f;

    /// <summary>Downloaded buildings with night windows (the play-mode checks).</summary>
    public int Buildings { get; private set; }
    public int PaneSets => paneRenderers.Count;

    void Start()
    {
        var copies = new Dictionary<(Material, int), Material>();
        Material Copy(Material src, int v, Color night)
        {
            if (!copies.TryGetValue((src, v), out var c))
            {
                c = new Material(src) { name = src.name + "_night" + v };
                c.EnableKeyword("_EMISSION");
                copies[(src, v)] = c;
                mats.Add((c, night));
            }
            return c;
        }
        foreach (var t in FindObjectsByType<NightWindowsTag>())
        {
            Buildings++;
            var p = t.transform.position;
            uint h = (uint)(Mathf.FloorToInt(p.x * 0.37f) * 73856093) ^ (uint)(Mathf.FloorToInt(p.z * 0.37f) * 19349663);
            int v = (int)(h % 4u);
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                var sm = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    var m = sm[i];
                    if (m == null) continue;
                    if (System.Array.IndexOf(t.glass, m) >= 0) { sm[i] = Copy(m, v, GlassNight[v]); changed = true; }
                    else if (System.Array.IndexOf(t.glowMaterials, m) >= 0) { sm[i] = Copy(m, v, Color.white * FacadeNight[v]); changed = true; }
                }
                if (changed) r.sharedMaterials = sm;
            }
            if (t.panes != null && t.paneVariants != null && t.paneVariants.Length > 0)
            {
                t.panes.sharedMesh = t.paneVariants[v % t.paneVariants.Length];
                var pr = t.panes.GetComponent<Renderer>();
                if (pr != null)
                {
                    if (paneMat == null && pr.sharedMaterial != null) paneMat = new Material(pr.sharedMaterial) { name = "NightPanes_lit" };
                    if (paneMat != null) pr.sharedMaterial = paneMat;
                    pr.enabled = false;
                    paneRenderers.Add(pr);
                }
            }
        }
        Debug.Log($"NightWindows: {Buildings} downloaded buildings, {mats.Count} night materials, {paneRenderers.Count} sets of window panes");
    }

    void Update()
    {
        float g = DayNight.WindowGlow;
        if (Mathf.Abs(g - applied) < 0.02f && !(g == 0f && applied != 0f)) return;
        applied = g;
        foreach (var (m, night) in mats) m.SetColor("_EmissionColor", night * g);
        bool on = g > 0.02f;
        foreach (var pr in paneRenderers) if (pr != null && pr.enabled != on) pr.enabled = on;
        if (paneMat != null) paneMat.SetColor("_BaseColor", Color.white * (0.3f + 1.1f * g));
    }
}
