#ifndef HIGHWAY_TOON_CORE_INCLUDED
#define HIGHWAY_TOON_CORE_INCLUDED

// Shared code for the Highway Heat cartoon look: curved world, banded lighting, rim and outline.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);

// Every Highway Heat toon shader declares the same per-material block so the SRP batcher can share it.
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor;
    half4 _EmissionColor;
    half4 _ShadowTint;
    half4 _OutlineColor;
    half _Smoothness;
    half _Metallic;
    half _Cutoff;
    half _RimStrength;
    half _OutlineWidth;
    half _BumpScale;
    half _OcclusionStrength;
CBUFFER_END

// Set every frame by HighwayGame: xyz = bend origin (camera), x of _HHCurve = strength, y = flat radius.
float4 _HHCurveOrigin;
float4 _HHCurve;

float3 HHBend(float3 positionWS)
{
    float2 offset = positionWS.xz - _HHCurveOrigin.xz;
    float distance = max(0.0, length(offset) - _HHCurve.y);
    positionWS.y -= _HHCurve.x * distance * distance;
    return positionWS;
}

struct HHAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct HHVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half fog : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

HHVaryings HHToonVertex(HHAttributes input)
{
    HHVaryings output = (HHVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    float3 positionWS = HHBend(TransformObjectToWorld(input.positionOS.xyz));
    output.positionWS = positionWS;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
    output.fog = ComputeFogFactor(output.positionCS.z);
    return output;
}

// Two soft bands: lit and a cool tinted shade, like hand-painted cartoon lighting.
half HHBand(half ndotl, half softness)
{
    return smoothstep(-softness, softness, ndotl);
}

half4 HHToonFragment(HHVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
#if defined(_ALPHATEST_ON)
    clip(albedo.a - _Cutoff);
#endif
    half3 normal = normalize(input.normalWS);
    half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);

    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    Light sun = GetMainLight(shadowCoord);
    half ndotl = dot(normal, sun.direction);
    half lit = HHBand(ndotl, 0.06h) * smoothstep(0.35h, 0.65h, sun.shadowAttenuation);

    half3 ambient = SampleSH(normal);
    half3 shade = _ShadowTint.rgb * max(ambient, half3(0.35h, 0.38h, 0.48h));
    half3 light = lerp(shade, sun.color, lit);

    // Glossy toon highlight: a crisp spot whose size follows smoothness.
    half3 halfway = normalize(sun.direction + view);
    half gloss = exp2(_Smoothness * 9.0h + 2.0h);
    half spot = smoothstep(0.5h, 0.56h, pow(saturate(dot(normal, halfway)), gloss)) * lit * _Smoothness;

#if defined(_ADDITIONAL_LIGHTS)
    uint count = GetAdditionalLightsCount();
    for (uint i = 0u; i < count; ++i)
    {
        Light extra = GetAdditionalLight(i, input.positionWS);
        half band = HHBand(dot(normal, extra.direction), 0.1h);
        light += extra.color * (extra.distanceAttenuation * band);
    }
#endif

    half rim = pow(1.0h - saturate(dot(normal, view)), 4.0h) * _RimStrength;
    half3 color = albedo.rgb * light + spot * sun.color * 0.55h + rim * lerp(ambient, sun.color, 0.5h) * 0.6h;
    color += _EmissionColor.rgb;
    color = MixFog(color, input.fog);
    return half4(color, 1.0h);
}

// ---- Outline (inverted hull) ----
HHVaryings HHOutlineVertex(HHAttributes input)
{
    HHVaryings output = (HHVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
    float distance = length(positionWS - _WorldSpaceCameraPos.xyz);
    // Keeps the line roughly the same thickness on screen near the camera, thinner far away.
    float width = _OutlineWidth * clamp(distance, 2.0, 18.0) * 0.01;
    positionWS = HHBend(positionWS + normalWS * width);
    output.positionWS = positionWS;
    output.positionCS = TransformWorldToHClip(positionWS);
    output.normalWS = normalWS;
    output.uv = input.uv;
    output.fog = ComputeFogFactor(output.positionCS.z);
    return output;
}

half4 HHOutlineFragment(HHVaryings input) : SV_Target
{
    half3 color = _OutlineColor.rgb * _BaseColor.rgb;
    return half4(MixFog(color, input.fog), 1.0h);
}

// ---- Shadow caster ----
float3 _LightDirection;
float3 _LightPosition;

float4 HHShadowVertex(HHAttributes input) : SV_POSITION
{
    UNITY_SETUP_INSTANCE_ID(input);
    float3 positionWS = HHBend(TransformObjectToWorld(input.positionOS.xyz));
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
    float3 lightDirection = normalize(_LightPosition - positionWS);
#else
    float3 lightDirection = _LightDirection;
#endif
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
#if UNITY_REVERSED_Z
    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#else
    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#endif
    return positionCS;
}

// ---- Depth only ----
float4 HHDepthVertex(HHAttributes input) : SV_POSITION
{
    UNITY_SETUP_INSTANCE_ID(input);
    return TransformWorldToHClip(HHBend(TransformObjectToWorld(input.positionOS.xyz)));
}

half4 HHNullFragment() : SV_Target
{
    return 0;
}

#endif
