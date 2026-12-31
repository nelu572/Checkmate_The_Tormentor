Shader "Checkmate/OmegaBlast"
{
    Properties
    {
        _Age ("Age", Float) = 0
        _Counter ("Counter", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-45" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Age, _Counter;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 curl : TEXCOORD2;
                float4 fire : TEXCOORD3;
            };

            Varyings Vert(float3 vertex : POSITION, float4 lobe : TEXCOORD0, float4 shape : TEXCOORD1)
            {
                Varyings o;
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                // 1인칭 근접 피격 때는 연기가 화면을 덮기 전에 위로 흩어진다.
                float room = smoothstep(2.5, 9.0, distance(GetCameraPositionWS(), origin));
                float age = _Age * lerp(1.78, 1, room);
                float t = max(0, age - shape.y);
                float rise = saturate((t + .014) / .184);
                rise = 1 - (1 - rise) * (1 - rise);
                float3 q = vertex * 3.6 + float3(shape.w, shape.w * .51 - t * 4.8, t * 1.9);
                float fold = dot(sin(q + cos(q.yzx)), float3(.45, .35, .20));
                float3 p;
                float3 n;
                if (shape.x == 0)
                {
                    // 섬광은 불덩이 바깥으로 튀어나온 뒤 뿌리부터 가늘어진다.
                    float3 axis = normalize(lobe.xyz);
                    float3 side = normalize(float3(axis.z, 0, -axis.x));
                    float3 across = cross(side, axis);
                    float u = .5 + vertex.y * .5;
                    float3 radial = side * vertex.x + across * vertex.z;
                    float lengthScale = .38 + .62 * smoothstep(0, .107, t);
                    float width = (1 - smoothstep(.085, .265, t)) * lobe.w;
                    p = lobe.xyz * (u * lengthScale) + radial * (width * (1.34 - u));
                    n = radial + axis * .1;
                    o.fire = float4(t, 1.55 - u * .6, room, u);
                }
                else
                {
                    float swell = rise * (1 - .54 * smoothstep(.45, 1.02, t));
                    float3 center = lobe.xyz * (rise + .14 * t);
                    center.y += (1.28 + .46 * sin(shape.w)) * t * t;
                    float3 size = float3(lobe.w, shape.x, lobe.w);
                    p = center + vertex * size * (swell * (1 + .24 * fold));
                    p.xz += lobe.xz * (.13 * vertex.y * rise);
                    n = vertex / size;
                    o.fire = float4(t, shape.z - .24 * vertex.y, room, -1);
                }
                p.xz *= lerp(.57, 1, room) * (1 + .05 * _Counter);
                p.y *= lerp(.68, 1, room) * (1 + .21 * _Counter);
                o.world = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(n);
                o.curl = q;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = i.fire.x;
                float room = i.fire.z;
                float depth = -TransformWorldToView(i.world).z;
                float alpha = smoothstep(.38, 1.86, depth);
                alpha *= 1 - smoothstep(lerp(.16, .62, room), lerp(.48, .98, room), t);
                clip(alpha - .012);
                if (i.fire.w >= 0)
                {
                    float fade = 1 - smoothstep(.11, .26, t);
                    clip(fade - .01);
                    half3 flash = lerp(half3(6.2, 4.6, 1.9), half3(4.0, 1.42, .085), i.fire.w);
                    return half4(flash, fade * alpha);
                }

                // 표면의 큰 굴곡과 잘게 갈라지는 결을 겹쳐 불꽃이 그을음 사이를 파고들게 한다.
                float3 q = i.curl;
                float3 flow = sin(q + cos(q.yzx));
                float rolling = dot(flow, float3(.45, .35, .2));
                float grain = dot(sin(q * 3.17 + flow.yzx * 2), float3(.42, .25, .33));
                float field = rolling + .38 * grain;
                clip(1 - smoothstep(.35, 1.0, t) + .36 * field - .3);

                float3 n = normalize(i.normal);
                float edge = abs(dot(n, GetWorldSpaceNormalizeViewDir(i.world)));
                float rim = 1 - smoothstep(.05, .38, edge);
                float heat = i.fire.y + .34 * field - .31 * rim;
                heat += .52 * (1 - smoothstep(.01, .14, t)) + _Counter * .045;
                heat -= 1.45 * smoothstep(.16, .635, t);

                // 밝은 중심에서 외곽까지 넓은 색면으로 나누고 식은 쪽에만 먹선을 남긴다.
                float ink = smoothstep(-.1, .08, n.y + .28 * field + .25 * n.x);
                half3 smoke = lerp(half3(.027, .014, .018), half3(.135, .087, .066), ink);
                smoke *= 1 - .72 * rim;
                half3 col = lerp(smoke, half3(.46, .047, .009), smoothstep(.14, .21, heat));
                col = lerp(col, half3(1.72, .105, .007), smoothstep(.34, .42, heat));
                col = lerp(col, half3(2.85, .63, .025), smoothstep(.61, .68, heat));
                col = lerp(col, half3(3.65, 1.83, .18), smoothstep(.84, .92, heat));
                col = lerp(col, half3(5.6, 4.32, 1.95), smoothstep(1.1, 1.19, heat));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
