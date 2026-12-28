Shader "Checkmate/PieceInk"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 normal : TEXCOORD0; float depth : TEXCOORD1; };
            Varyings Vert(float3 vertex : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                float3 v = TransformWorldToView(TransformObjectToWorld(vertex));
                o.positionCS = TransformWViewToHClip(v);
                o.normal = mul((float3x3)UNITY_MATRIX_V, TransformObjectToWorldNormal(normal));
                o.depth = -v.z / 46;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float key = dot(n, normalize(float3(-.83, .72, .48)));
                float rim = dot(n, normalize(float3(.91, .5, -.22)));
                float tone = saturate(.42 + .65 * key);
                if (rim > .62 || abs(n.z) < .18) tone = .92;
                return half4(tone, i.depth, max(.0, n.z), 1);
            }
            ENDHLSL
        }
    }
}
