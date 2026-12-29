using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The trees and field crops of Vidarbha, generated once as prefabs (Assets/_Game/Prefabs/Vegetation):
///   trees    neem (plain and with the white-and-red painted trunk of highway avenues), tamarind, banyan with aerial roots,
///            mango, peepal, babool, eucalyptus, teak and mixed forest trees, bamboo clumps, palm. Each is a branching
///            structure (tapered trunk and limbs with Poly Haven bark) carrying alpha-cut leaf-cluster cards drawn per
///            species (tools/make_vegetation.py), with three levels of detail for the phone.
///   crops    cotton with bolls, soybean, jowar with grain heads, sugarcane and forest undergrowth as instanced crossed
///            cards; wild grass as a terrain grass texture.
/// </summary>
public static class VegetationFactory
{
    const string Dir = "Assets/_Game/Prefabs/Vegetation";
    const string MeshDir = "Assets/_Game/Models/Vegetation";
    const string Art = "Assets/_Game/Art/Vegetation";

    public class Species
    {
        public string name, leaves, bark;
        public int role;
        public float height, trunkH, trunkR, crown, leafCard, lean;
        public int limbs, twigs, clusters;
        public bool painted, roots, palm, bamboo, columnar, spire;
    }

    static readonly Species[] All =
    {
        new Species { name = "Neem", leaves = "leaves_neem", bark = "bark_brown_01", role = 0, height = 10f, trunkH = 2.8f, trunkR = 0.28f, crown = 4.2f, leafCard = 2.6f, limbs = 5, twigs = 3, clusters = 46 },
        new Species { name = "NeemPainted", leaves = "leaves_neem", bark = "bark_brown_01", role = 1, height = 9.5f, trunkH = 2.6f, trunkR = 0.3f, crown = 4.0f, leafCard = 2.6f, limbs = 5, twigs = 3, clusters = 42, painted = true },
        new Species { name = "Tamarind", leaves = "leaves_tamarind", bark = "bark_brown_01", role = 0, height = 13f, trunkH = 3.2f, trunkR = 0.45f, crown = 6.5f, leafCard = 3.0f, limbs = 6, twigs = 3, clusters = 60 },
        new Species { name = "Banyan", leaves = "leaves_banyan", bark = "bark_willow", role = 4, height = 14f, trunkH = 3.0f, trunkR = 0.75f, crown = 8.5f, leafCard = 3.4f, limbs = 7, twigs = 3, clusters = 70, roots = true },
        new Species { name = "Mango", leaves = "leaves_mango", bark = "bark_brown_01", role = 4, height = 11f, trunkH = 2.2f, trunkR = 0.38f, crown = 5.5f, leafCard = 3.0f, limbs = 5, twigs = 3, clusters = 56 },
        new Species { name = "Peepal", leaves = "leaves_peepal", bark = "bark_willow", role = 4, height = 13f, trunkH = 3.0f, trunkR = 0.5f, crown = 6.0f, leafCard = 3.0f, limbs = 6, twigs = 3, clusters = 54 },
        new Species { name = "Babool", leaves = "leaves_babool", bark = "bark_brown_01", role = 2, height = 6.5f, trunkH = 1.8f, trunkR = 0.16f, crown = 3.2f, leafCard = 2.2f, limbs = 4, twigs = 2, clusters = 26, lean = 8f },
        new Species { name = "Eucalyptus", leaves = "leaves_eucalyptus", bark = "bark_bluegum", role = 2, height = 18f, trunkH = 8f, trunkR = 0.22f, crown = 2.8f, leafCard = 2.4f, limbs = 4, twigs = 2, clusters = 30, columnar = true },
        new Species { name = "Teak", leaves = "leaves_teak", bark = "bark_willow", role = 3, height = 17f, trunkH = 7f, trunkR = 0.3f, crown = 3.8f, leafCard = 2.8f, limbs = 4, twigs = 2, clusters = 34, columnar = true },
        new Species { name = "ForestMixed", leaves = "leaves_neem", bark = "bark_willow", role = 3, height = 14f, trunkH = 4.5f, trunkR = 0.32f, crown = 4.8f, leafCard = 2.8f, limbs = 5, twigs = 3, clusters = 44 },
        new Species { name = "Bamboo", leaves = "leaves_bamboo", bark = "bark_bluegum", role = 5, height = 11f, trunkH = 10f, trunkR = 0.05f, crown = 2.5f, leafCard = 2.2f, limbs = 0, twigs = 0, clusters = 36, bamboo = true },
        // the flowering avenue trees (gulmohar scarlet, amaltas golden), on the roadside and in the villages
        new Species { name = "Gulmohar", leaves = "leaves_gulmohar", bark = "bark_brown_01", role = 0, height = 9.5f, trunkH = 2.4f, trunkR = 0.3f, crown = 6.2f, leafCard = 3.0f, limbs = 6, twigs = 3, clusters = 58 },
        new Species { name = "GulmoharVillage", leaves = "leaves_gulmohar", bark = "bark_brown_01", role = 4, height = 10.5f, trunkH = 2.6f, trunkR = 0.34f, crown = 6.6f, leafCard = 3.0f, limbs = 6, twigs = 3, clusters = 62 },
        new Species { name = "Amaltas", leaves = "leaves_amaltas", bark = "bark_willow", role = 0, height = 8.5f, trunkH = 2.2f, trunkR = 0.24f, crown = 4.4f, leafCard = 2.7f, limbs = 5, twigs = 3, clusters = 46 },
        new Species { name = "AmaltasVillage", leaves = "leaves_amaltas", bark = "bark_willow", role = 4, height = 9f, trunkH = 2.3f, trunkR = 0.26f, crown = 4.6f, leafCard = 2.7f, limbs = 5, twigs = 3, clusters = 48 },
        // Ashoka (Polyalthia longifolia): a tall narrow column of hanging leaves, planted along roads and on wide medians
        new Species { name = "Ashoka", leaves = "leaves_ashoka", bark = "bark_brown_01", role = 0, height = 9.5f, trunkH = 1.0f, trunkR = 0.15f, crown = 0.7f, leafCard = 1.3f, limbs = 0, twigs = 0, clusters = 110, spire = true },
        new Species { name = "Palm", leaves = "leaves_palm", bark = "bark_willow", role = 4, height = 11f, trunkH = 10f, trunkR = 0.2f, crown = 3.0f, leafCard = 5.0f, limbs = 0, twigs = 0, clusters = 4, palm = true },
    };

    // ------------------------------------------------------------------ materials

    internal static Material LeafMat(string tex)
    {
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/{tex}.png");
        var m = Day1Setup.Mat("Veg_" + tex, Color.white, 0.12f, 0f, t);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.42f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f);                                  // both faces of the cards
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = (int)RenderQueue.AlphaTest;
        m.enableInstancing = true;
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material BarkMat(string bark, bool painted)
    {
        if (painted)
        {
            // the photographed bark; the white and red paint is put on by height in the shader (STBus/Object, _PaintTop)
            var photo = RoadBuilder.FindPolyHaven("bark_brown_01");
            var pm = RoadBuilder.WithNormal(Day1Setup.Mat("Veg_TrunkPainted", Color.white, 0.12f, 0f, photo), photo, 0.8f);
            if (pm.HasProperty("_PaintTop")) pm.SetFloat("_PaintTop", 1.2f);
            pm.enableInstancing = true;
            return pm;
        }
        var d = RoadBuilder.FindPolyHaven(bark);
        var m = RoadBuilder.WithNormal(Day1Setup.Mat("Veg_Bark_" + bark, Color.white, 0.08f, 0f, d, new Vector2(1f, 1f)), d, 0.8f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ trees

    /// <summary>Builds (or reuses) every species prefab; returns them with their roles for the world streamer.</summary>
    public static (GameObject[] prefabs, int[] roles) Trees()
    {
        Directory.CreateDirectory(Dir); Directory.CreateDirectory(MeshDir);
        var list = new List<GameObject>(); var roles = new List<int>();
        foreach (var sp in All)
        {
            string path = $"{Dir}/Tree_{sp.name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing == null) existing = BuildTree(sp, path);
            list.Add(existing); roles.Add(sp.role);
        }
        // detailed trees from incoming_models/Tree_Pack_01.fbx (full tree near, impostor far) join the roadside and villages
        foreach (var (prefab, role) in TreePack.Trees()) { list.Add(prefab); roles.Add(role); }
        return (list.ToArray(), roles.ToArray());
    }

    static GameObject BuildTree(Species sp, string path)
    {
        var rnd = new System.Random(sp.name.GetHashCode() & 0x7fffffff);
        var leafMat = LeafMat(sp.leaves);
        var barkMat = BarkMat(sp.bark, sp.painted);
        var lods = new Mesh[3];
        for (int lod = 0; lod < 3; lod++)
        {
            var mk = new MeshKit(2);       // 0 bark, 1 leaves
            Grow(mk, sp, lod, new System.Random(sp.name.GetHashCode() & 0x7fffffff));
            var mesh = mk.ToMesh($"Tree_{sp.name}_LOD{lod}", true);
            AssetDatabase.CreateAsset(mesh, $"{MeshDir}/Tree_{sp.name}_LOD{lod}.asset");
            lods[lod] = mesh;
        }
        var root = new GameObject("Tree_" + sp.name);
        var renderers = new List<Renderer[]>();
        for (int lod = 0; lod < 3; lod++)
        {
            var go = new GameObject("LOD" + lod);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = lods[lod];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { barkMat, leafMat };
            mr.shadowCastingMode = lod == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderers.Add(new Renderer[] { mr });
        }
        var group = root.AddComponent<LODGroup>();
        group.fadeMode = LODFadeMode.None;
        group.SetLODs(new[] { new LOD(0.18f, renderers[0]), new LOD(0.05f, renderers[1]), new LOD(0.008f, renderers[2]) });
        group.RecalculateBounds();
        // a trunk collider so the bus cannot drive through big trees
        if (!sp.bamboo)
        {
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = Mathf.Max(0.2f, sp.trunkR); col.height = sp.trunkH + 1f; col.center = new Vector3(0f, (sp.trunkH + 1f) * 0.5f, 0f);
        }
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>Trunk, limbs and twigs as tapered tubes; leaf-cluster cards (two crossed quads each) at the twig tips and over the crown.</summary>
    static void Grow(MeshKit mk, Species sp, int lod, System.Random rnd)
    {
        int sides = lod == 0 ? 9 : lod == 1 ? 6 : 4;
        float R() => (float)rnd.NextDouble();
        var lean = Quaternion.Euler((R() - 0.5f) * sp.lean, R() * 360f, (R() - 0.5f) * sp.lean);
        if (sp.bamboo)
        {
            // a clump of culms arching outwards, leaves along their upper half
            int culms = lod == 0 ? 18 : lod == 1 ? 9 : 5;
            for (int c = 0; c < culms; c++)
            {
                var dir = Quaternion.Euler(8f + R() * 14f, R() * 360f, 0f) * Vector3.up;
                var a = new Vector3((R() - 0.5f) * 0.9f, 0f, (R() - 0.5f) * 0.9f);
                var mid = a + dir * sp.height * 0.5f;
                var tip = a + dir * sp.height + new Vector3(dir.x, 0f, dir.z) * 1.8f;
                mk.Tube(0, a, mid, 0.06f, 0.05f, Mathf.Max(3, sides - 3), 1f, false);
                mk.Tube(0, mid, tip, 0.05f, 0.02f, Mathf.Max(3, sides - 3), 1f, false);
                int cards = lod == 0 ? 3 : lod == 1 ? 2 : 1;
                for (int k = 0; k < cards; k++) Card(mk, Vector3.Lerp(mid, tip, (k + 0.5f) / cards), sp.leafCard * (lod == 2 ? 1.6f : 1f), rnd);
            }
            return;
        }
        var trunkTop = lean * (Vector3.up * sp.trunkH);
        mk.Tube(0, Vector3.zero, trunkTop, sp.trunkR * 1.25f, sp.trunkR, sides, 0.5f, false);
        if (sp.spire)
        {
            // Ashoka: a straight leader to the top, the leaves hanging in a narrow cone all the way up (widest low down)
            mk.Tube(0, trunkTop, Vector3.up * sp.height, sp.trunkR, sp.trunkR * 0.2f, Mathf.Max(3, sides - 2), 0.5f, false);
            int n = lod == 0 ? sp.clusters : lod == 1 ? Mathf.Max(12, sp.clusters / 3) : Mathf.Max(6, sp.clusters / 9);
            float cardS = sp.leafCard * (lod == 0 ? 1f : lod == 1 ? 1.5f : 2.1f);
            for (int k = 0; k < n; k++)
            {
                float h = Mathf.Lerp(sp.trunkH + 0.4f, sp.height - 0.4f, Mathf.Pow(R(), 0.85f));
                float taper = 1f - 0.8f * Mathf.InverseLerp(sp.trunkH, sp.height, h);
                float a = R() * Mathf.PI * 2f, r = sp.crown * taper * Mathf.Lerp(0.15f, 1f, R());
                Card(mk, new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r), cardS * (0.8f + R() * 0.4f) * Mathf.Lerp(0.7f, 1f, taper), rnd);
            }
            return;
        }
        if (sp.roots && lod == 0)
            for (int k = 0; k < 10; k++)          // banyan: aerial roots hanging from the limbs
            {
                var top = trunkTop + new Vector3((R() - 0.5f) * sp.crown * 1.4f, sp.height * 0.15f * R(), (R() - 0.5f) * sp.crown * 1.4f);
                mk.Tube(0, new Vector3(top.x, 0f, top.z), top, 0.09f + R() * 0.06f, 0.03f, 4, 0.5f, false);
            }
        if (sp.palm)
        {
            var crownTop = Vector3.up * sp.trunkH + new Vector3(0.6f, 0f, 0.2f);
            mk.Tube(0, trunkTop, crownTop, sp.trunkR, sp.trunkR * 0.8f, sides, 0.5f, true);
            for (int k = 0; k < (lod == 2 ? 2 : 4); k++)
            {
                float yaw = k * 45f;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var c = crownTop + Vector3.up * 0.3f;
                float s = sp.leafCard;
                Vector3 r = rot * Vector3.right * s * 0.5f;
                mk.Quad2(1, c - r - Vector3.up * s * 0.45f, c + r - Vector3.up * s * 0.45f, c + r + Vector3.up * s * 0.55f, c - r + Vector3.up * s * 0.55f, Vector2.zero, Vector2.one);
            }
            return;
        }
        // limbs from the top of the trunk, spreading up and out; twigs from each limb; leaf cards at the tips
        var tips = new List<Vector3>();
        int limbs = lod == 2 ? Mathf.Max(2, sp.limbs / 2) : sp.limbs;
        float crownBase = sp.trunkH, crownH = sp.height - sp.trunkH;
        for (int l = 0; l < limbs; l++)
        {
            float yaw = l * 360f / limbs + (R() - 0.5f) * 40f;
            float up = sp.columnar ? 62f + R() * 15f : 32f + R() * 25f;
            var dir = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-up, 0f, 0f) * Vector3.forward;
            float len = Mathf.Sqrt(sp.crown * sp.crown * 0.6f + crownH * crownH * 0.35f) * (0.8f + R() * 0.3f);
            var start = trunkTop * (0.85f + R() * 0.15f);
            var end = start + dir * len;
            mk.Tube(0, start, end, sp.trunkR * 0.6f, sp.trunkR * 0.2f, Mathf.Max(3, sides - 2), 0.5f, false);
            tips.Add(end);
            if (lod == 2) continue;
            for (int t = 0; t < sp.twigs; t++)
            {
                var from = Vector3.Lerp(start, end, 0.45f + R() * 0.45f);
                var td = (dir + new Vector3(R() - 0.5f, R() * 0.6f, R() - 0.5f)).normalized;
                var to = from + td * len * (0.35f + R() * 0.25f);
                if (lod == 0) mk.Tube(0, from, to, sp.trunkR * 0.18f, sp.trunkR * 0.06f, 3, 0.5f, false);
                tips.Add(to);
            }
        }
        // leaf clusters: at the tips and filling the crown volume (an ellipsoid), more and smaller near the eye
        int clusters = lod == 0 ? sp.clusters : lod == 1 ? Mathf.Max(8, sp.clusters / 3) : Mathf.Max(4, sp.clusters / 9);
        float card = sp.leafCard * (lod == 0 ? 1f : lod == 1 ? 1.6f : 2.4f);
        var centre = Vector3.up * (crownBase + crownH * 0.55f) + new Vector3(trunkTop.x, 0f, trunkTop.z);
        for (int k = 0; k < clusters; k++)
        {
            Vector3 p;
            if (k < tips.Count) p = tips[k];
            else
            {
                var d = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f);
                if (d.sqrMagnitude > 1f) d.Normalize();
                d = new Vector3(d.x * sp.crown * 0.85f, d.y * crownH * 0.45f, d.z * sp.crown * 0.85f);
                p = centre + d * Mathf.Lerp(0.55f, 1f, R());
            }
            Card(mk, p, card * (0.8f + R() * 0.4f), rnd);
        }
    }

    /// <summary>Two crossed leaf-cluster quads (the material renders both faces), randomly turned and tilted.</summary>
    static void Card(MeshKit mk, Vector3 c, float size, System.Random rnd)
    {
        float yaw = (float)rnd.NextDouble() * 180f, tilt = ((float)rnd.NextDouble() - 0.5f) * 30f;
        for (int k = 0; k < 2; k++)
        {
            var rot = Quaternion.Euler(tilt, yaw + k * 90f, 0f);
            var r = rot * Vector3.right * size * 0.5f; var u = rot * Vector3.up * size * 0.5f;
            mk.Quad(1, c - r - u, c + r - u, c + r + u, c - r + u, Vector2.zero, Vector2.one);
        }
        // a horizontal card too, so the crown is not see-through from above or below
        var hr = Quaternion.Euler(0f, yaw, 0f);
        var a = hr * new Vector3(-size * 0.45f, 0f, -size * 0.45f); var b = hr * new Vector3(size * 0.45f, 0f, -size * 0.45f);
        mk.Quad(1, c + a, c + b, c - a, c - b, Vector2.zero, Vector2.one);
    }

    // ------------------------------------------------------------------ crops and grass

    public static DetailKind[] Details()
    {
        Directory.CreateDirectory(Dir); Directory.CreateDirectory(MeshDir);
        return new[]
        {
            // every plant is real 3D geometry: grass as tufts of curved blades, crops as a stem with many leaves at different
            // heights and angles (not flat crossed cards)
            new DetailKind { name = "WildGrass", mesh = GrassTuft("Grass3D_Tuft", "grass_tuft"), minW = 0.8f, maxW = 1.3f, minH = 0.6f, maxH = 1.1f,
                             healthy = Color.white, dry = new Color(0.92f, 0.86f, 0.7f), role = 0 },
            new DetailKind { name = "Cotton", mesh = Plant3D("Crop3D_Cotton", "crop_cotton", 0.9f, 1.1f, 14, 0.30f), minW = 0.8f, maxW = 1.1f, minH = 0.8f, maxH = 1.1f, healthy = Color.white, dry = new Color(0.9f, 0.9f, 0.8f), role = 1 },
            new DetailKind { name = "Soybean", mesh = Plant3D("Crop3D_Soy", "crop_soy", 0.9f, 0.6f, 12, 0.26f), minW = 0.9f, maxW = 1.2f, minH = 0.7f, maxH = 1.0f, healthy = Color.white, dry = new Color(0.9f, 0.85f, 0.6f), role = 2 },
            new DetailKind { name = "Jowar", mesh = Plant3D("Crop3D_Jowar", "crop_jowar", 0.7f, 2.1f, 10, 0.42f, true), minW = 0.8f, maxW = 1.1f, minH = 0.85f, maxH = 1.15f, healthy = Color.white, dry = new Color(0.95f, 0.85f, 0.65f), role = 3 },
            new DetailKind { name = "Sugarcane", mesh = Plant3D("Crop3D_Cane", "crop_cane", 0.8f, 2.8f, 10, 0.5f, true), minW = 0.9f, maxW = 1.2f, minH = 0.85f, maxH = 1.15f, healthy = Color.white, dry = new Color(0.85f, 0.9f, 0.7f), role = 4 },
            new DetailKind { name = "Undergrowth", mesh = Plant3D("Crop3D_Undergrowth", "undergrowth", 1.4f, 1.2f, 14, 0.4f), minW = 0.8f, maxW = 1.4f, minH = 0.6f, maxH = 1.2f, healthy = Color.white, dry = new Color(0.8f, 0.75f, 0.55f), role = 5 },
        };
    }

    /// <summary>A tuft of grass as 3D blades: tapered, curved, leaning out from the root, each sampling a strip of the grass picture.</summary>
    static GameObject GrassTuft(string name, string tex)
    {
        string path = $"{Dir}/{name}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var rnd = new System.Random(17);
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); var n = new List<Vector3>();
        const int blades = 18, segs = 3;
        for (int b = 0; b < blades; b++)
        {
            float yaw = (float)rnd.NextDouble() * Mathf.PI * 2f, lean = 0.15f + (float)rnd.NextDouble() * 0.5f;
            float h = 0.5f + (float)rnd.NextDouble() * 0.5f, w = 0.035f + (float)rnd.NextDouble() * 0.03f;
            var root = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * (float)rnd.NextDouble() * 0.12f;
            var outDir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            var side = new Vector3(-outDir.z, 0f, outDir.x);
            float u0 = (float)rnd.NextDouble() * 0.8f;
            int start = v.Count;
            for (int k = 0; k <= segs; k++)
            {
                float f = k / (float)segs;
                var c = root + Vector3.up * h * f + outDir * lean * h * f * f;      // curving outwards
                float ww = w * (1f - f * 0.85f);
                v.Add(c - side * ww); v.Add(c + side * ww);
                uv.Add(new Vector2(u0, f)); uv.Add(new Vector2(u0 + 0.12f, f));
                var nn = (Vector3.up + outDir * 0.6f).normalized; n.Add(nn); n.Add(nn);
            }
            for (int k = 0; k < segs; k++)
            {
                int a = start + k * 2;
                t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{name}.asset");
        return SavePlant(name, path, mesh, tex);
    }

    /// <summary>
    /// A crop plant in 3D: a stem and `leaves` small leaf cards spread up the stem at different heights, yaws and tilts (each
    /// showing a different part of the crop picture), as foliage is modelled in games; `upright` for cereals and cane.
    /// </summary>
    static GameObject Plant3D(string name, string tex, float width, float height, int leaves, float leafSize, bool upright = false)
    {
        string path = $"{Dir}/{name}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var rnd = new System.Random(name.GetHashCode() & 0x7fffffff);
        var mk = new MeshKit(1);
        // stem (two crossed thin strips)
        foreach (float a in new[] { 0f, 90f })
        {
            var r = Quaternion.Euler(0f, a, 0f) * Vector3.right * 0.02f;
            mk.Quad(0, -r, r, r + Vector3.up * height * 0.9f, -r + Vector3.up * height * 0.9f, new Vector2(0.48f, 0f), new Vector2(0.52f, 0.6f));
            mk.Quad(0, r, -r, -r + Vector3.up * height * 0.9f, r + Vector3.up * height * 0.9f, new Vector2(0.48f, 0f), new Vector2(0.52f, 0.6f));
        }
        for (int k = 0; k < leaves; k++)
        {
            float f = 0.2f + 0.8f * (k + (float)rnd.NextDouble()) / leaves;
            float yaw = (float)rnd.NextDouble() * 360f, tilt = upright ? 10f + (float)rnd.NextDouble() * 25f : 25f + (float)rnd.NextDouble() * 45f;
            float size = leafSize * (0.7f + (float)rnd.NextDouble() * 0.6f) * (upright ? 1f : 1.2f - f * 0.4f);
            var rot = Quaternion.Euler(-tilt, yaw, 0f);
            var basePos = Vector3.up * height * f + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * width * 0.12f;
            var r = rot * Vector3.right * size * (upright ? 0.35f : 0.5f);
            var up = rot * Vector3.forward * size * (upright ? 1.6f : 1f);
            float u0 = (float)rnd.NextDouble() * 0.5f, v0 = 0.3f + (float)rnd.NextDouble() * 0.4f;
            var uvMin = new Vector2(u0, v0); var uvMax = new Vector2(u0 + 0.5f, Mathf.Min(1f, v0 + 0.3f));
            mk.Quad(0, basePos - r, basePos + r, basePos + r + up, basePos - r + up, uvMin, uvMax);
            mk.Quad(0, basePos + r, basePos - r, basePos - r + up, basePos + r + up, uvMin, uvMax);
        }
        var mesh = mk.ToMesh(name, true);
        var nrm = mesh.normals;                                    // lit from above, like the crown of a plant
        for (int i = 0; i < nrm.Length; i++) nrm[i] = (nrm[i] * 0.4f + Vector3.up).normalized;
        mesh.normals = nrm;
        AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{name}.asset");
        return SavePlant(name, path, mesh, tex);
    }

    static GameObject SavePlant(string name, string path, Mesh mesh, string tex)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = LeafMat(tex);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    /// <summary>A plant as crossed upright cards (instanced terrain detail mesh), pivot on the ground.</summary>
    static GameObject CropPrefab(string name, string tex, float width, float height, int cards)
    {
        string path = $"{Dir}/{name}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var mk = new MeshKit(1);
        for (int k = 0; k < cards; k++)
        {
            var rot = Quaternion.Euler(0f, k * 180f / cards + 15f, 0f);
            var r = rot * Vector3.right * width * 0.5f;
            mk.Quad(0, -r, r, r + Vector3.up * height, -r + Vector3.up * height, Vector2.zero, Vector2.one);
        }
        var mesh = mk.ToMesh(name, true);
        // up-facing normals: the plants are lit like the ground around them (no dark backsides)
        var n = new Vector3[mesh.vertexCount]; for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        mesh.normals = n;
        AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{name}.asset");
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = LeafMat(tex);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    [MenuItem("ST Bus Sim/21. Rebuild trees and crops")]
    static void Rebuild()
    {
        if (AssetDatabase.IsValidFolder(Dir)) AssetDatabase.DeleteAsset(Dir);
        if (AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
        Trees(); Details();
        AssetDatabase.SaveAssets();
        Debug.Log("Trees and crops rebuilt. Rebuild the routes (menu 14) to use them.");
    }
}
