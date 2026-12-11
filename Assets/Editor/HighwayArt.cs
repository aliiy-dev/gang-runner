using System;
using UnityEditor;
using UnityEngine;

public static class HighwayArt
{
    const string Folder = "Assets/Resources/Art/";
    const string AsphaltMaterial = Folder + "AsphaltPbr.mat";

    [MenuItem("Highway Heat/Prepare street materials")]
    public static void PrepareMaterials()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit shader not found.");
        Texture2D albedo = Import("asphalt-diff.jpg", TextureImporterType.Default, true);
        Texture2D normals = Import("asphalt-nor_gl.png", TextureImporterType.NormalMap, false);
        Texture2D smoothness = Import("asphalt-smoothness.png", TextureImporterType.Default, false);
        Texture2D occlusion = Import("asphalt-occlusion.png", TextureImporterType.Default, false);

        Material material = AssetDatabase.LoadAssetAtPath<Material>(AsphaltMaterial);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, AsphaltMaterial);
        }

        material.SetColor("_BaseColor", new Color32(225, 228, 232, 255));
        material.SetTexture("_BaseMap", albedo);
        material.SetTexture("_BumpMap", normals);
        material.SetFloat("_BumpScale", 0.65f);
        material.SetTexture("_MetallicGlossMap", smoothness);
        material.SetFloat("_Smoothness", 0.78f);
        material.SetTexture("_OcclusionMap", occlusion);
        material.SetFloat("_OcclusionStrength", 0.55f);
        material.EnableKeyword("_NORMALMAP");
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
    }

    static Texture2D Import(string name, TextureImporterType type, bool srgb)
    {
        string path = Folder + name;
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            throw new InvalidOperationException("Missing asphalt texture " + path);
        if (importer.textureType != type || importer.sRGBTexture != srgb
            || importer.wrapMode != TextureWrapMode.Repeat || importer.maxTextureSize != 1024)
        {
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.maxTextureSize = 1024;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
