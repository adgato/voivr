Shader "Custom/DepthWorld"
{
    Properties {}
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

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_CameraDepthTexture);

            float4x4 _CameraInvVP[2];
            float4x4 _CameraCorrection[2];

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

            float2 FixStereoUVPerEye(float2 uv)
            {
                const float stretch = 1.25;
                uv.x = unity_StereoEyeIndex == 0 ? uv.x * stretch : 1 - (1 - uv.x) * stretch;
                return uv;
            }

            float4 frag(v2f input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 screenUV = input.uv;

                float2 depthSize = float2(_Depth_Width, _Depth_Height);
                float2 depthUV = FixStereoUVPerEye(input.uv);
                float2 depthCoord = CorrectToDepthScreen(depthUV * depthSize, _CameraCorrection[unity_StereoEyeIndex], unity_StereoEyeIndex);
                float4 envWorldPos = DepthScreenToWorld(depthCoord, unity_StereoEyeIndex);

                float screenRawDepth = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_CameraDepthTexture, screenUV).r;
                float screenLinearDepth = LinearEyeDepth(screenRawDepth);
                float4 clipPos = float4(screenUV * 2.0 - 1.0, screenRawDepth, 1.0);
                float4 worldPos = mul(_CameraInvVP[unity_StereoEyeIndex], clipPos);
                worldPos /= worldPos.w;

                return envWorldPos.w < screenLinearDepth ? float4(abs(envWorldPos.xyz) % 0.1 * 10, 1) : float4(abs(worldPos.xyz) % 0.1 * 10, 1);
            }
            ENDCG
        }
    }
}