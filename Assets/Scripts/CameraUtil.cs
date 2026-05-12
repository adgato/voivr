using PassthroughCameraSamples;
using Unity.XR.Oculus;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

public static class CameraUtil
{
    public static Pose defaultPose = new(Vector3.zero, Quaternion.identity);
    private static OVRCameraRig cameraRig = null;
    public static Vector2Int depthResolution = new(320, 320);

    public static Pose GetPassthroughCameraPoseInWorld(PassthroughCameraEye eye)
    {
#if UNITY_EDITOR
        Pose pose = defaultPose;
#else
        Pose pose = PassthroughCameraUtils.GetCameraPoseInWorld(eye);
#endif
        return pose;
    }

    public static PassthroughCameraIntrinsics GetPassthroughCameraIntrinsics(PassthroughCameraEye eye)
    {
#if UNITY_EDITOR
        PassthroughCameraIntrinsics intrinsics = new PassthroughCameraIntrinsics
        {
            FocalLength = 864.0656f * Vector2.one,
            PrincipalPoint = 641.8422f * Vector2.one,
            Resolution = 1280 * Vector2Int.one,
            Skew = 0
        };
#else
            PassthroughCameraIntrinsics intrinsics = PassthroughCameraUtils.GetCameraIntrinsics(eye);
#endif
        return intrinsics;
    }

    public static Texture2D DecodeDepth(Texture2D depthSource)
    {
        if (!depthSource)
            return null;

        // reinterpret R8G8B8A8 as R32
        Texture2D decodedDepth = new Texture2D(depthSource.width, depthSource.height, GraphicsFormat.R32_SFloat, TextureCreationFlags.None);
        decodedDepth.SetPixelData(depthSource.GetPixelData<Color32>(0), 0);
        decodedDepth.Apply();
        return decodedDepth;
    }

    public static PassthroughCameraIntrinsics GetDepthCameraIntrinsics(PassthroughCameraEye eye)
    {
#if UNITY_EDITOR
        Utils.EnvironmentDepthFrameDesc depthDesc = new Utils.EnvironmentDepthFrameDesc
        {
            fovDownAngle = 1.428148f,
            fovLeftAngle = 1.376382f,
            fovRightAngle = 0.8390996f,
            fovTopAngle = 0.9656888f,
        };
#else
        Utils.EnvironmentDepthFrameDesc depthDesc = Utils.GetEnvironmentDepthFrameDesc((int)eye);
#endif

        // not documented but these values are tangents of angles
        Vector4 tanFOV = new Vector4(depthDesc.fovLeftAngle, depthDesc.fovRightAngle, depthDesc.fovTopAngle, depthDesc.fovDownAngle);

        Vector2Int resolution = depthResolution;
        Vector2 focalLength;
        focalLength.x = resolution.x / (tanFOV.x + tanFOV.y);
        focalLength.y = resolution.y / (tanFOV.z + tanFOV.w);

        Vector2 principlePoint;
        principlePoint.x = resolution.x * tanFOV.x / (tanFOV.x + tanFOV.y);
        principlePoint.y = resolution.y * tanFOV.w / (tanFOV.z + tanFOV.w);

        return new PassthroughCameraIntrinsics
        {
            Resolution = resolution,
            FocalLength = focalLength,
            PrincipalPoint = principlePoint
        };
    }

    public static Pose GetDepthCameraPoseInWorld(PassthroughCameraEye eye)
    {
#if UNITY_EDITOR
        Pose depthPose = defaultPose;
#else
        Utils.EnvironmentDepthFrameDesc depthDesc = Utils.GetEnvironmentDepthFrameDesc((int)eye);
        Vector4 rot = depthDesc.createPoseRotation;
        Pose depthPose;
        depthPose.position = depthDesc.createPoseLocation;
        depthPose.rotation = new Quaternion(rot.x, rot.y, rot.z, rot.w);
#endif
        return depthPose;
    }

    public static Matrix4x4 GetWorldToTrackingSpace()
    {
        if (!cameraRig)
            cameraRig = Object.FindAnyObjectByType<OVRCameraRig>();

        return cameraRig ? cameraRig.ComputeTrackReferenceMatrix().inverse : Matrix4x4.identity;
    }
}