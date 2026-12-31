Shader "Checkmate/CourtSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.ray = positionOS.xyz;
                return o;
            }

            float HashCell(float2 p)
            {
                float3 n = frac(p.xyx * float3(.1031, .1030, .0973));
                n += dot(n, n.yzx + 33.33);
                return frac((n.x + n.y) * n.z);
            }

            float SoftBand(float x, float width)
            {
                x /= width;
                return exp2(-x * x);
            }

            // 중앙과 가장자리의 초점이 살짝 다른 먼지 입자
            float Motes(float2 uv, float seed)
            {
                float2 id = floor(uv);
                float h = HashCell(id + seed);
                float light = 0;
                UNITY_BRANCH if (h >= .79)
                {
                    float2 phase = 6.28 * float2(h, HashCell(id - seed));
                    float2 center = .5 + .30 * sin(phase + _Time.y * float2(.13,.25));
                    float d = length(frac(uv) - center);
                    float r = .018 + .072 * pow(HashCell(id + 4), 3);
                    float disc = 1 - smoothstep(.34 * r, 1.26 * r, d);
                    float flicker = .67 + .33 * sin(_Time.y + h * 260);
                    light = disc * flicker * (.015 / r);
                }
                return light;
            }

            float Shafts(float u, float h)
            {
                float beam = SoftBand(u, .145) * .33 + SoftBand(u - .021, .038) * .35;
                beam += .24 * SoftBand(u + .079, .018) + .14 * SoftBand(u - .131, .027);
                return beam * smoothstep(-.12, .82, h) * (.88 + .12 * sin(u * 186));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                // 원통형 대전의 벽과 만나는 위치를 구해 이동 시 배경 시차를 만든다.
                float2 eye = _WorldSpaceCameraPos.xz / 115;
                float2 d = ray.xz / max(length(ray.xz), .0001);
                float along = dot(eye, d);
                float t = sqrt(1 + along * along - dot(eye, eye)) - along;
                float2 wall = eye + d * t;
                float u = atan2(wall.x, wall.y);
                float h = _WorldSpaceCameraPos.y / 115 + ray.y * t / max(.35, length(ray.xz));
                float2 coord = float2(u, h);
                float elevation = smoothstep(-.07, .18, h) * (1 - smoothstep(.66, 1.18, h));

                // 어둠 속의 기둥과 높은 창문
                float col = frac(u * (22 / 6.2831853) + .5) - .5;
                float pier = smoothstep(.205, .395, abs(col));
                float reveal = SoftBand(col + .315, .058);
                float mullion = smoothstep(.041, .091, abs(col));
                float arch = smoothstep(.45, .76, h) * (1 - smoothstep(.85, .98, h + col * col));
                float panes = arch * (1 - pier) * (.51 + .49 * mullion);
                float3 cool = float3(.028, .076, .105);
                float3 warm = float3(1, .564, .215);
                float3 color = float3(.0014, .0033, .0065);
                color += cool * (.095 + .19 * reveal - .085 * pier) * elevation;
                color += cool * .058 * SoftBand(h - .40, .018) * (1 - pier);
                color += cool * .118 * SoftBand(h - .064, .096);
                color += cool * panes * (.42 + 1.7 * SoftBand(u - .46, .38));
                color += warm * panes * .71 * SoftBand(u + .46, .19);

                float left = Shafts(u + .56 * (h - .76) + .49, h);
                float right = Shafts(u - .48 * (h - .78) - .57, h);
                float shaft = left + right * .23;
                float haze = .047 * SoftBand(u + .31, .47) * SoftBand(h - .68, .46);
                color += warm * (.34 * shaft + haze);
                color += cool * .19 * SoftBand(h - .26, .25) * (1 - .63 * pier);
                float motes = Motes(coord * 11, 3.71) + Motes(coord * 21, .41) * .54;
                color += warm * motes * (.28 + 4.7 * shaft);
                color *= 1 - smoothstep(1, 1.6, h);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
