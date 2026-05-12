#include "Assets/Shaders/ToneMapUtil.cginc"

StructuredBuffer<float3> probeVectorArea;
StructuredBuffer<float3> probeRadiance;
uint probeVertexCount;
float probeAreaCorrection;

float4 SampleProbeHemisphere(float3 normal)
{
    float3 irradiance = 0;

    for (uint i = 0; i < probeVertexCount; ++i)
    {
        float cosTheta = max(0, dot(normal, probeVectorArea[i]));
        float3 radiance = probeRadiance[i];
        irradiance += radiance * cosTheta;
    }
    return float4(PCAPIToneMap(irradiance * probeAreaCorrection), 1);
}

float4 SampleNearestProbe(float3 normal)
{
    float3 nearestVal = 0;
    float nearest = 0;
    for (uint i = 0; i < probeVertexCount; ++i)
    {
        float cosTheta = dot(normal, normalize(probeVectorArea[i]));
        if (cosTheta > nearest)
        {
            nearestVal = probeRadiance[i];
            nearest = cosTheta;
        }
    }
    return float4(PCAPIToneMap(nearestVal), 1);
}
