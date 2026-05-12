Shader "Custom/VRFullscreenRightEyeOnly"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _RenderTex ("Render Tex", 2D) = "white" {}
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

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_MainTex);
            Texture2D _RenderTex;
            float4 _RenderTex_TexelSize;
            SamplerState sampler_PointClamp;
            int _ColourCorrect;

            float4 frag (v2f_img i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float4 colour;
                if (unity_StereoEyeIndex == 0)
                {
                    colour = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, i.uv);
                }
                else
                {
                    // Get screen dimensions
                    float2 screenSize = _ScreenParams.xy;

                    // Calculate the render area bounds (centered)
                    float2 renderSize = _RenderTex_TexelSize.zw;
                    float2 renderMin = (screenSize - renderSize) * 0.5;
                    float2 renderMax = renderMin + renderSize;

                    renderMin.y += 170;
                    renderMax.y += 170;

                    // Convert UV to screen coordinates
                    float2 screenPos = i.uv * screenSize;

                    // Check if we're within the render area
                    if (screenPos.x >= renderMin.x && screenPos.x <= renderMax.x &&
                        screenPos.y >= renderMin.y && screenPos.y <= renderMax.y)
                    {
                        // Map screen position to UV coordinates for the render texture
                        float2 localPos = screenPos - renderMin;
                        float2 renderUV = localPos / renderSize;

                        colour = _RenderTex.Sample(sampler_PointClamp, renderUV);

                        if (_ColourCorrect == 1)
                            colour = float4(colour.rgb, colour.a);
                    }
                    else
                    {
                        // Outside the render area, use the main texture
                        colour = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, i.uv);
                    }
                }
                return colour;
            }
            ENDCG
        }
    }
}