using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Three mango trees (CGTrader "Mango Tree Pack", Royalty Free; in Assets/_Game/Models/MangoTrees) - the dense, dark
/// canopies that line Vidarbha's field edges, stand in its villages and fill the orchards beside the road. Low-poly
/// already (1300-4300 triangles); the leaves alpha-cut and double-sided from their own leaf picture with its normal map,
/// the bark with its own; made into prefabs like the tree pack's (TreePack.MakePrefab: the tree near, an impostor beyond,
/// a trunk collider). Roles: field boundary, village, orchard.
/// </summary>
public static class MangoTrees
{
    const string Dir = "Assets/_Game/Models/MangoTrees";
    const string PrefabDir = "Assets/_Game/Prefabs/Vegetation/TreePack";
    static readonly float[] Height = { 9.5f, 11f, 7.5f };

    public static List<(GameObject prefab, int role)> Trees()
    {
        var list = new List<(GameObject, int)>();
        for (int k = 1; k <= 3; k++)
        {
            string fbx = $"{Dir}/tree_mango_0{k}.fbx";
            if (!File.Exists(fbx)) continue;
            string path = $"{PrefabDir}/TP_Mango{k}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) prefab = Make(k, fbx, path);
            if (prefab != null) { list.Add((prefab, 2)); list.Add((prefab, 4)); list.Add((prefab, 3)); }
        }
        return list;
    }

    static Texture2D Tex(string path, bool normal, bool alpha)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti != null)
        {
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.maxTextureSize = 1024; ti.alphaIsTransparency = alpha; ti.mipMapsPreserveCoverage = alpha; ti.alphaTestReferenceValue = 0.45f;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material Mat(string name, string tex, string nrm, bool leaf)
    {
        string mp = $"{Dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
        m.SetTexture("_BaseMap", Tex(tex, false, leaf)); m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BumpMap", Tex(nrm, true, false)); m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness", leaf ? 0.22f : 0.08f);
        if (leaf)
        {
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450;
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Make(int k, string fbx, string path)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
        mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; mi.isReadable = false;
        mi.SaveAndReimport();
        var bark = Mat("Mango_Bark", $"{Dir}/mango_bark_diff.png", $"{Dir}/mango_bark_nrm.png", false);
        var leaf = Mat("Mango_Leaves", $"{Dir}/mango_leaves_diffa.png", $"{Dir}/mango_leaves_nrm.png", true);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        if (model == null) return null;
        var inst = Object.Instantiate(model);
        int tris = 0;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = (mats[i] != null ? mats[i].name : r.name).ToLowerInvariant();
                mats[i] = n.Contains("lea") || n.Contains("foli") || n.Contains("canopy") ? leaf : bark;
            }
            r.sharedMaterials = mats;
        }
        var prefab = TreePack.MakePrefab(inst, "Mango" + k, path, Height[k - 1]);
        Object.DestroyImmediate(inst);
        Debug.Log($"MANGOTREE {k}: {tris} triangles, made {path}");
        return prefab;
    }
}
