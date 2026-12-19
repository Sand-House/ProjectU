Shader "ProjectU/Landing Plasma"
{
    Properties
    {
        _Progress ("Landing Progress", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            // Two scales of energy fluctuations make the arcs break up and reconnect.
            float Turbulence(float angle, float radius, float time)
            {
                return sin(angle * 11.0 + radius * 18.0 - time * 14.0) * 0.55
                    + sin(angle * 23.0 - radius * 27.0 + time * 19.0) * 0.30
                    + sin(angle * 41.0 + radius * 44.0 - time * 27.0) * 0.15;
            }

            float Ring(float radius, float center, float width)
            {
                return exp(-pow((radius - center) / width, 2.0));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float time = saturate(_Progress);
                float fade = smoothstep(0.0, 0.045, time) * (1.0 - smoothstep(0.30, 1.0, time));
                const half3 blue = half3(0.025, 0.30, 1.8);
                const half3 cyan = half3(0.12, 1.25, 2.7);
                const half3 whiteBlue = half3(0.85, 2.0, 3.2);
                half3 color;

                if (input.uv.z < 0.5)
                {
                    float radius = length(input.uv.xy);
                    float angle = atan2(input.uv.y, input.uv.x);
                    float noise = Turbulence(angle, radius, time);
                    float rim = 0.69 + noise * 0.035;
                    float arcs = saturate(0.63 + noise * 0.8);
                    float edge = Ring(radius, rim, 0.022) * arcs;
                    float corona = Ring(radius, rim, 0.125) * (0.35 + 0.65 * arcs);
                    float inner = Ring(radius, rim - 0.13 - noise * 0.035, 0.032) * arcs;
                    float shockRadius = lerp(0.36, 0.97, smoothstep(0.0, 0.55, time));
                    float shock = Ring(radius, shockRadius, 0.035) * (1.0 - smoothstep(0.25, 0.63, time));
                    float swirl = pow(saturate(0.5 + 0.5 * sin(radius * 32.0 - angle * 5.0 + noise * 2.0 - time * 15.0)), 5.0);
                    swirl *= smoothstep(0.08, 0.30, radius) * (1.0 - smoothstep(0.55, 0.69, radius));
                    color = blue * (corona * 0.65 + inner * 0.7 + swirl * 0.30)
                        + cyan * (shock * 0.8 + edge * 0.65)
                        + whiteBlue * edge * 0.65;
                    color *= 1.0 - smoothstep(0.90, 1.0, radius);
                }
                else
                {
                    float angle = input.uv.x * 6.2831853;
                    float height = input.uv.y;
                    float noise = Turbulence(angle, height, time);
                    float strands = pow(saturate(0.5 + 0.5 * sin(angle * 17.0 + height * 7.0
                        + noise * 1.8 - time * 18.0)), 7.0);
                    float stream = pow(saturate(0.5 + 0.5 * sin(height * 20.0 - time * 25.0 + noise * 2.0)), 3.0);
                    float rise = smoothstep(0.0, 0.22, time);
                    float top = lerp(0.24, 1.0, rise);
                    float heightFade = (1.0 - smoothstep(top * 0.25, top, height)) * (1.0 - height);
                    float sparks = pow(saturate(sin(angle * 31.0 + height * 6.0)), 16.0)
                        * pow(saturate(sin(height * 42.0 - time * 38.0 + noise * 4.0)), 12.0);
                    color = (blue * strands * 0.45 + cyan * strands * stream * 0.95 + whiteBlue * sparks)
                        * heightFade * (1.0 - smoothstep(0.18, 0.85, time));
                }
                return half4(color * fade, 1.0);
            }
            ENDHLSL
        }
    }
}
