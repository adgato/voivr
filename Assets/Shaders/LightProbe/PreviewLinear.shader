Shader "Custom/PreviewLinear"
{
    Properties
    {
        _Scale ("Scale", Range(0, 10)) = 0.5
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
            #include "LightProbeUtil.cginc"

            Texture2D<float3> _MainTex;
            SamplerState sampler_MainTex;

            float _Scale;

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
                // return float4(_MainTex.SampleLevel(sampler_MainTex, i.uv, 0) - _Scale, 1);
                return float4(PCAPIToneMap(_MainTex.Sample(sampler_MainTex, i.uv).rgb).rgb - _Scale, 1);
            }
            ENDCG
        }
    }
}