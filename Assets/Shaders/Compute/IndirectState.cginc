
RWStructuredBuffer<uint3> indirectArgs;
#define ReduceGroupThreads 0
#define GroupThreads 1
#define OneThreads 2

RWStructuredBuffer<uint> rwUint;
StructuredBuffer<uint> rUint;
#define CandidateStart 0
#define CandidateEnd 1

RWStructuredBuffer<float3> rwFloat3;
StructuredBuffer<float3> rFloat3;

#define NoiseAlpha 0
#define NoiseBeta 1
#define SumVar 2
#define SumWeight 3
#define SumMeanVar 4
#define SumWeightMean 5
#define SumWeightMean2 6
