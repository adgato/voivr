Shader "Custom/VoxelConeDiffuse"
{
    Properties
    {
        _MainTex ("Albedo Tex", 2D) = "white" {}
        _Colour ("Albedo Col", Vector) = (1, 1, 1, 1)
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
            float3 _Colour;
            float _NoiseScale;
            Texture2D<float> _BlueNoise;
            SamplerState sampler_BlueNoise;
            float4 _BlueNoise_TexelSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 normal : NORMAL;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 roomNormal : NORMAL;
                float3 roomPos : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float2 uv : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            inline float2 FixStereoUVPerEye(float2 uv)
            {
                const float stretch = 1.25;
                uv.x = unity_StereoEyeIndex == 0 ? uv.x * stretch : 1 - (1 - uv.x) * stretch;
                return uv;
            }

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

            v2f vert(appdata v)
            {
                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                float3 worldNormal = normalize(mul(v.normal, (float3x3)unity_WorldToObject));
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.worldPos = worldPos;
                o.worldNormal = worldNormal;
                o.pos = mul(UNITY_MATRIX_VP, worldPos);
                o.roomPos = mul(_WorldToRoom, worldPos).xyz * _RoomSize * VX_SIZE;
                o.roomNormal = normalize(mul(worldNormal, (float3x3)_RoomToWorld).xyz / (_RoomSize * VX_SIZE));
                o.uv = v.uv;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 albedo = _Colour; // _MainTex.Sample(sampler_MainTex, i.uv).xyz *
                float noise = _BlueNoise.SampleLevel(sampler_BlueNoise, i.pos.xy * _BlueNoise_TexelSize.xy + rand2(_Time.y), 0);
                float3 ambient = VoxelConeDiffuse(i.roomPos, normalize(i.roomNormal), 0.5, noise);
                float3 lightDisp = _PointLightPosRange.xyz - i.worldPos;
                float geometric = max(0, dot(normalize(lightDisp), normalize(i.worldNormal))) / dot(lightDisp, lightDisp);
                float3 diffuse = albedo * (ambient + _PointLightColour * geometric);

                // float3 viewDir = normalize(i.worldPos - _WorldSpaceCameraPos);
                // float3 reflDir = reflect(viewDir, normalize(i.worldNormal));
                // float3 roomReflDir = normalize(mul((float3x3)_WorldToRoom, reflDir));
                // float3 diffuse = VoxelConeReflect(i.roomPos, roomReflDir);

                // float3 diffuse = VoxelConeCast(i.roomPos, roomReflDir, _NoiseScale, 0.1);
                diffuse += GetScreenNoise(diffuse, i.pos.xy);
                diffuse = PCAPIToneMap(diffuse);

                float occlusionValue = CalculateEnvironmentDepthOcclusion(i.worldPos.xyz, 0);

                return float4(diffuse, 1) * occlusionValue;
            }
            ENDCG
        }
    }

    Fallback "Diffuse"
}