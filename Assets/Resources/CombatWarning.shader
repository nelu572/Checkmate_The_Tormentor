Shader "Checkmate/CombatWarning"
{
    Properties
    {
        _Attack ("Attack", Vector) = (1, 0, 0, 0)
        _Extents ("Extents", Vector) = (1, 1, 0, 0)
        _Path ("Flight path", Vector) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Attack; // 반경, 진행도, 모양, 모양별 추가 값
                float4 _Extents; // 표시 크기와 조준 추적 여부
                float4 _Path; // 양 끝 높이, 포물선 계수, 정규화한 구간 간격
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                float2 world : TEXCOORD1;
                float visibility : TEXCOORD2;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(vertex);
                o.positionCS = TransformWorldToHClip(world);
                o.local = vertex.xz * _Extents.xy;
                o.world = world.xz;
                o.visibility = 1;
                if (_Attack.z == 4)
                {
                    float3 view = TransformWorldToView(TransformObjectToWorld(0));
                    float depth = max(.001, -view.z);
                    o.visibility = smoothstep(.55, 1.6, depth);
                    view *= max(.35, 1 - 1.85 / depth);
                    view.xy += vertex.xz * min(1.1, -.15 * view.z);
                    o.positionCS = TransformWViewToHClip(view);
                }
                return o;
            }

            // 붉은 범위는 고정하고, 반격이 시작되면 실제 판정이 닿는 부분만 밝힌다.
            half4 Rebound(float2 p, float radius, float strength, float front)
            {
                float r = length(p);
                float edge = radius - r;
                float aa = min(.18, fwidth(r));
                float inside = smoothstep(-.06, .05, edge);
                float rim = 1 - smoothstep(.038, .065 + aa, abs(edge));
                float glow = exp2(-abs(edge) * 3);
                float sweep = step(.001, front) * inside * exp2(-abs(r - front) * 3.6);
                float passed = smoothstep(0, 1, front - r);
                half3 red = half3(.75, .018, .006);
                half3 amber = half3(1.74, .38, .049);
                half3 color = lerp(red + amber * glow * .4, amber, rim);
                color += half3(1.45, .91, .26) * sweep;
                float alpha = inside * (.26 + .22 * strength) * (1 - .8 * passed)
                    + .25 * glow + .85 * rim + .65 * sweep;
                float fade = front > 0 ? strength : smoothstep(0, .16, strength);
                return half4(color, saturate(alpha) * fade);
            }

            // 탄도 선분까지의 최단 거리를 사용해 산탄 한 발 안에서 경계가 겹치는 것을 막는다.
            float FlightDistance(float2 p, float span)
            {
                float2 a = float2(-span, _Path.x);
                float nearest = 1e6;
                int count = (int)ceil(1 / max(_Path.w, .001));
                [loop] for (int j = 1; j <= count; j++)
                {
                    float u = min(1, j * _Path.w);
                    float2 b = float2((2 * u - 1) * span, lerp(_Path.x, _Path.y, u) + _Path.z * u * (1 - u));
                    float2 segment = b - a;
                    float2 delta = float2(p.y, 0) - a;
                    delta -= segment * saturate(dot(delta, segment) / max(dot(segment, segment), .000001));
                    nearest = min(nearest, dot(delta, delta));
                    a = b;
                }
                return sqrt(p.x * p.x + nearest);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float radius = _Attack.x, t = _Attack.y, shape = _Attack.z, extra = _Attack.w;
                if (shape == 4)
                {
                    float flash = smoothstep(.80, 1, t);
                    float2 uv = i.local / (.58 + .19 * t + .23 * flash);
                    float r2 = dot(uv, uv);
                    float rays = exp2(-110 * abs(uv.x * uv.y) - 4 * r2);
                    float halo = exp2(-8 * r2);
                    float core = exp2(-260 * r2);
                    float glow = (.38 * halo + .74 * rays + core) * (.5 + .3 * t + .2 * flash);
                    half3 tint = half3(2.6, .105, .012);
                    tint += (core + .26 * rays) * (1 + .8 * flash);
                    return half4(tint, saturate(glow) * i.visibility);
                }

                clip(24.95 - max(abs(i.world.x), abs(i.world.y)));
                if (shape == 5) return Rebound(i.local, radius, t, extra);
                float r = length(i.local);
                float boundary = radius - r;
                if (shape == 6)
                {
                    // 포효 직전에는 주먹에서부터 붉은 파면과 금빛 잔물결이 번져 간다.
                    float2 dir = i.local / max(.01, r);
                    float rays = sin(84 * dir.x + 43 * dir.y) * sin(93 * dir.y - 34 * dir.x);
                    float d = boundary + .12 * rays;
                    float crest = 1 - smoothstep(.06, .2 + fwidth(r), abs(d));
                    float trail = max(0, d);
                    float light = exp(-abs(d) * 3.8) + .55 * exp(-abs(d - 1.1) * 6);
                    float wake = saturate(1 + rays * 1.6) * exp(-trail * .65) * smoothstep(0, .4, d);
                    float alpha = saturate(crest + light + wake * .72) * (1 - smoothstep(.55, 1, t));
                    half3 heat = half3(1.35, .016, .006) + half3(1.7, .14, .02) * light;
                    return half4(heat + half3(1.9, 1.65, .75) * crest, alpha);
                }
                float front = r - radius * t;
                float chevron = 0;
                if (shape == 1) // 돌진 구간 양끝의 반원까지 표시한다.
                {
                    float2 offset = i.local;
                    offset.y -= clamp(offset.y, -extra, extra);
                    boundary = radius - length(offset);
                    front = i.local.y - (2 * t - 1) * (radius + extra);
                    float arrow = abs(frac((i.local.y + .48 * abs(i.local.x)) * .4 - t) - .5);
                    chevron = (1 - smoothstep(.015, .05, arrow)) * saturate(radius - abs(i.local.x));
                }
                else if (shape == 2) // 밟은 자리에서 퍼져 나갈 충격파 예고
                {
                    boundary = extra - abs(r - radius);
                    front = r - radius - (2 * t - 1) * extra;
                }
                else if (shape == 7)
                {
                    boundary = radius - FlightDistance(i.local, extra);
                    front = radius;
                }
                float edge = abs(boundary);
                float aa = min(.18, fwidth(boundary));
                float wave = shape == 3 ? 1 : 0;
                float width = lerp(.072, .19, wave);
                float rim = 1 - smoothstep(width, width + .04 + aa, edge);
                float bloom = exp(-edge * lerp(8, 4, wave));
                float charge = 1 - smoothstep(.03, .115 + aa, abs(front));
                float inside = smoothstep(0, .045, boundary) * (1 - wave);
                if (_Extents.z > .5)
                    return half4(1.55, .68, .06, .62 * rim + .2 * bloom + .1 * inside);
                float alpha = saturate(.87 * rim + .54 * bloom + inside * (.15 + .22 * t + .51 * charge + .33 * chevron));
                half3 col = lerp(half3(1, .036, .006), half3(2.2, .35, .022), rim + .3 * inside * charge);
                col += half3(.4, .49, .16) * rim * (wave + (1 - wave) * pow(t, 5));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
