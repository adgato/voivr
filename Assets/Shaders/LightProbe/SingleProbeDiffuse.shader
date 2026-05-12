Shader "Custom/SingleProbeDiffuse"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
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

            #pragma shader_feature_local USE_PROBE_LIGHTING

            #include "UnityCG.cginc"
            #include "LightProbeUtil.cginc"

            sampler2D _MainTex;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 normal : NORMAL;
                float4 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldDir(v.normal);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                const float INV_PI = 0.318309886184f;


                float3 albedo = tex2D(_MainTex, i.uv).rgb;

#if USE_PROBE_LIGHTING
                float3 light = SampleProbeHemisphere(normalize(i.normal)).rgb;
#else
                float3 light = 1 / INV_PI;
#endif
                float3 colour = light * INV_PI * albedo;

                return float4(colour, 1);
            }
            ENDCG
        }
    }
}