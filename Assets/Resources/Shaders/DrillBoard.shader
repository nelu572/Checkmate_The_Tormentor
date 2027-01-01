Shader "Checkmate/DrillBoard"
{
    Properties
    {
        _Drill ("Pattern, parity, progress, flash", Vector) = (0, 0, 0, 0)
        _Refuge ("Center XZ, half side, inside", Vector) = (3, 3, 3, 0)
        _Route ("Corner XZ, finish XZ", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-1" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Drill;
                float4 _Refuge;
                float4 _Route;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 board : TEXCOORD0;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(vertex);
                o.positionCS = TransformWorldToHClip(world);
                o.board = world.xz / 6.0;
                return o;
            }

            // 진행 방향을 가리키는 화살촉은 아직 지나지 않은 구간에만 남긴다.
            float Arrows(float2 p, float2 a, float2 b, float aa)
            {
                float2 leg = b - a;
                float2 axis = leg / max(length(leg), .001);
                float along = dot(p - b, axis);
                float across = abs(dot(p - b, float2(-axis.y, axis.x)));
                float tip = abs(frac((along + .82 * across) / 2.0 + .65) - .5) * 2.0;
                float edge = max(tip - .11, across - .68);
                edge = max(edge, max(along, -dot(p - a, axis)) + .08);
                return 1 - smoothstep(-aa, aa, edge);
            }

            // 킹이 지켜 주는 한 칸에만 금테와 왕관을 새긴다. 경계 위도 안전 판정에 포함한다.
            half4 KingsSquare(float2 board)
            {
                float2 delta = board * 6.0 - _Refuge.xy;
                float distanceToCenter = max(abs(delta.x), abs(delta.y));
                float halfSide = _Refuge.z;
                float aa = clamp(fwidth(distanceToCenter), .005, .16);
                float flash = saturate(_Drill.w);
                float fade = flash > 0 ? smoothstep(0, .58, flash) : 1;

                // 예고선만 사방에서 접근한다. 안전 칸에 들어온 뒤에도 위험 구역은 붉게 유지한다.
                if (distanceToCenter > halfSide)
                {
                    float t = flash > 0 ? 1 : saturate(_Drill.z);
                    float farEdge = 24 + max(abs(_Refuge.x), abs(_Refuge.y));
                    float front = lerp(farEdge, halfSide, t);
                    float sweep = 1 - smoothstep(.065, .125 + aa, abs(distanceToCenter - front));
                    float filled = smoothstep(-aa, aa, distanceToCenter - front);
                    half3 danger = lerp(half3(.58, .007, .015), half3(.8, .017, .009), t * t);
                    danger = lerp(danger, half3(1, .22, .043), max(sweep, flash * flash));
                    float alpha = (.41 + .065 * t + .085 * filled + .14 * max(sweep, flash)) * fade;
                    if (_Drill.x == 7)
                    {
                        float arrow = max(Arrows(board * 6, _Refuge.xy, _Route.xy, aa), Arrows(board * 6, _Route.xy, _Route.zw, aa));
                        danger = lerp(danger, half3(1, .73, .22), arrow);
                        alpha = lerp(alpha, .95, arrow);
                    }
                    return half4(danger, alpha);
                }

                float2 p = delta / halfSide;
                float edge = distanceToCenter / halfSide;
                float sharpness = halfSide / aa;
                float inside = _Refuge.w;
                half3 ink = half3(.055, .022, .008);
                half3 gold = half3(1, .56, .085);
                half3 cream = half3(1, .89, .57);

                // 외곽의 이중 금테와 모서리 상감은 가까이서 휘장이 시야 아래로 벗어나도 남는다.
                float frame = saturate(.5 + (.057 - abs(edge - .906)) * sharpness);
                float keyline = saturate(.5 + (.018 - abs(edge - .84)) * sharpness);
                float2 corner = abs(abs(p) - .696);
                float diamond = saturate(.5 + (.091 - corner.x - corner.y) * sharpness);
                half3 color = lerp(cream, gold, frame);
                color = lerp(color, ink, max(keyline, diamond));

                // 짙은 원형 바탕에 세 봉우리와 가로 띠를 올려 바닥색과 관계없이 읽히게 한다.
                float radius = length(p);
                float rim = saturate(.5 + (.712 - radius) * sharpness);
                float disk = saturate(.5 + (.66 - radius) * sharpness);
                float x = abs(p.x);
                float peaks = max(.455 - 1.85 * x, .85 * x - .135);
                float crown = min(.414 + .23 * p.y - x, min(p.y + .172, peaks - p.y));
                float band = min(.355 - x, .061 - abs(p.y + .292));
                float mark = saturate(.5 + max(crown, band) * sharpness);
                color = lerp(color, gold, rim);
                color = lerp(color, ink, disk);
                color = lerp(color, lerp(gold, cream, .34 + .66 * inside), mark);
                float detail = max(max(frame, keyline), max(diamond, rim));
                float alpha = lerp(.62 + .17 * inside, .94, detail);
                return half4(color, alpha * fade);
            }

            // 가장 밝은 고리의 반지름은 낙하 지점에서 잰 실제 충격파 판정 거리다.
            half4 Smash(float2 board)
            {
                if (_Drill.w < 0) return 0;
                float d = _Drill.w - length(board * 6 - _Drill.yz);
                float aa = clamp(fwidth(d), .01, .3);
                float crest = 1 - smoothstep(.16, .23 + aa, abs(d));
                float wake = 1 - smoothstep(.035, .085 + aa, abs(d - 1.45));
                float glow = smoothstep(-.44, 0, d) * (1 - smoothstep(.24, 1.35, d));
                half3 color = lerp(half3(1, .28, .006), half3(1, .915, .45), max(crest, wake * .64));
                return half4(color, max(crest, max(wake * .8, glow * .83)));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                int kind = (int)_Drill.x;
                if (kind >= 6) return KingsSquare(i.board);
                if (kind == 4) return Smash(i.board);

                float flash = saturate(_Drill.w);
                float t = flash > 0 ? 1 : saturate(_Drill.z);
                float fade = flash > 0 ? smoothstep(0, .58, flash) : 1;

                int parity = (int)_Drill.y;
                // 2×2 체크무늬는 좌표부터 절반으로 줄여 음수 칸도 같은 방향으로 묶는다.
                float2 grid = kind == 5 ? i.board * .5 : i.board;
                int2 cell = (int2)floor(grid);
                float2 gap = .5 - abs(frac(grid) - .5);
                bool riskX = (cell.x & 1) == parity;
                bool riskY = (cell.y & 1) == parity;
                bool danger = ((cell.x + cell.y) & 1) == parity;
                float edge = min(gap.x, gap.y);
                if (kind == 1)
                {
                    danger = riskX;
                    edge = gap.x;
                }
                else if (kind == 2)
                {
                    danger = riskY;
                    edge = gap.y;
                }
                else if (kind == 3)
                {
                    // 두 줄이 교차하는 곳은 내부에 경계선을 긋지 않는다.
                    danger = riskX || riskY;
                    edge = max(riskX ? gap.x : 0, riskY ? gap.y : 0);
                }
                float aa = clamp(fwidth(edge), .001, .045);
                float stripe = (i.board.x + i.board.y) * 3;
                float blur = max(fwidth(stripe), .002);
                if (!danger) return 0;

                // 위험 칸에만 빗금을 깐다. 멀리서 빗금이 겹치면 붉은 면과 경계만 남긴다.
                float hatch = 1 - smoothstep(.13 - .5 * blur, .13 + .5 * blur, abs(frac(stripe) - .5));
                hatch *= 1 - smoothstep(.16, .5, blur);
                // 이동선이 붉은 테두리에 닿을 때 발동한다.
                float front = .5 * (1 - t);
                float width = kind == 5 ? .008 : .016;
                float rim = 1 - smoothstep(width, width + aa, edge);
                float sweep = 1 - smoothstep(.62 * width, .62 * width + aa, abs(edge - front));
                float filled = smoothstep(-aa, aa, edge - front);

                half3 red = lerp(half3(.72, .006, .024), half3(.96, .014, .018), t * t);
                red = lerp(red, half3(.18, .002, .012), hatch * .82);
                half3 outline = lerp(half3(.97, .036, .048), half3(1, .34, .29), max(sweep, flash));
                float stroke = max(rim, sweep);
                float alpha = lerp(.46 + .1 * t + .08 * filled + .1 * flash + .08 * hatch, .9, stroke);
                return half4(lerp(red, outline, stroke), alpha * fade);
            }
            ENDHLSL
        }
    }
}
