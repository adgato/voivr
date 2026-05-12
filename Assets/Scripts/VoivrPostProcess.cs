using System;
using Depth;
using PassthroughCameraSamples;
using Test;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

[RequireComponent(typeof(Camera))]
public class VoivrPostProcess : MonoBehaviour
{
    [SerializeField] private Material shadowMat;

    private Camera cam;

    private static readonly int _TempTexBid = Shader.PropertyToID("_TempTex");
    private static readonly int _CameraVPPid = Shader.PropertyToID("_CameraVP");
    private static readonly int _CameraInvVPPid = Shader.PropertyToID("_CameraInvVP");
    private static readonly int _CameraCorrectionPid = Shader.PropertyToID("_CameraCorrection");
    private static readonly int _SSAOEnabledPid = Shader.PropertyToID("_SSAOEnabled");

    private readonly Matrix4x4[] _CameraVP = new Matrix4x4[2];
    private readonly Matrix4x4[] _CameraInvVP = new Matrix4x4[2];
    private readonly Matrix4x4[] _CameraCorrection = new Matrix4x4[2];


    private void OnEnable()
    {
        cam = GetComponent<Camera>();
        cam.depthTextureMode |= DepthTextureMode.Depth;
        OVRManager.eyeFovPremultipliedAlphaModeEnabled = false;
        ShadowMode(2);
    }

    public void ShadowMode(int mode)
    {
        shadowMat.SetInteger(_SSAOEnabledPid, mode);
    }
    
    public void BenchmarkOnRenderImage()
    {
        if (cam == null) cam = GetComponent<Camera>();

        Matrix4x4 dummyProj = Matrix4x4.Perspective(60f, (float)Screen.width / Screen.height, 0.1f, 100f);
        Matrix4x4 dummyView = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one).inverse;
        cam.SetStereoProjectionMatrix(Camera.StereoscopicEye.Left, dummyProj);
        cam.SetStereoProjectionMatrix(Camera.StereoscopicEye.Right, dummyProj);
        cam.SetStereoViewMatrix(Camera.StereoscopicEye.Left, dummyView);
        cam.SetStereoViewMatrix(Camera.StereoscopicEye.Right, dummyView);

        DepthNormalGenerator.depthEyeToWorld[0] = Matrix4x4.identity;
        DepthNormalGenerator.depthEyeToWorld[1] = Matrix4x4.identity;

        RenderTextureDescriptor desc = new RenderTextureDescriptor(Screen.width, Screen.height, GraphicsFormat.R8G8B8A8_UNorm, 24);
        RenderTexture source = RenderTexture.GetTemporary(desc);
        RenderTexture destination = RenderTexture.GetTemporary(desc);

        Vector2Int[] resolutions = { new(160, 160), new(320, 320), new(640, 640), new(1280, 1280) };

        Timings timings = new Timings(10000);
        foreach (Vector2Int res in resolutions)
        {
            CameraUtil.depthResolution = res;
            timings.Time(() =>
            {
                OnRenderImage(source, destination);
                return destination;
            }, $"{res.x}x{res.y}");
        }

        Debug.Log(timings.Results("VoivrPostProcess::OnRenderImage depthResolution ablation"));

        RenderTexture.ReleaseTemporary(source);
        RenderTexture.ReleaseTemporary(destination);
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        const int left = (int)Camera.StereoscopicEye.Left;
        const int right = (int)Camera.StereoscopicEye.Right;

        // https://discussions.unity.com/t/solved-reconstruct-world-position-from-depth-texture-in-single-pass-stereo-vr/669285/3
        // Left and Right Eye inverse View Matrices
        Matrix4x4 leftViewToWorld = cam.GetStereoViewMatrix(Camera.StereoscopicEye.Left).inverse;
        Matrix4x4 rightViewToWorld = cam.GetStereoViewMatrix(Camera.StereoscopicEye.Right).inverse;

        Matrix4x4 leftEyeToView = cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
        Matrix4x4 rightEyeToView = cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right);

        // Compensate for RenderTexture...
        leftEyeToView = GL.GetGPUProjectionMatrix(leftEyeToView, true).inverse;
        rightEyeToView = GL.GetGPUProjectionMatrix(rightEyeToView, true).inverse;
        // Negate [1,1] to reflect Unity's CBuffer state
        leftEyeToView[1, 1] *= -1;
        rightEyeToView[1, 1] *= -1;

        _CameraInvVP[left] = leftViewToWorld * leftEyeToView;
        _CameraInvVP[right] = rightViewToWorld * rightEyeToView;
        _CameraVP[left] = _CameraInvVP[left].inverse;
        _CameraVP[right] = _CameraInvVP[right].inverse;

        // correct for depth texture having a slower refresh rate

        Matrix4x4 newLeftDepthViewToWorld = Matrix4x4.TRS(
            leftViewToWorld.GetPosition(),
            Quaternion.LookRotation(-leftViewToWorld.GetColumn(2), leftViewToWorld.GetColumn(1)),
            Vector3.one
        );
        Matrix4x4 newRightDepthViewToWorld = Matrix4x4.TRS(
            rightViewToWorld.GetPosition(),
            Quaternion.LookRotation(-rightViewToWorld.GetColumn(2), rightViewToWorld.GetColumn(1)),
            Vector3.one
        );

        _CameraCorrection[left] = DepthNormalGenerator.depthEyeToWorld[(int)PassthroughCameraEye.Left].inverse * newLeftDepthViewToWorld;
        _CameraCorrection[right] = DepthNormalGenerator.depthEyeToWorld[(int)PassthroughCameraEye.Right].inverse * newRightDepthViewToWorld;

        RenderTextureDescriptor desc = source.descriptor;
        desc.graphicsFormat = GraphicsFormat.R8_UNorm;
        desc.depthBufferBits = 0;
        desc.width = CameraUtil.depthResolution.x;
        desc.height = CameraUtil.depthResolution.y;
        RenderTexture temp = RenderTexture.GetTemporary(desc);

        shadowMat.SetMatrixArray(_CameraVPPid, _CameraVP);
        shadowMat.SetMatrixArray(_CameraInvVPPid, _CameraInvVP);
        shadowMat.SetMatrixArray(_CameraCorrectionPid, _CameraCorrection);
        shadowMat.SetTexture(_TempTexBid, temp);

        Graphics.Blit(source, temp, shadowMat, 0);
        Graphics.Blit(source, destination, shadowMat, 1);
        RenderTexture.ReleaseTemporary(temp);
    }
}