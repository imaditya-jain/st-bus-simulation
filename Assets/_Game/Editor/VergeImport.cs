using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The roadside ground cover for VergePlants: CC0 photoscanned plants and rocks from Poly Haven
/// (tools/fetch_polyhaven_models.py), each made fit for a phone and saved as a prefab in Resources/Vegetation/Verge:
///   - its meshes joined into one, one submesh per material, the pivot at the foot, the height normalised to 1 m (the
///     runtime scales each copy to the plant's real height),
///   - brought down to its triangle budget (MeshReduce),
///   - its materials as URP Lit (albedo and OpenGL normal map), foliage alpha-clipped and double-sided, instancing on.
///   Unity -batchmode -quit -projectPath . -executeMethod VergeImport.Run   (copies Staging/PolyHavenVeg in first)
/// </summary>
public static class VergeImport
{
    const string Staged = "Staging/PolyHavenVeg";
    const string Dir = "Assets/_Game/Models/PolyHaven";
    const string Out = "Assets/_Game/Resources/Vegetation/Verge";

    // id, kind (0 shrub, 1 weeds / flowers, 2 grass, 3 rock / stump, 4 dry branches), triangle budget, height range (m)
    static readonly (string id, int kind, int tris, float h0, float h1)[] Set =
    {
        ("shrub_02", 0, 1400, 0.8f, 1.4f), ("shrub_03", 0, 900, 0.6f, 1.0f), ("shrub_04", 0, 1400, 0.9f, 1.5f),
        ("wild_rooibos_bush", 0, 1200, 0.7f, 1.2f),
        ("fern_02", 1, 500, 0.4f, 0.7f), ("weed_plant_02", 1, 700, 0.5f, 0.9f), ("nettle_plant", 1, 900, 0.7f, 1.1f),
        ("shrub_sorrel_01", 1, 400, 0.25f, 0.4f), ("flower_empodium", 1, 400, 0.15f, 0.3f), ("flower_gazania", 1, 600, 0.2f, 0.35f),
        ("grass_medium_01", 2, 900, 0.4f, 0.75f), ("grass_bermuda_01", 2, 500, 0.15f, 0.3f),
        ("rock_07", 3, 600, 0.4f, 1.1f), ("rock_09", 3, 600, 0.4f, 1.0f), ("stone_01", 3, 500, 0.2f, 0.5f), ("tree_stump_01", 3, 600, 0.3f, 0.6f),
        ("dry_branches_medium_01", 4, 600, 0.3f, 0.6f),
    };

    public static void Run()
    {
        // bring the staged downloads into the project (the FBX finds its textures at the paths it expects)
        foreach (var e in Set)
        {
            string src = Path.Combine(Staged, e.id), dst = Path.Combine(Dir, e.id);
            if (!Directory.Exists(src) || Directory.Exists(dst)) continue;
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(src.Length + 1), to = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(f, to, true);
            }
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Directory.CreateDirectory(Out);
        int made = 0;
        foreach (var e in Set)
        {
            var model = PolyHavenModels.Load(e.id);
            if (model == null) { Debug.LogWarning("VERGE: no " + e.id); continue; }
            var inst = Object.Instantiate(model);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            // gather (mesh, submesh, material, matrix) and join them by material
            var groups = new Dictionary<Material, List<CombineInstance>>();
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mats = mr.sharedMaterials;
                for (int sub = 0; sub < mf.sharedMesh.subMeshCount; sub++)
                {
                    var m = mats[Mathf.Min(sub, mats.Length - 1)];
                    if (m == null) continue;
                    if (!groups.TryGetValue(m, out var l)) groups[m] = l = new List<CombineInstance>();
                    l.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = sub, transform = mr.transform.localToWorldMatrix });
                }
            }
            if (groups.Count == 0) { Object.DestroyImmediate(inst); continue; }
            var parts = new List<CombineInstance>(); var partMats = new List<Material>();
            foreach (var kv in groups)
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(kv.Value.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity }); partMats.Add(kv.Key);
            }
            var joined = new Mesh { name = "Verge_" + e.id, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            joined.CombineMeshes(parts.ToArray(), false, false);
            // foot at the origin, 1 m tall
            var b = joined.bounds;
            float hgt = Mathf.Max(0.05f, b.size.y);
            var v = joined.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = new Vector3(v[i].x - b.center.x, v[i].y - b.min.y, v[i].z - b.center.z) / hgt;
            joined.vertices = v; joined.RecalculateBounds();
            int tris = 0; for (int k = 0; k < joined.subMeshCount; k++) tris += (int)joined.GetIndexCount(k) / 3;
            var reduced = tris > e.tris ? MeshReduce.Reduce(joined, e.tris / (float)tris) : joined;
            if (reduced.vertexCount < 65000) reduced.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            reduced.name = "Verge_" + e.id;
            string meshPath = $"{Out}/{e.id}_mesh.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(reduced, meshPath);
            // materials: URP Lit, albedo + normal, foliage clipped and double-sided, instanced
            var outMats = new Material[partMats.Count];
            bool foliage = e.kind != 3;
            for (int k = 0; k < partMats.Count; k++)
            {
                var src = partMats[k];
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = $"Verge_{e.id}_{k}" };
                // the model's own pictures by Poly Haven's file names (the FBX's material description had linked none:
                // the plants came out white): the colour with the leaves' alpha merged in (<id>_diffa_1k.png, made by
                // tools from _diff + _alpha) or the plain colour, and the OpenGL normal map
                string tdir = $"{Dir}/{e.id}/textures/{e.id}";
                Texture2D Tex(string path, bool normal, bool alpha)
                {
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) return null;
                    bool dirty = false;
                    if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                    if (ti.maxTextureSize != 512) { ti.maxTextureSize = 512; dirty = true; }
                    if (alpha && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.45f; dirty = true; }
                    if (dirty) ti.SaveAndReimport();
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
                Texture baseTex = Tex(tdir + "_diffa_1k.png", false, true) ?? Tex(tdir + "_diff_1k.jpg", false, false);
                Texture nrm = Tex(tdir + "_nor_gl_1k.exr", true, false);
                if (baseTex == null) Debug.LogWarning($"VERGE {e.id}: no colour picture in {tdir}_*");
                if (baseTex != null) m.SetTexture("_BaseMap", baseTex);
                m.SetColor("_BaseColor", Color.white);
                if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 0.8f); }
                m.SetFloat("_Smoothness", foliage ? 0.18f : 0.12f);
                if (foliage && baseTex != null && baseTex.name.EndsWith("_diffa_1k"))
                {
                    m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
                    m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;
                }
                m.enableInstancing = true;
                string mp = $"{Out}/{e.id}_{k}.mat";
                AssetDatabase.DeleteAsset(mp);
                AssetDatabase.CreateAsset(m, mp);
                outMats[k] = m;
            }
            var go = new GameObject(e.id);
            go.AddComponent<MeshFilter>().sharedMesh = reduced;
            go.AddComponent<MeshRenderer>().sharedMaterials = outMats;
            var info = go.AddComponent<VergePlantInfo>(); info.kind = e.kind; info.h0 = e.h0; info.h1 = e.h1;
            PrefabUtility.SaveAsPrefabAsset(go, $"{Out}/{e.id}.prefab");
            Object.DestroyImmediate(go); Object.DestroyImmediate(inst);
            int after = 0; for (int k = 0; k < reduced.subMeshCount; k++) after += (int)reduced.GetIndexCount(k) / 3;
            Debug.Log($"VERGE {e.id}: {tris} -> {after} triangles, {outMats.Length} materials, {hgt:0.00} m tall as made");
            made++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"VERGE: {made} roadside plants and rocks ready");
    }
}
