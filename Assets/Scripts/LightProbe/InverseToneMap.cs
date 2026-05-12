using System;
using System.Linq;
using Compute;
using PassthroughCameraSamples;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LightProbe
{
    public class InverseToneMap : IDisposable
    {
        private static readonly int
            imageBid = Shader.PropertyToID("image"),
            depthMapBid = Shader.PropertyToID("depthMap"),
            normalMapBid = Shader.PropertyToID("normalMap"),
            rFloat3Bid = Shader.PropertyToID("rFloat3"),
            lightWorldPosBid = Shader.PropertyToID("lightWorldPos"),
            linearImageBid = Shader.PropertyToID("linearImage"),
            albedoLightMapBid = Shader.PropertyToID("albedoLightMap"),
            distanceTermsBid = Shader.PropertyToID("distanceTerms");

        private static readonly int
            _PCAPI_FocalLengthPid = Shader.PropertyToID("_PCAPI_FocalLength"),
            _PCAPI_PrinciplePointPid = Shader.PropertyToID("_PCAPI_PrinciplePoint"),
            _Depth_FocalLengthPid = Shader.PropertyToID("_Depth_FocalLength"),
            _Depth_PrinciplePointPid = Shader.PropertyToID("_Depth_PrinciplePoint"),
            _PCAPI_EyeToWorldPid = Shader.PropertyToID("_PCAPI_EyeToWorld"),
            blackOffsetPid = Shader.PropertyToID("blackOffset"),
            lightCountPid = Shader.PropertyToID("lightCount"),
            imageWidthPid = Shader.PropertyToID("imageWidth"),
            imageHeightPid = Shader.PropertyToID("imageHeight"),
            lodPid = Shader.PropertyToID("lod"),
            maxLodPid = Shader.PropertyToID("maxLod");

        private readonly int
            copyLinearKid,
            upPassKid,
            downPassKid;

        private readonly ComputeBuffer
            linearImage,
            lightWorldPos,
            albedoLightMap,
            distanceTerms;

        private readonly RenderTexture
            image,
            depthMap,
            normalMap;

        private readonly int width, height;
        private readonly int numLayers;

        private readonly ComputeShader pointLightInverse;
        private readonly Material depthBilateral, depthNormal;

        private const int MaxPointLights = 10;

        public ComputeBuffer GetLinearImage() => linearImage;
        private static int ThreadGroups(int threads, int groupSize = 64) => (threads + groupSize - 1) / groupSize;

        public void Dispose()
        {
            linearImage?.Dispose();
            lightWorldPos?.Dispose();
            albedoLightMap?.Dispose();
            distanceTerms?.Dispose();
            image?.Release();
            depthMap?.Release();
            normalMap?.Release();
        }

        public InverseToneMap(ComputeShaders shaders, int numLayers, int imageWidth, int imageHeight, int depthMapSize = 320)
        {
            pointLightInverse = shaders.PointLightInverse;
            depthBilateral = shaders.DepthBilateral;
            depthNormal = shaders.DepthNormal;

            this.numLayers = numLayers;
            width = imageWidth;
            height = imageHeight;

            image = new RenderTexture(imageWidth, imageHeight, 0, GraphicsFormat.B10G11R11_UFloatPack32);
            depthMap = new RenderTexture(depthMapSize, depthMapSize, 0, GraphicsFormat.R32_SFloat);
            normalMap = new RenderTexture(depthMapSize, depthMapSize, 0, GraphicsFormat.R16G16_SNorm);
            image.Create();
            depthMap.Create();
            normalMap.Create();

            lightWorldPos = new ComputeBuffer(MaxPointLights, sizeof(float) * 3);

            int imageSize = imageWidth * imageHeight;

            albedoLightMap = new ComputeBuffer(imageSize * 2, sizeof(float) * 6);
            distanceTerms = new ComputeBuffer(imageSize, sizeof(float));
            linearImage = new ComputeBuffer(imageSize, sizeof(float) * 3);

            copyLinearKid = pointLightInverse.FindKernel("CopyLinear");
            upPassKid = pointLightInverse.FindKernel("UpPass");
            downPassKid = pointLightInverse.FindKernel("DownPass");

            SetConstants();
        }

        private void SetConstants()
        {
            pointLightInverse.SetInt(imageWidthPid, width);
            pointLightInverse.SetInt(imageHeightPid, height);
            pointLightInverse.SetInt(maxLodPid, numLayers - 1);

            pointLightInverse.SetTexture(copyLinearKid, imageBid, image);
            pointLightInverse.SetTexture(copyLinearKid, depthMapBid, depthMap);
            pointLightInverse.SetTexture(copyLinearKid, normalMapBid, normalMap);

            pointLightInverse.SetBuffer(copyLinearKid, lightWorldPosBid, lightWorldPos);
            pointLightInverse.SetBuffer(copyLinearKid, linearImageBid, linearImage);
            pointLightInverse.SetBuffer(copyLinearKid, distanceTermsBid, distanceTerms);
            pointLightInverse.SetBuffer(copyLinearKid, albedoLightMapBid, albedoLightMap);

            pointLightInverse.SetBuffer(upPassKid, albedoLightMapBid, albedoLightMap);

            pointLightInverse.SetBuffer(downPassKid, albedoLightMapBid, albedoLightMap);
            pointLightInverse.SetBuffer(downPassKid, distanceTermsBid, distanceTerms);
            pointLightInverse.SetBuffer(downPassKid, linearImageBid, linearImage);

#if UNITY_EDITOR
            const bool inEditor = true;
#else
            const bool inEditor = false;
#endif

            LocalKeyword keyword = depthBilateral.shader.keywordSpace.FindKeyword("UNITY_EDITOR");
            depthBilateral.SetKeyword(keyword, inEditor);

            keyword = depthNormal.shader.keywordSpace.FindKeyword("UNITY_EDITOR");
            depthNormal.SetKeyword(keyword, inEditor);
        }

        public void SetCameraParams(Vector3 blackOffset, PassthroughCameraEye eye = PassthroughCameraEye.Left)
        {
            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(eye);

            pointLightInverse.SetVector(_PCAPI_FocalLengthPid, intrinsics.FocalLength);
            pointLightInverse.SetVector(_PCAPI_PrinciplePointPid, intrinsics.PrincipalPoint);
            pointLightInverse.SetVector(blackOffsetPid, blackOffset);
        }

        public void SetDepthParams(Vector2 depthFocalLength, Vector2 depthPrinciplePoint)
        {
            pointLightInverse.SetVector(_Depth_FocalLengthPid, depthFocalLength);
            pointLightInverse.SetVector(_Depth_PrinciplePointPid, depthPrinciplePoint);
            depthNormal.SetVector(_Depth_FocalLengthPid, depthFocalLength);
            depthNormal.SetVector(_Depth_PrinciplePointPid, depthPrinciplePoint);
        }

        public void BindGainBuffer(ComputeBuffer gain)
        {
            pointLightInverse.SetBuffer(copyLinearKid, rFloat3Bid, gain);
        }

        public void UpdatePointLights(Transform[] pointLights)
        {
            int lightCount = Mathf.Min(MaxPointLights, pointLights.Length);
            lightWorldPos.SetData(pointLights.Select(t => t.position).ToArray(), 0, 0, lightCount);
            pointLightInverse.SetInt(lightCountPid, lightCount);
        }

        public void UpdateEyePose(PassthroughCameraEye eye = PassthroughCameraEye.Left)
        {
            Pose pose = CameraUtil.GetPassthroughCameraPoseInWorld(eye);
            Matrix4x4 cameraToWorld = Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one);
            pointLightInverse.SetMatrix(_PCAPI_EyeToWorldPid, cameraToWorld);
        }


        public void AddCommands(ComputePipeline cmd, Texture webCamImage, Texture2D depthSource = null)
        {
            cmd.Blit(webCamImage, image);
            cmd.Blit(CameraUtil.DecodeDepth(depthSource), depthMap, depthBilateral);
            cmd.Blit(depthMap, normalMap, depthNormal);

            // lod 0
            cmd.DispatchDirect(pointLightInverse, copyLinearKid, ThreadGroups(width * height));

            cmd.UsingKernel(pointLightInverse, upPassKid);
            for (int lod = 1; lod < numLayers; ++lod)
            {
                int imageSize = width * height / ((lod + 1) * (lod + 1));
                cmd.SetInt(lodPid, lod);
                cmd.DispatchDirect(ThreadGroups(imageSize));
            }

            cmd.UsingKernel(pointLightInverse, downPassKid);
            for (int lod = numLayers - 1; lod >= 0; --lod)
            {
                int imageSize = width * height / ((lod + 1) * (lod + 1));
                cmd.SetInt(lodPid, lod);
                cmd.DispatchDirect(ThreadGroups(imageSize));
            }
        }

    }
}