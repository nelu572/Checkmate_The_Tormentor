Shader "Checkmate/CombatWarning"
{
    Properties
    {
        _Attack ("Attack", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Attack; // 반경, 예고 진행도, 부채꼴 여부, 충격파 여부
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                float2 world : TEXCOORD1;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(vertex);
                o.positionCS = TransformWorldToHClip(world);
                o.local = vertex.xz * (_Attack.x + .6);
                o.world = world.xz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float r = length(i.local);
                float inner = _Attack.x - r;
                // 부채꼴 중심선에서 좌우로 82도 벌어진 두 경계선까지의 거리
                float side = .990268 * i.local.y - .139173 * abs(i.local.x);
                float boundary = _Attack.z > .5 ? min(inner, side) : inner;
                float edge = abs(boundary);
                float aa = min(.18, fwidth(boundary));
                float t = _Attack.y;
                float wave = _Attack.w;
                float width = lerp(.072, .19, wave);
                float rim = 1 - smoothstep(width, width + .04 + aa, edge);
                float bloom = exp(-edge * lerp(8, 4, wave));
                float charge = 1 - smoothstep(.03, .115 + aa, abs(r - _Attack.x * t));
                float inside = smoothstep(0, .045, boundary) * (1 - wave);
                float alpha = saturate(.87 * rim + .54 * bloom + inside * (.125 + .22 * t + .51 * charge));
                half3 col = lerp(half3(1, .036, .006), half3(2.2, .35, .022), rim + .3 * inside * charge);
                col += half3(.4, .49, .16) * rim * (wave + (1 - wave) * pow(t, 5));
                clip(24.95 - max(abs(i.world.x), abs(i.world.y)));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
