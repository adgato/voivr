
#define GroupSize 64
#define ReduceGroupSize 1024
#define GroupWidth 8

uint2 RemDiv(uint index, uint size)
{
    uint2 divrem;
    divrem.y = index / size;
    divrem.x = index - divrem.y * size;
    return divrem;
}

uint3 BlockTexelBase(uint block, uint stride)
{
    uint rem = 2048 / stride;
    uint rem2 = rem * rem;
    uint3 pos;
    pos.z = block / rem2;
    pos.xy = RemDiv(block - pos.z * rem2, rem);
    return pos * stride;
}

uint3 RemDiv3(uint idx, uint2 size)
{
    uint3 coord;
    coord.z = idx / (size.x * size.y);
    coord.xy = RemDiv(idx - coord.z * size.x * size.y, size.x);
    return coord;
}

