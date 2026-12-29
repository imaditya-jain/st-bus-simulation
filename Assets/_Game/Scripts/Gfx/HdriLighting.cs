using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// HDRI lighting: the light of the sky and its mirror image come from photographs of real skies (Resources/Hdri, Poly Haven
/// CC0, brought to size by tools/fetch_hdri.py): night, dusk, sunset, golden hour, day and overcast.
///   Reflections  a small cube of the sky as every surface sees it, from mirror-smooth to rough, mixed from the two
///                photographs nearest the hour, turned so that the photographed sun stands where the game's does and coloured
///                as the game's own sky is. Glass, paint, chrome and wet roads had reflected nothing: no reflection was baked.
///   Ambient      the light from each side of the sky as photographed (warm towards a low sun, blue away from it), at the
///                brightness DayNight sets, so the hours keep the look they were tuned to.
/// The cube is redrawn a small piece a frame, and only when the sky has changed.
/// </summary>
[DefaultExecutionOrder(200)]            // after DayNight has set the hour's colours
public class HdriLighting : MonoBehaviour
{
    [Serializable] class Photo { public string key = "", source = ""; public float sun = 0f; public float[] horizon = null, zenith = null, sh = null; }
    [Serializable] class Photos { public Photo[] skies = null; }

    const int Size = 128, Levels = 7, Pieces = Levels * 6;          // URP reads seven levels of a reflection cube

    static readonly int SkyA = Shader.PropertyToID("_SkyA"), SkyB = Shader.PropertyToID("_SkyB"), Face = Shader.PropertyToID("_EnvFace"), Mix = Shader.PropertyToID("_EnvMix"),
                        Turn = Shader.PropertyToID("_EnvTurn"), TopA = Shader.PropertyToID("_EnvTopA"), TopB = Shader.PropertyToID("_EnvTopB"),
                        LowA = Shader.PropertyToID("_EnvLowA"), LowB = Shader.PropertyToID("_EnvLowB"), Ground = Shader.PropertyToID("_EnvGround"), Haze = Shader.PropertyToID("_EnvHaze");

    // the clear skies by the height of the sun they stand for (degrees), and the overcast one
    static readonly (string key, float el)[] Clear = { ("night", -10f), ("dusk", -4f), ("sunset", 2f), ("golden", 12f), ("day", 32f) };

    Photo[] photos;
    readonly Texture2D[] pictures = new Texture2D[2];
    int skyA = -1, skyB = -1, wantA = -1, wantB = -1;
    bool loading;

    RenderTexture cube;
    Material mat;
    CommandBuffer cmd;
    MaterialPropertyBlock block;
    int piece = Pieces;                 // the next piece of the cube to draw; Pieces: it is up to date
    Vector4 drawnFor = new Vector4(999f, 0f, 0f, 0f);

    // the sky now
    Vector3 toSun = Vector3.forward;
    float elevation = 45f, rain, shade, mix;
    bool flat;                          // the scene is lit by one ambient colour (the menu), not DayNight's three
    Color zenith, horizon, ground, haze;
    Color triSky, triSide, triGround;   // the ambient colours DayNight sets
    Color lastSky, lastSide, lastGround; float lastMix = -1f, lastTurn;

    void Start()
    {
        mat = Gfx.Material("EnvBlend");
        var list = Resources.Load<TextAsset>("Hdri/hdri");
        photos = list != null ? JsonUtility.FromJson<Photos>(list.text).skies : null;
        if (mat == null || photos == null || photos.Length == 0 || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) { enabled = false; return; }
        cube = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        { name = "SkyReflection", dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear };
        cube.Create();
        cmd = new CommandBuffer { name = "Sky reflection" };
        block = new MaterialPropertyBlock();
        flat = RenderSettings.ambientMode == AmbientMode.Flat;            // before Ambient() below makes it our own
        // the menu's sun has no DayNight to set it: chosen as a display value, as true light it needs the strength of the drive's
        if (flat && RenderSettings.sun != null && QualitySettings.activeColorSpace == ColorSpace.Linear) RenderSettings.sun.intensity *= 1.6f;
        Look();
        Choose();
        skyA = wantA; skyB = wantB;
        pictures[0] = Load(skyA); pictures[1] = Load(skyB);
        if (pictures[0] == null || pictures[1] == null) { enabled = false; return; }
        StartPiece();
        while (piece < Pieces) Draw(6);                                  // the first one whole, before the first frame
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = cube;
        Ambient(true);
    }

    void OnDestroy()
    {
        if (cube != null)
        {
            if (RenderSettings.customReflectionTexture == cube) { RenderSettings.customReflectionTexture = null; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox; }
            cube.Release(); Destroy(cube);
        }
        cmd?.Release();
    }

    Texture2D Load(int i) => i < 0 ? null : Resources.Load<Texture2D>("Hdri/" + photos[i].key);

    int Index(string key) { for (int i = 0; i < photos.Length; i++) if (photos[i].key == key) return i; return 0; }

    /// <summary>The sky as the game draws it at this moment.</summary>
    void Look()
    {
        var sun = RenderSettings.sun;
        if (sun != null) toSun = -sun.transform.forward;
        elevation = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
        rain = WeatherSystem.Intensity; shade = DayNight.Shade;
        var sky = RenderSettings.skybox;
        if (sky != null && sky.HasProperty("_Zenith"))
        {
            zenith = sky.GetColor("_Zenith");
            horizon = Color.Lerp(sky.GetColor("_Horizon"), sky.GetColor("_HorizonSun"), 0.4f);
            ground = sky.GetColor("_Ground");
        }
        else { zenith = new Color(0.2f, 0.42f, 0.8f); horizon = new Color(0.7f, 0.79f, 0.9f); ground = new Color(0.36f, 0.33f, 0.29f); }
        haze = RenderSettings.fog ? RenderSettings.fogColor : horizon;
        if (RenderSettings.ambientMode == AmbientMode.Skybox) { triSky = zenith * 0.9f; triSide = horizon * 0.75f; triGround = ground * 0.8f; }     // the menu
        else if (flat) { triSky = RenderSettings.ambientSkyColor; triSide = triSky * 0.92f; triGround = triSky * new Color(0.62f, 0.56f, 0.5f); }           // the menu: one colour from everywhere; the other two are unused leftovers
        else { triSky = RenderSettings.ambientSkyColor; triSide = RenderSettings.ambientEquatorColor; triGround = RenderSettings.ambientGroundColor; }
    }

    /// <summary>The two photographs nearest this moment and how much of the second; in rain the second is the overcast sky.</summary>
    void Choose()
    {
        int k = 0;
        while (k < Clear.Length - 2 && elevation > Clear[k + 1].el) k++;
        float t = Mathf.InverseLerp(Clear[k].el, Clear[k + 1].el, elevation);
        if (rain > 0.12f) { wantA = Index(Clear[t < 0.5f ? k : k + 1].key); wantB = Index("overcast"); mix = Gfx.Smooth(0.1f, 0.6f, rain); }
        else { wantA = Index(Clear[k].key); wantB = Index(Clear[k + 1].key); mix = Mathf.SmoothStep(0f, 1f, t); }
    }

    IEnumerator Fetch(int a, int b)
    {
        loading = true;
        var ra = Resources.LoadAsync<Texture2D>("Hdri/" + photos[a].key);
        yield return ra;
        var rb = Resources.LoadAsync<Texture2D>("Hdri/" + photos[b].key);
        yield return rb;
        loading = false;
        if (ra.asset == null || rb.asset == null) yield break;
        Texture2D oldA = pictures[0], oldB = pictures[1];
        pictures[0] = (Texture2D)ra.asset; pictures[1] = (Texture2D)rb.asset;
        skyA = a; skyB = b;
        if (oldA != pictures[0] && oldA != pictures[1]) Resources.UnloadAsset(oldA);
        if (oldB != oldA && oldB != pictures[0] && oldB != pictures[1]) Resources.UnloadAsset(oldB);
        StartPiece();
    }

    void LateUpdate()
    {
        Look();
        Choose();
        if ((wantA != skyA || wantB != skyB) && !loading) StartCoroutine(Fetch(wantA, wantB));
        if (piece >= Pieces)
        {
            // again when the sky has moved on: a quarter of a degree of sun, a change of weather, a tunnel, lightning
            var now = new Vector4(elevation * 4f, rain * 25f, shade * 10f, DayNight.Flash * 4f);
            if ((now - drawnFor).sqrMagnitude > 1f) StartPiece();
        }
        if (piece < Pieces) Draw(piece < 6 ? 1 : 2);
        RenderSettings.reflectionIntensity = Mathf.Lerp(1f, 0.12f, shade) * (1f + DayNight.Flash);
        Ambient(false);
    }

    // ------------------------------------------------------------------ the reflection

    void StartPiece()
    {
        piece = 0;
        drawnFor = new Vector4(elevation * 4f, rain * 25f, shade * 10f, DayNight.Flash * 4f);
        block.Clear();
        block.SetTexture(SkyA, pictures[0]); block.SetTexture(SkyB, pictures[1]);
        bool pair = wantA == skyA && wantB == skyB;
        block.SetVector(Mix, new Vector4(pair ? mix : 0.5f, 1f, Mathf.Lerp(0.055f, 0.08f, rain), Mathf.Lerp(0.45f, 0.95f, rain)));
        float az = Mathf.Atan2(toSun.x, toSun.z);
        block.SetVector(Turn, new Vector4(Mathf.Cos(az), Mathf.Sin(az), Mathf.Cos(az), Mathf.Sin(az)));
        block.SetVector(TopA, Tint(zenith, photos[skyA].zenith)); block.SetVector(LowA, Tint(horizon, photos[skyA].horizon));
        block.SetVector(TopB, Tint(zenith, photos[skyB].zenith)); block.SetVector(LowB, Tint(horizon, photos[skyB].horizon));
        block.SetVector(Ground, (Vector4)Gfx.Light(ground)); block.SetVector(Haze, (Vector4)Gfx.Light(haze));
    }

    /// <summary>What turns the photograph's own colour there into the game's.</summary>
    static Vector4 Tint(Color want, float[] photo)
    {
        var c = Gfx.Light(want);
        return new Vector4(c.r / Mathf.Max(0.05f, photo[0]), c.g / Mathf.Max(0.05f, photo[1]), c.b / Mathf.Max(0.05f, photo[2]), 1f);
    }

    void Draw(int count)
    {
        cmd.Clear();
        for (; count > 0 && piece < Pieces; count--, piece++)
        {
            int level = piece / 6, face = piece % 6, size = Size >> level;
            // the roughness URP looks up this level for (the inverse of its PerceptualRoughnessToMipmapLevel)
            float rough = Mathf.Clamp01(1.7f / 1.4f - Mathf.Sqrt(Mathf.Max(0f, 2.89f / 1.96f - 2.8f / 1.96f * level / 6f)));
            block.SetVector(Face, new Vector4(face, size, rough, level < 2 ? 24 : 40));
            cmd.SetRenderTarget(new RenderTargetIdentifier(cube, level, (CubemapFace)face), RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            cmd.SetViewport(new Rect(0f, 0f, size, size));
            cmd.DrawProcedural(Matrix4x4.identity, mat, 0, MeshTopology.Triangles, 3, 1, block);
        }
        Graphics.ExecuteCommandBuffer(cmd);
    }

    // ------------------------------------------------------------------ the ambient light

    void Ambient(bool first)
    {
        float turn = Mathf.Atan2(toSun.x, toSun.z);
        if (!first && triSky == lastSky && triSide == lastSide && triGround == lastGround && Mathf.Abs(mix - lastMix) < 0.004f && Mathf.Abs(turn - lastTurn) < 0.01f) return;
        lastSky = triSky; lastSide = triSide; lastGround = triGround; lastMix = mix; lastTurn = turn;
        // by day most of the photograph's way of lighting, at night little (the towns' own light has no direction), in a
        // tunnel none
        float share = Mathf.Lerp(0.3f, 0.75f, Gfx.Smooth(-8f, 6f, elevation)) * (1f - shade);
        Color s = Gfx.Light(triSky), e = Gfx.Light(triSide), g = Gfx.Light(triGround);
        var sh = new SphericalHarmonicsL2();
        float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn), cos2 = Mathf.Cos(2f * turn), sin2 = Mathf.Sin(2f * turn);
        bool pair = wantA == skyA && wantB == skyB;
        float t = pair ? mix : 0.5f;
        for (int c = 0; c < 3; c++)
        {
            // DayNight's three colours as Unity turns them into light: e at the sides, s above, g below
            float q = (s[c] + g[c]) * 0.5f - e[c];
            float t0 = e[c] + q / 3f, t1 = (s[c] - g[c]) * 0.5f, t6 = -q / 6f, t8 = -q / 2f;
            // the photographed sky, turned to the sun, over ground of DayNight's colour
            float H(int k) => Mathf.Lerp(photos[skyA].sh[c * 9 + k], photos[skyB].sh[c * 9 + k], t);
            float x = H(3) * cos + H(2) * sin, z = -H(3) * sin + H(2) * cos;
            float xy = H(4) * cos + H(5) * sin, yz = -H(4) * sin + H(5) * cos;
            float d = (3f * H(6) - H(8)) * 0.5f, both = H(6) + H(8);
            float d2 = d * cos2 - H(7) * sin2 * 0.5f, xz = 2f * d * sin2 + H(7) * cos2;
            float h6 = (2f * d2 + both) * 0.25f, h8 = both - h6;
            float k0 = Mathf.Max(t0 * 0.3f, t0 - g[c] * 0.5f) / Mathf.Max(0.02f, H(0));       // as bright, all round, as DayNight has it
            sh[c, 0] = t0;
            sh[c, 1] = Mathf.Lerp(t1, H(1) * k0 - g[c] * 0.5f, share);
            sh[c, 2] = z * k0 * share;
            sh[c, 3] = x * k0 * share;
            sh[c, 4] = xy * k0 * share;
            sh[c, 5] = yz * k0 * share;
            sh[c, 6] = Mathf.Lerp(t6, h6 * k0, share);
            sh[c, 7] = xz * k0 * share;
            sh[c, 8] = Mathf.Lerp(t8, h8 * k0, share);
        }
        // the sky's colours were chosen as display values; as true light (Linear colour) they are weaker than a real sky is
        // beside its sun: shadows would be black holes
        if (QualitySettings.activeColorSpace == ColorSpace.Linear)
        {
            // a dark display colour turned into light keeps only its strongest part (dusk's lilac became violet ink): part of
            // the way back to grey while the sun is down, and brighter in the blue hour, when the whole sky still glows
            float down = 1f - Gfx.Smooth(-3f, 5f, elevation), dusk = Gfx.Smooth(-14f, -6f, elevation) * down;
            float much = Mathf.Lerp(4.2f, 2.1f, Gfx.Smooth(-10f, 3f, elevation)) + 6f * dusk;
            for (int k = 0; k < 9; k++)
            {
                float grey = sh[0, k] * 0.3f + sh[1, k] * 0.55f + sh[2, k] * 0.15f;
                for (int c = 0; c < 3; c++) sh[c, k] = Mathf.Lerp(sh[c, k], grey, 0.7f * down) * much;
            }
        }
        RenderSettings.ambientMode = AmbientMode.Custom;
        RenderSettings.ambientProbe = sh;
    }
}
