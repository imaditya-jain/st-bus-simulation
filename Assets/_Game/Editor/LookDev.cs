using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The game's look, in one place (the post-processing profile, the pipeline's shadows and the build's fog variants),
/// set as the big open-world driving games set theirs, for a filmic picture instead of a flat, washed-out one:
///   - ACES filmic tonemapping (was Neutral with +0.35 exposure, which washed the concrete roads and walls out to white),
///     a little contrast, warm highlights and cool shadows (split toning), a touch of warmth in the white balance,
///     bloom only on what is really bright (the sun on glass and chrome, lamps at night), a soft vignette;
///   - the sun's shadows soft and further out (DayNight and GameSettings set them per graphics preset at run time);
///   - exponential-squared fog kept in the build (the haze that thickens with distance, aerial perspective): the build
///     strips the fog variants the scenes do not use, and the scenes are saved with linear fog.
///   Unity -batchmode -quit -projectPath . -executeMethod LookDev.Apply
/// </summary>
public static class LookDev
{
    const string Profile = "Assets/_Game/Settings/ST_PostFX.asset";

    public static void Apply()
    {
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Profile);
        if (p == null) { Debug.LogError("LOOKDEV: no " + Profile); return; }

        // a component added by code is not saved unless it is put into the profile's own file: split toning and the shadow and
        // highlight tints had been set here but were missing every time the project was opened again
        p.components.RemoveAll(c => c == null);
        T Get<T>() where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c)) c = p.Add<T>(true);
            if (!EditorUtility.IsPersistent(c)) { c.name = typeof(T).Name; c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, p); }
            c.active = true;
            return c;
        }

        var tm = Get<Tonemapping>();
        tm.mode.Override(TonemappingMode.ACES);

        var ca = Get<ColorAdjustments>();
        ca.postExposure.Override(0.15f);
        ca.contrast.Override(14f);
        ca.saturation.Override(0f);           // no extra saturation: it had made the land and the buildings look like toys
        // the city's buildings light their windows at night (the built scenes' materials, without a rebuild), and the
        // construction sites' blue tin is painted, matte tin
        for (int k = 0; k < 8; k++) CityBuilder.NightWindows(AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Game/Materials/City_Wall{k}.mat"), k);
        var tinMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/City_TinBarricade.mat");
        if (tinMat != null)
        {
            tinMat.SetColor("_BaseColor", new Color(0.15f, 0.33f, 0.58f));
            if (tinMat.HasProperty("_Metallic")) tinMat.SetFloat("_Metallic", 0f);
            if (tinMat.HasProperty("_Smoothness")) tinMat.SetFloat("_Smoothness", 0.18f);
            EditorUtility.SetDirty(tinMat);
        }
        AssetDatabase.SaveAssets();
        // the green layer's grass: a sun-bleached olive green, not a lawn's (TerrainLayer tint, the URP terrain's remap)
        var green = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/_Game/Materials/Layer_Green.terrainlayer");
        if (green != null) { green.diffuseRemapMin = Vector4.zero; green.diffuseRemapMax = new Vector4(0.82f, 0.84f, 0.6f, 1f); EditorUtility.SetDirty(green); AssetDatabase.SaveAssets(); }
        ca.colorFilter.Override(Color.white);
        ca.hueShift.Override(0f);

        var wb = Get<WhiteBalance>();
        wb.temperature.Override(6f);
        wb.tint.Override(2f);

        var st = Get<SplitToning>();
        st.shadows.Override(new Color(0.40f, 0.47f, 0.56f));      // cool, slightly teal shadows
        st.highlights.Override(new Color(0.62f, 0.53f, 0.42f));   // warm sunlit highlights
        st.balance.Override(-12f);

        var smh = Get<ShadowsMidtonesHighlights>();
        smh.shadows.Override(new Vector4(0.97f, 1.0f, 1.04f, -0.04f));       // shadows a little deeper and cooler
        smh.midtones.Override(new Vector4(1.0f, 1.0f, 1.0f, 0f));
        smh.highlights.Override(new Vector4(1.03f, 1.01f, 0.97f, 0.02f));

        var bl = Get<Bloom>();
        bl.threshold.Override(1.05f);
        bl.intensity.Override(0.55f);
        bl.scatter.Override(0.62f);
        bl.clamp.Override(6f);                // lamps glow; a surface burnt white by the headlights does not haze the view

        var vg = Get<Vignette>();
        vg.intensity.Override(0.24f);
        vg.smoothness.Override(0.45f);
        vg.rounded.Override(false);

        EditorUtility.SetDirty(p);

        // keep linear and exponential-squared fog in the build (DayNight sets exponential-squared at run time)
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        so.FindProperty("m_FogStripping").intValue = 1;
        so.FindProperty("m_FogKeepLinear").boolValue = true;
        so.FindProperty("m_FogKeepExp").boolValue = false;
        so.FindProperty("m_FogKeepExp2").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        // the pipeline asset's defaults (GameSettings overrides them per preset on the phone)
        if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.shadowDistance = 70f;
            urp.shadowCascadeCount = 2;
            urp.cascade2Split = 0.3f;
            urp.mainLightShadowmapResolution = 2048;
            // a little more bias: soft shadows over 55-90 m had shimmered on the road and the vehicles' panels as they moved
            urp.shadowDepthBias = 1.3f;
            urp.shadowNormalBias = 1.1f;
            var uso = new SerializedObject(urp);
            var soft = uso.FindProperty("m_SoftShadowsSupported"); if (soft != null) soft.boolValue = true;
            var q = uso.FindProperty("m_SoftShadowQuality"); if (q != null) q.intValue = 1;              // low: 4 taps, phone friendly
            var colorGrading = uso.FindProperty("m_ColorGradingMode"); if (colorGrading != null) colorGrading.intValue = 1;   // HDR grading
            var lut = uso.FindProperty("m_ColorGradingLutSize"); if (lut != null) lut.intValue = 32;
            uso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("LOOKDEV: ACES, split toning, bloom, vignette; soft 2-cascade shadows; exp2 fog kept in the build");
    }
}
