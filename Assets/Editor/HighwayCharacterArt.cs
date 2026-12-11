using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class HighwayCharacterArt
{
    const string Folder = "Assets/Resources/Characters";
    static readonly string[] Actors = { "rook", "jade", "nova" };
    static readonly string[] Required = { "idle", "run", "jump", "land", "slide", "fly", "fall" };

    [MenuItem("Highway Heat/Prepare runner models")]
    public static void Prepare()
    {
        foreach (string name in Actors)
        {
            string path = $"{Folder}/{name}.fbx";
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException("Missing runner model " + path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.optimizeGameObjects = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            importer = (ModelImporter)AssetImporter.GetAtPath(path);
            MapMaterials(importer, name);
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                string original = clip.name;
                int separator = original.LastIndexOf('|');
                string part = separator < 0 ? original : original.Substring(separator + 1);
                foreach (string state in Required)
                {
                    if (!part.StartsWith(state, StringComparison.OrdinalIgnoreCase)) continue;
                    clip.name = state;
                    clip.loopTime = state != "land" && state != "fall";
                    break;
                }
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            AnimationClip[] animations = Array.ConvertAll(Array.FindAll(AssetDatabase.LoadAllAssetsAtPath(path), a => a is AnimationClip), a => (AnimationClip)a);
            foreach (string clip in Required)
                if (!Array.Exists(animations, a => a.name == clip))
                    throw new InvalidOperationException($"Missing {name}/{clip}. Available: {string.Join(", ", Array.ConvertAll(animations, a => a.name))}");
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            SkinnedMeshRenderer[] renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (renderers.Length < 5)
                throw new InvalidOperationException($"{name} is missing one or more skinned meshes");
            foreach (SkinnedMeshRenderer mesh in renderers)
                foreach (Material material in mesh.sharedMaterials)
                    if (material == null || !AssetDatabase.GetAssetPath(material).StartsWith("Assets/CharacterMaterials/"))
                        throw new InvalidOperationException($"{name}/{mesh.name} did not receive the authored material");
            Debug.Log($"[Highway character] {name}: {animations.Length} imported clips, {renderers.Length} skinned meshes");
        }
        AssetDatabase.SaveAssets();
    }

    [Serializable]
    sealed class SurfaceList
    {
        public Surface[] materials;
    }

    [Serializable]
    sealed class Surface
    {
        public string source, albedo, normal;
        public bool cutout, doubleSided;
        public float roughness;
        public float[] color;
    }

    static void MapMaterials(ModelImporter importer, string name)
    {
        string folder = "Assets/CharacterMaterials/" + name;
        TextAsset manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/manifest.json");
        if (manifest == null) throw new InvalidOperationException("Missing character material manifest: " + name);
        SurfaceList surfaces = JsonUtility.FromJson<SurfaceList>(manifest.text);
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) throw new InvalidOperationException("Missing URP Lit shader.");
        for (int i = 0; i < surfaces.materials.Length; i++)
        {
            Surface surface = surfaces.materials[i];
            string materialPath = $"{folder}/{i}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(lit) { name = surface.source };
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetColor("_BaseColor", new Color(surface.color[0], surface.color[1], surface.color[2], surface.color[3]));
            material.SetTexture("_BaseMap", ImportTexture(folder, surface.albedo, false));
            Texture2D normal = ImportTexture(folder, surface.normal, true);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 0.6f);
                material.EnableKeyword("_NORMALMAP");
            }
            material.SetFloat("_Smoothness", 1f - surface.roughness);
            material.SetFloat("_Cull", surface.doubleSided ? (int)CullMode.Off : (int)CullMode.Back);
            if (surface.cutout)
            {
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", 0.45f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType", "TransparentCutout");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), surface.source), material);
            EditorUtility.SetDirty(material);
        }
    }

    static Texture2D ImportTexture(string folder, string file, bool normal)
    {
        if (string.IsNullOrEmpty(file)) return null;
        string path = folder + "/" + file;
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
            throw new InvalidOperationException("Missing character texture: " + path);
        var expected = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != expected || importer.maxTextureSize != 1024)
        {
            importer.textureType = expected;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
