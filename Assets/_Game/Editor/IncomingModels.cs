using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Models from incoming_models (CGTrader, royalty free), checked before they are used:
///   Preview()       imports each candidate into Assets/_Game/Models/Incoming, logs its size and triangle count and renders a
///                   three-quarter view to Logs/previews, so it is clear what it is
///   MakeTraffic()   turns the accepted ones into traffic prefabs in Resources/Traffic/&lt;type&gt;/ (stood on the ground, nose along
///                   +z, real length, materials for mobile, a box collider), mixed in with the built-in vehicles
/// Run:  Unity -batchmode -quit -projectPath . -executeMethod IncomingModels.Preview
/// </summary>
public static class IncomingModels
{
    const string Dir = "Assets/_Game/Models/Incoming";

    // source file, slug
    static readonly (string src, string slug)[] Candidates =
    {
        ("incoming_models/Rickshaw.fbx", "rickshaw"),
        ("incoming_models/Kawasaki Ninja ZX-6R Sport Bike.fbx", "sportbike"),
        ("incoming_models/constuction_vehicle_5.fbx", "construction5"),
        ("incoming_models/Leyland FBX_OBJ/.fbx/Leyland 1.fbx", "leyland1"),
        ("incoming_models/36+truck.obj", "truck36"),
        // CGTrader free, Royalty Free licence (downloaded by the user's CGTrader session into incoming_models/cgtrader)
        ("incoming_models/cgtrader/utc1512c/x/utc fbx.fbx", "utc1512c"),             // UTC 1512C Tata state-transport bus
        ("incoming_models/cgtrader/jetbus/BUS+JETSET.fbx", "jetbus"),                  // AdiPutro JetBus AC coach
        ("incoming_models/cgtrader/ecoline/BUS+ECOLINE.fbx", "ecoline"),               // Ecoline AC coach
        ("incoming_models/cgtrader/transformer/cgtrader_optimized_Transformer_02.fbx", "transformer"),   // pole-mounted transformer (PBR)
        ("incoming_models/cgtrader/apartment01/x/Apartment Building_01_fbx.FBX", "apartment01"),          // city apartment block
        ("incoming_models/cgtrader/food_stall/x/Indian_Food_Ventor/source/FoodVentor.fbx", "food_stall"), // street food stall (PBR)
        ("incoming_models/cgtrader/auto_green/Rickshaw.fbx", "auto_green"),                        // auto-rickshaw (albedo, metal/smooth, normal)
        ("incoming_models/cgtrader/maruti800/ALTO+800.fbx", "alto800"),                            // small hatchback
        ("incoming_models/cgtrader/carry_pickup/suzuki+carry+pit+truck+1993.fbx", "carry_pickup"), // mini pickup (like the Super Carry)
        ("incoming_models/cgtrader/tata1615/tata1615+.fbx", "tata1615"),                         // Tata 1615 lorry
        ("incoming_models/cgtrader/maruti800b/800.fbx", "maruti800"),                              // Maruti 800
        // the city kit (CityKit): buildings and street props, CGTrader free, Royalty Free licence (a flat shop-row block, a
        // flat-coloured narrow house and a kiosk with a coffee brand's logo were tried and left out: low quality / branding)
        ("incoming_models/cgtrader/b_school/x/LPB03_fbx.fbx", "b_school"),                          // low-rise block with a baked atlas
        ("incoming_models/cgtrader/b_balkan9/9StoryBuilding_M1_FBX.fbx", "b_balkan9"),             // nine-storey residential tower
        ("incoming_models/cgtrader/b_resiblock/Final+Model.fbx", "b_resiblock"),                     // residential block (PBR)
        ("incoming_models/cgtrader/b_townhouse/residental_building.fbx", "b_townhouse"),             // town house (albedo, spec, normal)
        ("incoming_models/cgtrader/b_apt_towers/Final+R+.fbx", "b_apt_towers"),                      // apartment towers (PBR)
        ("incoming_models/cgtrader/b_commercial/x/fbx/building1.fbx", "b_commercial"),              // commercial building, one atlas
        ("incoming_models/cgtrader/p_stall/x/Booth.FBX", "p_stall"),                                // street booth (PBR)
    };

    // texture files that are someone's personal pictures or other countries' flags inside a downloaded model: not shipped
    // (and the model sites' own logos and placeholders: no branding in the game)
    static readonly string[] SkipTextures = { "WhatsApp", "Screenshot", "usa", "canda flag", "smile", "1745057733670", "blenderkit", "vs_rejected", "logo" };
    static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".psd", ".bmp", ".exr" };

    public static string Imported(string slug)
    {
        foreach (var (src, s) in Candidates)
            if (s == slug) return $"{Dir}/{slug}/{slug}{Path.GetExtension(src).ToLowerInvariant()}";
        return null;
    }

    static GameObject Import(string src, string slug)
    {
        string dst = Imported(slug);
        if (!File.Exists(src)) { Debug.LogWarning("INCOMING missing " + src); return null; }
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        if (!File.Exists(dst))
        {
            // the model's own texture folder (texture/, textures/, Textures/ beside it) into <dst>/Textures, so the importer
            // finds the pictures its materials name
            foreach (var tdirName in new[] { ".", "texture", "textures", "Textures", "tex", "maps", "../textures", "../Textures", "x/textures", "x/Textures", "x" })
            {
                string tsrc = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(src), tdirName));
                if (!Directory.Exists(tsrc)) continue;
                string tdst = Path.GetDirectoryName(dst) + "/Textures";
                Directory.CreateDirectory(tdst);
                foreach (var f in Directory.GetFiles(tsrc))
                {
                    string fn = Path.GetFileName(f);
                    bool skip = System.Array.IndexOf(ImageExt, Path.GetExtension(fn).ToLowerInvariant()) < 0;   // pictures only (no .blend etc.)
                    foreach (var k in SkipTextures) if (fn.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) skip = true;
                    if (!skip) File.Copy(f, Path.Combine(tdst, fn), true);
                }
                AssetDatabase.Refresh();
                // the city kit's pictures at most 1024 (a building is a few hundred pixels tall on the phone's screen)
                if (slug.StartsWith("b_") || slug.StartsWith("p_"))
                    foreach (var f in Directory.GetFiles(tdst))
                        if (AssetImporter.GetAtPath(f.Replace('\\', '/')) is TextureImporter ti && ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            }
            File.Copy(src, dst);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            var mi = AssetImporter.GetAtPath(dst) as ModelImporter;
            if (mi != null)
            {
                mi.importCameras = false; mi.importLights = false; mi.importAnimation = false; mi.isReadable = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.SaveAndReimport();
                string tdir = Path.GetDirectoryName(dst) + "/Textures";
                Directory.CreateDirectory(tdir);
                AssetDatabase.Refresh();
                mi.ExtractTextures(tdir);
                AssetDatabase.Refresh();
            }
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(dst);
    }

    public static void Preview()
    {
        Directory.CreateDirectory("Logs/previews");
        string onlyEnv = System.Environment.GetEnvironmentVariable("ONLY");
        var only = string.IsNullOrEmpty(onlyEnv) ? null : new HashSet<string>(onlyEnv.Split(','));
        foreach (var (src, slug) in Candidates)
        {
            if (only != null && !only.Contains(slug)) continue;
            var asset = Import(src, slug);
            if (asset == null) continue;
            var go = Object.Instantiate(asset);
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { Debug.Log($"INCOMING {slug}: no renderers"); Object.DestroyImmediate(go); continue; }
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            int tris = 0; var mats = new HashSet<string>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) for (int k = 0; k < mf.sharedMesh.subMeshCount; k++) tris += (int)mf.sharedMesh.GetIndexCount(k) / 3;
            foreach (var r in rs) foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m.name + (m.mainTexture != null ? "*" : ""));
            Debug.Log($"INCOMING {slug}: size {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} (file units), tris {tris}, parts {rs.Length}, materials {string.Join(", ", mats)}");
            // ONLY=slug1,slug2: every part (name, materials and their pictures, bounds) for fitting a model by hand
            if (only != null)
                foreach (var r in rs)
                {
                    var mf = r.GetComponent<MeshFilter>(); var smr = r as SkinnedMeshRenderer;
                    var mesh = mf != null ? mf.sharedMesh : smr != null ? smr.sharedMesh : null;
                    var ms = new List<string>();
                    foreach (var m in r.sharedMaterials) ms.Add(m == null ? "-" : m.name + (m.mainTexture != null ? "[" + m.mainTexture.name + "]" : "")
                        + (m.HasProperty("_BaseColor") ? " #" + ColorUtility.ToHtmlStringRGBA(m.GetColor("_BaseColor")) : m.HasProperty("_Color") ? " #" + ColorUtility.ToHtmlStringRGBA(m.color) : ""));
                    var rb = r.bounds;
                    Debug.Log($"PART {slug} {r.name} tris {TriCount(mesh)} [{string.Join(" | ", ms)}] min ({rb.min.x:0.00},{rb.min.y:0.00},{rb.min.z:0.00}) max ({rb.max.x:0.00},{rb.max.y:0.00},{rb.max.z:0.00})");
                }
            Render(go, b, $"Logs/previews/{slug}.png");
            Object.DestroyImmediate(go);
        }
        Debug.Log("INCOMING preview done");
    }

    /// <summary>Every mesh of the model brought down so the whole vehicle (its dropped parts aside) fits sp.maxTris.</summary>
    static void Reduce(GameObject model, Spec sp) => ReduceTo(model, sp.slug, sp.maxTris, sp.dropParts);

    /// <summary>Every mesh of a model (its dropped parts aside) brought down to fit maxTris (MeshReduce); the new meshes
    /// saved under the model's folder. Also for the city kit (CityKit).</summary>
    public static void ReduceTo(GameObject model, string slug, int maxTris, string[] dropParts = null)
    {
        dropParts = dropParts ?? new string[0];
        int total = 0;
        var filters = new List<MeshFilter>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || System.Array.IndexOf(dropParts, mf.name) >= 0) continue;
            filters.Add(mf); total += TriCount(mf.sharedMesh);
        }
        if (total <= maxTris) return;
        float keep = maxTris / (float)total;
        string dir = $"{Dir}/{slug}/Reduced";
        Directory.CreateDirectory(dir);
        var done = new Dictionary<Mesh, Mesh>();
        int after = 0;
        foreach (var mf in filters)
        {
            if (!done.TryGetValue(mf.sharedMesh, out var r))
            {
                r = MeshReduce.Reduce(mf.sharedMesh, keep);
                if (r != mf.sharedMesh)
                {
                    string safe = System.Text.RegularExpressions.Regex.Replace(r.name, "[^A-Za-z0-9_.-]", "_");
                    string file = $"{dir}/{done.Count:000}_{safe}.asset";
                    AssetDatabase.CreateAsset(r, file);
                }
                done[mf.sharedMesh] = r;
            }
            mf.sharedMesh = r; after += TriCount(r);
        }
        Debug.Log($"INCOMING {slug}: {total} triangles brought down to {after} (budget {maxTris})");
    }

    /// <summary>Every material of a model as a mobile URP Lit copy (pictures kept, a black base colour under a picture
    /// made white), saved under the model's folder. For the city kit (CityKit).</summary>
    public static void MobileMaterials(GameObject model, string slug)
    {
        var made = new Dictionary<string, Material>();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int k = 0; k < mats.Length; k++) if (mats[k] != null) mats[k] = Mobile(mats[k], made, slug);
            r.sharedMaterials = mats;
        }
    }

    static int TriCount(Mesh m) { if (m == null) return 0; long n = 0; for (int k = 0; k < m.subMeshCount; k++) n += m.GetIndexCount(k); return (int)(n / 3); }

    // ------------------------------------------------------------------ traffic prefabs

    class Spec
    {
        public string slug, type; public float length, yaw; public bool recalcNormals, msrtc, mirror; public System.Func<string, string, Color?> colour; public string[] drop = new string[0];
        public System.Func<string, string, bool> glass;     // part name, material name -> window glass (see-through: the people inside show)
        public bool autoGlass;                              // dark material slots high on the cab, window-sized -> glass
        public bool saloon;                                 // a bus: give it a cabin (floor, ceiling, walls below the windows, seat backs)
        public string[] dropParts = new string[0];          // parts (by name) left out of the traffic prefab (heavy seats behind tinted glass)
        public string albedo, normal;                       // the model's own pictures (in its Textures folder) when its materials do not link them
        public int maxTris;                                 // a triangle budget for the whole vehicle (MeshReduce), 0 = as it is
    }

    static readonly Color Rubber = new Color(0.06f, 0.06f, 0.07f), Glass = new Color(0.12f, 0.16f, 0.2f), Steel = new Color(0.62f, 0.64f, 0.66f), Lamp = new Color(1f, 0.95f, 0.8f);

    static Spec[] Specs => new[]
    {
        // part name, material name -> colour (null keeps the model's own material)
        // the auto-rickshaw with its own photographed textures (CGTrader, Royalty Free)
        new Spec { slug = "auto_green", type = "auto", length = 2.9f, albedo = "Rickshaw_rickshaw_AlbedoTransparency", normal = "Rickshaw_rickshaw_Normal" },
        // Indian traffic from models made for still pictures, brought down to a phone's budget (MeshReduce); no badges
        new Spec { slug = "tata1615", type = "truck", length = 9.4f, maxTris = 42000, dropParts = new[] { "logo" },
                   glass = (part, mat) => part == "Plane.005", colour = (part, mat) =>
                       mat == "Material.067" ? Steel : mat == "Material.021" ? new Color(0.55f, 0.36f, 0.2f) : mat == "Material.071" || mat == "Material.077" || mat == "Material.068" || mat == "Material.065" ? Rubber : (Color?)null },
        new Spec { slug = "maruti800", type = "car", length = 3.34f, maxTris = 20000, dropParts = new[] { "Plane.002", "logo3_front" },
                   glass = (part, mat) => mat == "glass", colour = (part, mat) =>
                       mat == "aiCarPaint1" ? new Color(0.93f, 0.93f, 0.92f) : mat == "phongE3" ? Rubber : mat == "phongE2" ? new Color(0.16f, 0.16f, 0.17f)
                       : mat.StartsWith("phong3") ? Steel : mat == "lambert1" ? new Color(0.92f, 0.92f, 0.9f) : mat.StartsWith("indicator") ? new Color(1f, 0.55f, 0.1f)
                       : mat == "reflective_lights" ? Lamp : mat == "Material.003" ? new Color(0.25f, 0.24f, 0.23f) : (Color?)null },
        new Spec { slug = "rickshaw", type = "auto", length = 2.75f, yaw = 180f, recalcNormals = true, glass = (part, mat) => part.StartsWith("FrontGlass") && part != "FrontGlassrubber", colour = (part, mat) =>
            part.StartsWith("MainBody") ? new Color(0.12f, 0.42f, 0.2f) : part == "Roof" ? new Color(0.05f, 0.05f, 0.05f)
            : part.StartsWith("FrontGlass") && part != "FrontGlassrubber" ? Glass : part.Contains("ight") ? Lamp : part == "noplate" ? new Color(0.95f, 0.8f, 0.1f)
            : part == "Mirrors" ? Steel : part.StartsWith("Cube") ? new Color(0.18f, 0.16f, 0.15f) : Rubber },
        new Spec { slug = "sportbike", type = "bike", length = 2.1f, drop = new[] { "shadow" }, glass = (part, mat) => mat.Contains("glass") },
        new Spec { slug = "construction5", type = "truck", length = 8.2f, autoGlass = true },
        new Spec { slug = "truck36", type = "truck", length = 9.0f, colour = (part, mat) =>
            mat.Contains("tyre") ? Rubber : mat.Contains("rim") || mat.Contains("Cylinder") || mat.Contains("Sphere") ? Steel
            : mat.Contains("dash") || mat.Contains("seat") || mat.Contains("steering") || mat.Contains("battery") ? new Color(0.15f, 0.15f, 0.16f)
            : mat.Contains("engine") ? new Color(0.75f, 0.2f, 0.12f) : new Color(0.86f, 0.87f, 0.88f) },
        // MSRTC "Lalpari" livery painted in height bands; mirrored so the doors are on the left (India drives on the left)
        new Spec { slug = "leyland1", type = "bus", length = 11.0f, msrtc = true, mirror = true, saloon = true, glass = (part, mat) => part.StartsWith("Plane"),
                   dropParts = new[] { "Text" } },                                                    // the maker's wordmark on the front
        // private and luxury coaches in traffic (CGTrader, Royalty Free): plain operator-neutral liveries, no names or badges;
        // the 37k-triangle seat block is left out (people sit behind tinted glass: Occupants' coach layout)
        new Spec { slug = "ecoline", type = "bus", length = 12.2f, maxTris = 36000, dropParts = new[] { "kursi", "wc", "plat" }, glass = (part, mat) => mat == "kaca", colour = (part, mat) =>
            mat == "bodi3" || mat == "bodi" ? new Color(0.94f, 0.94f, 0.95f) : mat == "putih" ? Steel : mat == "inter" ? new Color(0.32f, 0.27f, 0.24f)
            : mat.StartsWith("LAMPU") ? Lamp : mat == "hitam_abu" && part == "ban" ? Rubber : Rubber },
        new Spec { slug = "jetbus", type = "bus", length = 13.2f, maxTris = 60000, dropParts = new[] { "kursi" }, glass = (part, mat) => mat == "kaca", colour = (part, mat) =>
            mat == "BODI" ? new Color(0.42f, 0.05f, 0.09f) : mat == "LIS" ? new Color(0.78f, 0.62f, 0.26f) : mat == "PELEK1" ? Steel
            : mat == "inter" || mat == "PASS" ? new Color(0.3f, 0.26f, 0.24f) : mat == "LAMPU" ? Lamp : Rubber },
    };

    public static void MakeTraffic()
    {
        Directory.CreateDirectory("Logs/previews");
        var made = new Dictionary<string, Material>();
        foreach (var sp in Specs)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Imported(sp.slug));
            if (asset == null) { Debug.LogWarning("INCOMING not imported: " + sp.slug); continue; }
            var mi = AssetImporter.GetAtPath(Imported(sp.slug)) as ModelImporter;
            if (mi != null)
            {
                var so = new SerializedObject(mi);
                var g = so.FindProperty("m_GenerateMeshLods");
                bool dirty = false;
                if (g != null && !g.boolValue) { g.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); dirty = true; }
                // the auto's file has its normals pointing inwards: let Unity work them out from the faces
                if (sp.recalcNormals && mi.importNormals != ModelImporterNormals.Calculate) { mi.importNormals = ModelImporterNormals.Calculate; mi.normalSmoothingAngle = 50f; dirty = true; }
                if (dirty) { mi.SaveAndReimport(); asset = AssetDatabase.LoadAssetAtPath<GameObject>(Imported(sp.slug)); }
            }
            var root = new GameObject(sp.slug);
            var model = Object.Instantiate(asset, root.transform);
            model.name = "Model";
            if (sp.maxTris > 0) Reduce(model, sp);
            var glassMat = TrafficFactory.Glass();
            if (sp.msrtc) PaintMsrtc(model, sp.slug, made, sp.glass, glassMat);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                bool drop = System.Array.IndexOf(sp.dropParts, r.name) >= 0;
                foreach (var m in r.sharedMaterials) if (m != null && System.Array.IndexOf(sp.drop, m.name) >= 0) drop = true;
                if (drop) { Object.DestroyImmediate(r.gameObject); continue; }
                if (sp.msrtc) { r.shadowCastingMode = ShadowCastingMode.Off; continue; }   // painted already (PaintMsrtc)
                var mats = r.sharedMaterials;
                var mesh = r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null;
                for (int k = 0; k < mats.Length; k++)
                {
                    string mname = mats[k] != null ? mats[k].name : "";
                    if (glassMat != null && sp.glass != null && sp.glass(r.name, mname.ToLowerInvariant())) { mats[k] = glassMat; continue; }
                    var c = sp.colour?.Invoke(r.name, mname);
                    if (c == null)
                    {
                        if (mats[k] != null) mats[k] = Mobile(mats[k], made, sp.slug);
                        if (mats[k] != null && sp.albedo != null) Textured(mats[k], sp);
                        continue;
                    }
                    string key = $"{sp.slug}_{ColorUtility.ToHtmlStringRGB(c.Value)}";
                    if (!made.TryGetValue(key, out var mat))
                    {
                        Directory.CreateDirectory($"{Dir}/{sp.slug}/Materials");
                        mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key, color = c.Value, enableInstancing = true };
                        mat.SetFloat("_Smoothness", c.Value == Glass ? 0.85f : c.Value == Rubber ? 0.15f : 0.45f);
                        if (c.Value == Lamp) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", Lamp * 0.6f); }
                        AssetDatabase.CreateAsset(mat, $"{Dir}/{sp.slug}/Materials/{key}.mat");
                        made[key] = mat;
                    }
                    mats[k] = mat;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;                 // like the built-in traffic (a blob is cheaper)
            }
            // lie the long side along z, scale to the real length, stand on the ground, centred
            if (sp.mirror) model.transform.localScale = Vector3.Scale(model.transform.localScale, new Vector3(-1f, 1f, 1f));
            var b = Bounds(model);
            if (b.size.x > b.size.z) model.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * model.transform.rotation;
            model.transform.rotation = Quaternion.Euler(0f, sp.yaw, 0f) * model.transform.rotation;
            b = Bounds(model);
            model.transform.localScale *= sp.length / Mathf.Max(0.01f, b.size.z);
            b = Bounds(model);
            model.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Bounds(model);
            var box = root.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
            if (sp.saloon) Saloon(root, b, sp.slug, made);
            if (sp.autoGlass && glassMat != null) CabGlass(root, model, b, sp.slug, glassMat);
            Render(root, b, $"Logs/previews/final_{sp.slug}.png", true);
            Directory.CreateDirectory($"Assets/_Game/Resources/Traffic/{sp.type}");
            PrefabUtility.SaveAsPrefabAsset(root, $"Assets/_Game/Resources/Traffic/{sp.type}/{sp.slug}.prefab");
            Object.DestroyImmediate(root);
            Debug.Log($"INCOMING traffic {sp.type}/{sp.slug}: {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} m");
        }
        AssetDatabase.SaveAssets();
        Debug.Log("INCOMING traffic done");
    }

    // ------------------------------------------------------------------ MSRTC livery

    static readonly Color MsrtcRed = new Color(0.72f, 0.07f, 0.05f), MsrtcYellow = new Color(0.98f, 0.74f, 0.08f), MsrtcCream = new Color(0.93f, 0.90f, 0.82f);

    /// <summary>
    /// Paints a plain bus in the MSRTC Lalpari livery: every painted part is cut by height into bands (red skirt and body, a
    /// yellow waist stripe under the windows, red window pillars, a cream roof); wheels (small, low, thin parts) go black;
    /// the dark parts (glass, rubber) keep their colour.
    /// </summary>
    /// <summary>
    /// The windows of a truck cab modelled as part of one big mesh in a dark (or "glass") material: every triangle of a dark
    /// slot that lies above the cab's window line (58 % of the height) within the cab (the front 40 % of the length) goes into a
    /// new glass submesh; the grille, bumper, tyres and trim in the same material stay as they are.
    /// </summary>
    static void CabGlass(GameObject root, GameObject model, Bounds all, string slug, Material glassMat)
    {
        float yCut = all.min.y + all.size.y * 0.58f, zCab = all.max.z - all.size.z * 0.4f;
        int n = 0;
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var src = mf.sharedMesh; var mats = r.sharedMaterials;
            var toRoot = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
            var v = src.vertices;
            if (v == null || v.Length == 0) continue;
            var glassTris = new List<int>(); var keep = new List<int>[src.subMeshCount];
            bool any = false;
            for (int k = 0; k < src.subMeshCount; k++)
            {
                keep[k] = new List<int>();
                var m = k < mats.Length ? mats[k] : null;
                var c = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                bool dark = m != null && (m.name.ToLowerInvariant().Contains("glass") || c.r * 0.3f + c.g * 0.59f + c.b * 0.11f < 0.15f);   // black and smoked-grey panes
                var t = src.GetTriangles(k);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    bool g = dark;
                    for (int j = 0; j < 3 && g; j++) { var p = toRoot.MultiplyPoint3x4(v[t[i + j]]); g = p.y > yCut && p.z > zCab; }
                    var list = g ? glassTris : keep[k];
                    list.Add(t[i]); list.Add(t[i + 1]); list.Add(t[i + 2]);
                    any |= g;
                }
            }
            if (!any) continue;
            var mesh = Object.Instantiate(src);
            mesh.name = $"{slug}_{r.name}_cabglass";
            mesh.subMeshCount = src.subMeshCount + 1;
            for (int k = 0; k < src.subMeshCount; k++) mesh.SetTriangles(keep[k], k);
            mesh.SetTriangles(glassTris, src.subMeshCount);
            Directory.CreateDirectory($"{Dir}/{slug}/Meshes");
            AssetDatabase.CreateAsset(mesh, $"{Dir}/{slug}/Meshes/{mesh.name.Replace('.', '_')}.asset");
            mf.sharedMesh = mesh;
            var nm = new Material[mesh.subMeshCount];
            for (int k = 0; k < nm.Length; k++) nm[k] = k < mats.Length ? mats[k] : glassMat;
            nm[nm.Length - 1] = glassMat;
            r.sharedMaterials = nm;
            n += glassTris.Count / 3;
            var gb = new Bounds(toRoot.MultiplyPoint3x4(v[glassTris[0]]), Vector3.zero);
            foreach (int gi in glassTris) gb.Encapsulate(toRoot.MultiplyPoint3x4(v[gi]));
            Debug.Log($"INCOMING {slug} {r.name}: glass {glassTris.Count / 3} triangles in {gb.min} .. {gb.max}");
            for (int k = 0; k < src.subMeshCount; k++)
            {
                var kb = new Bounds(); bool first = true;
                var kt = keep[k];
                for (int q = 0; q < kt.Count; q++) { var pp = toRoot.MultiplyPoint3x4(v[kt[q]]); if (pp.z < zCab) continue; if (first) { kb = new Bounds(pp, Vector3.zero); first = false; } else kb.Encapsulate(pp); }
                if (!first) Debug.Log($"INCOMING {slug} {r.name} slot {k} {(k < mats.Length && mats[k] != null ? mats[k].name : "-")}: cab part {kb.min} .. {kb.max}");
            }
        }
        Debug.Log($"INCOMING {slug}: {n} triangles of cab glass");
    }

    /// <summary>
    /// The inside of a bus that was modelled as an outside shell only: a floor, a ceiling, the side walls below the window
    /// line and above it, the back wall, all facing inwards and dark, and rows of 2 + 2 seat backs, so through the glass the
    /// people sit in a bus and not in an empty box (and the far side's windows still show through).
    /// </summary>
    static void Saloon(GameObject root, Bounds b, string slug, Dictionary<string, Material> made)
    {
        float x0 = -1.0f, x1 = 1.16f, floor = 1.05f, sill = 1.78f, head = 2.56f, ceil = 2.72f, z0 = -5.22f, z1 = 4.42f;
        var v = new List<Vector3>(); var t = new List<int>();
        void Q(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 inward)
        {
            int s = v.Count; v.Add(a); v.Add(c); v.Add(d); v.Add(e);
            bool ok = Vector3.Dot(Vector3.Cross(c - a, d - a), inward) > 0f;
            if (ok) t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 }); else t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
        }
        Q(new Vector3(x0, floor, z0), new Vector3(x1, floor, z0), new Vector3(x1, floor, z1), new Vector3(x0, floor, z1), Vector3.up);
        Q(new Vector3(x0, ceil, z0), new Vector3(x1, ceil, z0), new Vector3(x1, ceil, z1), new Vector3(x0, ceil, z1), Vector3.down);
        foreach (var (x, n) in new[] { (x0, Vector3.right), (x1, Vector3.left) })
        {
            Q(new Vector3(x, floor, z0), new Vector3(x, sill, z0), new Vector3(x, sill, z1), new Vector3(x, floor, z1), n);
            Q(new Vector3(x, head, z0), new Vector3(x, ceil, z0), new Vector3(x, ceil, z1), new Vector3(x, head, z1), n);
        }
        Q(new Vector3(x0, floor, z0), new Vector3(x1, floor, z0), new Vector3(x1, ceil, z0), new Vector3(x0, ceil, z0), Vector3.forward);
        Q(new Vector3(x0, floor, z1), new Vector3(x1, floor, z1), new Vector3(x1, sill - 0.1f, z1), new Vector3(x0, sill - 0.1f, z1), Vector3.back);
        var lining = new Mesh { name = slug + "_saloon" };
        lining.SetVertices(v); lining.SetTriangles(t, 0); lining.RecalculateNormals(); lining.RecalculateBounds();
        // seat backs in rows of 2 + 2 (the same rows as Occupants' leyland1 layouts) and the driver's
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var ci = new List<CombineInstance>();
        float mid = (x0 + x1) * 0.5f;
        for (float z = 3.2f; z >= -4.61f; z -= 0.78f)
            foreach (float sx in new[] { -0.695f, 0.695f })
                ci.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(mid + sx, 1.8f, z - 0.27f), Quaternion.identity, new Vector3(0.88f, 0.7f, 0.1f)) });
        ci.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0.72f, 1.75f, 4.3f), Quaternion.identity, new Vector3(0.5f, 0.7f, 0.1f)) });
        var seats = new Mesh { name = slug + "_seats" };
        seats.CombineMeshes(ci.ToArray(), true, true);
        Directory.CreateDirectory($"{Dir}/{slug}/Meshes");
        AssetDatabase.CreateAsset(lining, $"{Dir}/{slug}/Meshes/{slug}_saloon.asset");
        AssetDatabase.CreateAsset(seats, $"{Dir}/{slug}/Meshes/{slug}_seats.asset");
        var go = new GameObject("Saloon");
        go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = lining;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Flat(slug, new Color(0.16f, 0.15f, 0.14f), 0.2f, made); mr.shadowCastingMode = ShadowCastingMode.Off;
        var sg = new GameObject("SeatBacks");
        sg.transform.SetParent(root.transform, false);
        sg.AddComponent<MeshFilter>().sharedMesh = seats;
        var sr = sg.AddComponent<MeshRenderer>(); sr.sharedMaterial = Flat(slug, new Color(0.14f, 0.2f, 0.36f), 0.25f, made); sr.shadowCastingMode = ShadowCastingMode.Off;
    }

    static void PaintMsrtc(GameObject model, string slug, Dictionary<string, Material> made, System.Func<string, string, bool> isGlass = null, Material glassMat = null)
    {
        var all = Bounds(model);
        float y0 = all.min.y, h = all.size.y;
        float[] cuts = { y0 + 0.40f * h, y0 + 0.47f * h, y0 + 0.88f * h };             // waist stripe 40-47 %, roof from 88 %
        var bandColours = new[] { MsrtcRed, MsrtcYellow, MsrtcRed, MsrtcCream };
        var bandMats = new Material[4];
        for (int k = 0; k < 4; k++) bandMats[k] = Flat(slug, bandColours[k], 0.55f, made);
        var rubber = Flat(slug, Rubber, 0.15f, made);
        Directory.CreateDirectory($"{Dir}/{slug}/Meshes");
        int n = 0;
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            // the window panes: tinted see-through glass, not painted
            if (isGlass != null && glassMat != null && isGlass(r.name, r.sharedMaterials.Length > 0 && r.sharedMaterials[0] != null ? r.sharedMaterials[0].name.ToLowerInvariant() : ""))
            {
                var gm = new Material[Mathf.Max(1, mf.sharedMesh.subMeshCount)];
                for (int k = 0; k < gm.Length; k++) gm[k] = glassMat;
                r.sharedMaterials = gm;
                continue;
            }
            bool dark = r.sharedMaterials.Length > 0 && r.sharedMaterials[0] != null && r.sharedMaterials[0].name.StartsWith("Black");
            if (dark) { r.sharedMaterials = new[] { rubber }; continue; }
            var rb = r.bounds;
            // wheels (single or twin): low, small footprint (a tyre is about a metre across, a twin pair a little wider)
            bool wheel = rb.max.y < y0 + 0.40f * h && rb.size.y < 0.42f * h && Mathf.Max(rb.size.x, rb.size.z) < 1.6f;
            if (wheel) { r.sharedMaterials = new[] { rubber }; continue; }
            var banded = Banded(mf.sharedMesh, r.transform.localToWorldMatrix, cuts);
            banded.name = $"{slug}_{r.name}_{n++}";
            AssetDatabase.CreateAsset(banded, $"{Dir}/{slug}/Meshes/{banded.name.Replace('.', '_')}.asset");
            mf.sharedMesh = banded;
            r.sharedMaterials = bandMats;
        }
    }

    static Material Flat(string slug, Color c, float smooth, Dictionary<string, Material> made)
    {
        string key = $"{slug}_{ColorUtility.ToHtmlStringRGB(c)}";
        if (made.TryGetValue(key, out var m)) return m;
        Directory.CreateDirectory($"{Dir}/{slug}/Materials");
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key, color = c, enableInstancing = true };
        m.SetFloat("_Smoothness", smooth);
        AssetDatabase.CreateAsset(m, $"{Dir}/{slug}/Materials/{key}.mat");
        made[key] = m;
        return m;
    }

    struct Vtx { public Vector3 p, n; public Vector2 uv; public float h; }

    /// <summary>The mesh cut along horizontal planes (world heights): one submesh per band, triangles clipped exactly at the cuts.</summary>
    static Mesh Banded(Mesh src, Matrix4x4 toWorld, float[] cuts)
    {
        var sv = src.vertices; var sn = src.normals; var suv = src.uv;
        bool hasN = sn != null && sn.Length == sv.Length, hasUV = suv != null && suv.Length == sv.Length;
        int bands = cuts.Length + 1;
        var v = new List<Vector3>(); var nn = new List<Vector3>(); var uv = new List<Vector2>();
        var subs = new List<int>[bands];
        for (int b = 0; b < bands; b++) subs[b] = new List<int>();
        Vtx Make(int i) => new Vtx { p = sv[i], n = hasN ? sn[i] : Vector3.up, uv = hasUV ? suv[i] : Vector2.zero, h = toWorld.MultiplyPoint3x4(sv[i]).y };
        Vtx Lerp(Vtx a, Vtx c, float t) => new Vtx { p = Vector3.Lerp(a.p, c.p, t), n = Vector3.Lerp(a.n, c.n, t).normalized, uv = Vector2.Lerp(a.uv, c.uv, t), h = Mathf.Lerp(a.h, c.h, t) };
        List<Vtx> Clip(List<Vtx> poly, float level, bool keepAbove)
        {
            var o = new List<Vtx>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var c = poly[(i + 1) % poly.Count];
                bool ina = keepAbove ? a.h >= level : a.h <= level, inc = keepAbove ? c.h >= level : c.h <= level;
                if (ina) o.Add(a);
                if (ina != inc) o.Add(Lerp(a, c, (level - a.h) / (c.h - a.h)));
            }
            return o;
        }
        for (int k = 0; k < src.subMeshCount; k++)
        {
            var t = src.GetTriangles(k);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var tri = new List<Vtx> { Make(t[i]), Make(t[i + 1]), Make(t[i + 2]) };
                for (int b = 0; b < bands; b++)
                {
                    var poly = tri;
                    if (b > 0) poly = Clip(poly, cuts[b - 1], true);
                    if (poly.Count >= 3 && b < bands - 1) poly = Clip(poly, cuts[b], false);
                    if (poly.Count < 3) continue;
                    int start = v.Count;
                    foreach (var q in poly) { v.Add(q.p); nn.Add(q.n); uv.Add(q.uv); }
                    for (int f = 1; f + 1 < poly.Count; f++) { subs[b].Add(start); subs[b].Add(start + f); subs[b].Add(start + f + 1); }
                }
            }
        }
        var m = new Mesh();
        if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(v); m.SetNormals(nn); m.SetUVs(0, uv);
        m.subMeshCount = bands;
        for (int b = 0; b < bands; b++) m.SetTriangles(subs[b], b);
        m.RecalculateBounds();
        return m;
    }

    /// <summary>A copy of the mesh turned right side out: every triangle's winding reversed and the normals negated.</summary>
    public static Mesh Flipped(Mesh src)
    {
        var m = Object.Instantiate(src);
        m.name = src.name + "_flipped";
        for (int k = 0; k < m.subMeshCount; k++)
        {
            var t = m.GetTriangles(k);
            for (int i = 0; i < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            m.SetTriangles(t, k);
        }
        var n = m.normals;
        for (int i = 0; i < n.Length; i++) n[i] = -n[i];
        m.normals = n;
        return m;
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    /// <summary>The model's own material on URP Lit (it may have come in with another shader), instanced, saved as an asset.</summary>
    /// <summary>The model's own albedo (and normal map) on its material, white base colour so the picture shows as it is.</summary>
    static void Textured(Material m, Spec sp)
    {
        string tdir = $"{Dir}/{sp.slug}/Textures/";
        Texture2D Find(string name)
        {
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".tga" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(tdir + name + ext);
                if (t != null) return t;
            }
            return null;
        }
        var albedo = Find(sp.albedo);
        if (albedo == null) { Debug.LogWarning($"INCOMING {sp.slug}: no {sp.albedo} in {tdir}"); return; }
        m.SetTexture("_BaseMap", albedo); m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
        if (!string.IsNullOrEmpty(sp.normal))
        {
            string np = AssetDatabase.GetAssetPath(Find(sp.normal));
            var ti = AssetImporter.GetAtPath(np) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            var n = AssetDatabase.LoadAssetAtPath<Texture2D>(np);
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
        }
        m.SetFloat("_Smoothness", 0.45f);
        EditorUtility.SetDirty(m);
    }

    static Material Mobile(Material src, Dictionary<string, Material> made, string slug)
    {
        string key = slug + "_" + src.name;
        if (made.TryGetValue(key, out var m)) return m;
        m = new Material(src) { enableInstancing = true };
        if (m.shader == null || !m.shader.name.StartsWith("Universal Render Pipeline")) m.shader = Shader.Find("Universal Render Pipeline/Lit");
        // a material the model file does not link to its pictures: the picture named after it in the model's Textures
        // folder (lambert2SG -> lambert2SG_Base_Color.png, lambert2SG_Normal_OpenGL.png)
        if (m.mainTexture == null)
        {
            string tdir = $"{Dir}/{slug}/Textures", mn = src.name.ToLowerInvariant().Replace(" (instance)", "");
            if (Directory.Exists(tdir) && mn.Length >= 3)
                foreach (var f in Directory.GetFiles(tdir))
                {
                    string fn = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (f.EndsWith(".meta") || !fn.StartsWith(mn)) continue;
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(f.Replace('\\', '/'));
                    if (tex == null) continue;
                    if (fn.Contains("normal"))
                    {
                        var ti = AssetImporter.GetAtPath(f) as TextureImporter;
                        if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); tex = AssetDatabase.LoadAssetAtPath<Texture2D>(f); }
                        m.SetTexture("_BumpMap", tex); m.EnableKeyword("_NORMALMAP");
                    }
                    else if (fn.Contains("color") || fn.Contains("albedo") || fn.Contains("diff") || fn == mn)
                    { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; m.SetColor("_BaseColor", Color.white); }
                }
        }
        // a picture under a black base colour (some exporters write the colour as 0 when a texture drives it) shows black
        if (m.mainTexture != null && m.HasProperty("_BaseColor"))
        {
            var bc = m.GetColor("_BaseColor");
            if (bc.r + bc.g + bc.b < 0.15f) m.SetColor("_BaseColor", new Color(1f, 1f, 1f, bc.a));
        }
        Directory.CreateDirectory($"{Dir}/{slug}/Materials");
        AssetDatabase.CreateAsset(m, $"{Dir}/{slug}/Materials/{Path.GetFileName(key).Replace('/', '_').Replace('.', '_')}.mat");
        made[key] = m;
        return m;
    }

    static void Render(GameObject go, Bounds b, string file, bool side) { Render(go, b, file, side ? new Vector3(1f, 0.25f, 0.15f) : new Vector3(-1f, 0.55f, -1.2f)); }

    static void Render(GameObject go, Bounds b, string file) { Render(go, b, file, new Vector3(-1f, 0.55f, -1.2f)); }

    public static void RenderView(GameObject go, Bounds b, string file, Vector3 view) => Render(go, b, file, view);

    static void Render(GameObject go, Bounds b, string file, Vector3 view)
    {
        const int layer = 31, W = 768, H = 432;
        foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.layer = layer;
        var cam = new GameObject("PreviewCam").AddComponent<Camera>();
        cam.cullingMask = 1 << layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
        float r = b.extents.magnitude;
        cam.fieldOfView = 35f; cam.nearClipPlane = r * 0.01f; cam.farClipPlane = r * 20f;
        var dir = view.normalized;
        cam.transform.position = b.center + dir * r * 3.3f;
        cam.transform.LookAt(b.center);
        var light = new GameObject("PreviewSun").AddComponent<Light>();
        light.type = LightType.Directional; light.cullingMask = 1 << layer; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.6f);
        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        Object.DestroyImmediate(tex); rt.Release();
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(light.gameObject);
    }
}

