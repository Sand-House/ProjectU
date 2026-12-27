Shader "ProjectU/Slayer Impact"
{
    Properties { _Progress ("Progress", Range(0, 1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 motion : TEXCOORD1;
            };

            Varyings Vert(float4 vertexOS : POSITION, float2 uv : TEXCOORD0, float2 motion : TEXCOORD1)
            {
                Varyings output;
                if (motion.x > 0)
                {
                    float t = saturate((_Progress - motion.x) * 1.45);
                    float rise = saturate(t * 12) * (1 - t);
                    vertexOS.y *= rise;
                    vertexOS.y += abs(motion.y) * 4 * t * (1 - t);
                    vertexOS.x += motion.y * t * 0.14;
                    vertexOS.z += t * 0.04;
                }
                output.position = TransformObjectToHClip(vertexOS.xyz);
                output.uv = uv;
                output.motion = motion;
                return output;
            }

            float Noise(float n)
            {
                float2 p = floor(n) + float2(0, 1);
                float2 s = frac(sin(p * 53.37) * 2159.3);
                return lerp(s.x, s.y, frac(n)) - 0.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float t = _Progress;
                float3 ice = float3(0.07, 0.67, 1.35);
                if (input.motion.x > 0)
                {
                    float age = t - input.motion.x;
                    float fade = step(0, age) * (1 - smoothstep(0.09, 0.67, age));
                    float rim = pow(abs(uv.x * 2 - 1), 3);
                    float3 color = lerp(ice * 0.7, float3(1.8, 2.7, 3.4), rim + uv.y * uv.y);
                    return half4(color * fade, 0);
                }
                float x = uv.x * 2 - 1;
                float z = uv.y;
                float fault = abs(x + Noise(z * 25) * 0.20 + Noise(z * 95) * 0.055);
                float glow = exp2(-10 * fault) * (1 - t);
                float seam = 1 - smoothstep(0.005, 0.026, fault + t * 0.018);
                float fork = abs(frac(z * 8 + abs(x) * 0.77 + Noise(x * 22) * 0.21) - 0.5);
                float cracks = (1 - smoothstep(0.0, 0.024, fork)) * saturate(1 - abs(x) * 1.25);
                float wave = exp2(-100 * abs(z - t * 6.2));
                float edge = exp2(-48 * abs(abs(x) - 0.965));
                float fade = 1 - smoothstep(z * 0.13 + 0.12, 1, t);
                float3 color = ice * (glow * 1.6 + edge * 0.65 + cracks + wave + (1 - abs(x)) * 0.14);
                color += float3(1.6, 2, 2.2) * seam;
                return half4(color * fade * fade, 0);
            }
            ENDHLSL
        }
    }
}
