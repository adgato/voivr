Shader "Custom/DepthNormal"
{
    Properties
    {
        _MainTex ("Main Tex", 2DArray) = "white" {}
        _DepthEdgeThres ("Depth Edge Thres", Range(0, 0.1)) = 0.05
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

            Texture2DArray<float> _MainTex;
            SamplerState sampler_MainTex;
            float4 _MainTex_TexelSize;

            float _EyeIndex;
            float _DepthEdgeThres;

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

            float3 GetViewPos(float2 uv)
            {
                float linearDepth = _Depth_LinearTexture.SampleLevel(sampler_Depth_LinearTexture, float3(uv, _EyeIndex), 0);
                float2 view = (uv * float2(_Depth_Width, _Depth_Height) - _Depth_PrinciplePoint[_EyeIndex].xy) / _Depth_FocalLength[_EyeIndex].xy;
                return float3(view * linearDepth, linearDepth);
            }

            float2 frag(v2f i) : SV_Target
            {
                float2 texelSize = 1.0 / float2(_Depth_Width, _Depth_Height);
                float2 uv = i.uv.xy;

                float3 vp[8];

                vp[0] = GetViewPos(uv + float2(-1, -1) * texelSize);
                vp[1] = GetViewPos(uv + float2(0, -1) * texelSize);
                vp[2] = GetViewPos(uv + float2(1, -1) * texelSize);

                vp[3] = GetViewPos(uv + float2(-1, 0) * texelSize);
                vp[4] = GetViewPos(uv + float2(1, 0) * texelSize);

                vp[5] = GetViewPos(uv + float2(-1, 1) * texelSize);
                vp[6] = GetViewPos(uv + float2(0, 1) * texelSize);
                vp[7] = GetViewPos(uv + float2(1, 1) * texelSize);

                float3 sobelX = (vp[2] + 2.0 * vp[4] + vp[7]) - (vp[0] + 2.0 * vp[3] + vp[5]);
                float3 sobelY = (vp[5] + 2.0 * vp[6] + vp[7]) - (vp[0] + 2.0 * vp[1] + vp[2]);

                float3 normal = cross(sobelY, sobelX);

                bool isEdge = dot(normal, normal) > _DepthEdgeThres * _DepthEdgeThres;

                return EncodeNormal(isEdge ? float3(0, 0, 1) : normalize(normal));
            }
            ENDCG
        }
    }
}