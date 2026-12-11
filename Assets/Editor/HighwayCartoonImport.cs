using UnityEditor;

// Import rules for the CC0 Kenney cartoon kits used by the street and traffic.
sealed class HighwayCartoonImport : AssetPostprocessor
{
    static bool IsCartoonModel(string path) =>
        path.StartsWith("Assets/Resources/City/") || path.StartsWith("Assets/Resources/Vehicles/Kenney/");

    void OnPreprocessModel()
    {
        if (!IsCartoonModel(assetPath)) return;
        var importer = (ModelImporter)assetImporter;
        // Street buildings are merged into per-section meshes at runtime, which needs CPU-readable geometry.
        importer.isReadable = assetPath.StartsWith("Assets/Resources/City/");
        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
    }

    // Gang Runner logo and launcher icon: keep the original size and a clean alpha edge.
    void OnPreprocessTexture()
    {
        if (!assetPath.EndsWith("GangRunnerLogo.png") && !assetPath.EndsWith("GangRunnerIcon.png")) return;
        var importer = (TextureImporter)assetImporter;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
    }
}
