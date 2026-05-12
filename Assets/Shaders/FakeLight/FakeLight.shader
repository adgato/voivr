Shader "Unlit/FakeLight"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // make fog work
            #pragma multi_compile_fog

            #include "UnityCG.cginc"
            #include "Assets/Shaders/ToneMapUtil.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
            };


            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 lightPos = float3(0, 2, 4);
                float3 lightCol = float3(1.8, 1.8, 1.5);

                float3 toLight = lightPos - i.worldPos;
                float dist = length(toLight);
                float3 lightDir = toLight / dist;

                float attenuation = 1.0 / (dist * dist);
                float diffuse = max(0, dot(normalize(i.worldNormal), lightDir));

                float3 col = PCAPIToneMap(lightCol * diffuse * attenuation + 0.015);
                return float4(col, 1);
            }
            ENDCG
        }
    }
}
