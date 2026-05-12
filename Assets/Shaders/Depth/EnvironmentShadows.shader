Shader "Custom/EnvironmentShadows"
{
    Properties
    {
        _BlueNoise ("Blue Noise", 2D) = "white" {}
        _MainTex ("Main Tex", 2D) = "white" {}
        _AOIntensity ("AO Intensity", Float) = 1.5
        _AORadius ("AO Radius", Float) = 0.15
        _AOBias ("AO Bias", Float) = 0.01
    }
    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
        }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ UNITY_SINGLE_PASS_STEREO
            #pragma multi_compile_local __ STEREO_MULTIVIEW_ON

            #include "UnityCG.cginc"
            #include "UnityShaderUtilities.cginc"
            #include "DepthUtil.cginc"
            #include "Assets/Shaders/ToneMapUtil.cginc"
            #include "Assets/Shaders/PointCloud/VoxelConeUtil.cginc"

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_CameraDepthTexture);

            Texture2D _BlueNoise;
            SamplerState sampler_BlueNoise;
            float4 _BlueNoise_TexelSize;
            uint _SSAOEnabled;

            float4x4 _CameraVP[2];
            float4x4 _CameraInvVP[2];
            float4x4 _CameraCorrection[2];

            float4x4 _WorldToRoom;
            float4x4 _RoomToWorld;

            TextureCube<float> _PointShadowMap;
            SamplerState sampler_PointShadowMap;

            float _AORadius;
            float _AOIntensity;
            float _AOBias;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };


            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv.xy;
                return o;
            }

            inline float2 FixStereoUVPerEye(float2 uv)
            {
                const float stretch = 1.25;
                uv.x = unity_StereoEyeIndex == 0 ? uv.x * stretch : 1 - (1 - uv.x) * stretch;
                return uv;
            }

            float3 FibonacciHemisphere(int i, int n)
            {
                const float goldenTau = 3.88322207745; // 2 * pi / phi
                float theta = goldenTau * i;

                // Cosine-weighted hemisphere via inverse CDF
                float cp = sqrt(1 - (i + 0.5) / n);
                float sp = sqrt(1 - cp * cp);
                float s, c;
                sincos(theta, s, c);
                return float3(sp * c, sp * s, cp);
            }

            float frag(v2f input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 depthSize = float2(_Depth_Width, _Depth_Height);
                float2 depthUV = FixStereoUVPerEye(input.uv);
                float2 depthCoord = CorrectToDepthScreen(depthUV * depthSize, _CameraCorrection[unity_StereoEyeIndex], unity_StereoEyeIndex);

                if (any(depthCoord > depthSize || depthCoord < 0))
                    return 0;

                float3 origin = DepthScreenToWorld(depthCoord, unity_StereoEyeIndex).xyz;

                // get depth buffer depth
                float3 normal = DepthScreenToWorldNormal(depthCoord, unity_StereoEyeIndex);

                // error case when no normal is given at a sharp edge in depth
                if (dot(normal, normal) < 0.5)
                {
                    // we at least know this direction is in the hemisphere
                    normal = -_Depth_EyeToWorld[unity_StereoEyeIndex]._m20_m21_m22;
                }

                float sz = normal.z >= 0 ? 1 : -1;
                float a = -1 / (sz + normal.z);
                float b = normal.x * normal.y * a;
                float3 tangent = float3(1 + sz * normal.x * normal.x * a, sz * b, -sz * normal.x);
                float3 bitangent = float3(b, sz + normal.y * normal.y * a, -normal.y);

                float2 noiseUV = float2(dot(origin, tangent), dot(origin, bitangent));
                float rotation = _BlueNoise.Sample(sampler_BlueNoise, noiseUV * 0.25, 0) * 6.28318530718;
                float sinR, cosR;
                sincos(rotation, sinR, cosR);
                float3 randomTangent = tangent * cosR + bitangent * sinR;
                float3 randomBitangent = bitangent * cosR - tangent * sinR;

                float occludedCount = 0.0;

                const uint AO_SAMPLES = 15;
                [unroll]
                for (uint i = 0; i < AO_SAMPLES; ++i)
                {
                    float3 localDir = FibonacciHemisphere(i, AO_SAMPLES);
                    float3 sampleDir = randomTangent * localDir.x + randomBitangent * localDir.y + normal * localDir.z;
                    float3 sampleWorldPos = origin + sampleDir * _AORadius;

                    float4 sampleClip = mul(_CameraVP[unity_StereoEyeIndex], float4(sampleWorldPos, 1));
                    sampleClip /= sampleClip.w;
                    float2 sampleUV = sampleClip.xy * 0.5 + 0.5;
                    float sampleZDepth = LinearEyeDepth(sampleClip.z);

                    float sampleRawDepth = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_CameraDepthTexture, sampleUV).r;
                    float sampleLinearDepth = LinearEyeDepth(sampleRawDepth);

                    float occluded = step(sampleLinearDepth, sampleZDepth - _AOBias);
                    float depthDiff = abs(sampleZDepth - sampleLinearDepth);
                    float rangeCheck = smoothstep(0.0, 1.0, _AORadius / max(depthDiff, 0.001));

                    occludedCount += occluded * rangeCheck;
                }
                float ambientOcclusion = saturate(1 - occludedCount * (1.0 / AO_SAMPLES) * _AOIntensity);

                const float3 lum = float3(0.2126, 0.7152, 0.0722);

                float3 roomPos = mul(_WorldToRoom, float4(origin, 1)).xyz * _RoomSize * VX_SIZE;
                float3 roomNormal = normalize(mul(normal, (float3x3)_RoomToWorld).xyz / (_RoomSize * VX_SIZE));
                float ambientComp = dot(lum, VoxelConeDiffuse(roomPos, roomNormal, 0.5, 0));

                float3 disp = _PointLightPosRange.xyz - origin;
                float dist = length(disp);
                float encoded = dist / (1 + _PointLightPosRange.w * dist);
                float pointShadow = _PointShadowMap.SampleLevel(sampler_PointShadowMap, -disp, 0).r;
                float lightOcclusion = encoded < pointShadow || encoded > 1;

                float geometric = max(0, dot(normalize(disp), normal)) / (dist * dist);
                float lightComp = dot(lum, _PointLightColour * geometric);

                if (_SSAOEnabled & 1 == 0)
                    ambientOcclusion = 1;

                if (_SSAOEnabled & 2 == 0)
                    lightOcclusion = 1;

                float occlusion = geometric > 0 ? (ambientComp * ambientOcclusion + lightComp * lightOcclusion) / (ambientComp + lightComp) : ambientOcclusion;
                return 1 - occlusion;
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ UNITY_SINGLE_PASS_STEREO
            #pragma multi_compile_local __ STEREO_MULTIVIEW_ON
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };


            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv.xy;
                return o;
            }

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_MainTex);
            float4 _MainTex_TexelSize;
            UNITY_DECLARE_SCREENSPACE_TEXTURE(_TempTex);
            float4 _TempTex_TexelSize;

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv;

                // 3x3 gaussian filter
                float2 mdxy = 0.5 * _MainTex_TexelSize.xy;
                float2 tdxy = 0.5 * _TempTex_TexelSize.xy;
                float4 blur = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + float2(-mdxy.x, -mdxy.y));
                float shadow = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + float2(-tdxy.x, -tdxy.y)).r;

                if (blur.a > 0)
                {
                    blur += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + float2(mdxy.x, -mdxy.y));
                    blur += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + float2(-mdxy.x, mdxy.y));
                    blur += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + float2(mdxy.x, mdxy.y));
                    blur /= shadow > 0 ? blur.a : 4;
                }
                else
                {
                    if (shadow > 0)
                    {
                        shadow += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + float2(tdxy.x, -tdxy.y)).r;
                        shadow += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + float2(-tdxy.x, tdxy.y)).r;
                        shadow += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + float2(tdxy.x, tdxy.y)).r;
                        blur = float4(0 .rrr, shadow * 0.25);
                    }
                }

                blur.a = 1 - pow(1 - blur.a, 2.2);

                return blur;
            }
            ENDCG
        }
    }
}