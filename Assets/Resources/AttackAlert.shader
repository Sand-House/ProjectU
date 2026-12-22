Shader "ProjectU/Attack Alert"
{
    Properties
    {
        _Progress ("Windup Progress", Range(0, 1)) = 0
        _Shape ("Shape", Float) = 0
        _Range ("Range", Float) = 2
        _Width ("Width", Float) = 1
        _SectorAngle ("Sector Angle", Float) = 90
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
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
                float _Progress;
                float _Shape;
                float _Range;
                float _Width;
                float _SectorAngle;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float edgeDistance;
                float fillDistance;
                if (_Shape < 0.5)
                {
                    float2 localPoint = float2((input.uv.x - 0.5) * _Width, input.uv.y * _Range);
                    edgeDistance = min(_Width * 0.5 - abs(localPoint.x), min(localPoint.y, _Range - localPoint.y));
                    fillDistance = localPoint.y;
                }
                else
                {
                    float2 localPoint = (input.uv * 2.0 - 1.0) * _Range;
                    fillDistance = length(localPoint);
                    edgeDistance = _Range - fillDistance;
                    if (_Shape > 1.5 && _SectorAngle < 360.0)
                    {
                        float angle = atan2(abs(localPoint.x), localPoint.y);
                        float margin = radians(_SectorAngle * 0.5) - angle;
                        float sideDistance = fillDistance * sin(clamp(margin, -PI * 0.5, PI * 0.5));
                        edgeDistance = min(edgeDistance, sideDistance);
                    }
                }

                float antialias = max(fwidth(edgeDistance), 0.001);
                float coverage = smoothstep(-antialias, antialias, edgeDistance);
                float borderWidth = min(0.055, _Width * 0.16);
                float border = 1.0 - smoothstep(borderWidth - antialias, borderWidth + antialias, edgeDistance);
                float fillEdge = _Progress * _Range - fillDistance;
                float fill = _Progress > 0 ? smoothstep(-antialias, antialias, fillEdge) : 0;
                float front = _Progress > 0 ? fill * (1.0 - smoothstep(0.025, 0.065, fillEdge)) : 0;
                float alpha = max(lerp(0.16, 0.66, fill), max(border * 0.93, front * 0.9));
                half3 color = lerp(half3(0.85, 0.015, 0.025), half3(1.0, 0.16, 0.055), max(border, front));
                return half4(color, alpha * coverage);
            }
            ENDHLSL
        }
    }
}
