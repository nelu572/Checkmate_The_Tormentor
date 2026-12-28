Shader "Checkmate/AttackEcho"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-30" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4x4 _Pose[24];
                float4 _Tint; // 남은 수명 비율, 분노 여부, 근접 잔상 여부
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 shade : TEXCOORD0;
            };

            Varyings Vert(float3 vertex : POSITION, float3 normal : NORMAL, float2 bone : TEXCOORD0)
            {
                Varyings o;
                float4x4 pose = _Pose[(int)bone.x];
                float4 world = mul(pose, float4(vertex, 1));
                // 근접 잔상에서 제외한 기물은 영행렬로 전달된다.
                if (world.w == 0)
                {
                    o.positionCS = float4(2, 2, 2, 1);
                    o.shade = 0;
                    return o;
                }
                float3 n = SafeNormalize(mul((float3x3)pose, normal));
                float3 view = TransformWorldToView(world.xyz + (.048 * (1 - _Tint.z)) * n);
                float3 axis = mul((float3x3)UNITY_MATRIX_V, n);
                o.positionCS = TransformWViewToHClip(view);
                o.shade.x = abs(dot(axis, SafeNormalize(view)));
                o.shade.y = axis.x - .45 * axis.y;
                o.shade.z = _Tint.z > 0 ? smoothstep(.9, 3, -view.z) : smoothstep(3.2, 7, -view.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // 팔과 폰은 원목의 명암만 옅게 남겨서 실제 기물의 윤곽과 움직임을 살린다.
                if (_Tint.z > 0)
                {
                    half shade = saturate(.5 - .45 * i.shade.y);
                    half3 wood = lerp(half3(.20, .066, .022), half3(.93, .54, .24), shade);
                    half alpha = lerp(.16, .08, saturate(i.shade.x));
                    return half4(wood, alpha * _Tint.x * i.shade.z);
                }

                // 실루엣 양쪽에 서로 다른 색의 테두리를 두고 안쪽은 사선으로 비워 둔다.
                float rim = 1 - smoothstep(.17, .24, i.shade.x);
                float band = 1 - smoothstep(.38, .43, i.shade.x);
                float stripe = frac(dot(i.positionCS.xy, float2(1, .54)) / 7);
                float hatch = smoothstep(.63, .8, stripe) * (1 - smoothstep(.88, 1, stripe));
                float side = step(0, i.shade.y);
                half3 ink = lerp(half3(.095, .023, .006), half3(.17, .001, .016), _Tint.y);
                half3 fire = lerp(half3(1.48, .39, .028), half3(1.6, .026, .004), _Tint.y);
                half3 flash = lerp(half3(1.8, 1.43, .81), half3(2, 1.78, 1.58), _Tint.y);
                half3 color = lerp(ink, fire, saturate(hatch + band * (1 - side) * .58));
                color = lerp(color, lerp(fire, flash, side * _Tint.x), rim);
                float opacity = .068 + hatch * .14 + band * .2 + rim * .47;
                return half4(color, opacity * _Tint.x * i.shade.z);
            }
            ENDHLSL
        }
    }
}
