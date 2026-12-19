Shader "ProjectU/Stun Stars"
{
    Properties
    {
        _Elapsed ("Stun Elapsed Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" "DisableBatching" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Elapsed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float twinkle : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float phase = input.uv.z * 2.0943951 + _Elapsed * PI;
                float sine, cosine;
                sincos(phase, sine, cosine);
                float scale = length(TransformObjectToWorld(float3(1, 0, 0)) - TransformObjectToWorld(float3(0, 0, 0)));
                // Tilt the orbit towards each camera so the stars remain distinct at any viewing angle.
                float3 view = TransformWorldToView(TransformObjectToWorld(float3(0, 0, 0)));
                view += float3(cosine * 0.90, sine * 0.40, sine * 0.60) * scale;
                float pulse = 0.92 + 0.08 * sin(_Elapsed * TWO_PI + input.uv.z * 2.0943951);
                view.xy += input.uv.xy * scale * 0.42 * pulse;
                output.positionCS = mul(UNITY_MATRIX_P, float4(view, 1.0));

                float tilt = sine * 0.27;
                float sinTilt, cosTilt;
                sincos(tilt, sinTilt, cosTilt);
                output.uv = float2(cosTilt * input.uv.x - sinTilt * input.uv.y,
                    sinTilt * input.uv.x + cosTilt * input.uv.y);
                output.twinkle = pulse;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // The radial boundary is the intersection with one of the ten star edges.
                float radius = length(input.uv);
                float angle = atan2(input.uv.x, input.uv.y);
                const float sector = PI / 5.0;
                float folded = abs(fmod(angle + TWO_PI + sector, sector * 2.0) - sector);
                const float outerRadius = 0.76;
                const float innerRadius = 0.35;
                float boundary = outerRadius * innerRadius * sin(sector)
                    / (innerRadius * sin(sector - folded) + outerRadius * sin(folded));
                float distance = radius - boundary;
                float aa = max(fwidth(distance), 0.012);
                float fill = 1.0 - smoothstep(-aa, aa, distance);
                float inset = 1.0 - smoothstep(-0.075 - aa, -0.075 + aa, distance);
                float glow = exp(-max(0.0, distance) * 10.0)
                    * (1.0 - smoothstep(0.76, 1.0, radius));
                float facet = 0.5 + 0.5 * cos(angle * 5.0);
                half3 gold = lerp(half3(1.65, 0.57, 0.04), half3(2.8, 1.95, 0.40), facet);
                half3 face = lerp(half3(2.5, 1.15, 0.12), gold, inset);
                face = lerp(face, half3(3.2, 2.5, 0.9), inset * (1.0 - smoothstep(0.03, 0.40, radius)) * 0.55);
                half3 color = lerp(half3(1.6, 0.68, 0.06), face, fill);
                return half4(color * input.twinkle, saturate(fill + glow * 0.26));
            }
            ENDHLSL
        }
    }
}
