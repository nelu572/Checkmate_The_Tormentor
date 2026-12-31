Shader "Checkmate/ContactShadow"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float opacity : TEXCOORD1;
                float2 coord : TEXCOORD2;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 center = TransformObjectToWorld(0);
                o.uv = vertex.xz;
                o.opacity = 1 - smoothstep(.06, 2.65, center.y);
                o.coord = center.xz + vertex.xz * (1 + center.y * .3) * length(unity_ObjectToWorld._m00_m10_m20);
                o.positionCS = o.opacity > 0 ? TransformWorldToHClip(float3(o.coord.x,.012,o.coord.y)) : float4(2, 2, 2, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(25.4 - max(abs(i.coord.x), abs(i.coord.y)));
                float r = length(i.uv);
                float edge = .48 * (1 - smoothstep(.38, .56, r)) + .52 * (1 - smoothstep(.28, 1, r));
                return half4(.004, .001, 0, i.opacity * edge * .76);
            }
            ENDHLSL
        }
    }
}
