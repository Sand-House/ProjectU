Shader "ProjectU/Pulse Rifle"
{
    Properties
    {
        _Progress ("Shot Progress", Range(0, 1)) = 0
        [HideInInspector] _Phase ("Flare Rotation", Float) = 0
        [HDR] _Plasma ("Plasma", Color) = (0.02, 0.72, 1.9, 1)
        [HDR] _Core ("Core", Color) = (1.6, 3.6, 3.2, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "RenderType" = "Transparent" "DisableBatching" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ColorMask RGB
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _Phase;
                half4 _Plasma;
                half4 _Core;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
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
                float3 view = TransformWorldToView(TransformObjectToWorld(input.positionOS));
                float depth = abs(view.z);
                float layer = input.uv.z;
                // Limit the angular size at the sights and keep the distant pulse a few pixels wide.
                float closeScale = min(1.0, depth * 0.32);
                float farScale = max(1.0, depth * 0.12);
                if (layer < 0.5 || layer > 2.5)
                {
                    float radius = layer < 0.5 ? 0.42 * min(1.0, depth * 0.68) : 0.11 * farScale * closeScale;
                    view.xy += input.uv.xy * radius;
                }
                else
                {
                    float3 axis = TransformWorldToViewDir(TransformObjectToWorldDir(float3(0, 0, 1)));
                    float2 side = cross(axis, view).xy;
                    side *= rsqrt(max(dot(side, side), 1e-8));
                    float width = layer < 1.5 ? 0.13 * closeScale : 0.068 * farScale * closeScale;
                    view.xy += side * input.uv.y * width;
                }
                output.positionCS = mul(UNITY_MATRIX_P, float4(view, 1));
                output.uv = input.uv;
                return output;
            }

            float Glow(float x)
            {
                return exp2(-x * x);
            }

            half3 Muzzle(float2 uv, float t)
            {
                float r = length(uv);
                float a = atan2(uv.y, uv.x) + _Phase;
                float flare = 1.0 - smoothstep(0.08, 0.52, t);
                float ripple = sin(13.0 * a - t * 16.0 + r * 8.0);
                float lobes = pow(abs(cos(3.0 * a + 0.4 + 0.13 * ripple)), 10.0);
                float flame = r / (0.24 + 0.44 * lobes + 0.065 * ripple);
                float heat = Glow(flame * 1.7) * flare;
                float rim = Glow((r - 0.30 - 0.48 * t) * 72.0);
                float arcs = smoothstep(-0.35, 0.45, cos(6.0 * a + 2.0 * t));
                float ring = rim * arcs * (1.0 - smoothstep(0.08, 0.60, t));
                float sparks = pow(saturate(cos(11.0 * a + 2.0 * sin(5.0 * a))), 56.0)
                    * Glow((r - 0.22 - 0.85 * t - 0.14 * sin(7.0 * a)) * 12.0);
                sparks *= 1.0 - smoothstep(0.22, 0.76, t);
                return (_Plasma.rgb * (heat * 2.0 + Glow(r * 3.0) * flare * 0.42 + ring * 1.35)
                    + _Core.rgb * (Glow(flame * 3.3) * flare + sparks)) * (1.0 - smoothstep(0.82, 1.0, r));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Progress;
                float2 uv = input.uv.xy;
                float layer = input.uv.z;
                float along = uv.x * 0.5 + 0.5;
                half3 color;
                if (layer < 0.5)
                {
                    color = Muzzle(uv, t);
                }
                else if (layer < 1.5)
                {
                    float waviness = sin(21.0 * along - t * 21.0 + _Phase + uv.y * 4.0);
                    float flame = abs(uv.y) / max(0.02, (1.0 - along) * (1.0 + 0.22 * waviness));
                    float fade = (1.0 - smoothstep(0.03, 0.45, t)) * (1.0 - along);
                    color = (_Plasma.rgb * Glow(flame * 1.9) + _Core.rgb * Glow(flame * 4.2)
                        + _Plasma.rgb * Glow((flame - 0.55) * 12.0)) * fade;
                }
                else if (layer < 2.5)
                {
                    float width = lerp(0.32, 1.0, along);
                    float y = uv.y / width;
                    float wake = smoothstep(0.0, 0.16, along) * (0.32 + along * 0.68);
                    color = (_Plasma.rgb * Glow(y * 2.0) + _Core.rgb * Glow(y * 6.0))
                        * wake * (1.0 - smoothstep(0.50, 1.0, t));
                }
                else
                {
                    float r = length(uv);
                    color = (_Plasma.rgb * Glow(r * 2.0) + _Core.rgb * Glow(r * 5.0))
                        * (1.0 - smoothstep(0.48, 0.86, t));
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
