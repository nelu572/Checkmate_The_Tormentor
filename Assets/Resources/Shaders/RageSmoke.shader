Shader "Checkmate/RageSmoke"
{
    Properties { _Noise ("Noise", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" "DisableBatching"="True" }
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

            TEXTURE2D(_Noise);
            SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Sources[5], _Trails[5];
                float4 _Flow; // 경과 시간과 분노 강도
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 plume : TEXCOORD1;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                int i = (int)vertex.z;
                float3 source = _Sources[i].xyz;
                float3 view = TransformWorldToView(source);
                float depth = -view.z;
                // 킹이 쓰러지거나 카메라가 가까우면 연기를 걷어내고 기물 뒤쪽에만 그린다.
                float fade = smoothstep(3.1, 6.2, source.y) * smoothstep(3.5, 7.5, depth);
                view *= 1 + 1.05 / max(depth, 1);
                float2 drift = TransformWorldToView(_Trails[i].xyz).xy - TransformWorldToView(source).xy;
                float2 size = i == 0 ? float2(3.6, 5.4) : i < 3 ? float2(2.2, 4.4) : float2(1.85, 4.2);
                view.xy += clamp(drift, -1.4, 1.4) * vertex.y + vertex.xy * size;
                view.y -= .62;
                o.positionCS = TransformWViewToHClip(view);
                o.uv = vertex.xy;
                o.plume = float2(i, fade * _Flow.y);
                return o;
            }

            float2 Noise(float2 p)
            {
                float2 uv = (floor(p) + smoothstep(0, 1, frac(p)) + .5) / 64;
                return SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv).rg;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float seed = i.plume.x * 11.73;
                float time = _Flow.x * (1.12 + .17 * sin(seed));
                float2 p = uv * float2(1.75, 3.8) + float2(seed, seed - time);
                // 큰 소용돌이의 흐름에 더 작은 결을 휘어 넣는다.
                float2 curl = Noise(p * .68 + float2(time * .21, 0)) - .5;
                float2 q = p + curl * 1.28;
                float2 billow = Noise(q);
                float detail = Noise(q * 2.4 - billow).x * .26 + Noise(q * 5.8 + curl).y * .12;
                float density = .62 * billow.y + detail;
                float radius = abs(uv.x + .55 * curl.x + .16 * (billow.x - .5));
                float edge = .4 - radius + (density - .5) * 1.65;
                float mask = smoothstep(0, .22, uv.y) * (1 - smoothstep(.48, 1, uv.y));
                mask *= 1 - smoothstep(.6, 1, abs(uv.x));
                float alpha = smoothstep(-.32, .38, edge) * mask * i.plume.y;
                float heat = saturate(.92 - .92 * uv.y + (billow.x - .5) * .72);
                half3 tint = lerp(half3(.037, .002, .008), half3(1.08, .014, .024), heat * heat);
                return half4(tint, alpha * .61);
            }
            ENDHLSL
        }
    }
}
