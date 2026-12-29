using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The downloaded trees made whole and smooth for the phone (user, 2026-12-17: "bark tree is not properly rendering"; the
/// TreeLineup pictures showed five pack trees with their trunk gone or shrunk to a floating needle, and every far picture
/// pale with a white trunk):
///   trunks   each tree's bark kept at about half its triangles or more (MeshReduce had cut every material by the same share,
///            and the simplifier's next level down took the trunks to almost nothing)
///   leaves   thinned by whole leaf cards - every few cards dropped, the rest grown to cover the same crown - instead of
///            collapsed by the simplifier (which had left sparse specks)
///   LOD1     a plainer copy (a quarter of the trunk, a fifth of the leaf cards) for the middle distance, so the two-card far
///            picture is only used where a tree is small on the screen
///   far      the far picture baked as plain colour (unlit) and lit in the game like the tree: it had been baked lit and
///            then lit again, which made it pale with a white trunk
///   fades    every tree's detail levels cross-fade (dithered) instead of popping
///   Unity -batchmode -quit -projectPath . -executeMethod TreeFix.Run          (TreeFix.RunAndCheck adds the TreeLineup pictures)
/// </summary>
public static class TreeFix
{
    const string PrefabDir = "Assets/_Game/Prefabs/Vegetation/TreePack";
    const string ModelDir = "Assets/_Game/Models/TreePack";
    const string OutDir = ModelDir + "/Fixed";
    const string PackFbx = ModelDir + "/Tree_Pack_01.fbx";
    const int ImpostorLayer = 31;
    const int Lod0Budget = 9000, Lod1Budget = 1800;

    public static void RunAndCheck()
    {
        Run();
        VegetationFactory.Trees();          // the generated species' prefabs (the new gulmohar and amaltas) made if missing
        AssetDatabase.SaveAssets();
        TreeLineup.Run();
    }

    public static void Run()
    {
        TreePack.TextureMaterials();
        Directory.CreateDirectory(OutDir);
        Directory.CreateDirectory(ModelDir + "/Impostors");
        var pack = AssetDatabase.LoadAssetAtPath<GameObject>(PackFbx);
        int done = 0;
        foreach (var file in Directory.GetFiles(PrefabDir, "TP_*.prefab"))
        {
            string path = file.Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith("TP_Flower")) continue;          // left out of the planting (TreePack.Trees)
            try { if (Fix(path, name.Substring(3), pack)) done++; }
            catch (System.Exception e) { Debug.LogError($"TREEFIX {name}: {e}"); }
        }
        // the generated trees: their detail levels cross-fade too
        foreach (var file in Directory.GetFiles("Assets/_Game/Prefabs/Vegetation", "Tree_*.prefab"))
        {
            var root = PrefabUtility.LoadPrefabContents(file.Replace('\\', '/'));
            var lg = root.GetComponent<LODGroup>();
            if (lg != null && lg.fadeMode != LODFadeMode.CrossFade) { lg.fadeMode = LODFadeMode.CrossFade; lg.animateCrossFading = true; PrefabUtility.SaveAsPrefabAsset(root, file.Replace('\\', '/')); }
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"TREEFIX: {done} trees rebuilt");
    }

    static bool Fix(string path, string tree, GameObject pack)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var lod0 = root.transform.Find("LOD0");
            if (lod0 == null) { Debug.LogWarning($"TREEFIX {tree}: no LOD0"); return false; }
            var oldMid = root.transform.Find("LOD1_Mid");
            if (oldMid != null) Object.DestroyImmediate(oldMid.gameObject);
            var oldImp = root.transform.Find("LOD1_Impostor");

            // the tree's own meshes as the model has them (never an earlier reduction): the pack's FBX by the same order of
            // mesh filters, or the mesh itself for a tree imported on its own (the mangoes)
            var filters = lod0.GetComponentsInChildren<MeshFilter>(true);
            var src = pack != null ? pack.transform.Find(tree) : null;
            var srcFilters = src != null ? src.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0];

            var mid = Object.Instantiate(lod0.gameObject, root.transform);
            mid.name = "LOD1_Mid";
            mid.transform.localPosition = lod0.localPosition; mid.transform.localRotation = lod0.localRotation; mid.transform.localScale = lod0.localScale;
            var midFilters = mid.GetComponentsInChildren<MeshFilter>(true);

            var near = new List<Renderer>(); var middle = new List<Renderer>();
            int t0 = 0, t1 = 0, before = 0;
            for (int i = 0; i < filters.Length; i++)
            {
                var mr = filters[i].GetComponent<MeshRenderer>();
                if (mr == null || filters[i].sharedMesh == null) continue;
                var original = i < srcFilters.Length && srcFilters[i].sharedMesh != null ? srcFilters[i].sharedMesh : filters[i].sharedMesh;
                before += Tris(original);
                var (m0, m1) = Build(original, mr.sharedMaterials, $"{tree}_{i}");
                filters[i].sharedMesh = m0; midFilters[i].sharedMesh = m1;
                var mr1 = midFilters[i].GetComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On; mr1.shadowCastingMode = ShadowCastingMode.On;
                near.Add(mr); middle.Add(mr1);
                t0 += Tris(m0); t1 += Tris(m1);
            }
            if (near.Count == 0) { Object.DestroyImmediate(mid); return false; }

            // the far picture again, as plain colour, on new cards framed to the rebuilt crown (the tree's LOD group off
            // meanwhile: from the bake camera's 200 m it had picked the far picture itself, so the bake saw nothing)
            if (oldImp != null) Object.DestroyImmediate(oldImp.gameObject);
            var lg = root.GetComponent<LODGroup>();
            if (lg == null) lg = root.AddComponent<LODGroup>();
            lg.enabled = false;
            mid.SetActive(false);
            var b = near[0].bounds; foreach (var r in near) b.Encapsulate(r.bounds);
            var imp = Impostor(root, near, b, tree);
            mid.SetActive(true);
            lg.enabled = true;
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            // full within ~19 m on the phone's Medium (LOD bias 0.6), the plainer copy to ~65 m, the picture beyond
            lg.SetLODs(new[] { new LOD(0.30f, near.ToArray()), new LOD(0.09f, middle.ToArray()), new LOD(0.006f, new[] { imp }) });
            lg.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"TREEFIX {tree}: {before} triangles in the model -> LOD0 {t0}, LOD1 {t1}, far picture 4");
            return true;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ------------------------------------------------------------------ meshes

    /// <summary>LOD0 and LOD1 of one mesh: its bark sub-meshes simplified gently, its leaf sub-meshes thinned card by card.</summary>
    static (Mesh lod0, Mesh lod1) Build(Mesh src, Material[] mats, string label)
    {
        int subs = src.subMeshCount;
        var bark = new bool[subs];
        int barkTris = 0, leafTris = 0;
        for (int s = 0; s < subs; s++)
        {
            var m = s < mats.Length ? mats[s] : null;
            bark[s] = m == null || !m.IsKeywordEnabled("_ALPHATEST_ON");
            int t = (int)(src.GetIndexCount(s) / 3);
            if (bark[s]) barkTris += t; else leafTris += t;
        }
        var p0 = new List<CombineInstance>(); var p1 = new List<CombineInstance>();
        var log = new System.Text.StringBuilder();
        for (int s = 0; s < subs; s++)
        {
            var part = MeshReduce.Part(src, s);
            int t = Tris(part);
            Mesh a, c;
            if (bark[s])
            {
                // the trunk: whole up to 6000 triangles, else about half (a big one about a third), never under its floor
                a = barkTris > 30000 ? Gentle(part, 0.15f, 0.1f) : barkTris > 15000 ? Gentle(part, 0.3f, 0.2f) : barkTris > 6000 ? Gentle(part, 0.5f, 0.35f) : part;
                c = Gentle(a, 0.4f, 0.15f);                     // LOD1 from LOD0: never heavier
            }
            else
            {
                float share = t / Mathf.Max(1f, leafTris);
                float leaf0 = Mathf.Max(5000f, Lod0Budget + 2000f - Mathf.Min(barkTris * 0.5f, 4000f)) * share;
                a = Thin(part, Mathf.Clamp01(leaf0 / Mathf.Max(1, t)), s * 7 + 1);
                float leaf1 = Mathf.Max(500f, Lod1Budget - 600f) * share;
                c = Thin(a, Mathf.Clamp01(leaf1 / Mathf.Max(1, Tris(a))), s * 7 + 3);
            }
            log.Append($" [{s} {(bark[s] ? "bark" : "leaf")} {t}->{Tris(a)}/{Tris(c)}]");
            p0.Add(new CombineInstance { mesh = a, subMeshIndex = 0, transform = Matrix4x4.identity });
            p1.Add(new CombineInstance { mesh = c, subMeshIndex = 0, transform = Matrix4x4.identity });
        }
        Debug.Log($"TREEFIX {label}:{log}");
        return (Save(Join(p0, label + "_lod0"), label + "_lod0"), Save(Join(p1, label + "_lod1"), label + "_lod1"));
    }

    /// <summary>The simplifier's level nearest under `keep`, but never under `floor` of the triangles (the part as it is then).</summary>
    static Mesh Gentle(Mesh part, float keep, float floor)
    {
        int t = Tris(part);
        if (keep >= 0.999f || t < 300) return part;
        foreach (float k in new[] { keep, keep * 1.5f, keep * 2.2f })
        {
            if (k >= 0.999f) break;
            var r = MeshReduce.Reduce(part, k);
            if (r != null && Tris(r) >= floor * t) return r;
        }
        return part;
    }

    /// <summary>
    /// Fewer leaves by whole cards: the cards (groups of triangles joined by shared corners) kept at random with chance
    /// `keep`, each kept card grown about its centre so the crown stays as full; a part with too few separate cards to
    /// thin (one continuous mesh) goes to the simplifier instead.
    /// </summary>
    static Mesh Thin(Mesh part, float keep, int seed)
    {
        if (keep >= 0.98f) return part;
        var verts = part.vertices; var tris = part.triangles;
        // weld corners by position (a card's corners can be split for their normals or UVs)
        var weld = new int[verts.Length];
        var byPos = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < verts.Length; i++)
        {
            var key = new Vector3Int(Mathf.RoundToInt(verts[i].x * 2000f), Mathf.RoundToInt(verts[i].y * 2000f), Mathf.RoundToInt(verts[i].z * 2000f));
            if (!byPos.TryGetValue(key, out int w)) { w = i; byPos[key] = i; }
            weld[i] = w;
        }
        var parent = new int[verts.Length];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
        for (int i = 0; i + 2 < tris.Length; i += 3) { Union(weld[tris[i]], weld[tris[i + 1]]); Union(weld[tris[i]], weld[tris[i + 2]]); }
        var cards = new Dictionary<int, List<int>>();            // card -> its triangles (first index of each)
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            int c = Find(weld[tris[i]]);
            if (!cards.TryGetValue(c, out var l)) cards[c] = l = new List<int>();
            l.Add(i);
        }
        if (cards.Count < 40) return MeshReduce.Reduce(part, keep);

        float grow = Mathf.Min(1f / Mathf.Sqrt(Mathf.Max(0.02f, keep)), 2.3f);
        var rnd = new System.Random(seed * 7919 + cards.Count);
        var normals = part.normals; var tangents = part.tangents; var uv = part.uv; var uv2 = part.uv2; var cols = part.colors32;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>(); var nu = new List<Vector2>(); var nu2 = new List<Vector2>(); var nc = new List<Color32>();
        var nt3 = new List<int>();
        foreach (var kv in cards)
        {
            if (rnd.NextDouble() > keep) continue;
            // the card's centre: the mean of its corners
            var used = new Dictionary<int, int>();
            Vector3 centre = Vector3.zero; int n = 0;
            foreach (int ti in kv.Value) for (int k = 0; k < 3; k++) { int vi = tris[ti + k]; if (!used.ContainsKey(vi)) { used[vi] = -1; centre += verts[vi]; n++; } }
            centre /= Mathf.Max(1, n);
            var keys = new List<int>(used.Keys);
            foreach (int vi in keys)
            {
                used[vi] = nv.Count;
                nv.Add(centre + (verts[vi] - centre) * grow);
                if (normals.Length == verts.Length) nn.Add(normals[vi]);
                if (tangents.Length == verts.Length) nt.Add(tangents[vi]);
                if (uv.Length == verts.Length) nu.Add(uv[vi]);
                if (uv2.Length == verts.Length) nu2.Add(uv2[vi]);
                if (cols.Length == verts.Length) nc.Add(cols[vi]);
            }
            foreach (int ti in kv.Value) { nt3.Add(used[tris[ti]]); nt3.Add(used[tris[ti + 1]]); nt3.Add(used[tris[ti + 2]]); }
        }
        if (nt3.Count < 3) return MeshReduce.Reduce(part, keep);
        var m = new Mesh { name = part.name + "_thin", indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(nv);
        if (nn.Count == nv.Count) m.SetNormals(nn);
        if (nt.Count == nv.Count) m.SetTangents(nt);
        if (nu.Count == nv.Count) m.SetUVs(0, nu);
        if (nu2.Count == nv.Count) m.SetUVs(1, nu2);
        if (nc.Count == nv.Count) m.SetColors(nc);
        m.SetTriangles(nt3, 0, true);
        if (nn.Count != nv.Count) m.RecalculateNormals();
        return m;
    }

    static Mesh Join(List<CombineInstance> parts, string name)
    {
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        m.CombineMeshes(parts.ToArray(), false, false);
        m.RecalculateBounds();
        return m;
    }

    static Mesh Save(Mesh m, string name)
    {
        string path = $"{OutDir}/{name}.asset";
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static int Tris(Mesh m) { if (m == null) return 0; long n = 0; for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s); return (int)(n / 3); }

    // ------------------------------------------------------------------ the far picture

    /// <summary>The tree's plain colours from the front and the side (each material swapped for an unlit copy with the same
    /// picture and alpha cut), on two crossed cards lit in the game like the tree itself.</summary>
    static Renderer Impostor(GameObject root, List<Renderer> rs, Bounds b, string name)
    {
        const int W = 256, H = 512;
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var saved = new List<(Renderer r, Material[] m, int layer)>();
        var temps = new List<Material>();
        foreach (var r in rs)
        {
            saved.Add((r, r.sharedMaterials, r.gameObject.layer));
            var mats = r.sharedMaterials;
            var swap = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                var src = mats[i];
                var u = new Material(unlit);
                if (src != null)
                {
                    var tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
                    if (tex != null) u.SetTexture("_BaseMap", tex);
                    if (src.HasProperty("_BaseMap")) { u.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap")); u.SetTextureOffset("_BaseMap", src.GetTextureOffset("_BaseMap")); }
                    var col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
                    u.SetColor("_BaseColor", new Color(col.r, col.g, col.b, 1f));
                    if (src.IsKeywordEnabled("_ALPHATEST_ON"))
                    {
                        u.SetFloat("_AlphaClip", 1f); u.SetFloat("_Cutoff", src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.45f);
                        u.EnableKeyword("_ALPHATEST_ON"); u.SetOverrideTag("RenderType", "TransparentCutout"); u.renderQueue = (int)RenderQueue.AlphaTest;
                    }
                    if (u.HasProperty("_Cull")) u.SetFloat("_Cull", (float)CullMode.Off);
                }
                swap[i] = u; temps.Add(u);
            }
            r.sharedMaterials = swap;
            r.gameObject.layer = ImpostorLayer;
        }
        var far = new Vector3(0f, -4000f, 0f);
        var home = root.transform.position;
        root.transform.position = far;
        b.center += far;
        var cam = new GameObject("ImpostorCam").AddComponent<Camera>();
        // the prefab's contents live in their own preview scene: the camera must draw that scene (it had drawn the main
        // scene and baked empty pictures)
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cam.gameObject, root.scene);
        cam.scene = root.scene;
        cam.orthographic = true; cam.cullingMask = 1 << ImpostorLayer;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f, 0f);
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 400f;
        var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        data.renderPostProcessing = false; data.renderShadows = false;
        bool fog = RenderSettings.fog; RenderSettings.fog = false;
        var atlas = new Texture2D(W * 2, H, TextureFormat.RGBA32, false);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);      // (no MSAA: edges blended with the key colour left pink fringes)
        float half = Mathf.Max(b.size.y * 0.5f, Mathf.Max(b.size.x, b.size.z) * 0.5f * H / W) * 1.02f;
        for (int view = 0; view < 2; view++)
        {
            var dir = view == 0 ? Vector3.forward : Vector3.right;
            cam.transform.SetPositionAndRotation(b.center - dir * 200f, Quaternion.LookRotation(dir));
            cam.orthographicSize = half; cam.aspect = (float)W / H;
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            atlas.ReadPixels(new Rect(0, 0, W, H), view * W, 0);
            RenderTexture.active = null;
        }
        cam.targetTexture = null;
        RenderSettings.fog = fog;
        Object.DestroyImmediate(cam.gameObject); rt.Release();
        root.transform.position = home;
        foreach (var (r, m, layer) in saved) { r.sharedMaterials = m; r.gameObject.layer = layer; }
        foreach (var t in temps) Object.DestroyImmediate(t);

        var px = atlas.GetPixels32();
        long sr = 0, sg = 0, sb = 0, n = 0;
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            bool bg = c.r > 200 && c.g < 70 && c.b > 200;
            px[i] = bg ? new Color32(0, 0, 0, 0) : new Color32(c.r, c.g, c.b, 255);
            if (!bg) { sr += c.r; sg += c.g; sb += c.b; n++; }
        }
        atlas.SetPixels32(px); atlas.Apply();
        Dilate(atlas);
        string texPath = $"{ModelDir}/Impostors/{name}_impostor.png";
        File.WriteAllBytes(texPath, atlas.EncodeToPNG());
        Object.DestroyImmediate(atlas);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.45f; ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
        n = System.Math.Max(1, n);
        Debug.Log($"TREEFIX {name}: far picture {n} pixels, plain colour {sr / n},{sg / n},{sb / n}");

        string matPath = $"{ModelDir}/Impostors/{name}_impostor.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.45f); mat.EnableKeyword("_ALPHATEST_ON");
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.SetOverrideTag("RenderType", "TransparentCutout"); mat.renderQueue = (int)RenderQueue.AlphaTest;
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
        if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        // plain colour now: only a little darker than the leaves themselves, for the crown's own shade
        mat.SetColor("_BaseColor", new Color(0.86f, 0.86f, 0.86f, 1f));
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        // two crossed cards, the front view across x and the side view across z; normals tipped up like a crown's
        b.center -= far;
        var local = root.transform.InverseTransformPoint(b.center);
        float hw = half * W / H, hh = half * 2f;
        var mesh = new Mesh { name = name + "_Impostor" };
        var v = new List<Vector3>(); var uvs = new List<Vector2>(); var nrm = new List<Vector3>(); var tri = new List<int>();
        void Card(Vector3 axis, float u0, float u1, Vector3 normal)
        {
            int k = v.Count;
            float baseY = local.y - half;
            var c0 = new Vector3(local.x, 0f, local.z);
            v.Add(c0 - axis * hw + Vector3.up * baseY); v.Add(c0 + axis * hw + Vector3.up * baseY);
            v.Add(c0 + axis * hw + Vector3.up * (baseY + hh)); v.Add(c0 - axis * hw + Vector3.up * (baseY + hh));
            uvs.Add(new Vector2(u0, 0f)); uvs.Add(new Vector2(u1, 0f)); uvs.Add(new Vector2(u1, 1f)); uvs.Add(new Vector2(u0, 1f));
            var nn = (normal + Vector3.up * 0.8f).normalized;
            for (int i = 0; i < 4; i++) nrm.Add(nn);
            tri.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
        Card(Vector3.right, 0f, 0.5f, Vector3.back);
        Card(Vector3.back, 0.5f, 1f, Vector3.left);
        mesh.SetVertices(v); mesh.SetUVs(0, uvs); mesh.SetNormals(nrm); mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
        string meshPath = $"{ModelDir}/Impostors/{name}_impostor_v2.asset";
        if (File.Exists(meshPath)) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        var go = new GameObject("LOD1_Impostor");
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
        return mr;
    }

    /// <summary>Spreads the colours into the transparent pixels around them, so mipmaps get no dark fringes.</summary>
    static void Dilate(Texture2D tex)
    {
        int w = tex.width, h = tex.height;
        var px = tex.GetPixels32();
        for (int pass = 0; pass < 6; pass++)
        {
            var copy = (Color32[])px.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (copy[i].a > 0) continue;
                    int r = 0, g = 0, bl = 0, c = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            var q = copy[yy * w + xx];
                            if (q.a == 0) continue;
                            r += q.r; g += q.g; bl += q.b; c++;
                        }
                    if (c > 0) px[i] = new Color32((byte)(r / c), (byte)(g / c), (byte)(bl / c), 0);
                }
        }
        tex.SetPixels32(px); tex.Apply();
    }
}
