using System;
using System.Linq;
using Compute;
using PassthroughCameraSamples;
using Streaming;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Depth
{
    public class DepthNormalGenerator : IDisposable
    {
        private static readonly int
            _EyeIndexPid = Shader.PropertyToID("_EyeIndex"),
            _DepthPCAPI_OffsetPid = Shader.PropertyToID("_DepthPCAPI_Offset"),
            _DepthPCAPI_AnglePid = Shader.PropertyToID("_DepthPCAPI_Angle"),
            _PCAPI_FocalLengthPid = Shader.PropertyToID("_PCAPI_FocalLength"),
            _PCAPI_PrinciplePointPid = Shader.PropertyToID("_PCAPI_PrinciplePoint"),
            _PCAPI_CorrectionPid = Shader.PropertyToID("_PCAPI_Correction"),
            _PCAPI_WidthPid = Shader.PropertyToID("_PCAPI_Width"),
            _PCAPI_HeightPid = Shader.PropertyToID("_PCAPI_Height"),
            _Depth_EyeToWorldPid = Shader.PropertyToID("_Depth_EyeToWorld"),
            _Depth_WorldToEyePid = Shader.PropertyToID("_Depth_WorldToEye"),
            _Depth_FocalLengthPid = Shader.PropertyToID("_Depth_FocalLength"),
            _Depth_PrinciplePointPid = Shader.PropertyToID("_Depth_PrinciplePoint"),
            _Depth_WidthPid = Shader.PropertyToID("_Depth_Width"),
            _Depth_HeightPid = Shader.PropertyToID("_Depth_Height"),
            _Depth_LinearTextureBid = Shader.PropertyToID("_Depth_LinearTexture"),
            _Depth_NormalTextureBid = Shader.PropertyToID("_Depth_NormalTexture"),
            _EnvironmentDepthTextureBid = Shader.PropertyToID("_EnvironmentDepthTexture"),
            _EnvironmentDepthZBufferParamsPid = Shader.PropertyToID("_EnvironmentDepthZBufferParams");

        public readonly RenderTexture
            depthMap,
            normalMap;

        private readonly Material
            depthBilateral,
            depthNormal;

        private readonly ComputePipeline cmd;

        public static readonly Matrix4x4[] depthEyeToWorld = new Matrix4x4[2];
        public static readonly Matrix4x4[] depthWorldToEye = new Matrix4x4[2];
        private readonly Matrix4x4[] pcapiCorrection = new Matrix4x4[2];

        public void Dispose()
        {
            cmd?.Dispose();
            depthMap?.Release();
            normalMap?.Release();
        }

        public DepthNormalGenerator(ComputeShaders shaders)
        {
            cmd = new ComputePipeline(shaders);
            depthBilateral = shaders.DepthBilateral;
            depthNormal = shaders.DepthNormal;

            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Left);

            depthMap = new RenderTexture(intrinsics.Resolution.x, intrinsics.Resolution.y, 0, GraphicsFormat.R32_SFloat)
            {
                dimension = TextureDimension.Tex2DArray,
                wrapMode = TextureWrapMode.Clamp,
                volumeDepth = 2,
            };
            normalMap = new RenderTexture(intrinsics.Resolution.x, intrinsics.Resolution.y, 0, GraphicsFormat.R16G16_SNorm)
            {
                dimension = TextureDimension.Tex2DArray,
                wrapMode = TextureWrapMode.Clamp,
                volumeDepth = 2,
            };
            depthMap.Create();
            normalMap.Create();
        }

        public bool TrySetDepthParams(Texture2D depth = null)
        {
            Texture globalEnvDepth;
            if (depth)
            {
                Texture2D decodedDepth = CameraUtil.DecodeDepth(depth);
                Texture2DArray array = new Texture2DArray(decodedDepth.width, decodedDepth.height, 2, decodedDepth.graphicsFormat, TextureCreationFlags.None);
                array.SetPixelData(decodedDepth.GetPixelData<float>(0), 0, 0);
                array.SetPixelData(decodedDepth.GetPixelData<float>(0), 0, 1);
                array.Apply();
                globalEnvDepth = array;
                Shader.SetGlobalTexture(_EnvironmentDepthTextureBid, globalEnvDepth);
            }
            else
                globalEnvDepth = Shader.GetGlobalTexture(_EnvironmentDepthTextureBid);

            if (!globalEnvDepth)
                return false;

            CameraUtil.depthResolution = new Vector2Int(globalEnvDepth.width, globalEnvDepth.height);
            // DebugOut.Commit($"Depth Resolution: {globalEnvDepth.width} {globalEnvDepth.height}");

            Vector4 depthParams = Shader.GetGlobalVector(_EnvironmentDepthZBufferParamsPid);
            // fallback for UNITY_EDITOR, or if depthParams is not set for some reason
            if (depthParams == Vector4.zero)
            {
                depthParams = new Vector4(-0.2f, -1, 0, 0);
                Shader.SetGlobalVector(_EnvironmentDepthZBufferParamsPid, depthParams);
            }

            PassthroughCameraIntrinsics leftDepthIntrinsics = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Left);
            PassthroughCameraIntrinsics rightDepthIntrinsics = CameraUtil.GetDepthCameraIntrinsics(PassthroughCameraEye.Right);

            Vector4[] depthFocalLength = { leftDepthIntrinsics.FocalLength, rightDepthIntrinsics.FocalLength };
            Vector4[] depthPrinciplePoint = { leftDepthIntrinsics.PrincipalPoint, rightDepthIntrinsics.PrincipalPoint };

            PassthroughCameraIntrinsics leftPcapiIntrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Left);
            PassthroughCameraIntrinsics rightPcapiIntrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Right);

            Vector4[] pcapiFocalLength = { leftPcapiIntrinsics.FocalLength, rightPcapiIntrinsics.FocalLength };
            Vector4[] pcapiPrinciplePoint = { leftPcapiIntrinsics.PrincipalPoint, rightPcapiIntrinsics.PrincipalPoint };

            // set globals for use in shaders, since they won't change over application lifetime
            Shader.SetGlobalTexture(_Depth_LinearTextureBid, depthMap);
            Shader.SetGlobalTexture(_Depth_NormalTextureBid, normalMap);

            Shader.SetGlobalVectorArray(_Depth_FocalLengthPid, depthFocalLength);
            Shader.SetGlobalVectorArray(_Depth_PrinciplePointPid, depthPrinciplePoint);
            Shader.SetGlobalInteger(_Depth_WidthPid, leftDepthIntrinsics.Resolution.x);
            Shader.SetGlobalInteger(_Depth_HeightPid, leftDepthIntrinsics.Resolution.y);

            Shader.SetGlobalVectorArray(_PCAPI_FocalLengthPid, pcapiFocalLength);
            Shader.SetGlobalVectorArray(_PCAPI_PrinciplePointPid, pcapiPrinciplePoint);
            Shader.SetGlobalInteger(_PCAPI_WidthPid, leftPcapiIntrinsics.Resolution.x);
            Shader.SetGlobalInteger(_PCAPI_HeightPid, leftPcapiIntrinsics.Resolution.y);

            Shader.SetGlobalFloat(_DepthPCAPI_AnglePid, 11 * Mathf.Deg2Rad);
            Shader.SetGlobalFloat(_DepthPCAPI_OffsetPid, -0.011f);

            return true;
        }

        public static void SetDepthParams(ComputeShader shader, int kernelKid)
        {
            if (shader)
            {
                shader.SetTextureFromGlobal(kernelKid, _Depth_LinearTextureBid, _Depth_LinearTextureBid);
                shader.SetTextureFromGlobal(kernelKid, _Depth_NormalTextureBid, _Depth_NormalTextureBid);
            }
        }

        public void AddCommands()
        {
            cmd.SetGlobalFloat(_EyeIndexPid, (int)PassthroughCameraEye.Left);
            cmd.Blit(null, depthMap, depthBilateral, depthSlice: (int)PassthroughCameraEye.Left);
            cmd.Blit(null, normalMap, depthNormal, depthSlice: (int)PassthroughCameraEye.Left);

            cmd.SetGlobalFloat(_EyeIndexPid, (int)PassthroughCameraEye.Right);
            cmd.Blit(null, depthMap, depthBilateral, depthSlice: (int)PassthroughCameraEye.Right);
            cmd.Blit(null, normalMap, depthNormal, depthSlice: (int)PassthroughCameraEye.Right);
        }

        public void Update()
        {
            Pose leftPose = CameraUtil.GetDepthCameraPoseInWorld(PassthroughCameraEye.Left);
            Pose rightPose = CameraUtil.GetDepthCameraPoseInWorld(PassthroughCameraEye.Right);
            Pose pcapiLeftPose = CameraUtil.GetPassthroughCameraPoseInWorld(PassthroughCameraEye.Left);
            Pose pcapiRightPose = CameraUtil.GetPassthroughCameraPoseInWorld(PassthroughCameraEye.Right);

            Matrix4x4 left = Matrix4x4.TRS(leftPose.position, leftPose.rotation, Vector3.one);
            Matrix4x4 right = Matrix4x4.TRS(rightPose.position, rightPose.rotation, Vector3.one);
            Matrix4x4 leftInv = left.inverse;
            Matrix4x4 rightInv = right.inverse;

            Matrix4x4 pcapiLeft = Matrix4x4.TRS(pcapiLeftPose.position, pcapiLeftPose.rotation, Vector3.one);
            Matrix4x4 pcapiRight = Matrix4x4.TRS(pcapiRightPose.position, pcapiRightPose.rotation, Vector3.one);

            depthEyeToWorld[(int)PassthroughCameraEye.Left] = left;
            depthEyeToWorld[(int)PassthroughCameraEye.Right] = right;

            depthWorldToEye[(int)PassthroughCameraEye.Left] = leftInv;
            depthWorldToEye[(int)PassthroughCameraEye.Right] = rightInv;

            pcapiCorrection[(int)PassthroughCameraEye.Left] = leftInv * pcapiLeft;
            pcapiCorrection[(int)PassthroughCameraEye.Right] = rightInv * pcapiRight;

            Shader.SetGlobalMatrixArray(_Depth_EyeToWorldPid, depthEyeToWorld);
            Shader.SetGlobalMatrixArray(_Depth_WorldToEyePid, depthWorldToEye);
            Shader.SetGlobalMatrixArray(_PCAPI_CorrectionPid, pcapiCorrection);

            cmd.Invoke();
        }
    }
}