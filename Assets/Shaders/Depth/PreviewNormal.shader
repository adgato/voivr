Shader "Custom/PreviewNormal"
{
    Properties
    {
        _Depth_NormalTexture ("Depth Tex", 2DArray) = "white" {}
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
            #include "DepthUtil.cginc"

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

            float4 frag(v2f i) : SV_Target
            {
                float3 normal = DecodeNormal(_Depth_NormalTexture.Sample(sampler_Depth_NormalTexture, float3(i.uv.xy, 0)));

                bool atEdge = normal.z > 0.5;

                normal.z *= -1;

                return atEdge ? float4(0, 0, 0, 1) : float4(normal * 0.5 + 0.5, 1);
            }
            ENDCG
        }
    }
}