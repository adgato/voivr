float2 _PCAPI_FocalLength[2];
float2 _PCAPI_PrinciplePoint[2];
uint _PCAPI_Width;
uint _PCAPI_Height;
float4x4 _PCAPI_Correction[2];

float4x4 _Depth_EyeToWorld[2];
float4x4 _Depth_WorldToEye[2];
float4 _Depth_FocalLength[2];
float4 _Depth_PrinciplePoint[2];
uint _Depth_Width;
uint _Depth_Height;
float4 _EnvironmentDepthZBufferParams;
Texture2DArray<float> _Depth_LinearTexture;
SamplerState sampler_Depth_LinearTexture;
Texture2DArray<float2> _Depth_NormalTexture;
SamplerState sampler_Depth_NormalTexture;

Texture2DArray<float> _EnvironmentDepthTexture;
SamplerState sampler_EnvironmentDepthTexture;

float _DepthPCAPI_Offset;
float _DepthPCAPI_Angle;

float2 OctWrap(float2 v)
{
    return (1.0 - abs(v.yx)) * (v.xy >= 0.0 ? 1.0 : -1.0);
}

float2 EncodeNormal(float3 n)
{
    // flip direction for better encoding (Unity uses left-handed coords)
    n *= -1.0 / (abs(n.x) + abs(n.y) + abs(n.z));
    n.xy = n.z >= 0.0 ? n.xy : OctWrap(n.xy);
    return n.xy;
}

float3 DecodeNormal(float2 encN)
{
    float3 n;
    n.z = 1.0 - abs(encN.x) - abs(encN.y);
    n.xy = n.z >= 0.0 ? encN.xy : OctWrap(encN.xy);
    n = -normalize(n);
    return n;
}

float SampleLinearDepth(float2 depthUV, uint eyeIndex)
{
    float rawDepth = _EnvironmentDepthTexture.Sample(sampler_EnvironmentDepthTexture, float3(depthUV, eyeIndex)).r;
    float linearDepth = _EnvironmentDepthZBufferParams.x / (rawDepth * 2 - 1 + _EnvironmentDepthZBufferParams.y);
    return linearDepth;
}

float4 DepthScreenToWorld(float2 coord, uint eyeIndex)
{
    float2 view = (coord - _Depth_PrinciplePoint[eyeIndex].xy) / _Depth_FocalLength[eyeIndex].xy;
    float2 depthUV = coord / float2(_Depth_Width, _Depth_Height);
    float linearDepth = _Depth_LinearTexture.SampleLevel(sampler_Depth_LinearTexture, float3(depthUV, eyeIndex), 0);
    float4 viewPos = float4(view * linearDepth, linearDepth, 1);
    float4 worldPos = mul(_Depth_EyeToWorld[eyeIndex], viewPos);
    return float4(worldPos.xyz, viewPos.z);
}

float3 DepthScreenToWorldNormal(float2 coord, uint eyeIndex)
{
    float2 depthUV = coord / float2(_Depth_Width, _Depth_Height);
    float3 normal = DecodeNormal(_Depth_NormalTexture.SampleLevel(sampler_Depth_NormalTexture, float3(depthUV, eyeIndex), 0));
    float3 worldNormal = normal.z > 0.5 ? 0 : normalize(mul((float3x3)_Depth_EyeToWorld[eyeIndex], normal));
    return worldNormal;
}

bool IsOnDepthScreen(float3 worldPos, uint eyeIndex)
{
    float4 eyePos = mul(_Depth_WorldToEye[eyeIndex], float4(worldPos, 1));
    if (eyePos.z <= 0)
        return false;

    float2 coord = eyePos.xy / eyePos.z * _Depth_FocalLength[eyeIndex].xy + _Depth_PrinciplePoint[eyeIndex].xy;
    return coord.x >= 0 && coord.x < _Depth_Width && coord.y >= 0 && coord.y < _Depth_Height;
}

float2 CorrectToDepthScreen(float2 depthCoord, float4x4 correction, uint eyeIndex)
{
    float2 screenView = (depthCoord - _Depth_PrinciplePoint[eyeIndex].xy) / _Depth_FocalLength[eyeIndex].xy;

    // improve mapping with depth information
    for (int i = 0; i < 2; ++i)
    {
        float2 depthUV = depthCoord / float2(_Depth_Width, _Depth_Height);
        float linearDepth = _Depth_LinearTexture.SampleLevel(sampler_Depth_LinearTexture, float3(depthUV, eyeIndex), 0);

        float3 viewPos = float3(screenView * linearDepth, linearDepth);
        viewPos = mul(correction, float4(viewPos, 1.0)).xyz;

        depthCoord = viewPos.xy / viewPos.z * _Depth_FocalLength[eyeIndex].xy + _Depth_PrinciplePoint[eyeIndex].xy;
    }

    return depthCoord;
}

float2 PCAPIToDepthScreen(float2 coord, uint eyeIndex)
{
    float2 pcapiView = (coord - _PCAPI_PrinciplePoint[eyeIndex].xy) / _PCAPI_FocalLength[eyeIndex].xy;
    float2 depthCoord = pcapiView * _Depth_FocalLength[eyeIndex].xy + _Depth_PrinciplePoint[eyeIndex].xy;
    return CorrectToDepthScreen(depthCoord, _PCAPI_Correction[eyeIndex], eyeIndex);
}

// float2 PCAPIToDepthScreen(float2 coord, uint eyeIndex)
// {
//     float2 pcapiView = (coord - _PCAPI_PrinciplePoint[eyeIndex].xy) / _PCAPI_FocalLength[eyeIndex].xy;
//     float2 depthCoord = pcapiView * _Depth_FocalLength[eyeIndex].xy + _Depth_PrinciplePoint[eyeIndex].xy;
//
//     float cp, sp;
//     sincos(_DepthPCAPI_Angle, sp, cp);
//
//     // improve mapping with depth information
//     for (int i = 0; i < 2; ++i)
//     {
//         float2 depthUV = depthCoord / float2(_Depth_Width, _Depth_Height);
//         float linearDepth = _Depth_LinearTexture.SampleLevel(sampler_Depth_LinearTexture, float3(depthUV, eyeIndex), 0);
//
//         float3 viewPos = float3(pcapiView * linearDepth, linearDepth);
//         viewPos = float3(viewPos.x, viewPos.y * cp - viewPos.z * sp, viewPos.y * sp + viewPos.z * cp);
//         viewPos += float3(0, _DepthPCAPI_Offset, 0.5 * _DepthPCAPI_Offset * sp / cp);
//
//         depthCoord = viewPos.xy / viewPos.z * _Depth_FocalLength[eyeIndex].xy + _Depth_PrinciplePoint[eyeIndex].xy;
//     }
//
//     return depthCoord;
// }
