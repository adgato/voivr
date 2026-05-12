#include "Assets/Shaders/Depth/DepthUtil.cginc"

float ToLinearDepth(const float nonLinearDepth)
{
    const float ndcDepth = nonLinearDepth * 2.0f - 1.0f;
    return 1.0f / (ndcDepth + _EnvironmentDepthZBufferParams.y) * _EnvironmentDepthZBufferParams.x;
}

float ToNonLinearDepth(const float linearDepth)
{
    const float ndcDepth = _EnvironmentDepthZBufferParams.x / linearDepth - _EnvironmentDepthZBufferParams.y;
    return ndcDepth * 0.5f + 0.5f;
}

float3 CubeUVW(float3 dir)
{
    float3 a = abs(dir);

    uint face;
    float2 uv;

    if (a.x >= a.y && a.x >= a.z)
    {
        face = dir.x > 0 ? 0 : 1;
        uv = float2(-sign(dir.x) * dir.z, -dir.y) / a.x;
    }
    else if (a.y >= a.z)
    {
        face = dir.y > 0 ? 2 : 3;
        uv = float2(dir.x, sign(dir.y) * dir.z) / a.y;
    }
    else
    {
        face = dir.z > 0 ? 4 : 5;
        uv = float2(sign(dir.z) * dir.x, -dir.y) / a.z;
    }

    return float3(uv * 0.5 + 0.5, face);
}

float3 CubeDir(uint3 idx)
{
    float2 uv = (idx.xy + 0.5) / float2(_Depth_Width, _Depth_Height) * 2 - 1;
    uint face = idx.z;

    float3 dir;
    if (face < 2)
    {
        float s = face == 0 ? 1 : -1;
        dir = float3(s, -uv.y, -s * uv.x);
    }
    else if (face < 4)
    {
        float s = face == 2 ? 1 : -1;
        dir = float3(uv.x, s, s * uv.y);
    }
    else
    {
        float s = face == 4 ? 1 : -1;
        dir = float3(s * uv.x, -uv.y, s);
    }

    return normalize(dir);
}
