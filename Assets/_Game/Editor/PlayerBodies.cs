using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Bodies for the player's own bus made from downloaded models (IncomingModels imports them):
/// Resources/PlayerBodies/&lt;slug&gt;.prefab with
///   Body      the model's parts merged by material (one renderer each): Paint (white, tinted to the service's livery at run
///             time by BusSkin), Trim, Dark, Interior, Glass (the game's see-through vehicle glass), Lamps
///   Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR   the tyres and rims split by corner, each with its pivot on its axle, so
///             BusSkin can hang them under the bus's own wheel transforms (they spin and steer with the physics wheels)
/// Placed in the bus's frame: nose along +z, ground at y 0, axles as near the game bus's (front 3.3, rear -3.0) as a
/// shift along z allows. No branding: the model's own number plate is dropped.
/// Run: Unity -batchmode -quit -projectPath . -executeMethod PlayerBodies.Make
/// </summary>
public static class PlayerBodies
{
    class Spec
    {
        public string slug;
        public string[] paint, trim, dark, interior, glass, lamps, wheels, drop;
        // models whose material names say nothing: part-name prefixes (lower case) -> a kind ("Body" = by the material's
        // colour: Paint, Accent or Dark; "drop" = left out; "Wheel" = a tyre with its rim, one corner per part)
        public (string prefix, string kind)[] parts;
        // a model with its own proportions brought to a real bus's: the body scaled across, up and along separately to this
        // width, roof height and wheelbase (metres); the wheels scaled evenly to wheelRadius, so they stay round
        public Vector3 fit;
        public float wheelRadius = 0.5f;
        public string[] bodyParts = new string[0];          // the parts that measure the body's width and roof
        public float reduceTo;                               // a triangle budget for the whole body (MeshReduce), 0 = as it is
        // a prefab already made for the game (a traffic model in MSRTC paint) instead of the raw model: its materials sorted
        // by colour (red Paint, yellow Stripe, cream Roof, dark, glass, the saloon Interior), its tyres found by where they
        // are (low, about a metre across), stretched along to the game's wheelbase
        public string source;
        public bool stretchWheelbase;
    }

    static readonly Spec[] Specs =
    {
        // Ecoline coach (Indonesian part names): bodi/bodi3 body, putih white trim and chrome, hitam/hitam_abu black,
        // inter interior, kaca glass, LAMPU lamps; ban tyres, pelek rims
        new Spec
        {
            slug = "ecoline",
            paint = new[] { "bodi3", "bodi" }, trim = new[] { "putih" }, dark = new[] { "hitam", "hitam_abu" },
            interior = new[] { "inter" }, glass = new[] { "kaca" }, lamps = new[] { "LAMPU ECOLINE" },
            wheels = new[] { "ban", "pelek" }, drop = new[] { "plat" },
        },
        // (the UTC 1512C Tata model was tried for the Lalpari and left out: it has no lower side panels - the bus could be
        // seen through over the wheels; its part rules are kept in the history of this file)
        // the Ashok Leyland ordinary in MSRTC paint (the traffic model, IncomingModels.MakeTraffic): the Lalpari
        new Spec
        {
            slug = "leyland1", source = "Assets/_Game/Resources/Traffic/bus/leyland1.prefab", stretchWheelbase = true,
            paint = new string[0], trim = new string[0], dark = new string[0], interior = new string[0], glass = new string[0], lamps = new string[0],
            // the model's own steering wheel, column and instrument box (painted body red, right in the driver's eye; the
            // game draws its own), the wordmark on the front (no branding)
            // and its front mirror on the driver's side (a round head and its box hung in front of the windscreen, painted body
            // red right in the middle of the driver's view; the bus keeps its own black mirrors and the HUD's mirror views)
            wheels = new string[0], drop = new[] { "Torus", "Cylinder.012", "Cylinder.002", "Cube.070", "Text", "Sphere", "Cube.140", "Cube.137" },
        },
    };

    const float FrontAxle = 3.3f, RearAxle = -3.0f;

    /// <summary>The traffic prefabs (IncomingModels.MakeTraffic) and the player bodies, in one editor start.</summary>
    public static void MakeAll()
    {
        IncomingModels.MakeTraffic();
        Make();
    }

    public static void Make()
    {
        foreach (var sp in Specs) Build(sp);
        AssetDatabase.SaveAssets();
        Debug.Log("PLAYERBODY done");
    }

    static void Build(Spec sp)
    {
        string path = sp.source ?? IncomingModels.Imported(sp.slug);
        var mi = sp.source == null ? AssetImporter.GetAtPath(path) as ModelImporter : null;
        if (sp.source == null && mi == null) { Debug.LogError("PLAYERBODY not imported: " + sp.slug); return; }
        if (mi != null && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) { Debug.LogError("PLAYERBODY no source: " + path); return; }
        var model = Object.Instantiate(asset);
        model.transform.position = Vector3.zero; model.transform.rotation = Quaternion.identity;
        // a prefab made for the game: its own colliders and scripts are not part of a body
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        if (sp.source != null)
        {
            // its tyres by shape, whatever their paint (the traffic model's banding painted the front ones red): low, about a
            // metre tall, as long as tall (round seen from the side), narrow across
            var allB = Bounds(model);
            var wl = new List<string>();
            int wi = 0;
            // (a whole rear axle - both twin sets and the shaft - can be one part: wide but still round from the side)
            var tyreBounds = new List<Bounds>();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var rb = r.bounds;
                bool round = rb.size.y > 0.6f && rb.size.y < 1.3f && Mathf.Abs(rb.size.z - rb.size.y) < 0.25f * rb.size.y && rb.size.x < 2.7f;
                if (round && rb.min.y < allB.min.y + 0.1f) { r.name = "TyrePart" + (wi++); wl.Add(r.name); tyreBounds.Add(rb); }
            }
            // hub caps and rims: parts sitting within a tyre turn with it
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.StartsWith("TyrePart")) continue;
                var rb = r.bounds;
                foreach (var tb in tyreBounds)
                {
                    var grown = tb; grown.Expand(0.12f);
                    if (grown.Contains(rb.min) && grown.Contains(rb.max)) { r.name = "TyrePart" + (wi++); wl.Add(r.name); break; }
                }
            }
            sp.wheels = wl.ToArray();
            Debug.Log($"PLAYERBODY {sp.slug}: {wl.Count} tyre parts found");
        }

        // where the wheels are (tyre parts) -> the shift along z that puts the axles nearest the game bus's
        var wheelBounds = new Bounds(); bool any = false;
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            if (System.Array.IndexOf(sp.wheels, r.name) >= 0) { if (!any) { wheelBounds = r.bounds; any = true; } else wheelBounds.Encapsulate(r.bounds); }
        float radius = 0.5f, frontZ = 3.3f, rearZ = -3f;
        if (any)
        {
            radius = wheelBounds.size.y * 0.5f;
            frontZ = wheelBounds.max.z - radius; rearZ = wheelBounds.min.z + radius;
        }
        float shift = ((FrontAxle + RearAxle) - (frontZ + rearZ)) * 0.5f;
        var all = Bounds(model);
        var place = Matrix4x4.Translate(new Vector3(-all.center.x, -all.min.y, shift));
        float wheelScale = 1f;
        if (sp.stretchWheelbase && any && frontZ - rearZ < 3f)
            Debug.LogError($"PLAYERBODY {sp.slug}: axles {frontZ:0.00}/{rearZ:0.00} - the tyres were not all found, not stretched");
        if (sp.stretchWheelbase && any && frontZ - rearZ >= 3f)
        {
            // lengthened (only along) so its axles sit on the game's: the wheels keep their own size and shape
            float sz = (FrontAxle - RearAxle) / Mathf.Max(0.5f, frontZ - rearZ);
            place = Matrix4x4.Translate(new Vector3(0f, 0f, (FrontAxle + RearAxle) * 0.5f)) * Matrix4x4.Scale(new Vector3(1f, 1f, sz))
                  * Matrix4x4.Translate(new Vector3(-all.center.x, -wheelBounds.min.y, -(frontZ + rearZ) * 0.5f));
            wheelScale = 1.0001f;                                   // (the wheels placed by their own matrix: not stretched)
            Debug.Log($"PLAYERBODY {sp.slug}: wheelbase {frontZ - rearZ:0.00} stretched x{sz:0.000} to {FrontAxle - RearAxle:0.00}; length {all.size.z * sz:0.00}");
        }
        else if (sp.fit != Vector3.zero && any)
        {
            // the body's own width and roof from its main panels; the ground under the tyres
            var bb = new Bounds(); bool bAny = false;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                if (System.Array.IndexOf(sp.bodyParts, r.name) >= 0) { if (!bAny) { bb = r.bounds; bAny = true; } else bb.Encapsulate(r.bounds); }
            if (!bAny) bb = all;
            float ground = wheelBounds.min.y;
            var scale = new Vector3(sp.fit.x / bb.size.x, sp.fit.y / (bb.max.y - ground), sp.fit.z / Mathf.Max(0.5f, frontZ - rearZ));
            place = Matrix4x4.Translate(new Vector3(0f, 0f, (FrontAxle + RearAxle) * 0.5f)) * Matrix4x4.Scale(scale)
                  * Matrix4x4.Translate(new Vector3(-bb.center.x, -ground, -(frontZ + rearZ) * 0.5f));
            wheelScale = sp.wheelRadius / Mathf.Max(0.05f, radius);
            Debug.Log($"PLAYERBODY {sp.slug}: fitted, scale {scale.x:0.000} x {scale.y:0.000} x {scale.z:0.000}, wheels x{wheelScale:0.000}; body {bb.size} -> "
                      + $"{sp.fit.x:0.00} wide, roof {sp.fit.y:0.00}, wheelbase {sp.fit.z:0.00}; length {(all.size.z * scale.z):0.00}");
            radius = sp.wheelRadius;
        }
        // where a part ends up (for the driver's eye and the seats): the model's steering wheel and floor, logged
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            string ln = r.name.ToLowerInvariant();
            if (ln.StartsWith("steering") || ln.StartsWith("floor") || ln.StartsWith("seat") || ln.StartsWith("bonet") || ln.StartsWith("plane.007"))
                Debug.Log($"PLAYERBODY {sp.slug} part {r.name}: centre {place.MultiplyPoint3x4(r.bounds.center)}, min {place.MultiplyPoint3x4(r.bounds.min)}, max {place.MultiplyPoint3x4(r.bounds.max)}");
        }
        Debug.Log($"PLAYERBODY {sp.slug}: size {all.size}, axles {frontZ:0.00}/{rearZ:0.00} (wheelbase {frontZ - rearZ:0.00}, game {FrontAxle - RearAxle:0.00}), z shift {shift:0.00}, wheel radius {radius:0.00}");

        string dir = "Assets/_Game/Models/PlayerBodies/" + sp.slug;
        Directory.CreateDirectory(dir);
        var mats = Materials(sp, dir);
        var groups = new Dictionary<string, List<CombineInstance>>();
        var wheelTris = new Dictionary<string, (List<Vector3> v, List<Vector3> n, List<Vector2> uv, Dictionary<Material, List<int>> t)>();
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            if (System.Array.IndexOf(sp.drop, r.name) >= 0) continue;
            string pk = PartKind(sp, r.name);
            if (pk == "drop") continue;
            var m = place * r.transform.localToWorldMatrix;
            var mesh = mf.sharedMesh;
            bool wheel = System.Array.IndexOf(sp.wheels, r.name) >= 0;
            if (wheel && wheelScale != 1f)
            {
                // a tyre scaled evenly about its own centre, the centre where the fitted body puts its axle, on the ground
                var c = r.bounds.center; var c2 = place.MultiplyPoint3x4(c); c2.y = sp.stretchWheelbase ? radius : sp.wheelRadius;
                m = Matrix4x4.Translate(c2) * Matrix4x4.Scale(Vector3.one * wheelScale) * Matrix4x4.Translate(-c) * r.transform.localToWorldMatrix;
            }
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                var src = k < r.sharedMaterials.Length ? r.sharedMaterials[k] : null;
                string key = pk == "Body" ? ColourKind(src) : sp.source != null ? SourceKind(src) : pk ?? Kind(sp, src != null ? src.name : "");
                // a fitted model's panels: nothing outside the body's width or under its floor (stray vertices, a panel
                // left hanging) - such triangles are left out
                if (pk == "Body" && sp.fit != Vector3.zero)
                {
                    var clipped = Clip(mesh, k, m, sp.fit.x * 0.5f + 0.06f, 0.25f);
                    if (clipped == null) continue;
                    if (!groups.TryGetValue(key, out var cl)) groups[key] = cl = new List<CombineInstance>();
                    cl.Add(new CombineInstance { mesh = clipped, subMeshIndex = 0, transform = Matrix4x4.identity });
                    continue;
                }
                if (wheel) { SplitWheel(mesh, k, m, src != null && src.name.ToLowerInvariant().Contains("putih") ? "Trim" : "Dark", wheelTris); continue; }
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = k, transform = m });
            }
        }
        Object.DestroyImmediate(model);

        var root = new GameObject(sp.slug);
        var bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(root.transform, false);
        int tris = 0;
        var combined = new Dictionary<string, Mesh>();
        int before = 0;
        foreach (var kv in groups)
        {
            var mesh = new Mesh { name = sp.slug + "_" + kv.Key, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(kv.Value.ToArray(), true, true);
            mesh.RecalculateBounds();
            combined[kv.Key] = mesh; before += (int)(mesh.GetIndexCount(0) / 3);
        }
        // the lamps in the back half are the tail and brake lamps: their own red part ("TailLight", lit by BusLights at
        // night and on the brakes), the front ones stay the white head and marker lamps
        if (!combined.ContainsKey("TailLight") && combined.TryGetValue("Lamps", out var lampMesh))
        {
            // (only the lamps on the back face: the last 70 cm of the body)
            float rearFace = float.MaxValue;
            foreach (var mm in combined.Values) rearFace = Mathf.Min(rearFace, mm.bounds.min.z);
            var (front, back) = SplitByZ(lampMesh, rearFace + 0.7f);
            if (back != null)
            {
                combined["Lamps"] = front; front.name = sp.slug + "_Lamps";
                combined["TailLight"] = back; back.name = sp.slug + "_TailLight";
                groups["TailLight"] = new List<CombineInstance>();
            }
        }
        // a heavy model brought down to the phone's budget (the glass and lamps are small: the panels, seats and interior give)
        if (sp.reduceTo > 0f && before > sp.reduceTo)
        {
            float keep = sp.reduceTo / before;
            foreach (var key in new List<string>(combined.Keys))
            {
                if (key == "Glass" || key == "Lamps") continue;
                var r = MeshReduce.Reduce(combined[key], keep);
                if (r != combined[key]) { r.name = combined[key].name; combined[key] = r; }
            }
        }
        foreach (var kv in groups)
        {
            var mesh = combined[kv.Key];
            tris += (int)(mesh.GetIndexCount(0) / 3);
            AssetDatabase.CreateAsset(mesh, $"{dir}/{mesh.name}.asset");
            var part = new GameObject(kv.Key);
            part.transform.SetParent(bodyGo.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = part.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats[kv.Key];
            mr.shadowCastingMode = kv.Key == "Glass" || kv.Key == "Interior" ? ShadowCastingMode.Off : ShadowCastingMode.On;
        }
        foreach (var kv in wheelTris)
        {
            var (v, n, uv, t) = kv.Value;
            if (v.Count == 0) continue;
            // the corner's tyres' middle (their bounds, not the average of their vertices: a twin set's detailed inner
            // tyre had pulled the pivot inwards)
            var wb = new Bounds(v[0], Vector3.zero); foreach (var p in v) wb.Encapsulate(p);
            var centre = wb.center;
            // the pivot on the axle: the corner's tyres' centre along x/z, the wheel radius above the ground
            var pivot = new Vector3(centre.x, radius, centre.z);
            for (int i = 0; i < v.Count; i++) v[i] -= pivot;
            var mesh = new Mesh { name = $"{sp.slug}_{kv.Key}", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            var subMats = new List<Material>();
            mesh.subMeshCount = t.Count;
            int sub = 0;
            foreach (var mt in t) { mesh.SetTriangles(mt.Value, sub++); subMats.Add(mt.Key); }
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{dir}/{mesh.name}.asset");
            var w = new GameObject(kv.Key);
            w.transform.SetParent(root.transform, false);
            w.transform.localPosition = pivot;
            w.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = w.AddComponent<MeshRenderer>();
            mr.sharedMaterials = subMats.ToArray();
            Debug.Log($"PLAYERBODY {sp.slug} {kv.Key}: pivot {pivot}, {v.Count} vertices");
        }
        Directory.CreateDirectory("Assets/_Game/Resources/PlayerBodies");
        PrefabUtility.SaveAsPrefabAsset(root, $"Assets/_Game/Resources/PlayerBodies/{sp.slug}.prefab");
        Object.DestroyImmediate(root);
        Debug.Log($"PLAYERBODY {sp.slug}: body {tris} triangles in {groups.Count} renderers");
        // the meshes are copied: the model itself need not keep a CPU copy of its meshes in the phone's memory
        if (mi != null) { mi.isReadable = false; mi.SaveAndReimport(); }

        // the wheel lists need the materials by name: (filled in SplitWheel with placeholders) -> real materials
        Material Pick(string kind) => mats.TryGetValue(kind, out var m) ? m : mats["Dark"];
        void SplitWheel(Mesh mesh, int sub, Matrix4x4 m, string kind, Dictionary<string, (List<Vector3>, List<Vector3>, List<Vector2>, Dictionary<Material, List<int>>)> into)
        {
            var verts = mesh.vertices; var norms = mesh.normals; var uvs = mesh.uv;
            var tri = mesh.GetTriangles(sub);
            // what each triangle is, by where it lies about its axle: the tread and sidewalls (outer 40 % of the radius) are
            // rubber, the disc inside them painted steel; the axle shaft, the differential and anything outside the wheel's
            // circle are not part of a wheel (a whole rear axle came in as one part: spun with the wheel, its chrome showed
            // as a pale drum standing out of the arch)
            var rubber = Pick("Tyre"); var steel = Pick("Rim");
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(verts[tri[i]]), b = m.MultiplyPoint3x4(verts[tri[i + 1]]), c = m.MultiplyPoint3x4(verts[tri[i + 2]]);
                var mid = (a + b + c) / 3f;
                float axleZ = mid.z > (FrontAxle + RearAxle) * 0.5f ? FrontAxle : RearAxle;
                float dyz = new Vector2(mid.y - radius, mid.z - axleZ).magnitude;
                if (dyz > radius * 1.1f) continue;                                // a mudflap, a spring hanger
                if (Mathf.Abs(mid.x) < 0.45f) continue;                          // the shaft and the differential
                var mat = dyz > radius * 0.6f ? rubber : steel;
                string corner = "Wheel_" + (mid.z > (FrontAxle + RearAxle) * 0.5f ? "F" : "R") + (mid.x < 0f ? "L" : "R");
                if (!into.TryGetValue(corner, out var g)) into[corner] = g = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new Dictionary<Material, List<int>>());
                if (!g.Item4.TryGetValue(mat, out var list)) g.Item4[mat] = list = new List<int>();
                for (int k = 0; k < 3; k++)
                {
                    int s = tri[i + k];
                    list.Add(g.Item1.Count);
                    g.Item1.Add(k == 0 ? a : k == 1 ? b : c);
                    g.Item2.Add(norms.Length > s ? m.MultiplyVector(norms[s]).normalized : Vector3.up);
                    g.Item3.Add(uvs.Length > s ? uvs[s] : Vector2.zero);
                }
            }
        }
    }

    /// <summary>One sub-mesh carried into the body's frame (matrix m) without the triangles that reach outside |x| > halfW or
    /// below minY; null when nothing is left.</summary>
    static Mesh Clip(Mesh mesh, int sub, Matrix4x4 m, float halfW, float minY)
    {
        var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var t = mesh.GetTriangles(sub);
        var nm = m.inverse.transpose;
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nt = new List<int>();
        var remap = new Dictionary<int, int>();
        int dropped = 0;
        for (int i = 0; i < t.Length; i += 3)
        {
            bool ok = true;
            for (int k = 0; k < 3 && ok; k++) { var p = m.MultiplyPoint3x4(v[t[i + k]]); if (Mathf.Abs(p.x) > halfW || p.y < minY) ok = false; }
            if (!ok) { dropped++; continue; }
            for (int k = 0; k < 3; k++)
            {
                int o = t[i + k];
                if (!remap.TryGetValue(o, out int ni))
                {
                    ni = nv.Count; remap[o] = ni;
                    nv.Add(m.MultiplyPoint3x4(v[o]));
                    nn.Add(n.Length > o ? nm.MultiplyVector(n[o]).normalized : Vector3.up);
                    nu.Add(uv.Length > o ? uv[o] : Vector2.zero);
                }
                nt.Add(ni);
            }
        }
        if (dropped > 0) Debug.Log($"PLAYERBODY clip {mesh.name}[{sub}]: {dropped} stray triangles left out");
        if (nt.Count == 0) return null;
        var outMesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        outMesh.SetVertices(nv); outMesh.SetNormals(nn); outMesh.SetUVs(0, nu); outMesh.SetTriangles(nt, 0);
        return outMesh;
    }

    /// <summary>A mesh cut in two by the triangles' centres: in front of z, and behind it (null when nothing is behind).</summary>
    static (Mesh front, Mesh back) SplitByZ(Mesh m, float z)
    {
        var v = m.vertices; var n = m.normals; var uv = m.uv; var t = m.triangles;
        var parts = new[] { (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>(), new Dictionary<int, int>()),
                            (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>(), new Dictionary<int, int>()) };
        for (int i = 0; i < t.Length; i += 3)
        {
            float cz = (v[t[i]].z + v[t[i + 1]].z + v[t[i + 2]].z) / 3f;
            var p = parts[cz >= z ? 0 : 1];
            for (int k = 0; k < 3; k++)
            {
                int o = t[i + k];
                if (!p.Item5.TryGetValue(o, out int ni)) { ni = p.Item1.Count; p.Item5[o] = ni; p.Item1.Add(v[o]); p.Item2.Add(n.Length > o ? n[o] : Vector3.up); p.Item3.Add(uv.Length > o ? uv[o] : Vector2.zero); }
                p.Item4.Add(ni);
            }
        }
        Mesh Make((List<Vector3>, List<Vector3>, List<Vector2>, List<int>, Dictionary<int, int>) p)
        {
            if (p.Item4.Count == 0) return null;
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(p.Item1); mesh.SetNormals(p.Item2); mesh.SetUVs(0, p.Item3); mesh.SetTriangles(p.Item4, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
        var b = Make(parts[1]);
        return b == null ? (m, null) : (Make(parts[0]) ?? new Mesh(), b);
    }

    /// <summary>A game-made prefab's material by its colour (and the shared see-through glass by name).</summary>
    static string SourceKind(Material m)
    {
        if (m == null) return "Dark";
        string n = m.name.ToLowerInvariant();
        if (n.Contains("glass")) return "Glass";
        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
        if (c.a < 0.9f) return "Glass";
        Color.RGBToHSV(c, out float h, out float sat, out float val);
        if (val < 0.2f) return "Dark";
        if (sat > 0.45f && (h < 0.06f || h > 0.94f)) return "Paint";            // the MSRTC red
        if (sat > 0.45f && h > 0.09f && h < 0.2f) return "Stripe";             // the yellow bands
        if (sat < 0.3f && val > 0.7f) return "Roof";                            // the cream roof
        return "Interior";
    }

    static string PartKind(Spec sp, string part)
    {
        if (sp.parts == null) return null;
        string p = part.ToLowerInvariant();
        foreach (var (prefix, kind) in sp.parts) if (p.StartsWith(prefix)) return kind;
        return null;
    }

    /// <summary>A body panel's material by its colour: near black -> Dark, a pale grey or white -> Accent (the service's
    /// second colour), anything else -> Paint (the main livery colour).</summary>
    static string ColourKind(Material m)
    {
        if (m == null) return "Dark";
        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
        Color.RGBToHSV(c, out _, out float sat, out float val);
        if (val < 0.16f) return "Dark";
        if (sat < 0.16f && val > 0.55f) return "Accent";
        return "Paint";
    }

    static string Kind(Spec sp, string mat)
    {
        if (System.Array.IndexOf(sp.paint, mat) >= 0) return "Paint";
        if (System.Array.IndexOf(sp.trim, mat) >= 0) return "Trim";
        if (System.Array.IndexOf(sp.glass, mat) >= 0) return "Glass";
        if (System.Array.IndexOf(sp.interior, mat) >= 0) return "Interior";
        if (System.Array.IndexOf(sp.lamps, mat) >= 0) return "Lamps";
        return "Dark";
    }

    /// <summary>One material per kind, saved as assets (URP Lit, the variants the rest of the game already ships).</summary>
    static Dictionary<string, Material> Materials(Spec sp, string dir)
    {
        var d = new Dictionary<string, Material>();
        Material M(string name, Color c, float smooth, float metal)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = sp.slug + "_" + name, enableInstancing = true };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            AssetDatabase.CreateAsset(m, $"{dir}/{m.name}.mat");
            return m;
        }
        d["Paint"] = M("Paint", Color.white, 0.78f, 0.1f);                       // glossy paint, tinted per service at run time
        d["Accent"] = M("Accent", Color.white, 0.72f, 0.1f);                     // the second colour (window band, stripes), tinted too
        d["Stripe"] = M("Stripe", new Color(0.97f, 0.76f, 0.10f), 0.6f, 0.05f);   // the MSRTC yellow bands
        d["Roof"] = M("Roof", new Color(0.93f, 0.91f, 0.85f), 0.55f, 0.05f);      // the cream roof
        d["Trim"] = M("Trim", new Color(0.82f, 0.83f, 0.85f), 0.8f, 0.75f);     // chrome and bright trim
        d["Dark"] = M("Dark", new Color(0.06f, 0.06f, 0.07f), 0.35f, 0.1f);
        d["Tyre"] = M("Tyre", new Color(0.075f, 0.075f, 0.08f), 0.18f, 0f);    // rubber
        d["Rim"] = M("Rim", new Color(0.62f, 0.63f, 0.64f), 0.45f, 0.35f);     // painted steel wheels
        d["Interior"] = M("Interior", new Color(0.36f, 0.3f, 0.27f), 0.25f, 0f);
        var lamp = M("Lamps", new Color(1f, 0.96f, 0.86f), 0.85f, 0f);
        lamp.EnableKeyword("_EMISSION"); lamp.SetColor("_EmissionColor", new Color(0.35f, 0.33f, 0.3f));
        d["Lamps"] = lamp;
        var tail = M("TailLight", new Color(0.62f, 0.04f, 0.03f), 0.85f, 0f);        // red lenses; BusLights lights them
        tail.EnableKeyword("_EMISSION"); tail.SetColor("_EmissionColor", Color.black);
        d["TailLight"] = tail;
        d["Glass"] = TrafficFactory.Glass() ?? M("Glass", new Color(0.07f, 0.1f, 0.13f, 0.5f), 0.95f, 0f);
        return d;
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
