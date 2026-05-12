using System;
using Compute;
using Depth;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Occlusion
{
    public class ShadowMap : IDisposable
    {
        private static readonly int
            shadowMapResPid = Shader.PropertyToID("shadowMapRes"),
            lightPosPid = Shader.PropertyToID("lightPos");

        private static readonly int
            shadowMapBid = Shader.PropertyToID("shadowMap"),
            rawDistancesBid = Shader.PropertyToID("rawDistances"),
            _ShadowMapBid = Shader.PropertyToID("_ShadowMap");

        private readonly int
            initShadowMapKid,
            clearBufferKid,
            updateMapKid,
            copyToTextureKid;

        private readonly ComputeShader shadowMap;
        private readonly ComputePipeline cmd;

        private readonly ComputeBuffer rawDistances;
        private readonly RenderTexture shadowMapTexture;

        private readonly int depthWidth, depthHeight;
        private readonly int mapSize;

        private static int ThreadGroups(int threads, int groupSize = 64) => (threads + groupSize - 1) / groupSize;

        public void Dispose()
        {
            cmd?.Dispose();
            rawDistances?.Dispose();
            if (shadowMapTexture) shadowMapTexture.Release();
        }

        public ShadowMap(ComputeShaders shaders, int shadowMapRes = 64)
        {
            cmd = new ComputePipeline(shaders);
            shadowMap = shaders.ShadowMap;

            Vector2Int depthShape = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Left).Resolution;

            depthWidth = depthShape.x;
            depthHeight = depthShape.y;
            mapSize = shadowMapRes * shadowMapRes * 6;

            initShadowMapKid = shadowMap.FindKernel("InitShadowMap");
            clearBufferKid = shadowMap.FindKernel("ClearBuffer");
            updateMapKid = shadowMap.FindKernel("UpdateMap");
            copyToTextureKid = shadowMap.FindKernel("CopyToTexture");

            rawDistances = new ComputeBuffer(mapSize, sizeof(float), ComputeBufferType.Raw);

            shadowMapTexture = new RenderTexture(shadowMapRes, shadowMapRes, 0, GraphicsFormat.R16_SFloat)
            {
                dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray,
                volumeDepth = 6,
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            shadowMapTexture.Create();

            SetConstants();
        }

        private void SetConstants()
        {
            DepthNormalGenerator.SetDepthParams(shadowMap, updateMapKid);

            shadowMap.SetInt(shadowMapResPid, shadowMapTexture.width);

            shadowMap.SetBuffer(clearBufferKid, rawDistancesBid, rawDistances);

            shadowMap.SetBuffer(updateMapKid, rawDistancesBid, rawDistances);

            shadowMap.SetBuffer(copyToTextureKid, rawDistancesBid, rawDistances);
            shadowMap.SetTexture(copyToTextureKid, shadowMapBid, shadowMapTexture);

            shadowMap.SetTexture(initShadowMapKid, shadowMapBid, shadowMapTexture);
            shadowMap.Dispatch(initShadowMapKid, ThreadGroups(mapSize), 1, 1);

            Shader.SetGlobalTexture(_ShadowMapBid, shadowMapTexture);
        }

        public void UpdateLightPos(Vector3 lightPos)
        {
            shadowMap.SetVector(lightPosPid, lightPos);
        }

        public void AddCommands()
        {
            cmd.DispatchDirect(shadowMap, clearBufferKid, ThreadGroups(mapSize));
            cmd.DispatchDirect(shadowMap, updateMapKid, ThreadGroups(depthWidth * depthHeight));
            cmd.DispatchDirect(shadowMap, copyToTextureKid, ThreadGroups(mapSize));
        }

        public void Update() => cmd.Invoke();
    }
}