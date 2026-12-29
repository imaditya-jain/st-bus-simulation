using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Check pictures of every tree prefab as the phone draws it: each tree from 7 m (the trunk and its bark), 25 m and 60 m
/// (its plainer LODs / far picture), at the phone's Medium LOD bias, lit by a sun with shadows. Logs each renderer's
/// materials (shader, textures, alpha cut) as TREELINE lines, so a trunk drawn with a leaf picture or no texture shows.
///   Unity -batchmode -quit -projectPath . -executeMethod TreeLineup.Run      -> Logs/shots/treeline_<n>.png
/// </summary>
public static class TreeLineup
{
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.75f);
        RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.5f);
        RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.24f);
        float lodBias = QualitySettings.lodBias;
        QualitySettings.lodBias = 0.6f;                    // the phone's Medium preset

        var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        groundMat.SetColor("_BaseColor", new Color(0.42f, 0.40f, 0.30f));
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = new Vector3(200f, 1f, 40f);
        ground.GetComponent<Renderer>().sharedMaterial = groundMat;

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
        sun.color = new Color(1f, 0.95f, 0.88f);
        sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

        var prefabs = new List<GameObject>();
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Game/Prefabs/Vegetation" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null || go.GetComponentInChildren<LODGroup>(true) == null && !path.Contains("Tree")) continue;
            if (!path.Contains("Tree") && !path.Contains("TP_") && !path.Contains("Mango") && !path.Contains("Flower")) continue;
            if (path.Contains("TP_Flower")) continue;           // left out of the planting (TreePack.Trees)
            prefabs.Add(go);
        }
        prefabs.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        Debug.Log($"TREELINE: {prefabs.Count} tree prefabs");

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.58f, 0.72f, 0.9f);
        cam.fieldOfView = 60f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 1500f;
        const int W = 640, H = 360, PerSheet = 6;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        float[] dists = { 7f, 25f, 60f };
        Texture2D sheet = null; int row = 0, sheetNo = 0;
        for (int i = 0; i < prefabs.Count; i++)
        {
            var p = prefabs[i];
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(p);
            inst.transform.position = new Vector3(i * 30f, 0f, 0f);
            // the materials of every renderer, LOD by LOD
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                var mats = r.sharedMaterials;
                var parts = new List<string>();
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k];
                    if (m == null) { parts.Add($"[{k}] NULL"); continue; }
                    var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                    var nrm = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                    bool cut = m.IsKeywordEnabled("_ALPHATEST_ON");
                    parts.Add($"[{k}] {m.name} sh={m.shader.name} tex={(tex != null ? tex.name : "-")} nrm={(nrm != null ? nrm.name : "-")} cut={(cut ? m.GetFloat("_Cutoff").ToString("0.00") : "no")} q={m.renderQueue} inst={m.enableInstancing}");
                }
                Debug.Log($"TREELINE {p.name}/{r.name} mesh={(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " " + mf.sharedMesh.subMeshCount + "sub" : "-")} {string.Join(" | ", parts)}");
            }
            var rs = inst.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(inst.transform.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            if (sheet == null) { sheet = new Texture2D(W * 3, H * PerSheet, TextureFormat.RGB24, false); row = 0; }
            for (int v = 0; v < 3; v++)
            {
                float d = dists[v];
                var look = new Vector3(b.center.x, v == 0 ? Mathf.Min(3f, b.size.y * 0.3f) : b.center.y, b.center.z);
                var eye = new Vector3(b.center.x + d * 0.35f, 1.6f, b.center.z - d);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, W, H), v * W, (PerSheet - 1 - row) * H);
                RenderTexture.active = null;
            }
            Object.DestroyImmediate(inst);
            row++;
            if (row == PerSheet || i == prefabs.Count - 1)
            {
                sheet.Apply();
                Directory.CreateDirectory("Logs/shots");
                File.WriteAllBytes($"Logs/shots/treeline_{sheetNo}.png", sheet.EncodeToPNG());
                Debug.Log($"TREELINE sheet {sheetNo}: {string.Join(", ", prefabs.GetRange(i - row + 1, row).ConvertAll(x => x.name))}");
                Object.DestroyImmediate(sheet); sheet = null; sheetNo++;
            }
        }
        rt.Release();
        QualitySettings.lodBias = lodBias;
        Debug.Log("TREELINE: done");
    }
}
