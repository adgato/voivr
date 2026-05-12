Shader "Custom/BlurSharpen"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _TempTex ("Temp Tex", 2D) = "black" {}
    }
    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
        }

        CGINCLUDE
        #include "UnityCG.cginc"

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


        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        sampler2D _TempTex;
        ENDCG

        // Pass 0: Blur1 - Horizontal 3-tap Gaussian
        // Kernel: [1, 2, 1] / 4
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float2 dx = float2(_MainTex_TexelSize.x, 0);

                float4 c = tex2D(_MainTex, uv) * 0.5;
                c += (tex2D(_MainTex, uv - dx) + tex2D(_MainTex, uv + dx)) * 0.25;
                return c;
            }
            ENDCG
        }

        // Pass 1: Blur2 - Horizontal 5-tap Gaussian
        // Kernel: [1, 4, 6, 4, 1] / 16
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float2 dx = float2(_MainTex_TexelSize.x, 0);
                float2 dx2 = dx * 2.0;

                float4 c = tex2D(_MainTex, uv) * 0.375;
                c += (tex2D(_MainTex, uv - dx) + tex2D(_MainTex, uv + dx)) * 0.25;
                c += (tex2D(_MainTex, uv - dx2) + tex2D(_MainTex, uv + dx2)) * 0.0625;
                return c;
            }
            ENDCG
        }

        // Pass 2: Compose - Vertical 3-tap on _MainTex, vertical 5-tap on _TempTex, average
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag


            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float2 dy = float2(0, _MainTex_TexelSize.y);
                float2 dy2 = dy * 2.0;

                // Vertical 3-tap on _MainTex (completes the 3x3 Gaussian)
                float4 blur3 = tex2D(_MainTex, uv) * 0.5;
                blur3 += (tex2D(_MainTex, uv - dy) + tex2D(_MainTex, uv + dy)) * 0.25;

                // Vertical 5-tap on _TempTex (completes the 5x5 Gaussian)
                float4 blur5 = tex2D(_TempTex, uv) * 0.375;
                blur5 += (tex2D(_TempTex, uv - dy) + tex2D(_TempTex, uv + dy)) * 0.25;
                blur5 += (tex2D(_TempTex, uv - dy2) + tex2D(_TempTex, uv + dy2)) * 0.0625;

                return 1.5 * blur3 - 0.5 * blur5;
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;

                // 3x3 gaussian filter
                float2 mdxy = 0.5 * _MainTex_TexelSize.xy;
                float4 blur = tex2D(_MainTex, uv + float2(-mdxy.x, -mdxy.y));
                blur += tex2D(_MainTex, uv + float2(mdxy.x, -mdxy.y));
                blur += tex2D(_MainTex, uv + float2(-mdxy.x, mdxy.y));
                blur += tex2D(_MainTex, uv + float2(mdxy.x, mdxy.y));
                return blur * 0.25;
            }
            ENDCG
        }
    }
}