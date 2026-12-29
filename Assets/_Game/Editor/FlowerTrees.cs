using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Two flowering trees for the avenues and the villages (CGTrader "Realistic Trees - Pack of 2", Royalty Free; in
/// Assets/_Game/Models/FlowerTrees): the leaves alpha-cut and double-sided from their own leaf picture, the bark with its
/// normal map, the mesh brought down to a phone's budget (MeshReduce, 9000 triangles), then made into a prefab like the
/// tree pack's own (TreePack.MakePrefab: the full tree near, an impostor beyond, a trunk collider). Roles: avenue, village.
/// </summary>
public static class FlowerTrees
{
    const string Dir = "Assets/_Game/Models/FlowerTrees";
    const string PrefabDir = "Assets/_Game/Prefabs/Vegetation/TreePack";

    public static List<(GameObject prefab, int role)> Trees()
    {
        var list = new List<(GameObject, int)>();
        for (int k = 1; k <= 2; k++)
        {
            string fbx = $"{Dir}/fbx/tree{k}.fbx";
            if (!File.Exists(fbx)) continue;
            string path = $"{PrefabDir}/TP_Flower{k}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) prefab = Make(k, fbx, path);
            if (prefab != null) { list.Add((prefab, 0)); list.Add((prefab, 4)); }
        }
        return list;
    }

    static Material Mat(string name, string tex, string nrm, bool leaf)
    {
        string mp = $"{Dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
        var ti = (TextureImporter)AssetImporter.GetAtPath(tex);
        if (ti != null) { ti.maxTextureSize = 1024; ti.alphaIsTransparency = leaf; ti.mipMapsPreserveCoverage = leaf; ti.alphaTestReferenceValue = 0.45f; ti.SaveAndReimport(); }
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex)); m.SetColor("_BaseColor", Color.white);
        if (nrm != null)
        {
            var ni = (TextureImporter)AssetImporter.GetAtPath(nrm);
            if (ni != null) { ni.textureType = TextureImporterType.NormalMap; ni.maxTextureSize = 1024; ni.SaveAndReimport(); }
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nrm)); m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Smoothness", 0.1f);
        if (leaf)
        {
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450;
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Make(int k, string fbx, string path)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
        mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.isReadable = true;
        mi.SaveAndReimport();
        var bark = Mat($"Flower{k}_Bark", $"{Dir}/tree{k}/bark_diffuse.png", $"{Dir}/tree{k}/bark_normal.png", false);
        var leaf = Mat($"Flower{k}_Leaf", $"{Dir}/tree{k}/leaf_diffuse.png", null, true);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (model == null) return null;
        var inst = Object.Instantiate(model);
        int tris = 0;
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
        var renderers = inst.GetComponentsInChildren<MeshRenderer>(true);
        MeshRenderer biggest = null; int most = -1;
        foreach (var r in renderers) { var mf = r.GetComponent<MeshFilter>(); int n = mf != null && mf.sharedMesh != null ? mf.sharedMesh.triangles.Length : 0; if (n > most) { most = n; biggest = r; } }
        foreach (var r in renderers)
        {
            string n = r.name.ToLowerInvariant();
            bool isLeaf = n.Contains("leaf") || n.Contains("leav") || n.Contains("foliage") || (!n.Contains("bark") && !n.Contains("trunk") && !n.Contains("branch") && r == biggest);
            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = isLeaf ? leaf : bark;
            r.sharedMaterials = mats;
        }
        IncomingModels.ReduceTo(inst, "flowertree" + k, 9000);
        var prefab = TreePack.MakePrefab(inst, "Flower" + k, path, k == 1 ? 10.5f : 12.5f);
        Object.DestroyImmediate(inst);
        Debug.Log($"FLOWERTREE {k}: {tris} triangles in the FBX, made {path}");
        return prefab;
    }
}
