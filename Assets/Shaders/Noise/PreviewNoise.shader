Shader "Custom/PreviewNoise"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _NoiseScale ("Noise Stretch", Float) = 1.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Assets/Shaders/ToneMapUtil.cginc"

            #include "UnityCG.cginc"

            Texture2D _MainTex;
            SamplerState sampler_MainTex;
            float4 _MainTex_TexelSize;
            float _NoiseScale;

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

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv.xy;
                return o;
            }


            // https://www.shadertoy.com/view/ctj3Wc
            uint pcg(uint v)
            {
                uint state = v * 747796405u + 2891336453u;
                uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
                return (word >> 22u) ^ word;
            }

            // https://www.shadertoy.com/view/3XVBzz
            float gaussianAt(float2 uv)
            {
                uint seed = asuint(uv.x) ^ asuint(uv.y) * 15823u;
                float u1 = max(pcg(seed) / 4294967295.0, 1e-7);
                float u2 = pcg(seed ^ 0xBADF00Du) / 4294967295.0;
                return sqrt(-2.0 * log(u1)) * cos(6.2831853 * u2);
            }

            // https://www.shadertoy.com/view/tXSfDm
            float2 rand2(float2 xy)
            {
                return frac(sin(float2(
                    dot(xy, float2(12.9898, 78.233)),
                    dot(xy, float2(39.3468, 11.135))
                )) * 43758.5453f);
            }

            //
            // // https://www.shadertoy.com/view/3XVBzz
            // float gaussianAt(float2 offset)
            // {
            //     float2 u = rand2(offset);
            //     return sqrt(-2.0 * log(max(u.x, 1e-7))) * cos(6.2831853 * u.y);
            // }


            float GetScreenNoise(float3 colour, float2 screenPos)
            {
                float2 p = (screenPos - 0.499) * _NoiseScale;
                float2 cell = floor(p) + rand2(float2(_Time.y, unity_StereoEyeIndex));
                float2 t = frac(p);

                float n00 = gaussianAt(cell + float2(0, 0));
                float n10 = gaussianAt(cell + float2(1, 0));
                float n01 = gaussianAt(cell + float2(0, 1));
                float n11 = gaussianAt(cell + float2(1, 1));

                float2 normalisation = sqrt(_NoiseAlpha * colour + _NoiseBeta) * _NoiseScale;
                return lerp(lerp(n00, n10, t.x), lerp(n01, n11, t.x), t.y) * normalisation;
            }



            float4 frag (v2f i) : SV_Target
            {
                float4 originalColour = _MainTex.Sample(sampler_MainTex, i.uv);

                float3 linearColour = PCAPIToneMapInv(originalColour.rgb);

                linearColour += GetScreenNoise(linearColour, i.uv * _MainTex_TexelSize.zw);

                return float4(saturate(PCAPIToneMap(linearColour)), 1);
            }
            ENDCG
        }
    }
}
