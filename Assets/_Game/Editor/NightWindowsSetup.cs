using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lit windows after dark (user, 2026-12-18: "No light through building window so building feels abandoned so fix this"):
///   walls  the city's wall pictures and roof tile tile again (ArtImport had clamped everything under Art/Town: a side wall
///          showed its picture's windows once, in one corner, and plain smeared plaster on the rest), and each wall takes its
///          2 x 2 day picture and night picture (tools/night_windows.py) so floors and bays are lit apart (CityBuilder.NightWindows)
///   kit    each downloaded building (CityKit prefab): a photographed facade gets the night picture made from its photo, a
///          texture pack its own, window glass is made able to glow, and the untextured apartment block - its windows are
///          openings in the model - gets glowing panes set into its openings, found by casting rays at its walls (three draws
///          of which are lit); a NightWindowsTag tells NightWindows (made by DayNight) what to light.
/// Run: Unity -batchmode -quit -projectPath . -executeMethod NightWindowsSetup.Apply
/// </summary>
public static class NightWindowsSetup
{
    const string KitDir = "Assets/_Game/Prefabs/CityKit";
    const string PaneDir = "Assets/_Game/Prefabs/CityKit/NightPanes";
    const string Town = "Assets/_Game/Art/Town";
    static readonly Color Trace = new Color(0.005f, 0.005f, 0.005f);

    /// <summary>The facade atlas and the cities' sign sheets: their night glow kept (keyword on, a trace of colour), and
    /// the downloaded models still on an imported shader graph put on URP Lit (opaque), their own night picture kept.</summary>
    static void KeepGlow()
    {
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m == null || !m.name.StartsWith("Town_Facades") || !m.HasProperty("_EmissionMap") || m.GetTexture("_EmissionMap") == null) continue;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Trace);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m); n++;
        }
        int lit = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game/Models/Incoming" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m == null || m.shader == null || !m.shader.name.Contains("Autodesk")) continue;
            var albedo = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            var emit = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;
            var normal = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.mainTexture = albedo; }
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 0f); m.SetFloat("_Blend", 0f); m.SetFloat("_ZWrite", 1f);
            m.SetOverrideTag("RenderType", "Opaque"); m.renderQueue = -1;
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            if (emit != null) { m.SetTexture("_EmissionMap", emit); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Trace); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            EditorUtility.SetDirty(m); lit++;
        }
        Debug.Log($"NIGHTWINDOWS: {n} facade / sign materials keep their night glow, {lit} imported shader-graph materials put on URP Lit");
    }

    public static void Apply()
    {
        try
        {
            AssetDatabase.Refresh();
            // an empty scene: the ray casts at the buildings' walls meet nothing else
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            // the tiling town pictures again tile (ArtImport's rule now: wall tiles and the roof tile repeat)
            foreach (var p in Directory.GetFiles(Town, "*.png"))
            {
                string f = Path.GetFileName(p);
                if (f.StartsWith("wall_tile_") || f.StartsWith("roof_tile")) AssetDatabase.ImportAsset(p.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
            }
            int walls = 0;
            for (int k = 0; k < 8; k++)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/City_Wall{k}.mat");
                if (m == null) continue;
                CityBuilder.NightWindows(m, k);
                if (m.GetTexture("_BaseMap") is Texture2D t && t.name.EndsWith("_2x2")) walls++;
            }
            var wrap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Town}/wall_tile_0_2x2.png");
            Debug.Log($"NIGHTWINDOWS: {walls} city walls on their 2x2 pictures, wall wrap {(wrap != null ? wrap.wrapMode.ToString() : "?")}");
            KeepGlow();
            var paneMat = PaneMaterial();
            int n = 0;
            foreach (var path in Directory.GetFiles(KitDir, "*.prefab")) if (Kit(path.Replace('\\', '/'), paneMat)) n++;
            AssetDatabase.SaveAssets();
            Debug.Log($"NIGHTWINDOWS: {n} downloaded buildings light their windows at night");
        }
        catch (System.Exception e)
        {
            Debug.LogError("NIGHTWINDOWS: failed: " + e);
            EditorApplication.Exit(1);
        }
    }

    static bool Kit(string path, Material paneMat)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var glow = new List<Material>(); var glass = new List<Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "NightPanes") continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || glow.Contains(m) || glass.Contains(m)) continue;
                    if (m.name.ToLowerInvariant().Contains("glass")) { Glowable(m, null); glass.Add(m); continue; }
                    var baseTex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") as Texture2D : null;
                    if (baseTex == null) continue;
                    string tp = AssetDatabase.GetAssetPath(baseTex);
                    // the night picture made from the photograph (tools/night_windows.py), or a texture pack's own
                    var emit = AssetDatabase.LoadAssetAtPath<Texture2D>(Path.ChangeExtension(tp, null).Replace('\\', '/') + "_emit.png");
                    if (emit == null && tp.Contains("_BaseColor")) emit = AssetDatabase.LoadAssetAtPath<Texture2D>(tp.Replace("_BaseColor", "_Emission"));
                    if (emit == null) continue;
                    Glowable(m, emit); glow.Add(m);
                }
            }
            string slug = Path.GetFileNameWithoutExtension(path);
            Mesh[] panes = null;
            if (glow.Count == 0 && glass.Count == 0 && slug.Contains("apartment01")) panes = FindPanes(root, slug);
            var old = root.transform.Find("NightPanes");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            if (glow.Count == 0 && glass.Count == 0 && (panes == null || panes.Length == 0))
            {
                bool hadTag = false;
                foreach (var stale in root.GetComponents<NightWindowsTag>()) { Object.DestroyImmediate(stale); hadTag = true; }
                if (GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root) > 0) hadTag = true;
                if (hadTag) PrefabUtility.SaveAsPrefabAsset(root, path);
                return false;
            }
            // a fresh component each time: one saved while NightWindowsTag shared a file had no script reference (m_Script 0)
            // and kept none when saved again
            foreach (var oldTag in root.GetComponents<NightWindowsTag>()) Object.DestroyImmediate(oldTag);
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);
            var tag = root.AddComponent<NightWindowsTag>();
            tag.glowMaterials = glow.ToArray(); tag.glass = glass.ToArray();
            tag.paneVariants = new Mesh[0]; tag.panes = null;
            if (panes != null && panes.Length > 0)
            {
                var pg = new GameObject("NightPanes");
                pg.transform.SetParent(root.transform, false);
                var mf = pg.AddComponent<MeshFilter>(); mf.sharedMesh = panes[0];
                var mr = pg.AddComponent<MeshRenderer>(); mr.sharedMaterial = paneMat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mr.enabled = false;                                   // lit after dark only (NightWindows)
                tag.paneVariants = panes; tag.panes = mf;
                // drawn while the building is (its levels of detail), never alone in the distance
                var lg = root.GetComponent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    for (int i = 0; i < lods.Length; i++) { var l = new List<Renderer>(lods[i].renderers); l.Add(mr); lods[i].renderers = l.ToArray(); }
                    lg.SetLODs(lods);
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"NIGHTWINDOWS: {slug}: {glow.Count} lit facades, {glass.Count} glass, {(panes != null && panes.Length > 0 ? panes[0].vertexCount / 4 : 0)} panes lit (of the openings)");
            return true;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void Glowable(Material m, Texture2D emit)
    {
        if (emit != null) m.SetTexture("_EmissionMap", emit);
        m.EnableKeyword("_EMISSION");
        // a trace above black (dark by day; NightWindows lights a copy after dusk): URP's material validation turns
        // emission - keyword and shader variant - off on a black emission colour
        m.SetColor("_EmissionColor", Trace);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
    }

    /// <summary>The panes' material: URP Unlit, its colour from a four-texel palette (warm bulb, warm, tube light, dim) the
    /// panes' UVs pick from; brightened at night by NightWindows.</summary>
    static Material PaneMaterial()
    {
        Directory.CreateDirectory(PaneDir);
        string texPath = PaneDir + "/NightPanes_palette.asset", matPath = PaneDir + "/NightPanes.mat";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex == null)
        {
            tex = new Texture2D(4, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "NightPanes_palette" };
            tex.SetPixels(new[] { new Color(1f, 0.78f, 0.5f), new Color(1f, 0.86f, 0.64f), new Color(0.87f, 0.92f, 1f), new Color(0.6f, 0.46f, 0.33f) });
            tex.Apply(false, false);
            AssetDatabase.CreateAsset(tex, texPath);
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "NightPanes" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// The window openings of a model without glass, found by casting rays at each of its four walls every 0.2 m (a copy of
    /// its near model with mesh colliders in the open scene): where the ray goes 0.12-1.2 m deeper than the wall face around
    /// it, an opening; openings 0.5-4 m wide and 0.6-3 m tall are windows. Three meshes, each with a different ~60% of them
    /// lit (a glowing pane just inside the opening, its colour from the palette).
    /// </summary>
    static Mesh[] FindPanes(GameObject root, string slug)
    {
        var probe = new GameObject("PaneProbe");
        // (the building's own box collider would stop every ray at its bounds)
        var ownColliders = root.GetComponentsInChildren<Collider>(true);
        foreach (var c in ownColliders) c.enabled = false;
        try
        {
            var far = root.transform.Find("Far");
            bool any = false; var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || (far != null && mf.transform.IsChildOf(far))) continue;
                var go = new GameObject("c");
                go.transform.SetParent(probe.transform, false);
                go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                go.transform.localScale = mf.transform.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                var r = mf.GetComponent<Renderer>();
                if (r == null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return null;
            Physics.SyncTransforms();
            const float step = 0.2f;
            var windows = new List<(Vector3 c, Vector3 right, Vector3 up, Vector3 normal, float w, float h)>();
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
            {
                // the wall's plane: rays travel along d from outside the bounds; u runs along the wall, v up it
                var u = Vector3.Cross(Vector3.up, d).normalized;
                float uMin = Vector3.Dot(b.min, u), uMax = Vector3.Dot(b.max, u);
                if (uMin > uMax) { var t = uMin; uMin = uMax; uMax = t; }
                float start = -Vector3.Dot(b.center, -d) - Vector3.Dot(b.extents, new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z))) - 2f;
                int nu = Mathf.CeilToInt((uMax - uMin) / step), nv = Mathf.CeilToInt((b.size.y - 0.6f) / step);
                if (nu < 3 || nv < 3) continue;
                var depth = new float[nu, nv];
                var counts = new Dictionary<int, int>();
                for (int i = 0; i < nu; i++)
                    for (int j = 0; j < nv; j++)
                    {
                        float uu = uMin + (i + 0.5f) * step, vv = b.min.y + 0.4f + (j + 0.5f) * step;
                        var o = u * uu + Vector3.up * vv + d * start;          // (u and d are level and at right angles)
                        float len = Vector3.Dot(b.size, new Vector3(Mathf.Abs(d.x), 0f, Mathf.Abs(d.z))) + 4f;
                        depth[i, j] = Physics.Raycast(o, d, out var hit, len) ? hit.distance : float.PositiveInfinity;
                        if (!float.IsInfinity(depth[i, j])) { int key = Mathf.RoundToInt(depth[i, j] / 0.05f); counts[key] = counts.TryGetValue(key, out int c0) ? c0 + 1 : 1; }
                    }
                if (counts.Count == 0) continue;
                int best = 0, bestN = -1;
                foreach (var kv in counts) if (kv.Value > bestN) { bestN = kv.Value; best = kv.Key; }
                float wall = best * 0.05f;
                var open = new bool[nu, nv];
                for (int i = 0; i < nu; i++)
                    for (int j = 0; j < nv; j++) open[i, j] = depth[i, j] > wall + 0.12f && depth[i, j] < wall + 1.2f;
                var seen = new bool[nu, nv];
                for (int i = 0; i < nu; i++)
                    for (int j = 0; j < nv; j++)
                    {
                        if (!open[i, j] || seen[i, j]) continue;
                        var q = new Queue<(int, int)>(); q.Enqueue((i, j)); seen[i, j] = true;
                        int i0 = i, i1 = i, j0 = j, j1 = j, cells = 0; float dsum = 0f;
                        while (q.Count > 0)
                        {
                            var (ci, cj) = q.Dequeue(); cells++; dsum += depth[ci, cj];
                            i0 = Mathf.Min(i0, ci); i1 = Mathf.Max(i1, ci); j0 = Mathf.Min(j0, cj); j1 = Mathf.Max(j1, cj);
                            foreach (var (ni, nj) in new[] { (ci + 1, cj), (ci - 1, cj), (ci, cj + 1), (ci, cj - 1) })
                                if (ni >= 0 && nj >= 0 && ni < nu && nj < nv && open[ni, nj] && !seen[ni, nj]) { seen[ni, nj] = true; q.Enqueue((ni, nj)); }
                        }
                        float ww = (i1 - i0 + 1) * step, hh = (j1 - j0 + 1) * step;
                        if (cells < 12 || ww < 0.5f || ww > 4f || hh < 0.6f || hh > 3f || cells < 0.55f * (i1 - i0 + 1) * (j1 - j0 + 1)) continue;
                        float back = Mathf.Min(dsum / cells, wall + 0.35f) - 0.03f;       // just in front of the opening's back
                        float uc = uMin + (i0 + i1 + 1) * 0.5f * step, vc = b.min.y + 0.4f + (j0 + j1 + 1) * 0.5f * step;
                        var centre = Vector3.up * vc + u * uc + d * (start + back);
                        windows.Add((centre, u, Vector3.up, -d, ww - 0.06f, hh - 0.06f));
                    }
            }
            Debug.Log($"NIGHTWINDOWS: {slug}: {windows.Count} window openings found");
            if (windows.Count == 0) return null;
            var meshes = new List<Mesh>();
            Directory.CreateDirectory(PaneDir);
            for (int v = 0; v < 3; v++)
            {
                var rnd = new System.Random(slug.GetHashCode() * 31 + v * 977);
                var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
                foreach (var w in windows)
                {
                    if (rnd.NextDouble() >= 0.6) continue;
                    double pick = rnd.NextDouble();
                    int pal = pick < 0.45 ? 0 : pick < 0.7 ? 1 : pick < 0.9 ? 2 : 3;
                    var uvp = new Vector2((pal + 0.5f) / 4f, 0.5f);
                    var r = w.right * (w.w * 0.5f); var up = w.up * (w.h * 0.5f);
                    int k = verts.Count;
                    verts.Add(w.c - r - up); verts.Add(w.c + r - up); verts.Add(w.c + r + up); verts.Add(w.c - r + up);
                    for (int q = 0; q < 4; q++) uvs.Add(uvp);
                    // facing out of the wall (w.normal): a triangle (a, b, c) faces cross(b - a, c - a)
                    if (Vector3.Dot(Vector3.Cross(verts[k + 1] - verts[k], verts[k + 2] - verts[k]), w.normal) > 0f)
                    { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k); tris.Add(k + 2); tris.Add(k + 3); }
                    else
                    { tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k); tris.Add(k + 3); tris.Add(k + 2); }
                }
                // (the panes in the prefab root's space: the root stands at the origin in the prefab)
                var root0 = root.transform;
                for (int q = 0; q < verts.Count; q++) verts[q] = root0.InverseTransformPoint(verts[q]);
                var mesh = new Mesh { name = $"{slug}_panes{v}" };
                mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                string mp = $"{PaneDir}/{slug}_panes{v}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); meshes.Add(existing); }
                else { AssetDatabase.CreateAsset(mesh, mp); meshes.Add(mesh); }
            }
            return meshes.ToArray();
        }
        finally
        {
            Object.DestroyImmediate(probe);
            foreach (var c in ownColliders) if (c != null) c.enabled = true;
        }
    }
}
