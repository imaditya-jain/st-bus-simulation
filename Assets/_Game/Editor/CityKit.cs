using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The city's building kit made from downloaded models (CGTrader, Royalty Free; IncomingModels imports them): each one
/// turned so its front (the shop fronts, the entrance) faces -z (the road, as CityBuilder places them), scaled to its real
/// width, stood on the ground and centred, its pictures on its materials, brought down to a phone's triangle budget
/// (MeshReduce), with a box collider and one LOD level that drops it when it is small on screen. Saved to
/// Assets/_Game/Prefabs/CityKit/&lt;role&gt;_&lt;slug&gt;.prefab; CityBuilder's frontage puts them on plots that fit, facing the road.
/// Run: Unity -batchmode -quit -projectPath . -executeMethod CityKit.Make
/// </summary>
public static class CityKit
{
    public class Spec
    {
        public string slug, role;          // role: shop, house, apartment, school, office, stall, kiosk, tank
        public float width = 12f;          // the real width across the front, metres
        public float yaw;                  // turns the model so its front faces -z
        public int maxTris = 9000;
        public bool flip;                  // a model built inside out (its faces wound the wrong way): turned the right way round
        public float shade = 1f;           // its photographed colours darkened (a bright white facade glared in the sun)
        public string[] drop = new string[0];
        public (string mat, string albedo, string normal)[] tex = new (string, string, string)[0];   // pictures the model file does not link
    }

    // after each model's import preview (IncomingModels.Preview, Logs/previews): its role, real width across the front, which
    // way it faces; all CGTrader free, Royalty Free licence, photographed facades
    public static readonly List<Spec> Specs = new List<Spec>
    {
        // a three-storey commercial block with shop fronts at street level (one photographed facade atlas)
        new Spec { slug = "b_commercial", role = "shop", width = 12f, yaw = 0f, maxTris = 30000,
                   tex = new[] { ("yellow_store_front", "texture.jpg", (string)null), ("Material.001", "texture.jpg", null) } },
        // a two-storey plastered building with barred windows and a door: the Zilla Parishad school block
        new Spec { slug = "b_school", role = "school", width = 15f, yaw = 0f, maxTris = 4000, flip = true, drop = new[] { "ground" } },
        // four-storey residential block, PBR
        // (models of a few ten thousand triangles are kept whole: simplifying a wall closes its window openings)
        new Spec { slug = "b_resiblock", role = "apartment", width = 15.7f, yaw = 0f, maxTris = 14000 },
        // two six-storey apartment towers
        new Spec { slug = "b_apt_towers", role = "apartment", width = 16.7f, yaw = 0f, maxTris = 27000 },
        // a nine-storey housing block (long: it takes the real map's big footprints)
        new Spec { slug = "b_balkan9", role = "apartment", width = 21.7f, yaw = 0f, maxTris = 12100, shade = 0.8f, drop = new[] { "9StoryBuilding_M1_ShadowMesh" } },
        // a two-storey town house: plaster, wooden door, rolling shutter
        new Spec { slug = "b_townhouse", role = "house", width = 10.2f, yaw = 0f, maxTris = 4000,
                   tex = new[] { ("residental_building", "building_texture.png", "building_texture_N.png") } },
        // the earlier city apartment block
        new Spec { slug = "apartment01", role = "apartment", width = 25.4f, yaw = 0f, maxTris = 33000 },
        // a street booth with a striped awning (tea, vada pav)
        new Spec { slug = "p_stall", role = "stall", width = 2.6f, yaw = 0f, maxTris = 2100 },
    };

    const string Dir = "Assets/_Game/Prefabs/CityKit";

    // the plaster and distemper colours of a Maharashtra town's walls
    static readonly Color[] Plaster =
    {
        new Color(0.93f, 0.86f, 0.70f), new Color(0.95f, 0.87f, 0.56f), new Color(0.92f, 0.72f, 0.64f),
        new Color(0.74f, 0.86f, 0.74f), new Color(0.72f, 0.82f, 0.92f), new Color(0.95f, 0.94f, 0.90f),
    };

    /// <summary>The player's bus bodies (PlayerBodies) and the city kit in one editor start.</summary>
    public static void MakeAll()
    {
        PlayerBodies.Make();
        Make();
    }

    public static void Make()
    {
        Directory.CreateDirectory(Dir);
        // ONLY=slug1,slug2: rebuild just those (a quick look at one model)
        string only = System.Environment.GetEnvironmentVariable("ONLY");
        foreach (var sp in Specs) if (string.IsNullOrEmpty(only) || System.Array.IndexOf(only.Split(','), sp.slug) >= 0) Build(sp);
        AssetDatabase.SaveAssets();
        Debug.Log($"CITYKIT done: {Specs.Count} buildings");
    }

    /// <summary>The kit's prefabs of a role, with their footprints (width along the road, depth away from it).</summary>
    static readonly string[] Rejected = { "b_school", "b_balkan9" };

    public static List<(GameObject prefab, Vector2 size)> Of(string role)
    {
        var list = new List<(GameObject, Vector2)>();
        if (!Directory.Exists(Dir)) return list;
        foreach (var path in Directory.GetFiles(Dir, role + "_*.prefab"))
        {
            // left out of the towns: the school (its hipped roof is far taller than its walls - from the road it stood as a
            // great sloping wedge) and the nine-storey block (its materials render washed out and see-through, a hollow box)
            if (System.Array.Exists(Rejected, r => path.Contains(r))) continue;
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (p == null) continue;
            var box = p.GetComponent<BoxCollider>();
            list.Add((p, box != null ? new Vector2(box.size.x, box.size.z) : new Vector2(12f, 12f)));
        }
        return list;
    }

    static void Build(Spec sp)
    {
        string path = IncomingModels.Imported(sp.slug);
        var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (asset == null) { Debug.LogWarning("CITYKIT not imported: " + sp.slug); return; }
        var root = new GameObject(sp.slug);
        var model = Object.Instantiate(asset, root.transform);
        model.name = "Model";
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            if (System.Array.IndexOf(sp.drop, r.name) >= 0) Object.DestroyImmediate(r.gameObject);
        if (sp.flip)
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var fm = Object.Instantiate(mf.sharedMesh); fm.name = mf.sharedMesh.name + "_flipped";
                for (int k = 0; k < fm.subMeshCount; k++) { var t = fm.GetTriangles(k); System.Array.Reverse(t); fm.SetTriangles(t, k); }
                var nrm = fm.normals; for (int k = 0; k < nrm.Length; k++) nrm[k] = -nrm[k]; fm.normals = nrm;
                string fdir = System.IO.Path.GetDirectoryName(IncomingModels.Imported(sp.slug)) + "/Reduced";
                Directory.CreateDirectory(fdir);
                AssetDatabase.CreateAsset(fm, $"{fdir}/{System.Text.RegularExpressions.Regex.Replace(fm.name, "[^A-Za-z0-9_.-]", "_")}.asset");
                mf.sharedMesh = fm;
            }
        IncomingModels.ReduceTo(model, sp.slug, sp.maxTris);
        IncomingModels.MobileMaterials(model, sp.slug);
        // building materials are stone, plaster and paint, not metal (a metallic setting carried over from the model file
        // left a whole facade black without a reflection to show); glass stays glossy
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                bool glass = m.name.ToLowerInvariant().Contains("glass");
                if (sp.shade < 1f && m.mainTexture != null && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(sp.shade, sp.shade, sp.shade * 0.97f, 1f));
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", glass ? 0.85f : Mathf.Min(m.GetFloat("_Smoothness"), 0.3f));
                if (m.HasProperty("_MetallicGlossMap")) { m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); }
                // no glow of its own (a texture pack's night-window emission map lit whole facades white by day)
                m.DisableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(m);
            }
        // the pictures the model file does not link, by material name
        foreach (var (mat, albedo, normal) in sp.tex)
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.name.Contains(mat.Replace('.', '_')) && !m.name.Contains(mat)) continue;   // (saved copies are named <slug>_<material>)
                    string dir = System.IO.Path.GetDirectoryName(IncomingModels.Imported(sp.slug)) + "/Textures/";
                    var a = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + albedo);
                    if (a != null) { m.SetTexture("_BaseMap", a); m.mainTexture = a; m.SetColor("_BaseColor", Color.white); }
                    if (normal != null)
                    {
                        if (AssetImporter.GetAtPath(dir + normal) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                        var n = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + normal);
                        if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
                    }
                    EditorUtility.SetDirty(m);
                }
        model.transform.rotation = Quaternion.Euler(0f, sp.yaw, 0f) * model.transform.rotation;
        var b = Bounds(model);
        model.transform.localScale *= sp.width / Mathf.Max(0.01f, b.size.x);
        b = Bounds(model);
        model.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
        b = Bounds(model);
        var box = root.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
        var rs = root.GetComponentsInChildren<Renderer>();
        foreach (var r in rs) r.shadowCastingMode = ShadowCastingMode.On;
        // two levels of detail: the whole model only while the building is large on screen, a copy with about a fifth of
        // its triangles in the middle distance, nothing once it is small (a street of the full models was millions of
        // triangles on the phone)
        var far = Object.Instantiate(model, root.transform);
        far.name = "Far";
        far.transform.SetPositionAndRotation(model.transform.position, model.transform.rotation);
        far.transform.localScale = model.transform.localScale;
        int full = 0; foreach (var mf in model.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) full += (int)(mf.sharedMesh.triangles.Length / 3);
        if (full > 1500) IncomingModels.ReduceTo(far, sp.slug + "_far", Mathf.Max(800, full / 5));
        var farRs = far.GetComponentsInChildren<Renderer>();
        foreach (var r in farRs) r.shadowCastingMode = ShadowCastingMode.Off;
        var lg = root.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(0.2f, rs), new LOD(0.045f, farRs) });
        lg.RecalculateBounds();
        PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/{sp.role}_{sp.slug}.prefab");
        // two more colourways: the plain (untextured) walls in the plaster colours of a Maharashtra town; photographed
        // facades, glass and dark trim as they are (so a street of the same model does not look stamped out)
        int variants = 0;
        for (int v = 1; v <= 2 && sp.role != "stall"; v++)
        {
            bool any = false;
            var saved = new List<(Renderer r, Material[] m)>();
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials; saved.Add((r, (Material[])mats.Clone()));
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k];
                    if (m == null || m.mainTexture != null || !m.HasProperty("_BaseColor") || m.name.ToLowerInvariant().Contains("glass")) continue;
                    var c = m.GetColor("_BaseColor");
                    Color.RGBToHSV(c, out _, out float sat, out float val);
                    if (val < 0.45f || sat > 0.35f || c.a < 0.95f) continue;            // only pale wall colours
                    var tint = Plaster[(sp.slug.Length * 3 + v * 2 + k) % Plaster.Length];
                    string vpath = $"{System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(m))}/{m.name}_v{v}.mat";
                    var vm = AssetDatabase.LoadAssetAtPath<Material>(vpath);
                    if (vm == null) { vm = new Material(m); AssetDatabase.CreateAsset(vm, vpath); }
                    vm.SetColor("_BaseColor", new Color(tint.r * val / 0.8f, tint.g * val / 0.8f, tint.b * val / 0.8f, 1f));
                    EditorUtility.SetDirty(vm);
                    mats[k] = vm; any = true;
                }
                r.sharedMaterials = mats;
            }
            if (any) { PrefabUtility.SaveAsPrefabAsset(root, $"{Dir}/{sp.role}_{sp.slug}_v{v}.prefab"); variants++; }
            foreach (var (r, m) in saved) r.sharedMaterials = m;
        }
        if (variants > 0) Debug.Log($"CITYKIT {sp.slug}: {variants} colourways");
        // a picture from the road (its -z side, where CityBuilder puts the road) to check which way it faces
        IncomingModels.RenderView(root, b, $"Logs/previews/kit_{sp.slug}.png", new Vector3(0.25f, 0.3f, -1f));
        Object.DestroyImmediate(root);
        Debug.Log($"CITYKIT {sp.role}_{sp.slug}: {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} m");
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
