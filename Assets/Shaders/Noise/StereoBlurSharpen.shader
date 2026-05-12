Shader "Custom/StereoBlurSharpen"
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
            "RenderType"="Transparent"
            "Queue"="Transparent"
        }
        ZWrite Off
        ZTest Always
        Cull Off

        CGINCLUDE
        #pragma multi_compile_local __ UNITY_SINGLE_PASS_STEREO
        #pragma multi_compile_local __ STEREO_MULTIVIEW_ON
        #include "UnityCG.cginc"

        struct appdata
        {
            float4 vertex : POSITION;
            float4 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2f vert(appdata v)
        {
            v2f o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.uv.xy;
            return o;
        }

        UNITY_DECLARE_SCREENSPACE_TEXTURE(_MainTex);
        float4 _MainTex_TexelSize;
        UNITY_DECLARE_SCREENSPACE_TEXTURE(_TempTex);
        float4 _TempTex_TexelSize;
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv;
                float2 dx = float2(_MainTex_TexelSize.x, 0);

                float4 c = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv) * 0.5;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv - dx) * 0.25;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + dx) * 0.25;
                return c;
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
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv;
                float2 dx = float2(_MainTex_TexelSize.x, 0);
                float2 dx2 = dx * 2.0;

                float4 c = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv) * 0.375;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv - dx) * 0.25;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + dx) * 0.25;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv - dx2) * 0.0625;
                c += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + dx2) * 0.0625;
                return c;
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
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv;
                float2 dy = float2(0, _MainTex_TexelSize.y);
                float2 dy2 = dy * 2.0;

                float4 blur3 = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv) * 0.5;
                blur3 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv - dy) * 0.25;
                blur3 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_MainTex, uv + dy) * 0.25;

                float4 blur5 = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv) * 0.375;
                blur5 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv - dy) * 0.25;
                blur5 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + dy) * 0.25;
                blur5 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv - dy2) * 0.0625;
                blur5 += UNITY_SAMPLE_SCREENSPACE_TEXTURE(_TempTex, uv + dy2) * 0.0625;
                return 1.5 * blur3 - 0.5 * blur5;
            }
            ENDCG
        }
    }
}