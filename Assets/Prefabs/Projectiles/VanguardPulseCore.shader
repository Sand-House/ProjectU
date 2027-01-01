Shader "ProjectU/Vanguard Pulse Core"
{
    Properties
    {
        [HDR] _CoreColor ("Hot Core", Color) = (3.2, 2.2, 1.16, 1)
        [HDR] _HaloColor ("Plasma Halo", Color) = (1.65, 0.31, 0.023, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _HaloColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half thickness = saturate(dot(normalize(input.normalWS), view));
                float along = input.uv.y;
                float phase = input.uv.x * 18.849556 + 8.0 * along + _Time.y * 11.0;
                float flow = sin(phase + sin(along * 22.0 + _Time.y * 15.0));
                half halo = smoothstep(0.03, 0.93, thickness) * smoothstep(0.01, 0.48, along);
                half center = pow(thickness, 6.0) * smoothstep(0.11, 0.71, along);
                half filament = smoothstep(0.52, 0.99, flow) * thickness * (1.0 - thickness)
                    * smoothstep(0.10, 0.38, along) * (1.0 - smoothstep(0.73, 0.97, along));
                return half4(_HaloColor.rgb * (halo * 0.72 + filament * 0.82)
                    + _CoreColor.rgb * center * (0.78 + flow * 0.14), 0.0);
            }
            ENDHLSL
        }
    }
}
