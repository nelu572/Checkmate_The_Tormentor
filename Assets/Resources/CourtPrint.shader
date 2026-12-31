Shader "Checkmate/CourtPrint"
{
    Properties
    {
        [PerRendererData] _MainTex ("Portrait", 2D) = "white" {}
        _Enter ("Enter", Range(0,1)) = 1
        _Print ("Print", Range(0,1)) = 1
        _Shift ("Shift", Vector) = (0,0,0,0)
        _Shake ("Shake", Vector) = (0,0,0,0)
        _Scroll ("Scroll", Float) = 0
        _Page ("Page", Float) = 0
        _Swap ("Swap", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _Enter, _Print, _Page, _Scroll, _Swap;
            float2 _Shift, _Shake;
            struct Screen { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Screen Vert(float3 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Screen o;
                o.positionCS = TransformObjectToHClip(vertex);
                o.uv = uv;
                return o;
            }

            float Hash(float2 p) { return frac(52.982 * frac(dot(p, float2(.06711,.00584)))); }
            float Rule(float distance, float halfWidth)
            {
                float aa = .5 * fwidth(distance);
                return 1 - smoothstep(halfWidth - aa, halfWidth + aa, abs(distance));
            }
            float Dots(float2 p, float radius)
            {
                float2 q = frac(float2(p.x - p.y, p.x + p.y)) - .5;
                float d = length(q);
                return 1 - smoothstep(radius - .045, radius + .045, d);
            }
            half4 SamplePiece(float2 uv)
            {
                float2 d = abs(uv - .5);
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * step(max(d.x, d.y), .5);
            }
            half4 Frag(Screen i) : SV_Target
            {
                float2 size = _ScreenParams.xy / min(_ScreenParams.x / 1920, _ScreenParams.y / 1080);
                float2 screenUV = i.uv - _Shake * (size.y / size);
                float2 p = (screenUV - .5) * size;
                bool won = _Page == 1, lost = _Page == 2;
                half3 ink = half3(.046,.036,.062);
                half3 paper = half3(1,.975,.88);
                half3 red = half3(.963,.052,.157);
                half3 deep = half3(.55,.015,.104);
                half3 yellow = half3(1,.815,.12);
                half3 base = won ? yellow : red;

                // 흑백 잉크와 망점, 깨진 체크무늬를 어긋나게 겹쳐 인쇄한다.
                float grain = Hash(floor(p * .86));
                half3 bg = base;
                float density = saturate((p.x * .63 + p.y + 340) / 1250);
                bg = lerp(bg, won ? half3(.94,.5,.07) : deep, Dots(p / 14, density * .42) * .52);
                float2 board = float2(p.x - p.y * .39, p.y + p.x * .24);
                float2 cell = floor((board + float2(46 - 16 * _Scroll, 15)) / float2(154,143));
                float dark = step(.25, frac(.5 * (cell.x + cell.y)));
                if (cell.y >= 2 && dark > 0) bg = lerp(bg, ink, cell.y >= 3 ? .96 : .55);
                // 바탕을 자르는 선 위에 흰 선을 그려 두 면 사이로 체크무늬가 새지 않게 한다.
                float strip = p.y - p.x * .31 - 106;
                if (strip < 30) bg = ink;
                if (strip < 0 && strip > -500)
                    bg = ink + half3(.23,.18,.25) * Dots(p / 13, .21 + .2 * dark);
                bg = lerp(bg, paper, Rule(strip, 8));
                bg = lerp(bg, paper, Rule(strip + 500, 3));

                // 검은 면이 먼저 열려 제목을 받치고, 기물은 오른쪽으로 따라간다.
                float remaining = 1 - _Enter;
                float slash = p.x - .49*p.y + 111 + 1120 * remaining * remaining;
                if (slash < 0)
                {
                    float t = saturate((-slash + p.y - 580) / 1024);
                    bg = ink + half3(.22,.19,.24) * Dots(p / 12, t * .58) * smoothstep(0, 180, p.y);
                }
                float divider = Rule(slash, 11.5);
                bg = lerp(bg, paper, divider);
                if (p.y < -348 + p.x * .21) bg = ink;
                if (p.y < -430 - p.x * .16) bg = red;
                float band = p.y - p.x * .165 + 427;
                if (band < 0 && band > -95)
                {
                    float2 cut = floor(float2((p.x-.42*p.y + 58 * _Scroll) / 51,band / 41));
                    bg = band > -82 ? lerp(ink,paper,step(.25,frac(.5*(cut.x+cut.y)))) : ink;
                }
                bg = lerp(bg, paper, Rule(band, 3));

                // 선택 직후 기물만 비스듬히 밀어 넣고 포스터의 체크무늬는 고정한다.
                float punch = _Swap * _Swap;
                float height = lerp(size.y, _Page == 0 ? 1426 : 1230, _Enter) * (1 + .055 * punch);
                float2 pixel = 1 / (height * float2(1.2, 1));
                float2 seat = lost ? float2(522, -99) : won ? float2(405, -32) : float2(422, -100);
                float2 uv = (p - seat * _Enter - _Shift - float2(126, 37) * punch) * pixel + .5;
                half4 art = SamplePiece(uv);
                half4 up = SamplePiece(uv + float2(0,2) * pixel);
                half4 left = SamplePiece(uv - float2(2,0) * pixel);
                float border = max(max(SamplePiece(uv + pixel*float2(9,4)).a, SamplePiece(uv + pixel*float2(-9,3)).a),
                                   max(SamplePiece(uv + pixel*float2(1,10)).a, SamplePiece(uv + pixel*float2(1,-10)).a));
                // 흰 외곽선과 배경의 사선이 만나는 곳은 검은 잉크로 구분한다.
                float shadow = SamplePiece(uv + float2(-21,18)*pixel).a;
                float rim = SamplePiece(uv + float2(19,-16)*pixel).a;
                if (_Swap > 0 && SamplePiece(uv + float2(70, 19) * _Swap * pixel).a > .5)
                    bg = yellow;
                if (max(shadow, rim) > .5) bg = lerp(ink, bg, divider);
                if (border > .5) bg = paper;
                if (art.a > .2)
                {
                    // 씬의 음영과 깊이 차이로 빛, 어둠, 종이의 세 단계를 나눈다.
                    float d = max(abs(art.g-up.g),abs(art.g-left.g));
                    float den = saturate(1.05 - art.r * 1.33);
                    half3 fill = lerp(paper, lost ? red : won ? red : base, 1 - smoothstep(.46,.68,art.r));
                    fill = lerp(fill,ink, Dots(p / 9, den * .69));
                    if (art.r < .28 || d > .016 || art.b < .06) fill = ink;
                    if (art.r > .98) fill = half3(1,1,.98);
                    bg = lerp(bg,fill,smoothstep(.2,.85,art.a));
                }
                // 착지한 기물은 바로 찍고, 체스판은 발밑에서 위로 덮는다.
                float sweep = abs(dot(screenUV - float2(.46,.12), float2(-.28,1)));
                float edge = lerp(-.02, 1.11, _Print) - sweep + (grain - .5) * .018;
                float screen = Dots(p / 14, .39);
                float subject = step(.5, max(art.a, border));
                float alpha = max(subject, smoothstep(-.04, .024, edge + (screen - .5) * .042));
                bg = lerp(bg, paper, (1 - smoothstep(.006, .034, abs(edge - .012))) * (1 - subject));
                bg *= .954 + grain * .08;
                #ifndef UNITY_COLORSPACE_GAMMA
                    bg = SRGBToLinear(bg);
                #endif
                return half4(bg, alpha);
            }
            ENDHLSL
        }
    }
}
