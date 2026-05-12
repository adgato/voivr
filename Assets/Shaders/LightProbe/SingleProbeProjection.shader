Shader "Custom/SingleProbeProjection"
{
    Properties
    {
        _PPD ("Pixels Per Degree", Float) = 18
        _MainTex ("Texture", 2D) = "white" {}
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

            #include "UnityCG.cginc"
            #include "LightProbeUtil.cginc"

            float _PPD;
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv.xy;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                const float DEG_2_RAD = 0.0174532925199f;

                float2 ndc = i.uv * 2 - 1;
                float halfFOV = _MainTex_TexelSize.zw / _PPD * 0.5f * DEG_2_RAD;
                float3 rayDir = float3(ndc * tan(halfFOV), 1.0f);

                float3 normal = normalize(rayDir);
                float3 worldNormal = mul((float3x3)unity_CameraToWorld, normal);

                float4 original = tex2D(_MainTex, i.uv);

                return float4(lerp(original.rgb, SampleNearestProbe(worldNormal), 1), original.a);
            }
            ENDCG
        }
    }
}