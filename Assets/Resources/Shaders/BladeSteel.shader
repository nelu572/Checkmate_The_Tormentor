Shader "Checkmate/BladeSteel"
{
    Properties
    {
        _Tint ("Metal", Color) = (1, 1, 1, 1)
        _Blade ("Blade", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Blade;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 eye : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };
            Varyings Vert(float3 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(vertex);
                o.positionCS = TransformWorldToHClip(world);
                o.normalWS = TransformObjectToWorldNormal(normal);
                o.eye = GetWorldSpaceViewDir(world);
                o.uv = uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // 어두운 방의 천창과 바닥을 반사하는 금속 표면
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.eye);
                float3 r = reflect(-v, n);
                float rim = pow(1 - saturate(dot(n, v)), 3);
                float glint = exp2(-29 * abs(dot(r, float3(.46,.84,.27)) - .46));
                float ceiling = smoothstep(-.12, .84, r.y);
                float shine = .08 + .58 * ceiling + .29 * rim + 1.35 * glint;
                if (_Blade < .5)
                    return half4(_Tint.rgb * shine + half3(.32,.18,.06) * glint, 1);

                // UV의 x는 중심에서 날 끝까지의 부호 있는 비율, y는 검신을 따른 거리다.
                float x = abs(i.uv.x);
                float y = i.uv.y;
                float h = y + .048 * i.uv.x + .10 * r.x + .085 * r.z;
                float highlight = exp2(-11 * abs(h - .42)) + .9 * exp2(-17 * abs(h - .97));
                float polish = .96 + .027 * sin(131 * i.uv.x + y) + .014 * sin(258 * i.uv.x - 4 * y);
                float facet = i.uv.x > 0 ? .46 : 1;
                float metal = (.115 + .70 * highlight + .28 * shine) * facet * polish;
                metal *= .20 + .80 * smoothstep(.12, .28, x);
                metal += smoothstep(.70, .80, x) * (.23 + .28 * x + .37 * highlight);
                float3 color = float3(.99,.965,.91) * metal;
                color += .56 * smoothstep(.94, 1, x);

                // 중앙 홈 안의 황동 상감은 끝으로 갈수록 가늘게 사라진다.
                float px = min(.15, max(.004, fwidth(i.uv.x)));
                float channel = 1 - smoothstep(.009, .025 + px, abs(x - .174));
                float diamond = x + abs(y - .237) * 6;
                float mark = 1 - smoothstep(.021, .045 + px, abs(diamond - .43));
                float inlay = max(channel * (1 - smoothstep(.66, .90, y)), mark);
                color = lerp(color, float3(1,.56,.17) * (.5 + .72 * highlight), inlay);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
