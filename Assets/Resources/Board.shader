Shader "Checkmate/Board"
{
    Properties
    {
        [HideInInspector] _PlayerLimit ("Player limit", Float) = 23.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PlayerLimit;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(vertex);
                o.positionCS = TransformWorldToHClip(o.world);
                return o;
            }

            float Rand2(float2 p)
            {
                float3 n = frac(p.xyx * float3(.1031, .1030, .0973));
                n += dot(n, n.yzx + 33.33);
                return frac((n.x + n.y) * n.z);
            }

            float Grain(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = lerp(Rand2(i), Rand2(i + float2(1, 0)), f.x);
                float b = lerp(Rand2(i + float2(0, 1)), Rand2(i + 1), f.x);
                return lerp(a, b, f.y);
            }

            // 나뭇결을 따라 휘어지는 섬유와 도장면에 반사된 높은 창의 빛
            float Wood(float2 p, float2 pixel)
            {
                float broad = Grain(p * float2(.43, .14));
                p.x += .49 * broad + .026 * Grain(p * float2(1.9, .8));
                float rings = Grain(p * float2(4.5, .33));
                float threads = Grain(p * float2(36, 1.1));
                float pores = Grain(p * float2(109, 13));
                float variation = .32 * (broad - .5) + .36 * (rings - .5);
                variation += .42 * (threads - .5) * saturate(1 - 16 * pixel.x);
                variation += .29 * (pores - .5) * saturate(1 - 48 * pixel.x);
                return 1 + variation;
            }

            float Pane(float3 ray, float3 axis)
            {
                float3 d = ray - normalize(axis);
                return exp2(-20 * dot(d.xz, d.xz) - 6 * d.y * d.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 cell = floor(p / 6);
                float lightSquare = 2 * frac((cell.x + cell.y) * .5);
                float radius = max(abs(p.x), abs(p.y));
                float outside = radius - 24;
                float seed = Rand2(cell + 11);
                float2 uv = p.yx;
                if (outside > 0)
                {
                    if (abs(p.x) < abs(p.y)) uv = p;
                    seed = .2;
                }
                float2 pixel = max(fwidth(p), .0001);
                float aa = min(max(pixel.x, pixel.y), .1);
                float grain = Wood(uv + 14 * seed, pixel.yx);

                float3 stain = lerp(float3(.049, .018, .008), float3(.54, .299, .139), lightSquare);
                float2 seam = abs(frac(p / 6 + .5) - .5) * 6;
                float joint = min(seam.x, seam.y);
                float band = min(abs(outside - .13), abs(outside - 1.24));
                float brass = 1 - smoothstep(.031, .038 + aa, band);
                if (outside > 0)
                {
                    stain = lerp(float3(.091, .030, .009), float3(.61, .355, .107), brass);
                    joint = min(outside, abs(1.4 - outside));
                }
                stain *= grain * (.92 + seed * .17);
                stain *= .46 + .54 * smoothstep(0, .015 + .23 * aa, joint);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                float3 lit = float3(.17, .185, .235) + sun.color * (.41 * sun.shadowAttenuation);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                float3 ray = reflect(-view, float3(0,1,0));
                float fresnel = .048 + .39 * pow(1 - saturate(view.y), 4);
                float3 image = float3(.019, .039, .062);
                image += float3(1.15, .69, .33) * Pane(ray, float3(-.62, .59, 1));
                image += float3(.30, .47, .67) * Pane(ray, float3(.88, .52, .4));
                image += float3(1.28, .82, .41) * Pane(ray, sun.direction);
                image += float3(.51, .21, .074) * Pane(ray, float3(.2, .28, -1));
                float3 spec = image * fresnel * (.35 + .65 * sun.shadowAttenuation) * grain;
                float pool = 1 - .62 * smoothstep(12, 34, length(p - float2(1, 2)));
                float3 color = (stain * lit + spec) * pool;
                color += brass * float3(.2, .097, .02);

                // 이동 한계에 금선을 두르고 발밑에 가까워진 구간만 체크 무늬가 밝아진다.
                float edge = radius - _PlayerLimit;
                if (edge > -.25 && outside < .1)
                {
                    float2 offset = p - _WorldSpaceCameraPos.xz;
                    float close = 1 - smoothstep(4, 36, dot(offset, offset));
                    float goldLine = 1 - smoothstep(.055 - aa * .5, .055 + aa * .5, abs(edge));
                    float2 tile = floor(p * 4);
                    float check = 2 * frac((tile.x + tile.y) * .5);
                    float bandMask = smoothstep(.04, .065 + aa, edge) * (1 - smoothstep(-.035 - aa, 0, outside));
                    float3 gold = float3(1, .58, .105) * grain;
                    float3 border = float3(.027, .012, .008) * grain + spec * .3;
                    color = lerp(color, border + gold * check * close * .78, bandMask);
                    color = lerp(color, gold * (.55 + close), goldLine);
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
