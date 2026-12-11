Shader "Highway Heat/Panoramic Sky"
{
    Properties
    {
        _MainTex ("Panorama", 2D) = "grey" {}
        _Exposure ("Exposure", Range(0, 4)) = 1
        _Rotation ("Rotation", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Exposure;
                float _Rotation;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings result;
                result.positionCS = TransformObjectToHClip(position.xyz);
                result.direction = position.xyz;
                return result;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float longitude = atan2(direction.z, direction.x);
                float latitude = asin(clamp(direction.y, -1.0, 1.0));
                float2 uv = float2(frac(0.5 - longitude / TWO_PI + _Rotation), 0.5 + latitude / PI);
                half3 sky = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb * _Exposure;
                return half4(sky / (0.68h + sky), 1);
            }
            ENDHLSL
        }
    }
}
