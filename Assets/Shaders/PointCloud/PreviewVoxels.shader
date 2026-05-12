Shader "Custom/PreviewVoxels"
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
            // Upgrade NOTE: excluded shader from OpenGL ES 2.0 because it uses non-square matrices
            #pragma exclude_renderers gles

            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawArgs
            #include "UnityIndirect.cginc"

            StructuredBuffer<float2x3> voxelPoints;
            float4x4 _RoomToWorld;
            float4x4 _WorldToRoom;
            float3 _RoomSize;
            #define VX_SIZE 8

            struct appdata
            {
                uint vertexID : SV_VertexID;
                uint instanceID : SV_InstanceID;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 colour : COLOR;
            };

            v2f vert(appdata v)
            {
                InitIndirectDrawArgs(0);
                v2f o;
                uint instanceID = GetIndirectInstanceID(v.instanceID);
                uint vertexID = GetIndirectVertexID(v.vertexID);

                float2x3 voxelPoint = voxelPoints[instanceID];

                float3 roomPos = voxelPoint[0];

                if (roomPos.x < 0)
                {
                    o.pos = float4(0, 0, 0, -1);
                    o.colour = 0;
                    return o;
                }

                // draw the three faces of a cube which face the camera

                float3 cameraRoomPos = mul(_WorldToRoom, float4(_WorldSpaceCameraPos, 1)).xyz;
                float3 toCameraDir = cameraRoomPos - roomPos;

                uint faceIndex = vertexID / 6;
                uint triVertexID = vertexID % 6;

                float faceSign = sign(faceIndex == 0 ? toCameraDir.x : faceIndex == 1 ? toCameraDir.y : toCameraDir.z);

                uint triIndex = triVertexID / 3;
                uint cornerID = triVertexID % 3;

                uint quadCorner = cornerID + (triIndex == 1 && cornerID > 0); // 0,1,2, 0,2,3

                float2 quadUV = float2(quadCorner == 2 || quadCorner == 3, quadCorner == 1 || quadCorner == 2) * 2 - 1;

                float3 corner = float3(faceSign, quadUV.y, quadUV.x * faceSign);
                float3 vertexPos = faceIndex == 0 ? corner.xyz : faceIndex == 1 ? corner.zxy : corner.yzx;

                roomPos += vertexPos / (_RoomSize * VX_SIZE * 2);

                float3 worldPos = mul(_RoomToWorld, float4(roomPos, 1)).xyz;

                o.pos = mul(UNITY_MATRIX_VP, float4(worldPos, 1));
                o.colour = float4(voxelPoint[1], 1);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                return i.colour;
            }
            ENDCG
        }
    }
}