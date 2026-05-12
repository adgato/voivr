Shader "Custom/PreviewOcclusion"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        [Toggle] _EyeIndex ("Use Right Eye", Float) = 0
        _PointRadius ("Point Radius", Range(0, 1)) = 0.1
        _PointFalloff ("Point Falloff", Range(0, 1)) = 0.1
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

            #include "Assets/Shaders/Depth/DepthUtil.cginc"

            Texture2D _MainTex;
            SamplerState sampler_MainTex;

            float _EyeIndex;
            float _PointRadius;
            float _PointFalloff;

            ByteAddressBuffer shadowMap;
            uint shadowMapRes;

            StructuredBuffer<float3> lightWorldPos;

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

            float ShadowDist(uint idx)
            {
                return asfloat(shadowMap.Load(idx * 4));
            }

            float SampleShadowMapFiltered(uint lightIdx, float3 lightDir)
            {
                uint res = shadowMapRes;
                uint offset = lightIdx * res * res;
                float2 shadowMapUV = EncodeNormal(lightDir.xzy) * 0.5 + 0.5;

                float2 coordCont = shadowMapUV * res;
                uint2 coord = coordCont;
                float2 frac = coordCont - coord;

                uint2 coord00 = clamp(coord, 0, res - 1);
                uint2 coord10 = clamp(coord + uint2(1, 0), 0, res - 1);
                uint2 coord01 = clamp(coord + uint2(0, 1), 0, res - 1);
                uint2 coord11 = clamp(coord + uint2(1, 1), 0, res - 1);

                float depth00 = ShadowDist(offset + coord00.y * res + coord00.x);
                float depth10 = ShadowDist(offset + coord10.y * res + coord10.x);
                float depth01 = ShadowDist(offset + coord01.y * res + coord01.x);
                float depth11 = ShadowDist(offset + coord11.y * res + coord11.x);

                float minDepth = min(min(min(depth00, depth10), depth01), depth11);
                depth00 = depth00 > 1E4 ? minDepth : depth00;
                depth10 = depth10 > 1E4 ? minDepth : depth10;
                depth01 = depth01 > 1E4 ? minDepth : depth01;
                depth11 = depth11 > 1E4 ? minDepth : depth11;

                float depth0 = lerp(depth00, depth10, frac.x);
                float depth1 = lerp(depth01, depth11, frac.x);
                return lerp(depth0, depth1, frac.y);
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 originalColour = _MainTex.Sample(sampler_MainTex, i.uv);

                float3 worldPos = DepthScreenToWorld(i.uv.xy * float2(_Depth_Width, _Depth_Height), _EyeIndex).xyz;

                const uint lightIdx = 0;

                float3 lightDisp = worldPos.xyz - lightWorldPos[lightIdx];

                // float2 shadowMapUV = EncodeNormal(normalize(lightDisp).xzy) * 0.5 + 0.5;
                // return float4(abs(worldPos) % 0.1 * 10, 1);
                float shadow = SampleShadowMapFiltered(lightIdx, normalize(lightDisp));

                float visible = 1 - saturate((length(lightDisp) - shadow - _PointRadius) / _PointFalloff);

                return float4(saturate(visible).rrr, 1);
            }
            ENDCG
        }
    }
}