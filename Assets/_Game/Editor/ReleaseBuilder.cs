using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Day 12 menus:
///   18. Release: check everything      - a list of what is ready and what is missing for a Google Play release
///   19. Release: build signed AAB      - the file you upload to Google Play (internal testing)
///   19b. Release: build signed APK     - same signing, installs directly on a phone to test the release build
///   20. Generate placeholder icon and store pictures
/// Passwords are never stored in the project: the keystore path and passwords come from environment variables
///   STBUS_KEYSTORE_PATH, STBUS_KEYSTORE_PASS, STBUS_KEY_ALIAS, STBUS_KEY_PASS
/// (set them in the shell you start Unity from; see docs/RELEASE.md).
/// </summary>
public static class ReleaseBuilder
{
    const string KsPath = "STBUS_KEYSTORE_PATH", KsPass = "STBUS_KEYSTORE_PASS", KeyAlias = "STBUS_KEY_ALIAS", KeyPass = "STBUS_KEY_PASS";

    // ------------------------------------------------------------------ 18. check

    [MenuItem("ST Bus Sim/18. Release: check everything")]
    static void CheckMenu()
    {
        bool ok = Preflight(false, out string report);
        if (ok) Debug.Log(report); else Debug.LogWarning(report);
    }

    /// <summary>Returns false if something blocks a release build. Warnings do not block.</summary>
    static bool Preflight(bool needKeystore, out string report)
    {
        var sb = new StringBuilder("RELEASE CHECK\n");
        int fails = 0, warns = 0;
        void Pass(string m) => sb.AppendLine("  PASS  " + m);
        void Warn(string m) { sb.AppendLine("  WARN  " + m); warns++; }
        void Fail(string m) { sb.AppendLine("  FAIL  " + m); fails++; }

        var cfg = ReleaseConfig.Load();
        if (cfg.ValidId) Pass($"application id {cfg.applicationId}"); else Fail($"application id '{cfg.applicationId}' is not valid (lower case, dots, like com.yourname.stbussim)");
        if (cfg.applicationId == ReleaseConfig.PlaceholderId) Warn("application id is still the placeholder com.stbussim.game. It can NEVER be changed after the first upload to Google Play: pick yours in release_config.json first.");
        if (cfg.companyName == ReleaseConfig.PlaceholderCompany) Warn("company name is the placeholder 'YourName' (release_config.json)");
        Pass($"version {cfg.versionName}, version code {PlayerSettings.Android.bundleVersionCode} (goes up by 1 on every release build)");

        // scenes
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
        if (scenes.Count >= 3 && scenes[0].EndsWith("Boot.unity") && scenes[1].EndsWith("MainMenu.unity")) Pass($"build list: {string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))}");
        else Fail("build list must start with Boot and MainMenu, then at least one World scene (run menu 10 and the route menus)");
        foreach (var r in BusCatalog.Routes.Where(r => r.available))
        {
            string p = $"Assets/_Game/Scenes/{r.scene}.unity";
            if (!scenes.Contains(p)) Fail($"route '{r.name}' is in the menu but its scene {r.scene} is not in the build list");
        }

        // build settings
        if (EditorUserBuildSettings.development) Warn("Development Build is ON in Build Settings (menu 19 turns it off for the release)");
        if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP) Pass("IL2CPP"); else Fail("Android scripting backend must be IL2CPP");
        if ((PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0) Pass("ARM64 included (Google Play requires 64-bit)"); else Fail("ARM64 is off");
        if (PlayerSettings.Android.minSdkVersion >= AndroidSdkVersions.AndroidApiLevel26) Pass("minimum Android 8.0 (API 26)"); else Warn("minimum Android version is below 8.0");
        Pass("target API: " + PlayerSettings.Android.targetSdkVersion + " (Auto = newest SDK installed; check Google's current minimum target on developer.android.com/google/play/requirements/target-sdk)");
        if (UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline == null) Fail("no URP pipeline asset assigned (menu 9): the game would render pink");

        // credits
        string credits = "Assets/_Game/Resources/credits.txt";
        if (File.Exists(credits) && new FileInfo(credits).Length > 50) Pass("in-game credits text exists (rebuilt on release)"); else Warn("credits.txt missing: menu 10 or the release build creates it");
        int creditRows = File.Exists("CREDITS.md") ? File.ReadAllLines("CREDITS.md").Count(l => l.TrimStart().StartsWith("|") && !l.Contains("---") && !l.Contains("| Asset |")) : 0;
        bool usesThirdParty = Directory.Exists("Assets/_Game/Textures/PolyHaven") && Directory.GetFiles("Assets/_Game/Textures/PolyHaven").Any(f => !f.EndsWith(".meta"))
                              || Directory.Exists("Assets/_Game/Resources/Audio") && Directory.GetFiles("Assets/_Game/Resources/Audio").Any(f => !f.EndsWith(".meta"))
                              || Directory.Exists("Assets/_Game/Resources/Traffic") && Directory.GetFiles("Assets/_Game/Resources/Traffic").Any(f => !f.EndsWith(".meta"))
                              || Directory.Exists("Assets/_Game/Models/Passengers/Characters") && Directory.GetFiles("Assets/_Game/Models/Passengers/Characters").Any(f => !f.EndsWith(".meta"));
        if (usesThirdParty && creditRows == 0) Fail("third-party files are in the project but CREDITS.md lists none: every asset, its author, source and licence must be listed");
        else Pass($"CREDITS.md rows: {creditRows}" + (usesThirdParty ? "" : " (no third-party assets found in the project)"));

        // store files
        foreach (var f in new[] { "docs/PRIVACY_POLICY.md", "docs/STORE_LISTING.md", "docs/RELEASE.md" })
            if (File.Exists(f)) Pass("document " + f); else Warn("missing " + f);
        if (File.Exists("store/icon_512.png") && File.Exists("store/feature_graphic_1024x500.png")) Pass("store pictures exist (placeholders from menu 20 are fine for internal testing, replace them before production)");
        else Warn("no store pictures yet (menu 20 makes placeholders)");
        if (PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Application).Any(t => t != null)) Pass("app icon set"); else Warn("no app icon set (menu 20 makes a placeholder); Unity's default icon would be shown");

        // signing
        string ks = Environment.GetEnvironmentVariable(KsPath);
        bool haveKs = !string.IsNullOrEmpty(ks) && File.Exists(ks)
                      && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(KsPass))
                      && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(KeyAlias))
                      && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(KeyPass));
        if (haveKs) Pass("signing: keystore and passwords found in environment variables");
        else if (needKeystore) Fail($"signing: set {KsPath} (an existing file), {KsPass}, {KeyAlias}, {KeyPass} in the shell you start Unity from (docs/RELEASE.md step 1)");
        else Warn($"signing not ready: {KsPath} / {KsPass} / {KeyAlias} / {KeyPass} are not all set (needed for menus 19 and 19b)");

        sb.AppendLine(fails == 0 ? $"\nREADY TO BUILD ({warns} warning(s))" : $"\n{fails} PROBLEM(S) TO FIX FIRST ({warns} warning(s))");
        report = sb.ToString();
        return fails == 0;
    }

    // ------------------------------------------------------------------ 19. build

    [MenuItem("ST Bus Sim/19. Release: build signed AAB (Google Play)")]
    static void BuildAab() => Build(true);

    [MenuItem("ST Bus Sim/19b. Release: build signed APK (test on your phone)")]
    static void BuildApk() => Build(false);

    static void Build(bool bundle)
    {
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var cfg = ReleaseConfig.Load();
        if (!Preflight(true, out string report)) { Debug.LogError(report); return; }
        Debug.Log(report);
        if (cfg.IsPlaceholder && bundle &&
            !EditorUtility.DisplayDialog("Placeholder name", $"The application id is {cfg.applicationId} and the company is '{cfg.companyName}'.\n\nThe application id cannot be changed after the first upload to Google Play. Build anyway?", "Build anyway", "Cancel"))
            return;

        Day7Setup.WriteCredits();
        AssetDatabase.Refresh();
        Day1Setup.AndroidSettings();                            // identity, IL2CPP, ARM64, landscape from release_config.json

        int previousCode = PlayerPrefsCode();
        PlayerSettings.Android.bundleVersionCode = previousCode + 1;
        EditorUserBuildSettings.buildAppBundle = bundle;
        // Google Play limits the base module of a bundle to 200 MB (compressed download). Splitting the application binary
        // moves the game data (scenes, textures, models, sounds) into an install-time Play Asset Delivery pack, which is
        // downloaded with the app but counted separately (several GB allowed), so the game is not limited to 200 MB.
        // A side-loaded test APK keeps everything in one file.
        PlayerSettings.Android.splitApplicationBinary = bundle;
        EditorUserBuildSettings.development = false;
        PlayerSettings.SplashScreen.show = false;               // no Unity logo (allowed on Unity 6)
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = Environment.GetEnvironmentVariable(KsPath);
        PlayerSettings.Android.keystorePass = Environment.GetEnvironmentVariable(KsPass);
        PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable(KeyAlias);
        PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable(KeyPass);

        Directory.CreateDirectory("Builds");
        string file = $"Builds/STBusSim_{cfg.versionName}_{PlayerSettings.Android.bundleVersionCode}{(bundle ? ".aab" : ".apk")}";
        bool succeeded = false;
        try
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.Android,
                locationPathName = file,
                options = BuildOptions.None,
            };
            var summary = BuildPipeline.BuildPlayer(options).summary;
            succeeded = summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            if (succeeded)
            {
                float mb = summary.totalSize / 1048576f;
                Debug.Log($"RELEASE BUILT: {file}  ({mb:0.0} MB, {summary.totalTime.TotalSeconds:0} s, version code {PlayerSettings.Android.bundleVersionCode}).\n" +
                          (bundle ? "Upload this .aab in Play Console > Testing > Internal testing (docs/RELEASE.md step 4)." : $"Install it: adb install -r \"{file}\""));
                if (bundle) Debug.Log("The game data is in the install-time asset pack (Play Asset Delivery), so the 200 MB base-module limit does not cap the game's size.");
            }
            else Debug.LogError($"Build {summary.result} with {summary.totalErrors} error(s). Read the first red error above this message.");
        }
        finally
        {
            if (!succeeded) PlayerSettings.Android.bundleVersionCode = previousCode;       // do not burn a version code on a failed build
            PlayerSettings.Android.splitApplicationBinary = false;                          // development APKs stay in one file
            PlayerSettings.Android.useCustomKeystore = false;                              // keep the keystore path out of the project
            PlayerSettings.Android.keystoreName = "";
            PlayerSettings.Android.keystorePass = "";
            PlayerSettings.Android.keyaliasName = "";
            PlayerSettings.Android.keyaliasPass = "";
        }
    }

    static int PlayerPrefsCode() => Mathf.Max(0, PlayerSettings.Android.bundleVersionCode);

    // ------------------------------------------------------------------ 20. icon and store pictures

    [MenuItem("ST Bus Sim/20. Generate placeholder icon and store pictures")]
    static void GenerateArt()
    {
        Directory.CreateDirectory("store");
        Directory.CreateDirectory("Assets/_Game/Textures");

        var icon = Draw(512, 512, true);
        File.WriteAllBytes("store/icon_512.png", icon.EncodeToPNG());
        File.WriteAllBytes("Assets/_Game/Textures/AppIcon.png", icon.EncodeToPNG());
        var feature = Draw(1024, 500, false);
        File.WriteAllBytes("store/feature_graphic_1024x500.png", feature.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(icon);
        UnityEngine.Object.DestroyImmediate(feature);

        AssetDatabase.ImportAsset("Assets/_Game/Textures/AppIcon.png");
        var importer = (TextureImporter)AssetImporter.GetAtPath("Assets/_Game/Textures/AppIcon.png");
        importer.textureType = TextureImporterType.Default;
        importer.isReadable = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Textures/AppIcon.png");
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Application);   // default icon: Unity makes every Android size from it
        Debug.Log("Placeholder icon set, and store/icon_512.png and store/feature_graphic_1024x500.png written. Replace them with real artwork before production; Google Play needs a 512 x 512 icon and a 1024 x 500 feature graphic for the store page.");
    }

    /// <summary>A simple red bus on a road, drawn per pixel (no fonts or images needed).</summary>
    static Texture2D Draw(int w, int h, bool square)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color[w * h];
        float s = Mathf.Min(w, h);
        float cx = 0.5f * w, cy = (square ? 0.50f : 0.52f) * h;
        float bw = 0.62f * s, bh = 0.26f * s;                    // body size
        if (!square) { bw = 0.52f * s * 1.2f; bh = 0.30f * s * 1.2f; cx = 0.36f * w; }
        float roadY = cy - bh * 0.5f - 0.07f * s;

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float t = y / (float)h;
                var c = Color.Lerp(new Color(0.10f, 0.16f, 0.26f), new Color(0.30f, 0.45f, 0.62f), t);       // sky
                if (y < roadY) c = new Color(0.16f, 0.16f, 0.18f);                                            // road
                if (!square && y < roadY && Mathf.Abs(y - (roadY - 0.09f * s)) < 0.008f * s && (x / (0.06f * s)) % 2 < 1) c = new Color(0.9f, 0.9f, 0.85f);   // lane dashes
                if (!square && y >= roadY && y < roadY + 0.01f * s) c = new Color(0.9f, 0.9f, 0.85f);

                float dx = x - cx, dy = y - cy;
                if (Mathf.Abs(dx) < bw * 0.5f && Mathf.Abs(dy) < bh * 0.5f)
                {
                    c = new Color(0.70f, 0.10f, 0.08f);                                                       // body
                    if (dy < -bh * 0.18f && dy > -bh * 0.40f) c = new Color(0.95f, 0.75f, 0.10f);              // yellow stripe
                    if (dy > bh * 0.05f && dy < bh * 0.38f && Mathf.Abs(dx) < bw * 0.46f && (Mathf.Repeat(dx + bw * 0.5f, bw * 0.13f) > bw * 0.012f))
                        c = new Color(0.10f, 0.16f, 0.22f);                                                    // windows
                }
                foreach (float wx in new[] { -0.30f, 0.30f })                                                  // wheels
                {
                    float wdx = x - (cx + wx * bw), wdy = y - (cy - bh * 0.5f);
                    float r = 0.075f * s;
                    if (wdx * wdx + wdy * wdy < r * r) c = new Color(0.05f, 0.05f, 0.05f);
                    if (wdx * wdx + wdy * wdy < r * r * 0.25f) c = new Color(0.6f, 0.6f, 0.6f);
                }
                px[y * w + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}
