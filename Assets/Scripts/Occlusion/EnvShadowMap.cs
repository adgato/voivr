using System;
using System.Collections.Generic;
using System.Linq;
using Compute;
using Depth;
using PassthroughCameraSamples;
using Streaming;
using Unity.XR.Oculus;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Occlusion
{
    public class EnvShadowMap : IDisposable
    {
        private static readonly int
            shadowMapBid = Shader.PropertyToID("shadowMap"),
            lightWorldPosBid = Shader.PropertyToID("lightWorldPos"),
            guidanceImageBid = Shader.PropertyToID("guidanceImage"),
            greyscaleImageBid = Shader.PropertyToID("greyscaleImage"),
            destImageBid = Shader.PropertyToID("destImage"),
            srcBid = Shader.PropertyToID("src"),
            destBid = Shader.PropertyToID("dest"),
            shadowMaskBid = Shader.PropertyToID("shadowMask");

        private static readonly int
            lightCountPid = Shader.PropertyToID("lightCount"),
            alphaPid = Shader.PropertyToID("alpha"),
            shadowMapResPid = Shader.PropertyToID("shadowMapRes"),
            imageWidthPid = Shader.PropertyToID("imageWidth"),
            imageHeightPid = Shader.PropertyToID("imageHeight"),
            epsilonPid = Shader.PropertyToID("epsilon"),
            lightIdxPid = Shader.PropertyToID("lightIdx");

        private readonly int
            updateMapKid,
            fillMeansKid,
            fillCoeffsKid,
            fillMaskKid,
            downsampleKid,
            boxKid;

        private readonly int lightCount;

        private readonly ComputeBuffer shadowMaps;
        private readonly ComputeBuffer lightWorldPosBuffer;
        private readonly ComputeBuffer greyscaleImage;
        private readonly ComputeBuffer means, temp;

        private readonly Vector3[] lightWorldPos;

        private readonly int shadowMapRes;
        private readonly int depthSize;

        private int lightIdx = 0;

        private readonly int imageWidth, imageHeight;

        private readonly ComputeShader envShadowMap;

        private readonly RenderTexture shadowMask;

        private static int ThreadGroups(int threads, int groupSize = 64) => (threads + groupSize - 1) / groupSize;


        public void Dispose()
        {
            shadowMaps?.Dispose();
            lightWorldPosBuffer?.Dispose();
            greyscaleImage?.Dispose();
            means?.Dispose();
            temp?.Dispose();
        }

        public EnvShadowMap(ComputeShaders shaders, int lightCount = 1, int shadowMapRes = 320)
        {
            this.lightCount = lightCount;
            envShadowMap = shaders.EnvShadowMap;
            this.shadowMapRes = shadowMapRes;

            Vector2Int depthShape = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Left).Resolution;
            depthSize = depthShape.x * depthShape.y;

            updateMapKid = envShadowMap.FindKernel("UpdateMap");
            fillMeansKid = envShadowMap.FindKernel("FillMeans");
            fillCoeffsKid = envShadowMap.FindKernel("FillCoeffs");
            fillMaskKid = envShadowMap.FindKernel("FillMask");
            boxKid = envShadowMap.FindKernel("Box");
            downsampleKid = envShadowMap.FindKernel("Downsample");

            lightWorldPosBuffer = new ComputeBuffer(lightCount, sizeof(float) * 3);
            lightWorldPos = new Vector3[lightCount];

            shadowMaps = new ComputeBuffer(shadowMapRes * shadowMapRes * lightCount, sizeof(float), ComputeBufferType.Raw);
            float[] farValue = new float[shadowMaps.count];
            Array.Fill(farValue, 1E6f);
            shadowMaps.SetData(farValue);

            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Left);
            imageWidth = intrinsics.Resolution.x;
            imageHeight = intrinsics.Resolution.y;

            shadowMask = new RenderTexture(imageWidth / 2, imageHeight / 2, 0, GraphicsFormat.R32_SFloat)
            {
                enableRandomWrite = true
            };
            shadowMask.Create();

            means = new ComputeBuffer(imageWidth * imageHeight / 4, sizeof(float) * 4);
            temp = new ComputeBuffer(imageWidth * imageHeight / 4, sizeof(float) * 4);

            greyscaleImage = new ComputeBuffer(imageWidth * imageHeight / 4, sizeof(float));

            SetConstants();
        }

        private void SetConstants()
        {
            envShadowMap.SetBuffer(downsampleKid, destImageBid, greyscaleImage);

            envShadowMap.SetBuffer(fillMeansKid, greyscaleImageBid, greyscaleImage);

            envShadowMap.SetBuffer(fillMaskKid, greyscaleImageBid, greyscaleImage);
            envShadowMap.SetBuffer(updateMapKid, lightWorldPosBid, lightWorldPosBuffer);
            envShadowMap.SetBuffer(updateMapKid, shadowMapBid, shadowMaps);

            envShadowMap.SetBuffer(fillMeansKid, lightWorldPosBid, lightWorldPosBuffer);
            envShadowMap.SetBuffer(fillMeansKid, shadowMapBid, shadowMaps);
            envShadowMap.SetBuffer(fillMeansKid, destBid, means);
            envShadowMap.SetTexture(fillMeansKid, shadowMaskBid, shadowMask);

            envShadowMap.SetBuffer(fillCoeffsKid, destBid, means);
            envShadowMap.SetBuffer(fillCoeffsKid, srcBid, means);

            envShadowMap.SetBuffer(fillMaskKid, srcBid, means);
            envShadowMap.SetBuffer(fillMaskKid, lightWorldPosBid, lightWorldPosBuffer);
            envShadowMap.SetBuffer(fillMaskKid, shadowMapBid, shadowMaps);
            envShadowMap.SetTexture(fillMaskKid, shadowMaskBid, shadowMask);

            envShadowMap.SetInt(shadowMapResPid, shadowMapRes);
            DepthNormalGenerator.SetDepthParams(envShadowMap, updateMapKid);

            envShadowMap.SetInt(lightIdxPid, lightIdx);
        }

        public void SetParams(float alpha, float epsilon)
        {
            envShadowMap.SetFloat(alphaPid, alpha);
            envShadowMap.SetFloat(epsilonPid, epsilon);
        }

        public void UpdatePointLights(Transform[] pointLights)
        {
            bool anyChanged = false;

            for (int i = 0; i < lightCount; ++i)
            {
                Vector3 newPos = pointLights[i].position;
                if (lightWorldPos[i] != newPos)
                {
                    lightWorldPos[i] = newPos;
                    anyChanged = true;
                }
            }

            if (!anyChanged)
                return;

            lightWorldPosBuffer.SetData(lightWorldPos);
            envShadowMap.SetInt(lightCountPid, lightCount);
        }

        private void Convolve(ComputePipeline cmd, int kernel, ComputeBuffer buffer)
        {
            cmd.UsingKernel(envShadowMap, kernel);

            cmd.SetInt(imageWidthPid, imageWidth);
            cmd.SetInt(imageHeightPid, imageHeight);

            cmd.SetBuffer(srcBid, buffer);
            cmd.SetBuffer(destBid, temp);

            cmd.DispatchDirect(ThreadGroups(imageWidth * imageHeight / 4));

            cmd.SetInt(imageWidthPid, imageHeight);
            cmd.SetInt(imageHeightPid, imageWidth);

            cmd.SetBuffer(srcBid, temp);
            cmd.SetBuffer(destBid, buffer);

            cmd.DispatchDirect(ThreadGroups(imageWidth * imageHeight / 4));
        }

        public void AddCommands(ComputePipeline cmd, ComputeBuffer guidanceImage, Material preview = null)
        {
            envShadowMap.SetBuffer(downsampleKid, guidanceImageBid, guidanceImage);

            cmd.DispatchDirect(envShadowMap, updateMapKid, ThreadGroups(depthSize * lightCount));

            cmd.DispatchDirect(envShadowMap, downsampleKid, ThreadGroups(imageWidth * imageHeight / 4));

            cmd.DispatchDirect(envShadowMap, fillMeansKid, ThreadGroups(imageWidth * imageHeight / 4));

            Convolve(cmd, boxKid, means);

            cmd.DispatchDirect(envShadowMap, fillCoeffsKid, ThreadGroups(imageWidth * imageHeight / 4));

            Convolve(cmd, boxKid, means);

            cmd.DispatchDirect(envShadowMap, fillMaskKid, ThreadGroups(imageWidth * imageHeight / 4));

            if (preview)
                preview.mainTexture = shadowMask;
        }

        public void BindResults(Material[] materials)
        {
            foreach (Material material in materials)
            {
                material.SetInteger(lightCountPid, lightCount);
                material.SetInteger(shadowMapResPid, shadowMapRes);
                material.SetBuffer(lightWorldPosBid, lightWorldPosBuffer);
                material.SetBuffer(shadowMapBid, shadowMaps);
            }
        }

    }
}