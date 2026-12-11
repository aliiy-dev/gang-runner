using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HighwayHeat
{
    // Cartoon art direction: toon shaders, curved-world globals and the bright street palette.
    static class HighwayStyle
    {
        static readonly int CurveOrigin = Shader.PropertyToID("_HHCurveOrigin");
        static readonly int CurveParams = Shader.PropertyToID("_HHCurve");
        static readonly Dictionary<Material, Material> converted = new();
        static Func<bool> curveEnabled;
        static bool installed;

        // Downward bend per squared metre beyond the flat radius around the camera.
        public const float CurveStrength = 0.0016f;
        public const float FlatRadius = 9f;

        public static Shader Toon { get; private set; }
        public static Shader Outlined { get; private set; }
        public static bool Ready => Toon != null && Outlined != null;

        public static Shader Load(Shader fallback)
        {
            Toon = Resources.Load<Shader>("Art/HighwayToon");
            Outlined = Resources.Load<Shader>("Art/HighwayToonOutlined");
            if (Toon != null && !Toon.isSupported) Toon = null;
            if (Outlined != null && !Outlined.isSupported) Outlined = null;
            return Ready ? Toon : fallback;
        }

        public static void InstallCurve(Func<bool> enabled)
        {
            curveEnabled = enabled;
            Shader.SetGlobalVector(CurveParams, Vector4.zero);
            if (installed) return;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            installed = true;
        }

        public static void Uninstall()
        {
            if (!installed) return;
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            installed = false;
            Shader.SetGlobalVector(CurveParams, Vector4.zero);
        }

        static void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            bool curve = Ready && (curveEnabled == null || curveEnabled());
            Shader.SetGlobalVector(CurveOrigin, camera.transform.position);
            Shader.SetGlobalVector(CurveParams, new Vector4(curve ? CurveStrength : 0f, FlatRadius, 0f, 0f));
        }

        // Gives a material made with the toon shader an ink outline (characters, vehicles, pickups).
        public static Material Outline(Material material, float width = 0.35f, float darkness = 0.22f)
        {
            if (!Ready || material == null) return material;
            material.shader = Outlined;
            material.SetFloat("_OutlineWidth", width);
            material.SetColor("_OutlineColor", new Color(darkness, darkness * 0.82f, darkness * 1.2f, 1f));
            return material;
        }

        // Converts an imported (Lit / Standard / FBX default) material to the cartoon look, once per source.
        public static Material Cartoon(Material source, Shader fallback, float saturation = 1.25f, bool outline = true,
            float rim = 0.35f)
        {
            if (source == null) return null;
            if (converted.TryGetValue(source, out Material cached) && cached != null) return cached;
            Shader shader = Ready ? (outline ? Outlined : Toon) : fallback;
            Color color = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            Texture texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
            if (texture == null && source.HasProperty("_MainTex")) texture = source.GetTexture("_MainTex");
            Vector2 tiling = Vector2.one, offset = Vector2.zero;
            if (texture != null && source.HasProperty("_BaseMap"))
            {
                tiling = source.GetTextureScale("_BaseMap");
                offset = source.GetTextureOffset("_BaseMap");
            }

            var material = new Material(shader) { name = source.name + " (cartoon)" };
            material.SetColor("_BaseColor", Saturate(color, saturation));
            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", tiling);
                material.SetTextureOffset("_BaseMap", offset);
            }
            float gloss = source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") : 0.3f;
            material.SetFloat("_Smoothness", Mathf.Clamp(gloss, 0.1f, 0.7f));
            material.SetFloat("_RimStrength", rim);
            bool clipped = source.IsKeywordEnabled("_ALPHATEST_ON")
                || (source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > 0.5f);
            if (clipped)
            {
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.45f);
                material.renderQueue = (int)RenderQueue.AlphaTest;
                material.SetFloat("_OutlineWidth", 0f);
            }
            if (source.HasProperty("_Cull")) material.SetFloat("_Cull", source.GetFloat("_Cull"));
            if (source.IsKeywordEnabled("_EMISSION") && source.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
            if (outline && !clipped) Outline(material);
            converted[source] = material;
            return material;
        }

        public static Color Saturate(Color color, float amount)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            Color result = Color.HSVToRGB(h, Mathf.Clamp01(s * amount), Mathf.Clamp01(v * Mathf.Lerp(1f, 1.08f, amount - 1f)));
            result.a = color.a;
            return result;
        }
    }
}
