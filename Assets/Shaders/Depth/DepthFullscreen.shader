Shader "Custom/DepthFullscreen"
{
    Properties
    {
        [Toggle] _UsePreprocessed ("Use Preprocessed Depth", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma multi_compile_local __ UNITY_SINGLE_PASS_STEREO
            #pragma multi_compile_local __ STEREO_MULTIVIEW_ON
            #include "UnityCG.cginc"

            Texture2DArray _PreprocessedEnvironmentDepthTexture;
            SamplerState sampler_PreprocessedEnvironmentDepthTexture;
            Texture2DArray _EnvironmentDepthTexture;
            SamplerState sampler_EnvironmentDepthTexture;

            SamplerState sampler_point_clamp;

            float _UsePreprocessed;

            float4 frag (v2f_img i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Get the stereo eye index (0 for left, 1 for right)
                float eyeIndex = unity_StereoEyeIndex;

                // Create 3D UV coordinates with eye index
                float3 uv = float3(i.uv, eyeIndex);

                float4 depthSample;
                if (_UsePreprocessed > 0.5)
                {
                    depthSample = _PreprocessedEnvironmentDepthTexture.Sample(sampler_PreprocessedEnvironmentDepthTexture, uv);
                }
                else
                {
                    // depthSample = _EnvironmentDepthTexture.Sample(sampler_EnvironmentDepthTexture, uv);
                    depthSample = _EnvironmentDepthTexture.Sample(sampler_EnvironmentDepthTexture, uv);
                }

                // Scale the depth value
                float depth = depthSample.r;
                // depth = saturate(-0.2 / (2 * depth - 2));

                // Return as grayscale
                return float4(depth, depth, depth, 1.0);
            }
            ENDCG
        }
    }
}