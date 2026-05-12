
float3 _NoiseAlpha;
float3 _NoiseBeta;
float3 _PointLightColour;
float4 _PointLightPosRange;

// #define TM_VARSCALE 0.18592515587806702
#define TM_VARSCALE 0.140625

inline float3 PCAPIToneMapInv(float3 col)
{
    return col / (1 - col);
}

inline float3 PCAPIToneMap(float3 phi)
{
    return phi / (phi + 1);
}