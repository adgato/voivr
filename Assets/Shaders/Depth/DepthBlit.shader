Shader "Custom/DepthBlit"
{
    Properties
    {
        [Toggle] _EyeIndex ("Use Right Eye", Float) = 0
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
            #pragma vertex vert
            #pragma fragment frag

            Texture2DArray<float> _EnvironmentDepthTexture;
            SamplerState sampler_EnvironmentDepthTexture;

            float _EyeIndex;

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

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float frag (v2f i) : SV_Target
            {
                return _EnvironmentDepthTexture.Sample(sampler_EnvironmentDepthTexture, float3(i.uv.xy, _EyeIndex)).r;
            }
            ENDCG
        }
    }
}