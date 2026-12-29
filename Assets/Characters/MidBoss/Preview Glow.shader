Shader "ProjectU/Mid Boss Preview Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,0.55,0.12,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            float4 _Color;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 view : TEXCOORD1;
            };

            Varyings Vert(appdata_base input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.normal = input.normal;
                float3 view = lerp(WorldSpaceViewDir(input.vertex), UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w);
                output.view = mul((float3x3)unity_WorldToObject, view);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float facing = saturate(dot(normalize(input.view), normalize(input.normal)));
                float intensity = pow(facing, 4) * 0.45 + pow(facing, 14);
                return float4(_Color.rgb * intensity, 1);
            }
            ENDHLSL
        }
    }
}
