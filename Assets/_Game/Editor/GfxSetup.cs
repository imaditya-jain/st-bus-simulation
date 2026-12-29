using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Puts the graphics upgrade onto the project's materials: roads, footpaths, concrete and tin on STBus/Surface with their
/// mask maps, rivers on STBus/Water, leaves and crops on STBus/Foliage, the towns' walls with masks that make window panes shine and plaster not
/// (Editor/GfxMaterials.json says what goes where). The route builders write these materials afresh with URP's plain
/// shader, so this runs again after each of them and before every build; running it twice changes nothing.
///   Unity -batchmode -quit -projectPath . -executeMethod GfxSetup.Apply
/// If one of the game's own shaders does not compile in the Unity that opens the project, its materials go back to URP's
/// shader and say so in the console: a plainer road, never a pink one.
/// </summary>
public static class GfxSetup
{
    const string Root = "Assets/_Game/", Table = Root + "Editor/GfxMaterials.json", Lit = "Universal Render Pipeline/Lit";
    public static readonly string[] Shaders =
    {
        "STBus/Surface", "STBus/Water", "STBus/Ground", "STBus/Reflector", "STBus/Particle",
        "Hidden/STBus/EnvBlend", "Hidden/STBus/VolumetricFog", "Hidden/STBus/MotionBlur",
        "STBus/Object", "STBus/Foliage", "Hidden/STBus/SunShafts", "Hidden/STBus/DepthOfField",
    };

    [Serializable] class Num { public string n = ""; public float v = 0f; }
    [Serializable] class Tint { public string n = ""; public float r = 0f, g = 0f, b = 0f, a = 0f; }
    [Serializable] class Rule { public string[] names = new string[0]; public string shader = "", mask = ""; public bool occlusion = false; public Num[] floats = new Num[0]; public Tint[] colours = new Tint[0]; }
    [Serializable] class Stuff { public string kind = "", match = "", surface = ""; public Num[] floats = new Num[0]; }
    [Serializable] class Rules { public Rule[] rules = new Rule[0]; public Stuff[] objects = new Stuff[0]; }

    [MenuItem("ST Bus Sim/23. Graphics: set up the road, water and building materials")]
    public static void Apply()
    {
        var rules = JsonUtility.FromJson<Rules>(File.ReadAllText(Table)).rules;
        int set = 0, back = 0;
        var works = new Dictionary<string, bool>();
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Root + "Materials", Root + "Models/FlowerTrees", Root + "Models/MangoTrees", Root + "Models/TreePack", Root + "Resources/Vegetation" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m == null) continue;
            var rule = rules.FirstOrDefault(r => r.names.Any(n => Fits(m.name, n)));
            if (rule == null) continue;
            if (!works.TryGetValue(rule.shader, out bool ok)) works[rule.shader] = ok = Works(rule.shader);
            if (!ok) { if (m.shader == null || m.shader.name != Lit) { Plain(m); back++; } continue; }
            if (Set(m, rule)) set++;
        }
        int made = Objects(JsonUtility.FromJson<Rules>(File.ReadAllText(Table)).objects);
        Layers();
        AssetDatabase.SaveAssets();
        Debug.Log($"GFX: {set + made} materials changed" + (back > 0 ? $", {back} put back on URP's own shader (see the errors above)" : ""));
    }

    static bool Fits(string name, string pattern)
    {
        int star = pattern.IndexOf('*');
        return star < 0 ? name == pattern : name.Length >= pattern.Length - 1 && name.StartsWith(pattern.Substring(0, star)) && name.EndsWith(pattern.Substring(star + 1));
    }

    static bool Works(string shader)
    {
        var s = Shader.Find(shader);
        if (s != null && !ShaderUtil.ShaderHasError(s)) return true;
        Debug.LogError($"GFX: the shader {shader} " + (s == null ? "is missing" : "does not compile in this version of Unity") + ": its materials use URP's own shader instead. Everything else works as before.");
        return false;
    }

    static bool Set(Material m, Rule r)
    {
        bool changed = false;
        var shader = Shader.Find(r.shader);
        if (m.shader != shader) { int queue = m.renderQueue; m.shader = shader; m.renderQueue = queue; changed = true; }
        // the normal map belonging to the photo (some routes had been built before these were there)
        if (m.HasProperty("_BumpMap") && m.HasProperty("_BaseMap") && m.GetTexture("_BumpMap") == null && m.GetTexture("_BaseMap") is Texture2D photo)
        {
            string p = AssetDatabase.GetAssetPath(photo);
            var nor = p.Contains("_diff_") ? AssetDatabase.LoadAssetAtPath<Texture2D>(p.Replace("_diff_", "_nor_gl_")) : null;
            if (nor != null) { m.SetTexture("_BumpMap", nor); m.EnableKeyword("_NORMALMAP"); changed = true; }
        }
        var mask = r.mask.Length > 0 ? AssetDatabase.LoadAssetAtPath<Texture2D>(Root + r.mask) : null;
        if (m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != mask) { m.SetTexture("_MetallicGlossMap", mask); changed = true; }
        if (r.occlusion && m.HasProperty("_OcclusionMap") && m.GetTexture("_OcclusionMap") != mask) { m.SetTexture("_OcclusionMap", mask); changed = true; }
        if (r.shader == Lit)
        {
            changed |= Word(m, "_METALLICSPECGLOSSMAP", mask != null);
            if (r.occlusion) changed |= Word(m, "_OCCLUSIONMAP", mask != null);
            if (mask == null) return changed;                           // without it the numbers below would turn a wall to steel
        }
        foreach (var f in r.floats) if (m.HasProperty(f.n) && Mathf.Abs(m.GetFloat(f.n) - f.v) > 1e-4f) { m.SetFloat(f.n, f.v); changed = true; }
        foreach (var c in r.colours)
        {
            var k = new Color(c.r, c.g, c.b, c.a);
            if (m.HasProperty(c.n) && ((Vector4)(m.GetColor(c.n) - k)).sqrMagnitude > 1e-6f) { m.SetColor(c.n, k); changed = true; }
        }
        if (changed) EditorUtility.SetDirty(m);
        return changed;
    }

    /// <summary>Every opaque material still on URP Lit, anywhere in the project, gets the surface of what it is made of.</summary>
    static int Objects(Stuff[] kinds)
    {
        if (kinds.Length == 0 || !Works("STBus/Object")) return 0;
        var shader = Shader.Find("STBus/Object"); int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".mat")) continue;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || m.shader == null || m.shader.name != Lit) continue;
            if (m.GetFloat("_Surface") > 0.5f || m.GetFloat("_AlphaClip") > 0.5f || m.IsKeywordEnabled("_ALPHATEST_ON")) continue;
            string name = m.name.ToLowerInvariant(), whole = Path.GetDirectoryName(path).Replace('\\', '/').Substring("Assets/_Game".Length).TrimStart('/').ToLowerInvariant() + "/" + name;
            var k = kinds.FirstOrDefault(x => System.Text.RegularExpressions.Regex.IsMatch(x.kind == "paint" ? whole : name, x.match));
            if (k == null) continue;
            bool photo = m.GetTexture("_BaseMap") != null, relief = m.GetTexture("_BumpMap") != null, mask = m.GetTexture("_MetallicGlossMap") != null, glow = m.IsKeywordEnabled("_EMISSION");
            m.shader = shader;
            Word(m, "_NORMALMAP", relief); Word(m, "_METALLICSPECGLOSSMAP", mask); Word(m, "_EMISSION", glow);
            foreach (var f in k.floats) if (!mask || f.n != "_Smoothness" && f.n != "_Metallic") m.SetFloat(f.n, f.n == "_DetailBump" && relief ? f.v * 0.4f : f.v);
            if (photo && !mask && (k.kind == "wood" || k.kind == "stone" || k.kind == "plaster" || k.kind == "cloth")) m.SetFloat("_FromColour", 0.6f);
            if (k.surface.Length > 0) m.SetTexture("_DetailMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Resources/Gfx/surface_" + k.surface + ".png"));
            EditorUtility.SetDirty(m); n++;
        }
        return n;
    }

    static bool Word(Material m, string keyword, bool on)
    {
        if (m.IsKeywordEnabled(keyword) == on) return false;
        if (on) m.EnableKeyword(keyword); else m.DisableKeyword(keyword);
        return true;
    }

    /// <summary>URP's plain shader for a material whose own does not work.</summary>
    static void Plain(Material m)
    {
        float rough = m.HasProperty("_LaneUv") ? 0.07f : 0.2f;
        int queue = m.renderQueue;
        m.shader = Shader.Find(Lit);
        m.renderQueue = queue;
        if (queue == (int)RenderQueue.AlphaTest) { EditorUtility.SetDirty(m); return; }        // a plant: its cut-out and colours are Lit's own
        m.SetTexture("_MetallicGlossMap", null);
        m.SetFloat("_Smoothness", m.name == "River_Water" ? 0.92f : rough); m.SetFloat("_Metallic", 0f);
        Word(m, "_NORMALMAP", m.GetTexture("_BumpMap") != null);
        EditorUtility.SetDirty(m);
    }

    /// <summary>The dry earth's normal map was made the other way up (its cracks stood out like ribs, checked against the
    /// photograph): turned over by its strength.</summary>
    static void Layers()
    {
        // the land's own masks (ambient occlusion, roughness): the photograph's, or made from it
        foreach (var guid in AssetDatabase.FindAssets("t:TerrainLayer", new[] { Root + "Materials" }))
        {
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(AssetDatabase.GUIDToAssetPath(guid));
            if (layer == null || layer.diffuseTexture == null || layer.maskMapTexture != null) continue;
            string photo = layer.diffuseTexture.name; int cut = photo.IndexOf("_diff_");
            var mask = cut < 0 ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/PolyHaven/" + photo.Substring(0, cut) + "_mask_1k.png");
            if (mask != null) { layer.maskMapTexture = mask; layer.maskMapRemapMax = new Vector4(0f, 1f, 1f, 1f); EditorUtility.SetDirty(layer); }
        }
        var land = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/Terrain_Lit.mat");
        if (land != null && Word(land, "_MASKMAP", true)) EditorUtility.SetDirty(land);
        var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(Root + "Materials/Layer_DryGround.terrainlayer");
        if (l == null || l.diffuseTexture == null || !l.diffuseTexture.name.StartsWith("dry_ground_01") || l.normalScale < 0f) return;
        l.normalScale = -Mathf.Abs(l.normalScale);
        EditorUtility.SetDirty(l);
    }

    /// <summary>Once each time the project is opened: do the game's shaders work in this version of Unity?</summary>
    [InitializeOnLoadMethod]
    static void CheckOnce() => EditorApplication.delayCall += () =>
    {
        if (SessionState.GetBool("STBus.GfxChecked", false) || Application.isPlaying) return;
        SessionState.SetBool("STBus.GfxChecked", true);
        if (Shaders.All(Works)) return;
        Apply();
    };

    /// <summary>Before every build, whoever starts it.</summary>
    class BeforeBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => -10;
        public void OnPreprocessBuild(BuildReport report) => Apply();
    }
}
