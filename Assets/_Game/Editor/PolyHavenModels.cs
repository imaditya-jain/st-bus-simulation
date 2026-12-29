using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The CC0 Poly Haven 3D models the towns use (tools/fetch_polyhaven_models.py): rolling shop shutters and wall
/// air-conditioner units. Load(id) gives the model with its materials on URP Lit (albedo, normal map; mobile: no separate
/// roughness or metal maps), and its size and facing measured, so the builders can stand it against a wall. TownBuilder
/// puts shutters on some of the shop fronts and AC units on some of the upper floors (static, batched with the town).
/// Inspect() renders each from four sides to Logs/previews/ph_&lt;id&gt;.png.
/// </summary>
public static class PolyHavenModels
{
    const string Dir = "Assets/_Game/Models/PolyHaven";
    static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();

    /// <summary>The model asset (null if it was not downloaded), materials made mobile-friendly once.</summary>
    public static GameObject Load(string id)
    {
        if (cache.TryGetValue(id, out var g) && g != null) return g;
        string path = $"{Dir}/{id}/{id}_1k.fbx";
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) return null;
        if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription || mi.importCameras || mi.importLights || mi.importAnimation)
        {
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importCameras = false; mi.importLights = false; mi.importAnimation = false;
            mi.SaveAndReimport();
        }
        g = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        cache[id] = g;
        return g;
    }

    /// <summary>A placed copy: scaled to fit (width, height), its thin side against the wall, facing out along +z of `place`.</summary>
    public static GameObject Place(string id, Transform parent, Matrix4x4 place, float width, float height, bool flip = false)
    {
        var asset = Load(id);
        if (asset == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        var b = LocalBounds(go);
        // the model's thin axis becomes z (depth off the wall)
        var turn = b.size.x < b.size.z ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
        var sz = turn * b.size; sz = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
        float s = Mathf.Min(width / Mathf.Max(0.01f, sz.x), height / Mathf.Max(0.01f, sz.y));
        // which way it faces: the side most of its surface looks to (after the turn) goes out from the wall
        float facing = 0f;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var nrm = mf.sharedMesh.normals;
            var toRoot = Matrix4x4.Rotate(turn) * Matrix4x4.Rotate(Quaternion.Inverse(go.transform.rotation)) * mf.transform.localToWorldMatrix;
            foreach (var nn in nrm) facing += toRoot.MultiplyVector(nn).z;
        }
        if (facing < 0f) flip = !flip;
        var rot = place.rotation * (flip ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity) * turn;
        go.transform.localScale = Vector3.one * s;
        go.transform.rotation = rot;
        // sit on the place point (bottom of the model at its y, back against the wall at its z)
        var wb = WorldBounds(go);
        go.transform.position += place.GetPosition() - new Vector3(wb.center.x, wb.min.y, wb.center.z) + place.rotation * Vector3.forward * (sz.z * s * 0.5f + 0.02f);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; }
        // small things: gone beyond about 70 m (a LODGroup with one level), cheap on a phone
        var lg = go.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(0.05f, go.GetComponentsInChildren<Renderer>()) });                       // about 60 m for a shop shutter
        lg.RecalculateBounds();
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        foreach (Transform c in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.BatchingStatic);
        return go;
    }

    static Bounds LocalBounds(GameObject go)
    {
        var saved = (go.transform.position, go.transform.rotation, go.transform.localScale);
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
        var b = WorldBounds(go);
        go.transform.SetPositionAndRotation(saved.position, saved.rotation); go.transform.localScale = saved.localScale;
        return b;
    }

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    /// <summary>Each model from four sides (front = +z) to Logs/previews, with its size: to check facing and scale.</summary>
    public static void Inspect()
    {
        Directory.CreateDirectory("Logs/previews");
        foreach (var id in new[] { "rollershutter_door", "rollershutter_window_01", "exterior_aircon_unit" })
        {
            var asset = Load(id);
            if (asset == null) { Debug.LogWarning("PH: missing " + id); continue; }
            var go = Object.Instantiate(asset);
            var b = WorldBounds(go);
            Debug.Log($"PH {id}: size {b.size} centre {b.center}");
            // a wall behind it, to see which side faces out
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = b.center - new Vector3(0f, 0f, b.extents.z + 0.06f); wall.transform.localScale = new Vector3(b.size.x * 1.6f, b.size.y * 1.4f, 0.1f);
            const int layer = 31, W = 400, H = 320;
            foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.layer = layer;
            wall.layer = layer;
            var sheet = new Texture2D(W * 4, H, TextureFormat.RGB24, false);
            var rt = new RenderTexture(W, H, 24);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.cullingMask = 1 << layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.65f, 0.7f); cam.targetTexture = rt; cam.fieldOfView = 35f;
            var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.cullingMask = 1 << layer; sun.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
            var dirs = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            float r = b.extents.magnitude * 3.2f;
            for (int i = 0; i < 4; i++)
            {
                cam.transform.position = b.center + dirs[i] * r + Vector3.up * r * 0.15f;
                cam.transform.LookAt(b.center);
                cam.nearClipPlane = 0.01f; cam.farClipPlane = r * 4f;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                sheet.SetPixels(i * W, 0, W, H, tex.GetPixels());
                Object.DestroyImmediate(tex);
            }
            RenderTexture.active = null; cam.targetTexture = null; sheet.Apply();
            File.WriteAllBytes($"Logs/previews/ph_{id}.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet); rt.Release();
            Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(sun.gameObject); Object.DestroyImmediate(wall); Object.DestroyImmediate(go);
        }
        Debug.Log("PH: inspect done");
    }
}
