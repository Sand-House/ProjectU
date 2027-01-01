Shader "ProjectU/Vanguard Combat Effect"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (2.2, 1.4, 0.7, 1)
        [HDR] _EdgeColor ("Edge", Color) = (1.6, 0.31, 0.025, 1)
        [Enum(Beam,0,Slash,1,Shockwave,2,Dust,3,Debris,4)] _Style ("Effect", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination Blend", Float) = 1
        [HideInInspector] _Progress ("Progress", Float) = 0
        [HideInInspector] _Intensity ("Intensity", Float) = 1
        [HideInInspector] _Radius ("Radius", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                float _Style, _Progress, _Intensity, _Radius;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 layer : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float layer : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz;
                float3 world;
                if (_Style < 0.5)
                {
                    float2 signedUV = input.uv * 2.0 - 1.0;
                    float lengthFraction = lerp(0.36, 1.0, smoothstep(0.0, 0.14, _Progress));
                    position.z *= lengthFraction;
                    world = TransformObjectToWorld(position);
                    float width = length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false));
                    if (input.layer.x < 0.5)
                    {
                        float3 axis = TransformObjectToWorldDir(float3(0.0, 0.0, 1.0));
                        float3 across = cross(axis, GetCameraPositionWS() - world);
                        float3 side = dot(across, across) > 1e-5 ? normalize(across) : TransformObjectToWorldDir(float3(1, 0, 0));
                        float collapse = lerp(1.0, 0.36, smoothstep(0.27, 1.0, _Progress));
                        world += side * signedUV.y * width * 0.5 * collapse;
                    }
                    else
                    {
                        float3 viewRight = UNITY_MATRIX_I_V._m00_m10_m20;
                        float3 viewUp = UNITY_MATRIX_I_V._m01_m11_m21;
                        float size = input.layer.x < 1.5 ? 0.9 : 0.6;
                        world += (viewRight * signedUV.x + viewUp * signedUV.y) * width * size;
                    }
                }
                else
                {
                    if (_Style > 1.5 && _Style < 2.5) position.xz *= _Radius;
                    world = TransformObjectToWorld(position);
                }
                output.positionCS = TransformWorldToHClip(world);
                output.uv = input.uv;
                output.layer = input.layer.x;
                output.color = input.color;
                return output;
            }

            float Noise(float2 position)
            {
                float2 cell = floor(position);
                float2 p = frac(position);
                p = p * p * (3.0 - 2.0 * p);
                float4 dots = dot(cell, float2(127.1, 311.7)) + float4(0.0, 127.1, 311.7, 438.8);
                float4 samples = frac(sin(dots) * 43758.5453);
                return lerp(lerp(samples.x, samples.y, p.x), lerp(samples.z, samples.w, p.x), p.y);
            }

            half4 Beam(Varyings input)
            {
                float2 p = input.uv * 2.0 - 1.0;
                float flash = pow(saturate(1.0 - _Progress), 1.3);
                if (input.layer > 0.5)
                {
                    float radius = length(p);
                    float rays = pow(saturate(1.0 - min(abs(p.x), abs(p.y)) * 13.0), 3.0);
                    float glow = pow(saturate(1.0 - radius), 1.7);
                    float core = pow(saturate(1.0 - radius), 5.0);
                    float head = input.layer < 1.5 ? 1.0 : 0.53;
                    return half4((_CoreColor.rgb * core + _EdgeColor.rgb * glow * (0.7 + rays)) * flash * head * _Intensity, 0.0);
                }

                float u = input.uv.x;
                float jitter = sin(u * 95.0 - _Progress * 54.0) * (0.018 + 0.052 * _Progress);
                float distance = abs(p.y - jitter);
                float core = pow(saturate(1.0 - distance * 2.5), 2.3);
                float halo = pow(saturate(1.0 - abs(p.y)), 1.7);
                float streakA = 1.0 - smoothstep(0.014, 0.09, abs(p.y - sin(u * 59.0 - _Progress * 35.0) * 0.36));
                float streakB = 1.0 - smoothstep(0.01, 0.07, abs(p.y + sin(u * 78.0 - _Progress * 42.0) * 0.42));
                float packet = 0.55 + 0.45 * sin(u * 98.0 - _Progress * 81.0);
                float end = 1.0 - smoothstep(0.94, 1.0, u);
                float3 color = _CoreColor.rgb * (core + core * packet * 0.34) +
                    _EdgeColor.rgb * (halo * 0.76 + (streakA + streakB) * packet * halo);
                return half4(color * end * flash * _Intensity, 0.0);
            }

            half4 Slash(Varyings input)
            {
                float2 uv = input.uv;
                float head = lerp(0.24, 1.24, smoothstep(0.0, 0.72, _Progress)) - input.layer * 0.09;
                float lag = head - uv.x;
                float trail = smoothstep(-0.025, 0.11, lag) * (1.0 - smoothstep(0.25, 0.67, lag));
                float taper = smoothstep(0.0, 0.12, uv.x) * (1.0 - smoothstep(0.87, 1.0, uv.x));
                float outline = 1.0 - smoothstep(0.03, 0.15, abs(uv.y - 0.77));
                float fill = sin(uv.y * PI) * (0.45 + 0.55 * Noise(float2(uv.x * 46.0, uv.y * 5.0 + _Progress * 3.0)));
                float scrape = pow(saturate(sin(uv.x * 168.0 + uv.y * 13.0)), 7.0) * fill;
                float white = outline * (0.34 + 0.66 * (1.0 - smoothstep(0.08, 0.37, lag)));
                float3 color = _CoreColor.rgb * white + _EdgeColor.rgb * (fill + scrape * 0.6);
                return half4(color * taper * trail * (1.0 - smoothstep(0.57, 1.0, _Progress)) * lerp(1.0, 0.58, input.layer), 0.0);
            }

            half4 Shockwave(float2 uv)
            {
                float2 p = uv * 2.0 - 1.0;
                float r = length(p);
                float a = atan2(p.y, p.x);
                float edge = lerp(0.14, 0.99, 1.0 - pow(1.0 - saturate(_Progress * 1.95), 2.1));
                float rip = (Noise(float2(a * 5.0, r * 9.0)) - 0.5) * 0.04;
                float ring = 1.0 - smoothstep(0.007, 0.045, abs(r + rip - edge));
                float second = 1.0 - smoothstep(0.016, 0.075, abs(r - edge * 0.76));
                float cracks = pow(saturate(sin(a * 14.0 + Noise(float2(a * 7.0, r * 11.0)) * 2.2)), 13.0);
                cracks *= smoothstep(0.1, 0.28, r) * (1.0 - smoothstep(edge * 0.63, edge, r));
                float flare = pow(saturate(1.0 - r * 2.1), 2.3) * (1.0 - smoothstep(0.02, 0.22, _Progress));
                float decay = 1.0 - smoothstep(0.16, 0.56, _Progress);
                return half4((_CoreColor.rgb * (ring * 0.76 + flare) + _EdgeColor.rgb * (second * 0.54 + cracks)) * decay, 0.0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_Style < 0.5) return Beam(input);
                if (_Style < 1.5) return Slash(input);
                if (_Style < 2.5) return Shockwave(input.uv);
                if (_Style < 3.5)
                {
                    float2 p = input.uv * 2.0 - 1.0;
                    float n = Noise(p * 3.25 + 6.4) * 0.58 + Noise(p * 8.2 + 1.6) * 0.28 + Noise(p * 18.0) * 0.14;
                    float density = smoothstep(0.09, 0.73, (1.0 - length(p)) * (0.5 + n));
                    return half4(input.color.rgb * lerp(0.64, 1.3, n), density * input.color.a);
                }
                return half4(input.color.rgb * input.uv.x, input.color.a);
            }
            ENDHLSL
        }
    }
}
