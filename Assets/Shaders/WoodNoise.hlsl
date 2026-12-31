#ifndef CHECKMATE_WOOD_NOISE_INCLUDED
#define CHECKMATE_WOOD_NOISE_INCLUDED

TEXTURE2D_FLOAT(_Grain);

float WoodHash(float2 p)
{
    float3 n = frac(p.xyx * float3(.1031, .1030, .0973));
    n += dot(n, n.yzx + 33.33);
    return frac((n.x + n.y) * n.z);
}

float WoodNoise(float2 p)
{
    float4 corners = LOAD_TEXTURE2D(_Grain, int2(floor(p)) + int2(128, 32));
    float2 f = smoothstep(0, 1, frac(p));
    return lerp(lerp(corners.x, corners.y, f.x), lerp(corners.z, corners.w, f.x), f.y);
}

// 넓은 격자가 필요한 미세한 결은 화면에서 보일 때만 직접 계산한다.
float FineNoise(float2 p)
{
    float2 q = floor(p);
    float2 f = smoothstep(0, 1, frac(p));
    return lerp(lerp(WoodHash(q), WoodHash(q + float2(1, 0)), f.x),
        lerp(WoodHash(q + float2(0, 1)), WoodHash(q + 1), f.x), f.y);
}

#endif
