Shader "Checkmate/CourtBoundary"
{
    Properties
    {
        [HideInInspector] _PlayerLimit ("Player limit", Float) = 23.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PlayerLimit;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 grid : TEXCOORD0;
                float3 fade : TEXCOORD1;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 eye = TransformWorldToObject(_WorldSpaceCameraPos);
                float nearEdge = 1 - smoothstep(2.05, 4.85, _PlayerLimit - eye.z);
                float span = lerp(1.28, 3.12, nearEdge);
                float width = span * (1 + .76 * smoothstep(.14, .85, nearEdge));
                o.fade = float3((vertex.x - eye.x) / width, (vertex.y - .32) / (span * .94), nearEdge);

                // 네 면의 모서리에서 무늬가 교대로 이어지도록 한 면을 짝수 칸으로 나눈다.
                o.grid = vertex.xy * (41.0 / vertex.z);

                // 벽에 붙어도 격자가 무기를 덮지 않도록 시선 방향으로 깊이만 늘린다.
                float depth = vertex.z - eye.z;
                if (depth > 0 && depth < 1.6)
                    vertex = eye + (vertex - eye) * (1.6 / depth);
                o.positionCS = nearEdge > 0 ? TransformObjectToHClip(vertex) : float4(2, 2, 2, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float weight = i.fade.z * (1 - smoothstep(.35, 1.085, length(i.fade.xy)));

                // 인접한 칸이 선 하나를 공유하고 교차점에서도 선이 겹치지 않게 한다.
                float2 pixel = max(fwidth(i.grid), .0001);
                float2 dist = abs(frac(i.grid + .5) - .5);
                float2 radius = max(.006, pixel * .62);
                float2 lines = saturate((radius - dist) / pixel + .5);
                float stroke = max(lines.x, lines.y);

                float2 cell = floor(i.grid);
                float checker = 2 * frac((cell.x + cell.y) * .5);
                float3 tint = lerp(float3(.84, .67, .42), float3(.91, .82, .64), stroke);
                return half4(tint, weight * lerp(checker * .15, .48, stroke));
            }
            ENDHLSL
        }
    }
}
