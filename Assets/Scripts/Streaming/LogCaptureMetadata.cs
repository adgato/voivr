using LightProbe;
using PassthroughCameraSamples;
using Unity.XR.Oculus;
using UnityEngine;

namespace Streaming
{
    public class LogCaptureMetadata : MonoBehaviour
    {
        public Transform t1;
        public Transform t2;
        private Camera camera1;

        private void Start()
        {
            camera1 = Camera.main;
        }
        private static string V42S(Vector4 v4) => $"{v4.x}\t{v4.y}\t{v4.z}\t{v4.w}";

        private void Update()
        {
            Utils.EnvironmentDepthFrameDesc depthFrameDesc = Utils.GetEnvironmentDepthFrameDesc(0);

            Vector4 depthRotV4 = depthFrameDesc.createPoseRotation;
            Quaternion depthRot = new Quaternion(depthRotV4.x, depthRotV4.y, depthRotV4.z, depthRotV4.w);

            Matrix4x4 camView = camera1.GetStereoViewMatrix(Camera.StereoscopicEye.Left).inverse;

            t1.rotation = depthRot;
            t2.rotation = Quaternion.LookRotation(-camView.GetColumn(2), camView.GetColumn(1));

            bool triggerDown = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger) || OVRInput.GetDown(OVRInput.Button.SecondaryIndexTrigger);
            if (!triggerDown)
                return;

            PassthroughCameraIntrinsics intrinsics = CameraUtil.GetPassthroughCameraIntrinsics(PassthroughCameraEye.Left);
            Pose eye = CameraUtil.GetPassthroughCameraPoseInWorld(PassthroughCameraEye.Left);

            OVRPose head = OVRPlugin.GetNodePoseStateImmediate(OVRPlugin.Node.Head).Pose.ToOVRPose();

            // Matrix4x4 worldToTracking = CameraUtil.GetWorldToTrackingSpace();
            // camView = worldToTracking * camView;

            Vector4 depthParams = Shader.GetGlobalVector("_EnvironmentDepthZBufferParams");


            DebugOut.LogHeader("Snapshot stats:");
            DebugOut.LogStats(DebugOut.RemoveIndent($@"
                Eye Pose:      {eye.position} {eye.rotation.eulerAngles}
                Cam Pose:      {camView.GetPosition()} {t2.rotation.eulerAngles}
                Head Pose:     {head.position} {head.orientation.eulerAngles}
                Depth Pose:    {depthFrameDesc.createPoseLocation} {depthRot.eulerAngles}
                
                Focal Length: {intrinsics.FocalLength}
                Centre Point: {intrinsics.PrincipalPoint}
                Resolution:   {intrinsics.Resolution}
                Light Pos:    {transform.position}

                Depth Frame Desc:
                Frame Valid:  {depthFrameDesc.isValid}
                Create Time:  {depthFrameDesc.createTime}
                Display Time: {depthFrameDesc.predictedDisplayTime}
                Swap Index:   {depthFrameDesc.swapchainIndex}
                FOV Left:     {depthFrameDesc.fovLeftAngle}
                FOV Right:    {depthFrameDesc.fovRightAngle}
                FOV Top:      {depthFrameDesc.fovTopAngle}
                FOV Down:     {depthFrameDesc.fovDownAngle}
                Near Z:       {depthFrameDesc.nearZ}
                Far Z:        {depthFrameDesc.farZ}
                Min Depth:    {depthFrameDesc.minDepth}
                Max Depth:    {depthFrameDesc.maxDepth}
                Depth Params: {V42S(depthParams)}
            "));

            DebugOut.Commit(nameof(LogCaptureMetadata));
        }
    }
}