Shader "Custom/PreviewPointCloud"
{
    Properties {}

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
            "Queue"="Geometry"
        }
        LOD 100

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        ZTest On

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            StructuredBuffer<float3> updateBasisPoints;
            StructuredBuffer<float3> updateBasisNormals;

            struct appdata
            {
                uint instanceID : SV_InstanceID;
                uint vertexID : SV_VertexID;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 colour : COLOR;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 worldPos = updateBasisPoints[v.instanceID];

                float3 viewRay = normalize(_WorldSpaceCameraPos - worldPos);
                float3 worldUp = normalize(UNITY_MATRIX_V[1].xyz);
                float3 cameraRight = normalize(cross(viewRay, worldUp));
                float3 cameraUp = normalize(cross(cameraRight, viewRay));

                const float root3Over2 = 0.866025403784;

                float2 triVertices[3];
                triVertices[0] = float2(0, 1);
                triVertices[1] = float2(root3Over2, -0.5);
                triVertices[2] = float2(-root3Over2, -0.5);

                float2 offset = triVertices[v.vertexID % 3];
                worldPos += (cameraRight * offset.x + cameraUp * offset.y) * 0.01;

                o.pos = mul(UNITY_MATRIX_VP, float4(worldPos, 1));
                o.uv = offset + 0.5;
                o.colour = float4(updateBasisNormals[v.instanceID] * 0.5 + 0.5, 1);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                const float2 ext = i.uv - 0.5;
                const float dist = dot(ext, ext);

                if (dist > 0.25)
                    discard;

                const float3 sphere = float3(ext, sqrt(0.25 - dist));

                const float3 lightDir = float3(0.577, 0.577, 0.577);
                const float3 normal = normalize(sphere);
                const float diffuse = dot(normal, lightDir) * 0.5 + 0.5;
                const float specular = pow(max(reflect(-lightDir, normal).z, 0.0), 16);

                const float3 baseColor = i.colour * diffuse + 0.05 * specular;

                return float4(baseColor, 1);
            }

            ENDCG
        }
    }
}