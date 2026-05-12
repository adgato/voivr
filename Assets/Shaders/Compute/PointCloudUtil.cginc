#include "Util.cginc"

struct VoxelData
{
    float3 colour;
    uint count;
};

#define VX_BAD_MAX ~0u
#define VX_LOCKED (VX_BAD_MAX - 1)

#define VX_SIZE 8
#define VX_VOLUME (VX_SIZE * VX_SIZE * VX_SIZE)

// #define VX_SOLID_COUNT 2500
#define VX_SOLID_COUNT 1

uint roomSizeX;
uint roomSizeY;
uint roomSizeZ;

uint voxelCapacity;
uint shadowCapacity;


StructuredBuffer<uint> invMap;
RWStructuredBuffer<uint> writeInvMap;

StructuredBuffer<uint> voxelStatus;
RWStructuredBuffer<uint> writeVoxelStatus;

ByteAddressBuffer voxelData;
RWByteAddressBuffer writeVoxelData;


StructuredBuffer<uint> voxels;
RWStructuredBuffer<uint> writeVoxels;

StructuredBuffer<uint> voxelCounters;
RWStructuredBuffer<uint> writeVoxelCounters;

#define VX_VOXEL_COUNT 0
#define VX_INDIRECT_WAVE 3
#define VX_INDIRECT_THREAD 6
#define VX_INDIRECT_STATUS 9
#define VX_INDIRECT_BORDER0 12
#define VX_INDIRECT_REDUCE1 15
#define VX_INDIRECT_BORDER1 18
#define VX_INDIRECT_REDUCE2 21
#define VX_INDIRECT_BORDER2 24

uint AllocateVoxel(uint idx)
{
    uint ptr = VX_BAD_MAX;
    InterlockedCompareExchange(writeVoxels[idx], VX_BAD_MAX, VX_LOCKED, ptr);

    if (ptr == VX_BAD_MAX)
    {
        InterlockedAdd(writeVoxelCounters[VX_VOXEL_COUNT], 1, ptr);
        ptr %= voxelCapacity / VX_VOLUME;
        writeVoxels[idx] = ptr;
        writeInvMap[ptr] = idx;
    }

    return ptr == VX_LOCKED ? VX_BAD_MAX : ptr;
}

uint AllocateVoxelWave(uint idx)
{
    uint laneIdx = WaveGetLaneIndex();
    uint leaderIdx = laneIdx;

    bool loop = true;
    while (loop)
        if (WaveReadLaneFirst(idx) == idx)
        {
            leaderIdx = WaveReadLaneFirst(laneIdx);
            loop = false;
        }

    uint ptr = VX_BAD_MAX;

    if (leaderIdx == laneIdx)
        ptr = AllocateVoxel(idx);

    return WaveReadLaneAt(ptr, leaderIdx);
}

bool IsDirty(uint idx)
{
    uint2 coord = RemDiv(idx, 32);

    uint value = voxelStatus[coord.y];
    return (value >> coord.x) & 1;
}

void SetDirty(uint idx, bool dirty)
{
    uint2 coord = RemDiv(idx, 32);

    uint mask = ~(1 << coord.x);
    uint newBits = (uint)dirty << coord.x;

    uint oldValue = writeVoxelStatus[coord.y];
    writeVoxelStatus[coord.y] = oldValue & mask | newBits;
}

VoxelData LoadVoxelData(uint idx)
{
    uint4 rawData = voxelData.Load4(idx * 4 * 4);
    VoxelData data;
    data.colour = asfloat(rawData.xyz);
    data.count = rawData.w;
    return data;
}

void StoreVoxelData(uint idx, VoxelData data)
{
    uint4 rawData = uint4(asuint(data.colour), data.count);
    writeVoxelData.Store4(idx * 4 * 4, rawData);
}

uint RoomToCoarseIndex(float3 roomPos)
{
    const uint3 roomSize = uint3(roomSizeX, roomSizeY, roomSizeZ);

    float3 scaledPos = roomPos * roomSize;
    uint3 coarseCoord = clamp(uint3(scaledPos), 0, roomSize - 1);

    return (coarseCoord.z * roomSize.y + coarseCoord.y) * roomSize.x + coarseCoord.x;
}

uint2 RoomToIndex(float3 roomPos)
{
    const uint3 roomSize = uint3(roomSizeX, roomSizeY, roomSizeZ);

    uint3 totalSize = roomSize * VX_SIZE;
    uint3 scaledPos = clamp(uint3(roomPos * totalSize), 0, totalSize - 1);
    uint3 coarseCoord = scaledPos / VX_SIZE;
    uint3 fineCoord = scaledPos - coarseCoord * VX_SIZE;

    uint idx1 = (coarseCoord.z * roomSize.y + coarseCoord.y) * roomSize.x + coarseCoord.x;
    uint idx2 = (fineCoord.z * VX_SIZE + fineCoord.y) * VX_SIZE + fineCoord.x;

    return uint2(idx1, idx2);
}

float3 IndexToRoom(uint2 key)
{
    const uint3 roomSize = uint3(roomSizeX, roomSizeY, roomSizeZ);

    uint3 coord1 = RemDiv3(key.x, roomSize.xy);
    uint3 coord2 = RemDiv3(key.y, VX_SIZE);

    return float3(coord1 + float3(coord2 + 0.5) / VX_SIZE) / roomSize;
}

int3 VoxelRaycast(float3 start, float3 disp, int2 n, int i)
{
    int j = (i >= n.x) + (i >= n.y);
    i -= int3(0, n)[j];

    float sj = start[j];
    float dj = disp[j];

    int d = dj >= 0;

    int vj = int(sj) + (2 * d - 1) * i + d;
    float t = (vj - sj) / dj;

    int3 voxel = int3(start + disp * t);
    voxel[j] = vj - !d;

    return voxel;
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
