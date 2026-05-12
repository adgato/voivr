#include "Assets/Shaders/Compute/Util.cginc"

Texture3D _FineMip0, _FineMip1, _FineMip2;
Texture3D _CoarseVoxelMips;
SamplerState sampler_CoarseVoxelMips;
SamplerState sampler_FineMip0;
SamplerState sampler_point_clamp;
float3 _RoomSize;

StructuredBuffer<uint> _SparseVoxelMap;

#define VX_SIZE 8
#define VX_BAD_MAX ~0u

float2 RoomEntryExit(float3 start, float3 normal)
{
    float3 t1 = -start / normal;
    float3 t2 = (_RoomSize * VX_SIZE - start) / normal;

    float3 tmin = min(t1, t2);
    float3 tmax = max(t1, t2);

    float2 t;
    t.x = max(max(tmin.x, tmin.y), tmin.z);
    t.y = min(min(tmax.x, tmax.y), tmax.z);

    return t;
}

float4 SamplePaddedMip(Texture3D tex, uint block, float3 fracPos, uint innerSize)
{
    uint stride = innerSize + 2;
    float3 blockBase = BlockTexelBase(block, stride);

    uint w, h, d;
    tex.GetDimensions(w, h, d);

    float3 uvw = (blockBase + fracPos * innerSize + 1.5) / float3(w, h, d);
    return tex.SampleLevel(sampler_FineMip0, uvw, 0);
}

float4 FineVoxelSample(float3 finePos, float fineMip)
{
    uint3 roomSize = _RoomSize;
    uint3 coarseCoord = clamp((uint3)finePos, 0, roomSize - 1);

    uint key = (coarseCoord.z * roomSize.y + coarseCoord.y) * roomSize.x + coarseCoord.x;

    uint block = _SparseVoxelMap[key];
    if (block == VX_BAD_MAX)
        return 0;

    float3 fracPos = frac(finePos);
    uint mipFloor = uint(fineMip);
    float mipFrac = fineMip - mipFloor;

    if (mipFloor >= 2)
        return SamplePaddedMip(_FineMip2, block, fracPos, VX_SIZE / 4);

    float4 lo, hi;
    if (mipFloor == 0)
    {
        lo = SamplePaddedMip(_FineMip0, block, fracPos, VX_SIZE);
        hi = SamplePaddedMip(_FineMip1, block, fracPos, VX_SIZE / 2);
    }
    else
    {
        lo = SamplePaddedMip(_FineMip1, block, fracPos, VX_SIZE / 2);
        hi = SamplePaddedMip(_FineMip2, block, fracPos, VX_SIZE / 4);
    }

    return lerp(lo, hi, mipFrac);
}

float3 VoxelConeCast(float3 roomPos, float3 coneDirection, float focalLength, float stepScale)
{
    float4 accumulatedColour = 0;
    float2 startEndDist = RoomEntryExit(roomPos, coneDirection);
    float distance = max(startEndDist.x, 0);

    const uint coarseMipLevel = firstbitlow(VX_SIZE);
    const float3 invRoomSize = 1.0 / _RoomSize;

    while (accumulatedColour.a < 0.95 && distance < startEndDist.y)
    {
        float3 pos = roomPos + coneDirection * distance;

        float coneDiameter = max(1, focalLength * distance);

        float fineMip = log2(coneDiameter);
        float coarseMip = fineMip - coarseMipLevel;

        float3 finePos = pos * (1.0 / VX_SIZE);
        float4 voxelSample = 1;
        if (coarseMip + 1 > 0)
        {
            voxelSample = _CoarseVoxelMips.SampleLevel(sampler_CoarseVoxelMips, finePos * invRoomSize, coarseMip);
            voxelSample.rgb = voxelSample.a > 0 ? voxelSample.rgb / voxelSample.a : 0;
        }
        if (coarseMip < 0 && voxelSample.a > 0)
        {
            float4 fineVoxelSample = FineVoxelSample(finePos, fineMip);
            fineVoxelSample.rgb = fineVoxelSample.a > 0 ? fineVoxelSample.rgb / fineVoxelSample.a : 0;
            voxelSample = lerp(voxelSample, fineVoxelSample, saturate(-coarseMip));
        }

        float alpha = 1 - pow(1 - voxelSample.a, stepScale);
        float weight = (1 - accumulatedColour.a) * alpha;

        accumulatedColour += float4(voxelSample.rgb, 1) * weight;
        distance += coneDiameter * stepScale;
    }

    return accumulatedColour.a > 0 ? accumulatedColour.rgb / accumulatedColour.a : 0;
}

float2 VoxelEntryExit(float3 start, float3 disp, int3 voxel)
{
    float3 t1 = (voxel - start) / disp;
    float3 t2 = (voxel + 1 - start) / disp;

    float3 tmin = min(t1, t2);
    float3 tmax = max(t1, t2);

    float2 t;
    t.x = max(max(tmin.x, tmin.y), tmin.z);
    t.y = min(min(tmax.x, tmax.y), tmax.z);

    return saturate(t);
}

float3 VoxelConeReflect(float3 roomPos, float3 coneDirection)
{
    float2 startEndDist = RoomEntryExit(roomPos, coneDirection);
    float3 startGridPos = clamp((roomPos + coneDirection * max(0, startEndDist.x)) * (1.0 / VX_SIZE), 0, _RoomSize);
    float3 endGridPos = clamp((roomPos + coneDirection * startEndDist.y) * (1.0 / VX_SIZE), 0, _RoomSize);

    const uint stride = VX_SIZE + 2;
    uint w, h, d;
    _FineMip0.GetDimensions(w, h, d);
    float3 fineScale = 1.0 / float3(w, h, d);
    uint3 roomSize = _RoomSize;

    float3 rayDisp = endGridPos - startGridPos;
    int3 step = sign(rayDisp);
    uint3 coarsePos = uint3(startGridPos);
    float3 tDelta = abs(1.0 / rayDisp);
    float3 tMax = (coarsePos + saturate(step) - startGridPos) / rayDisp;
    uint3 coarseManhat = abs(int3(startGridPos) - int3(endGridPos));
    uint numCoarseVoxels = coarseManhat.x + coarseManhat.y + coarseManhat.z + 1;
    float3 padding = normalize(rayDisp) * 1e-5;


    for (uint i = 0; i < numCoarseVoxels; ++i)
    {
        uint key = (coarsePos.z * roomSize.y + coarsePos.y) * roomSize.x + coarsePos.x;
        uint block = _SparseVoxelMap[key];
        if (block != VX_BAD_MAX)
        {
            float3 blockBase = BlockTexelBase(block, stride);

            float3 hitCorner = startGridPos - coarsePos + padding;
            float2 entryExit = VoxelEntryExit(startGridPos, rayDisp, coarsePos);

            float3 fineEnter = (hitCorner + entryExit.x * rayDisp) * VX_SIZE;
            float3 fineExit = (hitCorner + entryExit.y * rayDisp) * VX_SIZE;

            float3 fineDir = fineExit - fineEnter;
            int3 fineStep = sign(fineDir);
            uint3 finePos = uint3(fineEnter);
            float3 fineTDelta = abs(1.0 / fineDir);
            float3 fineTMax = (finePos + saturate(fineStep) - fineEnter) / fineDir;

            int3 fineManhat = abs(clamp(int3(fineEnter), 0, VX_SIZE - 1) - clamp(int3(fineExit), 0, VX_SIZE - 1));
            uint numFineVoxels = fineManhat.x + fineManhat.y + fineManhat.z + 1;

            for (uint j = 0; j < numFineVoxels; ++j)
            {
                float3 uvw = (blockBase + finePos + 1.5) * fineScale;
                float4 colour = _FineMip0.SampleLevel(sampler_FineMip0, uvw, 0);
                if (colour.a > 0.95)
                    return colour.rgb / colour.a;

                float3 fineMask =
                    fineTMax.x < fineTMax.y
                        ? (fineTMax.x < fineTMax.z ? float3(1, 0, 0) : float3(0, 0, 1))
                        : fineTMax.y < fineTMax.z
                        ? float3(0, 1, 0)
                        : float3(0, 0, 1);
                finePos += fineMask * fineStep;
                fineTMax += fineMask * fineTDelta;
            }
        }

        float3 coarseMask =
            tMax.x < tMax.y
                ? (tMax.x < tMax.z ? float3(1, 0, 0) : float3(0, 0, 1))
                : tMax.y < tMax.z
                ? float3(0, 1, 0)
                : float3(0, 0, 1);
        coarsePos += coarseMask * step;
        tMax += coarseMask * tDelta;
    }

    return 0;
}

float3 VoxelConeDiffuse(float3 roomPos, float3 normal, float stepScale, float noise)
{
    float sz = normal.z >= 0 ? 1 : -1;
    float a = -1 / (sz + normal.z);
    float b = normal.x * normal.y * a;
    float3 tangent = float3(1 + sz * normal.x * normal.x * a, sz * b, -sz * normal.x);
    float3 bitangent = float3(b, sz + normal.y * normal.y * a, -normal.y);

    const float aperture = 1.15470053838; // 2 * tan(30)
    const float centreWeight = 1.0 / 3.5; // cos(0) / 3.5
    const float sideWeight = 0.5 / 3.5; // cos(60) / 3.5
    const float cosTheta = 0.5; // cos(60)
    const float sinTheta = 0.866025403784; // sin(60)
    const float azimuthStep = 1.25663706144; // 2*pi / 5

    float azimuthOffset = noise * 6.28318530718;

    float3 irradiance = VoxelConeCast(roomPos, normal, aperture, stepScale) * centreWeight;

    [unroll]
    for (uint i = 0; i < 5; ++i)
    {
        float azimuth = i * azimuthStep + azimuthOffset;
        float3 dir = cosTheta * normal + sinTheta * (cos(azimuth) * tangent + sin(azimuth) * bitangent);
        irradiance += VoxelConeCast(roomPos, dir, aperture, stepScale) * sideWeight;
    }

    return irradiance;
}