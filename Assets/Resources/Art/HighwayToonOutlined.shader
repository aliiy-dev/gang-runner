Shader "Highway Heat/Toon Outlined"
{
    // Same cartoon surface plus an inverted-hull outline; used for runners, vehicles and pickups.
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _ShadowTint ("Shade tint", Color) = (0.8, 0.82, 0.94, 1)
        _OutlineColor ("Outline (x base color)", Color) = (0.22, 0.18, 0.26, 1)
        _Smoothness ("Gloss", Range(0, 1)) = 0.3
        _Metallic ("Metallic (unused)", Range(0, 1)) = 0
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _RimStrength ("Rim", Range(0, 1)) = 0.35
        _OutlineWidth ("Outline width", Range(0, 2)) = 0.35
        _BumpScale ("Bump scale (unused)", Float) = 1
        _OcclusionStrength ("Occlusion (unused)", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HHToonVertex
            #pragma fragment HHToonFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "HighwayToonCore.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ToonOutline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HHOutlineVertex
            #pragma fragment HHOutlineFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "HighwayToonCore.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HHShadowVertex
            #pragma fragment HHNullFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "HighwayToonCore.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HHDepthVertex
            #pragma fragment HHNullFragment
            #pragma multi_compile_instancing
            #include "HighwayToonCore.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
}
