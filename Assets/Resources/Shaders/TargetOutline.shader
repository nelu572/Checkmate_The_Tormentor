Shader "Checkmate/TargetOutline"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                half fog : TEXCOORD0;
            };

            Varyings Vert(float3 vertex : POSITION, float3 normal : NORMAL, float2 part : TEXCOORD3)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(vertex);
                // 부위 번호가 없는 킹의 십자가와 룩의 흉벽은 모서리가 벌어지지 않게 꼭짓점 방향으로 민다.
                float3 axis = part.x == 0 ? vertex : normal;
                float3 view = TransformWorldToViewDir(TransformObjectToWorldNormal(axis));
                float4 delta = mul(UNITY_MATRIX_P, float4(view, 0));
                float2 dir = (delta.xy * o.clip.w - o.clip.xy * delta.w) * _ScaledScreenParams.xy;
                dir *= rsqrt(max(dot(dir, dir), .00001));

                // 조준하거나 가까이 다가가도 선은 화면에서 한두 픽셀만 차지한다.
                float pixels = clamp(_ScaledScreenParams.y * .0012, 1, 2);
                o.clip.xy += dir * (2 * pixels / _ScaledScreenParams.xy) * o.clip.w;
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 gold = half3(2.3, 1.02, .065) * (.67 + .035 * sin(_Time.y * 3.5));
                return half4(MixFog(gold, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
