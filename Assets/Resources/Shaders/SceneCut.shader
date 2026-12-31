Shader "Checkmate/SceneCut"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Slide ("Slide", Range(0,2)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _Slide;
            struct Screen { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Screen Vert(float3 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Screen o;
                o.positionCS = TransformObjectToHClip(vertex);
                o.uv = uv;
                return o;
            }

            half4 Frag(Screen i) : SV_Target
            {
                // 엇갈린 띠 사이로 체크무늬와 얇은 종이 단면이 보인다.
                float2 uv = i.uv;
                float lane = floor((uv.y + .21 * uv.x) * 10);
                float x = uv.x - .24 * uv.y - .38;
                float sweep = 1.75 * (_Slide - 1) + (frac(lane * .618) - .5) * .24;
                float d = .849 - abs(x - sweep);
                clip(d);
                float2 q = floor(float2((x - sweep) * 18, (uv.y + .21 * uv.x) * 10));
                float chess = step(.25, frac(.5 * (q.x + q.y)));
                half3 c = lerp(half3(.003,.003,.006), half3(.018,.01,.019), chess);
                if (d < .17) c = lerp(half3(.38,.005,.016), half3(.9,.008,.035),chess);
                if (d < .018 || (d > .21 && d < .218)) c = half3(1,.95,.78);
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
