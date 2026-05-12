using System;
using Compute;
using Depth;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Rendering;

namespace PointCloud
{
    public class PointCloudGen : IDisposable
    {
        private struct VoxelData
        {
            public Vector3 colour;
            public uint count;
        }

        private static readonly int sizeof_VoxelData = System.Runtime.InteropServices.Marshal.SizeOf<VoxelData>();

        private static readonly int
            raycastStartPid = Shader.PropertyToID("raycastStart"),
            raycastEndPid = Shader.PropertyToID("raycastEnd"),
            roomToWorldPid = Shader.PropertyToID("_RoomToWorld"),
            worldToRoomPid = Shader.PropertyToID("_WorldToRoom"),
            lightPosPid = Shader.PropertyToID("lightPos"),
            stepSizePid = Shader.PropertyToID("stepSize"),
            offsetPid = Shader.PropertyToID("offset"),
            roomSizeXPid = Shader.PropertyToID("roomSizeX"),
            roomSizeYPid = Shader.PropertyToID("roomSizeY"),
            roomSizeZPid = Shader.PropertyToID("roomSizeZ"),
            voxelCapacityPid = Shader.PropertyToID("voxelCapacity"),
            roomSizePid = Shader.PropertyToID("_RoomSize"),
            blockSizePid = Shader.PropertyToID("_BlockSize"),
            removePointLightPid = Shader.PropertyToID("removePointLight"),
            justSaturatedPid = Shader.PropertyToID("justSaturated"),
            saturatedLinearColourPid = Shader.PropertyToID("saturatedLinearColour");

        private static readonly int
            graphicsIndirectArgsBid = Shader.PropertyToID("graphicsIndirectArgs"),
            voxelPointsBid = Shader.PropertyToID("voxelPoints"),
            imageBid = Shader.PropertyToID("image"),
            voxelStatusBid = Shader.PropertyToID("voxelStatus"),
            writeVoxelStatusBid = Shader.PropertyToID("writeVoxelStatus"),
            voxelDataBid = Shader.PropertyToID("voxelData"),
            writeVoxelDataBid = Shader.PropertyToID("writeVoxelData"),
            voxelsBid = Shader.PropertyToID("voxels"),
            writeVoxelsBid = Shader.PropertyToID("writeVoxels"),
            invMapBid = Shader.PropertyToID("invMap"),
            writeInvMapBid = Shader.PropertyToID("writeInvMap"),
            voxelCountersBid = Shader.PropertyToID("voxelCounters"),
            writeVoxelCountersBid = Shader.PropertyToID("writeVoxelCounters"),
            coarseVoxelMipsBid = Shader.PropertyToID("_CoarseVoxelMips"),
            fineMip0Bid = Shader.PropertyToID("_FineMip0"),
            fineMip1Bid = Shader.PropertyToID("_FineMip1"),
            fineMip2Bid = Shader.PropertyToID("_FineMip2"),
            sparseVoxelMapBid = Shader.PropertyToID("_SparseVoxelMap"),
            srcMipBid = Shader.PropertyToID("srcMip"),
            dstMipBid = Shader.PropertyToID("dstMip"),
            mipInnerSizePid = Shader.PropertyToID("mipInnerSize");

        private readonly int
            recordPositionsKid,
            updateVoxelsKid,
            setIndirectArgsKid,
            clearStatusKid,
            clearForegroundKid,
            drawRaycastKid,
            fillBaseMipsKid,
            reduceFineMipKid,
            expandBordersKid;

        private readonly ComputeBuffer
            voxelPoints,
            voxelStatus,
            voxelData,
            voxels,
            invMap,
            voxelCounters;

        private readonly RenderTexture coarseVoxelMips;
        public readonly RenderTexture fineMip0, fineMip1, fineMip2;

        private readonly GraphicsBuffer graphicsIndirectArgs;

        private readonly ComputePipeline voxelCmd, mipCmd;

        private const uint
            VX_BAD_MAX = ~0u,
            VX_SIZE = 8,
            VX_VOLUME = VX_SIZE * VX_SIZE * VX_SIZE,
            VX_VOXEL_COUNT = 0,
            VX_INDIRECT_WAVE = 3,
            VX_INDIRECT_THREAD = 6,
            VX_INDIRECT_STATUS = 9,
            VX_INDIRECT_BORDER0 = 12,
            VX_INDIRECT_REDUCE1 = 15,
            VX_INDIRECT_BORDER1 = 18,
            VX_INDIRECT_REDUCE2 = 21,
            VX_INDIRECT_BORDER2 = 24;

        private readonly int voxelCapacity;
        private readonly Vector3Int roomSize;

        private readonly ComputeShader cloudGen, cloudCast;

        private readonly Matrix4x4 worldToRoom;
        private readonly Matrix4x4 roomToWorld;

        private readonly MaterialPropertyBlock block = new();

        private readonly int stepSize;
        private readonly bool debugMode;

        private Vector3 saturatedColour = Vector3.one;

        private bool wasJustSaturated = false;

        private static int ThreadGroups(int threads, int groupSize) => (threads + groupSize - 1) / groupSize;

        public void Dispose()
        {
            voxelCmd?.Dispose();
            mipCmd?.Dispose();
            invMap?.Dispose();
            voxelPoints?.Dispose();
            voxelStatus?.Dispose();
            voxelData?.Dispose();
            voxels?.Dispose();
            voxelCounters?.Dispose();
            graphicsIndirectArgs?.Dispose();
            if (coarseVoxelMips) coarseVoxelMips.Release();
            if (fineMip0) fineMip0.Release();
            if (fineMip1) fineMip1.Release();
            if (fineMip2) fineMip2.Release();
        }

        public PointCloudGen(ComputeShaders shaders, Matrix4x4 worldToRoom, float voxelSizeMetres, int voxelCapacity, int stepSize, bool debugMode)
        {
            cloudGen = shaders.PointCloudGen;
            cloudCast = shaders.PointCloudRaycast;

            voxelCmd = new ComputePipeline(shaders);
            mipCmd = new ComputePipeline(shaders);

            this.debugMode = debugMode;
            this.stepSize = stepSize;
            this.voxelCapacity = voxelCapacity;

            this.worldToRoom = worldToRoom;
            roomToWorld = worldToRoom.inverse;

            recordPositionsKid = cloudGen.FindKernel("RecordPositions");
            updateVoxelsKid = cloudGen.FindKernel("UpdateVoxels");
            setIndirectArgsKid = cloudGen.FindKernel("SetIndirectArgs");
            clearStatusKid = cloudGen.FindKernel("ClearStatus");
            fillBaseMipsKid = cloudGen.FindKernel("FillBaseMips");
            reduceFineMipKid = cloudGen.FindKernel("ReduceFineMip");
            expandBordersKid = cloudGen.FindKernel("ExpandBorders");

            clearForegroundKid = cloudCast.FindKernel("ClearForeground");
            drawRaycastKid = cloudCast.FindKernel("DrawRaycast");

            Vector3 roomSizeMetres = roomToWorld.lossyScale;

            roomSize = new Vector3Int(128, 64, 128);
            // prefer power of two?
            roomSize = Vector3Int.Min(roomSize, new Vector3Int(
                Mathf.CeilToInt(roomSizeMetres.x / (voxelSizeMetres * VX_SIZE)),
                Mathf.CeilToInt(roomSizeMetres.y / (voxelSizeMetres * VX_SIZE)),
                Mathf.CeilToInt(roomSizeMetres.z / (voxelSizeMetres * VX_SIZE))
            ));

            if (debugMode)
            {
                voxelPoints = new ComputeBuffer(voxelCapacity, sizeof(float) * 6);
                float[] points = new float[voxelCapacity * 6];
                Array.Fill(points, -1);
                voxelPoints.SetData(points);
            }

            graphicsIndirectArgs = new GraphicsBuffer(
                GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured, 1, GraphicsBuffer.IndirectDrawArgs.size
            );
            GraphicsBuffer.IndirectDrawArgs[] drawArgs = new GraphicsBuffer.IndirectDrawArgs[graphicsIndirectArgs.count];
            Array.Fill(drawArgs, new GraphicsBuffer.IndirectDrawArgs
            {
                vertexCountPerInstance = 18,
                instanceCount = 0,
                startInstance = 0,
                startVertex = 0
            });
            graphicsIndirectArgs.SetData(drawArgs);

            voxelStatus = new ComputeBuffer((voxelCapacity + 31) / 32, sizeof(uint));
            voxelStatus.SetData(new uint[voxelStatus.count]);

            invMap = new ComputeBuffer((voxelCapacity + (int)VX_VOLUME - 1) / (int)VX_VOLUME, sizeof(uint));
            uint[] invMapData = new uint[invMap.count];
            Array.Fill(invMapData, VX_BAD_MAX);
            invMap.SetData(invMapData);

            voxelData = new ComputeBuffer(voxelCapacity, sizeof_VoxelData, ComputeBufferType.Raw);
            voxelData.SetData(new VoxelData[voxelCapacity]);

            voxels = new ComputeBuffer(roomSize.x * roomSize.y * roomSize.z, sizeof(uint));
            uint[] voxelsData = new uint[voxels.count];
            Array.Fill(voxelsData, VX_BAD_MAX);
            voxels.SetData(voxelsData);

            coarseVoxelMips = new RenderTexture(roomSize.x, roomSize.y, 0, RenderTextureFormat.ARGBHalf)
            {
                dimension = TextureDimension.Tex3D,
                volumeDepth = roomSize.z,
                useMipMap = true,
                autoGenerateMips = false,
                enableRandomWrite = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            coarseVoxelMips.Create();

            int maxBlocks = voxelCapacity / (int)VX_VOLUME;
            fineMip0 = CreatePaddedFineMip(maxBlocks, (int)VX_SIZE);
            fineMip1 = CreatePaddedFineMip(maxBlocks, (int)VX_SIZE / 2);
            fineMip2 = CreatePaddedFineMip(maxBlocks, (int)VX_SIZE / 4);

            voxelCounters = new ComputeBuffer(27, sizeof(uint), ComputeBufferType.IndirectArguments | ComputeBufferType.Structured);
            voxelCounters.SetData(new int[27]
            {
                0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1,
                0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1
            });

            SetConstants();
        }

        private void SetConstants()
        {
            cloudGen.SetMatrix(roomToWorldPid, roomToWorld);
            cloudGen.SetMatrix(worldToRoomPid, worldToRoom);
            cloudGen.SetInt(roomSizeXPid, roomSize.x);
            cloudGen.SetInt(roomSizeYPid, roomSize.y);
            cloudGen.SetInt(roomSizeZPid, roomSize.z);
            cloudGen.SetInt(voxelCapacityPid, voxelCapacity);
            cloudGen.SetInt(stepSizePid, stepSize);
            cloudGen.SetInt(offsetPid, 0);
            cloudGen.SetVector(lightPosPid, -999 * Vector3.one);

            cloudCast.SetMatrix(worldToRoomPid, worldToRoom);
            cloudCast.SetInt(roomSizeXPid, roomSize.x);
            cloudCast.SetInt(roomSizeYPid, roomSize.y);
            cloudCast.SetInt(roomSizeZPid, roomSize.z);
            cloudCast.SetInt(voxelCapacityPid, voxelCapacity);

            cloudGen.SetBuffer(setIndirectArgsKid, writeVoxelCountersBid, voxelCounters);
            cloudGen.SetBuffer(setIndirectArgsKid, graphicsIndirectArgsBid, graphicsIndirectArgs);

            cloudGen.SetBuffer(clearStatusKid, voxelCountersBid, voxelCounters);
            cloudGen.SetBuffer(clearStatusKid, writeVoxelStatusBid, voxelStatus);

            if (debugMode)
            {
                cloudGen.SetBuffer(recordPositionsKid, voxelCountersBid, voxelCounters);
                cloudGen.SetBuffer(recordPositionsKid, voxelDataBid, voxelData);
                cloudGen.SetBuffer(recordPositionsKid, voxelPointsBid, voxelPoints);
                cloudGen.SetBuffer(recordPositionsKid, invMapBid, invMap);
            }

            cloudGen.SetBuffer(updateVoxelsKid, writeVoxelCountersBid, voxelCounters);
            cloudGen.SetBuffer(updateVoxelsKid, writeVoxelStatusBid, voxelStatus);
            cloudGen.SetBuffer(updateVoxelsKid, writeVoxelDataBid, voxelData);
            cloudGen.SetBuffer(updateVoxelsKid, writeVoxelsBid, voxels);
            cloudGen.SetBuffer(updateVoxelsKid, voxelsBid, voxels);
            cloudGen.SetBuffer(updateVoxelsKid, writeInvMapBid, invMap);

            cloudGen.SetBuffer(fillBaseMipsKid, voxelDataBid, voxelData);
            cloudGen.SetTexture(fillBaseMipsKid, coarseVoxelMipsBid, coarseVoxelMips);
            cloudGen.SetTexture(fillBaseMipsKid, dstMipBid, fineMip0);
            cloudGen.SetBuffer(fillBaseMipsKid, invMapBid, invMap);

            // mip reduction and border kernels share these constant bindings
            foreach (int kid in new[] { reduceFineMipKid, expandBordersKid })
            {
                cloudGen.SetBuffer(kid, voxelCountersBid, voxelCounters);
                cloudGen.SetBuffer(kid, invMapBid, invMap);
                cloudGen.SetBuffer(kid, voxelsBid, voxels);
            }

            cloudCast.SetBuffer(drawRaycastKid, writeVoxelCountersBid, voxelCounters);
            cloudCast.SetBuffer(drawRaycastKid, writeVoxelDataBid, voxelData);
            cloudCast.SetBuffer(drawRaycastKid, writeVoxelsBid, voxels);
            cloudCast.SetBuffer(drawRaycastKid, voxelsBid, voxels);
            cloudCast.SetBuffer(drawRaycastKid, writeInvMapBid, invMap);

            DepthNormalGenerator.SetDepthParams(cloudGen, updateVoxelsKid);

            cloudCast.SetBuffer(clearForegroundKid, voxelStatusBid, voxelStatus);
            cloudCast.SetBuffer(clearForegroundKid, writeVoxelDataBid, voxelData);
            cloudCast.SetBuffer(clearForegroundKid, voxelDataBid, voxelData);
            cloudCast.SetBuffer(clearForegroundKid, voxelsBid, voxels);
            cloudCast.SetBuffer(clearForegroundKid, invMapBid, invMap);

            block.SetBuffer(voxelPointsBid, voxelPoints);
            Shader.SetGlobalTexture(coarseVoxelMipsBid, coarseVoxelMips);
            Shader.SetGlobalTexture(fineMip0Bid, fineMip0);
            Shader.SetGlobalTexture(fineMip1Bid, fineMip1);
            Shader.SetGlobalTexture(fineMip2Bid, fineMip2);
            Shader.SetGlobalBuffer(sparseVoxelMapBid, voxels);
            Shader.SetGlobalMatrix(worldToRoomPid, worldToRoom);
            Shader.SetGlobalMatrix(roomToWorldPid, roomToWorld);
            Shader.SetGlobalVector(roomSizePid, (Vector3)roomSize);

            // not sure if this is needed, so explicitly clear the RT
            int clearVoxelMipMapKid = cloudGen.FindKernel("ClearVoxelMipMap");
            cloudGen.SetTexture(clearVoxelMipMapKid, coarseVoxelMipsBid, coarseVoxelMips);
            cloudGen.Dispatch(clearVoxelMipMapKid, (roomSize.x + 3) / 4, (roomSize.y + 3) / 4, (roomSize.z + 3) / 4);
        }

        public void SetVoxelData(ComputeShader shader, int kernelKid)
        {
            shader.SetBuffer(kernelKid, sparseVoxelMapBid, voxels);
            shader.SetTextureFromGlobal(kernelKid, coarseVoxelMipsBid, coarseVoxelMipsBid);
            shader.SetTexture(kernelKid, fineMip0Bid, fineMip0);
            shader.SetTexture(kernelKid, fineMip1Bid, fineMip1);
            shader.SetTexture(kernelKid, fineMip2Bid, fineMip2);
        }

        private static Vector3Int GetPaddedDims(int blocks, int innerSize)
        {
            int stride = innerSize + 2;
            int rem = 2048 / stride;
            int z = blocks / (rem * rem);
            int y = (blocks - z * rem * rem) / rem;
            int x = Mathf.Min(blocks, rem);
            return new Vector3Int(x * stride, (y + 1) * stride, (z + 1) * stride);
        }

        private static RenderTexture CreatePaddedFineMip(int blocks, int innerSize)
        {
            Vector3Int shape = GetPaddedDims(blocks, innerSize);
            RenderTexture rt = new RenderTexture(shape.x, shape.y, 0, RenderTextureFormat.ARGBHalf)
            {
                dimension = TextureDimension.Tex3D,
                volumeDepth = shape.z,
                useMipMap = false,
                enableRandomWrite = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();
            return rt;
        }

        public void RemoveLightPos(bool remove) => cloudGen.SetInt(removePointLightPid, remove ? 1 : 0);
        public void UpdateSaturatedColour(Vector3 saturatedCol)
        {
            saturatedColour = saturatedCol;
            cloudGen.SetVector(saturatedLinearColourPid, saturatedCol);
        }
        public Vector3 GetSaturatedColour() => saturatedColour;
        public void UpdateLightPos(Vector3 lightPos) => cloudGen.SetVector(lightPosPid, lightPos);
        public void UpdateOffset(int offset) => cloudGen.SetInt(offsetPid, offset);
        public void UpdateVoxels() => voxelCmd.Invoke();

        public void UpdateMips(bool justSaturated = false)
        {
            if (justSaturated != wasJustSaturated)
            {
                wasJustSaturated = justSaturated;
                cloudGen.SetInt(justSaturatedPid, justSaturated ? 1 : 0);
            }

            mipCmd.Invoke();
        }

        public void AddCommands(ComputeBuffer image)
        {
            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Left);
            int imageSize = intrinsics.Resolution.x * intrinsics.Resolution.y;

            cloudGen.SetBuffer(updateVoxelsKid, imageBid, image);

            voxelCmd.DispatchDirect(cloudGen, updateVoxelsKid, ThreadGroups(imageSize / (stepSize * stepSize), 64));

            voxelCmd.DispatchDirect(cloudGen, setIndirectArgsKid, 1);

            voxelCmd.UsingKernel(cloudCast, clearForegroundKid);
            voxelCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_WAVE);

            if (debugMode)
            {
                voxelCmd.UsingKernel(cloudGen, recordPositionsKid);
                voxelCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_THREAD);
            }

            voxelCmd.UsingKernel(cloudGen, clearStatusKid);
            voxelCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_STATUS);

            // FillBaseMips writes padded mip 0 interior + coarse base
            mipCmd.UsingKernel(cloudGen, fillBaseMipsKid);
            mipCmd.DispatchIndirect(voxelCounters, VX_VOXEL_COUNT);
            mipCmd.GenerateMips(coarseVoxelMips);

            // mip 0: expand borders
            mipCmd.UsingKernel(cloudGen, expandBordersKid);
            mipCmd.SetInt(mipInnerSizePid, (int)VX_SIZE);
            mipCmd.SetTexture(dstMipBid, fineMip0);
            mipCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_BORDER0);

            // mip 0 -> mip 1: reduce then expand borders
            mipCmd.UsingKernel(cloudGen, reduceFineMipKid);
            mipCmd.SetInt(mipInnerSizePid, (int)VX_SIZE / 2);
            mipCmd.SetTexture(srcMipBid, fineMip0);
            mipCmd.SetTexture(dstMipBid, fineMip1);
            mipCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_REDUCE1);

            mipCmd.UsingKernel(cloudGen, expandBordersKid);
            mipCmd.SetTexture(dstMipBid, fineMip1);
            mipCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_BORDER1);

            // mip 1 -> mip 2: reduce then expand borders
            mipCmd.UsingKernel(cloudGen, reduceFineMipKid);
            mipCmd.SetInt(mipInnerSizePid, (int)VX_SIZE / 4);
            mipCmd.SetTexture(srcMipBid, fineMip1);
            mipCmd.SetTexture(dstMipBid, fineMip2);
            mipCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_REDUCE2);

            mipCmd.UsingKernel(cloudGen, expandBordersKid);
            mipCmd.SetTexture(dstMipBid, fineMip2);
            mipCmd.DispatchIndirect(voxelCounters, VX_INDIRECT_BORDER2);
        }

        public void DebugTestClearForeground()
        {
            VoxelData[] data = new VoxelData[512];
            for (int i = 0; i < data.Length; ++i)
            {
                data[i] = new VoxelData
                {
                    colour = new Vector3(i >= data.Length / 8 ? 0 : 1, 0, (i + i / 8 + i / 64) % 2),
                    count = 1
                };
            }

            uint[] status = new uint[512 / 32];
            for (int i = 0; i < status.Length / 8; ++i)
                status[i] = ~0u;

            voxelData.SetData(data);
            voxelStatus.SetData(status);

            Vector3 eyePosition = roomToWorld.MultiplyPoint3x4(new Vector3(0.5f / roomSize.x, 0.5f / roomSize.y, 1.0f / roomSize.z));
            Matrix4x4 eye = Matrix4x4.TRS(eyePosition, Quaternion.identity, Vector3.one);

            cloudGen.SetMatrixArray("_Depth_EyeToWorld", new[] { eye, eye });

            voxels.SetData(new[] { 0 });
            invMap.SetData(new[] { 0 });
            voxelCounters.SetData(new[] { 1 });
            cloudGen.Dispatch(setIndirectArgsKid, 1, 1, 1);
            cloudGen.Dispatch(clearForegroundKid, 512 * 32 / 64, 1, 1);
            cloudGen.Dispatch(recordPositionsKid, 512 / 64, 1, 1);
        }

        public void DebugSetVoxels()
        {
            Color[] colours = new Color[5] { Color.red, Color.green, Color.blue, Color.magenta, Color.yellow };

            VoxelData[] data = new VoxelData[5];
            for (int i = 0; i < 5; ++i)
            {
                data[i] = new VoxelData()
                {
                    colour = new Vector3(colours[i].r, colours[i].g, colours[i].b),
                    count = 1
                };
            }

            voxelData.SetData(data);

            invMap.SetData(new[] { 0 });
            voxelCounters.SetData(new[] { 1 });
            cloudGen.Dispatch(setIndirectArgsKid, 1, 1, 1);
            cloudGen.Dispatch(recordPositionsKid, 1, 1, 1);
        }

        public void DrawRaycast(Transform start, Transform end)
        {
            cloudGen.SetVector(raycastStartPid, start.position);
            cloudGen.SetVector(raycastEndPid, end.position);

            cloudGen.Dispatch(drawRaycastKid, 1, 1, 1);
            cloudGen.Dispatch(setIndirectArgsKid, 1, 1, 1);

            if (debugMode)
            {
                cloudGen.DispatchIndirect(recordPositionsKid, voxelCounters, 4 * VX_INDIRECT_THREAD);
            }
        }

        public void DrawVoxels(Material voxelsMat)
        {
            RenderParams rparams = new RenderParams(voxelsMat)
            {
                matProps = block,
                worldBounds = new Bounds(roomToWorld * new Vector4(0.5f, 0.5f, 0.5f, 1), roomToWorld.lossyScale * 2)
            };
            Graphics.RenderPrimitivesIndirect(rparams, MeshTopology.Triangles, graphicsIndirectArgs);
        }
    }
}