Shader "Custom/DepthBilateral"
{
    Properties
    {
        _BilateralDepthThreshold ("Bilateral Depth Threshold", Range(0.0001, 0.5)) = 0.05
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
        }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"
            #include "DepthUtil.cginc"

            // Texture2DArray<float> _EnvironmentDepthTexture;
            // SamplerState sampler_EnvironmentDepthTexture;
            float4 _EnvironmentDepthTexture_TexelSize;
            float _EyeIndex;

            float _BilateralDepthThreshold;
            #define BILATERAL_RADIUS 2

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float frag(v2f i) : SV_Target
            {
                float2 texelSize = _EnvironmentDepthTexture_TexelSize.xy;

                float centreDepth = SampleLinearDepth(i.uv.xy, _EyeIndex);

                float filteredDepth = 0;
                float totalWeight = 0;

                float spatialFalloff = -0.5 / (BILATERAL_RADIUS * BILATERAL_RADIUS);
                float rangeFalloff = -0.5 / (_BilateralDepthThreshold * _BilateralDepthThreshold);

                for (int y = -BILATERAL_RADIUS; y <= BILATERAL_RADIUS; ++y)
                {
                    [unroll]
                    for (int x = -BILATERAL_RADIUS; x <= BILATERAL_RADIUS; ++x)
                    {
                        float2 xy = float2(x, y);
                        float sampleDepth = SampleLinearDepth(i.uv.xy + xy * texelSize, _EyeIndex);

                        float spatialWeight = exp(dot(xy, xy) * spatialFalloff);

                        float depthDiff = sampleDepth - centreDepth;
                        float rangeWeight = exp(depthDiff * depthDiff * rangeFalloff);

                        float weight = spatialWeight * rangeWeight;

                        filteredDepth += sampleDepth * weight;
                        totalWeight += weight;
                    }
                }

                filteredDepth /= totalWeight;
                return filteredDepth;
            }
            ENDCG
        }
    }
}