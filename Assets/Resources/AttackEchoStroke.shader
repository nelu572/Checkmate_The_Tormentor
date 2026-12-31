Shader "Checkmate/AttackEchoStroke"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-15" "RenderType"="Transparent" "DisableBatching"="True" }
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
                float4 _Points[52];
                float _Rage;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 stroke : TEXCOORD0;
                float visibility : TEXCOORD1;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o = (Varyings)0;
                o.positionCS.w = 1;
                int k = (int)vertex.z;
                float3 view;
                if (k < 44)
                {
                    // 궤적마다 12개 표본을 잇는 11개 사각형을 시선에 수직으로 펼친다.
                    int lineIndex = (int)((uint)k / 11u);
                    int first = k + lineIndex;
                    float4 a = _Points[first];
                    float4 b = _Points[first + 1];
                    if (min(a.w, b.w) <= 0) return o;
                    float4 p = lerp(a, b, vertex.y);
                    int j = first + (int)vertex.y;
                    float4 before = _Points[max(0, j - 1)];
                    float4 after = _Points[min(47, j + 1)];
                    int along = j - lineIndex * 12;
                    float3 head = along == 0 ? p.xyz : before.xyz;
                    float3 tail = along == 11 || after.w <= 0 ? p.xyz : after.xyz;
                    // 시점으로 곧장 다가오는 기물도 화면에 투영된 궤적과 직각으로 펼친다.
                    float3 h = TransformWorldToView(head);
                    float3 t = TransformWorldToView(tail);
                    float2 tangent = h.xy * max(.01, -t.z) - t.xy * max(.01, -h.z);
                    float2 normal = float2(-tangent.y, tangent.x) * rsqrt(max(.00001, dot(tangent, tangent)));
                    view = TransformWorldToView(p.xyz);
                    view.xy += normal * vertex.x * min(.49, abs(view.z) * .13) * p.w;
                    o.stroke = float4(vertex.x, vertex.y, p.w, 0);
                    o.visibility = smoothstep(.8, 3.5, -view.z);
                }
                else
                {
                    float4 p = _Points[k + 4];
                    if (p.w <= 0) return o;
                    view = TransformWorldToView(p.xyz);
                    // 착지한 기물의 바닥 위로만 섬광이 뻗는다.
                    float scale = min(1, abs(view.z) * .125) * (1 - .49 * p.w * p.w);
                    view.xy += vertex.xy * float2(3.5, 2.65) * scale;
                    o.stroke = float4(vertex.xy, p.w, k - 43);
                    o.visibility = smoothstep(1.4, 4.2, -view.z);
                }
                o.positionCS = TransformWViewToHClip(view);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.stroke.xy;
                float life = i.stroke.z;
                float edge, hot;
                if (i.stroke.w > 0)
                {
                    // 타점에서 길이가 다른 먹선이 방사형으로 뻗었다가 중심부터 걷힌다.
                    float angle = atan2(uv.y, uv.x) * 4.14 + i.stroke.w;
                    float r = length(uv);
                    float reach = .61 + .39 * frac(17.73 * sin(floor(angle) * 2.19));
                    float cut = abs(frac(angle) - .5) * 2;
                    edge = r / reach + cut * (1.1 + .7 * r);
                    hot = (1 - smoothstep(.46, .76, edge)) * smoothstep(.36, .82, life);
                    life *= smoothstep(.56 * (1 - life), .64 * (1 - life) + .09, r);
                }
                else
                {
                    float slash = abs(uv.x + .22) * 1.95;
                    float thread = abs(uv.x - .63) * 9;
                    edge = min(slash, thread);
                    hot = 1 - smoothstep(.17, .37, slash);
                    hot = max(hot, .72 * (1 - smoothstep(.22, .56, thread)));
                }
                float alpha = (1 - smoothstep(.87, 1, edge)) * life * i.visibility;
                half3 fire = lerp(half3(1.65, .43, .016), half3(1.95, .043, .009), _Rage);
                half3 flash = lerp(half3(2.4, 1.93, .99), half3(2.7, 2.05, 1.12), _Rage);
                half3 color = lerp(fire, half3(.075, .003, .008), smoothstep(.68, .74, edge));
                return half4(lerp(color, flash, hot), alpha);
            }
            ENDHLSL
        }
    }
}
