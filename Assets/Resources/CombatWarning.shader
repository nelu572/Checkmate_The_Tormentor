Shader "Checkmate/CombatWarning"
{
    Properties
    {
        _Attack ("Attack", Vector) = (1, 0, 0, 0)
        _Extents ("Extents", Vector) = (1, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Attack; // 반경, 진행도, 모양, 반폭 또는 절반 길이
                float4 _Extents;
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
                if (_Attack.z >= 4)
                {
                    float3 view = TransformWorldToView(TransformObjectToWorld(0));
                    float depth = max(.001, -view.z);
                    if (_Attack.z == 5)
                    {
                        // 주먹에 가리지 않도록 시선 축을 따라 당기고 시야각과 거리 변화에도 크기를 유지한다.
                        view *= min(1, max(.08, depth - 2.6) / depth);
                        view.xy += vertex.xz * (-.25 * view.z / abs(UNITY_MATRIX_P._m11));
                    }
                    else
                    {
                        o.visibility = smoothstep(.55, 1.6, depth);
                        view *= max(.35, 1 - 1.85 / depth);
                        view.xy += vertex.xz * min(1.1, -.15 * view.z);
                    }
                    o.positionCS = TransformWViewToHClip(view);
                }
                return o;
            }

            half4 ParryRing(float2 local, float t)
            {
                // 화면 높이를 기준으로 고정 원과 바깥 원이 겹칠 때 패링 판정이 열린다.
                float2 p = abs(local) * .125;
                float r = length(p);
                float ready = step(1, t);
                float target = abs(r - .045) - .0014 - .0008 * ready;
                float moving = abs(r - lerp(.115, .045, t)) - .0015;
                float jewel = abs(max(p.x, p.y) - .045) * .55 + min(p.x, p.y) - .003;
                float edge = min(min(target, moving), jewel);
                float aa = .65 / _ScaledScreenParams.y;
                float stroke = 1 - smoothstep(-aa, aa, edge);
                float border = 1 - smoothstep(.00205 - aa, .00205 + aa, edge);
                float halo = exp2(-max(0, edge) * (380 - 155 * ready));

                half3 ivory = half3(1.4, 1.15, .77);
                half3 gold = half3(1.52, .78, .19);
                half3 metal = lerp(ivory, gold, step(min(moving, jewel), target));
                metal = lerp(metal, half3(3.8, 2.85, 1.45), ready);
                half3 ink = half3(.036, .014, .005);
                half3 color = lerp(lerp(gold, ink, border), metal, stroke);
                float alpha = max(border * .9, halo * (.38 + .28 * ready));
                return half4(color, max(stroke, alpha));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float radius = _Attack.x, t = _Attack.y, shape = _Attack.z, extra = _Attack.w;
                if (shape == 5) return ParryRing(i.local, t);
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
                float r = length(i.local);
                float boundary = radius - r;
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
                float edge = abs(boundary);
                float aa = min(.18, fwidth(boundary));
                float wave = step(2.5, shape);
                float width = lerp(.072, .19, wave);
                float rim = 1 - smoothstep(width, width + .04 + aa, edge);
                float bloom = exp(-edge * lerp(8, 4, wave));
                float charge = 1 - smoothstep(.03, .115 + aa, abs(front));
                float inside = smoothstep(0, .045, boundary) * (1 - wave);
                float alpha = saturate(.87 * rim + .54 * bloom + inside * (.15 + .22 * t + .51 * charge + .33 * chevron));
                half3 col = lerp(half3(1, .036, .006), half3(2.2, .35, .022), rim + .3 * inside * charge);
                col += half3(.4, .49, .16) * rim * (wave + (1 - wave) * pow(t, 5));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
