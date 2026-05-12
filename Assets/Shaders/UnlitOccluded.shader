Shader "EnvironmentDepth/OcclusionLit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _NoiseTex ("Noise Tex", 2D) = "black" {}
        _EnvironmentDepthBias ("Environment Depth Bias", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
        }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
            #include "UnityCG.cginc"
            #include "Compute/IndirectState.cginc"
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc"

            sampler2D _MainTex;
            sampler2D _NoiseTex;
            float4 _NoiseTex_TexelSize;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _EnvironmentDepthBias;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float4 vertex : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // https://www.shadertoy.com/view/tXSfDm
            float2 rand2(float seed)
            {
                float2 xy = float2(seed, seed * 1.3f);
                return frac(sin(float2(
                    dot(xy, float2(12.9898f, 78.233f)),
                    dot(xy, float2(39.3468f, 11.135f))
                )) * 43758.5453f);
            }

            float3 AddNoise(float3 colour, float2 screenPos, float eyeIndex)
            {
                float2 screenUV = screenPos * _ScreenParams.xy * _NoiseTex_TexelSize.xy;
                float2 offsetUV = rand2(frac(_Time.y) + eyeIndex);
                float2 uv = screenUV + offsetUV;

                float noise = tex2Dlod(_NoiseTex, float4(uv, 0, 0)).r * 2 - 1;

                float3 a = rFloat3[NoiseAlpha];
                float3 v = rFloat3[NoiseBeta];

                float3 scale = 3 * sqrt(a * colour + v);

                return colour + noise * scale;
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.screenPos = ComputeScreenPos(o.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float4 col = tex2D(_MainTex, i.uv) * _Color;
                META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY_WORLDPOS(i.worldPos, col, _EnvironmentDepthBias)

                float2 screenPos = i.screenPos.xy / i.screenPos.w;
                return float4(AddNoise(col.rgb, screenPos, unity_StereoEyeIndex), col.a);
            }
            ENDCG
        }
    }
}