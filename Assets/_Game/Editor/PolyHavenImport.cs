using UnityEditor;

/// <summary>Import settings for the Poly Haven and ambientCG textures: normal maps as normal maps, repeat wrap, 2k for the 2k
/// downloads (1k otherwise).</summary>
public class PolyHavenImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/PolyHaven/") && !assetPath.Contains("/AmbientCG/")) return;
        var importer = (TextureImporter)assetImporter;
        importer.wrapMode = UnityEngine.TextureWrapMode.Repeat;
        importer.maxTextureSize = assetPath.Contains("_2k") ? 2048 : 1024;
        importer.anisoLevel = 4;
        if (assetPath.Contains("_nor_gl")) importer.textureType = TextureImporterType.NormalMap;
    }
}
