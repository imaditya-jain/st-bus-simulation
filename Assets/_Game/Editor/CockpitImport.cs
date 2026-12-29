using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The driver's arms for the cockpit view (Cockpit, DriverArms): "Game Ready FPS Arms" from CGTrader (Royalty Free licence,
/// downloaded by the user's CGTrader session into incoming_models/cgtrader/fps_arms), brought in for a phone:
///   - the FBX copied to Assets/_Game/Models/Cockpit (rig kept as plain transforms, no animation, no imported materials),
///   - its PBR maps (albedo, OpenGL normal, AO, and the AORM map split by tools into URP's metallic/smoothness: R metal,
///     A smoothness) at 1024 px,
///   - one URP Lit material, the skin a little darker (a Maharashtrian driver's arms), and
///   - the prefab Resources/Cockpit/DriverArms that DriverArms poses on the steering wheel at run time.
/// Logs every bone with its bind-pose position (CKPTBONE lines) so the IK can be checked against the real skeleton.
///   Unity -batchmode -quit -projectPath . -executeMethod CockpitImport.Run
/// </summary>
public static class CockpitImport
{
    const string Src = "incoming_models/cgtrader/fps_arms";
    const string Dir = "Assets/_Game/Models/Cockpit";
    const string Prefab = "Assets/_Game/Resources/Cockpit/DriverArms.prefab";

    public static void Run()
    {
        if (!File.Exists(Src + "/arms.fbx")) { Debug.LogError("CKPT: no " + Src + "/arms.fbx"); return; }
        Directory.CreateDirectory(Dir + "/Textures");
        Directory.CreateDirectory("Assets/_Game/Resources/Cockpit");
        File.Copy(Src + "/arms.fbx", Dir + "/arms.fbx", true);
        foreach (var t in new[] { "T_arms_A.png", "T_arms_N.png", "T_arms_MS.png", "T_arms_AO.png" })
            File.Copy(Src + "/" + t, Dir + "/Textures/" + t, true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        var mi = (ModelImporter)AssetImporter.GetAtPath(Dir + "/arms.fbx");
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importCameras = false; mi.importLights = false;
        mi.meshCompression = ModelImporterMeshCompression.Medium;
        mi.isReadable = false;
        mi.optimizeGameObjects = false;                    // DriverArms needs the bones as transforms
        mi.SaveAndReimport();

        Texture2D Tex(string n, bool normal, bool srgb)
        {
            string p = Dir + "/Textures/" + n;
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = 1024;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        var albedo = Tex("T_arms_A.png", false, true);
        var nrm = Tex("T_arms_N.png", true, false);
        var ms = Tex("T_arms_MS.png", false, false);
        var ao = Tex("T_arms_AO.png", false, false);

        string matPath = Dir + "/DriverArms.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", new Color(0.80f, 0.64f, 0.53f));            // a darker, warmer skin than the pack's
        mat.SetTexture("_BumpMap", nrm); mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", ms); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness", 0.55f);
        mat.SetTexture("_OcclusionMap", ao); mat.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(mat);

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/arms.fbx");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.name = "DriverArms";
        int smr = 0, tris = 0;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (r is SkinnedMeshRenderer s)
            {
                smr++; s.updateWhenOffscreen = true;
                if (s.sharedMesh != null) tris += s.sharedMesh.triangles.Length / 3;
            }
        }
        // the pack's high-poly sculpt (its normal map's bake source, 2.9 million triangles) is not for drawing: left out
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : null;
            if (mesh == null) { var mf = r.GetComponent<MeshFilter>(); if (mf != null) mesh = mf.sharedMesh; }
            if (mesh != null && mesh.triangles.Length / 3 > 100000)
            {
                r.enabled = false;
                Debug.Log($"CKPT: {r.name} ({mesh.triangles.Length / 3} triangles) left out: the normal map's bake source");
            }
        }
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        PrefabUtility.SaveAsPrefabAsset(inst, Prefab);

        // the skeleton with its bind-pose positions, for the IK and the grip
        var sb = new StringBuilder();
        var b = new Bounds(); bool first = true;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
        sb.AppendLine($"CKPT arms: {smr} skinned renderers, {tris} triangles, bounds centre {b.center:F3} size {b.size:F3}");
        void Walk(Transform t, string path)
        {
            sb.AppendLine($"CKPTBONE {path} pos {t.position:F3} fwd {t.forward:F2} up {t.up:F2}");
            foreach (Transform c in t) Walk(c, path + "/" + c.name);
        }
        Walk(inst.transform, inst.name);
        Debug.Log(sb.ToString());
        Object.DestroyImmediate(inst);
        AssetDatabase.SaveAssets();
        Debug.Log("CKPT: done");
    }
}
