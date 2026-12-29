using UnityEditor;

/// <summary>
/// Import settings for the art made by tools/make_art.py: sign boards and the town atlas get mipmaps and anisotropic
/// filtering (readable at an angle from the road), the menu maps are UI images (no mipmaps, full size),
/// destination boards are small LED textures loaded at run time.
/// </summary>
public class ArtImport : AssetPostprocessor
{
    /// <summary>Long recordings (stand adverts, vendor calls): kept compressed in memory, mono, Vorbis; short effects stay as they are.</summary>
    void OnPreprocessAudio()
    {
        string p = assetPath.Replace('\\', '/');
        // the vehicle sounds cut by tools/make_sounds.py (engine layers, traffic engines, horns, air, doors...): short, played
        // with changing pitch and many at once, so decompressed when loaded (no decoding while playing); Vorbis in the package
        if (p.StartsWith("Assets/_Game/Resources/Audio/") && p.IndexOf('/', "Assets/_Game/Resources/Audio/".Length) < 0)
        {
            var vi = (AudioImporter)assetImporter;
            vi.forceToMono = true;
            vi.loadInBackground = false;
            var vs = vi.defaultSampleSettings;
            vs.loadType = UnityEngine.AudioClipLoadType.DecompressOnLoad;
            vs.compressionFormat = UnityEngine.AudioCompressionFormat.Vorbis;
            vs.quality = 0.75f;
            vs.preloadAudioData = true;
            vs.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            vi.defaultSampleSettings = vs;
            return;
        }
        if (!p.StartsWith("Assets/_Game/Resources/Audio/Ads/") && !p.StartsWith("Assets/_Game/Resources/Audio/Vendors/")) return;
        var ai = (AudioImporter)assetImporter;
        ai.forceToMono = true;
        ai.loadInBackground = false;                       // loaded with the scene: an advert must play the moment it is called
        var st = ai.defaultSampleSettings;
        st.loadType = UnityEngine.AudioClipLoadType.CompressedInMemory;
        st.compressionFormat = UnityEngine.AudioCompressionFormat.Vorbis;
        st.quality = 0.6f;
        ai.defaultSampleSettings = st;
    }

    void OnPreprocessTexture()
    {
        var ti = (TextureImporter)assetImporter;
        string p = assetPath.Replace('\\', '/');
        if (p.StartsWith("Assets/_Game/Art/Signs/"))
        {
            ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 1024;
        }
        else if (p.StartsWith("Assets/_Game/Art/Town/"))
        {
            // the atlas and the sign sheets are clamped; the wall pictures and the roof tile repeat over a whole wall or roof
            // (clamped, a side wall had shown its windows once, in a corner, and smeared plaster on the rest)
            string fn = System.IO.Path.GetFileName(p);
            bool tiles = fn.StartsWith("wall_tile_") || fn.StartsWith("roof_tile");
            ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.wrapMode = tiles ? UnityEngine.TextureWrapMode.Repeat : UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 2048;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
        }
        else if (p.StartsWith("Assets/_Game/Art/Boards/"))
        {
            ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 4096;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
        }
        else if (p.StartsWith("Assets/_Game/Art/Vegetation/"))
        {
            ti.mipmapEnabled = true; ti.alphaIsTransparency = true; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 512;
            ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.42f;
            // grass-mode terrain details are packed into an atlas at run time, which needs the pixels on the CPU
            // ("Read/Write is disabled on the Texture referenced by the Terrain Detail Prototype")
            if (System.IO.Path.GetFileNameWithoutExtension(p).StartsWith("grass")) ti.isReadable = true;
        }
        else if (p.StartsWith("Assets/_Game/Resources/Icons/"))
        {
            ti.mipmapEnabled = false; ti.alphaIsTransparency = true; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            ti.maxTextureSize = System.IO.Path.GetFileName(p).StartsWith("gear_") ? 512 : 128;      // the gearbox is big on screen
            ti.textureCompression = TextureImporterCompression.Uncompressed;
        }
        else if (p.StartsWith("Assets/_Game/Resources/Dash/") || p.StartsWith("Assets/_Game/Resources/UI/") || p.StartsWith("Assets/_Game/Resources/Marathi/"))
        {
            // dashboard hardware, theme art and baked Marathi lettering: crisp, no mip maps, high-quality compression
            ti.mipmapEnabled = false; ti.alphaIsTransparency = true; ti.maxTextureSize = 1024;
            ti.wrapMode = System.IO.Path.GetFileName(p).StartsWith("tile_") ? UnityEngine.TextureWrapMode.Repeat : UnityEngine.TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.npotScale = TextureImporterNPOTScale.None;
        }
        else if (p.StartsWith("Assets/_Game/Art/Sky/"))
        {
            ti.mipmapEnabled = true; ti.wrapMode = UnityEngine.TextureWrapMode.Repeat; ti.sRGBTexture = false; ti.maxTextureSize = 256;
        }
        else if (p.StartsWith("Assets/_Game/Resources/Map/"))
        {
            ti.mipmapEnabled = false; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
        else if (p.StartsWith("Assets/_Game/Resources/DestBoards/"))
        {
            ti.mipmapEnabled = true; ti.wrapMode = UnityEngine.TextureWrapMode.Clamp; ti.maxTextureSize = 512; ti.anisoLevel = 4;
        }
    }
}
