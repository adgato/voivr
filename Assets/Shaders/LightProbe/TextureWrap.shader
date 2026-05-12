Shader "Custom/TextureWrap"
{
    Properties
    {
        _ImageWidth ("Image Width", Float) = 1280
        _ImageHeight ("Image Height", Float) = 960
        _CameraFOV ("Camera FOV", Range(0, 180)) = 108
        _MainTex ("Main Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _ImageWidth;
            float _ImageHeight;
            float _CameraFOV;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 normal : NORMAL;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = v.normal;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                const float DEG_2_RAD = 0.0174532925199f;
                const float PI = 3.1415927f;
                float3 n = normalize(i.normal.xyz);
                float2 p = float2(atan2(n.x, n.z), acos(n.y) - PI * 0.5f);

                float2 fov = _CameraFOV * DEG_2_RAD * float2(1, _ImageHeight / _ImageWidth);

                float2 uv = (p + 0.5f * fov) / fov;

                return all(uv > 0 && uv < 1) ? tex2D(_MainTex, uv) : float4(0, 0, 0, 1);
            }
            ENDCG
        }
    }
}
