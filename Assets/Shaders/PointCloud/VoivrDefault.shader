Shader "Custom/VoivrDefault"
{
    Properties
    {
        _Color ("Albedo Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}

        _BumpScale ("Normal Scale", Float) = 1.0
        _BumpMap ("Normal Map", 2D) = "bump" {}

        [Gamma] _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}

        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1.0
        _OcclusionMap ("Occlusion", 2D) = "white" {}

        _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionMap ("Emission", 2D) = "white" {}

        _NoiseScale ("Noise Stretch", Float) = 1.0
        _BlueNoise ("Blur Noise", 2D) = "black" {}
    }
    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc"
            #include "UnityCG.cginc"
            #include "VoxelConeUtil.cginc"
            #include "Assets/Shaders/ToneMapUtil.cginc"

            float4x4 _WorldToRoom;
            float4x4 _RoomToWorld;

            Texture2D _MainTex;
            SamplerState sampler_MainTex;
            float4 _MainTex_ST;
            float4 _Color;

            Texture2D _BumpMap;
            SamplerState sampler_BumpMap;
            float _BumpScale;

            Texture2D _MetallicGlossMap;
            SamplerState sampler_MetallicGlossMap;
            float _Metallic;
            float _Glossiness;

            Texture2D _OcclusionMap;
            SamplerState sampler_OcclusionMap;
            float _OcclusionStrength;

            Texture2D _EmissionMap;
            SamplerState sampler_EmissionMap;
            float4 _EmissionColor;

            float _NoiseScale;
            Texture2D<float> _BlueNoise;
            SamplerState sampler_BlueNoise;
            float4 _BlueNoise_TexelSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldTangent : TEXCOORD2;
                float3 worldBitangent : TEXCOORD3;
                float2 uv : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // https://www.shadertoy.com/view/ctj3Wc
            uint pcg(uint v)
            {
                uint state = v * 747796405u + 2891336453u;
                uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
                return (word >> 22u) ^ word;
            }

            // https://www.shadertoy.com/view/3XVBzz
            float gaussianAt(float2 uv)
            {
                uint seed = asuint(uv.x) ^ asuint(uv.y) * 15823u;
                float u1 = max(pcg(seed) / 4294967295.0, 1e-7);
                float u2 = pcg(seed ^ 0xBADF00Du) / 4294967295.0;
                return sqrt(-2.0 * log(u1)) * cos(6.2831853 * u2);
            }

            // https://www.shadertoy.com/view/tXSfDm
            float2 rand2(float2 xy)
            {
                return frac(sin(float2(
                    dot(xy, float2(12.9898, 78.233)),
                    dot(xy, float2(39.3468, 11.135))
                )) * 43758.5453f);
            }

            float3 GetScreenNoise(float3 colour, float2 screenPos)
            {
                float2 p = (screenPos - 0.499) * _NoiseScale;
                float2 cell = floor(p) + rand2(float2(_Time.y, unity_StereoEyeIndex));
                float2 t = frac(p);

                float n00 = gaussianAt(cell + float2(0, 0));
                float n10 = gaussianAt(cell + float2(1, 0));
                float n01 = gaussianAt(cell + float2(0, 1));
                float n11 = gaussianAt(cell + float2(1, 1));

                float3 var = _NoiseAlpha * colour + _NoiseBeta;
                float3 normalisation = (var > 1e-6 ? sqrt(var) : 0) * _NoiseScale;
                return lerp(lerp(n00, n10, t.x), lerp(n01, n11, t.x), t.y) * normalisation;
            }

            float3 UnpackNormalScaled(float4 packed, float scale)
            {
                float3 n;
                n.xy = packed.ag * 2 - 1;
                n.xy *= scale;
                n.z = sqrt(saturate(1 - dot(n.xy, n.xy)));
                return n;
            }

            v2f vert(appdata v)
            {
                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                float3 worldNormal = normalize(mul(v.normal, (float3x3)unity_WorldToObject));
                float3 worldTangent = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
                float3 worldBitangent = cross(worldNormal, worldTangent) * v.tangent.w * unity_WorldTransformParams.w;

                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.worldPos = worldPos;
                o.worldNormal = worldNormal;
                o.worldTangent = worldTangent;
                o.worldBitangent = worldBitangent;
                o.pos = mul(UNITY_MATRIX_VP, worldPos);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 albedo = _MainTex.Sample(sampler_MainTex, i.uv).rgb * _Color.rgb;

                float4 mg = _MetallicGlossMap.Sample(sampler_MetallicGlossMap, i.uv);
                float metallic = saturate(mg.r * _Metallic);
                float smoothness = saturate(mg.a * _Glossiness);
                float roughness = 1 - smoothness;

                float occ = lerp(1, _OcclusionMap.Sample(sampler_OcclusionMap, i.uv).g, _OcclusionStrength);
                float3 emission = _EmissionMap.Sample(sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;

                float3 tsNormal = UnpackNormalScaled(_BumpMap.Sample(sampler_BumpMap, i.uv), _BumpScale);
                float3 worldN = normalize(
                    tsNormal.x * normalize(i.worldTangent) +
                    tsNormal.y * normalize(i.worldBitangent) +
                    tsNormal.z * normalize(i.worldNormal));

                float3 roomPos = mul(_WorldToRoom, float4(i.worldPos, 1)).xyz * _RoomSize * VX_SIZE;
                float3 roomNormal = normalize(mul((float3x3)_WorldToRoom, worldN));

                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float NdotV = saturate(dot(worldN, viewDir));

                float3 F0 = lerp(0.04, albedo, metallic);
                float3 diffuseColour = albedo * (1 - metallic);

                float noise = _BlueNoise.SampleLevel(sampler_BlueNoise, i.pos.xy * _BlueNoise_TexelSize.xy + rand2(_Time.y), 0);

                // Diffuse GI via voxel cone tracing
                float3 diffuseGI = VoxelConeDiffuse(roomPos, roomNormal, 0.5, noise);

                // Specular GI via single cone along reflected view direction
                float3 worldReflDir = reflect(-viewDir, worldN);
                float3 roomReflDir = normalize(mul((float3x3)_WorldToRoom, worldReflDir));
                float specAperture = max(0.02, roughness * roughness * 1.5);
                float3 specularGI = VoxelConeCast(roomPos, roomReflDir, specAperture, lerp(0.5, 0.2, smoothness));

                // Fresnel (Schlick) with roughness-aware term for ambient specular
                float3 F = F0 + (max(1 - roughness, F0) - F0) * pow(1 - NdotV, 5);

                // Direct point light
                float3 lightDisp = _PointLightPosRange.xyz - i.worldPos;
                float3 L = normalize(lightDisp);
                float NdotL = max(0, dot(worldN, L));
                float attenuation = 1.0 / dot(lightDisp, lightDisp);
                float3 directDiffuse = diffuseColour * _PointLightColour * NdotL * attenuation;

                float3 H = normalize(L + viewDir);
                float NdotH = saturate(dot(worldN, H));
                float specPower = exp2(smoothness * 10 + 1);
                float3 directSpec = F0 * pow(NdotH, specPower) * NdotL * attenuation * _PointLightColour;

                float3 colour = occ * (diffuseColour * diffuseGI + F * specularGI)
                              + directDiffuse + directSpec
                              + emission;

                colour += GetScreenNoise(colour, i.pos.xy);
                colour = PCAPIToneMap(colour);

                float occlusionValue = CalculateEnvironmentDepthOcclusion(i.worldPos.xyz, 0);

                return float4(colour, 1) * occlusionValue;
            }
            ENDCG
        }
    }

    Fallback "Diffuse"
}