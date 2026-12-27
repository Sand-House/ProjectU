Shader "ProjectU/Slayer Charge"
{
    Properties { _Progress ("Windup", Range(0, 1)) = 0 }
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
                float2 light : TEXCOORD1;
            };

            Varyings Vert(float3 strip : POSITION, float2 mode : TEXCOORD0)
            {
                Varyings o;
                float t = strip.x, side = strip.y, id = strip.z;
                float p = _Progress;
                float phase = p * (1 + p);
                float pull = smoothstep(0.58, 1, p);
                float power = smoothstep(0, 0.14, p) * (0.45 + 0.85 * p + 0.35 * pull);
                float seed = frac(id * 0.618034);
                float turn = id * 2.39996 + phase * 6;
                float taper = saturate(4 * t * (1 - t));
                float angle, radius, height, width, intensity;
                float3 edge;
                float3 view = GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(float3(0, 0, 0)));

                // Distances are measured from the capsule center in units of half its height.
                if (mode.x < 0.5)
                {
                    // A long, loose tail accelerates towards a tighter, brighter leading edge.
                    angle = turn + t * (5.2 + seed * 2.5);
                    float ripple = angle * 2 - phase * 3 + id;
                    radius = (1.23 - 0.79 * t + 0.09 * sin(ripple)) * (1 - 0.29 * pull);
                    height = -0.9 + id * 0.27 + t * (1.0 + seed * 0.5)
                        + 0.14 * sin(angle + id + phase * 2) + 0.04 * sin(angle * 3 - phase * 5);
                    // Turn the strip with the projected current instead of exposing flat sides.
                    float3 tangent = float3(-sin(angle), 0.25, cos(angle));
                    tangent += float3(cos(angle), 0, sin(angle)) * (0.18 * cos(ripple) - 0.14);
                    edge = cross(view, tangent);
                    edge /= max(0.48, length(edge));
                    width = (0.115 + 0.085 * seed) * taper;
                    intensity = taper * (0.44 + 0.62 * t + 0.2 * cos(12 * t - phase * 13));
                }
                else if (mode.x < 1.5)
                {
                    // Turbulent upright wisps rise through the orbiting bands.
                    float life = frac(seed + phase * (0.87 + 0.35 * frac(id * 0.37)));
                    angle = turn * 0.63 + 1.4 * t + 0.18 * sin(t * 6 + id - phase * 6);
                    radius = (0.54 + 0.38 * seed - 0.31 * life + 0.1 * sin(8 * t + turn)) * (1 - 0.19 * pull);
                    height = -0.97 + 1.36 * life + t * (0.7 + 0.65 * frac(id * 0.43));
                    width = (0.14 + 0.21 * seed) * (1 - t * t);
                    edge = float3(view.z, 0, -view.x);
                    intensity = sin(PI * life) * taper * (0.55 + 0.45 * seed);
                }
                else if (mode.x < 2.5)
                {
                    // Short trails spiral in from the perimeter at several heights.
                    float life = frac(seed + phase * (1.3 + frac(id * 0.37)));
                    float u = life + t * (0.024 + 0.048 * frac(id * 0.71));
                    angle = turn + u * 1.65;
                    radius = (1.58 - 1.25 * u) * (1 - 0.22 * pull);
                    height = lerp(-0.95 + 1.97 * frac(id * 0.273), 0.25 + seed * 0.95, u);
                    edge = cross(view, float3(-sin(angle), 0.48, cos(angle)));
                    width = (0.008 + seed * 0.011) * taper;
                    intensity = sin(PI * life) * (0.12 + t * 2.6);
                }
                else
                {
                    // Broken curls sweep the ground without filling the attack warning.
                    angle = turn + t * 4.4;
                    radius = (1.32 - 0.79 * t + 0.05 * sin(angle * 3)) * (1 - 0.28 * pull);
                    height = -0.955 + t * t * 0.22;
                    edge = float3(cos(angle), 0.24, sin(angle));
                    width = 0.17 * taper;
                    intensity = taper * 0.78;
                }

                float3 radial = float3(cos(angle), 0, sin(angle));
                float3 pos = radial * radius + float3(0, height, 0) + edge * side * width;
                // Keep the attacker's pose legible through the near half of the vortex.
                float front = smoothstep(0.1, 0.9, dot(radial, view));
                intensity *= 1 - front * (mode.x < 1.5 ? 0.62 : 0.32);
                o.position = TransformObjectToHClip(pos);
                o.uv = float2(t, side);
                o.light = float2(power * intensity, mode.x);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float x = i.uv.x;
                float y = i.uv.y;
                float wisp = step(0.5, i.light.y) * (1 - step(1.5, i.light.y));
                float spark = step(1.5, i.light.y) * (1 - step(2.5, i.light.y));
                float wave = sin(x * 21 - 33 * _Progress + 2 * y);
                float band = abs(y + wisp * wave * 0.24);
                float glow = saturate(1 - band);
                float core = exp2(-band * lerp(17, 3.5, spark));
                float filament = exp2(-26 * abs(y - 0.38 - 0.14 * wave));
                float3 color = float3(0.015, 0.59, 1.25) * glow * glow;
                color += float3(0.46, 1.54, 1.8) * (core + 0.32 * filament);
                color *= lerp(1, 0.23 + 0.12 * wave, wisp);
                return half4(color * i.light.x, 0);
            }
            ENDHLSL
        }
    }
}
