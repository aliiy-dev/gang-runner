Shader "Highway Heat/Canal Water"
{
    Properties
    {
        _Deep ("Deep water", Color) = (0.05, 0.42, 0.62, 1)
        _Shallow ("Sky reflection", Color) = (0.42, 0.82, 0.95, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Deep;
                half4 _Shallow;
            CBUFFER_END
            float4 _HHCurveOrigin;
            float4 _HHCurve;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(position.xyz);
                float2 offset = positionWS.xz - _HHCurveOrigin.xz;
                float bend = max(0.0, length(offset) - _HHCurve.y);
                positionWS.y -= _HHCurve.x * bend * bend;
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 position = input.positionWS.xz;
                float time = _Time.y;
                float wave1 = sin(dot(position, float2(1.64, 1.1)) + time * 1.8);
                float wave2 = sin(dot(position, float2(-1.41, 2.63)) - time * 1.2);
                float wave3 = cos(dot(position, float2(2.1, -4.92)) + time * 1.1);
                float3 normal = normalize(float3(0.064 * wave1 + 0.042 * wave3, 1.0, 0.071 * wave2));
                float3 sight = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1.0 - saturate(dot(sight, normal)), 3.4);
                half highlight = pow(saturate(dot(reflect(-sight, normal), normalize(float3(-0.35, 0.31, 0.89)))), 32.0);
                half3 color = lerp(_Deep.rgb, _Shallow.rgb, fresnel);
                color += highlight * half3(0.37, 0.34, 0.24) + wave3 * half3(0.009, 0.015, 0.016);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
