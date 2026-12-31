Shader "Checkmate/TurnedWood"
{
    Properties
    {
        _BaseColor("Wood", Color) = (1,.76,.48,1)
        _Gloss("Varnish", Range(0,1)) = .53
        _UseUV("Use mesh UV", Float) = 0
        [HideInInspector] _PawnDamage("Pawn damage", Vector) = (0,0,0,0)
        [HideInInspector] _PawnFlash("Pawn flash", Vector) = (0,0,0,0)
        [HideInInspector] _LegFlash("Leg flash", Vector) = (0,0,0,0)
        [HideInInspector] _CrownLight("Crown light", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Gloss;
                float _UseUV;
                float4 _PawnDamage;
                float4 _PawnFlash;
                float4 _LegFlash;
                float _CrownLight;
            CBUFFER_END

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half fog : TEXCOORD3;
                float vertical : TEXCOORD4;
                float4 pawn : TEXCOORD5;
                half flash : TEXCOORD6;
                half crown : TEXCOORD7;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0,
                float4 piece : TEXCOORD3)
            {
                Varyings o;
                // 스키닝된 기물의 나뭇결은 메시의 UV에 고정한다.
                o.local = _UseUV > .5 ? float3(uv.x, uv.y, 0) : positionOS.xyz;
                o.pos = TransformObjectToWorld(positionOS.xyz);
                o.clip = TransformWorldToHClip(o.pos);
                o.normal = TransformObjectToWorldNormal(normalOS);
                o.fog = ComputeFogFactor(o.clip.z);
                o.vertical = _UseUV > .5 ? 0 : normalOS.y;
                o.pawn = 0;
                o.flash = 0;
                o.crown = piece.x < 0 ? piece.y * _CrownLight : 0;
                if (piece.x >= 1 && piece.x <= 4)
                {
                    int index = (int)piece.x - 1;
                    o.pawn = float4(piece.yzw, _PawnDamage[index]);
                    o.flash = _PawnFlash[index];
                }
                else if (piece.x >= 5 && piece.x <= 8)
                    o.flash = _LegFlash[(int)piece.x - 5];
                return o;
            }

            float Hash(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031, .1030, .0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }

            float Noise(float2 p)
            {
                float2 q = floor(p);
                float2 a = smoothstep(0, 1, frac(p));
                return lerp(lerp(Hash(q), Hash(q + float2(1,0)), a.x),
                    lerp(Hash(q + float2(0,1)), Hash(q + 1), a.x), a.y);
            }

            // 폰의 목에서 갈라진 결이 손상도에 따라 위아래로 번진다.
            half3 Fracture(half3 wood, float3 p, float damage)
            {
                float turn = atan2(p.z, p.x) * (6 / TWO_PI);
                float h = p.y;
                float grain = turn + .65 * Noise(float2(5, h * 3.9)) + .19 * Noise(float2(2, h * 16));
                float seam = frac(grain + .5) - .5;
                float branch = abs(seam - .54 * (frac(h * 1.35 + .25 * floor(grain + .5)) - .5));
                float cut = min(abs(seam), branch * 1.6 + .017);
                float extent = .32 + 1.75 * damage + .28 * Noise(p.xz * 4);
                float mask = 1 - smoothstep(extent - .23, extent, abs(h - 1.45));
                float edge = mask * (1 - smoothstep(.055, .10, cut));
                float core = mask * (1 - smoothstep(.012, .041, cut));
                half3 charred = wood * lerp(half3(.80,.48,.29), half3(.49,.19,.10), damage);
                return lerp(charred, half3(.034,.008,.003), edge) + core * half3(2.8, .82, .11);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 기물별 로컬 좌표에 나이테를 새겨 말이 기울거나 회전해도 결이 따라간다.
                float3 p = input.local;
                float2 crossSection = p.xz + float2(.49, -.26) + p.y * float2(.046, -.06);
                float2 grain = float2(length(crossSection), p.y);
                grain.x += .029 * Noise(grain * float2(7, 2.4)) + .008 * Noise(grain * float2(27, 5.1));
                float rings = grain.x * 161 + 1.45 * Noise(grain * float2(40, 4));
                float hair = Noise(grain * float2(765, 16));
                float pores = Noise(grain * float2(1240, 85));
                float band = pow(saturate(.5 + .5 * sin(rings)), 5);
                float detail = 1 - smoothstep(.2, 1.7, fwidth(grain.x) * 650);
                float fiber = 1.03 - .095 * band + .14 * (Noise(grain * float2(101, 6)) - .5)
                    + detail * (.21 * (hair - .5) - .16 * smoothstep(.76, .94, pores));
                half3 wood = _BaseColor.rgb * fiber;
                wood *= lerp(half3(.90,.72,.52), 1, saturate(1 + input.vertical));
                // 받침 밑면 가장자리에는 어두운 펠트를 남긴다.
                if (_UseUV < .5 && p.y < .018 && p.y >= 0 && length(p.xz) < .293 && length(p.xz) > .19)
                    wood *= half3(.14,.12,.1);

                Light key = GetMainLight(TransformWorldToShadowCoord(input.pos));
                float3 n = normalize(input.normal);
                float3 v = GetWorldSpaceNormalizeViewDir(input.pos);
                float3 l = key.direction;
                float3 h = SafeNormalize(l + v);
                float nl = saturate(dot(n, l));
                float nv = saturate(dot(n, v));
                float nh = saturate(dot(n, h));
                float shadow = key.shadowAttenuation;
                float fresnel = .037 + .89 * pow(1 - nv, 5);
                float gloss = _Gloss + detail * .052 * (hair - .5);
                float reflection = pow(nh, lerp(34, 300, gloss)) * (gloss * 12) + pow(nh, 18) * .56;
                half3 indirect = lerp(half3(.145,.083,.041), half3(.33,.37,.43), n.y * .5 + .5);
                float bounce = saturate(dot(n, normalize(float3(.78,.23,-.52))));
                half3 color = wood * (indirect + bounce * half3(.056,.075,.112));
                color += (wood * nl * .78 + reflection * fresnel) * key.color * shadow;

                // 넓은 면광원 두 개가 칠한 나무의 곡면에 맺히는 반사
                float3 r = reflect(-v, n);
                float amber = smoothstep(.45, .99, r.z) * smoothstep(-.45, .4, r.y);
                float softbox = exp(-44 * pow(abs(r.x + .72), 2)) * smoothstep(-.32, .85, r.y);
                float rim = pow(1 - nv, 2) * saturate(dot(n,normalize(float3(1,.6,.2))));
                color += half3(1,.61,.24) * (fresnel * amber * 1.28 + rim * .44) * gloss;
                color += half3(.74,.85,1) * softbox * fresnel * gloss * 2.1;
                if (input.pawn.w > 0)
                    color = Fracture(color, input.pawn.xyz, input.pawn.w);
                color += input.flash * input.flash * half3(3.6, 2.4, 1.25);
                color += input.crown * half3(2.3, 1.02, .065) * (.68 + rim + .17 * sin(_Time.y * 14));
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
