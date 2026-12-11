Shader "Highway Heat/Cartoon Sky"
{
    // Bright stylized daytime sky: saturated zenith, pale horizon, puffy procedural clouds and a soft sun.
    Properties
    {
        _Zenith ("Zenith", Color) = (0.16, 0.55, 0.98, 1)
        _Horizon ("Horizon", Color) = (0.70, 0.90, 1.0, 1)
        _Ground ("Below horizon", Color) = (0.62, 0.84, 0.98, 1)
        _CloudColor ("Cloud", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud shade", Color) = (0.74, 0.84, 0.97, 1)
        _SunColor ("Sun", Color) = (1.0, 0.95, 0.78, 1)
        _CloudCover ("Cloud cover", Range(0, 1)) = 0.47
        _CloudSpeed ("Cloud speed", Float) = 0.004
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"


            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith;
                half4 _Horizon;
                half4 _Ground;
                half4 _CloudColor;
                half4 _CloudShade;
                half4 _SunColor;
                half _CloudCover;
                float _CloudSpeed;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vertex(float4 position : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(position.xyz);
                output.direction = position.xyz;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            float Clouds(float2 p)
            {
                float value = 0.0;
                float amplitude = 0.55;
                for (int octave = 0; octave < 4; octave++)
                {
                    value += Noise(p) * amplitude;
                    p = p * 2.03 + 17.1;
                    amplitude *= 0.5;
                }
                return value;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float height = direction.y;
                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(height), 0.55));
                sky = height < 0.0 ? lerp(_Horizon.rgb, _Ground.rgb, saturate(-height * 6.0)) : sky;

                // Clouds live on a flattened dome so they bunch up toward the horizon like a painted backdrop.
                float2 plane = direction.xz / max(height + 0.18, 0.06);
                float2 drift = float2(_Time.y * _CloudSpeed, 0.0);
                float puff = Clouds(plane * 0.55 + drift);
                float edge = smoothstep(1.0 - _CloudCover, 1.08 - _CloudCover, puff);
                float lightSide = smoothstep(1.0 - _CloudCover, 1.25 - _CloudCover, Clouds(plane * 0.55 + drift + 0.06));
                half3 cloud = lerp(_CloudShade.rgb, _CloudColor.rgb, lightSide);
                float fade = smoothstep(0.0, 0.12, height) * (1.0 - smoothstep(0.75, 1.0, height) * 0.5);
                sky = lerp(sky, cloud, edge * fade);

                float3 sunDirection = normalize(_MainLightPosition.xyz);
                float facing = saturate(dot(direction, sunDirection));
                sky += _SunColor.rgb * (smoothstep(0.9975, 0.9985, facing) * 1.4 + pow(facing, 64.0) * 0.35);
                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
}
