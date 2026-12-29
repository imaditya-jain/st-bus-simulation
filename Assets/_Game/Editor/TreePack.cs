using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The detailed trees of incoming_models/Tree_Pack_01.fbx (CGTrader, royalty free) made fit for a phone:
///   import     embedded textures extracted, materials converted to URP (leaves and buds alpha-cut and double-sided),
///              Unity's automatic Mesh LODs generated, only the twelve lightest trees (under ~52k vertices) kept
///   scale      each tree stood on the ground at a real height (9 - 14 m)
///   impostor   a picture of the tree from the front and the side, rendered here, on two crossed cards
///   prefab     LOD 0 the full tree (up to about 40 m), LOD 1 the impostor (out to the tree distance), a trunk collider
/// They join the roadside avenue, village and field-boundary trees (VegetationFactory.Trees). Without the FBX nothing changes.
/// </summary>
public static class TreePack
{
    const string Src = "incoming_models/Tree_Pack_01.fbx";
    const string Dir = "Assets/_Game/Models/TreePack";
    const string Fbx = Dir + "/Tree_Pack_01.fbx";
    const string PrefabDir = "Assets/_Game/Prefabs/Vegetation/TreePack";
    const int ImpostorLayer = 31;
    static readonly string[] Keep = { "Tree_002", "Tree_003", "Tree_004", "Tree_005", "Tree_006", "Tree_012", "Tree_013", "Tree_014", "Tree_015", "Tree_022", "Tree_023", "Tree_025" };

    /// <summary>The pack's tree prefabs and their roles (0 avenue, 4 village, 2 field boundary); empty without the FBX.</summary>
    public static List<(GameObject prefab, int role)> Trees()
    {
        var list = new List<(GameObject, int)>();
        if (!File.Exists(Fbx))
        {
            if (!File.Exists(Src)) return list;
            Directory.CreateDirectory(Dir);
            File.Copy(Src, Fbx);
            AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceSynchronousImport);
            SetUpImport();
        }
        Directory.CreateDirectory(PrefabDir);
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        if (root == null) { Debug.LogWarning("TreePack: the FBX did not import"); return list; }
        for (int k = 0; k < Keep.Length; k++)
        {
            string path = $"{PrefabDir}/TP_{Keep[k]}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                var src = root.transform.Find(Keep[k]);
                if (src == null) { Debug.LogWarning("TreePack: no " + Keep[k] + " in the FBX"); continue; }
                prefab = MakePrefab(src.gameObject, Keep[k], path, 9f + 5f * Mathf.Repeat(k * 0.618f, 1f));
            }
            if (prefab != null) list.Add((prefab, k < 6 ? 0 : k < 9 ? 4 : 2));
        }
        // (the two downloaded flowering trees are left out: their 360-420k-triangle crowns could not be brought to a phone's
        // budget - simplified, their trunks wore the leaf picture and the leaves fell to specks; VegetationFactory's
        // gulmohar and amaltas stand in for them)
        list.AddRange(MangoTrees.Trees());
        Debug.Log($"TreePack: {list.Count} trees from {Fbx} and the flowering trees");
        return list;
    }

    static void SetUpImport()
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(Fbx);
        mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Medium;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        var so = new SerializedObject(mi);
        var g = so.FindProperty("m_GenerateMeshLods");
        if (g != null) { g.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
        mi.SaveAndReimport();
        // textures and materials out of the FBX, so they can be compressed and edited
        Directory.CreateDirectory(Dir + "/Textures");
        AssetDatabase.Refresh();
        if (!mi.ExtractTextures(Dir + "/Textures")) Debug.LogWarning("TreePack: no embedded textures extracted");
        AssetDatabase.Refresh();
        Directory.CreateDirectory(Dir + "/Materials");
        foreach (var a in AssetDatabase.LoadAllAssetsAtPath(Fbx))
        {
            if (a is not Material m) continue;
            string mp = $"{Dir}/Materials/{m.name}.mat";
            if (!File.Exists(mp)) AssetDatabase.ExtractAsset(m, mp);
        }
        AssetDatabase.WriteImportSettingsIfDirty(Fbx);
        AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceUpdate);
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir + "/Textures" }))
        {
            var tp = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
            ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.alphaIsTransparency = tp.EndsWith(".png");
            ti.mipMapsPreserveCoverage = tp.EndsWith(".png"); ti.alphaTestReferenceValue = 0.45f;
            ti.SaveAndReimport();
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Dir + "/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            bool foliage = m.name.Contains("Leaf") || m.name.Contains("Bud") || m.name.StartsWith("Material__");
            if (foliage) Cutout(m);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
    }

    static void Cutout(Material m)
    {
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = (int)RenderQueue.AlphaTest;
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
    }

    internal static GameObject MakePrefab(GameObject src, string name, string path, float height)
    {
        var root = new GameObject("TP_" + name);
        var full = Object.Instantiate(src, root.transform);
        full.name = "LOD0";
        full.transform.localPosition = Vector3.zero;
        var rs = full.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Object.DestroyImmediate(root); return null; }
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float s = height / Mathf.Max(0.01f, b.size.y);
        full.transform.localScale *= s;
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        full.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);     // trunk base at the origin
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }

        var imp = Impostor(root, rs, b, name);
        var group = root.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.SetLODs(new[] { new LOD(0.30f, rs), new LOD(0.006f, new Renderer[] { imp }) });   // full tree within ~25 m (phone budget)
        group.RecalculateBounds();
        var col = root.AddComponent<CapsuleCollider>();
        col.radius = Mathf.Clamp(b.size.x * 0.03f, 0.2f, 0.45f); col.height = 4f; col.center = new Vector3(0f, 2f, 0f);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>Renders the tree from the front and the side onto one picture and puts it on two crossed, alpha-cut cards.</summary>
    static Renderer Impostor(GameObject root, Renderer[] rs, Bounds b, string name)
    {
        const int W = 256, H = 512;
        var local = b;
        float half = BakePicture(root, rs, b, name, out var texPath);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name + "_Impostor" };
        mat.SetTexture("_BaseMap", tex);
        Cutout(mat);
        mat.SetColor("_BaseColor", new Color(0.82f, 0.82f, 0.82f, 1f));            // toned to the near tree (the cards' normals face the sun)
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, $"{Dir}/Impostors/{name}_impostor.mat");
        return Cards(root, local, half, W, H, name, mat);
    }

    /// <summary>
    /// The far-distance pictures baked again from the prefabs' full trees, the cards and materials kept. They had come out
    /// nearly white (the leaves drawn before their textures had imported), so every tree beyond 25 m stood white.
    ///   Unity -batchmode -quit -projectPath . -executeMethod TreePack.RebakeImpostors
    /// </summary>
    public static void RebakeImpostors()
    {
        TextureMaterials();
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        bool fog = RenderSettings.fog; RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.75f); RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.5f); RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.24f);
        AssetDatabase.Refresh();
        int done = 0;
        try
        {
            foreach (var name in Keep)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/TP_{name}.prefab");
                if (prefab == null) continue;
                var inst = Object.Instantiate(prefab);
                var lg = inst.GetComponent<LODGroup>(); if (lg != null) lg.enabled = false;
                var lod0 = inst.transform.Find("LOD0");
                if (lod0 == null) { Object.DestroyImmediate(inst); continue; }
                var rs = lod0.GetComponentsInChildren<Renderer>();
                // every leaf and bark texture loaded before the picture (they had not been, the first time)
                foreach (var r in rs) foreach (var m in r.sharedMaterials) if (m != null && m.mainTexture == null && m.HasProperty("_BaseMap")) Debug.LogWarning($"TreePack: {name} material {m.name} has no texture");
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                BakePicture(inst, rs, b, name, out var texPath);
                Object.DestroyImmediate(inst);
                var impMat = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/Impostors/{name}_impostor.mat");
                if (impMat != null) { impMat.SetColor("_BaseColor", new Color(0.82f, 0.82f, 0.82f, 1f)); EditorUtility.SetDirty(impMat); }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                var px = File.ReadAllBytes(texPath);
                var chk = new Texture2D(2, 2); chk.LoadImage(px);
                long rr = 0, gg = 0, bb = 0, n = 0;
                foreach (var c in chk.GetPixels32()) if (c.a > 128) { rr += c.r; gg += c.g; bb += c.b; n++; }
                Object.DestroyImmediate(chk);
                n = System.Math.Max(1, n);
                Debug.Log($"TREEIMPOSTOR {name}: {n} pixels, average colour {rr / n},{gg / n},{bb / n}");
                TreeCheck(prefab, name);
                done++;
            }
        }
        finally { RenderSettings.fog = fog; }
        AssetDatabase.SaveAssets();
        Debug.Log($"TREEIMPOSTOR: {done} rebaked");
    }

    /// <summary>
    /// The pack's FBX names 66 texture files (AM171_*.jpg/png) it was never shipped with, so every leaf had been drawn as a
    /// solid pale card and every trunk flat grey: the trees stood white. Each leaf and bud material gets one of the game's own
    /// drawn leaf clusters (neem, mango, tamarind, peepal, banyan: alpha-cut), each trunk a Poly Haven bark (CC0) with its
    /// normal map, and the colour tint goes to white so the pictures show as drawn.
    /// </summary>
    public static void TextureMaterials()
    {
        string[] leaves = { "leaves_neem", "leaves_mango", "leaves_tamarind", "leaves_peepal", "leaves_banyan" };
        string[] barks = { "bark_brown_01", "bark_willow", "bark_brown_01", "bark_bluegum" };
        int done = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Dir + "/Materials" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) continue;
            int num = 0; int.TryParse(System.Text.RegularExpressions.Regex.Match(m.name, @"\d+").Value, out num);
            bool foliage = m.name.StartsWith("Leaf") || m.name.StartsWith("Bud") || m.name.StartsWith("Material__");
            if (foliage)
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Art/Vegetation/{leaves[num % leaves.Length]}.png");
                if (tex == null) { Debug.LogWarning("TreePack: no leaf picture for " + m.name); continue; }
                m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex);
                float tint = 0.92f + 0.08f * Mathf.Repeat(num * 0.37f, 1f);
                m.SetColor("_BaseColor", new Color(tint, tint, tint, 1f)); m.SetColor("_Color", new Color(tint, tint, tint, 1f));
                Cutout(m);
            }
            else
            {
                string bark = barks[num % barks.Length];
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Textures/PolyHaven/{bark}_diff_1k.jpg");
                var nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Game/Textures/PolyHaven/{bark}_nor_gl_1k.jpg");
                if (tex == null) { Debug.LogWarning("TreePack: no bark picture for " + m.name); continue; }
                m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex);
                m.SetColor("_BaseColor", Color.white); m.SetColor("_Color", Color.white);
                if (nor != null)
                {
                    var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(nor));
                    if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                    m.SetTexture("_BumpMap", nor); m.EnableKeyword("_NORMALMAP");
                }
            }
            EditorUtility.SetDirty(m);
            done++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"TREEIMPOSTOR: {done} tree materials given leaf and bark pictures");
    }

    /// <summary>
    /// The pack's trees brought to a phone's budget: each tree's full model (LOD0) simplified to at most 6000 triangles
    /// (MeshReduce, Unity's mesh simplifier) and shown only within about 18 m; the far picture beyond. They had carried up
    /// to 52k vertices each along every road, and the phone ran at 19-25 fps everywhere at half resolution.
    ///   Unity -batchmode -quit -projectPath . -executeMethod TreePack.MobileBudget
    /// </summary>
    public static void MobileBudget()
    {
        // 10k: at 6k the sparsest trees had lost most of their leaves (and one its trunk)
        const int Budget = 10000;
        Directory.CreateDirectory(Dir + "/Mobile");
        int total0 = 0, total1 = 0;
        // the pack's own meshes by name: always reduced from these (never from an earlier reduction)
        var originals = new System.Collections.Generic.Dictionary<string, Mesh>();
        foreach (var a in AssetDatabase.LoadAllAssetsAtPath(Fbx)) if (a is Mesh om && !originals.ContainsKey(om.name)) originals[om.name] = om;
        Mesh Original(Mesh m)
        {
            if (m == null || !AssetDatabase.GetAssetPath(m).Contains("/Mobile/")) return m;
            string n = m.name.EndsWith("_reduced") ? m.name.Substring(0, m.name.Length - 8) : m.name;
            return originals.TryGetValue(n, out var o) ? o : m;
        }
        foreach (var name in Keep)
        {
            string path = $"{PrefabDir}/TP_{name}.prefab";
            if (!File.Exists(path)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var lod0 = root.transform.Find("LOD0");
            int before = 0, after = 0;
            var filters = lod0 != null ? lod0.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0];
            // the tree's own meshes from the pack's model, in the same order (an earlier reduction is never reduced again)
            var srcTree = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx)?.transform.Find(name);
            var srcFilters = srcTree != null ? srcTree.GetComponentsInChildren<MeshFilter>(true) : new MeshFilter[0];
            for (int f = 0; f < filters.Length; f++)
            {
                var mf = filters[f];
                if (mf.sharedMesh != null && AssetDatabase.GetAssetPath(mf.sharedMesh).Contains("/Mobile/"))
                    mf.sharedMesh = f < srcFilters.Length && srcFilters[f].sharedMesh != null ? srcFilters[f].sharedMesh : Original(mf.sharedMesh);
                if (mf.sharedMesh != null) before += Tris(mf.sharedMesh);
            }
            float keep = before > Budget ? Budget / (float)before : 1f;
            int k = 0;
            foreach (var mf in filters)
            {
                var m = mf.sharedMesh; if (m == null) continue;
                if (keep < 0.999f)
                {
                    var r = MeshReduce.Reduce(m, keep);
                    if (r != m)
                    {
                        string ap = $"{Dir}/Mobile/{name}_{k++}.asset";
                        if (File.Exists(ap)) AssetDatabase.DeleteAsset(ap);
                        AssetDatabase.CreateAsset(r, ap); mf.sharedMesh = r;
                    }
                }
                after += Tris(mf.sharedMesh);
            }
            var lg = root.GetComponent<LODGroup>();
            if (lg != null)
            {
                var lods = lg.GetLODs();
                if (lods.Length >= 2) { lods[0].screenRelativeTransitionHeight = 0.40f; lg.SetLODs(lods); lg.RecalculateBounds(); }
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            total0 += before; total1 += after;
            Debug.Log($"TREEBUDGET {name}: {before} -> {after} triangles");
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"TREEBUDGET: all trees {total0} -> {total1} triangles");
    }

    static int Tris(Mesh m) { long n = 0; for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s); return (int)(n / 3); }

    /// <summary>Check pictures: each tree near (its full model) and as its far picture, side by side. Logs/shots/tree_*.png</summary>
    static void TreeCheck(GameObject prefab, string name)
    {
        var inst = Object.Instantiate(prefab);
        var lg = inst.GetComponent<LODGroup>(); if (lg != null) lg.enabled = false;
        var lod0 = inst.transform.Find("LOD0"); var imp = inst.transform.Find("LOD1_Impostor");
        var rs = inst.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var cam = new GameObject("TreeCam").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
        cam.fieldOfView = 40f; cam.farClipPlane = 500f;
        var light = new GameObject("Sun").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        float dist = b.size.y * 1.6f;
        cam.transform.SetPositionAndRotation(b.center + new Vector3(0.3f, 0.1f, -1f).normalized * dist, Quaternion.LookRotation(-new Vector3(0.3f, 0.1f, -1f)));
        var sheet = new Texture2D(1024, 512, TextureFormat.RGB24, false);
        var rt = new RenderTexture(512, 512, 24);
        for (int view = 0; view < 2; view++)
        {
            if (lod0 != null) lod0.gameObject.SetActive(view == 0);
            if (imp != null) imp.gameObject.SetActive(view == 1);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, 512, 512), view * 512, 0); RenderTexture.active = null;
        }
        cam.targetTexture = null; rt.Release();
        sheet.Apply();
        Directory.CreateDirectory("Logs/shots");
        File.WriteAllBytes($"Logs/shots/tree_{name}.png", sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet); Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(inst);
    }

    /// <summary>The tree from the front and the side onto one picture (alpha keyed); returns the half height it covers.</summary>
    static float BakePicture(GameObject root, Renderer[] rs, Bounds b, string name, out string texPath)
    {
        const int W = 256, H = 512;
        var layers = new int[rs.Length];
        for (int i = 0; i < rs.Length; i++) { layers[i] = rs[i].gameObject.layer; rs[i].gameObject.layer = ImpostorLayer; }
        var far = new Vector3(0f, -4000f, 0f);
        var home = root.transform.position;
        root.transform.position = far;
        b.center += far;
        var cam = new GameObject("ImpostorCam").AddComponent<Camera>();
        cam.orthographic = true; cam.cullingMask = 1 << ImpostorLayer;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f, 0f);   // magenta: keyed out below (URP may not keep alpha)
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 400f;
        bool fogWas = RenderSettings.fog; RenderSettings.fog = false;          // no haze on the picture
        var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        data.renderPostProcessing = false; data.renderShadows = false;
        var light = new GameObject("ImpostorSun").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.1f; light.cullingMask = 1 << ImpostorLayer;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var atlas = new Texture2D(W * 2, H, TextureFormat.RGBA32, false);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        float half = Mathf.Max(b.size.y * 0.5f, Mathf.Max(b.size.x, b.size.z) * 0.5f * H / W) * 1.02f;
        for (int view = 0; view < 2; view++)
        {
            var dir = view == 0 ? Vector3.forward : Vector3.right;
            cam.transform.SetPositionAndRotation(b.center - dir * 200f, Quaternion.LookRotation(dir));
            light.transform.rotation = Quaternion.LookRotation(dir + Vector3.down * 0.8f + Vector3.Cross(Vector3.up, dir) * 0.4f);   // lit from the viewer's side
            cam.orthographicSize = half;
            cam.aspect = (float)W / H;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            atlas.ReadPixels(new Rect(0, 0, W, H), view * W, 0);
            RenderTexture.active = null;
        }
        cam.targetTexture = null;
        RenderSettings.fog = fogWas;
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(light.gameObject); rt.Release();
        root.transform.position = home;
        for (int i = 0; i < rs.Length; i++) rs[i].gameObject.layer = layers[i];
        var all = atlas.GetPixels32();
        for (int i = 0; i < all.Length; i++)
        {
            var c = all[i];
            bool bg = c.r > 200 && c.g < 70 && c.b > 200;      // the magenta background (URP's alpha is not reliable here)
            all[i] = bg ? new Color32(0, 0, 0, 0) : new Color32(c.r, c.g, c.b, 255);
        }
        atlas.SetPixels32(all); atlas.Apply();
        Dilate(atlas);
        Directory.CreateDirectory(Dir + "/Impostors");
        texPath = $"{Dir}/Impostors/{name}_impostor.png";
        File.WriteAllBytes(texPath, atlas.EncodeToPNG());
        Object.DestroyImmediate(atlas);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.45f; ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
        return half;
    }

    /// <summary>Two crossed cards: the front view across x, the side view across z; normals tipped up so they light like a crown.</summary>
    static Renderer Cards(GameObject root, Bounds b, float half, int W, int H, string name, Material mat)
    {
        float hw = half * W / H, hh = half * 2f;
        var mesh = new Mesh { name = name + "_Impostor" };
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var t = new List<int>();
        void Card(Vector3 axis, float u0, float u1, Vector3 normal)
        {
            int k = v.Count;
            float baseY = b.center.y - half;
            v.Add(-axis * hw + Vector3.up * baseY); v.Add(axis * hw + Vector3.up * baseY);
            v.Add(axis * hw + Vector3.up * (baseY + hh)); v.Add(-axis * hw + Vector3.up * (baseY + hh));
            uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u1, 0f)); uv.Add(new Vector2(u1, 1f)); uv.Add(new Vector2(u0, 1f));
            var nn = (normal + Vector3.up * 0.8f).normalized;
            for (int i = 0; i < 4; i++) n.Add(nn);
            t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
        Card(Vector3.right, 0f, 0.5f, Vector3.back);
        Card(Vector3.back, 0.5f, 1f, Vector3.left);
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, $"{Dir}/Impostors/{name}_impostor.asset");
        var go = new GameObject("LOD1_Impostor");
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
        return mr;
    }

    /// <summary>Spreads leaf colours into the transparent pixels around them, so mipmaps do not get dark fringes.</summary>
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

/// <summary>Batch: import the tree pack and make its prefabs (Unity -batchmode -quit -executeMethod TreePackBatch.Run).</summary>
public static class TreePackBatch
{
    public static void Run()
    {
        var t = TreePack.Trees();
        foreach (var (p, role) in t)
        {
            int tris = 0;
            foreach (var mf in p.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null && mf.name != "LOD1_Impostor") tris += (int)(mf.sharedMesh.GetIndexCount(0) + (mf.sharedMesh.subMeshCount > 1 ? mf.sharedMesh.GetIndexCount(1) : 0) + (mf.sharedMesh.subMeshCount > 2 ? mf.sharedMesh.GetIndexCount(2) : 0)) / 3;
            var lg = p.GetComponent<LODGroup>();
            Debug.Log($"TREEPACK {p.name} role {role} tris {tris} size {lg.size:0.0} m");
        }
        Debug.Log("TREEPACK done " + t.Count);
    }
}
