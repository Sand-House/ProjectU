Shader "ProjectU/Vanguard Energy"
{
    Properties
    {
        [HDR] _CoreColor ("Core Color", Color) = (2.3, 0.7, 0.14, 1)
        [HDR] _EdgeColor ("Edge Color", Color) = (1.25, 0.23, 0.014, 1)
        _Style ("Style (Ember, Ring)", Range(1, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                half _Style;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2.0 - 1.0;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float radial = length(input.uv);
                if (_Style < 1.5)
                {
                    float glow = pow(saturate(1.0 - radial), 1.5);
                    float heat = 1.0 - smoothstep(0.04, 0.57, radial);
                    return half4(lerp(_EdgeColor.rgb, _CoreColor.rgb, heat) * glow * input.color.a, 0.0);
                }

                float ring = 1.0 - smoothstep(0.012, 0.11, abs(radial - 0.63));
                float outer = 1.0 - smoothstep(0.014, 0.085, abs(radial - 0.84));
                float azimuth = atan2(input.uv.y, input.uv.x);
                float breakUp = smoothstep(-0.45, 0.38, sin(azimuth * 6.0 + radial * 15.0));
                float flash = pow(saturate(1.0 - radial), 3.0);
                return half4((_CoreColor.rgb * (ring * 0.45 + flash * 0.27)
                    + _EdgeColor.rgb * (outer * breakUp * 0.8 + ring * 0.33)) * input.color.a, 0.0);
            }
            ENDHLSL
        }
    }
}
